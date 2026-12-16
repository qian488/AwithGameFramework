import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { once } from 'node:events';
import { createReadStream, createWriteStream } from 'node:fs';
import { mkdir, realpath, stat, writeFile } from 'node:fs/promises';
import { createServer, request as forward } from 'node:http';
import { createRequire } from 'node:module';
import { extname, isAbsolute, join, relative, resolve } from 'node:path';
import { setTimeout as delay } from 'node:timers/promises';
import { parseArgs } from 'node:util';

const { values: options } = parseArgs({ options: {
    player: { type: 'string' }, browser: { type: 'string' }, server: { type: 'string' }, output: { type: 'string' },
    serve: { type: 'boolean' }, rooms: { type: 'boolean' }, competitive: { type: 'boolean' }, strategy: { type: 'boolean' },
    tutorial: { type: 'boolean' }, coop: { type: 'boolean' }, activities: { type: 'boolean' }, realm: { type: 'boolean' },
    journey: { type: 'boolean' }
} });
if (!options.player || !options.server || !options.output || (!options.serve && !options.browser) ||
    [options.rooms, options.competitive, options.strategy, options.tutorial, options.coop, options.activities, options.realm, options.journey, options.serve].filter(Boolean).length > 1)
    throw new Error('Pass --player <WebGL directory> --server <Test.Server.dll> --output <new directory> and --browser <Chromium executable> with optional --rooms, --competitive, --strategy, --tutorial, --coop, --activities, --realm or --journey, or use --serve.');

const runtime = await realpath(options.player);
assert.ok((await stat(join(runtime, 'index.html'))).isFile(), 'Expected a WebGL build directory.');
const assembly = await realpath(options.server);
const output = resolve(options.output);
await mkdir(output);
const report = { passed: false, runtimeVerified: false, player: runtime, steps: [], pages: {}, errors: [] };
const sessions = [];
const mime = {
    '.html': 'text/html; charset=utf-8', '.js': 'application/javascript', '.wasm': 'application/wasm',
    '.css': 'text/css; charset=utf-8', '.png': 'image/png', '.svg': 'image/svg+xml', '.ico': 'image/x-icon',
    '.json': 'application/json'
};

let backend;
let browser;
let frontend;
try {
    const reservation = createServer();
    const backendPort = await listen(reservation);
    await close(reservation);
    const configuration = join(output, 'server.json');
    await writeFile(configuration, JSON.stringify({ duelPort: backendPort, duelProfileDirectory: join(output, 'profiles') }));
    backend = startBackend(configuration);
    await waitFor(async () => {
        if (backend.exitCode !== null) throw new Error(`Test.Server exited with ${backend.exitCode}. See Test.Server.log.`);
        try {
            const response = await fetch(`http://127.0.0.1:${backendPort}/trunk-duel/status`, { signal: AbortSignal.timeout(500) });
            if (response.ok) return (await response.json()).ready;
        } catch (error) {
            if (!(error instanceof TypeError) && error.name !== 'TimeoutError') throw error;
        }
    }, 'Test.Server startup', 20000);

    frontend = createServer((request, response) => serve(request, response, backendPort));
    const origin = `http://127.0.0.1:${await listen(frontend)}`;
    console.log('M001_WEBGL_URL ' + origin + '/');
    if (options.serve) {
        await Promise.race([once(process, 'SIGINT'), once(backend, 'exit')]);
        report.passed = backend.exitCode === null;
    } else {
        const require = createRequire(new URL('../../../../artifacts/UnityWebGLTools/package.json', import.meta.url));
        const { chromium } = require('playwright-core');
        browser = await chromium.launch({ executablePath: resolve(options.browser), headless: true, args: [
            '--use-angle=swiftshader', '--enable-unsafe-swiftshader', '--disable-background-timer-throttling',
            '--disable-renderer-backgrounding', '--disable-backgrounding-occluded-windows'
        ] });
        report.browserVersion = browser.version();
        const url = origin + '/?awith-trunk-duel-smoke=1';
        if (options.tutorial) report.tutorial = await verifyTutorial(url);
        else if (options.coop || options.activities) report.coop = await verifyCoop(url, origin);
        else if (options.realm) report.realm = await verifyRealm(url, origin);
        else if (options.journey) report.journey = await verifyJourney(url, origin);
        else await verifyDuel(url, origin);
        report.passed = report.errors.length === 0;
        report.runtimeVerified = report.passed;
    }
} catch (error) {
    report.errors.push(error.stack ?? error.message);
    for (const session of sessions.filter(session => !session.page.isClosed())) {
        report.pages[session.name].lastState = session.state;
        await session.page.screenshot({ path: join(output, `${session.name}-failure.png`), timeout: 3500 }).catch(() => {});
    }
} finally {
    try { await browser?.close(); }
    finally {
        if (frontend) await close(frontend);
        if (backend && backend.exitCode === null && backend.signalCode === null) {
            const exited = once(backend, 'exit');
            backend.kill();
            await exited;
        }
        await writeFile(join(output, 'report.json'), JSON.stringify(report, null, 2) + '\n');
    }
}
console.log((report.passed ? 'M001_WEBGL_PASSED ' : 'M001_WEBGL_FAILED ') + join(output, 'report.json'));
if (!report.passed) process.exitCode = 1;

async function verifyDuel(url, origin) {
        const solo = await openPage('solo', url);
        await click(solo, 'M001 Duel');
        await waitState(solo, state => state.hub === 'Playing' && state.phase === 'Preparing', 'solo board');
        if (options.strategy) report.soloSale = await sellAndResummon(solo);
        await summon(solo, options.strategy ? 4 : 6);
        await merge(solo);
        await capture(solo, '01-solo-merge');
        await finish(solo);
        await capture(solo, '02-solo-result');
        report.solo = terminal(solo.state);
        await click(solo, 'Return to Showcase');
        await waitState(solo, state => state.hub === 'Lobby', 'returned to showcase');
        await solo.page.close();

        if (options.competitive) report.competitive = await verifyCompetitive(url, origin);
        else if (options.strategy) report.strategy = await verifyStrategy(url, origin);
        else {
            const names = ['browser-first', 'browser-second'];
            const { players, final } = await playPair(url, names, '');
            const rewards = await Promise.all(players.map((session, index) => verifyReward(session, origin, names[index])));
            assert.equal(rewards[0].receipt.matchId, rewards[1].receipt.matchId);
            report.online = { entrance: options.rooms ? 'room-code' : 'matchmaking', room: players[0].state.room, final, rewards };
        }
}

async function listen(server) {
    const bound = once(server, 'listening');
    server.listen(0, '127.0.0.1');
    await bound;
    return server.address().port;
}

async function close(server) {
    const closed = new Promise(done => server.close(done));
    server.closeAllConnections();
    await closed;
}

function startBackend(configuration) {
    const args = [assembly, '--config', configuration];
    if (!options.serve) args.push('--run-for-seconds', '420');
    const child = spawn('dotnet', args, { windowsHide: true });
    const log = createWriteStream(join(output, 'Test.Server.log'));
    child.stdout.pipe(log, { end: false });
    child.stderr.pipe(log, { end: false });
    child.on('close', () => log.end());
    child.on('error', error => report.errors.push(error.message));
    return child;
}

async function serve(request, response, backendPort) {
    try {
        const url = new URL(request.url, 'http://127.0.0.1');
        if (/^\/trunk-duel\/(?:(?:coop|collection|activities|realm|journey)\/)?[a-z-]+$/.test(url.pathname)) {
            const upstream = forward({ hostname: '127.0.0.1', port: backendPort, path: url.pathname,
                method: request.method, headers: { ...request.headers, host: `127.0.0.1:${backendPort}` }, agent: false }, incoming => {
                response.writeHead(incoming.statusCode, incoming.headers);
                incoming.pipe(response);
            });
            upstream.on('error', () => {
                if (!response.headersSent) response.writeHead(502);
                response.end();
            });
            response.on('close', () => upstream.destroy());
            request.pipe(upstream);
            return;
        }

        const path = await realpath(resolve(runtime, '.' + decodeURIComponent(url.pathname === '/' ? '/index.html' : url.pathname)));
        const local = relative(runtime, path);
        if (!local || local.startsWith('..') || isAbsolute(local)) return response.writeHead(404).end();
        const info = await stat(path);
        if (!info.isFile()) return response.writeHead(404).end();
        const suffix = extname(path);
        const encoding = suffix === '.gz' ? 'gzip' : suffix === '.br' ? 'br' : undefined;
        response.setHeader('Content-Type', mime[encoding ? extname(path.slice(0, -suffix.length)) : suffix] ?? 'application/octet-stream');
        response.setHeader('Content-Length', info.size);
        if (encoding) response.setHeader('Content-Encoding', encoding);
        const file = createReadStream(path);
        file.on('error', () => response.destroy());
        response.on('close', () => file.destroy());
        file.pipe(response);
    } catch (error) {
        response.writeHead(error.code === 'ENOENT' ? 404 : 500).end();
    }
}

async function openPage(name, url) {
    const page = await browser.newPage({ viewport: { width: 1280, height: 800 } });
    const session = { name, page, state: null, seat: null, canvas: page.locator('#unity-canvas') };
    sessions.push(session);
    const messages = [];
    const network = [];
    report.pages[name] = { messages, network };
    page.on('pageerror', error => report.errors.push(`${name}: ${error.message}`));
    page.on('console', message => {
        const text = message.text();
        const prefix = 'TRUNK_DUEL_BROWSER ';
        const offset = text.indexOf(prefix);
        if (offset >= 0) {
            try {
                session.state = JSON.parse(text.slice(offset + prefix.length).split('\n')[0]);
            }
            catch (error) { report.errors.push(`${name} emitted invalid Unity telemetry: ${error.message}`); }
        } else {
            if (messages.length < 100) messages.push({ type: message.type(), text });
            const interruptedPoll = session.simulatingDisconnect && /status of 503/.test(text) &&
                /\/trunk-duel\/(?:(?:coop\/)?state|activities|realm\/settle|journey\/claim)$/.test(message.location().url);
            if (message.type() === 'error' && !interruptedPoll) report.errors.push(`${name}: ${text}`);
        }
    });
    page.on('response', async response => {
        const path = new URL(response.url()).pathname;
        if (network.length < 100 && path.startsWith('/trunk-duel/') && !path.endsWith('/state'))
            network.push({ path, status: response.status() });
        if (path === '/trunk-duel/state' && response.ok() && !session.seat) {
            try {
                const { roomCode, seatToken } = await response.json();
                if (roomCode && seatToken) session.seat = { roomCode, seatToken };
            } catch (error) {
                if (!page.isClosed()) report.errors.push(`${name}: could not read the game state response: ${error.message}`);
            }
        }
    });
    page.on('requestfailed', request => {
        if (!page.isClosed() && request.failure()?.errorText !== 'net::ERR_ABORTED')
            report.errors.push(`${name}: ${request.method()} ${request.url()} ${request.failure()?.errorText}`);
    });
    page.on('dialog', async dialog => {
        report.errors.push(`${name}: ${dialog.type()} ${dialog.message()}`);
        await dialog.dismiss();
    });
    await page.goto(url);
    await session.canvas.waitFor({ state: 'visible' });
    await page.locator('#unity-loading-bar').waitFor({ state: 'hidden', timeout: 125000 });
    await waitState(session, state => state.hub === 'Lobby' && findControl(state, 'M001 Duel'), 'showcase lobby', 125000);
    await session.canvas.focus();
    return session;
}

async function waitFor(read, description, timeout = 20000) {
    const deadline = Date.now() + timeout;
    do {
        const found = await read();
        if (found) return found;
        await delay(60);
    } while (Date.now() < deadline);
    throw new Error(`Timed out waiting for ${description}.`);
}

function waitState(session, predicate, description, timeout) {
    return waitFor(() => session.state && predicate(session.state) && session.state, `${session.name} ${description}`, timeout);
}

function findControl(state, name) {
    return state.controls.find(control => control.name === name && control.enabled);
}

function label(state, name) {
    return state.labels.find(label => label.name === name)?.value ?? '';
}

async function position(session, name) {
    let lastPosition;
    let changedAt = 0;
    const control = await waitFor(() => {
        const current = session.state && findControl(session.state, name);
        if (!current) {
            lastPosition = null;
            return null;
        }
        if (!lastPosition || lastPosition.x !== current.x || lastPosition.y !== current.y) {
            lastPosition = current;
            changedAt = Date.now();
        }
        return Date.now() - changedAt >= 260 && current;
    }, `${session.name} ${name}`);
    assert.ok(control.x >= 0 && control.x <= 1 && control.y >= 0 && control.y <= 1, `${name} is beyond the canvas.`);
    const box = await session.canvas.boundingBox();
    assert.ok(box, 'Unity canvas must be visible.');
    return { x: box.x + control.x * box.width, y: box.y + control.y * box.height };
}

async function click(session, name) {
    const point = await position(session, name);
    await session.page.mouse.move(point.x, point.y);
    await delay(70);
    await session.page.mouse.click(point.x, point.y, { delay: 100 });
}

async function type(session, name, value) {
    await click(session, name);
    await delay(250);
    await session.page.keyboard.type(value, { delay: 45 });
}

async function capture(session, name) {
    await session.canvas.screenshot({ path: join(output, name + '.png') });
    report.steps.push(name);
}

function pieces(state) {
    return state.seats[state.seat].cells;
}

async function summon(session, total) {
    for (let index = 0; index < total; index++) {
        const count = pieces(session.state).filter(piece => piece.hero > 0).length;
        await click(session, 'Summon');
        await waitState(session, state => pieces(state).filter(piece => piece.hero > 0).length === count + 1, 'summon from pointer input');
    }
}

async function merge(session, previewLabel) {
    const board = pieces(session.state);
    const source = board.findIndex((piece, index) => piece.hero > 0 && board.slice(index + 1)
        .some(candidate => candidate.hero === piece.hero && candidate.stars === piece.stars));
    assert.ok(source >= 0, 'The seeded board must include matching summons.');
    const target = board.findIndex((piece, index) => index > source &&
        piece.hero === board[source].hero && piece.stars === board[source].stars);
    const start = await position(session, 'Your cell ' + source);
    const end = await position(session, 'Your cell ' + target);
    await session.page.mouse.move(start.x, start.y);
    await session.page.mouse.down();
    await delay(100);
    await session.page.mouse.move(end.x, end.y, { steps: 12 });
    if (previewLabel) {
        await waitState(session, state => state.previewed?.length > 0, 'merge preview highlighted');
        await capture(session, previewLabel);
    } else await delay(250);
    await session.page.mouse.up();
    await waitState(session, state => pieces(state)[source].hero === 0 &&
        pieces(state)[target].stars === board[target].stars + 1, 'successful pointer drag and merge');
}

async function verifyTutorial(url) {
    const session = await openPage('m098', url);
    await click(session, 'M098 First Match');
    await waitState(session, state => state.tutorial === 'FirstSummon', 'fresh tutorial');
    await summon(session, 2);
    await waitState(session, state => state.tutorial === 'FirstMerge', 'merge lesson');
    await merge(session, 'm098-merge-preview');
    await waitState(session, state => state.tutorial === 'FirstReady', 'first ready lesson');
    await capture(session, 'm098-first-merge');
    await click(session, 'Ready');
    await waitState(session, state => state.tutorial === 'SecondSell' &&
        label(state, 'Action feedback').includes('Select a hero'), 'saved round two', 40000);

    session.state = null;
    await session.page.reload();
    await session.page.locator('#unity-loading-bar').waitFor({ state: 'hidden', timeout: 125000 });
    await waitState(session, state => state.hub === 'Lobby' && findControl(state, 'M098 First Match'), 'origin reloaded', 125000);
    await click(session, 'M098 First Match');
    const resumed = await waitState(session, state => state.tutorial === 'SecondSell' && state.round === 2, 'checkpoint restored');
    await click(session, 'Your cell 0');
    await click(session, 'Sell Hero');
    await waitState(session, state => state.tutorial === 'SecondSummon', 'sale lesson accepted');
    await summon(session, 1);
    await click(session, 'Blessing Option 1');
    await waitState(session, state => state.tutorial === 'SecondReady', 'blessing accepted');
    await capture(session, 'm098-second-blessing');
    await click(session, 'Ready');
    await waitState(session, state => state.tutorial === 'Completed' && findControl(state, 'M098 Practice'), 'saved completion', 40000);
    await click(session, 'M098 Practice');
    await waitState(session, state => !state.tutorial && state.phase === 'Preparing' &&
        state.round === 1 && pieces(state).every(piece => piece.hero === 0), 'M001 practice opened');
    const practiceRound = session.state.round;
    await click(session, 'Return to Showcase');
    await waitState(session, state => state.hub === 'Lobby', 'returned from M001 practice');
    await click(session, 'M098 First Match');
    await waitState(session, state => state.tutorial === 'Completed', 'completed tutorial restored');
    await click(session, 'Restart');
    await waitState(session, state => state.tutorial === 'FirstSummon' && state.round === 1, 'tutorial replay opened');
    return { completed: true, resumedRound: resumed.round, practiceRound, replayRound: session.state.round };
}

async function finish(...players) {
    for (let round = Math.min(...players.map(player => player.state.round)); round <= 6; round++) {
        const ready = await Promise.all(players.map(player => waitState(player,
            state => state.phase === 'Finished' || (state.phase === 'Preparing' && state.round === round && !state.paused), `round ${round}`)));
        if (ready.every(state => state.phase === 'Finished')) return;
        await Promise.all(players.map(player => click(player, 'Ready')));
        await Promise.all(players.map(player => waitState(player,
            state => state.phase === 'Finished' || state.round > round, `round ${round} settlement`, 40000)));
    }
    assert.ok(players.every(player => player.state.phase === 'Finished'), 'The fixture must finish within six rounds.');
}

async function pairThroughShowcase(first, second, names, verifyCancellation) {
    await click(first, 'M001 Quick Match');
    await type(first, 'M001 Profile Name', names[0]);
    await click(first, 'M001 Start Matchmaking');
    const waiting = state => label(state, 'Progression status') === `Waiting for another local player  |  ${names[0]}`;
    await waitState(first, waiting, 'queue entry');
    if (verifyCancellation) {
        await click(first, 'M001 Cancel Matchmaking');
        await waitState(first, state => !label(state, 'Progression status') && findControl(state, 'M001 Matchmaking'), 'queue cancellation');
        await click(first, 'M001 Matchmaking');
        await waitState(first, waiting, 'queue re-entry');
    }
    await click(second, 'M001 Quick Match');
    await type(second, 'M001 Profile Name', names[1]);
    await click(second, 'M001 Start Matchmaking');
}

async function joinByRoom(first, second, names) {
    for (const [index, session] of [first, second].entries()) {
        await click(session, 'M001 Duel');
        if (names) {
            await click(session, 'M001 Profile');
            await type(session, 'M001 Profile Name', names[index]);
            await click(session, 'M001 Load Profile');
            await waitState(session, state => label(state, 'Progression status').startsWith(names[index]), 'profile loaded');
            await click(session, 'Close progression');
        }
        await click(session, 'Local Multiplayer');
    }
    await click(first, 'Create Room');
    const room = (await waitState(first, state => state.room, 'created room')).room;
    await type(second, 'Room code', room);
    await click(second, 'Join Room');
}

function terminal(state) {
    return { phase: state.phase, round: state.round, winner: state.winner, seats: state.seats };
}

async function verifyStrategy(url, origin) {
    const first = await openPage('strategy-host', url);
    const second = await openPage('strategy-guest', url);
    const players = [first, second];
    await pairThroughShowcase(first, second, ['prep-host', 'prep-guest'], false);
    const [initial] = await Promise.all(players.map(player =>
        waitState(player, state => state.room && state.phase === 'Preparing', 'strategy room')));
    const sale = await sellAndResummon(first);
    await capture(first, 'strategy-slot-refilled');
    await Promise.all([summon(first, 4), summon(second, 2)]);
    await Promise.all(players.map(player => click(player, 'Ready')));
    const optionsByPlayer = await Promise.all(players.map(async player => {
        const preparation = await waitState(player, state => state.round === 2 && state.phase === 'Preparing' &&
            state.seats[state.seat].offers.length === 2, 'round two offers');
        const candidates = preparation.seats[preparation.seat].offers;
        assert.notEqual(candidates[0].id, candidates[1].id);
        await Promise.all(candidates.map((offer, index) => waitLabel(player, `Blessing Option ${index + 1} Caption`, offer.name)));
        return candidates;
    }));
    await capture(first, 'strategy-round-two-offers');
    const choices = [optionsByPlayer[0][0], optionsByPlayer[1][1]];
    await Promise.all(players.map(async (player, index) => {
        await click(player, `Blessing Option ${index + 1}`);
        await waitState(player, state => state.seats[state.seat].blessing === choices[index].id &&
            state.seats[state.seat].offers.length === 0, 'approved blessing');
        await waitLabel(player, 'Active Blessing', choices[index].name);
    }));
    const selected = await Promise.all(players.map(player =>
        waitState(player, state => state.seats.every(seat => seat.blessing > 0), 'both blessings synchronized')));
    const selectedIds = selected[0].seats.map(seat => seat.blessing);
    assert.deepEqual(selected[1].seats.map(seat => seat.blessing), selectedIds);
    await capture(first, 'strategy-selected-blessing');

    let interruptions = 0;
    const poll = origin + '/trunk-duel/state';
    second.simulatingDisconnect = true;
    await second.page.route(poll, async route => {
        ++interruptions;
        await route.fulfill({ status: 503 });
    });
    const [paused] = await Promise.all([
        waitState(first, state => state.paused, 'server paused the strategy room'),
        waitState(second, state => label(state, 'Action feedback').includes('Connection interrupted'), 'guest noticed disconnection')
    ]);
    await second.page.unroute(poll);
    const resumed = await waitState(second, state => state.room === initial.room && state.round === 2 && !state.paused &&
        label(state, 'Active Blessing').includes(choices[1].name) && !label(state, 'Action feedback').includes('Connection interrupted'),
        'guest resumed with the same blessing');
    second.simulatingDisconnect = false;
    assert.ok(interruptions > 0);
    assert.deepEqual(resumed.seats.map(seat => seat.blessing), selectedIds);
    assert.deepEqual(resumed.seats, paused.seats);
    await capture(second, 'strategy-reconnected');
    await finish(...players);
    const final = terminal(first.state);
    assert.deepEqual(terminal(second.state), final);
    assert.deepEqual(final.seats.map(seat => seat.blessing), selectedIds);
    await capture(first, 'strategy-finished-blessing');
    await Promise.all(players.map(async player => {
        await click(player, 'Return to Showcase');
        await waitState(player, state => state.hub === 'Lobby', 'back after strategy match');
    }));
    await joinByRoom(first, second);
    const reset = await waitState(first, state => state.room && state.room !== initial.room && state.phase === 'Preparing', 'fresh room');
    assert.equal(reset.round, 1);
    assert.ok(reset.seats.every(seat => seat.blessing === 0 && seat.offers.length === 0 && seat.cells.every(piece => piece.hero === 0)));
    await capture(first, 'strategy-new-match');
    return { room: initial.room, sale, optionsByPlayer, choices, interruptions, resumed, final,
        reset: { room: reset.room, round: reset.round, seats: reset.seats } };
}

async function verifyCoop(url, origin) {
    const [host, guest] = await Promise.all([openPage('coop-host', url), openPage('coop-guest', url)]);
    const players = [host, guest];
    const profiles = ['coop-browser-host', 'coop-browser-guest'];
    for (const player of players) {
        player.page.on('response', async response => {
            if (!response.ok() || !/\/trunk-duel\/coop\/(?:create|join|state|command)$/.test(new URL(response.url()).pathname)) return;
            try { player.coop = await response.json(); }
            catch (error) { if (!player.page.isClosed()) report.errors.push(error.message); }
        });
    }
    async function openCoop(player, index) {
        await click(player, 'M001 Profile');
        await click(player, 'M001 Co-op Guard');
        await type(player, 'Co-op Profile', profiles[index]);
    }
    await Promise.all(players.map(player => click(player, 'M001 Duel')));
    await Promise.all(players.map(openCoop));
    await click(host, 'Co-op Create Room');
    const created = await waitFor(() => host.coop?.roomCode, 'new co-op code');
    await type(guest, 'Co-op Room Code', created);
    await click(guest, 'Co-op Join Room');
    await Promise.all(players.map(player => waitFor(() => player.coop?.match.phase === 1, 'co-op preparation')));

    async function summonCrew() {
        await Promise.all(players.map(async (player, index) => {
            for (let hero = 0; hero < 4; hero++) {
                const before = player.coop.match.seats[index].food;
                await click(player, 'Co-op Summon');
                await waitFor(() => player.coop?.match.seats[index].food === before - 3, 'accepted co-op summon');
            }
        }));
    }

    await summonCrew();
    const beforeSale = host.coop.match.seats[0].food;
    await click(host, 'Co-op Board 0 Cell 0');
    await click(host, 'Co-op Sell');
    await waitFor(() => host.coop?.match.seats[0].food === beforeSale + 1 && !host.coop.match.seats[0].cells[0],
        'accepted co-op sale');
    await click(host, 'Co-op Summon');
    await waitFor(() => host.coop?.match.seats[0].food === beforeSale - 2 && host.coop.match.seats[0].cells[0],
        'refilled co-op slot');
    await capture(host, 'coop-first-ready');

    await click(host, 'Co-op Ready');
    await waitFor(() => host.coop?.match.seats[0].ready, 'host ready');
    const poll = origin + '/trunk-duel/coop/state';
    let missedPolls = 0;
    guest.simulatingDisconnect = true;
    await guest.page.route(poll, async route => {
        ++missedPolls;
        await route.fulfill({ status: 503 });
    });
    const froze = await waitFor(() => host.coop?.paused && host.coop.match, 'co-op paused');
    await waitState(host, state => label(state, 'Progression status').includes('reconnect'), 'pause visible');
    await guest.page.unroute(poll);
    const resumed = await waitFor(() => !guest.coop?.paused && host.coop?.paused === false && guest.coop?.match, 'co-op resumed');
    guest.simulatingDisconnect = false;
    assert.deepEqual(resumed.seats, froze.seats);
    assert.equal(resumed.wave, froze.wave);
    assert.ok(missedPolls > 0);
    await click(guest, 'Co-op Ready');
    await Promise.all(players.map(player => waitFor(() => player.coop?.match.wave === 2 && player.coop.match.phase === 1,
        'second co-op wave', 30000)));
    await summonCrew();
    await Promise.all(players.map(player => click(player, 'Co-op Ready')));
    const final = await Promise.all(players.map(player => waitFor(() => player.coop?.clearSaved && player.coop.match,
        'saved co-op victory', 35000)));
    assert.deepEqual(final[0], final[1]);
    assert.equal(final[0].outcome, 1);
    const [firstClear, secondClear] = await Promise.all([
        postJson(host, origin, 'coop/progress', { profile: profiles[0] }),
        postJson(guest, origin, 'coop/progress', { profile: profiles[1] })
    ]);
    assert.ok(firstClear.cleared && secondClear.cleared);
    assert.equal(firstClear.firstEncounter, secondClear.firstEncounter);
    await capture(host, 'coop-shared-victory');

    if (options.activities) {
        await click(host, 'Close progression');
        report.activities = await verifyActivities(host, origin, profiles[0]);
        return { firstClear, secondClear };
    }

    await Promise.all(players.map(player => click(player, 'Close progression')));
    await Promise.all(players.map(openCoop));
    await click(host, 'Co-op Stage');
    await click(host, 'Co-op Create Room');
    const rematch = await waitFor(() => host.coop?.roomCode !== created && host.coop?.roomCode, 'second co-op room');
    await type(guest, 'Co-op Room Code', rematch);
    await click(guest, 'Co-op Join Room');
    const rematchStart = await waitFor(() => host.coop?.roomCode === rematch && host.coop.match.phase === 1 &&
        host.coop.match, 'second co-op stage begins');
    assert.equal(rematchStart.stage, 'ember-crossing');
    assert.equal(rematchStart.wave, 1);
    await click(guest, 'Close progression');
    await waitFor(() => host.coop?.match.outcome === 3, 'abandoned co-op room');
    await waitState(host, state => label(state, 'Progression status') === 'Room abandoned', 'abandonment visible');
    return { missedPolls, resumedWave: resumed.wave, foodAfterSale: beforeSale + 1, final: final[0],
        firstClear, secondClear, rematch: { room: rematch, stage: rematchStart.stage, outcome: host.coop.match.outcome } };
}

async function verifyActivities(session, origin, profile) {
    const activityId = 'coop-first-clear';
    const claim = `M001 Activity Claim ${activityId}`;
    const before = await postJson(session, origin, 'activities', { profile });
    assert.ok(before.activities.find(activity => activity.id === activityId).canClaim, 'The co-op campaign must be open for this smoke.');
    await click(session, 'M001 Profile');
    await type(session, 'M001 Profile Name', profile);
    await click(session, 'M001 Load Profile');
    await waitLabel(session, 'Progression status', profile);
    await waitLabel(session, 'M001 Competitive Stats', 'Rating');
    await click(session, 'M001 Activities');
    await waitLabel(session, 'M001 Activity Details competitive-week', '0 / 2');
    await waitLabel(session, `M001 Activity Details ${activityId}`, '1 / 1');
    await waitLabel(session, `${claim} Caption`, 'Claim reward');
    assert.deepEqual((await postJson(session, origin, 'activities', { profile })).shards, before.shards);
    await capture(session, 'activities-claimable');

    const query = origin + '/trunk-duel/activities';
    session.simulatingDisconnect = true;
    await session.page.route(query, route => route.fulfill({ status: 503 }));
    await click(session, 'M001 Activity Refresh');
    await waitLabel(session, 'Progression status', 'Activities unavailable');
    await session.page.unroute(query);
    session.simulatingDisconnect = false;
    await click(session, 'M001 Activity Refresh');
    await waitLabel(session, `${claim} Caption`, 'Claim reward');
    await click(session, claim);
    const claimed = await waitLabel(session, `${claim} Caption`, 'Claimed');
    const balance = await waitLabel(session, 'Progression status', `${before.shards + 2} shards`);
    await capture(session, 'activities-claimed');
    await click(session, 'M001 Activity Back');
    await waitLabel(session, 'Progression status', `${profile}  |  ${before.gold} gold  |  ${before.shards + 2} shards`);
    return { profile, claimed, balance, recoveredFrom503: true };
}

async function verifyRealm(url, origin) {
    const player = await openPage('alien-realm', url);
    const profile = 'realm-browser';
    await click(player, 'M001 Duel');
    await click(player, 'M001 Profile');
    await type(player, 'M001 Profile Name', profile);
    await click(player, 'M001 Load Profile');
    await waitLabel(player, 'Progression status', profile);
    await waitLabel(player, 'M001 Competitive Stats', 'Rating');
    await click(player, 'M001 Alien Realm');
    const initial = await waitState(player, state => label(state, 'M001 Realm Stars').includes('0 / 6'), 'empty chapter progress');
    assert.equal(findControl(initial, 'M001 Realm Stage 2'), undefined);
    await click(player, 'M001 Realm Formation');
    await click(player, 'M001 Realm Slot 1');
    await click(player, 'M001 Realm Slot 3');
    await click(player, 'M001 Realm Save Formation');
    await waitLabel(player, 'M001 Realm Stars', '0 / 6');
    const formation = (await postJson(player, origin, 'realm', { profile })).formation;
    assert.deepEqual(formation, [2, 3, 1]);

    async function playChapter(fillBoard) {
        await waitState(player, state => state.phase === 'Preparing' && state.round === 1 &&
            !label(state, 'Progression status') && findControl(state, 'Ready'), 'new realm battle');
        for (let round = 1; round <= 3; round++) {
            const state = await waitState(player, state => state.phase === 'Finished' ||
                (state.phase === 'Preparing' && state.round === round && findControl(state, 'Ready')), `realm preparation ${round}`);
            if (state.phase === 'Finished') break;
            if (fillBoard) {
                for (let remaining = 6; remaining > 0 && findControl(player.state, 'Summon'); remaining--) {
                    const food = player.state.seats[0].food;
                    await click(player, 'Summon');
                    await waitState(player, state => state.seats[0].food < food, 'accepted realm summon');
                }
            }
            await click(player, 'Ready');
        }
        await waitState(player, state => state.phase === 'Finished', 'realm battle result');
    }

    await click(player, 'M001 Realm Stage 1');
    await click(player, 'M001 Realm Start');
    await playChapter(false);
    const loss = await waitLabel(player, 'M001 Realm Result', '0 / 3 stars');

    const settlement = origin + '/trunk-duel/realm/settle';
    player.simulatingDisconnect = true;
    await player.page.route(settlement, route => route.fulfill({ status: 503 }));
    await click(player, 'M001 Realm Retry');
    await playChapter(true);
    await waitState(player, state => findControl(state, 'M001 Realm Retry Settlement'), 'settlement retry offered');
    await player.page.unroute(settlement);
    player.simulatingDisconnect = false;
    await click(player, 'M001 Realm Retry Settlement');
    const first = await waitLabel(player, 'M001 Realm Result', '3 / 3 stars');
    await click(player, 'M001 Realm Chapters');
    await click(player, 'M001 Realm Claim 2');
    await waitLabel(player, 'M001 Realm Balance', '4 gold');
    await click(player, 'M001 Realm Stage 2');
    await click(player, 'M001 Realm Start');
    await playChapter(true);
    const second = await waitLabel(player, 'M001 Realm Result', '3 / 3 stars');
    await click(player, 'M001 Realm Chapters');
    await click(player, 'M001 Realm Claim 5');
    await waitLabel(player, 'M001 Realm Balance', '2 shards');
    await capture(player, 'realm-both-chapters');
    const saved = await postJson(player, origin, 'realm', { profile });
    assert.equal(saved.totalStars, 6);
    assert.equal(saved.gold, 4);
    assert.equal(saved.shards, 2);
    assert.ok(saved.rewards.every(reward => reward.claimed));
    await click(player, 'M001 Realm Profile');
    await waitLabel(player, 'Progression status', `${profile}  |  4 gold  |  2 shards`);
    return { loss, first, second, saved, recoveredFrom503: true };
}

async function verifyJourney(url, origin) {
    const profile = 'journey-browser';
    const { players: [player, rival] } = await playPair(url, [profile, 'journey-browser-rival'], 'journey-', false);
    await waitLabel(player, 'M001 Competitive Result', 'to');
    await rival.page.close();
    const baseline = await postJson(player, origin, 'journey', { profile });
    assert.equal(baseline.chapters[0].progress, 1);
    assert.ok(baseline.chapters[0].unlocked && !baseline.chapters[1].unlocked);
    assert.equal(baseline.mail.length, 0);

    await click(player, 'M001 Profile');
    await click(player, 'M001 Journey');
    await waitLabel(player, 'M001 Journey Chapter 1', '1 / 1');
    assert.equal(findControl(player.state, 'M001 Journey Deliver 2'), undefined);
    await click(player, 'M001 Journey Deliver 1');
    await waitLabel(player, 'M001 Journey Inbox Caption', '1 unread');
    await click(player, 'M001 Journey Inbox');
    await waitLabel(player, 'M001 Journey Unread', '1 unread');
    await click(player, 'M001 Journey Mail 1');
    await waitLabel(player, 'M001 Journey Message State', 'Reward ready');
    const opened = await postJson(player, origin, 'journey', { profile });
    assert.equal(opened.gold, baseline.gold);
    assert.equal(opened.unreadCount, 0);
    assert.ok(opened.mail[0].read && !opened.mail[0].claimed && opened.chapters[1].unlocked);

    const claim = origin + '/trunk-duel/journey/claim';
    player.simulatingDisconnect = true;
    await player.page.route(claim, route => route.fulfill({ status: 503 }));
    await click(player, 'M001 Journey Claim 1');
    await waitLabel(player, 'Progression status', 'Journey unavailable');
    await player.page.unroute(claim);
    player.simulatingDisconnect = false;
    await click(player, 'M001 Journey Claim 1');
    await waitLabel(player, 'M001 Journey Message State', 'Reward claimed');
    await capture(player, 'journey-claimed');
    await click(player, 'M001 Journey Back Inbox');
    await waitLabel(player, 'M001 Journey Mail 1 Caption', 'Claimed');
    await click(player, 'M001 Journey Profile');
    const summary = await waitLabel(player, 'Progression status', `${profile}  |  ${baseline.gold + 4} gold`);
    const saved = await postJson(player, origin, 'journey', { profile });
    assert.equal(saved.gold, baseline.gold + 4);
    assert.ok(saved.mail[0].claimed);
    return { profile, summary, saved, recoveredFrom503: true };
}

async function sellAndResummon(player) {
    await summon(player, 1);
    const initial = player.state;
    const before = initial.seats[initial.seat].food;
    await click(player, 'Your cell 0');
    await waitLabel(player, 'Sell Hero Caption', '+1 food');
    await click(player, 'Sell Hero');
    const sold = await waitState(player, state => pieces(state)[0].hero === 0 && state.seats[state.seat].food === before + 1,
        'sale frees the slot and refunds food');
    await summon(player, 1);
    const resummoned = player.state.seats[player.state.seat].food;
    assert.equal(resummoned, before - 2);
    assert.ok(pieces(player.state)[0].hero > 0);
    return { before, after: sold.seats[sold.seat].food, resummoned };
}

async function playPair(url, names, prefix, verifyCancellation = true, recordBlessing = false) {
    const first = await openPage(prefix + 'first', url);
    const second = await openPage(prefix + 'second', url);
    const players = [first, second];
    if (options.rooms) await joinByRoom(first, second, names);
    else await pairThroughShowcase(first, second, names, verifyCancellation);
    const [firstStart, secondStart] = await Promise.all(players.map(session =>
        waitState(session, state => state.room && state.phase === 'Preparing', 'paired duel board')));
    assert.equal(firstStart.room, secondStart.room);
    assert.notEqual(firstStart.seat, secondStart.seat);
    await Promise.all([summon(first, 6), summon(second, 3)]);
    await merge(first);
    await capture(first, prefix + '03-multiplayer-preparation');
    if (recordBlessing) {
        await Promise.all(players.map(player => click(player, 'Ready')));
        const preparation = await waitState(first, state => state.round === 2 && state.phase === 'Preparing' &&
            state.seats[state.seat].offers.length === 2, 'competitive blessing offers', 40000);
        const blessing = preparation.seats[preparation.seat].offers[0];
        await click(first, 'Blessing Option 1');
        await waitState(first, state => state.seats[state.seat].blessing === blessing.id, 'competitive blessing accepted');
    }
    await finish(first, second);
    const final = terminal(first.state);
    assert.deepEqual(terminal(second.state), final, 'Both browsers must receive the same authoritative result.');
    assert.ok(final.winner >= 0, 'The fixture must produce a winner.');
    assert.equal(label(first.state, 'Duel result'), final.winner === first.state.seat ? 'Victory' : 'Defeat');
    assert.equal(label(second.state, 'Duel result'), final.winner === second.state.seat ? 'Victory' : 'Defeat');
    await capture(first, prefix + '04-first-result');
    await capture(second, prefix + '05-second-result');
    return { players, final };
}

async function verifyCompetitive(url, origin) {
    const profile = 'browser-alpha';
    const opponents = ['browser-beta', 'browser-gamma', 'browser-beta'];
    const opponentRatings = [985, 985, 970];
    const matches = [];
    let panels;
    for (const [index, opponent] of opponents.entries()) {
        const prefix = `competitive-${index + 1}-`;
        const lastMatch = index === opponents.length - 1;
        const { players, final } = await playPair(url, [profile, opponent], prefix, index === 0, lastMatch);
        const [first, second] = players;
        assert.equal(final.winner, first.state.seat);
        const winAfter = 1025 + 25 * index;
        const loseAfter = opponentRatings[index];
        const resultLabels = await Promise.all([
            waitLabel(first, 'M001 Competitive Result', `${winAfter - 25} to ${winAfter} (+25)`),
            waitLabel(second, 'M001 Competitive Result', `${loseAfter + 15} to ${loseAfter} (-15)`)
        ]);
        await capture(first, prefix + '06-competitive-rating');
        const ratings = await Promise.all(players.map(async (session, seatIndex) => {
            const name = [profile, opponent][seatIndex];
            const seat = await waitFor(() => session.seat, `${session.name} room seat`);
            const before = await postJson(session, origin, 'profile', { profile: name });
            const receipt = await postJson(session, origin, 'settle', seat);
            const retried = await postJson(session, origin, 'settle', seat);
            assert.deepEqual(retried, receipt);
            assert.deepEqual(await postJson(session, origin, 'profile', { profile: name }), before);
            assert.equal(before.competitive.rating, [winAfter, loseAfter][seatIndex]);
            const state = before.competitive;
            const progress = await waitLabel(session, 'M001 Competitive Result Progress',
                `Season ${state.seasonId}  |  Matches ${state.completedMatches} / 3  |  Wins ${Math.min(state.wins, 1)} / 1`);
            return { name, receipt, delta: resultLabels[seatIndex], progress, state };
        }));
        assert.equal(ratings[0].receipt.matchId, ratings[1].receipt.matchId);
        matches.push({ room: first.state.room, final, ratings });
        if (lastMatch) panels = await verifyCompetitivePanels(first, origin, profile, {
            seasonId: ratings[0].state.seasonId, final, ratingBefore: winAfter - 25, ratingAfter: winAfter
        });
        for (const player of players) {
            await click(player, 'Return to Showcase');
            await waitState(player, state => state.hub === 'Lobby', 'returned after the competitive match');
            await player.page.close();
        }
    }
    assert.equal(new Set(matches.map(match => match.ratings[0].receipt.matchId)).size, matches.length);
    const collection = await verifyHeroCollection(url, origin, profile);
    return { matches, panels, collection };
}

async function verifyHeroCollection(url, origin, profile) {
    const browser = await openPage('hero-collection', url);
    await click(browser, 'M001 Duel');
    await click(browser, 'M001 Profile');
    await type(browser, 'M001 Profile Name', profile);
    await click(browser, 'M001 Load Profile');
    await waitLabel(browser, 'Progression status', '5 shards');
    await click(browser, 'M001 Hero Collection');
    await click(browser, 'M001 Formation Slot 1');
    await waitLabel(browser, 'M001 Formation Slot 1 Caption', 'Ranger');
    await click(browser, 'M001 Save Formation');
    await waitState(browser, state => state.controls.some(control => control.name === 'M001 Save Formation' && !control.enabled),
        'saved starter formation order');
    await click(browser, 'M001 Unlock Hero 6');
    await waitLabel(browser, 'M001 Owned Heroes', 'Bolt');
    await waitLabel(browser, 'Progression status', '3 shards');
    await click(browser, 'M001 Formation Plan 2');
    await click(browser, 'M001 Formation Slot 1');
    await waitLabel(browser, 'M001 Formation Slot 1 Caption', 'Bolt');
    await click(browser, 'M001 Save Formation');
    await click(browser, 'M001 Activate Formation');
    await waitLabel(browser, 'M001 Formation Plan 2 Caption', 'Active');
    await capture(browser, 'hero-collection-active-formation');
    await click(browser, 'Close progression');
    await click(browser, 'Restart');
    await summon(browser, 1);
    const summonId = pieces(browser.state)[0].hero;
    assert.equal(summonId, 6);
    const stored = await postJson(browser, origin, 'profile', { profile });
    assert.deepEqual(stored.collection.plans[0], [2, 1, 3]);
    assert.deepEqual(stored.collection.plans[1], [6, 2, 3]);
    assert.equal(stored.collection.activePlanIndex, 1);
    assert.equal(stored.shards, 3);
    await capture(browser, 'hero-collection-summoned-bolt');
    await click(browser, 'M001 Trials');
    await click(browser, 'M001 Trial 1');
    await waitState(browser, state => state.seats[1]?.life === 2 && state.phase === 'Preparing', 'Lantern Gate opened');
    for (let round = 1; round <= 4 && browser.state.phase !== 'Finished'; round++) {
        const prepared = await waitState(browser, state => state.round === round && state.phase === 'Preparing',
            `Lantern Gate preparation ${round}`);
        await summon(browser, Math.min(Math.floor(prepared.seats[0].food / 3), pieces(prepared).filter(piece => !piece.hero).length));
        if (round === 1) assert.ok(pieces(browser.state).some(piece => piece.hero === 6));
        await click(browser, 'Ready');
        await waitState(browser, state => state.round > round || state.phase === 'Finished', `Lantern Gate round ${round}`);
    }
    assert.equal(browser.state.winner, 0);
    await waitLabel(browser, 'Action feedback', 'Trial complete');
    await click(browser, 'M001 Profile');
    await click(browser, 'M001 Hero Collection');
    await click(browser, 'M001 Unlock Hero 4');
    await waitLabel(browser, 'M001 Owned Heroes', 'Bastion');
    await capture(browser, 'hero-collection-trial-unlocked-bastion');
    browser.state = null;
    await browser.page.reload();
    await waitState(browser, state => state.hub === 'Lobby', 'same-origin trial reload');
    await click(browser, 'M001 Duel');
    await click(browser, 'M001 Trials');
    await waitState(browser, state => findControl(state, 'M001 Trial 2'), 'trial prerequisite persisted after reload');
    await browser.page.close();
    return {
        summonId, trialUnlock: 'Bastion', trialReopened: true, shards: stored.shards,
        activePlan: stored.collection.activePlanIndex, plans: stored.collection.plans
    };
}

async function verifyCompetitivePanels(session, origin, profile, { seasonId, final, ratingBefore, ratingAfter }) {
    await click(session, 'M001 Profile');
    const stats = await waitLabel(session, 'M001 Competitive Stats', 'Rating 1075');
    assert.ok(stats.includes('3 W / 0 L / 0 D'), stats);
    await click(session, 'M001 Leaderboard');
    const rank = await waitLabel(session, 'M001 Leaderboard Own Rank', '#1');
    const leaders = await Promise.all([
        waitLabel(session, 'M001 Leaderboard Row 1', 'browser-alpha'),
        waitLabel(session, 'M001 Leaderboard Row 2', 'browser-gamma'),
        waitLabel(session, 'M001 Leaderboard Row 3', 'browser-beta')
    ]);
    assert.deepEqual(leaders.map((row, index) => row.includes(['1075', '985', '970'][index])), [true, true, true]);
    await capture(session, 'competitive-leaderboard');
    await click(session, 'M001 Competitive Back');
    await click(session, 'M001 Season Tasks');
    const tasks = [];
    for (const [task, control, goal] of [[0, 'M001 Season Match Task', '3 / 3'], [1, 'M001 Season Win Task', '1 / 1']]) {
        await waitLabel(session, control + ' Caption', goal);
        await click(session, control);
        const claimed = await waitLabel(session, control + ' Caption', 'Claimed');
        assert.equal(findControl(session.state, control), undefined);
        const before = await postJson(session, origin, 'profile', { profile });
        assert.deepEqual(await postJson(session, origin, 'claim-season-task', { profile, task, seasonId }), before);
        tasks.push(claimed);
    }
    await capture(session, 'competitive-season-tasks');
    await click(session, 'M001 Competitive Back');
    const balance = await waitLabel(session, 'Progression status', '14 gold  |  5 shards');
    await click(session, 'M001 Match History');
    await waitLabel(session, 'M001 Match History Entry 2', 'Victory');
    const history = session.state.labels.filter(item => item.name.startsWith('M001 Match History Entry '));
    assert.equal(history.length, 3);
    await capture(session, 'competitive-match-history');
    const replay = await verifyReplay(session, final.round, final.seats[session.state.seat].blessingName, ratingBefore, ratingAfter);
    return { stats, rank, leaders, tasks, balance, history, replay };
}

async function verifyReplay(session, finalRound, blessing, ratingBefore, ratingAfter) {
    await click(session, 'M001 Watch Replay 0');
    const opening = await waitLabel(session, 'Progression status', 'Round 1  |  Step 1/');
    await click(session, 'M001 Replay Next');
    const action = await waitLabel(session, 'M001 Replay Action', 'Summon');
    const pauseButton = await position(session, 'M001 Replay Toggle');
    await click(session, 'M001 Replay Toggle');
    const advanced = await waitState(session, state => label(state, 'M001 Replay Toggle Caption') === 'Pause' &&
        !label(state, 'Progression status').includes('Step 2/'), 'replay advances automatically');
    await session.page.mouse.click(pauseButton.x, pauseButton.y, { delay: 65 });
    const paused = await waitLabel(session, 'M001 Replay Toggle Caption', 'Play');
    const pausedFrame = label(session.state, 'Progression status');
    await delay(850);
    assert.equal(label(session.state, 'Progression status'), pausedFrame, 'Paused replay keeps its frame.');
    await click(session, 'M001 Replay Round 2');
    await waitLabel(session, 'Progression status', 'Round 2');
    await click(session, 'M001 Replay Next');
    assert.ok(blessing, 'The live competitive match selected a blessing.');
    const blessingAction = await waitLabel(session, 'M001 Replay Action', 'Choose blessing');
    const blessingSeat = await waitLabel(session, 'M001 Replay Seat 0', blessing);
    await capture(session, 'competitive-replay-blessing');
    await click(session, `M001 Replay Round ${finalRound}`);
    await waitLabel(session, 'Progression status', `Round ${finalRound}`);
    await click(session, 'M001 Replay Toggle');
    const result = await waitLabel(session, 'M001 Replay Result', `Win  |  Rating ${ratingBefore} to ${ratingAfter}`);
    await capture(session, 'competitive-replay-result');
    await click(session, 'M001 Replay Back');
    await waitLabel(session, 'Progression status', 'Match history');
    await click(session, 'Close progression');
    return { opening, action, advancedFrame: label(advanced, 'Progression status'), paused, pausedFrame,
        blessingAction, blessingSeat, result };
}

async function waitLabel(session, name, content) {
    const state = await waitState(session, state => label(state, name).includes(content), `${name}: ${content}`);
    return label(state, name);
}

async function postJson(session, origin, action, body) {
    const response = await session.page.request.post(`${origin}/trunk-duel/${action}`, { data: body });
    assert.ok(response.ok(), `${action} returned ${response.status()}.`);
    return response.json();
}

async function verifyReward(session, origin, profile) {
    const seat = await waitFor(() => session.seat, `${session.name} room seat from the game state response`);
    const post = (action, body) => postJson(session, origin, action, body);
    if (!options.rooms) {
        await waitState(session, state => label(state, 'Action feedback') === 'Match result saved. View it in Profile.', 'automatic settlement');
        await click(session, 'M001 Profile');
        await click(session, 'M001 Match History');
        await waitState(session, state => state.labels.some(item => item.name.startsWith('M001 Match History Entry ')), 'visible match history');
        assert.equal(session.state.labels.filter(item => item.name.startsWith('M001 Match History Entry ')).length, 1);
        await capture(session, `06-${session.name}-match-history`);
    } else {
        await click(session, 'M001 Claim Match');
        await waitState(session, state => label(state, 'Progression status').startsWith('Match reward:'), 'manual claim');
    }
    const before = await post('profile', { profile });
    const receipt = await post('settle', seat);
    const retry = await post('settle', seat);
    const after = await post('profile', { profile });
    assert.deepEqual(retry, receipt);
    assert.equal(after.gold, receipt.gold);
    assert.equal(after.shards, receipt.shards);
    assert.equal(before.gold, after.gold, 'The reward must already have been credited.');
    assert.equal(before.shards, after.shards);
    return { profile, receipt, retried: true, gold: after.gold, shards: after.shards };
}
