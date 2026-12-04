// Установленная версия или запуск из исходников.
// app.isPackaged в Electron означает лишь «exe называется не electron.exe» — а в разработке мы запускаемся
// через runtime/OmniDesk.exe (tools/make-runtime.js), рядом с которым лежит метка .omnidesk-runtime.
const { app } = require('electron');
const fs = require('fs');
const path = require('path');

const devRuntime = fs.existsSync(path.join(path.dirname(process.execPath), '.omnidesk-runtime'));

module.exports = { isPackaged: app.isPackaged && !devRuntime, devRuntime };
