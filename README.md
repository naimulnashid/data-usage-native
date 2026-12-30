# <img src="src/DataUsage.App/Assets/app-icon.svg" alt="Data Usage app icon: three ascending blue bars on a black tile" width="40" height="40" align="absmiddle"> Data Usage (native)

[![CI](https://github.com/naimulnashid/data-usage-native/actions/workflows/ci.yml/badge.svg)](https://github.com/naimulnashid/data-usage-native/actions/workflows/ci.yml)
[![Latest release](https://img.shields.io/github/v/release/naimulnashid/data-usage-native)](https://github.com/naimulnashid/data-usage-native/releases/latest)
[![Website](https://img.shields.io/badge/website-live-2F80ED)](https://data-usage-native-site.vercel.app/)
[![MIT license](https://img.shields.io/github/license/naimulnashid/data-usage-native)](LICENSE)

A native Windows app that keeps a **permanent history of how much data each
app on this PC uses**. Windows already measures it (Settings → Network &
Internet → Data usage) but keeps only a month or two, and a Windows reset
erases even that. This app copies it out through the day into a database on
another drive, so the history survives.

Built with WinUI 3 on .NET 10. Local only: no server, no account, and no
network calls unless you connect Android phones. For those, this repository
also holds **Data Usage Reporter**, a small Android app that sends a phone's
own per-app usage here through an encrypted cloud inbox.

> **Status:** in active development, built for my own setup. Updates can change the database format, so back up the data folder before updating. It needs administrator approval once for its scheduled tasks, and a data folder off the Windows drive (by default `D:\PersistentData\data-usage-native`).

## Tour and screenshots

[![Watch the tour: the overview with all-time, 30-day, 7-day and today's totals above the daily trend, under a play button](docs/tour.webp)](https://data-usage-native-site.vercel.app/#tour)

**[Watch the tour](https://data-usage-native-site.vercel.app/#tour)** (1:51, narrated, with captions).

Every page, top to bottom, in the dark theme and the light one. **Every number
is invented**, as in the tour: the history comes from `datausage demo-data`, and the pictures
from `scripts\Capture-Views.ps1` (see [Development](#development)). Each image
follows your GitHub theme.

<details open>
<summary><b>Overview</b>: totals, trend, activity, by day of week and by month, daily by app, hour of day, the split, where it went</summary>

<picture>
  <source media="(prefers-color-scheme: light)" srcset="docs/screenshots/overview-light.webp">
  <img src="docs/screenshots/overview.webp" alt="The overview, top to bottom: all-time, 30-day, 7-day and latest-day totals; the daily trend with points on spike days; the six-month activity heat map; the average day by day of week and by month, side by side; daily usage by app with its 30-day range menu; hour of day; qBittorrent against everything else; and Wi-Fi against wired with each network on a ring">
</picture>

</details>

<details>
<summary><b>Activity</b>: the full history as a heat map, in 26-week blocks</summary>

<picture>
  <source media="(prefers-color-scheme: light)" srcset="docs/screenshots/activity-light.webp">
  <img src="docs/screenshots/activity.webp" alt="The Activity page: every day held as a heat map in 26-week blocks on one colour scale, with outlined days that were never collected">
</picture>

</details>

<details>
<summary><b>By App</b>: the top 10 as download/upload bars, and every app in a table or a grid</summary>

<picture>
  <source media="(prefers-color-scheme: light)" srcset="docs/screenshots/by-app-light.webp">
  <img src="docs/screenshots/by-app.webp" alt="The By App page: the ten largest apps as stacked download and upload bars, above the search box and a sortable table of every app with sent, received, total and records, and the Table and Grid switch">
</picture>

</details>

<details>
<summary><b>App detail</b>: daily usage, by day of week and by month, hour of day, by network</summary>

<picture>
  <source media="(prefers-color-scheme: light)" srcset="docs/screenshots/app-detail-light.webp">
  <img src="docs/screenshots/app-detail.webp" alt="Microsoft Edge's page: its totals, daily usage with the heaviest day in its subtitle and a range menu, its activity heat map, hour of day, its average day by day of week and by month, traffic by network, the three programs merged into it, and the raw identities behind it">
</picture>

</details>

<details>
<summary><b>Sync Status</b>: last run, run history with errors, and both scheduled tasks</summary>

<picture>
  <source media="(prefers-color-scheme: light)" srcset="docs/screenshots/sync-status-light.webp">
  <img src="docs/screenshots/sync-status.webp" alt="The Sync Status page: the last successful run, rows stored and the last backup; the run history with one failed run; and the two scheduled tasks with their last and next runs">
</picture>

</details>

<details>
<summary><b>A phone</b>: the same pages in its own accent, and the app that reports it</summary>

<picture>
  <source media="(prefers-color-scheme: light)" srcset="docs/screenshots/phone-light.webp">
  <img src="docs/screenshots/phone.webp" alt="A phone's overview in green: totals, trend, activity, hour of day, by day of week and by month, daily by app, Wi-Fi against mobile data, and tethering kept apart">
</picture>

**Data Usage Reporter** on the phone: first launch, syncing on its own, and its
settings, dark or light from the button at its top right. Everything shown is
invented too.

<p>
  <picture><source media="(prefers-color-scheme: light)" srcset="docs/screenshots/android-reporter-setup-light.webp"><img src="docs/screenshots/android-reporter-setup.webp" width="32%" alt="Data Usage Reporter on first launch: not set up yet, a Grant usage access button, and the fields for the PC's address and token"></picture>
  <picture><source media="(prefers-color-scheme: light)" srcset="docs/screenshots/android-reporter-status-light.webp"><img src="docs/screenshots/android-reporter-status.webp" width="32%" alt="Data Usage Reporter working: synced 12 minutes ago, every 6 hours on Wi-Fi only, with a Sync now button"></picture>
  <picture><source media="(prefers-color-scheme: light)" srcset="docs/screenshots/android-reporter-inbox-light.webp"><img src="docs/screenshots/android-reporter-inbox.webp" width="32%" alt="Data Usage Reporter's lower half: the cloud inbox on with the PC's key, the PC's address folded to one line, the background sync interval, the mobile data switch, and Full resync"></picture>
</p>

</details>

## Features

- **Overview**: all-time, 30-day, 7-day and latest-day totals (up and down);
  the daily trend with the heaviest day and days well above trend marked; a
  six-month activity heat map (Expand for the full history); the average day
  hour of day; by day of week and by month (averages over collected days,
  never totals); daily traffic by app, its legend linking to each app; an optional "one app vs everything else" split; and
  **where it went**: Wi-Fi against wired, and each network on a ring.
- **By App**: the top 10 as download/upload bars, and every app as a table or a
  grid of cards, sortable either way, with a search that also finds the apps folded away or hidden
  (`/` or Ctrl+F). Hide an app you do not want listed, or merge one app into
  another (and separate it again). Apps with enough history open a detail
  page: daily usage, an activity heat map, hour of day, by day of week and by month, by network, the
  programs merged into it, and the raw identities behind it.
- **Sync Status**: whether collection is actually running, what failed in the
  last week, the run history, and the two scheduled tasks as Windows reports
  them. The sidebar marks a device that needs attention.
- **Every page covers all history**; Daily by app, an app's Daily usage and By
  day of week each have a 7d / 30d / 90d / All menu, opening on 30d.
- **Names Windows would show**: versioned install folders, store package
  versions and service names fold into one app each, and the detail page lists
  what was merged.
- **The tray icon** keeps the latest day's traffic in its tooltip, and its menu
  follows the app's light or dark theme. Notifications when a collection fails
  or stalls.
- **Light or dark** in one click, browser-style zoom from 50% to 200%, and keys
  to go back and to switch devices.
- **Android phones**, optional: phones running **Data Usage Reporter**
  ([`android/`](android), Android 8.0 or newer, no root, no dependencies)
  upload through an end-to-end encrypted cloud inbox, which this app empties
  on every collector run. **Add a phone…** in the settings menu sets one up. A sidebar then lists this PC and each phone, and a
  phone gets the same pages: Wi-Fi against mobile data, its apps, and a Sync
  Status that says how long it can stay away before Android deletes anything.
  Tethering is shown apart and never added to any total, because a PC
  tethering off the phone records the same bytes.

## Installation and getting started

Windows 10 (version 2004 or later) or Windows 11, x64. Windows asks for
administrator approval once, to register the scheduled tasks.

**From a release** (nothing else to install): download
`DataUsage-<version>-win-x64.zip` from
[Releases](https://github.com/naimulnashid/data-usage-native/releases), extract
it, and in that folder run:

```powershell
powershell -ExecutionPolicy Bypass -File .\Install.ps1
```

**From source**: needs the [.NET 10 SDK](https://dotnet.microsoft.com/download)
(`global.json` pins 10.0.100 or a later feature band). From the root of a clone:

```powershell
powershell -ExecutionPolicy Bypass -File scripts\Install.ps1
```

Either way it installs a self-contained build to `%LOCALAPPDATA%\Programs\Data Usage`,
adds **Data Usage** to the Start menu and to **Settings → Apps → Installed
apps** (and Control Panel's Programs and Features), sets the data folder
(`-DataDir`, default `D:\PersistentData\data-usage-native`; with no `D:` drive
the app asks on first run), and registers two scheduled tasks. It prints each
step as it goes, and does not open the app when it finishes: start **Data
Usage** from the Start menu.

**Keep the data folder off the Windows drive**, ideally in a folder a cloud
client backs up: that is what makes the history survive a reset.

**Uninstall** from Installed apps, or `Install.ps1 -Uninstall`. Your
history is never deleted.

**After a Windows reset**, reinstall with `-DataDir` pointing at the same
folder. Everything collected before the reset is still there.

### Add an Android phone (optional)

Android keeps about 90 days of per-app usage, and only an app on the phone can
read it. **Data Usage Reporter** does, and sends it to this PC through a **cloud
inbox**, so the phone can report from any network and while the PC is off.

**The inbox cannot read what it holds.** The phone seals each upload to a key
only this PC has (P-256 ECDH, AES-256-GCM) and mixes a token into the key
derivation, so the inbox cannot forge one either. It sees an upload's size, its
time and the phone's random id.

**1. Create the inbox, once.** It is one Edge Function and two tables on
[Supabase](https://supabase.com/)'s free tier. Create a project, run
`supabase/migrations/*.sql` in order in its SQL editor, then deploy the function
with JWT verification off (it checks its own tokens):

```bash
supabase functions deploy inbox --no-verify-jwt
```

**2. Connect this PC, once.** In the app, open the settings menu, **Add a
phone…**, and enter the inbox's address
(`https://<project>.supabase.co/functions/v1/inbox`). The app creates this PC's
key and tokens in a folder of their own, then gives you a line of SQL to run in
the same editor; it holds SHA-256 digests only. **Back that folder up**: without
the key, anything still in the inbox cannot be opened.

**3. Set up each phone.** Install the `data-usage-reporter-<version>.apk`
attached to the newest [release](https://github.com/naimulnashid/data-usage-native/releases)
that carries one. Its big button walks through what is missing: press **Grant
usage access** first (Android never prompts for it, and without it the app sees
only its own traffic). With the phone on the
same network as the PC and **Add a phone…** open, enter the address and token it
shows, then press **Set up from the PC** under Cloud inbox. Both screens show the
same key fingerprint. Press **Sync now** once, and leave it: it syncs every 6
hours on unmetered networks, both adjustable.

The window answers the phone only while it is open. If the phone cannot reach
the PC, allow Data Usage through Windows Firewall on **private** networks.

- **Xiaomi's MIUI** refuses `adb install` unless Developer options → **Install
  via USB** is on; copying the APK over and opening it in the file manager works.
- **Android 9 and older** also needs **Grant phone permission**: those versions
  read mobile data per SIM.
- **Uninstalling the app** forgets the phone's id, so a reinstalled one appears
  as a second phone. After it has synced once, `datausage merge-phone` lists the
  phones and folds the old one into the new.
- **Never add a phone's total to the PC's**: a PC tethering off the phone has
  counted those bytes already.

## Configuration

No configuration file is needed; everything below has a default.

**The data folder** (`-DataDir` at install, or the folder chosen on first run)
holds everything that must survive a reset:

| Path | What it is |
|---|---|
| `live\data-usage.db` | The working SQLite database, unless `LiveDir` puts it elsewhere. |
| `data-usage.db` | A consistent backup, rewritten after each collection. **Restore from this one.** |
| `logos\` | App logos, named after the app (`Bitwarden.svg`). A phone's are in `logos\<phone>\`, for example `logos\pixel-8\`. |
| `settings.json` | `DeviceLabel` (the name on the overview) and `SplitApp` (the app shown against everything else), both set from **This PC…** in the settings menu; `Inbox`, the phones' cloud inbox, set by **Add a phone…**; `ReadEveryHours` (1, 3, 6, 12 or 24), set by **Read Windows' usage**; and `LiveDir`, set by `datausage move-live`. |

**If a sync client watches the data folder**, keep the working database out of
its sight. Nothing is gained by uploading it, and reading it mid-write can only
do harm; the backup is what a sync client should have. Exit the app, then:

```powershell
datausage move-live D:\DataUsageNative-live
```

It copies the database, checks that every row matches, then switches over and
says where the old copy is. `datausage move-live --default` moves it back.

**A missing working database is restored from the backup**, never started
empty, and a backup is never replaced by a much shorter history.

**The local folder**, `%LOCALAPPDATA%\Data Usage Native`, holds what is cheap
to lose:

| Path | What it is |
|---|---|
| `location.json` | Which data folder to use. `Install.ps1` writes it. |
| `app-settings.json` | Theme, zoom, By App's table or grid, tray and notification choices. |
| `logs\` | The collector's logs. |
| `logo-cache\` | Logos at the size they are shown, remade when missing. |

**The phones' key folder** (optional, by default `DataUsageNative-keys` at the root
of the data folder's drive) holds `inbox-key.pem` and `inbox-tokens.json`. It is
kept out of the data folder, which is meant to be synced to a cloud, and only
you can read it. An existing key is connected from the CLI:

```powershell
datausage inbox --url https://<project>.supabase.co/functions/v1/inbox --key D:\keys\inbox-key.pem
```

Two environment variables move both folders, for demo or test runs:
`DATAUSAGE_DATA_DIR` (the data folder) and `DATAUSAGE_LOCAL_DIR` (the local
folder). Set both, or a demo run writes into your real preferences.

## Usage

- **Sync now** (top bar or tray) collects immediately; otherwise the collector
  runs every 15 minutes and reads Windows' database every six hours.
- **Choose how often it reads**: the settings menu, **Read Windows' usage**, from
  every hour to every 24. Fresher figures cost more writing: each read copies about
  100 MB and writes a full backup.
- **Choose a range** for a daily chart from the menu at its top right.
- **Rename an app, or change its colour**: the "..." beside its name (hover a
  table row or card, or on the app's own page), then **Rename or recolour…**.
  Pick a colour or type its hex code; "Default colour" goes back. Both are
  stored with the history.
- **Hide or merge an app**: the same "..." on By App. A hidden app leaves By
  App and nothing else, so every total still counts it; **Show N hidden** lists
  them again. A merged app is counted as part of the other everywhere, and that
  app's **Merged apps** card has a Separate button to undo it.
- **Table or grid** on By App: the switch at the top right of the Apps card.
- **Search** on By App: type in the box above the list, or press `/` or
  Ctrl+F to reach it; Esc clears it, and a click elsewhere leaves it.
- **Click a Top 10 bar or a card** to open that app's page; **Backspace** or
  **Alt+Left** goes back.
- **Switch device** with **Alt+1** (this PC), **Alt+2** and so on, in the
  sidebar's order. Settings, **Keyboard shortcuts** lists every key.
- **Dark or light**: the sun/moon button in the top bar. Settings, **Theme** also
  has Use Windows setting.
- **Logos**: in the "..." menu choose **Set logo…** (or **Remove logo**), or
  drop an image on the app's name or card. Files dropped into the data folder's `logos\` work too.
- **Zoom** like a browser: **Ctrl+Plus**, **Ctrl+Minus**, **Ctrl+mouse wheel**,
  **Ctrl+0** to reset (remembered). Also in the settings menu.
- **Tray**: closing the window keeps the app in the notification area.
  Right-click it for Sync now, the options and Exit. The icon is a small
  process of its own (about 15 MB of private memory on the author's PC,
  measured 2026-11-11); the window is another, which ends when it closes and
  gives its memory back. Notifications come from the tray icon, so they need
  it running.
- **Start at login**: settings menu or tray. It starts straight to the tray.
- **Light or dark**: Settings > Theme, or follow Windows' setting.

The app always opens maximised.

**Why the total can differ from Windows'**: Windows' Data usage page shows
**one network at a time**. The totals here cover every network, so they are
higher whenever the PC has used more than one. The per-network rows under
"Where it went" are the figures to compare.

## Tech stack and architecture

- **App**: WinUI 3 (Windows App SDK) on .NET 10, built in code rather than
  XAML, on the Onyx design system (its tokens, type scale, charts, heat map,
  pager, skeletons and tray menu); charts are drawn on XAML shapes. H.NotifyIcon for the tray, Svg.Skia
  for SVG logos, Geist for type. One exe runs as separate processes: the
  tray icon, which never loads WinUI; the window (`DataUsage.exe
  --dashboard`), which the tray starts; and each collector run
  (`--collect`).
- **Core**: SRUM read through Windows' own ESE engine (`esent.dll`, via
  ManagedEsent), so no third-party parser; SQLite (Microsoft.Data.Sqlite) for
  the history.
- **CLI**: `datausage`, for collection, a report, the demo history and checks.
- **Phone app** (`android/`): Kotlin on Android's public `NetworkStatsManager`,
  with no dependencies at all. **Inbox** (`supabase/`): one Edge Function.

```mermaid
flowchart TD
  C["Data Usage Native Collector<br/>every 15 min, not elevated"] --> S["Data Usage Native Snapshot<br/>the one elevated step: esentutl /vss"]
  S --> R["Journal replay on the copy, then ESE reads the network table"]
  C --> N["The network the PC is on, every run"]
  R --> DB[("live\data-usage.db<br/>the working database")]
  N --> DB
  DB --> B[("data-usage.db<br/>the backup")]
  DB --> A["The app: pages, charts, tray"]
  P["Data Usage Reporter<br/>on each phone, every 6 hours"] -->|sealed to this PC's key| I["Cloud inbox<br/>cannot read it"]
  I --> C
```

- **Data Usage Native Collector** runs every 15 minutes, unelevated and without
  a window. It records which network the PC is on, and every six hours
  (or as often as you choose) reads
  Windows' usage database (SRUM) into the history, then writes a consistent
  backup beside it.
- **Data Usage Native Snapshot** is the one step that needs Administrator: a
  shadow copy of the locked SRUM file. It runs only Windows' own `cmd.exe` and
  `esentutl.exe`, with arguments fixed when you approved the install. The
  collector starts it on demand; no prompt appears.

## Security and privacy

- **Where data lives**: the history, its backup, the logos and the device
  settings are in the data folder you chose; preferences and logs in
  `%LOCALAPPDATA%\Data Usage Native`. None of it is encrypted, so anyone who
  can read the data folder can read which apps used the network and when.
- **Nothing leaves the PC**: the app has no account and sends no telemetry.
  Without phones it makes no network calls at all. With phones, it calls the
  cloud inbox to fetch their uploads, which are sealed to this PC's key
  (ECDH P-256, HKDF-SHA256, AES-256-GCM) so the inbox stores only ciphertext;
  it sends nothing of the PC's. **Add a phone…** also answers phones on your home
  network while it is open: one address, behind a token, giving out only the
  inbox's address and this PC's public key. A cloud client you point at the data folder is
  the only other copy that leaves, and that is your choice.
- **No credentials**: there is nothing to sign in to. The phones' inbox key
  and tokens, when used, live in a folder only you can read, outside the data
  folder. A phone stores the inbox's address, this PC's public key and the token
  in the app's private storage, and no usage.
- **Privileges**: only the snapshot task runs as Administrator, and it runs
  nothing but Windows' own `cmd.exe` and `esentutl.exe` with fixed arguments;
  the app, the collector and anything you can edit run as you. The snapshot
  folder is created with an ACL that only SYSTEM and Administrators can write.
- **Known limitations**: the database is unencrypted, and Windows' task
  scheduler and SRUM are internals that a future Windows may change.

To report a vulnerability, see [SECURITY.md](SECURITY.md).

## Development

From the root of a clone, in PowerShell 7 (`pwsh`):

```powershell
dotnet build DataUsageNative.slnx
dotnet test --project tests\DataUsage.Core.Tests\DataUsage.Core.Tests.csproj
dotnet run --project src\DataUsage.Cli -- stats           # totals and top apps
dotnet run --project src\DataUsage.Cli -- demo-data demo-data   # an invented history
```

**The screenshots** are captured from that demo history with the Debug build:

```powershell
dotnet build src\DataUsage.App\DataUsage.App.csproj -c Debug -p:Platform=x64
& scripts\Capture-Views.ps1 -Views 'overview=overview,0' -FullPage 1440
```

`Capture-Views.ps1` writes PNGs to `screenshots\` (git-ignored); the README's
copies are those as WebP (`ffmpeg -i <png> -c:v libwebp -quality 92 <webp>`),
in `docs/screenshots/`, dark and `-light`. The demo's own theme is `Theme` in
`demo-data\local\app-settings.json`.

`dotnet run --project src\DataUsage.Cli -- read-srum <snapshot> --csv <SrumECmd csv>`
checks the SRUM reader field by field against
[SrumECmd](https://ericzimmerman.github.io/)'s output for the same file.

**The phone app** builds from `android\`, with a JDK as `JAVA_HOME` (Android
Studio's bundled one works):

```powershell
cd android; .\gradlew.bat assembleDebug
```

A release build is signed only when `android\local.properties` has a
`signing.properties` line naming a properties file with `storeFile`,
`storePassword`, `keyAlias` and `keyPassword`; see
[`android/app/build.gradle.kts`](android/app/build.gradle.kts). Its three images
above come from an emulator, never a real phone:

```powershell
node scripts\Capture-Phone.mjs
```

**The inbox function's tests** run it with its database stubbed:

```powershell
node --test supabase/functions/inbox/index.test.mjs
```

A **release build** is what `scripts\Install.ps1` publishes: a self-contained
`dotnet publish` of `src\DataUsage.App` in Release, into `publish\DataUsage`.

## Contributing, license and support

Issues and pull requests are welcome; see [CONTRIBUTING.md](CONTRIBUTING.md).
Please leave your own usage data and network names out of reports.

Released under the [MIT](LICENSE) license. Geist is © Vercel, under the SIL
Open Font License (`src/DataUsage.App/Assets/Fonts/OFL.txt`). The line icons are
[Lucide](https://lucide.dev)'s (`src/DataUsage.App/Assets/Lucide-LICENSE.txt`).

Questions and bug reports go to the
[issue tracker](https://github.com/naimulnashid/data-usage-native/issues).
