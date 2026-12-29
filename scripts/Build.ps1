param()

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$env:TEXTUALIMAGE_BUILD_ID = [Guid]::NewGuid().ToString('N')
$env:TEXTUALIMAGE_SOURCE_REVISION = 'uncommitted'

try {
    $revision = (& git -C $root rev-parse HEAD 2>$null | Out-String).Trim()
    if (-not [string]::IsNullOrWhiteSpace($revision)) {
        $env:TEXTUALIMAGE_SOURCE_REVISION = $revision
    }
}
catch {
}

dotnet restore (Join-Path $root 'TextualImage.sln') --locked-mode
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

dotnet build (Join-Path $root 'TextualImage.sln') --no-restore
exit $LASTEXITCODE
