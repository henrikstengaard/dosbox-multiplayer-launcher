@echo off
setlocal
cd /d "%~dp0.."
if "%Configuration%"=="" set Configuration=Release
if defined FrameworkRoot (
  msbuild DosBoxMultiplayer.sln /t:Rebuild /p:Configuration=%Configuration% /p:Platform=x86 /p:TargetFrameworkRootPath="%FrameworkRoot%"
) else (
  msbuild DosBoxMultiplayer.sln /t:Rebuild /p:Configuration=%Configuration% /p:Platform=x86
)
if errorlevel 1 exit /b 1
tests\DosBoxMultiplayer.Tests\bin\x86\%Configuration%\DosBoxMultiplayer.Tests.exe
if errorlevel 1 exit /b 1
src\DosBoxMultiplayer.Network\Tests\bin\x86\%Configuration%\DiscoveryTests.exe
if errorlevel 1 exit /b 1
