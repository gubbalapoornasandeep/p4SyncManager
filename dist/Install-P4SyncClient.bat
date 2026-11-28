@echo off
setlocal
set "SERVER_IP=auto"
set "SERVER_PORT=17666"
if not "%~1"=="" set "SERVER_IP=%~1"
if not "%~2"=="" set "SERVER_PORT=%~2"

set "EXE=%~dp0P4SyncClient.exe"
if not exist "%EXE%" (
    echo ERROR: P4SyncClient.exe must be in the same folder as this installer!
    pause
    exit /b 1
)

echo Installing P4 Sync Background Client...
echo   Server: %SERVER_IP%:%SERVER_PORT%
echo   Mode:   Hidden System Tray Icon Only + Windows Startup
"%EXE%" --install --server %SERVER_IP% --port %SERVER_PORT% --silent
echo.
echo Installed! Look for the small P4 icon in your Windows System Tray (bottom-right).
timeout /t 3 >nul
