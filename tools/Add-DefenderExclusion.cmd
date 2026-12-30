@echo off
setlocal
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Add-DefenderExclusion.ps1" %*
set "RC=%ERRORLEVEL%"
echo.
if "%RC%"=="0" (
  echo Done. You can close this window.
) else (
  echo Failed or cancelled ^(exit code %RC%^). See message above.
)
pause
exit /b %RC%
