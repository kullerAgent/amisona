# Checks before the first public release (0.9.0-beta)

Dates: 2026-11-29 and 2026-11-30; the first run on GitHub and the fix it led to, 2026-12-20. These are the checks made while the project was prepared for its first public release. Device names are placeholders, as in the earlier notes.

**Only what the sections below say was seen counts as checked.** Everything else is under "Not done".

## Results

| Check | Result |
|---|---|
| 1. Build and automated tests | **Pass.** 0 warnings, 737 tests (Core 510, App 227), before and after the changes; 738 (App 228) since the fix in section 6 |
| 2. Libraries with known security problems | **None found** |
| 3. The zip, without opening the app | **Pass** |
| 4. README and START-HERE.txt read by a new-user reviewer | Done, by an AI reviewer. Not by a person. |
| 5. Opening this version on the PC it was made on | **Partly.** The log shows a clean start; nobody looked at the window or listened. |
| 6. Another PC | Not done (skipped by the user) |
| 7. One hour on two headphones | Not done (skipped by the user) |
| 8. "Keep Windows on …" switching the Windows output back | Not done (skipped by the user) |
| 9. A real sign-in with "Start with Windows" on | Not done (skipped by the user) |
| 10. The build-and-test workflow on GitHub | The first run found a timing fault in the app: 736 of 737 tests passed. Fixed, see section 6. Later runs are on the project's Actions page. |

## 1. Build and automated tests

`dotnet build Amisona.slnx --no-incremental` and `dotnet test Amisona.slnx`.

- Before any change: 0 warnings, 0 errors, 737 tests passed.
- After the changes: the same.
- The only change to the tests was the made-up device name in their test data. A code review compared every changed line: no test checks anything different, and no two devices in one test share a name now.
- The tests use made-up devices. None needs sound hardware. Some open windows off the screen and write to a registry key of their own.

## 2. Libraries

`dotnet list Amisona.slnx package --vulnerable --include-transitive` reported no vulnerable package in any project, direct or indirect.

`--deprecated` reported xunit 2.9.3 and its parts as "legacy". They are used only by the tests and are not inside Amisona.exe.

## 3. The zip, without opening the app

Built with `scripts/package.ps1`, then extracted into a new folder.

- It holds one folder, `Amisona`, with six files: `Amisona.exe`, `START-HERE.txt`, `README.md`, `LICENSE.txt`, `THIRD-PARTY-NOTICES.txt` and `DOTNET-THIRD-PARTY-NOTICES.txt`.
- `Amisona.exe` reports version 0.9.0-beta. It isn't signed.
- `DOTNET-THIRD-PARTY-NOTICES.txt` is the same, byte for byte, as the notices file of the .NET runtime package that was built in.
- Every link in the zip's README goes to the web, to a place in the README, or to a file in the zip.
- The bytes of `Amisona.exe` were searched for folder paths and names from the PC it was built on. None were found. The only folder paths inside are build paths that came with the NAudio library's own files.
- The pictures and icons hold no text or camera metadata.
- Not checked: the Windows SmartScreen warning and the browser's download warning. They only appear for a file that was downloaded.

The install steps in the README were compared with this zip. Nobody has tried them on another PC.

## 4. README and START-HERE.txt

A reviewer that had seen only those two files read them as a new, non-technical user whose first language isn't English. It was an AI reviewer, so this doesn't replace a test with a real person.

What it found, and what changed:

- The echo advice contradicted itself for two headphones. The README now says plainly that the device the sound comes from always plays first and has no Delay slider, and gives steps for using an unused output as the source.
- "Sharing to 2 of 2" was wrong for one ticked device. Both texts now give the text for one and for two.
- A new device starts at volume 100. Both texts now say so.
- The extract, update and remove steps didn't say what to click or which folder to delete. They do now.
- While the steps were compared with the zip, it turned out that a zip with loose files scatters them when someone extracts it into Documents. The zip now holds one `Amisona` folder.

## 5. Opening this version on the PC it was made on

A trial build of 0.9.0-beta, from the same code as the release except the fix in section 6, was started from a test folder, outside Claude's container (through WMI). The old version, doubleSound, had been quit first. It was this PC's first start of a build with the new name, so it also went through the step that copies the old version's settings.

**Starting state:** the Windows output was the digital output, which is also the saved source. "Start with Windows" was off for both names. The new name had no settings, log or unpacked files. The old version's settings had three outputs; one of them, Bluetooth headphones, was connected.

**What the log shows:**

- `Amisona 0.9.0.0 starting`, `Copied the settings from doubleSound`, `Settings: Loaded`, `Sharing started`.
- The source `Running`, the connected output `Playing`, and the two outputs that weren't connected `Waiting`.
- 14 seconds later the connected output went to `Waiting`: the headphones had disconnected from Windows. They weren't connected again.
- The app then ran for about 15 hours. The log has no WARN or ERROR line and no further line at all.

**What else was checked:**

- The copied settings file was the same as the old one, byte for byte. The old file's date didn't change.
- The Windows output was the same device before and after.
- No "Start with Windows" entry was written for either name.
- Nothing was written into the private copies of the app-data folders that Claude's container keeps.

**Not confirmed:**

- What the window showed, and whether music was heard. The user didn't look or listen.
- Test sound.
- Quit from the tray menu. The test copy was closed by ending its process.
- Reconnecting the headphones.
- Going back to the old version.

**Restore:** the test copy's settings folder, log folder, unpacked files and test folder were deleted. The old version's settings and logs weren't touched. The old version wasn't started again as part of the check.

## 6. The first run on GitHub

The build-and-test workflow ran on a GitHub machine for the first time on 2026-12-20, while the project there was still private. The build had no warnings, and the tests that open windows passed. One test failed: `The_name_is_free_again_once_the_first_copy_exits`.

**The fault:** the app claims a name so that only one copy runs. When it let go of the name, the .NET thread pool could hold it a moment longer. On this PC a test program saw that 98 times in about 222,000 tries, for up to 37 ms on a busy PC. Nobody saw it happen in the app, and Windows frees the name anyway when the app has closed.

**The fix:** `SingleInstance` now waits on a thread of its own and ends that wait before it lets go. Asking the thread pool to confirm that it had finished was tried first and wasn't enough.

**Checked:** a new test claims and frees the name 10,000 times. It failed on the old code and passes on the new code. The tests of this part then ran 108 times on a busy PC, six copies at once. The name was free every time. Four of those runs failed for another reason: copies running at the same time share one test registry key. A normal test run uses one copy.

The app with this fix hasn't been opened.

## Not done

- **Another PC**, **Windows 10** and **PCs with an ARM processor**.
- **One hour on two headphones.** The longest listen on two headphones is still about 7 minutes, from the Plan 3 check.
- **"Keep Windows on …" switching the Windows output back.** It is still covered only by automated tests.
- **A real sign-in with "Start with Windows" on.**
- **Everything in "For later" of `app-redesign-check.md`.** Nothing there was done in this check.
- **Two quick Test sound presses while sharing is off.** The code still lets each press open its own player, so the beeps can play twice. It wasn't tried on hardware and wasn't changed.
