// Управление процессом C# бэкенда: запуск, ожидание готовности, перезапуск при падении.
const { spawn } = require('child_process');
const path = require('path');
const fs = require('fs');
const crypto = require('crypto');
const { EventEmitter } = require('events');
const { app } = require('electron');
const { isPackaged: IS_PACKAGED } = require('./packaged');

// Бэкенд собирается под две цели (backend/OmniDesk.Backend.csproj): Windows (с WinRT) и Linux (чистый net10.0).
const WIN = process.platform === 'win32';
const TFM = WIN ? 'net10.0-windows10.0.19041.0' : 'net10.0';
const EXE = WIN ? 'OmniDesk.Backend.exe' : 'OmniDesk.Backend';

class Backend extends EventEmitter {
  constructor() {
    super();
    this.token = crypto.randomBytes(24).toString('hex');
    this.port = 0;
    this.proc = null;
    this.stopping = false;
    this.restarts = [];
  }

  get url() {
    return `http://127.0.0.1:${this.port}`;
  }

  resolveCommand() {
    if (IS_PACKAGED) {
      return { cmd: path.join(process.resourcesPath, 'backend', EXE), args: [] };
    }
    // Разработка: свой собранный бэкенд (например, пока bin/Debug занят запущенной копией)
    if (process.env.OMNI_BACKEND_EXE && fs.existsSync(process.env.OMNI_BACKEND_EXE)) return { cmd: process.env.OMNI_BACKEND_EXE, args: [] };
    const root = path.join(__dirname, '..', 'backend');
    // Папка сборки — по целевой платформе этой системы (bin/Debug/net10.0-windows10.0.19041.0 или bin/Debug/net10.0)
    const exe = path.join(root, 'bin', 'Debug', TFM, EXE);
    if (fs.existsSync(exe)) return { cmd: exe, args: [] };
    return { cmd: 'dotnet', args: ['run', '--project', root, '-c', 'Debug', '-f', TFM] };
  }

  // Разработка: если C# исходники новее собранного бэкенда — пересобрать перед запуском.
  // Иначе после правок бэкенда запуск ярлыком (runtime/OmniDesk.exe) поднимал старую сборку:
  // интерфейс уже новый, а бэкенд не знает новых команд. Проверяем только при первом запуске.
  async ensureDevBuild() {
    if (IS_PACKAGED || this.devBuildChecked || process.env.OMNI_BACKEND_EXE) return;
    this.devBuildChecked = true;
    const root = path.join(__dirname, '..', 'backend');
    const csproj = path.join(root, 'OmniDesk.Backend.csproj');
    if (!fs.existsSync(csproj)) return;
    const { cmd } = this.resolveCommand();
    const dll = cmd !== 'dotnet' ? path.join(path.dirname(cmd), 'OmniDesk.Backend.dll') : null;
    const built = dll && fs.existsSync(dll) ? fs.statSync(dll).mtimeMs : 0;
    let newest = 0;
    const walk = (dir) => {
      for (const e of fs.readdirSync(dir, { withFileTypes: true })) {
        if (e.isDirectory()) { if (e.name !== 'bin' && e.name !== 'obj') walk(path.join(dir, e.name)); }
        else if (/\.(cs|csproj)$/i.test(e.name)) newest = Math.max(newest, fs.statSync(path.join(dir, e.name)).mtimeMs);
      }
    };
    try { walk(root); } catch { return; }
    if (built && newest <= built) return;
    console.log('[backend] исходники новее сборки — пересобираю бэкенд…');
    const ok = await new Promise((resolve) => {
      const p = spawn('dotnet', ['build', csproj, '-c', 'Debug', '-f', TFM, '-nologo', '-v', 'q'], { windowsHide: true, stdio: ['ignore', 'pipe', 'pipe'], env: { ...process.env, DOTNET_CLI_TELEMETRY_OPTOUT: '1' } });
      let out = '';
      p.stdout.on('data', (d) => { out += d; });
      p.stderr.on('data', (d) => { out += d; });
      const kill = setTimeout(() => { try { p.kill(); } catch {} }, 180000);
      p.on('error', () => { clearTimeout(kill); resolve(false); });
      p.on('exit', (code) => {
        clearTimeout(kill);
        if (code !== 0) console.error('[backend] сборка не удалась, запускаю прежнюю:\n' + (out.split('\n').filter((l) => /\b(error|ошибка)\b|MSB\d{4}|CS\d{4}/i.test(l)).slice(0, 10).join('\n') || out.trim().split('\n').slice(-10).join('\n')));
        resolve(code === 0);
      });
    });
    if (ok) console.log('[backend] бэкенд пересобран');
  }

  async start() {
    await this.ensureDevBuild().catch((e) => console.error('[backend] проверка сборки:', e.message));
    return new Promise((resolve, reject) => {
      const { cmd, args } = this.resolveCommand();
      const env = {
        ...process.env,
        OMNI_TOKEN: this.token,
        OMNI_PORT: String(this.port || 0),
        OMNI_PARENT_PID: String(process.pid),
        OMNI_APP_VERSION: app.getVersion(),
        // как запустить OmniDesk снаружи (клавиши приложений Windows → --omni-remap=…): в разработке exe + папка проекта
        OMNI_UI_CMD: IS_PACKAGED ? `"${process.execPath}"` : `"${process.execPath}" "${app.getAppPath()}"`,
        DOTNET_CLI_TELEMETRY_OPTOUT: '1',
      };
      const proc = spawn(cmd, args, { env, windowsHide: true, stdio: ['ignore', 'pipe', 'pipe'] });
      this.proc = proc;
      let ready = false;
      const timer = setTimeout(() => {
        if (!ready) reject(new Error('Бэкенд не ответил за 60 секунд'));
      }, 60000);

      let buf = '';
      proc.stdout.setEncoding('utf8');
      proc.stdout.on('data', (chunk) => {
        buf += chunk;
        let idx;
        while ((idx = buf.indexOf('\n')) >= 0) {
          const line = buf.slice(0, idx).trim();
          buf = buf.slice(idx + 1);
          const m = /^OMNI_READY (\d+)/.exec(line);
          if (m && !ready) {
            ready = true;
            clearTimeout(timer);
            this.port = Number(m[1]);
            resolve(this.url);
          } else if (line) {
            console.log('[backend]', line);
          }
        }
      });
      proc.stderr.setEncoding('utf8');
      proc.stderr.on('data', (d) => process.stderr.write('[backend] ' + d));
      proc.on('error', (err) => {
        clearTimeout(timer);
        if (!ready) reject(err);
      });
      proc.on('exit', (code) => {
        this.proc = null;
        if (this.stopping) return;
        console.error(`[backend] завершился с кодом ${code}`);
        if (!ready) return;
        const now = Date.now();
        this.restarts = this.restarts.filter((t) => now - t < 60000);
        if (this.restarts.length >= 5) {
          this.emit('fatal', new Error('Бэкенд падает слишком часто'));
          return;
        }
        this.restarts.push(now);
        setTimeout(() => {
          this.start()
            .then(() => this.emit('restarted', this.url))
            .catch((e) => this.emit('fatal', e));
        }, 1000);
      });
    });
  }

  async request(p, { method = 'GET', body } = {}) {
    const res = await fetch(this.url + p, {
      method,
      headers: { 'X-Omni-Token': this.token, ...(body !== undefined ? { 'Content-Type': 'application/json' } : {}) },
      body: body !== undefined ? JSON.stringify(body) : undefined,
    });
    const text = await res.text();
    const data = text ? JSON.parse(text) : null;
    if (!res.ok) throw new Error(data?.error || `HTTP ${res.status}`);
    return data;
  }

  // Двоичный ответ (снимок экрана) — Buffer без JSON.
  async requestBuffer(p) {
    const res = await fetch(this.url + p, { headers: { 'X-Omni-Token': this.token } });
    if (!res.ok) throw new Error(`HTTP ${res.status}`);
    return Buffer.from(await res.arrayBuffer());
  }

  stop() {
    this.stopping = true;
    if (this.proc) {
      try {
        this.proc.kill();
      } catch {}
    }
  }
}

module.exports = { Backend };
