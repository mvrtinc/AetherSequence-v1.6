@echo off
title Aether Sequence v1.6 - build and run
cd /d "%~dp0"

rem ---------------------------------------------------------------------
rem THIS FILE MUST STAY ASCII ONLY. Do not add Russian text here.
rem
rem cmd.exe reads .cmd in the system ANSI codepage. On this machine that
rem is windows-1251 while the console is UTF-8, and any Russian text in
rem this file turned into garbage commands ("is not recognized as an
rem internal or external command"). All Russian instructions live in
rem "Kak igraat.txt" instead.
rem
rem The project folder is reached through "%~dp0project", a directory
rem junction. This file's own path contains no non-ASCII characters, so
rem the launcher folder can be moved or renamed freely.
rem ---------------------------------------------------------------------

set "PROJ=%~dp0project"
set "GODOT=C:\Godot\Godot_v4.6.2-stable_mono_win64_console.exe"

if not exist "%PROJ%\project.godot" (
  echo PROJECT NOT FOUND: "%PROJ%"
  echo.
  echo The junction is missing or points somewhere stale.
  echo Run Repair.cmd once, or read "Puti.txt".
  echo.
  pause
  exit /b 1
)

if not exist "%GODOT%" (
  echo GODOT NOT FOUND: "%GODOT%"
  echo.
  echo Fix the GODOT line above. Full path is in "Puti.txt".
  echo.
  pause
  exit /b 1
)

echo [1/2] Building C# ...
cd /d "%PROJ%"
dotnet build -v q --nologo
if errorlevel 1 (
  echo.
  echo BUILD FAILED. Details above.
  echo.
  pause
  exit /b 1
)

echo.
echo [2/2] Running ...
echo   WASD / arrows    move
echo   mouse            aim
echo   SHIFT            dash
echo   LEFT MOUSE       draw the bow (archer)
echo   1 2 3            pick a card
echo   1-6              runes: fire wind water earth dark light
echo   Z X C            quiver slots (archer)
echo   right mouse      flush runes (mage)
echo   F (hold)         light the crystal
echo   SPACE            dash-slash (samurai)
echo   R                echo of the void (samurai)
echo   V                ultimate (samurai)
echo   Alt+F4           quit
echo.
"%GODOT%" --path "%PROJ%"