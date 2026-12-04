const rnd = (o, l) => o + Math.random() * (l - o),
  pick = (o) => o[(Math.random() * o.length) | 0];
function hexRgb(o) {
  const l = /^#?([0-9a-f]{6})$/i.exec(String(o || '').trim()),
    D = l ? parseInt(l[1], 16) : 16777215;
  return [(D >> 16) & 255, (D >> 8) & 255, D & 255];
}
const rgba = ([o, l, D], W) => 'rgba(' + o + ',' + l + ',' + D + ',' + W + ')';
export const CANVAS_KINDS = ['comets', 'space', 'constellations', 'fireflies', 'snow'];
export function start(element, l, D = []) {
  const J = hexRgb(D[0] || '#7c5cff'),
    z = hexRgb(D[1] || '#22d3ee'),
    P = D[2] || '#0b0f1a',
    canvas = document.createElement('canvas');
  canvas.className = 'omni-live-canvas';
  element.appendChild(canvas);
  const S = canvas.getContext('2d');
  let j = 0,
    g = 0,
    m = 1,
    x = 0,
    X = 0,
    F = false,
    U = null;
  const f = () => {
      m = Math.min(window.devicePixelRatio || 1, 1.5);
      j = element.clientWidth || innerWidth;
      g = element.clientHeight || innerHeight;
      canvas.width = Math.round(j * m);
      canvas.height = Math.round(g * m);
      S.setTransform(m, 0, 0, m, 0, 0);
      U = SCENES[l]?.(j, g, J, z) || SCENES.comets(j, g, J, z);
    },
    i = () => document.documentElement.dataset.anim === 'off';
  let s = 0;
  const M = (u) => {
      if (F) return;
      x = requestAnimationFrame(M);
      if (document.hidden) {
        X = u;
        return;
      }
      if (document.documentElement.classList.contains('win-blur') && u - s < 80) return;
      s = u;
      const q = Math.min(0.05, (u - (X || u)) / 1000);
      X = u;
      S.fillStyle = P;
      S.fillRect(0, 0, j, g);
      U.draw(S, i() ? 0 : q, u / 1000);
    },
    resizeObserver = new ResizeObserver(() => f());
  resizeObserver.observe(element);
  f();
  x = requestAnimationFrame(M);
  return () => {
    F = true;
    cancelAnimationFrame(x);
    resizeObserver.disconnect();
    canvas.remove();
  };
}
function starfield(o, l, D) {
  return Array.from(
    {
      length: D,
    },
    () => ({
      x: Math.random() * o,
      y: Math.random() * l,
      r: rnd(0.3, 1.4),
      p: rnd(0, Math.PI * 2),
      s: rnd(0.6, 2.2),
    })
  );
}
function drawStars(o, l, D, W) {
  for (const J of l) {
    const z = 0.35 + 0.65 * (0.5 + 0.5 * Math.sin(D * J.s + J.p));
    o.fillStyle = W ? rgba(W, z) : 'rgba(255,255,255,' + z + ')';
    o.beginPath();
    o.arc(J.x, J.y, J.r, 0, Math.PI * 2);
    o.fill();
  }
}
function glow(o, l, D, W, J, z) {
  const P = o.createRadialGradient(l, D, 0, l, D, W);
  P.addColorStop(0, rgba(J, z));
  P.addColorStop(1, rgba(J, 0));
  o.fillStyle = P;
  o.fillRect(l - W, D - W, W * 2, W * 2);
}
const SCENES = {
  comets(o, l, D, J) {
    const z = starfield(o, l, Math.round((o * l) / 2600)),
      P = [];
    let n = 0.6;
    const S = () => {
      const j = Math.random() < 0.6,
        g = rnd(Math.PI * 0.12, Math.PI * 0.32),
        m = Math.random() < 0.5 ? 1 : -1,
        x = rnd(380, 820);
      P.push({
        x: j ? rnd(-0.1 * o, 1.1 * o) : m > 0 ? -40 : o + 40,
        y: j ? -40 : rnd(0, l * 0.5),
        vx: Math.cos(g) * x * m,
        vy: Math.sin(g) * x,
        len: rnd(140, 340),
        w: rnd(1.2, 2.6),
        col: pick([D, J, [255, 255, 255]]),
        life: 0,
        max: rnd(1.6, 3.2),
        trail: [],
      });
    };
    return {
      draw(j, m, x) {
        glow(j, o * 0.2, l * 0.25, Math.max(o, l) * 0.45, D, 0.1);
        glow(j, o * 0.85, l * 0.8, Math.max(o, l) * 0.5, J, 0.08);
        drawStars(j, z, x);
        n -= m;
        if (n <= 0 && m) {
          S();
          if (Math.random() < 0.25) S();
          n = rnd(0.5, 1.8);
        }
        for (let X = P.length - 1; X >= 0; X--) {
          const F = P[X];
          F.life += m;
          F.x += F.vx * m;
          F.y += F.vy * m;
          F.trail.push([F.x, F.y]);
          if (F.trail.length > 40) F.trail.shift();
          const U = Math.min(1, F.life * 3) * Math.max(0, 1 - Math.max(0, F.life - F.max + 0.6) / 0.6),
            f = Math.hypot(F.vx, F.vy),
            s = F.x - (F.vx / f) * F.len,
            M = F.y - (F.vy / f) * F.len,
            I = j.createLinearGradient(F.x, F.y, s, M);
          I.addColorStop(0, rgba(F.col, 0.95 * U));
          I.addColorStop(0.25, rgba(F.col, 0.35 * U));
          I.addColorStop(1, rgba(F.col, 0));
          j.strokeStyle = I;
          j.lineWidth = F.w;
          j.lineCap = 'round';
          j.beginPath();
          j.moveTo(F.x, F.y);
          j.lineTo(s, M);
          j.stroke();
          glow(j, F.x, F.y, 14 * F.w, F.col, 0.55 * U);
          j.fillStyle = 'rgba(255,255,255,' + U + ')';
          j.beginPath();
          j.arc(F.x, F.y, F.w * 0.9, 0, Math.PI * 2);
          j.fill();
          if (F.life > F.max || F.y > l + 400 || F.x < -500 || F.x > o + 500) P.splice(X, 1);
        }
      },
    };
  },
  space(o, l, D, J) {
    const z = Math.round((o * l) / 1400),
      P = () => ({
        x: rnd(-1, 1),
        y: rnd(-1, 1),
        z: rnd(0.05, 1),
        col: Math.random() < 0.15 ? pick([D, J]) : null,
      }),
      n = Array.from(
        {
          length: z,
        },
        P
      );
    return {
      draw(S, j) {
        glow(S, o / 2, l / 2, Math.max(o, l) * 0.6, D, 0.09);
        const g = o / 2,
          m = l / 2,
          X = Math.max(o, l) * 0.5;
        for (const F of n) {
          const U = F.z;
          F.z -= j * 0.16;
          if (F.z <= 0.02) {
            Object.assign(F, P(), {
              z: 1,
            });
            continue;
          }
          const f = g + (F.x / F.z) * X,
            i = m + (F.y / F.z) * X,
            M = g + (F.x / U) * X,
            I = m + (F.y / U) * X;
          if (f < -50 || f > o + 50 || i < -50 || i > l + 50) {
            Object.assign(F, P(), {
              z: 1,
            });
            continue;
          }
          const u = Math.min(1, 0.3 + (1 - F.z) * 1.2);
          S.strokeStyle = F.col ? rgba(F.col, u) : 'rgba(255,255,255,' + u + ')';
          S.lineWidth = Math.max(0.9, (1 - F.z) * 2.8);
          S.beginPath();
          S.moveTo(M, I);
          S.lineTo(f + (j ? 0 : 0.5), i);
          S.stroke();
        }
      },
    };
  },
  constellations(o, l, D, J) {
    const z = Math.min(140, Math.round((o * l) / 14000)),
      P = Array.from(
        {
          length: z,
        },
        () => ({
          x: Math.random() * o,
          y: Math.random() * l,
          vx: rnd(-14, 14),
          vy: rnd(-14, 14),
          col: pick([D, J]),
        })
      ),
      n = 150;
    return {
      draw(S, g) {
        glow(S, o * 0.3, l * 0.4, Math.max(o, l) * 0.5, D, 0.07);
        glow(S, o * 0.75, l * 0.65, Math.max(o, l) * 0.45, J, 0.07);
        for (const m of P) {
          m.x += m.vx * g;
          m.y += m.vy * g;
          if (m.x < 0 || m.x > o) m.vx *= -1;
          if (m.y < 0 || m.y > l) m.vy *= -1;
        }
        S.lineWidth = 1;
        for (let x = 0; x < P.length; x++) {
          for (let X = x + 1; X < P.length; X++) {
            const F = Math.hypot(P[x].x - P[X].x, P[x].y - P[X].y);
            F < n &&
              ((S.strokeStyle = rgba(P[x].col, (1 - F / n) * 0.35)),
              S.beginPath(),
              S.moveTo(P[x].x, P[x].y),
              S.lineTo(P[X].x, P[X].y),
              S.stroke());
          }
        }
        for (const U of P) {
          glow(S, U.x, U.y, 7, U.col, 0.6);
          S.fillStyle = 'rgba(255,255,255,.9)';
          S.beginPath();
          S.arc(U.x, U.y, 1.3, 0, Math.PI * 2);
          S.fill();
        }
      },
    };
  },
  fireflies(o, l, D, J) {
    const z = Math.round((o * l) / 22000) + 20,
      P = Array.from(
        {
          length: z,
        },
        () => ({
          x: Math.random() * o,
          y: Math.random() * l,
          a: rnd(0, Math.PI * 2),
          s: rnd(10, 32),
          turn: rnd(-1, 1),
          p: rnd(0, 6.3),
          f: rnd(0.6, 1.6),
          r: rnd(1.5, 3.2),
          col: pick([D, J]),
        })
      );
    return {
      draw(n, S, j) {
        glow(n, o * 0.5, l * 1.1, Math.max(o, l) * 0.7, D, 0.1);
        for (const g of P) {
          g.turn += rnd(-1.5, 1.5) * S;
          g.turn = Math.max(-1.2, Math.min(1.2, g.turn));
          g.a += g.turn * S;
          g.x += Math.cos(g.a) * g.s * S;
          g.y += Math.sin(g.a) * g.s * S;
          if (g.x < -20) g.x = o + 20;
          if (g.x > o + 20) g.x = -20;
          if (g.y < -20) g.y = l + 20;
          if (g.y > l + 20) g.y = -20;
          const m = Math.pow(0.5 + 0.5 * Math.sin(j * g.f + g.p), 2);
          glow(n, g.x, g.y, g.r * 9, g.col, 0.45 * m + 0.05);
          n.fillStyle = 'rgba(255,255,240,' + (0.3 + 0.7 * m) + ')';
          n.beginPath();
          n.arc(g.x, g.y, g.r * 0.6, 0, Math.PI * 2);
          n.fill();
        }
      },
    };
  },
  snow(o, l, D) {
    const J = Math.round((o * l) / 5000),
      z = (n) => {
        const S = rnd(0.25, 1);
        return {
          x: Math.random() * o,
          y: n ? rnd(-l * 0.2, 0) : Math.random() * l,
          z: S,
          p: rnd(0, 6.3),
        };
      },
      P = Array.from(
        {
          length: J,
        },
        () => z(false)
      );
    return {
      draw(n, S, j) {
        glow(n, o * 0.5, -l * 0.2, Math.max(o, l) * 0.8, D, 0.1);
        for (const g of P) {
          g.y += (20 + 60 * g.z) * S;
          g.x += Math.sin(j * 0.8 + g.p) * 18 * g.z * S + 6 * S;
          if (g.y > l + 10) Object.assign(g, z(true));
          if (g.x > o + 10) g.x = -10;
          n.fillStyle = 'rgba(255,255,255,' + (0.35 + 0.55 * g.z) + ')';
          n.beginPath();
          n.arc(g.x, g.y, 0.6 + 2.4 * g.z, 0, Math.PI * 2);
          n.fill();
        }
      },
    };
  },
};
