# Run only from the installed custom-hooks directory, after Windows elevation.
param([string]$ChannelNames)
$ErrorActionPreference = 'Stop'
try {
    $root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
    $runner = Join-Path $PSScriptRoot 'Custom-Hooks.ps1'
    $helper = Join-Path $root 'helper/Auralis.DeviceSetup.exe'
    $receipt = Join-Path ([Environment]::GetFolderPath('CommonApplicationData')) 'Auralis/driver-receipt.json'
    if (!(Test-Path -LiteralPath $runner -PathType Leaf) -or !(Test-Path -LiteralPath $helper -PathType Leaf) -or !(Test-Path -LiteralPath $receipt -PathType Leaf)) { throw 'Driver recovery files are incomplete.' }
    & $runner -InstallPath $root -Phase before-install
    if ($ChannelNames) {
        & $helper rename-channels --receipt $receipt --names $ChannelNames | Out-Null
    } else {
        & $helper restart-driver --receipt $receipt | Out-Null
    }
    if ($LASTEXITCODE -ne 0) { throw "Driver restart failed with exit code $LASTEXITCODE." }
    $ready = $false
    for ($attempt = 0; $attempt -lt 20; $attempt++) {
        if ($attempt) { Start-Sleep -Milliseconds 500 }
        $output = & $helper driver-status --receipt $receipt
        if ($LASTEXITCODE -ne 0) { throw "Driver status failed with exit code $LASTEXITCODE." }
        $status = $output | ConvertFrom-Json
        if ($status.rebootRequired -isnot [bool] -or $status.allStarted -isnot [bool]) { throw 'Invalid driver status.' }
        if ($status.rebootRequired) { throw 'Windows requires a reboot.' }
        $devices = @($status.devices)
        $failed = @($devices | Where-Object { $_.present -ne $true -or $_.started -ne $true -or $_.problemCode -ne 0 -or $_.error })
        if ($status.allStarted -and $devices.Count -gt 0 -and !$failed.Count) { $ready = $true; break }
    }
    if (!$ready) { throw 'Auralis devices did not start.' }
    & $runner -InstallPath $root -Phase after-install
    exit 0
} catch {
    Write-Error $_
    exit 1
}
