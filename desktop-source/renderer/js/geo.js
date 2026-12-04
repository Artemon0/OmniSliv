let data = null;
export async function loadGeo() {
  if (data) return data;
  const [{ default: o }, { default: l }] = await Promise.all([
      import('../data/countries.js'),
      import('../data/cities.js'),
    ]),
    D = new Map(o.map((J) => [J.a, J])),
    W = l.map(([J, z, P, n, S, j, g, m]) => ({
      en: J,
      ru: z,
      name: z || J,
      a2: P,
      lat: n,
      lng: S,
      tz: j,
      pop: g,
      prov: m,
    }));
  data = {
    countries: o,
    byIso: D,
    cities: W,
  };
  return data;
}
export const countryName = (o) => data?.byIso.get(o)?.n || o;
const fmtCache = new Map();
function fmt(o, l, D) {
  const W = o + '|' + l;
  if (!fmtCache.has(W))
    fmtCache.set(
      W,
      new Intl.DateTimeFormat('ru-RU', {
        timeZone: o,
        ...D,
      })
    );
  return fmtCache.get(W);
}
export const LOCAL_TZ = Intl.DateTimeFormat().resolvedOptions().timeZone;
export function timeIn(o, l = new Date(), { seconds = false, h12 = false } = {}) {
  return fmt(o, 't' + seconds + h12, {
    hour: '2-digit',
    minute: '2-digit',
    ...(seconds
      ? {
          second: '2-digit',
        }
      : {}),
    hour12: h12,
  }).format(l);
}
export const dateIn = (o, l = new Date()) =>
  fmt(o, 'd', {
    weekday: 'short',
    day: 'numeric',
    month: 'short',
  }).format(l);
export function offsetMin(o, l = new Date()) {
  const D = Object.fromEntries(
      fmt(o, 'parts', {
        hourCycle: 'h23',
        year: 'numeric',
        month: 'numeric',
        day: 'numeric',
        hour: 'numeric',
        minute: 'numeric',
      })
        .formatToParts(l)
        .map((J) => [J.type, J.value])
    ),
    W = Date.UTC(+D.year, +D.month - 1, +D.day, +D.hour % 24, +D.minute);
  return Math.round((W - Math.floor(l.getTime() / 60000) * 60000) / 60000);
}
export function utcLabel(o) {
  const l = o < 0 ? '−' : '+',
    D = Math.abs(o);
  return 'UTC' + l + Math.floor(D / 60) + (D % 60 ? ':' + String(D % 60).padStart(2, '0') : '');
}
export function diffLabel(o, l = new Date()) {
  const D = offsetMin(o, l) - offsetMin(LOCAL_TZ, l);
  if (!D) return 'как у вас';
  const W = Math.abs(D);
  return (
    '' +
    (D > 0 ? '+' : '−') +
    (Math.floor(W / 60) ? Math.floor(W / 60) + ' ч' : '') +
    (W % 60 ? ' ' + (W % 60) + ' мин' : '')
  ).trim();
}
export function hourIn(o, l = new Date()) {
  const D = Object.fromEntries(
    fmt(o, 'hm', {
      hourCycle: 'h23',
      hour: 'numeric',
      minute: 'numeric',
    })
      .formatToParts(l)
      .map((W) => [W.type, W.value])
  );
  return (+D.hour % 24) + +D.minute / 60;
}
export const isNight = (o, l) => {
  const D = hourIn(o, l);
  return D < 6 || D >= 21;
};
export const zoneCity = (o) => o.split('/').pop().replace(/_/g, ' ');
export function zoneName(o) {
  try {
    return (
      new Intl.DateTimeFormat('ru-RU', {
        timeZone: o,
        timeZoneName: 'longGeneric',
      })
        .formatToParts(new Date())
        .find((l) => l.type === 'timeZoneName')?.value || o
    );
  } catch {
    return o;
  }
}
const RAD = Math.PI / 180;
export const merc = (o, l) => [
  o,
  -Math.log(Math.tan(Math.PI / 4 + (Math.max(-85, Math.min(85, l)) * RAD) / 2)) / RAD,
];
export function needsShift(o) {
  let l = 999,
    D = -999;
  for (const W of o.p)
    for (const J of W)
      for (let z = 0; z < J.length; z += 2) {
        l = Math.min(l, J[z]);
        D = Math.max(D, J[z]);
      }
  return D - l > 18000;
}
const lonFix = (o, l) => (l && o < 0 ? o + 360 : o);
export function countryPath(o, { shift = false, step = 1 } = {}) {
  let l = '';
  for (const D of o.p) {
    for (const W of D) {
      const J = W.length / 2,
        z = J > 400 ? step : 1;
      let P = null;
      for (let S = 0; S < J; S += z) {
        const j = lonFix(W[S * 2] / 100, shift),
          [g, m] = merc(j, W[S * 2 + 1] / 100),
          X = P !== null && Math.abs(j - P) > 180;
        l += '' + (P === null || X ? 'M' : 'L') + g.toFixed(2) + ' ' + m.toFixed(2);
        P = j;
      }
      l += 'Z';
    }
  }
  return l;
}
export function countryBounds(o, l) {
  let D = Infinity,
    W = Infinity,
    J = -Infinity,
    z = -Infinity;
  for (const P of o.p)
    for (const n of P)
      for (let S = 0; S < n.length; S += 2) {
        const [j, g] = merc(lonFix(n[S] / 100, l), n[S + 1] / 100);
        D = Math.min(D, j);
        J = Math.max(J, j);
        W = Math.min(W, g);
        z = Math.max(z, g);
      }
  return {
    x1: D,
    y1: W,
    x2: J,
    y2: z,
  };
}
export const projectCity = (o, l) => merc(lonFix(o.lng, l), o.lat);
const C = (o) => new Set(o.split(' '));
export const CONTINENTS = [
  {
    id: 'world',
    name: 'Весь мир',
  },
  {
    id: 'eurasia',
    name: 'Евразия',
    box: [-25, 78, 190, -11],
    parts: ['europe', 'asia'],
  },
  {
    id: 'europe',
    name: 'Европа',
    box: [-25, 71.5, 45, 34],
    a2: C(
      'AD AL AT AX BA BE BG BY CH CY CZ DE DK EE ES FI FO FR GB GG GI GR HR HU IE IM IS IT JE LI LT LU LV MC MD ME MK MT NL NO PL PT RO RS RU SE SI SJ SK SM UA VA XK'
    ),
  },
  {
    id: 'asia',
    name: 'Азия',
    box: [25, 78, 190, -11],
    a2: C(
      'AE AF AM AZ BD BH BN BT CN GE HK ID IL IN IQ IR JO JP KG KH KP KR KW KZ LA LB LK MM MN MO MV MY NP OM PH PK PS QA RU SA SG SY TH TJ TL TM TR TW UZ VN YE'
    ),
  },
  {
    id: 'africa',
    name: 'Африка',
    box: [-26, 38, 58, -36],
    a2: C(
      'AO BF BI BJ BW CD CF CG CI CM CV DJ DZ EG EH ER ET GA GH GM GN GQ GW KE KM LR LS LY MA MG ML MR MU MW MZ NA NE NG RE RW SC SD SH SL SN SO SS ST SZ TD TG TN TZ UG YT ZA ZM ZW'
    ),
  },
  {
    id: 'namerica',
    name: 'Сев. Америка',
    box: [-170, 75, -50, 6],
    a2: C(
      'AG AI AW BB BL BM BQ BS BZ CA CR CU CW DM DO GD GL GP GT HN HT JM KN KY LC MF MQ MS MX NI PA PM PR SV SX TC TT US VC VG VI'
    ),
  },
  {
    id: 'samerica',
    name: 'Юж. Америка',
    box: [-92, 13, -33, -56],
    a2: C('AR BO BR CL CO EC FK GF GY PE PY SR UY VE'),
  },
  {
    id: 'oceania',
    name: 'Океания',
    box: [110, 3, 200, -50],
    a2: C('AS AU CK FJ FM GU KI MH MP NC NF NR NU NZ PF PG PN PW SB TK TO TV VU WF WS'),
  },
];
export function inContinent(o, l) {
  const D = CONTINENTS.find((W) => W.id === o);
  if (!D || D.id === 'world') return true;
  if (D.parts) return D.parts.some((W) => inContinent(W, l));
  return D.a2.has(l);
}
export function nightPath(o = new Date()) {
  const l =
      (Date.UTC(o.getUTCFullYear(), o.getUTCMonth(), o.getUTCDate()) -
        Date.UTC(o.getUTCFullYear(), 0, 0)) /
      86400000,
    D = -23.44 * Math.cos(((2 * Math.PI) / 365) * (l + 10)) * RAD,
    W = o.getUTCHours() + o.getUTCMinutes() / 60 + o.getUTCSeconds() / 3600,
    J = (12 - W) * 15,
    z = [];
  for (let n = -180; n <= 180; n += 2) {
    const S = Math.atan(-Math.cos((n - J) * RAD) / Math.tan(D)) / RAD;
    z.push(merc(n, S));
  }
  const P = D > 0 ? merc(0, -85)[1] : merc(0, 85)[1];
  return (
    'M' +
    z.map(([j, g]) => j.toFixed(1) + ' ' + g.toFixed(1)).join('L') +
    'L180 ' +
    P.toFixed(1) +
    'L-180 ' +
    P.toFixed(1) +
    'Z'
  );
}
