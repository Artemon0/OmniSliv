// Клиент службы Game Booster (GameBoosterSvc): одна строка JSON туда, одна обратно.
const net = require('net');

// GB_PIPE — для проверки консольной копии службы (BoosterService.exe --console ИМЯ).
const PIPE = `\\\\.\\pipe\\${process.env.GB_PIPE || 'GameBoosterService'}`;

function call(cmd, params = {}, timeout = 30000) {
  return new Promise((resolve, reject) => {
    const sock = net.connect(PIPE);
    let buf = '';
    const done = (err, value) => {
      clearTimeout(timer);
      sock.destroy();
      err ? reject(err) : resolve(value);
    };
    const timer = setTimeout(() => done(new Error('служба не ответила')), timeout);
    sock.setEncoding('utf8');
    sock.on('connect', () => sock.write(`${JSON.stringify({ cmd, ...params })}\n`));
    sock.on('data', (d) => {
      buf += d;
      const nl = buf.indexOf('\n');
      if (nl < 0) return;
      try {
        done(null, JSON.parse(buf.slice(0, nl)));
      } catch (e) {
        done(e);
      }
    });
    sock.on('error', (e) => done(e));
  });
}

async function available() {
  try {
    return (await call('ping', {}, 2000)).ok === true;
  } catch {
    return false;
  }
}

module.exports = { call, available, PIPE };
