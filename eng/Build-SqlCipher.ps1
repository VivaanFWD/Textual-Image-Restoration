param(
    [Parameter(Mandatory = $true)][string]$VcpkgExecutable
)

$ErrorActionPreference = 'Stop'
$manifestRoot = Join-Path $PSScriptRoot 'sqlcipher'
$vcpkgExecutable = (Resolve-Path -LiteralPath $VcpkgExecutable).Path

if (-not (Test-Path -LiteralPath (Join-Path $manifestRoot 'vcpkg.json'))) {
    throw "SQLCipher vcpkg manifest was not found at $manifestRoot."
}

Push-Location -LiteralPath $manifestRoot
try {
    & $vcpkgExecutable install --triplet x64-windows
    if ($LASTEXITCODE -ne 0) {
        throw "vcpkg failed to build the pinned SQLCipher native dependencies (exit code $LASTEXITCODE)."
    }
}
finally {
    Pop-Location
}

$nativeDirectory = Join-Path $manifestRoot 'vcpkg_installed\x64-windows\bin'
$requiredFiles = @('sqlcipher.dll', 'libcrypto-3-x64.dll', 'libssl-3-x64.dll')
foreach ($file in $requiredFiles) {
    if (-not (Test-Path -LiteralPath (Join-Path $nativeDirectory $file))) {
        throw "The SQLCipher build did not produce the required runtime file '$file' in $nativeDirectory."
    }
}

$installedDirectory = Join-Path $manifestRoot 'vcpkg_installed\x64-windows'
$requiredNotices = @(
    'share\sqlcipher\copyright',
    'share\openssl\copyright'
)
foreach ($notice in $requiredNotices) {
    if (-not (Test-Path -LiteralPath (Join-Path $installedDirectory $notice))) {
        throw "The SQLCipher build is missing the required third-party notice '$notice'."
    }
}

$nativeFileHashes = [ordered]@{}
foreach ($file in $requiredFiles) {
    $nativeFileHashes[$file] = 'sha256:' + (Get-FileHash -LiteralPath (Join-Path $nativeDirectory $file) -Algorithm SHA256).Hash.ToLowerInvariant()
}

$vcpkgConfiguration = Get-Content -LiteralPath (Join-Path $manifestRoot 'vcpkg-configuration.json') -Raw | ConvertFrom-Json
$vcpkgVersion = (& $vcpkgExecutable version 2>&1 | Out-String).Trim()
if ($LASTEXITCODE -ne 0 -or [string]::IsNullOrWhiteSpace($vcpkgVersion)) {
    throw "Could not capture the vcpkg tool version (exit code $LASTEXITCODE)."
}

$buildInfo = [ordered]@{
    vcpkg_registry_baseline = $vcpkgConfiguration.'default-registry'.baseline
    vcpkg_version = $vcpkgVersion
    vcpkg_executable_sha256 = 'sha256:' + (Get-FileHash -LiteralPath $vcpkgExecutable -Algorithm SHA256).Hash.ToLowerInvariant()
    triplet = 'x64-windows'
    sqlcipher_version = '4.6.1'
    openssl_version = '3.5.10'
    sqlitepclraw_provider = 'SQLitePCLRaw.provider.sqlcipher'
    sqlitepclraw_provider_version = '3.0.5'
    native_file_sha256 = $nativeFileHashes
}
$buildInfoPath = Join-Path $installedDirectory 'textualimage-sqlcipher-build-info.json'
$utf8 = New-Object System.Text.UTF8Encoding -ArgumentList $false
[System.IO.File]::WriteAllText($buildInfoPath, ($buildInfo | ConvertTo-Json -Depth 4), $utf8)

Write-Host "SQLCipher native build is ready at $nativeDirectory"
