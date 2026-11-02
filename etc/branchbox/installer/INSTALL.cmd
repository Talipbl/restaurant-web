@echo off
rem Restaurant BranchBox kurulumu. Cift tiklayin; parametre almaz.
rem Betik calistirma izni yalnizca bu islem icin verilir (-ExecutionPolicy Bypass);
rem makinenin kalici calistirma ilkesi degismez. Bu dosya bilerek yalnizca ASCII icerir.
setlocal
rem Internetten indirilen dosyalarin "baska bilgisayardan geldi" engeli once kaldirilir;
rem yoksa betikler ve yonetici olarak yeniden acilan bu dosya engellenebilir.
powershell.exe -NoProfile -ExecutionPolicy Bypass -Command "Get-ChildItem -LiteralPath '%~dp0' -Recurse -File | Unblock-File"
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\install.ps1"
set KOD=%ERRORLEVEL%
rem 0 = tamam, 2 = betik sebebi kendisi anlatti, 5 = yonetici izni verilmedi.
rem Baska bir kod betigin hic calisamadigini gosterir (or. grup ilkesi).
if not "%KOD%"=="0" if not "%KOD%"=="2" if not "%KOD%"=="5" (
  echo.
  echo Kurulum betigi calistirilamadi, cikis kodu %KOD%. Hata yukarida.
  echo Makinede grup ilkesi PowerShell betiklerini engelliyor olabilir;
  echo bu durumda BT yoneticinizle gorusun.
)
echo.
pause
exit /b %KOD%
