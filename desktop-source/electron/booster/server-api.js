// Запросы к booster-api сервера через туннель: SOCKS5 ядра (вход api-in) → api.booster:80.
// Снаружи API не видно, а адрес сервера в окно не попадает.
const fs = require('fs');
const net = require('net');

const HOST = 'api.booster';

function connect(proxy, timeout) {
  return new Promise((resolve, reject) => {
    const sock = net.connect(proxy.port, '127.0.0.1');
    let buf = Buffer.alloc(0);
    let stage = 0;
    const fail = (e) => { sock.destroy(); reject(e); };
    sock.setTimeout(timeout, () => fail(new Error('сервер не ответил')));
    sock.on('error', fail);
    sock.on('connect', () => sock.write(Buffer.from([5, 1, 2])));
    const onData = (d) => {
      buf = Buffer.concat([buf, d]);
      if (stage === 0 && buf.length >= 2) {
        if (buf[0] !== 5 || buf[1] !== 2) return fail(new Error('SOCKS: нет входа по паролю'));
        buf = buf.subarray(2);
        const u = Buffer.from(proxy.user);
        const p = Buffer.from(proxy.pass);
        sock.write(Buffer.concat([Buffer.from([1, u.length]), u, Buffer.from([p.length]), p]));
        stage = 1;
      }
      if (stage === 1 && buf.length >= 2) {
        if (buf[1] !== 0) return fail(new Error('SOCKS: пароль не принят'));
        buf = buf.subarray(2);
        const h = Buffer.from(HOST);
        sock.write(Buffer.concat([Buffer.from([5, 1, 0, 3, h.length]), h, Buffer.from([0, 80])]));
        stage = 2;
      }
      if (stage === 2 && buf.length >= 10) {
        if (buf[1] !== 0) return fail(new Error('сервер недоступен через туннель'));
        sock.off('data', onData);
        sock.setTimeout(0);
        resolve(sock);
      }
    };
    sock.on('data', onData);
  });
}

// opts: { method, path, body, token, timeout, toFile, onProgress }
// Ответ: { status, json } или, с toFile, { status, size }.
async function request(proxy, opts) {
  if (!proxy) throw new Error('Нет подключения к серверу');
  const timeout = opts.timeout || 8000;
  const sock = await connect(proxy, timeout);
  const body = opts.body ? Buffer.from(JSON.stringify(opts.body)) : null;
  const head = [
    `${opts.method || 'GET'} ${opts.path} HTTP/1.1`,
    `Host: ${HOST}`,
    'Connection: close',
    ...(opts.token ? [`Authorization: Bearer ${opts.token}`] : []),
    ...(body ? ['Content-Type: application/json', `Content-Length: ${body.length}`] : []),
    '', '',
  ].join('\r\n');
  sock.write(body ? Buffer.concat([Buffer.from(head), body]) : head);

  return new Promise((resolve, reject) => {
    let buf = Buffer.alloc(0);
    let status = 0;
    let length = null;
    let got = 0;
    let out = null;
    let finished = false;
    const finish = (err, value) => {
      if (finished) return;
      finished = true;
      sock.destroy();
      if (out) out.end();
      err ? reject(err) : resolve(value);
    };
    sock.setTimeout(timeout, () => finish(new Error('сервер не ответил')));
    sock.on('error', (e) => finish(e));
    sock.on('data', (d) => {
      if (!status) {
        buf = Buffer.concat([buf, d]);
        const end = buf.indexOf('\r\n\r\n');
        if (end < 0) {
          if (buf.length > 16384) finish(new Error('неверный ответ сервера'));
          return;
        }
        const lines = buf.subarray(0, end).toString('latin1').split('\r\n');
        status = Number(lines[0].split(' ')[1]) || 0;
        const cl = lines.find((l) => /^content-length:/i.test(l));
        length = cl ? Number(cl.split(':')[1]) : null;
        d = buf.subarray(end + 4);
        buf = Buffer.alloc(0);
        if (opts.toFile && status === 200) out = fs.createWriteStream(opts.toFile);
      }
      got += d.length;
      if (out) {
        out.write(d);
        if (opts.onProgress && length) opts.onProgress(got / length);
      } else {
        buf = Buffer.concat([buf, d]);
        if (buf.length > 4 << 20) finish(new Error('слишком большой ответ'));
      }
      if (length != null && got >= length) sock.end();
    });
    sock.on('end', () => {
      if (out) {
        if (length != null && got < length) return finish(new Error('загрузка оборвалась'));
        const f = out;
        out = null;
        f.end(() => finish(null, { status, size: got }));
        return;
      }
      let json = null;
      try { json = buf.length ? JSON.parse(buf.toString('utf8')) : null; } catch {}
      finish(null, { status, json });
    });
  });
}

// Короткий JSON-запрос: ошибка сервера превращается в исключение с его текстом.
async function call(proxy, method, path, body, token, timeout) {
  const r = await request(proxy, { method, path, body, token, timeout });
  if (r.status !== 200) throw new Error((r.json && r.json.error) || `ошибка сервера (${r.status})`);
  return r.json;
}

module.exports = { request, call, HOST };
