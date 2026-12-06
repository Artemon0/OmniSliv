import { api } from '../api.js';
import { h, ctxMenu, toast } from '../ui.js';
import { Terminal } from '../../vendor/xterm/xterm-6.0.0.js';
import { FitAddon } from '../../vendor/xterm/addon-fit-0.11.0.js';
import { WebLinksAddon } from '../../vendor/xterm/addon-web-links-0.12.0.js';
import { overlay } from './servers-ui.js';
const THEME = {
    background: '#0d0f15',
    foreground: '#d7dae0',
    cursor: '#a78bfa',
    cursorAccent: '#0d0f15',
    selectionBackground: '#7c5cff55',
    black: '#1e2129',
    red: '#f2777a',
    green: '#8fd18f',
    yellow: '#f6c177',
    blue: '#6aa7ff',
    magenta: '#c792ea',
    cyan: '#5fd7d7',
    white: '#d7dae0',
    brightBlack: '#5c6370',
    brightRed: '#ff8f8f',
    brightGreen: '#a6e3a1',
    brightYellow: '#ffd88a',
    brightBlue: '#8fbcff',
    brightMagenta: '#ddb3ff',
    brightCyan: '#89ecec',
    brightWhite: '#ffffff',
  },
  fontSize = () => {
    try {
      return Number(localStorage.getItem('servers-font')) || 14;
    } catch {
      return 14;
    }
  },
  enc = new TextEncoder();
export function createTerminal(o) {
  const srvTermElement = h('div', {
      class: 'srv-term',
    }),
    srvPaneElement = h(
      'div',
      {
        class: 'srv-pane',
      },
      srvTermElement
    ),
    W = new Terminal({
      fontFamily: 'Cascadia Mono, Cascadia Code, JetBrains Mono, Consolas, monospace',
      fontSize: fontSize(),
      lineHeight: 1.15,
      cursorBlink: true,
      scrollback: 10000,
      theme: THEME,
      allowProposedApi: true,
      macOptionIsMeta: true,
      rightClickSelectsWord: false,
    }),
    J = new FitAddon();
  W.loadAddon(J);
  W.loadAddon(new WebLinksAddon((c, Q) => window.omni.invoke('shell:external', Q)));
  W.open(srvTermElement);
  let z = null,
    P = 'idle',
    n = null,
    S = 0,
    j = 0,
    g = false,
    m = false;
  const x = overlay(srvPaneElement),
    X = (c) => {
      P = c;
      o.onState?.(c);
    },
    F = (c) => W.write('\r\n[2m' + c + '[0m\r\n'),
    U = (c) => W.write('\r\n[31m' + c + '[0m\r\n');
  function f(c) {
    if (z?.readyState === 1) z.send(typeof c === 'string' ? c : JSON.stringify(c));
  }
  let i = {};
  function s(c) {
    if (g) return;
    if (c?.password || c?.passphrase)
      i = {
        password: c.password,
        passphrase: c.passphrase,
        save: c.save,
      };
    c = {
      ...i,
      ...(c || {}),
    };
    clearTimeout(n);
    n = null;
    try {
      z?.close();
    } catch {}
    const Q = o.profile();
    if (!Q) {
      X('off');
      x.error('Подключение удалено', 'Этого сервера больше нет в списке.');
      return;
    }
    X('connecting');
    x.busy('Подключение к ' + Q.user + '@' + Q.host + (Q.port !== 22 ? ':' + Q.port : '') + '…');
    let r = false;
    const socket = new WebSocket(api.url('/servers/term').replace(/^http/, 'ws'));
    z = socket;
    socket.binaryType = 'arraybuffer';
    socket.onopen = () => {
      try {
        J.fit();
      } catch {}
      socket.send(
        JSON.stringify({
          t: 'open',
          profile: Q.id,
          cols: W.cols,
          rows: W.rows,
          ...c,
        })
      );
    };
    socket.onmessage = (Z) => {
      if (socket !== z) return;
      if (Z.data instanceof ArrayBuffer) {
        W.write(new Uint8Array(Z.data));
        return;
      }
      let Y;
      try {
        Y = JSON.parse(Z.data);
      } catch {
        return;
      }
      if (Y.t === 'status' && Y.s === 'connected') ((j = 0), (m = true), x.hide(), X('on'), W.focus());
      else {
        if (Y.t === 'status' && Y.s === 'closed')
          ((r = true),
            X('off'),
            Y.lost ? (U(Y.message), M()) : F(Y.message + '. Enter — подключиться снова'));
        else {
          if (Y.t === 'hostkey')
            ((r = true),
              X('off'),
              x.hostkey(
                Y.info,
                () => s(),
                () => x.error('Подключение отменено', 'Ключ сервера не подтверждён.', () => s())
              ));
          else {
            if (Y.t === 'auth')
              ((r = true),
                X('off'),
                (i = {}),
                x.auth(
                  Q,
                  Y.need,
                  Y.message,
                  (G) => s(G),
                  () => x.error('Подключение отменено', '', () => s())
                ));
            else {
              if (Y.t === 'error') {
                r = true;
                X('off');
                if (Y.fatal) x.error('Не подключиться', Y.message);
                else M(Y.message);
              }
            }
          }
        }
      }
    };
    socket.onclose = () => {
      if (socket !== z || g || r) return;
      X('off');
      M('Связь с OmniSliv прервалась');
    };
  }
  function M(c) {
    if (g) return;
    j++;
    S = Math.min(30, 2 ** Math.min(j, 5));
    const Q = () => {
      if (g) return;
      if (S <= 0) {
        s();
        return;
      }
      x.error(
        m ? 'Соединение потеряно' : 'Не подключиться',
        '' + (c || '') + (c ? '\n' : '') + 'Повтор через ' + S + ' с…',
        () => s(),
        () => {
          clearTimeout(n);
          x.error('Переподключение остановлено', c || '', () => s());
        }
      );
      S--;
      n = setTimeout(Q, 1000);
    };
    Q();
  }
  W.onData((c) => {
    if (P === 'off' && c === '\r' && !n) {
      s();
      return;
    }
    if (z?.readyState === 1 && P === 'on') z.send(enc.encode(c));
  });
  W.onBinary((c) => {
    if (z?.readyState === 1 && P === 'on') z.send(Uint8Array.from(c, (Q) => Q.charCodeAt(0) & 255));
  });
  W.onResize(({ cols: cols, rows: rows }) =>
    f({
      t: 'resize',
      cols: cols,
      rows: rows,
    })
  );
  async function I() {
    const c = await window.omni.invoke('clipboard:read');
    if (c) W.paste(c);
  }
  function u() {
    const c = W.getSelection();
    if (!c) return false;
    window.omni.invoke('clipboard:write', c);
    W.clearSelection();
    return true;
  }
  W.attachCustomKeyEventHandler((event) => {
    if (event.type !== 'keydown') return true;
    const Q = event.ctrlKey && !event.altKey && !event.metaKey;
    if (Q && event.code === 'KeyC' && (event.shiftKey || W.hasSelection()))
      return (u(), event.preventDefault(), false);
    if ((Q && event.code === 'KeyV') || (event.shiftKey && event.code === 'Insert'))
      return (I(), event.preventDefault(), false);
    return true;
  });
  srvTermElement.addEventListener('keydown', (event) => event.stopPropagation());
  srvTermElement.addEventListener('contextmenu', (event) => {
    ctxMenu(event, [
      {
        icon: 'copy',
        label: 'Копировать',
        key: 'Ctrl+C',
        onClick: () => {
          if (!u()) toast('Ничего не выделено');
        },
      },
      {
        icon: 'clipboard-paste',
        label: 'Вставить',
        key: 'Ctrl+V',
        onClick: I,
      },
      {
        icon: 'text-select',
        label: 'Выделить всё',
        onClick: () => W.selectAll(),
      },
      {
        icon: 'eraser',
        label: 'Очистить экран',
        onClick: () => W.clear(),
      },
      '-',
      {
        icon: 'a-arrow-up',
        label: 'Крупнее шрифт',
        onClick: () => q(1),
      },
      {
        icon: 'a-arrow-down',
        label: 'Мельче шрифт',
        onClick: () => q(-1),
      },
      '-',
      {
        icon: 'folder-open',
        label: 'Файлы этого сервера (SFTP)',
        onClick: () => o.openSftp?.(),
      },
      {
        icon: 'copy-plus',
        label: 'Ещё терминал к этому серверу',
        onClick: () => o.duplicate?.(),
      },
      {
        icon: 'refresh-cw',
        label: 'Переподключиться',
        onClick: () => s(),
      },
    ]);
  });
  function q(c) {
    const Q = Math.max(9, Math.min(28, W.options.fontSize + c));
    W.options.fontSize = Q;
    try {
      localStorage.setItem('servers-font', String(Q));
    } catch {}
    y();
  }
  function y() {
    if (!srvPaneElement.isConnected || srvPaneElement.offsetParent === null) return;
    try {
      J.fit();
    } catch {}
  }
  const resizeObserver = new ResizeObserver(() => y());
  resizeObserver.observe(srvTermElement);
  s();
  return {
    el: srvPaneElement,
    focus: () => {
      y();
      W.focus();
    },
    fit: y,
    reconnect: () => s(),
    sendText: (c) => {
      if (z?.readyState === 1 && P === 'on') z.send(enc.encode(c));
    },
    get state() {
      return P;
    },
    dispose() {
      g = true;
      clearTimeout(n);
      resizeObserver.disconnect();
      try {
        z?.close();
      } catch {}
      W.dispose();
    },
  };
}
