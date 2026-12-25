# Acolher · Psychology Clinic

**Live demo:** https://greghiapm.github.io/clinic-site/ · Booking API: [clinic-api](https://github.com/greghiapm/clinic-api)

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

The site reads available times from, and saves bookings to, [clinic-api](https://github.com/greghiapm/clinic-api)
when `Api:Url` is set in `src/ClinicSite/wwwroot/appsettings.json`:

```json
{ "Api": { "Url": "https://acolher-api-en-7ucm.onrender.com" } }
```

> The URL above is the intended Render service name from clinic-api's `render.yaml`. **It must match the URL of the
> deployed API**: after deploying clinic-api, replace it with the address Render shows for the service, and put the
> same origin in `connect-src` of the Content-Security-Policy in `wwwroot/index.html` (a test checks that they match).

- **With the URL:** the booking goes to the API's database and the patient gets a protocol and an access code.
  If the API fails, the site says so and lets the user try again; it never pretends the booking went through.
- **Without the URL:** simulated schedule. Some slots show as taken and no data leaves the browser.

With the API connected, clinic staff use the **dashboard** at `/dashboard` to see sessions by day and cancel them.
Each psychologist signs in with a **passkey** (fingerprint, face or screen lock; no username to type) or, as an
alternative, with a username and password; sees only their own schedule and marks the dates and times when they're
unavailable (time off), which then disappear from the booking screen; the admin sees everyone and can filter by
psychologist. Under **Account security** each user adds or removes their own passkeys and can **sign out of all
devices**. Cancelling a session, reopening time off and managing passkeys ask the user to confirm it's them (passkey
or password) when the last sign-in was more than 10 minutes ago, and then repeat the action. Passwords live in the
API, which also enforces the restrictions. The screen refreshes itself every 15 seconds, and signs out after
15 minutes without activity.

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
  Services/DashboardApi.cs             staff routes of clinic-api (sign-in, passkeys, reauthentication)
  Services/WebAuthn.cs                 passkeys through the browser's WebAuthn API (wwwroot/js/passkeys.js)
  Services/IdleTimer.cs                automatic sign-out after 15 minutes without activity
  Components/ConfirmIdentity.razor     "please confirm it's you" dialog (passkey or password)
  Services/ScheduleOccupancy.cs        occupancy of the simulated schedule
  Services/Formats.cs                  US English dates, times and BRL prices
  Models/                              service, professional, booking request with validation
  Data/ClinicData.cs                   clinic content (same ids as the API seed)
  wwwroot/js/site.js                   the page's only script besides Blazor's (no inline scripts)
tests/ClinicSite.Tests/                rule, API client and Content-Security-Policy tests (xUnit)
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

On every push to `main`, GitHub Actions (`.github/workflows/deploy.yml`) runs the tests, fails on any package with a
known vulnerability, scans the whole history for secrets (gitleaks), publishes the app and deploys it to GitHub Pages,
setting the base path from the repository name and removing the development API from the Content-Security-Policy.
Dependabot (`.github/dependabot.yml`) watches the NuGet packages and the GitHub Actions, which are pinned by commit.
In the repository, under **Settings → Pages**, choose **Source: GitHub Actions**.

## Security

The site is static (GitHub Pages) and talks to clinic-api on another domain. Item by item, how it follows the
security standard used across these projects (based on OWASP Top 10:2025, OWASP ASVS 5.0 level 2,
NIST SP 800-63B-4 and the LGPD); the server-side half is in [clinic-api](https://github.com/greghiapm/clinic-api#security).

1. **Sign-in.** "Sign in with a passkey" is the main button (WebAuthn through `wwwroot/js/passkeys.js`, a module
   file, not an inline script); the password is the alternative, with the hint "15 characters or more" and no
   composition rules. The API checks breached passwords, locks an account after 10 wrong passwords and requires
   user verification on passkeys.
2. **Least privilege.** The page only hides what the user can't use; every permission is checked by the API on each
   request and each record.
3. **Session.** The token is kept **only in memory** (never in `localStorage`, `sessionStorage` or cookies; a test
   checks the sources), so reloading the page or closing the tab signs out. "Sign out" ends the session on the API
   too, "Sign out of all devices" ends every session of the user, and 15 minutes without activity sign the page out,
   with a warning a minute before. When the API asks for a recent authentication, a dialog asks for the passkey or
   password and then repeats the action.
4. **Transport and secrets.** GitHub Pages serves the site over HTTPS (and sends HSTS for `github.io`). The site has
   no secrets: `wwwroot/appsettings.json` only holds the API's public address.
5. **Security log.** Kept by the API (sign-ins, lockouts, passkeys, cancellations).
6. **Code and dependencies.** Exact package versions; the deploy fails on any known vulnerable package; gitleaks on
   the whole history; Dependabot for NuGet and GitHub Actions.
7. **Configuration.** Content-Security-Policy in a `<meta http-equiv>` tag (GitHub Pages can't send headers):
   `default-src 'self'; script-src 'self' 'wasm-unsafe-eval'; style-src 'self'; img-src 'self' data:;
   connect-src 'self' https://acolher-api-en-7ucm.onrender.com; object-src 'none'; base-uri 'self'; form-action 'self'`.
   `'wasm-unsafe-eval'` is what browsers need to compile .NET's WebAssembly; it doesn't allow JavaScript `eval`.
   Styles don't need `'unsafe-inline'`: the site has no inline styles, and Blazor only changes styles through the
   DOM (which the CSP allows). There are no inline scripts: the old scroll helper moved to `js/site.js`, and the
   Blazor import map (an inline script) was turned off, so `blazor.webassembly.js` and `dotnet.js` keep plain names
   while the rest of `_framework` stays fingerprinted and integrity-checked. `404.html` is a copy of `index.html`, so
   it has the same policy. `<meta name="referrer" content="no-referrer">` too. Tests check all of this.
8. **Backups.** Nothing to back up on the site; the data lives in the API.
9. **LGPD.** The booking form asks for consent and sends only what the booking needs; in the demo without the API no
   data leaves the browser.

### Configuration

| Where | What |
| --- | --- |
| `src/ClinicSite/wwwroot/appsettings.json` | `Api:Url`, the API's address (public, not a secret) |
| `src/ClinicSite/wwwroot/index.html` | the same origin in the CSP's `connect-src` |
| Render → Environment for `acolher-api-en` | `Passkeys__RpId` = `greghiapm.github.io` and `Passkeys__Origins__0` = `https://greghiapm.github.io` (already in clinic-api's `render.yaml`), and `Cors__Origins__0` = `https://greghiapm.github.io` |

### Limits

- **Headers GitHub Pages can't send:** `frame-ancestors` and `X-Frame-Options` don't work from a meta tag, so
  `js/site.js` hides the page when another site frames it (a weaker protection than the header). The other
  response headers (`X-Content-Type-Options`, `Permissions-Policy`...) are GitHub's.
- **Shared origin:** every GitHub Pages project of the account lives on `https://greghiapm.github.io`, so they share
  the CSP's `'self'`, the passkeys' RP ID and the browser's same-origin protections. A real clinic would use its own
  domain.
- **Free plan:** the API's database is erased when the service restarts or sleeps, and the passkeys go with it; sign
  in with the password and add the passkey again.
- **Cache:** with the import map turned off, `blazor.webassembly.js` and `dotnet.js` aren't fingerprinted, so for up
  to 10 minutes after a deploy (GitHub Pages' cache) a browser may combine them with older files.
- **No browser tests or pentest/DAST:** the interface is checked by the build, the unit tests and review; TLS is
  controlled by GitHub.
