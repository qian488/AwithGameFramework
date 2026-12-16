import { spawn } from 'node:child_process';
import { randomUUID } from 'node:crypto';
import { cp, mkdir, readFile, writeFile, rm } from 'node:fs/promises';
import { createConnection, createServer } from 'node:net';
import { basename, dirname, join, resolve } from 'node:path';
import { setTimeout as delay } from 'node:timers/promises';

let [serverDll, playerExe, reportPath, mode = 'rain-pass', scenario, faultProfile] = process.argv.slice(2);
const remote = serverDll === '--url';
let remoteUrl;
if (remote) {
    const [flag, url, executable, output, selectedMode = 'rain-pass', ...extra] = process.argv.slice(2);
    const endpoint = new URL(url);
    if (endpoint.protocol !== 'https:' || endpoint.username || endpoint.password || endpoint.pathname !== '/' ||
        endpoint.search || endpoint.hash || !process.env.AWITH_TEST_STAGING_TOKEN || extra.length || !['rain-pass', 'bbads'].includes(selectedMode))
        throw new Error(`Use ${flag} <HTTPS origin> <Player> <new report directory> [rain-pass|bbads] with AWITH_TEST_STAGING_TOKEN.`);
    remoteUrl = endpoint.origin;
    [serverDll, playerExe, reportPath, mode, scenario, faultProfile] = [null, executable, output, selectedMode];
}
const faultProfiles = {
    'rain-loss': { serverToClient: { warmupMessages: 6, dropEvery: 13, maxDrops: 2, delayMs: 8, jitterMs: 4 } },
    'rain-jitter': { serverToClient: { warmupMessages: 6, delayMs: 12, jitterMs: 12, reorderEvery: 11, maxReorders: 2, reorderDelayMs: 26 } },
    'bbads-loss': { serverToClient: { warmupMessages: 6, dropEvery: 17, maxDrops: 1, closeAfterDrop: true, delayMs: 4 } },
    'bbads-reorder': { serverToClient: { warmupMessages: 6, duplicateEvery: 13, reorderEvery: 11, maxReorders: 3, reorderDelayMs: 25, delayMs: 8 } },
    'tournament-restart': { serverToClient: { warmupMessages: 6, delayMs: 5, jitterMs: 3 } }
};
if (!faultProfile && faultProfiles[scenario]) {
    faultProfile = scenario;
    scenario = undefined;
}
if ((!remote && !serverDll) || !playerExe || !reportPath || !['rain-pass', 'bbads', 'tournament'].includes(mode) ||
    scenario && !(mode === 'tournament' && ['split-restart', 'showcase', 'showcase-forfeit', 'client-exit'].includes(scenario) ||
        mode === 'bbads' && scenario === 'lane-rematch') ||
    faultProfile && !faultProfiles[faultProfile])
    throw new Error('Pass Test.Server.dll, the Windows Player, a new report directory, mode, optional scenario and fault profile.');

const fromShowcase = scenario === 'showcase' || scenario === 'showcase-forfeit';
const forfeit = scenario === 'showcase-forfeit';
const clientExit = scenario === 'client-exit';
const output = resolve(reportPath);
await mkdir(output);
let port;
if (!remote) {
    const portProbe = createServer();
    await new Promise((ready, fail) => portProbe.once('error', fail).listen(0, '127.0.0.1', ready));
    port = portProbe.address().port;
    await new Promise(ready => portProbe.close(ready));
}
const serverUrl = remoteUrl ?? ('http://127.0.0.1:' + port);
const room = remote ? 'smoke-' + randomUUID() : 'player-smoke';
const config = join(output, 'server.json');
const saveDirectory = join(output, 'tournaments');
const stagedDirectory = join(output, 'server-runtime');
const serverAssembly = remote ? null : join(stagedDirectory, basename(serverDll));
if (!remote) await writeFile(config, JSON.stringify({ pvpPort: port, pvpTournamentDirectory: saveDirectory }));

const processes = [];
const report = { mode, scenario, faultProfile, serverUrl, room, passed: false };
const logs = [];
const proxySockets = new Set();
const proxyTimers = new Set();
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
        if (response?.ok && (await response.json()).ready) { ready = true; break; }
        if (server.child.exitCode !== null) break;
        await delay(100);
    }
    if (!ready) throw new Error('Test.Server PvP endpoint did not become ready.');
    return server;
}

async function interruptedRound(clients, marker = /PVP_SMOKE_ROUND_ACTIVE mode=bbads matchId=([a-z0-9]+)/) {
    const attempts = faultProfile && mode === 'tournament' ? 900 : 300;
    for (let attempt = 0; attempt < attempts; attempt++) {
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

function faultStats(direction) {
    report.fault = report.fault || { profile: faultProfile, directions: {} };
    report.fault.directions[direction] ||= {
        binaryMessages: 0, delayed: 0, dropped: 0, duplicated: 0, reordered: 0
    };
    return report.fault.directions[direction];
}

function scheduleProxyWrite(socket, bytes, milliseconds) {
    if (milliseconds <= 0) {
        if (!socket.destroyed) socket.write(bytes);
        return;
    }
    const timer = setTimeout(() => {
        proxyTimers.delete(timer);
        if (!socket.destroyed) socket.write(bytes);
    }, milliseconds);
    proxyTimers.add(timer);
}

function createFramePipe(target, direction, profile = {}) {
    const stats = faultStats(direction);
    let buffer = Buffer.alloc(0);
    let handshake = false;
    let binaryMessages = 0;
    let held = null;
    const preserveOrder = Boolean(profile.jitterMs && !profile.reorderEvery);
    const delayedFrames = [];
    let delayTimer;

    function flushDelayed() {
        delayTimer = undefined;
        const now = performance.now();
        while (delayedFrames.length && delayedFrames[0].readyAt <= now) {
            const { frame } = delayedFrames.shift();
            if (!target.destroyed) target.write(frame);
        }
        if (delayedFrames.length) {
            delayTimer = setTimeout(() => {
                proxyTimers.delete(delayTimer);
                flushDelayed();
            }, Math.ceil(delayedFrames[0].readyAt - now));
            proxyTimers.add(delayTimer);
        }
    }

    function schedule(bytes, milliseconds) {
        if (milliseconds > 0) stats.delayed++;
        if (preserveOrder) {
            // Ordinary network jitter can delay a TCP byte stream but cannot reorder it.
            delayedFrames.push({ frame: bytes, readyAt: performance.now() + milliseconds });
            if (delayTimer === undefined) flushDelayed();
            return;
        }
        scheduleProxyWrite(target, bytes, milliseconds);
    }

    function forwardFrame(frame) {
        const opcode = frame[0] & 0x0f;
        if (opcode !== 2 || !(frame[0] & 0x80) || !profile) {
            if (preserveOrder && delayedFrames.length) schedule(frame, 0);
            else if (!target.destroyed) target.write(frame);
            return;
        }

        binaryMessages++;
        stats.binaryMessages++;
        if (profile.warmupMessages && binaryMessages <= profile.warmupMessages) {
            if (!target.destroyed) target.write(frame);
            return;
        }
        const delayMs = Math.max(0, (profile.delayMs || 0) +
            (profile.jitterMs ? (binaryMessages % 3) * profile.jitterMs : 0));
        if (profile.dropEvery && binaryMessages % profile.dropEvery === 0 &&
            (!profile.maxDrops || stats.dropped < profile.maxDrops)) {
            stats.dropped++;
            if (profile.closeAfterDrop) {
                const timer = setTimeout(() => {
                    proxyTimers.delete(timer);
                    target.destroy();
                }, profile.closeDelayMs || 20);
                proxyTimers.add(timer);
            }
            return;
        }

        if (profile.reorderEvery && binaryMessages % profile.reorderEvery === 0) {
            held = { frame, delayMs };
            return;
        }
        if (held != null) {
            if (!profile.maxReorders || stats.reordered < profile.maxReorders) {
                schedule(frame, delayMs);
                schedule(held.frame, delayMs + (profile.reorderDelayMs || 1));
                stats.reordered++;
            } else {
                schedule(held.frame, held.delayMs);
                schedule(frame, delayMs);
            }
            held = null;
        } else {
            schedule(frame, delayMs);
        }

        if (profile.duplicateEvery && binaryMessages % profile.duplicateEvery === 0) {
            schedule(frame, delayMs + Math.max(1, profile.duplicateDelayMs || 12));
            stats.duplicated++;
        }
    }

    function parseFrames() {
        while (buffer.length >= 2) {
            const second = buffer[1];
            let payloadLength = second & 0x7f;
            let offset = 2;
            if (payloadLength === 126) {
                if (buffer.length < 4) return;
                payloadLength = buffer.readUInt16BE(2);
                offset = 4;
            } else if (payloadLength === 127) {
                if (buffer.length < 10) return;
                const high = buffer.readUInt32BE(2);
                const low = buffer.readUInt32BE(6);
                if (high > 0x001fffff) throw new Error('WebSocket frame is too large for the fault proxy.');
                payloadLength = high * 0x100000000 + low;
                offset = 10;
            }
            const masked = (second & 0x80) !== 0;
            if (masked) offset += 4;
            const total = offset + payloadLength;
            if (buffer.length < total) return;
            const frame = buffer.subarray(0, total);
            buffer = buffer.subarray(total);
            forwardFrame(frame);
        }
    }

    return chunk => {
        buffer = Buffer.concat([buffer, chunk]);
        if (!handshake) {
            const marker = buffer.indexOf('\r\n\r\n');
            if (marker < 0) return;
            const end = marker + 4;
            target.write(buffer.subarray(0, end));
            buffer = buffer.subarray(end);
            handshake = true;
        }
        parseFrames();
    };
}

async function startFaultProxy(profile) {
    proxy = createServer(client => {
        const upstream = createConnection({ host: '127.0.0.1', port });
        proxySockets.add(client);
        proxySockets.add(upstream);
        const clientToServer = createFramePipe(upstream, 'clientToServer');
        const serverToClient = createFramePipe(client, 'serverToClient', profile.serverToClient);
        client.on('data', clientToServer);
        upstream.on('data', serverToClient);
        const close = () => {
            proxySockets.delete(client);
            proxySockets.delete(upstream);
            client.destroy();
            upstream.destroy();
        };
        client.on('error', close).on('close', close);
        upstream.on('error', close).on('close', close);
    });
    await new Promise((ok, fail) => proxy.once('error', fail).listen(0, '127.0.0.1', ok));
    return 'http://127.0.0.1:' + proxy.address().port;
}

try {
    let server;
    if (remote) {
        const denied = await fetch(serverUrl + '/pvp/session', { signal: AbortSignal.timeout(5000), redirect: 'error' });
        if (denied.status !== 401) throw new Error('The staging PvP endpoint did not reject the missing credential.');
        const status = await fetch(serverUrl + '/pvp/status', { signal: AbortSignal.timeout(5000), redirect: 'error' });
        if (!status.ok) throw new Error('The staging PvP endpoint is not ready.');
        report.serverStatus = await status.json();
    } else {
        await cp(dirname(resolve(serverDll)), stagedDirectory, { recursive: true });
        server = await startServer();
    }
    const firstUrl = faultProfile
        ? await startFaultProxy(faultProfiles[faultProfile])
        : scenario === 'lane-rematch' ? await startDisconnectProxy() : serverUrl;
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
            '-pvp-smoke', mode, '-pvp-server', player === 'alpha' ? firstUrl : serverUrl, '-pvp-room', room,
            '-pvp-player', player, '-pvp-report', result,
            ...(scenario === 'split-restart' ? ['-pvp-split'] : scenario === 'lane-rematch' ? ['-pvp-repeat-lane'] : []),
            ...(clientExit && player === 'beta' ? ['-pvp-expect-disconnect'] : []),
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
    if (clientExit) {
        const marker = await interruptedRound(clients, /PVP_SMOKE_ROUND_ACTIVE mode=rain-pass matchId=([a-z0-9]+)/);
        report.interruptedMatchId = marker;
        clients[0].child.kill();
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
        report.clients = clientExit
            ? [null, JSON.parse(await readFile(clients[1].result, 'utf8'))]
            : await Promise.all(clients.map(async client => JSON.parse(await readFile(client.result, 'utf8'))));
        const [first, second] = report.clients;
        if (clientExit) {
            if (!second.passed || second.forfeitReason !== 'PlayerDisconnected' || exits[1] !== 0)
                throw new Error('The surviving Player did not receive the process-disconnect result.');
            report.clientExitObserved = exits[0] !== 0 || exits[0] === null;
        } else if (exits.some(code => code !== 0) || !first.passed || !second.passed || first.slot === second.slot ||
            !forfeit && first.winner !== second.winner) throw new Error('A Windows client did not report the expected result.');
        if (!clientExit && fromShowcase && !report.clients.every(client => client.hubReturned))
            throw new Error('Both tournament members must return to the showcase and release their sessions.');
        if (clientExit) {
            report.passed = true;
        } else if (forfeit) {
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
        for (const timer of proxyTimers) clearTimeout(timer);
        proxyTimers.clear();
        await new Promise(resolveClose => proxy.close(resolveClose));
    }
    for (const { child, finished } of processes.reverse()) {
        if (child.exitCode === null && child.signalCode === null) child.kill();
        await finished.catch(() => {});
    }
    if (!remote) {
        await Promise.all([saveDirectory, stagedDirectory].map(path => rm(path, { recursive: true, force: true })));
        await writeFile(join(output, 'server.log'), logs.join(''));
    }
    await writeFile(join(output, 'report.json'), JSON.stringify(report, null, 2));
}
console.log((report.passed ? 'TEST_PVP_PLAYERS_PASSED ' : 'TEST_PVP_PLAYERS_FAILED ') + output);
if (!report.passed) process.exitCode = 1;
