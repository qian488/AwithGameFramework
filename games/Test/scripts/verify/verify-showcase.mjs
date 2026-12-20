import { spawn } from 'node:child_process';
import { mkdir, readFile, rm, writeFile } from 'node:fs/promises';
import { join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { setTimeout as delay } from 'node:timers/promises';

const [server, player, reportPath] = process.argv.slice(2);
if (!server || !player || !reportPath)
    throw new Error('Pass Test.Server.dll, the ShowcaseHub Windows Player and a new report directory.');

const output = resolve(reportPath);
await mkdir(output, { recursive: false });
const save = join(output, 'contract-data');
const adventureSave = join(output, 'adventure-data');

async function run(executable, args, deadline) {
    const child = spawn(executable, args, { windowsHide: true, stdio: 'inherit' });
    const finished = new Promise((done, fail) => child.once('error', fail).once('close', done));
    const timeout = new AbortController();
    try {
        const exit = await Promise.race([finished, delay(deadline, undefined, { signal: timeout.signal }).then(() => {
            child.kill();
            return finished;
        })]);
        return exit === 0;
    } finally { timeout.abort(); }
}

const jobs = {};
try {
    const soloReport = join(output, 'solo.json');
    jobs.solo = await run(resolve(player), [
        '-batchmode', '-force-d3d11', '-screen-fullscreen', '0', '-screen-width', '1280', '-screen-height', '720',
        '-logFile', join(output, 'solo.log'), '-contract-data', save, '-adventure-data', adventureSave,
        '-showcase-smoke', soloReport, '-showcase-capture', 'yes'
    ], 180000);
    if (jobs.solo) {
        const report = JSON.parse(await readFile(soloReport, 'utf8'));
        jobs.solo = report.passed && report.batchMode && report.cycles === 3 &&
            report.cancelledAndReplaced && report.retriedInitialization && report.returnedWithDamagedSave && report.enteredAdventureFromGamepad;
        if (jobs.solo) {
            const captures = ['1280x720', '1920x1080'].flatMap(
                resolution => ['lobby', 'loading', 'error'].map(state => `${state}-${resolution}.png`));
            captures.push('bbads-starter-layout-1280x720.png', 'bbads-venom-shop-1280x720.png');
            for (const capture of captures) {
                const png = await readFile(join(output, capture)).catch(() => Buffer.alloc(0));
                jobs.solo &&= png.length >= 24 && png.readUInt32BE(0) === 0x89504e47;
            }
        }
    }

    const pvpScript = fileURLToPath(new URL('./verify-pvp.mjs', import.meta.url));
    for (const scenario of ['showcase', 'showcase-forfeit']) {
        jobs[scenario] = await run(process.execPath,
            [pvpScript, resolve(server), resolve(player), join(output, scenario), 'tournament', scenario], 165000);
    }
} finally {
    await rm(save, { recursive: true, force: true });
    await rm(adventureSave, { recursive: true, force: true });
    await writeFile(join(output, 'report.json'), JSON.stringify(jobs, null, 2));
}
if (Object.values(jobs).some(passed => !passed)) process.exitCode = 1;
