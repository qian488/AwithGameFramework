[CmdletBinding()]
param(
    [string]$ResultsDirectory,
    [string]$SummaryPath = $env:GITHUB_STEP_SUMMARY
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$repositoryRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
if ([string]::IsNullOrWhiteSpace($ResultsDirectory)) {
    $ResultsDirectory = Join-Path $repositoryRoot 'artifacts/TestResults'
}

$thresholds = [ordered]@{
    'AwithGameFrame.Core' = 0.80
    'AwithGameFrame.Data' = 0.55
    'AwithGameFrame.Gameplay' = 0.85
    'AwithGameFrame.Networking' = 0.85
}

$coverageFiles = @(Get-ChildItem -LiteralPath $ResultsDirectory -Recurse -Filter 'coverage.cobertura.xml' -File -ErrorAction SilentlyContinue)
if ($coverageFiles.Count -eq 0) {
    throw "No coverage.cobertura.xml files found under $ResultsDirectory."
}

$bestByPackage = @{}
foreach ($file in $coverageFiles) {
    [xml]$doc = Get-Content -LiteralPath $file.FullName -Raw
    $packagesNode = $doc.coverage.packages
    if ($null -eq $packagesNode) { continue }
    foreach ($package in @($packagesNode.package)) {
        $name = [string]$package.name
        if (-not $thresholds.Contains($name)) { continue }
        $lineRate = [double]::Parse([string]$package.'line-rate', [Globalization.CultureInfo]::InvariantCulture)
        $branchRate = [double]::Parse([string]$package.'branch-rate', [Globalization.CultureInfo]::InvariantCulture)
        if (-not $bestByPackage.ContainsKey($name) -or $lineRate -gt $bestByPackage[$name].LineRate) {
            $bestByPackage[$name] = [pscustomobject]@{
                Package = $name
                LineRate = $lineRate
                BranchRate = $branchRate
                Threshold = $thresholds[$name]
            }
        }
    }
}

$rows = New-Object 'System.Collections.Generic.List[string]'
$rows.Add('### Framework Coverage Summary')
$rows.Add('')
$rows.Add('| Package | Line Coverage | Branch Coverage | Minimum Line | Status |')
$rows.Add('| --- | ---: | ---: | ---: | --- |')

$failures = New-Object 'System.Collections.Generic.List[string]'
foreach ($name in $thresholds.Keys) {
    $min = $thresholds[$name]
    if (-not $bestByPackage.ContainsKey($name)) {
        $rows.Add("| $name | missing | missing | $($min.ToString('P1', [Globalization.CultureInfo]::InvariantCulture)) | FAIL |")
        $failures.Add("Missing coverage data for $name.")
        continue
    }
    $entry = $bestByPackage[$name]
    $passed = $entry.LineRate -ge $min
    $status = if ($passed) { 'PASS' } else { 'FAIL' }
    $lineText = $entry.LineRate.ToString('P1', [Globalization.CultureInfo]::InvariantCulture)
    $branchText = $entry.BranchRate.ToString('P1', [Globalization.CultureInfo]::InvariantCulture)
    $minText = $min.ToString('P1', [Globalization.CultureInfo]::InvariantCulture)
    $rows.Add("| $name | $lineText | $branchText | $minText | $status |")
    Write-Host ("Coverage {0,-26} Line={1,6} Branch={2,6} Min={3,6} [{4}]" -f $name, $lineText, $branchText, $minText, $status)
    if (-not $passed) {
        $failures.Add("$name line coverage $lineText is below threshold $minText.")
    }
}

if (-not [string]::IsNullOrWhiteSpace($SummaryPath)) {
    Add-Content -LiteralPath $SummaryPath -Value ($rows -join [Environment]::NewLine) -Encoding UTF8
}

if ($failures.Count -gt 0) {
    throw ($failures -join [Environment]::NewLine)
}
