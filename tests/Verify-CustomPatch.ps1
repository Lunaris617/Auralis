# Exercise both installer call sites without opening a wizard, registering a
# device, changing certificate trust or requiring administrative rights.
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$repo = Split-Path $PSScriptRoot -Parent
$install = Join-Path $repo 'scripts/Install-Auralis.ps1'
$tree = [Management.Automation.Language.Parser]::ParseFile($install, [ref]$null, [ref]$null)
foreach ($fn in $tree.FindAll({ param($n) $n -is [Management.Automation.Language.FunctionDefinitionAst] -and
    $n.Name -in @('Get-AuralisCustomRunner','Complete-AuralisCustomInstall') }, $true)) {
    . ([scriptblock]::Create($fn.Extent.Text))
}
function Invoke-AuralisDeviceInstall($Helper, $Arguments) {
    $verb = $Arguments[0]
    Add-Content -LiteralPath $trace -Value $verb -Encoding Ascii
    if ($verb -eq 'driver-status') {
        $script:probes++
        $ready = ($script:probes -ge 2) -and $scenario -ne 'blocked'
        $device = @{ instanceId='test'; present=$true; started=$ready; problemCode=0; error=$null }
        if (!$ready) { $device.problemCode = 52 }
        return @{ Output = (@{ allStarted=$ready; devices=@($device); rebootRequired=($scenario -eq 'status-reboot') } | ConvertTo-Json -Depth 4) }
    }
    if ($verb -ne $operation) { throw "Unexpected helper action: $verb" }
    if ($scenario -eq 'helper-failure') { throw 'Helper failed' }
    @{ devices=@(@{instanceId='test'}); rebootRequired=($scenario -eq 'receipt-reboot') } | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $receiptPath
    if ($scenario -eq 'missing-after') { Remove-Item -LiteralPath $attachment }
    if ($scenario -eq 'changed') { Set-Content -LiteralPath $attachment -Value 'different' }
    return @{ Output=''; Diagnostics='' }
}
function Start-Sleep([int]$Milliseconds) { }
$InstallPath = Join-Path ([IO.Path]::GetTempPath()) ('Auralis patch ' + [guid]::NewGuid().ToString('N'))
$resolvedInstallPath = $InstallPath
$hooks = Join-Path $InstallPath 'app/custom-hooks'
[void][IO.Directory]::CreateDirectory($hooks)
$trace = Join-Path $InstallPath 'trace.txt'
$attachment = Join-Path $InstallPath 'second.txt'
$receiptPath = Join-Path $InstallPath 'receipt.json'
$installedHelper = Join-Path $InstallPath 'helper/Auralis.DeviceSetup.exe'
$driverArguments = @('install')
$arguments = @('update')
Copy-Item -LiteralPath (Join-Path $repo 'scripts/Custom-Hooks.ps1') -Destination $hooks
Set-Content -LiteralPath (Join-Path $InstallPath 'first.txt') -Value 'one'
$passed = 0
try {
    foreach ($operation in @('install','update')) {
        $source = if ($operation -eq 'install') { $install } else { Join-Path $repo 'scripts/Auralis.Update.ps1' }
        $body = Get-Content -LiteralPath $source -Raw -Encoding UTF8
        $start = $body.IndexOf('$hookRunner = Get-AuralisCustomRunner')
        $end = $body.IndexOf([char]10, $body.IndexOf('$rebootRequired = if ($hookRunner)', $start))
        $flow = [scriptblock]::Create($body.Substring($start,$end-$start))
        foreach ($scenario in @('ready','missing','changed','before-failure','before-zero','helper-failure','blocked','receipt-reboot','status-reboot','missing-after','after-failure','after-zero')) {
            $script:probes = 0
            [IO.File]::WriteAllText($trace,'')
            Set-Content -LiteralPath $attachment -Value 'two'
            if ($scenario -eq 'missing') { Move-Item -LiteralPath $attachment -Destination (Join-Path $hooks 'second.txt') -Force }
            $config = @{files=@(@{name='first.txt'},@{name='second.txt'});before='echo %AURALIS_PHASE%>>trace.txt& exit /b 1';after='echo %AURALIS_PHASE%>>trace.txt& exit /b 1'}
            if ($scenario -eq 'before-failure') { $config.before = 'exit /b 7' }
            if ($scenario -eq 'after-failure') { $config.after = 'exit /b 8' }
            if ($scenario -eq 'before-zero') { $config.before = 'exit /b 0' }
            if ($scenario -eq 'after-zero') { $config.after = 'exit /b 0' }
            $config | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $hooks 'config.json') -Encoding UTF8
            $failure = ''
            $rebootRequired = $false
            try { . $flow } catch { $failure = $_.Exception.Message }
            $sequence = @(Get-Content -LiteralPath $trace) -join ','
            $prefix = "before-install,$operation"
            $expected = switch ($scenario) {
                'missing'        { !$sequence -and $failure -like '*Missing custom file*' }
                'before-failure' { !$sequence -and $failure -like '*exit code 7*' }
                'before-zero'    { !$sequence -and $failure -like '*exit code 0 (expected 1)*' }
                'helper-failure' { $sequence -eq $prefix -and $failure -eq 'Helper failed' }
                'blocked'        { $failure -like '*Code 52*' -and $sequence -notmatch 'after-install' }
                'receipt-reboot' { !$failure -and $rebootRequired -and $sequence -eq $prefix }
                'status-reboot'  { !$failure -and $rebootRequired -and $sequence -eq "$prefix,driver-status" }
                'missing-after'  { $failure -like '*Missing custom file*' -and $sequence -notmatch 'after-install' }
                'after-failure'  { $failure -like '*exit code 8*' }
                'after-zero'     { $sequence -eq "$prefix,driver-status,driver-status" -and $failure -like '*exit code 0 (expected 1)*' }
                default          { !$failure -and !$rebootRequired -and $sequence -eq "$prefix,driver-status,driver-status,after-install" }
            }
            if (!$expected) { throw "$operation $scenario failed. Trace: $sequence. Error: $failure" }
            $passed++
        }
    }
    Write-Output "$passed custom install/update scenarios passed"
} finally {
    if ([IO.Path]::GetDirectoryName($InstallPath) -eq [IO.Path]::GetTempPath().TrimEnd('\') -and
        [IO.Path]::GetFileName($InstallPath) -match '^Auralis patch [a-f0-9]{32}$') {
        Remove-Item -LiteralPath $InstallPath -Recurse -Force
    }
}
