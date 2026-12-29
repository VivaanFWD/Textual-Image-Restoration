param(
    [switch]$Phase03,
    [switch]$Phase03RealImages,
    [switch]$Phase03EndToEnd
)

$ErrorActionPreference = 'Stop'
if (@($Phase03, $Phase03RealImages, $Phase03EndToEnd).Where({ $_ }).Count -gt 1) {
    throw 'Choose only one Phase 03 test mode.'
}
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$artifacts = Join-Path $root 'artifacts'
$runId = [Guid]::NewGuid().ToString('N')
$trxDirectory = Join-Path $artifacts 'trx'
$trxPath = Join-Path $trxDirectory "$runId.trx"
$environmentPath = Join-Path $artifacts "$runId.environment.json"
$ledgerPath = Join-Path $artifacts 'test-evidence.sqlite'
$manifestPath = Join-Path $root 'tools\TextualImage.TestEvidence\bin\Debug\net10.0\version-manifest.json'
$casesPath = if ($Phase03EndToEnd) {
    Join-Path $root 'eng\phase03-end-to-end-test-cases.json'
} elseif ($Phase03RealImages) {
    Join-Path $root 'eng\phase03-real-image-test-cases.json'
} elseif ($Phase03) {
    Join-Path $root 'eng\phase03-test-cases.json'
} else {
    Join-Path $root 'eng\test-cases.json'
}
$testEvidenceProject = Join-Path $root 'tools\TextualImage.TestEvidence\TextualImage.TestEvidence.csproj'

function Protect-TrxArtifact {
    param([string]$Path, [string]$WorkspaceRoot)

    $document = New-Object System.Xml.XmlDocument
    $document.PreserveWhitespace = $true
    $document.Load($Path)
    $document.DocumentElement.SetAttribute('name', 'TextualImage local test run')
    $document.DocumentElement.RemoveAttribute('runUser')

    foreach ($element in $document.SelectNodes("//*[local-name()='UnitTestResult']")) {
        $element.RemoveAttribute('computerName')
        $element.RemoveAttribute('relativeResultsDirectory')
    }

    foreach ($element in $document.SelectNodes("//*[local-name()='UnitTest' or local-name()='TestMethod' or local-name()='Deployment']")) {
        $element.RemoveAttribute('storage')
        $element.RemoveAttribute('codeBase')
        $element.RemoveAttribute('runDeploymentRoot')
    }

    $escapedWorkspaceRoot = [System.Text.RegularExpressions.Regex]::Escape($WorkspaceRoot)
    foreach ($textNode in $document.SelectNodes('//text()')) {
        $textNode.Value = [System.Text.RegularExpressions.Regex]::Replace(
            $textNode.Value,
            $escapedWorkspaceRoot,
            '[REDACTED_WORKSPACE]',
            [System.Text.RegularExpressions.RegexOptions]::IgnoreCase)
    }

    $document.Save($Path)
}

New-Item -ItemType Directory -Path $trxDirectory -Force | Out-Null
$env:TEXTUALIMAGE_BUILD_ID = $runId
$env:TEXTUALIMAGE_SOURCE_REVISION = 'uncommitted'
try {
    $revision = (& git -C $root rev-parse HEAD 2>$null | Out-String).Trim()
    if (-not [string]::IsNullOrWhiteSpace($revision)) {
        $env:TEXTUALIMAGE_SOURCE_REVISION = $revision
    }
}
catch {
}

$sqlCipherDll = Join-Path $root 'eng\sqlcipher\vcpkg_installed\x64-windows\bin\sqlcipher.dll'
$sqlCipherBuildInfoPath = Join-Path $root 'eng\sqlcipher\vcpkg_installed\x64-windows\textualimage-sqlcipher-build-info.json'
if ((-not (Test-Path -LiteralPath $sqlCipherDll) -or -not (Test-Path -LiteralPath $sqlCipherBuildInfoPath)) -and
    -not [string]::IsNullOrWhiteSpace($env:VCPKG_EXE)) {
    & powershell.exe -NoLogo -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'eng\Build-SqlCipher.ps1') -VcpkgExecutable $env:VCPKG_EXE
    if ($LASTEXITCODE -ne 0) {
        Write-Warning "SQLCipher source build failed with exit code $LASTEXITCODE. The registered integration test will be recorded as not run if the solution build cannot proceed."
    }
}

$cpuName = $null
$ramBytes = $null
$windowsProductName = $null
$windowsVersion = $null
$windowsBuildNumber = $null
try {
    $cpuName = (Get-CimInstance -ClassName Win32_Processor | Select-Object -First 1 -ExpandProperty Name)
    $ramBytes = (Get-CimInstance -ClassName Win32_ComputerSystem).TotalPhysicalMemory
    $operatingSystem = Get-CimInstance -ClassName Win32_OperatingSystem
    $windowsProductName = $operatingSystem.Caption
    $windowsVersion = $operatingSystem.Version
    $windowsBuildNumber = $operatingSystem.BuildNumber
}
catch {
}
$environment = [ordered]@{
    os_description = [System.Runtime.InteropServices.RuntimeInformation]::OSDescription
    windows_product_name = $windowsProductName
    windows_version = $windowsVersion
    windows_build_number = $windowsBuildNumber
    os_architecture = [System.Runtime.InteropServices.RuntimeInformation]::OSArchitecture.ToString()
    process_architecture = [System.Runtime.InteropServices.RuntimeInformation]::ProcessArchitecture.ToString()
    powershell_host_runtime = [System.Runtime.InteropServices.RuntimeInformation]::FrameworkDescription
    runtime = 'not_run'
    runtime_requested_version = 'not_run'
    dotnet_sdk_version = 'not_run'
    dotnet_runtime_inventory = 'not_run'
    resolved_runtime_path = 'not_run'
    processor_count = [Environment]::ProcessorCount
    processor_model = $cpuName
    total_ram_bytes = $ramBytes
}
$testFilter = 'FullyQualifiedName!~Phase03'
if ($Phase03 -or $Phase03RealImages -or $Phase03EndToEnd) {
    $modelRoot = Join-Path $artifacts 'models\phase03'
    $modelManifestPath = Join-Path $root 'eng\phase03-models.json'
    $modelManifest = Get-Content -LiteralPath $modelManifestPath -Raw | ConvertFrom-Json
    $verifiedModels = @(
        foreach ($model in $modelManifest.models) {
            $modelPath = Join-Path $modelRoot $model.local_path
            if (-not (Test-Path -LiteralPath $modelPath -PathType Leaf)) {
                throw "Pinned Phase 03 model '$($model.model_id)' is missing. Run eng\Download-Phase03Models.ps1 first."
            }

            $actualHash = (Get-FileHash -LiteralPath $modelPath -Algorithm SHA256).Hash.ToLowerInvariant()
            if ($actualHash -ne $model.sha256) {
                throw "Pinned Phase 03 model '$($model.model_id)' does not match its SHA-256."
            }

            [ordered]@{
                model_id = $model.model_id
                repository = $model.repository
                revision = $model.revision
                license_metadata = $model.license_metadata
                sha256 = $actualHash
                size_bytes = (Get-Item -LiteralPath $modelPath).Length
                input_shape_nchw = $model.input_shape_nchw
                input_shape_mode = $model.input_shape_mode
            }
        }
    )
    $verifiedConfigurations = @(
        foreach ($configuration in $modelManifest.configuration_files) {
            $configurationPath = Join-Path $modelRoot $configuration.local_path
            if (-not (Test-Path -LiteralPath $configurationPath -PathType Leaf)) {
                throw "Pinned Phase 03 configuration '$($configuration.config_id)' is missing. Run eng\Download-Phase03Models.ps1 first."
            }

            $actualHash = (Get-FileHash -LiteralPath $configurationPath -Algorithm SHA256).Hash.ToLowerInvariant()
            if ($actualHash -ne $configuration.sha256) {
                throw "Pinned Phase 03 configuration '$($configuration.config_id)' does not match its SHA-256."
            }

            [ordered]@{
                config_id = $configuration.config_id
                repository = $configuration.repository
                revision = $configuration.revision
                sha256 = $actualHash
                size_bytes = (Get-Item -LiteralPath $configurationPath).Length
            }
        }
    )
    $environment['phase03_model_set'] = [ordered]@{
        model_set_id = $modelManifest.model_set_id
        candidate_status = $modelManifest.candidate_status
        runtime = $modelManifest.runtime
        recognizer_output_mapping = $modelManifest.recognizer_output_mapping
        detector_preprocessing = $modelManifest.detector_preprocessing
        detector_postprocessing = $modelManifest.detector_postprocessing
        models = $verifiedModels
        configuration_files = $verifiedConfigurations
    }
    $env:TEXTUALIMAGE_PHASE03_MODEL_ROOT = $modelRoot
    $env:TEXTUALIMAGE_PHASE03_MODEL_MANIFEST = $modelManifestPath
    if ($Phase03) {
        $testFilter = 'FullyQualifiedName~Phase03ModelProbeTests'
    }
}
if ($Phase03RealImages -or $Phase03EndToEnd) {
    $datasetRoot = Join-Path $artifacts 'datasets\hiertext-test-2024'
    $datasetManifestPath = Join-Path $root 'eng\phase03-datasets.json'
    $datasetManifest = Get-Content -LiteralPath $datasetManifestPath -Raw | ConvertFrom-Json
    $subsetPath = Join-Path $datasetRoot $datasetManifest.subset_manifest.local_path
    $annotationPath = Join-Path $datasetRoot $datasetManifest.annotation_file.local_path
    foreach ($file in @(
        @{ Path = $subsetPath; Hash = $datasetManifest.subset_manifest.sha256; Label = 'licensed subset manifest' },
        @{ Path = $annotationPath; Hash = $datasetManifest.annotation_file.sha256; Label = 'HierText annotations' }
    )) {
        if (-not (Test-Path -LiteralPath $file.Path -PathType Leaf)) {
            throw "Pinned Phase 03 $($file.Label) is missing: '$($file.Path)'."
        }
        $actualHash = (Get-FileHash -LiteralPath $file.Path -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($actualHash -ne $file.Hash) {
            throw "Pinned Phase 03 $($file.Label) does not match its SHA-256."
        }
    }

    $subset = Get-Content -LiteralPath $subsetPath -Raw | ConvertFrom-Json
    if ($subset.dataset_id -ne $datasetManifest.dataset_id -or
        $subset.subset_version -ne $datasetManifest.subset_version -or
        $subset.subset_content_sha256 -ne $datasetManifest.subset_manifest.content_sha256 -or
        $subset.images.Count -ne $datasetManifest.subset_manifest.image_count) {
        throw 'The downloaded Phase 03 dataset does not match its pinned identity or image count.'
    }

    $resolvedDatasetRoot = [System.IO.Path]::GetFullPath($datasetRoot).TrimEnd('\') + '\'
    foreach ($image in $subset.images) {
        if ([System.IO.Path]::IsPathRooted($image.path)) {
            throw "The Phase 03 dataset manifest contains an absolute image path."
        }
        $imagePath = [System.IO.Path]::GetFullPath((Join-Path $datasetRoot $image.path))
        if (-not $imagePath.StartsWith($resolvedDatasetRoot, [System.StringComparison]::OrdinalIgnoreCase)) {
            throw "The Phase 03 dataset manifest contains an image path outside its dataset root."
        }
        if (-not (Test-Path -LiteralPath $imagePath -PathType Leaf)) {
            throw "A pinned Phase 03 dataset image is missing."
        }
        $actualImageHash = (Get-FileHash -LiteralPath $imagePath -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($actualImageHash -ne $image.sha256) {
            throw "A pinned Phase 03 dataset image does not match its SHA-256."
        }
    }

    $environment['phase03_dataset'] = [ordered]@{
        dataset_id = $datasetManifest.dataset_id
        subset_version = $datasetManifest.subset_version
        rights_status = $datasetManifest.rights_status
        image_count = $datasetManifest.subset_manifest.image_count
        annotation_sha256 = $datasetManifest.annotation_file.sha256
        subset_manifest_sha256 = $datasetManifest.subset_manifest.sha256
        subset_content_sha256 = $datasetManifest.subset_manifest.content_sha256
    }
    $env:TEXTUALIMAGE_PHASE03_DATASET_ROOT = $datasetRoot
    if ($Phase03RealImages) {
        $testFilter = 'FullyQualifiedName~Phase03RecognitionEvaluationTests.Recognizer_EvaluatesLicensedGroundTruthWordCrops'
    } else {
        $testFilter = 'FullyQualifiedName~Phase03RecognitionEvaluationTests.DetectorAndRecognizer_EvaluatesFullImages'
    }
}
$environment['native_dependency_build'] = if (Test-Path -LiteralPath $sqlCipherBuildInfoPath) {
    Get-Content -LiteralPath $sqlCipherBuildInfoPath -Raw | ConvertFrom-Json
} else {
    $null
}
$utf8 = New-Object System.Text.UTF8Encoding -ArgumentList $false
[System.IO.File]::WriteAllText($environmentPath, ($environment | ConvertTo-Json -Depth 4), $utf8)

dotnet restore (Join-Path $root 'TextualImage.sln') --locked-mode
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

dotnet build $testEvidenceProject --no-restore
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

dotnet build (Join-Path $root 'TextualImage.sln') --no-restore
$buildExitCode = $LASTEXITCODE

$testExitCode = 1
if ($buildExitCode -eq 0) {
    $runtimeConfigPath = Join-Path $root 'tests\TextualImage.Tests\bin\Debug\net10.0\TextualImage.Tests.runtimeconfig.json'
    $runtimeConfig = Get-Content -LiteralPath $runtimeConfigPath -Raw | ConvertFrom-Json
    $frameworkName = $runtimeConfig.runtimeOptions.framework.name
    $requestedRuntimeVersion = [version]$runtimeConfig.runtimeOptions.framework.version
    $runtimePattern = '^' + [regex]::Escape($frameworkName) + '\s+([0-9]+\.[0-9]+\.[0-9]+)\s+\[([^\]]+)\]'
    $runtimeLines = @(& dotnet --list-runtimes)
    if ($LASTEXITCODE -ne 0) {
        throw "Could not capture the installed .NET runtime inventory (exit code $LASTEXITCODE)."
    }

    $matchingRuntimes = @(
        foreach ($runtimeLine in $runtimeLines) {
            if ($runtimeLine -match $runtimePattern) {
                $availableVersion = [version]$matches[1]
                if ($availableVersion.Major -eq $requestedRuntimeVersion.Major -and
                    $availableVersion.Minor -eq $requestedRuntimeVersion.Minor -and
                    $availableVersion -ge $requestedRuntimeVersion) {
                    [pscustomobject]@{
                        Version = $availableVersion
                        Path = $matches[2]
                    }
                }
            }
        }
    )
    $resolvedRuntime = $matchingRuntimes | Sort-Object -Property Version -Descending | Select-Object -First 1
    if ($null -eq $resolvedRuntime) {
        throw "No installed $frameworkName runtime satisfies the test target version $requestedRuntimeVersion."
    }

    $dotnetSdkVersion = (& dotnet --version 2>$null | Out-String).Trim()
    if ($LASTEXITCODE -ne 0 -or [string]::IsNullOrWhiteSpace($dotnetSdkVersion)) {
        throw "Could not capture the .NET SDK version (exit code $LASTEXITCODE)."
    }

    $environment['runtime'] = "$($runtimeConfig.runtimeOptions.tfm) / $frameworkName $($resolvedRuntime.Version.ToString())"
    $environment['runtime_requested_version'] = $requestedRuntimeVersion.ToString()
    $environment['dotnet_sdk_version'] = $dotnetSdkVersion
    $environment['dotnet_runtime_inventory'] = $runtimeLines -join '; '
    $environment['resolved_runtime_path'] = $resolvedRuntime.Path
    [System.IO.File]::WriteAllText($environmentPath, ($environment | ConvertTo-Json -Depth 4), $utf8)

    dotnet test (Join-Path $root 'TextualImage.sln') --no-build --no-restore --filter $testFilter --logger "trx;LogFileName=$runId.trx" --results-directory $trxDirectory
    $testExitCode = $LASTEXITCODE
}

if (Test-Path -LiteralPath $trxPath) {
    Protect-TrxArtifact -Path $trxPath -WorkspaceRoot $root
}

dotnet run --project $testEvidenceProject --no-build -- ingest --trx $trxPath --ledger $ledgerPath --manifest $manifestPath --cases $casesPath --environment $environmentPath --artifact-root $root
$ledgerExitCode = $LASTEXITCODE

if ($buildExitCode -ne 0) { exit $buildExitCode }
if ($testExitCode -ne 0) { exit $testExitCode }
exit $ledgerExitCode
