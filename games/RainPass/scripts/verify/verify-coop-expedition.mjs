import { spawn } from 'node:child_process';
import { once } from 'node:events';
import { mkdir, mkdtemp, readFile, realpath, rm, writeFile } from 'node:fs/promises';
import { createServer } from 'node:http';
import { createServer as reservePort } from 'node:net';
import { dirname, join, resolve, sep } from 'node:path';
import { setTimeout as delay } from 'node:timers/promises';
import { fileURLToPath } from 'node:url';

const [playerPath, publicationPath, directory, serverDll, route = 'salt-causeway'] = process.argv.slice(2);
if (!playerPath || !publicationPath || !directory || !serverDll || !['salt-causeway', 'ember-foundry'].includes(route))
    throw new Error('Pass Player.exe, publication, a new evidence directory, RainPass.Server.dll and optionally a route.');

const player = resolve(playerPath);
const publication = await realpath(publicationPath);
const offers = JSON.parse(await readFile(join(publication, 'index.json'), 'utf8'));
const output = resolve(directory);
await mkdir(output);
const profile = await mkdtemp(fileURLToPath(new URL('../../../../artifacts/Coop-', import.meta.url)));
const summary = { passed: false, route, stages: {} };
let activeVersion = 'v1';
const feed = createServer(async (request, response) => {
    try {
        const path = decodeURIComponent(new URL(request.url, 'http://127.0.0.1').pathname).slice(1);
        const file = resolve(publication, path);
        if (request.method !== 'GET' || !file.startsWith(publication + sep)) {
            response.writeHead(404).end();
            return;
        }
        const actual = path === 'index.json' ? null : await realpath(file);
        if (actual != null && !actual.startsWith(publication + sep)) {
            response.writeHead(404).end();
            return;
        }
        const bytes = actual == null ? Buffer.from(JSON.stringify(offers.map(offer => ({
            ...offer, version: offer.id === 'salt-causeway' ? activeVersion : offer.version
        })))) : await readFile(actual);
        response.writeHead(200, { 'Content-Length': bytes.length }).end(bytes);
    } catch {
        response.writeHead(404).end();
    }
});

async function listen(server) {
    const listening = once(server, 'listening');
    server.listen(0, '127.0.0.1');
    await listening;
    return 'http://127.0.0.1:' + server.address().port + '/';
}

async function close(server) {
    if (!server.listening) return;
    const closed = once(server, 'close');
    server.close();
    server.closeAllConnections?.();
    await closed;
}

async function run(stage, extra, graphics = false) {
    const stageDir = join(output, stage);
    await mkdir(stageDir);
    const reportPath = join(stageDir, 'report.json');
    const child = spawn(player, ['-batchmode', ...(graphics ? [
        '-force-d3d11', '-screen-fullscreen', '0', '-screen-width', '1280', '-screen-height', '720'
    ] : ['-nographics']), '-logFile', join(stageDir, 'player.log'), '-contract-data', profile,
        '-coop-expedition-smoke', reportPath, '-coop-expedition-stage', stage,
        '-coop-expedition-route', route, ...extra], { cwd: dirname(player), windowsHide: true, stdio: 'ignore' });
    const timer = setTimeout(() => child.kill(), 120000);
    let exit;
    try { [exit] = await once(child, 'close'); }
    finally { clearTimeout(timer); }
    const report = JSON.parse(await readFile(reportPath, 'utf8'));
    summary.stages[stage] = report;
    if (exit !== 0 || !report.passed) throw new Error(report.error || stage + ' failed.');
    return report;
}

let server, serverClosed;

async function startScoreServer(configuration, address) {
    server = spawn('dotnet', [resolve(serverDll), '--config', configuration], { windowsHide: true, stdio: 'ignore' });
    serverClosed = once(server, 'close');
    serverClosed.catch(() => {});
    for (let attempt = 0; attempt < 100 && server.exitCode === null; attempt++) {
        const response = await fetch(address + 'contract-scores/recovery?after=0',
            { signal: AbortSignal.timeout(500) }).catch(() => null);
        if (response?.ok) return;
        await delay(100);
    }
    throw new Error('RainPass.Server score endpoint did not start.');
}

async function stopScoreServer() {
    if (!server) return;
    if (server.exitCode === null) server.kill();
    await serverClosed.catch(() => {});
    server = null;
}

try {
    const address = await listen(feed);
    const rest = await run('rest', ['-contract-feed', address], true);
    if (rest.firstLegTicks <= 0 || !rest.returned || !rest.reconnected || !rest.retried || rest.version !== 'v1' || !rest.fingerprint)
        throw new Error('First leg proof incomplete.');
    if (route === 'salt-causeway') {
        activeVersion = 'v2';
        const upgrade = await run('upgrade', ['-contract-feed', address]);
        if (upgrade.version !== 'v2' || upgrade.fingerprint === rest.fingerprint)
            throw new Error('The updated content is not distinct from the saved version.');
    }
    await close(feed);
    const result = await run('final', [], true);
    if (!result.restored || !result.completed || !result.returned || !result.replays || !result.retried ||
        rest.version !== result.version || rest.fingerprint !== result.fingerprint)
        throw new Error('Restored expedition proof incomplete.');

    const portProbe = reservePort();
    const scoreAddress = await listen(portProbe);
    await close(portProbe);
    const configuration = join(output, 'ScoreServer.json');
    await writeFile(configuration, JSON.stringify({
        ScorePort: Number(new URL(scoreAddress).port), ScoreDirectory: join(profile, 'Scores')
    }));
    await startScoreServer(configuration, scoreAddress);
    await run('sync', ['-contract-scores', scoreAddress]);
    await stopScoreServer();
    const ledgerPath = join(profile, 'Scores', 'expedition', 'slot-0.save');
    const committedLedger = await readFile(ledgerPath);
    await startScoreServer(configuration, scoreAddress);
    await run('score-restart', ['-contract-scores', scoreAddress]);
    await stopScoreServer();
    if (!(await readFile(ledgerPath)).equals(committedLedger))
        throw new Error('Submitting the acknowledged result again changed the score ledger.');
    summary.passed = true;
} catch (error) {
    summary.error = error.message;
} finally {
    await close(feed);
    await stopScoreServer();
    await rm(profile, { recursive: true, force: true });
    await writeFile(join(output, 'summary.json'), JSON.stringify(summary, null, 2));
}
console.log((summary.passed ? 'TEST_COOP_EXPEDITION_PASSED ' : 'TEST_COOP_EXPEDITION_FAILED ') + output);
if (!summary.passed) process.exitCode = 1;
