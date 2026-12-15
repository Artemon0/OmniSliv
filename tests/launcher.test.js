const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const { entry, launcher } = require('../desktop-source/electron/linux-launcher');

test('desktop Exec preserves spaces and percent signs and rejects new lines', () => {
  const exe = path.resolve('Папка 100%', 'OmniSliv.AppImage');
  const text = entry(exe, true);
  assert.ok(text.includes('100%%'));
  assert.match(text, /Exec=".*OmniSliv\.AppImage" --hidden\n/);
  assert.throws(() => entry(exe + '\nName=bad'));
  assert.throws(() => entry('relative'));
});

test('menu, desktop and autostart entries are independent', t => {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'omnisliv-xdg-'));
  const env = { ...process.env };
  t.after(() => {
    process.env = env;
    fs.rmSync(dir, { recursive: true, force: true });
  });
  process.env.XDG_CONFIG_HOME = path.join(dir, 'config');
  process.env.XDG_DATA_HOME = path.join(dir, 'data');
  const opts = { exe: path.join(dir, 'Demo.AppImage'), icon: __filename };
  const menu = launcher(opts).path;
  const desk = launcher({ ...opts, desktop: path.join(dir, 'Desktop') }).path;
  const auto = launcher({ ...opts, autostart: true }).path;
  assert.ok(fs.readFileSync(auto, 'utf8').includes('--hidden'));
  assert.ok(!fs.readFileSync(menu, 'utf8').includes('--hidden'));
  if (process.platform === 'linux') assert.ok(fs.statSync(desk).mode & 0o100);
  launcher({ ...opts, autostart: false });
  assert.ok(!fs.existsSync(auto) && fs.existsSync(desk) && fs.existsSync(menu));
  fs.writeFileSync(menu, '[Desktop Entry]\nName=Custom\n');
  assert.throws(() => launcher(opts));
});
