param(
    [Parameter(Mandatory = $true)][string]$Workspace,
    [string]$MSBuildPath,
    [switch]$CheckDelay
)

# Builds individual fixture projects only. Never builds a solution or runs the
# debugger/exception executable. Use a separate copy from the manual test run.
$ErrorActionPreference = 'Stop'
$workspacePath = [IO.Path]::GetFullPath($Workspace)
$templatePath = [IO.Path]::GetFullPath((Join-Path (Split-Path -Parent $PSScriptRoot) 'tests\manual\VisualStudioMcp'))
if ($workspacePath.Equals($templatePath, [StringComparison]::OrdinalIgnoreCase) -or
    $workspacePath.StartsWith($templatePath + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Validate a copied workspace, not the source templates.'
}
if (-not (Test-Path -LiteralPath (Join-Path $workspacePath 'CppPilot.ManualTests.sln'))) {
    throw 'Workspace must be a copy created by New-McpTestWorkspace.ps1.'
}
if ([string]::IsNullOrWhiteSpace($MSBuildPath)) {
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    if (-not (Test-Path -LiteralPath $vswhere)) { throw 'vswhere.exe is missing; pass -MSBuildPath explicitly.' }
    $MSBuildPath = & $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -find 'MSBuild\**\Bin\MSBuild.exe' | Select-Object -First 1
}
if ([string]::IsNullOrWhiteSpace($MSBuildPath) -or -not (Test-Path -LiteralPath $MSBuildPath)) {
    throw 'Install the Desktop C++ workload or pass the full MSBuild.exe path.'
}
$logs = Join-Path $workspacePath 'verification'
New-Item -ItemType Directory -Path $logs -Force | Out-Null
$cases = @(
    @{Name='CleanLibrary'; Success=$true; Codes=@()},
    @{Name='BrokenBuild'; Success=$false; Codes=@('C2065')},
    @{Name='WarningBuild'; Success=$true; Codes=@('C4100','C4244')},
    @{Name='LinkerFailure'; Success=$false; Codes=@('LNK2019','LNK1120')},
    @{Name='DebugSnapshot'; Success=$true; Codes=@()},
    @{Name='SlowBuild'; Success=$true; Codes=@()}
)
foreach ($case in $cases) {
    $project = Join-Path $workspacePath ('projects\' + $case.Name + '\' + $case.Name + '.vcxproj')
    $arguments = @($project, '/t:Rebuild', '/p:Configuration=Debug', '/p:Platform=x64', '/v:minimal', '/nologo')
    if (-not $CheckDelay) { $arguments += '/p:SkipFixtureDelay=true' }
    $timer = [Diagnostics.Stopwatch]::StartNew()
    $output = & $MSBuildPath @arguments 2>&1
    $exitCode = $LASTEXITCODE
    $timer.Stop()
    $text = $output | Out-String
    [IO.File]::WriteAllText((Join-Path $logs ($case.Name + '.log')), $text)
    if (($exitCode -eq 0) -ne $case.Success) { throw ('Unexpected build result for ' + $case.Name + '. See verification/' + $case.Name + '.log.') }
    foreach ($code in $case.Codes) {
        if ($text -notmatch ('\b' + $code + '\b')) { throw ('Expected diagnostic ' + $code + ' is missing from ' + $case.Name) }
    }
    if ($case.Name -eq 'CleanLibrary' -and $text -match '\bwarning\s+[A-Z]+[0-9]+') { throw 'CleanLibrary produced a warning.' }
    if ($case.Name -eq 'BrokenBuild' -and [regex]::Matches($text, '\bC2065\b').Count -lt 2) { throw 'BrokenBuild did not produce both intended errors.' }
    if ($CheckDelay -and $case.Name -eq 'SlowBuild' -and ($timer.Elapsed.TotalSeconds -lt 19 -or $text -notmatch 'CPPPILOT_FIXTURE')) {
        throw 'SlowBuild did not execute its deliberate delay.'
    }
    Write-Output ('PASS ' + $case.Name + ': expected ' + $(if ($case.Success) { 'success' } else { 'failure' }))
}
Write-Output ('Fixture logs: ' + $logs)
