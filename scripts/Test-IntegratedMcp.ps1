param([string]$CodexPath = 'codex')

# Optional smoke check against the installed Codex MCP client. Uses a test backend,
# never starts a model turn and never runs a Visual Studio build.
$ErrorActionPreference = 'Stop'
$repositoryRoot = Split-Path -Parent $PSScriptRoot
$testDirectory = Join-Path $repositoryRoot 'tests\CppPilot.Tests\bin\Release\net472'
$testAssemblyPath = Join-Path $testDirectory 'CppPilot.Tests.exe'
if (-not (Test-Path -LiteralPath $testAssemblyPath)) {
    throw 'Build the CppPilot.Tests project in Release before running this check.'
}
[Reflection.Assembly]::LoadFrom((Join-Path $testDirectory 'Newtonsoft.Json.dll')) | Out-Null
$library = [Reflection.Assembly]::LoadFrom((Join-Path $testDirectory 'CppPilot.dll'))
$tests = [Reflection.Assembly]::LoadFrom($testAssemblyPath)
$flags = [Reflection.BindingFlags]'Static,Instance,NonPublic,Public'
$hostType = $library.GetType('CppPilot.VisualStudioMcpHost')
$constructor = $hostType.GetConstructors($flags)[0]
$stub = $tests.GetType('CppPilot.Tests.Program').GetMethod('McpReadStubAsync', $flags)
$callback = [Delegate]::CreateDelegate($constructor.GetParameters()[0].ParameterType, $stub)
$hostInstance = $constructor.Invoke(@($callback, $null))
$process = $null
$workspacePath = Join-Path $repositoryRoot 'src\CppPilot\obj'

function Send-Rpc($Rpc) {
    $process.StandardInput.WriteLine(($Rpc | ConvertTo-Json -Depth 15 -Compress))
    $process.StandardInput.Flush()
}

function Read-RpcReply([int]$Id) {
    $timer = [Diagnostics.Stopwatch]::StartNew()
    while ($timer.Elapsed.TotalSeconds -lt 30) {
        $pendingLine = $process.StandardOutput.ReadLineAsync()
        if (-not $pendingLine.Wait([TimeSpan]::FromSeconds(30 - $timer.Elapsed.TotalSeconds))) {
            throw 'Codex MCP validation timed out.'
        }
        if ($null -eq $pendingLine.Result) { throw 'Codex closed its RPC stream.' }
        $reply = $pendingLine.Result | ConvertFrom-Json
        if ($reply.id -eq $Id) {
            if ($reply.error) { throw ('Codex rejected RPC ' + $Id + ': ' + $reply.error.message) }
            return $reply.result
        }
    }
    throw 'Codex MCP validation timed out.'
}

try {
    $configPath = $hostType.GetMethod('GetConfigurationPath', $flags).Invoke($hostInstance, @($null, $true))
    $configurationType = $library.GetType('CppPilot.AgentMcpConfiguration')
    $overrides = $configurationType.GetMethod('CreateCodexArguments', $flags).Invoke($null, @($configPath))
    $start = New-Object Diagnostics.ProcessStartInfo
    $start.FileName = (Get-Command $CodexPath).Source
    # Codex merges -c overrides with config.toml, so the user's other MCP servers still start;
    # the check below only looks at cpppilot_visualstudio.
    $start.Arguments = '-c mcp_servers={} -c mcp_optional_startup_grace_ms=0' + $overrides + ' app-server'
    $start.WorkingDirectory = $workspacePath
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.RedirectStandardInput = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    # StandardInput follows the console encoding; under a UTF-8 console it would
    # send a BOM at startup, which Codex rejects as invalid JSON.
    $consoleInputEncoding = [Console]::InputEncoding
    try {
        [Console]::InputEncoding = New-Object Text.UTF8Encoding $false
        $process = [Diagnostics.Process]::Start($start)
    }
    finally {
        [Console]::InputEncoding = $consoleInputEncoding
    }
    $stderr = $process.StandardError.ReadToEndAsync()
    Send-Rpc @{ id = 1; method = 'initialize'; params = @{ clientInfo = @{ name = 'cpppilot_mcp_validation'; version = '1.0.0' }; capabilities = @{} } }
    Read-RpcReply 1 | Out-Null
    Send-Rpc @{ method = 'initialized'; params = @{} }
    Send-Rpc @{ id = 2; method = 'thread/start'; params = @{ cwd = $workspacePath; sandbox = 'read-only'; approvalPolicy = 'on-request'; ephemeral = $true } }
    $thread = Read-RpcReply 2
    Send-Rpc @{ id = 3; method = 'mcpServerStatus/list'; params = @{ threadId = $thread.thread.id; detail = 'toolsAndAuthOnly'; limit = 100 } }
    $status = Read-RpcReply 3
    $integrated = @($status.data | Where-Object { $_.name -eq 'cpppilot_visualstudio' })
    if ($integrated.Count -ne 1 -or @($integrated[0].tools.PSObject.Properties).Count -ne 9) {
        throw 'Codex did not discover the nine integrated Visual Studio tools.'
    }
    Write-Output 'PASS: installed Codex connected to the integrated HTTP MCP server and discovered all nine tools.'
}
finally {
    if ($null -ne $process) {
        if (-not $process.HasExited) { $process.Kill(); $process.WaitForExit(3000) | Out-Null }
        $process.Dispose()
    }
    $hostInstance.Dispose()
}
