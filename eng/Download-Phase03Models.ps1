param(
    [string]$Destination = (Join-Path $PSScriptRoot '..\artifacts\models\phase03')
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$manifestPath = Join-Path $PSScriptRoot 'phase03-models.json'
$manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
$destinationRoot = [System.IO.Path]::GetFullPath($Destination)
New-Item -ItemType Directory -Path $destinationRoot -Force | Out-Null

$downloadedModels = New-Object System.Collections.Generic.List[object]
$downloadedConfigurations = New-Object System.Collections.Generic.List[object]
foreach ($model in $manifest.models) {
    $relativePath = $model.local_path.Replace('\', [System.IO.Path]::DirectorySeparatorChar)
    $modelPath = Join-Path $destinationRoot $relativePath
    $modelDirectory = Split-Path -Parent $modelPath
    New-Item -ItemType Directory -Path $modelDirectory -Force | Out-Null

    if (Test-Path -LiteralPath $modelPath) {
        $actualHash = (Get-FileHash -LiteralPath $modelPath -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($actualHash -ne $model.sha256) {
            throw "Existing model file '$modelPath' does not match the pinned SHA-256; it was not overwritten."
        }
    }
    else {
        $url = "https://huggingface.co/$($model.repository)/resolve/$($model.revision)/$($model.file)?download=true"
        $temporaryPath = "$modelPath.$PID.download"
        try {
            Invoke-WebRequest -Uri $url -OutFile $temporaryPath
            $actualHash = (Get-FileHash -LiteralPath $temporaryPath -Algorithm SHA256).Hash.ToLowerInvariant()
            if ($actualHash -ne $model.sha256) {
                throw "Downloaded model '$($model.model_id)' failed its pinned SHA-256 check."
            }

            Move-Item -LiteralPath $temporaryPath -Destination $modelPath
        }
        finally {
            if (Test-Path -LiteralPath $temporaryPath) {
                Remove-Item -LiteralPath $temporaryPath
            }
        }
    }

    $downloadedModels.Add([ordered]@{
        model_id = $model.model_id
        repository = $model.repository
        revision = $model.revision
        license_metadata = $model.license_metadata
        local_path = $model.local_path
        sha256 = $model.sha256
        size_bytes = (Get-Item -LiteralPath $modelPath).Length
        model_card = $model.model_card
    })
}

foreach ($configuration in $manifest.configuration_files) {
    $relativePath = $configuration.local_path.Replace('\', [System.IO.Path]::DirectorySeparatorChar)
    $configurationPath = Join-Path $destinationRoot $relativePath
    $configurationDirectory = Split-Path -Parent $configurationPath
    New-Item -ItemType Directory -Path $configurationDirectory -Force | Out-Null

    if (Test-Path -LiteralPath $configurationPath) {
        $actualHash = (Get-FileHash -LiteralPath $configurationPath -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($actualHash -ne $configuration.sha256) {
            throw "Existing configuration file '$configurationPath' does not match the pinned SHA-256; it was not overwritten."
        }
    }
    else {
        $url = "https://huggingface.co/$($configuration.repository)/resolve/$($configuration.revision)/$($configuration.file)?download=true"
        $temporaryPath = "$configurationPath.$PID.download"
        try {
            Invoke-WebRequest -Uri $url -OutFile $temporaryPath
            $actualHash = (Get-FileHash -LiteralPath $temporaryPath -Algorithm SHA256).Hash.ToLowerInvariant()
            if ($actualHash -ne $configuration.sha256) {
                throw "Downloaded configuration '$($configuration.config_id)' failed its pinned SHA-256 check."
            }

            Move-Item -LiteralPath $temporaryPath -Destination $configurationPath
        }
        finally {
            if (Test-Path -LiteralPath $temporaryPath) {
                Remove-Item -LiteralPath $temporaryPath
            }
        }
    }

    $downloadedConfigurations.Add([ordered]@{
        config_id = $configuration.config_id
        repository = $configuration.repository
        revision = $configuration.revision
        local_path = $configuration.local_path
        sha256 = $configuration.sha256
        size_bytes = (Get-Item -LiteralPath $configurationPath).Length
    })
}

$provenance = [ordered]@{
    schema_version = $manifest.schema_version
    model_set_id = $manifest.model_set_id
    candidate_status = $manifest.candidate_status
    retrieved_at_utc = [DateTimeOffset]::UtcNow.ToString('O')
    runtime = $manifest.runtime
    models = $downloadedModels.ToArray()
    configuration_files = $downloadedConfigurations.ToArray()
}
$provenancePath = Join-Path $destinationRoot 'model-provenance.json'
$utf8 = New-Object System.Text.UTF8Encoding -ArgumentList $false
[System.IO.File]::WriteAllText($provenancePath, ($provenance | ConvertTo-Json -Depth 6), $utf8)

Write-Output "Verified $($downloadedModels.Count) pinned Phase 03 model file(s); provenance written to '$provenancePath'."
