const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const { createHash } = require('node:crypto');
const { createUpdater, selectUpdate, installerArgs } = require('../desktop-source/electron/updater');

const data = 'payload';
const asset = {
  size: data.length,
  digest: 'sha256:' + createHash('sha256').update(data).digest('hex'),
};
const release = {
  tag_name: 'v0.2.17-fix10',
  assets: ['OmniSliv-Setup-0.2.17-Offline.exe', 'OmniSliv-0.2.17-linux-x64.AppImage']
    .map(name => ({ ...asset, name })),
};

function fixture(t, body = data) {
  const cache = fs.mkdtempSync(path.join(os.tmpdir(), 'omnisliv-update-'));
  t.after(() => fs.rmSync(cache, { recursive: true, force: true }));
  const requests = [], launches = [];
  const options = {
    current: 'v0.2.17-fix9', cache, exe: path.join(cache, 'OmniSliv.exe'),
    request: async url => {
      requests.push(url);
      return url.endsWith('/latest') ? Response.json(release) : new Response(body);
    },
    launch: (...args) => {
      launches.push(args);
      return { on() {}, unref() {} };
    },
  };
  return { options, requests, launches, cache };
}

test('accept stable releases and compare fix numbers numerically', () => {
  for (const current of ['v0.2.17-fix10', 'v0.2.17-fix11', 'v0.3.0', 'v0.10.0'])
    assert.equal(selectUpdate(release, current, true), undefined);
  for (const patch of [{ draft: true }, { prerelease: true }, { tag_name: 'v0.3.0-beta' }])
    assert.equal(selectUpdate({ ...release, ...patch }, 'v0.2.16', true), undefined);
  assert.throws(() => selectUpdate({ ...release, assets: [] }, 'v0.2.16', true));
  assert.throws(() => selectUpdate({ ...release, assets: [{ ...release.assets[0], digest: null }] }, 'v0.2.16', true));
});

test('one download, cached across restart, installer only on exit', async t => {
  const { options, requests, launches, cache } = fixture(t);
  const u = createUpdater(options);
  await Promise.all([u.check(), u.check()]);
  assert.equal(u.state().status, 'ready');
  assert.equal(requests.length, 2);
  assert.equal(requests[1], 'https://github.com/Artemon0/OmniSliv/releases/download/v0.2.17-fix10/OmniSliv-Setup-0.2.17-Offline.exe');
  const restarted = createUpdater(options);
  await restarted.check();
  assert.equal(requests.length, 3);
  assert.equal(launches.length, 0);
  restarted.install();
  assert.equal(launches.length, 1);
  assert.ok(launches[0][1].includes('/PortableUpdate=1'));
  fs.writeFileSync(path.join(cache, 'unins000.dat'), '');
  const args = installerArgs(path.join(cache, 'OmniSliv-win32-x64'));
  assert.ok(args.includes('/DIR=' + cache));
  assert.ok(!args.includes('/PortableUpdate=1'));
});

test('reject corruption during download and after verification', async t => {
  const { options, launches, cache } = fixture(t, 'damaged');
  const u = createUpdater(options);
  assert.equal((await u.check()).status, 'error');
  assert.deepEqual(fs.readdirSync(cache), []);
  u.install();
  assert.equal(launches.length, 0);
  const good = fixture(t);
  const ready = createUpdater(good.options);
  await ready.check();
  fs.writeFileSync(path.join(good.cache, 'update.exe'), 'damaged');
  ready.install();
  assert.equal(good.launches.length, 0);
});

test('replace AppImage on exit', async t => {
  const { options, cache } = fixture(t);
  const appImage = path.join(cache, 'OmniSliv.AppImage');
  fs.writeFileSync(appImage, 'old');
  const u = createUpdater({ ...options, exe: null, appImage });
  await u.check();
  assert.equal(fs.readFileSync(appImage, 'utf8'), 'old');
  u.install();
  assert.equal(fs.readFileSync(appImage, 'utf8'), data);
});
