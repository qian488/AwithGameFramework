[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$ServerAssembly,
    [string]$OutputDirectory
)

$ErrorActionPreference = 'Stop'
$assembly = (Get-Item -LiteralPath $ServerAssembly).FullName
if (!$OutputDirectory) {
    $repository = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))
    $OutputDirectory = Join-Path $repository ('artifacts/games/BBads/Online/' + [Guid]::NewGuid().ToString('N'))
}
$output = [IO.Path]::GetFullPath($OutputDirectory)
[IO.Directory]::CreateDirectory($output) | Out-Null
$listener = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, 0)
$listener.Start()
try { $port = $listener.LocalEndpoint.Port } finally { $listener.Stop() }
$url = "http://127.0.0.1:$port"
$config = Join-Path $output 'server.json'
@{ TickRate = 60; DispatchBudgetPerTick = 64; HealthPort = $port } | ConvertTo-Json | Set-Content -LiteralPath $config -Encoding UTF8

function Invoke-RoomCommand([string]$Command, [hashtable]$Body) {
    $result = Invoke-RestMethod -Uri "$url/bbads/$Command" -Method Post -ContentType 'application/json' -Body ($Body | ConvertTo-Json -Compress) -TimeoutSec 5
    if (!$result.accepted) { throw "BBads $Command rejected: $($result.reason)" }
    return $result
}

function Read-Room([string]$RoomId, [string]$Token) {
    Invoke-RestMethod -Uri "$url/bbads/room/${RoomId}?token=$Token" -TimeoutSec 5
}

$options = @{
    FilePath = 'dotnet'
    ArgumentList = @(('"' + $assembly + '"'), '--config', ('"' + $config + '"'), '--run-for-seconds', '30')
    PassThru = $true
    RedirectStandardOutput = (Join-Path $output 'server.log')
    RedirectStandardError = (Join-Path $output 'server.stderr.log')
}
if ([IO.Path]::DirectorySeparatorChar -eq [char]92) { $options.WindowStyle = 'Hidden' }
$server = Start-Process @options
try {
    $ready = $false
    $deadline = [DateTimeOffset]::UtcNow.AddSeconds(12)
    while (!$ready -and [DateTimeOffset]::UtcNow -lt $deadline -and !$server.HasExited) {
        try { $ready = (Invoke-RestMethod -Uri "$url/readyz" -TimeoutSec 1).ready }
        catch { Start-Sleep -Milliseconds 150 }
    }
    if (!$ready) { throw "BBads server did not become ready. Logs: $output" }

    $owner = Invoke-RoomCommand 'join' @{ roomId = 'versus-bot'; playerId = 'player-a' }
    $token = $owner.token
    $resume = Invoke-RoomCommand 'join' @{ roomId = 'versus-bot'; playerId = 'player-a'; resumeToken = $token }
    if ($resume.seat -ne $owner.seat -or $resume.token -ne $token) { throw 'BBads resuming did not keep the original seat.' }
    $null = Invoke-RoomCommand 'bot' @{ roomId = 'versus-bot'; token = $token; difficulty = 'Hard' }
    $reservedName = Invoke-RestMethod -Uri "$url/bbads/join" -Method Post -ContentType 'application/json' -Body '{"roomId":"versus-bot","playerId":"bot-hard"}' -TimeoutSec 5
    if ($reservedName.accepted -or $reservedName.token) { throw 'BBads allowed a client to join as the room robot.' }
    foreach ($move in @(@{ buttons = 160; x = 1000 }, @{ buttons = 192; x = 0 }, @{ buttons = 16; x = 0 })) {
        $null = Invoke-RoomCommand 'input' @{ roomId = 'versus-bot'; token = $token; buttons = $move.buttons; x = $move.x; y = 0 }
    }
    $deadline = [DateTimeOffset]::UtcNow.AddSeconds(12)
    do {
        $battle = Read-Room 'versus-bot' $token
        if ($battle.phase -eq 2 -and $battle.bbadsLane.spawned -gt 0) { break }
        Start-Sleep -Milliseconds 120
    } while ([DateTimeOffset]::UtcNow -lt $deadline)
    if (!$battle.started -or !$battle.playerOne.backpack.ready -or !$battle.playerTwo.backpack.ready -or
        $battle.bbadsLane.spawned -lt 1 -or !$battle.stateHash) {
        throw 'BBads did not reach a live authoritative battle with the robot.'
    }
    $null = Invoke-RoomCommand 'leave' @{ roomId = 'versus-bot'; token = $token }

    $first = Invoke-RoomCommand 'join' @{ roomId = 'two-players'; playerId = 'player-a' }
    $second = Invoke-RoomCommand 'join' @{ roomId = 'two-players'; playerId = 'player-b' }
    if ($first.seat -eq $second.seat -or !(Read-Room 'two-players' $second.token).started) {
        throw 'BBads did not start the two-seat room.'
    }
    $null = Invoke-RoomCommand 'leave' @{ roomId = 'two-players'; token = $first.token }
    $forfeit = Read-Room 'two-players' $second.token
    if ($forfeit.phase -ne 3 -or $forfeit.result.winner -ne $second.seat -or $forfeit.result.reason -ne 'PlayerLeft') {
        throw 'BBads did not deliver the forfeit to the remaining player.'
    }
    @{
        status = 'passed'; engine = 'dotnet-http'; port = $port
        botBattleTick = $battle.tick; botBattleSpawned = $battle.bbadsLane.spawned
        resumeVerified = $true; forfeitWinner = $forfeit.result.winner
    } | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $output 'report.json') -Encoding UTF8
    Write-Host "BBADS_HTTP_ROOM_PASSED tick=$($battle.tick) spawned=$($battle.bbadsLane.spawned) evidence=$output"
}
finally {
    if (!$server.HasExited) { $server.Kill(); $null = $server.WaitForExit(5000) }
    $server.Dispose()
}
