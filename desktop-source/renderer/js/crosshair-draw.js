export const DEFAULTS = {
  color: '#00ff6a',
  opacity: 1,
  scale: 1,
  rotation: 0,
  arms: {
    on: true,
    length: 6,
    thickness: 2,
    gap: 3,
    top: true,
    bottom: true,
    left: true,
    right: true,
    diagonal: false,
    color: '',
  },
  dot: {
    on: false,
    size: 2,
    shape: 'square',
    color: '',
  },
  ring: {
    on: false,
    radius: 10,
    thickness: 1.5,
    segments: 0,
    segGap: 30,
    color: '',
  },
  box: {
    on: false,
    size: 12,
    thickness: 1,
    filled: false,
    diamond: false,
    corners: false,
    color: '',
  },
  tri: {
    on: false,
    size: 10,
    thickness: 1.5,
    filled: false,
    down: false,
    open: false,
    color: '',
  },
  outline: {
    on: true,
    thickness: 1,
    color: '#000000',
    opacity: 0.85,
  },
  glow: {
    on: false,
    size: 8,
    color: '',
    strength: 1,
  },
  anim: {
    spin: 0,
    pulse: 0,
    breathe: 0,
    blink: false,
    rainbow: 0,
    spread: 0,
    speed: 1,
  },
};
const PARTS = ['arms', 'dot', 'ring', 'box', 'tri', 'outline', 'glow', 'anim'],
  off = {
    arms: {
      on: false,
    },
  };
export function normalize(o) {
  const l = o && typeof o === 'object' ? o : {},
    D = {
      ...DEFAULTS,
      ...l,
    };
  for (const W of PARTS)
    D[W] = {
      ...DEFAULTS[W],
      ...(l[W] && typeof l[W] === 'object' ? l[W] : {}),
    };
  return D;
}
export const PRESETS = [
  ['Классический', {}],
  [
    'Точка',
    {
      ...off,
      color: '#ff3b3b',
      dot: {
        on: true,
        size: 4,
        shape: 'circle',
      },
    },
  ],
  [
    'Крест',
    {
      color: '#ffffff',
      arms: {
        length: 8,
        thickness: 1,
        gap: 0,
      },
      outline: {
        on: true,
        thickness: 1,
        opacity: 0.9,
      },
    },
  ],
  [
    'Крест с точкой',
    {
      color: '#00e5ff',
      arms: {
        length: 5,
        thickness: 1,
        gap: 4,
      },
      dot: {
        on: true,
        size: 1,
      },
    },
  ],
  [
    'Буква T',
    {
      color: '#ffe600',
      arms: {
        length: 7,
        thickness: 2,
        gap: 3,
        top: false,
      },
    },
  ],
  [
    'Крестик X',
    {
      color: '#ff4fd8',
      arms: {
        length: 6,
        thickness: 2,
        gap: 3,
        diagonal: true,
      },
    },
  ],
  [
    'Круг с точкой',
    {
      ...off,
      color: '#00ff6a',
      ring: {
        on: true,
        radius: 10,
        thickness: 1.5,
      },
      dot: {
        on: true,
        size: 2,
        shape: 'circle',
      },
    },
  ],
  [
    'Кольцо из долей',
    {
      ...off,
      color: '#ffffff',
      ring: {
        on: true,
        radius: 12,
        thickness: 2,
        segments: 4,
        segGap: 40,
      },
      dot: {
        on: true,
        size: 2,
      },
    },
  ],
  [
    'Квадрат',
    {
      ...off,
      color: '#00ff6a',
      box: {
        on: true,
        size: 12,
        thickness: 1,
      },
      dot: {
        on: true,
        size: 2,
      },
    },
  ],
  [
    'Уголки',
    {
      ...off,
      color: '#ffffff',
      box: {
        on: true,
        size: 22,
        thickness: 2,
        corners: true,
      },
      dot: {
        on: true,
        size: 2,
      },
    },
  ],
  [
    'Ромб',
    {
      ...off,
      color: '#ffb020',
      box: {
        on: true,
        size: 10,
        thickness: 1,
        diamond: true,
      },
    },
  ],
  [
    'Треугольник',
    {
      ...off,
      color: '#00ff6a',
      tri: {
        on: true,
        size: 10,
        thickness: 1.5,
      },
    },
  ],
  [
    'Шеврон',
    {
      ...off,
      color: '#ff3b3b',
      tri: {
        on: true,
        size: 9,
        thickness: 2,
        open: true,
      },
      dot: {
        on: true,
        size: 2,
        shape: 'circle',
      },
    },
  ],
  [
    'Снайпер',
    {
      color: '#ffffff',
      arms: {
        length: 40,
        thickness: 1,
        gap: 10,
      },
      ring: {
        on: true,
        radius: 26,
        thickness: 1,
      },
      dot: {
        on: true,
        size: 2,
        shape: 'circle',
        color: '#ff3b3b',
      },
      outline: {
        on: true,
        thickness: 1,
        opacity: 0.6,
      },
    },
  ],
  [
    'Динамичный',
    {
      color: '#7cff00',
      arms: {
        length: 6,
        thickness: 2,
        gap: 4,
      },
      anim: {
        spread: 4,
        speed: 1.2,
      },
    },
  ],
  [
    'Пульс',
    {
      ...off,
      color: '#ff2d55',
      dot: {
        on: true,
        size: 3,
        shape: 'circle',
      },
      ring: {
        on: true,
        radius: 9,
        thickness: 1.5,
      },
      glow: {
        on: true,
        size: 10,
      },
      anim: {
        pulse: 18,
        speed: 1.4,
      },
    },
  ],
  [
    'Радужный спиннер',
    {
      ...off,
      color: '#ff0000',
      ring: {
        on: true,
        radius: 11,
        thickness: 2.5,
        segments: 3,
        segGap: 50,
      },
      dot: {
        on: true,
        size: 2,
        shape: 'circle',
      },
      anim: {
        spin: 200,
        rainbow: 120,
      },
    },
  ],
  [
    'Неон',
    {
      color: '#00f0ff',
      arms: {
        length: 7,
        thickness: 2,
        gap: 4,
      },
      dot: {
        on: true,
        size: 2,
      },
      outline: {
        on: false,
      },
      glow: {
        on: true,
        size: 12,
        strength: 2,
      },
    },
  ],
];
export const presetStyle = (o) => {
  const [, l] = PRESETS[o] || PRESETS[0],
    D = normalize({}),
    W = {
      ...D,
      ...l,
    };
  for (const J of PARTS)
    W[J] = {
      ...D[J],
      ...(l[J] || {}),
    };
  return W;
};
export function isAnimated(o) {
  const anim = normalize(o).anim;
  return !!(anim.spin || anim.pulse || anim.breathe || anim.blink || anim.rainbow || anim.spread);
}
export function extent(o) {
  const l = normalize(o),
    D = l.scale * (1 + Math.abs(l.anim.pulse) / 100);
  let W = 0;
  if (l.arms.on)
    W = Math.max(
      W,
      (Math.max(0, l.arms.gap + l.anim.spread) + l.arms.length + l.arms.thickness) * D * Math.SQRT2
    );
  if (l.dot.on) W = Math.max(W, l.dot.size * D * Math.SQRT2);
  if (l.ring.on) W = Math.max(W, (l.ring.radius + l.ring.thickness) * D);
  if (l.box.on) W = Math.max(W, (l.box.size / 2 + l.box.thickness) * D * Math.SQRT2);
  if (l.tri.on) W = Math.max(W, (l.tri.size + l.tri.thickness * 2) * D);
  const J = (l.outline.on ? l.outline.thickness : 0) + (l.glow.on ? l.glow.size * 2 : 0) + 3;
  return Math.ceil(W + J);
}
function hexToRgb(o) {
  let l = String(o || '').replace('#', '');
  if (l.length === 3)
    l = l
      .split('')
      .map((W) => W + W)
      .join('');
  const D = parseInt(l.slice(0, 6), 16);
  return Number.isNaN(D) ? [255, 255, 255] : [(D >> 16) & 255, (D >> 8) & 255, D & 255];
}
function rgbToHsl([o, D, W]) {
  o /= 255;
  D /= 255;
  W /= 255;
  const J = Math.max(o, D, W),
    z = Math.min(o, D, W),
    P = (J + z) / 2;
  if (J === z) return [0, 0, P];
  const n = J - z,
    S = P > 0.5 ? n / (2 - J - z) : n / (J + z),
    j = J === o ? (D - W) / n + (D < W ? 6 : 0) : J === D ? (W - o) / n + 2 : (o - D) / n + 4;
  return [j * 60, S, P];
}
const withHue = (o, D) => {
    if (!D) return o;
    let [W, J, z] = rgbToHsl(hexToRgb(o));
    J < 0.15 && ((J = 1), (z = 0.55));
    return 'hsl(' + ((W + D) % 360) + ' ' + Math.round(J * 100) + '% ' + Math.round(z * 100) + '%)';
  },
  rgba = (o, l) => {
    const [D, W, J] = hexToRgb(o);
    return 'rgba(' + D + ',' + W + ',' + J + ',' + l + ')';
  },
  snap = (o) => Math.round(-o / 2 + 0.5) - 0.5,
  px = (o) => Math.max(1, Math.round(o));
function armsPath(o, l, D) {
  const W = px(o.thickness * l),
    J = Math.round(o.length * l),
    z = Math.round(o.gap * l + D),
    P = snap(W),
    n = P + W,
    S = new Path2D();
  if (J <= 0) return S;
  if (o.right) S.rect(n + z, P, J, W);
  if (o.left) S.rect(P - z - J, P, J, W);
  if (o.top) S.rect(P, P - z - J, W, J);
  if (o.bottom) S.rect(P, n + z, W, J);
  return S;
}
function dotPath(o, l) {
  const D = new Path2D(),
    W = o.shape === 'square' ? px(o.size * l) : Math.max(1, o.size * l);
  if (o.shape === 'circle') D.arc(0, 0, W / 2, 0, Math.PI * 2);
  else {
    if (o.shape === 'diamond') {
      const J = W / Math.SQRT2;
      D.moveTo(0, -J);
      D.lineTo(J, 0);
      D.lineTo(0, J);
      D.lineTo(-J, 0);
      D.closePath();
    } else {
      const z = snap(W);
      D.rect(z, z, W, W);
    }
  }
  return D;
}
function ringPath(o, l) {
  const D = new Path2D(),
    W = Math.max(1, o.radius * l),
    J = Math.max(0, Math.round(o.segments));
  if (!J) return (D.arc(0, 0, W, 0, Math.PI * 2), D);
  const z = (Math.PI * 2) / J,
    P = Math.min(z * 0.9, (o.segGap * Math.PI) / 180);
  for (let S = 0; S < J; S++) {
    const j = -Math.PI / 2 + S * z + P / 2;
    D.moveTo(W * Math.cos(j), W * Math.sin(j));
    D.arc(0, 0, W, j, j + z - P);
  }
  return D;
}
function boxPath(o, l) {
  const D = new Path2D(),
    W = px(o.size * l),
    J = px(o.thickness * l),
    z = snap(W);
  if (o.filled) return (D.rect(z, z, W, W), D);
  if (o.corners) {
    const P = Math.max(J + 1, Math.round(W * 0.3)),
      n = z + W;
    for (const [S, j, g, m] of [
      [z, z, 1, 1],
      [n, z, -1, 1],
      [z, n, 1, -1],
      [n, n, -1, -1],
    ]) {
      D.rect(g > 0 ? S : S - P, m > 0 ? j : j - J, P, J);
      D.rect(g > 0 ? S : S - J, m > 0 ? j : j - P, J, P);
    }
    return D;
  }
  D.rect(z, z, W, W);
  D.rect(z + J, z + J, W - J * 2, W - J * 2);
  return D;
}
function triPath(o, l) {
  const D = new Path2D(),
    W = Math.max(2, o.size * l),
    J = o.down ? -1 : 1,
    z = [0, -W * J],
    P = [-W * Math.cos(Math.PI / 6), (W / 2) * J],
    n = [W * Math.cos(Math.PI / 6), (W / 2) * J];
  D.moveTo(...P);
  D.lineTo(...z);
  D.lineTo(...n);
  if (!o.open) D.closePath();
  return D;
}
let scratch = null;
export function drawCrosshair(l, D, J, z, P = 0) {
  const n = normalize(z),
    anim = n.anim,
    j = 2 * Math.PI * (anim.speed || 1) * P;
  if (anim.blink && Math.sin(j) < 0) return;
  const m = Math.max(0.05, n.scale * (1 + (anim.pulse / 100) * Math.sin(j))),
    x = anim.spread ? anim.spread * (0.5 - 0.5 * Math.cos(j)) : 0,
    X = Math.max(0, Math.min(1, n.opacity * (1 - (anim.breathe / 100) * (0.5 - 0.5 * Math.cos(j))))),
    F = anim.rainbow ? (anim.rainbow * P) % 360 : 0,
    U = ((n.rotation + anim.spin * P) * Math.PI) / 180,
    width = l.canvas.width,
    height = l.canvas.height;
  if (!scratch) scratch = document.createElement('canvas');
  (scratch.width !== width || scratch.height !== height) &&
    ((scratch.width = width), (scratch.height = height));
  const I = scratch.getContext('2d');
  I.setTransform(1, 0, 0, 1, 0, 0);
  I.clearRect(0, 0, width, height);
  I.translate(Math.round(D) + 0.5, Math.round(J) + 0.5);
  if (U) I.rotate(U);
  const u = (r) => withHue(r || n.color, F),
    q = [];
  if (n.box.on)
    q.push([boxPath(n.box, m), 'fill', u(n.box.color), 0, n.box.diamond ? Math.PI / 4 : 0, 'evenodd']);
  if (n.tri.on)
    q.push([
      triPath(n.tri, m),
      n.tri.filled && !n.tri.open ? 'fill' : 'stroke',
      u(n.tri.color),
      Math.max(0.5, n.tri.thickness * m),
    ]);
  if (n.ring.on)
    q.push([ringPath(n.ring, m), 'stroke', u(n.ring.color), Math.max(0.5, n.ring.thickness * m)]);
  if (n.arms.on)
    q.push([armsPath(n.arms, m, x), 'fill', u(n.arms.color), 0, n.arms.diagonal ? Math.PI / 4 : 0]);
  if (n.dot.on) q.push([dotPath(n.dot, m), 'fill', u(n.dot.color)]);
  const y = (r) => {
    for (const K of q) {
      I.save();
      if (K[4]) I.rotate(K[4]);
      r(...K);
      I.restore();
    }
  };
  I.lineJoin = 'miter';
  I.lineCap = 'butt';
  if (n.outline.on && n.outline.thickness > 0) {
    const thickness = n.outline.thickness;
    I.strokeStyle = rgba(n.outline.color, n.outline.opacity);
    y((K, Z, Y, G) => {
      I.lineWidth = Z === 'fill' ? thickness * 2 : G + thickness * 2;
      I.stroke(K);
    });
  }
  const c = n.glow.on && n.glow.size > 0,
    Q = c ? Math.max(1, Math.round(n.glow.strength || 1)) : 1;
  for (let K = 0; K < Q; K++) {
    y((Z, Y, G, A, h, v) => {
      c && ((I.shadowBlur = n.glow.size), (I.shadowColor = n.glow.color ? withHue(n.glow.color, F) : G));
      Y === 'fill'
        ? ((I.fillStyle = G), I.fill(Z, v || 'nonzero'))
        : ((I.strokeStyle = G), (I.lineWidth = A), I.stroke(Z));
    });
  }
  l.save();
  l.globalAlpha = X;
  l.drawImage(scratch, 0, 0);
  l.restore();
}
const CODE_PREFIX = 'OMNIXH1:';
export function encodeStyle(o, l = '') {
  const D = normalize(o),
    W = {};
  for (const [z, P] of Object.entries(D)) {
    if (P && typeof P === 'object') {
      const n = Object.fromEntries(Object.entries(P).filter(([S, j]) => DEFAULTS[z]?.[S] !== j));
      if (Object.keys(n).length) W[z] = n;
    } else {
      if (DEFAULTS[z] !== P) W[z] = P;
    }
  }
  const json = JSON.stringify({
    n: l || undefined,
    s: W,
  });
  return CODE_PREFIX + btoa(String.fromCharCode(...new TextEncoder().encode(json)));
}
export function decodeStyle(l) {
  const D = String(l || '').trim();
  if (!D.startsWith(CODE_PREFIX)) return null;
  try {
    const W = atob(D.slice(CODE_PREFIX.length)),
      parsed = JSON.parse(new TextDecoder().decode(Uint8Array.from(W, (z) => z.charCodeAt(0))));
    return {
      name: parsed.n || '',
      style: normalize(parsed.s),
    };
  } catch {
    return null;
  }
}
