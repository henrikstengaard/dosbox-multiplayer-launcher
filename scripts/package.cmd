@echo off
setlocal
cd /d "%~dp0.."
if not exist "src\DosBoxMultiplayer.WinForms\bin\x86\Release\DosBoxMultiplayer.exe" (
  echo Release build not found. Run scripts\build.cmd first.
  exit /b 1
)
if exist "dist\staging" rmdir /s /q "dist\staging"
mkdir "dist\staging\profiles" || exit /b 1
mkdir "dist\staging\games" || exit /b 1
mkdir "dist\staging\templates" || exit /b 1
mkdir "dist\staging\screenshots" || exit /b 1
mkdir "dist\staging\docs" || exit /b 1
copy /y "src\DosBoxMultiplayer.WinForms\bin\x86\Release\DosBoxMultiplayer.exe" "dist\staging\" >nul || exit /b 1
copy /y "src\DosBoxMultiplayer.WinForms\bin\x86\Release\DosBoxMultiplayer.*.dll" "dist\staging\" >nul || exit /b 1
copy /y "README.md" "dist\staging\" >nul || exit /b 1
copy /y "templates\*.xml" "dist\staging\templates\" >nul || exit /b 1
copy /y "screenshots\README.md" "dist\staging\screenshots\" >nul || exit /b 1
if exist "screenshots\*.png" copy /y "screenshots\*.png" "dist\staging\screenshots\" >nul || exit /b 1
copy /y "docs\*.md" "dist\staging\docs\" >nul || exit /b 1
powershell -NoProfile -NonInteractive -Command "Compress-Archive -Path 'dist\staging\*' -DestinationPath 'dist\DosBoxMultiplayer-win-x86.zip' -Force"
if errorlevel 1 exit /b 1
