[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Name,
    [Parameter(Mandatory = $true)][ValidateSet('unity', 'godot')][string]$Engine,
    [Parameter(Mandatory = $true)][string]$ProjectPath,
    [Parameter(Mandatory = $true)][string]$OutputDirectory,
    [string]$EditorPath,
    [switch]$SkipClientStartup
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
. (Join-Path $PSScriptRoot 'build-identity.ps1')
. (Join-Path $PSScriptRoot 'unity-verification-cleanup.ps1')

$artifactRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../artifacts'))
$output = [IO.Path]::GetFullPath($OutputDirectory)
Assert-UnityVerificationChild $output $artifactRoot
[IO.Directory]::CreateDirectory($output) | Out-Null
$reportPath = Join-Path $output 'editor.json'
$projectFullPath = [IO.Path]::GetFullPath($ProjectPath).TrimEnd([char[]]@('/', '\'))
$windowsHost = [IO.Path]::DirectorySeparatorChar -eq '\'
$report = [ordered]@{
    schemaVersion = 1; game = $Name; engine = $Engine; projectPath = $projectFullPath
    status = 'failed'; mode = $null; version = $null; recordedVersion = $null; reason = $null
    assemblyManifest = $null; diagnostics = $null; native = $null; error = $null
}

function Copy-UnityWorkspace([string]$Destination) {
    foreach ($entry in @('Assets', 'Packages', 'ProjectSettings')) {
        $source = Join-Path $projectFullPath $entry
        if ((Get-Item -LiteralPath $source -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
            throw "Linked Unity project entry: $source"
        }
        $linked = Get-ChildItem -LiteralPath $source -Recurse -Force |
            Where-Object { $_.Attributes -band [IO.FileAttributes]::ReparsePoint } | Select-Object -First 1
        if ($linked) { throw "Linked Unity project entry: $($linked.FullName)" }
        $target = Join-Path $Destination $entry
        if ($windowsHost) {
            $copyLog = & robocopy $source $target /E /XJ /R:0 /W:0 /NJH /NJS /NFL /NDL /NP
            if ($LASTEXITCODE -ge 8) { throw "Could not copy $source. $($copyLog -join ' ')" }
        } else {
            Copy-Item -LiteralPath $source -Destination $target -Recurse
        }
    }

    $manifest = Join-Path $Destination 'Packages/manifest.json'
    $packages = [IO.File]::ReadAllText($manifest) | ConvertFrom-Json
    foreach ($dependency in $packages.dependencies.PSObject.Properties) {
        if ($dependency.Value -notlike 'file:*') { continue }
        $relative = $dependency.Value.Substring(5)
        if ([IO.Path]::IsPathRooted($relative) -or (Test-Path -LiteralPath (Join-Path (Join-Path $Destination 'Packages') $relative))) {
            continue
        }
        $resolved = [IO.Path]::GetFullPath((Join-Path (Join-Path $projectFullPath 'Packages') $relative))
        $dependency.Value = 'file:' + $resolved.Replace('\', '/')
    }
    [IO.File]::WriteAllText($manifest, ($packages | ConvertTo-Json -Depth 20))
}

function Run-WorkspaceProcess([string]$File, [string[]]$Arguments, [string]$LogName, [int]$TimeoutSeconds) {
    $log = Join-Path $output ($LogName + '.log')
    $errorLog = Join-Path $output ($LogName + '.error.log')
    $options = @{
        FilePath = $File; ArgumentList = $Arguments; WorkingDirectory = $projectFullPath; PassThru = $true
        RedirectStandardOutput = $log; RedirectStandardError = $errorLog
    }
    if ($windowsHost) { $options.WindowStyle = 'Hidden' }
    $process = Start-Process @options
    try {
        # Keep the process handle available after a fast native process exits on Windows PowerShell.
        $null = $process.Handle
        $timedOut = !$process.WaitForExit($TimeoutSeconds * 1000)
        if ($timedOut) { $process.Kill(); $null = $process.WaitForExit(5000) }
        $exitCode = if ($process.HasExited) { $process.ExitCode } else { $null }
        return [ordered]@{ exitCode = $exitCode; timedOut = $timedOut; logPath = $log; errorLogPath = $errorLog }
    }
    finally { $process.Dispose() }
}

function Invoke-WorkspaceUnity {
    $report.recordedVersion = Get-BuildIdentityUnityVersion $projectFullPath
    $pluginManifest = Join-Path $projectFullPath 'Packages/com.awithgameframe.workspace/build.json'
    $report.assemblyManifest = $pluginManifest
    if (!(Test-Path -LiteralPath $pluginManifest -PathType Leaf)) { throw "Unity workspace build manifest missing: $pluginManifest" }

    $bridge = Join-Path $PSScriptRoot 'unity-editor.ps1'
    $snapshot = & $bridge -ProjectPath $projectFullPath -Action editor.diagnostics | ConvertFrom-Json
    $report.mode = 'live'
    $report.diagnostics = $snapshot
    $syncTime = [DateTimeOffset][IO.File]::GetLastWriteTimeUtc($pluginManifest)
    $observedCompilation = $false
    $deadline = [DateTimeOffset]::UtcNow.AddSeconds(25)
    while ($snapshot.state -eq 'available') {
        $fresh = [DateTimeOffset]$snapshot.updatedUtc -ge $syncTime
        if ($fresh -and $snapshot.compilationState -eq 'compiling') { $observedCompilation = $true }
        $freshMessages = @($snapshot.compilerMessages | Where-Object {
            $_.timestampUtc -and [DateTimeOffset]$_.timestampUtc -ge $syncTime
        })
        if ($observedCompilation -or $freshMessages.Count -gt 0) {
            if ($snapshot.compilationState -eq 'failed') { throw 'Unity compilation failed. See compilerMessages in editor.json.' }
            if ($snapshot.compilationState -eq 'succeeded') {
                $identity = & $bridge -ProjectPath $projectFullPath -Action project.info -TimeoutSeconds 20 | ConvertFrom-Json
                $report.version = $identity.unityVersion
                $report.status = 'passed'
                return
            }
        }
        if ([DateTimeOffset]::UtcNow -ge $deadline) { break }
        Start-Sleep -Milliseconds 500
        $snapshot = & $bridge -ProjectPath $projectFullPath -Action editor.diagnostics | ConvertFrom-Json
        $report.diagnostics = $snapshot
    }

    if (!$EditorPath) {
        $report.status = 'skipped'
        $report.reason = 'Unity did not report compilation for the synchronized build. Enable Editor Automation for this project or provide -EditorPath for a batch check.'
        return
    }

    $report.mode = 'batch'
    $isolated = Join-Path $output 'Unity'
    Assert-UnityVerificationChild $isolated $output
    if (Test-Path -LiteralPath $isolated) { throw "Unity diagnosis requires a new project directory: $isolated" }
    [IO.Directory]::CreateDirectory($isolated) | Out-Null
    $batch = $null
    try {
        Copy-UnityWorkspace $isolated
        $batch = & $bridge -ProjectPath $isolated -EditorPath $EditorPath -Action editor.diagnostics -TimeoutSeconds 300 |
            ConvertFrom-Json
        $report.diagnostics = $batch
        if (Test-Path -LiteralPath $batch.logPath -PathType Leaf) {
            $logPath = Join-Path $output 'unity-editor.log'
            Copy-Item -LiteralPath $batch.logPath -Destination $logPath
            $batch.logPath = $logPath
            $versionLine = Select-String -LiteralPath $logPath -Pattern '^Initialize engine version: (\S+)' | Select-Object -First 1
            if ($versionLine) { $report.version = $versionLine.Matches[0].Groups[1].Value }
        }
        if ($batch.state -ne 'completed') { throw "Unity batch diagnostics returned $($batch.state). See $($batch.logPath)" }
        $report.status = 'passed'
    }
    finally {
        # The existing diagnostics command gives a timed-out editor time to finish its own work.
        if (!$batch -or $batch.state -ne 'timed-out') { $null = Remove-UnityVerificationDirectory $isolated $output }
    }
}

function Invoke-WorkspaceGodot {
    $report.mode = 'sdk'
    $settingsPath = Join-Path $projectFullPath 'project.godot'
    $settings = [IO.File]::ReadAllText($settingsPath)
    $report.assemblyManifest = Join-Path $projectFullPath 'Framework/build.json'
    $projectFiles = @(Get-ChildItem -LiteralPath $projectFullPath -Filter '*.csproj' -File)
    if ($projectFiles.Count -ne 1) { throw "Expected one root .csproj in $projectFullPath" }
    [xml]$definition = [IO.File]::ReadAllText($projectFiles[0].FullName)
    if ($definition.DocumentElement.GetAttribute('Sdk') -notmatch '\AGodot\.NET\.Sdk/(.+)\z') {
        throw "Expected a Godot .NET SDK in $($projectFiles[0].FullName)"
    }
    $report.recordedVersion = $Matches[1]
    $imports = @($definition.SelectNodes("//*[local-name()='Import']") | Where-Object {
        $_.GetAttribute('Project').Replace('\', '/') -eq 'Framework/AwithGameFrame.Workspace.props'
    })
    if ($imports.Count -ne 1 -or !(Test-Path -LiteralPath (Join-Path $projectFullPath 'Framework/AwithGameFrame.Workspace.props') -PathType Leaf) -or
        !(Test-Path -LiteralPath $report.assemblyManifest -PathType Leaf)) {
        throw "Import Framework/AwithGameFrame.Workspace.props into $($projectFiles[0].FullName) after syncing the workspace."
    }

    $build = Run-WorkspaceProcess 'dotnet' @('build', ('"' + $projectFiles[0].FullName + '"'), '--configuration', 'Debug', '--nologo') 'godot-build' 180
    $build.configuration = 'Debug'
    $report.diagnostics = $build
    if ($build.timedOut -or $build.exitCode -ne 0) { throw "Godot C# build failed. See $($build.logPath) and $($build.errorLogPath)" }

    if (!$EditorPath) {
        $report.native = [ordered]@{ status = 'skipped'; reason = 'Set -EditorPath or AWITH_GODOT_EDITOR to verify with the native editor.' }
        $report.status = 'passed'
        return
    }
    $report.mode = 'headless'
    if ($settings -notmatch '(?m)^\s*run/main_scene\s*=\s*"(?<scene>[^"\r\n]+)"') { throw "Godot project has no main scene: $settingsPath" }
    $mainScene = $Matches.scene
    $projectArgument = '"' + $projectFullPath + '"'
    $import = Run-WorkspaceProcess $EditorPath @('--headless', '--path', $projectArgument, '--import') 'godot-import' 180
    $report.native = [ordered]@{ status = 'failed'; mainScene = $mainScene; import = $import; startup = $null }
    $errors = 'SCRIPT ERROR:|ERROR:|ObjectDB instances leaked at exit|invalid UID'
    if ($import.timedOut -or $import.exitCode -ne 0 -or (Select-String -LiteralPath @($import.logPath, $import.errorLogPath) -Pattern $errors -Quiet)) {
        throw "Godot import failed. See $($import.logPath) and $($import.errorLogPath)"
    }
    $versionLog = $import.logPath
    $nativeStatus = 'imported'
    if ($SkipClientStartup) {
        $report.native.startup = [ordered]@{ status = 'skipped'; reason = 'SkipClientStartup was requested.' }
    } else {
        $startup = Run-WorkspaceProcess $EditorPath @('--headless', '--path', $projectArgument, '--quit-after', '90') 'godot-startup' 30
        $report.native.startup = $startup
        if ($startup.timedOut -or $startup.exitCode -ne 0 -or (Select-String -LiteralPath @($startup.logPath, $startup.errorLogPath) -Pattern $errors -Quiet)) {
            throw "Godot startup failed. See $($startup.logPath) and $($startup.errorLogPath)"
        }
        $versionLog = $startup.logPath
        $nativeStatus = 'passed'
    }
    $versionLine = Select-String -LiteralPath $versionLog -Pattern '^Godot Engine v([^\s]+)' | Select-Object -First 1
    if (!$versionLine) { throw "Godot runtime version was not observed. See $versionLog" }
    $report.version = $versionLine.Matches[0].Groups[1].Value
    $report.native.status = $nativeStatus
    $report.status = 'passed'
}

try {
    if ($SkipClientStartup -and $Engine -ne 'godot') { throw '-SkipClientStartup applies to Godot editor diagnostics.' }
    if (!(Test-Path -LiteralPath $projectFullPath -PathType Container)) { throw "Project directory missing: $projectFullPath" }
    Assert-UnityVerificationChild $projectFullPath ([IO.Path]::GetDirectoryName($projectFullPath))
    if (!$EditorPath) { $EditorPath = if ($Engine -eq 'unity') { $env:AWITH_UNITY_EDITOR } else { $env:AWITH_GODOT_EDITOR } }
    if ($EditorPath) {
        $editor = Get-Item -LiteralPath $EditorPath
        if ($editor.PSIsContainer) { throw "Editor path is not an executable file: $EditorPath" }
        $EditorPath = $editor.FullName
    }
    if ($Engine -eq 'unity') { Invoke-WorkspaceUnity }
    else { Invoke-WorkspaceGodot }
}
catch {
    $report.status = 'failed'
    $report.error = $_.Exception.Message
    throw
}
finally {
    [IO.File]::WriteAllText($reportPath, (($report | ConvertTo-Json -Depth 14) + "`n"), [Text.UTF8Encoding]::new($false))
}
