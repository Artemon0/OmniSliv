const MONTHS = [
    'янв.',
    'февр.',
    'мар.',
    'апр.',
    'мая',
    'июн.',
    'июл.',
    'авг.',
    'сент.',
    'окт.',
    'нояб.',
    'дек.',
  ],
  WEEKDAYS = ['вс', 'пн', 'вт', 'ср', 'чт', 'пт', 'сб'];
let layer = null,
  mouse = null,
  raf = 0,
  pulse = 0;
export function bindChart(element, l) {
  element.__chart = l;
  element.classList.add('has-hover');
  install();
}
export function timeline(o = 60) {
  const l = {
    t: [],
    v: [],
    push(D, W = Date.now()) {
      l.t.push(W);
      l.v.push(D);
      while (l.t.length > o) {
        l.t.shift();
        l.v.shift();
      }
      return l;
    },
    col: (D) => (D === undefined ? l.v.slice() : l.v.map((W) => (W == null ? null : W[D]))),
  };
  return l;
}
const p2 = (o) => String(o).padStart(2, '0'),
  sameDay = (o, l) =>
    o.getFullYear() === l.getFullYear() && o.getMonth() === l.getMonth() && o.getDate() === l.getDate();
function fmtDate(o, l) {
  return (
    WEEKDAYS[o.getDay()] +
    ', ' +
    o.getDate() +
    ' ' +
    MONTHS[o.getMonth()] +
    (l ? ' ' + o.getFullYear() : '')
  );
}
function fmtWhen(o, l, D) {
  const date = new Date(o),
    date2 = new Date();
  if (l === 'date')
    return {
      main: fmtDate(date, date.getFullYear() !== date2.getFullYear() || D > 200 * 86400000),
      sub: '',
    };
  const z = D < 30 * 60000,
    P = p2(date.getHours()) + ':' + p2(date.getMinutes()) + (z ? ':' + p2(date.getSeconds()) : ''),
    n = sameDay(date, date2) ? 'сегодня' : fmtDate(date, date.getFullYear() !== date2.getFullYear()),
    S = Math.round((Date.now() - o) / 1000),
    j =
      S < 2 ? 'только что' : S < 90 ? S + ' с назад' : S < 5400 ? Math.round(S / 60) + ' мин назад' : '';
  return {
    main: P,
    sub: [n, j].filter(Boolean).join(' · '),
  };
}
const numRu = (o, l = 2) =>
  Number(o).toLocaleString('ru-RU', {
    maximumFractionDigits: l,
  });
function fmtDelta(o, l, D) {
  if (o == null || l == null) return null;
  const W = o - l,
    J = l !== 0 ? (W / Math.abs(l)) * 100 : null,
    z = W > 0 ? '+' : W < 0 ? '−' : '±',
    P = Math.abs(W),
    n = D.pp ? numRu(P, P < 10 ? 1 : 0) + ' п.п.' : (D.dfmt || D.fmt)(P),
    S = J == null || !isFinite(J) ? '' : ' (' + z + numRu(Math.abs(J), Math.abs(J) < 10 ? 2 : 1) + '%)';
  return {
    text: '' + z + n + S,
    dir: Math.sign(W),
  };
}
const prevValue = (o, l) => {
    for (let D = l - 1; D >= 0; D--) if (o[D] != null) return o[D];
    return null;
  },
  firstValue = (o) => {
    for (const l of o) if (l != null) return l;
    return null;
  };
function el(o, element = document.body) {
  const D = document.createElement('div');
  D.className = o;
  element.appendChild(D);
  return D;
}
function install() {
  if (layer) return;
  layer = {
    line: el('ch-line'),
    tip: el('ch-tip'),
    dots: [],
  };
  const o = () => {
      if (!raf) return;
      cancelAnimationFrame(raf.a);
      clearTimeout(raf.t);
      raf = 0;
      update();
    },
    l = () => {
      if (!raf)
        raf = {
          a: requestAnimationFrame(o),
          t: setTimeout(o, 50),
        };
    };
  document.addEventListener(
    'pointermove',
    (event) => {
      mouse = {
        x: event.clientX,
        y: event.clientY,
      };
      l();
    },
    {
      passive: true,
    }
  );
  document.addEventListener('scroll', l, {
    capture: true,
    passive: true,
  });
  document.documentElement.addEventListener('pointerleave', () => {
    mouse = null;
    hide();
  });
  window.addEventListener('blur', () => {
    mouse = null;
    hide();
  });
  document.addEventListener(
    'pointerdown',
    (event) => {
      if (event.pointerType !== 'mouse')
        mouse = {
          x: event.clientX,
          y: event.clientY,
        };
      l();
    },
    {
      passive: true,
    }
  );
}
function hide() {
  if (!layer) return;
  layer.line.classList.remove('on');
  layer.tip.classList.remove('on');
  for (const element of layer.dots) element.classList.remove('on');
  pulse && (clearInterval(pulse), (pulse = 0));
}
function update() {
  if (!mouse) return hide();
  const o = document.elementFromPoint(mouse.x, mouse.y),
    l = o?.closest?.('svg.spark.has-hover'),
    chart = l?.__chart;
  if (!chart || chart.n < 1) return hide();
  const W = l.getBoundingClientRect();
  if (!W.width || !W.height) return hide();
  const J = Math.min(1, Math.max(0, (mouse.x - W.left) / W.width)),
    z = chart.n > 1 ? Math.round(J * (chart.n - 1)) : 0,
    P = W.left + (chart.n > 1 ? z / (chart.n - 1) : 0.5) * W.width,
    n = W.height / chart.height,
    { line: line, tip: tip } = layer;
  line.style.left = Math.round(P) + 'px';
  line.style.top = W.top + 'px';
  line.style.height = W.height + 'px';
  line.classList.add('on');
  const g = chart.series.filter((m) => m.plot !== false);
  while (layer.dots.length < g.length) layer.dots.push(el('ch-dot'));
  layer.dots.forEach((element, x) => {
    const X = g[x],
      F = X?.ys[z];
    if (!X || F == null || X.raw[z] == null) return element.classList.remove('on');
    element.style.left = P + 'px';
    element.style.top = W.top + F * n + 'px';
    element.style.setProperty('--c', X.color);
    element.classList.add('on');
  });
  renderTip(chart, z);
  place(tip, W, P);
  if (!pulse) pulse = setInterval(update, 250);
}
function renderTip(o, l) {
  const tip = layer.tip;
  tip.textContent = '';
  const W = o.times?.[l];
  if (W != null) {
    const J = o.times.length > 1 ? Math.abs(o.times.at(-1) - o.times[0]) : 0;
    let z = o.timeMode || 'auto';
    if (z === 'auto')
      z = o.times.every((S) => {
        const date = new Date(S);
        return !date.getHours() && !date.getMinutes() && !date.getSeconds();
      })
        ? 'date'
        : 'time';
    const P = o.when ? o.when(W, l) : fmtWhen(W, z, J),
      n = el('ch-head', tip);
    el('ch-when', n).textContent = P.main;
    if (P.sub) el('ch-sub', n).textContent = P.sub;
  } else el('ch-head', tip).textContent = 'Точка ' + (l + 1) + ' из ' + o.n;
  for (const S of o.series) {
    const j = S.raw[l],
      g = el('ch-row', tip),
      element = el('ch-name', g),
      x = el('ch-sw', element);
    x.style.setProperty('--c', S.color);
    element.appendChild(document.createTextNode(S.label || 'Значение'));
    el('ch-val', g).textContent = j == null ? S.nullText || 'нет данных' : S.fmt(j);
    if (j == null || S.delta === false) continue;
    const X = [
      ['к пред.', l > 0 ? fmtDelta(j, prevValue(S.raw, l), S) : null],
      ['с начала', l > 0 ? fmtDelta(j, firstValue(S.raw), S) : null],
    ];
    for (const [F, U] of X) {
      if (!U) continue;
      const f = el('ch-delta', tip);
      el('ch-k', f).textContent = F;
      const element2 = el('ch-d', f);
      element2.textContent = U.text;
      if (o.signColors && U.dir) element2.classList.add(U.dir > 0 ? 'up' : 'down');
    }
  }
  tip.classList.add('on');
}
function place(o, l, D) {
  const offsetWidth = o.offsetWidth,
    offsetHeight = o.offsetHeight,
    clientWidth = document.documentElement.clientWidth,
    clientHeight = document.documentElement.clientHeight;
  let n = D - offsetWidth / 2;
  const S = offsetWidth <= l.width ? l.left : Math.max(6, l.right - offsetWidth),
    j = offsetWidth <= l.width ? l.right - offsetWidth : Math.min(clientWidth - offsetWidth - 6, l.left);
  n = Math.min(Math.max(n, Math.min(S, j)), Math.max(S, j));
  n = Math.min(Math.max(6, n), clientWidth - offsetWidth - 6);
  let g = l.top - offsetHeight - 8;
  if (g < 6) g = l.bottom + 8;
  if (g + offsetHeight > clientHeight - 6)
    g = Math.max(6, Math.min(l.top + 6, clientHeight - offsetHeight - 6));
  o.style.left = Math.round(n) + 'px';
  o.style.top = Math.round(g) + 'px';
}
