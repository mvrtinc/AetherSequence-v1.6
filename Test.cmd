@echo off
title Aether Sequence v1.6 - tests
cd /d "%~dp0"

rem ASCII ONLY, see the note in Play.cmd.

set "PROJ=%~dp0project"

if not exist "%PROJ%\project.godot" (
  echo PROJECT NOT FOUND: "%PROJ%"
  echo Run Repair.cmd once, or read "Puti.txt".
  echo.
  pause
  exit /b 1
)

cd /d "%PROJ%"

echo === Tests: ported logic ===
dotnet run --project tools\Tests -v q --nologo
if errorlevel 1 (
  echo.
  echo TESTS FAILED. List is above.
  echo.
  pause
  exit /b 1
)

echo.
echo === Build: game ===
dotnet build -v q --nologo
if errorlevel 1 (
  echo.
  echo BUILD FAILED. Details above.
  echo.
  pause
  exit /b 1
)

echo.
echo All good. Run Play.cmd to start the game.
pause