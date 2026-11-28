$ErrorActionPreference = "Stop"

$Root = Split-Path -Parent $MyInvocation.MyCommand.Path
$Dist = Join-Path $Root "dist"
New-Item -ItemType Directory -Force -Path $Dist | Out-Null

$Csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $Csc)) {
    throw "Could not find .NET Framework C# compiler at $Csc"
}

$Shared = @(
    (Join-Path $Root "src\shared\Protocol.cs"),
    (Join-Path $Root "src\shared\P4Helper.cs")
)

$Refs = @(
    "/r:System.dll",
    "/r:System.Core.dll",
    "/r:System.Drawing.dll",
    "/r:System.Windows.Forms.dll",
    "/r:System.Xml.dll",
    "/r:System.Web.Extensions.dll"
)

# 1. Compile P4SyncClient.exe (hidden background system-tray agent, /target:winexe)
$ClientOut = Join-Path $Dist "P4SyncClient.exe"
$ClientSrc = $Shared + @(Join-Path $Root "src\client\ClientApp.cs")
Write-Host "Building $ClientOut ..." -ForegroundColor Cyan
& $Csc /nologo /target:winexe /optimize+ /platform:anycpu "/out:$ClientOut" @Refs @ClientSrc
if ($LASTEXITCODE -ne 0) { throw "Failed to compile P4SyncClient.exe" }

# 2. Compile P4SyncServer.exe (server hub + web control dashboard + tray app, /target:winexe)
$ServerOut = Join-Path $Dist "P4SyncServer.exe"
$ServerSrc = $Shared + @(
    (Join-Path $Root "src\server\DashboardHtml.cs"),
    (Join-Path $Root "src\server\ServerApp.cs")
)
Write-Host "Building $ServerOut ..." -ForegroundColor Cyan
& $Csc /nologo /target:winexe /optimize+ /platform:anycpu "/out:$ServerOut" @Refs @ServerSrc
if ($LASTEXITCODE -ne 0) { throw "Failed to compile P4SyncServer.exe" }

# 3. Compile unified P4SyncManager-Setup.exe (embeds both Server & Client binaries!)
$SetupOut = Join-Path $Dist "P4SyncManager-Setup.exe"
$SetupSrc = @(
    (Join-Path $Root "src\shared\Protocol.cs"),
    (Join-Path $Root "src\installer\InstallerApp.cs")
)
Write-Host "Building $SetupOut (unified Server/Client installer)..." -ForegroundColor Cyan
& $Csc /nologo /target:winexe /optimize+ /platform:anycpu `
    "/out:$SetupOut" `
    "/resource:$ServerOut,P4SyncServer.exe" `
    "/resource:$ClientOut,P4SyncClient.exe" `
    @Refs @SetupSrc
if ($LASTEXITCODE -ne 0) { throw "Failed to compile P4SyncManager-Setup.exe" }

Write-Host "`nBuild succeeded!" -ForegroundColor Green
Get-Item $SetupOut, $ServerOut, $ClientOut | Format-Table Name, Length, LastWriteTime
