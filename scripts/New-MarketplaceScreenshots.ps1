param(
    # Where the PNG files are written.
    [string]$OutputPath = (Join-Path (Split-Path -Parent $PSScriptRoot) 'docs\marketplace\screenshots'),
    # Visual Studio shown in the screenshots; each uses its own CppPilot package.
    [ValidateSet('2026', '2019')]
    [string]$VisualStudio = '2026',
    # AI CLI that produces the results shown.
    [ValidateSet('Codex', 'Claude')]
    [string]$Provider = 'Codex',
    # Interface language of Visual Studio and CppPilot; its Visual Studio language pack must be installed.
    [ValidateSet('en', 'fr', 'de', 'it', 'es')]
    [string]$Language = 'en',
    [int]$Width = 1600,
    [int]$Height = 900,
    # Screenshot numbers to take (101 to 107), or 'all'.
    [string]$Only = 'all',
    # Reuse the CppPilot build already installed in the experimental instance.
    [switch]$SkipInstall
)

# Takes the Marketplace screenshots from the real extension: an experimental instance of
# Visual Studio opens the manual test solutions, runs each CppPilot feature with the selected
# AI CLI, and saves the window. It takes the screen for about 15 minutes: do not type while
# it runs. Review every image before publishing; AI answers vary between runs.
#
#   01-home.png              CppPilot Home
#   02-build-errors.png      Build errors explained, with fix cards
#   03-review.png            Review of the current changes before a commit
#   04-chat.png              Explain with CppPilot, answered in AI Chat
#   05-crash-analysis.png    Crash dump opened in the debugger and analyzed
#   06-project-analysis.png  Solution configuration analysis
#   07-settings.png          AI CLI Settings

$arguments = @(
    '-NoProfile', '-STA', '-ExecutionPolicy', 'Bypass',
    '-File', (Join-Path $PSScriptRoot 'Test-ManualScenarios.ps1'),
    '-Screenshots', $OutputPath,
    '-Scenario', $Only,
    '-VisualStudio', $VisualStudio,
    '-Provider', $Provider,
    '-Language', $Language,
    '-ScreenshotWidth', $Width,
    '-ScreenshotHeight', $Height)
if ($SkipInstall) { $arguments += '-SkipInstall' }
& powershell.exe @arguments
if ($LASTEXITCODE -ne 0) { throw 'Some screenshots could not be taken; see the messages above.' }
Get-ChildItem $OutputPath -Filter '*.png' | Sort-Object Name | ForEach-Object { $_.FullName }
