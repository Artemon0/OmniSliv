import { api } from './api.js';
import { h, clear, icon } from './ui.js';
import { applyLook, LOOK_DEFAULTS } from './clock-face.js';
export const fmtTime = (o) => {
  if (!isFinite(o) || o < 0) o = 0;
  const l = Math.floor(o % 60),
    D = Math.floor(o / 60) % 60,
    W = Math.floor(o / 3600);
  return W
    ? W + ':' + String(D).padStart(2, '0') + ':' + String(l).padStart(2, '0')
    : D + ':' + String(l).padStart(2, '0');
};
export function posOf(o) {
  if (!o) return 0;
  const l = o.playing ? o.position + ((Date.now() - o.positionAt) / 1000) * (o.rate || 1) : o.position;
  return o.duration > 0 ? Math.min(o.duration, Math.max(0, l)) : Math.max(0, l);
}
export const thumbUrl = (o) =>
  o?.thumb ? api.url('/media/thumb?id=' + encodeURIComponent(o.id) + '&v=' + o.thumb) : null;
export const appIconUrl = (o) =>
  o && !o.internal ? api.url('/media/icon?id=' + encodeURIComponent(o.id) + '&size=32') : null;
export const mediaCmd = (o, l, D) =>
  api.post('/media/cmd', {
    cmd: o,
    id: l || null,
    value: D ?? null,
  });
export function pickSource(o, l) {
  if (!o) return null;
  if (l) return o.sources.find((D) => D.id === l || D.app === l) || null;
  return o.sources.find((D) => D.id === o.target) || null;
}
export function onMedia(o) {
  let l = true;
  api
    .get('/media/state')
    .then((J) => l && o(J))
    .catch(() => {});
  const D = api.on('media.state', o),
    W = api.on('$connected', () =>
      api
        .get('/media/state')
        .then((J) => l && o(J))
        .catch(() => {})
    );
  return () => {
    l = false;
    D();
    W();
  };
}
export const setVolume = (o, l) =>
  api
    .post('/media/volume', {
      id: o || null,
      ...l,
    })
    .catch(() => null);
let volState = null;
const volSubs = new Set();
let volHooked = false;
function hookVolume() {
  if (volHooked) return;
  volHooked = true;
  const o = () =>
    api
      .get('/media/volume')
      .then((l) => {
        volState = l;
        volSubs.forEach((D) => D(l));
      })
      .catch(() => {});
  api.on('media.volume', (l) => {
    volState = l;
    volSubs.forEach((D) => D(l));
  });
  api.on('$connected', o);
  o();
}
export function onVolume(o) {
  hookVolume();
  volSubs.add(o);
  if (volState) o(volState);
  return () => volSubs.delete(o);
}
export const volIconName = (o) =>
  !o || o.scope === 'none'
    ? 'volume-off'
    : o.muted || o.volume === 0
      ? 'volume-x'
      : o.volume < 34
        ? 'volume'
        : o.volume < 67
          ? 'volume-1'
          : 'volume-2';
const SCOPE_TIP = {
  inapp:
    'Громкость внутри самого приложения — его собственный ползунок. Колёсико мыши тоже меняет громкость',
  app: 'Громкость приложения в микшере громкости Windows. Колёсико мыши тоже меняет громкость',
  player: 'Громкость плеера OmniDesk',
  master: 'Общая громкость Windows: у приложения сейчас нет своего звука в микшере',
  none: 'Нечем управлять: у приложения нет звука',
};
export const connectAppVolume = () => api.post('/media/volume/connect', {});
export function volumeControl({ cls = '', interactive = true, onChange: onChange } = {}) {
  let l = null,
    D = null,
    W = 5,
    J = 0,
    z = false;
  const npBButton = h('button', {
      class: 'np-b np-vb',
      type: 'button',
      title: 'Без звука',
      onClick: (event) => {
        event.stopPropagation();
        if (!interactive || !l || !D || D.scope === 'none') return;
        f(
          {
            toggleMute: true,
          },
          {
            muted: !D.muted,
          }
        );
      },
    }),
    n = h('i'),
    S = h('b'),
    npVbarElement = h(
      'div',
      {
        class: 'np-vbar',
      },
      n,
      S
    ),
    npVtrackElement = h(
      'div',
      {
        class: 'np-vtrack',
      },
      npVbarElement
    ),
    npVpctElement = h('span', {
      class: 'np-vpct',
    }),
    element = h(
      'div',
      {
        class: 'np-vol ' + cls,
      },
      npBButton,
      npVtrackElement,
      npVpctElement
    );
  function X() {
    const I = !D || D.scope === 'none';
    element.classList.toggle('none', I);
    element.classList.toggle('muted', !!D?.muted);
    element.classList.toggle('master', D?.scope === 'master');
    const u = I ? 0 : D.volume;
    n.style.width = u + '%';
    S.style.left = u + '%';
    npVpctElement.textContent = I ? '—' : D.muted ? 'выкл' : u + '%';
    clear(npBButton, icon(volIconName(D)));
    npBButton.title = D?.muted ? 'Включить звук' : 'Без звука';
    element.title = SCOPE_TIP[D?.scope || 'none'];
    npBButton.disabled = I;
  }
  let F = null,
    U = null;
  function f(I, u) {
    if (!l) return;
    J = Date.now() + 800;
    u &&
      D &&
      ((D = {
        ...D,
        ...u,
      }),
      X());
    onChange?.(D);
    F = {
      id: l,
      body: I,
    };
    if (U) return;
    const q = () => {
      if (!F) {
        U = null;
        return;
      }
      const y = F;
      F = null;
      setVolume(y.id, y.body);
      U = setTimeout(q, 50);
    };
    q();
  }
  const i = (I) => {
      I = Math.round(Math.max(0, Math.min(100, I)));
      if (D && I === D.volume && !D.muted) return;
      f(
        {
          volume: I,
        },
        {
          volume: I,
          muted: I > 0 ? false : D?.muted,
        }
      );
    },
    s = (I) => {
      const u = npVbarElement.getBoundingClientRect();
      return u.width ? ((I - u.left) / u.width) * 100 : 0;
    };
  npVtrackElement.addEventListener('mousedown', (event) => {
    if (!interactive || event.button !== 0 || !D || D.scope === 'none') return;
    event.preventDefault();
    event.stopPropagation();
    z = true;
    element.classList.add('drag');
    i(s(event.clientX));
    const u = (y) => i(s(y.clientX)),
      q = (y) => {
        z = false;
        element.classList.remove('drag');
        i(s(y.clientX));
        document.removeEventListener('mousemove', u);
        document.removeEventListener('mouseup', q);
      };
    document.addEventListener('mousemove', u);
    document.addEventListener('mouseup', q);
  });
  npVtrackElement.addEventListener('click', (event) => event.stopPropagation());
  const M = onVolume((I) => {
    W = I?.step || 5;
    if (z || Date.now() < J) return;
    D = l ? I?.sources?.[l] || null : null;
    X();
  });
  X();
  return {
    el: element,
    get info() {
      return D;
    },
    set(I) {
      if ((I || null) === l) return;
      l = I || null;
      J = 0;
      D = l ? volState?.sources?.[l] || null : null;
      X();
    },
    wheel(event) {
      if (!interactive || !l || !D || D.scope === 'none' || !event.deltaY) return false;
      event.preventDefault();
      const volume = D.volume,
        q = Math.max(1, Math.min(4, Math.round(Math.abs(event.deltaY) / 100)));
      i(volume + (event.deltaY < 0 ? W : -W) * q);
      return true;
    },
    destroy() {
      M();
      clearTimeout(U);
    },
  };
}
export const MODES = {
  smart: 'Умный выбор — последнее игравшее',
  pinned: 'Закреплённое приложение',
  priority: 'По списку приоритета',
  system: 'Как в Windows',
};
export const NP_DEFAULTS = {
  layout: 'card',
  source: '',
  cover: true,
  progress: true,
  time: true,
  controls: true,
  app: true,
  album: false,
  blur: true,
  coverAccent: false,
  hideIdle: false,
  hoverControls: false,
  volume: true,
  hoverVolume: false,
  wheelVolume: true,
  marquee: true,
  look: {
    ...LOOK_DEFAULTS,
    radius: 18,
  },
};
export const NP_LAYOUTS = [
  ['card', 'Карточка'],
  ['cover', 'Обложка'],
  ['mini', 'Полоска'],
  ['text', 'Только текст'],
];
const accentCache = new Map();
async function coverColor(o) {
  if (accentCache.has(o)) return accentCache.get(o);
  const l = await new Promise((D) => {
    const image = new Image();
    image.crossOrigin = 'anonymous';
    image.onload = () => {
      try {
        const canvas = document.createElement('canvas');
        canvas.width = canvas.height = 16;
        const z = canvas.getContext('2d', {
          willReadFrequently: true,
        });
        z.drawImage(image, 0, 0, 16, 16);
        const data = z.getImageData(0, 0, 16, 16).data;
        let S = null,
          j = -1,
          m = 0,
          X = 0,
          F = 0;
        for (let u = 0; u < data.length; u += 4) {
          m += data[u];
          X += data[u + 1];
          F += data[u + 2];
          const q = Math.max(data[u], data[u + 1], data[u + 2]),
            y = Math.min(data[u], data[u + 1], data[u + 2]),
            H = q ? (q - y) / q : 0;
          q > 70 && H > j && ((j = H), (S = [data[u], data[u + 1], data[u + 2]]));
        }
        const U = data.length / 4,
          [f, M, I] = j > 0.25 ? S : [m / U, X / U, F / U];
        D('rgb(' + Math.round(f) + ', ' + Math.round(M) + ', ' + Math.round(I) + ')');
      } catch {
        D(null);
      }
    };
    image.onerror = () => D(null);
    image.src = o;
  });
  accentCache.set(o, l);
  return l;
}
export function npCard(o, l = {}, { interactive = true, onEmpty: onEmpty } = {}) {
  let W = {
      ...NP_DEFAULTS,
      ...l,
      look: {
        ...NP_DEFAULTS.look,
        ...(l.look || {}),
      },
    },
    J = null,
    z = null,
    P = null;
  const npBgElement = h('div', {
      class: 'np-bg',
    }),
    npImgElement = h('img', {
      class: 'np-img',
      alt: '',
      draggable: false,
    }),
    npPhElement = h(
      'div',
      {
        class: 'np-ph',
      },
      icon('music')
    ),
    npCoverElement = h(
      'div',
      {
        class: 'np-cover',
      },
      npPhElement,
      npImgElement
    ),
    npAppiconElement = h('img', {
      class: 'np-appicon',
      alt: '',
      draggable: false,
    }),
    npAppnameElement = h('span', {
      class: 'np-appname',
    }),
    npAppElement = h(
      'div',
      {
        class: 'np-app',
      },
      npAppiconElement,
      npAppnameElement
    ),
    F = h('span'),
    npTitleElement = h(
      'div',
      {
        class: 'np-title',
      },
      F
    ),
    npArtistElement = h('div', {
      class: 'np-artist',
    }),
    npAlbumElement = h('div', {
      class: 'np-album',
    }),
    s = h('i'),
    npBarElement = h(
      'div',
      {
        class: 'np-bar',
      },
      s
    ),
    I = h('span'),
    u = h('span'),
    npTimesElement = h(
      'div',
      {
        class: 'np-times',
      },
      I,
      u
    ),
    npProgElement = h(
      'div',
      {
        class: 'np-prog',
      },
      npBarElement,
      npTimesElement
    ),
    H = (N, k, B, e = '') =>
      h(
        'button',
        {
          class: 'np-b ' + e,
          title: k,
          onClick: (event) => {
            event.stopPropagation();
            if (interactive && z) mediaCmd(B, z.id);
          },
        },
        icon(N)
      ),
    c = H('play', 'Пауза / воспроизведение', 'toggle', 'pri'),
    Q = H('skip-back', 'Предыдущий', 'prev'),
    r = H('skip-forward', 'Следующий', 'next'),
    npCtlElement = h(
      'div',
      {
        class: 'np-ctl',
      },
      Q,
      c,
      r
    ),
    Z = volumeControl({
      interactive: interactive,
      onChange: () => V(),
    }),
    npVpillElement = h('div', {
      class: 'np-vpill',
    }),
    npCtlrowElement = h(
      'div',
      {
        class: 'np-ctlrow',
      },
      npCtlElement,
      Z.el
    ),
    npMainElement = h(
      'div',
      {
        class: 'np-main',
      },
      npAppElement,
      npTitleElement,
      npArtistElement,
      npAlbumElement,
      npProgElement,
      npCtlrowElement
    ),
    element = h(
      'div',
      {
        class: 'wlook np',
      },
      npBgElement,
      npCoverElement,
      npMainElement,
      npVpillElement
    );
  clear(o, element);
  let v = null;
  function V() {
    const info = Z.info;
    if (!info) return;
    clear(
      npVpillElement,
      icon(volIconName(info)),
      h('span', info.scope === 'none' ? '—' : info.muted ? 'выкл' : info.volume + '%')
    );
    element.classList.add('vol-flash');
    clearTimeout(v);
    v = setTimeout(() => element.classList.remove('vol-flash'), 1300);
  }
  element.addEventListener(
    'wheel',
    (event) => {
      if (W.wheelVolume && z) Z.wheel(event);
    },
    {
      passive: false,
    }
  );
  npBarElement.addEventListener('click', (event) => {
    if (!interactive || !z?.canSeek || !z.duration) return;
    const k = npBarElement.getBoundingClientRect();
    mediaCmd('seek', z.id, ((event.clientX - k.left) / k.width) * z.duration);
  });
  npAppElement.addEventListener('click', (event) => {
    if (!interactive) return;
    event.stopPropagation();
    window.omni.invoke('main:show', 'player', {
      tab: 'now',
    });
  });
  function a() {
    applyLook(element, W.look);
    for (const [N] of NP_LAYOUTS) element.classList.toggle('npl-' + N, W.layout === N);
    element.classList.toggle('no-cover', !W.cover);
    element.classList.toggle('no-progress', !W.progress);
    element.classList.toggle('no-time', !W.time);
    element.classList.toggle('no-ctl', !W.controls);
    element.classList.toggle('no-app', !W.app);
    element.classList.toggle('no-album', !W.album);
    element.classList.toggle('blur', !!W.blur);
    element.classList.toggle('hover-ctl', !!W.hoverControls);
    element.classList.toggle('no-vol', !W.volume);
    element.classList.toggle('hover-vol', !!W.hoverVolume);
  }
  function d() {
    z = pickSource(J, W.source);
    const N = !z;
    element.classList.toggle('idle', N);
    element.classList.toggle('playing', !!z?.playing);
    element.classList.toggle('hidden-idle', N && !!W.hideIdle);
    onEmpty?.(N);
    Z.set(z?.id);
    if (N) {
      F.textContent = 'Ничего не играет';
      npArtistElement.textContent =
        J?.error || (W.source ? 'Приложение не запущено' : 'Включите музыку в любом плеере');
      npAlbumElement.textContent = '';
      npAppnameElement.textContent = W.source ? W.source : 'Сейчас играет';
      npAppiconElement.removeAttribute('src');
      npAppiconElement.style.display = 'none';
      C(null);
      L();
      return;
    }
    F.textContent = z.title || (z.playing ? 'Без названия' : '—');
    npTitleElement.title = z.title;
    npArtistElement.textContent = z.artist || (z.browser ? 'в браузере' : '');
    npAlbumElement.textContent = z.album || '';
    npAppnameElement.textContent =
      z.name + (J.sources.length > 1 && !W.source ? ' · ' + J.sources.length : '');
    const k = appIconUrl(z);
    if (k)
      ((npAppiconElement.style.display = ''),
        npAppiconElement.dataset.src !== k &&
          ((npAppiconElement.dataset.src = k), (npAppiconElement.src = k)),
        (npAppiconElement.onerror = () => (npAppiconElement.style.display = 'none')));
    else npAppiconElement.style.display = 'none';
    clear(c, icon(z.playing ? 'pause' : 'play'));
    Q.disabled = !z.canPrev;
    r.disabled = !z.canNext;
    c.disabled = !(z.canPlay || z.canPause);
    element.classList.toggle('can-seek', !!z.canSeek);
    C(thumbUrl(z));
    L();
    requestAnimationFrame(w);
  }
  function C(N) {
    if (N === P) return;
    P = N;
    if (N) {
      npImgElement.src = N;
      npImgElement.style.display = '';
      npPhElement.style.display = 'none';
      npBgElement.style.backgroundImage = 'url("' + N + '")';
      if (W.coverAccent)
        coverColor(N).then((k) => {
          if (k && P === N) element.style.setProperty('--w-accent', k);
        });
    } else {
      npImgElement.removeAttribute('src');
      npImgElement.style.display = 'none';
      npPhElement.style.display = '';
      npBgElement.style.backgroundImage = 'none';
      clear(npPhElement, icon(z?.video ? 'film' : z?.browser ? 'globe' : 'music'));
      if (W.coverAccent) element.style.setProperty('--w-accent', W.look.accent);
    }
  }
  function L() {
    if (!z) {
      s.style.width = '0%';
      I.textContent = u.textContent = '';
      return;
    }
    const N = posOf(z);
    s.style.width = z.duration > 0 ? (N / z.duration) * 100 + '%' : '0%';
    I.textContent = z.duration > 0 ? fmtTime(N) : '';
    u.textContent = z.duration > 0 ? fmtTime(z.duration) : '';
    npProgElement.classList.toggle('unknown', !(z.duration > 0));
  }
  function w() {
    const N = W.marquee && F.scrollWidth > npTitleElement.clientWidth + 2;
    npTitleElement.classList.toggle('run', N);
    if (N)
      npTitleElement.style.setProperty(
        '--np-shift',
        npTitleElement.clientWidth - F.scrollWidth - 12 + 'px'
      );
  }
  const interval = setInterval(() => {
    if (z?.playing) L();
  }, 500);
  a();
  d();
  return {
    el: element,
    update(N) {
      J = N;
      d();
    },
    setOpts(N) {
      const coverAccent = W.coverAccent;
      W = {
        ...NP_DEFAULTS,
        ...N,
        look: {
          ...NP_DEFAULTS.look,
          ...(N.look || {}),
        },
      };
      a();
      if (coverAccent !== W.coverAccent) P = undefined;
      d();
    },
    destroy() {
      clearInterval(interval);
      Z.destroy();
      clearTimeout(v);
    },
  };
}
