import { api, settings } from '../api.js';
import {
  h,
  clear,
  icon,
  btn,
  iconBtn,
  input,
  select,
  toggle,
  kv,
  pageHead,
  empty,
  tabs,
  seg,
  toast,
  guard,
  modal,
  confirmDialog,
  ctxMenu,
  bytes,
  speed,
  sparkline,
  copy,
} from '../ui.js';
const gb = (o, ...l) => window.omni.invoke('gb:' + o, ...l),
  errText = (o) =>
    String(o?.message || o).replace(/^Error invoking remote method '[^']+': (Error: )?/, ''),
  STATE_TITLE = {
    idle: 'Не подключено',
    connecting: 'Подключение…',
    connected: 'Подключено',
    error: 'Ошибка',
  },
  PROTO_NAME = {
    hy2: 'Hysteria2 (UDP)',
    reality: 'Reality (TCP)',
  },
  PROTO_HINT = {
    auto: 'Сначала Hysteria2, если UDP режут — Reality',
    hy2: 'UDP, минимальная задержка — лучший для игр',
    reality: 'TCP, маскировка под HTTPS — если UDP блокируют',
  },
  SOURCE_NAME = {
    steam: 'Steam',
    epic: 'Epic Games',
    rockstar: 'Rockstar',
    riot: 'Riot Games',
    battlenet: 'Battle.net',
    ea: 'EA app',
    ubisoft: 'Ubisoft',
    gog: 'GOG',
    xbox: 'Xbox',
    other: 'Другие',
    apps: 'Приложения',
  },
  SOURCE_ORDER = Object.keys(SOURCE_NAME),
  NOTE = {
    steam:
      'Запускайте игру отсюда или из Steam: через сервер идёт только сама игра, а Steam и его загрузки работают напрямую.',
    launcher: (o) =>
      'Игра запускается через ' +
      o +
      '. Через сервер идёт только игра — лаунчер и его загрузки работают напрямую.',
    other: 'Через сервер идут все программы из папки игры. Остальной трафик компьютера — напрямую.',
    running:
      'Игра уже запущена: новые соединения идут через сервер. Перезайдите в матч, чтобы через сервер пошло всё.',
    vpn: 'Включён режим VPN: через сервер идёт весь трафик компьютера. Запуск игры отсюда переключит бустер в режим «Игры».',
    noProfile: 'Сначала добавьте ключ сервера на вкладке «Ускорение».',
    app: (o) =>
      'Через сервер идёт только ' +
      o +
      ', остальной трафик компьютера — напрямую. Если ' +
      o +
      ' уже открыт, перезапустите его: старые соединения он держит долго.',
  },
  DAY_NAMES = ['Пн', 'Вт', 'Ср', 'Чт', 'Пт', 'Сб', 'Вс'];
function fmtUptime(o) {
  const l = Math.max(0, Math.floor(o / 1000)),
    D = (W) => String(W).padStart(2, '0');
  return D(Math.floor(l / 3600)) + ':' + D(Math.floor((l % 3600) / 60)) + ':' + D(l % 60);
}
function fmtDur(o) {
  const l = Math.round((o || 0) / 60);
  if (l < 60) return l + ' мин';
  const D = Math.floor(l / 60);
  return l % 60 ? D + ' ч ' + (l % 60) + ' мин' : D + ' ч';
}
function fmtAgo(o) {
  if (!o) return '';
  const date = new Date(o),
    date2 = new Date(),
    W = Math.floor((date2 - date) / 60000),
    J = date.toLocaleTimeString('ru-RU', {
      hour: '2-digit',
      minute: '2-digit',
    });
  if (W < 1) return 'только что';
  if (W < 60) return W + ' мин назад';
  const z = (n) => new Date(n.getFullYear(), n.getMonth(), n.getDate()).getTime(),
    P = Math.round((z(date2) - z(date)) / 86400000);
  if (P === 0) return 'сегодня в ' + J;
  if (P === 1) return 'вчера в ' + J;
  if (P < 7) return P + ' дн. назад';
  return date.toLocaleDateString('ru-RU', {
    day: 'numeric',
    month: 'short',
    ...(date.getFullYear() !== date2.getFullYear()
      ? {
          year: 'numeric',
        }
      : {}),
  });
}
const fmtDate = (o) =>
    new Date(o).toLocaleDateString('ru-RU', {
      day: 'numeric',
      month: 'short',
    }),
  hue = (o) => [...o].reduce((l, D) => (l * 31 + D.charCodeAt(0)) % 360, 7),
  initials = (o) =>
    o
      .replace(/[^A-Za-zА-Яа-яЁё0-9 ]/g, ' ')
      .split(/\s+/)
      .filter(Boolean)
      .slice(0, 2)
      .map((l) => l[0])
      .join('')
      .toUpperCase();
function cover(o, l = '') {
  const D = o.art || {},
    W = h('div', {
      class: ['gb-cover', l],
      style: {
        '--h': hue(o.id),
      },
    }),
    gbIniElement = h(
      'span',
      {
        class: 'gb-ini',
      },
      initials(o.name)
    );
  if (D.cover)
    W.append(
      gbIniElement,
      h('img', {
        class: 'gb-art',
        src: D.cover,
        alt: '',
        loading: 'lazy',
      })
    );
  else {
    if (D.hero)
      W.append(
        gbIniElement,
        h('img', {
          class: 'gb-art blur',
          src: D.hero,
          alt: '',
          loading: 'lazy',
        }),
        h('img', {
          class: 'gb-art wide',
          src: D.hero,
          alt: '',
          loading: 'lazy',
        })
      );
    else {
      if (D.icon)
        W.append(
          h('img', {
            class: 'gb-icon',
            src: D.icon,
            alt: '',
          }),
          h(
            'span',
            {
              class: 'gb-cover-name',
            },
            o.name
          )
        );
      else W.append(gbIniElement);
    }
  }
  return W;
}
export default {
  async mount(root, { navigate: navigate }) {
    let D = await gb('state'),
      W = 'home',
      J = [];
    const z = [];
    let P = null,
      n = null,
      j = D.gamePing || {},
      g = null,
      m = 'all',
      x = '',
      X = null,
      F = null,
      U = null,
      f = 0,
      i = null,
      s = null,
      M = null,
      I = false;
    const u = (pU) => D.games.find((pf) => pf.id === pU),
      q = (pU) => D.hidden.includes(pU.id),
      y = (pU) => D.pinned.includes(pU.id),
      H = (pU) => pU.source === 'apps',
      c = (pU) => (SOURCE_NAME[pU.source] ? pU.source : 'other'),
      Q = (pU) => ({
        color: 'var(--info)',
        height: pU,
        raw: J,
        times: z,
        label: 'Пинг до сервера',
        fmt: (pf) => pf + ' мс',
        nullText: 'нет ответа',
      }),
      r = () => {
        for (let pU = J.length - 1; pU >= 0; pU--) if (J[pU] != null) return J[pU];
        return null;
      },
      K = () => {
        const pU = J.slice(-30);
        return pU.length < 3
          ? null
          : Math.round((pU.filter((pf) => pf == null).length / pU.length) * 100);
      },
      Z = (pU) =>
        D.status.state === 'connected' &&
        !!D.status.outbound &&
        (D.mode === 'vpn' || D.boost.includes(pU)),
      Y = (pU) =>
        guard(async () => {
          D = await gb('settings', pU);
          pX();
        }),
      G = h('span', {
        class: 'badge',
      }),
      t = h('div', {
        class: 'col',
      }),
      A = h('div'),
      gbPageElement = h('div', {
        class: 'gb-page',
      }),
      V = {
        home: h('div'),
        games: h('div'),
        stats: h('div'),
        friends: h('div'),
        pc: h('div'),
        settings: h('div'),
      };
    root.addEventListener(
      'error',
      (event) => {
        if (event.target.tagName === 'IMG') event.target.remove();
      },
      true
    );
    clear(
      root,
      pageHead(
        'rocket',
        'Game Booster',
        'Игры через ваш сервер: стабильный пинг, защита от потерь и подготовка компьютера к игре',
        [G]
      ),
      t,
      A,
      gbPageElement
    );
    function a() {
      const pU = [
        ['home', 'Ускорение', 'zap'],
        ['games', 'Игры', 'gamepad-2'],
        ['stats', 'Статистика', 'bar-chart-3'],
        ...(D.isOwner ? [['friends', 'Друзья', 'users']] : []),
        ['pc', 'Оптимизация ПК', 'cpu'],
        ['settings', 'Настройки', 'settings-2'],
      ];
      if (!pU.some(([pf]) => pf === W)) W = 'home';
      clear(A, tabs(pU, W, d));
    }
    function d(pU) {
      W = pU;
      clear(gbPageElement, V[pU]);
      if (pU === 'games') gb('refreshIfStale');
      if (pU === 'stats') p7();
      if (pU === 'friends') pD();
      if (pU === 'settings') pg();
      if (pU === 'pc') pJ.load();
      pF();
    }
    function C() {
      const state = D.status.state;
      G.className =
        'badge ' +
        (state === 'connected'
          ? 'ok'
          : state === 'error'
            ? 'danger'
            : state === 'connecting'
              ? 'warn'
              : '');
      clear(
        G,
        icon(state === 'connected' ? 'zap' : 'zap-off', 12),
        D.standalone ? 'Отдельная программа' : STATE_TITLE[state]
      );
    }
    function L() {
      const pU = [],
        pf = (pi, ps, pM, ...pI) =>
          h(
            'div',
            {
              class: ['banner', pi],
            },
            icon(ps),
            h(
              'div',
              {
                class: 'grow',
              },
              pM
            ),
            ...pI
          );
      if (D.standalone)
        pU.push(
          pf(
            'warn',
            'alert-triangle',
            'Запущен отдельный Game Booster — ядром и службой сейчас управляет он. Закройте его, чтобы ускорять игры из OmniSliv (и выключите ему автозапуск: теперь всё здесь).',
            btn('Закрыть Game Booster', {
              cls: 'sm',
              icon: 'power',
              onClick: () =>
                guard(async () => {
                  D = await gb('closeStandalone');
                  pX();
                }, 'Отдельный Game Booster закрыт'),
            })
          )
        );
      else {
        if (!D.service && !D.isAdmin)
          pU.push(
            pf(
              'warn',
              'shield-alert',
              'Служба Game Booster не отвечает: без неё ядру нужны права администратора. Установите Game Booster (служба ставится вместе с ним) или перезапустите OmniSliv от администратора.',
              btn('От администратора', {
                cls: 'sm',
                icon: 'shield',
                onClick: () => gb('relaunchAdmin'),
              })
            )
          );
        else
          !D.core.available &&
            pU.push(
              pf(
                'warn',
                'package-x',
                'Нет ядра sing-box (booster-core.exe). Положите его в ' +
                  D.core.dir +
                  ' и перезапустите OmniSliv.'
              )
            );
      }
      D.imported &&
        !I &&
        pU.push(
          pf(
            '',
            'folder-input',
            'Перенесено из отдельного Game Booster: настройки, игры, статистика и обложки' +
              (D.imported.key
                ? ', ключ сервера'
                : '. Ключ сервера перенести не удалось — вставьте его заново') +
              '.',
            iconBtn('x', 'Скрыть', () => {
              I = true;
              L();
            })
          )
        );
      clear(t, pU);
      t.style.display = pU.length ? '' : 'none';
    }
    const w = {
        power: h(
          'button',
          {
            class: 'gb-power',
            title: 'Подключить / отключить',
            onClick: () => {
              const state = D.status.state;
              guard(() =>
                gb(state === 'connected' || state === 'connecting' ? 'disconnect' : 'connect')
              );
            },
          },
          icon('power', 40)
        ),
        title: h('h2', {
          class: 'gb-state',
        }),
        sub: h('div', {
          class: 'dim',
        }),
        warn: h('div', {
          class: 'gb-warn',
        }),
        server: h('div', {
          class: 'small muted row',
        }),
        mode: h('div'),
        modeHint: h('div', {
          class: 'small muted',
        }),
        metrics: h('div', {
          class: 'grid c2 gb-metrics',
        }),
        pins: h('div', {
          class: 'gb-pins',
        }),
        chips: h('div', {
          class: 'row wrap',
        }),
        chipsTitle: h('h3'),
      },
      R = h(
        'div',
        {
          class: 'card mt',
        },
        h(
          'div',
          {
            class: 'card-head',
          },
          icon('pin'),
          h('h3', 'Закреплённые игры'),
          h(
            'span',
            {
              class: 'small muted',
            },
            'клик — карточка игры, правая кнопка — меню'
          )
        ),
        w.pins
      ),
      N = px(() => pX());
    clear(
      V.home,
      h(
        'div',
        {
          class: 'gb-onboard card',
        },
        h(
          'div',
          {
            class: 'gb-onboard-icon',
          },
          icon('rocket', 34)
        ),
        h('h2', 'Подключите свой сервер'),
        h(
          'div',
          {
            class: 'dim',
          },
          'Игры пойдут через ваш сервер — так пинг стабильнее, а заблокированные сервисы работают. Вставьте ключ, который выдал сервер или друг-владелец сервера.'
        ),
        N,
        h(
          'div',
          {
            class: 'small muted',
          },
          'Свой сервер: ключ покажет команда ',
          h('code', 'sudo booster-admin show owner'),
          '.'
        ),
        h(
          'div',
          {
            class: 'row',
          },
          btn('Мастер настройки', {
            icon: 'wand-2',
            onClick: () => pm(0),
          })
        )
      ),
      h(
        'div',
        {
          class: 'gb-home',
        },
        h(
          'div',
          {
            class: 'grid gb-top',
          },
          h(
            'div',
            {
              class: 'card gb-hero',
            },
            w.power,
            h(
              'div',
              {
                class: 'col grow',
                style: {
                  gap: '6px',
                },
              },
              w.title,
              w.sub,
              w.warn,
              w.server,
              h(
                'div',
                {
                  class: 'row wrap mt-s',
                },
                w.mode
              ),
              w.modeHint
            )
          ),
          w.metrics
        ),
        R,
        h(
          'div',
          {
            class: 'card mt',
          },
          h(
            'div',
            {
              class: 'card-head',
            },
            icon('gauge'),
            w.chipsTitle
          ),
          w.chips
        )
      )
    );
    function k() {
      const gbOnboardElement = V.home.querySelector('.gb-onboard'),
        pf = V.home.querySelector('.gb-home');
      gbOnboardElement.style.display = D.profile ? 'none' : '';
      pf.style.display = D.profile ? '' : 'none';
      if (!D.profile) return;
      const pi = D.status;
      w.power.className = 'gb-power ' + pi.state;
      w.title.textContent = STATE_TITLE[pi.state];
      clear(
        w.sub,
        pi.state === 'connected'
          ? [
              PROTO_NAME[pi.outbound] || 'сервер не отвечает',
              ' · ',
              h(
                'span',
                {
                  class: 'gb-uptime mono',
                },
                fmtUptime(Date.now() - pi.since)
              ),
            ]
          : pi.state === 'error'
            ? pi.error
            : pi.state === 'idle'
              ? 'Нажмите, чтобы подключиться'
              : 'Ищем рабочий протокол…'
      );
      w.warn.textContent = pi.warning || '';
      w.warn.style.display = pi.warning ? '' : 'none';
      clear(
        w.server,
        h('span', {
          class: ['gb-dot', pi.state === 'connected' && 'ok'],
        }),
        'Сервер: ' + D.profile.name
      );
      clear(
        w.mode,
        seg(
          [
            ['games', 'Игры'],
            ['vpn', 'VPN'],
          ],
          D.mode,
          (pM) =>
            Y({
              mode: pM,
            })
        )
      );
      w.modeHint.textContent =
        D.mode === 'vpn'
          ? 'Весь трафик компьютера идёт через сервер, как в обычном VPN.'
          : 'Через сервер идут только выбранные игры. Браузер, загрузки и всё остальное работают напрямую.';
      const ps = D.pinned.map(u).filter((pM) => pM && !q(pM));
      R.style.display = ps.length ? '' : 'none';
      clear(
        w.pins,
        ps.map((pM) =>
          h(
            'div',
            {
              class: ['gb-pin-tile', D.running.includes(pM.id) && 'run'],
              title: pM.name,
              onClick: () => p4(pM.id),
              onContextmenu: (pI) => p1(pI, pM.id),
            },
            cover(pM),
            h(
              'span',
              {
                class: 'ellipsis',
              },
              pM.name
            )
          )
        )
      );
      if (D.mode === 'vpn')
        ((w.chipsTitle.textContent = 'Режим VPN'),
          clear(
            w.chips,
            h(
              'span',
              {
                class: 'small muted',
              },
              'Через сервер идут все программы. Список игр работает в режиме «Игры».'
            )
          ));
      else {
        w.chipsTitle.textContent = 'Ускоряемые игры';
        const pM = D.boost.map(u).filter(Boolean);
        clear(
          w.chips,
          pM.length
            ? [
                ...pM.map((pI) =>
                  h(
                    'span',
                    {
                      class: 'chip',
                      onClick: () => p4(pI.id),
                    },
                    h('span', {
                      class: ['gb-dot', D.running.includes(pI.id) && 'ok'],
                    }),
                    pI.name
                  )
                ),
                D.discord
                  ? h(
                      'span',
                      {
                        class: 'chip',
                      },
                      h('span', {
                        class: 'gb-dot',
                      }),
                      'Discord'
                    )
                  : null,
              ]
            : h(
                'span',
                {
                  class: 'small muted',
                },
                'Пока ничего не выбрано. Откройте вкладку «Игры» и включите ускорение для игры.'
              )
        );
      }
      B();
    }
    function B() {
      if (!D.profile) return;
      const pU = D.status.state === 'connected' && n,
        pf = r(),
        pi = pU
          ? Object.entries(n.byProcess)
              .sort((left, right) => right[1] - left[1])
              .slice(0, 3)
          : [],
        ps = (pM, pI, pu, pq) =>
          h(
            'div',
            {
              class: 'card stat',
            },
            h(
              'div',
              {
                class: 'label',
              },
              pM
            ),
            h(
              'div',
              {
                class: 'value',
              },
              pI,
              pu ? h('small', pu) : null
            ),
            pq
          );
      clear(
        w.metrics,
        ps(
          'Пинг до сервера',
          pf ?? '—',
          'мс',
          sparkline(
            J.map((pM) => pM ?? 0),
            Q()
          )
        ),
        ps(
          'Через туннель',
          P ?? '—',
          'мс',
          h(
            'div',
            {
              class: 'small muted',
            },
            'до интернета через сервер'
          )
        ),
        ps(
          'Скорость',
          pU ? speed(n.down) : '—',
          null,
          h(
            'div',
            {
              class: 'small muted',
            },
            pU ? 'отдача ' + speed(n.up) : 'нет соединений через сервер'
          )
        ),
        ps(
          'Соединений',
          pU ? n.proxied : 0,
          null,
          h(
            'div',
            {
              class: 'small muted ellipsis',
            },
            pi.length ? pi.map(([pM, pI]) => pM + ' ' + pI).join(' · ') : 'нет активных'
          )
        )
      );
    }
    const e = {
        tabs: h('div', {
          class: 'row wrap gb-filters',
        }),
        grid: h('div', {
          class: 'gb-grid',
        }),
        sort: null,
      },
      b = input({
        placeholder: 'Поиск игры…',
        cls: 'grow',
        onInput: (pU) => {
          x = pU;
          p0();
        },
      });
    e.sort = select(
      [
        ['name', 'По названию'],
        ['recent', 'Недавние'],
      ],
      D.sort,
      (pU) =>
        Y({
          sort: pU,
        })
    );
    clear(
      V.games,
      h(
        'div',
        {
          class: 'row mb',
        },
        b,
        e.sort,
        btn('Своя игра', {
          icon: 'plus',
          onClick: () =>
            guard(async () => {
              const pU = await gb('addCustom');
              if (pU) toast(pU.name + ' добавлена', 'Она будет ускоряться', 'success');
            }),
        }),
        btn('Обновить', {
          icon: 'refresh-cw',
          onClick: (event) =>
            guard(async () => {
              event.currentTarget.disabled = true;
              try {
                await gb('refresh');
              } finally {
                event.currentTarget.disabled = false;
              }
              toast('Найдено игр: ' + D.games.length);
            }),
        })
      ),
      e.tabs,
      e.grid
    );
    const T = (pU) => (y(pU) ? D.pinned.indexOf(pU.id) : Infinity),
      O = (pU, pf) =>
        T(pU) - T(pf) ||
        D.running.includes(pf.id) - D.running.includes(pU.id) ||
        (D.sort === 'recent' ? (pf.last || 0) - (pU.last || 0) : 0) ||
        pU.name.localeCompare(pf.name);
    function p0() {
      const pU = D.games.filter((pq) => !q(pq)),
        pf = {};
      for (const pq of pU) pf[c(pq)] = (pf[c(pq)] || 0) + 1;
      const pi = D.games.length - pU.length,
        ps = [
          ['all', 'Все', pU.length],
          ...(D.pinned.some(u) ? [['pinned', 'Закреплённые', pU.filter(y).length]] : []),
          ...SOURCE_ORDER.filter((py) => pf[py]).map((py) => [py, SOURCE_NAME[py], pf[py]]),
          ['boost', 'Ускоряемые', pU.filter((py) => D.boost.includes(py.id)).length],
          ...(pi ? [['hidden', 'Скрытые', pi]] : []),
        ];
      if (!ps.some(([py]) => py === m)) m = 'all';
      clear(
        e.tabs,
        ps.map(([py, pH, pQ]) =>
          h(
            'span',
            {
              class: ['chip', py === m && 'active'],
              onClick: () => {
                m = py;
                p0();
              },
            },
            pH,
            h(
              'b',
              {
                class: 'gb-count',
              },
              pQ
            )
          )
        )
      );
      e.sort.value = D.sort;
      const pM = x.trim().toLowerCase(),
        pI = D.games
          .filter((py) => {
            if (pM && !py.name.toLowerCase().includes(pM)) return false;
            if (m === 'hidden') return q(py);
            if (q(py)) return false;
            if (m === 'boost') return D.boost.includes(py.id);
            if (m === 'pinned') return y(py);
            if (m !== 'all') return c(py) === m;
            return true;
          })
          .sort(O),
        pu = pI.map((py) => {
          const pH = D.boost.includes(py.id),
            pQ = D.running.includes(py.id),
            pr = cover(py);
          pr.append(
            h(
              'div',
              {
                class: 'gb-badges',
              },
              q(py)
                ? h(
                    'span',
                    {
                      class: 'gb-b',
                    },
                    'Скрыта'
                  )
                : null,
              pQ
                ? h(
                    'span',
                    {
                      class: 'gb-b run',
                    },
                    H(py) ? 'Открыт' : 'Запущена'
                  )
                : h(
                    'span',
                    {
                      class: 'gb-b',
                    },
                    py.custom ? 'Своя игра' : H(py) ? 'Приложение' : SOURCE_NAME[py.source] || 'Запущена'
                  ),
              py.online
                ? h(
                    'span',
                    {
                      class: 'gb-b online',
                    },
                    'Онлайн'
                  )
                : null
            ),
            q(py)
              ? null
              : h(
                  'button',
                  {
                    class: ['gb-pin', y(py) && 'on'],
                    title: y(py) ? 'Открепить' : 'Закрепить наверху и на главной',
                    onClick: (event) => {
                      event.stopPropagation();
                      p2(py.id);
                    },
                  },
                  icon('pin', 14)
                ),
            h(
              'div',
              {
                class: 'gb-hover',
              },
              h('span', icon('zap', 14), 'Открыть')
            )
          );
          return h(
            'div',
            {
              class: ['gb-game', y(py) && 'pinned'],
              onContextmenu: (pK) => p1(pK, py.id),
            },
            h(
              'div',
              {
                onClick: () => p4(py.id),
              },
              pr
            ),
            h(
              'div',
              {
                class: 'gb-name ellipsis',
                title: py.last ? py.name + ' · запуск: ' + fmtAgo(py.last) : py.name,
              },
              py.name,
              D.sort === 'recent' ? h('small', py.last ? fmtAgo(py.last) : 'не запускалась') : null
            ),
            h(
              'button',
              {
                class: ['gb-boost', pH && 'on'],
                title: 'Ускорять, даже если запускать игру не отсюда',
                onClick: () =>
                  guard(async () => {
                    D = await gb('toggleBoost', py.id);
                    pX();
                  }),
              },
              icon('zap', 14),
              pH ? 'Ускоряется' : 'Ускорять'
            )
          );
        });
      (m === 'all' || m === 'other') &&
        pu.push(
          h(
            'div',
            {
              class: 'gb-game gb-add',
              onClick: () =>
                guard(async () => {
                  const py = await gb('addCustom');
                  if (py) toast(py.name + ' добавлена', 'Она будет ускоряться', 'success');
                }),
            },
            h(
              'div',
              {
                class: 'gb-cover',
              },
              h(
                'div',
                {
                  class: 'gb-plus',
                },
                icon('plus', 28),
                h('small', 'Своя игра (.exe)')
              )
            )
          )
        );
      if (!D.gamesReady && !D.games.length)
        clear(
          e.grid,
          empty(
            'loader',
            'Ищем игры…',
            'Steam, Epic Games, Rockstar, GOG, Ubisoft, EA, Battle.net, Riot, Xbox и папки с играми'
          )
        );
      else {
        if (!D.games.length)
          clear(
            e.grid,
            h(
              'div',
              {
                class: 'gb-grid-empty',
              },
              empty(
                'gamepad-2',
                'Игры не найдены',
                'Ищем игры в Steam, Epic Games, Rockstar, GOG, Ubisoft, EA, Battle.net, Riot, Xbox и в папках с играми. Если вашей игры нет — добавьте её .exe.'
              )
            ),
            pu.at(-1)
          );
        else
          clear(
            e.grid,
            pu.length > (m === 'all' || m === 'other' ? 1 : 0)
              ? pu
              : [
                  empty(
                    'search-x',
                    m === 'hidden'
                      ? 'Скрытых игр нет'
                      : m === 'pinned'
                        ? 'Закреплённых игр нет'
                        : 'Ничего не найдено'
                  ),
                  ...pu,
                ]
          );
      }
    }
    function p1(pU, pf) {
      const pi = u(pf);
      if (!pi) return;
      const ps = Z(pf),
        pM = D.running.includes(pf);
      ctxMenu(pU, [
        {
          icon: 'play',
          label: ps ? (pM ? 'Игра уже запущена' : 'Запустить игру') : 'Ускорить и запустить',
          onClick: () => !(ps && pM) && p3(pf, true),
        },
        {
          icon: 'zap',
          label: D.boost.includes(pf) ? 'Не ускорять' : 'Ускорять',
          onClick: () =>
            guard(async () => {
              D = await gb('toggleBoost', pf);
              pX();
            }),
        },
        {
          icon: 'panel-top',
          label: 'Открыть карточку игры',
          onClick: () => p4(pf),
        },
        '-',
        q(pi)
          ? null
          : {
              icon: y(pi) ? 'pin-off' : 'pin',
              label: y(pi) ? 'Открепить' : 'Закрепить',
              onClick: () => p2(pf),
            },
        pi.hasLocation
          ? {
              icon: 'folder-open',
              label: 'Открыть расположение',
              onClick: () =>
                guard(async () => {
                  const pI = await gb('openLocation', pf);
                  if (!pI.ok) throw new Error(pI.error);
                }),
            }
          : null,
        q(pi)
          ? {
              icon: 'eye',
              label: 'Показать в списке',
              onClick: () =>
                guard(async () => {
                  await gb('setHidden', pf, false);
                  toast(pi.name + ' снова в списке');
                }),
            }
          : {
              icon: 'eye-off',
              label: 'Скрыть',
              onClick: () =>
                guard(async () => {
                  await gb('setHidden', pf, true);
                  toast(pi.name + ' скрыта', 'Вернуть её можно во вкладке «Скрытые»');
                }),
            },
        pi.custom
          ? {
              icon: 'x',
              label: 'Убрать из списка',
              danger: true,
              onClick: () => guard(() => gb('removeCustom', pf)),
            }
          : null,
      ]);
    }
    async function p2(pU) {
      const pf = u(pU);
      if (!pf) return;
      const pi = !y(pf);
      await guard(() => gb('setPinned', pU, pi));
      toast(
        pi ? pf.name + ' закреплена' : pf.name + ' откреплена',
        pi ? 'Она первая в списке, на вкладке «Ускорение» и в меню трея' : ''
      );
    }
    async function p3(pU, pf = true) {
      if (X) return;
      if (!D.profile)
        return toast('Нет ключа сервера', 'Сначала добавьте ключ на вкладке «Ускорение»', 'warning');
      const pi = u(pU)?.name || pU;
      X = pU;
      F?.render();
      try {
        const ps = await gb('play', pU, {
          launch: pf,
        });
        if (!ps.ok) toast('Не получилось', ps.error || 'Не удалось запустить игру', 'error', null, 7000);
        else {
          if (ps.boostedOnly) toast('Ускорение для ' + pi + ' включено', '', 'success');
          else {
            if (ps.alreadyRunning && H(u(pU)))
              toast(
                pi + ' уже открыт',
                'Перезапустите его, чтобы через сервер пошли все соединения',
                'warning'
              );
            else {
              if (ps.alreadyRunning)
                toast(
                  pi + ' уже запущена',
                  'Новые соединения идут через сервер. Для полного эффекта перезайдите в матч.',
                  'warning'
                );
              else toast('Ускорение включено', 'Запускаю ' + pi, 'success');
            }
          }
        }
      } catch (error) {
        toast('Ошибка', errText(error), 'error');
      } finally {
        X = null;
        F?.render();
      }
    }
    function p4(pU) {
      if (!u(pU)) return;
      const pf = h('div', {
        class: 'gb-gp',
      });
      let pi = 'route';
      const ps = modal({
        title: u(pU).name,
        icon: 'gamepad-2',
        wide: true,
        body: pf,
        onClose: () => {
          F = null;
        },
      });
      F = {
        id: pU,
        render() {
          const pM = u(pU);
          if (!pM) {
            if (D.gamesReady) ps.close();
            return;
          }
          const pI = pM.art || {},
            pu = pI.hero || pI.cover,
            pq = D.status,
            py = Z(pM.id),
            pH = pq.state === 'connecting',
            pQ = D.running.includes(pM.id),
            pr = X === pM.id,
            pK = pM.custom ? 'Своя игра' : SOURCE_NAME[pM.source];
          let other = NOTE.other;
          if (!D.profile) other = NOTE.noProfile;
          else {
            if (D.mode === 'vpn' && pq.state === 'connected') other = NOTE.vpn;
            else {
              if (pQ && py) other = NOTE.running;
              else {
                if (H(pM)) other = NOTE.app(pM.name);
                else {
                  if (pM.source === 'steam') other = NOTE.steam;
                  else {
                    if (SOURCE_NAME[pM.source] && pM.source !== 'other') other = NOTE.launcher(pK);
                  }
                }
              }
            }
          }
          const pY = j[pM.id],
            pG = py && pY && pY.ms != null && Date.now() - pY.at < 20000 ? pY : null;
          let pt = r(),
            pA = py && P != null && pt != null ? Math.max(1, Math.round(P - pt)) : null;
          pG && ((pt = pG.tunnel), (pA = pG.server));
          let ph = '';
          if (pG && pG.direct != null) {
            const pR = pG.direct - pG.ms;
            ph =
              pR > 0
                ? 'напрямую ~' + pG.direct + ' мс, выигрыш ' + pR + ' мс'
                : 'напрямую ~' + pG.direct + ' мс';
          } else {
            if (py && pQ && !pG)
              ph =
                pY && pY.at && pY.ms == null
                  ? 'игровой сервер не отвечает на пинг'
                  : 'ждём соединений игры…';
          }
          const pv = K(),
            pV = !D.fec
              ? 'Выключена: каждый UDP-пакет игры можно слать дважды'
              : D.fecInfo.error
                ? D.fecInfo.error
                : D.fecInfo.active && pq.state === 'connected'
                  ? 'Работает · ' +
                    (g && g.rtt != null ? g.rtt : D.fecInfo.rtt) +
                    ' мс · спасено ' +
                    (g ? g.rescued : 0)
                  : 'Включится при подключении',
            pa = (pN, pk, pB = '') =>
              h(
                'div',
                {
                  class: ['gb-node', pB],
                },
                h(
                  'div',
                  {
                    class: 'gb-node-ic',
                  },
                  icon(pN, 22)
                ),
                h(
                  'span',
                  {
                    class: 'ellipsis',
                  },
                  pk
                )
              ),
            pd = (pN, pk) =>
              h(
                'div',
                {
                  class: ['gb-link', pk && 'on'],
                },
                h('span', pN == null ? '' : pN + ' мс')
              ),
            pC = D.profile ? D.profile.name : 'Сервер',
            pL = H(pM) ? 'Серверы ' + pM.name : 'Игровой сервер',
            pw = (pN, pk, pB, pe) =>
              h(
                'div',
                {
                  class: 'card stat',
                  title: pe,
                },
                h(
                  'div',
                  {
                    class: 'label',
                  },
                  pN
                ),
                h(
                  'div',
                  {
                    class: 'value',
                  },
                  pk
                ),
                h(
                  'div',
                  {
                    class: 'small muted ellipsis',
                  },
                  pB || '\xA0'
                )
              );
          clear(
            pf,
            h(
              'div',
              {
                class: 'gb-gp-hero',
                style: {
                  '--h': hue(pM.id),
                },
              },
              pu
                ? h('img', {
                    src: pu,
                    alt: '',
                  })
                : pI.icon
                  ? h('img', {
                      class: 'gb-icon',
                      src: pI.icon,
                      alt: '',
                    })
                  : h(
                      'span',
                      {
                        class: 'gb-ini',
                      },
                      initials(pM.name)
                    ),
              h(
                'div',
                {
                  class: 'gb-gp-meta',
                },
                h(
                  'div',
                  {
                    class: 'row wrap',
                  },
                  pK
                    ? h(
                        'span',
                        {
                          class: 'badge',
                        },
                        pK
                      )
                    : null,
                  pM.online
                    ? h(
                        'span',
                        {
                          class: 'badge accent',
                        },
                        'Онлайн'
                      )
                    : null,
                  pQ
                    ? h(
                        'span',
                        {
                          class: 'badge ok',
                        },
                        H(pM) ? 'Сейчас открыт' : 'Сейчас запущена'
                      )
                    : h(
                        'span',
                        {
                          class: 'badge',
                        },
                        pM.last ? 'Последний запуск: ' + fmtAgo(pM.last) : 'Ещё не запускалась'
                      )
                ),
                h(
                  'div',
                  {
                    class: 'row mt-s',
                  },
                  btn(
                    pr
                      ? 'Запуск…'
                      : py
                        ? pQ
                          ? 'Игра запущена'
                          : 'Запустить игру'
                        : 'Ускорить и запустить',
                    {
                      cls: 'primary lg',
                      icon: 'play',
                      disabled: pr || pH || (py && pQ),
                      onClick: () => p3(pM.id, true),
                    }
                  ),
                  btn(pH ? 'Подключение…' : py ? 'Отключить' : 'Только ускорить', {
                    cls: ['lg', py && 'danger'].filter(Boolean).join(' '),
                    icon: py ? 'zap-off' : 'zap',
                    disabled: pH || pr,
                    onClick: () => (py ? guard(() => gb('disconnect')) : p3(pM.id, false)),
                  }),
                  q(pM)
                    ? null
                    : iconBtn(
                        y(pM) ? 'pin-off' : 'pin',
                        y(pM) ? 'Открепить' : 'Закрепить',
                        () => p2(pM.id),
                        ''
                      ),
                  pM.hasLocation
                    ? iconBtn(
                        'folder-open',
                        'Открыть расположение',
                        () => guard(() => gb('openLocation', pM.id)),
                        ''
                      )
                    : null
                ),
                h(
                  'div',
                  {
                    class: 'mono small gb-gp-timer',
                  },
                  py ? 'В игре через сервер ' + fmtUptime(Date.now() - pq.since) : ''
                )
              )
            ),
            h(
              'div',
              {
                class: 'banner mt',
              },
              icon('info'),
              h('div', other)
            ),
            h(
              'div',
              {
                class: 'grid c3 mt',
              },
              pw(
                pG ? 'Пинг до игры' : 'Примерный пинг',
                pG
                  ? pG.ms + ' мс'
                  : py && pA != null && pt != null
                    ? pt + pA + ' мс'
                    : pt != null
                      ? pt + ' мс'
                      : '—',
                ph,
                pG
                  ? 'ПК → сервер и сервер → игровой сервер: замер до адресов, с которыми сейчас работает игра'
                  : 'Пинг до сервера и от него до интернета. Пинг до самого игрового сервера появится, когда игра подключится к матчу'
              ),
              pw(
                'Потери',
                pv == null ? '—' : pv + '%',
                py && D.fec && g && g.rescued
                  ? 'защита спасла ' + g.rescued + ' пак.'
                  : 'за последнюю минуту'
              ),
              pw('Защита от потерь', D.fec ? (D.fecInfo.error ? 'Ошибка' : 'Вкл.') : 'Выкл.', pV, pV)
            ),
            h(
              'div',
              {
                class: 'card mt',
              },
              h(
                'div',
                {
                  class: 'card-head',
                },
                seg(
                  [
                    ['route', 'Маршрут'],
                    ['history', 'Пинг за 2 минуты'],
                  ],
                  pi,
                  (pN) => {
                    pi = pN;
                    F.render();
                  }
                ),
                h(
                  'div',
                  {
                    class: 'actions',
                  },
                  h(
                    'span',
                    {
                      class: 'small muted',
                    },
                    py
                      ? 'Ваш ПК → ' + pC + ' → игровой сервер'
                      : 'Ускорение выключено — ' + (H(pM) ? pM.name : 'игра') + ' идёт напрямую'
                  )
                )
              ),
              pi === 'route'
                ? h(
                    'div',
                    {
                      class: 'gb-route',
                    },
                    pa('monitor', 'ПК'),
                    pd(pt, py),
                    pa('server', pC, py ? 'srv' : 'idle'),
                    pd(pA, py),
                    pa('gamepad-2', pL)
                  )
                : h(
                    'div',
                    {
                      class: 'gb-history',
                    },
                    sparkline(
                      J.map((pN) => pN ?? 0),
                      Q(90)
                    ),
                    h(
                      'div',
                      {
                        class: 'small muted',
                      },
                      'мин ' +
                        (Math.min(...J.filter((pN) => pN != null), Infinity) === Infinity
                          ? '—'
                          : Math.min(...J.filter((pN) => pN != null))) +
                        ' мс · макс ' +
                        (J.some((pN) => pN != null) ? Math.max(...J.filter((pN) => pN != null)) : '—') +
                        ' мс'
                    )
                  )
            ),
            h(
              'div',
              {
                class: 'row wrap mt',
              },
              h(
                'span',
                {
                  class: 'small muted',
                },
                'Протокол:'
              ),
              seg(
                [
                  ['auto', 'Авто'],
                  ['hy2', 'Hysteria2'],
                  ['reality', 'Reality'],
                ],
                D.protocol,
                (pN) =>
                  Y({
                    protocol: pN,
                  })
              ),
              h(
                'span',
                {
                  class: 'small muted',
                },
                pq.state === 'connected'
                  ? PROTO_NAME[pq.outbound] || 'сервер не отвечает'
                  : 'Reality — если провайдер режет UDP'
              ),
              h('div', {
                class: 'grow',
              }),
              h(
                'span',
                {
                  class: 'small muted',
                },
                pq.state === 'connected' && n
                  ? '↓ ' + speed(n.down) + ' · ↑ ' + speed(n.up) + ' · соединений ' + n.proxied
                  : 'нет соединений через сервер'
              )
            )
          );
        },
      };
      F.render();
    }
    const p5 = {
      title: h('h2', {
        style: {
          margin: 0,
        },
      }),
      range: h('span', {
        class: 'muted',
      }),
      tiles: h('div', {
        class: 'grid c3',
      }),
      days: h('div', {
        class: 'gb-days',
      }),
      top: h('div', {
        class: 'col',
      }),
      next: null,
    };
    p5.next = iconBtn(
      'chevron-right',
      'Следующая неделя',
      () => {
        f = Math.max(0, f - 1);
        p7();
      },
      ''
    );
    clear(
      V.stats,
      h(
        'div',
        {
          class: 'row mb',
        },
        iconBtn(
          'chevron-left',
          'Предыдущая неделя',
          () => {
            f = Math.min(52, f + 1);
            p7();
          },
          ''
        ),
        p5.title,
        p5.next,
        p5.range
      ),
      p5.tiles,
      h(
        'div',
        {
          class: 'grid c2 mt',
        },
        h(
          'div',
          {
            class: 'card',
          },
          h(
            'div',
            {
              class: 'card-head',
            },
            icon('calendar-days'),
            h('h3', 'По дням'),
            h(
              'div',
              {
                class: 'actions small muted row',
              },
              h('span', {
                class: 'gb-legend play',
              }),
              'в играх',
              h('span', {
                class: 'gb-legend boost',
              }),
              'с ускорением'
            )
          ),
          p5.days
        ),
        h(
          'div',
          {
            class: 'card',
          },
          h(
            'div',
            {
              class: 'card-head',
            },
            icon('trophy'),
            h('h3', 'Больше всего играли')
          ),
          p5.top
        )
      )
    );
    function p6(pU) {
      const pf = pU.gain == null ? '—' : pU.gain > 0 ? '−' + pU.gain + ' мс' : -pU.gain + ' мс';
      return [
        ['Время в играх', fmtDur(pU.play), ''],
        [
          'С ускорением',
          fmtDur(pU.boost),
          pU.play ? Math.round((pU.boost / pU.play) * 100) + '% времени' : '',
        ],
        ['Средний пинг', pU.ping == null ? '—' : pU.ping + ' мс', 'до игрового сервера'],
        [
          'Выигрыш',
          pf,
          pU.gain == null
            ? 'нет замеров напрямую'
            : pU.gain > 0
              ? 'быстрее, чем напрямую'
              : 'напрямую было не хуже',
        ],
        ['Через сервер', bytes(pU.bytes), 'трафик игр'],
        ['Спасено пакетов', String(pU.rescued || 0), 'защитой от потерь'],
      ];
    }
    async function p7() {
      const pU = await gb('week', f);
      p5.title.textContent = f === 0 ? 'Эта неделя' : f === 1 ? 'Прошлая неделя' : f + ' нед. назад';
      p5.range.textContent = fmtDate(pU.from) + ' – ' + fmtDate(pU.to);
      p5.next.disabled = f === 0;
      clear(
        p5.tiles,
        p6(pU).map(([pu, pq, py]) =>
          h(
            'div',
            {
              class: 'card stat',
            },
            h(
              'div',
              {
                class: 'label',
              },
              pu
            ),
            h(
              'div',
              {
                class: 'value',
              },
              pq
            ),
            h(
              'div',
              {
                class: 'small muted',
              },
              py || '\xA0'
            )
          )
        )
      );
      const pf = Math.max(3600, ...pU.days.map((pu) => pu.play)),
        pi = new Date(),
        ps =
          pi.getFullYear() +
          '-' +
          String(pi.getMonth() + 1).padStart(2, '0') +
          '-' +
          String(pi.getDate()).padStart(2, '0');
      clear(
        p5.days,
        pU.days.map((pu, pq) =>
          h(
            'div',
            {
              class: ['gb-day', pu.date === ps && 'today'],
              title: DAY_NAMES[pq] + ': ' + fmtDur(pu.play) + ', с ускорением ' + fmtDur(pu.boost),
            },
            h(
              'span',
              {
                class: 'tiny muted',
              },
              pu.play >= 60 ? fmtDur(pu.play) : ''
            ),
            h(
              'div',
              {
                class: 'gb-day-col',
              },
              h(
                'i',
                {
                  class: 'play',
                  style: {
                    height: (pu.play / pf) * 100 + '%',
                  },
                },
                h('i', {
                  class: 'boost',
                  style: {
                    height: (pu.play ? (pu.boost / pu.play) * 100 : 0) + '%',
                  },
                })
              )
            ),
            h(
              'span',
              {
                class: 'small',
              },
              DAY_NAMES[pq]
            )
          )
        )
      );
      const pM = pU.top.filter((pu) => pu.play >= 60),
        pI = Math.max(1, ...pM.map((pu) => pu.play));
      clear(
        p5.top,
        pM.length
          ? pM.map((pu) => {
              const pq = u(pu.id),
                py = pq ? pq.name : pu.name;
              return h(
                'div',
                {
                  class: 'gb-top-row',
                  onClick: () => pq && p4(pu.id),
                },
                pq
                  ? cover(pq, 'sm')
                  : h(
                      'div',
                      {
                        class: 'gb-cover sm',
                        style: {
                          '--h': hue(pu.id),
                        },
                      },
                      h(
                        'span',
                        {
                          class: 'gb-ini',
                        },
                        initials(py)
                      )
                    ),
                h(
                  'div',
                  {
                    class: 'grow col',
                    style: {
                      gap: '4px',
                    },
                  },
                  h(
                    'b',
                    {
                      class: 'ellipsis',
                    },
                    py
                  ),
                  h(
                    'div',
                    {
                      class: 'gb-top-bar',
                    },
                    h('i', {
                      style: {
                        width: (pu.play / pI) * 100 + '%',
                      },
                    }),
                    h('i', {
                      class: 'boost',
                      style: {
                        width: (pu.boost / pI) * 100 + '%',
                      },
                    })
                  )
                ),
                h(
                  'div',
                  {
                    class: 'gb-top-num',
                  },
                  fmtDur(pu.play),
                  h('small', pu.ping != null ? pu.ping + ' мс' : pu.boost ? '' : 'без ускорения')
                )
              );
            })
          : empty(
              'bar-chart-3',
              'За эту неделю игр не было',
              'Статистика собирается, пока OmniSliv открыт или свёрнут в трей.'
            )
      );
    }
    const p8 = {
        server: h('span', {
          class: 'small muted',
        }),
        list: h('div', {
          class: 'col',
        }),
        token: h('div'),
        main: h('div'),
      },
      p9 = input({
        placeholder: 'Имя друга (латиница)',
        cls: 'grow',
        onEnter: () => pp.click(),
      }),
      pp = btn('Создать ключ', {
        cls: 'primary',
        icon: 'user-plus',
        onClick: async () => {
          const pU = p9.value.trim();
          if (!/^[A-Za-z0-9_.-]{1,32}$/.test(pU))
            return toast('Неверное имя', 'Латиница, цифры и _ . - (до 32 символов)', 'warning');
          pp.disabled = true;
          try {
            const pf = await gb('friendAdd', pU);
            if (!pf.ok) return toast('Ошибка', pf.error, 'error');
            p9.value = '';
            toast('Ключ для «' + pU + '» скопирован', 'Отправьте его другу', 'success');
            pD();
          } finally {
            pp.disabled = false;
          }
        },
      }),
      pE = input({
        placeholder: 'Код администратора',
        cls: 'grow mono',
      }),
      po = h('div', {
        class: 'small',
        style: {
          color: 'var(--danger)',
        },
      });
    clear(
      p8.token,
      h(
        'div',
        {
          class: 'card col',
          style: {
            maxWidth: '620px',
          },
        },
        h('h3', 'Код администратора'),
        h(
          'div',
          {
            class: 'dim',
          },
          'Чтобы раздавать ключи друзьям, нужен код администратора сервера. На сервере его покажет команда ',
          h('code', 'sudo booster-admin admin-token'),
          '.'
        ),
        h(
          'div',
          {
            class: 'row',
          },
          pE,
          btn('Сохранить', {
            cls: 'primary',
            onClick: async () => {
              po.textContent = '';
              const pU = await gb('friendToken', pE.value);
              if (!pU.ok) return void (po.textContent = pU.error || 'Код не подошёл');
              pE.value = '';
              pD();
            },
          })
        ),
        po
      )
    );
    clear(
      p8.main,
      h(
        'div',
        {
          class: 'card',
        },
        h(
          'div',
          {
            class: 'card-head',
          },
          icon('user-plus'),
          h('h3', 'Новый ключ'),
          h(
            'div',
            {
              class: 'actions',
            },
            p8.server
          )
        ),
        h(
          'div',
          {
            class: 'row',
          },
          p9,
          pp
        ),
        h(
          'div',
          {
            class: 'small muted mt-s',
          },
          'Ключ сразу попадёт в буфер обмена — его остаётся только отправить другу. В интерфейсе ключи не показываются.'
        )
      ),
      h(
        'div',
        {
          class: 'card mt',
        },
        h(
          'div',
          {
            class: 'card-head',
          },
          icon('users'),
          h('h3', 'Ключи на сервере'),
          h(
            'div',
            {
              class: 'actions',
            },
            btn('Обновить', {
              cls: 'sm',
              icon: 'refresh-cw',
              onClick: () => pD(),
            })
          )
        ),
        p8.list
      )
    );
    clear(V.friends, p8.token, p8.main);
    let pl = false;
    async function pD() {
      if (pl) return;
      pl = true;
      if (!i)
        clear(
          p8.list,
          h(
            'div',
            {
              class: 'empty',
            },
            h('span', {
              class: 'spinner',
            }),
            'Подключаюсь к серверу…'
          )
        );
      try {
        const pU = await gb('friends');
        p8.token.style.display = pU.needToken ? '' : 'none';
        p8.main.style.display = pU.needToken ? 'none' : '';
        i = pU.ok
          ? {
              users: pU.users,
            }
          : {
              error: pU.error || 'Нет ответа от сервера',
            };
        if (!pU.needToken) pW();
      } finally {
        pl = false;
      }
    }
    function pW() {
      const pU = D.server && D.server.load;
      p8.server.textContent =
        pU && pU.cpu != null
          ? 'сервер: процессор ' +
            pU.cpu +
            '% · ↓ ' +
            (pU.rx ?? '—') +
            ' · ↑ ' +
            (pU.tx ?? '—') +
            ' Мбит/с'
          : '';
      if (!i) return;
      if (i.error)
        return clear(
          p8.list,
          empty(
            'server-off',
            'Сервер недоступен',
            i.error,
            btn('Повторить', {
              onClick: pD,
            })
          )
        );
      const pf = [...i.users].sort((pi, ps) =>
        pi.name === 'owner'
          ? -1
          : ps.name === 'owner'
            ? 1
            : ps.online - pi.online || pi.name.localeCompare(ps.name)
      );
      clear(
        p8.list,
        h(
          'div',
          {
            class: 'small muted',
          },
          'Ключей: ' + pf.length + ' · сейчас в сети: ' + pf.filter((pi) => pi.online).length
        ),
        pf.map((pi) => {
          const ps = pi.name === 'owner',
            pM = pi.online
              ? 'в сети' + (pi.connections ? ' · соединений: ' + pi.connections : '')
              : pi.lastSeen
                ? 'был в сети ' + fmtAgo(pi.lastSeen * 1000)
                : 'ещё не подключался';
          return h(
            'div',
            {
              class: 'gb-friend',
            },
            h('span', {
              class: ['gb-dot', pi.online && 'ok'],
            }),
            h(
              'div',
              {
                class: 'grow col',
                style: {
                  gap: '2px',
                },
              },
              h('b', ps ? 'Вы (owner)' : pi.name),
              h(
                'span',
                {
                  class: 'small muted',
                },
                pM,
                pi.created ? ' · ключ с ' + new Date(pi.created).toLocaleDateString('ru-RU') : ''
              )
            ),
            h(
              'div',
              {
                class: 'gb-top-num',
              },
              bytes((pi.month?.up || 0) + (pi.month?.down || 0)),
              h('small', 'за месяц')
            ),
            btn('Скопировать ключ', {
              cls: 'sm',
              icon: 'copy',
              onClick: () =>
                guard(async () => {
                  const pI = await gb('friendCopy', pi.name);
                  if (!pI.ok) throw new Error(pI.error);
                  toast('Ключ скопирован в буфер обмена', '', 'success');
                }),
            }),
            ps
              ? h('span', {
                  style: {
                    width: '92px',
                  },
                })
              : btn('Отозвать', {
                  cls: 'sm ghost danger',
                  onClick: async () => {
                    if (
                      !(await confirmDialog(
                        'Отозвать ключ «' + pi.name + '»? Друг сразу потеряет доступ к серверу.',
                        {
                          danger: true,
                          ok: 'Отозвать',
                        }
                      ))
                    )
                      return;
                    const pI = await gb('friendRemove', pi.name);
                    toast(
                      pI.ok ? 'Ключ «' + pi.name + '» отозван' : 'Ошибка',
                      pI.ok ? '' : pI.error,
                      pI.ok ? 'success' : 'error'
                    );
                    if (pI.ok) pD();
                  },
                })
          );
        })
      );
    }
    const pJ = pcOptimizer(
        V.pc,
        () => D,
        (pU) => Y(pU)
      ),
      pz = {
        key: h('div', {
          class: 'col',
        }),
        proto: h('div', {
          class: 'col',
        }),
        toggles: h('div', {
          class: 'col',
        }),
        diag: h('div', {
          class: 'col',
        }),
        about: h('div'),
      },
      gbLogsElement = h('pre', {
        class: 'term gb-logs',
      });
    clear(
      V.settings,
      h(
        'div',
        {
          class: 'grid c2',
        },
        h(
          'div',
          {
            class: 'card',
          },
          h(
            'div',
            {
              class: 'card-head',
            },
            icon('key-round'),
            h('h3', 'Ключ сервера')
          ),
          pz.key
        ),
        h(
          'div',
          {
            class: 'card',
          },
          h(
            'div',
            {
              class: 'card-head',
            },
            icon('radio-tower'),
            h('h3', 'Протокол')
          ),
          pz.proto
        ),
        h(
          'div',
          {
            class: 'card',
          },
          h(
            'div',
            {
              class: 'card-head',
            },
            icon('sliders-horizontal'),
            h('h3', 'Поведение')
          ),
          pz.toggles
        ),
        h(
          'div',
          {
            class: 'card',
          },
          h(
            'div',
            {
              class: 'card-head',
            },
            icon('stethoscope'),
            h('h3', 'Проверка связи'),
            h(
              'div',
              {
                class: 'actions',
              },
              btn('Мастер', {
                cls: 'sm',
                icon: 'wand-2',
                onClick: () => pm(D.profile ? 1 : 0),
              })
            )
          ),
          pz.diag
        )
      ),
      h(
        'div',
        {
          class: 'card mt',
        },
        h(
          'div',
          {
            class: 'card-head',
          },
          icon('info'),
          h('h3', 'О компонентах')
        ),
        pz.about
      ),
      h(
        'div',
        {
          class: 'card mt',
        },
        h(
          'div',
          {
            class: 'card-head',
          },
          icon('scroll-text'),
          h('h3', 'Журнал ядра'),
          h(
            'div',
            {
              class: 'actions',
            },
            btn('Открыть файл', {
              cls: 'sm',
              icon: 'file-text',
              onClick: () => gb('logsOpen'),
            }),
            btn('Папка', {
              cls: 'sm',
              icon: 'folder-open',
              onClick: () => gb('logsFolder'),
            }),
            btn('Копировать', {
              cls: 'sm',
              icon: 'copy',
              onClick: () => copy(gbLogsElement.textContent, 'Журнал скопирован'),
            })
          )
        ),
        gbLogsElement
      )
    );
    function pn() {
      const pU = px(() => pX(), true);
      clear(
        pz.key,
        kv(
          'Сервер',
          D.profile ? D.profile.name : 'ключ не добавлен',
          'Адрес',
          D.profile ? 'скрыт' : '—'
        ),
        pU,
        h(
          'div',
          {
            class: 'row',
          },
          btn('Удалить ключ', {
            cls: 'sm ghost danger',
            icon: 'trash-2',
            disabled: !D.profile,
            onClick: async () => {
              if (
                await confirmDialog('Удалить ключ сервера с этого компьютера?', {
                  danger: true,
                  ok: 'Удалить',
                })
              )
                guard(() => gb('profileRemove'));
            },
          })
        )
      );
      clear(
        pz.proto,
        seg(
          [
            ['auto', 'Авто'],
            ['hy2', 'Hysteria2'],
            ['reality', 'Reality'],
          ],
          D.protocol,
          (pi) =>
            Y({
              protocol: pi,
            })
        ),
        h(
          'div',
          {
            class: 'small muted',
          },
          PROTO_HINT[D.protocol]
        ),
        h(
          'div',
          {
            class: 'small muted',
          },
          'Сработавший протокол запоминается: в режиме «Авто» с него и начнём в следующий раз.'
        )
      );
      const pf = (pi, ps, pM) =>
        h(
          'label',
          {
            class: 'gb-toggle',
          },
          h(
            'div',
            {
              class: 'grow',
            },
            h('div', pi),
            h(
              'div',
              {
                class: 'small muted',
              },
              ps
            )
          ),
          toggle(!!D[pM], (pI) =>
            Y({
              [pM]: pI,
            })
          )
        );
      clear(
        pz.toggles,
        pf(
          'Подключаться сам',
          'Когда запущена ускоряемая игра — подключиться, а когда она закроется — отключиться',
          'autoConnect'
        ),
        pf(
          'Защита от потерь',
          D.fec && D.fecInfo.error
            ? D.fecInfo.error
            : 'Каждый UDP-пакет игры идёт дважды по отдельному каналу: помогает на Wi-Fi и мобильном интернете, трафика вдвое больше',
          'fec'
        ),
        pf('Discord через сервер', 'Голосовой чат пойдёт тем же путём, что и игра', 'discord'),
        pf(
          'Оптимизация ПК при запуске игры',
          'План питания, закрытие выбранных программ и очистка памяти — и возврат как было, когда игра закроется (вкладка «Оптимизация ПК»)',
          'optimizePc'
        )
      );
      pS();
      clear(
        pz.about,
        kv(
          'Ядро sing-box',
          D.core.version || 'не найдено',
          'Папка ядра',
          D.core.dir,
          'Служба Game Booster',
          D.service
            ? 'работает'
            : D.isAdmin
              ? 'не отвечает (OmniSliv запущен от администратора — ядро запустится напрямую)'
              : 'не отвечает',
          'Игр найдено',
          String(D.games.length),
          'Отдельный Game Booster',
          D.standalone ? 'запущен' : 'не запущен'
        )
      );
    }
    function pS() {
      if (!s)
        return clear(
          pz.diag,
          h(
            'div',
            {
              class: 'dim',
            },
            'Проверим весь путь: служба → сервер → протоколы → функции сервера → защита от потерь. Займёт до 15 секунд.'
          ),
          h(
            'div',
            {
              class: 'row',
            },
            btn('Проверить связь', {
              cls: 'primary',
              icon: 'activity',
              disabled: !D.profile,
              onClick: pj,
            })
          )
        );
      clear(
        pz.diag,
        diagView(s.running ? null : s.result),
        s.running
          ? null
          : h(
              'div',
              {
                class: 'row',
              },
              btn('Проверить ещё раз', {
                cls: 'sm',
                icon: 'refresh-cw',
                onClick: pj,
              })
            )
      );
    }
    async function pj() {
      s = {
        running: true,
      };
      pS();
      try {
        s = {
          running: false,
          result: await gb('diag'),
        };
      } catch (error) {
        s = {
          running: false,
          result: {
            error: errText(error),
            checks: {},
          },
        };
      }
      pS();
      return s.result;
    }
    async function pg() {
      gbLogsElement.textContent =
        (await gb('logs')) || 'Пусто. Журнал появится после первого подключения.';
      gbLogsElement.scrollTop = gbLogsElement.scrollHeight;
      M = true;
    }
    function pm(pU = 0) {
      const pf = ['Ключ', 'Проверка', 'Протокол', 'Игры'],
        pi = {
          step: Math.min(pU, D.profile ? 3 : 0),
          diag: null,
          running: false,
          proto: D.protocol,
          fec: D.fec,
          picks: new Set(D.boost),
        },
        ps = h('div', {
          class: 'gb-wz-steps',
        }),
        gbWzBodyElement = h('div', {
          class: 'gb-wz-body',
        }),
        pI = h('div', {
          class: 'small',
          style: {
            color: 'var(--danger)',
            minHeight: '18px',
          },
        }),
        pu = btn('Назад', {
          onClick: () => {
            pi.step > 0 && (pi.step--, pZ());
          },
        }),
        pq = btn('Далее', {
          cls: 'primary',
          onClick: () => pY(),
        }),
        py = btn('Пропустить', {
          cls: 'ghost',
          onClick: async () => {
            await gb('settings', {
              wizardDone: true,
            });
            pH.close();
          },
        }),
        pH = modal({
          title: 'Настройка Game Booster',
          icon: 'wand-2',
          wide: true,
          body: h(
            'div',
            {
              class: 'col',
            },
            ps,
            gbWzBodyElement,
            pI,
            h(
              'div',
              {
                class: 'row',
              },
              py,
              h('div', {
                class: 'grow',
              }),
              pu,
              pq
            )
          ),
          onClose: () => {
            U = null;
          },
        }),
        pQ = h('textarea', {
          class: 'input mono',
          rows: 4,
          placeholder: 'gb1:...',
          spellcheck: false,
        }),
        pr = () =>
          D.games
            .filter((pG) => !q(pG))
            .sort(
              (left, pt) =>
                pt.online - left.online ||
                (pt.last || 0) - (left.last || 0) ||
                left.name.localeCompare(pt.name)
            )
            .slice(0, 12);
      async function pK() {
        if (pi.running) return;
        pi.running = true;
        pi.diag = null;
        pZ();
        try {
          const pG = await gb('diag');
          pi.diag = pG;
          if (pG.recommend) pi.proto = pG.recommend;
          if (pG.checks && pG.checks.fec != null && D.wizardDone === false) pi.fec = true;
        } catch (pt) {
          pi.diag = {
            error: errText(pt),
            checks: {},
          };
        } finally {
          pi.running = false;
          if (U) pZ();
        }
      }
      function pZ() {
        clear(
          ps,
          pf.map((pG, pt) => [
            pt ? h('b') : null,
            h(
              'span',
              {
                class: [pt === pi.step && 'on', pt < pi.step && 'done'],
              },
              h('i', pt < pi.step ? '✓' : String(pt + 1)),
              pG
            ),
          ])
        );
        pI.textContent = '';
        pq.disabled = false;
        pq.querySelector('span').textContent = pi.step === 3 ? 'Готово' : 'Далее';
        pu.style.visibility =
          pi.step === 0 || (pi.step === 1 && D.profile && D.wizardDone) ? 'hidden' : '';
        pi.step === 0 &&
          clear(
            gbWzBodyElement,
            D.profile
              ? [
                  h('h2', 'Ключ сервера'),
                  h(
                    'div',
                    {
                      class: 'gb-wz-ok',
                    },
                    icon('check'),
                    'Ключ добавлен: ',
                    h('b', D.profile.name)
                  ),
                  h(
                    'div',
                    {
                      class: 'muted',
                    },
                    'Заменить ключ можно в настройках модуля.'
                  ),
                ]
              : [
                  h('h2', 'Добро пожаловать в Game Booster'),
                  h(
                    'div',
                    {
                      class: 'dim',
                    },
                    'Игры пойдут через ваш сервер — так пинг стабильнее, а заблокированные сервисы работают. Вставьте ключ, который выдал сервер или друг-владелец сервера.'
                  ),
                  pQ,
                  h(
                    'div',
                    {
                      class: 'small muted',
                    },
                    'Свой сервер: ключ покажет команда ',
                    h('code', 'sudo booster-admin show owner'),
                    '.'
                  ),
                ]
          );
        if (pi.step === 1) {
          if (!pi.diag && !pi.running) setTimeout(pK, 0);
          clear(
            gbWzBodyElement,
            h('h2', 'Проверка связи'),
            h(
              'div',
              {
                class: 'dim',
              },
              'Проверяем весь путь: служба → сервер → протоколы. Займёт до 15 секунд.'
            ),
            diagView(pi.running ? null : pi.diag),
            pi.running
              ? null
              : h(
                  'div',
                  btn('Проверить ещё раз', {
                    cls: 'sm ghost',
                    icon: 'refresh-cw',
                    onClick: pK,
                  })
                )
          );
          pq.disabled = pi.running;
        }
        if (pi.step === 2) {
          const pG = pi.diag && pi.diag.recommend,
            pt = !pi.diag || !pi.diag.checks || pi.diag.checks.fec != null,
            pA = (ph, pv, pV) =>
              h(
                'button',
                {
                  class: ['gb-wz-opt', pi.proto === ph && 'on'],
                  onClick: () => {
                    pi.proto = ph;
                    pZ();
                  },
                },
                h('b', pv, pG === ph ? h('em', 'рекомендуем') : null),
                h('small', pV)
              );
          clear(
            gbWzBodyElement,
            h('h2', 'Протокол'),
            h(
              'div',
              {
                class: 'grid c3',
              },
              pA('auto', 'Авто', 'Hysteria2, а если UDP режут — Reality'),
              pA('hy2', 'Hysteria2', 'UDP, минимальная задержка'),
              pA('reality', 'Reality', 'TCP под видом HTTPS — если UDP блокируют')
            ),
            h(
              'label',
              {
                class: 'gb-toggle mt',
              },
              h(
                'div',
                {
                  class: 'grow',
                },
                h('div', 'Защита от потерь'),
                h(
                  'div',
                  {
                    class: 'small muted',
                  },
                  pt
                    ? 'Каждый UDP-пакет игры идёт дважды: если один потеряется, дойдёт второй. Помогает на Wi-Fi и мобильном интернете, трафика вдвое больше.'
                    : 'Сейчас недоступна: сервер не ответил на канале защиты. Включите, когда обновите сервер.'
                )
              ),
              toggle(pi.fec, (ph) => {
                pi.fec = ph;
              })
            )
          );
        }
        if (pi.step === 3) {
          const ph = pr();
          clear(
            gbWzBodyElement,
            h('h2', 'Какие игры ускорять?'),
            h(
              'div',
              {
                class: 'dim',
              },
              'Через сервер пойдут только они. Список можно поменять в любой момент во вкладке «Игры».'
            ),
            ph.length
              ? h(
                  'div',
                  {
                    class: 'gb-wz-games',
                  },
                  ph.map((pv) =>
                    h(
                      'button',
                      {
                        class: ['gb-wz-game', pi.picks.has(pv.id) && 'on'],
                        title: pv.name,
                        onClick: (event) => {
                          pi.picks.has(pv.id) ? pi.picks.delete(pv.id) : pi.picks.add(pv.id);
                          event.currentTarget.classList.toggle('on');
                        },
                      },
                      cover(pv),
                      h('i', icon('check', 14)),
                      h(
                        'span',
                        {
                          class: 'ellipsis',
                        },
                        pv.name
                      )
                    )
                  )
                )
              : empty('loader', 'Игры ещё ищутся…', 'Их можно выбрать потом во вкладке «Игры».')
          );
        }
      }
      async function pY() {
        if (pi.step === 0 && !D.profile) {
          const pG = pQ.value.trim();
          if (!pG) return void (pI.textContent = 'Вставьте ключ');
          try {
            D = await gb('profileSet', pG);
            pX();
          } catch (pt) {
            return void (pI.textContent = errText(pt));
          }
        }
        if (pi.step === 3) {
          await gb('settings', {
            protocol: pi.proto,
            fec: pi.fec,
            wizardDone: true,
          });
          for (const pA of pr())
            if (pi.picks.has(pA.id) !== D.boost.includes(pA.id)) D = await gb('toggleBoost', pA.id);
          pH.close();
          toast(
            'Готово!',
            pi.picks.size
              ? 'Запускайте игру — бустер включится сам'
              : 'Игры для ускорения можно выбрать во вкладке «Игры»',
            'success'
          );
          d('home');
          a();
          return;
        }
        pi.step++;
        pZ();
      }
      U = {
        draw: () => {
          if (pi.step === 3) pZ();
        },
      };
      pZ();
    }
    function px(pU, pf = false) {
      const pi = h('textarea', {
          class: 'input mono',
          rows: pf ? 2 : 4,
          placeholder: pf ? 'Новый ключ gb1:…' : 'gb1:...',
          spellcheck: false,
        }),
        ps = h('div', {
          class: 'small',
          style: {
            color: 'var(--danger)',
          },
        }),
        pM = btn(pf ? 'Заменить ключ' : 'Сохранить ключ', {
          cls: pf ? 'sm' : 'primary',
          icon: 'check',
          onClick: async () => {
            ps.textContent = '';
            try {
              D = await gb('profileSet', pi.value);
              pi.value = '';
              toast('Ключ сервера сохранён', '', 'success');
              pU();
              if (!D.wizardDone) pm(1);
            } catch (error) {
              ps.textContent = errText(error);
            }
          },
        });
      return h(
        'div',
        {
          class: 'col',
        },
        pi,
        ps,
        h(
          'div',
          {
            class: 'row',
          },
          pM
        )
      );
    }
    function pX() {
      C();
      L();
      a();
      pF();
      F?.render();
      U?.draw();
    }
    function pF() {
      if (W === 'home') k();
      if (W === 'games') p0();
      if (W === 'friends') pW();
      if (W === 'settings') pn();
      if (W === 'pc') pJ.render();
    }
    window.omni.on('gb:event', (pU, pf) => {
      if (pU === 'state') {
        const pi = D.gamesReady;
        D = pf;
        j = pf.gamePing || j;
        pX();
        if (W === 'stats' && pf.gamesReady !== pi) p7();
      } else {
        if (pU === 'status') {
          const ps = D.status.state;
          D.status = pf;
          pf.state !== 'connected' && ((n = null), (P = null));
          if (pf.state === 'error' && ps !== 'error')
            toast('Game Booster', pf.error, 'error', null, 7000);
          C();
          if (W === 'home') k();
          F?.render();
        } else {
          if (pU === 'stats') {
            n = pf;
            if (W === 'home') B();
            F?.render();
          } else {
            if (pU === 'ping') {
              J.push(pf.ms == null ? null : Math.round(pf.ms));
              z.push(Date.now());
              if (J.length > 60) J.shift();
              while (z.length > J.length) z.shift();
              if (W === 'home') B();
              F?.render();
            } else {
              if (pU === 'tunnel') {
                P = pf.ms;
                if (W === 'home') B();
              } else {
                if (pU === 'gameping') ((j = pf.games || {}), (g = pf.fec), F?.render());
                else {
                  if (pU === 'log') {
                    if (!M) return;
                    const pM =
                      gbLogsElement.scrollTop + gbLogsElement.clientHeight >=
                      gbLogsElement.scrollHeight - 4;
                    gbLogsElement.textContent += '\n' + pf;
                    if (pM) gbLogsElement.scrollTop = gbLogsElement.scrollHeight;
                  } else
                    pU === 'weekly' &&
                      toast(
                        'Итоги недели в играх',
                        fmtDur(pf.play) +
                          ', с ускорением ' +
                          fmtDur(pf.boost) +
                          ' — подробнее во вкладке «Статистика»',
                        'info',
                        () => {
                          f = 1;
                          d('stats');
                          a();
                        },
                        10000
                      );
                }
              }
            }
          }
        }
      }
    });
    setInterval(() => {
      if (!D.status.since || D.status.state !== 'connected' || !root.classList.contains('active'))
        return;
      root.querySelectorAll('.gb-uptime').forEach((pf) => {
        pf.textContent = fmtUptime(Date.now() - D.status.since);
      });
      const gbGpTimerElement = document.querySelector('.gb-gp-timer');
      if (gbGpTimerElement && F && Z(F.id))
        gbGpTimerElement.textContent = 'В игре через сервер ' + fmtUptime(Date.now() - D.status.since);
    }, 1000);
    this.open = (pU = {}) => {
      if (pU.tab && V[pU.tab]) d(pU.tab);
      if (pU.game) p4(pU.game);
    };
    pX();
    d('home');
    if (D.wizardDone === false && !D.standalone) pm(D.profile ? 1 : 0);
  },
  show(params) {
    this.open?.(params);
  },
};
function diagView(o) {
  const l = [
    'Служба Game Booster',
    'Сервер доступен',
    'Hysteria2 (UDP)',
    'Reality (TCP)',
    'Функции сервера',
    'Защита от потерь',
  ];
  let D;
  if (!o) D = l.map((S) => [S, 'wait', 'проверяю…']);
  else {
    const n = o.checks || {},
      S = (j) => j + ' мс';
    D = [
      [
        'Служба Game Booster',
        o.service && o.core ? 'ok' : 'bad',
        o.service && o.core
          ? 'работает'
          : 'не отвечает — установите Game Booster или запустите OmniSliv от администратора',
      ],
    ];
    if (o.service && o.core) {
      if ('reach' in n)
        D.push([
          'Сервер доступен',
          n.reach != null ? 'ok' : 'bad',
          n.reach != null ? S(n.reach) : 'нет ответа: сервер выключен или адрес блокируется',
        ]);
      'hy2' in n &&
        (D.push([
          'Hysteria2 (UDP)',
          n.hy2 != null ? 'ok' : 'warn',
          n.hy2 != null ? S(n.hy2) : 'нет ответа: провайдер режет UDP — подойдёт Reality',
        ]),
        D.push([
          'Reality (TCP)',
          n.reality != null ? 'ok' : n.hy2 != null ? 'warn' : 'bad',
          n.reality != null ? S(n.reality) : 'нет ответа',
        ]));
      if ('api' in n)
        D.push([
          'Функции сервера',
          n.api ? 'ok' : 'warn',
          n.api ? 'пинг до игр, друзья' : 'старая версия сервера — обновите его (install.sh)',
        ]);
      if ('fec' in n)
        D.push([
          'Защита от потерь',
          n.fec != null ? 'ok' : 'warn',
          n.fec != null ? 'доступна · ' + S(n.fec) : 'недоступна: UDP-порт закрыт или сервер старый',
        ]);
    }
  }
  const W = {
      ok: 'check',
      warn: 'alert-triangle',
      bad: 'x',
      wait: 'loader',
    },
    gbDiagElement = h(
      'div',
      {
        class: 'gb-diag',
      },
      D.map(([j, g, m]) =>
        h(
          'div',
          {
            class: ['gb-diag-row', g],
          },
          h(
            'span',
            {
              class: 'gb-diag-ic',
            },
            g === 'wait'
              ? h('span', {
                  class: 'spinner',
                })
              : icon(W[g], 14)
          ),
          h('b', j),
          h(
            'span',
            {
              class: 'dim',
            },
            m
          )
        )
      )
    );
  if (!o) return gbDiagElement;
  const z = o.checks || {};
  let P;
  if (o.standalone) P = ['warn', o.error];
  else {
    if (!(o.service && o.core))
      P = ['bad', 'Без службы или прав администратора подключиться не получится.'];
    else {
      if (o.error && !('reach' in z)) P = ['bad', o.error];
      else {
        if (o.coreFailed)
          P = [
            'bad',
            'Не запустилось ядро бустера (' +
              String(o.error)
                .replace(/^--- служебное подключение: /, '')
                .replace(/\.$/, '') +
              '). Проверьте ещё раз; если повторится — откройте журнал ядра в настройках.',
          ];
        else {
          if (o.error && z.hy2 == null && z.reality == null)
            P = [
              'bad',
              'Сервер не ответил ни по одному протоколу. Проверьте, что он включён и порты открыты.',
            ];
          else {
            if (z.hy2 != null)
              P = ['ok', 'Всё в порядке: игры пойдут через Hysteria2 — это лучший вариант для игр.'];
            else {
              if (z.reality != null)
                P = [
                  'warn',
                  'UDP до сервера не проходит, поэтому будет Reality (TCP). Играть можно, но пинг чуть выше.',
                ];
              else P = ['bad', 'Сервер не отвечает.'];
            }
          }
        }
      }
    }
  }
  return h(
    'div',
    {
      class: 'col',
    },
    gbDiagElement,
    h(
      'div',
      {
        class: ['gb-verdict', P[0]],
      },
      P[1]
    )
  );
}
function pcOptimizer(o, l, D) {
  let W = null,
    J = [];
  const z = () => settings.get().booster || {},
    bsHeroElement = h('div', {
      class: 'card bs-hero',
    }),
    n = h('div', {
      class: 'col',
    }),
    S = h('tbody'),
    j = h('div', {
      class: 'row wrap',
    }),
    g = h('div', {
      class: 'col',
    });
  let m = false;
  clear(
    o,
    bsHeroElement,
    h(
      'div',
      {
        class: 'grid c2 mt',
      },
      h(
        'div',
        {
          class: 'card',
        },
        h('h3', 'Планы электропитания'),
        n
      ),
      h(
        'div',
        {
          class: 'card col',
        },
        h('h3', 'Закрывать при ускорении'),
        j,
        h('div', {
          class: 'sep',
        }),
        h('h3', 'Вместе с игрой'),
        g
      )
    ),
    h(
      'div',
      {
        class: 'row mt mb',
      },
      h(
        'h2',
        {
          style: {
            margin: 0,
          },
        },
        'Фоновые программы'
      ),
      h(
        'span',
        {
          class: 'muted small',
        },
        'по потреблению памяти'
      ),
      h('div', {
        class: 'grow',
      }),
      btn('Обновить', {
        icon: 'refresh-cw',
        cls: 'sm',
        onClick: () => F(),
      })
    ),
    h(
      'div',
      {
        class: 'card tight',
        style: {
          padding: 0,
        },
      },
      h(
        'table',
        {
          class: 'table',
        },
        h(
          'thead',
          h(
            'tr',
            h('th', ''),
            h('th', 'Программа'),
            h(
              'th',
              {
                class: 'num',
              },
              'Память'
            ),
            h(
              'th',
              {
                class: 'num',
              },
              'ЦП'
            ),
            h('th', '')
          )
        ),
        S
      )
    )
  );
  function x() {
    if (!W) return;
    clear(
      bsHeroElement,
      h(
        'div',
        {
          class: ['bs-orb', W.boosted && 'on'],
        },
        icon('cpu', 46)
      ),
      h(
        'div',
        {
          class: 'grow',
        },
        h(
          'h2',
          {
            style: {
              fontSize: '22px',
            },
          },
          W.boosted ? 'Компьютер в игровом режиме' : 'Подготовка компьютера к игре'
        ),
        h(
          'div',
          {
            class: 'dim',
          },
          W.boosted
            ? 'С ' + new Date(W.boostedAt).toLocaleTimeString('ru-RU') + ' · ' + W.report.join(' · ')
            : 'Переключит план питания на производительный, закроет выбранные фоновые программы и освободит оперативную память.'
        ),
        h(
          'div',
          {
            class: 'row mt',
          },
          W.boosted
            ? btn('Вернуть как было', {
                icon: 'undo-2',
                cls: 'lg',
                onClick: () =>
                  guard(async () => {
                    W = await api.post('/booster/restore');
                    x();
                    X();
                  }),
              })
            : btn('Оптимизировать', {
                icon: 'zap',
                cls: 'primary lg',
                onClick: () =>
                  guard(async () => {
                    W = await api.post('/booster/boost');
                    x();
                    X();
                    F();
                  }),
              }),
          btn('Очистить память', {
            icon: 'memory-stick',
            onClick: () =>
              guard(async () => {
                const s = await api.post('/booster/trim');
                toast(
                  'Память очищена',
                  'Освобождено ' + bytes(s.freed) + ' у ' + s.trimmed + ' процессов',
                  'success'
                );
                F();
              }),
          })
        )
      )
    );
  }
  async function X() {
    const s = await api.get('/booster/plans').catch(() => []);
    clear(
      n,
      s.map((M) =>
        h(
          'div',
          {
            class: ['bs-plan', M.active && 'active'],
          },
          icon(M.active ? 'circle-check' : 'circle'),
          h(
            'span',
            {
              class: 'grow',
            },
            M.name
          ),
          M.active
            ? h(
                'span',
                {
                  class: 'badge ok',
                },
                'активен'
              )
            : btn('Включить', {
                cls: 'sm',
                onClick: () =>
                  guard(async () => {
                    await api.post('/booster/plan', {
                      guid: M.guid,
                    });
                    X();
                  }),
              })
        )
      ),
      h(
        'div',
        {
          class: 'row mt-s',
        },
        btn('Добавить «Максимальная производительность»', {
          cls: 'sm',
          icon: 'plus',
          onClick: () =>
            guard(async () => {
              await api.post('/booster/ultimate');
              X();
            }, 'План добавлен'),
        })
      ),
      h(
        'div',
        {
          class: 'field',
        },
        h('label', 'План при оптимизации'),
        select(
          [
            ['high', 'Высокая производительность'],
            ['ultimate', 'Максимальная производительность'],
            ...s.map((M) => [M.guid, M.name]),
          ],
          z().powerPlan || 'high',
          (M) =>
            settings.patch({
              booster: {
                powerPlan: M,
              },
            })
        )
      )
    );
  }
  async function F() {
    J = await api.get('/booster/candidates').catch(() => []);
    const s = new Set((z().killList || []).map((M) => M.toLowerCase()));
    clear(
      S,
      J.map((M) =>
        h(
          'tr',
          h(
            'td',
            h('input', {
              type: 'checkbox',
              checked: s.has(M.name.toLowerCase()),
              title: 'Закрывать при оптимизации',
              onChange: (I) => U(M.name, I.target.checked),
            })
          ),
          h(
            'td',
            h('b', M.name),
            M.count > 1
              ? h(
                  'span',
                  {
                    class: 'muted small',
                  },
                  ' ×' + M.count
                )
              : null,
            M.title
              ? h(
                  'div',
                  {
                    class: 'tiny muted ellipsis',
                    style: {
                      maxWidth: '360px',
                    },
                  },
                  M.title
                )
              : null
          ),
          h(
            'td',
            {
              class: 'num',
            },
            bytes(M.memory)
          ),
          h(
            'td',
            {
              class: 'num',
            },
            M.cpu + '%'
          ),
          h(
            'td',
            btn('Закрыть', {
              cls: 'sm ghost danger',
              onClick: async () => {
                if (
                  await confirmDialog(
                    'Закрыть все процессы «' + M.name + '»? Несохранённые данные будут потеряны.',
                    {
                      danger: true,
                      ok: 'Закрыть',
                    }
                  )
                )
                  guard(async () => {
                    const I = await api.post('/booster/kill', {
                      names: [M.name],
                    });
                    toast('Готово', 'Завершено процессов: ' + I.killed, 'success');
                    F();
                  });
              },
            })
          )
        )
      )
    );
    f();
  }
  function U(s, M) {
    const I = new Set(z().killList || []);
    M ? I.add(s) : I.delete(s);
    settings
      .patch({
        booster: {
          killList: [...I],
        },
      })
      .then(f);
  }
  function f() {
    const s = z().killList || [];
    clear(
      j,
      s.length
        ? s.map((M) =>
            h(
              'span',
              {
                class: 'chip active',
              },
              M,
              h(
                'span',
                {
                  onClick: () => U(M, false),
                },
                icon('x', 12)
              )
            )
          )
        : h(
            'span',
            {
              class: 'muted small',
            },
            'Отметьте программы в таблице ниже — они будут закрываться при оптимизации.'
          )
    );
  }
  function i() {
    const s = l();
    clear(
      g,
      h(
        'label',
        {
          class: 'gb-toggle',
        },
        h(
          'div',
          {
            class: 'grow',
          },
          h('div', 'Оптимизировать при запуске игры'),
          h(
            'div',
            {
              class: 'small muted',
            },
            'Когда Game Booster запускает игру или подключается сам — и возврат как было, когда игра закроется'
          )
        ),
        toggle(!!s.optimizePc, (M) =>
          D({
            optimizePc: M,
          })
        )
      ),
      h(
        'label',
        {
          class: 'gb-toggle',
        },
        h(
          'div',
          {
            class: 'grow',
          },
          h('div', 'Очищать память при оптимизации'),
          h(
            'div',
            {
              class: 'small muted',
            },
            'Сбросить рабочие наборы фоновых процессов'
          )
        ),
        toggle(z().trimMemory !== false, (M) =>
          settings.patch({
            booster: {
              trimMemory: M,
            },
          })
        )
      )
    );
  }
  api.on('booster.changed', (M) => {
    W = M;
    x();
  });
  return {
    async load() {
      !m && ((m = true), (W = await api.get('/booster/state').catch(() => null)), x(), X());
      F();
      i();
    },
    render: i,
  };
}
