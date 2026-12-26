# Building on Windows

Install Visual Studio's .NET desktop build tools, .NET Framework 4.8 targeting
pack, and the x64 C++ build tools. Compiled dependencies are not in Git.

1. Create `Dependencies` and `Dependencies/Native`. From the
   [v0.2.4 release ZIP](https://github.com/KB0MB/BFSKA-Creator/releases/tag/v0.2.4)
   or a compatible Switch Toolbox distribution, place the two Syroot BFRES libraries,
   Syroot.BinaryData, Syroot.Maths, and Newtonsoft.Json in `Dependencies`.
   Use the legacy Syroot libraries, not BfresLibrary. The Switch writer must
   include `ResFileSaver.ShareSkeletalFrameTables`. The tested file hashes
   below identify the precise versions.
2. Place a Windows x64 `libzstd.dll` in `Dependencies/Native` for compressed
   references. See [third-party notes](THIRD_PARTY.md) for the tested build.
3. Install Autodesk FBX SDK 2020.3.7 for Windows x64. Run
   `./Native/build-native.ps1` in PowerShell (use `-FbxSdkRoot` for a nonstandard
   installation). It builds the native bridge and copies the matching FBX
   runtime beside it.
4. Run `build.bat`, then launch `bin/Release/BFSKA Creator.exe`. Keep the
   output DLLs alongside the executable.

Tested dependencies (SHA-256):

```text
Newtonsoft.Json.dll 67011156A08DA592D5FE6EF112CB62E10C88BE534990FDCDFEF5EBB9B1CC6C63
Syroot.BinaryData.dll F69B8C4C1924B04349E2F182CA047AE535AE1DA538C72294A6B50A17CDEFC81F
Syroot.Maths.dll B18C53642DD1B656BFE77CE6B83E5ED4A0DF2135CD97C7256EC59A58304DF310
Syroot.NintenTools.Bfres.dll 455C4F6D558452B40A1D4D8E56BBE8D05C0D8D129E79DE4830EE0A2C142954D6
Syroot.NintenTools.NSW.Bfres.dll 29B5D21B4E09227A723856D8395BCE878BA6D03697A23F82BEAA926495AEC388
libfbxsdk.dll F6CB138C11DA38F7F9538059C26F5A0CCEE226603E6BF73313A9D5089F21ACA1
libzstd.dll 64251B1D25D25920F5E8E1FAEAC315F22AED70A539D7E7EFA65659377BF05A00
```

Run `"bin\Release\BFSKA Creator.exe" --self-test tests.log` from Command Prompt
to exercise the encoder and file round trips.
