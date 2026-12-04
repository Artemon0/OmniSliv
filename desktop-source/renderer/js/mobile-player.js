import { api } from './api.js';
import { h, clear, icon, toast, guard } from './ui.js';
import {
  onMedia,
  thumbUrl,
  appIconUrl,
  mediaCmd,
  pickSource,
  onVolume,
  setVolume,
  fmtTime,
  volIconName,
} from './media.js';
import { createKaraoke } from './modules/karaoke.js';
const native = window.OmniNative || null,
  buzz = () => {
    try {
      native?.vibrate?.(12);
    } catch {}
  },
  skews = [];
let skew = 0;
api.on('*', (o, l) => {
  if (!l?.ts) return;
  skews.push(l.ts - Date.now());
  if (skews.length > 40) skews.shift();
  skew = Math.max(...skews);
});
export function pos(o) {
  if (!o) return 0;
  const l = o.playing
    ? o.position + ((Date.now() + skew - o.positionAt) / 1000) * (o.rate || 1)
    : o.position;
  return o.duration > 0 ? Math.min(o.duration, Math.max(0, l)) : Math.max(0, l);
}
const STATUS = {
    playing: 'играет',
    paused: 'пауза',
    stopped: 'остановлено',
    changing: 'переключается',
    opened: 'открыто',
    closed: 'закрыто',
  },
  placeholder = (o, l = 64) =>
    h(
      'div',
      {
        class: 'mp-ph',
      },
      icon(o?.video ? 'film' : o?.browser ? 'globe' : 'music', l)
    );
function tintFrom(o, l) {
  try {
    const canvas = document.createElement('canvas');
    canvas.width = canvas.height = 12;
    const W = canvas.getContext('2d', {
      willReadFrequently: true,
    });
    W.drawImage(o, 0, 0, 12, 12);
    const data = W.getImageData(0, 0, 12, 12).data;
    let z = 0,
      P = 0,
      S = 0,
      j = 0;
    for (let m = 0; m < data.length; m += 4) {
      const X = Math.max(data[m], data[m + 1], data[m + 2]),
        F = Math.min(data[m], data[m + 1], data[m + 2]),
        U = 1 + (X - F) / 40;
      z += data[m] * U;
      P += data[m + 1] * U;
      S += data[m + 2] * U;
      j += U;
    }
    l('rgb(' + Math.round(z / j) + ', ' + Math.round(P / j) + ', ' + Math.round(S / j) + ')');
  } catch {
    l(null);
  }
}
export function miniPlayer(o) {
  let l = null;
  const mmCoverElement = h('div', {
      class: 'mm-cover',
    }),
    W = h('b', {
      class: 'ellipsis',
    }),
    J = h('div', {
      class: 'small muted ellipsis',
    }),
    z = h('i'),
    mmBtnButton = h('button', {
      class: 'mm-btn primary',
      type: 'button',
      'aria-label': 'Играть или пауза',
      onClick: (event) => {
        event.stopPropagation();
        buzz();
        const X = pickSource(l);
        X && mediaCmd('toggle', X.id);
      },
    }),
    mmBtnButton2 = h(
      'button',
      {
        class: 'mm-btn',
        type: 'button',
        'aria-label': 'Следующий трек',
        onClick: (event) => {
          event.stopPropagation();
          buzz();
          const X = pickSource(l);
          X && mediaCmd('next', X.id);
        },
      },
      icon('skip-forward', 20)
    ),
    element = h(
      'button',
      {
        class: 'card mm hidden',
        type: 'button',
        onClick: () => o?.(),
      },
      mmCoverElement,
      h(
        'div',
        {
          class: 'mm-t',
        },
        W,
        J
      ),
      mmBtnButton,
      mmBtnButton2,
      h(
        'div',
        {
          class: 'mm-bar',
        },
        z
      )
    );
  let j = '';
  const g = () => {
      const x = pickSource(l);
      element.classList.toggle('hidden', !x || !x.title);
      if (!x) return;
      W.textContent = x.title || 'Без названия';
      J.textContent = [x.artist, x.name].filter(Boolean).join(' · ');
      const X = thumbUrl(x);
      X !== j &&
        ((j = X),
        clear(
          mmCoverElement,
          X
            ? h('img', {
                src: X,
                alt: '',
              })
            : placeholder(x, 22)
        ));
      clear(mmBtnButton, icon(x.playing ? 'pause' : 'play', 20));
      mmBtnButton2.disabled = !x.canNext;
      m();
    },
    m = () => {
      const x = pickSource(l);
      z.style.width = x?.duration > 0 ? (pos(x) / x.duration) * 100 + '%' : '0%';
    };
  onMedia((x) => {
    l = x;
    g();
  });
  setInterval(() => {
    if (element.isConnected && !document.hidden && !element.classList.contains('hidden')) m();
  }, 1000);
  return element;
}
export const playerTab = {
  title: 'Плеер',
  mount(root) {
    let l = null,
      D = false;
    const element = h('div', {
        class: 'mp',
      }),
      J = h('i'),
      mpBackdropElement = h(
        'div',
        {
          class: 'mp-backdrop',
        },
        J
      );
    document.querySelector('.m-app').before(mpBackdropElement);
    const mpSrcButton = h('button', {
        class: 'mp-src',
        type: 'button',
        onClick: () => R(),
      }),
      mpArtElement = h('div', {
        class: 'mp-art',
      }),
      mpKarElement = h('div', {
        class: 'mp-kar',
      }),
      mpStageElement = h(
        'div',
        {
          class: 'mp-stage',
        },
        mpArtElement,
        mpKarElement
      ),
      mpTitleElement = h('div', {
        class: 'mp-title',
      }),
      mpArtistElement = h('div', {
        class: 'mp-artist',
      }),
      mpRoundButton = h(
        'button',
        {
          class: 'mp-round',
          type: 'button',
          'aria-label': 'Караоке',
          onClick: () => {
            buzz();
            c.toggle();
          },
        },
        icon('mic-vocal', 22)
      ),
      mpRangeElement = h('input', {
        type: 'range',
        min: 0,
        max: 1000,
        value: 0,
        class: 'mp-range',
      }),
      F = h('span'),
      U = h('span'),
      mpCtlElement = h('div', {
        class: 'mp-ctl',
      }),
      mpRangeElement2 = h('input', {
        type: 'range',
        min: 0,
        max: 100,
        value: 0,
        class: 'mp-range vol',
      }),
      mpIcButton = h('button', {
        class: 'mp-ic',
        type: 'button',
        'aria-label': 'Без звука',
      }),
      mpPctElement = h('span', {
        class: 'mp-pct',
      }),
      mpVolhintElement = h('div', {
        class: 'tiny muted mp-volhint',
      }),
      mpListElement = h('div', {
        class: 'mp-list',
      }),
      q = [],
      y = {
        time: () => pos(pickSource(l)),
        paused: () => !pickSource(l)?.playing,
        duration: () => pickSource(l)?.duration || 0,
        seek: (k) => {
          const B = pickSource(l);
          if (B?.canSeek) mediaCmd('seek', B.id, k);
          else toast('Перемотка недоступна', 'Это приложение не даёт перематывать извне', 'info');
        },
        on: (k) => q.push(k),
        ready: () => new Promise((k) => setTimeout(k, 1500)),
        note: () =>
          pickSource(l)?.duration > 0
            ? null
            : 'Это приложение не сообщает позицию трека — подстройте текст кнопкой-прицелом в начале строки',
      },
      H = (k) =>
        k?.title ? '' + (k.browser ? 'npb:' : 'np:') + (k.artist || '') + '\n' + k.title : null,
      c = createKaraoke({
        clock: y,
        host: mpKarElement,
        track: () => {
          const B = pickSource(l),
            e = H(B);
          return e
            ? {
                path: e,
                title: [B.artist, B.title].filter(Boolean).join(' — '),
              }
            : null;
        },
        onToggle: (k) => {
          element.classList.toggle('kar-on', k);
          mpRoundButton.classList.toggle('active', k);
          if (k)
            root.closest('.m-content')?.scrollTo({
              top: 0,
              behavior: 'smooth',
            });
        },
      });
    let Q = null;
    mpRangeElement.addEventListener('input', () => {
      D = true;
      const k = pickSource(l);
      if (k?.duration) F.textContent = fmtTime((mpRangeElement.value / 1000) * k.duration);
      paintRange(mpRangeElement);
    });
    mpRangeElement.addEventListener('change', () => {
      const k = pickSource(l);
      D = false;
      k?.duration && (buzz(), mediaCmd('seek', k.id, (mpRangeElement.value / 1000) * k.duration));
    });
    let r = null,
      K = 0,
      Z = 0,
      Y = null;
    const G = (k) => {
      const B = pickSource(l);
      if (!B) return;
      K = Date.now() + 900;
      Y = {
        id: B.id,
        body: k,
      };
      if (Z) return;
      const e = () => {
        if (!Y) {
          Z = 0;
          return;
        }
        const b = Y;
        Y = null;
        setVolume(b.id, b.body);
        Z = setTimeout(e, 60);
      };
      e();
    };
    mpRangeElement2.addEventListener('input', () => {
      const k = +mpRangeElement2.value;
      mpPctElement.textContent = k + '%';
      paintRange(mpRangeElement2);
      G({
        volume: k,
      });
    });
    mpIcButton.addEventListener('click', () => {
      buzz();
      r &&
        r.scope !== 'none' &&
        ((r = {
          ...r,
          muted: !r.muted,
        }),
        v(),
        G({
          toggleMute: true,
        }));
    });
    let t = null;
    const A = onVolume((k) => {
      t = k;
      Date.now() >= K && ((r = k?.sources?.[pickSource(l)?.id] || null), v());
    });
    function v() {
      const k = !r || r.scope === 'none';
      mpRangeElement2.disabled = k;
      if (!k) mpRangeElement2.value = r.volume;
      paintRange(mpRangeElement2);
      mpPctElement.textContent = k ? '—' : r.muted ? 'выкл' : r.volume + '%';
      clear(mpIcButton, icon(volIconName(r), 20));
      mpVolhintElement.textContent = k
        ? 'У этого приложения нет своего звука'
        : r.scope === 'master'
          ? 'Общая громкость компьютера'
          : r.scope === 'inapp'
            ? 'Громкость внутри приложения'
            : 'Громкость приложения в микшере Windows';
    }
    let V = '';
    function a() {
      const k = pickSource(l);
      element.classList.toggle('empty-src', !k);
      const B = appIconUrl(k);
      clear(
        mpSrcButton,
        k
          ? [
              B
                ? h('img', {
                    src: B,
                    alt: '',
                    onError: (O) => O.target.remove(),
                  })
                : icon(k.internal ? 'circle-play' : 'app-window', 16),
              h('b', k.name),
              h('span', STATUS[k.status] || ''),
              (l?.sources?.length || 0) > 1 ? icon('chevron-down', 16) : null,
            ]
          : [icon('radio', 16), h('b', 'Сейчас играет')]
      );
      const e = thumbUrl(k);
      if (e !== V || !k) {
        V = e;
        if (e) {
          const O = h('img', {
            src: e,
            alt: '',
            onLoad: () =>
              tintFrom(O, (p0) => element.style.setProperty('--mp-tint', p0 || 'var(--accent)')),
          });
          clear(mpArtElement, O);
          J.style.backgroundImage = 'url("' + e + '")';
          mpBackdropElement.classList.add('on');
        } else
          (clear(mpArtElement, placeholder(k, 72)),
            mpBackdropElement.classList.remove('on'),
            element.style.setProperty('--mp-tint', 'var(--accent)'));
      }
      mpArtElement.classList.toggle('playing', !!k?.playing);
      if (!k) {
        mpTitleElement.textContent = 'Ничего не играет';
        mpArtistElement.textContent =
          l?.error ||
          'Включите музыку на компьютере — Яндекс Музыка, Spotify, YouTube, VK — и управляйте ею отсюда.';
        clear(mpCtlElement);
        mpRangeElement.disabled = true;
        F.textContent = U.textContent = '';
        C();
        return;
      }
      mpTitleElement.textContent = k.title || 'Без названия';
      mpArtistElement.textContent =
        [k.artist, k.album].filter(Boolean).join(' · ') || (k.browser ? 'в браузере' : '');
      mpRangeElement.disabled = !k.canSeek || !(k.duration > 0);
      const T = (p0, p1, p2, p3, p4, p5 = '') =>
        h(
          'button',
          {
            class: 'mp-b ' + p5,
            type: 'button',
            'aria-label': p1,
            disabled: !p4,
            onClick: () => {
              buzz();
              mediaCmd(p2, k.id, p3);
            },
          },
          icon(p0, p5 ? 30 : 24)
        );
      clear(
        mpCtlElement,
        T('rotate-ccw', 'Назад на 10 секунд', 'seekBy', -10, k.canSeek),
        T('skip-back', 'Предыдущий', 'prev', null, k.canPrev),
        T(
          k.playing ? 'pause' : 'play',
          'Играть или пауза',
          'toggle',
          null,
          k.canPlay || k.canPause,
          'main'
        ),
        T('skip-forward', 'Следующий', 'next', null, k.canNext),
        T('rotate-cw', 'Вперёд на 10 секунд', 'seekBy', 10, k.canSeek)
      );
      Date.now() >= K && ((r = t?.sources?.[k.id] || null), v());
      d();
      C();
    }
    function d() {
      const k = pickSource(l);
      if (!k) return;
      const B = pos(k);
      !D &&
        ((mpRangeElement.value = k.duration > 0 ? (B / k.duration) * 1000 : 0),
        (F.textContent = k.duration > 0 ? fmtTime(B) : ''),
        paintRange(mpRangeElement));
      U.textContent = k.duration > 0 ? '−' + fmtTime(Math.max(0, k.duration - B)) : '';
    }
    function C() {
      const k = l?.sources || [];
      clear(
        mpListElement,
        k.length > 1
          ? [
              h(
                'div',
                {
                  class: 'm-sec',
                },
                'Все источники'
              ),
              k.map(L),
            ]
          : null
      );
    }
    function L(k) {
      const B = thumbUrl(k),
        e = k.id === l.target;
      return h(
        'div',
        {
          class: ['mp-row', e && 'active'],
          onClick: () => w(k),
        },
        h(
          'div',
          {
            class: 'mp-row-cover',
          },
          B
            ? h('img', {
                src: B,
                alt: '',
              })
            : placeholder(k, 20)
        ),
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
            k.title || k.name
          ),
          h(
            'div',
            {
              class: 'small muted ellipsis',
            },
            [k.name, STATUS[k.status]].filter(Boolean).join(' · ')
          )
        ),
        h(
          'button',
          {
            class: 'mp-ic',
            type: 'button',
            'aria-label': 'Играть или пауза',
            onClick: (event) => {
              event.stopPropagation();
              buzz();
              mediaCmd('toggle', k.id);
            },
          },
          icon(k.playing ? 'pause' : 'play', 20)
        )
      );
    }
    const w = (k) => {
      if (k.id === l?.target) return;
      buzz();
      guard(() =>
        api.post('/media/select', {
          id: k.id,
        })
      );
    };
    function R() {
      const k = l?.sources || [];
      if (k.length < 2) return;
      mpListElement.scrollIntoView({
        behavior: 'smooth',
        block: 'start',
      });
    }
    clear(
      element,
      h(
        'div',
        {
          class: 'mp-top',
        },
        mpSrcButton
      ),
      mpStageElement,
      h(
        'div',
        {
          class: 'mp-info',
        },
        h(
          'div',
          {
            class: 'grow',
            style: {
              minWidth: 0,
            },
          },
          mpTitleElement,
          mpArtistElement
        ),
        mpRoundButton
      ),
      h(
        'div',
        {
          class: 'mp-seek',
        },
        mpRangeElement,
        h(
          'div',
          {
            class: 'mp-times',
          },
          F,
          U
        )
      ),
      mpCtlElement,
      h(
        'div',
        {
          class: 'mp-vol',
        },
        mpIcButton,
        mpRangeElement2,
        mpPctElement
      ),
      mpVolhintElement,
      mpListElement
    );
    clear(root, element);
    const N = (B) => {
      l = B;
      a();
      const e = H(pickSource(B));
      e !== Q && ((Q = e), c.trackChanged());
      for (const b of q) b();
    };
    this._off = onMedia(N);
    this._offVol = A;
    this._timer = setInterval(() => {
      if (root.classList.contains('active') && !document.hidden) d();
    }, 500);
  },
  show() {},
  back() {
    return false;
  },
};
export function paintRange(o) {
  const l = ((+o.value - +o.min) / (+o.max - +o.min || 1)) * 100;
  o.style.setProperty('--p', l + '%');
}
