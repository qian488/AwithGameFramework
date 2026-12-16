import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { once } from 'node:events';
import { mkdir, readFile, realpath, writeFile } from 'node:fs/promises';
import { join, resolve } from 'node:path';

const [playerArgument, outputArgument] = process.argv.slice(2);
if (!playerArgument || !outputArgument) throw new Error('Pass the Windows Player executable and a new evidence directory.');
const player = await realpath(playerArgument);
const output = resolve(outputArgument);
await mkdir(output);
const data = join(output, 'profile');
const report = { passed: false, player };
try {
    report.open = await run('open');
    assert.equal(report.open.openedRound, 1);
    assert.equal(report.open.checkpointRound, 2);
    report.resume = await run('resume');
    assert.equal(report.resume.openedRound, 2);
    assert.ok(report.resume.blessing);
    assert.equal(report.resume.practiceRound, 1);
    report.passed = true;
} catch (error) {
    report.error = error.stack ?? error.message;
    process.exitCode = 1;
} finally {
    await writeFile(join(output, 'report.json'), JSON.stringify(report, null, 2) + '\n');
}
console.log((report.passed ? 'M098_WINDOWS_PASSED ' : 'M098_WINDOWS_FAILED ') + join(output, 'report.json'));

async function run(phase) {
    const phaseReport = join(output, phase + '-player.json');
    const child = spawn(player, ['-batchmode', '-nographics', '-logFile', join(output, phase + '.log'),
        '-m098-smoke', phaseReport, '-m098-smoke-phase', phase, '-trunk-duel-tutorial-data', data], { windowsHide: true });
    const timeout = setTimeout(() => child.kill(), 90000);
    try {
        const [code] = await once(child, 'exit');
        const result = JSON.parse(await readFile(phaseReport, 'utf8'));
        assert.equal(code, 0, result.error);
        assert.equal(result.passed, true, result.error);
        return result;
    } finally {
        clearTimeout(timeout);
    }
}
