[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$repository = Split-Path $PSScriptRoot -Parent
Push-Location -LiteralPath $repository
try {
    $files = @(& git -c core.quotepath=false ls-files --cached)
    if ($LASTEXITCODE -ne 0 -or !$files.Count) { throw 'A populated Git index is required for the publication check.' }
    $forbidden = @($files | Where-Object {
        $_ -match '(^|/)(local-tools|reference|custom-patch|custom-patch-backup-[^/]*|starthelp)(/|$)' -or
        $_ -match '(^|/)(Configure-Custom-Patch\.(cmd|ps1)|Enable-ElevatedStartup\.ps1|noti\.md)$' -or
        $_ -match '(?i)\.(pfx|p12|key|pvk|pem|dpapi|exe|dll|sys|cat)$' -or
        $_ -like '*.local.g.cs'
    })
    if ($forbidden.Count) { throw ('Local-only files are present in the publication index. ' + ($forbidden -join ', ')) }
    foreach ($candidate in @('custom-patch/config.json','src/Auralis.App/CustomHooksData.local.g.cs','Configure-Custom-Patch.cmd','scripts/Enable-ElevatedStartup.ps1','artifacts/private/example.pfx')) {
        & git check-ignore --quiet -- $candidate
        if ($LASTEXITCODE -ne 0) { throw "Local file is not protected by ignore rules: $candidate" }
    }
    $source = Get-Content -LiteralPath (Join-Path $repository 'src/Auralis.App/CustomHooksData.cs') -Raw -Encoding UTF8
    if (!$source.Contains('Encoded = "";')) { throw 'The public default must not embed personal configuration.' }
    Write-Output ('Publication boundaries passed for ' + $files.Count + ' source files.')
} finally { Pop-Location }
