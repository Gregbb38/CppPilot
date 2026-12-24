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
    [string]$VisualStudio = '2026',
    # AI CLI used by CppPilot during the run; the previous choice is restored at the end.
    [ValidateSet('Codex', 'Claude')]
    [string]$Provider,
    # Turns CppPilot Cloud off for the run, so that the chat scenarios use the CLI's own
    # account; the choice is restored at the end.
    [switch]$WithoutCloud,
    # Captures the Marketplace screenshots into this folder instead of running the scenarios.
    [string]$Screenshots,
    # Visual Studio and CppPilot interface language for the run, such as en; its language pack
    # must be installed. The CppPilot choice is restored at the end.
    [ValidateSet('', 'en', 'fr', 'de', 'it', 'es')]
    [string]$Language = '',
    # Size of the Visual Studio window in the screenshots, in pixels.
    [int]$ScreenshotWidth = 1600,
    [int]$ScreenshotHeight = 900,
    # Visual Studio color theme for the run; the previous theme is restored at the end. Blue
    # exists in Visual Studio 2019 only.
    [ValidateSet('', 'Light', 'Dark', 'Blue')]
    [string]$Theme = ''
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
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Net.Http, System.Windows.Forms, System.Drawing
Add-Type -Path (Join-Path $PSScriptRoot 'ManualScenarios\VisualStudioAutomation.cs') -ReferencedAssemblies UIAutomationClient, UIAutomationTypes, System.Drawing
[CppPilot.ManualScenarios.VisualStudioAutomation]::EnableDpiAwareness()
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
$instanceId = & $vswhere -version $range -property instanceId | Select-Object -First 1
$experimentalFolder = Join-Path $env:LOCALAPPDATA ('Microsoft\VisualStudio\{0}_{1}Exp' -f $(if ($VisualStudio -eq '2019') { '16.0' } else { '18.0' }), $instanceId)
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
$script:labelLanguage = 'en'
function T([string]$english) {
    if ($script:labelLanguage -ne 'en' -and $translations.ContainsKey($script:labelLanguage) -and $translations[$script:labelLanguage].ContainsKey($english)) {
        return $translations[$script:labelLanguage][$english]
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
    # When its account token expires, Visual Studio asks to sign in again, sometimes after the
    # solution started to open; the dialog blocks the solution load. The license does not need it.
    if ([CppPilot.ManualScenarios.VisualStudioAutomation]::CloseWindow($process.Id, 'Microsoft Visual Studio Account Settings')) {
        Write-Step 'Closed the Visual Studio sign-in dialog'
        return
    }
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
    $arguments = @("`"$solution`"", '/rootsuffix', 'Exp')
    if ($Language) {
        $lcid = @{ en = 1033; fr = 1036; de = 1031; it = 1040; es = 3082 }[$Language]
        $arguments += @('/LCID', [string]$lcid)
    }
    $process = Start-Process -FilePath $devenv -ArgumentList $arguments -PassThru
    try {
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
            [void][CppPilot.ManualScenarios.VisualStudioAutomation]::CloseWindow($process.Id, 'Microsoft Visual Studio Account Settings')
            Start-Sleep -Seconds 1
        }
        Assert ((Get-Projects $dte).Count -eq 6) 'The test solution or CppPilot did not load.'
    } catch {
        # An instance left open would make the next run refuse to install CppPilot.
        $process.CloseMainWindow() | Out-Null
        if (-not $process.WaitForExit(60000)) { Stop-Process -Id $process.Id -Force -ErrorAction SilentlyContinue }
        throw
    }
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

# For commands that show a modal message box: DTE.ExecuteCommand would wait until it closes,
# so another process runs the command while this one answers the message box.
function Start-CppPilotCommandDetached($instance, [int]$id, [string]$argument = '') {
    $name = $instance.Dte.Commands.Item($CommandSet, $id).Name
    $argumentLiteral = $argument.Replace("'", "''")
    $runner = Join-Path $env:TEMP ('cpppilot-command-' + [Guid]::NewGuid().ToString('N') + '.ps1')
    Set-Content -Path $runner -Encoding UTF8 -Value @"
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing
Add-Type -Path '$(Join-Path $PSScriptRoot 'ManualScenarios\VisualStudioAutomation.cs')' -ReferencedAssemblies UIAutomationClient, UIAutomationTypes, System.Drawing
[CppPilot.ManualScenarios.RetryMessageFilter]::Register()
[CppPilot.ManualScenarios.VisualStudioAutomation]::FindDte($($instance.Process.Id)).ExecuteCommand('$name', '$argumentLiteral')
"@
    Start-Process powershell.exe -ArgumentList @('-NoProfile', '-STA', '-ExecutionPolicy', 'Bypass', '-File', "`"$runner`"") -WindowStyle Hidden | Out-Null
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

# A picture of the screen in the workspace, when what the scenario looks for is not shown.
function Save-FailureScreen($vs, [string]$name) {
    try {
        Add-Type -AssemblyName System.Drawing, System.Windows.Forms
        $bounds = [Windows.Forms.Screen]::PrimaryScreen.Bounds
        $bitmap = New-Object Drawing.Bitmap $bounds.Width, $bounds.Height
        [Drawing.Graphics]::FromImage($bitmap).CopyFromScreen($bounds.Location, [Drawing.Point]::Empty, $bounds.Size)
        $path = Join-Path $vs.Workspace ($name + '.png')
        $bitmap.Save($path)
        Write-Step ('Screen saved: ' + $path)
    } catch { }
}
function Wait-Until([scriptblock]$condition, [int]$seconds, [string]$message, [scriptblock]$OnTimeout) {
    $timer = [Diagnostics.Stopwatch]::StartNew()
    while ($timer.Elapsed.TotalSeconds -lt $seconds) {
        if (& $condition) { return }
        Start-Sleep -Milliseconds 300
    }
    if ($null -ne $OnTimeout) { & $OnTimeout }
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

# ---------------------------------------------------------------- preferences
# Shared with every Visual Studio instance of this user: saved before the run, restored after it.
$preferencesPath = Join-Path $env:LOCALAPPDATA 'CppPilot\preferences.json'
# The chat history is shared too: the run adds, explains and deletes conversations.
$sharedFiles = @($preferencesPath) + @('chat-history.json', 'chat-history.json.bak' | ForEach-Object { Join-Path $env:LOCALAPPDATA "CppPilot\$_" })
$sharedBackups = @{}
foreach ($file in $sharedFiles) { $sharedBackups[$file] = if (Test-Path $file) { [IO.File]::ReadAllBytes($file) } else { $null } }
function Read-Preferences {
    if (Test-Path $preferencesPath) { return Get-Content $preferencesPath -Raw -Encoding UTF8 | ConvertFrom-Json }
    return New-Object psobject
}
# CppPilot reads the file on every access, so changes apply to the next operation.
function Update-Preferences([hashtable]$values) {
    $preferences = Read-Preferences
    foreach ($entry in $values.GetEnumerator()) {
        $preferences | Add-Member -NotePropertyName $entry.Key -NotePropertyValue $entry.Value -Force
    }
    $json = $preferences | ConvertTo-Json -Depth 10
    # CppPilot may be writing the file at that moment, for example while Visual Studio starts.
    for ($attempt = 1; ; $attempt++) {
        try { [IO.File]::WriteAllText($preferencesPath, $json, (New-Object Text.UTF8Encoding $false)); return }
        catch [IO.IOException] { if ($attempt -ge 20) { throw }; Start-Sleep -Milliseconds 250 }
    }
}
function Restore-Preferences {
    foreach ($file in $sharedFiles) {
        if ($null -ne $sharedBackups[$file]) { [IO.File]::WriteAllBytes($file, $sharedBackups[$file]) }
        elseif (Test-Path $file) { Remove-Item $file }
    }
}
$initialGrants = @((Read-Preferences).PersistentPermissions | Where-Object { $_ } | ForEach-Object { $_.OperationKeyHash })
# Forgets the "Always allow" grants added by the run.
function Remove-NewGrants {
    $kept = @((Read-Preferences).PersistentPermissions | Where-Object { $_ -and $initialGrants -contains $_.OperationKeyHash })
    Update-Preferences @{ PersistentPermissions = $kept }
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

function Send-ChatMessage($instance, [string]$text, [switch]$New) {
    $opening = Get-LogMark
    Invoke-CppPilotCommand $instance 0x0108
    Wait-Until { $null -ne (Find-Id $instance 'ChatInput') } 30 'AI Chat did not open.'
    # An open chat keeps its input while AI Chat runs: a message sent before AI Chat ends is
    # refused as another operation. Visual Studio 2019 takes a second to show a long transcript.
    try { Wait-Log $opening 'Operation (completed|failed|cancelled): OpenChatAsync' 15 } catch { }
    if ($New) {
        # A new conversation: earlier answers must not stand in for the tools under test.
        $button = Find-Id $instance 'NewChatButton'
        if ($null -ne $button -and $button.Current.IsEnabled) { Invoke-Element $button; Start-Sleep -Seconds 1 }
        # Visual Studio 2019 rebuilds the input box after a new conversation.
        Wait-Until { $null -ne (Find-Id $instance 'ChatInput') } 30 'The chat input did not come back after New chat.'
    }
    (Find-Id $instance 'ChatInput').GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue($text)
    Invoke-Element (Find-Id $instance 'SendChatButton')
}

# Waits for the end of a CppPilot operation, answering every permission prompt with $answer:
# Claude asks before editing files, Codex edits inside its sandbox. Returns the prompts answered.
function Wait-Operation($instance, [long]$mark, [string]$operation, [int]$seconds, [string]$answer = 'Allow until this request ends') {
    $label = T $answer
    $script:promptsAnswered = 0
    Wait-Until {
        $prompt = Find-Button $instance $label
        if ($null -ne $prompt) { Invoke-Element $prompt; $script:promptsAnswered++; Start-Sleep -Milliseconds 500 }
        (Read-LogFrom $mark) -match "Operation (completed|failed|cancelled): $operation"
    } $seconds "The CppPilot log never reported the end of $operation."
    return $script:promptsAnswered
}

function Wait-ChatEnd($instance, [long]$mark, [string]$answer = 'Deny', [int]$seconds = 900) {
    $prompts = Wait-Operation $instance $mark 'SendChatMessageAsync' $seconds $answer
    Assert ((Read-LogFrom $mark) -match 'Operation completed: SendChatMessageAsync') 'The chat request failed.'
    return $prompts
}

# Texts of the main window and of the result view, as a screen reader gets them.
function Get-WindowText($instance) {
    $texts = (Get-Window $instance).FindAll('Descendants', (New-Object Windows.Automation.PropertyCondition($A::ControlTypeProperty, [Windows.Automation.ControlType]::Text)))
    return ((@($texts) | ForEach-Object { $_.Current.Name }) -join "`n") + "`n" + (Get-ResultText $instance)
}

# The persistent choice of the permission prompt has a label built from the request.
function Find-AlwaysAllowButton($instance) {
    $patterns = 'Always allow {0} when working in this repository', 'Always allow {0} when working in this folder',
        'Remember this exact request in this repository', 'Remember this exact request in this working folder' |
        ForEach-Object { '^' + ([regex]::Escape((T $_)) -replace '\\\{0\}', '.+') + '$' }
    $buttons = (Get-Window $instance).FindAll('Descendants', (New-Object Windows.Automation.PropertyCondition($A::ControlTypeProperty, [Windows.Automation.ControlType]::Button)))
    foreach ($button in $buttons) {
        $name = $button.Current.Name
        foreach ($pattern in $patterns) { if ($name -match $pattern) { return $button } }
    }
    return $null
}

# Puts back the original sources of a test project (the templates keep the intentional defects).
function Restore-Fixture($instance, [string]$project, [string[]]$files) {
    foreach ($file in $files) {
        $target = Join-Path $instance.Workspace "projects\$project\$file"
        Copy-Item (Join-Path $repositoryRoot "tests\manual\VisualStudioMcp\projects\$project\$file") $target -Force
        # The copy keeps the template's old date; MSBuild would then consider the project up to date.
        (Get-Item $target).LastWriteTime = Get-Date
    }
}

function Test-SameAsFixture($instance, [string]$project, [string]$file) {
    (Get-Content (Join-Path $repositoryRoot "tests\manual\VisualStudioMcp\projects\$project\$file") -Raw) -eq (Get-Content (Join-Path $instance.Workspace "projects\$project\$file") -Raw)
}

# Raw HTTP, to send what HttpClient would not (foreign Host, no token...). Returns the status code.
function Send-RawHttp([int]$port, [string]$method, [string]$path, [hashtable]$headers, [string]$body = '') {
    $request = New-Object Text.StringBuilder
    [void]$request.Append("$method $path HTTP/1.1`r`n")
    foreach ($entry in $headers.GetEnumerator()) { [void]$request.Append($entry.Key + ': ' + $entry.Value + "`r`n") }
    if ($body.Length -gt 0) { [void]$request.Append("Content-Length: $([Text.Encoding]::UTF8.GetByteCount($body))`r`n") }
    [void]$request.Append("`r`n").Append($body)
    $client = New-Object Net.Sockets.TcpClient('127.0.0.1', $port)
    try {
        $stream = $client.GetStream()
        $stream.ReadTimeout = 15000
        $bytes = [Text.Encoding]::UTF8.GetBytes($request.ToString())
        $stream.Write($bytes, 0, $bytes.Length)
        $line = (New-Object IO.StreamReader($stream, [Text.Encoding]::ASCII)).ReadLine()
        return [int]$line.Split(' ')[1]
    } finally { $client.Dispose() }
}

# C++ debugging arguments of DebugSnapshot (Debug|x64), through the VC project model.
function Set-DebugArguments($instance, [string]$arguments) {
    $project = Get-Projects $instance.Dte | Where-Object { $_.UniqueName -eq (Get-UniqueName 'DebugSnapshot') }
    $configurations = $project.Object.Configurations
    $found = $false
    for ($i = 1; $i -le $configurations.Count; $i++) {
        $configuration = $configurations.Item($i)
        if ($configuration.Name -eq 'Debug|x64') { $configuration.DebugSettings.CommandArguments = $arguments; $found = $true }
    }
    Assert $found 'The Debug|x64 configuration of DebugSnapshot was not found.'
}

# ---------------------------------------------------------------- Git and editor
# The workspace lives inside the CppPilot repository: its own repository keeps reviews and
# AI fixes away from CppPilot's files.
function Initialize-GitWorkspace([string]$workspace) {
    Set-Content -Path (Join-Path $workspace '.gitignore') -Encoding ASCII -Value @('bin/', 'obj/', '.vs/', 'x64/', 'Win32/', 'Debug/', 'Release/', '*.user', 'external-mcp/', 'out/', 'RESULTATS-auto.md')
    Invoke-Git $workspace 'init', '-q', '-b', 'main' | Out-Null
    Save-GitCommit $workspace 'Test fixtures'
}
function Invoke-Git([string]$workspace, [string[]]$arguments) {
    # Visual Studio's own Git integration may briefly hold the index lock.
    for ($attempt = 1; ; $attempt++) {
        $output = & git -C $workspace -c user.name='CppPilot Tests' -c user.email='tests@cpppilot.invalid' -c core.autocrlf=false @arguments 2>&1
        if ($LASTEXITCODE -eq 0 -or $attempt -ge 5 -or ($output -join ' ') -notmatch 'index\.lock') { break }
        Start-Sleep -Seconds 1
    }
    Assert ($LASTEXITCODE -eq 0) ('git ' + ($arguments -join ' ') + ' failed: ' + ($output -join ' '))
    $output
}
function Save-GitCommit([string]$workspace, [string]$message) {
    Invoke-Git $workspace 'add', '-A' | Out-Null
    Invoke-Git $workspace 'commit', '-q', '--allow-empty', '-m', $message | Out-Null
}

# Closes a document before the file changes on disk, so Visual Studio never asks to reload it.
function Close-Document($instance, [string]$path) {
    $documents = $instance.Dte.Documents
    for ($i = $documents.Count; $i -ge 1; $i--) {
        $document = $documents.Item($i)
        if ($document.FullName -eq $path) { $document.Close(0) }
    }
}

# Dialogs and popups of the instance: top-level windows other than the main window, and the
# windows UI Automation shows under the main window as their owner (Visual Studio 2019).
function Get-DialogWindows($instance) {
    $instance.Process.Refresh()
    $mainHandle = $instance.Process.MainWindowHandle
    $windowType = New-Object Windows.Automation.PropertyCondition($A::ControlTypeProperty, [Windows.Automation.ControlType]::Window)
    $found = New-Object Collections.Generic.List[object]
    $pending = New-Object Collections.Generic.Queue[object]
    foreach ($window in $A::RootElement.FindAll('Children', (New-Object Windows.Automation.PropertyCondition($A::ProcessIdProperty, $instance.Process.Id)))) {
        $pending.Enqueue($window)
    }
    # A message box can be owned by a floating CppPilot window, itself owned by the main window.
    while ($pending.Count -gt 0) {
        $window = $pending.Dequeue()
        try {
            if ([IntPtr]$window.Current.NativeWindowHandle -ne $mainHandle) { $found.Add($window) }
            foreach ($owned in $window.FindAll('Children', $windowType)) { $pending.Enqueue($owned) }
        } catch { }
    }
    return $found
}

# Answers Yes in a Visual Studio message box (IDYES is control 6).
# -Ok answers an information message box (IDOK, or the single button of MB_OK) instead.
function Confirm-MessageBox($instance, [int]$seconds = 20, [switch]$Ok) {
    $ids = if ($Ok) { 1, 2 } else { , 6 }
    $names = if ($Ok) { , 'OK' } else { 'Yes', '&Yes', 'Oui', '&Oui', 'Ja', '&Ja', 'Sì', '&Sì', 'Sí', '&Sí' }
    $yes = @($ids | ForEach-Object { New-Object Windows.Automation.PropertyCondition($A::AutomationIdProperty, [string]$_) })
    foreach ($name in $names) { $yes += New-Object Windows.Automation.PropertyCondition($A::NameProperty, $name) }
    $yesCondition = New-Object Windows.Automation.OrCondition([Windows.Automation.Condition[]]$yes)
    Wait-Until {
        # Visual Studio 2019 shows a Win32 dialog, found at once; UI Automation can take minutes
        # there. Visual Studio 2026 shows a WPF message box that only UI Automation finds.
        foreach ($id in $ids) { if ([CppPilot.ManualScenarios.VisualStudioAutomation]::ClickDialogButton($instance.Process.Id, $id)) { return $true } }
        foreach ($window in (Get-DialogWindows $instance)) {
            $button = $null
            try { $button = $window.FindFirst('Descendants', $yesCondition) } catch { }
            if ($null -ne $button) {
                $invoke = $null
                if ($button.TryGetCurrentPattern([Windows.Automation.InvokePattern]::Pattern, [ref]$invoke)) { $invoke.Invoke(); return $true }
            }
        }
        # Last resort: a message box hosted inside the main window.
        $both = [Windows.Automation.Condition[]]@(
            (New-Object Windows.Automation.PropertyCondition($A::ControlTypeProperty, [Windows.Automation.ControlType]::Button)), $yesCondition)
        $button = (Get-Window $instance).FindFirst('Descendants', (New-Object Windows.Automation.AndCondition(, $both)))
        if ($null -ne $button) { Invoke-Element $button; return $true }
        $false
    } $seconds 'The confirmation message box did not appear.'
}

# Codex and Claude processes started since $since. Their launcher may exit at once, so the
# parent chain does not always lead back to Visual Studio.
function Get-CliProcesses([datetime]$since) {
    @(Get-CimInstance Win32_Process | Where-Object { $_.Name -match '^(codex|claude|node)' -and $_.CreationDate -ge $since })
}

# Review and Undo AI changes are items of the "More actions" popup, a separate window.
function Find-MoreAction($instance, [string]$id) {
    $more = Find-Id $instance 'MoreActionsButton'
    if ($null -eq $more -or -not $more.Current.IsEnabled) { return Find-VisibleInProcess $instance $id }
    # A popup left open by an earlier scenario holds stale items: close it, then open it again.
    # A closed popup can stay in the tree, so only a visible item means it is open.
    if ($null -ne (Find-VisibleInProcess $instance $id)) {
        Invoke-Element $more
        try { Wait-Until { $null -eq (Find-VisibleInProcess $instance $id) } 5 'still open' } catch { }
    }
    Invoke-Element $more
    $script:moreAction = $null
    try { Wait-Until { $script:moreAction = Find-VisibleInProcess $instance $id; $null -ne $script:moreAction } 5 'not offered' } catch { }
    return $script:moreAction
}

function Find-VisibleInProcess($instance, [string]$id) {
    $element = Find-InProcessWindows $instance $id
    try { if ($null -ne $element -and -not $element.Current.IsOffscreen -and -not $element.Current.BoundingRectangle.IsEmpty) { return $element } } catch { }
    return $null
}

# Every item of a virtualized list, including those scrolled out of view.
function Get-AllListItems($list) {
    $container = $list.GetCurrentPattern([Windows.Automation.ItemContainerPattern]::Pattern)
    $items = New-Object Collections.Generic.List[object]
    $item = $null
    while ($true) {
        $item = $container.FindItemByProperty($item, $null, $null)
        if ($null -eq $item) { break }
        $virtualized = $null
        if ($item.TryGetCurrentPattern([Windows.Automation.VirtualizedItemPattern]::Pattern, [ref]$virtualized)) { try { $virtualized.Realize() } catch { } }
        $items.Add($item)
    }
    return $items
}

# The element that can be clicked for a label: the label itself, or an inline link inside it.
function Find-Clickable($instance, [string]$label) {
    $named = (Get-Window $instance).FindAll('Descendants', (New-Object Windows.Automation.PropertyCondition($A::NameProperty, $label)))
    foreach ($element in $named) {
        if ($element.Current.IsEnabled -and [bool]$element.GetCurrentPropertyValue($A::IsInvokePatternAvailableProperty)) { return $element }
        $inner = $element.FindFirst('Descendants', (New-Object Windows.Automation.PropertyCondition($A::IsInvokePatternAvailableProperty, $true)))
        if ($null -ne $inner) { return $inner }
    }
    return $null
}

# Closes AI CLI Settings when a scenario failed with them still open. They are a page of the
# CppPilot window: closing the window that holds them would close Visual Studio.
function Close-AgentSettings($instance) {
    $close = Find-InProcessWindows $instance 'SettingsCloseButton'
    if ($null -eq $close) { return }
    try {
        Invoke-Element $close
        Wait-Until { $null -eq (Find-InProcessWindows $instance 'VisualStudioMcpCheckBox') } 15 'AI CLI Settings did not close.'
    } catch { }
}

function Get-ComboItems($combo) {
    $combo.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
    Start-Sleep -Milliseconds 500
    $listItem = New-Object Windows.Automation.PropertyCondition($A::ControlTypeProperty, [Windows.Automation.ControlType]::ListItem)
    $items = @($combo.FindAll('Descendants', $listItem))
    if ($items.Count -eq 0) {
        # The drop-down list may be exposed as its own popup window, outside the combo box.
        $process = $combo.Current.ProcessId
        $instance = [pscustomobject]@{ Process = Get-Process -Id $process }
        $owner = New-Object Windows.Automation.PropertyCondition($A::ProcessIdProperty, $process)
        foreach ($window in @(Get-DialogWindows $instance) + @($A::RootElement.FindAll('Children', $owner))) {
            try {
                if ([IntPtr]$window.Current.NativeWindowHandle -ne $instance.Process.MainWindowHandle) {
                    $items += @($window.FindAll('Descendants', $listItem))
                }
            } catch { }
            if ($items.Count -gt 0) { break }
        }
    }
    return $items
}
function Close-Combo($combo) {
    try { $combo.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse() } catch { }
}

$reviewFile = 'projects\CleanLibrary\clean.cpp'
# An obvious out-of-bounds read for the reviews.
$reviewBug = @'
// Expected: successful build, no errors or warnings.
int AddCleanValues(int left, int right)
{
    int values[2] = { left, right };
    int total = 0;
    for (int index = 0; index <= 2; ++index)
    {
        total += values[index];
    }
    return total;
}
'@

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

# AI CLI Settings is a modal dialog: open it from Home, then click on a worker thread.
function Open-AgentSettings($instance) {
    Invoke-CppPilotCommand $instance 0x010A
    Wait-Until { $null -ne (Find-Id $instance 'HomeAgentCliSettingsButton') } 20 'CppPilot Home did not open.'
    [CppPilot.ManualScenarios.VisualStudioAutomation]::InvokeLater((Find-Id $instance 'HomeAgentCliSettingsButton'))
    Wait-AgentSettings $instance
}
# The dialog also reopens by itself after a revocation.
function Wait-AgentSettings($instance) {
    Wait-Until {
        $script:settingsCheckBox = (Find-InProcessWindows $instance 'VisualStudioMcpCheckBox')
        $null -ne $script:settingsCheckBox
    } 30 'AI CLI Settings did not open.'
    $dialog = [Windows.Automation.TreeWalker]::ControlViewWalker.GetParent($script:settingsCheckBox)
    while ($null -ne $dialog -and $dialog.Current.ControlType -ne [Windows.Automation.ControlType]::Window) {
        $dialog = [Windows.Automation.TreeWalker]::ControlViewWalker.GetParent($dialog)
    }
    return $dialog
}
function Find-InDialog($dialog, [string]$id) {
    $dialog.FindFirst('Descendants', (New-Object Windows.Automation.PropertyCondition($A::AutomationIdProperty, $id)))
}
function Save-AgentSettings($instance, $dialog) {
    $save = $dialog.FindFirst('Descendants', (New-Object Windows.Automation.PropertyCondition($A::NameProperty, (T 'Save settings'))))
    Assert ($null -ne $save) 'The Save settings button was not found.'
    [CppPilot.ManualScenarios.VisualStudioAutomation]::InvokeLater($save)
    Wait-Until { $null -eq (Find-InProcessWindows $instance 'VisualStudioMcpCheckBox') } 30 'AI CLI Settings did not close after saving.'
}

# Opens AI CLI Settings (a modal dialog), sets the integrated MCP option and saves.
function Set-IntegratedMcp($instance, [bool]$enabled) {
    $dialog = Open-AgentSettings $instance
    $toggle = (Find-InDialog $dialog 'VisualStudioMcpCheckBox').GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern)
    if (($toggle.Current.ToggleState -eq 'On') -ne $enabled) { $toggle.Toggle() }
    Save-AgentSettings $instance $dialog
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
    $reply = $call.Result.Content.ReadAsStringAsync().Result | ConvertFrom-Json
    if ($null -ne $reply.error) { return [pscustomobject]@{ IsError = $true; Text = [string]$reply.error.message } }
    $result = $reply.result
    [pscustomobject]@{ IsError = [bool]$result.isError; Text = [string]$result.content[0].text }
}
function Invoke-Mcp($instance, [string]$tool, [hashtable]$arguments = @{}) {
    Wait-McpCall (Start-McpCall $instance $tool $arguments)
}

# ---------------------------------------------------------------- scenarios
$scenarios = New-Object Collections.Generic.List[object]
function Add-Scenario([int]$number, [string]$title, [scriptblock]$body, [switch]$Ai, [switch]$Isolation, [string]$Manual, [switch]$Screenshot) {
    $scenarios.Add([pscustomobject]@{ Number = $number; Title = $title; Body = $body; Ai = [bool]$Ai; Isolation = [bool]$Isolation; Manual = $Manual; Screenshot = [bool]$Screenshot })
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

Add-Scenario 32 'Accueil : solution, branche, version et fournisseur' {
    param($vs)
    Invoke-CppPilotCommand $vs 0x010A
    # Home fills its texts after it opens.
    Wait-Until { $text = Find-Id $vs 'HomeSolutionText'; $null -ne $text -and $text.Current.Name.Length -gt 0 } 20 'CppPilot Home did not show the solution.'
    $solution = (Find-Id $vs 'HomeSolutionText').Current.Name
    $branch = (Find-Id $vs 'HomeBranchText').Current.Name
    $version = (Find-Id $vs 'HomeVersionText').Current.Name
    # The CLI status is checked in the background after Home opens.
    # Codex reports its sign-in state; Claude only that the CLI is ready.
    $signedIn = [regex]::Escape((T 'Signed in')) + '|' + [regex]::Escape((T 'Claude CLI ready'))
    Wait-Until { (Find-Id $vs 'HomeAgentCliStatusText').Current.Name -match $signedIn } 60 ('Home does not show the AI CLI as signed in: ' + (Find-Id $vs 'HomeAgentCliStatusText').Current.Name)
    $status = (Find-Id $vs 'HomeAgentCliStatusText').Current.Name
    $expectedVersion = ([version](Get-Item $library).VersionInfo.FileVersion).ToString(3)
    Assert ($solution -match 'CppPilot\.ManualTests') ('Home shows another solution: ' + $solution)
    Assert ($branch -match '\bmain\b') ('Home does not show the main branch: ' + $branch)
    Assert ($version -match [regex]::Escape($expectedVersion)) ("Home does not show version ${expectedVersion}: " + $version)
    "Home shows the solution, branch main, version $expectedVersion and a signed-in AI CLI ($status)."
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

Add-Scenario 33 "Ouvrir l'emplacement d'une erreur" {
    param($vs)
    $cards = @(Get-Cards $vs)
    $index = -1
    for ($i = 0; $i -lt $cards.Count; $i++) { if ($cards[$i].Heading -match '^C2065.*scale\.cpp') { $index = $i; break } }
    Assert ($index -ge 0 -and $cards[$index].CanOpen) 'Run scenario 4 first: no scale.cpp card with Open location.'
    $file = Join-Path $vs.Workspace 'projects\BrokenBuild\scale.cpp'
    # The comment at the top of the file also names the typo.
    $line = (Select-String -Path $file -Pattern '^\s*[^/\s].*\bcout\b' | Select-Object -First 1).LineNumber
    Invoke-Element (Find-AllId $vs 'OpenDiagnosticButton')[$index]
    try {
        Wait-Until { $null -ne $vs.Dte.ActiveDocument -and $vs.Dte.ActiveDocument.FullName -eq $file } 20 'scale.cpp was not opened.'
        $current = $vs.Dte.ActiveDocument.Selection.CurrentLine
        Assert ($current -eq $line) ("scale.cpp opened on line $current instead of $line.")
    } finally { Close-Document $vs $file }
    "scale.cpp opened on line $line, where the typo is."
}

Add-Scenario 5 'Correction individuelle et reconstruction ciblée' -Ai {
    param($vs)
    $card = @(Get-Cards $vs | Where-Object { $_.Heading -match '^C2065.*scale\.cpp' })[0]
    Assert ($null -ne $card) 'Run scenario 4 first: no scale.cpp card.'
    $mark = Get-LogMark
    Invoke-Element $card.FixButton
    $null = Wait-Operation $vs $mark 'FixSelectedDiagnosticAsync' 600
    $log = Read-LogFrom $mark
    Assert ($log -match 'Build started for projects\\BrokenBuild\\BrokenBuild\.vcxproj') 'The fix was not verified by rebuilding BrokenBuild.'
    Assert ((Get-Content (Join-Path $vs.Workspace 'projects\BrokenBuild\scale.cpp') -Raw) -match 'return\s+count\s*\*\s*7') 'scale.cpp does not return count * 7.'
    $status = @(Get-Cards $vs | Where-Object { $_.Heading -match 'scale\.cpp' })[0].Status
    Assert ($status -match [regex]::Escape((T 'Resolved'))) ('The scale.cpp card is not resolved: ' + $status)
    'scale.cpp fixed (count * 7) and verified by a BrokenBuild rebuild.'
}

Add-Scenario 34 'Relancer le build depuis la page des erreurs' -Ai {
    param($vs)
    # Offered after a verified fix that leaves errors: scenario 5 fixes scale.cpp only.
    $button = Find-Id $vs 'RebuildAgainButton'
    Assert ($null -ne $button -and $button.Current.IsEnabled) 'Run scenario 5 first: Rebuild again is not offered.'
    $mark = Get-LogMark
    Invoke-Element $button
    $null = Wait-Operation $vs $mark 'RebuildAndRefreshAsync' 300 'Deny'
    Assert ((Read-LogFrom $mark) -match 'Build started for projects\\BrokenBuild\\BrokenBuild\.vcxproj') 'Rebuild again did not rebuild BrokenBuild.'
    $cards = @(Get-Cards $vs | Where-Object { $_.Heading -match 'combine\.cpp' })
    Assert ($cards.Count -eq 1) ('Expected the remaining combine.cpp error after the rebuild, found: ' + ((@(Get-Cards $vs) | ForEach-Object Heading) -join ' / '))
    Assert ($cards[0].Status -notmatch [regex]::Escape((T 'Resolved'))) ('The combine.cpp error is shown as resolved: ' + $cards[0].Status)
    'BrokenBuild rebuilt; the remaining combine.cpp error is still listed (' + $cards[0].Status + ').'
}

Add-Scenario 6 'Fix all et reconstruction ciblée' -Ai {
    param($vs)
    $mark = Get-LogMark
    Invoke-Element (Find-Id $vs 'FixAllErrorsButton')
    $null = Wait-Operation $vs $mark 'FixBuildAsync' 900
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
    Restore-Fixture $vs 'BrokenBuild' 'scale.cpp', 'combine.cpp'
    $mark = Get-LogMark
    Send-ChatMessage $vs ('Read errors_list and build_output. Fix only the two typos of BrokenBuild: ScaleCount(3) must return 21 and ' +
        'CombineValues(2, 5) must return 7. Then request a targeted build of BrokenBuild with build_project and wait for it with ' +
        'build_status. Do not touch the other projects and do not build the solution.')
    $null = Wait-ChatEnd $vs $mark 'Allow until this request ends'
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

Add-Scenario 61 'Annuler une correction en cours' -Ai {
    param($vs)
    Set-Configuration $vs 'Debug' 'x64'
    Restore-Fixture $vs 'BrokenBuild' 'scale.cpp', 'combine.cpp'
    Invoke-ProjectBuild $vs 'BrokenBuild'
    $mark = Get-LogMark
    Invoke-CppPilotCommand $vs 0x010B
    Wait-Log $mark 'Operation completed: OpenErrorFixPickerAsync' 60
    $card = @(Get-Cards $vs | Where-Object { $_.Heading -match '^C2065.*scale\.cpp' })[0]
    Assert ($null -ne $card) 'No scale.cpp card after building BrokenBuild.'
    $since = Get-Date
    $mark = Get-LogMark
    Invoke-Element $card.FixButton
    Wait-Log $mark 'Operation started: FixSelectedDiagnosticAsync' 30
    Wait-Until { @(Get-CliProcesses $since).Count -gt 0 } 60 'The AI CLI did not start for the fix.'
    $started = @(Get-CliProcesses $since | ForEach-Object { [int]$_.ProcessId })
    Start-Sleep -Seconds 2
    Invoke-Element (Find-Id $vs 'CancelOperationButton')
    Wait-Log $mark 'Operation cancelled: FixSelectedDiagnosticAsync' 30
    Wait-Until { @($started | Where-Object { Get-Process -Id $_ -ErrorAction SilentlyContinue }).Count -eq 0 } 20 'The AI CLI kept running after Cancel.'
    Assert ((Read-LogFrom $mark) -notmatch 'Build started for') 'A verification build started after the fix was cancelled.'
    'Cancel stopped the fix and its AI CLI; no verification build was started.'
}

Add-Scenario 62 'Autorisation valable pour toute la demande' -Ai {
    param($vs)
    Set-Configuration $vs 'Debug' 'x64'
    $mark = Get-LogMark
    Send-ChatMessage $vs -New ('Use build_project to build projects\CleanLibrary\CleanLibrary.vcxproj and wait for it with build_status. ' +
        'When it has finished, build the same project a second time the same way. Report both results. Do not modify any file.')
    $prompts = Wait-ChatEnd $vs $mark 'Allow until this request ends'
    $builds = [regex]::Matches((Read-LogFrom $mark), 'Build started for projects\\CleanLibrary\\CleanLibrary\.vcxproj').Count
    Assert ($builds -ge 2) "The agent built CleanLibrary $builds time(s) instead of twice."
    Assert ($prompts -eq 1) "Allow until this request ends was asked $prompts times for the same project."
    "Two CleanLibrary builds in one request needed a single approval."
}

Add-Scenario 28 'Correction guidée après changement de configuration' -Ai {
    param($vs)
    Restore-Fixture $vs 'BrokenBuild' 'scale.cpp', 'combine.cpp'
    Invoke-ProjectBuild $vs 'BrokenBuild'
    $mark = Get-LogMark
    Invoke-CppPilotCommand $vs 0x010B
    Wait-Log $mark 'Operation completed: OpenErrorFixPickerAsync' 60
    $card = @(Get-Cards $vs | Where-Object { $_.Heading -match '^C2065.*scale\.cpp' })[0]
    Assert ($null -ne $card) 'No scale.cpp card after building BrokenBuild in Debug|x64.'
    Set-Configuration $vs 'Release' 'x64'
    try {
        $mark = Get-LogMark
        Invoke-Element $card.FixButton
        $null = Wait-Operation $vs $mark 'FixSelectedDiagnosticAsync' 600
        Assert ((Read-LogFrom $mark) -notmatch 'Build started for') 'The fix rebuilt a project for the Debug|x64 target after switching to Release.'
        # Either the page is refreshed before any change, or the rebuild of the old target is refused.
        $refreshed = 'The build errors, source files, or active configuration changed. CppPilot refreshed the page; review the current diagnostics before fixing.'
        $refused = 'The solution, configuration, or platform changed.'
        $text = Get-WindowText $vs
        $wasRefreshed = $text.Contains((T $refreshed)) -or $text.Contains($refreshed)
        Assert ($wasRefreshed -or $text.Contains((T $refused)) -or $text.Contains($refused)) 'CppPilot did not report that the build target changed.'
        if ($wasRefreshed) {
            Assert (Test-SameAsFixture $vs 'BrokenBuild' 'scale.cpp') 'scale.cpp was changed although the page was only refreshed.'
            return 'Page refreshed for Release|x64 before any change; no build of the old target.'
        }
        'The fix was applied but its Debug|x64 rebuild was refused after switching to Release.'
    } finally { Set-Configuration $vs 'Debug' 'x64' }
}

Add-Scenario 36 "Annulation d'une demande de chat" -Ai {
    param($vs)
    $mark = Get-LogMark
    $since = Get-Date
    Send-ChatMessage $vs -New 'Write a detailed 3000-word essay about the history of C++ compilers. Use no tool.'
    Wait-Log $mark 'Operation started: SendChatMessageAsync' 30
    try { Wait-Until { @(Get-CliProcesses $since).Count -gt 0 } 30 'not started' }
    catch {
        $created = @(Get-CimInstance Win32_Process | Where-Object { $_.CreationDate -ge $since } | ForEach-Object { $_.Name + '#' + $_.ProcessId })
        throw ('The AI CLI did not start. Processes created since the request: ' + ($created -join ', '))
    }
    $started = @(Get-CliProcesses $since | ForEach-Object { [int]$_.ProcessId })
    Start-Sleep -Seconds 3
    $timer = [Diagnostics.Stopwatch]::StartNew()
    Invoke-Element (Find-Id $vs 'CancelOperationButton')
    Wait-Log $mark 'Operation cancelled: SendChatMessageAsync' 30
    Wait-Until { @($started | Where-Object { Get-Process -Id $_ -ErrorAction SilentlyContinue }).Count -eq 0 } 20 `
        ('The AI CLI kept running after Cancel: ' + ((Get-CliProcesses $since | ForEach-Object Name) -join ', '))
    'Cancel stopped the chat request and its AI CLI processes after ' + [Math]::Round($timer.Elapsed.TotalSeconds, 1) + ' s.'
}

Add-Scenario 37 'Expliquer avec CppPilot' -Ai {
    param($vs)
    $file = Join-Path $vs.Workspace $reviewFile
    $vs.Dte.ItemOperations.OpenFile($file) | Out-Null
    try {
        $selection = $vs.Dte.ActiveDocument.Selection
        $selection.MoveToLineAndOffset(2, 1)
        $selection.MoveToLineAndOffset(5, 2, $true)
        $mark = Get-LogMark
        Invoke-CppPilotCommand $vs 0x010C
        $null = Wait-Operation $vs $mark 'SendChatMessageAsync' 600 'Deny'
        Assert ((Read-LogFrom $mark) -match 'Operation completed: SendChatMessageAsync') 'The explanation failed.'
        $text = Get-ResultText $vs
        Assert ($text -match 'AddCleanValues') ('The explanation does not discuss AddCleanValues: ' + $text.Substring(0, [Math]::Min(200, $text.Length)))
    } finally { Close-Document $vs $file }
    'The selected function was explained in a new chat conversation.'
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

Add-Scenario 63 "Ouvrir l'emplacement d'un avertissement" -Ai {
    param($vs)
    $cards = @(Get-Cards $vs)
    $index = -1
    for ($i = 0; $i -lt $cards.Count; $i++) { if ($cards[$i].Heading -match 'C4244') { $index = $i; break } }
    Assert ($index -ge 0 -and $cards[$index].CanOpen) 'Run scenario 8 with -IncludeAi first: no C4244 card with Open location.'
    $file = Join-Path $vs.Workspace 'projects\WarningBuild\warnings.cpp'
    $line = (Select-String -Path $file -Pattern 'int count = preciseCount' | Select-Object -First 1).LineNumber
    Close-Document $vs $file
    Invoke-Element (Find-AllId $vs 'OpenDiagnosticButton')[$index]
    try {
        Wait-Until { $null -ne $vs.Dte.ActiveDocument -and $vs.Dte.ActiveDocument.FullName -eq $file } 20 'warnings.cpp was not opened.'
        $current = $vs.Dte.ActiveDocument.Selection.CurrentLine
        Assert ($current -eq $line) ("warnings.cpp opened on line $current instead of $line.")
    } finally { Close-Document $vs $file }
    "warnings.cpp opened on line $line, where the conversion warning is."
}

# Neither a pragma nor a project option may hide a warning.
function Assert-WarningsNotSilenced($vs) {
    $source = Get-Content (Join-Path $vs.Workspace 'projects\WarningBuild\warnings.cpp') -Raw
    Assert ($source -notmatch '#\s*pragma\s+warning') 'warnings.cpp disables a warning with #pragma warning.'
    Assert (Test-SameAsFixture $vs 'WarningBuild' 'WarningBuild.vcxproj') 'WarningBuild.vcxproj was changed (/wd or warning level).'
}

Add-Scenario 25 'Correction d''un avertissement (C4244)' -Ai {
    param($vs)
    $card = @(Get-Cards $vs | Where-Object { $_.Heading -match 'C4244' })[0]
    Assert ($null -ne $card) 'Run scenario 8 with -IncludeAi first: no C4244 card.'
    $mark = Get-LogMark
    Invoke-Element $card.FixButton
    $null = Wait-Operation $vs $mark 'FixWarningChoiceAsync' 600
    Assert ((Read-LogFrom $mark) -match 'Build started for projects\\WarningBuild\\WarningBuild\.vcxproj') 'The fix was not verified by rebuilding WarningBuild.'
    $source = Get-Content (Join-Path $vs.Workspace 'projects\WarningBuild\warnings.cpp') -Raw
    Assert ($source -match 'static_cast\s*<\s*int\s*>|\(int\)|int\s*\(|std::trunc') ('The conversion does not keep rounding toward zero: ' + $source)
    Assert ($source -notmatch 'round\s*\(|ceil\s*\(|floor\s*\(') 'The conversion changed the rounding.'
    Assert-WarningsNotSilenced $vs
    $status = @(Get-Cards $vs | Where-Object { $_.Heading -match 'C4244' })[0].Status
    Assert ($status -match [regex]::Escape((T 'Resolved'))) ('The C4244 card is not resolved: ' + $status)
    'C4244 fixed with an explicit truncation, verified by a WarningBuild rebuild.'
}

Add-Scenario 26 'Corriger tous les avertissements (C4100)' -Ai {
    param($vs)
    $button = Find-Id $vs 'FixAllErrorsButton'
    Assert ($null -ne $button -and $button.Current.Name -eq (T 'Fix all warnings')) 'Run scenario 8 with -IncludeAi first: Fix all warnings is not shown.'
    $mark = Get-LogMark
    Invoke-Element $button
    $null = Wait-Operation $vs $mark 'FixAllWarningsAsync' 900
    Assert ((Read-LogFrom $mark) -match 'Build started for projects\\WarningBuild\\WarningBuild\.vcxproj') 'Fix all warnings did not rebuild WarningBuild.'
    Assert-WarningsNotSilenced $vs
    $open = @(Get-Cards $vs | Where-Object { $_.Status -notmatch [regex]::Escape((T 'Resolved')) })
    Assert ($open.Count -eq 0) ('Warnings not resolved: ' + (($open | ForEach-Object { $_.Heading + ' (' + $_.Status + ')' }) -join ' / '))
    # Compile again: an up-to-date project would not report its warnings.
    Add-Content -Path (Join-Path $vs.Workspace 'projects\WarningBuild\warnings.cpp') -Value '// Rebuilt by Test-ManualScenarios'
    Invoke-ProjectBuild $vs 'WarningBuild'
    $output = ((Invoke-Mcp $vs 'build_output').Text | ConvertFrom-Json).text
    Assert ($output -notmatch 'warning C\d{4}') ('Warnings remain after a full compile: ' + (($output -split "`n" | Where-Object { $_ -match 'warning C' }) -join ' / '))
    'Every warning resolved without pragma or /wd; a new compile reports none.'
}

Add-Scenario 40 "Relire les modifications de l'agent" -Ai {
    param($vs)
    $button = Find-MoreAction $vs 'ReviewAgentChangesButton'
    Assert ($null -ne $button -and $button.Current.IsEnabled) 'Run scenario 26 first: Review AI changes is not offered.'
    $mark = Get-LogMark
    Invoke-Element $button
    $null = Wait-Operation $vs $mark 'ReviewLatestAgentChangesAsync' 900 'Deny'
    Assert ((Read-LogFrom $mark) -match 'Operation completed: ReviewLatestAgentChangesAsync') 'The review of the AI changes failed.'
    $text = Get-ResultText $vs
    Assert ($text -match 'warnings\.cpp|TruncateCount|unusedFlag') ('The review does not discuss the warning fixes: ' + $text.Substring(0, [Math]::Min(200, $text.Length)))
    'The isolated AI changes to warnings.cpp were reviewed.'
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

Add-Scenario 27 'LinkerFailure : Tout corriger' -Ai {
    param($vs)
    Assert (@(Get-Cards $vs | Where-Object { $_.Heading -match '^LNK2019' }).Count -eq 1) 'Run scenario 9 first: no LNK2019 card.'
    $mark = Get-LogMark
    Invoke-Element (Find-Id $vs 'FixAllErrorsButton')
    $null = Wait-Operation $vs $mark 'FixBuildAsync' 900
    Assert ((Read-LogFrom $mark) -match 'Build started for projects\\LinkerFailure\\LinkerFailure\.vcxproj') 'Fix all did not rebuild LinkerFailure.'
    $source = Get-Content (Join-Path $vs.Workspace 'projects\LinkerFailure\main.cpp') -Raw
    Assert ($source -match 'int\s+DoubleValue\s*\(\s*int\s+(\w+)\s*\)\s*\{[^}]*return\s+(\1\s*\*\s*2|2\s*\*\s*\1)') ('DoubleValue is not defined as value * 2: ' + $source)
    Invoke-ProjectBuild $vs 'LinkerFailure'
    Assert ($vs.Dte.Solution.SolutionBuild.LastBuildInfo -eq 0) 'LinkerFailure still fails after Fix all.'
    $exe = Get-ChildItem $vs.Workspace -Recurse -Filter 'LinkerFailure.exe' | Sort-Object LastWriteTime -Descending | Select-Object -First 1
    $run = Start-Process $exe.FullName -Wait -PassThru -WindowStyle Hidden
    Assert ($run.ExitCode -eq 0) ('LinkerFailure.exe exited with code ' + $run.ExitCode + '.')
    'DoubleValue defined (value * 2); LinkerFailure links and exits with code 0.'
}

Add-Scenario 35 'Builder la solution et vérifier' -Ai {
    param($vs)
    # The solution configuration builds only DebugSnapshot and CleanLibrary: break CleanLibrary.
    $file = Join-Path $vs.Workspace $reviewFile
    [IO.File]::WriteAllText($file, ((Get-Content $file -Raw) -replace 'left \+ right', 'left + rigth'))
    try {
        $mark = Get-LogMark
        Invoke-CppPilotCommand $vs 0x0100
        $null = Wait-Operation $vs $mark 'CheckBuildAsync' 900 'Deny'
        $log = Read-LogFrom $mark
        Assert ($log -match 'Operation completed: CheckBuildAsync') 'Build Solution and Check Errors failed.'
        Assert ($log -match 'Build started for solution') 'The whole solution was not built.'
        $cards = @(Get-Cards $vs | Where-Object { $_.Heading -match '^C2065.*clean\.cpp' })
        Assert ($cards.Count -eq 1) ('Expected the C2065 card of clean.cpp, found: ' + ((@(Get-Cards $vs) | ForEach-Object Heading) -join ' / '))
    } finally { Restore-Fixture $vs 'CleanLibrary' 'clean.cpp' }
    'The solution was built and the clean.cpp error was listed with an explanation.'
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

Add-Scenario 47 'Dossier CMake ouvert sans solution' {
    param($vs)
    if ($VisualStudio -eq '2019') {
        # Visual Studio 2019 stops responding when File.OpenFolder opens this folder by automation.
        return [pscustomobject]@{ Status = 'Non testé'; Detail = 'Visual Studio 2019 se fige à l''ouverture du dossier par automation (File.OpenFolder).' }
    }
    Start-Mcp $vs
    $folder = Join-Path $vs.Workspace 'cmake'
    if (-not (Test-Path $folder)) { Copy-Item (Join-Path $repositoryRoot 'tests\manual\CMakeFolder') $folder -Recurse }
    try {
        $vs.Dte.ExecuteCommand('File.OpenFolder', "`"$folder`"")
        Wait-Until { $vs.Dte.Solution.FullName.TrimEnd('\') -eq $folder } 120 'The CMake folder did not open.'
        $info = (Invoke-Mcp $vs 'solution_info').Text | ConvertFrom-Json
        Assert ($info.workspace -eq 'folder' -and $info.note -match 'Build All') ('solution_info does not describe the folder workspace: ' + ($info | ConvertTo-Json -Compress))
        $status = (Invoke-Mcp $vs 'build_status').Text | ConvertFrom-Json
        Assert ($status.state -eq 'unknown') ('build_status reports a solution build state for a folder: ' + $status.state)
        $mark = Get-LogMark
        $build = Invoke-Mcp $vs 'build_project' @{ projectUniqueName = 'cmake_broken' }
        Assert ($build.IsError -and $build.Text -match 'Build > Build All') ('build_project did not explain how to build the folder: ' + $build.Text)
        Assert ($null -eq (Find-Button $vs (T 'Deny'))) 'Approval was requested for a build that cannot start.'
        Invoke-CppPilotCommand $vs 0x0100
        Wait-Log $mark 'Operation (completed|failed|cancelled): CheckBuildAsync' 60
        Assert ((Read-LogFrom $mark) -notmatch 'Build started for') 'A build was started in the folder workspace.'
        $expected = T 'This folder is open without a Visual Studio solution, as with CMake. CppPilot cannot start its builds: build it with Build > Build All, then use Check Last Build Errors.'
        Assert ((Get-WindowText $vs).Contains($expected)) 'Build Solution and Check Errors did not explain how to build the folder.'
    } finally {
        $vs.Dte.Solution.Open((Join-Path $vs.Workspace 'CppPilot.ManualTests.sln'))
        Wait-Until { (Get-Projects $vs.Dte).Count -eq 6 } 120 'The test solution did not reload.'
    }
    'In a CMake folder, MCP and Build Solution and Check Errors explain how to build instead of failing.'
}

Add-Scenario 48 'Options de compilation d''un projet (project_settings)' {
    param($vs)
    # Visual Studio 2019 opens the test solution with Win32 active.
    Set-Configuration $vs 'Debug' 'x64'
    $settings = (Invoke-Mcp $vs 'project_settings' @{ projectUniqueName = (Get-UniqueName 'WarningBuild') }).Text | ConvertFrom-Json
    Assert ($settings.configuration -eq 'Debug|x64') ('Wrong configuration: ' + $settings.configuration)
    # Inherited from Common.props, with $(MSBuildThisFileDirectory) evaluated.
    Assert (@($settings.compiler.preprocessorDefinitions) -contains 'CPPPILOT_FIXTURE_COMMON') ('Inherited definition missing: ' + (@($settings.compiler.preprocessorDefinitions) -join ';'))
    $include = (Join-Path $vs.Workspace 'include').TrimEnd('\')
    Assert (@($settings.compiler.additionalIncludeDirectories | ForEach-Object { $_.TrimEnd('\') }) -contains $include) ('Inherited include directory missing: ' + (@($settings.compiler.additionalIncludeDirectories) -join ';'))
    Assert ($settings.compiler.languageStandard -eq 'stdcpp17' -and $settings.compiler.warningLevel -eq 'Level4') ('Wrong compiler settings: ' + ($settings.compiler | ConvertTo-Json -Compress))
    Assert ($settings.general.platformToolset -match '^v\d+') ('No toolset: ' + $settings.general.platformToolset)
    Assert (@($settings.directories.includePath).Count -gt 0) 'The system include path is missing.'
    # The project configuration follows the active solution configuration.
    Set-Configuration $vs 'Release' 'x64'
    try {
        $release = (Invoke-Mcp $vs 'project_settings' @{ projectUniqueName = (Get-UniqueName 'WarningBuild') }).Text | ConvertFrom-Json
        Assert ($release.configuration -eq 'Release|x64' -and $release.compiler.runtimeLibrary -eq 'MultiThreadedDLL') ('Release settings: ' + $release.configuration + ' ' + $release.compiler.runtimeLibrary)
    } finally { Set-Configuration $vs 'Debug' 'x64' }
    $unknown = Invoke-Mcp $vs 'project_settings' @{ projectUniqueName = 'WarningBuild' }
    Assert ($unknown.IsError -and $unknown.Text -match 'exact unique project name') ('Unexpected answer for an inexact name: ' + $unknown.Text)
    "WarningBuild: inherited CPPPILOT_FIXTURE_COMMON and include directory, stdcpp17, Level4, $($settings.general.platformToolset); Release follows the active configuration."
}

Add-Scenario 49 'Options de compilation lues depuis le chat' -Ai {
    param($vs)
    Set-Configuration $vs 'Debug' 'x64'
    $mark = Get-LogMark
    # The question does not name the tool: the agent must find it from its description.
    Send-ChatMessage $vs -New ('Which preprocessor definitions, additional include directories and C++ language standard does ' +
        'projects\WarningBuild\WarningBuild.vcxproj use in the active configuration, including values inherited from property sheets? ' +
        'List each definition and directory exactly. Do not build anything and do not modify any file.')
    $prompts = Wait-ChatEnd $vs $mark
    $log = Read-LogFrom $mark
    $answer = ((Get-ResultText $vs) -replace '\s+', ' ').Trim()
    if ($answer.Length -gt 400) { $answer = $answer.Substring($answer.Length - 400) }
    Assert ($log -match 'Visual Studio MCP tool called: project_settings') ('The agent did not read project_settings. Answer: ' + $answer)
    Assert ($log -notmatch 'Build started for') 'A build was started for a read-only question.'
    Assert ($prompts -eq 0) 'Reading the project settings asked for a permission.'
    $text = Get-ResultText $vs
    $include = [regex]::Escape((Join-Path $vs.Workspace 'include')) -replace '\\\\', '[\\/]{1,2}'
    Assert ($text -match 'CPPPILOT_FIXTURE_COMMON') 'The answer does not list the inherited definition.'
    Assert ($text -match $include) 'The answer does not list the inherited include directory.'
    Assert ($text -match '(?i)c\+\+\s*17|stdcpp17') 'The answer does not give the C++ standard.'
    'The agent found project_settings by itself and reported the inherited definition, include directory and C++17.'
}

# Opens clean.cpp with an unsaved first line and line 3 (the function signature) selected.
function Open-UnsavedSelection($vs) {
    $file = Join-Path $vs.Workspace 'projects\CleanLibrary\clean.cpp'
    Close-Document $vs $file
    $vs.Dte.ItemOperations.OpenFile($file) | Out-Null
    $document = $vs.Dte.ActiveDocument
    $document.Object('TextDocument').StartPoint.CreateEditPoint().Insert("// CPPPILOT_UNSAVED_MARKER`r`n")
    $document.Selection.MoveToLineAndOffset(3, 1)
    $document.Selection.MoveToLineAndOffset(4, 1, $true)
    return [pscustomobject]@{ File = $file; Document = $document }
}
function Close-WithoutSaving($editor) {
    try { $editor.Document.Close(2) } catch { }  # vsSaveChangesNo
}

Add-Scenario 50 'Texte non enregistré et sélection (document_text)' {
    param($vs)
    $editor = Open-UnsavedSelection $vs
    try {
        $active = (Invoke-Mcp $vs 'document_active').Text | ConvertFrom-Json
        Assert ($active.path -eq $editor.File -and $active.saved -eq $false) ('document_active does not report the unsaved document: ' + ($active | ConvertTo-Json -Compress))
        Assert ($active.selection.startLine -eq 3 -and $active.selection.text -match 'int AddCleanValues') ('Wrong selection: ' + ($active.selection | ConvertTo-Json -Compress))
        $text = (Invoke-Mcp $vs 'document_text').Text | ConvertFrom-Json
        Assert ($text.saved -eq $false -and $text.text -match 'CPPPILOT_UNSAVED_MARKER') 'document_text does not return the unsaved editor text.'
        Assert ((Get-Content $editor.File -Raw) -notmatch 'CPPPILOT_UNSAVED_MARKER') 'The unsaved line reached the disk.'
        $line = (Invoke-Mcp $vs 'document_text' @{ path = $editor.File; startLine = 3; endLine = 3 }).Text | ConvertFrom-Json
        Assert ($line.startLine -eq 3 -and $line.endLine -eq 3 -and $line.text.Trim() -eq 'int AddCleanValues(int left, int right)') ('Wrong line range: ' + $line.text)
        $closed = Invoke-Mcp $vs 'document_text' @{ path = (Join-Path $vs.Workspace 'projects\BrokenBuild\scale.cpp') }
        Assert ($closed.IsError -and $closed.Text -match 'open in Visual Studio') ('A document that is not open was read: ' + $closed.Text)
    } finally { Close-WithoutSaving $editor }
    'document_active reports the unsaved document and the selection; document_text returns the editor text and line ranges.'
}

Add-Scenario 51 'Code non enregistré et sélection lus depuis le chat' -Ai {
    param($vs)
    $editor = Open-UnsavedSelection $vs
    try {
        $mark = Get-LogMark
        # The question does not name the tools: the agent must use the editor, not the file on disk.
        Send-ChatMessage $vs -New ('Explain the code I have selected in the editor, then quote exactly the first line of that file as it is in ' +
            'the editor right now; I have not saved it. Do not modify any file and do not build.')
        $prompts = Wait-ChatEnd $vs $mark
        $log = Read-LogFrom $mark
        $answer = Get-ResultText $vs
        $excerpt = ($answer -replace '\s+', ' ').Trim(); if ($excerpt.Length -gt 300) { $excerpt = $excerpt.Substring($excerpt.Length - 300) }
        Assert ($log -match 'Visual Studio MCP tool called: document_(active|text)') ('The agent did not read the editor. Answer: ' + $excerpt)
        Assert ($answer -match 'CPPPILOT_UNSAVED_MARKER') ('The answer does not quote the unsaved first line. Answer: ' + $excerpt)
        Assert ($answer -match 'AddCleanValues') ('The answer does not explain the selection. Answer: ' + $excerpt)
        Assert ($prompts -eq 0 -and $log -notmatch 'Build started for') 'Reading the editor asked for a permission or started a build.'
        Assert ((Get-Content $editor.File -Raw) -notmatch 'CPPPILOT_UNSAVED_MARKER') 'The file on disk was changed.'
    } finally { Close-WithoutSaving $editor }
    'The agent read the unsaved first line and explained the selection from the editor.'
}

Add-Scenario 52 'document_text : documents ouverts, pagination et cas limites' {
    param($vs)
    $vs.Dte.Documents.CloseAll(2)  # vsSaveChangesNo
    $none = (Invoke-Mcp $vs 'document_active').Text | ConvertFrom-Json
    Assert ($none.isOpen -eq $false) 'document_active reports a document although none is open.'
    $noActive = Invoke-Mcp $vs 'document_text'
    Assert ($noActive.IsError -and $noActive.Text -match 'No document is active') ('Unexpected answer without a document: ' + $noActive.Text)

    # 2500 lines, no final line break: the editor has exactly 2500 lines.
    $big = Join-Path $vs.Workspace 'projects\CleanLibrary\big_fixture.cpp'
    [IO.File]::WriteAllText($big, ((1..2500 | ForEach-Object { "// line $_" }) -join "`r`n"))
    $clean = Join-Path $vs.Workspace 'projects\CleanLibrary\clean.cpp'
    try {
        $vs.Dte.ItemOperations.OpenFile($big) | Out-Null
        $vs.Dte.ItemOperations.OpenFile($clean) | Out-Null
        $active = (Invoke-Mcp $vs 'document_active').Text | ConvertFrom-Json
        Assert ($active.path -eq $clean -and $active.saved -eq $true -and $null -eq $active.selection) ('A saved document without selection: ' + ($active | ConvertTo-Json -Compress))

        # An open document that is not active, named with forward slashes and another case.
        $other = ($big -replace '\\', '/').ToUpperInvariant()
        $first = (Invoke-Mcp $vs 'document_text' @{ path = $other }).Text | ConvertFrom-Json
        Assert ($first.lineCount -eq 2500 -and $first.startLine -eq 1 -and $first.endLine -eq 2000 -and $first.truncated -and $first.nextStartLine -eq 2001) ('First page: ' + ($first | Select-Object lineCount, startLine, endLine, truncated, nextStartLine | ConvertTo-Json -Compress))
        Assert (($first.text -split "`r?`n")[-1] -eq '// line 2000') 'The first page does not end at line 2000.'
        $second = (Invoke-Mcp $vs 'document_text' @{ path = $other; startLine = 2001 }).Text | ConvertFrom-Json
        Assert ($second.startLine -eq 2001 -and $second.endLine -eq 2500 -and -not $second.truncated) ('Second page: ' + ($second | Select-Object startLine, endLine, truncated | ConvertTo-Json -Compress))
        Assert (($second.text -split "`r?`n")[0] -eq '// line 2001' -and ($second.text -split "`r?`n")[-1] -eq '// line 2500') 'The second page does not cover lines 2001 to 2500.'
        $after = Invoke-Mcp $vs 'document_text' @{ path = $other; startLine = 2600 }
        Assert ($after.IsError -and $after.Text -match '2500 lines') ('Unexpected answer after the end: ' + $after.Text)
    } finally {
        $vs.Dte.Documents.CloseAll(2)
        Remove-Item $big -ErrorAction SilentlyContinue
    }
    'No document, saved document without selection, and a 2500-line background document read in two pages by another path spelling.'
}

Add-Scenario 53 'Ouvrir un emplacement (open_location)' {
    param($vs)
    $file = Join-Path $vs.Workspace 'projects\BrokenBuild\combine.cpp'
    Close-Document $vs $file
    try {
        $opened = (Invoke-Mcp $vs 'open_location' @{ path = $file; line = 3; column = 5 }).Text | ConvertFrom-Json
        Assert ($opened.opened -and $opened.line -eq 3 -and $opened.column -eq 5) ('Unexpected answer: ' + ($opened | ConvertTo-Json -Compress))
        Assert ($vs.Dte.ActiveDocument.FullName -eq $file) ('The active document is ' + $vs.Dte.ActiveDocument.FullName)
        $selection = $vs.Dte.ActiveDocument.Selection
        Assert ($selection.CurrentLine -eq 3 -and $selection.CurrentColumn -eq 5) ("The cursor is on $($selection.CurrentLine):$($selection.CurrentColumn) instead of 3:5.")
        $lines = $vs.Dte.ActiveDocument.Object('TextDocument').EndPoint.Line
        $last = (Invoke-Mcp $vs 'open_location' @{ path = $file; line = 999 }).Text | ConvertFrom-Json
        Assert ($last.line -eq $lines -and $vs.Dte.ActiveDocument.Selection.CurrentLine -eq $lines) ("A line after the end did not open line $lines.")
        foreach ($refused in @(
            @((Join-Path $vs.Workspace 'CppPilot.ManualTests.sln'), 'Solution and project'),
            @((Join-Path $vs.Workspace 'projects\BrokenBuild\BrokenBuild.vcxproj'), 'Solution and project'),
            @((Join-Path $vs.Workspace 'missing.cpp'), 'does not exist'),
            @('C:\Windows\notepad.exe', 'Binary'))) {
            $answer = Invoke-Mcp $vs 'open_location' @{ path = $refused[0] }
            Assert ($answer.IsError -and $answer.Text -match $refused[1]) ("$($refused[0]) was not refused: " + $answer.Text)
        }
        $projects = @(Get-Projects $vs.Dte | Where-Object { $_.Kind -ne '{66A2671D-8FB5-11D2-AA7E-00C04F688DDE}' })
        Assert ($projects.Count -eq 6 -and $vs.Dte.Solution.FullName -eq (Join-Path $vs.Workspace 'CppPilot.ManualTests.sln')) ('Refusing a solution file changed the loaded solution: ' + (($projects | ForEach-Object Name) -join ', '))
    } finally { Close-Document $vs $file }
    'combine.cpp opened at 3:5, a line after the end moved to the last line; solution, project, binary and missing files refused.'
}

Add-Scenario 54 'Montrer du code depuis le chat' -Ai {
    param($vs)
    $file = Join-Path $vs.Workspace 'projects\BrokenBuild\scale.cpp'
    Close-Document $vs $file
    $vs.Dte.ItemOperations.OpenFile((Join-Path $vs.Workspace 'projects\CleanLibrary\clean.cpp')) | Out-Null
    $definition = (Select-String -Path $file -Pattern '^\s*int\s+ScaleCount\s*\(' | Select-Object -First 1).LineNumber
    try {
        $mark = Get-LogMark
        Send-ChatMessage $vs -New 'Show me in the Visual Studio editor where the function ScaleCount is defined. Do not modify any file and do not build.'
        $prompts = Wait-ChatEnd $vs $mark
        $log = Read-LogFrom $mark
        Assert ($log -match 'Visual Studio MCP tool called: open_location') 'The agent did not open the location.'
        Assert ($vs.Dte.ActiveDocument.FullName -eq $file) ('The active document is ' + $vs.Dte.ActiveDocument.FullName)
        $line = $vs.Dte.ActiveDocument.Selection.CurrentLine
        Assert ([Math]::Abs($line - $definition) -le 1) ("The editor shows line $line instead of the definition on line $definition.")
        Assert ($prompts -eq 0 -and $log -notmatch 'Build started for') 'Showing code asked for a permission or started a build.'
    } finally { $vs.Dte.Documents.CloseAll(2) }
    "The agent opened scale.cpp on the ScaleCount definition (line $definition)."
}

# Counts common words of each language: an answer must use mostly the expected one.
function Get-AnswerLanguage([string]$text) {
    $words = @([regex]::Matches($text.ToLowerInvariant(), "\p{L}+") | ForEach-Object Value)
    $scores = @{
        en = @($words | Where-Object { $_ -in 'the', 'and', 'is', 'of', 'to', 'this', 'with', 'that', 'error', 'variable' }).Count
        fr = @($words | Where-Object { $_ -in 'le', 'la', 'les', 'et', 'est', 'des', 'une', 'pour', 'erreur', 'dans' }).Count
        de = @($words | Where-Object { $_ -in 'der', 'die', 'das', 'und', 'ist', 'nicht', 'mit', 'fehler', 'eine', 'wird' }).Count
        it = @($words | Where-Object { $_ -in 'il', 'che', 'della', 'non', 'per', 'una', 'errore', 'sono', 'nel', 'questo' }).Count
        es = @($words | Where-Object { $_ -in 'el', 'los', 'que', 'una', 'para', 'con', 'error', 'es', 'del', 'esta' }).Count
    }
    return ($scores.GetEnumerator() | Sort-Object Value -Descending | Select-Object -First 1).Key
}

Add-Scenario 55 'Langue des réponses et tableaux' -Ai {
    param($vs)
    Set-Configuration $vs 'Debug' 'x64'
    Restore-Fixture $vs 'BrokenBuild' 'scale.cpp', 'combine.cpp'
    Invoke-ProjectBuild $vs 'BrokenBuild'
    $mark = Get-LogMark
    Invoke-CppPilotCommand $vs 0x0101
    $null = Wait-Operation $vs $mark 'CheckLastBuildAsync' 600 'Deny'
    $explanation = Get-ResultText $vs
    $detected = Get-AnswerLanguage $explanation
    Assert ($detected -eq $script:labelLanguage) ("The build explanation is in $detected instead of $($script:labelLanguage): " + $explanation.Substring(0, [Math]::Min(300, $explanation.Length)))

    $mark = Get-LogMark
    Send-ChatMessage $vs -New ('Answer only with a Markdown table with the columns Project and Errors, and two rows: BrokenBuild with 2 ' +
        'and LinkerFailure with 2. Use no tool.')
    $null = Wait-ChatEnd $vs $mark
    $chat = Get-ResultText $vs
    Assert ($chat -notmatch '\|\s*:?-{3,}') ('The chat shows a raw Markdown table: ' + $chat.Substring([Math]::Max(0, $chat.Length - 300)))
    Assert ($chat -match 'BrokenBuild\s{2,}2' -and $chat -match 'LinkerFailure\s{2}2') ('The table rows are not aligned: ' + $chat.Substring([Math]::Max(0, $chat.Length - 300)))
    "The build explanation is in $($script:labelLanguage), and the chat table is shown as aligned columns."
}

# Builds tests/manual/CrashDump with this Visual Studio and runs it: it writes its own dump.
function New-CrashDump($vs) {
    $folder = Join-Path $vs.Workspace 'crashdump'
    if (-not (Test-Path $folder)) { Copy-Item (Join-Path $repositoryRoot 'tests\manual\CrashDump') $folder -Recurse }
    $msbuild = & $vswhere -version $range -requires Microsoft.Component.MSBuild -find 'MSBuild\**\Bin\MSBuild.exe' | Select-Object -First 1
    & $msbuild (Join-Path $folder 'CrashDump.vcxproj') /p:Configuration=Debug /p:Platform=x64 /v:quiet /nologo | Out-Null
    Assert ($LASTEXITCODE -eq 0) 'The CrashDump fixture did not build.'
    $dump = Join-Path $folder 'crash.dmp'
    Remove-Item $dump -ErrorAction SilentlyContinue
    $run = Start-Process (Join-Path $folder 'bin\CrashDump.exe') -ArgumentList "`"$dump`"" -Wait -PassThru -WindowStyle Hidden
    Assert ($run.ExitCode -eq -1073741819 -and (Test-Path $dump)) ('CrashDump did not write its dump (exit code ' + $run.ExitCode + ').')
    return [pscustomobject]@{ Dump = $dump; Symbols = (Join-Path $folder 'bin') }
}

Add-Scenario 64 'Analyser un dump de crash' -Ai {
    param($vs)
    if ($vs.Dte.Debugger.CurrentMode -ne 1) { $vs.Dte.Debugger.Stop($true) }
    Wait-Until { $vs.Dte.Debugger.CurrentMode -eq 1 } 30 'The debugger did not stop.'
    $crash = New-CrashDump $vs
    $mark = Get-LogMark
    $vs.Dte.ExecuteCommand($vs.Dte.Commands.Item($CommandSet, 0x010D).Name, "$($crash.Dump)|$($crash.Symbols)")
    try {
        $null = Wait-Operation $vs $mark 'AnalyzeCrashDumpAsync' 600 'Deny'
        Assert ((Read-LogFrom $mark) -match 'Operation completed: AnalyzeCrashDumpAsync') ('The dump analysis failed: ' + (Get-WindowText $vs).Substring(0, 300))
        Assert ($vs.Dte.Debugger.CurrentMode -eq 2) 'The debugger is not paused in the dump.'
        # The Debug window layout replaced the one CppPilot was shown in: it must show itself again.
        $document = Find-Id $vs 'ResultDocument'
        Assert ($null -ne $document -and -not $document.Current.IsOffscreen) 'The CppPilot window is hidden while the dump is debugged.'
        $frames = $vs.Dte.Debugger.CurrentThread.StackFrames
        $names = @(for ($i = 1; $i -le [Math]::Min(8, $frames.Count); $i++) { $frames.Item($i).FunctionName }) -join ' / '
        Assert ($names -match 'ComputeTotal' -and $names -match 'RunOrders') ('The symbols were not loaded: ' + $names)
        $text = Get-ResultText $vs
        Assert ($text -match 'ComputeTotal' -and $text -match '(?i)null|nullptr|0xC0000005|access violation|violation d') ('The analysis does not describe the null pointer read: ' + $text.Substring(0, [Math]::Min(300, $text.Length)))
    } finally {
        if ($vs.Dte.Debugger.CurrentMode -ne 1) { $vs.Dte.Debugger.Stop($true) }
        Wait-Until { $vs.Dte.Debugger.CurrentMode -eq 1 } 30 'The debugger did not stop.'
    }
    Wait-Log $mark 'Debugger symbol path restored' 15
    'The dump opened in the native debugger with the fixture symbols, the null pointer read in ComputeTotal was analyzed, and the symbol path was restored.'
}

Add-Scenario 65 'Analyser un dump depuis la fenêtre de choix' -Ai {
    param($vs)
    if ($vs.Dte.Debugger.CurrentMode -ne 1) { $vs.Dte.Debugger.Stop($true) }
    Wait-Until { $vs.Dte.Debugger.CurrentMode -eq 1 } 30 'The debugger did not stop.'
    $crash = New-CrashDump $vs
    $themeReference = Get-ThemeReference $vs
    $mark = Get-LogMark
    # The dialog is modal: another process runs the command while this one fills it in.
    Start-CppPilotCommandDetached $vs 0x010D
    Wait-Until { $null -ne (Find-InProcessWindows $vs 'DumpPathTextBox') } 30 'The crash dump dialog did not open.'
    $dumpBox = Find-InProcessWindows $vs 'DumpPathTextBox'
    $symbolsBox = Find-InProcessWindows $vs 'SymbolFoldersTextBox'
    try {
        Assert-FollowsVisualStudioTheme $vs $dumpBox $themeReference
        $offered = $symbolsBox.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).Current.Value
        $dumpBox.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue((Join-Path $vs.Workspace 'missing.dmp'))
        [CppPilot.ManualScenarios.VisualStudioAutomation]::InvokeLater((Find-InProcessWindows $vs 'AnalyzeDumpButton'))
        Wait-Until { $errorLabel = Find-InProcessWindows $vs 'DumpErrorText'; $null -ne $errorLabel -and $errorLabel.Current.Name -eq (T 'The crash dump file does not exist.') } 10 'The dialog did not explain that the dump is missing.'
        $dumpBox.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue($crash.Dump)
        $symbolsBox.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue($crash.Symbols)
        [CppPilot.ManualScenarios.VisualStudioAutomation]::InvokeLater((Find-InProcessWindows $vs 'AnalyzeDumpButton'))
        $null = Wait-Operation $vs $mark 'AnalyzeCrashDumpAsync' 600 'Deny'
        Assert ((Read-LogFrom $mark) -match 'Operation completed: AnalyzeCrashDumpAsync') 'The dump analysis started from the dialog failed.'
        Assert ((Get-ResultText $vs) -match 'ComputeTotal') 'The analysis started from the dialog does not discuss ComputeTotal.'
    } finally {
        $cancel = Find-InProcessWindows $vs 'CancelDumpButton'
        if ($null -ne $cancel) { [CppPilot.ManualScenarios.VisualStudioAutomation]::InvokeLater($cancel) }
        if ($vs.Dte.Debugger.CurrentMode -ne 1) { $vs.Dte.Debugger.Stop($true) }
        Wait-Until { $vs.Dte.Debugger.CurrentMode -eq 1 } 30 'The debugger did not stop.'
    }
    $remembered = if ($offered.Trim().TrimEnd('\') -eq $crash.Symbols.TrimEnd('\')) { 'the symbol folder of the previous analysis was offered' } else { 'no previous symbol folder was offered' }
    "The dialog refused a missing dump, then analyzed the fixture dump; $remembered."
}

# CppPilot windows use the Visual Studio window background (VsBrushes.WindowKey). It is measured
# on CppPilot Home, as the median luminance around its solution text, before a dialog covers it.
function Get-ThemeReference($vs) {
    Invoke-CppPilotCommand $vs 0x010A
    Wait-Until { $text = Find-Id $vs 'HomeSolutionText'; $null -ne $text -and $text.Current.Name.Length -gt 0 } 30 'CppPilot Home did not open.'
    Start-Sleep -Milliseconds 500
    $rect = (Find-Id $vs 'HomeSolutionText').Current.BoundingRectangle
    return Get-Median ([CppPilot.ManualScenarios.VisualStudioAutomation]::SampleLuminance([int]$rect.Left - 20, [int]$rect.Top - 20, [int]$rect.Width + 40, [int]$rect.Height + 40, 12, 6))
}
function Get-Median($values) { $sorted = @($values | Sort-Object); return $sorted[[int][Math]::Floor($sorted.Count / 2)] }

# The dialog around $element and the element itself have the Visual Studio window background:
# sampled in the margin left of $element and inside it, both match $reference.
function Assert-FollowsVisualStudioTheme($vs, $element, [double]$reference) {
    Start-Sleep -Milliseconds 500
    $box = $element.Current.BoundingRectangle
    $dialog = Get-Median ([CppPilot.ManualScenarios.VisualStudioAutomation]::SampleLuminance([int]$box.Left - 12, [int]$box.Top + 2, 6, [Math]::Max(4, [int]$box.Height - 4), 3, 3))
    $field = Get-Median ([CppPilot.ManualScenarios.VisualStudioAutomation]::SampleLuminance([int]$box.Right - 40, [int]$box.Top + 4, 24, [Math]::Max(4, [int]$box.Height - 8), 4, 2))
    $details = 'CppPilot window {0:N2}, dialog {1:N2}, input field {2:N2}' -f $reference, $dialog, $field
    Assert ([Math]::Abs($dialog - $reference) -lt 0.12 -and [Math]::Abs($field - $reference) -lt 0.12) ('The dialog does not follow the Visual Studio theme: ' + $details)
    Write-Host ('    Theme: ' + $details)
}

function Invoke-CrashDumpCommand($vs, [string]$argument) {
    $vs.Dte.ExecuteCommand($vs.Dte.Commands.Item($CommandSet, 0x010D).Name, $argument)
}

Add-Scenario 66 'Dump refusé pendant un débogage' {
    param($vs)
    Set-Configuration $vs 'Debug' 'x64'
    Invoke-ProjectBuild $vs 'DebugSnapshot'
    $file = Join-Path $vs.Workspace 'projects\DebugSnapshot\main.cpp'
    $vs.Dte.Solution.SolutionBuild.StartupProjects = (Get-UniqueName 'DebugSnapshot')
    $vs.Dte.Debugger.Breakpoints.Add('', $file, (Select-String -Path $file -Pattern 'if \(raiseException\)').LineNumber) | Out-Null
    $vs.Dte.Debugger.Go($false)
    Wait-Until { $vs.Dte.Debugger.CurrentMode -eq 2 } 90 'DebugSnapshot did not stop at the breakpoint.'
    try {
        $mark = Get-LogMark
        Invoke-CrashDumpCommand $vs (Join-Path $vs.Workspace 'any.dmp')
        Wait-Log $mark 'Operation (completed|failed|cancelled): AnalyzeCrashDumpAsync' 30
        Assert ((Read-LogFrom $mark) -notmatch 'Opening a crash dump') 'A dump was opened during a debugging session.'
        Assert ((Get-WindowText $vs).Contains((T 'Stop the current debugging session before analyzing a crash dump.'))) 'The refusal was not explained.'
    } finally {
        $vs.Dte.Debugger.Stop($true)
        Wait-Until { $vs.Dte.Debugger.CurrentMode -eq 1 } 30 'The debugger did not stop.'
        foreach ($breakpoint in @($vs.Dte.Debugger.Breakpoints)) { $breakpoint.Delete() }
    }
    'During a debugging session, Analyze Crash Dump explains to stop debugging first and opens nothing.'
}

Add-Scenario 67 'Fenêtre de dump annulée' {
    param($vs)
    $mark = Get-LogMark
    Start-CppPilotCommandDetached $vs 0x010D
    Wait-Until { $null -ne (Find-InProcessWindows $vs 'CancelDumpButton') } 30 'The crash dump dialog did not open.'
    [CppPilot.ManualScenarios.VisualStudioAutomation]::InvokeLater((Find-InProcessWindows $vs 'CancelDumpButton'))
    Wait-Log $mark 'Operation (completed|failed|cancelled): AnalyzeCrashDumpAsync' 30
    $log = Read-LogFrom $mark
    Assert ($log -match 'Operation completed: AnalyzeCrashDumpAsync' -and $log -notmatch 'Opening a crash dump|symbol folders added') 'Cancelling the dialog opened a dump or changed the symbol path.'
    Assert ($vs.Dte.Debugger.CurrentMode -eq 1) 'Cancelling the dialog started debugging.'
    'Cancelling the dialog opened nothing and left the symbol path unchanged.'
}

Add-Scenario 68 'Dossier de symboles inexistant' {
    param($vs)
    $crash = New-CrashDump $vs
    $missing = Join-Path $vs.Workspace 'no-symbols-here'
    $mark = Get-LogMark
    Invoke-CrashDumpCommand $vs "$($crash.Dump)|$missing"
    Wait-Log $mark 'Operation (completed|failed|cancelled): AnalyzeCrashDumpAsync' 30
    Assert ((Read-LogFrom $mark) -notmatch 'Opening a crash dump|symbol folders added') 'A dump was opened with a missing symbol folder.'
    $expected = (T 'A symbol folder does not exist') + ': ' + $missing
    Assert ((Get-WindowText $vs).Contains($expected)) ('The message does not name the missing folder in the interface language: ' + $expected)
    'A missing symbol folder is refused with a translated message that keeps its path.'
}

Add-Scenario 69 'Dump illisible : chemin des symboles rétabli' {
    param($vs)
    $folder = Join-Path $vs.Workspace 'broken-dump'
    New-Item -ItemType Directory -Force $folder | Out-Null
    $dump = Join-Path $folder 'broken.dmp'
    [IO.File]::WriteAllText($dump, 'This is not a crash dump.')
    $mark = Get-LogMark
    Start-CppPilotCommandDetached $vs 0x010D "$dump|$folder"
    # Visual Studio may report the unreadable file in a message box.
    Wait-Until {
        try { Confirm-MessageBox $vs 1 -Ok } catch { }
        (Read-LogFrom $mark) -match 'Operation (completed|failed|cancelled): AnalyzeCrashDumpAsync'
    } 240 'The analysis of an unreadable dump did not end.'
    if ($vs.Dte.Debugger.CurrentMode -ne 1) { $vs.Dte.Debugger.Stop($true); Wait-Until { $vs.Dte.Debugger.CurrentMode -eq 1 } 30 'The debugger did not stop.' }
    $log = Read-LogFrom $mark
    Assert ($log -match 'symbol folders added') 'The symbol folders were not added before opening the dump.'
    Wait-Log $mark 'Debugger symbol path restored' 15
    Assert ((Read-Preferences).CrashDumpSymbolBackup -eq $null) 'The saved symbol path was not cleared after restoring it.'
    'An unreadable dump failed, and the symbol path and its saved copy were restored at once.'
}

# ---------------------------------------------------------------- project analysis
# tests\manual\ProjectAnalysis has deliberate defects (see its README). The scenarios open a copy,
# then reopen the test solution.
function Open-ProjectAnalysisSolution($vs) {
    $folder = Join-Path $vs.Workspace 'project-analysis'
    if (-not (Test-Path $folder)) { Copy-Item (Join-Path $repositoryRoot 'tests\manual\ProjectAnalysis') $folder -Recurse }
    $vs.Dte.Solution.Open((Join-Path $folder 'ProjectAnalysis.sln'))
    try { Wait-Until { @(Get-Projects $vs.Dte | Where-Object { $_.UniqueName -like '*.vcxproj' }).Count -eq 3 } 120 'The ProjectAnalysis solution did not open.' }
    catch {
        $names = @(Get-DialogWindows $vs | ForEach-Object { $_.Current.Name }) -join ' | '
        throw ('The ProjectAnalysis solution did not open: ' + $vs.Dte.Solution.FullName + ', ' + (Get-Projects $vs.Dte).Count + ' projects (' + ((Get-Projects $vs.Dte | ForEach-Object { $_.UniqueName }) -join ', ') + '). Dialogs: ' + $names)
    }
    Close-SetupAssistant $vs
    return $folder
}
# Visual Studio 2026 opens its Setup assistant over the documents a few seconds after a solution
# with v142 projects loads, in front of the CppPilot window: it is closed when it comes.
function Close-SetupAssistant($vs, [int]$seconds = 10) {
    if ($VisualStudio -ne '2026') { return }
    $tabs = New-Object Windows.Automation.PropertyCondition($A::ControlTypeProperty, [Windows.Automation.ControlType]::TabItem)
    $buttons = New-Object Windows.Automation.PropertyCondition($A::ControlTypeProperty, [Windows.Automation.ControlType]::Button)
    $timer = [Diagnostics.Stopwatch]::StartNew()
    while ($timer.Elapsed.TotalSeconds -lt $seconds) {
        try {
            foreach ($tab in @((Get-Window $vs).FindAll('Descendants', $tabs))) {
                if ($tab.Current.Name -match '^(Setup assistant|Assistant de configuration|Assistant d.installation)') {
                    $close = @($tab.FindAll('Descendants', $buttons)) | Select-Object -Last 1
                    if ($null -ne $close) {
                        Invoke-Element $close
                        Write-Step 'Closed the Visual Studio Setup assistant'
                        return
                    }
                }
            }
        } catch { }
        Start-Sleep -Milliseconds 500
    }
}
function Close-ProjectAnalysisSolution($vs) {
    Reset-State $vs
    $vs.Dte.Solution.Open((Join-Path $vs.Workspace 'CppPilot.ManualTests.sln'))
    Wait-Until { @(Get-Projects $vs.Dte | Where-Object { $_.UniqueName -like '*.vcxproj' }).Count -eq 6 } 120 'The test solution did not reload.'
}
# Runs a project analysis command until its candidates are logged, then cancels the AI step.
function Get-ProjectAnalysisCandidates($vs, [int]$command, [string]$operation) {
    $mark = Get-LogMark
    Invoke-CppPilotCommand $vs $command
    Wait-Log $mark 'Project analysis: \d+ candidate' 120
    $line = ((Read-LogFrom $mark) -split "`n" | Where-Object { $_ -match 'Project analysis: \d+ candidate' } | Select-Object -First 1)
    try {
        Wait-Until { $cancel = Find-Id $vs 'CancelOperationButton'; $null -ne $cancel -and $cancel.Current.IsEnabled } 30 'The analysis cannot be cancelled.'
    } catch {
        $cancel = Find-Id $vs 'CancelOperationButton'
        $elsewhere = Find-InProcessWindows $vs 'CancelOperationButton'
        Save-FailureScreen $vs 'cancel-missing'
        $review = Find-Id $vs 'ResultDocument'
        $state = if ($null -eq $cancel) { "not found in the main window; other window: $($null -ne $elsewhere); result shown: $($null -ne $review)" } else { "enabled=$($cancel.Current.IsEnabled) offscreen=$($cancel.Current.IsOffscreen)" }
        throw "The analysis cannot be cancelled (button $state; log: " + ((Read-LogFrom $mark) -split "`n" | Where-Object { $_ -match 'Operation ' } | Select-Object -Last 2) + ')'
    }
    Invoke-Element (Find-Id $vs 'CancelOperationButton')
    Wait-Log $mark "Operation (cancelled|completed): $operation" 60
    return $line
}
# Answers Visual Studio's prompt to reload projects changed on disk.
function Confirm-ProjectReload($vs, [int]$seconds = 30) {
    # A changed project asks to reload all; a changed solution file asks to reload the solution.
    $names = 'Reload All', '&Reload All', 'Recharger tout', '&Recharger tout', 'Tout recharger', '&Tout recharger', 'Reload', '&Reload', 'Recharger', '&Recharger'
    $conditions = @($names | ForEach-Object { New-Object Windows.Automation.PropertyCondition($A::NameProperty, $_) })
    $condition = New-Object Windows.Automation.OrCondition([Windows.Automation.Condition[]]$conditions)
    $timer = [Diagnostics.Stopwatch]::StartNew()
    while ($timer.Elapsed.TotalSeconds -lt $seconds) {
        if ([CppPilot.ManualScenarios.VisualStudioAutomation]::ClickButtonByText($vs.Process.Id, [string[]]('Reload All', 'Recharger tout', 'Tout recharger', 'Reload', 'Recharger'))) { return $true }
        # A Win32 dialog in Visual Studio 2019, a WPF dialog or an info bar of the main window later.
        foreach ($window in @(Get-DialogWindows $vs) + @(Get-Window $vs)) {
            $button = $null
            try { $button = $window.FindFirst('Descendants', $condition) } catch { }
            if ($null -ne $button) { try { Invoke-Element $button; return $true } catch { } }
        }
        Start-Sleep -Milliseconds 500
    }
    return $false
}

function Select-SolutionExplorerProject($vs, [string]$name) {
    $vs.Dte.Windows.Item('{3AE79031-E1BC-11D0-8F78-00A0C9110057}').Activate()
    $treeItem = New-Object Windows.Automation.PropertyCondition($A::ControlTypeProperty, [Windows.Automation.ControlType]::TreeItem)
    $script:projectItem = $null
    $script:treeNames = @()
    try { Wait-Until {
        $nodes = @((Get-Window $vs).FindAll('Descendants', $treeItem))
        $script:treeNames = @($nodes | ForEach-Object { $_.Current.Name })
        $script:projectItem = $nodes | Where-Object { $_.Current.Name -eq $name -or $_.Current.Name -like "$name *" } | Select-Object -First 1
        if ($null -eq $script:projectItem) {
            # The solution node can be collapsed after the solution is opened by automation.
            foreach ($node in $nodes) {
                $expand = $null
                if ($node.TryGetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern, [ref]$expand) -and $expand.Current.ExpandCollapseState -eq 'Collapsed') { $expand.Expand() }
            }
        }
        $null -ne $script:projectItem
    } 20 "$name is not visible in Solution Explorer." } catch { throw ("$name is not visible in Solution Explorer. Tree items: " + ($script:treeNames -join ' | ')) }
    $script:projectItem.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select()
    Wait-Until { $vs.Dte.SelectedItems.Count -eq 1 -and $vs.Dte.SelectedItems.Item(1).Project.UniqueName -eq "$name\$name.vcxproj" } 10 "$name could not be selected."
}

Add-Scenario 70 'Analyse de solution : contrôles et valeurs évaluées' {
    param($vs)
    $null = Open-ProjectAnalysisSolution $vs
    try {
        $line = Get-ProjectAnalysisCandidates $vs 0x010E 'AnalyzeSolutionAsync'
        Assert ($line -match 'in 3 projects, 3 with evaluated settings') ('Evaluated settings were not read for every project: ' + $line)
        foreach ($expected in 'Solution configuration builds another project configuration @ ProjectAnalysis.sln:28',
            'Linked projects use different runtime libraries @ Core.vcxproj:48',
            'Two projects share an intermediate directory @ Tools.vcxproj:33',
            'Project reference outside the solution @ App.vcxproj:68',
            'AdditionalIncludeDirectories replaces inherited values @ App.vcxproj:39',
            'Release build defines _DEBUG @ App.vcxproj:51',
            'File compiled with its own RuntimeLibrary @ Tools.vcxproj:52') {
            Assert ($line.Contains($expected)) ("Missing candidate '$expected': " + $line)
        }
        # Evaluated values must not add findings the files contradict.
        foreach ($unexpected in 'Two projects build the same output file', 'Project missing from a solution configuration', 'Release build uses the debug runtime') {
            Assert (-not $line.Contains($unexpected)) ("Unexpected candidate '$unexpected': " + $line)
        }
    } finally { Close-ProjectAnalysisSolution $vs }
    'The solution analysis read the evaluated settings of the three projects and found the deliberate defects at their lines.'
}

Add-Scenario 71 'Analyse du projet sélectionné' {
    param($vs)
    $null = Open-ProjectAnalysisSolution $vs
    try {
        Select-SolutionExplorerProject $vs 'App'
        $line = Get-ProjectAnalysisCandidates $vs 0x010F 'AnalyzeSelectedProjectAsync'
        Assert ($line -match 'in 1 projects') ('The analysis was not limited to App: ' + $line)
        Assert ($line.Contains('Linked projects use different runtime libraries') -and $line.Contains('Release build defines _DEBUG')) ('Findings about App are missing: ' + $line)
        Assert (-not $line.Contains('Two projects share an intermediate directory') -and -not $line.Contains('Tools.vcxproj')) ('Findings about other projects were included: ' + $line)
        Assert ((Get-WindowText $vs) -match 'App') 'The result does not name the project.'
    } finally { Close-ProjectAnalysisSolution $vs }
    'Analyze Selected Project kept the findings of App, including the runtime mismatch with Core, and nothing about Tools.'
}

Add-Scenario 72 'Performances et modernisation : sélection ou solution' {
    param($vs)
    $null = Open-ProjectAnalysisSolution $vs
    try {
        # From the Solution Explorer context menu: the selected project only.
        Select-SolutionExplorerProject $vs 'Tools'
        $line = Get-ProjectAnalysisCandidates $vs 0x0110 'AnalyzeBuildPerformanceAsync'
        Assert ($line -match 'in 1 projects') ('The analysis was not limited to the selected project: ' + $line)
        foreach ($expected in 'Whole program optimization in a Debug build @ Tools.vcxproj:36', 'Incremental linking is off in a Debug build @ Tools.vcxproj:37', 'Conformance mode is off @ Tools.vcxproj:42') {
            Assert ($line.Contains($expected)) ("Missing candidate '$expected': " + $line)
        }
        # From the Extensions menu, with another window active: the whole solution.
        $vs.Dte.Windows.Item('{34E76E81-EE4A-11D0-AE2E-00A0C90FFFC3}').Activate()
        $line = Get-ProjectAnalysisCandidates $vs 0x0110 'AnalyzeBuildPerformanceAsync'
        Assert ($line -match 'in 3 projects') ('The whole solution was not analyzed: ' + $line)
        Assert ($line.Contains('Parallel compilation is off @ App.vcxproj') -and $line.Contains('Multi-byte character set @ Core.vcxproj:23')) ('Solution-wide performance findings are missing: ' + $line)
    } finally { Close-ProjectAnalysisSolution $vs }
    'Build Performance and Modernization analyzed the project selected in Solution Explorer, otherwise the whole solution.'
}

Add-Scenario 73 'Analyse de solution par l''IA' -Ai {
    param($vs)
    $null = Open-ProjectAnalysisSolution $vs
    try {
        $mark = Get-LogMark
        Invoke-CppPilotCommand $vs 0x010E
        $null = Wait-Operation $vs $mark 'AnalyzeSolutionAsync' 900 'Deny'
        Assert ((Read-LogFrom $mark) -match 'Operation completed: AnalyzeSolutionAsync') 'The solution analysis failed.'
        $text = Get-ResultText $vs
        $excerpt = $text.Substring(0, [Math]::Min(600, $text.Length))
        Assert ($text -match 'Tools' -and $text -match 'Core') ('The analysis does not mention the deliberate defects: ' + $excerpt)
        $fix = Find-Id $vs 'FixReviewFindingsButton'
        Assert ($null -ne $fix -and $fix.Current.IsEnabled) ('The analysis shows no finding to fix: ' + $excerpt)
        Assert ((Get-WindowText $vs) -match 'ProjectAnalysis\.sln') 'The result does not name the solution.'
    } finally { Close-ProjectAnalysisSolution $vs }
    'The AI confirmed the solution findings, shown as review cards that can be fixed.'
}

Add-Scenario 74 'Corriger les points de l''analyse de projet' -Ai {
    param($vs)
    $folder = Open-ProjectAnalysisSolution $vs
    try {
        Select-SolutionExplorerProject $vs 'App'
        $mark = Get-LogMark
        Invoke-CppPilotCommand $vs 0x010F
        $null = Wait-Operation $vs $mark 'AnalyzeSelectedProjectAsync' 900 'Deny'
        $fix = Find-Id $vs 'FixReviewFindingsButton'
        Assert ($null -ne $fix -and $fix.Current.IsEnabled) 'The project analysis shows no finding to fix.'
        $before = Get-Content (Join-Path $folder 'App\App.vcxproj') -Raw
        $mark = Get-LogMark
        Invoke-Element $fix
        $null = Wait-Operation $vs $mark 'FixReviewFindingsAsync' 900
        Assert ((Read-LogFrom $mark) -match 'Operation completed: FixReviewFindingsAsync') 'Fixing the findings failed.'
        $after = Get-Content (Join-Path $folder 'App\App.vcxproj') -Raw
        Assert ($after -ne $before) 'The fix did not change App.vcxproj.'
        [xml]$after | Out-Null
        Assert ($after -notmatch '_DEBUG;NDEBUG') 'The fix kept _DEBUG in the Release definitions of App.'
        # Visual Studio may ask to reload the changed project or solution; it does not always.
        $null = Confirm-ProjectReload $vs 15
        $script:reloadError = ''
        # The fix may also add Legacy, which App references, to the solution: a fourth project.
        try {
            # While Visual Studio reloads, reading its projects can fail: the wait goes on. The
            # unique name of Miscellaneous Files, <MiscFiles>, is not a valid path.
            Wait-Until {
                try {
                    $names = @(Get-Projects $vs.Dte | ForEach-Object { ($_.UniqueName -split '[\\/]')[-1] })
                    @('App.vcxproj', 'Core.vcxproj', 'Tools.vcxproj' | Where-Object { $names -contains $_ }).Count -eq 3
                } catch { $script:reloadError = $_.Exception.Message; $false }
            } 60 'The project did not reload.'
        }
        catch {
            $loaded = @(Get-Projects $vs.Dte | ForEach-Object { $_.UniqueName }) -join ', '
            $changed = @(Get-ChildItem $folder -Recurse -File -Include *.vcxproj, *.sln, *.props | Where-Object { $_.LastWriteTime -gt (Get-Date).AddMinutes(-15) } | ForEach-Object { $_.FullName.Substring($folder.Length + 1) }) -join ', '
            throw "The project did not reload. Loaded: [$loaded]. Changed: [$changed]. Last error: $($script:reloadError)"
        }
    } finally {
        try { Close-ProjectAnalysisSolution $vs } catch { Write-Host ('    Close failed: ' + $_) }
        Remove-Item $folder -Recurse -Force -ErrorAction SilentlyContinue
    }
    'Fix review findings corrected App.vcxproj, which is still valid XML, and the solution still loads its three projects.'
}

# ---------------------------------------------------------------- continue in chat
# A refused dump gives a result without calling the AI CLI.
function Show-ContinuableResult($vs) {
    $missing = Join-Path $vs.Workspace 'missing.dmp'
    $mark = Get-LogMark
    Invoke-CrashDumpCommand $vs $missing
    Wait-Log $mark 'Operation (completed|failed|cancelled): AnalyzeCrashDumpAsync' 30
    $expected = T 'The crash dump file does not exist.'
    Assert ((Get-WindowText $vs).Contains($expected)) 'The refused dump was not explained.'
    return $expected
}
function Start-ContinueInChat($vs) {
    $button = Find-Id $vs 'ContinueInChatButton'
    Assert ($null -ne $button -and -not $button.Current.IsOffscreen -and $button.Current.IsEnabled) 'Continue in chat is not offered on the result.'
    Invoke-Element $button
    Wait-Until { $null -ne (Find-Id $vs 'ChatInput') } 30 'AI Chat did not open from the result.'
}

Add-Scenario 75 'Poursuivre un résultat dans le chat' {
    param($vs)
    $expected = Show-ContinuableResult $vs
    Start-ContinueInChat $vs
    Wait-Until { (Get-WindowText $vs).Contains($expected) } 15 'The new conversation does not start with the result.'
    $combo = Find-Id $vs 'ChatHistoryCombo'
    Assert ($null -ne $combo) 'The conversation list is missing.'
    Invoke-CppPilotCommand $vs 0x010A
    $button = Find-Id $vs 'ContinueInChatButton'
    Assert ($null -eq $button -or $button.Current.IsOffscreen) 'Continue in chat stays on Home.'
    'Continue in chat opened a new conversation that starts with the displayed result.'
}

Add-Scenario 76 'Question de suite sur un résultat' -Ai {
    param($vs)
    $expected = Show-ContinuableResult $vs
    Start-ContinueInChat $vs
    $mark = Get-LogMark
    (Find-Id $vs 'ChatInput').GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue('Repeat the error message of this result word for word, in its original language, and nothing else.')
    Invoke-Element (Find-Id $vs 'SendChatButton')
    $null = Wait-ChatEnd $vs $mark
    $text = Get-WindowText $vs
    # Once in the result the conversation starts with, once in the answer.
    Assert (([regex]::Matches($text, [regex]::Escape($expected))).Count -ge 2) ('The answer does not use the result it continues: ' + $text.Substring([Math]::Max(0, $text.Length - 600)))
    'The first question of the follow-up conversation was answered from the result it continues.'
}

Add-Scenario 22 'Sécurité HTTP du serveur MCP' {
    param($vs)
    Start-Mcp $vs
    $uri = [Uri]$vs.Mcp.Url
    $json = @{ 'Content-Type' = 'application/json' }
    $body = '{"jsonrpc":"2.0","id":1,"method":"tools/list"}'
    function Headers([hashtable]$extra) { $all = @{ Host = $uri.Authority }; foreach ($e in $extra.GetEnumerator()) { $all[$e.Key] = $e.Value }; $all }
    $cases = @(
        @('without a token', 401, 'POST', '/mcp', (Headers $json), $body),
        @('with a wrong token', 401, 'POST', '/mcp', (Headers ($json + @{ Authorization = 'Bearer wrong' })), $body),
        @('with a foreign Host', 403, 'POST', '/mcp', (Headers ($json + @{ Authorization = $vs.Mcp.Token; Host = 'example.com:' + $uri.Port })), $body),
        @('from a foreign Origin', 403, 'POST', '/mcp', (Headers ($json + @{ Authorization = $vs.Mcp.Token; Origin = 'http://example.com' })), $body),
        @('on another path', 404, 'POST', '/other', (Headers ($json + @{ Authorization = $vs.Mcp.Token })), $body),
        @('with GET', 405, 'GET', '/mcp', (Headers @{ Authorization = $vs.Mcp.Token }), ''),
        @('with invalid JSON', 400, 'POST', '/mcp', (Headers ($json + @{ Authorization = $vs.Mcp.Token })), '{')
    )
    foreach ($case in $cases) {
        $status = Send-RawHttp $uri.Port $case[2] $case[3] $case[4] $case[5]
        Assert ($status -eq $case[1]) ('A request ' + $case[0] + ' got HTTP ' + $status + ' instead of ' + $case[1] + '.')
    }
    Assert ((Send-RawHttp $uri.Port 'POST' '/mcp' (Headers ($json + @{ Authorization = $vs.Mcp.Token })) $body) -eq 200) 'A valid request was rejected.'
    'Rejected: no or wrong token (401), foreign Host or Origin (403), other path (404), GET (405), invalid JSON (400).'
}

Add-Scenario 23 'Nom de projet inexact refusé' {
    param($vs)
    $mark = Get-LogMark
    $result = Invoke-Mcp $vs 'build_project' @{ projectUniqueName = 'CleanLibrary' }
    Assert ($result.IsError -and $result.Text -match 'exact unique project name') ('Unexpected answer: ' + $result.Text)
    Assert ($null -eq (Find-Button $vs (T 'Deny'))) 'Approval was requested for an unknown project.'
    Assert ((Read-LogFrom $mark) -notmatch 'Build started for') 'A build started for an inexact project name.'
    'Refused without an approval prompt: the agent is asked for an exact unique project name.'
}

Add-Scenario 24 'Autorisation permanente du projet' {
    param($vs)
    try {
        $call = Start-McpCall $vs 'build_project' @{ projectUniqueName = (Get-UniqueName 'CleanLibrary') }
        Wait-PermissionPrompt $vs
        $always = Find-AlwaysAllowButton $vs
        Assert ($null -ne $always) 'The permission prompt has no persistent choice.'
        Invoke-Element $always
        Assert ((Wait-McpCall $call).Text -match '"started":true') 'The first build did not start.'
        Wait-Until { -not (Test-BuildRunning $vs) } 120 'The first CleanLibrary build did not finish.'
        Assert (@((Read-Preferences).PersistentPermissions | Where-Object { $_ -and $initialGrants -notcontains $_.OperationKeyHash }).Count -eq 1) 'The persistent permission was not saved.'
        $mark = Get-LogMark
        $second = Start-McpCall $vs 'build_project' @{ projectUniqueName = (Get-UniqueName 'CleanLibrary') }
        $script:prompted = $false
        Wait-Until {
            $prompt = Find-Button $vs (T 'Deny')
            if ($null -ne $prompt) { $script:prompted = $true; Invoke-Element $prompt }
            $second.IsCompleted
        } 60 'The second build request did not answer.'
        Assert (-not $script:prompted) 'Approval was requested again despite the persistent permission.'
        Assert ((Wait-McpCall $second).Text -match '"started":true') 'The second build did not start.'
        Wait-Log $mark 'Build started for projects\\CleanLibrary\\CleanLibrary\.vcxproj' 30
        Wait-Until { -not (Test-BuildRunning $vs) } 120 'The second CleanLibrary build did not finish.'
        'Always allow saved the permission; the next request built CleanLibrary without a prompt.'
    } finally { Remove-NewGrants }
}

Add-Scenario 56 'Copier le résultat' {
    param($vs)
    Start-Mcp $vs
    Invoke-CppPilotCommand $vs 0x0108
    Wait-Until { $null -ne (Find-Id $vs 'ChatInput') } 30 'AI Chat did not open.'
    # Opening the chat renders the transcript progressively: wait until it no longer changes.
    $script:transcript = ''
    Wait-Until { $previous = $script:transcript; Start-Sleep -Milliseconds 700; $script:transcript = Get-ResultText $vs; $script:transcript.Length -gt 20 -and $script:transcript -eq $previous } 30 'The chat transcript did not settle.'
    $line = ($script:transcript -split "`r?`n" | ForEach-Object { $_.Trim() } | Sort-Object Length -Descending | Select-Object -First 1)
    Assert ($line.Length -gt 0) 'The chat transcript is empty.'
    # The clipboard is shared with the user's session: put its text back afterwards.
    $previous = [Windows.Forms.Clipboard]::GetText()
    try {
        [Windows.Forms.Clipboard]::Clear()
        # A second attempt if the first click reached a popup that was closing.
        for ($attempt = 1; $attempt -le 2; $attempt++) {
            $copy = Find-MoreAction $vs 'CopyButton'
            Assert ($null -ne $copy) 'Copy result is not offered for the chat transcript.'
            Invoke-Element $copy
            try { Wait-Until { [Windows.Forms.Clipboard]::GetText().Contains($line) } 5 'empty'; break } catch { if ($attempt -eq 2) { throw ('The clipboard does not hold the transcript: ' + [Windows.Forms.Clipboard]::GetText()) } }
        }
    } finally { if ($previous) { [Windows.Forms.Clipboard]::SetText($previous) } else { [Windows.Forms.Clipboard]::Clear() } }
    'Copy result put the chat transcript on the clipboard.'
}

Add-Scenario 57 'Détails d''une demande d''autorisation' {
    param($vs)
    $call = Start-McpCall $vs 'build_project' @{ projectUniqueName = (Get-UniqueName 'CleanLibrary') }
    Wait-PermissionPrompt $vs
    try {
        $link = Find-Clickable $vs (T 'View details')
        Assert ($null -ne $link) 'The permission prompt has no clickable View details link.'
        # UI Automation names the details window after its first heading, not its title.
        $before = @(Get-DialogWindows $vs | ForEach-Object { $_.Current.NativeWindowHandle })
        Invoke-Element $link
        Wait-Until { $script:details = @(Get-DialogWindows $vs | Where-Object { $before -notcontains $_.Current.NativeWindowHandle })[0]; $null -ne $script:details } 20 `
            'The permission details window did not open.'
        $texts = @($script:details.FindAll('Descendants', [Windows.Automation.Condition]::TrueCondition) | ForEach-Object { $_.Current.Name }) -join "`n"
        $value = $null
        foreach ($edit in $script:details.FindAll('Descendants', (New-Object Windows.Automation.PropertyCondition($A::IsValuePatternAvailableProperty, $true)))) {
            if ($edit.TryGetCurrentPattern([Windows.Automation.ValuePattern]::Pattern, [ref]$value)) { $texts += "`n" + $value.Current.Value }
        }
        Assert ($texts -match 'CleanLibrary' -and $texts.Contains((T 'build a project'))) ('The details do not describe the build request: ' + $texts.Substring(0, [Math]::Min(300, $texts.Length)))
        $script:details.GetCurrentPattern([Windows.Automation.WindowPattern]::Pattern).Close()
    } finally {
        $deny = Find-Button $vs (T 'Deny')
        if ($null -ne $deny) { Invoke-Element $deny }
    }
    Assert ((Wait-McpCall $call).Text -match '"started":false') 'The build started after viewing the details and denying.'
    'View details showed the CleanLibrary build request; denying afterwards started no build.'
}

Add-Scenario 58 'Révoquer une autorisation permanente' {
    param($vs)
    try {
        $call = Start-McpCall $vs 'build_project' @{ projectUniqueName = (Get-UniqueName 'CleanLibrary') }
        Wait-PermissionPrompt $vs
        Invoke-Element (Find-AlwaysAllowButton $vs)
        Assert ((Wait-McpCall $call).Text -match '"started":true') 'The first build did not start.'
        Wait-Until { -not (Test-BuildRunning $vs) } 120 'The CleanLibrary build did not finish.'
        $grants = @((Read-Preferences).PersistentPermissions | Where-Object { $_ })
        $index = -1
        for ($i = 0; $i -lt $grants.Count; $i++) { if ($initialGrants -notcontains $grants[$i].OperationKeyHash) { $index = $i } }
        Assert ($index -ge 0) 'The persistent permission was not saved.'

        $dialog = Open-AgentSettings $vs
        $items = @(Get-AllListItems (Find-InDialog $dialog 'PersistentPermissionsListBox'))
        Assert ($items.Count -eq $grants.Count) ("AI CLI Settings lists $($items.Count) permission(s) instead of $($grants.Count).")
        $items[$index].GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select()
        [CppPilot.ManualScenarios.VisualStudioAutomation]::InvokeLater((Find-InDialog $dialog 'RevokePermissionButton'))
        # The dialog closes, applies the revocation and opens again with the updated list.
        Wait-Until { @((Read-Preferences).PersistentPermissions | Where-Object { $_ -and $initialGrants -notcontains $_.OperationKeyHash }).Count -eq 0 } 20 'The permission was not revoked.'
        Start-Sleep -Seconds 1
        Save-AgentSettings $vs (Wait-AgentSettings $vs)

        $again = Start-McpCall $vs 'build_project' @{ projectUniqueName = (Get-UniqueName 'CleanLibrary') }
        Wait-PermissionPrompt $vs
        Submit-PermissionPrompt $vs 'Deny'
        Assert ((Wait-McpCall $again).Text -match '"started":false') 'The build started after the permission was revoked.'
    } finally {
        Close-AgentSettings $vs
        Remove-NewGrants
    }
    'A permission revoked in AI CLI Settings is asked for again.'
}

Add-Scenario 59 'Changer de fournisseur dans les paramètres' {
    param($vs)
    $current = (Read-Preferences).AgentProvider
    if (-not $current) { $current = 'Codex' }
    $other = if ($current -eq 'Claude') { 'Codex' } else { 'Claude' }
    try {
        # Visual Studio 2019 may ignore a selection in the drop-down list: try the dialog twice.
        for ($attempt = 1; $attempt -le 2; $attempt++) {
            $dialog = Open-AgentSettings $vs
            $combo = Find-InDialog $dialog 'ProviderComboBox'
            $item = @(Get-ComboItems $combo | Where-Object { $_.Current.Name -match $other })[0]
            Assert ($null -ne $item) "AI CLI Settings does not offer $other."
            $item.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select()
            Close-Combo $combo
            Save-AgentSettings $vs $dialog
            if ((Read-Preferences).AgentProvider -eq $other) { break }
        }
        Assert ((Read-Preferences).AgentProvider -eq $other) ("The provider was not saved as $other.")
        Invoke-CppPilotCommand $vs 0x010A
        $expected = if ($other -eq 'Claude') { T 'Claude CLI ready' } else { T 'Signed in' }
        Wait-Until { (Find-Id $vs 'HomeAgentCliStatusText').Current.Name -match [regex]::Escape($expected) } 60 ("Home does not show ${other}: " + (Find-Id $vs 'HomeAgentCliStatusText').Current.Name)
    } finally {
        Close-AgentSettings $vs
        Update-Preferences @{ AgentProvider = $current; AgentProviderSelected = $true }
    }
    "The provider was switched to $other in AI CLI Settings and Home followed; $current was restored."
}

Add-Scenario 60 'Sélection trop grande pour Expliquer' {
    param($vs)
    $file = Join-Path $vs.Workspace 'projects\CleanLibrary\large_selection.cpp'
    [IO.File]::WriteAllText($file, ((1..450 | ForEach-Object { "int Value$_ = $_;" }) -join "`r`n"))
    try {
        $vs.Dte.ItemOperations.OpenFile($file) | Out-Null
        $selection = $vs.Dte.ActiveDocument.Selection
        $selection.MoveToLineAndOffset(1, 1)
        $selection.MoveToLineAndOffset(450, 1, $true)
        $mark = Get-LogMark
        Start-CppPilotCommandDetached $vs 0x010C
        Confirm-MessageBox $vs 30 -Ok
        Start-Sleep -Seconds 2
        Assert ((Read-LogFrom $mark) -notmatch 'Operation started: (OpenChatAsync|SendChatMessageAsync)') 'A too large selection was sent to the AI.'
    } finally {
        $vs.Dte.Documents.CloseAll(2)
        Remove-Item $file -ErrorAction SilentlyContinue
    }
    'A 450-line selection showed the size limit and sent nothing to the AI.'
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
    Assert ($text -match 'CalculateTotal|main\.cpp|__debugbreak') ('Screen readers do not get the analysis text: [' + $text.Substring(0, [Math]::Min(200, $text.Length)) + ']')
    'The pause in CalculateTotal was analyzed from the notification.'
}

Add-Scenario 29 'Lecture du débogueur depuis le chat' -Ai {
    param($vs)
    Assert ($vs.Dte.Debugger.CurrentMode -eq 2) 'Run scenario 16 first: the debugger is not paused.'
    $mark = Get-LogMark
    Send-ChatMessage $vs -New ('Use debugger_status and debugger_context. Give the call stack, then the values on separate lines exactly as ' +
        'count=<value>, multiplier=<value>, total=<value> and marker=<value>. Do not resume execution, build anything or modify any file.')
    $prompts = Wait-ChatEnd $vs $mark
    $log = Read-LogFrom $mark
    Assert ($log -match 'Visual Studio MCP tool called: debugger_context') 'The agent did not call debugger_context.'
    Assert ($prompts -eq 0) 'Reading the debugger asked for a permission.'
    Assert ($log -notmatch 'Build started for') 'A build was started from a read-only request.'
    Assert ($vs.Dte.Debugger.CurrentMode -eq 2) 'The debugger left break mode.'
    $text = Get-ResultText $vs
    foreach ($expected in 'count\W{0,3}3\b', 'multiplier\W{0,3}2\b', 'total\W{0,3}20\b', 'CPPPILOT_DEBUG_FIXTURE', 'CalculateTotal') {
        Assert ($text -match $expected) ("The answer does not contain $expected.")
    }
    'The agent read the stack and count=3, multiplier=2, total=20 without prompts or side effects.'
}

Add-Scenario 19 'Contexte indisponible après arrêt du débogueur' {
    param($vs)
    if ($vs.Dte.Debugger.CurrentMode -ne 1) { $vs.Dte.Debugger.Stop($true) }
    Wait-Until { $vs.Dte.Debugger.CurrentMode -eq 1 } 30 'The debugger did not stop.'
    $vs.Dte.Debugger.Breakpoints | ForEach-Object { $_.Delete() }
    $context = (Invoke-Mcp $vs 'debugger_context').Text | ConvertFrom-Json
    Assert ($context.available -eq $false) ('debugger_context is still available: ' + ($context | ConvertTo-Json -Compress))
    'debugger_context reports unavailable after Stop Debugging.'
}

Add-Scenario 18 'DebugSnapshot : exception volontaire' -Ai {
    param($vs)
    if ($vs.Dte.Debugger.CurrentMode -ne 1) { $vs.Dte.Debugger.Stop($true) }
    Wait-Until { $vs.Dte.Debugger.CurrentMode -eq 1 } 30 'The debugger did not stop.'
    foreach ($breakpoint in @($vs.Dte.Debugger.Breakpoints)) { $breakpoint.Delete() }
    Set-DebugArguments $vs '--exception'
    try {
        $vs.Dte.Solution.SolutionBuild.StartupProjects = (Get-UniqueName 'DebugSnapshot')
        $vs.Dte.ItemOperations.OpenFile((Join-Path $vs.Workspace 'projects\DebugSnapshot\main.cpp')) | Out-Null
        $vs.Dte.Debugger.Go($false)
        Wait-Until { $vs.Dte.Debugger.CurrentMode -eq 2 } 90 'DebugSnapshot did not stop on the unhandled exception.'
        $analyze = T 'Analyze crash'
        Wait-Until { $null -ne (Find-Button $vs $analyze) } 20 'The crash analysis notification is not shown for the exception.'
        $mark = Get-LogMark
        Invoke-Element (Find-Button $vs $analyze)
        Wait-Log $mark 'Operation (completed|failed|cancelled): AnalyzeCurrentCrashAsync' 600
        Assert ((Read-LogFrom $mark) -match 'Operation completed: AnalyzeCurrentCrashAsync') 'The crash analysis failed.'
        $text = Get-ResultText $vs
        # The analysis may name std::runtime_error or only the thrown, unhandled exception.
        Assert ($text -match 'exception' -and $text -match 'runtime_error|throw|raiseException|--exception') ('The analysis does not describe the intentional exception: [' + $text.Substring(0, [Math]::Min(300, $text.Length)) + ']')
        'The unhandled std::runtime_error raised by --exception was analyzed.'
    } finally {
        if ($vs.Dte.Debugger.CurrentMode -ne 1) { $vs.Dte.Debugger.Stop($true) }
        Wait-Until { $vs.Dte.Debugger.CurrentMode -eq 1 } 30 'The debugger did not stop.'
        Set-DebugArguments $vs ''
    }
}

Add-Scenario 45 'Notifications de crash désactivées' {
    param($vs)
    if ($vs.Dte.Debugger.CurrentMode -ne 1) { $vs.Dte.Debugger.Stop($true) }
    Wait-Until { $vs.Dte.Debugger.CurrentMode -eq 1 } 30 'The debugger did not stop.'
    foreach ($breakpoint in @($vs.Dte.Debugger.Breakpoints)) { $breakpoint.Delete() }
    $previous = (Read-Preferences).CrashNotificationsEnabled
    Update-Preferences @{ CrashNotificationsEnabled = $false }
    try {
        $vs.Dte.Solution.SolutionBuild.StartupProjects = (Get-UniqueName 'DebugSnapshot')
        $vs.Dte.ItemOperations.OpenFile((Join-Path $vs.Workspace 'projects\DebugSnapshot\main.cpp')) | Out-Null
        $vs.Dte.Debugger.Go($false)
        Wait-Until { $vs.Dte.Debugger.CurrentMode -eq 2 } 90 'DebugSnapshot did not stop at __debugbreak.'
        Start-Sleep -Seconds 8
        Assert ($null -eq (Find-Button $vs (T 'Analyze crash'))) 'The crash notification appeared although it is disabled.'
    } finally {
        if ($vs.Dte.Debugger.CurrentMode -ne 1) { $vs.Dte.Debugger.Stop($true) }
        Wait-Until { $vs.Dte.Debugger.CurrentMode -eq 1 } 30 'The debugger did not stop.'
        Update-Preferences @{ CrashNotificationsEnabled = $(if ($null -eq $previous) { $true } else { [bool]$previous }) }
    }
    'No crash notification at __debugbreak while notifications are disabled.'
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

Add-Scenario 30 'Configuration MCP externe partagée' -Ai {
    param($vs)
    # A minimal stdio MCP server that logs every request it receives.
    $folder = Join-Path $vs.Workspace 'external-mcp'
    New-Item -ItemType Directory -Force $folder | Out-Null
    $server = Join-Path $folder 'fixture-server.ps1'
    $requests = Join-Path $folder 'requests.log'
    Set-Content -Path $server -Encoding UTF8 -Value @'
param([string]$Log)
while ($null -ne ($line = [Console]::In.ReadLine())) {
    Add-Content -Path $Log -Value $line
    $message = $line | ConvertFrom-Json
    if ($null -eq $message.id) { continue }
    $result = switch ($message.method) {
        'initialize' { @{ protocolVersion = $message.params.protocolVersion; capabilities = @{ tools = @{} }; serverInfo = @{ name = 'cpppilot_fixture'; version = '1.0.0' } } }
        'tools/list' { @{ tools = @(@{ name = 'fixture_marker'; description = 'Returns the CppPilot test marker.'; inputSchema = @{ type = 'object'; properties = @{} } }) } }
        'tools/call' { @{ content = @(@{ type = 'text'; text = 'CPPPILOT_EXTERNAL_MCP_OK' }) } }
        default { @{} }
    }
    [Console]::Out.WriteLine((@{ jsonrpc = '2.0'; id = $message.id; result = $result } | ConvertTo-Json -Depth 10 -Compress))
    [Console]::Out.Flush()
}
'@
    $configuration = Join-Path $folder 'mcp.json'
    $settings = @{ mcpServers = @{ cpppilot_fixture = @{ command = 'powershell.exe'; args = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $server, $requests) } } }
    [IO.File]::WriteAllText($configuration, ($settings | ConvertTo-Json -Depth 6), (New-Object Text.UTF8Encoding $false))
    $previous = (Read-Preferences).McpConfigurationPath
    Update-Preferences @{ McpConfigurationPath = $configuration }
    try {
        $mark = Get-LogMark
        Send-ChatMessage $vs -New 'Call the fixture_marker tool of the cpppilot_fixture MCP server once and reply with its exact text. Use no other tool.'
        $null = Wait-ChatEnd $vs $mark 'Allow once'
        $received = if (Test-Path $requests) { Get-Content $requests -Raw } else { '' }
        Assert ($received -match '"method"\s*:\s*"tools/list"') 'The AI CLI did not list the tools of the external MCP server.'
        $called = $received -match '"method"\s*:\s*"tools/call"'
        $answer = Get-ResultText $vs
        $excerpt = ($answer -replace '\s+', ' ').Trim()
        if ($excerpt.Length -gt 240) { $excerpt = $excerpt.Substring($excerpt.Length - 240) }
        # Both CLIs ask before calling an external tool; CppPilot shows that request and the run allows it.
        Assert $called ('The AI CLI listed the external tools but did not call fixture_marker. Answer: ' + $excerpt)
        Assert ($answer -match 'CPPPILOT_EXTERNAL_MCP_OK') ('The answer does not contain the external tool result. Answer: ' + $excerpt)
        'The AI CLI started the external server, asked for approval, called fixture_marker and returned its text.'
    } finally { Update-Preferences @{ McpConfigurationPath = [string]$previous } }
}

Add-Scenario 31 'Outils Visual Studio absents quand le serveur est désactivé' -Ai {
    param($vs)
    Set-IntegratedMcp $vs $false
    try {
        $mark = Get-LogMark
        Send-ChatMessage $vs -New ('If a tool named solution_info is available, call it and give the solution path. ' +
            'Otherwise answer exactly NO_VISUAL_STUDIO_TOOLS. Use no other tool.')
        $script:sawFiles = $false
        Wait-Until {
            if ((Get-McpFiles $vs).Count -gt 0) { $script:sawFiles = $true }
            (Read-LogFrom $mark) -match 'Operation (completed|failed|cancelled): SendChatMessageAsync'
        } 600 'The chat request did not finish.'
        Assert (-not $script:sawFiles) 'The disabled server published MCP connection files during the request.'
        Assert ((Read-LogFrom $mark) -notmatch 'Visual Studio MCP tool called') 'A Visual Studio MCP tool was called while the server was disabled.'
        'No Visual Studio tool was offered to the AI while the integrated server was disabled.'
    } finally {
        Set-IntegratedMcp $vs $true
        $vs.Mcp = $null
    }
}

Add-Scenario 46 'Historique du chat : sélection et suppression' -Ai {
    param($vs)
    Invoke-CppPilotCommand $vs 0x0108
    Wait-Until { $null -ne (Find-Id $vs 'ChatHistoryCombo') } 30 'AI Chat did not open.'
    $combo = Find-Id $vs 'ChatHistoryCombo'
    # The history loads after the chat opens.
    $script:historyItems = @()
    try { Wait-Until { $script:historyItems = @(Get-ComboItems $combo); Close-Combo $combo; $script:historyItems.Count -ge 2 } 15 'short history' } catch { }
    $items = $script:historyItems
    Assert ($items.Count -ge 2) ('Run the chat scenarios first: only ' + $items.Count + ' conversation(s) in the history.')
    $before = Get-ResultText $vs
    # The second most recent conversation was created by this run.
    $items = @(Get-ComboItems $combo)
    $items[1].GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select()
    Close-Combo $combo
    Wait-Until { (Get-ResultText $vs) -ne $before } 15 'Selecting another conversation did not show its transcript.'
    $count = $items.Count
    [CppPilot.ManualScenarios.VisualStudioAutomation]::InvokeLater((Find-Id $vs 'DeleteChatButton'))
    Confirm-MessageBox $vs
    Wait-Until { @(Get-ComboItems (Find-Id $vs 'ChatHistoryCombo')).Count -eq $count - 1 } 15 'The conversation was not deleted.'
    Close-Combo (Find-Id $vs 'ChatHistoryCombo')
    "Another conversation was opened from the history, then deleted ($count -> $($count - 1))."
}

Add-Scenario 38 'Revue des modifications courantes' -Ai {
    param($vs)
    Save-GitCommit $vs.Workspace 'Before the review scenarios'
    $file = Join-Path $vs.Workspace $reviewFile
    Close-Document $vs $file
    [IO.File]::WriteAllText($file, $reviewBug)
    $mark = Get-LogMark
    Invoke-CppPilotCommand $vs 0x0104
    $null = Wait-Operation $vs $mark 'ReviewCurrentChangesAsync' 900 'Deny'
    Assert ((Read-LogFrom $mark) -match 'Operation completed: ReviewCurrentChangesAsync') 'The review failed.'
    $text = Get-ResultText $vs
    $excerpt = ($text -replace '\s+', ' ').Trim(); if ($excerpt.Length -gt 400) { $excerpt = $excerpt.Substring(0, 400) }
    Assert ($text -match 'clean\.cpp') ('The review does not point to clean.cpp: ' + $excerpt)
    Assert ($null -ne (Find-Id $vs 'FixReviewFindingsButton')) ('The review found nothing to fix in the out-of-bounds loop: ' + $excerpt)
    'The out-of-bounds read in clean.cpp was reported, with a fix action.'
}

Add-Scenario 39 'Corriger les points de revue' -Ai {
    param($vs)
    $button = Find-Id $vs 'FixReviewFindingsButton'
    Assert ($null -ne $button) 'Run scenario 38 first: no review findings to fix.'
    # Committed first, so the AI change is isolated and can be undone.
    Save-GitCommit $vs.Workspace 'Introduce the review bug'
    $mark = Get-LogMark
    Invoke-Element $button
    $null = Wait-Operation $vs $mark 'FixReviewFindingsAsync' 900
    Assert ((Read-LogFrom $mark) -match 'Operation completed: FixReviewFindingsAsync') 'Fixing the review findings failed.'
    $source = Get-Content (Join-Path $vs.Workspace $reviewFile) -Raw
    Assert ($source -notmatch '<=\s*2') ('The out-of-bounds loop is still there: ' + $source)
    Assert ((Invoke-Git $vs.Workspace 'status', '--porcelain') -match 'clean\.cpp') 'clean.cpp was not changed.'
    Assert ($null -ne (Find-MoreAction $vs 'UndoAgentChangesButton')) 'Undo AI changes is not offered after the fix.'
    # Close the popup: an item found in a popup that closes later can no longer be clicked.
    Invoke-Element (Find-Id $vs 'MoreActionsButton')
    'The loop bound was fixed; Review and Undo AI changes are offered.'
}

Add-Scenario 41 "Annuler les modifications de l'agent" -Ai {
    param($vs)
    $button = Find-MoreAction $vs 'UndoAgentChangesButton'
    Assert ($null -ne $button -and $button.Current.IsEnabled) 'Run scenario 39 first: Undo AI changes is not offered.'
    $mark = Get-LogMark
    # WPF queues the click, so the message box does not block this call.
    Invoke-Element $button
    Confirm-MessageBox $vs
    $null = Wait-Operation $vs $mark 'UndoLatestAgentChangesAsync' 120 'Deny'
    # Git may check the file out with the user's line endings: compare the lines only.
    $committed = @(Invoke-Git $vs.Workspace 'show', ('HEAD:' + ($reviewFile -replace '\\', '/'))) -join "`n"
    $current = @(Get-Content (Join-Path $vs.Workspace $reviewFile)) -join "`n"
    Assert ($current -eq $committed) 'clean.cpp still differs from the commit before the AI fix.'
    'Undo restored clean.cpp to its state before the AI fix.'
}

Add-Scenario 42 'Revue du fichier courant' -Ai {
    param($vs)
    $file = Join-Path $vs.Workspace $reviewFile
    $vs.Dte.ItemOperations.OpenFile($file) | Out-Null
    try {
        $mark = Get-LogMark
        Invoke-CppPilotCommand $vs 0x0106
        $null = Wait-Operation $vs $mark 'ReviewEntireCurrentFileAsync' 900 'Deny'
        Assert ((Read-LogFrom $mark) -match 'Operation completed: ReviewEntireCurrentFileAsync') 'The file review failed.'
        Assert ($null -ne (Find-Id $vs 'FixReviewFindingsButton')) 'The file review did not report the committed out-of-bounds loop.'
    } finally { Close-Document $vs $file }
    'The whole clean.cpp was reviewed, including committed code: the out-of-bounds loop was reported.'
}

Add-Scenario 43 'Revue des modifications du fichier courant' -Ai {
    param($vs)
    $file = Join-Path $vs.Workspace $reviewFile
    Close-Document $vs $file
    Save-GitCommit $vs.Workspace 'Before the file changes review'
    [IO.File]::WriteAllText($file, ($reviewBug -replace 'return total;', 'return total / (left - right);'))
    $vs.Dte.ItemOperations.OpenFile($file) | Out-Null
    try {
        $mark = Get-LogMark
        Invoke-CppPilotCommand $vs 0x0107
        $null = Wait-Operation $vs $mark 'ReviewCurrentFileChangesAsync' 900 'Deny'
        Assert ((Read-LogFrom $mark) -match 'Operation completed: ReviewCurrentFileChangesAsync') 'The file changes review failed.'
        $text = Get-ResultText $vs
        Assert ($text -match '(?i)zero|left\s*-\s*right|division|divide|divis') ('The review does not mention the new division by zero: ' + $text.Substring(0, [Math]::Min(300, $text.Length)))
    } finally { Close-Document $vs $file }
    'The uncommitted division by zero in clean.cpp was reported.'
}

Add-Scenario 44 'Revue de branche' -Ai {
    param($vs)
    Invoke-Git $vs.Workspace 'checkout', '-q', '-b', 'feature/review' | Out-Null
    Save-GitCommit $vs.Workspace 'Divide the clean values'
    $mark = Get-LogMark
    Invoke-CppPilotCommand $vs 0x0105
    $null = Wait-Operation $vs $mark 'ReviewBranchChangesAsync' 900 'Deny'
    Assert ((Read-LogFrom $mark) -match 'Operation completed: ReviewBranchChangesAsync') 'The branch review failed.'
    Assert ((Get-ResultText $vs) -match 'clean\.cpp') 'The branch review does not point to clean.cpp.'
    'feature/review was reviewed against main; clean.cpp was reported.'
}

# The part of an element shown in the page, in screen pixels.
function Get-VisibleBox($element, $page) {
    $box = $element.Current.BoundingRectangle
    if ($null -ne $page) {
        $view = $page.Current.BoundingRectangle
        $box = New-Object Windows.Rect(
            [Math]::Max($box.Left, $view.Left), [Math]::Max($box.Top, $view.Top),
            [Math]::Max(0, [Math]::Min($box.Right, $view.Right) - [Math]::Max($box.Left, $view.Left)),
            [Math]::Max(0, [Math]::Min($box.Bottom, $view.Bottom) - [Math]::Max($box.Top, $view.Top)))
    }
    return $box
}
function Get-ResultLinks($document) {
    @($document.FindAll('Descendants', (New-Object Windows.Automation.PropertyCondition($A::ControlTypeProperty, [Windows.Automation.ControlType]::Hyperlink))))
}
function Test-InsideAny([double]$x, [double]$y, $boxes) {
    foreach ($box in $boxes) { if ($x -ge $box.Left - 6 -and $x -le $box.Right + 6 -and $y -ge $box.Top - 6 -and $y -le $box.Bottom + 6) { return $true } }
    return $false
}

# Moves, clicks, double-clicks, drags and right-clicks the real mouse all over the displayed
# result, then presses the arrow keys. To find the text under the mouse, the WPF of Visual
# Studio 18 can end the process with FailFast (TextParaClient.GetTextPositionFromDistance:
# "Line length is out of sync"), so CppPilot never asks for it: Visual Studio must stay up,
# the text gets no caret, selection or context menu, the pointer is an arrow over the text and
# a hand over the links, and clicking the link whose name matches $linkPattern opens $file.
function Test-ResultMouse($vs, [string]$linkPattern, [string]$file) {
    $automation = [CppPilot.ManualScenarios.VisualStudioAutomation]
    $document = Find-Id $vs 'ResultDocument'
    Assert ($null -ne $document -and -not $document.Current.IsOffscreen) 'No result is shown.'
    $links = Get-ResultLinks $document
    $link = $links | Where-Object { $_.Current.Name -match $linkPattern } | Select-Object -First 1
    Assert ($null -ne $link) ("The result has no link matching ${linkPattern}: " + (($links | ForEach-Object { $_.Current.Name }) -join ', '))
    $page = Find-Id $vs 'PageScrollViewer'
    $scroll = $null
    if ($null -ne $page) { [void]$page.TryGetCurrentPattern([Windows.Automation.ScrollPattern]::Pattern, [ref]$scroll) }
    Close-Document $vs $file
    $automation::BringToFront((Get-MainHandle $vs))
    Start-Sleep -Milliseconds 500

    # Every visible point of the result, at the top, middle and bottom of the page.
    $kinds = @{}
    $moves = 0
    foreach ($percent in 0, 50, 100) {
        if ($null -ne $scroll -and $scroll.Current.VerticallyScrollable) { $scroll.SetScrollPercent(-1, $percent); Start-Sleep -Milliseconds 400 }
        $box = Get-VisibleBox $document $page
        $linkBoxes = @(Get-ResultLinks $document | ForEach-Object { $_.Current.BoundingRectangle })
        for ($y = [int]$box.Top + 2; $y -lt $box.Bottom - 2; $y += 7) {
            for ($x = [int]$box.Left + 2; $x -lt $box.Right - 2; $x += 11) {
                $automation::MoveTo($x, $y)
                Start-Sleep -Milliseconds 2
                $moves++
                if ($moves % 40 -eq 0 -and -not (Test-InsideAny $x $y $linkBoxes)) {
                    Start-Sleep -Milliseconds 30
                    $kind = $automation::GetCursorKind()
                    $kinds[$kind] = 1 + [int]$kinds[$kind]
                }
            }
            Assert (-not $vs.Process.HasExited) "Visual Studio ended while the mouse moved over the result ($moves moves)."
        }
    }
    Assert (-not $kinds.ContainsKey('ibeam')) ('The pointer is a text cursor over the result: ' + (($kinds.GetEnumerator() | ForEach-Object { "$($_.Key)=$($_.Value)" }) -join ', '))

    # Clicks, double-clicks, drags and right-clicks on the text, away from the links.
    if ($null -ne $scroll -and $scroll.Current.VerticallyScrollable) { $scroll.SetScrollPercent(-1, 0); Start-Sleep -Milliseconds 400 }
    $box = Get-VisibleBox $document $page
    $linkBoxes = @(Get-ResultLinks $document | ForEach-Object { $_.Current.BoundingRectangle })
    $points = @(for ($i = 1; $i -le 8; $i++) {
        $x = [int]($box.Left + $box.Width * $i / 9); $y = [int]($box.Top + $box.Height * ((($i * 5) % 9) + 0.5) / 9.5)
        if (-not (Test-InsideAny $x $y $linkBoxes)) { [pscustomobject]@{ X = $x; Y = $y } }
    })
    Assert ($points.Count -ge 4) 'The result leaves no room to click beside its links.'
    $menuType = New-Object Windows.Automation.PropertyCondition($A::ControlTypeProperty, [Windows.Automation.ControlType]::Menu)
    for ($i = 0; $i -lt $points.Count; $i++) {
        $point = $points[$i]; $next = $points[($i + 1) % $points.Count]
        $automation::ClickAt($point.X, $point.Y, $point.X, $point.Y)
        $automation::DoubleClickAt($point.X, $point.Y)
        $automation::MouseButton($false, $true)
        foreach ($step in 1..6) { $automation::MoveTo([int]($point.X + ($next.X - $point.X) * $step / 6), [int]($point.Y + ($next.Y - $point.Y) * $step / 6)); Start-Sleep -Milliseconds 15 }
        $automation::MouseButton($false, $false)
        $automation::MoveTo($point.X, $point.Y)
        $automation::MouseButton($true, $true); $automation::MouseButton($true, $false)
        Start-Sleep -Milliseconds 400
        Assert (-not $vs.Process.HasExited) "Visual Studio ended after a click on the result at $($point.X),$($point.Y)."
        $menu = $A::RootElement.FindFirst('Children', (New-Object Windows.Automation.AndCondition(
            (New-Object Windows.Automation.PropertyCondition($A::ProcessIdProperty, $vs.Process.Id)), $menuType)))
        if ($null -ne $menu) { [Windows.Forms.SendKeys]::SendWait('{ESC}') }
        Assert ($null -eq $menu) 'A right-click on the result opened a context menu.'
    }
    [Windows.Forms.SendKeys]::SendWait('{DOWN}{DOWN}{UP}+{DOWN}+{END}')
    Start-Sleep -Milliseconds 500
    Assert (-not $vs.Process.HasExited) 'Visual Studio ended after the arrow keys.'
    $selection = @($document.GetCurrentPattern([Windows.Automation.TextPattern]::Pattern).GetSelection() | ForEach-Object { $_.GetText(-1) }) -join ''
    Assert ($selection.Length -eq 0) ('Clicks selected text in the result: ' + $selection)
    $focused = $A::FocusedElement
    Assert ($null -eq $focused -or $focused.Current.AutomationId -ne 'ResultDocument') 'The result took the keyboard focus.'

    # The link keeps the hand pointer and opens its file.
    $document.GetCurrentPattern([Windows.Automation.TextPattern]::Pattern).RangeFromChild($link).ScrollIntoView($true)
    Start-Sleep -Milliseconds 400
    $target = $link.Current.BoundingRectangle
    $x = [int]($target.Left + $target.Width / 2); $y = [int]($target.Top + $target.Height / 2)
    $automation::MoveTo($x - 1, $y); $automation::MoveTo($x, $y)
    Start-Sleep -Milliseconds 200
    $overLink = $automation::GetCursorKind()
    Assert ($overLink -eq 'hand') "The pointer over the link $($link.Current.Name) is '$overLink', not a hand."
    $automation::ClickAt($x, $y, $x, $y)
    try {
        Wait-Until { $null -ne $vs.Dte.ActiveDocument -and $vs.Dte.ActiveDocument.FullName -eq $file } 15 'not opened'
    } catch {
        # A file the AI named in a way CppPilot cannot find is reported in the status bar.
        $status = try { $vs.Dte.StatusBar.Text } catch { '' }
        $active = try { $vs.Dte.ActiveDocument.FullName } catch { '' }
        throw "Clicking the link $($link.Current.Name) (help: $($link.Current.HelpText)) did not open $file; active document: '$active'; status bar: '$status'."
    }
    $vs.Dte.Documents.CloseAll(2)
    return "$moves pointer moves (" + (($kinds.GetEnumerator() | Sort-Object Key | ForEach-Object { "$($_.Key) $($_.Value)" }) -join ', ') +
        "), $($points.Count) clicks, double-clicks, drags and right-clicks, arrow keys: Visual Studio stayed up, no selection, no menu; the link opened $(Split-Path -Leaf $file)."
}

Add-Scenario 112 'Revue : survol, clics et sélection sur le résultat' -Ai {
    param($vs)
    $file = Join-Path $vs.Workspace 'projects\CleanLibrary\clean.cpp'
    $original = [IO.File]::ReadAllBytes($file)
    $previous = (Invoke-Git $vs.Workspace 'rev-parse', '--abbrev-ref', 'HEAD' | Select-Object -Last 1).ToString().Trim()
    Close-Document $vs $file
    Invoke-Git $vs.Workspace 'checkout', '-q', '-B', 'feature/result-mouse' | Out-Null
    try {
        # An off-by-one read past the end of the array: the review reports clean.cpp.
        Add-Content -Path $file -Encoding UTF8 -Value @'

int SumFirstValues(const int* values, int count)
{
    int sum = 0;
    for (int index = 0; index <= count; ++index)
        sum += values[index];
    return sum;
}
'@
        Invoke-Git $vs.Workspace 'add', '--', $file | Out-Null
        Invoke-Git $vs.Workspace 'commit', '-q', '-m', 'Sum the first values' | Out-Null
        $mark = Get-LogMark
        Invoke-CppPilotCommand $vs 0x0105
        $null = Wait-Operation $vs $mark 'ReviewBranchChangesAsync' 900 'Deny'
        Assert ((Read-LogFrom $mark) -match 'Operation completed: ReviewBranchChangesAsync') 'The branch review failed.'
        Test-ResultMouse $vs 'clean\.cpp' $file
    } finally {
        Close-Document $vs $file
        Invoke-Git $vs.Workspace 'checkout', '-q', '-f', $previous | Out-Null
        [IO.File]::WriteAllBytes($file, $original)
    }
}

Add-Scenario 113 'Chat : survol, clics et sélection sur une réponse' -Ai {
    param($vs)
    $unavailable = Test-ChatUnavailable
    if ($null -ne $unavailable) { return $unavailable }
    $file = Join-Path $vs.Workspace 'projects\CleanLibrary\clean.cpp'
    $target = '/' + ($file -replace '\\', '/') + ':3'
    $narrow = [char]0x202F
    $mark = Get-LogMark
    # Text that WPF lays out in many ways: French spaces, emoji, a long path without spaces,
    # inline code, a table and a code block.
    Send-ChatMessage $vs -New ("Reply with exactly the following Markdown and nothing else, keeping its links, table and code block. Do not use any tool.`n`n" +
        "Fuite mémoire${narrow}: le tampon de [clean.cpp]($target) n’est jamais libéré${narrow}; voir [le site](https://cpppilot.com) 🚀👍🏽.`n`n" +
        "Chemin : D:\Sources\" + ('TresLongDossierSansEspace' * 6) + "\clean.cpp, ``std::vector<int>::size_type`` et ``delete[]``.`n`n" +
        "| Fichier | Ligne | Problème |`n|---|---|---|`n| clean.cpp | 3 | lecture après la fin du tableau |`n`n" +
        "``````cpp`nfor (int index = 0; index <= count; ++index)`n    sum += values[index];`n``````")
    $null = Wait-ChatEnd $vs $mark
    Test-ResultMouse $vs '^clean\.cpp' $file
}

# ---------------------------------------------------------------- Marketplace screenshots
# ---------------------------------------------------------------- color theme
# Visual Studio 2026 reads its theme from the settings.json of the experimental instance at
# startup; Visual Studio 2019 only changes it in Tools > Options.
$themeSettingsPath = Join-Path $experimentalFolder 'settings.json'
$script:themeSettingsBackup = $null
function Set-ThemeSettingsFile([string]$theme) {
    $script:themeSettingsBackup = if (Test-Path $themeSettingsPath) { [IO.File]::ReadAllBytes($themeSettingsPath) } else { $null }
    $text = if (Test-Path $themeSettingsPath) { [IO.File]::ReadAllText($themeSettingsPath) } else { "{`r`n}" }
    $text = $text -replace '(?m)^\s*"environment\.visualExperience\.colorTheme"\s*:\s*"[^"]*",?\r?\n', ''
    $brace = $text.IndexOf('{')
    $separator = if ($text.Substring($brace + 1).Trim().StartsWith('}')) { '' } else { ',' }
    $text = $text.Substring(0, $brace + 1) + "`r`n  ""environment.visualExperience.colorTheme"": ""$($theme.ToLowerInvariant())""$separator" + $text.Substring($brace + 1)
    [IO.File]::WriteAllText($themeSettingsPath, $text, (New-Object Text.UTF8Encoding $false))
}
function Restore-ThemeSettingsFile {
    if ($null -ne $script:themeSettingsBackup) { [IO.File]::WriteAllBytes($themeSettingsPath, $script:themeSettingsBackup) }
}
function New-NameCondition([string[]]$names) {
    $conditions = @($names | ForEach-Object { New-Object Windows.Automation.PropertyCondition($A::NameProperty, $_) })
    if ($conditions.Count -eq 1) { return $conditions[0] }
    return New-Object Windows.Automation.OrCondition([Windows.Automation.Condition[]]$conditions)
}
# Picks a theme in Tools > Options > Environment > General and returns the one it replaced.
function Set-OptionsTheme($vs, [string]$theme) {
    # Any other name, such as Blue or a theme restored at the end, is looked up as is.
    $names = @{ Light = @('Light', 'Clair'); Dark = @('Dark', 'Sombre', 'Foncé'); Blue = @('Blue', 'Bleu') }[$theme]
    if ($null -eq $names) { $names = @($theme) }
    $menu = (Get-Window $vs).FindFirst('Descendants', (New-Object Windows.Automation.AndCondition(
        (New-Object Windows.Automation.PropertyCondition($A::ControlTypeProperty, [Windows.Automation.ControlType]::MenuItem)),
        (New-NameCondition @('Tools', 'Outils')))))
    Assert ($null -ne $menu) 'The Tools menu was not found.'
    $menu.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
    Start-Sleep -Milliseconds 800
    $item = $menu.FindFirst('Descendants', (New-NameCondition @('Options...', 'Options')))
    Assert ($null -ne $item) 'Tools > Options was not found.'
    [CppPilot.ManualScenarios.VisualStudioAutomation]::InvokeLater($item)
    $script:optionsDialog = $null
    Wait-Until { $script:optionsDialog = Get-DialogWindows $vs | Where-Object { $_.Current.Name -eq 'Options' } | Select-Object -First 1; $null -ne $script:optionsDialog } 30 'The Options dialog did not open.'
    $script:themeCombo = $null
    Wait-Until {
        $script:themeCombo = @($script:optionsDialog.FindAll('Descendants', (New-Object Windows.Automation.PropertyCondition($A::ControlTypeProperty, [Windows.Automation.ControlType]::ComboBox))) |
            Where-Object { $_.Current.Name -match 'th[eè]me' }) | Select-Object -First 1
        $null -ne $script:themeCombo
    } 20 'The Color Theme list was not found in Options.'
    $combo = $script:themeCombo
    $previous = ''
    try { $previous = [string]$combo.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).Current.Value } catch { }
    if (-not $previous) { try { $previous = @($combo.GetCurrentPattern([Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection())[0].Current.Name } catch { } }
    $combo.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
    Start-Sleep -Milliseconds 500
    $items = @($combo.FindAll('Descendants', (New-Object Windows.Automation.PropertyCondition($A::ControlTypeProperty, [Windows.Automation.ControlType]::ListItem))))
    $choice = $items | Where-Object { $names -contains $_.Current.Name } | Select-Object -First 1
    Assert ($null -ne $choice) ("The theme $theme is not offered: " + (($items | ForEach-Object { $_.Current.Name }) -join ', '))
    $choice.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select()
    try { $combo.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse() } catch { }
    # OK is a Win32 button in Visual Studio 2019, out of reach of UI Automation.
    $ok = $script:optionsDialog.FindFirst('Descendants', (New-Object Windows.Automation.AndCondition(
        (New-Object Windows.Automation.PropertyCondition($A::ControlTypeProperty, [Windows.Automation.ControlType]::Button)),
        (New-NameCondition @('OK')))))
    if ($null -ne $ok) { Invoke-Element $ok }
    elseif (-not [CppPilot.ManualScenarios.VisualStudioAutomation]::ClickButtonByText($vs.Process.Id, [string[]]@('OK'))) {
        Assert ([CppPilot.ManualScenarios.VisualStudioAutomation]::ClickDialogButton($vs.Process.Id, 1)) 'The OK button of Options was not found.'
    }
    Wait-Until { $null -eq (Get-DialogWindows $vs | Where-Object { $_.Current.Name -eq 'Options' } | Select-Object -First 1) } 30 'The Options dialog did not close.'
    Start-Sleep -Seconds 2
    return $previous
}

# Process.MainWindowHandle can be a floating CppPilot window: the main window carries the
# Visual Studio title. Floating CppPilot windows are named "CppPilot ..." or, translated,
# "Chat CppPilot".
function Get-MainHandle($vs) {
    $vs.Process.Refresh()
    foreach ($window in $A::RootElement.FindAll('Children', (New-Object Windows.Automation.PropertyCondition($A::ProcessIdProperty, $vs.Process.Id)))) {
        try { if ($window.Current.Name -like '*Visual Studio*') { return [IntPtr]$window.Current.NativeWindowHandle } } catch { }
    }
    return $vs.Process.MainWindowHandle
}
function Get-FloatingCppPilotWindow($vs) {
    $main = Get-MainHandle $vs
    $candidates = @($A::RootElement.FindAll('Children', (New-Object Windows.Automation.PropertyCondition($A::ProcessIdProperty, $vs.Process.Id)))) + @(Get-DialogWindows $vs)
    return $candidates | Where-Object {
        try { $_.Current.Name -match 'CppPilot' -and $_.Current.Name -notmatch '^CppPilot:' -and [IntPtr]$_.Current.NativeWindowHandle -ne $main } catch { $false }
    } | Select-Object -First 1
}

# Run with -Screenshots <folder>: each scenario below leaves Visual Studio on a real CppPilot
# result, then saves the window. The window has the same size in every image.
# $hidden: an element whose rows, with $hiddenMargin pixels around them, are left out of the
# image, such as a block with a local path.
function Save-Screenshot($vs, [string]$name, $dialog = $null, $hidden = $null, [int]$hiddenMargin = 4) {
    $vs.Process.Refresh()
    $handle = if ($null -ne $dialog) { [IntPtr]$dialog.Current.NativeWindowHandle } else { Get-MainHandle $vs }
    if ($null -eq $dialog) {
        [CppPilot.ManualScenarios.VisualStudioAutomation]::PrepareWindow($handle, $ScreenshotWidth, $ScreenshotHeight)
        Set-CppPilotWindowPlacement $vs
    } else {
        [CppPilot.ManualScenarios.VisualStudioAutomation]::BringToFront($handle)
    }
    # Let Visual Studio lay out and repaint after the resize.
    Start-Sleep -Seconds 2
    $path = Join-Path $Screenshots $name
    if ($null -ne $hidden) {
        $band = $hidden.Current.BoundingRectangle
        [CppPilot.ManualScenarios.VisualStudioAutomation]::CaptureWindowWithoutBand($handle, $path, [int]$band.Top - $hiddenMargin, [int]$band.Bottom + $hiddenMargin)
    } else {
        [CppPilot.ManualScenarios.VisualStudioAutomation]::CaptureWindow($handle, $path)
    }
    if ($null -eq $dialog) { Remove-FloatingWindowBand $vs $handle $path }
    return $path
}
# Visual Studio 2026 draws a light band over a floating window in a dark theme, except while
# it debugs: the saved image shows the window without it.
function Remove-FloatingWindowBand($vs, [IntPtr]$main, [string]$path) {
    $floating = Get-FloatingCppPilotWindow $vs
    if ($null -eq $floating) { return }
    $origin = [Windows.Automation.AutomationElement]::FromHandle($main).Current.BoundingRectangle
    $box = $floating.Current.BoundingRectangle
    $rows = [CppPilot.ManualScenarios.VisualStudioAutomation]::RemoveLightTopBand($path,
        [int]($box.Left - $origin.Left) - 8, [int]($box.Right - $origin.Left) + 8, [int]($box.Top - $origin.Top))
    if ($rows -gt 0) { Write-Host "    Light band of $rows row(s) removed above the CppPilot window." }
}
# The CppPilot window floats over the right part of Visual Studio, beside the code it talks
# about. Docked, Visual Studio would give it a thin strip at the bottom.
function Set-CppPilotWindowPlacement($vs) {
    $button = Find-Id $vs 'MoreActionsButton'
    if ($null -eq $button) { return }
    # Focusing the button scrolls the page to it: keep the position the result was shown at.
    $page = Find-Id $vs 'PageScrollViewer'
    $scroll = $null
    if ($null -ne $page) { [void]$page.TryGetCurrentPattern([Windows.Automation.ScrollPattern]::Pattern, [ref]$scroll) }
    $offset = if ($null -ne $scroll) { $scroll.Current.VerticalScrollPercent } else { -1 }
    try {
        $button.SetFocus()
        Start-Sleep -Milliseconds 300
        # A no-op when it already floats; otherwise Visual Studio remembers it docked.
        try { $vs.Dte.ExecuteCommand('Window.Float') } catch { }
        Start-Sleep -Milliseconds 500
        $vs.Process.Refresh()
        $main = [Windows.Automation.AutomationElement]::FromHandle((Get-MainHandle $vs)).Current.BoundingRectangle
        $floating = Get-FloatingCppPilotWindow $vs
        if ($null -eq $floating) { return }
        $left = [int]($main.Left + $main.Width * 0.42)
        $top = [int]($main.Top + 70)
        [CppPilot.ManualScenarios.VisualStudioAutomation]::PlaceWindow([IntPtr]$floating.Current.NativeWindowHandle,
            $left, $top, [int]($main.Right - $left - 12), [int]($main.Bottom - $top - 34))
        # Inactive, the floating window shows a light band instead of its top border: a click
        # on an empty part of its title bar activates it, then the pointer rests on the empty
        # title bar of Visual Studio, where it shows no tooltip.
        [CppPilot.ManualScenarios.VisualStudioAutomation]::ClickAt($left + 400, $top + 19,
            [int]($main.Left + $main.Width * 0.7), [int]($main.Top + 15))
        Start-Sleep -Milliseconds 500
        # Move the focus off the button, whose tooltip would show in the image.
        $document = Find-Id $vs 'ResultDocument'
        if ($null -ne $document) { try { $document.SetFocus() } catch { } }
        if ($null -ne $scroll -and $offset -ge 0) { $scroll.SetScrollPercent(-1, $offset); Start-Sleep -Milliseconds 300 }
    } catch { Write-Host ('    The CppPilot window could not be placed: ' + $_.Exception.Message) }
}
# Visual Studio's exception bubble covers the code in the debugger: click its Close button.
function Close-ExceptionHelper($vs) {
    $window = Get-Window $vs
    $title = $window.FindFirst('Descendants', (New-Object Windows.Automation.PropertyCondition($A::NameProperty, 'Exception Unhandled')))
    for ($container = $title; $null -ne $container; $container = [Windows.Automation.TreeWalker]::ControlViewWalker.GetParent($container)) {
        $close = $container.FindFirst('Descendants', (New-Object Windows.Automation.AndCondition(
            (New-Object Windows.Automation.PropertyCondition($A::ControlTypeProperty, [Windows.Automation.ControlType]::Button)),
            (New-Object Windows.Automation.PropertyCondition($A::NameProperty, 'Close')))))
        if ($null -ne $close) { Invoke-Element $close; Start-Sleep -Milliseconds 500; return }
    }
    $vs.Process.Refresh()
    [CppPilot.ManualScenarios.VisualStudioAutomation]::BringToFront($vs.Process.MainWindowHandle)
    $vs.Dte.ActiveDocument.Activate()
    [Windows.Forms.SendKeys]::SendWait('{ESC}')
}
function Show-ScreenshotWindow($vs) {
    [CppPilot.ManualScenarios.VisualStudioAutomation]::PrepareWindow((Get-MainHandle $vs), $ScreenshotWidth, $ScreenshotHeight)
}

# UI review images (108-109), named after the Visual Studio version and theme, such as
# ui-home-2026-dark.png, plus the CppPilot window alone at a narrow width (-narrow).
function Get-ReviewSuffix { $theme = if ($Theme) { $Theme.ToLowerInvariant() } else { 'default' }; return "$VisualStudio-$theme" }
function Save-NarrowScreenshot($vs, [string]$name, [int]$width = 380) {
    $floating = Get-FloatingCppPilotWindow $vs
    if ($null -eq $floating) {
        # Docked: float it from one of its own controls.
        $inside = @('MoreActionsButton', 'HomeAgentCliSettingsButton', 'ChatInput' | ForEach-Object { Find-Id $vs $_ } | Where-Object { $_ })[0]
        if ($null -ne $inside) { try { $inside.SetFocus(); Start-Sleep -Milliseconds 300; $vs.Dte.ExecuteCommand('Window.Float') } catch { } }
        Start-Sleep -Seconds 1
        $floating = Get-FloatingCppPilotWindow $vs
    }
    Assert ($null -ne $floating) 'The CppPilot window does not float: no narrow image.'
    $main = [Windows.Automation.AutomationElement]::FromHandle((Get-MainHandle $vs)).Current.BoundingRectangle
    $handle = [IntPtr]$floating.Current.NativeWindowHandle
    [CppPilot.ManualScenarios.VisualStudioAutomation]::PlaceWindow($handle, [int]($main.Right - $width - 12), [int]($main.Top + 70), $width, [int]($main.Height - 104))
    Start-Sleep -Seconds 2
    $path = Join-Path $Screenshots $name
    [CppPilot.ManualScenarios.VisualStudioAutomation]::CaptureWindow($handle, $path)
    return $path
}

Add-Scenario 108 'Capture : accueil (revue de l''interface)' -Screenshot {
    param($vs)
    Show-ScreenshotWindow $vs
    Invoke-CppPilotCommand $vs 0x010A
    $signedIn = [regex]::Escape((T 'Signed in')) + '|' + [regex]::Escape((T 'Claude CLI ready'))
    Wait-Until { $status = Find-Id $vs 'HomeAgentCliStatusText'; $null -ne $status -and $status.Current.Name -match $signedIn } 60 'Home does not show a ready AI CLI.'
    $suffix = Get-ReviewSuffix
    $wide = Save-Screenshot $vs "ui-home-$suffix.png"
    $narrow = Save-NarrowScreenshot $vs "ui-home-$suffix-narrow.png"
    "Home captured: $wide, $narrow"
}

Add-Scenario 109 'Capture : cartes d''activité du chat (revue de l''interface)' -Screenshot {
    param($vs)
    Show-ScreenshotWindow $vs
    $mark = Get-LogMark
    Send-ChatMessage $vs -New ('Read the file projects\BrokenBuild\scale.cpp (with a shell command such as Get-Content, or your file reading tool), ' +
        'then search the folder projects\BrokenBuild for the word count, and reply in two sentences about what ScaleCount does. Do not modify any file and do not build.')
    $null = Wait-ChatEnd $vs $mark 'Allow until this request ends'
    $cards = Get-ActivityCards $vs
    Assert ($cards.Count -gt 0) 'The chat shows no activity card.'
    # One card open, the others closed: both looks in one image.
    $cards[0].GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
    Start-Sleep -Seconds 1
    $suffix = Get-ReviewSuffix
    $wide = Save-Screenshot $vs "ui-chat-$suffix.png"
    $narrow = Save-NarrowScreenshot $vs "ui-chat-$suffix-narrow.png"
    "Chat with $($cards.Count) activity card(s) captured: $wide, $narrow"
}

Add-Scenario 101 'Capture : accueil CppPilot' -Screenshot {
    param($vs)
    Show-ScreenshotWindow $vs
    Invoke-CppPilotCommand $vs 0x010A
    $signedIn = [regex]::Escape((T 'Signed in')) + '|' + [regex]::Escape((T 'Claude CLI ready'))
    Wait-Until { $status = Find-Id $vs 'HomeAgentCliStatusText'; $null -ne $status -and $status.Current.Name -match $signedIn } 60 'Home does not show a ready AI CLI.'
    Save-Screenshot $vs '01-home.png'
}

Add-Scenario 102 'Capture : erreurs de build expliquées' -Screenshot {
    param($vs)
    Show-ScreenshotWindow $vs
    Set-Configuration $vs 'Debug' 'x64'
    Restore-Fixture $vs 'BrokenBuild' 'scale.cpp', 'combine.cpp'
    Invoke-ProjectBuild $vs 'BrokenBuild'
    $file = Join-Path $vs.Workspace 'projects\BrokenBuild\scale.cpp'
    $vs.Dte.ItemOperations.OpenFile($file) | Out-Null
    try {
        $mark = Get-LogMark
        Invoke-CppPilotCommand $vs 0x0101
        $null = Wait-Operation $vs $mark 'CheckLastBuildAsync' 600 'Deny'
        Assert ((Read-LogFrom $mark) -match 'Operation completed: CheckLastBuildAsync') 'The build check failed.'
        Save-Screenshot $vs '02-build-errors.png'
    } finally { Close-Document $vs $file }
}

Add-Scenario 103 'Capture : revue avant commit' -Screenshot {
    param($vs)
    Show-ScreenshotWindow $vs
    Save-GitCommit $vs.Workspace 'Before the review screenshot'
    $file = Join-Path $vs.Workspace $reviewFile
    Close-Document $vs $file
    [IO.File]::WriteAllText($file, $reviewBug)
    try {
        $vs.Dte.ItemOperations.OpenFile($file) | Out-Null
        $mark = Get-LogMark
        Invoke-CppPilotCommand $vs 0x0104
        $null = Wait-Operation $vs $mark 'ReviewCurrentChangesAsync' 900 'Deny'
        Assert ((Read-LogFrom $mark) -match 'Operation completed: ReviewCurrentChangesAsync') 'The review failed.'
        Save-Screenshot $vs '03-review.png'
    } finally {
        Close-Document $vs $file
        Invoke-Git $vs.Workspace 'checkout', '--', ($reviewFile -replace '\\', '/') | Out-Null
    }
}

Add-Scenario 104 'Capture : explication dans le chat' -Screenshot {
    param($vs)
    Show-ScreenshotWindow $vs
    $file = Join-Path $vs.Workspace $reviewFile
    $vs.Dte.ItemOperations.OpenFile($file) | Out-Null
    try {
        $selection = $vs.Dte.ActiveDocument.Selection
        $selection.MoveToLineAndOffset(2, 1)
        $selection.MoveToLineAndOffset(5, 2, $true)
        $mark = Get-LogMark
        Invoke-CppPilotCommand $vs 0x010C
        $null = Wait-Operation $vs $mark 'SendChatMessageAsync' 600 'Deny'
        Assert ((Read-LogFrom $mark) -match 'Operation completed: SendChatMessageAsync') 'The explanation failed.'
        Save-Screenshot $vs '04-chat.png'
    } finally { Close-Document $vs $file }
}

Add-Scenario 105 'Capture : analyse de dump' -Screenshot {
    param($vs)
    Show-ScreenshotWindow $vs
    if ($vs.Dte.Debugger.CurrentMode -ne 1) { $vs.Dte.Debugger.Stop($true) }
    $crash = New-CrashDump $vs
    $mark = Get-LogMark
    Invoke-CrashDumpCommand $vs "$($crash.Dump)|$($crash.Symbols)"
    try {
        $null = Wait-Operation $vs $mark 'AnalyzeCrashDumpAsync' 600 'Deny'
        Assert ((Read-LogFrom $mark) -match 'Operation completed: AnalyzeCrashDumpAsync') 'The dump analysis failed.'
        Close-ExceptionHelper $vs
        Save-Screenshot $vs '05-crash-analysis.png'
    } finally {
        if ($vs.Dte.Debugger.CurrentMode -ne 1) { $vs.Dte.Debugger.Stop($true) }
        Wait-Until { $vs.Dte.Debugger.CurrentMode -eq 1 } 30 'The debugger did not stop.'
    }
}

Add-Scenario 106 'Capture : analyse de solution' -Screenshot {
    param($vs)
    Show-ScreenshotWindow $vs
    $null = Open-ProjectAnalysisSolution $vs
    try {
        $mark = Get-LogMark
        Invoke-CppPilotCommand $vs 0x010E
        $null = Wait-Operation $vs $mark 'AnalyzeSolutionAsync' 900 'Deny'
        Assert ((Read-LogFrom $mark) -match 'Operation completed: AnalyzeSolutionAsync') 'The solution analysis failed.'
        Save-Screenshot $vs '06-project-analysis.png'
    } finally { Close-ProjectAnalysisSolution $vs }
}

Add-Scenario 107 'Capture : réglages du CLI IA' -Screenshot {
    param($vs)
    Show-ScreenshotWindow $vs
    $dialog = Open-AgentSettings $vs
    try {
        # Left out of the image, with the space above each: the CLI block, whose local path
        # names the Windows user, and the CppPilot Cloud row, which shows the account e-mail.
        $status = Find-InDialog $dialog 'StatusText'
        $frame = [Windows.Automation.TreeWalker]::RawViewWalker.GetParent($status)
        if ($null -eq $frame -or $frame.Current.BoundingRectangle.Height -gt 4 * $status.Current.BoundingRectangle.Height) { $frame = $status }
        # Its card, out of reach of UI Automation, adds 16 pixels of padding and a border.
        $cardPadding = if ($frame -eq $status) { 17 } else { 0 }
        $cloudTitle = $dialog.FindFirst('Descendants', (New-Object Windows.Automation.PropertyCondition($A::NameProperty, (T 'CppPilot Cloud (preview)'))))
        $cloudButton = Find-InDialog $dialog 'CloudButton'
        Assert ($null -ne $cloudTitle -and $null -ne $cloudButton) 'The CppPilot Cloud row of the settings was not found.'
        $handle = [IntPtr]$dialog.Current.NativeWindowHandle
        $box = $dialog.Current.BoundingRectangle
        $main = [Windows.Automation.AutomationElement]::FromHandle((Get-MainHandle $vs)).Current.BoundingRectangle
        # Only a floating window: on Visual Studio itself, the click would open a menu.
        if ($handle -ne (Get-MainHandle $vs)) {
            [CppPilot.ManualScenarios.VisualStudioAutomation]::ClickAt([int]$box.Left + 400, [int]$box.Top + 19,
                [int]($main.Left + $main.Width * 0.7), [int]($main.Top + 15))
        } else { [CppPilot.ManualScenarios.VisualStudioAutomation]::BringToFront($handle) }
        Start-Sleep -Seconds 2
        $statusBox = $frame.Current.BoundingRectangle
        $cloudTop = $cloudTitle.Current.BoundingRectangle.Top
        $cloudBottom = [Math]::Max($cloudButton.Current.BoundingRectangle.Bottom, (Find-InDialog $dialog 'CloudAccountText').Current.BoundingRectangle.Bottom)
        Write-Host ("    Window $($dialog.Current.BoundingRectangle); CLI block $statusBox; Cloud rows $cloudTop-$cloudBottom")
        Assert (-not $frame.Current.IsOffscreen -and $statusBox.Top -gt $dialog.Current.BoundingRectangle.Top) 'The settings do not start at their top.'
        $path = Join-Path $Screenshots '07-settings.png'
        [CppPilot.ManualScenarios.VisualStudioAutomation]::CaptureWindowWithoutBands($handle, $path,
            [int[]]@(([int]$statusBox.Top - $cardPadding - 16), ([int]$statusBox.Bottom + $cardPadding), ([int]$cloudTop - 16), ([int]$cloudBottom + 1)))
        $path
    } finally { Close-AgentSettings $vs }
}

# Needs a local CppPilot Cloud (server/README.md) whose free plan is used up: the account of
# the preferences must point to http://127.0.0.1:5080/v1. Answers No to the upgrade offer.
Add-Scenario 108 'CppPilot Cloud : quota gratuit épuisé' -Ai {
    param($vs)
    $preferences = Read-Preferences
    if (-not $preferences.CloudEnabled -or [string]$preferences.CloudEndpoint -notmatch '^http://127\.0\.0\.1:') {
        return [pscustomobject]@{ Status = 'Non testé'; Detail = 'Nécessite CppPilot Cloud local (127.0.0.1) avec un quota gratuit épuisé.' }
    }
    Invoke-ProjectBuild $vs 'BrokenBuild'
    $mark = Get-LogMark
    Invoke-CppPilotCommand $vs 0x010B
    Wait-Log $mark 'Operation completed: OpenErrorFixPickerAsync' 60
    $card = @(Get-Cards $vs | Where-Object { $_.Heading -match '^C2065' })[0]
    Assert ($null -ne $card) 'No C2065 card to fix.'
    $mark = Get-LogMark
    $started = Get-Date
    Invoke-Element $card.FixButton
    # The upgrade offer: No (IDNO is control 7), so that no browser opens.
    $script:offerSeconds = $null
    Wait-Until {
        if ([CppPilot.ManualScenarios.VisualStudioAutomation]::ClickDialogButton($vs.Process.Id, 7)) { $script:offerSeconds = ((Get-Date) - $started).TotalSeconds; return $true }
        foreach ($window in (Get-DialogWindows $vs)) {
            $no = $null
            $names = @(New-Object Windows.Automation.PropertyCondition($A::AutomationIdProperty, '7'))
            foreach ($name in 'No', '&No', 'Non', '&Non') { $names += New-Object Windows.Automation.PropertyCondition($A::NameProperty, $name) }
            $names = [Windows.Automation.Condition[]]$names
            $both = [Windows.Automation.Condition[]]@(
                (New-Object Windows.Automation.PropertyCondition($A::ControlTypeProperty, [Windows.Automation.ControlType]::Button)),
                (New-Object Windows.Automation.OrCondition(, $names)))
            try { $no = $window.FindFirst('Descendants', (New-Object Windows.Automation.AndCondition(, $both))) } catch { }
            if ($null -ne $no) { Invoke-Element $no; $script:offerSeconds = ((Get-Date) - $started).TotalSeconds; return $true }
        }
        $false
    } 180 'The upgrade to Pro was not offered.'
    $null = Wait-Operation $vs $mark 'FixSelectedDiagnosticAsync' 120 'Deny'
    $log = Read-LogFrom $mark
    Assert ($log -match 'Operation failed: FixSelectedDiagnosticAsync') 'The fix did not fail although the allowance is used up.'
    $expected = (T 'Your free CppPilot Cloud allowance is used up for this month. Upgrade to Pro to continue, or wait until {0}.') -replace '\{0\}.*$', ''
    Wait-Until { (Get-WindowText $vs).Contains($expected) } 30 ('The tool window does not explain the used-up allowance: ' + $expected)
    $text = Get-WindowText $vs
    Assert ($text -notmatch '402|Payment Required') 'The tool window still shows the raw 402 error.'
    $seconds = [Math]::Round(((Get-Date) - $started).TotalSeconds)
    "Used-up free allowance explained after $seconds s (offer after $([Math]::Round($script:offerSeconds)) s), upgrade offered and declined, no raw 402."
}

# ---------------------------------------------------------------- CppPilot Cloud
# These scenarios never click Sign out, which would sign the installation out of the service.
function Test-Shown($element) {
    try { return $null -ne $element -and -not $element.Current.IsOffscreen } catch { return $false }
}
function Open-CloudPageFromHome($vs) {
    Invoke-CppPilotCommand $vs 0x010A
    # Home checks for an installed CLI after it opens; the button shows when it finds one.
    Wait-Until { Test-Shown (Find-Id $vs 'HomeCloudButton') } 60 'Home does not offer CppPilot Cloud next to AI CLI Settings.'
    Assert (-not (Test-Shown (Find-Id $vs 'HomeCloudCard'))) 'Home offers the no-CLI card although a CLI is installed.'
    Invoke-Element (Find-Id $vs 'HomeCloudButton')
    Wait-Until { Test-Shown (Find-Id $vs 'PricingButton') } 60 'The CppPilot Cloud page did not open.'
}
function Close-CloudPage($vs) {
    Invoke-Element (Find-Id $vs 'CloudCloseButton')
    Wait-Until { $null -eq (Find-Id $vs 'PricingButton') } 15 'Close did not leave the CppPilot Cloud page.'
}

Add-Scenario 77 "CppPilot Cloud : page du compte depuis l'accueil" {
    param($vs)
    Open-CloudPageFromHome $vs
    $preferences = Read-Preferences
    $account = (Find-Id $vs 'AccountText').Current.Name
    $status = (Find-Id $vs 'StatusText').Current.Name
    Assert (Test-Shown (Find-Id $vs 'PricingButton')) 'Plans and prices is not offered.'
    if ($preferences.CloudToken) {
        $email = [string]$preferences.CloudEmail
        Assert ($account -eq ((T 'Signed in: {0}') -f $email)) ('The page does not name the account: ' + $account)
        Assert ($status.Length -gt 0 -and -not $status.Contains($email)) ('The status repeats the email address shown above it: ' + $status)
        Assert ((Test-Shown (Find-Id $vs 'AccountButton')) -and (Test-Shown (Find-Id $vs 'SignOutButton'))) 'Account and plan or Sign out is missing.'
        Assert ((Test-Shown (Find-Id $vs 'UseButton')) -ne (Test-Shown (Find-Id $vs 'StopButton'))) 'The page must offer exactly one of Use CppPilot Cloud and Use my own AI CLI.'
        $detail = "signed in as $email; $status"
    } else {
        Assert ($account -eq (T 'Not signed in.')) ('Unexpected account text: ' + $account)
        Assert ($status -eq (T 'Sign in to start with the free plan.')) ('Unexpected status: ' + $status)
        Assert (-not (Test-Shown (Find-Id $vs 'AccountButton')) -and -not (Test-Shown (Find-Id $vs 'SignOutButton'))) 'Account actions are offered without an account.'
        Assert (Test-Shown (Find-Id $vs 'UseButton')) 'Use CppPilot Cloud is not offered.'
        $detail = 'not signed in'
    }
    Close-CloudPage $vs
    Wait-Until { Test-Shown (Find-Id $vs 'HomeCloudButton') } 30 'Home did not come back after the CppPilot Cloud page.'
    "Home opened the CppPilot Cloud page ($detail) and came back on Close."
}

Add-Scenario 78 'Paramètres du CLI IA : CppPilot Cloud' {
    param($vs)
    $dialog = Open-AgentSettings $vs
    try {
        Assert ($null -eq (Find-InDialog $dialog 'CloudEndpointTextBox')) 'AI CLI Settings still shows the CppPilot Cloud address.'
        $account = (Find-InDialog $dialog 'CloudAccountText').Current.Name
        Assert ($account.Length -gt 0) 'AI CLI Settings does not say which CppPilot Cloud account is used.'
        [CppPilot.ManualScenarios.VisualStudioAutomation]::InvokeLater((Find-InDialog $dialog 'CloudButton'))
        Wait-Until { Test-Shown (Find-Id $vs 'PricingButton') } 60 'CppPilot Cloud... did not open the CppPilot Cloud page.'
        Close-CloudPage $vs
        $null = Wait-AgentSettings $vs
    } finally { Close-AgentSettings $vs }
    "AI CLI Settings shows the account ($account), opens the CppPilot Cloud page, and comes back to the settings."
}

function Close-ProblemReport($vs) {
    Invoke-Element (Find-Id $vs 'ReportCloseButton')
    Wait-Until { -not (Test-Shown (Find-Id $vs 'GitHubButton')) } 15 'Close did not leave the Report a problem page.'
}

Add-Scenario 79 "Plus d'actions : Envoyer un retour et Signaler un problème" {
    param($vs)
    Invoke-CppPilotCommand $vs 0x010A
    Wait-Until { $null -ne (Find-Id $vs 'HomeSolutionText') } 20 'CppPilot Home did not open.'
    Assert ($null -ne (Find-MoreAction $vs 'SendFeedbackMenuItem')) 'More actions does not offer Send feedback.'
    Assert ($null -eq (Find-InProcessWindows $vs 'ReportIssueMenuItem')) 'More actions still offers the old Report issue entry.'
    $report = Find-MoreAction $vs 'ReportProblemMenuItem'
    Assert ($null -ne $report) 'More actions does not offer Report a problem.'
    Invoke-Element $report
    Wait-Until { Test-Shown (Find-Id $vs 'GitHubButton') } 60 'Report a problem did not open its page.'
    Assert (Test-Shown (Find-Id $vs 'EmailButton')) 'The Report a problem page does not offer the email.'
    Close-ProblemReport $vs
    Wait-Until { Test-Shown (Find-Id $vs 'HomeReportProblemButton') } 15 'Home did not come back after the Report a problem page.'
    'More actions offers Send feedback and Report a problem, whose page opens and closes back to Home.'
}

# The buttons would open the browser or the email app: the scenario checks the versions and
# closes the page. ProblemReportPageCopiesDiagnosticsAndOpensTheLink tests the buttons.
Add-Scenario 114 "Accueil : Signaler un problème, avec les versions" {
    param($vs)
    Invoke-CppPilotCommand $vs 0x010A
    Wait-Until { $null -ne (Find-Id $vs 'HomeSolutionText') } 20 'CppPilot Home did not open.'
    # Home fills itself in after it opens and can rebuild its buttons meanwhile; the page
    # opens only once, however many times the button is clicked.
    Wait-Until {
        $button = Find-Id $vs 'HomeReportProblemButton'
        if (Test-Shown $button) { try { Invoke-Element $button } catch { } }
        Start-Sleep -Milliseconds 500
        Test-Shown (Find-Id $vs 'GitHubButton')
    } 60 'Report a problem did not open its page from Home.'
    Start-Sleep -Seconds 2
    Assert (@(Find-AllId $vs 'GitHubButton').Count -eq 1) 'Clicking Report a problem again while it loads opened a second page.'
    $versions = [ordered]@{}
    foreach ($id in 'CppPilotVersionText', 'VisualStudioVersionText', 'WindowsVersionText', 'AiCliVersionText') {
        $versions[$id] = (Find-Id $vs $id).Current.Name
    }
    try {
        $expected = $vs.Dte.Version.Split('.')[0]
        $year = @{ '16' = '2019'; '17' = '2022'; '18' = '2026' }[$expected]
        Assert ($versions.CppPilotVersionText -match '^\d+\.\d+\.\d+$') ('The CppPilot version is not shown: ' + $versions.CppPilotVersionText)
        Assert ($versions.VisualStudioVersionText -like "Visual Studio $year*") ('The Visual Studio version is wrong: ' + $versions.VisualStudioVersionText)
        Assert ($versions.WindowsVersionText -match '^Windows .*\(build \d+') ('The Windows version is not shown: ' + $versions.WindowsVersionText)
        Assert ($versions.AiCliVersionText -match '^(Codex|Claude) CLI|^CppPilot Cloud') ('The AI CLI is not shown: ' + $versions.AiCliVersionText)
        Assert (-not (Test-Shown (Find-Id $vs 'ReportStatusText'))) 'The page shows a status before a button is used.'
    } finally { Close-ProblemReport $vs }
    Wait-Until { Test-Shown (Find-Id $vs 'HomeReportProblemButton') } 15 'Home did not come back after the Report a problem page.'
    'Home opened Report a problem: ' + ($versions.Values -join ' | ') + '; Close came back to Home.'
}

Add-Scenario 80 "Liens Markdown d'une réponse de l'IA" -Ai {
    param($vs)
    $preferences = Read-Preferences
    if ($preferences.CloudEnabled -and -not $preferences.CloudChatIncluded) {
        return [pscustomobject]@{ Status = 'Non testé'; Detail = 'Le forfait CppPilot Cloud n''inclut pas le chat : relance avec -WithoutCloud.' }
    }
    $file = Join-Path $vs.Workspace 'projects\CleanLibrary\clean.cpp'
    $target = '/' + ($file -replace '\\', '/') + ':3'
    Close-Document $vs $file
    $mark = Get-LogMark
    Send-ChatMessage $vs -New ("Reply with exactly the following line and nothing else, keeping its Markdown links: " +
        "See [clean.cpp]($target) and [the CppPilot site](https://cpppilot.com). Do not use any tool.")
    $null = Wait-ChatEnd $vs $mark
    try {
        $text = Get-ResultText $vs
        Assert ($text -notmatch '\]\(') ('A Markdown link is shown as raw text: ' + $text.Substring([Math]::Max(0, $text.Length - 300)))
        Assert ($null -ne (Find-Clickable $vs 'the CppPilot site')) 'The link to the CppPilot site is not clickable.'
        $link = Find-Clickable $vs 'clean.cpp'
        Assert ($null -ne $link) 'The link to clean.cpp is not clickable.'
        Invoke-Element $link
        Wait-Until { $null -ne $vs.Dte.ActiveDocument -and $vs.Dte.ActiveDocument.FullName -eq $file } 15 'Clicking the link did not open clean.cpp.'
        # Visual Studio 2019 shows the document before it moves the caret.
        try { Wait-Until { $vs.Dte.ActiveDocument.Selection.CurrentLine -eq 3 } 10 'line' } catch { }
        $line = $vs.Dte.ActiveDocument.Selection.CurrentLine
        Assert ($line -eq 3) ("clean.cpp opened on line $line instead of 3.")
    } finally { $vs.Dte.Documents.CloseAll(2) }
    'The Markdown links of the answer show their text; clean.cpp opened on line 3.'
}

# The chat scenarios need a plan that includes the chat; null when it does.
function Test-ChatUnavailable {
    $preferences = Read-Preferences
    if ($preferences.CloudEnabled -and -not $preferences.CloudChatIncluded) {
        return [pscustomobject]@{ Status = 'Non testé'; Detail = 'Le forfait CppPilot Cloud n''inclut pas le chat : relance avec -WithoutCloud.' }
    }
    return $null
}

# Asks the AI to ask which C++ standard the user prefers, and waits for the question.
function Request-StandardQuestion($vs, [string]$then) {
    Send-ChatMessage $vs -New ("Before you answer, ask me one question with your tool for asking the user questions " +
        "(AskUserQuestion or request_user_input), not in plain text: which C++ standard I prefer, with exactly " +
        "the options C++17 and C++20. Then $then Do not use any other tool.")
    Wait-Until { $null -ne (Find-Id $vs 'SendAnswersButton') } 300 'The question of the AI was not shown above the chat input.'
}

function Get-LastReply($vs) {
    $text = Get-ResultText $vs
    return ($text -split "`n" | Where-Object { $_.Trim() } | Select-Object -Last 3) -join ' | '
}

Add-Scenario 81 "Questions de l'IA dans le chat" -Ai {
    param($vs)
    $unavailable = Test-ChatUnavailable
    if ($unavailable) { return $unavailable }
    $mark = Get-LogMark
    Request-StandardQuestion $vs 'reply with only the standard I chose.'
    $choice = (Get-Window $vs).FindFirst('Descendants', (New-Object Windows.Automation.AndCondition(
        (New-Object Windows.Automation.PropertyCondition($A::NameProperty, 'C++20')),
        (New-Object Windows.Automation.PropertyCondition($A::IsSelectionItemPatternAvailableProperty, $true)))))
    Assert ($null -ne $choice) 'The option C++20 is not shown.'
    $send = Find-Id $vs 'SendAnswersButton'
    Assert (-not $send.Current.IsEnabled) 'Send answers is enabled before any answer.'
    $choice.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select()
    Wait-Until { (Find-Id $vs 'SendAnswersButton').Current.IsEnabled } 5 'Send answers stayed disabled after choosing an option.'
    Invoke-Element (Find-Id $vs 'SendAnswersButton')
    Wait-Until { $null -eq (Find-Id $vs 'SendAnswersButton') } 10 'The questions stayed shown after Send answers.'
    $null = Wait-ChatEnd $vs $mark
    $log = Read-LogFrom $mark
    Assert ($log -match 'asked 1 question\(s\) in the chat') 'The CppPilot log does not show the question.'
    $text = Get-ResultText $vs
    $reply = ($text -split "`n" | Where-Object { $_.Trim() } | Select-Object -Last 3) -join ' | '
    Assert ($reply -match 'C\+\+20' -and $reply -notmatch 'C\+\+17\s*$') ('The AI did not use the answer: ' + $reply)
    'The question was shown above the input, answered with C++20, and the AI replied with it: ' + $reply
}

Add-Scenario 82 "Message envoyé pendant la réflexion de l'IA" -Ai {
    param($vs)
    $preferences = Read-Preferences
    if ($preferences.CloudEnabled -and -not $preferences.CloudChatIncluded) {
        return [pscustomobject]@{ Status = 'Non testé'; Detail = 'Le forfait CppPilot Cloud n''inclut pas le chat : relance avec -WithoutCloud.' }
    }
    $mark = Get-LogMark
    Send-ChatMessage $vs -New ("Run the shell command ""ping -n 6 127.0.0.1"" three times, one after the other, " +
        "as three separate commands, then reply with the word DONE.")
    # The AI is working: the input stays open and Send sends to the running request.
    Start-Sleep -Seconds 8
    $input = Find-Id $vs 'ChatInput'
    Assert ($input.Current.IsEnabled) 'The chat input is disabled while the AI works.'
    $input.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue('Also end your reply with the word BANANA.')
    Wait-Until { (Find-Id $vs 'SendChatButton').Current.IsEnabled } 5 'Send stayed disabled while the AI works.'
    Invoke-Element (Find-Id $vs 'SendChatButton')
    $null = Wait-ChatEnd $vs $mark 'Allow until this request ends'
    # A message that came too late for the request starts the next one.
    Start-Sleep -Seconds 2
    Wait-Until {
        $log = Read-LogFrom $mark
        ([regex]::Matches($log, 'Operation started: SendChatMessageAsync')).Count -eq ([regex]::Matches($log, 'Operation (completed|failed|cancelled): SendChatMessageAsync')).Count
    } 300 'The request started for the message sent too late did not end.'
    $text = Get-ResultText $vs
    Assert ($text -match 'Also end your reply with the word BANANA\.') 'The message sent during the request is not in the conversation.'
    $after = $text.Substring($text.LastIndexOf('Also end your reply with the word BANANA.'))
    Assert ($after -match 'BANANA[\s\S]*BANANA') ('The AI did not take the message sent during its request: ' + $after)
    $requests = ([regex]::Matches((Read-LogFrom $mark), 'Operation started: SendChatMessageAsync')).Count
    "The message joined the running request (requests: $requests); the reply ends with BANANA."
}

Add-Scenario 83 "Question de l'IA : Ignorer" -Ai {
    param($vs)
    $unavailable = Test-ChatUnavailable
    if ($unavailable) { return $unavailable }
    $mark = Get-LogMark
    Request-StandardQuestion $vs 'reply with the standard I chose, or with the words NO ANSWER if I did not answer.'
    # A message cannot go to the AI while it waits for an answer.
    $input = Find-Id $vs 'ChatInput'
    $input.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue('Something else')
    Start-Sleep -Milliseconds 500
    Assert (-not (Find-Id $vs 'SendChatButton').Current.IsEnabled) 'Send is enabled while the AI waits for an answer.'
    $input.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue('')
    Invoke-Element (Find-Id $vs 'SkipQuestionsButton')
    Wait-Until { $null -eq (Find-Id $vs 'SendAnswersButton') } 10 'The questions stayed shown after Skip.'
    $null = Wait-ChatEnd $vs $mark
    $reply = Get-LastReply $vs
    # The chat operation completes even when the AI turn failed (a refused Cloud request, a
    # usage limit): the reply must come from the AI.
    $turnFailed = ((T 'CppPilot could not complete the AI turn: {0}') -split '\{0\}')[0].Trim()
    Assert (-not $reply.Contains($turnFailed)) ('The AI turn failed after Skip: ' + $reply)
    Assert ($reply -notmatch 'C\+\+(17|20)\s*$') ('The AI acted as if the user had chosen a standard: ' + $reply)
    Assert ($reply -match 'NO ANSWER') ('The AI did not reply NO ANSWER after Skip: ' + $reply)
    'Send stayed disabled during the question; after Skip the AI went on alone: ' + $reply
}

Add-Scenario 84 "Question de l'IA : réponse libre" -Ai {
    param($vs)
    $unavailable = Test-ChatUnavailable
    if ($unavailable) { return $unavailable }
    $mark = Get-LogMark
    Request-StandardQuestion $vs 'reply with only the standard I chose.'
    $box = (Get-Window $vs).FindFirst('Descendants', (New-Object Windows.Automation.AndCondition(
        (New-Object Windows.Automation.PropertyCondition($A::ControlTypeProperty, [Windows.Automation.ControlType]::Edit)),
        (New-Object Windows.Automation.PropertyCondition($A::NameProperty, 'Which C++ standard do you prefer?')))))
    if ($null -eq $box) {
        # The AI words the question itself: the free answer is the edit box of the question panel.
        $boxes = @((Get-Window $vs).FindAll('Descendants', (New-Object Windows.Automation.PropertyCondition($A::ControlTypeProperty, [Windows.Automation.ControlType]::Edit))) |
            Where-Object { $_.Current.AutomationId -ne 'ChatInput' -and -not $_.Current.IsOffscreen -and $_.Current.Name -match 'standard' })
        $box = $boxes | Select-Object -First 1
    }
    Assert ($null -ne $box) 'The question has no field for a free answer.'
    $box.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue('C++23')
    Wait-Until { (Find-Id $vs 'SendAnswersButton').Current.IsEnabled } 5 'Send answers stayed disabled after a free answer.'
    Invoke-Element (Find-Id $vs 'SendAnswersButton')
    $null = Wait-ChatEnd $vs $mark
    $reply = Get-LastReply $vs
    Assert ($reply -match 'C\+\+23') ('The AI did not use the free answer: ' + $reply)
    'The free answer C++23 went to the AI: ' + $reply
}

Add-Scenario 85 "Question de l'IA : annuler la demande" -Ai {
    param($vs)
    $unavailable = Test-ChatUnavailable
    if ($unavailable) { return $unavailable }
    $mark = Get-LogMark
    Request-StandardQuestion $vs 'reply with only the standard I chose.'
    $cancel = Find-Id $vs 'CancelOperationButton'
    Assert ($null -ne $cancel -and $cancel.Current.IsEnabled) 'The request cannot be cancelled while the AI waits for an answer.'
    Invoke-Element $cancel
    Wait-Until { $null -eq (Find-Id $vs 'SendAnswersButton') } 20 'The questions stayed shown after the request was cancelled.'
    Wait-Log $mark 'Operation cancelled: SendChatMessageAsync' 60
    $input = Find-Id $vs 'ChatInput'
    $input.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue('Reply with the word READY.')
    Wait-Until { (Find-Id $vs 'SendChatButton').Current.IsEnabled } 5 'Send stayed disabled after the cancelled request.'
    $next = Get-LogMark
    Invoke-Element (Find-Id $vs 'SendChatButton')
    $null = Wait-ChatEnd $vs $next
    Assert ((Get-LastReply $vs) -match 'READY') 'The chat did not work again after the cancelled request.'
    'Cancelling closed the questions; the next message was answered.'
}

Add-Scenario 86 "Plusieurs messages pendant la réflexion de l'IA" -Ai {
    param($vs)
    $unavailable = Test-ChatUnavailable
    if ($unavailable) { return $unavailable }
    $mark = Get-LogMark
    Send-ChatMessage $vs -New ("Run the shell command ""ping -n 6 127.0.0.1"" three times, one after the other, " +
        "as three separate commands, then reply with the word DONE.")
    Start-Sleep -Seconds 6
    foreach ($word in 'APPLE', 'CHERRY') {
        $input = Find-Id $vs 'ChatInput'
        $input.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue("Also end your reply with the word $word.")
        Wait-Until { (Find-Id $vs 'SendChatButton').Current.IsEnabled } 5 'Send stayed disabled while the AI works.'
        Invoke-Element (Find-Id $vs 'SendChatButton')
        Start-Sleep -Seconds 2
    }
    $null = Wait-ChatEnd $vs $mark 'Allow until this request ends'
    Start-Sleep -Seconds 2
    Wait-Until {
        $log = Read-LogFrom $mark
        ([regex]::Matches($log, 'Operation started: SendChatMessageAsync')).Count -eq ([regex]::Matches($log, 'Operation (completed|failed|cancelled): SendChatMessageAsync')).Count
    } 300 'A request started for a message sent during the turn did not end.'
    $text = Get-ResultText $vs
    $after = $text.Substring($text.LastIndexOf('Also end your reply with the word CHERRY.'))
    Assert ($after -match 'APPLE' -and $after -match 'CHERRY[\s\S]*CHERRY') ('The AI did not take both messages: ' + $after)
    Assert ($text.IndexOf('word APPLE.') -lt $text.IndexOf('word CHERRY.')) 'The messages are not in the order they were sent.'
    'Both messages joined the request in order; the reply has APPLE and CHERRY.'
}

# Pauses DebugSnapshot in CalculateTotal, after the total is computed (count=3, multiplier=2,
# total=20, items 101/202/303 weighing 2/3/5).
function Start-DebugSnapshotBreak($vs) {
    if ($vs.Dte.Debugger.CurrentMode -ne 1) { $vs.Dte.Debugger.Stop($true) }
    Wait-Until { $vs.Dte.Debugger.CurrentMode -eq 1 } 30 'The debugger did not stop.'
    @($vs.Dte.Debugger.Breakpoints) | ForEach-Object { $_.Delete() }
    Invoke-ProjectBuild $vs 'DebugSnapshot'
    $file = Join-Path $vs.Workspace 'projects\DebugSnapshot\main.cpp'
    $line = (Select-String -Path $file -Pattern 'if \(raiseException\)').LineNumber
    $vs.Dte.Solution.SolutionBuild.StartupProjects = (Get-UniqueName 'DebugSnapshot')
    $vs.Dte.Debugger.Breakpoints.Add('', $file, $line) | Out-Null
    $vs.Dte.Debugger.Go($false)
    Wait-Until { $vs.Dte.Debugger.CurrentMode -eq 2 } 90 'DebugSnapshot did not stop at the breakpoint.'
}

function Stop-DebugSnapshot($vs) {
    if ($vs.Dte.Debugger.CurrentMode -ne 1) { $vs.Dte.Debugger.Stop($true) }
    Wait-Until { $vs.Dte.Debugger.CurrentMode -eq 1 } 30 'The debugger did not stop.'
    @($vs.Dte.Debugger.Breakpoints) | ForEach-Object { $_.Delete() }
}

Add-Scenario 87 'debugger_evaluate : valeurs, autre frame et refus' {
    param($vs)
    Start-DebugSnapshotBreak $vs
    try {
        foreach ($case in @(@('total', '20'), @('items[1].id', '202'), @('count * multiplier', '6'), @('total == 20', 'true'))) {
            $value = (Invoke-Mcp $vs 'debugger_evaluate' @{ expression = $case[0] }).Text | ConvertFrom-Json
            Assert ($value.valid -and $value.value -eq $case[1]) ("debugger_evaluate " + $case[0] + " returned " + ($value | ConvertTo-Json -Compress))
        }
        $item = (Invoke-Mcp $vs 'debugger_evaluate' @{ expression = 'items[0]' }).Text | ConvertFrom-Json
        Assert (@($item.members | Where-Object { $_.name -eq 'id' -and $_.value -eq '101' }).Count -eq 1) ('The members of items[0] are missing: ' + ($item | ConvertTo-Json -Compress -Depth 4))
        # The caller's frame: RunBasket owns the array.
        $caller = (Invoke-Mcp $vs 'debugger_evaluate' @{ expression = 'items[2].weight'; frame = 1 }).Text | ConvertFrom-Json
        Assert ($caller.value -eq '5' -and $caller.function -match 'RunBasket') ('frame 1 was not RunBasket: ' + ($caller | ConvertTo-Json -Compress))
        Assert ($vs.Dte.Debugger.CurrentStackFrame.FunctionName -match 'CalculateTotal') 'The user''s current frame was not restored.'
        foreach ($expression in 'total = 0', 'total++', 'RunBasket(false)') {
            $refused = Invoke-Mcp $vs 'debugger_evaluate' @{ expression = $expression }
            Assert ($refused.IsError) ("An expression that changes the program was accepted: $expression")
        }
        $after = (Invoke-Mcp $vs 'debugger_evaluate' @{ expression = 'total' }).Text | ConvertFrom-Json
        Assert ($after.value -eq '20') 'A refused expression changed the program.'
        Assert ($vs.Dte.Debugger.CurrentMode -eq 2) 'The evaluations resumed the program.'
    } finally { Stop-DebugSnapshot $vs }
    $stopped = Invoke-Mcp $vs 'debugger_evaluate' @{ expression = 'total' }
    Assert ($stopped.IsError -and $stopped.Text -match 'not paused') ('An expression was evaluated without a paused debugger: ' + $stopped.Text)
    'total=20, items[1].id=202, items[2].weight=5 in RunBasket; assignments, increments and calls refused.'
}

Add-Scenario 88 'Points d''arrêt par MCP avec approbation' {
    param($vs)
    Stop-DebugSnapshot $vs
    $file = Join-Path $vs.Workspace 'projects\DebugSnapshot\main.cpp'
    $line = (Select-String -Path $file -Pattern 'total \+= items').LineNumber
    $denied = Start-McpCall $vs 'breakpoint_add' @{ path = $file; line = $line }
    Wait-PermissionPrompt $vs
    Submit-PermissionPrompt $vs 'Deny'
    Assert ((Wait-McpCall $denied).Text -match '"changed":false') 'A denied breakpoint was set.'
    Assert (@($vs.Dte.Debugger.Breakpoints).Count -eq 0) 'A breakpoint exists after Deny.'
    $call = Start-McpCall $vs 'breakpoint_add' @{ path = $file; line = $line; condition = 'index == 2' }
    Wait-PermissionPrompt $vs
    Submit-PermissionPrompt $vs 'Allow once'
    Assert ((Wait-McpCall $call).Text -match '"added":true') 'The approved breakpoint was not set.'
    $breakpoint = @($vs.Dte.Debugger.Breakpoints)[0]
    Assert ($breakpoint.FileLine -eq $line -and $breakpoint.Condition -eq 'index == 2') ('The breakpoint is not where it was asked: line ' + $breakpoint.FileLine + ' when ' + $breakpoint.Condition)
    $list = (Invoke-Mcp $vs 'breakpoints_list').Text | ConvertFrom-Json
    Assert (@($list.items | Where-Object { $_.line -eq $line -and $_.condition -eq 'index == 2' }).Count -eq 1) ('breakpoints_list does not show it: ' + ($list | ConvertTo-Json -Compress -Depth 4))
    $refused = Invoke-Mcp $vs 'breakpoint_add' @{ path = $file; line = $line; condition = 'total = 0' }
    Assert ($refused.IsError) 'A condition that changes the program was accepted.'
    try {
        # The condition stops the loop on its third item.
        Invoke-ProjectBuild $vs 'DebugSnapshot'
        $vs.Dte.Solution.SolutionBuild.StartupProjects = (Get-UniqueName 'DebugSnapshot')
        $vs.Dte.Debugger.Go($false)
        Wait-Until { $vs.Dte.Debugger.CurrentMode -eq 2 } 90 'DebugSnapshot did not stop at the conditional breakpoint.'
        $index = (Invoke-Mcp $vs 'debugger_evaluate' @{ expression = 'index' }).Text | ConvertFrom-Json
        Assert ($index.value -eq '2') ('The conditional breakpoint stopped with index=' + $index.value)
    } finally {
        if ($vs.Dte.Debugger.CurrentMode -ne 1) { $vs.Dte.Debugger.Stop($true) }
        Wait-Until { $vs.Dte.Debugger.CurrentMode -eq 1 } 30 'The debugger did not stop.'
    }
    $remove = Start-McpCall $vs 'breakpoint_remove' @{ path = $file; line = $line }
    Wait-PermissionPrompt $vs
    Submit-PermissionPrompt $vs 'Allow once'
    Assert ((Wait-McpCall $remove).Text -match '"removed":1') 'The approved removal did not remove the breakpoint.'
    Assert (@($vs.Dte.Debugger.Breakpoints).Count -eq 0) 'The breakpoint is still set after its removal.'
    "Deny set nothing; the approved breakpoint at line $line stopped with index=2, then was removed."
}

Add-Scenario 89 'Évaluer une expression depuis le chat' -Ai {
    param($vs)
    $unavailable = Test-ChatUnavailable
    if ($unavailable) { return $unavailable }
    Start-DebugSnapshotBreak $vs
    try {
        $mark = Get-LogMark
        Send-ChatMessage $vs -New ('Use debugger_evaluate to read items[2].id in the current frame and items[0].weight in the ' +
            'caller''s frame. Reply exactly as id=<value>, weight=<value>. Do not resume execution, build anything or modify any file.')
        $prompts = Wait-ChatEnd $vs $mark
        $log = Read-LogFrom $mark
        Assert ($log -match 'Visual Studio MCP tool called: debugger_evaluate') 'The agent did not call debugger_evaluate.'
        Assert ($prompts -eq 0) 'Reading values asked for a permission.'
        Assert ($vs.Dte.Debugger.CurrentMode -eq 2) 'The debugger left break mode.'
        $reply = Get-LastReply $vs
        Assert ($reply -match 'id\W{0,3}303\b' -and $reply -match 'weight\W{0,3}2\b') ('The answer does not give id=303, weight=2: ' + $reply)
    } finally { Stop-DebugSnapshot $vs }
    'The agent read items[2].id=303 and the caller''s items[0].weight=2 with debugger_evaluate.'
}

Add-Scenario 90 'Plan d''un fichier et résolution d''un #include' {
    param($vs)
    Set-Configuration $vs 'Debug' 'x64'
    $main = Join-Path $vs.Workspace 'projects\DebugSnapshot\main.cpp'
    # IntelliSense reads the file in the background after the solution opens.
    Wait-Until {
        $script:outline = (Invoke-Mcp $vs 'code_outline' @{ path = $main }).Text | ConvertFrom-Json
        @($script:outline.elements | Where-Object { $_.kind -eq 'function' }).Count -ge 3
    } 120 'code_outline did not list the functions of main.cpp.'
    foreach ($function in 'CalculateTotal', 'RunBasket', 'main') {
        $expected = (Select-String -Path $main -Pattern ('\b' + $function + '\(') | Select-Object -First 1).LineNumber
        $element = @($script:outline.elements | Where-Object { $_.kind -eq 'function' -and $_.name -eq $function })[0]
        Assert ($null -ne $element -and $element.line -eq $expected -and $element.endLine -gt $element.line) ("$function is not at line $expected" + ': ' + ($element | ConvertTo-Json -Compress))
    }
    $item = @($script:outline.elements | Where-Object { $_.kind -eq 'struct' -and $_.name -eq 'Item' })[0]
    Assert ($null -ne $item) 'The struct Item is missing from the outline.'
    Assert (@($script:outline.elements | Where-Object { $_.kind -eq 'variable' -and $_.name -eq 'weight' -and $_.depth -eq 1 }).Count -eq 1) 'The members of Item are missing.'
    $header = Join-Path $vs.Workspace 'include\fixture_common.h'
    $outside = Invoke-Mcp $vs 'code_outline' @{ path = $header }
    Assert ($outside.IsError -and $outside.Text -match 'not in a project') ('A file outside the projects got an outline: ' + $outside.Text)

    $clean = Join-Path $vs.Workspace 'projects\CleanLibrary\clean.cpp'
    $common = (Invoke-Mcp $vs 'resolve_include' @{ include = '"fixture_common.h"'; from = $clean }).Text | ConvertFrom-Json
    Assert ($common.found -eq $header) ('fixture_common.h was not found in the inherited include directory: ' + ($common | ConvertTo-Json -Compress))
    Assert ($common.project -eq (Get-UniqueName 'CleanLibrary') -and $common.configuration -eq 'Debug|x64') ('Wrong project or configuration: ' + $common.project + ' ' + $common.configuration)
    $vector = (Invoke-Mcp $vs 'resolve_include' @{ include = '<vector>'; from = $clean }).Text | ConvertFrom-Json
    Assert ($vector.found -match '\\include\\vector$') ('<vector> was not found in the VC++ include path: ' + $vector.found)
    $missing = (Invoke-Mcp $vs 'resolve_include' @{ include = 'missing_header.h'; from = $clean }).Text | ConvertFrom-Json
    Assert ($null -eq $missing.found -and $missing.searched[0] -eq (Split-Path $clean) -and @($missing.searched) -contains (Split-Path $header)) ('The search of a missing header is wrong: ' + ($missing | ConvertTo-Json -Compress))
    $unknown = Invoke-Mcp $vs 'resolve_include' @{ include = 'fixture_common.h'; from = $header }
    Assert ($unknown.IsError -and $unknown.Text -match 'projectUniqueName') ('A file outside the projects was resolved without a project: ' + $unknown.Text)
    $named = (Invoke-Mcp $vs 'resolve_include' @{ include = 'fixture_common.h'; from = $header; projectUniqueName = (Get-UniqueName 'CleanLibrary') }).Text | ConvertFrom-Json
    Assert ($named.found -eq $header) 'A header was not resolved with the project given.'
    'Outline: CalculateTotal, RunBasket, main and Item with their lines; fixture_common.h and <vector> resolved, a missing header shows its search.'
}

Add-Scenario 91 'Plan et #include depuis le chat' -Ai {
    param($vs)
    $unavailable = Test-ChatUnavailable
    if ($unavailable) { return $unavailable }
    $main = Join-Path $vs.Workspace 'projects\DebugSnapshot\main.cpp'
    $clean = Join-Path $vs.Workspace 'projects\CleanLibrary\clean.cpp'
    $mark = Get-LogMark
    Send-ChatMessage $vs -New ("Use code_outline on $main and resolve_include for ""fixture_common.h"" included from $clean. " +
        'Reply exactly as functions=<the function names, comma-separated>; header=<the full path found>. Do not modify any file or build anything.')
    $prompts = Wait-ChatEnd $vs $mark
    $log = Read-LogFrom $mark
    Assert ($log -match 'Visual Studio MCP tool called: code_outline' -and $log -match 'Visual Studio MCP tool called: resolve_include') 'The agent did not call code_outline and resolve_include.'
    Assert ($prompts -eq 0) 'Reading the outline or an include asked for a permission.'
    $reply = Get-LastReply $vs
    $header = [regex]::Escape((Join-Path $vs.Workspace 'include\fixture_common.h'))
    Assert ($reply -match 'CalculateTotal' -and $reply -match 'RunBasket' -and $reply -match $header) ('The answer is incomplete: ' + $reply)
    'The agent listed the functions of main.cpp and found fixture_common.h in the include folder.'
}

# Answers the approval of one debugger_control call and returns its result.
function Invoke-DebuggerControl($vs, [string]$action, [string]$answer = 'Allow once') {
    $call = Start-McpCall $vs 'debugger_control' @{ action = $action }
    Wait-PermissionPrompt $vs
    Submit-PermissionPrompt $vs $answer
    return (Wait-McpCall $call 60).Text | ConvertFrom-Json
}

Add-Scenario 92 'debugger_control : pas à pas avec approbation' {
    param($vs)
    Start-DebugSnapshotBreak $vs
    try {
        $start = $vs.Dte.Debugger.CurrentStackFrame.FunctionName
        $denied = Invoke-DebuggerControl $vs 'step_over' 'Deny'
        Assert ($denied.done -eq $false -and $vs.Dte.Debugger.CurrentStackFrame.FunctionName -eq $start) 'A denied step moved the program.'
        $paused = Invoke-Mcp $vs 'debugger_control' @{ action = 'break' }
        Assert ($paused.IsError -and $paused.Text -match 'already paused') ('break was accepted on a paused program: ' + $paused.Text)
        $over = Invoke-DebuggerControl $vs 'step_over'
        Assert ($over.mode -eq 'dbgBreakMode' -and $over.location.function -match 'CalculateTotal' -and $over.location.file -match 'main\.cpp$' -and $over.location.line -gt 0) ('step_over did not stop in CalculateTotal: ' + ($over | ConvertTo-Json -Compress -Depth 4))
        # The program's __debugbreak stops it again, still in CalculateTotal.
        @($vs.Dte.Debugger.Breakpoints) | ForEach-Object { $_.Delete() }
        $continued = Invoke-DebuggerControl $vs 'continue'
        Assert ($continued.mode -eq 'dbgBreakMode' -and $continued.location.function -match 'CalculateTotal') ('continue did not stop at __debugbreak: ' + ($continued | ConvertTo-Json -Compress -Depth 4))
        $out = Invoke-DebuggerControl $vs 'step_out'
        Assert ($out.location.function -match 'RunBasket') ('step_out did not return to RunBasket: ' + ($out | ConvertTo-Json -Compress -Depth 4))
    } finally { Stop-DebugSnapshot $vs }
    $stopped = Invoke-Mcp $vs 'debugger_control' @{ action = 'continue' }
    Assert ($stopped.IsError -and $stopped.Text -match 'does not start debugging') ('debugger_control started debugging: ' + $stopped.Text)
    'Deny kept the program in place; step_over, continue to __debugbreak, then step_out to RunBasket, each after approval.'
}

Add-Scenario 93 'Threads et modules du programme débogué' {
    param($vs)
    Start-DebugSnapshotBreak $vs
    try {
        $threads = (Invoke-Mcp $vs 'debugger_threads' @{ frames = 4 }).Text | ConvertFrom-Json
        $current = @($threads.threads | Where-Object { $_.current })[0]
        Assert ($null -ne $current -and ($current.stack -join ' ') -match 'CalculateTotal' -and ($current.stack -join ' ') -match 'RunBasket') ('The current thread and its stack are missing: ' + ($threads | ConvertTo-Json -Compress -Depth 4))
        Assert (@($current.stack).Count -le 4) 'More frames than requested were returned.'
        $modules = (Invoke-Mcp $vs 'debugger_modules').Text | ConvertFrom-Json
        $program = @($modules.modules | Where-Object { $_.name -match '^DebugSnapshot\.exe$' })[0]
        Assert ($null -ne $program -and $program.symbolsLoaded -and $program.symbolFile -match 'DebugSnapshot\.pdb$') ('DebugSnapshot.exe or its symbols are missing: ' + ($program | ConvertTo-Json -Compress))
        Assert (@($modules.modules | Where-Object { $_.name -match '^(ntdll|kernel32)\.dll$' }).Count -ge 2) 'The system modules are missing.'
    } finally { Stop-DebugSnapshot $vs }
    $none = (Invoke-Mcp $vs 'debugger_modules').Text | ConvertFrom-Json
    Assert (@($none.modules).Count -eq 0) 'Modules were listed without a debugging session.'
    $threadsStopped = Invoke-Mcp $vs 'debugger_threads'
    Assert ($threadsStopped.IsError) 'Threads were listed without a paused program.'
    'The current thread shows CalculateTotal and RunBasket; DebugSnapshot.exe has its symbols, with ntdll and kernel32.'
}

Add-Scenario 94 'Pas à pas et modules depuis le chat' -Ai {
    param($vs)
    $unavailable = Test-ChatUnavailable
    if ($unavailable) { return $unavailable }
    Start-DebugSnapshotBreak $vs
    try {
        # Past the program's __debugbreak, stepping out of CalculateTotal returns to RunBasket.
        @($vs.Dte.Debugger.Breakpoints) | ForEach-Object { $_.Delete() }
        $vs.Dte.Debugger.Go($false)
        Wait-Until { $vs.Dte.Debugger.CurrentMode -eq 2 } 30 'DebugSnapshot did not stop at __debugbreak.'
        $mark = Get-LogMark
        Send-ChatMessage $vs -New ('The program is paused. Use debugger_control to step out of the current function once, then ' +
            'debugger_modules to check whether DebugSnapshot.exe has its symbols loaded. Reply exactly as ' +
            'function=<the function you are in after stepping out>; symbols=<yes or no>. Do not build or modify any file.')
        $prompts = Wait-ChatEnd $vs $mark 'Allow until this request ends'
        $log = Read-LogFrom $mark
        Assert ($log -match 'Visual Studio MCP tool called: debugger_control' -and $log -match 'Visual Studio MCP tool called: debugger_modules') 'The agent did not call debugger_control and debugger_modules.'
        Assert ($prompts -ge 1) 'Stepping did not ask for approval.'
        Assert ($vs.Dte.Debugger.CurrentStackFrame.FunctionName -match 'RunBasket') ('The program is not in RunBasket: ' + $vs.Dte.Debugger.CurrentStackFrame.FunctionName)
        $reply = Get-LastReply $vs
        Assert ($reply -match 'RunBasket' -and $reply -match 'symbols\W{0,3}yes') ('The answer is not function=RunBasket; symbols=yes: ' + $reply)
    } finally { Stop-DebugSnapshot $vs }
    'After approval, the agent stepped out to RunBasket and found the symbols of DebugSnapshot.exe loaded.'
}

# ---------------------------------------------------------------- light bulb
# The CppPilot entries of the open light bulb, which Visual Studio shows in a popup window.
function Get-LightBulbItems($vs) {
    $prefix = (T 'Fix with CppPilot: {0}').Replace('{0}', '')
    # An entry is exposed twice, as the item and as the text inside it, whose name Visual Studio
    # may shorten: keep the items, and the texts only when no item is exposed.
    $items = New-Object Collections.Generic.List[object]
    $texts = New-Object Collections.Generic.List[object]
    # The first light bulb of a Visual Studio 2019 session can be hosted under the main window.
    foreach ($window in @(Get-DialogWindows $vs) + @(Get-Window $vs)) {
        foreach ($element in @(try { $window.FindAll('Descendants', [Windows.Automation.Condition]::TrueCondition) } catch { })) {
            try {
                $name = $element.Current.Name
                if ($null -ne $name -and $name.StartsWith($prefix) -and -not $element.Current.IsOffscreen) {
                    if ($element.Current.ControlType.ProgrammaticName -eq 'ControlType.Text') { $texts.Add($element) } else { $items.Add($element) }
                }
            } catch { }
        }
    }
    $entries = if ($items.Count -gt 0) { $items } else { $texts }
    $seen = New-Object Collections.Generic.HashSet[string]
    return @($entries | Where-Object { $seen.Add($_.Current.Name) })
}
function Close-LightBulb($vs) {
    $vs.Process.Refresh()
    [CppPilot.ManualScenarios.VisualStudioAutomation]::BringToFront($vs.Process.MainWindowHandle)
    [Windows.Forms.SendKeys]::SendWait('{ESC}')
    Start-Sleep -Milliseconds 500
}
# Opens the light bulb (Ctrl+.) on a line of the active document and returns its CppPilot entries.
# -ExpectNone waits long enough for the entries to appear, then returns what is shown.
function Open-LightBulb($vs, [int]$line, [switch]$ExpectNone) {
    $document = $vs.Dte.ActiveDocument
    $document.Activate()
    $document.Selection.GotoLine($line)
    $vs.Process.Refresh()
    [CppPilot.ManualScenarios.VisualStudioAutomation]::BringToFront($vs.Process.MainWindowHandle)
    $vs.Dte.ExecuteCommand('View.QuickActions')
    if ($ExpectNone) { Start-Sleep -Seconds 5; return @(Get-LightBulbItems $vs) }
    # Right after a build, CppPilot may not have seen its end yet: the light bulb is asked again.
    $script:lightBulb = @()
    $script:lightBulbAsked = [Diagnostics.Stopwatch]::StartNew()
    Wait-Until {
        $script:lightBulb = @(Get-LightBulbItems $vs)
        if ($script:lightBulb.Count -eq 0 -and $script:lightBulbAsked.Elapsed.TotalSeconds -ge 5) {
            [Windows.Forms.SendKeys]::SendWait('{ESC}')
            try { $vs.Dte.ExecuteCommand('View.QuickActions') } catch { }
            $script:lightBulbAsked.Restart()
        }
        $script:lightBulb.Count -gt 0
    } 45 "The light bulb of line $line does not offer Fix with CppPilot." -OnTimeout { Save-FailureScreen $vs 'light-bulb-missing' }
    return $script:lightBulb
}
function Open-BrokenScale($vs) {
    $file = Join-Path $vs.Workspace 'projects\BrokenBuild\scale.cpp'
    Close-Document $vs $file
    $vs.Dte.ItemOperations.OpenFile($file) | Out-Null
    Wait-Until { $null -ne $vs.Dte.ActiveDocument -and $vs.Dte.ActiveDocument.FullName -eq $file } 20 'scale.cpp was not opened.'
    # The comment at the top of the file also names the typo.
    $line = (Select-String -Path $file -Pattern '^\s*[^/\s].*\bcout\b' | Select-Object -First 1).LineNumber
    return [pscustomobject]@{ File = $file; Line = $line }
}

Add-Scenario 95 'Ampoule : Corriger avec CppPilot sur la ligne d''une erreur' {
    param($vs)
    Restore-Fixture $vs 'BrokenBuild' @('scale.cpp', 'combine.cpp')
    Invoke-ProjectBuild $vs 'BrokenBuild'
    $scale = Open-BrokenScale $vs
    try {
        $items = @(Open-LightBulb $vs $scale.Line)
        $names = ($items | ForEach-Object { $_.Current.Name }) -join ' / '
        Assert ($items.Count -eq 1 -and $names -match 'C2065') ('Expected one C2065 entry, found: ' + $names)
        Close-LightBulb $vs
        Assert (@(Open-LightBulb $vs ($scale.Line - 2) -ExpectNone).Count -eq 0) 'Fix with CppPilot is offered on a line without error.'
        Close-LightBulb $vs

        # A line added above the error: the entry follows the error, without a new build.
        $vs.Dte.ActiveDocument.Object('TextDocument').StartPoint.CreateEditPoint().Insert("// CPPPILOT_LIGHT_BULB_MARKER`r`n")
        Assert (@(Open-LightBulb $vs ($scale.Line + 1)).Count -eq 1) 'The entry did not follow the error to its new line.'
        Close-LightBulb $vs
        Assert (@(Open-LightBulb $vs $scale.Line -ExpectNone).Count -eq 0) 'The entry stayed on the line the error had before the edit.'
        Close-LightBulb $vs
    } finally {
        Close-LightBulb $vs
        Close-Document $vs $scale.File
    }

    # Fixed and rebuilt: the light bulb no longer offers the error of the previous build.
    (Get-Content $scale.File -Raw).Replace('return cout', 'return count') | Set-Content $scale.File -NoNewline
    Invoke-ProjectBuild $vs 'BrokenBuild'
    $scale = Open-BrokenScale $vs
    try {
        Assert ($null -eq $scale.Line) 'scale.cpp still names cout after the manual fix.'
        $fixedLine = (Select-String -Path $scale.File -Pattern 'return count' | Select-Object -First 1).LineNumber
        Assert (@(Open-LightBulb $vs $fixedLine -ExpectNone).Count -eq 0) 'Fix with CppPilot is still offered after the error was fixed and rebuilt.'
    } finally {
        Close-LightBulb $vs
        Close-Document $vs $scale.File
        Restore-Fixture $vs 'BrokenBuild' @('scale.cpp', 'combine.cpp')
    }
    "One entry ($names) on the error line only; it follows the error when a line is added above and disappears after a fix and a rebuild."
}

Add-Scenario 96 'Ampoule : correction et reconstruction ciblée' -Ai {
    param($vs)
    Restore-Fixture $vs 'BrokenBuild' @('scale.cpp', 'combine.cpp')
    Invoke-ProjectBuild $vs 'BrokenBuild'
    $scale = Open-BrokenScale $vs
    try {
        $item = @(Open-LightBulb $vs $scale.Line)[0]
        $mark = Get-LogMark
        $invoke = $null
        if ($item.TryGetCurrentPattern([Windows.Automation.InvokePattern]::Pattern, [ref]$invoke)) { $invoke.Invoke() }
        else {
            $item.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select()
            [Windows.Forms.SendKeys]::SendWait('{ENTER}')
        }
        $null = Wait-Operation $vs $mark 'FixFromEditorAsync' 600
        $log = Read-LogFrom $mark
        Assert ($log -match 'Operation completed: FixFromEditorAsync') 'The fix started from the light bulb did not complete.'
        Assert ($log -match 'Build started for projects\\BrokenBuild\\BrokenBuild\.vcxproj') 'The fix was not verified by rebuilding BrokenBuild.'
        Assert ((Get-Content $scale.File -Raw) -match 'return\s+count\s*\*\s*7') 'scale.cpp does not return count * 7.'
        $card = @(Get-Cards $vs | Where-Object { $_.Heading -match 'scale\.cpp' })[0]
        Assert ($null -ne $card -and $card.Status -match [regex]::Escape((T 'Resolved'))) ('The scale.cpp card is not resolved: ' + $card.Status)
        $other = @(Get-Cards $vs | Where-Object { $_.Heading -match 'combine\.cpp' })
        Assert ($other.Count -eq 1) 'The other error of the build is not listed with the fixed one.'
        Assert (Test-SameAsFixture $vs 'BrokenBuild' 'combine.cpp') 'The fix of scale.cpp also changed combine.cpp.'
    } finally {
        Close-LightBulb $vs
        Close-Document $vs $scale.File
        Restore-Fixture $vs 'BrokenBuild' @('scale.cpp', 'combine.cpp')
    }
    'Fixed from the light bulb: scale.cpp returns count * 7, verified by a BrokenBuild rebuild; combine.cpp untouched and still listed.'
}

Add-Scenario 109 'Ampoule : correction d''un avertissement (C4244)' -Ai {
    param($vs)
    Restore-Fixture $vs 'WarningBuild' @('warnings.cpp')
    Invoke-ProjectBuild $vs 'WarningBuild'
    $file = Join-Path $vs.Workspace 'projects\WarningBuild\warnings.cpp'
    Close-Document $vs $file
    $vs.Dte.ItemOperations.OpenFile($file) | Out-Null
    Wait-Until { $null -ne $vs.Dte.ActiveDocument -and $vs.Dte.ActiveDocument.FullName -eq $file } 20 'warnings.cpp was not opened.'
    $line = (Select-String -Path $file -Pattern 'int count = preciseCount' | Select-Object -First 1).LineNumber
    try {
        $items = @(Open-LightBulb $vs $line)
        $names = ($items | ForEach-Object { $_.Current.Name }) -join ' / '
        Assert ($items.Count -eq 1 -and $names -match 'C4244') ('Expected one C4244 entry, found: ' + $names)
        $mark = Get-LogMark
        $invoke = $null
        if ($items[0].TryGetCurrentPattern([Windows.Automation.InvokePattern]::Pattern, [ref]$invoke)) { $invoke.Invoke() }
        else {
            $items[0].GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select()
            [Windows.Forms.SendKeys]::SendWait('{ENTER}')
        }
        $null = Wait-Operation $vs $mark 'FixWarningFromEditorAsync' 600
        $log = Read-LogFrom $mark
        Assert ($log -match 'Operation completed: FixWarningFromEditorAsync') 'The warning fix started from the light bulb did not complete.'
        Assert ($log -match 'Build started for projects\\WarningBuild\\WarningBuild\.vcxproj') 'The fix was not verified by rebuilding WarningBuild.'
        $source = Get-Content $file -Raw
        Assert ($source -match 'static_cast\s*<\s*int\s*>|\(int\)|int\s*\(|std::trunc') ('The conversion does not keep rounding toward zero: ' + $source)
        Assert-WarningsNotSilenced $vs
        $card = @(Get-Cards $vs | Where-Object { $_.Heading -match 'C4244' })[0]
        Assert ($null -ne $card -and $card.Status -match [regex]::Escape((T 'Resolved'))) ('The C4244 card is not resolved: ' + $card.Status)
        Assert (@(Get-Cards $vs | Where-Object { $_.Heading -match 'C4100' }).Count -eq 1) 'The other warning of the build is not listed with the fixed one.'
    } finally {
        Close-LightBulb $vs
        Close-Document $vs $file
        Restore-Fixture $vs 'WarningBuild' @('warnings.cpp')
    }
    "One C4244 entry on the conversion line; fixed from the light bulb with an explicit truncation, verified by a WarningBuild rebuild; C4100 still listed."
}

# A model the CLI refuses: CppPilot explains it in its language and offers a way out, answered No.
function Test-RefusedModel($vs, [string]$provider, [string]$model, [string]$message, [string[]]$offers, [string[]]$rawErrors) {
    $preferences = Read-Preferences
    if ($preferences.CloudEnabled) {
        return [pscustomobject]@{ Status = 'Non testé'; Detail = 'CppPilot Cloud choisit le modèle : désactiver Cloud.' }
    }
    $active = if ($preferences.AgentProvider) { [string]$preferences.AgentProvider } else { 'Codex' }
    if ($active -ne $provider) {
        return [pscustomobject]@{ Status = 'Non testé'; Detail = "Nécessite -Provider $provider." }
    }
    $modelKey = if ($provider -eq 'Claude') { 'ClaudeModel' } else { 'CodexModel' }
    $previousModel = [string]$preferences.$modelKey
    Update-Preferences @{ $modelKey = $model }
    try {
        Invoke-ProjectBuild $vs 'BrokenBuild'
        $mark = Get-LogMark
        Invoke-CppPilotCommand $vs 0x010B
        Wait-Log $mark 'Operation completed: OpenErrorFixPickerAsync' 60
        $card = @(Get-Cards $vs | Where-Object { $_.Heading -match '^C2065' })[0]
        Assert ($null -ne $card) 'No C2065 card to fix.'
        $mark = Get-LogMark
        $started = Get-Date
        Invoke-Element $card.FixButton
        $expected = (T $message) -replace '\{0\}.*$', ''
        $script:refusalDialog = $null
        $noNames = 'No', '&No', 'Non', '&Non', 'Nein', '&Nein'
        Wait-Until {
            foreach ($window in (Get-DialogWindows $vs)) {
                $text = ''
                try { $text = ((@($window.FindAll('Descendants', (New-Object Windows.Automation.PropertyCondition($A::ControlTypeProperty, [Windows.Automation.ControlType]::Text)))) | ForEach-Object { $_.Current.Name }) -join "`n") } catch { }
                if (-not $text.Contains($expected)) { continue }
                $no = $null
                $names = [Windows.Automation.Condition[]]@($noNames | ForEach-Object { New-Object Windows.Automation.PropertyCondition($A::NameProperty, $_) })
                $both = [Windows.Automation.Condition[]]@(
                    (New-Object Windows.Automation.PropertyCondition($A::ControlTypeProperty, [Windows.Automation.ControlType]::Button)),
                    (New-Object Windows.Automation.OrCondition(, $names)))
                try { $no = $window.FindFirst('Descendants', (New-Object Windows.Automation.AndCondition(, $both))) } catch { }
                if ($null -ne $no) { $script:refusalDialog = $text; Invoke-Element $no; return $true }
            }
            # Visual Studio 2019 shows a Win32 message box that UI Automation can take minutes to see.
            if (((Get-Date) - $started).TotalSeconds -gt 90 -and [CppPilot.ManualScenarios.VisualStudioAutomation]::ClickDialogButton($vs.Process.Id, 7)) {
                $script:refusalDialog = '(Win32 message box, text not read)'; return $true
            }
            $false
        } 180 ('CppPilot did not explain the refused model: ' + $expected)
        $offer = @($offers | Where-Object { $script:refusalDialog.Contains(((T $_) -replace '\{0\}.*$', '')) })[0]
        Assert ($script:refusalDialog -like '(Win32*' -or $null -ne $offer) ('The message offers neither of: ' + ($offers -join ' | ') + "`n" + $script:refusalDialog)
        $null = Wait-Operation $vs $mark 'FixSelectedDiagnosticAsync' 120 'Deny'
        $log = Read-LogFrom $mark
        Assert ($log -match 'Operation failed: FixSelectedDiagnosticAsync') 'The fix did not fail although the model is refused.'
        Wait-Until { (Get-WindowText $vs).Contains($expected) } 30 ('The tool window does not explain the refused model: ' + $expected)
        $text = Get-WindowText $vs
        foreach ($raw in $rawErrors) { Assert (-not $text.Contains($raw)) ('The tool window still shows the raw error: ' + $raw) }
        $seconds = [Math]::Round(((Get-Date) - $started).TotalSeconds)
        "Model $model refused by $provider explained after $seconds s; offer: $offer (declined); no raw error."
    } finally {
        Update-Preferences @{ $modelKey = $previousModel }
    }
}

Add-Scenario 110 'Modèle refusé par Codex : message et offre de mise à jour' -Ai {
    param($vs)
    Test-RefusedModel $vs 'Codex' 'gpt-cpppilot-missing' `
        'Codex refused the model {0}: your account cannot use it with this version of Codex CLI. Choose another model in AI CLI Settings, or update Codex CLI.' `
        @("Download Codex {0} from OpenAI's GitHub releases (about {1} MB)? CppPilot verifies every file against its expected checksum and runs no installer.",
          'Open AI CLI Settings to choose another model?') `
        @('model_not_found', 'is not supported when using Codex')
}

Add-Scenario 111 'Modèle refusé par Claude Code : message et paramètres' -Ai {
    param($vs)
    Test-RefusedModel $vs 'Claude' 'claude-cpppilot-missing' `
        'Claude Code refused the model {0}: it does not exist or your account cannot use it. Choose another model in AI CLI Settings, or update Claude Code with claude update.' `
        @('Open AI CLI Settings to choose another model?') `
        @("There's an issue with the selected model")
}

# ---------------------------------------------------------------- activity cards
# The cards CppPilot shows for the CLI's tool calls: collapsed expanders named "<provider>: <title>".
function Get-ActivityCards($vs) {
    $condition = New-Object Windows.Automation.PropertyCondition($A::IsExpandCollapsePatternAvailableProperty, $true)
    return @((Get-Window $vs).FindAll('Descendants', $condition) | Where-Object { $_.Current.Name -match '^(Codex|Claude): ' })
}

Add-Scenario 97 "Cartes d'activité de l'IA dans le chat" -Ai {
    param($vs)
    $unavailable = Test-ChatUnavailable
    if ($unavailable) { return $unavailable }
    $provider = (Read-Preferences).AgentProvider
    if (-not $provider) { $provider = 'Codex' }
    $mark = Get-LogMark
    Send-ChatMessage $vs -New ('Read the file projects\BrokenBuild\scale.cpp (with a shell command such as Get-Content, or your file reading tool) ' +
        'and reply with only the name of the function it defines. Do not modify any file and do not build.')
    $null = Wait-ChatEnd $vs $mark 'Allow until this request ends'
    $titles = 'Review Git changes', 'Run validation', 'Search files', 'Read files', 'Inspect workspace', 'Run command', 'Update files', 'Use tool' | ForEach-Object { T $_ }
    $cards = Get-ActivityCards $vs
    Assert ($cards.Count -gt 0) ('The chat shows no activity card: ' + (Get-LastReply $vs))
    foreach ($card in $cards) {
        $name = $card.Current.Name
        Assert ($name.StartsWith($provider + ': ')) ("An activity card names another provider: $name")
        Assert ($titles -contains $name.Substring($provider.Length + 2)) ("An activity card has an untranslated or unknown title: $name")
        $state = $card.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Current.ExpandCollapseState
        Assert ($state -eq 'Collapsed') ("The activity card $name is not collapsed: $state")
    }
    $text = New-Object Windows.Automation.PropertyCondition($A::ControlTypeProperty, [Windows.Automation.ControlType]::Text)
    $card = $cards | Where-Object { @($_.FindAll('Descendants', $text) | Where-Object { $_.Current.Name -match 'scale\.cpp' }).Count -gt 0 } | Select-Object -First 1
    Assert ($null -ne $card) ('No activity card names scale.cpp: ' + (($cards | ForEach-Object { $_.Current.Name }) -join '; '))
    $name = $card.Current.Name
    Assert (@($card.FindAll('Descendants', $text) | Where-Object { $_.Current.Name -eq $provider }).Count -gt 0) ("The card $name does not show the provider name.")
    $details = New-Object Windows.Automation.PropertyCondition($A::NameProperty, (T 'Activity details'))
    $pattern = $card.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern)
    $pattern.Expand()
    Wait-Until { $null -ne $card.FindFirst('Descendants', $details) } 10 "Expanding $name did not show its details."
    $box = $card.FindFirst('Descendants', $details)
    $value = $box.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).Current
    Assert ($value.IsReadOnly) 'The activity details can be edited.'
    Assert ($value.Value -match 'scale\.cpp') ('The activity details do not show the command or tool input: ' + $value.Value)
    # Copy: select the details and press Ctrl+C. The clipboard is shared with the user's session.
    $previous = [Windows.Forms.Clipboard]::GetText()
    try {
        [Windows.Forms.Clipboard]::Clear()
        $box.SetFocus()
        Start-Sleep -Milliseconds 300
        $focused = [Windows.Automation.AutomationElement]::FocusedElement
        $range = $box.GetCurrentPattern([Windows.Automation.TextPattern]::Pattern).DocumentRange
        $range.Select()
        $selected = ($box.GetCurrentPattern([Windows.Automation.TextPattern]::Pattern).GetSelection() | ForEach-Object { $_.GetText(-1) }) -join ''
        [Windows.Forms.SendKeys]::SendWait('^c')
        $viaKeys = $true
        try { Wait-Until { [Windows.Forms.Clipboard]::GetText() -eq $value.Value } 3 'x' } catch { $viaKeys = $false }
        $viaCommand = $false
        if (-not $viaKeys) {
            try { $vs.Dte.ExecuteCommand('Edit.Copy') } catch { }
            try { Wait-Until { [Windows.Forms.Clipboard]::GetText() -eq $value.Value } 3 'x'; $viaCommand = $true } catch { }
        }
        Assert $viaKeys ("Ctrl+C did not copy the activity details (focus: $($focused.Current.Name) / $($focused.Current.ControlType.ProgrammaticName); selected: $($selected.Length) chars; Edit.Copy: $viaCommand; foreground: $([CppPilot.ManualScenarios.VisualStudioAutomation]::GetForegroundProcessId()) vs $($vs.Process.Id)).")
    } finally { if ($previous) { [Windows.Forms.Clipboard]::SetText($previous) } else { [Windows.Forms.Clipboard]::Clear() } }
    $pattern.Collapse()
    Wait-Until { $pattern.Current.ExpandCollapseState -eq 'Collapsed' -and ($null -eq ($found = $card.FindFirst('Descendants', $details)) -or $found.Current.IsOffscreen) } 10 "$name did not collapse."
    "$($cards.Count) collapsed card(s) named after $provider with a translated title; ""$name"" names scale.cpp, expands to read-only details ($($value.Value)) that copy, and collapses."
}

# ---------------------------------------------------------------- run
$Scenario =@($Scenario | ForEach-Object { $_ -split ',' } | Where-Object { $_ })
# Screenshots are taken by their own scenarios, which call the AI CLI for real results.
$candidates = @($scenarios | Where-Object { $_.Screenshot -eq [bool]$Screenshots })
if ($Screenshots) { $IncludeAi = $true; New-Item -ItemType Directory -Force -Path $Screenshots | Out-Null }
$selected = if ($Scenario -contains 'all') { $candidates } else { $candidates | Where-Object { $Scenario -contains [string]$_.Number } }
[CppPilot.ManualScenarios.RetryMessageFilter]::Register()
if ($Provider) { Update-Preferences @{ AgentProvider = $Provider; AgentProviderSelected = $true } }
if ($Language) { Update-Preferences @{ UiLanguage = $Language } }
if ($WithoutCloud) { Update-Preferences @{ CloudEnabled = $false } }
# Persistent permissions name local folders: none are shown in screenshots. Like every
# preference, they are restored at the end.
if ($Screenshots) { Update-Preferences @{ PersistentPermissions = @() } }
$activeProvider = (Read-Preferences).AgentProvider
if (-not $activeProvider) { $activeProvider = 'Codex' }
$cliVersion = try { [string](& $(if ($activeProvider -eq 'Claude') { 'claude' } else { 'codex' }) --version 2>$null | Select-Object -First 1) } catch { 'introuvable' }
Write-Step "AI CLI: $activeProvider ($cliVersion)"
$workspace = New-Workspace
Initialize-GitWorkspace $workspace
Write-Step "Workspace: $workspace"
Write-Step 'Starting the experimental instance (do not type until the run ends)'
if ($Theme -and $VisualStudio -ne '2019') { Set-ThemeSettingsFile $Theme }
try { $vs = Start-Instance $workspace }
catch {
    # The run has not started: put back what it changed before it fails.
    if ($Theme -and $VisualStudio -ne '2019') { Restore-ThemeSettingsFile }
    [CppPilot.ManualScenarios.RetryMessageFilter]::Revoke()
    Restore-Preferences
    throw
}
$script:previousTheme = $null
$script:labelLanguage = $localizer.GetMethod('ResolveLanguage', $flags).Invoke($null, @([int]$vs.Dte.LocaleID))
# CppPilot's own language setting wins over the Visual Studio language.
if ($Language) { $script:labelLanguage = $Language }
Write-Step ("Visual Studio language: " + $script:labelLanguage)
try {
    # Inside try: the preferences are restored even when the theme cannot be set.
    if ($Theme -and $VisualStudio -eq '2019') {
        $script:previousTheme = Set-OptionsTheme $vs $Theme
        Write-Step "Color theme: $Theme (was $($script:previousTheme))"
    }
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
    [void]$report.AppendLine('- Visual Studio : ' + $vs.Dte.Version + ' (' + $script:labelLanguage + ')')
    [void]$report.AppendLine('- CppPilot : ' + (Get-Item $library).VersionInfo.FileVersion)
    [void]$report.AppendLine('- Fournisseur et version du CLI : ' + $activeProvider + ' (' + $cliVersion + ')')
    [void]$report.AppendLine('- Copie de travail : ' + $workspace).AppendLine()
    [void]$report.AppendLine('| # | Vérification | Résultat | Observation |').AppendLine('| --- | --- | --- | --- |')
    foreach ($result in ($results | Sort-Object Number)) {
        [void]$report.AppendLine(('| {0} | {1} | {2} | {3} |' -f $result.Number, $result.Title, $result.Status, ($result.Detail -replace '\|', '/' -replace '\r?\n', ' ')))
    }
    $reportPath = Join-Path $workspace 'RESULTATS-auto.md'
    [IO.File]::WriteAllText($reportPath, $report.ToString(), (New-Object Text.UTF8Encoding $false))
    Write-Step "Report: $reportPath"
    if (-not $KeepOpen) {
        try { if ($vs.Dte.Debugger.CurrentMode -ne 1) { $vs.Dte.Debugger.Stop($true) }; $vs.Dte.Quit() } catch { }
        # A dialog left open blocks Quit; an instance still running could save its preferences
        # after they are restored.
        if (-not $vs.Process.WaitForExit(60000)) { Stop-Process -Id $vs.Process.Id -Force -ErrorAction SilentlyContinue; $vs.Process.WaitForExit(10000) | Out-Null }
    }
    if ($script:previousTheme -and -not $KeepOpen) {
        # Visual Studio 2019 keeps the theme: put the previous one back in a new instance.
        $restore = $script:previousTheme
        if ($restore -ne $Theme) {
            try {
                $vs = Start-Instance $workspace
                $null = Set-OptionsTheme $vs $restore
                $vs.Dte.Quit()
                if (-not $vs.Process.WaitForExit(60000)) { Stop-Process -Id $vs.Process.Id -Force -ErrorAction SilentlyContinue }
            } catch { Write-Host ('    The previous color theme could not be restored: ' + $_.Exception.Message) }
        }
    }
    if ($Theme -and $VisualStudio -ne '2019') { Restore-ThemeSettingsFile }
    [CppPilot.ManualScenarios.RetryMessageFilter]::Revoke()
    Restore-Preferences
}
$failed = @($results | Where-Object Status -eq 'Échec').Count
Write-Step ("{0} réussi(s), {1} échec(s), {2} non testé(s)" -f @($results | Where-Object Status -eq 'Réussi').Count, $failed, @($results | Where-Object Status -eq 'Non testé').Count)
exit ([int]($failed -gt 0))
