import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { randomUUID } from 'node:crypto';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { createInterface } from 'node:readline';

const [runtime, service] = process.argv.slice(2);
if (!runtime || !service) throw new Error('Usage: node verify-fork-service.mjs <node-or-electron> <service-directory>');
const root = fs.mkdtempSync(path.join(os.tmpdir(), 'openchamber-service-check-'));
const env = Object.fromEntries(Object.entries(process.env).filter(([k]) =>
  /^(path|systemroot|windir|comspec|pathext|systemdrive|number_of_processors|processor_architecture)$/i.test(k)));
const password = randomUUID();
Object.assign(env, {
  HOME: root, USERPROFILE: root, APPDATA: root, LOCALAPPDATA: root, TEMP: root, TMP: root, OPENCODE_TEST_HOME: root,
  ELECTRON_RUN_AS_NODE: '1', OPENCODE_PASSWORD: password, OPENCODE_DISABLE_MODELS_FETCH: '1',
  OPENCODE_DISABLE_PROJECT_CONFIG: '1', OPENCODE_DISABLE_CLAUDE_CODE: '1',
});
for (const k of ['DATA', 'CONFIG', 'CACHE', 'STATE']) env[`XDG_${k}_HOME`] = path.join(root, k.toLowerCase());
const child = spawn(path.resolve(runtime), [path.resolve(service, 'serve.mjs'), 'serve', '--stdio', '--hostname', '127.0.0.1', '--port', '0'], {
  cwd: root, env, windowsHide: true, stdio: ['pipe', 'pipe', 'ignore'],
});
const exited = new Promise((resolve, reject) => { child.once('error', reject); child.once('close', resolve); });
const timeout = setTimeout(() => child.kill(), 45_000);
const ready = async () => {
  for await (const line of createInterface({ input: child.stdout })) {
    if (!line.startsWith('{"url":')) continue;
    const { url } = JSON.parse(line);
    assert.equal(new URL(url).hostname, '127.0.0.1');
    const get = (route) => fetch(new URL(route, url), {
      headers: { Authorization: `Basic ${Buffer.from('opencode:' + password).toString('base64')}` },
      signal: AbortSignal.timeout(5000),
    });
    const info = await get('/api/info');
    assert.equal(info.status, 200);
    assert.equal((await info.json()).distribution, 'openchamber');
    const response = await get('/api/session/active');
    assert.equal(response.status, 200);
    assert.deepEqual(await response.json(), { data: {} });
    assert.ok(fs.existsSync(path.join(root, 'data/opencode/opencode-dev.db')), 'Expected the fork dev database');
    return;
  }
  throw new Error('The fork service did not report readiness');
};
try {
  await Promise.race([ready(), exited.then(code => { throw new Error(`Service exited before readiness: ${code}`); })]);
  child.stdin.end();
  assert.equal(await exited, 0, 'The service must exit successfully on stdin EOF');
  console.log('Verified fork identity, empty active sessions, dev database and stdio shutdown.');
} finally {
  child.stdin.end();
  try { await exited; } finally {
    clearTimeout(timeout);
    await fs.promises.rm(root, { recursive: true, force: true, maxRetries: 5, retryDelay: 150 });
  }
}
