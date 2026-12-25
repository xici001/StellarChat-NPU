@echo off
setlocal
pushd "%~dp0"
echo Installing local voice input for StellarChat. No microphone is opened by setup.
powershell.exe -NoProfile -ExecutionPolicy Bypass -File ".\Install.ps1" -SpeechInputOnly
if errorlevel 1 (echo Setup failed. Please see README.md.) else (echo Setup complete.)
popd
pause
