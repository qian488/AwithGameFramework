[CmdletBinding(DefaultParameterSetName = 'Local')]
param(
    [Parameter(Mandatory = $true, ParameterSetName = 'Local')][string]$SourceDirectory,
    [Parameter(Mandatory = $true, ParameterSetName = 'Local')][string]$Version,
    [Parameter(Mandatory = $true)][string]$OutputDirectory,
    [Parameter(ParameterSetName = 'Local')][string]$SigningKeyPath,
    [Parameter(ParameterSetName = 'Local')]
    [Parameter(Mandatory = $true, ParameterSetName = 'Remote')][string]$PublicKeyPath,
    [Parameter(Mandatory = $true, ParameterSetName = 'Remote')][string]$BaseUri,
    [Parameter(ParameterSetName = 'Remote')][string]$ExpectedFingerprint,
    [Parameter(ParameterSetName = 'Remote')][string]$NextBaseUri,
    [Parameter(ParameterSetName = 'Remote')][string]$NextExpectedFingerprint,
    [Parameter(ParameterSetName = 'Remote')][switch]$RequireImmutableCache
)
$ErrorActionPreference = 'Stop'
$remote = $PSCmdlet.ParameterSetName -eq 'Remote'
if (-not $remote -and ([bool]$SigningKeyPath -ne [bool]$PublicKeyPath)) { throw 'Supply both the private signing and the public verification key.' }
if ($remote -and $NextExpectedFingerprint -and -not $NextBaseUri) { throw 'Supply the next version URI with its fingerprint.' }
$output = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $output) { throw 'Use a new verification output directory.' }
New-Item -ItemType Directory -Path $output | Out-Null
$installation = Join-Path $output 'Installed'
$report = Join-Path $output 'Install-report.json'
$project = Join-Path $PSScriptRoot 'ContentVerify/AwithGameFrame.ContentVerify.csproj'
if ($remote) {
    $fingerprint = if ($ExpectedFingerprint) { $ExpectedFingerprint } else { '-' }
    $nextUri = if ($NextBaseUri) { $NextBaseUri } else { '-' }
    $nextFingerprint = if ($NextExpectedFingerprint) { $NextExpectedFingerprint } else { '-' }
    & dotnet run --project $project --configuration Release -- remote $BaseUri $installation $report $PublicKeyPath $fingerprint $nextUri $nextFingerprint ($RequireImmutableCache.IsPresent.ToString())
    if ($LASTEXITCODE -ne 0) { throw 'Remote signed content installation failed.' }
    Write-Host "Verified remote installation report: $report"
    return
}
$published = Join-Path $output 'Published'
& (Join-Path $PSScriptRoot 'publish-content.ps1') -SourceDirectory $SourceDirectory -OutputDirectory $published -Version $Version -SigningKeyPath $SigningKeyPath
$checkArguments = @($published, $installation, $report)
if ($PublicKeyPath) { $checkArguments += $PublicKeyPath }
& dotnet run --project $project --configuration Release -- @checkArguments
if ($LASTEXITCODE -ne 0) { throw 'Local HTTP content installation failed.' }
Write-Host "Published and verified installation report: $report"
