using Microsoft.JSInterop;

namespace ClinicSite.Services;

/// <summary>The browser's passkey API (WebAuthn). Replaced by a fake in the tests.</summary>
public interface IWebAuthn
{
    Task<bool> IsSupportedAsync();

    /// <summary>Asks the browser for a new passkey for the API's options; returns the answer as JSON.</summary>
    Task<string> CreateAsync(string optionsJson);

    /// <summary>Asks the browser to sign the API's challenge with an existing passkey; returns the answer as JSON.</summary>
    Task<string> GetAsync(string optionsJson);
}

/// <summary>The passkey wasn't used: cancelled, timed out, or not available on this device.</summary>
public sealed class PasskeyNotUsedException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>Calls <c>navigator.credentials</c> through the <c>js/passkeys.js</c> module (no inline script).</summary>
public sealed class BrowserWebAuthn(IJSRuntime js) : IWebAuthn, IAsyncDisposable
{
    private IJSObjectReference? _module;

    public async Task<bool> IsSupportedAsync()
    {
        try
        {
            return await (await ModuleAsync()).InvokeAsync<bool>("isSupported");
        }
        catch (JSException)
        {
            return false;
        }
    }

    public Task<string> CreateAsync(string optionsJson) => CallAsync("create", optionsJson);

    public Task<string> GetAsync(string optionsJson) => CallAsync("get", optionsJson);

    private async Task<string> CallAsync(string function, string optionsJson)
    {
        try
        {
            return await (await ModuleAsync()).InvokeAsync<string>(function, optionsJson);
        }
        catch (JSException e)
        {
            // NotAllowedError: cancelled or timed out; InvalidStateError: this device already has a passkey here
            throw new PasskeyNotUsedException(e.Message.Contains("InvalidStateError", StringComparison.Ordinal)
                ? "This device already has a passkey for your account."
                : "The passkey wasn't used. Please try again or use your password.", e);
        }
    }

    private async Task<IJSObjectReference> ModuleAsync() =>
        _module ??= await js.InvokeAsync<IJSObjectReference>("import", "./js/passkeys.js");

    public async ValueTask DisposeAsync()
    {
        if (_module is not null)
            await _module.DisposeAsync();
    }
}
