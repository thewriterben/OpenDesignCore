# Printer fit gauge (`printer-fit-gauge/0.1`): print it, read it, fill one fit entry

One print, in one stated orientation, gives the numbers for **one entry** of the `fit` block in OpenBuildCore's machine record version 1 (its ADR-0011, `schema/machine.v1.schema.json`): `outer_offset`, `inner_offset`, and a `clearance` for `press`, `snug`, `sliding` and `loose`. The design and its reasons are ADR-0026 in [`DECISIONS.md`](../../DECISIONS.md).

**Status, 2026-12-15: no gauge has been printed or read.** The model, its sizes and the arithmetic below are tested. The procedure is reasoned from the model, and the four grade tests in step 3 are this document's own wording, because OpenBuildCore's record names the grades and does not say what tells one from the next. The first real reading should be expected to change this page.

## What you need

- **The real parts the fit is for**, each measured with a caliper: a cylinder (a screw, a pin, a rod), a plate edge (a board, a plug's flat) and, for a flat gauge only, a hole (a mounting hole, a nut, a bearing). The gauge is drawn around those measurements. There is no default set.
- **A caliper**, for the two offsets. Without one the clearances can still be read, the inner offset only as a range (step 4), and the outer offset not at all.
- **A machine whose axis calibration has been verified.** The gauge cannot tell an offset from a scale error.
- The material, nozzle diameter and layer height the print will use. Together with the orientation they are the entry's key; a reading answers for that key only.

## 1. Run the model

The model has no CLI verb, for the reason `webcam-stand/0.1` has none: a verb here fills its options from a default set, and this model must not have one. It runs over MCP as `run_printer_fit_gauge`. Every argument is required; `null` is the way to say "no peg ladder" or "no foot".

```json
{
  "orientation": "xy",
  "probePinDiameterMm": 6.0,
  "probePlateThicknessMm": 3.0,
  "probeHoleDiameterMm": 8.0,
  "pegHeightMm": 4.0,
  "measuredFrom": "EXAMPLE VALUES. Not real parts; measured on nothing.",
  "clearanceStartMm": -0.1,
  "clearanceStepMm": 0.1,
  "rungCount": 4,
  "plateThicknessMm": 3.0,
  "wallMm": 3.0,
  "notchDepthMm": 6.0,
  "tallyDotMm": 2.0,
  "referenceWidthMm": 10.0,
  "footDepthMm": null,
  "footHeightMm": null,
  "voxelMm": 0.2
}
```

These are the test suite's stated values and describe nothing that exists. Replace every one.

| Input | What it is | Where the number comes from |
|---|---|---|
| `orientation` | `xy`, `xz` or `yz`: the plane the fitted cross-sections are printed in, and the entry's key | which entry is being filled. `xy` prints the plate flat. `xz` and `yz` stand it on its bottom edge on a foot |
| `probePinDiameterMm` | diameter of the real cylinder | a caliper on the part |
| `probePlateThicknessMm` | thickness of the real plate edge | a caliper on the part |
| `probeHoleDiameterMm`, `pegHeightMm` | diameter of the real hole, and how tall each peg stands. Both or neither. Refused in `xz` and `yz`, where a peg would be an unsupported horizontal cylinder | a caliper on the part; a peg no taller than the real hole is deep |
| `measuredFrom` | which parts, measured with what, on what date | words. A blank is refused. It is recorded as given and nothing checks it |
| `clearanceStartMm`, `clearanceStepMm`, `rungCount` | the schedule: column `n` stands for `start + n * step` per side; 2 to 9 columns | a choice. A negative start gives interference columns, which a press reading needs. No gauge has been read, so no schedule is known to suit any printer: `TODO(source)` |
| `plateThicknessMm` | the plate's thickness, so the depth of every hole and notch | a choice; the depth of the joint the fit is for is the natural one. No measured guidance: `TODO(source)` |
| `wallMm` | material between features and at the edges | a choice. Too thin a wall bends when a part is pushed in and the column reads loose. No measured figure: `TODO(source)` |
| `notchDepthMm` | how far a plate edge enters a notch | a choice, deep enough to feel the grip |
| `tallyDotMm` | diameter of the dots that number the columns | 2.0 mm dots were read on a print of `lens-fit-gauge/0.1` (ADR-0026, point 3). Smaller is untested |
| `referenceWidthMm` | drawn width of the window and of the tongue | small on purpose: a 0.1 % scale error moves a 10 mm reading by 0.01 mm (ADR-0026, point 4). It has to admit the caliper's inside jaws |
| `footDepthMm`, `footHeightMm` | the foot an upright gauge stands on. Both for `xz` and `yz`, neither for `xy` | a choice. Whether the gauge stays standing while it prints is **not checked** |
| `voxelMm` | voxel size, always explicit | no coarser than the floor, `min(2 * clearanceStepMm, smallest feature / 8)`; a coarser one is refused with the floor in the message |

**Expected output:** an STL in the artifact store, a provenance sidecar beside it, and a ledger row. The sidecar's `derived.columns` lists, for every column, its `tally_dots`, `clearance_mm`, `hole_diameter_mm`, `notch_width_mm` and `peg_diameter_mm`. That table is what turns a reading into a number, so keep the run id with the print.

**Voxel size, time and size**, measured for the example values above (a 68.0 x 48.6 x 7.0 mm gauge), Windows x64, 2026-12-15: at the 0.2 mm floor, 0.8 s and a 17.4 MB STL; at 0.1 mm, 3.4 s and 68.9 MB. At its floor every hole, notch and peg of the mesh was within 0.0033 mm of its drawn size (ADR-0026, point 7), so a finer voxel buys a larger file and nothing a printer can show.

## 2. Print it

Slice and print it as the parts it stands for will be printed: the same material, nozzle, layer height, and the orientation the run was given, with no scaling and no hole or contour compensation that those parts will not also get. The model knows nothing of the slicer's settings. Write down the profile.

- `xy`: flat, the pegs pointing up.
- `xz`, `yz`: on the foot, notches opening upward. Do not lay it down to make it easier to print: the entry's key would then be wrong.

## 3. Read the clearances

**Find the column.** Column `n` carries `n + 1` dots in rows of three, so one dot is the tightest column. Count the dots; do not count columns from an edge.

**Try each real part in its ladder**, starting at the loose end and working toward the tight end, each column once. A column a part has been forced through is no longer the size it was printed. On a flat gauge, enter holes and notches from the top face: the first layers narrow the bottom of a hole. Both of those are reasoned, not measured.

| Ladder | Try | In |
|---|---|---|
| hole | the real cylinder | each round hole |
| notch | the real plate edge | each notch in the top edge |
| peg | the real hole | each peg (flat gauge only) |

**Grade each column** by the first of these that is true:

| Grade | Test |
|---|---|
| `loose` | the part drops in under its own weight and can be seen to rock or rattle |
| `sliding` | the part moves in and out under its own weight or a fingertip, with no rock that can be felt |
| `snug` | the part goes in by hand with a light push, stays in when the gauge is turned over, and pulls out by hand |
| `press` | the part goes fully home only with firm force or a tool, and does not come out when the gauge is shaken. The plate must not crack |
| none | the part does not go in, or the plate cracks |

**Write down**, for each ladder and each grade, the dot count of the **tightest** column that gave that grade. A grade no column gave is left blank; it becomes `null` in the entry, and the schedule wants moving for the next print.

## 4. Read the offsets

At the end of the plate are a square window and, on the top edge above it, a square tongue, both drawn `referenceWidthMm` wide.

- **Window (inner):** the caliper's inside jaws across the window, once along the plate's length and once along its height. Write both down.
- **Tongue (outer):** the caliper's outside jaws across the tongue along the plate's length, clear of the first layers on a flat gauge.

With no caliper, a rigid part of known diameter brackets the inner offset: write down the tightest hole it enters. Step 5 has the arithmetic. It is coarser than a caliper, and `how_measured` must say which was used.

## 5. Readings to fields

Every field is a `fit_measurement`: `value_mm`, `how_measured`, `measured_on`, `valid_until`. The gauge gives `value_mm` and the facts for `how_measured`; the dates are the reader's, under OpenBuildCore's rules.

| Field | Reading | `value_mm` |
|---|---|---|
| `clearance.press`, `.snug`, `.sliding`, `.loose` | dot count `d` of the tightest column of **one named ladder** that gave the grade | `clearance_start + (d - 1) * clearance_step`, which is that column's `clearance_mm` in the sidecar |
| `inner_offset` | caliper across the window along the plate's length, `m_u`, and along its height, `m_v` | `(m_u + m_v) / 2 - reference_width` |
| `outer_offset` | caliper across the tongue, `m_out` | `m_out - reference_width` |
| `inner_offset`, no caliper | a part of diameter `D` enters hole `n` and not hole `n - 1` | `D - probe_pin_diameter - (2 c_n - clearance_step)`, give or take `clearance_step` |

A worked example with **made-up readings**, on the example run above (`start` -0.1, `step` 0.1): the real 6.00 mm pin is `snug` in the two-dot hole and `sliding` in the three-dot hole, so `clearance.snug` is `-0.1 + 1 * 0.1 = 0.0` and `clearance.sliding` is `0.1`. The window reads 9.86 mm along the plate's length and 9.82 mm along its height, so `inner_offset` is `(9.86 + 9.82) / 2 - 10.0 = -0.16`. The tongue reads 10.06 mm, so `outer_offset` is `+0.06`.

Three things the record has no room for, and what to do about each:

- **One value per grade, three ladders.** The hole, notch and peg ladders can each give a different clearance for the same grade. Fill the entry from the ladder that matches the joint about to be designed, name that ladder and the part in `how_measured`, and keep the sheet.
- **One `inner_offset`, two directions.** The window is read twice. The mean of the two readings gives `value_mm`, and both readings go in `how_measured`. In `xz` and `yz` the two differ in kind: one lies along the layers and one across them, under a bridge. The mean hides which is the tight one, so for a part that must enter an upright hole, look at the two readings and not only the field.
- **Probe size.** A clearance read on a 6 mm pin is not known to hold for a 2 mm one. `how_measured` says which part it was.

A `how_measured` that can be worked back, for example: `printer-fit-gauge/0.1 run 123, hole ladder, column of 2 dots, a 6.00 mm steel pin (caliper), snug by examples/printer-fit-gauge/README.md`.

And for an offset: `printer-fit-gauge/0.1 run 123, window drawn 10.00 mm, caliper 9.86 mm along the plate's length and 9.82 mm along its height, mean taken`.

## 6. A model that reads the entry

One model reads a clearance back from the record: `webcam-stand/0.1` (ADR-0027). Instead of `gripClearanceMm`, give `run_webcam_stand` the entry's name and the day:

```json
{
  "fitMachinesPath": "registry/machines.json",
  "fitMachineId": "your-machine-id",
  "fitMaterial": "pla",
  "fitNozzleDiameterMm": 0.4,
  "fitLayerHeightMm": 0.2,
  "fitOrientation": "xz",
  "fitGrade": "snug",
  "fitAsOf": "2026-12-16"
}
```

The path is relative to the server's working root. The orientation is the plane the notch is printed in: `xz` for a stand standing on its base, `xy` for one laid on its back. The run refuses when the record has no such entry, when the grade is null, when the entry is for another orientation, and when `fitAsOf` is after `valid_until`. It does not fall back to a typed number or to a nearby entry. The answer and the sidecar carry `how_measured`; read it, because the record does not say which ladder the number came from, and the stand's joint is a notch.

Nothing has been run this way against a real record: no machine record holds a measured fit entry yet.

## What the gauge does not give

Scale and skew (they are `axis_calibration`'s); shrinkage as a property of a material; a round outer feature in `xz` or `yz`; a fit between two printed parts, whose gap differs by both offsets; and any carry-over to another material, nozzle, layer height, orientation or feature size. ADR-0026 has the full list.
