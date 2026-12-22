# Synthetic tests only. A test entry point is always passed to csc, so the
# viewer never starts, enumerates USB devices or rearranges Windows displays.
[CmdletBinding(DefaultParameterSetName='Scene')]
param(
    [Parameter(ParameterSetName='Scene')][switch]$Graphics,
    [Parameter(ParameterSetName='Scale')][switch]$ScaleOnly,
    [string]$ScratchRoot = (Join-Path $PSScriptRoot 'Tests')
)

$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler -PathType Leaf)) {
    throw "The .NET Framework x64 C# compiler was not found at $compiler"
}
$root = Get-Item -LiteralPath $ScratchRoot
if ($root -isnot [System.IO.DirectoryInfo]) { throw 'ScratchRoot must be a directory.' }
$tests = @('SceneTests','SetupTests','VirtualDriverTests','LayoutTests')
if ($Graphics) { $tests += 'MipCheck','PanoTest' }
if ($ScaleOnly) { $tests = @('MipCheck') }

# Keep each invocation separate, even when two test runs overlap.
$name = '.test-bin-' + [Guid]::NewGuid().ToString('N')
$scratch = New-Item -ItemType Directory -Path (Join-Path $root.FullName $name)
$oldTemp = $env:TEMP
$oldTmp = $env:TMP
Push-Location -LiteralPath $PSScriptRoot
try {
    $env:TEMP = $scratch.FullName
    $env:TMP = $scratch.FullName
    $sources = (Get-ChildItem -LiteralPath $PSScriptRoot -File -Filter '*.cs').Name
    foreach ($test in $tests) {
        Write-Host "Running $test"
        $exe = Join-Path $scratch.FullName "$test.exe"
        try {
            & $compiler /nologo /target:exe /platform:x64 /optimize+ /codepage:65001 `
                /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.IO.Compression.dll /resource:NightRoom.png,NightRoom `
                /resource:ThirdParty\MttVDD-26.12.3-x64.zip,DriverPackage /resource:ThirdParty\VirtualDisplayDriver.LICENSE.txt,DriverLicense `
                "/main:$test" "/out:$exe" "Tests\$test.cs" $sources
            if ($LASTEXITCODE -ne 0) { throw "Compilation failed for $test" }
            & $exe
            if ($LASTEXITCODE -ne 0) { throw "$test failed (exit $LASTEXITCODE)" }
        } finally {
            if (Test-Path -LiteralPath $exe -PathType Leaf) { Remove-Item -LiteralPath $exe }
        }
    }
} finally {
    Pop-Location
    $env:TEMP = $oldTemp
    $env:TMP = $oldTmp
    # Never recursively remove files. Only remove our empty temporary directory.
    [System.IO.Directory]::Delete($scratch.FullName)
}
