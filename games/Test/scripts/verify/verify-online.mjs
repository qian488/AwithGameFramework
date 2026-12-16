import { spawn } from 'node:child_process';
import { randomUUID } from 'node:crypto';
import { mkdir, writeFile } from 'node:fs/promises';
import { createServer } from 'node:net';
import { join, resolve } from 'node:path';
import { setTimeout } from 'node:timers/promises';

const [serverOrFlag, sourceOrDirectory, targetDirectory] = process.argv.slice(2);
const staging = serverOrFlag === '--url';
const reportDirectory = staging ? targetDirectory : sourceOrDirectory;
if (!serverOrFlag || !sourceOrDirectory || !reportDirectory || (!staging && targetDirectory)) {
    throw new Error('Pass <Test.Server.dll> <new evidence directory> or --url <HTTPS probe URL> <new evidence directory>.');
}
const token = staging ? process.env.AWITH_TEST_STAGING_TOKEN : undefined;
if (staging && !token) throw new Error('Set AWITH_TEST_STAGING_TOKEN for the staging probe.');
const headers = token ? { Authorization: 'Bearer ' + token } : {};
const output = resolve(reportDirectory);
const logs = [];
let baseUrl;
let stopped;
if (staging) {
    baseUrl = new URL(sourceOrDirectory);
    if (baseUrl.protocol !== 'https:' || baseUrl.username || baseUrl.password || baseUrl.search || baseUrl.hash) {
        throw new Error('Use an HTTPS probe URL without credentials, a query, or a fragment.');
    }
    if (!baseUrl.pathname.endsWith('/')) baseUrl.pathname += '/';
}
await mkdir(output);
if (!staging) {
    const probe = createServer();
    await new Promise((ready, fail) => probe.once('error', fail).listen(0, '127.0.0.1', ready));
    const { port } = probe.address();
    await new Promise(ready => probe.close(ready));
    const config = join(output, 'server.json');
    await writeFile(config, JSON.stringify({ onlineProbePort: port }));
    const child = spawn('dotnet', [resolve(serverOrFlag), '--config', config, '--run-for-seconds', '30'], { windowsHide: true });
    stopped = new Promise(resolveStopped => child.once('error', () => resolveStopped(-1)).once('close', resolveStopped));
    child.stdout.on('data', data => logs.push(data.toString()));
    child.stderr.on('data', data => logs.push(data.toString()));
    baseUrl = new URL('http://127.0.0.1:' + port + '/');
}
const ws = new URL('session', baseUrl);
ws.protocol = staging ? 'wss:' : 'ws:';
const report = {
    environment: staging ? 'staging' : 'local', baseUrl: baseUrl.href, nodeVersion: process.version,
    health: false, ready: false, heartbeat: false, delivery: false, recovery: false, passed: false
};

function request(path, requestHeaders = {}, timeout = 5000) {
    return fetch(new URL(path, baseUrl), { headers: requestHeaders, signal: AbortSignal.timeout(timeout), redirect: 'error' });
}

function frame(kind, payload = Buffer.alloc(0), heartbeat = 0) {
    const data = Buffer.alloc(26);
    data.write('AWRT', 0);
    data[4] = 1;
    data[5] = kind;
    data.writeBigInt64LE(BigInt(heartbeat), 14);
    data.writeInt32LE(payload.length, 22);
    return Buffer.concat([data, payload]);
}

function event(socket, type) {
    return new Promise((ready, fail) => {
        const signal = AbortSignal.timeout(5000);
        signal.addEventListener('abort', () => fail(new Error('WebSocket timed out waiting for ' + type)), { once: true });
        socket.addEventListener(type, ready, { once: true, signal });
        socket.addEventListener('error', () => fail(new Error('WebSocket failed waiting for ' + type)), { once: true, signal });
    });
}

async function exchange(socket, request) {
    const pending = event(socket, 'message');
    socket.send(request);
    const reply = Buffer.from((await pending).data);
    if (reply.length < 26 || reply.toString('ascii', 0, 4) !== 'AWRT') throw new Error('Unexpected realtime message.');
    return reply;
}

let socket;
try {
    let probeError;
    const recordProbeError = error => { probeError = error.cause?.code ?? error.name; };
    for (let attempt = 0; attempt < 50; attempt++) {
        const health = await request('healthz', {}, 1000).catch(recordProbeError);
        if (health?.ok && (await health.json()).healthy) report.health = true;
        const reply = await request('readyz', {}, 1000).catch(recordProbeError);
        if (reply?.ok) {
            const readiness = await reply.json();
            if (readiness.ready && readiness.hostId) {
                report.ready = true;
                report.hostId = readiness.hostId;
                break;
            }
        }
        await setTimeout(100);
    }
    if (!report.health || !report.ready) {
        if (probeError) report.probeError = probeError;
        throw new Error('The Test server did not become healthy and ready.');
    }
    if (staging) {
        const rejected = await request('recovery?after=0', { Authorization: 'Bearer ' + randomUUID() });
        report.invalidCredentialRejected = rejected.status === 401 && rejected.headers.get('www-authenticate') === 'Bearer';
        if (!report.invalidCredentialRejected) throw new Error('The staging probe accepted an invalid credential.');
    }
    const current = await request('recovery?after=0', headers);
    if (!current.ok && current.status !== 409) throw new Error('Failed to read the recovery cursor.');
    const { throughSequence } = await current.json();
    if (!Number.isSafeInteger(throughSequence) || throughSequence < 0) throw new Error('Invalid recovery cursor.');

    socket = staging ? new WebSocket(ws, { headers }) : new WebSocket(ws);
    socket.binaryType = 'arraybuffer';
    await event(socket, 'open');
    const pong = await exchange(socket, frame(3, Buffer.alloc(0), 41));
    if (pong[5] !== 4 || pong.readBigInt64LE(14) !== 41n) throw new Error('Server heartbeat did not match.');
    report.heartbeat = true;
    const push = await exchange(socket, frame(1, Buffer.from(JSON.stringify('probe'))));
    const sequence = throughSequence + 1;
    if (push[5] !== 2 || push.readBigInt64LE(6) !== BigInt(sequence) || JSON.parse(push.toString('utf8', 26)) !== 'probe-ack') {
        throw new Error('Server returned the wrong push.');
    }
    report.delivery = true;
    const closing = event(socket, 'close');
    socket.close();
    await closing;
    const recovery = await request('recovery?after=' + throughSequence, headers);
    if (!recovery.ok) throw new Error('Push recovery failed.');
    const snapshot = await recovery.json();
    if (snapshot.throughSequence !== sequence || snapshot.pushes.length !== 1 ||
        snapshot.pushes[0].sequence !== sequence ||
        JSON.parse(Buffer.from(snapshot.pushes[0].payload, 'base64').toString()) !== 'probe-ack') {
        throw new Error('Recovered push did not match the previously delivered result.');
    }
    report.recovery = true;
    report.passed = true;
} catch (error) {
    report.error = error.message;
} finally {
    socket?.close();
    // The server's timed stop exercises the same module shutdown path as the normal server command.
    if (stopped) {
        report.serverExitCode = await stopped;
        report.passed &&= report.serverExitCode === 0;
        await writeFile(join(output, 'server.log'), logs.join(''));
    }
    await writeFile(join(output, 'report.json'), JSON.stringify(report, null, 2));
}
console.log((report.passed ? 'TEST_ONLINE_PASSED ' : 'TEST_ONLINE_FAILED ') + output);
if (!report.passed) process.exitCode = 1;
