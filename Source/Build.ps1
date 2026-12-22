$ErrorActionPreference='Stop'
$oldTemp=$env:TEMP
$oldTmp=$env:TMP
Push-Location -LiteralPath $PSScriptRoot
try {
$env:TEMP=$PSScriptRoot
$env:TMP=$PSScriptRoot
$driver = 'ThirdParty\MttVDD-26.12.3-x64.zip'
if ((Get-FileHash -LiteralPath $driver).Hash -ne '9238068C6288E05445381E7BFB111D71E1A554D44F5F9293D5156D181C83C066') {
    throw 'Unexpected Virtual Display Driver package. Build cancelled.'
}
$sources = (Get-ChildItem -LiteralPath $PSScriptRoot -File -Filter '*.cs').Name
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 `
    /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.IO.Compression.dll /win32icon:Vardian.ico `
    /resource:NightRoom.png,NightRoom "/resource:$driver,DriverPackage" `
    /resource:ThirdParty\VirtualDisplayDriver.LICENSE.txt,DriverLicense /out:..\Max2Viewer.exe $sources
if($LASTEXITCODE -ne 0){throw 'Build failed'}
} finally {Pop-Location; $env:TEMP=$oldTemp; $env:TMP=$oldTmp}
