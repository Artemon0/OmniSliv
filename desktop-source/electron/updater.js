const fs = require('node:fs');
const path = require('node:path');
const { createHash } = require('node:crypto');
const { pipeline } = require('node:stream/promises');
const { spawn } = require('node:child_process');

const repo = 'Artemon0/OmniSliv';
const latest = 'https://api.github.com/repos/' + repo + '/releases/latest';

function parseTag(tag) {
  const match = /^v(\d+\.\d+\.\d+)(?:-fix(\d+))?$/.exec(tag);
  if (!match) return null;
  const parts = [...match[1].split('.'), match[2] || '0'].map(Number);
  return parts.every(Number.isSafeInteger) ? { version: match[1], parts } : null;
}

function selectUpdate(release, current, windows) {
  if (release.draft || release.prerelease) return;
  const next = parseTag(release.tag_name);
  const local = parseTag(current);
  if (!next || !local) return;
  const index = next.parts.findIndex((n, i) => n !== local.parts[i]);
  if (index < 0 || next.parts[index] < local.parts[index]) return;

  const name = windows ? 'OmniSliv-Setup-' + next.version + '-Offline.exe'
    : 'OmniSliv-' + next.version + '-linux-x64.AppImage';
  const asset = release.assets.find(a => a.name === name);
  if (!asset || !/^sha256:[a-f0-9]{64}$/.test(asset.digest) ||
      !Number.isSafeInteger(asset.size) || asset.size <= 0 || asset.size > 2 ** 30) {
    throw new Error('Нет проверяемого файла ' + name);
  }
  return {
    tag: release.tag_name, size: asset.size, digest: asset.digest,
    url: 'https://github.com/' + repo + '/releases/download/' + release.tag_name + '/' + name,
  };
}

function verified(file, update) {
  if (!fs.existsSync(file)) return false;
  const stat = fs.lstatSync(file);
  if (!stat.isFile() || stat.size !== update.size) return false;
  const hash = createHash('sha256');
  const buffer = Buffer.allocUnsafe(1024 * 1024);
  const fd = fs.openSync(file, 'r');
  try {
    let n;
    while ((n = fs.readSync(fd, buffer)) > 0) hash.update(buffer.subarray(0, n));
    return 'sha256:' + hash.digest('hex') === update.digest;
  } finally {
    fs.closeSync(fd);
  }
}

async function download(update, file, request) {
  await fs.promises.mkdir(path.dirname(file), { recursive: true, mode: 0o700 });
  if (verified(file, update)) return;
  const temp = file + '.part';
  await fs.promises.rm(temp, { force: true });
  try {
    const res = await request(update.url, { signal: AbortSignal.timeout(15 * 60_000) });
    if (!res.ok) throw new Error('GitHub HTTP ' + res.status);
    await pipeline(res.body, async function* (chunks) {
      let total = 0;
      const hash = createHash('sha256');
      for await (const chunk of chunks) {
        total += chunk.length;
        if (total > update.size) throw new Error('Превышен размер обновления');
        hash.update(chunk);
        yield chunk;
      }
      if (total !== update.size || 'sha256:' + hash.digest('hex') !== update.digest) {
        throw new Error('Неверный размер или SHA-256 обновления');
      }
    }, fs.createWriteStream(temp, { flags: 'wx', mode: 0o755 }));
    await fs.promises.rename(temp, file);
  } finally {
    await fs.promises.rm(temp, { force: true });
  }
}

function installerArgs(dir) {
  const root = path.dirname(dir);
  const installed = path.basename(dir) === 'OmniSliv-win32-x64' &&
    fs.existsSync(path.join(root, 'unins000.dat'));
  const args = ['/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/NOCLOSEAPPLICATIONS',
    '/WaitPID=' + process.pid, '/DIR=' + (installed ? root : dir)];
  if (!installed) args.push('/PortableUpdate=1');
  return args;
}

function createUpdater({ current, cache, exe, appImage, request = fetch, launch = spawn }) {
  const windows = !!exe;
  const file = windows ? path.join(cache, 'update.exe') : appImage + '.update';
  let state = { status: 'idle' };
  let pending, running;

  async function run() {
    state = { status: 'checking' };
    const response = await request(latest, { signal: AbortSignal.timeout(15000),
      headers: { 'User-Agent': 'OmniSliv/' + current } });
    if (!response.ok) throw new Error('GitHub HTTP ' + response.status);
    const update = selectUpdate(await response.json(), current, windows);
    if (!update) {
      await fs.promises.rm(file, { force: true });
      await fs.promises.rm(file + '.part', { force: true });
      return { status: 'current' };
    }
    state = { status: 'downloading', version: update.tag };
    await download(update, file, request);
    pending = update;
    return { status: 'ready', version: update.tag };
  }

  function check() {
    if (pending) return Promise.resolve(state);
    running ??= run().catch(error => {
      console.warn('OmniSliv update:', error.message);
      return { status: 'error' };
    }).then(result => (state = result)).finally(() => { running = null; });
    return running;
  }

  function install() {
    if (!pending) return;
    try {
      if (!verified(file, pending)) throw new Error('Файл обновления изменён');
      if (windows) {
        const child = launch(file, installerArgs(path.dirname(exe)), {
          cwd: cache, detached: true, stdio: 'ignore', windowsHide: true,
        });
        child.on('error', e => console.warn('OmniSliv setup:', e.message));
        child.unref();
      } else {
        fs.renameSync(file, appImage);
      }
      pending = null;
    } catch (error) {
      console.warn('OmniSliv update:', error.message);
    }
  }

  return { check, install, state: () => state };
}

module.exports = { createUpdater, selectUpdate, installerArgs };
