# Acolher · Psychology Clinic

**Live demo:** https://anagreghi.github.io/clinic-site/ · Booking API: [clinic-api](https://github.com/anagreghi/clinic-api)

One-page website for a **fictional** psychology clinic in Brazil, built with **C# and Blazor WebAssembly (.NET 10)**.
The C# code runs directly in the browser, so the site is published as static files on GitHub Pages, with no server.

## Features

- Single page with services, team, how it works, FAQ and contact details
- **Step-by-step online booking**: service → psychologist and session format → day and time → personal details
  - time slots generated from each psychologist's working hours, the session length and the buffer between sessions
  - at least 12 hours' notice, with the schedule open up to 21 days ahead
  - **Brazilian national holidays**, including movable ones (Carnival, Good Friday and Corpus Christi, calculated from Easter)
  - in-person-only services disable the online option
  - form validation with DataAnnotations (Brazilian phone number with area code, email, privacy consent under the LGPD, Brazil's data protection law)
  - confirmation protocol; the booked slot is removed from the schedule
- "Next available" time on each service card
- Responsive and accessible layout (keyboard navigation, `aria-*`, honours "reduce motion")
- Dates and times shown in US English (`Mon, Dec 14`, `2:00 PM`); prices stay in Brazilian reais (`R$ 180`)

## API integration

The site reads available times from, and saves bookings to, [clinic-api](https://github.com/anagreghi/clinic-api)
when `Api:Url` is set in `src/ClinicSite/wwwroot/appsettings.json`:

```json
{ "Api": { "Url": "https://acolher-api-en.onrender.com" } }
```

> The URL above is the intended Render service name from clinic-api's `render.yaml`. **It must match the URL of the
> deployed API**: after deploying clinic-api, replace it with the address Render shows for the service.

- **With the URL:** the booking goes to the API's database and the patient gets a protocol and an access code.
  If the API fails, the site says so and lets the user try again; it never pretends the booking went through.
- **Without the URL:** simulated schedule. Some slots show as taken and no data leaves the browser.

With the API connected, clinic staff use the **dashboard** at `/dashboard` to see sessions by day and cancel them.
Each psychologist signs in with a username and password, sees only their own schedule and marks the dates and times
when they're unavailable (time off), which then disappear from the booking screen; the admin sees everyone and can
filter by psychologist. Passwords live in the API, which also enforces the restrictions. The screen refreshes itself
every 15 seconds.

The site's origin must be allowed in the API's CORS settings (`Cors:Origins`).

## Tech stack

C# · .NET 10 · Blazor WebAssembly · xUnit · HTML · CSS · GitHub Actions · GitHub Pages

## Structure

```
src/ClinicSite/
  Pages/Home.razor                     the one-page site
  Pages/Dashboard.razor                clinic staff dashboard (/dashboard)
  Components/BookingForm.razor         step-by-step booking
  Services/ScheduleService.cs          time slot and booking rules
  Services/Holidays.cs                 fixed and movable holidays
  Services/OnlineSchedule.cs           schedule contract and simulated version
  Services/ScheduleApi.cs              real schedule, through clinic-api
  Services/DashboardApi.cs             staff routes of clinic-api
  Services/ScheduleOccupancy.cs        occupancy of the simulated schedule
  Services/Formats.cs                  US English dates, times and BRL prices
  Models/                              service, professional, booking request with validation
  Data/ClinicData.cs                   clinic content (same ids as the API seed)
tests/ClinicSite.Tests/                rule and API client tests (xUnit)
```

`ScheduleService` receives the clock (`TimeProvider`) and the occupancy (`IScheduleOccupancy`) through dependency
injection, so the rules can be tested with a fixed date.

## Running locally

Requires the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```bash
dotnet test                            # tests
dotnet run --project src/ClinicSite    # http://localhost:5288
```

In development the site uses the API at `http://localhost:5190` (`appsettings.Development.json`), so start
clinic-api first. To use the simulated schedule, leave `Api:Url` empty in that file.

## Deployment

On every push to `main`, GitHub Actions (`.github/workflows/deploy.yml`) runs the tests, publishes the app and
deploys it to GitHub Pages, setting the base path from the repository name. In the repository, under
**Settings → Pages**, choose **Source: GitHub Actions**.
