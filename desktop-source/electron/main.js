// OmniDesk — главный процесс Electron: окна, трей, горячие клавиши, оверлеи, виджеты.
// Вся системная логика живёт в C# бэкенде (backend/), здесь — только оболочка рабочего стола.
const {
  app, BrowserWindow, ipcMain, Tray, Menu, globalShortcut, Notification, nativeImage,
  screen, desktopCapturer, dialog, shell, clipboard, nativeTheme, ClipboardItem,
} = require('electron');
const path = require('path');
const fs = require('fs');
const os = require('os');
const { spawn, execFile } = require('child_process');
const { Backend } = require('./backend');
const { isPackaged: IS_PACKAGED } = require('./packaged');
const winz = require('./winz');
const linuxClipboard = require('./linux-clipboard');
const { pathToFileURL } = require('url');
const booster = require('./booster');

// AppUserModelID: по нему Windows группирует окна на панели задач и ищет ярлык со значком.
// Должен совпадать с AppUserModelID ярлыков в installer/OmniSliv.iss.
const APP_ID = 'OmniSliv.Desktop';

// Нигде не «Electron»: в разработке запуск идёт через runtime/OmniDesk.exe (tools/make-runtime.js) — тот же движок,
// но с нашими именем, значком и описанием файла (диспетчер задач, «Пуск», уведомления).
// Запустили по старинке electron.exe (старый ярлык, `electron .`) — перезапускаемся через OmniDesk.exe.
if (!IS_PACKAGED && path.basename(process.execPath).toLowerCase() === 'electron.exe' && !process.env.OMNI_KEEP_ELECTRON) {
  try {
    const { ensureRuntime } = require('../tools/make-runtime');
    const exe = ensureRuntime({ quiet: true });
    const env = { ...process.env };
    delete env.ELECTRON_RUN_AS_NODE;
    spawn(exe, [app.getAppPath(), ...process.argv.slice(2).filter((a) => a !== '.' && path.resolve(a) !== app.getAppPath())], { cwd: app.getAppPath(), env, detached: true, stdio: 'ignore' }).unref();
    app.exit(0);
    return;
  } catch (e) {
    console.error('runtime/OmniDesk.exe:', e.message);
  }
}
app.setName('OmniSliv');
process.env.OMNI_DATA ||= app.getPath('userData');
// User-Agent без «Electron/…» и «omnidesk/…» — сайты видят обычный Chrome.
app.userAgentFallback = app.userAgentFallback.replace(/\s(Electron|omnidesk|OmniDesk)\/\S+/g, '');

app.setAppUserModelId(APP_ID);
// Linux + Wayland: глобальные горячие клавиши через портал рабочего стола (GNOME 48+, KDE 6) — иначе они работают,
// только пока окно OmniDesk в фокусе. В X11 globalShortcut работает и так.
if (process.platform === 'linux') app.commandLine.appendSwitch('enable-features', 'GlobalShortcutsPortal');
// В установленной версии удалённая отладка запрещена: через --remote-debugging-port/pipe можно
// подключиться к окнам и выполнять код в интерфейсе (fuses закрывают только Node --inspect).
if (IS_PACKAGED && (app.commandLine.hasSwitch('remote-debugging-port') || app.commandLine.hasSwitch('remote-debugging-pipe'))) {
  app.exit(0);
  return;
}
if (!app.requestSingleInstanceLock()) {
  app.quit();
  return;
}

booster.registerScheme();

const RENDERER = path.join(__dirname, '..', 'renderer');
// Окна и трей — .ico со всеми размерами (Windows берёт нужный, без размытия), уведомления — PNG.
const ICON = path.join(__dirname, '..', 'assets', process.platform === 'win32' ? 'icon.ico' : 'icon.png');
const ICON_PNG = path.join(__dirname, '..', 'assets', 'icon.png');
const backend = new Backend();
let updater;
function startUpdates() {
  if (!IS_PACKAGED || process.arch !== 'x64') return;
  const windows = process.platform === 'win32';
  const appImage = process.platform === 'linux' && process.env.APPIMAGE;
  if (!windows && !(appImage && path.isAbsolute(appImage) && process.env.APPDIR &&
      process.execPath.startsWith(process.env.APPDIR + '/'))) return;
  updater = require('./updater').createUpdater({
    current: require('../package.json').releaseTag || 'v' + app.getVersion(),
    cache: path.join(app.getPath('userData'), 'updates'),
    exe: windows ? process.execPath : null, appImage,
  });
  const check = () => updater.check().then(() => { if (!quitting) rebuildTray(); });
  setTimeout(check, 10000).unref();
  setInterval(check, 6 * 60 * 60 * 1000).unref();
}

let mainWin = null;
let paletteWin = null;
let tray = null;
let quitting = false;
let settings = {};
let awakeState = { enabled: false };
let streamerState = { active: false }; // режим стримера (StreamerService): размыв личных данных во время трансляции
let workspaces = { items: [], presets: [], state: {} };
let mediaState = null; // «Сейчас играет» от бэкенда: все медиасеансы и выбранный по привязке
let mediaTrayKey = '';
let mediaVolume = null; // громкость источников «Сейчас играет» (событие media.volume)
let mediaVolKey = '';
let pendingFile = null;
const widgets = new Map(); // id -> { win, type, opts }
const rings = new Set();

const WIDGETS = {
  // bare — окно по размеру содержимого (масштаб задаётся в настройках виджета), без заголовка
  clock: { title: 'Часы', w: 300, h: 150, bare: true },
  timer: { title: 'Таймер', w: 300, h: 120, bare: true },
  stopwatch: { title: 'Секундомер', w: 300, h: 120, bare: true },
  timers: { title: 'Таймеры', w: 300, h: 260 },
  player: { title: 'Сейчас играет', w: 380, h: 150, bare: true },
  stats: { title: 'Монитор ПК', w: 280, h: 200 },
  awake: { title: 'Не спать', w: 200, h: 110 },
  calendar: { title: 'Ближайшие события', w: 300, h: 260 },
  note: { title: 'Стикер', w: 260, h: 240 },
  keys: { title: 'Клавиатура', w: 270, h: 170 },
  weather: { title: 'Погода', w: 330, h: 300 },
};

const isDark = () => (settings.theme === 'light' ? false : settings.theme === 'dark' ? true : nativeTheme.shouldUseDarkColors);

function prefs() {
  return {
    preload: path.join(__dirname, 'preload.js'),
    contextIsolation: true,
    nodeIntegration: false,
    sandbox: true,
    devTools: !IS_PACKAGED, // в установленной версии инструменты разработчика отключены
    plugins: true, // встроенный просмотр PDF
    spellcheck: false,
  };
}

// Кнопки окна в заголовке — в цветах темы (settings.look); при Mica/Acrylic или своём фоне — прозрачные.
function overlayColors() {
  const dark = isDark();
  const look = settings.look || {};
  const c = (dark ? look.colors : look.colorsLight) || {};
  const see = (look.material && look.material !== 'none') || (look.bg?.type && look.bg.type !== 'none') || Number(look.glass) > 0;
  return { color: see ? '#00000000' : c.bg2 || (dark ? '#12141b' : '#ffffff'), symbolColor: c.text || (dark ? '#e6e8ef' : '#1b1e27'), height: 40 };
}

// Материал окна Windows 11 (Mica / Acrylic / Tabbed): страница становится прозрачной, под ней — системный материал.
// Материал окна (Mica/Acrylic) и цвет подложки. Применяется только при настоящей смене: повторный
// setBackgroundMaterial на каждое сохранение настроек оставлял на экране старые кадры — интерфейс «накладывался».
let appliedMaterial = '';
function applyMaterial(force = false) {
  const m = ['mica', 'acrylic', 'tabbed'].includes(settings.look?.material) ? settings.look.material : 'none';
  const color = m !== 'none' ? '#00000000' : isDark() ? '#0e1016' : '#f4f5f9';
  const key = `${m}|${color}`;
  for (const w of [mainWin]) {
    if (!w || w.isDestroyed()) continue;
    if (!force && key === appliedMaterial) continue;
    try {
      // сначала материал, потом подложка: при выключении Mica окно сразу становится непрозрачным
      w.setBackgroundMaterial?.(m);
      w.setBackgroundColor(color);
      // полная перерисовка — иначе Windows может показывать кадры прошлого оформления
      w.webContents.invalidate();
      if (!w.isMaximized() && !w.isFullScreen()) {
        const b = w.getBounds();
        w.setBounds({ ...b, width: b.width + 1 });
        setTimeout(() => { if (!w.isDestroyed()) w.setBounds(b); }, 40);
      }
    } catch {}
  }
  appliedMaterial = key;
}

// Звук клавиатуры: скрытое окно с Web Audio (renderer/keysound.html) слушает нажатия от бэкенда (/api/keys/ws).
let ksWin = null;
function applyKeySound() {
  const on = !!settings.keysound?.enabled;
  if (on && (!ksWin || ksWin.isDestroyed())) {
    ksWin = new BrowserWindow({
      show: false, width: 120, height: 80, skipTaskbar: true, focusable: false, title: 'OmniSliv: звук клавиатуры',
      webPreferences: { ...prefs(), backgroundThrottling: false, autoplayPolicy: 'no-user-gesture-required' },
    });
    ksWin.loadFile(path.join(RENDERER, 'keysound.html'));
    ksWin.on('closed', () => (ksWin = null));
  } else if (!on && ksWin && !ksWin.isDestroyed()) {
    ksWin.destroy();
    ksWin = null;
  }
}

// ---------------------------------------------------------------- главное окно
let mainWinReady = false;

// время этапов запуска — в журнал (logs/startup.log), чтобы видеть, что тормозит
function writeStartLog() {
  try {
    const dir = path.join(process.env.OMNI_DATA || app.getPath('userData'), 'logs');
    fs.mkdirSync(dir, { recursive: true });
    fs.appendFileSync(path.join(dir, 'startup.log'), `${new Date().toISOString()} ${startLog.join(', ')}\n`);
  } catch { }
}

function createMainWindow(showOnReady) {
  mainWin = new BrowserWindow({
    width: 1440,
    height: 920,
    minWidth: 980,
    minHeight: 640,
    show: !!showOnReady,
    title: 'OmniSliv',
    icon: ICON,
    backgroundColor: isDark() ? '#0e1016' : '#f4f5f9',
    titleBarStyle: 'hidden',
    titleBarOverlay: overlayColors(),
    webPreferences: prefs(),
  });
  // Значок кнопки на панели задач: без этого Windows берёт значок exe (в разработке — атом electron.exe).
  if (process.platform === 'win32') {
    mainWin.setAppDetails({
      appId: APP_ID,
      appIconPath: IS_PACKAGED ? process.execPath : ICON,
      appIconIndex: 0,
      relaunchCommand: IS_PACKAGED ? `"${process.execPath}"` : `"${process.execPath}" "${app.getAppPath()}"`,
      relaunchDisplayName: 'OmniSliv',
    });
  }
  applyMaterial(true); // новое окно — материал ставим всегда
  mainWin.loadFile(path.join(RENDERER, 'index.html'));
  // Масштаб интерфейса — один на всё приложение (renderer, «Масштаб» в настройках). Встроенный зум окна выключаем:
  // раньше Ctrl+Shift+«+» и Ctrl+«−» меняли его, и было непонятно, какой масштаб «по умолчанию».
  mainWin.webContents.on('did-finish-load', () => { try { mainWin.webContents.setZoomFactor(1); mainWin.webContents.setVisualZoomLevelLimits(1, 1); } catch { } });
  mainWin.webContents.on('before-input-event', (e, input) => {
    if (input.type !== 'keyDown' || !(input.control || input.meta) || input.alt) return;
    const code = input.code;
    const dir = code === 'Equal' || code === 'NumpadAdd' || input.key === '+' ? 1
      : code === 'Minus' || code === 'NumpadSubtract' ? -1
        : (code === 'Digit0' || code === 'Numpad0') && !input.shift ? 0 : null;
    if (dir === null) return;
    e.preventDefault();
    mainWin.webContents.send('zoom:step', dir);
  });
  mainWin.webContents.on('zoom-changed', (_e, direction) => mainWin.webContents.send('zoom:step', direction === 'in' ? 1 : -1));
  if (!IS_PACKAGED) {
    mainWin.webContents.on('console-message', (e) => {
      if (e.level === 'error' || e.level === 'warning') console.log(`[renderer:${e.level}] ${e.message} (${e.sourceId}:${e.lineNumber})`);
    });
  }
  mainWinReady = false;
  mainWin.once('ready-to-show', () => {
    mainWinReady = true;
    mark('интерфейс готов');
    if (showOnReady) { mainWin.show(); mainWin.focus(); }
  });
  mainWin.on('close', (e) => {
    if (!quitting && settings.closeToTray !== false) {
      e.preventDefault();
      mainWin.hide();
    }
  });
  mainWin.on('closed', () => (mainWin = null));
  mainWin.webContents.setWindowOpenHandler(({ url }) => {
    if (/^https?:|^mailto:/.test(url)) shell.openExternal(url);
    return { action: 'deny' };
  });
  mainWin.webContents.on('will-navigate', (e, url) => {
    if (!url.startsWith('file:')) {
      e.preventDefault();
      if (/^https?:/.test(url)) shell.openExternal(url);
    }
  });
}

function showMain(module, params) {
  if (!mainWin) createMainWindow(true);
  if (mainWin.isMinimized()) mainWin.restore();
  mainWin.show();
  mainWin.focus();
  if (module) mainWin.webContents.send('navigate', module, params || {});
}

// ---------------------------------------------------------------- окно автокликера и макросов
let clickerWin = null;
let clickerState = {};

function openClicker(tab) {
  if (clickerWin && !clickerWin.isDestroyed()) {
    if (clickerWin.isMinimized()) clickerWin.restore();
    clickerWin.show();
    clickerWin.focus();
    if (tab) clickerWin.webContents.send('clicker:tab', tab);
    return;
  }
  clickerWin = new BrowserWindow({
    width: 1180,
    height: 840,
    minWidth: 820,
    minHeight: 580,
    show: false,
    title: 'Автокликер и макросы — OmniSliv',
    icon: ICON,
    backgroundColor: isDark() ? '#0e1016' : '#f4f5f9',
    titleBarStyle: 'hidden',
    titleBarOverlay: overlayColors(),
    webPreferences: prefs(),
  });
  if (process.platform === 'win32') clickerWin.setAppDetails({ appId: APP_ID });
  clickerWin.loadFile(path.join(RENDERER, 'clicker.html'), { query: { tab: tab || '' } });
  clickerWin.once('ready-to-show', () => clickerWin.show());
  clickerWin.on('closed', () => (clickerWin = null));
  clickerWin.webContents.setWindowOpenHandler(() => ({ action: 'deny' }));
}
// ---------------------------------------------------------------- быстрый буфер обмена «как Win+V»
// Окно у текстового курсора программы, где печатают (иначе у мыши); выбор записи вставляет её туда и закрывает окно.
let clipPopWin = null;
async function openClipPopup() {
  let at = null;
  try { at = await backend.request('/api/clipboard/caret'); } catch {}
  // Всегда вверху по центру того монитора, где печатают (у курсора окно оказывалось где попало и его приходилось двигать).
  const pt = at && process.platform === 'win32' ? screen.screenToDipPoint({ x: at.x, y: at.y }) : at ? { x: at.x, y: at.y } : screen.getCursorScreenPoint();
  const area = screen.getDisplayNearestPoint(pt).workArea;
  const W = Math.min(480, area.width - 16), H = Math.min(640, area.height - 24);
  const x = Math.round(area.x + (area.width - W) / 2), y = area.y + 12;
  if (!clipPopWin || clipPopWin.isDestroyed()) {
    // Acrylic — размытие того, что под окном (Windows 11); страница полупрозрачная
    const acrylic = process.platform === 'win32' && Number(os.release().split('.')[2] || 0) >= 22621;
    clipPopWin = new BrowserWindow({
      width: W, height: H, x, y, frame: false, resizable: false, minimizable: false, maximizable: false,
      ...(acrylic ? { backgroundMaterial: 'acrylic', backgroundColor: '#00000000' } : { transparent: true }),
      skipTaskbar: true, alwaysOnTop: true, show: false, title: 'Буфер обмена — OmniSliv', icon: ICON, webPreferences: prefs(),
    });
    clipPopWin.setAlwaysOnTop(true, 'pop-up-menu');
    clipPopWin.loadFile(path.join(RENDERER, 'clip-popup.html'), { query: { hwnd: String(at?.hwnd || 0) } });
    clipPopWin.on('blur', () => { if (clipPopWin && !clipPopWin.isDestroyed()) clipPopWin.hide(); });
    clipPopWin.on('closed', () => (clipPopWin = null));
    clipPopWin.webContents.setWindowOpenHandler(() => ({ action: 'deny' }));
    clipPopWin.once('ready-to-show', () => { clipPopWin.show(); clipPopWin.focus(); });
    return;
  }
  clipPopWin.setBounds({ x, y, width: W, height: H });
  clipPopWin.webContents.send('clippop:show', at?.hwnd || 0);
  clipPopWin.show();
  clipPopWin.focus();
}

// ---------------------------------------------------------------- перевод с экрана
// Окно с переводом выделенной области: рядом с ней, поверх всех окон. В живом режиме окно исключено из снимков
// экрана (setContentProtection), чтобы не попасть в свою же область и не переводить само себя.
const ocrWindows = new Set();
function openOcrWindow(r) {
  if (!r || r.width < 8 || r.height < 8) return;
  const phys = process.platform === 'win32' ? screen.dipToScreenRect(null, r) : r;
  const area = screen.getDisplayMatching(r).workArea;
  const width = Math.max(360, Math.min(560, Math.round(r.width)));
  const height = r.live ? 220 : 260;
  // ниже области, если не влезает — выше, иначе справа
  let x = Math.round(r.x), y = Math.round(r.y + r.height + 8);
  if (y + height > area.y + area.height) y = Math.round(r.y - height - 8);
  if (y < area.y) { y = Math.round(r.y); x = Math.round(r.x + r.width + 8); }
  x = Math.max(area.x, Math.min(x, area.x + area.width - width));
  y = Math.max(area.y, Math.min(y, area.y + area.height - height));
  const win = new BrowserWindow({
    x, y, width, height, minWidth: 300, minHeight: 140,
    frame: false, alwaysOnTop: true, skipTaskbar: false, show: false, resizable: true,
    title: r.live ? 'Живой перевод — OmniSliv' : 'Перевод с экрана — OmniSliv',
    icon: ICON, backgroundColor: isDark() ? '#12141b' : '#f4f5f9', webPreferences: prefs(),
  });
  win.setAlwaysOnTop(true, 'screen-saver');
  if (r.live) try { win.setContentProtection(true); } catch {}
  if (process.platform === 'win32') win.setAppDetails({ appId: APP_ID });
  win.loadFile(path.join(RENDERER, 'ocr.html'), { query: { x: String(phys.x), y: String(phys.y), w: String(phys.width), h: String(phys.height), live: r.live ? '1' : '' } });
  win.once('ready-to-show', () => win.showInactive());
  win.webContents.setWindowOpenHandler(() => ({ action: 'deny' }));
  ocrWindows.add(win);
  win.on('closed', () => ocrWindows.delete(win));
}

// ---------------------------------------------------------------- отдельные окна модулей (калькулятор, буфер и др.)
const standaloneWindows = new Map();

const STANDALONE_TITLES = {
  calculator: 'Калькулятор',
  clipboard: 'Буфер обмена',
  explorer: 'Проводник',
  notes: 'Заметки',
  player: 'Плеер',
  audio: 'Аудио-студия',
  downloader: 'Загрузчик медиа',
  settings: 'Настройки',
  clock: 'Умные часы',
  weather: 'Погода',
  currency: 'Валюты',
  system: 'Компьютер',
  projects: 'Проекты',
  board: 'Доска',
  viewer: 'Открытие файлов',
  messenger: 'Мессенджер',
  translator: 'Переводчик',
};

function getStandaloneBounds(module) {
  switch (module) {
    case 'calculator':
      return { width: 480, height: 700, minWidth: 380, minHeight: 560 };
    case 'clipboard':
      return { width: 820, height: 660, minWidth: 520, minHeight: 440 };
    case 'notes':
      return { width: 900, height: 660, minWidth: 600, minHeight: 450 };
    case 'explorer':
      return { width: 980, height: 680, minWidth: 640, minHeight: 460 };
    case 'player':
      return { width: 760, height: 580, minWidth: 500, minHeight: 400 };
    case 'downloader':
      return { width: 740, height: 600, minWidth: 500, minHeight: 400 };
    case 'audio':
      return { width: 860, height: 640, minWidth: 560, minHeight: 440 };
    case 'settings':
      return { width: 920, height: 700, minWidth: 600, minHeight: 480 };
    case 'messenger':
      return { width: 1000, height: 720, minWidth: 720, minHeight: 480 };
    case 'translator':
      return { width: 860, height: 600, minWidth: 520, minHeight: 420 };
    default:
      return { width: 880, height: 660, minWidth: 540, minHeight: 420 };
  }
}

function openStandalone(module = 'calculator') {
  if (module === 'messenger') return false;
  if (standaloneWindows.has(module)) {
    const w = standaloneWindows.get(module);
    if (!w.isDestroyed()) {
      if (w.isMinimized()) w.restore();
      w.show();
      w.focus();
      return;
    }
  }

  const bounds = getStandaloneBounds(module);
  const modTitle = STANDALONE_TITLES[module] || (module.charAt(0).toUpperCase() + module.slice(1));

  const win = new BrowserWindow({
    ...bounds,
    show: false,
    title: `${modTitle} — OmniSliv`,
    icon: ICON,
    backgroundColor: isDark() ? '#0e1016' : '#f4f5f9',
    titleBarStyle: 'hidden',
    titleBarOverlay: overlayColors(),
    webPreferences: prefs(),
  });

  if (process.platform === 'win32') win.setAppDetails({ appId: APP_ID });
  win.loadFile(path.join(RENDERER, 'standalone.html'), { query: { module } });
  win.once('ready-to-show', () => win.show());
  win.on('closed', () => standaloneWindows.delete(module));
  win.webContents.setWindowOpenHandler(() => ({ action: 'deny' }));
  standaloneWindows.set(module, win);
}

// Где открыть модуль по клавише/действию: выбор из «Настройки → Окна модулей» (settings.windows),
// по умолчанию для клавиш — отдельное окно (как было всегда).
function openModuleFromKey(module) {
  if (settings?.windows?.[module] === 'main') showMain(module);
  else openStandalone(module);
}

function executeRemap(action, target) {
  switch (action) {
    case 'calc':
      openModuleFromKey('calculator');
      break;
    case 'clipboard':
      // как Win+V: окно у текстового курсора; если в «Окнах модулей» выбрано другое — туда
      if (settings?.windows?.clipboard) openModuleFromKey('clipboard');
      else openClipPopup();
      break;
    case 'explorer':
      openModuleFromKey('explorer');
      break;
    case 'notes':
      openModuleFromKey('notes');
      break;
    case 'player':
      openModuleFromKey('player');
      break;
    case 'audio':
      showMain('audio');
      break;
    case 'mouse':
      toggleMouseHud();
      break;
    case 'recorder':
      backend.request('/api/recorder/toggle', { method: 'POST' }).catch(() => {});
      break;
    case 'winsnip':
      // выделение области Windows («Ножницы»): снимок попадает в буфер обмена
      shell.openExternal('ms-screenclip:').catch(() => {});
      break;
    case 'marker':
      openOverlay('marker');
      break;
    case 'custom':
      if (target) {
        shell.openPath(target).catch(() => {});
      }
      break;
    case 'block':
      break;
    default:
      if (action) openModuleFromKey(action);
      break;
  }
}

// ---------------------------------------------------------------- события бэкенда
function connectEvents() {
  if (typeof WebSocket === 'undefined') return;
  const ws = new WebSocket(`ws://127.0.0.1:${backend.port}/ws?token=${backend.token}`);
  ws.onmessage = (m) => {
    try {
      handleEvent(JSON.parse(m.data));
    } catch (e) {
      console.error('event', e);
    }
  };
  ws.onclose = () => setTimeout(connectEvents, 1500);
  ws.onerror = () => {};
}

function handleEvent({ type, data }) {
  switch (type) {
    case 'notify':
      if (data?.extra?.code && settings.mail?.autoCopyCode !== false) clipboard.writeText(String(data.extra.code));
      notify(data);
      break;
    case 'ring':
      openRing(data?.title || 'OmniSliv', data?.body || '');
      break;
    case 'msg.call':
      if (data?.ev === 'open') openCallWindow(!!data.call?.outgoing);
      break;
    case 'hotkey':
      HOTKEY_ACTIONS[data?.id]?.();
      break;
    case 'ui.action':
      uiAction(String(data?.value || ''), data?.args);
      break;
    case 'system.remap':
      executeRemap(data?.action, data?.target);
      break;
    case 'desk.mouse':
      deskMouse(data || {});
      break;
    case 'clipboard.write': // Linux: бэкенд просит положить запись в буфер
      linuxClipboard.write(data);
      break;
    case 'hotkeys.extra': // Linux: изменились сочетания модулей — перерегистрировать
      hotkeyExtras = Array.isArray(data) ? data : [];
      registerHotkeys();
      break;
    case 'awake.changed':
      awakeState = data || { enabled: false };
      rebuildTray();
      break;
    case 'audio.voice':
      audioTray.voice = data;
      rebuildTraySoon();
      break;
    case 'audio.preset':
      loadAudioTray();
      break;
    case 'streamer.changed': {
      const was = !!streamerState.active;
      streamerState = data || { active: false };
      applyMaterial();
  applyKeySound();
  applyStreamerWindows();
      if (was !== !!streamerState.active) rebuildTray();
      break;
    }
    case 'workspace.changed':
      loadWorkspaces();
      break;
    case 'media.state': {
      mediaState = data;
      const t = data?.sources?.find((s) => s.id === data.target);
      const key = JSON.stringify([data?.target, data?.mode, t?.title, t?.artist, t?.playing, (data?.sources || []).map((s) => `${s.id}:${s.playing}:${s.title}`)]);
      if (key !== mediaTrayKey) {
        mediaTrayKey = key;
        rebuildTraySoon();
      }
      break;
    }
    case 'media.volume': {
      mediaVolume = data;
      const v = data?.sources?.[data?.target];
      const key = v ? `${v.scope}:${Math.round(v.volume / 5)}:${v.muted}` : '';
      if (key !== mediaVolKey) {
        mediaVolKey = key;
        rebuildTraySoon();
      }
      break;
    }
    case 'media.osd':
      if (!data?.busy) showOsd(data);
      break;
    case 'clicker.state': {
      // трей перестраиваем только при смене режима, а не на каждый клик
      const changed = data?.running !== clickerState.running || !!data?.recording !== !!clickerState.recording;
      clickerState = data || {};
      if (changed) rebuildTray();
      break;
    }
  }
}

function notify(data) {
  // Текст, отправленный с телефона (передача по QR), сразу в буфер обмена — за ним его и отправляли.
  if (data?.extra?.shareText) clipboard.writeText(String(data.extra.shareText));
  const focused = mainWin && mainWin.isFocused();
  if (settings.notifications === false || focused || !Notification.isSupported()) return;
  if (data?.extra?.giveaway && process.platform === 'win32') return giveawayToast(data);
  // Режим стримера: коды, адреса и пути не показываем во всплывающем уведомлении — его видно в трансляции.
  if (streamerState.active && settings.streamer?.maskNotify !== false && (data?.extra?.code || looksSecret(`${data?.title || ''} ${data?.body || ''}`))) {
    data = { ...data, title: looksSecret(data?.title || '') ? 'OmniSliv' : data.title, body: 'Содержимое скрыто — включён режим стримера' };
  }
  // Сообщение в мессенджере — в значке уведомления аватарка отправителя (png/jpeg; webp Windows не покажет — тогда значок OmniDesk)
  let nIcon = ICON_PNG;
  if (data?.extra?.im && typeof data.extra.avatar === 'string' && /^data:image\/(png|jpeg);base64,/.test(data.extra.avatar)) {
    try { const img = nativeImage.createFromDataURL(data.extra.avatar); if (!img.isEmpty()) nIcon = img.resize({ width: 96, height: 96, quality: 'best' }); } catch { }
  }
  const n = new Notification({ title: data.title || 'OmniSliv', body: data.body || '', icon: nIcon, silent: settings.notify?.sound === false });
  n.on('click', () => (data.extra?.call && callWin && !callWin.isDestroyed() ? focusCallWindow() : data.extra?.sharePath ? shell.showItemInFolder(data.extra.sharePath) : data.module === 'clicker' ? openClicker() : showMain(data.module, data.extra?.chat ? { chat: data.extra.chat } : undefined)));
  n.show();
}

// Похоже на секрет: код подтверждения, e-mail, путь к файлу или ключ (та же проверка — в renderer/js/streamer.js).
function looksSecret(text) {
  const t = String(text || '');
  return /(?<![\d.,:\/-])\d{4,8}(?![\d.,:\/-])/.test(t)
    || /(?<![A-Za-z0-9])(?=[A-Z0-9]*\d)(?=[A-Z0-9]*[A-Z])[A-Z0-9]{5,10}(?![A-Za-z0-9])/.test(t)
    || /[\w.+-]+@[\w-]+\.[\w.]+/.test(t) || /(?<![A-Za-z])[A-Za-z]:[\\/]|\\\\[\w.-]+\\/.test(t)
    || /(код|code|парол|password|token|токен|ключ подтв)/i.test(t)
    || /(?<![\d.])(?:\d{1,3}\.){3}\d{1,3}(?![\d.])|(?:[0-9a-f]{1,4}:){1,6}:[0-9a-f]|AIza[\w-]{30,}|\bsk-[\w-]{20,}|\bgb1:/i.test(t);
}

// Окна OmniDesk целиком убираются из захвата экрана (WDA_EXCLUDEFROMCAPTURE), пока включён режим стримера
// и стоит галочка hideWindows. Прицел живёт по своей настройке hideCapture.
function applyStreamerWindows() {
  const hide = !!streamerState.active && !!settings.streamer?.hideWindows;
  for (const w of BrowserWindow.getAllWindows()) {
    if (w === xhWin || w.isDestroyed()) continue;
    try {
      w.setContentProtection(hide);
    } catch {}
  }
}

// Раздача бесплатной игры: уведомление Windows с обложкой и кнопкой «Забрать» (открывает страницу магазина).
const xmlEsc = (s) => String(s ?? '').replace(/[<>&"']/g, (c) => ({ '<': '&lt;', '>': '&gt;', '&': '&amp;', '"': '&quot;', "'": '&apos;' })[c]);
function giveawayToast(data) {
  const { url, image } = data.extra;
  const img = (p, placement) => (p && fs.existsSync(p) ? `<image placement="${placement}" src="${xmlEsc(pathToFileURL(p).href)}"/>` : '');
  const safeUrl = /^https?:\/\//.test(url || '') ? url : null;
  const toastXml = `<toast launch="omnidesk-giveaways" activationType="foreground">
  <visual><binding template="ToastGeneric">
    <text>${xmlEsc(data.title)}</text><text>${xmlEsc(data.body)}</text>
    ${img(image, 'hero')}${img(ICON_PNG, 'appLogoOverride')}
  </binding></visual>
  <actions>
    ${safeUrl ? `<action content="Забрать" activationType="protocol" arguments="${xmlEsc(safeUrl)}"/>` : ''}
    <action content="Все раздачи" activationType="foreground" arguments="omnidesk-giveaways"/>
  </actions>
</toast>`;
  try {
    const n = new Notification({ toastXml });
    n.on('click', () => showMain('giveaways'));
    n.on('failed', (_e, err) => console.error('toast', err));
    n.show();
  } catch (e) {
    console.error('toast', e);
    const n = new Notification({ title: data.title, body: data.body, icon: ICON_PNG });
    n.on('click', () => (safeUrl ? shell.openExternal(safeUrl) : showMain('giveaways')));
    n.show();
  }
}

// ---------------------------------------------------------------- «Сейчас играет»: подсказка на экране
// Маленькое окно внизу экрана после горячей клавиши: не забирает фокус и пропускает клики.
let osdWin = null;
let osdTimer = null;
function showOsd(data) {
  const d = screen.getDisplayNearestPoint(screen.getCursorScreenPoint());
  const w = 460, hgt = 128;
  const bounds = { x: Math.round(d.workArea.x + (d.workArea.width - w) / 2), y: Math.round(d.workArea.y + d.workArea.height - hgt - 56), width: w, height: hgt };
  if (!osdWin || osdWin.isDestroyed()) {
    osdWin = new BrowserWindow({
      ...bounds, frame: false, transparent: true, resizable: false, movable: false, skipTaskbar: true, alwaysOnTop: true,
      focusable: false, show: false, hasShadow: false, minimizable: false, maximizable: false, webPreferences: prefs(),
    });
    osdWin.setAlwaysOnTop(true, 'screen-saver');
    osdWin.setIgnoreMouseEvents(true);
    toolWin(osdWin);
    osdWin.loadFile(path.join(RENDERER, 'widget.html'), { query: { type: 'osd', id: 'osd', opts: JSON.stringify({ data }) } });
    osdWin.once('ready-to-show', () => osdWin?.showInactive());
    osdWin.on('closed', () => (osdWin = null));
  } else {
    osdWin.setBounds(bounds);
    osdWin.webContents.send('widget:opts', { data });
    osdWin.showInactive();
  }
  clearTimeout(osdTimer);
  osdTimer = setTimeout(() => osdWin && !osdWin.isDestroyed() && osdWin.hide(), 2800);
}

const mediaPost = (p, body) => backend.request(p, { method: 'POST', body: body ?? {} }).catch((e) => console.error('media', e.message));
async function patchMediaSettings(patch) {
  try {
    settings = await backend.request('/api/settings', { method: 'PATCH', body: { media: patch } });
    rebuildTray();
  } catch (e) {
    console.error('media settings', e.message);
  }
}

function mediaTrayMenu() {
  if (settings.media?.tray === false) return [];
  const st = mediaState;
  const srcs = st?.sources || [];
  const t = srcs.find((s) => s.id === st?.target);
  const trim = (s, n = 46) => (s && s.length > n ? s.slice(0, n - 1) + '…' : s || '');
  const amp = (s) => String(s).replace(/&/g, '&&'); // & в меню Windows — подчёркивание
  const label = t ? `♪ ${amp(trim([t.title, t.artist].filter(Boolean).join(' — ') || t.name))}` : 'Сейчас играет';
  return [{
    label,
    submenu: [
      { label: t ? amp(`${t.name}: ${t.playing ? 'играет' : 'на паузе'}`) : 'Ничего не играет', enabled: false },
      { label: t?.playing ? 'Пауза' : 'Воспроизвести', enabled: !!t, click: () => mediaPost('/api/media/cmd', { cmd: 'toggle' }) },
      { label: 'Следующий трек', enabled: !!t?.canNext, click: () => mediaPost('/api/media/cmd', { cmd: 'next' }) },
      { label: 'Предыдущий трек', enabled: !!t?.canPrev, click: () => mediaPost('/api/media/cmd', { cmd: 'prev' }) },
      ...mediaVolumeMenu(t),
      { type: 'separator' },
      {
        label: 'Управлять приложением',
        enabled: srcs.length > 0,
        submenu: srcs.length ? srcs.map((s) => ({ label: amp(`${s.name}${s.title ? ` — ${trim(s.title, 34)}` : ''}`), type: 'radio', checked: s.id === st.target, click: () => mediaPost('/api/media/select', { id: s.id }) })) : [{ label: '—', enabled: false }],
      },
      {
        label: 'Кем управлять',
        submenu: [['smart', 'Умный выбор (последнее игравшее)'], ['pinned', 'Закреплённое приложение'], ['priority', 'По приоритету'], ['system', 'Как в Windows']]
          .map(([v, l]) => ({ label: l, type: 'radio', checked: (st?.mode || 'smart') === v, click: () => patchMediaSettings({ mode: v }) })),
      },
      { type: 'separator' },
      { label: 'Виджет на рабочий стол', click: () => openWidget('player', {}) },
      { label: 'Открыть «Сейчас играет»…', click: () => showMain('player', { tab: 'now' }) },
    ],
  }];
}

// Громкость выбранного приложения (как в микшере Windows; если своего звука нет — общая).
function mediaVolumeMenu(t) {
  const v = t && mediaVolume?.sources?.[t.id];
  if (!v || v.scope === 'none') return [];
  const step = mediaVolume?.step || 5;
  const what = v.scope === 'master' ? 'Общая громкость' : 'Громкость';
  const set = (body) => mediaPost('/api/media/volume', { id: t.id, ...body });
  return [
    { type: 'separator' },
    { label: `${what}: ${v.muted ? 'без звука' : `${v.volume}%`}`, enabled: false },
    { label: `Громче (+${step}%)`, enabled: v.volume < 100 || v.muted, click: () => set({ delta: step }) },
    { label: `Тише (−${step}%)`, enabled: v.volume > 0, click: () => set({ delta: -step }) },
    { label: 'Без звука', type: 'checkbox', checked: !!v.muted, click: () => set({ toggleMute: true }) },
  ];
}

function uiAction(value, args) {
  const [kind, arg] = value.split(':');
  if (kind === 'gb') booster.action(arg, args);
  else if (kind === 'module') showMain(arg, args ? { args } : undefined);
  else if (kind === 'widget') openWidget(arg, args ? { args } : {});
  else if (kind === 'palette') togglePalette();
  else if (kind === 'clicker') openClicker(arg);
  else if (['picker', 'ruler', 'marker'].includes(kind)) openOverlay(kind);
  else if (kind === 'crosshair') arg === 'next' ? nextCrosshair() : toggleCrosshair();
}

// ---------------------------------------------------------------- прицел поверх экрана
// Маленькое прозрачное окно поверх всего (уровень screen-saver), сквозь него проходят клики и оно не берёт фокус —
// игра не сворачивается. Центр экрана считаем в физических пикселях и сообщаем окну, где он внутри него:
// при любом масштабе Windows прицел встаёт ровно на центральный пиксель.
let xhWin = null;
let xhReady = false;
let xhSize = 64; // нужный размер окна, физические px (сообщает само окно по виду прицела)
let xhPreview = null; // вид, который сейчас крутят в настройках (ещё не сохранён)
let xhCenter = null;
const xhConf = () => settings.crosshair || {};
function xhProfile() {
  const c = xhConf();
  const list = c.profiles || [];
  return list.find((p) => p.id === c.active) || list[0] || null;
}
function xhDisplay() {
  const id = String(xhConf().display || '');
  return (id && screen.getAllDisplays().find((d) => String(d.id) === id)) || screen.getPrimaryDisplay();
}
const physRect = (win, r) => (process.platform === 'win32' ? screen.dipToScreenRect(win, r) : r);

function applyCrosshair() {
  const c = xhConf();
  if (!c.enabled) {
    if (xhWin && !xhWin.isDestroyed()) xhWin.hide();
    return;
  }
  if (!xhWin || xhWin.isDestroyed()) return createCrosshair();
  xhWin.setContentProtection(!!c.hideCapture);
  placeCrosshair();
  sendCrosshair();
  if (xhReady && !xhWin.isVisible()) xhWin.showInactive();
  xhTop();
}

function createCrosshair() {
  xhReady = false;
  xhWin = new BrowserWindow({
    width: 64, height: 64, frame: false, transparent: true, resizable: false, movable: false, focusable: false, skipTaskbar: true,
    alwaysOnTop: true, show: false, hasShadow: false, minimizable: false, maximizable: false, fullscreenable: false, title: 'OmniSliv Crosshair',
    webPreferences: { ...prefs(), backgroundThrottling: false },
  });
  xhWin.setAlwaysOnTop(true, 'screen-saver');
  xhWin.setIgnoreMouseEvents(true);
  toolWin(xhWin);
  xhWin.setContentProtection(!!xhConf().hideCapture);
  xhWin.loadFile(path.join(RENDERER, 'crosshair.html'));
  xhWin.on('closed', () => { xhWin = null; xhReady = false; });
}

function placeCrosshair() {
  if (!xhWin || xhWin.isDestroyed()) return;
  const c = xhConf();
  const d = xhDisplay();
  const sc = d.scaleFactor || 1;
  const P = physRect(null, d.bounds);
  const cx = P.x + Math.floor(P.width / 2) + Math.round(Number(c.offsetX) || 0);
  const cy = P.y + Math.floor(P.height / 2) + Math.round(Number(c.offsetY) || 0);
  const s = Math.max(8, Math.ceil(xhSize / sc / 4) * 4); // DIP, кратно 4 — целое число физических пикселей на 125/150/175%
  xhWin.setBounds({
    x: d.bounds.x + Math.round((cx - P.x) / sc - s / 2),
    y: d.bounds.y + Math.round((cy - P.y) / sc - s / 2),
    width: s,
    height: s,
  });
  // где на самом деле оказалось окно (после округлений Windows) — от этого считаем центр внутри
  const W = physRect(xhWin, xhWin.getBounds());
  xhCenter = { x: cx - W.x, y: cy - W.y };
}

function sendCrosshair() {
  if (!xhWin || xhWin.isDestroyed() || !xhReady) return;
  xhWin.webContents.send('crosshair:style', { style: xhPreview || xhProfile()?.style || {}, center: xhCenter });
}

// Другие окна «поверх всех» (оверлеи игр, Discord) могут встать выше — возвращаем прицел наверх, не активируя.
function xhTop() {
  if (!xhWin || xhWin.isDestroyed() || !xhWin.isVisible()) return;
  try {
    winz.topmost(hwndOf(xhWin));
  } catch {
    xhWin.setAlwaysOnTop(true, 'screen-saver');
  }
}
setInterval(xhTop, 1500);

async function patchCrosshair(patch) {
  try {
    settings = await backend.request('/api/settings', { method: 'PATCH', body: { crosshair: patch } });
    xhPreview = null;
    applyCrosshair();
    rebuildTray();
  } catch (e) {
    console.error('crosshair settings', e.message);
  }
}
const toggleCrosshair = () => patchCrosshair({ enabled: !xhConf().enabled });
function nextCrosshair(step = 1) {
  const list = xhConf().profiles || [];
  if (!list.length) return toggleCrosshair();
  const i = Math.max(0, list.findIndex((p) => p.id === xhProfile()?.id));
  patchCrosshair({ active: list[(i + step + list.length) % list.length].id, enabled: true });
}

function crosshairTrayMenu() {
  const c = xhConf();
  const hk = settings.hotkeys || {};
  const list = c.profiles || [];
  return [{
    label: 'Прицел',
    submenu: [
      { label: 'Показать прицел', type: 'checkbox', checked: !!c.enabled, accelerator: toElectron(hk.crosshair), registerAccelerator: false, click: toggleCrosshair },
      ...(list.length ? [{ type: 'separator' }] : []),
      ...list.slice(0, 20).map((p) => ({ label: String(p.name || 'Прицел').replace(/&/g, '&&'), type: 'radio', checked: p.id === xhProfile()?.id, click: () => patchCrosshair({ active: p.id, enabled: true }) })),
      { type: 'separator' },
      { label: 'Настроить прицел…', click: () => showMain('crosshair') },
    ],
  }];
}

// ---------------------------------------------------------------- сигнал будильника/таймера
function openRing(title, body) {
  const wa = screen.getPrimaryDisplay().workArea;
  const w = 380;
  const h = 190;
  const offset = rings.size * (h + 12);
  const win = new BrowserWindow({
    x: wa.x + wa.width - w - 20,
    y: Math.max(wa.y, wa.y + wa.height - h - 20 - offset),
    width: w,
    height: h,
    frame: false,
    transparent: true,
    resizable: false,
    skipTaskbar: false,
    alwaysOnTop: true,
    show: false,
    webPreferences: prefs(),
  });
  win.setAlwaysOnTop(true, 'screen-saver');
  win.loadFile(path.join(RENDERER, 'widget.html'), { query: { type: 'ring', id: 'ring', opts: JSON.stringify({ title, body }) } });
  win.once('ready-to-show', () => win.show());
  rings.add(win);
  win.on('closed', () => rings.delete(win));
}

// ---------------------------------------------------------------- звонки мессенджера
// Окно звонка (renderer/call.html) живёт отдельно от главного: входящий звонок приходит, даже если главное окно свёрнуто
// или убрано в трей. Сначала это плашка поверх всех окон в углу экрана (фокус не забирает — вдруг человек в игре),
// после ответа — обычное окно с видео (call:mode).
let callWin = null;
function openCallWindow(outgoing) {
  if (callWin && !callWin.isDestroyed()) { if (outgoing) focusCallWindow(); return; }
  const wa = screen.getDisplayNearestPoint(screen.getCursorScreenPoint()).workArea;
  const w = 360, h = 540;
  callWin = new BrowserWindow({
    x: wa.x + wa.width - w - 20, y: wa.y + wa.height - h - 20, width: w, height: h, minWidth: 320, minHeight: 440,
    frame: false, resizable: true, maximizable: true, show: false, alwaysOnTop: true,
    title: 'Звонок — OmniSliv', icon: ICON, backgroundColor: '#0d0f15',
    webPreferences: { ...prefs(), backgroundThrottling: false, autoplayPolicy: 'no-user-gesture-required' },
  });
  callWin.setAlwaysOnTop(true, 'pop-up-menu');
  if (process.platform === 'win32') callWin.setAppDetails({ appId: APP_ID });
  callWin.loadFile(path.join(RENDERER, 'call.html'));
  callWin.once('ready-to-show', () => {
    if (outgoing) { callWin.show(); callWin.focus(); } else { callWin.showInactive(); callWin.flashFrame(true); }
  });
  callWin.webContents.setWindowOpenHandler(() => ({ action: 'deny' }));
  callWin.webContents.on('will-navigate', (e) => e.preventDefault());
  callWin.on('closed', () => (callWin = null));
}

function focusCallWindow() {
  if (!callWin || callWin.isDestroyed()) return false;
  if (callWin.isMinimized()) callWin.restore();
  callWin.show();
  callWin.focus();
  callWin.flashFrame(false);
  return true;
}

// compact — плашка в углу поверх окон (звонит / вызов), full — обычное окно разговора
function setCallMode(mode) {
  if (!callWin || callWin.isDestroyed()) return;
  const wa = screen.getDisplayMatching(callWin.getBounds()).workArea;
  if (callWin.isFullScreen()) callWin.setFullScreen(false);
  if (mode === 'full') {
    const w = Math.min(980, wa.width - 40), h = Math.min(660, wa.height - 40);
    callWin.setAlwaysOnTop(false);
    callWin.setMinimumSize(520, 420);
    callWin.setBounds({ x: Math.round(wa.x + (wa.width - w) / 2), y: Math.round(wa.y + (wa.height - h) / 2), width: w, height: h }, true);
  } else {
    const w = 360, h = 540;
    callWin.setMinimumSize(320, 440);
    callWin.setAlwaysOnTop(true, 'pop-up-menu');
    callWin.setBounds({ x: wa.x + wa.width - w - 20, y: wa.y + wa.height - h - 20, width: w, height: h }, true);
  }
}

// ---------------------------------------------------------------- виджеты рабочего стола
function openWidget(type, opts = {}, saved) {
  const def = WIDGETS[type];
  if (!def) return;
  const id = saved?.id || `${type}-${Date.now().toString(36)}`;
  if (widgets.has(id)) {
    widgets.get(id).win.show();
    return id;
  }
  const wa = screen.getPrimaryDisplay().workArea;
  const bounds = saved?.bounds || {
    x: wa.x + wa.width - def.w - 24 - (widgets.size % 4) * 30,
    y: wa.y + 24 + (widgets.size % 4) * 30,
    width: def.w,
    height: def.h,
  };
  // Слой: по умолчанию — на рабочем столе над ярлыками; «поверх всего» — только если выбрал пользователь.
  // Старые сохранения: «поверх всех» стояло по умолчанию — переносим на рабочий стол; явный выбор
  // «даже над полноэкранными» оставляем.
  const layer = saved?.layer || (saved?.level === 'screen-saver' ? 'top-full' : 'desktop');
  const win = new BrowserWindow({
    ...bounds,
    minWidth: def.bare ? 40 : 160,
    minHeight: def.bare ? 30 : 90,
    frame: false,
    transparent: true,
    resizable: !def.bare,
    skipTaskbar: true,
    alwaysOnTop: false,
    minimizable: false,
    maximizable: false,
    hasShadow: false,
    show: false,
    title: def.title,
    webPreferences: prefs(),
  });
  const entry = { win, type, opts: saved?.opts || opts, layer, opacity: saved?.opacity || 1, dock: saved?.dock || 'none', locked: !!saved?.locked, bar: saved?.bar !== false };
  if (entry.opacity < 1) win.setOpacity(entry.opacity);
  // виджет — только картинка на рабочем столе: ни панели задач, ни её превью, ни Alt+Tab
  toolWin(win);
  applyLock(entry);
  win.loadFile(path.join(RENDERER, 'widget.html'), { query: { type, id, opts: JSON.stringify(entry.opts), st: JSON.stringify(widgetState(entry)) } });
  win.once('ready-to-show', () => {
    win.showInactive();
    toolWin(win);
    applyLayer(entry);
  });
  // После клика по виджету на рабочем столе возвращаем его на место относительно ярлыков.
  win.on('blur', () => keepLayer(entry));
  widgets.set(id, entry);
  const save = debounce(saveWidgets, 600);
  // Отпустили после перетаскивания: у края экрана — прилипает (и закрепляется у этого края).
  win.on('moved', () => {
    if (entry.fitting) return;
    entry.dock = snapSide(widgetBounds(entry));
    if (entry.dock !== 'none') applyDock(entry);
    save();
  });
  win.on('resized', save);
  win.on('closed', () => {
    widgets.delete(id);
    if (entry.layer === 'below') syncDeskInput();
    // виджет из слоя обоев закрылся — перерисовать обои, иначе на его месте останется чёрный прямоугольник
    if (entry.layer === 'below') backend.request('/api/desk/repaint', { method: 'POST' }).catch(() => {});
    if (!quitting) saveWidgets();
  });
  if (!saved) saveWidgets();
  return id;
}

// ---------------------------------------------------------------- края экрана для виджетов
const DOCK_MARGIN = 8;
const SNAP = 28;
const DOCKS = [
  ['none', 'Свободно'], ['top-left', 'Слева сверху'], ['top', 'Сверху по центру'], ['top-right', 'Справа сверху'],
  ['left', 'Слева по центру'], ['right', 'Справа по центру'], ['bottom-left', 'Слева снизу'], ['bottom', 'Снизу по центру'], ['bottom-right', 'Справа снизу'],
];

// К какому краю/углу близко окно (в пределах SNAP пикселей от рабочей области монитора).
function snapSide(b) {
  const wa = screen.getDisplayMatching(b).workArea;
  const l = Math.abs(b.x - wa.x) < SNAP, r = Math.abs(wa.x + wa.width - (b.x + b.width)) < SNAP;
  const t = Math.abs(b.y - wa.y) < SNAP, bt = Math.abs(wa.y + wa.height - (b.y + b.height)) < SNAP;
  const v = t ? 'top' : bt ? 'bottom' : '';
  const hz = l ? 'left' : r ? 'right' : '';
  return v && hz ? `${v}-${hz}` : v || hz || 'none';
}

// ---------------------------------------------------------------- слои виджетов
const LAYERS = [
  ['below', 'Под ярлыками (в обоях)'],
  ['desktop', 'Над ярлыками (на рабочем столе)'],
  ['top', 'Поверх всех окон'],
  ['top-full', 'Поверх всего, даже полноэкранных'],
];
const hwndOf = (win) => {
  const b = win.getNativeWindowHandle();
  return Number(b.length >= 8 ? b.readBigUInt64LE(0) : b.readUInt32LE(0));
};
const deskCall = (p, entry, extra = {}) => (entry.win.isDestroyed() ? Promise.resolve()
  : backend.request(p, { method: 'POST', body: { hwnd: hwndOf(entry.win), ...extra } }).catch((e) => console.error('desk', p, e.message)));

// Слой окна: обои / рабочий стол — через C# бэкенд (WinAPI), «поверх» — средствами Electron.
async function applyLayer(entry) {
  const { win, layer } = entry;
  if (win.isDestroyed()) return;
  const before = widgetBounds(entry); // экранные координаты — до встраивания
  const top = layer === 'top' || layer === 'top-full';
  win.setAlwaysOnTop(top, layer === 'top-full' ? 'screen-saver' : 'floating');
  // на рабочем столе «голые» виджеты не забирают фокус — клик не поднимает их над окнами
  if (WIDGETS[entry.type]?.bare) win.setFocusable(top);
  const r = await deskCall('/api/desk/layer', entry, { layer: top ? 'normal' : layer });
  // дочерним окно становится только на Windows 11 24H2+ — тогда его координаты ведёт бэкенд
  entry.belowChild = !!r?.child;
  if (r?.icons) deskHost = { icons: r.icons, progman: r.progman };
  if (entry.belowChild) placeWidget(entry, before);
  else keepLayer(entry);
  toolWin(win);
  sendBackdrop(entry);
  sendState(entry);
  syncDeskInput();
}

// Служебное окно (WS_EX_TOOLWINDOW): Windows не показывает его на панели задач, в превью и в Alt+Tab / Win+Tab.
function toolWin(win) {
  if (process.platform !== 'win32' || win.isDestroyed()) return;
  try {
    winz.toolWindow(hwndOf(win));
  } catch (e) {
    console.error('toolWindow', e.message);
  }
}

const widgetState = (e) => ({ layer: e.layer, locked: !!e.locked, bar: e.bar !== false, dock: e.dock || 'none' });
const sendState = (e) => !e.win.isDestroyed() && e.win.webContents.send('widget:state', widgetState(e));
// Закреплённый виджет не двигается и не меняет размер (ни мышью, ни прилипанием к краю при перетаскивании).
function applyLock(entry) {
  const { win } = entry;
  if (win.isDestroyed()) return;
  win.setMovable(!entry.locked);
  win.setResizable(!entry.locked && !WIDGETS[entry.type]?.bare);
}

// ---------------------------------------------------------------- мышь для виджетов «под ярлыками»
// Окно в слое обоев клики не получает — их перехватывает бэкенд (только над виджетом, не над значком и не под окном
// программы) и присылает событием desk.mouse; здесь передаём странице виджета как обычную мышь.
const syncDeskInput = debounce(() => {
  const hwnds = [...widgets.values()].filter((w) => w.layer === 'below' && w.belowChild && !w.win.isDestroyed()).map((w) => hwndOf(w.win));
  backend.request('/api/desk/input', { method: 'POST', body: { hwnds } }).catch((e) => console.error('desk input', e.message));
}, 150);

function deskMouse({ hwnd, kind, button, x, y, delta }) {
  const entry = [...widgets.values()].find((w) => !w.win.isDestroyed() && hwndOf(w.win) === hwnd);
  if (!entry) return;
  const wc = entry.win.webContents;
  const p = process.platform === 'win32' ? screen.screenToDipPoint({ x, y }) : { x, y };
  const b = widgetBounds(entry);
  const pos = { x: Math.round(p.x - b.x), y: Math.round(p.y - b.y), globalX: Math.round(p.x), globalY: Math.round(p.y) };
  const held = entry.deskDown && entry.deskDown !== 'right' ? [`${entry.deskDown}buttondown`] : [];
  if (kind === 'move') {
    if (entry.drag) return dragWidget(entry, p);
    if (!entry.deskHover) {
      entry.deskHover = true;
      wc.sendInputEvent({ type: 'mouseEnter', ...pos });
    }
    wc.sendInputEvent({ type: 'mouseMove', ...pos, modifiers: held });
  } else if (kind === 'leave') {
    entry.deskHover = false;
    wc.sendInputEvent({ type: 'mouseLeave', ...pos });
  } else if (kind === 'down') {
    entry.deskDown = button;
    if (button === 'right') return; // меню — по отпусканию, как в Windows
    const now = Date.now();
    const again = entry.lastDown && now - entry.lastDown.t < 450 && Math.abs(entry.lastDown.x - pos.x) < 5 && Math.abs(entry.lastDown.y - pos.y) < 5;
    entry.lastDown = { t: now, x: pos.x, y: pos.y };
    entry.clicks = again ? (entry.clicks || 1) + 1 : 1;
    wc.sendInputEvent({ type: 'mouseMove', ...pos });
    wc.sendInputEvent({ type: 'mouseDown', ...pos, button, clickCount: entry.clicks, modifiers: [`${button}buttondown`] });
  } else if (kind === 'up') {
    entry.deskDown = null;
    if (button === 'right') return widgetMenu(entry.win);
    if (entry.drag) {
      dragWidget(entry, p); // последнее положение — там, где отпустили
      dragEnd(entry);
    }
    wc.sendInputEvent({ type: 'mouseUp', ...pos, button, clickCount: entry.clicks || 1 });
  } else if (kind === 'wheel') {
    wc.sendInputEvent({ type: 'mouseWheel', ...pos, deltaX: 0, deltaY: delta, wheelTicksX: 0, wheelTicksY: delta / 120, canScroll: true });
  }
}

// Перетаскивание виджета в слое обоев (там системное «тянуть за окно» не работает): ведём сами за курсором.
// Окно, встроенное в обои, оставляет за собой чёрный след (Windows сама обои под ним не перерисовывает) —
// поэтому пока тянут, обои перерисовываются на ходу, а не через секунду после отпускания.
function dragStart(entry) {
  if (entry.locked || !(entry.layer === 'below' && entry.belowChild) || !entry.deskDown) return;
  const c = screen.getCursorScreenPoint();
  entry.drag = { cx: c.x, cy: c.y, b: { ...widgetBounds(entry) }, next: null, busy: false, moved: false };
}
function dragWidget(entry, p) {
  const d = entry.drag;
  d.next = { x: Math.round(d.b.x + p.x - d.cx), y: Math.round(d.b.y + p.y - d.cy), width: d.b.width, height: d.b.height };
  if (!d.moved && Math.abs(p.x - d.cx) < 3 && Math.abs(p.y - d.cy) < 3) return; // просто клик — окно не трогаем
  d.moved = true;
  if (d.busy) return;
  d.busy = true;
  setTimeout(() => {
    d.busy = false;
    if (d.next && !entry.win.isDestroyed()) placeWidget(entry, d.next);
    repaintNow();
  }, 16);
}
function dragEnd(entry) {
  const d = entry.drag;
  entry.drag = null;
  if (!d?.moved) return;
  if (d.next) placeWidget(entry, d.next);
  entry.dock = snapSide(widgetBounds(entry));
  if (entry.dock !== 'none') applyDock(entry);
  // последнее место — когда окно уже встало (мимо ограничения частоты)
  setTimeout(() => backend.request('/api/desk/repaint', { method: 'POST' }).catch(() => {}), 150);
  sendState(entry);
  saveWidgets();
}
// Перерисовка обоев во время перетаскивания — не чаще ~3 раз в секунду (Windows заново применяет картинку).
let repaintAt = 0;
let repaintBusy = false;
function repaintNow() {
  if (repaintBusy || Date.now() - repaintAt < 300) return;
  repaintBusy = true;
  repaintAt = Date.now();
  backend.request('/api/desk/repaint', { method: 'POST' }).catch(() => {}).finally(() => { repaintBusy = false; });
}

// В слое обоев окно не бывает прозрачным — виджет рисует под собой кусок обоев (картинки и способ растяжения — от бэкенда).
let wallpaper = null;
let wallpaperAt = 0;
async function wallpaperInfo(fresh) {
  if (!wallpaper || fresh || Date.now() - wallpaperAt > 30000) {
    try {
      const w = await backend.request('/api/desk/wallpaper');
      wallpaper = {
        position: w.position,
        color: w.color,
        monitors: w.monitors.map((m) => ({
          ...(process.platform === 'win32' ? screen.screenToDipRect(null, { x: m.x, y: m.y, width: m.w, height: m.h }) : { x: m.x, y: m.y, width: m.w, height: m.h }),
          src: m.path ? pathToFileURL(m.path).href : null,
        })),
      };
      wallpaperAt = Date.now();
    } catch (e) {
      console.error('wallpaper', e.message);
    }
  }
  return wallpaper;
}
async function sendBackdrop(entry, fresh) {
  if (entry.win.isDestroyed()) return;
  if (!(entry.layer === 'below' && entry.belowChild)) return entry.win.webContents.send('widget:backdrop', null);
  const wp = await wallpaperInfo(fresh);
  if (wp) entry.win.webContents.send('widget:backdrop', { ...wp, win: widgetBounds(entry) });
}
setInterval(async () => {
  if (![...widgets.values()].some((w) => w.layer === 'below')) return;
  await wallpaperInfo(true);
  for (const w of widgets.values()) if (w.layer === 'below') sendBackdrop(w);
}, 30000);

// Под или над значками — Z-порядок ставим сами (окно наше), а Explorer иногда его перестраивает — поправляем.
let deskHost = null; // { icons, progman } — окна рабочего стола Explorer
function keepLayer(entry) {
  if (entry.win.isDestroyed() || entry.layer !== 'desktop') return; // «под ярлыками» — дочернее окно обоев, держать не нужно
  try {
    if (!winz.keep(hwndOf(entry.win), deskHost, entry.layer)) {
      // окно значков могло смениться (перезапуск Проводника) — спросим заново
      backend.request('/api/desk/icons').then((h) => { deskHost = h; winz.keep(hwndOf(entry.win), deskHost, entry.layer); }).catch(() => {});
    }
  } catch (e) {
    console.error('winz', e.message);
  }
}
setInterval(() => { for (const w of widgets.values()) keepLayer(w); }, 2000);

// Поставить окно виджета: в слое обоев окно дочернее, и его координаты считает бэкенд.
function placeWidget(entry, b) {
  const { win } = entry;
  if (win.isDestroyed()) return;
  entry.fitting = true;
  setTimeout(() => { entry.fitting = false; }, 150);
  if (!(entry.layer === 'below' && entry.belowChild)) return win.setBounds(b);
  const r = process.platform === 'win32' ? screen.dipToScreenRect(null, b) : b;
  entry.belowBounds = b;
  deskCall('/api/desk/place', entry, { x: r.x, y: r.y, w: r.width, h: r.height }).then(() => {
    sendBackdrop(entry);
    repaintWallpaper(); // старое место в обоях
  });
}
// Перерисовка обоев тяжёлая (Windows заново применяет картинку) — не чаще раза в секунду.
const repaintWallpaper = debounce(() => backend.request('/api/desk/repaint', { method: 'POST' }).catch(() => {}), 1000);
const widgetBounds = (entry) => (entry.layer === 'below' && entry.belowChild && entry.belowBounds) || entry.win.getBounds();

// Ставит виджет к краю/в угол того монитора, на котором он сейчас.
function applyDock(entry) {
  const { win, dock } = entry;
  if (!dock || dock === 'none' || win.isDestroyed()) return;
  const b = widgetBounds(entry);
  const wa = screen.getDisplayMatching(b).workArea;
  let x = b.x, y = b.y;
  if (dock.includes('left')) x = wa.x + DOCK_MARGIN;
  else if (dock.includes('right')) x = wa.x + wa.width - b.width - DOCK_MARGIN;
  else x = Math.round(wa.x + (wa.width - b.width) / 2);
  if (dock.includes('top')) y = wa.y + DOCK_MARGIN;
  else if (dock.includes('bottom')) y = wa.y + wa.height - b.height - DOCK_MARGIN;
  else y = Math.round(wa.y + (wa.height - b.height) / 2);
  placeWidget(entry, { x, y, width: b.width, height: b.height });
}

// Окно по размеру содержимого: закреплённый край остаётся на месте.
function fitWidget(entry, w, h) {
  const { win } = entry;
  if (win.isDestroyed()) return;
  const b = widgetBounds(entry);
  w = Math.max(40, Math.round(w));
  h = Math.max(30, Math.round(h));
  if (Math.abs(b.width - w) < 2 && Math.abs(b.height - h) < 2) return;
  let x = b.x, y = b.y;
  const d = entry.dock || 'none';
  if (d.includes('right')) x = b.x + b.width - w;
  else if (d === 'top' || d === 'bottom') x = Math.round(b.x + (b.width - w) / 2);
  if (d.includes('bottom')) y = b.y + b.height - h;
  else if (d === 'left' || d === 'right') y = Math.round(b.y + (b.height - h) / 2);
  placeWidget(entry, { x, y, width: w, height: h });
  if (d !== 'none') applyDock(entry);
  debounce(saveWidgets, 600)();
}

async function updateWidget(id, patch = {}) {
  const entry = widgets.get(id);
  if (!entry || entry.win.isDestroyed()) return null;
  if (patch.opts) {
    entry.opts = patch.opts;
    entry.win.webContents.send('widget:opts', entry.opts);
  }
  if (patch.layer && patch.layer !== entry.layer) {
    // из обоев окно сначала возвращается на рабочий стол, там Electron снова управляет им сам
    if (entry.layer === 'below' && entry.belowChild && entry.belowBounds) entry.win.setBounds(entry.belowBounds);
    entry.layer = patch.layer;
    await applyLayer(entry); // край экрана — уже после встраивания в нужный слой, иначе окно не сдвинется
  }
  if ('opacity' in patch) {
    entry.opacity = patch.opacity;
    entry.win.setOpacity(patch.opacity);
  }
  if ('dock' in patch) {
    entry.dock = patch.dock;
    applyDock(entry);
  }
  if ('locked' in patch) {
    entry.locked = !!patch.locked;
    applyLock(entry);
  }
  if ('bar' in patch) entry.bar = !!patch.bar;
  sendState(entry);
  saveWidgets();
  return widgetInfo(id, entry);
}

const widgetInfo = (id, w) => ({ id, type: w.type, title: WIDGETS[w.type]?.title, opts: w.opts, layer: w.layer, opacity: w.opacity, dock: w.dock, locked: !!w.locked, bar: w.bar !== false });
const widgetOf = (sender) => [...widgets.entries()].find(([, w]) => !w.win.isDestroyed() && w.win.webContents === sender) || [];

function saveWidgets() {
  const list = [...widgets.entries()]
    .filter(([, w]) => !w.win.isDestroyed())
    .map(([id, w]) => ({ ...widgetInfo(id, w), bounds: widgetBounds(w) }));
  settings.widgets = list;
  backend.request('/api/settings', { method: 'PATCH', body: { widgets: list } }).catch(() => {});
  mainWin?.webContents.send('widgets:changed');
}

function layerMenu(win) {
  const id = [...widgets.entries()].find(([, w]) => w.win === win)?.[0];
  const entry = id && widgets.get(id);
  if (!entry) return;
  Menu.buildFromTemplate(LAYERS.map(([value, label]) => ({ label, type: 'radio', checked: entry.layer === value, click: () => updateWidget(id, { layer: value }) }))).popup({ window: win });
}

function widgetMenu(win) {
  const id = [...widgets.entries()].find(([, w]) => w.win === win)?.[0];
  const entry = id && widgets.get(id);
  if (!entry) return;
  Menu.buildFromTemplate([
    { label: 'Закрепить на месте', type: 'checkbox', checked: !!entry.locked, click: () => updateWidget(id, { locked: !entry.locked }) },
    { label: 'Панель кнопок при наведении', type: 'checkbox', checked: entry.bar !== false, click: () => updateWidget(id, { bar: entry.bar === false }) },
    { type: 'separator' },
    ...(['clock', 'timer', 'stopwatch'].includes(entry.type) ? [{ label: 'Настроить вид…', click: () => showMain('clock', { tab: 'widgets', widget: id }) }, { type: 'separator' }] : []),
    ...(entry.type === 'weather' ? [{ label: 'Город', submenu: [['current', 'Как выбрано в «Погоде»'], ['auto', 'Моё местоположение (по IP)'], ...(settings.weather?.places || []).map((p) => [p.id, p.name])].map(([v, label]) => ({ label, type: 'radio', checked: (entry.opts?.place || 'current') === v, click: () => updateWidget(id, { opts: { ...entry.opts, place: v } }) })) }, { type: 'separator' }] : []),
    ...(entry.type === 'player' ? [{ label: 'Настроить вид…', click: () => showMain('player', { tab: 'widgets', widget: id }) }, { label: 'Кем управлять…', click: () => showMain('player', { tab: 'bind' }) }, { type: 'separator' }] : []),
    {
      label: 'Слой',
      submenu: LAYERS.map(([value, label]) => ({ label, type: 'radio', checked: entry.layer === value, click: () => updateWidget(id, { layer: value }) })),
    },
    {
      label: 'Прикрепить к краю',
      submenu: DOCKS.map(([value, label]) => ({ label, type: 'radio', checked: entry.dock === value, click: () => updateWidget(id, { dock: value }) })),
    },
    {
      label: 'Прозрачность',
      submenu: [1, 0.85, 0.7, 0.5].map((o) => ({
        label: `${Math.round(o * 100)}%`,
        type: 'radio',
        checked: Math.abs(entry.opacity - o) < 0.01,
        click: () => updateWidget(id, { opacity: o }),
      })),
    },
    { label: 'Открыть в OmniSliv', click: () => showMain(widgetModule(entry.type)) },
    { type: 'separator' },
    { label: 'Убрать виджет', click: () => win.close() },
  ]).popup({ window: win });
}

function widgetModule(type) {
  return { clock: 'clock', timer: 'clock', timers: 'clock', stopwatch: 'clock', player: 'player', stats: 'system', awake: 'awake', calendar: 'calendar', note: 'notes', weather: 'weather', keys: 'keys' }[type];
}

// Медиаклавиши, если перехват клавиатуры в бэкенде не запустился: тоже отправляем выбранному в «Сейчас играет».
function registerMediaKeysFallback() {
  if (hookActive || settings.media?.interceptKeys === false) return;
  for (const [k, cmd] of Object.entries({ MediaPlayPause: 'toggle', MediaNextTrack: 'next', MediaPreviousTrack: 'prev', MediaStop: 'stop' })) {
    try {
      globalShortcut.register(k, () => mediaPost('/api/media/cmd', { cmd }));
    } catch {}
  }
}

// ---------------------------------------------------------------- Аудио-студия: быстрый микшер и меню трея
// Быстрый микшер — маленькое окно у трея (как EarTrumpet): громкость устройств и приложений, выход приложения.
let mixerWin = null;
const audioTray = { voice: null, presets: [] };

function toggleQuickMixer() {
  if (mixerWin && !mixerWin.isDestroyed() && mixerWin.isVisible()) {
    mixerWin.hide();
    return;
  }
  if (!mixerWin || mixerWin.isDestroyed()) {
    mixerWin = new BrowserWindow({
      width: 420, height: 560, frame: false, resizable: true, skipTaskbar: true, alwaysOnTop: true, show: false,
      backgroundColor: isDark() ? '#12141b' : '#ffffff', webPreferences: prefs(),
    });
    mixerWin.setAlwaysOnTop(true, 'pop-up-menu');
    toolWin(mixerWin);
    mixerWin.loadFile(path.join(RENDERER, 'mixer.html'));
    mixerWin.on('blur', () => {
      if (!mixerWin.webContents.isDevToolsOpened()) mixerWin.hide();
    });
  }
  // у правого нижнего угла рабочей области монитора, где курсор (там же обычно трей)
  const d = screen.getDisplayNearestPoint(screen.getCursorScreenPoint());
  const [w, hgt] = mixerWin.getSize();
  mixerWin.setPosition(Math.round(d.workArea.x + d.workArea.width - w - 12), Math.round(d.workArea.y + d.workArea.height - hgt - 12));
  mixerWin.show();
  mixerWin.focus();
}

async function loadAudioTray() {
  try {
    const [voice, presets] = await Promise.all([backend.request('/api/audio/voice'), backend.request('/api/audio/presets')]);
    audioTray.voice = voice;
    audioTray.presets = presets || [];
  } catch {}
  rebuildTraySoon();
}

function audioTrayMenu() {
  const v = audioTray.voice;
  const post = (p, body) => backend.request(p, { method: 'POST', body: body ?? {} }).then(() => loadAudioTray()).catch((e) => dialog.showErrorBox('OmniSliv', e.message));
  const fav = audioTray.presets.filter((p) => p.favorite);
  const list = (fav.length ? fav : audioTray.presets).slice(0, 14);
  const cur = v?.config?.preset;
  return [{
    label: v?.running ? '🎙 Аудио-студия — голос включён' : 'Аудио-студия',
    submenu: [
      { label: 'Быстрый микшер', accelerator: toElectron(settings.hotkeys?.quickMixer), registerAccelerator: false, click: () => toggleQuickMixer() },
      { type: 'separator' },
      { label: 'Войсченджер', type: 'checkbox', checked: !!v?.running, click: () => post(v?.running ? '/api/audio/voice/stop' : '/api/audio/voice/start') },
      { label: 'Эффекты голоса', type: 'checkbox', checked: !!v && !v.config?.bypass, enabled: !!v, click: () => backend.request('/api/settings', { method: 'PATCH', body: { audio: { voice: { bypass: !v.config?.bypass } } } }).then(() => loadAudioTray()).catch(() => {}) },
      {
        label: fav.length ? 'Голос (избранные)' : 'Голос',
        enabled: list.length > 0,
        submenu: list.length ? list.map((p) => ({ label: p.name.replace(/&/g, '&&'), type: 'radio', checked: p.id === cur, click: () => post('/api/audio/voice/preset', { id: p.id }) })) : [{ label: '—', enabled: false }],
      },
      { label: 'Остановить звуки саундпада', click: () => post('/api/audio/sounds/stop', {}) },
      { type: 'separator' },
      { label: 'Открыть Аудио-студию…', click: () => showMain('audio') },
    ],
  }];
}

// ---------------------------------------------------------------- плавающий ползунок чувствительности мыши (без фона)
let mouseHudWin = null;

function createMouseHud() {
  if (mouseHudWin && !mouseHudWin.isDestroyed()) return;
  const d = screen.getDisplayNearestPoint(screen.getCursorScreenPoint());
  const w = 410, h = 115;
  const x = Math.round(d.workArea.x + (d.workArea.width - w) / 2);
  const y = Math.round(d.workArea.y + d.workArea.height - h - 35);

  mouseHudWin = new BrowserWindow({
    x, y,
    width: w,
    height: h,
    frame: false,
    transparent: true,
    resizable: false,
    movable: true,
    alwaysOnTop: true,
    skipTaskbar: true,
    focusable: true,
    hasShadow: false,
    show: false,
    backgroundColor: '#00000000',
    webPreferences: prefs(),
  });
  mouseHudWin.setAlwaysOnTop(true, 'screen-saver');
  toolWin(mouseHudWin);
  mouseHudWin.loadFile(path.join(RENDERER, 'mouse-hud.html'));
  mouseHudWin.once('ready-to-show', () => mouseHudWin?.show());
  mouseHudWin.on('closed', () => (mouseHudWin = null));
}

function showMouseHud() {
  if (!mouseHudWin || mouseHudWin.isDestroyed()) {
    createMouseHud();
    return;
  }
  const d = screen.getDisplayNearestPoint(screen.getCursorScreenPoint());
  const [w, h] = mouseHudWin.getSize();
  const x = Math.round(d.workArea.x + (d.workArea.width - w) / 2);
  const y = Math.round(d.workArea.y + d.workArea.height - h - 35);
  mouseHudWin.setPosition(x, y);
  mouseHudWin.show();
  mouseHudWin.focus();
}

function toggleMouseHud() {
  if (mouseHudWin && !mouseHudWin.isDestroyed() && mouseHudWin.isVisible()) {
    mouseHudWin.hide();
  } else {
    showMouseHud();
  }
}

// ---------------------------------------------------------------- палитра команд
let paletteReady = false;
let paletteOpenPending = false;

function createPalette() {
  const win = new BrowserWindow({
    width: 720,
    height: 76,
    frame: false,
    transparent: true,
    resizable: false,
    skipTaskbar: true,
    alwaysOnTop: true,
    show: false,
    hasShadow: false,
    webPreferences: prefs(),
  });
  paletteWin = win;
  win.setAlwaysOnTop(true, 'pop-up-menu');
  toolWin(win); // палитра — служебное окно: без своей кнопки (с атомом Electron) на панели задач и в Alt+Tab
  win.on('blur', () => {
    if (!win.webContents.isDevToolsOpened()) win.hide();
  });
  win.on('closed', () => {
    paletteWin = null;
    paletteReady = false;
    paletteOpenPending = false;
  });
  win.webContents.once('render-process-gone', () => {
    if (!win.isDestroyed()) win.destroy();
  });
  win.loadFile(path.join(RENDERER, 'palette.html')).catch((error) => {
    if (win.isDestroyed()) return;
    console.error('palette load', error.message);
    win.destroy();
  });
}

function togglePalette() {
  if (paletteWin?.isVisible()) {
    paletteWin.hide();
    return;
  }
  if (!paletteWin) createPalette();
  if (!paletteReady) {
    paletteOpenPending = !paletteOpenPending;
    return;
  }
  showPalette();
}

function showPalette() {
  const d = screen.getDisplayNearestPoint(screen.getCursorScreenPoint());
  const [w] = paletteWin.getSize();
  paletteWin.setPosition(Math.round(d.workArea.x + (d.workArea.width - w) / 2), Math.round(d.workArea.y + d.workArea.height * 0.18));
  paletteWin.show();
  paletteWin.focus();
  paletteWin.webContents.send('palette:show');
}

// ---------------------------------------------------------------- оверлеи: пипетка, линейка, маркер
// По окну на каждый монитор: пипетка, линейка и маркер работают на любом экране.
// Окна создаются заранее и переиспользуются со сбросом состояния между открытиями,
// снимки экранов делает C# бэкенд (GDI, точные пиксели). Окно показывается, когда кадр уже нарисован.
const overlays = new Map(); // display.id -> { win, display, active, waiting, pending, used, t0 }
let overlaySession = 0;
let overlayOpen = false;

const overlayOf = (wc) => [...overlays.values()].find((o) => !o.win.isDestroyed() && o.win.webContents.id === wc.id);

function createOverlayWindow(d) {
  const win = new BrowserWindow({
    ...d.bounds,
    frame: false,
    transparent: true,
    skipTaskbar: true,
    resizable: false,
    movable: false,
    minimizable: false,
    maximizable: false,
    fullscreenable: false,
    enableLargerThanScreen: true,
    hasShadow: false,
    alwaysOnTop: true,
    show: false,
    webPreferences: { ...prefs(), backgroundThrottling: false },
  });
  win.setAlwaysOnTop(true, 'screen-saver');
  win.setBounds(d.bounds);
  const o = { win, display: d, active: false, waiting: null, pending: null, used: false, t0: 0 };
  overlays.set(d.id, o);
  win.on('closed', () => {
    if (overlays.get(d.id) === o) overlays.delete(d.id);
    if (o.used && !quitting) closeOverlays();
  });
  if (!IS_PACKAGED) {
    win.webContents.on('console-message', (e) => {
      if (e.level === 'error' || e.level === 'warning') console.log(`[overlay:${e.level}] ${e.message} (${e.sourceId}:${e.lineNumber})`);
    });
  }
  win.loadFile(path.join(RENDERER, 'overlay.html')).catch((error) => {
    if (!win.isDestroyed()) {
      console.error('overlay load', error.message);
      win.destroy();
    }
  });
  win.webContents.once('render-process-gone', () => {
    if (!win.isDestroyed()) win.destroy();
  });
  return o;
}

// Окна под текущий набор мониторов: лишние закрываем, недостающие создаём.
function ensureOverlays() {
  const displays = screen.getAllDisplays();
  for (const [id, o] of overlays) {
    const d = displays.find((x) => x.id === id);
    if (!d || JSON.stringify(d.bounds) !== JSON.stringify(o.display.bounds) || d.scaleFactor !== o.display.scaleFactor) {
      overlays.delete(id);
      if (!o.win.isDestroyed()) o.win.destroy();
    }
  }
  for (const d of displays) if (!overlays.has(d.id)) createOverlayWindow(d);
}

function closeOverlays() {
  if (!overlayOpen) return;
  overlayOpen = false;
  const session = overlaySession++;
  for (const o of overlays.values()) {
    o.pending = null;
    o.active = false;
    if (o.win.isDestroyed() || !o.used) continue;
    o.used = false;
    o.win.hide();
    o.win.webContents.send('overlay:reset', session);
  }
}

function deliver(o, payload) {
  o.used = true;
  if (o.waiting) {
    o.waiting(payload);
    o.waiting = null;
  } else o.pending = payload;
}

// display.id -> { width, height, data(BGRA) }: C# бэкенд снимает каждый экран в физических пикселях.
async function captureDisplays(displays) {
  const out = new Map();
  await Promise.all(displays.map(async (d) => {
    const r = process.platform === 'win32' ? screen.dipToScreenRect(null, d.bounds) : { ...d.bounds };
    try {
      const data = await backend.requestBuffer(`/api/screen/capture?x=${r.x}&y=${r.y}&w=${r.width}&h=${r.height}`);
      out.set(d.id, { width: r.width, height: r.height, data });
    } catch (e) {
      console.error('capture', d.id, e.message);
    }
  }));
  const missing = displays.filter((d) => !out.has(d.id));
  if (missing.length) for (const [id, img] of await captureDisplaysChromium(missing)) out.set(id, img);
  return out;
}

function bitmapOf(img) {
  if (img.isEmpty()) return null;
  const bmp = img.toBitmap();
  // Первый захват через DXGI после старта иногда возвращает пустой (чёрный) кадр.
  let nonZero = false;
  for (let i = 0; i < bmp.length && !nonZero; i += 4 * 997) nonZero = bmp[i] | bmp[i + 1] | bmp[i + 2];
  if (!nonZero) return null;
  const s = img.getSize();
  return { width: s.width, height: s.height, data: bmp };
}

// Запасной путь, если бэкенд не смог снять экран: миниатюры desktopCapturer.
async function captureDisplaysChromium(displays) {
  const all = screen.getAllDisplays();
  const out = new Map();
  for (const d of displays) {
    const size = { width: Math.round(d.bounds.width * d.scaleFactor), height: Math.round(d.bounds.height * d.scaleFactor) };
    for (let attempt = 0; attempt < 3 && !out.has(d.id); attempt++) {
      if (attempt) await new Promise((r) => setTimeout(r, 120));
      const sources = await desktopCapturer.getSources({ types: ['screen'], thumbnailSize: size }).catch(() => []);
      // display_id бывает пустым (старые драйверы) — тогда порядок источников совпадает с порядком экранов.
      const src = sources.find((x) => x.display_id === String(d.id)) || (sources.every((x) => !x.display_id) ? sources[all.findIndex((a) => a.id === d.id)] : null);
      const bmp = src && bitmapOf(src.thumbnail);
      if (bmp) out.set(d.id, bmp);
    }
  }
  return out;
}

async function openOverlay(mode) {
  closeOverlays();
  ensureOverlays();
  const session = ++overlaySession;
  overlayOpen = true;
  const point = screen.getCursorScreenPoint();
  const current = screen.getDisplayNearestPoint(point);
  const list = [...overlays.values()];
  const t0 = Date.now();
  for (const o of list) {
    o.active = o.display.id === current.id;
    o.t0 = t0;
  }
  const shots = await captureDisplays(list.map((o) => o.display));
  if (!IS_PACKAGED) console.log(`[overlay] снимки экранов за ${Date.now() - t0} мс`);
  if (session !== overlaySession) return;
  for (const o of list) {
    if (o.win.isDestroyed()) continue;
    const d = o.display;
    deliver(o, {
      mode,
      session,
      active: o.active,
      scale: d.scaleFactor,
      bounds: d.bounds,
      cursor: o.active ? { x: point.x - d.bounds.x, y: point.y - d.bounds.y } : null,
      image: shots.get(d.id) || null,
      picker: settings.picker || {},
    });
  }
}

// ---------------------------------------------------------------- трей
async function loadWorkspaces() {
  try {
    workspaces = await backend.request('/api/workspaces');
  } catch {}
  rebuildTray();
}

function rebuildTray() {
  if (!tray) return;
  const hk = settings.hotkeys || {};
  const active = workspaces.state?.active;
  const post = (p, body) => backend.request(p, { method: 'POST', body: body ?? {} }).catch((e) => dialog.showErrorBox('OmniSliv', e.message));
  const menu = Menu.buildFromTemplate([
    { label: 'Открыть OmniSliv', click: () => showMain(), accelerator: toElectron(hk.showMain), registerAccelerator: false },
    { label: 'Палитра команд', click: togglePalette, accelerator: toElectron(hk.palette), registerAccelerator: false },
    { type: 'separator' },
    { label: 'Не спать', type: 'checkbox', checked: !!awakeState.enabled, accelerator: toElectron(hk.awake), registerAccelerator: false, click: () => post('/api/awake/toggle') },
    {
      label: 'Не спать на время',
      submenu: [30, 60, 120, 240, 480].map((m) => ({
        label: m < 60 ? `${m} минут` : `${m / 60} ч`,
        click: () => post('/api/awake', { enabled: true, keepDisplay: true, minutes: m }),
      })),
    },
    { label: 'Режим стримера', type: 'checkbox', checked: !!streamerState.active, accelerator: toElectron(hk.streamer), registerAccelerator: false, click: () => post('/api/streamer', { on: !streamerState.active }) },
    { type: 'separator' },
    ...mediaTrayMenu(),
    ...audioTrayMenu(),
    ...booster.trayMenu(),
    {
      label: 'Автокликер',
      submenu: [
        { label: 'Кликать', type: 'checkbox', checked: clickerState.running === 'clicker', accelerator: toElectron(settings.clicker?.hotkeys?.toggle), registerAccelerator: false, click: () => post('/api/clicker/toggle') },
        clickerState.recording
          ? { label: 'Остановить запись макроса', click: () => post('/api/macros/record/stop', { dropLastClick: false }) }
          : { label: 'Записать макрос', accelerator: toElectron(settings.clicker?.hotkeys?.record), registerAccelerator: false, click: () => post('/api/macros/record/start', settings.clicker?.record || {}) },
        { label: 'Остановить всё', enabled: !!(clickerState.running || clickerState.recording), click: () => post('/api/clicker/stop') },
        { type: 'separator' },
        { label: 'Настройки автокликера и макросы…', click: () => openClicker() },
      ],
    },
    { label: 'Пипетка', accelerator: toElectron(hk.colorPicker), registerAccelerator: false, click: () => openOverlay('picker') },
    { label: 'Экранная линейка', accelerator: toElectron(hk.ruler), registerAccelerator: false, click: () => openOverlay('ruler') },
    { label: 'Маркер поверх экрана', accelerator: toElectron(hk.marker), registerAccelerator: false, click: () => openOverlay('marker') },
    ...crosshairTrayMenu(),
    { label: 'Виджеты', submenu: Object.entries(WIDGETS).map(([type, d]) => ({ label: d.title, click: () => openWidget(type) })) },
    {
      label: 'Рабочие пространства',
      submenu: [
        ...(workspaces.items || []).map((w) => ({
          label: w.name,
          type: 'radio',
          checked: active === w.id,
          click: () => post(`/api/workspaces/${w.id}/activate`),
        })),
        ...((workspaces.items || []).length ? [{ type: 'separator' }] : []),
        { label: 'Выключить текущее', enabled: !!active, click: () => post('/api/workspaces/deactivate') },
        { label: 'Мастерская…', click: () => showMain('workspaces') },
      ],
    },
    { type: 'separator' },
    {
      label: updater?.state().status === 'ready' ? 'Выход и установка ' + updater.state().version : 'Выход',
      click: () => {
        quitting = true;
        app.quit();
      },
    },
  ]);
  tray.setContextMenu(menu);
  const status = [streamerState.active && 'режим стримера', awakeState.enabled && 'режим «Не спать»', booster.connected() && 'Game Booster подключён',
    clickerState.running === 'clicker' && 'автокликер работает', clickerState.running === 'macro' && 'идёт макрос', clickerState.recording && 'запись макроса'].filter(Boolean);
  const playing = mediaState?.sources?.find((s) => s.id === mediaState.target && s.playing);
  const track = playing && settings.media?.tray !== false ? `\n♪ ${[playing.title, playing.artist].filter(Boolean).join(' — ')}` : '';
  // подсказка значка в трее — не длиннее 127 символов
  tray.setToolTip(`OmniSliv${status.length ? ` — ${status.join(', ')}` : ''}${track}`.slice(0, 127));
}
const rebuildTraySoon = debounce(() => rebuildTray(), 300);

function createTray() {
  tray = new Tray(process.platform === 'win32' ? ICON : nativeImage.createFromPath(ICON).resize({ width: 16, height: 16 }));
  tray.on('click', () => (mainWin && mainWin.isVisible() && mainWin.isFocused() ? mainWin.hide() : showMain()));
  rebuildTray();
}

// ---------------------------------------------------------------- горячие клавиши
// Сочетания ловит C# бэкенд перехватом клавиатуры (различает левый/правый Ctrl и не зависит от того,
// заняла ли сочетание другая программа) и присылает событие "hotkey". Если перехват не встал —
// запасной путь через globalShortcut (без различия сторон).
let hookActive = false;

const HOTKEY_ACTIONS = {
  palette: () => togglePalette(),
  colorPicker: () => openOverlay('picker'),
  ruler: () => openOverlay('ruler'),
  marker: () => openOverlay('marker'),
  awake: () => backend.request('/api/awake/toggle', { method: 'POST' }).catch(() => {}),
  showMain: () => showMain(),
  gbToggle: () => booster.action('toggle'),
  newNote: () => showMain('notes', { create: true }),
  clipboard: () => openClipPopup(),
  crosshair: () => toggleCrosshair(),
  crosshairNext: () => nextCrosshair(),
  streamer: () => backend.request('/api/streamer/toggle', { method: 'POST' }).catch(() => {}),
  ocrTranslate: () => openOverlay('ocr'),
  ocrLive: () => openOverlay('ocrlive'),
  quickMixer: () => toggleQuickMixer(),
  mouseSens: () => toggleMouseHud(),
};

// "LCtrl+Alt+M" -> "Ctrl+Alt+M" (формат Electron: без сторон, свои имена клавиш).
const ELECTRON_KEYS = {
  Esc: 'Escape', Minus: '-', Equal: '=', BracketLeft: '[', BracketRight: ']', Semicolon: ';', Quote: "'", Comma: ',', Period: '.',
  Slash: '/', Backslash: '\\', Backquote: '`', NumAdd: 'numadd', NumSub: 'numsub', NumMul: 'nummult', NumDiv: 'numdiv', NumDecimal: 'numdec',
  Apps: null, Pause: null, CapsLock: 'Capslock', ScrollLock: 'Scrolllock', Win: 'Super',
  MediaNext: 'MediaNextTrack', MediaPrev: 'MediaPreviousTrack', MediaStop: 'MediaStop', MediaPlayPause: 'MediaPlayPause',
  VolumeMute: 'VolumeMute', VolumeUp: 'VolumeUp', VolumeDown: 'VolumeDown',
};
function toElectron(text) {
  if (!text) return undefined;
  const parts = String(text).split('+').map((t) => {
    const plain = t.replace(/^(L|R|Left|Right)(?=Ctrl|Alt|Shift|Win)/, '');
    if (/^Num\d$/.test(plain)) return `num${plain.slice(3)}`;
    return plain in ELECTRON_KEYS ? ELECTRON_KEYS[plain] : plain === 'Control' ? 'Ctrl' : plain;
  });
  return parts.some((p) => !p) ? undefined : parts.join('+');
}

function registerHotkeys() {
  globalShortcut.unregisterAll();
  const failed = [];
  if (!hookActive) {
    const hk = settings.hotkeys || {};
    for (const [key, fn] of Object.entries(HOTKEY_ACTIONS)) {
      const acc = toElectron(hk[key]);
      if (!acc) continue;
      try {
        if (!globalShortcut.register(acc, fn)) failed.push(hk[key]);
      } catch {
        failed.push(hk[key]);
      }
    }
  }
  registerMediaKeysFallback();
  // Linux: сочетания модулей (автокликер F6, макросы, плеер) — тоже через globalShortcut; удержание клавиши тут не видно,
  // поэтому «нажато» и сразу «отпущено»
  if (!hookActive && process.platform === 'linux')
    for (const x of hotkeyExtras) {
      const acc = toElectron(x.keys);
      if (!acc || globalShortcut.isRegistered(acc)) continue;
      try {
        globalShortcut.register(acc, () => {
          backend.request('/api/hotkeys/fire', { method: 'POST', body: { id: x.id, down: true } })
            .then(() => backend.request('/api/hotkeys/fire', { method: 'POST', body: { id: x.id, down: false } })).catch(() => {});
        });
      } catch {}
    }
  return failed;
}
let hotkeyExtras = [];

// Linux: setLoginItemSettings там не работает — автозапуск по стандарту XDG: ~/.config/autostart/omnidesk.desktop.
// AppImage запускаем по пути самого .AppImage (APPIMAGE), deb — по установленному исполняемому файлу.
function linuxAutostart(on) {
  const dir = path.join(process.env.XDG_CONFIG_HOME || path.join(os.homedir(), '.config'), 'autostart');
  const file = path.join(dir, 'omnidesk.desktop');
  try {
    if (!on) { fs.rmSync(file, { force: true }); return; }
    const exe = process.env.APPIMAGE || process.execPath;
    const q = (s) => (/[\s"'\\$`]/.test(s) ? `"${s.replace(/(["\\$`])/g, '\\$1')}"` : s);
    const text = ['[Desktop Entry]', 'Type=Application', 'Name=OmniSliv', `Exec=${q(exe)} --hidden`, 'Icon=omnidesk',
      'X-GNOME-Autostart-enabled=true', 'NoDisplay=false', 'Comment=OmniSliv — всё в одном', ''].join('\n');
    if (fs.existsSync(file) && fs.readFileSync(file, 'utf8') === text) return;
    fs.mkdirSync(dir, { recursive: true });
    fs.writeFileSync(file, text);
  } catch (e) {
    console.error('autostart', e.message);
  }
}

function applySettings(next) {
  settings = next || settings;
  nativeTheme.themeSource = ['light', 'dark'].includes(settings.theme) ? settings.theme : 'system';
  for (const w of [mainWin, clickerWin]) {
    if (!w || w.isDestroyed()) continue;
    try {
      w.setTitleBarOverlay(overlayColors());
    } catch {}
  }
  if (IS_PACKAGED && process.platform === 'linux') linuxAutostart(!!settings.autostart);
  else if (IS_PACKAGED) app.setLoginItemSettings({ openAtLogin: !!settings.autostart, args: ['--hidden'] });
  const failed = registerHotkeys();
  applyStreamerWindows();
  // Звук клавиатуры включают и выключают в модуле «Клавиатура» на лету — окно со звуком должно
  // появляться/закрываться сразу, а не только при следующем запуске приложения.
  applyKeySound();
  xhPreview = null;
  applyCrosshair();
  rebuildTray();
  return failed;
}

function findFfmpeg() {
  const candidates = [
    path.join(process.env.APPDATA || '', 'OmniSliv', 'tools', 'ffmpeg', 'ffmpeg.exe'),
    path.join(process.env.APPDATA || '', 'OmniSliv', 'tools', 'ffmpeg', 'bin', 'ffmpeg.exe'),
    path.join(process.env.LOCALAPPDATA || '', 'OmniSliv', 'tools', 'ffmpeg', 'ffmpeg.exe'),
    path.join(process.env.LOCALAPPDATA || '', 'OmniSliv', 'tools', 'ffmpeg', 'bin', 'ffmpeg.exe'),
  ];
  for (const c of candidates) {
    try { if (fs.existsSync(c)) return c; } catch {}
  }
  const pathDirs = (process.env.PATH || '').split(path.delimiter);
  for (const dir of pathDirs) {
    if (!dir) continue;
    const full = path.join(dir.trim().replace(/^"/, '').replace(/"$/, ''), 'ffmpeg.exe');
    try { if (fs.existsSync(full)) return full; } catch {}
  }
  return null;
}

const activeMediaConverts = new Map();

// Загрузка бекапа в бэкенд (multipart: пароль + файл) для проверки и восстановления.
async function backupUpload(apiPath, password, filePath) {
  if (!filePath) return { canceled: true };
  const buf = await fs.promises.readFile(filePath);
  const fd = new FormData();
  fd.append('password', String(password || ''));
  fd.append('file', new Blob([buf]), 'backup.omnibackup');
  const res = await fetch(backend.url + apiPath, { method: 'POST', headers: { 'X-Omni-Token': backend.token }, body: fd });
  let data = null; try { data = await res.json(); } catch {}
  if (!res.ok) throw new Error(data?.error || `HTTP ${res.status}`);
  return data;
}

// Исполняемые и скриптовые расширения, которые shell:open не должен запускать напрямую.
const DANGEROUS_EXT = new Set(['.exe', '.bat', '.cmd', '.com', '.scr', '.pif', '.msi', '.msp', '.ps1', '.psm1', '.vbs', '.vbe', '.js', '.jse', '.wsf', '.wsh', '.hta', '.cpl', '.reg', '.lnk', '.inf', '.gadget']);

// ---------------------------------------------------------------- IPC
const handlers = {
  'backend:info': async () => { await backendReady; return { url: backend.url, token: backend.token }; },
  'settings:changed': (_e, s) => applySettings(s),
  'app:info': () => ({ version: app.getVersion(), electron: process.versions.electron, chrome: process.versions.chrome, node: process.versions.node, packaged: IS_PACKAGED, userData: app.getPath('userData'), update: updater?.state() ?? null }),
  'app:update-check': () => updater?.check() ?? { status: 'unavailable' },
  'app:pendingFile': () => {
    const f = pendingFile;
    pendingFile = null;
    return f;
  },
  'dialog:open': async (e, opts) => {
    const win = BrowserWindow.fromWebContents(e.sender);
    const r = await dialog.showOpenDialog(win, opts || {});
    return r.canceled ? [] : r.filePaths;
  },
  'dialog:save': async (e, opts) => {
    const win = BrowserWindow.fromWebContents(e.sender);
    const r = await dialog.showSaveDialog(win, opts || {});
    return r.canceled ? null : r.filePath;
  },
  'shell:open': (_e, p) => {
    // Открываем файл его программой по умолчанию, но исполняемые и скрипты не запускаем
    // (защита на случай, если в путь попадут непроверенные данные) — показываем их в папке.
    const ext = path.extname(String(p || '')).toLowerCase();
    if (DANGEROUS_EXT.has(ext)) return shell.showItemInFolder(p);
    return shell.openPath(p);
  },
  'shell:show': (_e, p) => shell.showItemInFolder(p),
  'shell:external': (_e, url) => (/^(https?|mailto):/.test(url) || url === 'ms-screenclip:' ? shell.openExternal(url) : null),
  // Страница игры прямо в лаунчере (Steam, Epic Games, GOG Galaxy, Ubisoft Connect); лаунчера нет — страница в браузере
  'shell:launcher': async (_e, uri, fallback) => {
    const m = /^(steam|com\.epicgames\.launcher|goggalaxy|uplay|obsidian):\/\/[\w\-./?=&%]+$/.exec(String(uri || ''));
    const web = /^https?:/.test(String(fallback || '')) ? fallback : null;
    if (m && app.getApplicationNameForProtocol(`${m[1]}://`)) {
      try { await shell.openExternal(uri); return 'app'; } catch {}
    }
    if (web) { await shell.openExternal(web); return 'web'; }
    return null;
  },
  'clipboard:write': (_e, text) => clipboard.writeText(String(text ?? '')),
  'clipboard:read': () => clipboard.readText(),
  // Файлы, скопированные в Проводнике (Ctrl+C): пути из формата CF_HDROP (а если его нет — FileNameW, один файл)
  'clipboard:files': () => {
    if (process.platform !== 'win32') return [];
    try {
      const drop = clipboard.readBuffer('CF_HDROP');
      if (drop?.length > 20) {
        const off = drop.readUInt32LE(0);
        const wide = drop.readUInt32LE(16) !== 0;
        const text = wide ? drop.subarray(off).toString('utf16le') : drop.subarray(off).toString('latin1');
        const list = text.split('\0').filter(Boolean);
        if (list.length) return list.filter((p) => fs.existsSync(p) && fs.statSync(p).isFile());
      }
    } catch { }
    try {
      const one = clipboard.readBuffer('FileNameW').toString('utf16le').replace(/\0+$/, '');
      if (one && fs.existsSync(one) && fs.statSync(one).isFile()) return [one];
    } catch { }
    return [];
  },
  'clipboard:image': (_e, dataUrl) => copyImage(nativeImage.createFromDataURL(dataUrl)),
  'file:icon': async (_e, p) => {
    try {
      return (await app.getFileIcon(p, { size: 'small' })).toDataURL();
    } catch {
      return null;
    }
  },
  'image:convert': async (_e, { path: src, format = 'png', width, height, quality = 90, dest }) => {
    let img = nativeImage.createFromPath(src);
    if (img.isEmpty()) throw new Error('Формат изображения не поддерживается (PNG, JPEG, ICO, BMP)');
    if (width || height) img = img.resize({ width: width || undefined, height: height || undefined, quality: 'best' });
    const buf = format === 'jpeg' ? img.toJPEG(quality) : img.toPNG();
    const out = dest || src.replace(/\.[^.\\]+$/, '') + `_${img.getSize().width}x${img.getSize().height}.${format === 'jpeg' ? 'jpg' : 'png'}`;
    await fs.promises.writeFile(out, buf);
    return { path: out, width: img.getSize().width, height: img.getSize().height, size: buf.length };
  },
  'file:saveDataUrl': async (_e, p, dataUrl) => {
    await fs.promises.writeFile(p, Buffer.from(String(dataUrl).split(',')[1] || '', 'base64'));
    return p;
  },
  // ---- Бекап приложения (.omnibackup) ----
  'backup:create': async (e, password) => {
    const win = BrowserWindow.fromWebContents(e.sender);
    const d = new Date();
    const stamp = `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
    const r = await dialog.showSaveDialog(win, {
      title: 'Сохранить бекап OmniSliv',
      defaultPath: `OmniSliv-${stamp}.omnibackup`,
      filters: [{ name: 'Бекап OmniSliv', extensions: ['omnibackup'] }],
    });
    if (r.canceled || !r.filePath) return { canceled: true };
    const res = await fetch(backend.url + '/api/backup/create', {
      method: 'POST',
      headers: { 'X-Omni-Token': backend.token, 'Content-Type': 'application/json' },
      body: JSON.stringify({ password }),
    });
    if (!res.ok) { let m; try { m = (await res.json()).error; } catch {} throw new Error(m || `HTTP ${res.status}`); }
    const buf = Buffer.from(await res.arrayBuffer());
    await fs.promises.writeFile(r.filePath, buf);
    return { path: r.filePath, size: buf.length };
  },
  'backup:pick': async (e) => {
    const win = BrowserWindow.fromWebContents(e.sender);
    const r = await dialog.showOpenDialog(win, {
      title: 'Выбрать бекап OmniSliv',
      properties: ['openFile'],
      filters: [{ name: 'Бекап OmniSliv', extensions: ['omnibackup'] }, { name: 'Все файлы', extensions: ['*'] }],
    });
    return r.canceled || !r.filePaths[0] ? null : r.filePaths[0];
  },
  'backup:peek': (_e, password, filePath) => backupUpload('/api/backup/peek', password, filePath),
  'backup:restore': (_e, password, filePath) => backupUpload('/api/backup/restore', password, filePath),
  'app:relaunch': () => { relaunchApp(); return true; },
  // «Сообщить о проблеме»: снимок окна, из которого просят, и снимок всего экрана (окно на мгновение прячется)
  'app:capture': async (e) => {
    const win = BrowserWindow.fromWebContents(e.sender);
    return (await win.webContents.capturePage()).toDataURL();
  },
  'app:captureScreen': async (e) => {
    const win = BrowserWindow.fromWebContents(e.sender);
    const d = screen.getDisplayNearestPoint(screen.getCursorScreenPoint());
    const wasVisible = win?.isVisible();
    if (wasVisible) { win.setOpacity(0); await new Promise((r) => setTimeout(r, 250)); }
    try {
      const sources = await desktopCapturer.getSources({ types: ['screen'], thumbnailSize: { width: Math.round(d.size.width * d.scaleFactor), height: Math.round(d.size.height * d.scaleFactor) } });
      const src = sources.find((s) => String(s.display_id) === String(d.id)) || sources[0];
      return src.thumbnail.toDataURL();
    } finally {
      if (wasVisible) win.setOpacity(1);
    }
  },
  'app:tempDir': async () => {
    const dir = path.join(app.getPath('temp'), 'OmniSliv');
    await fs.promises.mkdir(dir, { recursive: true });
    return dir;
  },
  'media:status': async () => {
    const exe = findFfmpeg();
    if (!exe) return { installed: false, path: null, version: null };
    try {
      const ver = await new Promise((resolve) => {
        execFile(exe, ['-version'], { timeout: 3000 }, (err, stdout) => {
          if (err || !stdout) return resolve('FFmpeg');
          const firstLine = stdout.split('\n')[0] || 'FFmpeg';
          resolve(firstLine.trim());
        });
      });
      return { installed: true, path: exe, version: ver };
    } catch {
      return { installed: true, path: exe, version: 'FFmpeg' };
    }
  },
  'media:cancel': (_e, id) => {
    if (id && activeMediaConverts.has(id)) {
      const cp = activeMediaConverts.get(id);
      try { cp.kill('SIGKILL'); } catch {}
      activeMediaConverts.delete(id);
      return true;
    } else if (!id) {
      for (const [, cp] of activeMediaConverts) {
        try { cp.kill('SIGKILL'); } catch {}
      }
      activeMediaConverts.clear();
      return true;
    }
    return false;
  },
  'media:convert': async (e, opts) => {
    const exe = findFfmpeg();
    if (!exe) throw new Error('FFmpeg не найден. Установите FFmpeg в модуле конвертера.');

    const {
      id = String(Date.now()),
      src,
      destDir,
      targetFormat = 'mp3',
      bitrate = '192k',
      resolution = '',
      quality = '23',
      mode = 'auto',
      coverImage = null,
      visualizer = false
    } = opts || {};

    if (!src || !fs.existsSync(src)) throw new Error('Исходный файл не существует: ' + src);

    const ext = path.extname(src).toLowerCase().replace('.', '');
    const baseName = path.basename(src, path.extname(src));
    const outDir = destDir && fs.existsSync(destDir) ? destDir : path.dirname(src);
    const outExt = targetFormat.toLowerCase().replace('.', '');
    let outPath = path.join(outDir, `${baseName}.${outExt}`);

    if (outPath.toLowerCase() === src.toLowerCase()) {
      outPath = path.join(outDir, `${baseName}_converted.${outExt}`);
    }

    let args = ['-y'];
    const audioFormats = ['mp3', 'wav', 'aac', 'm4a', 'flac', 'ogg', 'opus', 'wma'];
    const videoFormats = ['mp4', 'webm', 'mkv', 'avi', 'mov', 'flv', 'wmv'];

    if (mode === 'copy') {
      args.push('-i', src, '-vn', '-c:a', 'copy', outPath);
    } else if (outExt === 'gif') {
      const fps = opts.fps || 15;
      const width = opts.gifWidth || 480;
      args.push('-i', src, '-vf', `fps=${fps},scale=${width}:-1:flags=lanczos,split[s0][s1];[s0]palettegen[p];[s1][p]paletteuse`, outPath);
    } else if (audioFormats.includes(outExt)) {
      args.push('-i', src, '-vn');
      if (outExt === 'mp3') args.push('-c:a', 'libmp3lame', '-b:a', bitrate);
      else if (outExt === 'wav') args.push('-c:a', 'pcm_s16le');
      else if (outExt === 'aac' || outExt === 'm4a') args.push('-c:a', 'aac', '-b:a', bitrate);
      else if (outExt === 'flac') args.push('-c:a', 'flac');
      else if (outExt === 'ogg') args.push('-c:a', 'libvorbis', '-q:a', '5');
      else if (outExt === 'opus') args.push('-c:a', 'libopus', '-b:a', bitrate);
      else args.push('-c:a', 'aac', '-b:a', bitrate);
      args.push(outPath);
    } else if (videoFormats.includes(outExt)) {
      const isInputAudio = audioFormats.includes(ext);
      if (isInputAudio) {
        if (coverImage && fs.existsSync(coverImage)) {
          args.push('-loop', '1', '-i', coverImage, '-i', src);
          args.push('-c:v', 'libx264', '-tune', 'stillimage', '-c:a', 'aac', '-b:a', bitrate, '-pix_fmt', 'yuv420p', '-shortest', outPath);
        } else if (visualizer) {
          args.push('-i', src);
          args.push('-filter_complex', '[0:a]showwaves=s=1280x720:mode=cline:colors=0x7c5cff[v]', '-map', '[v]', '-map', '0:a');
          args.push('-c:v', 'libx264', '-c:a', 'aac', '-b:a', bitrate, '-pix_fmt', 'yuv420p', '-shortest', outPath);
        } else {
          args.push('-f', 'lavfi', '-i', 'color=c=0x131722:s=1280x720:r=30', '-i', src);
          args.push('-c:v', 'libx264', '-c:a', 'aac', '-b:a', bitrate, '-pix_fmt', 'yuv420p', '-shortest', outPath);
        }
      } else {
        args.push('-i', src);
        if (resolution && resolution !== 'original') {
          const resMap = { '1080p': 'scale=-2:1080', '720p': 'scale=-2:720', '480p': 'scale=-2:480' };
          if (resMap[resolution]) args.push('-vf', resMap[resolution]);
        }
        if (outExt === 'webm') {
          args.push('-c:v', 'libvpx-vp9', '-crf', quality || '28', '-b:v', '0', '-c:a', 'libopus', '-b:a', '128k');
        } else {
          args.push('-c:v', 'libx264', '-preset', 'medium', '-crf', quality || '23', '-c:a', 'aac', '-b:a', bitrate);
        }
        args.push(outPath);
      }
    } else {
      args.push('-i', src, outPath);
    }

    return new Promise((resolve, reject) => {
      const cp = spawn(exe, args, { windowsHide: true });
      activeMediaConverts.set(id, cp);

      let totalDurationSec = 0;
      let stderrLog = '';

      cp.stderr.on('data', (chunk) => {
        const text = chunk.toString();
        stderrLog += text;

        if (!totalDurationSec) {
          const mDur = text.match(/Duration:\s*(\d+):(\d+):(\d+\.?\d*)/);
          if (mDur) {
            totalDurationSec = parseInt(mDur[1], 10) * 3600 + parseInt(mDur[2], 10) * 60 + parseFloat(mDur[3]);
          }
        }

        const mTime = text.match(/time=\s*(\d+):(\d+):(\d+\.?\d*)/);
        const mSpeed = text.match(/speed=\s*([\d\.]+)x/);
        if (mTime && totalDurationSec > 0) {
          const curSec = parseInt(mTime[1], 10) * 3600 + parseInt(mTime[2], 10) * 60 + parseFloat(mTime[3]);
          const percent = Math.min(99, Math.round((curSec / totalDurationSec) * 100));
          const speed = mSpeed ? mSpeed[1] + 'x' : '';
          try {
            e.sender.send('media:progress', { id, percent, speed, time: curSec, total: totalDurationSec, status: 'converting' });
          } catch {}
        }
      });

      cp.on('error', (err) => {
        activeMediaConverts.delete(id);
        reject(new Error('Ошибка запуска FFmpeg: ' + err.message));
      });

      cp.on('close', async (code) => {
        activeMediaConverts.delete(id);
        if (code === 0 && fs.existsSync(outPath)) {
          try {
            const stat = await fs.promises.stat(outPath);
            e.sender.send('media:progress', { id, percent: 100, status: 'done', outPath, size: stat.size });
            resolve({ path: outPath, size: stat.size, name: path.basename(outPath) });
          } catch {
            resolve({ path: outPath, size: 0, name: path.basename(outPath) });
          }
        } else {
          const lines = stderrLog.trim().split('\n').filter(Boolean);
          const errDetail = lines.slice(-3).join(' ') || `FFmpeg завершился с кодом ${code}`;
          reject(new Error(`Конвертация не удалась (${code}): ${errDetail.slice(-200)}`));
        }
      });
    });
  },
  'widget:open': (_e, type, opts) => openWidget(type, opts),
  'widget:list': () => Object.entries(WIDGETS).map(([type, d]) => ({ type, title: d.title })),
  'widget:menu': (e) => widgetMenu(BrowserWindow.fromWebContents(e.sender)),
  'widget:layerMenu': (e) => layerMenu(BrowserWindow.fromWebContents(e.sender)),
  // панель на самом виджете: закрепить, спрятать панель и т. п.
  'widget:self': (e, patch) => {
    const [id] = widgetOf(e.sender);
    const p = {};
    for (const k of ['locked', 'bar', 'layer', 'dock', 'opacity']) if (patch && k in patch) p[k] = patch[k];
    return id ? updateWidget(id, p) : null;
  },
  'widget:dragStart': (e) => {
    const [, entry] = widgetOf(e.sender);
    if (entry) dragStart(entry);
  },
  'widget:close': (e) => BrowserWindow.fromWebContents(e.sender)?.close(),
  'widget:instances': () => [...widgets.entries()].filter(([, w]) => !w.win.isDestroyed()).map(([id, w]) => widgetInfo(id, w)),
  'widget:update': (_e, id, patch) => updateWidget(id, patch),
  'widget:closeId': (_e, id) => widgets.get(id)?.win.close(),
  'widget:docks': () => DOCKS,
  'widget:layers': () => LAYERS,
  // Виджет сообщил размер содержимого — подгоняем окно.
  'widget:fit': (e, size) => {
    const entry = [...widgets.values()].find((w) => w.win.webContents === e.sender);
    if (entry && WIDGETS[entry.type]?.bare) fitWidget(entry, size.w, size.h);
  },
  'window:close': (e) => BrowserWindow.fromWebContents(e.sender)?.close(),
  'overlay:open': (_e, mode) => openOverlay(mode),
  // Окно оверлея ждёт здесь, пока его не позовут (пипетка, линейка, маркер).
  'overlay:init': (e) => new Promise((resolve) => {
    const o = overlayOf(e.sender);
    if (!o) return resolve(null);
    if (o.pending) {
      resolve(o.pending);
      o.pending = null;
    } else o.waiting = resolve;
  }),
  // Окно нарисовало кадр — показываем. На разных DPI Windows может выставить размер неточно, поэтому bounds ещё раз.
  'overlay:ready': (e, session) => {
    const o = overlayOf(e.sender);
    if (!o?.used || session !== overlaySession) return;
    o.win.setBounds(o.display.bounds);
    if (!IS_PACKAGED) console.log(`[overlay] экран ${o.display.id} готов за ${Date.now() - o.t0} мс`);
    // Показываем прозрачным: до первого свежего кадра Windows может вывести картинку прошлого открытия.
    o.win.setOpacity(0);
    if (o.active) {
      o.win.show();
      o.win.focus();
    } else o.win.showInactive();
    o.win.webContents.send('overlay:shown', session);
    setTimeout(() => {
      if (session === overlaySession && o.used && !o.win.isDestroyed()) o.win.setOpacity(1);
    }, 150); // на случай, если кадр не отчитался
  },
  'overlay:painted': (e, session) => {
    const o = overlayOf(e.sender);
    if (o?.used && session === overlaySession) o.win.setOpacity(1);
  },
  // Курсор перешёл на другой экран: клавиши (стрелки, Esc, Ctrl+Z) должны идти туда.
  'overlay:focus': (e, session) => {
    const o = overlayOf(e.sender);
    if (o?.used && session === overlaySession && !o.win.isFocused()) o.win.focus();
  },
  // Маркер: инструмент, цвет и толщина общие для всех экранов.
  'overlay:sync': (e, session, state) => {
    if (session !== overlaySession || !overlayOf(e.sender)?.used) return;
    for (const o of overlays.values()) if (o.used && !o.win.isDestroyed() && o.win.webContents.id !== e.sender.id) o.win.webContents.send('overlay:sync', session, state);
  },
  'overlay:close': (e, session) => {
    if (session === overlaySession && overlayOf(e.sender)?.used) closeOverlays();
  },
  'overlay:region': (e, session, region) => {
    if (session !== overlaySession || !overlayOf(e.sender)?.used) return;
    closeOverlays();
    openOcrWindow(region);
  },
  'ocr:open': (_e, mode) => openOverlay(mode === 'live' ? 'ocrlive' : 'ocr'),
  'clippop:hide': () => { if (clipPopWin && !clipPopWin.isDestroyed()) clipPopWin.hide(); },
  'clippop:open': () => openClipPopup(),
  'ocr:close': (e) => BrowserWindow.fromWebContents(e.sender)?.close(),
  'overlay:picked': async (_e, color) => {
    const history = [color, ...(settings.picker?.history || []).filter((x) => x !== color)].slice(0, 30);
    settings = { ...settings, picker: { ...(settings.picker || {}), history } };
    await backend.request('/api/settings', { method: 'PATCH', body: { picker: { history } } }).catch(() => {});
    mainWin?.webContents.send('picker:picked', color);
  },
  'overlay:save': async (_e, dataUrl) => {
    const img = nativeImage.createFromDataURL(dataUrl);
    await copyImage(img);
    const dir = path.join(app.getPath('pictures'), 'OmniSliv');
    await fs.promises.mkdir(dir, { recursive: true });
    const stamp = new Date().toISOString().replace(/[:T]/g, '-').slice(0, 19);
    const file = path.join(dir, `screen-${stamp}.png`);
    await fs.promises.writeFile(file, img.toPNG());
    new Notification({ title: 'Снимок сохранён', body: `${file}
Картинка скопирована в буфер обмена`, icon: ICON_PNG }).show();
    return file;
  },
  'palette:ready': (e) => {
    if (paletteWin?.webContents !== e.sender) return;
    paletteReady = true;
    if (!paletteOpenPending) return;
    paletteOpenPending = false;
    showPalette();
  },
  'palette:hide': () => paletteWin?.hide(),
  'palette:resize': (_e, h) => {
    if (!paletteWin) return;
    const [w] = paletteWin.getSize();
    paletteWin.setSize(w, Math.max(76, Math.min(560, Math.round(h))));
  },
  'main:show': (_e, module, params) => showMain(module, params),
  'mixer:hide': () => mixerWin?.hide(),
  // Прицел: окно готово / нужен другой размер окна / живой вид из настроек (до сохранения) / список мониторов.
  'crosshair:ready': () => {
    xhReady = true;
    placeCrosshair();
    sendCrosshair();
    if (xhConf().enabled && xhWin && !xhWin.isDestroyed()) {
      xhWin.showInactive();
      xhTop();
    }
  },
  'crosshair:size': (_e, n) => {
    const v = Math.max(16, Math.min(2000, Math.round(Number(n) || 64)));
    if (v === xhSize) return;
    xhSize = v;
    placeCrosshair();
    sendCrosshair();
  },
  'crosshair:preview': (_e, style) => {
    xhPreview = style && typeof style === 'object' ? style : null;
    sendCrosshair();
  },
  'crosshair:displays': () => {
    const primary = screen.getPrimaryDisplay().id;
    return screen.getAllDisplays().map((d, i) => ({
      id: String(d.id),
      label: `Монитор ${i + 1}: ${Math.round(d.size.width * d.scaleFactor)}×${Math.round(d.size.height * d.scaleFactor)}${d.id === primary ? ' (основной)' : ''}`,
      primary: d.id === primary,
    }));
  },
  'clicker:open': (_e, tab) => openClicker(tab),
  // Окно автокликера сворачивается, пока пользователь указывает точку или записывает макрос.
  'window:minimize': (e) => BrowserWindow.fromWebContents(e.sender)?.minimize(),
  'window:restore': (e) => {
    const w = BrowserWindow.fromWebContents(e.sender);
    if (!w) return;
    if (w.isMinimized()) w.restore();
    w.show();
    w.focus();
  },
  'window:setOnTop': (e, on) => BrowserWindow.fromWebContents(e.sender)?.setAlwaysOnTop(!!on),
  // Звонки: вид окна, возврат к звонку из мессенджера, полный экран и что можно показать при демонстрации экрана
  'call:mode': (_e, mode) => setCallMode(mode),
  'call:focus': () => focusCallWindow(),
  'call:fullscreen': (e) => { const w = BrowserWindow.fromWebContents(e.sender); if (w) w.setFullScreen(!w.isFullScreen()); return w?.isFullScreen(); },
  'call:sources': async () => {
    const list = await desktopCapturer.getSources({ types: ['screen', 'window'], thumbnailSize: { width: 320, height: 180 }, fetchWindowIcons: true }).catch(() => []);
    const own = callWin && !callWin.isDestroyed() ? callWin.getMediaSourceId() : '';
    return list.filter((s) => s.id !== own && !s.thumbnail.isEmpty()).map((s) => ({
      id: s.id, name: s.name, screen: s.id.startsWith('screen:'), thumb: s.thumbnail.toDataURL(), icon: s.appIcon && !s.appIcon.isEmpty() ? s.appIcon.toDataURL() : null,
    }));
  },
  // Ярлык OmniDesk на рабочем столе; monitor — номер монитора Windows, в центр которого поставить значок.
  'app:desktopShortcut': async (_e, monitor) => {
    const o = shortcutOptions();
    const r = await backend.request('/api/shell/desktop-shortcut', {
      method: 'POST',
      body: { name: 'OmniSliv', target: o.target, args: o.args || null, workDir: o.cwd, icon: o.icon, monitor },
    });
    tagShortcut(r.path); // AppUserModelID — чтобы закреплённый ярлык и окно были одной кнопкой
    return r;
  },
  'mouse:toggle-hud': () => toggleMouseHud(),
  'mouse:show-hud': () => showMouseHud(),
  'mouse:hide-hud': () => { if (mouseHudWin && !mouseHudWin.isDestroyed()) mouseHudWin.hide(); },
  'standalone:open': (_e, module) => openStandalone(module),
};
for (const [ch, fn] of Object.entries(handlers)) ipcMain.handle(ch, fn);

ipcMain.on('player:cmd', (_e, cmd) => mainWin?.webContents.send('player:cmd', cmd));

// ---------------------------------------------------------------- ярлыки Windows
// Windows использует значок ярлыка с тем же AppUserModelID, что у приложения.
function shortcutOptions() {
  return {
    target: process.execPath,
    args: IS_PACKAGED ? '' : `"${app.getAppPath()}"`,
    cwd: IS_PACKAGED ? path.dirname(process.execPath) : app.getAppPath(),
    icon: IS_PACKAGED ? process.execPath : ICON,
    iconIndex: 0,
    appUserModelId: APP_ID,
    description: 'OmniSliv — всё в одном',
  };
}
function tagShortcut(file, repairMissingTarget = false) {
  try {
    const link = shell.readShortcutLink(file);
    const { target, cwd, icon, iconIndex, appUserModelId } = shortcutOptions();
    if (link.target.toLowerCase() !== target.toLowerCase()) {
      // Старый ярлык с этим ID может скрыть значок даже при запуске нового exe напрямую.
      if (repairMissingTarget && link.appUserModelId === APP_ID &&
          path.basename(link.target).toLowerCase() === 'omnisliv.exe' && !fs.existsSync(link.target)) {
        shell.writeShortcutLink(file, 'update', { target, cwd, icon, iconIndex });
      }
      return;
    }
    if (link.appUserModelId !== appUserModelId || (link.icon || '').toLowerCase() !== icon.toLowerCase() || link.iconIndex !== iconIndex) {
      shell.writeShortcutLink(file, 'update', { appUserModelId, icon, iconIndex });
    }
  } catch {}
}
function ensureWindowsShortcuts() {
  if (process.platform !== 'win32') return;
  const roaming = app.getPath('appData');
  const programs = path.join(roaming, 'Microsoft', 'Windows', 'Start Menu', 'Programs');
  if (!IS_PACKAGED) {
    const start = path.join(programs, 'OmniDesk (разработка).lnk');
    try {
      // Переписываем, только если ярлык другой: перезапись при каждом старте совпадала с появлением кнопки на панели
      // задач — Windows не находила ярлык в этот миг и ставила значок electron.exe (атом).
      const want = shortcutOptions();
      let same = false;
      try {
        const cur = shell.readShortcutLink(start);
        same = ['target', 'args', 'cwd', 'icon', 'appUserModelId'].every((k) => String(cur[k] || '').toLowerCase() === String(want[k] || '').toLowerCase()) && (cur.iconIndex || 0) === want.iconIndex;
      } catch {}
      if (!same) shell.writeShortcutLink(start, fs.existsSync(start) ? 'replace' : 'create', want);
    } catch (e) {
      console.error('start menu shortcut', e);
    }
  }
  if (!IS_PACKAGED) migrateElectronShortcuts();
  tagShortcut(path.join(programs, 'OmniSliv', 'OmniSliv.lnk'));
  tagShortcut(path.join(programs, 'OmniSliv.lnk'), IS_PACKAGED);
  tagShortcut(path.join(app.getPath('desktop'), 'OmniSliv.lnk'), IS_PACKAGED);
  const taskbar = path.join(roaming, 'Microsoft', 'Internet Explorer', 'Quick Launch', 'User Pinned', 'TaskBar');
  tagShortcut(path.join(taskbar, 'OmniSliv.lnk'), IS_PACKAGED);
  fixForeignShortcuts();
}

// Старые ярлыки разработки вели на node_modules\electron\dist\electron.exe — в диспетчере задач это «Electron».
// Ярлыки OmniDesk переводим на runtime\OmniDesk.exe (в том числе битые — от удалённых копий проекта),
// а «Electron.lnk», который движок сам клал в «Пуск», удаляем.
function migrateElectronShortcuts() {
  if (process.platform !== 'win32' || path.basename(process.execPath).toLowerCase() !== 'omnidesk.exe') return;
  const isElectronExe = (t) => /[\\/]node_modules[\\/]electron[\\/]dist[\\/]electron\.exe$/i.test(String(t || ''));
  const want = shortcutOptions();
  const dirs = [path.join(app.getPath('appData'), 'Microsoft', 'Windows', 'Start Menu', 'Programs'), app.getPath('desktop')];
  for (const dir of dirs) {
    let files = [];
    try { files = fs.readdirSync(dir).filter((f) => f.toLowerCase().endsWith('.lnk')); } catch { continue; }
    for (const f of files) {
      const file = path.join(dir, f);
      let link;
      try { link = shell.readShortcutLink(file); } catch { continue; }
      // Ярлык, который движок сам кладёт в «Пуск» (для уведомлений), — на OmniDesk.exe, но без папки проекта:
      // открыл бы пустой движок. Дописываем аргументы.
      if (String(link.target || '').toLowerCase() === process.execPath.toLowerCase() && !String(link.args || '').trim()) {
        try {
          const { args, cwd, icon, iconIndex, appUserModelId } = want;
          shell.writeShortcutLink(file, 'update', { args, cwd, icon, iconIndex, appUserModelId });
        } catch (e) {
          console.error('shortcut', f, e.message);
        }
        continue;
      }
      if (!isElectronExe(link.target)) continue;
      try {
        if (/^electron\.lnk$/i.test(f)) fs.unlinkSync(file);
        else if (/omnidesk/i.test(f) || link.appUserModelId === APP_ID) {
          const { target, args, cwd, icon, iconIndex, appUserModelId } = want;
          shell.writeShortcutLink(file, 'update', { target, args, cwd, icon, iconIndex, appUserModelId });
        }
      } catch (e) {
        console.error('shortcut', f, e.message);
      }
    }
  }
}

// Electron в разработке сама кладёт в «Пуск» ярлык «Electron.lnk» с нашим AppUserModelID (нужен для уведомлений Windows),
// но без значка — и панель задач берёт значок оттуда: атом вместо OmniDesk. Ставим в такие ярлыки наш значок.
async function fixForeignShortcuts() {
  if (process.platform !== 'win32') return;
  const want = shortcutOptions();
  const dir = path.join(app.getPath('appData'), 'Microsoft', 'Windows', 'Start Menu', 'Programs');
  let files = [];
  try {
    files = (await fs.promises.readdir(dir)).filter((f) => f.toLowerCase().endsWith('.lnk'));
  } catch {
    return;
  }
  for (const f of files) {
    await new Promise(setImmediate);
    const file = path.join(dir, f);
    try {
      const link = shell.readShortcutLink(file);
      if (link.appUserModelId !== APP_ID || link.target.toLowerCase() !== process.execPath.toLowerCase()) continue;
      if (String(link.icon || '').toLowerCase() === want.icon.toLowerCase() && (link.iconIndex || 0) === want.iconIndex) continue;
      shell.writeShortcutLink(file, 'update', { icon: want.icon, iconIndex: want.iconIndex });
    } catch {}
  }
}

// ---------------------------------------------------------------- запуск
function fileFromArgv(argv) {
  return argv.slice(1).find((a) => !a.startsWith('-') && a !== '.' && fs.existsSync(a) && fs.statSync(a).isFile()) || null;
}

app.on('second-instance', (_e, argv) => {
  // Запуск ещё идёт (ключ не проверен): повторный клик по ярлыку — просто показать окно, когда загрузится.
  // Раньше тут открывалось окно активации, хотя ключ действующий.
  if (!startupDone) { showAfterStart = true; return; }
  // клавиша приложения Windows («Калькулятор», «Почта»…), переназначенная на OmniDesk через реестр AppKey
  const remap = argv.find((a) => a.startsWith('--omni-remap='))?.slice(13);
  if (remap) {
    backend.request('/api/remaps').then((d) => {
      const r = (d?.rules || []).find((x) => x.id === remap && x.enabled);
      if (r) executeRemap(r.action, r.customTarget);
    }).catch(() => {});
    return;
  }
  const f = fileFromArgv(argv);
  if (f) showMain('viewer', { path: f });
  else showMain();
});

// ---------------------------------------------------------------- быстрый запуск
// Раньше окно создавалось только после полного запуска бэкенда (1–3 с) и четырёх запросов по очереди.
// Теперь: настройки читаем прямо из файла (оформление окна), окно и интерфейс грузятся одновременно с бэкендом,
// если при прошлом запуске ключ был действующим (иначе — как раньше: сначала проверка ключа).
let backendReady = Promise.resolve();
const startT0 = Date.now();
const startLog = [];
const mark = (what) => startLog.push(`${what} +${Date.now() - startT0} мс`);
function readSettingsFile() {
  try {
    const dir = process.env.OMNI_DATA || app.getPath('userData');
    return JSON.parse(fs.readFileSync(path.join(dir, 'settings.json'), 'utf8').replace(/^\uFEFF/, ''));
  } catch { return {}; }
}

let startShown = false;
// Интерфейс для приложения на телефоне (шлюз бэкенда отдаёт его по /ui). В установленной версии файлы лежат в app.asar,
// который бэкенд читать не умеет, — копируем нужные папки один раз на версию в %LOCALAPPDATA%\OmniDesk\ui-<версия>.
function prepareMobileUi() {
  if (!IS_PACKAGED) {
    process.env.OMNI_UI_DIR = app.getAppPath();
    process.env.OMNI_APK = path.join(app.getAppPath(), 'android', 'app', 'build', 'outputs', 'apk', 'release', 'app-release.apk');
    return;
  }
  const dest = path.join(app.getPath('appData'), '..', 'Local', 'OmniSliv', `ui-${app.getVersion()}`);
  process.env.OMNI_UI_DIR = dest;
  if (fs.existsSync(path.join(dest, '.ready'))) return;
  setTimeout(async () => {
    try {
      const base = app.getAppPath();
      const copy = async (src, dst) => {
        await fs.promises.mkdir(dst, { recursive: true });
        for (const entry of await fs.promises.readdir(src, { withFileTypes: true })) {
          const from = path.join(src, entry.name);
          const to = path.join(dst, entry.name);
          if (entry.isDirectory()) await copy(from, to);
          else await fs.promises.writeFile(to, await fs.promises.readFile(from));
        }
      };
      for (const rel of ['renderer', 'assets', 'node_modules/lucide/dist/umd', 'node_modules/marked/lib']) {
        const src = path.join(base, rel);
        if (fs.existsSync(src)) await copy(src, path.join(dest, rel));
      }
      await fs.promises.writeFile(path.join(dest, '.ready'), app.getVersion());
    } catch (e) { console.error('[телефон] интерфейс не скопирован:', e.message); }
  }, 4000);
}

app.whenReady().then(async () => {
  mark('electron готов');
  prepareMobileUi();
  // запуск затянулся — пишем в журнал, на каком этапе стоим (иначе при «вечном» запуске журнал пустой)
  for (const s of [30, 120]) setTimeout(() => { if (!startShown) { mark(`ждём уже ${s} с`); writeStartLog(); startLog.pop(); } }, s * 1000);
  settings = readSettingsFile();
  pendingFile = fileFromArgv(process.argv);
  backendReady = backend.start();
  backendReady.catch(() => {});
  ensureWindowsShortcuts();
  createMainWindow(false);
  try {
    await backendReady;
    mark('бэкенд готов');
  } catch (e) {
    dialog.showErrorBox('OmniSliv', `Не удалось запустить C# бэкенд:\n${e.message}\n\nСоберите его командой: npm run backend:build`);
    app.exit(1);
    return;
  }
  backend.on('restarted', () => mainWin?.webContents.send('backend:changed'));
  backend.on('fatal', (e) => dialog.showErrorBox('OmniSliv', `Бэкенд остановлен: ${e.message}`));

  startupDone = true;
  startUpdates();

  // Готовим окна и прогреваем захват, пока загружаются параметры и меню.
  ensureOverlays();
  backend.requestBuffer('/api/screen/capture?x=0&y=0&w=1&h=1').catch(() => {});
  // четыре запроса — параллельно (раньше по очереди)
  const [s1, a1, st1, hk1] = await Promise.all(['/api/settings', '/api/awake', '/api/streamer', '/api/hotkeys'].map((u) => backend.request(u).catch(() => null)));
  if (s1) settings = s1;
  if (a1) awakeState = a1;
  if (st1) streamerState = st1;
  if (hk1) hookActive = hk1.active;
  connectEvents();
  mark('настройки получены');
  setTimeout(fixForeignShortcuts, 8000); // Electron может создать свой ярлык позже — при первом уведомлении
  const hidden = (process.argv.includes('--hidden') || settings.startMinimized) && !showAfterStart;
  if (hidden) { startShown = true; mark('запуск в трей'); writeStartLog(); }
  const early = !!mainWin;
  if (!early) createMainWindow(!hidden);
  // отметку «окно показано» вешаем до show(): если интерфейс уже готов, окно показывается сразу
  mainWin?.once?.('show', () => { startShown = true; mark('окно показано'); console.log('[запуск] ' + startLog.join(', ')); writeStartLog(); });
  if (early && !hidden) {
    // окно уже загружает интерфейс: показываем, как только он готов (или сразу, если уже готов)
    applyMaterial(true);
    if (mainWinReady) { mainWin.show(); mainWin.focus(); } else mainWin.once('ready-to-show', () => { mainWin?.show(); mainWin?.focus(); });
  }
  createTray();
  const failedHotkeys = applySettings(settings);
  // Сочетание занято другой программой — иначе оно просто молча «не работает».
  if (failedHotkeys.length && Notification.isSupported()) {
    const n = new Notification({ title: 'OmniSliv: горячие клавиши', body: `Заняты другой программой: ${failedHotkeys.join(', ')}. Назначьте другие в настройках.`, icon: ICON_PNG });
    n.on('click', () => showMain('settings'));
    n.show();
  }
  linuxClipboard.start(backend); // Linux: история буфера через Electron (в Windows буфер слушает бэкенд)
  if (process.platform === 'linux') backend.request('/api/hotkeys/extra').then((x) => { hotkeyExtras = Array.isArray(x) ? x : []; registerHotkeys(); }).catch(() => {});
  loadWorkspaces();
  backend.request('/api/media/state').then((s) => { mediaState = s; rebuildTray(); }).catch(() => {});
  backend.request('/api/media/volume').then((v) => { mediaVolume = v; rebuildTraySoon(); }).catch(() => {});
  loadAudioTray();
  for (const w of settings.widgets || []) openWidget(w.type, w.opts, w);
  for (const ev of ['display-added', 'display-removed', 'display-metrics-changed']) screen.on(ev, debounce(() => {
    if (!overlayOpen) ensureOverlays();
    for (const w of widgets.values()) applyDock(w);
    placeCrosshair(); // монитор прицела мог смениться разрешением или масштабом
    sendCrosshair();
  }, 500));
  booster.start({
    backend,
    send: (type, data) => mainWin?.webContents.send('gb:event', type, data),
    notify,
    onTray: debounce(rebuildTray, 150),
    quit: () => {
      quitting = true;
      app.quit();
    },
    scanDelay: process.env.OMNI_SHOTS ? 500 : 8000,
  }).catch((e) => console.error('booster', e));
  if (!IS_PACKAGED && process.env.OMNI_SHOTS) devScreenshots(process.env.OMNI_SHOTS, (process.env.OMNI_SHOT_MODULES || 'dashboard').split(','));
});

// Картинка в буфер обмена. В Electron 45 буфер — как navigator.clipboard: writeImage больше нет, только write([ClipboardItem]).
function copyImage(img) {
  return clipboard.write([new ClipboardItem({ 'image/png': new Blob([img.toPNG()], { type: 'image/png' }) })]);
}

// ---------------------------------------------------------------- ключ OmniDesk и обновления
let startupDone = false;
let showAfterStart = false;
let relaunching = false;

function relaunchApp() {
  if (relaunching) return;
  relaunching = true;
  quitting = true;
  app.relaunch({ args: process.argv.slice(1).filter((a) => a !== '--hidden') });
  app.quit();
}

// Только для разработки: обходит модули и сохраняет скриншоты главного окна (OMNI_SHOTS=папка).
async function devScreenshots(dir, modules) {
  if (IS_PACKAGED) return; // инструмент снятия скриншотов (executeJavaScript из env) — только в dev-сборке
  await fs.promises.mkdir(dir, { recursive: true });
  const wait = (ms) => new Promise((r) => setTimeout(r, ms));
  await wait(2500);
  mainWin.show();
  for (const entry of modules) {
    // «booster?tab=games» — модуль с параметрами
    const [id, query] = entry.split('?');
    mainWin.webContents.send('navigate', id, Object.fromEntries(new URLSearchParams(query || '')));
    await wait(Number(process.env.OMNI_SHOT_DELAY || 2500));
    const img = await mainWin.webContents.capturePage();
    const name = entry.replace(/[^\w.-]+/g, '-').slice(0, 80);
    await fs.promises.writeFile(path.join(dir, `${name}.png`), img.toPNG());
    console.log('[shot]', name);
  }
  // OMNI_SHOT_EVAL — выполнить JS в главном окне и снять результат (например, открыть окно записи сочетания).
  if (process.env.OMNI_SHOT_EVAL) {
    await mainWin.webContents.executeJavaScript(process.env.OMNI_SHOT_EVAL).catch((e) => console.log('[shot] eval', e.message));
    await wait(Number(process.env.OMNI_SHOT_EVAL_WAIT || 2000));
    await fs.promises.writeFile(path.join(dir, 'x-eval.png'), (await mainWin.webContents.capturePage()).toPNG());
    console.log('[shot] x-eval');
    for (const [, w] of widgets) {
      if (w.win.isDestroyed()) continue;
      await fs.promises.writeFile(path.join(dir, `x-eval-widget-${w.type}.png`), (await w.win.webContents.capturePage()).toPNG());
      console.log('[shot] widget', w.type, JSON.stringify(w.win.getBounds()), w.dock);
    }
  }
  console.log('[shot] displays', screen.getAllDisplays().map((d) => `${d.id}:${d.bounds.width}x${d.bounds.height}@${d.scaleFactor}`).join(' '));
  if (process.env.OMNI_SHOT_EXTRA) {
    const snap = async (win, name) => {
      const img = await win.webContents.capturePage();
      await fs.promises.writeFile(path.join(dir, `${name}.png`), img.toPNG());
      console.log('[shot]', name);
    };
    const typeInPalette = async (text) => {
      await paletteWin.webContents.executeJavaScript(`(() => { const i = document.querySelector('input'); i.value = ${JSON.stringify(text)}; i.dispatchEvent(new Event('input')); })()`);
      await wait(1800);
    };
    togglePalette();
    await wait(1200);
    await snap(paletteWin, 'x-palette-empty');
    await typeInPalette('calc 256*8');
    await snap(paletteWin, 'x-palette-calc');
    await typeInPalette('100 usd в rub');
    await snap(paletteWin, 'x-palette-currency');
    await typeInPalette('timer 10m Чай');
    await snap(paletteWin, 'x-palette-timer');
    paletteWin.hide();
    for (const t of ['clock', 'stats', 'timers']) openWidget(t);
    const testTimer = await backend.request('/api/timers/quick', { method: 'POST', body: { spec: '2s', label: 'Тест сигнала' } });
    await wait(5000);
    for (const [id, w] of widgets) await snap(w.win, 'x-widget-' + w.type);
    for (const r of rings) await snap(r, 'x-ring');
    for (const [, w] of widgets) w.win.close();
    for (const r of rings) r.close();
    if (testTimer?.id) await backend.request(`/api/timers/${testTimer.id}`, { method: 'DELETE' }).catch(() => {});
    for (const mode of ['picker', 'ruler', 'marker']) {
      await openOverlay(mode);
      await wait(1800);
      for (let i = 0; i < 30 && [...overlays.values()].some((x) => x.used && !x.win.isVisible()); i++) await wait(100);
      for (const o of [...overlays.values()].filter((x) => x.used && x.win.isVisible())) await snap(o.win, `x-overlay-${mode}-${o.display.id}`).catch((e) => console.log('[shot] ошибка', e.message));
      closeOverlays();
      await wait(500);
    }
  }
  quitting = true;
  app.quit();
}

// Перед выходом бустер отключается: ядро в службе Game Booster само не остановится.
let boosterStopped = false;
app.on('before-quit', (e) => {
  quitting = true;
  if (boosterStopped) return;
  e.preventDefault();
  // виджеты из слоя обоев убираем, пока бэкенд жив, и перерисовываем обои — иначе останутся чёрные следы
  const below = [...widgets.values()].filter((w) => w.layer === 'below' && !w.win.isDestroyed());
  const cleanWallpaper = below.length
    ? (below.forEach((w) => w.win.destroy()), backend.request('/api/desk/repaint', { method: 'POST' }).catch(() => {}))
    : Promise.resolve();
  Promise.all([cleanWallpaper, booster.shutdown().catch(() => {})]).finally(() => {
    boosterStopped = true;
    app.quit();
  });
});
app.on('will-quit', () => {
  globalShortcut.unregisterAll();
  backend.stop();
  if (!relaunching) updater?.install();
});
app.on('window-all-closed', () => {
  // приложение живёт в трее
});

function debounce(fn, ms) {
  let t;
  return (...a) => {
    clearTimeout(t);
    t = setTimeout(() => fn(...a), ms);
  };
}
