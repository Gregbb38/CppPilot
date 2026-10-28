param(
    [string]$ExpectedVersion = "1.12.4",
    [string]$Vs2022Package = "src/CppPilot/bin/Release/net472/CppPilot.vsix",
    [string]$Vs2019Package = "src/CppPilot.VS2019/bin/Release/net472/CppPilot.VS2019.vsix"
)

$ErrorActionPreference = "Stop"
$repositoryRoot = Split-Path -Parent $PSScriptRoot
Add-Type -AssemblyName System.IO.Compression.FileSystem

function Assert-Condition {
    param([bool]$Condition, [string]$Message)
    if (-not $Condition) {
        throw $Message
    }
}

function Resolve-RepositoryPath {
    param([string]$Path)
    if ([IO.Path]::IsPathRooted($Path)) {
        return [IO.Path]::GetFullPath($Path)
    }

    return [IO.Path]::GetFullPath((Join-Path $repositoryRoot $Path))
}

function Read-ZipText {
    param(
        [IO.Compression.ZipArchive]$Archive,
        [string]$EntryName
    )
    $entry = $Archive.GetEntry($EntryName)
    Assert-Condition ($null -ne $entry) "Missing VSIX entry: $EntryName"
    $reader = [IO.StreamReader]::new($entry.Open())
    try {
        return $reader.ReadToEnd()
    }
    finally {
        $reader.Dispose()
    }
}

function Test-VsixPackage {
    param(
        [string]$Path,
        [string]$ExpectedIdentity,
        [string]$ExpectedAssembly,
        [string]$ExpectedTargetRange,
        [bool]$RequiresAmd64,
        [bool]$RequiresBundledNewtonsoft
    )

    $resolvedPath = Resolve-RepositoryPath $Path
    Assert-Condition (Test-Path -LiteralPath $resolvedPath -PathType Leaf) `
        "VSIX package was not built: $resolvedPath"
    Assert-Condition ((Get-Item -LiteralPath $resolvedPath).Length -gt 10000) `
        "VSIX package is unexpectedly small: $resolvedPath"

    $archive = [IO.Compression.ZipFile]::OpenRead($resolvedPath)
    try {
        $entryNames = @($archive.Entries | ForEach-Object FullName)
        $requiredEntries = @(
            "extension.vsixmanifest",
            $ExpectedAssembly,
            ($ExpectedAssembly -replace "\.dll$", ".pkgdef"),
            "Assets/CppPilot.png",
            "CHANGELOG.md",
            "PRIVACY.md",
            "LICENSE",
            "THIRD-PARTY-NOTICES.md",
            "[Content_Types].xml",
            "manifest.json",
            "catalog.json"
        )
        foreach ($requiredEntry in $requiredEntries) {
            Assert-Condition ($entryNames -contains $requiredEntry) `
                "$ExpectedIdentity is missing $requiredEntry."
        }

        Assert-Condition (($entryNames -contains "Newtonsoft.Json.dll") `
                -eq $RequiresBundledNewtonsoft) `
            "$ExpectedIdentity has an invalid Newtonsoft.Json packaging contract."

        [xml]$manifest = Read-ZipText $archive "extension.vsixmanifest"
        $identity = @($manifest.SelectNodes("//*[local-name()='Identity']"))[0]
        Assert-Condition ($identity.Id -eq $ExpectedIdentity) `
            "VSIX identity changed: $($identity.Id)"
        Assert-Condition ($identity.Version -eq $ExpectedVersion) `
            "VSIX version $($identity.Version) does not match $ExpectedVersion."

        $targets = @($manifest.SelectNodes("//*[local-name()='InstallationTarget']"))
        Assert-Condition ($targets.Count -eq 3) `
            "$ExpectedIdentity must target Community, Pro, and Enterprise."
        $expectedEditions = @(
            "Microsoft.VisualStudio.Community",
            "Microsoft.VisualStudio.Pro",
            "Microsoft.VisualStudio.Enterprise"
        )
        foreach ($target in $targets) {
            Assert-Condition ($expectedEditions -contains $target.Id) `
                "Unexpected Visual Studio edition in ${ExpectedIdentity}: $($target.Id)"
            Assert-Condition ($target.Version -eq $ExpectedTargetRange) `
                "Invalid Visual Studio range in ${ExpectedIdentity}: $($target.Version)"
            $architecture = @($target.SelectNodes("./*[local-name()='ProductArchitecture']"))
            if ($RequiresAmd64) {
                Assert-Condition ($architecture.Count -eq 1 `
                        -and $architecture[0].InnerText -eq "amd64") `
                    "$ExpectedIdentity must be packaged for amd64 Visual Studio."
            }
            else {
                Assert-Condition ($architecture.Count -eq 0) `
                    "$ExpectedIdentity must retain the VS2019 architecture contract."
            }
        }

        $asset = @($manifest.SelectNodes("//*[local-name()='Asset' and @Type='Microsoft.VisualStudio.VsPackage']"))[0]
        Assert-Condition ($null -ne $asset `
                -and $asset.Path -eq ($ExpectedAssembly -replace "\.dll$", ".pkgdef")) `
            "$ExpectedIdentity does not point to its generated package definition."

        $pkgdefName = $ExpectedAssembly -replace "\.dll$", ".pkgdef"
        $pkgdef = Read-ZipText $archive $pkgdefName
        $expectedAssemblyName = $ExpectedAssembly -replace "\.dll$", ""
        Assert-Condition ($pkgdef.Contains($expectedAssemblyName)) `
            "$ExpectedIdentity package definition does not reference its assembly."

        $assemblyEntry = $archive.GetEntry($ExpectedAssembly)
        Assert-Condition ($assemblyEntry.Length -gt 50000) `
            "$ExpectedIdentity contains an unexpectedly small extension assembly."
        $assemblyPath = Join-Path (Split-Path -Parent $resolvedPath) $ExpectedAssembly
        Assert-Condition (Test-Path -LiteralPath $assemblyPath -PathType Leaf) `
            "Built assembly was not found beside $ExpectedIdentity."
        $sha256 = [Security.Cryptography.SHA256]::Create()
        try {
            $entryStream = $assemblyEntry.Open()
            try {
                $packagedHash = [BitConverter]::ToString(
                    $sha256.ComputeHash($entryStream)).Replace("-", "")
            }
            finally {
                $entryStream.Dispose()
            }
        }
        finally {
            $sha256.Dispose()
        }
        $builtHash = (Get-FileHash -Algorithm SHA256 -LiteralPath $assemblyPath).Hash
        Assert-Condition ($packagedHash -eq $builtHash) `
            "$ExpectedIdentity contains a stale extension assembly."
    }
    finally {
        $archive.Dispose()
    }

    Write-Host "PASS $ExpectedIdentity ($ExpectedTargetRange)"
}

Test-VsixPackage `
    -Path $Vs2022Package `
    -ExpectedIdentity "CppPilot.e2b3ac36-7184-4e7d-be91-ba4c9984df91" `
    -ExpectedAssembly "CppPilot.dll" `
    -ExpectedTargetRange "[17.0,19.0)" `
    -RequiresAmd64 $true `
    -RequiresBundledNewtonsoft $false

Test-VsixPackage `
    -Path $Vs2019Package `
    -ExpectedIdentity "CppPilot.VS2019.e2b3ac36-7184-4e7d-be91-ba4c9984df91" `
    -ExpectedAssembly "CppPilot.VS2019.dll" `
    -ExpectedTargetRange "[16.0,17.0)" `
    -RequiresAmd64 $false `
    -RequiresBundledNewtonsoft $true

Write-Host "2/2 VSIX package tests passed."
