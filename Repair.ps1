# Restores the "project" junction inside the launcher folder.
#
# ASCII ONLY on purpose. In v1.5 this file held a Cyrillic path and had to
# be saved as UTF-8 with BOM, because PowerShell 5.1 reads a BOM-less .ps1
# as ANSI and mangles the path. In v1.6 the project sits inside this very
# folder, so the path is plain ASCII and needs no BOM. Every Russian string
# lives in the .txt files instead.
#
# The junction exists so Play.cmd and Test.cmd can reach the project through
# "%~dp0project": cmd.exe mangles non-ASCII paths read from a .cmd file, and
# keeping that indirection here means the rest never has to care.

$ErrorActionPreference = 'Stop'

$target = Join-Path $PSScriptRoot 'AetherSequenceGD'
$link = Join-Path $PSScriptRoot 'project'

Write-Host 'Restoring the junction for the launcher...'
Write-Host ''

if (-not (Test-Path (Join-Path $target 'project.godot'))) {
    Write-Host "PROJECT NOT FOUND: $target" -ForegroundColor Red
    Write-Host ''
    Write-Host 'Fix the $target line in this file. Full path is in "Puti.txt".'
    Write-Host ''
    Read-Host 'Press Enter'
    exit 1
}

if (Test-Path (Join-Path $link 'project.godot')) {
    Write-Host 'Everything is already in place, nothing to do.' -ForegroundColor Green
} else {
    # Remove the junction only. Never delete the folder it points at: that is
    # the entire project.
    if (Test-Path $link) {
        [void](cmd /c "rmdir `"$link`"" 2>&1)
    }

    $result = cmd /c "mklink /J `"$link`" `"$target`"" 2>&1
    if (Test-Path (Join-Path $link 'project.godot')) {
        Write-Host 'Junction created.' -ForegroundColor Green
    } else {
        Write-Host 'COULD NOT CREATE THE JUNCTION.' -ForegroundColor Red
        Write-Host $result
        Write-Host ''
        Write-Host 'Right-click the launcher folder - Properties - Security,'
        Write-Host 'allow writing, then run this file again.'
        Write-Host ''
        Read-Host 'Press Enter'
        exit 1
    }
}

Write-Host ''
Write-Host "Junction ready: $link"
Write-Host ''
Read-Host 'Press Enter'