@echo off
:: Run as Administrator once on the Server PC so remote LAN PCs can connect
net session >nul 2>&1
if %errorlevel% neq 0 (
    powershell -NoProfile -Command "Start-Process -FilePath '%~f0' -Verb RunAs"
    exit /b
)

echo Opening LAN Firewall rules for P4 Sync Server...
netsh advfirewall firewall delete rule name="P4 Sync Server - Agent TCP 17666" >nul 2>&1
netsh advfirewall firewall delete rule name="P4 Sync Server - Dashboard TCP 17667" >nul 2>&1
netsh advfirewall firewall delete rule name="P4 Sync Server - Discovery UDP 17668" >nul 2>&1

netsh advfirewall firewall add rule name="P4 Sync Server - Agent TCP 17666" dir=in action=allow protocol=TCP localport=17666 profile=private,domain
netsh advfirewall firewall add rule name="P4 Sync Server - Dashboard TCP 17667" dir=in action=allow protocol=TCP localport=17667 profile=private,domain
netsh advfirewall firewall add rule name="P4 Sync Server - Discovery UDP 17668" dir=in action=allow protocol=UDP localport=17668 profile=private,domain

echo.
echo Done! LAN Firewall ports 17666, 17667 (TCP) and 17668 (UDP) are open for Private/Domain networks.
pause
