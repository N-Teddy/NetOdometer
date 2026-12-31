# NetOdometer

An odometer for your internet connection. NetOdometer sits in the Windows tray and shows how much data this PC has used: on each Wi-Fi network, in each program, and overall.

![The dashboard in dark mode, with made-up data](docs/dashboard-dark.png)

## What it does

- **Counts per network.** Home, office and phone hotspot each get their own total, and there is one for everything together. Wired and mobile connections count too.
- **Shows history** by day, week, month and year. Click a bar to look closer.
- **Shows which programs** used the data.
- **Shows live speed**, and the drums turn as data flows.
- **Warns you** at 80% and 100% of a monthly limit you set for a network.
- **Starts with a past.** Windows already keeps up to about two months of usage records. NetOdometer imports them on first run, then keeps its own copy for good.

It needs no administrator rights, and nothing leaves your PC.

![The dashboard in light mode with a monthly limit, with made-up data](docs/dashboard-light.png)

## Run it

You need Windows 10 (version 2004) or 11, and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) to build.

```powershell
git clone https://github.com/N-Teddy/NetOdometer.git
cd NetOdometer
dotnet publish src/NetOdometer -c Release -o artifacts/app
.\artifacts\app\NetOdometer.exe
```

The first run turns on "Start with Windows". You can turn it off in Settings (the gear). Closing the window keeps NetOdometer counting; use the tray icon to open it again or exit.

To try it with made-up data, run `NetOdometer.exe --demo`.

## What the figures mean

- They cover **this PC only**. Other devices talk to the router directly, so no app on this PC can count them.
- They cover **everything sent and received over the network**, including traffic that stays at home, such as copying files to another PC. Windows does not record the two separately.
- VPN traffic counts once, on the Wi-Fi or wired connection that carries it. NetOdometer skips the virtual adapters that common VPNs add.
- 1 GB is 1,000 MB, as on most data plans. Windows Settings may divide by 1,024 and show slightly smaller numbers.
- "Not identified by Windows" is traffic that Windows recorded without naming a program.

History is stored in `%LOCALAPPDATA%\NetOdometer\usage.db`. Delete that file while the app is closed to start over.

## Develop

```powershell
dotnet test --project tests/NetOdometer.Tests
dotnet run --project src/NetOdometer -- --demo
```

| Folder | Contents |
|---|---|
| `src/NetOdometer.Core` | Reading Windows' records, the SQLite history, periods, limits |
| `src/NetOdometer` | The WPF window, tray icon and drawn controls |
| `tests/NetOdometer.Tests` | Tests for the core |

## Licence

[MIT](LICENSE)
