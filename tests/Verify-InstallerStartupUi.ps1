#requires -Version 5.1
[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$InstallerPath,[string]$OutputPath)
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
$repository=Split-Path $PSScriptRoot -Parent
. (Join-Path $repository 'scripts/Auralis.Startup.ps1')
$available=Test-AuralisStartupAccount
$sid=[Security.Principal.WindowsIdentity]::GetCurrent().User.Value
if (!$OutputPath) { $OutputPath=Join-Path $repository ('artifacts/startup-option-ui-'+[guid]::NewGuid().ToString('N')) }
$output=[IO.Path]::GetFullPath($OutputPath)
if (Test-Path -LiteralPath $output) { throw 'Select a new output folder for the read-only UI check.' }
[void][IO.Directory]::CreateDirectory($output)
$checks=0
foreach ($requested in @($false,$true)) {
    $label=if ($requested) {'requested'} else {'default'}
    $snapshot=Join-Path $output ($label+'.png')
    $report=Join-Path $output ($label+'.json')
    $start=New-Object Diagnostics.ProcessStartInfo
    $start.FileName=[IO.Path]::GetFullPath($InstallerPath)
    $start.UseShellExecute=$false
    $start.CreateNoWindow=$true
    $start.WindowStyle=[Diagnostics.ProcessWindowStyle]::Hidden
    $start.Arguments='--snapshot "'+$snapshot+'" --report "'+$report+'" --preview options'+$(if ($requested) {' --register-elevated-startup'} else {''})
    $process=[Diagnostics.Process]::Start($start)
    try {
        if (!$process.WaitForExit(60000)) { $process.Kill(); throw 'Read-only setup preview timed out.' }
        if ($process.ExitCode -ne 0) { throw 'Read-only setup preview failed.' }
        $checks++
    } finally { $process.Dispose() }
    $actual=Get-Content -LiteralPath $report -Raw -Encoding UTF8 | ConvertFrom-Json
    if (!$actual.checksPassed -or !(Test-Path -LiteralPath $snapshot)) { throw 'Setup visual tree or snapshot check failed.' }
    $checks++
    $expected=$requested -and $available
    if ($actual.options.RegisterElevatedStartup -ne $expected -or ($expected -and $actual.options.StartupUserSid -cne $sid)) { throw 'The setup checkbox does not match consent and the initiating administrator account.' }
    $checks++
}
[ordered]@{checks=$checks;passed=$true;administratorAccountAvailable=$available;userSid=$sid;installed=$false;registryChanged=$false;tasksChanged=$false;output=$output} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $output 'verification.json') -Encoding UTF8
Write-Output ("$checks readonly installer startup UI checks passed. Administrator account available: $available")
