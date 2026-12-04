import { api, settings } from './api.js';
import { h, clear, icon } from './ui.js';
import { loadGeo, countryName } from './geo.js';
!document.getElementById('wx-css') &&
  document.head.appendChild(
    h('link', {
      id: 'wx-css',
      rel: 'stylesheet',
      href: new URL('../styles/weather.css', import.meta.url).href,
    })
  );
const WMO = {
  0: ['Ясно', 'clear'],
  1: ['Преимущественно ясно', 'mostly'],
  2: ['Переменная облачность', 'partly'],
  3: ['Пасмурно', 'cloudy'],
  45: ['Туман', 'fog'],
  48: ['Туман с изморозью', 'fog'],
  51: ['Слабая морось', 'drizzle'],
  53: ['Морось', 'drizzle'],
  55: ['Сильная морось', 'drizzle'],
  56: ['Ледяная морось', 'sleet'],
  57: ['Сильная ледяная морось', 'sleet'],
  61: ['Небольшой дождь', 'rain'],
  63: ['Дождь', 'rain'],
  65: ['Сильный дождь', 'heavy'],
  66: ['Ледяной дождь', 'sleet'],
  67: ['Сильный ледяной дождь', 'sleet'],
  71: ['Небольшой снег', 'snow'],
  73: ['Снег', 'snow'],
  75: ['Сильный снег', 'heavysnow'],
  77: ['Снежная крупа', 'snow'],
  80: ['Небольшой ливень', 'showers'],
  81: ['Ливень', 'showers'],
  82: ['Сильный ливень', 'heavy'],
  85: ['Снегопад', 'snowshowers'],
  86: ['Сильный снегопад', 'heavysnow'],
  95: ['Гроза', 'thunder'],
  96: ['Гроза с градом', 'thunder'],
  99: ['Сильная гроза с градом', 'thunder'],
};
export const wxText = (o) => WMO[o]?.[0] || 'Нет данных';
export const wxKind = (o) => WMO[o]?.[1] || 'cloudy';
const SUN = '#fbbf24',
  cloudPath = 'M20 46a9 9 0 0 1-1-18 13 13 0 0 1 25-4 10 10 0 0 1 3 22z',
  sun = (o, l, D, W = true) =>
    '<g class="wx-sun"><circle cx="' +
    o +
    '" cy="' +
    l +
    '" r="' +
    D +
    '" fill="' +
    SUN +
    '"/>' +
    (W
      ? '<g class="wx-rays" style="transform-origin:' +
        o +
        'px ' +
        l +
        'px" stroke="' +
        SUN +
        '" stroke-width="3" stroke-linecap="round">' +
        [0, 45, 90, 135, 180, 225, 270, 315]
          .map((J) => {
            const z = (Math.PI / 180) * J,
              P = D + 4,
              n = D + 8.5;
            return (
              '<line x1="' +
              (o + Math.cos(z) * P).toFixed(1) +
              '" y1="' +
              (l + Math.sin(z) * P).toFixed(1) +
              '" x2="' +
              (o + Math.cos(z) * n).toFixed(1) +
              '" y2="' +
              (l + Math.sin(z) * n).toFixed(1) +
              '"/>'
            );
          })
          .join('') +
        '</g>'
      : '') +
    '</g>',
  moon = (o, l, D) =>
    '<path class="wx-moon" d="M' +
    (o + D * 0.25) +
    ' ' +
    (l - D) +
    'a' +
    D +
    ' ' +
    D +
    ' 0 1 0 ' +
    D * 0.75 +
    ' ' +
    D * 1.55 +
    'A' +
    D * 0.8 +
    ' ' +
    D * 0.8 +
    ' 0 0 1 ' +
    (o + D * 0.25) +
    ' ' +
    (l - D) +
    'z" fill="#e2e8f0" stroke="#94a3b8" stroke-width="1"/>',
  cloud = (o = 'light', l = '') =>
    '<path class="wx-cloud ' + o + '" d="' + cloudPath + '" transform="' + l + '"/>',
  drops = (o, l = '#60a5fa') => {
    const D = o >= 5 ? [20, 27, 34, 41, 48] : o === 3 ? [24, 33, 42] : [27, 38];
    return (
      '<g class="wx-drops" stroke="' +
      l +
      '" stroke-width="3" stroke-linecap="round">' +
      D.map(
        (W, J) =>
          '<line style="animation-delay:' +
          (J * 0.23).toFixed(2) +
          's" x1="' +
          W +
          '" y1="' +
          (48 + (J % 2) * 3) +
          '" x2="' +
          (W - 2.5) +
          '" y2="' +
          (55 + (J % 2) * 3) +
          '"/>'
      ).join('') +
      '</g>'
    );
  },
  flakes = (o) => {
    const l = o >= 5 ? [20, 28, 36, 44, 32] : [24, 33, 42];
    return (
      '<g class="wx-flakes" fill="#e0f2fe" stroke="#7dd3fc" stroke-width="1">' +
      l
        .map(
          (D, W) =>
            '<circle style="animation-delay:' +
            (W * 0.3).toFixed(2) +
            's" cx="' +
            D +
            '" cy="' +
            (52 + (W % 2) * 5) +
            '" r="2.6"/>'
        )
        .join('') +
      '</g>'
    );
  },
  bolt =
    '<path class="wx-bolt" d="M33 40l-7 12h6l-3 10 10-14h-6l4-8z" fill="#facc15" stroke="#ca8a04" stroke-width="1" stroke-linejoin="round"/>',
  fog =
    '<g stroke="#94a3b8" stroke-width="3" stroke-linecap="round" class="wx-fog"><line x1="12" y1="50" x2="46" y2="50"/><line x1="18" y1="56" x2="52" y2="56"/></g>';
export function wxIcon(o, l = true, D = 48) {
  const W = wxKind(o),
    J = (S, j, g) => (l ? sun(S, j, g) : moon(S, j, g)),
    z = 'translate(0 -7)';
  let P;
  switch (W) {
    case 'clear':
      P = l ? sun(32, 32, 12) : moon(30, 32, 15);
      break;
    case 'mostly':
      P = J(26, 25, 10) + cloud('light', 'translate(10 8) scale(.72)');
      break;
    case 'partly':
      P = J(23, 22, 10) + cloud('light', 'translate(2 2)');
      break;
    case 'cloudy':
      P = cloud('dark', 'translate(10 -6) scale(.8)') + cloud('light', 'translate(-2 2)');
      break;
    case 'fog':
      P = cloud('light', z) + fog;
      break;
    case 'drizzle':
      P = cloud('light', z) + drops(2);
      break;
    case 'rain':
      P = cloud('dark', z) + drops(3);
      break;
    case 'heavy':
      P = cloud('storm', z) + drops(5);
      break;
    case 'showers':
      P = J(22, 16, 8) + cloud('light', z) + drops(3);
      break;
    case 'sleet':
      P =
        cloud('dark', z) +
        drops(2) +
        flakes(3).replace(/cx="(\d+)"/g, (S, j) => 'cx="' + (+j + 4) + '"');
      break;
    case 'snow':
      P = cloud('light', z) + flakes(3);
      break;
    case 'snowshowers':
      P = J(22, 16, 8) + cloud('light', z) + flakes(3);
      break;
    case 'heavysnow':
      P = cloud('dark', z) + flakes(5);
      break;
    case 'thunder':
      P = cloud('storm', z) + bolt + drops(2);
      break;
    default:
      P = cloud('light');
  }
  const n = document.createElement('template');
  n.innerHTML =
    '<svg class="wx-ic wx-' +
    W +
    '" viewBox="0 0 64 64" width="' +
    D +
    '" height="' +
    D +
    '" aria-label="' +
    wxText(o) +
    '">' +
    P +
    '</svg>';
  return n.content.firstChild;
}
export const cfg = () => settings.get().weather || {};
export function units() {
  const o = cfg(),
    l = o.unit === 'f';
  return {
    temp: l ? 'f' : 'c',
    wind: o.wind || (l ? 'mph' : 'ms'),
    pressure: o.pressure || (l ? 'hpa' : 'mmhg'),
  };
}
export const toTemp = (o) => (o == null ? null : units().temp === 'f' ? (o * 9) / 5 + 32 : o);
export function temp(o, l = false) {
  const D = toTemp(o);
  if (D == null || isNaN(D)) return '—';
  const W = Math.round(D),
    J = units().temp === 'c' && W > 0 ? '+' + W : W < 0 ? '−' + Math.abs(W) : String(W);
  return J + '°' + (l ? (units().temp === 'f' ? 'F' : 'C') : '');
}
const WIND = {
  ms: [1, 'м/с'],
  kmh: [3.6, 'км/ч'],
  mph: [2.23694, 'mph'],
};
export function wind(o, l = true) {
  if (o == null) return '—';
  const [D, W] = WIND[units().wind] || WIND.ms,
    J = o * D;
  return (
    '' +
    (J < 10 && units().wind === 'ms'
      ? J.toFixed(1).replace('.', ',').replace(',0', '')
      : Math.round(J)) +
    (l ? ' ' + W : '')
  );
}
export const windUnit = () => (WIND[units().wind] || WIND.ms)[1];
export function pressure(o) {
  if (o == null) return '—';
  return units().pressure === 'hpa' ? Math.round(o) + ' гПа' : Math.round(o * 0.750062) + ' мм рт. ст.';
}
const DIRS = [
  'С',
  'ССВ',
  'СВ',
  'ВСВ',
  'В',
  'ВЮВ',
  'ЮВ',
  'ЮЮВ',
  'Ю',
  'ЮЮЗ',
  'ЮЗ',
  'ЗЮЗ',
  'З',
  'ЗСЗ',
  'СЗ',
  'ССЗ',
];
export const windDir = (o) => (o == null ? '' : DIRS[Math.round((((o % 360) + 360) % 360) / 22.5) % 16]);
export const windArrow = (o, l = 14) => {
  const element = icon('navigation-2', l);
  element.classList.add('wx-arrow');
  element.style.transform = 'rotate(' + ((o ?? 0) + 180) + 'deg)';
  return element;
};
export function uvLevel(o) {
  if (o == null)
    return {
      text: '—',
      color: 'var(--text-3)',
    };
  if (o < 3)
    return {
      text: 'низкий',
      color: '#22c55e',
    };
  if (o < 6)
    return {
      text: 'умеренный',
      color: '#eab308',
    };
  if (o < 8)
    return {
      text: 'высокий',
      color: '#f97316',
    };
  if (o < 11)
    return {
      text: 'очень высокий',
      color: '#ef4444',
    };
  return {
    text: 'экстремальный',
    color: '#a855f7',
  };
}
export const AQI_LEVELS = [
  [20, 'хорошее', '#22c55e'],
  [40, 'приемлемое', '#84cc16'],
  [60, 'умеренное', '#eab308'],
  [80, 'плохое', '#f97316'],
  [100, 'очень плохое', '#ef4444'],
  [Infinity, 'крайне плохое', '#a855f7'],
];
export function aqiLevel(o) {
  if (o == null)
    return {
      text: 'нет данных',
      color: 'var(--text-3)',
    };
  const [, l, D] = AQI_LEVELS.find(([W]) => o <= W);
  return {
    text: l,
    color: D,
  };
}
const fmts = new Map();
function f(o, l, D) {
  const W = o + '|' + l;
  if (!fmts.has(W))
    try {
      fmts.set(
        W,
        new Intl.DateTimeFormat('ru-RU', {
          timeZone: o,
          ...D,
        })
      );
    } catch {
      fmts.set(W, new Intl.DateTimeFormat('ru-RU', D));
    }
  return fmts.get(W);
}
export const hm = (o, l) =>
  f(l, 'hm', {
    hour: '2-digit',
    minute: '2-digit',
    hourCycle: 'h23',
  }).format(o);
export const hourOf = (o, l) =>
  +f(l, 'h', {
    hour: 'numeric',
    hourCycle: 'h23',
  }).format(o) % 24;
export const weekday = (o, l) =>
  f(l, 'wd', {
    weekday: 'short',
  }).format(o);
export const dayMonth = (o, l) =>
  f(l, 'dm', {
    day: 'numeric',
    month: 'short',
  }).format(o);
export const longDate = (o, l) =>
  f(l, 'ld', {
    weekday: 'long',
    day: 'numeric',
    month: 'long',
  }).format(o);
const ymd = (o, l) =>
  f(l, 'ymd', {
    year: 'numeric',
    month: '2-digit',
    day: '2-digit',
  }).format(o);
export const sameDay = (o, l, D) => ymd(o, D) === ymd(l, D);
export function dayName(o, l) {
  const D = Date.now();
  if (sameDay(o, D, l)) return 'Сегодня';
  if (sameDay(o, D + 86400000, l)) return 'Завтра';
  const W = weekday(o, l);
  return W.charAt(0).toUpperCase() + W.slice(1);
}
export function parse(o) {
  const l = o.forecast || {},
    W = l.timezone || 'UTC',
    J = l.hourly || {},
    z = l.daily || {},
    P = l.current || {},
    n = (J.time || []).map((x, X) => ({
      t: x * 1000,
      temp: J.temperature_2m?.[X],
      feels: J.apparent_temperature?.[X],
      hum: J.relative_humidity_2m?.[X],
      pop: J.precipitation_probability?.[X],
      precip: J.precipitation?.[X],
      code: J.weather_code?.[X],
      wind: J.wind_speed_10m?.[X],
      dir: J.wind_direction_10m?.[X],
      gust: J.wind_gusts_10m?.[X],
      uv: J.uv_index?.[X],
      day: J.is_day?.[X] !== 0,
      pressure: J.pressure_msl?.[X],
    })),
    S = (z.time || []).map((x, X) => ({
      t: x * 1000,
      code: z.weather_code?.[X],
      max: z.temperature_2m_max?.[X],
      min: z.temperature_2m_min?.[X],
      fmax: z.apparent_temperature_max?.[X],
      fmin: z.apparent_temperature_min?.[X],
      sunrise: z.sunrise?.[X] * 1000,
      sunset: z.sunset?.[X] * 1000,
      daylight: z.daylight_duration?.[X],
      uv: z.uv_index_max?.[X],
      precip: z.precipitation_sum?.[X],
      pop: z.precipitation_probability_max?.[X],
      phours: z.precipitation_hours?.[X],
      wind: z.wind_speed_10m_max?.[X],
      gust: z.wind_gusts_10m_max?.[X],
      dir: z.wind_direction_10m_dominant?.[X],
    })),
    j = {
      t: (P.time || 0) * 1000,
      temp: P.temperature_2m,
      feels: P.apparent_temperature,
      hum: P.relative_humidity_2m,
      day: P.is_day !== 0,
      precip: P.precipitation,
      code: P.weather_code,
      clouds: P.cloud_cover,
      pressure: P.pressure_msl,
      wind: P.wind_speed_10m,
      dir: P.wind_direction_10m,
      gust: P.wind_gusts_10m,
      uv: P.uv_index,
      vis: P.visibility,
      dew: P.dew_point_2m,
    },
    g = o.air?.hourly || {},
    m = (g.time || []).map((x, X) => ({
      t: x * 1000,
      eu: g.european_aqi?.[X],
      us: g.us_aqi?.[X],
      pm25: g.pm2_5?.[X],
      pm10: g.pm10?.[X],
    }));
  return {
    tz: W,
    offset: l.utc_offset_seconds || 0,
    elevation: l.elevation,
    cur: j,
    hourly: n,
    daily: S,
    air: o.air?.current || null,
    airHourly: m,
    fetchedAt: o.fetchedAt,
    offline: !!o.offline,
    error: o.error,
  };
}
export const placeId = (o, l) => (+o).toFixed(2) + ',' + (+l).toFixed(2);
let ipPlace = null;
export async function locate(o = false) {
  if (ipPlace && !o) return ipPlace;
  const l = await api.get('/weather/locate' + (o ? '?force=true' : ''));
  ipPlace = {
    id: 'auto',
    auto: true,
    name: l.name,
    region: l.region,
    country: l.country,
    cc: l.countryCode,
    lat: l.lat,
    lon: l.lon,
    tz: l.tz,
    offline: l.offline,
  };
  return ipPlace;
}
export async function resolvePlace(o = 'current') {
  const l = cfg(),
    D = !o || o === 'current' ? l.current || 'auto' : o;
  if (D !== 'auto') {
    const W = (l.places || []).find((J) => J.id === D);
    if (W) return W;
  }
  return locate();
}
export const fetchWeather = async (o, l = false) =>
  parse(await api.get('/weather?lat=' + o.lat + '&lon=' + o.lon + (l ? '&force=true' : '')));
const norm = (o) =>
  String(o || '')
    .toLowerCase()
    .replace(/ё/g, 'е')
    .trim();
export async function searchLocal(o, l = 8) {
  o = norm(o);
  if (!o) return [];
  const { cities: cities } = await loadGeo(),
    W = [];
  for (const J of cities) {
    const z = norm(J.ru),
      P = norm(J.en);
    let n = 0;
    if (z === o || P === o) n = 3;
    else {
      if (z.startsWith(o) || P.startsWith(o)) n = 2;
      else {
        if (o.length >= 3 && (z.includes(o) || P.includes(o))) n = 1;
      }
    }
    if (n) W.push([n, J]);
    if (W.length > 400) break;
  }
  W.sort((left, right) => right[0] - left[0] || right[1].pop - left[1].pop);
  return W.slice(0, l).map(([, S]) => ({
    id: placeId(S.lat, S.lng),
    name: S.name,
    region: S.prov,
    country: countryName(S.a2),
    cc: S.a2,
    lat: S.lat,
    lon: S.lng,
    tz: S.tz,
    pop: S.pop,
  }));
}
export async function searchRemote(o, l = 8) {
  const D = await api.get('/weather/search?q=' + encodeURIComponent(o) + '&count=' + l);
  return D.map((W) => ({
    id: placeId(W.lat, W.lon),
    name: W.name,
    region: W.region,
    country: W.country,
    cc: W.countryCode,
    lat: W.lat,
    lon: W.lon,
    tz: W.tz,
    pop: W.population,
  }));
}
export async function searchCities(o, l = 8) {
  const D = await searchLocal(o, l);
  let W = [];
  try {
    W = await searchRemote(o, l);
  } catch {}
  const J = (P, n) => Math.abs(P.lat - n.lat) < 0.15 && Math.abs(P.lon - n.lon) < 0.15,
    z = [...D];
  for (const P of W) if (!z.some((n) => J(n, P))) z.push(P);
  return z.slice(0, Math.max(l, D.length));
}
export const placeSub = (o) =>
  [o.region && o.region !== o.name ? o.region : null, o.country].filter(Boolean).join(', ');
export function weatherChip(o) {
  const wxChipElement = h('div', {
      class: 'wx-chip',
      title: 'Погода — открыть прогноз',
      onClick: o,
    }),
    D = async () => {
      try {
        const J = await resolvePlace(),
          z = await fetchWeather(J),
          P = z.daily[0];
        clear(
          wxChipElement,
          wxIcon(z.cur.code, z.cur.day, 54),
          h(
            'div',
            {
              class: 'wx-chip-main',
            },
            h(
              'div',
              {
                class: 'wx-chip-t',
              },
              temp(z.cur.temp)
            ),
            h(
              'div',
              {
                class: 'wx-chip-s',
              },
              '' + wxText(z.cur.code) + (P ? ' · ' + temp(P.max) + ' / ' + temp(P.min) : '')
            ),
            h(
              'div',
              {
                class: 'wx-chip-p',
              },
              icon(J.auto ? 'map-pin' : 'building-2', 12),
              J.name,
              z.offline ? ' · офлайн' : ''
            )
          )
        );
      } catch {
        clear(
          wxChipElement,
          icon('cloud-off'),
          h(
            'span',
            {
              class: 'small muted',
            },
            'Погода недоступна'
          )
        );
      }
    };
  D();
  const interval = setInterval(D, 15 * 60000);
  wxChipElement.refresh = D;
  wxChipElement.stop = () => clearInterval(interval);
  return wxChipElement;
}
export async function weatherItems(o, l) {
  const D = [],
    W = (J, z) => {
      const P = z.daily[0];
      return {
        icon: 'cloud-sun',
        title: J.name + ': ' + temp(z.cur.temp) + ', ' + wxText(z.cur.code).toLowerCase(),
        sub: [
          'ощущается ' + temp(z.cur.feels),
          P && 'днём ' + temp(P.max) + ', ночью ' + temp(P.min),
          'ветер ' + wind(z.cur.wind),
          P?.pop != null && 'осадки ' + P.pop + '%',
          z.offline && 'офлайн',
        ]
          .filter(Boolean)
          .join(' · '),
        run: () =>
          l.nav('weather', {
            place: J,
          }),
      };
    };
  if (o) {
    const J = (await searchCities(o, 4).catch(() => [])).slice(0, 3),
      z = await Promise.all(
        J.map(async (P) => {
          try {
            const n = W(P, await fetchWeather(P));
            return {
              ...n,
              sub: placeSub(P) + ' · ' + n.sub,
            };
          } catch {
            return {
              icon: 'map-pin',
              title: 'Погода: ' + P.name,
              sub: placeSub(P),
              run: () =>
                l.nav('weather', {
                  place: P,
                }),
            };
          }
        })
      );
    D.push(...z);
    if (!J.length)
      D.push({
        icon: 'search-x',
        title: 'Город «' + o + '» не найден',
        sub: 'Попробуйте по-русски или по-английски',
      });
  } else {
    const P = cfg(),
      n = [
        await resolvePlace().catch(() => null),
        ...(P.places || []).filter((j) => j.id !== (P.current || 'auto')).slice(0, 4),
      ].filter(Boolean),
      S = await Promise.all(
        n.map(async (j) => {
          try {
            return W(j, await fetchWeather(j));
          } catch {
            return null;
          }
        })
      );
    D.push(...S.filter(Boolean));
    if (!D.length)
      D.push({
        icon: 'cloud-off',
        title: 'Погода недоступна',
        sub: 'Нет сети и сохранённого прогноза',
      });
  }
  D.push({
    icon: 'cloud-sun',
    title: 'Открыть «Погоду»',
    sub: '48 часов, 14 дней, качество воздуха',
    run: () => l.nav('weather'),
  });
  return D;
}
