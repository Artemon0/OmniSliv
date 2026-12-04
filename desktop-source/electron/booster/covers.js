// Обложки игр: вертикальная (cover, 600×900), широкая (hero, 460×215) и иконка из exe.
//   игры Steam      — картинки из кэша самого Steam (appcache\librarycache), иначе с CDN Steam;
//   остальные игры  — ищем игру в магазине Steam по названию и берём её картинки;
//   не нашлась      — иконка из exe игры.
// Скачанное лежит в userData\covers, окно получает картинки по адресам gbimg://…
const fs = require('fs');
const path = require('path');
const crypto = require('crypto');
const { execFile } = require('child_process');
const { pathToFileURL } = require('url');
const { app, net, protocol } = require('electron');
const { nameKey } = require('./games');

const SCHEME = 'gbimg';
const CDN = 'https://shared.cloudflare.steamstatic.com/store_item_assets/steam/apps';
const RETRY_MS = 3 * 24 * 3600 * 1000; // не нашли обложку — пробуем снова через 3 дня
const MAX_BYTES = 8 << 20;

let dir = null;
let steamRoot = null;
let index = {}; // id игры → { cover, hero, icon, appid, t }
let onChange = () => {};

const indexFile = () => path.join(dir, 'index.json');

// До app.whenReady: схема должна быть объявлена заранее.
function registerScheme() {
  protocol.registerSchemesAsPrivileged([{ scheme: SCHEME, privileges: { standard: true, secure: true } }]);
}

function steamFile(appid, name) {
  if (!steamRoot) return null;
  const cache = path.join(steamRoot, 'appcache', 'librarycache');
  const flat = path.join(cache, String(appid), `${name}.jpg`);
  if (fs.existsSync(flat)) return flat;
  const old = path.join(cache, `${appid}_${name}.jpg`); // старый формат кэша Steam
  if (fs.existsSync(old)) return old;
  // В новых версиях Steam картинка бывает во вложенной папке с хешем.
  try {
    for (const d of fs.readdirSync(path.join(cache, String(appid)), { withFileTypes: true })) {
      const f = d.isDirectory() && path.join(cache, String(appid), d.name, `${name}.jpg`);
      if (f && fs.existsSync(f)) return f;
    }
  } catch {}
  return null;
}

function init({ userData, onUpdate }) {
  dir = path.join(userData, 'covers');
  fs.mkdirSync(dir, { recursive: true });
  try { index = JSON.parse(fs.readFileSync(indexFile(), 'utf8')); } catch { index = {}; }
  onChange = onUpdate;
  // gbimg://cache/<файл> — скачанное; gbimg://steam/<appid>/<картинка> — из кэша Steam.
  protocol.handle(SCHEME, (req) => {
    const u = new URL(req.url);
    let file = null;
    if (u.host === 'cache') {
      const name = decodeURIComponent(u.pathname.slice(1));
      if (/^[\w-]+\.(jpg|png)$/.test(name)) file = path.join(dir, name);
    } else if (u.host === 'steam') {
      const m = u.pathname.match(/^\/(\d+)\/(library_600x900|header)\.jpg$/);
      if (m) file = steamFile(m[1], m[2]);
    }
    if (!file || !fs.existsSync(file)) return new Response('', { status: 404 });
    return net.fetch(pathToFileURL(file).toString());
  });
}

function setSteamRoot(root) {
  steamRoot = root;
}

function save() {
  try { fs.writeFileSync(indexFile(), JSON.stringify(index)); } catch {}
}

async function download(url, name) {
  const file = path.join(dir, name);
  if (fs.existsSync(file)) return `${SCHEME}://cache/${name}`;
  try {
    const r = await net.fetch(url, { signal: AbortSignal.timeout(10000) });
    if (!r.ok || !/^image\//.test(r.headers.get('content-type') || '')) return null;
    const buf = Buffer.from(await r.arrayBuffer());
    if (!buf.length || buf.length > MAX_BYTES) return null;
    fs.writeFileSync(file, buf);
    return `${SCHEME}://cache/${name}`;
  } catch {
    return null;
  }
}

async function getJson(url) {
  try {
    const r = await net.fetch(url, { signal: AbortSignal.timeout(10000) });
    return r.ok ? await r.json() : null;
  } catch {
    return null;
  }
}

// Игра в магазине Steam по названию: берём только точное совпадение (без «Edition», знаков и регистра).
async function findSteamApp(name) {
  const key = nameKey(name);
  if (key.length < 3) return null;
  // Поиск Steam строгий: «Imperial Edition» в конце или «and» вместо «&» — и он ничего не находит.
  const terms = new Set([
    name,
    name.replace(/\s+[-–:]\s+[^-–:]*\b(edition|goty|remastered|definitive|complete)\b.*$/i, ''),
    name.replace(/\band\b/gi, '&').replace(/\s+[-–]\s+/g, ' '),
  ]);
  for (const term of terms) {
    const j = await getJson(`https://store.steampowered.com/api/storesearch/?term=${encodeURIComponent(term)}&l=english&cc=US`);
    for (const item of (j && j.items) || []) {
      const k = nameKey(item.name);
      const [short, long] = k.length < key.length ? [k, key] : [key, k];
      if (k === key || (short.length >= 6 && long.startsWith(short) && short.length / long.length >= 0.8)) return item.id;
    }
  }
  return null;
}

// Картинка игры Steam: из кэша Steam, иначе с CDN. Чего нет на CDN, не спрашиваем снова 3 дня.
async function steamImage(a, appid, name, field) {
  const local = steamFile(appid, name);
  if (local) return `${SCHEME}://steam/${appid}/${name}.jpg`;
  const stamp = `${field}At`;
  if (Date.now() - (a[stamp] || 0) < RETRY_MS) return null;
  a[stamp] = Date.now();
  const file = `s${appid}_${field}.jpg`;
  let url = await download(`${CDN}/${appid}/${name}.jpg`, file);
  if (!url && field === 'hero') {
    // У новых игр картинки лежат по адресам с хешем — их знает только страница игры.
    const j = await getJson(`https://store.steampowered.com/api/appdetails?appids=${appid}&filters=basic`);
    const src = j && j[appid] && j[appid].success && j[appid].data.header_image;
    if (src && /^https:\/\/[\w.-]+\.(steamstatic|akamaihd)\.(com|net)\//.test(src)) url = await download(src, file);
  }
  return url;
}

// Значок exe без своей иконки: с ним сравниваем ответ Electron.
let genericIcon = null;
async function generic() {
  if (genericIcon) return genericIcon;
  const probe = path.join(dir, 'no-icon.exe');
  if (!fs.existsSync(probe)) fs.writeFileSync(probe, '');
  genericIcon = (await app.getFileIcon(probe, { size: 'large' })).toPNG();
  return genericIcon;
}

// Иконка через .NET: Electron у некоторых exe (большие портативные сборки, например AyuGram)
// отдаёт пустой значок программы, а ExtractAssociatedIcon читает ресурс самого файла.
function extractIcon(exe, out) {
  const ps = `Add-Type -AssemblyName System.Drawing; [System.Drawing.Icon]::ExtractAssociatedIcon($env:GB_ICON_EXE).ToBitmap().Save($env:GB_ICON_OUT)`;
  return new Promise((resolve) => {
    execFile('powershell', ['-NoProfile', '-NonInteractive', '-Command', ps], { windowsHide: true, env: { ...process.env, GB_ICON_EXE: exe, GB_ICON_OUT: out } },
      (err) => resolve(!err && fs.existsSync(out)));
  });
}

async function iconOf(exe) {
  if (!exe || !fs.existsSync(exe)) return null;
  const name = `i${crypto.createHash('sha1').update(exe.toLowerCase()).digest('hex').slice(0, 16)}.png`;
  const file = path.join(dir, name);
  if (!fs.existsSync(file)) {
    try {
      const img = await app.getFileIcon(exe, { size: 'large' });
      if (img.isEmpty()) return null;
      const png = img.toPNG();
      if (!png.equals(await generic()) || !(await extractIcon(exe, file))) fs.writeFileSync(file, png);
    } catch {
      return null;
    }
  }
  return `${SCHEME}://cache/${name}`;
}

// Подбирает картинки одной игры; true — что-то нашлось.
async function resolve(g) {
  const a = (index[g.id] ||= {});
  const before = JSON.stringify(a);
  if (g.steam) a.appid = g.steam;
  // Игру не из Steam ищем в магазине Steam по названию — раз в 3 дня, пока не найдём.
  // Приложения (Telegram и форки) в Steam не ищем — там найдётся что-то чужое.
  if (!a.appid && g.source !== 'apps' && Date.now() - (a.searchedAt || 0) > RETRY_MS) {
    a.searchedAt = Date.now();
    a.appid = await findSteamApp(g.name);
  }
  if (a.appid) {
    a.cover ||= await steamImage(a, a.appid, 'library_600x900', 'cover');
    a.hero ||= await steamImage(a, a.appid, 'header', 'hero');
  }
  if (!a.cover && !a.icon && g.iconExe) a.icon = await iconOf(g.iconExe);
  return JSON.stringify(a) !== before;
}

let queue = Promise.resolve();
// Подбираем картинки в фоне: сначала игры Steam (их картинки обычно уже лежат в кэше Steam),
// по 4 игры одновременно; окно обновляется раз в секунду, пока идёт загрузка.
function update(list) {
  queue = queue.then(async () => {
    const todo = list.filter((g) => !g.custom).sort((x, y) => !!y.steam - !!x.steam);
    let dirty = false;
    const flush = () => {
      if (!dirty) return;
      dirty = false;
      save();
      onChange();
    };
    const timer = setInterval(flush, 1000);
    await Promise.all(Array.from({ length: 4 }, async () => {
      while (todo.length) {
        const g = todo.shift();
        if (await resolve(g).catch(() => false)) dirty = true;
      }
    }));
    clearInterval(timer);
    flush();
  });
  return queue;
}

function get(id) {
  const a = index[id];
  return a ? { cover: a.cover || null, hero: a.hero || null, icon: a.icon || null } : null;
}

module.exports = { registerScheme, init, setSteamRoot, update, get, iconOf };
