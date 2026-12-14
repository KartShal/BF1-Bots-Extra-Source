@echo off
rem Trial: the next match starts without the wait (test-trial.ps1 -Trial next).
net session >nul 2>&1
if %errorlevel% neq 0 (
    powershell -NoProfile -Command "Start-Process -FilePath '%~f0' -Verb RunAs"
    exit /b
)
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0test-trial.ps1" -Trial next
