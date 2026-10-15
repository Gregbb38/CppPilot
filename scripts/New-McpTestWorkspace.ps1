param([string]$Destination)

$ErrorActionPreference = 'Stop'
$repositoryRoot = Split-Path -Parent $PSScriptRoot
$template = Join-Path $repositoryRoot 'tests\manual\VisualStudioMcp'
if ([string]::IsNullOrWhiteSpace($Destination)) {
    $Destination = Join-Path $repositoryRoot ('artifacts\manual-tests\run-' + (Get-Date -Format 'yyyyMMdd-HHmmss') + '-' + [Guid]::NewGuid().ToString('N').Substring(0, 6))
}
$destinationPath = [IO.Path]::GetFullPath($Destination)
$templatePath = [IO.Path]::GetFullPath($template)
if ($destinationPath.Equals($templatePath, [StringComparison]::OrdinalIgnoreCase) -or
    $destinationPath.StartsWith($templatePath + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Choose a destination outside the test templates.'
}
if (Test-Path -LiteralPath $destinationPath) { throw 'The destination already exists. Choose a new folder; existing workspaces are never overwritten.' }
$files = Get-ChildItem -LiteralPath $templatePath -File -Recurse |
    Where-Object { $_.FullName -notmatch '[\\/](bin|obj|\.vs)[\\/]' -and $_.Extension -notin @('.user', '.suo') }
New-Item -ItemType Directory -Path $destinationPath -Force | Out-Null
foreach ($file in $files) {
    $relativePath = $file.FullName.Substring($templatePath.Length + 1)
    $target = Join-Path $destinationPath $relativePath
    New-Item -ItemType Directory -Path (Split-Path -Parent $target) -Force | Out-Null
    Copy-Item -LiteralPath $file.FullName -Destination $target
}
Write-Output ('Workspace: ' + $destinationPath)
Write-Output ('Open: ' + (Join-Path $destinationPath 'CppPilot.ManualTests.sln'))
Write-Output ('Guide: ' + (Join-Path $destinationPath 'TESTS.fr.md'))
