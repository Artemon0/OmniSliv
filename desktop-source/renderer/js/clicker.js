import { initApi, api, settings } from './api.js';
import { initStreamer } from './streamer.js';
import {
  h,
  clear,
  icon,
  btn,
  iconBtn,
  guard,
  toast,
  toastError,
  modal,
  field,
  input,
  select,
  toggle,
  seg,
  tabs,
  keycaps,
  hotkeyLabel,
  hotkeyText,
  hotkeyTokens,
  tokenOfCode,
  isModToken,
  keyLabel,
  confirmDialog,
  promptDialog,
  ctxMenu,
  duration,
  num,
  uid,
} from './ui.js';
import { recordHotkey } from './hotkey-recorder.js';
import { initTheme } from './theme.js';
await initApi();
await settings.load().catch(() => {});
initStreamer();
initTheme('other');
const BUTTONS = [
    ['left', 'Левая'],
    ['right', 'Правая'],
    ['middle', 'Средняя'],
    ['x1', 'Боковая 1'],
    ['x2', 'Боковая 2'],
  ],
  BTN_SHORT = {
    left: 'ЛКМ',
    right: 'ПКМ',
    middle: 'СКМ',
    x1: 'X1',
    x2: 'X2',
  },
  CLICK_TYPES = [
    ['single', 'Одиночный'],
    ['double', 'Двойной'],
    ['triple', 'Тройной'],
    ['hold', 'Зажать и держать'],
  ],
  POSITIONS = [
    ['cursor', 'Под курсором'],
    ['fixed', 'В точке'],
    ['points', 'По точкам'],
    ['area', 'Случайно в области'],
  ],
  REPEATS = [
    ['infinite', 'Пока не остановлю'],
    ['count', 'Число кликов'],
    ['time', 'По времени'],
  ],
  ACTIVATIONS = [
    ['toggle', 'Нажал — старт, нажал — стоп'],
    ['hold', 'Пока зажата клавиша'],
  ],
  CPS_PRESETS = [
    [1000, '1/с'],
    [200, '5/с'],
    [100, '10/с'],
    [50, '20/с'],
    [20, '50/с'],
    [10, '100/с'],
    [60000, 'раз в минуту'],
  ],
  CLICKER_HOTKEYS = [
    ['toggle', 'Автокликер: старт / стоп', 'mouse-pointer-click'],
    ['play', 'Воспроизвести последний макрос / стоп', 'play'],
    ['record', 'Запись макроса: начать / закончить', 'circle-dot'],
    ['stop', 'Остановить всё', 'octagon-x'],
  ],
  GLOBAL_HOTKEY_NAMES = {
    palette: 'Палитра команд',
    colorPicker: 'Пипетка',
    ruler: 'Линейка',
    marker: 'Маркер на экране',
    awake: '«Не спать»',
    showMain: 'Показать OmniDesk',
    gbToggle: 'Game Booster',
    newNote: 'Новая заметка',
    voiceNote: 'Голосовая заметка',
    clipboard: 'Буфер обмена',
    crosshair: 'Прицел',
    crosshairNext: 'Следующий прицел',
  },
  STEP_TYPES = {
    click: ['Клик', 'mouse-pointer-click'],
    move: ['Переместить мышь', 'move'],
    down: ['Нажать кнопку мыши', 'mouse-pointer-2'],
    up: ['Отпустить кнопку мыши', 'mouse-pointer'],
    wheel: ['Колесо мыши', 'mouse'],
    key: ['Нажать клавишу', 'keyboard'],
    keyDown: ['Зажать клавишу', 'arrow-down-to-line'],
    keyUp: ['Отпустить клавишу', 'arrow-up-from-line'],
    text: ['Напечатать текст', 'type'],
    delay: ['Пауза', 'hourglass'],
  },
  KEY_LIST = [
    'Space',
    'Enter',
    'Tab',
    'Esc',
    'Backspace',
    'Delete',
    'Insert',
    'Home',
    'End',
    'PageUp',
    'PageDown',
    'Up',
    'Down',
    'Left',
    'Right',
    ...Array.from(
      {
        length: 24,
      },
      (o, l) => 'F' + (l + 1)
    ),
    'LCtrl',
    'RCtrl',
    'LShift',
    'RShift',
    'LAlt',
    'RAlt',
    'LWin',
    'RWin',
    'Apps',
    'PrintScreen',
    'Pause',
    'ScrollLock',
    'CapsLock',
    ...Array.from(
      {
        length: 10,
      },
      (o, l) => 'Num' + l
    ),
    'NumAdd',
    'NumSub',
    'NumMul',
    'NumDiv',
    'NumDecimal',
  ],
  store = {
    get: (o, l) => {
      try {
        const D = localStorage.getItem('ck-' + o);
        return D === null ? l : JSON.parse(D);
      } catch {
        return l;
      }
    },
    set: (o, l) => {
      try {
        localStorage.setItem('ck-' + o, JSON.stringify(l));
      } catch {}
    },
  };
let data = await api.get('/clicker'),
  cfg = data.config,
  state = data.state,
  macros = await api.get('/macros').catch(() => []),
  selId = store.get('macro', null),
  tab = new URLSearchParams(location.search).get('tab') || store.get('tab', 'clicker'),
  cfgTimer = null;
const saveCfg = () => {
  clearTimeout(cfgTimer);
  cfgTimer = setTimeout(flushCfg, 300);
};
async function flushCfg() {
  clearTimeout(cfgTimer);
  cfgTimer = null;
  cfg = await api.put('/clicker/config', cfg).catch((error) => {
    toastError(error);
    return cfg;
  });
}
const setCfg = (o, l) => {
  cfg[o] = l;
  saveCfg();
  renderStatus();
};
function numIn(
  o,
  l,
  {
    min: min,
    max: max,
    step = 1,
    width = '84px',
    suffix: suffix,
    placeholder: placeholder,
    allowEmpty = false,
  } = {}
) {
  const ckNumElement = h('input', {
    class: 'input ck-num',
    type: 'number',
    value: o ?? '',
    min: min,
    max: max,
    step: step,
    placeholder: placeholder,
    style: {
      width: width,
    },
  });
  ckNumElement.addEventListener('input', () => {
    if (ckNumElement.value === '') {
      if (allowEmpty) l(null);
      return;
    }
    let n = Number(ckNumElement.value);
    if (Number.isNaN(n)) return;
    if (min !== undefined && n < min) n = min;
    if (max !== undefined && n > max) n = max;
    l(n);
  });
  return suffix
    ? h(
        'span',
        {
          class: 'ck-unit',
        },
        ckNumElement,
        h(
          'span',
          {
            class: 'muted small',
          },
          suffix
        )
      )
    : ckNumElement;
}
const row = (o, l, D) =>
    h(
      'div',
      {
        class: 'set-row',
      },
      h(
        'div',
        {
          class: 'grow',
        },
        h('div', o),
        D
          ? h(
              'div',
              {
                class: 'tiny muted',
              },
              D
            )
          : null
      ),
      l
    ),
  card = (o, l, ...D) =>
    h(
      'div',
      {
        class: 'card col ck-card',
      },
      h(
        'h3',
        {
          class: 'row',
        },
        icon(o, 17),
        l
      ),
      ...D
    );
function captureKey(o, l = 'Клавиша') {
  return new Promise((D) => {
    let W = o || '',
      J = null;
    const hkResultElement = h('div', {
        class: 'hk-result ck-capture',
      }),
      P = () =>
        clear(
          hkResultElement,
          keycaps(W, {
            big: true,
            empty: 'нажмите клавишу…',
          })
        ),
      n = (event) => {
        if (event.target.tagName === 'SELECT') return;
        event.preventDefault();
        event.stopPropagation();
        if (event.repeat) return;
        const g = tokenOfCode(event.code);
        if (!g) return;
        const m = [
          event.ctrlKey && 'Ctrl',
          event.altKey && 'Alt',
          event.shiftKey && 'Shift',
          event.metaKey && 'Win',
        ].filter(Boolean);
        W = isModToken(g) ? g : hotkeyText([...m, g]);
        P();
      };
    window.addEventListener('keydown', n, true);
    const S = select(
      [['', 'Или выберите из списка…'], ...KEY_LIST.map((j) => [j, keyLabel(j)])],
      '',
      (j) => {
        j && ((W = j), P());
      }
    );
    P();
    modal({
      title: l,
      icon: 'keyboard',
      body: h(
        'div',
        {
          class: 'col',
        },
        h(
          'div',
          {
            class: 'muted small',
          },
          'Нажмите клавишу или сочетание (Ctrl+C, Shift+F5). Модификатор отдельно — тоже можно: удобно для «зажать Shift».'
        ),
        hkResultElement,
        S,
        h(
          'div',
          {
            class: 'tiny muted',
          },
          'Win, PrtSc и сочетания, которые перехватывает Windows, выбирайте из списка.'
        )
      ),
      actions: [
        {
          label: 'Отмена',
        },
        {
          label: 'Готово',
          primary: true,
          onClick: () => {
            J = W || null;
          },
        },
      ],
      onClose: () => {
        window.removeEventListener('keydown', n, true);
        D(J);
      },
    });
  });
}
async function pickPoint() {
  const o = store.get('pickMinimize', true);
  toast(
    'Укажите точку',
    'Кликните левой кнопкой в нужное место экрана. Esc или правая кнопка — отмена.',
    'info',
    null,
    6000
  );
  o && (await window.omni.invoke('window:minimize'), await new Promise((l) => setTimeout(l, 250)));
  try {
    return (await api.post('/clicker/pick')).point;
  } catch (error) {
    toastError(error);
    return null;
  } finally {
    if (o) window.omni.invoke('window:restore');
  }
}
const fmtMs = (o) =>
    o < 1000 ? Math.round(o) + ' мс' : o < 60000 ? num(o / 1000, 1) + ' с' : duration(o),
  xyText = (o) => (o ? o.x + ', ' + o.y : 'не задано'),
  app = document.getElementById('ck-app'),
  titleStatus = document.getElementById('ck-title-status'),
  side = h('aside', {
    class: 'ck-side',
  }),
  main = h('main', {
    class: 'ck-main',
  }),
  pane = h('div', {
    class: 'ck-pane',
  });
let pinned = store.get('pinned', false);
const pinBtn = iconBtn('pin', 'Поверх всех окон', () => setPinned(!pinned));
function setPinned(o) {
  pinned = o;
  store.set('pinned', o);
  pinBtn.classList.toggle('active', o);
  window.omni.invoke('window:setOnTop', o);
}
setPinned(pinned);
clear(document.getElementById('ck-title-actions'), pinBtn);
const tabsEl = tabs(
  [
    ['clicker', 'Автокликер', 'mouse-pointer-click'],
    ['macros', 'Макросы', 'list-video'],
    ['hotkeys', 'Горячие клавиши', 'keyboard'],
  ],
  tab,
  (o) => {
    tab = o;
    store.set('tab', o);
    renderPane();
  }
);
clear(main, tabsEl, pane);
clear(app, side, main);
window.omni.on('clicker:tab', (o) => {
  tab = o;
  tabsEl.set(o);
  renderPane();
});
function renderPane() {
  if (tab === 'macros') renderMacros();
  else {
    if (tab === 'hotkeys') renderHotkeys();
    else renderClicker();
  }
}
function describeConfig() {
  const o =
      cfg.button === 'key' ? 'клавиша ' + hotkeyLabel(cfg.key) : BTN_SHORT[cfg.button] || cfg.button,
    l =
      cfg.clickType === 'hold'
        ? 'зажать'
        : cfg.clickType === 'double'
          ? 'двойной'
          : cfg.clickType === 'triple'
            ? 'тройной'
            : '',
    D =
      cfg.clickType === 'hold'
        ? ''
        : cfg.intervalMs >= 1000
          ? 'каждые ' + duration(cfg.intervalMs)
          : num(1000 / cfg.intervalMs, 1) + '/с',
    W = POSITIONS.find(([z]) => z === cfg.position)?.[1].toLowerCase(),
    J =
      cfg.repeat === 'count'
        ? cfg.count + ' раз'
        : cfg.repeat === 'time'
          ? '' + duration(cfg.durationSec * 1000)
          : 'бесконечно';
  return [o, l, D, W, J].filter(Boolean).join(' · ');
}
function renderStatus() {
  const o = state || {},
    l = settings.get().clicker?.hotkeys || {},
    running = o.running,
    W = o.startedAt ? Date.now() - o.startedAt : 0,
    J = o.recording ? 'rec' : running === 'clicker' ? 'run' : running === 'macro' ? 'macro' : 'idle',
    z = {
      rec: 'Идёт запись макроса',
      run: 'Автокликер работает',
      macro: 'Макрос «' + (o.name || '') + '»',
      idle: 'Остановлено',
    }[J];
  clear(
    titleStatus,
    J === 'idle'
      ? null
      : h(
          'span',
          {
            class: 'badge ' + (J === 'rec' ? 'danger' : 'ok'),
          },
          h('span', {
            class: 'ck-dot',
          }),
          z
        )
  );
  const P = [];
  if (running === 'clicker')
    P.push(
      ['Кликов', num(o.count)],
      ['Время', duration(W)],
      ['Скорость', W > 500 ? num(o.count / (W / 1000), 1) + '/с' : '—']
    );
  else {
    if (running === 'macro')
      P.push(['Шагов', num(o.count)], ['Круг', o.round || 1], ['Время', duration(W)]);
    else {
      if (o.recording) P.push(['Событий', num(o.recorded)]);
    }
  }
  clear(
    side,
    h(
      'button',
      {
        class: ['ck-big', J === 'run' && 'on', J === 'rec' && 'rec', J === 'macro' && 'on'],
        title: J === 'idle' ? 'Запустить автокликер' : 'Остановить',
        onClick: () =>
          guard(async () => {
            if (J === 'idle') (await flushCfg(), (state = await api.post('/clicker/start')));
            else {
              if (J === 'rec') await stopRecording();
              else state = await api.post('/clicker/stop');
            }
            renderStatus();
          }),
      },
      icon(J === 'idle' ? 'play' : 'square', 46),
      h('span', J === 'idle' ? 'Старт' : 'Стоп')
    ),
    h(
      'div',
      {
        class: 'ck-state',
      },
      z
    ),
    o.paused
      ? h(
          'div',
          {
            class: 'ck-paused small',
          },
          icon('pause', 14),
          o.paused
        )
      : null,
    P.length
      ? h(
          'div',
          {
            class: 'ck-stats',
          },
          P.map(([n, S]) =>
            h(
              'div',
              {
                class: 'stat',
              },
              h(
                'div',
                {
                  class: 'label',
                },
                n
              ),
              h(
                'div',
                {
                  class: 'value',
                },
                S
              )
            )
          )
        )
      : null,
    J === 'idle' && o.lastStop
      ? h(
          'div',
          {
            class: 'tiny muted ck-last',
          },
          o.lastStop
        )
      : null,
    h(
      'div',
      {
        class: 'ck-summary small dim',
      },
      describeConfig()
    ),
    h(
      'div',
      {
        class: 'col ck-side-btns',
      },
      o.recording
        ? btn('Остановить запись', {
            icon: 'square',
            cls: 'danger solid',
            onClick: () => guard(stopRecording),
          })
        : btn('Записать макрос', {
            icon: 'circle-dot',
            onClick: () => openRecordDialog(),
          }),
      btn('Остановить всё', {
        icon: 'octagon-x',
        cls: 'ghost',
        disabled: J === 'idle',
        onClick: () =>
          guard(async () => {
            state = await api.post('/clicker/stop');
            renderStatus();
          }),
      })
    ),
    h(
      'div',
      {
        class: 'ck-keys col',
      },
      h(
        'div',
        {
          class: 'tiny muted',
        },
        'Горячие клавиши'
      ),
      ...CLICKER_HOTKEYS.filter(([n]) => l[n]).map(([n, S]) =>
        h(
          'div',
          {
            class: 'row small',
          },
          h(
            'span',
            {
              class: 'grow dim ellipsis',
            },
            S.split(':')[0]
          ),
          keycaps(l[n])
        )
      ),
      cfg.failSafe
        ? h(
            'div',
            {
              class: 'tiny muted',
            },
            'Аварийная остановка: курсор в левый верхний угол экрана'
          )
        : null
    ),
    o.hookActive === false
      ? h(
          'div',
          {
            class: 'banner warn small',
          },
          icon('alert-triangle'),
          'Перехват клавиатуры не запущен — горячие клавиши автокликера не работают. Используйте кнопки в окне.'
        )
      : null
  );
}
setInterval(() => {
  if (state?.running) renderStatus();
}, 500);
api.on('clicker.state', (o) => {
  const l = state?.running || state?.recording;
  state = o;
  renderStatus();
  if (tab === 'macros' && !!l !== !!(o.running || o.recording)) renderMacroList();
});
api.on('clicker.picking', () => {});
api.on('$connected', async () => {
  data = await api.get('/clicker').catch(() => data);
  state = data.state;
  renderStatus();
});
function renderClicker() {
  const hkBtnButton = h(
      'button',
      {
        class: 'hk-btn',
        type: 'button',
        title: 'Выбрать клавишу',
        onClick: async () => {
          const s = await captureKey(cfg.key, 'Какую клавишу нажимать');
          s && (setCfg('key', s), renderClicker());
        },
      },
      keycaps(cfg.key)
    ),
    l = card(
      'mouse-pointer-click',
      'Что нажимать',
      field(
        'Кнопка',
        seg([...BUTTONS, ['key', 'Клавиша']], cfg.button, (s) => {
          setCfg('button', s);
          renderClicker();
        })
      ),
      cfg.button === 'key'
        ? row(
            'Клавиша или сочетание',
            hkBtnButton,
            'Например E, Space, Ctrl+C. Нажатия идут с аппаратными скан-кодами — их видят и игры.'
          )
        : null,
      field(
        'Тип нажатия',
        seg(CLICK_TYPES, cfg.clickType, (s) => {
          setCfg('clickType', s);
          renderClicker();
        })
      ),
      cfg.clickType === 'hold'
        ? h(
            'div',
            {
              class: 'banner small',
            },
            icon('info'),
            'Кнопка нажимается при старте и отпускается при остановке (или когда выйдет время).'
          )
        : null
    ),
    D = {
      h: 0,
      m: 0,
      s: 0,
      ms: 0,
    },
    W = () => {
      let s = Math.max(1, Math.round(cfg.intervalMs));
      D.h = Math.floor(s / 3600000);
      s -= D.h * 3600000;
      D.m = Math.floor(s / 60000);
      s -= D.m * 60000;
      D.s = Math.floor(s / 1000);
      D.ms = s - D.s * 1000;
    };
  W();
  const ckNumElement = h('input', {
      class: 'input ck-num',
      type: 'number',
      min: 0.001,
      step: 0.1,
      style: {
        width: '96px',
      },
    }),
    z = {},
    P = () => {
      ckNumElement.value = +(1000 / cfg.intervalMs).toFixed(3);
    },
    n = () => {
      W();
      for (const s of Object.keys(z)) z[s].value = D[s];
    },
    S = () => {
      const s = ((D.h * 60 + D.m) * 60 + D.s) * 1000 + D.ms;
      setCfg('intervalMs', Math.max(1, s));
      P();
    },
    j = (s, M, I) => {
      const ckNumElement2 = h('input', {
        class: 'input ck-num',
        type: 'number',
        min: 0,
        max: I,
        value: D[s],
        style: {
          width: '72px',
        },
      });
      ckNumElement2.addEventListener('input', () => {
        D[s] = Math.max(0, Math.min(I, Number(ckNumElement2.value) || 0));
        S();
      });
      z[s] = ckNumElement2;
      return h(
        'span',
        {
          class: 'ck-unit',
        },
        ckNumElement2,
        h(
          'span',
          {
            class: 'muted small',
          },
          M
        )
      );
    };
  ckNumElement.addEventListener('input', () => {
    const s = Number(ckNumElement.value);
    if (!(s > 0)) return;
    setCfg('intervalMs', Math.max(1, 1000 / s));
    n();
  });
  P();
  const g = card(
      'gauge',
      'Скорость',
      field(
        'Интервал между кликами',
        h(
          'div',
          {
            class: 'row wrap',
          },
          j('h', 'ч', 999),
          j('m', 'мин', 59),
          j('s', 'с', 59),
          j('ms', 'мс', 999)
        )
      ),
      field(
        'или кликов в секунду',
        h(
          'div',
          {
            class: 'row wrap',
          },
          ckNumElement,
          ...CPS_PRESETS.map(([s, M]) =>
            h(
              'span',
              {
                class: ['chip', Math.round(cfg.intervalMs) === s && 'active'],
                onClick: () => {
                  setCfg('intervalMs', s);
                  n();
                  P();
                  renderClicker();
                },
              },
              M
            )
          )
        )
      ),
      row(
        'Случайный разброс интервала',
        numIn(cfg.jitterMs, (s) => setCfg('jitterMs', s), {
          min: 0,
          suffix: '± мс',
        }),
        'Клики не идут идеально ровно — меньше похоже на робота'
      ),
      row(
        'Удержание кнопки',
        numIn(cfg.holdMs, (s) => setCfg('holdMs', s), {
          min: 0,
          suffix: 'мс',
        }),
        'Сколько кнопка остаётся нажатой при каждом клике'
      ),
      row(
        'Разброс удержания',
        numIn(cfg.holdJitterMs, (s) => setCfg('holdJitterMs', s), {
          min: 0,
          suffix: '± мс',
        })
      ),
      cfg.intervalMs < 5
        ? h(
            'div',
            {
              class: 'banner warn small',
            },
            icon('alert-triangle'),
            'Больше 200 кликов в секунду многие программы не успевают обработать.'
          )
        : null
    ),
    m = h('div', {
      class: 'col',
    }),
    x = () => {
      const s = cfg.points || [],
        M = cfg.position === 'fixed' ? s.slice(0, 1) : s;
      clear(
        m,
        M.length
          ? M.map((I, u) =>
              h(
                'div',
                {
                  class: 'ck-point',
                },
                h(
                  'span',
                  {
                    class: 'act-num',
                  },
                  u + 1
                ),
                icon('crosshair', 15),
                numIn(
                  I.x,
                  (q) => {
                    I.x = q;
                    saveCfg();
                  },
                  {
                    width: '90px',
                    suffix: 'X',
                  }
                ),
                numIn(
                  I.y,
                  (q) => {
                    I.y = q;
                    saveCfg();
                  },
                  {
                    width: '90px',
                    suffix: 'Y',
                  }
                ),
                h('div', {
                  class: 'grow',
                }),
                btn('Указать', {
                  cls: 'sm',
                  icon: 'mouse-pointer-2',
                  onClick: async () => {
                    const q = await pickPoint();
                    q && ((s[u] = q), saveCfg(), x());
                  },
                }),
                cfg.position === 'points'
                  ? iconBtn('arrow-up', 'Выше', () => {
                      u > 0 && (([s[u - 1], s[u]] = [s[u], s[u - 1]]), saveCfg(), x());
                    })
                  : null,
                iconBtn(
                  'trash-2',
                  'Удалить',
                  () => {
                    s.splice(u, 1);
                    setCfg('points', s);
                    x();
                  },
                  'ghost danger'
                )
              )
            )
          : h(
              'div',
              {
                class: 'muted small',
              },
              'Точек нет — добавьте кликом по экрану.'
            ),
        cfg.position === 'points' || !M.length
          ? h(
              'div',
              {
                class: 'row',
              },
              btn(cfg.position === 'points' ? 'Добавить точку' : 'Указать точку', {
                cls: 'sm',
                icon: 'plus',
                onClick: async () => {
                  const I = await pickPoint();
                  I && ((cfg.points = [...(cfg.points || []), I]), saveCfg(), x());
                },
              }),
              cfg.position === 'points'
                ? h(
                    'span',
                    {
                      class: 'tiny muted',
                    },
                    'Клики идут по точкам по кругу'
                  )
                : null
            )
          : null
      );
    };
  x();
  const X = h(
      'div',
      {
        class: 'col',
      },
      ...[
        ['areaFrom', 'Первый угол'],
        ['areaTo', 'Противоположный угол'],
      ].map(([s, M]) =>
        h(
          'div',
          {
            class: 'ck-point',
          },
          icon('scan', 15),
          h(
            'span',
            {
              class: 'grow',
            },
            M,
            ': ',
            h('b', xyText(cfg[s]))
          ),
          btn('Указать', {
            cls: 'sm',
            icon: 'mouse-pointer-2',
            onClick: async () => {
              const I = await pickPoint();
              I && (setCfg(s, I), renderClicker());
            },
          })
        )
      ),
      cfg.areaFrom && cfg.areaTo
        ? h(
            'div',
            {
              class: 'tiny muted',
            },
            'Область ' +
              (Math.abs(cfg.areaTo.x - cfg.areaFrom.x) + 1) +
              ' × ' +
              (Math.abs(cfg.areaTo.y - cfg.areaFrom.y) + 1) +
              ' пикселей'
          )
        : null
    ),
    F = card(
      'crosshair',
      'Где кликать',
      field(
        'Место',
        seg(POSITIONS, cfg.position, (s) => {
          setCfg('position', s);
          renderClicker();
        })
      ),
      cfg.position === 'fixed' || cfg.position === 'points' ? m : null,
      cfg.position === 'area' ? X : null,
      cfg.position !== 'cursor'
        ? row(
            'Случайное смещение',
            numIn(cfg.positionJitter, (s) => setCfg('positionJitter', s), {
              min: 0,
              max: 500,
              suffix: '± px',
            })
          )
        : null,
      cfg.position !== 'cursor'
        ? row(
            'Возвращать курсор на место',
            toggle(cfg.returnCursor, (s) => setCfg('returnCursor', s)),
            'После клика по точке мышь вернётся туда, где была — можно работать дальше'
          )
        : null,
      cfg.position !== 'cursor'
        ? row(
            'Сворачивать окно при выборе точки',
            toggle(store.get('pickMinimize', true), (s) => store.set('pickMinimize', s))
          )
        : null,
      h(
        'div',
        {
          class: 'tiny muted',
        },
        'Координаты — в физических пикселях экрана (с учётом масштаба Windows).'
      )
    ),
    U = input({
      value: cfg.targetProcess || '',
      placeholder: 'любое окно',
      list: 'ck-procs',
      style: {
        width: '200px',
      },
      onInput: (s) => setCfg('targetProcess', s.trim() || null),
    }),
    ckProcsElement = h('datalist', {
      id: 'ck-procs',
    });
  U.addEventListener('focus', () => loadProcesses(ckProcsElement), {
    once: true,
  });
  const i = card(
    'repeat',
    'Повтор, запуск и остановка',
    field(
      'Сколько кликать',
      seg(REPEATS, cfg.repeat, (s) => {
        setCfg('repeat', s);
        renderClicker();
      })
    ),
    cfg.repeat === 'count'
      ? row(
          'Число кликов',
          numIn(cfg.count, (s) => setCfg('count', Math.round(s)), {
            min: 1,
            width: '110px',
          })
        )
      : null,
    cfg.repeat === 'time'
      ? row(
          'Длительность',
          h(
            'div',
            {
              class: 'row',
            },
            numIn(
              Math.floor(cfg.durationSec / 60),
              (s) => setCfg('durationSec', s * 60 + (cfg.durationSec % 60)),
              {
                min: 0,
                width: '76px',
                suffix: 'мин',
              }
            ),
            numIn(
              cfg.durationSec % 60,
              (s) => setCfg('durationSec', Math.floor(cfg.durationSec / 60) * 60 + s),
              {
                min: 0,
                max: 59,
                width: '70px',
                suffix: 'с',
              }
            )
          )
        )
      : null,
    field(
      'Горячая клавиша запуска',
      seg(ACTIVATIONS, cfg.activation, (s) => {
        setCfg('activation', s);
        renderClicker();
      })
    ),
    cfg.activation === 'hold'
      ? h(
          'div',
          {
            class: 'tiny muted',
          },
          'Для этого режима лучше одна клавиша без модификаторов (например F6) — иначе Ctrl будет зажат вместе с кликами.'
        )
      : null,
    row(
      'Задержка перед стартом',
      numIn(cfg.startDelaySec, (s) => setCfg('startDelaySec', s), {
        min: 0,
        step: 0.5,
        suffix: 'с',
      }),
      'Успеть переключиться в нужное окно'
    ),
    row(
      'Только в окне программы',
      h(
        'div',
        {
          class: 'row',
        },
        U,
        ckProcsElement,
        btn('', {
          icon: 'app-window',
          cls: 'icon',
          title: 'Выбрать из открытых окон',
          onClick: () =>
            chooseWindow((s) => {
              U.value = s;
              setCfg('targetProcess', s);
            }),
        })
      ),
      'Например: notepad или game.exe. В другом окне клики ставятся на паузу'
    ),
    row(
      'Аварийная остановка',
      toggle(cfg.failSafe, (s) => setCfg('failSafe', s)),
      'Увести курсор в левый верхний угол экрана — всё остановится'
    )
  );
  clear(
    pane,
    h(
      'div',
      {
        class: 'grid c2 ck-grid',
      },
      l,
      g,
      F,
      i
    )
  );
}
async function loadProcesses(o) {
  const l = await api.get('/sys/processes').catch(() => []);
  clear(
    o,
    [...new Set(l.map((D) => D.name))]
      .sort((left, right) => left.localeCompare(right))
      .map((D) =>
        h('option', {
          value: D,
        })
      )
  );
}
async function chooseWindow(o) {
  const l = (await api.get('/sys/processes').catch(() => [])).filter((W) => W.title),
    D = modal({
      title: 'Окно программы',
      icon: 'app-window',
      wide: true,
      body: l.length
        ? h(
            'div',
            {
              class: 'list ck-win-list',
            },
            l
              .sort((left, right) => left.name.localeCompare(right.name))
              .map((W) =>
                h(
                  'div',
                  {
                    class: 'item',
                    onClick: () => {
                      o(W.name);
                      D.close();
                    },
                  },
                  icon('app-window'),
                  h(
                    'div',
                    {
                      class: 'grow',
                      style: {
                        minWidth: 0,
                      },
                    },
                    h('b', W.name),
                    h(
                      'div',
                      {
                        class: 'meta ellipsis',
                      },
                      W.title
                    )
                  )
                )
              )
          )
        : h(
            'div',
            {
              class: 'muted',
            },
            'Открытых окон не найдено.'
          ),
      actions: [
        {
          label: 'Закрыть',
        },
      ],
    });
}
const macList = h('div', {
    class: 'col ck-mac-list',
  }),
  macEditor = h('div', {
    class: 'col ck-mac-editor',
  });
let stepsLimit = 300;
const sel = () => macros.find((o) => o.id === selId),
  macroMs = (o) =>
    (o.steps || []).reduce(
      (l, D) =>
        l +
        (D.type === 'delay'
          ? D.msMax > D.ms
            ? (D.ms + D.msMax) / 2
            : D.ms || 0
          : D.type === 'click'
            ? Math.max(D.ms || 0, 1) * (D.count || 1)
            : D.type === 'key'
              ? Math.max(D.ms || 0, 1)
              : D.type === 'text'
                ? (D.text || '').length * (D.ms || 0)
                : 0),
      0
    ) / (o.speed || 1);
let macTimer = null,
  macDirty = null;
function macroChanged(o) {
  macDirty = o;
  clearTimeout(macTimer);
  macTimer = setTimeout(flushMacro, 500);
}
async function flushMacro() {
  clearTimeout(macTimer);
  const o = macDirty;
  macDirty = null;
  if (!o) return;
  await api.put('/macros/' + o.id, o).catch(toastError);
  renderMacroList();
}
async function reloadMacros() {
  macros = await api.get('/macros').catch(() => macros);
}
function renderMacros() {
  if (!macros.some((o) => o.id === selId)) selId = macros[0]?.id || null;
  clear(
    pane,
    h(
      'div',
      {
        class: 'ck-mac',
      },
      macList,
      macEditor
    )
  );
  renderMacroList();
  renderEditor();
}
function renderMacroList() {
  if (tab !== 'macros') return;
  const o = state?.running === 'macro' ? state.macroId : null;
  clear(
    macList,
    h(
      'div',
      {
        class: 'row wrap',
      },
      btn('Записать', {
        icon: 'circle-dot',
        cls: 'primary sm',
        onClick: () => openRecordDialog(),
      }),
      btn('Новый', {
        icon: 'plus',
        cls: 'sm',
        onClick: () => guard(createMacro),
      }),
      iconBtn('clipboard-paste', 'Импорт из буфера обмена (JSON)', () => guard(importMacro))
    ),
    macros.length
      ? macros.map((l) =>
          h(
            'div',
            {
              class: ['ck-mac-item', l.id === selId && 'active'],
              onClick: async () => {
                await flushMacro();
                selId = l.id;
                store.set('macro', l.id);
                stepsLimit = 300;
                renderMacroList();
                renderEditor();
              },
            },
            h(
              'div',
              {
                class: 'grow',
                style: {
                  minWidth: 0,
                },
              },
              h(
                'div',
                {
                  class: 'ellipsis',
                },
                h('b', l.name)
              ),
              h(
                'div',
                {
                  class: 'tiny muted',
                },
                (l.steps || []).length +
                  ' шагов · ~' +
                  fmtMs(macroMs(l)) +
                  (l.repeat === 0 ? ' · ∞' : l.repeat > 1 ? ' · ×' + l.repeat : '')
              ),
              l.hotkey ? keycaps(l.hotkey) : null
            ),
            h(
              'button',
              {
                class: ['btn icon sm', o === l.id ? 'danger solid' : 'ghost'],
                title: o === l.id ? 'Остановить' : 'Воспроизвести',
                onClick: (event) => {
                  event.stopPropagation();
                  playMacro(l);
                },
              },
              icon(o === l.id ? 'square' : 'play')
            )
          )
        )
      : h(
          'div',
          {
            class: 'card empty small',
          },
          icon('list-video'),
          h('b', 'Макросов нет'),
          'Запишите действия или создайте макрос вручную'
        )
  );
}
async function playMacro(o) {
  await flushMacro();
  await guard(async () => {
    state =
      state?.running === 'macro' && state.macroId === o.id
        ? await api.post('/clicker/stop')
        : await api.post('/macros/' + o.id + '/play');
    renderStatus();
    renderMacroList();
  });
}
async function createMacro(o) {
  const l = {
    name: 'Новый макрос',
    repeat: 1,
    speed: 1,
    repeatDelayMs: 0,
    randomMs: 0,
    relative: false,
    hotkey: null,
    steps: [
      {
        type: 'click',
        button: 'left',
        count: 1,
        ms: 10,
      },
      {
        type: 'delay',
        ms: 500,
      },
    ],
    ...o,
    id: uid(),
  };
  await api.put('/macros/' + l.id, l);
  await reloadMacros();
  selId = l.id;
  store.set('macro', l.id);
  renderMacros();
}
async function importMacro() {
  const o = await window.omni.invoke('clipboard:read');
  let l;
  try {
    l = JSON.parse(o);
  } catch {
    throw new Error('В буфере обмена нет макроса (ожидается JSON)');
  }
  if (!Array.isArray(l?.steps)) throw new Error('Это не похоже на макрос: нет списка шагов');
  delete l.hotkey;
  await createMacro({
    ...l,
    name: l.name || 'Импорт',
  });
  toast('Макрос импортирован', l.name || '', 'success');
}
function renderEditor() {
  const o = sel();
  if (!o)
    return clear(
      macEditor,
      h(
        'div',
        {
          class: 'card empty',
        },
        icon('list-video'),
        h('b', 'Выберите или запишите макрос'),
        'Запись: кнопка «Записать» или горячая клавиша — все движения мыши, клики и клавиши с паузами между ними'
      )
    );
  const l = state?.running === 'macro' && state.macroId === o.id,
    D = () => macroChanged(o),
    W = input({
      value: o.name,
      cls: 'grow',
      onInput: (z) => {
        o.name = z;
        D();
      },
    }),
    hkBtnButton = h(
      'button',
      {
        class: 'hk-btn',
        type: 'button',
        title: 'Своя горячая клавиша макроса',
        onClick: () => editMacroHotkey(o),
      },
      keycaps(o.hotkey, {
        empty: 'без сочетания',
      })
    );
  clear(
    macEditor,
    h(
      'div',
      {
        class: 'card col',
      },
      h(
        'div',
        {
          class: 'row',
        },
        icon('list-video', 18),
        W,
        btn(l ? 'Стоп' : 'Воспроизвести', {
          icon: l ? 'square' : 'play',
          cls: l ? 'danger solid' : 'primary',
          onClick: () => playMacro(o),
        }),
        iconBtn('more-vertical', 'Ещё', (z) =>
          ctxMenu(z, [
            {
              label: 'Дублировать',
              icon: 'copy',
              onClick: () =>
                guard(() =>
                  createMacro({
                    ...structuredClone(o),
                    name: o.name + ' (копия)',
                    hotkey: null,
                  })
                ),
            },
            {
              label: 'Копировать как JSON',
              icon: 'clipboard-copy',
              onClick: async () => {
                await window.omni.invoke(
                  'clipboard:write',
                  JSON.stringify(
                    {
                      ...o,
                      id: undefined,
                      createdAt: undefined,
                      updatedAt: undefined,
                    },
                    null,
                    2
                  )
                );
                toast('Скопировано', 'Макрос можно вставить кнопкой «Импорт»', 'success', null, 2000);
              },
            },
            {
              label: 'Переименовать',
              icon: 'pencil',
              onClick: async () => {
                const P = await promptDialog('Название макроса', o.name);
                P && ((o.name = P), (W.value = P), D());
              },
            },
            '-',
            {
              label: 'Удалить',
              icon: 'trash-2',
              danger: true,
              onClick: async () => {
                if (
                  !(await confirmDialog('Удалить макрос «' + o.name + '»?', {
                    danger: true,
                    ok: 'Удалить',
                  }))
                )
                  return;
                await guard(async () => {
                  macDirty = null;
                  await api.del('/macros/' + o.id);
                  await reloadMacros();
                  selId = null;
                  renderMacros();
                });
              },
            },
          ])
        )
      ),
      h(
        'div',
        {
          class: 'ck-mac-opts',
        },
        field(
          'Повторов (0 — бесконечно)',
          numIn(
            o.repeat,
            (z) => {
              o.repeat = Math.round(z);
              D();
            },
            {
              min: 0,
              width: '90px',
            }
          )
        ),
        field(
          'Скорость',
          h(
            'div',
            {
              class: 'row',
            },
            select(
              [
                [0.25, '×0.25'],
                [0.5, '×0.5'],
                [0.75, '×0.75'],
                [1, '×1'],
                [1.5, '×1.5'],
                [2, '×2'],
                [3, '×3'],
                [5, '×5'],
                [10, '×10'],
              ],
              o.speed || 1,
              (z) => {
                o.speed = Number(z);
                D();
              }
            )
          )
        ),
        field(
          'Пауза между повторами',
          numIn(
            o.repeatDelayMs,
            (z) => {
              o.repeatDelayMs = z;
              D();
            },
            {
              min: 0,
              width: '90px',
              suffix: 'мс',
            }
          )
        ),
        field(
          'Разброс пауз',
          numIn(
            o.randomMs,
            (z) => {
              o.randomMs = z;
              D();
            },
            {
              min: 0,
              width: '90px',
              suffix: '± мс',
            }
          )
        ),
        field('Горячая клавиша', hkBtnButton)
      ),
      h(
        'label',
        {
          class: 'row small',
        },
        toggle(!!o.relative, (z) => {
          o.relative = z;
          D();
        }),
        'Координаты относительно курсора при запуске',
        h(
          'span',
          {
            class: 'muted',
          },
          '— макрос повторит те же движения от того места, где сейчас мышь'
        )
      )
    ),
    h(
      'div',
      {
        class: 'card col',
      },
      h(
        'div',
        {
          class: 'row',
        },
        h(
          'h3',
          {
            class: 'grow',
          },
          'Шаги (' + o.steps.length + ')',
          h(
            'span',
            {
              class: 'muted small',
            },
            ' · ~' + fmtMs(macroMs(o)) + ' на круг'
          )
        ),
        btn('Упростить движения', {
          cls: 'sm ghost',
          icon: 'wand-sparkles',
          title: 'Убрать промежуточные перемещения мыши — останутся только точки кликов',
          onClick: () => {
            const z = simplifyMoves(o);
            D();
            renderEditor();
            toast('Готово', z ? 'Убрано перемещений: ' + z : 'Убирать нечего', 'success', null, 2000);
          },
        }),
        btn('Добавить шаг', {
          cls: 'sm',
          icon: 'plus',
          onClick: (z) =>
            ctxMenu(
              z,
              Object.entries(STEP_TYPES).map(([P, [n, S]]) => ({
                label: n,
                icon: S,
                onClick: () => {
                  o.steps.push(defaultStep(P));
                  D();
                  renderEditor();
                },
              }))
            ),
        })
      ),
      stepsEl(o)
    )
  );
}
function stepsEl(o) {
  const l = () => macroChanged(o),
    steps = o.steps,
    W = () => {
      l();
      renderEditor();
    };
  if (!steps.length)
    return h(
      'div',
      {
        class: 'muted small',
      },
      'Шагов нет.'
    );
  return h(
    'div',
    {
      class: 'col ck-steps',
    },
    steps.slice(0, stepsLimit).map((J, z) => {
      const [, P] = STEP_TYPES[J.type] || STEP_TYPES.delay,
        n = select(
          Object.entries(STEP_TYPES).map(([S, [j]]) => [S, j]),
          J.type,
          (S) => {
            steps[z] = {
              ...defaultStep(S),
              x: J.x,
              y: J.y,
            };
            W();
          }
        );
      return h(
        'div',
        {
          class: ['ck-step', 't-' + J.type],
        },
        h(
          'span',
          {
            class: 'act-num',
          },
          z + 1
        ),
        icon(P),
        n,
        h(
          'div',
          {
            class: 'ck-params',
          },
          stepParams(J, l)
        ),
        iconBtn('arrow-up', 'Выше', () => {
          z > 0 && (([steps[z - 1], steps[z]] = [steps[z], steps[z - 1]]), W());
        }),
        iconBtn('arrow-down', 'Ниже', () => {
          z < steps.length - 1 && (([steps[z + 1], steps[z]] = [steps[z], steps[z + 1]]), W());
        }),
        iconBtn('copy', 'Дублировать', () => {
          steps.splice(z + 1, 0, structuredClone(J));
          W();
        }),
        iconBtn(
          'trash-2',
          'Удалить',
          () => {
            steps.splice(z, 1);
            W();
          },
          'ghost danger'
        )
      );
    }),
    steps.length > stepsLimit
      ? btn('Показать все (' + steps.length + ')', {
          cls: 'sm ghost',
          onClick: () => {
            stepsLimit = Infinity;
            renderEditor();
          },
        })
      : null
  );
}
function defaultStep(o) {
  return (
    {
      click: {
        type: o,
        button: 'left',
        count: 1,
        ms: 10,
      },
      move: {
        type: o,
        x: 0,
        y: 0,
      },
      down: {
        type: o,
        button: 'left',
      },
      up: {
        type: o,
        button: 'left',
      },
      wheel: {
        type: o,
        delta: -120,
        horizontal: false,
      },
      key: {
        type: o,
        key: 'Space',
        ms: 10,
      },
      keyDown: {
        type: o,
        key: 'LShift',
      },
      keyUp: {
        type: o,
        key: 'LShift',
      },
      text: {
        type: o,
        text: '',
        ms: 10,
      },
      delay: {
        type: o,
        ms: 500,
      },
    }[o] || {
      type: 'delay',
      ms: 500,
    }
  );
}
function xyEditor(o, l, D) {
  const W = numIn(
      o.x,
      (z) => {
        o.x = z;
        l();
      },
      {
        width: '78px',
        placeholder: D ? 'X' : undefined,
        allowEmpty: D,
      }
    ),
    J = numIn(
      o.y,
      (z) => {
        o.y = z;
        l();
      },
      {
        width: '78px',
        placeholder: D ? 'Y' : undefined,
        allowEmpty: D,
      }
    );
  return h(
    'span',
    {
      class: 'ck-xy',
      title: D ? 'Пусто — там, где сейчас курсор' : '',
    },
    h(
      'span',
      {
        class: 'muted tiny',
      },
      D ? 'в точке' : 'в'
    ),
    W,
    J,
    iconBtn('crosshair', 'Указать на экране', async () => {
      const z = await pickPoint();
      z && ((o.x = z.x), (o.y = z.y), (W.value = z.x), (J.value = z.y), l());
    })
  );
}
function keyButton(o, l) {
  const hkBtnButton = h(
    'button',
    {
      class: 'hk-btn ck-key',
      type: 'button',
      onClick: async () => {
        const W = await captureKey(o.key, 'Клавиша');
        W && ((o.key = W), clear(hkBtnButton, keycaps(W)), l());
      },
    },
    keycaps(o.key)
  );
  return hkBtnButton;
}
function stepParams(o, l) {
  const D = () =>
    select(BUTTONS, o.button || 'left', (W) => {
      o.button = W;
      l();
    });
  switch (o.type) {
    case 'delay':
      return [
        numIn(
          o.ms,
          (W) => {
            o.ms = W;
            l();
          },
          {
            min: 0,
            suffix: 'мс',
            width: '90px',
          }
        ),
        h(
          'span',
          {
            class: 'muted tiny',
          },
          'до'
        ),
        numIn(
          o.msMax,
          (W) => {
            o.msMax = W;
            l();
          },
          {
            min: 0,
            suffix: 'мс',
            width: '90px',
            placeholder: '—',
            allowEmpty: true,
          }
        ),
      ];
    case 'move':
      return [xyEditor(o, l, false)];
    case 'click':
      return [
        D(),
        select(
          [
            [1, 'одиночный'],
            [2, 'двойной'],
            [3, 'тройной'],
          ],
          o.count || 1,
          (W) => {
            o.count = Number(W);
            l();
          }
        ),
        xyEditor(o, l, true),
        numIn(
          o.ms,
          (W) => {
            o.ms = W;
            l();
          },
          {
            min: 0,
            suffix: 'мс удерж.',
            width: '70px',
          }
        ),
      ];
    case 'down':
    case 'up':
      return [D(), xyEditor(o, l, true)];
    case 'wheel':
      return [
        numIn(
          o.delta / 120,
          (W) => {
            o.delta = Math.round(W * 120);
            l();
          },
          {
            step: 1,
            width: '70px',
            suffix: 'щелч.',
          }
        ),
        select(
          [
            [false, 'вертикально (+ вверх)'],
            [true, 'горизонтально (+ вправо)'],
          ],
          !!o.horizontal,
          (W) => {
            o.horizontal = W === 'true';
            l();
          }
        ),
        xyEditor(o, l, true),
      ];
    case 'key':
      return [
        keyButton(o, l),
        numIn(
          o.ms,
          (W) => {
            o.ms = W;
            l();
          },
          {
            min: 0,
            suffix: 'мс удерж.',
            width: '70px',
          }
        ),
      ];
    case 'keyDown':
    case 'keyUp':
      return [keyButton(o, l)];
    case 'text':
      return [
        input({
          value: o.text || '',
          cls: 'grow',
          placeholder: 'Текст (любой язык, не зависит от раскладки)',
          onInput: (W) => {
            o.text = W;
            l();
          },
        }),
        numIn(
          o.ms,
          (W) => {
            o.ms = W;
            l();
          },
          {
            min: 0,
            suffix: 'мс/символ',
            width: '64px',
          }
        ),
      ];
  }
  return [];
}
function simplifyMoves(o) {
  const l = [];
  let D = 0;
  const steps = o.steps;
  for (let J = 0; J < steps.length; J++) {
    const z = steps[J];
    if (z.type === 'move') {
      let P = J + 1;
      while (P < steps.length && steps[P].type === 'delay') P++;
      const n = steps[P],
        S =
          n &&
          n.type !== 'move' &&
          !(n.x != null && n.y != null) &&
          ['click', 'down', 'up', 'wheel'].includes(n.type);
      if (!S) {
        D++;
        continue;
      }
    }
    if (z.type === 'delay' && l.at(-1)?.type === 'delay' && !z.msMax && !l.at(-1).msMax) {
      l.at(-1).ms += z.ms;
      continue;
    }
    l.push(z);
  }
  o.steps = l;
  return D;
}
async function editMacroHotkey(o) {
  const l = await recordHotkey({
    title: 'Сочетание макроса «' + o.name + '»',
    current: o.hotkey || '',
    used: usedHotkeys('macro:' + o.id),
  });
  if (l === null) return;
  o.hotkey = l || null;
  if (l) await dropDuplicates(l, 'macro:' + o.id);
  macroChanged(o);
  await flushMacro();
  renderEditor();
}
function openRecordDialog() {
  const l = {
    moves: true,
    moveIntervalMs: 15,
    clicks: true,
    keys: true,
    wheel: true,
    ...(settings.get().clicker?.record || {}),
  };
  let D = store.get('recCountdown', 3),
    W = store.get('recMinimize', true);
  const record = settings.get().clicker?.hotkeys?.record;
  modal({
    title: 'Запись макроса',
    icon: 'circle-dot',
    body: h(
      'div',
      {
        class: 'col',
      },
      row(
        'Движения мыши',
        toggle(l.moves, (z) => (l.moves = z))
      ),
      row(
        'Точность движений',
        numIn(l.moveIntervalMs, (z) => (l.moveIntervalMs = Math.round(z)), {
          min: 1,
          max: 500,
          suffix: 'мс',
        }),
        'Не чаще одной точки за столько миллисекунд. Больше — короче макрос'
      ),
      row(
        'Клики мыши',
        toggle(l.clicks, (z) => (l.clicks = z))
      ),
      row(
        'Колесо мыши',
        toggle(l.wheel, (z) => (l.wheel = z))
      ),
      row(
        'Клавиатура',
        toggle(l.keys, (z) => (l.keys = z))
      ),
      row(
        'Отсчёт перед стартом',
        seg(
          [
            [0, 'Сразу'],
            [3, '3 с'],
            [5, '5 с'],
          ],
          D,
          (z) => (D = z)
        )
      ),
      row(
        'Свернуть это окно на время записи',
        toggle(W, (z) => (W = z))
      ),
      h(
        'div',
        {
          class: 'banner small',
        },
        icon('info'),
        record
          ? h(
              'span',
              'Закончить запись: ',
              keycaps(record),
              ' — само сочетание в макрос не попадёт. Или кнопка «Остановить запись» здесь / в трее.'
            )
          : 'Закончить запись — кнопкой «Остановить запись» здесь или в меню трея.'
      )
    ),
    actions: [
      {
        label: 'Отмена',
      },
      {
        label: 'Начать запись',
        primary: true,
        icon: 'circle-dot',
        onClick: () => {
          startRecording(l, D, W);
        },
      },
    ],
  });
}
async function startRecording(l, D, W) {
  store.set('recCountdown', D);
  store.set('recMinimize', W);
  await settings
    .patch({
      clicker: {
        record: l,
      },
    })
    .catch(() => {});
  for (let J = D; J > 0; J--) {
    toast('Запись через ' + J + '…', '', 'info', null, 950);
    await new Promise((z) => setTimeout(z, 1000));
  }
  if (W) await window.omni.invoke('window:minimize');
  await guard(async () => {
    state = await api.post('/macros/record/start', l);
    renderStatus();
  });
}
async function stopRecording() {
  const o = await api.post('/macros/record/stop', {
    dropLastClick: true,
  });
  if (o.macro) await showRecorded(o.macro.id);
  else toast('Запись пустая', 'Ничего не сохранено', 'warning');
}
async function showRecorded(o) {
  await reloadMacros();
  selId = o;
  store.set('macro', o);
  stepsLimit = 300;
  tab = 'macros';
  tabsEl.set('macros');
  renderMacros();
}
api.on('clicker.recorded', async (o) => {
  await showRecorded(o.id);
  window.omni.invoke('window:restore');
  toast('Макрос записан', o.name + ': шагов ' + o.steps, 'success');
});
function usedHotkeys(o) {
  const l = settings.get(),
    D = {};
  for (const [W, J] of Object.entries(l.hotkeys || {})) if (J) D[J] = GLOBAL_HOTKEY_NAMES[W] || W;
  for (const [z, P] of CLICKER_HOTKEYS)
    if ('clicker.' + z !== o && l.clicker?.hotkeys?.[z]) D[l.clicker.hotkeys[z]] = P;
  for (const n of macros) if ('macro:' + n.id !== o && n.hotkey) D[n.hotkey] = 'Макрос «' + n.name + '»';
  return D;
}
async function dropDuplicates(o, l) {
  const D = (z) => z && hotkeyText(hotkeyTokens(z)) === o,
    W = settings.get(),
    J = {};
  for (const [z, P] of Object.entries(W.hotkeys || {})) if (D(P)) (J.hotkeys ||= {})[z] = '';
  for (const [n] of CLICKER_HOTKEYS)
    if ('clicker.' + n !== l && D(W.clicker?.hotkeys?.[n])) ((J.clicker ||= {}).hotkeys ||= {})[n] = '';
  if (Object.keys(J).length) await settings.patch(J);
  for (const S of macros)
    'macro:' + S.id !== l &&
      D(S.hotkey) &&
      ((S.hotkey = null), await api.put('/macros/' + S.id, S).catch(() => {}));
}
async function renderHotkeys() {
  const o = await api.get('/hotkeys').catch(() => ({
      active: false,
      conflicts: [],
    })),
    l = new Set(o.conflicts.flat()),
    D = settings.get().clicker?.hotkeys || {},
    W = async (P, n) => {
      const S = await recordHotkey({
        title: 'Сочетание: ' + n,
        current: D[P] || '',
        used: usedHotkeys('clicker.' + P),
      });
      if (S === null) return;
      if (S) await dropDuplicates(S, 'clicker.' + P);
      await guard(() =>
        settings.patch({
          clicker: {
            hotkeys: {
              [P]: S,
            },
          },
        })
      );
      renderHotkeys();
      renderStatus();
    },
    J = (P, n, S, j, g, m) =>
      h(
        'div',
        {
          class: ['hk-row', l.has(P) && 'conflict'],
        },
        icon(S, 16),
        h(
          'span',
          {
            class: 'grow',
          },
          n
        ),
        h(
          'button',
          {
            class: 'hk-btn',
            type: 'button',
            onClick: g,
          },
          keycaps(j)
        ),
        j
          ? iconBtn('x', 'Удалить сочетание', m)
          : h('span', {
              class: 'hk-gap',
            })
      ),
    z = macros.filter((P) => P.hotkey);
  clear(
    pane,
    h(
      'div',
      {
        class: 'grid c2 ck-grid',
      },
      card(
        'keyboard',
        'Автокликер и запись',
        h(
          'div',
          {
            class: ['banner small', !o.active && 'warn'],
          },
          icon(o.active ? 'keyboard' : 'alert-triangle'),
          o.active
            ? 'Сочетания работают во всех программах, в том числе в играх; левый и правый Ctrl / Alt / Shift различаются.'
            : 'Перехват клавиатуры не запущен — сочетания автокликера не работают. Перезапустите OmniDesk.'
        ),
        CLICKER_HOTKEYS.map(([P, n, S]) =>
          J(
            'clicker.' + P,
            n,
            S,
            D[P] || '',
            () => W(P, n),
            () =>
              guard(async () => {
                await settings.patch({
                  clicker: {
                    hotkeys: {
                      [P]: '',
                    },
                  },
                });
                renderHotkeys();
                renderStatus();
              })
          )
        ),
        o.conflicts.length
          ? h(
              'div',
              {
                class: 'small',
                style: {
                  color: 'var(--danger)',
                },
              },
              'Одно сочетание назначено на несколько действий — сработает первое.'
            )
          : null,
        h(
          'div',
          {
            class: 'tiny muted',
          },
          'Кликер запускается, когда вы отпустите Ctrl/Alt/Shift — клики не превратятся в Ctrl+клик.'
        )
      ),
      card(
        'list-video',
        'Макросы',
        z.length
          ? z.map((P) =>
              J(
                'macro:' + P.id,
                P.name,
                'play',
                P.hotkey,
                () => editMacroHotkey(P).then(renderHotkeys),
                () =>
                  guard(async () => {
                    P.hotkey = null;
                    await api.put('/macros/' + P.id, P);
                    renderHotkeys();
                  })
              )
            )
          : h(
              'div',
              {
                class: 'muted small',
              },
              'Ни у одного макроса нет своего сочетания. Задайте его в редакторе макроса — нажатие запустит макрос, повторное остановит.'
            ),
        macros.filter((P) => !P.hotkey).length
          ? h(
              'div',
              {
                class: 'row wrap',
              },
              h(
                'span',
                {
                  class: 'small muted',
                },
                'Назначить:'
              ),
              macros
                .filter((P) => !P.hotkey)
                .slice(0, 12)
                .map((P) =>
                  h(
                    'span',
                    {
                      class: 'chip',
                      onClick: () => editMacroHotkey(P).then(renderHotkeys),
                    },
                    P.name
                  )
                )
            )
          : null
      )
    )
  );
}
window.addEventListener('beforeunload', () => {
  if (cfgTimer) flushCfg();
  if (macDirty) flushMacro();
});
renderStatus();
renderPane();
