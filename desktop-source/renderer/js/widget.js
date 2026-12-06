import { initApi, api, settings } from './api.js';
import { initStreamer } from './streamer.js';
import { h, clear, icon, btn, duration, bytes, pct, progress, debounce } from './ui.js';
import { clockFace, applyLook } from './clock-face.js';
import { npCard, onMedia, fmtTime, volIconName } from './media.js';
import { initTheme } from './theme.js';
const searchParams = new URLSearchParams(location.search),
  type = searchParams.get('type'),
  opts = JSON.parse(searchParams.get('opts') || '{}'),
  wg = document.getElementById('wg');
await initApi();
await settings.load().catch(() => {});
initStreamer({
  badge: !['osd', 'ring'].includes(type),
});
initTheme('widget');
const TITLES = {
    clock: 'Часы',
    timer: 'Таймер',
    timers: 'Таймеры',
    stopwatch: 'Секундомер',
    player: 'Сейчас играет',
    stats: 'Монитор ПК',
    awake: 'Не спать',
    calendar: 'События',
    note: 'Стикер',
    ring: 'Сигнал',
    osd: '',
  },
  body = h('div', {
    class: 'wg-body',
  });
wg.classList.add(type);
wg.append(
  h(
    'div',
    {
      class: 'wg-head',
    },
    TITLES[type] || type
  ),
  body
);
const DESK = type !== 'ring' && type !== 'osd';
if (DESK)
  wg.addEventListener('contextmenu', (event) => {
    event.preventDefault();
    window.omni.invoke('widget:menu');
  });
let st = JSON.parse(searchParams.get('st') || '{}');
const tb = h('div', {
    class: 'wtb',
  }),
  tbBtn = (o, l, D, W = '') =>
    h(
      'button',
      {
        class: W,
        title: l,
        onClick: (event) => {
          event.stopPropagation();
          D();
        },
      },
      icon(o)
    );
function applyState() {
  document.body.classList.toggle('locked', !!st.locked);
  document.body.classList.toggle('no-bar', st.bar === false);
  clear(
    tb,
    tbBtn(
      st.locked ? 'pin' : 'pin-off',
      st.locked ? 'Закреплён на месте — открепить' : 'Закрепить на месте',
      () =>
        window.omni.invoke('widget:self', {
          locked: !st.locked,
        }),
      st.locked ? 'on' : ''
    ),
    tbBtn('layers', 'Слой: под ярлыками, над ними или поверх окон', () =>
      window.omni.invoke('widget:layerMenu')
    ),
    tbBtn('settings-2', 'Настройки виджета', () => window.omni.invoke('widget:menu')),
    tbBtn(
      'eye-off',
      'Спрятать эту панель (вернуть — правой кнопкой по виджету или в его настройках в OmniSliv)',
      () =>
        window.omni.invoke('widget:self', {
          bar: false,
        })
    ),
    tbBtn('x', 'Убрать виджет', () => window.omni.invoke('window:close'), 'danger')
  );
}
DESK &&
  (wg.append(tb),
  applyState(),
  window.omni.on('widget:state', (o) => {
    st = o || {};
    applyState();
  }),
  document.addEventListener('mousedown', (event) => {
    if (st.layer !== 'below' || st.locked || event.button !== 0) return;
    if (
      event.target.closest(
        'button, input, textarea, select, a, [contenteditable], .np-bar, .np-app, .np-vol, .wtb'
      )
    )
      return;
    window.omni.invoke('widget:dragStart');
  }));
const BARE = ['clock', 'timer', 'stopwatch', 'player', 'osd'].includes(type);
if (BARE) {
  document.body.classList.add('bare');
  wg.classList.add('bare');
  let last = '';
  new ResizeObserver(() => {
    const o = wg.getBoundingClientRect(),
      l = Math.ceil(o.width) + 'x' + Math.ceil(o.height);
    if (l === last || !o.width) return;
    last = l;
    window.omni.invoke('widget:fit', {
      w: Math.ceil(o.width) + 16,
      h: Math.ceil(o.height) + 16,
    });
  }).observe(wg);
}
const optsHandlers = [];
window.omni.on('widget:opts', (o) => {
  for (const l of Object.keys(opts)) delete opts[l];
  Object.assign(opts, o);
  optsHandlers.forEach((D) => D());
});
const onOpts = (o) => optsHandlers.push(o),
  imgSizes = new Map(),
  imageSize = (o) =>
    imgSizes.get(o) ||
    new Promise((l) => {
      const image = new Image();
      image.onload = () => {
        const W = {
          w: image.naturalWidth,
          h: image.naturalHeight,
        };
        imgSizes.set(o, W);
        l(W);
      };
      image.onerror = () => l(null);
      image.src = o;
    });
window.omni.on('widget:backdrop', async (o) => {
  const documentElement = document.documentElement;
  if (!o) {
    for (const U of ['background', 'background-size', 'background-position', 'background-repeat'])
      documentElement.style.removeProperty(U);
    return;
  }
  const { win: win, monitors: monitors, position: position, color: color } = o,
    P = win.x + win.width / 2,
    n = win.y + win.height / 2,
    S =
      monitors.find((f) => P >= f.x && P < f.x + f.width && n >= f.y && n < f.y + f.height) ||
      monitors[0];
  documentElement.style.setProperty('background-color', color, 'important');
  if (!S?.src) return documentElement.style.setProperty('background-image', 'none', 'important');
  const j = await imageSize(S.src);
  if (!j) return;
  let g = S;
  if (position === 'span') {
    const f = Math.min(...monitors.map((s) => s.x)),
      i = Math.min(...monitors.map((s) => s.y));
    g = {
      x: f,
      y: i,
      width: Math.max(...monitors.map((s) => s.x + s.width)) - f,
      height: Math.max(...monitors.map((s) => s.y + s.height)) - i,
    };
  }
  let m = j.w,
    x = j.h;
  if (position === 'fill' || position === 'span' || position === 'fit') {
    const s = (position === 'fit' ? Math.min : Math.max)(g.width / j.w, g.height / j.h);
    m = j.w * s;
    x = j.h * s;
  } else position === 'stretch' && ((m = g.width), (x = g.height));
  const X = position === 'tile' ? g.x : g.x + (g.width - m) / 2,
    F = position === 'tile' ? g.y : g.y + (g.height - x) / 2;
  documentElement.style.setProperty('background-image', 'url("' + S.src + '")', 'important');
  documentElement.style.setProperty('background-size', m + 'px ' + x + 'px', 'important');
  documentElement.style.setProperty(
    'background-position',
    X - win.x + 'px ' + (F - win.y) + 'px',
    'important'
  );
  documentElement.style.setProperty(
    'background-repeat',
    position === 'tile' ? 'repeat' : 'no-repeat',
    'important'
  );
});
const widgets = {
  clock() {
    const o = h('div'),
      l = h(
        'div',
        {
          class: 'wlook',
        },
        o
      );
    clear(body, l);
    let D = null;
    const W = () => {
      applyLook(l, opts.look);
      if (D) D.set(opts);
      else D = clockFace(o, opts);
    };
    W();
    onOpts(W);
    const J = () => {
      D.tick();
      if (D.analog && opts.seconds !== false) requestAnimationFrame(J);
      else setTimeout(J, 1000 - (Date.now() % 1000) + 5);
    };
    J();
  },
  async timer() {
    let timersData = await api.get('/timers');
    const wtRingElement = h(
        'div',
        {
          class: 'wt-ring',
        },
        icon('timer')
      ),
      wtLabelElement = h('div', {
        class: 'wt-label',
      }),
      wtTimeElement = h('div', {
        class: 'wt-time',
      }),
      wtSubElement = h('div', {
        class: 'wt-sub',
      }),
      wtCtlElement = h('div', {
        class: 'wt-ctl',
      }),
      element = h(
        'div',
        {
          class: 'wlook wt',
        },
        wtRingElement,
        h(
          'div',
          {
            class: 'wt-main',
          },
          wtLabelElement,
          wtTimeElement,
          wtSubElement,
          wtCtlElement
        )
      );
    clear(body, element);
    const n = () =>
        timersData.find((X) => X.id === opts.id) ||
        (opts.id ? null : timersData.find((X) => X.state === 'running') || timersData[0]),
      S = (X) =>
        X.state === 'running'
          ? X.endsAt - Date.now()
          : X.state === 'idle'
            ? X.durationMs
            : (X.remainingMs ?? 0),
      j = (X) => {
        const F = n();
        if (F) api.post('/timers/' + F.id + '/' + X);
      },
      g = (X, F, U, f) =>
        h(
          'button',
          {
            class: f ? 'pri' : '',
            title: F,
            onClick: U,
          },
          icon(X)
        );
    function m() {
      applyLook(element, opts.look);
      element.classList.toggle('compact', !!opts.compact);
      element.classList.toggle('hide-ctl', !!opts.hideControls);
      const X = n();
      if (!X) {
        wtLabelElement.textContent = 'Таймер удалён';
        wtTimeElement.textContent = '--:--';
        wtSubElement.textContent = 'Выберите другой в настройках виджета';
        clear(wtCtlElement);
        return;
      }
      wtLabelElement.textContent = X.label;
      clear(
        wtCtlElement,
        X.state === 'running'
          ? g('pause', 'Пауза', () => j('pause'))
          : g('play', 'Старт', () => j('start'), true),
        g('plus', '+1 минута', () => j('add1m')),
        g('rotate-ccw', 'Сброс', () => j('reset'))
      );
      x();
    }
    function x() {
      const X = n();
      if (!X) return;
      const F = Math.max(0, S(X)),
        U = X.state === 'done' || (X.state === 'running' && F <= 0);
      wtTimeElement.textContent = duration(F);
      wtTimeElement.classList.toggle('done', U);
      wtRingElement.style.setProperty(
        '--p',
        X.durationMs ? Math.round((1 - F / X.durationMs) * 100) : 0
      );
      wtSubElement.textContent = U
        ? 'Время вышло'
        : X.state === 'running'
          ? 'закончится в ' +
            new Date(X.endsAt).toLocaleTimeString('ru-RU', {
              hour: '2-digit',
              minute: '2-digit',
            })
          : X.state === 'paused'
            ? 'на паузе'
            : 'на ' + duration(X.durationMs);
    }
    api.on('timers.changed', (X) => {
      timersData = X;
      m();
    });
    onOpts(m);
    m();
    setInterval(x, 250);
  },
  async stopwatch() {
    let stopwatchesData = await api.get('/stopwatches'),
      l = stopwatchesData.now - Date.now();
    if (!stopwatchesData.items.length) {
      const X = Math.random().toString(36).slice(2, 12);
      await api.put('/stopwatches/' + X, {
        id: X,
        label: 'Секундомер',
        triggers: [],
      });
      stopwatchesData = await api.get('/stopwatches');
    }
    const wtLabelElement = h('div', {
        class: 'wt-label',
      }),
      wtTimeElement = h('div', {
        class: 'wt-time',
      }),
      wtSubElement = h('div', {
        class: 'wt-sub',
      }),
      wtCtlElement = h('div', {
        class: 'wt-ctl',
      }),
      wtRingElement = h(
        'div',
        {
          class: 'wt-ring',
        },
        icon('watch')
      ),
      element = h(
        'div',
        {
          class: 'wlook wt',
        },
        wtRingElement,
        h(
          'div',
          {
            class: 'wt-main',
          },
          wtLabelElement,
          wtTimeElement,
          wtSubElement,
          wtCtlElement
        )
      );
    clear(body, element);
    const S = () => stopwatchesData.items.find((F) => F.id === opts.id) || stopwatchesData.items[0],
      j = (F) => F.accumulatedMs + (F.running && F.startedAt ? Date.now() + l - F.startedAt : 0),
      g = (F, U, f, i) =>
        h(
          'button',
          {
            class: i ? 'pri' : '',
            title: U,
            onClick: f,
          },
          icon(F)
        );
    function m() {
      applyLook(element, opts.look);
      element.classList.toggle('compact', !!opts.compact);
      element.classList.toggle('hide-ctl', !!opts.hideControls);
      const F = S();
      if (!F) return;
      wtLabelElement.textContent = F.label;
      clear(
        wtCtlElement,
        F.running
          ? g('pause', 'Стоп', () => api.post('/stopwatches/' + F.id + '/stop'))
          : g('play', 'Старт', () => api.post('/stopwatches/' + F.id + '/start'), true),
        g('flag', 'Круг', () => api.post('/stopwatches/' + F.id + '/lap')),
        g('rotate-ccw', 'Сброс', () => api.post('/stopwatches/' + F.id + '/reset'))
      );
      wtSubElement.textContent = F.laps.length
        ? 'кругов: ' +
          F.laps.length +
          ' · последний ' +
          duration(F.laps.at(-1) - (F.laps.at(-2) || 0), true)
        : F.running
          ? 'идёт'
          : 'остановлен';
    }
    api.on('stopwatches.changed', (F) => {
      stopwatchesData = F;
      l = F.now - Date.now();
      m();
    });
    onOpts(m);
    m();
    const x = () => {
      const F = S();
      if (F) {
        const U = duration(j(F), opts.hundredths !== false);
        if (wtTimeElement.textContent !== U) wtTimeElement.textContent = U;
        wtRingElement.style.setProperty('--p', ((j(F) % 60000) / 600).toFixed(1));
      }
      requestAnimationFrame(x);
    };
    x();
  },
  async timers() {
    let timersData = await api.get('/timers');
    const l = () => {
      const D = timersData.filter((W) => W.state !== 'done' || Date.now() - (W.endsAt || 0) < 0);
      clear(
        body,
        D.length
          ? D.slice(0, 6).map((W) =>
              h(
                'div',
                {
                  class: 'row',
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
                      class: 'small ellipsis dim',
                    },
                    W.label
                  ),
                  h(
                    'div',
                    {
                      class: 'mid mono',
                      dataset: {
                        ends: W.state === 'running' ? W.endsAt : '',
                      },
                    },
                    duration(
                      W.state === 'running'
                        ? W.endsAt - Date.now()
                        : W.state === 'idle'
                          ? W.durationMs
                          : W.remainingMs
                    )
                  )
                ),
                W.state === 'running'
                  ? btn('', {
                      icon: 'pause',
                      cls: 'sm icon',
                      onClick: () => api.post('/timers/' + W.id + '/pause'),
                    })
                  : btn('', {
                      icon: 'play',
                      cls: 'sm icon primary',
                      onClick: () => api.post('/timers/' + W.id + '/start'),
                    }),
                btn('', {
                  icon: 'x',
                  cls: 'sm icon ghost',
                  onClick: () => api.del('/timers/' + W.id),
                })
              )
            )
          : h(
              'div',
              {
                class: 'muted small',
              },
              'Нет таймеров'
            ),
        h(
          'div',
          {
            class: 'row',
            style: {
              marginTop: 'auto',
            },
          },
          ['5m', '10m', '25m'].map((W) =>
            btn(W.replace('m', ' мин'), {
              cls: 'sm',
              onClick: () =>
                api.post('/timers/quick', {
                  spec: W,
                }),
            })
          )
        )
      );
    };
    api.on('timers.changed', (D) => {
      timersData = D;
      l();
    });
    l();
    setInterval(
      () =>
        body
          .querySelectorAll('[data-ends]')
          .forEach(
            (D) => D.dataset.ends && (D.textContent = duration(Math.max(0, D.dataset.ends - Date.now())))
          ),
      500
    );
  },
  player() {
    const o = npCard(body, opts, {
      interactive: true,
    });
    onMedia((l) => o.update(l));
    onOpts(() => o.setOpts(opts));
  },
  osd() {
    document.body.style.display = 'block';
    wg.style.display = 'block';
    const element = h('div', {
      class: 'osd',
    });
    clear(body, element);
    const l = () => {
      const D = opts.data || {},
        W =
          D.thumb && D.id
            ? api.url('/media/thumb?id=' + encodeURIComponent(D.id) + '&v=' + D.thumb)
            : null,
        volume = D.volume,
        z = D.action === 'volume' && volume,
        P = z
          ? volIconName(volume)
          : {
              toggle: D.playing ? 'play' : 'pause',
              show: D.playing ? 'play' : 'pause',
              next: 'skip-forward',
              prev: 'skip-back',
              stop: 'square',
              cycle: 'repeat',
              track: 'music',
            }[D.action] || 'music',
        n = D.empty
          ? 'Нечем управлять'
          : D.action === 'cycle'
            ? 'Управление: ' + D.app
            : z
              ? volume.scope === 'master'
                ? 'Общая громкость Windows'
                : (D.app || '') + ' · громкость'
              : D.app || '';
      clear(
        element,
        h(
          'div',
          {
            class: 'osd-cover',
          },
          W
            ? h('img', {
                src: W,
                alt: '',
              })
            : icon('music')
        ),
        h(
          'div',
          {
            class: 'osd-main',
          },
          h(
            'div',
            {
              class: 'osd-app',
            },
            icon(P),
            h('span', n)
          ),
          h(
            'div',
            {
              class: 'osd-title',
            },
            D.empty ? 'Ничего не играет' : D.title || 'Без названия'
          ),
          D.artist
            ? h(
                'div',
                {
                  class: 'osd-artist',
                },
                D.artist
              )
            : null,
          z
            ? h(
                'div',
                {
                  class: ['osd-prog osd-vol', volume.muted && 'muted'],
                },
                h(
                  'div',
                  {
                    class: 'osd-track',
                  },
                  h('i', {
                    style: {
                      width: volume.volume + '%',
                    },
                  })
                ),
                h(
                  'span',
                  volume.scope === 'none'
                    ? 'нет звука'
                    : volume.muted
                      ? 'без звука'
                      : volume.volume + '%'
                )
              )
            : D.duration > 0
              ? h(
                  'div',
                  {
                    class: 'osd-prog',
                  },
                  h(
                    'div',
                    {
                      class: 'osd-track',
                    },
                    h('i', {
                      style: {
                        width: Math.min(100, (D.position / D.duration) * 100) + '%',
                      },
                    })
                  ),
                  h('span', fmtTime(D.position) + ' / ' + fmtTime(D.duration))
                )
              : null
        )
      );
      element.classList.remove('in');
      void element.offsetWidth;
      element.classList.add('in');
    };
    l();
    onOpts(l);
  },
  stats() {
    const o = (l) => {
      if (!l) return;
      const D = l.gpu?.[0],
        W = l.net.reduce((z, P) => [z[0] + P.rxBps, z[1] + P.txBps], [0, 0]),
        J = (z, P, n) =>
          h(
            'div',
            {
              class: 'mini-bar',
            },
            h(
              'span',
              {
                class: 'dim',
              },
              z
            ),
            progress(P),
            h(
              'b',
              {
                class: 'small',
                style: {
                  textAlign: 'right',
                },
              },
              n
            )
          );
      clear(
        body,
        J('CPU', l.cpu.total, pct(l.cpu.total)),
        J('RAM', l.mem.load, pct(l.mem.load)),
        D ? J('GPU', D.util, pct(D.util)) : null,
        D ? J('VRAM', (D.dedicatedUsed / D.dedicatedTotal) * 100, bytes(D.dedicatedUsed, 0)) : null,
        h(
          'div',
          {
            class: 'tiny muted',
          },
          'Сеть ↓' + bytes(W[0]) + '/с ↑' + bytes(W[1]) + '/с'
        )
      );
    };
    api.on('sys.stats', o);
    api.get('/sys/stats').then(o);
  },
  async awake() {
    let awakeData = await api.get('/awake');
    const l = () =>
      clear(
        body,
        h(
          'button',
          {
            class: ['btn lg', awakeData.enabled && 'primary'],
            style: {
              width: '100%',
            },
            onClick: async () => {
              awakeData = await api.post('/awake/toggle');
              l();
            },
          },
          icon('coffee'),
          awakeData.enabled ? 'Не спать: ВКЛ' : 'Не спать: выкл'
        ),
        awakeData.until
          ? h(
              'div',
              {
                class: 'tiny muted',
              },
              'до ' +
                new Date(awakeData.until).toLocaleTimeString('ru-RU', {
                  hour: '2-digit',
                  minute: '2-digit',
                })
            )
          : null
      );
    api.on('awake.changed', (D) => {
      awakeData = D;
      l();
    });
    l();
  },
  async calendar() {
    const o = async () => {
      const l = await api.store.list('events').catch(() => []),
        date = new Date(),
        date2 = new Date(date.getFullYear(), date.getMonth(), date.getDate()),
        J = l
          .map((z) => ({
            ...z,
            d: new Date(z.start),
          }))
          .filter((z) => z.d >= date2 || (z.repeat && z.repeat !== 'none'))
          .sort((left, right) => left.d - right.d)
          .slice(0, 8);
      clear(
        body,
        J.length
          ? J.map((z) =>
              h(
                'div',
                {
                  class: 'row small',
                },
                h('span', {
                  class: 'color-dot',
                  style: {
                    background: z.color || 'var(--accent)',
                  },
                }),
                h(
                  'span',
                  {
                    class: 'grow ellipsis',
                  },
                  z.title
                ),
                h(
                  'span',
                  {
                    class: 'muted nowrap',
                  },
                  z.d.toLocaleDateString('ru-RU', {
                    day: 'numeric',
                    month: 'short',
                  }) +
                    (z.allDay
                      ? ''
                      : ' ' +
                        z.d.toLocaleTimeString('ru-RU', {
                          hour: '2-digit',
                          minute: '2-digit',
                        }))
                )
              )
            )
          : h(
              'div',
              {
                class: 'muted small',
              },
              'Событий нет'
            )
      );
    };
    o();
    setInterval(o, 60000);
  },
  async note() {
    let noteId = opts.noteId,
      l = noteId ? await api.store.get('notes', noteId).catch(() => null) : null;
    if (!l)
      l = await api.store.put('notes', {
        title: 'Стикер',
        body: '',
        tags: [],
        pinned: false,
      });
    noteId = l.id;
    const noteTaElement = h('textarea', {
        class: 'note-ta',
        value: l.body || '',
        placeholder: 'Пишите здесь…',
      }),
      W = debounce(
        () =>
          api.store
            .patch('notes', noteId, {
              body: noteTaElement.value,
            })
            .catch(() => {}),
        500
      );
    noteTaElement.addEventListener('input', W);
    clear(
      body,
      h(
        'b',
        {
          style: {
            color: '#1b1e27',
          },
        },
        l.title || 'Стикер'
      ),
      noteTaElement
    );
  },
  ring() {
    const o = new AudioContext();
    let l = true;
    const D = () => {
      if (!l) return;
      for (let J = 0; J < 3; J++) {
        const z = o.createOscillator(),
          P = o.createGain();
        z.frequency.value = 880;
        z.type = 'sine';
        P.gain.setValueAtTime(0, o.currentTime + J * 0.18);
        P.gain.linearRampToValueAtTime(0.25, o.currentTime + J * 0.18 + 0.02);
        P.gain.linearRampToValueAtTime(0, o.currentTime + J * 0.18 + 0.14);
        z.connect(P).connect(o.destination);
        z.start(o.currentTime + J * 0.18);
        z.stop(o.currentTime + J * 0.18 + 0.15);
      }
      setTimeout(D, 1300);
    };
    D();
    const W = () => {
      l = false;
      window.omni.invoke('window:close');
    };
    setTimeout(W, 120000);
    clear(
      body,
      h(
        'div',
        {
          class: 'row',
        },
        h(
          'div',
          {
            class: 'icon-tile',
          },
          icon('bell-ring')
        ),
        h(
          'div',
          h(
            'b',
            {
              style: {
                fontSize: '16px',
              },
            },
            opts.title
          ),
          h(
            'div',
            {
              class: 'dim small',
            },
            opts.body
          )
        )
      ),
      h(
        'div',
        {
          class: 'row',
          style: {
            marginTop: 'auto',
          },
        },
        btn('Отложить 5 мин', {
          icon: 'alarm-clock-plus',
          onClick: async () => {
            await api.post('/timers/quick', {
              spec: '5m',
              label: (opts.title + ' (отложено)').replace(/^⏰\s*/, ''),
            });
            W();
          },
        }),
        btn('Готово', {
          icon: 'check',
          cls: 'primary',
          onClick: W,
        })
      )
    );
  },
};
widgets.weather = async () => {
  const o = await import('./weather-core.js'),
    wgHeadElement = wg.querySelector('.wg-head'),
    D = h('div', {
      class: 'wxw',
    });
  clear(body, D);
  let J = null,
    z = null;
  const P = () => {
      if (!J || !z) return;
      const cur = J.cur;
      wgHeadElement.textContent = '' + z.name + (J.offline ? ' · офлайн' : '');
      const j = J.hourly.slice(1, 7),
        g = J.daily.slice(0, 5),
        m = Math.min(...g.map((X) => X.min)),
        x = Math.max(1, Math.max(...g.map((X) => X.max)) - m);
      clear(
        D,
        h(
          'div',
          {
            class: 'wxw-now',
          },
          o.wxIcon(cur.code, cur.day, 58),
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
                class: 'wxw-t',
              },
              o.temp(cur.temp)
            ),
            h(
              'div',
              {
                class: 'wxw-d ellipsis',
              },
              o.wxText(cur.code)
            )
          ),
          h(
            'div',
            {
              class: 'wxw-s',
              style: {
                textAlign: 'right',
              },
            },
            h('div', 'ощущ. ' + o.temp(cur.feels)),
            h('div', o.temp(g[0]?.max) + ' / ' + o.temp(g[0]?.min)),
            h('div', o.wind(cur.wind) + ' ' + o.windDir(cur.dir))
          )
        ),
        h(
          'div',
          {
            class: 'wxw-hours',
          },
          j.map((X) =>
            h(
              'div',
              {
                class: 'wxw-h',
              },
              o.hm(X.t, J.tz),
              o.wxIcon(X.code, X.day, 24),
              h('b', o.temp(X.temp)),
              h(
                'span',
                {
                  class: 'wet',
                },
                X.pop >= 20 ? X.pop + '%' : '\xA0'
              )
            )
          )
        ),
        h(
          'div',
          {
            class: 'wxw-days',
          },
          g.slice(1).map((X) =>
            h(
              'div',
              {
                class: 'wxw-day',
              },
              h('span', o.dayName(X.t, J.tz)),
              o.wxIcon(X.code, true, 22),
              h(
                'div',
                {
                  class: 'wx-range',
                },
                h('i', {
                  style: {
                    left: ((X.min - m) / x) * 100 + '%',
                    width: Math.max(4, ((X.max - X.min) / x) * 100) + '%',
                    background: 'linear-gradient(90deg, #38bdf8, #f59e0b)',
                  },
                })
              ),
              h(
                'span',
                {
                  class: 'lo',
                },
                o.temp(X.min)
              ),
              h(
                'span',
                {
                  class: 'hi',
                },
                o.temp(X.max)
              )
            )
          )
        ),
        h(
          'div',
          {
            class: 'wxw-foot',
          },
          h(
            'span',
            'обновлено ' +
              new Date(J.fetchedAt).toLocaleTimeString('ru-RU', {
                hour: '2-digit',
                minute: '2-digit',
              })
          ),
          h('span', 'там ' + o.hm(Date.now(), J.tz))
        )
      );
    },
    n = async () => {
      try {
        z = await o.resolvePlace(opts.place || 'current');
        J = await o.fetchWeather(z);
        P();
      } catch (error) {
        if (!J)
          clear(
            D,
            h(
              'div',
              {
                class: 'muted small',
              },
              'Погода недоступна'
            ),
            h(
              'div',
              {
                class: 'tiny muted',
              },
              error.message
            )
          );
      }
    };
  await n();
  setInterval(n, 10 * 60000);
  setInterval(P, 60000);
  onOpts(n);
  settings.onChange(n);
};
(widgets[type] || (() => clear(body, 'Неизвестный виджет')))();
