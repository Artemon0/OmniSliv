// Настройки бустера в <userData>/booster/settings.json. Ключ сервера шифруется через safeStorage (DPAPI).
const fs = require('fs');
const path = require('path');
const { safeStorage } = require('electron');

const DEFAULTS = {
  profile: null, // зашифрованная строка gb1:...
  mode: 'games', // games | vpn
  protocol: 'auto', // auto | hy2 | reality
  boost: ['cs2'], // id игр, трафик которых идёт через сервер
  customGames: [], // { id, name, exe: [name], path, custom: true }
  hidden: [], // id игр, скрытых из списка (видны во вкладке «Скрытые»)
  pinned: [], // закреплённые игры в порядке закрепления: наверху списка и на главной
  discord: false,
  autoConnect: true, // подключаться, когда запущена ускоряемая игра
  closeToTray: true,
  fec: false, // защита от потерь: UDP игр дважды по отдельному каналу
  fecPort: null, // порт защиты от потерь на сервере (из /v1/info)
  sort: 'name', // name | recent — порядок игр в списке
  optimizePc: false, // OmniDesk: при запуске игры ещё и «Оптимизация ПК» (план питания, закрытие программ, память)
  wizardDone: null, // null — ещё не решали (у тех, кто уже добавил ключ, мастер не показываем)
  adminToken: null, // код администратора, если его нет в ключе (зашифрован как ключ)
  lastOutbound: null, // hy2 | reality — что сработало в прошлый раз (в режиме «Авто» пробуем первым)
};

let dir = null;
const file = () => path.join(dir, 'settings.json');

function init(d) {
  dir = d;
}

const exists = () => fs.existsSync(file());

function load() {
  try {
    return { ...DEFAULTS, ...JSON.parse(fs.readFileSync(file(), 'utf8')) };
  } catch {
    return { ...DEFAULTS };
  }
}

function save(s) {
  fs.mkdirSync(path.dirname(file()), { recursive: true });
  fs.writeFileSync(file(), JSON.stringify(s, null, 2));
}

function sealProfile(text) {
  if (!safeStorage.isEncryptionAvailable()) return `plain:${text}`;
  return `enc:${safeStorage.encryptString(text).toString('base64')}`;
}

function openProfile(stored) {
  if (!stored) return null;
  if (stored.startsWith('plain:')) return stored.slice(6);
  if (stored.startsWith('enc:')) {
    try {
      return safeStorage.decryptString(Buffer.from(stored.slice(4), 'base64'));
    } catch {
      return null;
    }
  }
  return null;
}

module.exports = { init, exists, load, save, sealProfile, openProfile, DEFAULTS };
