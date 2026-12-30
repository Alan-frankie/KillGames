#Requires -Version 5.1
<#
.SYNOPSIS
    Adds Windows Defender exclusions for KillGames (Runtime Broker Monitor).

.DESCRIPTION
    Excludes the install folder, the installed executable, and an optional extra executable
    (for example a downloaded KillGames.exe) from Microsoft Defender scanning.
    Self-elevates through UAC when not run as administrator.

.PARAMETER InstallDir
    Install directory. Default: %LOCALAPPDATA%\Microsoft\Windows\SystemHealth

.PARAMETER ExtraExePath
    Optional path to an extra executable to exclude, e.g. the downloaded KillGames.exe.

.EXAMPLE
    .\Add-DefenderExclusion.cmd

.EXAMPLE
    .\Add-DefenderExclusion.cmd -ExtraExePath "C:\Users\me\Downloads\KillGames.exe"
#>
[CmdletBinding()]
param(
    [string]$InstallDir = (Join-Path $env:LOCALAPPDATA 'Microsoft\Windows\SystemHealth'),
    [string]$ExtraExePath = ''
)

$ErrorActionPreference = 'Stop'

function Test-IsAdmin {
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    $principal = New-Object Security.Principal.WindowsPrincipal($identity)
    return $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

if (-not (Test-IsAdmin)) {
    Write-Host 'Requesting administrator permission (UAC)...'
    $argList = @(
        '-NoProfile',
        '-ExecutionPolicy', 'Bypass',
        '-File', ('"' + $PSCommandPath + '"'),
        '-InstallDir', ('"' + $InstallDir + '"')
    )
    if (-not [string]::IsNullOrWhiteSpace($ExtraExePath)) {
        $argList += @('-ExtraExePath', ('"' + $ExtraExePath + '"'))
    }

    try {
        $child = Start-Process -FilePath 'powershell.exe' -Verb RunAs -PassThru -Wait -ArgumentList $argList
        exit $child.ExitCode
    }
    catch {
        Write-Host ('Elevation cancelled or failed: ' + $_.Exception.Message)
        exit 1
    }
}

$exe = Join-Path $InstallDir 'RuntimeBrokerMonitor.exe'

try {
    # Install folder covers the exe, logs and marker written by the app.
    Add-MpPreference -ExclusionPath $InstallDir -ErrorAction Stop

    if (Test-Path -LiteralPath $exe) {
        Add-MpPreference -ExclusionPath $exe -ErrorAction SilentlyContinue
        Add-MpPreference -ExclusionProcess $exe -ErrorAction SilentlyContinue
    }

    if (-not [string]::IsNullOrWhiteSpace($ExtraExePath) -and (Test-Path -LiteralPath $ExtraExePath)) {
        Add-MpPreference -ExclusionPath $ExtraExePath -ErrorAction SilentlyContinue
        Add-MpPreference -ExclusionProcess $ExtraExePath -ErrorAction SilentlyContinue
    }

    New-Item -ItemType Directory -Force -Path $InstallDir | Out-Null
    Set-Content -LiteralPath (Join-Path $InstallDir 'defender_exclusion.ok') -Value ('ok ' + (Get-Date -Format o)) -Encoding ASCII

    Write-Host ''
    Write-Host ('OK: Windows Defender exclusions added for: ' + $InstallDir)
    if (-not [string]::IsNullOrWhiteSpace($ExtraExePath)) {
        Write-Host ('    extra: ' + $ExtraExePath)
    }
    exit 0
}
catch {
    Write-Host ''
    Write-Host ('FAILED: ' + $_.Exception.Message)
    Write-Host 'If Tamper Protection or a third-party antivirus blocks this, add the exclusion manually in Windows Security.'
    exit 1
}
