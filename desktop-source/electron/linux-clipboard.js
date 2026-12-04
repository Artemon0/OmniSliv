// Буфер обмена в Linux: Electron читает и пишет его и в X11, и в Wayland (без xclip / wl-clipboard).
// Раз в секунду сравниваем содержимое с прошлым и отдаём новое бэкенду (/api/clipboard/ingest) — историю,
// поиск и телефонный буфер ведёт тот же код, что и в Windows. Обратно бэкенд присылает событие clipboard.write.
const { clipboard, nativeImage } = require('electron');
const crypto = require('crypto');
const { fileURLToPath, pathToFileURL } = require('url');

const MAX_TEXT = 1_000_001;
let timer = null;
let lastSig = null;
let lastPing = 0;

const sha = (buf) => crypto.createHash('sha1').update(buf).digest('hex');

// Файлы: text/uri-list (KDE, большинство программ) или x-special/gnome-copied-files (Nautilus, Nemo)
function readFiles(formats) {
  let raw = '';
  if (formats.includes('x-special/gnome-copied-files')) raw = clipboard.readBuffer('x-special/gnome-copied-files').toString('utf8');
  else if (formats.includes('text/uri-list')) raw = clipboard.read('text/uri-list');
  const files = raw.split(/\r?\n/).map((l) => l.trim()).filter((l) => l.startsWith('file://')).map((u) => {
    try { return fileURLToPath(u); } catch { return null; }
  }).filter(Boolean);
  return files.length ? files : null;
}

function snapshot() {
  const formats = clipboard.availableFormats();
  const files = readFiles(formats);
  if (files) return { sig: 'f:' + sha(files.join('\n')), body: { kind: 'files', files } };
  if (formats.some((f) => f.startsWith('text/'))) {
    const text = clipboard.readText();
    if (text) return { sig: 't:' + sha(text), body: { kind: 'text', text: text.slice(0, MAX_TEXT) } };
  }
  if (formats.some((f) => f.startsWith('image/'))) {
    const img = clipboard.readImage();
    if (!img.isEmpty()) {
      const sig = 'i:' + sha(img.toBitmap());
      return { sig, lazy: () => ({ kind: 'image', png: img.toPNG().toString('base64') }) };
    }
  }
  return null;
}

function start(backend) {
  if (process.platform === 'win32' || timer) return;
  timer = setInterval(async () => {
    let snap;
    try { snap = snapshot(); } catch { return; }
    const now = Date.now();
    if (!snap || snap.sig === lastSig) {
      // бэкенду раз в 10 с — «слежение работает» (без этого модуль показывает «не слушаем»)
      if (now - lastPing > 10000) { lastPing = now; backend.request('/api/clipboard/ingest', { method: 'POST', body: { kind: 'ping' } }).catch(() => {}); }
      return;
    }
    const first = lastSig === null;
    lastSig = snap.sig;
    if (first) return; // то, что лежало в буфере до запуска, в историю не пишем (как и в Windows)
    lastPing = now;
    backend.request('/api/clipboard/ingest', { method: 'POST', body: snap.body || snap.lazy() }).catch(() => {});
  }, 1000);
}

// Событие бэкенда clipboard.write: { text } | { files } | { png: base64 }
function write(data) {
  if (!data) return;
  if (typeof data.text === 'string') clipboard.writeText(data.text);
  else if (Array.isArray(data.files)) {
    // Electron пишет за раз один нестандартный формат: text/uri-list понимают Nautilus, Dolphin, Thunar и браузеры
    const uris = data.files.map((f) => pathToFileURL(f).href);
    clipboard.writeBuffer('text/uri-list', Buffer.from(uris.join('\r\n') + '\r\n'));
  } else if (typeof data.png === 'string') clipboard.writeImage(nativeImage.createFromBuffer(Buffer.from(data.png, 'base64')));
}

module.exports = { start, write };
