$ErrorActionPreference = "Stop"

$Root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$SetupExe = Join-Path $Root "dist\P4SyncManager-Setup.exe"
$ServerExeOrig = Join-Path $Root "dist\P4SyncServer.exe"
$ClientExeOrig = Join-Path $Root "dist\P4SyncClient.exe"

$AgentPort = 18666
$WebPort = 18667
$BaseUrl = "http://127.0.0.1:$WebPort"

$Sandbox = Join-Path $env:TEMP ("p4sync_test_" + [Guid]::NewGuid().ToString("N").Substring(0, 8))
$SrvDir = Join-Path $Sandbox "server"
$CliDir = Join-Path $Sandbox "client"

$srvProc = $null
$cliProc = $null

try {
    Write-Host "0. Running Generic Code Audit (checking src/ for hardcoded LAN IPs)..." -ForegroundColor Cyan
    $srcFiles = Get-ChildItem -Path (Join-Path $Root "src") -Recurse -File -Filter "*.cs"
    $leaks = $srcFiles | Select-String -Pattern "\b192\.168\.\d+\.\d+\b|\b10\.\d+\.\d+\.\d+\b"
    if ($leaks) {
        $leaks | ForEach-Object { Write-Host "   HARDCODED IP: $($_.Path):$($_.LineNumber): $($_.Line)" -ForegroundColor Red }
        throw "Audit failed: found hardcoded LAN IP in src/!"
    }
    Write-Host "   Audit passed! Zero hardcoded LAN IPs in src/." -ForegroundColor Green

    Write-Host "1. Testing P4SyncManager-Setup.exe --install-server (sandbox)..." -ForegroundColor Cyan
    $p1 = Start-Process -FilePath $SetupExe -ArgumentList "--install-server","--install-dir",$SrvDir,"--agent-port",$AgentPort,"--web-port",$WebPort,"--no-launch","--no-register","--silent" -Wait -PassThru
    if ($p1.ExitCode -ne 0) { throw "Setup --install-server failed with exit $($p1.ExitCode)" }
    foreach ($f in @("P4SyncServer.exe","P4SyncClient.exe","server_config.json")) {
        if (-not (Test-Path (Join-Path $SrvDir $f))) { throw "Missing extracted server file: $f" }
    }
    if ((Get-Item (Join-Path $SrvDir "P4SyncServer.exe")).Length -ne (Get-Item $ServerExeOrig).Length) { throw "Extracted Server exe size mismatch" }
    Write-Host "   Server payload & config extracted cleanly." -ForegroundColor Green

    Write-Host "2. Testing P4SyncManager-Setup.exe --install-client (sandbox, server=auto)..." -ForegroundColor Cyan
    $p2 = Start-Process -FilePath $SetupExe -ArgumentList "--install-client","--install-dir",$CliDir,"--server","auto","--port",$AgentPort,"--no-launch","--no-register","--silent" -Wait -PassThru
    if ($p2.ExitCode -ne 0) { throw "Setup --install-client failed with exit $($p2.ExitCode)" }
    foreach ($f in @("P4SyncClient.exe","client_config.json")) {
        if (-not (Test-Path (Join-Path $CliDir $f))) { throw "Missing extracted client file: $f" }
    }
    $cliCfg = Get-Content (Join-Path $CliDir "client_config.json") -Raw | ConvertFrom-Json
    if ($cliCfg.ServerHost -ne "auto") { throw "Expected client ServerHost='auto', got '$($cliCfg.ServerHost)'" }
    Write-Host "   Client payload & auto-discovery config extracted cleanly." -ForegroundColor Green

    Write-Host "3. Starting extracted P4SyncServer on test ports ($AgentPort / $WebPort)..." -ForegroundColor Cyan
    $srvProc = Start-Process -FilePath (Join-Path $SrvDir "P4SyncServer.exe") -ArgumentList "--no-browser","--instance-id","test_srv" -WorkingDirectory $SrvDir -PassThru

    $state = $null
    for ($i = 0; $i -lt 50; $i++) {
        Start-Sleep -Milliseconds 350
        try {
            $s = Invoke-RestMethod -Uri "$BaseUrl/api/state" -TimeoutSec 3
            if ($s -and $s.server.totalWorkspaces -gt 0) { $state = $s; break }
            if ($s) { $state = $s }
        } catch {}
    }
    if (-not $state -or $state.server.totalWorkspaces -lt 1) { throw "Server failed to discover Perforce workspaces." }

    $localNode = $state.nodes | Where-Object { $_.isLocal -eq $true } | Select-Object -First 1
    Write-Host "   Server ready! IP=$($state.server.localIp) | PCs=$($state.server.totalPcs) | Workspaces=$($state.server.totalWorkspaces) | Selected=$($localNode.selectedWorkspace) ($($localNode.selectionSource))" -ForegroundColor Green

    Write-Host "4. Verifying Dashboard, Setup page, dynamic scripts & Client exe download..." -ForegroundColor Cyan
    $dash = Invoke-WebRequest -UseBasicParsing -Uri "$BaseUrl/"
    if ($dash.StatusCode -ne 200 -or $dash.Content -notmatch "P4 Settings") { throw "Dashboard HTML invalid" }

    $setup = Invoke-WebRequest -UseBasicParsing -Uri "$BaseUrl/setup"
    if ($setup.StatusCode -ne 200 -or $setup.Content -notmatch "P4 Sync Client Setup") { throw "Setup page invalid" }

    $dlPath = Join-Path $Sandbox "dl_client.exe"
    Invoke-WebRequest -UseBasicParsing -Uri "$BaseUrl/download/P4SyncClient.exe" -OutFile $dlPath
    if ((Get-Item $dlPath).Length -ne (Get-Item $ClientExeOrig).Length) { throw "Downloaded client exe size mismatch" }
    Write-Host "   All HTTP endpoints & downloads verified." -ForegroundColor Green

    Write-Host "5. Launching hidden P4SyncClient with --server auto (testing UDP LAN auto-discovery + tray-only)..." -ForegroundColor Cyan
    $cliProc = Start-Process -FilePath (Join-Path $CliDir "P4SyncClient.exe") -ArgumentList "--no-install","--tray","--server","auto","--port",$AgentPort,"--instance-id","test_cli" -WorkingDirectory $CliDir -PassThru

    $connected = $false
    for ($i = 0; $i -lt 35; $i++) {
        Start-Sleep -Milliseconds 350
        $state = Invoke-RestMethod -Uri "$BaseUrl/api/state" -TimeoutSec 3
        if ($state.globalLogs | Where-Object { $_.text -match "Client connected" }) {
            $connected = $true
            break
        }
    }
    if (-not $connected) { throw "Client with --server auto did not auto-discover & connect to Server!" }

    $cliProc.Refresh()
    if ($cliProc.MainWindowHandle -ne [IntPtr]::Zero) { throw "Client opened a visible window! Expected hidden tray-only." }
    Write-Host "   Client auto-discovered Server via UDP & connected silently (MainWindowHandle=0)!" -ForegroundColor Green

    Write-Host "6. Testing remote Server -> Client Preview Sync (p4 sync -n)..." -ForegroundColor Cyan
    $body = @{ action = "preview"; targets = @("__ALL_ONLINE__"); workspace = "__SELECTED__" } | ConvertTo-Json
    Invoke-RestMethod -Method Post -Uri "$BaseUrl/api/action" -ContentType "application/json" -Body $body | Out-Null

    $done = $false
    $summary = ""
    for ($i = 0; $i -lt 90; $i++) {
        Start-Sleep -Milliseconds 500
        $state = Invoke-RestMethod -Uri "$BaseUrl/api/state" -TimeoutSec 5
        $node = $state.nodes | Where-Object { $_.hostname -eq $env:COMPUTERNAME } | Select-Object -First 1
        if ($node -and $node.syncState -eq "done" -and $node.lastSyncSummary -match "Preview:") {
            $done = $true
            $summary = $node.lastSyncSummary
            break
        }
        if ($node -and $node.syncState -eq "error") { throw "Remote preview sync errored: $($node.lastSyncSummary)" }
    }
    if (-not $done) { throw "Remote preview sync timed out." }
    Write-Host "   Remote Preview Sync passed! ($summary)" -ForegroundColor Green

    Write-Host "`nALL PRIVACY, INSTALLER, AUTO-DISCOVERY & SYNC TESTS PASSED!" -ForegroundColor Green
}
finally {
    if ($cliProc -and -not $cliProc.HasExited) { Stop-Process -Id $cliProc.Id -Force -ErrorAction SilentlyContinue }
    if ($srvProc -and -not $srvProc.HasExited) { Stop-Process -Id $srvProc.Id -Force -ErrorAction SilentlyContinue }
    Start-Sleep -Milliseconds 300
    Remove-Item -Path $Sandbox -Recurse -Force -ErrorAction SilentlyContinue
}
