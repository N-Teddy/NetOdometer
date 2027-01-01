# Install NetOdometer on a TV

For Fire TV, Android TV and Google TV, including TVs with Fire TV built in, such as Hisense. You need the TV's remote and an internet connection.

It doesn't work on Samsung, LG, Roku or Apple TVs, or on newer Fire TV sticks that run Amazon's Vega system. Those can't install Android apps.

## 1. Get the Downloader app

On the TV, search the app store for **Downloader** by AFTVnews. It has an orange icon and is free.

## 2. Allow Downloader to install apps

**Fire TV**

1. Open **Settings**, then **My Fire TV**. Some TVs call it **Device & Software**.
2. Open **Developer Options**, then **Install unknown apps**, and turn on **Downloader**.

If Developer Options is missing, open **About** in the same menu, highlight the TV's name at the top, and press OK seven times. Go back and it will be there.

**Android TV and Google TV**

You can skip this step. The TV asks when you install, and takes you to the right switch.

## 3. Download NetOdometer

Open Downloader and type the address of the Android file. For version 1.1.0 it is:

```
github.com/N-Teddy/NetOdometer/releases/download/v1.1.0/NetOdometer-1.1.0-android.apk
```

For a newer version, copy the address of the file ending in `-android.apk` from the [releases page](https://github.com/N-Teddy/NetOdometer/releases/latest).

**To type less:** on a phone or computer, paste the address at [go.aftvnews.com](https://go.aftvnews.com). It gives you a short number. Type only that number into Downloader.

**With a USB stick instead:** copy the `.apk` file to the stick on a computer, plug it into the TV, and open it with a file manager app. The TV asks you to allow that app to install, just as with Downloader.

## 4. Install it

1. If the TV asks which app to use, choose **Package installer**. Others in the list, such as AnExplorer, are file managers.
2. Press **Install**.
3. Press **Open**.

## 5. Give it usage access

NetOdometer asks for this when it first opens. With it, you see past usage and which apps used the data.

1. Press **Open settings**.
2. Choose **NetOdometer** and turn on the switch.
3. Press Back until you are in NetOdometer again.

### If you see a white screen with "CTS Subtype 1 Test String"

Some Fire TVs have no working screen for this. You see that text, or nothing useful, and then you are back where you started. You did nothing wrong, and there are two ways on:

- **Carry on without it.** Choose **Not now**. NetOdometer counts the TV's data from that moment on, but can't show past usage or the separate apps.
- **Turn it on from a computer.** Follow the next part. You only do this once.

### Turn on usage access from a computer

The TV and the computer must be on the same home network.

1. On the TV, open **Settings**, **My Fire TV** (or **Device & Software**), **Developer Options**, and turn on **ADB Debugging**.
2. Go back, open **About**, then **Network**, and write down the **IP address**. It looks like `192.168.1.25`.
3. On the computer, download Google's [SDK Platform-Tools](https://developer.android.com/tools/releases/platform-tools) and unzip it.
4. Open a terminal in the unzipped `platform-tools` folder. On Windows, open the folder, type `powershell` in its address bar and press Enter.
5. Type this, with your TV's address:

   ```
   ./adb connect 192.168.1.25:5555
   ```

6. The TV asks **Allow USB debugging?** Choose **OK**. If the computer said "unauthorized" or "failed to authenticate", that was only because it was waiting for this.
7. On the TV, open NetOdometer and leave it on the screen. Then type on the computer:

   ```
   ./adb shell appops set io.github.n_teddy.netodometer GET_USAGE_STATS allow
   ```

   If it prints nothing, it worked.
8. On the TV, press the Home button, then open NetOdometer again. The request is gone, and past usage appears after a moment.
9. Turn **ADB Debugging** off again on the TV. NetOdometer keeps its access.

This is Android's standard way to give the permission. It has not been confirmed on every Fire TV model yet. If it doesn't work on yours, please [open an issue](https://github.com/N-Teddy/NetOdometer/issues) with the TV's model.

## Update it

When there is a new version, NetOdometer shows a card with an **Update** button. Press it, then confirm when the TV asks. The first time, the TV also asks you to allow NetOdometer to install apps. Your history stays.

## If something goes wrong

| What you see | What to do |
|---|---|
| Downloader can't find the file | Check the address. Capital letters matter, and the version number appears in it twice. |
| The TV says it can't install unknown apps | Do step 2 again. |
| The TV asks which app should open the file | Choose **Package installer**. |
| Downloader offers to delete the file afterwards | You can. It is no longer needed. |
| `adb` says it can't connect | Check that ADB Debugging is on, that the address is right, and that both are on the same network. Then restart the TV and try again. |
| `adb` says "more than one device" | Put the address in the command: `./adb -s 192.168.1.25:5555 shell appops set …` |
| "Wi-Fi" shows one total for all networks | That is normal. Android doesn't keep them apart. |
| With a cable, there are no apps in the list | That is normal too. Android only records apps for Wi-Fi and mobile data. |
