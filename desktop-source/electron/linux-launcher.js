const fs = require('node:fs');
const path = require('node:path');
const os = require('node:os');
const { randomUUID } = require('node:crypto');

function xdg(key, fallback) {
  const value = process.env[key];
  return value && path.isAbsolute(value) ? value : path.join(os.homedir(), fallback);
}

function entry(exe, hidden = false) {
  if (!path.isAbsolute(exe) || /[\r\n]/.test(exe)) throw new Error('Недопустимый путь к OmniSliv');
  // Exec has a quoting layer inside the desktop entry string escaping.
  const quoted = exe.replace(/(["\\$\x60])/g, '\\$1').replaceAll('\\', '\\\\').replaceAll('%', '%%');
  return ['[Desktop Entry]', 'Type=Application', 'Name=OmniSliv',
    'Exec="' + quoted + '"' + (hidden ? ' --hidden' : ''), 'Icon=omnisliv',
    'Terminal=false', 'Categories=Utility;', 'X-OmniSliv-Managed=true', ''].join('\n');
}

function write(file, data, mode) {
  fs.mkdirSync(path.dirname(file), { recursive: true });
  const temp = file + '.' + randomUUID();
  try {
    fs.writeFileSync(temp, data, { flag: 'wx', mode });
    fs.renameSync(temp, file);
  } finally {
    fs.rmSync(temp, { force: true });
  }
}

function launcher({ desktop, icon, autostart, exe = process.env.APPIMAGE || process.execPath }) {
  const startup = autostart !== undefined;
  const data = xdg('XDG_DATA_HOME', '.local/share');
  const dir = startup ? path.join(xdg('XDG_CONFIG_HOME', '.config'), 'autostart')
    : desktop || path.join(data, 'applications');
  const file = path.join(dir, 'omnisliv.desktop');
  const content = entry(exe, startup);
  const old = fs.existsSync(file) ? fs.readFileSync(file, 'utf8') : '';
  if (old && !old.includes('\nX-OmniSliv-Managed=true\n')) {
    throw new Error('Уже существует сторонний ярлык ' + file);
  }
  if (autostart !== false && old !== content) {
    write(path.join(data, 'icons/hicolor/512x512/apps/omnisliv.png'), fs.readFileSync(icon), 0o644);
    write(file, content, desktop ? 0o755 : 0o644);
  }
  if (startup) {
    if (!autostart && old) fs.unlinkSync(file);
    const legacy = path.join(dir, 'omnidesk.desktop');
    if (fs.existsSync(legacy) && fs.readFileSync(legacy, 'utf8').includes('\nName=OmniSliv\nExec=')) {
      fs.unlinkSync(legacy);
    }
  }
  return { path: file, placed: false };
}

module.exports = { launcher, entry };
