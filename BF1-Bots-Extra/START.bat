@echo off
setlocal
set "DIR=%~dp0files"
set "FW=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%DIR%\work" mkdir "%DIR%\work"
rem The menu is built from its source (files\*.cs) with the compiler and WPF that come with Windows.
if exist "%DIR%\work\Menu.exe" del "%DIR%\work\Menu.exe"
"%FW%\csc.exe" /nologo /codepage:65001 /target:winexe "/out:%DIR%\work\Menu.exe" "/reference:%FW%\WPF\PresentationFramework.dll" "/reference:%FW%\WPF\PresentationCore.dll" "/reference:%FW%\WPF\WindowsBase.dll" "/reference:%FW%\System.Xaml.dll" /reference:System.Core.dll /reference:System.Windows.Forms.dll "%DIR%\Ui.cs" "%DIR%\Menu.cs" "%DIR%\Servers.cs" "%DIR%\Behaviour.cs" "%DIR%\WeaponsMenu.cs" "%DIR%\VehiclesCatalog.cs" "%DIR%\VehiclesMenu.cs" "%DIR%\AiPatch.cs" "%DIR%\AiPatchFields.cs" "%DIR%\Network.cs" "%DIR%\Progress.cs" >"%DIR%\work\build.log" 2>&1
if exist "%DIR%\work\Menu.exe" (
  start "" "%DIR%\work\Menu.exe"
  exit /b 0
)
type "%DIR%\work\build.log"
echo Could not build the menu. / No se pudo crear el menu.
pause
exit /b 1
