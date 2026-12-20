# App redesign hardware check (Plan 4, Task 18)

> **Note for readers:** this is a dated project note from before the first public release. The app was then called doubleSound; it is now Amisona. Device names are placeholders. Branch names, commit ids and the build plans ("Plan 1" to "Plan 4") refer to the earlier private history of the project and are not part of this repository.

Dates: 2026-11-28 and 2026-11-29. Run with the release exe (`scripts/package.ps1`) built from branch `feat/plan-4-redesign`, in its own folder (`%LocalAppData%\Programs\doubleSound-plan4`), and started through WMI so it ran outside Claude's container.

Two builds were used:
- **Build 1**, from `e71dee2` (the final review's fixes included): the first run, the long listen and the 13-hour log.
- **Build 2**, from `0b7ba5e` (build 1 plus the fix for the long source name, below): a start with saved settings, the live check of that fix, and the test sound.

The user chose which steps to do and stopped before the end. **Only what the sections below say was seen counts as checked.** Everything else is under "For later".

## Setup

| Name here | Device | Format |
|---|---|---|
| Speaker C | Bluetooth speaker | 44.1 kHz, stereo |
| Digital output | USB S/PDIF output (nothing plugged in) | 48 kHz, stereo |
| Headphones A, Earbuds B | the headphones of the earlier checks | not used in this check |

The PC also has a wired USB headset, display audio and a virtual mixer's endpoints. The virtual mixer wasn't part of the check.

**Starting state:** the Windows output was the digital output. Windows was in dark mode with no contrast theme and with animation effects on. "Start with Windows" was off (no Run value), and a settings file existed. The user asked that no Windows setting be changed without their agreement. No theme, contrast or animation setting was changed.

## Results

| Step | Result |
|---|---|
| 1. Starting state and the build | Done |
| 2. First run and the folded list | **Partly.** What was read passed; the motion, keyboard and two-headphone parts weren't checked. |
| 3. The window and its motion | **Not run** as a list. Before the check, the user opened a Debug build of the branch and said "everything looks good". |
| 4. Themes and size | Not run |
| 5. A short exclusive-mode error after a reconnect | Not run (skipped by the user) |
| 6. Test sound on a sleeping speaker | **Partly.** On Speaker C the user heard both beeps. The wait wasn't timed, the port's pop wasn't seen, and the headphones weren't tried. |
| 7. Guard | Not run (skipped by the user) |
| 8. Long listen | **Partly.** 70 minutes with no crackles reported, but on Speaker C alone, not on both headphones |
| 9. The log lines | **Partly.** Nothing wrong in the log, but the two fixed cases didn't come up |
| 10. The rest | Not run |
| 11. Restore and write-up | Done |
| 12. A real sign-in | Not run (skipped by the user) |

**Found and fixed during the check:** a long source name in "Sound from" was cut off without an ellipsis. See below.

## Step 2: First run

Headphones A and Earbuds B weren't connected, so this ran with Speaker C. The settings file was moved aside for a fresh start and put back at the end. The screen was read through UI Automation.

- The connected real devices were listed. The other 13 were under "N more devices", each with its reason: not connected, virtual or hands-free.
- Windows had made Speaker C its output when it connected, so "Sound from" started on Speaker C. "Use it" set the digital output as the source and showed "Make it the Windows output", already on.
- With the user's agreement, Speaker C was ticked and sharing started. The log had `Made Digital output the Windows output`, `Sharing started`, the source `Running` and the output `Playing`, and the Windows output was the digital output again.
- Not checked: the motion (the list's reveal, the crossfade to the main window and the bloom), and moving through "Sound from" with the arrow keys.

Pictures of the live main window while sharing showed the tinted title bar (dark mode), the level bars, the halo ring and the lit cable. A fader at 100 stayed inside its rounded corners. The settings switches read "Keep Windows on Digital output" on and "Start with Windows" off.

## The long source name (found, then fixed)

- **Found in build 1:** the source's real name was too long for "Sound from" and stopped in the middle of a word, with no "…". The renders used short names, so they didn't show it.
- **Cause:** the template's horizontal `StackPanel` gave the name endless width, so it never trimmed.
- **Fixed in `0b7ba5e`:** a `Grid` now limits the name's width, and it ends in "…" when it doesn't fit. Two tests in `StylesTests` cover it, and the render tool's states screen has a long name.
- **Checked:** in the off-screen renders at both window sizes, and in build 2's live window.

## Step 6: Test sound on a sleeping speaker

Build 2, on Speaker C. Sharing was stopped and nothing changed in the log for over two minutes before each press. Each press was made once, through UI Automation.

- **First press:** the user couldn't say whether they had heard the whole chime, because they hadn't been told what it sounds like. This press doesn't count. The only picture, taken just after it, shows no pop at the port; the pop is short, so it may have been missed.
- **Second press:** the user knew to listen for two short beeps, low then high, and heard both. The app's volume for Speaker C was 50. It had been 100 a few minutes earlier, and the check didn't change it.
- Not confirmed: the one-second wait (nobody timed it) and the port's pop. The headphones weren't tried.

## Step 8: Long listen

Build 1, from the digital output to Speaker C alone, for 70 minutes. The plan asked for 60 minutes on Headphones A and Earbuds B, so the two-output listen is still to do. Whether the window was shown or hidden wasn't recorded, so this doesn't show that the motion leaves the audio alone.

- The user reported no crackles, and the details showed no dropout line.
- Speaker C went to Waiting once, about a minute after the start, and was playing again by itself 3 s later. The log gives no reason.
- The newest `capture ended` line at Stop read `losses 0, resumes 1, Pro Audio priority yes`.

## Step 9: The log lines

The log covers build 1 for about 13 hours:

- no WARN or ERROR lines, and no capture losses;
- about 10 hours in, Speaker C went to Waiting, in one line, and didn't come back before the app closed;
- the display audio was added as an output, played, and was removed 7 s later;
- the app exited cleanly (`doubleSound exited`) one second after Windows logged a shutdown, restart or sign-out.

**What this doesn't show:**
- No output waited with a reason, so the rule against a second, bare `Waiting` line wasn't exercised.
- There were no timed retries.
- The source never went missing.

These cases are covered only by unit tests.

Build 2's first start loaded the settings file, and sharing started. Speaker C went from Waiting to Playing 4 s after that. Windows kept the digital output as its output, so the guard had nothing to undo.

## Step 11: Restore

- **Windows output:** left on the digital output, where it was at the start, at the user's request.
- **Themes, contrast and animation effects:** never changed.
- **Settings:** the user's settings from before the check were put back, with their three outputs.
- **Daily version:** at the user's request, build 2 replaced the old version in the usual folder (`%LocalAppData%\Programs\doubleSound-check`) and in a second copy the user starts from the Desktop. The old version is kept in the usual folder as `doubleSound.old-version.exe`. Every copy was checked by its hash. Neither copy has been started since the swap, so build 2 hasn't run with the restored settings.
- **Start with Windows:** off; there is no Run value.
- **Leak check:** every result was `False` after each change.

Between the two builds, the user opened the old version (Plan 3's) from the Desktop. It loaded the settings file that build 1 had written.

## For later

**A possible fix**
- **Two quick Test sound presses while not sharing can play two chimes.** Found by reading the code; not tried on hardware. The button only blocks clicks while the first press opens the device. After that, each press opens its own player and chime. Plan 3 did this too, but the new 1 s of silence makes a second click more likely. A fix needs a guard per device, because the router makes a new output for each press while sharing is off.

**Not tested here**
- **Step 2:** the first run with Headphones A and Earbuds B, its motion, and arrow keys in its "Sound from".
- **Step 3:** the full list:
  - dragging the faders, and using them from the keyboard;
  - the settings popover's motion and focus;
  - the Add output menu by mouse and keyboard;
  - "Sound from" in the main window from the keyboard;
  - the tray menu;
  - the ambient motion, and the Stop and Start motion;
  - animation effects off.
- **Step 4:** light and dark mode, a contrast theme, the smallest window and a maximised window.
- **Step 5:** the short `0x8889000A` after Earbuds B reconnect. The wait and retries are covered only by unit tests.
- **Step 6:** the test sound on Headphones A and Earbuds B, the one-second wait and the port's pop.
- **Step 7:** the guard switching Windows back (also not seen in Plan 3's check), and Narrator reading its notice.
- **Step 8:** 60 minutes on Headphones A and Earbuds B, with the window shown for the first 15 minutes.
- **Step 9:** the no-doubled-line rule and the retry lines in a real log, and the source going missing.
- **Step 10:**
  - exclusive mode with Try again;
  - a switched-off device reported as Unplugged (spec 10 Q6);
  - Earbuds B on classic Bluetooth instead of LE Audio (spec 10 Q5);
  - a run on a different PC (spec 9).
- **Step 12:** a real sign-in with "Start with Windows" on.
- **From the final code review, not looked at:**
  - whether the title bar flashes black during a fast resize;
  - the "K ticked" text in the first run;
  - whether everything calms together when the music pauses for more than 3 s.
