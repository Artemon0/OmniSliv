// Защита от потерь: UDP игры идёт к booster-api сервера отдельным каналом, каждый пакет — дважды.
// Если одна копия потерялась в пути, доходит вторая; лишнюю копию сервер и клиент отбрасывают.
//
// Ядро sing-box отдаёт UDP игры в локальный SOCKS5 (FecSocks) — у каждого UDP-потока своя
// ассоциация и своя сессия на сервере, как у обычного NAT.
// Пакет: nonce(12) | шифротекст | метка(16); ключ — из пароля Hysteria2 пользователя (как на сервере).
const { EventEmitter } = require('events');
const crypto = require('crypto');
const dgram = require('dgram');
const net = require('net');

const T_DATA = 1;
const T_PING = 2;
const T_CLOSE = 3;
const HDR = 14; // версия(1) тип(1) сессия(4) номер(4) время(4)

function fecKeys(password) {
  const k = crypto.createHmac('sha256', String(password)).update('gb-fec-v1').digest();
  return {
    enc: crypto.createHmac('sha256', k).update('enc').digest(),
    mac: crypto.createHmac('sha256', k).update('mac').digest(),
  };
}

function xorStream(enc, nonce, data) {
  const out = Buffer.allocUnsafe(data.length);
  const ctr = Buffer.alloc(4);
  for (let i = 0, off = 0; off < data.length; i++, off += 32) {
    ctr.writeUInt32BE(i);
    const ks = crypto.createHash('sha256').update(enc).update(nonce).update(ctr).digest();
    const end = Math.min(32, data.length - off);
    for (let j = 0; j < end; j++) out[off + j] = data[off + j] ^ ks[j];
  }
  return out;
}

function seal(keys, plain) {
  const nonce = crypto.randomBytes(12);
  const ct = xorStream(keys.enc, nonce, plain);
  const tag = crypto.createHmac('sha256', keys.mac).update(nonce).update(ct).digest().subarray(0, 16);
  return Buffer.concat([nonce, ct, tag]);
}

function unseal(keys, pkt) {
  if (pkt.length < 12 + HDR + 16) return null;
  const nonce = pkt.subarray(0, 12);
  const ct = pkt.subarray(12, pkt.length - 16);
  const tag = crypto.createHmac('sha256', keys.mac).update(nonce).update(ct).digest().subarray(0, 16);
  if (!crypto.timingSafeEqual(tag, pkt.subarray(pkt.length - 16))) return null;
  return xorStream(keys.enc, nonce, ct);
}

// Адрес в формате SOCKS5: тип, адрес, порт.
function packAddr(host, port) {
  const p = Buffer.alloc(2);
  p.writeUInt16BE(port);
  if (net.isIPv4(host)) return Buffer.concat([Buffer.from([1]), Buffer.from(host.split('.').map(Number)), p]);
  if (net.isIPv6(host)) {
    const parts = host.replace(/%.*$/, '').split('::');
    const head = parts[0] ? parts[0].split(':') : [];
    const tail = parts.length > 1 && parts[1] ? parts[1].split(':') : [];
    const words = [...head, ...Array(8 - head.length - tail.length).fill('0'), ...tail];
    const b = Buffer.alloc(16);
    words.forEach((w, i) => b.writeUInt16BE(parseInt(w || '0', 16), i * 2));
    return Buffer.concat([Buffer.from([4]), b, p]);
  }
  const name = Buffer.from(host);
  return Buffer.concat([Buffer.from([3, name.length]), name, p]);
}

function parseAddr(b) {
  if (b[0] === 1) return { host: [...b.subarray(1, 5)].join('.'), port: b.readUInt16BE(5), len: 7 };
  if (b[0] === 4) {
    const words = [];
    for (let i = 0; i < 8; i++) words.push(b.readUInt16BE(1 + i * 2).toString(16));
    return { host: words.join(':'), port: b.readUInt16BE(17), len: 19 };
  }
  if (b[0] === 3) return { host: b.subarray(2, 2 + b[1]).toString(), port: b.readUInt16BE(2 + b[1]), len: 4 + b[1] };
  throw new Error('тип адреса');
}

// Номера последних пакетов: вторая копия отбрасывается. Заодно считаем, сколько пакетов
// дошло только в одной копии — без защиты они бы потерялись.
class Dedup {
  constructor(size = 2048) {
    this.size = size;
    this.copies = new Map(); // номер → { n, t }
  }

  fresh(seq) {
    const hit = this.copies.get(seq);
    if (hit) {
      hit.n++;
      return false;
    }
    this.copies.set(seq, { n: 1, t: Date.now() });
    if (this.copies.size > this.size) this.copies.delete(this.copies.keys().next().value);
    return true;
  }

  // Пакеты старше полсекунды, у которых так и не пришла вторая копия.
  sweep(stats) {
    const old = Date.now() - 500;
    for (const [seq, v] of this.copies) {
      if (v.t > old) break;
      if (!v.done) {
        v.done = true;
        stats.received++;
        if (v.n === 1) stats.rescued++;
      }
    }
  }
}

class FecClient extends EventEmitter {
  constructor({ host, port, password, copies = 2 }) {
    super();
    this.host = host;
    this.port = port;
    this.keys = fecKeys(password);
    this.copies = copies;
    this.timeOffset = 0; // секунды: часы сервера минус наши (из /v1/time)
    this.sessions = new Map(); // номер сессии → { seq, dedup, onPacket }
    this.pings = new Map();
    this.stats = { sent: 0, received: 0, rescued: 0 };
    this.sock = null;
    this.main = null;
  }

  start() {
    return new Promise((resolve, reject) => {
      this.sock = dgram.createSocket(net.isIPv6(this.host) ? 'udp6' : 'udp4');
      this.sock.on('message', (m) => this.onMessage(m));
      this.sock.on('error', (e) => this.emit('error', e));
      this.sock.once('listening', () => {
        this.main = this.session((p) => this.emit('packet', p));
        this.sweepTimer = setInterval(() => {
          for (const s of this.sessions.values()) s.dedup.sweep(this.stats);
        }, 500);
        resolve();
      });
      this.sock.once('error', reject);
      this.sock.bind(0);
    });
  }

  // Новая сессия на сервере: свой исходящий порт там, свои ответы здесь.
  session(onPacket) {
    let sid;
    do sid = crypto.randomBytes(4).readUInt32BE(); while (this.sessions.has(sid));
    const s = { sid, seq: 0, dedup: new Dedup(), onPacket };
    this.sessions.set(sid, s);
    return {
      sid,
      sendRaw: (addrAndData) => this.write(s, T_DATA, addrAndData),
      close: () => {
        if (!this.sessions.delete(sid)) return;
        this.write(s, T_CLOSE, Buffer.alloc(0), 1);
      },
    };
  }

  write(s, kind, body, copies = this.copies) {
    if (!this.sock) return;
    s.seq = (s.seq + 1) >>> 0;
    const hdr = Buffer.alloc(HDR);
    hdr.writeUInt8(1, 0);
    hdr.writeUInt8(kind, 1);
    hdr.writeUInt32BE(s.sid, 2);
    hdr.writeUInt32BE(s.seq, 6);
    hdr.writeUInt32BE(Math.floor(Date.now() / 1000 + this.timeOffset) >>> 0, 10);
    const plain = Buffer.concat([hdr, body]);
    for (let i = 0; i < copies; i++) {
      // Каждая копия — со своим nonce: снаружи они не выглядят одинаковыми.
      this.sock.send(seal(this.keys, plain), this.port, this.host);
      this.stats.sent++;
    }
  }

  send({ host, port }, data) {
    this.main.sendRaw(Buffer.concat([packAddr(host, port), data]));
  }

  // Пинг по самому каналу защиты: до сервера и обратно.
  ping(timeout = 1500) {
    const id = crypto.randomBytes(8);
    const key = id.toString('hex');
    return new Promise((resolve) => {
      const t0 = process.hrtime.bigint();
      const timer = setTimeout(() => { this.pings.delete(key); resolve(null); }, timeout);
      this.pings.set(key, () => {
        clearTimeout(timer);
        resolve(Number(process.hrtime.bigint() - t0) / 1e6);
      });
      this.write(this.sessions.get(this.main.sid), T_PING, id);
    });
  }

  onMessage(pkt) {
    const plain = unseal(this.keys, pkt);
    if (!plain || plain[0] !== 1) return;
    const kind = plain[1];
    const s = this.sessions.get(plain.readUInt32BE(2));
    if (!s || !s.dedup.fresh(plain.readUInt32BE(6))) return;
    const body = plain.subarray(HDR);
    if (kind === T_PING) {
      const cb = this.pings.get(body.toString('hex'));
      if (cb) {
        this.pings.delete(body.toString('hex'));
        cb();
      }
      return;
    }
    if (kind !== T_DATA) return;
    try {
      const a = parseAddr(body);
      s.onPacket({ from: { host: a.host, port: a.port }, raw: body, data: body.subarray(a.len) });
    } catch {}
  }

  close() {
    for (const sid of [...this.sessions.keys()]) {
      const s = this.sessions.get(sid);
      this.sessions.delete(sid);
      this.write(s, T_CLOSE, Buffer.alloc(0), 1);
    }
    clearInterval(this.sweepTimer);
    if (this.sock) this.sock.close();
    this.sock = null;
  }
}

// Локальный SOCKS5 для ядра: только UDP ASSOCIATE, только с логином и паролем.
class FecSocks {
  constructor(fec) {
    this.fec = fec;
    this.user = crypto.randomBytes(8).toString('hex');
    this.pass = crypto.randomBytes(16).toString('hex');
    this.server = null;
    this.port = null;
    this.clients = new Set();
  }

  start() {
    return new Promise((resolve, reject) => {
      this.server = net.createServer((c) => this.onClient(c));
      this.server.once('error', reject);
      this.server.listen(0, '127.0.0.1', () => {
        this.port = this.server.address().port;
        resolve();
      });
    });
  }

  onClient(c) {
    this.clients.add(c);
    c.once('close', () => this.clients.delete(c));
    c.setNoDelay(true);
    let buf = Buffer.alloc(0);
    let stage = 'hello';
    let relay = null;
    let session = null;
    const fail = () => c.destroy();
    c.on('error', () => {});
    c.on('close', () => {
      if (session) session.close();
      if (relay) relay.close();
    });
    c.on('data', (d) => {
      buf = Buffer.concat([buf, d]);
      if (buf.length > 1024) return fail();
      if (stage === 'hello') {
        if (buf.length < 2 || buf.length < 2 + buf[1]) return;
        if (buf[0] !== 5 || !buf.subarray(2, 2 + buf[1]).includes(2)) {
          c.end(Buffer.from([5, 0xff]));
          return;
        }
        buf = buf.subarray(2 + buf[1]);
        stage = 'auth';
        c.write(Buffer.from([5, 2]));
      }
      if (stage === 'auth') {
        if (buf.length < 2) return;
        const ul = buf[1];
        if (buf.length < 3 + ul) return;
        const pl = buf[2 + ul];
        if (buf.length < 3 + ul + pl) return;
        const user = buf.subarray(2, 2 + ul).toString();
        const pass = buf.subarray(3 + ul, 3 + ul + pl).toString();
        buf = buf.subarray(3 + ul + pl);
        if (user !== this.user || pass !== this.pass) {
          c.end(Buffer.from([1, 1]));
          return;
        }
        c.write(Buffer.from([1, 0]));
        stage = 'request';
      }
      if (stage === 'request') {
        if (buf.length < 5) return;
        let a;
        try { a = parseAddr(buf.subarray(3)); } catch { return fail(); }
        if (buf.length < 3 + a.len) return;
        if (buf[1] !== 3) {
          c.end(Buffer.from([5, 7, 0, 1, 0, 0, 0, 0, 0, 0])); // только UDP
          return;
        }
        stage = 'udp';
        this.associate(c, (r, s) => { relay = r; session = s; });
      }
    });
  }

  associate(c, keep) {
    const relay = dgram.createSocket('udp4');
    let peer = null; // адрес ядра — ответы шлём ему
    const session = this.fec.session((p) => {
      if (!peer) return;
      relay.send(Buffer.concat([Buffer.from([0, 0, 0]), p.raw]), peer.port, peer.address);
    });
    keep(relay, session);
    relay.on('error', () => c.destroy());
    relay.on('message', (m, r) => {
      if (r.address !== '127.0.0.1' || m.length < 4 || m[2] !== 0) return; // фрагменты не поддерживаем
      peer = r;
      session.sendRaw(m.subarray(3));
    });
    relay.bind(0, '127.0.0.1', () => {
      const reply = Buffer.from([5, 0, 0, 1, 127, 0, 0, 1, 0, 0]);
      reply.writeUInt16BE(relay.address().port, 8);
      c.write(reply);
    });
  }

  close() {
    if (this.server) {
      this.server.close();
      // Ассоциации ядра тоже закрываем: иначе их сокеты живут до отключения ядра.
      for (const c of this.clients) c.destroy();
    }
    this.server = null;
  }
}

module.exports = { FecClient, FecSocks, fecKeys, seal, unseal, packAddr, parseAddr };
