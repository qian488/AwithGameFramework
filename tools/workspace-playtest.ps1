[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][ValidatePattern('^[A-Za-z][A-Za-z0-9_]*$')][string]$Name,
    [string]$EditorPath,
    [string]$PlayerPath,
    [string]$Scenario,
    [string]$OutputDirectory
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$repository = Split-Path -Parent $PSScriptRoot
$gameRoot = Join-Path $repository "games/$Name"
$windowsHost = [IO.Path]::DirectorySeparatorChar -eq [char]92
$shell = [Diagnostics.Process]::GetCurrentProcess().MainModule.FileName
$utf8 = New-Object Text.UTF8Encoding ($false)

function Get-PlaytestValue($Object, [string]$Key) {
    if ($null -ne $Object -and $Object.PSObject.Properties[$Key]) {
        $Object.PSObject.Properties[$Key].Value
    }
}

function Resolve-PlaytestFile([string]$Path) {
    $item = Get-Item -LiteralPath $Path
    if ($item.PSIsContainer) { throw "Expected a file: $Path" }
    $item.FullName
}

function Start-PlaytestProcess([string]$File, [string[]]$Arguments, [string]$Prefix) {
    $quoted = foreach ($argument in $Arguments) {
        $escaped = [regex]::Replace($argument, '(\\*)"', '$1$1\"')
        '"' + [regex]::Replace($escaped, '\\+$', '$0$0') + '"'
    }
    $options = @{
        FilePath = $File; ArgumentList = ($quoted -join ' '); WorkingDirectory = $repository
        PassThru = $true; RedirectStandardOutput = "$Prefix.stdout.log"; RedirectStandardError = "$Prefix.stderr.log"
    }
    if ($windowsHost) { $options.WindowStyle = 'Hidden' }
    $process = Start-Process @options
    # Keep the exit code available when a Windows process exits before the first poll.
    [void]$process.Handle
    $process
}

function Stop-PlaytestProcess($Process) {
    try {
        if (!$Process.HasExited) {
            if ($PSVersionTable.PSEdition -eq 'Desktop') {
                & taskkill.exe /PID $Process.Id /T /F 2>$null | Out-Null
            } else {
                $Process.Kill($true)
            }
            [void]$Process.WaitForExit(5000)
        }
    }
    finally { $Process.Dispose() }
}

function Read-PreparationReport([scriptblock]$Action, [string]$Log, [string]$Prefix) {
    & $Action *>&1 | ForEach-Object {
        [IO.File]::AppendAllText($Log, ([string]$_ + [Environment]::NewLine), $utf8)
        Write-Host $_
    }
    $lines = @(Get-Content -LiteralPath $Log | Where-Object { $_.StartsWith($Prefix, [StringComparison]::Ordinal) })
    if ($lines.Count -ne 1) { throw "Expected one preparation report. Inspect $Log" }
    $lines[0].Substring($Prefix.Length)
}

function Get-PlaytestPort {
    $listener = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, 0)
    try {
        $listener.Start()
        $listener.LocalEndpoint.Port
    }
    finally { $listener.Stop() }
}

function Wait-PlaytestServer($Process, [string]$ProbeUrl) {
    $deadline = [DateTime]::UtcNow.AddSeconds(12)
    while (!$Process.HasExited -and [DateTime]::UtcNow -lt $deadline) {
        try {
            if ((Invoke-RestMethod -Uri $ProbeUrl -TimeoutSec 1).ready -eq $true) { return }
        }
        catch { }
        Start-Sleep -Milliseconds 100
    }
    throw "Temporary game server did not become ready at $ProbeUrl."
}

function Invoke-PlaytestScenario($Spec, $Result) {
    $caseRoot = Join-Path $runRoot $Result.id
    [void][IO.Directory]::CreateDirectory($caseRoot)
    $prefix = Join-Path $caseRoot 'process'
    $Result.stdout = "$prefix.stdout.log"
    $Result.stderr = "$prefix.stderr.log"
    $arguments = @(Get-PlaytestValue $Spec 'arguments')
    $markers = @(Get-PlaytestValue $Spec 'successMarkers')
    $resultFile = Join-Path $caseRoot 'result.json'
    $timeout = Get-PlaytestValue $Spec 'timeoutSeconds'
    if ($null -eq $timeout) { $timeout = 60 }
    if (($timeout -isnot [int] -and $timeout -isnot [long]) -or $timeout -lt 1 -or $timeout -gt 600) {
        throw "Expected an integer timeoutSeconds from 1 to 600 for $($Result.id)."
    }
    if (($Result.kind -ne 'unity-player' -and $markers.Count -eq 0) -or
        @($markers | Where-Object { $_ -isnot [string] -or [string]::IsNullOrWhiteSpace($_) }).Count -gt 0) {
        throw "Expected non-empty successMarkers for $($Result.id)."
    }

    $server = $null
    $process = $null
    $port = ''
    try {
        $serverSpec = Get-PlaytestValue $Spec 'server'
        if ($serverSpec) {
            if ($Result.kind -ne 'godot' -or !$serverAssembly -or
                $serverSpec.portSetting -cnotmatch '^[A-Za-z][A-Za-z0-9]*$' -or $serverSpec.readyPath -cnotmatch '^/[\w/-]+$') {
                throw "Expected a Godot scenario with a server build, portSetting and readyPath for $($Result.id)."
            }
            $port = Get-PlaytestPort
            $settingsFile = Join-Path (Split-Path -Parent $serverAssembly) 'server.json'
            $settings = Get-Content -LiteralPath $settingsFile -Raw | ConvertFrom-Json
            $settings | Add-Member -NotePropertyName $serverSpec.portSetting -NotePropertyValue $port -Force
            $overrides = Get-PlaytestValue $serverSpec 'settings'
            if ($overrides) {
                foreach ($entry in $overrides.PSObject.Properties) {
                    $value = $entry.Value
                    if ($value -is [string]) { $value = $value.Replace('{output}', $caseRoot) }
                    $settings | Add-Member -NotePropertyName $entry.Name -NotePropertyValue $value -Force
                }
            }
            $serverConfig = Join-Path $caseRoot 'server.json'
            [IO.File]::WriteAllText($serverConfig, ($settings | ConvertTo-Json -Depth 16), $utf8)
            $serverPrefix = Join-Path $caseRoot 'server'
            $Result.server = [ordered]@{
                port = $port; config = $serverConfig; ready = $false
                stdout = "$serverPrefix.stdout.log"; stderr = "$serverPrefix.stderr.log"
            }
            $server = Start-PlaytestProcess 'dotnet' @($serverAssembly, '--config', $serverConfig,
                '--run-for-seconds', ($timeout + 17).ToString([Globalization.CultureInfo]::InvariantCulture)) $serverPrefix
            Wait-PlaytestServer $server "http://127.0.0.1:$port$($serverSpec.readyPath)"
            $Result.server.ready = $true
        }

        $expanded = @(foreach ($argument in $arguments) {
            if ($argument -isnot [string]) { throw "Scenario arguments must be strings for $($Result.id)." }
            $argument.Replace('{output}', $caseRoot).Replace('{result}', $resultFile).Replace('{port}', [string]$port)
        })
        switch ($Result.kind) {
            'godot' {
                $file = $EditorPath
                $Result.engineLog = Join-Path $caseRoot 'godot.log'
                $command = @('--headless', '--path', (Join-Path $gameRoot 'client/Godot'), '--max-fps', '120',
                    '--log-file', $Result.engineLog, '--') + $expanded
            }
            'unity-player' {
                $file = $PlayerPath
                $Result.engineLog = Join-Path $caseRoot 'player.log'
                $Result.resultFile = $resultFile
                $command = @('-batchmode', '-nographics', '-logFile', $Result.engineLog) + $expanded
            }
            'server-script' {
                if (!$serverAssembly) { throw 'A server-script scenario needs a server assembly from this playtest build.' }
                $scriptPath = Get-PlaytestValue $Spec 'script'
                if ($scriptPath -cnotmatch '^scripts/verify/(?:[A-Za-z0-9_.-]+/)*[A-Za-z0-9_-]+\.ps1$' -or
                    ($scriptPath.Split('/') -contains '..')) {
                    throw "Expected a PowerShell script under scripts/verify for $($Result.id)."
                }
                $file = $shell
                $command = @('-NoProfile', '-NonInteractive', '-File', (Resolve-PlaytestFile (Join-Path $gameRoot $scriptPath)),
                    '-ServerAssembly', $serverAssembly, '-OutputDirectory', $caseRoot) + $expanded
            }
        }
        $Result.command = @($file) + $command
        $process = Start-PlaytestProcess $file $command $prefix
        if (!$process.WaitForExit([int]$timeout * 1000)) {
            $Result.timedOut = $true
            throw "Process timed out after $timeout seconds."
        }
        $Result.exitCode = $process.ExitCode
        if ($Result.exitCode -ne 0) { throw "Process exited with code $($Result.exitCode)." }
        if ($server -and $server.HasExited) { throw "Temporary server exited during the scenario with code $($server.ExitCode)." }

        $logFiles = @($Result.stdout, $Result.stderr)
        if ($Result.engineLog) {
            if (!(Test-Path -LiteralPath $Result.engineLog -PathType Leaf)) { throw 'The engine did not write its log.' }
            $logFiles += $Result.engineLog
        }
        $failurePattern = 'SCRIPT ERROR:|\bERROR:|ObjectDB instances leaked at exit|resources? still in use at exit|Unhandled Exception'
        if ($Result.kind -eq 'unity-player') { $failurePattern += '|^\w*Exception:|There can be only one active Event System' }
        $errors = @(Select-String -LiteralPath $logFiles -Pattern $failurePattern |
            Where-Object {
                # Unity's NullGfx backend reports unavailable shaders for every headless player.
                $Result.kind -ne 'unity-player' -or $_.Line -notmatch '^ERROR: Shader .+ shader is not supported on this GPU \(none of subshaders/fallbacks are suitable\)$'
            })
        $Result.logErrors = @($errors | Select-Object -First 10 | ForEach-Object { $_.ToString() })
        if ($errors.Count -gt 0) { throw "Process logs reported $($errors.Count) errors. First: $($errors[0].Line)" }
        foreach ($marker in $markers) {
            if (!(Select-String -LiteralPath $logFiles -Pattern $marker -SimpleMatch -CaseSensitive -Quiet)) {
                throw "Missing success marker: $marker"
            }
        }
        if ($Result.resultFile) {
            $assertions = Get-Content -LiteralPath $Result.resultFile -Raw | ConvertFrom-Json
            $passed = Get-PlaytestValue $assertions 'passed'
            if ($passed -isnot [bool] -or !$passed) {
                throw "Player assertions failed: $(Get-PlaytestValue $assertions 'error'). Expected boolean passed=true in $($Result.resultFile)."
            }
        }
    }
    finally {
        if ($process) { Stop-PlaytestProcess $process }
        if ($server) { Stop-PlaytestProcess $server }
    }
}

$game = Get-Content -LiteralPath (Join-Path $gameRoot 'game.json') -Raw | ConvertFrom-Json
$config = Get-Content -LiteralPath (Join-Path $gameRoot 'playtest.json') -Raw | ConvertFrom-Json
if ($game.schemaVersion -ne 1 -or $game.name -cne $Name -or $game.engine -cnotin @('unity', 'godot') -or
    $config.schemaVersion -ne 1 -or @($config.scenarios).Count -eq 0) {
    throw "Expected a supported game and playtest manifest in $gameRoot"
}
$seen = @{}
foreach ($spec in $config.scenarios) {
    $expected = if ($game.engine -eq 'godot') { 'godot' } else { 'unity-player' }
    $kinds = if ($expected -eq 'godot') { @($expected, 'server-script') } else { @($expected) }
    if ($spec.id -cnotmatch '^[a-z][a-z0-9-]*$' -or $seen.ContainsKey($spec.id) -or $spec.kind -cnotin $kinds) {
        throw "Invalid or duplicate scenario '$($spec.id)' in $gameRoot/playtest.json"
    }
    $seen[$spec.id] = $true
}
$cases = @($config.scenarios | Where-Object { !$Scenario -or $_.id -ceq $Scenario })
if ($cases.Count -eq 0) { throw "Unknown playtest scenario '$Scenario'. Select from: $($config.scenarios.id -join ', ')" }
if ($PlayerPath -and $game.engine -ne 'unity') { throw '-PlayerPath applies to Unity workspace playtests.' }
if (!$PlayerPath -and !$EditorPath) {
    $EditorPath = if ($game.engine -eq 'godot') { $env:AWITH_GODOT_EDITOR } else { $env:AWITH_UNITY_EDITOR }
}
if (!$PlayerPath -and !$EditorPath) {
    $environmentVariable = if ($game.engine -eq 'godot') { 'AWITH_GODOT_EDITOR' } else { 'AWITH_UNITY_EDITOR' }
    throw "Supply -EditorPath or set $environmentVariable to run $Name playtests."
}
if ($EditorPath) { $EditorPath = Resolve-PlaytestFile $EditorPath }
if ($PlayerPath) { $PlayerPath = Resolve-PlaytestFile $PlayerPath }
$runId = (Get-Date -Format 'yyyyMMdd-HHmmss') + '-' + [Guid]::NewGuid().ToString('N').Substring(0, 8)
if (!$OutputDirectory) { $OutputDirectory = Join-Path $repository "artifacts/games/$Name/Playtest" }
$runRoot = Join-Path ([IO.Path]::GetFullPath($OutputDirectory)) $runId
[void][IO.Directory]::CreateDirectory($runRoot)
$reportPath = Join-Path $runRoot 'playtest-report.json'
$report = [ordered]@{
    schemaVersion = 1; status = 'failed'; game = $Name; engine = $game.engine; engineVersion = $null
    runId = $runId; preparationLog = $null; preparationReport = $null
    player = $PlayerPath; scenarios = @(); error = $null
}
$serverAssembly = $null
try {
    if ($game.engine -eq 'godot') {
        $report.preparationLog = Join-Path $runRoot 'prepare.log'
        $report.preparationReport = Read-PreparationReport {
            & (Join-Path $PSScriptRoot 'game.ps1') dev -Name $Name -EditorPath $EditorPath -SkipClientStartup
        } $report.preparationLog 'DEVELOPMENT_REPORT '
        $dev = Get-Content -LiteralPath $report.preparationReport -Raw | ConvertFrom-Json
        $serverAssembly = Get-PlaytestValue $dev 'serverAssembly'
        $report.engineVersion = Get-PlaytestValue $dev 'engineVersion'
    } elseif (!$PlayerPath) {
        $report.preparationLog = Join-Path $runRoot 'prepare.log'
        $scenes = @(Get-PlaytestValue $config 'unityScenes')
        if ($scenes.Count -eq 0) { throw 'Set unityScenes in playtest.json or supply -PlayerPath.' }
        $build = @{
            Name = $Name; EditorPath = $EditorPath; RunTests = $true
            BuildScene = $scenes[0]; AdditionalBuildScenes = @($scenes | Select-Object -Skip 1)
        }
        $evidence = Read-PreparationReport {
            & (Join-Path $PSScriptRoot 'verify-game-unity.ps1') @build
        } $report.preparationLog 'Unity verification evidence: '
        $report.preparationReport = Join-Path $evidence 'summary.json'
        $verification = Get-Content -LiteralPath $report.preparationReport -Raw | ConvertFrom-Json
        $PlayerPath = Resolve-PlaytestFile $verification.player
        $report.player = $PlayerPath
        $report.engineVersion = $verification.unity
    }
    foreach ($spec in $cases) {
        $result = [ordered]@{
            id = $spec.id; kind = $spec.kind; status = 'failed'; exitCode = $null; timedOut = $false
            command = @(); stdout = $null; stderr = $null; engineLog = $null; resultFile = $null
            server = $null; error = $null; logErrors = @(); durationMilliseconds = $null
        }
        $report.scenarios += $result
        $elapsed = [Diagnostics.Stopwatch]::StartNew()
        Write-Host "Playtest $Name/$($spec.id)"
        try {
            Invoke-PlaytestScenario $spec $result
            $result.status = 'passed'
            Write-Host "Passed $Name/$($spec.id)"
        }
        catch {
            $result.error = $_.Exception.Message
            Write-Host "Failed $Name/$($spec.id): $($result.error)"
        }
        finally { $result.durationMilliseconds = $elapsed.ElapsedMilliseconds }
    }
    $failures = @($report.scenarios | Where-Object status -ne 'passed')
    if ($failures.Count -gt 0) { throw "Playtest failed for $($failures.id -join ', '). Inspect $reportPath" }
    $report.status = 'passed'
}
catch {
    $report.error = $_.Exception.Message
    throw
}
finally {
    [IO.File]::WriteAllText($reportPath, (($report | ConvertTo-Json -Depth 12) + [Environment]::NewLine), $utf8)
    Write-Host "PLAYTEST_REPORT $reportPath"
}
