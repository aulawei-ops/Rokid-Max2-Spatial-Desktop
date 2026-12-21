$ErrorActionPreference='Stop'
$oldTemp=$env:TEMP
$oldTmp=$env:TMP
Push-Location -LiteralPath $PSScriptRoot
try {
$env:TEMP=$PSScriptRoot
$env:TMP=$PSScriptRoot
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 /r:System.Drawing.dll /r:System.Windows.Forms.dll /win32icon:Vardian.ico /resource:NightRoom.png,NightRoom /out:..\Max2Viewer.exe HeadPose.cs Displays.cs Overview.cs Max2Viewer.cs ControlCapture.cs SpatialCanvas.cs SpatialControls.cs SpatialMath.cs SpatialScene.cs SpatialFeeds.cs ViewExtras.cs LaserGuide.cs KeyMap.cs BackgroundLibrary.cs ScenePointer.cs OrbitIcons.cs ColaMesh.cs IceCola.cs
if($LASTEXITCODE -ne 0){throw 'Build failed'}
} finally {Pop-Location; $env:TEMP=$oldTemp; $env:TMP=$oldTmp}
