# Initial Validation

## FBX worker

`Tests/run-tests.ps1 -FbxPath <file.fbx>` checks that only the child loads the
Autodesk SDK, a rejected take does not corrupt the next read, and disposing the
reader terminates the child. The existing option comparisons run through the
same worker. Use an FBX with a keyed skeleton and at least one child bone.
To check interactive cancellation, start loading a second large FBX, cancel it,
and export from the original. Closing the editor should leave no worker behind.

## Native BOTW Wii U (2026-11-15)

- Added the v4.5.0.3 Wii U output profile and BFRES reference reader. Native
  output is big-endian and detected by Toolbox as Wii U, without conversion.
- The synthetic suite passes 48,113 assertions. New coverage includes all 18
  frame/key/curve storage combinations, signed coefficients, fractional times,
  flags, all 861 BOTW user-data entries and all five data types. UTF-16 checks
  cover shared UTF-8 text, non-ASCII text, surrogate pairs and empty strings.
- Native BFRES references retain loop/User Data and select Wii U output. UI
  tests cover profile persistence, BOTW defaults, reference locking and layout.
- All 39 clips from MiphaREMAP_Squat.fbx passed the installed Toolbox's actual
  native Replace method and BFRES save/reopen with all 123 User Data fields.
  Sampled motion at quarter frames matches Switch output exactly. Combined
  native standalone size is 484,096 bytes versus 558,508 bytes for Switch.
- The vanilla Wii U TitleBG player pack contains 1,167 animations and uses
  v4.5.0.3. All loop flags and User Data match the bundled BOTW catalogues.
  Raw BFRES and Yaz0 SBFRES reference loading passed; a real reference-driven
  export also retained its metadata.
- Tests write only to a separate workspace; input FBX/game files, existing
  exports and Toolbox are unchanged. In-game testing is still required.

## Translation Bone Filtering (2026-11-15)

- The translation dialog's Hide excluded bones checkbox defaults to checked.
  Fully excluded branches are hidden; excluded ancestors remain disabled only
  when needed to display available descendants. Turning the option off restores
  the full editable tree without losing selections.
- UI checks cover disabled ancestors, hierarchy preservation, label/state-image
  and keyboard handling, Shift descendants, bulk actions, presets, search,
  counters, empty results, restoring selections and filter toggling. Existing
  full-bone exclusion behavior remains covered by the prior UI tests.
- The 47,099-assertion encoder/reference suite remains unchanged and passes.

## Compressed References (2026-10-21)

- The complete synthetic suite passes 47,099 assertions. UI checks also pass,
  including selecting/retaining a compressed reference and its version/metadata options.
- The reference picker includes .zs, .zstd and .zst. Zstandard is bundled as an
  x64 native decoder; no installed Toolbox runtime or game assets are shipped.
- Vanilla TOTK dictionaries are read directly from the dump's Pack/ZsDic.pack.zs.
  Adjacent zs.zsdic and the existing Toolbox dictionary cache are also supported.
  External string tables resolve from the dump's Shader folder or beside the reference.
- Both vanilla Player_Animation and Player_Demo_Animation packs passed 1,648
  export/reload comparisons: 556 true loop flags and 552 typed User Data fields.
  Decoded bytes matched the independent managed ZstdSharp decoder exactly; every
  loop matched the previously extracted vanilla catalogue. Output motion remained
  independent of the reference. No input game files were modified.
- Synthetic tests cover known/unknown frame sizes, concatenated frames, trained
  dictionaries, both SARC byte orders, corruption, truncation, output limits,
  compressed metadata, dictionary discovery and parser string-cache isolation.
- Direct compressed input no longer requires a preliminary save through Toolbox.

## Reference BFRES Metadata (2026-10-21)

- The final synthetic suite passes 47,076 assertions; UI smoke checks pass.

- Replaced the standalone reference BFSKA picker with Switch BFRES/SBFRES.
  Exact-name matches supply version/scaling metadata and optional loop/User Data.
  Per-animation manual loop choices remain authoritative in the UI.
- Synthetic checks cover versions 5/8/9/10, true/false and unmatched loops,
  independent opt-outs, all five typed User Data arrays, cache invalidation,
  manual overrides, Yaz0 input and malformed references. Cached entries retain
  metadata only, not the source pack's motion curves.
- A real 1,560-animation player BFRES passed export/reload comparison: 534 true
  loop flags and 244 typed User Data fields. Synthetic output motion stayed
  independent of the reference motion. Source packs were not modified.
- UI checks cover the reference picker labels, version lock, v8 reference loop
  support, settings persistence and application of both loop states to the list.
- Wii U references were unsupported at this stage; added on 2026-11-15 above.

## Source-Aware Encoder (2026-10-04)

Normal cleaned exports now compare independently fitted linear curves, packed
coefficients and fractional-time cubic candidates against the original FBX graph.
The existing cubic encoder remains the size baseline. Candidates must be strictly
smaller and satisfy the existing combined fitting/packing error budget.

- 318 filtered A/B/N/R/V/W animations: 6,538,628 -> 5,435,068 bytes, 16.8775%
  smaller than the September 20 build. No output grew.
- Independent linear fitting and precision selection account for 1,092,368 bytes;
  fractional cubic candidates save another 11,192 bytes. 417 final curves contain
  fractional key times. Candidates include their larger frame-array cost.
- 2,834,343 continuous intervals checked against uncleaned FBX source graphs.
  Maximum observed error is 0.003998951 degrees rotation and 0.000109761 source
  units translation, within the unchanged combined budgets.
- All 318 preserve bone order/names, base transforms, semantic flags, animation
  duration, loop state and metadata. Key times/counts/types intentionally change.
- 36 animations additionally pass 1,715,040 independent Autodesk SDK comparisons
  on the channels included by the saved export filters.
- Six real-FBX option suites pass 6,809,472 comparisons covering reverse, scale,
  translation multiplier, cleaning disabled, and bone/translation exclusion.
- The UI smoke suite passes. No user settings or game packs were modified.

The full vanilla player pack was inspected read-only: 107,833 cubic curves, of
which 92,881 have fractional times. This is a structural reference, not proof
that the game's motion can be reproduced by copying its key layout. Exported
custom motions differ from vanilla. Automated checks still do not replace an
in-game test. The Blender importer and Toolbox/Alciel repositories are unchanged.

## Integrated Compact Encoder (2026-09-20)

The size-based encoder is now used by normal exports, with no tolerance changes.
The previously tested packing algorithm was integrated with linear-aware playback,
exact storage/metadata round-trip checks, and continuous error validation.

- 46,997 self-test assertions passed, including a numerical regression where a
  nearly quadratic cubic lost its interior extremum due to cancellation in the
  quadratic formula. Extrema detection now uses the stable paired-root formula.
- Synthetic tests cover mixed cubic/linear axes, constant base values, scale,
  Euler turns, subframes, loop states and versions 5.0.3/8/9/10.
- 318 normally exported animations from A/B/N/R/V/W FBX files, using the study's
  saved filters: 7,293,028 -> 6,538,628 bytes (10.3441% smaller). No output grew.
  9,098 curves are linear; 13,951 remain cubic.
- 2,828,506 continuous intervals checked against uncleaned source FBX graphs.
  Maximum combined fitting/encoding error: 0.003689354 degrees rotation,
  0.000104712 source units translation. Both are within their combined budgets.
- Bone names/order, base transforms, flags, loop state, frame count and stored
  key times matched the previous baseline exports in this sample.
- Another full 318-export run used default unfiltered settings. All passed;
  36 animations also passed 6,473,772 independent Autodesk SDK sample comparisons.
- 6,809,472 option comparisons across the six FBX files passed, covering reverse,
  scale export, translation multiplier, unreduced graphs and exclusion settings.
- Existing UI tests passed. No user settings, original FBX or game packs changed.

The corrected numerical test supersedes the initial research harness's analytic
acceptance results. Its final integrated output is eight bytes larger in total
than the initial experiment. Runtime game validation is still required; automated
file and curve checks do not replace an in-game test.

The following sections document earlier builds.

The first build was tested on Windows x64 using the native Autodesk FBX SDK
2020.3.7 reader and the bundled BFRES writer.

## FBX interpolation regression checks

Use a single-layer, 30 FPS take spanning frames 0 through 59 with animated nulls.
Set two Z rotation keys 720 degrees apart with flat weighted handles. Include an
animated helper with a setup key at -1 and keys on frames 0 through 59. Check
that frame 0 stays at the take start and the exported rotation retains both turns.
Repeat with a densely keyed rotation, unequal handle weights, and both FBX
constant modes (standard and next).

For each variant, evaluate the source via the FBX SDK at 1/32-frame intervals.
Use local Euler values, not decomposed matrices, for animated rotations. Write
a tab-separated reference with a header and columns for bone name, channel
(rotation 3-5, translation 6-8), frame and value to `<take>.reference.tsv`.
Run `"BFSKA Creator.exe" --export input.fbx output --all - references` with a
separate output and reference directory per variant. Check the report against
the expected channel count times 1,889 samples, not just the process exit code.

## Automated Checks

- 11,851 synthetic assertions covering constant, linear and cubic reduction,
  fractional key times, retained 1,440-degree Euler turns, bounded noisy curves,
  invalid filenames, cancellation, and standalone Switch v8/v9/v10 round trips.
- 318 real animation takes exported from six user-provided FBX files (A, B, N, R,
  V and W). Every saved animation was reopened and its curve values/metadata checked.
- 6,473,772 additional comparisons against independent FBX SDK samples available
  from the earlier Anim Creator tests. These include subframes, not only keys.
- Example: Take_LR exported from 12,864 input keys to 1,784 fitted keys, 29,420 bytes.
  Its saved output passed 73,163 independent SDK comparisons.
- UI smoke tests cover the loaded-FBX list, minimum window size, settings, bone
  exclusions, descendant check behavior, and search preserving parent hierarchy.
- Another 1,134,912 real-FBX comparisons cover reverse, scale, translation
  multiplier, unreduced export, whole-bone exclusion, and translation-only exclusion.
- build.bat successfully builds the solution using its relative bundled references.

No errors were reported in this initial corpus. This does not establish universal
FBX support or game compatibility. In-game testing and skeleton/scale conventions
remain project-specific. The reference option preserves relevant metadata but does
not retarget the imported motion.

The real test models, SDK sample TSVs, and generated Nintendo-format files are not
part of the source repository. Test outputs go into the ignored TestOutput folder.

## UI Revision 0.2

- 11,859 synthetic assertions now include the BOTW 0.5.0.3 standalone header,
  both looping states, old Anim Creator JSON presets and preset settings round trips.
- BOTW's version was read directly from the user's vanilla Switch
  Player_Animation.sbfres and Animal_Bass_Animation.sbfres headers.
- UI checks cover per-animation loop state across filtering, fixed columns,
  normal-click isolation, Shift-click descendant check/uncheck, preset persistence
  callbacks, and the Windows Common Item Dialog folder-selection options.
- The standard OS Save As and folder dialogs replace the old folder-tree picker;
  interactive navigation should still be checked on the user's desktop.
# Vanilla Loop Catalogue

BOTW Switch is now bundled separately: 384 looping names from 1,167 animations in
TitleBG.pack/Model/Player_Animation.sbfres. ExtractBotwUserData.cs also generates
and verifies BotwPlayerLoops.txt.gz and its SHA-256 provenance file.
All 1,167 true/false loop flags were checked against the built resource.
The catalogue automatically follows v5.0.3 (BOTW) or v10 (TOTK); v8/v9 apply none.
Self-tests now pass 13,605 assertions; UI tests cover version-driven label changes
and disabling the catalogue control for versions without a known game mapping.

The TOTK loop catalogue is generated from the original player and demo animation packs with
Toolbox's parser and its external string table. Assets/TotkPlayerLoops.source.json
records the pack SHA-256 and counts; Assets/TotkPlayerLoops.txt.gz holds only sorted
loop-enabled names. Neither dependency nor the game dump is needed by the app.

Tests/ExtractPlayerLoops.cs is a standalone developer utility, excluded from the
app build. Compile it against Toolbox.Library.dll, FirstPlugin.Plg.dll,
Syroot.NintenTools.NSW.Bfres.dll, Newtonsoft.Json.dll and System.Windows.Forms.
Arguments are Toolbox directory, romfs directory, zs.zsdic path, output directory
and optionally the built Creator executable. The last argument checks every
vanilla animation's loop flag against the catalogue embedded in that build.
The self-tests cover exact matching, disabled behavior, preservation of unmatched
manual choices, settings persistence and BFSKA loop-flag export/reimport.

The expanded catalogue contains 556 loop-enabled names from 1,648 animations.
Both pack headers were checked against the embedded resource, with no duplicate
names or conflicting loop flags.

Tests/ExtractBotwUserData.cs reads Model/Player_Animation.sbfres from BOTW Switch's
TitleBG.pack. Build with the same references as the loop extractor, then pass
Toolbox directory, TitleBG.pack path, output directory and optionally Creator's
executable for verification. All 1,167 animations are compared, including the 861
with User Data. Assets/BotwPlayerUserData.source.json records the source SHA-256.
The self-tests export/reload all 861 entries in v5.0.3 and v10, comparing field
names, types, values and dictionary references; they also check exact-name
matching, disabled behavior, copied-array isolation and setting persistence.
