import { api } from '../api.js';
import {
  h,
  clear,
  icon,
  btn,
  pageHead,
  seg,
  tabs,
  modal,
  field,
  input,
  toggle,
  confirmDialog,
  guard,
  toast,
} from '../ui.js';
import { actionsEditor } from '../actions.js';
import { money, timesOn } from '../work.js';
import { mountWork, dayWork, shiftTitle, payTitle, payoutsIn, selectJob } from './calendar-work.js';
const MONTHS = [
    'Январь',
    'Февраль',
    'Март',
    'Апрель',
    'Май',
    'Июнь',
    'Июль',
    'Август',
    'Сентябрь',
    'Октябрь',
    'Ноябрь',
    'Декабрь',
  ],
  WD = ['Пн', 'Вт', 'Ср', 'Чт', 'Пт', 'Сб', 'Вс'],
  COLORS = ['#7c5cff', '#3b82f6', '#22c55e', '#f59e0b', '#ef4444', '#ec4899', '#14b8a6', '#64748b'],
  REMINDERS = [
    [0, 'В момент начала'],
    [5, '5 мин'],
    [15, '15 мин'],
    [30, '30 мин'],
    [60, '1 час'],
    [180, '3 часа'],
    [1440, '1 день'],
    [10080, '1 неделя'],
  ],
  REPEAT = [
    ['none', 'Не повторять'],
    ['daily', 'Каждый день'],
    ['weekdays', 'По будням'],
    ['weekly', 'Каждую неделю'],
    ['monthly', 'Каждый месяц'],
    ['yearly', 'Каждый год'],
  ],
  pad = (o) => String(o).padStart(2, '0'),
  isoDate = (o) => o.getFullYear() + '-' + pad(o.getMonth() + 1) + '-' + pad(o.getDate()),
  sameDay = (o, l) =>
    o.getFullYear() === l.getFullYear() && o.getMonth() === l.getMonth() && o.getDate() === l.getDate(),
  startOfWeek = (o) => {
    const date = new Date(o);
    date.setHours(0, 0, 0, 0);
    date.setDate(date.getDate() - ((date.getDay() + 6) % 7));
    return date;
  };
function occurrences(o, l, D) {
  const date = new Date(o.start),
    J = o.end ? new Date(o.end) - date : 3600000,
    z = [];
  if (!o.repeat || o.repeat === 'none') {
    if (date <= D && date.getTime() + J >= l.getTime())
      z.push({
        ev: o,
        start: date,
        end: new Date(date.getTime() + J),
      });
    return z;
  }
  for (let date2 = new Date(l); date2 <= D; date2.setDate(date2.getDate() + 1)) {
    if (date2 < new Date(date.getFullYear(), date.getMonth(), date.getDate())) continue;
    const n = date2.getDay(),
      S =
        o.repeat === 'daily' ||
        (o.repeat === 'weekdays' && n > 0 && n < 6) ||
        (o.repeat === 'weekly' && n === date.getDay()) ||
        (o.repeat === 'monthly' && date2.getDate() === date.getDate()) ||
        (o.repeat === 'yearly' &&
          date2.getDate() === date.getDate() &&
          date2.getMonth() === date.getMonth());
    if (S) {
      const date3 = new Date(
        date2.getFullYear(),
        date2.getMonth(),
        date2.getDate(),
        date.getHours(),
        date.getMinutes()
      );
      z.push({
        ev: o,
        start: date3,
        end: new Date(date3.getTime() + J),
      });
    }
  }
  return z;
}
function parseQuick(o) {
  const date = new Date();
  let date2 = new Date(date.getFullYear(), date.getMonth(), date.getDate()),
    W = null,
    J = ' ' + o + ' ';
  const z = (S, j) => {
    const g = J.match(S);
    g && (j(g), (J = J.replace(g[0], ' ')));
  };
  z(/\s(послезавтра)\s/i, () => date2.setDate(date2.getDate() + 2));
  z(/\s(завтра)\s/i, () => date2.setDate(date2.getDate() + 1));
  z(/\s(сегодня)\s/i, () => {});
  const P = {
    понедельник: 1,
    вторник: 2,
    сред: 3,
    четверг: 4,
    пятниц: 5,
    суббот: 6,
    воскресень: 0,
  };
  z(
    /\s(?:в|во)?\s*(понедельник|вторник|среду|сред[ау]|четверг|пятницу|пятниц[ау]|субботу|суббот[ау]|воскресенье)\s/i,
    (S) => {
      const j = Object.keys(P).find((x) => S[1].toLowerCase().startsWith(x)),
        g = (P[j] - date2.getDay() + 7) % 7 || 7;
      date2.setDate(date2.getDate() + g);
    }
  );
  z(/\s(\d{1,2})\.(\d{1,2})(?:\.(\d{2,4}))?\s/, (S) => {
    const j = S[3] ? (S[3].length === 2 ? 2000 + +S[3] : +S[3]) : date.getFullYear();
    date2 = new Date(j, +S[2] - 1, +S[1]);
    if (!S[3] && date2 < new Date(date.getFullYear(), date.getMonth(), date.getDate()))
      date2.setFullYear(j + 1);
  });
  z(/\s(?:через)\s+(\d+)\s*(дн|день|дня|дней|недел)/i, (S) =>
    date2.setDate(date2.getDate() + +S[1] * (S[2].startsWith('недел') ? 7 : 1))
  );
  z(/\s(?:в\s*)?(\d{1,2})[:.](\d{2})\s/, (S) => (W = [+S[1], +S[2]]));
  z(/\sв\s(\d{1,2})\s?(?:час|ч)?\s/, (S) => (W = [+S[1], 0]));
  const n = J.replace(/\s+/g, ' ').trim() || 'Событие';
  if (W) date2.setHours(W[0], W[1]);
  return {
    title: n,
    start: date2,
    allDay: !W,
  };
}
let view = 'month',
  cursor = new Date(),
  tab = 'cal';
export default {
  async mount(root) {
    let l = [];
    const D = [],
      W = h('div'),
      J = h('h2', {
        style: {
          margin: 0,
          minWidth: '220px',
        },
      }),
      z = h('div', {
        class: 'col',
      }),
      P = input({
        placeholder: 'Быстро: «Созвон завтра в 15:30», «ДР мамы 12.05», «Спортзал в пятницу 19:00»',
        cls: 'grow',
        onEnter: async (y) => {
          if (!y.trim()) return;
          const H = parseQuick(y),
            c = {
              title: H.title,
              start: x(H.start),
              end: x(new Date(H.start.getTime() + 3600000)),
              allDay: H.allDay,
              color: COLORS[0],
              repeat: 'none',
              reminders: H.allDay ? [1440] : [15],
              notes: '',
            };
          await guard(async () => {
            await api.store.put('events', c);
            P.value = '';
            await F();
            toast(
              'Событие добавлено',
              c.title +
                ' — ' +
                H.start.toLocaleString('ru-RU', {
                  dateStyle: 'medium',
                  timeStyle: H.allDay ? undefined : 'short',
                }),
              'success'
            );
          });
        },
      }),
      n = h('div'),
      S = h('div'),
      j = tabs(
        [
          ['cal', 'Календарь', 'calendar-days'],
          ['work', 'Графики', 'calendar-range'],
        ],
        tab,
        (y) => m(y)
      ),
      g = (y) => {
        if (y) selectJob(y);
        j.set('work');
        m('work');
      };
    function m(y) {
      tab = y;
      n.style.display = y === 'cal' ? '' : 'none';
      S.style.display = y === 'work' ? '' : 'none';
      if (y === 'work')
        mountWork(S, {
          jobs: D,
          onChanged: () => q(),
        });
    }
    clear(
      root,
      pageHead(
        'calendar-days',
        'Календарь',
        'События с повторами и напоминаниями, рабочие смены и дни зарплаты. Напоминания приходят, даже если окно свёрнуто в трей.',
        [
          btn('Виджет на рабочий стол', {
            icon: 'app-window',
            onClick: () => window.omni.invoke('widget:open', 'calendar'),
          }),
          btn('Новое событие', {
            icon: 'plus',
            cls: 'primary',
            onClick: () => {
              tab !== 'cal' && (j.set('cal'), m('cal'));
              i();
            },
          }),
        ]
      ),
      h(
        'div',
        {
          class: 'mb',
        },
        j
      ),
      n,
      S
    );
    n.style.display = tab === 'cal' ? '' : 'none';
    S.style.display = tab === 'work' ? '' : 'none';
    clear(
      n,
      h(
        'div',
        {
          class: 'row mb',
        },
        icon('sparkles'),
        P
      ),
      h(
        'div',
        {
          class: 'cal-layout',
        },
        h(
          'div',
          {
            class: 'card',
          },
          h(
            'div',
            {
              class: 'row mb',
            },
            btn('', {
              icon: 'chevron-left',
              cls: 'icon',
              onClick: () => X(-1),
            }),
            btn('Сегодня', {
              onClick: () => {
                cursor = new Date();
                q();
              },
            }),
            btn('', {
              icon: 'chevron-right',
              cls: 'icon',
              onClick: () => X(1),
            }),
            J,
            h('div', {
              class: 'grow',
            }),
            seg(
              [
                ['month', 'Месяц'],
                ['week', 'Неделя'],
              ],
              view,
              (y) => {
                view = y;
                q();
              }
            )
          ),
          W
        ),
        h(
          'div',
          {
            class: 'card',
          },
          h('h3', 'Ближайшие 14 дней'),
          z
        )
      )
    );
    const x = (y) => isoDate(y) + 'T' + pad(y.getHours()) + ':' + pad(y.getMinutes()),
      X = (y) => {
        if (view === 'month') cursor = new Date(cursor.getFullYear(), cursor.getMonth() + y, 1);
        else cursor = new Date(cursor.getTime() + y * 7 * 86400000);
        q();
      };
    async function F() {
      const [y, H] = await Promise.all([
        api.store.list('events').catch(() => []),
        api.store.list('jobs').catch(() => []),
      ]);
      l = y;
      D.splice(0, D.length, ...H.sort((left, right) => (left.createdAt || 0) - (right.createdAt || 0)));
      q();
      m(tab);
    }
    const U = (y) => {
        const H = dayWork(D, y);
        return H.length
          ? h(
              'div',
              {
                class: 'cal-shifts',
              },
              H.map((c) =>
                h('span', {
                  class: ['cal-shift', c.extra && 'extra'],
                  style: {
                    '--c': c.job.color,
                  },
                  title: shiftTitle(c.job, y) + (c.extra ? ' (лишняя)' : ''),
                  onClick: (event) => {
                    event.stopPropagation();
                    g(c.job.id);
                  },
                })
              )
            )
          : null;
      },
      f = (y) =>
        h(
          'div',
          {
            class: 'cal-pay',
            style: {
              '--c': y.job.color,
            },
            title: payTitle(y),
            onClick: (event) => {
              event.stopPropagation();
              g(y.job.id);
            },
          },
          icon('banknote', 11),
          h('span', '+' + money(y.amount, y.job.pay?.currency))
        );
    function i(y, H) {
      const c = !y,
        Q = H || new Date();
      if (!y) {
        const date = new Date(Q);
        if (!H) date.setHours(date.getHours() + 1, 0, 0, 0);
        else date.setHours(9, 0, 0, 0);
        y = {
          title: '',
          start: x(date),
          end: x(new Date(date.getTime() + 3600000)),
          allDay: false,
          color: COLORS[0],
          repeat: 'none',
          reminders: [15],
          notes: '',
          actions: [],
        };
      }
      y = structuredClone(y);
      const r = input({
          value: y.title,
          placeholder: 'Название события',
        }),
        K = input({
          type: 'datetime-local',
          value: y.start.slice(0, 16),
        }),
        Z = input({
          type: 'datetime-local',
          value: (y.end || y.start).slice(0, 16),
        }),
        Y = toggle(y.allDay),
        G = h(
          'select',
          {
            class: 'select',
          },
          REPEAT.map(([k, B]) =>
            h(
              'option',
              {
                value: k,
                selected: k === y.repeat,
              },
              B
            )
          )
        ),
        t = new Set(y.reminders || []),
        A = h('div', {
          class: 'row wrap',
        }),
        v = () =>
          clear(
            A,
            REMINDERS.map(([k, B]) =>
              h(
                'span',
                {
                  class: ['chip', t.has(k) && 'active'],
                  onClick: () => {
                    t.has(k) ? t.delete(k) : t.add(k);
                    v();
                  },
                },
                B
              )
            )
          );
      v();
      let V = y.color || COLORS[0];
      const a = h('div', {
          class: 'row',
        }),
        d = () =>
          clear(
            a,
            COLORS.map((k) =>
              h('span', {
                class: 'swatch',
                style: {
                  background: k,
                  outline: k === V ? '2px solid var(--text)' : 'none',
                  outlineOffset: '2px',
                },
                onClick: () => {
                  V = k;
                  d();
                },
              })
            )
          );
      d();
      const C = h('textarea', {
          class: 'input',
          rows: 3,
          placeholder: 'Заметки',
          value: y.notes || '',
        }),
        L = actionsEditor(y.actions || [], {
          compact: true,
        }),
        w = h(
          'details',
          h(
            'summary',
            {
              class: 'small dim',
              style: {
                cursor: 'pointer',
              },
            },
            'Действия при наступлении события (запуск программ, рабочее пространство…)'
          ),
          h(
            'div',
            {
              class: 'mt-s',
            },
            L
          )
        ),
        R = [
          {
            label: 'Отмена',
          },
        ];
      if (!c)
        R.unshift({
          label: 'Удалить',
          danger: true,
          onClick: async () => {
            if (
              !(await confirmDialog('Удалить событие?', {
                danger: true,
              }))
            )
              return false;
            await api.store.del('events', y.id);
            await F();
          },
        });
      R.push({
        label: 'Сохранить',
        primary: true,
        onClick: async () => {
          if (!r.value.trim()) throw new Error('Введите название');
          Object.assign(y, {
            title: r.value.trim(),
            start: K.value,
            end: Z.value || K.value,
            allDay: Y.input.checked,
            repeat: G.value,
            reminders: [...t],
            color: V,
            notes: C.value,
            actions: L.get(),
          });
          await api.store.put('events', y);
          await F();
        },
      });
      modal({
        title: c ? 'Новое событие' : 'Событие',
        icon: 'calendar-plus',
        wide: true,
        actions: R,
        body: [
          r,
          h(
            'div',
            {
              class: 'grid c2',
            },
            field('Начало', K),
            field('Конец', Z)
          ),
          h(
            'div',
            {
              class: 'row',
            },
            h(
              'label',
              {
                class: 'row',
              },
              Y,
              'Весь день'
            ),
            h('div', {
              class: 'grow',
            }),
            field('Повтор', G)
          ),
          field('Напомнить за', A),
          field('Цвет', a),
          C,
          w,
        ],
      });
    }
    function s(y) {
      return h(
        'div',
        {
          class: 'cal-ev',
          style: {
            '--c': y.ev.color || COLORS[0],
          },
          title: y.ev.title,
          onClick: (event) => {
            event.stopPropagation();
            i(y.ev);
          },
        },
        y.ev.allDay ? '' : h('b', pad(y.start.getHours()) + ':' + pad(y.start.getMinutes()) + ' '),
        y.ev.title,
        y.ev.repeat && y.ev.repeat !== 'none' ? icon('repeat', 10) : null
      );
    }
    function M() {
      const date = new Date(cursor.getFullYear(), cursor.getMonth(), 1),
        H = startOfWeek(date),
        date2 = new Date(H.getTime() + 42 * 86400000 - 1),
        Q = l.flatMap((Y) => occurrences(Y, H, date2)),
        r = payoutsIn(D, H, date2);
      J.textContent = MONTHS[cursor.getMonth()] + ' ' + cursor.getFullYear();
      const date3 = new Date(),
        Z = [];
      for (let Y = 0; Y < 42; Y++) {
        const date4 = new Date(H.getFullYear(), H.getMonth(), H.getDate() + Y),
          t = Q.filter((V) => sameDay(V.start, date4)).sort((left, right) => left.start - right.start),
          A = r.filter((V) => sameDay(V.date, date4)),
          v = Math.max(1, 4 - A.length);
        Z.push(
          h(
            'div',
            {
              class: [
                'cal-cell',
                date4.getMonth() !== cursor.getMonth() && 'other',
                sameDay(date4, date3) && 'today',
                (date4.getDay() === 0 || date4.getDay() === 6) && 'weekend',
              ],
              onDblclick: () => i(null, date4),
            },
            h(
              'div',
              {
                class: 'cal-top',
              },
              h(
                'div',
                {
                  class: 'cal-day',
                },
                date4.getDate()
              ),
              U(date4)
            ),
            A.map(f),
            t.slice(0, v).map(s),
            t.length > v
              ? h(
                  'div',
                  {
                    class: 'tiny muted',
                  },
                  'ещё ' + (t.length - v)
                )
              : null
          )
        );
      }
      clear(
        W,
        h(
          'div',
          {
            class: 'cal-head',
          },
          WD.map((V) => h('div', V))
        ),
        h(
          'div',
          {
            class: 'cal-grid',
          },
          Z
        ),
        h(
          'div',
          {
            class: 'tiny muted mt-s',
          },
          'Двойной клик по дню — новое событие'
        )
      );
    }
    function I() {
      const y = startOfWeek(cursor),
        date = new Date(y.getTime() + 7 * 86400000 - 1);
      J.textContent =
        y.toLocaleDateString('ru-RU', {
          day: 'numeric',
          month: 'short',
        }) +
        ' — ' +
        date.toLocaleDateString('ru-RU', {
          day: 'numeric',
          month: 'short',
          year: 'numeric',
        });
      const c = l.flatMap((K) => occurrences(K, y, date)),
        Q = payoutsIn(D, y, date),
        r = [];
      for (let K = 0; K < 7; K++) {
        const date2 = new Date(y.getFullYear(), y.getMonth(), y.getDate() + K),
          Y = c.filter((A) => sameDay(A.start, date2)),
          wkColElement = h('div', {
            class: 'wk-col',
            onDblclick: (event) => {
              const v = event.currentTarget.getBoundingClientRect(),
                V = Math.floor(((event.clientY - v.top) / v.height) * 24),
                date3 = new Date(date2);
              date3.setHours(V, 0, 0, 0);
              i(null, date3);
            },
          }),
          t = dayWork(D, date2)
            .map((A) => ({
              ...A,
              t: timesOn(A.job, date2),
            }))
            .filter((A) => A.t.from && A.t.to);
        t.forEach((A, v) => {
          const { from: from, to: C } = A.t,
            [L, w] = [from, C].map((B) => {
              const [e, T] = B.split(':').map(Number);
              return e * 60 + (T || 0);
            }),
            R = (L / 1440) * 100,
            N = ((w > L ? w : 1440) / 1440) * 100,
            length = t.length;
          wkColElement.appendChild(
            h(
              'div',
              {
                class: ['wk-shift', A.extra && 'extra'],
                style: {
                  '--c': A.job.color,
                  top: R + '%',
                  height: N - R + '%',
                  left: 'calc(' + (v * 100) / length + '% + 2px)',
                  width: 'calc(' + 100 / length + '% - 4px)',
                },
                title: shiftTitle(A.job, date2),
                onDblclick: (event) => event.stopPropagation(),
                onClick: () => g(A.job.id),
              },
              h('span', A.job.name + ' ' + from + '–' + C)
            )
          );
        });
        for (const A of Y) {
          if (A.ev.allDay) continue;
          const v = ((A.start.getHours() * 60 + A.start.getMinutes()) / 1440) * 100,
            V = Math.max(2.2, ((A.end - A.start) / 86400000) * 100),
            element = s(A);
          element.classList.add('wk-ev');
          Object.assign(element.style, {
            top: v + '%',
            height: V + '%',
          });
          wkColElement.appendChild(element);
        }
        r.push(
          h(
            'div',
            {
              class: ['wk-day', sameDay(date2, new Date()) && 'today'],
            },
            h(
              'div',
              {
                class: 'wk-title',
              },
              WD[K] + ' ' + date2.getDate(),
              U(date2)
            ),
            h(
              'div',
              {
                class: 'wk-allday',
              },
              Q.filter((C) => sameDay(C.date, date2)).map(f),
              Y.filter((C) => C.ev.allDay).map(s)
            ),
            wkColElement
          )
        );
      }
      clear(
        W,
        h(
          'div',
          {
            class: 'wk',
          },
          h(
            'div',
            {
              class: 'wk-hours',
            },
            Array.from(
              {
                length: 24,
              },
              (C, L) => h('div', pad(L) + ':00')
            )
          ),
          h(
            'div',
            {
              class: 'wk-days',
            },
            r
          )
        )
      );
    }
    function u() {
      const date = new Date();
      date.setHours(0, 0, 0, 0);
      const date2 = new Date(date.getTime() + 14 * 86400000),
        c = l.flatMap((K) => occurrences(K, date, date2)),
        Q = [
          ...c,
          ...payoutsIn(D, date, date2).map((K) => ({
            pay: K,
            start: K.date,
          })),
        ].sort((left, right) => left.start - right.start || (left.pay ? -1 : 1));
      if (!Q.length)
        return clear(
          z,
          h(
            'div',
            {
              class: 'muted small',
            },
            'Событий нет'
          )
        );
      let r = '';
      clear(
        z,
        Q.map((K) => {
          const Z = K.start.toDateString(),
            Y =
              Z !== r
                ? h(
                    'div',
                    {
                      class: 'small dim mt-s',
                    },
                    sameDay(K.start, new Date())
                      ? 'Сегодня'
                      : K.start.toLocaleDateString('ru-RU', {
                          weekday: 'long',
                          day: 'numeric',
                          month: 'long',
                        })
                  )
                : null;
          r = Z;
          if (K.pay)
            return [
              Y,
              h(
                'div',
                {
                  class: 'row cal-ag',
                  title: payTitle(K.pay),
                  onClick: () => g(K.pay.job.id),
                },
                h(
                  'span',
                  {
                    class: 'cal-ag-pay',
                    style: {
                      color: K.pay.job.color,
                    },
                  },
                  icon('banknote', 14)
                ),
                h(
                  'span',
                  {
                    class: 'grow ellipsis',
                  },
                  K.pay.label + ' · ' + K.pay.job.name
                ),
                h(
                  'b',
                  {
                    class: 'small cal-ag-sum',
                  },
                  '+' + money(K.pay.amount, K.pay.job.pay?.currency)
                )
              ),
            ];
          return [
            Y,
            h(
              'div',
              {
                class: 'row cal-ag',
                onClick: () => i(K.ev),
              },
              h('span', {
                class: 'color-dot',
                style: {
                  background: K.ev.color,
                },
              }),
              h(
                'span',
                {
                  class: 'grow ellipsis',
                },
                K.ev.title
              ),
              h(
                'span',
                {
                  class: 'small muted',
                },
                K.ev.allDay ? 'весь день' : pad(K.start.getHours()) + ':' + pad(K.start.getMinutes())
              )
            ),
          ];
        })
      );
    }
    function q() {
      view === 'month' ? M() : I();
      u();
    }
    this.load = F;
    await F();
  },
  show() {
    this.load?.();
  },
};
