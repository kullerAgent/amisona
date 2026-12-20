# Engine hardware check (Plan 2, Task 21)

> **Note for readers:** this is a dated project note from before the first public release. The app was then called doubleSound; it is now Amisona. Device names are placeholders. Branch names, commit ids and the build plans ("Plan 1" to "Plan 4") refer to the earlier private history of the project and are not part of this repository.

Date: 2026-10-30. Run with the `doublesound` CLI from branch `feat/plan-2-core-engine`.

## Setup

| Name here | Device | Format |
|---|---|---|
| Headphones A | Classic Bluetooth headphones | 44.1 kHz, stereo |
| Earbuds B | LE Audio earbuds | 48 kHz, stereo |
| Digital output | USB S/PDIF output (the usual source) | 48 kHz, stereo |
| Speaker C | Bluetooth speaker | not used in this check |

The CLI accepts any unique part of a device name, so the commands below use the generic names in their place.

**Starting state:** the Windows output was the virtual mixer's input, and the virtual mixer app was running with Headphones A and Earbuds B as its outputs. The app holds Earbuds B in exclusive mode (opening them from another app fails with `0x8889000A`), so it was closed for the check and restored afterwards.

## Results

| Step | Result |
|---|---|
| 1. Default setup | Stats pass. Listening not checked. |
| 2. Drift case, 30 min | First run: 4 underruns, caused by capture losses in NAudio's `WasapiCapture`. Re-run with the engine's own capture loop: **pass**. 0 audio lost, no underruns while music played, real clock drift under 0.01 %. |
| 3. Output reconnect | Not run |
| 4. Source loss | Not run |
| 5. Guard | Not run |
| 6. Three outputs, lined up | Not run |
| 7. Test sound | Not run |
| 8. Restore | Done |

The user chose to run only the long drift test this time. Steps 3 to 7 need someone at the PC and are left for Plan 3's hands-on testing (see the end).

## Step 1: Default setup

`run --from "Headphones A" --to "Earbuds B" --seconds 120`, with music playing on Headphones A.

- Earbuds B: buffer `avg` 80–90 ms, drift avg about −2 000 ppm, 0 underruns, 0 overruns over the 2 minutes.
- The spike's 300 ms start-up backlog is gone: the buffer sits at the 90 ms margin from the first status line.
- Whether Earbuds B still sound behind Headphones A was not checked by ear.
- This ran with the old NAudio capture. Its −2 000 ppm is most likely the same capture loss as in step 2, not clock drift.

## Step 2: Drift case, 30 minutes

`run --from "Digital output" --to "Headphones A" --to "Earbuds B" --seconds 1800`, with music on the digital output.

**First run (NAudio `WasapiCapture`, 30 ms buffer):**

- No crash and 0 overruns. Drift avg ended at about −1 500 ppm on both outputs, inside the plan's expected −2 500 ± 1 000 ppm; see the correction below.
- 4 underruns on each output, always on both outputs in the same second, about every 7 minutes. Shorter runs (12 and 5 minutes) showed the same pattern.
- Simultaneous underruns point at the shared source, not the outputs. A probe showed NAudio's capture losing audio:
  - It sleeps half its buffer between polls. Against Windows' 15.6 ms timer, that sleep often lasted 31 ms, longer than the 30 ms buffer.
  - Result: 64 data discontinuities (about 640 ms of audio) in 5 minutes.
  - A probe with a 200 ms buffer, polled every 10 ms on an MMCSS "Pro Audio" thread, lost nothing (longest gap between polls 17 ms). Details: `audio-spike-findings.md`, "Plan 2 hardware check: capture losses".
- Fix: the engine now runs its own loopback capture loop with those settings and counts losses (commits `0d3b524`, `372fa1e`).

**Re-run with the engine's own capture loop:**

The music was a looping test track instead of a streaming app. In the first run, taking the earbuds out paused the streaming app, which looked like silence. The track paused twice for 30 s, at 10 and 20 minutes, to check that music stopping and starting isn't counted as lost audio. Nobody listened; the results are from the status lines.

- **Capture:** `Pro Audio priority yes`, `lost 0` for the whole 30 minutes. `resumes after silence 1` was the start of the run. Music starting again after the pauses didn't change either counter: Windows flagged no discontinuity.
- **Underruns:** 2 per output, 0 overruns. Both outputs underran in the same second, 2 s after each pause began. None happened while music played.
- **Why the pauses underran:** a hardware source sends nothing at all while it's silent. The capture fills in silence only after a 60 ms gap, and by then each output had used up its 90 ms margin once. Nothing audible is lost, because the music has already stopped, but the counter can't tell this apart from a dropout.
- **Buffer:** `avg` stayed between 86 and 92 ms throughout, on the 90 ms margin.
- **Drift:** drift avg ended at +69 ppm (Headphones A) and +47 ppm (Earbuds B), staying between about +40 and +140 ppm after the first minute.
- No crash; exit code 0.

**Correction: the "0.25 % slower digital output" was lost audio.** The spike and the first run here read about −1 500 to −2 500 ppm of drift between the digital output and the Bluetooth outputs. NAudio's capture was losing about 640 ms every 5 minutes, which is 2 100 ppm of the source's audio. The drift controller saw a source that delivered less than it should and consumed it more slowly to make up. With nothing lost, the clocks differ by under 0.01 %. The drift controller is still needed, since even 100 ppm adds up to 360 ms an hour, and its ±0.5 % range is far more than enough. The spec and the spike findings are corrected to match.

## Step 8: Restore

Restarted the virtual mixer app, which kept Headphones A and Earbuds B as its outputs, both running. Made its input the Windows output again.

## For Plan 3

- Steps 3 to 7 still need a hands-on run: output reconnect (earbuds in and out of the case), source loss, guard, three outputs with delays, test sound. Do them with the app.
- **Underruns when the music stops.** A hardware source going silent costs each output one underrun (see step 2). The window shouldn't present those as dropouts. Publishing the silence from the capture loop at its next poll (already a Plan 3 note) would remove most of the gap. Otherwise, an underrun just after the source went quiet can be counted as "source silent" instead.
- The virtual mixer app takes Earbuds B in exclusive mode. When doubleSound can't open an output with `0x8889000A`, the window should say another app is using the device, not just "error".
- Bluetooth headphones taken off the ears can pause the music app. For the user, this looks like doubleSound went silent; the source card's level meter (spec 7) shows the difference.
- Windows moved its output to Headphones A as soon as they connected, earlier the same day, so the guard (spec 6.6) is needed.
