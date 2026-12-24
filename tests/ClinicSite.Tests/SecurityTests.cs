using System.Text.Json;
using System.Text.RegularExpressions;

namespace ClinicSite.Tests;

/// <summary>Checks the site's files: the Content-Security-Policy and what it forbids.</summary>
public partial class SecurityTests
{
    private static readonly string Repository = FindRepository();
    private static readonly string Site = Path.Combine(Repository, "src", "ClinicSite");

    private static string FindRepository()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "ClinicSite.slnx")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new DirectoryNotFoundException("ClinicSite.slnx not found.");
    }

    private static string IndexHtml => File.ReadAllText(Path.Combine(Site, "wwwroot", "index.html"));

    private static string Csp => CspMeta().Match(IndexHtml) is { Success: true } m
        ? m.Groups[1].Value
        : throw new InvalidOperationException("index.html has no CSP meta tag.");

    private static IEnumerable<string> SourceFiles(params string[] patterns) =>
        patterns.SelectMany(p => Directory.EnumerateFiles(Site, p, SearchOption.AllDirectories))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")
                        && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"));

    [Fact]
    public void Csp_allows_only_this_site_and_the_api()
    {
        var csp = Csp;
        Assert.Contains("default-src 'self'", csp);
        Assert.Contains("script-src 'self' 'wasm-unsafe-eval';", csp);
        Assert.Contains("style-src 'self';", csp);
        Assert.Contains("img-src 'self' data:;", csp);
        Assert.Contains("object-src 'none'", csp);
        Assert.Contains("base-uri 'self'", csp);
        Assert.Contains("form-action 'self'", csp);
        Assert.DoesNotContain("unsafe-inline", csp);
        Assert.DoesNotContain("'unsafe-eval'", csp);
        Assert.DoesNotContain("*", csp);
        Assert.Matches("<meta name=\"referrer\" content=\"no-referrer\"", IndexHtml);
    }

    [Fact]
    public void Csp_connects_to_the_configured_api()
    {
        using var settings = JsonDocument.Parse(File.ReadAllText(Path.Combine(Site, "wwwroot", "appsettings.json")));
        var api = new Uri(settings.RootElement.GetProperty("Api").GetProperty("Url").GetString()!);
        var connect = Regex.Match(Csp, "connect-src ([^;]+)").Groups[1].Value.Split(' ');
        Assert.Contains("'self'", connect);
        Assert.Contains(api.GetLeftPart(UriPartial.Authority), connect);
        Assert.Equal("https", api.Scheme);
    }

    [Fact]
    public void Deploy_removes_the_development_api_from_the_csp()
    {
        using var settings = JsonDocument.Parse(File.ReadAllText(Path.Combine(Site, "wwwroot", "appsettings.Development.json")));
        var development = new Uri(settings.RootElement.GetProperty("Api").GetProperty("Url").GetString()!).GetLeftPart(UriPartial.Authority);
        Assert.Contains(development, Csp);

        var workflow = File.ReadAllText(Path.Combine(Repository, ".github", "workflows", "deploy.yml"));
        Assert.Contains($"s| {development}||", workflow);
        Assert.Contains("grep -q \"localhost\" index.html", workflow);
    }

    [Fact]
    public void Pages_have_no_inline_script_or_style()
    {
        var files = SourceFiles("*.razor", "*.html").ToList();
        Assert.Contains(files, f => f.EndsWith("index.html"));
        foreach (var file in files)
        {
            var text = File.ReadAllText(file);
            Assert.False(InlineScript().IsMatch(text), $"inline script in {file}");
            Assert.False(text.Contains(" style=", StringComparison.OrdinalIgnoreCase), $"inline style in {file}");
            // lowercase HTML handlers such as onclick="..."; Blazor's @onclick and component parameters are fine
            Assert.False(Regex.IsMatch(text, @"\son[a-z]+="""), $"inline event handler in {file}");
            Assert.False(text.Contains("<style", StringComparison.OrdinalIgnoreCase), $"style element in {file}");
        }
        Assert.DoesNotContain("importmap", IndexHtml);
    }

    [Fact]
    public void Scripts_referenced_by_the_page_exist_as_files()
    {
        foreach (Match src in ScriptSrc().Matches(IndexHtml))
        {
            var path = src.Groups[1].Value;
            Assert.DoesNotContain("//", path);
            if (!path.StartsWith("_framework/"))
                Assert.True(File.Exists(Path.Combine(Site, "wwwroot", path)), $"{path} is missing");
        }
        Assert.True(File.Exists(Path.Combine(Site, "wwwroot", "js", "passkeys.js")));
    }

    [Fact]
    public void Token_is_never_written_to_browser_storage()
    {
        foreach (var file in SourceFiles("*.razor", "*.cs", "*.js", "*.html"))
        {
            var text = File.ReadAllText(file);
            Assert.False(BrowserStorage().IsMatch(text), $"browser storage used in {file}");
            Assert.DoesNotContain("document.cookie", text);
        }
    }

    // localStorage.setItem(...), sessionStorage["x"], or the name passed to JS interop ("localStorage.setItem")
    [GeneratedRegex(@"\b(local|session)Storage\s*[.\[""]")]
    private static partial Regex BrowserStorage();

    [GeneratedRegex("<meta http-equiv=\"Content-Security-Policy\" content=\"([^\"]+)\"")]
    private static partial Regex CspMeta();

    [GeneratedRegex(@"<script(?![^>]*\bsrc=)[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex InlineScript();

    [GeneratedRegex("<script[^>]*\\bsrc=\"([^\"]+)\"", RegexOptions.IgnoreCase)]
    private static partial Regex ScriptSrc();
}
