@echo off
setlocal
cd /d "%~dp0"

echo === SmartBus 5G: nisja e projektit ===

rem Backend (.NET) ne porten 5080
netstat -ano | findstr /R /C:":5080 .*LISTENING" >nul
if %errorlevel%==0 (
  echo [Backend] Po punon tashme ne http://localhost:5080
) else (
  echo [Backend] Po niset...
  start "SmartBus Backend" cmd /k "cd /d %~dp0backend\SmartBus.Api && dotnet run"
)

rem Frontend (Vite) ne porten 5173; npm.cmd shmang bllokimin e PowerShell
netstat -ano | findstr /R /C:":5173 .*LISTENING" >nul
if %errorlevel%==0 (
  echo [Frontend] Po punon tashme ne http://localhost:5173
) else (
  if not exist "frontend\node_modules" (
    echo [Frontend] Po instalohen varesite...
    pushd frontend
    call npm.cmd install
    popd
  )
  echo [Frontend] Po niset...
  start "SmartBus Frontend" cmd /k "cd /d %~dp0frontend && npm.cmd run dev"
)

echo.
echo Pret pak sekonda dhe po e hap shfletuesin...
timeout /t 8 /nobreak >nul
start http://localhost:5173
endlocal
