import { api, qs, settings } from '../api.js';
import { h, clear, icon, btn, iconBtn, pageHead, guard, input, empty, modal, seg } from '../ui.js';
const TR_LANGS = [
    ['ru', 'Русский'],
    ['en', 'Английский'],
    ['uk', 'Украинский'],
    ['be', 'Белорусский'],
    ['kk', 'Казахский'],
    ['de', 'Немецкий'],
    ['fr', 'Французский'],
    ['es', 'Испанский'],
    ['it', 'Итальянский'],
    ['pl', 'Польский'],
    ['tr', 'Турецкий'],
    ['pt', 'Португальский'],
    ['zh-CN', 'Китайский'],
    ['ja', 'Японский'],
    ['ko', 'Корейский'],
  ],
  MONTHS = [
    'январь',
    'февраль',
    'март',
    'апрель',
    'май',
    'июнь',
    'июль',
    'август',
    'сентябрь',
    'октябрь',
    'ноябрь',
    'декабрь',
  ],
  MONTHS_GEN = [
    'января',
    'февраля',
    'марта',
    'апреля',
    'мая',
    'июня',
    'июля',
    'августа',
    'сентября',
    'октября',
    'ноября',
    'декабря',
  ],
  QUARTERS = ['I', 'II', 'III', 'IV'],
  saved = (() => {
    try {
      return JSON.parse(localStorage.getItem('releases-ui') || '{}');
    } catch {
      return {};
    }
  })(),
  f = {
    list: 'all',
    platform: 'all',
    q: '',
    ...saved,
  },
  PLATFORM_TABS = [
    ['all', 'Все'],
    ['pc', 'ПК'],
    ['ps', 'PlayStation'],
    ['xbox', 'Xbox'],
    ['switch', 'Nintendo'],
    ['steam', 'Steam'],
    ['gog', 'GOG'],
    ['epic', 'Epic'],
  ],
  PLATFORM_NAMES = {
    pc: 'ПК',
    ps: 'PlayStation',
    xbox: 'Xbox',
    switch: 'Nintendo Switch',
    mac: 'macOS',
    linux: 'Linux',
    mobile: 'iOS/Android',
    vr: 'VR',
    other: 'другие',
  },
  CHIP = {
    pc: 'ПК',
    ps: 'PS',
    xbox: 'Xbox',
    switch: 'Switch',
    mobile: 'Mobile',
    vr: 'VR',
  },
  RANKED = new Set(['all', 'pc', 'steam']),
  EPIC_SOON =
    'https://store.epicgames.com/ru/browse?sortBy=releaseDate&sortDir=DESC&category=Game&count=40';
function onPlatform(o, l) {
  if (l === 'epic') return o.list === 'epic';
  if (o.list === 'epic') return false;
  if (l === 'all') return true;
  if (l === 'steam' || l === 'gog') return (o.sources || []).includes(l);
  return (o.platforms || []).includes(l);
}
const fmtDay = (o) => {
    const date = new Date(o);
    return date.getDate() + ' ' + MONTHS_GEN[date.getMonth()];
  },
  persist = () => {
    try {
      localStorage.setItem('releases-ui', JSON.stringify(f));
    } catch {}
  };
function dateLabel(o) {
  if (!o.sort)
    return /coming soon/i.test(o.dateText || '')
      ? 'Скоро'
      : o.dateText && !/to be announced|tba/i.test(o.dateText)
        ? o.dateText
        : 'Дата не объявлена';
  const date = new Date(o.sort);
  if (o.precision === 'day')
    return date.getUTCDate() + ' ' + MONTHS_GEN[date.getUTCMonth()] + ' ' + date.getUTCFullYear();
  if (o.precision === 'month') return MONTHS[date.getUTCMonth()] + ' ' + date.getUTCFullYear();
  if (o.precision === 'quarter')
    return QUARTERS[Math.floor(date.getUTCMonth() / 3)] + ' квартал ' + date.getUTCFullYear();
  if (o.precision === 'season' && o.dateText) return o.dateText;
  return date.getUTCFullYear() + ' год';
}
function groupOf(o) {
  if (!o.sort) return ['~', 'Дата не объявлена'];
  const date = new Date(o.sort);
  if (o.precision === 'day' || o.precision === 'month')
    return [
      date.getUTCFullYear() + '-' + String(date.getUTCMonth()).padStart(2, '0'),
      '' +
        MONTHS[date.getUTCMonth()][0].toUpperCase() +
        MONTHS[date.getUTCMonth()].slice(1) +
        ' ' +
        date.getUTCFullYear(),
    ];
  return [date.getUTCFullYear() + '-zz', date.getUTCFullYear() + ' — без точной даты'];
}
function soon(o) {
  if (!o.sort || o.precision !== 'day') return null;
  const l = Math.round(
    (o.sort - Date.UTC(new Date().getFullYear(), new Date().getMonth(), new Date().getDate())) / 86400000
  );
  if (l < 0) return l > -31 ? 'вышла' : null;
  if (l === 0) return 'сегодня';
  if (l === 1) return 'завтра';
  return l <= 30 ? 'через ' + l + ' дн.' : null;
}
let hlsLib = null;
function loadHls() {
  if (window.Hls) return Promise.resolve(window.Hls);
  return (hlsLib ||= new Promise((o, l) => {
    const define = window.define;
    window.define = undefined;
    const W = document.createElement('script');
    W.src = new URL('../../vendor/hls-1.5.20.min.js', import.meta.url).href;
    W.onload = () => {
      window.define = define;
      window.Hls ? o(window.Hls) : l(new Error('нет Hls'));
    };
    W.onerror = () => {
      window.define = define;
      hlsLib = null;
      l(new Error('Не удалось загрузить hls.js'));
    };
    document.head.appendChild(W);
  }));
}
const proxy = (o) =>
  api.url(
    '/link/proxy?' +
      qs({
        url: o,
      })
  );
export default {
  async mount(root) {
    let l = {
        games: [],
      },
      D = 0;
    const element = h('div', {
        class: 'col',
      }),
      J = h('div', {
        class: 'small muted',
      }),
      z = btn('Обновить', {
        icon: 'refresh-cw',
        cls: 'sm',
        onClick: () => j(true),
      }),
      P = input({
        value: f.q,
        placeholder: 'Поиск игры',
        onInput: (I) => {
          f.q = I;
          persist();
          g();
        },
      }),
      n = h('div'),
      S = h('div', {
        class: 'tiny muted',
        style: {
          marginTop: '14px',
        },
      });
    clear(
      root,
      pageHead(
        'calendar-range',
        'Календарь игр',
        'Когда и где выходят игры: ПК, PlayStation, Xbox, Nintendo, Steam, GOG и Epic — даты, трейлеры и проверенные источники',
        [z]
      ),
      h(
        'div',
        {
          class: 'rl-tabs',
        },
        seg(PLATFORM_TABS, f.platform, (I) => {
          f.platform = I;
          persist();
          g();
        })
      ),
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
          P
        ),
        n,
        h('div', {
          class: 'grow',
        }),
        J
      ),
      element,
      S
    );
    async function j(I) {
      z.disabled = true;
      J.textContent = 'Загружаю…';
      const u = await guard(() => api.get('/releases' + (I ? '?force=true' : '')));
      z.disabled = false;
      if (u) l = u;
      J.textContent = l.updated
        ? 'Обновлено ' +
          new Date(l.updated).toLocaleString('ru-RU', {
            dateStyle: 'short',
            timeStyle: 'short',
          })
        : '';
      J.title = l.error ? 'Часть источников не ответила: ' + l.error : '';
      g();
    }
    function g() {
      const I = f.q.trim().toLowerCase(),
        platform = f.platform,
        y = platform === 'epic',
        H = [
          ['all', 'Скоро'],
          ...(RANKED.has(platform) ? [['wishlist', 'Самые ожидаемые']] : []),
          ['released', 'Вышли недавно'],
        ],
        c = y ? 'epic' : H.some(([A]) => A === f.list) ? f.list : 'all';
      clear(
        n,
        y
          ? null
          : seg(H, c, (A) => {
              f.list = A;
              persist();
              g();
            })
      );
      clear(
        S,
        y
          ? h(
              'div',
              {
                class: 'col',
                style: {
                  gap: '6px',
                },
              },
              'Epic Games Store не даёт сторонним программам список будущих релизов (защита Cloudflare), поэтому здесь — то, что Epic публикует открыто: бесплатные игры сейчас и на следующей неделе. Полный список будущих игр — в самом магазине.',
              h(
                'div',
                btn('Будущие игры в Epic Games Store', {
                  icon: 'external-link',
                  cls: 'sm',
                  onClick: () => window.omni.invoke('shell:external', EPIC_SOON),
                })
              )
            )
          : 'Источники: подборки Steam («самые ожидаемые», «скоро выйдут»), каталог GOG и списки релизов года в Википедии — у каждой даты там есть ссылка на новость (Gematsu, сайты издателей). Даты консольных версий — по Википедии; одна игра из разных источников показывается одной карточкой.'
      );
      let Q = l.games.filter((A) => onPlatform(A, platform) && (!I || A.name.toLowerCase().includes(I)));
      if (c === 'wishlist') Q = Q.filter((A) => A.list === 'wishlist' && !A.released);
      else {
        if (c === 'all') Q = Q.filter((A) => !A.released);
        else {
          if (c === 'released') Q = Q.filter((A) => A.released);
        }
      }
      Q.sort(
        (left, right) =>
          (left.sort ?? 9000000000000000) - (right.sort ?? 9000000000000000) || left.rank - right.rank
      );
      if (c === 'released') Q.reverse();
      if (!Q.length)
        return clear(
          element,
          h(
            'div',
            {
              class: 'card',
            },
            empty(
              'calendar-range',
              l.games.length ? 'Ничего не найдено' : 'Список пуст',
              l.games.length ? 'Измените поиск или вкладку.' : 'Нажмите «Обновить».'
            )
          )
        );
      if (y)
        return clear(
          element,
          h(
            'div',
            {
              class: 'rl-grid',
            },
            Q.map((A) =>
              i(A, A.released ? 'Бесплатно до ' + fmtDay(A.freeUntil) : 'Бесплатно с ' + fmtDay(A.sort))
            )
          )
        );
      const r = new Map();
      for (const A of Q) {
        const [v, V] = groupOf(A);
        if (!r.has(v))
          r.set(v, {
            title: V,
            items: [],
          });
        r.get(v).items.push(A);
      }
      const K = [...r.keys()].sort();
      if (c === 'released') K.reverse();
      const Z = K.map(
        (a) => () =>
          h(
            'div',
            {
              class: 'col',
            },
            h(
              'h3',
              {
                class: 'rl-month',
              },
              r.get(a).title,
              h(
                'span',
                {
                  class: 'badge',
                },
                r.get(a).items.length
              )
            ),
            h(
              'div',
              {
                class: 'rl-grid',
              },
              r.get(a).items.map((d) => i(d))
            )
          )
      );
      clear(element);
      const Y = ++D;
      let G = 0;
      const t = () => {
        if (Y !== D) return;
        let a = 0;
        while (G < Z.length && a < 120) {
          const d = Z[G++]();
          a += d.querySelectorAll('.rl-card').length;
          element.appendChild(d);
        }
        if (G < Z.length) {
          const rlMoreElement = h(
            'div',
            {
              class: 'rl-more',
            },
            h('span', {
              class: 'spinner',
            })
          );
          element.appendChild(rlMoreElement);
          const intersectionObserver2 = new IntersectionObserver((w) => {
            w.some((R) => R.isIntersecting) &&
              (intersectionObserver2.disconnect(), rlMoreElement.remove(), t());
          });
          intersectionObserver2.observe(rlMoreElement);
        }
      };
      t();
    }
    function m(I, element2) {
      const q = [I.image, I.image2].filter(Boolean);
      if (!q.length) {
        element2.classList.add('rl-noimg');
        intersectionObserver.observe(element2);
        return;
      }
      let y = 0;
      const H = h('img', {
        src: q[0],
        alt: '',
        loading: 'lazy',
        decoding: 'async',
        referrerPolicy: 'no-referrer',
        class: I.cover && y === 0 ? 'cover' : '',
        onError: () => {
          if (++y < q.length) {
            H.className = '';
            H.src = q[y];
            return;
          }
          H.remove();
          element2.classList.add('rl-noimg');
        },
      });
      element2.prepend(H);
    }
    const x = new Map();
    let X = 0;
    const intersectionObserver = new IntersectionObserver(
      (I) => {
        for (const u of I)
          u.isIntersecting &&
            (intersectionObserver.unobserve(u.target), x.set(u.target.dataset.id, u.target));
        if (x.size && !X) X = setTimeout(U, 400);
      },
      {
        rootMargin: '200px',
      }
    );
    async function U() {
      X = 0;
      const I = [...x.entries()].slice(0, 12);
      I.forEach(([q]) => x.delete(q));
      const u = await api
        .post('/releases/art', {
          ids: I.map(([q]) => q),
        })
        .catch(() => null);
      for (const [q, element2] of I) {
        const H = u?.[q],
          c = l.games.find((Q) => Q.id === q);
        if (!H || !c || !element2.isConnected) continue;
        c.image = H;
        element2.classList.remove('rl-noimg');
        m(c, element2);
      }
      if (x.size && u) X = setTimeout(U, 400);
    }
    function i(I, u) {
      const q = u || soon(I),
        y = (I.platforms || []).filter((c) => CHIP[c]),
        rlImgElement = h(
          'div',
          {
            class: 'rl-img',
            'data-id': I.id,
          },
          h(
            'div',
            {
              class: 'rl-ph',
            },
            icon('gamepad-2', 28),
            h('span', I.name)
          ),
          q
            ? h(
                'span',
                {
                  class: ['rl-soon', (q === 'сегодня' || u) && 'today'],
                },
                q
              )
            : null,
          I.list === 'wishlist' && I.rank < 20
            ? h(
                'span',
                {
                  class: 'rl-top',
                  title: 'В топ-20 самых ожидаемых в Steam',
                },
                icon('flame', 12),
                '#' + (I.rank + 1)
              )
            : null
        );
      m(I, rlImgElement);
      return h(
        'div',
        {
          class: 'rl-card',
          onClick: () => M(I),
        },
        rlImgElement,
        h(
          'div',
          {
            class: 'rl-body',
          },
          h(
            'div',
            {
              class: 'rl-name',
              title: I.name,
            },
            I.name
          ),
          h(
            'div',
            {
              class: 'row rl-meta',
            },
            h(
              'span',
              {
                class: 'small muted grow',
              },
              icon('calendar', 12),
              ' ',
              I.list === 'epic' ? 'раздача Epic' : dateLabel(I)
            ),
            y.map((c) =>
              h(
                'span',
                {
                  class: ['rl-chip', 'p-' + c],
                  title: PLATFORM_NAMES[c],
                },
                CHIP[c]
              )
            )
          )
        )
      );
    }
    function s(I) {
      const u = I.short
          ? h(
              'div',
              {
                class: 'rl-short',
              },
              I.short
            )
          : null,
        q = I.about
          ? h(
              'div',
              {
                class: 'small rl-about',
              },
              I.about
            )
          : null;
      if (!I.short && !I.about) return [];
      const y = (navigator.language || 'ru').split('-')[0];
      let H = settings.get().translator?.to || (TR_LANGS.some(([t]) => t === y) ? y : 'ru');
      const c = {};
      let Q = false;
      const r = h('span', 'Перевести'),
        K = h(
          'button',
          {
            class: 'btn sm',
            type: 'button',
            onClick: () => Y(),
          },
          icon('languages'),
          r
        ),
        Z = h(
          'select',
          {
            class: 'select sm',
            title: 'Язык перевода',
            onChange: (t) => {
              H = t.target.value;
              settings
                .patch({
                  translator: {
                    to: H,
                  },
                })
                .catch(() => {});
              Q && ((Q = false), Y());
            },
          },
          TR_LANGS.map(([t, A]) =>
            h(
              'option',
              {
                value: t,
                selected: t === H,
              },
              A
            )
          )
        );
      async function Y() {
        if (Q) {
          Q = false;
          G(null);
          return;
        }
        if (!c[H]) {
          K.disabled = true;
          const t = '\n\n⸻\n\n',
            A = await guard(() =>
              api.post('/translate', {
                text: [I.short || '', I.about || ''].join(t),
                from: 'auto',
                to: H,
              })
            );
          K.disabled = false;
          if (!A) return;
          const v = String(A.text || '').split(/\n*⸻\n*/);
          c[H] = {
            short: I.short ? v[0] : '',
            about: I.about ? (v.length > 1 ? v.slice(1).join('\n') : '') : '',
          };
        }
        Q = true;
        G(c[H]);
      }
      function G(A) {
        if (u) u.textContent = A?.short || I.short;
        if (q) q.textContent = A?.about || I.about;
        r.textContent = A ? 'Показать оригинал' : 'Перевести';
      }
      return [
        u,
        h(
          'div',
          {
            class: 'row',
            style: {
              gap: '6px',
            },
          },
          K,
          Z
        ),
        q
          ? h(
              'details',
              h(
                'summary',
                {
                  class: 'small',
                },
                'Подробное описание'
              ),
              q
            )
          : null,
      ];
    }
    async function M(I) {
      const rlDetailElement = h(
          'div',
          {
            class: 'col rl-detail',
          },
          h(
            'div',
            {
              class: 'row',
            },
            h('span', {
              class: 'spinner',
            }),
            'Загружаю карточку игры…'
          )
        ),
        y = modal({
          title: I.name,
          icon: 'gamepad-2',
          wide: true,
          body: rlDetailElement,
          actions: [
            {
              label: 'Закрыть',
              primary: true,
            },
          ],
          onClose: () => H?.(),
        });
      let H = null;
      const c = await guard(() => api.get('/releases/' + I.id));
      if (!c) return y.close();
      const rlStageElement = h('div', {
          class: 'rl-stage',
        }),
        r = (C) => {
          H?.();
          H = null;
          clear(
            rlStageElement,
            h('img', {
              src: C,
              referrerPolicy: 'no-referrer',
            })
          );
        },
        K = async (C) => {
          H?.();
          const L = h('video', {
            controls: true,
            autoplay: true,
            poster: C.thumb,
          });
          clear(rlStageElement, L);
          if (C.mp4) {
            L.src = C.mp4;
            return;
          }
          try {
            const w = await loadHls(),
              R = new w({
                xhrSetup: (N, k) => {
                  if (/^https?:/i.test(k) && !k.includes('/api/link/proxy'))
                    N.open('GET', proxy(k), true);
                },
              });
            R.loadSource(C.hls);
            R.attachMedia(L);
            H = () => R.destroy();
          } catch (error) {
            clear(
              rlStageElement,
              h(
                'div',
                {
                  class: 'col',
                  style: {
                    alignItems: 'center',
                    padding: '30px',
                  },
                },
                'Трейлер не открылся здесь',
                c.steam
                  ? btn('Смотреть в Steam', {
                      icon: 'external-link',
                      onClick: () => window.omni.invoke('shell:external', c.steam),
                    })
                  : null
              )
            );
          }
        },
        Z = [
          ...c.movies
            .filter((C) => C.hls || C.mp4)
            .map((C) =>
              h(
                'button',
                {
                  class: 'rl-thumb movie',
                  title: C.name || 'Трейлер',
                  onClick: () => K(C),
                },
                h('img', {
                  src: C.thumb,
                  referrerPolicy: 'no-referrer',
                }),
                icon('play', 18)
              )
            ),
          ...c.screenshots.map((C) =>
            h(
              'button',
              {
                class: 'rl-thumb',
                onClick: () => r(C),
              },
              h('img', {
                src: C,
                loading: 'lazy',
                referrerPolicy: 'no-referrer',
              })
            )
          ),
        ],
        Y = (C, L) =>
          L
            ? h(
                'tr',
                h(
                  'td',
                  {
                    class: 'muted',
                  },
                  C
                ),
                h('td', L)
              )
            : null,
        G = c.listPlatforms || I.platforms || [],
        t = G.length
          ? G.map((C) => PLATFORM_NAMES[C] || C).join(', ')
          : c.platforms
            ? Object.entries(c.platforms)
                .filter(([, C]) => C)
                .map(
                  ([C]) =>
                    ({
                      windows: 'Windows',
                      mac: 'macOS',
                      linux: 'Linux',
                    })[C] || C
                )
                .join(', ')
            : '',
        A = encodeURIComponent(I.name),
        v = (C, L, w, R) =>
          btn(C, {
            icon: L,
            cls: 'sm',
            title: R,
            onClick: () => window.omni.invoke('shell:external', w),
          }),
        V = [
          G.includes('ps')
            ? v(
                'PlayStation Store',
                'search',
                'https://store.playstation.com/en-us/search/' + A,
                'Поиск игры в официальном магазине PlayStation'
              )
            : null,
          G.includes('xbox')
            ? v(
                'Xbox Store',
                'search',
                'https://www.xbox.com/en-US/search/results/games?q=' + A,
                'Поиск игры в официальном магазине Xbox'
              )
            : null,
          G.includes('switch')
            ? v(
                'Nintendo eShop',
                'search',
                'https://www.nintendo.com/us/search/#q=' + A,
                'Поиск игры на сайте Nintendo'
              )
            : null,
        ];
      clear(
        rlDetailElement,
        rlStageElement,
        Z.length
          ? h(
              'div',
              {
                class: 'rl-thumbs',
              },
              Z
            )
          : null,
        h(
          'div',
          {
            class: 'rl-cols',
          },
          h(
            'div',
            {
              class: 'col',
            },
            ...s(c)
          ),
          h(
            'div',
            {
              class: 'col',
            },
            h(
              'table',
              {
                class: 'rl-info',
              },
              h(
                'tbody',
                I.list === 'epic'
                  ? Y('Раздача', 'бесплатно с ' + fmtDay(I.sort) + ' до ' + fmtDay(I.freeUntil))
                  : Y('Выход', c.comingSoon ? dateLabel(I) : (c.date || dateLabel(I)) + ' (вышла)'),
                Y(
                  'Регион',
                  I.region
                    ? {
                        JP: 'Япония',
                        NA: 'Северная Америка',
                        EU: 'Европа',
                        KR: 'Корея',
                        CN: 'Китай',
                        WW: 'весь мир',
                        AS: 'Азия',
                      }[I.region] || I.region
                    : null
                ),
                Y(
                  'Тип',
                  {
                    Port: 'порт на новые платформы',
                    Remaster: 'ремастер',
                    Remake: 'ремейк',
                    Expansion: 'дополнение',
                    DLC: 'дополнение',
                    'Early access': 'ранний доступ',
                    'Full release': 'полный релиз',
                  }[c.type] || null
                ),
                Y('Разработчик', (c.developers || []).join(', ')),
                Y('Издатель', (c.publishers || []).join(', ')),
                Y('Жанры', (c.genres || []).filter(Boolean).join(', ')),
                Y('Платформы', t),
                Y('Цена', c.price),
                Y('Metacritic', c.metacritic != null ? String(c.metacritic) : null)
              )
            ),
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
                  class: 'tiny muted',
                },
                'Проверенные источники'
              ),
              h(
                'div',
                {
                  class: 'row wrap',
                  style: {
                    gap: '6px',
                  },
                },
                c.steam ? v('Steam', 'external-link', c.steam) : null,
                c.steamApp
                  ? btn('Открыть в Steam', {
                      icon: 'app-window',
                      cls: 'sm',
                      onClick: () => window.omni.invoke('shell:launcher', c.steamApp, c.steam),
                    })
                  : null,
                c.gog ? v('GOG', 'external-link', c.gog) : null,
                c.epic ? v('Epic Games Store', 'external-link', c.epic) : null,
                c.epicApp
                  ? btn('Открыть в Epic', {
                      icon: 'app-window',
                      cls: 'sm',
                      onClick: () => window.omni.invoke('shell:launcher', c.epicApp, c.epic),
                    })
                  : null,
                ...V,
                c.sourceUrl
                  ? v(
                      'Источник даты' + (c.sourceName ? ': ' + c.sourceName : ''),
                      'newspaper',
                      c.sourceUrl,
                      c.sourceUrl
                    )
                  : null,
                c.website
                  ? btn('Официальный сайт', {
                      icon: 'globe',
                      cls: 'sm',
                      onClick: () => window.omni.invoke('shell:external', c.website),
                    })
                  : null,
                c.wiki
                  ? btn('Википедия' + (c.wiki.lang === 'en' ? ' (англ.)' : ''), {
                      icon: 'book-open',
                      cls: 'sm',
                      title: c.wiki.description,
                      onClick: () => window.omni.invoke('shell:external', c.wiki.url),
                    })
                  : null
              )
            )
          )
        )
      );
      const a = c.movies.find((C) => C.hls || C.mp4);
      if (c.screenshots[0] || c.header) r(c.screenshots[0] || c.header);
      if (!c.screenshots[0] && !c.header && !a)
        clear(
          rlStageElement,
          h(
            'div',
            {
              class: 'rl-ph big',
            },
            icon('gamepad-2', 48),
            h('span', I.name)
          )
        );
      if (a)
        clear(
          rlStageElement,
          h(
            'button',
            {
              class: 'rl-play',
              onClick: () => K(a),
            },
            h('img', {
              src: a.thumb.replace('.293x165', '.600x338'),
              referrerPolicy: 'no-referrer',
              onError: (C) => (C.target.src = c.header),
            }),
            h('span', icon('play', 30), 'Трейлер')
          )
        );
    }
    api.on('releases.changed', () => j(false));
    await j(false);
  },
};
