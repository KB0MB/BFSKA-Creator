# BFSKA Creator

BFSKA Creator turns skeletal animations from an FBX into native `.bfska` files for **Breath of the Wild** and **Tears of the Kingdom**. Drop in an FBX, pick the animations you want, and export them directly. There's no intermediate `.anim` file, and you don't need Blender or a running instance of Switch Toolbox to export.

The tool was built for replacing large sets of animations without making the game's animation pack several times larger. A densely keyed FBX doesn't necessarily need a key on every frame: a steady movement might take just two keys, while an easing turn is better described by a curve. The tool compares those options per axis and checks the motion **between** keys before choosing the smaller representation.

## Supported Games

| Target | Native output |
|---|---|
| Breath of the Wild · Wii U | BFSKA v4.5.0.3 |
| Breath of the Wild · Switch | BFSKA v5.0.3 |
| Tears of the Kingdom · Switch | BFSKA v10 |

Switch v8 and v9 output are also available. For BOTW, choose the platform you're modding: Wii U output imports directly into a Wii U BFRES without a Switch-to-Wii-U conversion.

## Getting Started

1. Open or drag in an FBX. If it contains multiple animation takes, each appears as a separate row.
2. In **Settings**, choose your target version, or select a **Reference BFRES** to detect it automatically.
3. Set **Loop** per animation and choose any bones or translation channels to exclude.
4. Use **Export Selected** or export the whole list. Each take produces its own `.bfska`.
5. In Switch Toolbox, import or replace the skeletal animation in a copy of your target BFRES, then test it in game.

## Export Controls

- **Clean curves:** Compare linear and cubic curves, retain fractional key times where useful, and store constant channels without extra keys. Rotation, translation, and scale have separate error limits.
- **Skeleton-aware compression (on by default):** With Clean curves enabled, try smaller rotation curves based on the FBX bone hierarchy. The fitting tolerance can increase up to tenfold, capped at 0.03 degrees, plus the usual packing allowance. Translation and scale use normal cleanup. The tool compares joint positions against normal cleanup every quarter frame and backs off if the difference exceeds 0.025% of the longest initial root-to-joint path. It skips this extra pass for animated or non-unit exported scale. This checks the FBX rig, not the target game's mesh, attachments, or contact constraints. Uncheck it for standard cleanup, or append `--no-skeleton-aware` to a command-line export.
- **Frames:** Edit the last frame of a take to trim its end without changing playback speed. Clear the cell to restore the original duration. Trimming happens before reversal.
- **Bone and location filters:** Exclude a bone's entire animation track, or omit only its translation while keeping rotation and scale. Save reusable presets or import your existing Anim Creator presets.
- **Vanilla metadata:** Automatically set known BOTW or TOTK player loop flags and optionally copy BOTW player user data by exact animation name. You can still change each clip's Loop checkbox.
- **Reference BFRES:** Use metadata from your own animation pack instead of the built-in lists. Matching animations can supply loop flags, typed user data, and scale-compensation settings. The motion still comes from your FBX. Contact metadata is copied as-is, not retimed for a different movement.
- **Verified saves:** The tool reopens each output and checks the encoded curves and metadata before replacing an existing file. A failed export leaves that clip's previous file intact.

## Requirements and Limits

Windows x64, .NET Framework 4.8, and the Visual C++ 2015–2022 x64 runtime. To build from source, [prepare the dependencies](BUILDING.md), then run `build.bat` or open `BFSKA-Creator.sln` in Visual Studio.

This tool is an exporter, not a retargeter. Start with an armature that uses the target skeleton's bone names and local transforms. The FBX reader supports one animation layer and local XYZ Euler rotations; bake unsupported pivots or rotation orders before exporting.

Weighted curves are fitted against the FBX SDK's evaluated motion without wrapping full turns. Stepped keys hold their value with a short subframe transition at the jump, since BFSKA transform curves are continuous.
