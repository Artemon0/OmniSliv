// Журнал в файле: %APPDATA%\Game Booster\logs\booster.log (и предыдущий — booster.old.log).
// Пишем пачками раз в секунду; больше 2 МБ — старый файл уходит в .old, начинаем новый.
const fs = require('fs');
const path = require('path');

const MAX_BYTES = 2 * 1024 * 1024;
const HAS_TIME = /^[+-]\d{4} \d{4}-\d\d-\d\d /; // строки ядра уже со временем

class LogFile {
  constructor(dir, name = 'booster') {
    this.dir = dir;
    this.file = path.join(dir, `${name}.log`);
    this.old = path.join(dir, `${name}.old.log`);
    this.pending = [];
    this.timer = null;
    this.size = null;
  }

  stamp(d = new Date()) {
    const p = (n, w = 2) => String(n).padStart(w, '0');
    return `${d.getFullYear()}-${p(d.getMonth() + 1)}-${p(d.getDate())} ${p(d.getHours())}:${p(d.getMinutes())}:${p(d.getSeconds())}`;
  }

  write(line) {
    if (line == null) return;
    for (const l of String(line).split(/\r?\n/)) {
      if (l) this.pending.push(HAS_TIME.test(l) ? l : `[${this.stamp()}] ${l}`);
    }
    if (!this.timer) this.timer = setTimeout(() => this.flush(), 1000);
  }

  flush() {
    clearTimeout(this.timer);
    this.timer = null;
    if (!this.pending.length) return;
    const text = `${this.pending.join('\r\n')}\r\n`;
    this.pending = [];
    try {
      fs.mkdirSync(this.dir, { recursive: true });
      if (this.size == null) this.size = fs.existsSync(this.file) ? fs.statSync(this.file).size : 0;
      if (this.size > MAX_BYTES) {
        fs.rmSync(this.old, { force: true });
        fs.renameSync(this.file, this.old);
        this.size = 0;
      }
      // BOM в начале нового файла: Блокнот и другие редакторы сразу видят UTF-8 (русский текст).
      const data = (this.size === 0 ? '﻿' : '') + text;
      fs.appendFileSync(this.file, data, 'utf8');
      this.size += Buffer.byteLength(data);
    } catch {
      // Журнал — не повод ломать программу (диск полон, файл открыт и т. п.).
      this.size = null;
    }
  }
}

module.exports = { LogFile };
