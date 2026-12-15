$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $compiler)) { $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
$srcDir = Join-Path $PSScriptRoot 'src'
$outDir = Join-Path $PSScriptRoot 'release'
New-Item -ItemType Directory -Path $outDir -Force | Out-Null
Push-Location $srcDir
try {
    $files = 'Manager.cs','View.cs','Glass.cs','ProxyCore.cs','Health.cs','Subscriptions.cs','IPCheck.cs','Orb.cs','Guard.cs','Routes.cs','Tools.cs','EnvironmentUI.cs','Links.cs','Bindings.cs','Center.cs','Dashboard.cs','Access.cs'
    $outExe = Join-Path $outDir '星轨 2.0 预发布版.exe'
    & $compiler /nologo /codepage:65001 /target:winexe /optimize+ /win32icon:Relay.ico /r:QRCoder.dll /resource:QRCoder.dll,QRCoder.dll /r:System.Security.dll /r:System.Web.Extensions.dll "/out:$outExe" $files
    if ($LASTEXITCODE -ne 0) { throw '编译失败' }
    Get-Item -LiteralPath $outExe
} finally {
    Pop-Location
}
