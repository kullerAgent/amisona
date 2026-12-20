# App hardware check (Plan 3, Task 28)

> **Note for readers:** this is a dated project note from before the first public release. The app was then called doubleSound; it is now Amisona. Device names are placeholders. Branch names, commit ids and the build plans ("Plan 1" to "Plan 4") refer to the earlier private history of the project and are not part of this repository.

Date: 2026-10-31. Run with the release exe (`scripts/package.ps1`) built from branch `feat/plan-3-wpf-app`, copied to a folder that stays put (`%LocalAppData%\Programs\doubleSound-check`).

The exe included the fixes reviews found before the check (separate commits after Task 27):
- the tray menu's bindings, the crash on the first "Stop sharing", and the tray's failure guards;
- the first-run "Make it the Windows output" tick kept when the device list refreshes;
- an output that fails to start goes straight to Error or Waiting, and every failed start is logged;
- picking a source that isn't the Windows output turns "Keep Windows on …" off until it is;
- fuller error lines in the log, keyboard tab order, screen-reader names, README wording.

## Setup

| Name here | Device | Format |
|---|---|---|
| Headphones A | Classic Bluetooth headphones | 44.1 kHz, stereo |
| Earbuds B | LE Audio earbuds | 48 kHz, stereo |
| Speaker C | Bluetooth speaker | 44.1 kHz, stereo |
| Digital output | USB S/PDIF output (nothing plugged in) | 48 kHz, stereo |

The PC also has a wired USB headset, display audio and a virtual mixer's endpoints.

**Starting state:** the Windows output was the virtual mixer's input, but the virtual mixer app wasn't running, and none of the Bluetooth devices was connected. Windows was in dark mode with no contrast theme. doubleSound wasn't running, had no "Start with Windows" entry and no settings file. The user doesn't want the virtual mixer involved any more (doubleSound replaces it), so the exclusive-mode part of Step 2 was skipped.

## Results

| Step | Result |
|---|---|
| 1. Starting state | Done |
| 2. First run, and exclusive mode | **Pass.** Exclusive mode not tested (no virtual mixer). |
| 3. Window, tray, autostart, single instance | **Pass** |
| 4. Output reconnect | **Pass** |
| 5. Source loss | **Pass** |
| 6. Guard | **Pass.** Windows didn't switch, so the guard had nothing to undo. |
| 7. Three outputs, lined up | **Pass** |
| 8. Test sound | **Pass**, with one note: a short chime after Stop can be lost on Speaker C |
| 9. Music stopping and wear detection | **Pass** |
| 10. Long listen | **Pass**, shortened to about 7 minutes |
| 11. Theme and look | Narrow window, minimise and keyboard pick: **pass**. Light/dark and contrast themes: not tested (the user kept the Windows theme as it was). |
| 12. Spec 9 and 10 leftovers | Not run |
| 13. Restore and write-up | Done |

## Step 2: First run

- Connecting the Bluetooth devices made Headphones A the Windows output (Windows does this on connect). The first-run screen preselected Headphones A as the source, which was the Windows output at that moment.
- The tip suggested the digital output with "Use it". The footer hint "Tick at least one device to play on." went once a device was ticked.
- "Use it", Earbuds B and Headphones A ticked, Start sharing:
  - log: `Made Digital Output (…) the Windows output`, `Sharing started`, both outputs `Playing`;
  - the window showed the digital output as "Your Windows output", a moving meter, two moving green cables, "Sharing to 2 of 2" and "Keep Windows on Digital Output (…)" on;
  - the user heard the music on both.
- Exclusive mode (`0x8889000A` with Try again): not tested, see the starting state. A related `0x8889000A` came up anyway in Step 4.

## Step 3: Window, tray, autostart, single instance

- Closing the window hid it; the tray icon was filled.
- Tray menu: the status line was right. "Stop sharing" made the icon an outline and the item read "Start sharing"; that filled it again (log `Sharing stopped`, `Sharing started`, no crash). "Open doubleSound" showed the window.
- With the window hidden, a double-click on the exe brought the window to the front; still one tray icon.
- Efficiency mode was off with the window shown and hidden. This PC's Task Manager has no efficiency-mode column, so it was read through the API: priority Normal, no power throttling.
- "Start with Windows" wrote `"%LocalAppData%\Programs\doubleSound-check\doubleSound.exe" --minimized` to the Run key.
- Quit from the tray while sharing: the process ended; the log's last line was `doubleSound exited`.
- Started as at sign-in (`--minimized`): no window, `Settings: Loaded`, `Sharing started`, filled icon, music on both. A second `--minimized` start left one process.
- "Start with Windows" was turned off again from the tray menu: the Run value went and the saved setting was false.

## Step 4: Output reconnect

- Earbuds B in their case: "Turn it on to join", amber port, dotted cable; Headphones A kept playing; "Sharing to 1 of 2".
- The earbuds paused the music player when they went into the case. The source card said "Nothing is playing. Some earbuds pause the music when you take them out."
- Out of the case: Earbuds B played again within seconds, on its own. No guard notice (Windows didn't move its output).
- Right after reconnecting, Earbuds B once logged `couldn't start: Another app is using this device on its own (exclusive mode)… (0x8889000A)` and went to Error, with no virtual mixer running. It played again about 4 s later without Try again. The same happened in Step 6. See "For later".

## Step 5: Source loss

- Picked Headphones A in "Sound from" (it was an output, and "Keep Windows on …" was on). Notice: "Headphones A is now the sound source, so it was removed from outputs. Keep Windows on Headphones A is off until you make it the Windows output." The switch was off; the card said "Windows isn't playing into this device".
- "Make it the Windows output": log `Made Headphones A the Windows output`; the switch came back on; the notice shortened to the first sentence; Earbuds B was the only output.
- Headphones A switched off: notice "Headphones A isn't connected. Sharing resumes when it's back.", Earbuds B "Paused until Headphones A is back", status "Waiting for Headphones A". Windows moved its output to the digital output meanwhile.
- Headphones A on again: source running, Earbuds B playing. Windows made Headphones A its output again by itself, so no notice. Windows output at the end: Headphones A.

## Step 6: Guard

Starting state as planned. Earbuds B out and back in: Windows kept Headphones A as its output, so the guard had nothing to undo. Earbuds B played again (with the same short `0x8889000A` blip as in Step 4). The rule-2 notice wasn't seen in this check.

## Step 7: Three outputs, lined up

Source back to the digital output: the "Keep … is off until you make it the Windows output" notice, then "Make it the Windows output" turned the switch on again. Added Headphones A and Speaker C. Speaker C played later than both headphones; delaying the headphones lined them up:

| Output | Delay | "App adds about" |
|---|---|---|
| Earbuds B | 100 ms | 240 ms (48 kHz) |
| Headphones A | 100 ms | 240 ms (44.1 kHz) |
| Speaker C | 0 ms | 140 ms (44.1 kHz) |

The figure held still while nothing changed.

## Step 8: Test sound

- While sharing: the chime played on each device only, and the music went on.
- After Stop: it played on both headphones, but not on Speaker C (no message, no sound). A second press about half a second later played it: the speaker needs a moment to wake when no stream is open, and the chime is over by then.
- Earbuds B in the case: "Not connected".

## Step 9: Music stopping and wear detection

Music paused for about 30 s: the "Nothing is playing…" line appeared and the cables stopped; it went when the music came back. No dropout lines in the log. With one earbud out, the same line explained the silence.

## Step 10: Long listen

About 7 minutes instead of 60, the user's choice: one Earbuds B bud and one Headphones A cup, music from the digital output. No crackles heard; no dropouts; the newest `capture ended` line read `losses 0, resumes 1, Pro Audio priority yes`. Speaker C, still in the list as an idle output, reconnected by itself during the run and was then removed.

## Step 11: Theme and look

- Light/dark and contrast themes: not tested (the user kept the Windows theme as it was).
- Narrowest window: nothing overlapped. Earbuds B's name, "Sharing to…" and "Keep Windows on Digital Ou…" shortened with "…" and showed the whole text on hover. The volume sliders' thumbs looked cut in half at that width.
- Minimised while sound flowed, then restored: the cables moved again.
- Keyboard pick in "Sound from": the source changed only on Enter, once per Enter, not on every arrow key.
- The user's feedback on the window (for the next design pass):
  - "Add output" should sit right under the list of outputs, joined to the source by a grey cable, as if an empty slot is always plugged in.
  - Smooth transitions when lists, switches and details open, for every component. This replaces the rule that only the cables move.
  - Seen during the check: the first-run list is long (the virtual mixer's endpoints and devices that aren't connected), and a tall window leaves a large empty area above the content.

## Step 13: Restore

- Windows output: left on the digital output, at the user's request (doubleSound uses it as its source).
- The virtual mixer app wasn't running before, so it stayed closed. Theme unchanged.
- doubleSound kept running from `%LocalAppData%\Programs\doubleSound-check`, with its settings file (resumes sharing from the digital output, keeps Windows on it). "Start with Windows" is off; the Run value is gone.

## For later

- **Short `0x8889000A` after an output reconnects.** Earbuds B reported exclusive mode for a moment right after connecting, with no other audio app running, and recovered within about 4 s. Treat `0x8889000A` just after a device appears as transient: retry on a short timer before showing Try again.
- **Test sound on a sleeping speaker.** Start the chime with about 1 s of silence (or hold the stream open briefly) when the output isn't already streaming.
- **The log** writes "Source …: Missing (reason)" and then "Source …: Missing" again.
- **Volume slider thumbs** are clipped at the window's minimum width.
- **Window feedback** from Step 11: "Add output" on a grey cable, smooth transitions everywhere, a shorter first-run list, less empty space in a tall window.
- **Not tested here:**
  - exclusive mode with Try again (no virtual mixer);
  - the guard's switch back (Windows didn't move its output);
  - light/dark and contrast themes;
  - a 60-minute listen (7 minutes done);
  - Step 12: a switched-off device reported as Unplugged (spec 10 Q6), and Earbuds B on classic Bluetooth instead of LE Audio (spec 10 Q5);
  - a real sign-in with "Start with Windows" on;
  - a run on a different PC (spec 9).
