@echo off
rem The menu is built from its source (files\*.cs) by files\start.ps1, with the compiler and WPF that come with Windows, without a console window.
start "" /min powershell.exe -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File "%~dp0files\start.ps1"
