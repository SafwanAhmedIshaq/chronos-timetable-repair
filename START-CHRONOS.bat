@echo off
REM One-click launcher for Chronos: starts the API and the web app, then opens the browser.
REM Double-click this file. Close the two black windows to stop Chronos.
cd /d "%~dp0"

if not exist "frontend\node_modules" (
  echo First run: installing web app packages, please wait...
  pushd frontend
  call npm install
  popd
)

start "Chronos API (keep open)" cmd /k "cd /d "%~dp0backend\src\Chronos.Api" && dotnet run --urls http://localhost:5080"
start "Chronos Web (keep open)" cmd /k "cd /d "%~dp0frontend" && npx ng serve --port 4200"

echo Starting Chronos... the browser will open in about 30 seconds.
timeout /t 30 /nobreak >nul
start "" http://localhost:4200
echo.
echo Chronos is running at http://localhost:4200
echo Login: admin / Chronos@123
echo To stop it, close the two "Chronos" windows.
timeout /t 10 >nul
