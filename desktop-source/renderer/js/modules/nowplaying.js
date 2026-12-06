import { api, settings } from '../api.js';
import {
  h,
  clear,
  icon,
  btn,
  iconBtn,
  select,
  toggle,
  seg,
  empty,
  guard,
  toast,
  debounce,
  keycaps,
  hotkeyLabel,
  hotkeyText,
  hotkeyTokens,
  confirmDialog,
} from '../ui.js';
import { recordHotkey } from '../hotkey-recorder.js';
import {
  onMedia,
  posOf,
  fmtTime,
  thumbUrl,
  appIconUrl,
  mediaCmd,
  pickSource,
  MODES,
  npCard,
  NP_DEFAULTS,
  NP_LAYOUTS,
  volumeControl,
  onVolume,
  connectAppVolume,
} from '../media.js';
import {
  PRESETS,
  FONTS,
  LAYERS,
  LAYER_SHORT,
  LAYER_HINT,
  DOCK_GRID,
  windowToggles,
} from './clock-widgets.js';
import { createKaraoke } from './karaoke.js';
const media = () => settings.get().media || {},
  patchMedia = (o, l) =>
    guard(async () => {
      const D = await settings.patch({
        media: o,
      });
      if (D.failedHotkeys?.length) toast('Не удалось назначить', D.failedHotkeys.join(', '), 'warning');
      else {
        if (l) toast(l, '', 'success', null, 1400);
      }
    });
function knownApps(o) {
  const l = new Map(Object.entries(media().seen || {}));
  for (const D of o?.sources || []) if (!D.internal) l.set(D.app, D.name);
  if (media().includeOmni !== false) l.set('OmniSliv', 'OmniSliv (встроенный плеер)');
  return [...l.entries()].map(([W, J]) => ({
    app: W,
    name: media().names?.[W] || J,
  }));
}
export function nowPane(element, { localKaraoke: localKaraoke } = {}) {
  let D = null;
  const W = h('div'),
    J = h('div', {
      class: 'col',
    }),
    z = h('div');
  clear(
    element,
    h(
      'div',
      {
        class: 'np-page',
      },
      W,
      h(
        'div',
        {
          class: 'card col',
        },
        h(
          'div',
          {
            class: 'card-head',
          },
          h('h3', 'Все источники'),
          h(
            'div',
            {
              class: 'actions',
            },
            z
          )
        ),
        J
      ),
      h(
        'div',
        {
          class: 'tiny muted',
        },
        'Источники — то, что Windows показывает в своём медиа-окне: плееры, браузеры (одна вкладка с музыкой на браузер), Telegram и т. д. Плеер OmniSliv тоже здесь.'
      )
    )
  );
  const P = {
    cover: h('div', {
      class: 'nph-cover',
    }),
    bg: h('div', {
      class: 'nph-bg',
    }),
    title: h('div', {
      class: 'nph-title',
    }),
    artist: h('div', {
      class: 'nph-artist',
    }),
    album: h('div', {
      class: 'small muted',
    }),
    app: h('div', {
      class: 'row small',
    }),
    seek: h('input', {
      type: 'range',
      min: 0,
      max: 1000,
      value: 0,
      class: 'grow',
    }),
    cur: h('span', {
      class: 'mono small muted',
    }),
    dur: h('span', {
      class: 'mono small muted',
    }),
    ctl: h('div', {
      class: 'row nph-ctl',
    }),
    why: h('div', {
      class: 'tiny muted',
    }),
    vol: volumeControl({
      cls: 'nph-vol',
    }),
    volHint: h('div', {
      class: 'np-volhint small',
    }),
  };
  let n = false;
  function S() {
    const r = pickSource(D),
      K = r && g?.sources?.[r.id];
    if (!K?.connect || n)
      return clear(
        P.volHint,
        n ? [icon('loader', 14), 'Перезапускаю Яндекс Музыку с управлением громкостью…'] : null
      );
    clear(
      P.volHint,
      icon('info', 14),
      h(
        'span',
        {
          class: 'grow',
        },
        'Сейчас это громкость Яндекс Музыки в микшере Windows. Можно менять громкость внутри самой Яндекс Музыки — её собственный ползунок.'
      ),
      btn('Подключить', {
        cls: 'sm primary',
        icon: 'plug',
        onClick: j,
      })
    );
  }
  async function j() {
    const r = await confirmDialog(
      'OmniSliv перезапустит Яндекс Музыку с отладочным портом (только для этого компьютера, 127.0.0.1). Музыка остановится — включите её снова после перезапуска. Дальше, если Яндекс Музыка запустится сама (автозапуск, обновление), OmniSliv подключит её сразу, пока она ещё ничего не играет.',
      {
        title: 'Громкость внутри Яндекс Музыки',
        ok: 'Перезапустить',
      }
    );
    if (!r) return;
    n = true;
    S();
    await guard(async () => {
      const K = await connectAppVolume();
      if (K?.ok)
        toast('Яндекс Музыка подключена', 'Громкость теперь меняется внутри приложения', 'success');
      else toast('Не получилось', K?.error || '', 'warning');
    });
    n = false;
    S();
  }
  let g = null;
  const m = onVolume((r) => {
    g = r;
    S();
  });
  let x = false;
  P.seek.addEventListener('input', () => {
    x = true;
    const r = pickSource(D);
    if (r?.duration) P.cur.textContent = fmtTime((P.seek.value / 1000) * r.duration);
  });
  P.seek.addEventListener('change', () => {
    const r = pickSource(D);
    x = false;
    if (r?.duration) mediaCmd('seek', r.id, (P.seek.value / 1000) * r.duration);
  });
  const X = h(
    'div',
    {
      class: 'card nph',
    },
    P.bg,
    P.cover,
    h(
      'div',
      {
        class: 'nph-main',
      },
      P.app,
      P.title,
      P.artist,
      P.album,
      h('div', {
        class: 'grow',
      }),
      h(
        'div',
        {
          class: 'row',
        },
        P.cur,
        P.seek,
        P.dur
      ),
      h(
        'div',
        {
          class: 'row wrap',
          style: {
            gap: '14px',
          },
        },
        P.ctl,
        P.vol.el
      ),
      P.volHint,
      P.why
    )
  );
  clear(W, X);
  const F = [],
    U = {
      time: () => posOf(pickSource(D)),
      paused: () => !pickSource(D)?.playing,
      duration: () => pickSource(D)?.duration || 0,
      seek: (r) => {
        const K = pickSource(D);
        if (K?.canSeek) mediaCmd('seek', K.id, r);
        else toast('Перемотка недоступна', 'Это приложение не даёт перематывать извне', 'info');
      },
      on: (r) => F.push(r),
      ready: () => new Promise((K) => setTimeout(K, 1500)),
      note: () =>
        pickSource(D)?.duration > 0
          ? null
          : 'Это приложение не сообщает Windows позицию трека — синхронизация невозможна. Подстройте текст кнопкой-прицелом в начале строки',
    },
    f = (r) =>
      r?.title && !r.internal
        ? '' + (r.browser ? 'npb:' : 'np:') + (r.artist || '') + '\n' + r.title
        : null,
    i = createKaraoke({
      clock: U,
      host: element,
      track: () => {
        const r = pickSource(D),
          K = f(r);
        return K
          ? {
              path: K,
              title: [r.artist, r.title].filter(Boolean).join(' — '),
            }
          : null;
      },
      onToggle: (r) => {
        element.classList.toggle('kar-on', r);
        if (r) element.scrollTop = 0;
      },
    });
  let s = null;
  X.addEventListener(
    'wheel',
    (event) => {
      if (pickSource(D)) P.vol.wheel(event);
    },
    {
      passive: false,
    }
  );
  const M = new Map();
  function I() {
    const r = pickSource(D);
    P.vol.set(r?.id);
    P.vol.el.style.display = r ? '' : 'none';
    S();
    const K = thumbUrl(r);
    clear(
      P.cover,
      K
        ? h('img', {
            src: K,
            alt: '',
          })
        : h(
            'div',
            {
              class: 'nph-ph',
            },
            icon(r?.video ? 'film' : r?.browser ? 'globe' : 'music', 54)
          )
    );
    P.bg.style.backgroundImage = K ? 'url("' + K + '")' : 'none';
    if (!r) {
      P.title.textContent = 'Ничего не играет';
      P.artist.textContent =
        D?.error || 'Включите музыку в Spotify, Яндекс Музыке, браузере — она появится здесь.';
      P.album.textContent = '';
      clear(P.app, icon('radio', 14), 'Сейчас играет');
      clear(P.ctl);
      P.why.textContent = '';
      P.seek.disabled = true;
      return;
    }
    P.title.textContent = r.title || 'Без названия';
    P.artist.textContent = r.artist || (r.browser ? 'в браузере' : '');
    P.album.textContent = r.album || '';
    const Z = appIconUrl(r);
    clear(
      P.app,
      Z
        ? h('img', {
            src: Z,
            class: 'np-appicon',
            onError: (t) => t.target.remove(),
          })
        : icon(r.internal ? 'circle-play' : 'app-window', 14),
      h('b', r.name),
      h(
        'span',
        {
          class: 'muted',
        },
        {
          playing: '· играет',
          paused: '· пауза',
          stopped: '· остановлено',
          changing: '· переключается',
          opened: '· открыто',
        }[r.status] || ''
      )
    );
    P.seek.disabled = !r.canSeek || !(r.duration > 0);
    const Y = (t, A, v, V, a = 'ghost', d = true) =>
      h(
        'button',
        {
          class: 'btn icon ' + a,
          title: A,
          disabled: !d,
          onClick: () => mediaCmd(v, r.id, V),
        },
        icon(t)
      );
    clear(
      P.ctl,
      Y(
        'rotate-ccw',
        'Назад на ' + (media().seekStep || 10) + ' с',
        'seekBy',
        -(media().seekStep || 10),
        'ghost',
        r.canSeek
      ),
      Y('skip-back', 'Предыдущий', 'prev', null, 'ghost', r.canPrev),
      Y(
        r.playing ? 'pause' : 'play',
        'Пауза / воспроизведение',
        'toggle',
        null,
        'primary lg',
        r.canPlay || r.canPause
      ),
      Y('skip-forward', 'Следующий', 'next', null, 'ghost', r.canNext),
      Y(
        'rotate-cw',
        'Вперёд на ' + (media().seekStep || 10) + ' с',
        'seekBy',
        media().seekStep || 10,
        'ghost',
        r.canSeek
      ),
      Y('square', 'Стоп', 'stop', null, 'ghost', r.canStop),
      h(
        'button',
        {
          class: 'btn icon ghost',
          title: 'Караоке — текст этой песни из интернета, синхронно с музыкой',
          onClick: () => (r.internal ? localKaraoke?.() : i.toggle()),
        },
        icon('mic-vocal')
      )
    );
    const G = media();
    P.why.textContent =
      D.mode === 'pinned'
        ? G.pinned && r.app.toLowerCase() === String(G.pinned).toLowerCase()
          ? 'Горячие клавиши управляют закреплённым приложением.'
          : 'Закреплённое приложение не запущено — работает запасной вариант.'
        : D.mode === 'priority'
          ? 'Выбрано по списку приоритета.'
          : D.mode === 'system'
            ? 'Как в Windows: текущий медиасеанс системы.'
            : 'Умный выбор: последнее, что играло дольше ' +
              (G.blipSeconds ?? 5) +
              ' с. Короткие всплески не перехватывают управление.';
    u();
  }
  function u() {
    const r = pickSource(D);
    if (!r) {
      P.cur.textContent = P.dur.textContent = '';
      return;
    }
    const K = posOf(r);
    if (!x) P.seek.value = r.duration > 0 ? (K / r.duration) * 1000 : 0;
    if (!x) P.cur.textContent = r.duration > 0 ? fmtTime(K) : '';
    P.dur.textContent = r.duration > 0 ? fmtTime(r.duration) : '';
  }
  function q() {
    clear(
      z,
      h(
        'span',
        {
          class: 'chip',
          title: 'Изменить во вкладке «Привязка и клавиши»',
        },
        icon('link', 13),
        MODES[D?.mode] || MODES.smart
      )
    );
    const r = D?.sources || [];
    for (const [Z, Y] of M) !r.some((G) => G.id === Z) && (Y.destroy(), M.delete(Z));
    if (!r.length)
      return clear(
        J,
        h(
          'div',
          {
            class: 'muted small',
          },
          D?.error || 'Пока ничего не играет.'
        )
      );
    const K = media();
    clear(
      J,
      r.map((G) => {
        let t = M.get(G.id);
        !t &&
          ((t = volumeControl({
            cls: 'np-vol-sm',
          })),
          t.set(G.id),
          M.set(G.id, t));
        const A = thumbUrl(G),
          V = G.id === D.target,
          a = K.pinned && String(K.pinned).toLowerCase() === G.app.toLowerCase();
        return h(
          'div',
          {
            class: ['np-src', V && 'target', G.ignored && 'ignored'],
            onWheel: (d) => t.wheel(d),
          },
          h(
            'div',
            {
              class: 'np-src-cover',
            },
            A
              ? h('img', {
                  src: A,
                  alt: '',
                })
              : icon(G.browser ? 'globe' : 'music', 20)
          ),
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
                class: 'row small',
              },
              appIconUrl(G)
                ? h('img', {
                    src: appIconUrl(G),
                    class: 'np-appicon',
                    onError: (d) => d.target.remove(),
                  })
                : null,
              h('b', G.name),
              V
                ? h(
                    'span',
                    {
                      class: 'chip active',
                    },
                    'управляется'
                  )
                : null,
              G.id === D.systemCurrent
                ? h(
                    'span',
                    {
                      class: 'chip',
                      title: 'Этот сеанс Windows считает текущим',
                    },
                    'Windows'
                  )
                : null,
              a
                ? h(
                    'span',
                    {
                      class: 'chip',
                    },
                    icon('pin', 12),
                    'закреплено'
                  )
                : null,
              G.ignored
                ? h(
                    'span',
                    {
                      class: 'chip',
                    },
                    'игнорируется'
                  )
                : null
            ),
            h(
              'div',
              {
                class: 'ellipsis',
              },
              G.title || '—',
              G.artist
                ? h(
                    'span',
                    {
                      class: 'muted',
                    },
                    ' — ' + G.artist
                  )
                : null
            ),
            h(
              'div',
              {
                class: 'tiny muted',
              },
              {
                playing: 'играет',
                paused: 'пауза',
                stopped: 'остановлено',
                changing: 'переключается',
                opened: 'открыто',
                closed: 'закрыто',
              }[G.status] || G.status,
              G.duration > 0 ? ' · ' + fmtTime(posOf(G)) + ' / ' + fmtTime(G.duration) : '',
              G.internal ? '' : ' · ' + G.app
            )
          ),
          t.el,
          h(
            'div',
            {
              class: 'row',
              style: {
                flex: 'none',
              },
            },
            iconBtn('skip-back', 'Предыдущий', () => mediaCmd('prev', G.id)),
            iconBtn(G.playing ? 'pause' : 'play', 'Пауза / воспроизведение', () =>
              mediaCmd('toggle', G.id)
            ),
            iconBtn('skip-forward', 'Следующий', () => mediaCmd('next', G.id)),
            V
              ? null
              : btn('Управлять', {
                  cls: 'sm',
                  icon: 'mouse-pointer-2',
                  onClick: () =>
                    guard(() =>
                      api.post('/media/select', {
                        id: G.id,
                      })
                    ),
                }),
            iconBtn(
              a ? 'pin-off' : 'pin',
              a ? 'Открепить' : 'Закрепить: горячие клавиши всегда управляют этим приложением',
              () =>
                patchMedia(
                  a
                    ? {
                        mode: 'smart',
                        pinned: null,
                      }
                    : {
                        mode: 'pinned',
                        pinned: G.app,
                      },
                  a ? 'Откреплено — умный выбор' : 'Закреплено: ' + G.name
                ).then(() => api.get('/media/state').then(y))
            ),
            iconBtn(
              G.ignored ? 'eye' : 'eye-off',
              G.ignored ? 'Не игнорировать' : 'Игнорировать (никогда не управлять этим приложением)',
              () => {
                const d = new Set(K.ignore || []);
                G.ignored ? d.delete(G.app) : d.add(G.app);
                patchMedia({
                  ignore: [...d],
                });
              }
            )
          )
        );
      })
    );
  }
  const y = (r) => {
      D = r;
      I();
      q();
      const K = f(pickSource(r));
      K !== s && ((s = K), i.trackChanged());
      for (const Z of F) Z();
    },
    H = onMedia(y),
    interval = setInterval(() => {
      element.isConnected && element.offsetParent && u();
    }, 500);
  let json = JSON.stringify(media());
  settings.onChange(() => {
    const json2 = JSON.stringify(media());
    json2 !== json && D && ((json = json2), y(D));
  });
  return {
    destroy() {
      H();
      m();
      clearInterval(interval);
      P.vol.destroy();
      M.forEach((r) => r.destroy());
    },
  };
}
const HK = [
  ['toggle', 'Пауза / воспроизведение', 'play'],
  ['next', 'Следующий трек', 'skip-forward'],
  ['prev', 'Предыдущий трек', 'skip-back'],
  ['stop', 'Стоп', 'square'],
  ['seekFwd', 'Перемотать вперёд', 'rotate-cw'],
  ['seekBack', 'Перемотать назад', 'rotate-ccw'],
  ['cycle', 'Переключить приложение (по кругу)', 'repeat'],
  ['show', 'Показать, что играет', 'eye'],
  ['volUp', 'Громче (выбранное приложение)', 'volume-2'],
  ['volDown', 'Тише (выбранное приложение)', 'volume-1'],
  ['mute', 'Без звука / со звуком', 'volume-x'],
];
export function bindPane(o) {
  let l = null;
  const npPageElement = h('div', {
    class: 'np-page',
  });
  clear(o, npPageElement);
  function W() {
    const P = media(),
      n = knownApps(l),
      S = (q, y, H) => select([['', H], ...n.map((c) => [c.app, c.name])], q || '', y, 'grow'),
      j = (q, y, H, c, Q) =>
        h(
          'div',
          {
            class: ['np-mode', (P.mode || 'smart') === q && 'on'],
            onClick: (r) => {
              if (!r.target.closest('select, input, button, label'))
                patchMedia({
                  mode: q,
                }).then(W);
            },
          },
          h(
            'div',
            {
              class: 'row',
            },
            h('span', {
              class: 'np-radio',
            }),
            icon(y, 18),
            h('b', H)
          ),
          h(
            'div',
            {
              class: 'small muted',
            },
            c
          ),
          Q
            ? h(
                'div',
                {
                  class: 'np-mode-extra',
                },
                Q
              )
            : null
        ),
      g = h('input', {
        type: 'range',
        min: 0,
        max: 30,
        step: 1,
        value: P.blipSeconds ?? 5,
        class: 'grow',
      }),
      x = h(
        'span',
        {
          class: 'mono small',
          style: {
            width: '48px',
            textAlign: 'right',
          },
        },
        (P.blipSeconds ?? 5) + ' с'
      );
    g.addEventListener('input', () => (x.textContent = g.value + ' с'));
    g.addEventListener('change', () =>
      patchMedia({
        blipSeconds: +g.value,
      })
    );
    const X = P.priority || [],
      F = h(
        'div',
        {
          class: 'col',
          style: {
            gap: '4px',
          },
        },
        X.map((q, y) =>
          h(
            'div',
            {
              class: 'row np-prio',
            },
            h(
              'span',
              {
                class: 'mono small muted',
              },
              y + 1 + '.'
            ),
            h(
              'span',
              {
                class: 'grow',
              },
              n.find((H) => H.app === q)?.name || q
            ),
            iconBtn(
              'arrow-up',
              'Выше',
              () => {
                if (!y) return;
                const H = [...X];
                [H[y - 1], H[y]] = [H[y], H[y - 1]];
                patchMedia({
                  priority: H,
                }).then(W);
              },
              'sm ghost'
            ),
            iconBtn(
              'x',
              'Убрать',
              () =>
                patchMedia({
                  priority: X.filter((H, c) => c !== y),
                }).then(W),
              'sm ghost'
            )
          )
        ),
        select(
          [
            ['', '+ Добавить приложение…'],
            ...n.filter((q) => !X.includes(q.app)).map((q) => [q.app, q.name]),
          ],
          '',
          (q) =>
            q &&
            patchMedia({
              priority: [...X, q],
            }).then(W)
        )
      ),
      U = () =>
        h(
          'div',
          {
            class: 'row small',
          },
          'Если не запущено:',
          select(
            [
              ['smart', 'умный выбор'],
              ['system', 'как в Windows'],
              ['none', 'ничего не делать'],
            ],
            P.fallback || 'smart',
            (q) =>
              patchMedia({
                fallback: q,
              })
          )
        ),
      f = P.hotkeys || {},
      i = () => {
        const q = settings.get(),
          y = {};
        for (const [H, c] of Object.entries(q.hotkeys || {})) if (c) y[c] = 'OmniSliv: ' + H;
        for (const [Q, r] of HK) if (f[Q]) y[f[Q]] = r;
        return y;
      },
      s = HK.map(([q, y, H]) =>
        h(
          'div',
          {
            class: 'hk-row',
          },
          icon(H, 16),
          h(
            'span',
            {
              class: 'grow',
            },
            y
          ),
          h(
            'button',
            {
              class: 'hk-btn',
              type: 'button',
              onClick: async () => {
                const c = i();
                delete c[f[q]];
                const Q = await recordHotkey({
                  title: 'Сочетание: ' + y,
                  current: f[q] || '',
                  used: c,
                });
                if (Q === null) return;
                const r = {
                  hotkeys: {
                    [q]: Q,
                  },
                };
                if (Q) {
                  for (const [K] of HK)
                    if (K !== q && f[K] && hotkeyText(hotkeyTokens(f[K])) === Q) r.hotkeys[K] = '';
                }
                await patchMedia(r, Q ? y + ': ' + hotkeyLabel(Q) : 'Сочетание удалено');
                W();
              },
            },
            keycaps(f[q] || '')
          ),
          f[q]
            ? iconBtn('x', 'Удалить', () =>
                patchMedia({
                  hotkeys: {
                    [q]: '',
                  },
                }).then(W)
              )
            : h('span', {
                class: 'hk-gap',
              })
        )
      ),
      M = (q, y, H, c = false) =>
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
            h('div', q),
            H
              ? h(
                  'div',
                  {
                    class: 'tiny muted',
                  },
                  H
                )
              : null
          ),
          toggle(P[y] ?? c, (Q) =>
            patchMedia({
              [y]: Q,
            })
          )
        ),
      wsChecksElement = h(
        'div',
        {
          class: 'ws-checks',
        },
        n
          .filter((q) => q.app !== 'OmniSliv')
          .map((q) =>
            h(
              'label',
              {
                class: 'ws-check',
              },
              toggle((P.ignore || []).includes(q.app), (y) => {
                const H = new Set(P.ignore || []);
                y ? H.add(q.app) : H.delete(q.app);
                patchMedia({
                  ignore: [...H],
                });
              }),
              q.name
            )
          )
      ),
      u = h(
        'div',
        {
          class: 'col',
          style: {
            gap: '4px',
          },
        },
        n
          .filter((q) => q.app !== 'OmniSliv')
          .map((q) =>
            h(
              'div',
              {
                class: 'row',
              },
              h(
                'span',
                {
                  class: 'mono tiny muted ellipsis',
                  style: {
                    width: '220px',
                  },
                  title: q.app,
                },
                q.app
              ),
              h('input', {
                class: 'input grow',
                value: P.names?.[q.app] || '',
                placeholder: (P.seen || {})[q.app] || q.name,
                onChange: (y) =>
                  patchMedia({
                    names: {
                      [q.app]: y.target.value.trim(),
                    },
                  }),
              })
            )
          )
      );
    clear(
      npPageElement,
      h(
        'div',
        {
          class: 'banner',
        },
        icon('info'),
        h(
          'div',
          'Windows отдаёт медиаклавиши тому, что заиграло последним: секунда видео на YouTube — и ⏭ переключает уже не Spotify. Здесь можно выбрать, кем управлять.'
        )
      ),
      h(
        'div',
        {
          class: 'card col',
        },
        h('h3', 'Кем управлять'),
        h(
          'div',
          {
            class: 'np-modes',
          },
          j(
            'smart',
            'sparkles',
            'Умный выбор',
            'Последнее приложение, которое играло дольше порога. Видео на пару секунд не перехватит управление.',
            h(
              'div',
              {
                class: 'row small',
              },
              'Порог',
              g,
              x
            )
          ),
          j(
            'pinned',
            'pin',
            'Закрепить приложение',
            'Клавиши всегда управляют одним приложением, например Яндекс Музыкой или Spotify.',
            h(
              'div',
              {
                class: 'col',
                style: {
                  gap: '6px',
                },
              },
              S(
                P.pinned,
                (q) =>
                  patchMedia({
                    pinned: q || null,
                    mode: 'pinned',
                  }).then(W),
                'Выберите приложение…'
              ),
              U()
            )
          ),
          j(
            'priority',
            'list-ordered',
            'По приоритету',
            'Первое запущенное из списка: например, сначала Spotify, потом Яндекс Музыка, потом браузер.',
            h(
              'div',
              {
                class: 'col',
                style: {
                  gap: '6px',
                },
              },
              F,
              U()
            )
          ),
          j(
            'system',
            'monitor',
            'Как в Windows',
            'Текущий медиасеанс системы — то же, что в медиа-окне Windows.'
          )
        ),
        h(
          'div',
          {
            class: 'tiny muted',
          },
          'Приложение, которого нет в списке, появится после того, как в нём что-нибудь заиграет.'
        )
      ),
      h(
        'div',
        {
          class: 'grid c2',
        },
        h(
          'div',
          {
            class: 'card col',
          },
          h('h3', 'Горячие клавиши'),
          M(
            'Перехватывать медиаклавиши клавиатуры',
            'interceptKeys',
            '⏯ ⏭ ⏮ ⏹ на клавиатуре и наушниках управляют выбранным выше приложением, а не тем, что Windows считает текущим.',
            true
          ),
          s,
          h(
            'div',
            {
              class: 'row small',
            },
            'Шаг перемотки',
            select(
              [
                [5, '5 с'],
                [10, '10 с'],
                [15, '15 с'],
                [30, '30 с'],
                [60, '1 мин'],
              ],
              P.seekStep || 10,
              (q) =>
                patchMedia({
                  seekStep: +q,
                })
            ),
            h(
              'span',
              {
                style: {
                  marginLeft: '12px',
                },
              },
              'Шаг громкости'
            ),
            select(
              [
                [1, '1%'],
                [2, '2%'],
                [5, '5%'],
                [10, '10%'],
              ],
              P.volumeStep || 5,
              (q) =>
                patchMedia({
                  volumeStep: +q,
                })
            )
          ),
          h(
            'div',
            {
              class: 'tiny muted',
            },
            'Сочетания работают во всех программах.'
          )
        ),
        h(
          'div',
          {
            class: 'card col',
          },
          h('h3', 'Поведение'),
          M(
            'Подсказка на экране',
            'osd',
            'После горячей клавиши — обложка и название внизу экрана. В полноэкранных играх не показывается.',
            true
          ),
          M(
            'Сообщать о новом треке',
            'notifyTrack',
            'Та же подсказка при смене трека у выбранного приложения.'
          ),
          M(
            'Меню «Сейчас играет» в трее',
            'tray',
            'Управление и выбор приложения из значка OmniSliv.',
            true
          ),
          M(
            'Встроенный плеер OmniSliv — тоже источник',
            'includeOmni',
            'Плеер OmniSliv участвует в выборе наравне с другими.',
            true
          ),
          M(
            'Громкость внутри приложения',
            'appVolume',
            'Для Яндекс Музыки — её собственный ползунок (через отладочный порт), а не микшер Windows. Остальные приложения — через микшер.',
            true
          ),
          M(
            'Подключать Яндекс Музыку автоматически',
            'yandexAuto',
            'Запустилась без порта (автозапуск Windows, обновление) и ещё ничего не играет — OmniSliv сразу тихо перезапустит её с ним. Играющую не трогает.',
            true
          ),
          M(
            'Общая громкость, если у приложения нет своей',
            'volumeMaster',
            'Громкость в виджете и горячие клавиши меняют общую громкость Windows, когда звук приложения не найден в микшере (например, оно ещё ничего не играло).',
            true
          )
        )
      ),
      h(
        'div',
        {
          class: 'grid c2',
        },
        h(
          'div',
          {
            class: 'card col',
          },
          h('h3', 'Игнорировать'),
          h(
            'div',
            {
              class: 'small muted',
            },
            'Этими приложениями OmniSliv никогда не управляет (например, Discord или браузер).'
          ),
          n.length > 1
            ? wsChecksElement
            : h(
                'div',
                {
                  class: 'tiny muted',
                },
                'Список пополнится, когда что-нибудь заиграет.'
              )
        ),
        h(
          'div',
          {
            class: 'card col',
          },
          h('h3', 'Названия приложений'),
          h(
            'div',
            {
              class: 'small muted',
            },
            'Как показывать приложения в виджете, трее и палитре.'
          ),
          u
        )
      )
    );
  }
  const J = onMedia((P) => {
    const n = !l;
    l = P;
    if (n) W();
  });
  let json = JSON.stringify(media());
  settings.onChange(
    debounce(() => {
      const json2 = JSON.stringify(media());
      json2 !== json && o.isConnected && ((json = json2), W());
    }, 50)
  );
  W();
  return {
    destroy: J,
  };
}
export function widgetsPane(o, l) {
  let D = [],
    W = l || null,
    J = null;
  const z = h('div', {
      class: 'col',
    }),
    P = h('div');
  let n = null;
  clear(
    o,
    h(
      'div',
      {
        class: 'np-page',
      },
      h(
        'div',
        {
          class: 'ws-layout',
        },
        h(
          'div',
          {
            class: 'col',
          },
          h(
            'div',
            {
              class: 'card col',
            },
            h('h3', 'Новый виджет'),
            h(
              'div',
              {
                class: 'grid c2',
              },
              NP_LAYOUTS.map(([X, F]) =>
                h(
                  'button',
                  {
                    class: 'ws-new',
                    onClick: () => j(X),
                  },
                  icon(
                    {
                      card: 'square-play',
                      cover: 'image',
                      mini: 'rectangle-horizontal',
                      text: 'type',
                    }[X],
                    22
                  ),
                  F
                )
              )
            ),
            h(
              'div',
              {
                class: 'tiny muted',
              },
              'Как в Rainmeter: обложка, трек и кнопки на рабочем столе. Правый клик по виджету — быстрое меню.'
            )
          ),
          h(
            'div',
            {
              class: 'card col',
            },
            h('h3', 'На рабочем столе'),
            z
          )
        ),
        P
      )
    )
  );
  async function S() {
    D = (await window.omni.invoke('widget:instances')).filter((X) => X.type === 'player');
    if (!D.some((X) => X.id === W)) W = D[0]?.id || null;
    g();
    m();
  }
  async function j(X) {
    const F = structuredClone({
      ...NP_DEFAULTS,
      layout: X,
      ...(X === 'text'
        ? {
            look: {
              ...NP_DEFAULTS.look,
              bgOpacity: 0,
              border: false,
              shadow: false,
            },
          }
        : {}),
      ...(X === 'mini'
        ? {
            progress: true,
            time: false,
            app: false,
          }
        : {}),
    });
    W = await window.omni.invoke('widget:open', 'player', F);
    setTimeout(S, 300);
  }
  function g() {
    clear(
      z,
      D.length
        ? D.map((X) =>
            h(
              'div',
              {
                class: ['ws-item', X.id === W && 'sel'],
                onClick: () => {
                  W = X.id;
                  g();
                  m();
                },
              },
              icon('radio', 16),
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
                  '' +
                    ((NP_LAYOUTS.find(([F]) => F === (X.opts?.layout || 'card')) || [])[1] ||
                      'Карточка') +
                    (X.opts?.source ? ' · ' + X.opts.source : '')
                ),
                h(
                  'div',
                  {
                    class: 'tiny muted',
                  },
                  LAYER_SHORT[X.layer] || 'на рабочем столе'
                )
              ),
              iconBtn(
                'x',
                'Закрыть виджет',
                (event) => {
                  event.stopPropagation();
                  window.omni.invoke('widget:closeId', X.id).then(() => setTimeout(S, 200));
                },
                'sm ghost'
              )
            )
          )
        : h(
            'div',
            {
              class: 'muted small',
            },
            'Пока ни одного — создайте выше.'
          )
    );
  }
  function m() {
    n?.destroy();
    n = null;
    const X = D.find((Z) => Z.id === W);
    if (!X)
      return clear(
        P,
        h(
          'div',
          {
            class: 'card',
          },
          empty(
            'radio',
            'Создайте виджет «Сейчас играет»',
            'Здесь появятся настройки и живой предпросмотр.'
          )
        )
      );
    const F = structuredClone({
        ...NP_DEFAULTS,
        ...(X.opts || {}),
        look: {
          ...NP_DEFAULTS.look,
          ...(X.opts?.look || {}),
        },
      }),
      U = debounce(
        () =>
          window.omni
            .invoke('widget:update', X.id, {
              opts: F,
            })
            .then((Z) => {
              if (Z) Object.assign(X, Z);
              g();
            }),
        120
      ),
      f = () => {
        n?.setOpts(F);
        U();
      },
      i = (Z) =>
        window.omni.invoke('widget:update', X.id, Z).then((Y) => {
          if (Y) Object.assign(X, Y);
          g();
          clear(r, K());
        }),
      wsPreviewElement = h('div', {
        class: 'ws-preview',
      });
    n = npCard(wsPreviewElement, F, {
      interactive: true,
    });
    if (J) n.update(J);
    const M = (Z, Y) =>
        h(
          'div',
          {
            class: 'ws-row',
          },
          h(
            'span',
            {
              class: 'muted small',
            },
            Z
          ),
          Y
        ),
      I = (Z, Y, G = F) =>
        h(
          'label',
          {
            class: 'ws-check',
          },
          toggle(!!G[Y], (t) => {
            G[Y] = t;
            f();
          }),
          Z
        ),
      u = (Z, Y, G, t, A, v) => {
        const V = h(
          'span',
          {
            class: 'small mono',
            style: {
              width: '44px',
              textAlign: 'right',
            },
          },
          v(Z[Y])
        );
        return h(
          'div',
          {
            class: 'row grow',
          },
          h('input', {
            type: 'range',
            min: G,
            max: t,
            step: A,
            value: Z[Y],
            class: 'grow',
            onInput: (a) => {
              Z[Y] = +a.target.value;
              V.textContent = v(Z[Y]);
              f();
            },
          }),
          V
        );
      },
      q = (Z, Y) =>
        h('input', {
          type: 'color',
          class: 'ws-color',
          value: Z[Y],
          onInput: (G) => {
            Z[Y] = G.target.value;
            f();
          },
        }),
      y = knownApps(J),
      look = F.look,
      c = [
        M(
          'Вид',
          seg(NP_LAYOUTS, F.layout, (Z) => {
            F.layout = Z;
            f();
          })
        ),
        M(
          'Источник',
          select(
            [['', 'Как в привязке (горячие клавиши)'], ...y.map((Z) => [Z.app, Z.name])],
            F.source || '',
            (Z) => {
              F.source = Z;
              f();
            },
            'grow'
          )
        ),
        M(
          'Показывать',
          h(
            'div',
            {
              class: 'ws-checks',
            },
            I('Обложку', 'cover'),
            I('Полосу прогресса', 'progress'),
            I('Время', 'time'),
            I('Кнопки', 'controls'),
            I('Приложение', 'app'),
            I('Альбом', 'album'),
            I('Громкость', 'volume')
          )
        ),
        M(
          'Громкость',
          h(
            'div',
            {
              class: 'ws-checks',
            },
            I('Только при наведении', 'hoverVolume'),
            I('Колёсико мыши над виджетом', 'wheelVolume')
          )
        ),
        M(
          'Эффекты',
          h(
            'div',
            {
              class: 'ws-checks',
            },
            I('Размытая обложка фоном', 'blur'),
            I('Цвет акцента из обложки', 'coverAccent'),
            I('Бегущая строка', 'marquee'),
            I('Кнопки только при наведении', 'hoverControls'),
            I('Прятать, когда ничего не играет', 'hideIdle')
          )
        ),
      ],
      Q = [
        M(
          'Темы',
          h(
            'div',
            {
              class: 'row wrap',
            },
            PRESETS.map(([Z, Y]) =>
              h(
                'button',
                {
                  class: 'ws-preset',
                  onClick: () => {
                    Object.assign(look, Y);
                    f();
                    m();
                  },
                },
                h(
                  'span',
                  {
                    class: 'ws-swatch',
                    style: {
                      background: Y.bg,
                      color: Y.color,
                      borderColor: Y.accent,
                    },
                  },
                  '♪'
                ),
                Z
              )
            )
          )
        ),
        M(
          'Шрифт',
          select(FONTS, look.font, (Z) => {
            look.font = Z;
            f();
          })
        ),
        M(
          'Размер',
          u(look, 'scale', 0.6, 2.5, 0.05, (Z) => Math.round(Z * 100) + '%')
        ),
        M(
          'Цвета',
          h(
            'div',
            {
              class: 'row',
            },
            h(
              'span',
              {
                class: 'tiny muted',
              },
              'текст'
            ),
            q(look, 'color'),
            h(
              'span',
              {
                class: 'tiny muted',
              },
              'акцент'
            ),
            q(look, 'accent'),
            h(
              'span',
              {
                class: 'tiny muted',
              },
              'фон'
            ),
            q(look, 'bg')
          )
        ),
        M(
          'Фон',
          u(look, 'bgOpacity', 0, 1, 0.01, (Z) => Math.round(Z * 100) + '%')
        ),
        M(
          'Скругление',
          u(look, 'radius', 0, 40, 1, (Z) => Z + 'px')
        ),
        M(
          'Рамка и тень',
          h(
            'div',
            {
              class: 'ws-checks',
            },
            I('Рамка', 'border', look),
            I('Тень', 'shadow', look)
          )
        ),
      ],
      r = h('div', {
        class: 'col',
      });
    function K() {
      return [
        windowToggles(X, i),
        M(
          'Слой',
          h(
            'div',
            {
              class: 'col',
              style: {
                gap: '6px',
              },
            },
            h(
              'div',
              {
                class: 'ws-layers',
              },
              LAYERS.map(([Z, Y, G]) =>
                h(
                  'button',
                  {
                    class: ['ws-layer', (X.layer || 'desktop') === Z && 'on'],
                    onClick: () =>
                      i({
                        layer: Z,
                      }),
                  },
                  icon(G, 16),
                  Y
                )
              )
            ),
            h(
              'div',
              {
                class: 'tiny muted',
              },
              LAYER_HINT[X.layer || 'desktop']
            )
          )
        ),
        M(
          'Край экрана',
          h(
            'div',
            {
              class: 'ws-dock',
            },
            DOCK_GRID.flat().map((Z) =>
              h(
                'button',
                {
                  class: ['ws-dock-cell', X.dock === Z && 'on'],
                  title: Z === 'none' ? 'Свободно' : Z,
                  onClick: () =>
                    i({
                      dock: Z,
                    }),
                },
                Z === 'none' ? icon('move', 14) : h('i')
              )
            )
          )
        ),
        M(
          'Прозрачность',
          (() => {
            const Z = h(
                'span',
                {
                  class: 'small mono',
                  style: {
                    width: '44px',
                    textAlign: 'right',
                  },
                },
                Math.round((X.opacity ?? 1) * 100) + '%'
              ),
              Y = debounce(
                (G) =>
                  window.omni
                    .invoke('widget:update', X.id, {
                      opacity: G,
                    })
                    .then((t) => t && Object.assign(X, t)),
                80
              );
            return h(
              'div',
              {
                class: 'row grow',
              },
              h('input', {
                type: 'range',
                min: 0.3,
                max: 1,
                step: 0.05,
                value: X.opacity ?? 1,
                class: 'grow',
                onInput: (G) => {
                  Z.textContent = Math.round(G.target.value * 100) + '%';
                  Y(+G.target.value);
                },
              }),
              Z
            );
          })()
        ),
      ];
    }
    clear(r, K());
    clear(
      P,
      h(
        'div',
        {
          class: 'col',
        },
        h(
          'div',
          {
            class: 'card ws-stage',
          },
          wsPreviewElement
        ),
        h(
          'div',
          {
            class: 'grid c2',
          },
          h(
            'div',
            {
              class: 'card col',
            },
            h('h3', 'Содержимое'),
            c
          ),
          h(
            'div',
            {
              class: 'col',
            },
            h(
              'div',
              {
                class: 'card col',
              },
              h('h3', 'Оформление'),
              Q
            ),
            h(
              'div',
              {
                class: 'card col',
              },
              h('h3', 'Окно'),
              r
            )
          )
        )
      )
    );
  }
  const x = onMedia((X) => {
    J = X;
    n?.update(X);
  });
  window.omni.on(
    'widgets:changed',
    debounce(
      () =>
        window.omni.invoke('widget:instances').then((X) => {
          const F = X.filter((U) => U.type === 'player');
          if (F.length !== D.length || F.some((U) => !D.some((f) => f.id === U.id))) S();
        }),
      300
    )
  );
  S();
  return {
    select: (X) => {
      W = X;
      S();
    },
    destroy: x,
  };
}
