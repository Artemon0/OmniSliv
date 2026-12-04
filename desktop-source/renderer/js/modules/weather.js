import { settings } from '../api.js';
import {
  h,
  clear,
  icon,
  btn,
  iconBtn,
  pageHead,
  seg,
  debounce,
  toast,
  ctxMenu,
  sparkline,
  empty,
} from '../ui.js';
import { bindChart } from '../chart-hover.js';
import {
  wxIcon,
  wxText,
  temp,
  toTemp,
  wind,
  windUnit,
  windDir,
  windArrow,
  pressure,
  uvLevel,
  aqiLevel,
  AQI_LEVELS,
  units,
  cfg,
  hm,
  hourOf,
  dayName,
  dayMonth,
  longDate,
  sameDay,
  weekday,
  fetchWeather,
  locate,
  searchCities,
  placeSub,
  placeId,
} from '../weather-core.js';
const COL = 60,
  PAD_T = 26,
  PAD_B = 10,
  CH = 128,
  ru = (o, l = 1) =>
    Number(o).toLocaleString('ru-RU', {
      maximumFractionDigits: l,
    }),
  dur = (o) => {
    const l = Math.round(o / 60);
    return Math.floor(l / 60) + ' ч ' + (l % 60) + ' мин';
  },
  T_STOPS = [
    [-25, [99, 102, 241]],
    [-10, [56, 189, 248]],
    [0, [45, 212, 191]],
    [10, [132, 204, 22]],
    [20, [250, 204, 21]],
    [28, [249, 115, 22]],
    [36, [239, 68, 68]],
  ];
function tColor(o) {
  if (o <= T_STOPS[0][0]) return 'rgb(' + T_STOPS[0][1] + ')';
  for (let l = 1; l < T_STOPS.length; l++) {
    const [D, W] = T_STOPS[l - 1],
      [J, z] = T_STOPS[l];
    if (o <= J) {
      const P = (o - D) / (J - D);
      return 'rgb(' + W.map((n, S) => Math.round(n + (z[S] - n) * P)) + ')';
    }
  }
  return 'rgb(' + T_STOPS.at(-1)[1] + ')';
}
function smooth(o) {
  if (o.length < 2) return '';
  let l = 'M' + o[0][0] + ' ' + o[0][1].toFixed(1);
  for (let D = 0; D < o.length - 1; D++) {
    const W = o[D - 1] || o[D],
      J = o[D],
      z = o[D + 1],
      P = o[D + 2] || z,
      n = [J[0] + (z[0] - W[0]) / 6, J[1] + (z[1] - W[1]) / 6],
      S = [z[0] - (P[0] - J[0]) / 6, z[1] - (P[1] - J[1]) / 6];
    l +=
      'C' +
      n[0].toFixed(1) +
      ' ' +
      n[1].toFixed(1) +
      ' ' +
      S[0].toFixed(1) +
      ' ' +
      S[1].toFixed(1) +
      ' ' +
      z[0] +
      ' ' +
      z[1].toFixed(1);
  }
  return l;
}
const svgEl = (o) => {
  const l = document.createElement('template');
  l.innerHTML = o.trim();
  return l.content.firstChild;
};
export default {
  async mount(root, { navigate: navigate }) {
    let D = [...(cfg().places || [])],
      W = cfg().current || 'auto',
      J = null,
      z = null,
      P = null,
      n = null;
    const S = new Map();
    let j = true,
      g = 0;
    const wxStatusElement = h('span', {
        class: 'small muted wx-status',
      }),
      x = seg(
        [
          ['c', '°C'],
          ['f', '°F'],
        ],
        units().temp,
        (N) =>
          settings.patch({
            weather: {
              unit: N,
            },
          })
      ),
      wxPlacesElement = h('div', {
        class: 'wx-places',
      }),
      wxBodyElement = h('div', {
        class: 'wx-body',
      }),
      U = h('input', {
        class: 'input',
        placeholder: 'Найти город…',
        spellcheck: false,
      }),
      wxResultsElement = h('div', {
        class: 'wx-results',
      }),
      wxSearchElement = h(
        'div',
        {
          class: 'wx-search search-box',
        },
        icon('search'),
        U,
        wxResultsElement
      ),
      s = () => (W === 'tmp' ? J : W === 'auto' ? z : D.find((N) => N.id === W)) || z || D[0] || null,
      M = (N) =>
        settings
          .patch({
            weather: N,
          })
          .catch(() => {});
    function I() {
      const N = (k, B, e) => {
        const b = S.get(B);
        return h(
          'div',
          {
            class: ['chip wx-pchip', W === B && 'active'],
            title: k ? [k.name, placeSub(k)].filter(Boolean).join(' — ') : '',
            onClick: () => u(B),
            onContextmenu:
              B === 'auto' || B === 'tmp'
                ? null
                : (T) =>
                    ctxMenu(T, [
                      {
                        label: 'Виджет на рабочий стол',
                        icon: 'app-window',
                        onClick: () =>
                          window.omni.invoke('widget:open', 'weather', {
                            place: B,
                          }),
                      },
                      {
                        label: 'Переместить левее',
                        icon: 'arrow-left',
                        onClick: () => H(B, -1),
                      },
                      {
                        label: 'Переместить правее',
                        icon: 'arrow-right',
                        onClick: () => H(B, 1),
                      },
                      '-',
                      {
                        label: 'Удалить город',
                        icon: 'trash-2',
                        danger: true,
                        onClick: () => y(B),
                      },
                    ]),
          },
          e,
          h(
            'span',
            {
              class: 'ellipsis',
            },
            k?.name || 'Определяю…'
          ),
          b
            ? h(
                'span',
                {
                  class: 'wx-pchip-t',
                },
                wxIcon(b.code, b.day, 18),
                temp(b.temp)
              )
            : null,
          B !== 'auto' && B !== 'tmp'
            ? h(
                'button',
                {
                  class: 'wx-pchip-x',
                  title: 'Удалить',
                  onClick: (event) => {
                    event.stopPropagation();
                    y(B);
                  },
                },
                icon('x', 12)
              )
            : null
        );
      };
      clear(
        wxPlacesElement,
        N(
          z ||
            (P
              ? {
                  name: 'Местоположение недоступно',
                }
              : null),
          'auto',
          icon('map-pin', 14)
        ),
        D.map((k) => N(k, k.id)),
        J ? N(J, 'tmp', icon('eye', 14)) : null,
        J && W === 'tmp'
          ? btn('Сохранить город', {
              icon: 'star',
              cls: 'sm',
              onClick: () => q(J),
            })
          : null,
        wxSearchElement
      );
    }
    function u(N) {
      W = N;
      if (N !== 'tmp')
        M({
          current: N,
        });
      I();
      Z();
    }
    function q(N) {
      const k = N.id || placeId(N.lat, N.lon);
      if (!D.some((B) => B.id === k))
        D.push({
          id: k,
          name: N.name,
          region: N.region || null,
          country: N.country || null,
          cc: N.cc || null,
          lat: N.lat,
          lon: N.lon,
          tz: N.tz || null,
        });
      if (J && J.id === k) J = null;
      M({
        places: D,
      });
      u(k);
    }
    function y(N) {
      D = D.filter((k) => k.id !== N);
      S.delete(N);
      M({
        places: D,
        ...(W === N
          ? {
              current: 'auto',
            }
          : {}),
      });
      W === N && ((W = 'auto'), Z());
      I();
    }
    function H(N, k) {
      const B = D.findIndex((b) => b.id === N),
        e = B + k;
      if (B < 0 || e < 0 || e >= D.length) return;
      [D[B], D[e]] = [D[e], D[B]];
      M({
        places: D,
      });
      I();
    }
    async function c() {
      const N = [z && ['auto', z], ...D.map((k) => [k.id, k]), J && ['tmp', J]].filter(Boolean);
      await Promise.all(
        N.map(async ([k, B]) => {
          if (S.has(k) && k !== W) return;
          try {
            const e = await fetchWeather(B);
            S.set(k, {
              temp: e.cur.temp,
              code: e.cur.code,
              day: e.cur.day,
            });
          } catch {}
        })
      );
      I();
    }
    let Q = 0;
    const r = debounce(async (N) => {
      const k = ++Q;
      if (N.trim().length < 2) {
        wxResultsElement.classList.remove('on');
        return;
      }
      clear(
        wxResultsElement,
        h(
          'div',
          {
            class: 'wx-res muted small',
          },
          h('span', {
            class: 'spinner',
          }),
          'Ищу…'
        )
      );
      wxResultsElement.classList.add('on');
      const B = await searchCities(N, 8).catch(() => []);
      if (k !== Q) return;
      clear(
        wxResultsElement,
        B.length
          ? B.map((e) =>
              h(
                'div',
                {
                  class: 'wx-res',
                  onMousedown: (event) => {
                    event.preventDefault();
                    K(e, true);
                  },
                },
                icon('map-pin', 14),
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
                    h('b', e.name)
                  ),
                  h(
                    'div',
                    {
                      class: 'tiny muted ellipsis',
                    },
                    placeSub(e) || ru(e.lat, 2) + ', ' + ru(e.lon, 2)
                  )
                ),
                h(
                  'button',
                  {
                    class: 'btn sm ghost',
                    title: 'Посмотреть, не сохраняя',
                    onMousedown: (event) => {
                      event.preventDefault();
                      event.stopPropagation();
                      K(e, false);
                    },
                  },
                  icon('eye')
                )
              )
            )
          : h(
              'div',
              {
                class: 'wx-res muted small',
              },
              'Ничего не найдено'
            )
      );
    }, 220);
    function K(N, k) {
      U.value = '';
      U.blur();
      wxResultsElement.classList.remove('on');
      const B = placeId(N.lat, N.lon);
      if (D.some((e) => e.id === B)) return u(B);
      if (k) return q(N);
      J = {
        ...N,
        id: B,
      };
      S.delete('tmp');
      u('tmp');
    }
    U.addEventListener('input', () => r(U.value));
    U.addEventListener(
      'focus',
      () => U.value.trim().length >= 2 && wxResultsElement.classList.add('on')
    );
    U.addEventListener('blur', () => setTimeout(() => wxResultsElement.classList.remove('on'), 120));
    U.addEventListener('keydown', (event) => {
      event.key === 'Escape' && ((U.value = ''), wxResultsElement.classList.remove('on'));
      if (event.key === 'Enter')
        wxResultsElement.querySelector('.wx-res')?.dispatchEvent(new MouseEvent('mousedown'));
    });
    async function Z(N = false) {
      const k = ++g;
      let B = s();
      if (!B && W === 'auto')
        try {
          z = await locate();
          P = null;
          B = z;
          I();
        } catch (error) {
          P = error.message;
          I();
        }
      if (!B)
        return clear(
          wxBodyElement,
          empty(
            'map-pin-off',
            'Место не выбрано',
            P
              ? 'Не удалось определить местоположение: ' + P + '. Найдите свой город в поиске.'
              : 'Найдите город в поиске выше.'
          )
        );
      if (!n)
        clear(
          wxBodyElement,
          h(
            'div',
            {
              class: 'empty',
            },
            h('span', {
              class: 'spinner',
            })
          )
        );
      wxStatusElement.textContent = 'Обновляю…';
      try {
        const T = await fetchWeather(B, N);
        if (k !== g) return;
        n = T;
        S.set(W, {
          temp: T.cur.temp,
          code: T.cur.code,
          day: T.cur.day,
        });
        I();
        Y();
        if (T.offline)
          toast(
            'Нет связи с Open-Meteo',
            'Показан сохранённый прогноз от ' +
              new Date(T.fetchedAt).toLocaleString('ru-RU', {
                dateStyle: 'short',
                timeStyle: 'short',
              }),
            'warning'
          );
      } catch (error) {
        if (k !== g) return;
        wxStatusElement.textContent = '';
        clear(
          wxBodyElement,
          empty(
            'cloud-off',
            'Погода недоступна',
            error.message,
            btn('Повторить', {
              icon: 'refresh-cw',
              onClick: () => Z(true),
            })
          )
        );
      }
    }
    function Y() {
      const N = s(),
        k = n;
      if (!k || !N) return;
      wxStatusElement.textContent = '';
      clear(
        wxStatusElement,
        k.offline
          ? h(
              'span',
              {
                class: 'badge warn',
              },
              icon('wifi-off', 12),
              'офлайн'
            )
          : null,
        ' Обновлено в ' +
          new Date(k.fetchedAt).toLocaleTimeString('ru-RU', {
            hour: '2-digit',
            minute: '2-digit',
          })
      );
      clear(
        wxBodyElement,
        h(
          'div',
          {
            class: 'wx-top',
          },
          G(N, k),
          A(k)
        ),
        V(k),
        h(
          'div',
          {
            class: 'wx-bottom',
          },
          a(k),
          h(
            'div',
            {
              class: 'wx-side',
            },
            C(k),
            L(k)
          )
        ),
        h(
          'div',
          {
            class: 'tiny muted wx-credit',
          },
          'Данные: Open-Meteo.com (CC BY 4.0) · координаты ',
          ru(N.lat, 2) + ', ' + ru(N.lon, 2),
          k.elevation != null ? ' · высота ' + Math.round(k.elevation) + ' м' : ''
        )
      );
    }
    function G(N, k) {
      const cur = k.cur,
        e = k.daily[0] || {},
        b = h('span'),
        T = () => {
          b.textContent = hm(Date.now(), k.tz) + ' · ' + longDate(Date.now(), k.tz);
        };
      T();
      return h(
        'div',
        {
          class: ['card wx-hero', cur.day ? 'day' : 'night', 'k-' + cur.code],
        },
        h(
          'div',
          {
            class: 'wx-hero-place',
          },
          h(
            'div',
            h('h2', N.auto ? icon('map-pin') : null, N.name),
            h(
              'div',
              {
                class: 'small muted',
              },
              placeSub(N) || ''
            ),
            h(
              'div',
              {
                class: 'small dim',
              },
              b
            )
          ),
          h(
            'div',
            {
              class: 'wx-hero-acts',
            },
            iconBtn('app-window', 'Виджет с этим городом на рабочий стол', () => w()),
            N.auto
              ? iconBtn('locate-fixed', 'Определить местоположение заново', async () => {
                  try {
                    z = await locate(true);
                    S.delete('auto');
                    I();
                    Z(true);
                  } catch (error) {
                    toast('Не удалось', error.message, 'error');
                  }
                })
              : null
          )
        ),
        h(
          'div',
          {
            class: 'wx-hero-main',
          },
          wxIcon(cur.code, cur.day, 112),
          h(
            'div',
            h(
              'div',
              {
                class: 'wx-hero-t',
              },
              temp(cur.temp)
            ),
            h(
              'div',
              {
                class: 'wx-hero-d',
              },
              wxText(cur.code)
            ),
            h(
              'div',
              {
                class: 'dim',
              },
              'Ощущается как ' + temp(cur.feels)
            ),
            h(
              'div',
              {
                class: 'small muted',
              },
              'Днём ' +
                temp(e.max) +
                ' · ночью ' +
                temp(e.min) +
                (e.pop ? ' · осадки ' + e.pop + '%' : '')
            )
          )
        ),
        t(k)
          ? h(
              'div',
              {
                class: 'wx-summary small',
              },
              icon('sparkles', 14),
              t(k)
            )
          : null
      );
    }
    function t(N) {
      const hourly = N.hourly;
      if (!hourly.length) return '';
      const e = (p4) => p4.pop >= 50 || p4.precip >= 0.3,
        b = e(hourly[0]),
        T = hourly.findIndex((p4, p5) => p5 > 0 && e(p4) !== b),
        O = (p4) =>
          (sameDay(p4.t, Date.now(), N.tz) ? '' : dayName(p4.t, N.tz).toLowerCase() + ' ') +
          'около ' +
          hm(p4.t, N.tz),
        p0 = (p4) => [71, 73, 75, 77, 85, 86].includes(p4.code);
      if (T > 0 && T < 24)
        return b
          ? 'Осадки закончатся ' + O(hourly[T])
          : (p0(hourly[T]) ? 'Снег' : 'Дождь') + ' ожидается ' + O(hourly[T]);
      if (b && T < 0) return 'Осадки весь день';
      const p1 = hourly.slice(0, 24),
        p2 = p1.reduce((p4, p5) => (p5.temp > p4.temp ? p5 : p4)),
        p3 = p1.reduce((p4, p5) => (p5.temp < p4.temp ? p5 : p4));
      return (
        'Без осадков в ближайшие сутки · максимум ' +
        temp(p2.temp) +
        ' в ' +
        hm(p2.t, N.tz) +
        ', минимум ' +
        temp(p3.temp) +
        ' в ' +
        hm(p3.t, N.tz)
      );
    }
    function A(N) {
      const cur = N.cur,
        B = uvLevel(cur.uv),
        e = (b, T, O, p0, p1) =>
          h(
            'div',
            {
              class: 'card wx-tile',
            },
            h(
              'div',
              {
                class: 'wx-tile-l',
              },
              icon(b, 14),
              T
            ),
            h(
              'div',
              {
                class: 'wx-tile-v',
              },
              O,
              p1
            ),
            p0
              ? h(
                  'div',
                  {
                    class: 'tiny muted',
                  },
                  p0
                )
              : null
          );
      return h(
        'div',
        {
          class: 'wx-tiles',
        },
        e(
          'wind',
          'Ветер',
          wind(cur.wind),
          '' + windDir(cur.dir) + (cur.gust != null ? ' · порывы до ' + wind(cur.gust) : ''),
          windArrow(cur.dir, 18)
        ),
        e(
          'droplets',
          'Влажность',
          Math.round(cur.hum) + '%',
          cur.dew != null ? 'точка росы ' + temp(cur.dew) : ''
        ),
        e('gauge', 'Давление', pressure(cur.pressure), v(N)),
        e(
          'sun',
          'УФ-индекс',
          h(
            'span',
            {
              style: {
                color: B.color,
              },
            },
            ru(cur.uv ?? 0)
          ),
          '' + B.text + (N.daily[0]?.uv != null ? ' · макс. за день ' + ru(N.daily[0].uv) : '')
        ),
        e(
          'eye',
          'Видимость',
          cur.vis != null
            ? cur.vis >= 1000
              ? ru(cur.vis / 1000, cur.vis < 10000 ? 1 : 0) + ' км'
              : Math.round(cur.vis) + ' м'
            : '—',
          cur.vis != null && cur.vis < 1000 ? 'туман или дымка' : ''
        ),
        e(
          'cloud',
          'Облачность',
          Math.round(cur.clouds ?? 0) + '%',
          cur.clouds < 20 ? 'ясное небо' : cur.clouds < 60 ? 'местами облачно' : 'сплошные облака'
        ),
        e(
          'umbrella',
          'Осадки',
          ru(cur.precip ?? 0) + ' мм',
          N.daily[0]
            ? 'сегодня ' + ru(N.daily[0].precip ?? 0) + ' мм · ' + (N.daily[0].pop ?? 0) + '%'
            : ''
        ),
        e(
          'thermometer',
          'Ощущается',
          temp(cur.feels),
          Math.abs((cur.feels ?? 0) - (cur.temp ?? 0)) >= 2
            ? cur.feels < cur.temp
              ? cur.wind > 4
                ? 'холоднее из-за ветра'
                : 'холоднее из-за влажности'
              : 'теплее из-за влажности'
            : 'как на термометре'
        )
      );
    }
    function v(N) {
      const pressure2 = N.hourly[0]?.pressure,
        pressure3 = N.hourly[6]?.pressure;
      if (pressure2 == null || pressure3 == null) return '';
      const e = pressure3 - pressure2;
      return Math.abs(e) < 1
        ? 'стабильное'
        : e > 0
          ? 'растёт в ближайшие часы'
          : 'падает в ближайшие часы';
    }
    function V(k) {
      const hourly = k.hourly,
        length = hourly.length;
      if (length < 2) return null;
      const b = (length - 1) * COL,
        T = hourly.map((pP) => toTemp(pP.temp)),
        O = hourly.map((pP) => toTemp(pP.feels)),
        p0 = [...T, ...O].filter((pP) => pP != null),
        p1 = Math.min(...p0),
        p2 = Math.max(...p0),
        p3 = Math.max(1, p2 - p1),
        p4 = (pP) => PAD_T + (1 - (pP - p1) / p3) * (CH - PAD_T - PAD_B),
        p5 = T.map((pP, pn) => [pn * COL, p4(pP)]),
        p6 = O.map((pP, pn) => [pn * COL, p4(pP)]),
        p7 = 'wxg' + Math.random().toString(36).slice(2, 8),
        p8 = hourly
          .map((pP, pn) =>
            pP.day
              ? ''
              : '<rect class="wx-night" x="' +
                Math.max(0, pn * COL - COL / 2) +
                '" y="0" width="' +
                (Math.min(b, pn * COL + COL / 2) - Math.max(0, pn * COL - COL / 2)) +
                '" height="' +
                CH +
                '"/>'
          )
          .join(''),
        p9 = hourly
          .map((pP, pn) =>
            pn > 0 && hourOf(pP.t, k.tz) === 0
              ? '<line class="wx-mid" x1="' +
                (pn * COL - COL / 2) +
                '" y1="0" x2="' +
                (pn * COL - COL / 2) +
                '" y2="' +
                CH +
                '"/>'
              : ''
          )
          .join(''),
        pp = smooth(p5),
        pE = T.map(
          (pP, pn) =>
            '<text class="wx-tl" x="' +
            pn * COL +
            '" y="' +
            (p5[pn][1] - 9).toFixed(1) +
            '" text-anchor="middle">' +
            temp(hourly[pn].temp) +
            '</text>'
        ).join(''),
        po = svgEl(
          '<svg class="spark wx-chart" viewBox="0 0 ' +
            b +
            ' ' +
            CH +
            '" width="' +
            b +
            '" height="' +
            CH +
            '" style="width:' +
            b +
            'px;height:' +
            CH +
            'px;margin-left:' +
            COL / 2 +
            'px">\n        <defs><linearGradient id="' +
            p7 +
            '" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#f59e0b" stop-opacity=".35"/><stop offset="1" stop-color="#f59e0b" stop-opacity="0"/></linearGradient></defs>\n        ' +
            p8 +
            p9 +
            '\n        <path d="' +
            pp +
            'L' +
            b +
            ' ' +
            CH +
            'L0 ' +
            CH +
            'Z" fill="url(#' +
            p7 +
            ')"/>\n        <path d="' +
            smooth(p6) +
            '" class="wx-feels"/>\n        <path d="' +
            pp +
            '" class="wx-tline"/>\n        ' +
            pE +
            '</svg>'
        ),
        pl = (pP) => (pP == null ? null : pP);
      bindChart(po, {
        n: length,
        w: b,
        height: CH,
        times: hourly.map((pP) => pP.t),
        when: (pP, pn) => ({
          main: hm(pP, k.tz),
          sub:
            dayName(pP, k.tz) +
            ', ' +
            dayMonth(pP, k.tz) +
            ' · ' +
            wxText(hourly[pn].code).toLowerCase(),
        }),
        series: [
          {
            label: 'Температура',
            color: '#f59e0b',
            raw: hourly.map((pP) => pl(pP.temp)),
            ys: p5.map((pP) => pP[1]),
            fmt: (pP) => temp(pP),
            delta: false,
          },
          {
            label: 'Ощущается',
            color: '#a78bfa',
            raw: hourly.map((pP) => pl(pP.feels)),
            ys: p6.map((pP) => pP[1]),
            fmt: (pP) => temp(pP),
            delta: false,
          },
          {
            label: 'Вероятность осадков',
            color: '#60a5fa',
            raw: hourly.map((pP) => pl(pP.pop)),
            plot: false,
            fmt: (pP) => pP + '%',
            delta: false,
          },
          {
            label: 'Осадки',
            color: '#3b82f6',
            raw: hourly.map((pP) => pl(pP.precip)),
            plot: false,
            fmt: (pP) => ru(pP) + ' мм',
            delta: false,
          },
          {
            label: 'Ветер',
            color: '#2dd4bf',
            raw: hourly.map((pP) => pl(pP.wind)),
            plot: false,
            fmt: (pP) => wind(pP),
            delta: false,
          },
          {
            label: 'Порывы',
            color: '#14b8a6',
            raw: hourly.map((pP) => pl(pP.gust)),
            plot: false,
            fmt: (pP) => wind(pP),
            delta: false,
          },
          {
            label: 'Влажность',
            color: '#38bdf8',
            raw: hourly.map((pP) => pl(pP.hum)),
            plot: false,
            fmt: (pP) => Math.round(pP) + '%',
            delta: false,
          },
          {
            label: 'УФ-индекс',
            color: '#eab308',
            raw: hourly.map((pP) => pl(pP.uv)),
            plot: false,
            fmt: (pP) => ru(pP) + ' · ' + uvLevel(pP).text,
            delta: false,
          },
          {
            label: 'Давление',
            color: '#94a3b8',
            raw: hourly.map((pP) => pl(pP.pressure)),
            plot: false,
            fmt: (pP) => pressure(pP),
            delta: false,
          },
        ],
      });
      const pD = (pP, pn, ...pS) =>
          h(
            'div',
            {
              class: ['wx-hc', pn > 0 && hourOf(pP.t, k.tz) === 0 && 'mid', !pP.day && 'nt'],
            },
            pS
          ),
        pW = Math.max(1, ...hourly.map((pP) => pP.precip || 0)),
        wxHoursElement = h(
          'div',
          {
            class: 'wx-hours',
            style: {
              width: length * COL + 'px',
            },
          },
          h(
            'div',
            {
              class: 'wx-hrow',
            },
            hourly.map((pP, pn) =>
              pD(
                pP,
                pn,
                pn === 0
                  ? h('b', 'Сейчас')
                  : hourOf(pP.t, k.tz) === 0
                    ? h('b', weekday(pP.t, k.tz))
                    : hm(pP.t, k.tz)
              )
            )
          ),
          h(
            'div',
            {
              class: 'wx-hrow icons',
            },
            hourly.map((pP, pn) => pD(pP, pn, wxIcon(pP.code, pP.day, 30)))
          ),
          po,
          h(
            'div',
            {
              class: 'wx-hrow pop',
              title: 'Вероятность осадков и количество',
            },
            hourly.map((pP, pn) =>
              pD(
                pP,
                pn,
                h(
                  'div',
                  {
                    class: 'wx-pbar',
                  },
                  h('i', {
                    style: {
                      height: (pP.pop || 0) + '%',
                      opacity: 0.35 + Math.min(1, (pP.precip || 0) / pW) * 0.65,
                    },
                  })
                ),
                h(
                  'span',
                  {
                    class: pP.pop >= 30 ? 'wet' : '',
                  },
                  (pP.pop ?? 0) + '%'
                ),
                pP.precip >= 0.1
                  ? h(
                      'span',
                      {
                        class: 'tiny',
                      },
                      ru(pP.precip) + ' мм'
                    )
                  : null
              )
            )
          ),
          h(
            'div',
            {
              class: 'wx-hrow wind',
              title: 'Ветер, ' + windUnit(),
            },
            hourly.map((pP, pn) => pD(pP, pn, windArrow(pP.dir, 13), h('span', wind(pP.wind, false))))
          )
        ),
        pz = h(
          'div',
          {
            class: 'wx-hscroll',
          },
          wxHoursElement
        );
      pz.addEventListener(
        'wheel',
        (event) => {
          Math.abs(event.deltaY) > Math.abs(event.deltaX) &&
            ((pz.scrollLeft += event.deltaY), event.preventDefault());
        },
        {
          passive: false,
        }
      );
      return h(
        'div',
        {
          class: 'card wx-hourly',
        },
        h(
          'div',
          {
            class: 'card-head',
          },
          icon('clock-3'),
          h('h3', '48 часов'),
          h(
            'div',
            {
              class: 'wx-legend tiny muted',
            },
            h('span', {
              class: 'lg-t',
            }),
            'температура',
            h('span', {
              class: 'lg-f',
            }),
            'ощущается',
            h('span', {
              class: 'lg-n',
            }),
            'ночь'
          ),
          h(
            'div',
            {
              class: 'actions',
            },
            iconBtn(
              'chevron-left',
              'Назад',
              () =>
                pz.scrollBy({
                  left: -COL * 8,
                  behavior: 'smooth',
                }),
              'sm ghost'
            ),
            iconBtn(
              'chevron-right',
              'Вперёд',
              () =>
                pz.scrollBy({
                  left: COL * 8,
                  behavior: 'smooth',
                }),
              'sm ghost'
            )
          )
        ),
        pz
      );
    }
    function a(N) {
      const daily = N.daily,
        B = Math.min(...daily.map((p1) => p1.min)),
        e = Math.max(...daily.map((p1) => p1.max)),
        b = Math.max(1, e - B),
        wxDaysElement = h('div', {
          class: 'wx-days',
        });
      let O = -1;
      const p0 = () =>
        clear(
          wxDaysElement,
          daily.map((p1, p2) => {
            const p3 = ((p1.min - B) / b) * 100,
              p4 = Math.max(3, ((p1.max - p1.min) / b) * 100),
              p5 =
                p2 === 0 && N.cur.temp != null
                  ? h('span', {
                      class: 'wx-now',
                      style: {
                        left: Math.min(100, Math.max(0, ((N.cur.temp - B) / b) * 100)) + '%',
                      },
                      title: 'Сейчас ' + temp(N.cur.temp),
                    })
                  : null,
              p6 = h(
                'div',
                {
                  class: [
                    'wx-day',
                    p2 === O && 'open',
                    ['сб', 'вс'].includes(weekday(p1.t, N.tz)) && 'we',
                  ],
                  onClick: () => {
                    O = O === p2 ? -1 : p2;
                    p0();
                  },
                },
                h(
                  'div',
                  {
                    class: 'wx-dn',
                  },
                  h('b', dayName(p1.t, N.tz)),
                  h(
                    'span',
                    {
                      class: 'tiny muted',
                    },
                    dayMonth(p1.t, N.tz)
                  )
                ),
                wxIcon(p1.code, true, 34),
                h(
                  'div',
                  {
                    class: ['wx-dp tiny', (p1.pop ?? 0) >= 30 && 'wet'],
                  },
                  (p1.pop ?? 0) >= 10 ? [icon('droplet', 11), p1.pop + '%'] : ''
                ),
                h(
                  'div',
                  {
                    class: 'wx-dmin',
                  },
                  temp(p1.min)
                ),
                h(
                  'div',
                  {
                    class: 'wx-range',
                  },
                  h('i', {
                    style: {
                      left: p3 + '%',
                      width: p4 + '%',
                      background:
                        'linear-gradient(90deg, ' + tColor(p1.min) + ', ' + tColor(p1.max) + ')',
                    },
                  }),
                  p5
                ),
                h(
                  'div',
                  {
                    class: 'wx-dmax',
                  },
                  temp(p1.max)
                ),
                h(
                  'div',
                  {
                    class: 'wx-dw tiny muted',
                  },
                  windArrow(p1.dir, 12),
                  wind(p1.wind)
                )
              );
            if (p2 !== O) return p6;
            const p7 = (p8, p9) =>
              h(
                'div',
                h(
                  'div',
                  {
                    class: 'tiny muted',
                  },
                  p8
                ),
                h('b', p9)
              );
            return [
              p6,
              h(
                'div',
                {
                  class: 'wx-dmore',
                },
                h(
                  'div',
                  {
                    class: 'wx-dmore-d',
                  },
                  longDate(p1.t, N.tz) + ' — ' + wxText(p1.code).toLowerCase()
                ),
                h(
                  'div',
                  {
                    class: 'wx-kv',
                  },
                  p7('Ощущается', temp(p1.fmin) + ' … ' + temp(p1.fmax)),
                  p7(
                    'Осадки',
                    ru(p1.precip ?? 0) + ' мм' + (p1.phours ? ' · ' + Math.round(p1.phours) + ' ч' : '')
                  ),
                  p7('Вероятность', (p1.pop ?? 0) + '%'),
                  p7('Ветер', wind(p1.wind) + ' ' + windDir(p1.dir)),
                  p7('Порывы', wind(p1.gust)),
                  p7('УФ-индекс', p1.uv != null ? ru(p1.uv) + ' · ' + uvLevel(p1.uv).text : '—'),
                  p7('Восход', p1.sunrise ? hm(p1.sunrise, N.tz) : '—'),
                  p7('Закат', p1.sunset ? hm(p1.sunset, N.tz) : '—'),
                  p7('Световой день', p1.daylight ? dur(p1.daylight) : '—')
                ),
                d(N, p1)
              ),
            ];
          })
        );
      p0();
      return h(
        'div',
        {
          class: 'card wx-daily',
        },
        h(
          'div',
          {
            class: 'card-head',
          },
          icon('calendar-days'),
          h('h3', daily.length + ' дней'),
          h(
            'span',
            {
              class: 'tiny muted',
            },
            'нажмите на день — подробности'
          )
        ),
        wxDaysElement
      );
    }
    function d(N, k) {
      const B = N.hourly.filter((p0) => sameDay(p0.t, k.t, N.tz));
      if (B.length < 3) return null;
      const e = B.map((p0) => toTemp(p0.temp)),
        b = Math.min(...e),
        T = Math.max(...e),
        O = sparkline(
          e.map((p0) => (T === b ? 50 : ((p0 - b) / (T - b)) * 80 + 10)),
          {
            max: 100,
            height: 46,
            color: '#f59e0b',
            raw: B.map((p0) => p0.temp),
            times: B.map((p0) => p0.t),
            label: 'Температура',
            fmt: (p0) => temp(p0),
          }
        );
      O.__chart.when = (p0, p1) => ({
        main: hm(p0, N.tz),
        sub: wxText(B[p1].code).toLowerCase(),
      });
      O.__chart.series[0].delta = false;
      return h(
        'div',
        {
          class: 'wx-dh',
        },
        h(
          'div',
          {
            class: 'tiny muted',
          },
          'По часам: ' + hm(B[0].t, N.tz) + ' — ' + hm(B.at(-1).t, N.tz)
        ),
        O
      );
    }
    function C(N) {
      const k = N.daily[0],
        B = N.daily[1];
      if (!k?.sunrise) return null;
      const e = Date.now(),
        b = !k.daylight || k.daylight >= 86000,
        [T, O] = [k.sunrise, k.sunset],
        p0 = Math.min(1, Math.max(0, (e - T) / (O - T))),
        p1 = e >= T && e <= O,
        p2 = 100,
        p3 = 120,
        p4 = 112,
        p5 = Math.PI * (1 - p0),
        p6 = p3 + p2 * Math.cos(p5),
        p7 = p4 - p2 * Math.sin(p5),
        p8 = 0,
        p9 = svgEl(
          '<svg class="wx-sunarc" viewBox="0 0 240 124" width="100%">\n        <line x1="6" y1="' +
            p4 +
            '" x2="234" y2="' +
            p4 +
            '" class="wx-hz"/>\n        <path d="M' +
            (p3 - p2) +
            ' ' +
            p4 +
            'A' +
            p2 +
            ' ' +
            p2 +
            ' 0 0 1 ' +
            (p3 + p2) +
            ' ' +
            p4 +
            '" class="wx-arc"/>\n        ' +
            (p1
              ? '<path d="M' +
                (p3 - p2) +
                ' ' +
                p4 +
                'A' +
                p2 +
                ' ' +
                p2 +
                ' 0 ' +
                p8 +
                ' 1 ' +
                p6.toFixed(1) +
                ' ' +
                p7.toFixed(1) +
                '" class="wx-arc-done"/><circle cx="' +
                p6.toFixed(1) +
                '" cy="' +
                p7.toFixed(1) +
                '" r="9" fill="#fbbf24" class="wx-sundot"/>'
              : '<circle cx="' +
                (e < T ? p3 - p2 : p3 + p2) +
                '" cy="' +
                p4 +
                '" r="6" fill="#94a3b8"/>') +
            '\n      </svg>'
        ),
        pp = p1
          ? 'до заката ' + dur((O - e) / 1000)
          : e < T
            ? 'до восхода ' + dur((T - e) / 1000)
            : B?.sunrise
              ? 'восход завтра в ' + hm(B.sunrise, N.tz)
              : '',
        pE = B?.daylight && k.daylight ? Math.round((B.daylight - k.daylight) / 60) : null;
      return h(
        'div',
        {
          class: 'card wx-sun',
        },
        h(
          'div',
          {
            class: 'card-head',
          },
          icon('sunrise'),
          h('h3', 'Солнце'),
          h(
            'span',
            {
              class: 'tiny muted',
            },
            pp
          )
        ),
        b
          ? h(
              'div',
              {
                class: 'muted small',
              },
              k.daylight ? 'Полярный день — солнце не заходит' : 'Полярная ночь — солнце не восходит'
            )
          : p9,
        h(
          'div',
          {
            class: 'wx-sunrow',
          },
          h(
            'div',
            h(
              'div',
              {
                class: 'tiny muted',
              },
              'Восход'
            ),
            h('b', hm(T, N.tz))
          ),
          h(
            'div',
            {
              style: {
                textAlign: 'center',
              },
            },
            h(
              'div',
              {
                class: 'tiny muted',
              },
              'Световой день'
            ),
            h('b', dur(k.daylight)),
            pE
              ? h(
                  'div',
                  {
                    class: 'tiny muted',
                  },
                  'завтра ' + (pE > 0 ? '+' : '−') + Math.abs(pE) + ' мин'
                )
              : null
          ),
          h(
            'div',
            {
              style: {
                textAlign: 'right',
              },
            },
            h(
              'div',
              {
                class: 'tiny muted',
              },
              'Закат'
            ),
            h('b', hm(O, N.tz))
          )
        )
      );
    }
    function L(N) {
      const air = N.air,
        cardHeadElement = h(
          'div',
          {
            class: 'card-head',
          },
          icon('leaf'),
          h('h3', 'Качество воздуха')
        );
      if (!air || air.european_aqi == null)
        return h(
          'div',
          {
            class: 'card wx-air',
          },
          cardHeadElement,
          h(
            'div',
            {
              class: 'muted small',
            },
            'Для этого места нет данных'
          )
        );
      const e = aqiLevel(air.european_aqi),
        wxAqiscaleElement = h(
          'div',
          {
            class: 'wx-aqiscale',
          },
          AQI_LEVELS.map(([, p1, p2]) =>
            h('i', {
              style: {
                background: p2,
              },
              title: p1,
            })
          ),
          h('span', {
            class: 'wx-aqimark',
            style: {
              left: Math.min(100, (air.european_aqi / 120) * 100) + '%',
            },
          })
        ),
        T = (p1, p2, p3, p4) =>
          h(
            'div',
            {
              class: 'wx-pol',
              title: p4 ? 'Рекомендация ВОЗ (сутки): ' + p4 + ' мкг/м³' : '',
            },
            h(
              'div',
              {
                class: 'tiny muted',
              },
              p2
            ),
            h(
              'b',
              {
                style:
                  p4 && p3 > p4
                    ? {
                        color: '#f97316',
                      }
                    : null,
              },
              p3 == null ? '—' : ru(p3, p3 < 10 ? 1 : 0)
            ),
            h(
              'span',
              {
                class: 'tiny muted',
              },
              ' мкг/м³'
            )
          ),
        O = N.airHourly.filter((p1) => p1.eu != null);
      let p0 = null;
      if (O.length > 3) {
        const p1 = Math.max(60, ...O.map((p2) => p2.eu));
        p0 = sparkline(
          O.map((p2) => p2.eu),
          {
            max: p1,
            height: 40,
            color: e.color,
            raw: O.map((p2) => p2.eu),
            times: O.map((p2) => p2.t),
            label: 'Индекс (EAQI)',
            fmt: (p2) => Math.round(p2) + ' · ' + aqiLevel(p2).text,
            series: [
              {
                label: 'PM2.5',
                raw: O.map((p2) => p2.pm25),
                plot: false,
                fmt: (p2) => ru(p2) + ' мкг/м³',
              },
            ],
          }
        );
        p0.__chart.when = (p2) => ({
          main: hm(p2, N.tz),
          sub: dayName(p2, N.tz) + ', ' + dayMonth(p2, N.tz),
        });
        p0.__chart.series.forEach((p2) => (p2.delta = false));
      }
      return h(
        'div',
        {
          class: 'card wx-air',
        },
        cardHeadElement,
        h(
          'div',
          {
            class: 'wx-aqi',
          },
          h(
            'div',
            {
              class: 'wx-aqi-v',
              style: {
                color: e.color,
              },
            },
            Math.round(air.european_aqi)
          ),
          h(
            'div',
            h(
              'b',
              {
                style: {
                  color: e.color,
                },
              },
              e.text[0].toUpperCase() + e.text.slice(1)
            ),
            h(
              'div',
              {
                class: 'tiny muted',
              },
              'Европейский индекс · US AQI ' + (air.us_aqi ?? '—')
            )
          )
        ),
        wxAqiscaleElement,
        h(
          'div',
          {
            class: 'wx-pols',
          },
          T('pm2_5', 'PM2.5', air.pm2_5, 15),
          T('pm10', 'PM10', air.pm10, 45),
          T('no2', 'NO₂', air.nitrogen_dioxide, 25),
          T('o3', 'O₃', air.ozone, 100),
          T('so2', 'SO₂', air.sulphur_dioxide, 40),
          T('co', 'CO', air.carbon_monoxide, 4000)
        ),
        p0
          ? h(
              'div',
              {
                class: 'wx-airchart',
              },
              h(
                'div',
                {
                  class: 'tiny muted',
                },
                'Прогноз на 48 часов'
              ),
              p0
            )
          : null
      );
    }
    async function w() {
      let N = W;
      N === 'tmp' && J && (q(J), (N = J?.id || W));
      await window.omni.invoke('widget:open', 'weather', {
        place: N === 'tmp' ? 'current' : N,
      });
      toast('Виджет погоды на рабочем столе', 'Город меняется правой кнопкой по виджету', 'success');
    }
    function R(N) {
      const k = units(),
        B = (b) => (b ? 'check' : null);
      ctxMenu(N, [
        {
          label: 'Ветер: м/с',
          icon: B(k.wind === 'ms'),
          onClick: () =>
            settings.patch({
              weather: {
                wind: 'ms',
              },
            }),
        },
        {
          label: 'Ветер: км/ч',
          icon: B(k.wind === 'kmh'),
          onClick: () =>
            settings.patch({
              weather: {
                wind: 'kmh',
              },
            }),
        },
        {
          label: 'Ветер: mph',
          icon: B(k.wind === 'mph'),
          onClick: () =>
            settings.patch({
              weather: {
                wind: 'mph',
              },
            }),
        },
        '-',
        {
          label: 'Давление: мм рт. ст.',
          icon: B(k.pressure === 'mmhg'),
          onClick: () =>
            settings.patch({
              weather: {
                pressure: 'mmhg',
              },
            }),
        },
        {
          label: 'Давление: гПа',
          icon: B(k.pressure === 'hpa'),
          onClick: () =>
            settings.patch({
              weather: {
                pressure: 'hpa',
              },
            }),
        },
      ]);
    }
    clear(
      root,
      pageHead('cloud-sun', 'Погода', null, [
        wxStatusElement,
        x,
        btn('', {
          icon: 'sliders-horizontal',
          cls: 'icon',
          title: 'Единицы ветра и давления',
          onClick: R,
        }),
        btn('Обновить', {
          icon: 'refresh-cw',
          onClick: () => {
            S.clear();
            Z(true).then(c);
          },
        }),
        btn('Виджет', {
          icon: 'app-window',
          title: 'Виджет погоды на рабочий стол',
          onClick: () => w(),
        }),
      ]),
      wxPlacesElement,
      wxBodyElement
    );
    I();
    settings.onChange((N) => {
      const k = N.weather || {};
      x.set(k.unit === 'f' ? 'f' : 'c');
      JSON.stringify(k.places || []) !== JSON.stringify(D) && (D = [...(k.places || [])]);
      Y();
      I();
    });
    this.select = (N) => {
      const k = placeId(N.lat, N.lon);
      if (D.some((B) => B.id === k)) return u(k);
      if (N.id === 'auto' || N.auto) return u('auto');
      J = {
        ...N,
        id: k,
      };
      S.delete('tmp');
      u('tmp');
    };
    this.setVisible = (N) => {
      j = N;
    };
    locate()
      .then((N) => {
        z = N;
        P = null;
        I();
        if (W === 'auto' && !n) Z();
        c();
      })
      .catch((error) => {
        P = error.message;
        I();
        c();
        if (W === 'auto') Z();
      });
    if (W !== 'auto') Z();
    setInterval(() => {
      j && !document.hidden && Z();
    }, 10 * 60000);
    setInterval(() => {
      if (j && n)
        wxBodyElement
          .querySelector('.wx-hero-place .dim span')
          ?.replaceChildren(hm(Date.now(), n.tz) + ' · ' + longDate(Date.now(), n.tz));
    }, 30000);
  },
  show(params) {
    this.setVisible?.(true);
    if (params?.place) this.select?.(params.place);
  },
  hide() {
    this.setVisible?.(false);
  },
};
