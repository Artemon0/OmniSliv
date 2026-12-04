import { settings } from './api.js';
import { start as o, CANVAS_KINDS } from './live-canvas.js';
export const TOKENS = [
  ['bg', '--bg', 'Фон окна'],
  ['bg2', '--bg-2', 'Фон меню и заголовка'],
  ['panel', '--panel', 'Карточки'],
  ['panel2', '--panel-2', 'Кнопки и поля второго плана'],
  ['hover', '--hover', 'Наведение'],
  ['border', '--border', 'Рамки'],
  ['border2', '--border-2', 'Рамки элементов'],
  ['text', '--text', 'Текст'],
  ['text2', '--text-2', 'Текст второго плана'],
  ['text3', '--text-3', 'Подписи'],
  ['input', '--input', 'Поля ввода'],
  ['scroll', '--scroll', 'Полосы прокрутки'],
];
export const FONTS = [
  ['', 'Segoe UI Variable (по умолчанию)'],
  ["'Segoe UI', sans-serif", 'Segoe UI'],
  ["Inter, 'Segoe UI', sans-serif", 'Inter'],
  ["'JetBrains Mono', 'Cascadia Code', monospace", 'JetBrains Mono'],
  ["'Cascadia Code', Consolas, monospace", 'Cascadia Code'],
  ["Bahnschrift, 'Segoe UI', sans-serif", 'Bahnschrift'],
  ["'Trebuchet MS', sans-serif", 'Trebuchet MS'],
  ['Verdana, sans-serif', 'Verdana'],
  ['Georgia, serif', 'Georgia'],
  ["'Comic Sans MS', cursive", 'Comic Sans MS'],
];
const DARK = {
    bg: '#0e1016',
    bg2: '#12141b',
    panel: '#171a22',
    panel2: '#1d212b',
    hover: '#242936',
    border: '#272c38',
    border2: '#323849',
    text: '#e6e8ef',
    text2: '#a3a9b8',
    text3: '#6f7686',
    input: '#11131a',
    scroll: '#2c3241',
  },
  LIGHT = {
    bg: '#f4f5f9',
    bg2: '#ffffff',
    panel: '#ffffff',
    panel2: '#f6f7fb',
    hover: '#eceef5',
    border: '#e2e5ee',
    border2: '#d3d7e3',
    text: '#1b1e27',
    text2: '#565d6e',
    text3: '#8b92a3',
    input: '#ffffff',
    scroll: '#cdd2de',
  };
export const BASE = {
  dark: DARK,
  light: LIGHT,
};
export const PRESETS = [
  {
    id: 'default',
    name: 'OmniDesk',
    mode: 'dark',
    accent: '#7c5cff',
    accent2: '#3b82f6',
    colors: {},
    radius: 10,
    glass: 0,
    blur: 0,
    material: 'none',
    shadow: 'soft',
  },
  {
    id: 'light',
    name: 'Светлая',
    mode: 'light',
    accent: '#3b82f6',
    accent2: '#7c5cff',
    colors: {},
    radius: 10,
    glass: 0,
    blur: 0,
    material: 'none',
    shadow: 'soft',
  },
  {
    id: 'midnight',
    name: 'Полночь',
    mode: 'dark',
    accent: '#5b8cff',
    accent2: '#22d3ee',
    colors: {
      bg: '#070b16',
      bg2: '#0a1020',
      panel: '#0f1729',
      panel2: '#142038',
      hover: '#1b2a48',
      border: '#18233d',
      border2: '#223156',
      text: '#e3ebff',
      text2: '#9fb0d6',
      text3: '#62739b',
      input: '#0a1222',
      scroll: '#22314f',
    },
    radius: 12,
    glass: 0,
    blur: 0,
    material: 'none',
    shadow: 'soft',
  },
  {
    id: 'graphite',
    name: 'Графит',
    mode: 'dark',
    accent: '#e5e7eb',
    accent2: '#9ca3af',
    colors: {
      bg: '#111111',
      bg2: '#161616',
      panel: '#1c1c1c',
      panel2: '#232323',
      hover: '#2b2b2b',
      border: '#2a2a2a',
      border2: '#363636',
      text: '#ededed',
      text2: '#a8a8a8',
      text3: '#6e6e6e',
      input: '#141414',
      scroll: '#333',
    },
    accentText: '#111111',
    radius: 6,
    glass: 0,
    blur: 0,
    material: 'none',
    shadow: 'none',
  },
  {
    id: 'north',
    name: 'Северная',
    mode: 'dark',
    accent: '#88c0d0',
    accent2: '#81a1c1',
    colors: {
      bg: '#2e3440',
      bg2: '#2b313c',
      panel: '#3b4252',
      panel2: '#434c5e',
      hover: '#4c566a',
      border: '#3f4757',
      border2: '#4c566a',
      text: '#eceff4',
      text2: '#d8dee9',
      text3: '#9aa3b5',
      input: '#2e3440',
      scroll: '#4c566a',
    },
    accentText: '#2e3440',
    radius: 8,
    glass: 0,
    blur: 0,
    material: 'none',
    shadow: 'soft',
  },
  {
    id: 'forest',
    name: 'Лес',
    mode: 'dark',
    accent: '#4ade80',
    accent2: '#a3e635',
    colors: {
      bg: '#0b120e',
      bg2: '#0e1712',
      panel: '#132019',
      panel2: '#192a20',
      hover: '#21372a',
      border: '#1d2e24',
      border2: '#28402f',
      text: '#e2f3e8',
      text2: '#a3c4ae',
      text3: '#668a72',
      input: '#0c1510',
      scroll: '#28402f',
    },
    accentText: '#08240f',
    radius: 14,
    glass: 0,
    blur: 0,
    material: 'none',
    shadow: 'soft',
  },
  {
    id: 'sunset',
    name: 'Закат',
    mode: 'dark',
    accent: '#fb7185',
    accent2: '#f59e0b',
    colors: {
      bg: '#170d12',
      bg2: '#1c1016',
      panel: '#24141c',
      panel2: '#2d1923',
      hover: '#3a202d',
      border: '#33202a',
      border2: '#462a38',
      text: '#fbe7ee',
      text2: '#d6a9b9',
      text3: '#9a6f80',
      input: '#1a0f14',
      scroll: '#462a38',
    },
    radius: 16,
    glass: 0,
    blur: 0,
    material: 'none',
    shadow: 'strong',
  },
  {
    id: 'neon',
    name: 'Неон',
    mode: 'dark',
    accent: '#f0abfc',
    accent2: '#22d3ee',
    colors: {
      bg: '#09040f',
      bg2: '#0d0716',
      panel: '#140b22',
      panel2: '#1c1030',
      hover: '#28173f',
      border: '#2a1745',
      border2: '#3d2163',
      text: '#f5e9ff',
      text2: '#c7a6e6',
      text3: '#8a6aab',
      input: '#0c0615',
      scroll: '#3d2163',
    },
    accentText: '#1a0526',
    radius: 4,
    glass: 0,
    blur: 0,
    material: 'none',
    shadow: 'glow',
    bg: {
      type: 'gradient',
      gradient: ['#1a0533', '#03111f', 160],
      dim: 0,
    },
  },
  {
    id: 'sakura',
    name: 'Сакура',
    mode: 'light',
    accent: '#ec4899',
    accent2: '#a855f7',
    colors: {
      bg: '#fdf2f6',
      bg2: '#fff7fa',
      panel: '#ffffff',
      panel2: '#fdf0f5',
      hover: '#fbe3ec',
      border: '#f6d7e3',
      border2: '#efc3d4',
      text: '#3b1d2b',
      text2: '#7d5266',
      text3: '#b08597',
      input: '#ffffff',
      scroll: '#efc3d4',
    },
    radius: 18,
    glass: 0,
    blur: 0,
    material: 'none',
    shadow: 'soft',
  },
  {
    id: 'coffee',
    name: 'Кофе',
    mode: 'dark',
    accent: '#d4a373',
    accent2: '#e9c46a',
    colors: {
      bg: '#14100c',
      bg2: '#18130f',
      panel: '#201913',
      panel2: '#2a2119',
      hover: '#352a20',
      border: '#2e251c',
      border2: '#3e3226',
      text: '#f3e9de',
      text2: '#c7b29c',
      text3: '#8b7864',
      input: '#17120e',
      scroll: '#3e3226',
    },
    accentText: '#1f1307',
    radius: 10,
    glass: 0,
    blur: 0,
    material: 'none',
    shadow: 'soft',
  },
  {
    id: 'glass',
    name: 'Стекло (Mica)',
    mode: 'dark',
    accent: '#60a5fa',
    accent2: '#a78bfa',
    colors: {},
    radius: 12,
    glass: 0.55,
    blur: 18,
    material: 'mica',
    shadow: 'soft',
  },
  {
    id: 'acrylic',
    name: 'Акрил',
    mode: 'system',
    accent: '#38bdf8',
    accent2: '#818cf8',
    colors: {},
    radius: 12,
    glass: 0.65,
    blur: 24,
    material: 'acrylic',
    shadow: 'soft',
  },
];
const SHADOWS = {
  none: 'none',
  soft: null,
  strong: '0 14px 44px rgba(0, 0, 0, 0.45)',
  glow: '0 0 0 1px color-mix(in srgb, var(--accent) 35%, transparent), 0 8px 30px color-mix(in srgb, var(--accent) 22%, transparent)',
};
export const modeOf = (l) =>
  l.theme === 'system'
    ? matchMedia('(prefers-color-scheme: dark)').matches
      ? 'dark'
      : 'light'
    : l.theme || 'dark';
const SET_VARS = new Set();
function setVar(l, D, W) {
  W === undefined || W === null || W === ''
    ? (l.style.removeProperty(D), SET_VARS.delete(D))
    : (l.style.setProperty(D, String(W)), SET_VARS.add(D));
}
let kind = 'main',
  bgEl = null,
  sessionScale = null,
  baseScaleSeen = null;
export const SCALE_STEPS = [0.7, 0.75, 0.8, 0.9, 1, 1.1, 1.2, 1.3, 1.4, 1.5];
const clampScale = (l) => Math.max(0.7, Math.min(1.5, Number(l) || 1));
export const defaultScale = () => clampScale(settings.get()?.look?.scale);
export const currentScale = () => sessionScale ?? defaultScale();
export function setSessionScale(l) {
  sessionScale = l == null ? null : clampScale(l);
  if (sessionScale === defaultScale()) sessionScale = null;
  applyLook(settings.get());
}
let bgKey = '',
  bgStop = null,
  bgWatch = 0;
export function applyLook(l = settings.get()) {
  const documentElement = document.documentElement,
    W = l.look || {},
    J = modeOf(l);
  documentElement.dataset.theme = J;
  setVar(documentElement, '--accent', l.accent || null);
  setVar(documentElement, '--accent-2', W.accent2 || null);
  setVar(documentElement, '--accent-text', W.accentText || null);
  const z = (J === 'light' ? W.colorsLight : W.colors) || {};
  for (const [U, f] of TOKENS) setVar(documentElement, f, z[U] || null);
  const P = Number(W.radius);
  setVar(
    documentElement,
    '--radius',
    Number.isFinite(P) && W.radius !== null && W.radius !== undefined ? P + 'px' : null
  );
  setVar(
    documentElement,
    '--radius-lg',
    Number.isFinite(P) && W.radius !== null && W.radius !== undefined ? Math.round(P * 1.4) + 'px' : null
  );
  setVar(
    documentElement,
    '--radius-sm',
    Number.isFinite(P) && W.radius !== null && W.radius !== undefined
      ? Math.max(0, Math.round(P * 0.8)) + 'px'
      : null
  );
  setVar(documentElement, '--shadow', SHADOWS[W.shadow] ?? null);
  documentElement.dataset.shadow = W.shadow || 'soft';
  setVar(documentElement, '--font', W.font || null);
  setVar(documentElement, '--mono', W.mono || null);
  setVar(documentElement, '--fs', W.fontSize ? W.fontSize + 'px' : null);
  const n = kind === 'main' && W.material && W.material !== 'none' ? W.material : '',
    S = kind === 'main' ? W.bg?.type || 'none' : 'none',
    j = S !== 'none',
    g = Math.max(j ? 0.45 : 0, Math.min(0.9, Number(W.glass) || 0)),
    m = Math.max(j ? 14 : 0, Number(W.blur) || 0);
  documentElement.toggleAttribute('data-glass', g > 0 || !!n || j);
  setVar(documentElement, '--glass-keep', Math.round((1 - g) * 100) + '%');
  setVar(documentElement, '--glass-blur', m + 'px');
  if (n) documentElement.dataset.material = n;
  else delete documentElement.dataset.material;
  const x = W.anim || {};
  documentElement.dataset.anim = x.enabled === false ? 'off' : 'on';
  const X = Math.max(0.25, Math.min(3, Number(x.speed) || 1));
  setVar(documentElement, '--anim-k', X === 1 ? null : String(1 / X));
  setVar(documentElement, '--t', X === 1 ? null : Math.round(140 / X) + 'ms ease');
  if (kind === 'main') {
    documentElement.dataset.density = W.density || 'normal';
    const i = clampScale(W.scale);
    if (baseScaleSeen !== null && i !== baseScaleSeen) sessionScale = null;
    baseScaleSeen = i;
    const M = sessionScale ?? i;
    setVar(documentElement, '--ui-scale', M === 1 ? null : String(M));
    documentElement.toggleAttribute('data-scaled', M !== 1);
    const I = W.sidebar || {};
    setVar(documentElement, '--sidebar-w', I.width ? I.width + 'px' : null);
    documentElement.toggleAttribute('data-sb-compact', !!I.compact);
    documentElement.toggleAttribute('data-sb-nogroups', I.groups === false);
    applyBackground(W.bg || {});
  }
  const F = W.widget || {};
  setVar(documentElement, '--wg-alpha', F.alpha != null ? Math.round(F.alpha * 100) + '%' : null);
  setVar(documentElement, '--wg-blur', F.blur != null ? F.blur + 'px' : null);
  setVar(documentElement, '--wg-radius', F.radius != null ? F.radius + 'px' : null);
  setVar(documentElement, '--wg-border', F.border === false ? 'transparent' : null);
  setVar(documentElement, '--wg-font', F.font || null);
  setVar(documentElement, '--wg-accent', F.accent || null);
  if (kind === 'widget' && F.accent) setVar(documentElement, '--accent', F.accent);
}
function applyBackground(l) {
  const json = JSON.stringify(l);
  if (json === bgKey) return;
  bgKey = json;
  const documentElement = document.documentElement,
    J = l.type || 'none';
  documentElement.dataset.bg = J;
  if (J === 'none' || ((J === 'image' || J === 'video') && !l.src)) {
    clearInterval(bgWatch);
    bgStop?.();
    bgStop = null;
    bgEl?.remove();
    bgEl = null;
    delete documentElement.dataset.bg;
    return;
  }
  !bgEl && ((bgEl = document.createElement('div')), (bgEl.id = 'omni-bg'), document.body.prepend(bgEl));
  bgStop?.();
  bgStop = null;
  bgEl.replaceChildren();
  const z = (S) =>
      /^(https?|file|data|blob):/i.test(S)
        ? S
        : 'file:///' +
          String(S)
            .replace(/\\/g, '/')
            .replace(/^\/+/, '')
            .split('/')
            .map(encodeURIComponent)
            .join('/')
            .replace(/^([A-Za-z])%3A/, '$1:'),
    element = document.createElement(J === 'video' ? 'video' : 'div');
  element.className = 'omni-bg-media';
  clearInterval(bgWatch);
  if (J === 'video') {
    Object.assign(element, {
      muted: true,
      defaultMuted: true,
      loop: true,
      autoplay: true,
      playsInline: true,
      preload: 'auto',
      src: z(l.src),
    });
    element.setAttribute('loop', '');
    element.setAttribute('muted', '');
    const S = () => {
      try {
        element.currentTime = 0;
      } catch {}
      element.play().catch(() => {});
    };
    element.addEventListener('ended', S);
    let j = -1,
      g = 0;
    bgWatch = setInterval(() => {
      if (!element.isConnected) return clearInterval(bgWatch);
      if (document.hidden) return;
      if (element.ended || element.paused) return S();
      g = element.currentTime === j ? g + 1 : 0;
      j = element.currentTime;
      if (g >= 2) {
        g = 0;
        if (element.duration && element.duration - element.currentTime < 1) S();
        else (element.load(), element.play().catch(() => {}));
      }
    }, 2000);
  } else {
    if (J === 'image') element.style.backgroundImage = 'url("' + z(l.src) + '")';
    else {
      if (J === 'color') element.style.background = l.color || '#101418';
      else {
        if (J === 'live') {
          element.classList.add('omni-live', 'live-' + (l.live || 'aurora'));
          const [m = '#7c5cff', x = '#22d3ee', X = '#0b0f1a'] = l.colors || [];
          element.style.setProperty('--la', m);
          element.style.setProperty('--lb', x);
          element.style.setProperty('--lc', X);
          if (CANVAS_KINDS.includes(l.live)) {
            const F = [m, x, X];
            queueMicrotask(() => {
              if (element.isConnected) bgStop = o(element, l.live, F);
            });
          } else {
            for (let U = 0; U < 3; U++) element.appendChild(document.createElement('i'));
          }
        } else {
          const [f = '#1e1b4b', s = '#0f172a', M = 135] = l.gradient || [];
          element.style.backgroundImage = 'linear-gradient(' + M + 'deg, ' + f + ', ' + s + ')';
        }
      }
    }
  }
  element.style.objectFit = element.style.backgroundSize = l.fit || 'cover';
  if (l.blur) element.style.filter = 'blur(' + l.blur + 'px)';
  if (l.blur) element.style.inset = '-' + l.blur * 2 + 'px';
  const n = document.createElement('div');
  n.className = 'omni-bg-dim';
  n.style.opacity = String(Math.max(0, Math.min(0.95, Number(l.dim ?? 0.35))));
  bgEl.append(element, n);
}
export function initTheme(l = 'main') {
  kind = l;
  if (!document.querySelector('link[data-omni-theme]')) {
    const J = document.createElement('link');
    J.rel = 'stylesheet';
    J.href = new URL('../styles/theme.css', import.meta.url).href;
    J.dataset.omniTheme = '';
    document.head.appendChild(J);
  }
  applyLook(settings.get());
  settings.onChange((z) => applyLook(z));
  const D = kind !== 'widget',
    W = () => {
      const documentElement = document.documentElement;
      documentElement.toggleAttribute('data-hidden', document.hidden);
      if (D) documentElement.classList.toggle('win-blur', !document.hasFocus());
      const omniBgElement = document.querySelector('#omni-bg video'),
        n = document.hidden || (D && !document.hasFocus());
      if (omniBgElement) n ? omniBgElement.pause() : omniBgElement.play().catch(() => {});
    };
  document.addEventListener('visibilitychange', W);
  window.addEventListener('focus', W);
  window.addEventListener('blur', W);
  W();
  matchMedia('(prefers-color-scheme: dark)').addEventListener('change', () => applyLook(settings.get()));
}
const LOOK_KEYS = [
  'colors',
  'colorsLight',
  'accent2',
  'accentText',
  'radius',
  'shadow',
  'font',
  'mono',
  'fontSize',
  'glass',
  'blur',
  'material',
  'density',
  'scale',
  'bg',
  'anim',
  'widget',
];
export function presetPatch(l) {
  const D = Object.fromEntries(TOKENS.map(([J]) => [J, null])),
    W = l.mode === 'light';
  return {
    theme: l.mode || 'dark',
    accent: l.accent,
    look: {
      preset: l.id,
      accent2: l.accent2 || null,
      accentText: l.accentText || null,
      colors: {
        ...D,
        ...(W ? {} : l.colors),
      },
      colorsLight: {
        ...D,
        ...(W ? l.colors : {}),
      },
      radius: l.radius ?? null,
      shadow: l.shadow || 'soft',
      glass: l.glass || 0,
      blur: l.blur || 0,
      material: l.material || 'none',
      ...presetBg(l),
      ...(l.font !== undefined
        ? {
            font: l.font,
          }
        : {}),
    },
  };
}
function presetBg(l) {
  if (l.bg)
    return {
      bg: {
        type: 'none',
        src: '',
        dim: 0.35,
        blur: 0,
        fit: 'cover',
        gradient: null,
        ...l.bg,
        fromPreset: l.id,
      },
    };
  const D = settings.get()?.look?.bg;
  if (D?.fromPreset)
    return {
      bg: {
        type: 'none',
        src: '',
        gradient: null,
        fromPreset: null,
      },
    };
  return {};
}
export function exportTheme(l = settings.get(), D = 'Моя тема') {
  const W = l.look || {},
    J = {
      omnidesk: 'theme',
      v: 1,
      name: D,
      mode: l.theme || 'dark',
      accent: l.accent || '#7c5cff',
    };
  for (const z of LOOK_KEYS) if (W[z] !== undefined && W[z] !== null) J[z] = W[z];
  if (J.bg?.type === 'image' || J.bg?.type === 'video')
    J.bg = {
      ...J.bg,
      src: '',
    };
  return J;
}
export const themeCode = (l) =>
  'OMNI-THEME:' +
  btoa(unescape(encodeURIComponent(JSON.stringify(l))))
    .replace(/\+/g, '-')
    .replace(/\//g, '_')
    .replace(/=+$/, '');
export function parseTheme(l) {
  let D;
  const W = String(l || '').trim();
  try {
    if (/^OMNI-THEME:/i.test(W)) {
      const n = W.slice(11).replace(/-/g, '+').replace(/_/g, '/');
      D = JSON.parse(decodeURIComponent(escape(atob(n + '==='.slice((n.length + 3) % 4)))));
    } else D = JSON.parse(W);
  } catch {
    throw new Error('Это не код и не JSON темы OmniDesk');
  }
  if (!D || typeof D !== 'object' || (D.omnidesk && D.omnidesk !== 'theme'))
    throw new Error('В файле нет темы OmniDesk');
  const J = Object.fromEntries(TOKENS.map(([S]) => [S, null])),
    z = {
      preset: null,
    };
  for (const S of LOOK_KEYS) if (D[S] !== undefined) z[S] = D[S];
  z.colors = {
    ...J,
    ...(D.colors || {}),
  };
  z.colorsLight = {
    ...J,
    ...(D.colorsLight || {}),
  };
  const P = (j) =>
    typeof j === 'string' && /^(#[0-9a-f]{3,8}|rgba?\([^;{}]*\)|hsla?\([^;{}]*\))$/i.test(j.trim())
      ? j.trim()
      : null;
  for (const j of [z.colors, z.colorsLight]) for (const g of Object.keys(j)) j[g] = P(j[g]);
  return {
    name: D.name || 'Тема',
    patch: {
      theme: ['dark', 'light', 'system'].includes(D.mode) ? D.mode : 'dark',
      accent: P(D.accent) || '#7c5cff',
      look: z,
    },
  };
}
export function sidebarLayout(l, D = settings.get().look?.sidebar || {}) {
  const W = l.map((j) => j.id);
  let J = (D.order || []).filter((j) => W.includes(j));
  for (let j = 0; j < W.length; j++) {
    if (J.includes(W[j])) continue;
    const x = W.slice(0, j)
      .reverse()
      .find((X) => J.includes(X));
    J.splice(x ? J.indexOf(x) + 1 : 0, 0, W[j]);
  }
  const z = Object.fromEntries(l.map((X) => [X.id, X])),
    P = new Set(D.hidden || []),
    n = settings.get().phone?.modules === true,
    S = [];
  for (const X of J) {
    const F = z[X];
    if (P.has(X) && X !== 'settings' && X !== 'customize') continue;
    if (F.phone && !n) continue;
    const U = F.group === '$bottom' ? '$bottom' : (D.groups?.[X] ?? F.group);
    let f = S.find((s) => s.group === U);
    if (!f)
      S.push(
        (f = {
          group: U,
          items: [],
        })
      );
    f.items.push({
      ...F,
      title: D.names?.[X] || F.title,
      icon: D.icons?.[X] || F.icon,
      color: D.colors?.[X] || null,
    });
  }
  return S;
}
export function sidebarOrder(l, D = settings.get().look?.sidebar || {}) {
  const W = sidebarLayout(l, {
    ...D,
    hidden: [],
  });
  return W.flatMap((J) => J.items.map((z) => z.id));
}
