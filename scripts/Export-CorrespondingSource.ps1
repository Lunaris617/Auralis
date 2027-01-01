[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$OutputPath)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$repository = [IO.Path]::GetFullPath((Split-Path $PSScriptRoot -Parent)).TrimEnd('\')
$output = [IO.Path]::GetFullPath($OutputPath)
if (Test-Path -LiteralPath $output) { throw 'Choose a new corresponding-source archive path.' }
$roots = @('assets','docs','driver','installer','scripts','src','tests')
$rootNames = @('LICENSE','NOTICE.md','README.md','Directory.Build.props','global.json','Auralis.sln','.gitignore','.gitattributes','Start-Auralis.cmd')
$files = New-Object 'System.Collections.Generic.List[object]'
foreach ($name in $rootNames) {
    $candidate = Join-Path $repository $name
    if (Test-Path -LiteralPath $candidate -PathType Leaf) { $files.Add((Get-Item -LiteralPath $candidate)) }
}
foreach ($name in @('licenses') + $roots) {
    $directory = Join-Path $repository $name
    if (!(Test-Path -LiteralPath $directory -PathType Container)) { continue }
    foreach ($item in Get-ChildItem -LiteralPath $directory -Recurse -File -Force) {
        $relative = $item.FullName.Substring($repository.Length + 1).Replace('\','/')
        if ($relative -match '(^|/)(bin|obj|artifacts|upstream|x64|Debug|Release)(/|$)') { continue }
        if ($item.Extension -in @('.exe','.dll','.sys','.cat','.pfx','.p12','.key','.pvk','.pem','.dpapi','.cer','.log','.zip')) { continue }
        if ($relative -eq 'driver/package/test-signing.json') { continue }
        if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Source cannot include a link: $relative" }
        $files.Add($item)
    }
}
[void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($output))
Add-Type -AssemblyName System.IO.Compression
$stream = [IO.File]::Open($output,[IO.FileMode]::CreateNew)
$archive = New-Object IO.Compression.ZipArchive($stream,[IO.Compression.ZipArchiveMode]::Create,$false)
try {
    foreach ($file in $files | Sort-Object FullName) {
        $relative = $file.FullName.Substring($repository.Length + 1).Replace('\','/')
        $entry = $archive.CreateEntry($relative,[IO.Compression.CompressionLevel]::Optimal)
        $entry.LastWriteTime = [DateTimeOffset]::new(2000,1,1,0,0,0,[TimeSpan]::Zero)
        $inputStream = [IO.File]::OpenRead($file.FullName)
        $entryStream = $entry.Open()
        try { $inputStream.CopyTo($entryStream) } finally { $entryStream.Dispose();$inputStream.Dispose() }
    }
} finally { $archive.Dispose();$stream.Dispose() }
[pscustomobject]@{Path=$output;Sha256=(Get-FileHash -LiteralPath $output -Algorithm SHA256).Hash;Files=$files.Count;License='GPL-3.0-only'}
