import { h, icon, keyOf, drawArrow } from './ui.js';
const P = await window.omni.invoke('overlay:init');
if (!P) window.omni.invoke('overlay:close');
const bg = document.getElementById('bg'),
  fg = document.getElementById('fg'),
  W = innerWidth,
  H = innerHeight,
  dpr = devicePixelRatio || 1;
for (const c of [bg, fg]) {
  c.width = Math.round(W * dpr);
  c.height = Math.round(H * dpr);
}
const bctx = bg.getContext('2d'),
  ctx = fg.getContext('2d');
ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
let shot = null,
  shotCanvas = null;
if (P?.image) {
  const { width, height, data } = P.image,
    src = data instanceof Uint8Array ? data : new Uint8Array(data),
    px = new Uint8ClampedArray(width * height * 4),
    al = src.byteOffset % 4 ? src.slice() : src,
    s32 = new Uint32Array(al.buffer, al.byteOffset, width * height),
    d32 = new Uint32Array(px.buffer);
  for (let i = 0; i < d32.length; i++) {
    const v = s32[i];
    d32[i] = 4278190080 | (v & 65280) | ((v & 255) << 16) | ((v >>> 16) & 255);
  }
  shot = {
    w: width,
    h: height,
    px: px,
  };
  shotCanvas = h('canvas', {
    width: width,
    height: height,
  });
  shotCanvas.getContext('2d').putImageData(new ImageData(px, width, height), 0, 0);
}
const sx = shot ? shot.w / W : dpr,
  sy = shot ? shot.h / H : dpr;
function drawBackground(o = true) {
  bctx.clearRect(0, 0, bg.width, bg.height);
  if (o && shotCanvas) bctx.drawImage(shotCanvas, 0, 0, bg.width, bg.height);
}
const pixel = (o, l) => {
    if (!shot) return [0, 0, 0];
    const D = Math.max(0, Math.min(shot.w - 1, Math.round(o))),
      J = Math.max(0, Math.min(shot.h - 1, Math.round(l))),
      z = (J * shot.w + D) * 4;
    return [shot.px[z], shot.px[z + 1], shot.px[z + 2]];
  },
  hex = ([o, l, D]) =>
    '#' +
    [o, l, D]
      .map((J) => J.toString(16).padStart(2, '0'))
      .join('')
      .toUpperCase(),
  close = () => window.omni.invoke('overlay:close'),
  hint = (o) =>
    document.body.appendChild(
      h(
        'div',
        {
          class: 'hint',
        },
        o
      )
    );
window.addEventListener('keydown', (event) => {
  if (event.key === 'Escape' && !document.querySelector('.txt-in')) close();
});
window.addEventListener('contextmenu', (event) => {
  event.preventDefault();
  if (P.mode !== 'marker') close();
});
let focusAsked = 0;
window.addEventListener('mousemove', () => {
  if (document.hasFocus() || Date.now() - focusAsked < 300) return;
  focusAsked = Date.now();
  window.omni.invoke('overlay:focus');
});
if (P.mode === 'picker') picker();
else {
  if (P.mode === 'ruler') ruler();
  else {
    if (P.mode === 'ocr' || P.mode === 'ocrlive') ocrRegion();
    else marker();
  }
}
window.omni.on('overlay:shown', () =>
  requestAnimationFrame(() => requestAnimationFrame(() => window.omni.invoke('overlay:painted')))
);
setTimeout(() => window.omni.invoke('overlay:ready'), 0);
function picker() {
  drawBackground();
  const lensElement = document.getElementById('lens'),
    canvas = lensElement.querySelector('canvas'),
    D = canvas.getContext('2d'),
    swElement = lensElement.querySelector('.sw'),
    txtElement = lensElement.querySelector('.txt');
  let n = 11,
    S = P.cursor?.x ?? W / 2,
    j = P.cursor?.y ?? H / 2;
  lensElement.style.display = P.cursor ? 'flex' : 'none';
  if (P.active)
    hint(
      'Клик — копировать HEX · Shift+клик — RGB · колесо — масштаб · стрелки — точная наводка · Esc — выход'
    );
  const g = () => {
    const x = S * sx,
      X = j * sy,
      F = n | 1,
      U = canvas.width / F;
    D.imageSmoothingEnabled = false;
    D.clearRect(0, 0, canvas.width, canvas.height);
    for (let q = 0; q < F; q++)
      for (let y = 0; y < F; y++) {
        const Q = pixel(x - (F >> 1) + q, X - (F >> 1) + y);
        D.fillStyle = 'rgb(' + Q[0] + ',' + Q[1] + ',' + Q[2] + ')';
        D.fillRect(q * U, y * U, Math.ceil(U), Math.ceil(U));
      }
    D.strokeStyle = 'rgba(255,255,255,.9)';
    D.lineWidth = 2;
    D.strokeRect((F >> 1) * U, (F >> 1) * U, U, U);
    D.strokeStyle = 'rgba(0,0,0,.6)';
    D.lineWidth = 1;
    D.strokeRect((F >> 1) * U - 1, (F >> 1) * U - 1, U + 2, U + 2);
    const f = pixel(x, X);
    swElement.style.background = hex(f);
    txtElement.textContent =
      hex(f) + '  rgb(' + f.join(', ') + ')  ' + Math.round(x) + ',' + Math.round(X);
    const s = lensElement.offsetWidth || 190,
      M = lensElement.offsetHeight || 210;
    let I = S + 24,
      u = j + 24;
    if (I + s > W) I = S - s - 24;
    if (u + M > H) u = j - M - 24;
    I = Math.max(4, Math.min(W - s - 4, I));
    u = Math.max(4, Math.min(H - M - 4, u));
    lensElement.style.left = I + 'px';
    lensElement.style.top = u + 'px';
  };
  window.addEventListener('mousemove', (event) => {
    S = event.clientX;
    j = event.clientY;
    lensElement.style.display = 'flex';
    g();
  });
  document.addEventListener('mouseleave', () => {
    lensElement.style.display = 'none';
  });
  window.addEventListener('wheel', (event) => {
    n = Math.max(5, Math.min(41, n + (event.deltaY > 0 ? 2 : -2)));
    g();
  });
  window.addEventListener('keydown', (event) => {
    const X = event.shiftKey ? 10 : 1;
    if (event.key === 'ArrowLeft') S -= X / sx;
    else {
      if (event.key === 'ArrowRight') S += X / sx;
      else {
        if (event.key === 'ArrowUp') j -= X / sy;
        else {
          if (event.key === 'ArrowDown') j += X / sy;
          else {
            if (event.key === 'Enter') return m(event.shiftKey);
            else return;
          }
        }
      }
    }
    g();
  });
  window.addEventListener('click', (event) => m(event.shiftKey));
  g();
  async function m(x) {
    const X = pixel(S * sx, j * sy),
      F = x ? 'rgb' : P.picker?.format || 'hex',
      [U, f, M] = X;
    let I = hex(X);
    if (F === 'rgb') I = 'rgb(' + U + ', ' + f + ', ' + M + ')';
    if (F === 'hsl') {
      const u = Math.max(U, f, M) / 255,
        q = Math.min(U, f, M) / 255,
        y = (u + q) / 2;
      let Q = 0,
        K = 0;
      if (u !== q) {
        const Z = u - q;
        K = y > 0.5 ? Z / (2 - u - q) : Z / (u + q);
        const Y = U / 255,
          t = f / 255,
          A = M / 255;
        Q = (u === Y ? (t - A) / Z + (t < A ? 6 : 0) : u === t ? (A - Y) / Z + 2 : (Y - t) / Z + 4) * 60;
      }
      I = 'hsl(' + Math.round(Q) + ', ' + Math.round(K * 100) + '%, ' + Math.round(y * 100) + '%)';
    }
    await window.omni.invoke('clipboard:write', I);
    window.omni.invoke('overlay:picked', hex(X));
    close();
  }
}
function ruler() {
  drawBackground();
  let o = 18,
    l = 'auto',
    D = null,
    J = '',
    z = P.cursor?.x ?? null,
    n = P.cursor?.y ?? null;
  if (P.active)
    hint(
      'Наведите — поиск краёв · зажмите и тяните — прямоугольник · колесо — чувствительность · C — копировать размер · Esc — выход'
    );
  const S = (X, F) => Math.abs(X[0] - F[0]) + Math.abs(X[1] - F[1]) + Math.abs(X[2] - F[2]),
    j = (X, F, U, f) => {
      const s = pixel(X, F);
      let M = 0,
        I = X,
        u = F;
      while (true) {
        I += U;
        u += f;
        if (I < 0 || u < 0 || I >= (shot?.w || 0) || u >= (shot?.h || 0)) break;
        if (S(pixel(I, u), s) > o) break;
        M++;
      }
      return M;
    },
    g = (X, F, U) => {
      ctx.font = '600 12px Segoe UI';
      const f = ctx.measureText(X).width + 12;
      ctx.fillStyle = 'rgba(15,17,23,.92)';
      ctx.beginPath();
      ctx.roundRect(F - f / 2, U - 11, f, 22, 6);
      ctx.fill();
      ctx.fillStyle = '#fff';
      ctx.textAlign = 'center';
      ctx.textBaseline = 'middle';
      ctx.fillText(X, F, U + 1);
    },
    m = (X, F, U, f) => {
      ctx.strokeStyle = '#ff3b8d';
      ctx.lineWidth = 1;
      ctx.beginPath();
      ctx.moveTo(X, F);
      ctx.lineTo(U, f);
      ctx.stroke();
    };
  function x() {
    ctx.clearRect(0, 0, W, H);
    if (z == null) return;
    if (D) {
      const t = Math.min(D.x, z),
        A = Math.min(D.y, n),
        V = Math.abs(z - D.x),
        a = Math.abs(n - D.y);
      ctx.fillStyle = 'rgba(124,92,255,.15)';
      ctx.fillRect(t, A, V, a);
      ctx.strokeStyle = '#7c5cff';
      ctx.lineWidth = 1;
      ctx.strokeRect(t + 0.5, A + 0.5, V, a);
      const C = Math.round(V * sx),
        L = Math.round(a * sy);
      J = C + ' × ' + L;
      g(C + ' × ' + L + ' px', t + V / 2, A + a + 18 > H ? A - 16 : A + a + 16);
      return;
    }
    const X = Math.round(z * sx),
      F = Math.round(n * sy),
      U = j(X, F, -1, 0),
      f = j(X, F, 1, 0),
      s = j(X, F, 0, -1),
      M = j(X, F, 0, 1),
      I = (R, N) => R / N,
      q = z - I(U, sx),
      Q = z + I(f + 1, sx),
      K = n - I(s, sy),
      Z = n + I(M + 1, sy);
    m(q, n + 0.5, Q, n + 0.5);
    m(z + 0.5, K, z + 0.5, Z);
    for (const [R, N, k, B] of [
      [q, n - 4, q, n + 4],
      [Q, n - 4, Q, n + 4],
      [z - 4, K, z + 4, K],
      [z - 4, Z, z + 4, Z],
    ])
      m(R, N, k, B);
    const Y = U + f + 1,
      G = s + M + 1;
    J = Y + ' × ' + G;
    g(Y + ' × ' + G, z + 50, n - 18);
  }
  window.addEventListener('mousemove', (event) => {
    z = event.clientX;
    n = event.clientY;
    x();
  });
  window.addEventListener('mousedown', (event) => {
    event.button === 0 &&
      ((D = {
        x: event.clientX,
        y: event.clientY,
      }),
      x());
  });
  window.addEventListener('mouseup', () => {
    if (D && Math.abs(z - D.x) < 3 && Math.abs(n - D.y) < 3) D = null;
    x();
    D = null;
  });
  window.addEventListener('wheel', (event) => {
    o = Math.max(0, Math.min(200, o + (event.deltaY > 0 ? 6 : -6)));
    x();
  });
  document.addEventListener('mouseleave', () => {
    z = null;
    D = null;
    x();
  });
  window.addEventListener('keydown', (event) => {
    if (keyOf(event) === 'c') window.omni.invoke('clipboard:write', J);
  });
  x();
}
function ocrRegion() {
  drawBackground();
  let o = null,
    l = P.cursor?.x ?? null,
    D = P.cursor?.y ?? null;
  if (P.active)
    hint(
      P.mode === 'ocrlive'
        ? 'Выделите область, которую переводить постоянно (субтитры, чат игры) · Esc — отмена'
        : 'Выделите текст для перевода · Esc — отмена'
    );
  function J() {
    ctx.clearRect(0, 0, W, H);
    ctx.fillStyle = 'rgba(8,10,16,.45)';
    if (!o) {
      ctx.fillRect(0, 0, W, H);
      return;
    }
    const z = Math.min(o.x, l),
      n = Math.min(o.y, D),
      S = Math.abs(l - o.x),
      j = Math.abs(D - o.y);
    ctx.fillRect(0, 0, W, n);
    ctx.fillRect(0, n + j, W, H - n - j);
    ctx.fillRect(0, n, z, j);
    ctx.fillRect(z + S, n, W - z - S, j);
    ctx.strokeStyle = '#7c5cff';
    ctx.lineWidth = 2;
    ctx.strokeRect(z, n, S, j);
  }
  window.addEventListener('mousemove', (event) => {
    l = event.clientX;
    D = event.clientY;
    if (o) J();
  });
  window.addEventListener('mousedown', (event) => {
    event.button === 0 &&
      ((o = {
        x: event.clientX,
        y: event.clientY,
      }),
      (l = event.clientX),
      (D = event.clientY),
      J());
  });
  window.addEventListener('mouseup', (event) => {
    if (!o || event.button !== 0) return;
    const n = Math.min(o.x, l),
      S = Math.min(o.y, D),
      j = Math.abs(l - o.x),
      g = Math.abs(D - o.y);
    o = null;
    if (j < 8 || g < 8) {
      J();
      return;
    }
    window.omni.invoke('overlay:region', {
      x: P.bounds.x + n,
      y: P.bounds.y + S,
      width: j,
      height: g,
      live: P.mode === 'ocrlive',
    });
  });
  J();
}
function marker() {
  let o = !!shotCanvas;
  drawBackground(o);
  const l = ['#ff3b30', '#ff9500', '#ffcc00', '#34c759', '#00c7be', '#0a84ff', '#bf5af2', '#ffffff'];
  let D = 'pen',
    J = l[0],
    z = 4,
    n = [],
    S = null;
  const j = h('div', {
    class: 'frame',
  });
  document.body.appendChild(j);
  const mkBarElement = h('div', {
    class: 'mk-bar',
  });
  document.body.appendChild(mkBarElement);
  const m = () =>
    window.omni.invoke('overlay:sync', {
      tool: D,
      color: J,
      width: z,
      frozen: o,
    });
  window.omni.on('overlay:sync', (V) => {
    ({ tool: D, color: J, width: z } = V);
    V.frozen !== o && shotCanvas && ((o = V.frozen), drawBackground(o));
    X(false);
  });
  const x = [
    ['pen', 'pen-line', 'Перо (P)'],
    ['hl', 'highlighter', 'Маркер (H)'],
    ['arrow', 'move-up-right', 'Стрелка (A)'],
    ['rect', 'square', 'Прямоугольник (R)'],
    ['ellipse', 'circle', 'Эллипс (O)'],
    ['text', 'type', 'Текст (T)'],
    ['eraser', 'eraser', 'Ластик (E)'],
  ];
  function X(V = true) {
    if (V) m();
    mkBarElement.replaceChildren(
      ...x.map(([a, d, C]) =>
        h(
          'button',
          {
            class: D === a ? 'active' : '',
            title: C,
            onClick: () => {
              D = a;
              X();
            },
          },
          icon(d)
        )
      ),
      h('div', {
        class: 'sep',
      }),
      ...l.map((a) =>
        h('span', {
          class: ['c', a === J && 'active'],
          style: {
            background: a,
          },
          onClick: () => {
            J = a;
            X();
          },
        })
      ),
      h('div', {
        class: 'sep',
      }),
      h(
        'button',
        {
          title: 'Толще ]',
          onClick: () => {
            z = Math.min(30, z + 2);
            m();
          },
        },
        icon('plus')
      ),
      h(
        'button',
        {
          title: 'Тоньше [',
          onClick: () => {
            z = Math.max(1, z - 2);
            m();
          },
        },
        icon('minus')
      ),
      h('div', {
        class: 'sep',
      }),
      shotCanvas
        ? h(
            'button',
            {
              class: o ? 'active' : '',
              title: o
                ? 'Экран заморожен (F) — нажмите для рисования поверх живого экрана'
                : 'Заморозить экран (F)',
              onClick: F,
            },
            icon(o ? 'snowflake' : 'monitor-play')
          )
        : null,
      h(
        'button',
        {
          title: 'Отменить (Ctrl+Z)',
          onClick: () => {
            n.pop();
            r();
          },
        },
        icon('undo-2')
      ),
      h(
        'button',
        {
          title: 'Очистить (Del)',
          onClick: () => {
            n = [];
            r();
          },
        },
        icon('trash-2')
      ),
      h(
        'button',
        {
          title: 'Копировать снимок (Ctrl+C)',
          onClick: () => A(false),
        },
        icon('copy')
      ),
      h(
        'button',
        {
          title: 'Сохранить снимок (Ctrl+S)',
          onClick: () => A(true),
        },
        icon('save')
      ),
      h(
        'button',
        {
          title: 'Выйти (Esc)',
          onClick: close,
        },
        icon('x')
      )
    );
  }
  function F() {
    o = !o;
    drawBackground(o);
    X();
  }
  function U(V, a) {
    V.save();
    V.strokeStyle = a.c;
    V.fillStyle = a.c;
    V.lineWidth = a.w;
    V.lineCap = 'round';
    V.lineJoin = 'round';
    a.t === 'hl' && ((V.globalAlpha = 0.35), (V.lineWidth = a.w * 4), (V.lineCap = 'square'));
    if (a.t === 'pen' || a.t === 'hl') {
      const pts = a.pts;
      V.beginPath();
      if (pts.length === 1) (V.arc(pts[0][0], pts[0][1], V.lineWidth / 2, 0, Math.PI * 2), V.fill());
      else {
        V.moveTo(pts[0][0], pts[0][1]);
        for (let C = 1; C < pts.length - 1; C++)
          V.quadraticCurveTo(
            pts[C][0],
            pts[C][1],
            (pts[C][0] + pts[C + 1][0]) / 2,
            (pts[C][1] + pts[C + 1][1]) / 2
          );
        V.lineTo(pts[pts.length - 1][0], pts[pts.length - 1][1]);
        V.stroke();
      }
    } else {
      if (a.t === 'arrow') drawArrow(V, a.x1, a.y1, a.x2, a.y2, a.w);
      else {
        if (a.t === 'rect') V.strokeRect(a.x1, a.y1, a.x2 - a.x1, a.y2 - a.y1);
        else {
          if (a.t === 'ellipse')
            (V.beginPath(),
              V.ellipse(
                (a.x1 + a.x2) / 2,
                (a.y1 + a.y2) / 2,
                Math.abs(a.x2 - a.x1) / 2,
                Math.abs(a.y2 - a.y1) / 2,
                0,
                0,
                Math.PI * 2
              ),
              V.stroke());
          else
            a.t === 'text' &&
              ((V.font = '600 ' + (12 + a.w * 3) + 'px Segoe UI, sans-serif'),
              (V.textBaseline = 'top'),
              (V.lineWidth = 4),
              (V.strokeStyle = 'rgba(0,0,0,.6)'),
              a.text.split('\n').forEach((L, w) => {
                V.strokeText(L, a.x, a.y + w * (16 + a.w * 3));
                V.fillText(L, a.x, a.y + w * (16 + a.w * 3));
              }));
        }
      }
    }
    V.restore();
  }
  const canvas = h('canvas', {
    width: fg.width,
    height: fg.height,
    style: {
      position: 'fixed',
      inset: '0',
      width: '100vw',
      height: '100vh',
      pointerEvents: 'none',
    },
  });
  fg.after(canvas);
  const s = canvas.getContext('2d');
  s.setTransform(dpr, 0, 0, dpr, 0, 0);
  let M = false,
    I = null;
  const u = (V, a, d) => {
    const C =
      V.bb ||
      (V.bb = {
        x1: a,
        y1: d,
        x2: a,
        y2: d,
      });
    C.x1 = Math.min(C.x1, a);
    C.y1 = Math.min(C.y1, d);
    C.x2 = Math.max(C.x2, a);
    C.y2 = Math.max(C.y2, d);
  };
  function q(V) {
    const a = (V.t === 'hl' ? V.w * 4 : V.w) + (V.t === 'arrow' ? 14 + V.w * 3 : 0) + 4,
      d = V.pts
        ? V.bb
        : {
            x1: Math.min(V.x1, V.x2),
            y1: Math.min(V.y1, V.y2),
            x2: Math.max(V.x1, V.x2),
            y2: Math.max(V.y1, V.y2),
          };
    return {
      x: d.x1 - a,
      y: d.y1 - a,
      w: d.x2 - d.x1 + a * 2,
      h: d.y2 - d.y1 + a * 2,
    };
  }
  function y() {
    M = false;
    if (I) s.clearRect(I.x, I.y, I.w, I.h);
    I = null;
    S && S.t !== 'eraser' && (U(s, S), (I = q(S)));
  }
  const Q = () => {
    !M && ((M = true), requestAnimationFrame(y));
  };
  function r() {
    ctx.clearRect(0, 0, W, H);
    for (const V of n) U(ctx, V);
    y();
  }
  function K(V) {
    n.push(V);
    U(ctx, V);
  }
  const Z = (V, a, d) => {
      const C = V.pts || [
        [V.x1, V.y1],
        [V.x2, V.y2],
        [V.x, V.y],
      ];
      return C.some((L) => L && L[0] !== undefined && Math.hypot(L[0] - a, L[1] - d) < 14 + V.w);
    },
    Y = (V, a) => {
      const length = n.length;
      n = n.filter((C) => !Z(C, V, a));
      if (n.length !== length) r();
    };
  fg.addEventListener('pointerdown', (event) => {
    if (event.button !== 0) return;
    const clientX = event.clientX,
      clientY = event.clientY;
    if (D === 'text') return t(clientX, clientY);
    fg.setPointerCapture(event.pointerId);
    if (D === 'eraser') {
      S = {
        t: 'eraser',
      };
      Y(clientX, clientY);
      return;
    }
    S =
      D === 'pen' || D === 'hl'
        ? {
            t: D,
            c: J,
            w: z,
            pts: [[clientX, clientY]],
          }
        : {
            t: D,
            c: J,
            w: z,
            x1: clientX,
            y1: clientY,
            x2: clientX,
            y2: clientY,
          };
    if (S.pts) u(S, clientX, clientY);
    Q();
  });
  fg.addEventListener('pointermove', (event) => {
    if (!S) return;
    const a = event.getCoalescedEvents?.() || [];
    for (const d of a.length ? a : [event]) {
      const clientX = d.clientX,
        clientY = d.clientY;
      if (S.t === 'eraser') Y(clientX, clientY);
      else {
        if (S.pts) {
          const w = S.pts[S.pts.length - 1];
          Math.hypot(clientX - w[0], clientY - w[1]) >= 0.75 &&
            (S.pts.push([clientX, clientY]), u(S, clientX, clientY));
        } else ((S.x2 = clientX), (S.y2 = clientY));
      }
    }
    Q();
  });
  const G = () => {
    if (S && S.t !== 'eraser') K(S);
    S = null;
    y();
  };
  fg.addEventListener('pointerup', G);
  fg.addEventListener('pointercancel', G);
  function t(V, a) {
    const txtInElement = h('div', {
      class: 'txt-in',
      contentEditable: 'true',
      style: {
        left: V + 'px',
        top: a + 'px',
        color: J,
        fontSize: 12 + z * 3 + 'px',
      },
    });
    document.body.appendChild(txtInElement);
    setTimeout(() => txtInElement.focus());
    const C = () => {
      const L = txtInElement.innerText.trim();
      txtInElement.remove();
      L &&
        (n.push({
          t: 'text',
          c: J,
          w: z,
          x: V + 6,
          y: a + 2,
          text: L,
        }),
        r());
    };
    txtInElement.addEventListener('blur', C);
    txtInElement.addEventListener('keydown', (event) => {
      event.key === 'Escape' &&
        ((txtInElement.innerText = ''), txtInElement.blur(), event.stopPropagation());
      event.key === 'Enter' && !event.shiftKey && (event.preventDefault(), txtInElement.blur());
    });
  }
  async function A(V) {
    const canvas2 = h('canvas', {
        width: shot ? shot.w : Math.round(W * dpr),
        height: shot ? shot.h : Math.round(H * dpr),
      }),
      d = canvas2.getContext('2d');
    if (o && shotCanvas) d.drawImage(shotCanvas, 0, 0);
    d.scale(canvas2.width / W, canvas2.height / H);
    for (const L of n) U(d, L);
    const C = canvas2.toDataURL('image/png');
    if (V) await window.omni.invoke('overlay:save', C);
    else await window.omni.invoke('clipboard:image', C);
    j.style.borderColor = '#22c55e';
    setTimeout(() => (j.style.borderColor = ''), 600);
  }
  window.addEventListener('keydown', (event) => {
    if (document.querySelector('.txt-in')) return;
    const a = event.key === 'Delete' ? 'delete' : keyOf(event),
      d = {
        p: 'pen',
        h: 'hl',
        a: 'arrow',
        r: 'rect',
        o: 'ellipse',
        t: 'text',
        e: 'eraser',
      };
    if (event.ctrlKey && a === 'z') (n.pop(), r());
    else {
      if (event.ctrlKey && a === 's') (event.preventDefault(), A(true));
      else {
        if (event.ctrlKey && a === 'c') A(false);
        else {
          if (a === 'delete') ((n = []), r());
          else {
            if (a === 'f' && shotCanvas) F();
            else {
              if (a === '[') ((z = Math.max(1, z - 2)), m());
              else {
                if (a === ']') ((z = Math.min(30, z + 2)), m());
                else {
                  if (/^[1-8]$/.test(a)) ((J = l[+a - 1]), X());
                  else d[a] && !event.ctrlKey && ((D = d[a]), X());
                }
              }
            }
          }
        }
      }
    }
  });
  X(false);
}
