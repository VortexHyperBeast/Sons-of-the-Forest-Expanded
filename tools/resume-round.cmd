@echo off
rem Goes on with the test round. Leave this window open.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0console.ps1" round
pause
