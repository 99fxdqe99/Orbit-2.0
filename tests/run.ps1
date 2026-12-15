$root=Split-Path $PSScriptRoot
& "$root\build.ps1" | Out-Null
Push-Location "$root\src"
try {
$ErrorActionPreference='Stop'
$csc="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$files='Manager.cs','View.cs','Glass.cs','ProxyCore.cs','Health.cs','Subscriptions.cs','IPCheck.cs','Orb.cs','Guard.cs','Routes.cs','Tools.cs','EnvironmentUI.cs','Links.cs','Bindings.cs','Center.cs','Dashboard.cs','Access.cs'
$trial=Join-Path $env:TEMP ("orbit-qa-"+[guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $trial|Out-Null
& $csc /nologo /codepage:65001 /target:exe /main:LaunchEntry /r:System.Security.dll /r:System.Web.Extensions.dll /r:QRCoder.dll "/out:$trial\CheckLaunch.exe" $files "$PSScriptRoot\LaunchTest.cs"
if($LASTEXITCODE -ne 0){throw 'build failed'}
Copy-Item QRCoder.dll $trial
Copy-Item "$trial\CheckLaunch.exe" "$trial\TestChildMain.exe"
Copy-Item "$trial\CheckLaunch.exe" "$trial\TestChildFixed.exe"
& "$trial\CheckLaunch.exe"

if($LASTEXITCODE -ne 0){throw "launch test failed"}
node "$PSScriptRoot\envtest.js"
if($LASTEXITCODE -ne 0){throw "script test failed"}
Copy-Item "$root\release\星轨 2.0 预发布版.exe" $trial
Set-Location $trial
& $csc /nologo /target:exe '/r:星轨 2.0 预发布版.exe' /out:probe.exe "$PSScriptRoot\Probe.cs"
if($LASTEXITCODE -ne 0){throw "probe build failed"}
python -u "$PSScriptRoot\probe.py"
if($LASTEXITCODE -ne 0){throw "network test failed"}
} finally {Pop-Location}
