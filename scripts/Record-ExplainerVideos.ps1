param(
    # Videos to film.
    [ValidateSet('lnk2019', 'c1083', 'lnk2038', 'c2065', 'lnk1104', 'lnk2005', 'lnk2001', 'c1010', 'c3861', 'c2039', 'c2280', 'c2512', 'c2440', 'c2664', 'c2259', 'c2143', 'c2011', 'c2027', 'c2061', 'c2084', 'c4996', 'c2001', 'c4430', 'c4244', 'lnk1120', 'lnk1112', 'c4267', 'msb3073', 'msb8020', 'fixall', 'analysis', 'review', 'crash', 'dump', 'speedup', 'upgrade', 'pch')]
    [string[]]$Video = @('lnk2019', 'c1083', 'lnk2038', 'c2065', 'lnk1104', 'lnk2005', 'lnk2001', 'c1010', 'c3861', 'c2039', 'c2280', 'c2512', 'c2440', 'c2664', 'c2259', 'c2143', 'c2011', 'c2027', 'c2061', 'c2084', 'c4996', 'c2001', 'c4430', 'c4244', 'lnk1120', 'lnk1112', 'c4267', 'msb3073', 'msb8020', 'fixall', 'analysis', 'review', 'crash', 'dump', 'speedup', 'upgrade', 'pch'),
    # manual: the fix done by hand in Visual Studio. cpppilot: the same error fixed by CppPilot.
    [ValidateSet('manual', 'cpppilot')]
    [string[]]$Part = @('manual', 'cpppilot'),
    # Where takes (MKV + markers JSON) are written.
    [string]$OutputPath = (Join-Path (Split-Path -Parent $PSScriptRoot) 'artifacts\explainer-videos\vs\takes'),
    # AI CLI used by CppPilot for the cpppilot part; the previous choice is restored at the end.
    [ValidateSet('', 'Codex', 'Claude')]
    [string]$Provider = '',
    # Size of the Visual Studio window, which is also the size of the video.
    [int]$Width = 1600,
    [int]$Height = 900,
    # Drive Visual Studio without recording, to rehearse a take.
    [switch]$NoRecord,
    # Leave the instance open after the last take, to inspect it.
    [switch]$KeepOpen
)

# Films the explainer videos in a Visual Studio 2026 experimental instance, in English, with
# the real mouse pointer. Each take opens a fresh copy of a demo of tests/manual/ExplainerVideos,
# records the window with FFmpeg and writes <video>-<part>.mkv with <video>-<part>.json, the
# times of the steps used by ExplainerVideos/compose.py to cut and narrate.
# CppPilot must already be installed in the experimental instance (Test-ManualScenarios.ps1
# installs it). The instance takes the mouse and the keyboard: do not touch them while it runs.
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.GetApartmentState() -ne 'STA') {
    $arguments = @('-NoProfile', '-STA', '-ExecutionPolicy', 'Bypass', '-File', $PSCommandPath)
    foreach ($entry in $PSBoundParameters.GetEnumerator()) {
        if ($entry.Value -is [switch]) { if ($entry.Value) { $arguments += '-' + $entry.Key } }
        else { $arguments += '-' + $entry.Key; $arguments += ($entry.Value -join ',') }
    }
    & powershell.exe @arguments
    exit $LASTEXITCODE
}
# Lists arrive comma-joined through -File.
$Video = @($Video | ForEach-Object { $_ -split ',' } | Where-Object { $_ })
$Part = @($Part | ForEach-Object { $_ -split ',' } | Where-Object { $_ })

$repositoryRoot = Split-Path -Parent $PSScriptRoot
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Windows.Forms, System.Drawing
Add-Type -Path (Join-Path $PSScriptRoot 'ManualScenarios\VisualStudioAutomation.cs') -ReferencedAssemblies UIAutomationClient, UIAutomationTypes, System.Drawing
Add-Type -Path (Join-Path $PSScriptRoot 'ExplainerVideos\Pointer.cs')
[CppPilot.ManualScenarios.VisualStudioAutomation]::EnableDpiAwareness()
$A = [Windows.Automation.AutomationElement]
$CT = [Windows.Automation.ControlType]
$Pointer = [CppPilot.ExplainerVideos.Pointer]
$CommandSet = '{C5C49E45-18C6-4CFA-9BB7-C2E7B46F8FA6}'

function Write-Step([string]$text) { Write-Host ('[' + (Get-Date -Format 'HH:mm:ss') + '] ' + $text) }
function Assert([bool]$condition, [string]$message) { if (-not $condition) { throw $message } }
function Wait-Until([scriptblock]$test, [int]$seconds, [string]$message) {
    $timer = [Diagnostics.Stopwatch]::StartNew()
    while ($timer.Elapsed.TotalSeconds -lt $seconds) {
        $value = & $test
        if ($value) { return $value }
        Start-Sleep -Milliseconds 250
    }
    throw $message
}

$vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$devenv = & $vswhere -version '[18.0,19.0)' -property productPath | Select-Object -First 1
Assert (-not [string]::IsNullOrWhiteSpace($devenv)) 'Visual Studio 2026 is not installed.'
$ffmpeg = Get-ChildItem (Join-Path $repositoryRoot 'artifacts\video-tools\imageio_ffmpeg\binaries') -Filter 'ffmpeg*.exe' -ErrorAction SilentlyContinue | Select-Object -First 1
Assert ($NoRecord -or $null -ne $ffmpeg) 'FFmpeg was not found under artifacts\video-tools (pip install --target artifacts\video-tools imageio-ffmpeg).'
$running = @(Get-CimInstance Win32_Process -Filter "Name='devenv.exe'" | Where-Object { $_.CommandLine -match '/rootsuffix\s+Exp' })
Assert ($running.Count -eq 0) 'Close every Visual Studio experimental instance first.'

# ---------------------------------------------------------------- shared CppPilot files
# Shared with the user's own Visual Studio: saved now, restored at the end.
$cppPilotData = Join-Path $env:LOCALAPPDATA 'CppPilot'
$preferencesPath = Join-Path $cppPilotData 'preferences.json'
$sharedFiles = @($preferencesPath) + @('chat-history.json', 'chat-history.json.bak' | ForEach-Object { Join-Path $cppPilotData $_ })
$sharedBackups = @{}
# The backup also goes to disk: if a run is killed before it restores the files, the next run
# restores them from there first. A missing file is backed up as an empty marker.
$backupFolder = Join-Path $cppPilotData 'explainer-videos-backup'
if (Test-Path $backupFolder) {
    foreach ($file in $sharedFiles) {
        $copy = Join-Path $backupFolder ([IO.Path]::GetFileName($file))
        if (Test-Path ($copy + '.missing')) { if (Test-Path $file) { Remove-Item $file } }
        elseif (Test-Path $copy) { Copy-Item $copy $file -Force }
    }
    Write-Host 'Restored the CppPilot preferences left by an interrupted run.'
}
New-Item -ItemType Directory -Force -Path $backupFolder | Out-Null
foreach ($file in $sharedFiles) {
    $sharedBackups[$file] = if (Test-Path $file) { [IO.File]::ReadAllBytes($file) } else { $null }
    $copy = Join-Path $backupFolder ([IO.Path]::GetFileName($file))
    if ($null -ne $sharedBackups[$file]) { [IO.File]::WriteAllBytes($copy, $sharedBackups[$file]) } else { [IO.File]::WriteAllText($copy + '.missing', '') }
}
function Update-Preferences([hashtable]$values) {
    $preferences = if (Test-Path $preferencesPath) { Get-Content $preferencesPath -Raw -Encoding UTF8 | ConvertFrom-Json } else { New-Object psobject }
    foreach ($entry in $values.GetEnumerator()) { $preferences | Add-Member -NotePropertyName $entry.Key -NotePropertyValue $entry.Value -Force }
    [IO.File]::WriteAllText($preferencesPath, ($preferences | ConvertTo-Json -Depth 10), (New-Object Text.UTF8Encoding $false))
}
function Restore-Preferences {
    foreach ($file in $sharedFiles) {
        if ($null -ne $sharedBackups[$file]) { [IO.File]::WriteAllBytes($file, $sharedBackups[$file]) }
        elseif (Test-Path $file) { Remove-Item $file }
    }
    Remove-Item $backupFolder -Recurse -Force -ErrorAction SilentlyContinue
}
$logDirectory = Join-Path $cppPilotData 'logs'
function Get-LogPath { Join-Path $logDirectory ('cpppilot-' + [DateTime]::UtcNow.ToString('yyyyMMdd') + '.log') }
function Get-LogMark { $path = Get-LogPath; if (Test-Path $path) { (Get-Item $path).Length } else { 0 } }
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

# ---------------------------------------------------------------- recording
$script:take = $null
function Start-Take([string]$name, $vs) {
    $script:take = [pscustomobject]@{ Name = $name; Markers = New-Object Collections.Generic.List[object]; Clock = $null; Process = $null; Path = $null; Facts = [ordered]@{} }
    $rect = Get-WindowRect (Get-MainHandle $vs)
    $script:take | Add-Member Rect $rect
    if ($NoRecord) { $script:take.Clock = [Diagnostics.Stopwatch]::StartNew(); return }
    New-Item -ItemType Directory -Force -Path $OutputPath | Out-Null
    $script:take.Path = Join-Path $OutputPath ($name + '.mkv')
    $progress = Join-Path $OutputPath ($name + '.progress.txt')
    foreach ($file in $script:take.Path, $progress) { if (Test-Path $file) { Remove-Item $file } }
    # Even sizes for H.264.
    $w = $rect[2] - ($rect[2] % 2); $h = $rect[3] - ($rect[3] % 2)
    $arguments = @('-hide_banner', '-loglevel', 'error', '-f', 'gdigrab', '-framerate', '30', '-draw_mouse', '1',
        '-offset_x', $rect[0], '-offset_y', $rect[1], '-video_size', "${w}x${h}", '-i', 'desktop',
        '-c:v', 'libx264', '-preset', 'ultrafast', '-crf', '16', '-pix_fmt', 'yuv420p',
        '-progress', "`"$progress`"", "`"$($script:take.Path)`"")
    $info = New-Object Diagnostics.ProcessStartInfo
    $info.FileName = $ffmpeg.FullName
    $info.Arguments = $arguments -join ' '
    $info.UseShellExecute = $false
    $info.RedirectStandardInput = $true
    $info.CreateNoWindow = $true
    $script:take.Process = [Diagnostics.Process]::Start($info)
    # The clock starts with the first frame: FFmpeg reports its output time in the progress file.
    $start = Wait-Until {
        if (-not (Test-Path $progress)) { return $null }
        $text = Get-Content $progress -Raw -ErrorAction SilentlyContinue
        # "$text": a [string] cast of $null still passes null to a .NET method.
        $match = [regex]::Matches("$text", 'out_time_us=(\d+)') | Select-Object -Last 1
        if ($null -ne $match -and [long]$match.Groups[1].Value -gt 0) { return [long]$match.Groups[1].Value }
        $null
    } 20 'FFmpeg did not start recording.'
    $script:take.Clock = [Diagnostics.Stopwatch]::StartNew()
    $script:take | Add-Member ClockOffset ([double]$start / 1e6)
    Start-Sleep -Milliseconds 800
}
function Mark([string]$name) {
    $offset = if ($null -ne $script:take.ClockOffset) { $script:take.ClockOffset } else { 0 }
    $seconds = [Math]::Round($script:take.Clock.Elapsed.TotalSeconds + $offset, 3)
    $script:take.Markers.Add([pscustomobject]@{ name = $name; t = $seconds })
    Write-Step ("  {0,7:0.0}s  {1}" -f $seconds, $name)
}
function Stop-Take {
    if ($null -eq $script:take) { return }
    if ($null -ne $script:take.Clock) { Mark 'end' }
    if ($null -ne $script:take.Process -and -not $script:take.Process.HasExited) {
        Start-Sleep -Milliseconds 600
        $script:take.Process.StandardInput.Write('q')
        $script:take.Process.StandardInput.Close()
        if (-not $script:take.Process.WaitForExit(30000)) { $script:take.Process.Kill() }
        Remove-Item (Join-Path $OutputPath ($script:take.Name + '.progress.txt')) -ErrorAction SilentlyContinue
    }
    if (-not $NoRecord -and $null -ne $script:take.Clock) {
        $data = [ordered]@{
            name = $script:take.Name; video = [IO.Path]::GetFileName($script:take.Path)
            width = $script:take.Rect[2]; height = $script:take.Rect[3]
            recorded = (Get-Date).ToString('o'); markers = $script:take.Markers; facts = $script:take.Facts
        }
        [IO.File]::WriteAllText((Join-Path $OutputPath ($script:take.Name + '.json')), ($data | ConvertTo-Json -Depth 6), (New-Object Text.UTF8Encoding $false))
        Write-Step ('  Saved ' + $script:take.Path)
    }
}

# ---------------------------------------------------------------- Visual Studio
Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class ExplainerWindow
{
    [StructLayout(LayoutKind.Sequential)] public struct R { public int L, T, Rt, B; }
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr w, int a, out R r, int s);
    public static int[] Bounds(IntPtr w)
    {
        R r; DwmGetWindowAttribute(w, 9, out r, Marshal.SizeOf(typeof(R)));
        return new[] { r.L, r.T, r.Rt - r.L, r.B - r.T };
    }
}
'@
function Get-WindowRect([IntPtr]$handle) { [ExplainerWindow]::Bounds($handle) }

# The copy is named after the solution: Visual Studio shows the folder name as the repository.
function New-DemoCopy([string]$demo, [string]$name) {
    $source = Join-Path $repositoryRoot "tests\manual\ExplainerVideos\$demo"
    $target = Join-Path $repositoryRoot ('artifacts\explainer-videos\vs\work\' + $demo + '-' + (Get-Date -Format 'yyyyMMdd-HHmmss') + '\' + $name)
    New-Item -ItemType Directory -Force -Path (Split-Path $target) | Out-Null
    Copy-Item $source $target -Recurse
    # Prebuilt third-party libraries of a demo (vendor/<name>/<name>.vcxproj), built before the take.
    foreach ($project in Get-ChildItem (Join-Path $target 'vendor') -Filter '*.vcxproj' -Recurse -ErrorAction SilentlyContinue) {
        $msbuild = & $vswhere -latest -requires Microsoft.Component.MSBuild -find 'MSBuild\**\Bin\MSBuild.exe' | Select-Object -First 1
        & $msbuild $project.FullName /nologo /v:q /p:Configuration=Debug /p:Platform=x64 ("/p:SolutionDir=" + $target + '\') | Out-Null
        Assert ($LASTEXITCODE -eq 0) ('The demo library ' + $project.Name + ' did not build.')
    }
    # CppPilot reviews and isolates AI changes with Git.
    Set-Content -Path (Join-Path $target '.gitignore') -Encoding ASCII -Value @('build/', '.vs/', '*.user')
    & git -C $target -c core.autocrlf=false init -q -b main 2>$null | Out-Null
    & git -C $target -c user.name='CppPilot Demo' -c user.email='demo@cpppilot.invalid' -c core.autocrlf=false add -A 2>$null | Out-Null
    & git -C $target -c user.name='CppPilot Demo' -c user.email='demo@cpppilot.invalid' -c core.autocrlf=false commit -q -m 'Demo' 2>$null | Out-Null
    return $target
}

function Skip-FirstLaunch($process) {
    foreach ($window in $A::RootElement.FindAll('Children', (New-Object Windows.Automation.PropertyCondition($A::ProcessIdProperty, $process.Id)))) {
        try {
            foreach ($name in 'Not now, maybe later.', 'Start Visual Studio') {
                $element = $window.FindFirst('Descendants', (New-Object Windows.Automation.AndCondition(
                    (New-Object Windows.Automation.PropertyCondition($A::NameProperty, $name)),
                    (New-Object Windows.Automation.PropertyCondition($A::IsInvokePatternAvailableProperty, $true)))))
                if ($null -ne $element) { $element.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke(); return }
            }
        } catch { }
    }
}

function Start-Instance([string]$solution, [int]$projects) {
    $process = Start-Process -FilePath $devenv -ArgumentList @("`"$solution`"", '/rootsuffix', 'Exp', '/LCID', '1033') -PassThru
    $timer = [Diagnostics.Stopwatch]::StartNew()
    $dte = $null
    while ($null -eq $dte -and $timer.Elapsed.TotalSeconds -lt 180) {
        Start-Sleep -Milliseconds 500
        Skip-FirstLaunch $process
        $dte = [CppPilot.ManualScenarios.VisualStudioAutomation]::FindDte($process.Id)
    }
    Assert ($null -ne $dte) 'Visual Studio did not register its automation object.'
    Write-Step ('  Visual Studio started in {0:0}s' -f $timer.Elapsed.TotalSeconds)
    $ready = $false
    while (-not $ready -and $timer.Elapsed.TotalSeconds -lt 240) {
        try { $null = $dte.Commands.Item($CommandSet, 0x010A); $ready = $dte.Solution.Projects.Count -ge $projects } catch { }
        if (-not $ready) { Start-Sleep -Seconds 1 }
    }
    Assert $ready 'The demo solution or CppPilot did not load. Is CppPilot installed in the experimental instance?'
    Write-Step ('  Solution and CppPilot loaded in {0:0}s' -f $timer.Elapsed.TotalSeconds)
    $vs = [pscustomobject]@{ Process = $process; Dte = $dte; Folder = Split-Path $solution }
    # Let the IDE settle (background scans, info bars) before arranging the layout.
    Start-Sleep -Seconds 6
    return $vs
}

function Stop-Instance($vs) {
    try { $vs.Dte.Quit() } catch { }
    if (-not $vs.Process.WaitForExit(60000)) { Stop-Process -Id $vs.Process.Id -Force -ErrorAction SilentlyContinue; $vs.Process.WaitForExit(10000) | Out-Null }
}

# Same layout for every take: window against the top right corner of the screen, so that
# context menus opened near its right edge open leftward and stay in the video; every
# document closed, Solution Explorer and the Error List visible, the CppPilot window closed.
function Set-Layout($vs, [string[]]$open) {
    # A floating CppPilot window saved maximized can become the process main window: close it
    # first, and size the IDE frame DTE names.
    for ($i = $vs.Dte.Windows.Count; $i -ge 1; $i--) {
        try { $window = $vs.Dte.Windows.Item($i); if ($window.Caption -like 'CppPilot*') { $window.Close() } } catch { }
    }
    Start-Sleep -Milliseconds 800
    $vs.Process.Refresh()
    $handle = Get-MainHandle $vs
    [CppPilot.ManualScenarios.VisualStudioAutomation]::PrepareWindow($handle, $Width, $Height)
    # The visible frame is smaller than the window (invisible resize borders): make it the video size.
    Start-Sleep -Milliseconds 300
    $visible = Get-WindowRect $handle
    $outerWidth = 2 * $Width - $visible[2]
    $outerHeight = 2 * $Height - $visible[3]
    $border = $visible[0]
    $screen = [Windows.Forms.Screen]::PrimaryScreen.Bounds
    [CppPilot.ManualScenarios.VisualStudioAutomation]::PrepareWindow($handle, $outerWidth, $outerHeight)
    [CppPilot.ManualScenarios.VisualStudioAutomation]::PlaceWindow($handle, $screen.Right - $Width - $border, 0, $outerWidth, $outerHeight)
    Start-Sleep -Milliseconds 300
    $visible = Get-WindowRect $handle
    Assert ($visible[2] -eq $Width -and $visible[3] -eq $Height) ("The Visual Studio window is {0}x{1} instead of {2}x{3}." -f $visible[2], $visible[3], $Width, $Height)
    try { $vs.Dte.ExecuteCommand('Window.CloseAllDocuments') } catch { }
    # A source file changed by CppPilot reloads silently instead of asking.
    try { $vs.Dte.Properties('Environment', 'Documents').Item('AutoloadExternalChanges').Value = $true } catch { }
    foreach ($caption in 'CppPilot', 'Output') {
        for ($i = $vs.Dte.Windows.Count; $i -ge 1; $i--) {
            try { $window = $vs.Dte.Windows.Item($i); if ($window.Caption -like "$caption*") { $window.Close() } } catch { }
        }
    }
    Close-CppPilotWindows $vs
    $vs.Dte.ExecuteCommand('View.SolutionExplorer')
    $vs.Dte.ExecuteCommand('View.ErrorList')
    foreach ($file in $open) { $null = $vs.Dte.ItemOperations.OpenFile((Join-Path $vs.Folder $file)) }
    Start-Sleep -Seconds 2
    $rect = Get-WindowRect (Get-MainHandle $vs)
    $Pointer::MoveTo([int]($rect[0] + $rect[2] * 0.55), [int]($rect[1] + $rect[3] * 0.45), 0)
    Start-Sleep -Seconds 1
}

# A floating CppPilot window remembered by the instance would cover the scene. Shift+Esc
# closes the active tool window when the automation object cannot.
function Close-CppPilotWindows($vs) {
    for ($attempt = 0; $attempt -lt 3; $attempt++) {
        $open = @(Get-Windows $vs | Where-Object { $_.Current.Name -like 'CppPilot*' })
        if ($open.Count -eq 0) { return }
        foreach ($window in $open) {
            try { $window.SetFocus(); Start-Sleep -Milliseconds 400; Press Escape @('Shift'); Start-Sleep -Milliseconds 600 } catch { }
        }
    }
    Assert (@(Get-Windows $vs | Where-Object { $_.Current.Name -like 'CppPilot*' }).Count -eq 0) 'A floating CppPilot window could not be closed.'
}

# ---------------------------------------------------------------- UI elements
# The IDE frame. Process.MainWindowHandle can name a tooltip or a floating tool window instead.
function Get-MainHandle($vs) {
    $vs.Process.Refresh()
    $condition = New-Object Windows.Automation.PropertyCondition($A::ProcessIdProperty, $vs.Process.Id)
    foreach ($window in $A::RootElement.FindAll('Children', $condition)) {
        try { if ($window.Current.Name -like '*Microsoft Visual Studio*') { return [IntPtr]$window.Current.NativeWindowHandle } } catch { }
    }
    return $vs.Process.MainWindowHandle
}
function Get-Main($vs) { $A::FromHandle((Get-MainHandle $vs)) }
# Windows of the instance other than the main window: popup menus, dialogs, floating tool
# windows. UI Automation shows owned windows under their owner, so walk the window tree.
function Get-Windows($vs) {
    $vs.Process.Refresh()
    $mainHandle = Get-MainHandle $vs
    $windowType = New-Object Windows.Automation.PropertyCondition($A::ControlTypeProperty, $CT::Window)
    $found = New-Object Collections.Generic.List[object]
    $pending = New-Object Collections.Generic.Queue[object]
    foreach ($window in $A::RootElement.FindAll('Children', (New-Object Windows.Automation.PropertyCondition($A::ProcessIdProperty, $vs.Process.Id)))) { $pending.Enqueue($window) }
    while ($pending.Count -gt 0) {
        $window = $pending.Dequeue()
        try {
            if ([IntPtr]$window.Current.NativeWindowHandle -ne $mainHandle) { $found.Add($window) }
            foreach ($owned in $window.FindAll('Children', $windowType)) { $pending.Enqueue($owned) }
        } catch { }
    }
    return $found.ToArray()
}
function New-Condition([string]$name, $type, [string]$id) {
    $parts = @()
    if ($name) { $parts += New-Object Windows.Automation.PropertyCondition($A::NameProperty, $name) }
    if ($type) { $parts += New-Object Windows.Automation.PropertyCondition($A::ControlTypeProperty, $type) }
    if ($id) { $parts += New-Object Windows.Automation.PropertyCondition($A::AutomationIdProperty, $id) }
    if ($parts.Count -eq 1) { return $parts[0] }
    return New-Object Windows.Automation.AndCondition([Windows.Automation.Condition[]]$parts)
}
function Test-Visible($element) {
    try { return -not $element.Current.IsOffscreen -and $element.Current.BoundingRectangle.Width -gt 0 } catch { return $false }
}
# Waits for an element anywhere in the instance (main window first, then popups and dialogs).
function Find-Element($vs, [string]$name, $type = $null, [string]$id = '', [int]$seconds = 15, $root = $null) {
    $condition = New-Condition $name $type $id
    Wait-Until {
        $roots = if ($null -ne $root) { @($root) } else { @(Get-Windows $vs) + @(Get-Main $vs) }
        foreach ($candidate in $roots) {
            try {
                foreach ($element in $candidate.FindAll('Descendants', $condition)) { if (Test-Visible $element) { return $element } }
            } catch { }
        }
        $null
    } $seconds ("Not found: '$name' $id")
}
# Waits for an element whose name matches a regular expression.
function Find-Matching($vs, [string]$pattern, $type, [int]$seconds = 15, $root = $null) {
    $condition = New-Object Windows.Automation.PropertyCondition($A::ControlTypeProperty, $type)
    Wait-Until {
        $roots = if ($null -ne $root) { @($root) } else { @(Get-Windows $vs) + @(Get-Main $vs) }
        foreach ($candidate in $roots) {
            try {
                foreach ($element in $candidate.FindAll('Descendants', $condition)) {
                    if ($element.Current.Name -match $pattern -and (Test-Visible $element)) { return $element }
                }
            } catch { }
        }
        $null
    } $seconds ("Nothing matches /$pattern/")
}

function Get-Center($element, [double]$x = 0.5) {
    $r = $element.Current.BoundingRectangle
    return @([int]($r.Left + [Math]::Min($r.Width * $x, 400)), [int]($r.Top + $r.Height / 2))
}
# -VerticalFirst goes straight down before going sideways, so the pointer stays inside an open
# menu instead of crossing the menu bar, which would switch to another menu.
function Move-PointerTo($element, [double]$x = 0.5, [int]$pause = 250, [switch]$VerticalFirst) {
    $p = Get-Center $element $x
    if ($VerticalFirst) {
        $now = $Pointer::Position()
        $Pointer::MoveTo($now[0], $p[1], $Pointer::TravelTime($now[0], $p[1]))
    }
    $Pointer::MoveTo($p[0], $p[1], $Pointer::TravelTime($p[0], $p[1]))
    # Toolbars and lists can move while the pointer travels: follow the element.
    $q = Get-Center $element $x
    if ([Math]::Abs($q[0] - $p[0]) + [Math]::Abs($q[1] - $p[1]) -gt 3) { $Pointer::MoveTo($q[0], $q[1], 200) }
    Start-Sleep -Milliseconds $pause
}
function Invoke-Click($element, [switch]$Right, [switch]$Double, [double]$x = 0.5, [int]$after = 400, [switch]$VerticalFirst) {
    Move-PointerTo $element $x -VerticalFirst:$VerticalFirst
    if ($Right) { $Pointer::RightClick() } elseif ($Double) { $Pointer::DoubleClick() } else { $Pointer::Click() }
    Start-Sleep -Milliseconds $after
}
# Opens a menu path from the main menu bar, such as 'Build', 'Build Solution'.
function Invoke-Menu($vs, [string[]]$path) {
    $menuBar = (Get-Main $vs).FindFirst('Descendants', (New-Condition '' $CT::MenuBar ''))
    $item = Find-Element $vs $path[0] $CT::MenuItem -root $menuBar
    Invoke-Click $item -after 500
    for ($i = 1; $i -lt $path.Count; $i++) {
        $item = Find-Element $vs $path[$i] $CT::MenuItem
        Invoke-Click $item -x 0.3 -after 500 -VerticalFirst
    }
}
# Picks an item of the context menu just opened.
function Invoke-ContextItem($vs, [string]$name) {
    $item = Find-Element $vs $name $CT::MenuItem
    Invoke-Click $item -x 0.3 -after 500 -VerticalFirst
}
function Press([string]$key, [string[]]$modifiers = @()) {
    $codes = @{ Enter = 0x0D; Escape = 0x1B; Tab = 0x09; End = 0x23; Home = 0x24; Down = 0x28; Up = 0x26; Left = 0x25; Right = 0x27; A = 0x41; F5 = 0x74; F7 = 0x76; Delete = 0x2E }
    $mods = @{ Ctrl = 0x11; Shift = 0x10; Alt = 0x12 }
    $Pointer::Key([uint16]$codes[$key], [uint16[]]@($modifiers | ForEach-Object { $mods[$_] }))
    Start-Sleep -Milliseconds 250
}

# ---------------------------------------------------------------- editor
# Clicks in the open document, puts the caret at a line and column, and types like a person.
# With -Replace, the characters after the caret are selected first, so the typing replaces them.
# Escape closes IntelliSense completion before the next key.
function Edit-Code($vs, [string]$file, [int]$line, [int]$column, [string]$text, [int]$Replace = 0) {
    $pane = Find-Element $vs $file $CT::Pane '' 10
    Invoke-Click $pane -x 0.4 -after 400
    $vs.Dte.ActiveDocument.Selection.MoveToLineAndOffset($line, $column)
    if ($Replace -gt 0) {
        Start-Sleep -Milliseconds 400
        $vs.Dte.ActiveDocument.Selection.MoveToLineAndOffset($line, $column + $Replace, $true)
        Start-Sleep -Milliseconds 900
    }
    Start-Sleep -Milliseconds 500
    $Pointer::Type($text, 70)
    Start-Sleep -Milliseconds 300
    Press Escape
}
function Get-DocumentText($vs) {
    $document = $vs.Dte.ActiveDocument.Object('TextDocument')
    return $document.StartPoint.CreateEditPoint().GetText($document.EndPoint)
}

# ---------------------------------------------------------------- builds
function Wait-Build($vs, [int]$seconds = 180) {
    # The build may not have started yet when this is called.
    $timer = [Diagnostics.Stopwatch]::StartNew()
    while ($vs.Dte.Solution.SolutionBuild.BuildState -ne 2 -and $timer.Elapsed.TotalSeconds -lt 5) { Start-Sleep -Milliseconds 100 }
    Wait-Until { $vs.Dte.Solution.SolutionBuild.BuildState -ne 2 } $seconds 'The build did not finish.' | Out-Null
    Start-Sleep -Milliseconds 800
    return $vs.Dte.Solution.SolutionBuild.LastBuildInfo
}
function Invoke-SolutionBuild($vs) {
    Invoke-Menu $vs 'Build', 'Build Solution'
    Mark 'build-started'
    $failures = Wait-Build $vs
    # Errors in the Error List; a success in the Output window ("Build: 1 succeeded").
    if ($failures -gt 0) { $vs.Dte.ExecuteCommand('View.ErrorList') } else { $vs.Dte.ExecuteCommand('View.Output') }
    Start-Sleep -Milliseconds 700
    return $failures
}
# The Error List row of a diagnostic code.
function Find-ErrorRow($vs, [string]$code) { Find-Matching $vs ([regex]::Escape($code)) $CT::DataItem 20 }

# ---------------------------------------------------------------- Solution Explorer
function Get-SolutionExplorer($vs) {
    $vs.Dte.ExecuteCommand('View.SolutionExplorer')
    Find-Element $vs 'Solution Explorer' $CT::Pane -seconds 10
}
function Show-AllFiles($vs) {
    $explorer = Get-SolutionExplorer $vs
    $button = Find-Element $vs 'Show All Files' $CT::Button -root $explorer
    Invoke-Click $button -after 900
}
function Find-TreeNode($vs, [string]$name) {
    $explorer = Get-SolutionExplorer $vs
    Find-Element $vs $name $CT::TreeItem -root $explorer
}
# Double-clicks a collapsed node, as a person would, to expand it.
function Open-TreeNode($vs, [string]$name) {
    $node = Find-TreeNode $vs $name
    $pattern = $null
    if ($node.TryGetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern, [ref]$pattern) -and
        $pattern.Current.ExpandCollapseState -eq 'Expanded') { return $node }
    Invoke-Click $node -Double -x 0.3 -after 700
    return $node
}
function Expand-Node($node) {
    $pattern = $null
    if ($node.TryGetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern, [ref]$pattern) -and
        $pattern.Current.ExpandCollapseState -ne 'Expanded') {
        $pattern.Expand()
        Start-Sleep -Milliseconds 500
    }
}

# ---------------------------------------------------------------- property pages
# Selects the project, then Project > Properties: the project's context menu is taller than the
# window and its Properties item would be out of the video. Solution Explorer may show the project
# under a longer name, such as "Legacy (Visual Studio 2013)" when its toolset is missing.
function Open-ProjectProperties($vs, [string]$project, [string]$label = $project) {
    $node = Find-TreeNode $vs $label
    Invoke-Click $node -x 0.3 -after 600
    $menuBar = (Get-Main $vs).FindFirst('Descendants', (New-Condition '' $CT::MenuBar ''))
    Invoke-Click (Find-Element $vs 'Project' $CT::MenuItem -root $menuBar) -after 600
    $item = Find-Matching $vs ('^(' + [regex]::Escape($project) + ' )?Properties$') $CT::MenuItem 10
    Assert ($item.Current.BoundingRectangle.Bottom -le (Get-WindowRect (Get-MainHandle $vs))[3]) 'Project > Properties is below the recorded window.'
    Invoke-Click $item -x 0.3 -after 500 -VerticalFirst
    Find-Matching $vs ('^' + [regex]::Escape($project) + ' Property Pages') $CT::Window 20
}
# The page tree is a Win32 tree view that UI Automation does not expose: Win32Tree reads it.
# A category is double-clicked to expand it; each name is looked up below the previous one.
function Select-PropertyPage($vs, $dialog, [string[]]$path) {
    $tree = $dialog.FindFirst('Descendants', (New-Object Windows.Automation.PropertyCondition($A::ClassNameProperty, 'SysTreeView32')))
    Assert ($null -ne $tree) 'The Property Pages tree was not found.'
    $handle = [IntPtr]$tree.Current.NativeWindowHandle
    $top = [int]::MinValue
    for ($i = 0; $i -lt $path.Count; $i++) {
        $rect = Wait-Until { [CppPilot.ExplainerVideos.Win32Tree]::FindVisibleItem($handle, $path[$i], $top) } 10 ("Property page not found: " + $path[$i])
        $x = [int]($rect[0] + $rect[2] / 2); $y = [int]($rect[1] + $rect[3] / 2)
        $Pointer::MoveTo($x, $y, $Pointer::TravelTime($x, $y))
        Start-Sleep -Milliseconds 250
        if ($i -lt $path.Count - 1) {
            $Pointer::DoubleClick()
            Start-Sleep -Milliseconds 700
            # The dialog remembers the last page: the category may have been expanded already,
            # and the double-click collapsed it.
            if ($null -eq [CppPilot.ExplainerVideos.Win32Tree]::FindVisibleItem($handle, $path[$i + 1], $rect[1])) { $Pointer::DoubleClick() }
        } else { $Pointer::Click() }
        Start-Sleep -Milliseconds 700
        $top = $rect[1]
    }
}
# The dialog buttons follow the Windows language: find them by control ID (OK 1, Cancel 2).
function Close-PropertyPages($vs, $dialog, [string]$button = 'OK') {
    $id = if ($button -eq 'OK') { '1' } else { '2' }
    Invoke-Click (Find-Element $vs '' $null $id 10 $dialog) -after 1200
}

# ---------------------------------------------------------------- CppPilot
function Approve-Prompts($vs) {
    foreach ($label in 'Allow until this request ends', 'Allow once') {
        $button = $null
        try { $button = (Get-Main $vs).FindFirst('Descendants', (New-Condition $label $CT::Button '')) } catch { }
        if ($null -eq $button) {
            foreach ($window in Get-Windows $vs) { try { $button = $window.FindFirst('Descendants', (New-Condition $label $CT::Button '')) } catch { }; if ($button) { break } }
        }
        if ($null -ne $button -and (Test-Visible $button)) { Mark 'permission'; Invoke-Click $button -after 600; return $true }
    }
    return $false
}
# Visual Studio asks to reload a project that changed on disk.
function Approve-Reload($vs) {
    foreach ($label in 'Reload All', 'Reload') {
        foreach ($window in Get-Windows $vs) {
            $button = $null
            try { $button = $window.FindFirst('Descendants', (New-Condition $label $CT::Button '')) } catch { }
            if ($null -ne $button -and (Test-Visible $button)) { Mark 'reload'; Invoke-Click $button -after 1500; return $true }
        }
    }
    if ([CppPilot.ManualScenarios.VisualStudioAutomation]::ClickButtonByText($vs.Process.Id, [string[]]('Reload All', 'Reload'))) { Mark 'reload'; Start-Sleep -Seconds 2; return $true }
    return $false
}
# The CppPilot window floats over the right part of Visual Studio, as in the screenshots.
function Set-CppPilotWindowPlacement($vs) {
    $floating = $null
    foreach ($window in Get-Windows $vs) { if ($window.Current.Name -like 'CppPilot*' -and $window.Current.Name -notlike 'CppPilot:*') { $floating = $window } }
    if ($null -eq $floating) {
        $button = Find-Element $vs '' $null 'PageScrollViewer' 20
        try { $button.SetFocus() } catch { }
        Start-Sleep -Milliseconds 300
        try { $vs.Dte.ExecuteCommand('Window.Float') } catch { }
        Start-Sleep -Milliseconds 700
        foreach ($window in Get-Windows $vs) { if ($window.Current.Name -like 'CppPilot*' -and $window.Current.Name -notlike 'CppPilot:*') { $floating = $window } }
    }
    if ($null -eq $floating) { Write-Step '  The CppPilot window does not float; left docked.'; return }
    $main = Get-WindowRect (Get-MainHandle $vs)
    $left = [int]($main[0] + $main[2] * 0.40)
    $top = [int]($main[1] + 70)
    [CppPilot.ManualScenarios.VisualStudioAutomation]::PlaceWindow([IntPtr]$floating.Current.NativeWindowHandle, $left, $top, [int]($main[0] + $main[2] - $left - 12), [int]($main[1] + $main[3] - $top - 34))
    Start-Sleep -Milliseconds 600
}
# Right-click on the error in the Error List, Fix with CppPilot, then Fix on its card.
# Runs the item-th command of Extensions > CppPilot > Project & Solution with the keyboard (the
# submenus leave the automation tree when the pointer moves), shows its findings, then fixes them.
function Invoke-ProjectSolutionAnalysis($vs, [int]$item, [string]$operation) {
    Mark 'intro'
    Start-Sleep -Seconds 3
    $menuBar = (Get-Main $vs).FindFirst('Descendants', (New-Condition '' $CT::MenuBar ''))
    Invoke-Click (Find-Element $vs 'Extensions' $CT::MenuItem -root $menuBar) -after 800
    $keys = @('End', 'Right', 'Down', 'Down', 'Down', 'Right') + @(1..($item - 1) | Where-Object { $_ -gt 0 } | ForEach-Object { 'Down' })
    foreach ($key in $keys) { Press $key; Start-Sleep -Milliseconds 550 }
    Start-Sleep -Milliseconds 600
    $mark = Get-LogMark
    Press Enter
    Mark 'analysis-started'
    Start-Sleep -Seconds 3
    Set-CppPilotWindowPlacement $vs
    $timer = [Diagnostics.Stopwatch]::StartNew()
    while ($timer.Elapsed.TotalSeconds -lt 900) {
        if ((Read-LogFrom $mark) -match "Operation (completed|failed|cancelled): $operation") { break }
        if (Approve-Prompts $vs) { continue }
        Start-Sleep -Milliseconds 400
    }
    $script:take.Facts['analysisOutcome'] = if ((Read-LogFrom $mark) -match "Operation completed: $operation") { 'completed' } else { 'failed' }
    Mark 'analysis-finished'
    Start-Sleep -Seconds 2
    $page = Find-Element $vs '' $null 'PageScrollViewer' 10
    Move-PointerTo $page 0.5 600
    Mark 'findings'
    for ($i = 0; $i -lt 6; $i++) { $Pointer::Scroll(-2); Start-Sleep -Milliseconds 1400 }
    Start-Sleep -Seconds 1
    $fix = Find-Element $vs '' $null 'FixReviewFindingsButton' 10
    Move-PointerTo $fix 0.5 800
    Mark 'fix-button'
    Start-Sleep -Seconds 2
    $mark = Get-LogMark
    Invoke-Click $fix -after 300
    Mark 'fix-started'
    $reloaded = $false
    $timer = [Diagnostics.Stopwatch]::StartNew()
    while ($timer.Elapsed.TotalSeconds -lt 900) {
        if ((Read-LogFrom $mark) -match 'Operation (completed|failed|cancelled): FixReviewFindingsAsync') { break }
        if (Approve-Prompts $vs) { continue }
        if (Approve-Reload $vs) { $reloaded = $true; continue }
        Start-Sleep -Milliseconds 400
    }
    $script:take.Facts['fixOutcome'] = if ((Read-LogFrom $mark) -match 'Operation completed: FixReviewFindingsAsync') { 'completed' } else { 'failed' }
    Start-Sleep -Seconds 2
    if (Approve-Reload $vs) { $reloaded = $true }
    $script:take.Facts['projectReloaded'] = $reloaded
    Mark 'fix-finished'
    Save-Changes $vs
    $page = Find-Element $vs '' $null 'PageScrollViewer' 10
    Move-PointerTo $page 0.5 600
    Mark 'result'
    Start-Sleep -Seconds 5
}
# Clicks an item of an open menu. Visual Studio rebuilds submenus as they open, so an item found a
# moment before may have no position any more: look again until the click lands.
function Invoke-OpenMenuItem($vs, [string]$pattern, [int]$after = 600, [string]$expect = '') {
    for ($attempt = 0; $attempt -lt 3; $attempt++) {
        $timer = [Diagnostics.Stopwatch]::StartNew()
        $clicked = $false
        while (-not $clicked) {
            $item = $null
            try { $item = Find-Matching $vs $pattern $CT::MenuItem 3 } catch { }
            $r = if ($item) { $item.Current.BoundingRectangle } else { $null }
            if ($r -and -not [double]::IsNaN($r.Left) -and $r.Width -gt 0 -and $r.Top -gt 0) {
                try { Invoke-Click $item -x 0.3 -after $after -VerticalFirst; $clicked = $true } catch { }
            }
            if (-not $clicked) {
                if ($timer.Elapsed.TotalSeconds -gt 10) { throw "Menu item /$pattern/ has no position." }
                Start-Sleep -Milliseconds 300
            }
        }
        if (-not $expect) { return }
        # A submenu: done once its first expected item shows.
        try { $null = Find-Matching $vs $expect $CT::MenuItem 3; return } catch { }
    }
    throw "Menu item /$pattern/ did not open /$expect/."
}
# Opens the CppPilot error page from the Error List and lets the AI fix every error with Fix all errors.
function Invoke-CppPilotFixAll($vs, [string]$code) {
    $row = Find-ErrorRow $vs $code
    Invoke-Click $row -x 0.35 -after 500
    $mark = Get-LogMark
    $errorList = Find-Element $vs 'Error List' $CT::Pane -seconds 10
    Invoke-Click (Find-Element $vs 'Fix with CppPilot' $null '' 10 $errorList) -after 500
    Mark 'fix-picker'
    Wait-Until { (Read-LogFrom $mark) -match 'Operation (completed|failed): OpenErrorFixPickerAsync' } 60 'The CppPilot error page did not open.' | Out-Null
    Set-CppPilotWindowPlacement $vs
    Start-Sleep -Milliseconds 800
    $headings = Wait-Until { $all = @((Get-Main $vs).FindAll('Descendants', (New-Condition '' $null 'DiagnosticHeading'))) + @(Get-Windows $vs | ForEach-Object { $_.FindAll('Descendants', (New-Condition '' $null 'DiagnosticHeading')) }); if ($all.Count) { $all } } 20 'No error card.'
    $script:take.Facts['cards'] = @($headings | ForEach-Object { $_.Current.Name })
    Move-PointerTo $headings[0] 0.3 1200
    Mark 'cards'
    Start-Sleep -Seconds 3
    $fixAll = Find-Element $vs '' $null 'FixAllErrorsButton' 10
    Move-PointerTo $fixAll 0.5 800
    Start-Sleep -Seconds 1
    $mark = Get-LogMark
    Invoke-Click $fixAll -after 300
    Mark 'fix-started'
    $reloaded = $false
    $timer = [Diagnostics.Stopwatch]::StartNew()
    while ($timer.Elapsed.TotalSeconds -lt 1200) {
        $log = Read-LogFrom $mark
        if ($log -match 'Operation (completed|failed|cancelled): FixBuildAsync') { break }
        if ($log -match 'Build started' -and -not ($script:take.Markers | Where-Object name -eq 'verify-build')) { Mark 'verify-build' }
        if (Approve-Prompts $vs) { continue }
        if (Approve-Reload $vs) { $reloaded = $true; continue }
        Start-Sleep -Milliseconds 400
    }
    $log = Read-LogFrom $mark
    Mark 'fix-finished'
    $script:take.Facts['fixOutcome'] = if ($log -match 'Operation completed: FixBuildAsync') { 'completed' } else { 'failed' }
    $script:take.Facts['projectReloaded'] = $reloaded
    $statuses = @((Get-Main $vs).FindAll('Descendants', (New-Condition '' $null 'DiagnosticStatus'))) + @(Get-Windows $vs | ForEach-Object { $_.FindAll('Descendants', (New-Condition '' $null 'DiagnosticStatus')) })
    $script:take.Facts['cardStatuses'] = @($statuses | ForEach-Object { $_.Current.Name })
    if ($statuses.Count) { Move-PointerTo $statuses[0] 0.3 600 }
    Mark 'resolved'
    Start-Sleep -Seconds 5
}
function Invoke-CppPilotFix($vs, [string]$code) {
    $row = Find-ErrorRow $vs $code
    Invoke-Click $row -x 0.35 -after 500
    $mark = Get-LogMark
    $errorList = Find-Element $vs 'Error List' $CT::Pane -seconds 10
    Invoke-Click (Find-Element $vs 'Fix with CppPilot' $null '' 10 $errorList) -after 500
    Mark 'fix-picker'
    Wait-Until { (Read-LogFrom $mark) -match 'Operation (completed|failed): OpenErrorFixPickerAsync' } 60 'The CppPilot error page did not open.' | Out-Null
    Set-CppPilotWindowPlacement $vs
    Start-Sleep -Milliseconds 800
    $headings = Wait-Until { $all = @((Get-Main $vs).FindAll('Descendants', (New-Condition '' $null 'DiagnosticHeading'))) + @(Get-Windows $vs | ForEach-Object { $_.FindAll('Descendants', (New-Condition '' $null 'DiagnosticHeading')) }); if ($all.Count) { $all } } 20 'No error card.'
    $fixes = @((Get-Main $vs).FindAll('Descendants', (New-Condition '' $null 'FixDiagnosticButton'))) + @(Get-Windows $vs | ForEach-Object { $_.FindAll('Descendants', (New-Condition '' $null 'FixDiagnosticButton')) })
    $index = 0
    for ($i = 0; $i -lt $headings.Count; $i++) { if ($headings[$i].Current.Name -match [regex]::Escape($code)) { $index = $i; break } }
    Move-PointerTo $headings[$index] 0.3 1200
    Mark 'card'
    Start-Sleep -Seconds 2
    $mark = Get-LogMark
    Invoke-Click $fixes[$index] -after 300
    Mark 'fix-started'
    $reloaded = $false
    $timer = [Diagnostics.Stopwatch]::StartNew()
    while ($timer.Elapsed.TotalSeconds -lt 900) {
        $log = Read-LogFrom $mark
        if ($log -match 'Operation (completed|failed|cancelled): FixSelectedDiagnosticAsync') { break }
        if ($log -match 'Build started' -and -not ($script:take.Markers | Where-Object name -eq 'verify-build')) { Mark 'verify-build' }
        if (Approve-Prompts $vs) { continue }
        if (Approve-Reload $vs) { $reloaded = $true; continue }
        Start-Sleep -Milliseconds 400
    }
    $log = Read-LogFrom $mark
    Mark 'fix-finished'
    $script:take.Facts['fixOutcome'] = if ($log -match 'Operation completed: FixSelectedDiagnosticAsync') { 'completed' } else { 'failed' }
    $script:take.Facts['projectReloaded'] = $reloaded
    $status = Find-Element $vs '' $null 'DiagnosticStatus' 10
    $script:take.Facts['cardStatus'] = $status.Current.Name
    Move-PointerTo $status 0.3 600
    Mark 'resolved'
    Start-Sleep -Seconds 4
}
# What the AI changed, for checking the narration against the take.
function Save-Changes($vs) {
    $diff = & git -C $vs.Folder -c core.autocrlf=false diff --stat 2>$null
    $script:take.Facts['changedFiles'] = @($diff | Where-Object { $_ -match '\|' } | ForEach-Object { ($_ -split '\|')[0].Trim() })
    $script:take.Facts['diff'] = (& git -C $vs.Folder -c core.autocrlf=false diff 2>$null) -join "`n"
}

# ---------------------------------------------------------------- takes
# Each take: fresh copy, layout, recording, the steps, then the facts checked by compose.py.
$takes = @{
    'lnk2019-manual' = {
        param($vs)
        Mark 'intro'
        Start-Sleep -Seconds 2
        $failures = Invoke-SolutionBuild $vs
        Assert ($failures -gt 0) 'Calculator built although compute.cpp is not in the project.'
        Move-PointerTo (Find-ErrorRow $vs 'LNK2019') 0.45 400
        Mark 'error-shown'
        Start-Sleep -Seconds 4
        Show-AllFiles $vs
        $null = Open-TreeNode $vs 'Calculator'
        $node = Find-TreeNode $vs 'compute.cpp'
        Move-PointerTo $node 0.5 400
        Mark 'file-shown'
        Start-Sleep -Seconds 4
        Invoke-Click $node -Right -after 800
        Invoke-ContextItem $vs 'Include In Project'
        Mark 'included'
        Start-Sleep -Seconds 2
        $failures = Invoke-SolutionBuild $vs
        $script:take.Facts['rebuildFailures'] = $failures
        Assert ($failures -eq 0) 'Calculator still fails after including compute.cpp.'
        Mark 'build-ok'
        Start-Sleep -Seconds 4
    }
    'lnk2019-cpppilot' = {
        param($vs)
        Mark 'intro'
        Start-Sleep -Seconds 1
        $failures = Invoke-SolutionBuild $vs
        Assert ($failures -gt 0) 'Calculator built although compute.cpp is not in the project.'
        Mark 'error-shown'
        Start-Sleep -Seconds 2
        Invoke-CppPilotFix $vs 'LNK2019'
        Save-Changes $vs
    }
    'c1083-manual' = {
        param($vs)
        Mark 'intro'
        Start-Sleep -Seconds 2
        $failures = Invoke-SolutionBuild $vs
        Assert ($failures -gt 0) 'ConfigReader built without its include directory.'
        Move-PointerTo (Find-ErrorRow $vs 'C1083') 0.45 400
        Mark 'error-shown'
        Start-Sleep -Seconds 4
        Show-AllFiles $vs
        foreach ($folder in 'ConfigReader', 'thirdparty', 'include') { $null = Open-TreeNode $vs $folder }
        Move-PointerTo (Find-TreeNode $vs 'json.hpp') 0.5 400
        Mark 'file-shown'
        Start-Sleep -Seconds 4
        $dialog = Open-ProjectProperties $vs 'ConfigReader'
        Mark 'properties'
        Select-PropertyPage $vs $dialog 'C/C++', 'General'
        $row = Find-Element $vs 'Additional Include Directories' $null '' 10 $dialog
        Invoke-Click $row -x 0.75 -after 600
        Mark 'include-row'
        $Pointer::Type('$(ProjectDir)thirdparty\include', 45)
        Start-Sleep -Milliseconds 600
        Press Enter
        Mark 'include-typed'
        Start-Sleep -Seconds 2
        Close-PropertyPages $vs $dialog
        $failures = Invoke-SolutionBuild $vs
        $script:take.Facts['rebuildFailures'] = $failures
        Assert ($failures -eq 0) 'ConfigReader still fails after adding the include directory.'
        Mark 'build-ok'
        Start-Sleep -Seconds 4
    }
    'c1083-cpppilot' = {
        param($vs)
        Mark 'intro'
        Start-Sleep -Seconds 1
        $failures = Invoke-SolutionBuild $vs
        Assert ($failures -gt 0) 'ConfigReader built without its include directory.'
        Mark 'error-shown'
        Start-Sleep -Seconds 2
        Invoke-CppPilotFix $vs 'C1083'
        Save-Changes $vs
    }
    'lnk2038-manual' = {
        param($vs)
        Mark 'intro'
        Start-Sleep -Seconds 2
        $failures = Invoke-SolutionBuild $vs
        Assert ($failures -gt 0) 'RuntimeDemo built with mismatched runtimes.'
        Move-PointerTo (Find-ErrorRow $vs 'LNK2038') 0.45 400
        Mark 'error-shown'
        Start-Sleep -Seconds 4
        foreach ($project in 'App', 'MathLib') {
            $dialog = Open-ProjectProperties $vs $project
            Select-PropertyPage $vs $dialog 'C/C++', 'Code Generation'
            $row = Find-Element $vs 'Runtime Library' $null '' 10 $dialog
            Move-PointerTo $row 0.75 400
            Mark ("runtime-" + $project.ToLowerInvariant())
            Start-Sleep -Seconds 3
            if ($project -eq 'App') { Close-PropertyPages $vs $dialog 'Cancel'; continue }
            Invoke-Click $row -x 0.75 -after 600
            # The value becomes a drop-down list: open it and pick /MD.
            Press Down @('Alt')
            Start-Sleep -Milliseconds 700
            $choice = Find-Matching $vs '\(/MD\)$' $CT::ListItem 10
            Invoke-Click $choice -after 700
            Mark 'runtime-changed'
            Start-Sleep -Seconds 2
            Close-PropertyPages $vs $dialog
        }
        $failures = Invoke-SolutionBuild $vs
        $script:take.Facts['rebuildFailures'] = $failures
        Assert ($failures -eq 0) 'RuntimeDemo still fails after aligning the runtime libraries.'
        Mark 'build-ok'
        Start-Sleep -Seconds 4
    }
    'lnk2038-cpppilot' = {
        param($vs)
        Mark 'intro'
        Start-Sleep -Seconds 1
        $failures = Invoke-SolutionBuild $vs
        Assert ($failures -gt 0) 'RuntimeDemo built with mismatched runtimes.'
        Mark 'error-shown'
        Start-Sleep -Seconds 2
        Invoke-CppPilotFix $vs 'LNK2038'
        Save-Changes $vs
    }
    'c2065-manual' = {
        param($vs)
        Mark 'intro'
        Start-Sleep -Seconds 2
        $failures = Invoke-SolutionBuild $vs
        Assert ($failures -gt 0) 'Greeter built without <iostream>.'
        Move-PointerTo (Find-ErrorRow $vs 'C2065') 0.45 400
        Mark 'error-shown'
        Start-Sleep -Seconds 4
        Mark 'editing'
        Edit-Code $vs 'main.cpp' 1 1 '#include <iostream>'
        Press Enter
        $text = Get-DocumentText $vs
        Assert ($text -match '^#include <iostream>\r?\n#include <string>') ('Unexpected edit: ' + $text.Substring(0, [Math]::Min(80, $text.Length)))
        Mark 'typed'
        Start-Sleep -Seconds 2
        $failures = Invoke-SolutionBuild $vs
        $script:take.Facts['rebuildFailures'] = $failures
        Assert ($failures -eq 0) 'Greeter still fails after including <iostream>.'
        Mark 'build-ok'
        Start-Sleep -Seconds 4
    }
    'c2065-cpppilot' = {
        param($vs)
        Mark 'intro'
        Start-Sleep -Seconds 1
        $failures = Invoke-SolutionBuild $vs
        Assert ($failures -gt 0) 'Greeter built without <iostream>.'
        Mark 'error-shown'
        Start-Sleep -Seconds 2
        Invoke-CppPilotFix $vs 'C2065'
        Save-Changes $vs
    }
    'lnk1104-manual' = {
        param($vs)
        Mark 'intro'
        Start-Sleep -Seconds 2
        $failures = Invoke-SolutionBuild $vs
        Assert ($failures -gt 0) 'Reporter built without its library directory.'
        Move-PointerTo (Find-ErrorRow $vs 'LNK1104') 0.45 400
        Mark 'error-shown'
        Start-Sleep -Seconds 4
        Show-AllFiles $vs
        foreach ($folder in 'Reporter', 'thirdparty', 'lib') { $null = Open-TreeNode $vs $folder }
        Move-PointerTo (Find-TreeNode $vs 'mylib.lib') 0.5 400
        Mark 'file-shown'
        Start-Sleep -Seconds 4
        $dialog = Open-ProjectProperties $vs 'Reporter'
        Mark 'properties'
        Select-PropertyPage $vs $dialog 'Linker', 'General'
        $row = Find-Element $vs 'Additional Library Directories' $null '' 10 $dialog
        Invoke-Click $row -x 0.75 -after 600
        Mark 'library-row'
        $Pointer::Type('$(ProjectDir)thirdparty\lib', 45)
        Start-Sleep -Milliseconds 600
        Press Enter
        Mark 'library-typed'
        Start-Sleep -Seconds 2
        Close-PropertyPages $vs $dialog
        $failures = Invoke-SolutionBuild $vs
        $script:take.Facts['rebuildFailures'] = $failures
        Assert ($failures -eq 0) 'Reporter still fails after adding the library directory.'
        Mark 'build-ok'
        Start-Sleep -Seconds 4
    }
    'lnk1104-cpppilot' = {
        param($vs)
        Mark 'intro'
        Start-Sleep -Seconds 1
        $failures = Invoke-SolutionBuild $vs
        Assert ($failures -gt 0) 'Reporter built without its library directory.'
        Mark 'error-shown'
        Start-Sleep -Seconds 2
        Invoke-CppPilotFix $vs 'LNK1104'
        Save-Changes $vs
    }
    'lnk2005-manual' = {
        param($vs)
        Mark 'intro'
        Start-Sleep -Seconds 2
        $failures = Invoke-SolutionBuild $vs
        Assert ($failures -gt 0) 'Geometry built with a function defined in a header.'
        Move-PointerTo (Find-ErrorRow $vs 'LNK2005') 0.45 400
        Mark 'error-shown'
        Start-Sleep -Seconds 4
        $null = Open-TreeNode $vs 'Geometry'
        Invoke-Click (Find-TreeNode $vs 'util.h') -Double -x 0.3 -after 1500
        Mark 'file-shown'
        Start-Sleep -Seconds 4
        Mark 'editing'
        Edit-Code $vs 'util.h' 4 1 'inline '
        $text = Get-DocumentText $vs
        Assert ($text -match '\ninline int Twice\(int value\)') ('Unexpected edit: ' + $text)
        Mark 'typed'
        Start-Sleep -Seconds 2
        $failures = Invoke-SolutionBuild $vs
        $script:take.Facts['rebuildFailures'] = $failures
        Assert ($failures -eq 0) 'Geometry still fails after making Twice inline.'
        Mark 'build-ok'
        Start-Sleep -Seconds 4
    }
    'lnk2005-cpppilot' = {
        param($vs)
        Mark 'intro'
        Start-Sleep -Seconds 1
        $failures = Invoke-SolutionBuild $vs
        Assert ($failures -gt 0) 'Geometry built with a function defined in a header.'
        Mark 'error-shown'
        Start-Sleep -Seconds 2
        Invoke-CppPilotFix $vs 'LNK2005'
        Save-Changes $vs
    }
    'lnk2001-manual' = {
        param($vs)
        Mark 'intro'
        Start-Sleep -Seconds 2
        $failures = Invoke-SolutionBuild $vs
        Assert ($failures -gt 0) 'Counter built without a definition of Counter::count.'
        Move-PointerTo (Find-ErrorRow $vs 'LNK2001') 0.45 400
        Mark 'error-shown'
        Start-Sleep -Seconds 4
        $null = Open-TreeNode $vs 'Counter'
        Invoke-Click (Find-TreeNode $vs 'counter.cpp') -Double -x 0.3 -after 1500
        Mark 'file-shown'
        Start-Sleep -Seconds 4
        Mark 'editing'
        Edit-Code $vs 'counter.cpp' 3 1 'int Counter::count = 0;'
        Press Enter
        Press Enter
        $text = Get-DocumentText $vs
        Assert ($text -match '\nint Counter::count = 0;\r?\n\r?\nvoid Counter::Increment') ('Unexpected edit: ' + $text)
        Mark 'typed'
        Start-Sleep -Seconds 2
        $failures = Invoke-SolutionBuild $vs
        $script:take.Facts['rebuildFailures'] = $failures
        Assert ($failures -eq 0) 'Counter still fails after defining Counter::count.'
        Mark 'build-ok'
        Start-Sleep -Seconds 4
    }
    'lnk2001-cpppilot' = {
        param($vs)
        Mark 'intro'
        Start-Sleep -Seconds 1
        $failures = Invoke-SolutionBuild $vs
        Assert ($failures -gt 0) 'Counter built without a definition of Counter::count.'
        Mark 'error-shown'
        Start-Sleep -Seconds 2
        Invoke-CppPilotFix $vs 'LNK2001'
        Save-Changes $vs
    }
    'c1010-manual' = {
        param($vs)
        Mark 'intro'
        Start-Sleep -Seconds 2
        $failures = Invoke-SolutionBuild $vs
        Assert ($failures -gt 0) 'Inventory built although report.cpp does not include pch.h.'
        Move-PointerTo (Find-ErrorRow $vs 'C1010') 0.45 400
        Mark 'error-shown'
        Start-Sleep -Seconds 4
        $null = Open-TreeNode $vs 'Inventory'
        Invoke-Click (Find-TreeNode $vs 'report.cpp') -Double -x 0.3 -after 1500
        Mark 'file-shown'
        Start-Sleep -Seconds 4
        Mark 'editing'
        Edit-Code $vs 'report.cpp' 1 1 '#include "pch.h"'
        Press Enter
        $text = Get-DocumentText $vs
        Assert ($text -match '^#include "pch.h"\r?\n#include "report.h"') ('Unexpected edit: ' + $text)
        Mark 'typed'
        Start-Sleep -Seconds 2
        $failures = Invoke-SolutionBuild $vs
        $script:take.Facts['rebuildFailures'] = $failures
        Assert ($failures -eq 0) 'Inventory still fails after including pch.h.'
        Mark 'build-ok'
        Start-Sleep -Seconds 4
    }
    'c1010-cpppilot' = {
        param($vs)
        Mark 'intro'
        Start-Sleep -Seconds 1
        $failures = Invoke-SolutionBuild $vs
        Assert ($failures -gt 0) 'Inventory built although report.cpp does not include pch.h.'
        Mark 'error-shown'
        Start-Sleep -Seconds 2
        Invoke-CppPilotFix $vs 'C1010'
        Save-Changes $vs
    }
    'c3861-manual' = {
        param($vs)
        Mark 'intro'
        Start-Sleep -Seconds 2
        $failures = Invoke-SolutionBuild $vs
        Assert ($failures -gt 0) 'Stats built although Average is not declared before main.'
        Move-PointerTo (Find-ErrorRow $vs 'C3861') 0.45 400
        Mark 'error-shown'
        Start-Sleep -Seconds 4
        Mark 'editing'
        Edit-Code $vs 'main.cpp' 3 1 'int Average(const int* values, int count);'
        Press Enter
        Press Enter
        $text = Get-DocumentText $vs
        Assert ($text -match '\nint Average\(const int\* values, int count\);\r?\n\r?\nint main\(\)') ('Unexpected edit: ' + $text)
        Mark 'typed'
        Start-Sleep -Seconds 2
        $failures = Invoke-SolutionBuild $vs
        $script:take.Facts['rebuildFailures'] = $failures
        Assert ($failures -eq 0) 'Stats still fails after declaring Average.'
        Mark 'build-ok'
        Start-Sleep -Seconds 4
    }
    'c3861-cpppilot' = {
        param($vs)
        Mark 'intro'
        Start-Sleep -Seconds 1
        $failures = Invoke-SolutionBuild $vs
        Assert ($failures -gt 0) 'Stats built although Average is not declared before main.'
        Mark 'error-shown'
        Start-Sleep -Seconds 2
        Invoke-CppPilotFix $vs 'C3861'
        Save-Changes $vs
    }
    'c2039-manual' = {
        param($vs)
        Mark 'intro'
        Start-Sleep -Seconds 2
        $failures = Invoke-SolutionBuild $vs
        Assert ($failures -gt 0) 'Scores built with pushback.'
        Move-PointerTo (Find-ErrorRow $vs 'C2039') 0.45 400
        Mark 'error-shown'
        Start-Sleep -Seconds 4
        Mark 'editing'
        Edit-Code $vs 'main.cpp' 7 12 'push_back' -Replace 8
        $text = Get-DocumentText $vs
        Assert ($text -match '\n    scores\.push_back\(42\);') ('Unexpected edit: ' + $text)
        Mark 'typed'
        Start-Sleep -Seconds 2
        $failures = Invoke-SolutionBuild $vs
        $script:take.Facts['rebuildFailures'] = $failures
        Assert ($failures -eq 0) 'Scores still fails after fixing push_back.'
        Mark 'build-ok'
        Start-Sleep -Seconds 4
    }
    'c2039-cpppilot' = {
        param($vs)
        Mark 'intro'
        Start-Sleep -Seconds 1
        $failures = Invoke-SolutionBuild $vs
        Assert ($failures -gt 0) 'Scores built with pushback.'
        Mark 'error-shown'
        Start-Sleep -Seconds 2
        Invoke-CppPilotFix $vs 'C2039'
        Save-Changes $vs
    }
    'c2280-manual' = {
        param($vs)
        Mark 'intro'
        Start-Sleep -Seconds 2
        $failures = Invoke-SolutionBuild $vs
        Assert ($failures -gt 0) 'Widgets built although a unique_ptr is copied.'
        Move-PointerTo (Find-ErrorRow $vs 'C2280') 0.45 400
        Mark 'error-shown'
        Start-Sleep -Seconds 4
        Mark 'editing'
        Edit-Code $vs 'main.cpp' 12 37 'std::move(widget)' -Replace 6
        $text = Get-DocumentText $vs
        Assert ($text -match 'owner = std::move\(widget\);') ('Unexpected edit: ' + $text)
        Mark 'typed'
        Start-Sleep -Seconds 2
        $failures = Invoke-SolutionBuild $vs
        $script:take.Facts['rebuildFailures'] = $failures
        Assert ($failures -eq 0) 'Widgets still fails after moving the unique_ptr.'
        Mark 'build-ok'
        Start-Sleep -Seconds 4
    }
    'c2280-cpppilot' = {
        param($vs)
        Mark 'intro'
        Start-Sleep -Seconds 1
        $failures = Invoke-SolutionBuild $vs
        Assert ($failures -gt 0) 'Widgets built although a unique_ptr is copied.'
        Mark 'error-shown'
        Start-Sleep -Seconds 2
        Invoke-CppPilotFix $vs 'C2280'
        Save-Changes $vs
    }
    'c2512-manual' = {
        param($vs)
        Mark 'intro'
        Start-Sleep -Seconds 2
        $failures = Invoke-SolutionBuild $vs
        Assert ($failures -gt 0) 'Shapes built without arguments for Point.'
        Move-PointerTo (Find-ErrorRow $vs 'C2512') 0.45 400
        Mark 'error-shown'
        Start-Sleep -Seconds 4
        Mark 'editing'
        Edit-Code $vs 'main.cpp' 17 17 '(0, 0)' -Replace 0
        $text = Get-DocumentText $vs
        Assert ($text -match '\n    Point origin\(0, 0\);') ('Unexpected edit: ' + $text)
        Mark 'typed'
        Start-Sleep -Seconds 2
        $failures = Invoke-SolutionBuild $vs
        $script:take.Facts['rebuildFailures'] = $failures
        Assert ($failures -eq 0) 'Shapes still fails after passing the coordinates.'
        Mark 'build-ok'
        Start-Sleep -Seconds 4
    }
    'c2512-cpppilot' = {
        param($vs)
        Mark 'intro'
        Start-Sleep -Seconds 1
        $failures = Invoke-SolutionBuild $vs
        Assert ($failures -gt 0) 'Shapes built without arguments for Point.'
        Mark 'error-shown'
        Start-Sleep -Seconds 2
        Invoke-CppPilotFix $vs 'C2512'
        Save-Changes $vs
    }
    'c2440-manual' = {
        param($vs)
        Mark 'intro'
        Start-Sleep -Seconds 2
        $failures = Invoke-SolutionBuild $vs
        Assert ($failures -gt 0) 'Labels built although a literal is assigned to char*.'
        Move-PointerTo (Find-ErrorRow $vs 'C2440') 0.45 400
        Mark 'error-shown'
        Start-Sleep -Seconds 4
        Mark 'editing'
        Edit-Code $vs 'main.cpp' 5 5 'const ' -Replace 0
        $text = Get-DocumentText $vs
        Assert ($text -match '\n    const char\* title = "Report";') ('Unexpected edit: ' + $text)
        Mark 'typed'
        Start-Sleep -Seconds 2
        $failures = Invoke-SolutionBuild $vs
        $script:take.Facts['rebuildFailures'] = $failures
        Assert ($failures -eq 0) 'Labels still fails after adding const.'
        Mark 'build-ok'
        Start-Sleep -Seconds 4
    }
    'c2440-cpppilot' = {
        param($vs)
        Mark 'intro'
        Start-Sleep -Seconds 1
        $failures = Invoke-SolutionBuild $vs
        Assert ($failures -gt 0) 'Labels built although a literal is assigned to char*.'
        Mark 'error-shown'
        Start-Sleep -Seconds 2
        Invoke-CppPilotFix $vs 'C2440'
        Save-Changes $vs
    }
    'c2664-manual' = {
        param($vs)
        Mark 'intro'
        Start-Sleep -Seconds 2
        $failures = Invoke-SolutionBuild $vs
        Assert ($failures -gt 0) 'Mailer built although a literal is passed to std::string&.'
        Move-PointerTo (Find-ErrorRow $vs 'C2664') 0.45 400
        Mark 'error-shown'
        Start-Sleep -Seconds 4
        Mark 'editing'
        Edit-Code $vs 'main.cpp' 4 12 'const ' -Replace 0
        $text = Get-DocumentText $vs
        Assert ($text -match 'void Greet\(const std::string& name\)') ('Unexpected edit: ' + $text)
        Mark 'typed'
        Start-Sleep -Seconds 2
        $failures = Invoke-SolutionBuild $vs
        $script:take.Facts['rebuildFailures'] = $failures
        Assert ($failures -eq 0) 'Mailer still fails after adding const.'
        Mark 'build-ok'
        Start-Sleep -Seconds 4
    }
    'c2664-cpppilot' = {
        param($vs)
        Mark 'intro'
        Start-Sleep -Seconds 1
        $failures = Invoke-SolutionBuild $vs
        Assert ($failures -gt 0) 'Mailer built although a literal is passed to std::string&.'
        Mark 'error-shown'
        Start-Sleep -Seconds 2
        Invoke-CppPilotFix $vs 'C2664'
        Save-Changes $vs
    }
    'c2259-manual' = {
        param($vs)
        Mark 'intro'
        Start-Sleep -Seconds 2
        $failures = Invoke-SolutionBuild $vs
        Assert ($failures -gt 0) 'Squares built although Square is abstract.'
        Move-PointerTo (Find-ErrorRow $vs 'C2259') 0.45 400
        Mark 'error-shown'
        Start-Sleep -Seconds 4
        Mark 'editing'
        Edit-Code $vs 'main.cpp' 14 18 ' const' -Replace 0
        $text = Get-DocumentText $vs
        Assert ($text -match 'double Area\(\) const \{') ('Unexpected edit: ' + $text)
        Mark 'typed'
        Start-Sleep -Seconds 2
        $failures = Invoke-SolutionBuild $vs
        $script:take.Facts['rebuildFailures'] = $failures
        Assert ($failures -eq 0) 'Squares still fails after adding const.'
        Mark 'build-ok'
        Start-Sleep -Seconds 4
    }
    'c2259-cpppilot' = {
        param($vs)
        Mark 'intro'
        Start-Sleep -Seconds 1
        $failures = Invoke-SolutionBuild $vs
        Assert ($failures -gt 0) 'Squares built although Square is abstract.'
        Mark 'error-shown'
        Start-Sleep -Seconds 2
        Invoke-CppPilotFix $vs 'C2259'
        Save-Changes $vs
    }
    'c2143-manual' = {
        param($vs)
        Mark 'intro'
        Start-Sleep -Seconds 2
        $failures = Invoke-SolutionBuild $vs
        Assert ($failures -gt 0) 'Layout built although Widget is used before its declaration.'
        Move-PointerTo (Find-ErrorRow $vs 'C2143') 0.45 400
        Mark 'error-shown'
        Start-Sleep -Seconds 4
        Mark 'editing'
        Edit-Code $vs 'main.cpp' 3 1 'class Widget;'
        Press Enter
        Press Enter
        $text = Get-DocumentText $vs
        Assert ($text -match '\nclass Widget;\r?\n\r?\nclass Window') ('Unexpected edit: ' + $text)
        Mark 'typed'
        Start-Sleep -Seconds 2
        $failures = Invoke-SolutionBuild $vs
        $script:take.Facts['rebuildFailures'] = $failures
        Assert ($failures -eq 0) 'Layout still fails after declaring Widget.'
        Mark 'build-ok'
        Start-Sleep -Seconds 4
    }
    'c2143-cpppilot' = {
        param($vs)
        Mark 'intro'
        Start-Sleep -Seconds 1
        $failures = Invoke-SolutionBuild $vs
        Assert ($failures -gt 0) 'Layout built although Widget is used before its declaration.'
        Mark 'error-shown'
        Start-Sleep -Seconds 2
        Invoke-CppPilotFix $vs 'C2143'
        Save-Changes $vs
    }
    'c2011-manual' = {
        param($vs)
        Mark 'intro'
        Start-Sleep -Seconds 2
        $failures = Invoke-SolutionBuild $vs
        Assert ($failures -gt 0) 'Palette built although color.h has no include guard.'
        Move-PointerTo (Find-ErrorRow $vs 'C2011') 0.45 400
        Mark 'error-shown'
        Start-Sleep -Seconds 4
        $null = Open-TreeNode $vs 'Palette'
        Invoke-Click (Find-TreeNode $vs 'color.h') -Double -x 0.3 -after 1500
        Mark 'file-shown'
        Start-Sleep -Seconds 3
        Mark 'editing'
        Edit-Code $vs 'color.h' 1 1 '#pragma once'
        Press Enter
        Press Enter
        $text = Get-DocumentText $vs
        Assert ($text -match '^#pragma once\r?\n\r?\nstruct Color') ('Unexpected edit: ' + $text)
        Mark 'typed'
        Start-Sleep -Seconds 2
        $failures = Invoke-SolutionBuild $vs
        $script:take.Facts['rebuildFailures'] = $failures
        Assert ($failures -eq 0) 'Palette still fails after adding #pragma once.'
        Mark 'build-ok'
        Start-Sleep -Seconds 4
    }
    'c2011-cpppilot' = {
        param($vs)
        Mark 'intro'
        Start-Sleep -Seconds 1
        $failures = Invoke-SolutionBuild $vs
        Assert ($failures -gt 0) 'Palette built although color.h has no include guard.'
        Mark 'error-shown'
        Start-Sleep -Seconds 2
        Invoke-CppPilotFix $vs 'C2011'
        Save-Changes $vs
    }
    'c2027-manual' = {
        param($vs)
        Mark 'intro'
        Start-Sleep -Seconds 2
        $failures = Invoke-SolutionBuild $vs
        Assert ($failures -gt 0) 'Jobs built although job.cpp does not include printer.h.'
        Move-PointerTo (Find-ErrorRow $vs 'C2027') 0.45 400
        Mark 'error-shown'
        Start-Sleep -Seconds 4
        $null = Open-TreeNode $vs 'Jobs'
        Invoke-Click (Find-TreeNode $vs 'job.cpp') -Double -x 0.3 -after 1500
        Mark 'file-shown'
        Start-Sleep -Seconds 3
        Mark 'editing'
        Edit-Code $vs 'job.cpp' 2 1 '#include "printer.h"'
        Press Enter
        $text = Get-DocumentText $vs
        Assert ($text -match '^#include "job.h"\r?\n#include "printer.h"\r?\n\r?\nvoid Job') ('Unexpected edit: ' + $text)
        Mark 'typed'
        Start-Sleep -Seconds 2
        $failures = Invoke-SolutionBuild $vs
        $script:take.Facts['rebuildFailures'] = $failures
        Assert ($failures -eq 0) 'Jobs still fails after including printer.h.'
        Mark 'build-ok'
        Start-Sleep -Seconds 4
    }
    'c2027-cpppilot' = {
        param($vs)
        Mark 'intro'
        Start-Sleep -Seconds 1
        $failures = Invoke-SolutionBuild $vs
        Assert ($failures -gt 0) 'Jobs built although job.cpp does not include printer.h.'
        Mark 'error-shown'
        Start-Sleep -Seconds 2
        Invoke-CppPilotFix $vs 'C2027'
        Save-Changes $vs
    }
    'c2061-manual' = {
        param($vs)
        Mark 'intro'
        Start-Sleep -Seconds 2
        $failures = Invoke-SolutionBuild $vs
        Assert ($failures -gt 0) 'Logger built although string has no std:: prefix.'
        Move-PointerTo (Find-ErrorRow $vs 'C2061') 0.45 400
        Mark 'error-shown'
        Start-Sleep -Seconds 4
        Mark 'editing'
        Edit-Code $vs 'main.cpp' 7 16 'std::'
        $text = Get-DocumentText $vs
        Assert ($text -match 'void Write\(std::string message\)') ('Unexpected edit: ' + $text)
        Mark 'typed'
        Start-Sleep -Seconds 2
        $failures = Invoke-SolutionBuild $vs
        $script:take.Facts['rebuildFailures'] = $failures
        Assert ($failures -eq 0) 'Logger still fails after qualifying std::string.'
        Mark 'build-ok'
        Start-Sleep -Seconds 4
    }
    'c2061-cpppilot' = {
        param($vs)
        Mark 'intro'
        Start-Sleep -Seconds 1
        $failures = Invoke-SolutionBuild $vs
        Assert ($failures -gt 0) 'Logger built although string has no std:: prefix.'
        Mark 'error-shown'
        Start-Sleep -Seconds 2
        Invoke-CppPilotFix $vs 'C2061'
        Save-Changes $vs
    }
    'c2084-manual' = {
        param($vs)
        Mark 'intro'
        Start-Sleep -Seconds 2
        $failures = Invoke-SolutionBuild $vs
        Assert ($failures -gt 0) 'Tally built although Counter::Next has two bodies.'
        Move-PointerTo (Find-ErrorRow $vs 'C2084') 0.45 400
        Mark 'error-shown'
        Start-Sleep -Seconds 4
        Mark 'editing'
        Edit-Code $vs 'main.cpp' 6 15 ';' -Replace 21
        $text = Get-DocumentText $vs
        Assert ($text -match '\n    int Next\(\);\r?\n') ('Unexpected edit: ' + $text)
        Mark 'typed'
        Start-Sleep -Seconds 2
        $failures = Invoke-SolutionBuild $vs
        $script:take.Facts['rebuildFailures'] = $failures
        Assert ($failures -eq 0) 'Tally still fails after keeping one body.'
        Mark 'build-ok'
        Start-Sleep -Seconds 4
    }
    'c2084-cpppilot' = {
        param($vs)
        Mark 'intro'
        Start-Sleep -Seconds 1
        $failures = Invoke-SolutionBuild $vs
        Assert ($failures -gt 0) 'Tally built although Counter::Next has two bodies.'
        Mark 'error-shown'
        Start-Sleep -Seconds 2
        Invoke-CppPilotFix $vs 'C2084'
        Save-Changes $vs
    }
    'c4996-manual' = {
        param($vs)
        Mark 'intro'
        Start-Sleep -Seconds 2
        $failures = Invoke-SolutionBuild $vs
        Assert ($failures -gt 0) 'Copier built although strcpy is used with SDL checks.'
        Move-PointerTo (Find-ErrorRow $vs 'C4996') 0.45 400
        Mark 'error-shown'
        Start-Sleep -Seconds 4
        Mark 'editing'
        Edit-Code $vs 'main.cpp' 7 5 'strcpy_s' -Replace 11
        $text = Get-DocumentText $vs
        Assert ($text -match '\n    strcpy_s\(name, "CppPilot"\);') ('Unexpected edit: ' + $text)
        Mark 'typed'
        Start-Sleep -Seconds 2
        $failures = Invoke-SolutionBuild $vs
        $script:take.Facts['rebuildFailures'] = $failures
        Assert ($failures -eq 0) 'Copier still fails after switching to strcpy_s.'
        Mark 'build-ok'
        Start-Sleep -Seconds 4
    }
    'c4996-cpppilot' = {
        param($vs)
        Mark 'intro'
        Start-Sleep -Seconds 1
        $failures = Invoke-SolutionBuild $vs
        Assert ($failures -gt 0) 'Copier built although strcpy is used with SDL checks.'
        Mark 'error-shown'
        Start-Sleep -Seconds 2
        Invoke-CppPilotFix $vs 'C4996'
        Save-Changes $vs
    }
    'c2001-manual' = {
        param($vs)
        Mark 'intro'
        Start-Sleep -Seconds 2
        $failures = Invoke-SolutionBuild $vs
        Assert ($failures -gt 0) 'Paths built although the path ends with a backslash.'
        Move-PointerTo (Find-ErrorRow $vs 'C2001') 0.45 400
        Mark 'error-shown'
        Start-Sleep -Seconds 4
        Mark 'editing'
        Edit-Code $vs 'main.cpp' 5 27 'C:\\Data\\' -Replace 8
        $text = Get-DocumentText $vs
        Assert ($text -match '"C:\\\\Data\\\\";') ('Unexpected edit: ' + $text)
        Mark 'typed'
        Start-Sleep -Seconds 2
        $failures = Invoke-SolutionBuild $vs
        $script:take.Facts['rebuildFailures'] = $failures
        Assert ($failures -eq 0) 'Paths still fails after doubling the backslashes.'
        Mark 'build-ok'
        Start-Sleep -Seconds 4
    }
    'c2001-cpppilot' = {
        param($vs)
        Mark 'intro'
        Start-Sleep -Seconds 1
        $failures = Invoke-SolutionBuild $vs
        Assert ($failures -gt 0) 'Paths built although the path ends with a backslash.'
        Mark 'error-shown'
        Start-Sleep -Seconds 2
        Invoke-CppPilotFix $vs 'C2001'
        Save-Changes $vs
    }
    'c4430-manual' = {
        param($vs)
        Mark 'intro'
        Start-Sleep -Seconds 2
        $failures = Invoke-SolutionBuild $vs
        Assert ($failures -gt 0) 'Maths built although Square has no return type.'
        Move-PointerTo (Find-ErrorRow $vs 'C4430') 0.45 400
        Mark 'error-shown'
        Start-Sleep -Seconds 4
        Mark 'editing'
        Edit-Code $vs 'main.cpp' 3 1 'int '
        $text = Get-DocumentText $vs
        Assert ($text -match '\nint Square\(int value\)') ('Unexpected edit: ' + $text)
        Mark 'typed'
        Start-Sleep -Seconds 2
        $failures = Invoke-SolutionBuild $vs
        $script:take.Facts['rebuildFailures'] = $failures
        Assert ($failures -eq 0) 'Maths still fails after adding the return type.'
        Mark 'build-ok'
        Start-Sleep -Seconds 4
    }
    'c4430-cpppilot' = {
        param($vs)
        Mark 'intro'
        Start-Sleep -Seconds 1
        $failures = Invoke-SolutionBuild $vs
        Assert ($failures -gt 0) 'Maths built although Square has no return type.'
        Mark 'error-shown'
        Start-Sleep -Seconds 2
        Invoke-CppPilotFix $vs 'C4430'
        Save-Changes $vs
    }
    'c4244-manual' = {
        param($vs)
        Mark 'intro'
        Start-Sleep -Seconds 2
        $failures = Invoke-SolutionBuild $vs
        Assert ($failures -gt 0) 'Grades built although warnings are errors and a double is stored in an int.'
        Move-PointerTo (Find-ErrorRow $vs 'C4244') 0.45 400
        Mark 'error-shown'
        Start-Sleep -Seconds 4
        Mark 'editing'
        Edit-Code $vs 'main.cpp' 6 5 'double' -Replace 3
        $text = Get-DocumentText $vs
        Assert ($text -match '\n    double average = total / 2\.0;') ('Unexpected edit: ' + $text)
        Mark 'typed'
        Start-Sleep -Seconds 2
        $failures = Invoke-SolutionBuild $vs
        $script:take.Facts['rebuildFailures'] = $failures
        Assert ($failures -eq 0) 'Grades still fails after declaring average as double.'
        Mark 'build-ok'
        Start-Sleep -Seconds 4
    }
    'c4244-cpppilot' = {
        param($vs)
        Mark 'intro'
        Start-Sleep -Seconds 1
        $failures = Invoke-SolutionBuild $vs
        Assert ($failures -gt 0) 'Grades built although warnings are errors and a double is stored in an int.'
        Mark 'error-shown'
        Start-Sleep -Seconds 2
        Invoke-CppPilotFix $vs 'C4244'
        Save-Changes $vs
    }
    'lnk1120-manual' = {
        param($vs)
        Mark 'intro'
        Start-Sleep -Seconds 2
        $failures = Invoke-SolutionBuild $vs
        Assert ($failures -gt 0) 'Totals built although Subtract is misspelled in calc.cpp.'
        Move-PointerTo (Find-ErrorRow $vs 'LNK1120') 0.45 400
        Mark 'error-shown'
        Start-Sleep -Seconds 3
        Move-PointerTo (Find-ErrorRow $vs 'LNK2019') 0.45 400
        Mark 'lnk2019-shown'
        Start-Sleep -Seconds 3
        $null = Open-TreeNode $vs 'Totals'
        Invoke-Click (Find-TreeNode $vs 'calc.cpp') -Double -x 0.3 -after 1500
        Mark 'file-shown'
        Start-Sleep -Seconds 3
        Mark 'editing'
        Edit-Code $vs 'calc.cpp' 8 5 'Subtract' -Replace 9
        $text = Get-DocumentText $vs
        Assert ($text -match '\nint Subtract\(int a, int b\)') ('Unexpected edit: ' + $text)
        Mark 'typed'
        Start-Sleep -Seconds 2
        $failures = Invoke-SolutionBuild $vs
        $script:take.Facts['rebuildFailures'] = $failures
        Assert ($failures -eq 0) 'Totals still fails after renaming Substract.'
        Mark 'build-ok'
        Start-Sleep -Seconds 4
    }
    'lnk1120-cpppilot' = {
        param($vs)
        Mark 'intro'
        Start-Sleep -Seconds 1
        $failures = Invoke-SolutionBuild $vs
        Assert ($failures -gt 0) 'Totals built although Subtract is misspelled in calc.cpp.'
        Mark 'error-shown'
        Start-Sleep -Seconds 2
        Invoke-CppPilotFix $vs 'LNK1120'
        Save-Changes $vs
    }
    'lnk1112-manual' = {
        param($vs)
        Mark 'intro'
        Start-Sleep -Seconds 2
        $failures = Invoke-SolutionBuild $vs
        Assert ($failures -gt 0) 'Sensors built although its target machine is x86.'
        Move-PointerTo (Find-ErrorRow $vs 'LNK1112') 0.45 400
        Mark 'error-shown'
        Start-Sleep -Seconds 4
        $dialog = Open-ProjectProperties $vs 'Sensors'
        Mark 'properties'
        Select-PropertyPage $vs $dialog 'Linker', 'Advanced'
        $row = Find-Element $vs 'Target Machine' $null '' 10 $dialog
        Move-PointerTo $row 0.75 400
        Mark 'machine-row'
        Start-Sleep -Seconds 3
        Invoke-Click $row -x 0.75 -after 600
        # The value becomes a drop-down list: open it and pick Not Set.
        Press Down @('Alt')
        Start-Sleep -Milliseconds 700
        $choice = Find-Matching $vs '^Not Set$' $CT::ListItem 10
        Invoke-Click $choice -after 700
        Mark 'machine-changed'
        Start-Sleep -Seconds 2
        Close-PropertyPages $vs $dialog
        $failures = Invoke-SolutionBuild $vs
        $script:take.Facts['rebuildFailures'] = $failures
        Assert ($failures -eq 0) 'Sensors still fails after resetting the target machine.'
        Mark 'build-ok'
        Start-Sleep -Seconds 4
    }
    'lnk1112-cpppilot' = {
        param($vs)
        Mark 'intro'
        Start-Sleep -Seconds 1
        $failures = Invoke-SolutionBuild $vs
        Assert ($failures -gt 0) 'Sensors built although its target machine is x86.'
        Mark 'error-shown'
        Start-Sleep -Seconds 2
        Invoke-CppPilotFix $vs 'LNK1112'
        Save-Changes $vs
    }
    'c4267-manual' = {
        param($vs)
        Mark 'intro'
        Start-Sleep -Seconds 2
        $failures = Invoke-SolutionBuild $vs
        Assert ($failures -gt 0) 'Roster built although warnings are errors and a size is stored in an int.'
        Move-PointerTo (Find-ErrorRow $vs 'C4267') 0.45 400
        Mark 'error-shown'
        Start-Sleep -Seconds 4
        Mark 'editing'
        Edit-Code $vs 'main.cpp' 7 5 'size_t' -Replace 3
        $text = Get-DocumentText $vs
        Assert ($text -match '\n    size_t count = scores\.size\(\);') ('Unexpected edit: ' + $text)
        Mark 'typed'
        Start-Sleep -Seconds 2
        $failures = Invoke-SolutionBuild $vs
        $script:take.Facts['rebuildFailures'] = $failures
        Assert ($failures -eq 0) 'Roster still fails after declaring count as size_t.'
        Mark 'build-ok'
        Start-Sleep -Seconds 4
    }
    'c4267-cpppilot' = {
        param($vs)
        Mark 'intro'
        Start-Sleep -Seconds 1
        $failures = Invoke-SolutionBuild $vs
        Assert ($failures -gt 0) 'Roster built although warnings are errors and a size is stored in an int.'
        Mark 'error-shown'
        Start-Sleep -Seconds 2
        Invoke-CppPilotFix $vs 'C4267'
        Save-Changes $vs
    }
    'msb3073-manual' = {
        param($vs)
        Mark 'intro'
        Start-Sleep -Seconds 2
        $failures = Invoke-SolutionBuild $vs
        Assert ($failures -gt 0) 'Launcher built although its post-build path is not quoted.'
        Move-PointerTo (Find-ErrorRow $vs 'MSB3073') 0.45 400
        Mark 'error-shown'
        Start-Sleep -Seconds 4
        $dialog = Open-ProjectProperties $vs 'Launcher'
        Mark 'properties'
        Select-PropertyPage $vs $dialog 'Build Events', 'Post-Build Event'
        $row = Find-Element $vs 'Command Line' $null '' 10 $dialog
        Move-PointerTo $row 0.75 400
        Mark 'command-row'
        Start-Sleep -Seconds 3
        Invoke-Click $row -x 0.75 -after 600
        Press A @('Ctrl')
        Start-Sleep -Milliseconds 400
        $Pointer::Type('copy "$(ProjectDir)app settings.json" "$(OutDir)"', 45)
        Start-Sleep -Milliseconds 600
        Press Enter
        Mark 'command-typed'
        Start-Sleep -Seconds 2
        Close-PropertyPages $vs $dialog
        $failures = Invoke-SolutionBuild $vs
        $script:take.Facts['rebuildFailures'] = $failures
        Assert ($failures -eq 0) 'Launcher still fails after quoting the paths.'
        Mark 'build-ok'
        Start-Sleep -Seconds 4
    }
    'msb3073-cpppilot' = {
        param($vs)
        Mark 'intro'
        Start-Sleep -Seconds 1
        $failures = Invoke-SolutionBuild $vs
        Assert ($failures -gt 0) 'Launcher built although its post-build path is not quoted.'
        Mark 'error-shown'
        Start-Sleep -Seconds 2
        Invoke-CppPilotFix $vs 'MSB3073'
        Save-Changes $vs
    }
    'msb8020-manual' = {
        param($vs)
        Mark 'intro'
        Start-Sleep -Seconds 2
        $failures = Invoke-SolutionBuild $vs
        Assert ($failures -gt 0) 'Legacy built although its toolset is v120.'
        Move-PointerTo (Find-ErrorRow $vs 'MSB8020') 0.45 400
        Mark 'error-shown'
        Start-Sleep -Seconds 4
        $dialog = Open-ProjectProperties $vs 'Legacy' 'Legacy (Visual Studio 2013)'
        Mark 'properties'
        Select-PropertyPage $vs $dialog 'General'
        $row = Find-Element $vs 'Platform Toolset' $null '' 10 $dialog
        Move-PointerTo $row 0.75 400
        Mark 'toolset-row'
        Start-Sleep -Seconds 3
        Invoke-Click $row -x 0.75 -after 600
        # The value becomes a drop-down list: open it and pick the installed toolset.
        Press Down @('Alt')
        Start-Sleep -Milliseconds 700
        $choice = Find-Matching $vs '^v145\b' $CT::ListItem 10
        Invoke-Click $choice -after 700
        Mark 'toolset-changed'
        Start-Sleep -Seconds 2
        Close-PropertyPages $vs $dialog
        $failures = Invoke-SolutionBuild $vs
        $script:take.Facts['rebuildFailures'] = $failures
        Assert ($failures -eq 0) 'Legacy still fails after retargeting to v145.'
        Mark 'build-ok'
        Start-Sleep -Seconds 4
    }
    'msb8020-cpppilot' = {
        param($vs)
        Mark 'intro'
        Start-Sleep -Seconds 1
        $failures = Invoke-SolutionBuild $vs
        Assert ($failures -gt 0) 'Legacy built although its toolset is v120.'
        Mark 'error-shown'
        Start-Sleep -Seconds 2
        Invoke-CppPilotFix $vs 'MSB8020'
        Save-Changes $vs
    }
    'fixall-cpppilot' = {
        param($vs)
        Mark 'intro'
        Start-Sleep -Seconds 2
        $failures = Invoke-SolutionBuild $vs
        Assert ($failures -gt 0) 'Library built although it has errors.'
        Move-PointerTo (Find-ErrorRow $vs 'C2039') 0.45 400
        Mark 'error-shown'
        Start-Sleep -Seconds 4
        Invoke-CppPilotFixAll $vs 'C2039'
        Save-Changes $vs
        $failures = Invoke-SolutionBuild $vs
        $script:take.Facts['rebuildFailures'] = $failures
        Mark 'build-ok'
        Start-Sleep -Seconds 4
    }
    'analysis-cpppilot' = {
        param($vs)
        Mark 'intro'
        Start-Sleep -Seconds 3
        # Extensions > CppPilot > Project & Solution > Analyze Solution.
        $menuBar = (Get-Main $vs).FindFirst('Descendants', (New-Condition '' $CT::MenuBar ''))
        Invoke-Click (Find-Element $vs 'Extensions' $CT::MenuItem -root $menuBar) -after 800
        # Submenus leave the automation tree as soon as the pointer moves: go through them with the
        # keyboard. CppPilot is the last item of Extensions; Project & Solution its fourth item.
        foreach ($key in 'End', 'Right', 'Down', 'Down', 'Down', 'Right') { Press $key; Start-Sleep -Milliseconds 550 }
        Start-Sleep -Milliseconds 600
        $mark = Get-LogMark
        Press Enter
        Mark 'analysis-started'
        Start-Sleep -Seconds 3
        Set-CppPilotWindowPlacement $vs
        $timer = [Diagnostics.Stopwatch]::StartNew()
        while ($timer.Elapsed.TotalSeconds -lt 900) {
            if ((Read-LogFrom $mark) -match 'Operation (completed|failed|cancelled): AnalyzeSolutionAsync') { break }
            if (Approve-Prompts $vs) { continue }
            Start-Sleep -Milliseconds 400
        }
        $log = Read-LogFrom $mark
        $script:take.Facts['analysisOutcome'] = if ($log -match 'Operation completed: AnalyzeSolutionAsync') { 'completed' } else { 'failed' }
        Mark 'analysis-finished'
        Start-Sleep -Seconds 2
        # Read the findings: scroll the result slowly.
        $page = Find-Element $vs '' $null 'PageScrollViewer' 10
        Move-PointerTo $page 0.5 600
        Mark 'findings'
        for ($i = 0; $i -lt 6; $i++) { $Pointer::Scroll(-2); Start-Sleep -Milliseconds 1400 }
        Start-Sleep -Seconds 1
        $fix = Find-Element $vs '' $null 'FixReviewFindingsButton' 10
        Move-PointerTo $fix 0.5 800
        Mark 'fix-button'
        Start-Sleep -Seconds 2
        $mark = Get-LogMark
        Invoke-Click $fix -after 300
        Mark 'fix-started'
        $reloaded = $false
        $timer = [Diagnostics.Stopwatch]::StartNew()
        while ($timer.Elapsed.TotalSeconds -lt 900) {
            if ((Read-LogFrom $mark) -match 'Operation (completed|failed|cancelled): FixReviewFindingsAsync') { break }
            if (Approve-Prompts $vs) { continue }
            if (Approve-Reload $vs) { $reloaded = $true; continue }
            Start-Sleep -Milliseconds 400
        }
        $log = Read-LogFrom $mark
        $script:take.Facts['fixOutcome'] = if ($log -match 'Operation completed: FixReviewFindingsAsync') { 'completed' } else { 'failed' }
        Start-Sleep -Seconds 2
        if (Approve-Reload $vs) { $reloaded = $true }
        $script:take.Facts['projectReloaded'] = $reloaded
        Mark 'fix-finished'
        $page = Find-Element $vs '' $null 'PageScrollViewer' 10
        Move-PointerTo $page 0.5 600
        for ($i = 0; $i -lt 3; $i++) { $Pointer::Scroll(-3); Start-Sleep -Milliseconds 900 }
        Mark 'result'
        Start-Sleep -Seconds 5
    }
    'review-cpppilot' = {
        param($vs)
        # The change to review: written over the committed file, which the editor reloads.
        Copy-Item (Join-Path $repositoryRoot 'tests\manual\ExplainerVideos\CodeReviewChange\main.cpp') (Join-Path $vs.Folder 'Ledger\main.cpp') -Force
        Start-Sleep -Seconds 3
        Mark 'intro'
        $pane = Find-Element $vs 'main.cpp' $CT::Pane '' 10
        Move-PointerTo $pane 0.35 600
        Start-Sleep -Seconds 4
        Mark 'change-shown'
        $tab = $null
        try { $tab = Find-Element $vs 'Git Changes' $null '' 5 } catch { }
        if ($tab) { Invoke-Click $tab -after 1500 } else { $vs.Dte.ExecuteCommand('View.GitWindow'); Start-Sleep -Milliseconds 1500 }
        $review = Find-Element $vs 'Review with CppPilot' $CT::Button '' 20
        Move-PointerTo $review 0.5 800
        Mark 'git-changes'
        Start-Sleep -Seconds 3
        $mark = Get-LogMark
        Invoke-Click $review -after 300
        Mark 'review-started'
        Start-Sleep -Seconds 3
        Set-CppPilotWindowPlacement $vs
        $timer = [Diagnostics.Stopwatch]::StartNew()
        while ($timer.Elapsed.TotalSeconds -lt 900) {
            if ((Read-LogFrom $mark) -match 'Operation (completed|failed|cancelled): ReviewCurrentChangesAsync') { break }
            if (Approve-Prompts $vs) { continue }
            Start-Sleep -Milliseconds 400
        }
        $script:take.Facts['reviewOutcome'] = if ((Read-LogFrom $mark) -match 'Operation completed: ReviewCurrentChangesAsync') { 'completed' } else { 'failed' }
        Mark 'review-finished'
        Start-Sleep -Seconds 2
        $page = Find-Element $vs '' $null 'PageScrollViewer' 10
        Move-PointerTo $page 0.5 600
        Mark 'findings'
        for ($i = 0; $i -lt 5; $i++) { $Pointer::Scroll(-2); Start-Sleep -Milliseconds 1400 }
        Start-Sleep -Seconds 1
        $fix = Find-Element $vs '' $null 'FixReviewFindingsButton' 10
        Move-PointerTo $fix 0.5 800
        Mark 'fix-button'
        Start-Sleep -Seconds 2
        $mark = Get-LogMark
        Invoke-Click $fix -after 300
        Mark 'fix-started'
        $timer = [Diagnostics.Stopwatch]::StartNew()
        while ($timer.Elapsed.TotalSeconds -lt 900) {
            if ((Read-LogFrom $mark) -match 'Operation (completed|failed|cancelled): FixReviewFindingsAsync') { break }
            if (Approve-Prompts $vs) { continue }
            if (Approve-Reload $vs) { continue }
            Start-Sleep -Milliseconds 400
        }
        $script:take.Facts['fixOutcome'] = if ((Read-LogFrom $mark) -match 'Operation completed: FixReviewFindingsAsync') { 'completed' } else { 'failed' }
        Mark 'fix-finished'
        $page = Find-Element $vs '' $null 'PageScrollViewer' 10
        Move-PointerTo $page 0.5 600
        Start-Sleep -Seconds 2
        Save-Changes $vs
        Mark 'result'
        Start-Sleep -Seconds 5
    }
    'crash-cpppilot' = {
        param($vs)
        Mark 'intro'
        $pane = Find-Element $vs 'main.cpp' $CT::Pane '' 10
        Invoke-Click $pane -x 0.6 -after 400
        Start-Sleep -Seconds 3
        Press F5
        Mark 'debug-started'
        Wait-Until { $vs.Dte.Debugger.CurrentMode -eq 2 } 120 'Loyalty did not break on the crash.' | Out-Null
        Mark 'crashed'
        # The debugging layout may reopen a floating CppPilot window over the editor.
        for ($i = $vs.Dte.Windows.Count; $i -ge 1; $i--) {
            try { $window = $vs.Dte.Windows.Item($i); if ($window.Caption -like 'CppPilot*') { $window.Close() } } catch { }
        }
        Close-CppPilotWindows $vs
        Start-Sleep -Seconds 3
        $analyze = Find-Element $vs 'Analyze crash' $null '' 30
        $script:take.Facts['analyzeControl'] = $analyze.Current.ControlType.ProgrammaticName
        Move-PointerTo $analyze 0.5 800
        Mark 'notification'
        Start-Sleep -Seconds 3
        $mark = Get-LogMark
        Invoke-Click $analyze -after 300
        # The info bar link may ignore the synthetic click: invoke it through automation then.
        $started = $false
        try { $started = [bool](Wait-Until { (Read-LogFrom $mark) -match 'Operation started: AnalyzeCurrentCrashAsync' } 5 'no start') } catch { }
        if (-not $started) {
            $pattern = $null
            if ($analyze.TryGetCurrentPattern([Windows.Automation.InvokePattern]::Pattern, [ref]$pattern)) { $pattern.Invoke() }
            $script:take.Facts['analyzeInvoked'] = $true
            Wait-Until { (Read-LogFrom $mark) -match 'Operation started: AnalyzeCurrentCrashAsync' } 10 'Analyze crash did not start the analysis.' | Out-Null
        }
        Mark 'analysis-started'
        Start-Sleep -Seconds 3
        Set-CppPilotWindowPlacement $vs
        $timer = [Diagnostics.Stopwatch]::StartNew()
        while ($timer.Elapsed.TotalSeconds -lt 900) {
            if ((Read-LogFrom $mark) -match 'Operation (completed|failed|cancelled): AnalyzeCurrentCrashAsync') { break }
            if (Approve-Prompts $vs) { continue }
            Start-Sleep -Milliseconds 400
        }
        $script:take.Facts['analysisOutcome'] = if ((Read-LogFrom $mark) -match 'Operation completed: AnalyzeCurrentCrashAsync') { 'completed' } else { 'failed' }
        Mark 'analysis-finished'
        Start-Sleep -Seconds 2
        $page = Find-Element $vs '' $null 'PageScrollViewer' 10
        Move-PointerTo $page 0.5 600
        Mark 'findings'
        for ($i = 0; $i -lt 4; $i++) { $Pointer::Scroll(-2); Start-Sleep -Milliseconds 1500 }
        $fix = Find-Element $vs '' $null 'FixCrashButton' 10
        Move-PointerTo $fix 0.5 800
        Mark 'fix-button'
        Start-Sleep -Seconds 2
        $mark = Get-LogMark
        Invoke-Click $fix -after 300
        Mark 'fix-started'
        $timer = [Diagnostics.Stopwatch]::StartNew()
        while ($timer.Elapsed.TotalSeconds -lt 900) {
            if ((Read-LogFrom $mark) -match 'Operation (completed|failed|cancelled): FixCrashAsync') { break }
            if (Approve-Prompts $vs) { continue }
            if (Approve-Reload $vs) { continue }
            Start-Sleep -Milliseconds 400
        }
        $script:take.Facts['fixOutcome'] = if ((Read-LogFrom $mark) -match 'Operation completed: FixCrashAsync') { 'completed' } else { 'failed' }
        Mark 'fix-finished'
        Save-Changes $vs
        Start-Sleep -Seconds 4
        # Stop debugging, then run the corrected program: it ends without breaking.
        if ($vs.Dte.Debugger.CurrentMode -ne 1) { Press F5 @('Shift') }
        Wait-Until { $vs.Dte.Debugger.CurrentMode -eq 1 } 30 'The debugger did not stop.' | Out-Null
        Mark 'stopped'
        Start-Sleep -Seconds 2
        Invoke-Click (Find-Element $vs 'main.cpp' $CT::Pane '' 10) -x 0.6 -after 400
        Press F5
        Mark 'rerun'
        $timer = [Diagnostics.Stopwatch]::StartNew()
        $broke = $false
        while ($timer.Elapsed.TotalSeconds -lt 120) {
            $mode = $vs.Dte.Debugger.CurrentMode
            if ($mode -eq 2) { $broke = $true; break }
            if ($mode -eq 1 -and $timer.Elapsed.TotalSeconds -gt 8) { break }
            Start-Sleep -Milliseconds 500
        }
        $script:take.Facts['rerunBroke'] = $broke
        if ($broke) { $vs.Dte.Debugger.Stop($true) }
        Mark 'run-ok'
        Start-Sleep -Seconds 4
    }
    'dump-cpppilot' = {
        param($vs)
        # The program crashes on a user's machine and writes orders.dmp: build it, then run it hidden.
        $failures = Invoke-SolutionBuild $vs
        Assert ($failures -eq 0) 'Orders did not build.'
        $dump = Join-Path $vs.Folder 'orders.dmp'
        $symbols = Join-Path $vs.Folder 'build\x64\Debug'
        $run = Start-Process (Join-Path $symbols 'Orders.exe') -ArgumentList "`"$dump`"" -Wait -PassThru -WindowStyle Hidden
        Assert ((Test-Path $dump) -and $run.ExitCode -ne 0) 'Orders did not write its dump.'
        $vs.Dte.ExecuteCommand('View.SolutionExplorer')
        Start-Sleep -Seconds 2
        Mark 'intro'
        Start-Sleep -Seconds 3
        # Extensions > CppPilot > Analyze Crash Dump..., the sixth item of the CppPilot submenu.
        $menuBar = (Get-Main $vs).FindFirst('Descendants', (New-Condition '' $CT::MenuBar ''))
        Invoke-Click (Find-Element $vs 'Extensions' $CT::MenuItem -root $menuBar) -after 800
        foreach ($key in 'End', 'Right', 'Down', 'Down', 'Down', 'Down', 'Down') { Press $key; Start-Sleep -Milliseconds 500 }
        Start-Sleep -Milliseconds 600
        Press Enter
        $dumpBox = Find-Element $vs '' $null 'DumpPathTextBox' 30
        Mark 'dialog'
        Start-Sleep -Seconds 2
        Invoke-Click $dumpBox -after 300
        Press A @('Ctrl')
        $Pointer::Type($dump, 18)
        Start-Sleep -Milliseconds 600
        Invoke-Click (Find-Element $vs '' $null 'SymbolFoldersTextBox' 10) -after 300
        Press A @('Ctrl')
        $Pointer::Type($symbols, 18)
        Mark 'paths-typed'
        Start-Sleep -Seconds 2
        $mark = Get-LogMark
        Invoke-Click (Find-Element $vs '' $null 'AnalyzeDumpButton' 10) -after 300
        Mark 'analysis-started'
        $timer = [Diagnostics.Stopwatch]::StartNew()
        $placed = $false
        while ($timer.Elapsed.TotalSeconds -lt 900) {
            if ((Read-LogFrom $mark) -match 'Operation (completed|failed|cancelled): AnalyzeCrashDumpAsync') { break }
            if (-not $placed -and $vs.Dte.Debugger.CurrentMode -eq 2) {
                # The debugging layout may reopen CppPilot Home: close it, and float the analysis window.
                for ($i = $vs.Dte.Windows.Count; $i -ge 1; $i--) {
                    try { $window = $vs.Dte.Windows.Item($i); if ($window.Caption -eq 'CppPilot Home') { $window.Close() } } catch { }
                }
                Start-Sleep -Seconds 1
                Set-CppPilotWindowPlacement $vs
                Mark 'dump-open'
                $placed = $true
            }
            if (Approve-Prompts $vs) { continue }
            Start-Sleep -Milliseconds 400
        }
        $script:take.Facts['analysisOutcome'] = if ((Read-LogFrom $mark) -match 'Operation completed: AnalyzeCrashDumpAsync') { 'completed' } else { 'failed' }
        if (-not $placed) { Set-CppPilotWindowPlacement $vs }
        Mark 'analysis-finished'
        Start-Sleep -Seconds 2
        $page = Find-Element $vs '' $null 'PageScrollViewer' 10
        Move-PointerTo $page 0.5 600
        Mark 'findings'
        for ($i = 0; $i -lt 4; $i++) { $Pointer::Scroll(-2); Start-Sleep -Milliseconds 1600 }
        Mark 'result'
        Start-Sleep -Seconds 3
        if ($vs.Dte.Debugger.CurrentMode -ne 1) { $vs.Dte.Debugger.Stop($true) }
    }
    'speedup-cpppilot' = {
        param($vs)
        Invoke-ProjectSolutionAnalysis $vs 3 'AnalyzeBuildPerformanceAsync'
        $failures = Invoke-SolutionBuild $vs
        $script:take.Facts['rebuildFailures'] = $failures
        Mark 'build-ok'
        Start-Sleep -Seconds 4
    }
    'pch-cpppilot' = {
        param($vs)
        Invoke-ProjectSolutionAnalysis $vs 3 'AnalyzeBuildPerformanceAsync'
        $failures = Invoke-SolutionBuild $vs
        $script:take.Facts['rebuildFailures'] = $failures
        Mark 'build-ok'
        Start-Sleep -Seconds 4
    }
    'upgrade-cpppilot' = {
        param($vs)
        Invoke-ProjectSolutionAnalysis $vs 3 'AnalyzeBuildPerformanceAsync'
        $failures = Invoke-SolutionBuild $vs
        $script:take.Facts['rebuildFailures'] = $failures
        Mark 'build-ok'
        Start-Sleep -Seconds 4
    }
}
$demos = @{
    lnk2019 = @{ Folder = 'Lnk2019'; Solution = 'Calculator.sln'; Projects = 1; Open = @('Calculator\main.cpp') }
    c1083 = @{ Folder = 'C1083'; Solution = 'ConfigReader.sln'; Projects = 1; Open = @('ConfigReader\main.cpp') }
    lnk2038 = @{ Folder = 'Lnk2038'; Solution = 'RuntimeDemo.sln'; Projects = 2; Open = @('App\main.cpp') }
    c2065 = @{ Folder = 'C2065'; Solution = 'Greeter.sln'; Projects = 1; Open = @('Greeter\main.cpp') }
    lnk1104 = @{ Folder = 'Lnk1104'; Solution = 'Reporter.sln'; Projects = 1; Open = @('Reporter\main.cpp') }
    lnk2005 = @{ Folder = 'Lnk2005'; Solution = 'Geometry.sln'; Projects = 1; Open = @('Geometry\main.cpp') }
    lnk2001 = @{ Folder = 'Lnk2001'; Solution = 'Counter.sln'; Projects = 1; Open = @('Counter\main.cpp') }
    c1010 = @{ Folder = 'C1010'; Solution = 'Inventory.sln'; Projects = 1; Open = @('Inventory\main.cpp') }
    c3861 = @{ Folder = 'C3861'; Solution = 'Stats.sln'; Projects = 1; Open = @('Stats\main.cpp') }
    c2039 = @{ Folder = 'C2039'; Solution = 'Scores.sln'; Projects = 1; Open = @('Scores\main.cpp') }
    c2280 = @{ Folder = 'C2280'; Solution = 'Widgets.sln'; Projects = 1; Open = @('Widgets\main.cpp') }
    c2512 = @{ Folder = 'C2512'; Solution = 'Shapes.sln'; Projects = 1; Open = @('Shapes\main.cpp') }
    c2440 = @{ Folder = 'C2440'; Solution = 'Labels.sln'; Projects = 1; Open = @('Labels\main.cpp') }
    c2664 = @{ Folder = 'C2664'; Solution = 'Mailer.sln'; Projects = 1; Open = @('Mailer\main.cpp') }
    c2259 = @{ Folder = 'C2259'; Solution = 'Squares.sln'; Projects = 1; Open = @('Squares\main.cpp') }
    c2143 = @{ Folder = 'C2143'; Solution = 'Layout.sln'; Projects = 1; Open = @('Layout\main.cpp') }
    c2011 = @{ Folder = 'C2011'; Solution = 'Palette.sln'; Projects = 1; Open = @('Palette\main.cpp') }
    c2027 = @{ Folder = 'C2027'; Solution = 'Jobs.sln'; Projects = 1; Open = @('Jobs\main.cpp') }
    c2061 = @{ Folder = 'C2061'; Solution = 'Logger.sln'; Projects = 1; Open = @('Logger\main.cpp') }
    c2084 = @{ Folder = 'C2084'; Solution = 'Tally.sln'; Projects = 1; Open = @('Tally\main.cpp') }
    c4996 = @{ Folder = 'C4996'; Solution = 'Copier.sln'; Projects = 1; Open = @('Copier\main.cpp') }
    c2001 = @{ Folder = 'C2001'; Solution = 'Paths.sln'; Projects = 1; Open = @('Paths\main.cpp') }
    c4430 = @{ Folder = 'C4430'; Solution = 'Maths.sln'; Projects = 1; Open = @('Maths\main.cpp') }
    c4244 = @{ Folder = 'C4244'; Solution = 'Grades.sln'; Projects = 1; Open = @('Grades\main.cpp') }
    lnk1120 = @{ Folder = 'Lnk1120'; Solution = 'Totals.sln'; Projects = 1; Open = @('Totals\main.cpp') }
    lnk1112 = @{ Folder = 'Lnk1112'; Solution = 'Sensors.sln'; Projects = 1; Open = @('Sensors\main.cpp') }
    c4267 = @{ Folder = 'C4267'; Solution = 'Roster.sln'; Projects = 1; Open = @('Roster\main.cpp') }
    msb3073 = @{ Folder = 'Msb3073'; Solution = 'Launcher.sln'; Projects = 1; Open = @('Launcher\main.cpp') }
    msb8020 = @{ Folder = 'Msb8020'; Solution = 'Legacy.sln'; Projects = 1; Open = @('Legacy\main.cpp') }
    fixall = @{ Folder = 'FixBuildErrors'; Solution = 'Library.sln'; Projects = 1; Open = @('Library\main.cpp') }
    analysis = @{ Folder = 'ProjectAnalysis'; Solution = 'Storefront.sln'; Projects = 2; Open = @('Storefront\main.cpp') }
    review = @{ Folder = 'CodeReview'; Solution = 'Ledger.sln'; Projects = 1; Open = @('Ledger\main.cpp') }
    crash = @{ Folder = 'CrashAnalysis'; Solution = 'Loyalty.sln'; Projects = 1; Open = @('Loyalty\main.cpp') }
    dump = @{ Folder = 'DumpAnalysis'; Solution = 'Orders.sln'; Projects = 1; Open = @('Orders\main.cpp') }
    speedup = @{ Folder = 'SpeedUpBuilds'; Solution = 'Renderer.sln'; Projects = 1; Open = @('Renderer\main.cpp') }
    upgrade = @{ Folder = 'UpgradeProject'; Solution = 'Archive.sln'; Projects = 1; Open = @('Archive\main.cpp') }
    pch = @{ Folder = 'PrecompiledHeaders'; Solution = 'Catalog.sln'; Projects = 1; Open = @('Catalog\main.cpp') }
}

[CppPilot.ManualScenarios.RetryMessageFilter]::Register()
if ($Provider) { Update-Preferences @{ AgentProvider = $Provider; AgentProviderSelected = $true } }
# English answers and no remembered permissions, which name local folders.
Update-Preferences @{ UiLanguage = 'en'; PersistentPermissions = @(); CrashNotificationsEnabled = $true }
$failed = 0
$vs = $null
try {
    foreach ($name in $Video) {
        foreach ($kind in $Part) {
            $takeName = "$name-$kind"
            # Feature videos have no manual part.
            if (-not $takes.ContainsKey($takeName)) { continue }
            Write-Step "Take $takeName"
            $demo = $demos[$name]
            $folder = New-DemoCopy $demo.Folder ([IO.Path]::GetFileNameWithoutExtension($demo.Solution))
            $vs = Start-Instance (Join-Path $folder $demo.Solution) $demo.Projects
            try {
                Set-Layout $vs $demo.Open
                try { Start-Take $takeName $vs; & $takes[$takeName] $vs }
                finally { Stop-Take }
            } catch {
                $failed++
                Write-Step ("  FAILED: " + $_.Exception.Message + ' (line ' + $_.InvocationInfo.ScriptLineNumber + ')')
            } finally {
                if (-not ($KeepOpen -and $name -eq $Video[-1] -and $kind -eq $Part[-1])) { Stop-Instance $vs }
            }
        }
    }
} finally {
    [CppPilot.ManualScenarios.RetryMessageFilter]::Revoke()
    if (-not $KeepOpen) { Restore-Preferences } else { Write-Step 'Preferences are restored when you rerun without -KeepOpen; close the instance first.' }
}
Write-Step ("{0} take(s) failed." -f $failed)
exit ([int]($failed -gt 0))
