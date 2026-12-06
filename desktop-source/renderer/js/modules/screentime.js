import { api, settings } from '../api.js';
import {
  h,
  clear,
  icon,
  btn,
  pageHead,
  guard,
  toggle,
  seg,
  select,
  modal,
  confirmDialog,
  empty,
  progress,
  input,
} from '../ui.js';
const WD = ['вс', 'пн', 'вт', 'ср', 'чт', 'пт', 'сб'],
  RANGES = [
    ['today', 'Сегодня'],
    ['yesterday', 'Вчера'],
    ['week', '7 дней'],
    ['month', '30 дней'],
    ['all', 'Всё время'],
  ];
export function fmt(o, l = false) {
  o = Math.round(o || 0);
  if (o < 60) return o > 0 ? o + ' с' : '0 мин';
  const D = Math.floor(o / 3600),
    W = Math.floor((o % 3600) / 60);
  if (!D) return W + ' мин';
  if (l) return W ? D + 'ч ' + W + 'м' : D + 'ч';
  return W ? D + ' ч ' + W + ' мин' : D + ' ч';
}
const cfg = () => ({
    enabled: true,
    idleMinutes: 5,
    dailyMinutes: 0,
    ignore: [],
    limits: [],
    ...(settings.get().screentime || {}),
  }),
  saveCfg = (o) =>
    guard(() =>
      settings.patch({
        screentime: {
          ...cfg(),
          ...o,
        },
      })
    );
function appIcon(o, l = 28) {
  const stLetterElement = h(
    'span',
    {
      class: 'st-letter',
      style: {
        width: l + 'px',
        height: l + 'px',
        background: hue(o.app),
      },
    },
    (o.title || o.app || '?').trim()[0]?.toUpperCase() || '?'
  );
  if (o.app === 'Windows')
    return h(
      'span',
      {
        class: 'st-letter',
        style: {
          width: l + 'px',
          height: l + 'px',
        },
      },
      icon('monitor', Math.round(l * 0.6))
    );
  if (!o.path) return stLetterElement;
  const stIcoElement = h(
      'span',
      {
        class: 'st-ico',
        style: {
          width: l + 'px',
          height: l + 'px',
        },
      },
      stLetterElement
    ),
    J = Math.round(l * (devicePixelRatio || 1)),
    z = h('img', {
      src: api.url('/fs/icon?size=' + J + '&path=' + encodeURIComponent(o.path)),
      width: l,
      height: l,
      alt: '',
    });
  z.addEventListener('load', () => clear(stIcoElement, z), {
    once: true,
  });
  return stIcoElement;
}
function hue(o = '') {
  let l = 0;
  for (const D of o) l = (l * 31 + D.charCodeAt(0)) >>> 0;
  return 'hsl(' + (l % 360) + ' 55% 45%)';
}
function bars(o, l, { tips = [], onClick: onClick, highlight = -1, avg: avg } = {}) {
  const J = Math.max(60, ...o),
    stBarsElement = h('div', {
      class: 'st-bars',
    });
  o.forEach((P, n) => {
    stBarsElement.appendChild(
      h(
        'div',
        {
          class: ['st-bar', onClick && P > 0 && 'click', n === highlight && 'hl'],
          title: tips[n] || fmt(P),
          onClick: onClick && P > 0 ? () => onClick(n) : null,
        },
        h(
          'div',
          {
            class: 'st-bar-track',
          },
          h('i', {
            style: {
              height: (P > 0 ? Math.max(2, (P / J) * 100) : 0) + '%',
            },
          })
        ),
        h(
          'span',
          {
            class: 'st-bar-l',
          },
          l[n] ?? ''
        )
      )
    );
  });
  if (avg > 0)
    stBarsElement.appendChild(
      h(
        'div',
        {
          class: 'st-avg',
          style: {
            bottom: 'calc(18px + (100% - 18px) * ' + Math.min(1, avg / J) + ')',
          },
        },
        h('span', 'в среднем ' + fmt(avg, true))
      )
    );
  return stBarsElement;
}
export default {
  async mount(root) {
    let l = 'today',
      D = null,
      W = null,
      J = await api.get('/screentime/live').catch(() => null);
    const z = seg(RANGES, l, (i) => {
        l = i;
        D = null;
        m();
      }),
      stLiveElement = h('div', {
        class: 'st-live',
      }),
      n = h('div', {
        class: 'grid c4',
      }),
      S = h('div', {
        class: 'card',
      }),
      j = h('div', {
        class: 'card',
      });
    clear(
      root,
      pageHead(
        'hourglass',
        'Экранное время',
        'Сколько времени вы проводите в каждой программе. Считается само; время, когда вы отошли, не учитывается',
        [
          btn('Настройки', {
            icon: 'settings-2',
            onClick: U,
          }),
        ]
      ),
      h(
        'div',
        {
          class: 'row between wrap mb',
        },
        z,
        stLiveElement
      ),
      n,
      h(
        'div',
        {
          class: 'grid st-main mt',
        },
        S,
        j
      )
    );
    function g() {
      const i = cfg();
      if (!i.enabled)
        return clear(
          stLiveElement,
          h(
            'span',
            {
              class: 'badge warn',
            },
            icon('pause'),
            'Учёт выключен'
          ),
          btn('Включить', {
            cls: 'sm',
            onClick: () =>
              saveCfg({
                enabled: true,
              }).then(g),
          })
        );
      if (!J) return clear(stLiveElement);
      clear(
        stLiveElement,
        J.away
          ? h(
              'span',
              {
                class: 'badge',
              },
              icon('coffee'),
              'Вы отошли — время не идёт'
            )
          : J.app
            ? h(
                'span',
                {
                  class: 'badge accent',
                },
                h('i', {
                  class: 'st-dot',
                }),
                'Сейчас: ' + J.title,
                h(
                  'b',
                  {
                    class: 'mono',
                  },
                  ' · ' + fmt(J.appToday)
                )
              )
            : null,
        h(
          'span',
          {
            class: 'muted small',
          },
          'Сегодня всего ',
          h(
            'b',
            {
              class: 'mono',
            },
            fmt(J.today)
          )
        )
      );
    }
    async function m() {
      const i = D ? 'day=' + D : 'range=' + l;
      W = await api.get('/screentime/stats?' + i).catch((error) => ({
        error: error.message,
      }));
      X();
    }
    function x(i, s, M) {
      return h(
        'div',
        {
          class: 'card stat',
        },
        h(
          'div',
          {
            class: 'label',
          },
          i
        ),
        h(
          'div',
          {
            class: 'value',
          },
          s
        ),
        M
          ? h(
              'div',
              {
                class: 'muted small',
              },
              M
            )
          : null
      );
    }
    function X() {
      g();
      if (!W || W.error) {
        clear(n);
        clear(S, empty('alert-triangle', 'Не удалось получить данные', W?.error || ''));
        clear(j);
        return;
      }
      const s = W.from === W.to,
        M = W.apps[0],
        I = cfg();
      clear(
        n,
        x(
          s ? 'За день' : 'Всего',
          fmt(W.total),
          s && I.dailyMinutes > 0
            ? 'лимит ' +
                fmt(I.dailyMinutes * 60) +
                ' · ' +
                Math.round((W.total / (I.dailyMinutes * 60)) * 100) +
                '%'
            : !s
              ? W.activeDays + ' дн. за компьютером'
              : null
        ),
        s
          ? x('Первое и последнее', W.first ? W.first + ' – ' + W.last : '—', 'активность за день')
          : x('В среднем за день', fmt(W.avg), 'по дням, когда компьютер был включён'),
        x(
          'Переключений',
          W.switches.toLocaleString('ru-RU'),
          W.total > 3600
            ? '≈ ' + Math.round(W.switches / (W.total / 3600)) + ' в час'
            : 'между программами'
        ),
        x(
          'Больше всего',
          M ? M.title : '—',
          M ? fmt(M.sec) + ' · ' + Math.round((M.sec / Math.max(1, W.total)) * 100) + '%' : null
        )
      );
      const u = D
        ? new Date(D).toLocaleDateString('ru-RU', {
            weekday: 'long',
            day: 'numeric',
            month: 'long',
          })
        : null;
      let q;
      if (s) {
        const Q = W.hours.map((K, Z) => (Z % 3 === 0 ? String(Z) : '')),
          r = W.hours.map(
            (K, Z) =>
              String(Z).padStart(2, '0') + ':00–' + String(Z + 1).padStart(2, '0') + ':00 — ' + fmt(K)
          );
        q = bars(W.hours, Q, {
          tips: r,
          highlight: !D && l === 'today' ? new Date().getHours() : -1,
        });
      } else {
        const days = W.days,
          Z = days.length > 31,
          Y = Z ? [] : days.map((v) => [v]);
        if (Z) {
          for (let v = 0; v < days.length; v += 7) Y.push(days.slice(v, v + 7));
        }
        const G = Y.map((V) => V.reduce((C, L) => C + L.total, 0)),
          t = Y.map((V, d) => {
            const date = new Date(V[0].date);
            if (Z)
              return d % Math.ceil(Y.length / 10) === 0
                ? date.toLocaleDateString('ru-RU', {
                    day: 'numeric',
                    month: 'short',
                  })
                : '';
            return days.length <= 7 ? WD[date.getDay()] : d % 3 === 0 ? String(date.getDate()) : '';
          }),
          A = Y.map(
            (V, d) =>
              '' +
              new Date(V[0].date).toLocaleDateString('ru-RU', {
                day: 'numeric',
                month: 'long',
                weekday: Z ? undefined : 'short',
              }) +
              (Z
                ? ' – ' +
                  new Date(V.at(-1).date).toLocaleDateString('ru-RU', {
                    day: 'numeric',
                    month: 'long',
                  })
                : '') +
              ': ' +
              fmt(G[d])
          );
        q = bars(G, t, {
          tips: A,
          avg: Z ? 0 : W.avg,
          onClick: Z
            ? null
            : (V) => {
                D = Y[V][0].date;
                m();
              },
        });
      }
      clear(
        S,
        h(
          'div',
          {
            class: 'card-head',
          },
          h('h3', u ? u[0].toUpperCase() + u.slice(1) : s ? 'По часам' : 'По дням'),
          h(
            'div',
            {
              class: 'actions',
            },
            D
              ? btn('Назад', {
                  cls: 'sm',
                  icon: 'arrow-left',
                  onClick: () => {
                    D = null;
                    m();
                  },
                })
              : null,
            !s && !D && W.days.length <= 31
              ? h(
                  'span',
                  {
                    class: 'muted small',
                  },
                  'нажмите на день, чтобы открыть его'
                )
              : null
          )
        ),
        W.total > 0
          ? q
          : empty(
              'hourglass',
              'Пока пусто',
              l === 'today' && !D
                ? 'Время начнёт копиться, как только вы поработаете в какой-нибудь программе'
                : 'За этот период ничего не записано'
            )
      );
      const stAppsElement = h('div', {
          class: 'st-apps',
        }),
        H = M?.sec || 1;
      for (const V of W.apps.slice(0, 60)) {
        const limit = V.limit,
          C = limit && s && V.sec >= limit.minutes * 60;
        stAppsElement.appendChild(
          h(
            'div',
            {
              class: 'st-row',
              onClick: () => F(V),
            },
            appIcon(V),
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
                  class: 'row between',
                },
                h(
                  'span',
                  {
                    class: 'ellipsis',
                    title: V.app,
                  },
                  V.title
                ),
                h(
                  'b',
                  {
                    class: 'mono small',
                  },
                  fmt(V.sec)
                )
              ),
              h(
                'div',
                {
                  class: 'row',
                  style: {
                    gap: '8px',
                  },
                },
                h(
                  'div',
                  {
                    class: 'grow',
                  },
                  progress((V.sec / H) * 100, C ? 'danger' : 'st')
                ),
                limit
                  ? h(
                      'span',
                      {
                        class: ['badge', C ? 'danger' : ''],
                        title: limit.block ? 'Закрывать после лимита' : 'Уведомлять',
                      },
                      icon(limit.block ? 'lock' : 'bell'),
                      fmt(limit.minutes * 60, true)
                    )
                  : null
              )
            )
          )
        );
      }
      clear(
        j,
        h(
          'div',
          {
            class: 'card-head',
          },
          h('h3', 'Программы'),
          h(
            'div',
            {
              class: 'actions',
            },
            h(
              'span',
              {
                class: 'muted small',
              },
              W.apps.length ? W.apps.length + ' шт.' : ''
            )
          )
        ),
        W.apps.length
          ? stAppsElement
          : h(
              'div',
              {
                class: 'muted small',
              },
              'Нет данных за этот период'
            )
      );
    }
    async function F(i) {
      const M = D ? 'day=' + D : 'range=' + l,
        I = await api
          .get('/screentime/stats?' + M + '&app=' + encodeURIComponent(i.app))
          .catch(() => null),
        u = cfg(),
        y = (u.limits || []).find((Y) => Y.app.toLowerCase() === i.app.toLowerCase());
      let H = y?.minutes || 0,
        Q = !!y?.block;
      const r = W.from === W.to,
        K = [
          [0, 'Без лимита'],
          [15, '15 минут'],
          [30, '30 минут'],
          [45, '45 минут'],
          [60, '1 час'],
          [90, '1,5 часа'],
          [120, '2 часа'],
          [180, '3 часа'],
          [240, '4 часа'],
          [360, '6 часов'],
        ];
      if (H && !K.some(([Y]) => Y === H)) K.push([H, fmt(H * 60)]);
      const Z = h(
        'div',
        {
          class: 'col',
          style: {
            gap: '14px',
          },
        },
        h(
          'div',
          {
            class: 'row',
          },
          appIcon(i, 40),
          h(
            'div',
            h('b', i.title),
            h(
              'div',
              {
                class: 'muted small mono',
              },
              i.path || i.app
            )
          )
        ),
        h(
          'div',
          {
            class: 'row wrap',
            style: {
              gap: '18px',
            },
          },
          h(
            'div',
            h(
              'div',
              {
                class: 'muted small',
              },
              r ? 'За день' : 'За период'
            ),
            h(
              'b',
              {
                style: {
                  fontSize: '20px',
                },
              },
              fmt(i.sec)
            )
          ),
          I && !r
            ? h(
                'div',
                h(
                  'div',
                  {
                    class: 'muted small',
                  },
                  'В среднем'
                ),
                h(
                  'b',
                  {
                    style: {
                      fontSize: '20px',
                    },
                  },
                  fmt(I.avg)
                )
              )
            : null,
          h(
            'div',
            h(
              'div',
              {
                class: 'muted small',
              },
              'Доля'
            ),
            h(
              'b',
              {
                style: {
                  fontSize: '20px',
                },
              },
              Math.round((i.sec / Math.max(1, W.total)) * 100) + '%'
            )
          )
        ),
        I
          ? h(
              'div',
              h(
                'div',
                {
                  class: 'muted small',
                  style: {
                    marginBottom: '6px',
                  },
                },
                'В какое время суток'
              ),
              bars(
                I.hours,
                I.hours.map((Y, G) => (G % 3 === 0 ? String(G) : '')),
                {
                  tips: I.hours.map((Y, G) => String(G).padStart(2, '0') + ':00 — ' + fmt(Y)),
                }
              )
            )
          : null,
        h(
          'div',
          {
            class: 'card tight col',
            style: {
              gap: '10px',
            },
          },
          h(
            'div',
            {
              class: 'row between',
            },
            h('b', 'Лимит на день'),
            select(K, H, (Y) => {
              H = Number(Y);
            })
          ),
          h(
            'label',
            {
              class: 'row',
            },
            toggle(Q, (Y) => {
              Q = Y;
            }),
            h(
              'span',
              'Закрывать программу, когда лимит исчерпан ',
              h(
                'span',
                {
                  class: 'muted small',
                },
                '(иначе только уведомление)'
              )
            )
          ),
          i.app === 'OmniSliv' || i.app === 'Windows'
            ? h(
                'div',
                {
                  class: 'muted small',
                },
                'Эту программу закрывать не будем — только уведомим'
              )
            : null
        )
      );
      modal({
        title: 'Экранное время',
        icon: 'hourglass',
        body: Z,
        key: 'st-app',
        actions: [
          {
            label: 'Не учитывать',
            icon: 'eye-off',
            onClick: async () => {
              if (
                !(await confirmDialog(
                  '«' +
                    i.title +
                    '» больше не будет учитываться. Уже собранное время можно оставить или стереть.',
                  {
                    title: 'Не учитывать программу',
                    ok: 'Не учитывать',
                  }
                ))
              )
                return false;
              await saveCfg({
                ignore: [...new Set([...(u.ignore || []), i.app])],
              });
              if (
                await confirmDialog('Стереть и уже накопленное время этой программы?', {
                  title: 'Стереть историю',
                  ok: 'Стереть',
                  danger: true,
                })
              )
                await guard(() =>
                  api.post('/screentime/forget', {
                    app: i.app,
                  })
                );
              m();
            },
          },
          {
            label: 'Сохранить',
            primary: true,
            onClick: async () => {
              const Y = (u.limits || []).filter((G) => G.app.toLowerCase() !== i.app.toLowerCase());
              if (H > 0)
                Y.push({
                  app: i.app,
                  minutes: H,
                  block: Q && i.app !== 'OmniSliv' && i.app !== 'Windows',
                });
              await saveCfg({
                limits: Y,
              });
              m();
            },
          },
        ],
      });
    }
    async function U() {
      const i = cfg(),
        s = await api.get('/screentime/apps').catch(() => []),
        M = (t) => s.find((A) => A.app.toLowerCase() === t.toLowerCase())?.title || t;
      let I = [...(i.ignore || [])],
        u = [...(i.limits || [])];
      const q = h('div', {
          class: 'col',
          style: {
            gap: '6px',
          },
        }),
        y = h('div', {
          class: 'col',
          style: {
            gap: '6px',
          },
        }),
        H = () =>
          clear(
            q,
            I.length
              ? I.map((t) =>
                  h(
                    'div',
                    {
                      class: 'row between',
                    },
                    h(
                      'span',
                      M(t),
                      h(
                        'span',
                        {
                          class: 'muted small',
                        },
                        ' · ' + t
                      )
                    ),
                    btn('', {
                      cls: 'sm ghost icon',
                      icon: 'x',
                      title: 'Снова учитывать',
                      onClick: () => {
                        I = I.filter((A) => A !== t);
                        H();
                      },
                    })
                  )
                )
              : h(
                  'div',
                  {
                    class: 'muted small',
                  },
                  'Все программы учитываются'
                )
          ),
        Q = () =>
          clear(
            y,
            u.length
              ? u.map((t) =>
                  h(
                    'div',
                    {
                      class: 'row between',
                    },
                    h(
                      'span',
                      M(t.app),
                      h(
                        'span',
                        {
                          class: 'muted small',
                        },
                        ' · ' + fmt(t.minutes * 60) + (t.block ? ', закрывать' : '')
                      )
                    ),
                    btn('', {
                      cls: 'sm ghost icon',
                      icon: 'x',
                      title: 'Убрать лимит',
                      onClick: () => {
                        u = u.filter((A) => A !== t);
                        Q();
                      },
                    })
                  )
                )
              : h(
                  'div',
                  {
                    class: 'muted small',
                  },
                  'Лимит задаётся в карточке программы — нажмите на неё в списке'
                )
          );
      H();
      Q();
      const r = select(
        [
          ['', 'Добавить программу…'],
          ...s.filter((t) => !I.includes(t.app)).map((t) => [t.app, t.title]),
        ],
        '',
        (t, A) => {
          t && !I.includes(t) && (I.push(t), H());
          A.value = '';
        }
      );
      let K = i.enabled !== false,
        Z = i.idleMinutes || 5,
        Y = i.dailyMinutes || 0;
      const G = h(
        'div',
        {
          class: 'col',
          style: {
            gap: '16px',
          },
        },
        h(
          'label',
          {
            class: 'row',
          },
          toggle(K, (t) => {
            K = t;
          }),
          'Вести учёт экранного времени'
        ),
        h(
          'div',
          {
            class: 'row between',
          },
          h(
            'div',
            h('b', 'Считать, что вы отошли'),
            h(
              'div',
              {
                class: 'muted small',
              },
              'если нет движения мыши и нажатий. Игры и видео на весь экран — не в счёт'
            )
          ),
          select(
            [
              [1, 'через 1 мин'],
              [2, 'через 2 мин'],
              [3, 'через 3 мин'],
              [5, 'через 5 мин'],
              [10, 'через 10 мин'],
              [15, 'через 15 мин'],
              [30, 'через 30 мин'],
            ],
            Z,
            (t) => {
              Z = Number(t);
            }
          )
        ),
        h(
          'div',
          {
            class: 'row between',
          },
          h(
            'div',
            h('b', 'Лимит на весь день'),
            h(
              'div',
              {
                class: 'muted small',
              },
              'уведомление за 5 минут и когда время вышло'
            )
          ),
          select(
            [
              [0, 'Без лимита'],
              [120, '2 часа'],
              [180, '3 часа'],
              [240, '4 часа'],
              [360, '6 часов'],
              [480, '8 часов'],
              [600, '10 часов'],
              [720, '12 часов'],
            ],
            Y,
            (t) => {
              Y = Number(t);
            }
          )
        ),
        h(
          'div',
          h('b', 'Лимиты программ'),
          h(
            'div',
            {
              class: 'mt-s',
            },
            y
          )
        ),
        h(
          'div',
          h(
            'div',
            {
              class: 'row between',
            },
            h('b', 'Не учитывать'),
            r
          ),
          h(
            'div',
            {
              class: 'mt-s',
            },
            q
          )
        ),
        h(
          'div',
          {
            class: 'banner',
          },
          icon('shield-check'),
          'Записываются только названия программ и секунды — без заголовков окон и адресов сайтов. Данные лежат на этом компьютере и попадают в бекап OmniSliv.'
        ),
        h(
          'div',
          {
            class: 'row wrap',
          },
          btn('Экспорт в CSV', {
            icon: 'file-spreadsheet',
            onClick: f,
          }),
          btn('Стереть всю историю', {
            icon: 'trash-2',
            cls: 'danger',
            onClick: async () => {
              if (
                !(await confirmDialog(
                  'Вся история экранного времени будет удалена без возможности восстановления.',
                  {
                    title: 'Стереть историю',
                    ok: 'Стереть',
                    danger: true,
                  }
                ))
              )
                return;
              await guard(() => api.post('/screentime/forget', {}), 'История стёрта');
              m();
            },
          })
        )
      );
      modal({
        title: 'Настройки экранного времени',
        icon: 'settings-2',
        body: G,
        key: 'st-settings',
        actions: [
          {
            label: 'Сохранить',
            primary: true,
            onClick: async () => {
              await saveCfg({
                enabled: K,
                idleMinutes: Z,
                dailyMinutes: Y,
                ignore: I,
                limits: u,
              });
              m();
            },
          },
        ],
      });
    }
    async function f() {
      const i = await window.omni.invoke('dialog:save', {
        title: 'Экспорт экранного времени',
        defaultPath: 'экранное время.csv',
        filters: [
          {
            name: 'CSV',
            extensions: ['csv'],
          },
        ],
      });
      if (!i) return;
      await guard(async () => {
        const s = (await (await fetch(api.url('/screentime/export.csv'))).text()).replace(/^﻿/, '');
        await api.post('/fs/write', {
          path: i,
          text: s,
          encoding: 'utf-8-bom',
        });
      }, 'Экспортировано');
    }
    api.on('screentime.live', (i) => {
      J = i;
      g();
    });
    settings.onChange(() => g());
    this._reload = m;
    await m();
  },
  show() {
    this._reload?.();
  },
};
