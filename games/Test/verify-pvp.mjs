import { spawn } from 'node:child_process';
import { cp, mkdir, readFile, writeFile, rm } from 'node:fs/promises';
import { createConnection, createServer } from 'node:net';
import { basename, dirname, join, resolve } from 'node:path';
import { setTimeout as delay } from 'node:timers/promises';

const [serverDll, playerExe, reportPath, mode = 'rain-pass', scenario] = process.argv.slice(2);
if (!serverDll || !playerExe || !reportPath || !['rain-pass', 'bbads', 'tournament'].includes(mode) ||
    scenario && !(mode === 'tournament' && ['split-restart', 'showcase', 'showcase-forfeit'].includes(scenario) ||
        mode === 'bbads' && scenario === 'lane-rematch'))
    throw new Error('Pass Test.Server.dll, the Windows Player, a new report directory and the mode.');

const fromShowcase = scenario === 'showcase' || scenario === 'showcase-forfeit';
const forfeit = scenario === 'showcase-forfeit';
const output = resolve(reportPath);
await mkdir(output);
const portProbe = createServer();
await new Promise((ready, fail) => portProbe.once('error', fail).listen(0, '127.0.0.1', ready));
const { port } = portProbe.address();
await new Promise(ready => portProbe.close(ready));
const serverUrl = 'http://127.0.0.1:' + port;
const config = join(output, 'server.json');
const saveDirectory = join(output, 'tournaments');
const stagedDirectory = join(output, 'server-runtime');
const serverAssembly = join(stagedDirectory, basename(serverDll));
await writeFile(config, JSON.stringify({ pvpPort: port, pvpTournamentDirectory: saveDirectory }));

const processes = [];
const report = { mode, scenario, passed: false };
const logs = [];
const proxySockets = new Set();
let proxy, proxyEnabled = true;

function launch(executable, args) {
    const child = spawn(executable, args, { windowsHide: true });
    const finished = new Promise((ready, fail) => child.once('error', fail).once('close', ready));
    finished.catch(() => {});
    const process = { child, finished };
    processes.push(process);
    return process;
}

async function startServer() {
    const server = launch('dotnet', [serverAssembly, '--config', config, '--run-for-seconds', '155']);
    server.child.stdout.on('data', data => logs.push(data.toString()));
    server.child.stderr.on('data', data => logs.push(data.toString()));
    let ready = false;
    for (let attempt = 0; attempt < 80; attempt++) {
        const response = await fetch(serverUrl + '/pvp/status', { signal: AbortSignal.timeout(500) }).catch(() => null);
        if (response?.ok) { ready = true; break; }
        if (server.child.exitCode !== null) break;
        await delay(100);
    }
    if (!ready) throw new Error('Test.Server PvP endpoint did not become ready.');
    return server;
}

async function interruptedRound(clients, marker = /PVP_SMOKE_ROUND_ACTIVE mode=bbads matchId=([a-z0-9]+)/) {
    for (let attempt = 0; attempt < 300; attempt++) {
        const text = await readFile(clients[0].log, 'utf8').catch(() => '');
        const match = text.match(marker);
        if (match) return match[1];
        if (clients.some(client => client.child.exitCode !== null))
            throw new Error('A Player stopped before BBads started.');
        await delay(100);
    }
    throw new Error('BBads did not start before the restart deadline.');
}

async function startDisconnectProxy() {
    proxy = createServer(client => {
        if (!proxyEnabled) { client.destroy(); return; }
        const upstream = createConnection({ host: '127.0.0.1', port });
        for (const [socket, peer] of [[client, upstream], [upstream, client]]) {
            proxySockets.add(socket);
            socket.on('error', () => peer.destroy());
            socket.on('close', () => { proxySockets.delete(socket); peer.destroy(); });
        }
        client.pipe(upstream).pipe(client);
    });
    await new Promise((ok, fail) => proxy.once('error', fail).listen(0, '127.0.0.1', ok));
    return 'http://127.0.0.1:' + proxy.address().port;
}

try {
    await cp(dirname(resolve(serverDll)), stagedDirectory, { recursive: true });
    const server = await startServer();
    const firstUrl = scenario === 'lane-rematch' ? await startDisconnectProxy() : serverUrl;
    const clients = ['alpha', 'beta'].map(player => {
        const result = join(output, player + '.json');
        const log = join(output, player + '.log');
        const drawLane = player === 'beta' && scenario === 'lane-rematch';
        const graphics = drawLane
            ? ['-screen-fullscreen', '0', '-screen-width', '1280', '-screen-height', '720',
                '-pvp-lane-capture', join(output, 'lane.png')]
            : ['-nographics'];
        const launched = launch(resolve(playerExe), [
            '-batchmode', ...graphics, '-logFile', log,
            '-pvp-smoke', mode, '-pvp-server', player === 'alpha' ? firstUrl : serverUrl, '-pvp-room', 'player-smoke',
            '-pvp-player', player, '-pvp-report', result,
            ...(scenario === 'split-restart' ? ['-pvp-split'] : scenario === 'lane-rematch' ? ['-pvp-repeat-lane'] : []),
            ...(fromShowcase ? ['-pvp-from-showcase', 'yes'] : []),
            ...(forfeit ? ['-pvp-forfeit', 'yes'] : [])
        ]);
        launched.child.stdout.resume();
        launched.child.stderr.resume();
        return { ...launched, result, log };
    });
    if (scenario === 'split-restart') {
        report.interruptedMatchId = await interruptedRound(clients);
        server.child.kill();
        await server.finished;
        await startServer();
    }
    if (scenario === 'lane-rematch') {
        report.interruptedMatchId = await interruptedRound(clients, /PVP_SMOKE_BBADS_SKIRMISH matchId=([a-z0-9]+)/);
        proxyEnabled = false;
        for (const socket of proxySockets) socket.destroy();
        await delay(250);
        proxyEnabled = true;
    }
    const timeout = new AbortController();
    try {
        const exits = await Promise.race([
            Promise.all(clients.map(client => client.finished)),
            delay(scenario === 'lane-rematch' ? 140000 : mode === 'tournament' ? 115000 : 70000,
                undefined, { signal: timeout.signal })
                .then(() => { throw new Error('Windows PvP clients timed out.'); })
        ]);
        report.clientExits = exits;
        report.clients = await Promise.all(clients.map(async client => JSON.parse(await readFile(client.result, 'utf8'))));
        const [first, second] = report.clients;
        if (exits.some(code => code !== 0) || !first.passed || !second.passed || first.slot === second.slot ||
            !forfeit && first.winner !== second.winner) throw new Error('A Windows client did not report the expected result.');
        if (fromShowcase && !report.clients.every(client => client.hubReturned))
            throw new Error('Both tournament members must return to the showcase and release their sessions.');
        if (forfeit) {
            if (second.forfeitReason !== 'PlayerLeft' || second.winner !== second.slot || !second.tournamentId)
                throw new Error('The other player did not receive the authoritative forfeit result.');
        } else if (mode === 'tournament') {
            const summary = client => client.roundFinals.map(round =>
                [round.matchId, round.serverTick, round.stateHash, round.localSimulationTick]);
            if (!first.tournamentId || first.tournamentId !== second.tournamentId ||
                first.firstScore !== second.firstScore || first.secondScore !== second.secondScore ||
                JSON.stringify(summary(first)) !== JSON.stringify(summary(second)))
                throw new Error('The two Windows clients did not report the same tournament.');
            if (report.interruptedMatchId) {
                const replayed = first.roundFinals[1].matchId;
                if (replayed === report.interruptedMatchId ||
                    !first.snapshots.some(snapshot => snapshot.matchId === report.interruptedMatchId) ||
                    !report.clients.every(client => client.tournamentStages.includes(`Running:2:${replayed}:1:0`)))
                    throw new Error('The interrupted BBads match was not replayed with a fresh match ID and the saved score.');
            }
            const verifier = launch('dotnet', [serverAssembly, '--config', config, '--verify-pvp-tournament', 'player-smoke']);
            let verification = '';
            verifier.child.stdout.on('data', data => { verification += data.toString(); });
            verifier.child.stderr.on('data', data => { verification += data.toString(); });
            const exit = await verifier.finished;
            report.replayVerification = verification.trim();
            if (exit !== 0 || !verification.includes('pvp_tournament_replay_verified'))
                throw new Error('Offline Rain Pass replay verification failed.');
        } else if (!first.matchId || first.matchId !== second.matchId || !first.finalSnapshot?.stateHash ||
            first.finalSnapshot.stateHash !== second.finalSnapshot?.stateHash ||
            first.finalSnapshot.serverTick !== second.finalSnapshot?.serverTick) {
            throw new Error('The two Windows clients did not report the same completed match.');
        }
        if (scenario === 'lane-rematch') {
            const before = first.snapshots.filter(snapshot => snapshot.matchId === report.interruptedMatchId);
            const resumed = before.find(snapshot => snapshot.sessionEpoch > before[0].sessionEpoch &&
                snapshot.firstUnits > 0 && snapshot.secondUnits > 0 && snapshot.localSimulationTick === 0);
            const peer = resumed && second.snapshots.find(snapshot => snapshot.matchId === resumed.matchId &&
                snapshot.sequence === resumed.sequence);
            if (!peer || peer.stateHash !== resumed.stateHash || peer.laneSignature !== resumed.laneSignature ||
                peer.players[0].health !== resumed.players[0].health || peer.players[1].health !== resumed.players[1].health ||
                !second.snapshots.some(snapshot => snapshot.matchId === resumed.matchId && !snapshot.peerConnected) ||
                !report.clients.every(client => client.roundFinals.length === 2 && client.laneResets > 0 &&
                    client.activeAfterReset === 0 && client.laneReuseAfterRematch))
                throw new Error('BBads did not restore a shared live lane and release presentation objects before the rematch.');
            const png = await readFile(join(output, 'lane.png'));
            if (png.length < 32 || png.readUInt32BE(0) !== 0x89504e47)
                throw new Error('The graphics-enabled Player did not capture the live BBads lane.');
            report.capture = 'lane.png';
        }
    } finally { timeout.abort(); }
    report.passed = true;
} catch (error) {
    report.error = error.message;
} finally {
    if (proxy) {
        for (const socket of proxySockets) socket.destroy();
        await new Promise(resolveClose => proxy.close(resolveClose));
    }
    for (const { child, finished } of processes.reverse()) {
        if (child.exitCode === null && child.signalCode === null) child.kill();
        await finished.catch(() => {});
    }
    await Promise.all([saveDirectory, stagedDirectory].map(path => rm(path, { recursive: true, force: true })));
    await writeFile(join(output, 'server.log'), logs.join(''));
    await writeFile(join(output, 'report.json'), JSON.stringify(report, null, 2));
}
console.log((report.passed ? 'TEST_PVP_PLAYERS_PASSED ' : 'TEST_PVP_PLAYERS_FAILED ') + output);
if (!report.passed) process.exitCode = 1;
