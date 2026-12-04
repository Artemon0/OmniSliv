// Сборка конфига sing-box для службы Game Booster.
// Служба (SYSTEM) запускает этот файл из Program Files: "Game Booster.exe" с ELECTRON_RUN_AS_NODE=1,
// параметры — JSON в stdin, готовый конфиг — JSON в stdout.
// Параметры приходят от обычного пользователя, поэтому проверяем всё строго: в конфиг
// попадают только адрес сервера из ключа, имена exe и папки игр — никаких путей к файлам для записи.
const { parseProfile } = require('./profile');
const { buildClientConfig, detectIpv6 } = require('./config-builder');

const EXE_NAME = /^[^\\/:*?"<>|\x00-\x1f]{1,120}\.exe$/i;
const DIR_PATH = /^[A-Za-z]:\\[^*?"<>|\x00-\x1f]{1,400}$/;

function validate(p) {
  const fail = (msg) => { throw new Error(msg); };
  if (!p || typeof p !== 'object') fail('нет параметров');
  if (!['games', 'vpn'].includes(p.mode)) fail('неверный режим');
  if (!['auto', 'hy2', 'reality'].includes(p.protocol)) fail('неверный протокол');
  const list = (v, re, max, what) => {
    if (v == null) return [];
    if (!Array.isArray(v) || v.length > max) fail(`неверный список ${what}`);
    for (const s of v) if (typeof s !== 'string' || !re.test(s)) fail(`неверное значение в ${what}: ${String(s).slice(0, 80)}`);
    return v;
  };
  const port = Number(p.clashPort);
  if (!Number.isInteger(port) || port < 1024 || port > 65535) fail('неверный порт API');
  if (typeof p.clashSecret !== 'string' || !/^[0-9a-f]{16,64}$/.test(p.clashSecret)) fail('неверный секрет API');
  // Локальные порты с логином и паролем: hex, без пробелов и кавычек.
  const local = (v, what) => {
    if (v == null) return undefined;
    const n = Number(v.port);
    if (!Number.isInteger(n) || n < 1024 || n > 65535 || n === port) fail(`неверный порт ${what}`);
    for (const k of ['user', 'pass']) if (typeof v[k] !== 'string' || !/^[0-9a-f]{8,64}$/.test(v[k])) fail(`неверный ${k} ${what}`);
    return { port: n, user: v.user, pass: v.pass };
  };
  return {
    profile: parseProfile(p.profile),
    mode: p.mode,
    protocol: p.protocol,
    processes: list(p.processes, EXE_NAME, 500, 'процессов'),
    processDirs: list(p.processDirs, DIR_PATH, 500, 'папок'),
    clashPort: port,
    clashSecret: p.clashSecret,
    api: local(p.api, 'API'),
    fec: local(p.fec, 'защиты от потерь'),
  };
}

let input = '';
process.stdin.setEncoding('utf8');
process.stdin.on('data', (d) => {
  input += d;
  if (input.length > 1 << 20) {
    process.stderr.write('слишком большой запрос\n');
    process.exit(2);
  }
});
process.stdin.on('end', async () => {
  try {
    const params = validate(JSON.parse(input));
    process.stdout.write(JSON.stringify(buildClientConfig({ ...params, hostIpv6: await detectIpv6() })));
  } catch (e) {
    process.stderr.write(`${e.message}\n`);
    process.exit(1);
  }
});
