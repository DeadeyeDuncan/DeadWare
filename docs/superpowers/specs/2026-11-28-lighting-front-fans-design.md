# Lighting: the front fans (Corsair Lighting Node Pro)

Date: 2026-11-28. Base: main `71f89ca` (0.23.0, lighting steps 1 to 5). Target version: 0.24.0.
Status: revised on 2026-12-04 after the owner's word to skip the hand-back test ("Let's skip the test and keep working"). Gates T1, T2, T2m and T3 passed on 2026-11-28/29; gate HB and its follow-ups (HBb, HBc, HBs, HBd, PO) are **not run**, and the section "Rulings of 2026-12-04: gate HB skipped" at the end says what the design assumes instead and where each assumption is first checked. Where that section and an earlier line disagree, that section wins. The plan is no longer blocked by a gate. T6 and T7 still come before the hardware check of the built thing. Earlier status, kept for the record: a draft revised after four reviews and three rounds of rulings on 2026-11-28; the owner decided Q3 ("Stay dark"); Q4, Q5, Q7 and Q8 are Claude's calls (13.1, "Decided").
Parent designs: `2026-11-15-lighting-design.md` ("the merge design"; its line 227 ff. is the paragraph this step replaces for the front fans) and `2026-11-25-lighting-step5-hub-design.md` ("the hub design": the model for a driver of DeadWare's own; its rules hold here unless this document says otherwise).
Approved mockup: `2026-11-28-lighting-front-fans-mockups/front-fans.html` (approved by the owner "as is" on 2026-11-28). It is the reference for every visible label and state, and its script is the reference for how each effect looks, except where "Additions to the mockup" (10.6) says otherwise.
Records (development PC only, not in the repository): `.superpowers/sdd/2026-11-28-lighting-node-pro/` in the `lighting-node-pro` worktree: `progress.md` (the ledger), the six `research-*` files, `research-refuters.json`, the three test scripts (`nodepro-capture.cs`, `nodepro-still-picture.cs`, `nodepro-moving-picture.cs`) and the read-only look's output.

Words for certainty, used throughout: **sure** (read at the source, or measured on the owner's PC), **fairly sure** (two independent sources agree, nothing against), **unmeasured** (nobody has seen the real device do it).

What the owner decided is in section 1, section 3, 13.1 ("Decided", Q3) and the appendix. Everything in sections 5 to 12 that the mockup does not show is Claude's, made because the owner handed over the how. "(my call)" marks the ones that change what the owner sees or hears, or that could reasonably have gone another way. **OPEN (owner)** marks what Claude must not decide: the document says what each answer changes.

In text the owner reads, the device is "the fans' box" and the three LL fans are "the front fans". In this document "the box" is the Lighting Node Pro, "plug 1" its first lighting channel (channel byte `00`), "plug 2" the second, which is empty.

## 1. Intent

### 1.1 Why

The three front fans are the lights the owner sees most. Today DeadWare never paints them: they run the box's own Rainbow Wave whatever the desk does, because OpenRGB's direct colours strobed or showed only partly on this PC in August 2026. The owner wants them to follow the desk, and to be the showpiece.

The owner's words:

- "Aren't the front 3 fans on the pc corsair also?" and "Are they included in this?" (2026-11-25, on step 5's mockup; they were not).
- "Let's do the front fans next, then fan control, then we'll handle the lights going dark." (2026-11-28)
- "add more extra fancy lighting effects as these are the things most visible to me" (2026-11-28)
- "More animated like effects, maybe a ray of light across the fans that then spins and spreads to light it all up. Things like that, maybe other people have come up with custom effects. Maybe even stuff that incorporates all 3 of them" (2026-11-28)
- "Yes, own driver", provided the first test shows a steady picture (2026-11-28).
- On the mockup: "approved as is" (2026-11-28).

Success: with the switch on, each of the 48 lights is set by DeadWare, steadily, about 25 times a second; the fans show the chosen effect in the desk's colours; lights off makes them dark; and whenever DeadWare stops in a way it controls, the fans go back to an effect of the box's own within the same second (to dark, if the lights were off at that moment; to what the box already holds, lit or dark, when another program made DeadWare let go; 5.8).

### 1.2 Goals

- A saved switch in Settings → Lighting, off after the update, decides who lights the front fans: OpenRGB with the box's Rainbow Wave (as today), or DeadWare.
- With the switch on, DeadWare's own driver sets all 48 lights of plug 1, one by one, and keeps the fans in its hands through OpenRGB restarts, lights-off, idle and lock.
- The fans have their own effect list of eight entries in the desk's colours. The first entry, "Follow the desk", does what the rest of the desk does, light by light. The other seven are the fans' own.
- The page's Brightness, the device's Brightness and Colour correction, and Lights off reach the fans.
- Every controlled stop hands the fans back to a stored effect of the box: its rainbow, or a simple effect in the desk's colours. With the lights off at that moment the fans stay dark instead (the owner's decision of 2026-11-28; 5.8). One case apart (my call; 5.8): when another program makes DeadWare let go, nothing is stored, and the fans show what the box already holds, lit or dark.
- The Lighting page's inside-the-PC picture draws the three fans as 16 lights each, live, and the fans get a card with their effect, its settings and their colours.

### 1.3 Non-goals

- The nine "later" effects (section 14), and effects that react to sound.
- These effects on the hub's radiator fans or on any other device. The rest of the desk carries on as today.
- Plug 2 of the box, more than one Lighting Node Pro, a Commander Pro, a Lighting Node Core, strips, and fan types other than three LL fans on plug 1.
- A light map the owner edits in the window.
- Fan speeds or any reading: the box has no fan plug (2.1).
- Any change to what happens to the fans while the switch is off. With the switch off, 0.24 treats the fans exactly as 0.23 does.
- Finding the cause of the August strobe for its own sake. The gates decide whether DeadWare's own stream is steady; they are not asked to prove which of the three candidates was at fault.
- Changing another vendor's service, start-up entry or file.

### 1.4 Anti-goals (a failure even if everything else works)

- **A strobe, a flicker or a partly lit fan on the showpiece** in normal running: at a write, at a keep-alive, when another light changes, or when OpenRGB restarts.
- **The fans left dark, or frozen on one picture, after DeadWare stops in a way it controls** (Quit, lighting off, an update, a conflict, switching off, the end of the Windows session). The one exception is the owner's own: with the lights off at that moment the fans stay dark, because black is what the hand-back then stores (5.8). It reaches one step further: at a conflict nothing is stored, so the fans show what the box already holds, and that is black if its last store was made while the lights were off (5.7, 5.8).
- **Other lights disturbed**: a slow, silent or unplugged box stalls the hub's lights, the other devices, the shortcut, idle, lock or the mouse, or keeps the shared Corsair lock from other programs.
- **DeadWare and another program drive the box at once**: OpenRGB with its Lighting Node Pro detector on, iCUE, a Corsair service or DeadLight.
- **Anything is written to plug 2**, or any command outside the allow-list (5.2) is sent.
- **Another vendor's software is changed**: a service stopped, a start-up entry disabled, a file of iCUE or OpenRGB's program folder touched. DeadWare shows and explains; the owner acts.
- **The fans' mode changes without the owner's say-so.** The update changes nothing until the switch is turned on, and switching on asks first.
- **An effect list that looks cheap**: effects that stutter at the frame rate reached, jump when a slider moves, show a wrong map (a bar that skips, a ring that runs backwards), or differ visibly from the approved mockup's motion.
- **The box's memory is written often.** A stored effect is written only at a hand-back and, when the box's stored state is in doubt, once at a take (5.7); never per picture, never while driving and never on a timer; and at most once a minute, with three exceptions: a stop, switching off, and the take of a take-over the owner started (5.8).

## 2. Constraints and facts

### 2.1 The hardware

| Fact | Certainty | Source |
|---|---|---|
| The box is a lighting controller only: two lighting plugs, USB, SATA power; no fan plug, no speed or temperature function. Taking it over cannot change cooling. | sure | Corsair's quick-start guide for it; liquidctl's device table (no fans, no probes) |
| USB vendor `1B1C`, product `0C0B`. One HID interface; output reports 65 bytes and input reports 17 bytes with the report number; usage page `FFC0`, usage 1. | sure | read-only look, 2026-11-28 |
| Firmware 0.10.4, bootloader 3.0. | sure | read-only look, both rounds; OpenRGB's and iCUE's records agree |
| A reply came 1 to 4 ms after its question; a write took 1 to 2 ms. | sure for the two questions asked (`02`, `06`), with OpenRGB running beside | read-only look |
| Plug 1 carries the three LL fans, 16 lights each, 48 in all. Plug 2 is empty. | fairly sure | the August band test; nobody has looked at the plugs |
| An LL fan's 16 lights are 4 at the centre and 12 round the rim. | sure | several independent sources |
| Within a fan the 4 centre lights come first, then the 12 rim lights. | fairly sure for centre-first; the direction round each ring and where its first light sits are unmeasured | one hobbyist's numbered picture |
| Lights 0 to 31 are the two lower fans, 32 to 47 the top fan. Which lower fan is 0 to 15 is unknown. | fairly sure, read while the fans were misrendering | August band test |
| Limits: 204 lights a plug, 50 colour values a packet. 48 lights fit one packet per colour plane. | sure as the limit three drivers use | OpenRGB, liquidctl, OpenLinkHub |
| With nobody talking to it, the box goes back to its stored effect after about 20 s. | unmeasured. One author's statement; an emulation uses 30 s; in August the fans went dark within 16 s | gate T3 |
| The box keeps a stored effect across power-off. | unmeasured on this PC (liquidctl says it does; after a power cut in August the fans were dark) | gate HB |
| How many pictures a second the box takes. | unmeasured; no source gives a limit | gate T7 |

### 2.2 The protocol, as far as it is proven

A packet to the box is 65 bytes: the report number `00`, then the command byte, then its bytes, then zeros. Offsets below count the command byte as 0. A reply is 17 bytes: the report number, then 16 data bytes, of which byte 0 is a status (`00` in both replies seen) and the data follow. **A reply does not repeat the command**, so a reply can only be told from another by order (5.5).

Stream (software mode), one picture:

| # | Bytes | Meaning | Certainty |
|---|---|---|---|
| 1 | `38 00 02` | port state: plug 1 takes its colours from the computer | sure that OpenRGB and OpenLinkHub send it at the start of every picture; what the real box answers is unmeasured (gate T2) |
| 2 to 4 | `32 00 00 30 pp v0 … v47` | colour plane `pp` (`00` red, `01` green, `02` blue) for lights 0 to 47: plug `00`, first light `00`, count `30` (48), then 48 values | sure for the layout (three drivers agree); the box's replies unmeasured (gate T2) |
| 5 | `33 FF` | commit: show it. Also what OpenRGB and OpenLinkHub send as a keep-alive | sure for the bytes; "nothing shows until the commit" is fairly sure (an emulation says so; both drivers end every picture with it) |

Hand-back (hardware mode), the family every known driver sends in this order:

| # | Bytes | Meaning | Certainty |
|---|---|---|---|
| 1 | `37 00` | reset plug 1: clear its stored groups | sure for the bytes and the place |
| 2 | `34 00` | **meaning disputed**: "begin" (OpenRGB), "start LED effect" (liquidctl), "clear the colours sent by the computer" (an emulation). All three send it here | sure it is sent here; meaning unknown |
| 3 | `38 00 01` | port state: plug 1 plays its stored effect | sure |
| 4 | `35 00 ss nn mm sp dd rr xx  R1 G1 B1  R2 G2 B2  R3 G3 B3  00 00 00 00 00 00` | one stored group: plug `00`, first light `ss`, count `nn`, mode `mm`, speed `sp` (`00` fast, `01` medium, `02` slow), direction `dd` (`01` forward, `00` backward), random colours `rr`, **byte 8 `xx` disputed**, three colours, three temperatures | sure for the layout except byte 8: OpenRGB sends `00`, liquidctl and an emulation give `FF`. OpenRGB's `00` is what has set this very box's Rainbow Wave at every DeadWare start for months, so `00` is sure to work for that mode |
| 5 | `33 FF` | commit | sure |
| – | `39 00 bb` | brightness of the stored effect, 0 to 100. OpenRGB sends 100 after every mode change | sure it exists; **not on the allow-list** unless gate HBc (its own approval, 4.2) shows the stored effect dark or dim without it |

Stored modes used here: `00` Rainbow Wave (no colours), `01` Color Shift (2 colours), `04` Static (1 colour). The box has eleven; no other is used.

Questions: `02` firmware. Reply seen twice: status `00`, then `00 0A 04` (0.10.4), then zeros. `06` (bootloader) was asked by the read-only look only; the driver never sends it.

Known and never sent: `30` (stored group sizes; known from an emulation only), `3A` (light count) and `3B` (light type), which no driver uses; `03` to `05` (device id and firmware update); `36` (temperature).

### 2.3 What is not known about August

No cause of the August 2026 strobe is proven. Three candidates, all unproven: OpenRGB writes the empty plug 2 on every whole-device update; a second Corsair program was writing; the light count is never declared on the direct path. What August tested was narrow: OpenRGB 1.0rc3, whole-device updates, still colours, at most two a second. DeadWare's own stream differs from it in all three candidates at once: it writes plug 1 only; it holds the fans only while the conflict scan sees no process named iCUE… or Corsair… (6.2 item 4, the rule the T2 script uses; the scan is up to 5 s old and a program with another name is not seen); and a stream only ever starts on a box that holds a declared 48-light group (5.7). Gate T2 decides whether a still picture is steady under those conditions, and a moving-picture test whether a changing one is (4.1). This design does not claim to know why August strobed, and no gate's pass is read as proof of a cause.

### 2.4 The software around it

- **The shared lock.** OpenRGB's Corsair drivers take `Global\CorsairLinkReadWriteGuardMutex` around each packet. DeadWare's `CorsairLock` (`src/DeadWare.Devices/CorsairLock.cs`) makes it with full access for Everyone, or opens it. iCUE and the old Corsair service are likely not to honour it (inferred from another project's warning; not proven). FanControl runs on this PC; whether it takes the lock is not known. The lock is used by FanControl's CorsairLink plug-in, and no plug-in was found in its folder; not verified beyond that. The first try of gate T2 answers it (4).
- **OpenRGB's detector** for this device is the key `Detectors.detectors["Corsair Lighting Node Pro"]` in `OpenRGB.json`; it is `true` in the owner's file. `OpenRgbConfig` (`src/DeadWare.Devices/OpenRgbConfig.cs`) today writes only the hub's and the mouse's keys.
- **What DeadWare does today**: through OpenRGB, one mode change to Rainbow Wave after each connect, wake and lights-on; "Static" black for lights off; a resize of plug 1 to 48 only when it reads 0. Nothing at a stop. (`LightingDeviceService.cs:82-115, 218-229`; `LightingPaint.cs:11-21, 113-120`.)
- **Other Corsair software on this PC**: iCUE ran in October and November 2026 (last on the morning of 2026-11-28) and its launcher starts at sign-in. The Corsair services are Manual and stopped now; `Corsair.Service.exe` was seen running on most days of DeadWare's log. DeadWare today treats that old service as not blocking lighting (`LightingConflicts.cs:88`) but as blocking the hub (`HubHold.cs:35`).
- **DeadWare has no per-light path except for keyboards.** One colour per zone (`LightingPaint.Lights`, `LightingPaint.cs:54-61`); the three fans are one zone and one desk point; the picture draws each fan as one circle (`DeskPictureView.cs:874-884`).
- **Settings version** is 5 today (`LightingModels.cs:27`).

### 2.5 Standing rules

- Nothing touches the box without the owner's approval, one step at a time. The owner starts and stops every program from instructions.
- Never launch DeadWare, its helper, OpenRGB, DeadLight or iCUE from a Claude shell. Never run git or dotnet in `I:\DeadWare` itself. Never tag or merge without the owner's word. No build or test while the owner is gaming.
- No serial number, device id from a reply, or device path in the repository, tests, logs or reports. (The USB vendor and product numbers above name the model, not the unit, as the hub's do in `HidHubTransport.cs`.)
- No test starts a process named OpenRGB.
- `HostState` and `DeviceView` grow only by optional trailing members; pipe `Version` stays 1.
- Protocol facts may inform the code; no code and no tests are copied from OpenRGB, OpenLinkHub, liquidctl or the emulation project.
- `KeyPressRuleTests` scans every file in `DeadWare.Devices` and `DeadWare.Core`, comments included: no new file may contain a forbidden name, even inside another word.

## 3. Approaches considered

**A. DeadWare's own driver for the box, with the box's stored effect as the hand-back (chosen).** A worker of its own in the helper sets each of the 48 lights at a rate DeadWare chooses; OpenRGB's detector for the box is off while DeadWare drives it; every controlled stop gives the fans back to a stored effect of the box (written at that moment, except when another program made DeadWare let go; 5.8). What the owner sees: every effect in the mockup is possible, in step with the desk. Trade-offs: the largest job (a second driver beside the hub's, a light map, an effects engine, a live picture), and it rests on gate T2. Its protocol is small, three independent drivers agree on it, and the box has no cooling role.

**B. Through OpenRGB, with the strobe cured.** The same pictures in principle, but OpenRGB decides the timing of every packet. Only possible if the plug 2 writes were the cause, which is unproven: DeadWare would then send zone-only updates, which its OpenRGB session cannot do today. If the cause is anything else in OpenRGB's driver, DeadWare cannot fix it; nothing in OpenRGB's newest source changes that code. On Quit OpenRGB is killed and sends nothing, so a stored effect would have to be set first through OpenRGB's mode change, which in 1.0rc3 reads with no time limit while holding the lock all Corsair drivers share: the place OpenRGB hung in step 5. Smallest driver work, same map, engine and picture work. Rejected: it depends on an unproven cause and keeps the parts nobody here can change.

**C. The box's stored effects in the desk's colours, no stream.** One of the box's built-in effects in up to two colours and three speeds. A still desk colour would match; Wave, Breathing and Spectrum could only be imitated and never be in step; no new effect at all. Low risk, small. Rejected as the answer because it cannot do what the owner asked for ("a ray of light across the fans that then spins and spreads"). It lives on as two things: the hand-back of way A, and the fall-back if gate T2 and its two follow-up tests all fail (4.2).

**The owner's choice:** A, "Yes, own driver", provided the first test shows a steady picture (2026-11-28). And that the fans are the showpiece: their own effect list in the desk's colours, "Follow the desk" first, the rest of the desk as now.

## 4. The hardware gates

Each gate is one approval and one short sitting. For every gate that lights the fans the owner quits DeadWare first, from instructions, and starts it again afterwards (which puts the fans back on Rainbow Wave, as at every start). Gate HB is the one exception: its look after a power-off has to come before DeadWare is started again (4.1). Claude writes each script, has it checked by two independent readers before it is offered, and reads its output; the owner runs it and says what the fans do. A script's output holds the device path and is never committed. A script that is changed after the owner approved it, even only in what it logs, is checked again by the two readers and shown to the owner again before it runs.

**Other programs at a gate.** Every script refuses to send while a process whose name starts with iCUE, Corsair, OpenRGB, DeadWare or DeadLight is running. The T2 script also refuses when the shared Corsair lock already exists, because then some other program has made it. FanControl runs on this PC, and whether it makes that lock is not known (2.4), so it stays running for the first try of T2. If the window then says "the shared Corsair lock already exists", nothing was sent: the owner says what else is running, quits FanControl from instructions, runs the script again, and starts FanControl afterwards. The instructions say all this beforehand, and that the PC's fan speeds are left to the mainboard for those minutes. That stop is itself a finding: it answers whether FanControl uses the lock. If it does, the owner quits FanControl for T3, T2m, HB and T6 as well, and T7 gets a second part with FanControl running, because that is how the built thing runs. If it does not, every gate has run beside FanControl anyway.

### 4.1 The gates

| Gate | What is measured | Owner does | Claude does | Must pass before |
|---|---|---|---|---|
| **T1** read-only look | interface, report sizes, firmware, reply times | approved it | ran it 2026-11-28. **Done.** | – |
| **T2** still picture | one picture on plug 1 only (red, green, blue, one colour a fan): held 15 s with a bare commit every 2 s, then re-sent twice a second for 15 s. Steady? Which colour on which fan? Real replies to `38`, `32`, `33` | quits DeadWare (FanControl: see above); runs `nodepro-still-picture.cs`; says whether all three are steady in both halves and which colour is where. **Approved; waiting for a moment when the owner is not gaming.** A logging-only change to the script is made and has been checked again; whether it is used is **OPEN (owner)** (13.1 Q2), asked at this sitting before the script runs | reads the output; builds the stream fixtures from it | the plan is finished and the build starts |
| **T3** silence | straight after T2's script stops: what the fans do with nobody talking to the box, and after how many seconds. (This is silence after a stream on the group OpenRGB stored; silence after a group DeadWare stored is part of gate HB.) | keeps watching and counts to 40 (same sitting as T2, no further touch) | records it | the plan is finished and the build starts |
| **T2m** moving picture | one lit light stepping along the 48 at five a second for 10 s, then the whole picture swapping between two colours once a second for 10 s; plug 1 only, the same three kinds of packet as T2. Does a changing picture show cleanly: no flash at a change, no colour fringes? | runs it in the T2 sitting, after T3's count; says what was seen | wrote the script, `nodepro-moving-picture.cs` (T2's allow-list, unchanged) | **OPEN (owner)** (13.1 Q1), asked at the still-picture sitting: before the plan is finished, like T2; or not run, and then the first moving picture is T7's, after the build has started |
| **HB** hand-back | in this order. (1) The hand-back sequence of 5.8 with a stored effect in two desk colours: does the box take it at once, and keep it while nobody talks to it? (2) One picture streamed for 5 s (the five stream packets of T2's picture), then silence: is a stream steady on a group DeadWare stored, what does the box fall back to, and after how long? (3) The black step, once the owner has judged that: the same five hand-back packets with Static in black: do the fans go dark at once, and do they stay dark? (4) Straight after it, the same picture streamed for 5 s: is a stream steady on a group stored as black? (5) The desk-colour effect is stored again, so that the look after power-off is at a lit effect. (6) After a full power-off: is the stored effect still there? Real replies and reply times of `37`, `34`, `38 00 01`, `35`, `33` | in this order: quits DeadWare (and FanControl, if T2 showed that it makes the lock); runs the script; looks at the desk-colour effect; says whether the first picture is steady, and counts to 40 after it stops; at the black step says whether the fans go dark at once and stay dark; says whether the picture after it is steady; says that the fans are lit again once the desk-colour effect has been stored again; shuts the PC down **without starting DeadWare**; switches on; looks **before signing in**; then signs in and starts DeadWare. The approval text shows the owner every store of the run, with its bytes, before they approve: three stores (the desk-colour effect, black, the desk-colour effect again) | writes the script (plug 1 only, in this order: the five packets of 5.8 with the desk-colour effect; the five packets of T2's picture for 5 s, then silence; the five of 5.8 with Static in black; the picture's five packets for 5 s again; the first five once more; nothing else; whole replies logged); builds the hand-back fixtures from its output | the plan is finished and the build starts |
| **HBb, HBc, HBs, HBd, PO** | follow-ups to HB, each described in 4.2 with its exact packets | each is its **own approval**, asked only when it is reached; HBs and PO are asked for in the hand-back sitting | writes each script | as 4.2 says for each |
| **T6** light map | where each light sits: fan by fan, the centre ring's order and direction, the rim's first light, direction and rotation as mounted | runs a script that lights lights one after another, slowly; says where each is, seen from the front of the case. May take more than one round | writes the script; turns the answers into the table of 7.3 | the hardware check of the built thing (the build may start with the default map) |
| **T7** frame rate | a moving dot at 10, 20, 30 and 40 pictures a second for a few seconds each, as the owner was told, and at 25, the aim (my call): which look smooth; reply times, the whole locked time of each picture, and lock waits under load. A second part with FanControl running, if T2 showed that it makes the lock | runs the script; judges smoothness | reads the times; sets `FramePeriod` | the hardware check of the built thing (the build may start with 25) |

**Why HB's order matters.** DeadWare 0.23 makes OpenRGB store Rainbow Wave on the box at every start (`LightingDeviceService.cs:218-229`), and iCUE's launcher starts at sign-in and may change the box as well. A look after either would show their write, not the test's. So between the script and the look after power-on, DeadWare is not started and nobody signs in. For the same reason the black step is not the script's last store: the desk-colour effect is stored again after it, or the look after power-on would be at black and could not tell "kept" from "lost". That third store is confirmed (the ruling of 2026-11-28, third round). The picture on the group stored as black comes straight after the black step and before the third store, because it has to be seen while the box holds black.

T2, T3 and HB come before the plan is finished, not only before the build (my call), because lesson 1 of step 5 applies: the fake transport is built from captured replies, not from guesses, and the plan states each fixture's literal bytes (12.1). Byte 8 of the stored group, the table of accepted status bytes (5.5) and whether `39` joins the allow-list wait for the same gates. T6 and T7 only change a table and a constant, so they may run while the build is under way, but both must be done before the built thing's hardware check, and both are confirmed again there (12.4).

Still open, eyes only, no touch: what the fans show from power-on until sign-in, and while DeadWare is quit. Asked at a restart; it changes only the wording of 10.3.

### 4.2 What each outcome changes

**T2.**

- **What a pass covers.** T2 runs straight after DeadWare was quit, and during that run OpenRGB stored a 48-light Rainbow Wave group on plug 1. So a pass shows that a still picture streamed to plug 1 alone is steady on a box that already holds a 48-light group. It does not show that a stream is steady when no group was ever declared (the driver keeps that condition true, 5.7), and it does not show a changing picture (T2m or T7).
- Steady in both halves, three colours on three fans: way A stands, as far as a still picture can show. The colour positions give the chain order of 7.3. The replies' status bytes and times become fixtures and the limits of 5.4 are checked against them.
- **The script stopped before sending (exit 2)**: a program was running, or the lock already existed (see "Other programs at a gate"). Nothing was sent. Not a result.
- **The script ended early at a packet (exit 3)**: the box answered a packet with a status other than `00`, or not within 200 ms, and the script sent nothing more. This is not a verdict on steadiness: no driver for the real box checks that byte, and only two replies have ever been seen. The output shows the packet and its status; the owner says what the fans showed. If they were lit and steady until then, it is the status rule of 5.5 that changes, not way A. The next step is **T2r** (own approval): the same picture, sent whole whatever the replies say, with every reply logged. The rows below apply only to what the fans do in a run that sent the whole picture.
- Steady while only commits are sent, flashing at each re-send: a picture write itself disturbs the fans. Animation would flash 25 times a second, so way A does not stand as designed. Run T2b.
- Not steady at all, or only part of the chain lit: run T2b.
- **T2b** (own approval): the same picture, with the light count declared first in the way the driver would do it (5.7): the five hand-back packets of 5.8, with a stored effect in two test colours, not black, in a unit of their own; then the stream. Its second part closes the port, opens it again and streams three more times without declaring again.
  - Steady in both parts: the light count has to be declared once, and that is the design as written: a take declares it whenever the box's stored state is in doubt (5.7). Way A stands.
  - Steady in the first part only: every take declares. The box's memory is then written at every take (the start, each wake, each time the fans are taken again), not only at a hand-back, and never more than once a minute, the take of a take-over the owner started apart: any other take that would declare sooner waits (5.8). What a killed helper falls back to is what the last declaration stored: the owner's chosen effect, or black if the lights were off at that take (5.7). **OPEN (owner), asked only if this happens** (13.1 Q10): whether writing the memory at every take is acceptable.
  - The allow-list gains nothing either way: all five packets are already on it.
- **T2c** (own approval, only if T2b fails). The script already refuses to run beside anything named iCUE…, Corsair…, OpenRGB…, DeadWare… or DeadLight…, and when the lock exists. What T2c adds: the owner reads out everything else running that could talk to USB lighting (FanControl, monitoring tools, vendor updaters, other vendors' lighting programs), stops it from instructions, and T2 is repeated. Steady with X stopped: X joins the hold conditions of 6.2 for the fans, and the guide names it; DeadWare never changes X itself. The cause of August stays unproven: one pass after stopping something does not show that it was the cause.
- T2b and T2c both fail: DeadWare lighting the fans itself is off the table. The owner is told plainly. What remains is way C: the switch, the Settings block, the hand-back packets and "the box's built-in effect in the desk's colours" survive from this design; the driver's stream, the light map, the effects engine, the live picture and the effect list do not. That is a new, much smaller design, written only if the owner wants it.

**T3.**

- The fans change to the stored effect after N seconds: the keep-alive (5.4) must be no more than N/4. It is 2 s; if N is under 8 s it becomes N/4. The guide, 10.2 and 10.3 say "after about N seconds".
- The fans go dark instead: every place that says the box "falls back by itself" then means dark fans. That is a killed helper (6.5, last row), a let-go for a box that stopped answering (5.6), and a hand-back that failed at both tries or was not sent for want of time (5.8). The guide and the reason line of 10.2 say dark. For a controlled stop the hand-back's second try is what keeps it from ending there.
- Nothing changes within 40 s: the same three cases leave the last picture frozen until DeadWare takes the fans again or the PC is switched off. Accepted for a killed helper (my call); for a controlled stop the second try is the cure, and the guide says what is left if both tries fail.
- A bare commit did not keep the picture in T2's first half: irrelevant to the design, which re-sends the whole picture as its keep-alive.

**T2m** (if the owner has it run, 13.1 Q1; otherwise the same rows are read from T7).

- The light steps cleanly and the swap is clean: way A stands for a moving picture at that rate; T7 only sets the rate.
- Colour fringes at a change (a light shows the new red with the old green for a moment): the box shows each colour plane as it arrives, not at the commit. Then an abandoned unit can leave a mixed picture, which is why the next picture is always sent whole after it (5.6). The owner sees the fringes at 25 a second in T7 and judges them (owner decides).
- A flash at every changed picture, at every rate: way A does not stand as designed. The same exit as a failed T2: T2b, T2c, then the owner on way C.

**HB.**

- Taken at once and kept, also across power-off: choice 10 stands as approved, and 10.3 uses its first wording.
- Taken at once, kept while the PC is on, lost at power-off: 10.3 would use its second wording ("from power-on until DeadWare starts the fans may be dark"). Then a take at a wake declares as well (my call, the ruling of 2026-11-28; 5.7), since the box may have lost its stored group while the PC slept: one more store per wake, inside the bound of one store a minute (5.8). Whether that still counts as "takes it and keeps it" for choice 10 is **OPEN (owner), asked only if this happens** (13.1 Q9). The mockup's table had already told the owner that "the fans may be dark until DeadWare starts".
- Taken at once but not kept while the PC is on (the fans change or go dark with nobody talking): **owner decides** (choice 10: "we talk again"; 13.1 Q9).
- The first run is the five packets of 5.8 (the desk-colour effect, black, the desk-colour effect again) and the two 5 s pictures (one after the first store, one straight after the black step), with byte 8 `00`, and nothing else. Not taken: **HBb** (own approval): the same five packets with byte 8 `FF`. Still not taken: **HBc** (own approval): the five packets with whichever byte 8 came closer, and `39 00 64` (the stored effect's brightness, 100) before the commit. Each run writes the box's memory, and its approval text shows the owner every store of that run, with its bytes, before they approve: three stores in a run that has the black step, one otherwise. The first variant that works is what the driver sends, and only then does `39` join the allow-list.
- **The black step** (my call, the ruling of 2026-11-28: the five packets with Static in black, after the desk-colour effect has been judged). The fans go dark at once and stay dark: "Stay dark" at a stop is proven (5.8), and so is a declaration made with the lights off (5.7). Not taken, or not kept: a stop cannot leave the fans dark. There is no second way to do it: a black picture cannot, because nobody streams after a stop, and the short form only shows what the box already holds. The owner is told and decides (owner decides). If HBb or HBc is the variant that works for the desk-colour effect, its run has the black step, and the picture after it, in the same way.
- **The picture after the black step** (the ruling of 2026-11-28, third round: straight after the black step, before the desk-colour effect is stored again, the five stream packets of T2's picture for 5 s). Steady on a group stored as black: the declaration made in the dark, and the picture that follows it (5.7), are shown by a gate. Not steady: the design comes back to the controller before the plan is finished.
- A desk-colour effect is not taken in any variant, but Rainbow Wave is: the choice under the switch is not shown, the hand-back is always the rainbow, and, as choice 10 says, "we talk again about what the fans show then" (owner decides).
- Nothing is taken at all: the hand-back is `38 00 01` and a commit only, the fans show whatever the box holds, and the owner decides whether that is acceptable for a release.
- **The picture and the silence after the first hand-back** (a picture for 5 s on the stored desk-colour effect, then silence). Steady, and the box goes back to the stored desk-colour effect after N seconds: what 5.7 and 6.5 rest on. Not steady on a group DeadWare stored: the declared take of 5.7 is not proven and the design comes back before the plan is finished. The box goes back to something else, or to dark: 6.5's last row and the guide say that instead.
- **Reply times of the five packets.** Under 20 ms each: the limits of 5.4 stand. Slower: the limits are set again from the measurement. If the five cannot fit one unit of 100 ms, the design comes back before the plan is finished, because no unit of the fans' worker may hold the lock long enough to make the hub's worker miss its 250 ms wait (5.4).
- **HBs** (own approval, asked for in the hand-back sitting; needed for the short form of 13.1 Q4 and for the bound of one store a minute of Q5, both my call): the short hand-back. After a picture, `38 00 01` and `33 FF` alone: do the fans go to the stored effect at once? If not, the short form is not used: a let-go for another program, and a let-go within a minute of the last store, close the port and send nothing, the box falls back by itself (gate T3), and the owner is told.
- **HBd** (own approval; optional, my call): what the fans show after a hand-back that was cut short. `37 00` alone, the owner looks; then `34 00`, `38 00 01` and `33 FF` with no `35`, the owner looks; then the full hand-back again, which puts the stored effect back. Without HBd, 5.8 and the guide say "unmeasured: the fans may be dark until DeadWare next takes them".
- **PO**, power lost while the computer is in charge: **OPEN (owner)** (13.1 Q6), asked at the hand-back sitting. The still-picture script is started and the PC is shut down while it is still sending; the owner switches on and says what the fans show before signing in. It shows what a shut-down leaves when the session-end hand-back, which has never run on a real PC, does not happen. It may be the reason the fans were dark after the power cut in August.

**T6.** The answers replace the default table of 7.3. A fan mounted mirrored or rotated changes only its row.

**T7.**

- The script uses the driver's own unit shape (lock, drain, five exchanges) and logs the whole locked time of each picture, not only the reply times.
- 25 a second looks smooth, and the locked time of a picture, drain included, averages at most 12 ms and never passes 40 ms: `FramePeriod` stays 40 ms.
- 30 or 40 look clearly better and the locked time allows it (the fans' share of the lock stays at or under three tenths of each second): the constant may go to 33 ms (my call then; nothing else changes).
- 25 is too many (the locked time is over the budget, pictures are dropped, or the fans stutter): the constant goes to the fastest steady rate that keeps the budget. Every effect is a function of time, so none needs changing. Below 15 a second the fast parts (First Light's spin, Gears and Meteor Shower at high speed) step visibly: the owner is shown and decides whether the top of those Speed sliders is lowered or the effect waits (owner decides).
- Replies are slow only when waited for (OpenRGB's author saw "slowdowns and stalls" from reads on this device): the plan's fall-back is to stop waiting for the three colour planes' replies and drain them before the next picture; the commit's reply is still waited for.
- If T2m was not run, its three rows are read here.
- The part with FanControl running (only if it makes the lock): smooth without it and not with it means FanControl holds the lock for long or writes to Corsair devices often. DeadWare never changes FanControl (2.5); the design comes back to the owner with what was seen (owner decides).

## 5. The driver

All of it is new. Names are the builder's within 5.11; the ones used here parallel the hub's so the two can be read side by side.

### 5.1 Shape

| New file (in `src/DeadWare.Devices`) | Parallel to | Role |
|---|---|---|
| `NodeFrame.cs` | `HubFrame.cs` | the allow-list: the only packets that can be built |
| `NodeTransport.cs` | `HubTransport.cs` | `INodeTransport` (Count, Open), `INodePort` (Write(NodeFrame), Read(limitMs), Dispose from any thread) |
| `HidNodeTransport.cs` | `HidHubTransport.cs` | the only HidSharp code for the box; not unit-tested |
| `NodeCore.cs` | `HubCore.cs` | all the logic, single-threaded, stepped with the clock |
| `NodeWorker.cs` | `HubWorker.cs` | one background thread named "Node" that steps the core, and the watchdog |
| `Node.cs` | `Hub.cs` | `INode`: what the host sees; `NodeSnapshot` |
| `NodeHold.cs` | `HubHold.cs` | pure rule: may the worker hold the fans now, else why not |
| `NodeHost.cs` | `HubHost.cs` | the host's side under the host's lock: the view, the listing, the scene, the bounded hand-back |
| `NodeTakeover.cs` | `HubTakeover.cs` | the switch's steps as a small state machine the host drives |

`DeviceHost.cs` only wires. `Program.cs:77-80` builds the transport, the core and the worker beside the hub's and passes the node to `DeviceHost` as a new optional argument.

**Two workers, one lock object (my call).** The hub keeps its thread and its code; the box gets a thread of its own. The alternative, one thread for both devices, was rejected: a hub transaction that runs long (its limit is 1.5 s) would freeze the fans' animation, and it would mean rebuilding a worker that took seven fix waves to get right on real hardware. Both cores are given the same `CorsairLock` object through the existing `IHubLock` interface (`Program.cs:77` makes one per helper; it is safe to share, and the mutex belongs to whichever thread entered it), so the two threads simply take turns, as they do with OpenRGB and with any other program that uses the lock; 5.4 has the rule that keeps the fans from costing the hub its turn. No second lock object and no second way of making the mutex exists anywhere in `src`. `Program`'s exit code 5 now means a stuck USB call of either device.

### 5.2 The allow-list

`NodeFrame` has a private constructor and these factories. There is no factory that takes a plug, a start, a count or a command byte.

| Factory | Bytes after the report number |
|---|---|
| `Firmware()` | `02` |
| `Software()` | `38 00 02` |
| `Plane(plane, values)` | `32 00 00 30 pp` and exactly 48 values; `plane` is an enum of red, green, blue |
| `Commit()` | `33 FF` |
| `Reset()` | `37 00` |
| `Begin()` | `34 00` |
| `Hardware()` | `38 00 01` |
| `Stored(effect)` | `35 00 00 30 mm sp dd 00 xx R1 G1 B1 R2 G2 B2 00 00 00` then six zeros; `effect` is one of the three stored effects of 5.8, and `xx` is the constant gate HB settles (`00` until then) |

Rules, each pinned by a test that enumerates everything the type can build:

- Every frame is 65 bytes and starts `00`.
- The command byte is one of `02 32 33 34 35 37 38`.
- **Never plug 2:** in every frame that has a plug byte (offset 1 of `32 34 35 37 38`), it is `00`.
- `32` always has first light `00`, count `30`, plane `00` to `02`. `35` always has first light `00`, count `30`, mode `00`, `01` or `04`, speed `00` to `02`.
- A frame's bytes cannot change after it is built, and a frame is the only thing `INodePort.Write` accepts.

### 5.3 The transport

`HidNodeTransport` lists the HID devices with vendor `1B1C`, product `0C0B` whose report descriptor gives usage page `FFC0`, usage 1 and whose reports are 65 bytes out and 17 in; a device whose descriptor cannot be read is skipped, never chosen by its path. `Count()` is how many; it reads Windows' list only and never opens the box, so the host may ask it in any mode. `Open()` opens exactly one, shared (HidSharp's default), and throws for none or more than one. Write and read limits are each read's own (5.4), never HidSharp's default 3 s and never unlimited. `Read` returns the 16 bytes after the report number, or null at the limit. `Dispose` from another thread ends a call under way.

### 5.4 Timing

All on the worker's own clock (a `TimeProvider`, so tests use fake time). Constants live in `NodeCore`.

| What | Value | Note |
|---|---|---|
| A new picture | at most one every 40 ms (`FramePeriod`), on a fixed grid: the next is due 40 ms after the last was due, not after it was sent; a worker more than one period late skips to now | gate T7 |
| An unchanged picture | not sent again until 2 s after the last one sent (`KeepAlive`); then the whole picture is sent again | gate T3 |
| Wait for the shared lock, for a picture | at most 100 ms, then that picture is skipped (my call) | the next one is computed fresh for its own time |
| Wait for the shared lock, for a take or a hand-back | 250 ms a try. A take that found it busy tries again after 1 s, as the hub's does; a hand-back has two tries at most (5.8) | |
| Wait for one reply, and for one write | at most 50 ms each, in every unit (my call; 1 to 4 ms was measured for the two questions asked) | gates T7 and HB. The hand-back's five replies are unmeasured, and OpenRGB 1.0rc3 reads four of them with no limit at all |
| **Any locked unit**: a picture's, the take's, the hand-back's | the core's clock is read after every write and every read, and a unit found past 100 ms is abandoned there. So the lock is held for at most 100 ms plus one call's limit: **150 ms** (my call) | well under the 250 ms the hub's worker waits for the lock (`HubCore.LockLimitMs`) |
| A whole hand-back | at most 900 ms from "let go" to the port closed, both tries and their waits for the lock included (5.8) | fits the stop's 1.5 s |
| After a unit, before this worker enters the lock again | at least 10 ms (my call) | so a waiting hub worker, OpenRGB or any other user of the lock gets its turn |
| After an abandoned unit | 100 ms, then drain; the next picture is sent whether it changed or not | |
| Failed pictures in a row before letting go | 3 (my call) | |
| Retry after letting go for silence | 30 s, doubling to 10 min; back to 30 s after a success | the hub's rule |
| Watchdog | looks every 250 ms of real time; closes the port 1.5 s into one locked unit; ends the helper 3 s after that | the hub's rule and exit code 5 |

**The rule that protects the hub.** The hub's worker waits at most 250 ms for the lock; when it does not get it, it skips its round, and at a let-go it closes its port without sending hardware mode: its hand-back tries the lock once (`HubCore.cs:407-414, 557`). The hub is also the pump and the radiator fans, and "left held with nobody driving it" is the hub design's own anti-goal. So no unit of the fans' worker, the take's and the hand-back's included, may hold the lock for more than 150 ms, and the worker never enters it again within 10 ms: a hub unit that is waiting always gets in. This is pinned at two levels (12.2): in the core, a port that answers every packet at its limit never keeps the lock past 150 ms; in the host, with both devices driven and the fans' replies slow, the hub's hardware-mode frame is still sent, at a stop and at a conflict. The one thing that can break the rule is a USB call that never returns. That is the watchdog's case (5.6), and it is no more likely at a stop than at any other moment.

**Why 25 beside the hub's 8.** One picture's unit is a drain (one read of at least 1 ms, 5.5) and five exchanges, each a write (1 to 2 ms measured) and a reply (1 to 4 ms): 11 to 31 ms under the lock. A 1 ms wait can round up to Windows' 15.6 ms timer step unless the timer is made finer, which the worker needs in any case (below); without that a unit could reach about 46 ms. At 25 a second, 11 to 31 ms is 0.28 to 0.78 s of every second. The hub needs 0.06 to 0.32 s on top (four exchanges of 2 to 10 ms, eight times a second), and OpenRGB's other Corsair drivers, and any other user of the lock, come on top of that. So 25 a second fits only if the box answers in the lower half of what was measured, and what was measured is two questions, not pictures. Gate T7 settles it against a budget (my call): the locked time of a picture, drain included, averages at most 12 ms (three tenths of each second at 25) and never passes 40 ms; otherwise `FramePeriod` rises until the fans' share of the lock is at most three tenths of each second. When the lock is busy the fans lose a picture, not the hub its turn. Whether the rate holds with the hub driven at the same time is checked on the built thing (12.4), because the T7 script runs without the hub worker.

The worker's wait between pictures must be finer than Windows' default 15.6 ms timer step or the rate drops to about 21 a second; how it gets that is the builder's call (5.11), and the log's rate line (5.10) proves the result.

### 5.5 One exchange, one unit

- **Drain first.** Before a unit's first write the worker reads and discards reports already waiting: a late reply of its own, or another program's, since every open handle receives all of the box's replies. HidSharp has no read that does not wait (`HidHubTransport.cs:51-59`), so a drain is one read with a limit of 1 ms that comes back empty, plus one more for each report found, at most 8. It costs at least 1 ms a unit. The reports discarded are counted for the log (5.10): after a clean unit, a waiting report is one this worker did not cause, which is the only direct sign of a second writer the driver can have.
- **Then, for each packet:** write, then read one reply within the limit. Which status byte counts as accepted, for each kind of packet, is what the real box answered in gates T2 and HB while the fans did the right thing: a small table of constants in `NodeCore`, filled from the captures (12.1). `00` is expected, since both replies seen so far carry it, but it is not assumed: no driver for the real box checks this byte, and "00 is ok, 01 is an error" comes from an emulation. A missing reply, a status that is not in the table, or an error from the port ends the unit at once: nothing follows a failed packet.
- **The lock** is entered before the drain and left on every way out of the unit, an unexpected error included. Every exchange with the box happens inside a unit.
- **Never a read without a limit.** No call waits for the box for ever, and nothing on the host's loop or under the host's lock waits for the box at all except the hand-back at a stop (6.5).
- Because replies carry no command byte, a reply that arrives late would be taken for the next packet's. That is why a unit stops at its first missing reply, and why the next unit starts with the 100 ms pause and a drain.

### 5.6 Failures

| What happened | What the worker does |
|---|---|
| The lock was busy for a picture | skips it; not a failure; logged once per spell and once when it clears |
| A picture's unit failed (no reply, a status not accepted, too slow) | abandons it, counts it, logs the first of a run with its exchange ("fans: plane green: no reply"). The box is believed to show nothing of an uncommitted picture, so the fans keep the last whole one. That is fairly sure, not sure: an emulation says so and both drivers end every picture with a commit, but nobody has watched the real box (gate T2m or T7). Either way the next picture is sent whole after the pause, changed or not |
| Three in a row | closes the port, state `letGo` "the fans' box stopped answering", retry on the delay. No hardware-mode packet is sent to a box that is not answering; it falls back by itself. To what, and after how long, is gate T3's result: the stored effect, dark, or nothing at all (4.2). "The stored effect" is whatever the box last stored, and that is black if the store was made while the lights were off (5.7): the fans may then be dark although the lights are on, until DeadWare takes them again |
| A port error that says the device is gone | closes, `letGo` "the fans' box was not found"; taken again when the host's 5 s slow work sees one box |
| The take's firmware question, its declaration (5.7) or its first picture failed | the same as three in a row; a declaration that was still owed stays owed (5.7) |
| The lock can be neither made nor opened | the worker never talks to the box; `letGo` "DeadWare can't use the lock Corsair programs share" for the helper run |
| A USB call that never returns | the watchdog closes the port at 1.5 s (which ends the call; the unit fails and leaves the lock); if the unit is still under way 3 s later the helper ends itself with exit code 5 and the line "the front fans' USB call is stuck; ending the lighting helper so other programs get the Corsair lock back". The window restarts the helper as it does today |

Nothing is retried faster than the table says. Looking again for the box, and allowing holding again, never shorten a retry delay; the wake's end, a switch-on the owner starts and a successful take end it (the hub's ruling 17).

### 5.7 Taking the fans

A take, all on the worker, only while the host allows holding (6.2) and a scene has been posted (5.9):

1. Count the boxes. None: `letGo` "the fans' box was not found". More than one: `letGo` "this PC has more than one Lighting Node Pro".
2. Open. In one locked unit: drain; `Firmware()`; log the version.
3. Only when the box's stored state is in doubt (below): the declaration, in a unit of its own. A take that must declare does not start within a minute of the last store, unless it is the take of a take-over the owner started (below).
4. The first picture, in a unit of its own: `Software()`, the three planes, `Commit()`.
5. All answered as accepted (5.5): state `driving`; log "fans: first picture sent"; the effect clock starts (8.6).

There is no mode to enter beyond `38 00 02`, which starts every picture, as it does in both drivers known to work on real devices and in the T2 script. So the stream heals itself: after any gap in which the box fell back, the next picture takes it again.

**A take starts from a known state (my call).** A stream has only been seen steady, if gate T2 passes, on a box that already holds a 48-light group on plug 1 (4.2). The driver keeps that true without writing: every completed hand-back stores such a group (5.8), and switching off gives the box to OpenRGB, which stores one at every start. Where it may not be true, the take declares the count before its first picture: it sends the five packets of the hand-back (5.8), storing what the scene shows at that moment: Static in black while the scene is dark, the owner's chosen stored effect otherwise (my call, the ruling of 2026-11-28; below). It logs "fans: light count declared" with the reason and what was stored. Those are the packets gate HB proves, with a lit effect and with black, followed by a picture, which gate HB shows on both: on the stored desk-colour effect after its first hand-back, and on the group stored as black straight after its black step (4.1). Nothing is sent here that no gate has shown. A take declares:

- when it is the first take of a helper run: the helper cannot know what touched the box before it started (iCUE's launcher starts at sign-in, and iCUE ran on this PC on the morning of 2026-11-28). This is one write per DeadWare start, which is what 0.23 has OpenRGB do today;
- after a let-go for another program (iCUE, a Corsair service or program, DeadLight, another OpenRGB): it may have rewritten the box's groups;
- after a hand-back of this helper run that failed at both tries, or that 5.8 did not send for want of time or of the lock;
- when it is the take of a take-over (the switch turned on, 6.3): until then OpenRGB had the box and stored its own effect there, its Rainbow Wave or, with the lights off, Static in black (2.4). Without this a later fall-back, and the short form of 5.8, would show what OpenRGB stored and not what DeadWare stored. One write per switch-on, and the minute never holds it back (below).

A take does not declare at a wake, or when the fans are taken again after a let-go for silence or for a box that was unplugged: nothing but this worker has touched the stored group since it was last written. (If gate HB shows that the box loses its stored effect at power-off, a take at a wake declares as well; 4.2.) Nor does a take declare because a hand-back stored black, or because the lights have come on since the last store: nothing is stored a second time to put the chosen effect back. A declaration that is owed stays owed until one has been accepted: a wake, or a let-go for silence or for an unplugged box, that comes first does not cancel it. A take that failed (5.6) changes nothing here: a declaration that was still owed stays owed, and a failed take that owed none, or whose declaration had been accepted before its first picture failed, leaves none owed. No extra store follows a failed take.

**What a declaration stores, and what follows (my call, the ruling of 2026-11-28).** A declaration stores the scene of its own moment, and nothing is stored again when the lights later come on or go off. So a take in a dark room never flashes the chosen effect before the first black picture. The price: the box may hold black while the lights are on, after a take that declared in the dark, or after a hand-back that stored black with no declaring take since. Whatever falls back then (a killed helper, a box that stopped answering) leaves the fans dark although the lights are on, until DeadWare takes them again. The other way round, a box that holds the chosen effect lights the fans if it falls back while the lights are off. Both are accepted, and the guide says so (12.5). The short form of 5.8 shows the same stored effect, whichever it is.

**A take that must declare waits out the minute (my call, the ruling of 2026-11-28; 5.8).** At most one store a minute of any kind is sent, except a stop, switching off, and the take of a take-over the owner started. Any other take that must declare is therefore not started while less than a minute has passed since the last store of this helper run. It waits and sends nothing; the fans go on showing the box's own effect (or, after a hand-back that failed, what that left; 5.8); the state is `letGo` with a reason of the "in a moment" kind, shown as "On. DeadWare takes the front fans in a moment." (10.3); the log says so once (5.10). When the minute has passed the take runs and declares. A take that need not declare never waits for this. Nor does the take of a take-over (the switch turned on, 6.3): it declares at once, also within a minute of the last store, exactly as a stop and switching off store inside the minute, because it is the owner's own click (my call, the ruling of 2026-11-28, third round).

A declaration is a write to the box's memory, counted in risk 7. If gate T2b shows that the count must be declared at every take, every take is of this kind (4.2).

### 5.8 The hand-back

Whenever the worker holds the fans and is told to let go (a forbid from the host, or the stop), it sends, in one locked unit: `Reset()`, `Begin()`, `Hardware()`, `Stored(effect)`, `Commit()`; then it closes the port. Then it reports `letGo` with the reason and completes the caller's task.

- **One budget: 900 ms** (my call), on the core's clock, from "let go" to the port closed. A try is one wait for the lock (250 ms) and one unit (at most 150 ms, 5.4). If the lock was not had, nothing has been sent and the worker tries once more at once. If a packet failed, it waits 100 ms, drains, and sends the whole sequence once more. After the second try it closes, whatever happened, and logs the packet that failed.
- **Whole or not at all.** A try is started only when the caller's time allows a whole one. The stop passes what is left of its 1.5 s (6.5); with less than 400 ms left the worker closes without sending. `NodeWorker.Dispose` joins the thread as the hub's does (2 s), so an ordinary stop never ends the helper in the middle of a unit.
- **What a failed hand-back leaves.** Lock never had, or no time: nothing was sent; the box is still taking colours from the computer and falls back by itself (gate T3). Failed twice at a packet after `37 00`: the box's stored groups may be cleared, and what the fans then show is unmeasured; they may be dark (gate HBd, if the owner has it run) until DeadWare next takes them. That take declares the count first (5.7); if the failed tries got as far as sending a stored effect, it does so no sooner than a minute after them, unless it is the take of a take-over (below).
- The stored effect comes from the newest scene, so it is always current:

| The owner's choice (10.3) | Desk's Wave colours | Stored effect |
|---|---|---|
| the box's own rainbow | any | Rainbow Wave `00`, speed medium, the direction OpenRGB 1.0rc3 sends for it today (the plan reads that one value from OpenRGB's source, facts only) |
| a simple built-in effect in your desk's colours | two or more | Color Shift `01`, speed slow, the list's first two colours |
| | one | Static `04` in that colour |
| | none (the rainbow) | Rainbow Wave, as the first row |

- The colours are tuned as a picture's are (the device's colour correction and brightness, the page's brightness; 8.7), so the stored effect looks like what the fans just showed.
- **With the lights off at that moment the fans stay dark** (the owner's decision of 2026-11-28, in the owner's words "Stay dark"; 13.1 Q3). The mockup's table says the box "should then show what you chose", and choice 9 says "lights off means dark"; the owner was asked about the two together and chose dark. It covers every stop (Quit, lighting switched off, an update's or a roll-back's restart, the switch turned off, the end of the Windows session) and every let-go whose hand-back stores (my call on how far it reaches, the ruling of 2026-11-28). While the scene is dark (the switch, the shortcut, idle or lock), such a hand-back stores Static in black, whatever the table above says, and the fans stay dark until DeadWare takes them again. With the lights on a hand-back stores the chosen effect, as the table says. Nothing is stored afterwards to put the chosen effect back: the box holds black until its next store, which is the next declaring take (5.7) or the next hand-back made with the lights on. After a shut-down with the lights off the fans are dark at the next power-on until DeadWare has started. This is what a Quit with the lights off leaves today. Whether the box takes black at all is gate HB's black step (4.2). The other answer was not taken: storing the chosen effect whatever the lights do would light the fans in a dark room at a Quit, an update's restart or a let-go during idle, lock or lights-off. What "Stay dark" does not cover (my call; the owner is told): a let-go because another program has started, and a let-go within a minute of the last store, are sent in the short form whatever the lights are (the next two points), so the fans then show what the box holds, which may be lit. And it cannot reach the ways out that send nothing: with the lights off, a hand-back that failed or was not sent, and a killed helper, leave the box holding what it last stored; if that is the chosen effect, the fans may light when the box falls back by itself (gate T3) and stay lit until DeadWare takes them again.
- **Letting go because another program is running: the short form (my call; 13.1 Q4).** For iCUE, a Corsair service or program, DeadLight or another OpenRGB, the other program may already be talking to the box: the conflict scan is up to 5 s old, iCUE and the Corsair service are believed not to honour the lock, and since a reply does not repeat its command, the other program's replies could be taken for this worker's in the middle of the sequence. The full hand-back would then be a reset and a store sent into a box someone else may be driving, where the hub in the same case sends one mode packet. Three ways were weighed. *Short* (chosen): `Hardware()` and `Commit()` only, nothing stored; the fans show what the last hand-back or declaration stored. It needs gate HBs (its own approval, asked for in the hand-back sitting; 4.2): that the two packets alone bring the stored effect back at once. *Full* (not taken): the five packets as at a stop; always today's colours, but written into a box another program may be using. *None* (the fall-back): the port is closed, nothing is sent and the box falls back by itself (gate T3); it is used only if gate HBs shows that the short form does not bring the stored effect back at once, and the owner is then told. Which reasons get the short form is one table in `NodeCore`; stops and switching off always get the full hand-back. The log says which was done (5.10). Where this meets "Stay dark" (my call, the ruling of 2026-11-28; the owner is told): the short form is sent whatever the lights are. With the lights off at such a let-go it still stores nothing, so the fans show what the box holds, which may be lit, unless the other program lights them itself. Keeping them dark there would need the full hand-back with black, the very write into a box another program may be using that the short form exists to avoid; and when DeadWare stops lighting for iCUE, the rest of the desk goes to its own built-in lights as well. The same holds the other way round: if the box holds black, because its last store was made while the lights were off (5.7), the fans are dark after the short form although the lights are on.
- **The stored effect is written only at a hand-back that stores and at a declaring take (5.7), and at most once a minute.** Changing the desk's colours while DeadWare drives the fans sends nothing to the box's memory. Writing the memory a few times a day is accepted, and the release note says so (my call, told to the owner on 2026-11-28 with no objection so far; 13.1 Q5, risk 7). So that no run of events can wear the memory, one bound holds for every kind of store (my call, the ruling of 2026-11-28): within a helper run, no store is sent within a minute of the last one sent, a hand-back's or a declaring take's, accepted or not (a hand-back's two tries count as one). A restarted helper counts afresh: nothing is saved across helper runs. A let-go that comes inside the minute is sent as the short form above, whatever the lights are; that needs gate HBs as well, with the same fall-back. A take that must declare inside the minute waits until the minute has passed (5.7); the fans show the box's own effect meanwhile. Three things are exempt (my call, the rulings of 2026-11-28): a stop and switching off always get the full hand-back, also inside the minute, and with the lights off it stores black; and the take of a take-over the owner started (the switch turned on, 6.3) declares at once, also inside the minute, because it is the owner's own click. So the bound reads: at most one store a minute of any kind, except a stop, switching off, and the take of a take-over the owner started. A program that keeps starting and stopping causes at most one store a minute: each of its starts is answered with the short form, and the declaring take after each of its stops waits out the minute.
- **Suspend is not a hand-back.** The worker goes quiet at once, sends nothing and closes the port, as the hub does: the handler must return quickly.

### 5.9 Who makes the pictures

**The worker computes each picture itself, from a scene the host posts (my call).** The alternative is the hub's way: the host's paint loop computes the colours on its tick and posts them. It was rejected for the fans because the host's loop paints only while OpenRGB is connected and running (`DeviceHost.TickWork`, `DeviceHost.cs:697`), runs every OpenRGB call under the same lock with bounds of up to 3 s, and waits inline for OpenRGB's stops for up to about 10 s. The showpiece would freeze during every OpenRGB restart and stutter whenever another device was slow. With the worker computing, the fans keep moving whatever OpenRGB does, and the picture's time is the time it is sent.

- A **scene** (`FanScene`, Core, 8.2) is an unchangeable snapshot of everything a picture depends on except the time. The host builds it under its lock from the settings as they are shown (lights off by the switch, idle, lock or waking included) and posts it whenever it differs from the last one posted, on the same loop turn as the change. At the wake's end it posts the scene for after the wait before it tells the worker to resume, so the take there, and a declaration made in it (5.7), never sees a dark scene only because the PC was waking: dark at that take means the switch, the shortcut, idle or lock (6.5).
- The scene carries the host's clock origin, so the worker's desk time is the same number the host's paint uses for every other device: "Follow the desk" is in step with the keyboard.
- Each period the worker computes the 48 colours for now (8.1), tunes them (8.7) and, if they differ from the last picture sent or the keep-alive is due, sends them.
- `INode` calls, all returning at once from any thread: post the newest scene; allow or forbid holding, with the reason; go quiet (suspend) and resume (wake's end); look again for the box; play First Light now; let go within the time given and tell me when done (5.8); read the last snapshot. The worker raises "changed", which the host turns into `Wake()`.
- With each let-go the snapshot (`NodeSnapshot`) says what the worker last stored in the box in this helper run: the chosen effect, black, or nothing yet. The page's reason line is chosen from it (10.2). Nothing is saved across helper runs.

### 5.10 Logging

One line each in the helper's log, never per picture. Every line that reports a failure names its exchange and, when there was one, its status byte.

- A mode change requested, refused (why), settled (from, to); OpenRGB stopped and started for it; the take-over interrupted (why).
- "openrgb node pro detector: on|off" at every launch, beside the hub's line; "openrgb node pro detector: on (at stop)" when the stop wrote it.
- Take started; boxes counted when not exactly one; firmware; "fans: first picture sent"; taken again.
- **The lines that would prove each assumption** (lesson 6 of step 5):
  - *25 a second is reached and the lock is not hogged*: 10 s after each take, and then once an hour and at each let-go, "fans: in the last N s: P pictures sent, U unchanged and not sent, S skipped for the lock, F failed, D reports discarded before a picture; slowest reply R ms; locked time per picture: mean M ms, longest X ms; longest wait for the lock L ms".
  - *No other program is writing*, in two lines, because the scan cannot see everything. What the scan knows: at each take, "fans: taking; none of the programs DeadWare looks for is running" (no process named iCUE… or Corsair…, no DeadLight, no other OpenRGB; a program with another name is not seen, and the scan is up to 5 s old), or the list the last scan found; and every let-go for a conflict names it. What the box itself shows: the first time in a spell of driving that a drain after a clean unit finds a report, "fans: a reply nobody here asked for was waiting; another program may be talking to the box", and D in the line above.
  - *The light count was declared* (the third candidate of 2.3): at each take, "fans: light count declared (<why>; stored <the effect, or black>)" or "fans: light count not declared (a hand-back stored it)"; and once per wait, "fans: the take waits N s: a store was sent less than a minute ago" (5.7).
  - *The lock is shared fairly*: "Corsair lock busy" / "free again" once per spell, with the spell's length.
  - *The hand-back is sent and accepted*: "fans: handed back (Color Shift, 2 colours)" or "fans: handed back (Static, black: the lights are off)", with "at the second try" when it was; "fans: handed back, short form (nothing stored: <another program is running, or a store was sent less than a minute ago>)"; "fans: hand-back failed at <packet> (<why>), twice; closed"; or "fans: closed without a hand-back (<why>)", the why being no time left, the lock busy, or, once gate HBs has ruled the short form out, another program running or a store sent less than a minute ago (13.1 Q4, Q5).
  - *The box had fallen back before a take* cannot be read from the box; the time since the last picture sent in this helper run is logged at each take instead.
- Let go and the reason; a failed picture (the first of a run); three in a row; a call stuck and the port closed; the helper ending itself.
- The box appeared, disappeared, or more than one is listed: once per change.
- Never: a serial number, a device path, or any id from a reply. An error's type is logged, never its message, which can carry a path (as `HubWorker.Guard` does).

### 5.11 Left to the builder

Names of new types and files. How the worker's wait reaches 40 ms precision (a new `DllImport` is allowed where a managed API will not do; `NativeLibrary`, `GetProcAddress` and function pointers stay forbidden). Whether the watchdog type is shared with the hub's or copied. The shape of the scene's hand-off. The exact wording of log lines not quoted here.

## 6. Taking over and giving back

### 6.1 Fans mode (saved) and fans state (not saved)

One saved fact, owned by the helper: the **fans mode**, `openrgb` (the default) or `driven`. There is no third mode: nothing is checked after a take-over, so nothing can fail a check (choice 11).

- `openrgb`: OpenRGB's Lighting Node Pro detector is on. DeadWare's driver never opens the box. Everything about the fans is as in 0.23.
- `driven`: the detector is off; the worker takes the fans whenever 6.2 holds.

The **fans state** the helper reports is derived: `off` (mode `openrgb`), `switching`, `driving`, `letGo` with a reason.

A mode is saved only when it is settled. During a take-over the helper works in an unsaved in-between mode; `driven` is saved once the first picture has been accepted. A helper that dies, is stopped or meets a conflict before that leaves `openrgb` on disk.

### 6.2 Conditions for holding the fans

`NodeHold.Why` gives the first that fails, or none:

1. the mode is `driven` (else `off`);
2. the helper is not stopping (else "lighting has stopped");
3. the PC is not suspended or inside the 10 s wake wait (else waking);
4. the last conflict scan found none of: iCUE, a Corsair device service, the old Corsair service `Corsair.Service` (which does not block other lighting but does block the fans, as it does the hub; choice 13), DeadLight, another OpenRGB; nor any other process whose name starts with "iCUE" or "Corsair" (else that reason; for the last, "a Corsair program is running (<its name>)"). That last part is for the fans only (my call): gate T2 is measured with every such process away, so the fans are held only under the same condition. Other lighting and the hub keep today's exact names (`LightingConflicts.Classify`); the scan hands the fans' rule the extra names without classing them as lighting conflicts;
5. the scan did not fail, lighting is enabled and OpenRGB has not failed for good (else "lighting has stopped");
6. lighting has connected to OpenRGB at least once in this helper run (else starting). The first take waits for the lighting loop, as the hub's does, so every light comes up together and First Light plays when the desk is there to settle into (my call; the driver itself does not need OpenRGB);
7. no OpenRGB of DeadWare's own was launched with the Lighting Node Pro detector on, none lists a device named "Corsair Lighting Node Pro", and the OpenRGB the take-over stopped is no longer listed (else "OpenRGB still has the fans").

After a forbid, holding is allowed again only on a turn whose fresh scan stood (the hub's ruling R30). Once held, the fans are kept through OpenRGB crashes, restarts, reconnects and rescans, and the pictures keep coming.

### 6.3 The switch being turned on

The window shows the dialog (10.3) first; nothing is sent to the helper before the owner confirms. Then the request `setFanMode(driven)` replies at once: accepted, or refused with the red line's reasons. It is refused when a blocker of 6.2 items 4 and 5 is present (judged from the last scan, at most 5 s old), when no box or more than one is listed, when the settings cannot be saved, when the lock cannot be used, while the PC is suspended or waking, and while another mode change, the hub's included, is still running ("DeadWare is still switching. Try again in a moment."). The same holds the other way round: while the fans' change is running, `setHubMode` and `readHub` are refused as still switching (6.8). A store sent less than a minute before, which in practice means a switch-off a moment ago, is no reason to refuse: the take-over's take declares at once (5.7), exempt from the bound of one store a minute exactly as a stop and switching off are, because it is the owner's own click (my call, the ruling of 2026-11-28, third round; 5.8). After accepting, the helper reports `switching` and runs these steps on its loop, never holding the pipe:

1. A fresh conflict scan, off the lock. A blocker found here ends it as "did not finish".
2. Stop OpenRGB with the deliberate stop (`OpenRgbEngine.StopForRestartAsync`), drop the session and forget what was sent to every device, as after any OpenRGB restart. The hub, if DeadWare drives it, is kept by its own worker throughout.
3. The in-between mode is "taking over": the next OpenRGB launch has the Lighting Node Pro detector off. The stopped OpenRGB must no longer be listed (looked at each turn, for at most 10 s) before the worker is allowed to take. Then the take of 5.7, which declares, also within a minute of the last store.
4. The first picture was accepted: mode `driven` is saved. There is nothing to compare and no waiting period.
5. Start OpenRGB again. The helper connects as after any restart and lists the fans from the worker.
6. **Interrupted before step 4 completes** (a Stop, a conflict, suspend, the box vanishing or not answering, "OpenRGB still has the fans", 10 s without a take): the worker lets go if it holds, nothing is saved, and unless the helper is stopping it brings OpenRGB back with the detector on through the same deliberate restart, never beside an OpenRGB that did not exit. Red line: "The take-over did not finish (<why>). The switch is off and the fans stay with OpenRGB." A Stop always wins.

### 6.4 The switch being turned off

`setFanMode(openrgb)`: refused while a mode change is running or when the settings cannot be saved. Otherwise `switching`; the worker hands the fans back (5.8: always the full hand-back, also within a minute of the last store, with black if the lights are off) and the helper waits for it with no limit of its own (the hand-back's own 900 ms bounds it, 5.8, and behind that the watchdog, as the hub's ruling 21 says); mode `openrgb` is saved; OpenRGB is restarted deliberately with the detector on; state `off` once the restart has been started. OpenRGB then lists the box and DeadWare sets Rainbow Wave on it as 0.23 does. Between the hand-back and OpenRGB listing the box, the fans are shown as on their own and not painted.

### 6.5 Every way of stopping

| Stop | What runs |
|---|---|
| **Quit, lighting switched off, Update & restart, Roll back & restart, another OpenRGB chosen, Restart as administrator** | All are a `StopRequest`. In `DeviceHost.RunAsync`'s `finally` (`DeviceHost.cs:412-432`), before the engine stops: **the hub first, then the fans**, both **inside the one existing limit of 1.5 s** (`HubHost.HandBack`), not 1.5 s each. The hub's let-go is awaited as today; the fans' worker goes on sending pictures meanwhile, which cannot keep the hub from the lock (5.4). When the hub's let-go has completed, or at once when the hub is not held, the fans' worker is forbidden and its let-go is awaited with what is left of the 1.5 s. The hub's hand-back is one packet and normally takes some milliseconds, the fans' some tens; at worst the fans' takes 900 ms (5.8). It is always the full hand-back, also within a minute of the last store, and with the lights off it stores black (5.8). If the hub was so slow that less than 400 ms is left, the fans' worker closes without sending and the box falls back by itself (gate T3). The hub goes first because it is also the pump and the radiator fans (my call). Then both detectors are written on (6.7). Then the session-end answer. Then OpenRGB is stopped |
| **A blocking program appears** (iCUE, a Corsair device service, DeadLight, another OpenRGB) | `CheckConflictsAsync` forbids both workers before it stops OpenRGB (`DeviceHost.cs:513`). Neither is waited for: each lets go at its next step, on its own thread. The hub's one try for the lock (250 ms) always gets in, because no unit of the fans' worker holds the lock past 150 ms (5.4). At this let-go the fans' worker sends the short form, `Hardware()` and `Commit()` only, and stores nothing, whatever the lights are (my call; 13.1 Q4, 5.8; gate HBs). The fans then show what the box holds, which may be lit while the lights are off, or dark while they are on. When the program has gone and a fresh scan stood, the worker takes the fans again by itself, declaring the light count first (5.7), and no sooner than a minute after the last store (5.8) |
| **The old Corsair service, or any other process named Corsair… or iCUE…, starts** | Lighting goes on; the fans' worker lets go with "the Corsair service is running" or "a Corsair program is running (<its name>)" (the hub's lets go for the old service only, as today) and takes them again when it has stopped. What is sent at the let-go, what the fans then show, and the declaring take that follows no sooner than a minute after the last store: as the row above |
| **The Windows session ends** (sign-out, restart, shut down) | The helper's own hidden window raises the session end (`EverydayWatcher`, `SessionEnding`) and waits at most 3 s (`SessionEndWait`) for the ordinary stop above to have handed back **both** devices and written both detectors. Nothing is added to that budget: the stop is the same single 1.5 s. The log's first line becomes "session ending: handing the devices back" (my call; it says "the hub" today), and "session ending: answering the window" stays. **Not tried on a real PC**, for the hub or the fans. What the fans show at the next power-on if it does not happen is gate PO's question (4.2) |
| **Sleep** | From the suspend signal itself the worker goes quiet: nothing is sent, the port is closed |
| **Wake** | Nothing is sent during the 10 s wait. At its end the host tells the worker to resume: a take from step 1, and First Light plays if it is the chosen effect. If the scene is dark at that moment (for example the PC wakes to the lock screen with "Off when the PC is locked" on), the play is owed and comes when the lights first come on (8.6). If gate HB shows that the box loses its stored effect at power-off, this take declares as well (5.7) |
| **Lights off** (the switch, the shortcut, idle, lock) | Not a stop. The scene says dark; the worker sends black and re-sends it every 2 s. The fans stay held and nothing blinks. It works while OpenRGB is away too |
| **The window crashes** | Nothing changes: the helper keeps driving |
| **The helper is killed, crashes or ends itself** | Nothing runs. The fans keep their last picture until the box falls back by itself, and then show what the last completed hand-back, or declaring take, stored. After how long, and whether the box does it at all, is gate T3's result; what it shows on a group DeadWare stored is seen in gate HB (the silence after its first picture). What was stored is the scene of that store's moment, not of this one (5.7): the fans may light although the lights are off, or be dark although the lights are on, because the box holds black, until the new helper has taken them. Accepted (my call), and the guide says so (12.5). The window restarts the helper after 4 s (`RestartBackoff.Base`). The helper's OpenRGB died with it (`ProcessJob`), so the new helper has to launch OpenRGB, wait out its device search (about 12 s on this PC) and connect before it may take the fans (6.2 item 6): some 15 to 25 s after the helper died. So the owner sees the last picture, then very likely what the box stored (dark fans, if it holds black), then DeadWare's picture again. The new helper's first take declares, and stores what the lights are doing then (5.7) |

Sleep and a killed helper are the two ways the box is left taking its colours from the computer with nobody sending. Both end at the next take.

### 6.6 The start with the switch already on

`Initialize` reads the settings and sets both detectors for the first launch before any OpenRGB is started (the hub's ruling 19, widened). OpenRGB is launched without the box and finds everything else as usual; its device search takes about 12 s on this PC (11.9 to 12.1 s in the newest OpenRGB logs; the hand-over's figure was 16 s). The fans show the box's stored effect until condition 6 of 6.2 holds (they are dark if the box holds black, because its last store was made with the lights off; 5.7, 5.8); then the worker takes them. That first take declares, and stores what the scene shows then: black if the lights are off, the chosen effect otherwise (5.7). While the fans are `driven` but not held, they stay in the device list as on their own (never painted, drawn as "own effect"), as a let-go hub does.

### 6.7 OpenRGB's detector

- `OpenRgbConfig` gains the constant `NodeDetectorName="Corsair Lighting Node Pro"`. `Prepare` takes a second flag and writes that key at every launch, `true` or `false`, beside the hub's and the mouse's, and logs it. The two tests that compare the whole file to a minimal object gain the key. With no config folder nothing is written.
- `false` in mode `driven` and during the take-over's in-between mode; `true` in mode `openrgb`.
- `HubDetector` (`HubDetector.cs`) is widened, or given a sibling, so that **one** `Launching()` call reads both flags and records both as launched: every OpenRGB that runs was started with a known pair.
- **At every controlled stop both keys are written back on** (`OpenRgbConfig.HubDetectorOn` widened to both, called where it is today, `DeviceHost.cs:426`). It only changes an existing file, never creates the folder or the file, never throws, and logs one line per key it changed.
- **Guard against a stale setting**: 6.2 item 7. The cure is the one deliberate restart the hub already has; **one restart per helper run serves both devices** (my call), since a launch writes both keys. It is neither run nor spent while either device's mode change is running (6.8). If OpenRGB lists the box again after it, the fans stay let go for the run ("when DeadWare is restarted").
- Two programs must never hold the box: OpenRGB is always stopped before the worker takes it, and the worker has always let go before OpenRGB is started with the detector on.

### 6.8 Beside the hub

- **Both switches on at a start:** one launch, both detectors off. Each worker takes its device when its own conditions hold; no order between the two is needed, because each take is its own locked unit.
- **One switch turned while the other device is driven:** the take-over's OpenRGB restart does not touch the other worker; its device stays held and lit. Only the lights that go through OpenRGB blink.
- **One change at a time, in both directions.** While either device's mode change is running (a take-over, its back-out, a switch-off, the hub's 15 s speed check), three requests are refused as "still switching": `setHubMode`, `readHub` and `setFanMode`. Today each take-over looks only at its own flag (`HubTakeover.cs:67, 80`); the simplest form is one shared "a change is running" fact that both read. A `readHub` during the fans' take-over would otherwise read a hub that OpenRGB has just let go of.
- **The stale-detector restart waits for a running change.** While either device's change is running, neither device's "OpenRGB still has it" restart is run or spent (the hub's amendment 23, widened: today the host holds that restart back only while the hub's own change is switching, `DeviceHost.cs:567`). For the take-over under way, "OpenRGB still has the hub" or "OpenRGB still has the fans" is an interruption like any other. Otherwise the one restart of a helper run (6.7) could fire in the middle of the other device's take-over or the hub's speed check.
- **A stop:** one limit for both, the hub first (6.5).
- **The lock:** no unit of the fans' worker holds it past 150 ms, so the hub's worker never loses a round or a hand-back to the fans (5.4).
- The side finding of 2026-11-28 (the helper took its own freshly launched OpenRGB for a foreign one once, because a scan ran before the engine had recorded the new process id) can interrupt this take-over as it did the hub's. The second try passed. It is not cured in this step; the interrupted line says "another OpenRGB is running", and the log's "another OpenRGB seen" line shows it (13).

### 6.9 Going back to 0.23.0

- At every controlled stop the Lighting Node Pro detector is written on. 0.23 never writes that key and keeps what it finds, so its OpenRGB lists the box and 0.23 puts the fans on Rainbow Wave, as it does today.
- A helper that was killed leaves the key off. 0.23 then lists no front fans and they show the box's stored effect. The cure, in the release note: start and quit 0.24.0 once.
- With the switch on, `lighting.json` is version 6 (11.2). 0.23 reads it as "saved by a newer DeadWare", runs the lights and saves nothing over it. The release note recommends switching the front fans off before going back.
- With the switch off, the file is written at 5 or lower, and 0.23 reads and saves it. A save by 0.23 drops the fans' saved effect choices, which 0.23 does not know; they start again at their defaults in 0.24. The release note says so.

### 6.10 The acceptance list

The mockup's "moment by moment" table, word for word, with what makes each true:

| Moment | The owner was told | Met by | Checked |
|---|---|---|---|
| Lights off: the switch, the shortcut, idle or lock | "The fans go dark with everything else, as today. DeadWare keeps hold of them, so nothing blinks." | 6.5 | test; hardware check |
| Quit DeadWare, lighting switched off, or Update & restart | "DeadWare first hands the fans back to their box. The box should then show what you chose in part 3. Whether it still does after the PC was switched off is to be confirmed on your PC; the fans may be dark until DeadWare starts." | 5.8, 6.5; gate HB. With the lights off at that moment the fans stay dark, because black is stored: the owner's decision of 2026-11-28 (13.1 Q3) | test; hardware check |
| You sign out, restart or shut down Windows | "The background helper is built to hand the fans back first, the same way as the hub. That has not been tried on a real PC yet, for the hub or the fans. If it does not happen, the fans lose power with the PC, or are expected to fall back by themselves (see "The background helper itself dies")." | 6.5 | test only, unless the owner adds a sign-out to the hardware check |
| The PC sleeps | "DeadWare sends nothing. After waking it waits about 10 seconds, as today, then takes the fans again and paints them. If First Light is the chosen effect, it plays then. What the fans show during those seconds is to be confirmed on your PC." | 6.5, 8.6. If the wake ends with the lights off (for example at the lock screen with "Off when the PC is locked" on), nobody would see the play: it is owed once and comes when the lights first come on (my call; 8.6) | test; hardware check |
| iCUE or a Corsair service starts | "DeadWare lets go of the fans at once and says why. When they are gone it takes the fans again by itself. While iCUE runs, all other lighting stops too, as today." | 6.2, 6.5. At that let-go the short form is sent and nothing is stored, whatever the lights are (my call, 13.1 Q4; gate HBs): the fans show what the box holds. "By itself" can take up to a minute: the take that follows stores, and no store is sent within a minute of the last (5.8) | test only |
| DeadWare's window crashes | "Nothing changes: the background helper keeps driving the fans, as it keeps the other lights on today." | 5.9 | test only |
| The background helper itself dies | "The box is expected to fall back by itself after some seconds of silence. How many seconds, and what it then shows, is to be confirmed on your PC. DeadWare restarts the helper, which takes the fans again." | 6.5, last row; gate T3, and gate HB's silence after its first picture for what the box then shows. That is what the box last stored, which is black if the store was made while the lights were off (5.7) | gates T3 and HB only |
| Going back to 0.23.0 | "Whenever DeadWare stops in the normal way, it leaves things so that OpenRGB can take the fans again. The older version then puts them on Rainbow Wave, as it does today; to be confirmed on your PC. If the older version shows dark fans (the helper was ended, not stopped), start and quit 0.24.0 once." | 6.7, 6.9 | test; hardware check (switching off stands in for it) |

## 7. The light map

### 7.1 What a light is

`FanMap` (new, Core, pure) holds 48 `FanLight` records, index 0 to 47 in the order the box counts them:

| Member | Meaning |
|---|---|
| `Index` | 0 to 47 on plug 1 |
| `Fan` | 0 bottom, 1 middle, 2 top, as seen from the front of the case |
| `Rim` | true for the 12 rim lights, false for the 4 centre lights |
| `Angle` | where it sits on its ring, in radians: 0 at 3 o'clock, growing anticlockwise, seen from the front of the case |
| `X`, `Ly` | its place on its own fan in rim radii: radius 1 for the rim, 0.34 for the centre ring; `X = r·cos(Angle)`, `Ly = r·sin(Angle)` |
| `Y` | its place on the one tall picture: `(Fan − 1) × 2.35 + Ly`, so 0 is the middle fan's centre and up is positive |
| `H` | its height from 0 (bottom of the stack) to 1 (top): `(Y + 3.35) / 6.7` |

2.35 rim radii between fan centres is the mockup's figure and matches 120 mm fans with 50 mm rings. `X`, `Y` and `H` are the coordinates every effect of section 8 uses. `HC`, the height of each fan's centre, is `1/6.7`, `0.5`, `1 − 1/6.7`.

### 7.2 How the map is described

Three `FanMount` rows, one per fan on the chain, are the whole description; the 48 lights are computed from them:

| Member | Meaning |
|---|---|
| `Chain` | 0, 1, 2: lights `16×Chain` to `16×Chain + 15` |
| `Position` | 0 bottom, 1 middle, 2 top |
| `CentreFirstDeg`, `CentreClockwise` | the angle of the fan's first centre light, and whether the next three run clockwise (steps of 90°) |
| `RimFirstDeg`, `RimClockwise` | the angle of the fan's first rim light (its fifth light), and whether the next eleven run clockwise (steps of 30°) |

Within a fan the four centre lights come first, then the twelve rim lights.

### 7.3 The default map, and where the measured one is stored

The default, from the research (fairly sure for the fan blocks and centre-first; a lead for the angles):

| Chain | Position | Centre first, direction | Rim first, direction |
|---|---|---|---|
| 0 | 0 (bottom) | 90°, anticlockwise | 150°, anticlockwise |
| 1 | 1 (middle) | 90°, anticlockwise | 150°, anticlockwise |
| 2 | 2 (top) | 90°, anticlockwise | 150°, anticlockwise |

(The one numbered picture found puts the first centre light at the top and the first rim light at about 10 o'clock, both running anticlockwise. The owner looks at intake fans from the other side, so "mirrored" is as likely as not; gate T6 decides.)

**The measured map is a constant in code, not a setting (my call):** `FanMap.OwnerRig`, three rows, beside the fixed drawing of the same rig (`DeskPictures.OwnerRig`). Gate T2 gives `Position` for each `Chain`; gate T6 gives the four other members of each row. A PC that is not the owner's rig gets the default. A setting would need a screen to edit it, which is a non-goal; a wrong row is cured by changing the row.

### 7.4 How a wrong map shows, and its tests

- **Scanner** at its slowest: the bar must climb evenly through bottom, middle and top. Two fans swapped: it jumps. A fan's rim mirrored top to bottom: the bar runs the wrong way inside that fan.
- **Gears** at its slowest with one comet: each comet must turn smoothly in one direction, the middle fan against the other two. A comet that runs the wrong way, or one whose head leads its tail, is a wrong direction; a comet in the right direction that starts in the wrong place is a wrong first angle, which only **Lighthouse** shows (the beam breaks at that fan).
- The centre ring: Lighthouse's beam must cross each centre in line with the rim.
- Tests: every index 0 to 47 appears exactly once; each fan has 4 centre and 12 rim lights; the default map's light 4 is at 150° and light 15 at 120° on the bottom fan; a mirrored row gives mirrored `X`; `H` of every light lies within 0 to 1 and rises with `Position`.

## 8. The effects engine

### 8.1 Where it lives and its shape

New, in `DeadWare.Core`, pure: no clock, no I/O, no state between calls.

```
FanColor FanEffects.Light(FanScene scene, FanLight light, double t, double nowMs)
FanColor[] FanEffects.Frame(FanScene scene, double t, double nowMs)        // 48, by index
```

- `FanColor` is three doubles, red, green and blue, 0 to 1; more than 1 means "brighter than full" and spills toward white when it is turned into bytes (8.7).
- `t` is the **effect clock** in seconds (8.6): it runs faster or slower with the effect's Speed and restarts when First Light plays.
- `nowMs` is the **desk clock**: the helper's milliseconds since its start, the same number every other device's paint gets.
- Every effect is one function of (light, `t`, `nowMs`, palette, its settings), as in the mockup's script, whose functions `f` in the array `FX` are the reference: the port keeps every constant. The eight first-version effects share no state between lights or between pictures, and the engine must stay that way for them; the later effects that need a per-picture step (the mockup's `pre`) get it as a pure function of `t` and the settings, which is why nothing here may read a clock or keep a field.

Small maths, named as in the mockup: `cl(v)` clamps to 0..1; `sm(a,b,x)` is the eased step `u²(3−2u)` with `u = cl((x−a)/(b−a))`; `fr(x)` the fractional part; `gauss(d,w) = exp(−d²/w²)`; `wrap(a)` brings an angle into 0..2π; `mix(a,b,k)` blends two colours; `hash(n) = fr(sin(127.1n + 31.7) × 43758.5453)`; `noise(x,y,z)` is the smooth value noise over `fr(sin(127.1i + 311.7j + 74.7k) × 43758.5453)` with eased blending on all three axes; `hsv(h)` the full-strength colour circle.

### 8.2 The scene

`FanScene` (an unchangeable record) holds: the effect's id and its settings with defaults filled in; the desk's effect kind and its parameters (a copy of `LightingSettings.Effect`); the Wave's colour list; the fans' shared colour (`LightingPaint.ZoneColor` of the device's zone 0); the three own colours (or none); the desk point of the fans' zone (or none when the device is not placed); the device's tuning and the page's brightness; dark (lights off for any reason); the stored effect for a hand-back (5.8) or a declaring take (5.7); the map; and the host's clock origin.

### 8.3 The desk's colours (choice 5)

`FanPalette`, made from the Wave's Colours list (`Effect.Wave.Colors`, up to 8), whichever effect the desk runs:

| Colours in the list | `c0`, `c1` (the two an effect works with) | `at(u)`: along the colours, first to last | `cyc(u)`: round and round | `one` |
|---|---|---|---|---|
| two or more | the first and the second, also for a list of three or more (my call, told to the owner; 13.1 Q8): the mockup only showed two-colour desks, so the owner has not seen that the fans' own effects then use just the first two (Slow Drift uses the whole list, through `at`). The guide says so (12.5) | blends through the whole list in order, no wrap | `LightingEffects.SamplePalette` | false |
| one | that colour, and a lighter shade of it: `mix(c0, white, 0.5)` | from the colour to its lighter shade | between the two and back | true |
| none | two colours that travel slowly round the rainbow: `hsv(0.05·now + 0.6)` and `hsv(0.05·now + 0.93)`, `now` in seconds of desk clock | `hsv(0.85·cl(u))` | `hsv(u)` | false |

`hot` is the brighter of `c0` and `c1` (by `0.3R + 0.59G + 0.11B`) pushed toward white: `mix(that, white, 0.42)`.

**A fan's colour (choice 6)**, for the effects that allow own colours: the fan's own colour when it has one; otherwise, in "Follow the desk" (and so in First Light's `tgt`), the fans' shared colour, and in Gears, `c0`.

### 8.4 The eight effects

Order and groups as the list shows them. Sliders run 0 to 100. The first option of a choice is its default.

| Id | Name | Group | Own colours | Settings (default) |
|---|---|---|---|---|
| `follow` | Follow the desk | Follows the desk | with Static and Breathing | none |
| `firstLight` | First Light | Staged sequences | as "Follow the desk", in the look it settles into | Speed (50, "very slow" to "fast"); Ray direction: Bottom to top / Top to bottom / Diagonal; Plays: Once / Again and again; Every (15): 5, 15, 30 or 60 minutes, shown only with "Again and again" (10.6) |
| `lighthouse` | Lighthouse | All three fans as one picture | no | Speed (50); Direction: Clockwise / Anticlockwise / Swings like a pendulum; Beam width (45, "narrow" to "wide") |
| `hearth` | Hearth | All three fans as one picture | no | Flame height (55, "low" to "high"); Liveliness (50, "calm" to "wild"); Colours: A fire in the desk's colours / Classic fire |
| `meteor` | Meteor Shower | All three fans as one picture | no | Speed (50); How often (50, "rarely" to "often"); Direction: Falling / Rising, like embers |
| `scanner` | Scanner | All three fans as one picture | no | Speed (50); Bar thickness (35, "thin" to "thick"); Trail length (50, "short" to "long") |
| `drift` | Slow Drift | All three fans as one picture | no | Speed (50); Cloud size (55, "small" to "large"); Contrast (50, "soft" to "strong") |
| `gears` | Gears | Each fan alone | yes | Speed (50); Comets per ring: Two / One / Three; Tail length (50, "short" to "long") |

The catalogue (`FanEffectCatalogue`, Core) holds exactly this for each effect, plus its description (10.2) and whether it moves. The window builds the list and the controls from it, and the settings are validated against it, so a later effect is one catalogue entry and one function.

Below, `x`, `y`, `h`, `a`, `i` and `fan` are the light's `X`, `Y`, `H`, `Angle`, `Index` and `Fan`; `c0`, `c1`, `hot`, `at` are the palette's.

**Follow the desk.** The desk's own effect, evaluated for each light at its own desk point (9.2): `LightingEffects.Evaluate(kind, point, nowMs, params, base)`, where `base` is the fan's colour (8.3). So Static and Breathing show the shared colour or a fan's own; Wave travels through the fans light by light; Spectrum is one colour for all. With no desk point every light shows `base`. It uses `nowMs`, never `t`, and so is in step with every other device. It moves whenever the desk's effect is not Static.

**First Light.** With `q = h` (Bottom to top), `1 − h` (Top to bottom) or `h + 0.07x` (Diagonal); `qc` the fan centre's height taken the same way; `o` the fan's place in the ray's path (0 first); `tgt` the light's "Follow the desk" colour now, a fan's own colour included wherever "Follow the desk" would show it (the desk on Static or Breathing), as the mockup's `tgt = desk(L, P)` does:

| Stage | Effect clock | What happens |
|---|---|---|
| 1 Dark | 0 to 0.3 s | every light black |
| 2 The ray crosses | 0.3 to about 0.95 s (it is drawn until 2 s) | the ray's head is at height `p = −0.12 + 1.32·(1 − (1 − cl((t−0.3)/0.9))^1.4)`. With `d = q − p`: brightness `1.3·gauss(d, 0.05)`, plus behind it (`d < 0`) a crumbling tail `0.55·exp(d/0.17)·(0.4 + 0.6·hash(3.1i + floor(24t)))·(1 − sm(1, 1.9, t))`. Colour `mix(hot, c0, cl(−3d))` |
| 3 Each fan catches it and spins it | from the moment the ray crosses the fan's centre, `t0 = 0.3 + 0.9·(1 − (1 − (qc+0.12)/1.32)^(1/1.4))`; with `s = t − t0 > 0` | a spot runs round the rim, the fans alternating direction (`sg = −1` for odd `o`). Its head is at `±π/2 + sg·2π·turns(s)` (`+π/2` for Top to bottom), `turns(s) = 0.5s + 1 − (1 − s/2)³` for `s < 2`, then `2 + 0.5(s−2)`: two turns a second easing to half a turn. With `db` how far a rim light is behind the head and `g = sm(2, 3.5, s)`: brightness `max(1.25·gauss(min(db, 2π−db), 0.42)·(1−g), (1 − db/len)^(1.6(1−g)) while db < len)`, faded in by `sm(0, 0.25, s)`, where the tail `len = 1.7 + (2π − 1.7)·g`. The centre lights glow at `0.1·sm(0, 0.4, s)·(1−g)` |
| 4 The light spreads round each ring | `s` from 2 to 3.5 | `g` goes 0 to 1: the tail grows until the ring closes and evens out; the colour moves from `hot` to `tgt` by `cl(0.75g² + 0.25g·db/2π + fin)`; a swell of the rim's brightness, `× (1 + 0.35·sm(3.1, 3.5, s)·(1 − fin))`; a sparkle on rim lights where `hash(9.7i + floor(18s)) > 0.7` for `s` 3.3 to 4.1, white at up to 0.7, strongest at 3.7. The centre comes on by `sm(3.3, 3.6, s)·(1 + 0.4·(1 − fin))`: it overshoots by up to 40% and eases down as the fan settles. A centre light's brightness is this plus stage 3's glow, and its colour throughout is `mix(hot, tgt, 0.4 + 0.6·fin)`. (Both terms are the mockup's, lines 448-449, written out so that this table alone gives the mockup's look; my call) |
| 5 Settling into the desk's look | `s` from 3.5 to 4.3 | `fin = sm(3.5, 4.3, s)` takes every light to exactly `tgt` |
| Then | | "Follow the desk", exactly |

At Speed 50 the whole sequence is over about 5.2 s after it starts (the last fan is crossed at about 0.9 s). With "Again and again" it plays again every chosen number of minutes of real time: over the last 1.7 s before the next play the fans fade to black (`1 − sm` over 1.5 s, then 0.2 s dark), and the clock restarts. When it plays is 8.6.

**Lighthouse.** One beam about the middle fan's centre. `th = sg·1.1·t` with `sg = −1` clockwise, `+1` anticlockwise; for the pendulum `th = −π/2 + 2.9·sin(0.8t)`, with the afterglow scaled by `|cos(0.8t)|` and trailing on the side the beam came from. Width `w = 0.25 + 0.7·width/100`. With the beam's direction `u = (cos th, sin th)`: brightness `gauss(y·ux − x·uy, w) · sm(−0.6, 0.5, x·ux + y·uy)`; an afterglow `0.3·exp(−behind/0.8)` for lights more than 0.5 from the centre, `behind` being the angle the beam has passed them by. Colour: `0.1·c0 + 1.2·brightness·mix(c1, white, 0.3) + afterglow·c1`.

**Hearth.** No Speed; its clock runs at 1. `ht = 0.5 + 0.8·height/100`, `lv = 0.5 + 1.5·live/100`. Two noise fields rising: `n = noise(1.3x + 7, 0.9y − 1.5·lv·t, 0.4·lv·t)`, `m = noise(2.7x, 2.3y − 2.8·lv·t, 0.9t + 5)`. Heat `k = cl(1.15 − h/ht + (n−0.5)(0.3 + 1.5h) + 0.45(m−0.5))`. In the desk's colours: below 0.45, `c0·k/0.45`; to 0.85, `c0` to `c1`; above, `c1` toward white by up to 0.7. Classic fire: `(cl(2.6k), 0.85·cl(2.6k − 0.9), 0.6·cl(2.6k − 1.9))`.

**Meteor Shower.** A streak every `per = 3.8 − 3·often/100` seconds, each starting up to 0.4 of a period late by `hash(1.9n)`; the last four are drawn. `q = h` (Falling) or `1 − h` (Rising). For a streak of age `s`: head at `1.1 − 1.2·(s/1.1)^1.15`, `d = q − head`; it falls down a line offset sideways by `1.3·(hash(2.7n + 2) − 0.5)`, with `side = gauss(x − that, 0.8)`; brightness `1.3·gauss(d, 0.035)·side`, plus above it (`d > 0`) a sparkling tail `exp(−d/0.24)·(0.7 or 0.18 by hash(5.3i + 11n + floor(16t)) > 0.4)·side·exp(−3·max(0, s − 1.1))`; colour from `hot` at the head to `c1` then `c0` along the tail. After `s = 1.02` the lowest 0.3 of the stack gets a splash, `mix(c1, white, 0.3)` at `0.9·exp(−3.5(s − 1.02))·(1 − 0.7·q/0.3)`. Background `0.08·c0`.

**Scanner.** The bar is at height `0.5 − 0.47·cos(1.25t)`, moving with `vel = sin(1.25t)`. `d` is how far a light is behind it. Brightness `gauss(d, 0.03 + 0.09·thick/100)`, plus behind it a trail `0.55·|vel|·exp(−d/(0.04 + 0.4·trail/100))`, capped at 1.2. Colour: `mix(c0, white, 0.5)` on the way down, `c1` on the way up, blended by `sm(−0.4, 0.4, vel)`. Background `0.12·c0`.

**Slow Drift.** `z = 1.15 − 0.85·size/100`. `n = (noise(xz, yz + 0.07t, 0.16t) + 0.5·noise(2xz + 9, 2yz, 0.23t + 4))/1.5`. Colour `at(cl(0.5 + (n − 0.5)(1.5 + 5·con/100)))`, at brightness `0.3 + 0.7·sm(0.25, 0.75, noise(xz + 20, yz + 3, 0.13t + 7))`.

**Gears.** Centre lights: `0.3·c1`. Rim: `n` comets (1, 2 or 3), `sec = 2π/n`; the middle fan turns against the other two and is half a sector out of step, so the three mesh: `w = wrap(sg·(sg·2.2t + (middle ? sec/2 : 0) − a))` with `sg = −1` for the middle fan, `db = w mod sec`. Tail `tl = 0.35 + (tail/100)·(sec − 0.7)`. Brightness `max(gauss(min(db, sec − db), 0.4), 0.9·(1 − db/tl)^1.5 while db < tl)`. Colour: the fan's colour; with two or three comets every second one is `c1`. Background 0.05 of the colour.

### 8.5 Which effects move

"Follow the desk" moves when the desk's effect is not Static. First Light moves while its sequence runs and afterwards as "Follow the desk" does. The other six always move. A scene whose effect does not move, and a dark scene, produce the same picture every period, so the worker sends it once and then every 2 s.

### 8.6 The effect clock and when First Light plays

The worker owns the effect clock: `t = base + (nowMs − at)/1000 × rate`.

- `rate = 6^((speed − 50)/50)` for an effect with a Speed slider: a sixth at 0, 1 at 50, six times at 100. 1 for Hearth and for "Follow the desk".
- **A slider never makes the fans jump.** When a new scene changes the rate, the worker re-bases: `base` becomes `t` as it was at that moment, `at` becomes now.
- **The clock restarts** (`base = 0`, `at` = now) when: the worker takes the fans (the start, the wake's end, the switch turned on, taken again after a let-go); another effect is chosen; First Light's Ray direction or Plays is changed; "Play First Light now" is pressed; and at each repeat. So choice 3's "plays when DeadWare starts, when the PC wakes, and when you press Play First Light now" holds, and it also plays whenever the fans come back to DeadWare (my call).
- **When the lights come back on after lights-off, idle or lock, First Light does not play again** (my call, told to the owner; 13.1 Q7). The clock does not restart, unless a play is owed (the next point), and the fans return as the desk's look. If the owner later wants First Light there too, "the scene stops being dark" joins the list above for First Light only, and nothing else changes.
- **A First Light that fell in the dark is owed, once** (my call, the rulings of 2026-11-28; the wide reading is confirmed). When any restart of First Light's clock comes while the scene is dark (a take, a repeat of "Again and again", the button, choosing the effect, or any other restart of the list above), nobody saw the play: for example a wake that ends at the lock screen with "Off when the PC is locked" on, or a start with the lights off. The worker then remembers that a play is owed, one however many fell, and restarts the clock when the scene first becomes lit, so the play is seen then. With nothing owed the point above stands: lights that come back after lights-off, idle or lock bring the desk's look and no play. Choosing another effect drops what is owed.
- The repeat interval is real time, not effect time.
- The worker's snapshot carries `base`, `at` and `rate` whenever they change, so the host can compute the same picture for the window (10.1).

Frame rate: the aim is 25 pictures a second, `NodeCore.FramePeriod = 40 ms`, one constant, set by gate T7 (4.2). Every effect depends on time only, never on the number of pictures drawn.

**Determinism for tests.** The engine takes both clocks as arguments, and the core is stepped with a fake `TimeProvider`: the same scene, map and times give the same 48 colours, on any machine.

### 8.7 From a colour to the bytes sent

For each light, in this order:

1. Dark scene: black.
2. Spill: with `m` the largest of the three parts, if `m > 1` add `0.55·(m − 1)` to all three; then clamp each to 0..1.
3. Scale to 0..255 as a fraction, with no screen curve (my call: the mockup's curve stood in for a screen's response; the real lights are judged on the hardware check).
4. Tune with one rounding: `LightingLayers.TuneExact` with the device's colour correction and brightness and the page's brightness (choice 9), the same call keyboards with layers use.

The window's picture gets the colours after step 3, rounded: before brightness, as for every device today.

### 8.8 The later effects

Ripple, Two Tides, Fill and Drain, Firework, Spin Cycle, Night Sky, Double Beat, Thermometer and Storm are out of scope. The engine must not make them hard: an effect is a catalogue entry and a pure function; the palette and the map already give what they use; an effect's settings are a table of named values, not a fixed shape; and the scene can carry one more input (the processor temperature the Thermometer needs) without changing the worker.

## 9. Follow the desk

### 9.1 What stays in Core

Everything that paints the other devices: `LightingPaint.Lights` still gives one colour per zone, `LightingEffects` is unchanged, and the four desk effects, their parameters and their maths are untouched. The front fans' zone keeps its one desk point, which every other part of the window uses (the layout, the plain desk view, the tower).

### 9.2 What changes

- A light's desk point is the zone's desk point plus the light's offset on the picture: `(zone.X + 0.27 × 25/440 × X, zone.Y − 0.38 × 25/418 × (Y + 0.69·(Fan − 1)))`, with `X`, `Y`, `Fan` of 7.1. The factors are the ones `DeskPictures.PointOf` uses for the inside view, and 25 is the picture's ring radius; the last term spreads the fans to the picture's 76 units between centres (3.04 radii) from the effects' 2.35. In picture mode the zone's point is the middle fan's centre (the mean of the three parts' points, `DeskPicture.cs:119-121`), so each light lands exactly where the picture draws it. In the plain view the same offsets are laid round wherever the owner placed the device (my call).
- "Follow the desk" then asks `LightingEffects.Evaluate` once per light (8.4). On the owner's desk the three fans span about 0.18 of the desk's height, so at the Wave's default Spread its colours shift gently from the top fan to the bottom one, and at a high Spread several bands travel through the stack: "A Wave travels through the fans light by light, not as one block" (choice 4).
- `LightingPaint.Animating` (both overloads) and `LightingPaint.ShowsLights` learn the fans: a driven front-fans device whose scene moves counts as animating, and a driven front-fans device always counts for `ShowsLights`, because its picture is only in the helper's frames, never in the state. The host's loop uses the fast tick for the fans' sake only while a window is subscribed to previews, and then whether or not OpenRGB is running (10.1).
- `LightingPaint.HardwareModeDefaults` keeps its entry. It applies only to a device that offers a mode named "Rainbow Wave", which is OpenRGB's copy; the helper's own listing offers "Direct" alone (10.5).

## 10. The window

All owner-facing strings of this section are constants in a new `FanTexts` (Core), with the rules that pick between them, tested there. The WinUI files get a hand trace with file and line, as in steps 3b to 5, since there is no WinUI test project.

### 10.1 The Lighting page: the picture

- **How the window gets the colours.** Through what it already has: `PreviewEvent.Lights`, device key to the lights' colours packed as `RRGGBB` (`DeviceHostProtocol.cs:85-87`), which the picture already reads for keyboards (`DeskPictureView.cs:659, 725`). For the front fans the entry is 48 lights, 288 characters, computed by the host with the same `FanEffects.Frame`, the scene it posted and the worker's clock (8.6), so it matches what the fans show. It is sent only while a window is subscribed, at most every 100 ms like every preview (`DeviceHost.PreviewGap`) (my call: ten a second in a picture whose fans are 50 units across, against 25 on the real fans; the mockup's small picture ran at 25).
- **The fans' entry does not wait for OpenRGB (my call).** Today a preview is made only in `TickWork`, which returns early and forgets the last frame whenever OpenRGB is not running or not connected (`DeviceHost.cs:697-707`), and the fast tick needs a connected session (`DeviceHost.cs:380`). The real fans keep moving through exactly those times (5.9, 6.2), so the picture would show unlit rings beside moving fans: during OpenRGB's search right after the switch is turned on, and at every OpenRGB restart. So the fans' entry is made in a step of its own that runs on every loop turn, as the hub's step does (`DeviceHost.cs:396-397`), while the fans are driven and a window is subscribed; a driven, moving fans scene selects the fast tick with or without a session; and when no ordinary preview frame is due, the event carries the fans' entry alone.
- **Drawing** (`DeskPictureView.DrawFanRing`, `DeskPictureView.cs:874-884`): a front fan DeadWare drives, with a frame for it, is drawn as the mockup draws it: the dark ring and centre ring, then 16 soft dots, 12 on the ring (radius 25) and 4 on the centre ring (radius 8.5), each at its light's `X`, `Ly`, in its colour, light adding up where glows overlap. `front1` is the top fan (`Fan` 2), `front2` the middle, `front3` the bottom. Lights off, or driven with no frame yet: the unlit rings.
- **Not driven** (the switch off, let go, or switching): the grey outlines of today.
- **Caption** under "front fans ×3": the effect's name while driven; "own effect" while not; "switching…" while switching.
- Tapping any of the three selects the fans' card, as today.

### 10.2 The Lighting page: status, reason line and the card

**Status line** (`HubTexts.Running`, widened): the device count leaves out the hub and the front fans whenever DeadWare drives them or has let go of them.

| Hub | Fans | Text after "N devices through OpenRGB" |
|---|---|---|
| driven | off | " · the Corsair hub is driven by DeadWare" (as today) |
| driven | driven | " · the Corsair hub and the front fans are driven by DeadWare" |
| off | driven | " · the front fans are driven by DeadWare" (my call) |
| on its own | on their own | " · the Corsair hub and the front fans are on their own" (my call) |
| any other pair | | the hub's part as today, then " · the front fans are driven by DeadWare" or " · the front fans are on their own" (my call) |

**Reason line** (the page's yellow line), while the fans are let go for a reason that is not starting, waking or the short wait before a store (5.7):

- "DeadWare has let go of the front fans because <reason>. <What the fans show.> DeadWare takes them again <when>." The middle sentence depends on the reason (the table's last column): it is only said where it is true.
- Hub and fans let go for the same reason: "DeadWare has let go of the Corsair hub and the front fans because iCUE is running. The fans show the box's own effect, unless iCUE lights them itself. DeadWare takes them again once iCUE has quit." (the mockup's line; for another shared reason, the same sentence without the iCUE clause). Its middle sentence changes by the rules under the table, as a fans-only line's does.
- One line shows at a time: waking, locked and idle first, then the hub's, then the fans' (my call).

| Reason (after "because") | "DeadWare takes them again …" | The middle sentence |
|---|---|---|
| iCUE is running | once iCUE has quit | "The fans show the box's own effect, unless iCUE lights them itself." |
| the Corsair service is running | once the service has stopped | "The fans show the box's own effect." |
| a Corsair program is running (<its name>) | once it has stopped | the same |
| DeadLight is running | once DeadLight has quit | the same |
| another OpenRGB is running | once it has quit | the same |
| lighting has stopped | when lighting runs again | the same |
| the fans' box was not found | when it is plugged in again | none: an unplugged or unpowered box lights nothing |
| the fans' box stopped answering | when DeadWare tries again in a moment | no hand-back was sent, so it follows gate T3's result: "The fans show the box's own effect after about N seconds.", "The fans may be dark." or "The fans may stay on their last picture." Where the box holds black (below), the first of the three reads "The fans go dark after about N seconds." instead. Left out until T3 has run |
| this PC has more than one Lighting Node Pro | when only one is plugged in | none |
| OpenRGB still has the fans | once OpenRGB has restarted without them (once the one restart is spent: when DeadWare is restarted) | none: OpenRGB is lighting them |
| DeadWare can't use the lock Corsair programs share | when DeadWare is restarted | as for "stopped answering" |

The first six rows say "the box's own effect" because a hand-back was sent. What the middle sentence then says follows what was sent and what the box holds; the worker reports with each let-go what it last stored in this helper run: the chosen effect, black, or nothing yet (5.9).

- **A full hand-back was sent**: "lighting has stopped", outside the minute of 5.8, and at a stop inside it as well, since a stop always gets the full hand-back. With the lights on it stored the chosen effect: "The fans show the box's own effect." With the lights off it stored black (the owner's "Stay dark", 13.1 Q3): "The fans stay dark." The row keeps saying that until DeadWare takes the fans again, whatever the lights do meanwhile, because black is what the box then holds.
- **The short form was sent**: the five program rows (my call, 13.1 Q4), and a "lighting has stopped" let-go, other than a stop, that came within a minute of the last store (5.8). Nothing was stored, so the fans show what the box already held, whatever the lights are (my call, the ruling of 2026-11-28; this is how the owner is told on the page). Three cases:
  - the box holds a lit effect and the lights are on: the row's sentence as the table gives it;
  - the box holds a lit effect and the lights are off: the row's sentence, then "They do so even though the lights are off." It follows the lights, and is dropped again when they come on;
  - the box holds black, because its last store was made while the lights were off (5.7): "The fans are dark." whatever the lights are now; in the iCUE row, "The fans are dark, unless iCUE lights them itself."
- **If gate HBs rules the short form out**, nothing is sent at those let-goes, and those rows follow gate T3's result as "the fans' box stopped answering" does.
- **A hand-back failed at both tries, or was not sent** for want of time or of the lock (5.8): the box was not brought back to its own effect, so the row follows gate T3's result as "the fans' box stopped answering" does, which is what 4.2 (T3) says of this line. Where a try failed after the reset, the box may hold nothing, and the row reads "The fans may be dark." (5.8; gate HBd, if the owner has it run).

**Before the first store of a helper run** the worker does not know what the box holds: nothing is saved across helper runs, and the box may hold black from the run before (a Quit with the lights off, then a start while iCUE is running). At such a let-go every row that has a middle sentence reads "The fans show what their box last stored."; in the iCUE row, "The fans show what their box last stored, unless iCUE lights them itself." (the ruling of 2026-11-28, third round).

**The card.** Title "Front fans". Sub-line: "Corsair Lighting Node Pro · " and then "switching…", "driven by DeadWare", "on its own · DeadWare is not lighting it" or "lit through OpenRGB".

| Fans | The card shows |
|---|---|
| **off** (the switch off) | today's note, "This device runs its own effect, **Rainbow Wave**. DeadWare's colours, brightness and colour correction don't reach it while it does.", and under it "To choose an effect here, switch on "DeadWare drives the front fans" in Settings → Lighting." Effect and Colours dimmed. Brightness and Colour correction dimmed, each with "As today: does not reach the front fans." |
| **driven** | Effect, Colours, Brightness, Colour correction, all live |
| **let go**, or **switching** | Effect and Colours dimmed; Brightness and Colour correction dimmed, each with "Not while DeadWare is not lighting the fans." |

**Effect.** A drop-down grouped by the catalogue's groups in this order: "Follows the desk", "Staged sequences", "All three fans as one picture", "Each fan alone" (the first version has no "Reacts to the PC" entry, so that group is not shown). Under it the chosen effect's description, then its settings as the catalogue lists them (a slider with its two end labels, or a row of options), then, for First Light only, the button **Play First Light now**. An effect with no settings shows "No settings of its own: it uses the desk's effect, colours and speed."

Descriptions, word for word:

- Follow the desk: "The fans do what the keyboard and the rest of the desk do: the same effect, the same colours, in step."
- First Light: "Your idea. The fans are dark; a ray of light shoots through all three; each fan catches it and whirls it round; the light spreads until every fan is lit, then settles into the desk's look."
- Lighthouse: "One long soft beam turns slowly about the centre of the middle fan, like a lighthouse, sweeping across the top and bottom fans as it goes round."
- Hearth: "A fire burning up the front of the case: the bottom fan glows hot and steady, the middle fan flickers, and tongues of flame lick into the top fan."
- Meteor Shower: "Every few seconds a bright streak falls from the top fan to the bottom, leaving a sparkling tail that crumbles away; when it lands, the bottom fan gives a small splash of light."
- Scanner: "A soft bar of light glides up the whole stack and back down, slowing at each end, with a fading trail behind it."
- Slow Drift: "Soft clouds of the desk's colours wander slowly over all three fans, like a lava lamp; nothing ever jumps and it never visibly repeats."
- Gears: "Each fan carries bright comets on its ring; the top and bottom fans turn one way and the middle fan the other, in step, like three meshed gears."

**Colours.** Three rows, "Top fan", "Middle fan", "Bottom fan", each with its swatch and a button reading "own colour" or "shared colour". Clicking a row opens the page's existing colour picker, with its existing way back to the shared colour. The rows are live only when own colours show: in Gears, and in "Follow the desk" and First Light while the desk's effect is Static or Breathing (First Light settles into exactly that look, 8.4; my call, 10.6). The line under them:

- live: "Click a fan to give it a colour of its own, or to put it back on the shared one."
- "Follow the desk" or First Light on Wave or Spectrum: "The desk's Wave colours everything itself. Own colours show with Static and Breathing." ("Spectrum" for "Wave" as it applies.)
- any other effect: "This effect paints all three fans as one picture, so it uses the desk's colours."

**Brightness** and **Colour correction** are the card's existing sections (`DeviceSections`), sent with the existing `setDeviceTuning` request under the fans' key. While driven they work as on every other device and carry no note (my call: the mockup's "Now works on the front fans, as on every other device." explained the change and belongs in the release note).

The device list's "Own effect" word (`DeskGeometry.Where`) shows for the fans while they are not driven, as it does for a hub on its own.

### 10.3 Settings → Lighting

Order: **Enable lighting**, **OpenRGB location**, **Corsair iCUE LINK hub** (all as today), then the new **Front fans (Corsair Lighting Node Pro)**, then **iCUE**, **DeadLight**, **Conflicts**. The new block is a `FanSection` beside `HubSection` (`src/DeadWare.WinUI/HubSection.cs`).

A switch labelled "DeadWare drives the front fans", a state line under the label, and under both the fixed line: "When this is on, DeadWare sets each of the fans' 48 lights itself, many times a second. The fans' box only lights them. It has no fan plug and cannot change their speed, so nothing about cooling changes."

| State | Switch | State line and anything under it |
|---|---|---|
| off | off | "Off. The fans are lit through OpenRGB and run their box's own Rainbow Wave, as they do today." While lighting is blocked by iCUE: "Off. All lighting is stopped while iCUE runs, as today." |
| switching | as it will be, disabled | "Switching… the lights blink once." |
| driving | on | "On. DeadWare is driving the front fans. Effect: <effect name>." |
| let go: starting, waking, or waiting out the minute before a store (5.7) | on | "On. DeadWare takes the front fans in a moment." (10.6) |
| let go, any other reason | on | "On, but DeadWare has let go for now." and the caution line of 10.2 |

Red lines under the switch (one at a time, cleared by the next click):

- Blocked: "DeadWare can't take the front fans yet: <reasons joined with ', and '>. See below for what to do, then try again." Reasons, in this order: "iCUE is running", "the Corsair service is running", "a Corsair program is running (<its name>)", "DeadLight is running", "another OpenRGB is running", "the fans' box was not found", "this PC has more than one Lighting Node Pro", "lighting is not running", "DeadWare can't save its lighting settings", "DeadWare can't use the lock Corsair programs share".
- Interrupted: "The take-over did not finish (<why>). The switch is off and the fans stay with OpenRGB."
- Still switching: "DeadWare is still switching. Try again in a moment."

The switch is disabled, with the page's existing explanation, while lighting is disabled or the helper is not connected.

**The dialog** (switching on only; switching off asks nothing). Title "Let DeadWare drive the front fans?". Body:

- "OpenRGB restarts without the fans' box, so all lights blink once: they go dark for some seconds and come back. DeadWare then lights the three fans itself."
- "The box only lights the fans. It cannot change their speed, so nothing about cooling changes and there is nothing to check afterwards."
- Muted: "You can switch back at any time. The fans then go back to OpenRGB."

Buttons **Drive the front fans** and **Cancel**.

**The choice under the switch**, dimmed while the switch is off. Lead: "With the switch on, whenever DeadWare has let go of the fans, they show:" Two options:

- "the box's own rainbow, as today"
- "a simple built-in effect in your desk's colours", the default (choice 10), with the muted text "The box has a few simple effects of its own, in up to two colours. DeadWare gives it your desk's first two colours when it hands the fans back."

Under both, muted, by gate HB's result:

- kept across power-off: "That is: after Quit DeadWare, during an update, after you sign out of Windows, and from power-on until DeadWare starts. If the lights were off at that moment, the fans stay dark. When iCUE, another Corsair program or another lighting program starts, DeadWare lets go without storing anything, so the fans show what their box last stored: that can be lit while your lights are off, or dark while they are on. While iCUE runs, iCUE may light them itself."
- not kept across power-off: "That is: after Quit DeadWare, during an update, and after you sign out of Windows. If the lights were off at that moment, the fans stay dark. From power-on until DeadWare starts the fans may be dark. When iCUE, another Corsair program or another lighting program starts, DeadWare lets go without storing anything, so the fans show what their box last stored: that can be lit while your lights are off, or dark while they are on. While iCUE runs, iCUE may light them itself."

(Both wordings carry "If the lights were off at that moment, the fans stay dark.": the owner's decision of 2026-11-28, 13.1 Q3. Both carry the sentence that begins "When iCUE, another Corsair program or another lighting program starts": my call, the ruling of 2026-11-28, said here so that the owner reads it where the choice is made; it names Corsair programs because any of them makes DeadWare let go of the fans (6.2 item 4). The muted text under the second option ends "when it hands the fans back", with no "each time": my call, the ruling of 2026-11-28. The mockup's "To be confirmed on your PC" sentences are answered by the gates and are not shown in the app. If gate HB removes the desk-colour option, the whole choice is not shown.)

**iCUE.** The lead line changes by four words: "iCUE and DeadWare can't both drive the hub or the front fans. iCUE stays installed; these three things only need to be off. DeadWare shows them and never changes them for you." (`HubSetup.Lead`, `HubSetup.cs:17`). The three lines, their marks and instructions are unchanged, and red still means "blocks the take-over", now of either device.

### 10.4 What the window sends, and its flow

`FanSwitchFlow` (new, Core, pure, beside `HubSwitchFlow`): a click on an off switch shows the red blocked line if the last state names a blocker, else the dialog, and on confirm sends `setFanMode(driven)`; a click on an on switch sends `setFanMode(openrgb)`. It shows the switch as it will be while the state is `switching`.

### 10.5 One identity

- New `FanIdentity` (Core): the fixed key `nodepro`, the name "Corsair Lighting Node Pro". OpenRGB's device of exactly that name is presented under `nodepro` instead of its serial-and-location key when exactly one is listed; with two or more none is re-keyed and the switch is refused.
- The helper's own listing, in mode `driven`: key `nodepro`, the same name (the picture matches parts by name, `DeskPicture.cs:80`), OpenRGB's type for it (4), one zone, index 0, "Corsair Channel 1", 48 lights, and the single mode "Direct". OpenRGB's copy is left out of the list while the mode is `driven`, as the hub's is (`LightingDeviceService.cs:132`), and the resize at `LightingDeviceService.cs:85-115` runs only for OpenRGB's copy.
- **The one copy, never a move:** when `nodepro` has no tuning or no zone colour, they are copied once from OpenRGB's old key for the box, where the mouse's and the hub's copies run. The old entries stay, so 0.23 still finds them. The hardware mode and the layout are not copied.
- `DeviceView` gains an optional trailing member `Fans`: `openrgb`, `driven` or `own`; null for every other device and from a helper that does not know it.
- In `LightingDeviceService`, the "device without an OpenRGB index" seam gets its third case: the fans are never painted from the loop (the worker paints them), are unlit for the preview unless driven, and `Shape`, `Unlit`, `Views`, `Preview`, `PreviewLights` and the clean-up loops are each checked for them (`LightingDeviceService.cs:67, 157-163, 212-217, 279, 316-366`).

### 10.6 Additions to the mockup (my calls)

- The transient state line "On. DeadWare takes the front fans in a moment." for starting and waking, as the hub has, and for the wait of up to a minute before a take that stores (5.7).
- The "did not finish" and "still switching" red lines, and the blocked reasons beyond iCUE.
- The let-go sentence for reasons other than iCUE, with its middle part said only where it is true (10.2); the reason "a Corsair program is running (<its name>)" (6.2 item 4); and the status-line texts for the pairs the mockup did not show.
- First Light's Colours rows behave as "Follow the desk"'s do: live while the desk's effect is Static or Breathing. The mockup dimmed them and said "This effect paints all three fans as one picture, so it uses the desk's colours", which is not true of First Light: its last stage shows a fan's own colour, in the mockup's own script too.
- First Light's fourth setting, **Every**: 5, 15, 30 or 60 minutes, default 15, shown only with "Again and again". The mockup said "It can play again every so many minutes" and showed seconds.
- The mockup's stage line ("2 of 5 · The ray crosses"), its Replay button, its "25 pictures a second" tick box, its "Try it" bars and NEW tags belong to the mockup and are not in the app.
- The first time the switch is turned on, the effect is "Follow the desk", the list's first entry.
- Cases the mockup did not show, settled on 2026-11-28 (13.1, "Decided"):
  - When another program makes DeadWare let go, the box is only told to show its own effect, in two packets, and nothing is stored, whatever the lights are. The fans then show what the box last stored, which can be lit while the lights are off (5.8; Q4).
  - The box's memory is written a few times a day, the release note says so, and at most one store a minute of any kind is sent, except a stop, switching off, and the take of a take-over the owner started (switching on is never refused or held back for it). A let-go inside the minute stores nothing; a take that stores waits until the minute has passed (5.7, 5.8; Q5).
  - A take that stores, stores what the lights are doing at that moment: black while they are off. Nothing is stored again when they come on. So no chosen effect flashes in a dark room, and a helper that is killed, or a box that stops answering, may leave the fans dark although the lights are on, until DeadWare takes them again (5.7).
  - First Light does not play again when the lights come back after lights-off, idle or lock. A play that fell while the lights were off is owed once and comes when they first come on (8.6; Q7).
  - With three or more desk colours the fans' own effects use the first two, and Slow Drift the whole list (8.3; Q8).
  - The sentences of 10.2 and 10.3 that say what the fans show after a let-go with the lights off, or with black held by the box, and "The fans show what their box last stored." for a let-go before DeadWare has stored anything since it started.

### 10.7 The guide's and the page's old wording

The guide's sentences that say DeadWare does not put its colours on the Lighting Node Pro (`docs/user-guide.md:280, 315, 317, 339, 392, 406`) stay true with the switch off and are rewritten to say so (12.5). The card's "own effect" note stays for the switch-off state.

## 11. Settings and data

### 11.1 `lighting.json`

`LightingSettings` gains `Fans` (`FanSettings`), written only while it differs from its default, like `Hub`:

| Member | Values | Default |
|---|---|---|
| `Mode` | `"openrgb"`, `"driven"` (text, never a number) | `"openrgb"` |
| `Effect` | one of the eight ids of 8.4 | `"follow"` |
| `Settings` | effect id → (setting key → value as text): only values that differ from the catalogue's defaults | empty |
| `OwnColors` | three entries, bottom, middle, top: `#RRGGBB` or null | all null |
| `WhenLetGo` | `"desk"`, `"rainbow"` | `"desk"` |

Validation (`Fans.Validate`, called from `LightingSettingsCodec.Values`): a known mode, a known effect, every effect id and setting key in `Settings` in the catalogue, every slider value a whole number 0 to 100 and every option one the catalogue lists, exactly three own-colour entries each null or `#RRGGBB`, a known `WhenLetGo`. A newer file's `Fans` that this build refuses is reset with `Everyday`, `Mouse` and `Hub` (`LightingSettingsCodec.Finish` and `NewerShape`, which name the members one by one). `DeviceHost.Clone` (`DeviceHost.cs:225-232`) copies members by hand and gains `Fans`.

Brightness and colour correction are the existing `Devices["nodepro"]` entry. The fans' place on the desk is the existing layout entry.

### 11.2 The version

`LightingSettings.CurrentVersion` becomes 6. Written version (`DeviceTunings.WrittenVersion`): **6 only while the fans mode is not `openrgb`**; otherwise the existing 5 / 4 / 3 / 2 / 1 rule. So a PC that never turns the switch on keeps a file 0.23 can save, and so does one that turned it off again; in the second case the file still carries the `Fans` member with the saved effect choices, which 0.23 skips when reading and drops when it saves (6.9). There is nothing to migrate: a file without `Fans` reads as the defaults.

Every test that uses version 6 as "a newer file" moves to 7. There are at least twenty, in `tests/DeadWare.Tests/DeviceTuningTests.cs` and `LightingSettingsCodecTests.cs` and in `tests/DeadWare.Devices.Tests/DeviceHostTests.cs` and `LightingStoreTests.cs`; the plan lists each.

### 11.3 The pipe

`Version` stays 1; window and helper ship from the same build. Every request replies at once and none waits for the box.

- `HostState` gains an optional trailing member `Fans` (`FanView`): the state, the reason code and its detail, and the last refusal or interruption for the red line. The helper sends a state whenever this member differs from the last one sent.
- `DeviceView.Fans` (10.5).
- Requests:
  - `setFanMode(Mode)`: `openrgb` or `driven` (6.3, 6.4).
  - `setFanEffect(Effect, Settings)`: the chosen effect and that effect's whole settings; null settings leave them as saved.
  - `setFanColor(Fan, Color)`: fan 0 to 2; null puts it back on the shared colour.
  - `setFanStored(Choice)`: `desk` or `rainbow`.
  - `playFans`: plays First Light now; saves nothing; refused in plain words when the fans are not driven or the effect is not First Light.
- Refusals are plain words through `HostReplyCodes`, in its style; "still switching" reuses `HubBusy`'s sentence.
- The picture's colours ride in the existing `PreviewEvent.Lights` (10.1). No new event.

### 11.4 An older version and the newer file

Covered in 6.9: 0.23 with a version 6 file runs the lights and saves nothing; with a version 5 file that carries `Fans`, it reads, runs and may save, losing only `Fans`.

`settings.json` (the window's file) does not change.

## 12. Testing

Tests state literal expected values, never a constant shared with the code under test, and use fake time, never a real-time deadline. The build and the full suite pass before every commit; the measurement tests keep to their own job.

### 12.1 Capture before you fake

The fake transport (`FakeNodeTransport`, beside `FakeHubTransport` in `tests/DeadWare.Devices.Tests`) answers with the bytes the real box gave:

- from T1, already in hand: the firmware reply, 16 bytes, `00 00 0A 04` then zeros;
- from gate T2: the replies to `38 00 02`, to each plane and to the commit;
- from gate HB: the replies to `37`, `34`, `38 00 01`, `35` and the commit.

The plan states each fixture's literal bytes, so the plan is not finished before T2, T3 and HB have run (4.1): no fake reply, no table of accepted status bytes (5.5), no byte 8 and no allow-list entry for `39` is written from a guess. A fixture holds what a script logged. T1 logged whole replies. The approved T2 script logs only the first 4 of a reply's 17 bytes, and only for the first picture: with the logging change of 13.1 Q2 (made and checked again; the owner is asked at the still-picture sitting) it logs all 17 bytes of every distinct reply; without it, the T2 fixtures take the status byte from the capture and are zero elsewhere, marked as assumed, until gate HB's script, which logs whole replies and sends the same picture, has shown the rest (my call). The fake refuses, as a test failure, any frame that is not 65 bytes, does not start `00`, has a plug byte other than `00`, or is not on the allow-list.

### 12.2 Unit tests

- **Core.** The map (7.4). The palette for none, one, two and five colours, with literal colours (with five, `c0` and `c1` are the first two; 13.1 Q8). Each effect: the same inputs give the same output twice; every part of every colour is finite and not negative; properties that need no hash or noise are pinned with literal values (First Light: every light black at `t = 0.1`; the ray's head height at `t = 0.75`; every light equal to "Follow the desk" at `t = 6`, and the same with an own colour on the middle fan and the desk on Static; Scanner's bar at the bottom at `t = 0`; Gears' middle fan turning against the others; Lighthouse's beam along +x at `t = 0`); for Hearth and Slow Drift, that no light changes by more than a stated step between two pictures 40 ms apart ("nothing ever jumps"). The plan computes a small table of reference colours from the mockup's own functions for inputs where no `hash` or `noise` is involved, and the port must match them within 2 in 255. "Follow the desk" equals `LightingEffects.Evaluate` at each light's point, byte for byte. Spill and tuning with literal values. The effect clock: a Speed change does not move `t`; each restart sets it to 0; a dark scene that becomes lit again does not restart it (13.1 Q7), except that a First Light whose restart fell while the scene was dark restarts once when the scene first becomes lit, whichever restart it was (a take, a repeat of "Again and again", the button, choosing the effect), once however many fell, and not at all after another effect was chosen (8.6). The stored effect for none, one and two desk colours and for the rainbow choice, and Static in black for a dark scene whatever the choice (13.1 Q3). `FanTexts` for every state, reason and red line, with the middle sentence of 10.2 for each case under its table ("The fans stay dark." where a hand-back stored black; "They do so even though the lights are off." after the short form with a lit effect held and the lights off; "The fans are dark." where the box holds black; "The fans go dark after about N seconds." for a box that stopped answering while it holds black; "The fans show what their box last stored." for a let-go before the first store of a helper run, with ", unless iCUE lights them itself" in the iCUE row), the state line for a take that waits out the minute, and both sentences under the choice (10.3): the lights-off one and the one on another program starting. The status line for every pair of hub and fans states. The settings codec for `Fans`: the written-version rule (6 only while the mode is not `openrgb`), a 0.23-shaped file round-trips byte for byte, every invalid value is refused, a newer file's bad `Fans` is reset. The identity and its one copy. `FanSwitchFlow`.
- **Devices.** `NodeFrame`: every frame byte-exact, and the enumeration of 5.2. `NodeCore` against the fake transport and fake time: the take's sequence and log lines; one picture every 40 ms on the grid; an unchanged picture sent once and again at 2 s; dark; a busy lock skips a picture and is logged once; a unit stops at its first missing reply and the next starts with a drain; three failed pictures let go and retry at 30 s then 60 s; the hand-back's five packets in order with the newest scene's stored effect; a hand-back that fails at a packet waits, drains and tries once more, never a third time, and still closes; a hand-back given less than 400 ms sends nothing; with a dark scene the hand-back stores Static in black, whatever the choice (13.1 Q3); a let-go for another program sends `Hardware()` and `Commit()` only and stores nothing, with a dark scene as well (13.1 Q4); a let-go within a minute of the last store sends the short form, with a dark scene as well, while a stop or a switching off inside that minute sends the full hand-back, with black for a dark scene (13.1 Q5); a take that must declare within a minute of the last store sends nothing until the minute has passed, reports the "in a moment" state meanwhile, and then declares; the take of a take-over declares at once inside that minute; a program that starts and stops again and again never causes two stores within a minute; a hand-back's two tries count as one store, and a store that was not accepted counts as well; each let-go reports what was last stored in this helper run: the chosen effect, black, or nothing yet; no unit, the hand-back's included, keeps the lock past 150 ms when every reply comes at its limit; the take declares the light count at the first take of a helper run, after a let-go for another program, after a hand-back that failed and at the take of a take-over, and not at a wake or after a let-go for silence, except that a declaration still owed is made there too; a take that failed at its firmware question, its declaration or its first picture leaves a declaration owed only if one was still owed: the next take does not declare after a failed take that owed none, nor after one whose declaration was accepted before its first picture failed (5.6); a declaration with a dark scene stores Static in black and one with a lit scene the chosen effect; no declaration follows a hand-back that stored black, and nothing is stored when a dark scene becomes lit; the picture after an abandoned unit is sent although unchanged; a reply's status is judged by the captured table; quiet on suspend sends nothing; a take on resume; a stuck call: port closed at 1.5 s, the helper's end asked for 3 s later; the statistics line. `NodeHold` for each condition in order, with a process named "CorsairCpuIdService" forbidding the fans and neither the hub nor other lighting. `NodeTakeover` with a fake worker and a fake engine: OpenRGB stopped before the take; the detector off for the restart; `driven` saved only after the first picture; an interruption at each step saves nothing and ends in `openrgb`, "OpenRGB still has the fans" included; a Stop is never held up; `setFanMode` refused while the hub's change runs, `setHubMode` and `readHub` refused while the fans' runs; `setFanMode(driven)` accepted within a minute of the last store, and the take-over's take then declares at once (6.3); neither device's stale-detector restart run or spent while either change runs. The host: the hub's hand-back, then the fans', inside one 1.5 s; with both driven and the fans' port answering every packet at its limit, the hub's hardware-mode frame is still sent, at a stop and at a conflict; a hub that uses up the limit leaves the fans closed without a packet; both detectors written on at the stop, before the session-end answer; a conflict forbids both workers before OpenRGB stops; the session end with only the fans driven; the scene posted on a settings change, on lights off and on idle. `OpenRgbConfigTests` for the new key (written at every launch; on at stop only in an existing file). `LightingDeviceService`: OpenRGB's copy left out in mode `driven`; no resize for the helper's listing; the 48-light preview entry, still sent while OpenRGB is restarting. `KeyPressRuleTests` unchanged and green.

### 12.3 What cannot be tested without the hardware

That a picture is steady; that the map is right; that 25 a second looks smooth, alone and beside the hub; that the box takes and keeps a stored effect; what the box does in silence; how the real lights look against the mockup (brightness of dim trails, the spill toward white). `HidNodeTransport` itself is not unit-tested.

### 12.4 The hardware check of the built thing

On the owner's PC, after the build, each item approved one at a time, in short sittings. The owner starts and stops everything from instructions; the helper's log is read between items. Scripts follow step 5's pattern (fresh backups of `settings.json`, `lighting.json` and `OpenRGB.json` per sitting, a marker file, restore to the installed version).

**A standing rule for every sitting (lesson 3 of step 5).** With the switch on, OpenRGB runs without the box and a second thread shares the Corsair lock many times a second: both are new for every other light as well. When a sitting shows a fault on any light (the hub, the memory, the board, the fans), the next step is the same action with the switch off, and if needed with the installed 0.23.0 (the restore script exists), before any cure is planned. The record says which build showed the fault.

**First sitting: the switch.**

1. Settings shows the new block, off, and the iCUE lines truthfully. Nothing logged.
2. Switch on, confirm. Owner looks at: all lights blink once, then the fans in "Follow the desk", steady. Log: OpenRGB stopped, detector off, firmware, light count declared (the take of a take-over, 5.7), first picture sent, mode settled, the 10 s statistics line.
3. Lights off and on with the shortcut: the fans go dark and come back, nothing else blinks. Log: no let-go.
4. Quit DeadWare. Owner looks at: the fans change to the chosen stored effect at once. Log: handed back, both detectors on. Start again: the fans are taken.
5. Switch off: the fans go back to Rainbow Wave through OpenRGB. Log: handed back, mode `openrgb`, detector on.

**Second sitting: the effects.** With the hub driven as well.

6. Each of the eight effects for a few seconds at its defaults, against the mockup beside it. First Light three times: by the button, by choosing it, and by a restart of DeadWare.
7. The map: Scanner and Gears at their slowest, and Lighthouse (7.4).
8. Smoothness with the hub driven and FanControl running, the first time the fans' stream shares the lock with every other user at once: Gears and Meteor Shower at full Speed. Log: the statistics line shows the rate reached, the slowest reply, the locked time per picture, the longest lock wait and the reports discarded.
9. Brightness, colour correction, a fan's own colour, the desk's colours changed: the fans follow.

**Third sitting, if the owner wants it.** Sleep for a minute and wake (First Light plays after about 10 s; if the PC wakes to the lock screen with "Off when the PC is locked" on, it plays when the PC is unlocked, and only that once); the stored-effect choice changed to the rainbow and Quit; a sign-out with the switch on (never yet tried for the hub either).

Not tried on hardware unless the owner adds it: a Quit with the lights off (the fans stay dark); iCUE or a Corsair service starting while DeadWare drives the fans, with the lights on or off; a start with the lights off (black is stored, and First Light is owed until the lights come on); the box unplugged; a stuck USB call; a killed helper; going back to 0.23. Tests cover them; the guide and the release note say so.

### 12.5 Guide and release note

- `docs/user-guide.md`: a new part for the front fans (the switch, the dialog, the effect list with one line each, the colours, what Quit, sleep and a sign-out do, the choice of what the fans show when DeadWare has let go, that the fans stay dark if the lights were off at that moment, and after a shut-down with the lights off until DeadWare has started again, that with three or more desk colours the fans' own effects use the first two and Slow Drift the whole list, the iCUE lines now counting for the fans, which other programs make DeadWare let go, and, in gate T3's words, what the fans show after a killed helper or a hand-back that failed, with the lights off as well). The part also says, each in a plain sentence or two (my call, the rulings of 2026-11-28):
  - when iCUE, another Corsair program or another lighting program starts, DeadWare lets go without storing anything, because that program may already be using the box; the fans then show what their box last stored, which can be lit although the lights are off, or dark although they are on, just as the rest of the desk goes to its own built-in lights when iCUE starts;
  - the box holds what DeadWare last stored in it, and DeadWare stores what the lights were doing at that moment. So if the background helper is ended, or the box stops answering, the fans may be dark although the lights are on, or lit although they are off, until DeadWare takes them again;
  - DeadWare normally stores in the box at most once a minute. Only three things store sooner: DeadWare stopping, and you turning the switch off or on. So after a program that made it let go has gone, it can take up to a minute until DeadWare takes the fans again;
  - a First Light whose moment came while the lights were off, for example when the PC wakes to the lock screen, plays once when the lights first come on. The sentences at lines 280, 315, 317, 339, 392 and 406 are rewritten to say "while **DeadWare drives the front fans** is off". The Quit paragraph (line 396) names the fans beside the hub.
- `docs/releases/v0.24.0.md` is written in the habit of `docs/development.md` (what changed; no repeated installation steps); the version in `Directory.Build.props` becomes 0.24.0. The note says: the switch is off after the update; what going back to 0.23.0 does (6.9), with "start and quit 0.24.0 once" for dark fans; that after an update from 0.23.0 nothing about the fans changes until the switch is turned on. It also says, in one sentence, that DeadWare stores an effect in the fans' box when it starts and when it hands the fans back, a few times a day and normally never more than once a minute (my call; 13.1 Q5). "Normally" stands for the three exceptions of 5.8 and for a restarted helper, which counts afresh.
- Both carry an honest paragraph, "What has been tried on a real PC", written twice: before the hardware check it says that nothing of the built version has been tried yet and lists what the gates measured with test programs; after it, it lists what was tried and what was not (12.4's last paragraph, and the session end). It is corrected, in plain words, if a reading turns out wrong.
- `THIRD-PARTY-NOTICES.md` gains a paragraph under Lighting: the Lighting Node Pro's protocol facts were learned from OpenRGB, liquidctl, OpenLinkHub and the CorsairLightingProtocol project; no code and no tests of theirs are copied; the effects are DeadWare's own.
- No tag is created by the build; the owner is asked first.

### 12.6 The standing safety greps

Run by the controller's gate before every commit, as in step 5 (`gate.sh` in step 5's records is the model):

- no test starts, or names as a process to start, anything called OpenRGB;
- no serial number, device path or id from a reply in `src`, `tests`, `docs` or a log line's format: the patterns are the forms a Windows device path and the box's reply ids take;
- no frame with a plug byte other than `00` anywhere outside the test that proves it cannot be built;
- the forbidden names of `KeyPressRuleTests`.

## 13. Risks and open questions

| # | Risk or question | Who settles it |
|---|---|---|
| 1 | The whole of way A rests on T2, and T2 shows a still picture on a box that already holds a 48-light group. | gate decides (T2, then T2r, T2b, T2c as 4.2 says; then the owner, on way C). For a moving picture before the build: **OPEN (owner)**, Q1, asked at the still-picture sitting |
| 2 | The fall-back time and picture when nobody talks to the box. | gate decides (T3; HB's silence after its first picture, for a group DeadWare stored) |
| 3 | Whether the box takes and keeps a stored effect in the desk's colours; byte 8; whether `39` is needed; how fast the five replies come. | gate decides (HB; HBb and HBc each their own approval); if no desk-colour effect is taken or kept, **owner decides** what the fans show then (choice 10: "we talk again"; Q9). Whether the box takes Static in black is HB's black step; if it does not, **owner decides** what a stop with the lights off leaves (4.2) |
| 4 | The light map. | gate decides (T6) |
| 5 | Whether 25 a second holds, alone and with the hub driven, inside the lock budget of 5.4. | gate decides (T7, then 12.4 item 8); if it must drop below 15, **owner decides** which effects or speeds give way |
| 6 | No cause of the August strobe is proven, so it could return under a condition the gates did not meet. The conflict scan is up to 5 s old, so a Corsair-named program that starts between two scans can write beside DeadWare for up to 5 s; a program with another name is never seen. | the log lines of 5.10 are shipped so a repeat can be explained (the drain count is the direct sign); then builder's call |
| 7 | Writing the box's memory wears it; nobody knows its endurance. DeadWare writes it at each hand-back that stores and at each declaring take (5.7): a few times a day, never per picture. Takes and fall-backs may make the box save as well; that is known from an emulation only. It is not a new kind of load: 0.23 already has OpenRGB send the same stored-effect sequence at every connect, wake, lights-on and lights-off. | accepted (my call, told to the owner on 2026-11-28 with no objection so far; Q5): the release note says it in one sentence, and one bound holds for every kind of store (5.8; gate HBs): at most one store a minute of any kind, except a stop, switching off, and the take of a take-over the owner started. The minute is counted within one helper run, from the last store sent, a hand-back's or a declaring take's, accepted or not (a hand-back's two tries count as one). A let-go inside the minute is sent in the short form and stores nothing; a take that must declare inside it waits. So a program that keeps starting and stopping causes at most one store a minute. Outside the bound, and said here so that it is not overstated: a stop and switching off always store, once each; the take of a take-over stores at once, once per switch-on, so an owner who turns the switch off and on again and again causes a store per click; and a helper that was restarted counts afresh, so its first take declares, no sooner than about 15 s after its start (6.5). Q10 if gate T2b needs a declaration at every take; one more store per wake, inside the bound, if gate HB shows that the stored effect is lost at power-off (4.2) |
| 8 | A late reply taken for the next packet's, since replies carry no command byte. | builder's call within 5.5; the drain and the stop-at-first-miss rule are the cure |
| 9 | The helper's own fresh OpenRGB taken for a foreign one at a take-over (seen once on 2026-11-28). | not cured here; builder's call whether the plan widens the existing "scan during a launch is discarded" rule; otherwise the owner clicks again |
| 10 | OpenRGB shares the lock, and FanControl may (2.4); a long hold by either costs the fans pictures. | the first try of T2 shows whether FanControl makes the lock; T7's second part and 12.4 item 8 show the stream beside it; the statistics line shows it afterwards; builder's call |
| 11 | The picture in the window runs at 10 a second, not the mockup's 25. | builder's call to raise it for the fans only if it looks poor; the pipe can carry it |
| 12 | How the real lights look against a screen: dim trails, the spill toward white, colours at low brightness. | hardware check; then builder's call on the constants of 8.7 |
| 13 | Timer precision on the worker's thread. | builder's call (5.11); the statistics line proves it |
| 14 | What the fans show from power-on until sign-in. | the owner's eyes at a restart; changes only a sentence in 10.3 |
| 15 | The session-end hand-back has never run on a real PC, for either device. | **owner decides** whether a sign-out joins the hardware check; what a shut-down without it leaves: Q6 |
| 16 | A hand-back that fails twice after its reset may leave the box with nothing stored. | 5.8's "whole or not at all" and second try; gate HBd if the owner has it run, else the guide says the fans may be dark until DeadWare takes them again |
| 17 | What a hand-back does while the lights are off, and what is sent when another Corsair program appears. | settled. With the lights off the fans stay dark, black is stored: the owner's decision of 2026-11-28 (Q3). It covers every stop and every let-go whose hand-back stores. When another program appears the short form is sent (my call, Q4; gate HBs, with "nothing sent" as the fall-back). Where the two meet, the lights off when another program starts, the short form is sent all the same and stores nothing, so the fans show what the box holds, which may be lit: decided on 2026-11-28 (my call), and the owner is told, in the app (10.2, 10.3) and in the guide (12.5) |
| 18 | A reply's status byte is read as "accepted" from what the gates captured; a status never seen in a gate ends a unit. | the captures (12.1); the log names the status; builder's call |
| 19 | The box holds the scene of its last store, not of this moment (5.7). After a store made with the lights off it holds black, so a killed helper, a box that stopped answering or a short-form let-go can leave the fans dark while the lights are on; after a store made with the lights on, the same events can light them while the lights are off. | accepted (my call, the ruling of 2026-11-28): no second store is made to follow the lights, which also means no flash of the chosen effect in a dark room at a take. The guide and the page's reason line say what the fans show (10.2, 12.5) |

**What blocks the plan:** the design is still a draft for the owner. The plan waits for gates T2, T3 and HB (4.1), and for the owner's answers to Q1 and Q2, asked at the T2 sitting before anything runs, and to Q6, asked at the HB sitting. Q3 is decided by the owner, and Q4, Q5, Q7 and Q8 are settled as my calls (13.1); gate HBs, which Q4 and Q5 rest on, is asked for in the HB sitting, and gate HB itself now has the black step that "Stay dark" rests on, and a picture on the group stored as black (4.1). Q9 to Q11 arise only from a gate's result.

### 13.1 The owner's questions: decided, and still to ask

The numbers are the first draft's, so every "Q" in this document still points to the same question.

**Decided**

- **Q3. The lights off when DeadWare quits, updates or lets go: the fans stay dark.** The owner, 2026-11-28: "Stay dark". The hand-back then stores black; the fans stay dark until DeadWare takes them again; nothing is stored afterwards to put the chosen effect back, so the box holds black until its next store; after a shut-down with the lights off the fans are dark at the next power-on until DeadWare has started. How far it reaches (my call; the owner is told): every stop (Quit, lighting switched off, an update, the switch turned off, the end of the Windows session) and every let-go whose hand-back stores; not a let-go because another program has started (Q4), nor one within a minute of the last store (Q5). Whether the box takes black at all is gate HB's black step. (4.2, 5.7, 5.8, 10.2, 10.3)
- **Q4 (my call). When another program starts and DeadWare lets go of the fans, the box is only told "show your own effect":** two short messages, nothing stored, as DeadWare does with the hub. A stop and switching off always get the full hand-back. It needs gate HBs; if that fails, nothing is sent, the box falls back by itself, and the owner is told. It is sent whatever the lights are (my call, 2026-11-28; the owner is told): with the lights off at such a let-go the fans show what their box last stored, which may be lit. The reason: the short form is there so that DeadWare does not write into a box another program may be using, and when DeadWare stops lighting for iCUE the rest of the desk goes to its own built-in lights as well. (5.8, 6.5, 10.2, 10.3)
- **Q5 (my call; told to the owner on 2026-11-28, no objection so far). Writing the box's memory a few times a day is accepted;** the release note says it in one sentence; and at most one store a minute of any kind, a hand-back's or a take's, is sent, except a stop, switching off, and the take of a take-over the owner started. A let-go inside that minute is sent as the short form (gate HBs, as for Q4); a take that has to store inside it waits until the minute has passed, and the fans show the box's own effect meanwhile. So a program that keeps starting and stopping causes at most one store a minute. The exceptions: a stop and switching off always get the full hand-back, and when the owner turns the switch on, the take stores at once and the click is not refused; each is the owner's own click, or a stop. The minute is counted within one run of the background helper, from the last store sent; a restarted helper counts afresh. (5.7, 5.8, 6.3, 12.5, risk 7)
- **What a take stores (my call, 2026-11-28).** A take that has to store, stores what the lights are doing at that moment: black while they are off, the chosen effect otherwise. Nothing is stored again when the lights come on later. So no chosen effect flashes in a dark room; in exchange, a helper that is killed or a box that stops answering may leave the fans dark although the lights are on, until DeadWare takes them again. (5.7, 6.5, 12.5, risk 19)
- **Q7 (my call; told to the owner). First Light does not play again when the lights come back after lights-off, idle or lock.** One addition (my call, 2026-11-28): a play that fell while the lights were off, for example a wake that ends at the lock screen with "Off when the PC is locked" on, or a start with the lights off, is owed once and comes when the lights first come on. That holds for every way First Light can start in the dark (DeadWare taking the fans, a repeat of "Again and again", the button, choosing the effect): one play is owed however many fell, and choosing another effect drops it. (8.6)
- **Q8 (my call; told to the owner). With three or more desk colours the fans' own effects use the first two;** Slow Drift uses the whole list, and the guide says so. (8.3, 12.5)

**Still to ask**

Each is marked **OPEN (owner)** where it applies. Q1 and Q2 are asked at the still-picture sitting (gate T2), before anything runs; Q6 at the hand-back sitting (gate HB).

**Q1. A short moving test before the build?** The approved still-picture test cannot show a fault that only a changing picture has, and in August nothing moving was ever tried. One more script in the same sitting (about 20 seconds: one light walking along the fans, then the colours swapping) would show it before any building starts. *Choices:* run it in the still-picture sitting, or leave the first moving picture to the frame-rate test, which runs after the build has begun. *Recommended:* run it in the still-picture sitting. The script is written (`nodepro-moving-picture.cs`, gate T2m); the owner is asked at the still-picture sitting. (4.1, T2m)

**Q2. May the approved still-picture script log more?** It would write down every answer of the box in full, not only the first four bytes of the first picture. Nothing about what it sends changes. The change to `nodepro-still-picture.cs` is made and has been checked again; the owner is asked at the still-picture sitting, before the script runs. *Choices:* yes, or keep the script exactly as approved (the test fakes are then partly assumed until a later test). *Recommended:* yes. (4.1, 12.1)

**Q6. One more look in the hand-back sitting?** Start the still-picture test, shut the PC down while it is still sending, switch on, and say what the fans show before you sign in. It shows what a shut-down leaves if DeadWare's hand-back at shut-down, which has never been tried, does not happen. *Recommended:* yes. Asked at the hand-back sitting. (4.2, PO)

Asked only if a test gives that result:

**Q9.** The box takes the stored effect but loses it at power-off, or does not keep it while the PC is on: does "a built-in effect in your desk's colours" still stand, with the fans possibly dark from power-on until DeadWare starts? (4.2, HB)

**Q10.** The picture is only steady when the light count is declared at every take: is it acceptable that the box's memory is then written at every start and wake as well? (4.2, T2b)

**Q11.** Each further hand-back test (HBb, HBc, HBs, HBd) and each follow-up to the still picture (T2r, T2b, T2c) is asked for on its own, with its exact content, when it is reached. (4.2)

## 14. Out of scope

- The nine later effects: Ripple, Two Tides, Fill and Drain, Firework, Spin Cycle, Night Sky, Double Beat, Thermometer and Storm. All work in the mockup; the engine is built so each is one catalogue entry and one function.
- Effects that react to sound (choice 8).
- These effects on the hub's radiator fans (choice 14: "The same effects could come to them later; say if you want that"), and lighting single lights of any device but the front fans and keyboards.
- Lights dark at sleep (the owner's order of 2026-11-28: after fan control).
- Fan control (its own design; next after this step). **Reminder owed to the owner when this step closes: fan control is next, then lights dark at sleep.**
- Plug 2, a second Lighting Node Pro, other Corsair lighting controllers, an editable light map, curing the foreign-OpenRGB race of 6.8.

## Appendix: the owner's fifteen choices (the mockup, approved "as is" on 2026-11-28)

1. The switch is in Settings → Lighting and is off after the update. Switching on asks first. Switching off gives the fans back to OpenRGB. Either way all lights blink once for some seconds.
2. The first version has eight effects: Follow the desk, First Light, Lighthouse, Hearth, Meteor Shower, Scanner, Slow Drift and Gears. Nine come later.
3. First Light is an effect picked from the list. It plays when DeadWare starts, when the PC wakes, and on "Play First Light now"; then the fans settle into the desk's look. It can play again every so many minutes.
4. "Follow the desk" means the same effect, colours and speed as the keyboard and the rest. A Wave travels through the fans light by light.
5. "The desk's colours" are the colours in the Wave's Colours list, whichever effect the desk runs; one colour adds a lighter shade; none means the rainbow.
6. Each fan can have its own colour in the calm effects; effects that paint all three as one picture use the desk's colours.
7. Effects that react to the PC use the processor temperature DeadWare already reads (the Thermometer, later).
8. Not included: effects that react to sound.
9. Brightness and colour correction follow the desk, and lights off means dark.
10. When DeadWare has let go of the fans, they show a simple built-in effect in the desk's colours, if the check shows the box takes it and keeps it; if not, "we talk again".
11. No speed check and no readings.
12. About 25 pictures a second is the aim, to be confirmed.
13. iCUE running, or a Corsair service running, blocks the take-over, as for the hub.
14. The radiator fans on the hub are not part of this step.
15. This is version 0.24.0.

Points that touch these choices (13.1): choice 9, a hand-back while the lights are off: decided by the owner on 2026-11-28, "Stay dark", so black is stored and the fans stay dark until DeadWare takes them again (Q3), while a let-go because another program has started stores nothing and shows what the box holds, with the lights off as well (Q4, my call; the owner is told); choice 3, First Light does not play again after idle or lock, but a play that fell while the lights were off is owed once and comes when they first come on (Q7, my call); choice 5, with a list of three or more colours the fans' own effects use the first two (Q8, my call); choice 10, a stored effect that is not kept: still open, asked only if gate HB shows it (Q9); and, also on choice 10, the box shows what it last stored, which is black if that store was made while the lights were off (my call). None of them changes a choice as approved; each is about a case the mockup did not show.

## Review record

Four reviewers (builder, premise, consistency, owner) raised 40 points on the first draft; 2026-11-28. Each was checked against the sources before anything was changed. One line per change:

1. Header: the status line and the note on marks now explain **OPEN (owner)**; 13.1 holds the questions.
2. 1.4: the memory anti-goal reads "at a hand-back and, when the stored state is in doubt, once at a take; never per picture or on a timer".
3. 2.2: `39` joins the allow-list only through gate HBc, which is its own approval.
4. 2.3: the three differences from August are stated as they really are (the scan's reach and its 5 s age; a declared group before every stream), and no gate's pass is read as proof of a cause.
5. 2.4, 5.1, 5.4, risk 10: "FanControl uses the lock" withdrawn; it is not known, and the first try of T2 answers it.
6. 4 (intro): a changed script is re-checked and shown again; a new paragraph says which programs are quit for a gate, what a "lock already exists" stop means, and that HB is the exception to "start DeadWare again afterwards".
7. 4.1: T3 and HB must pass before the plan is finished, not only before the build; HB's steps are in order, with the look after power-on before DeadWare or a sign-in; HB gains a 5 s picture and a second silence; T7 logs whole locked times and has a part with FanControl running.
8. 4.1, 4.2: new gate T2m (a moving picture), its outcomes written; whether it runs before the build is OPEN (Q1).
9. 4.2 T2: "what a pass covers"; new outcomes for a script that stopped before sending and for one that ended early at a packet (then T2r, own approval); the logging change to the approved script is OPEN (Q2).
10. 4.2 T2b: redefined as the driver's own declaration (the hand-back's five packets with a lit effect, not black), with a second part that shows whether declaring once is enough; "nothing else changes" withdrawn; a declaration at every take is OPEN (Q10).
11. 4.2 T2c: redefined as what it can add (programs the script's own check does not catch); its pass no longer names a cause.
12. 4.2 T3: the dark and the frozen outcomes now cover every "falls back by itself" case, a failed hand-back included.
13. 4.2 HB: the second and third runs are HBb and HBc, each its own approval with exact packets; new outcomes for "kept, lost at power-off" (OPEN, Q9), "not kept while on", slow replies, and the last step; new optional HBd and conditional HBs; new gate PO (OPEN, Q6).
14. 4.2 T7: judged against a lock budget; fringes and flashes read here if T2m was not run; the FanControl part's outcome.
15. 5.4: one limit for every locked unit (150 ms), a 900 ms budget for a whole hand-back, "the rule that protects the hub" with its two tests; "the box alone can never make the hub skip" replaced by that rule.
16. 5.4: the lock arithmetic redone with write, reply and drain; 25 a second is no longer claimed to fit, and gate T7 has a stated budget.
17. 5.5: the drain is described as HidSharp can do it (one read of 1 ms at least) and is counted; accepted status bytes come from the captures, not from "00 by assumption".
18. 5.6: "nothing of an uncommitted picture shows" marked fairly sure with its gate; the picture after an abandoned unit is always sent; what a silent box falls back to follows T3.
19. 5.7: steps renumbered; new rule "a take starts from a known state" (when a take declares the light count, with the chosen effect, using only packets a gate has proven); the black Static declaration is gone.
20. 5.8: the hand-back has two tries inside 900 ms, is sent whole or not at all, and says what a failed one leaves; "written only here" reworded.
21. 5.8: the lights-off case is no longer "my call": OPEN (Q3), with what each answer stores.
22. 5.8, 6.5: what is sent at a let-go for another program is OPEN (Q4), with the three answers; a once-a-minute floor is OPEN (Q5).
23. 5.9: "let go" carries the time allowed.
24. 5.10: the statistics line gains reports discarded and locked time per picture; a line for a reply nobody here asked for; a line saying whether the light count was declared; the "no Corsair program" line says only what the scan can know; hand-back lines for the second try, the short form and "closed without".
25. 6.2 item 4: the fans are held only while no process named iCUE… or Corsair… runs, the rule the T2 script uses; new reason "a Corsair program is running (<its name>)" (also in 10.2, 10.3, 10.6, 6.5).
26. 6.3, 6.7, 6.8, 12.2: one mode change at a time in both directions (`setHubMode`, `readHub`, `setFanMode`); neither stale-detector restart is run or spent while either change runs; "OpenRGB still has the fans" is an interruption.
27. 6.4: the switch-off's wait is bounded by the hand-back's own budget.
28. 6.5: at a stop the hub hands back first, then the fans, inside the one 1.5 s; the conflict row says why the hub still gets the lock; the session-end row points to gate PO.
29. 6.5 last row, 6.6: "usually before the box has fallen back" withdrawn; the real sequence and times (4 s, then OpenRGB's 12 s search); 16 s corrected to the measured 12 s.
30. 6.10: three rows point to the open questions and to the gates that really cover them.
31. 8.3: "the first two of three or more colours" is no longer "my call": OPEN (Q8).
32. 8.3, 8.4, 12.2: First Light's `tgt` uses a fan's own colour where "Follow the desk" would; test added.
33. 8.4: First Light's rim swell, the centre's overshoot and the centre's colour written out from the mockup's script.
34. 8.6: First Light after idle or lock is no longer "my call": OPEN (Q7).
35. 9.2, 10.1, 12.2: the fans' entry in the window's picture is made on every loop turn, with or without OpenRGB; test added.
36. 10.2: the let-go sentence's middle part is said only where it is true (a column per reason; T3's wording for a silent box).
37. 10.2, 10.6: First Light's Colours rows behave as "Follow the desk"'s; noted as an addition to the mockup.
38. 10.3: the wording under the choice gains the lights-off sentence if Q3 is answered "stay dark".
39. 12.1: the plan waits for T2, T3 and HB; what a fixture holds when the script logged only four bytes.
40. 12.2: tests added for the unit limit, the hub's frame beside slow fans, the two tries, "whole or not at all", the declaring take, the captured status table, and the fans-only Corsair rule.
41. 12.4: a standing control rule (the same action with the switch off, then with 0.23.0, before any cure); item 8 is judged with FanControl running.
42. 12.5: the guide names the programs that make DeadWare let go and what a failed hand-back leaves; the release-note sentence on the box's memory is OPEN (Q5).
43. 13: risks 1, 3, 6, 7, 10 and 15 reworded; risks 16 to 18 added; risk 7 is no longer "accepted (my call)"; what blocks the plan restated; new 13.1 with the eleven questions.
44. Appendix: a line lists which approved choices have an open case the mockup did not show.

Not changed, and why:

- "At a stop the fans' worker hands back before the hub's" (builder): the opposite order was taken, because two reviewers showed that a slow fans' hand-back could cost the hub, which is also the pump, its only try for the lock.
- "The Colours rows stay dimmed in First Light, as in the mockup" (builder): the owner reviewer's point was taken instead, since the dimmed rows' line would have said something untrue.
- "Quit FanControl for every gate" (builder): done only if the first try of T2 shows that FanControl makes the lock; that stop sends nothing and answers a question the design needs answered.
- Dropping condition 6 of 6.2 for a re-take after a killed helper (premise, offered as an alternative): not taken; the row now says what really happens.

**Rulings of 2026-11-28.** The owner answered Q3 with "Stay dark". Q4, Q5, Q7 and Q8 are settled as Claude's calls; Q5, Q7 and Q8 were told to the owner. Q1, Q2 and Q6 are still to ask; Q9 to Q11 stay conditional. The numbered lines above are the record of the first revision and keep their wording, also where they say "OPEN". One line per change:

1. Header: the status line says the design is still a draft, what is decided, and what blocks the plan; the owner's decisions are now also in 13.1.
2. 1.1, 1.2, 1.4: with the lights off, a controlled stop leaves the fans dark by the owner's decision; the anti-goal "fans left dark" names that one exception.
3. 4.1: the T2 row says the logging change is made, checked again and asked at the sitting (Q2); the T2m row says the script is written and asked at the sitting (Q1); HBs and PO are asked for in the hand-back sitting.
4. 4.2: gate HBs is needed (Q4 and Q5), and if it fails nothing is sent at those let-goes and the owner is told; gate PO is asked at the hand-back sitting (Q6).
5. 5.7: a take declares after a hand-back that stored black; no longer conditional (Q3).
6. 5.8: with the lights off the hand-back stores Static in black (the owner's decision, Q3); the other answer is kept as not taken.
7. 5.8, 5.10, 6.5: a let-go for another program sends the short form, nothing stored (my call, Q4); "full" and "none" are kept as weighed, "none" as the fall-back if gate HBs fails. Where this meets Q3 (the lights off when another program starts) the fans show the stored effect; named as not yet put to the owner (owner decides).
8. 5.8: writing the memory a few times a day is accepted, and a hand-back that would store is held to at most once a minute (my call, Q5); the floor leaves stops, switching off and a hand-back with the lights off as they are.
9. 6.6: at a start the fans are dark until taken if the last hand-back was made with the lights off.
10. 6.10: the Quit row and the iCUE row say what was decided instead of "OPEN".
11. 8.3: the first two of three or more colours (my call, Q8).
12. 8.6: First Light does not play again after lights-off, idle or lock (my call, Q7).
13. 10.2: the paragraph under the reason table says which rows had the short form, which row says "The fans stay dark." with the lights off, and why the program rows do not.
14. 10.3: both wordings under the choice carry "If the lights were off at that moment, the fans stay dark."
15. 10.6: the four calls of Q4, Q5, Q7 and Q8 are listed.
16. 12.1: the logging change is made and checked again; the owner is asked at the still-picture sitting.
17. 12.2: tests added for black at a dark hand-back, the declaring take after it, the short form, the once-a-minute floor, the first two of five colours, First Light not restarting when the lights come back, and the lights-off texts.
18. 12.4: a Quit with the lights off joins the list of what is not tried on hardware unless the owner adds it.
19. 12.5: the guide says the fans stay dark with the lights off and that the fans' own effects use the first two colours; the release note carries the sentence on the box's memory (my call, Q5).
20. 13: risks 1, 7 and 17 reworded; "What blocks the plan" restated (gates T2, T3 and HB; Q1 and Q2 at the T2 sitting; Q6 at the HB sitting); 13.1 rewritten as "Decided" and "Still to ask".
21. Appendix: the line on the points that touch the approved choices says what is decided and what is still open.

Added by a fresh reader's check of these rulings, the same day:

22. 5.7, 12.2: the take of a take-over declares as well. OpenRGB had the box until then and, with the lights off, had stored black; without this the fans could fall back to black, or the short form show black, with the lights on.
23. 5.7, 12.2: a declaration that is owed stays owed until one is accepted; a wake or a let-go for silence in between does not cancel it.
24. 5.8, 6.5, 12.5: said plainly what "Stay dark" cannot reach: with the lights off, a hand-back that failed or was not sent, and a killed helper, may leave the fans lit once the box falls back by itself.
25. 5.8: "the last store" for the once-a-minute floor counts a declaring take's store as well as a hand-back's.
26. 10.2: "The fans stay dark." follows what the hand-back stored, until DeadWare takes the fans again, not whether the lights are off at this moment; if gate HBs fails, a "lighting has stopped" let-go inside the minute follows gate T3's result too.

**Rulings of 2026-11-28, second round.** The fresh reader's check left four points that needed a ruling, and the controller gave six (A to F). Q1, Q2 and Q6 stay OPEN (owner) as written. The lines of the first round above keep their wording, also where a line here replaces what they say (lines 5, 7, 8, 13 and 17 of that round, and the reason given in line 22 of the fresh reader's). One line per change:

1. Header: the status line names the second round; the Records line names the three test scripts.
2. Ruling A, 5.8, 13.1 Q3: "Stay dark" covers every stop (Quit, lighting switched off, an update, the switch turned off, the session end) and every let-go whose hand-back stores.
3. Ruling A, 5.8, 6.5, 6.10, 13.1 Q4, risk 17, the appendix: at a let-go because another program has started the short form is sent whatever the lights are, and the fans show what the box holds, which may be lit. It is decided and the owner is told; every "owner decides" and "not yet put to the owner" on this case is gone.
4. Ruling A, 10.2, 10.3, 12.5: the texts the owner reads say it: the reason line's middle sentence for the short form with the lights off ("They do so even though the lights are off."), a sentence under the choice in Settings, and a sentence in the guide's list.
5. Ruling B, 5.7: a declaration stores what the scene shows at that moment, Static in black while it is dark and the chosen effect otherwise. The declaring case "after a hand-back that stored black" is removed, and nothing is stored again when the lights come on.
6. Ruling B, 1.4, 5.6, 5.7, 5.8, 6.5 (last row), 6.6, 6.10, risk 19 (new), 13.1, 12.5: the consequences are said plainly: no flash of the chosen effect in a dark room at a take; a killed helper or a box that stopped answering may leave the fans dark although the lights are on, until DeadWare takes them again. Accepted.
7. Ruling B, 10.2: where the box holds black, the short form's rows say "The fans are dark.", and "stopped answering" says "The fans go dark after about N seconds." The take of a take-over still declares, and an owed declaration still stays owed.
8. Ruling C, 5.7, 5.8, 1.4, 6.5, 13.1 Q5: at most one store a minute of any kind, a hand-back's or a declaring take's; a let-go inside the minute is sent in the short form, with the lights off as well (the old exception "a dark hand-back still stores black inside the minute" is gone); a take that must declare inside it waits, with the state line "On. DeadWare takes the front fans in a moment."; a stop and switching off always get the full hand-back.
9. Ruling C, risk 7, 12.5: the bound is described as it is: a program that keeps starting and stopping causes at most one store a minute; outside the bound are a stop, switching off, and the first take of a restarted helper.
10. Ruling C, 5.10, 10.2, 10.3, 10.6: log lines for the wait and for what a store or a short form was; the "in a moment" state covers the wait.
11. Ruling D, 8.6, 6.5 (wake row), 6.10 (sleep row), 13.1 Q7, 10.6, the appendix (choice 3): a First Light whose play fell while the scene was dark is owed once and plays when the scene first becomes lit; otherwise Q7 stands.
12. Ruling E, 4.1, 4.2, risk 3: gate HB gains the black step in the same sitting, after the desk-colour effect has been judged, with its two outcomes (taken: "Stay dark" at a stop is proven; not taken: no second way exists, the owner is told and decides).
13. Ruling E, 4.2, 5.7, 6.5, risk 7: if gate HB shows the stored effect is lost at power-off, a take at a wake declares as well, inside the bound of ruling C.
14. Ruling F, 10.3: the muted text reads "when it hands the fans back".
15. 12.2, 12.4: tests and the hardware list follow rulings A to D (the short form and the store with a dark scene, the waiting take, black at a dark declaration and no second store, First Light owed, the new texts).

Added by a fresh reader's check of the second round, the same day (eight cases walked through every section: what is sent, what the box stores, what the owner sees and is told):

16. Ruling A, 1.1, 1.2, 3: the success sentence, the goal and the summary of way A no longer say that every controlled stop stores an effect, or goes dark with the lights off: when another program makes DeadWare let go, nothing is stored and the fans show what the box holds.
17. Ruling E, 4.2: the black step and the declaring take at a wake are marked as my calls.
18. Ruling C, 5.10: the "closed without a hand-back" line also covers a let-go inside the minute, once gate HBs has ruled the short form out.
19. Rulings B and C, 6.5: the Corsair-program row points to the row above for what the fans show and for the take that follows; the last row says that "the stored effect" is dark fans where the box holds black, and that the new helper's first take declares.
20. Ruling B, 6.6, 8.2: "dark at a start" follows what the box holds, not only the last hand-back; the scene's stored effect serves a declaring take as well.
21. 10.2: a rule for a hand-back that failed at both tries or was not sent. 4.2 (T3) already said the reason line follows gate T3's result there; 10.2 had no case for it.
22. Ruling A, 10.3, 12.5: the sentence on other programs names Corsair programs, since any of them makes DeadWare let go of the fans; the guide's sentence also says "or dark although they are on"; the note under the two wordings marks ruling F as my call.
23. 12.4: the first sitting's log list names the declaration made by the take of a take-over.
24. Ruling C, 12.5, 13.1 Q5: the release note's sentence excepts switching the fans off as well as a stop; Q5 says that a program that keeps starting and stopping causes at most one store a minute.
25. 13: risks 18 and 19 are in order.

Found by that reader and not changed then; both were ruled on in the third round (below):

- 5.6 against 5.7 and 12.2: 5.6 says that after a take whose firmware question, declaration or first picture failed "the next take declares". 5.7 says a take does not declare after a let-go for a box that stopped answering, unless a declaration is still owed, and 12.2 tests it that way. The two differ for a take that owed no declaration, and for one whose declaration was accepted before its first picture failed.
- 10.2: before the first store of a helper run the rows read "The fans show the box's own effect." The box may hold black from the run before (a Quit with the lights off, then a start while iCUE is running), and the fans are then dark while the line says they show an effect.

Written in with these rulings but not ruled on by themselves then; each was ruled on in the third round (below):

- 4.1, 4.2 (HB): the script stores the desk-colour effect once more after the black step, three stores in that run. Without it the look after power-off would be at black and could not tell "kept" from "lost".
- 6.3, 12.2: `setFanMode(driven)` is refused, as "still switching", within a minute of the last store. Otherwise a switch-on straight after a switch-off would wait out the minute with OpenRGB stopped and the desk dark, or run into the take-over's 10 s limit.
- 5.8, risk 7: the minute is counted within one helper run and from the last store sent, accepted or not; a restarted helper counts afresh. Nothing is saved to carry the time across a restart.
- 8.6: "a play that fell while the scene was dark" is read as any restart of First Light's clock (a take, a repeat of "Again and again", the button, choosing the effect), owed once however many fell.
- 10.2: the worker reports what it last stored so the reason line can say "The fans are dark." where the box holds black with the lights on. That case follows from rulings A and B together and neither names it.
- 5.7: a picture on a group stored as black is first seen on the built thing; gate HB streams on the desk-colour group only.

Added by a second fresh reader's check of the second round, the same day (the same eight cases, walked again from the start):

26. Rulings B and D, 5.9: at the wake's end the host posts the scene for after the wait before it tells the worker to resume. 6.5 already reads it that way ("if the scene is dark at that moment", meaning the lock screen); 5.9 counted waking among the reasons for a dark scene, so a declaration at a wake could have stored black with the lights on.
27. Ruling C, 10.2: a stop inside the minute gets the full hand-back, so the reason line's rule for "lighting has stopped" counts it with the full hand-backs, not with the short form.
28. Ruling C, 5.7: while a take waits out the minute after a hand-back that failed, the fans show what that hand-back left, not necessarily the box's own effect.

That reader found no further point that needed a ruling. The eight points in the two lists above were ruled on in the third round.

**Rulings of 2026-11-28, third round.** The controller ruled on all eight points of the two lists above; nothing in this record is left open on them. Q1, Q2 and Q6 stay OPEN (owner) as written. The lines of the earlier rounds keep their wording, also where a line here replaces what they say (the two lists themselves; lines 8 and 9 of the second round on the exceptions to the bound; the list item on the refusal in 6.3 and 12.2; the list item on 5.7 and the picture on a group stored as black). One line per change:

1. 5.6, 5.7, 12.2: after a take whose firmware question, declaration or first picture failed, a declaration that was still owed stays owed; a failed take that owed none leaves none owed, and no extra store follows it. 5.6 no longer says "the next take declares"; a test is added.
2. 10.2, 10.6, 12.2: for a let-go before the first store of a helper run the middle sentence is "The fans show what their box last stored." (in the iCUE row with ", unless iCUE lights them itself"). Nothing is saved across helper runs.
3. 6.3, 12.2, 12.5: switching on within a minute of a store (in practice, of a switch-off) is no longer refused. The take of a take-over the owner started declares at once, exempt from the bound exactly as a stop and switching off are, because it is the owner's own click (my call).
4. 1.4, 4.2 (T2b), 5.7, 5.8, 10.6, risk 7, 13.1 Q5, 12.2, 12.5: the bound now reads everywhere: at most one store a minute of any kind, except a stop, switching off, and the take of a take-over the owner started. Risk 7 says that an owner who clicks the switch off and on causes a store per click.
5. 5.8, risk 7, 13.1 Q5: confirmed as written: the minute is counted within one helper run, from the last store sent, accepted or not (a hand-back's two tries count as one); a restarted helper counts afresh. The release note's sentence (12.5) says "normally never more than once a minute".
6. 4.1, 4.2 (HB): the third store of gate HB (the desk-colour effect stored again after the black step) is confirmed, and the approval text shows the owner every store of the run, with its bytes, before they approve.
7. 8.6, 12.2, 13.1 Q7: the wide reading of "First Light owed" is confirmed: any restart of First Light's clock that falls while the scene is dark (a take, a repeat of "Again and again", the button, choosing the effect) is owed once, however many fell, and is dropped when another effect is chosen.
8. 4.1, 4.2 (HB), "Why HB's order matters", 13: gate HB gains a picture streamed for 5 s straight after the black step, before the desk-colour effect is stored again (the five stream packets of T2's picture). Steady: the declaration in the dark of 5.7 is shown by a gate. Not steady: the design comes back to the controller before the plan is finished. The HB row lists the run's steps in order: hand-back with the desk-colour effect, look; 5 s picture, silence, count; black step, look; 5 s picture, look; desk-colour effect stored again; shut down without starting DeadWare; power on; look before sign-in.
9. 5.7: the sentence that a picture on a group stored as black is first seen on the built thing is gone; gate HB shows it.
10. 4.1 (T3 row), 4.2, 5.7, 6.5, 6.10, risk 2: since the first picture and its silence are no longer the last thing gate HB does, "HB's last step" now reads "the silence after its first picture" (or names the step) in each place.
11. 5.9, 10.2, 12.2: confirmed as written: the worker reports with each let-go what it last stored in this helper run (the chosen effect, black, or nothing yet), so the reason line can say "The fans are dark." where the box holds black. 5.9 now names it as part of the snapshot.
12. Header: the status line names the third round. 6.3: the remark that the refusal had not been ruled on is gone with the refusal.

**Rulings of 2026-12-04: gate HB skipped.** On 2026-12-04 the owner chose to skip the hand-back test and keep working, in the owner's words: "Let's skip the test and keep working". Gates HB, HBb, HBc, HBs, HBd and PO are not run, and Q6 and Q9 are not asked. The rulings below are the controller's (my calls); they pick, for each thing HB was to settle, the reading that sends least that no gate has shown, and they say where the built thing is first checked. They win over any earlier line of this document.

1. **What was measured instead.** Every reply the real box gave in T1, T2 and T2m (to `38 00 02`, each `32` plane, `33 FF` and the keep-alive) was 17 bytes, all zero, within 1 to 17 ms. T3: with nobody sending, the box went back to its stored effect by itself after 10 to 30 s. The chain order is measured: lights 0 to 15 are the bottom fan, 16 to 31 the middle, 32 to 47 the top (7.3's default positions are right).
2. **The hand-back's replies are assumed.** The fake transport answers `37 00`, `34 00`, `38 00 01`, `35 …` and the `33 FF` after a store with 17 zero bytes, as every reply the box has given so far; each such fixture is marked "assumed, not captured" in the test code. The table of accepted status bytes (5.5) holds `00` for every kind of packet. Any other status still ends the unit at once and the log names the packet and the byte (5.10), so a wrong assumption shows in the log at the hardware check, not as a silent fault.
3. **The five packets' reply times are assumed to be within the limits of 5.4** (50 ms a reply, 150 ms a unit). The log's hand-back line records each try's locked time, so the hardware check measures them.
4. **Byte 8 is `00`** (what OpenRGB 1.0rc3 sends). `39` stays off the allow-list.
5. **The stored effect is treated as lost at power-off** (the cautious one of HB's outcomes; in August the fans were dark after a power cut). So a take at a wake declares as well (ruling E of 2026-11-28, now always on), inside the bound of one store a minute (5.8). 10.3 uses its second wording ("from power-on until DeadWare starts the fans may be dark").
6. **No short form.** Without HBs the two-packet short form is unproven, so the fall-back of 5.8 is used from the start: at a let-go for another program, and at a let-go within a minute of the last store, the worker closes the port and sends nothing, and the box falls back to what it last stored by itself, which T3 showed takes 10 to 30 s. Stops and switching off still get the full hand-back. The guide and the reason lines (10.2) say "within about half a minute" where they would have said "at once" for those let-goes. `NodeCore`'s table of which reasons get which hand-back keeps the short form's row, set to "none", so a later gate can turn it on with one change.
7. **"Stay dark" stands as decided** (Q3): a stop with the lights off stores Static in black. Whether the box takes black is first seen at the hardware check (below).
8. **The hardware check of the built thing (12.4) is now the first time DeadWare writes the box's memory.** Its first sitting gains three items, each approved on its own like the rest: (a) after the Quit of item 4, the owner watches the fans for 40 s: they keep the stored effect with nobody talking to the box; (b) a Quit with the lights off: the fans go dark at once and stay dark for 40 s (moved up from "not tried"); (c) optional, the owner's call at the time: a full shut-down after a Quit with the lights on, and a look before signing in. The record of the check says which of these the owner skipped. If (a) or (b) fails, the build's fix goes back through the design before release.
9. **The "What has been tried on a real PC" paragraphs** (12.5) say plainly that the hand-back was not tried with a test program before the build, at the owner's word, and list what the hardware check then showed.
10. Risks 3, 16 and 18 are now settled by the hardware check, not by a gate; risk 7's "one more store per wake" applies (ruling 5).
