param(
    [Parameter(Mandatory = $true)][string]$RepositoryRoot,
    [Parameter(Mandatory = $true)][string]$OutputPath,
    [Parameter(Mandatory = $true)][string]$ApplicationVersion,
    [Parameter(Mandatory = $true)][string]$ApiProtocolVersion,
    [Parameter(Mandatory = $true)][string]$DatabaseSchemaVersion,
    [Parameter(Mandatory = $true)][string]$DocumentSetRevision
)

$ErrorActionPreference = 'Stop'
$root = [System.IO.Path]::GetFullPath($RepositoryRoot)

function Get-HashForFiles {
    param([System.IO.FileInfo[]]$Files, [string]$BasePath)

    $entries = New-Object System.Collections.Generic.List[string]
    foreach ($file in ($Files | Sort-Object FullName)) {
        $relativePath = $file.FullName.Substring($BasePath.Length).TrimStart('\', '/').Replace('\', '/')
        $fileHash = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
        $entries.Add("$relativePath`:$fileHash")
    }

    if ($entries.Count -eq 0) {
        return 'sha256:none'
    }

    $content = [System.Text.Encoding]::UTF8.GetBytes(($entries -join "`n"))
    $sha = [System.Security.Cryptography.SHA256]::Create()
    try {
        return 'sha256:' + [BitConverter]::ToString($sha.ComputeHash($content)).Replace('-', '').ToLowerInvariant()
    }
    finally {
        $sha.Dispose()
    }
}

$excludedSegments = @('.git', '.vs', 'bin', 'obj', 'artifacts', 'TestResults', 'node_modules', 'vcpkg_installed')
$sourceFileList = New-Object System.Collections.Generic.List[System.IO.FileInfo]
$directoryQueue = New-Object System.Collections.Generic.Queue[string]
$directoryQueue.Enqueue($root)
while ($directoryQueue.Count -gt 0) {
    $currentDirectory = $directoryQueue.Dequeue()
    foreach ($file in (Get-ChildItem -LiteralPath $currentDirectory -File)) {
        if ($file.Name -notmatch '_wpftmp\.csproj$') {
            $sourceFileList.Add($file)
        }
    }

    foreach ($directory in (Get-ChildItem -LiteralPath $currentDirectory -Directory)) {
        if ($excludedSegments -notcontains $directory.Name) {
            $directoryQueue.Enqueue($directory.FullName)
        }
    }
}
$sourceFiles = $sourceFileList.ToArray()
$lockFiles = @($sourceFiles | Where-Object { $_.Name -eq 'packages.lock.json' })
$sourceTreeHash = Get-HashForFiles -Files $sourceFiles -BasePath $root
$dependencyLockHash = Get-HashForFiles -Files $lockFiles -BasePath $root

$sourceRevision = $env:TEXTUALIMAGE_SOURCE_REVISION
if ([string]::IsNullOrWhiteSpace($sourceRevision)) {
    try {
        $sourceRevision = (& git -C $root rev-parse HEAD 2>$null | Out-String).Trim()
    }
    catch {
        $sourceRevision = ''
    }
}
if ([string]::IsNullOrWhiteSpace($sourceRevision)) {
    $sourceRevision = 'uncommitted'
}

$buildId = $env:TEXTUALIMAGE_BUILD_ID
if ([string]::IsNullOrWhiteSpace($buildId)) {
    $buildId = 'local-' + [Guid]::NewGuid().ToString('N')
}

$manifest = [ordered]@{
    application_version = $ApplicationVersion
    build_id = $buildId
    source_revision = $sourceRevision
    source_tree_hash = $sourceTreeHash
    build_timestamp_utc = [DateTimeOffset]::UtcNow.ToString('O')
    api_protocol_version = $ApiProtocolVersion
    database_schema_version = $DatabaseSchemaVersion
    document_set_revision = $DocumentSetRevision
    dependency_lock_hash = $dependencyLockHash
}

$outputDirectory = Split-Path -Parent $OutputPath
if (-not (Test-Path -LiteralPath $outputDirectory)) {
    New-Item -ItemType Directory -Path $outputDirectory -Force | Out-Null
}
$json = $manifest | ConvertTo-Json -Depth 4
$utf8 = New-Object System.Text.UTF8Encoding -ArgumentList $false
[System.IO.File]::WriteAllText($OutputPath, $json, $utf8)
