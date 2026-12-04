import { api } from './api.js';
import { bindChart } from './chart-hover.js';
export function h(tag, attributes, ...children) {
  const element =
    tag === 'svg' ||
    tag === 'path' ||
    tag === 'polyline' ||
    tag === 'rect' ||
    tag === 'circle' ||
    tag === 'line' ||
    tag === 'g' ||
    tag === 'text'
      ? document.createElementNS('http://www.w3.org/2000/svg', tag)
      : document.createElement(tag);
  attributes &&
    (typeof attributes !== 'object' || attributes instanceof Node || Array.isArray(attributes)) &&
    (children.unshift(attributes), (attributes = null));
  for (const [attribute, value] of Object.entries(attributes || {})) {
    if (value === undefined || value === null || value === false) continue;
    if (attribute === 'class')
      element.setAttribute('class', Array.isArray(value) ? value.filter(Boolean).join(' ') : value);
    else {
      if (attribute === 'style' && typeof value === 'object')
        for (const [styleName, styleValue] of Object.entries(value)) {
          if (styleValue === undefined || styleValue === null) continue;
          if (styleName.startsWith('--')) element.style.setProperty(styleName, styleValue);
          else element.style[styleName] = styleValue;
        }
      else {
        if (attribute === 'html') element.innerHTML = value;
        else {
          if (attribute === 'dataset') Object.assign(element.dataset, value);
          else {
            if (attribute.startsWith('on') && typeof value === 'function')
              element.addEventListener(attribute.slice(2).toLowerCase(), value);
            else {
              if (attribute in element && !(element instanceof SVGElement) && attribute !== 'list')
                element[attribute] = value;
              else element.setAttribute(attribute, value === true ? '' : value);
            }
          }
        }
      }
    }
  }
  append(element, children);
  return element;
}
function append(element, children) {
  for (const child of children.flat(Infinity)) {
    if (child === null || child === undefined || child === false) continue;
    element.appendChild(child instanceof Node ? child : document.createTextNode(String(child)));
  }
}
let justChanged = null;
globalThis.document?.addEventListener(
  'change',
  (o) => {
    if (o.target?.tagName !== 'SELECT') return;
    justChanged = o.target;
    setTimeout(() => {
      if (justChanged === o.target) justChanged = null;
    }, 1500);
  },
  true
);
export function clear(element, ...children) {
  const activeSelect = document.activeElement;
  if (
    activeSelect?.tagName === 'SELECT' &&
    activeSelect !== justChanged &&
    element !== activeSelect &&
    element.contains(activeSelect)
  ) {
    element.__pendingChildren = children;
    if (!element.__waitSelect) {
      element.__waitSelect = true;
      let resumed = false;
      const resume = () => {
          if (resumed) return;
          resumed = true;
          clearTimeout(timeout);
          clearInterval(polling);
          activeSelect.removeEventListener('blur', resume);
          element.__waitSelect = false;
          const pendingChildren = element.__pendingChildren;
          element.__pendingChildren = null;
          pendingChildren &&
            (element.replaceChildren(),
            append(element, pendingChildren),
            window.lucide?.createIcons?.());
        },
        timeout = setTimeout(resume, 20000),
        polling = setInterval(() => {
          if (document.activeElement !== activeSelect || !activeSelect.isConnected) resume();
        }, 500);
      activeSelect.addEventListener('blur', resume);
      activeSelect.addEventListener('change', () => setTimeout(resume, 0), {
        once: true,
      });
    }
    return element;
  }
  element.__pendingChildren = null;
  element.replaceChildren();
  append(element, children);
  return element;
}
const pascal = (o) => o.replace(/(^|-)(\w)/g, (l, D, W) => W.toUpperCase());
export function icon(name, size) {
  const lucide = window.lucide,
    definition = lucide?.icons?.[pascal(name)] || lucide?.icons?.Circle;
  let element;
  if (definition && lucide.createElement) element = lucide.createElement(definition);
  else
    element = h('svg', {
      viewBox: '0 0 24 24',
    });
  element.setAttribute('class', 'ic');
  size && (element.setAttribute('width', size), element.setAttribute('height', size));
  return element;
}
export function btn(label, options = {}) {
  const { icon: iconName, cls = '', onClick: onClick, title: title, disabled: disabled } = options;
  return h(
    'button',
    {
      class: 'btn ' + cls,
      onClick: onClick,
      title: title,
      disabled: disabled,
      type: 'button',
    },
    iconName ? icon(iconName) : null,
    label ? h('span', label) : null
  );
}
const CODE_KEYS = {
  BracketLeft: '[',
  BracketRight: ']',
  Minus: '-',
  Equal: '=',
  Space: ' ',
  Slash: '/',
  Backslash: '\\',
};
export function keyOf(o) {
  const l = o.code || '';
  if (l.startsWith('Key')) return l.slice(3).toLowerCase();
  if (l.startsWith('Digit')) return l.slice(5);
  if (l.startsWith('Numpad') && /\d$/.test(l)) return l.slice(-1);
  return CODE_KEYS[l] ?? (o.key || '').toLowerCase();
}
export const iconBtn = (o, l, D, W = 'ghost') =>
  h(
    'button',
    {
      class: 'btn icon ' + W,
      title: l,
      onClick: D,
      type: 'button',
    },
    icon(o)
  );
export function input(o = {}) {
  const {
      value = '',
      placeholder = '',
      type = 'text',
      cls = '',
      onInput: onInput,
      onEnter: onEnter,
      onChange: onChange,
      ...J
    } = o,
    z = h('input', {
      class: 'input ' + cls,
      type: type,
      value: value,
      placeholder: placeholder,
      ...J,
    });
  if (onInput) z.addEventListener('input', () => onInput(z.value, z));
  if (onChange) z.addEventListener('change', () => onChange(z.value, z));
  if (onEnter)
    z.addEventListener('keydown', (event) => {
      event.key === 'Enter' &&
        !event.isComposing &&
        (event.preventDefault(), onEnter(z.value, z, event));
    });
  return z;
}
export function searchSelect(
  items,
  value,
  onChange,
  { placeholder = 'Поиск…', cls = '', width: width } = {}
) {
  let J = items,
    z = value;
  const P = (X) => J.find((F) => String(F[0]) === String(X))?.[1] ?? String(X ?? ''),
    n = h(
      'span',
      {
        class: 'ellipsis grow',
      },
      P(z)
    ),
    S = h(
      'button',
      {
        class: 'select ss-btn ' + cls,
        type: 'button',
        style: width
          ? {
              width: width,
            }
          : null,
      },
      n,
      icon('chevron-down', 14)
    );
  let j = null;
  const g = () => {
      j?.remove();
      j = null;
      document.removeEventListener('mousedown', m, true);
    },
    m = (X) => {
      if (j && !j.contains(X.target) && !S.contains(X.target)) g();
    },
    x = (X) => {
      z = X;
      n.textContent = P(X);
      g();
      onChange?.(X);
    };
  S.addEventListener('click', () => {
    if (j) return g();
    const X = h('input', {
        class: 'input',
        placeholder: placeholder,
      }),
      ssListElement = h('div', {
        class: 'ss-list',
      });
    let U = [],
      f = 0;
    const i = () => {
      const u = X.value.trim().toLowerCase();
      U = J.filter(
        (y) =>
          !u ||
          String(y[0]).toLowerCase().includes(u) ||
          String(y[1]).toLowerCase().includes(u) ||
          String(y[2] || '')
            .toLowerCase()
            .includes(u)
      ).slice(0, 300);
      U.sort(
        (left, right) => (String(right[0]).toLowerCase() === u) - (String(left[0]).toLowerCase() === u)
      );
      f = Math.max(
        0,
        U.findIndex((y) => String(y[0]) === String(z))
      );
      if (u) f = 0;
      clear(
        ssListElement,
        U.length
          ? U.map((y, H) =>
              h(
                'div',
                {
                  class: ['ss-item', H === f && 'active', String(y[0]) === String(z) && 'cur'],
                  onMousedown: (event) => {
                    event.preventDefault();
                    x(y[0]);
                  },
                },
                y[1]
              )
            )
          : h(
              'div',
              {
                class: 'ss-empty',
              },
              'Ничего не найдено'
            )
      );
      ssListElement.children[f]?.scrollIntoView({
        block: 'nearest',
      });
    };
    X.addEventListener('input', i);
    X.addEventListener('keydown', (event) => {
      if (event.key === 'ArrowDown' || event.key === 'ArrowUp')
        (event.preventDefault(),
          (f = Math.max(0, Math.min(U.length - 1, f + (event.key === 'ArrowDown' ? 1 : -1)))),
          [...ssListElement.children].forEach((element, H) =>
            element.classList.toggle('active', H === f)
          ),
          ssListElement.children[f]?.scrollIntoView({
            block: 'nearest',
          }));
      else {
        if (event.key === 'Enter') {
          event.preventDefault();
          if (U[f]) x(U[f][0]);
        } else
          event.key === 'Escape' && (event.preventDefault(), event.stopPropagation(), g(), S.focus());
      }
    });
    j = h(
      'div',
      {
        class: 'ss-pop',
      },
      X,
      ssListElement
    );
    document.body.appendChild(j);
    const s = S.getBoundingClientRect(),
      M = Math.max(s.width, 280);
    j.style.width = M + 'px';
    j.style.left = Math.min(s.left, innerWidth - M - 8) + 'px';
    const I = innerHeight - s.bottom > 320;
    j.style.top = I ? s.bottom + 4 + 'px' : '';
    j.style.bottom = I ? '' : innerHeight - s.top + 4 + 'px';
    i();
    setTimeout(() => X.focus(), 0);
    document.addEventListener('mousedown', m, true);
  });
  S.set = (X) => {
    z = X;
    n.textContent = P(X);
  };
  S.setOptions = (X) => {
    J = X;
    n.textContent = P(z);
  };
  S.get = () => z;
  return S;
}
export function select(o, l, D, W = '') {
  const J = h(
    'select',
    {
      class: 'select ' + W,
    },
    o.map((z) => {
      const [P, n] = Array.isArray(z) ? z : typeof z === 'object' ? [z.value, z.label] : [z, z];
      return h(
        'option',
        {
          value: P,
          selected: String(P) === String(l),
        },
        n
      );
    })
  );
  if (D) J.addEventListener('change', () => D(J.value, J));
  return J;
}
export function toggle(o, l) {
  const D = h('input', {
    type: 'checkbox',
    checked: o,
  });
  D.addEventListener('change', () => l?.(D.checked));
  const W = h(
    'label',
    {
      class: 'switch',
    },
    D,
    h('span')
  );
  W.input = D;
  return W;
}
export function kv(...o) {
  const l = [];
  for (let D = 0; D < o.length; D += 2) {
    const W = o[D + 1];
    if (W === undefined || W === null || (typeof W === 'string' && !W.trim())) continue;
    l.push(h('div', o[D]), W instanceof Node ? h('div', W) : h('div', String(W)));
  }
  return h(
    'div',
    {
      class: 'kv',
    },
    l
  );
}
export const field = (label, control, hint) =>
  h(
    'div',
    {
      class: 'field',
    },
    h('label', label),
    control,
    hint
      ? h(
          'div',
          {
            class: 'hint',
          },
          hint
        )
      : null
  );
export function pageHead(iconName, title, subtitle, actions = []) {
  return h(
    'div',
    {
      class: 'page-head',
    },
    h('h1', icon(iconName), title),
    h(
      'div',
      {
        class: 'actions',
      },
      actions
    ),
    subtitle
      ? h(
          'div',
          {
            class: 'sub',
          },
          subtitle
        )
      : null
  );
}
export function empty(o, l, D, W) {
  return h(
    'div',
    {
      class: 'empty',
    },
    icon(o),
    h('b', l),
    D ? h('div', D) : null,
    W || null
  );
}
export function tabs(o, l, D) {
  const W = h('div', {
      class: 'tabs',
    }),
    J = (z) =>
      clear(
        W,
        o.map(([P, n, S]) =>
          h(
            'div',
            {
              class: ['tab', P === z && 'active'],
              onClick: () => {
                J(P);
                D(P);
              },
            },
            S ? icon(S) : null,
            n
          )
        )
      );
  J(l);
  W.set = J;
  return W;
}
export function seg(o, l, D) {
  const W = h('div', {
      class: 'seg',
    }),
    J = (z) =>
      clear(
        W,
        o.map(([P, n]) =>
          h(
            'button',
            {
              class: P === z ? 'active' : '',
              onClick: () => {
                J(P);
                D(P);
              },
            },
            n
          )
        )
      );
  J(l);
  W.set = J;
  return W;
}
const TOAST_ICONS = {
  success: 'check-circle-2',
  error: 'x-circle',
  warning: 'alert-triangle',
  info: 'info',
};
export function toast(title, message = '', kind = 'info', action, timeout = 4500) {
  const toastsElement = document.getElementById('toasts');
  if (!toastsElement) return;
  const P = Date.now();
  if (toast._last && toast._last.k === kind + ':' + title + ':' + message && P - toast._last.t < 800)
    return;
  toast._last = {
    k: kind + ':' + title + ':' + message,
    t: P,
  };
  const n = h(
    'div',
    {
      class: 'toast ' + kind,
    },
    icon(TOAST_ICONS[kind] || 'info'),
    h(
      'div',
      {
        class: 'grow',
      },
      h('b', title),
      message
        ? h(
            'div',
            {
              class: 'tb',
            },
            message
          )
        : null
    )
  );
  n.addEventListener('click', () => {
    action?.();
    n.remove();
  });
  toastsElement.appendChild(n);
  while (toastsElement.children.length > 3) toastsElement.firstChild.remove();
  setTimeout(() => n.remove(), timeout);
}
export const toastError = (o) => toast('Ошибка', o?.message || String(o), 'error', null, 7000);
export async function guard(o, l) {
  try {
    const D = await o();
    if (l) toast(l, '', 'success');
    return D;
  } catch (error) {
    toastError(error);
    return undefined;
  }
}
const modalStack = [],
  TEXT_INPUT = /^(text|search|number|email|url|tel|password)$/;
export function modal({
  title: title,
  body: body,
  actions = [],
  wide = false,
  onClose: onClose,
  icon: iconName,
  key: key,
}) {
  const z = key ?? title;
  if (z) {
    for (const I of modalStack.filter((u) => u.key === z)) I.close();
  }
  const modalBackElement = h('div', {
      class: 'modal-back',
    }),
    n = performance.now();
  let S = false;
  const j = () => {
      if (S) return;
      S = true;
      modalBackElement.remove();
      document.removeEventListener('keydown', s);
      const u = modalStack.indexOf(M);
      if (u >= 0) modalStack.splice(u, 1);
      onClose?.();
    },
    g = actions.map((u) => {
      const q = btn(u.label, {
        cls: u.primary ? 'primary' : u.danger ? 'danger solid' : '',
        icon: u.icon,
      });
      q.addEventListener('click', async () => {
        if (q.disabled || S) return;
        if (u.onClick) {
          q.disabled = true;
          try {
            const y = await u.onClick();
            if (y === false) return;
          } catch (error) {
            toastError(error);
            return;
          } finally {
            q.disabled = false;
          }
        }
        j();
      });
      return q;
    });
  let x = actions.findIndex((u) => u.default);
  if (x < 0) x = actions.findLastIndex((u) => u.primary);
  if (x < 0) x = actions.findLastIndex((u) => u.danger);
  const X = g[x] || null,
    mBodyElement = h(
      'div',
      {
        class: 'm-body',
      },
      body
    ),
    U = null,
    mFootElement = h(
      'div',
      {
        class: 'm-foot',
      },
      U,
      g
    ),
    i = h(
      'div',
      {
        class: ['modal', wide && 'wide'],
      },
      h(
        'div',
        {
          class: 'm-head',
        },
        iconName ? icon(iconName) : null,
        title
      ),
      mBodyElement,
      actions.length ? mFootElement : null
    );
  modalBackElement.appendChild(i);
  modalBackElement.addEventListener('mousedown', (event) => {
    if (event.target === modalBackElement) j();
  });
  const s = (event) => {
      if (modalStack.at(-1) !== M || event.isComposing) return;
      if (event.timeStamp && event.timeStamp <= n) return;
      if (event.key === 'Escape') {
        if (event.defaultPrevented) return;
        event.preventDefault();
        j();
        return;
      }
      if (event.key !== 'Enter' || event.altKey || event.shiftKey) return;
      const q = event.target instanceof Element ? event.target : null,
        y = !q || q === document.body || i.contains(q);
      if (!y) return;
      if (event.repeat) {
        event.preventDefault();
        return;
      }
      if (!X || X.disabled) return;
      const H = event.ctrlKey || event.metaKey;
      if (!H) {
        if (event.defaultPrevented || q?.closest?.('[data-own-enter]')) return;
        if (
          q?.tagName === 'BUTTON' ||
          q?.tagName === 'A' ||
          q?.tagName === 'SELECT' ||
          q?.tagName === 'TEXTAREA' ||
          q?.isContentEditable
        )
          return;
        if (q?.tagName === 'INPUT' && !TEXT_INPUT.test(q.type || 'text')) return;
      }
      event.preventDefault();
      X.click();
    },
    M = {
      close: j,
      el: i,
      key: z,
    };
  modalStack.push(M);
  document.addEventListener('keydown', s);
  document.body.appendChild(modalBackElement);
  setTimeout(() => {
    if (S || i.contains(document.activeElement)) return;
    const u = i.querySelector('input:not([type=hidden]):not([disabled]), textarea, select');
    (u || X)?.focus();
  }, 30);
  return M;
}
export function confirmDialog(message, { title = 'Подтверждение', ok = 'OK', danger = false } = {}) {
  return new Promise((l) => {
    let D = false;
    modal({
      title: title,
      body: h(
        'div',
        {
          class: 'dim',
          style: {
            whiteSpace: 'pre-line',
          },
        },
        message
      ),
      actions: [
        {
          label: 'Отмена',
        },
        {
          label: ok,
          primary: !danger,
          danger: danger,
          onClick: () => {
            D = true;
          },
        },
      ],
      onClose: () => l(D),
    });
  });
}
export function promptDialog(o, l = '', D = '', { multiline = false } = {}) {
  return new Promise((W) => {
    let J = null;
    const z = multiline
        ? h('textarea', {
            class: 'input',
            rows: 6,
            placeholder: D,
            value: l,
          })
        : input({
            value: l,
            placeholder: D,
            onEnter: () => {
              J = z.value;
              P.close();
            },
          }),
      P = modal({
        title: o,
        body: z,
        actions: [
          {
            label: 'Отмена',
          },
          {
            label: 'OK',
            primary: true,
            onClick: () => {
              J = z.value;
            },
          },
        ],
        onClose: () => W(J),
      });
    setTimeout(() => z.select?.(), 40);
  });
}
let openMenu = null;
export function ctxMenu(position, items) {
  position.preventDefault();
  position.stopPropagation();
  openMenu?.remove();
  const D = h(
    'div',
    {
      class: 'ctxmenu',
    },
    items.filter(Boolean).map((z) =>
      z === '-'
        ? h('div', {
            class: 'ms',
          })
        : h(
            'div',
            {
              class: ['mi', z.danger && 'danger'],
              onClick: () => {
                D.remove();
                z.onClick?.();
              },
            },
            z.icon
              ? icon(z.icon)
              : h('span', {
                  style: {
                    width: '15px',
                  },
                }),
            z.label,
            z.key
              ? h(
                  'span',
                  {
                    class: 'k',
                  },
                  z.key
                )
              : null
          )
    )
  );
  document.body.appendChild(D);
  const W = D.getBoundingClientRect();
  D.style.left = Math.min(position.clientX, innerWidth - W.width - 6) + 'px';
  D.style.top = Math.min(position.clientY, innerHeight - W.height - 6) + 'px';
  openMenu = D;
  const J = (z) => {
    !D.contains(z.target) && (D.remove(), document.removeEventListener('mousedown', J, true));
  };
  setTimeout(() => document.addEventListener('mousedown', J, true));
}
export const PSEP = (globalThis.omni?.platform || 'win32') === 'win32' ? '\\' : '/';
export const baseName = (o) =>
  String(o || '')
    .replace(/[\\/]+$/, '')
    .split(/[\\/]/)
    .pop() || String(o || '');
export function dirName(o) {
  const l = String(o || ''),
    D = Math.max(l.lastIndexOf('\\'), l.lastIndexOf('/'));
  return D > 0 ? l.slice(0, D) : D === 0 ? '/' : '';
}
export const pathJoin = (o, l) => (/[\\/]$/.test(o) ? o : o + PSEP) + l;
export function bytes(size, precision = 1) {
  if (size === null || size === undefined || isNaN(size)) return '—';
  const D = ['Б', 'КБ', 'МБ', 'ГБ', 'ТБ', 'ПБ'];
  let W = 0;
  size = Number(size);
  while (Math.abs(size) >= 1024 && W < D.length - 1) {
    size /= 1024;
    W++;
  }
  return (W === 0 ? size : size.toFixed(precision)) + ' ' + D[W];
}
export const speed = (o) => bytes(o) + '/с';
export const num = (o, l = 0) =>
  o === null || o === undefined
    ? '—'
    : Number(o).toLocaleString('ru-RU', {
        maximumFractionDigits: l,
        minimumFractionDigits: 0,
      });
export const pct = (o) => Math.round(o || 0) + '%';
export const date = (o) => (o ? new Date(o).toLocaleDateString('ru-RU') : '—');
export const dateTime = (o) =>
  o
    ? new Date(o).toLocaleString('ru-RU', {
        dateStyle: 'short',
        timeStyle: 'short',
      })
    : '—';
export const time = (o) =>
  new Date(o).toLocaleTimeString('ru-RU', {
    hour: '2-digit',
    minute: '2-digit',
  });
export function duration(o, l = false) {
  o = Math.max(0, Math.round(o));
  const D = Math.floor(o / 3600000),
    W = Math.floor((o % 3600000) / 60000),
    J = Math.floor((o % 60000) / 1000),
    z = Math.floor((o % 1000) / 10),
    P =
      D > 0
        ? D + ':' + String(W).padStart(2, '0') + ':' + String(J).padStart(2, '0')
        : String(W).padStart(2, '0') + ':' + String(J).padStart(2, '0');
  return l ? P + '.' + String(z).padStart(2, '0') : P;
}
export function relTime(o) {
  const l = (Date.now() - new Date(o).getTime()) / 1000;
  if (l < 60) return 'только что';
  if (l < 3600) return Math.floor(l / 60) + ' мин назад';
  if (l < 86400) return Math.floor(l / 3600) + ' ч назад';
  if (l < 86400 * 7) return Math.floor(l / 86400) + ' дн назад';
  return date(o);
}
export function uptime(o) {
  const l = Math.floor(o / 86400),
    D = Math.floor((o % 86400) / 3600),
    W = Math.floor((o % 3600) / 60);
  return l > 0 ? l + ' дн ' + D + ' ч' : D + ' ч ' + W + ' мин';
}
export const escapeHtml = (o) =>
  String(o ?? '').replace(
    /[&<>"']/g,
    (l) =>
      ({
        '&': '&amp;',
        '<': '&lt;',
        '>': '&gt;',
        '"': '&quot;',
        "'": '&#39;',
      })[l]
  );
export function debounce(callback, delay = 250) {
  let D;
  return (...W) => {
    clearTimeout(D);
    D = setTimeout(() => callback(...W), delay);
  };
}
export async function copy(o, l = 'Скопировано') {
  await window.omni.invoke('clipboard:write', String(o));
  toast(l, String(o).length > 80 ? String(o).slice(0, 80) + '…' : String(o), 'success', null, 2200);
}
export const uid = () => Math.random().toString(36).slice(2, 10) + Date.now().toString(36).slice(-4);
let mdReady = false;
export function markdown(o) {
  const marked = window.marked;
  if (!marked) return escapeHtml(o);
  !mdReady &&
    (marked.use({
      gfm: true,
      breaks: true,
      renderer: {
        html: (D) => escapeHtml(typeof D === 'string' ? D : D.text),
      },
    }),
    (mdReady = true));
  return marked.parse(o || '');
}
export function renderMd(element, l) {
  element.innerHTML = markdown(l);
  element.classList.add('md');
  for (const element2 of element.querySelectorAll('pre')) {
    const copyCodeButton = h(
      'button',
      {
        class: 'btn sm copy-code',
        onClick: () => copy(element2.innerText),
      },
      'Копировать'
    );
    element2.appendChild(copyCodeButton);
  }
  for (const J of element.querySelectorAll('a[href]')) {
    J.addEventListener('click', (event) => {
      event.preventDefault();
      window.omni.invoke('shell:external', J.href);
    });
  }
  return element;
}
const iconCache = new Map(),
  EXT_ICONS = {
    folder: 'folder',
    '.png': 'image',
    '.jpg': 'image',
    '.jpeg': 'image',
    '.gif': 'image',
    '.webp': 'image',
    '.svg': 'image',
    '.bmp': 'image',
    '.ico': 'image',
    '.mp3': 'music',
    '.wav': 'music',
    '.flac': 'music',
    '.ogg': 'music',
    '.m4a': 'music',
    '.aac': 'music',
    '.mp4': 'film',
    '.mkv': 'film',
    '.webm': 'film',
    '.avi': 'film',
    '.mov': 'film',
    '.zip': 'file-archive',
    '.rar': 'file-archive',
    '.7z': 'file-archive',
    '.gz': 'file-archive',
    '.tar': 'file-archive',
    '.pdf': 'file-text',
    '.doc': 'file-text',
    '.docx': 'file-text',
    '.txt': 'file-text',
    '.md': 'file-text',
    '.exe': 'app-window',
    '.msi': 'package',
    '.json': 'braces',
    '.xml': 'code',
    '.html': 'code',
    '.css': 'code',
    '.js': 'file-code',
    '.ts': 'file-code',
    '.jsx': 'file-code',
    '.tsx': 'file-code',
    '.cs': 'file-code',
    '.py': 'file-code',
    '.rs': 'file-code',
    '.java': 'file-code',
    '.kt': 'file-code',
    '.go': 'file-code',
    '.cpp': 'file-code',
    '.c': 'file-code',
    '.h': 'file-code',
  },
  PER_FILE_ICON = new Set([
    '.exe',
    '.lnk',
    '.url',
    '.ico',
    '.cur',
    '.ani',
    '.scr',
    '.cpl',
    '.msc',
    '.appref-ms',
    '.website',
  ]);
export function fileIconUrl(o, l = 16) {
  const D = Math.round(l * (devicePixelRatio || 1)),
    W = !o.ext || PER_FILE_ICON.has(o.ext),
    J = W ? null : o.ext + '|' + D;
  if (J && iconCache.has(J)) return iconCache.get(J);
  const z = W && o.modified ? '&v=' + new Date(o.modified).getTime() : '',
    P = api.url('/fs/icon?size=' + D + '&path=' + encodeURIComponent(o.path) + z);
  if (J) iconCache.set(J, P);
  return P;
}
export function fileIcon(o, l = true, D = 16) {
  const W = h(
    'span',
    {
      class: 'fi',
    },
    icon(o.isDir ? 'folder' : EXT_ICONS[o.ext] || 'file', D > 16 ? D : undefined)
  );
  if (o.isDir) W.firstChild.style.color = '#e8b04b';
  if (l && !o.isDir && o.path) {
    const J = h('img', {
      src: fileIconUrl(o, D),
      width: D,
      height: D,
      alt: '',
      decoding: 'async',
    });
    J.addEventListener('load', () => clear(W, J), {
      once: true,
    });
  }
  return W;
}
const MOD_ALIASES = {
    ctrl: 'Ctrl',
    control: 'Ctrl',
    commandorcontrol: 'Ctrl',
    cmdorctrl: 'Ctrl',
    lctrl: 'LCtrl',
    leftctrl: 'LCtrl',
    rctrl: 'RCtrl',
    rightctrl: 'RCtrl',
    alt: 'Alt',
    option: 'Alt',
    lalt: 'LAlt',
    leftalt: 'LAlt',
    ralt: 'RAlt',
    rightalt: 'RAlt',
    altgr: 'RAlt',
    shift: 'Shift',
    lshift: 'LShift',
    leftshift: 'LShift',
    rshift: 'RShift',
    rightshift: 'RShift',
    win: 'Win',
    super: 'Win',
    meta: 'Win',
    cmd: 'Win',
    command: 'Win',
    lwin: 'LWin',
    leftwin: 'LWin',
    rwin: 'RWin',
    rightwin: 'RWin',
  },
  KEY_ALIASES = {
    escape: 'Esc',
    return: 'Enter',
    del: 'Delete',
    ins: 'Insert',
    pgup: 'PageUp',
    pgdn: 'PageDown',
    plus: 'Equal',
    arrowup: 'Up',
    arrowdown: 'Down',
    arrowleft: 'Left',
    arrowright: 'Right',
    numadd: 'NumAdd',
    numsub: 'NumSub',
    nummult: 'NumMul',
    numdiv: 'NumDiv',
    numdec: 'NumDecimal',
  },
  MOD_GROUPS = [
    ['Ctrl', 'LCtrl', 'RCtrl'],
    ['Alt', 'LAlt', 'RAlt'],
    ['Shift', 'LShift', 'RShift'],
    ['Win', 'LWin', 'RWin'],
  ];
export const isModToken = (o) => MOD_GROUPS.some((l) => l.includes(o));
export const KEY_LABELS = {
  Ctrl: 'Ctrl',
  LCtrl: 'Left Ctrl',
  RCtrl: 'Right Ctrl',
  Alt: 'Alt',
  LAlt: 'Left Alt',
  RAlt: 'Right Alt',
  Shift: 'Shift',
  LShift: 'Left Shift',
  RShift: 'Right Shift',
  Win: 'Win',
  LWin: 'Left Win',
  RWin: 'Right Win',
  Space: 'Space',
  Enter: 'Enter',
  Esc: 'Esc',
  Backspace: 'Backspace',
  Delete: 'Del',
  Insert: 'Ins',
  PageUp: 'PgUp',
  PageDown: 'PgDn',
  Up: '↑',
  Down: '↓',
  Left: '←',
  Right: '→',
  Minus: '-',
  Equal: '=',
  BracketLeft: '[',
  BracketRight: ']',
  Semicolon: ';',
  Quote: "'",
  Comma: ',',
  Period: '.',
  Slash: '/',
  Backslash: '\\',
  Backquote: '`',
  NumAdd: 'Num +',
  NumSub: 'Num −',
  NumMul: 'Num *',
  NumDiv: 'Num /',
  NumDecimal: 'Num .',
  PrintScreen: 'PrtSc',
  ScrollLock: 'Scroll Lock',
  CapsLock: 'Caps Lock',
  Apps: 'Menu',
  Tab: 'Tab',
  Pause: 'Pause',
  MediaPlayPause: '⏯ Play/Pause',
  MediaNext: '⏭ Next',
  MediaPrev: '⏮ Prev',
  MediaStop: '⏹ Stop',
  VolumeMute: 'Mute',
  VolumeUp: 'Vol +',
  VolumeDown: 'Vol −',
};
export const keyLabel = (o) => KEY_LABELS[o] || (/^Num\d$/.test(o) ? 'Num ' + o.slice(3) : o);
export function hotkeyTokens(o) {
  if (!o) return [];
  const l = [];
  let D = null;
  for (const J of String(o)
    .split('+')
    .map((z) => z.trim())
    .filter(Boolean)) {
    const z = J.toLowerCase();
    if (MOD_ALIASES[z]) l.push(MOD_ALIASES[z]);
    else D = KEY_ALIASES[z] || (J.length === 1 ? J.toUpperCase() : J);
  }
  const W = MOD_GROUPS.map((P) => l.find((n) => P.includes(n))).filter(Boolean);
  return D ? [...W, D] : W;
}
export const hotkeyText = (o) => hotkeyTokens(o.join('+')).join('+');
export const hotkeyLabel = (o) => hotkeyTokens(o).map(keyLabel).join(' + ') || '—';
export function keycaps(o, { empty = 'не задано', big = false } = {}) {
  const l = Array.isArray(o) ? o : hotkeyTokens(o);
  if (!l.length)
    return h(
      'span',
      {
        class: 'keycaps muted small',
      },
      empty
    );
  return h(
    'span',
    {
      class: ['keycaps', big && 'big'],
    },
    l.flatMap((D, W) => [
      W
        ? h(
            'span',
            {
              class: 'kc-plus',
            },
            '+'
          )
        : null,
      h(
        'kbd',
        {
          class: 'kc',
        },
        keyLabel(D)
      ),
    ])
  );
}
const CODE_TOKENS = {
  ControlLeft: 'LCtrl',
  ControlRight: 'RCtrl',
  AltLeft: 'LAlt',
  AltRight: 'RAlt',
  ShiftLeft: 'LShift',
  ShiftRight: 'RShift',
  MetaLeft: 'LWin',
  MetaRight: 'RWin',
  Space: 'Space',
  Enter: 'Enter',
  NumpadEnter: 'Enter',
  Tab: 'Tab',
  Escape: 'Esc',
  Backspace: 'Backspace',
  Delete: 'Delete',
  Insert: 'Insert',
  Home: 'Home',
  End: 'End',
  PageUp: 'PageUp',
  PageDown: 'PageDown',
  ArrowUp: 'Up',
  ArrowDown: 'Down',
  ArrowLeft: 'Left',
  ArrowRight: 'Right',
  NumpadAdd: 'NumAdd',
  NumpadSubtract: 'NumSub',
  NumpadMultiply: 'NumMul',
  NumpadDivide: 'NumDiv',
  NumpadDecimal: 'NumDecimal',
  Minus: 'Minus',
  Equal: 'Equal',
  BracketLeft: 'BracketLeft',
  BracketRight: 'BracketRight',
  Semicolon: 'Semicolon',
  Quote: 'Quote',
  Comma: 'Comma',
  Period: 'Period',
  Slash: 'Slash',
  Backslash: 'Backslash',
  IntlBackslash: 'Backslash',
  Backquote: 'Backquote',
  PrintScreen: 'PrintScreen',
  Pause: 'Pause',
  ScrollLock: 'ScrollLock',
  CapsLock: 'CapsLock',
  ContextMenu: 'Apps',
  MediaPlayPause: 'MediaPlayPause',
  MediaTrackNext: 'MediaNext',
  MediaTrackPrevious: 'MediaPrev',
  MediaStop: 'MediaStop',
  AudioVolumeMute: 'VolumeMute',
  AudioVolumeUp: 'VolumeUp',
  AudioVolumeDown: 'VolumeDown',
};
export function tokenOfCode(o = '') {
  if (CODE_TOKENS[o]) return CODE_TOKENS[o];
  if (o.startsWith('Key')) return o.slice(3);
  if (o.startsWith('Digit')) return o.slice(5);
  if (/^Numpad\d$/.test(o)) return 'Num' + o.slice(6);
  if (/^F\d+$/.test(o)) return o;
  return null;
}
const heldCodes = new Set();
typeof window !== 'undefined' &&
  (window.addEventListener('keydown', (event) => heldCodes.add(event.code), true),
  window.addEventListener('keyup', (event) => heldCodes.delete(event.code), true),
  window.addEventListener('blur', () => heldCodes.clear()));
export function matchHotkey(o, l) {
  const D = hotkeyTokens(l),
    W = D.at(-1);
  if (!W || isModToken(W) || tokenOfCode(o.code) !== W) return false;
  const J = [
    ['ControlLeft', 'ControlRight', o.ctrlKey],
    ['AltLeft', 'AltRight', o.altKey],
    ['ShiftLeft', 'ShiftRight', o.shiftKey],
    ['MetaLeft', 'MetaRight', o.metaKey],
  ];
  return MOD_GROUPS.every(([z, P, n], S) => {
    const [j, g, m] = J[S],
      x = D.find((U) => U === z || U === P || U === n),
      X = heldCodes.has(j),
      F = heldCodes.has(g);
    if (!x) return !m;
    if (x === z) return m;
    return x === P ? X && !F : F && !X;
  });
}
export function drawArrow(o, l, D, W, J, z) {
  const P = Math.hypot(W - l, J - D);
  if (P < 0.5) return;
  const n = (W - l) / P,
    S = (J - D) / P;
  let j = 8 + z * 3.4,
    g = 5 + z * 2.1;
  if (j > P * 0.6) {
    const F = (P * 0.6) / j;
    j *= F;
    g *= F;
  }
  const m = W - n * j,
    x = J - S * j;
  o.save();
  o.lineCap = 'round';
  o.lineJoin = 'round';
  o.beginPath();
  o.moveTo(l, D);
  o.lineTo(m + n * j * 0.35, x + S * j * 0.35);
  o.stroke();
  const X = Math.min(z * 0.6, g * 0.35);
  o.beginPath();
  o.moveTo(W - n * X, J - S * X);
  o.lineTo(m - S * g + n * X * 0.5, x + n * g + S * X * 0.5);
  o.lineTo(m + S * g + n * X * 0.5, x - n * g + S * X * 0.5);
  o.closePath();
  o.lineWidth = X * 2;
  o.fill();
  if (X > 0.3) o.stroke();
  o.restore();
}
export function sparkline(
  o,
  {
    max: max,
    color = 'var(--accent)',
    height = 42,
    label: label,
    fmt: fmt,
    pp: J,
    raw: raw,
    nullText: nullText,
    times: times,
    timeMode: timeMode,
    signColors: signColors,
    series = [],
  } = {}
) {
  const x = 200,
    length = o.length,
    F = [
      {
        values: o,
        raw: raw,
        color: color,
        label: label,
        fmt: fmt,
        pp: J,
        nullText: nullText,
      },
      ...series,
    ].map((M) => ({
      ...M,
      values: M.values || [],
      raw: M.raw || M.values || [],
      fmt: M.fmt || ((I) => num(I, 2)),
    })),
    U = F.filter((M) => M.plot !== false && M.max == null).flatMap((M) => M.values.map((I) => I ?? 0)),
    f = max ?? Math.max(1, ...U),
    i = length > 1 ? x / (length - 1) : x,
    element = h('svg', {
      class: 'spark',
      viewBox: '0 0 ' + x + ' ' + height,
      preserveAspectRatio: 'none',
    });
  F.forEach((M, I) => {
    const u = M.max ?? f;
    M.ys = M.values.map((y) =>
      y == null ? null : Math.min(height, Math.max(0, height - (y / u) * (height - 2) - 1))
    );
    if (M.plot === false || length < 2 || !M.values.length) return;
    const q = M.ys.map((H, c) => (c * i).toFixed(1) + ',' + (H ?? height).toFixed(1)).join(' ');
    if (I === 0)
      element.appendChild(
        h('polyline', {
          points: '0,' + height + ' ' + q + ' ' + x + ',' + height,
          fill: color,
          'fill-opacity': '0.12',
          stroke: 'none',
        })
      );
    element.appendChild(
      h('polyline', {
        points: q,
        fill: 'none',
        stroke: M.color || color,
        'stroke-width': '1.6',
        'vector-effect': 'non-scaling-stroke',
      })
    );
  });
  bindChart(element, {
    n: length,
    w: x,
    height: height,
    times: times && times.length === length ? times : null,
    timeMode: timeMode,
    signColors: signColors,
    series: F,
  });
  return element;
}
export function progress(o, l = '') {
  const D = Math.max(0, Math.min(100, o || 0)),
    W = l || (D > 90 ? 'danger' : D > 75 ? 'warn' : '');
  return h(
    'div',
    {
      class: 'progress ' + W,
    },
    h('i', {
      style: {
        width: D + '%',
      },
    })
  );
}
export async function pickFolder(o = 'Выберите папку') {
  const l = await window.omni.invoke('dialog:open', {
    title: o,
    properties: ['openDirectory'],
  });
  return l[0] || null;
}
export async function pickFiles(o = {}) {
  return window.omni.invoke('dialog:open', {
    properties: ['openFile', ...(o.multi ? ['multiSelections'] : [])],
    filters: o.filters,
    title: o.title,
  });
}
