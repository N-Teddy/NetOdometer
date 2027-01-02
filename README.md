# NetOdometer

An odometer for your internet connection. NetOdometer shows how much data the device it runs on has used: on each network, in each app, and overall. It runs on Windows, Android phones and tablets, Android TV, Linux and macOS.

![The dashboard in dark mode, with made-up data](docs/dashboard-dark.png)

## What it does

- **Counts per network**, with one total for everything together.
- **Shows history** by day, week, month and year. Pick a bar to look closer.
- **Shows which apps** used the data, on Windows and Android.
- **Shows live speed**, and the drums turn as data flows.
- **Warns you** at 80% and 100% of a monthly limit you set for a network.
- **Speaks English, French and Spanish.** It starts in your system's language, and you can change it in Settings.

The first time it opens, a short walkthrough points out the total, the networks, the period and the chart. You can see it again from Settings.

Your usage figures never leave your device, and it needs no administrator rights. The app uses the internet for one thing: asking GitHub about once a day whether there is a new version. You can turn that off in Settings.

## Get it

Downloads for every system are on the [releases page](https://github.com/N-Teddy/NetOdometer/releases/latest).

| | Windows 10 and 11 | Android 7 and later, Android TV, Google TV, Fire TV | Linux | macOS 14 and later |
|---|---|---|---|---|
| Usage from before you installed it | About two months | As far back as Android keeps it, usually a few weeks to three months. Wired: no | No | No |
| Usage per app | Yes | Yes, on Wi-Fi and mobile data | No | No |
| Networks | Each Wi-Fi network by name, wired, mobile | Wi-Fi, mobile data, wired | Each Wi-Fi network by name, wired | Wi-Fi, wired |
| Counts while it is closed | Yes | Yes | Until the computer restarts | Until the computer restarts |

Linux and macOS keep no usage history of their own, so there NetOdometer starts at login and counts for itself.

It can't be made for iPhone and iPad, where apps can't read this history, or for Samsung, LG, Roku and Apple TVs, which don't let apps see the TV's data use.

### Windows

1. Download the file ending in `-windows-setup.exe` and open it.
2. If Windows says it protected your PC, choose **More info**, then **Run anyway**. It says that about apps without a paid certificate.
3. Choose English, French or Spanish, then follow the steps. You can choose another folder or drive. NetOdometer is then in your Start menu.

The first run turns on "Start with Windows", which you can turn off in Settings.

**If you have an unzipped copy from before version 1.2.0,** run the setup too. It closes the old copy and your history stays. You can then delete the old folder.

To remove NetOdometer, open Windows Settings, Apps, Installed apps. It asks whether to delete your history as well.

### Android phone or tablet

1. Open the `.apk` file on the device and allow the installation when Android asks.
2. In NetOdometer, tap **Open settings** and turn on usage access for it.
3. On Android 7 and 8 only, also allow the phone permission when asked. Those versions show mobile data records only to apps that can tell which SIM they belong to. Without it, NetOdometer counts mobile data itself from then on, which is less exact.

On Android 13 and later the switch can be greyed out for apps from outside the Play Store. If so, open Settings, Apps, NetOdometer, then the three-dot menu, and choose **Allow restricted settings**.

### Android TV, Google TV or Fire TV

**[Step-by-step guide for TVs](docs/install-on-tv.md)**, including what to do when the TV has no usage access screen. In short:

1. Install the **Downloader** app from the TV's app store, and allow it to install apps.
2. In Downloader, enter the address of the `.apk` from the releases page. If the TV asks what to open it with, choose **Package installer**.
3. Turn on usage access when NetOdometer asks. If that screen doesn't work on your TV, choose **Not now**, or turn it on from a computer as the guide shows.

Everything works with the remote. Newer Fire TV sticks with Amazon's Vega system can't install Android apps, so NetOdometer can't run on those.

### Linux

```sh
tar -xzf NetOdometer-*-linux-x64.tar.gz
netodometer/install.sh
```

It is then in your applications menu. Use the `linux-arm64` download on a Raspberry Pi or another ARM computer.

### macOS

Unzip the download (`arm64` for Apple silicon, `x64` for Intel) and move NetOdometer to Applications. It isn't signed with a paid Apple certificate, so macOS blocks it the first time: open System Settings, Privacy & Security, and choose **Open Anyway**.

## Update it

When there is a new version, NetOdometer shows a card with an **Update** button. Nothing is downloaded until you press it, each download is checked against the fingerprint GitHub publishes, and your history stays. Android asks you to confirm, and the first time also to let NetOdometer install apps. On a Mac the button opens the download page, and you replace the app yourself.

## What the figures mean

- They cover **this device only**. Other devices talk to the router directly, so an app here can't count them.
- They cover **everything sent and received over the network**, including traffic that stays at home, such as copying files to another computer.
- VPN traffic counts once, on the connection that carries it.
- 1 GB is 1,000 MB, as on most data plans. Your system's settings may divide by 1,024 and show slightly smaller numbers.
- Android tells apps the name of a Wi-Fi network only if they may see your location. NetOdometer doesn't ask for that, so it counts all Wi-Fi together. Recent versions of macOS hide the name too.

![The dashboard in light mode with a monthly limit, with made-up data](docs/dashboard-light.png)

## Develop

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0), and `dotnet workload install android` for the Android app.

```sh
dotnet test --project tests/NetOdometer.Tests
dotnet test --project tests/NetOdometer.UiTests
dotnet run --project src/NetOdometer.Desktop -- --demo   # Linux, macOS or Windows, with made-up data
dotnet run --project src/NetOdometer -- --demo           # the Windows app
```

Whatever you build is **NetOdometer Dev**: it has its own name, history and startup entry, and doesn't update itself, so it can run beside the released app without touching it. Its data is in folders called `NetOdometer Dev`, and on Android it is a separate app. Only the downloads are built with `-p:Official=true`, which makes the real one.

| Folder | Contents |
|---|---|
| `src/NetOdometer.Core` | The SQLite history, periods, limits and dashboard logic, shared by every version |
| `src/NetOdometer` | The Windows app (WPF) |
| `src/NetOdometer.Shared` | The dashboard for the other systems (Avalonia) |
| `src/NetOdometer.Desktop` | The Linux and macOS app |
| `src/NetOdometer.Android` | The Android and Android TV app |
| `packaging` | Scripts that make the Linux and macOS downloads and the Android signing key |
| `checks` | Scripts that use the finished apps on real systems, run by GitHub Actions |

History is stored in `usage.db`: in `%LOCALAPPDATA%\NetOdometer` on Windows, `~/.local/share/NetOdometer` on Linux and `~/Library/Application Support/NetOdometer` on macOS. Delete it while the app is closed to start over.

To release a version, set it in `Directory.Build.props` and push a tag such as `v1.2.0`. GitHub Actions builds, checks and publishes every download. The Android app has to be signed with the same key each time: `packaging/android-key.sh` makes one, and the repository secrets `ANDROID_KEY` (the base64 text) and `ANDROID_KEY_PASSWORD` hold it.

## Licence

[MIT](LICENSE). The Barlow typeface is under the [SIL Open Font License](src/NetOdometer.Shared/Assets/Fonts/OFL.txt).
