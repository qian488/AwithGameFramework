function Invoke-WorkspaceDev($game) {
    $runId = [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss') + '-' + [Guid]::NewGuid().ToString('N').Substring(0, 8)
    $runRoot = Join-Path $repositoryRoot "artifacts/games/$Name/$Configuration/dev/$runId"
    Assert-NoReparsePoint $runRoot
    [IO.Directory]::CreateDirectory($runRoot) | Out-Null
    $reportPath = Join-Path $runRoot 'dev-report.json'
    $client = Join-Path $gameRoot $(if ($game.engine -eq 'unity') { 'client/Unity' } else { 'client/Godot' })
    $clientOutput = Join-Path $client $(if ($game.engine -eq 'unity') { 'Packages/com.awithgameframe.workspace' } else { 'Framework' })
    $hasServer = [bool]$game.serverProject
    $phases = [ordered]@{}
    foreach ($id in @('workspace-lock', 'client-preflight', 'config', 'protocol', 'build', 'sync', 'editor-diagnostics', 'tests', 'server-smoke', 'player-smoke')) {
        $phases[$id] = [ordered]@{ id = $id; status = 'not-run'; log = $null; commands = @(); reason = $null }
    }
    $report = [ordered]@{
        schemaVersion = 1; game = $Name; engine = $game.engine; configuration = $Configuration
        startedUtc = [DateTimeOffset]::UtcNow; finishedUtc = $null; status = 'running'; failedPhase = $null; error = $null
        outputRoot = $runRoot; workingDirectory = $repositoryRoot; changedPaths = @(); sourceCommit = $null; sourceDirty = $null
        sourceFingerprint = $null; engineVersion = $null; buildManifest = $null; serverAssembly = $null; serverFiles = @()
        client = $client; clientOutput = $clientOutput; syncManifest = $null; testResults = @()
        editorReport = $null; editorDiagnostics = $null; serverSmokeReport = $null; serverSmoke = $null; playerSmokeReport = $null
    }
    $workspaceLock = $null
    $oldBuildRoot = [Environment]::GetEnvironmentVariable('AwithDevBuildRoot', 'Process')
    $failure = $null

    function Skip-DevPhase([string]$Id, [string]$Reason) {
        $phases[$Id].status = 'skipped'
        $phases[$Id].reason = $Reason
    }

    function Invoke-DevPhase([string]$Id, [string]$Recovery, [scriptblock]$Action) {
        $step = $phases[$Id]
        $step.log = Join-Path $runRoot "$Id.log"
        $step.recovery = $Recovery
        $step.startedUtc = [DateTimeOffset]::UtcNow
        Write-Host "Development stage: $Id"
        $writer = [IO.StreamWriter]::new($step.log, $false, $utf8)
        try {
            & $Action *>&1 | ForEach-Object {
                $line = [string]$_
                $writer.WriteLine($line)
                Write-Host $line
            }
            if ($step.status -eq 'not-run') { $step.status = 'passed' }
        }
        catch {
            $step.status = 'failed'
            $step.error = $_.Exception.Message
            $writer.WriteLine($step.error)
            $report.failedPhase = $Id
            throw
        }
        finally {
            $step.finishedUtc = [DateTimeOffset]::UtcNow
            $writer.Dispose()
        }
    }

    try {
        $workspaceLock = Enter-WorkspaceBuildLock
        $phases['workspace-lock'].status = 'passed'
        $clientScript = Join-Path $PSScriptRoot 'workspace-client.ps1'
        $hasClient = Test-Path -LiteralPath $client
        if ($hasClient) {
            $phases['client-preflight'].commands = @(@{ executable = 'tools/workspace-client.ps1'; arguments = @(
                '-RepositoryRoot', $repositoryRoot, '-GameRoot', $gameRoot, '-Configuration', $Configuration, '-Preflight') })
            Invoke-DevPhase 'client-preflight' 'Follow the project or package diagnostic, then rerun dev.' {
                & $clientScript -RepositoryRoot $repositoryRoot -GameRoot $gameRoot -Configuration $Configuration -Preflight
            }
        }
        else { Skip-DevPhase 'client-preflight' 'No client project exists.' }
        [Environment]::SetEnvironmentVariable('AwithDevBuildRoot', (Join-Path $runRoot 'msbuild'), 'Process')
        try {
            $report.sourceCommit = Get-BuildIdentityGitValue $repositoryRoot @('rev-parse', 'HEAD')
            $report.changedPaths = @(& git -C $repositoryRoot -c core.quotePath=false status --porcelain)
            $report.sourceDirty = if ($LASTEXITCODE -eq 0) { $report.changedPaths.Count -gt 0 } else { $null }
            if (Test-GameConfiguration) {
                $configCommand = @('config', '-Name', $Name)
                if (!$GenerateConfiguration) { $configCommand += '-Check' }
                $phases['config'].commands = @(@{ executable = 'tools/game.ps1'; arguments = $configCommand })
                Invoke-DevPhase 'config' "Run tools/game.ps1 config -Name $Name to regenerate, then review the changes." {
                    Invoke-GameConfiguration $game (!$GenerateConfiguration)
                }
            } else { Skip-DevPhase 'config' 'No configuration sources were registered.' }

            if ((Test-Path -LiteralPath (Join-Path $gameRoot 'protocol/schema.json')) -or
                (Test-Path -LiteralPath (Join-Path $gameRoot 'protocol/protobuf/buf.yaml'))) {
                $phases['protocol'].commands = @(@{ executable = 'tools/game.ps1'; arguments = @('protocol', '-Name', $Name, '-Check') })
                Invoke-DevPhase 'protocol' "Run tools/game.ps1 protocol -Name $Name and review compatibility errors." {
                    Invoke-GameProtocol $game $true
                }
            } else { Skip-DevPhase 'protocol' 'No protocol sources were registered.' }

            Invoke-DevPhase 'build' 'Follow the first compiler error in the build log and rerun dev.' {
                if ($GenerateConfiguration) {
                    $report.changedPaths = @(& git -C $repositoryRoot -c core.quotePath=false status --porcelain)
                    $report.sourceDirty = if ($LASTEXITCODE -eq 0) { $report.changedPaths.Count -gt 0 } else { $null }
                }
                $report.sourceFingerprint = Get-BuildIdentityFingerprint $repositoryRoot $gameRoot -IncludeServer:$hasServer
                if ($game.engine -eq 'unity') { $report.engineVersion = Get-BuildIdentityUnityVersion $client }
                Invoke-GameBuild $game $runRoot $phases['build']
                if ((Get-BuildIdentityFingerprint $repositoryRoot $gameRoot -IncludeServer:$hasServer) -ne $report.sourceFingerprint -or
                    (Get-BuildIdentityGitValue $repositoryRoot @('rev-parse', 'HEAD')) -ne $report.sourceCommit) {
                    throw 'Build inputs changed during compilation. Run dev again.'
                }
                $report.buildManifest = Join-Path $runRoot 'portable/build.json'
                if ($hasServer) {
                    $serverRoot = Join-Path $runRoot 'server'
                    $report.serverAssembly = Join-Path $serverRoot "$Name.Server.dll"
                    $report.serverFiles = @(Get-ChildItem -LiteralPath $serverRoot -Recurse -File | Where-Object { $_.Extension -in @('.dll', '.pdb') } |
                        Sort-Object FullName | ForEach-Object {
                            @{ path = $_.FullName.Substring($serverRoot.Length + 1).Replace('\', '/')
                               sha256 = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant() }
                        })
                }
            }

            if ($hasClient) {
                $syncArgs = @('-RepositoryRoot', $repositoryRoot, '-GameRoot', $gameRoot, '-Configuration', $Configuration, '-BuildRoot', $runRoot)
                $phases['sync'].commands = @(@{ executable = 'tools/workspace-client.ps1'; arguments = $syncArgs })
                Invoke-DevPhase 'sync' 'Inspect the sync log. Close any process holding the generated client files, then rerun dev.' {
                    try {
                        & $clientScript -RepositoryRoot $repositoryRoot -GameRoot $gameRoot -Configuration $Configuration -BuildRoot $runRoot
                        $manifest = Join-Path $runRoot 'client-sync.json'
                        Copy-Item -LiteralPath (Join-Path $clientOutput '.awith-workspace.json') -Destination $manifest
                        $report.syncManifest = $manifest
                    }
                    catch {
                        try {
                            . (Join-Path $PSScriptRoot 'workspace-dev-locks.ps1')
                            $phases['sync'].lockedFiles = @(Get-WorkspaceDevLockedFiles $clientOutput)
                        } catch { Write-Warning "Could not inspect client output locks: $($_.Exception.Message)" }
                        throw
                    }
                }
                if ($SkipEditor) { Skip-DevPhase 'editor-diagnostics' 'SkipEditor was requested.' }
                else {
                    $editorArgs = @{ Name = $Name; Engine = $game.engine; ProjectPath = $client; OutputDirectory = $runRoot }
                    if ($EditorPath) { $editorArgs.EditorPath = $EditorPath }
                    if ($SkipClientStartup) { $editorArgs.SkipClientStartup = $true }
                    $phases['editor-diagnostics'].commands = @(@{ executable = 'tools/workspace-dev-editor.ps1'; arguments = $editorArgs })
                    Invoke-DevPhase 'editor-diagnostics' 'Follow the editor report and compiler source location. Set the editor path to verify a closed project.' {
                        try { & (Join-Path $PSScriptRoot 'workspace-dev-editor.ps1') @editorArgs }
                        finally {
                            $path = Join-Path $runRoot 'editor.json'
                            if (Test-Path -LiteralPath $path -PathType Leaf) {
                                $report.editorReport = $path
                                $report.editorDiagnostics = [IO.File]::ReadAllText($path) | ConvertFrom-Json
                                if ($report.editorDiagnostics.version) { $report.engineVersion = $report.editorDiagnostics.version }
                                if ($report.editorDiagnostics.status -eq 'skipped') {
                                    Skip-DevPhase 'editor-diagnostics' 'The editor diagnostic was unavailable. See editor.json.'
                                }
                            }
                        }
                    }
                }
            }
            else {
                Skip-DevPhase 'sync' "Create the engine project at $client to enable synchronization."
                Skip-DevPhase 'editor-diagnostics' 'No client project exists.'
            }
        } finally { $workspaceLock.Dispose(); $workspaceLock = $null }

        if ($SkipTests) { Skip-DevPhase 'tests' 'SkipTests was requested.' }
        else {
            $testAreas = @('tests')
            if ($hasServer) { $testAreas += 'server' }
            $testProjects = @(foreach ($area in $testAreas) {
                $directory = Join-Path $gameRoot $area
                if (Test-Path -LiteralPath $directory -PathType Container) {
                    Get-ChildItem -LiteralPath $directory -File -Filter '*.Tests.csproj' -Recurse |
                        Where-Object { $_.FullName -notmatch '[/\\](bin|obj)[/\\]' }
                }
            })
            if ($testProjects.Count -eq 0) { Skip-DevPhase 'tests' 'No game test projects were found.' }
            else {
                Invoke-DevPhase 'tests' 'Review the failing assertion in the test log or TRX file.' {
                    foreach ($project in ($testProjects | Sort-Object FullName)) {
                        Assert-NoReparsePoint $project.FullName
                        $resultsDirectory = Join-Path $runRoot 'test-results'
                        $resultName = "$($project.BaseName).trx"
                        $arguments = @('test', $project.FullName, '--configuration', $Configuration, '--nologo',
                            '-p:UseSharedCompilation=false', '--logger', "trx;LogFileName=$resultName",
                            '--results-directory', $resultsDirectory)
                        $phases['tests'].commands += @{ executable = 'dotnet'; arguments = $arguments }
                        try { Invoke-DotNet $arguments }
                        finally {
                            $resultPath = Join-Path $resultsDirectory $resultName
                            if (Test-Path -LiteralPath $resultPath -PathType Leaf) { $report.testResults += $resultPath }
                        }
                    }
                }
            }
        }

        if (!$hasServer) { Skip-DevPhase 'server-smoke' 'This workspace has no server project.' }
        elseif ($RunServerSmoke) {
            $serverArgs = @{ Name = $Name; ServerAssembly = $report.serverAssembly; OutputDirectory = $runRoot }
            if ($ServerConfig) { $serverArgs.ServerConfig = [IO.Path]::GetFullPath($ServerConfig) }
            if ($RunForSeconds) { $serverArgs.RunForSeconds = $RunForSeconds }
            $phases['server-smoke'].commands = @(@{ executable = 'tools/workspace-dev-server.ps1'; arguments = $serverArgs })
            Invoke-DevPhase 'server-smoke' 'Check server-smoke.json for the startup, probe and exit details.' {
                try { & (Join-Path $PSScriptRoot 'workspace-dev-server.ps1') @serverArgs }
                finally {
                    $path = Join-Path $runRoot 'server-smoke.json'
                    if (Test-Path -LiteralPath $path -PathType Leaf) {
                        $report.serverSmokeReport = $path
                        $report.serverSmoke = [IO.File]::ReadAllText($path) | ConvertFrom-Json
                    }
                }
            }
        } else { Skip-DevPhase 'server-smoke' 'RunServerSmoke was not requested.' }
        if ($PlayerPath) {
            $playerEvidence = Join-Path $runRoot 'player-smoke'
            $playerArguments = @{ PlayerPath = $PlayerPath; EvidenceDirectory = $playerEvidence }
            $playerSmokeScript = @(
                (Join-Path $gameRoot 'scripts/verify/verify-player.ps1'),
                (Join-Path $gameRoot 'scripts/verify/verify-rain-pass.ps1'),
                (Join-Path $gameRoot 'verify-player.ps1'),
                (Join-Path $gameRoot 'verify-rain-pass.ps1')
            ) | Where-Object { Test-Path -LiteralPath $_ -PathType Leaf } | Select-Object -First 1
            if (-not $playerSmokeScript) { $playerSmokeScript = Join-Path $gameRoot 'verify-player.ps1' }
            $relativeSmokeScript = $playerSmokeScript.Substring($repositoryRoot.Length + 1).Replace('\', '/')
            $phases['player-smoke'].commands = @(@{ executable = $relativeSmokeScript; arguments = $playerArguments })
            Invoke-DevPhase 'player-smoke' 'Check player-smoke/Player-runtime.log for the Player smoke result.' {
                if (-not (Test-Path -LiteralPath $playerSmokeScript -PathType Leaf)) {
                    throw "Player smoke script not found for game '$Name': $playerSmokeScript"
                }
                try { & $playerSmokeScript @playerArguments }
                finally {
                    $path = Join-Path $playerEvidence 'result.json'
                    if (Test-Path -LiteralPath $path -PathType Leaf) { $report.playerSmokeReport = $path }
                }
            }
        } else { Skip-DevPhase 'player-smoke' 'No existing Player was supplied.' }
        $report.status = 'passed'
    }
    catch {
        $failure = $_
        $report.status = 'failed'
        $report.error = $_.Exception.Message
        if (!$report.failedPhase -and $phases['workspace-lock'].status -eq 'not-run') {
            $report.failedPhase = 'workspace-lock'
            $phases['workspace-lock'].status = 'failed'
            $phases['workspace-lock'].error = $report.error
        }
    }
    finally {
        if ($workspaceLock) { $workspaceLock.Dispose() }
        [Environment]::SetEnvironmentVariable('AwithDevBuildRoot', $oldBuildRoot, 'Process')
        $report.finishedUtc = [DateTimeOffset]::UtcNow
        $report.phases = @($phases.Values)
        Write-Utf8 $reportPath (($report | ConvertTo-Json -Depth 16) + "`n")
        Write-Host "DEVELOPMENT_REPORT $reportPath"
    }
    if ($failure) { throw $failure }
}
