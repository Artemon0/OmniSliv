import { api, settings } from './api.js';
import { applyLook } from './theme.js';
const native = window.OmniNative || null,
  KEY = 'm-look',
  DEF = {
    mode: 'pc',
    accent: null,
    bg: 'pc',
  };
export const ACCENTS = [
  '#7c5cff',
  '#3b82f6',
  '#06b6d4',
  '#10b981',
  '#84cc16',
  '#f59e0b',
  '#f97316',
  '#ef4444',
  '#ec4899',
  '#a855f7',
];
export const MODES = [
  ['pc', 'Как на ПК'],
  ['dark', 'Тёмная'],
  ['light', 'Светлая'],
  ['auto', 'Как в телефоне'],
];
export const BGS = [
  ['pc', 'Как на ПК'],
  ['aurora', 'Сияние'],
  ['gradient', 'Градиент'],
  ['plain', 'Без фона'],
];
export function prefs() {
  let l = '';
  try {
    l = native?.pref?.(KEY) || localStorage.getItem(KEY) || '';
  } catch {}
  try {
    return {
      ...DEF,
      ...JSON.parse(l || '{}'),
    };
  } catch {
    return {
      ...DEF,
    };
  }
}
export function setPrefs(l) {
  const json = JSON.stringify({
    ...prefs(),
    ...l,
  });
  try {
    native?.setPref?.(KEY, json);
  } catch {}
  try {
    localStorage.setItem(KEY, json);
  } catch {}
  apply();
}
function hueShift(D, W = 40) {
  const J = /^#?([0-9a-f]{6})$/i.exec(D || '');
  if (!J) return '#3b82f6';
  const z = parseInt(J[1], 16);
  let P = (z >> 16) / 255,
    S = ((z >> 8) & 255) / 255,
    j = (z & 255) / 255;
  const x = Math.max(P, S, j),
    X = Math.min(P, S, j),
    F = (x + X) / 2;
  let U = 0,
    i = 0;
  if (x !== X) {
    const y = x - X;
    i = F > 0.5 ? y / (2 - x - X) : y / (x + X);
    U = x === P ? (S - j) / y + (S < j ? 6 : 0) : x === S ? (j - P) / y + 2 : (P - S) / y + 4;
    U /= 6;
  }
  U = (U + W / 360) % 1;
  const M = (H, c, Q) => {
      Q = (Q + 1) % 1;
      return Q < 1 / 6
        ? H + (c - H) * 6 * Q
        : Q < 1 / 2
          ? c
          : Q < 2 / 3
            ? H + (c - H) * (2 / 3 - Q) * 6
            : H;
    },
    I = F < 0.5 ? F * (1 + i) : F + i - F * i,
    u = 2 * F - I;
  [P, S, j] = [M(u, I, U + 1 / 3), M(u, I, U), M(u, I, U - 1 / 3)];
  return (
    '#' +
    [P, S, j]
      .map((H) =>
        Math.round(H * 255)
          .toString(16)
          .padStart(2, '0')
      )
      .join('')
  );
}
const sysDark = () => matchMedia('(prefers-color-scheme: dark)').matches;
export function effective(l = settings.get() || {}) {
  const D = prefs(),
    W = l.theme === 'system' ? (sysDark() ? 'dark' : 'light') : l.theme || 'dark',
    J = D.mode === 'pc' ? W : D.mode === 'auto' ? (sysDark() ? 'dark' : 'light') : D.mode,
    z = {
      ...(l.look || {}),
    },
    P = D.accent || l.accent || '#7c5cff';
  D.accent && ((z.accent2 = hueShift(D.accent)), (z.accentText = null));
  if (!z.accent2) z.accent2 = hueShift(P);
  J !== W && ((z.colors = {}), (z.colorsLight = {}));
  z.glass = 0;
  z.blur = 0;
  z.material = 'none';
  return {
    s: {
      ...l,
      theme: J,
      accent: P,
      look: z,
    },
    p: D,
    accent: P,
    accent2: z.accent2,
    theme: J,
  };
}
let bgEl = null,
  bgKey = '';
export function apply() {
  const l = effective();
  applyLook(l.s);
  const documentElement = document.documentElement;
  documentElement.style.setProperty('--accent-2', l.accent2);
  documentElement.dataset.mbg = drawBg(l);
  requestAnimationFrame(() => {
    const W = getComputedStyle(documentElement),
      J = (z) => toHex(z.trim());
    try {
      native?.setLook?.(
        J(W.getPropertyValue('--bg')) || '#0e1016',
        l.theme === 'light',
        J(l.accent) || '#7c5cff',
        J(l.accent2) || '#3b82f6'
      );
    } catch {}
  });
}
function toHex(l) {
  if (/^#[0-9a-f]{6}$/i.test(l)) return l.toLowerCase();
  if (/^#[0-9a-f]{3}$/i.test(l))
    return (
      '#' +
      l
        .slice(1)
        .split('')
        .map((W) => W + W)
        .join('')
        .toLowerCase()
    );
  const D = /rgba?\((\d+)[ ,]+(\d+)[ ,]+(\d+)/i.exec(l);
  return D
    ? '#' +
        D.slice(1, 4)
          .map((W) => (+W).toString(16).padStart(2, '0'))
          .join('')
    : '';
}
function drawBg({ s: l, p: D, accent: accent, accent2: accent2 }) {
  !bgEl &&
    ((bgEl = document.createElement('div')), (bgEl.className = 'm-bg'), document.body.prepend(bgEl));
  const z = l.look?.bg || {};
  let P = D.bg,
    n = [accent, accent2],
    S = '';
  if (P === 'pc') {
    const g = z.type || 'none';
    if (g === 'gradient' && z.gradient) ((P = 'gradient'), (n = [z.gradient[0], z.gradient[1]]));
    else {
      if (g === 'live') ((P = 'aurora'), (n = [z.colors?.[0] || accent, z.colors?.[1] || accent2]));
      else {
        if (g === 'color') ((P = 'gradient'), (n = [z.color || accent, accent2]));
        else {
          if ((g === 'image' || g === 'video') && z.src && !/^(https?|data|blob):/i.test(z.src))
            ((P = 'image'),
              (S = api.url(
                '/fs/thumb?' +
                  new URLSearchParams({
                    path: z.src,
                    size: 768,
                  })
              )));
          else {
            if (g === 'image' && /^https?:/i.test(z.src || '')) ((P = 'image'), (S = z.src));
            else P = 'aurora';
          }
        }
      }
    }
  }
  const json = JSON.stringify([P, n, S]);
  if (json === bgKey) return P;
  bgKey = json;
  bgEl.style.setProperty('--b1', n[0]);
  bgEl.style.setProperty('--b2', n[1]);
  if (P === 'aurora')
    bgEl.replaceChildren(
      ...[1, 2, 3].map((m) =>
        Object.assign(document.createElement('i'), {
          className: 'b' + m,
        })
      )
    );
  else {
    if (P === 'image') {
      const m = document.createElement('div');
      m.className = 'm-bg-img';
      m.style.backgroundImage = 'url("' + S + '")';
      bgEl.replaceChildren(m);
    } else bgEl.replaceChildren();
  }
  return P;
}
export function initMobileLook() {
  apply();
  settings.onChange(() => apply());
  matchMedia('(prefers-color-scheme: dark)').addEventListener('change', () => apply());
}
