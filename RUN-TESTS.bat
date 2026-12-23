@echo off
title Chronos - automated tests
echo Running the 14 automated Chronos tests (unit + API integration)...
echo.
cd /d "%~dp0backend"
dotnet test --artifacts-path "%~dp0.test-artifacts" --logger "console;verbosity=normal"
echo.
pause
