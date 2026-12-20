# doubleSound — design spec

> **Note for readers:** this is a dated project note from before the first public release. The app was then called doubleSound; it is now Amisona. Device names are placeholders. Branch names, commit ids and the build plans ("Plan 1" to "Plan 4") refer to the earlier private history of the project and are not part of this repository.

Date: 2026-10-30
Status: approved in brainstorming; passed spec review (3 rounds); updated with spike findings (2026-10-30)
Amended by `2026-11-27-plan-4-redesign-design.md` (Plan 4). It replaces section 7's main window and visual style, and amends its first run and tray. It also amends 6.1, 6.4, 6.5, 8 and 9. Where they differ, the addendum wins.

## 1. Goal

A Windows desktop app that plays the PC's sound live on several outputs at once (for example a pair of Bluetooth headphones plus a second pair), with no virtual audio driver required. It replaces the current virtual mixer workaround, which needs manual fixing every time a Bluetooth device reconnects.

Success means: the user picks the extra outputs once, presses Start, and every chosen output keeps playing through Bluetooth reconnects, Windows changing its default output, and devices running at different sample rates — without the user touching Windows sound settings.

## 2. Scope

**In scope (v1)**

- Windows 10/11 only, x64.
- Audience: the author and friends. Distributed as a zip with one self-contained `.exe`; no installer, no code signing (Windows SmartScreen will warn on first run; documented in the README).
- Capture from any playback device ("Capture from" dropdown), send to any number of other playback devices.
- Per-output volume and per-output delay slider.
- Per-output "Test sound" button.
- Automatic recovery from device disconnect/reconnect.
- Output guard: undo Windows switching its default output when a device reconnects.
- Sample-rate and channel-count conversion per output.
- Clock-drift correction per output.
- Tray icon with menu; optional start with Windows.
- Settings persisted between runs.
- Follows Windows light/dark theme.

**Out of scope (v1)**

- macOS or Linux.
- Installer, code signing, auto-update.
- Shipping or writing a virtual audio driver.
- Per-app routing (choosing which apps go to which outputs). Planned for **v2** with its own spec: one app → one device via Windows' per-app output preference, and one app → several devices via Windows 11 per-process loopback capture. v1 needs nothing extra for this; `OutputChannel` already only receives audio through `Write`, so v2 can feed it from a per-app capture. Individual browser tabs stay out of reach in v2 too: Windows sees a browser as one app.
- Microphone / input handling.
- Equalizer or other effects.

## 3. Approach

The app captures what one playback device is playing (WASAPI loopback) and re-plays a copy on each chosen output device.

- **Default setup:** "Capture from" = the current Windows default output (for example Headphones A). That device keeps playing normally through Windows; the app sends copies to the other outputs.
- **Spare-output setup:** "Capture from" = a device nobody listens to (S/PDIF, a monitor without speakers). All listening devices are then app outputs and are treated equally.
- **Virtual-cable setup:** "Capture from" = VB-CABLE or similar, if the user has installed one. Same as spare-output.

All three are the same code path: one capture device, N output devices; the capture device is never also used as an output.

**Known limitation (shown in the README and as a hint in the delay panel):** in the default setup each copy reaches its output an estimated 100–150 ms after the capture device (the app's own share: about 10 ms capture polling, 90 ms safety margin and 40 ms output buffer; see the spike findings), plus or minus the difference in each device's own Bluetooth latency. Devices differ audibly: in the spike a Bluetooth speaker was noticeably later than two pairs of headphones fed in step. The delay slider can only make a copy later, never earlier, so a copy that is behind the capture device can't be brought fully in step with it. Outputs can always be aligned with each other, and in the spare-output setup every listening device can be aligned.

## 4. Tech stack

| Concern | Choice |
|---|---|
| Runtime | .NET 10 (LTS), `net10.0-windows` |
| UI | WPF with the built-in Fluent theme, `ThemeMode="System"` (suppress warning WPF0001 if the API is still marked experimental) |
| MVVM | CommunityToolkit.Mvvm |
| Device list and events | NAudio 2.x `MMDeviceEnumerator` + `IMMNotificationClient` |
| Capture | Subclass of NAudio `WasapiCapture` that adds the `Loopback` stream flag, so the buffer length can be set (NAudio's `WasapiLoopbackCapture` is fixed at 100 ms) |
| Playback | NAudio `WasapiOut`, shared mode, **polling** (`useEventSync: false`). Event-driven playback froze silently on an LE Audio endpoint in the spike; polling played cleanly |
| Resampling | `NAudio.Dsp.WdlResampler` used directly, so the drift controller can call `SetRates` while running (`WdlResamplingSampleProvider` fixes the rate at construction) |
| Default-output switching | `IPolicyConfig` COM interface (undocumented but stable since Windows 7; widely used) |
| Tray icon | H.NotifyIcon.Wpf |
| Tests | xUnit |
| Packaging | `dotnet publish -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true` → zip |

**Shared mode only.** Outputs never use WASAPI exclusive mode. Exclusive mode is what made the virtual mixer's WDM path fail on Earbuds B's 48 kHz-only LE Audio endpoint; in shared mode Windows accepts our stream as long as we convert to the device's mix format, which we always do.

## 5. Project layout

```
doubleSound/
  src/
    DoubleSound.Core/        engine, no UI dependencies
    DoubleSound.App/         WPF app (window, tray, autostart)
  tests/
    DoubleSound.Core.Tests/  xUnit
    DoubleSound.App.Tests/   xUnit (view models, startup helpers, controls)
  docs/superpowers/specs/    this spec
```

## 6. Components

Each component has one job and talks to others through a small interface, so the engine can be tested with fake devices.

### 6.1 DeviceCatalog (Core)

- Lists playback endpoints in the **Active** and **Unplugged** states (a paired Bluetooth device that is switched off is Unplugged). Not-present and disabled endpoints are ignored.
- For each endpoint: Windows ID, friendly name, state, mix format (active only), form factor (from the endpoint's form-factor property: speakers, headphones, S/PDIF, HDMI, and so on), and a best-effort connection label: Bluetooth, USB, HDMI, or none when unknown. The label comes from the endpoint's device enumerator (`PKEY_Device_EnumeratorName`), with the form factor telling HDMI from built-in sound; it is display-only and nothing depends on it.
- Raises events:
  - `DeviceBecameActive` / `DeviceBecameInactive` — from `OnDeviceStateChanged` (how Bluetooth connects and disconnects arrive), and also from `OnDeviceAdded` / `OnDeviceRemoved`. Only transitions into or out of Active raise them: ghost display endpoints toggle Unplugged ↔ NotPresent constantly and are ignored.
  - `DefaultOutputChanged` — render flow, console role. Windows reports each change twice, ~10 ms apart; consecutive duplicates for the same device are raised once.
  - `DeviceFormatChanged` — from `OnPropertyValueChanged` for the device-format property, debounced: LE Audio devices emit bursts of 3–5 format events around every connect, so one event is raised after ~1 s without another.
- Events are moved off the COM callback thread before being raised.
- Interface: `IDeviceCatalog`.

### 6.2 Device matching (Core)

Pure function used to re-find a saved device among the catalog's endpoints. Active endpoints always win over Unplugged ones:

1. The endpoint with the saved ID, **if it is Active**.
2. Otherwise, an **Active** endpoint whose normalized friendly name matches. Normalizing removes the duplicate counter Windows inserts right after the opening parenthesis (`Headphones (2- My Earbuds)` → `Headphones (My Earbuds)`) and compares case-insensitively. If exactly one matches, use it and update the saved ID. If several match, there is no automatic match: the output shows Waiting and its details panel offers a device picker.
3. Otherwise (nothing matching is Active), stay bound to the saved-ID endpoint if it still exists, else to an Unplugged endpoint with a matching name. The output shows Waiting until one becomes Active.

**Shared names never rebind automatically.** When another configured device has the same normalized name (two identical headphones, say), a name match can't tell whose endpoint it found: one of them switching connection type looks just like its twin coming back, and a guess could swap their roles, volumes and delays. Such an entry is only bound by its own saved ID (for the capture, any endpoint it has had since it was configured). An output shows Waiting with the same-named Active endpoints in its device picker, so the user picks; the capture stays missing until its own endpoint returns. Two entries are the same device when one's ID is among the other's, like the source also listed as an output, and that one still follows by name.

This is meant to cover Earbuds B switching between classic Bluetooth and LE Audio in either direction, any number of times: whichever of the two endpoints is Active is used. The visible name was the same in both modes (observed on different days). Whether the endpoint ID changes between modes is still open (spike Q5), which is why rule 2 exists. Within one mode, a reconnect returns the same endpoint ID.

### 6.3 CaptureSource (Core)

- Loopback-captures the chosen device in shared mode with its own capture loop, not NAudio's `WasapiCapture`: a 200 ms WASAPI buffer, polled every ~10 ms on a thread in the MMCSS "Pro Audio" class, taking every waiting packet at each poll. The buffer size adds no delay, because each poll takes everything that has arrived. Why: NAudio sleeps half its buffer between polls, and Windows' 15.6 ms timer often stretches that sleep past a short buffer, so audio is lost (a 30 ms buffer lost ~640 ms in 5 minutes in the Plan 2 hardware check; this design lost none).
- Counts capture losses: a packet Windows flags as a data discontinuity is a loss only if audio was flowing at the previous poll (that poll came at most 60 ms after a packet), so a stall of the capture thread itself still counts. A flagged packet after a quieter stretch (the first packet, or playback starting again after silence) is counted separately as a resume, since nothing was lost. The window shows the losses with the capture's status; the resumes, and whether the thread got the "Pro Audio" priority, go to the log when the capture ends.
- An error on the capture thread (the device vanishing, say) ends the capture and is reported as a fault; nothing escapes the thread, and stopping the stream never throws.
- Converts every packet to 32-bit float, interleaved, at the capture device's mix rate and channel count, and publishes it.
- Loopback is captured before the device's volume and mute are applied (confirmed in the spike), so the capture device's volume never affects the copies.
- Hardware devices deliver no packets at all while nothing is playing (a virtual mixer input delivered continuous silence instead). If no packet arrives for longer than 60 ms, CaptureSource publishes silence for the gap, so outputs don't stay starved (one may run dry once when the music stops; see 6.4).
- Interface: `IAudioCapture` — `Start()`, `Stop()`, `Format`, `Losses`, `Resumes`, `ProAudioPriority`, `FramesCaptured` event (float span + format), `Faulted` event.

### 6.4 OutputChannel (Core) — one per output device

Pipeline per output:

1. **Ring buffer** receiving frames from the router.
2. **Channel mapping** to the device's channel count (stereo ↔ mono ↔ multichannel; standard downmix/upmix).
3. **Resampler** to the device's mix rate (`WdlResampler`), with a ratio the drift controller can nudge.
4. **Delay line**, 0–500 ms. This is the only place the user's delay is applied. Changes use a short crossfade (no clicks).
5. **Volume**, 0–100 % mapped to a dB curve, changes smoothed over ~20 ms.
6. **WasapiOut**, shared mode, polling, ~40 ms buffer (safe for Bluetooth), in the device's own mix format (channel mask included). A player is stopped on a thread of its own, waited for at most 1 s.

**Drift controller (mandatory):** keeps the ring buffer's **smoothed** fill (moving average over about 1 second) at a fixed 90 ms safety margin, independent of the user's delay. The margin is the fill before each ~40 ms pull, and Windows' 15.6 ms timer ticks need ~20 ms of headroom beyond a 40 ms pull. A slow proportional-integral loop adjusts the resample ratio within ±0.5 % so the copy neither drifts behind nor runs dry over hours. The resampler always runs, even when input and output rates are equal, so the ratio can always be nudged. The spike measured an apparent ~0.25 % (≈2 500 ppm) rate difference between a USB digital source and Bluetooth outputs, with every output draining to empty and underrunning every few seconds (audible cracks). The Plan 2 hardware check showed that was audio lost by NAudio's capture, not clock drift (see the spike findings, "Plan 2 hardware check"). With the engine's own capture loop the real difference was under 0.01 %. Rate matching is still required: even 100 ppm adds up to 360 ms an hour.

**Start-up alignment:** devices take different times to start playing (50–360 ms in the spike), so audio piles up unevenly and outputs start out of step. On each output's first read, its buffer is trimmed to the margin, so every output starts in step whatever its start-up time.

**Underrun** (buffer empty): play silence, then re-prime to the 90 ms margin. An underrun that silence follows is the source going quiet; one that sound follows is a **dropout**, audio lost while the source played. The window counts dropouts.
**Overrun** (smoothed fill more than 100 ms above the margin, e.g. after a stall): drop the oldest audio back to the margin.

**States:**

| State | Meaning |
|---|---|
| `Stopped` | Sharing is off |
| `Playing` | Device open, receiving sound |
| `Paused` | Capture device is missing; output device is fine |
| `Waiting` | Output device is missing or ambiguous |
| `Error` | Device present but couldn't be opened; carries a reason |

**Test sound:** plays a short generated chime on this output only. While `Playing` it is mixed into the stream. While `Stopped` or `Paused` the device is opened just for the chime and closed after. While `Waiting` the button shows "Not connected" instead of playing. In `Error` it tries to open the device once for the chime and, if that fails, shows the error reason.

The **Router owns state transitions**; an output only reports what happened to it. `Start` never throws: a failure is reported through `Faulted`. When the capture device and an output's own device are both missing, the output shows Waiting (its own problem wins over Paused).

Interface: `IAudioOutput` — `Start(sourceFormat)`, `Stop()`, `Pause()` (closes the device, state Paused), `MarkWaiting()` (closes the device, state Waiting), `MarkError(reason)` (closes the device, state Error), `Write(float span)`, `Volume`, `DelayMs`, `PlayTestSound()`, `State` + `StateChanged` event, `Faulted(reason, deviceLost)` event.

### 6.5 Router (Core)

- Owns one `IAudioCapture` and N `IAudioOutput`s; calls `Write` on every output for each captured block.
- Start/Stop for the whole session.
- Skips any output whose device is the capture device.
- Reacts to DeviceCatalog events:
  - output device becomes inactive → that output goes `Waiting`.
  - **any** device becomes active → re-run device matching (6.2) for every Waiting output, and for the capture device if it's missing. A match on a different endpoint than before (e.g. Earbuds B's other connection type) rebinds: the output is recreated through the factory with its volume and delay kept, then started.
  - capture device becomes inactive → all outputs go `Paused`; they resume when it returns or the user picks another capture device.
  - output device format changed (debounced, see 6.1) → restart only that output.
  - capture device format changed → pause every output, restart capture, then call `Start(newFormat)` on every output. Paused first, so no output is handed audio in a format it wasn't started with; the same holds when the user picks another capture device.
- Reacts to faults. In the spike, a device's Unplugged event and its player's `AUDCLNT_E_DEVICE_INVALIDATED` (0x88890004) arrived within ~10 ms of each other, in either order, so handling both must be idempotent:
  - capture `Faulted` → all outputs `Pause()`; retry capture when the device next becomes active, or on a timer if it is still active: after 2 s, doubling up to 30 s while it keeps failing, and back to 2 s once a capture has run for 10 s or the user starts sharing or picks a source.
  - output `Faulted` with `deviceLost` (e.g. `AUDCLNT_E_DEVICE_INVALIDATED`) → `MarkWaiting()`; restart when the device becomes active. If the device never left Active, no such event comes, so it is retried on a timer: after 2 s, doubling up to 30 s while it keeps failing, and back to 2 s once a start has kept playing for 10 s, or sharing starts again. A retry scheduled before sharing stopped does nothing.
  - output `Faulted` for any other reason → Error state; retry on the next device event, on Start, or when the user presses Try again. While the capture device is missing, outputs in Error keep their error and are retried when it returns.
  - an output's `Write` throws → Error state with the exception's message, reported to the engine thread once rather than per block; the output stops receiving audio until it is retried.
- Factories for capture and outputs are injected, so tests use fakes.

### 6.6 OutputGuard (Core)

Enabled by the "Keep Windows on <capture device>" switch (on by default in the default setup, off when the capture device isn't the Windows default at the end of the first run). If the user ticked "Make it the Windows output" at first run and it didn't happen (Windows refused, or the device wasn't connected), the switch waits as below: "Make it the Windows output" turns it on. It acts only while sharing. It follows the capture device: to the device's other endpoint when the Router rebinds it, and to another source the user picks. Picking a source that is the Windows output leaves the switch as it is. Picking one that isn't turns the switch off, so a reconnect never moves Windows onto a device the user hasn't made its output; the notice says "Keep Windows on <device> is off until you make it the Windows output." (after the removal sentence of section 7, when the device was an output). Windows isn't moved then. When the user presses "Make it the Windows output", or picks back a source that is the Windows output, the switch is on again and the notice drops that sentence. Turning the switch on or off by hand ends this, and the user's choice stands. This is remembered only while the app runs: after a restart the switch is simply off.

Rules 1 and 2 only act while the capture device is Active, so the guard never makes a switched-off device the default.

1. **Reconnect switch:** while the capture device is Active, when Windows' default output changes within 3 seconds before or after any device becomes active, and the new default isn't the capture device, switch the default back to the capture device and raise `GuardActed` (the UI shows a dismissible notice). The window covers both sides because Windows can report the default change before the state change.
2. **Capture device returns:** when the capture device becomes active again and isn't the default, make it the default (same notice).
3. **Capture device leaves:** do nothing. Windows' new default is how the user still hears sound while it's gone.
4. Any other default change is treated as the user's choice and left alone.

Switching sets the **console and multimedia** roles (what "Set as default device" does in Windows); the communications role is never touched. The spike confirmed this works on Windows 11 25H2. The guard never reacts to itself, and it uses no time window after a switch: it ignores default-change events that report the capture device (the only events its own switch produces), duplicate events (Windows reports each change more than once), and events for a device that is no longer the default by the time the guard handles them. So a second Windows move right after a switch-back is reverted too, as long as rule 1 still applies. Events are timed when the catalog raises them, so the guard's own extra hop through the engine queue doesn't delay them, and events still queued when the guard is disposed are dropped.

Windows doesn't always switch its output on a reconnect: in the spike sessions it didn't, though on an earlier day it did. The guard is still needed.

Interface: `IDefaultOutputSetter` wraps `IPolicyConfig`, so the rules can be tested with a fake.

### 6.7 SettingsStore (Core)

JSON at `%AppData%\doubleSound\settings.json`:

```json
{
  "version": 1,
  "captureDevice": { "id": "...", "name": "Headphones (Headphones A)" },
  "outputs": [
    { "id": "...", "name": "Headphones (My Earbuds)", "volume": 70, "delayMs": 0 }
  ],
  "keepWindowsOutput": true,
  "startWithWindows": false,
  "resumeSharing": true
}
```

- `resumeSharing` has no UI: it's saved every time sharing is turned on or off, and the app restores that state on launch (including autostart), so it survives crashes too.
- Missing or corrupt file → defaults, and the corrupt file is kept as `settings.bad.json`. Unknown fields are ignored.

### 6.8 App (WPF)

- `MainWindow` + view models (CommunityToolkit.Mvvm).
- Tray icon and menu.
- Autostart: `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`, value `doubleSound` = `"<exe>" --minimized`.
- Single instance: a second launch brings the existing window to front (a named event the first copy waits on). A launch at sign-in (`--minimized`) leaves a running copy as it is.
- Logging: rolling text log in `%LocalAppData%\doubleSound\logs`, kept for 7 days.

## 7. Window design

Layout direction: **signal flow**.

**Main window**

- Left: the "Sound from" card — device name with dropdown, "Your Windows output" hint when it's the default, live level meter.
  - When the capture device isn't the Windows default (typical for spare-output setups with the guard off), the card says "Windows isn't playing into this device" with a **Make it the Windows output** button (a one-time switch through `IDefaultOutputSetter`).
  - Picking a device in the dropdown that is currently an output removes it from the outputs, with a notice ("Earbuds B is now the sound source, so it was removed from outputs").
- Right: one node per output, connected to the source card by a line.
  - Animated dashed green line = sound flowing; dotted grey line = waiting or paused.
  - Collapsed node: status dot (green playing, amber waiting or paused, red error, grey stopped), name, volume slider with percentage.
  - Expanded node (click): delay slider with ms value and the hint "Delay can only make this later, not earlier", one line of info (connection label if known, sample rate, and "app adds about N ms", measured live), **Test sound**, **Remove**. When several devices matched by name, a device picker appears here too.
  - Waiting node shows "Turn it on to join".
  - Last node: dashed **Add output** button → menu of playback devices not yet added, excluding the capture device (inactive ones greyed with "Not connected"; they can still be added and will wait).
  - The column scrolls after 6 outputs.
- Notice bar (dismissible), e.g. "Windows switched its output to Earbuds B when they reconnected. Moved it back to Headphones A."
- Bottom bar: **Start sharing / Stop** (the one accent button), status ("Sharing to 1 of 2"), switches for "Keep Windows on <device>" and "Start with Windows".

**First run** (no settings file)

- "Sound from" preselected to the current Windows default output.
- **Silent-output suggestion:** if an Active endpoint looks like an output nobody listens to — S/PDIF form factor, or a virtual cable whose name starts with "CABLE Input" (VB-CABLE) — the screen shows a tip above the checklist: "Tip: use Digital Output as the source. Then all your headphones play the same copy, stay in step and share one volume panel." with a **Use it** button that makes it "Sound from" and turns on "Make it the Windows output" (section 7, main window). The tip is only a suggestion, because the app can't tell whether something is plugged into a digital output. If several candidates exist, a virtual cable is suggested before S/PDIF. If none exists, no tip is shown.
- "Where else should it play?" — checklist of the other playback devices from the catalog with their connection label; Unplugged ones (paired but off) are shown greyed with "Not connected" and can still be ticked.
- **Start sharing** button.

**Tray**

- Icon filled while sharing, outline when stopped.
- Menu: status line, Stop/Start sharing, Open doubleSound, Start with Windows (check), Quit.
- Closing the window minimises to tray; Quit exits.

**Visual style** (direction set for Plan 3: futuristic, well arranged, clean; a "signal console")

- Windows 11 Fluent controls, following system light/dark, on the app's own tinted neutrals: a cool off-white, or a graphite in dark mode, never pure white or black. Hairline edges instead of drop shadows; no glass effects.
- The app's own accent replaces the Windows system accent inside the app: purple #534AB7 in light mode and #7F77DD in dark mode for controls and the one filled button (Start/Stop); secondary actions are text buttons. Green #1D9E75 (both modes) appears only where sound is live.
- The signal path is drawn. Curved cables run from the source module's port to each output's port: moving dashes while sound flows to that output, a dotted line otherwise. The port is the output's status dot. The source shows a segmented level meter.
- Segoe UI Variable; numbers that change use tabular figures. Text in green or amber uses darker shades that keep 4.5:1 contrast. Motion only for live sound, and only while the window shows and Windows' animation effects are on.
- The main action always sits in the bottom bar: Start/Stop, or Start sharing on the first-run screen.
- Sentence-case labels, no exclamation marks.
- Where the window differs from this section's description of the main window: the status dot is the output's port; the info line is a row of chips; the source's level meter is segmented, and after 3 s of silence the source says "Nothing is playing…"; an output in Error offers Try again; the outputs column scrolls when it runs out of height, however many outputs there are.

## 8. Error handling summary

| Situation | Behaviour |
|---|---|
| Output device disconnects | Output → Waiting; reattached automatically via device matching |
| Capture device disconnects | All outputs → Paused with a notice; Windows' new default is left alone |
| Capture device returns | Outputs resume; if the guard is on and it isn't the default, it's made the default again |
| Windows switches default around a reconnect | OutputGuard switches back (if enabled) and shows a notice |
| User changes Windows default deliberately | Left alone |
| Nothing playing | Silence is fed; no clicks on resume |
| Bluetooth buffer underrun | Silence, then re-prime |
| Output device format changed | Restart that output only |
| Capture device format changed | Restart capture and reconfigure every output |
| Several devices match a saved name, or another configured device has the same name | Output → Waiting with a device picker in its details |
| Device can't be opened | Output → Error with reason; retry on the next device event, Start, or Try again |
| Output stream fails because its device vanished | Output → Waiting; restarts when the device is active again |
| Capture stream fails | All outputs → Paused; capture retried on the next activation, or on a timer from 2 s up to 30 s |
| Capture loses audio (Windows flags a data discontinuity) | Capture losses are counted and shown with the capture's status |
| Buffer overrun after a stall | Oldest audio dropped back to the safety margin |
| Corrupt settings | Defaults; bad file kept for inspection |

All errors are logged with device name and HRESULT where available.

## 9. Testing

**Unit tests (no hardware):** delay line, volume curve and smoothing, channel mapping, resampler wrapper, drift controller (simulated hour with two clocks ±3 000 ppm apart, 30 ms capture packets and 40 ms output pulls; smoothed fill stays within ±10 ms of the 90 ms margin and never underruns; a timer-tick model with Windows' 15.625 ms ticks keeps at least 10 ms of headroom before every pull; overrun drops back to the margin), start-up alignment (outputs that start with 50 ms and 360 ms backlogs both play at the margin after their first read), device matching (Active ID, duplicate counter inside the parentheses, classic→LE Audio→classic→LE Audio switching, saved ID Unplugged while a name match is Active, several Active matches), silent-output suggestion (S/PDIF picked, virtual cable preferred over S/PDIF, Unplugged candidates ignored, no candidate → no tip), settings load/save/corrupt.

**Engine tests with fakes:** fake catalog, capture, outputs and default-output setter drive the Router and OutputGuard through scripts:

- output becomes inactive → Waiting → active again → Playing
- output Waiting, a **different** endpoint ID with the same name becomes active → output rebound to it, volume and delay kept
- capture and output both missing → output shows Waiting, not Paused
- output format change → only that output restarts
- capture becomes inactive → all Paused → active again → all Playing
- default switched 2 s after a device became active → reverted once
- default switched 2 s before a device became active → reverted once
- default switched with no device activity nearby → left alone
- capture device away, another device reconnects and becomes default → left alone
- capture `Faulted` → all Paused → retried; output `Faulted` with device lost → Waiting
- capture device returns while another device is default → made default (guard on), left alone (guard off)
- capture format change → every output restarted with the new format
- Test sound in each output state
- device Unplugged event and the output's device-lost fault in both orders → one Waiting transition, then one rebind when Active again
- a burst of 5 format events → one output restart
- the guard's own switch and Windows' duplicated default events → no second switch, no loop
- Unplugged ↔ NotPresent toggling on an unrelated endpoint → no events

**Manual checklist on real hardware:**

- Headphones A + Earbuds B, Earbuds B on classic Bluetooth and on LE Audio (48 kHz).
- Turn each device off and on while music plays.
- Turn the capture device off and on while music plays.
- One-hour playback from the digital (S/PDIF) source to both headphones: no crackle (this is the case that crackled in the spike).
- Three outputs at once (both headphones and the Bluetooth speaker).
- Test sound reaches only its device.
- Tray menu, close-to-tray, start with Windows, single instance.
- One run on a different PC (ideally a laptop with built-in speakers).

## 10. Risks checked in the spike

**Done 2026-10-30.** Full results are in `docs/superpowers/spikes/audio-spike-findings.md`; the changes are applied above. In short: Q1 works with polling outputs. Q2: volume and mute don't affect the copies. Q3: connections are stable, and cracks came from clock drift that the drift controller covers. Q4 works. Q5: the classic ↔ LE Audio mode switch is untested (Windows' switch needs a restart). Q6: switched-off devices are Unplugged.

The questions were:

1. Loopback capture of Headphones A with a 20 ms buffer, played to Earbuds B in shared mode: acceptable quality, and the measured added latency (expected 60–80 ms) for the README.
2. Whether the capture device's Windows volume slider or mute affects the loopback signal.
   - If it does: the "Sound from" card shows "Its volume also changes the others", and in spare-output setups the app warns when the capture device is muted or below 100 %.
   - If it doesn't: output volumes are independent and no hint is shown.
3. Two Bluetooth outputs plus Wi-Fi on the chip they share stay stable for 15 minutes.
4. `IPolicyConfig` default switching works on Windows 11 25H2.
5. When Earbuds B switch between classic Bluetooth and LE Audio: does the endpoint ID change, does the friendly name stay the same, and do the state-change events arrive in the order section 6.6 expects.
6. A paired Bluetooth device that is switched off (classic and LE Audio) reports Unplugged, not NotPresent; if it reports NotPresent, the catalog must include NotPresent endpoints that belong to paired Bluetooth devices.
