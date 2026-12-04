import { api } from './api.js';
export const K = {
  SPACE: 32,
  ENTER: 13,
  NUMENTER: 269,
  BACKSPACE: 8,
};
const classOf = (o) =>
    o === K.SPACE
      ? 'space'
      : o === K.ENTER || o === K.NUMENTER
        ? 'enter'
        : o === K.BACKSPACE
          ? 'backspace'
          : 'key',
  SYNTH = {
    blue: {
      name: 'Кликовые (синие)',
      desc: 'Звонкий двойной щелчок',
      noise: [3600, 2.2, 0.018],
      thump: [170, 0.03, 0.5],
      ping: [4200, 0.012, 0.35],
      click2: 0.004,
      rel: 0.6,
    },
    brown: {
      name: 'Тактильные (коричневые)',
      desc: 'Мягкая ступенька, глухой стук',
      noise: [2100, 1.4, 0.022],
      thump: [150, 0.04, 0.8],
      rel: 0.35,
    },
    red: {
      name: 'Линейные (красные)',
      desc: 'Тихие и плавные',
      noise: [1400, 1.1, 0.02],
      thump: [130, 0.045, 0.7],
      rel: 0.25,
      gain: 0.8,
    },
    thock: {
      name: 'Thock (смазанные)',
      desc: 'Глубокий низкий «ток»',
      noise: [800, 0.9, 0.03],
      thump: [95, 0.07, 1.1],
      rel: 0.3,
      lp: 2200,
    },
    cream: {
      name: 'Кремовые (POM)',
      desc: 'Сухой высокий «клак»',
      noise: [2900, 3, 0.014],
      thump: [210, 0.028, 0.55],
      rel: 0.5,
    },
    typewriter: {
      name: 'Пишущая машинка',
      desc: 'Металл и звонок на Enter',
      noise: [5200, 1.6, 0.03],
      thump: [240, 0.05, 0.9],
      ping: [2600, 0.03, 0.2],
      rel: 0.4,
      bell: true,
    },
    bubble: {
      name: 'Пузырьки',
      desc: 'Мягкие «бульк»',
      bubble: true,
      rel: 0.4,
    },
    membrane: {
      name: 'Мембрана',
      desc: 'Тихая офисная',
      noise: [900, 0.7, 0.03],
      thump: [110, 0.05, 0.4],
      rel: 0.15,
      gain: 0.55,
      lp: 1600,
    },
  };
export const SYNTH_PACKS = Object.entries(SYNTH).map(([o, l]) => ({
  id: 'synth:' + o,
  name: l.name,
  desc: l.desc,
  synth: true,
}));
const SR = 48000;
let seed = 1;
const rnd = () => (seed = (seed * 16807) % 2147483647) / 2147483647,
  jitter = (o, l) => o * (1 + (rnd() * 2 - 1) * l);
async function render(o, l) {
  const D = new OfflineAudioContext(1, Math.ceil(SR * o), SR);
  l(D);
  return D.startRendering();
}
function noiseBuf(o, l) {
  const D = o.createBuffer(1, Math.ceil(SR * l), SR),
    W = D.getChannelData(0);
  for (let J = 0; J < W.length; J++) W[J] = rnd() * 2 - 1;
  return D;
}
function env(o, l, D, W, J = 0.0006) {
  const z = o.createGain();
  z.gain.setValueAtTime(0, l);
  z.gain.linearRampToValueAtTime(D, l + J);
  z.gain.exponentialRampToValueAtTime(0.0001, l + J + W);
  return z;
}
function burst(o, l, D, [W, J, z], P) {
  const n = o.createBufferSource();
  n.buffer = noiseBuf(o, z * 4 + 0.01);
  const S = o.createBiquadFilter();
  S.type = 'bandpass';
  S.frequency.value = W;
  S.Q.value = J;
  const j = env(o, D, P, z);
  n.connect(S).connect(j).connect(l);
  n.start(D);
}
function tone(l, D, W, J, z, P, n = 'sine', S = 0.6) {
  const j = l.createOscillator();
  j.type = n;
  j.frequency.setValueAtTime(J, W);
  j.frequency.exponentialRampToValueAtTime(Math.max(30, J * S), W + z * 2);
  const m = env(l, W, P, z, 0.001);
  j.connect(m).connect(D);
  j.start(W);
  j.stop(W + z * 4 + 0.02);
}
function synthSound(o, l, D, W) {
  const J = l === 'space' ? 1 : l === 'enter' || l === 'backspace' ? 0.6 : 0,
    z = 0.12 + J * 0.08 + (o.bell && l === 'enter' && !D ? 0.7 : 0);
  return render(z, (P) => {
    let destination = P.destination;
    if (o.lp) {
      const U = P.createBiquadFilter();
      U.type = 'lowpass';
      U.frequency.value = o.lp;
      U.connect(P.destination);
      destination = U;
    }
    const S = (o.gain || 1) * (D ? o.rel : 1),
      j = 0.001;
    if (o.bubble) {
      const i = jitter(D ? 700 : 480, 0.15) * (1 - J * 0.35),
        s = P.createOscillator();
      s.frequency.setValueAtTime(i, j);
      s.frequency.exponentialRampToValueAtTime(i * (D ? 0.8 : 1.9), j + 0.05);
      const M = env(P, j, 0.5 * S, 0.05 + J * 0.03, 0.003);
      s.connect(M).connect(destination);
      s.start(j);
      s.stop(j + 0.2);
      return;
    }
    const m = 1 - J * 0.38,
      [x, X, F] = o.noise;
    burst(P, destination, j, [jitter(x * m * (D ? 1.15 : 1), 0.08), X, F * (1 + J * 0.6)], 0.9 * S);
    if (!D) {
      const [I, u, q] = o.thump;
      tone(P, destination, j + 0.002, jitter(I * m, 0.06), u * (1 + J * 0.5), q * S * (1 + J * 0.4));
      if (o.click2)
        burst(P, destination, j + o.click2, [jitter(x * 1.2, 0.08), X * 1.5, F * 0.6], 0.6 * S);
      if (o.ping)
        tone(P, destination, j, jitter(o.ping[0], 0.05), o.ping[1], o.ping[2] * S, 'triangle', 0.98);
      if (J) burst(P, destination, j + 0.012, [jitter(x * 0.6, 0.1), 1.2, 0.02], 0.35 * S);
      o.bell &&
        l === 'enter' &&
        (tone(P, destination, j + 0.03, 2093, 0.35, 0.35 * S, 'sine', 0.999),
        tone(P, destination, j + 0.03, 3136, 0.25, 0.15 * S, 'sine', 0.999));
    } else {
      if (o.click2) burst(P, destination, j + 0.003, [jitter(x * 1.3, 0.08), X, F * 0.5], 0.4 * S);
    }
  });
}
function mouseSound(o) {
  return render(0.06, (l) => {
    burst(l, l.destination, 0.001, [jitter(o ? 5200 : 4200, 0.05), 2.4, 0.008], o ? 0.45 : 0.8);
    if (!o) tone(l, l.destination, 0.001, jitter(1900, 0.05), 0.006, 0.25, 'triangle', 0.9);
  });
}
export function createEngine() {
  const o = new AudioContext({
      latencyHint: 'interactive',
    }),
    l = o.createGain();
  l.connect(o.destination);
  let D = {
      volume: 0.6,
      pitch: 0.06,
    },
    W = null,
    J = null,
    z = '',
    P = null;
  const n = (F) => {
    const U = o.createBuffer(1, F.length, F.sampleRate);
    U.copyToChannel(F.getChannelData(0), 0);
    return U;
  };
  async function S(F) {
    const U = SYNTH[F] || SYNTH.blue;
    seed = 7 + F.length * 31;
    const f = {};
    for (const s of ['key', 'space', 'enter', 'backspace']) {
      const M = s === 'key' ? 5 : 2;
      f[s] = {
        down: [],
        up: [],
      };
      for (let I = 0; I < M; I++) {
        f[s].down.push(n(await synthSound(U, s, false)));
        f[s].up.push(n(await synthSound(U, s, true)));
      }
    }
    return {
      kind: 'synth',
      sets: f,
    };
  }
  async function j(F) {
    const payload = await (
        await fetch(api.url('/keys/packs/' + encodeURIComponent(F) + '/file/config.json'))
      ).json(),
      f = async (I) => {
        const response = await fetch(
          api.url(
            '/keys/packs/' +
              encodeURIComponent(F) +
              '/file/' +
              I.split('/').map(encodeURIComponent).join('/')
          )
        );
        if (!response.ok) throw new Error('Нет файла ' + I);
        return o.decodeAudioData(await response.arrayBuffer());
      },
      i = payload.defines || {};
    if ((payload.key_define_type || 'single') === 'single')
      return {
        kind: 'mv',
        single: await f(payload.sound),
        defines: i,
      };
    const s = {},
      M = [...new Set(Object.values(i).filter((I) => typeof I === 'string' && I))];
    await Promise.all(
      M.map(async (I) => {
        try {
          s[I] = await f(I);
        } catch {}
      })
    );
    return {
      kind: 'mv',
      bufs: s,
      defines: i,
    };
  }
  async function g(F) {
    if (F === z && W) return;
    z = F;
    const U = (async () => {
      const f = F.startsWith('synth:') ? await S(F.slice(6)) : await j(F);
      if (z === F) W = f;
    })();
    P = U;
    await U;
  }
  function m(F, U, f = 0, i) {
    if (!F) return;
    if (o.state === 'suspended') o.resume();
    const s = o.createBufferSource();
    s.buffer = F;
    const M = D.pitch || 0;
    if (M) s.playbackRate.value = 1 + (Math.random() * 2 - 1) * M;
    let I = s;
    if (U !== 1) {
      const u = o.createGain();
      u.gain.value = U;
      s.connect(u);
      I = u;
    }
    I.connect(l);
    if (i) s.start(0, f, i);
    else s.start(0, f);
  }
  function x(F, U) {
    const defines = W.defines,
      i = U ? [57344 | F, 3584 | F, F] : [F];
    for (const s of i) if (defines[s] != null) return defines[s];
    return null;
  }
  const X = (F) => F[(Math.random() * F.length) | 0];
  return {
    ctx: o,
    get packId() {
      return z;
    },
    setConfig(F) {
      D = {
        ...D,
        ...F,
      };
      l.gain.value = Math.max(0, Math.min(1.5, D.volume ?? 0.6));
      if (F.pack && F.pack !== z) g(F.pack).catch((error) => console.error('keysound pack', error));
    },
    setPack: g,
    ready: () => P,
    key(F, U = 0, f = false, i = false) {
      if (!W) return;
      const s = classOf(F);
      if (W.kind === 'synth') {
        const I = W.sets[s];
        m(X(i ? I.up : I.down), s === 'space' ? 1.1 : 1);
        return;
      }
      if (!U)
        U =
          {
            space: 57,
            enter: 28,
            backspace: 14,
          }[s] || 30;
      let M = x(U, f);
      if (i) {
        const u = W.defines[U + '-up'];
        if (u == null) return;
        M = u;
      }
      if (M == null) M = W.defines[30] ?? Object.values(W.defines).find((q) => q != null);
      if (M == null) return;
      if (W.single) {
        const [q, y] = M;
        m(W.single, 1, q / 1000, y / 1000);
      } else m(W.bufs[M], 1);
    },
    async mouse(F = false) {
      if (!J)
        J = {
          down: [n(await mouseSound(false)), n(await mouseSound(false))],
          up: [n(await mouseSound(true))],
        };
      m(X(F ? J.up : J.down), 0.9);
    },
    close: () => o.close(),
  };
}
