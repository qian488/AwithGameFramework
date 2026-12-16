import { spawn } from 'node:child_process';
import { writeFile } from 'node:fs/promises';
import { createServer } from 'node:net';
import { join, resolve } from 'node:path';

export async function allocateLoopbackPort() {
    const probe = createServer();
    await new Promise((ready, fail) => probe.once('error', fail).listen(0, '127.0.0.1', ready));
    const { port } = probe.address();
    await new Promise(ready => probe.close(ready));
    return port;
}

export async function startLocalDotNetServer(serverAssembly, outputDirectory, configPayload, runForSeconds = 30) {
    const configPath = join(outputDirectory, 'server.json');
    await writeFile(configPath, JSON.stringify(configPayload));
    const logs = [];
    const child = spawn('dotnet', [resolve(serverAssembly), '--config', configPath, '--run-for-seconds', String(runForSeconds)], {
        windowsHide: true,
    });
    const stopped = new Promise(resolveStopped =>
        child.once('error', () => resolveStopped(-1)).once('close', resolveStopped));
    child.stdout.on('data', data => logs.push(data.toString()));
    child.stderr.on('data', data => logs.push(data.toString()));
    return { child, configPath, logs, stopped };
}

export function buildAwrtFrame(kind, payload = Buffer.alloc(0), heartbeat = 0) {
    const data = Buffer.alloc(26);
    data.write('AWRT', 0);
    data[4] = 1;
    data[5] = kind;
    data.writeBigInt64LE(BigInt(heartbeat), 14);
    data.writeInt32LE(payload.length, 22);
    return Buffer.concat([data, payload]);
}
