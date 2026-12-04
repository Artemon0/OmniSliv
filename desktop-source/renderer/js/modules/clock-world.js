import { settings } from '../api.js';
import { h, clear, icon, btn, iconBtn, input, empty, seg, toast } from '../ui.js';
import {
  loadGeo,
  countryName,
  timeIn,
  dateIn,
  offsetMin,
  utcLabel,
  diffLabel,
  isNight,
  LOCAL_TZ,
  zoneCity,
  zoneName,
  merc,
  needsShift,
  countryPath,
  countryBounds,
  projectCity,
  nightPath,
  CONTINENTS,
  inContinent,
} from '../geo.js';
const ZONES = Intl.supportedValuesOf ? Intl.supportedValuesOf('timeZone') : [],
  plural = (o, l, D, W) => {
    const J = o % 10,
      z = o % 100;
    return J === 1 && z !== 11 ? l : J >= 2 && J <= 4 && (z < 12 || z > 14) ? D : W;
  };
let geoForNames = null;
loadGeo().then((o) => {
  geoForNames = o;
});
function legacyLabel(o) {
  const l = zoneCity(o);
  return geoForNames?.cities.find((D) => D.tz === o && D.en === l)?.name || l;
}
export const myClocks = () =>
  (settings.get().clocks || []).map((o) =>
    typeof o === 'string'
      ? {
          tz: o,
          label: legacyLabel(o),
          sub: '',
        }
      : o
  );
const saveClocks = (o) =>
  settings.patch({
    clocks: o,
  });
export async function addClock(o) {
  const l = myClocks();
  if (l.some((D) => D.tz === o.tz && D.label === o.label)) return toast('Уже в ваших часах', o.label);
  await saveClocks([...l, o]);
  toast('Добавлено в мои часы', o.label + ' — ' + timeIn(o.tz), 'success');
}
const cityEntry = (o) => ({
  tz: o.tz,
  label: o.name,
  sub: countryName(o.a2),
});
export const zoneHue = (o) => ((offsetMin(o) / 60 + 12) * 15 + 200) % 360;
export function worldTab(o, { openWidget: openWidget }) {
  let D = 'mine',
    W = '',
    J = null;
  const z = h('div'),
    P = input({
      placeholder: 'Город, страна или часовой пояс — например: Токио, Бразилия, UTC+5',
      cls: 'grow',
      onInput: (g) => {
        W = g.trim();
        if (W) D = 'search';
        else D = 'mine';
        n.set(D);
        j();
      },
    }),
    n = seg(
      [
        ['mine', 'Мои часы'],
        ['zones', 'Все пояса'],
      ],
      D,
      (g) => {
        D = g;
        j();
      }
    );
  clear(
    o,
    h(
      'div',
      {
        class: 'row mb',
      },
      icon('search'),
      P,
      n
    ),
    z
  );
  loadGeo().then((m) => {
    J = m;
    if (D === 'mine') j();
  });
  const S = (g, m) =>
    h(
      'div',
      {
        class: ['card wc-card', isNight(g.tz) && 'night'],
        style: {
          '--zh': zoneHue(g.tz),
        },
      },
      h(
        'div',
        {
          class: 'row between',
        },
        h(
          'div',
          {
            style: {
              minWidth: 0,
            },
          },
          h(
            'b',
            {
              class: 'ellipsis wc-city',
            },
            g.label
          ),
          h(
            'div',
            {
              class: 'tiny muted ellipsis',
            },
            g.sub || zoneName(g.tz)
          )
        ),
        h(
          'div',
          {
            class: 'row',
          },
          iconBtn(
            'app-window',
            'На рабочий стол',
            () =>
              openWidget('clock', {
                zones: [
                  {
                    tz: g.tz,
                    label: g.label,
                  },
                ],
              }),
            'sm ghost'
          ),
          m >= 0
            ? iconBtn(
                'x',
                'Убрать',
                () => saveClocks(myClocks().filter((X, F) => F !== m)).then(j),
                'sm ghost'
              )
            : null
        )
      ),
      h(
        'div',
        {
          class: 'wc-time mono',
          dataset: {
            tz: g.tz,
            sec: '1',
          },
        },
        timeIn(g.tz, new Date(), {
          seconds: true,
        })
      ),
      h(
        'div',
        {
          class: 'row between small',
        },
        h(
          'span',
          {
            class: 'row',
          },
          icon(isNight(g.tz) ? 'moon' : 'sun', 14),
          h(
            'span',
            {
              dataset: {
                date: g.tz,
              },
            },
            dateIn(g.tz)
          )
        ),
        h(
          'span',
          {
            class: 'muted',
          },
          utcLabel(offsetMin(g.tz)) + ' · ' + diffLabel(g.tz)
        )
      )
    );
  async function j() {
    if (D === 'mine') {
      const i = myClocks();
      clear(
        z,
        h(
          'div',
          {
            class: 'grid auto',
          },
          S(
            {
              tz: LOCAL_TZ,
              label: 'Здесь',
              sub: 'Местное время · ' + zoneName(LOCAL_TZ),
            },
            -1
          ),
          i.map(S)
        ),
        i.length
          ? null
          : h(
              'div',
              {
                class: 'muted small mt',
              },
              'Найдите город, страну или пояс в строке поиска и добавьте его в свои часы. Или откройте вкладку «Карта».'
            )
      );
      return;
    }
    J ||= await loadGeo();
    if (D === 'zones') return clear(z, zonesTable(J, addClock));
    const g = W.toLowerCase(),
      m = J.cities
        .filter((s) => s.name.toLowerCase().includes(g) || s.en.toLowerCase().includes(g))
        .slice(0, 40),
      X = J.countries
        .filter((s) => s.n.toLowerCase().includes(g) || s.e.toLowerCase().includes(g))
        .slice(0, 8),
      F = ZONES.filter(
        (s) =>
          s.toLowerCase().includes(g) ||
          utcLabel(offsetMin(s)).toLowerCase().replace('−', '-') === g.replace('−', '-')
      ).slice(0, 20),
      U = (s, M, I, u) =>
        h(
          'div',
          {
            class: 'wc-row',
          },
          h('span', {
            class: 'color-dot',
            style: {
              background: 'hsl(' + zoneHue(I) + ' 70% 55%)',
            },
          }),
          h(
            'div',
            {
              class: 'grow',
              style: {
                minWidth: 0,
              },
            },
            h(
              'b',
              {
                class: 'ellipsis',
              },
              s
            ),
            h(
              'div',
              {
                class: 'tiny muted ellipsis',
              },
              M
            )
          ),
          h(
            'span',
            {
              class: 'mono wc-row-time',
              dataset: {
                tz: I,
              },
            },
            timeIn(I)
          ),
          h(
            'span',
            {
              class: 'small muted',
              style: {
                width: '120px',
                textAlign: 'right',
              },
            },
            diffLabel(I)
          ),
          iconBtn('plus', 'В мои часы', u, 'sm')
        ),
      f = (s) => zoneGroups(J.cities.filter((M) => M.a2 === s));
    clear(
      z,
      X.length
        ? [
            h(
              'div',
              {
                class: 'wc-group',
              },
              'Страны'
            ),
            X.map((s) => {
              const M = f(s.a),
                I = J.cities.find((u) => u.a2 === s.a)?.tz;
              return I
                ? U(
                    s.n,
                    M.length > 1
                      ? M.length +
                          ' ' +
                          plural(M.length, 'часовой пояс', 'часовых пояса', 'часовых поясов') +
                          ': ' +
                          M.map((u) => u.cities[0].name + ' ' + utcLabel(u.off))
                            .slice(0, 5)
                            .join(', ') +
                          (M.length > 5 ? '…' : '')
                      : zoneName(I),
                    I,
                    () =>
                      addClock({
                        tz: I,
                        label: s.n,
                        sub: zoneName(I),
                      })
                  )
                : null;
            }),
          ]
        : null,
      m.length
        ? [
            h(
              'div',
              {
                class: 'wc-group',
              },
              'Города'
            ),
            m.map((s) =>
              U(
                s.name,
                [s.prov, countryName(s.a2), s.ru && s.en !== s.ru ? s.en : '']
                  .filter(Boolean)
                  .join(' · '),
                s.tz,
                () => addClock(cityEntry(s))
              )
            ),
          ]
        : null,
      F.length
        ? [
            h(
              'div',
              {
                class: 'wc-group',
              },
              'Часовые пояса'
            ),
            F.map((s) =>
              U(s, zoneName(s) + ' · ' + utcLabel(offsetMin(s)), s, () =>
                addClock({
                  tz: s,
                  label: zoneCity(s),
                  sub: zoneName(s),
                })
              )
            ),
          ]
        : null,
      !X.length && !m.length && !F.length
        ? empty('search-x', 'Ничего не найдено', 'Попробуйте по-английски: в базе 7 тысяч городов')
        : null
    );
  }
  j();
  return {
    tick: () => tickTimes(z),
    redraw: j,
  };
}
function zonesTable(o, l) {
  const D = new Map(),
    date = new Date();
  for (const J of o.cities) {
    const z = offsetMin(J.tz, date);
    if (!D.has(z))
      D.set(z, {
        off: z,
        tz: J.tz,
        cities: [],
      });
    const P = D.get(z);
    if (P.cities.length < 7) P.cities.push(J);
  }
  return h(
    'div',
    {
      class: 'col',
      style: {
        gap: '4px',
      },
    },
    [...D.values()]
      .sort((left, right) => left.off - right.off)
      .map((n) =>
        h(
          'div',
          {
            class: ['wc-zone', n.off === offsetMin(LOCAL_TZ, date) && 'here'],
          },
          h(
            'span',
            {
              class: 'wc-zone-off',
              style: {
                '--zh': zoneHue(n.tz),
              },
            },
            utcLabel(n.off)
          ),
          h(
            'span',
            {
              class: 'mono wc-zone-time',
              dataset: {
                tz: n.tz,
              },
            },
            timeIn(n.tz)
          ),
          h(
            'span',
            {
              class: 'small muted',
              style: {
                width: '90px',
              },
            },
            dateIn(n.tz)
          ),
          h(
            'div',
            {
              class: 'row wrap grow',
              style: {
                gap: '4px',
              },
            },
            n.cities.map((S) =>
              h(
                'span',
                {
                  class: 'chip',
                  title: countryName(S.a2) + ' · добавить в мои часы',
                  onClick: () => l(cityEntry(S)),
                },
                S.name
              )
            )
          )
        )
      )
  );
}
function tickTimes(o) {
  const date = new Date();
  for (const D of o.querySelectorAll('[data-tz]'))
    D.textContent = timeIn(D.dataset.tz, date, {
      seconds: !!D.dataset.sec,
    });
  for (const W of o.querySelectorAll('[data-date]')) W.textContent = dateIn(W.dataset.date, date);
}
export function mapTab(o) {
  let l = null,
    D = null;
  const wmHostElement = h('div', {
    class: 'wm-host',
  });
  clear(o, wmHostElement);
  let J = null;
  async function z() {
    J?.destroy?.();
    l ||= await loadGeo();
    D = null;
    J = worldMap(wmHostElement, l, (n) => P(n));
  }
  function P(n) {
    J?.destroy?.();
    D = n;
    J = countryMap(wmHostElement, l, n, z);
  }
  clear(
    wmHostElement,
    h(
      'div',
      {
        class: 'empty',
      },
      h('span', {
        class: 'spinner',
      }),
      'Загружаю карту…'
    )
  );
  z();
  return {
    tick: () => J?.tick(),
    open: (n) => l && l.byIso.get(n) && P(l.byIso.get(n)),
  };
}
const mainZone = (o, l) => o.cities.find((D) => D.a2 === l)?.tz;
function panZoom(element, { x1: l, y1: D, x2: W, y2: J }, z, { wrap = 0, stage = element } = {}) {
  const P = W - l,
    n = J - D;
  let S = {
    x: l,
    y: D,
    w: P,
    h: n,
  };
  const j = (y, H, c) => Math.max(H, Math.min(c, y));
  function g() {
    if (wrap) {
      if (S.h > n) {
        const y = n / S.h;
        S.w *= y;
        S.h = n;
      }
      S.y = j(S.y, D, J - S.h);
      while (S.x + S.w / 2 > l + wrap) S.x -= wrap;
      while (S.x + S.w / 2 < l) S.x += wrap;
    } else {
      if (S.w > P * 3 && S.h > n * 3) {
        const H = Math.max((P * 3) / S.w, (n * 3) / S.h);
        S.w *= H;
        S.h *= H;
      }
      S.x = j(S.x, l - S.w * 0.7, W - S.w * 0.3);
      S.y = j(S.y, D - S.h * 0.7, J - S.h * 0.3);
    }
  }
  let m = 0,
    X = 0,
    F = false;
  const U = () => {
      m = 0;
      g();
      element.setAttribute('viewBox', S.x + ' ' + S.y + ' ' + S.w + ' ' + S.h);
      z?.(S, F);
    },
    f = (y = false) => {
      clearTimeout(X);
      if (y) {
        F = true;
        stage.classList.add('moving');
        if (!m) m = requestAnimationFrame(U);
        X = setTimeout(() => {
          F = false;
          stage.classList.remove('moving');
          m && (cancelAnimationFrame(m), (m = 0));
          U();
        }, 140);
      } else
        ((F = false), stage.classList.remove('moving'), m && (cancelAnimationFrame(m), (m = 0)), U());
    },
    i = () => {
      const y = element.getBoundingClientRect();
      if (!y.width || !y.height) return;
      const H = wrap ? y.height / n : Math.min(y.width / P, y.height / n);
      S = {
        w: y.width / H,
        h: y.height / H,
        x: (l + W) / 2 - y.width / H / 2,
        y: (D + J) / 2 - y.height / H / 2,
      };
      f();
    },
    s = (y, H, c, Q = true) => {
      const K = element.getBoundingClientRect();
      if (!K.width) return;
      g();
      const Z = S.x + ((H - K.left) / K.width) * S.w,
        Y = S.y + ((c - K.top) / K.height) * S.h,
        G = Math.max(0.3, S.w / y),
        t = G / S.w;
      S = {
        x: Z - (Z - S.x) * t,
        y: Y - (Y - S.y) * t,
        w: G,
        h: S.h * t,
      };
      f(Q);
    };
  stage.addEventListener(
    'wheel',
    (event) => {
      event.preventDefault();
      const H = event.deltaMode === 1 ? event.deltaY * 33 : event.deltaY;
      s(Math.exp(-Math.max(-300, Math.min(300, H)) * 0.0018), event.clientX, event.clientY);
    },
    {
      passive: false,
    }
  );
  stage.addEventListener('dblclick', (event) => {
    if (!event.target.closest?.('.cm-label, .cm-dot')) s(2, event.clientX, event.clientY);
  });
  let M = null,
    I = false;
  stage.addEventListener('pointerdown', (event) => {
    if (event.button === 0)
      M = {
        x: event.clientX,
        y: event.clientY,
        vb: {
          ...S,
        },
        moving: false,
        id: event.pointerId,
      };
  });
  stage.addEventListener('pointermove', (event) => {
    if (!M) return;
    const H = event.clientX - M.x,
      c = event.clientY - M.y;
    if (!M.moving) {
      if (Math.abs(H) + Math.abs(c) < 5) return;
      M.moving = true;
      try {
        stage.setPointerCapture(M.id);
      } catch {}
      element.classList.add('dragging');
    }
    const Q = element.getBoundingClientRect();
    S = {
      ...S,
      x: M.vb.x - (H / Q.width) * S.w,
      y: M.vb.y - (c / Q.height) * S.h,
    };
    const K = S.x;
    g();
    if (wrap && Math.abs(S.x - K) > 1)
      M = {
        ...M,
        x: event.clientX,
        y: event.clientY,
        vb: {
          ...S,
        },
      };
    f(true);
  });
  const u = () => {
    M?.moving &&
      ((I = true),
      setTimeout(() => {
        I = false;
      }, 0));
    element.classList.remove('dragging');
    M = null;
  };
  stage.addEventListener('pointerup', u);
  stage.addEventListener('pointercancel', u);
  stage.addEventListener('lostpointercapture', u);
  stage.addEventListener(
    'click',
    (event) => {
      I && (event.stopPropagation(), event.preventDefault());
    },
    true
  );
  new ResizeObserver(() => i()).observe(element);
  let q = 0;
  return {
    fit: i,
    zoom: (y) => {
      const H = element.getBoundingClientRect();
      s(y, H.left + H.width / 2, H.top + H.height / 2, false);
    },
    center: (H, c, Q) => {
      const r = Q / S.w;
      S = {
        w: Q,
        h: S.h * r,
        x: H - Q / 2,
        y: c - (S.h * r) / 2,
      };
      f();
    },
    show(params) {
      const H = element.getBoundingClientRect();
      if (!H.width || !H.height) return;
      const c = Math.min(H.width / (params.x2 - params.x1), H.height / (params.y2 - params.y1)),
        Q = {
          w: H.width / c,
          h: H.height / c,
        };
      Q.x = (params.x1 + params.x2) / 2 - Q.w / 2;
      Q.y = (params.y1 + params.y2) / 2 - Q.h / 2;
      if (wrap) {
        while (Q.x - S.x > wrap / 2) Q.x -= wrap;
      }
      if (wrap) {
        while (S.x - Q.x > wrap / 2) Q.x += wrap;
      }
      const K = {
          ...S,
        },
        Z = performance.now();
      cancelAnimationFrame(q);
      const Y = (G) => {
        const A = Math.min(1, (G - Z) / 320),
          v = 1 - (1 - A) ** 3;
        S = {
          x: K.x + (Q.x - K.x) * v,
          y: K.y + (Q.y - K.y) * v,
          w: K.w + (Q.w - K.w) * v,
          h: K.h + (Q.h - K.h) * v,
        };
        if (A < 1) (f(true), (q = requestAnimationFrame(Y)));
        else f();
      };
      q = requestAnimationFrame(Y);
    },
    get: () => S,
  };
}
function labelLayer(o, l, { wrap = 0 } = {}) {
  let D = null,
    W = 0,
    J = 0;
  const z = (P) => {
    cancelAnimationFrame(W);
    W = 0;
    J = performance.now();
    o.style.transform = '';
    l();
    D = P
      ? {
          ...P,
        }
      : null;
  };
  return (P, n, S) => {
    if (!n || !D || !S?.width) return z(P);
    const j = D.w / P.w;
    if (j > 3.2 || j < 0.3) {
      if (!W && performance.now() - J > 160) W = requestAnimationFrame(() => z(P));
      if (W) return;
    }
    let g = D.x;
    if (wrap) {
      while (g - P.x > wrap / 2) g -= wrap;
      while (P.x - g > wrap / 2) g += wrap;
    }
    const m = ((g - P.x) / P.w) * S.width,
      X = ((D.y - P.y) / P.h) * S.height;
    o.style.transform = 'translate(' + m + 'px, ' + X + 'px) scale(' + j + ')';
  };
}
let worldContinent = 'world';
function worldMap(o, l, D) {
  const W = 'http://www.w3.org/2000/svg',
    element = document.createElementNS(W, 'svg');
  element.setAttribute('class', 'wm-svg');
  element.setAttribute('preserveAspectRatio', 'xMidYMid meet');
  const z = document.createElementNS(W, 'g'),
    wmTipElement = h('div', {
      class: 'wm-tip',
    }),
    wmLegendElement = h('div', {
      class: 'wm-legend small',
    }),
    S = l.cities.filter((V) => V.ru).slice(0, 60);
  let j = worldContinent;
  const g = () =>
    j === 'world' ? S : l.cities.filter((V) => V.ru && inContinent(j, V.a2)).slice(0, 70);
  for (const V of l.countries) {
    const a = document.createElementNS(W, 'path');
    a.setAttribute(
      'd',
      countryPath(V, {
        step: 2,
        shift: needsShift(V),
      })
    );
    const d = mainZone(l, V.a);
    a.setAttribute('class', 'wm-country');
    a.dataset.a2 = V.a;
    if (d) a.style.setProperty('--zh', zoneHue(d));
    z.append(a);
  }
  const m = document.createElementNS(W, 'path');
  m.setAttribute('class', 'wm-night');
  z.append(m);
  const X = 360,
    F = [-1, 1].map((C) => {
      const L = z.cloneNode(true);
      L.setAttribute('transform', 'translate(' + C * X + ' 0)');
      return L;
    });
  element.append(F[0], z, F[1]);
  const U = (C) => l.byIso.get(C?.closest?.('.wm-country')?.dataset.a2);
  let f = null;
  element.addEventListener('mouseover', (event) => {
    const L = U(event.target);
    if (!L || L === f) return;
    f = L;
    const w = zoneGroups(l.cities.filter((R) => R.a2 === L.a));
    clear(
      wmTipElement,
      h('b', L.n),
      w.slice(0, 6).map((R) =>
        h(
          'div',
          {
            class: 'row between small',
            style: {
              gap: '12px',
            },
          },
          h(
            'span',
            {
              class: 'ellipsis',
            },
            w.length > 1 ? R.cities[0].name : utcLabel(R.off)
          ),
          h(
            'b',
            {
              class: 'mono',
              dataset: {
                tz: R.tz,
              },
            },
            timeIn(R.tz)
          )
        )
      ),
      w.length > 6
        ? h(
            'div',
            {
              class: 'tiny muted',
            },
            'и ещё ' + (w.length - 6)
          )
        : null,
      h(
        'div',
        {
          class: 'tiny muted',
        },
        'клик — карта страны'
      )
    );
    wmTipElement.style.display = 'block';
  });
  element.addEventListener('mousemove', (event) => {
    if (!U(event.target) || element.classList.contains('dragging')) {
      wmTipElement.style.display = 'none';
      f = null;
      return;
    }
    const L = o.getBoundingClientRect();
    wmTipElement.style.display = 'block';
    wmTipElement.style.left = Math.min(event.clientX - L.left + 14, L.width - 220) + 'px';
    wmTipElement.style.top = event.clientY - L.top + 14 + 'px';
  });
  element.addEventListener('mouseleave', () => {
    wmTipElement.style.display = 'none';
    f = null;
  });
  element.addEventListener('click', (event) => {
    const L = U(event.target);
    if (L) D(L);
  });
  const wmLabelsElement = h('div', {
      class: 'wm-labels',
    }),
    wmStageElement = h('div', {
      class: 'wm-stage',
    }),
    [M] = merc(-180, 0),
    [, I] = merc(0, 82),
    [u] = merc(180, 0),
    [, q] = merc(0, -58),
    y = labelLayer(wmLabelsElement, () => K(), {
      wrap: X,
    }),
    H = panZoom(
      element,
      {
        x1: M,
        y1: I,
        x2: u,
        y2: q,
      },
      (C, L) => y(C, L, element.getBoundingClientRect()),
      {
        wrap: X,
        stage: wmStageElement,
      }
    ),
    Q = [],
    r = [];
  function K() {
    const C = element.getBoundingClientRect(),
      L = H?.get();
    if (!L || !C.width) return;
    const w = [];
    let R = 0,
      N = 0;
    const k = (e, b) => {
        let T = Q[R++];
        !T &&
          ((T = h('span', {
            class: 'wm-dot',
          })),
          wmLabelsElement.appendChild(T),
          Q.push(T));
        T.style.cssText = 'left:' + e + 'px;top:' + b + 'px';
        T.hidden = false;
      },
      B = (e, T) => {
        let O = r[N++];
        !O &&
          ((O = h(
            'span',
            {
              class: 'wm-label',
            },
            document.createTextNode(''),
            h('b', {})
          )),
          wmLabelsElement.appendChild(O),
          r.push(O));
        O.style.cssText = 'left:' + e.x + 'px;top:' + e.y + 'px';
        O.firstChild.nodeValue = T.name + ' ';
        const p0 = O.lastChild;
        p0.dataset.tz = T.tz;
        p0.textContent = timeIn(T.tz);
        O.hidden = false;
      };
    for (const e of g()) {
      for (const b of [-X, 0, X]) {
        const [T, O] = projectCity(e),
          p0 = T + b,
          p1 = ((p0 - L.x) / L.w) * C.width,
          p2 = ((O - L.y) / L.h) * C.height;
        if (p1 < 0 || p2 < 0 || p1 > C.width || p2 > C.height) continue;
        const p3 = {
          x: p1 + 5,
          y: p2 - 9,
          w: e.name.length * 6.5 + 44,
          h: 18,
        };
        k(p1, p2);
        if (
          w.some(
            (p4) => p3.x < p4.x + p4.w && p3.x + p3.w > p4.x && p3.y < p4.y + p4.h && p3.y + p3.h > p4.y
          )
        )
          continue;
        w.push(p3);
        B(p3, e);
      }
    }
    for (let p4 = R; p4 < Q.length; p4++) Q[p4].hidden = true;
    for (let p5 = N; p5 < r.length; p5++) r[p5].hidden = true;
  }
  const Z = () => {
    const C = nightPath();
    for (const L of [z, ...F]) L.querySelector('.wm-night').setAttribute('d', C);
  };
  Z();
  const Y = [...new Set(l.cities.map((C) => offsetMin(C.tz)))]
    .sort((left, right) => left - right)
    .filter((C) => C % 60 === 0);
  clear(
    wmLegendElement,
    Y.map((C) => {
      const L = l.cities.find((w) => offsetMin(w.tz) === C).tz;
      return h(
        'span',
        {
          class: 'wm-leg',
          style: {
            '--zh': zoneHue(L),
          },
          title: utcLabel(C),
        },
        h('i'),
        h(
          'span',
          {
            dataset: {
              tz: L,
            },
          },
          timeIn(L)
        )
      );
    })
  );
  function G(C, L) {
    j = worldContinent = C;
    t.set(C);
    for (const p0 of [z, ...F])
      for (const p1 of p0.querySelectorAll('.wm-country'))
        p1.classList.toggle('wm-out', !inContinent(C, p1.dataset.a2));
    const w = CONTINENTS.find((p2) => p2.id === C);
    if (!w?.box) return (H.fit(), K());
    const [R, N, k, B] = w.box,
      [e, b] = merc(R, N),
      [T, O] = merc(k, B);
    if (L) H.fit();
    H.show({
      x1: e,
      y1: b,
      x2: T,
      y2: O,
    });
    K();
  }
  const t = seg(
    CONTINENTS.map((C) => [C.id, C.name]),
    j,
    (C) => G(C)
  );
  clear(
    o,
    h(
      'div',
      {
        class: 'row mb',
      },
      h(
        'h3',
        {
          style: {
            margin: 0,
          },
        },
        'Карта мира'
      ),
      h(
        'span',
        {
          class: 'small muted',
        },
        'цвет — часовой пояс, тень — где сейчас ночь · колесо — масштаб · клик по стране — её города и время'
      ),
      h('div', {
        class: 'grow',
      }),
      iconBtn('zoom-in', 'Приблизить', () => H.zoom(1.5)),
      iconBtn('zoom-out', 'Отдалить', () => H.zoom(1 / 1.5)),
      iconBtn('maximize', 'Весь мир', () => G('world'))
    ),
    h(
      'div',
      {
        class: 'row mb wrap',
      },
      t
    ),
    (wmStageElement.append(element, wmLabelsElement, wmTipElement), wmStageElement),
    wmLegendElement
  );
  const A = fitHeight([wmStageElement], 34);
  requestAnimationFrame(() => (j === 'world' ? H.fit() : G(j, true)));
  let v = 0;
  return {
    destroy: A,
    tick() {
      tickTimes(o);
      if (++v % 60 === 0) Z();
    },
  };
}
function countryMap(l, D, W, J) {
  const z = 'http://www.w3.org/2000/svg',
    P = needsShift(W),
    n = D.cities.filter((t) => t.a2 === W.a),
    S = zoneGroups(n);
  let j = '',
    g = null;
  const m = document.createElementNS(z, 'svg');
  m.setAttribute('class', 'wm-svg country');
  m.setAttribute('preserveAspectRatio', 'xMidYMid meet');
  let X = countryBounds(W, P);
  if (n.length > 5) {
    const t = n.map((d) => projectCity(d, P)),
      A = Math.min(...t.map((d) => d[0])),
      v = Math.max(...t.map((d) => d[0])),
      V = Math.min(...t.map((d) => d[1])),
      a = Math.max(...t.map((d) => d[1]));
    if ((v - A) * (a - V) < (X.x2 - X.x1) * (X.y2 - X.y1) * 0.25) {
      const d = (v - A) * 0.12 + 0.5,
        C = (a - V) * 0.12 + 0.5;
      X = {
        x1: A - d,
        x2: v + d,
        y1: V - C,
        y2: a + C,
      };
    }
  }
  const F = Math.max(X.x2 - X.x1, X.y2 - X.y1) * 0.06,
    U = {
      x1: X.x1 - F,
      y1: X.y1 - F,
      x2: X.x2 + F,
      y2: X.y2 + F,
    },
    f = D.countries.filter(
      (L) =>
        L !== W &&
        intersects(countryBounds(L, P), {
          x1: U.x1 - 20,
          y1: U.y1 - 20,
          x2: U.x2 + 20,
          y2: U.y2 + 20,
        })
    );
  for (const L of f) {
    const w = document.createElementNS(z, 'path');
    w.setAttribute(
      'd',
      countryPath(L, {
        shift: P,
      })
    );
    w.setAttribute('class', 'cm-near');
    m.append(w);
  }
  const i = document.createElementNS(z, 'path');
  i.setAttribute(
    'd',
    countryPath(W, {
      shift: P,
    })
  );
  i.setAttribute('class', 'cm-country');
  m.append(i);
  const wmLabelsElement = h('div', {
      class: 'wm-labels',
    }),
    cmListElement = h('div', {
      class: 'cm-list',
    }),
    I = h(
      'div',
      {
        class: 'row wrap',
        style: {
          gap: '6px',
        },
      },
      S.map((R) =>
        h(
          'span',
          {
            class: 'cm-zone',
            style: {
              '--zh': zoneHue(R.tz),
            },
            title: R.cities
              .slice(0, 12)
              .map((N) => N.name)
              .join(', '),
          },
          h('i'),
          h(
            'span',
            {
              class: 'ellipsis',
              style: {
                maxWidth: '220px',
              },
            },
            S.length > 1
              ? R.cities
                  .slice(0, 2)
                  .map((N) => N.name)
                  .join(', ')
              : zoneName(R.tz)
          ),
          h(
            'b',
            {
              class: 'mono',
              dataset: {
                tz: R.tz,
              },
            },
            timeIn(R.tz)
          ),
          h('small', utcLabel(R.off))
        )
      )
    ),
    wmStageElement = h('div', {
      class: 'wm-stage cm-stage',
    }),
    q = labelLayer(wmLabelsElement, () => r()),
    y = panZoom(m, U, (R, N) => q(R, N, m.getBoundingClientRect()), {
      stage: wmStageElement,
    }),
    H = [],
    Q = [];
  function r() {
    const R = m.getBoundingClientRect(),
      N = y?.get();
    if (!N || !R.width) return;
    const k = (p6, p7, p8 = 2) =>
        p7.some(
          (p9) =>
            p6.x < p9.x + p9.w + p8 &&
            p6.x + p6.w + p8 > p9.x &&
            p6.y < p9.y + p9.h + p8 &&
            p6.y + p6.h + p8 > p9.y
        ),
      B = [],
      e = [],
      T = [],
      O = [],
      p0 = [];
    for (const p6 of n) {
      const [p7, p8] = projectCity(p6, P),
        p9 = ((p7 - N.x) / N.w) * R.width,
        pp = ((p8 - N.y) / N.h) * R.height;
      if (p9 < -20 || pp < -20 || p9 > R.width + 20 || pp > R.height + 20) continue;
      p0.push({
        x: p6,
        px: p9,
        py: pp,
      });
    }
    p0.sort((left, po) => (po.x === g) - (left.x === g));
    for (const pE of p0) {
      const { x: po, px: pl, py: pD } = pE,
        pW = po.pop > 1000000,
        pJ = po.name.length * (pW ? 8 : 7) + 58,
        pP = pW ? 26 : 22,
        pn = {
          x: pl - 5,
          y: pD - 5,
          w: 10,
          h: 10,
        };
      let pS = null;
      if (T.length < 140 && !k(pn, B, 0))
        for (const [pj, pg] of [
          [pl + 8, pD - pP / 2],
          [pl - pJ - 8, pD - pP / 2],
          [pl - pJ / 2, pD - pP - 7],
          [pl - pJ / 2, pD + 7],
        ]) {
          const pm = {
            x: pj,
            y: pg,
            w: pJ,
            h: pP,
          };
          if (pj < 2 || pg < 2 || pj + pJ > R.width - 2 || pg + pP > R.height - 2) continue;
          if (!k(pm, B) && !k(pm, e, 1)) {
            pS = pm;
            break;
          }
        }
      if (po === g && !pS)
        pS = {
          x: pl + 8,
          y: pD - pP / 2,
          w: pJ,
          h: pP,
        };
      if (pS)
        (B.push(pS),
          e.push(pn),
          T.push({
            ...pE,
            box: pS,
            big: pW,
          }));
      else O.push(pE);
    }
    const p1 = (pX) => 'hsl(' + zoneHue(pX.tz) + ' 75% 58%)';
    let p2 = 0,
      p3 = 0;
    const p4 = (pX, pF, pU, pf, pi, ps) => {
      let pM = H[p2++];
      !pM && ((pM = h('span', {})), wmLabelsElement.appendChild(pM), H.push(pM));
      pM.hidden = false;
      pM.className = Array.isArray(pX) ? pX.filter(Boolean).join(' ') : pX;
      pM.style.left = pF + 'px';
      pM.style.top = pU + 'px';
      pM.style.background = pf;
      pM.title = pi || '';
      pM.onclick = ps || null;
      return pM;
    };
    let p5 = 0;
    for (const pX of O) {
      if (p5 > 400) break;
      if (
        k(
          {
            x: pX.px - 3,
            y: pX.py - 3,
            w: 6,
            h: 6,
          },
          B,
          0
        )
      )
        continue;
      p5++;
      p4('cm-dot small', pX.px, pX.py, p1(pX.x), pX.x.name + ' — ' + timeIn(pX.x.tz), () => Z(pX.x));
    }
    for (const { x: pF, px: pU, py: pf, big: pi } of T) {
      const ps = pF === g;
      p4(['cm-dot', pi && 'big', ps && 'sel'], pU, pf, p1(pF), '', null);
    }
    for (const { x: pM, box: box, big: pu } of T) {
      const pq = pM === g;
      let pH = Q[p3++];
      !pH &&
        ((pH = h(
          'span',
          {
            class: 'cm-label',
          },
          h('span', {
            class: 'ellipsis',
          }),
          h('b', {
            class: 'mono',
          })
        )),
        wmLabelsElement.appendChild(pH),
        Q.push(pH));
      pH.hidden = false;
      pH.className = ['cm-label', pu && 'big', pq && 'sel'].filter(Boolean).join(' ');
      pH.style.left = box.x + 'px';
      pH.style.top = box.y + 'px';
      pH.style.setProperty('--zc', p1(pM));
      pH.onclick = () => Z(pM);
      pH.firstChild.textContent = pM.name;
      const pc = pH.lastChild;
      pc.textContent = timeIn(pM.tz);
      pc.dataset.tz = pM.tz;
    }
    for (let pQ = p2; pQ < H.length; pQ++) H[pQ].hidden = true;
    for (let pr = p3; pr < Q.length; pr++) Q[pr].hidden = true;
  }
  function K() {
    const R = j.toLowerCase(),
      N = n
        .filter(
          (k) =>
            !R ||
            k.name.toLowerCase().includes(R) ||
            k.en.toLowerCase().includes(R) ||
            k.prov.toLowerCase().includes(R)
        )
        .slice(0, 300);
    clear(
      cmListElement,
      N.map((k) =>
        h(
          'div',
          {
            class: ['cm-item', g === k && 'sel'],
            onClick: () => Z(k),
          },
          h('span', {
            class: 'color-dot',
            style: {
              background: 'hsl(' + zoneHue(k.tz) + ' 75% 58%)',
            },
          }),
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
              k.name
            ),
            h(
              'div',
              {
                class: 'tiny muted ellipsis',
              },
              [k.prov, k.pop ? (k.pop / 1000).toFixed(0) + ' тыс.' : ''].filter(Boolean).join(' · ')
            )
          ),
          h(
            'b',
            {
              class: 'mono',
              dataset: {
                tz: k.tz,
              },
            },
            timeIn(k.tz)
          ),
          iconBtn(
            'plus',
            'В мои часы',
            (event) => {
              event.stopPropagation();
              addClock(cityEntry(k));
            },
            'sm ghost'
          )
        )
      ),
      N.length
        ? null
        : h(
            'div',
            {
              class: 'muted small',
              style: {
                padding: '10px',
              },
            },
            n.length ? 'Ничего не найдено' : 'В базе нет городов этой страны'
          )
    );
  }
  function Z(R) {
    g = R;
    const [N, k] = projectCity(R, P),
      B = y.get();
    y.center(N, k, Math.min(B.w, (U.x2 - U.x1) / 3));
    K();
  }
  const Y = input({
    placeholder: 'Город или регион…',
    onInput: (R) => {
      j = R;
      K();
    },
  });
  clear(
    l,
    h(
      'div',
      {
        class: 'row mb wrap',
      },
      btn('Карта мира', {
        icon: 'arrow-left',
        cls: 'sm',
        onClick: J,
      }),
      h(
        'h2',
        {
          style: {
            margin: 0,
          },
        },
        W.n
      ),
      h(
        'span',
        {
          class: 'muted small',
        },
        n.length +
          ' ' +
          plural(n.length, 'город', 'города', 'городов') +
          ' · ' +
          S.length +
          ' ' +
          plural(S.length, 'часовой пояс', 'часовых пояса', 'часовых поясов')
      ),
      h('div', {
        class: 'grow',
      }),
      iconBtn('zoom-in', 'Приблизить', () => y.zoom(1.5)),
      iconBtn('zoom-out', 'Отдалить', () => y.zoom(1 / 1.5)),
      iconBtn('maximize', 'Вся страна', () => y.fit())
    ),
    I,
    h(
      'div',
      {
        class: 'cm-layout mt-s',
      },
      (wmStageElement.append(m, wmLabelsElement), wmStageElement),
      h(
        'div',
        {
          class: 'card cm-side',
        },
        Y,
        cmListElement
      )
    )
  );
  K();
  const G = fitHeight([wmStageElement, l.querySelector('.cm-side')]);
  requestAnimationFrame(() => y.fit());
  return {
    tick: () => tickTimes(l),
    destroy: G,
  };
}
function fitHeight(o, l = 0) {
  const D = () => {
    const top = o[0].getBoundingClientRect().top;
    if (!top) return;
    for (const J of o) J.style.height = Math.max(360, innerHeight - top - 24 - l) + 'px';
  };
  requestAnimationFrame(D);
  addEventListener('resize', D);
  return () => removeEventListener('resize', D);
}
function zoneGroups(o) {
  const date = new Date(),
    D = new Map();
  for (const W of o) {
    const J = offsetMin(W.tz, date);
    if (!D.has(J))
      D.set(J, {
        off: J,
        tz: W.tz,
        cities: [],
      });
    D.get(J).cities.push(W);
  }
  return [...D.values()].sort((left, right) => left.off - right.off);
}
const intersects = (o, l) => o.x1 < l.x2 && o.x2 > l.x1 && o.y1 < l.y2 && o.y2 > l.y1;
