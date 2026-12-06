@echo off
setlocal
cd /d "%~dp0"
if not defined GODOT_EXE set "GODOT_EXE=godot"
where "%GODOT_EXE%" >nul 2>nul
if errorlevel 1 if not exist "%GODOT_EXE%" (
  echo Set GODOT_EXE to the Godot 4.6.2 .NET executable, or open AetherSequenceGD/project.godot in the editor.
  pause
  exit /b 1
)
dotnet build AetherSequenceGD/AetherSequenceGD.csproj --nologo
if errorlevel 1 exit /b 1
"%GODOT_EXE%" --editor --path "%~dp0AetherSequenceGD" --headless --import
if errorlevel 1 exit /b 1
"%GODOT_EXE%" --path "%~dp0AetherSequenceGD"
