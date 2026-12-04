import { api, qs } from '../api.js';
import {
  h,
  clear,
  icon,
  btn,
  iconBtn,
  bytes,
  guard,
  toast,
  confirmDialog,
  renderMd,
  relTime,
  keyOf,
  copy,
  ctxMenu,
} from '../ui.js';
import { loadMonaco, monacoTheme, langFor } from '../monaco.js';
import { extractUrls, normalizeUrl, detectEmbed } from '../links.js';
const HISTORY = 'linkhistory',
  HISTORY_MAX = 300,
  IMG_EXT = /\.(png|jpe?g|jfif|gif|webp|bmp|svg|ico|avif|apng)(\?|#|$)/i,
  KIND = {
    image: ['image', 'Картинка'],
    video: ['film', 'Видео'],
    audio: ['music', 'Аудио'],
    hls: ['radio-tower', 'Поток HLS'],
    dash: ['radio-tower', 'Поток DASH'],
    embed: ['tv', 'Плеер'],
    pdf: ['file-text', 'PDF'],
    text: ['file-code-2', 'Текст'],
    html: ['globe', 'Страница'],
    file: ['file', 'Файл'],
    error: ['alert-triangle', 'Ошибка'],
  },
  isElectron =
    !!window.omni?.pathForFile && typeof document.createElement('webview').reload === 'function',
  proxy = (o) =>
    api.url(
      '/link/proxy?' +
        qs({
          url: o,
        })
    ),
  embedPage = (o) =>
    api
      .url(
        '/link/embed?' +
          qs({
            src: o,
          })
      )
      .replace('//127.0.0.1:', '//localhost:'),
  hostOf = (o) => {
    try {
      return new URL(o).hostname.replace(/^www\./, '');
    } catch {
      return o;
    }
  },
  fnv = (o) => {
    let l = 2166136261;
    for (const D of o) {
      l ^= D.codePointAt(0);
      l = Math.imul(l, 16777619) >>> 0;
    }
    return 'l' + l.toString(16) + o.length.toString(36);
  },
  libs = {};
function loadLib(o, l) {
  if (window[l]) return Promise.resolve(window[l]);
  return (libs[o] ||= new Promise((D, W) => {
    const define = window.define;
    window.define = undefined;
    const z = document.createElement('script');
    z.src = new URL('../../vendor/' + o, import.meta.url).href;
    z.onload = () => {
      window.define = define;
      window[l] ? D(window[l]) : W(new Error(o + ': нет ' + l));
    };
    z.onerror = () => {
      window.define = define;
      delete libs[o];
      W(new Error('Не удалось загрузить ' + o));
    };
    document.head.appendChild(z);
  }));
}
export default {
  async mount(root, { navigate: navigate }) {
    let D = null,
      W = 0,
      J = [],
      z = [],
      P = '',
      n = true,
      S = '',
      j = null,
      g = (() => {
        try {
          return localStorage.getItem('linkview-side') !== '0';
        } catch {
          return true;
        }
      })();
    const m = h('input', {
        class: 'input grow',
        placeholder: 'Вставьте ссылку (или несколько — получится галерея) и нажмите Enter',
        spellcheck: false,
      }),
      lvTitleElement = h('div', {
        class: 'lv-title',
      }),
      lvActionsElement = h('div', {
        class: 'row lv-actions',
      }),
      lvClipElement = h('div', {
        class: 'lv-clip hidden',
      }),
      lvStageElement = h('div', {
        class: 'lv-stage',
      }),
      lvStripElement = h('div', {
        class: 'lv-strip hidden',
      }),
      lvHistListElement = h('div', {
        class: 'list lv-hist-list',
      }),
      element = h(
        'div',
        {
          class: ['lv-side', !g && 'hidden'],
        },
        h(
          'div',
          {
            class: 'row lv-side-head',
          },
          h('b', 'История'),
          h('div', {
            class: 'grow',
          }),
          iconBtn('trash-2', 'Очистить историю', w)
        ),
        h('input', {
          class: 'input sm',
          placeholder: 'Поиск по истории',
          onInput: (p1) => {
            P = p1.target.value.toLowerCase();
            k();
          },
        }),
        lvHistListElement
      );
    m.addEventListener('keydown', (p1) => {
      if (p1.key === 'Enter') M(m.value);
    });
    clear(
      root,
      h(
        'div',
        {
          class: 'lv',
        },
        h(
          'div',
          {
            class: 'toolbar lv-bar',
          },
          iconBtn('history', 'История', () => {
            g = !g;
            element.classList.toggle('hidden', !g);
            try {
              localStorage.setItem('linkview-side', g ? '1' : '0');
            } catch {}
          }),
          icon('link', 16),
          m,
          iconBtn('clipboard-paste', 'Вставить из буфера обмена', async () =>
            M(await window.omni.invoke('clipboard:read'))
          ),
          btn('Открыть', {
            cls: 'primary sm',
            icon: 'arrow-right',
            onClick: () => M(m.value),
          })
        ),
        lvClipElement,
        h(
          'div',
          {
            class: 'lv-head',
          },
          lvTitleElement,
          lvActionsElement
        ),
        h(
          'div',
          {
            class: 'lv-body',
          },
          element,
          h(
            'div',
            {
              class: 'lv-main',
            },
            lvStageElement,
            lvStripElement
          )
        )
      )
    );
    function M(p1) {
      const p2 = extractUrls(p1);
      if (!p2.length) {
        const p3 = normalizeUrl(p1);
        if (p3) p2.push(p3);
      }
      if (!p2.length)
        return toast(
          'Нет ссылки',
          'Вставьте адрес, начинающийся с http://, https:// или www.',
          'warning'
        );
      I(p2);
    }
    function I(p1, p2 = 0) {
      p1 = p1.map((p3) => normalizeUrl(p3)).filter(Boolean);
      if (!p1.length) return;
      S = p1.join(' ');
      b();
      D = {
        urls: p1,
        idx: 0,
        cache: {},
      };
      m.value = p1.length === 1 ? p1[0] : p1.join(' ');
      d();
      q(Math.min(p2, p1.length - 1));
      if (p1.length > 1)
        L({
          url: p1[0],
          urls: p1,
          title: 'Галерея: ' + p1.length + ' ссылок',
          kind: 'gallery',
        });
    }
    async function u(p1) {
      if (D.cache[p1]) return D.cache[p1];
      let p2 = detectEmbed(p1),
        p3;
      if (p2)
        ((p3 = {
          url: p1,
          kind: 'embed',
          embed: p2,
          title: p2.name,
          image: p2.thumb,
          host: hostOf(p1),
        }),
          api
            .get(
              '/link/info?' +
                qs({
                  url: p1,
                })
            )
            .then((p4) => {
              if (p4.title) p3.title = p4.title;
              p3.image ||= p4.image;
              p3.info = p4;
              if (D?.urls[D.idx] === p1) H(p3);
              L(p3);
            })
            .catch(() => {}));
      else {
        const p4 = await api.get(
          '/link/info?' +
            qs({
              url: p1,
            })
        );
        p2 = p4.finalUrl !== p1 ? detectEmbed(p4.finalUrl) : null;
        if (p2)
          p3 = {
            url: p1,
            kind: 'embed',
            embed: p2,
            title: p4.title || p2.name,
            image: p4.image || p2.thumb,
            host: hostOf(p4.finalUrl),
            info: p4,
          };
        else
          p3 = {
            url: p1,
            kind: p4.kind,
            info: p4,
            title: p4.title || p4.fileName || p4.host,
            image: p4.kind === 'image' ? p4.finalUrl : p4.image,
            host: p4.host,
          };
      }
      D.cache[p1] = p3;
      return p3;
    }
    async function q(p1) {
      if (!D) return;
      const p2 = ++W;
      D.idx = (p1 + D.urls.length) % D.urls.length;
      const p3 = D.urls[D.idx];
      d();
      y();
      clear(
        lvTitleElement,
        h('span', {
          class: 'spinner',
        }),
        h(
          'span',
          {
            class: 'ellipsis muted',
          },
          p3
        )
      );
      clear(lvActionsElement);
      clear(
        lvStageElement,
        h(
          'div',
          {
            class: 'empty',
          },
          h('span', {
            class: 'spinner',
          }),
          h('div', 'Смотрю, что по ссылке…')
        )
      );
      let p4;
      try {
        p4 = await u(p3);
      } catch (p5) {
        p4 = {
          url: p3,
          kind: 'error',
          error: p5.message,
          title: hostOf(p3),
          host: hostOf(p3),
        };
      }
      if (p2 !== W) return;
      H(p4);
      try {
        await r(p4, p2);
      } catch (p6) {
        console.error(p6);
        if (p2 === W) clear(lvStageElement, V(p4, p6.message));
      }
      if (p4.kind !== 'error' && D?.urls.length === 1) L(p4);
    }
    function y() {
      for (const p1 of J.splice(0)) {
        try {
          p1();
        } catch {}
      }
      j = null;
    }
    function H(p1) {
      const [p2, p3] = KIND[p1.kind] || KIND.file,
        p4 = p1.info || {};
      clear(
        lvTitleElement,
        h(
          'span',
          {
            class: 'badge accent',
          },
          icon(p2, 12),
          p1.kind === 'embed' ? p1.embed.name : p3
        ),
        h(
          'b',
          {
            class: 'ellipsis',
            title: p1.title,
          },
          p1.title || p1.url
        ),
        h(
          'span',
          {
            class: 'muted small ellipsis',
          },
          [p1.host, p4.size ? bytes(p4.size) : null, p4.contentType].filter(Boolean).join(' · ')
        ),
        D.urls.length > 1
          ? h(
              'span',
              {
                class: 'badge',
              },
              D.idx + 1 + ' / ' + D.urls.length
            )
          : null
      );
      const p5 = [];
      if (['video', 'hls', 'dash'].includes(p1.kind))
        p5.push(iconBtn('picture-in-picture-2', 'Картинка в картинке (видео поверх окон)', Q));
      if (p1.kind === 'html' || p1.kind === 'error' || p1.kind === 'file')
        p5.push(
          btn('Открыть здесь', {
            cls: 'sm',
            icon: 'app-window',
            onClick: () => a(p1),
          })
        );
      p5.push(
        iconBtn('copy', 'Копировать ссылку', () => copy(p1.url, 'Ссылка скопирована')),
        iconBtn('external-link', 'Открыть в браузере', () =>
          window.omni.invoke('shell:external', p1.url)
        )
      );
      if (D.urls.length > 1)
        p5.push(
          h('div', {
            class: 'sep-v',
          }),
          iconBtn('chevron-left', 'Предыдущая (←)', () => q(D.idx - 1)),
          iconBtn('chevron-right', 'Следующая (→)', () => q(D.idx + 1))
        );
      p5.push(iconBtn('x', 'Закрыть', c));
      clear(lvActionsElement, p5);
    }
    function c() {
      W++;
      y();
      D = null;
      m.value = '';
      d();
      B();
    }
    async function Q() {
      try {
        if (document.pictureInPictureElement) await document.exitPictureInPicture();
        else {
          if (j) await j.requestPictureInPicture();
        }
      } catch (p1) {
        toast('PiP недоступен', p1.message, 'warning');
      }
    }
    async function r(p1, p2) {
      const p3 = p1.info || {},
        p4 = p3.finalUrl || p1.url;
      switch (p1.kind) {
        case 'image':
          return clear(lvStageElement, K(p4));
        case 'video':
        case 'audio':
          return clear(lvStageElement, Z(p1, p4, p1.kind));
        case 'hls':
        case 'dash':
          return clear(lvStageElement, await Y(p1, p4, p2));
        case 'embed':
          return clear(lvStageElement, G(p1));
        case 'pdf':
          return clear(
            lvStageElement,
            h('iframe', {
              class: 'lv-frame',
              src: proxy(p4),
            })
          );
        case 'text':
          return t(p1, p4, p2);
        case 'html':
          return clear(lvStageElement, A(p1));
        case 'error':
          return clear(lvStageElement, V(p1, p1.error));
        default:
          return clear(lvStageElement, v(p1));
      }
    }
    function K(p1) {
      const p2 = h('img', {
          class: 'lv-img',
          draggable: false,
          alt: '',
        }),
        p3 = h('div', {
          class: 'lv-zoom badge',
        }),
        p4 = h(
          'div',
          {
            class: 'lv-imgwrap checker',
          },
          p2,
          p3
        );
      let p5 = 1,
        p6 = 0,
        p7 = 0,
        p8 = 0,
        p9 = true,
        pp = false;
      const pE = () =>
          p8 % 180 ? [p2.naturalHeight, p2.naturalWidth] : [p2.naturalWidth, p2.naturalHeight],
        po = () => {
          const naturalWidth = p2.naturalWidth,
            pz = p2.naturalHeight;
          p2.style.transform =
            'translate(' +
            p6 +
            'px, ' +
            p7 +
            'px) scale(' +
            p5 +
            ') translate(' +
            pE()[0] / 2 +
            'px, ' +
            pE()[1] / 2 +
            'px) rotate(' +
            p8 +
            'deg) translate(' +
            -naturalWidth / 2 +
            'px, ' +
            -pz / 2 +
            'px)';
          p3.textContent = naturalWidth + '×' + pz + ' · ' + Math.round(p5 * 100) + '%';
        },
        pl = () => {
          const [pJ, pz] = pE();
          if (!pJ) return;
          const clientWidth = p4.clientWidth,
            pn = p4.clientHeight;
          p5 = Math.min((clientWidth - 24) / pJ, (pn - 24) / pz, 1);
          p6 = (clientWidth - pJ * p5) / 2;
          p7 = (pn - pz * p5) / 2;
          p9 = true;
          po();
        },
        pD = (pJ, pz = p4.clientWidth / 2, pP = p4.clientHeight / 2) => {
          const pn = Math.min(40, Math.max(0.02, p5 * pJ));
          p6 = pz - (pz - p6) * (pn / p5);
          p7 = pP - (pP - p7) * (pn / p5);
          p5 = pn;
          p9 = false;
          po();
        };
      p2.onload = () => pl();
      p2.onerror = () => {
        if (!pp) ((pp = true), (p2.src = proxy(p1)));
        else
          clear(
            p4,
            h(
              'div',
              {
                class: 'empty',
              },
              icon('image-off'),
              h('b', 'Картинка не открылась'),
              h('div', 'Формат не поддерживается или сайт не отдаёт файл.')
            )
          );
      };
      p2.src = p1;
      p4.addEventListener(
        'wheel',
        (event) => {
          event.preventDefault();
          const pz = p4.getBoundingClientRect();
          pD(event.deltaY < 0 ? 1.15 : 1 / 1.15, event.clientX - pz.left, event.clientY - pz.top);
        },
        {
          passive: false,
        }
      );
      p4.addEventListener('pointerdown', (event) => {
        if (event.button !== 0) return;
        const pz = event.clientX - p6,
          pP = event.clientY - p7;
        p4.setPointerCapture(event.pointerId);
        p4.classList.add('drag');
        const pn = (pj) => {
            p6 = pj.clientX - pz;
            p7 = pj.clientY - pP;
            p9 = false;
            po();
          },
          pS = () => {
            p4.classList.remove('drag');
            p4.removeEventListener('pointermove', pn);
            p4.removeEventListener('pointerup', pS);
          };
        p4.addEventListener('pointermove', pn);
        p4.addEventListener('pointerup', pS);
      });
      p4.addEventListener('dblclick', (event) => {
        if (p9 || p5 < 0.99 || p5 > 1.01) {
          const pz = p4.getBoundingClientRect();
          pD(1 / p5, event.clientX - pz.left, event.clientY - pz.top);
        } else pl();
      });
      const resizeObserver = new ResizeObserver(() => p9 && pl());
      resizeObserver.observe(p4);
      J.push(() => resizeObserver.disconnect());
      O = (pJ) => {
        if (pJ === '+' || pJ === '=') pD(1.25);
        else {
          if (pJ === '-') pD(0.8);
          else {
            if (pJ === '0') pl();
            else {
              if (pJ === 'r') ((p8 = (p8 + 90) % 360), pl());
              else return false;
            }
          }
        }
        return true;
      };
      J.push(() => (O = null));
      lvActionsElement.prepend(
        iconBtn('zoom-in', 'Приблизить (+)', () => pD(1.25)),
        iconBtn('zoom-out', 'Отдалить (−)', () => pD(0.8)),
        iconBtn('maximize', 'По размеру окна (0)', pl),
        iconBtn('scan', '100%', () => pD(1 / p5)),
        iconBtn('rotate-cw', 'Повернуть (R)', () => {
          p8 = (p8 + 90) % 360;
          pl();
        }),
        h('div', {
          class: 'sep-v',
        })
      );
      return p4;
    }
    function Z(p1, p2, p3) {
      const p4 = p3 === 'video',
        p5 = h(p4 ? 'video' : 'audio', {
          class: p4 ? 'lv-video' : 'lv-audio',
          controls: true,
          autoplay: true,
          playsInline: true,
          preload: 'metadata',
        });
      let p6 = false;
      p5.addEventListener('error', () => {
        if (!p6) ((p6 = true), (p5.src = proxy(p2)), p5.play().catch(() => {}));
        else
          toast(
            'Не удалось воспроизвести',
            'Формат не поддерживается Chromium или сайт не отдаёт файл.',
            'warning'
          );
      });
      p5.src = p2;
      J.push(() => {
        p5.pause();
        p5.removeAttribute('src');
        p5.load();
      });
      if (p4)
        return (
          (j = p5),
          h(
            'div',
            {
              class: 'lv-center',
            },
            p5
          )
        );
      return h(
        'div',
        {
          class: 'lv-center',
        },
        h(
          'div',
          {
            class: 'card col lv-audio-card',
          },
          p1.info?.image
            ? h('img', {
                class: 'lv-cover',
                src: p1.info.image,
              })
            : icon('music', 56),
          h(
            'b',
            {
              class: 'ellipsis',
            },
            p1.title
          ),
          h(
            'div',
            {
              class: 'muted small',
            },
            p1.host
          ),
          p5
        )
      );
    }
    async function Y(p1, p2, p3) {
      const p4 = h('video', {
        class: 'lv-video',
        controls: true,
        autoplay: true,
        playsInline: true,
      });
      j = p4;
      const p5 = h('select', {
          class: 'select sm hidden',
          title: 'Качество',
        }),
        p6 = (p8) => (/^https?:/i.test(p8) && !p8.includes('/api/link/proxy') ? proxy(p8) : p8),
        p7 = (p8) => p3 === W && clear(lvStageElement, V(p1, p8));
      if (p1.kind === 'hls') {
        const p8 = await loadLib('hls-1.5.20.min.js', 'Hls');
        if (!p8.isSupported()) throw new Error('HLS не поддерживается (нет MediaSource)');
        const p9 = new p8({
          xhrSetup: (pp, pE) => {
            const po = p6(pE);
            if (po !== pE) pp.open('GET', po, true);
          },
          enableWorker: true,
        });
        p9.on(p8.Events.MANIFEST_PARSED, (pp, pE) => {
          if (pE.levels.length < 2) return;
          clear(
            p5,
            h(
              'option',
              {
                value: -1,
              },
              'Авто'
            ),
            pE.levels
              .map((po, pl) =>
                h(
                  'option',
                  {
                    value: pl,
                  },
                  po.height ? po.height + 'p' : Math.round(po.bitrate / 1000) + ' кбит/с'
                )
              )
              .reverse()
          );
          p5.classList.remove('hidden');
        });
        p5.onchange = () => (p9.currentLevel = +p5.value);
        p9.on(p8.Events.ERROR, (pp, pE) => {
          if (!pE.fatal) return;
          if (pE.type === p8.ErrorTypes.MEDIA_ERROR) p9.recoverMediaError();
          else
            p7(
              'Поток не загрузился: ' +
                pE.details +
                (pE.response?.code ? ' (HTTP ' + pE.response.code + ')' : '')
            );
        });
        p9.loadSource(p2);
        p9.attachMedia(p4);
        J.push(() => p9.destroy());
      } else {
        const pp = await loadLib('dash.mediaplayer-4.7.4.min.js', 'dashjs'),
          pE = pp.MediaPlayer().create();
        pE.extend(
          'RequestModifier',
          () => ({
            modifyRequestHeader: (po) => po,
            modifyRequestURL: p6,
          }),
          true
        );
        pE.updateSettings({
          debug: {
            logLevel: pp.Debug.LOG_LEVEL_WARNING,
          },
        });
        pE.on(pp.MediaPlayer.events.ERROR, (po) =>
          p7('Поток не загрузился: ' + (po.error?.message || po.error?.code || 'ошибка'))
        );
        pE.on(pp.MediaPlayer.events.STREAM_INITIALIZED, () => {
          const po = pE.getBitrateInfoListFor('video') || [];
          if (po.length < 2) return;
          clear(
            p5,
            h(
              'option',
              {
                value: -1,
              },
              'Авто'
            ),
            po
              .map((pl) =>
                h(
                  'option',
                  {
                    value: pl.qualityIndex,
                  },
                  pl.height ? pl.height + 'p' : Math.round(pl.bitrate / 1000) + ' кбит/с'
                )
              )
              .reverse()
          );
          p5.classList.remove('hidden');
        });
        p5.onchange = () => {
          const po = +p5.value < 0;
          pE.updateSettings({
            streaming: {
              abr: {
                autoSwitchBitrate: {
                  video: po,
                },
              },
            },
          });
          if (!po) pE.setQualityFor('video', +p5.value, true);
        };
        pE.initialize(p4, p2, true);
        J.push(() => pE.reset());
      }
      lvActionsElement.prepend(p5);
      return h(
        'div',
        {
          class: 'lv-center',
        },
        p4
      );
    }
    function G(p1) {
      const p2 = p1.embed,
        p3 = h('iframe', {
          class: ['lv-embed', p2.vertical && 'vertical'],
          src: embedPage(p2.embed),
          allow: 'autoplay; encrypted-media; picture-in-picture; fullscreen; clipboard-write',
          allowFullscreen: true,
        });
      J.push(() => p3.remove());
      return h(
        'div',
        {
          class: 'lv-embed-wrap',
        },
        p3
      );
    }
    async function t(p1, p2, p3) {
      const p4 = await api.get(
        '/link/text?' +
          qs({
            url: p2,
          })
      );
      if (p3 !== W) return;
      const p5 = await loadMonaco();
      if (p3 !== W) return;
      const p6 = new URL(p4.finalUrl).pathname,
        p7 = p4.contentType || '';
      let p8 = langFor(p6);
      if (p8 === 'plaintext') {
        p8 = p7.includes('json')
          ? 'json'
          : p7.includes('xml')
            ? 'xml'
            : p7.includes('javascript')
              ? 'javascript'
              : p7.includes('css')
                ? 'css'
                : p7.includes('markdown')
                  ? 'markdown'
                  : p7.includes('yaml')
                    ? 'yaml'
                    : 'plaintext';
        if (p8 === 'plaintext' && /^\s*[[{]/.test(p4.text))
          try {
            JSON.parse(p4.text);
            p8 = 'json';
          } catch {}
      }
      const p9 = h('div', {
          class: 'lv-editor',
        }),
        pp = p5.editor.createModel(p4.text, p8),
        pE = p5.editor.create(p9, {
          model: pp,
          theme: monacoTheme(),
          automaticLayout: true,
          fontFamily: 'Cascadia Code, JetBrains Mono, Consolas, monospace',
          fontSize: 13.5,
          minimap: {
            enabled: true,
          },
          wordWrap: p8 === 'markdown' || p8 === 'plaintext' ? 'on' : 'off',
          scrollBeyondLastLine: false,
          stickyScroll: {
            enabled: true,
          },
        });
      J.push(() => {
        pE.dispose();
        pp.dispose();
      });
      let po = p8 === 'markdown';
      const pl = h('div', {
          class: 'vw-md pane',
        }),
        pD = () => {
          if (po)
            (clear(
              lvStageElement,
              h(
                'div',
                {
                  class: 'vw-split',
                },
                p9,
                pl
              )
            ),
              renderMd(pl, pp.getValue()));
          else clear(lvStageElement, p9);
        },
        pW = [
          iconBtn('wrap-text', 'Перенос строк', () =>
            pE.updateOptions({
              wordWrap: pE.getRawOptions().wordWrap === 'on' ? 'off' : 'on',
            })
          ),
          iconBtn('search', 'Найти (Ctrl+F)', () => pE.getAction('actions.find').run()),
        ];
      if (p8 === 'json')
        pW.push(
          btn('Форматировать', {
            cls: 'sm',
            icon: 'braces',
            onClick: () => {
              try {
                pp.setValue(JSON.stringify(JSON.parse(pp.getValue()), null, 2));
              } catch (error) {
                toast('Неверный JSON', error.message, 'error');
              }
            },
          })
        );
      if (p8 === 'markdown')
        pW.push(
          btn('Превью', {
            cls: 'sm',
            icon: 'eye',
            onClick: () => {
              po = !po;
              pD();
            },
          })
        );
      pW.push(
        btn('Сохранить и открыть', {
          cls: 'sm',
          icon: 'save',
          onClick: async () => {
            const pJ = decodeURIComponent(p6.split('/').pop() || '') || 'text.txt',
              pz = await window.omni.invoke('dialog:save', {
                defaultPath: pJ,
              });
            if (!pz) return;
            if (
              await guard(() =>
                api.post('/fs/write', {
                  path: pz,
                  text: pp.getValue(),
                })
              )
            )
              navigate('viewer', {
                path: pz,
              });
          },
        }),
        h('div', {
          class: 'sep-v',
        })
      );
      lvActionsElement.prepend(...pW);
      if (p4.truncated)
        toast(
          'Показано начало файла',
          'Файл больше ' + bytes(p4.text.length) + ' — загружена только первая часть',
          'info'
        );
      pD();
    }
    function A(p1) {
      const p2 = p1.info || {},
        p3 = p2.video && /\.(mp4|webm|m3u8|mpd|mov)(\?|$)/i.test(p2.video) ? p2.video : null;
      return h(
        'div',
        {
          class: 'lv-center',
        },
        h(
          'div',
          {
            class: 'card lv-og',
          },
          p2.image
            ? h('img', {
                class: 'lv-og-img',
                src: p2.image,
                onError: (p4) => p4.target.remove(),
                onClick: () => I([p2.image]),
              })
            : null,
          h(
            'div',
            {
              class: 'col',
              style: {
                padding: '16px',
                gap: '6px',
              },
            },
            h(
              'div',
              {
                class: 'row small muted',
              },
              h('img', {
                class: 'lv-fav',
                src: p2.icon,
                onError: (p4) => p4.target.remove(),
              }),
              h(
                'span',
                {
                  class: 'ellipsis',
                },
                p2.siteName || p1.host
              ),
              !p2.ok
                ? h(
                    'span',
                    {
                      class: 'badge warn',
                    },
                    'HTTP ' + p2.status
                  )
                : null
            ),
            h(
              'h2',
              {
                class: 'lv-og-title',
              },
              p2.title || p1.url
            ),
            p2.description
              ? h(
                  'div',
                  {
                    class: 'lv-og-desc',
                  },
                  p2.description
                )
              : null,
            h(
              'div',
              {
                class: 'muted tiny ellipsis',
              },
              p2.finalUrl || p1.url
            ),
            h(
              'div',
              {
                class: 'row wrap mt',
              },
              btn('Открыть здесь', {
                cls: 'primary',
                icon: 'app-window',
                onClick: () => a(p1),
              }),
              btn('В браузере', {
                icon: 'external-link',
                onClick: () => window.omni.invoke('shell:external', p1.url),
              }),
              p3
                ? btn('Смотреть видео', {
                    icon: 'play',
                    onClick: () => I([p3]),
                  })
                : null,
              p2.image
                ? btn('Картинка', {
                    icon: 'image',
                    onClick: () => I([p2.image]),
                  })
                : null
            )
          )
        )
      );
    }
    function v(p1) {
      const p2 = p1.info || {};
      return h(
        'div',
        {
          class: 'lv-center',
        },
        h(
          'div',
          {
            class: 'card col',
            style: {
              width: '460px',
              alignItems: 'center',
              textAlign: 'center',
            },
          },
          icon('file', 44),
          h(
            'b',
            {
              class: 'ellipsis',
              style: {
                maxWidth: '100%',
              },
            },
            p2.fileName || p1.url
          ),
          h(
            'div',
            {
              class: 'muted small',
            },
            [p2.contentType || 'неизвестный тип', p2.size ? bytes(p2.size) : null]
              .filter(Boolean)
              .join(' · ')
          ),
          h(
            'div',
            {
              class: 'small muted',
            },
            'Этот файл нельзя показать здесь. Скачать его можно в браузере.'
          ),
          h(
            'div',
            {
              class: 'row',
            },
            btn('Открыть в браузере', {
              cls: 'primary',
              icon: 'external-link',
              onClick: () => window.omni.invoke('shell:external', p1.url),
            }),
            btn('Копировать ссылку', {
              icon: 'copy',
              onClick: () => copy(p1.url, 'Ссылка скопирована'),
            })
          )
        )
      );
    }
    function V(p1, p2) {
      return h(
        'div',
        {
          class: 'lv-center',
        },
        h(
          'div',
          {
            class: 'card col',
            style: {
              width: '480px',
              alignItems: 'center',
              textAlign: 'center',
            },
          },
          icon('alert-triangle', 40),
          h('b', 'Не удалось открыть'),
          h(
            'div',
            {
              class: 'small muted',
            },
            p2 || 'Ошибка'
          ),
          h(
            'div',
            {
              class: 'tiny muted ellipsis',
              style: {
                maxWidth: '100%',
              },
            },
            p1.url
          ),
          h(
            'div',
            {
              class: 'row',
            },
            btn('Повторить', {
              icon: 'refresh-cw',
              onClick: () => {
                delete D.cache[p1.url];
                q(D.idx);
              },
            }),
            btn('Открыть здесь', {
              icon: 'app-window',
              onClick: () => a(p1),
            }),
            btn('В браузере', {
              icon: 'external-link',
              onClick: () => window.omni.invoke('shell:external', p1.url),
            })
          )
        )
      );
    }
    function a(p1) {
      y();
      const p2 = p1.info?.finalUrl || p1.url,
        p3 = h(
          'div',
          {
            class: 'lv-web-addr ellipsis muted small',
          },
          p2
        );
      let p4;
      if (isElectron) {
        p4 = document.createElement('webview');
        p4.setAttribute('partition', 'persist:linkview');
        p4.setAttribute('src', p2);
        p4.className = 'lv-web';
        const p6 = (p7) => (p3.textContent = p7.url || p4.getURL());
        p4.addEventListener('did-navigate', p6);
        p4.addEventListener('did-navigate-in-page', (p7) => p7.isMainFrame && p6(p7));
        p4.addEventListener(
          'page-title-updated',
          (p7) => (lvTitleElement.querySelector('b').textContent = p7.title)
        );
      } else
        p4 = h('iframe', {
          class: 'lv-web',
          src: p2,
          referrerPolicy: 'no-referrer',
        });
      const p5 = (p7) => () => {
        try {
          p7();
        } catch {}
      };
      clear(
        lvStageElement,
        h(
          'div',
          {
            class: 'lv-webbox',
          },
          h(
            'div',
            {
              class: 'row lv-web-nav',
            },
            iconBtn(
              'arrow-left',
              'Назад',
              p5(() => p4.goBack())
            ),
            iconBtn(
              'arrow-right',
              'Вперёд',
              p5(() => p4.goForward())
            ),
            iconBtn(
              'rotate-cw',
              'Обновить',
              p5(() => (isElectron ? p4.reload() : (p4.src = p4.src)))
            ),
            p3,
            iconBtn('external-link', 'Открыть в браузере', () =>
              window.omni.invoke('shell:external', isElectron ? p4.getURL() : p2)
            ),
            iconBtn('x', 'Вернуться к карточке', () => q(D.idx))
          ),
          p4
        )
      );
      J.push(() => p4.remove());
    }
    function d() {
      const p1 = D && D.urls.length > 1;
      lvStripElement.classList.toggle('hidden', !p1);
      if (!p1) return clear(lvStripElement);
      clear(
        lvStripElement,
        D.urls.map((p2, p3) => {
          const p4 = D.cache[p2],
            p5 =
              p4?.kind === 'image'
                ? p2
                : p4?.image || (IMG_EXT.test(p2) ? p2 : null) || detectEmbed(p2)?.thumb,
            p6 = KIND[p4?.kind || (detectEmbed(p2) ? 'embed' : 'file')][0];
          return h(
            'div',
            {
              class: ['lv-thumb', p3 === D.idx && 'active'],
              title: p2,
              onClick: () => q(p3),
            },
            p5
              ? h('img', {
                  src: p5,
                  loading: 'lazy',
                  onError: (p7) => p7.target.replaceWith(icon(p6, 20)),
                })
              : icon(p6, 20),
            h(
              'span',
              {
                class: 'lv-thumb-n',
              },
              p3 + 1
            )
          );
        })
      );
      lvStripElement.querySelector('.active')?.scrollIntoView({
        block: 'nearest',
        inline: 'nearest',
      });
    }
    async function C() {
      z = (await api.store.list(HISTORY).catch(() => [])).sort(
        (p1, p2) => (p2.updatedAt || 0) - (p1.updatedAt || 0)
      );
      k();
    }
    async function L(p1) {
      const p2 = p1.urls ? p1.urls.join(' ') : p1.url,
        p3 = {
          id: fnv(p2),
          url: p1.url,
          urls: p1.urls || null,
          title: p1.title || p1.url,
          kind: p1.kind,
          image: p1.kind === 'image' ? p1.url : p1.image || null,
          provider: p1.embed?.provider || null,
        };
      try {
        const p4 = await api.store.put(HISTORY, p3);
        z = [p4, ...z.filter((p5) => p5.id !== p4.id)];
        for (const p5 of z.splice(HISTORY_MAX)) api.store.del(HISTORY, p5.id).catch(() => {});
        k();
      } catch (p6) {
        console.warn(p6);
      }
    }
    async function w() {
      if (
        !z.length ||
        !(await confirmDialog('Удалить всю историю открытых ссылок?', {
          ok: 'Удалить',
          danger: true,
        }))
      )
        return;
      await Promise.all(z.map((p1) => api.store.del(HISTORY, p1.id).catch(() => {})));
      z = [];
      k();
      if (!D) B();
    }
    function R(p1) {
      const p2 = p1.kind === 'gallery' ? 'images' : (KIND[p1.kind] || KIND.html)[0],
        p3 =
          p1.image && p1.kind !== 'pdf'
            ? h('img', {
                class: 'lv-hist-img',
                src: p1.image,
                loading: 'lazy',
                onError: (p4) => p4.target.replaceWith(icon(p2)),
              })
            : icon(p2);
      return h(
        'div',
        {
          class: ['item', D && (p1.urls ? p1.urls.join(' ') : p1.url) === D.urls.join(' ') && 'active'],
          title: p1.urls ? p1.urls.join('\n') : p1.url,
          onClick: () => I(p1.urls || [p1.url]),
          onContextmenu: (p4) =>
            ctxMenu(p4, [
              {
                label: 'Открыть',
                icon: 'arrow-right',
                onClick: () => I(p1.urls || [p1.url]),
              },
              {
                label: 'Открыть в браузере',
                icon: 'external-link',
                onClick: () => window.omni.invoke('shell:external', p1.url),
              },
              {
                label: 'Копировать ссылку',
                icon: 'copy',
                onClick: () => copy(p1.urls ? p1.urls.join('\n') : p1.url, 'Скопировано'),
              },
              {
                label: 'Удалить из истории',
                icon: 'trash-2',
                danger: true,
                onClick: () => N(p1),
              },
            ]),
        },
        p3,
        h(
          'div',
          {
            class: 'grow col',
            style: {
              gap: '1px',
            },
          },
          h(
            'span',
            {
              class: 'ellipsis',
            },
            p1.title || p1.url
          ),
          h(
            'span',
            {
              class: 'tiny muted ellipsis',
            },
            hostOf(p1.url) + ' · ' + relTime(p1.updatedAt)
          )
        ),
        h(
          'span',
          {
            class: 'x lv-hist-x',
            title: 'Удалить',
            onClick: (p4) => {
              p4.stopPropagation();
              N(p1);
            },
          },
          icon('x', 12)
        )
      );
    }
    async function N(p1) {
      await api.store.del(HISTORY, p1.id).catch(() => {});
      z = z.filter((p2) => p2.id !== p1.id);
      k();
      if (!D) B();
    }
    function k() {
      const p1 = z.filter((p2) => !P || (p2.title + ' ' + p2.url).toLowerCase().includes(P));
      clear(
        lvHistListElement,
        p1.length
          ? p1.map(R)
          : h(
              'div',
              {
                class: 'empty small',
              },
              icon('history'),
              z.length ? 'Ничего не найдено' : 'Здесь появятся открытые ссылки'
            )
      );
    }
    function B() {
      clear(lvTitleElement);
      clear(lvActionsElement);
      const p1 = [
        ['image', 'Картинки и GIF', 'зум, перетаскивание, галереи'],
        ['film', 'Видео и аудио', 'mp4, webm, mp3… картинка в картинке'],
        ['radio-tower', 'Потоки', 'HLS (m3u8), DASH (mpd)'],
        ['tv', 'Видеосервисы', 'YouTube, Vimeo, Twitch, VK Видео, Rutube, TikTok'],
        ['file-text', 'PDF и текст', 'код, JSON, Markdown — в редакторе'],
        ['globe', 'Страницы', 'карточка с превью и встроенный браузер'],
      ];
      clear(
        lvStageElement,
        h(
          'div',
          {
            class: 'lv-empty',
          },
          h(
            'div',
            {
              class: 'drop-hint lv-drop',
            },
            icon('link', 34),
            h('h2', 'Просмотр по ссылке'),
            h(
              'div',
              'Вставьте ссылку в поле выше, нажмите Ctrl+V прямо здесь или перетащите ссылку из браузера. Несколько ссылок сразу откроются галереей.'
            ),
            h(
              'div',
              {
                class: 'mt',
              },
              btn('Вставить из буфера', {
                cls: 'primary',
                icon: 'clipboard-paste',
                onClick: async () => M(await window.omni.invoke('clipboard:read')),
              })
            )
          ),
          h(
            'div',
            {
              class: 'lv-kinds',
            },
            p1.map(([p2, p3, p4]) =>
              h(
                'div',
                {
                  class: 'card tight row',
                },
                icon(p2, 20),
                h(
                  'div',
                  {
                    class: 'col',
                    style: {
                      gap: '2px',
                    },
                  },
                  h(
                    'b',
                    {
                      class: 'small',
                    },
                    p3
                  ),
                  h(
                    'span',
                    {
                      class: 'tiny muted',
                    },
                    p4
                  )
                )
              )
            )
          )
        )
      );
    }
    async function e() {
      if (!n) return;
      const p1 = await window.omni.invoke('clipboard:read').catch(() => ''),
        p2 = extractUrls(p1).slice(0, 50),
        p3 = p2.join(' ');
      if (!p2.length || p3 === S || (D && D.urls.join(' ') === p3)) return b();
      clear(
        lvClipElement,
        icon('clipboard', 16),
        h('span', 'В буфере обмена'),
        h(
          'b',
          {
            class: 'ellipsis grow',
            title: p2.join('\n'),
          },
          p2.length > 1 ? p2.length + ' ссылок: ' + hostOf(p2[0]) + '…' : p2[0]
        ),
        btn('Открыть', {
          cls: 'primary sm',
          icon: 'arrow-right',
          onClick: () => I(p2),
        }),
        iconBtn('x', 'Скрыть', () => {
          S = p3;
          b();
        })
      );
      lvClipElement.classList.remove('hidden');
    }
    function b() {
      lvClipElement.classList.add('hidden');
    }
    const T = () => e();
    window.addEventListener('focus', T);
    let O = null;
    const p0 = (p1) => p1.closest?.('input, textarea, .monaco-editor, select, [contenteditable]');
    root.tabIndex = -1;
    root.addEventListener('keydown', (p1) => {
      if (p0(p1.target) || p1.ctrlKey || p1.altKey) return;
      if (D && D.urls.length > 1 && (p1.key === 'ArrowLeft' || p1.key === 'ArrowRight')) {
        p1.preventDefault();
        q(D.idx + (p1.key === 'ArrowLeft' ? -1 : 1));
        return;
      }
      if (O?.(p1.key === '+' || p1.key === '-' ? p1.key : keyOf(p1))) p1.preventDefault();
    });
    root.addEventListener('paste', (p1) => {
      if (p0(p1.target)) return;
      const p2 = p1.clipboardData?.getData('text/plain');
      p2 && extractUrls(p2).length && (p1.preventDefault(), M(p2));
    });
    root.addEventListener('dragover', (p1) => {
      if (
        p1.dataTransfer?.types.includes('text/uri-list') ||
        p1.dataTransfer?.types.includes('text/plain')
      )
        root.classList.add('lv-over');
    });
    root.addEventListener('dragleave', (p1) => {
      if (!root.contains(p1.relatedTarget)) root.classList.remove('lv-over');
    });
    root.addEventListener('drop', (p1) => {
      root.classList.remove('lv-over');
      if (p1.dataTransfer?.files?.length) return;
      const p2 = p1.dataTransfer?.getData('text/uri-list') || p1.dataTransfer?.getData('text/plain');
      p2 && extractUrls(p2).length && (p1.preventDefault(), p1.stopPropagation(), M(p2));
    });
    this.open = I;
    this.visible = (p1) => {
      n = p1;
      if (!p1)
        lvStageElement
          .querySelectorAll('video, audio')
          .forEach((p2) => p2 !== document.pictureInPictureElement && p2.pause());
      else e();
    };
    B();
    C();
  },
  show(params) {
    this.visible?.(true);
    const l = params?.urls || (params?.url ? [params.url] : null);
    if (l?.length) this.open?.(l, params.index || 0);
  },
  hide() {
    this.visible?.(false);
  },
};
