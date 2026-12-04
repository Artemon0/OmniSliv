import { h, clear } from './ui.js';
import { timeIn, diffLabel, zoneCity, LOCAL_TZ } from './geo.js';
export const CLOCK_DEFAULTS = {
  style: 'digital',
  zones: [],
  layout: 'row',
  seconds: true,
  h12: false,
  date: true,
  weekday: true,
  label: true,
  diff: false,
  numerals: true,
};
export const LOOK_DEFAULTS = {
  font: 'system',
  scale: 1,
  color: '#f2f4fa',
  accent: '#7c5cff',
  bg: '#12141b',
  bgOpacity: 0.82,
  radius: 16,
  border: true,
  shadow: true,
};
const FONTS = {
    system: "'Segoe UI Variable Display', 'Segoe UI', system-ui, sans-serif",
    mono: "'Cascadia Code', 'JetBrains Mono', Consolas, monospace",
    thin: "'Segoe UI Variable Display Light', 'Segoe UI Light', 'Segoe UI', sans-serif",
    rounded: "'Nunito', 'Segoe UI Variable Display', 'Segoe UI', sans-serif",
    serif: "Georgia, 'Times New Roman', serif",
  },
  hex2rgb = (o) => {
    const l = parseInt(String(o).replace('#', '').padEnd(6, '0').slice(0, 6), 16);
    return ((l >> 16) & 255) + ', ' + ((l >> 8) & 255) + ', ' + (l & 255);
  };
export function applyLook(element, D = {}) {
  const W = {
    ...LOOK_DEFAULTS,
    ...D,
  };
  element.style.setProperty('--w-font', FONTS[W.font] || FONTS.system);
  element.style.setProperty('--w-scale', W.scale);
  element.style.setProperty('--w-color', W.color);
  element.style.setProperty('--w-accent', W.accent);
  element.style.setProperty('--w-bg', 'rgba(' + hex2rgb(W.bg) + ', ' + W.bgOpacity + ')');
  element.style.setProperty('--w-radius', W.radius + 'px');
  element.classList.toggle('w-border', !!W.border);
  element.classList.toggle('w-shadow', !!W.shadow);
  element.classList.toggle('w-glass', W.bgOpacity < 0.98);
  element.classList.toggle('w-clear', W.bgOpacity < 0.2);
}
function analogFace(o) {
  const l = 'http://www.w3.org/2000/svg',
    D = document.createElementNS(l, 'svg');
  D.setAttribute('viewBox', '-50 -50 100 100');
  D.setAttribute('class', 'cf-analog');
  let W = '<circle r="48" class="cf-rim"/>';
  for (let J = 0; J < 60; J++) {
    const z = (J * 6 * Math.PI) / 180,
      P = J % 5 === 0,
      n = P ? 40 : 43.5;
    W +=
      '<line x1="' +
      (Math.sin(z) * n).toFixed(2) +
      '" y1="' +
      (-Math.cos(z) * n).toFixed(2) +
      '" x2="' +
      (Math.sin(z) * 46).toFixed(2) +
      '" y2="' +
      (-Math.cos(z) * 46).toFixed(2) +
      '" class="' +
      (P ? 'cf-tick-l' : 'cf-tick') +
      '"/>';
  }
  if (o)
    for (let S = 1; S <= 12; S++) {
      const j = (S * 30 * Math.PI) / 180;
      W +=
        '<text x="' +
        (Math.sin(j) * 32).toFixed(2) +
        '" y="' +
        (-Math.cos(j) * 32 + 3.6).toFixed(2) +
        '" class="cf-num">' +
        S +
        '</text>';
    }
  W +=
    '<line class="cf-h" x1="0" y1="5" x2="0" y2="-24"/><line class="cf-m" x1="0" y1="7" x2="0" y2="-36"/><line class="cf-s" x1="0" y1="9" x2="0" y2="-40"/><circle r="2.4" class="cf-pin"/>';
  D.innerHTML = W;
  return D;
}
function partsIn(o, l) {
  const D = Object.fromEntries(
    new Intl.DateTimeFormat('en-US', {
      timeZone: o,
      hourCycle: 'h23',
      hour: 'numeric',
      minute: 'numeric',
      second: 'numeric',
    })
      .formatToParts(l)
      .map((W) => [W.type, +W.value])
  );
  return {
    h: D.hour % 24,
    m: D.minute,
    s: D.second,
  };
}
export function clockFace(l, D = {}) {
  let W = {
      ...CLOCK_DEFAULTS,
      ...D,
    },
    J = [];
  function z() {
    const n = W.zones?.length
      ? W.zones
      : [
          {
            tz: LOCAL_TZ,
            label: '',
          },
        ];
    clear(l);
    l.className = 'cf cf-' + W.style + ' cf-' + W.layout + (n.length > 1 ? ' cf-multi' : '');
    J = n.map((S) => {
      const cfTimeElement = h('div', {
          class: 'cf-time',
        }),
        cfDateElement = h('div', {
          class: 'cf-date',
        }),
        cfLabelElement = h('div', {
          class: 'cf-label',
        }),
        X = W.style === 'analog' ? analogFace(W.numerals) : null;
      l.append(
        h(
          'div',
          {
            class: 'cf-cell',
          },
          W.label ? cfLabelElement : null,
          X,
          X ? null : cfTimeElement,
          W.date || W.weekday || W.diff ? cfDateElement : null
        )
      );
      return {
        z: S,
        time: cfTimeElement,
        date: cfDateElement,
        label: cfLabelElement,
        face: X,
      };
    });
    P();
  }
  function P() {
    const date = new Date();
    for (const S of J) {
      const j = S.z.tz || LOCAL_TZ;
      if (W.label) S.label.textContent = S.z.label || (j === LOCAL_TZ ? 'Местное время' : zoneCity(j));
      if (S.face) {
        const { h: x, m: X, s: F } = partsIn(j, date),
          U = date.getMilliseconds(),
          f = (M, I) =>
            S.face.querySelector(M).setAttribute('transform', 'rotate(' + I.toFixed(2) + ')');
        f('.cf-h', (x % 12) * 30 + X * 0.5);
        f('.cf-m', X * 6 + F * 0.1);
        const cfSElement = S.face.querySelector('.cf-s');
        cfSElement.style.display = W.seconds ? '' : 'none';
        if (W.seconds) f('.cf-s', (F + U / 1000) * 6);
      } else {
        let M = timeIn(j, date, {
          seconds: W.seconds && W.style !== 'minimal',
          h12: W.h12,
        });
        if (W.style === 'bold') M = M.replace(/\s?[AP]M$/i, '');
        S.time.textContent = M;
      }
      const g = [];
      if (W.weekday || W.date) {
        const I = new Intl.DateTimeFormat('ru-RU', {
          timeZone: j,
          ...(W.weekday
            ? {
                weekday: W.style === 'bold' ? 'long' : 'short',
              }
            : {}),
          ...(W.date
            ? {
                day: 'numeric',
                month: 'long',
              }
            : {}),
        }).format(date);
        g.push(I);
      }
      if (W.diff && j !== LOCAL_TZ) g.push(diffLabel(j, date));
      S.date.textContent = g.join(' · ');
    }
  }
  z();
  return {
    set(n) {
      W = {
        ...CLOCK_DEFAULTS,
        ...n,
      };
      z();
    },
    tick: P,
    get analog() {
      return W.style === 'analog';
    },
  };
}
