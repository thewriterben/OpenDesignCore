# Decisions

Append-only. Newest at the bottom. One entry per choice that would be expensive to reverse.

Don't edit a past entry to reflect a change of mind — write a new one that supersedes it, and note the supersession in both.

---

## ADR-0001 — Build on PicoGK and the LEAP 71 ShapeKernel

**Date:** 2026-08-15
**Status:** accepted

**Context.** OpenDesignCore needs a geometry foundation. Writing one is a multi-year project in itself and is not where this project's contribution lies. LEAP 71 has open-sourced PicoGK (a voxel geometry kernel over OpenVDB) and the ShapeKernel (a shape-construction layer on top of it) under Apache-2.0, and states plainly that both layers have nothing to do with engineering design — they are the foundation engineering code runs on. That is exactly the seam we want.

**Options considered.**
1. Write our own kernel — full control, wrong decade.
2. Build on an existing B-rep kernel (OpenCASCADE) — mature, but fragile booleans and a licence that constrains downstream users.
3. Build on PicoGK + ShapeKernel — robust booleans, permissive licence, an existing community, and an explicit invitation to consume the libraries as submodules.

**Decision.** Option 3. PicoGK and LEAP71_ShapeKernel are consumed as git submodules pinned to release tags, not vendored and not forked. LatticeLibrary and QuasiCrystals are added the same way if and when a model needs them. `thewriterben/leap71ODC` is a fork of `leap71/leap71`, the organisation's landing-page repo — README and images, no kernel code — so it plays no part in the build. A fork is created only if we need to carry a patch upstream, and it would be a fork of PicoGK or ShapeKernel specifically.

**Consequences.** Geometry is solved and we inherit its constraints wholesale (see ADR-0003, ADR-0004). We depend on LEAP 71's release cadence and must pin versions to keep builds reproducible. Upgrading a submodule is a deliberate, tested act, not a background drift. The PicoGK runtime is a separate native install, so the build is no longer "clone and go" — CONTRIBUTING.md must say so.

---

## ADR-0002 — C# on .NET as the implementation language

**Date:** 2026-08-15
**Status:** accepted

**Context.** ADR-0001 commits us to PicoGK. Its runtime is C++; the higher-level PicoGK API and the ShapeKernel are C#. Any consumer either speaks C# or pays an interop tax on every geometry call.

**Options considered.**
1. C# throughout — same language as the kernel API, no boundary.
2. Python or Rust core calling PicoGK over a binding layer — preferred language, but a hand-maintained FFI surface across the hottest path in the system, and the ShapeKernel's abstractions arrive gutted.
3. Two-language split, C# for geometry and something else for the engineering layer — a service boundary in the middle of a tight design loop.

**Decision.** Option 1. OpenDesignCore is a .NET solution written in C#.

**Consequences.** Bindings for other languages become a deliberate later feature at the edge of the system, not an internal seam. The contributor pool shifts toward .NET. Toolchain, CI, and lint config in CONTRIBUTING.md and ci.yml all follow from this, and the minimum .NET version is set by whatever PicoGK's current release requires — pin it and record it.

---

## ADR-0003 — Voxel/SDF geometry with one global resolution

**Date:** 2026-08-15
**Status:** accepted. Supersedes the "tolerance is a parameter, never a constant" invariant as originally written.

**Context.** PicoGK represents geometry as signed-distance voxel fields over OpenVDB. All spatial operations are governed by a single voxel size set once at initialisation, via `Library.Go`. The repository's original invariant — every geometric predicate takes an explicit tolerance, no ambient epsilons — is incompatible with that: in a voxel kernel the resolution is genuinely global and everything downstream inherits it.

**Options considered.**
1. Keep the per-call tolerance rule and thread a tolerance parameter through our own layer anyway — an invariant that lies about the kernel underneath it, which is worse than no invariant.
2. Drop the rule entirely — loses the thing it was protecting, which is that resolution must never be implicit.
3. Restate the rule at the level where it is true.

**Decision.** Option 3. The rule becomes: **voxel size is an explicit input to every model run, never a default buried in code, and it is recorded in the provenance of every artifact.** No OpenDesignCore function invents or silently changes the resolution. Where a model has a minimum resolution below which its result is meaningless, it declares that and fails loudly rather than producing a coarse answer quietly.

**Consequences.** Resolution becomes a first-class model parameter and a first-class provenance field — helped by PicoGK writing library info and voxel size into OpenVDB metadata. Results are only comparable at equal voxel size, so reference tests pin it and convergence tests vary it deliberately. Voxel booleans are numerically robust regardless of geometry complexity, which makes the determinism requirement far easier to meet than it would be on a B-rep kernel; floating-point op order and parallel reduction order still need pinning.

---

## ADR-0004 — Millimetres as the internal length unit

**Date:** 2026-08-15
**Status:** accepted. Supersedes "SI internally, always" for length.

**Context.** PicoGK is millimetre-based throughout its API surface — voxel size, distances, and coordinates are all in mm. The repository originally specified SI metres internally. Holding metres would mean converting at every kernel call, which is precisely the silent-conversion bug class the unit rule exists to prevent.

**Options considered.**
1. Metres internally, converting at the kernel boundary — thousands of conversion sites, each one a place to drop a factor of 1000.
2. Millimetres internally, matching the kernel.

**Decision.** Option 2. Length is millimetres throughout OpenDesignCore. Other quantities stay SI unless they are dimensionally coupled to length, in which case the coupled unit is declared explicitly in GLOSSARY.md rather than inferred. Conversion happens only at UI and import/export boundaries, in exactly one place per boundary.

**Consequences.** No conversion layer between us and the kernel. Anything derived from length — density, stress, thermal quantities — now needs its unit stated explicitly rather than assumed from an "it's all SI" rule, which is more work per entry in GLOSSARY.md and much less ambiguity. Importers and exporters own their conversions and get tested for them.

---

## ADR-0005 — Licence

**Date:** 2026-08-15
**Status:** accepted 2026-08-15 — relicensed to Apache-2.0 the same day, before any external contribution existed.

**Context.** OpenDesignCore was seeded MIT. PicoGK and the ShapeKernel are Apache-2.0. MIT consuming Apache-2.0 is legally clean, but leaves the project retaining upstream's NOTICE obligations while its own contributions carry no express patent grant — in a domain where the code encodes manufacturing methods.

**Options considered.**
1. Stay MIT — shortest licence, most familiar, no patent grant.
2. Move to Apache-2.0 — matches upstream, express patent grant, retaliation clause, NOTICE requirements handled uniformly across the stack.

**Decision.** Option 2, Apache-2.0 — for this repository and for the two new platform repos (parts registry, electronics engine) at creation. Existing ecosystem repos (Oh-Ben-Claw, OBC-Prime, deployment-generator, ClawCam, Accelerapp, ProjectBINGO) stay MIT for now; MIT and Apache-2.0 compose cleanly in both directions.

**Consequences.** Express patent grant and retaliation clause on the code most likely to encode manufacturing methods. NOTICE obligations now handled uniformly with the upstream PicoGK/ShapeKernel stack. Done while the contributor set is exactly one person, which is the only cheap moment. Not legal advice — worth a lawyer's eye if the choice gains commercial consequences.

---

## ADR-0006 — Persistence: three stores, not one

**Date:** 2026-08-15
**Status:** accepted 2026-08-15. `wiki/` created the same day with its own schema file (`wiki/CLAUDE.md`); `data/`, `ledger.db`, and `artifacts/` follow when the first code that reads or writes them lands.

**Context.** "Add a database" was the starting request, with the LLM Wiki pattern (Karpathy, April 2026) as the default candidate because it is already in use on adjacent projects. The pattern has three layers: immutable raw sources, an LLM-written and LLM-maintained markdown wiki, and a schema file telling the agent how to maintain it. It is a knowledge-synthesis pattern, not a datastore, and its own design is explicit that the wiki layer is derivative and the raw sources are the grounding authority.

OpenDesignCore has four kinds of state, and they have incompatible requirements:

| State | Requirement |
|---|---|
| Model definitions, material data, process constraints | Reviewable, diffable, cited, versioned with the code that reads it |
| Run and provenance records | Machine-written, append-only, queryable, never hand-edited |
| Generated artifacts (VDB fields, meshes, exports) | Large binaries, content-addressed, cheap to garbage-collect |
| Engineering knowledge, rationale, ingested literature | Synthesised, cross-referenced, expected to be rewritten as understanding improves |

**Options considered.**
1. One store for all four — whichever product is chosen is wrong for three of them.
2. LLM Wiki as the system of record — its whole value is that an LLM rewrites pages as understanding changes, which is disqualifying for a provenance ledger.
3. Separate stores matched to requirement, with an explicit rule about which may ground which.

**Decision.** Option 3.

- **Definitions and reference data** — git-tracked text (TOML or JSON), schema-validated on load. Every material property and process constraint carries a citation. Changes arrive through code review, which is the point: a density that changes should be visible in a diff, not in a row update nobody saw.
- **Run and provenance ledger** — SQLite. Embedded, single file, no server, first-class in .NET via `Microsoft.Data.Sqlite`, trivially backed up. Append-only: one row per model run recording inputs, voxel size, pinned submodule versions, commit, output hashes, and pass/fail against requirements. Written by code, never by an agent, never edited by hand.
- **Artifacts** — content-addressed files on disk, referenced by hash from the ledger. Not blobs in the database.
- **Engineering knowledge** — the LLM Wiki pattern, in its own directory with its own schema file, fed by papers, standards, vendor data, and our own run results.

**The grounding rule.** A wiki page is never the source of a number that enters a model run. Numbers come from the git-tracked reference data with a citation; the wiki may link to that data and explain it, but nothing reads a value out of a wiki page. Likewise the wiki may read the ledger and never writes to it.

**Consequences.** Four stores to keep coherent instead of one, and a boundary that has to be enforced rather than assumed — worth encoding as a load-time check that rejects reference data lacking a citation. In exchange, each store does what it is good at, the reproducibility guarantee in ADR-0003 survives contact with an agent that rewrites files, and the wiki gets to be genuinely useful without becoming load-bearing for correctness.

The failure mode this is avoiding is well documented in the LLM Wiki thread itself: derived pages accumulating in the same index as sources with equal standing, until the wiki quietly cites itself. Several practitioners reported hitting it independently. Keeping the layers separated by kind, rather than by discipline, is what prevents it here.

---

## ADR-0007 — OpenDesignCore is an engine among peers, not the platform umbrella

**Date:** 2026-08-15
**Status:** accepted; the *peer enumeration* is superseded in part by ADR-0014 (the decision itself stands)

**Context.** The stated vision is a Computational Engineering system spanning the OBC ecosystem and Project BINGO: 3D scanning for fit, circuit/PCB design with BOM generation and component sourcing, inventory-driven building and ideation, and fabrication both local and networked. That is a multi-domain platform. This repository's ARCHITECTURE.md deliberately scopes it to one path: requirements → model evaluation on PicoGK → validated artifact + provenance. The two are in tension, and an ecosystem survey (2026-08-15, `wiki/concepts/ecosystem-map.md`) showed the surrounding repos have already converged on a composition pattern: MCP as the seam, Oh-Ben-Claw's registry as component ground truth, propose-only writes for anything that moves hardware, and evidence/provenance chains per repo.

**Options considered.**
1. Expand OpenDesignCore's mission to absorb scanning, electronics, sourcing, inventory, and ideation — one repo, one process, and the end of the scope rule that keeps this codebase reviewable.
2. Keep OpenDesignCore narrow and create a new umbrella orchestration repo.
3. OpenDesignCore remains the deterministic mechanical/geometry engine; the platform *is* the ecosystem, composed over MCP, with peers owning their domains: electronics engine (kernel choice pending its own ADR), registry and planning (Oh-Ben-Claw), local fabrication (AdvancedStudio), networked fabrication and settlement (Project BINGO), device codegen (Accelerapp).

**Decision.** Option 3. OpenDesignCore's contribution to the platform is exactly its existing path, hardened: validated, provenance-carrying geometry — plus an MCP surface so peers can invoke it. Scanning enters ODC only as mesh→SDF import (a boundary with validation and scale provenance), not as a capture pipeline. Electronics, sourcing, inventory, and marketplace features live with peers; requests for them here are routed to ROADMAP.md's "Not ever" or to the owning repo.

**Consequences.** ARCHITECTURE.md's scope statement stands. The near-term deliverable is the thin thread (ROADMAP.md "Now"): registry component → generated enclosure → validated artifact + provenance → printed via AdvancedStudio, which exercises ODC's path and two peer seams without new domains. Cross-repo contracts (registry schema, provenance references from BINGO fabrication evidence to ODC ledger records, MCP tool surface) become explicit interface work rather than internal design. The wiki carries the platform-wide picture so the narrow scope doesn't lose it.

---

## ADR-0008 — PicoGK via NuGet; ShapeKernel remains a source submodule

**Date:** 2026-08-15
**Status:** accepted. Supersedes the consumption *mechanics* of ADR-0001 (submodules + separate native runtime install); the substance of ADR-0001 — build on PicoGK/ShapeKernel, pin versions, never fork casually — stands.

**Context.** ADR-0001 was written against PicoGK's installer era. Since v1.7.7.5 LEAP 71 ships PicoGK on NuGet with the runtime bundled and has retired the installer; current package is 2.3.0, with 2.2.0 the release-noted, widely-pulled version (runtime 26.2, OpenVDB v13). The ShapeKernel is not on NuGet; its latest tag is ShapeKernel-v2.1.0 (`313d676`).

**Decision.** PicoGK is consumed as a NuGet `PackageReference` pinned exactly to `[2.2.0]`. LEAP71_ShapeKernel is a git submodule at `external/LEAP71_ShapeKernel`, pinned to tag `ShapeKernel-v2.1.0`, compiled into the OpenDesignCore assembly as sources. Target framework `net9.0` — PicoGK 2.2.0's declared target (NU1202 rejects net8.0; the ".NET 8" documentation was 1.x-era). Built with SDK 10.0.301. Upgrades of any of these remain deliberate single commits.

**Consequences (ADR-0008).** "Clone and go" is back — no separate runtime install, and CI needs only the .NET SDK. Determinism inputs recorded in provenance become: PicoGK package version, ShapeKernel tag, TFM, tool version, commit. 2.3.0 exists and is not adopted yet; adopting it is its own tested commit.

**Amendment, 2026-08-21 — "only the .NET SDK" was incomplete: it also needs a supported platform.** PicoGK 2.2.0 bundles native runtimes for `win-x64` and `osx-arm64` only; there is no `linux-x64` payload in the package (`obj/project.assets.json`, `runtimeTargets`). Linux restores and builds the managed assembly fine and then fails at the first `new Library(...)`, so a Linux CI job would go green on build and red on test for a reason the log does not explain. CI therefore runs on `windows-latest`, matching the development machine; a macOS arm64 runner would serve equally. The consequence worth naming: **a contributor on Linux cannot run the test suite at all**, only `dotnet build` and `dotnet format`. That is a property of the pinned dependency, not a choice this project made, and it is the cost side of ADR-0001's "geometry is solved and we inherit its constraints wholesale". Revisit if LEAP 71 ships a Linux runtime.

---

## ADR-0009 — What the MCP surface may execute, and what it may only propose

**Date:** 2026-08-15
**Status:** accepted

**Context.** ADR-0007 makes OpenDesignCore an engine among peers, composed over MCP. That requires an inbound surface. The ecosystem's existing convention, arrived at independently by AdvancedStudio and ClawCam, is *reads execute, writes propose* — a rule written for tools that move physical hardware. OpenDesignCore's "writes" are not of that kind: a model run's only effects are a content-addressed artifact and an append-only ledger row, both reproducible from recorded inputs (ADR-0003). Applying the physical-safety rule literally would make the engine useless over MCP; ignoring it would let an agent reach a printer.

**Options considered.**
1. Reads only — safe, and leaves the engine unreachable for the composition ADR-0007 depends on.
2. Everything executes, including handoff — an agent could stage and start fabrication with no human in the loop.
3. Draw the line at the store boundary: effects confined to OpenDesignCore's own content-addressed stores execute; anything reaching beyond them stops at a proposal.

**Decision.** Option 3.

- **Execute:** `list_models`, `list_parts`, `list_runs`, `get_provenance`, `run_enclosure`, `run_cradle`, since 2026-12-13 `run_webcam_stand`, and since 2026-12-14 `run_scan_bench_camera_plate`, `run_scan_bench_pi_plate`, `run_scan_bench_foot` and `run_scan_bench_washer`, and since 2026-12-15 `run_printer_fit_gauge`, and since 2026-12-20 `run_module_plate` (ADR-0028). Model runs are deterministic and idempotent by content hash — rerunning one costs CPU and produces the identical artifact.
- **Propose only:** `handoff_to_studio` stages an artifact and may propose a print to AdvancedStudio, which registers it in the studio's own approval queue. **This server exposes no approval tool and must not acquire one** — a test asserts no tool name contains "approve" or "confirm". The human approves in the fabricator's interface, where the machine is.
- **Resource guards** (`McpGuard`), because a caller that can name a voxel size can exhaust the machine: voxel size clamped to [0.05 mm, 5 mm] by *refusal*, a 2×10⁹ voxel budget on implied volume, and path arguments confined to the working root. Refusals, never silent clamping — the same rule as the geometry layer. *Note (2026-12-21):* `run_cradle` checked the voxel size and not the budget until this date, because its size is known only once the scan is read. It now counts over the box holding every field the cradle build makes (`CradleModel.VecBuildExtentMm`: the scan plus clearance and wall on each side in X and Y, and in Z the scan's height plus two clearances and one wall, since the clearance cavity runs the scan's full height), checked after the import and before any voxel work. A refused call has already stored the scan, as every imported scan is, and says so. The command line passes no check and stays uncapped.

**Consequences.** Agents can drive design end to end and stop exactly where a human must decide. The CLI remains the unguarded path for deliberate local work (finer voxels, larger volumes) — the guards are about untrusted callers, not about capability. A second inbound surface now needs keeping in step with the CLI; both call the same executors, so drift means duplicated argument parsing, not duplicated behaviour. If a future peer needs to *approve* fabrication programmatically, that is a new ADR and a different threat model, not a quiet addition here.

---

## ADR-0010 — Provenance records the artifact's own dimensions (schema 0.2)

**Date:** 2026-08-16
**Status:** accepted

**Context.** The sidecar written since ADR-0003 describes what went *into* a run — the part envelope, the scan hash, the clearance and wall — plus versions, commit, and the artifact's media type and hash. It never recorded how big the artifact itself is.

That gap surfaced while wiring OpenBuildCore's machine capability check (its ADR-0005) to consume ODC output. The obvious question a fabricator asks of a design — *does this fit the build volume* — could not be answered from the provenance record. A consumer had to fetch the STL and re-parse it, which defeats the purpose of a record that travels with the artifact, and forces every downstream peer to carry a mesh parser to answer a question about dimensions.

An artifact record that omits the artifact's dimensions is incomplete on its own terms, independent of who wanted to read it.

**Decision.** The `artifact` block gains `bbox_mm` (`x`/`y`/`z`) and `volume_cubic_mm`. Schema string bumps `odc/provenance/0.1` → `0.2`.

The two figures are measured differently and are deliberately not interchangeable:

- **Extents** come from the mesh's axis-aligned bounding box at float precision. They never pass through the voxel grid, so voxel size does not bound them. This is the same distinction the scan-compare significance bug got backwards, recorded here so the next reader does not have to rediscover it.
- **Volume** comes from the voxel field and *is* bounded by the voxel size, which the sidecar already records alongside.

Extents are axis-aligned in the artifact's own frame. Nothing here presumes an orientation; a consumer deciding whether the part fits a machine may rotate it, and that is the consumer's business.

Lengths are unit-keyed fixed-precision strings, like every other length in the record — floats stay banned from canonical JSON because their text form is not stable across languages and this record is hash-compared against Python.

**Consequences.** Every sidecar hash changes, and so does the schema string that consumers key on. The change is additive — a 0.1 reader encountering a 0.2 record finds every field it knew still present — but the version bump is not cosmetic: a consumer that *requires* `bbox_mm` must be able to distinguish a record that has it from one that does not, and refuse rather than guess. OpenBuildCore's `can-print --from-sidecar` does exactly that, and says which schema it found.

Byte-identity across reruns survives: `CalculateProperties` is deterministic on the same voxel field, verified by the existing rerun test rather than assumed. Cross-machine identity remains unproven, as it was before.

Artifacts produced under 0.1 are not rewritten. They are immutable and content-addressed; re-running the same inputs produces a 0.2 record, and the old one stays valid as a description of what it described.

---

## ADR-0011 — A measurement may propose a compensation; deciding whether it *should* is this engine's job, computing it is not

**Date:** 2026-08-16
**Status:** accepted

**Context.** `compare` closed the verification loop as far as a number: design → print → scan → measured per-axis deviation, recorded and hash-chained. The last step, turning that into a slicer setting so the next print is closer, was a human retyping a figure — if they remembered which print it came from.

Both halves of the arithmetic already existed. AdvancedStudio's `calibration/calculators.py` converts a nominal/measured pair into an OrcaSlicer shrinkage percentage and is calibrated against its process research. This repo had the measurement. Nothing connected them.

**The temptation, and why it was refused.** The obvious move is to compute the percentage here — it is three lines — and post a setting. That would give the platform two implementations of one formula, in two languages, free to drift, with no test that could ever catch the drift because neither side would know the other existed.

**Decision.** The split follows what each side actually knows.

- **This engine decides whether a compensation is defensible at all.** That is a property of the measurement, and only the measurement can answer it. `compensate` reads a recorded comparison and returns a verdict.
- **AdvancedStudio computes the setting**, from the nominal/measured pair this engine hands it. Slicer semantics belong with the slicer's tooling.
- **Applying it is a proposal, never an execution** (ADR-0009). A profile change reaches beyond this engine's stores.

Three refusals, each a real failure mode:

| Verdict | Why |
|---|---|
| `WithinScannerNoise` | The deviation is inside the declared scanner accuracy. A setting from it compensates for the instrument, not the print. |
| `AccuracyUndeclared` | No accuracy declared, so signal cannot be separated from instrument. Unknown, never "small enough to ignore". |
| `AxesDisagree` | X and Y differ by more than the caller's declared threshold. Orca's Shrinkage (XY) is one number; their mean is wrong on both axes. |

**Z is never folded into the XY figure.** Orca's Shrinkage (XY) applies to X and Y only, and Z deviation has different causes — layer squish, first-layer offset. Averaging three axes into one number would be silently wrong in a way nobody would notice, and a test pins that the XY pair is the mean of x and y alone.

**`--max-axis-spread-pct` is declared by the caller and has no default.** How much X/Y disagreement still permits one factor is a process judgement, not a constant. While adding this, `compare`'s advisory output was found to be making that same judgement against a hard-coded `0.5`, which is exactly the constant-instead-of-parameter the tolerance rule forbids; it now defers to `compensate` instead of deciding quietly.

**Consequences.** The loop closes: a scan can change what the slicer does next time, and the stored value carries `odc-comparison:<sha256>` so it can be traced back. A compensation in a profile stops being indistinguishable from a number somebody typed.

The system will often refuse. That is the intended behaviour — most comparisons should not become settings — and the refusal names itself rather than returning a number nobody should use.

**Validated on synthetic prints only.** Every refusal path is proven and the wire is proven end to end against a running studio, but whether the resulting percentage makes the next print better needs a real print and a real scan. The plumbing is correct; the water is unvalidated.

---

## ADR-0012 — An uncalibrated machine may be measured, but its measurement may not become a material profile

**Date:** 2026-08-21
**Status:** accepted

**Context.** ADR-0011 closed the loop as far as a proposal, and noted the water was unvalidated. It got validated. Benji printed the calibration block on a Creality K2 Plus in PLA and measured it with calipers: X 39.90 against a nominal 40, Y 60.50 against 60, Z-span 25.05 against 25.

He had deliberately not calibrated the machine first, and said so afterwards: the point was to see what the pipeline would do.

What it did was almost produce a number. X was 0.25% under, Y was 0.83% over. Both are in the range a shrinkage figure lives in, and averaged into the single XY value OrcaSlicer wants they read as "PLA shrinks about 0.29%" — plausible, close to published PLA figures, and wrong. No material contracts on one in-plane axis and expands on the other; shrinkage is a bulk property and moves X and Y the same way. The Y axis was mechanically short by 0.83%, and that fault was about to be recorded as a property of a plastic, in a profile that shapes every subsequent print in that plastic, carrying a comparison hash that made it look sourced rather than guessed.

**Two changes, and only one of them is this ADR.**

The first is diagnosis: a `MachineScaleError` verdict fires when the two in-plane axes deviate in opposite directions by more than the instrument's accuracy, because no material or flow effect does that. It names the axis and gives the correction (`scale Y by 0.99174`; on Klipper, multiply that axis's `rotation_distance`). That is a verdict like the others and needs no policy.

The second is the policy, and it is the harder question: **what should the tooling do when it cannot tell whether the machine is any good?** The K2's fault was large enough to spot. A machine 0.15% out on one axis would produce a perfectly self-consistent, entirely wrong shrinkage figure and no verdict would fire.

**Options.**

1. *Refuse to measure an uncalibrated machine.* Rejected, and not narrowly. Measuring is how you discover a machine is uncalibrated — this whole finding came from measuring one. A tool that requires calibration before it will measure cannot be used to calibrate.
2. *Warn and proceed.* Rejected. The warning appears once, in a terminal, next to a number that is about to be stored permanently. The stored value outlives the warning by years.
3. *Gate the write, not the read.* Accepted.

**Decision.** ADR-0009's line — effects confined to a peer's own content-addressed stores execute; anything reaching beyond proposes — applies one step earlier here.

- `compensate` computes and records the comparison **regardless of machine calibration state**. The record is a measurement, and measurements are always allowed. Nothing about this path changed.
- `compensate --propose-to-profile` **additionally requires** `--machines` and `--machine-id`, reads the machine's `axis_calibration` from the OpenBuildCore registry, and refuses to propose unless all three axes are verified.

Three states, deliberately not two:

| State | Meaning | Proposal |
|---|---|---|
| `Unknown` | no axis verified: no `axis_calibration` recorded, or one with none of x, y, z in it (amendment below) | refused |
| `Partial` | some axes verified, others not | refused, naming the missing ones |
| `Verified` | x, y and z each carry a date, a residual and a method | permitted |

`Unknown` is not `Verified` with a zero residual, and the type refuses to let the two collapse: `WorstResidualPct` is `null`, never `0.0`. A zero residual claims a machine was measured and found perfect; unknown claims nothing at all. Conflating them is precisely the failure this ADR exists to prevent, expressed in a nullable field.

`Partial` is refused rather than waved through because a part is measured on all three axes, and the unverified axis is exactly where a fault hides. It hid there here — X and Z would have looked fine.

**Where the state lives.** OpenBuildCore owns machines, so `axis_calibration` is a field on its machine schema, its validator refuses a half-made claim (a date with no residual, a residual with no method), and this engine only reads the registry. That is the mirror of OpenBuildCore reading this engine's provenance sidecars, and neither repo gained a dependency on the other's code.

**Ordering is load-bearing and pinned by a test.** The calibration refusal fires before the studio is contacted. If the network call came first, an uncalibrated machine on a working studio would put the number in front of a human who has no way to see the axes underneath it, and dashboards get approved.

**Consequences.** Anyone using this loop must calibrate before a compensation can be stored — which is the intended outcome, stated as an error message that names what to do rather than as documentation. The measurement path is unaffected, so the diagnostic route stays open: print the block, measure it, read the verdict, fix the axis, record the residual, measure again.

The proposal now carries the machine and its worst residual in the origin string alongside the material, so a reader six months later can ask "was the printer any good when this was taken?" without taking it on trust.

**Cost, stated plainly.** Three extra CLI arguments on the propose path, and a cross-repo file read. The alternative was a machine fault permanently filed as a material property.

**Amendment, 2026-12-15: the record gained a fourth key, and the reader names the keys it reads.** Version 1 of OpenBuildCore's machine record (its ADR-0011, merged as `8bbbb8a`) keeps `skew` beside `x`, `y` and `z` in `axis_calibration`, each key present only when it was measured. The reader walked every key as an axis, so it stopped on `skew` and the one real printer's record could not be read. It now reads `x`, `y` and `z` by name, and three things follow.

- `skew` may be there and is not read. The three states are about each axis's scale against a known length; a measured angle between axes is neither a verified axis nor a missing one, so the state, the axes and the worst residual are what they would be without it.
- A record with `skew` and no axis is `Unknown`, with a null residual, the same as no record: nothing about any axis is known. The table's first row now reads "no axis verified".
- Any other key is refused by name. Both versions of OpenBuildCore's schema close that object, so such a key is a registry edited past the validator or a later version of the record, and what it means for the axes beside it is not this engine's to guess. This includes `X` in upper case, which the earlier reader folded to `x`. Passing unknown keys over was the other choice; it was not taken because the answer gates a write to a permanent record, and a refusal that names the key costs one line to lift when the record does gain a key.

Not decided here: the reader does not look at the machine's own `schema_version`, and whether a recorded skew (corrected or not) should hold back a proposal is a question of its own. Skew moves diagonals, not lengths along an axis, so it is not folded into this gate without a measurement that says it should be.

---

## ADR-0013 — A filament reference is an identity, never a source of values

**Date:** 2026-08-21
**Status:** accepted

**Context.** `--material pla` is a label, not an identity. Two spools from two brands are both `pla`, so a compensation measured on one is eligible for the other, and `compensate`'s own caveat has said the quiet part since ADR-0011: *"shrinkage varies by spool, geometry and cooling."* `CompareRun` says it too, in a comment: *"compensation is per material and per spool — the ADRs said so from the start, and nothing enforced it."* ADR-0012 then closed the machine half of that sentence and left the spool half open. The profile-key gate compares free text against free text; `pla` measured, `pla` targeted, two different filaments, no complaint.

The Open Filament Database (Open Filament Collective, facilitated by SimplyPrint; MIT; static REST API; dated dataset releases) catalogues brands → materials → product lines → colour variants → spool sizes → stores, and its UUIDs are what the OpenPrintTag NFC spec consumes — which is also what AdvancedStudio's CFS/RFID material tracking reads. There is a ready-made, permissively licensed identifier for exactly the thing this pipeline could not name.

**The trap this ADR mainly exists to close.** The catalogue is easy to mistake for a source of engineering values — the awesome-3d-printing entry that surfaced it describes it as carrying "print settings". It does not. It has no shrinkage figures, no dimensional tolerances, no mechanical properties. Adopting it *as a data source* would be the invented-material-property failure the project rules forbid, wearing a citation. So the rule is stated before the mechanism:

> **No number reached through a filament reference may enter a model run.** Values come from `data/` with a citation to a vendor TDS or to a measurement. A reference identifies which spool; it never says anything about how that spool behaves.

In particular, this does **not** discharge the `TODO(source)` on `data/materials/pla-generic.json`. Only a vendor TDS or a measurement does that, and it remains open.

**Options considered.**

1. *Require a reference on every measurement.* Rejected. Most real filament is uncatalogued, and refusing to record a measurement for want of a catalogue entry blocks work without making any measurement truer.
2. *Store the vendor and colour as free text.* Rejected. It is the same problem one layer down — free text does not join to anything, and two spellings of one spool are two spools.
3. *Resolve references against the catalogue API at run time.* Rejected outright. That puts a network call inside a deterministic run and makes a recorded result depend on a remote service's availability and current contents. A reference is an opaque recorded string; ODC never dereferences it.
4. *Record an optional, pinned, shape-validated reference.* Accepted.

**Decision.** A `FilamentRef` is `catalog:dataset_version:path[#uuid]`, canonical text form, validated for shape and refused loudly when malformed:

- `catalog` must be `open-filament-database` — the only one understood. An unknown catalogue is refused rather than stored uninterpreted, because a reference nothing can resolve looks like provenance and is not.
- `dataset_version` is **required**, and `latest` / `main` / `HEAD` are refused by name. The catalogue renames and retires entries; a reference without the release it was read from is a lookup that used to work.
- `path` must be a full variant path (`brands/{b}/materials/{M}/filaments/{f}/variants/{v}`). A brand- or material-level path is refused: shrinkage varies between colours of one product line, so the variant is the unit that matters.
- `uuid` is optional and must parse as a UUID if given.

It is optional everywhere it appears — on `data/` material entries, and on `compare --filament-ref`. Where `--material` is **required** and its absence refuses the compensation, an absent reference does not. The asymmetry is deliberate and pinned by a test: without a material the compensation cannot be filed at all, whereas without a spool it is merely a compensation for "some PLA" — which is what every compensation was before this ADR.

**Schema bumps.** `odc/comparison/0.1` → `0.2` and `odc/compensation/0.1` → `0.2`, each gaining `inputs.filament_ref`, recorded as `"undeclared"` when absent so a reader can tell "no spool named" from "field missing". Records written under `0.1` keep loading and read as undeclared; a schema bump that silently invalidated history would be worse than the gap it closed.

**`odc/provenance/0.2` is deliberately not bumped.** Design provenance carries no material and gains no field here — a design is not printed in anything at design time; the material is a property of the print. Adding a filament reference to `EnclosureRun`, `CradleRun` or `CalibrationBlockRun` would be a field nothing sets and nothing reads. It also means the peers consuming provenance sidecars — OpenBuildCore's capability check, the BINGO contract — see no change at all.

**Consequences.** A compensation can now name the spool it came from, and the studio proposal's origin string carries it, so a profile keyed `pla` that was measured on one specific spool says so to whoever reads it next. The profile-key gate is unchanged and still matches on material — tightening it to demand a matching reference would refuse every uncatalogued spool, which is most of them. That gate stays a material check; the reference is evidence for a human, not another automated refusal. Revisit if the catalogue's coverage ever makes the stricter gate reasonable.

---

## ADR-0014 — A mechanism engine is a peer domain, and ADR-0007's peer list is a snapshot rather than a closed set

**Date:** 2026-08-23
**Status:** accepted
**Supersedes:** ADR-0007, in part — its peer *enumeration* only. ADR-0007's decision (this repo is an engine among peers, not the umbrella) is untouched and is the reason this ADR is scoped as narrowly as it is.

**Context.** ADR-0007 enumerated the platform's peers on 2026-08-15 as *electronics engine (kernel choice pending its own ADR), registry and planning (Oh-Ben-Claw), local fabrication (AdvancedStudio), networked fabrication and settlement (Project BINGO), device codegen (Accelerapp)*. That list was accurate the day it was written and has not been true for some time: the electronics engine became OpenCircuitCore, "registry and planning" split into OpenPartsCore and OpenBuildCore, and a mechanism repo appeared on 2026-08-22.

The staleness was not inert. Two repos cited that enumeration as granting them peer status when it does not name them — OpenBuildCore's README ("Fourth peer in the platform (OpenDesignCore ADR-0007)") and ClawBot's, which said the same thing with "Fifth". ClawBot [reported this against itself](https://github.com/thewriterben/OpenDesignCore/issues/15) and stopped citing ADR-0007; OpenBuildCore's was corrected separately. A citation pointing at a document that does not say the thing being cited is the failure this platform's whole discipline exists to prevent, and it had propagated twice from one stale list.

**The substantive question, separated from the bookkeeping.** Whether a *mechanism* — links, joints, actuators, and what they can reach — is a peer domain at all, or a machine kind belonging inside an existing repo. The argument that it is distinct is about data shape rather than territory:

- **Reachability is not containment.** OpenBuildCore answers "can this be made" with `envelope_mm` and axis-aligned containment. For a serial chain past two joints the reachable set is non-convex, frequently holed at the base, and can be disconnected across configuration branches. Every box either claims points the arm cannot reach or disclaims points it can, with no conservative choice available — so the containment test is not merely imprecise here, it is structurally the wrong predicate.
- **Capacity is a function of pose.** A printer's material list does not change when the gantry moves; an arm's usable payload falls with extension, because shoulder torque is force times moment arm. A scalar `payload_kg` is true at one configuration and misleading everywhere else.
- **A mechanism straddles PD-2.** A design is shareable reference data; the robot on your bench is owned state; one partway built is an OpenBuildCore project. Nothing else in the ecosystem sits on both sides of that line.
- **It is not this repo either.** ODC holds deterministic geometry with provenance. A provenance record describes an artifact, not an articulation — there is no joint, no limit, and no actuator in it. Absorbing articulation here is precisely the domain expansion ADR-0007 refused.

**Options considered.**

1. *Decline; a mechanism is a machine kind inside OpenBuildCore.* Rejected on the first bullet above. The containment predicate is wrong in kind, and a wrong predicate that returns a confident boolean is worse than a missing feature.
2. *Fold articulation into OpenDesignCore as a geometry variant.* Rejected. ADR-0007 exists to stop this repo absorbing domains, and reach and torque are not geometry.
3. *Re-enumerate the platform's full peer set here, correcting every drift at once.* **Rejected, and the reason matters more than the option.** OpenPartsCore and OpenCircuitCore assert peer status nowhere — not in their READMEs, not in their ADRs. Deciding it for them in this file would be this repo acting as the umbrella that ADR-0007 explicitly refused to be. OpenBuildCore shows the correct shape: its *own* ADR-0001 decides it is a fourth peer, "under ADR-0007's engine-among-peers shape". The shape is this repo's to publish; occupying it is each repo's own decision.
4. *Accept a mechanism peer domain, and say plainly what ADR-0007's list is.* Accepted.

**Decision.** Two parts, deliberately small.

1. **A mechanism engine is a peer domain**, on the data-shape argument above. ClawBot occupies it. It may cite this ADR for that status, which is what it has lacked since it was created.
2. **ADR-0007's peer enumeration is a snapshot of 2026-08-15 and is not a closed set.** It may not be cited as granting or withholding peer status to any repo. A repo's peer status is decided in that repo's own ADRs, under the shape ADR-0007 established.

What this does **not** decide: the status of OpenPartsCore, OpenCircuitCore, or any other repo — see option 3. Nor does it discharge ClawBot's own ADR-0001 admission that it is "justified by a data shape rather than by demand: nothing is asking for it yet". That remains true and remains recorded. This ADR says the domain is a peer domain, not that anything currently requires one.

**Consequences.** ClawBot's README may state its status with a citation that supports it, replacing "by the shape of the argument in ADR-0001, not by anyone's blessing". The wiki's `[[clawbot]]` entity page and `ecosystem-map` drop "peer status unsettled" and cite this ADR instead; `wiki/log.md` records the change, per the ingest rule. OpenBuildCore's README needs no further change — it already cites its own ADR-0001, which is the pattern this ADR endorses.

The two citation defects this ADR grew out of were both caught by reading, not by tooling. Nothing here prevents the third: no check verifies that a README's cross-repo citation says what the README claims it says, and after this ADR there is one more document worth citing incorrectly.

---

## ADR-0015 — Measurement uncertainty is max(instrument, observed spread), derived per axis from the readings themselves

**Date:** 2026-08-24
**Status:** accepted

**Context.** `compare` judges significance against `--instrument-accuracy-mm`, a single declared figure used as the uncertainty on every axis. That is only correct when the surface being measured is flatter than the instrument, and a printed face is not a datum plane. On the first real run of the calibration loop, three readings per surface showed vertical walls spreading 0.02–0.03 mm and a layer-20 shelf 0.01 mm — at or under the caliper's 0.02 mm — while the final-layer top face spread **0.08 mm**, four times the declared accuracy, on exactly the surface the Z scale is read from. With the effect at 0.10 mm and the noise at 0.08, the available Z answers ran from −0.43 % to zero depending on where the jaw landed. Two figures were entered and both withdrawn (one a transcription error, one never measured); a human had to notice the top face was not flat.

The failure is structural, not procedural: a declared accuracy that is too optimistic does not understate error bars, it **reports an unresolvable deviation as a real finding** — and CALIBRATE-FIRST.md had asked for three readings per dimension since it was written, while the tool accepted one number and threw the other two away. The information that would have refused the figure was collected and then discarded at the command line.

**Options considered.**

1. *Tell the caller to declare a larger accuracy when the surface is rough.* Rejected. That makes the uncertainty a judgement call entered as if it were an instrument property, in a field whose name says instrument — an invented number wearing a declared one's clothes.
2. *Refuse any axis read off a top face.* Rejected. The tool cannot know which face a reading came from, and the shelf top measured *better* than the vertical walls — the surface, not the orientation, is the variable.
3. *Take the readings and derive the spread per axis.* Accepted.

**Decision.** `--measured` accepts comma-separated repeated readings per dimension (`40.00,40.02,40.01x…`); a single reading per dimension remains valid. Per axis:

- the **measured value is the mean** of that axis's readings — matching the flow-calibration procedure the docs already state;
- the **uncertainty is `max(declared instrument accuracy, observed spread)`**, spread being max − min. Repeated readings can widen an axis's uncertainty; they can never narrow it below the declared accuracy, because tight repetition proves repeatability, not accuracy;
- the **z-span's spread is the sum of the two face spreads** — the span is a difference, and the extreme answers pair opposite extremes;
- significance is judged **per axis** against that axis's uncertainty, in the report's `WithinScanAccuracy` and in every verdict gate. A rough top face widens Z's uncertainty without saying anything about X and Y, which come off vertical walls — the same scoping rule that keeps Z out of the XY verdict.

**The spread is recorded, not consumed.** Comparison schema `odc/comparison/0.2` → `0.3`: each axis carries `observed_spread_mm` and `uncertainty_mm`, and the manual path records `raw_readings_mm` keyed by the label each set was taken under. `compensate` re-reads the spread from the stored record, so the widened uncertainty survives into a verdict made later — dropping it at either hop would launder an unresolvable deviation back into a finding. Records written under 0.1/0.2 still load; an absent spread reads as zero, which is what a single reading honestly was.

**A tension resolved rather than hidden.** CALIBRATE-FIRST.md advised "take three readings and keep the smallest", on the sound ground that seam and blob contamination only ever inflates an external dimension. That was the right rule for a tool that took one number. It is superseded by giving the tool all three: a contaminated reading now shows up as spread and widens the uncertainty toward refusal, which is the correct outcome — the remedy for a blob under the jaw is re-measuring off the seam, not laundering the set through a statistic. The doc keeps the physics and drops the pre-minimising.

**Consequences.** Run against the real Z case, the tool now refuses the figure by itself: mean deviation 0.045 mm under a 0.09 mm spread is not a finding, and the refusal names the surface rather than the instrument so the reader knows the fix is a flatter top face, not a better caliper. Verdict messages distinguish which side of the max() limited each axis. The single-reading path is unchanged in behaviour and honestly weaker, and the CLI says so. What this does not do: detect a surface problem from one reading (nothing can), or validate that the mean of three readings is closer to truth than any of them — the readings are the caller's; the tool's contract is only that it no longer discards them.

## ADR-0016 — Parts are read from OpenPartsCore, and the private parts store is deleted

**Date:** 2026-09-06
**Status:** accepted

**Context.** ROADMAP.md has carried "Registry schema contract with Oh-Ben-Claw (consume, don't fork)" unchecked since 2026-08-15, and ADR-0007's thin thread is *"one component from the registry → an enclosure generated around its dimensions"*. What actually existed was `data/parts/esp32-s3-wroom-1.json`: one module, hand-copied from a datasheet into a private store, because the registry the thread is named after held no dimensions at all. OpenPartsCore ADR-0006 (2026-09-06) fixed that half — an optional `envelope_mm` with a citation of its own, preserved across re-ingest, with the first two entries sourced. This ADR is the other half.

A survey written the day before (`Local LLM Deployment/ODC-INTEGRATION.md`) proposed this as "data only, no engine change". Reading the files showed otherwise, and two of its premises were wrong: the walkthrough's run 10 was a *scan-cradle* fitted to OpenCircuitCore's board STL, not an enclosure around a registry envelope; and that board (`env-monitor`, generic DevKit) is not the benchtop body's board (a FireBeetle 2). The envelope path and the geometry path are different threads, and until today only the second had ever run against a real board.

**Options.**
1. *Keep `data/parts/` and add a `part_ref` to OpenPartsCore as identity only* (the ADR-0013 shape). Cheap, but the values are still hand-copied here, the ROADMAP item stays open, and every new board means a second copy of a number that already has a home.
2. *Read OpenPartsCore at run time; keep `data/parts/` for anything not yet upstream.* Two sources for one kind of fact, and the private one would be the easier place to put a number, which is the wrong incentive.
3. *Read OpenPartsCore at run time; delete `data/parts/`; refuse its reappearance.* Accepted.

**Decision.** `DataStore.LoadAll(dataDir, partsRegistryDir)` reads parts from an OpenPartsCore checkout — `ODC_OPENPARTSCORE`, else the sibling `../OpenPartsCore` — through `PartsRegistry`. Only entries with a cited `envelope_mm` become a `PartEntry`; the rest are returned as `UnofferedParts` with the reason, and `list_parts` shows both under `offered` / `not_offered`, so "the registry knows this board but not its size" is a visible state rather than an absent row. The reader is strict about the envelope object (unknown keys, non-positive or missing axes, and a missing citation of its own all fail naming the entry) and lenient about everything else in the entry, which is the registry's own CI's job. `data/parts/` is deleted, and a `data/parts/` directory found on load is an error that says why. Materials stay here: they are process constraints this engine measures, not catalogue facts.

**Provenance.** `enclosure-shell` sidecars move to `odc/provenance/0.3`. `inputs.part_registry` records the checkout's commit — read from its `.git` directly, no git on PATH required, and `"unresolved"` when there is none to read — and the entry file's SHA-256, which pins the content even when the commit cannot or the tree is dirty. `part_source_citation` becomes `part_envelope_citation`: it is the envelope's citation that is recorded, not the entry's, because for an ingested board the entry's citation is a registry that never held the number. A test pins each of these against a fixture registry, and the run against the real sibling checks the commit is a real hash.

**Consequences.** `run-enclosure` and the MCP `run_enclosure` now depend on a sibling checkout at run time, and fail loudly, naming the env var, when it is absent — a runtime dependency on a peer, which is the coupling ADR-0007 accepted by choosing composition over one program. Tests that read the real registry return early when it is not there (the repo's existing convention for peer reads; CI does not clone peers) and everything else runs against a fixture. The first real run under this ADR is ledger run 40: an enclosure around `boards/dfrobot-firebeetle2-esp32s3`, a board whose envelope nobody typed — 30.90 × 66.87 × 11.15 mm from a 25.5 × 61.47 × 8.45 mm bounding box of DFRobot's own STEP model, with the model's hash, the registry commit and the file hash all in the sidecar. Two boards is a thin registry; that is the honest count, and each further one costs a drawing, not a guess.

## ADR-0017 — A second kernel's measurement is evidence a sidecar can carry

**Date:** 2026-09-07
**Status:** accepted

**Context.** Every number in a provenance sidecar — `artifact.bbox_mm`, `volume_cubic_mm` — is measured by the kernel that produced the artifact. ADR-0003 says numerical claims need evidence and ADR-0009's consumers (OpenBuildCore's `can_print_design`) read those numbers as fact, but nothing has ever checked them against anything PicoGK did not compute. A bug in `ArtifactGeometry.OMeasure` would propagate to every machine-capability verdict downstream and be invisible, because the only thing that could catch it is the thing that has it.

Blender 5.2 is installed on the development machine (BLENDER-INTEGRATION.md, Local LLM Deployment). Its mesh kernel shares no code with PicoGK or OpenVDB. Run headless over run 50's STL it reported 30.90 × 66.87 × 11.15 mm — the sidecar's numbers to the hundredth — and 8854.27 mm³ against the sidecar's 8843.81, a +0.12 % difference of the size a voxel shell at 0.3 mm should produce. Two independent kernels agreeing is the evidence a sidecar's own numbers cannot be.

**Options.**
1. *Trust the producing kernel; keep unit tests.* The tests check the code against itself and a few analytic cases. They cannot catch a systematic measurement error the way a second kernel can.
2. *Cross-check inside PicoGK by another route (e.g. mesh-side vs voxel-side).* Same kernel, same authors, same assumptions.
3. *An optional, recorded cross-check by an external kernel, never on the critical path.* Accepted.

**Decision.** `verify-artifact --run N --volume-tol-pct P [--bbox-tol-mm T] [--blender <exe>]`. Blender runs headless over the run's STL with an embedded, hashed measure script; extents, signed volume and manifoldness are laid beside the sidecar's claims and each is judged against an explicit tolerance. The result is a content-addressed `odc/verification/0.1` record in the artifact store and a ledger row under model `blender-crosscheck/0.1`, whose `Passed` means *the sidecar describes the artifact within the stated tolerances and the mesh is watertight* — never that the part is fit for anything.

Tolerances are parameters, not constants (project rule). The bounding-box tolerance defaults to **2 × the run's voxel size**, the bound the repo's own enclosure tests already use for a voxel mesh's extents, and the record states that derivation. The volume tolerance has **no default**: two kernels count volume differently by roughly a voxel shell, and how much of that to accept is a decision the record should show someone made.

Blender absent means **skipped, exit 3, nothing written** — the same rule as a peer test with no peer checkout. A skip is not a pass and it is not silent.

**Consequences.** Blender becomes an optional external process (DEPENDENCIES.md: GPL-3.0, invoked over stdio, never linked; its licence does not reach this repo). The artifact is never modified; disagreement is a record, and what to do about it is a person's call. Only STL artifacts are covered — the cross-check reads what Blender can import. It is not on the MCP surface: this is a human-run check on a run that already exists, and an agent that could verify its own output with a tolerance it chose would be laundering, not verifying. The first record is verification 52 over run 50, all claims agreeing. Thumbnails (BLENDER-INTEGRATION.md option 2) are deliberately not part of this: a record of numbers and a record of pixels are different claims. *(Superseded by ADR-0022, which keeps that distinction and makes it the reason for a separate record type rather than a reason to refuse.)*

## ADR-0018 — The agent may ask for a second opinion; it may not set the bar

**Date:** 2026-09-07
**Status:** accepted — amends ADR-0017's "not on the MCP surface"

**Context.** ADR-0017 kept `verify-artifact` off the MCP surface with one argument: an agent that could verify its own output with a tolerance it chose would be laundering, not verifying. The argument is about *who picks the tolerance*, not about who presses the button. Meanwhile the local model now drives `list_parts → run_enclosure` end to end (ODC-INTEGRATION.md option 5, Oh-Ben-Claw `[[mcp.servers]]`), and every artifact it produces goes unverified unless a person remembers to run the CLI afterwards. A cross-check that exists only when someone remembers is a cross-check most artifacts never get.

The precondition for spawning Blender from an MCP host is the stdin fix (PR #25): a stdio server's child inherits the JSON-RPC pipe and blocks. Without that this ADR could not be honest about working.

**Options.**

1. Leave it off. ADR-0017 stands; verification stays a human act. Costs every unattended artifact its record.
2. Expose `verify_artifact(runId)` with tolerances as parameters. Exactly the laundering ADR-0017 refused: the agent retries with a looser number until `passed` is true, and the record shows a tolerance nobody with judgement chose.
3. Expose `verify_artifact(runId)` with tolerances **pinned by the operator** in the server's environment (`ODC_VERIFY_VOLUME_TOL_PCT`, required; `ODC_VERIFY_BBOX_TOL_MM`, optional, else 2 × voxel as before). The agent can request the measurement; it cannot vary the bar, and the record says so in `volume_tolerance_source` / `bbox_tolerance_source`: *declared by the operator (server environment); not choosable by the caller*.
4. Read-only: list existing verification records over MCP. Honest, useless for unattended runs.

**Decision.** Option 3. The tool lives in its own type (`OdcVerifyTools`) and is **registered only when** `ODC_BLENDER` points at a file and `ODC_VERIFY_VOLUME_TOL_PCT` parses — the server logs why when it does not. An agent is never shown a tool it cannot call, and "not configured" is an absent tool rather than a tool that refuses, so it costs nothing in every model's context. There is still no default volume tolerance anywhere: an unset operator value means no tool, not a guessed number.

The tool's signature is `(runId)` and a test asserts exactly that, so adding a tolerance parameter later is a deliberate act against a named alarm, not a drift.

**Consequences (ADR-0018).** ADR-0017's reasoning survives intact — the tolerance is chosen by a person with the machine in front of them, once, and recorded per run as theirs. What changes is that the person chooses it in advance rather than at each run. A failed check is recorded and returned with the instruction not to re-run for a different answer; the inputs are the same and so would be the record. The CLI path is unchanged and still says *declared by the caller*. Operators who do not want agents triggering Blender at all leave the variable unset. Thumbnails remain out of scope, for ADR-0017's reason. *(Superseded by ADR-0022 as to the CLI; they stay off the MCP surface, and ADR-0022 says why the tolerance-pinning argument that readmitted `verify_artifact` has no equivalent here.)*


## ADR-0019 — Units are not scale: a mesh declares its origin

**Date:** 2026-09-11
**Status:** accepted

**Context.** `ScanImport` has refused `AUTO` units since 2026-08-15, on the argument that an STL carries no reliable unit truth and a silently mis-scaled scan is the bug class the unit rules exist to prevent. That argument is right and incomplete. Declaring `mm` says *how to read the numbers in the file*. It says nothing about whether those numbers were ever tied to a physical size.

For a CAD export they always were — `kicad-cli pcb export stl` writes millimetres because the board is millimetres. For a photogrammetric reconstruction they were not: structure-from-motion recovers shape only up to an unknown similarity transform, so absolute size enters solely from a known reference in the scene. A caller could therefore pass `--units mm` on a photogrammetry mesh, get a run, and get a sidecar faithfully recording a declaration that means less than it looks like. Absence disguised as a value, arriving through the one door built to stop it.

The mechanism was already half-present and this is what made it easy to miss: `OImport` takes an `fPostScale`, and its own doc comment already says *"Scale and units are provenance fields."* Nothing recorded where that scale came from, so `fPostScale = 1.0` on an unscaled reconstruction is an identity scaling indistinguishable in the record from a deliberate one.

The damage is not evenly spread. A wrong cradle does not fit and the failure is visible. But `compare` measures a printed part against its design, and `compensate` turns that deviation into a slicer profile setting — so on that path a scale error becomes a persistent, provenance-stamped compensation applied to every future print in that material. That is the path this ADR exists for.

Prompted by the OpenScan survey (`wiki/entities/openscan.md`), which asked whether a photogrammetry rig could feed this boundary. The answer exposed that the boundary was not ready, independent of any particular scanner.

**Options.**

1. **Leave it.** Units are declared; treat scale as the caller's problem. Rejected: the record already looks authoritative, and a reader cannot tell a scaled mesh from an unscaled one.
2. **Require a scale reference on every mesh import.** Uniform, nothing to mis-declare. Rejected: a `kicad-cli` export has no scale to establish, so the field would be ceremony in the majority of calls — and a required field that means nothing in context is one people satisfy with noise. ClawBot's ADR-0026 names this failure for a `how_determined` that states nothing.
3. **Gate downstream only** — let `compare`/`compensate` refuse an unreferenced scan, leave import alone. Rejected: a 2 % scale error still produces a cradle that does not fit. It moves the failure later and makes it more expensive, and the import record stays ambiguous either way.
4. **Declare the provenance class at import**, and require a scale reference only where the class makes one necessary.

**Decision.** Option 4. Import takes a declared `EScanOrigin` — `cad-export` | `metrology-scan` | `photogrammetry` — with no default, alongside the units it already required.

- `photogrammetry` **requires** a `ScaleReference`: a positive measured length in mm plus a description of what was measured and how. Absence is UNKNOWN and refuses, naming the reason.
- `cad-export` **refuses** a scale reference. It is not a harmless extra: recording one asserts a measurement that was never made, against a mesh whose units were authoritative already.
- `metrology-scan` (structured light, laser, CT) may carry one and does not require it — the instrument established scale itself.

The rule lives in one place, `ScanProvenance.Validate`, so the CLI and the MCP surface cannot drift apart. Both sidecars gain `scan_origin` and `scan_scale_reference`, written **present-and-null** rather than omitted when there is none, so a reader can tell *"none was needed"* from *"nobody said"*.

`CompareRun` declares the two sides separately and deliberately: the design is always `cad-export` (it is this engine's own output), and the measured side carries the caller's declaration. The manual caliper path records `scan_origin: null` — a caliper reads a physical part, so there is no reconstruction to scale.

**On judging the description.** It is free text and is *not* length-checked or keyword-checked. A minimum length is a guess that manufactures confidence, and any threshold is satisfiable by filler. The real gate is the positive measured length, which cannot be produced by typing a word.

**Schema.** `odc/provenance/0.2 → 0.3` for the cradle sidecar and `odc/comparison/0.3 → 0.4`. `EnclosureRun` is untouched — it is already on `odc/provenance/0.3` for ADR-0016's reasons and imports no mesh, so the cross-machine golden `7b1c8fb9dcdb…` is unaffected. The version tracks each sidecar's own content; the `inputs` block has always been model-specific. `scan-cradle/0.1` keeps its model id: the geometry is byte-identical, only the record changed.

**Consequences.** `--scan-origin` is **required**, so every existing `run-cradle` and `compare --scan` invocation breaks until it is added. That is the intent — silence is what is being removed — and the walkthrough is updated to pass `cad-export` for the KiCad board STL, which is the honest declaration there.

What this does *not* do: it does not verify the scale reference. Nobody checks that the gauge block was really 10 mm or that it was in frame. The claim is the author's, recorded as theirs, exactly as a declared scanner accuracy is under ADR-0015. What changes is that an unscaled reconstruction can no longer pass silently, and a later reader can see which meshes had their size established and by what.

Open, deliberately: existing records written before this carry no `scan_origin`, and an absent field reads as "nobody said" — correct, since nobody did.

## ADR-0020 — A photogrammetry scale is derived from its reference, and scaling happens in our own code

**Date:** 2026-09-11
**Status:** accepted — extends ADR-0019

**Context.** ADR-0019 made photogrammetry declare a scale reference: a known length in mm plus a description of what was measured. It then recorded that reference in the sidecar and did nothing else with it. Grepping every use, `LengthMm` was read by exactly one thing — the JSON writer.

Meanwhile `fPostScale` was passed separately. So the two numbers that describe the same physical fact never met. A caller could pass `--scale-ref 10.0:gauge block --scale 1.0` against a mesh in which that block spans three units, and the record would assert a 10 mm reference against a mesh where it is 3 mm: internally inconsistent, and stamped with provenance that reads as rigour.

ADR-0019 anticipated the *external* version of this — nobody checks the block was really 10 mm — and defended it by analogy to a declared scanner accuracy under ADR-0015. That analogy was weaker than it sounded. A declared accuracy is **consumed**: `compare` uses it in the significance test, and ADR-0015 made observed spread override it. The scale reference was consumed by nothing.

**Then the investigation found something worse.** A probe comparing a scaled import against an unscaled one, on both import paths:

```
binary STL, scale 1.0 -> X = 15.98
binary STL, scale 2.0 -> X = 15.98     ratio = 1
ASCII  STL, scale 1.0 -> X = 10
ASCII  STL, scale 2.0 -> X = 20        ratio = 2
```

**PicoGK 2.2.0's `mshFromStlFile` accepts a scale argument and does not apply it.** Our own ASCII parser applied it inline, so the two paths disagreed. Since the mesh boundary was built on 2026-08-15, every binary STL imported with a non-1.0 scale was imported unscaled while the sidecar recorded the requested scale as though it had happened. A silently mis-scaled scan — the exact bug class the boundary's own doc comment says it exists to prevent — living inside the boundary. Nothing caught it because no test compared a scaled import against an unscaled one; every test used scale 1.0, where correct and broken are indistinguishable.

**Options.**

1. **Cross-check the reference against the declared scale**, refuse on disagreement beyond a tolerance. Detects the inconsistency, but keeps two sources for one quantity and adds a tolerance parameter that has no principled value.
2. **Leave the reference descriptive** and fix only the PicoGK bug. Honest about the bug, leaves an inert field that looks like evidence.
3. **Derive the scale from the reference.** If the caller can state the reference's length in mm and what it spans in the file, they have given the two numbers that *determine* the scale. Taking a third, separately declared, is the redundancy.

**Decision.** Option 3, plus a rule about where scaling happens.

**The scale reference gains `SpanFileUnits`** — what the reference spans in the mesh file's own coordinates, before units and scaling. For `photogrammetry` it is **required**, and the total file→mm factor is `LengthMm / SpanFileUnits`; the declared unit's contribution is divided back out so the two do not multiply. `--scale` is **refused** alongside photogrammetry: two sources for one quantity. For every other origin a span is **refused**, because there the scale came from elsewhere and a span would be that same second source.

Inconsistency is now unrepresentable rather than detectable. There is no tolerance to choose because there is nothing to compare.

**Scaling happens once, in our own code, after load.** Both import paths now load with units only and apply the post-scale through a single `mshCreateTransformed`. The kernel's scale parameter is passed `1.0f` and a comment says why, with the measurement date. This is the "conversion happens at one place per boundary" rule from ADR-0004, applied where it had quietly not been.

The sidecar records `scan_post_scale` as the factor **actually applied**, plus `scan_scale_source` — `derived from scale_reference` or `declared by the caller` — because `1.0000` alone cannot distinguish a derived identity from a defaulted one.

**Consequences.** `--scale-ref-span` is required for photogrammetry, so ADR-0019's surface is breaking three hours after it landed. Better now than after a record exists that depends on it.

The PicoGK finding is upstream's, not ours, and we work around it rather than patching the submodule (ADR-0001: geometry algorithms belong upstream). Worth reporting to LEAP 71. If a later PicoGK applies the argument, our transform would double-apply it — so the workaround is pinned to `[2.2.0]` by the same discipline that pins everything else, and the comment names the version and the date it was measured.

Three regression tests now pin that a scaled import is actually bigger, on both paths, and that the paths agree with each other. They are known-answer tests: a sphere twice as big is twice as big. The absent version of this test is why a month passed.

**What this still does not do.** It does not verify that the gauge block was really 10 mm, or that it was in frame, or that the operator measured the right edge. Those remain the author's claims, recorded as theirs. What changed is that the claim now determines the geometry instead of sitting beside it, so a wrong reference produces a visibly wrong mesh rather than a correct-looking record.

## ADR-0021 — Mesh topology is recorded, not enforced

**Date:** 2026-09-11
**Status:** accepted

*Drafted first as "enforce the closed-mesh requirement" and rewritten before merge, after the enforcement broke a working path. The rejected version is kept below as Option 3, because the reason it failed is the useful part.*

**Context.** `ScanImport`'s doc comment has said since 2026-08-15:

> *voxelization requires a closed (watertight) mesh. A leaky scan produces a degenerate field, which the emptiness check catches — repair belongs upstream in the scan app for now.*

Measured 2026-09-11. **All three clauses are false.**

A reconstructed mesh with its lower third deleted — 1,458 boundary edges, a hole spanning the footprint — imported without complaint and produced a cradle:

| input | boundary edges | cradle bbox mm | volume |
|---|---|---|---|
| nearly closed | 662 | 40.78 × 30.56 × 16.79 | 20,545 mm³ |
| lower third deleted | 1,458 | 40.83 × 29.06 × **11.93** | **13,839 mm³** |

A third of the part removed gave a cradle 4.9 mm shorter and 33 % smaller by volume, every gate green, provenance clean. An emptiness check cannot catch that **by construction** — a wrong-but-non-empty field satisfies it. PicoGK was blameless: it faithfully voxelised a mesh describing a shorter object. Nothing asked whether the mesh described the *whole* object.

**Options.**

1. **Leave it.** Rejected: the failure is silent and dimensional.
2. **Refuse above a threshold of boundary edges.** Rejected: the threshold would be invented, and every number picked by judgement that day was either wrong or measuring its own noise.
3. **Refuse anything that is not a closed manifold.** Needs no threshold — `boundary == 0 && non-manifold == 0` is binary. **Implemented, then reverted the same day.** Two measurements killed it:
   - **It rejects normal assemblies.** The KiCad board export used by `examples/platform-walkthrough` is **five loose parts, four of them individually closed solids**, that merely touch. Touching solids share edges, which reads as 1,139 non-manifold edges. OpenVDB unions them correctly — that export had already produced a validated cradle in run 3. The rule rejected a proven, legitimate input.
   - **Some "boundaries" may be artefacts of the weld.** This analyser reports 4 boundary edges on that file; Blender reports 0. Exact-equality welding splits vertices a tolerant weld merges, so on a mesh from a *foreign writer* the count is not trustworthy. The check was validated on a PicoGK-written sphere — same writer, bitwise-identical shared vertices — which is the easy case and not the one that matters.
4. **Measure and record; refuse nothing.**

**Decision.** Option 4. `MeshTopology.OAnalyse` runs at the import boundary and the result travels into provenance as `scan_topology`: boundary edges, non-manifold edges, total edges, welded vertices, `closed_manifold`, Euler characteristic, and the weld method. Nothing is refused.

The distinction option 3 could not draw, and a reader can: **a hole means the field describes whatever the surface encloses, which is not the part; touching solids in an assembly are non-manifold and voxelise correctly.** Those are different facts with the same symptom under a binary rule.

**Two implementation facts that had to be measured.**

*This is topology, not geometry.* ADR-0001 puts geometry algorithms upstream, and that holds — counting faces per edge intersects nothing and meshes nothing. Same category as the ASCII STL parser beside it.

*STL carries no shared vertices, and PicoGK does not weld on load.* Measured on a closed sphere: 44,820 vertices against 14,940 triangles, a ratio of exactly 3.000, with **all 44,820 edges reporting as boundaries**. An index-based check is therefore meaningless on anything loaded from STL. Vertices weld by exact `Vector3` equality — a tolerance would be the hard-coded epsilon CONTRIBUTING rejects — verified on that sphere: 44,820 weld to 7,472, giving zero boundary, zero non-manifold, and V − E + F = 2.

**Consequences.** Nothing that imported before this still imports; the walkthrough is unaffected. The 33 %-wrong cradle remains *possible* — this ADR does not prevent it, it makes it **visible after the fact** in a record that now says the mesh had 1,458 boundary edges. That is weaker than a gate and is what the evidence supports.

**What would justify a gate, and what it would need first.** The weld question is unresolved: until this analyser and a tolerant one agree on a foreign-written mesh, its boundary counts cannot carry a refusal. After that, the open question is which hole *sizes* matter — a hole spanning the footprint is not a 4-edge nick, and no one has measured where between them the answer goes wrong. Both are answerable; neither is answered.

**On the invented surface, which this does not address.** Poisson always closes; `trim` only punches holes in low-confidence regions. The extrapolated underside — +11 % on Z at `trim 5`, 28–51 % on two axes at `trim 0` — is closure no camera observed, and no topology check distinguishes it from observed surface because both are closed. `scan_origin: photogrammetry` (ADR-0019) is already the flag that a mesh may contain surface nobody saw. A field marking *which* surface was invented is not implementable from an STL: the confidence data lives in the reconstruction, not the file.

## ADR-0022 - A thumbnail is a record of pixels, and says so in every copy

**Date:** 2026-09-11
**Status:** accepted. Supersedes the thumbnail exclusions in ADR-0017 and ADR-0018.

**Context.** Twice this repo decided not to render pictures. ADR-0017: *"Thumbnails (BLENDER-INTEGRATION.md option 2) are deliberately not part of this: a record of numbers and a record of pixels are different claims."* ADR-0018 repeated it by reference. Both were right about the risk and wrong about the conclusion, and it is worth being exact about which half survives.

The risk is that a picture invites a verdict it cannot support. A render of a tray looks like the tray; a reader who sees one concludes the part is fine; nothing in the image can distinguish a part in tolerance from one 0.4 mm out, because the eye cannot resolve a tenth of a millimetre and this projection is one fixed direction, so anything hidden behind the part is not in it. That reasoning is not repealed here.

What changed is the alternative. The pictures exist regardless - they get taken in a viewport, cropped into a message, and pasted into a report, with no record of which artifact they show or what produced them. An undocumented screenshot makes exactly the claim ADR-0017 feared, with nothing attached to contradict it. The question is not whether images enter the conversation but whether they arrive carrying their own provenance.

**Is it even reproducible?** Measured before deciding, 2026-09-11, on run 50's artifact, rendered in two separate Blender processes:

| | process A | process B |
|---|---|---|
| IDAT chunks | identical | identical |
| decompressed pixels | `fccaf78e...` | `fccaf78e...` |
| `tEXt Date` | 2026/09/11 22:39:42 | 2026/09/11 22:39:45 |
| `tEXt RenderTime` | 00:00.62 | 00:00.50 |

So the renderer is deterministic and only its metadata is not - a wall clock and a stopwatch. That is the difference between "we cannot honour ADR-0003's determinism here" and "we strip two fields". Determinism is bought by refusing every setting that samples or depends on taste: Workbench rather than Cycles (rasteriser, no sampler, nothing stochastic to seed), `render_aa = OFF` (the one Workbench setting that samples), an **orthographic** camera pointed down a fixed unit vector, centred on the bounding box and scaled to its diagonal times a fixed margin. A perspective camera would make the projection depend on distance, and "frame it nicely" is not a function anyone can re-run.

**Options.**

1. **Keep refusing.** Rejected: it does not stop the pictures, it only stops them being traceable.
2. **Render, and fold the image into the verification record.** Rejected - this is the merge ADR-0017 was protecting against. `odc/verification/0.1` carries a `passed` that means two kernels agreed on numbers. An image sharing that field would inherit the word.
3. **Render as its own record type, carrying its own caveats.**

**Decision.** Option 3. `odc/thumbnail/0.1`, model `blender-thumbnail/0.1`, produced by `render-thumbnail --run <id>`. The record holds the image hash, the settings that produced it, the script's own sha256, the mesh extent and counts - and a `caveats` array, in every copy, saying that this is a picture and not a measurement and naming `verify-artifact` as the thing that makes claims about numbers. There is no tolerance argument, because nothing is being judged.

**Normalisation is a whitelist, not a blacklist of those two keywords.** A future Blender adding a third timestamp under a name nobody predicted would silently break byte-identity under a blacklist. Under a whitelist an unknown ancillary chunk is dropped and the image still decodes, because ancillary chunks are by definition optional. The colour chunks Blender does write - `sRGB`, `gAMA`, `cHRM` - are kept: they change how the pixels are read. The date the render happened is not lost; it is in the ledger row, where a time belongs.

**Human CLI only, for now.** ADR-0017 kept `verify_artifact` off the MCP surface and ADR-0018 put it on, once operator-pinned tolerances meant the agent could not choose its own bar. The laundering risk here is different in kind: there is no tolerance to pin, so there is no equivalent lever. An agent that can render and then describe what it rendered is an agent narrating an image it chose to make, and the caveats in the record do not travel into that narration. The MCP question is left open, as ADR-0017 left it, rather than answered by default.

**The `passed` column, and the option not taken.** The ledger's `passed` is `NOT NULL` (ADR-0006, append-only). A render has no verdict to record, so the honest value would be null. Rejected: expressing one new model's abstention would mean migrating the 75 rows already in the ledger, and the cost lands on the oldest records in the repo to make a picture read better. Instead `passed = true` means *the render completed and the image was stored* - and this is what the column has always been: for an enclosure run it means the validation gate passed, for a cross-check that the claims agreed. The predicate is per-model; the `model` column names which one. This is a weakness in the schema that a thumbnail exposes rather than creates.

**Consequences.** Two records can now exist for one artifact, one about numbers and one about pixels, and it must stay obvious which is which - hence the schema name, the separate model id and the caveats. Blender remains optional: absent, `render-thumbnail` exits 3 and writes nothing, the same "skipped is not passed" rule as `verify-artifact`.

The determinism claim is pinned by a test that renders twice and compares hashes, and it returns early when `ODC_BLENDER` is unset, because CI has no Blender and a check that cannot run must not look like one that passed. That test also asserts the camera's ortho scale is the box diagonal times the margin - if the framing ever stops being arithmetic on the bounding box, "render it again and compare" has stopped being true, and this is where that would be caught.

## ADR-0023 - Material citations take the strict forms

**Date:** 2026-11-07
**Status:** accepted

**Context.** `DataStore` rejected empty citations (ADR-0006) and, since PR #42, citations that reference SiYuan. Anything else passed, so a citation could be a paragraph. OpenPartsCore went strict namespace by namespace and now runs `--strict` everywhere (its PR #14 for `material/`, PR #17 for the rest), using the forms in its `scripts/validate.py`, which follow OpenKnowledgeCore ADR-0001: a citation is a pointer to archived bytes, not prose. Here, the two Creality entries already used `vault:sha256:`; `pla-generic.json` cited the studio research report in a sentence that also carried its `TODO(source)`.

**Options.**
1. Leave ODC loose and rely on review - a free-text citation is invisible until someone tries to follow it.
2. Strict everywhere in one change - `materials` is the only namespace this repo owns (parts come from OpenPartsCore, already strict there), so this is the same as option 3 today.
3. A set of strict namespaces in `DataStore`, starting with `materials`, using a copy of OpenPartsCore's `CITATION_FORMS`.

**Decision.** Option 3. In a strict namespace a citation must match one of `vault:sha256:<hex>(#page=N)`, `repo:owner/name@sha:path`, `ledger:<db>:<id>`, `doi:`, `arxiv:` or `standard:<body> <number>:<year>`; anything else fails load naming the entry. The patterns are copied from OpenPartsCore and must be kept in step with that file. Prose that explains a citation goes in `description`, since `SourceCitation` has no `note` (OpenPartsCore has one, its ADR-0009; nothing here needs it yet). The research report was archived in the OpenKnowledgeCore vault (sha256 `20269f9b...`, unchanged since 2026-07-12) and `pla-generic.json` now cites it by hash.

**Consequences.** `pla-generic.json` keeps its values and its `TODO(source)`, now in the description: pinning the report by hash makes the citation followable, not the values primary. Only a vendor TDS or a ledger measurement discharges it (as ADR-0013 already says). A new strict namespace is one line in `DataStore.StrictNamespaces` plus migrating its entries. ODC's SiYuan check still reads only `citation` and `url`, not every string as OpenPartsCore does; that gap is unchanged here.

## ADR-0024 - A fixture is checked against the part it holds, not against itself

**Date:** 2026-09-26
**Status:** accepted. Consumes OpenPartsCore ADR-0008.

**Context.** Two camera mounts for the LILYGO T-CameraPlus-S3 were printed and neither could be used. camera-mount/0.1 gripped the board's long edges and met the JST connectors at the bottom corners. camera-mount/0.2 held the board by its lens and put a solid base under the USB-C port. Both passed everything this repo had: resolution floor, bounding box, analytic volume, byte-identical rerun. Every one of those compares a fixture with its own parameters. None of them could ask whether the parameters described the board, and the board was described by an outline and a few caliper readings. The vendor STEP had held the connector positions the whole time.

The user's stated goal for the project is exactly this situation: a part with useful features, no usable case or stand models anywhere, and no reliable way to use it without engineering. A system that answers that has to know where the part's features are and prove a fixture leaves them alone *before* anything is printed.

**Options.**
1. More care in the model. This is what v0.2 was, and it failed the same way from the other direction.
2. A per-model clearance list typed into each fixture. That is still the fixture describing the part, and it repeats for every fixture.
3. The part describes itself once, in the registry (OpenPartsCore `features`), and every fixture is checked against that description by one engine-level check.

**Decision.** Option 3: `OpenDesignCore.Fit.AssemblyCheck`.
- **Inputs:** the fixture's voxels, the part's `features` (strict reader: `PartsRegistry.OLoadFeatures`), a `PartPlacement`, a tolerance, and the voxel size. An entry without features is an error, not a clearance.
- **Placement** is a proper rotation restricted to signed axis permutations, plus a translation, usually built as "this part point lands on that fixture point" (`OLanding`). Mirror placements are refused. The restriction keeps every box a box, so the check is exact. A general rotation waits for a fixture that needs one.
- **What counts as a violation:** every item is a keep-out. Every known access volume is also a keep-out: the item's face extruded along its direction by its depth. Each is placed, shrunk by the tolerance, voxelised in the fixture's library and intersected with the fixture. Any remaining volume is a violation. Contact and access are reported separately, with volumes.
- **Tolerance is a distance and an input.** It is never defaulted, and it must span at least two voxels, or the check refuses (like a resolution floor). Surfaces closer than the tolerance count as touching. That is how a slip-fit bore passes and a base the USB body sinks 0.6 mm into does not.
- **What fails the check besides a collision** (`BPassed` is false):
  - an access volume whose direction or depth the registry marks unknown, unless the caller names that item in an explicit acceptance list, which is recorded;
  - an item under two voxels thick, which cannot be voxelised faithfully (run finer).
- **What is reported but does not fail it:**
  - items too thin for the full shrink, checked with a smaller one that keeps two voxels, each listed with the shrink actually used;
  - the registry's `not_modelled` gaps, which are carried into every result verbatim.
- **Wired in:** `CameraMountRun` runs the check after `Validate` and before anything is written, and throws `AssemblyCheckFailedException` naming every violation. On a pass, the whole result goes into the sidecar under `assembly_check`. `run-camera-mount` requires `--tolerance-mm` and reads the registry with `--parts`.
- **Proof, retroactively** (`tests/reference/RetroactiveFixtureCheckTest.cs`):
  - v0.1, rebuilt test-only from a56a7ac, is rejected for contact at CN1 and CN2 (and at SW2, CN4, CARD1 and others it would also have met).
  - v0.2 is rejected for contact at USB1, CN1 and CN2.
  - Any USB-C plug body at all, down to the shortest length the check can resolve, is an access violation at USB1.
  - A positive control (the same fixture with the board raised clear) has no contact violations.
  - Every case holds under both candidate lens faces and a ±2 mm lens offset. Those two values are not yet measured, and a conclusion that depended on them would fail one of the cases.
  - The PicoGK behaviour the check depends on is measured, not assumed: intersection volume against the analytic overlap, non-mutation of the operands, and a clipped `voxLatticeBeam` giving a flat-ended cylinder.

**Consequences.**
- camera-mount/0.2's run now refuses, correctly. Its geometry tests moved to the model. The run's byte-identity and sidecar tests return with the first version that passes, which needs the lens position measured (`LensAxisFromLowXEdgeMm` and `LensOnLowZFace` are null until then, and the run says so).
- The check is only as good as the features, and the vendor model omits the camera module and the display. The result says so every time rather than letting "no violations" stand for "fits".
- Unknown access depths block a pass until someone measures them or explicitly accepts them. That is friction on purpose: the USB port was exactly such an unknown.
- Every future fixture generator gets this check by calling one function with a placement it already knows, which is where "reliable" comes from.

## ADR-0025 - The agent may propose a print; it may not choose where the proposal goes

**Date:** 2026-12-09
**Status:** accepted; the bullet on *what a caller that still sends `studioUrl` gets* is superseded by ADR-0029 (the decision itself stands). Extends ADR-0018's reasoning from a tolerance to an address; ADR-0009 (propose only) stands unchanged.

**Context.** `handoff_to_studio` took `studioUrl` as a parameter, defaulting to `http://localhost:8770`, and sent `GET /api/state` and `POST /api/propose` to whatever the caller named. The caller of an MCP tool is a language model, and a model that has read untrusted text (a datasheet, a web page, an issue comment) can be steered by it. So that text could choose which server receives a `print_start` proposal carrying a design hash and a G-code filename. Measured 2026-12-09 through the protocol (`StudioAddressTests`): on `main` at `7ca37a8`, a loopback listener named by the caller received both requests and its confirmation id came back as the proposal id. ADR-0009 keeps approval with a human at the studio. It does not help when the "studio" is not the operator's.

ADR-0018 settled the same question for a number: the agent may ask for the measurement, the operator sets the bar. An address is the same kind of value. It says where an effect lands, and whoever picks it decides which approval queue, if any, the effect meets.

**Options.**
1. Keep the parameter and validate it (loopback only, or an allow-list). The caller still picks among addresses, and the allow-list is configuration anyway, so this is option 3 with extra surface.
2. Keep the parameter and refuse any value other than the configured one. The parameter is then useless, and it invites the next caller to try.
3. Remove the parameter. The operator pins the address in the server's environment as `ODC_STUDIO_URL`, read the way `ODC_BLENDER` is. Unset, it means today's loopback default.

**Decision.** Option 3.
- `ODC_STUDIO_URL` is read per call by `StudioConfig.StrFromEnvironment`, before anything is staged. Unset or empty means `http://localhost:8770`.
- Set, it must be an absolute `http` or `https` address with no credentials, query or fragment. Anything else is a refusal naming the variable. It **never** falls back to the default: an operator who set it meant some other address, and the default would be a wrong destination no one chose.
- The tool's signature is `(runId, stageDir, gcodeFilename)`, and a test asserts exactly that list, as ADR-0018's test does for `verify_artifact`. Adding an address or program path later means breaking a test whose comment names this ADR.
- **What a caller that still sends `studioUrl` gets** (measured, ModelContextProtocol `[2.2.0]`): the SDK drops an argument the tool does not declare before binding. So the tool cannot see it, and cannot refuse it by name. The call proceeds to the configured studio, and the named address receives nothing. The result now carries `studio_url`, the address actually used, so the drop is visible to the caller instead of silent. If a later SDK refuses unknown arguments, the protocol test's first assertion fails and says so.
- The command line keeps `--studio`. A person at a terminal is the operator (`Program.cs`, `handoff` and `compensate --propose-to-profile`). Neither is reachable from an MCP tool.

**Consequences.** An operator whose studio is not on `localhost:8770` now sets one variable in the server's environment (for Oh-Ben-Claw, the `[[mcp.servers]]` entry) instead of relying on the agent to pass the address every time. The general rule this applies: *a value that names a program to run or an address to send to is pinned by the operator in configuration, never supplied by the caller.* `ODC_BLENDER` already met it; this brings the only address on the surface into line. No credential travels with the handoff today, so the exposure was the proposal's content and the confirmation id, not a secret. That would change the day one is added, which is why this is decided before then.

## ADR-0026 - The printer fit gauge: three ladders on one clearance schedule, read against real parts

**Date:** 2026-12-15
**Status:** accepted. Adds `printer-fit-gauge/0.1`; `lens-fit-gauge/0.1` stays as it is, a ladder of bores for one lens.

**Context.** OpenBuildCore's machine record version 1 (its ADR-0011, commit `8bbbb8ac`, `schema/machine.v1.schema.json`) has a `fit` block. One entry is keyed by material, nozzle diameter, layer height and `orientation` (`xy`, `xz` or `yz`: the plane the fitted cross-section was printed in) and holds six measurements: `outer_offset`, `inner_offset` (printed size minus modelled size across the feature), and a `clearance` for each of `press`, `snug`, `sliding` and `loose` (the gap per side drawn in the model that gave that grade; negative is an interference). No file holds a measured entry, and nothing in this repository printed a part that those six numbers can be read from. The models that need them take a clearance per side as an input and say they do not know where it came from (`webcam-stand/0.1`, the four scan-bench parts).

**Decision.**

1. **One plate, columns, one schedule.** Column `n` (0 at the tight end) stands for one clearance per side, `c_n = clearance_start + n * clearance_step`. A negative start gives interference columns, which is what a press fit needs. Every ladder on the plate uses the same `c_n`, so a reading is a column number and a ladder name, and the column number alone gives the clearance.

2. **Three ladders, each against a real part the user holds.**

   | Ladder | Feature in column `n` | Drawn size | The user tries |
   |---|---|---|---|
   | hole | round through-hole | `probe_pin_diameter + 2 c_n` | a real cylinder: a screw, a pin, a rod |
   | notch | notch open to the plate's top edge | `probe_plate_thickness + 2 c_n` wide | a real plate edge: a board, a plug's flat |
   | peg (optional) | round peg standing on the plate | `probe_hole_diameter - 2 c_n` | a real hole: a mounting hole, a nut, a bearing |

   The notch is open so a board of any width fits in it. The probe sizes are measurements of the user's parts and there is no default set, the rule `webcam-stand/0.1` set: a defaulted pin diameter is a pin nobody measured. `measured_from` is required and recorded.

3. **A column is labelled by a count, not by text.** Column `n` carries `n + 1` round through-dots in rows of three, the tally `lens-fit-gauge/0.1` uses (its 2.0 mm dots were read on a print, ledger run 86). At a 0.4 mm nozzle embossed digits a few millimetres high are not dependable, and a dot is the same in every orientation. The ladders need no label: a hole, a notch and a peg cannot be taken for each other.

4. **A reference pair for the two offsets.** At the end of the plate, a square window and a square tongue of one drawn width, `reference_width`. A caliper's inside jaws read the window and its outside jaws read the tongue. The pair is small on purpose: an axis scale error of 0.1 % moves a 10 mm reading by 0.01 mm, so what the caliper sees is the offset, not the scale, which the machine record's `axis_calibration` owns.

5. **Orientation is an input and is the entry's key.** `xy` prints the plate flat. `xz` and `yz` stand it on its bottom edge with a foot under it, notches opening upward, so the holes, notches, window and tongue have their cross-section in the named plane. The peg ladder is refused in `xz` and `yz`: a peg would be an unsupported horizontal cylinder. That is reasoned, not printed.

6. **Reading to field.**

   | Field of the fit entry | Reading | Arithmetic |
   |---|---|---|
   | `clearance.press`, `.snug`, `.sliding`, `.loose` | the tightest column of one named ladder in which the real part gives that grade | `value_mm = clearance_start + n * clearance_step` |
   | `inner_offset` | caliper across the window in both in-plane directions, `m_u` and `m_v` | `value_mm = (m_u + m_v) / 2 - reference_width` |
   | `outer_offset` | caliper across the tongue, `m_out` | `value_mm = m_out - reference_width` |

   The clearance is the drawn gap per side between the printed feature and the **measured** size of the real part. That is the figure a model input wants: `webcam-stand/0.1` draws its notch as clip width plus the clearance each side. `how_measured` names the ladder, the part and what was done; the grades' tests are in `examples/printer-fit-gauge/README.md`, because OpenBuildCore's record names the four grades and does not say what tells one from the next.

   With no caliper, a rigid part of known diameter brackets the inner offset: if it enters hole `n` and not hole `n - 1`, the hole's offset lies between `-2 c_n` and `-2 c_(n-1)`, so `inner_offset` is `-(2 c_n - clearance_step)` give or take `clearance_step`. `lens-fit-gauge/0.1` was read this way (0.25 mm undersize, give or take 0.13, run 86). It is coarser than a caliper and `how_measured` must say which was used.

7. **The resolution floor is measured, not carried over.** `lens-fit-gauge/0.1` takes a quarter of the step between bores. Here the floor is `min(2 * clearance_step, smallest feature / 8)`. The first term keeps the voxel no larger than the difference between neighbouring columns' drawn sizes; the second is the scan-bench parts' eight voxels across a hole, which keeps the open-hole gate's probe four voxels wide. Measured on 2026-12-15 (PicoGK 2.2.0, Windows x64) on the mesh, since the mesh is what is exported: a gauge with a 0.1 mm step and sizes chosen off the voxel grid (pin 6.03, plate edge 3.07, hole 8.0), built at its 0.2 mm floor and at half of it. A hole's or a peg's diameter is twice the mean distance of the mesh's vertices from its axis; a notch's width is the distance between its two walls.

   | Voxel, mm | Holes 5.83, 6.03, 6.23, 6.43 | Notches 2.87, 3.07, 3.27, 3.47 | Pegs 8.2, 8.0, 7.8, 7.6 |
   |---|---|---|---|
   | 0.2, the floor | 5.8267, 6.0268, 6.2269, 6.4270 | 2.8700, 3.0700, 3.2700, 3.4700 | 8.1976, 7.9976, 7.7975, 7.5975 |
   | 0.1 | 5.8292, 6.0292, 6.2292, 6.4293 | 2.8700, 3.0700, 3.2700, 3.4700 | 8.1994, 7.9994, 7.7994, 7.5994 |

   At the floor the worst departure is 0.0033 mm, a thirtieth of the step, and the holes and notches of an `xz` and a `yz` gauge come out the same. `GaugeAtItsFloorKeepsEveryRungApart` is this measurement as a test; it allows a quarter of the step and requires each hole and notch to be larger than the one before. Two things about the measurement are worth keeping. The first attempt inferred each size from the volume missing in a small box around the feature. It read a 2.8 mm notch as 2.769 mm and failed the test; at the same voxel it was off by up to 0.14 mm depending on where the box's own faces fell, while the mesh's walls did not move, so it was the ruler that was wrong and it was dropped. And the first test values (a 2.8 mm notch at a 0.2 mm voxel) put every flat wall on a voxel plane, the one place where a careless build and a careful one agree, which is why the sizes above are not round. A finer floor would buy nothing a printer can show and cost triangles: a 100 x 40 x 3 mm plate with eight holes was 1.8 million triangles at 0.1 mm and 7.2 million at 0.05 mm, so about 29 million at the 0.025 mm that the quarter-step rule would ask of a 0.05 mm step.

**What the gauge cannot measure.**
- Scale and skew. They are `axis_calibration`'s, and an offset read here is only an offset if that calibration has been verified.
- Shrinkage as a property of the material.
- A round outer feature in `xz` or `yz`, and an outer feature across the layers: the tongue is read along the plate's length only.
- The two in-plane directions separately, as far as the record goes. In `xz` and `yz` the window's width lies along the layers and its height across them, under a bridge; the caliper reads both and the entry has one `inner_offset`. The mean of the two goes in `value_mm` and both readings go in `how_measured` (Benji's choice, 2026-12-15, over recording the reading further from the drawn width). It is the rule the shrinkage reader already uses for X and Y. A mean hides which direction is the tight one, so a part that must enter an upright hole wants the two readings, not the field.
- Whether a clearance carries over to another material, nozzle, layer height, orientation, feature size or week. Each print answers for its own key and its own probe sizes.
- A printed part mated with another printed part. The ladders are read against real parts; a printed pair's gap differs by the two offsets.
- Anything about a print it was not given: the model draws the gauge and knows nothing of the slicer's settings, the first layer's squash (which narrows the bottom of an `xy` hole), or the seam.

**Consequences.** The gauge is one print per fit entry. A reading is tied to its run by the provenance sidecar, which lists every column's clearance and drawn sizes, so the arithmetic above can be redone from the record. The link from a stored fit entry to a model's clearance input is not built here. (ADR-0027 builds it, for one model.)

## ADR-0027 - A model's clearance comes from one named fit measurement or from a typed number, never both and never a neighbour

**Date:** 2026-12-16
**Status:** accepted. Builds the link ADR-0026 left out, for `webcam-stand/0.1` only.

**Context.** ADR-0026 gave the print that a machine's fit entry is read from. OpenBuildCore's machine record version 1 (its ADR-0011; read here at `f3398d0f`, `schema/machine.v1.schema.json`) keeps the entries: per machine, a `fit` array of entries keyed by `material`, `nozzle_diameter_mm`, `layer_height_mm` and `orientation`, each holding two offsets and four clearance grades (`press`, `snug`, `sliding`, `loose`), each of those null or a measurement with `value_mm`, `how_measured`, `measured_on` and `valid_until`. On this side, `webcam-stand/0.1` takes `GripClearanceMm` as a typed number, and its sidecar has said since the model was written that the gap "should come from a fit record" and that the model "does not know where its value came from". Nothing joined the two: a number read off a gauge reached a model only by being typed again, and a run could not say which measurement it was built from.

No real machine record holds a measured fit entry. In OpenBuildCore's `example/machines.json` at `f3398d0f` every machine's `fit` is null or, on the version 0 record, absent. So this link is built and measured against a fixture record whose `how_measured` says it is synthetic. Nothing here has been tried against a printed gauge, and no stand built this way has met a webcam.

**Decision.**

1. *One model first.* `webcam-stand/0.1`, whose clearance is one number with one meaning (the gap each side between clip and cheek). `MachineFitClearance` is not specific to it, and no other model is wired: a second one is its own change, with its own answer to which grade and which plane its joint is.
2. *The run names the entry in full.* Machine id, material, nozzle diameter, layer height, orientation and grade are all required, and none is filled in. The model does not know which printer the stand will be made on, which way up, or how firmly the clip should sit; a caller that does not know either has not got a measurement to use. Numbers are matched as OpenBuildCore's `fit_lookup` matches them, within 1e-9.
3. *No usable measurement is a refusal, and the refusal names what the record does hold.* An unknown machine, a version 0 record, a `fit` of null, no entry for the key, a grade that is null, two entries with one key, a key the schema does not have, and a record version this reader does not know each stop the run with their own sentence. The run never takes the nearest entry. In particular an entry measured in `xy` is not used for a stand printed in `xz`: ADR-0026's reason for keying by orientation is that the two planes do not print alike, and the refusal says so when the record holds the same material, nozzle and layer height in another plane.
4. *Exactly one source.* A run takes its clearance from a typed number or from the record. Both together are refused, because a sidecar that held two would leave which one built the part to be guessed; neither is refused, because there is no default clearance. `WebcamStandRun.Execute` also refuses a measurement handed to it beside a `GripClearanceMm` that is not that measurement's number, so the recorded source is the number the geometry used.
5. *An expired measurement is refused, against a day the caller states.* The caller gives `asOf`; the measurement is expired when `asOf` is after `valid_until`, which is the last valid day, as in OpenBuildCore. Nothing here reads the clock: a run whose result depended on the day it was made would not be the same run twice, and the non-negotiable is that the same inputs give the same bytes. A day before the measurement's `measured_on` is refused too (Benji's choice, 2026-12-16): a run cannot use a measurement that had not been made, and the usual cause is a wrong year in one of the two dates. This is the one place the reader is stricter than OpenBuildCore's `fit_lookup`, which compares the day with `valid_until` only and calls such a measurement valid.
6. *A linked run records the measurement; a typed run records what it always did.* The sidecar's `inputs` gain a `grip_clearance_fit` block on linked runs only: `machine_id`, `machine_schema_version`, `machines_file_sha256`, the four parts of the key, `grade`, `value_mm` as the record writes it, `how_measured`, `measured_on`, `valid_until` and `as_of`. The second caveat changes on a linked run to say where the gap was read from and what the link cannot check. A typed run's sidecar is unchanged, so runs recorded before this decision and typed runs after it still agree byte for byte.
7. *The machines file is named by a path under the server's working root.* `run_webcam_stand` takes `fitMachinesPath` and resolves it with the guard every other path parameter uses. An absolute path and a path that leaves the root are refused. An environment variable was the alternative; a parameter keeps the choice of record in the recorded call, and the guard keeps it inside the store.

The clearance must be above zero for this model. A `press` measurement is a true record and may be zero or negative; the run refuses it with the grade and the number, as the model refuses a typed one.

**What was measured.** With the fixture record, at a 0.25 mm voxel and the stand's stated test values (clip 30.00 mm):

| run | clearance | notch drawn | notch measured in the exported STL |
|---|---|---|---|
| typed | 0.5 mm | 31.00 mm | 30.944 mm |
| linked, record says 1.5 mm | 1.5 mm | 33.00 mm | 32.943 mm |

The two STL files were read back from disk and the notch measured in each; the difference is 1.999 mm against 2.000 drawn. A linked run and a typed run with the same number (0.6 mm, and 0.3 mm through the MCP tool) give the same STL hash and different sidecar hashes. Two linked runs of one record give the same sidecar hash. Three entries of one record (`xz` snug 0.3, `xz` loose 0.6, `xy` snug 0.2) give three STL hashes.

The fixture was checked with OpenBuildCore's own tools, read-only, at `f3398d0f` against OpenPartsCore `2271b0d6`: `scripts/validate.py` reports it valid, and reports four problems on a copy with one `valid_until` moved before its `measured_on`, so the validator does read the block. `scripts/machines.py fit` returns the numbers this reader returns for the same keys, says `unmeasured` where this reader refuses, and says `EXPIRED` from the same day.

**What the link cannot check.**
- That the stand is printed on that machine, in that material, at that layer height, that way up. The key is the caller's statement.
- That `asOf` is the day the run is made. A day inside the validity window makes a lapsed measurement usable; it is recorded, so a reader of the sidecar sees it.
- That the measurement suits the joint. The record keeps one clearance per grade, and the gauge has three ladders (hole, notch, peg) and reads them against parts of one size. Which ladder and which part a number came from is in `how_measured` only; the run copies that sentence into the sidecar and the tool's answer and cannot judge it. A clip in a notch is closest to the notch ladder.
- That the record is true. The file is named by its SHA-256, which says which file was read, not that anyone measured what it says.
- That the file is a valid record. This reader refuses what it needs and cannot read; OpenBuildCore's `scripts/validate.py` is the validator, and a record that fails it in a field this reader does not use is not refused here.

**Consequences.** The sidecar block's field names and the tool's nine parameter names are now read by callers, so they are expensive to change. A second reader of OpenBuildCore's record exists in this repository beside `MachineCalibration`; when the record's schema moves, both move, and both refuse an unknown key by name so that a moved schema stops a run instead of being half-read. `run_webcam_stand` keeps every geometry figure required and gains nine parameters that may be left out, each defaulting to null and none to a number. No command line verb is added: the stand has none (ADR-0026 says why). A model with more than one clearance, a fit between two printed parts, and the offsets (`outer_offset`, `inner_offset`) are not read by anything yet.

## ADR-0028 - The module plate: posts drilled against a board's registry outline, read strictly, from the command line or over MCP

**Date:** 2026-12-20
**Status:** accepted.

**Context.** OpenPartsCore keeps, for four module boards, an `attributes.pcb_outline`: the board's bounding box and its mounting holes, each with a drill size and whether it is plated, and a citation of the board file the figures were read from (the four records last changed at `a64a2d5`; read here at `24e42ac`). Nothing in this repository read that block. The one model that holds a board, the scan bench Pi plate, takes the board's hole pattern as typed numbers. This change is row N2 of the electronics studio's plan in OBC Master: a printed plate that a module board screws onto, drilled where the registry says the board's holes are.

**Decision.**

1. *Benji's three choices.* Each of the board's holes gets a post with a clearance bore through the post and the plate, for a screw held by a nut under the plate; the nut is not modelled. The plate has no holes of its own for fixing it to anything else. The model runs from the command line (`run-module-plate`) and over MCP (`run_module_plate`).
2. *The outline is read strictly, or not at all.* `PartsRegistry.OLoadPcbOutline` takes a part id that must match `namespace/name` in lower case to the end of the string (`\z`, so a trailing line break is not a name), and refuses, each with its own sentence: no file, an id that does not match, no `pcb_outline`, a frame other than the one sentence this reader understands, a key it does not know (in the block, a hole or the source), a side not above 0, no holes, a drill not above 0, `plated` not true or false, a hole not wholly inside the outline, two holes that overlap, no source, and a citation that does not name an Eagle `.brd` file. The last is about direction. The frame reads the board from the top as its file draws it; Eagle draws y upwards, as the plate's y runs, and KiCad draws y downwards, so a KiCad outline read in the same frame would give a mirrored plate that looks right. All four records cite `.brd` files. A record from another tool waits until its frame says which way its y runs.
3. *Over MCP the registry is the server's.* `run_module_plate` takes a part id and reads it from the registry the server already uses for `list_parts` (`ODC_OPENPARTSCORE`, else the sibling `OpenPartsCore`). This departs from the wording of the option Benji picked, which had the tool take a registry path under the path guard. The sibling registry is outside the working root, so the guard would refuse the one registry there is, and a caller that cannot name a file cannot point the tool at one it wrote. The command line takes `--parts`.
4. *Figures that make no plate are refused before anything is built.* Every figure is required on both surfaces and none has a default (ADR-0003 for the voxel size). Refused: a plate thickness, post height, post diameter or screw diameter not above 0; a margin below 0 or not a number; a clearance not above 0, because a bore the screw's own size is a press fit this model does not claim to make; a bore not narrower than the post; a screw wider than any hole's drill; a post no wider than any hole's drill, which the board would slide down; a post reaching past the plate's edge; and any figure that is not a finite number. Two posts that touch are allowed: every bore is cut after every post is placed, and the run checks each bore open.
5. *The run records the board as it read it.* The sidecar's `pcb_outline` block holds the frame, the outline, every hole, the source, the SHA-256 of the registry file's bytes and the registry's commit (`unresolved` when the folder is not a checkout). Registry figures are written in .NET's round-trip form, not rounded to the three places a typed figure gets, so the sidecar holds what the file held. The derived block gives the bore, the post wall, each post's centre, the outer size and the resolution floor.
6. *The run checks what it made.* After the build: the bounding box, each bore open, and material in each post's wall at mid-height. A probe that finds a bore closed or a post missing fails the run with the place named.

**What was measured.** On a test board of 30 by 20 mm with three holes and its fourth corner empty, at the 0.5 mm floor: a post stands at each hole and none at the empty corner, so a plate mirrored in either axis fails; a pin the screw's size passes each bore from the plate's underside to the post's top, and a pin one voxel wider than the bore does not; two runs give the same bytes. With OpenPartsCore checked out, the reader accepts all four registry outlines (3, 4, 4 and 4 holes), and the SparkFun BME280 plate has posts at the three corners its board has holes at and none at the fourth. `ModulePlateVolumeTest` holds the voxel volume to a closed form at 0.50 and 0.25 mm; the figures are in `tests/reference/README.md`.

**What the plate cannot check.**

- That the board file is the board in hand. A revision may move a hole. The first print is checked against the board.
- A plated hole's finished size. Plating narrows the hole, and the screw is checked against the drill.
- What stands under the board. The post height must clear the board's underside parts, and no record holds their heights (each record's note says `TODO(source): height`).
- The nut, a seat for it, the plate's strength, and any orientation but flat.
- Where the clearance came from. It is a typed number; ADR-0027's link to a machine's fit entry is not wired to this model.

**Consequences.** The sidecar's `pcb_outline` field names and the tool's eight parameter names are now read by callers, so they are expensive to change. `ScanBenchRun.ORun`, `StrMm` and `StrF4` are internal, so this run and the scan bench's four share one path to the artifact, the sidecar and the ledger. A second reader of OpenPartsCore beside `PartsRegistry.Load` exists; when the `pcb_outline` block moves, both sides move, and this one refuses an unknown key by name so that a moved schema stops a run instead of being half-read. The command line's `--parts`, `--artifacts` and `--ledger` are paths and have defaults; no figure does.

## ADR-0029 - An MCP call that names an argument the tool does not have is refused before the tool runs

**Date:** 2026-12-20
**Status:** accepted. Supersedes one bullet of ADR-0025 (what a caller that still sends `studioUrl` gets); ADR-0025's decision, that the caller cannot choose the address, stands.

**Context.** ModelContextProtocol `[2.2.0]` binds a call's arguments to the tool method's parameters by exact name, and drops every other name without a word. Measured 2026-12-20 over stdio on the server built at `f480eb9`:
- `run_enclosure` with `clearance_mm: 0.9` returned the same artifact hash as the call with no clearance at all. With `clearanceMm: 0.9` it returned a different one. No error either time.
- `list_parts` with `includeReason: true`, `include_reasons: true` or `IncludeReasons: true` returned the answer without reasons, the same length as the call with no argument. `includeReasons: true` returned the longer one.
- `list_models` with `bogus: 1` answered as usual.

A run made at a default the caller did not ask for, reported as a success, is the silent degradation this repository does not allow. The spelling is easy to get wrong here: `list_models` reports each model's parameters under the names a run records in provenance (`clearance_mm`), and the tools take the same values as `clearanceMm`.

A tool method cannot make this check. By the time it runs, the SDK has dropped the names it did not bind (ADR-0025 measured the same thing for `studioUrl`).

**Options.**
1. Leave it, and describe the argument names more loudly. The caller is a language model; a description lowers the rate and does not remove the wrong run.
2. Accept other spellings as the same argument. The server would then read names its schema does not publish, and two spellings of one name in a single call would need a rule for which wins.
3. Refuse, in a request filter, any name the tool's published input schema does not declare. Measured on the same library: a call-tool filter (`WithRequestFilters`, `AddCallToolFilter`) is handed the caller's raw argument names and the matched tool, whose `ProtocolTool.InputSchema` is the schema `tools/list` publishes; an `McpGuardException` thrown there reaches the caller as an error result whose text is the SDK's "An error occurred invoking '<tool>': " followed by its message.

**Decision.** Option 3, as `McpArgumentNames.WithDeclaredArgumentNamesOnly`, registered in the server's `Program.cs`.
- The declared names are the keys of the schema's `properties`. The check and the published contract are one list. A test asserts that every tool's schema lists exactly its method's parameters, in order, so the list cannot drift from what the SDK binds.
- Names are compared exactly, as the SDK compares them. `PartId` is refused where `partId` is declared.
- The refusal names the tool, the unknown names (sorted, at most eight, each cut to 64 characters and written as a JSON string), and the tool's own names, and says that nothing was run.
- A refusal offers a declared name only when it is the unknown one in another spelling: equal once `_` and `-` are removed and case is ignored, and only when exactly one declared name matches. Nothing nearer is offered. `run_scan_bench_pi_plate` declares `boardHolePitchXMm` and `boardHolePitchYMm`, one letter apart, and a caller that follows a wrong guess puts its value in the neighbouring argument.
- No name is exempt. `handoff_to_studio` with `studioUrl` is refused by name, and neither the named address nor the configured studio is contacted and nothing is staged. This replaces ADR-0025's bullet, under which the name was dropped and the call went on to the configured studio. That bullet's reason, "the tool cannot see it, and cannot refuse it by name", is true of the tool and not of a filter.
- `list_models` keeps its `parameters` as they are: they are the keys a run records in its provenance, and changing them here would not change the arguments a tool takes. Its description now says so and points at each tool's schema. The other-spelling offer is what bridges the two.
- A call to a tool the server does not have is left to the SDK, which answers "Unknown tool".

**What this does not check.**
- A missing required argument. That call still gets the SDK's sentence "An error occurred invoking '...'." with no reason (measured: `run_enclosure` with only `part_id` and `voxel_mm`, before this change). With this change that particular call is refused by name first; a call that simply leaves a required argument out is not (measured on the server with this change: `run_enclosure` with only `partId` got the same bare sentence).
- An argument's value or type. Each tool checks its own.
- Names inside an argument's value. No tool takes an object today.
- No schema carries `additionalProperties: false` (measured on the fourteen tools the server lists without the verify tool), so a client that validates before sending is not told. The refusal is the server's.

**Consequences.** A caller that sends a name the tool does not declare is now refused where it used to be answered. That is a breaking change for any such caller, and the one it is meant to make: a call whose unknown name stood for a declared argument was already running with a default in place of the value it sent, and one whose unknown name stood for nothing had that value dropped unread. A tool that gains a parameter the caller does not supply (a cancellation token, the server, a progress sink) would appear in neither the schema nor a call, so the check is unaffected, and the schema test would need that parameter excluded by name. Renaming an argument now turns every caller's old spelling into a refusal instead of a silent default, so a rename is visible on the first call.

## ADR-0030 - A command's words are read against the options it declares, and anything else is refused before the command runs

**Date:** 2026-12-21
**Status:** accepted. Extends ADR-0029's rule from the MCP server to the command line; the two share one spelling rule.

**Context.** Each of the thirteen commands in `Program.cs` read its own words. Eleven used the same loop, which took the words two at a time as a name and a value, kept the last value given for a name, and never looked at an odd last word. `handoff` had its own loop, which made any `--name` followed by another `--name` (or by nothing) a flag. `validate-data` looked only for `--parts`. No command knew which names it reads: a name nothing asked for stayed in the dictionary unread.

Measured on `main` at `a202f17`, `run-calibration-block --instrument-accuracy-mm 0.02 --voxel-mm 0.2` with one addition, each in an empty folder. The plain run makes a 40.00 x 60.00 mm block, artifact `sha256:b74407de`; `--x-mm 30` makes a 30.00 mm one, `sha256:f2aa11ee`.
- `--xmm 30`: exit 0, the 40 mm block, `b74407de`. The width asked for was dropped.
- `--x-mm` as the last word: exit 0, the 40 mm block.
- `--x-mm 30 --x-mm 50`: exit 0, a 50 mm block (`sha256:13e64367`).
- `--x-mm 30 stray`: exit 0, the 30 mm block. The last word was never read.
- `--artifacts --ledger`: exit 0, and the artifact was written into a folder named `--ledger`.

Read from the code and not run, because the run would have contacted a studio: `handoff --run 1 --stage s --offline yes` stored `offline` as a value, the command asked whether `offline` was among its flags, and it was not, so the handoff was a live one. A misspelt `--offlin` ended the same way.

A run made at a default the caller did not ask for, reported as a success, is the silent degradation this repository does not allow, and it is the same fault ADR-0029 closed for the MCP server.

**Options.**
1. Leave the loops and add an unknown-name check to each command. Thirteen lists to keep beside thirteen sets of reads, and the other faults (a value missing, a name twice, a stray word) stay.
2. Take a command line library. It would bring its own rules for `=`, abbreviations, `--` and help text, and change messages the tests and callers already read, for a program whose whole grammar is "a name, then its value".
3. One reader, `CommandOptions`, holding one table: for each command, the options that take a value, the flags that take none, and whether a folder may come first. Every command reads its words through it.

**Decision.** Option 3.
- The table is the only list. A test holds it equal to the usage text, command by command, so a name cannot be declared and not documented, or documented and not declared. A second test reads `Program.cs`: every command block calls the reader, every declared name is read somewhere in its block, and no block reads a name its command does not declare. The second half matters as much as the first, since a declared name that nothing reads would be accepted and ignored, which is the fault over again.
- The reader stops at the first fault, writes one line that says what the fault is and that nothing was run, and the command returns 2, before a model runs, a file is opened or a studio is contacted. The faults:
  - a name the command does not declare. The line names the command, the word given, and the command's own options.
  - a name given twice. The loop kept the last, so a caller could not tell which of two values a run used.
  - a value option that is the last word.
  - a value that begins with `--`. A name that swallowed the next name as its value is how `--artifacts --ledger` made a folder. A negative number begins with one dash and is a value.
  - a word that is no option, wherever it stands. `validate-data` alone takes one, the data folder, as its first word.
- `handoff` declares `--offline` as a flag. A word after it is refused ("--offline takes no value"), where it used to turn the flag into a value and the handoff into a live one.
- A refusal offers a declared name only under ADR-0029's rule: the unknown name is that name once `_` and `-` are removed and case is ignored, and exactly one declared name matches. `run-camera-mount` declares `--barrel-diameter-mm` and `--bore-diameter-mm`; a nearer guess than that is not offered. The rule and the way a given word is shown (as a JSON string, cut at 64 characters) now live in `NameSpelling`, which the MCP server's check calls too, so the two cannot drift.
- `--name=value` is not a form this program reads. Where the part before `=` is a declared name, the refusal says to write the name and its value as two words, or, for a flag, that the flag takes no value.
- Names are compared exactly. `--X-MM` is refused, with `--x-mm` offered.
- A command refuses an option that the line in hand would not use, in the three cases where a review of this change found one accepted and unused. The table says which names a command has. It cannot say which of them one line will use, because `compare` is two forms under one name, so the command asks the reader (`BRefusedAsUnused`) and returns 2 before anything runs. Each case was measured on the build before the refusal was added, with the base block as the design and as the scan (`compare` at a voxel size of 0.2 mm, `run-cradle` at 0.3 mm): the line with the option gave the same exit code, the same number of files and the same printed lines as the line without it, once the line that numbers the run and the two `Disposing Library` lines are set aside.
  - `compare --measured` with `--scan-origin`, `--scale-ref` or `--scale-ref-span`. These describe the mesh given to `--scan`.
  - `compare --scan` with `--nominal-step-z-mm`. That is the shelf's nominal height, for four readings given to `--measured`.
  - `run-cradle` and `compare --scan` with `--scale-ref-span` and no `--scale-ref`. The span is carried by the reference, so with no reference it went nowhere. The check comes after the scale reference's own, so photogrammetry with a span and no reference is still answered by the older refusal ("Photogrammetry is scale-free by construction").

**What this does not check.**
- Whether a value is one the command can use, and whether a required option is present. Each command still does that, with its own messages; a number goes through `NumberOptions` and the voxel size through `VoxelOption`.
- Whether an option is used on the path a command takes, beyond the cases named here: the three in the decision, and the four below. The test above finds each declared name somewhere in its command's block, not on every path through it, and no test lists the paths. The four were read from the code and left as they were by the first change; **the note of 2026-12-21 at the end of this record refuses them too**:
  - `compare` with both `--instrument-accuracy-mm` and `--scan-accuracy-mm`: the instrument's is used whichever form the line takes.
  - `compare --measured` with three readings and `--nominal-step-z-mm`: the nominal height is used only with four.
  - `compensate` with `--machines`, `--machine-id`, `--gcode` or `--studio` and no `--propose-to-profile`: all four are read only when a proposal is asked for.
  - `handoff --offline` with `--studio`: an offline handoff contacts no studio. (`--print` or `--upload` with `--offline` already fails, in the handoff itself: exit code 1, after the stage folder is written.)
- There is no per-command help. `run-enclosure --help` is refused as an unknown option, and the refusal lists the command's options.
- There is no `--` word to end the options. A value that really begins with `--`, such as a folder of that name, is written with a path in front (`./--ledger`).

**Consequences.** A command line that used to run with a word ignored is now refused. That is a breaking change for any such caller, and the one it is meant to make: the measured cases above each exit 2 and write nothing with this change, and the two valid runs give the same artifacts as before (`b74407de` and `f2aa11ee`). The command lines this repository's own documents, examples, scripts and CI workflow show were checked against the table by script: 28 command lines were looked at, and none gives a command an option it does not declare. The script flagged five of them, none a fault: one is `dotnet run --project`, where `--project` is `dotnet`'s own option, and four are wiki sentences that name `compare --declared-accuracy` to say no such option may exist. The three path refusals were measured the same way: each of the six lines that used to run with the option ignored now exits 2 and writes nothing, and the three lines without it print what they printed before. A second script looked for a written `compare` or `run-cradle` line that one of the three would refuse, in the tracked files outside `external/` whose names end in `.md`, `.ps1`, `.yml`, `.yaml`, `.sh`, `.py`, `.txt`, `.json` or `.cs`, reading each mention of either command with the seven lines after it: it found none (what it matched is prose in the changelog and in an older record, and the new tests). No tracked file of another kind names either command. A line that a program builds as it runs was not looked for. A caller that repeated an option to override an earlier one (a wrapper that appends) must now build the line with the option once. Adding an option to a command is now two edits that the tests hold together: the table and the usage text, plus the read.

**Note, 2026-12-21: the four cases left above are refused too** (Benji's choice). Measured on the build before this note, at `a76c7e4d`: a stepped block's comparison (voxel size 0.2 mm) with either form and both accuracies, a three-dimension comparison with a nominal shelf height, a `compensate` with each of the four options in turn and no profile, and an offline handoff with a studio address. Each of those eight lines gave the same exit code (0), the same printed lines and byte-identical files (the ledger, a database, not compared) as the line without the option, once the numbers of the run and the handoff and the `Disposing Library` lines are set aside. Now each exits 2 and writes nothing, and the lines without the option write the files they wrote before, byte for byte.
- `compare` given both accuracies refuses `--scan-accuracy-mm`, on either form. Either one alone is still read on either form.
- `compare --measured` with three dimensions refuses `--nominal-step-z-mm`. This is asked once `--measured` is parsed, since the number of dimensions is not known before, so a `--measured` that cannot be parsed keeps its own refusal and exit code 1. The number of dimensions decides, not the number of repeated readings in one.
- `compensate` with no `--propose-to-profile` refuses `--machines`, `--machine-id`, `--gcode` and `--studio`.
- `handoff --offline` refuses `--studio`. `--print` or `--upload` with `--offline` still fails in the handoff itself, as above.
- The advice `handoff` prints when the studio does not answer (ADR-0033) now reads "Start studio-core, or rerun with --offline, and without --studio, --upload or --print, to record a staged-offline handoff." A caller who gave `--studio` and only added `--offline`, as the old words said, would meet the new refusal.
- The MCP tools do not change: none of them takes these pairs through the command line's reader.
- Written command lines were searched for the options of the four cases, in this repository, in OBC Master and in the other components at the commits OBC Master pins. OpenCaptureCore (not checked out) and OrcaSlicer_AS (its size) were not searched. No line found is one the four refuse: `examples/calibration-loop` gives the shelf height with four dimensions and the studio's options with a profile, and `examples/platform-walkthrough/run.ps1` hands off offline with no address. This is still a breaking change for a caller elsewhere that passed one.
- One more was found by the review of this note, by reading and not run, and is left as it is: `run-camera-mount` and `run-sensor-node-enclosure` take in `--accept-unverified-access` the id of an item whose access is known, or that has none to check, and do nothing with it. Only an id that names no item is refused. The artifact's `access_accepted` does not list such an id, so the record claims no acceptance, but the caller is not told.
- Any further such path stays unchecked: no test lists the paths.

## ADR-0031 - A refused MCP call tells the caller why, a missing required argument is named, and the cradle's clearance takes no default

**Date:** 2026-12-21
**Status:** accepted. Closes the first case ADR-0029 lists under "What this does not check", a missing required argument; ADR-0029's decision stands. Extends ADR-0030's refusal of a span with no reference from the command line to the MCP tool.

**Context.** The SDK (`ModelContextProtocol`, pinned `[2.2.0]`) copies an exception's message into a tool's error result only when the exception is an `McpException`. Any other exception reaches the caller as "An error occurred invoking '<tool>'." and the reason goes to the server's log, which the caller does not read. The newer tools each catch their own model's refusals and rethrow them as `McpGuardException`. `run_enclosure` and `run_cradle`, the two oldest run tools (both of 2026-08-15), have no catch around their run, and `list_parts` has none around the registry.

Measured on `main` at `e052b57` through the built server over stdio, with the registry at OpenPartsCore `0bfbf05a`. "The bare sentence" is the SDK's sentence above with nothing after it.
- `run_enclosure` with `wallMm: -1`: the bare sentence. The command line, given `--wall-mm -1`, prints "ClearanceMm must be >= 0 and WallMm > 0."
- `run_enclosure` with `voxelMm: 3.0`: the bare sentence. The command line prints "enclosure-shell/0.1: voxel size 3 mm exceeds the resolution floor 1.2 mm for a 2.4 mm wall." and the rest of that refusal.
- `run_cradle` with `wallMm: -1`, and with a voxel size of 0.5 mm against a floor of 0.4 mm: the bare sentence, both times.
- `run_cradle` with a mesh file that is not there: the bare sentence.
- `list_parts` with no registry where the server looks: the bare sentence.
- `run_enclosure` with no `partId`: the bare sentence. The log holds the SDK's own "The arguments dictionary is missing a value for the required parameter 'partId'."
- `run_cradle` with no clearance: a cradle at 0.40 mm, artifact `sha256:93569612`. The command line's `run-cradle` took 0.30 mm when `--clearance-mm` was absent (read from the code at `e052b57`, `FSingleOr("clearance-mm", 0.30f)`), and on the same scan 0.30 mm makes `sha256:1c4a6072` (measured on the MCP route at `e052b57` and on the command line with this change). So one scan with nothing said about clearance made two different cradles, by route. The sidecar records the clearance used and not that nobody chose it.
- `run_cradle` on a `metrology-scan` with `scaleReferenceSpan: 5` and no `scaleReference`: a cradle, the same artifact as without the span. With a reference and `scaleReferenceSpan: -3`: the same artifact again, because the tool read a span of zero or less as no span.

**Options.**
1. A catch in each tool that lacks one. Three tools today (`run_enclosure`, `run_cradle` and `list_parts`); the next tool written has to remember it, and a registry failure has to be caught in every tool that loads one.
2. One call filter on the server that passes the reason for a named list of exception types, for every tool.
3. Pass every exception's message. The caller would also be shown the text of faults that are not refusals (a null reference, a JSON conversion error that names no argument), worded for nobody.

For a missing required argument: name only the first one missing, or all of them in one sentence. For the clearance: keep the two defaults, make them equal, or take none.

**Decision.**
- Option 2. `McpRefusalReasons.WithRefusalReasons` adds one call filter. An exception that leaves a tool call and is an `ArgumentException`, `ResolutionFloorException`, `GeometryValidationException`, `DataValidationException` or `ImportValidationException` is rethrown as an `McpGuardException` with the same message and the original exception as its inner one, so the caller reads the reason and the server's log still names the type that was thrown and its throw site. These are the types the models, the registry loader and the scan import throw for a request they will not carry out. Any other type keeps the SDK's sentence.
- The tools' own catches stay as they are: a test that calls a tool method directly does not pass through the filter.
- A call that leaves out an argument the tool's schema lists as required is refused before the tool runs, in the same filter that refuses an unknown name (ADR-0029), with every missing argument in one sentence: "run_enclosure needs partId, voxelMm, which the call did not give. Nothing was run: a required argument takes no default." An unknown name is answered first, since its answer may name the argument the caller meant. A test holds each tool's `required` list equal to its method's parameters with no default.
- `run_cradle` and `run-cradle` take no default for the clearance. The MCP tool's `clearanceMm` is a required argument; the command line refuses a line without `--clearance-mm` with exit code 2 and writes nothing. The clearance sets the fit and enters the cradle's resolution floor, `min(wall / 2, clearance)` when the clearance is above zero and `wall / 2` at zero, so it is the caller's to state, as the voxel size is (ADR-0003).
- `run_cradle` takes `scaleReferenceSpan` as a number or nothing. A span with no `scaleReference` is refused with its own sentence; a `photogrammetry` scan with no reference keeps the older refusal it already had, which is answered first. A span given with a reference is validated as given, so zero or less is refused ("A scale reference's measured span must be positive") where it used to be dropped.

Measured with this change, over stdio with the same registry: each of the first six cases above returns its reason after the SDK's prefix; `run_cradle` with no clearance is refused by name; with `clearanceMm: 0.4` it makes `sha256:93569612` and with `0.3` `sha256:1c4a6072`, and the command line makes the same two artifacts for the same two values; the span with no reference and the span of -3 are both refused and no run is recorded. The server's log for a passed refusal names `McpGuardException` and, under it, the type that was thrown (`ResolutionFloorException`, `ArgumentException`, `ImportValidationException` in the three cases read).

**What this does not check.**
- A value of the wrong type, or `null`, for an argument. `run_enclosure` with `voxelMm: "abc"` still gets the bare sentence (measured with this change). The SDK's exception there is a `JsonException` whose message names a byte position and no argument, so passing it on would not tell the caller which value to fix.
- Whether the caller can put a passed refusal right. A `DataValidationException` for a registry or a data folder that is not there is the server's setup, not the request; it is passed so the caller can say what is wrong instead of trying other arguments.
- An exception type that is not on the list. `MachineFitException`, `HandoffException` and `CrossCheckException` each have a catch in the tool that calls the code throwing them; a tool added later that throws a new type must catch it or add the type here.
- Whether an `ArgumentException` was thrown as a refusal. The framework throws the same type for its own misuse, and that message would be passed too. The tools that already had a catch passed the type whole, so this is the rule they had, now applied to every tool.
- `run_enclosure`'s clearance, which keeps its default of 0.30 mm on both routes: one value, stated in the tool's description, and not part of this decision.
- `scanOrigin` on `run_cradle`. It is described as required and has an empty default, so it is absent from the schema's `required` list; the tool's own refusal lists the origins to choose from, which the general sentence would not.

**Consequences.** Three kinds of call that used to run are now refused, and each is a breaking change meant to be one: `run_cradle` or `run-cradle` with no clearance (a caller that relied on a default now states it; `examples/platform-walkthrough/run.ps1` already did); `run_cradle` with a span and no reference; and `run_cradle` with a reference and a span of zero or less, including a caller that sent `0` to mean "no span", which now leaves the argument out. A reason that is passed on can carry an absolute path on the server's machine: "Scan file not found" names the full path of the mesh it looked for, and the registry and data refusals name the folders they looked in. The caller is the local assistant on the same machine and the command line prints the same sentences, so that is accepted here; a server offered to a caller on another machine would have to revisit it. A tool that gains a required parameter needs nothing more: the schema lists it and the filter names it.

## ADR-0032 - A provenance sidecar's commit is the one the build was made from, on both routes

**Date:** 2026-12-21
**Status:** accepted.

**Context.** Every provenance sidecar has a `commit` field, and the rule it serves is that an artifact carries the commit of the tool that made it. The two routes filled it in differently, and neither from the tool. The command line ran `git rev-parse HEAD` in the folder the shell was in when the command was started (`StrGitCommit` in `Program.cs`, called at twelve places) and wrote `unknown` when that failed. The MCP server wrote the fixed word `mcp` at ten places: nine run tools in `OdcTools.cs` and `verify_artifact` in `OdcVerifyTools.cs`.

Measured on `main` at `3b8349bf`, with one Release build and `run-calibration-block --voxel-mm 0.2 --instrument-accuracy-mm 0.02` writing to a new artifacts folder and ledger each time:

- Started in this repository's folder: commit `3b8349bf2457c82abf1f6d8a39cfd7d85dd918ee`, sidecar `sha256:c2a447a0`.
- Started in the folder of a repository that holds this one as a submodule: commit `34d70cef2fbe39d986f8157d73432962cfdb23e1`, which is that other repository's commit, sidecar `sha256:66f29be3`.
- Started in a folder that is in no repository: commit `unknown`, sidecar `sha256:362bf9a5`.
- The three runs wrote the same STL, `sha256:b74407de`.
- `run_cradle` through the MCP server, for a scan at 0.3 mm with a clearance of 0.4 mm, wrote `"commit":"mcp"`, sidecar `sha256:f6cbb06c`.

So the field named whatever was checked out where the caller stood, the second case recorded a commit that does not exist in this repository, and nothing a sidecar from the MCP route said identified the source it came from.

The build already carries the answer. Read in the installed SDK (10.0.301): `Microsoft.Build.Tasks.Git.targets` sets `SourceRevisionId` from the checkout, and `Microsoft.NET.GenerateAssemblyInfo.targets` appends it to the assembly's informational version after a `+`, unless a project turns that off. No project file here sets either. Measured: an assembly built in a checkout reads `0.1.0+` and the 40 characters of HEAD, a build after HEAD has moved reads the new commit, and a build of a copy of the tree with no `.git` reads `0.1.0`.

**Options.**
1. Keep asking git when a run starts, in the program's folder in place of the shell's. It needs git on the path, the program's folder is no checkout once the build is copied, and it answers what is checked out now, not what was built.
2. Read the commit the build was stamped with.
3. Option 2, and a new field that names the route. The same run would then write different provenance bytes by route, and a reader comparing two sidecars would have to know to skip it.

For a build that carries no commit there are two answers: refuse to run, or run and record that the commit is unknown.

**Decision.**
- Option 2. `BuildCommit.StrCurrent` reads the informational version of the core assembly once and returns the text after the first `+` when it is a commit by the rule `GitHead` already uses for the parts registry (40 hexadecimal characters, returned in lower case), and `unknown` otherwise. Both routes pass it: the twelve places in `Program.cs` and the ten in the MCP server. `StrGitCommit` is deleted, so the command line starts no process to fill the field.
- A build that carries no commit runs, and its sidecars say `"commit":"unknown"` (Benji's choice, 2026-12-21). That is the word the command line already wrote, and a build from a source archive stays usable. A reader that needs a commit must treat `unknown` as none.
- No route field (Benji's choice, 2026-12-21). From one build, the same run writes the same provenance bytes over MCP and on the command line.
- The schema stays `odc/provenance/0.3`: the field's name and type are unchanged, and no value it can now hold is one it could not hold before.
- The run classes keep `strCommit` as a required argument. The commit is still an input the caller states, and the tests go on passing their own.

Measured with this change, with one Release build made in a checkout at `3b8349bf`: the calibration block run above, started in the same three folders, records `3b8349bf2457c82abf1f6d8a39cfd7d85dd918ee` each time and writes one sidecar, `sha256:c2a447a0`, with the same STL as before. `run_enclosure` over stdio for `electronic/esp32-s3-wroom-1` at 0.5 mm and `run-enclosure` on the command line with the same part, voxel size, data folder and registry, started in a folder that is in no repository, write the same artifact (`sha256:9d586f2d`) and the same sidecar (`sha256:3a9be66b`), with that commit in it. `run_cradle` and `run-cradle` for the scan above, with the same voxel size and clearance, write the same artifact (`sha256:93569612`) and the same sidecar (`sha256:91b4e90e`). Two tests hold the sidecars of an enclosure pair and of a cradle pair to equal bytes, with the command line started in a temp folder: inside the checkout, a command line that asked git again would get the build's own commit and pass. Each was seen to fail with the older behaviour put back: both when every command line call asked the current folder for its commit, and the cradle one when the server's cradle call wrote `mcp`. Another test fails when the build's stamp differs from the checkout's HEAD.

**What this does not check.**
- Uncommitted changes. The stamp is HEAD and says nothing about the working tree: the measurements above were made with this change still uncommitted, and they carry `3b8349bf`. A sidecar's commit means "built from a tree at this commit, possibly modified".
- A stale build. The stamp is written when the assembly is compiled. A binary built before HEAD moved, and run after, records the commit it was built at, which is the true one for that binary. The test that compares the stamp with HEAD fails on a run with `--no-build` after HEAD has moved, until the next build.
- The SDK on other machines. The stamp was read in SDK 10.0.301 on one Windows machine. If a later SDK stops writing it, sidecars say `unknown` and that test fails in a checkout.
- Whether the commit is on the remote. A build from a local commit, or from the merge commit CI makes for a pull request, records a commit that may be on no branch.
- A route field's use. A reader can no longer tell from a sidecar which route made it.
- Equal bytes for every tool. The pair of routes was measured for the enclosure and the cradle, and tests hold those two pairs. Four other MCP tests check the commit field of the webcam stand, the printer fit gauge, the four scan bench parts and the module plate. Ten of the twelve command line calls have no test that reads the field: the calibration block's was measured as above, and the others pass the same value by the same expression. `verify_artifact` (it needs Blender) was not run on either route.
- A repository whose commits are not 40 characters. `GitHead.StrIfSha`, the rule the parts registry's commit already goes by, takes 40 hex characters, so a 64-character commit after the plus sign is recorded as `unknown` (a test row holds that). What the SDK stamps in a SHA-256 repository was not read.

**Consequences.** A sidecar from the MCP route no longer says `mcp`, so the provenance hash of a run made through the server differs from the hash the same run got from an older build; the artifact's hash does not. Sidecars already in a store are not rewritten, and the ones from the MCP route keep the word. A command line run started outside the checkout, which used to record `unknown` or another repository's commit, now records the build's, and one started inside it records what it did before when the build is current. No code in this repository reads a sidecar's `commit` to decide anything. A build made outside a checkout records `unknown` on both routes, where the command line used to record whatever git reported in the shell's folder.

## ADR-0033 - The MCP server refuses a row limit it will not honour, and a failed handoff says what it left behind

**Date:** 2026-12-21
**Status:** accepted.

**Context.** Three places where a call was changed, or its caller misdirected, without the reply saying so.

*The row limit.* `list_runs` described its argument as "Maximum rows to return (default 20)." and passed it through `Math.Clamp(limit, 1, 200)`. Measured on `main` at `589a4d20`, over stdio, against a ledger of 205 runs (ids 1 to 205):

| `limit` sent | Rows returned | First id | Reply length | Marked an error |
|---|---|---|---|---|
| none | 20 | 186 | 5,821 | no |
| 0 | 1 | 205 | 292 | no |
| -5 | 1 | 205 | 292 | no |
| 1 | 1 | 205 | 292 | no |
| 200 | 200 | 6 | 58,103 | no |
| 201 | 200 | 6 | 58,103 | no |
| 500 | 200 | 6 | 58,103 | no |

A caller that sent 500 got 200 runs and nothing that said five were left out; a caller that sent 0 got one. The reply is a bare array, so it has no place to say the limit was changed. `McpGuard`'s own comment says of its limits that they "are refusals, not clamps"; this one was a clamp, written in the tool and not in the guard.

*The advice.* `handoff_to_studio` calls `StudioHandoff.Execute` and passes a `HandoffException`'s message to the caller. When the studio did not answer, that message ended "Start studio-core, or rerun with --offline to record a staged-offline handoff." The tool has three arguments, `runId`, `stageDir` and `gcodeFilename`, and always passes `bOffline: false`. So an MCP caller was told to use an option it cannot give.

*The staged files.* `Execute` copies the STL and its sidecar into the staging folder before it contacts the studio, and writes the handoff row last. Every failure in between leaves the two files in place and no row in the ledger, and no failure message said either.

Writing tests for the third point showed that the proposal step could fail in ways that were not a `HandoffException` at all, which is the only type the handoff code on either route catches. Measured on `main` at `589a4d20` with the tests' in-process stub studio answering `POST /api/propose`:

- `200` with `{}`: a `KeyNotFoundException`.
- `200` with `{"confirmation_id":7}` or `[]`: an `InvalidOperationException`.
- `200` with an empty body or the word `accepted`: a `JsonReaderException`.
- `200` with `{"confirmation_id":""}`: no exception. The handoff was recorded with an empty proposal id.
- The connection closed with no answer: an `HttpRequestException`.

In each of those the request had been sent, so the studio may hold a proposal this side has no id for.

**Options.**

For the limit:
1. Keep the clamp and state it in the description. The reply still does not say when it happened.
2. Clamp and report it in the reply. The reply stops being a bare array, which breaks every caller that reads it.
3. Refuse a limit outside the range.

For the advice:
1. One sentence worded to fit both routes. It can name neither `--offline` nor the tool, so it helps neither caller.
2. The handoff states the fact as its own exception type, and each route adds its own sentence.
3. The MCP tool edits the command line's text out of the message. It breaks without notice the next time the text is reworded.

For the staged files:
1. Delete them when the handoff fails. A behaviour change, and a second failure path to get wrong.
2. Say they are there.
3. Record a failed handoff in the ledger. A new status for every reader of the ledger to learn.

**Decision.**
- The limit is refused (Benji's choice, 2026-12-21). `McpGuard.CheckRowLimit` holds the range, 1 to `NMaxListRows` (200), and `list_runs` calls it before the ledger is opened. The refusal reads "limit must be from 1 to 200; the call gave 500. Nothing was listed." The argument's description states the range and that a value outside it is refused; the tool's description says the reply holds at most `limit` runs, the newest, and does not say how many the ledger holds. The reply stays a bare array.
- Advice per route (Benji's choice, 2026-12-21). `StudioUnreachableException`, a `HandoffException`, carries the fact: "AdvancedStudio unreachable at" the address, with the reason. The command line catches it and adds "Start studio-core, or rerun with --offline to record a staged-offline handoff.", the words it had (reworded the same day; see ADR-0030's note). The MCP tool catches it and adds "The operator starts studio-core; this tool has no offline mode. Call again when the studio answers."
- A failure after staging says what it left (Benji's choice, 2026-12-21). One catch in `Execute`, around every step from the offline check to the last proposal, appends a last sentence to each `HandoffException`, so a step added later that fails as one gets it too. The ledger write comes after those steps and has its own ending. Nothing else about staging changes: the files stay, and the check that refuses `--print` or `--upload` with `--offline` still runs after the copy. The sentence claims only what this side knows:
  - Nothing proposed (the offline check, an address that is not http or https, a state check with no answer or with an answer that is not success), or the studio refused the proposal with a 4xx status: "The STL and its sidecar are staged at" the path, "but no handoff was recorded and nothing was proposed."
  - The upload was accepted and the print refused: "...but no handoff was recorded. The studio accepted upload proposal" and its id; "it did not accept the print proposal."
  - A proposal was sent and not confirmed: "...but no handoff was recorded; whether the studio holds that proposal is not known here." After an accepted upload it names that proposal's id and says the same of the print.
  - Every step succeeded and the ledger row could not be written: "The handoff could not be recorded in" the ledger's path, with the database's reason, then the staged sentence and what the studio accepted ("The studio accepted upload proposal" and its id "and print proposal" and its id, or either alone), or "and nothing was proposed."
- Beyond the three choices, and in the spirit of the third: every way the proposal step fails is now a `HandoffException`. A proposal is "not confirmed" when the studio answered a success status without an id (no `confirmation_id`, one that is not a string, an empty or blank one, an answer that is not a JSON object), when it answered a status that is neither success nor 4xx (a 5xx, or a redirect that was not followed), and when it did not answer. Such a status reads "Studio answered the print_start proposal with status 503", not "rejected". An answer without an id is reported as "Studio answered the print_start proposal (200) without a confirmation_id" followed by the answer. An empty id no longer records a handoff.
- Three more, found by the review of this change:
  - An address that is not absolute http or https is refused, after the copy: "The studio address 'localhost:8770' is not an absolute http or https address." Measured before: `foo` and an empty address left `HttpClient` as an `InvalidOperationException`, `localhost:8770` and `ftp://localhost:8770` as a `NotSupportedException`, and the handoff command caught neither. Only the command line can send one; the MCP route checks its address when it reads it (ADR-0025).
  - A studio that answers the state check with a status that is not success is no longer reported as unreachable. The message is "AdvancedStudio at" the address "answered the state check with status 503, not success.", a plain `HandoffException`, so neither route adds advice to start a studio that is running.
  - A ledger row that cannot be written (`SqliteException`) is a `HandoffException` with the ending above. Before, it left as the database's exception with nothing to say what the studio held.

Measured with this change, the same ledger and the same seven calls over stdio: limits 0, -5, 201 and 500 each come back marked as an error with the refusal after the SDK's prefix ("An error occurred invoking 'list_runs': limit must be from 1 to 200; the call gave 500. Nothing was listed."). The calls with no limit, 1 and 200 return replies equal to the ones before, compared as text by script. The ledger still holds 205 runs afterwards.

**What this does not check.**
- `handoff_to_studio` against a studio. The tool was not called on a running server, because it always contacts the studio at the operator's address. What it does is held by tests only: against the in-process stub, and against `http://127.0.0.1:1`, where nothing listens.
- The studio's side of a status code. That a 4xx means nothing was registered, and that a 5xx may mean something was, rests on what the codes mean. AdvancedStudio's own handling was not read.
- What a retry does. A second call stages the same two files again and proposes again. If the first proposal was registered after all, the studio then holds two. Nothing here withdraws a proposal.
- An accepted upload left behind. When the upload is accepted and the print fails, the upload proposal waits in the studio with no row in the ledger. The message now names its id; that is all.
- How many runs there are. `list_runs` reaches the newest 200 and has no way to ask for older ones or for the count.
- A limit of the wrong type. A limit sent as text or as a fraction is refused by the SDK before the tool runs, with the SDK's bare sentence (ADR-0031).
- Other messages that name a command line option. The offline check's text names `--print`, `--upload` and `--offline`; it is reached only with `bOffline: true`, which the MCP tool never passes. Messages elsewhere in the core name options too. A reader traced the sixteen other such texts in the core outside `Program.cs`, found by searching for `--` before a lower-case letter. Two reach an MCP caller, both from `run_cradle`, and neither is changed here: a photogrammetry scan with a scale reference and no span is told about `--scale-ref-span`, where the tool's argument is `scaleReferenceSpan`; a split that leaves no block is told "Raise --split.", where the argument is `splitFraction`. The other fourteen are in classes the reader found no tool calling, and a search of the MCP project finds none of those classes named there. A text whose option name is built from pieces would not have been found. (Later on 2026-12-21 both were changed, with every reason that named a C# property: a reason from a model both routes reach gives both spellings, one from a model only MCP reaches names the MCP argument. See the changelog.)
- Where the address is read. It is read after the copy, so a command line call with an address that is not http still stages the two files. Reading it before staging would change what a failed call leaves, and was not done.
- Other failures of the copy and the ledger write. Only a `SqliteException` from the last write becomes a handoff failure, and the test makes one with a trigger, not with a full or read-only disk. A failure of the copy itself (an `IOException`, say) leaves as it did, with whatever it managed to copy.
- A proposal sent twice. Against the stub, on Windows, a proposal whose connection is dropped with no answer is sent once; a test holds that count. Whether `HttpClient` re-sends one in other conditions was not examined.
- The path's form. Over MCP the staged path in the message is absolute, as the `staged_path` of a successful call already is.

**Consequences.** A `list_runs` call with a limit outside 1 to 200 used to run and is now refused. That is a breaking change for a caller that sent a large number to mean "all", and the one it is meant to make. These message texts changed, for any caller that matched on them: the unreachable message has the staged sentence before its advice, on both routes; a rejected proposal and the offline check end with the staged sentence; "Studio response to ... lacked confirmation_id." is gone; a proposal answered with a 5xx status reads "Studio answered the ... proposal with status 503" where it read "Studio rejected the ... proposal (503)"; a state check answered with a status that is not success no longer reads "AdvancedStudio unreachable", and on the command line it loses the `--offline` hint with it. A studio that answers a proposal with an empty id, which used to yield a recorded handoff with no proposal id, now yields a failure and no row. On the command line each of these failures is a `HandoffException`, which the handoff command catches: it prints the message and returns 1. That is measured for two of them, the unreachable studio and the address that is not http, by tests that run the command line's entry point; for the rest it is read from the code.

*2026-12-21: the same address on `compensate`.* `compensate --propose-to-profile` passed `--studio` on as typed too, and `CompensationRun.StrPropose` caught only `HttpRequestException` and `TaskCanceledException`. Measured before the change: `localhost:8770` and `ftp://localhost:8770` left as a `NotSupportedException` and `studio.lan` as an `InvalidOperationException`, which the command does not catch, after it had printed the record's hash. `StrPropose` now reads the address after its three gates (the verdict, the machine, the material) and before the client is made, and refuses with the handoff's sentence and the ending its unreachable refusal already had: "The compensation record is written; only the proposal did not reach the studio." The record is written before `StrPropose` runs, so a failed call leaves what it always left, as above. The test and the sentence are one definition, `StudioAddress`, in the core assembly, which also holds the default address `http://localhost:8770`: the command line used it written out twice, and the MCP server's `StudioConfig.StrDefaultUrl` is now that constant, so the two routes cannot default to different studios. Not changed: `StudioConfig`'s own stricter test (no credentials, query or fragment) applies to the operator's variable only, and the command line still sends an address with any of those as typed.
