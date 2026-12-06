import { api, qs } from '../api.js';
import {
  h,
  clear,
  icon,
  btn,
  iconBtn,
  duration,
  pickFiles,
  pickFolder,
  guard,
  toast,
  ctxMenu,
  tabs,
} from '../ui.js';
import { nowPane, bindPane, widgetsPane } from './nowplaying.js';
import { createKaraoke, mediaClock } from './karaoke.js';
const AUDIO = ['mp3', 'wav', 'ogg', 'flac', 'm4a', 'aac', 'opus', 'wma'],
  VIDEO = ['mp4', 'webm', 'mkv', 'mov', 'm4v', 'ogv', 'avi'],
  EXTS = [...AUDIO, ...VIDEO],
  BANDS = [32, 64, 125, 250, 500, 1000, 2000, 4000, 8000, 16000],
  PRESETS = {
    Ровно: [0, 0, 0, 0, 0, 0, 0, 0, 0, 0],
    Бас: [7, 6, 5, 3, 1, 0, 0, 0, 0, 0],
    Рок: [5, 4, 2, -1, -2, -1, 2, 4, 5, 5],
    Поп: [-1, 1, 3, 4, 3, 0, -1, -1, 0, 1],
    Электроника: [5, 4, 1, 0, -2, 2, 1, 2, 4, 5],
    Голос: [-3, -2, 0, 2, 4, 4, 3, 1, 0, -2],
    Классика: [4, 3, 2, 1, -1, -1, 0, 2, 3, 4],
    Наушники: [4, 2, 0, -1, 0, 1, 2, 3, 4, 5],
  },
  extOf = (o) => o.split('.').pop().toLowerCase(),
  nameOf = (o) =>
    o
      .split(/[\\/]/)
      .pop()
      .replace(/\.[^.]+$/, '');
export default {
  show(params) {
    this.open?.(params);
  },
  async mount(root, { params: params } = {}) {
    const parsed = JSON.parse(localStorage.getItem('player') || '{}');
    let W = parsed.list || [],
      J = Math.min(parsed.index ?? 0, Math.max(0, W.length - 1)),
      z = parsed.loop || 'all',
      P = !!parsed.shuffle,
      n = parsed.eq || PRESETS.Ровно,
      S = '';
    const plVideoElement = h('video', {
      class: 'pl-video',
      crossOrigin: 'anonymous',
      preload: 'metadata',
    });
    plVideoElement.volume = parsed.volume ?? 0.8;
    plVideoElement.playbackRate = parsed.rate || 1;
    const plVizElement = h('canvas', {
        class: 'pl-viz',
      }),
      plCoverElement = h('img', {
        class: 'pl-cover hidden',
        alt: '',
        onLoad: () => plCoverElement.classList.remove('hidden'),
        onError: () => plCoverElement.classList.add('hidden'),
      }),
      plStageElement = h(
        'div',
        {
          class: 'pl-stage',
        },
        plVideoElement,
        plVizElement,
        plCoverElement
      ),
      plTitleElement = h(
        'div',
        {
          class: 'pl-title ellipsis',
        },
        'Ничего не выбрано'
      ),
      F = h('div', {
        class: 'small muted ellipsis',
      }),
      plSeekElement = h('input', {
        type: 'range',
        min: 0,
        max: 1000,
        value: 0,
        class: 'pl-seek',
      }),
      f = h(
        'span',
        {
          class: 'small mono muted',
        },
        '00:00 / 00:00'
      ),
      plPlayButton = h(
        'button',
        {
          class: 'btn icon primary pl-play',
          title: 'Пауза/воспроизведение (пробел)',
        },
        icon('play')
      ),
      plListElement = h('div', {
        class: 'pl-list',
      }),
      plEqElement = h('div', {
        class: 'pl-eq hidden',
      }),
      I = h('input', {
        type: 'range',
        min: 0,
        max: 1,
        step: 0.01,
        value: plVideoElement.volume,
        style: {
          width: '110px',
        },
      }),
      element = iconBtn('repeat', 'Повтор', () => {
        z = {
          none: 'all',
          all: 'one',
          one: 'none',
        }[z];
        p2();
        v();
      }),
      element2 = iconBtn('shuffle', 'Перемешать', () => {
        P = !P;
        p2();
        v();
      }),
      y = h(
        'select',
        {
          class: 'select',
          style: {
            height: '30px',
            width: '78px',
          },
          onChange: () => {
            plVideoElement.playbackRate = +y.value;
            v();
          },
        },
        [0.5, 0.75, 1, 1.25, 1.5, 1.75, 2].map((p8) =>
          h(
            'option',
            {
              value: p8,
              selected: p8 === plVideoElement.playbackRate,
            },
            p8 + '×'
          )
        )
      ),
      H = createKaraoke({
        clock: mediaClock(plVideoElement),
        host: plStageElement,
        track: () =>
          plVideoElement.src && W[J]
            ? {
                path: W[J],
                title: nameOf(W[J]),
              }
            : null,
      }),
      element3 = iconBtn('mic-vocal', 'Караоке — текст песни из интернета (K)', () =>
        element3.classList.toggle('active', H.toggle())
      );
    new MutationObserver(() => element3.classList.toggle('active', H.open)).observe(H.el, {
      attributes: true,
      attributeFilter: ['class'],
    });
    const Q = h(
        'div',
        {
          class: 'pl',
        },
        h(
          'div',
          {
            class: 'pl-side',
          },
          h(
            'div',
            {
              class: 'row',
              style: {
                padding: '12px',
              },
            },
            btn('Файлы', {
              icon: 'file-plus',
              cls: 'sm',
              onClick: N,
            }),
            btn('Папка', {
              icon: 'folder-plus',
              cls: 'sm',
              onClick: k,
            }),
            h('div', {
              class: 'grow',
            }),
            iconBtn('trash-2', 'Очистить плейлист', () => {
              W = [];
              J = 0;
              plVideoElement.removeAttribute('src');
              plVideoElement.load();
              e();
              v();
              p5(true);
              H.trackChanged();
            })
          ),
          h(
            'div',
            {
              style: {
                padding: '0 12px 8px',
              },
            },
            h(
              'div',
              {
                class: 'search-box',
              },
              icon('search'),
              h('input', {
                class: 'input',
                placeholder: 'Поиск в плейлисте',
                onInput: (p8) => {
                  S = p8.target.value.toLowerCase();
                  e();
                },
              })
            )
          ),
          plListElement
        ),
        h(
          'div',
          {
            class: 'pl-main',
          },
          plStageElement,
          plEqElement,
          h(
            'div',
            {
              class: 'pl-controls',
            },
            h(
              'div',
              {
                class: 'row',
              },
              h(
                'div',
                {
                  class: 'grow',
                  style: {
                    minWidth: 0,
                  },
                },
                plTitleElement,
                F
              ),
              f
            ),
            plSeekElement,
            h(
              'div',
              {
                class: 'row',
              },
              element2,
              iconBtn('skip-back', 'Предыдущий', () => O()),
              plPlayButton,
              iconBtn('skip-forward', 'Следующий', () => T()),
              element,
              h('div', {
                class: 'grow',
              }),
              iconBtn('volume-2', 'Без звука', () => {
                plVideoElement.muted = !plVideoElement.muted;
              }),
              I,
              y,
              element3,
              iconBtn('sliders-horizontal', 'Эквалайзер', () => plEqElement.classList.toggle('hidden')),
              iconBtn('picture-in-picture-2', 'Картинка в картинке (видео поверх окон)', () => p1()),
              iconBtn('app-window', 'Виджет «Сейчас играет» на рабочий стол', () => A('widgets')),
              iconBtn('maximize', 'Во весь экран', () => plStageElement.requestFullscreen?.())
            )
          )
        )
      ),
      r = [
        ['local', 'Мой плеер', 'circle-play'],
        ['now', 'Сейчас играет', 'radio'],
        ['bind', 'Привязка и клавиши', 'link'],
        ['widgets', 'Виджеты', 'app-window'],
      ];
    let K = r.some(([p8]) => p8 === localStorage.getItem('player-tab'))
      ? localStorage.getItem('player-tab')
      : 'local';
    const Z = {
        local: Q,
      },
      plPanesElement = h(
        'div',
        {
          class: 'pl-panes',
        },
        Q
      ),
      G = tabs(r, K, (p8) => A(p8));
    clear(
      root,
      h(
        'div',
        {
          class: 'pl-top',
        },
        G
      ),
      plPanesElement
    );
    let t = null;
    function A(p8, p9 = {}) {
      K = p8;
      localStorage.setItem('player-tab', p8);
      G.set(p8);
      if (!Z[p8]) {
        const pp = h('div', {
          class: 'pl-scroll',
        });
        plPanesElement.append(pp);
        Z[p8] = pp;
        if (p8 === 'now')
          nowPane(pp, {
            localKaraoke: () => {
              A('local');
              if (!H.open) element3.click();
            },
          });
        else {
          if (p8 === 'bind') bindPane(pp);
          else {
            if (p8 === 'widgets') t = widgetsPane(pp, p9.widget);
          }
        }
      } else {
        if (p8 === 'widgets' && p9.widget) t?.select(p9.widget);
      }
      for (const [pE, po] of Object.entries(Z)) po.classList.toggle('hidden', pE !== p8);
    }
    this.open = (p8) => {
      if (p8?.tab && r.some(([p9]) => p9 === p8.tab)) A(p8.tab, p8);
    };
    A(K);
    const v = () =>
      localStorage.setItem(
        'player',
        JSON.stringify({
          list: W,
          index: J,
          loop: z,
          shuffle: P,
          eq: n,
          volume: plVideoElement.volume,
          rate: plVideoElement.playbackRate,
        })
      );
    let V = null,
      a = null,
      d = [];
    function C() {
      if (V) return;
      V = new AudioContext();
      const p8 = V.createMediaElementSource(plVideoElement);
      d = BANDS.map((pp, pE) => {
        const po = V.createBiquadFilter();
        po.type = pE === 0 ? 'lowshelf' : pE === BANDS.length - 1 ? 'highshelf' : 'peaking';
        po.frequency.value = pp;
        po.Q.value = 1.1;
        po.gain.value = n[pE] || 0;
        return po;
      });
      a = V.createAnalyser();
      a.fftSize = 256;
      let p9 = p8;
      for (const pp of d) {
        p9.connect(pp);
        p9 = pp;
      }
      p9.connect(a);
      a.connect(V.destination);
      R();
    }
    function L() {
      clear(
        plEqElement,
        h(
          'div',
          {
            class: 'row wrap',
          },
          Object.keys(PRESETS).map((p8) =>
            h(
              'span',
              {
                class: 'chip',
                onClick: () => {
                  n = [...PRESETS[p8]];
                  w();
                  L();
                  v();
                },
              },
              p8
            )
          )
        ),
        h(
          'div',
          {
            class: 'pl-bands',
          },
          BANDS.map((p8, p9) =>
            h(
              'div',
              {
                class: 'pl-band',
              },
              h('input', {
                type: 'range',
                min: -12,
                max: 12,
                step: 0.5,
                value: n[p9],
                orient: 'vertical',
                onInput: (pp) => {
                  n[p9] = +pp.target.value;
                  w();
                  v();
                },
              }),
              h(
                'span',
                {
                  class: 'tiny muted',
                },
                p8 >= 1000 ? p8 / 1000 + 'k' : p8
              )
            )
          )
        )
      );
    }
    const w = () => d.forEach((p8, p9) => (p8.gain.value = n[p9]));
    function R() {
      const p8 = plVizElement.getContext('2d'),
        p9 = new Uint8Array(a.frequencyBinCount);
      let pp = 0,
        pE = false;
      const po = () => {
          if (!pp) pp = requestAnimationFrame(pl);
        },
        pl = () => {
          pp = 0;
          if (
            !plVideoElement.classList.contains('audio') ||
            plVizElement.offsetParent === null ||
            document.hidden
          )
            return;
          const pD = !plVideoElement.paused;
          if (!pD && pE) return;
          pE = !pD;
          if (pD) po();
          const clientWidth = plVizElement.clientWidth,
            clientHeight = plVizElement.clientHeight,
            pz = devicePixelRatio || 1;
          plVizElement.width !== clientWidth * pz &&
            ((plVizElement.width = clientWidth * pz), (plVizElement.height = clientHeight * pz));
          p8.setTransform(pz, 0, 0, pz, 0, 0);
          p8.clearRect(0, 0, clientWidth, clientHeight);
          a.getByteFrequencyData(p9);
          const pP = 64,
            pn = clientWidth / pP,
            pS =
              getComputedStyle(document.documentElement).getPropertyValue('--accent').trim() ||
              '#7c5cff';
          for (let pj = 0; pj < pP; pj++) {
            const pg = p9[Math.floor((pj / pP) * p9.length * 0.85)] / 255,
              pm = Math.max(3, pg * clientHeight * 0.8);
            p8.fillStyle = pS;
            p8.globalAlpha = 0.35 + pg * 0.65;
            p8.beginPath();
            p8.roundRect(pj * pn + 2, (clientHeight - pm) / 2, pn - 4, pm, 3);
            p8.fill();
          }
          p8.globalAlpha = 1;
        };
      plVideoElement.addEventListener('play', po);
      document.addEventListener('visibilitychange', po);
      new IntersectionObserver(po).observe(plVizElement);
      po();
    }
    async function N() {
      const p8 = await pickFiles({
        multi: true,
        title: 'Музыка и видео',
        filters: [
          {
            name: 'Медиа',
            extensions: EXTS,
          },
        ],
      });
      B(p8);
    }
    async function k() {
      const p8 = await pickFolder('Папка с музыкой или видео');
      if (!p8) return;
      const p9 = await guard(() =>
        api.get(
          '/fs/search?' +
            qs({
              root: p8,
              q: '*',
              limit: 5000,
            })
        )
      );
      if (p9)
        B(
          p9.items
            .filter((pp) => !pp.isDir && EXTS.includes(pp.ext.slice(1)))
            .map((pp) => pp.path)
            .sort((pp, right) =>
              pp.localeCompare(right, 'ru', {
                numeric: true,
              })
            )
        );
    }
    function B(p8) {
      const p9 = p8.filter((pE) => EXTS.includes(extOf(pE)) && !W.includes(pE));
      if (!p9.length) return;
      const pp = !W.length;
      W.push(...p9);
      v();
      e();
      toast('Добавлено в плейлист', p9.length + ' файл(ов)', 'success', null, 1500);
      if (pp) b(0);
    }
    function e() {
      clear(
        plListElement,
        W.length
          ? W.map((p8, p9) =>
              S && !p8.toLowerCase().includes(S)
                ? null
                : h(
                    'div',
                    {
                      class: ['pl-item', p9 === J && 'active'],
                      onDblclick: () => b(p9),
                      onContextmenu: (pp) =>
                        ctxMenu(pp, [
                          {
                            label: 'Воспроизвести',
                            icon: 'play',
                            onClick: () => b(p9),
                          },
                          {
                            label: 'Показать в папке',
                            icon: 'folder-search',
                            onClick: () => window.omni.invoke('shell:show', p8),
                          },
                          {
                            label: 'Убрать из плейлиста',
                            icon: 'x',
                            danger: true,
                            onClick: () => {
                              W.splice(p9, 1);
                              if (p9 < J) J--;
                              v();
                              e();
                            },
                          },
                        ]),
                    },
                    icon(VIDEO.includes(extOf(p8)) ? 'film' : 'music', 14),
                    h(
                      'span',
                      {
                        class: 'ellipsis grow',
                      },
                      nameOf(p8)
                    ),
                    p9 === J && !plVideoElement.paused ? icon('audio-lines', 14) : null
                  )
            )
          : h(
              'div',
              {
                class: 'empty small',
              },
              icon('list-music'),
              'Добавьте файлы или папку',
              h(
                'div',
                {
                  class: 'tiny',
                },
                'или перетащите их сюда'
              )
            )
      );
    }
    function b(p8) {
      if (!W.length) return;
      J = (p8 + W.length) % W.length;
      const p9 = W[J],
        pp = VIDEO.includes(extOf(p9));
      plVideoElement.classList.toggle('audio', !pp);
      plVizElement.classList.toggle('hidden', pp);
      plVideoElement.src = api.url('/media?path=' + encodeURIComponent(p9));
      plCoverElement.classList.add('hidden');
      if (!pp) plCoverElement.src = api.url('/fs/thumb?size=512&path=' + encodeURIComponent(p9));
      else plCoverElement.removeAttribute('src');
      C();
      V.resume();
      plVideoElement.play().catch((error) => {
        if (error?.name !== 'AbortError')
          toast('Не удалось воспроизвести', nameOf(p9) + ': ' + error.message, 'error');
      });
      plTitleElement.textContent = nameOf(p9);
      F.textContent = p9;
      v();
      e();
      H.trackChanged();
    }
    function T(p8 = false) {
      if (!W.length) return;
      if (p8 && z === 'one') return b(J);
      if (P) return b(Math.floor(Math.random() * W.length));
      if (p8 && z === 'none' && J === W.length - 1) return;
      b(J + 1);
    }
    const O = () => (plVideoElement.currentTime > 3 ? (plVideoElement.currentTime = 0) : b(J - 1)),
      p0 = () => {
        if (!plVideoElement.src) return b(J);
        C();
        V.resume();
        plVideoElement.paused ? plVideoElement.play() : plVideoElement.pause();
      };
    async function p1() {
      try {
        if (document.pictureInPictureElement) await document.exitPictureInPicture();
        else {
          if (!plVideoElement.classList.contains('audio') && plVideoElement.src)
            await plVideoElement.requestPictureInPicture();
          else
            toast(
              'Картинка в картинке',
              'Доступно для видео. Для музыки используйте мини-плеер.',
              'info'
            );
        }
      } catch (p8) {
        toast('PiP недоступен', p8.message, 'warning');
      }
    }
    function p2() {
      element.classList.toggle('active', z !== 'none');
      clear(element, icon(z === 'one' ? 'repeat-1' : 'repeat'));
      element.title = {
        none: 'Без повтора',
        all: 'Повтор плейлиста',
        one: 'Повтор трека',
      }[z];
      element2.classList.toggle('active', P);
    }
    let p3 = 0,
      p4 = true;
    function p5(p8) {
      if (!p4) return;
      const p9 = Date.now();
      if (!p8 && p9 - p3 < 2000) return;
      p3 = p9;
      const pp = {
        hasTrack: !!plVideoElement.src,
        playing: !plVideoElement.paused,
        title: plTitleElement.textContent,
        artist: W[J] ? W[J].split(/[\\/]/).slice(-2, -1)[0] : '',
        position: plVideoElement.currentTime || 0,
        duration: plVideoElement.duration || 0,
        rate: plVideoElement.playbackRate || 1,
        video: !plVideoElement.classList.contains('audio'),
        volume: plVideoElement.volume,
        muted: plVideoElement.muted,
        path: plVideoElement.src ? W[J] || null : null,
        owner: 'player',
      };
      api.post('/media/internal', pp).catch(() => {});
      if ('mediaSession' in navigator && p8) {
        navigator.mediaSession.playbackState = pp.hasTrack
          ? pp.playing
            ? 'playing'
            : 'paused'
          : 'none';
        if (pp.hasTrack && navigator.mediaSession.metadata?.title !== pp.title)
          navigator.mediaSession.metadata = new MediaMetadata({
            title: pp.title,
            artist: pp.artist,
            album: 'OmniSliv',
          });
      }
    }
    const p6 = ({ cmd: p8, value: p9, owner: pp }) => {
      if (pp && pp !== 'player') return;
      if (p8 === 'toggle') p0();
      else {
        if (p8 === 'play') {
          if (plVideoElement.paused) p0();
        } else {
          if (p8 === 'pause') plVideoElement.pause();
          else {
            if (p8 === 'next') T();
            else {
              if (p8 === 'prev') O();
              else {
                if (p8 === 'stop') (plVideoElement.pause(), (plVideoElement.currentTime = 0));
                else {
                  if (p8 === 'seek' && plVideoElement.duration)
                    plVideoElement.currentTime = Math.max(0, Math.min(plVideoElement.duration, p9));
                  else {
                    if (p8 === 'volume') plVideoElement.volume = Math.max(0, Math.min(1, +p9 || 0));
                    else {
                      if (p8 === 'mute') plVideoElement.muted = !!p9;
                    }
                  }
                }
              }
            }
          }
        }
      }
    };
    api.on('media.internal', p6);
    const p7 = () => {
      if (!('mediaSession' in navigator)) return;
      for (const [p8, p9] of [
        ['play', 'play'],
        ['pause', 'pause'],
        ['nexttrack', 'next'],
        ['previoustrack', 'prev'],
        ['stop', 'stop'],
        ['seekforward', null],
        ['seekbackward', null],
      ]) {
        try {
          navigator.mediaSession.setActionHandler(
            p8,
            p9
              ? () =>
                  p6({
                    cmd: p9,
                  })
              : null
          );
        } catch {}
      }
    };
    p7();
    window.addEventListener('omni:internal-play', (p8) => {
      if (p8.detail !== 'player') {
        p4 = false;
        if (!plVideoElement.paused) plVideoElement.pause();
      }
    });
    plVideoElement.addEventListener('timeupdate', () => {
      if (plVideoElement.duration)
        plSeekElement.value = (plVideoElement.currentTime / plVideoElement.duration) * 1000;
      f.textContent =
        duration(plVideoElement.currentTime * 1000) +
        ' / ' +
        duration((plVideoElement.duration || 0) * 1000);
      p5();
    });
    plVideoElement.addEventListener('play', () => {
      clear(plPlayButton, icon('pause'));
      e();
      p4 = true;
      p5(true);
      p7();
      window.dispatchEvent(
        new CustomEvent('omni:internal-play', {
          detail: 'player',
        })
      );
    });
    plVideoElement.addEventListener('pause', () => {
      clear(plPlayButton, icon('play'));
      e();
      p5(true);
    });
    plVideoElement.addEventListener('ended', () => T(true));
    plVideoElement.addEventListener('error', () => {
      if (plVideoElement.src)
        toast(
          'Формат не поддерживается',
          nameOf(W[J] || '') + '. Chromium не умеет некоторые кодеки (например, AVI/WMA).',
          'warning'
        );
    });
    plVideoElement.addEventListener('click', p0);
    plVideoElement.addEventListener('dblclick', () => plStageElement.requestFullscreen?.());
    plSeekElement.addEventListener('input', () => {
      if (plVideoElement.duration)
        plVideoElement.currentTime = (plSeekElement.value / 1000) * plVideoElement.duration;
    });
    I.addEventListener('input', () => {
      plVideoElement.volume = +I.value;
      v();
    });
    plVideoElement.addEventListener('volumechange', () => {
      I.value = plVideoElement.volume;
      v();
      p5(true);
    });
    plPlayButton.addEventListener('click', p0);
    window.omni.on('player:cmd', p6);
    plVideoElement.addEventListener('seeked', () => p5(true));
    plVideoElement.addEventListener('ratechange', () => p5(true));
    plVideoElement.addEventListener('loadedmetadata', () => p5(true));
    root.addEventListener('keydown', (p8) => {
      if (p8.target.closest('input, textarea, select')) return;
      if (p8.code === 'Space') (p8.preventDefault(), p0());
      else {
        if (p8.key === 'ArrowRight') plVideoElement.currentTime += 5;
        else {
          if (p8.key === 'ArrowLeft') plVideoElement.currentTime -= 5;
          else {
            if (p8.key === 'ArrowUp')
              ((plVideoElement.volume = Math.min(1, plVideoElement.volume + 0.05)),
                (I.value = plVideoElement.volume));
            else {
              if (p8.key === 'ArrowDown')
                ((plVideoElement.volume = Math.max(0, plVideoElement.volume - 0.05)),
                  (I.value = plVideoElement.volume));
              else {
                if (p8.code === 'KeyK' && !p8.ctrlKey && !p8.altKey && !p8.metaKey) element3.click();
              }
            }
          }
        }
      }
    });
    root.tabIndex = 0;
    plListElement.addEventListener('dragover', (p8) => {
      p8.preventDefault();
      p8.stopPropagation();
    });
    plListElement.addEventListener('drop', (p8) => {
      p8.preventDefault();
      p8.stopPropagation();
      B([...p8.dataTransfer.files].map((p9) => window.omni.pathForFile(p9)));
    });
    p2();
    L();
    e();
    if (W[J])
      ((plTitleElement.textContent = nameOf(W[J])),
        (F.textContent = W[J]),
        plVideoElement.classList.toggle('audio', !VIDEO.includes(extOf(W[J]))));
    else plVideoElement.classList.add('audio');
  },
};
