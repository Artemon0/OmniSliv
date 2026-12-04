// Поиск установленных игр, запущенных процессов и запуск игр.
// Откуда берём игры:
//   Steam      — appmanifest_*.acf во всех библиотеках;
//   Epic       — манифесты лаунчера (*.item);
//   GOG, Ubisoft, Rockstar — их ключи в реестре;
//   EA, Battle.net, Riot   — «Установка и удаление программ» (издатель);
//   Xbox       — папки XboxGames\*\Content;
//   остальное  — список игр Windows (Xbox Game Bar запоминает каждую запущенную игру),
//                программы, стоящие в папках вроде C:\Games, и соседние папки этих игр.
const fs = require('fs');
const os = require('os');
const path = require('path');
const { execFile, spawn } = require('child_process');

const PROGRAM_DATA = process.env.ProgramData || 'C:\\ProgramData';

// Лаунчеры в том порядке, в каком их показываем во вкладках.
const SOURCES = ['steam', 'epic', 'rockstar', 'riot', 'battlenet', 'ea', 'ubisoft', 'gog', 'xbox', 'other', 'apps'];

function run(cmd, args) {
  return new Promise((resolve) => {
    execFile(cmd, args, { windowsHide: true, maxBuffer: 64 << 20 }, (err, stdout) => resolve(err ? '' : stdout));
  });
}

// Всё из реестра — одним вызовом PowerShell: reg.exe отдаёт кириллицу в кодировке консоли и её не прочитать.
// Скрипт идёт через stdin целиком (-Command - читает построчно и ломает многострочные блоки);
// политика выполнения скриптов на него не действует — это не файл .ps1.
const REGISTRY_PS = String.raw`
$ErrorActionPreference = 'SilentlyContinue'
[Console]::OutputEncoding = New-Object System.Text.UTF8Encoding $false
# Реестр читаем через .NET: командлеты Get-ItemProperty в десятки раз медленнее.
$HKLM = [Microsoft.Win32.Registry]::LocalMachine
$HKCU = [Microsoft.Win32.Registry]::CurrentUser
function Each($root, $path, $fields) {
  $k = $root.OpenSubKey($path)
  if (-not $k) { return }
  foreach ($name in $k.GetSubKeyNames()) {
    $s = $k.OpenSubKey($name)
    if (-not $s) { continue }
    $o = @{ key = $name }
    foreach ($f in $fields.Keys) { $o[$f] = $s.GetValue($fields[$f]) }
    $s.Close()
    $o
  }
  $k.Close()
}
$r = @{}
$k = $HKCU.OpenSubKey('Software\Valve\Steam'); if ($k) { $r.steam = $k.GetValue('SteamPath') }
$u = @{ name = 'DisplayName'; publisher = 'Publisher'; location = 'InstallLocation'; icon = 'DisplayIcon'; uninstall = 'UninstallString' }
$r.programs = @(
  (Each $HKLM 'SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall' $u) +
  (Each $HKLM 'SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall' $u) +
  (Each $HKCU 'SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall' $u) | Where-Object { $_.name })
# Названия берём из свойств exe — только у игр не из Steam (у Steam свои названия).
$r.windowsGames = @(Each $HKCU 'System\GameConfigStore\Children' @{ exe = 'MatchedExeFullPath' } | ForEach-Object { $_.exe } |
  Where-Object { $_ -and $_ -notmatch '\\steamapps\\' -and [IO.File]::Exists($_) } | Sort-Object -Unique | ForEach-Object {
    $v = [Diagnostics.FileVersionInfo]::GetVersionInfo($_)
    @{ exe = $_; product = $v.ProductName; description = $v.FileDescription }
  })
$r.gog = @(Each $HKLM 'SOFTWARE\WOW6432Node\GOG.com\Games' @{ id = 'gameID'; name = 'gameName'; path = 'path'; exe = 'exe'; workingDir = 'workingDir'; args = 'launchParam' })
$r.ubisoft = @(Each $HKLM 'SOFTWARE\WOW6432Node\Ubisoft\Launcher\Installs' @{ dir = 'InstallDir' } | ForEach-Object { @{ id = $_.key; dir = $_.dir } })
$r.rockstar = @(Each $HKLM 'SOFTWARE\WOW6432Node\Rockstar Games' @{ dir = 'InstallFolder' } | Where-Object { $_.dir } | ForEach-Object { @{ name = $_.key; dir = $_.dir } })
$r | ConvertTo-Json -Depth 4 -Compress
`;

function runPs(script) {
  return new Promise((resolve) => {
    const ps = spawn('powershell', ['-NoProfile', '-NonInteractive', '-Command', '& ([scriptblock]::Create([Console]::In.ReadToEnd()))'], { windowsHide: true });
    // Поиск игр — фоновая работа: не мешаем игре и остальным программам.
    try { os.setPriority(ps.pid, os.constants.priority.PRIORITY_LOW); } catch {}
    let out = '';
    ps.stdout.on('data', (d) => { out += d; });
    ps.on('error', () => resolve(null));
    ps.on('close', () => {
      try { resolve(JSON.parse(out.replace(/^\uFEFF/, '').trim() || 'null')); } catch { resolve(null); }
    });
    ps.stdin.end(script);
  });
}

const readRegistry = async () => (await runPs(REGISTRY_PS)) || {};

// --- имена и папки ----------------------------------------------------------

// Старые установщики пишут русские названия в cp1251, а Windows читает их как latin1: «âåðñèÿ» → «версия».
function fixMojibake(s) {
  if (!/[\u00c0-\u00ff]{3,}/.test(s) || /[^\u0000-\u00ff]/.test(s)) return s;
  return new TextDecoder('windows-1251').decode(Buffer.from(s, 'latin1'));
}

function cleanName(raw) {
  let s = fixMojibake(String(raw || ''));
  // Названия папок из архивов: «Esports.Manager.2026-InsaneRamZes», «Dressmaker.Build.25482629».
  if (!/\s/.test(s) && /\w\.\w/.test(s)) {
    s = s.replace(/-[A-Za-z0-9]+$/, '').replace(/\./g, ' ').replace(/\s+build\s+\d+$/i, '');
  }
  return s
    .replace(/[™®©]/g, '')
    .replace(/,?\s*(версия|version|ver\.?|v\.?)\s*\d[\w.+-]*\s*$/i, '')
    .replace(/\s*\((x64|x86|64-bit|32-bit)\)\s*$/i, '')
    .replace(/_/g, ' ')
    .replace(/\s{2,}/g, ' ')
    .trim();
}

// Ключ для сравнения названий: без регистра, знаков и приписок вроде «Definitive Edition».
function nameKey(name) {
  return cleanName(name)
    .toLowerCase()
    .replace(/&/g, ' and ')
    .replace(/\b(game of the year|goty|definitive|complete|deluxe|gold|ultimate|imperial|anniversary|enhanced|remastered|legacy|standard|digital|edition|hd)\b/g, '')
    .replace(/[^a-zа-яё0-9]+/g, '');
}

const SUBDIR = /^(binaries|bin|bin64|bin32|win64|win32|x64|x86|retail|retailexe|shipping|game|base|engine|\d+(\.\d+)*)$/i;

// Корень игры по пути к exe: выходим из Binaries\Win64, bin\x64 и т. п.
// У игр на Unreal exe лежит в <Игра>\<Проект>\Binaries\Win64, а рядом с <Проект> — папка Engine.
function gameRoot(exe) {
  let dir = path.win32.dirname(exe);
  while (SUBDIR.test(path.win32.basename(dir)) && path.win32.dirname(dir) !== dir) dir = path.win32.dirname(dir);
  const parent = path.win32.dirname(dir);
  if (parent !== dir && fs.existsSync(path.win32.join(parent, 'Engine'))) dir = parent;
  return dir;
}

// Папки, которые нельзя пускать через сервер целиком: в них лежат не только игры.
function isGenericDir(dir) {
  const d = path.win32.normalize(dir).replace(/\\+$/, '').toLowerCase();
  if (/^[a-z]:$/.test(d)) return true;
  const home = (process.env.USERPROFILE || '').toLowerCase();
  const generic = [
    process.env.ProgramFiles, process.env['ProgramFiles(x86)'], process.env.SystemRoot, PROGRAM_DATA,
    home, path.join(home, 'Downloads'), path.join(home, 'Desktop'), path.join(home, 'Documents'),
    process.env.LOCALAPPDATA, process.env.APPDATA,
  ].filter(Boolean).map((x) => x.toLowerCase());
  return generic.includes(d) || /\\(games?|игры|pc[ _]?games|steamapps\\common)$/i.test(d);
}

const inside = (child, parent) => {
  const c = child.toLowerCase().replace(/\\+$/, '');
  const p = parent.toLowerCase().replace(/\\+$/, '');
  return c === p || c.startsWith(`${p}\\`);
};

// --- exe в папке игры -----------------------------------------------------

// Exe, по которым не узнаём запущенную игру: установщики, отчёты об ошибках, античиты
// и общие программы (python, ffmpeg…), которые бывают запущены и без игры.
const NOT_GAME_EXE = /(unins|redist|setup|install|crash|dxweb|dotnet|physx|prereq|easyanticheat|battleye|beservice|errorreport|cefsharp|autorun|helper|update|vc_?redist|dxsetup)|^(launcher|config|python\w*|ffmpeg|ffprobe|node|java\w*|cmd|powershell|conhost)\.exe$/i;

// Ищем exe в папке игры (до 3 уровней): по ним видно, что игра запущена.
// Обход в ширину: сначала файлы ближе к корню — там обычно и лежит exe игры,
// а тысячи файлов ресурсов в глубине не съедают лимит раньше времени.
function findExes(root, maxDepth = 3, maxDirs = 400) {
  const out = new Set();
  const skipDir = /^(_commonredist|redist|redistributables?|directx|support|__installer|installers?|easyanticheat|battleye|_redist|dotnet|vcredist)$/i;
  let level = [root];
  for (let depth = 0; depth <= maxDepth && level.length && maxDirs > 0; depth++) {
    const next = [];
    for (const dir of level) {
      if (--maxDirs < 0) break;
      let entries;
      try { entries = fs.readdirSync(dir, { withFileTypes: true }); } catch { continue; }
      for (const e of entries) {
        if (e.isFile() && /\.exe$/i.test(e.name) && !NOT_GAME_EXE.test(e.name)) out.add(e.name);
        else if (e.isDirectory() && !skipDir.test(e.name)) next.push(path.join(dir, e.name));
      }
    }
    // Папки, где обычно лежит exe (Binaries, bin, Win64…), смотрим первыми.
    const likely = (d) => (SUBDIR.test(path.basename(d)) ? 0 : 1);
    level = next.sort((a, b) => likely(a) - likely(b));
  }
  return out;
}

const exeCache = new Map(); // папка игры → [exe]
function exesOf(dir) {
  if (!exeCache.has(dir)) exeCache.set(dir, [...findExes(dir)]);
  return exeCache.get(dir);
}

// --- лаунчеры ---------------------------------------------------------------

// Не игры: библиотеки, рантаймы, SDK, серверы и программы из Steam (OBS, Soundpad, Wallpaper Engine…).
const STEAM_TOOL_IDS = new Set([
  228980, 1070560, 1391110, 1628350, 1493710, 1826330, 2180100, 2348590, 961940, 250820, 365670,
  1905180, 629520, 431960, 431730, 1840, 2129370,
]);
const STEAM_TOOL_NAME = /redistributable|steamworks|^proton|steam linux runtime|steamvr|dedicated server|\bsdk\b|soundtrack|benchmark|wallpaper engine|\beditor\b|\btools?\b/i;
// Программы из списка установленных, которые точно не игры (лаунчеры, рантаймы, патчи).
const NOT_GAME_PROGRAM = /русификатор|руссификатор|crack|redistributable|prerequisites|runtime|\bsdk\b|uninstall|launcher|social club|ea app|origin$|battle\.net$|riot client|ubisoft connect|steam$|online services|anticheat|directx|visual c\+\+|\.net/i;

function parseAcf(text) {
  const get = (k) => {
    const m = text.match(new RegExp(`"${k}"\\s+"([^"]*)"`, 'i'));
    return m ? m[1] : null;
  };
  return { appid: Number(get('appid')), name: get('name'), installdir: get('installdir'), flags: Number(get('StateFlags') || 0) };
}

// Все скачанные игры Steam. Установленная игра = appmanifest_<id>.acf в одной из библиотек
// и бит 4 (полностью установлена) в StateFlags.
function scanSteam(root) {
  if (!root) return [];
  root = root.replace(/\//g, '\\');
  const libs = new Set([root.toLowerCase()]);
  const libPaths = [root];
  try {
    const vdf = fs.readFileSync(path.join(root, 'steamapps', 'libraryfolders.vdf'), 'utf8');
    for (const m of vdf.matchAll(/"path"\s+"([^"]+)"/g)) {
      const p = m[1].replace(/\\\\/g, '\\');
      if (!libs.has(p.toLowerCase())) { libs.add(p.toLowerCase()); libPaths.push(p); }
    }
  } catch {}
  const apps = [];
  for (const lib of libPaths) {
    let files = [];
    try { files = fs.readdirSync(path.join(lib, 'steamapps')); } catch {}
    for (const f of files) {
      if (!/^appmanifest_\d+\.acf$/.test(f)) continue;
      let acf;
      try { acf = parseAcf(fs.readFileSync(path.join(lib, 'steamapps', f), 'utf8')); } catch { continue; }
      if (!acf.appid || !acf.name || !acf.installdir || !(acf.flags & 4)) continue;
      if (STEAM_TOOL_IDS.has(acf.appid) || STEAM_TOOL_NAME.test(acf.name)) continue;
      const dir = path.join(lib, 'steamapps', 'common', acf.installdir);
      if (!fs.existsSync(dir)) continue;
      apps.push({ key: String(acf.appid), source: 'steam', name: acf.name, dir, steam: acf.appid, launch: { type: 'uri', uri: `steam://rungameid/${acf.appid}` } });
    }
  }
  return apps;
}

// Когда игры Steam запускали последний раз: LastPlayed (unix-время) в localconfig.vdf каждого
// пользователя Steam на этом компьютере. Ответ: appid → время в мс.
function steamLastPlayed(root) {
  const out = {};
  if (!root) return out;
  let users = [];
  try { users = fs.readdirSync(path.join(root, 'userdata')); } catch {}
  for (const u of users) {
    let text;
    try { text = fs.readFileSync(path.join(root, 'userdata', u, 'config', 'localconfig.vdf'), 'utf8'); } catch { continue; }
    // VDF: "ключ" "значение" или "ключ" { … }. Идём по токенам и помним путь.
    const stack = [];
    let key = null;
    for (const m of text.matchAll(/"((?:[^"\\]|\\.)*)"|([{}])/g)) {
      if (m[2] === '{') { stack.push(key); key = null; continue; }
      if (m[2] === '}') { stack.pop(); key = null; continue; }
      if (key == null) { key = m[1]; continue; }
      if (/^lastplayed$/i.test(key) && stack.length >= 2 && /^apps$/i.test(stack[stack.length - 2])) {
        const id = stack[stack.length - 1];
        const t = Number(m[1]) * 1000;
        if (/^\d+$/.test(id) && t > (out[id] || 0)) out[id] = t;
      }
      key = null;
    }
  }
  return out;
}

function scanEpic() {
  const dir = path.join(PROGRAM_DATA, 'Epic', 'EpicGamesLauncher', 'Data', 'Manifests');
  const out = [];
  let files = [];
  try { files = fs.readdirSync(dir).filter((f) => f.endsWith('.item')); } catch {}
  for (const f of files) {
    let m;
    try { m = JSON.parse(fs.readFileSync(path.join(dir, f), 'utf8')); } catch { continue; }
    if (!m.AppName || !m.InstallLocation || !fs.existsSync(m.InstallLocation)) continue;
    if (m.MainGameAppName && m.MainGameAppName !== m.AppName) continue; // дополнение
    if (Array.isArray(m.AppCategories) && !m.AppCategories.includes('games')) continue;
    out.push({
      key: m.AppName, source: 'epic', name: m.DisplayName || m.AppName, dir: m.InstallLocation, epic: m.AppName,
      launch: { type: 'uri', uri: `com.epicgames.launcher://apps/${encodeURIComponent(m.AppName)}?action=launch&silent=true` },
    });
  }
  return out;
}

function riotProducts() {
  try {
    return new Set(fs.readdirSync(path.join(PROGRAM_DATA, 'Riot Games', 'Metadata')).map((d) => d.replace(/\.live$/, '')));
  } catch {
    return new Set();
  }
}

function riotClient() {
  try {
    const j = JSON.parse(fs.readFileSync(path.join(PROGRAM_DATA, 'Riot Games', 'RiotClientInstalls.json'), 'utf8'));
    return j.rc_default || j.rc_live || null;
  } catch {
    return null;
  }
}

function scanGog(list = []) {
  return list.filter((g) => g.name && g.path && fs.existsSync(g.path)).map((g) => ({
    key: String(g.id || nameKey(g.name)), source: 'gog', name: g.name, dir: g.path,
    launch: g.exe && fs.existsSync(g.exe) ? { type: 'exe', exe: g.exe, cwd: g.workingDir || g.path, args: g.args || '' } : null,
  }));
}

function scanUbisoft(list = [], programs = []) {
  const names = new Map(programs.filter((p) => /^Uplay Install \d+$/.test(p.key)).map((p) => [p.key.replace('Uplay Install ', ''), p.name]));
  return list.filter((u) => u.dir && fs.existsSync(u.dir)).map((u) => ({
    key: u.id, source: 'ubisoft', name: names.get(u.id) || path.win32.basename(u.dir.replace(/[\\/]+$/, '')), dir: path.win32.normalize(u.dir).replace(/\\+$/, ''),
    launch: { type: 'uri', uri: `uplay://launch/${u.id}/0` },
  }));
}

function scanRockstar(list = []) {
  return list.filter((r) => !/launcher|social club/i.test(r.name) && fs.existsSync(r.dir)).map((r) => {
    const dir = r.dir.replace(/\\+$/, '');
    // У GTA V свой запускатор PlayGTAV.exe: он открывает Rockstar Launcher и игру.
    const play = fs.readdirSync(dir).find((f) => /^play\w*\.exe$/i.test(f));
    return { key: nameKey(r.name), source: 'rockstar', name: r.name, dir, launch: play ? { type: 'exe', exe: path.join(dir, play) } : null };
  });
}

function scanXbox() {
  const out = [];
  for (const letter of 'CDEFGHIJ') {
    const root = `${letter}:\\XboxGames`;
    let dirs = [];
    try { dirs = fs.readdirSync(root, { withFileTypes: true }).filter((d) => d.isDirectory()); } catch { continue; }
    for (const d of dirs) {
      const content = path.join(root, d.name, 'Content');
      let cfg;
      try { cfg = fs.readFileSync(path.join(content, 'MicrosoftGame.config'), 'utf8'); } catch { continue; }
      const exe = (cfg.match(/<Executable[^>]*Name="([^"]+)"/i) || [])[1];
      const name = (cfg.match(/DefaultDisplayName="([^"]+)"/i) || [])[1] || d.name;
      out.push({ key: d.name, source: 'xbox', name, dir: content, launch: exe ? { type: 'exe', exe: path.join(content, exe) } : null });
    }
  }
  return out;
}

// Чей лаунчер: по издателю или по папке, где лежит игра.
function sourceOf(program, dir) {
  const pub = `${program.publisher || ''} ${program.uninstall || ''}`;
  const where = `${dir || ''} ${program.uninstall || ''}`;
  if (/riot/i.test(pub)) return 'riot';
  if (/blizzard|battle\.net/i.test(pub)) return 'battlenet';
  if (/electronic arts|\bEA\b/.test(pub)) return 'ea';
  if (/rockstar/i.test(pub)) return 'rockstar';
  if (/ubisoft|uplay/i.test(pub)) return 'ubisoft';
  if (/gog\.com/i.test(pub)) return 'gog';
  if (/\\epic games\\/i.test(where)) return 'epic';
  if (/\\rockstar games\\/i.test(where)) return 'rockstar';
  if (/\\(ea games|electronic arts|origin games)\\/i.test(where)) return 'ea';
  if (/\\riot games\\/i.test(where)) return 'riot';
  if (/\\(battle\.net|blizzard)/i.test(where)) return 'battlenet';
  if (/\\ubisoft\\/i.test(where)) return 'ubisoft';
  if (/\\gog games\\/i.test(where)) return 'gog';
  if (/\\(xboxgames|windowsapps)\\/i.test(where)) return 'xbox';
  return 'other';
}

// Exe для запуска игры из списка программ: иконка программы часто и есть её exe.
function exeFromIcon(icon) {
  const file = icon && icon.replace(/^"|"?,-?\d+$|"$/g, '');
  return file && /\.exe$/i.test(file) && !NOT_GAME_EXE.test(path.win32.basename(file)) && fs.existsSync(file) ? file : null;
}

// Лучший exe для запуска из найденных в папке: тот, что ближе к корню и похож на название игры.
function guessLaunchExe(dir, name) {
  let best = null;
  let bestScore = -1;
  const key = nameKey(name);
  for (const exe of exesOf(dir)) {
    const k = nameKey(exe.replace(/\.exe$/i, ''));
    const score = (k && (key.includes(k) || k.includes(key)) ? 2 : 0) + (fs.existsSync(path.join(dir, exe)) ? 1 : 0);
    if (score > bestScore) { best = exe; bestScore = score; }
  }
  if (!best) return null;
  if (fs.existsSync(path.join(dir, best))) return path.join(dir, best);
  // exe глубже в папке — ищем его путь.
  const stack = [dir];
  for (let n = 0; stack.length && n < 200; n++) {
    const d = stack.shift();
    let entries = [];
    try { entries = fs.readdirSync(d, { withFileTypes: true }); } catch {}
    for (const e of entries) {
      if (e.isFile() && e.name === best) return path.join(d, e.name);
      if (e.isDirectory()) stack.push(path.join(d, e.name));
    }
  }
  return null;
}

// Папка из списка программ похожа на игровую: лежит внутри папки вроде C:\Games или D:\PC_games.
const inGamesFolder = (dir) => /\\(games?|игры|pc[ _]?games|my games)\\[^\\]+/i.test(dir);
const GAME_PUBLISHERS = /wargaming|lesta|gaijin|mojang|mihoyo|hoyoverse|cognosphere|roblox|battlestate|bandai|bethesda|cd projekt|square enix|sega|capcom|konami|krafton|nexon|netease|tencent|smilegate|pearl abyss|grinding gear|digital extremes|bungie|activision|2k|paradox interactive|focus|thq|deep silver|devolver|team17|frontier|creative assembly|torrent-igruha|repack|xatab|fitgirl|mechanics|r\.g\./i;

// --- приложения: Telegram и его форки ----------------------------------------

// Кандидаты в Telegram: exe из папок с «gram» в названии (Telegram Desktop, AyuGram Desktop…),
// из ярлыков, из «Установки и удаления программ», запущенные процессы и пакеты Microsoft Store.
// Для каждого — свойства exe: по ним и узнаём форк, даже если exe назван Telegram.exe.
const APPS_PS = String.raw`
$ErrorActionPreference = 'SilentlyContinue'
[Console]::OutputEncoding = New-Object System.Text.UTF8Encoding $false
$re = '(?i)telegram|(?<!pro)gram\b'
$exes = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
function AddDir($d) {
  if (-not $d -or -not [IO.Directory]::Exists($d)) { return }
  foreach ($f in [IO.Directory]::GetFiles($d, '*.exe')) { [void]$exes.Add($f) }
}
foreach ($root in @($env:APPDATA, $env:LOCALAPPDATA, "$env:LOCALAPPDATA\Programs", $env:ProgramFiles, [Environment]::GetFolderPath('ProgramFilesX86'))) {
  if (-not $root -or -not [IO.Directory]::Exists($root)) { continue }
  foreach ($d in [IO.Directory]::GetDirectories($root)) { if ([IO.Path]::GetFileName($d) -match $re) { AddDir $d } }
}
$sh = New-Object -ComObject WScript.Shell
$links = @()
foreach ($d in @([Environment]::GetFolderPath('StartMenu'), [Environment]::GetFolderPath('CommonStartMenu'))) {
  if ($d -and [IO.Directory]::Exists($d)) { $links += [IO.Directory]::GetFiles($d, '*.lnk', 'AllDirectories') }
}
foreach ($d in @([Environment]::GetFolderPath('Desktop'), [Environment]::GetFolderPath('CommonDesktopDirectory'), "$env:APPDATA\Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar")) {
  if ($d -and [IO.Directory]::Exists($d)) { $links += [IO.Directory]::GetFiles($d, '*.lnk') }
}
foreach ($l in $links) {
  if ([IO.Path]::GetFileName($l) -notmatch $re) { continue }
  $t = $sh.CreateShortcut($l).TargetPath
  if ($t -match '\.exe$') { [void]$exes.Add($t) }
}
# Реестр — через .NET, путь — только у подходящих процессов: командлеты здесь в разы медленнее.
$HKLM = [Microsoft.Win32.Registry]::LocalMachine
foreach ($k in @($HKLM.OpenSubKey('SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall'), $HKLM.OpenSubKey('SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall'), [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey('SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall'))) {
  if (-not $k) { continue }
  foreach ($n in $k.GetSubKeyNames()) {
    $s = $k.OpenSubKey($n)
    if (-not $s) { continue }
    if ([string]$s.GetValue('DisplayName') -match $re) {
      AddDir ([string]$s.GetValue('InstallLocation') -replace '"', '')
      $i = [string]$s.GetValue('DisplayIcon') -replace '"', '' -replace ',-?\d+$', ''
      if ($i -match '\.exe$') { [void]$exes.Add($i) }
    }
    $s.Close()
  }
  $k.Close()
}
foreach ($p in [Diagnostics.Process]::GetProcesses()) { if ($p.ProcessName -match $re -and $p.Path) { [void]$exes.Add($p.Path) } }
$out = @()
foreach ($e in $exes) {
  if (-not [IO.File]::Exists($e)) { continue }
  $v = [Diagnostics.FileVersionInfo]::GetVersionInfo($e)
  $out += @{ exe = $e; product = $v.ProductName; description = $v.FileDescription; company = $v.CompanyName }
}
# Магазин: путь к exe в WindowsApps меняется с каждой версией, запускаем по AUMID пакета.
foreach ($p in (Get-AppxPackage | Where-Object { $_.Name -match '(?i)telegram|unigram' })) {
  $m = [xml](Get-Content -Raw (Join-Path $p.InstallLocation 'AppxManifest.xml'))
  foreach ($a in $m.Package.Applications.Application) {
    if (-not $a.Executable) { continue }
    $name = $m.Package.Properties.DisplayName
    if ($name -match '^ms-resource:') { $name = $p.Name -replace '^.*\.', '' }
    $out += @{ exe = (Join-Path $p.InstallLocation $a.Executable); product = $name; description = $name; company = $m.Package.Properties.PublisherDisplayName; aumid = "$($p.PackageFamilyName)!$($a.Id)" }
  }
}
ConvertTo-Json -InputObject @($out) -Depth 3 -Compress
`;

// Telegram Desktop и форки (AyuGram, Kotatogram, 64Gram, Materialgram, Unigram…). Форки на коде
// Telegram Desktop часто оставляют exe Telegram.exe, но пишут своё название в свойствах файла.
const NOT_APP_EXE = /instagram|updater|update|uninst|setup|install|crash/i;
function pickApps(list) {
  const byDir = new Map();
  for (const x of list || []) {
    if (!x || !x.exe) continue;
    const base = path.win32.basename(x.exe);
    const info = `${x.product || ''} ${x.description || ''}`;
    if (NOT_APP_EXE.test(base) || /instagram/i.test(info)) continue;
    const tg = /telegram/i.test(`${info} ${x.company || ''}`) || (/(?<!pro)gram\b/i.test(info) && /gram/i.test(base));
    if (!tg) continue;
    const dir = path.win32.dirname(x.exe);
    // Форк, который не сменил название в свойствах exe, узнаём по папке: «64Gram Desktop».
    const folder = path.win32.basename(dir).replace(/\s+desktop$/i, '');
    let name = cleanName(x.description || x.product || '').replace(/\s+desktop$/i, '');
    if (!x.aumid && /gram/i.test(folder) && !/^telegram$/i.test(folder) && (!name || /^telegram$/i.test(name))) name = folder;
    name ||= base.replace(/\.exe$/i, '');
    // В одной папке — одно приложение.
    if (byDir.has(dir.toLowerCase()) && !x.aumid) continue;
    byDir.set(dir.toLowerCase(), { name, dir, exe: x.exe, exeBase: base, aumid: x.aumid || null });
  }
  const apps = [...byDir.values()];
  // Две копии с одним названием (официальный и форк, который не сменил название) — подписываем папкой.
  const twice = new Set(apps.map((a) => a.name).filter((n, i, all) => all.indexOf(n) !== i));
  for (const a of apps) if (twice.has(a.name)) a.name = `${a.name} (${path.win32.basename(a.dir)})`;
  return apps.map((a) => ({
    key: nameKey(a.name) || nameKey(a.exeBase),
    source: 'apps',
    name: a.name,
    dir: a.dir,
    exes: [a.exeBase],
    launch: a.aumid ? { type: 'appx', aumid: a.aumid } : { type: 'exe', exe: a.exe },
    iconExe: a.exe,
  }));
}

async function scanApps() {
  return pickApps(await runPs(APPS_PS));
}

// --- всё вместе ---------------------------------------------------------------

// Находит все игры на компьютере: [{ key, source, name, dir, exes, launch, steam?, epic?, riot? }].
async function scanAll() {
  const [reg, apps] = await Promise.all([readRegistry(), scanApps()]);
  const programs = (reg.programs || []).map((p) => ({ ...p, name: cleanName(p.name) }));
  const found = [];
  const add = (g) => {
    if (!g || !g.dir) return null;
    g.dir = path.win32.normalize(g.dir).replace(/\\+$/, '');
    // Одна папка — одна игра: первой остаётся та, что из лаунчера (их ищем раньше).
    if (found.some((x) => inside(g.dir, x.dir) || inside(x.dir, g.dir))) return null;
    g.name = cleanName(g.name) || path.win32.basename(g.dir);
    if (g.source === 'other') {
      // У игр без лаунчера id — по названию; вторую копию в другой папке (на другом диске) не дублируем.
      g.key = nameKey(g.name) || g.key;
      if (found.some((x) => x.source === 'other' && x.key === g.key)) return null;
    }
    found.push(g);
    return g;
  };

  scanSteam(reg.steam).forEach(add);
  scanEpic().forEach(add);
  scanGog(reg.gog).forEach(add);
  scanUbisoft(reg.ubisoft, programs).forEach(add);
  scanRockstar(reg.rockstar).forEach(add);
  scanXbox().forEach(add);

  // Riot: продукт из строки удаления (--uninstall-product=valorant).
  const riot = riotProducts();
  for (const p of programs) {
    const product = (String(p.uninstall || '').match(/--uninstall-product=([\w-]+)/) || [])[1];
    if (!product || !riot.has(product) || !p.location || !fs.existsSync(p.location)) continue;
    add({ key: product, source: 'riot', name: p.name, dir: p.location, riot: product, launch: { type: 'riot', product } });
  }

  // Программы Windows: игры из EA, Battle.net, Rockstar и прочие, стоящие в игровых папках.
  for (const p of programs) {
    if (/^Steam App \d+$|^Uplay Install \d+$/.test(p.key) || NOT_GAME_PROGRAM.test(p.name)) continue;
    const dir = p.location && p.location.replace(/^"|"$/g, '');
    if (!dir || !fs.existsSync(dir) || isGenericDir(dir)) continue;
    const source = sourceOf(p, dir);
    if (source === 'other' && !inGamesFolder(dir) && !GAME_PUBLISHERS.test(p.publisher || '')) continue;
    add({ key: nameKey(p.name) || p.key, source, name: p.name, dir, launch: (() => { const exe = exeFromIcon(p.icon); return exe ? { type: 'exe', exe } : null; })() });
  }

  // Список игр Windows: exe каждой игры, которую запускали. Exe в папке известной игры
  // помогает узнать её запуск, остальные — новые игры.
  for (const w of reg.windowsGames || []) {
    if (!/\.exe$/i.test(w.exe) || NOT_GAME_EXE.test(path.win32.basename(w.exe))) continue;
    const owner = found.find((g) => inside(w.exe, g.dir));
    if (owner) {
      (owner.extraExes ||= []).push(path.win32.basename(w.exe));
      continue;
    }
    const dir = gameRoot(w.exe);
    const product = [w.product, w.description].map(cleanName).find((n) => n && !/unreal|unity|engine|game|launcher|^\W*$/i.test(n) && n.length > 2);
    const g = add({
      key: nameKey(product || path.win32.basename(dir)), source: sourceOf({}, dir), name: product || path.win32.basename(dir),
      dir: isGenericDir(dir) ? path.win32.dirname(w.exe) : dir, launch: { type: 'exe', exe: w.exe },
    });
    if (g) g.extraExes = [path.win32.basename(w.exe)];
  }

  // Игровые папки: X:\Games, X:\Games\PC_games… и папки, где уже нашлись две игры не из Steam.
  // Каждая их подпапка с exe — игра, даже без записи в реестре (например, распакованный архив).
  const roots = new Set();
  const counts = new Map();
  for (const g of found) {
    if (g.source === 'steam') continue;
    const parent = path.win32.dirname(g.dir);
    counts.set(parent, (counts.get(parent) || 0) + 1);
    if (counts.get(parent) === 2) roots.add(parent);
  }
  const gamesDirName = /^(games?|игры|pc[ _]?games|vr[ _]?games|my games)$/i;
  const subdirs = (dir) => {
    try {
      return fs.readdirSync(dir, { withFileTypes: true })
        .filter((d) => d.isDirectory() && !/^[._$]/.test(d.name) && !/redist|^launcher$|^gamesave$/i.test(d.name))
        .map((d) => path.join(dir, d.name));
    } catch {
      return [];
    }
  };
  for (const letter of 'CDEFGHIJ') {
    for (const top of subdirs(`${letter}:\\`).filter((d) => gamesDirName.test(path.win32.basename(d)))) {
      roots.add(top);
      subdirs(top).filter((d) => gamesDirName.test(path.win32.basename(d))).forEach((d) => roots.add(d));
    }
  }
  for (const root of roots) {
    for (const dir of subdirs(root)) {
      if (gamesDirName.test(path.win32.basename(dir)) || roots.has(dir)) continue;
      if (exesOf(dir).length) add({ key: nameKey(path.win32.basename(dir)), source: sourceOf({}, dir), name: path.win32.basename(dir), dir, launch: null });
    }
  }

  for (const g of found) {
    g.exes = [...new Set([...exesOf(g.dir), ...(g.extraExes || [])])];
    delete g.extraExes;
    if (!g.launch) {
      const exe = guessLaunchExe(g.dir, g.name);
      g.launch = exe ? { type: 'exe', exe } : null;
    }
    g.iconExe = g.launch && g.launch.type === 'exe' ? g.launch.exe : guessLaunchExe(g.dir, g.name);
  }
  // Пустая папка от удалённой игры: ни exe, ни запуска через лаунчер.
  // Папка Telegram — не игра, даже если Windows записала его в список игр.
  const real = found.filter((g) => (g.exes.length || (g.launch && g.launch.type !== 'exe')) && !apps.some((a) => inside(g.dir, a.dir) || inside(a.dir, g.dir)));
  real.push(...apps);
  return { found: real.sort((a, b) => a.name.localeCompare(b.name)), programs, steamRoot: reg.steam ? reg.steam.replace(/\//g, '\\') : null };
}

// Сводим найденное с каталогом онлайн-игр: у знакомой игры свой id и точные имена процессов.
function matchCatalog(catalog, found, programs) {
  const byId = new Map();
  const games = [];
  const lower = (a) => a.map((x) => x.toLowerCase());
  for (const f of found) {
    const fe = lower(f.exes);
    // По названию не сводим: «Call of Duty WWII» — не онлайн-«Call of Duty» из каталога.
    const c = catalog.find((c) =>
      (c.steam && c.steam === f.steam)
      || (c.epic && c.epic === f.epic)
      || (c.riot && c.riot === f.riot)
      || lower(c.exe).some((e) => fe.includes(e)));
    const id = c ? c.id : `${f.source}_${f.key}`;
    if (byId.has(id)) continue;
    const g = {
      id,
      name: c ? c.name : f.name,
      dev: c ? c.dev : '',
      genre: c ? c.genre : f.source,
      exe: c ? c.exe : [],
      detectExe: f.exes,
      // Папку пускаем через сервер целиком, только если она принадлежит одной игре.
      dir: isGenericDir(f.dir) ? undefined : f.dir,
      steam: f.steam || (c && c.steam),
      epic: f.epic || (c && c.epic),
      riot: f.riot || (c && c.riot),
      source: f.source,
      launch: f.launch,
      iconExe: f.iconExe,
      online: !!c,
    };
    byId.set(id, g);
    games.push(g);
  }
  // Игры каталога из лаунчеров, которых нет в списках выше (например, Riot без записи в программах).
  const riot = riotProducts();
  for (const c of catalog) {
    if (byId.has(c.id)) continue;
    const re = c.program && new RegExp(c.program, 'i');
    // Программа, чья папка уже есть в списке, — это другая игра с похожим названием.
    // Запись от удалённой игры (папки нет) не считаем.
    const p = re && programs.find((x) => {
      const loc = x.location && x.location.replace(/^"|"$/g, '');
      if (!re.test(x.name)) return false;
      if (loc) return fs.existsSync(loc) && !found.some((f) => inside(loc, f.dir));
      return !!exeFromIcon(x.icon);
    });
    let source = null;
    if (c.riot && riot.has(c.riot)) source = 'riot';
    else if (p) source = sourceOf(p, p.location || '');
    if (!source) continue;
    const exe = p && exeFromIcon(p.icon);
    const g = {
      ...c, detectExe: [], source, online: true,
      launch: c.riot && source === 'riot' ? { type: 'riot', product: c.riot } : exe ? { type: 'exe', exe } : null,
      iconExe: exe,
    };
    byId.set(c.id, g);
    games.push(g);
  }
  return games;
}

async function runningProcesses() {
  const out = await run('tasklist', ['/fo', 'csv', '/nh']);
  const names = new Set();
  for (const line of out.split(/\r?\n/)) {
    const m = line.match(/^"([^"]+)"/);
    if (m) names.add(m[1].toLowerCase());
  }
  return names;
}

function runningGames(games, procs) {
  return games
    .filter((g) => [...(g.exe || []), ...(g.detectExe || [])].some((e) => procs.has(e.toLowerCase())))
    .map((g) => g.id);
}

function detached(file, args = [], cwd) {
  spawn(file, args, { cwd: cwd || path.dirname(file), detached: true, stdio: 'ignore' }).unref();
}

function launch(game) {
  const { shell } = require('electron');
  if (game.custom) return detached(game.path), true;
  const l = game.launch;
  if (!l) return false;
  if (l.type === 'uri') return shell.openExternal(l.uri), true;
  if (l.type === 'appx') return detached('explorer.exe', [`shell:AppsFolder\\${l.aumid}`], process.env.SystemRoot), true;
  if (l.type === 'riot') {
    const rc = riotClient();
    if (!rc) return false;
    detached(rc, [`--launch-product=${l.product}`, '--launch-patchline=live']);
    return true;
  }
  if (l.type === 'exe' && fs.existsSync(l.exe)) {
    detached(l.exe, l.args ? l.args.split(/\s+/).filter(Boolean) : [], l.cwd);
    return true;
  }
  return false;
}

module.exports = {
  SOURCES, scanAll, scanApps, pickApps, matchCatalog, runningProcesses, runningGames, launch, steamLastPlayed,
  cleanName, nameKey, gameRoot, isGenericDir,
};
