param([switch]$Test)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path $compiler)) { throw 'Install .NET Framework 4.8 (Windows x64)' }
if (!(Test-Path .\runtime)) {
    $tmp = Join-Path $PSScriptRoot ('work\' + [guid]::NewGuid().ToString())
    New-Item -ItemType Directory -Path $tmp -Force | Out-Null
    $zip = Join-Path $tmp 'scrcpy.zip'
    $url = 'https://github.com/Genymobile/scrcpy/releases/download/v3.3.4/scrcpy-win64-v3.3.4.zip'
    $ProgressPreference = 'SilentlyContinue'
    Invoke-WebRequest -UseBasicParsing -Uri $url -OutFile $zip
    $sha = [System.Security.Cryptography.SHA256]::Create()
    try {
        $hash = [BitConverter]::ToString($sha.ComputeHash([IO.File]::ReadAllBytes($zip))).Replace('-', '')
    } finally { $sha.Dispose() }
    if ($hash -ne 'D8A155B7C180B7CA4CDADD40712B8750B63F3AAB48CB5B8A2A39AC2D0D4C5D38') { throw 'Invalid scrcpy SHA256' }
    [void][Reflection.Assembly]::LoadWithPartialName("System.IO.Compression.FileSystem")
    [IO.Compression.ZipFile]::ExtractToDirectory($zip, $tmp)
    Move-Item -LiteralPath "$tmp\scrcpy-win64-v3.3.4" -Destination .\runtime
}
foreach ($name in 'adb.exe','scrcpy-server','SDL2.dll','avcodec-61.dll','avutil-59.dll','swresample-5.dll') {
    if (!(Test-Path ".\runtime\$name")) { throw "Missing runtime\$name" }
}
$sources = 'ADBPlay.cs','Input.cs','Interface.cs','Editor.cs','Display.cs','Video.cs','Gestures.cs','Combo.cs','MouseInput.cs','GraphicsSettings.cs','Android.cs'
& $compiler /nologo /platform:x64 /codepage:65001 /target:winexe /optimize+ /out:ADBPlay.exe $sources
if ($LASTEXITCODE) { throw 'Compilation failed' }
if ($Test) {
    & $compiler /nologo /platform:x64 /codepage:65001 /out:ADBPlay.Tests.exe $sources
    if ($LASTEXITCODE) { throw 'Test compilation failed' }
    foreach ($case in 'test','smoke') {
        & .\ADBPlay.Tests.exe $case
        if ($LASTEXITCODE) { throw "Failed $case" }
    }
}
