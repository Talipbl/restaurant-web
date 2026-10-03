@echo off
rem Restaurant BranchBox kaldirma. Cift tiklayin; onay ister, parametre almaz.
rem Yalnizca servisleri ve guvenlik duvari kuralini kaldirir; veri, kimlik, ayar ve veritabani kalir.
rem Bu dosya bilerek yalnizca ASCII icerir.
setlocal
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\uninstall.ps1"
set KOD=%ERRORLEVEL%
echo.
pause
exit /b %KOD%
