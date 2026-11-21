param(
    [string]$FbxPath,
    [string]$ReferencePath = '-',
    [string]$SdkReferenceDirectory
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$exe = Join-Path $root 'bin\Release\BFSKA Creator.exe'
$out = Join-Path $root 'TestOutput'
New-Item -ItemType Directory -Force -Path $out | Out-Null
function Run-Creator([string]$arguments) {
    $p = Start-Process -FilePath $exe -ArgumentList $arguments -WindowStyle Hidden -PassThru -Wait
    if ($p.ExitCode -ne 0) { throw "Test failed with exit code $($p.ExitCode). See TestOutput or the temporary BfskaCreator-error.log." }
}
Run-Creator ('--self-test "{0}\self-test.log"' -f $out)
Get-Content "$out\self-test.log"
Run-Creator ('--ui-test "{0}\UI"' -f $out)
Get-Content "$out\UI\ui-test.log"
if ($FbxPath) {
    Run-Creator ('--option-test "{0}" "{1}\Options"' -f $FbxPath,$out)
    Get-Content "$out\Options\option-tests.log"
    $arguments = '--export "{0}" "{1}\FBX" --all "{2}"' -f $FbxPath,$out,$ReferencePath
    if ($SdkReferenceDirectory) { $arguments += ' "{0}"' -f $SdkReferenceDirectory }
    Run-Creator $arguments
    Get-Content "$out\FBX\export-report.txt"
}
