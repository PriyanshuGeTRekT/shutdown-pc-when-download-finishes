@echo off
setlocal
cd /d "%~dp0"
echo Building SleepWhenDone (Release)...
dotnet build SleepWhenDone.csproj -c Release -nologo -v minimal
if errorlevel 1 (
  echo Build failed.
  exit /b 1
)
if not exist dist mkdir dist
copy /y "bin\Release\net48\SleepWhenDone.exe" "dist\SleepWhenDone.exe" >nul
echo.
echo Done: dist\SleepWhenDone.exe
endlocal
