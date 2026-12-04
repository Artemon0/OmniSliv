import { api, settings } from './api.js';
import { h, icon } from './ui.js';
export const GROUPS = {
  clipboard: ['.cb-text', '.cb-img', '.cb-files', '.cb-full', '.cb-full-img'],
  secrets: [
    '.pw-item .mono',
    '[data-module="mail"] .mail-box b',
    '[data-module="mail"] .mail-item b',
    '[data-module="mail"] .mail-item .badge.mono',
    '.mail-reader h2',
    '.mail-reader .banner b',
    '.mail-frame',
    '[data-module="network"] td.mono',
  ],
  ai: ['.ai-content', '.ai-list .item .ellipsis', '.ai-input', '.pal-answer'],
  messenger: [
    '.im-text',
    '.im-last',
    '.im-quote',
    '.im-img',
    '.im-input',
    '.im-code',
    '.im-safety',
    '.im-from',
  ],
  notes: [
    '.nt-item b',
    '.nt-snippet',
    '.nt-title',
    '.nt-body',
    '.nt-preview',
    '.note-ta',
    '[data-module="dashboard"] .dash-link .ellipsis',
  ],
  paths: [
    '.ex-crumbs',
    '[data-module="explorer"] .ex-list .muted.small.ellipsis',
    '.kv .mono',
    '[data-module="projects"] .mono.ellipsis',
    '[data-module="settings"] .kv > div:last-child',
    '[data-module="cloud"] .small.muted',
    '[data-module="share"] .qr-box',
    '[data-module="share"] .share-url .mono',
    '[data-module="phonecam"] .qr-box',
    '[data-module="phonecam"] .share-url .mono',
    '[data-module="phonecam"] .pc-fp',
    '[data-module="remote"] .qr-box',
    '[data-module="remote"] .share-url .mono',
  ],
  emails: ['[data-module="mail"] .mail-box b', '[data-module="accounts"] .mono'],
};
export const GROUP_TITLES = {
  clipboard: 'Буфер обмена и его история',
  secrets: 'Пароли, коды и временная почта',
  ai: 'Чаты с ИИ',
  messenger: 'Переписка в мессенджере',
  notes: 'Заметки и стикеры',
  paths: 'Пути к файлам, IP-адреса и имя пользователя',
  emails: 'Адреса электронной почты',
};
const KEY_FIELDS = ['ключ', 'key', 'token', 'токен', 'gb1:', 'AIza', 'Код администратора'].map(
    (o) => ':is(input, textarea)[placeholder*="' + o + '" i]:not([type="password"])'
  ),
  ALWAYS = {
    keys: KEY_FIELDS,
  },
  RX = {
    emails: [/(?<![\w.+-])[\w.+-]+@[\w-]+(?:\.[\w-]+)*\.[A-Za-zа-яА-Я]{2,}(?![\w-])/],
    keys: [
      /AIza[0-9A-Za-z_-]{30,}/,
      /\bAQ\.[\w-]{20,}/,
      /\bsk-(?:ant-|proj-)?[\w-]{20,}/,
      /\bgh[pousr]_[A-Za-z0-9]{30,}/,
      /\bxox[abprs]-[\w-]{10,}/,
      /\bya29\.[\w-]{20,}/,
      /\beyJ[\w-]{8,}\.[\w-]{8,}\./,
      /\bgb1:[\w+\/=-]{10,}/,
      /\b(?:vless|vmess|trojan|ss|hysteria2|hy2|tuic):\/\/\S+/i,
      /(?<![\w+=-])(?=[\w+=-]*[a-z])(?=[\w+=-]*[A-Z])(?=[\w+=-]*\d)[\w+=-]{40,}/,
      /(?<![\w-])[\w-]{3,8}…[\w-]{3,8}(?![\w-])/,
    ],
    paths: [
      /(?<![A-Za-z])[A-Za-z]:[\\\/]/,
      /\\\\[\w.$-]+\\/,
      /file:\/\/\//i,
      /%(?:USERPROFILE|APPDATA|LOCALAPPDATA|TEMP|HOMEPATH)%/i,
      /(?<![\d.])(?:(?:25[0-5]|2[0-4]\d|1\d\d|[1-9]?\d)\.){3}(?:25[0-5]|2[0-4]\d|1\d\d|[1-9]?\d)(?![\d.])/,
      /(?<![\w:])(?:[0-9a-f]{1,4}:){7}[0-9a-f]{1,4}(?![\w:])|(?<![\w:])(?:[0-9a-f]{1,4}:){1,6}:(?:[0-9a-f]{1,4}(?::[0-9a-f]{1,4})*)?(?![\w:])/i,
      /(?<![\w:-])(?:[0-9a-f]{2}[:-]){5}[0-9a-f]{2}(?![\w:-])/i,
    ],
  };
let state = {
    active: false,
    signals: [],
  },
  cfg = {},
  badge = null,
  showBadge = true;
const tag = (o) => '[data-sensitive~="' + o + '"], [data-sx-auto~="' + o + '"]',
  selectorFor = (o) => [...GROUPS[o], tag(o)].join(', '),
  alwaysSelector = () =>
    Object.entries(ALWAYS)
      .map(([o, l]) => [...l, tag(o)].join(', '))
      .join(', '),
  enabledGroups = () => Object.keys(GROUPS).filter((o) => cfg.hide?.[o] !== false),
  activeSelector = () =>
    [alwaysSelector(), ...(state.active ? enabledGroups().map(selectorFor) : [])].join(', ');
export function looksSecret(o) {
  const l = String(o || '');
  return (
    /(?<![\d.,:\/-])\d{4,8}(?![\d.,:\/-])/.test(l) ||
    /(?<![A-Za-z0-9])(?=[A-Z0-9]*\d)(?=[A-Z0-9]*[A-Z])[A-Z0-9]{5,10}(?![A-Za-z0-9])/.test(l) ||
    /[\w.+-]+@[\w-]+\.[\w.]+/.test(l) ||
    /(?<![A-Za-z])[A-Za-z]:[\\/]|\\\\[\w.-]+\\/.test(l) ||
    /(код|code|парол|password|token|токен|ключ подтв)/i.test(l) ||
    RX.paths.some((D) => D.test(l)) ||
    RX.keys.some((D) => D.test(l))
  );
}
function buildStyle() {
  const o = cfg.reveal === 'hover',
    l = (W, J) => {
      const z = W + ' :is(' + J + '):not(.sx-open)' + (o ? ':not(:hover)' : '');
      return (
        z +
        ' { filter: blur(7px) saturate(.6); cursor: ' +
        (o ? 'default' : 'pointer') +
        '; user-select: none; }\n' +
        z +
        ' * { pointer-events: none; }'
      );
    },
    D = [
      ...Object.keys(GROUPS).map((W) => l('html.streamer.sx-' + W, selectorFor(W))),
      l('html', alwaysSelector()),
    ].join('\n');
  return (
    D +
    '\n:is(' +
    Object.keys(GROUPS).map(selectorFor).join(', ') +
    ', ' +
    alwaysSelector() +
    ') { transition: filter .15s ease; }\n.sx-badge { display: inline-flex; align-items: center; gap: 6px; -webkit-app-region: no-drag; }\n.sx-badge[hidden], .sx-corner[hidden] { display: none !important; }\n.sx-badge.on { background: color-mix(in srgb, #ef4444 18%, transparent); border-color: color-mix(in srgb, #ef4444 45%, transparent); color: #ef4444; }\n.sx-badge .sx-dot { width: 7px; height: 7px; border-radius: 50%; background: #ef4444; box-shadow: 0 0 0 0 #ef444488; animation: sx-pulse 1.8s infinite; }\n.sx-corner { position: fixed; z-index: 99999; bottom: 6px; left: 6px; display: flex; align-items: center; gap: 4px; padding: 2px 6px;\n  border-radius: 999px; font: 600 10px/16px system-ui, sans-serif; color: #fff; background: #ef4444d9; pointer-events: none; }\n.sx-corner svg { width: 11px; height: 11px; }\n.sx-corner.compact { padding: 2px; }\n.sx-corner.compact span { display: none; }\n@keyframes sx-pulse { 70% { box-shadow: 0 0 0 6px #ef444400; } 100% { box-shadow: 0 0 0 0 #ef444400; } }'
  );
}
function apply() {
  const documentElement = document.documentElement;
  documentElement.classList.toggle('streamer', !!state.active);
  for (const D of Object.keys(GROUPS))
    documentElement.classList.toggle('sx-' + D, cfg.hide?.[D] !== false);
  let sxStyleElement = document.getElementById('sx-style');
  if (!sxStyleElement)
    document.head.append(
      (sxStyleElement = h('style', {
        id: 'sx-style',
      }))
    );
  sxStyleElement.textContent = buildStyle();
  applyTitles();
  renderBadge();
}
function describe() {
  const o = (state.signals || []).map((l) => '' + l.app + (l.detail ? ' (' + l.detail + ')' : ''));
  if (o.length) return 'Идёт трансляция: ' + o.join(', ') + '. Личные данные размыты.';
  return state.active ? 'Включён вручную. Личные данные размыты.' : '';
}
function renderBadge() {
  const titlebarElement = document.querySelector('.titlebar');
  if (titlebarElement) {
    if (!badge) {
      badge = h('button', {
        class: 'btn sm sx-badge on',
        type: 'button',
        dataset: {
          sxSkip: '',
        },
        onClick: () =>
          api
            .post('/streamer', {
              on: false,
            })
            .catch(() => {}),
      });
      const statusElement = titlebarElement.querySelector('#title-status, .status');
      statusElement ? titlebarElement.insertBefore(badge, statusElement) : titlebarElement.append(badge);
    }
    badge.replaceChildren(
      h('span', {
        class: 'sx-dot',
      }),
      icon('eye-off', 14),
      'Режим стримера'
    );
    badge.title = describe() + '\nНажмите, чтобы выключить до конца трансляции.';
  } else
    (!badge &&
      ((badge = h('div', {
        class: 'sx-corner',
        dataset: {
          sxSkip: '',
        },
      })),
      document.body.append(badge)),
      badge.classList.toggle('compact', document.body.classList.contains('bare')),
      badge.replaceChildren(icon('eye-off', 11), h('span', 'стример')));
  badge.hidden = !state.active || !showBadge || cfg.indicator === false;
}
let userRx = null;
const SKIP = new Set(['SCRIPT', 'STYLE', 'HTML', 'BODY', 'HEAD', 'svg', 'path', 'OPTION']);
function groupsOf(o) {
  if (!o) return [];
  const l = o.length > 4000 ? o.slice(0, 4000) : o,
    D = Object.keys(RX).filter((W) => RX[W].some((J) => J.test(l)));
  if (userRx && !D.includes('paths') && userRx.test(l)) D.push('paths');
  return D;
}
function ownText(o) {
  if (o.tagName === 'SELECT') return [...o.options].map((D) => D.text).join('\n');
  if (o.tagName === 'INPUT' || o.tagName === 'TEXTAREA') return o.type === 'password' ? '' : o.value;
  let l = '';
  for (const D of o.childNodes) if (D.nodeType === 3) l += D.nodeValue;
  return l;
}
function evaluate(o) {
  if (!(o instanceof Element) || SKIP.has(o.tagName) || o.closest('[data-sx-skip], #sx-style')) return;
  const l = groupsOf(ownText(o)),
    D = l.join(' ');
  if (D) o.setAttribute('data-sx-auto', D);
  else {
    if (o.hasAttribute('data-sx-auto')) o.removeAttribute('data-sx-auto');
  }
  const W = o.getAttribute('title');
  if (W && !o.hasAttribute('data-sx-title')) {
    const J = groupsOf(W);
    J.length && (o.setAttribute('data-sx-title', W), o.setAttribute('data-sx-title-g', J.join(' ')));
  }
}
function evaluateTree(o) {
  if (o.nodeType === 3) return evaluate(o.parentElement);
  if (!(o instanceof Element)) return;
  if (o.tagName === 'OPTION') return evaluate(o.closest('select'));
  evaluate(o);
  for (const l of o.querySelectorAll('*')) evaluate(l);
}
function applyTitles(o = document) {
  for (const l of o.querySelectorAll('[data-sx-title]')) {
    const D = l.getAttribute('data-sx-title-g').split(' '),
      W = D.some((J) => ALWAYS[J] || (state.active && cfg.hide?.[J] !== false));
    if (W) l.removeAttribute('title');
    else l.setAttribute('title', l.getAttribute('data-sx-title'));
  }
}
function startScanner() {
  const o = new Set();
  let l = false;
  const D = () => {
      l = false;
      const J = [...o];
      o.clear();
      for (const z of J) if (z.isConnected) evaluateTree(z);
      applyTitles();
    },
    W = (J) => {
      o.add(J);
      !l && ((l = true), setTimeout(D, 30));
    };
  new MutationObserver((J) => {
    for (const event of J) {
      if (event.type === 'characterData') W(event.target);
      else {
        if (event.target.tagName === 'SELECT') W(event.target);
        for (const P of event.addedNodes) W(P);
      }
    }
  }).observe(document.body, {
    childList: true,
    subtree: true,
    characterData: true,
  });
  for (const J of ['input', 'change'])
    document.addEventListener(J, (event) => evaluate(event.target), true);
  setInterval(() => {
    for (const z of document.querySelectorAll('input, textarea, select')) evaluate(z);
  }, 2000);
  evaluateTree(document.body);
}
const EDITABLE = 'input, textarea, [contenteditable="true"], [contenteditable=""]';
function hiddenTarget(o) {
  const l = activeSelector();
  let element = o.target instanceof Element ? o.target.closest(l) : null;
  if (!element && o.target instanceof Element)
    for (const W of o.target.querySelectorAll('iframe')) {
      const J = W.getBoundingClientRect();
      if (
        W.matches(l) &&
        o.clientX >= J.left &&
        o.clientX <= J.right &&
        o.clientY >= J.top &&
        o.clientY <= J.bottom
      )
        element = W;
    }
  return element && !element.classList.contains('sx-open') ? element : null;
}
function reveal(element) {
  element.classList.add('sx-open');
  let timeout = setTimeout(D, 20000);
  function D() {
    clearTimeout(timeout);
    if (element.matches(':focus, :focus-within') && document.hasFocus()) {
      element.addEventListener(
        'focusout',
        () => {
          timeout = setTimeout(D, 300);
        },
        {
          once: true,
        }
      );
      return;
    }
    element.classList.remove('sx-open');
    element.removeEventListener('mouseleave', W);
    element.removeEventListener('mouseenter', J);
  }
  const W = () => {
      clearTimeout(timeout);
      timeout = setTimeout(D, 900);
    },
    J = () => {
      clearTimeout(timeout);
      timeout = setTimeout(D, 20000);
    };
  element.addEventListener('mouseleave', W);
  element.addEventListener('mouseenter', J);
}
function onPointer(event) {
  const l = hiddenTarget(event);
  if (!l) return;
  if (l.matches(EDITABLE)) {
    if (event.type === 'mousedown') reveal(l);
    return;
  }
  if (cfg.reveal === 'hover') return;
  event.preventDefault();
  event.stopPropagation();
  event.stopImmediatePropagation();
  if (event.type === 'click') reveal(l);
}
function watchToasts() {
  const toastsElement = document.getElementById('toasts');
  if (!toastsElement) return;
  new MutationObserver((l) => {
    for (const D of l)
      for (const element of D.addedNodes) {
        if (!(element instanceof Element) || !element.classList.contains('toast')) continue;
        for (const J of element.querySelectorAll('b, .tb'))
          if (looksSecret(J.textContent)) J.dataset.sensitive = 'secrets';
      }
  }).observe(toastsElement, {
    childList: true,
  });
}
export async function initStreamer({ badge: o = true } = {}) {
  showBadge = o;
  if (!settings.get().streamer) await settings.load().catch(() => {});
  cfg = settings.get().streamer || {};
  settings.onChange((D) => {
    cfg = D.streamer || {};
    apply();
  });
  api.on('streamer.changed', (D) => {
    state = D || {
      active: false,
    };
    apply();
  });
  const l = () =>
    api
      .get('/streamer')
      .then((D) => {
        state = D;
        apply();
      })
      .catch(() => {});
  api.on('$connected', l);
  for (const D of ['click', 'mousedown', 'dblclick', 'contextmenu'])
    document.addEventListener(D, onPointer, true);
  watchToasts();
  apply();
  try {
    const W = (await window.omni.invoke('app:info'))?.userData?.match(/[\\/]Users[\\/]([^\\/]+)/i)?.[1];
    if (W && W.length >= 3)
      userRx = new RegExp(
        '(?<![\\p{L}\\d_])' + W.replace(/[.*+?^${}()|[\]\\]/g, '\\$&') + '(?![\\p{L}\\d_])',
        'u'
      );
  } catch {}
  startScanner();
  await l();
}
export const streamerState = () => state;
