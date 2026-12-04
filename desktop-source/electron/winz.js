// Z-порядок виджетов «над ярлыками»: сразу над окном значков рабочего стола и под всеми окнами программ.
// Двигаем своё окно из главного процесса через koffi; владелец — Progman (тогда «Свернуть все» не прячет виджет).
// Где окно значков и Progman, сообщает C# бэкенд. («Под ярлыками» — дочернее окно слоя обоев, его держит бэкенд.)
let api = null;
function load() {
  if (api || process.platform !== 'win32') return api;
  const koffi = require('koffi');
  const user32 = koffi.load('user32.dll');
  api = {
    SetWindowPos: user32.func('bool __stdcall SetWindowPos(intptr hWnd, intptr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags)'),
    GetWindow: user32.func('intptr __stdcall GetWindow(intptr hWnd, uint uCmd)'),
    IsWindow: user32.func('bool __stdcall IsWindow(intptr hWnd)'),
    SetWindowLongPtrW: user32.func('intptr __stdcall SetWindowLongPtrW(intptr hWnd, int nIndex, intptr dwNewLong)'),
    GetWindowLongPtrW: user32.func('intptr __stdcall GetWindowLongPtrW(intptr hWnd, int nIndex)'),
  };
  return api;
}

const GW_HWNDNEXT = 2;
const GW_HWNDPREV = 3;
const GWLP_HWNDPARENT = -8;
const FLAGS = 0x0001 | 0x0002 | 0x0010; // SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE
const HWND_TOP = 0;

/**
 * Ставит окно сразу под окном значков (layer 'below') или сразу над ним ('desktop').
 * host — { icons, progman } от бэкенда. Возвращает true, если окно на месте.
 */
function keep(hwnd, host, layer) {
  const w = load();
  const icons = host?.icons;
  if (!w || !icons || !w.IsWindow(icons) || icons === hwnd) return false;
  const placed = () => Number(w.GetWindow(icons, layer === 'below' ? GW_HWNDNEXT : GW_HWNDPREV)) === hwnd;
  if (placed()) return true;
  if (host.progman) w.SetWindowLongPtrW(hwnd, GWLP_HWNDPARENT, host.progman);
  if (layer === 'below') w.SetWindowPos(hwnd, icons, 0, 0, 0, 0, FLAGS);
  else w.SetWindowPos(hwnd, Number(w.GetWindow(icons, GW_HWNDPREV)) || HWND_TOP, 0, 0, 0, 0, FLAGS);
  return placed();
}

const HWND_TOPMOST = -1;
/** Поднять окно «поверх всех» наверх этой группы, не активируя его (прицел над оверлеями игр). */
function topmost(hwnd) {
  const w = load();
  if (!w || !w.IsWindow(hwnd)) return false;
  return w.SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0, FLAGS);
}

const GWL_EXSTYLE = -20;
const WS_EX_TOOLWINDOW = 0x80;
const WS_EX_APPWINDOW = 0x40000;
/** Служебное окно: не попадает ни на панель задач, ни в её превью, ни в Alt+Tab (виджеты). */
function toolWindow(hwnd) {
  const w = load();
  if (!w || !w.IsWindow(hwnd)) return false;
  const ex = Number(w.GetWindowLongPtrW(hwnd, GWL_EXSTYLE));
  const next = (ex | WS_EX_TOOLWINDOW) & ~WS_EX_APPWINDOW;
  if (next !== ex) w.SetWindowLongPtrW(hwnd, GWL_EXSTYLE, next);
  return true;
}

module.exports = { keep, topmost, toolWindow };
