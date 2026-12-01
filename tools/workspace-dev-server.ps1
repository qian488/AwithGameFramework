[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Name,
    [Parameter(Mandatory = $true)][string]$ServerAssembly,
    [Parameter(Mandatory = $true)][string]$OutputDirectory,
    [string]$ServerConfig,
    [ValidateRange(1, 60)][double]$RunForSeconds = 4
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

function Quote-Argument([string]$Value) {
    $escaped = [regex]::Replace($Value, '(\\*)"', '$1$1\"')
    return '"' + [regex]::Replace($escaped, '\\+$', '$0$0') + '"'
}

function Get-ProbePort {
    $listener = New-Object Net.Sockets.TcpListener ([Net.IPAddress]::Loopback, 0)
    try {
        $listener.Start()
        return $listener.LocalEndpoint.Port
    }
    finally { $listener.Stop() }
}

function Invoke-Probe($Http, [string]$Uri, [string]$Field) {
    $status = $null
    try {
        $response = $Http.GetAsync($Uri).GetAwaiter().GetResult()
        try {
            $status = [int]$response.StatusCode
            $payload = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult() | ConvertFrom-Json
            $value = if ($payload) { $payload.PSObject.Properties[$Field] }
            $passed = $status -eq 200 -and $null -ne $value -and $value.Value -is [bool] -and $value.Value
            $message = $null
            if (!$passed) { $message = 'Expected HTTP 200 and {0}=true.' -f $Field }
            return @{ passed = $passed; statusCode = $status; error = $message }
        }
        finally { $response.Dispose() }
    }
    catch {
        return @{ passed = $false; statusCode = $status; error = $_.Exception.Message }
    }
}

function Get-ServerEvents([string]$Log) {
    foreach ($line in ($Log -split "\r?\n")) {
        if (!$line.StartsWith('{')) { continue }
        try { $entry = $line | ConvertFrom-Json }
        catch { continue }
        if ($entry -and $entry.PSObject.Properties['Event']) { $entry.Event }
    }
}

$root = [IO.Path]::GetFullPath($OutputDirectory)
[IO.Directory]::CreateDirectory($root) | Out-Null
$utf8 = New-Object Text.UTF8Encoding ($false)
$reportPath = Join-Path $root 'server-smoke.json'
$stdoutPath = Join-Path $root 'server-stdout.log'
$stderrPath = Join-Path $root 'server-stderr.log'
$generatedConfigPath = Join-Path $root 'server-smoke-config.json'
foreach ($path in @($reportPath, $stdoutPath, $stderrPath, $generatedConfigPath)) {
    if (Test-Path -LiteralPath $path) { throw "Server smoke requires a fresh evidence directory: $root" }
}

$result = [ordered]@{
    schemaVersion = 1; status = 'startup-failed'; command = @(); config = $null
    pid = $null; startup = 'not-observed'; health = $null; ready = $null; probe = 'not-run'
    exitCode = $null; exit = 'not-observed'; stdout = $stdoutPath; stderr = $stderrPath
    error = $null; durationMilliseconds = $null
}
$process = $null
$stdout = $null
$stderr = $null
$elapsed = [Diagnostics.Stopwatch]::StartNew()
try {
    $assembly = [IO.Path]::GetFullPath($ServerAssembly)
    if (!(Test-Path -LiteralPath $assembly -PathType Leaf)) {
        throw "Server assembly does not exist: $assembly"
    }
    $portField = if ($Name -ieq 'Test') { 'OnlineProbePort' } else { 'HealthPort' }
    $port = 0
    $scheme = 'http'
    $defaultConfig = Join-Path (Split-Path -Parent $assembly) 'server.json'
    if ($ServerConfig) {
        $result.config = [IO.Path]::GetFullPath($ServerConfig)
        # Pass the supplied configuration through so the server can report its own validation errors.
        try {
            $settings = [IO.File]::ReadAllText($result.config) | ConvertFrom-Json
            if ($settings) {
                $portValue = $settings.PSObject.Properties[$portField]
                if ($portValue) { [void][int]::TryParse([string]$portValue.Value, [ref]$port) }
                $certificate = $settings.PSObject.Properties['TlsCertificatePath']
                if ($certificate -and $certificate.Value) { $scheme = 'https' }
            }
        }
        catch { }
    } elseif ($Name -ieq 'Test') {
        $port = Get-ProbePort
        $settings = @{}
        $settings[$portField] = $port
        [IO.File]::WriteAllText($generatedConfigPath, (($settings | ConvertTo-Json) + [Environment]::NewLine), $utf8)
        $result.config = $generatedConfigPath
    } elseif (Test-Path -LiteralPath $defaultConfig -PathType Leaf) {
        $result.config = $defaultConfig
        $settings = [IO.File]::ReadAllText($defaultConfig) | ConvertFrom-Json
        $healthPort = if ($settings) { $settings.PSObject.Properties[$portField] }
        if ($healthPort) {
            $port = Get-ProbePort
            $healthPort.Value = $port
            [IO.File]::WriteAllText($generatedConfigPath, (($settings | ConvertTo-Json -Depth 32) + [Environment]::NewLine), $utf8)
            $result.config = $generatedConfigPath
        }
    }

    $arguments = @($assembly, '--run-for-seconds', $RunForSeconds.ToString([Globalization.CultureInfo]::InvariantCulture))
    if ($result.config) { $arguments += @('--config', $result.config) }
    $result.command = @('dotnet') + $arguments
    $startInfo = New-Object Diagnostics.ProcessStartInfo
    $startInfo.FileName = 'dotnet'
    $startInfo.Arguments = (($arguments | ForEach-Object { Quote-Argument $_ }) -join ' ')
    $startInfo.WorkingDirectory = Split-Path -Parent $PSScriptRoot
    $startInfo.UseShellExecute = $false
    $startInfo.CreateNoWindow = $true
    $startInfo.RedirectStandardOutput = $true
    $startInfo.RedirectStandardError = $true
    $startInfo.StandardOutputEncoding = $utf8
    $startInfo.StandardErrorEncoding = $utf8
    $process = [Diagnostics.Process]::Start($startInfo)
    if (!$process) { throw 'Could not start the server process.' }
    $result.pid = $process.Id
    $stdout = $process.StandardOutput.ReadToEndAsync()
    $stderr = $process.StandardError.ReadToEndAsync()
    $deadline = [TimeSpan]::FromSeconds($RunForSeconds + 8)
    if ($port -gt 0 -and $port -le 65535) {
        $result.probe = 'failed'
        $baseUri = ('{0}://127.0.0.1:{1}' -f $scheme, $port)
        Add-Type -AssemblyName System.Net.Http
        $handler = New-Object Net.Http.HttpClientHandler
        $handler.UseProxy = $false
        $handler.AllowAutoRedirect = $false
        $http = New-Object Net.Http.HttpClient ($handler)
        try {
            $http.Timeout = [TimeSpan]::FromMilliseconds(500)
            $http.MaxResponseContentBufferSize = 16384
            while (!$process.HasExited -and $elapsed.Elapsed -lt $deadline) {
                $result.health = Invoke-Probe $http "$baseUri/healthz" 'healthy'
                $result.ready = Invoke-Probe $http "$baseUri/readyz" 'ready'
                if ($result.health.passed -and $result.ready.passed) {
                    $result.probe = 'passed'
                    break
                }
                Start-Sleep -Milliseconds 100
            }
        }
        finally { $http.Dispose() }
    } else { $result.probe = 'disabled' }

    $remaining = [Math]::Max(0, ($deadline - $elapsed.Elapsed).TotalMilliseconds)
    if (!$process.WaitForExit([int]$remaining)) {
        $result.status = 'timed-out'
        throw 'Server process did not exit within the smoke deadline.'
    }
    $result.exitCode = $process.ExitCode
    $events = @(Get-ServerEvents $stdout.GetAwaiter().GetResult())
    if ($events -notcontains 'server_started') {
        throw "Server did not reach startup (exit $($result.exitCode))."
    }
    $result.startup = 'passed'
    if ($result.exitCode -ne 0 -or $events -notcontains 'server_stopped') {
        $result.status = 'exit-failed'
        $result.exit = 'failed'
        throw "Server did not stop successfully (exit $($result.exitCode))."
    }
    $result.exit = 'passed'
    if ($result.probe -eq 'failed') {
        $result.status = 'probe-failed'
        throw 'Server started and exited, but the health or readiness probe did not pass.'
    }
    $result.status = 'passed'
}
catch { $result.error = $_.Exception.Message }
finally {
    if ($process) {
        try {
            if (!$process.HasExited) {
                $process.Kill()
                [void]$process.WaitForExit(5000)
            }
            if ($stdout -and $stdout.IsCompleted) { [IO.File]::WriteAllText($stdoutPath, $stdout.GetAwaiter().GetResult(), $utf8) }
            if ($stderr -and $stderr.IsCompleted) { [IO.File]::WriteAllText($stderrPath, $stderr.GetAwaiter().GetResult(), $utf8) }
        }
        finally { $process.Dispose() }
    }
    $result.durationMilliseconds = $elapsed.ElapsedMilliseconds
    [IO.File]::WriteAllText($reportPath, (($result | ConvertTo-Json -Depth 6) + [Environment]::NewLine), $utf8)
}
Write-Output $reportPath
if ($result.status -ne 'passed') { throw "$($result.error) Report: $reportPath" }
