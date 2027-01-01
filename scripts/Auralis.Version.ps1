#requires -Version 5.1
function Get-AuralisSourceVersion {
    $projectPath = Join-Path $PSScriptRoot '../src/Auralis.App/Auralis.App.csproj'
    [xml]$project = Get-Content -LiteralPath $projectPath -Raw -Encoding UTF8
    $nodes = @($project.SelectNodes('/Project/PropertyGroup/Version'))
    if ($nodes.Count -ne 1) { throw 'The Auralis app project must declare one source version.' }
    $version = $nodes[0].InnerText.Trim()
    if ($version -notmatch '^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)(?:-[0-9A-Za-z.-]+)?(?:\+[0-9A-Za-z.-]+)?$') { throw 'Use a three-part source version such as 1.0.0 or 1.0.1-preview.1.' }
    return $version
}
