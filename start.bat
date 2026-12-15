@echo off
rem XDWorld-Multi launcher. Only Windows PowerShell is needed (no Python, no Git).
rem Next to the app files: run in place. Alone (e.g. on the Desktop): install into an XDWorld-Multi subfolder.
set "APP=%~dp0"
if not exist "%APP%index.html" if not exist "%APP%.git" set "APP=%~dp0XDWorld-Multi\"
if not exist "%APP%" mkdir "%APP%"
cd /d "%APP%"

if not exist "launcher.ps1" (
  echo Downloading launcher...
  powershell -NoProfile -ExecutionPolicy Bypass -Command "$ProgressPreference='SilentlyContinue'; [Net.ServicePointManager]::SecurityProtocol='Tls12'; Invoke-WebRequest -UseBasicParsing -Uri 'https://raw.githubusercontent.com/picasoda/XDWorld-Multi/main/launcher.ps1' -OutFile 'launcher.ps1'"
)
if not exist "launcher.ps1" (
  echo Could not download the launcher. Check the internet connection and try again.
  pause
  exit /b 1
)

rem The update may overwrite this .bat file, so run everything inside one parsed block.
(
  powershell -NoProfile -ExecutionPolicy Bypass -File "launcher.ps1"
  if errorlevel 1 pause
  exit /b
)
