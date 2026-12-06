// Мост между окнами и главным процессом: только перечисленные каналы.
const { contextBridge, ipcRenderer, webUtils } = require('electron');

const INVOKE = new Set([
  'backend:info', 'settings:changed', 'app:info', 'app:update-check', 'app:pendingFile', 'dialog:open', 'dialog:save',
  'shell:open', 'shell:show', 'shell:external', 'shell:launcher', 'clipboard:write', 'clipboard:read', 'clipboard:image', 'clipboard:files',
  'file:icon', 'file:saveDataUrl', 'image:convert', 'backup:create', 'backup:pick', 'backup:peek', 'backup:restore', 'app:relaunch', 'app:tempDir', 'widget:open', 'widget:list', 'widget:menu', 'widget:close', 'widget:instances', 'widget:update', 'widget:closeId', 'widget:docks', 'widget:layers', 'widget:fit', 'widget:self', 'widget:layerMenu', 'widget:dragStart', 'window:close',
  'overlay:open', 'overlay:init', 'overlay:ready', 'overlay:painted', 'overlay:focus', 'overlay:sync', 'overlay:picked', 'overlay:close', 'overlay:save', 'overlay:region', 'ocr:open', 'ocr:close', 'clippop:hide', 'clippop:open', 'palette:ready', 'palette:hide', 'palette:resize', 'main:show', 'mixer:hide', 'app:desktopShortcut',
  'clicker:open', 'window:minimize', 'window:restore', 'window:setOnTop',
  'crosshair:ready', 'crosshair:size', 'crosshair:preview', 'crosshair:displays',
  'mouse:toggle-hud', 'mouse:show-hud', 'mouse:hide-hud',
  'standalone:open', 'app:capture', 'app:captureScreen',
  'media:status', 'media:convert', 'media:cancel',
  'call:mode', 'call:focus', 'call:fullscreen', 'call:sources',
]);
const SEND = new Set(['player:cmd', 'player:state']);
const ON = new Set(['clippop:show', 'navigate', 'zoom:step', 'backend:changed', 'player:cmd', 'player:state', 'palette:show', 'gb:event', 'overlay:sync', 'overlay:shown', 'overlay:reset', 'picker:picked', 'clicker:tab', 'widget:opts', 'widgets:changed', 'widget:backdrop', 'widget:state', 'crosshair:style', 'media:progress']);
// Game Booster: каналы gb:* (electron/booster/index.js)
const GB = /^gb:[A-Za-z]+$/;

contextBridge.exposeInMainWorld('omni', {
  invoke: (channel, ...args) => {
    if (!INVOKE.has(channel) && !GB.test(channel)) throw new Error(`IPC канал запрещён: ${channel}`);
    return ipcRenderer.invoke(channel, ...args);
  },
  send: (channel, ...args) => {
    if (SEND.has(channel)) ipcRenderer.send(channel, ...args);
  },
  on: (channel, fn) => {
    if (!ON.has(channel)) throw new Error(`IPC канал запрещён: ${channel}`);
    const listener = (_e, ...args) => fn(...args);
    ipcRenderer.on(channel, listener);
    return () => ipcRenderer.removeListener(channel, listener);
  },
  pathForFile: (file) => webUtils.getPathForFile(file),
  // win32 | linux | darwin — модули только для Windows показывают в Linux заглушку (registry.js: os)
  platform: process.platform,
});
