// Ключ сервера: "gb1:" + base64url(JSON). Его выдаёт booster-admin на сервере.

// Сервер переехал на другой адрес/порт, а пароли в ключе те же: старый ключ работает с новым адресом.
// Список переездов — в server.json (boosterMoved: "старыйIP:порт" → "новыйIP:порт").
let MOVED = [];
try {
  MOVED = (require('../../server.json').boosterMoved || []).map((m) => {
    const split = (a) => { const i = String(a).lastIndexOf(':'); return { host: a.slice(0, i).replace(/^\[|\]$/g, ''), port: +a.slice(i + 1) }; };
    return { from: split(m.from), to: split(m.to), sni: m.realitySni || {} };
  });
} catch {}

function moved(host, port) {
  const m = MOVED.find((x) => x.from.host === host && x.from.port === port);
  return m ? { ...m.to, sni: m.sni } : null;
}

function parseProfile(text) {
  const s = String(text || '').trim();
  if (!s.startsWith('gb1:')) throw new Error('Ключ должен начинаться с gb1:');
  let p;
  try {
    p = JSON.parse(Buffer.from(s.slice(4), 'base64url').toString('utf8'));
  } catch {
    throw new Error('Ключ повреждён: не удалось прочитать');
  }
  const need = (cond, what) => { if (!cond) throw new Error(`В ключе нет поля ${what}`); };
  need(p && p.v === 1, 'v=1');
  need(typeof p.host === 'string' && p.host, 'host');
  need(p.hy2 && p.hy2.port && p.hy2.password && p.hy2.obfs && p.hy2.cert, 'hy2');
  need(p.reality && p.reality.port && p.reality.uuid && p.reality.pbk && p.reality.sni, 'reality');
  // Переехавший сервер: адрес и порты из server.json (каждый протокол — по своему старому порту)
  const mh = moved(p.host, +p.hy2.port);
  const mr = moved(p.host, +p.reality.port);
  if (mh || mr) {
    p = { ...p, name: p.name || p.host, host: (mh || mr).host };
    if (mh) p.hy2 = { ...p.hy2, port: mh.port };
    // Имя сайта для Reality тоже могло смениться (старое провайдеры глушат на новом IP)
    if (mr) p.reality = { ...p.reality, port: mr.port, sni: mr.sni[p.reality.sni] || p.reality.sni };
  }
  return {
    name: p.name || p.host,
    host: p.host,
    ipv6: !!p.ipv6,
    hy2: { port: +p.hy2.port, password: p.hy2.password, obfs: p.hy2.obfs, sni: p.hy2.sni || 'booster.local', cert: p.hy2.cert },
    reality: { port: +p.reality.port, uuid: p.reality.uuid, sni: p.reality.sni, pbk: p.reality.pbk, sid: p.reality.sid || '' },
    // Код администратора есть только в ключе владельца: открывает вкладку «Друзья».
    admin: typeof p.adm === 'string' && /^[0-9a-f]{16,128}$/.test(p.adm) ? p.adm : null,
  };
}

module.exports = { parseProfile };
