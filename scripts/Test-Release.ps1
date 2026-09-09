param([switch]$NoRestore)

$ErrorActionPreference = "Stop"
$repositoryRoot = Split-Path -Parent $PSScriptRoot
Push-Location $repositoryRoot
try {
    if (-not $NoRestore) {
        dotnet restore CppPilot.sln --locked-mode
        if ($LASTEXITCODE -ne 0) { throw "Dependency restore failed." }
    }

    dotnet build src/CppPilot/CppPilot.csproj -c Release --no-restore
    if ($LASTEXITCODE -ne 0) { throw "Visual Studio 2022+ VSIX build failed." }

    $vswhere = Join-Path ${env:ProgramFiles(x86)} `
        "Microsoft Visual Studio/Installer/vswhere.exe"
    if (-not (Test-Path -LiteralPath $vswhere)) {
        throw "vswhere.exe was not found. Install Visual Studio Build Tools."
    }
    $msbuild = & $vswhere -latest -products * -requires Microsoft.Component.MSBuild `
        -find "MSBuild\**\Bin\MSBuild.exe" | Select-Object -First 1
    if ([string]::IsNullOrWhiteSpace($msbuild)) {
        throw "Full-framework MSBuild was not found."
    }

    & $msbuild src/CppPilot.VS2019/CppPilot.VS2019.csproj /t:Build `
        /p:Configuration=Release /p:RestoreLockedMode=true /m /v:minimal
    if ($LASTEXITCODE -ne 0) { throw "Visual Studio 2019 VSIX build failed." }

    dotnet run --project tests/CppPilot.Tests/CppPilot.Tests.csproj `
        -c Release --no-restore
    if ($LASTEXITCODE -ne 0) { throw "CppPilot regression tests failed." }

    & "$repositoryRoot/tests/Test-VsixPackages.ps1"
    if ($LASTEXITCODE -ne 0) { throw "VSIX package tests failed." }

    Write-Host "CppPilot 1.1-1.6 release validation passed."
}
finally {
    Pop-Location
}
