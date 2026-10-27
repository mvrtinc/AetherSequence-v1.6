@echo off
title Aether Sequence v1.6 - repair
cd /d "%~dp0"

rem ASCII ONLY, see the note in Play.cmd.

powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Repair.ps1"