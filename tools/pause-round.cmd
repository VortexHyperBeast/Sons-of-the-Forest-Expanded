@echo off
rem Stops the test round and closes the game.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0console.ps1" pause
pause
