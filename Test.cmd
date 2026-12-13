@echo off
cd /d "%~dp0"
dotnet run --project AetherSequenceGD/tools/Tests
if errorlevel 1 exit /b 1
dotnet run --project AetherSequenceGD/tools/VisualChecks
if errorlevel 1 exit /b 1
dotnet run --project AetherSequenceGD/tools/DirectionalChecks
