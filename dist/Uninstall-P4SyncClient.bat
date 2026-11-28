@echo off
setlocal
set "INSTALLED=%LOCALAPPDATA%\P4SyncClient\P4SyncClient.exe"
if exist "%INSTALLED%" (
    "%INSTALLED%" --uninstall
) else if exist "%~dp0P4SyncClient.exe" (
    "%~dp0P4SyncClient.exe" --uninstall
) else (
    echo P4 Sync Client is not installed.
    pause
)
