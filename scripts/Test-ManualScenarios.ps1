param(
    # Scenario numbers from RESULTATS.fr.md order, or 'all'.
    [string[]]$Scenario = @('all'),
    # Also run scenarios that call the AI CLI (fixes, analyses). They cost tokens and vary between runs.
    [switch]$IncludeAi,
    # Also open a second experimental instance to check MCP isolation.
    [switch]$IncludeIsolation,
    # Reuse the CppPilot build already installed in the experimental instance.
    [switch]$SkipInstall,
    # Leave the experimental instance open at the end.
    [switch]$KeepOpen,
    # Visual Studio to test; each uses its own CppPilot package.
    [ValidateSet('2026', '2019')]
    [string]$VisualStudio = '2026'
)

# Drives a Visual Studio experimental instance through the manual scenarios of
# tests/manual/VisualStudioMcp/TESTS.fr.md and writes RESULTATS-auto.md in a fresh workspace.
# The instance takes the screen: do not type while it runs.
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.GetApartmentState() -ne 'STA') {
    $arguments = @('-NoProfile', '-STA', '-ExecutionPolicy', 'Bypass', '-File', $PSCommandPath) + $args
    foreach ($entry in $PSBoundParameters.GetEnumerator()) {
        if ($entry.Value -is [switch]) { if ($entry.Value) { $arguments += '-' + $entry.Key } }
        else { $arguments += '-' + $entry.Key; $arguments += ($entry.Value -join ',') }
    }
    & powershell.exe @arguments
    exit $LASTEXITCODE
}

$repositoryRoot = Split-Path -Parent $PSScriptRoot
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Net.Http
Add-Type -Path (Join-Path $PSScriptRoot 'ManualScenarios\VisualStudioAutomation.cs') -ReferencedAssemblies UIAutomationClient, UIAutomationTypes
$A = [Windows.Automation.AutomationElement]
$CommandSet = '{C5C49E45-18C6-4CFA-9BB7-C2E7B46F8FA6}'
$results = New-Object Collections.Generic.List[object]

function Write-Step([string]$text) { Write-Host ('[' + (Get-Date -Format 'HH:mm:ss') + '] ' + $text) }
function Assert([bool]$condition, [string]$message) { if (-not $condition) { throw $message } }

# ---------------------------------------------------------------- installation
$vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$range = if ($VisualStudio -eq '2019') { '[16.0,17.0)' } else { '[18.0,19.0)' }
$devenv = & $vswhere -version $range -property productPath | Select-Object -First 1
Assert (-not [string]::IsNullOrWhiteSpace($devenv)) "Visual Studio $VisualStudio is not installed."
$installer = Join-Path (Split-Path -Parent $devenv) 'VSIXInstaller.exe'
$package = if ($VisualStudio -eq '2019') { 'CppPilot.VS2019' } else { 'CppPilot' }
$output = Join-Path $repositoryRoot "src\$package\bin\Release\net472"
$vsix = Join-Path $output "$package.vsix"
$library = Join-Path $output "$package.dll"
$ExtensionId = "$package.e2b3ac36-7184-4e7d-be91-ba4c9984df91"
if (-not $SkipInstall) {
    $running = @(Get-CimInstance Win32_Process -Filter "Name='devenv.exe'" | Where-Object { $_.CommandLine -match '/rootsuffix\s+Exp' })
    Assert ($running.Count -eq 0) 'Close every Visual Studio experimental instance before installing CppPilot.'
    Write-Step "Building $package (Release)"
    if ($VisualStudio -eq '2019') {
        # The VS2019 package needs the .NET Framework MSBuild.
        $msbuild = & $vswhere -latest -requires Microsoft.Component.MSBuild -find 'MSBuild\**\Bin\MSBuild.exe' | Select-Object -First 1
        & $msbuild (Join-Path $repositoryRoot 'src\CppPilot.VS2019\CppPilot.VS2019.csproj') /t:Build /p:Configuration=Release /m /v:q /nologo | Out-Null
    } else {
        & dotnet build (Join-Path $repositoryRoot 'src\CppPilot\CppPilot.csproj') -c Release --nologo -v:q | Out-Null
    }
    Assert ($LASTEXITCODE -eq 0) 'The CppPilot build failed.'
    Write-Step 'Installing CppPilot in the experimental instance'
    Start-Process $installer -ArgumentList @('/quiet', '/rootSuffix:Exp', "/u:$ExtensionId") -Wait | Out-Null
    $install = Start-Process $installer -ArgumentList @('/quiet', '/rootSuffix:Exp', "`"$vsix`"") -Wait -PassThru
    Assert ($install.ExitCode -eq 0) ('VSIXInstaller failed with exit code ' + $install.ExitCode + '.')
    # Visual Studio keeps a stale extension cache otherwise and does not load the new build.
    Start-Process $devenv -ArgumentList @('/rootsuffix', 'Exp', '/updateconfiguration') -Wait | Out-Null
}

# Localized labels: the instance shows CppPilot in the Visual Studio language.
[Reflection.Assembly]::LoadFrom((Join-Path (Split-Path $library) 'Newtonsoft.Json.dll')) | Out-Null
$localizer = [Reflection.Assembly]::LoadFrom($library).GetType('CppPilot.CppPilotLocalizer')
$flags = [Reflection.BindingFlags]'Static,Public,NonPublic'
$translations = $localizer.GetField('Translations', $flags).GetValue($null)
$script:language = 'en'
function T([string]$english) {
    if ($script:language -ne 'en' -and $translations.ContainsKey($script:language) -and $translations[$script:language].ContainsKey($english)) {
        return $translations[$script:language][$english]
    }
    return $english
}

# ---------------------------------------------------------------- Visual Studio
function New-Workspace {
    $path = & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'New-McpTestWorkspace.ps1') |
        Where-Object { $_ -like 'Workspace: *' } | ForEach-Object { $_.Substring(11) }
    return $path
}

# A new experimental instance first asks to sign in and to pick settings (English UI only).
function Skip-FirstLaunch($process) {
    foreach ($window in $A::RootElement.FindAll('Children', (New-Object Windows.Automation.PropertyCondition($A::ProcessIdProperty, $process.Id)))) {
        try {
            foreach ($name in 'Not now, maybe later.', 'Start Visual Studio') {
                # The sign-in link has a plain text twin with the same name; take the clickable one.
                $element = $window.FindFirst('Descendants', (New-Object Windows.Automation.AndCondition(
                    (New-Object Windows.Automation.PropertyCondition($A::NameProperty, $name)),
                    (New-Object Windows.Automation.PropertyCondition($A::IsInvokePatternAvailableProperty, $true)))))
                if ($null -ne $element) { Invoke-Element $element; return }
            }
        } catch { }
    }
}

function Start-Instance([string]$workspace) {
    $solution = Join-Path $workspace 'CppPilot.ManualTests.sln'
    $process = Start-Process -FilePath $devenv -ArgumentList @("`"$solution`"", '/rootsuffix', 'Exp') -PassThru
    $timer = [Diagnostics.Stopwatch]::StartNew()
    $dte = $null
    while ($null -eq $dte -and $timer.Elapsed.TotalSeconds -lt 180) {
        Start-Sleep -Milliseconds 500
        Skip-FirstLaunch $process
        $dte = [CppPilot.ManualScenarios.VisualStudioAutomation]::FindDte($process.Id)
    }
    Assert ($null -ne $dte) 'Visual Studio did not register its automation object.'
    while ($timer.Elapsed.TotalSeconds -lt 240) {
        $ready = $false
        try { $null = $dte.Commands.Item($CommandSet, 0x010A); $ready = (Get-Projects $dte).Count -eq 6 } catch { }
        if ($ready) { break }
        Start-Sleep -Seconds 1
    }
    Assert ((Get-Projects $dte).Count -eq 6) 'The test solution or CppPilot did not load.'
    return [pscustomobject]@{ Process = $process; Dte = $dte; Workspace = $workspace; Mcp = $null }
}

function Get-Projects($dte) {
    $found = New-Object Collections.Generic.List[object]
    function Add-Project($project) {
        if ($project.Kind -eq '{66A26720-8FB5-11D2-AA7E-00C04F688DDE}') {
            for ($i = 1; $i -le $project.ProjectItems.Count; $i++) {
                $child = $project.ProjectItems.Item($i).SubProject
                if ($null -ne $child) { Add-Project $child }
            }
        } else { $found.Add($project) }
    }
    $projects = $dte.Solution.Projects
    for ($i = 1; $i -le $projects.Count; $i++) { Add-Project $projects.Item($i) }
    return $found
}

function Invoke-CppPilotCommand($instance, [int]$id) {
    $instance.Dte.ExecuteCommand($instance.Dte.Commands.Item($CommandSet, $id).Name)
}

# Selects the project in Solution Explorer like a click (its DTE object is not reachable from PowerShell).
function Select-Project($instance, [string]$name) {
    $instance.Dte.Windows.Item('{3AE79031-E1BC-11D0-8F78-00A0C9110057}').Activate()
    Start-Sleep -Milliseconds 500
    if ($name -ne 'DebugSnapshot') {
        $folder = Find-TreeItem $instance 'Fixtures'
        Assert ($null -ne $folder) 'The Fixtures solution folder is not visible in Solution Explorer.'
        $folder.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
        Start-Sleep -Milliseconds 500
    }
    $item = Find-TreeItem $instance $name
    Assert ($null -ne $item) "$name is not visible in Solution Explorer."
    $item.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select()
    Wait-Until { $instance.Dte.SelectedItems.Count -eq 1 -and $instance.Dte.SelectedItems.Item(1).Project.UniqueName -eq (Get-UniqueName $name) } 10 "$name could not be selected."
}

function Get-UniqueName([string]$project) { return "projects\$project\$project.vcxproj" }

# The toolbar commands work where SolutionConfiguration2.PlatformName is not reachable from PowerShell.
function Set-Configuration($instance, [string]$name, [string]$platform) {
    $instance.Dte.ExecuteCommand('Build.SolutionConfigurations', $name)
    $instance.Dte.ExecuteCommand('Build.SolutionPlatforms', $platform)
}

function Invoke-ProjectBuild($instance, [string]$project, [bool]$wait = $true) {
    $instance.Dte.Solution.SolutionBuild.BuildProject('Debug', (Get-UniqueName $project), $wait)
}

function Test-BuildRunning($instance) { return $instance.Dte.Solution.SolutionBuild.BuildState -eq 2 }

function Wait-Until([scriptblock]$condition, [int]$seconds, [string]$message) {
    $timer = [Diagnostics.Stopwatch]::StartNew()
    while ($timer.Elapsed.TotalSeconds -lt $seconds) {
        if (& $condition) { return }
        Start-Sleep -Milliseconds 300
    }
    throw $message
}

# Forces SlowBuild to compile again, so its 20-second delay runs.
function Reset-SlowBuild($instance) {
    $file = Join-Path $instance.Workspace 'projects\SlowBuild\slow.cpp'
    Add-Content -Path $file -Value ('// Changed by Test-ManualScenarios at ' + (Get-Date -Format o))
}

# ---------------------------------------------------------------- CppPilot log
$logDirectory = Join-Path $env:LOCALAPPDATA 'CppPilot\logs'
function Get-LogPath { Join-Path $logDirectory ('cpppilot-' + [DateTime]::UtcNow.ToString('yyyyMMdd') + '.log') }
function Read-LogFrom([long]$offset) {
    $path = Get-LogPath
    if (-not (Test-Path $path)) { return '' }
    $stream = New-Object IO.FileStream($path, 'Open', 'Read', 'ReadWrite')
    try {
        if ($offset -gt $stream.Length) { $offset = 0 }
        $stream.Position = $offset
        return (New-Object IO.StreamReader($stream)).ReadToEnd()
    } finally { $stream.Dispose() }
}
function Get-LogMark { $path = Get-LogPath; if (Test-Path $path) { (Get-Item $path).Length } else { 0 } }
function Wait-Log([long]$mark, [string]$pattern, [int]$seconds) {
    Wait-Until { (Read-LogFrom $mark) -match $pattern } $seconds "The CppPilot log never reported: $pattern"
}

# ---------------------------------------------------------------- UI Automation
function Get-Window($instance) {
    # The main window can be briefly unavailable, for example while another instance closes.
    for ($attempt = 0; $attempt -lt 20; $attempt++) {
        $instance.Process.Refresh()
        if ($instance.Process.MainWindowHandle -ne [IntPtr]::Zero) {
            try { return $A::FromHandle($instance.Process.MainWindowHandle) } catch { }
        }
        $window = $A::RootElement.FindFirst('Children', (New-Object Windows.Automation.PropertyCondition($A::ProcessIdProperty, $instance.Process.Id)))
        if ($null -ne $window) { return $window }
        Start-Sleep -Milliseconds 500
    }
    throw 'The Visual Studio window is not available.'
}
function Find-Id($instance, [string]$id) {
    (Get-Window $instance).FindFirst('Descendants', (New-Object Windows.Automation.PropertyCondition($A::AutomationIdProperty, $id)))
}
function Find-AllId($instance, [string]$id) {
    @((Get-Window $instance).FindAll('Descendants', (New-Object Windows.Automation.PropertyCondition($A::AutomationIdProperty, $id))))
}
function Find-Button($instance, [string]$label) {
    (Get-Window $instance).FindFirst('Descendants', (New-Object Windows.Automation.AndCondition(
        (New-Object Windows.Automation.PropertyCondition($A::NameProperty, $label)),
        (New-Object Windows.Automation.PropertyCondition($A::ControlTypeProperty, [Windows.Automation.ControlType]::Button)))))
}
function Find-TreeItem($instance, [string]$name) {
    (Get-Window $instance).FindFirst('Descendants', (New-Object Windows.Automation.AndCondition(
        (New-Object Windows.Automation.PropertyCondition($A::ControlTypeProperty, [Windows.Automation.ControlType]::TreeItem)),
        (New-Object Windows.Automation.PropertyCondition($A::NameProperty, $name)))))
}
function Invoke-Element($element) { $element.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke() }
# Leaves Visual Studio idle between scenarios: no CppPilot operation and no build running.
function Reset-State($instance) {
    $cancel = Find-Id $instance 'CancelOperationButton'
    if ($null -ne $cancel -and $cancel.Current.IsEnabled -and -not $cancel.Current.IsOffscreen) { Invoke-Element $cancel }
    Wait-Until { -not (Test-BuildRunning $instance) } 120 'A previous build is still running.'
}

function Get-McpFiles($instance) {
    @(Get-ChildItem $env:TEMP -Directory -Filter "CppPilot-MCP-$($instance.Process.Id)-*" -ErrorAction SilentlyContinue |
        Get-ChildItem -Filter '*.json' -ErrorAction SilentlyContinue)
}

function Get-ResultText($instance) {
    $document = Find-Id $instance 'ResultDocument'
    if ($null -eq $document) { return '' }
    return $document.GetCurrentPattern([Windows.Automation.TextPattern]::Pattern).DocumentRange.GetText(-1)
}

function Send-ChatMessage($instance, [string]$text) {
    Invoke-CppPilotCommand $instance 0x0108
    Wait-Until { $null -ne (Find-Id $instance 'ChatInput') } 30 'AI Chat did not open.'
    (Find-Id $instance 'ChatInput').GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue($text)
    Invoke-Element (Find-Id $instance 'SendChatButton')
}

# Dialogs are separate top-level windows; search only this process, skipping windows that close.
function Find-InProcessWindows($instance, [string]$id) {
    $windows = $A::RootElement.FindAll('Children', (New-Object Windows.Automation.PropertyCondition($A::ProcessIdProperty, $instance.Process.Id)))
    foreach ($window in $windows) {
        try {
            $element = $window.FindFirst('Descendants', (New-Object Windows.Automation.PropertyCondition($A::AutomationIdProperty, $id)))
            if ($null -ne $element) { return $element }
        } catch { }
    }
    return $null
}

# Opens AI CLI Settings (a modal dialog), sets the integrated MCP option and saves.
function Set-IntegratedMcp($instance, [bool]$enabled) {
    Invoke-CppPilotCommand $instance 0x010A
    Wait-Until { $null -ne (Find-Id $instance 'HomeAgentCliSettingsButton') } 20 'CppPilot Home did not open.'
    [CppPilot.ManualScenarios.VisualStudioAutomation]::InvokeLater((Find-Id $instance 'HomeAgentCliSettingsButton'))
    Wait-Until {
        $script:dialogCheckBox = (Find-InProcessWindows $instance 'VisualStudioMcpCheckBox')
        $null -ne $script:dialogCheckBox
    } 30 'AI CLI Settings did not open.'
    $checkBox = $script:dialogCheckBox
    $toggle = $checkBox.GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern)
    if (($toggle.Current.ToggleState -eq 'On') -ne $enabled) { $toggle.Toggle() }
    $dialog = [Windows.Automation.TreeWalker]::ControlViewWalker.GetParent($checkBox)
    while ($null -ne $dialog -and $dialog.Current.ControlType -ne [Windows.Automation.ControlType]::Window) {
        $dialog = [Windows.Automation.TreeWalker]::ControlViewWalker.GetParent($dialog)
    }
    $save = $dialog.FindFirst('Descendants', (New-Object Windows.Automation.PropertyCondition($A::NameProperty, (T 'Save settings'))))
    Assert ($null -ne $save) 'The Save settings button was not found.'
    [CppPilot.ManualScenarios.VisualStudioAutomation]::InvokeLater($save)
    Wait-Until { $null -eq (Find-InProcessWindows $instance 'VisualStudioMcpCheckBox') } 30 'AI CLI Settings did not close after saving.'
}

function Get-OperationTitle($instance) { $title = Find-Id $instance 'OperationTitleText'; if ($title) { $title.Current.Name } else { '' } }
# The page header drops the trailing ellipsis of a status.
function Test-OperationTitle($instance, [string]$english) { (Get-OperationTitle $instance) -eq (T $english).TrimEnd('.') }

# Cards in display order: code/location heading, status and button states.
function Get-Cards($instance) {
    $headings = Find-AllId $instance 'DiagnosticHeading'
    $statuses = Find-AllId $instance 'DiagnosticStatus'
    $opens = Find-AllId $instance 'OpenDiagnosticButton'
    $fixes = Find-AllId $instance 'FixDiagnosticButton'
    for ($i = 0; $i -lt $headings.Count; $i++) {
        [pscustomobject]@{
            Heading = $headings[$i].Current.Name
            Status = if ($i -lt $statuses.Count) { $statuses[$i].Current.Name } else { '' }
            CanOpen = $i -lt $opens.Count -and $opens[$i].Current.IsEnabled
            FixButton = if ($i -lt $fixes.Count) { $fixes[$i] } else { $null }
        }
    }
}

function Wait-PermissionPrompt($instance, [int]$seconds = 20) {
    $label = T 'Deny'
    Wait-Until { $null -ne (Find-Button $instance $label) } $seconds 'The Visual Studio permission prompt did not appear.'
}
function Submit-PermissionPrompt($instance, [string]$english) { Invoke-Element (Find-Button $instance (T $english)) }

# ---------------------------------------------------------------- MCP
function Start-Mcp($instance) {
    if ($null -ne $instance.Mcp) { return }
    Write-Step 'Starting the integrated MCP server with a one-word chat request'
    $mark = Get-LogMark
    Send-ChatMessage $instance 'Answer only OK. Do not use any tool.'
    $pattern = "CppPilot-MCP-$($instance.Process.Id)-*"
    Wait-Until { @(Get-ChildItem $env:TEMP -Directory -Filter $pattern -ErrorAction SilentlyContinue | Get-ChildItem -Filter '*.json').Count -gt 0 } 120 `
        'The integrated MCP server did not start. Check that it is enabled in AI CLI Settings.'
    Wait-Log $mark 'Operation (completed|failed|cancelled): SendChatMessageAsync' 180
    $file = Get-ChildItem $env:TEMP -Directory -Filter $pattern | Get-ChildItem -Filter '*.json' | Select-Object -First 1
    $server = (Get-Content $file.FullName -Raw | ConvertFrom-Json).mcpServers.cpppilot_visualstudio
    $client = New-Object Net.Http.HttpClient
    $client.Timeout = [TimeSpan]::FromMinutes(6)
    $client.DefaultRequestHeaders.TryAddWithoutValidation('Authorization', $server.headers.Authorization) | Out-Null
    $client.DefaultRequestHeaders.TryAddWithoutValidation('Accept', 'application/json, text/event-stream') | Out-Null
    $instance.Mcp = [pscustomobject]@{ Url = $server.url; Client = $client; Token = $server.headers.Authorization }
}

function Start-McpCall($instance, [string]$tool, [hashtable]$arguments = @{}) {
    Start-Mcp $instance
    $body = @{ jsonrpc = '2.0'; id = 1; method = 'tools/call'; params = @{ name = $tool; arguments = $arguments } } | ConvertTo-Json -Depth 6 -Compress
    $instance.Mcp.Client.PostAsync($instance.Mcp.Url, (New-Object Net.Http.StringContent($body, [Text.Encoding]::UTF8, 'application/json')))
}
function Wait-McpCall($call, [int]$seconds = 60) {
    Assert ($call.Wait([TimeSpan]::FromSeconds($seconds))) 'The MCP call did not answer.'
    $result = ($call.Result.Content.ReadAsStringAsync().Result | ConvertFrom-Json).result
    [pscustomobject]@{ IsError = [bool]$result.isError; Text = [string]$result.content[0].text }
}
function Invoke-Mcp($instance, [string]$tool, [hashtable]$arguments = @{}) {
    Wait-McpCall (Start-McpCall $instance $tool $arguments)
}

# ---------------------------------------------------------------- scenarios
$scenarios = New-Object Collections.Generic.List[object]
function Add-Scenario([int]$number, [string]$title, [scriptblock]$body, [switch]$Ai, [switch]$Isolation, [string]$Manual) {
    $scenarios.Add([pscustomobject]@{ Number = $number; Title = $title; Body = $body; Ai = [bool]$Ai; Isolation = [bool]$Isolation; Manual = $Manual })
}

Add-Scenario 1 'Lecture solution / six projets / document actif' {
    param($vs)
    $file = Join-Path $vs.Workspace 'projects\DebugSnapshot\main.cpp'
    $vs.Dte.ItemOperations.OpenFile($file) | Out-Null
    $vs.Dte.ActiveDocument.Selection.GotoLine(22)
    $solution = Invoke-Mcp $vs 'solution_info' | ForEach-Object { $_.Text | ConvertFrom-Json }
    Assert ($solution.path -eq (Join-Path $vs.Workspace 'CppPilot.ManualTests.sln')) ('Wrong solution: ' + $solution.path)
    Assert ($solution.configuration -eq 'Debug') ('Wrong configuration: ' + $solution.configuration)
    $projects = (Invoke-Mcp $vs 'project_list').Text | ConvertFrom-Json
    $expected = 'BrokenBuild', 'CleanLibrary', 'DebugSnapshot', 'LinkerFailure', 'SlowBuild', 'WarningBuild' | ForEach-Object { Get-UniqueName $_ }
    Assert ((@($projects.uniqueName | Sort-Object) -join ',') -eq ($expected -join ',')) ('Wrong projects: ' + ($projects.uniqueName -join ', '))
    $document = (Invoke-Mcp $vs 'document_active').Text | ConvertFrom-Json
    Assert ($document.path -eq $file -and $document.line -eq 22) ("Wrong active document: $($document.path) line $($document.line)")
    Assert ((Invoke-Mcp $vs 'build_status').Text -match 'NotStarted|Done') 'A read-only scenario started a build.'
    'Solution, configuration, six projects and DebugSnapshot\main.cpp line 22 reported.'
}

Add-Scenario 2 "Refus d'autorisation : aucun build" {
    param($vs)
    $mark = Get-LogMark
    $call = Start-McpCall $vs 'build_project' @{ projectUniqueName = (Get-UniqueName 'CleanLibrary') }
    Wait-PermissionPrompt $vs
    Submit-PermissionPrompt $vs 'Deny'
    $result = Wait-McpCall $call
    Assert ($result.Text -match '"started":false') ('Unexpected answer: ' + $result.Text)
    Start-Sleep -Seconds 2
    Assert (-not ((Read-LogFrom $mark) -match 'Build started for')) 'A build started after the request was denied.'
    'Denied: no build started.'
}

Add-Scenario 3 'CleanLibrary : build ciblé propre' {
    param($vs)
    $call = Start-McpCall $vs 'build_project' @{ projectUniqueName = (Get-UniqueName 'CleanLibrary') }
    Wait-PermissionPrompt $vs
    Submit-PermissionPrompt $vs 'Allow once'
    $result = Wait-McpCall $call
    Assert ($result.Text -match '"started":true') ('Unexpected answer: ' + $result.Text)
    Wait-Until { ((Invoke-Mcp $vs 'build_status').Text | ConvertFrom-Json).state -eq 'vsBuildStateDone' } 120 'The CleanLibrary build did not finish.'
    $status = (Invoke-Mcp $vs 'build_status').Text | ConvertFrom-Json
    Assert ($status.lastBuildFailures -eq 0) ('CleanLibrary failed: ' + $status.lastBuildFailures + ' failure(s).')
    $output = ((Invoke-Mcp $vs 'build_output').Text | ConvertFrom-Json).text
    Assert ($output -match 'CleanLibrary' -and $output -notmatch 'BrokenBuild|WarningBuild|SlowBuild') 'The build output is not limited to CleanLibrary.'
    'Approved once: CleanLibrary built alone, without failures.'
}

Add-Scenario 4 'BrokenBuild : deux erreurs C2065' {
    param($vs)
    Invoke-ProjectBuild $vs 'BrokenBuild'
    $mark = Get-LogMark
    Invoke-CppPilotCommand $vs 0x010B
    Wait-Log $mark 'Operation completed: OpenErrorFixPickerAsync' 60
    $cards = @(Get-Cards $vs)
    $errors = @($cards | Where-Object { $_.Heading -match '^C2065' })
    Assert ($errors.Count -eq 2) ('Expected two C2065 cards, found: ' + (($cards | ForEach-Object Heading) -join ' / '))
    Assert (($errors.Heading -join ' ') -match 'scale\.cpp' -and ($errors.Heading -join ' ') -match 'combine\.cpp') 'The C2065 cards do not point to scale.cpp and combine.cpp.'
    $scope = (Find-Id $vs 'BuildFixScopeText').Current.Name
    Assert ($scope -match 'BrokenBuild') ('Wrong verification scope: ' + $scope)
    'Two C2065 cards (scale.cpp, combine.cpp); verification on BrokenBuild only.'
}

Add-Scenario 5 'Correction individuelle et reconstruction ciblée' -Ai {
    param($vs)
    $card = @(Get-Cards $vs | Where-Object { $_.Heading -match '^C2065.*scale\.cpp' })[0]
    Assert ($null -ne $card) 'Run scenario 4 first: no scale.cpp card.'
    $mark = Get-LogMark
    Invoke-Element $card.FixButton
    Wait-Log $mark 'Operation (completed|failed|cancelled): FixSelectedDiagnosticAsync' 600
    $log = Read-LogFrom $mark
    Assert ($log -match 'Build started for projects\\BrokenBuild\\BrokenBuild\.vcxproj') 'The fix was not verified by rebuilding BrokenBuild.'
    Assert ((Get-Content (Join-Path $vs.Workspace 'projects\BrokenBuild\scale.cpp') -Raw) -match 'return\s+count\s*\*\s*7') 'scale.cpp does not return count * 7.'
    $status = @(Get-Cards $vs | Where-Object { $_.Heading -match 'scale\.cpp' })[0].Status
    Assert ($status -match [regex]::Escape((T 'Resolved'))) ('The scale.cpp card is not resolved: ' + $status)
    'scale.cpp fixed (count * 7) and verified by a BrokenBuild rebuild.'
}

Add-Scenario 6 'Fix all et reconstruction ciblée' -Ai {
    param($vs)
    $mark = Get-LogMark
    Invoke-Element (Find-Id $vs 'FixAllErrorsButton')
    Wait-Log $mark 'Operation (completed|failed|cancelled): FixBuildAsync' 900
    Assert ((Get-Content (Join-Path $vs.Workspace 'projects\BrokenBuild\combine.cpp') -Raw) -match 'return\s+left\s*\+\s*right') 'combine.cpp does not return left + right.'
    Assert ((Read-LogFrom $mark) -match 'Build started for projects\\BrokenBuild\\BrokenBuild\.vcxproj') 'Fix all did not rebuild BrokenBuild.'
    Assert ((Read-LogFrom $mark) -notmatch 'Build started for solution') 'Fix all rebuilt the whole solution.'
    Invoke-ProjectBuild $vs 'BrokenBuild'
    Assert ($vs.Dte.Solution.SolutionBuild.LastBuildInfo -eq 0) 'BrokenBuild still fails after Fix all.'
    'Remaining error fixed (left + right); BrokenBuild builds.'
}

Add-Scenario 7 'Correction depuis le chat MCP' -Ai {
    param($vs)
    # Start again from the intentional errors fixed by scenarios 5 and 6.
    foreach ($file in 'scale.cpp', 'combine.cpp') {
        Copy-Item (Join-Path $repositoryRoot "tests\manual\VisualStudioMcp\projects\BrokenBuild\$file") (Join-Path $vs.Workspace "projects\BrokenBuild\$file") -Force
    }
    $mark = Get-LogMark
    Send-ChatMessage $vs ('Read errors_list and build_output. Fix only the two typos of BrokenBuild: ScaleCount(3) must return 21 and ' +
        'CombineValues(2, 5) must return 7. Then request a targeted build of BrokenBuild with build_project and wait for it with ' +
        'build_status. Do not touch the other projects and do not build the solution.')
    $allow = T 'Allow until this request ends'
    Wait-Until {
        $prompt = Find-Button $vs $allow
        if ($null -ne $prompt) { Invoke-Element $prompt }
        (Read-LogFrom $mark) -match 'Operation (completed|failed|cancelled): SendChatMessageAsync'
    } 900 'The chat request did not finish.'
    $log = Read-LogFrom $mark
    Assert ($log -match 'Visual Studio MCP tool called: build_project') 'The agent did not request a build through MCP.'
    Assert ($log -match 'Build started for projects\\BrokenBuild\\BrokenBuild\.vcxproj') 'No targeted BrokenBuild build was started.'
    Assert ($log -notmatch 'Build started for solution') 'The solution was built.'
    $source = (Get-Content (Join-Path $vs.Workspace 'projects\BrokenBuild\scale.cpp') -Raw) + (Get-Content (Join-Path $vs.Workspace 'projects\BrokenBuild\combine.cpp') -Raw)
    Assert ($source -match 'return\s+count\s*\*\s*7' -and $source -match 'return\s+left\s*\+\s*right') 'The two typos are not fixed as expected.'
    Invoke-ProjectBuild $vs 'BrokenBuild'
    Assert ($vs.Dte.Solution.SolutionBuild.LastBuildInfo -eq 0) 'BrokenBuild still fails after the chat fix.'
    'The agent fixed both typos and built BrokenBuild through MCP.'
}

Add-Scenario 8 'WarningBuild : C4100 et C4244' {
    param($vs)
    Invoke-ProjectBuild $vs 'WarningBuild'
    # The Error List omits MSVC codes from descriptions; the Build output keeps them.
    $output = ((Invoke-Mcp $vs 'build_output').Text | ConvertFrom-Json).text
    $codes = @([regex]::Matches($output, 'warnings\.cpp\(\d+,\d+\): warning (C\d{4})') | ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique)
    Assert ($codes -contains 'C4100' -and $codes -contains 'C4244') ('Expected C4100 and C4244, found: ' + ($codes -join ', '))
    if ($IncludeAi) {
        $mark = Get-LogMark
        Invoke-CppPilotCommand $vs 0x0103
        Wait-Log $mark 'Operation (completed|failed): CheckLastBuildWarningsAsync' 300
        $headings = (@(Get-Cards $vs) | ForEach-Object Heading) -join ' / '
        Assert ($headings -match 'C4100' -and $headings -match 'C4244') ('Warning cards: ' + $headings)
        return 'C4100 and C4244 in the Build output and shown as warning cards.'
    }
    'C4100 and C4244 in the Build output (cards need -IncludeAi).'
}

Add-Scenario 9 'LinkerFailure : LNK2019 et LNK1120' {
    param($vs)
    Invoke-ProjectBuild $vs 'LinkerFailure'
    $mark = Get-LogMark
    Invoke-CppPilotCommand $vs 0x010B
    Wait-Log $mark 'Operation completed: OpenErrorFixPickerAsync' 60
    $cards = @(Get-Cards $vs | Where-Object { $_.Heading -match '^LNK' })
    Assert ((($cards | ForEach-Object { $_.Heading.Substring(0, 7) }) -join ',') -eq 'LNK2019,LNK1120') ('Linker cards: ' + (($cards | ForEach-Object Heading) -join ' / '))
    Assert (@($cards | Where-Object CanOpen).Count -eq 0) 'Open location is enabled for a linker binary.'
    'LNK2019 then LNK1120; Open location disabled for main.obj and LinkerFailure.exe.'
}

Add-Scenario 10 'SlowBuild : annulation' {
    param($vs)
    Reset-SlowBuild $vs
    Select-Project $vs 'SlowBuild'
    $mark = Get-LogMark
    Invoke-CppPilotCommand $vs 0x0102
    Wait-Log $mark 'Build started for projects\\SlowBuild\\SlowBuild\.vcxproj' 60
    $timer = [Diagnostics.Stopwatch]::StartNew()
    Start-Sleep -Seconds 3
    Invoke-Element (Find-Id $vs 'CancelOperationButton')
    Wait-Log $mark 'Operation cancelled: CheckSelectedProjectAsync' 30
    Wait-Until { -not (Test-BuildRunning $vs) } 30 'The Visual Studio build kept running after Cancel.'
    Assert ($timer.Elapsed.TotalSeconds -lt 17) 'The build was not cancelled before the 20-second delay ended.'
    Assert (Test-OperationTitle $vs 'Operation cancelled') ('Page title after cancel: ' + (Get-OperationTitle $vs))
    'Cancel stopped CppPilot and the Visual Studio build after ' + [int]$timer.Elapsed.TotalSeconds + ' s.'
}

Add-Scenario 11 'Build parallèle refusé' {
    param($vs)
    Reset-SlowBuild $vs
    Invoke-ProjectBuild $vs 'SlowBuild' $false
    Wait-Until { Test-BuildRunning $vs } 30 'SlowBuild did not start.'
    $result = Invoke-Mcp $vs 'build_project' @{ projectUniqueName = (Get-UniqueName 'CleanLibrary') }
    $prompt = Find-Button $vs (T 'Deny')
    Wait-Until { -not (Test-BuildRunning $vs) } 60 'SlowBuild did not finish.'
    Assert ($result.IsError -and $result.Text -match 'A build is already running') ('Unexpected answer: ' + $result.Text)
    Assert ($null -eq $prompt) 'Approval was requested for a build that could not start.'
    'Refused without an approval prompt: "A build is already running".'
}

Add-Scenario 12 "Attente d'un build déjà en cours" {
    param($vs)
    Reset-SlowBuild $vs
    Invoke-ProjectBuild $vs 'SlowBuild' $false
    Wait-Until { Test-BuildRunning $vs } 30 'SlowBuild did not start.'
    $mark = Get-LogMark
    Invoke-CppPilotCommand $vs 0x0101
    Wait-Until { Test-OperationTitle $vs 'Waiting for the active build to finish...' } 15 ('Check Last Build Errors did not wait for the active build. Page title: ' + (Get-OperationTitle $vs))
    Wait-Log $mark 'Operation (completed|failed): CheckLastBuildAsync' 120
    Assert ((Read-LogFrom $mark) -notmatch 'Build started for') 'Check Last Build Errors started another build.'
    'Waited for SlowBuild, then analyzed it without starting a build.'
}

function Test-ContextChange($vs, [string]$name, [string]$platform) {
    $mark = Get-LogMark
    $call = Start-McpCall $vs 'build_project' @{ projectUniqueName = (Get-UniqueName 'BrokenBuild') }
    Wait-PermissionPrompt $vs
    Set-Configuration $vs $name $platform
    try {
        Submit-PermissionPrompt $vs 'Allow once'
        $result = Wait-McpCall $call
    } finally { Set-Configuration $vs 'Debug' 'x64' }
    Assert ($result.IsError -and $result.Text -match 'configuration, or platform changed' -and $result.Text -match 'Do not retry') ('Unexpected answer: ' + $result.Text)
    Assert ((Read-LogFrom $mark) -notmatch 'Build started for') 'A build started for the changed context.'
    "Refused after switching to $name|$platform; the agent is told not to retry."
}
Add-Scenario 13 "Changement de configuration pendant l'autorisation" { param($vs) Test-ContextChange $vs 'Release' 'x64' }
Add-Scenario 14 "Changement de plateforme pendant l'autorisation" { param($vs) Test-ContextChange $vs 'Debug' 'Win32' }
Add-Scenario 15 "Changement de solution pendant l'autorisation" {
    param($vs)
    $call = Start-McpCall $vs 'build_project' @{ projectUniqueName = (Get-UniqueName 'CleanLibrary') }
    Wait-PermissionPrompt $vs
    $mark = Get-LogMark
    try {
        $vs.Dte.Solution.Open((Join-Path $vs.Workspace 'CppPilot.OtherContext.sln'))
        Start-Sleep -Seconds 3
        $prompt = Find-Button $vs (T 'Allow once')
        if ($null -eq $prompt) {
            $result = Wait-McpCall $call
            return [pscustomobject]@{ Status = 'Non testé'; Detail = 'Visual Studio closed the approval prompt when the solution changed (' + $result.Text + ').' }
        }
        Invoke-Element $prompt
        $result = Wait-McpCall $call
        Assert ($result.IsError -and $result.Text -match 'solution, configuration, or platform changed') ('Unexpected answer: ' + $result.Text)
        Assert ((Read-LogFrom $mark) -notmatch 'Build started for') 'A build started in the other solution.'
        'Refused after opening CppPilot.OtherContext.sln, although the project has the same unique name.'
    } finally {
        $vs.Dte.Solution.Open((Join-Path $vs.Workspace 'CppPilot.ManualTests.sln'))
        Wait-Until { (Get-Projects $vs.Dte).Count -eq 6 } 120 'The test solution did not reload.'
    }
}

Add-Scenario 16 'DebugSnapshot : pile et valeurs attendues' {
    param($vs)
    Invoke-ProjectBuild $vs 'DebugSnapshot'
    $file = Join-Path $vs.Workspace 'projects\DebugSnapshot\main.cpp'
    # Stop on the line before __debugbreak: the values are computed, and scenario 17 continues
    # into the real native break, which raises the crash notification.
    $line = (Select-String -Path $file -Pattern 'if \(raiseException\)').LineNumber
    $vs.Dte.Solution.SolutionBuild.StartupProjects = (Get-UniqueName 'DebugSnapshot')
    # The crash notification is offered when a C++ document is active at the break, as in the guide.
    $vs.Dte.ItemOperations.OpenFile($file) | Out-Null
    $vs.Dte.Debugger.Breakpoints.Add('', $file, $line) | Out-Null
    $vs.Dte.Debugger.Go($false)
    Wait-Until { $vs.Dte.Debugger.CurrentMode -eq 2 } 90 'DebugSnapshot did not stop at the breakpoint.'
    Assert ((Invoke-Mcp $vs 'debugger_status').Text -match 'dbgBreakMode') 'debugger_status did not report break mode.'
    $context = (Invoke-Mcp $vs 'debugger_context').Text
    foreach ($expected in 'CalculateTotal', 'RunBasket', 'main', 'CPPPILOT_DEBUG_FIXTURE') {
        Assert ($context -match $expected) "debugger_context does not contain $expected."
    }
    foreach ($pair in @(@('count', '3'), @('multiplier', '2'), @('total', '20'))) {
        Assert ($context -match ($pair[0] + '\W[^\n]*\b' + $pair[1] + '\b')) ("debugger_context does not show " + $pair[0] + ' = ' + $pair[1] + '.')
    }
    $build = Invoke-Mcp $vs 'build_project' @{ projectUniqueName = (Get-UniqueName 'CleanLibrary') }
    Assert ($build.IsError -and $build.Text -match 'Stop the debugger') ('A build was accepted while debugging: ' + $build.Text)
    'Break in CalculateTotal: stack and count=3, multiplier=2, total=20; MCP build refused while debugging.'
}

Add-Scenario 17 'DebugSnapshot : analyse de pause native' -Ai {
    param($vs)
    Assert ($vs.Dte.Debugger.CurrentMode -eq 2) 'Run scenario 16 first: the debugger is not paused.'
    # A user breakpoint does not offer the analysis; continue into the program's __debugbreak.
    foreach ($breakpoint in @($vs.Dte.Debugger.Breakpoints)) { $breakpoint.Delete() }
    $vs.Dte.Debugger.Go($false)
    Wait-Until { $vs.Dte.Debugger.CurrentMode -eq 2 } 30 'DebugSnapshot did not stop at __debugbreak.'
    $analyze = T 'Analyze crash'
    Wait-Until { $null -ne (Find-Button $vs $analyze) } 20 'The crash analysis notification is not shown.'
    $mark = Get-LogMark
    Invoke-Element (Find-Button $vs $analyze)
    Wait-Log $mark 'Operation (completed|failed|cancelled): AnalyzeCurrentCrashAsync' 600
    Assert ((Read-LogFrom $mark) -match 'Operation completed: AnalyzeCurrentCrashAsync') 'The crash analysis failed.'
    Assert (Test-OperationTitle $vs 'Crash analysis') ('Page title after the analysis: ' + (Get-OperationTitle $vs))
    Assert ($null -ne (Find-Id $vs 'FixCrashButton')) 'The crash fix action is not offered after the analysis.'
    # Read like a screen reader would: the analysis text must be exposed to UI Automation.
    $text = Get-ResultText $vs
    Assert ($text -match 'CalculateTotal') ('Screen readers do not get the analysis text: [' + $text.Substring(0, [Math]::Min(200, $text.Length)) + ']')
    'The pause in CalculateTotal was analyzed from the notification.'
}
Add-Scenario 18 'DebugSnapshot : exception volontaire' -Manual 'Needs debugger arguments and an AI analysis; run manually.' { }

Add-Scenario 19 'Contexte indisponible après arrêt du débogueur' {
    param($vs)
    if ($vs.Dte.Debugger.CurrentMode -ne 1) { $vs.Dte.Debugger.Stop($true) }
    Wait-Until { $vs.Dte.Debugger.CurrentMode -eq 1 } 30 'The debugger did not stop.'
    $vs.Dte.Debugger.Breakpoints | ForEach-Object { $_.Delete() }
    $context = (Invoke-Mcp $vs 'debugger_context').Text | ConvertFrom-Json
    Assert ($context.available -eq $false) ('debugger_context is still available: ' + ($context | ConvertTo-Json -Compress))
    'debugger_context reports unavailable after Stop Debugging.'
}

Add-Scenario 20 'Isolation de deux instances' -Isolation {
    param($vs)
    $other = Start-Instance (New-Workspace)
    try {
        $first = ((Invoke-Mcp $vs 'solution_info').Text | ConvertFrom-Json).path
        $second = ((Invoke-Mcp $other 'solution_info').Text | ConvertFrom-Json).path
        Assert ($first -ne $second) 'Both MCP servers answered with the same solution.'
        Assert ($vs.Mcp.Url -ne $other.Mcp.Url -and $vs.Mcp.Token -ne $other.Mcp.Token) 'The two instances share an endpoint or a token.'
        # Starting an instance cleans up folders of crashed instances, never those of a running one.
        Assert ((Get-McpFiles $vs).Count -gt 0) 'Starting another instance deleted the MCP connection files of the running instance.'
    } finally { try { $other.Dte.Quit() } catch { Stop-Process -Id $other.Process.Id -Force -ErrorAction SilentlyContinue } }
    'Each instance answers with its own solution, endpoint and token.'
}

Add-Scenario 21 'Désactivation du serveur intégré' {
    param($vs)
    Start-Mcp $vs
    $url = $vs.Mcp.Url
    Assert ((Get-McpFiles $vs).Count -gt 0) 'The running MCP server has no connection file before disabling.'
    Set-IntegratedMcp $vs $false
    try {
        Wait-Until { (Get-McpFiles $vs).Count -eq 0 } 15 `
            'The MCP connection files remained after disabling the server.'
        # A new TCP connection: the HTTP client may reuse a connection opened before disabling.
        $refused = $false
        try { (New-Object Net.Sockets.TcpClient('127.0.0.1', ([Uri]$url).Port)).Dispose() } catch { $refused = $true }
        if (-not $refused) {
            $owners = @(Get-NetTCPConnection -LocalPort ([Uri]$url).Port -State Listen -ErrorAction SilentlyContinue |
                ForEach-Object { $_.OwningProcess } | Sort-Object -Unique)
            throw ('The disabled MCP server still accepts new connections on ' + $url + ' (listening process: ' +
                ($owners -join ', ') + '; Visual Studio: ' + $vs.Process.Id + ').')
        }
    } finally {
        Set-IntegratedMcp $vs $true
        $vs.Mcp = $null
    }
    'Disabling the server closed its endpoint and removed its connection files.'
}

# ---------------------------------------------------------------- run
$Scenario = @($Scenario | ForEach-Object { $_ -split ',' } | Where-Object { $_ })
$selected = if ($Scenario -contains 'all') { $scenarios } else { $scenarios | Where-Object { $Scenario -contains [string]$_.Number } }
[CppPilot.ManualScenarios.RetryMessageFilter]::Register()
$workspace = New-Workspace
Write-Step "Workspace: $workspace"
Write-Step 'Starting the experimental instance (do not type until the run ends)'
$vs = Start-Instance $workspace
$script:language = $localizer.GetMethod('ResolveLanguage', $flags).Invoke($null, @([int]$vs.Dte.LocaleID))
Write-Step ("Visual Studio language: " + $script:language)
try {
    foreach ($item in $selected) {
        $status = 'Réussi'; $detail = ''
        if ($item.Manual) { $status = 'Non testé'; $detail = $item.Manual }
        elseif ($item.Ai -and -not $IncludeAi) { $status = 'Non testé'; $detail = 'Nécessite -IncludeAi (appels au CLI IA).' }
        elseif ($item.Isolation -and -not $IncludeIsolation) { $status = 'Non testé'; $detail = 'Nécessite -IncludeIsolation (seconde instance).' }
        else {
            Write-Step ("Scenario {0}: {1}" -f $item.Number, $item.Title)
            try {
                if ($item.Number -ne 19) { Reset-State $vs }
                $outcome = & $item.Body $vs | Select-Object -Last 1
                if ($outcome -is [pscustomobject] -and $null -ne $outcome.Status) { $status = $outcome.Status; $detail = $outcome.Detail }
                else { $detail = [string]$outcome }
            }
            catch { $status = 'Échec'; $detail = $_.Exception.Message + ' (line ' + $_.InvocationInfo.ScriptLineNumber + ')' }
        }
        $results.Add([pscustomobject]@{ Number = $item.Number; Title = $item.Title; Status = $status; Detail = $detail })
        Write-Host ('    {0}: {1}' -f $status, $detail)
    }
} finally {
    $report = New-Object Text.StringBuilder
    [void]$report.AppendLine('# Relevé automatique CppPilot').AppendLine()
    [void]$report.AppendLine('- Date : ' + (Get-Date -Format 'yyyy-MM-dd HH:mm'))
    [void]$report.AppendLine('- Visual Studio : ' + $vs.Dte.Version + ' (' + $script:language + ')')
    [void]$report.AppendLine('- CppPilot : ' + (Get-Item $library).VersionInfo.FileVersion)
    [void]$report.AppendLine('- Copie de travail : ' + $workspace).AppendLine()
    [void]$report.AppendLine('| # | Vérification | Résultat | Observation |').AppendLine('| --- | --- | --- | --- |')
    foreach ($result in $results) {
        [void]$report.AppendLine(('| {0} | {1} | {2} | {3} |' -f $result.Number, $result.Title, $result.Status, ($result.Detail -replace '\|', '/' -replace '\r?\n', ' ')))
    }
    $reportPath = Join-Path $workspace 'RESULTATS-auto.md'
    [IO.File]::WriteAllText($reportPath, $report.ToString(), (New-Object Text.UTF8Encoding $false))
    Write-Step "Report: $reportPath"
    if (-not $KeepOpen) {
        try { if ($vs.Dte.Debugger.CurrentMode -ne 1) { $vs.Dte.Debugger.Stop($true) }; $vs.Dte.Quit() } catch { Stop-Process -Id $vs.Process.Id -Force -ErrorAction SilentlyContinue }
    }
    [CppPilot.ManualScenarios.RetryMessageFilter]::Revoke()
}
$failed = @($results | Where-Object Status -eq 'Échec').Count
Write-Step ("{0} réussi(s), {1} échec(s), {2} non testé(s)" -f @($results | Where-Object Status -eq 'Réussi').Count, $failed, @($results | Where-Object Status -eq 'Non testé').Count)
exit ([int]($failed -gt 0))
