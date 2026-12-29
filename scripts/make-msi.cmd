@echo off
rem Build the Windows MSI: double-click this, or run scripts\make-msi.cmd.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0make-msi.ps1" %*
exit /b %errorlevel%
