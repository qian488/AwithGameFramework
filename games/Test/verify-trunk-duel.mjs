import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { once } from 'node:events';
import { createWriteStream } from 'node:fs';
import { access, mkdir, readFile, rename, writeFile } from 'node:fs/promises';
import { createServer, request as forward } from 'node:http';
import { join, resolve } from 'node:path';
import { setTimeout as delay } from 'node:timers/promises';

const [assemblyArgument, playerArgument, outputArgument, ...extra] = process.argv.slice(2);
const competitive = extra.length === 1 && extra[0] === '--competitive';
const strategy = extra.length === 1 && extra[0] === '--strategy';
const coop = extra.length === 1 && extra[0] === '--coop';
const activities = extra.length === 1 && extra[0] === '--activities';
const realm = extra.length === 1 && extra[0] === '--realm';
const journey = extra.length === 1 && extra[0] === '--journey';
if (!assemblyArgument || !playerArgument || !outputArgument || (extra.length && !competitive && !strategy && !coop && !activities && !realm && !journey))
    throw new Error('Pass Test.Server.dll, the ShowcaseHub Windows Player, a new report directory, and optionally --competitive, --strategy, --coop, --activities, --realm or --journey.');

const assembly = resolve(assemblyArgument);
const player = resolve(playerArgument);
const output = resolve(outputArgument);
await Promise.all([access(assembly), access(player)]);
await mkdir(output);

const children = [];
const report = { passed: false };
const proxy = createServer((incoming, outgoing) => {
    const isState = incoming.method === 'POST' && (incoming.url === '/trunk-duel/state' || incoming.url === '/trunk-duel/coop/state');
    const isActivityQuery = incoming.method === 'POST' && incoming.url === '/trunk-duel/activities';
    const isRealmSettlement = incoming.method === 'POST' && incoming.url === '/trunk-duel/realm/settle';
    const isJourneyClaim = incoming.method === 'POST' && incoming.url === '/trunk-duel/journey/claim';
    if ((dropPolling && isState) || (dropActivityQuery && isActivityQuery) || (dropRealmSettlement && isRealmSettlement) ||
        (dropJourneyClaim && isJourneyClaim)) {
        if (isState) ++droppedPolls;
        if (isActivityQuery) ++droppedActivityQueries;
        if (isRealmSettlement) ++droppedRealmSettlements;
        if (isJourneyClaim) ++droppedJourneyClaims;
        incoming.resume();
        outgoing.writeHead(503, { connection: 'close' }).end();
        return;
    }
    const upstream = forward({ hostname: '127.0.0.1', port: serverPort, path: incoming.url,
        method: incoming.method, headers: { ...incoming.headers, host: `127.0.0.1:${serverPort}` }, agent: false }, response => {
        if (isState && response.statusCode === 404) ++missingRoomResponses;
        outgoing.writeHead(response.statusCode, response.headers);
        response.pipe(outgoing);
    });
    upstream.on('error', () => {
        if (!outgoing.headersSent) outgoing.writeHead(502);
        outgoing.end();
    });
    outgoing.on('close', () => upstream.destroy());
    incoming.pipe(upstream);
});
let serverPort;
let dropPolling = false;
let droppedPolls = 0;
let dropActivityQuery = false;
let droppedActivityQueries = 0;
let dropRealmSettlement = false;
let droppedRealmSettlements = 0;
let dropJourneyClaim = false;
let droppedJourneyClaims = 0;
let missingRoomResponses = 0;

try {
    const reservedPort = createServer();
    serverPort = await listen(reservedPort);
    await new Promise(done => reservedPort.close(done));
    const proxyPort = await listen(proxy);
    const configuration = join(output, 'server.json');
    await writeFile(configuration, JSON.stringify({ duelPort: serverPort, duelProfileDirectory: join(output, 'profiles') }));
    let server = await startServer(configuration, 'server-initial');
    if (competitive) report.competitive = await verifyCompetitive(server, configuration);
    else if (strategy) report.strategy = await verifyStrategy(proxyPort);
    else if (coop || activities) report.coop = await verifyCoop(proxyPort, activities ? 'activities' : 'coop');
    else if (realm) report.realm = await verifyRealm(server, configuration, proxyPort);
    else if (journey) report.journey = await verifyJourney(server, configuration, proxyPort);
    else await verifyRooms(server, configuration, proxyPort);
    report.passed = true;
} catch (error) {
    report.error = error.stack;
    process.exitCode = 1;
    console.error(error.message);
} finally {
    await Promise.all(children.map(async job => {
        if (!job.exit) job.child.kill();
        await job.completed.catch(() => {});
    }));
    proxy.closeAllConnections();
    await new Promise(done => proxy.close(done));
    await writeFile(join(output, 'report.json'), JSON.stringify(report, null, 2));
}

async function verifyRealm(server, configuration, proxyPort) {
    const clients = await startPlayers('realm', proxyPort, proxyPort);
    await stage(clients[0], 'realm-ready');
    dropRealmSettlement = true;
    await signal(clients, 'interrupt-realm');
    const interrupted = await stage(clients[0], 'realm-retry');
    assert.equal(interrupted.realmFailure, 'Chapter result unavailable');
    assert.equal(droppedRealmSettlements, 1);
    dropRealmSettlement = false;
    await signal(clients, 'resume-realm');
    const [finished] = await completedPlayers(clients);
    assert.equal(finished.realmStars, 'Total stars  |  6 / 6');

    server.child.kill();
    await server.completed;
    await startServer(configuration, 'server-restarted');
    const reopened = await startPlayers('realm-reopen', serverPort, serverPort);
    const [readback] = await completedPlayers(reopened);
    assert.equal(readback.realmStars, finished.realmStars);
    assert.equal(readback.realmBalance, finished.realmBalance);
    return { finished, readback, droppedRealmSettlements };
}

async function verifyJourney(server, configuration, proxyPort) {
    const profile = 'journey-windows';
    const clients = await startPlayers('journey', proxyPort, serverPort, 'journey', [profile, 'journey-guest']);
    await stage(clients[0], 'queued');
    await signal([clients[1]], 'queue');
    await stage(clients[0], 'journey-before-claim');
    dropJourneyClaim = true;
    await signal([clients[0]], 'interrupt-journey');
    const interrupted = await stage(clients[0], 'journey-claim-failed');
    assert.equal(interrupted.journeyFailure, 'Journey unavailable. Try again or refresh.');
    assert.equal(droppedJourneyClaims, 1);
    dropJourneyClaim = false;
    await signal([clients[0]], 'resume-journey');
    const [finished, guest] = await completedPlayers(clients);
    assert.equal(finished.competitive.matchId, guest.competitive.matchId);
    assert.equal(finished.journeyClaim, 'Reward claimed');

    server.child.kill();
    await server.completed;
    await startServer(configuration, 'server-journey-restarted');
    const reopened = await startPlayers('journey-reopen', serverPort, serverPort, 'journey-reopen', [profile]);
    const [readback] = await completedPlayers(reopened);
    assert.equal(readback.journeyReadback, finished.journeyReadback);
    assert.equal(readback.journeyBalance, finished.journeyBalance);
    return { finished, readback, droppedJourneyClaims };
}

async function verifyRooms(server, configuration, proxyPort) {
    const recovery = await startPlayers('recovery', serverPort, proxyPort);
    const assembled = await joined(recovery);
    await signal(recovery, 'ready');
    await Promise.all(recovery.map(client => stage(client, 'fighting')));
    dropPolling = true;
    const paused = await stage(recovery[0], 'paused');
    const frozen = await stage(recovery[0], 'frozen');
    assert.equal(paused.snapshot, frozen.snapshot, 'The authoritative match advanced while its guest was disconnected.');
    assert.equal(paused.round, 1);
    assert.ok(droppedPolls > 0, 'The proxy did not interrupt any guest state requests.');
    dropPolling = false;
    const resumed = await stage(recovery[1], 'resumed');
    assert.equal(resumed.room, paused.room);
    assert.equal(resumed.board, paused.board, 'The recovered guest saw different boards or match life.');
    assert.equal(resumed.round, paused.round);
    const settled = await Promise.all(recovery.map(client => stage(client, 'settled')));
    assert.equal(settled[0].snapshot, settled[1].snapshot);
    await signal(recovery, 'return');
    const completed = await completedPlayers(recovery);
    assert.equal(completed[0].result, completed[1].result);
    assert.notEqual(completed[0].winner, -1, 'Expected the supplied strategy to produce a winner.');
    assert.match(completed[0].profile, /^smoke-[a-f0-9]{12}$/);
    assert.equal(completed[0].reward, 'Match reward: 3 gold and 1 shards');
    assert.match(completed[0].upgradedRoster, /^Guard Lv 2/);
    assert.match(completed[0].mailBalance, /2 gold  \|  0 shards$/);
    assert.equal(completed[0].mailStatus, 'First match mail claimed');
    report.recovery = { room: assembled.room, droppedPolls, paused, resumed, players: completed };

    const restart = await startPlayers('restart', serverPort, proxyPort);
    const interrupted = await joined(restart);
    await signal(restart, 'ready');
    const fighting = await Promise.all(restart.map(client => stage(client, 'fighting')));
    assert.equal(fighting[0].room, fighting[1].room);
    server.child.kill();
    report.stoppedServer = await server.completed;
    server = await startServer(configuration, 'server-restarted');
    const rejected = await Promise.all(restart.map(client => stage(client, 'ended')));
    assert.ok(missingRoomResponses > 0, 'The restarted server did not return HTTP 404 for the guest’s old room.');
    assert.ok(rejected.every(client => client.room === interrupted.room));
    await signal(restart, 'new-room');
    const newRoom = await joined(restart, 'recreated');
    assert.notEqual(newRoom.room, interrupted.room);
    assert.notEqual(newRoom.room, assembled.room);
    await signal(restart, 'return');
    report.restart = { oldRoom: interrupted.room, newRoom: newRoom.room, missingRoomResponses,
        players: await completedPlayers(restart) };
}

async function verifyStrategy(proxyPort) {
    const players = await startPlayers('strategy', serverPort, proxyPort);
    const room = (await joined(players)).room;
    const sale = await stage(players[0], 'sold');
    assert.equal(sale.after - sale.before, 1);
    assert.equal(sale.after - sale.resummoned, 3);
    await signal(players, 'ready');

    const choices = await Promise.all(players.map(player => stage(player, 'chosen')));
    assert.equal(choices[0].round, 2);
    assert.equal(choices[1].round, 2);
    assert.deepEqual(choices[0].blessings, choices[1].blessings);
    assert.ok(choices[0].blessings.every(id => id > 0));
    assert.deepEqual(choices[0].offers, [0, 0]);
    assert.deepEqual(choices[1].offers, [0, 0]);
    dropPolling = true;
    const paused = await stage(players[0], 'paused');
    dropPolling = false;
    const resumed = await stage(players[1], 'resumed');
    assert.ok(droppedPolls > 0);
    assert.equal(resumed.room, room);
    assert.equal(resumed.round, 2);
    assert.deepEqual(resumed.blessings, choices[0].blessings);
    assert.deepEqual(resumed.blessings, paused.blessings);
    assert.equal(resumed.board, paused.board);

    await signal(players, 'finish');
    const terminal = await Promise.all(players.map(player => stage(player, 'settled')));
    assert.equal(terminal[0].snapshot, terminal[1].snapshot);
    assert.deepEqual(terminal.map(state => state.blessings), [choices[0].blessings, choices[0].blessings]);
    await signal(players, 'new-room');
    const reset = await joined(players, 'recreated');
    assert.notEqual(reset.room, room);
    assert.deepEqual(reset.blessings, [0, 0]);
    assert.deepEqual(reset.offers, [0, 0]);
    assert.equal(reset.round, 1);
    await signal(players, 'return');
    return { room, sale, choices, droppedPolls, paused, resumed, terminal, reset, players: await completedPlayers(players) };
}

async function verifyCoop(proxyPort, scenario) {
    const players = await startPlayers(scenario, serverPort, proxyPort);
    const room = (await joined(players)).room;
    dropPolling = true;
    const paused = await stage(players[0], 'paused');
    assert.equal(paused.room, room);
    assert.equal(paused.round, 1);
    assert.ok(droppedPolls > 0);
    dropPolling = false;
    await signal(players, 'ready');
    const settled = await Promise.all(players.map(player => stage(player, 'settled')));
    assert.equal(settled[0].round, 2);
    assert.equal(settled[0].snapshot, settled[1].snapshot);
    assert.match(settled[0].snapshot, /^Victory:/);
    if (scenario === 'activities') {
        const guest = players[1];
        await stage(guest, 'activities-open');
        dropActivityQuery = true;
        await signal([guest], 'interrupt-activities');
        await stage(guest, 'activities-unavailable');
        assert.equal(droppedActivityQueries, 1);
        dropActivityQuery = false;
        await signal([guest], 'restore-activities');
    }
    const completed = await completedPlayers(players);
    if (scenario === 'activities') {
        assert.equal(completed[1].activityRecovered, true);
        assert.ok(completed[1].activityFailure);
    }
    return { room, reconnect: { droppedPolls, paused }, settled, players: completed };
}

async function verifyCompetitive(server, configuration) {
    const profile = 'windows-alpha';
    const opponents = ['windows-beta', 'windows-gamma', 'windows-beta'];
    const opponentRating = [985, 985, 970];
    const matches = [];
    for (const [index, opponent] of opponents.entries()) {
        const number = index + 1;
        const pair = await startPlayers('competitive', serverPort, serverPort, `competitive-${number}`, [profile, opponent], number);
        await stage(pair[0], 'queued');
        await signal([pair[1]], 'queue');
        const [host, guest] = await completedPlayers(pair);
        assert.equal(host.result, guest.result);
        assert.equal(host.winner, host.competitive.seat);
        assert.notEqual(guest.winner, guest.competitive.seat);
        assert.equal(host.room, guest.room);
        assert.equal(host.competitive.matchId, guest.competitive.matchId);
        assert.equal(host.competitive.season, guest.competitive.season);
        assert.equal(host.competitive.before, 1000 + 25 * index);
        assert.equal(host.competitive.after, 1000 + 25 * number);
        assert.equal(host.competitive.matches, number);
        assert.equal(guest.competitive.before - guest.competitive.after, 15);
        assert.equal(guest.competitive.after, opponentRating[index]);
        matches.push({ host, guest });
    }
    assert.equal(new Set(matches.map(match => match.host.competitive.matchId)).size, matches.length);
    const final = matches.at(-1).host.competitive;
    assert.equal(final.historyCount, 3);
    const before = await competitivePost('profile', { profile });
    for (const task of [0, 1]) {
        const repeated = await competitivePost('claim-season-task', { profile, task, seasonId: final.season });
        assert.deepEqual(repeated, before, 'Task claim retry must return the same stored profile.');
    }
    const ranking = await competitivePost('leaderboard', { profile });
    assert.deepEqual(ranking.entries.map(entry => [entry.name, entry.rating, entry.rank]), [
        [profile, 1075, 1], ['windows-gamma', 985, 2], ['windows-beta', 970, 3]
    ]);

    server.child.kill();
    const stopped = await server.completed;
    await startServer(configuration, 'server-competitive-restarted');
    const reopened = await startPlayers('competitive-reopen', serverPort, serverPort, 'competitive-reopen', [profile]);
    const [reader] = await completedPlayers(reopened);
    assert.equal(reader.competitive.historyCount, 3);
    const collected = await competitivePost('profile', { profile });
    assert.equal(reader.collectionSummon, 6);
    assert.equal(collected.shards, before.shards - 2);
    assert.equal(collected.collection.activePlanIndex, 1);
    assert.deepEqual(collected.collection.plans[1], [6, 2, 3]);
    assert.deepEqual(await competitivePost('leaderboard', { profile }), ranking);
    return { matches, ranking, reward: { gold: before.gold, shards: before.shards }, restart: { stopped, reader } };
}

async function competitivePost(route, body) {
    const response = await fetch(`http://127.0.0.1:${serverPort}/trunk-duel/${route}`, {
        method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body), signal: AbortSignal.timeout(5000)
    });
    assert.ok(response.ok, `${route} returned HTTP ${response.status}.`);
    return response.json();
}

async function listen(server) {
    const bound = once(server, 'listening');
    server.listen(0, '127.0.0.1');
    await bound;
    return server.address().port;
}

function launch(executable, args, log) {
    const child = spawn(executable, args, { windowsHide: true });
    const job = { child };
    if (log) {
        const stream = createWriteStream(log);
        child.stdout.pipe(stream, { end: false });
        child.stderr.pipe(stream, { end: false });
        child.once('close', () => stream.end());
    } else {
        child.stdout.resume();
        child.stderr.resume();
    }
    job.completed = new Promise((done, fail) => {
        child.once('error', fail);
        child.once('close', (code, signal) => { job.exit = { code, signal }; done(job.exit); });
    });
    job.completed.catch(() => {});
    children.push(job);
    return job;
}

async function startServer(configuration, name) {
    const server = launch('dotnet', [assembly, '--config', configuration, '--run-for-seconds', '210'],
        join(output, `${name}.log`));
    await waitFor(
        async () => {
            const response = await fetch(`http://127.0.0.1:${serverPort}/trunk-duel/status`,
                { signal: AbortSignal.timeout(500) }).catch(() => null);
            return response?.ok && (await response.json()).ready;
        }, `Test.Server startup (${name})`, 15000, server);
    return server;
}

async function startPlayers(scenario, hostPort, guestPort, caseName = scenario, profiles = [], matchNumber) {
    const folder = join(output, caseName);
    await mkdir(folder);
    const clients = [];
    const seats = [['host', hostPort, profiles[0]], ['guest', guestPort, profiles[1]]];
    if (scenario === 'competitive-reopen' || scenario === 'realm' || scenario === 'realm-reopen' || scenario === 'journey-reopen') seats.pop();
    for (const [role, port, profile] of seats) {
        const directory = join(folder, role);
        await mkdir(directory);
        const log = join(directory, 'Player.log');
        const args = ['-batchmode', '-nographics', '-logFile', log,
            '-trunk-duel-pvp-smoke', directory, '-trunk-duel-pvp-role', role,
            '-trunk-duel-pvp-scenario', scenario, '-trunk-duel-port', String(port)];
        if (profile) args.push('-trunk-duel-pvp-profile', profile);
        if (matchNumber) args.push('-trunk-duel-pvp-match-number', String(matchNumber));
        const job = launch(player, args);
        Object.assign(job, { directory, role, log });
        clients.push(job);
    }
    return clients;
}

async function joined(clients, stageName = 'assembled') {
    const marker = stageName === 'assembled' ? 'created' : 'recreated-host';
    const created = await stage(clients[0], marker);
    assert.ok(created.room);
    await writeSignal(join(clients[1].directory, stageName === 'assembled' ? 'join.txt' : 'rejoin.txt'), created.room);
    const [host, guest] = await Promise.all(clients.map(client => stage(client, stageName)));
    assert.equal(host.room, created.room);
    assert.equal(guest.room, created.room);
    assert.equal(host.seat, 0);
    assert.equal(guest.seat, 1);
    return host;
}

function signal(clients, stageName) {
    return Promise.all(clients.map(client => writeSignal(join(client.directory, `${stageName}.txt`), 'go')));
}

async function writeSignal(path, message) {
    const pending = path + '.tmp';
    await writeFile(pending, message);
    await rename(pending, path);
}

function stage(client, stageName) {
    return waitFor(async () => {
        const value = await readFile(join(client.directory, `${stageName}.json`), 'utf8').catch(error => {
            if (error.code === 'ENOENT') return null;
            throw error;
        });
        return value && JSON.parse(value);
    }, `${client.role} ${stageName} (${client.log})`, 35000, client);
}

async function completedPlayers(clients) {
    return Promise.all(clients.map(async client => {
        const result = await stage(client, 'result');
        assert.ok(result.passed, result.error);
        const exited = await waitFor(() => client.exit, `${client.role} shutdown`, 10000);
        assert.equal(exited.code, 0);
        return result;
    }));
}

async function waitFor(read, description, milliseconds, job) {
    const deadline = Date.now() + milliseconds;
    while (Date.now() < deadline) {
        const found = await read();
        if (found) return found;
        if (job?.exit) throw new Error(`${description}: process exited ${JSON.stringify(job.exit)}.`);
        await delay(75);
    }
    throw new Error(`Timed out waiting for ${description}.`);
}
