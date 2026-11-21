param([string]$FbxSdkRoot = "$env:ProgramFiles\Autodesk\FBX\FBX SDK\2020.3.7")
$ErrorActionPreference = 'Stop'
$vswhere = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio\Installer\vswhere.exe'
$vs = & $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (!$vs) { throw 'Install the Visual C++ x64 build tools.' }
if (!(Test-Path "$FbxSdkRoot\include\fbxsdk.h")) { throw 'Install Autodesk FBX SDK 2020.3.7 or supply -FbxSdkRoot.' }
$dev = Join-Path $vs 'Common7\Tools\VsDevCmd.bat'
$out = Join-Path $PSScriptRoot '..\Dependencies\Native'
$obj = Join-Path $PSScriptRoot 'obj'
New-Item -ItemType Directory -Force -Path $out,$obj | Out-Null
$source = Join-Path $PSScriptRoot 'FbxBridge.cpp'
$command = '"{0}" -arch=x64 -host_arch=x64 >nul && cl /nologo /LD /EHsc /O2 /MD /std:c++17 /DFBXSDK_SHARED /I"{1}\include" "{2}" /Fo"{3}\FbxBridge.obj" /link /OUT:"{4}\Bfska.FbxBridge.dll" /IMPLIB:"{3}\FbxBridge.lib" /LIBPATH:"{1}\lib\x64\release" libfbxsdk.lib' -f $dev,$FbxSdkRoot,$source,$obj,$out
& $env:ComSpec /d /s /c $command
if ($LASTEXITCODE -ne 0) { throw 'Native FBX bridge build failed.' }
Copy-Item -LiteralPath "$FbxSdkRoot\lib\x64\release\libfbxsdk.dll" -Destination $out -Force
