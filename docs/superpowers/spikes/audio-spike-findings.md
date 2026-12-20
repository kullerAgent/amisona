# Audio spike findings

> **Note for readers:** this is a dated project note from before the first public release. The app was then called doubleSound; it is now Amisona. Device names are placeholders. Branch names, commit ids and the build plans ("Plan 1" to "Plan 4") refer to the earlier private history of the project and are not part of this repository.

Date run: 2026-10-30
Windows version and build: Windows 11 25H2, build 26200
Devices (generic names): Headphones A (classic Bluetooth), Earbuds B (classic Bluetooth or LE Audio), Digital output (S/PDIF, nothing connected)

Each section: what was done, what was observed, and what it changes in the spec or Plan 2.

## Starting state (restored at the end)

- Windows output: the virtual mixer's input (silent while the mixer app is closed)
- Communications device: a USB headset (not used in the tests)
- Earbuds B "Use LE Audio when available": no per-device switch; the global switch (Settings → Bluetooth & devices → Devices → Device settings) was ON; Earbuds B were connected over LE Audio (48 kHz endpoint); Headphones A over classic Bluetooth (44.1 kHz)
- Headphones A Windows volume and mute: 100 %, not muted
- Earbuds B Windows volume and mute: 52 %, not muted
- Digital output Windows volume and mute: 72 %, not muted
- Network (Wi-Fi or Ethernet), and whether it was changed for the test: Wi-Fi (on the chip it shares with Bluetooth), not changed
- Virtual mixer app running? (quit for the test, restarted at the end): yes, quit for the test
- Capture buffer used by the spike (`ShortLoopbackCapture.DefaultBufferMs`): 30 ms

## Q1. Loopback → shared-mode playback quality and added latency

**Works, but only with polling outputs for LE Audio earbuds, and the backlog must be trimmed.**

- Default setup: Headphones A (classic, 44.1 kHz) as the Windows output, `copy --from <Headphones A> --to <Earbuds B (LE Audio, 48 kHz, resampling)>`.
- **Event-driven shared-mode `WasapiOut` froze on the LE Audio endpoint.** The player read once, then never again ("no reads in this interval" every 2 s, buffer overflowing, no error, no "playback stopped"). The user heard nothing on Earbuds B. Capture was fine (≈2000 ms per 2 s).
- **Polling `WasapiOut` (`--sync poll`) worked:** the user heard Earbuds B clean, no crackles or dropouts, with 44.1 → 48 kHz resampling.
- Delay: the user rated Earbuds B "clearly behind" Headphones A. Stats: `buffered min 290 / avg ~313 ms`, `est. app latency ~383 ms`, flat for 90 s (no drift), 1 underrun at start-up only, 0 overflows, `not captured since start` 5–49 ms (no capture loss). About 300 ms of audio piled up while the player started, and the spike never trims it; the app's own share would otherwise be ~70–100 ms on top of each device's Bluetooth delay.

## Q2. Does the capture device's Windows volume or mute affect the loopback signal?

**No. Loopback is captured before the endpoint's volume and mute are applied.**

- Headphones A as the Windows output, music playing, `level` for 45 s + 25 s: peak stayed 0.4–0.7 at Windows volume 100 %, 50 % and 10 %, and while muted (e.g. `windows volume 100%  muted True` → `peak 0.610 … 0.531`).
- Digital output as the Windows output, music playing (inaudible), `level` for 20 s: peak 0.2–0.35 both unmuted and muted.
- When the music was paused, a hardware output delivered **0 ms** of audio per 0.5 s (no packets at all). Earlier, the virtual mixer's input delivered a continuous ~500 ms of silent audio per 0.5 s instead.

Impact: spec section 10.2's "doesn't affect" outcome applies: output volumes are independent of the capture device's volume, and no hint is needed in the "Sound from" card. A muted spare output still works as a source. Silence on a hardware source means no packets, so CaptureSource's silence filler (spec 6.3) is required.

## Q3. Two Bluetooth outputs plus Wi-Fi stable for 15 minutes?

**The connections are stable, but there were audible cracks, caused by clock drift between the source and the Bluetooth outputs.**

Setup: the digital output was the Windows output, with music streamed over Wi-Fi in a browser. The run was `copy --from <Digital output> --to <Headphones A> --to <Earbuds B (LE Audio)> --sync poll --seconds 960`, and the user wore one earbud plus one headphone cup.

- **Stability:** 16 minutes with no disconnects and no overflows. There was 1 capture loss of 175 ms, at 1m58s. Wi-Fi was busy streaming throughout.
- **Start-up:** Earbuds B began with a ~320 ms backlog and Headphones A with ~50 ms, so the two were out of step. At ~1m56s Earbuds B's backlog collapsed to ~50 ms (coinciding with the capture loss). After that both sat at ~50 ms and the user heard them "fully synched".
- **Cracks:** the user reported cracks at 0:42, 1:58–2:05, 2:15, 2:30, 2:42, 3:41, 7:50, 10:18, 11:38 ("cracks and some lags"), 12:00 ("bigger") and 12:38. These match the underrun counts per minute:

| Minute | Underruns, Headphones A | Underruns, Earbuds B | Note |
|---|---|---|---|
| 0–1 | 5 / 21 | 1 / 2 | Earbuds B still on its start-up backlog |
| 2–5 | 18 / 9 / 25 / 15 | 17 / 10 / 23 / 13 | |
| 6–7 | (paused) | (paused) | an earbud came out, the earbuds' wear detection paused the browser, and silence counted as underruns |
| 8–15 | 11 / 8 / 17 / 29 / 12 / 11 / 7 / 17 | 10 / 8 / 17 / 30 / 11 / 12 / 8 / 18 | minute 11 is the worst, matching "cracks and some lags" |

- **Root cause, confirmed with a follow-up run:** each output was primed with 100 ms of extra silence (`--prefill 100`), and Speaker C (a Bluetooth speaker) was added as a third output. Every output's buffer still drained steadily to a ~50 ms floor: Headphones A in ~8 s, Speaker C in ~46 s, Earbuds B in ~86 s. Underruns then started on all three. Across both runs, capture delivered ~99.75 % of wall-clock time (e.g. 60 110 ms of audio per 60 263 ms). **The USB digital output's clock runs ~0.25 % (≈2 500 ppm) slower than the Bluetooth outputs.** (Corrected later: this was audio lost by the capture, not the clock. See "Plan 2 hardware check" below.) Extra reserve only delays the underruns; rate matching (the drift controller) is required. With a Bluetooth source (Q1) the drift was negligible: 1 underrun in 90 s.
- **Three Bluetooth outputs (two headphones and a speaker) plus Wi-Fi worked together.** Connecting the speaker made Headphones A disconnect once; the user reconnected them manually and all three then played.
- **Sync between devices:** with equal app-side buffers (~50 ms each at the end of the follow-up run), Headphones A and Earbuds B sounded in sync, and Speaker C was "slightly delayed". That difference is the device's own Bluetooth latency, which is what the per-output delay slider is for.

## Q4. IPolicyConfig default switching on Windows 11 25H2

**Works.** `set-default` (IPolicyConfig on an STA thread, console + multimedia roles) succeeded every time it was used: during development (virtual mixer input → digital output → back) and in this session (→ Headphones A, → digital output, → Earbuds B, → Headphones A). Every call returned exit 0, meaning Console and Multimedia changed to the requested device and the Communications device stayed the same.

`watch` showed each switch arriving as two `default` events per role, about 10 ms apart, so OutputGuard must de-duplicate and ignore the events its own switch causes.

## Q5. Earbuds switching classic ↔ LE Audio: endpoint IDs, names, mix formats, event order

**Mode switch not tested today:** there's no per-device switch, and the global "Use LE Audio when available" switch only takes effect after a restart, which wasn't possible during this session (the switch was put back to ON).

Evidence from earlier days: in classic mode Earbuds B appeared as `Headphones (2- Earbuds B)` and were reachable through MME; in LE Audio mode the visible name is the same, `Headphones (2- Earbuds B)`, but the endpoint is only reachable through WDM/WASAPI and accepts only 48 kHz. Whether the endpoint ID differs between modes is still open.

Reconnect in the same mode (both devices switched off, then on, `watch` running):
- Each device came back on the **same endpoint ID** as before.
- Headphones A: `state Unplugged` then `state Active` 33 ms later.
- Earbuds B: four `format` events, then `state Active`, then three more `format` events 5 s later (LE Audio renegotiating its stream format).
- **No `default` change:** Windows kept the virtual mixer's input as its output. On an earlier day Windows did switch to Headphones A on reconnect, so this varies.
- Noise: ghost HDMI/display endpoints toggled `Unplugged` ↔ `NotPresent` repeatedly; the engine must only react to transitions into or out of `Active`.

## Q6. Switched-off Bluetooth devices: Unplugged or NotPresent (classic and LE Audio)?

**Unplugged** in both connection types seen today: Headphones A (classic) and Earbuds B (LE Audio) were both listed as `Unplugged` while switched off, with the same endpoint IDs as when active. The spec's catalog rule (list Active and Unplugged, ignore NotPresent) holds. The second mode for Earbuds B (classic) was not tested (see Q5).

## Other observations

- **Audio captured during silence:** hardware outputs (Headphones A, the digital output) deliver no packets at all when nothing plays. The virtual mixer's input delivered continuous silent audio.
- **Device loss** (`copy` to Headphones A and Earbuds B; Earbuds B put in their case, then taken out):
  - `format` ×3 (within 6 ms), then `state Unplugged` (15 ms later), then Earbuds B `playback stopped 0x88890004` (AUDCLNT_E_DEVICE_INVALIDATED) 8 ms after that. The state event and the player error arrive within ~10 ms, in either order.
  - Headphones A kept playing undisturbed.
  - Taken out of the case: `format` ×4, then `state Active` on the **same endpoint ID** (about 6 s after it went away), then one more `format`. The spike doesn't reattach, so Earbuds B stayed silent; the app must reattach.
  - No `default` change, either here or on the earlier reconnect.
- **Buffer drift over 15 minutes:** dominated by the ~0.25 % source/output difference (see Q3; later traced to capture loss). Every output sat at the ~50 ms floor with regular underruns; there was no slow creep upward.
- **Earbuds' wear detection:** taking an earbud out paused the music in the browser (the source app), so all outputs went silent. This isn't an app failure, but users may report it as one.
- **Ghost endpoints:** display/HDMI endpoints that aren't present toggle `Unplugged` ↔ `NotPresent` repeatedly. Only transitions into or out of `Active` matter.
- Capture buffer used: 30 ms (`ShortLoopbackCapture.DefaultBufferMs`). One 175 ms capture loss occurred in 16 minutes.

## Changes needed in the spec / Plan 2

1. **Spec 4 and 6.4 (outputs):** use **polling** shared-mode `WasapiOut` (`useEventSync: false`), at least for LE Audio endpoints. Simplest is polling for every output. Event-driven playback froze silently on the LE Audio earbuds.
2. **Spec 6.4 (drift controller):** mandatory, not a refinement. Observed mismatch: ~0.25 % between a USB digital source and Bluetooth outputs (later traced to capture loss; the real clock difference is under 0.01 %). The ±0.5 % adjustment range covers it. Spec 9's drift test (±100 ppm) must use ±3 000 ppm.
3. **Spec 6.4 (start-up alignment):** each output starts with a different backlog (~50–360 ms, depending on the device's start-up time). On each output's first read, trim its buffer down to the safety margin, so all outputs start in step. Raise the margin from 30 ms to **90 ms**: polled players pull ~40 ms at a time, and Windows' 15.6 ms timer ticks need ~20 ms of headroom beyond a 40 ms pull. (60 ms was tried first; a timer-tick model in Plan 2 still underran with it.)
4. **Spec 3 (latency):** the app adds roughly 110–160 ms (30 ms capture + 90 ms margin + 40 ms output, estimated) on top of each device's own Bluetooth delay. Devices differ audibly: a Bluetooth speaker was later than the headphones.
5. **Spec 6.3 (capture):** 30 ms buffer, polled. One 175 ms loss in 16 minutes is acceptable for v1; keep loss detection in the log. (Superseded: see "Plan 2 hardware check" below.)
6. **Spec 6.1 / 6.5 (events):** react only to transitions into or out of `Active` (ignore `Unplugged` ↔ `NotPresent` noise). Treat an output's playback error `0x88890004` like that device going inactive (it arrives within ~10 ms of the state event, in either order). Debounce `format` events (bursts of 3–5 around every LE Audio connect) for ~1 s before restarting an output.
7. **Spec 6.6 (guard):** Windows didn't switch its output on any reconnect today, but it did on an earlier day, so keep the guard. De-duplicate the doubled `default` events (see Q4).
8. **Spec 10:** mark the spike done and link this file. Q5's classic ↔ LE Audio switch is still open (it needs a restart); recheck the endpoint ID across modes when possible.

## Plan 2 hardware check: capture losses

Measured later on the same PC, 5 minutes per run, with music playing on the USB digital output (S/PDIF) as the source.

- **NAudio's `WasapiCapture` loses audio.** In polling mode it sleeps half its buffer between polls (15 ms for 30 ms). Windows' default timer ticks every 15.625 ms, so that sleep often lasted two ticks (31 ms), longer than the buffer, and WASAPI dropped audio. A probe with the same settings saw **64 data discontinuities, about 640 ms of audio lost, in 5 minutes**.
- **In the engine** this showed as repeated small losses: every output's buffer dropped at the same moment, and about every 7 minutes an underrun followed (4 in 30 minutes).
- **A 200 ms buffer, polled every 10 ms on an MMCSS "Pro Audio" thread, lost nothing:** 0 discontinuities in 5 minutes; the longest wait between two polls was 17 ms.
- NAudio's capture thread also calls `IAudioClient.Stop()` outside any try/catch when it ends, so a vanished source device can end the process.

Impact: the engine runs its own capture loop with those settings, catches every error on its thread, and counts discontinuities (spec 6.3, section 8).

**The "0.25 % slower digital output" was this loss.** With the engine's own capture loop, a 30-minute run from the digital output to both headphones lost nothing. Its drift avg ended at +47 to +69 ppm, where the same setup with NAudio's capture had ended at about −1 500 ppm and the spike had read about −2 500 ppm. Losing ~640 ms per 5 minutes is ~2 100 ppm of the source's audio. The drift controller saw a source that delivered less than it should and slowed down to match. The spike's "capture delivered ~99.75 % of wall-clock time" fits the same loss: the probe's 640 ms per 5 minutes is 0.21 %. The real clock difference between the digital output and the Bluetooth outputs is under 0.01 %. The drift controller is still needed, because even 100 ppm adds up to 360 ms an hour. Full run: `engine-hardware-check.md`.
