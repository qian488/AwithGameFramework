import { spawn } from 'node:child_process';
import { mkdir, readFile, rm, writeFile } from 'node:fs/promises';
import { join, resolve } from 'node:path';
import { setTimeout as delay } from 'node:timers/promises';

const [player, directory] = process.argv.slice(2);
if (!player || !directory) throw new Error('Pass the ShowcaseHub Windows Player and a new evidence directory.');
const output = resolve(directory);
await mkdir(output);
const save = join(output, 'profile');
const report = { passed: false };

async function run(name, args) {
    const result = join(output, name + '.json');
    const child = spawn(resolve(player), ['-batchmode', ...args, '-logFile', join(output, name + '.log'),
        '-contract-data', save, '-raid-smoke', result], { windowsHide: true, stdio: 'ignore' });
    const finish = new Promise((done, fail) => child.once('close', done).once('error', fail));
    const timeout = new AbortController();
    let exit;
    try {
        exit = await Promise.race([finish, delay(150000, undefined, { signal: timeout.signal }).then(() => {
            child.kill();
            return finish;
        })]);
    } finally { timeout.abort(); }
    const proof = JSON.parse(await readFile(result, 'utf8'));
    if (exit !== 0 || !proof.passed) throw new Error(proof.error || name + ' returned ' + exit);
    return proof;
}

try {
    report.game = await run('coop', ['-force-d3d11', '-screen-fullscreen', '0', '-screen-width', '1280', '-screen-height', '720']);
    const trial = report.game;
    if (!trial.mixedDevices || !trial.twoGamepads || !trial.pauseIsolated || !trial.replacedDevice ||
        !trial.rescue || !trial.returnedToSolo || trial.bestTicks <= 0) throw new Error('The co-op smoke did not exercise every path.');
    for (const state of ['battle', 'device-wait', 'rescue', 'victory']) {
        for (const [width, height] of [[1280, 720], [1920, 1080]]) {
            const name = state + '-' + width + 'x' + height;
            const png = await readFile(join(output, name + '.png'));
            if (png.length < 24 || png.readUInt32BE(0) !== 0x89504e47 || png.readUInt32BE(16) !== width ||
                png.readUInt32BE(20) !== height) throw new Error('Invalid screenshot ' + name);
        }
    }
    report.restart = await run('restart', ['-nographics', '-raid-best', String(trial.bestTicks)]);
    report.passed = report.restart.bestTicks === trial.bestTicks;
} catch (error) {
    report.error = error.message;
} finally {
    await rm(save, { recursive: true, force: true });
    await writeFile(join(output, 'report.json'), JSON.stringify(report, null, 2));
}
console.log((report.passed ? 'RAIN_PASS_COOP_PASSED ' : 'RAIN_PASS_COOP_FAILED ') + output);
if (!report.passed) process.exitCode = 1;
