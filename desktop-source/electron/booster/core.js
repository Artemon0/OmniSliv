// Запуск и остановка ядра sing-box, опрос его Clash API.
// Обычно ядро запускает служба Game Booster (от SYSTEM), и окну права администратора не нужны.
// Если службы нет, а окно запущено от администратора, ядро запускается напрямую (booster-core.exe).
const { EventEmitter } = require('events');
const { spawn, execFile } = require('child_process');
const crypto = require('crypto');
const http = require('http');
const net = require('net');
const fs = require('fs');
const path = require('path');
const { buildClientConfig, detectIpv6 } = require('./config-builder');
const { parseProfile } = require('./profile');
const service = require('./service-client');

const CORE_EXE = 'booster-core.exe';
const DELAY_URL = 'https://www.gstatic.com/generate_204';
// Для «примерного пинга» — без TLS: меньше лишних обменов, ближе к задержке самого маршрута.
const PING_URL = 'http://cp.cloudflare.com/generate_204';
// Выходы, которые ведут через сервер.
const PROXIED = new Set(['hy2', 'reality', 'fec']);
// Адаптер прошлого запуска ещё не удалён (ядро закрыли жёстко): через пару секунд Windows его отпускает.
const ADAPTER_BUSY = /configure tun interface|create adapter|open existing adapter/i;

function freePort() {
  return new Promise((resolve, reject) => {
    const srv = net.createServer();
    srv.listen(0, '127.0.0.1', () => {
      const { port } = srv.address();
      srv.close(() => resolve(port));
    });
    srv.on('error', reject);
  });
}

const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

class Core extends EventEmitter {
  constructor({ coreDir, workDir }) {
    super();
    this.exe = path.resolve(coreDir, CORE_EXE);
    this.workDir = workDir;
    this.backend = null; // 'service' | 'local' — чем запущено текущее ядро
    this.child = null;
    this.status = { state: 'idle' }; // idle | connecting | connected | error
    this.logs = [];
    this.api = null; // Clash API ядра
    this.apiProxy = null; // вход api-in ядра: запросы к booster-api сервера
    this.connections = []; // последние соединения из Clash API
    this.statsTimer = null;
    this.watchTimer = null;
    this.lastTotals = null;
    this.session = 0; // номер запуска: ответы от прошлых запусков игнорируем
    this.logSince = null; // до какой строки забрали журнал службы
  }

  available() {
    return fs.existsSync(this.exe);
  }

  version() {
    try {
      return fs.readFileSync(path.join(path.dirname(this.exe), 'VERSION'), 'utf8').trim();
    } catch {
      return null;
    }
  }

  setStatus(patch) {
    this.status = { ...this.status, ...patch };
    this.emit('status', this.status);
  }

  log(line) {
    this.logs.push(line);
    if (this.logs.length > 500) this.logs.splice(0, this.logs.length - 500);
    this.emit('log', line);
  }

  async getLogs() {
    if (this.backend === 'service' || (await service.available())) {
      try {
        const r = await service.call('logs');
        if (r.ok) return r.logs.join('\n');
      } catch {}
    }
    return this.logs.join('\n');
  }

  // Убираем ядро, оставшееся от прошлого запуска (например, после падения окна).
  static async killStray() {
    if (await service.available()) {
      await service.call('stop').catch(() => {});
      return;
    }
    await new Promise((resolve) => execFile('taskkill', ['/F', '/T', '/IM', CORE_EXE], { windowsHide: true }, () => resolve()));
  }

  // Новые строки журнала службы — событием 'corelog' (для файла журнала).
  async pullServiceLogs() {
    let r;
    try {
      r = await service.call('logs', { since: this.logSince == null ? 0 : this.logSince }, 5000);
    } catch {
      return;
    }
    if (!r.ok || typeof r.next !== 'number') return; // старая служба: журнала по кусочкам у неё нет
    if (r.lost) this.emit('corelog', `--- пропущено строк журнала: ${r.lost}`);
    for (const l of r.logs || []) this.emit('corelog', l);
    this.logSince = r.next;
  }

  // Ядро упало при старте из-за занятого адаптера — пробуем ещё (не больше двух повторов).
  retryable(tail) {
    return this.status.state === 'connecting' && this.attempt < 2 && ADAPTER_BUSY.test(tail);
  }

  // params: { profileText, mode, protocol, processes, processDirs, fec }
  async start(params, attempt = 0) {
    await this.stop();
    const session = ++this.session;
    this.attempt = attempt;
    this.adapterBusy = false;
    this.setStatus({ state: 'connecting', mode: params.mode, error: null, outbound: null, warning: null, details: null });
    this.log(`--- запуск: режим ${params.mode === 'vpn' ? 'VPN' : 'игры'}, процессов ${params.processes.length}, папок игр ${params.processDirs.length}`);

    const ok = (await service.available()) ? await this.startViaService(params, session) : await this.startLocal(params, session);
    if (!ok || session !== this.session) return;

    // Ждём, пока поднимется Clash API — значит, ядро стартовало.
    let up = false;
    // До 25 секунд: на медленном диске или под антивирусом ядро стартует дольше.
    for (let i = 0; i < 125 && session === this.session && this.status.state === 'connecting' && !this.adapterBusy; i++) {
      try {
        await this.request('GET', '/version');
        up = true;
        break;
      } catch {
        await sleep(200);
      }
    }
    if (session === this.session && this.adapterBusy) {
      this.log('--- сетевой адаптер от прошлого запуска ещё занят: повтор через 3 с');
      await sleep(3000);
      if (session === this.session) await this.start(params, attempt + 1);
      return;
    }
    if (session !== this.session || this.status.state !== 'connecting') return;
    if (!up) {
      const details = await this.getLogs();
      await this.stop();
      this.setStatus({ state: 'error', error: 'Ядро не запустилось за 25 секунд.', details: details.split('\n').slice(-6).join('\n') });
      return;
    }

    this.protocol = params.protocol;
    const outbound = await this.pickOutbound(params.protocol, params.prefer);
    if (session !== this.session) return;
    this.setStatus({
      state: 'connected',
      since: Date.now(),
      outbound,
      warning: outbound ? null : 'Сервер не отвечает ни по Hysteria2, ни по Reality. Проверьте, что он запущен и порты открыты.',
    });
    this.startStats();
  }

  async startViaService(params, session) {
    this.backend = 'service';
    let r;
    try {
      r = await service.call('start', {
        profile: params.profileText,
        mode: params.mode,
        protocol: params.protocol,
        processes: params.processes,
        processDirs: params.processDirs,
        fec: params.fec || undefined,
      });
    } catch (e) {
      r = { ok: false, error: e.message };
    }
    if (session !== this.session) return false;
    if (!r.ok) {
      this.backend = null;
      this.setStatus({ state: 'error', error: `Служба: ${r.error}` });
      return false;
    }
    this.api = { port: r.clashPort, secret: r.clashSecret };
    // Старая служба (версия 1) входа для API не создаёт: тогда API сервера недоступен.
    this.apiProxy = r.api ? { port: r.api.port, user: r.api.user, pass: r.api.pass } : null;
    this.log('--- ядро запущено службой');
    // Служба сама следит за ядром; мы раз в 2 с спрашиваем, живо ли оно.
    this.watchTimer = setInterval(async () => {
      await this.pullServiceLogs();
      let st;
      try { st = await service.call('status', {}, 5000); } catch { return; }
      if (session !== this.session || st.running) return;
      this.stopTimers();
      this.backend = null;
      const tail = (st.logs || []).slice(-6).join('\n');
      if (this.retryable(tail)) {
        this.adapterBusy = true;
        return;
      }
      const denied = /access is denied/i.test(tail);
      this.setStatus({ state: 'error', error: denied ? 'Ядру не хватило прав.' : `Ядро остановилось (код ${st.exitCode}).`, details: tail });
    }, 2000);
    return true;
  }

  async startLocal(params, session) {
    if (!this.available()) {
      this.setStatus({ state: 'error', error: 'Служба Game Booster не запущена, а ядра рядом нет.' });
      return false;
    }
    this.backend = 'local';
    const port = await freePort();
    const secret = crypto.randomBytes(16).toString('hex');
    this.api = { port, secret };
    let apiPort;
    do apiPort = await freePort(); while (apiPort === port);
    this.apiProxy = { port: apiPort, user: crypto.randomBytes(8).toString('hex'), pass: crypto.randomBytes(16).toString('hex') };
    const config = buildClientConfig({
      profile: parseProfile(params.profileText),
      mode: params.mode,
      protocol: params.protocol,
      processes: params.processes,
      processDirs: params.processDirs,
      clashPort: port,
      clashSecret: secret,
      api: this.apiProxy,
      fec: params.fec,
      hostIpv6: await detectIpv6(),
    });
    fs.mkdirSync(this.workDir, { recursive: true });
    const cfgPath = path.join(this.workDir, 'config.json');
    fs.writeFileSync(cfgPath, JSON.stringify(config, null, 2));

    const child = spawn(this.exe, ['run', '-c', cfgPath, '-D', this.workDir, '--disable-color'], {
      windowsHide: true,
      cwd: this.workDir,
    });
    this.child = child;
    const onData = (buf) => buf.toString().split(/\r?\n/).filter(Boolean).forEach((l) => this.log(l));
    child.stdout.on('data', onData);
    child.stderr.on('data', onData);
    child.on('error', (err) => {
      if (this.child !== child) return;
      this.child = null;
      this.setStatus({ state: 'error', error: `Не удалось запустить ядро: ${err.message}` });
    });
    child.on('exit', (code) => {
      if (this.child !== child) return;
      this.child = null;
      this.stopTimers();
      const tail = this.logs.slice(-6).join('\n');
      if (this.retryable(tail)) {
        this.adapterBusy = true;
        return;
      }
      const denied = /access is denied|requires elevation|administrator/i.test(tail);
      this.setStatus({
        state: 'error',
        error: denied ? 'Нужны права администратора или служба Game Booster.' : `Ядро остановилось (код ${code}).`,
        details: tail,
      });
    });
    return session === this.session;
  }

  // auto: сначала Hysteria2 (UDP, лучше для игр); если UDP режут — Reality (TCP).
  // prefer — протокол, который сработал в прошлый раз: у кого провайдер режет UDP, не ждём Hysteria2.
  // Два круга: второй — с долгим ожиданием (первое соединение через DPI бывает медленным).
  async pickOutbound(protocol, prefer) {
    let order = protocol === 'reality' ? ['reality'] : protocol === 'hy2' ? ['hy2'] : ['hy2', 'reality'];
    if (protocol === 'auto' && order.includes(prefer)) order = [prefer, ...order.filter((t) => t !== prefer)];
    const session = this.session;
    for (const timeout of [4000, 8000]) {
      for (const tag of order) {
        if (session !== this.session) return null;
        const ms = await this.delay(tag, DELAY_URL, timeout);
        if (ms != null) {
          if (protocol === 'auto') await this.request('PUT', '/proxies/proxy', { name: tag }).catch(() => {});
          this.log(`--- протокол ${tag}: ${ms} мс`);
          return tag;
        }
        this.log(`--- протокол ${tag}: нет ответа за ${timeout / 1000} с`);
      }
    }
    return null;
  }

  // Сервер не ответил при подключении или перестал отвечать выбранным протоколом — ищем рабочий заново,
  // не отключаясь. true — нашли.
  async repick() {
    if (this.status.state !== 'connected' || this.repicking) return false;
    this.repicking = true;
    try {
      const session = this.session;
      const outbound = await this.pickOutbound(this.protocol || 'auto', this.status.outbound);
      if (session !== this.session || this.status.state !== 'connected') return false;
      if (outbound && outbound !== this.status.outbound) this.log(`--- переключились на ${outbound}`);
      if (outbound) this.setStatus({ ...this.status, outbound, warning: null });
      return !!outbound;
    } finally {
      this.repicking = false;
    }
  }

  async delay(tag, url = DELAY_URL, timeout = 4000) {
    try {
      const r = await this.request('GET', `/proxies/${tag}/delay?timeout=${timeout}&url=${encodeURIComponent(url)}`, null, timeout + 2000);
      return typeof r.delay === 'number' ? r.delay : null;
    } catch {
      return null;
    }
  }

  async stop() {
    this.session++;
    this.stopTimers();
    const backend = this.backend;
    this.backend = null;
    if (backend === 'service') {
      await service.call('stop').catch(() => {});
      await this.pullServiceLogs();
      this.log('--- остановлено');
    }
    const child = this.child;
    this.child = null;
    if (child) {
      const exited = new Promise((r) => child.once('exit', r));
      child.kill();
      await Promise.race([exited, sleep(3000)]);
      this.log('--- остановлено');
    }
    this.api = null;
    this.apiProxy = null;
    this.connections = [];
    if (this.status.state !== 'idle') this.setStatus({ state: 'idle', error: null, warning: null, outbound: null });
  }

  stopTimers() {
    clearInterval(this.statsTimer);
    clearInterval(this.watchTimer);
    this.statsTimer = null;
    this.watchTimer = null;
  }

  startStats() {
    this.lastTotals = null;
    this.statsTimer = setInterval(() => this.pollStats().catch(() => {}), 1000);
  }

  async pollStats() {
    const r = await this.request('GET', '/connections');
    const now = Date.now();
    let up = 0;
    let down = 0;
    if (this.lastTotals) {
      const dt = (now - this.lastTotals.t) / 1000;
      up = Math.max(0, (r.uploadTotal - this.lastTotals.up) / dt);
      down = Math.max(0, (r.downloadTotal - this.lastTotals.down) / dt);
    }
    this.lastTotals = { t: now, up: r.uploadTotal, down: r.downloadTotal };

    const byProcess = {};
    let proxied = 0;
    this.connections = r.connections || [];
    for (const c of this.connections) {
      const chains = c.chains || [];
      if (!chains.some((x) => PROXIED.has(x))) continue;
      proxied++;
      const p = c.metadata && c.metadata.processPath ? path.win32.basename(c.metadata.processPath) : 'другое';
      byProcess[p] = (byProcess[p] || 0) + 1;
    }
    this.emit('stats', { up, down, proxied, byProcess, total: (r.connections || []).length });
  }

  async tunnelDelay() {
    if (this.status.state !== 'connected' || !this.status.outbound) return null;
    return this.delay(this.status.outbound, PING_URL);
  }

  request(method, pathname, body, timeout = 6000) {
    const { port, secret } = this.api || {};
    if (!port) return Promise.reject(new Error('no api'));
    return new Promise((resolve, reject) => {
      const data = body ? JSON.stringify(body) : null;
      const req = http.request({
        host: '127.0.0.1', port, path: pathname, method, timeout,
        headers: { Authorization: `Bearer ${secret}`, ...(data ? { 'Content-Type': 'application/json' } : {}) },
      }, (res) => {
        let buf = '';
        res.on('data', (d) => { buf += d; });
        res.on('end', () => {
          if (res.statusCode >= 400) return reject(new Error(`${res.statusCode} ${buf}`));
          try { resolve(buf ? JSON.parse(buf) : {}); } catch { resolve({}); }
        });
      });
      req.on('timeout', () => req.destroy(new Error('timeout')));
      req.on('error', reject);
      if (data) req.write(data);
      req.end();
    });
  }
}

// Пинг до сервера: время TCP-рукопожатия с портом Reality (ICMP требует сырых сокетов).
function tcpPing(host, port, timeout = 2000) {
  return new Promise((resolve) => {
    const t0 = process.hrtime.bigint();
    const sock = net.connect({ host, port });
    const done = (v) => { sock.destroy(); resolve(v); };
    sock.setTimeout(timeout, () => done(null));
    sock.once('connect', () => done(Number(process.hrtime.bigint() - t0) / 1e6));
    sock.once('error', () => done(null));
  });
}

module.exports = { Core, tcpPing, PROXIED };
