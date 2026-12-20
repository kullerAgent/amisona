# doubleSound — Plan 4 addendum: window redesign and fixes

> **Note for readers:** this is a dated project note from before the first public release. The app was then called doubleSound; it is now Amisona. Device names are placeholders. Branch names, commit ids and the build plans ("Plan 1" to "Plan 4") refer to the earlier private history of the project and are not part of this repository.

Date: 2026-11-27
Status: approved in brainstorming (2026-11-27); passed spec review
Amends: `2026-10-30-doublesound-design.md` (the main spec), sections 6.1, 6.4, 6.5, 7, 8 and 9. Where they differ, this addendum wins.

## 1. Why

Plan 3's hands-on check (`docs/superpowers/spikes/app-hardware-check.md`, Step 11 and "For later") and two weeks of daily use left:
- The user's feedback on the window. It should look cleaner and more current, not just get a new layout. "Add output" should sit right under the outputs, on a grey idle cable. Everything that opens, closes or changes should move smoothly. The first-run list is too long, and a tall window leaves empty space above the content.
- Three small engine and app faults: a short exclusive-mode error after a reconnect, a test chime lost on a sleeping speaker, and a doubled log line.
- A report that old log files weren't deleted. That turned out not to be an app fault (section 4.4).

The style was chosen from researched references and clickable mockups during brainstorming. These were Sonos and Apple's output pickers, the Philips Hue, Opal and TIDE tile faders, Luma's floating controls and Lovi's halo button.

## 2. Window design

This replaces the main spec's section 7, "Main window" and "Visual style", and amends its first run and tray.

### 2.1 Layout: a top-down patch bay

From top to bottom:

1. **Top row.**
   - On the right, a status chip with a dot and the status text. The texts are today's `Texts.SharingStatus`, such as "Sharing to 2 of 3", "Not sharing" or "Waiting for Digital output". The dot shows the state:
     - signal colour, breathing, while sound flows;
     - accent while sharing but nothing flows;
     - grey while not sharing.
   - Next to it, a settings button. It opens a popover with the two switches, "Keep Windows on <device>" and "Start with Windows". Their behaviour is unchanged (main spec 6.6, 6.8).
2. **Notice strip** (when there is a notice): a glass strip that slides in under the top row, with the notice text and Dismiss. The texts are unchanged, and the strip is announced to screen readers as today.
3. **Source card**, full width:
   - left: "Sound from" and the device name at 21 px with its dropdown. Below it, "Your Windows output", or "Windows isn't playing into this device" with **Make it the Windows output**;
   - middle: the **level history**. It shows rounded bars of the last ~3 s of the levels in the snapshots, newest on the right, and replaces the segmented meter. Like today's meter, it keeps updating with animation effects off, because it's live data, not decoration;
   - right: the **halo button**, a 56 px round power button. It's the one main action: Start or Stop sharing. Its screen-reader name is "Start sharing" or "Stop sharing". While sharing, it's filled with the accent and sends out slow halo rings. Stopped, it's a glass circle;
   - below it, the existing lines ("Nothing is playing…", the source's status and losses) keep their text;
   - the source port sits on the card's bottom-left edge.
4. **Outputs.** A bus line runs from the source port down the left side. Each output tile branches off it with a rounded elbow that ends at the output's port dot:
   - While sound flows to an output, its branch and the bus above it are the signal colour, with a soft glow and a slow travelling light. Otherwise they're a dotted idle line.
   - The last slot is always **Add output**: a dashed tile on its own idle branch, as if an empty slot is always plugged in.
   - With no outputs, a line in place of the tiles says how to add one, and the Add output slot stays.
5. There is **no footer**. The old transport bar and its two switches are gone.

Content starts at the top. In a tall window the outputs list grows; when it runs out of height, it scrolls while the top row and the source card stay. The content is at most 880 px wide, centred. The window opens at 760×640, minimum 560×460. The old minimum width of 840 existed only for the slider row.

### 2.2 Output tiles: the top row is the volume fader

Each output tile has two parts that look like one rounded tile.

- **The fader row**, the tile's top 50 px, is the volume control:
  - **Fill.** It runs from the left edge to the volume, with a thin handle at its edge, and the number sits at the right. It brightens from a quarter of its strength at the left edge to full strength at the handle. Its colour follows the state: signal while playing, caution while waiting or paused, neutral while stopped, critical in error.
  - **Name and status.** The row holds the name, the status line and the number. The port dot sits just outside the tile, level with the row, where the branch arrives. The status line uses the state's text colour, or secondary text for a stopped output.
  - **The chevron** is a sibling of the slider element, laid over the row's right end, so the slider has no interactive child. A drag that starts on the chevron doesn't set the volume.
  - **Dragging** across the row, after 4 px of movement, sets the volume to the pointer's position.
  - **Keys:**
    - the arrow keys change the volume by 5;
    - Page Up and Page Down change it by 10;
    - Home and End set 0 and 100.
  - **Opening the details.** A click without a drag, Enter, Space or the chevron opens and closes them.
  - **Screen readers.** The row is one keyboard stop. Its automation peer gives the slider's range value with the name "Volume of <output>", the status line as help text, and expand and collapse for the details. The chevron is the second stop.
- **The details**, when open, sit below the fader row, inside the tile's outline but outside the slider element. They take no drags and aren't covered by the fill. They hold:
  - the delay slider and its hint;
  - the facts as chips;
  - the whole error text;
  - the "Which one is it?" device picker;
  - Test sound, Try again and Remove (Remove last, apart, as now).

**"Connecting…".** `OutputSnapshot` gains `Connecting`. It's true while the output is Waiting with a transient-exclusive-mode retry pending (section 4.1), and the status line then says "Connecting…". Every other Waiting output keeps today's texts.

### 2.3 First run, device lists and grouping

This amends main spec 6.1 and 7. The connection label was display-only. Now the grouping below depends on it.

- `ConnectionKind` gains two values:
  - `Virtual`: the endpoint's enumerator is `ROOT`. This was checked on the test PC: all eight virtual-mixer endpoints report `ROOT`;
  - `HandsFree`: the enumerator is `BTHHFENUM`. It's checked before the general `BTH` prefix, so hands-free endpoints aren't counted as Bluetooth.

  Their chips say "Virtual" and "Hands-free".
- **Folded devices** are those that aren't connected, are virtual, or are hands-free. The rest are "connected real devices".
- **Add output menu and the first run's step 2.** Connected real devices come first. The others fold under an expander, "N more devices", where each folded device's chip says why. They can still be picked.
- **The two "Sound from" dropdowns** (the main window's and the first run's) keep their ComboBox and Plan 3's commit-on-Enter behaviour. They show connected real devices first, then a non-selectable group header, "Not connected, virtual or hands-free", and then the rest. They have no expander, so arrow keys reach every device. A virtual cable stays pickable as a source: the silent-output tip recommends one, and its **Use it** selects it directly.

**First run.** It uses the same background, glass and type, and keeps its two steps and texts:
- **Step 1:** the source dropdown, the "Make it the Windows output" switch and the silent-output tip with **Use it**, as before.
- **Step 2:** the devices to play on are pick tiles. A tick lights the tile and pops its check.
- **Start sharing** is a centred pill with halo rings in an area that never scrolls. "Tick at least one device to play on." shows when nothing is ticked.

### 2.4 Look: Ember glass

- **Background.** The window draws its own background, not Mica, so it looks the same on Windows 10:
  - a base colour with three large, soft radial colour fields, plus a fourth in the signal colour that shows only while sound flows;
  - each field fades from its peak strength at its centre to nothing;
  - the fields drift slowly, on 19–27 s cycles. Each drift goes back and forth along a straight line between two ends, and the field's radius changes evenly between two values on the way;
  - while sharing is off, the colour fields fade to 60 % of their strength. That moves the background towards the base, so no text loses contrast. When sharing starts again they fade back to full over 1.2 s, alongside the bloom.
  - **Field geometry in one place.** Each field's colour, peak strength, centre, radius and drift (as fractions of the window's size) are defined in one place. The background control and the contrast test both read them.
- **Glass.** In-window surfaces are translucent fills with a 1 px light edge:
  - in dark mode the glass is smoked: a dark fill that keeps light text readable over the colour fields;
  - in light mode it's a white fill;
  - corner radii: tiles 18, source card 20, popovers and menus 14;
  - no drop shadows: only live signal elements glow;
  - there is no backdrop blur. Over a smooth gradient a translucent fill looks the same.
- **Opaque popups.** Dropdowns, menus, the settings popover and the tray menu are separate windows in WPF and can reach past the window or sit over the desktop. They use an opaque fill, the glass already composited over the base, with the glass edge.
- **Title bar.** On Windows 11 the native title bar is tinted to the base colour.
  - It uses immersive dark mode in the dark palette.
  - WPF's Fluent theme sets its own backdrop and dark mode on the window, so the app sets the system backdrop to none and applies the caption colour after WPF does, again after every theme change.
  - In a high-contrast theme the title bar isn't tinted. Windows 10 keeps its normal title bar.
  - There's no custom chrome, so snap layouts keep working.
- **Palettes.** They follow Windows' light or dark mode, like today. A percentage is opacity over what lies below. All values were checked with one field at a time. The grid test below has the last word.

| Token | Ember dark | Ember light |
|---|---|---|
| Base | #180C0C | #FBF0E8 |
| Colour fields (colour, peak strength) | #D9573A 50 %, #8E2F66 55 %, #E39B45 32 % | #FFB096 55 %, #EDA3C6 50 %, #FFD593 50 % |
| Signal field (while sound flows) | #6FE3B8 20 % | #1D9E75 16 % |
| Glass fill / glass edge | #140A0A 55 % / #FFE2D6 15 % | #FFFFFF 62 % / #FFFFFF 95 % |
| Popup fill (opaque) / its edge | #160B0B / #FFE2D6 15 % | #FEF9F6 / #2A1712 12 % |
| Hairline (dividers inside glass) | #FFE2D6 12 % | #2A1712 12 % |
| Idle (dotted cables, stopped port, empty level bars, switch track) | #FFE6DC 24 % | #2A1712 24 % |
| Text / secondary / tertiary | #FBF3EF / #E3CDC5 / #CDB3A9 | #2A1712 / #5C433B / #674C43 |
| Accent (controls, halo, pulses) / text on accent | #FFB08A / #2A120C | #A8432A / #FFFFFF |
| Accent as text (ghost buttons, links) / accent soft (lit chips, pick tiles) | #FFBC9E / #FFB08A 20 % | #93371E / #A8432A 20 % |
| Hover fill (ghost buttons, menu rows, "N more devices", hovered or focused) | #FFE2D6 8 % | #2A1712 5 % |
| Signal (cables, ports, fills) / its text | #6FE3B8 / #A8F3D8 | #1D9E75 / #0B654A |
| Caution / its text | #FFD27A / #FFDC96 | #B7791F / #74490C |
| Critical / its text | #F07A8C / #FFA3B1 | #C42B47 / #A01B36 |
| Neutral fill (stopped tile) | #D9C1B8 | #6E5249 |
| Tile fill peak: signal, caution, critical / neutral | 20 % / 16 % | 16 %, 16 %, 14 % / 12 % |

- **Rules kept from Plan 3:**
  - one accent for controls;
  - the signal colour only where sound is live, now including the signal field and the status chip's dot;
  - caution and critical only for state;
  - Segoe UI Variable, with tabular figures for numbers that change;
  - sentence case, no exclamation marks.
- **Contrast.** Every text token must keep 4.5:1 against every surface it's drawn on. Each pair is measured at its worst point:
  - The surfaces are:
    - the bare background (first-run texts, the top row);
    - glass, and accent soft over glass;
    - the hover fill over glass, over a popup and, for "N more devices", over the bare background;
    - accent soft over the bare background (the first run's step badges);
    - a tile's fill at its peak;
    - an opaque popup;
    - and, for text on the accent, the accent fill.
  - Each translucent surface is composited over the background as it's really drawn. Fields overlap as they drift, so the test samples the background on a grid over the whole window and composites every field at each point. It does this:
    - at the default and the minimum window size, and maximised (1920 × 1032);
    - at 8 evenly spaced points along every field's drift, in every combination. Two fields stack most where their centres come closest, which can be partway along their paths, not at the ends;
    - with and without the signal field.

    The lowest ratio counts, and the test asks for 4.6:1. The small margin covers stacking that falls between the sample points. This covers light text, which is weakest over the brightest point, and dark text, which is weakest over the darkest, including where fields stack.
  - A test checks every pair (section 5). If one fails, the field geometry, the field strengths or the fill give way, not the text.
  - Tertiary text is never drawn on the bare background, only on glass and popups. Found while building Plan 4: in dark mode, where fields stack, it falls to 4.34:1 on the bare background.
  - Ghost buttons sit only on glass, and their hovered or focused fill is the neutral hover fill, not accent soft. Found while reviewing Plan 4: accent text on accent soft fell to 2.8:1 where the tip's accent-soft panel and the hover stacked on the bare background. So the first run's tip is glass with an accent edge.
- **Transient effects** are tested at their peak, on top of the drawn background, and must keep every text at least 3:1. They're capped to keep that:
  - the click pulse: 20 % dark, 30 % light;
  - the start bloom: 22 % dark, 35 % light.
  - Lights alive at the same time (quick clicks, or a click's pulse under the bloom) are scaled down together to add up to no more than the strongest single light, so stacking never passes the tested peak. Each light swells to its strength over the first tenth of its life, so the shared scaling never dims the others in one frame.

  Stopping sharing only fades the fields (see the background), so it's no separate effect.
- The values in the table were checked with one field at a time. The grid test may lower field strengths, or move or shrink the fields, where they stack. The look stays the same.
- **High-contrast theme.**
  - The gradient, glass, glows and ambient motion step back: the ambient clock's policy allows no motion, so the drift, rings, breathing dot and cable light stop, and the cables lose their glow.
  - Every token takes a system colour. This is today's ThemeWatcher mapping by name, extended to each new token, with one change: tertiary text takes the window text colour, because GrayText means "disabled" in a contrast theme; the hairline and idle lines take GrayText. A test checks that every token has a mapping.
  - The theme's own Fluent controls switch colours at once when the palette changes; only the app's tokens crossfade.

### 2.5 Motion

This replaces Plan 3's rule "Motion only means something … Nothing else animates". Everything that opens, closes or changes moves, through one shared **motion kit** in the app project. New components use the kit, so they move the same way.

**What the kit provides:**
- **Motion policies.** `IMotionPolicy` says whether animation is allowed and raises a change event. Tests inject a fake. There are two real ones:
  - `SystemMotionPolicy` follows `SystemParameters.ClientAreaAnimation` live. The tray menu uses it;
  - `WindowMotionPolicy` combines that with whether the window is shown and not minimised. Everything in the window uses it;
  - `AmbientMotionPolicy`, the ambient clock's, is the window's and never in a high-contrast theme (2.4).
- **Timings and easings** as resources:
  - fast 150 ms (hover, press), normal 260 ms (reveal, popovers, switches), slow 420 ms (screen changes);
  - "out", cubic-bezier(.2, .8, .2, 1), for movement and size;
  - "spring", cubic-bezier(.34, 1.56, .64, 1), for small things that settle: knobs, presses, chevrons and checks. WPF's `KeySpline` can't overshoot, so the kit has its own cubic-bezier easing function.
- **Reveal.** It animates a region's height and opacity, opening and closing. It measures the content first and clears the animation afterwards, so later content changes still resize the region.
- **Press.** A small spring scale on press: buttons, menu rows and the Add output slot to 90–98 % depending on their size; the first run's pick tiles and the output tiles' fader rows only to 98.5–99.5 %, where a little goes a long way.
- **Appear and leave** for list items. A removed item stays in the list until its collapse ends.
- **Popup open and close.** Popups fade, and scale from 96 % at their anchor corner. A popup that a click elsewhere dismisses closes at once, because WPF closes it before anything can animate. The closes the app makes itself, such as a pick in a menu, fade out. The settings popover and the Add output menu work from the keyboard: they take focus when they open, Tab and the arrow keys cycle inside them, and Escape closes them and gives focus back to their button.
- **An ambient clock.** It's one shared ticker for everything that moves continuously. It runs only while the policy allows animation.
- **The background layer.** It holds the colour fields and their drift, plus the pulses and the bloom.

**What moves:**

| Thing | Motion |
|---|---|
| Details, the notice strip, the "N more" expanders | Reveal |
| Popovers, menus, dropdowns, the tray menu | Popup open and close |
| Switches | The knob slides with a spring and stretches while pressed; the track colour fades |
| Buttons, chips, the fader row, pick tiles | Press |
| Chevrons | Turn over with a spring |
| Outputs added or removed | Appear and leave; the new branch fades in |
| First run to the main window | Crossfade with a 10 px rise |
| Palette change (Windows light ↔ dark) | The app's tokens crossfade over 1 s |

**Ambient motion**, on the ambient clock:
- the background drift;
- the cables' travelling light while sound flows;
- the halo rings while sharing: two, half a cycle apart, each taking 3.6 s to leave the edge and fade, so one sets out every 1.8 s;
- the status dot breathing while sound flows.

**Reactive motion**, all on the background layer:
- every click sends a soft pulse of accent light behind the glass, from the pointer (about 900 ms);
- starting sharing blooms the accent from the halo button (about 1.7 s);
- stopping fades the colour fields to 60 % over 1.2 s;
- Test sound pops the output's port and sends a small pulse when pressed, not after the chime's lead-in;
- an added output gets a pulse at its tile.

**Rules:**
- Nothing blocks input. A click during a transition acts at once and retargets the animation.
- Only the cables' light and the level history repeat faster than every 1.5 s. The level history is live data.
- The tray menu's popup motion uses `SystemMotionPolicy`. The menu usually opens while the window is hidden.
- When the policy doesn't allow animation (animation effects off, the window hidden or minimised), everything is still:
  - no ambient or reactive motion;
  - transitions apply at once;
  - state stays readable, because colours and the dotted or solid cables carry it.

### 2.6 Tray

The tray icon and menu items are unchanged. The menu gets the opaque popup look and the popup motion.

## 3. Unchanged

These stay as they are:
- the engine, guard, settings file and their rules;
- the texts, except "Connecting…" (2.2), "N more devices" and the dropdown group header (2.3);
- the tray icon, single instance and autostart;
- screen-reader names, except the fader row's new automation peer (2.2).

## 4. Engine and app fixes

### 4.1 A short exclusive-mode error right after a device appears

This amends main spec 6.5 and 8. In Plan 3's check, Earbuds B reported `0x8889000A` (AUDCLNT_E_DEVICE_IN_USE) for a moment right after reconnecting, with no other audio app running. They recovered after about 4 s, only because another device event happened to restart them.

- **The settle window.** The Router uses an injected `IClock`, as `OutputGuard` does, and records two kinds of time:
  - **Per endpoint ID**, when that endpoint last became active. This is recorded whether or not sharing is on: today `OnDeviceBecameActive` returns early while stopped, so the recording comes before that return. Keying it by endpoint also covers an automatic name-match rebind, when a device's other endpoint, with a new ID, becomes active (main spec 6.2).
  - **Per output**, when sharing last started (this covers a launch at sign-in, when Bluetooth devices come up with the app and raise no event), and when the output was added or bound by the user.

  A start on endpoint E is inside the window if either time, for E or for the output, is within **15 s**.
- **The first failure decides.** If an output start fails with `0x8889000A` inside the window, the failure is transient:
  - the output goes to **Waiting** with `Connecting` set (2.2);
  - it retries on a timer after **1 s, 2 s and 4 s**, and that sequence runs to the end even past the 15 s;
  - each failed retry is logged with "Trying again in N s." and the last with "Press Try again.";
  - if the third retry fails, the output goes to **Error** with today's exclusive-mode reason, and Try again.
- **Separate from device-lost retries.** This schedule doesn't touch the device-lost backoff (`NextRetryDelay`, 2 s doubling to 30 s, reset after `StableAfter`).
- **During a sequence:**
  - Only one sequence runs per output. A window that opens during a sequence doesn't start another.
  - A start attempt that isn't one of the sequence's timed retries doesn't count as a retry. An example is `Reconcile` re-resolving Waiting outputs on another device's event. Its failure keeps the output Waiting with `Connecting`, and its success ends the sequence.
  - Try again isn't shown during a sequence, because the output is Waiting.
- **A sequence ends**, and its pending retry then does nothing (as today's stale retries do), when:
  - the output plays;
  - it goes to Error after the third retry;
  - sharing stops, the output is removed, or the user binds another device;
  - the output is left with no active endpoint to start on, that is, `Resolve` sends it to Waiting. This includes a timed retry that finds no active endpoint: it attempts no start and doesn't count as a retry. The output is then Waiting without `Connecting`, as today. An automatic rebind to a newly active endpoint isn't this case.

  After a sequence has ended, the next in-use failure inside a window starts a fresh one. A device coming back opens a window, so a flapping reconnect is covered.
- **Try again** never starts a sequence. If its start fails with `0x8889000A`, the output shows the error again.
- **Real exclusive mode.** Outside the window, `0x8889000A` means a real exclusive-mode app and goes straight to Error, as now.
- **Plumbing.** `AudioErrors` gains `IsDeviceInUse`. `OutputFailure` carries `DeviceInUse`, so the Router doesn't parse text. `OutputStartFailure` reports `RetryIn` for these retries too.

### 4.2 Test sound on a device that isn't streaming

This amends main spec 6.4, "Test sound". When the output isn't playing (sharing off, or the source missing), the device is opened just for the chime. The stream now starts with **1 s of silence** before the chime, so a Bluetooth speaker that's asleep is awake by the time it plays. The close-down deadline grows by the same second. While Playing, the chime is mixed in at once, as now.

### 4.3 No doubled log line

The log wrote "Source …: Missing (reason)" and then "Source …: Missing" again when the reason cleared. Now a line is written when the state or device changes, or when a *new* error appears. An error that only clears, with the state unchanged, writes nothing. This applies to the source and the outputs.

### 4.4 Old log files weren't deleted: not an app fault

The October log files the user found were written while the app ran from Claude Code sessions during Plan 3's check:
- The Claude desktop app runs its sessions in an MSIX container that redirects writes under `%LocalAppData%` and `%AppData%` into its private package folder.
- The app the user starts normally never saw those files, so it couldn't delete them. In the real folder, retention works: after the last run on 24 November it held exactly the seven days from 18 to 24 November.
- A reproduction confirmed this, and the installed exe's FileLog is byte-identical to the current code.

The private copies were deleted on 2026-11-27, with the user's OK. There is no code change. Hands-on checks start the app outside that container, so it uses the real settings, log and Run key (section 5).

## 5. Testing

This amends main spec 9.

**Unit tests:**
- Transient `0x8889000A`:
  - retries at 1, 2 and 4 s, then Error;
  - a first failure at 13 s still runs all three retries;
  - straight to Error outside the window;
  - the window opens on activation while stopped, on an automatic rebind to a newly active endpoint, at sharing start, and on add or bind;
  - one sequence at a time; an unscheduled failed start during it keeps `Connecting` and doesn't count;
  - every way a sequence ends (plays, Error, Stop, Remove, a user bind, the endpoint going inactive), with the pending retry doing nothing after it;
  - an automatic rebind doesn't end a sequence;
  - Try again's failure shows the error and starts no sequence;
  - the device-lost backoff is unaffected;
  - the log lines;
  - `Connecting` in the snapshot and "Connecting…" in the output's view model.
- Chime: the standalone chime starts after 1 s of silence; the chime mixed in while playing has no lead-in.
- Log: no line when only an error clears; a line for a new error.
- Devices:
  - `ROOT` is Virtual, and `BTHHFENUM` is HandsFree, not Bluetooth;
  - the Add output menu and the first run's step 2 fold the right devices;
  - the "Sound from" lists put the group header between the groups and keep commit-on-Enter.
- Fader row:
  - a drag past 4 px sets the volume;
  - a click without a drag opens the details;
  - the keys;
  - the automation peer's value, name, help text and expand and collapse;
  - the details take no drags.
- Motion kit, with a fake `IMotionPolicy`:
  - when animation isn't allowed, transitions apply at once and the ambient clock stops;
  - a policy change takes effect live.
- Contrast: every pair in 2.4, sampled over the drawn background as 2.4 describes, in both palettes and with sharing on and off, keeps 4.5:1, and at least 3:1 at the transient effects' peaks. The high-contrast mapping covers every token.

**Off-screen renders** of the main window and the first run, in dark, light and a high-contrast theme, at the default and the minimum size, are checked before the hands-on check.

**Hands-on check** with the user, written up like the earlier ones with generic device names:
- the app is started outside Claude's container;
- every step that changes the Windows output asks first;
- it covers:
  1. the new window and its motion, with animation effects on and off;
  2. light, dark and a contrast theme, including the title bar;
  3. the first-run list;
  4. the transient `0x8889000A` on a reconnect. The path where it stays an exclusive-mode error is covered by unit tests only, since no exclusive-mode app is used (no virtual mixer);
  5. the test chime on a sleeping speaker;
  6. the log lines;
  7. a real sign-in with "Start with Windows" on;
  8. a 60-minute listen, part of it with the window shown and animations on, to confirm the motion doesn't disturb the audio;
  9. the guard switching Windows back.

## 6. Out of scope

- Mica, acrylic or real backdrop blur, and a custom title bar.
- A palette picker: the app follows Windows' light or dark mode.
- "Connecting…" for other Waiting cases, such as a device-lost retry on a device that never left Active.
- Per-app routing (still v2).
- A run on a different PC (main spec 9). It stays open.
