@echo off
rem Double-click to install, update or remove Sons of the Forest Expanded. It runs install.ps1, which is next to this file, in this window.
rem "Bypass" lets Windows run that one downloaded script. Nothing is changed in your PowerShell settings.
rem No ( ) blocks: a folder name such as "Expanded (1)" would break them.
if not exist "%~dp0install.ps1" goto unzip
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0install.ps1" %*
set "result=%errorlevel%"
echo.
pause
exit /b %result%
:unzip
echo Unzip the whole download first: right-click the zip file, "Extract All", then start Install.cmd in the new folder.
echo.
pause
exit /b 1
