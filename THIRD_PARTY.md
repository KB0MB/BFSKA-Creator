# Third-Party Components

## FBX

Native/FbxBridge.cpp links to Autodesk FBX SDK 2020.3.7.
The Windows ZIP includes libfbxsdk.dll, its x64 runtime. The Autodesk license and
third-party notices supplied with the installed SDK are in Licenses.
Rebuilding the bridge requires an independently installed SDK. Check Autodesk's
redistribution terms before publishing a distribution.

### Copyright notice

This software contains Autodesk® FBX® code developed by Autodesk, Inc. Copyright 2019 Autodesk, Inc. All rights, reserved. Such code is provided “as is” and Autodesk, Inc. disclaims any and all warranties, whether express or implied, including without limitation the implied warranties of merchantability, fitness for a particular purpose or non-infringement of third party rights. In no event shall Autodesk, Inc. be liable for any direct, indirect, incidental, special, exemplary, or consequential damages (including, but not limited to, procurement of substitute goods or services; loss of use, data, or profits; or business interruption) however caused and on any theory of liability, whether in contract, strict liability, or tort (including negligence or otherwise) arising in any way out of such code.

## Zstandard

Dependencies/Native/libzstd.dll is a standalone x64 build of the Zstandard source
snapshot bundled in the local MeshCodec checkout (ZSTD_VERSION 1.6.0), by Meta
Platforms, Inc. and affiliates: https://github.com/facebook/zstd
Its BSD license is included as Licenses/Zstandard.txt. It was built with MSVC
using /O2 /MT /LD, ZSTD_DLL_EXPORT=1, ZSTD_LEGACY_SUPPORT=0 and ZSTD_DISABLE_ASM;
common, compress, decompress and dictBuilder C sources were compiled together.
The static CRT build depends only on Windows KERNEL32.dll, not Toolbox or a
separately installed Zstandard runtime. Normal Creator builds copy this bundled
binary; rebuilding Zstandard itself is not required.

## BFRES and Utility Libraries

The managed binaries in Dependencies were copied from the working Switch Toolbox
library set, not downloaded at runtime:

- Syroot.NintenTools.NSW.Bfres.dll: KillzXGaming/LegacySwitchLibraries BFRES writer.
  https://github.com/KillzXGaming/LegacySwitchLibraries
- Syroot.NintenTools.Bfres.dll: the legacy Wii U BFRES parser/writer bundled with
  Switch Toolbox. Copied unchanged; Creator's native adapter handles typed
  metadata and big-endian wide strings without modifying the dependency.
- Syroot.BinaryData.dll: Syroot binary I/O library.
  https://github.com/Syroot/BinaryData
- Syroot.Maths.dll: Syroot math types.
  https://github.com/Syroot/Maths
- Newtonsoft.Json.dll: Json.NET by James Newton-King.
  https://github.com/JamesNK/Newtonsoft.Json

Curve fitting is the C# port of the tested graph fitter from the user's Anim Creator.
The BFSKA packing/writing logic was adapted from the corresponding Switch Toolbox
implementation. The original Switch Toolbox GPLv3 license is included for those
derived portions. The app icon is reused from the user's Anim Creator project.

The LegacySwitchLibraries checkout supplied with this workspace did not include
a top-level license file. Preserve attribution and confirm upstream redistribution
terms before public release. This private development repo does not claim to
relicense third-party binaries or the Autodesk runtime.

The package does not include Nintendo assets, example game animations, or FBX test
models. Those remain external user-provided inputs.
