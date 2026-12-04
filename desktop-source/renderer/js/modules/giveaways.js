import { api, settings } from '../api.js';
import {
  h,
  clear,
  icon,
  btn,
  iconBtn,
  pageHead,
  tabs,
  guard,
  toast,
  toggle,
  seg,
  select,
  input,
  empty,
  modal,
  time,
  date,
} from '../ui.js';
export const PLATFORMS = [
  ['epic', 'Epic Games'],
  ['steam', 'Steam'],
  ['gog', 'GOG'],
  ['prime', 'Prime Gaming'],
  ['ubisoft', 'Ubisoft'],
  ['ea', 'EA'],
  ['battlenet', 'Battle.net'],
  ['itch', 'itch.io'],
  ['drm-free', 'DRM-free'],
  ['xbox', 'Xbox'],
  ['ps', 'PlayStation'],
  ['switch', 'Switch'],
  ['android', 'Android'],
  ['ios', 'iOS'],
  ['vr', 'VR'],
  ['pc', 'ПК'],
  ['other', 'Другое'],
];
const PNAME = Object.fromEntries(PLATFORMS),
  TYPES = [
    ['game', 'Игры'],
    ['dlc', 'DLC и предметы'],
    ['beta', 'Плейтесты'],
    ['other', 'Другое'],
  ],
  TNAME = {
    game: 'Игра',
    dlc: 'DLC',
    beta: 'Плейтест',
    other: 'Другое',
  },
  category = (o) =>
    o.kind === 'playtest'
      ? 'beta'
      : o.kind === 'loot' || o.type === 'dlc'
        ? 'dlc'
        : o.type === 'game'
          ? 'game'
          : 'other',
  LAUNCHER = {
    steam: 'Steam',
    'com.epicgames.launcher': 'Epic Games',
    goggalaxy: 'GOG Galaxy',
  },
  saved = JSON.parse(localStorage.getItem('giveaways-ui') || '{}'),
  f = {
    tab: 'now',
    q: '',
    platforms: [],
    type: 'game',
    genres: [],
    hideClaimed: true,
    showHidden: false,
    where: 'store',
    ...saved,
  };
saved.v !== 2 && saved.v !== 3 && ((f.type = 'game'), (f.v = 2));
saved.v !== 3 && ((f.where = 'store'), (f.v = 3));
const persist = () => localStorage.setItem('giveaways-ui', JSON.stringify(f)),
  cfg = () => settings.get().giveaways || {};
export default {
  async mount(root) {
    let l = {
        items: [],
        lastCheck: 0,
      },
      D = [];
    const W = new Set(),
      J = h('div', {
        class: 'small muted row',
      }),
      z = h('div', {
        class: 'col',
        style: {
          gap: '8px',
        },
      }),
      P = h('div'),
      n = btn('Проверить сейчас', {
        icon: 'refresh-cw',
        cls: 'sm',
        onClick: g,
      }),
      S = tabs(
        [
          ['now', 'Сейчас бесплатно', 'gift'],
          ['soon', 'Скоро', 'calendar-clock'],
          ['claimed', 'Забранные', 'check-check'],
          ['settings', 'Уведомления', 'bell'],
        ],
        f.tab,
        (u) => {
          f.tab = u;
          persist();
          I();
        }
      );
    clear(
      root,
      pageHead(
        'gift',
        'Бесплатные игры',
        'Раздачи Epic Games, Steam, GOG, Prime Gaming и других магазинов. OmniDesk проверяет их сам и присылает уведомление.',
        [n]
      ),
      S,
      J,
      z,
      P,
      h(
        'div',
        {
          class: 'tiny muted mt',
          style: {
            marginTop: '18px',
          },
        },
        'Данные: ',
        h(
          'a',
          {
            href: '#',
            onClick: (event) => {
              event.preventDefault();
              window.omni.invoke('shell:external', 'https://store.epicgames.com/ru/free-games');
            },
          },
          'Epic Games Store'
        ),
        ' и ',
        h(
          'a',
          {
            href: '#',
            onClick: (event) => {
              event.preventDefault();
              window.omni.invoke('shell:external', 'https://www.gamerpower.com');
            },
          },
          'GamerPower.com'
        ),
        '. Ссылки GamerPower проверяются: видно, где забирать на самом деле, а раздачи, которые в Steam сейчас платные, скрыты. Жанры определяются по описанию раздачи.'
      )
    );
    async function j() {
      l = await api.get('/giveaways').catch((error) => ({
        items: [],
        error: error.message,
      }));
      I();
    }
    async function g() {
      n.disabled = true;
      const u = await guard(() => api.post('/giveaways/refresh'));
      n.disabled = false;
      u && ((l = u), I());
    }
    function m() {
      clear(
        J,
        l.checking
          ? h('span', {
              class: 'spinner',
            })
          : icon('clock', 14),
        l.checking
          ? 'Проверяю раздачи…'
          : l.lastCheck
            ? 'Проверено ' +
              (new Date(l.lastCheck).toDateString() === new Date().toDateString()
                ? 'сегодня в ' + time(l.lastCheck)
                : date(l.lastCheck) + ' ' + time(l.lastCheck)) +
              ' · раздач: ' +
              l.items.filter((u) => !u.upcoming).length
            : 'Ещё не проверялось — нажмите «Проверить сейчас»',
        l.error
          ? h(
              'span',
              {
                style: {
                  color: 'var(--warn)',
                },
              },
              ' · ' + l.error
            )
          : null
      );
    }
    function x(u) {
      const y = f.q.trim().toLowerCase();
      return u.filter(
        (H) =>
          (f.showHidden || (!H.hidden && H.kind !== 'notfree')) &&
          (!f.hideClaimed || !H.claimed) &&
          (!f.platforms.length || H.platforms.some((c) => f.platforms.includes(c))) &&
          (f.type === 'all' || category(H) === f.type) &&
          (f.where === 'all' || (f.where === 'keys' ? H.direct === false : H.direct !== false)) &&
          (!f.genres.length || H.genres.some((c) => f.genres.includes(c))) &&
          (!y || (H.title + ' ' + (H.description || '')).toLowerCase().includes(y))
      );
    }
    function X(u) {
      if (f.tab === 'claimed' || f.tab === 'settings') return clear(z);
      const q = {};
      for (const Q of u) for (const r of new Set(Q.platforms)) q[r] = (q[r] || 0) + 1;
      const y = new Set(u.flatMap((K) => K.genres)),
        H = (K, Z, Y, G) =>
          h(
            'span',
            {
              class: ['chip', K && 'active'],
              onClick: Y,
            },
            Z,
            G != null
              ? h(
                  'span',
                  {
                    class: 'tiny muted',
                  },
                  G
                )
              : null
          ),
        c = (K, Z) => (K.includes(Z) ? K.filter((Y) => Y !== Z) : [...K, Z]);
      clear(
        z,
        h(
          'div',
          {
            class: 'row wrap',
          },
          h(
            'div',
            {
              class: 'search-box',
              style: {
                width: '260px',
              },
            },
            icon('search'),
            input({
              value: f.q,
              placeholder: 'Поиск по раздачам',
              onInput: (K) => {
                f.q = K;
                persist();
                U();
              },
            })
          ),
          seg([['all', 'Всё'], ...TYPES.slice(0, 3)], f.type, (K) => {
            f.type = K;
            persist();
            I();
          }),
          seg(
            [
              ['store', 'В магазине'],
              ['keys', 'Ключи на сайтах'],
              ['all', 'Везде'],
            ],
            f.where,
            (K) => {
              f.where = K;
              persist();
              I();
            }
          ),
          h(
            'label',
            {
              class: 'ws-check',
            },
            toggle(f.hideClaimed, (K) => {
              f.hideClaimed = K;
              persist();
              U();
            }),
            'Скрыть забранные'
          ),
          h(
            'label',
            {
              class: 'ws-check',
            },
            toggle(f.showHidden, (K) => {
              f.showHidden = K;
              persist();
              U();
            }),
            'Показать скрытые'
          )
        ),
        h(
          'div',
          {
            class: 'row wrap',
            style: {
              gap: '6px',
            },
          },
          H(!f.platforms.length, 'Все платформы', () => {
            f.platforms = [];
            persist();
            I();
          }),
          PLATFORMS.filter(([K]) => q[K] || f.platforms.includes(K)).map(([K, Z]) =>
            H(
              f.platforms.includes(K),
              Z,
              () => {
                f.platforms = c(f.platforms, K);
                persist();
                I();
              },
              q[K] || 0
            )
          )
        ),
        y.size
          ? h(
              'div',
              {
                class: 'row wrap',
                style: {
                  gap: '6px',
                },
              },
              h(
                'span',
                {
                  class: 'tiny muted',
                },
                'Жанры:'
              ),
              [...y]
                .sort((left, right) => left.localeCompare(right, 'ru'))
                .map((K) =>
                  H(f.genres.includes(K), K, () => {
                    f.genres = c(f.genres, K);
                    persist();
                    I();
                  })
                )
            )
          : null
      );
    }
    let gwGridElement = h('div', {
      class: 'gw-grid',
    });
    function U() {
      const u = x(l.items.filter((q) => (f.tab === 'soon') === !!q.upcoming));
      if (!u.length)
        return clear(
          P,
          h(
            'div',
            {
              class: 'card',
            },
            f.tab === 'soon'
              ? empty(
                  'calendar-clock',
                  'Анонсов пока нет',
                  'Epic обычно объявляет следующую раздачу за неделю — по четвергам.'
                )
              : empty(
                  'gift',
                  l.items.length ? 'Ничего не подходит под фильтры' : 'Раздач пока нет',
                  l.items.length
                    ? 'Сбросьте фильтры или включите «Показать скрытые».'
                    : 'Нажмите «Проверить сейчас».'
                )
          )
        );
      gwGridElement = h(
        'div',
        {
          class: 'gw-grid',
        },
        u.map(i)
      );
      clear(P, gwGridElement);
    }
    function i(u) {
      const q = () => {
          window.omni.invoke('shell:external', u.url);
          W.add(u.id);
          U();
        },
        y = u.appUrl ? u.appUrl.slice(0, u.appUrl.indexOf(':')) : null,
        H = () => window.omni.invoke('shell:launcher', u.appUrl, u.storeUrl || u.url),
        c =
          u.kind === 'notfree'
            ? h(
                'div',
                {
                  class: 'tiny gw-where bad',
                  title:
                    'По данным магазина игра сейчас продаётся за деньги — похоже, раздача закончилась или указана неверно',
                },
                icon('alert-triangle', 12),
                'Сейчас платная в ' + (u.claim || 'магазине')
              )
            : u.direct === false
              ? h(
                  'div',
                  {
                    class: 'tiny gw-where',
                    title:
                      'Ключ раздаёт сторонний сайт ' +
                      u.claim +
                      ': обычно нужна регистрация там, затем ключ активируется в ' +
                      (PNAME[u.platform] || 'магазине'),
                  },
                  icon('key-round', 12),
                  'Ключ на сайте ' + (u.claim || 'раздачи')
                )
              : u.claim
                ? h(
                    'div',
                    {
                      class: 'tiny gw-where ok',
                      title: u.verified
                        ? 'Бесплатно на странице игры в официальном магазине'
                        : 'Раздача на странице магазина',
                    },
                    icon(u.verified ? 'badge-check' : 'store', 12),
                    'В ' + u.claim
                  )
                : null,
        Q = (r) =>
          guard(async () => {
            l = await api.post('/giveaways/flags', {
              id: u.id,
              ...r,
            });
            I();
          });
      return h(
        'div',
        {
          class: ['gw-card', u.claimed && 'claimed', u.hidden && 'hidden-item'],
        },
        h(
          'div',
          {
            class: 'gw-img',
            onClick: q,
            title: 'Открыть страницу раздачи',
          },
          u.image
            ? h('img', {
                src: u.image,
                alt: '',
                loading: 'lazy',
                referrerPolicy: 'no-referrer',
                onError: (r) => r.target.remove(),
              })
            : icon('gamepad-2', 34),
          h(
            'div',
            {
              class: 'gw-badges',
            },
            u.direct === false
              ? h(
                  'span',
                  {
                    class: 'gw-plat key',
                    title:
                      'Не раздача магазина: ключ для ' +
                      (PNAME[u.platform] || u.platform) +
                      ' выдаёт сайт ' +
                      (u.claim || ''),
                  },
                  icon('key-round', 11),
                  ' Ключ для ' + (PNAME[u.platform] || u.platform)
                )
              : h(
                  'span',
                  {
                    class: 'gw-plat p-' + u.platform,
                  },
                  PNAME[u.platform] || u.platform
                ),
            u.type !== 'game'
              ? h(
                  'span',
                  {
                    class: 'gw-type',
                  },
                  TNAME[u.type]
                )
              : null,
            u.new
              ? h(
                  'span',
                  {
                    class: 'gw-new',
                  },
                  'новое'
                )
              : null
          ),
          u.claimed
            ? h(
                'div',
                {
                  class: 'gw-claimed',
                },
                icon('check', 16),
                'Забрано'
              )
            : null
        ),
        h(
          'div',
          {
            class: 'gw-body',
          },
          h(
            'div',
            {
              class: 'gw-title',
              title: u.title,
            },
            u.title
          ),
          c,
          h(
            'div',
            {
              class: 'row small',
              style: {
                gap: '8px',
              },
            },
            u.worth
              ? h(
                  's',
                  {
                    class: 'muted',
                  },
                  u.worth
                )
              : null,
            h(
              'b',
              {
                style: {
                  color: 'var(--ok)',
                },
              },
              u.upcoming ? 'будет бесплатно' : 'бесплатно'
            ),
            u.deadline
              ? h(
                  'span',
                  {
                    class: 'chip gw-dl',
                    title: u.end ? new Date(u.end).toLocaleString('ru-RU') : '',
                  },
                  icon('clock', 12),
                  u.deadline
                )
              : h(
                  'span',
                  {
                    class: 'tiny muted',
                  },
                  'без срока'
                )
          ),
          u.platforms.length > 1
            ? h(
                'div',
                {
                  class: 'tiny muted',
                },
                u.platforms
                  .filter((r) => r !== u.platform)
                  .map((r) => PNAME[r] || r)
                  .join(' · ')
              )
            : null,
          u.genres.length
            ? h(
                'div',
                {
                  class: 'tiny muted',
                },
                u.genres.join(' · ')
              )
            : null,
          h('div', {
            class: 'grow',
          }),
          h(
            'div',
            {
              class: 'row',
              style: {
                gap: '4px',
              },
            },
            u.upcoming
              ? btn('Страница игры', {
                  icon: 'external-link',
                  cls: 'sm',
                  onClick: q,
                })
              : W.has(u.id) && !u.claimed
                ? btn('Я забрал', {
                    icon: 'check',
                    cls: 'sm primary',
                    onClick: () =>
                      Q({
                        claimed: true,
                      }),
                  })
                : btn(u.direct === false ? 'Ключ на ' + (u.claim || 'сайте') : 'Забрать', {
                    icon: u.direct === false ? 'key-round' : 'gift',
                    cls: ['sm', !u.claimed && 'primary'].filter(Boolean).join(' '),
                    title:
                      u.direct === false
                        ? 'Откроется сайт ' + (u.claim || 'раздачи') + ' — не магазин'
                        : 'Откроется страница раздачи в магазине',
                    onClick: q,
                  }),
            u.appUrl
              ? iconBtn('app-window', 'Открыть в ' + (LAUNCHER[y] || 'приложении'), H, 'sm ghost')
              : null,
            h('div', {
              class: 'grow',
            }),
            u.instructions || u.description
              ? iconBtn(
                  'info',
                  'Как получить',
                  () =>
                    modal({
                      title: u.title,
                      icon: 'gift',
                      wide: true,
                      body: h(
                        'div',
                        {
                          class: 'col',
                        },
                        u.image
                          ? h('img', {
                              src: u.image,
                              style: {
                                width: '100%',
                                borderRadius: '10px',
                              },
                              referrerPolicy: 'no-referrer',
                            })
                          : null,
                        u.description
                          ? h(
                              'div',
                              {
                                class: 'small',
                              },
                              u.description
                            )
                          : null,
                        u.instructions
                          ? h(
                              'div',
                              h('b', 'Как получить'),
                              h(
                                'div',
                                {
                                  class: 'small',
                                  style: {
                                    whiteSpace: 'pre-wrap',
                                  },
                                },
                                u.instructions
                              )
                            )
                          : null,
                        u.direct === false
                          ? h(
                              'div',
                              {
                                class: 'banner warn',
                              },
                              icon('key-round'),
                              'Ключ раздаёт сторонний сайт ' +
                                (u.claim || '') +
                                ', а не магазин: там понадобится регистрация. Полученный ключ активируется в ' +
                                (PNAME[u.platform] || 'магазине') +
                                '.'
                            )
                          : null,
                        h(
                          'div',
                          {
                            class: 'row',
                          },
                          btn(u.upcoming ? 'Страница игры' : 'Забрать', {
                            icon: 'gift',
                            cls: 'primary',
                            onClick: q,
                          }),
                          u.appUrl
                            ? btn('Открыть в ' + (LAUNCHER[y] || 'приложении'), {
                                icon: 'app-window',
                                onClick: H,
                              })
                            : null,
                          u.infoUrl && u.infoUrl !== u.url
                            ? btn('Подробнее', {
                                icon: 'external-link',
                                onClick: () => window.omni.invoke('shell:external', u.infoUrl),
                              })
                            : null
                        )
                      ),
                    }),
                  'sm ghost'
                )
              : null,
            u.upcoming
              ? null
              : iconBtn(
                  u.claimed ? 'undo-2' : 'check-check',
                  u.claimed ? 'Снять отметку «забрал»' : 'Уже забрал',
                  () =>
                    Q({
                      claimed: !u.claimed,
                    }),
                  'sm ghost'
                ),
            iconBtn(
              u.hidden ? 'eye' : 'eye-off',
              u.hidden ? 'Показывать' : 'Скрыть (неинтересно)',
              () =>
                Q({
                  hidden: !u.hidden,
                }),
              'sm ghost'
            )
          )
        )
      );
    }
    async function s() {
      const u = await api.get('/giveaways/claimed').catch(() => []),
        q = u.reduce((r, K) => r + (K.platform !== 'epic' && K.worthValue ? K.worthValue : 0), 0),
        y = (r) => {
          const K = String(r),
            Z = K.replace(/[\d\s., ]/g, '').trim();
          let Y = K.replace(/[^\d.,]/g, '');
          const G = Math.max(Y.lastIndexOf(','), Y.lastIndexOf('.'));
          Y =
            G >= 0 && Y.length - G - 1 === 2
              ? Y.slice(0, G).replace(/[.,]/g, '') + '.' + Y.slice(G + 1)
              : Y.replace(/[.,]/g, '');
          return {
            sym: Z,
            n: parseFloat(Y) || 0,
          };
        },
        H = u.filter((r) => r.platform === 'epic' && r.worth).map((r) => y(r.worth)),
        c = H.reduce((r, K) => r + K.n, 0),
        Q = H[0]?.sym || '₽';
      clear(
        P,
        u.length
          ? h(
              'div',
              {
                class: 'col',
              },
              h(
                'div',
                {
                  class: 'card row wrap',
                },
                icon('trophy', 22),
                h('b', 'Забрано: ' + u.length),
                q || c
                  ? h(
                      'span',
                      {
                        class: 'muted',
                      },
                      '· сэкономлено примерно ' +
                        [
                          c ? Math.round(c).toLocaleString('ru-RU') + ' ' + Q : null,
                          q ? '$' + q.toFixed(2) : null,
                        ]
                          .filter(Boolean)
                          .join(' + ')
                    )
                  : null
              ),
              h(
                'div',
                {
                  class: 'card',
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
                      h('th', 'Игра'),
                      h('th', 'Где'),
                      h('th', 'Цена'),
                      h('th', 'Когда'),
                      h('th', '')
                    )
                  ),
                  h(
                    'tbody',
                    u.map((r) =>
                      h(
                        'tr',
                        h(
                          'td',
                          {
                            style: {
                              width: '84px',
                            },
                          },
                          r.image
                            ? h('img', {
                                src: r.image,
                                class: 'gw-thumb',
                                referrerPolicy: 'no-referrer',
                                onError: (K) => K.target.remove(),
                              })
                            : null
                        ),
                        h('td', h('b', r.title || r.id)),
                        h('td', PNAME[r.platform] || r.platform || ''),
                        h(
                          'td',
                          {
                            class: 'muted',
                          },
                          r.worth || '—'
                        ),
                        h(
                          'td',
                          {
                            class: 'small muted',
                          },
                          r.claimedAt ? date(r.claimedAt) : ''
                        ),
                        h(
                          'td',
                          {
                            style: {
                              textAlign: 'right',
                              whiteSpace: 'nowrap',
                            },
                          },
                          r.url
                            ? iconBtn(
                                'external-link',
                                'Открыть страницу',
                                () => window.omni.invoke('shell:external', r.url),
                                'sm ghost'
                              )
                            : null,
                          iconBtn(
                            'undo-2',
                            'Снять отметку',
                            () =>
                              guard(async () => {
                                await api.post('/giveaways/flags', {
                                  id: r.id,
                                  claimed: false,
                                });
                                s();
                              }),
                            'sm ghost'
                          )
                        )
                      )
                    )
                  )
                )
              )
            )
          : h(
              'div',
              {
                class: 'card',
              },
              empty(
                'check-check',
                'Пока ничего не отмечено',
                'Нажмите «Уже забрал» на карточке раздачи — игра попадёт сюда и не будет больше напоминать о себе.'
              )
            )
      );
    }
    function M() {
      const u = cfg(),
        q = (Q) =>
          guard(async () => {
            await settings.patch({
              giveaways: Q,
            });
            M();
          }),
        y = (Q, r, K) =>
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
              h('div', Q),
              K
                ? h(
                    'div',
                    {
                      class: 'tiny muted',
                    },
                    K
                  )
                : null
            ),
            r
          ),
        H = (Q, r, K) =>
          h(
            'div',
            {
              class: 'ws-checks',
            },
            Q.map(([Z, Y]) =>
              h(
                'label',
                {
                  class: 'ws-check',
                },
                toggle((r || []).includes(Z), (G) =>
                  q({
                    [K]: G ? [...new Set([...(r || []), Z])] : (r || []).filter((A) => A !== Z),
                  })
                ),
                Y
              )
            )
          );
      clear(
        P,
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
            h('h3', 'Проверка'),
            y(
              'Следить за раздачами',
              toggle(u.enabled !== false, (Q) =>
                q({
                  enabled: Q,
                })
              )
            ),
            y(
              'Как часто проверять',
              select(
                [
                  [1, 'каждый час'],
                  [2, 'раз в 2 часа'],
                  [4, 'раз в 4 часа'],
                  [8, 'раз в 8 часов'],
                  [12, 'раз в 12 часов'],
                  [24, 'раз в сутки'],
                ],
                u.intervalHours ?? 4,
                (Q) =>
                  q({
                    intervalHours: +Q,
                  })
              )
            ),
            y(
              'Уведомлять о новых раздачах',
              toggle(u.notify !== false, (Q) =>
                q({
                  notify: Q,
                })
              ),
              'С обложкой и кнопкой «Забрать». Когда окно OmniDesk открыто — внутри окна.'
            ),
            y(
              'Об анонсах Epic заранее',
              toggle(!!u.notifyUpcoming, (Q) =>
                q({
                  notifyUpcoming: Q,
                })
              ),
              '«Скоро в Epic бесплатно: …, с четверга»'
            ),
            y(
              'Не дешевле',
              select(
                [
                  [0, 'любые'],
                  [5, 'от $5'],
                  [10, 'от $10'],
                  [20, 'от $20'],
                  [40, 'от $40'],
                ],
                u.minWorth ?? 0,
                (Q) =>
                  q({
                    minWorth: +Q,
                  })
              ),
              'По обычной цене (данные GamerPower). Раздачи Epic присылаются всегда.'
            )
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
              h('h3', 'Платформы'),
              h(
                'div',
                {
                  class: 'small muted',
                },
                'О каких магазинах присылать уведомления'
              ),
              H(PLATFORMS, u.notifyPlatforms, 'notifyPlatforms')
            ),
            h(
              'div',
              {
                class: 'card col',
              },
              h('h3', 'Что присылать'),
              H(TYPES, u.notifyTypes, 'notifyTypes')
            ),
            h(
              'div',
              {
                class: 'card col',
              },
              h('h3', 'Только жанры'),
              h(
                'div',
                {
                  class: 'small muted',
                },
                'Ничего не выбрано — любые. Жанр определяется по описанию раздачи, поэтому иногда ошибается.'
              ),
              H(
                D.map((Q) => [Q, Q]),
                u.notifyGenres,
                'notifyGenres'
              )
            )
          )
        )
      );
    }
    function I() {
      m();
      if (f.tab === 'settings') return (clear(z), M());
      if (f.tab === 'claimed') return (clear(z), s());
      X(l.items.filter((u) => (f.tab === 'soon') === !!u.upcoming));
      U();
    }
    api.on('giveaways.changed', () => j());
    D = await api.get('/giveaways/genres').catch(() => []);
    await j();
    if (!l.lastCheck && !l.checking) g();
  },
};
