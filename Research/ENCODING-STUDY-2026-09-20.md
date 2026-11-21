# BFSKA Encoding Study

## Integration Follow-Up

The encoder is now integrated into normal exports. See TESTING.md for the final
validation. A real-source export caught a numerical cancellation issue in the
shared extrema solver: a tiny cubic term could hide the interior peak of a
nearly quadratic curve. This was fixed before releasing the integrated build.
The initial analytic acceptance results below are superseded by the new run.

Final totals: 318 animations, 7,293,028 -> 6,538,628 bytes, 10.3441% reduction.
46,997 assertions, 2,828,506 continuous source intervals, 6,473,772 independent
SDK sample comparisons, and 6,809,472 option comparisons passed. No game test
has been performed. The remainder of this document describes the initial study.

## Scope

Fresh exports from the user's A, B, N, R, V, W FBX packs, using the saved bone
and translation exclusions. 318 animations, 23,049 stored curves.
Rotation fitting tolerance stayed at 0.003 degrees; translation at 0.0001
source units. Scale export was disabled in these real-source tests.
No production writer changes, game pack edits, or Toolbox edits were made.
The BOTW loop catalogue/UI change is separate and is included in the app build.

## Actual Export Sizes

These are totals of actual standalone v10 BFSKA files, not estimated payloads
and not compressed BFRES pack sizes.

| Encoding | Bytes | Reduction from current writer |
| --- | ---: | ---: |
| Current cubic writer | 7,293,028 | baseline |
| Analytic-error key packing | 7,145,084 | 2.03% |
| Analytic packing plus per-curve linear/cubic selection | 6,538,620 | 10.34% |

| FBX | Animations | Current bytes | Experimental bytes |
| --- | ---: | ---: | ---: |
| A | 104 | 987,882 | 932,954 |
| B | 46 | 1,048,536 | 954,384 |
| N | 85 | 2,420,858 | 2,096,018 |
| R | 33 | 1,558,708 | 1,413,404 |
| V | 8 | 45,136 | 45,136 |
| W | 42 | 1,231,908 | 1,096,724 |

1,275 curves used smaller packed types. 9,099 curves used linear storage.
77 animations did not shrink; none grew. Key times/counts, names, bone count,
loop state, base values and transform flags were not intentionally changed.

Examples:
- Nml_Move_Run: 25,536 -> 20,024 bytes.
- Random_Nml_Wait_RelaxUpper: 166,766 -> 156,206 bytes.
- RaumiGolem_Rideon_WaitRaumiGolem_Ed_F: 66,976 -> 53,496 bytes.

## Why This Works

The production writer always emits four coefficients per key, including straight
segments. Native linear storage uses two. The experiment selects it only when
the entire curve fits the existing packing error budget and the aligned payload
is smaller. It does not replace arbitrary curved motion with linear motion.

Current packing sums absolute coefficient errors. This bounds error safely but
can be unnecessarily pessimistic. The experiment checks the actual difference
polynomial at its endpoints and derivative roots, including intervals created
by float-rounded frame times, before selecting a smaller representation.

Changed candidates must fit the existing additional packing budget:
0.001 degrees for rotation, 0.00001 units for translation, 0.000001 for scale.
These budgets are separate from curve-fitting tolerances.

## Verification and Limits

All 1,272 files (318 animations x current v10, experimental cubic v10,
experimental mixed v10, current v5) exported and reloaded.
Checked animation metadata, bone flags, curve types, key types, all frame/key
arrays, scales and offsets. Evaluated continuous piecewise polynomial errors
against freshly fitted FBX source curves, not previously quantized game exports.

Maximum final packing discrepancy from the fitted source:
- Rotation: 0.001001279 degrees.
- Translation: 0.00000998234 units.

The tiny rotation excess comes from unchanged baseline curves retained as a
fallback, whose float conversion is covered by the production verifier's slack.
New candidate curves were required to pass the strict budget including float
time effects. This suggests improving the end-to-end error accounting too.

This run did not independently re-evaluate the Autodesk SDK graphs or perform
world-space skeleton/foot-contact comparisons. Existing reader validation is
documented in TESTING.md. No in-game compatibility claim is made for the new
linear/packing output. The scale branch needs dedicated real-scale FBX tests.
The production Evaluate method currently assumes cubic keys and must be updated
alongside the writer before mixed curve types are enabled there.

## Other Opportunities and Constraints

1. **Byte-cost-aware fitting.** The fitter minimizes key count, not serialized
   bytes. A few more keys with small coefficients can beat fewer keys that
   require float coefficients. Future fitting should compare complete packed
   candidates under one total error budget, rather than assume fewer keys wins.
   Not measured by this experiment.
2. **Repeated arrays.** The experimental files contain 205,712 bytes of duplicate
   aligned frame-array payload and 13,696 bytes of duplicate key-array payload
   within individual animations. These are estimates of potential sharing, not
   an implemented saving. Sharing requires serializer, relocation, import/save
   persistence and game tests; standalone compaction alone can be lost when
   another tool rebuilds the BFRES.
3. **Constants are already handled.** No unnecessary one-key curves remained in
   this sample. 10,646 bone-animation records contained only base transforms.
   Those records are not inherently unused: they can deliberately hold a pose.
   Dropping them requires a bound reference skeleton and knowledge of blending.
4. **Identity is not always absence.** Removing zero rotation/unit scale or a
   constant translation can change inheritance, partial-body blending or scale
   compensation. Do not strip such tracks solely because their graph is flat.
5. **Frame storage.** Byte and fixed-point frame encoding are already used when
   exact. Decimal10x5 values immediately above 1023 deserve a boundary test:
   the current writer uses a conservative <=1023 test. Do not round fractional
   frames without charging the resulting motion error to the same budget.
6. **Timing and metadata.** Duration currently follows surviving channel keys.
   Removing the only track that reaches a take boundary can shorten a clip;
   test this separately against the authored FBX take span. BOTW contact User
   Data is copied as-is, so retiming/reversal needs semantic metadata checks.
   These are source-review risks, not demonstrated failures in the 318 files.
7. **Motion-space validation.** A small local Euler error does not guarantee a
   small world-space hand/foot displacement across a long bone chain. Before
   widening tolerance, add skeleton-aware checks and loop-seam checks. Retain
   winding information for rotations instead of blindly normalizing angles.
8. **End-to-end precision.** Fitting, float conversion, time conversion and
   quantization each contribute error. Production reload verification samples
   nine points per segment; the experiment's analytic interval check is a
   stronger validation path for introducing more compact representations.

## Versions

v5.0.3 is the BOTW Switch target; v10 is the TOTK target.
The referenced serializer changes animation headers at v9 and adds 16 bytes
per bone-animation record for per-bone User Data references. The older top-level
animation header costs 16 additional bytes, so the tested 61-bone exports were
960 bytes smaller as v5 than v10 with the same curve payload.

That is a layout difference, not better motion compression. Do not use the wrong
version to save space. Both versions support the curve storage types examined.

## Next Implementation Order

First introduce analytic post-serialization validation and tests for cubic,
linear, quantized, fractional-time, loop-boundary and scale curves. Then integrate
byte-cost selection and run mixed-type exports in game. Keep array sharing and
skeleton-dependent track omission separate from that first change.

## Reproduction

The isolated harness is BfskaEncodingStudy.cs in the Codex workspace, not compiled
into the app. Run it with Creator's Release directory, a new output directory and
the FBX filenames. It uses the user's saved filters without changing settings.
Run it again with the same output directory and --tables for duplication estimates.
The workspace bfska-encoding-study directory contains results.json, summary.json,
table-duplication.json, the settings snapshot and all four exports per animation.

No Float_Glide animations were included or classified as custom by this study.
