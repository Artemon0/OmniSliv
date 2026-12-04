const DAY = 86400000,
  pad = (o) => String(o).padStart(2, '0');
export const iso = (o) => o.getFullYear() + '-' + pad(o.getMonth() + 1) + '-' + pad(o.getDate());
export const parseDay = (o) => {
  const [l, D, W] = String(o || '')
    .split('-')
    .map(Number);
  return l ? new Date(l, D - 1, W) : null;
};
const addDays = (o, l) => new Date(o.getFullYear(), o.getMonth(), o.getDate() + l),
  dayNum = (o) => Math.round(Date.UTC(o.getFullYear(), o.getMonth(), o.getDate()) / DAY),
  wd = (o) => ((o.getDay() + 6) % 7) + 1;
export const CURRENCIES = [
  ['₽', 'Рубли ₽'],
  ['$', 'Доллары $'],
  ['€', 'Евро €'],
  ['₸', 'Тенге ₸'],
  ['₴', 'Гривны ₴'],
  ['Br', 'Бел. рубли Br'],
  ['сўм', 'Сумы'],
  ['֏', 'Драмы ֏'],
  ['₾', 'Лари ₾'],
];
export const WEEKDAYS = ['Пн', 'Вт', 'Ср', 'Чт', 'Пт', 'Сб', 'Вс'];
export const WEEKDAYS_LONG = [
  'понедельник',
  'вторник',
  'среда',
  'четверг',
  'пятница',
  'суббота',
  'воскресенье',
];
const WEEKDAYS_EVERY = [
  'по понедельникам',
  'по вторникам',
  'по средам',
  'по четвергам',
  'по пятницам',
  'по субботам',
  'по воскресеньям',
];
export const TEMPLATES = [
  {
    key: 'work',
    name: 'Работа',
    icon: 'briefcase',
    color: '#22c55e',
    paid: true,
    weekdays: [1, 2, 3, 4, 5],
    timeFrom: '09:00',
    timeTo: '18:00',
  },
  {
    key: 'study',
    name: 'Учёба',
    icon: 'graduation-cap',
    color: '#3b82f6',
    paid: false,
    weekdays: [1, 2, 3, 4, 5],
    timeFrom: '08:30',
    timeTo: '14:00',
  },
  {
    key: 'sport',
    name: 'Спорт',
    icon: 'dumbbell',
    color: '#f59e0b',
    paid: false,
    weekdays: [2, 4, 6],
    timeFrom: '19:00',
    timeTo: '20:30',
  },
  {
    key: 'side',
    name: 'Подработка',
    icon: 'coins',
    color: '#ec4899',
    paid: true,
    weekdays: [6, 7],
    timeFrom: '10:00',
    timeTo: '16:00',
  },
  {
    key: 'own',
    name: 'Своё',
    icon: 'star',
    color: '#14b8a6',
    paid: false,
    weekdays: [],
    timeFrom: '',
    timeTo: '',
  },
];
export const isPaid = (o) => o.paid !== false;
export function newJob(o = 1, l = TEMPLATES[0]) {
  const D = iso(new Date());
  return {
    name: l.key === 'work' && o > 1 ? 'Работа ' + o : l.name,
    icon: l.icon,
    paid: l.paid,
    hidden: false,
    color: l.color,
    start: D,
    end: '',
    schedule: {
      type: 'weekly',
      weekdays: [...l.weekdays],
      on: 2,
      off: 2,
      from: D,
      timeFrom: l.timeFrom,
      timeTo: l.timeTo,
    },
    overrides: {},
    pay: {
      mode: 'salary',
      amount: 0,
      currency: '₽',
    },
    payout: {
      type: 'monthdays',
      days: [
        {
          day: 10,
          share: 40,
        },
        {
          day: 25,
          share: 60,
        },
      ],
      weekday: 5,
      anchor: D,
      date: D,
      lag: 0,
      weekend: 'before',
    },
  };
}
export function timesOn(o, l) {
  const D = o.schedule || {},
    W = l && D.dateTimes?.[iso(l)];
  if (W && (W.from || W.to))
    return {
      from: W.from,
      to: W.to,
    };
  const J = l && D.type === 'cycle' ? cycleDay(o, l) : 0,
    z = J && D.cycleTimes?.[J];
  if (z && (z.from || z.to))
    return {
      from: z.from,
      to: z.to,
    };
  const P = l && D.type !== 'cycle' && D.dayTimes?.[wd(l)];
  if (P && (P.from || P.to))
    return {
      from: P.from,
      to: P.to,
    };
  return {
    from: D.timeFrom,
    to: D.timeTo,
  };
}
export function cycleDay(o, l) {
  const D = o.schedule || {};
  if (D.type !== 'cycle' || !l) return 0;
  const W = parseDay(D.from) || parseDay(o.start) || l,
    J = Math.max(1, +D.on || 1),
    z = Math.max(0, +D.off || 0),
    P = (((dayNum(l) - dayNum(W)) % (J + z)) + (J + z)) % (J + z);
  return P < J ? P + 1 : 0;
}
export const hasVaryingTimes = (o) => {
  const l = o.schedule || {};
  return (
    (l.type !== 'cycle' && Object.keys(l.dayTimes || {}).length > 0) ||
    (l.type === 'cycle' && Object.keys(l.cycleTimes || {}).length > 0) ||
    Object.keys(l.dateTimes || {}).length > 0
  );
};
export function shiftHours(o, l) {
  const { from: from, to: W } = timesOn(o, l);
  if (!from || !W) return isPaid(o) ? 8 : 0;
  const [J, z] = [from, W].map((n) => n.split(':').map(Number)).map(([n, S]) => n * 60 + (S || 0)),
    P = z > J ? z - J : z + 1440 - J;
  return Math.round((P / 60) * 100) / 100;
}
function inJob(o, l) {
  const D = parseDay(o.start),
    W = parseDay(o.end);
  return (!D || l >= D) && (!W || l <= W);
}
function bySchedule(o, l) {
  const D = o.schedule || {};
  if (D.type === 'weekly') return (D.weekdays || []).includes(wd(l));
  if (D.type === 'cycle') {
    const W = parseDay(D.from) || parseDay(o.start) || l,
      J = Math.max(1, +D.on || 1),
      z = Math.max(0, +D.off || 0),
      P = (((dayNum(l) - dayNum(W)) % (J + z)) + (J + z)) % (J + z);
    return P < J;
  }
  return false;
}
export function isWorkDay(l, D) {
  if (!inJob(l, D)) return false;
  const W = l.overrides?.[iso(D)];
  return W === undefined ? bySchedule(l, D) : !!W;
}
export function overrideOf(l, D) {
  const W = l.overrides?.[iso(D)];
  if (W === undefined) return null;
  return W ? (bySchedule(l, D) ? null : 'extra') : bySchedule(l, D) ? 'off' : null;
}
export function toggleDay(o, l) {
  const D = iso(l),
    W = {
      ...(o.overrides || {}),
    },
    J = !isWorkDay(o, l);
  if (J === bySchedule(o, l)) delete W[D];
  else W[D] = J;
  return W;
}
export function shiftsIn(o, l, D) {
  const W = [];
  for (
    let date = new Date(l.getFullYear(), l.getMonth(), l.getDate());
    date <= D;
    date = addDays(date, 1)
  )
    if (isWorkDay(o, date)) W.push(date);
  return W;
}
export function shiftPay(o, l) {
  const D = o.pay || {},
    W = +D.amount || 0;
  if (D.mode === 'shift') return W;
  if (D.mode === 'hourly') return W * shiftHours(o);
  const date = new Date(l.getFullYear(), l.getMonth(), 1),
    length = shiftsIn(o, date, new Date(l.getFullYear(), l.getMonth() + 1, 0)).length;
  return length ? W / length : 0;
}
const earnedIn = (o, l, D) => shiftsIn(o, l, D).reduce((W, J) => W + shiftPay(o, J), 0);
function moveWeekend(o, l) {
  const D = wd(o);
  if (D < 6 || l === 'none' || !l) return o;
  return l === 'after' ? addDays(o, 8 - D) : addDays(o, 5 - D);
}
function nominalDates(o, l, D) {
  const W = o.payout || {},
    J = [];
  if (W.type === 'monthdays') {
    const z = (W.days || [])
      .map((P) => ({
        day: Math.max(1, Math.min(31, +P.day || 1)),
        share: +P.share || 0,
      }))
      .sort((left, right) => left.day - right.day);
    for (
      let date = new Date(l.getFullYear(), l.getMonth(), 1);
      date <= D;
      date = new Date(date.getFullYear(), date.getMonth() + 1, 1)
    ) {
      const n = new Date(date.getFullYear(), date.getMonth() + 1, 0).getDate();
      z.forEach((S, j) =>
        J.push({
          d: new Date(date.getFullYear(), date.getMonth(), Math.min(S.day, n)),
          share: S.share,
          idx: j,
          count: z.length,
        })
      );
    }
  } else {
    if (W.type === 'weekly' || W.type === 'biweekly') {
      const S = W.type === 'weekly' ? 7 : 14;
      let j;
      if (W.type === 'weekly') j = addDays(l, ((+W.weekday || 5) - wd(l) + 7) % 7);
      else {
        const g = parseDay(W.anchor) || parseDay(o.start) || l,
          x = Math.ceil((dayNum(l) - dayNum(g)) / S);
        j = addDays(g, x * S);
      }
      for (let X = j; X <= D; X = addDays(X, S))
        J.push({
          d: X,
        });
    } else {
      if (W.type === 'daily') {
        for (let date = new Date(l); date <= D; date = addDays(date, 1))
          J.push({
            d: date,
          });
      } else {
        if (W.type === 'once') {
          const U = parseDay(W.date);
          if (U)
            J.push({
              d: U,
            });
        }
      }
    }
  }
  return J.filter((f) => f.d >= l && f.d <= D);
}
export function payouts(o, l, D) {
  if (!isPaid(o)) return [];
  const W = o.payout || {},
    J = o.pay || {},
    z = Math.max(0, +W.lag || 0),
    P = W.type === 'once' ? 0 : 70,
    n = nominalDates(o, addDays(l, -P - 7), addDays(D, 7)),
    S = parseDay(o.start),
    j = [];
  n.forEach((m, X) => {
    let F, U;
    if (W.type === 'once') ((F = S || m.d), (U = m.d));
    else {
      if (W.type === 'daily') F = U = addDays(m.d, -z);
      else {
        const u =
          n[X - 1]?.d ||
          (W.type === 'weekly' ? addDays(m.d, -7) : W.type === 'biweekly' ? addDays(m.d, -14) : null);
        if (!u) return;
        F = addDays(u, 1 - z);
        U = addDays(m.d, -z);
      }
    }
    if (S && U < S) return;
    const f = shiftsIn(o, F, U);
    let s;
    if (J.mode === 'salary') {
      const q = +J.amount || 0;
      if (W.type === 'monthdays') {
        const y = (W.days || []).reduce((H, c) => H + (+c.share || 0), 0) || 100;
        s = (q * (m.share || 0)) / y;
      } else {
        if (W.type === 'weekly') s = (q * 12) / 52;
        else {
          if (W.type === 'biweekly') s = (q * 12) / 26;
          else {
            if (W.type === 'daily') s = f.reduce((H, c) => H + shiftPay(o, c), 0);
            else s = q;
          }
        }
      }
    } else s = earnedIn(o, F, U);
    if (W.type === 'daily' && !f.length) return;
    const M = moveWeekend(m.d, W.weekend);
    if (M < l || M > D) return;
    const I =
      W.type === 'monthdays' && m.count > 1
        ? m.idx === m.count - 1
          ? 'Зарплата'
          : m.idx === 0
            ? 'Аванс'
            : 'Выплата'
        : W.type === 'daily'
          ? 'За смену'
          : W.type === 'once'
            ? 'Разовая выплата'
            : 'Зарплата';
    j.push({
      job: o,
      date: M,
      nominal: m.d,
      amount: Math.round(s * 100) / 100,
      shifts: f.length,
      period: {
        from: F,
        to: U,
      },
      label: I,
    });
  });
  j.sort((left, right) => left.date - right.date);
  if (W.type !== 'daily') return j;
  const g = [];
  for (const m of j) {
    const x = g.at(-1);
    if (x && iso(x.date) === iso(m.date)) {
      x.amount = Math.round((x.amount + m.amount) * 100) / 100;
      x.shifts += m.shifts;
      if (m.period.from < x.period.from) x.period.from = m.period.from;
      if (m.period.to > x.period.to) x.period.to = m.period.to;
    } else
      g.push({
        ...m,
        period: {
          ...m.period,
        },
      });
  }
  return g;
}
export function monthSummary(o, l, D) {
  const date = new Date(l, D, 1),
    date2 = new Date(l, D + 1, 0),
    z = shiftsIn(o, date, date2),
    P =
      o.pay?.mode === 'salary' && z.length
        ? +o.pay.amount || 0
        : z.reduce((j, g) => j + shiftPay(o, g), 0),
    n = payouts(o, date, date2),
    S = z.reduce((j, g) => j + shiftHours(o, g), 0);
  return {
    shifts: z.length,
    hours: Math.round(S * 10) / 10,
    earned: P,
    paid: n.reduce((j, g) => j + g.amount, 0),
    pays: n,
  };
}
export function money(o, l = '₽') {
  const D = Math.round((+o || 0) * 100) / 100,
    W = D.toLocaleString('ru-RU', {
      minimumFractionDigits: D % 1 ? 2 : 0,
      maximumFractionDigits: 2,
    });
  return l === '$' || l === '€' ? '' + l + W : W + ' ' + l;
}
export function payoutText(o) {
  const l = o.payout || {},
    D =
      l.weekend === 'before'
        ? ', с выходных — на пятницу'
        : l.weekend === 'after'
          ? ', с выходных — на понедельник'
          : '',
    W = +l.lag ? ' с задержкой ' + l.lag + ' дн.' : '';
  if (l.type === 'monthdays')
    return (l.days || []).map((J) => J.day).join(' и ') + ' числа каждого месяца' + W + D;
  if (l.type === 'weekly') return 'каждую неделю ' + WEEKDAYS_EVERY[(+l.weekday || 5) - 1] + W + D;
  if (l.type === 'biweekly') return 'раз в две недели' + W + D;
  if (l.type === 'daily') return +l.lag ? 'через ' + l.lag + ' дн. после смены' + D : 'в день смены' + D;
  if (l.type === 'once') return 'один раз — ' + (parseDay(l.date)?.toLocaleDateString('ru-RU') || '?');
  return '';
}
