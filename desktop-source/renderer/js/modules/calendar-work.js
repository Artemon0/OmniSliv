import { api } from '../api.js';
import {
  h,
  clear,
  icon,
  btn,
  seg,
  field,
  input,
  select,
  confirmDialog,
  guard,
  debounce,
  empty,
  ctxMenu,
  toggle,
  modal,
} from '../ui.js';
import * as o from '../work.js';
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
  COLORS = ['#22c55e', '#3b82f6', '#f59e0b', '#ec4899', '#14b8a6', '#7c5cff', '#ef4444', '#64748b'],
  SCHEDULES = [
    ['weekly', 'По дням недели'],
    ['cycle', 'Сменный (2/2, 1/3…)'],
    ['manual', 'Вручную'],
  ],
  PAY_MODES = [
    ['salary', 'Оклад в месяц'],
    ['shift', 'За смену'],
    ['hourly', 'За час'],
  ],
  PAYOUT_TYPES = {
    salary: [
      ['monthdays', 'По числам месяца'],
      ['weekly', 'Каждую неделю'],
      ['biweekly', 'Раз в две недели'],
      ['once', 'Разово'],
    ],
    shift: [
      ['daily', 'За каждую смену (в тот же день)'],
      ['weekly', 'Каждую неделю'],
      ['biweekly', 'Раз в две недели'],
      ['monthdays', 'По числам месяца'],
      ['once', 'Разово'],
    ],
  },
  WEEKEND = [
    ['none', 'Не переносить'],
    ['before', 'На пятницу перед выходными'],
    ['after', 'На понедельник после выходных'],
  ],
  WEEK_PRESETS = [
    ['5/2', [1, 2, 3, 4, 5]],
    ['6/1', [1, 2, 3, 4, 5, 6]],
    ['Выходные', [6, 7]],
    ['Без выходных', [1, 2, 3, 4, 5, 6, 7]],
  ],
  CYCLE_PRESETS = [
    [2, 2],
    [1, 3],
    [3, 3],
    [4, 4],
    [1, 2],
    [5, 2],
  ],
  fmtDay = (l) => l.getDate() + ' ' + MONTHS_GEN[l.getMonth()],
  fmtShort = (l) =>
    l.toLocaleDateString('ru-RU', {
      day: 'numeric',
      month: 'short',
    }),
  period = (l) =>
    o.iso(l.period.from) === o.iso(l.period.to)
      ? 'за ' + fmtShort(l.period.from)
      : 'за ' + fmtShort(l.period.from) + ' — ' + fmtShort(l.period.to),
  plural = (l, D, J, z) => {
    const P = l % 10,
      S = l % 100;
    return P === 1 && S !== 11 ? D : P >= 2 && P <= 4 && (S < 12 || S > 14) ? J : z;
  },
  shiftsWord = (l) => l + ' ' + plural(l, 'смена', 'смены', 'смен');
let selectedId = null,
  monthCursor = new Date();
export function dayWork(l, D) {
  return l
    .filter((J) => !J.hidden && o.isWorkDay(J, D))
    .map((J) => ({
      job: J,
      extra: o.overrideOf(J, D) === 'extra',
    }));
}
const unit = (l) => (o.isPaid(l) ? 'смена' : 'занятие');
export const shiftTitle = (l, D) => {
  const J = o.timesOn(l, D);
  return l.name + ': ' + unit(l) + (J.from && J.to ? ' ' + J.from + '–' + J.to : '');
};
export const payTitle = (l) =>
  l.job.name +
  ' · ' +
  l.label +
  ': ' +
  o.money(l.amount, l.job.pay?.currency) +
  '\n' +
  period(l) +
  (l.shifts ? ' · ' + shiftsWord(l.shifts) : '');
export const payoutsIn = (l, D, J) =>
  l
    .filter((z) => !z.hidden)
    .flatMap((z) => o.payouts(z, D, J))
    .filter((z) => z.amount > 0);
export const selectJob = (l) => {
  selectedId = l;
};
export function mountWork(l, D) {
  const workJobsElement = h('div', {
      class: 'row wrap work-jobs',
    }),
    workEditorElement = h('div', {
      class: 'card work-editor',
    }),
    workSideElement = h('div', {
      class: 'col work-side',
    });
  clear(
    l,
    workJobsElement,
    h(
      'div',
      {
        class: 'work-layout',
      },
      workEditorElement,
      workSideElement
    )
  );
  const jobs = D.jobs,
    S = () => jobs.find((s) => s.id === selectedId) || jobs[0] || null,
    j = new Set(),
    g = debounce(() => {
      for (const s of jobs.filter((M) => j.has(M))) guard(() => api.store.put('jobs', s));
      j.clear();
    }, 500),
    m = (s, { redrawEditor = false } = {}) => {
      j.add(s);
      g();
      F();
      f();
      if (redrawEditor) U();
      D.onChanged?.();
    };
  function x(s, M) {
    const schedule = s.schedule,
      u = o.iso(M),
      q = o.timesOn(s, M),
      y = input({
        type: 'time',
        value: q.from || '',
      }),
      H = input({
        type: 'time',
        value: q.to || '',
      }),
      c = !!(schedule.dateTimes?.[u]?.from || schedule.dateTimes?.[u]?.to),
      Q = [];
    if (c)
      Q.push({
        label: 'Как в графике',
        onClick: () => {
          delete schedule.dateTimes[u];
          m(s, {
            redrawEditor: true,
          });
        },
      });
    Q.push(
      {
        label: 'Отмена',
      },
      {
        label: 'Сохранить',
        primary: true,
        onClick: () => {
          if (!y.value || !H.value) delete schedule.dateTimes?.[u];
          else {
            (schedule.dateTimes ||= {})[u] = {
              from: y.value,
              to: H.value,
            };
            if (!o.isWorkDay(s, M)) s.overrides = o.toggleDay(s, M);
          }
          m(s, {
            redrawEditor: true,
          });
        },
      }
    );
    modal({
      title: 'Смена ' + fmtDay(M),
      icon: 'clock',
      body: [
        h(
          'div',
          {
            class: 'small dim',
          },
          'Своё время только на этот день. Ночная смена — например 20:00–08:00.'
        ),
        h(
          'div',
          {
            class: 'row',
          },
          field('С', y),
          field('До', H)
        ),
      ],
      actions: Q,
    });
  }
  async function X(s = o.TEMPLATES[0]) {
    const M = o.newJob(jobs.filter((u) => u.paid !== false).length + 1, s),
      I = await guard(() => api.store.put('jobs', M));
    if (!I) return;
    jobs.push(I);
    selectedId = I.id;
    i();
    D.onChanged?.();
  }
  function F() {
    const s = S();
    clear(
      workJobsElement,
      jobs.map((M) =>
        h(
          'span',
          {
            class: ['chip', s && M.id === s.id && 'active'],
            style: M.hidden
              ? {
                  opacity: 0.55,
                }
              : null,
            title: M.hidden ? 'Скрыт из календаря' : '',
            onClick: () => {
              selectedId = M.id;
              i();
            },
          },
          h('span', {
            class: 'color-dot',
            style: {
              background: M.color,
            },
          }),
          M.icon ? icon(M.icon, 13) : null,
          M.name || 'Без названия',
          M.hidden ? icon('eye-off', 12) : null
        )
      ),
      btn('Добавить график', {
        icon: 'plus',
        cls: 'sm',
        onClick: (M) =>
          ctxMenu(
            M,
            o.TEMPLATES.map((I) => ({
              label: I.name + (I.paid ? ' (с оплатой)' : ''),
              icon: I.icon,
              onClick: () => X(I),
            }))
          ),
      })
    );
  }
  function U() {
    const s = S();
    if (!s) {
      clear(
        workEditorElement,
        empty(
          'calendar-range',
          'Пока нет графиков',
          'Добавьте работу, учёбу, спорт или своё — выберите дни недели (например, только выходные), и они будут повторяться в календаре сами.',
          h(
            'div',
            {
              class: 'row wrap',
              style: {
                justifyContent: 'center',
              },
            },
            o.TEMPLATES.map((k) =>
              btn(k.name, {
                icon: k.icon,
                cls: k.key === 'work' ? 'primary' : '',
                onClick: () => X(k),
              })
            )
          )
        )
      );
      return;
    }
    const schedule = s.schedule,
      pay = s.pay,
      payout = s.payout,
      q = pay.mode === 'salary' ? 'salary' : 'shift',
      y = (k, B) => {
        k();
        m(s, {
          redrawEditor: B,
        });
      },
      H = (k, B, e = {}) =>
        input({
          type: 'number',
          value: k,
          cls: 'work-num',
          min: e.min ?? 0,
          max: e.max,
          step: e.step ?? 1,
          onInput: (b) => B(b === '' ? 0 : +b),
        }),
      c = h(
        'div',
        {
          class: 'row',
        },
        COLORS.map((k) =>
          h('span', {
            class: 'swatch',
            style: {
              background: k,
              outline: k === s.color ? '2px solid var(--text)' : 'none',
              outlineOffset: '2px',
            },
            onClick: () => y(() => (s.color = k), true),
          })
        )
      ),
      workSecElement = h(
        'div',
        {
          class: 'work-sec',
        },
        h(
          'div',
          {
            class: 'grid c2',
          },
          field(
            'Название',
            input({
              value: s.name,
              placeholder: 'Например: Офис, Универ, Тренировки',
              onInput: (k) => y(() => (s.name = k)),
            })
          ),
          field('Цвет в календаре', c)
        ),
        h(
          'div',
          {
            class: 'grid c2',
          },
          field(
            'С какого дня',
            input({
              type: 'date',
              value: s.start || '',
              onChange: (k) => y(() => (s.start = k)),
            })
          ),
          field(
            'По какой день (пусто — всегда)',
            input({
              type: 'date',
              value: s.end || '',
              onChange: (k) => y(() => (s.end = k)),
            })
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
            'label',
            {
              class: 'row small',
              style: {
                gap: '8px',
              },
            },
            toggle(o.isPaid(s), (k) => y(() => (s.paid = k), true)),
            'Считать оплату и выплаты'
          ),
          h(
            'label',
            {
              class: 'row small',
              style: {
                gap: '8px',
              },
            },
            toggle(!s.hidden, (k) => y(() => (s.hidden = !k), true)),
            'Показывать в календаре'
          )
        )
      );
    let r;
    if (schedule.type === 'weekly')
      r = h(
        'div',
        {
          class: 'col',
        },
        h(
          'div',
          {
            class: 'row wrap',
          },
          o.WEEKDAYS.map((k, B) =>
            h(
              'span',
              {
                class: [
                  'chip work-wd',
                  schedule.weekdays.includes(B + 1) && 'active',
                  B >= 5 && 'weekend',
                ],
                onClick: () =>
                  y(() => {
                    schedule.weekdays = schedule.weekdays.includes(B + 1)
                      ? schedule.weekdays.filter((e) => e !== B + 1)
                      : [...schedule.weekdays, B + 1].sort();
                  }, true),
              },
              k
            )
          )
        ),
        h(
          'div',
          {
            class: 'row wrap',
          },
          h(
            'span',
            {
              class: 'tiny muted',
            },
            'Быстро:'
          ),
          WEEK_PRESETS.map(([k, B]) =>
            h(
              'span',
              {
                class: 'chip sm',
                onClick: () => y(() => (schedule.weekdays = [...B]), true),
              },
              k
            )
          )
        )
      );
    else
      schedule.type === 'cycle'
        ? (r = h(
            'div',
            {
              class: 'col',
            },
            h(
              'div',
              {
                class: 'row wrap',
              },
              field(
                'Рабочих дней подряд',
                H(schedule.on, (k) => y(() => (schedule.on = Math.max(1, k))), {
                  min: 1,
                  max: 30,
                })
              ),
              field(
                'Выходных подряд',
                H(schedule.off, (k) => y(() => (schedule.off = k)), {
                  max: 30,
                })
              ),
              field(
                'Первый рабочий день цикла',
                input({
                  type: 'date',
                  value: schedule.from || s.start || '',
                  onChange: (k) => y(() => (schedule.from = k)),
                })
              )
            ),
            h(
              'div',
              {
                class: 'row wrap',
              },
              h(
                'span',
                {
                  class: 'tiny muted',
                },
                'Быстро:'
              ),
              CYCLE_PRESETS.map(([k, B]) =>
                h(
                  'span',
                  {
                    class: ['chip sm', +schedule.on === k && +schedule.off === B && 'active'],
                    onClick: () =>
                      y(() => {
                        schedule.on = k;
                        schedule.off = B;
                      }, true),
                  },
                  k + '/' + B
                )
              )
            )
          ))
        : (r = h(
            'div',
            {
              class: 'small dim',
            },
            'Отмечайте смены кликом по дням в календаре справа.'
          ));
    const K = o.shiftHours(s),
      Z = !!schedule.perDay || o.hasVaryingTimes(s),
      Y = (k, B) =>
        k && B
          ? ' · ' +
            String(
              o.shiftHours({
                ...s,
                schedule: {
                  type: 'weekly',
                  timeFrom: k,
                  timeTo: B,
                },
              })
            ).replace('.', ',') +
            ' ч'
          : '',
      G = (k, B, e, b, T) =>
        h(
          'div',
          {
            class: 'row wrap work-daytime',
          },
          h(
            'span',
            {
              class: 'work-dt-day',
            },
            k
          ),
          input({
            type: 'time',
            value: B.from || '',
            onChange: (O) => y(() => e(O), true),
          }),
          h(
            'span',
            {
              class: 'muted',
            },
            '–'
          ),
          input({
            type: 'time',
            value: B.to || '',
            onChange: (O) => y(() => b(O), true),
          }),
          h(
            'span',
            {
              class: 'tiny muted',
            },
            B.from || B.to ? Y(B.from, B.to) : 'как обычно'
          ),
          B.from || B.to ? V(() => y(T, true)) : null
        ),
      t = Math.max(1, +schedule.on || 1),
      A =
        schedule.type === 'cycle' && Z
          ? h(
              'div',
              {
                class: 'col work-daytimes',
              },
              Array.from(
                {
                  length: t,
                },
                (k, B) => B + 1
              ).map((B) => {
                const e = (schedule.cycleTimes ||= {})[B] || {};
                return G(
                  B + '-й день',
                  e,
                  (b) => {
                    (schedule.cycleTimes[B] ||= {}).from = b;
                  },
                  (b) => {
                    (schedule.cycleTimes[B] ||= {}).to = b;
                  },
                  () => {
                    delete schedule.cycleTimes[B];
                  }
                );
              }),
              t >= 2
                ? h(
                    'div',
                    {
                      class: 'row wrap',
                    },
                    h(
                      'span',
                      {
                        class: 'tiny muted',
                      },
                      'Быстро:'
                    ),
                    [
                      [
                        'День / ночь',
                        [
                          ['08:00', '20:00'],
                          ['20:00', '08:00'],
                        ],
                      ],
                      [
                        'Ночь / день',
                        [
                          ['20:00', '08:00'],
                          ['08:00', '20:00'],
                        ],
                      ],
                      [
                        'Утро / вечер',
                        [
                          ['07:00', '15:00'],
                          ['15:00', '23:00'],
                        ],
                      ],
                    ].map(([k, B]) =>
                      h(
                        'span',
                        {
                          class: 'chip sm',
                          onClick: () =>
                            y(() => {
                              schedule.cycleTimes = {};
                              for (let e = 1; e <= t; e++) {
                                const [b, T] = B[(e - 1) % B.length];
                                schedule.cycleTimes[e] = {
                                  from: b,
                                  to: T,
                                };
                              }
                            }, true),
                        },
                        k
                      )
                    )
                  )
                : null
            )
          : null,
      v =
        schedule.type === 'weekly' && Z
          ? h(
              'div',
              {
                class: 'col work-daytimes',
              },
              (schedule.weekdays.length
                ? [...schedule.weekdays].sort((left, right) => left - right)
                : [1, 2, 3, 4, 5, 6, 7]
              ).map((k) => {
                const B = (schedule.dayTimes ||= {})[k] || {},
                  e =
                    B.from && B.to
                      ? ' · ' +
                        String(
                          o
                            .shiftHours({
                              ...s,
                              schedule: {
                                ...schedule,
                                timeFrom: B.from,
                                timeTo: B.to,
                              },
                            })
                            .toFixed?.(2) ?? ''
                        )
                          .replace(/\.?0+$/, '')
                          .replace('.', ',') +
                        ' ч'
                      : '';
                return h(
                  'div',
                  {
                    class: 'row wrap work-daytime',
                  },
                  h(
                    'span',
                    {
                      class: 'work-dt-day',
                    },
                    o.WEEKDAYS_LONG[k - 1][0].toUpperCase() + o.WEEKDAYS_LONG[k - 1].slice(1)
                  ),
                  input({
                    type: 'time',
                    value: B.from || '',
                    onChange: (b) =>
                      y(() => {
                        (schedule.dayTimes[k] ||= {}).from = b;
                      }, true),
                  }),
                  h(
                    'span',
                    {
                      class: 'muted',
                    },
                    '–'
                  ),
                  input({
                    type: 'time',
                    value: B.to || '',
                    onChange: (b) =>
                      y(() => {
                        (schedule.dayTimes[k] ||= {}).to = b;
                      }, true),
                  }),
                  B.from || B.to
                    ? h(
                        'span',
                        {
                          class: 'tiny muted',
                        },
                        e
                      )
                    : h(
                        'span',
                        {
                          class: 'tiny muted',
                        },
                        'как обычно'
                      ),
                  B.from || B.to
                    ? V(() =>
                        y(() => {
                          delete schedule.dayTimes[k];
                        }, true)
                      )
                    : null
                );
              })
            )
          : null;
    function V(k) {
      return h(
        'button',
        {
          class: 'btn sm icon ghost',
          title: 'Убрать своё время этого дня',
          onClick: k,
        },
        icon('x', 14)
      );
    }
    const workSecElement2 = h(
      'div',
      {
        class: 'work-sec',
      },
      h('h3', icon('calendar-check'), 'График'),
      seg(SCHEDULES, schedule.type, (k) => y(() => (schedule.type = k), true)),
      r,
      h(
        'div',
        {
          class: 'row wrap',
        },
        field(
          (o.isPaid(s) ? 'Смена с' : 'Время с') + (Z ? ' (обычно)' : ''),
          input({
            type: 'time',
            value: schedule.timeFrom || '',
            onChange: (k) => y(() => (schedule.timeFrom = k), true),
          })
        ),
        field(
          'до',
          input({
            type: 'time',
            value: schedule.timeTo || '',
            onChange: (k) => y(() => (schedule.timeTo = k), true),
          })
        ),
        h(
          'div',
          {
            class: 'small dim work-hours',
          },
          !Z && K ? String(K).replace('.', ',') + ' ч' : ''
        )
      ),
      h(
        'label',
        {
          class: 'row small',
          style: {
            gap: '8px',
            marginTop: '2px',
          },
        },
        toggle(Z, (k) =>
          y(() => {
            schedule.perDay = k;
            k
              ? ((schedule.dayTimes ||= {}), (schedule.cycleTimes ||= {}))
              : (delete schedule.dayTimes, delete schedule.cycleTimes, delete schedule.dateTimes);
          }, true)
        ),
        schedule.type === 'cycle'
          ? 'Разное время по дням цикла (день/ночь, разные часы)'
          : 'Разное время по дням (день/ночь, разные часы)'
      ),
      v,
      A,
      d(),
      h(
        'div',
        {
          class: 'tiny muted',
        },
        [
          Z
            ? 'Для дня можно задать свою смену, в том числе ночную (например 20:00–08:00). Пусто — берётся обычное время выше.'
            : schedule.type === 'weekly'
              ? 'Дни повторяются каждую неделю сами.'
              : schedule.type === 'cycle'
                ? 'Цикл повторяется сам от первого рабочего дня.'
                : '',
          ' Клик по дню в календаре справа — смена ⇄ выходной, правый клик — своё время на эту дату.',
        ].join('')
      )
    );
    function d() {
      const k = Object.entries(schedule.dateTimes || {})
        .filter(([, B]) => B.from || B.to)
        .sort(([B], [e]) => B.localeCompare(e));
      if (!k.length) return null;
      return h(
        'div',
        {
          class: 'col work-daytimes',
        },
        h(
          'div',
          {
            class: 'tiny muted',
          },
          'Своё время на даты:'
        ),
        k.map(([B, e]) =>
          G(
            fmtDay(o.parseDay(B)),
            e,
            (b) => {
              schedule.dateTimes[B].from = b;
            },
            (b) => {
              schedule.dateTimes[B].to = b;
            },
            () => {
              delete schedule.dateTimes[B];
            }
          )
        )
      );
    }
    const C = {
        salary: 'Оклад в месяц',
        shift: 'За одну смену',
        hourly: 'За один час',
      }[pay.mode],
      workSecElement3 = h(
        'div',
        {
          class: 'work-sec',
        },
        h('h3', icon('wallet'), 'Оплата'),
        seg(PAY_MODES, pay.mode, (k) =>
          y(() => {
            pay.mode = k;
            const B = PAYOUT_TYPES[k === 'salary' ? 'salary' : 'shift'].map(([e]) => e);
            if (!B.includes(payout.type)) payout.type = k === 'salary' ? 'monthdays' : 'daily';
          }, true)
        ),
        h(
          'div',
          {
            class: 'row wrap',
          },
          field(
            C,
            H(pay.amount, (k) => y(() => (pay.amount = k)), {
              step: 'any',
            })
          ),
          field(
            'Валюта',
            select(o.CURRENCIES, pay.currency, (k) => y(() => (pay.currency = k), true))
          ),
          pay.mode === 'hourly'
            ? h(
                'div',
                {
                  class: 'small dim work-hours',
                },
                '= ' + o.money(pay.amount * K, pay.currency) + ' за смену'
              )
            : null
        )
      );
    let w = null;
    if (payout.type === 'monthdays') {
      const k = (payout.days || []).reduce((B, e) => B + (+e.share || 0), 0);
      w = h(
        'div',
        {
          class: 'col',
        },
        (payout.days || []).map((B, e) =>
          h(
            'div',
            {
              class: 'row work-payday',
            },
            h(
              'span',
              {
                class: 'small dim',
              },
              e === 0 && payout.days.length > 1
                ? 'Аванс'
                : payout.days.length > 1 && e === payout.days.length - 1
                  ? 'Зарплата'
                  : 'Выплата'
            ),
            H(B.day, (b) => y(() => (B.day = Math.min(31, Math.max(1, b)))), {
              min: 1,
              max: 31,
            }),
            h(
              'span',
              {
                class: 'small',
              },
              'числа'
            ),
            pay.mode === 'salary' && payout.days.length > 1
              ? [
                  H(B.share, (b) => y(() => (B.share = b)), {
                    max: 100,
                  }),
                  h(
                    'span',
                    {
                      class: 'small',
                    },
                    '% оклада'
                  ),
                  h(
                    'span',
                    {
                      class: 'tiny muted',
                    },
                    '≈ ' + o.money(((+pay.amount || 0) * (+B.share || 0)) / (k || 100), pay.currency)
                  ),
                ]
              : null,
            payout.days.length > 1
              ? btn('', {
                  icon: 'x',
                  cls: 'sm icon ghost',
                  title: 'Убрать день',
                  onClick: () => y(() => payout.days.splice(e, 1), true),
                })
              : null
          )
        ),
        h(
          'div',
          {
            class: 'row wrap',
          },
          (payout.days || []).length < 6
            ? btn('Ещё день выплаты', {
                icon: 'plus',
                cls: 'sm',
                onClick: () =>
                  y(
                    () =>
                      payout.days.push({
                        day: 15,
                        share: 0,
                      }),
                    true
                  ),
              })
            : null,
          h(
            'span',
            {
              class: 'chip sm',
              onClick: () =>
                y(
                  () =>
                    (payout.days = [
                      {
                        day: 5,
                        share: 100,
                      },
                    ]),
                  true
                ),
            },
            'Раз в месяц'
          ),
          h(
            'span',
            {
              class: 'chip sm',
              onClick: () =>
                y(
                  () =>
                    (payout.days = [
                      {
                        day: 10,
                        share: 40,
                      },
                      {
                        day: 25,
                        share: 60,
                      },
                    ]),
                  true
                ),
            },
            'Аванс 40% + зарплата 60%'
          ),
          h(
            'span',
            {
              class: 'chip sm',
              onClick: () =>
                y(
                  () =>
                    (payout.days = [
                      {
                        day: 15,
                        share: 50,
                      },
                      {
                        day: 31,
                        share: 50,
                      },
                    ]),
                  true
                ),
            },
            '15 и последнее число'
          )
        ),
        pay.mode === 'salary' && payout.days.length > 1 && k !== 100
          ? h(
              'div',
              {
                class: 'tiny',
                style: {
                  color: 'var(--warning, #f59e0b)',
                },
              },
              'Сумма долей — ' + k + '%, оклад поделится пропорционально'
            )
          : null,
        h(
          'div',
          {
            class: 'tiny muted',
          },
          '31 число в коротком месяце — последний день месяца.'
        )
      );
    } else {
      if (payout.type === 'weekly')
        w = field(
          'День выплаты',
          select(
            o.WEEKDAYS_LONG.map((B, e) => [e + 1, B[0].toUpperCase() + B.slice(1)]),
            payout.weekday || 5,
            (B) => y(() => (payout.weekday = +B), true)
          )
        );
      else {
        if (payout.type === 'biweekly')
          w = field(
            'Одна из дат выплаты (дальше — каждые 14 дней)',
            input({
              type: 'date',
              value: payout.anchor || s.start || '',
              onChange: (B) => y(() => (payout.anchor = B), true),
            })
          );
        else
          payout.type === 'once' &&
            (w = field(
              pay.mode === 'salary' ? 'Когда придёт вся сумма' : 'Когда заплатят за все смены',
              input({
                type: 'date',
                value: payout.date || '',
                onChange: (B) => y(() => (payout.date = B), true),
              })
            ));
      }
    }
    const R = payout.type === 'daily' ? 'Через сколько дней после смены' : 'Задержка выплаты, дней',
      workSecElement4 = h(
        'div',
        {
          class: 'work-sec',
        },
        h('h3', icon('banknote'), 'Когда приходят деньги'),
        field(
          'Как платят',
          select(PAYOUT_TYPES[q], payout.type, (B) =>
            y(() => {
              payout.type = B;
              if (B === 'monthdays' && !(payout.days || []).length)
                payout.days = [
                  {
                    day: 10,
                    share: 40,
                  },
                  {
                    day: 25,
                    share: 60,
                  },
                ];
            }, true)
          )
        ),
        w,
        payout.type !== 'once'
          ? h(
              'div',
              {
                class: 'row wrap',
              },
              pay.mode === 'salary' && payout.type !== 'daily'
                ? null
                : field(
                    R,
                    H(payout.lag || 0, (B) => y(() => (payout.lag = B), true), {
                      max: 60,
                    }),
                    payout.type === 'daily'
                      ? null
                      : '0 — в день выплаты платят по этот же день; 7 — за неделю, закончившуюся неделю назад'
                  ),
              field(
                'Если выпадает на выходной',
                select(WEEKEND, payout.weekend || 'none', (B) => y(() => (payout.weekend = B), true))
              )
            )
          : null,
        h(
          'div',
          {
            class: 'work-hint',
          },
          icon('info'),
          h('span', 'Деньги приходят ' + o.payoutText(s) + '.')
        )
      );
    clear(
      workEditorElement,
      workSecElement,
      workSecElement2,
      ...(o.isPaid(s) ? [workSecElement3, workSecElement4] : []),
      h(
        'div',
        {
          class: 'row',
          style: {
            marginTop: '6px',
          },
        },
        h('div', {
          class: 'grow',
        }),
        btn('Удалить график', {
          icon: 'trash-2',
          cls: 'sm danger ghost',
          onClick: async () => {
            if (
              !(await confirmDialog('Удалить «' + s.name + '» вместе с расписанием и отметками дней?', {
                danger: true,
                ok: 'Удалить',
              }))
            )
              return;
            await guard(() => api.store.del('jobs', s.id));
            jobs.splice(jobs.indexOf(s), 1);
            selectedId = jobs[0]?.id || null;
            i();
            D.onChanged?.();
          },
        })
      )
    );
  }
  function f() {
    const s = S();
    if (!s) return clear(workSideElement);
    const M = monthCursor.getFullYear(),
      I = monthCursor.getMonth(),
      u = o.monthSummary(s, M, I),
      currency = s.pay?.currency,
      H = (C, L, w) =>
        h(
          'div',
          {
            class: 'work-stat',
          },
          h(
            'div',
            {
              class: 'tiny muted',
            },
            C
          ),
          h('b', L),
          w
            ? h(
                'div',
                {
                  class: 'tiny muted',
                },
                w
              )
            : null
        ),
      date = new Date(M, I, 1),
      date2 = new Date(M, I, 1 - ((date.getDay() + 6) % 7)),
      r = o.payouts(s, date2, new Date(date2.getFullYear(), date2.getMonth(), date2.getDate() + 41)),
      date3 = new Date(),
      Z = [];
    for (let C = 0; C < 42; C++) {
      const date5 = new Date(date2.getFullYear(), date2.getMonth(), date2.getDate() + C),
        w = o.isWorkDay(s, date5),
        R = o.overrideOf(s, date5),
        N = r.find((k) => o.iso(k.date) === o.iso(date5));
      Z.push(
        h(
          'button',
          {
            class: [
              'work-day',
              w && 'on',
              R && 'ov-' + R,
              date5.getMonth() !== I && 'other',
              o.iso(date5) === o.iso(date3) && 'today',
            ],
            style: {
              '--c': s.color,
            },
            title:
              fmtDay(date5) +
              ': ' +
              (w
                ? 'смена' +
                  (() => {
                    const k = o.timesOn(s, date5);
                    return k.from && k.to ? ' ' + k.from + '–' + k.to : '';
                  })()
                : 'выходной') +
              (R === 'extra' ? ' (лишняя)' : R === 'off' ? ' (вне графика)' : '') +
              (N ? '\n' + N.label + ': ' + o.money(N.amount, currency) : '') +
              '\nКлик — ' +
              (w ? 'сделать выходным' : 'поставить смену') +
              ' · правый клик — своё время',
            onClick: () => {
              s.overrides = o.toggleDay(s, date5);
              m(s);
            },
            onContextmenu: (event) => {
              event.preventDefault();
              x(s, date5);
            },
          },
          h('span', date5.getDate()),
          N ? icon('banknote', 11) : null
        )
      );
    }
    const Y = Object.keys(s.overrides || {}).some((B) =>
        B.startsWith(M + '-' + String(I + 1).padStart(2, '0'))
      ),
      G = h(
        'div',
        {
          class: 'card',
        },
        h(
          'div',
          {
            class: 'row',
          },
          btn('', {
            icon: 'chevron-left',
            cls: 'sm icon ghost',
            onClick: () => {
              monthCursor = new Date(M, I - 1, 1);
              f();
            },
          }),
          h(
            'b',
            {
              class: 'grow',
              style: {
                textAlign: 'center',
              },
            },
            MONTHS[I] + ' ' + M
          ),
          btn('', {
            icon: 'chevron-right',
            cls: 'sm icon ghost',
            onClick: () => {
              monthCursor = new Date(M, I + 1, 1);
              f();
            },
          })
        ),
        h(
          'div',
          {
            class: 'work-cal-head',
          },
          o.WEEKDAYS.map((k) => h('div', k))
        ),
        h(
          'div',
          {
            class: 'work-cal',
          },
          Z
        ),
        h(
          'div',
          {
            class: 'row wrap tiny muted work-legend',
          },
          h(
            'span',
            h('i', {
              class: 'lg on',
              style: {
                '--c': s.color,
              },
            }),
            'смена'
          ),
          h(
            'span',
            h('i', {
              class: 'lg extra',
              style: {
                '--c': s.color,
              },
            }),
            'лишняя'
          ),
          h(
            'span',
            h('i', {
              class: 'lg off',
            }),
            'выходной вне графика'
          ),
          h('span', icon('banknote', 11), 'выплата'),
          Y
            ? h(
                'a',
                {
                  class: 'link',
                  style: {
                    marginLeft: 'auto',
                  },
                  onClick: () => {
                    const k = M + '-' + String(I + 1).padStart(2, '0');
                    s.overrides = Object.fromEntries(
                      Object.entries(s.overrides).filter(([B]) => !B.startsWith(k))
                    );
                    m(s);
                  },
                },
                'сбросить отметки месяца'
              )
            : null
        )
      ),
      t = o.isPaid(s),
      A = h(
        'div',
        {
          class: 'card',
        },
        h('h3', MONTHS[I] + ': ' + s.name),
        !t
          ? h(
              'div',
              {
                class: 'work-stats',
              },
              H(
                'Дней по графику',
                String(u.shifts),
                u.hours ? String(u.hours).replace('.', ',') + ' ч' : ''
              )
            )
          : h(
              'div',
              {
                class: 'work-stats',
              },
              H('Смен', String(u.shifts), String(u.hours).replace('.', ',') + ' ч'),
              H(
                'Заработано за месяц',
                o.money(u.earned, currency),
                s.pay.mode === 'salary'
                  ? 'оклад'
                  : u.shifts
                    ? o.money(u.earned / u.shifts, currency) + ' за смену'
                    : ''
              ),
              H(
                'Придёт в этом месяце',
                o.money(u.paid, currency),
                u.pays.length
                  ? u.pays.length + ' ' + plural(u.pays.length, 'выплата', 'выплаты', 'выплат')
                  : 'выплат нет'
              )
            )
      ),
      date4 = new Date();
    date4.setHours(0, 0, 0, 0);
    const V = o
        .payouts(s, date4, new Date(date4.getFullYear(), date4.getMonth() + 3, date4.getDate()))
        .filter((k) => k.amount > 0),
      a = h(
        'div',
        {
          class: 'card',
        },
        h('h3', 'Ближайшие выплаты'),
        V.length
          ? h(
              'div',
              {
                class: 'col work-pays',
              },
              V.slice(0, 12).map((k) =>
                h(
                  'div',
                  {
                    class: 'work-pay',
                  },
                  h(
                    'div',
                    {
                      class: 'work-pay-date',
                    },
                    h('b', k.date.getDate()),
                    h('span', MONTHS_GEN[k.date.getMonth()].slice(0, 3))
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
                        class: 'small',
                      },
                      k.label,
                      o.iso(k.date) !== o.iso(k.nominal)
                        ? h(
                            'span',
                            {
                              class: 'tiny muted',
                            },
                            ' · перенесено с ' + fmtShort(k.nominal)
                          )
                        : null
                    ),
                    h(
                      'div',
                      {
                        class: 'tiny muted',
                      },
                      '' + period(k) + (k.shifts ? ' · ' + shiftsWord(k.shifts) : '')
                    )
                  ),
                  h(
                    'b',
                    {
                      class: 'work-pay-sum',
                    },
                    '+' + o.money(k.amount, currency)
                  )
                )
              )
            )
          : h(
              'div',
              {
                class: 'muted small',
              },
              +s.pay.amount || 0
                ? 'В ближайшие 3 месяца выплат нет'
                : 'Укажите сумму оплаты — здесь появятся выплаты'
            )
      );
    clear(workSideElement, A, G, t ? a : null);
  }
  function i() {
    if (!S() && jobs[0]) selectedId = jobs[0].id;
    F();
    U();
    f();
  }
  i();
  return {
    redraw: i,
  };
}
