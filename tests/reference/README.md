# Reference cases

Cases with answers we didn't compute ourselves. This is the only thing standing between the project and confidently wrong numbers.

Two kinds:

1. **Analytic** — a closed-form solution exists. Sphere and torus volume at known voxel sizes, thick-walled cylinder stress, cantilever tip deflection.
2. **Published** — a benchmark from literature or a standards body, cited exactly.

## Each case records

- The source, cited precisely enough to find it again
- Inputs, with units, and the voxel size
- Expected result, with units
- Tolerance, and *why* that tolerance — discretisation error at that voxel size, floating point, or a stated bound from the source
- What it would mean if this one started failing

## Rules

- Results are only comparable at equal voxel size. Pin it in the test.
- Convergence matters as much as the value: halving the voxel size should move the answer toward the reference at the expected rate. A case that passes at one resolution and diverges as you refine is a failing case.
- A tolerance is never loosened to make a test pass. If the result moved, either the change is wrong or the tolerance was wrong for a reason you can now articulate — write which in the commit.
- Report the measured deviation even when the case passes. A bound never compared against the actual number stays loose forever, and tightening it later should be an informed commit rather than a guess.

## How these run

The files here compile into `OpenDesignCore.Tests` via an explicit `Compile Include` in that project, so `dotnet test OpenDesignCore.sln -c Release` runs them with everything else. Separate directory, one command — the point is the distinction in kind, not a second test runner.

## Cases

### `EnclosureVolumeTest` — voxel volume against exact geometry

**Source:** none needed; the expectation is derived in the test from the model's own parameters. The enclosure tray is a rectangular solid minus a rectangular cavity, so its volume is closed-form:

```
V = (Ex + 2c + 2w)(Ey + 2c + 2w)(w + Ez + c) − (Ex + 2c)(Ey + 2c)(Ez + c)
```

**Inputs:** envelope 18.0 × 25.5 × 3.1 mm, clearance 0.30 mm, wall 2.40 mm, voxel 0.10 mm.

**Expected:** 2543.184 mm³. The difference from the voxel field's reported volume is discretisation error and nothing else — there is no modelling approximation in a box.

**Tolerance and why:** `|V_voxel − V_exact| ≤ A · voxel_size`, one voxel of material spread over the analytic surface area `A`. A signed-distance field places the interface inside a band around the true surface, and being wrong by a full voxel everywhere is the worst that band permits. It scales with two declared inputs, so it is not an epsilon. This is a **ceiling**, not a claim about how accurate PicoGK is.

**Measured:** 0.162 % (4.130 mm³ against a bound of 237.996 mm³), on Windows x64, 2026-08-21. Far below the ceiling, as expected. Tighten the bound once several CI runs have reported the figure — never to whatever one run produced.

**If it starts failing:** the geometry composition or the volume measurement changed, not the discretisation. A box's exact volume does not drift.

### `CameraMountVolumeTest` — voxel volume against exact geometry, at two resolutions

**Source:** none needed; derived in the test from the model's own parameters. The mount is a base slab plus two uprights, each with a slot cut into it — five boxes, two cavities — so:

```
V = baseX·baseY·bt  +  2·(ux·uy·uz)  −  2·(sx·sy·gh)
```

Each slot lies wholly inside its upright, so it subtracts once with no intersection term.

**Inputs:** the measured `CameraMountParams.ODefault()` — board 27.90 × 68.25 × 1.25 mm, wall 2.40, slot clearance 0.20, grip 3.00 × 40.00, base 4.00 thick reaching 32.00 front / 13.00 back, seat lift 3.00. Voxel 0.30 mm, and 0.15 mm for the convergence case.

**Expected:** 8641.920 mm³, over a derived surface area of 6188.4 mm².

**Tolerance and why:** `|V_voxel − V_exact| ≤ A · voxel_size`, the same one-voxel-band argument as `EnclosureVolumeTest`. The area term matters more here than there, and it is derived rather than estimated because **the slots contribute less area than they appear to**: a slot removes its opening from the upright's inboard face and its mouth from the upright's top, and adds its far wall, its floor and its two side walls — the first two pairs cancel term for term, so each slot's net contribution is exactly its two side walls. A closed form that missed that cancellation would produce a plausible number. It was checked twice, by hand and in code, and both give 6188.4 mm².

**Measured:** 0.240 % (20.723 mm³ against a bound of 1856.520 mm³ — 1.12 % of the ceiling), Windows x64, 2026-09-25.

**Convergence:** this case does what `EnclosureVolumeTest` does not — it runs at 0.30 and 0.15 mm and asserts the finer error is smaller. Measured: 20.723 mm³ → 2.166 mm³.

**The ratio of 9.57 is not a convergence rate and must not be read as one.** The error changes *sign* between the two resolutions: the coarse field under-reports (8621.197 against 8641.920) and the fine field over-reports (8644.086). Two errors of opposite sign are not the same quantity, so their ratio measures a crossing rather than an order of accuracy. The assertion is therefore only on direction — the weakest defensible form of the rule on this page — and it stays that way until enough runs exist to say something about rate honestly. Tightening it to a rate on the strength of this one figure is exactly what rule 4 above forbids.

**If it starts failing:** on the volume case, the geometry composition or the volume measurement changed — five boxes have an exact volume and it does not drift. On the convergence case, refining made the answer worse, which means the error is no longer dominated by surface discretisation and something resolution-dependent is wrong in the composition.

**Gap against the convergence rule above:** this case pins one resolution and does not yet check that halving the voxel size moves the answer toward the reference at the expected rate. That is a real omission measured against the rules on this page, not a design choice. It is not written yet because an unrun convergence assertion fails identically for a genuine bug and for an error already down at float noise, and telling those apart needs the measured figures this directory has only just started producing.

### `WebcamStandVolumeTest` — voxel volume against exact geometry, at two resolutions

**Source:** none needed; derived in the test from the model's own parameters. `webcam-stand/0.1` is a base plate, a mast, and two cheeks left either side of the notch in the mast's top. The model cuts it from its bounding box; the test adds the solids up, so the two share no arithmetic:

```
V = baseW·baseY·bt  +  mastW·rt·(rh − bt)  +  2·(cw·rt·ch)

baseY = base_front + rail_thickness + base_back
mastW = clip_width + 2·grip_clearance + 2·cheek_width
```

**Inputs:** stated test values, not a webcam. The model keeps no default set, because its clip figures are measurements of one real webcam, and a volume check needs numbers, not a webcam. Clip 30.00 wide, grip 2.00 to 20.00, front lip 10.00; clearance 0.50 each side; rail 8.00 thick with its top at 30.00; cheeks 4.00 wide and 6.00 high; base 4.00 thick, 50.00 wide, reaching 12.00 front and 20.00 back. Voxel 0.25 mm, and 0.50 mm for the second resolution.

**Expected:** 16496.000 mm³ (8000 + 8112 + 2 × 192), over a derived surface area of 7452.0 mm² (4000 + 720 + 2444 + 192 + 96). A test asserts the closed forms give exactly these two figures, so the worked sums here cannot part from the code unnoticed.

**Tolerance and why:** `|V_voxel − V_exact| ≤ A · voxel_size`, the same one-voxel-band argument as `EnclosureVolumeTest`. The area is derived face by face. One cancellation is worth knowing: the mast hides a mast-sized patch of the base's top, and the notch floor plus the two cheek tops are a mast-sized patch facing up again, so neither appears in the sum.

**Measured:** 0.197 % at 0.25 mm (32.557 mm³ against a bound of 1863.000 mm³, 1.75 % of the ceiling) and 0.460 % at 0.50 mm (75.910 mm³ against 3726.000 mm³), Windows x64, 2026-12-13. Both fields under-report.

**Convergence:** both resolutions are asserted to sit inside their bound. The ratio of the two errors, 2.33 for a halved voxel, is reported and not asserted. It is one figure from one run, and `CameraMountVolumeTest` records what happened when a direction rule was asserted on the strength of one.

**If it starts failing:** the geometry composition or the volume measurement changed. Boxes have an exact volume and it does not drift. If only the 0.50 mm case is refused before it measures anything, the model's resolution floor moved below 0.50 mm for these inputs, and the case wants a finer pair, not a looser bound.

### `ScanBenchVolumeTest` — four parts' voxel volumes against exact geometry, at two resolutions

**Source:** none needed; derived in the test from each model's own parameters. The scan bench's four printed parts are boxes with round holes, so each has an exact volume. The models cut a bounding solid; the test adds solids up and takes each hole off as a cylinder, in doubles, and calls none of the models' derived figures (hole diameters, outer sizes), so the two share no arithmetic:

```
hole = screw + 2·clearance, for every hole below

washer        V = π/4 · (outer² − hole²) · thickness
foot          V = (W+t)²·sole + t·(W+t)·h + W·t·h − 2·t·(slot·travel + π·slot²/4)
camera plate  V = (W + reach + margin)·L·T + ribW·L·ribH − π/4·(2·frameHole² + tripodHole²)·T
Pi plate      V = (bw+2f)·(bl+2f)·ft + bw·bl·bd − (ft+bd)·(π/4·(2·frameHole² + 4·standoffHole²) + slotW·slotL)
```

**Inputs:** stated test values, not a camera, a board or a printer's fit. The models keep no default set, because the camera's and the board's figures are measurements and the clearance belongs to a fit record. Every hole clearance is 0.50, which is what puts all four resolution floors at 0.50 mm. Washer: 20.00 across, 2.00 thick, for a 5.00 screw. Foot: 20.00 profile, walls 4.00 thick and 24.00 high, sole 3.00, a 5.00 screw whose axis is 8.00 above the sole at its lowest and travels 6.00. Camera plate: 20.00 profile, 40.00 long, 4.00 thick, 5.00 frame screws 20.00 apart, a 6.00 tripod screw with a 12.00 head 10.00 past the profile's edge, 10.00 of arm beyond it, a rib along the extrusion 5.00 beyond the screw, 3.00 wide and 3.00 high. Pi plate: 20.00 profile, 5.00 frame screws 40.00 apart, body 70.00 by 60.00 by 5.00, flange 6.00 wide and 2.00 thick, board holes 50.00 by 44.00 offset (2.00, −3.00) for 3.00 screws, a cable slot 6.00 by 20.00 centred at (20.00, 0.00). Voxel 0.50 mm and 0.25 mm.

**Expected:**

| Part | Volume, mm³ | | Surface area, mm² | |
| --- | --- | --- | --- | --- |
| washer | 182π | 571.770 | 234π | 735.133 |
| foot | 5664 − 72π | 5437.805 | 3696 + 12π | 3733.699 |
| camera plate | 6760 − 121π | 6379.867 | 4098 + 15.5π | 4146.695 |
| Pi plate | 31968 − 238π | 31220.301 | 13848 + 128π | 14250.124 |

A test asserts the closed forms give exactly these figures, so the worked sums in the test's comments cannot part from the code unnoticed.

**Tolerance and why:** `|V_voxel − V_exact| ≤ A · voxel_size`, the same one-voxel-band argument as `EnclosureVolumeTest`. Each area is derived face by face in the test's comments. A hole takes its outline off both faces it opens and adds its own wall; the camera plate's rib adds only its sides, because its top stands in for the patch of plate it covers.

**Measured:** Windows x64, 2026-12-14. Every field under-reports.

| Part | Error at 0.50 mm | of its bound | Error at 0.25 mm | of its bound | Error ratio |
| --- | --- | --- | --- | --- | --- |
| washer | 8.379 mm³ (1.465 %) | 2.28 % | 3.134 mm³ (0.548 %) | 1.71 % | 2.67 |
| foot | 33.046 mm³ (0.608 %) | 1.77 % | 18.214 mm³ (0.335 %) | 1.95 % | 1.81 |
| camera plate | 37.822 mm³ (0.593 %) | 1.82 % | 19.408 mm³ (0.304 %) | 1.87 % | 1.95 |
| Pi plate | 206.123 mm³ (0.660 %) | 2.89 % | 104.645 mm³ (0.335 %) | 2.94 % | 1.97 |

**Convergence:** both resolutions are asserted to sit inside their bound, for every part. The error ratios are reported and not asserted, for the reason `CameraMountVolumeTest` records.

**What this does not check:** that a hole is where a camera or a board needs it. A volume is the same wherever a hole sits. Hole positions are measured in `ScanBenchTests` by running a pin of the screw's size through each one, and what the camera and the board really measure is an input the test values do not stand for.

**If it starts failing:** the geometry composition or the volume measurement changed. If the 0.50 mm case is refused before it measures anything, a model's resolution floor moved below 0.50 mm for these inputs, and the case wants a finer pair, not a looser bound.

### `PrinterFitGaugeVolumeTest` — voxel volume against exact geometry, flat and upright, at two resolutions

**Source:** none needed; derived in the test from the model's own parameters. `printer-fit-gauge/0.1` is a plate with round holes, rectangular notches and round tally dots cut through it, round pegs standing on it when it lies flat, and a foot under it when it stands. The test works the layout out again in doubles (column width, plate length and height) and calls none of the model's derived figures, so the two share no arithmetic:

```
V = U·V·T  −  Σ π/4·hole_n²·T  −  Σ notch_n·depth·T  −  dots·π/4·dot²·T
    +  Σ π/4·peg_n²·peg_height            (flat only)
    +  U·foot_height·(foot_depth − T)      (upright only)

c_n = start + n·step;  hole_n = pin + 2·c_n;  notch_n = plate edge + 2·c_n;  peg_n = probe hole − 2·c_n
dots = 1 + 2 + … + rungs
```

The reference tongue adds `reference²·T` above the plate and the reference window takes the same away inside it, so neither appears.

**Inputs:** stated test values, not real parts. The model keeps no default set, because its probe sizes are measurements of the parts a fit is for. Pin 6.00, plate edge 3.00, probe hole 8.00 with pegs 4.00 tall (flat only); clearance from −0.10 in steps of 0.10, four columns; plate 3.00 thick, walls 3.00, notches 6.00 deep, tally dots 2.00, reference width 10.00; foot 12.00 deep and 2.00 high (upright only). That gives a plate 68.00 long and 38.60 high flat, 29.40 high upright. Voxel 0.2 mm, the model's floor for these inputs, and 0.1 mm.

**Expected:** flat, 7990.681 mm³ (7874.4 − 351.167 − 223.2 − 94.248 + 784.896) over a derived surface area of 6583.014 mm². Upright (`xz`), 6552.985 mm³ (5997.6 − 351.167 − 223.2 − 94.248 + 1224) over 6139.517 mm². A test asserts the closed forms give these figures and the plate sizes above, so the worked sums here cannot part from the code unnoticed.

**Tolerance and why:** `|V_voxel − V_exact| ≤ A · voxel_size`, the same one-voxel-band argument as `EnclosureVolumeTest`. The area is derived face by face, with three cancellations: the window's two openings against the tongue's two faces, a peg's footprint against its top, and the strip of plate face the foot hides against the foot's own two long faces.

**Measured:** flat, 0.400 % at 0.2 mm (31.953 mm³ against a bound of 1316.603 mm³, 2.4 % of the ceiling) and 0.223 % at 0.1 mm (17.844 mm³ against 658.301 mm³). Upright, 0.394 % at 0.2 mm (25.826 mm³ against 1227.903 mm³) and 0.237 % at 0.1 mm (15.530 mm³ against 613.952 mm³). Windows x64, 2026-12-15. All four fields under-report.

**Convergence:** both resolutions are asserted to sit inside their bound. The ratios of the two errors, 1.79 flat and 1.66 upright for a halved voxel, are reported and not asserted, for the reason `CameraMountVolumeTest` records.

**What this does not check:** anything small. The ceiling at 0.1 mm is about 660 mm³ and one tally dot is 9.4 mm³, so a gauge with a dot missing, or every hole a step too large, passes here. This case catches a missing ladder, a missing foot, a plate laid out to the wrong size. The sizes that make the gauge a gauge are measured elsewhere: `PrinterFitGaugeTests` reads every hole, notch and peg off the mesh at the floor (worst departure 0.0033 mm against a 0.1 mm step) and probes every tally dot. And nothing here says the gauge prints: no gauge has been printed.

**If it starts failing:** the geometry composition or the volume measurement changed. If the 0.2 mm case is refused before it measures anything, the model's resolution floor moved below 0.2 mm for these inputs, and the case wants a finer pair, not a looser bound.

### `ModulePlateVolumeTest` — voxel volume against exact geometry, at two resolutions

**Source:** none needed; derived in the test from the model's parameters and the board's figures. `module-plate/0.1` is a plate with round posts standing on it and a round bore through each post and the plate, so it has an exact volume while no two posts touch and every post stands wholly on the plate; the test checks both from its inputs before using the sums. The model unions posts onto a box and cuts beams through them; the test adds the solids up and takes the bores off as cylinders, in doubles, and calls none of the model's derived figures (bore diameter, outer sizes, post centres):

```
R = post/2,  r = (screw + 2·clearance)/2,  n posts,  outline X by Y,  margin m

V = (X+2m)·(Y+2m)·t + n·π·R²·h − n·π·r²·(t + h)
A = 2·(X+2m)·(Y+2m) + 2·(X+Y+4m)·t + n·2π·(R·h + r·(t + h) − r²)
```

**Inputs:** stated test values, not a registry record, a screw or a printer's fit. The board: 30.00 by 20.00, holes at (3.00, 3.00) and (27.00, 3.00) with 3.20 drills and at (3.00, 17.00) with a 3.50 drill. The plate: 3.00 thick, margin 2.00, posts 8.00 across and 5.00 high, a 3.00 screw with 0.50 clearance, so the bore is 4.00, the wall 2.00 and the resolution floor 0.50 mm. Voxel 0.50 mm and 0.25 mm.

**Expected:**

| Part | Volume, mm³ | | Surface area, mm² | |
| --- | --- | --- | --- | --- |
| module plate | 2448 + 144π | 2900.389 | 1980 + 192π | 2583.186 |

A test asserts the closed forms give exactly these figures, so the worked sums in the test's comments cannot part from the code unnoticed.

**Tolerance and why:** `|V_voxel − V_exact| ≤ A · voxel_size`, the same one-voxel-band argument as `EnclosureVolumeTest`. The area is derived face by face in the test's comments: the underside less the bores, the top less the posts' footprints, the plate's edges, each post's wall and top ring, each bore's wall. A thin plate has much surface for its volume, so the bound is loose here: 1291.593 mm³ at 0.50 mm, 44.5 % of the volume. It is a ceiling, not a claim about PicoGK's accuracy.

**Measured:** Windows x64, 2026-12-20. Both fields under-report.

| Part | Error at 0.50 mm | of its bound | Error at 0.25 mm | of its bound | Error ratio |
| --- | --- | --- | --- | --- | --- |
| module plate | 8.236 mm³ (0.284 %) | 0.64 % | 10.593 mm³ (0.365 %) | 1.64 % | 0.78 |

**Convergence:** both resolutions are asserted to sit inside their bound. The error at 0.25 mm is the larger of the two, so the ratio is below 1. It is reported and not asserted, for the reason `CameraMountVolumeTest` records. Which surface the finer field under-reports on is not measured here.

**What this does not check:** where a post stands. A volume is the same wherever a post sits. Post places are measured in `ModulePlateTests`, which probes above the plate at each hole and at the board's empty corner and runs a pin of the screw's size through each bore, and which also runs the SparkFun BME280 record when OpenPartsCore is checked out.

**If it starts failing:** the geometry composition or the volume measurement changed. If the 0.50 mm case is refused before it measures anything, the model's resolution floor moved below 0.50 mm for these inputs, and the case wants a finer pair, not a looser bound.

### `RetroactiveFixtureCheckTest` — the assembly check rejects the two mounts that failed on the bench

**Source:** the bench, not arithmetic. camera-mount/0.1 would not accept the board: its slots met the JST connectors (2026-09-25). camera-mount/0.2 held the board but the USB-C port could not be plugged in (2026-09-26). The part is OpenPartsCore's `features` for `boards/lilygo-t-camera-plus-s3` at V1.0-V1.1, read from LILYGO's STEP (model sha256 `9f8e6d6c...82ab9`). The answer, "rejected, for these features", was given by the physical parts before this check existed.

**Inputs:** v0.1 and v0.2, each frozen test-only as cut (`Historical/CameraMountV01.cs`, a56a7ac; `Historical/CameraMountV02.cs`, 28796e7). v0.3 from `CameraMountParams.ODefault()` through the shipping `CameraMountModel.OPlacement`. Voxel 0.15 mm, tolerance 0.30 mm (two voxels, the least the check accepts).

**Expected:**
- v0.1: contact at CN1 and CN2.
- v0.2: contact at USB1; USB1's access listed as unverified, because no plug length is recorded.
- v0.2: access at USB1 for a probe plug of `2 x tolerance + voxel`, the shortest depth the check can resolve. If that collides, every real plug does.
- Positive control, v0.3 (board hung USB edge up): no violations of any kind, including with USB1, CN1 and CN2 given an access depth greater than the fixture's height plus depth. That depth is the fixture's own size, not a cable figure.
- Freezing v0.2 was checked, not assumed: the historical copy reproduces the violation volumes the shipping model gave before v0.3 replaced it, to the thousandth of a mm³ (USB1 8.051, CN1 5.336, CN2 5.318 at centre, FPC1 face).

**Tolerance and why:** membership, not magnitude. The overlap volumes are reported and are voxel-dependent. The assertion is which features appear.

**The unmeasured values:** the lens axis's position across the board, and, until 2026-09-26, which laminate face the lens stands on. Every case runs at 0 and ±2 mm about the board centre. The historical mounts are also swept over both faces; v0.3 uses the confirmed face. Measured 2026-09-26, the violation lists are identical across all of them. The volumes spread by up to 3.7 % (USB1 contact, 7.828 to 8.115 mm³).

**If it starts failing:** the registry's features changed (the output names the revision, the model hash and the registry commit), or the check stopped seeing geometry. A check that no longer rejects these two would pass the next part that fails the same way.

**Still missing from the list at the top of this page:** sphere and torus volume, thick-walled cylinder stress, cantilever tip deflection. The first two would characterise the kernel's discretisation rather than this repo's composition, which is arguably upstream's to defend — but they are what calibrates the expectation for every case that *is* ours, so the intent recorded here stands.
