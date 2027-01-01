param(
    [Parameter(Mandatory=$true)][string]$InstallPath,
    [Parameter(Mandatory=$true)][ValidateSet('before-install','after-install')][string]$Phase
)
$ErrorActionPreference = 'Stop'
$config = Get-Content -LiteralPath (Join-Path $InstallPath 'app/custom-hooks/config.json') -Raw -Encoding UTF8 | ConvertFrom-Json
foreach ($file in @($config.files)) {
    $name = [string]$file.name
    if (!$name -or [IO.Path]::GetFileName($name) -cne $name) { throw 'Invalid custom file name.' }
    $path = Join-Path $InstallPath $name
    if (!(Test-Path -LiteralPath $path -PathType Leaf)) { throw "Missing custom file: $name" }
}
$command = if ($Phase -eq 'before-install') { [string]$config.before } else { [string]$config.after }
if (![string]::IsNullOrWhiteSpace($command)) {
    $oldPhase = $env:AURALIS_PHASE; $oldPath = $env:AURALIS_INSTALL_DIR
    try {
        $env:AURALIS_PHASE = $Phase; $env:AURALIS_INSTALL_DIR = $InstallPath
        Push-Location -LiteralPath $InstallPath
        try { & $env:ComSpec /d /s /c $command; $code = $LASTEXITCODE } finally { Pop-Location }
        if ($code -ne 1) { throw "$Phase command failed with exit code $code (expected 1)." }
    } finally { $env:AURALIS_PHASE = $oldPhase; $env:AURALIS_INSTALL_DIR = $oldPath }
}
