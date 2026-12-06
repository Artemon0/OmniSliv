// Game Booster внутри OmniDesk: игры идут через собственный сервер (sing-box: Hysteria2 / Reality),
// защита от потерь (FEC), настоящий пинг до игровых серверов, друзья, статистика.
// Это движок отдельного Game Booster, перенесённый в главный процесс OmniDesk: окно заменил модуль
// renderer/js/modules/booster.js, IPC — каналы gb:*, события — канал gb:event.
const { app, ipcMain, dialog, shell, clipboard, BrowserWindow } = require('electron');
const { isPackaged: IS_PACKAGED } = require('../packaged');
const { execFile } = require('child_process');
const { Worker } = require('node:worker_threads');
const crypto = require('crypto');
const fs = require('fs');
const net = require('net');
const path = require('path');

const catalog = require('./games-catalog');
const games = require('./games');
const covers = require('./covers');
const store = require('./settings');
const { parseProfile } = require('./profile');
const { Core, tcpPing, PROXIED } = require('./core');
const service = require('./service-client');
const stats = require('./stats');
const serverApi = require('./server-api');
const { FecClient, FecSocks } = require('./fec');
const { LogFile } = require('./logfile');

const DISCORD_EXE = ['Discord.exe', 'DiscordPTB.exe', 'DiscordCanary.exe'];
const STANDALONE_EXE = 'game booster.exe';
const LEGACY_DIR = path.join(process.env.APPDATA || '', 'game-booster');
const INSTALLED_CORE = path.join(process.env.ProgramFiles || 'C:\\Program Files', 'Game Booster', 'resources', 'core');

let host = null; // { send, notify, onTray, backend, quit }
let dir = null; // <userData>/booster
let core = null;
let logFile = null;
let started = false;

let settings = null;
let profile = null;
let profileText = null; // ключ gb1:… как есть — его получает служба
let isAdmin = false;
let serviceOk = false; // служба Game Booster отвечает
let standalone = false; // запущен отдельный Game Booster: ядро и служба заняты им
let installed = {}; // id → { source } — игры, которые есть на этом компьютере
let running = [];
let gamesReady = false; // первый поиск игр закончился
let scanned = []; // найденные игры (Steam, Epic, GOG… и без лаунчера), сведённые с каталогом
let autoStarted = false; // подключились сами (игра запустилась или её запустили из бустера)
// Отключаемся после игры, только если видели её запущенной: игра из лаунчера стартует
// не сразу, а у незнакомых игр Steam мы можем не узнать процесс — тогда просто не отключаемся.
let sawBoostedRunning = false;
let suppressAuto = new Set(); // игры, для которых пользователь сам нажал «Отключить»
let pcBoosted = false; // мы включили «Оптимизацию ПК» и вернём её, когда игра закончится
// Служебное подключение: ядро поднято только ради API сервера (друзья, проверка).
// Трафик игр через него не идёт, а модуль показывает «Не подключено».
let tempCore = false;
let tempTimer = null;
let serverInfo = null; // /v1/info: нагрузка, порт защиты от потерь
let timeOffset = 0; // секунды: часы сервера минус наши
let fecRt = null; // { client, socks, misses } — работающая защита от потерь
let fecInfo = { active: false, rtt: null, error: null };
let fecFailed = false; // канал защиты пропал во время игры: до следующего подключения без неё
let fecRetried = false;
let gamePing = {}; // id игры → { ms, tunnel, server, direct, fec, at }
let pingSamples = []; // пинг до сервера напрямую (TCP), последние 30; null — нет ответа
let connBytes = new Map(); // id соединения → байт (чтобы считать трафик игр)
let gameBytes = {}; // id игры → байт с прошлого тика статистики
let lastTick = 0;
let lastRescued = 0;
let steamPlayed = {}; // appid → время последнего запуска из Steam
let diagRunning = false;
let imported = null; // { at, key } — что перенесли из отдельного Game Booster
let lastLogged = {}; // что из состояния уже записано в файл журнала
const timers = [];

function coreDir() {
  const own = IS_PACKAGED ? path.join(process.resourcesPath, 'booster-core') : path.join(__dirname, '..', '..', 'vendor', 'booster-core');
  if (fs.existsSync(path.join(own, 'booster-core.exe'))) return own;
  return fs.existsSync(path.join(INSTALLED_CORE, 'booster-core.exe')) ? INSTALLED_CORE : own;
}

function loadProfile() {
  const raw = store.openProfile(settings.profile);
  try {
    profile = raw ? parseProfile(raw) : null;
    profileText = profile ? raw.trim() : null;
  } catch {
    profile = null;
    profileText = null;
  }
}

// Найденные игры + игры каталога, которых не нашли (чтобы узнать их по запущенному процессу) + свои игры.
function allGames() {
  const ids = new Set(scanned.map((g) => g.id));
  return [...scanned, ...catalog.filter((c) => !ids.has(c.id)), ...settings.customGames];
}

function rebuildInstalled() {
  installed = {};
  for (const g of scanned) installed[g.id] = { source: g.source };
  for (const g of settings.customGames) if (fs.existsSync(g.path)) installed[g.id] = { source: 'custom' };
  // Запущена — значит стоит, даже если мы не нашли, откуда (портативная копия и т. п.).
  for (const id of running) if (!installed[id]) installed[id] = { source: 'running' };
}

// IP сервера в интерфейсе не показываем нигде: ни в журнале, ни в ошибках.
function mask(text) {
  if (text == null || !profile) return text;
  return String(text).split(profile.host).join('[сервер]');
}
function maskStatus(s) {
  const v = { ...s, error: mask(s.error), warning: mask(s.warning), details: mask(s.details) };
  if (!tempCore) return v;
  return { state: 'idle', mode: v.mode, error: null, warning: null, outbound: null, details: null };
}

// Где игра лежит на диске: папка игры или её exe.
function locationOf(g) {
  if (g.custom) return fs.existsSync(g.path) ? { file: g.path } : null;
  if (g.dir && fs.existsSync(g.dir)) return { dir: g.dir };
  const exe = (g.launch && g.launch.type === 'exe' && g.launch.exe) || g.iconExe;
  return exe && fs.existsSync(exe) ? { file: exe } : null;
}

// Что игре нужно в интерфейсе: без путей и параметров запуска.
function viewGame(g) {
  return {
    id: g.id,
    name: g.name,
    dev: g.dev || '',
    genre: g.genre,
    source: installed[g.id].source,
    online: !!g.online || !!g.custom,
    custom: !!g.custom,
    art: g.custom ? { icon: g.icon || null } : covers.get(g.id),
    hasLocation: !!locationOf(g),
    last: stats.lastPlayed(g.id, g.steam ? steamPlayed[g.steam] : 0),
  };
}

const adminToken = () => (profile && profile.admin) || store.openProfile(settings.adminToken);

// Что пускать через сервер: имена exe и папки игр (у незнакомых игр Steam — только папка).
function boostRoutes() {
  const ids = new Set(settings.boost);
  const list = allGames().filter((g) => ids.has(g.id));
  // У игры из каталога — точные имена процессов; у остальных — папка, а если папку пускать
  // нельзя (общая, вроде «Загрузок»), — exe, найденные в ней.
  const processes = list.flatMap((g) => (g.exe && g.exe.length ? g.exe : g.dir ? [] : g.detectExe || []));
  if (settings.discord) processes.push(...DISCORD_EXE);
  const processDirs = list.filter((g) => g.dir).map((g) => g.dir);
  return { processes, processDirs };
}

function publicState() {
  return {
    mode: settings.mode,
    protocol: settings.protocol,
    boost: settings.boost,
    hidden: settings.hidden,
    pinned: settings.pinned,
    discord: settings.discord,
    autoConnect: settings.autoConnect,
    optimizePc: settings.optimizePc,
    profile: profile ? { name: profile.name } : null,
    status: maskStatus(core.status),
    isAdmin,
    service: serviceOk,
    standalone,
    imported,
    core: { available: serviceOk || core.available(), version: core.version(), dir: path.dirname(core.exe) },
    games: allGames().filter((g) => installed[g.id]).map(viewGame),
    gamesReady,
    running,
    fec: settings.fec,
    fecInfo,
    sort: settings.sort,
    wizardDone: settings.wizardDone,
    isOwner: !!adminToken(),
    server: serverInfo ? { load: serverInfo.load, online: serverInfo.online } : null,
    gamePing,
  };
}

function send(type, data) {
  host.send(type, data);
}

function persist() {
  store.save(settings);
  send('state', publicState());
  host.onTray();
}

async function connect() {
  if (standalone) {
    core.setStatus({ state: 'error', error: 'Запущен отдельный Game Booster: закройте его, чтобы подключаться из OmniDesk.' });
    return;
  }
  if (!profile) {
    core.setStatus({ state: 'error', error: 'Сначала добавьте ключ сервера.' });
    return;
  }
  const { processes, processDirs } = boostRoutes();
  if (settings.mode === 'games' && !processes.length && !processDirs.length) {
    core.setStatus({ state: 'error', error: 'Выберите хотя бы одну игру для ускорения.' });
    return;
  }
  tempCore = false;
  clearTimeout(tempTimer);
  fecRetried = false;
  let fec = null;
  if (settings.fec && !fecFailed) fec = await startFec();
  else stopFec();
  await core.start({ profileText, mode: settings.mode, protocol: settings.protocol, prefer: settings.lastOutbound, processes, processDirs, fec });
  if (core.status.state === 'connected') afterConnect();
  else stopFec();
}

async function disconnect() {
  autoStarted = false;
  running.forEach((id) => suppressAuto.add(id));
  await stopAll();
}

async function stopAll() {
  tempCore = false;
  clearTimeout(tempTimer);
  stopFec();
  await core.stop();
  await restorePc();
}

// --- «Оптимизация ПК» из OmniDesk (C# бэкенд): план питания, фоновые программы, память ---

async function optimizePc() {
  if (!settings.optimizePc || pcBoosted) return;
  try {
    await host.backend.request('/api/booster/boost', { method: 'POST', body: {} });
    pcBoosted = true;
  } catch (e) {
    core.log(`--- оптимизация ПК не включилась: ${e.message}`);
  }
}

async function restorePc() {
  if (!pcBoosted) return;
  pcBoosted = false;
  await host.backend.request('/api/booster/restore', { method: 'POST', body: {} }).catch(() => {});
}

// --- защита от потерь ------------------------------------------------------

const fecClient = (port) => new FecClient({ host: profile.host, port, password: profile.hy2.password });

// Отвечает ли сервер по каналу защиты: время ответа или null.
async function fecProbe(port) {
  const c = fecClient(port);
  c.on('error', () => {});
  try {
    await c.start();
    c.timeOffset = timeOffset;
    return (await c.ping(1200)) ?? (await c.ping(1200));
  } catch {
    return null;
  } finally {
    c.close();
  }
}

async function startFec() {
  stopFec();
  const client = fecClient(settings.fecPort || 4443);
  client.on('error', () => {});
  try {
    await client.start();
  } catch {
    fecInfo = { active: false, rtt: null, error: 'Не удалось открыть UDP-сокет для защиты от потерь' };
    return null;
  }
  client.timeOffset = timeOffset;
  const rtt = (await client.ping(1500)) ?? (await client.ping(1500));
  if (rtt == null) {
    client.close();
    fecInfo = { active: false, rtt: null, error: 'Сервер не ответил по каналу защиты от потерь. Обновите сервер (install.sh) и проверьте, что UDP-порт открыт.' };
    return null;
  }
  const socks = new FecSocks(client);
  await socks.start();
  fecRt = { client, socks, misses: 0 };
  lastRescued = 0;
  fecInfo = { active: true, rtt: Math.round(rtt), error: null };
  return { port: socks.port, user: socks.user, pass: socks.pass };
}

function stopFec() {
  if (!fecRt) return;
  fecRt.socks.close();
  fecRt.client.close();
  fecRt = null;
  fecInfo = { ...fecInfo, active: false };
}

// Канал защиты пропал (сервер перезагрузили, провайдер закрыл порт) — UDP игр без него
// потерялся бы целиком, поэтому переподключаемся без защиты.
async function monitorFec() {
  if (!fecRt || core.status.state !== 'connected') return;
  const rtt = await fecRt.client.ping(1500);
  if (!fecRt) return;
  if (rtt != null) {
    fecRt.misses = 0;
    fecInfo = { ...fecInfo, rtt: Math.round(rtt) };
    return;
  }
  if (++fecRt.misses < 3) return;
  fecFailed = true;
  fecInfo = { active: false, rtt: null, error: 'Канал защиты от потерь пропал: UDP игр снова идёт через основной протокол' };
  core.log('--- защита от потерь: сервер не отвечает, переподключение без неё');
  reconnectIfActive();
}

// --- API сервера (через туннель) -------------------------------------------

async function syncTime() {
  const t0 = Date.now();
  const r = await serverApi.call(core.apiProxy, 'GET', '/v1/time', null, null, 6000);
  timeOffset = r.t - (t0 + Date.now()) / 2000;
  if (fecRt) fecRt.client.timeOffset = timeOffset;
}

async function refreshInfo() {
  if (!core.apiProxy) return;
  try {
    serverInfo = await serverApi.call(core.apiProxy, 'GET', '/v1/info', null, null, 6000);
  } catch {
    return;
  }
  if (serverInfo.fecPort && serverInfo.fecPort !== settings.fecPort) {
    settings.fecPort = serverInfo.fecPort;
    store.save(settings);
  }
  send('state', publicState());
}

async function afterConnect() {
  if (!core.apiProxy) return;
  try {
    await syncTime();
  } catch {
    return; // на сервере нет booster-api — работаем без него
  }
  await refreshInfo();
  // Защита не ответила до подключения (новый порт, сбитые часы) — пробуем ещё раз, уже зная порт и время.
  if (settings.fec && !fecRt && !fecFailed && !fecRetried && !tempCore && serverInfo && serverInfo.fecPort) {
    fecRetried = true;
    if ((await fecProbe(serverInfo.fecPort)) != null && core.status.state === 'connected') {
      clearTimeout(reconnectTimer);
      reconnectTimer = setTimeout(async () => {
        const keep = fecRetried;
        await connect();
        fecRetried = keep;
      }, 400);
    }
  }
}

// Нужен API сервера, а бустер выключен: поднимаем служебное подключение на пару минут.
async function ensureApi() {
  if (standalone) return false;
  for (let i = 0; i < 75 && core.status.state === 'connecting'; i++) await new Promise((r) => setTimeout(r, 200));
  if (core.status.state === 'connected' && core.apiProxy) {
    if (tempCore) scheduleTempStop();
    return true;
  }
  if (!profile || !(serviceOk || core.available())) return false;
  tempCore = true;
  await core.start({ profileText, mode: 'games', protocol: settings.protocol, prefer: settings.lastOutbound, processes: [], processDirs: [] });
  if (!tempCore) return core.status.state === 'connected' && !!core.apiProxy; // пока ждали, нажали «Подключить»
  if (core.status.state !== 'connected' || !core.apiProxy || !core.status.outbound) {
    const err = core.status.error || core.status.warning;
    tempCore = false;
    await core.stop();
    if (err) core.log(`--- служебное подключение: ${err}`);
    return false;
  }
  scheduleTempStop();
  syncTime().then(refreshInfo).catch(() => {});
  return true;
}

function scheduleTempStop() {
  clearTimeout(tempTimer);
  tempTimer = setTimeout(async () => {
    if (!tempCore) return;
    tempCore = false;
    await core.stop();
  }, 120000);
}

function apiError(e) {
  const msg = mask(e.message || String(e));
  if (/недоступен через туннель|нет такого адреса/.test(msg)) return 'На сервере нет новой версии booster-api: обновите сервер (install.sh)';
  return msg;
}

// --- настоящий пинг до игрового сервера ------------------------------------
// Пинг = ПК → наш сервер (TCP-рукопожатие напрямую, тот же путь, что у туннеля)
//      + наш сервер → игровой сервер (ICMP с сервера, booster-api /v1/probe).
// Адреса игровых серверов берём из соединений игры в Clash API ядра. В интерфейс они не попадают.

function gameMatchers() {
  return allGames().filter((g) => running.includes(g.id)).map((g) => ({
    id: g.id,
    exes: new Set([...(g.exe || []), ...(g.detectExe || [])].map((x) => x.toLowerCase())),
    dir: g.dir ? `${g.dir.toLowerCase().replace(/[\\/]+$/, '')}\\` : null,
  }));
}

const directCache = new Map(); // адрес игрового сервера → { ms, at }
// Пинг напрямую с этого ПК (только в режиме «Игры»: ping.exe идёт мимо сервера). Для сравнения в статистике.
function directPing(ip) {
  if (settings.mode !== 'games' || !net.isIP(ip)) return null;
  const hit = directCache.get(ip);
  if (!hit || Date.now() - hit.at > 30000) {
    directCache.set(ip, { ms: hit ? hit.ms : null, at: Date.now() });
    if (directCache.size > 256) directCache.delete(directCache.keys().next().value);
    execFile('ping', ['-n', '2', '-w', '1000', ip], { windowsHide: true, encoding: 'latin1' }, (_err, out) => {
      // Строки ответа: «…=32 время=45мс TTL=118» / «…=32 time=45ms TTL=118» — второе число.
      const vals = String(out || '').split(/\r?\n/).filter((l) => /TTL=/i.test(l))
        .map((l) => (l.match(/[=<](\d+)/g) || [])[1]).filter(Boolean).map((x) => Number(x.slice(1)));
      directCache.set(ip, { ms: vals.length ? Math.min(...vals) : null, at: Date.now() });
    });
  }
  // Меньше 2 мс — это ответил не игровой сервер, а сетевой адаптер бустера.
  return hit && hit.ms != null && hit.ms >= 2 ? hit.ms : null;
}

function serverRtt() {
  const ok = pingSamples.slice(-5).filter((v) => v != null);
  return ok.length ? Math.min(...ok) : null;
}

async function pollGamePing() {
  if (core.status.state !== 'connected' || tempCore || !core.apiProxy) return;
  const matchers = gameMatchers();
  const byGame = {};
  const seen = new Map();
  for (const c of core.connections) {
    const m = c.metadata || {};
    if (!(c.chains || []).some((x) => PROXIED.has(x)) || !m.processPath) continue;
    const lp = m.processPath.toLowerCase();
    const base = path.win32.basename(lp);
    const g = matchers.find((x) => (x.dir && lp.startsWith(x.dir)) || x.exes.has(base));
    if (!g) continue;
    const bytes = (c.upload || 0) + (c.download || 0);
    seen.set(c.id, bytes);
    gameBytes[g.id] = (gameBytes[g.id] || 0) + Math.max(0, bytes - (connBytes.get(c.id) || 0));
    const ip = m.destinationIP;
    if (!net.isIP(ip || '') || (profile && ip === profile.host)) continue;
    const t = ((byGame[g.id] ||= {})[ip] ||= { ip, port: Number(m.destinationPort) || 0, net: m.network, bytes: 0, fec: false });
    t.bytes += bytes;
    if (m.network === 'udp') t.net = 'udp';
    if ((c.chains || []).includes('fec')) t.fec = true;
  }
  connBytes = seen;

  // По два самых нагруженных адреса на игру, UDP — первыми (матч обычно идёт по UDP).
  const pick = {};
  const targets = [];
  for (const [id, ips] of Object.entries(byGame)) {
    pick[id] = Object.values(ips).sort((a, b) => ((b.net === 'udp') - (a.net === 'udp')) || (b.bytes - a.bytes)).slice(0, 2);
    targets.push(...pick[id]);
  }
  if (!targets.length) return sendGamePing();
  let results;
  try {
    results = (await serverApi.call(core.apiProxy, 'POST', '/v1/probe', {
      targets: targets.slice(0, 8).map((t) => ({ ip: t.ip, port: t.port, net: t.net })),
    }, null, 10000)).results;
  } catch {
    return;
  }
  const hop1 = serverRtt();
  const now = Date.now();
  for (const [id, list] of Object.entries(pick)) {
    const hit = list.map((t) => ({ t, r: results.find((r) => r.ip === t.ip) })).find((x) => x.r && x.r.ms != null);
    if (!hit || hop1 == null) {
      gamePing[id] = { ms: null, tunnel: hop1 == null ? null : Math.round(hop1), server: null, direct: null, fec: false, at: now };
      continue;
    }
    gamePing[id] = {
      ms: Math.round(hop1 + hit.r.ms),
      tunnel: Math.round(hop1),
      server: Math.round(hit.r.ms),
      direct: directPing(hit.t.ip),
      fec: hit.t.fec,
      at: now,
    };
  }
  sendGamePing();
}

function sendGamePing() {
  const f = fecRt && fecRt.client.stats;
  send('gameping', { games: gamePing, fec: f ? { rescued: f.rescued, received: f.received, rtt: fecInfo.rtt } : null });
}

// --- статистика -------------------------------------------------------------

function lossNow() {
  const last = pingSamples.slice(-30);
  if (last.length < 3) return null;
  return (last.filter((v) => v == null).length / last.length) * 100;
}

function tickStats(now) {
  // Telegram открыт весь день — в «часы в игре» его не считаем.
  now = now.filter((id) => !installed[id] || installed[id].source !== 'apps');
  const t = Date.now();
  const sec = lastTick ? Math.min(30, (t - lastTick) / 1000) : 0;
  lastTick = t;
  const connected = core.status.state === 'connected' && !tempCore && !!core.status.outbound;
  const rescuedTotal = fecRt ? fecRt.client.stats.rescued : 0;
  const rescued = Math.max(0, rescuedTotal - lastRescued);
  lastRescued = rescuedTotal;
  const boostedIds = now.filter((id) => connected && (settings.mode === 'vpn' || settings.boost.includes(id)));
  stats.tick(sec, now.map((id) => {
    const boosted = boostedIds.includes(id);
    const gp = gamePing[id];
    const fresh = gp && t - gp.at < 15000;
    return {
      id,
      boosted,
      ping: boosted && fresh ? gp.ms : null,
      direct: boosted && fresh ? gp.direct : null,
      loss: boosted ? lossNow() : null,
      bytes: gameBytes[id] || 0,
      rescued: boosted ? Math.round(rescued / boostedIds.length) : 0,
    };
  }));
  gameBytes = {};
}

const nameOf = (id) => {
  const g = allGames().find((x) => x.id === id);
  return g ? g.name : id;
};

function notify(body) {
  host.notify({ title: 'Game Booster', body, module: 'booster' });
}

let reconnectTimer = null;
function reconnectIfActive() {
  if (!['connecting', 'connected'].includes(core.status.state)) return;
  clearTimeout(reconnectTimer);
  reconnectTimer = setTimeout(connect, 400);
}

// --- фоновые проверки ---------------------------------------------------

function checkAdmin() {
  return new Promise((resolve) => execFile('net', ['session'], { windowsHide: true }, (err) => resolve(!err)));
}

// Поиск игр читает диски (на HDD это чувствует весь компьютер), поэтому сам по себе он идёт
// не чаще раза в 15 минут и не во время игры. Кнопка «Обновить» и открытие модуля ищут сразу.
const SCAN_EVERY_MS = 15 * 60000;
let lastScan = 0;
let scanning = null;
let scanWorker = null;

function scanInstalledGames() {
  return new Promise((resolve, reject) => {
    const worker = new Worker(path.join(__dirname, 'scan-worker.js'));
    scanWorker = worker;
    worker.once('message', resolve);
    worker.once('error', reject);
    worker.once('exit', (code) => {
      if (scanWorker === worker) scanWorker = null;
      reject(new Error(`Поиск игр завершился без результата (код ${code})`));
    });
  });
}

function refreshInstalled() {
  lastScan = Date.now();
  scanning ||= (async () => {
    const { installedGames, lastPlayed, steamRoot } = await scanInstalledGames();
    if (!started) return;
    covers.setSteamRoot(steamRoot);
    steamPlayed = lastPlayed;
    scanned = installedGames;
    rebuildInstalled();
    gamesReady = true;
    send('state', publicState());
    covers.update(scanned);
    host.onTray();
  })().catch((error) => {
    if (started) console.error('[booster] поиск игр:', error.message);
  }).finally(() => { scanning = null; });
  return scanning;
}

async function pollRunning() {
  const procs = await games.runningProcesses();
  const wasStandalone = standalone;
  standalone = procs.has(STANDALONE_EXE);
  const now = games.runningGames(allGames(), procs);
  const changed = now.join() !== running.join() || wasStandalone !== standalone;
  running = now;
  suppressAuto = new Set([...suppressAuto].filter((id) => now.includes(id)));
  // Запущенную игру, которую не нашли среди установленных, тоже показываем.
  if (now.some((id) => !installed[id])) rebuildInstalled();
  tickStats(now);
  if (changed) {
    send('state', publicState());
    host.onTray();
  }
  const anyBoosted = now.some((id) => settings.boost.includes(id));
  if (anyBoosted) sawBoostedRunning = true;

  if (settings.mode !== 'games' || !profile || diagRunning || standalone) return;
  const boosted = now.filter((id) => settings.boost.includes(id) && !suppressAuto.has(id));
  if (settings.autoConnect && boosted.length && (core.status.state === 'idle' || tempCore)) {
    autoStarted = true;
    optimizePc();
    connect();
  } else if (!anyBoosted && autoStarted && sawBoostedRunning && core.status.state === 'connected') {
    // Игра была запущена и закрылась — отключаемся сами.
    autoStarted = false;
    sawBoostedRunning = false;
    stopAll();
  }
}

async function pollPing() {
  if (!profile) return;
  const ms = await tcpPing(profile.host, profile.reality.port);
  pingSamples.push(ms);
  if (pingSamples.length > 30) pingSamples.shift();
  send('ping', { ms });
}

// Сервер не ответил при подключении или три проверки подряд молчит — ищем рабочий протокол
// заново, не отключаясь (например, провайдер начал резать UDP посреди игры).
let tunnelFails = 0;
async function pollTunnel() {
  const ms = await core.tunnelDelay();
  if (ms != null || core.status.state === 'connected') send('tunnel', { ms });
  if (core.status.state !== 'connected') return;
  tunnelFails = ms == null ? tunnelFails + 1 : 0;
  if (settings.protocol === 'auto' && (!core.status.outbound || tunnelFails >= 3)) {
    tunnelFails = 0;
    await core.repick();
  }
}

// «Играть с ускорением»: игра попадает в список ускоряемых, бустер подключается,
// и только потом запускается игра — так весь её трафик с самого начала идёт через сервер.
// Когда игра закроется, бустер отключится сам.
// launch: false — только включить ускорение для игры, не запуская её.
async function playGame(id, launchGame) {
  const game = allGames().find((g) => g.id === id);
  if (!game) return { ok: false, error: 'Игра не найдена' };
  if (!profile) return { ok: false, error: 'Сначала добавьте ключ сервера' };
  if (standalone) return { ok: false, error: 'Запущен отдельный Game Booster: закройте его, чтобы ускорять игры из OmniDesk' };

  const alreadyRouted = settings.mode === 'games' && settings.boost.includes(id) && core.status.state === 'connected' && !tempCore;
  if (!settings.boost.includes(id)) settings.boost.push(id);
  settings.mode = 'games';
  persist();
  if (!alreadyRouted) {
    clearTimeout(reconnectTimer);
    await connect();
    if (core.status.state !== 'connected') return { ok: false, error: core.status.error || 'Не удалось подключиться' };
  }
  if (!core.status.outbound) return { ok: false, error: core.status.warning || 'Сервер не отвечает' };

  suppressAuto.delete(id);
  if (!launchGame) return { ok: true, boostedOnly: true };
  if (running.includes(id)) {
    // Уже открытые соединения игры шли напрямую, через сервер пойдут новые.
    return { ok: true, alreadyRunning: true };
  }
  if (!alreadyRouted) {
    autoStarted = true;
    sawBoostedRunning = false;
  }
  stats.touch(id);
  await optimizePc();
  if (games.launch(game)) return { ok: true };
  return { ok: false, error: 'Бустер включён, но игру запустить не удалось: откройте её через лаунчер' };
}

// --- перенос из отдельного Game Booster ------------------------------------
// Первый запуск модуля: настройки, ключ сервера, статистика и обложки из %APPDATA%\game-booster.
// Ключ там зашифрован safeStorage другого приложения — расшифровывает C# бэкенд (DPAPI + AES-GCM).

async function importLegacy() {
  const legacyFile = path.join(LEGACY_DIR, 'settings.json');
  if (store.exists() || !fs.existsSync(legacyFile)) return;
  let old;
  try {
    old = JSON.parse(fs.readFileSync(legacyFile, 'utf8'));
  } catch {
    return;
  }
  const keep = Object.keys(store.DEFAULTS).filter((k) => k !== 'profile' && k !== 'adminToken' && k in old);
  for (const k of keep) settings[k] = old[k];
  let key = false;
  try {
    const { values } = await host.backend.request('/api/gb/legacy-unseal', { method: 'POST', body: { values: [old.profile || null, old.adminToken || null] } });
    if (values[0]) {
      parseProfile(values[0]);
      settings.profile = store.sealProfile(values[0]);
      key = true;
    }
    if (values[1]) settings.adminToken = store.sealProfile(values[1]);
  } catch (e) {
    logFile.write(`--- перенос ключа из Game Booster не удался: ${e.message}`);
  }
  for (const f of ['stats.json']) {
    const src = path.join(LEGACY_DIR, f);
    if (fs.existsSync(src) && !fs.existsSync(path.join(dir, f))) fs.copyFileSync(src, path.join(dir, f));
  }
  const coversSrc = path.join(LEGACY_DIR, 'covers');
  if (fs.existsSync(coversSrc)) fs.cpSync(coversSrc, path.join(dir, 'covers'), { recursive: true, force: false, errorOnExist: false });
  store.save(settings);
  imported = { at: Date.now(), key };
  logFile.write(`--- перенесено из Game Booster: настройки${key ? ', ключ сервера' : ''}, статистика, обложки`);
}

// --- IPC -------------------------------------------------------------------

const FRIEND = /^[A-Za-z0-9_.-]{1,32}$/;

async function friendsCall(method, p, body) {
  const token = adminToken();
  if (!token) return { ok: false, needToken: true };
  if (!(await ensureApi())) return { ok: false, error: standalone ? 'Сейчас сервером управляет отдельный Game Booster: закройте его.' : 'Не удалось подключиться к серверу. Проверьте подключение на вкладке «Ускорение».' };
  try {
    return { ok: true, ...(await serverApi.call(core.apiProxy, method, p, body, token, 20000)) };
  } catch (e) {
    const error = apiError(e);
    return { ok: false, error, needToken: /код администратора/.test(error) };
  }
}

const handlers = {
  'gb:state': () => publicState(),
  'gb:logs': async () => mask(await core.getLogs()),
  'gb:logsOpen': async () => {
    if (core.backend === 'service') await core.pullServiceLogs();
    logFile.write(`--- журнал открыт: OmniDesk ${app.getVersion()}, состояние ${core.status.state}`);
    logFile.flush();
    const err = await shell.openPath(logFile.file);
    if (err) shell.showItemInFolder(logFile.file);
    return { file: logFile.file };
  },
  'gb:logsFolder': () => {
    logFile.flush();
    if (fs.existsSync(logFile.file)) shell.showItemInFolder(logFile.file);
    else shell.openPath(path.dirname(logFile.file));
  },

  'gb:profileSet': async (_e, text) => {
    const p = parseProfile(text); // бросит понятную ошибку, она уйдёт в интерфейс
    settings.profile = store.sealProfile(String(text).trim());
    profile = p;
    profileText = String(text).trim();
    persist();
    pollPing();
    reconnectIfActive();
    return publicState();
  },
  'gb:profileRemove': async () => {
    await stopAll();
    settings.profile = null;
    profile = null;
    profileText = null;
    persist();
  },

  'gb:settings': (_e, patch) => {
    const allowed = { mode: ['games', 'vpn'], protocol: ['auto', 'hy2', 'reality'], sort: ['name', 'recent'] };
    let reconnect = false;
    for (const [k, v] of Object.entries(patch || {})) {
      if (allowed[k] && allowed[k].includes(v)) {
        reconnect ||= settings[k] !== v;
        settings[k] = v;
      } else if (['discord', 'autoConnect', 'fec', 'wizardDone', 'optimizePc'].includes(k)) {
        reconnect ||= (k === 'discord' || k === 'fec') && settings[k] !== !!v;
        if (k === 'fec') {
          fecFailed = false;
          if (!v) fecInfo = { active: false, rtt: null, error: null };
        }
        settings[k] = !!v;
      }
    }
    persist();
    if (reconnect) reconnectIfActive();
    return publicState();
  },

  'gb:connect': () => { autoStarted = false; fecFailed = false; return connect(); },
  'gb:disconnect': () => disconnect(),

  'gb:toggleBoost': (_e, id) => {
    const set = new Set(settings.boost);
    set.has(id) ? set.delete(id) : set.add(id);
    settings.boost = [...set];
    persist();
    if (settings.mode === 'games') reconnectIfActive();
    return publicState();
  },
  'gb:play': (_e, id, opts = {}) => playGame(id, opts.launch !== false),
  'gb:addCustom': async (e) => {
    const r = await dialog.showOpenDialog(BrowserWindow.fromWebContents(e.sender), {
      title: 'Выберите .exe игры',
      filters: [{ name: 'Программы', extensions: ['exe'] }],
      properties: ['openFile'],
    });
    if (r.canceled || !r.filePaths[0]) return null;
    const file = r.filePaths[0];
    const exe = path.win32.basename(file);
    let icon = null;
    try {
      icon = (await app.getFileIcon(file, { size: 'large' })).toDataURL();
    } catch {}
    const game = {
      id: `c_${crypto.createHash('sha1').update(file.toLowerCase()).digest('hex').slice(0, 10)}`,
      name: exe.replace(/\.exe$/i, ''),
      dev: 'Своя игра',
      genre: 'custom',
      exe: [exe],
      path: file,
      icon,
      custom: true,
    };
    settings.customGames = [...settings.customGames.filter((g) => g.id !== game.id), game];
    if (!settings.boost.includes(game.id)) settings.boost.push(game.id);
    rebuildInstalled();
    persist();
    if (settings.mode === 'games') reconnectIfActive();
    return { id: game.id, name: game.name };
  },
  'gb:removeCustom': (_e, id) => {
    settings.customGames = settings.customGames.filter((g) => g.id !== id);
    settings.boost = settings.boost.filter((b) => b !== id);
    rebuildInstalled();
    persist();
    if (settings.mode === 'games') reconnectIfActive();
  },
  'gb:refresh': () => refreshInstalled(),
  'gb:refreshIfStale': () => {
    // Открыли модуль — освежим список игр, если давно не искали.
    if (!running.length && Date.now() - lastScan > 2 * 60000) refreshInstalled();
  },
  // Скрыть игру из списка или вернуть её. Ускорение скрытой игры не меняется.
  'gb:setHidden': (_e, id, hide) => {
    const set = new Set(settings.hidden);
    if (hide) {
      set.add(String(id));
      settings.pinned = settings.pinned.filter((x) => x !== String(id));
    } else set.delete(String(id));
    settings.hidden = [...set];
    persist();
  },
  // Закрепить игру (в конец списка закреплённых) или открепить.
  // Закреплённая игра не бывает скрытой — иначе её не видно ни в списке, ни на главной.
  'gb:setPinned': (_e, id, pin) => {
    id = String(id);
    settings.pinned = settings.pinned.filter((x) => x !== id);
    if (pin) {
      settings.pinned.push(id);
      settings.hidden = settings.hidden.filter((x) => x !== id);
    }
    persist();
  },
  // «Расположение»: путь берём сами по id игры — из интерфейса путь не принимаем.
  'gb:openLocation': async (_e, id) => {
    const g = allGames().find((x) => x.id === id);
    const loc = g && locationOf(g);
    if (!loc) return { ok: false, error: 'Не знаем, где лежит эта игра' };
    if (loc.file) shell.showItemInFolder(loc.file);
    else {
      const err = await shell.openPath(loc.dir);
      if (err) return { ok: false, error: err };
    }
    return { ok: true };
  },

  // Мастер: проверка всего пути до сервера.
  'gb:diag': async () => {
    const out = { service: serviceOk || isAdmin, core: serviceOk || core.available(), checks: {} };
    if (standalone) return { ...out, error: 'Запущен отдельный Game Booster: закройте его и повторите проверку', standalone: true };
    if (!profile) return { ...out, error: 'Сначала добавьте ключ сервера' };
    if (!out.service || !out.core) return out;
    diagRunning = true;
    try {
      const reach = await tcpPing(profile.host, profile.reality.port, 3000);
      out.checks.reach = reach == null ? null : Math.round(reach);
      if (!(await ensureApi())) {
        out.error = mask(core.logs.slice(-1)[0] || '') || 'Ядро не подключилось к серверу';
        out.coreFailed = /Ядро|адаптер|Служба:/.test(out.error);
        // Ни один протокол не ответил — это тоже результат проверки.
        out.checks.hy2 = null;
        out.checks.reality = null;
        return out;
      }
      const [hy2, reality] = await Promise.all([core.delay('hy2'), core.delay('reality')]);
      out.checks.hy2 = hy2;
      out.checks.reality = reality;
      // Ядро упало посреди проверки — это не «сервер не отвечает».
      if (hy2 == null && reality == null && core.status.state === 'error') {
        out.error = mask(core.status.error);
        out.coreFailed = true;
        return out;
      }
      try {
        await syncTime();
        await refreshInfo();
        out.checks.api = true;
      } catch {
        out.checks.api = false;
      }
      const port = (serverInfo && serverInfo.fecPort) || settings.fecPort;
      const fec = out.checks.api && port ? await fecProbe(port) : null;
      out.checks.fec = fec == null ? null : Math.round(fec);
      out.recommend = hy2 != null ? 'auto' : reality != null ? 'reality' : null;
      return out;
    } finally {
      diagRunning = false;
    }
  },

  // Друзья: ключи на сервере (booster-api, код администратора из ключа владельца).
  // Сами ключи в интерфейс не отдаём: сразу в буфер обмена.
  'gb:friends': () => friendsCall('GET', '/v1/admin/users'),
  'gb:friendAdd': async (_e, name) => {
    if (!FRIEND.test(String(name))) return { ok: false, error: 'Имя: латиница, цифры, _ . - (до 32 символов)' };
    const r = await friendsCall('POST', '/v1/admin/users', { name });
    if (!r.ok) return r;
    clipboard.writeText(r.key);
    return { ok: true, name: r.name };
  },
  'gb:friendCopy': async (_e, name) => {
    if (!FRIEND.test(String(name))) return { ok: false, error: 'Неверное имя' };
    const r = await friendsCall('GET', `/v1/admin/users/${encodeURIComponent(name)}/key`);
    if (!r.ok) return r;
    clipboard.writeText(r.key);
    return { ok: true };
  },
  'gb:friendRemove': async (_e, name) => {
    if (!FRIEND.test(String(name)) || name === 'owner') return { ok: false, error: 'Этот ключ удалить нельзя' };
    return friendsCall('DELETE', `/v1/admin/users/${encodeURIComponent(name)}`);
  },
  'gb:friendToken': async (_e, token) => {
    const t = String(token || '').trim();
    if (!/^[0-9a-f]{16,128}$/.test(t)) return { ok: false, error: 'Код — это строка из цифр и букв a–f. На сервере: sudo booster-admin admin-token' };
    settings.adminToken = store.sealProfile(t);
    persist();
    return friendsCall('GET', '/v1/admin/users');
  },

  'gb:week': (_e, offset = 0) => stats.week(Math.max(0, Math.min(52, Number(offset) || 0)), nameOf),

  // Отдельный Game Booster держит ядро и службу: закрываем его и останавливаем его ядро.
  'gb:closeStandalone': async () => {
    await new Promise((r) => execFile('taskkill', ['/F', '/T', '/IM', 'Game Booster.exe'], { windowsHide: true }, () => r()));
    if (await service.available()) await service.call('stop').catch(() => {});
    standalone = false;
    send('state', publicState());
    host.onTray();
    return publicState();
  },

  'gb:relaunchAdmin': async () => {
    const quote = (s) => `'${String(s).replace(/'/g, "''")}'`;
    const args = process.defaultApp ? [`"${app.getAppPath()}"`] : [];
    const cmd = `Start-Process -FilePath ${quote(process.execPath)}${args.length ? ` -ArgumentList ${quote(args.join(' '))}` : ''} -Verb RunAs`;
    await stopAll();
    app.releaseSingleInstanceLock();
    execFile('powershell', ['-NoProfile', '-Command', cmd], { windowsHide: true }, (err) => {
      if (err) {
        app.requestSingleInstanceLock(); // пользователь нажал «Нет» в окне UAC
        return;
      }
      host.quit();
    });
  },
};

// --- снаружи: трей, палитра, действия рабочих пространств ------------------

function trayMenu() {
  if (!started) return [];
  const st = core.status.state;
  const on = st === 'connected' && !tempCore;
  // Закреплённые игры — прямо в меню трея: «ускорить и запустить», не открывая окно.
  const pins = settings.pinned.map((id) => allGames().find((g) => g.id === id)).filter((g) => g && installed[g.id]).slice(0, 8);
  const play = async (id) => {
    const r = await playGame(id, true);
    if (!r.ok) notify(r.error);
  };
  const label = standalone ? 'управляет отдельная программа' : on ? `подключено (${settings.mode === 'vpn' ? 'VPN' : 'игры'})` : st === 'connecting' ? 'подключение…' : 'не подключено';
  return [{
    label: `Game Booster — ${label}`,
    submenu: [
      on || st === 'connecting'
        ? { label: 'Отключить', click: () => disconnect() }
        : { label: 'Подключить', click: () => { autoStarted = false; connect(); }, enabled: !!profile && !standalone },
      ...(pins.length ? [
        { type: 'separator' },
        { label: 'Запустить с ускорением', enabled: false },
        ...pins.map((g) => ({ label: g.name, click: () => play(g.id), enabled: !standalone })),
      ] : []),
    ],
  }];
}

function connected() {
  return started && core.status.state === 'connected' && !tempCore;
}

// gb:connect | gb:disconnect | gb:toggle | gb:play (args — id или название игры)
async function action(kind, arg) {
  if (!started) return;
  if (kind === 'connect') { autoStarted = false; return connect(); }
  if (kind === 'disconnect') return disconnect();
  if (kind === 'toggle') return connected() || core.status.state === 'connecting' ? disconnect() : connect();
  if (kind === 'play' && arg) {
    const q = String(arg).toLowerCase();
    const g = allGames().find((x) => installed[x.id] && (x.id === arg || x.name.toLowerCase() === q))
      || allGames().find((x) => installed[x.id] && x.name.toLowerCase().includes(q));
    if (!g) return notify(`Игра «${arg}» не найдена`);
    const r = await playGame(g.id, true);
    if (!r.ok) notify(r.error);
  }
}

// --- жизненный цикл ----------------------------------------------------------

// До app.whenReady: схема картинок gbimg:// должна быть объявлена заранее.
function registerScheme() {
  covers.registerScheme();
}

async function start(opts) {
  host = opts;
  dir = path.join(app.getPath('userData'), 'booster');
  fs.mkdirSync(dir, { recursive: true });
  store.init(dir);
  settings = store.load();
  logFile = new LogFile(path.join(dir, 'logs'));
  core = new Core({ coreDir: coreDir(), workDir: path.join(dir, 'core') });

  await importLegacy();
  settings = store.load();
  loadProfile();
  if (settings.wizardDone == null) settings.wizardDone = !!profile;
  stats.init(dir);
  covers.init({ userData: dir, onUpdate: () => send('state', publicState()) });

  core.on('status', (s) => {
    // Какой протокол сработал — с него и начнём в следующий раз.
    if (s.state === 'connected' && s.outbound && settings.protocol === 'auto' && settings.lastOutbound !== s.outbound) {
      settings.lastOutbound = s.outbound;
      store.save(settings);
    }
    if (s.state !== lastLogged.state || s.error !== lastLogged.error || s.warning !== lastLogged.warning || s.outbound !== lastLogged.outbound) {
      const what = [s.state, s.outbound && `протокол ${s.outbound}`, s.error && `ошибка: ${s.error}`, s.warning && `предупреждение: ${s.warning}`];
      logFile.write(mask(`--- состояние: ${what.filter(Boolean).join(', ')}`));
      lastLogged = s;
    }
    // Метка «ядро наше»: по ней после аварийного выхода уберём только своё ядро.
    const flag = path.join(dir, 'core-active');
    try {
      if (s.state === 'connecting' || s.state === 'connected') fs.writeFileSync(flag, String(Date.now()));
      else if (s.state === 'idle') fs.rmSync(flag, { force: true });
    } catch {}
    if (s.state === 'error' && !tempCore && autoStarted) notify(mask(s.error));
    send('status', maskStatus(s));
    host.onTray();
  });
  core.on('stats', (s) => send('stats', s));
  core.on('log', (l) => {
    logFile.write(mask(l));
    send('log', mask(l));
  });
  core.on('corelog', (l) => logFile.write(mask(l)));

  for (const [ch, fn] of Object.entries(handlers)) ipcMain.handle(ch, fn);
  // Ускоритель пока только для Windows (служба GameBoosterSvc, booster-core.exe, поиск игр в реестре):
  // в Linux каналы gb:* отвечают, но фоновые опросы, поиск игр и служба не запускаются.
  if (process.platform !== 'win32') return;

  const procs = await games.runningProcesses();
  standalone = procs.has(STANDALONE_EXE);
  // Ядро, оставшееся от прошлого запуска OmniDesk (например, после падения). Чужое — не трогаем.
  if (!standalone && fs.existsSync(path.join(dir, 'core-active'))) await Core.killStray();
  [isAdmin, serviceOk] = await Promise.all([checkAdmin(), service.available()]);
  started = true;
  // Интерфейс мог спросить состояние раньше, чем выяснилось, есть ли служба и отдельный Game Booster.
  send('state', publicState());
  host.onTray();
  // Поиск игр — не в момент запуска OmniDesk: он читает диски.
  timers.push(setTimeout(refreshInstalled, opts.scanDelay ?? 8000));
  pollRunning();
  pollPing();
  timers.push(setInterval(pollRunning, 5000));
  // Поставили или удалили игру — список обновится сам.
  timers.push(setInterval(() => { if (!running.length && Date.now() - lastScan >= SCAN_EVERY_MS) refreshInstalled(); }, 60000));
  timers.push(setInterval(pollPing, 2000));
  timers.push(setInterval(pollTunnel, 10000));
  timers.push(setInterval(pollGamePing, 5000));
  timers.push(setInterval(monitorFec, 10000));
  timers.push(setInterval(() => { if (core.status.state === 'connected') refreshInfo(); }, 60000));
  timers.push(setInterval(() => stats.save(), 60000));
  timers.push(setInterval(async () => {
    const ok = await service.available();
    if (ok !== serviceOk) {
      serviceOk = ok;
      send('state', publicState());
    }
  }, 10000));

  // Итоги прошлой недели — один раз, в первый запуск новой недели, если тогда играли.
  const last = stats.week(1, nameOf);
  if (last.play > 600 && stats.weekToShow()) {
    const h = (s) => (s >= 3600 ? `${Math.floor(s / 3600)} ч ${Math.round((s % 3600) / 60)} мин` : `${Math.round(s / 60)} мин`);
    timers.push(setTimeout(() => {
      notify(`Итоги недели: в играх ${h(last.play)}, с ускорением ${h(last.boost)}${last.ping != null ? `, средний пинг ${last.ping} мс` : ''}`);
      send('weekly', last);
    }, 4000));
  }
}

// Перед выходом отключаемся: ядро в службе само не остановится.
async function shutdown() {
  if (!started) return;
  started = false;
  timers.forEach((t) => clearTimeout(t));
  if (scanWorker) await scanWorker.terminate();
  stats.save();
  await Promise.race([stopAll(), new Promise((r) => setTimeout(r, 4000))]);
  logFile.write('--- выход');
  logFile.flush();
}

module.exports = { registerScheme, start, shutdown, trayMenu, action, connected };
