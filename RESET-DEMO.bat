@echo off
title Chronos - reset demo data
echo This puts Chronos back to a fresh exam week (all demo changes are removed).
echo.
cd /d "%~dp0backend\src\Chronos.Api"
for /f "tokens=5" %%p in ('netstat -ano ^| findstr ":5080" ^| findstr "LISTENING"') do taskkill /PID %%p /F >nul 2>&1
timeout /t 2 /nobreak >nul
del /q chronos.db chronos.db-shm chronos.db-wal 2>nul
start "Chronos API" cmd /k dotnet run --urls http://localhost:5080
echo Backend restarting with fresh data. Wait about 20 seconds, then refresh the browser
echo (http://localhost:4200) and sign in again.
echo.
pause
