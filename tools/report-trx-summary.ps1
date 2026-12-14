[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$ResultsDirectory,
    [string]$Title = 'Test Results Summary',
    [string]$SummaryPath = $env:GITHUB_STEP_SUMMARY
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

if (-not (Test-Path -LiteralPath $ResultsDirectory -PathType Container)) {
    Write-Host "No TRX results directory found at $ResultsDirectory."
    return
}

$trxFiles = @(Get-ChildItem -LiteralPath $ResultsDirectory -Recurse -Filter '*.trx' -File | Sort-Object Name)
if ($trxFiles.Count -eq 0) {
    Write-Host "No TRX files found under $ResultsDirectory."
    return
}

$lines = New-Object 'System.Collections.Generic.List[string]'
$lines.Add("### $Title")
$lines.Add('')
$lines.Add('| Suite | Total | Passed | Failed | Skipped |')
$lines.Add('| --- | ---: | ---: | ---: | ---: |')

$failedEntries = New-Object 'System.Collections.Generic.List[object]'
foreach ($file in $trxFiles) {
    [xml]$doc = Get-Content -LiteralPath $file.FullName -Raw
    $ns = New-Object System.Xml.XmlNamespaceManager($doc.NameTable)
    $ns.AddNamespace('t', $doc.DocumentElement.NamespaceURI)
    $counters = $doc.SelectSingleNode('//t:ResultSummary/t:Counters', $ns)
    if ($null -eq $counters) { continue }
    $total = [int]$counters.GetAttribute('total')
    $passed = [int]$counters.GetAttribute('passed')
    $failed = [int]$counters.GetAttribute('failed')
    $skipped = $total - $passed - $failed
    $lines.Add("| $($file.BaseName) | $total | $passed | $failed | $skipped |")

    foreach ($result in @($doc.SelectNodes("//t:Results/t:UnitTestResult[@outcome='Failed']", $ns))) {
        $testName = [string]$result.GetAttribute('testName')
        $messageNode = $result.SelectSingleNode('t:Output/t:ErrorInfo/t:Message', $ns)
        $message = if ($null -ne $messageNode) { ([string]$messageNode.InnerText).Trim() } else { 'Test failed.' }
        $oneLine = ($message -replace '\r?\n', ' | ')
        if ($oneLine.Length -gt 300) { $oneLine = $oneLine.Substring(0, 300) + '...' }
        $failedEntries.Add([pscustomobject]@{
            Suite = $file.BaseName
            TestName = $testName
            Message = $oneLine
        })
        Write-Host "::error title=$($file.BaseName)::$testName - $oneLine"
    }
}

if ($failedEntries.Count -gt 0) {
    $lines.Add('')
    $lines.Add('#### Failed Tests')
    $lines.Add('')
    foreach ($entry in $failedEntries) {
        $lines.Add("- **$($entry.Suite) / $($entry.TestName)**: $($entry.Message)")
    }
}

if (-not [string]::IsNullOrWhiteSpace($SummaryPath)) {
    Add-Content -LiteralPath $SummaryPath -Value ($lines -join [Environment]::NewLine) -Encoding UTF8
}
