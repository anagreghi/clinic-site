using ClinicSite;
using ClinicSite.Data;
using ClinicSite.Services;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IWebAuthn, BrowserWebAuthn>();
builder.Services.AddTransient<IdleTimer>();
builder.Services.AddSingleton<IScheduleOccupancy>(new SimulatedOccupancy());
builder.Services.AddSingleton(sp => new ScheduleService(
    sp.GetRequiredService<TimeProvider>(),
    sp.GetRequiredService<IScheduleOccupancy>(),
    ClinicData.Services,
    ClinicData.Professionals));

// with Api:Url in wwwroot/appsettings.json bookings go to clinic-api; without it, a simulated schedule is used
var apiUrl = builder.Configuration["Api:Url"];
if (string.IsNullOrWhiteSpace(apiUrl))
{
    builder.Services.AddSingleton<IOnlineSchedule, SimulatedSchedule>();
    builder.Services.AddSingleton(new DashboardApi(null));
}
else
{
    var http = new HttpClient
    {
        BaseAddress = new Uri(apiUrl.TrimEnd('/') + "/"),
        // on Render's free plan the first call can take about a minute (cold start)
        Timeout = TimeSpan.FromSeconds(120),
    };
    builder.Services.AddSingleton<IOnlineSchedule>(sp => new ScheduleApi(http, sp.GetRequiredService<ScheduleService>()));
    // the staff token lives in this object's memory only: never in localStorage or sessionStorage
    builder.Services.AddSingleton(sp => new DashboardApi(http, sp.GetRequiredService<IWebAuthn>()));
}

await builder.Build().RunAsync();
