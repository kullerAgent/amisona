<p align="center">
  <img src="docs/assets/amisona-icon.png" width="96" height="96" alt="Amisona icon: two overlapping circles, one orange and one amber">
</p>

<h1 align="center">Amisona</h1>

<p align="center">
  <b>Play your PC's sound on several headphones and speakers at once.</b><br>
  <code>Beta</code> A test version. Some things are not tested yet.
</p>

<p align="center">
  <a href="https://github.com/kullerAgent/amisona/releases/download/v0.9.0-beta/Amisona-0.9.0-beta-win-x64.zip"><img src="docs/assets/download-button.png" width="360" alt="Download for Windows"></a>
</p>

<p align="center">
  Version 0.9.0-beta · zip file, about 67 MB · Windows 11 · Free and open source<br>
  <a href="#known-problems">Known problems</a> · <a href="https://github.com/kullerAgent/amisona/releases">All versions</a>
</p>

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/assets/app-dark.png">
    <img src="docs/assets/app-light.png" width="720" alt="The Amisona window. The sound comes from Headphones A and also plays on two more devices, Earbuds B and Speaker C. Each of the two has its own volume. The row of Earbuds B is open and shows a Delay slider, a Test sound button and a Remove button.">
  </picture>
</p>

**On this page:**
[What it does](#what-it-does) ·
[Install](#install-in-3-steps) ·
[If Windows shows a warning](#if-windows-shows-a-warning) ·
[First use](#first-use) ·
[Common problems](#common-problems) ·
[Known problems](#known-problems) ·
[Update or remove](#update-or-remove) ·
[Report a bug](#report-a-bug) ·
[For developers](#for-developers)

## What it does

Two people want to watch a film on one PC, each with their own headphones. Windows normally plays sound on only one device at a time. Amisona copies that sound to the other devices while it plays.

- **More than two devices.** Use two, three or more headphones and speakers together. It was tried with three devices playing a copy at once.
- **Each device has its own volume.** One person can listen quietly and the other loudly.
- **Each copy has its own delay.** Some devices play a little later than others. With the delay slider you can make the copies play together. The device the sound comes from is the exception (see [The sound is out of sync](#the-sound-is-out-of-sync)).
- **Devices can disconnect and reconnect.** When you switch a device off and on again, Amisona waits for it and adds it again by itself.
- **No extra audio driver.** Amisona is one file. It does not need other audio software.

"Free and open source" means that Amisona costs nothing and that anyone can read its code.

## Install in 3 steps

1. **Download.** Click the **Download for Windows** button at the top of this page. Your browser saves the file `Amisona-0.9.0-beta-win-x64.zip`, usually in your **Downloads** folder. If the browser asks whether to keep the file, see [If Windows shows a warning](#if-windows-shows-a-warning) first.
2. **Extract all the files.** A zip file is one file that holds other files. Open the Downloads folder, right-click the zip file and choose **Extract All…**. Click **Browse…**, pick a place that you will not empty later (for example **Documents**) and click **Select Folder**. Then click **Extract**. Windows puts a new folder called **Amisona** there.
3. **Open Amisona.** Open the **Amisona** folder and double-click **Amisona**. Windows may show its name as `Amisona.exe`.

Do not open Amisona from inside the zip file. If you do, Windows runs a temporary copy, and "Start with Windows" may not work.

Amisona has no installer. It runs from its folder. It keeps a few small files in other places (see [Where Amisona keeps its files](#where-amisona-keeps-its-files)). The folder also has a file called `START-HERE.txt` with these steps.

If you move the Amisona folder later, open Amisona once from its new place. "Start with Windows" then follows it.

## If Windows shows a warning

The first time you open Amisona, Windows may show a blue window that says **Windows protected your PC**. The part of Windows that shows it is called SmartScreen.

**Why this happens.** Amisona is not "signed". Signing is a paid certificate that tells Windows who made an app. Amisona is a free project and has none, so Windows does not know it. The warning does not mean that Windows found something bad. It also does not mean that the app is safe.

**Download only from this project.** Use only a zip file from the official [Releases page](https://github.com/kullerAgent/amisona/releases). Do not use a copy from another website.

**You decide.**

- If you do not want to continue, click **Don't run**.
- If you choose to continue, click **More info**, then **Run anyway**.

Your browser may also ask whether to keep the zip file, because few people have downloaded it yet. The same advice applies: you decide.

Never turn off SmartScreen or your antivirus to run Amisona. If your antivirus stops Amisona, please [report it](#report-a-bug).

### Optional: check your download first

This check shows that your zip file is the one that was published here.

1. Open the folder that holds the zip file (usually Downloads).
2. Right-click an empty place in the folder and choose **Open in Terminal**.
3. Type this line and press Enter:

   ```
   Get-FileHash Amisona-0.9.0-beta-win-x64.zip
   ```

4. Windows shows a long code under **Hash**. This is the file's SHA-256 hash. It works like a fingerprint: if anything in the file changes, the code changes too.
5. Compare it with the SHA-256 code in the release notes on the [Releases page](https://github.com/kullerAgent/amisona/releases). Capital and small letters do not matter.

If the two codes are the same, you have the file that was published here. This does not prove that the file is safe. If the codes are different, delete the zip file and do not open Amisona.

## First use

Before you start, connect your headphones and speakers to the PC in Windows, as you always do. For Bluetooth devices, **Settings → Bluetooth & devices** must say **Connected** for each one.

1. Open Amisona. The first time, it shows the page **Play your PC on more than one device**.
2. Under **Where does the sound come from?**, choose the device where you hear the PC right now. It is usually chosen for you already.
3. Under **Where else should it play?**, tick every other device that should play too. Devices that are not connected, and entries for phone calls (marked **Hands-free**), are under **more devices**. Do not tick a Hands-free entry.
4. Press **Start sharing**.
5. Play something, for example music or a video.

A new device starts at volume 100, which is full volume. Check the number in its row before you put headphones on.

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/assets/first-run-dark.png">
    <img src="docs/assets/first-run-light.png" width="560" alt="The first page of Amisona. Step 1 asks where the sound comes from; Headphones A is chosen. Step 2 asks where else it should play; Earbuds B is ticked. A Start sharing button is at the bottom.">
  </picture>
</p>

**If it works:**

- You hear the sound on the first device and on every device you ticked.
- At the top right, Amisona says **Sharing to 1 of 1** if you ticked one device, or **Sharing to 2 of 2** if you ticked two.
- Each device you ticked has a row that says **Playing**.

### Volume

- Every device you ticked has its own row. Drag left or right across the row to change its volume. The number on the right goes from 0 to 100.
- You can also select a row and press the left and right arrow keys.
- The Windows volume changes only the device the sound comes from. For the other devices, use their rows in Amisona.

### Delay

Click a device's row to open it. Move the **Delay** slider to make that device play later, by up to half a second.

**Delay can only make sound later, never earlier.** The device the sound comes from has no row and no Delay slider. See [The sound is out of sync](#the-sound-is-out-of-sync).

### Test sound

In an open row, press **Test sound**. Only that device plays two short beeps. This helps you find out which row belongs to which device.

### Start and stop

- The round power button starts and stops sharing.
- The settings button at the top right has two switches:
  - **Keep Windows on …** (the dots are the name of the device the sound comes from): Windows sometimes moves its sound to a device that has just connected. With this switch on, Amisona moves it back.
  - **Start with Windows**: Amisona starts by itself when you sign in to Windows.

### Find Amisona near the clock, and quit

Amisona keeps running when you close its window. Its icon, two circles, is near the clock at the right end of the taskbar. If you do not see it, click the small arrow (**^**) there.

- The circles are orange while Amisona shares sound. They are grey outlines while sharing is off.
- Click the icon to open the window.
- Right-click the icon for a small menu: **Stop sharing** or **Start sharing**, **Open Amisona**, **Start with Windows** and **Quit**.
- Choose **Quit** to close Amisona completely.

## Common problems

### No sound on a device

- **Is anything playing?** Amisona copies sound only while the PC plays something.
- **Is sharing on?** If the top right says **Not sharing**, press the round power button.
- **Read the device's row:**
  - **Turn it on to join**: the device is off or not connected. Turn it on. Amisona adds it by itself.
  - **Connecting…**: wait a few seconds.
  - **Paused until … is back**: the device the sound comes from is missing.
  - **Several devices have this name: pick one**: open the row and pick the right device.
- **Check the volume** in the device's row, and on the device itself.
- **Press Test sound** in the device's row. If you hear two beeps, the device works. Then look at **Sound from** at the top. If it says **Windows isn't playing into this device**, choose the device where you hear the PC, or press **Make it the Windows output**.
- Some earbuds pause the music when you take one out of your ear.

### The sound is out of sync

"Out of sync" means that one device plays a little later than another, like an echo.

**First, look at "Sound from" at the top of the window.** That device always plays first. Every copy plays a little later: about a tenth of a second, and Bluetooth can add more. Amisona cannot delay the device the sound comes from.

- **Two people, each with their own headphones:** each person hears only one device, so there is no echo. The person on the copy hears the sound a little after the picture.
- **The echo is between two devices that both have a row:** open the row of the one that plays first and move its **Delay** slider a little to the right. Listen, and repeat until they play together.
- **The echo is between the "Sound from" device and another device:** the slider cannot fix this. Do the steps below.

**To make every device play together,** let the sound come from an output that nobody listens to. Then every device you listen to has a row and a Delay slider.

1. Find an output on your PC that has nothing plugged in. Many PCs have a "Digital output" like this.
2. In Amisona, choose it under **Sound from**, then press **Make it the Windows output**. On the first page, Amisona shows a tip with a **Use it** button when it finds such an output.
3. Add every device you listen to with **Add output**.

If you do this, Windows keeps playing into that silent output after you quit Amisona, so the PC seems to have no sound. To hear the PC again without Amisona, open **Settings → System → Sound** and choose your device under **Output**.

If your PC has no unused output, a "virtual audio cable" can be one. This is separate software from other makers, for example VB-CABLE. Amisona does not need it and does not include it.

### A device will not connect, or is not in the list

- Amisona shows only devices that Windows knows. Connect the device in Windows first (for Bluetooth: **Settings → Bluetooth & devices**).
- Devices that are not connected are under **more devices**. You can still add one. It waits and plays when it connects.
- A headphone can be in the list twice. The entry marked **Hands-free** is for phone calls. Choose the other one.

### "Another app is using this device"

The message says: *Another app is using this device on its own (exclusive mode). Close that app or turn off its exclusive mode.* It ends with a code in brackets.

It means that another program has taken the device for itself. Windows then lets no other app play on it.

1. Close that program, or turn off "exclusive mode" in its sound settings.
2. In the device's row in Amisona, press **Try again**.

Right after a device connects, this can happen for a moment. Amisona then tries again by itself for a few seconds and shows **Connecting…**.

## Known problems

Amisona is a beta, which means a test version. Please read this list before you depend on it.

**How it was made and tested.** Most of the code, tests and documents were written with an AI coding assistant (Claude, by Anthropic). One person directed the work and checked the app with real headphones and speakers, on one PC with Windows 11. Most of the checking was done by automated tests: tests that a program runs by itself, with made-up devices.

**Problems we know about**

- Windows shows a warning the first time you open Amisona (see [If Windows shows a warning](#if-windows-shows-a-warning)).
- The device the sound comes from always plays a little before the copies (see [The sound is out of sync](#the-sound-is-out-of-sync)).
- If you press **Test sound** twice quickly while sharing is off, the beeps can play twice. This was found by reading the code. It was not tried on real devices.
- Amisona is in English only. On a Windows in another language, device names can be longer than in the pictures here.

**Not tested yet**

- **This exact version, by ear.** Version 0.9.0-beta was opened once on the PC it was made on. Its log shows that it started, shared sound to Bluetooth headphones for a few seconds until they disconnected, and then ran for 15 hours without an error. Nobody looked at the window or listened. The longer checks with real headphones and speakers were done with earlier versions, before the app got the name Amisona.
- **Another PC.** Amisona has run only on the PC it was made on.
- **Windows 10, and PCs with an ARM processor** (for example Snapdragon). Nobody has tried them.
- **"Keep Windows on …".** Automated tests cover it. It was not seen working with real devices, because Windows did not move its sound during the checks.
- **Signing in with "Start with Windows" on.** A real sign-in was not tested. In an earlier version, starting Amisona by hand in the same way worked.
- **A long listen on two headphones.** Two headphones were listened to for about 7 minutes. One Bluetooth speaker was listened to for 70 minutes with no crackles reported.
- **"Another app is using this device" with Try again.** Automated tests cover it. It was not tried by hand.
- **Light mode, high-contrast themes and "Animation effects" off.** These were checked only in automated tests and in pictures made by a program.
- **Using Amisona with the keyboard only, or with a screen reader.** Only small parts were tried by hand.
- **Updating from one version to the next.** This is the first public version.

The full test notes are in [docs/superpowers/spikes](docs/superpowers/spikes). The newest is [open-source-prep-check.md](docs/superpowers/spikes/open-source-prep-check.md).

## Update or remove

### Update

1. Open the [Releases page](https://github.com/kullerAgent/amisona/releases). Under **Assets**, click the file whose name starts with `Amisona-` and ends with `.zip`. Do not click "Source code".
2. Quit Amisona: right-click its icon near the clock and choose **Quit**.
3. Delete the old **Amisona** folder. Your settings are kept in another place, so they stay.
4. Extract the new zip file to the same place as the first time (see [Install in 3 steps](#install-in-3-steps)).
5. Open Amisona again.

Amisona does not look for updates by itself.

### Remove

1. **Turn off "Start with Windows" first.** Right-click the Amisona icon near the clock. If **Start with Windows** has a tick, click it to remove the tick. If you skip this, Windows still tries to start Amisona when you sign in. It finds no file, so nothing happens, but the entry stays.
2. Right-click the icon again and choose **Quit**.
3. Delete the **Amisona** folder.
4. If you like, also delete the files Amisona kept in other places (see below).

### Where Amisona keeps its files

| What | Open this place | Then delete this folder |
|---|---|---|
| Settings | `%AppData%` | `Amisona` |
| Log files, kept for 7 days | `%LocalAppData%` | `Amisona` |
| Parts of the app that Windows unpacked | `%TEMP%\.net` | `Amisona` |

To open a place: press the Windows key + R, type the text exactly as it is written here (with the `%` signs) and press Enter. If there is no `Amisona` folder there, there is nothing to delete.

Amisona has no code that uses the internet. It does not look for updates and it sends nothing. This was checked in Amisona's own code, not in every library inside it.

## Report a bug

Please use the [bug report form](https://github.com/kullerAgent/amisona/issues/new/choose). You need a free GitHub account.

It helps to say which Windows version and Amisona version you have, how each device is connected (Bluetooth, USB, cable) and what you did before the problem appeared.

**Protect your privacy.** Before you post a log file or a picture, remove your name, device names, device IDs and folder paths that contain your Windows user name. Bluetooth devices are often named after their owner, for example "Sam's headphones". Everything you post on GitHub is public.

## Licence

Amisona is free and open source under the [MIT License](LICENSE.txt). You may use it, change it and share it. It comes with no warranty.

Amisona contains software from other projects: NAudio, CommunityToolkit.Mvvm, H.NotifyIcon and .NET. Their licences are in [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt). The zip file also has `DOTNET-THIRD-PARTY-NOTICES.txt`.

## For developers

Amisona is a Windows app written in C# with .NET 10, WPF and [NAudio](https://github.com/naudio/NAudio). It captures what one playback device plays (WASAPI loopback) and plays a copy on each chosen device. It corrects sample rates and clock drift for each device.

**Build and test.** You need Windows and the .NET 10 SDK.

```
dotnet build Amisona.slnx
dotnet test Amisona.slnx
```

The tests use made-up devices. They need no sound hardware.

**Make the zip.**

```
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/package.ps1
```

The zip is written to `artifacts/`. The script stops with an error if a file is missing, and it prints the zip's SHA-256 hash.

**Turn on the privacy hook before your first commit.**

```
git config core.hooksPath .githooks
```

The hook runs `scripts/privacy-scan.ps1`. It stops a commit that adds a Windows user folder path, your Windows user name, a Gmail address or a device name built from a person's name. It does not read commit messages, and it cannot know every name, so please check your changes yourself too. In tests, documents and pictures, use made-up device names such as "Headphones A", "Earbuds B" and "Speaker C".

**Where things are**

| Folder | What it holds |
|---|---|
| `src/Amisona.Core` | The audio engine. It has no window code. |
| `src/Amisona.App` | The window, the icon near the clock and the start-up code. |
| `tests` | Automated tests for both. |
| `tools/Amisona.Cli` | A small command-line tool that runs the engine without the window. |
| `tools/Amisona.Render` | Draws the window off the screen with made-up device names. The pictures on this page come from it. |
| `scripts` | Scripts for the zip, the icons, the pictures and the privacy scan. |
| `docs/superpowers` | Dated design notes and test notes. They use the app's old name, doubleSound. |

To draw the pictures again, run `scripts/make-readme-images.ps1`. Never use a picture of a real, running copy: it can show real device names.

**The old name.** The app was called doubleSound while it was being built. That name is still in the dated notes, and in the code that moves settings over from the old name (see `src/Amisona.Core/OldName.cs`).
