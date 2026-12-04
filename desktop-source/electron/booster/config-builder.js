// Собирает конфиг sing-box для клиента. Оба режима — один и тот же TUN,
// разница только в правилах маршрутизации:
//   games — через сервер идут только процессы выбранных игр, остальное напрямую;
//   vpn   — через сервер идёт всё.
const net = require('net');
const dgram = require('dgram');
const os = require('os');

const TUN_NAME = 'GameBooster';

const isGlobal6 = (ip) => /^[23]/i.test(ip) && !/^2001:0?:/i.test(ip); // глобальный, не Teredo

// Есть ли у компьютера настоящий IPv6 (глобальный адрес не на нашем адаптере и не Teredo).
// Без него адаптер бустера IPv6 не выдаёт: иначе Windows видит IPv6-маршрут, программы
// (и чужие VPN-клиенты вроде xray) идут по IPv6, а напрямую он никуда не доходит.
function hasNativeIpv6(ifaces = os.networkInterfaces()) {
  return Object.entries(ifaces).some(([name, list]) => name !== TUN_NAME && (list || []).some((a) =>
    (a.family === 'IPv6' || a.family === 6) && !a.internal && isGlobal6(a.address)));
}

// С какого адреса Windows отправила бы пакет на host: connect у UDP ничего в сеть не шлёт.
function sourceAddress(type, host) {
  return new Promise((resolve) => {
    const s = dgram.createSocket(type);
    const timer = setTimeout(() => done(null), 1000);
    function done(v) {
      clearTimeout(timer);
      try { s.close(); } catch {}
      resolve(v);
    }
    s.once('error', () => done(null));
    s.connect(53, host, () => {
      try { done(s.address().address); } catch { done(null); }
    });
  });
}

// IPv6 годится, только если он есть на том же адаптере, через который идёт интернет по IPv4:
// ядро привязывает прямые соединения к этому адаптеру, и IPv6 с другого (WARP, Hyper-V и т. п.)
// там не работает — «dial tcp [...]: An invalid argument was supplied», а Discord и браузер
// упираются в IPv6-адреса и не грузятся.
async function detectIpv6(ifaces = os.networkInterfaces(), source = sourceAddress) {
  const [v4, v6] = await Promise.all([source('udp4', '1.1.1.1'), source('udp6', '2606:4700:4700::1111')]);
  if (!v4 || !v6 || !isGlobal6(v6)) return false;
  const owner = (ip) => Object.keys(ifaces).find((n) => (ifaces[n] || []).some((a) => a.address.split('%')[0] === ip));
  const name = owner(v4);
  return !!name && name !== TUN_NAME && owner(v6) === name;
}

function hostCidr(host) {
  const v = net.isIP(host);
  if (v === 4) return `${host}/32`;
  if (v === 6) return `${host}/128`;
  return null;
}

// Регулярка RE2 для process_path_regex: любой процесс из папки игры (без учёта регистра).
function dirRegex(dir) {
  const d = dir.replace(/[\\/]+$/, '') + '\\';
  return `(?i)^${d.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')}`;
}

// processes   — имена exe (cs2.exe); processDirs — папки игр: всё, что запущено из них, идёт через сервер.
// api — локальный вход для запросов окна к booster-api сервера (через туннель, по имени api.booster).
// fec — локальный SOCKS5 окна для защиты от потерь: UDP игр уходит туда, а не в Hysteria2.
// hostIpv6 — есть ли у компьютера рабочий IPv6 (detectIpv6); не знаем — считаем, что нет.
function buildClientConfig({ profile, mode, protocol, processes, processDirs, clashPort, clashSecret, api, fec, hostIpv6 = false }) {
  const vpn = mode === 'vpn';
  // IPv6 на адаптере нужен, только если он куда-то ведёт: свой у компьютера или через сервер в режиме VPN.
  const tunIpv6 = hostIpv6 || (vpn && profile.ipv6);
  const procs = [...new Set(processes || [])];
  const paths = [...new Set((processDirs || []).map(dirRegex))];
  const matchers = [];
  if (procs.length) matchers.push({ process_name: procs });
  if (paths.length) matchers.push({ process_path_regex: paths });
  const serverCidr = hostCidr(profile.host);

  const rules = [{ action: 'sniff' }];
  if (api) rules.push({ inbound: ['api-in'], outbound: 'proxy' });
  rules.push(
    { protocol: 'dns', action: 'hijack-dns' },
    { ip_is_private: true, outbound: 'direct' },
  );
  if (serverCidr) rules.push({ ip_cidr: [serverCidr], outbound: 'direct' });

  // UDP ускоряемых игр — через защиту от потерь (и в режиме VPN тоже).
  if (fec) for (const m of matchers) rules.push({ ...m, network: 'udp', ip_version: 4, outbound: 'fec' });

  if (vpn) {
    // Без IPv6 на сервере отказываем сразу: программы быстро уйдут на IPv4.
    if (!profile.ipv6) rules.push({ ip_version: 6, action: 'reject' });
  } else {
    // Отдельные правила: имя и путь — разные условия, каждое должно срабатывать само по себе.
    for (const m of matchers) {
      if (!profile.ipv6) rules.push({ ip_version: 6, ...m, action: 'reject' });
      rules.push({ ...m, outbound: 'proxy' });
    }
  }

  const tun = {
    type: 'tun',
    tag: 'tun-in',
    interface_name: TUN_NAME,
    address: tunIpv6 ? ['172.19.0.1/30', 'fdfe:dcba:9876::1/126'] : ['172.19.0.1/30'],
    mtu: 1400,
    auto_route: true,
    strict_route: true,
    // system-стек для TCP, gVisor для UDP: так быстрее для игр.
    stack: 'mixed',
  };
  if (serverCidr) tun.route_exclude_address = [serverCidr];

  return {
    log: { level: 'info', timestamp: true },
    dns: {
      servers: [
        { type: 'udp', tag: 'dns-direct', server: '77.88.8.8' },
        { type: 'https', tag: 'dns-remote', server: '1.1.1.1', detour: 'proxy' },
      ],
      final: vpn ? 'dns-remote' : 'dns-direct',
      // В режиме VPN всё идёт через сервер — IPv6, только если он есть на сервере.
      strategy: (vpn ? profile.ipv6 : tunIpv6) ? 'prefer_ipv4' : 'ipv4_only',
    },
    inbounds: [
      tun,
      ...(api ? [{
        type: 'mixed',
        tag: 'api-in',
        listen: '127.0.0.1',
        listen_port: api.port,
        users: [{ username: api.user, password: api.pass }],
      }] : []),
    ],
    outbounds: [
      {
        type: 'selector',
        tag: 'proxy',
        outbounds: ['hy2', 'reality'],
        default: protocol === 'reality' ? 'reality' : 'hy2',
      },
      {
        type: 'hysteria2',
        tag: 'hy2',
        server: profile.host,
        server_port: profile.hy2.port,
        password: profile.hy2.password,
        obfs: { type: 'salamander', password: profile.hy2.obfs },
        tls: {
          enabled: true,
          server_name: profile.hy2.sni,
          alpn: ['h3'],
          // Сертификат сервера зашит в ключ: проверяем именно его.
          certificate: profile.hy2.cert.split(/\r?\n/).filter(Boolean),
        },
      },
      {
        type: 'vless',
        tag: 'reality',
        server: profile.host,
        server_port: profile.reality.port,
        uuid: profile.reality.uuid,
        flow: 'xtls-rprx-vision',
        tls: {
          enabled: true,
          server_name: profile.reality.sni,
          utls: { enabled: true, fingerprint: 'chrome' },
          reality: { enabled: true, public_key: profile.reality.pbk, short_id: profile.reality.sid },
        },
      },
      ...(fec ? [{
        type: 'socks',
        tag: 'fec',
        server: '127.0.0.1',
        server_port: fec.port,
        version: '5',
        username: fec.user,
        password: fec.pass,
        network: 'udp',
      }] : []),
      { type: 'direct', tag: 'direct' },
    ],
    route: {
      rules,
      final: vpn ? 'proxy' : 'direct',
      auto_detect_interface: true,
      find_process: true,
      default_domain_resolver: 'dns-direct',
    },
    experimental: {
      clash_api: {
        external_controller: `127.0.0.1:${clashPort}`,
        secret: clashSecret,
      },
    },
  };
}

module.exports = { buildClientConfig, dirRegex, hasNativeIpv6, detectIpv6, TUN_NAME };
