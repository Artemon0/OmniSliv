import { api, settings } from '../api.js';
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
  promptDialog,
  confirmDialog,
  modal,
  input,
  field,
  uid,
  debounce,
} from '../ui.js';
const COL = 'audiobooks',
  OWNER = 'audiobooks',
  EXTS = ['mp3', 'm4a', 'm4b', 'ogg', 'oga', 'opus', 'flac', 'aac', 'wav', 'wma'],
  SLEEP = [
    [15, '15 минут'],
    [30, '30 минут'],
    [45, '45 минут'],
    [60, '1 час'],
    [90, '1,5 часа'],
  ],
  RATES = [0.75, 1, 1.25, 1.5, 1.75, 2, 2.5, 3],
  cfg = () => ({
    volume: 0.9,
    current: null,
    sort: 'recent',
    ...(settings.get().audiobooks || {}),
  }),
  saveCfg = debounce(
    (o) =>
      settings
        .patch({
          audiobooks: {
            ...cfg(),
            ...o,
          },
        })
        .catch(() => {}),
    700
  ),
  enc = encodeURIComponent,
  clamp = (o, l, D) => Math.max(l, Math.min(D, o)),
  fmt = (o) => duration((o || 0) * 1000);
function long(o) {
  o = Math.max(0, Math.round(o || 0));
  const l = Math.floor(o / 3600),
    D = Math.floor((o % 3600) / 60);
  if (l) return l + ' ч ' + D + ' мин';
  if (D) return D + ' мин';
  return o + ' с';
}
const rateText = (o) => (Math.round(o * 100) / 100).toString().replace('.', ',') + '×',
  fileStarts = (o) => {
    let l = 0;
    return o.files.map((D) => {
      const W = l;
      l += D.duration || 0;
      return W;
    });
  },
  totalOf = (o) => o.files.reduce((l, D) => l + (D.duration || 0), 0),
  durationsKnown = (o) => o.files.every((l) => l.duration > 0);
function chapterAt(o, l, D) {
  let W = 0;
  o.chapters.forEach((J, z) => {
    if (J.file < l || (J.file === l && J.start <= D + 0.3)) W = z;
  });
  return W;
}
function chapterEnd(o, l) {
  const D = o.chapters[l],
    W = o.chapters[l + 1];
  if (W && W.file === D.file) return W.start;
  return o.files[D.file]?.duration || Infinity;
}
function progressOf(o, l, D) {
  const W = totalOf(o);
  if (durationsKnown(o) && W > 0) return clamp((fileStarts(o)[l] + D) / W, 0, 1);
  const J = o.files[l]?.duration || 0;
  return clamp((l + (J ? D / J : 0)) / o.files.length, 0, 1);
}
const chaptersAreFiles = (o) =>
  o.chapters.length === o.files.length && o.chapters.every((l, D) => l.file === D && l.start === 0);
export default {
  show() {
    this.focus?.();
  },
  hide() {
    this.flush?.();
  },
  async mount(root) {
    let l = [],
      D = null,
      W = 0,
      J = null,
      z = false,
      P = '',
      n = null,
      volume = cfg().volume;
    const j = h('audio', {
      preload: 'auto',
    });
    j.volume = volume;
    const abListElement = h('div', {
        class: 'ab-list',
      }),
      m = h('input', {
        class: 'input',
        placeholder: 'Поиск по названию и автору',
        onInput: (pZ) => {
          P = pZ.target.value.toLowerCase();
          L();
        },
      }),
      abSideElement = h(
        'div',
        {
          class: 'ab-side',
        },
        h(
          'div',
          {
            class: 'row',
            style: {
              padding: '12px',
            },
          },
          btn('Папка', {
            icon: 'folder-plus',
            cls: 'sm',
            title: 'Книга — папка с аудиофайлами. Папка с несколькими книгами — добавятся все.',
            onClick: N,
          }),
          btn('Файл', {
            icon: 'file-plus',
            cls: 'sm',
            title: 'Книга одним файлом (m4b, mp3…)',
            onClick: k,
          }),
          h('div', {
            class: 'grow',
          }),
          iconBtn('refresh-cw', 'Пересканировать все книги', e)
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
            m
          )
        ),
        abListElement
      ),
      abCoverImgElement = h('img', {
        class: 'ab-cover-img',
        alt: '',
        onError: () => abCoverElement.classList.add('noimg'),
        onLoad: () => abCoverElement.classList.remove('noimg'),
      }),
      abCoverElement = h(
        'div',
        {
          class: 'ab-cover noimg',
        },
        abCoverImgElement,
        icon('book-headphones')
      ),
      abTitleElement = h('div', {
        class: 'ab-title',
      }),
      f = h('div', {
        class: 'muted small',
      }),
      abChapterElement = h('div', {
        class: 'ab-chapter ellipsis',
      }),
      abSeekElement = h('input', {
        type: 'range',
        min: 0,
        max: 1000,
        value: 0,
        class: 'ab-seek',
      }),
      M = h(
        'span',
        {
          class: 'mono small muted',
        },
        '00:00'
      ),
      I = h(
        'span',
        {
          class: 'mono small muted',
        },
        '00:00'
      ),
      u = h('i'),
      q = h('span', {
        class: 'small muted',
      }),
      abPlayButton = h(
        'button',
        {
          class: 'btn icon primary ab-play',
          type: 'button',
          title: 'Воспроизведение / пауза (пробел)',
          onClick: () => p6(),
        },
        icon('play')
      ),
      element = iconBtn('chevrons-left', 'Предыдущий файл', () => pE(-1)),
      element2 = iconBtn('chevrons-right', 'Следующий файл', () => pE(1)),
      abRateRangeElement = h('input', {
        type: 'range',
        min: 0.5,
        max: 3,
        step: 0.05,
        value: 1,
        class: 'ab-rate-range',
        onInput: (pZ) => po(+pZ.target.value),
      }),
      r = h(
        'b',
        {
          class: 'mono',
        },
        '1×'
      ),
      K = h('div', {
        class: 'row wrap',
        style: {
          gap: '4px',
        },
      }),
      Z = h('input', {
        type: 'range',
        min: 0,
        max: 1,
        step: 0.01,
        value: volume,
        style: {
          width: '110px',
        },
        onInput: (pZ) => pl(+pZ.target.value),
      }),
      element3 = btn('Таймер сна', {
        icon: 'moon-star',
        cls: 'sm',
        onClick: (pZ) => pg(pZ),
      }),
      abTabpaneElement = h('div', {
        class: 'ab-tabpane',
      });
    let t = 'chapters';
    const A = tabs(
        [
          ['chapters', 'Главы', 'list-ordered'],
          ['bookmarks', 'Закладки', 'bookmark'],
        ],
        t,
        (pZ) => {
          t = pZ;
          pz();
        }
      ),
      abPlayerElement = h(
        'div',
        {
          class: 'ab-player',
        },
        h(
          'div',
          {
            class: 'ab-head',
          },
          abCoverElement,
          h(
            'div',
            {
              class: 'grow',
              style: {
                minWidth: 0,
              },
            },
            abTitleElement,
            f,
            abChapterElement,
            h(
              'div',
              {
                class: 'ab-overall',
              },
              h(
                'div',
                {
                  class: 'progress',
                },
                u
              ),
              q
            )
          )
        ),
        h(
          'div',
          {
            class: 'ab-seekrow',
          },
          M,
          abSeekElement,
          I
        ),
        h(
          'div',
          {
            class: 'ab-controls',
          },
          element,
          iconBtn('skip-back', 'Предыдущая глава (PageUp)', () => pp(-1)),
          h(
            'button',
            {
              class: 'btn ghost ab-skip',
              type: 'button',
              title: 'Назад 30 с (Shift + ←)',
              onClick: () => p9(-30),
            },
            icon('rotate-ccw'),
            h('span', '30')
          ),
          h(
            'button',
            {
              class: 'btn ghost ab-skip',
              type: 'button',
              title: 'Назад 15 с (←)',
              onClick: () => p9(-15),
            },
            icon('rotate-ccw'),
            h('span', '15')
          ),
          abPlayButton,
          h(
            'button',
            {
              class: 'btn ghost ab-skip',
              type: 'button',
              title: 'Вперёд 15 с (→)',
              onClick: () => p9(15),
            },
            icon('rotate-cw'),
            h('span', '15')
          ),
          h(
            'button',
            {
              class: 'btn ghost ab-skip',
              type: 'button',
              title: 'Вперёд 30 с (Shift + →)',
              onClick: () => p9(30),
            },
            icon('rotate-cw'),
            h('span', '30')
          ),
          iconBtn('skip-forward', 'Следующая глава (PageDown)', () => pp(1)),
          element2
        ),
        h(
          'div',
          {
            class: 'ab-opts',
          },
          h(
            'div',
            {
              class: 'ab-opt',
            },
            icon('gauge'),
            h(
              'span',
              {
                class: 'small muted',
              },
              'Скорость'
            ),
            abRateRangeElement,
            r,
            K
          ),
          h(
            'div',
            {
              class: 'ab-opt',
            },
            iconBtn('volume-2', 'Без звука (M)', () => {
              j.muted = !j.muted;
            }),
            Z,
            element3,
            btn('Закладка', {
              icon: 'bookmark-plus',
              cls: 'sm',
              title: 'Закладка с заметкой (B)',
              onClick: () => pS(),
            })
          )
        ),
        A,
        abTabpaneElement
      ),
      abEmptyElement = h(
        'div',
        {
          class: 'empty ab-empty',
        },
        icon('book-headphones'),
        h('b', 'Добавьте аудиокнигу'),
        h('div', 'Книга — это папка с mp3/m4a/m4b/ogg/flac или один файл. Можно перетащить сюда.'),
        h(
          'div',
          {
            class: 'row',
            style: {
              justifyContent: 'center',
              marginTop: '8px',
            },
          },
          btn('Добавить папку', {
            icon: 'folder-plus',
            cls: 'primary',
            onClick: N,
          }),
          btn('Добавить файл', {
            icon: 'file-plus',
            onClick: k,
          })
        ),
        h(
          'div',
          {
            class: 'tiny muted',
            style: {
              marginTop: '12px',
            },
          },
          'Пробел — пауза, ← → — 15 с (с Shift — 30 с), PageUp/PageDown — главы, [ ] — скорость, B — закладка'
        )
      ),
      abMainElement = h(
        'div',
        {
          class: 'ab-main',
        },
        abEmptyElement,
        abPlayerElement,
        j
      );
    clear(
      root,
      h(
        'div',
        {
          class: 'ab',
        },
        abSideElement,
        abMainElement
      )
    );
    root.tabIndex = -1;
    const d = (pZ, pY = 320) =>
        api.url('/audiobooks/cover?size=' + pY + '&path=' + enc(pZ.path) + '&v=' + (pZ.scannedAt || 0)),
      C = () =>
        [...l].sort(
          (left, right) =>
            (right.lastPlayedAt || 0) - (left.lastPlayedAt || 0) ||
            (right.addedAt || 0) - (left.addedAt || 0)
        );
    function L() {
      const pZ = C().filter(
        (pY) => !P || (pY.title + ' ' + pY.author + ' ' + pY.narrator).toLowerCase().includes(P)
      );
      if (!l.length)
        return clear(
          abListElement,
          h(
            'div',
            {
              class: 'empty small',
            },
            icon('library'),
            'Библиотека пуста',
            h(
              'div',
              {
                class: 'tiny',
              },
              'Добавьте папку или файл, или перетащите их сюда'
            )
          )
        );
      clear(
        abListElement,
        pZ.map((pY) => {
          const pG = pY.finished ? 1 : pY.progress || 0,
            pt = h('img', {
              alt: '',
              loading: 'lazy',
              src: d(pY, 96),
              onError: () => pt.replaceWith(icon('book-headphones')),
            });
          return h(
            'div',
            {
              class: ['ab-item', D?.id === pY.id && 'active'],
              title: pY.path,
              onClick: () => p2(pY.id),
              onContextmenu: (pA) =>
                ctxMenu(pA, [
                  {
                    label: 'Слушать',
                    icon: 'play',
                    onClick: () => p2(pY.id, true),
                  },
                  {
                    label: 'Начать сначала',
                    icon: 'undo-2',
                    onClick: () => p0(pY.id),
                  },
                  {
                    label: pY.finished ? 'Отметить непрослушанной' : 'Отметить прослушанной',
                    icon: 'check-check',
                    onClick: () => p1(pY.id, !pY.finished),
                  },
                  '-',
                  {
                    label: 'Название и автор…',
                    icon: 'pencil',
                    onClick: () => O(pY.id),
                  },
                  {
                    label: 'Пересканировать',
                    icon: 'refresh-cw',
                    onClick: () => B(pY.id),
                  },
                  {
                    label: 'Показать в папке',
                    icon: 'folder-search',
                    onClick: () => window.omni.invoke('shell:show', pY.path),
                  },
                  '-',
                  {
                    label: 'Убрать из библиотеки',
                    icon: 'trash-2',
                    danger: true,
                    onClick: () => T(pY.id),
                  },
                ]),
            },
            h(
              'div',
              {
                class: 'ab-thumb',
              },
              pt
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
                'div',
                {
                  class: 'ab-item-title ellipsis',
                },
                pY.title
              ),
              h(
                'div',
                {
                  class: 'tiny muted ellipsis',
                },
                [pY.author, totalOf(pY) ? long(totalOf(pY)) : pY.files.length + ' файл(ов)']
                  .filter(Boolean)
                  .join(' · ')
              ),
              h(
                'div',
                {
                  class: 'ab-item-prog',
                },
                h(
                  'div',
                  {
                    class: 'progress',
                  },
                  h('i', {
                    style: {
                      width: pG * 100 + '%',
                    },
                  })
                ),
                h(
                  'span',
                  {
                    class: 'tiny muted',
                  },
                  pY.finished ? 'прослушана' : pG > 0 ? Math.floor(pG * 100) + '%' : 'новая'
                )
              )
            ),
            D?.id === pY.id && !j.paused ? icon('audio-lines', 14) : null
          );
        })
      );
    }
    async function w() {
      l = (await guard(() => api.store.list(COL))) || [];
      L();
    }
    async function R(pZ) {
      pZ = pZ.filter(Boolean);
      if (!pZ.length) return;
      toast('Аудиокниги', 'Читаю теги и главы…', 'info', null, 1500);
      const pY = await guard(() =>
        api.post('/audiobooks/add', {
          paths: pZ,
        })
      );
      if (!pY?.length) return;
      for (const pG of pY) {
        const pt = l.findIndex((pA) => pA.id === pG.id);
        if (pt >= 0) l[pt] = pG;
        else l.push(pG);
        D?.id === pG.id && ((D = pG), p3());
      }
      L();
      toast(
        pY.length === 1 ? 'Книга добавлена' : 'Добавлено книг: ' + pY.length,
        pY
          .map((pA) => pA.title)
          .slice(0, 4)
          .join(', '),
        'success',
        null,
        2500
      );
      if (!D) p2(pY[0].id);
    }
    async function N() {
      const pZ = await pickFolder('Папка с аудиокнигой (или с несколькими книгами)');
      if (pZ) R([pZ]);
    }
    async function k() {
      const pZ = await pickFiles({
        multi: true,
        title: 'Аудиокнига одним файлом',
        filters: [
          {
            name: 'Аудиокниги',
            extensions: EXTS,
          },
        ],
      });
      if (pZ?.length) R(pZ);
    }
    async function B(pZ) {
      const pY = await guard(() => api.post('/audiobooks/' + pZ + '/rescan'));
      if (!pY) return;
      l = l.map((pG) => (pG.id === pZ ? pY : pG));
      D?.id === pZ && ((D = pY), p3());
      L();
      toast('Книга обновлена', pY.title, 'success', null, 1500);
    }
    async function e() {
      for (const pZ of [...l]) {
        const pY = await api.post('/audiobooks/' + pZ.id + '/rescan').catch((error) => {
          toast('Не удалось обновить', pZ.title + ': ' + error.message, 'warning');
          return null;
        });
        if (!pY) continue;
        l = l.map((pG) => (pG.id === pY.id ? pY : pG));
        D?.id === pY.id && ((D = pY), p3());
      }
      L();
      toast('Библиотека обновлена', l.length + ' книг(и)', 'success', null, 1500);
    }
    async function b(pZ, pY) {
      const pG = l.find((pt) => pt.id === pZ);
      if (pG) Object.assign(pG, pY);
      if (D?.id === pZ && D !== pG) Object.assign(D, pY);
      return api.store.patch(COL, pZ, pY).catch(() => null);
    }
    async function T(pZ) {
      const pY = l.find((pG) => pG.id === pZ);
      if (
        !pY ||
        !(await confirmDialog(
          '«' +
            pY.title +
            '» пропадёт из библиотеки вместе с позицией и закладками. Файлы на диске не удаляются.',
          {
            title: 'Убрать книгу?',
            ok: 'Убрать',
            danger: true,
          }
        ))
      )
        return;
      D?.id === pZ &&
        (j.pause(),
        j.removeAttribute('src'),
        j.load(),
        (D = null),
        saveCfg({
          current: null,
        }),
        py(true),
        p3());
      await guard(() => api.store.del(COL, pZ));
      l = l.filter((pG) => pG.id !== pZ);
      L();
    }
    async function O(pZ) {
      const pY = l.find((ph) => ph.id === pZ);
      if (!pY) return;
      const pG = input({
          value: pY.title,
        }),
        pt = input({
          value: pY.author || '',
        }),
        pA = input({
          value: pY.narrator || '',
        });
      modal({
        title: 'Название и автор',
        icon: 'pencil',
        body: h('div', field('Название', pG), field('Автор', pt), field('Читает', pA)),
        actions: [
          {
            label: 'Отмена',
          },
          {
            label: 'Сохранить',
            primary: true,
            onClick: async () => {
              await b(pZ, {
                title: pG.value.trim() || pY.title,
                author: pt.value.trim(),
                narrator: pA.value.trim(),
                customTitle: true,
                customAuthor: true,
              });
              L();
              if (D?.id === pZ) p3();
            },
          },
        ],
      });
    }
    async function p0(pZ) {
      if (D?.id !== pZ) await p2(pZ);
      await b(pZ, {
        finished: false,
      });
      p7(0, 0, true);
    }
    async function p1(pZ, pY) {
      const pG = l.find((pt) => pt.id === pZ);
      if (!pG) return;
      await b(
        pZ,
        pY
          ? {
              finished: true,
              progress: 1,
            }
          : {
              finished: false,
              progress: progressOf(pG, pG.pos?.file || 0, pG.pos?.time || 0),
            }
      );
      L();
      if (D?.id === pZ) pW();
    }
    async function p2(pZ, pY = false) {
      if (D?.id === pZ) {
        if (pY && j.paused) p6();
        return;
      }
      pi();
      const pG = l.find((ph) => ph.id === pZ);
      if (!pG) return;
      j.pause();
      D = pG;
      saveCfg({
        current: pZ,
      });
      const pt = pG.pos || {
        file: 0,
        time: 0,
      };
      W = clamp(pt.file || 0, 0, pG.files.length - 1);
      const pA = pG.finished ? 0 : pt.time || 0;
      if (pG.finished) W = 0;
      p3();
      p4(W, pA, pY);
      L();
      pI(pG);
    }
    function p3() {
      abEmptyElement.classList.toggle('hidden', !!D);
      abPlayerElement.classList.toggle('hidden', !D);
      if (!D) return;
      abCoverElement.classList.add('noimg');
      abCoverImgElement.src = d(D);
      abTitleElement.textContent = D.title;
      f.textContent =
        [D.author, D.narrator && 'читает ' + D.narrator].filter(Boolean).join(' · ') || D.path;
      po(D.rate || 1, false);
      const pZ = D.files.length > 1 && !chaptersAreFiles(D);
      element.classList.toggle('hidden', !pZ);
      element2.classList.toggle('hidden', !pZ);
      pz();
      pD();
    }
    function p4(pZ, pY = 0, pG = false) {
      if (!D) return;
      W = clamp(pZ, 0, D.files.length - 1);
      J = Math.max(0, pY);
      z = pG;
      j.defaultPlaybackRate = D.rate || 1;
      j.src = api.url('/audiobooks/stream?path=' + enc(D.files[W].path));
      j.load();
      pD();
    }
    j.addEventListener('loadedmetadata', () => {
      if (!D) return;
      const pZ = D.files[W];
      j.duration &&
        isFinite(j.duration) &&
        Math.abs((pZ.duration || 0) - j.duration) > 1 &&
        ((pZ.duration = Math.round(j.duration * 1000) / 1000),
        b(D.id, {
          files: D.files,
          duration: totalOf(D),
        }));
      J != null && ((j.currentTime = clamp(J, 0, Math.max(0, (j.duration || 0) - 0.5))), (J = null));
      j.playbackRate = D.rate || 1;
      z && ((z = false), p5());
      pD();
    });
    function p5() {
      if (!D) return;
      if (!j.src) return p4(W, 0, true);
      j.play().catch((error) => {
        if (error?.name !== 'AbortError')
          toast('Не удалось воспроизвести', D.files[W]?.title + ': ' + error.message, 'error');
      });
    }
    function p6() {
      if (!D) return;
      if (j.paused) p5();
      else j.pause();
    }
    function p7(pZ, pY, pG = !j.paused) {
      if (!D) return;
      pZ = clamp(pZ, 0, D.files.length - 1);
      if (pZ === W && j.src && j.readyState >= 1) {
        j.currentTime = clamp(pY, 0, Math.max(0, (j.duration || 0) - 0.2));
        if (pG && j.paused) p5();
      } else p4(pZ, pY, pG);
      pX(pZ, pY);
      pD();
    }
    function p8() {
      return J ?? j.currentTime ?? 0;
    }
    function p9(pZ) {
      if (!D) return;
      let pY = p8() + pZ;
      const pG = j.duration || D.files[W].duration || 0;
      if (pY < 0) {
        if (W > 0) {
          const pt = D.files[W - 1].duration || 0;
          return p7(W - 1, Math.max(0, pt + pY));
        }
        pY = 0;
      } else {
        if (pG && pY > pG) {
          if (W < D.files.length - 1) return p7(W + 1, pY - pG);
          pY = pG - 0.2;
        }
      }
      p7(W, pY);
    }
    function pp(pZ) {
      if (!D) return;
      const pY = chapterAt(D, W, p8()),
        pG = D.chapters[pY];
      if (pZ < 0 && pG && p8() - pG.start > 3 && pG.file === W) return p7(pG.file, pG.start);
      const pt = D.chapters[clamp(pY + pZ, 0, D.chapters.length - 1)];
      if (pt) p7(pt.file, pt.start);
    }
    function pE(pZ) {
      if (!D) return;
      const pY = W + pZ;
      if (pY >= 0 && pY < D.files.length) p7(pY, 0);
    }
    function po(pZ, pY = true) {
      pZ = clamp(Math.round(pZ * 100) / 100, 0.5, 3);
      j.playbackRate = pZ;
      j.defaultPlaybackRate = pZ;
      abRateRangeElement.value = pZ;
      r.textContent = rateText(pZ);
      clear(
        K,
        RATES.map((pG) =>
          h(
            'span',
            {
              class: ['chip', Math.abs(pG - pZ) < 0.001 && 'active'],
              onClick: () => po(pG),
            },
            rateText(pG)
          )
        )
      );
      D && pY && D.rate !== pZ && ((D.rate = pZ), ps());
      pD();
    }
    function pl(pZ) {
      volume = clamp(pZ, 0, 1);
      j.volume = volume;
      if (j.muted && pZ > 0) j.muted = false;
      Z.value = volume;
      saveCfg({
        volume: volume,
      });
    }
    function pD() {
      if (!D) return;
      const pZ = p8(),
        pY = chapterAt(D, W, pZ),
        pG = D.chapters[pY],
        pt = D.chapters.length > 1,
        pA = pt ? pG.start : 0,
        ph = pt ? chapterEnd(D, pY) : j.duration || D.files[W].duration || 0,
        pv = isFinite(ph) ? ph - pA : 0;
      if (!pJ) abSeekElement.value = pv > 0 ? ((pZ - pA) / pv) * 1000 : 0;
      M.textContent = fmt(pZ - pA);
      I.textContent = pv > 0 ? '−' + fmt((pv - (pZ - pA)) / (j.playbackRate || 1)) : '--:--';
      I.title = pv > 0 ? 'Длина главы ' + fmt(pv) + '; оставшееся время — с учётом скорости' : '';
      abChapterElement.textContent = pt
        ? pY + 1 + ' / ' + D.chapters.length + ' · ' + pG.title
        : D.files.length > 1
          ? 'Файл ' + (W + 1) + ' / ' + D.files.length + ' · ' + D.files[W].title
          : '';
      if (pY !== pD.lastChapter) {
        pD.lastChapter = pY;
        if (t === 'chapters') pP(pY);
      }
      pW();
    }
    function pW() {
      if (!D) return;
      const pZ = D.finished ? 1 : progressOf(D, W, p8());
      u.style.width = pZ * 100 + '%';
      const pY = totalOf(D),
        pG = durationsKnown(D) && pY ? (pY - (fileStarts(D)[W] + p8())) / (j.playbackRate || 1) : null;
      q.textContent =
        'прослушано ' +
        Math.floor(pZ * 100) +
        '%' +
        (pG != null ? ' · осталось ' + long(pG) : '') +
        (pY && durationsKnown(D) ? ' из ' + long(pY) : '');
    }
    let pJ = false;
    abSeekElement.addEventListener('input', () => {
      pJ = true;
      if (!D) return;
      const pZ = chapterAt(D, W, p8()),
        pY = D.chapters.length > 1,
        pG = D.chapters[pZ],
        pt = pY ? pG.start : 0,
        pA = pY ? chapterEnd(D, pZ) : j.duration || 0;
      if (!isFinite(pA) || pA <= pt) return;
      M.textContent = fmt((abSeekElement.value / 1000) * (pA - pt));
    });
    abSeekElement.addEventListener('change', () => {
      pJ = false;
      if (!D) return;
      const pZ = chapterAt(D, W, p8()),
        pY = D.chapters.length > 1,
        pG = D.chapters[pZ],
        pt = pY ? pG.start : 0,
        pA = pY ? chapterEnd(D, pZ) : j.duration || 0;
      if (!isFinite(pA) || pA <= pt) return;
      p7(pY ? pG.file : W, pt + (abSeekElement.value / 1000) * (pA - pt));
    });
    function pz() {
      if (!D) return clear(abTabpaneElement);
      if (t === 'bookmarks') return pn();
      const pZ = fileStarts(D),
        pY = durationsKnown(D),
        pG = chapterAt(D, W, p8());
      clear(
        abTabpaneElement,
        h(
          'div',
          {
            class: 'ab-rows',
          },
          D.chapters.map((pt, pA) =>
            h(
              'div',
              {
                class: ['ab-row', pA === pG && 'active'],
                dataset: {
                  i: pA,
                },
                onClick: () => p7(pt.file, pt.start, true),
              },
              h(
                'span',
                {
                  class: 'tiny muted mono ab-num',
                },
                pA + 1
              ),
              h(
                'span',
                {
                  class: 'ellipsis grow',
                },
                pt.title
              ),
              h(
                'span',
                {
                  class: 'tiny muted mono',
                },
                pY
                  ? fmt(pZ[pt.file] + pt.start)
                  : D.files.length > 1
                    ? 'файл ' + (pt.file + 1) + (pt.start ? ' · ' + fmt(pt.start) : '')
                    : fmt(pt.start)
              )
            )
          )
        )
      );
      pD.lastChapter = pG;
      abTabpaneElement.querySelector('.ab-row.active')?.scrollIntoView({
        block: 'nearest',
      });
    }
    function pP(pZ) {
      for (const element4 of abTabpaneElement.querySelectorAll('.ab-row'))
        element4.classList.toggle('active', +element4.dataset.i === pZ);
    }
    function pn() {
      const pZ = [...(D.bookmarks || [])].sort((left, pt) => left.file - pt.file || left.time - pt.time),
        pY = fileStarts(D);
      clear(
        abTabpaneElement,
        pZ.length
          ? h(
              'div',
              {
                class: 'ab-rows',
              },
              pZ.map((pG) =>
                h(
                  'div',
                  {
                    class: 'ab-row ab-bm',
                    onClick: () => p7(pG.file, pG.time, true),
                  },
                  icon('bookmark', 14),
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
                        class: 'small',
                      },
                      h(
                        'b',
                        {
                          class: 'mono',
                        },
                        fmt(durationsKnown(D) ? pY[pG.file] + pG.time : pG.time)
                      ),
                      ' · ',
                      h(
                        'span',
                        {
                          class: 'muted',
                        },
                        D.chapters[chapterAt(D, pG.file, pG.time)]?.title || ''
                      )
                    ),
                    pG.note
                      ? h(
                          'div',
                          {
                            class: 'ab-note',
                          },
                          pG.note
                        )
                      : null
                  ),
                  iconBtn('pencil', 'Изменить заметку', async (pt) => {
                    pt.stopPropagation();
                    const pA = await promptDialog(
                      'Заметка к закладке',
                      pG.note || '',
                      'Что здесь было',
                      {
                        multiline: true,
                      }
                    );
                    pA != null && ((pG.note = pA.trim()), pj());
                  }),
                  iconBtn('trash-2', 'Удалить закладку', (pt) => {
                    pt.stopPropagation();
                    D.bookmarks = D.bookmarks.filter((pA) => pA.id !== pG.id);
                    pj();
                  })
                )
              )
            )
          : h(
              'div',
              {
                class: 'empty small',
              },
              icon('bookmark'),
              'Закладок пока нет',
              h(
                'div',
                {
                  class: 'tiny',
                },
                'Кнопка «Закладка» или клавиша B — запомнить место и оставить заметку'
              )
            )
      );
    }
    async function pS() {
      if (!D) return;
      const pZ = W,
        pY = p8(),
        pG = await promptDialog(
          'Закладка на ' + fmt(durationsKnown(D) ? fileStarts(D)[pZ] + pY : pY),
          '',
          'Заметка (необязательно)',
          {
            multiline: true,
          }
        );
      if (pG == null) return;
      D.bookmarks = [
        ...(D.bookmarks || []),
        {
          id: uid(),
          file: pZ,
          time: Math.round(pY * 10) / 10,
          note: pG.trim(),
          createdAt: Date.now(),
        },
      ];
      t = 'bookmarks';
      A.set('bookmarks');
      pj();
      toast('Закладка добавлена', '', 'success', null, 1200);
    }
    function pj() {
      b(D.id, {
        bookmarks: D.bookmarks,
      });
      if (t === 'bookmarks') pn();
    }
    function pg(pZ) {
      ctxMenu(pZ, [
        ...SLEEP.map(([pY, pG]) => ({
          label: pG,
          icon: 'timer',
          onClick: () =>
            pm({
              mode: 'min',
              left: pY * 60000,
            }),
        })),
        {
          label: 'До конца главы',
          icon: 'list-ordered',
          onClick: () =>
            pm({
              mode: 'chapter',
              chapter: chapterAt(D, W, p8()),
            }),
        },
        n ? '-' : null,
        n
          ? {
              label: 'Выключить таймер',
              icon: 'x',
              onClick: () => pm(null),
            }
          : null,
      ]);
    }
    function pm(pZ) {
      n = pZ;
      j.volume = volume;
      px();
      if (pZ)
        toast(
          'Таймер сна',
          pZ.mode === 'chapter' ? 'Остановлю в конце главы' : 'Остановлю через ' + long(pZ.left / 1000),
          'info',
          null,
          1800
        );
      if (pZ && j.paused && D) p5();
    }
    function px() {
      element3.classList.toggle('active', !!n);
      const pZ = element3.querySelector('span');
      pZ.textContent = !n ? 'Таймер сна' : n.mode === 'chapter' ? 'До конца главы' : fmt(n.left / 1000);
    }
    function pX(pZ, pY) {
      if (n?.mode === 'chapter' && D) n.chapter = chapterAt(D, pZ, pY);
    }
    function pF() {
      j.pause();
      j.volume = volume;
      n = null;
      px();
      pi();
      toast('Таймер сна', 'Воспроизведение остановлено, место запомнено', 'info', null, 4000);
    }
    let pU = Date.now();
    setInterval(() => {
      const pZ = Date.now(),
        pY = pZ - pU;
      pU = pZ;
      if (n?.mode !== 'min' || j.paused) return;
      n.left -= pY;
      if (n.left < 10000) j.volume = volume * clamp(n.left / 10000, 0, 1);
      if (n.left <= 0) pF();
      else px();
    }, 1000);
    let pf = 0;
    function pi() {
      if (!D || !j.src) return;
      const pZ = p8(),
        pY = progressOf(D, W, pZ),
        pG = {
          pos: {
            file: W,
            time: Math.round(pZ * 10) / 10,
          },
          progress: pY,
          rate: D.rate || 1,
          lastPlayedAt: Date.now(),
        };
      if (D.finished && pY < 0.99) pG.finished = false;
      pf = Date.now();
      Object.assign(D, pG);
      api.store.patch(COL, D.id, pG).catch(() => {});
      pM();
    }
    const ps = debounce(pi, 1500),
      pM = debounce(L, 400);
    this.flush = pi;
    this.focus = () => {
      if (!root.contains(document.activeElement))
        root.focus({
          preventScroll: true,
        });
    };
    window.addEventListener('beforeunload', pi);
    j.addEventListener('timeupdate', () => {
      if (!D || J != null) return;
      pD();
      if (Date.now() - pf > 5000 && !j.paused) pi();
      if (n?.mode === 'chapter') {
        const pZ = chapterAt(D, W, j.currentTime);
        if (pZ !== n.chapter) {
          const pY = D.chapters[pZ];
          if (pY?.file === W) j.currentTime = pY.start;
          pF();
        }
      }
      py();
    });
    j.addEventListener('play', () => {
      clear(abPlayButton, icon('pause'));
      pU = Date.now();
      pQ();
      window.dispatchEvent(
        new CustomEvent('omni:internal-play', {
          detail: OWNER,
        })
      );
      L();
      py(true);
    });
    j.addEventListener('pause', () => {
      clear(abPlayButton, icon('play'));
      pi();
      L();
      py(true);
    });
    j.addEventListener('seeked', () => {
      ps();
      py(true);
    });
    j.addEventListener('ratechange', () => py(true));
    j.addEventListener('volumechange', () => py(true));
    j.addEventListener('ended', () => {
      if (!D) return;
      if (n?.mode === 'chapter') {
        pF();
        if (W < D.files.length - 1) p4(W + 1, 0, false);
        return;
      }
      if (W < D.files.length - 1) return p4(W + 1, 0, true);
      b(D.id, {
        finished: true,
        progress: 1,
        pos: {
          file: W,
          time: j.duration || 0,
        },
        lastPlayedAt: Date.now(),
      });
      L();
      pW();
      toast('Книга дослушана', D.title, 'success');
    });
    j.addEventListener('error', () => {
      if (!j.src || !D) return;
      const pZ = D.files[W];
      toast(
        'Файл не воспроизводится',
        (pZ?.title || '') + ': файл не найден или формат не поддерживается (WMA Chromium не умеет)',
        'warning',
        null,
        6000
      );
    });
    async function pI(pZ) {
      const pY = pZ.files
        .map((pA, ph) => [pA, ph])
        .filter(([pA]) => !(pA.duration > 0))
        .slice(0, 400);
      if (!pY.length) return;
      const audio = new Audio();
      audio.preload = 'metadata';
      audio.muted = true;
      let pt = false;
      for (const [pA] of pY) {
        if (D?.id !== pZ.id) break;
        const ph = await new Promise((pv) => {
          const pV = (pd) => {
              clearTimeout(pa);
              audio.onloadedmetadata = audio.onerror = null;
              pv(pd);
            },
            pa = setTimeout(() => pV(0), 15000);
          audio.onloadedmetadata = () => pV(isFinite(audio.duration) ? audio.duration : 0);
          audio.onerror = () => pV(0);
          audio.src = api.url('/audiobooks/stream?path=' + enc(pA.path));
        });
        ph > 0 && ((pA.duration = Math.round(ph * 1000) / 1000), (pt = true));
      }
      audio.removeAttribute('src');
      audio.load();
      pt &&
        (await b(pZ.id, {
          files: pZ.files,
          duration: totalOf(pZ),
        }),
        D?.id === pZ.id && (pz(), pD()),
        L());
    }
    let pu = 0,
      pq = false;
    function py(pZ) {
      if (!pq) return;
      const pY = Date.now();
      if (!pZ && pY - pu < 2000) return;
      pu = pY;
      const pG = !!(D && j.src),
        pt = pG && durationsKnown(D),
        pA = pG ? D.chapters[chapterAt(D, W, p8())] : null,
        ph = {
          hasTrack: pG,
          playing: pG && !j.paused,
          title: pG ? D.title : '',
          artist: pG
            ? [D.author, D.chapters.length > 1 ? pA?.title : null].filter(Boolean).join(' — ')
            : '',
          position: pG ? (pt ? fileStarts(D)[W] + p8() : p8()) : 0,
          duration: pG ? (pt ? totalOf(D) : j.duration || 0) : 0,
          rate: j.playbackRate || 1,
          video: false,
          volume: volume,
          muted: j.muted,
          path: pG ? D.files[W].path : null,
          owner: OWNER,
          cover: pG ? D.coverFile || null : null,
        };
      if (window.omniMobile)
        try {
          window.OmniNative?.keepAlive?.(ph.playing);
        } catch {}
      else api.post('/media/internal', ph).catch(() => {});
      if ('mediaSession' in navigator && pZ && pG) {
        navigator.mediaSession.playbackState = ph.playing ? 'playing' : 'paused';
        if (
          navigator.mediaSession.metadata?.title !== ph.title ||
          navigator.mediaSession.metadata?.artist !== ph.artist
        )
          navigator.mediaSession.metadata = new MediaMetadata({
            title: ph.title,
            artist: ph.artist,
            album: 'Аудиокниги',
            artwork: [
              {
                src: d(D, 512),
              },
            ],
          });
      }
    }
    function pH(pZ) {
      if (!D) return;
      if (!durationsKnown(D)) return p7(W, pZ);
      const pY = fileStarts(D);
      let pG = pY.length - 1;
      while (pG > 0 && pY[pG] > pZ) pG--;
      p7(pG, pZ - pY[pG]);
    }
    const pc = ({ cmd: cmd, value: value, owner: owner }) => {
      if (owner !== OWNER || !D) return;
      if (cmd === 'toggle') p6();
      else {
        if (cmd === 'play') {
          if (j.paused) p5();
        } else {
          if (cmd === 'pause' || cmd === 'stop') j.pause();
          else {
            if (cmd === 'next') pp(1);
            else {
              if (cmd === 'prev') pp(-1);
              else {
                if (cmd === 'seek') pH(+value || 0);
                else {
                  if (cmd === 'volume') pl(+value || 0);
                  else {
                    if (cmd === 'mute') j.muted = !!value;
                  }
                }
              }
            }
          }
        }
      }
    };
    api.on('media.internal', pc);
    function pQ() {
      pq = true;
      if (!('mediaSession' in navigator)) return;
      const pZ = (pG) => () =>
          pc({
            cmd: pG,
            owner: OWNER,
          }),
        pY = (pG, pt) => {
          try {
            navigator.mediaSession.setActionHandler(pG, pt);
          } catch {}
        };
      pY('play', pZ('play'));
      pY('pause', pZ('pause'));
      pY('stop', pZ('stop'));
      pY('nexttrack', pZ('next'));
      pY('previoustrack', pZ('prev'));
      pY('seekforward', () => p9(15));
      pY('seekbackward', () => p9(-15));
    }
    window.addEventListener('omni:internal-play', (event) => {
      if (event.detail !== OWNER) {
        pq = false;
        if (!j.paused) j.pause();
      }
    });
    const pr = (pZ) =>
      !!pZ.target.closest?.(
        'input:not([type=range]):not([type=checkbox]), textarea, select, [contenteditable]'
      );
    document.addEventListener('keyup', (event) => {
      if (
        event.code === 'Space' &&
        root.classList.contains('active') &&
        D &&
        !pr(event) &&
        event.target.closest?.('button') &&
        !document.querySelector('.modal-back')
      )
        event.preventDefault();
    });
    document.addEventListener('keydown', (event) => {
      if (!root.classList.contains('active') || !D) return;
      if (pr(event) || document.querySelector('.modal-back')) return;
      if (event.ctrlKey || event.altKey || event.metaKey) return;
      const code = event.code;
      let pG = true;
      if (code === 'Space' || code === 'KeyK') p6();
      else {
        if (code === 'ArrowLeft') p9(event.shiftKey ? -30 : -15);
        else {
          if (code === 'ArrowRight') p9(event.shiftKey ? 30 : 15);
          else {
            if (code === 'ArrowUp') pl(volume + 0.05);
            else {
              if (code === 'ArrowDown') pl(volume - 0.05);
              else {
                if (code === 'PageUp') pp(-1);
                else {
                  if (code === 'PageDown') pp(1);
                  else {
                    if (code === 'BracketLeft') po((j.playbackRate || 1) - 0.1);
                    else {
                      if (code === 'BracketRight') po((j.playbackRate || 1) + 0.1);
                      else {
                        if (code === 'KeyB') pS();
                        else {
                          if (code === 'KeyM') j.muted = !j.muted;
                          else pG = false;
                        }
                      }
                    }
                  }
                }
              }
            }
          }
        }
      }
      if (pG) event.preventDefault();
    });
    for (const pZ of [abListElement, abMainElement]) {
      pZ.addEventListener('dragover', (event) => {
        event.preventDefault();
        event.stopPropagation();
      });
      pZ.addEventListener('drop', (event) => {
        event.preventDefault();
        event.stopPropagation();
        R([...event.dataTransfer.files].map((pG) => window.omni.pathForFile(pG)));
      });
    }
    px();
    po(1, false);
    p3();
    await w();
    const current = cfg().current;
    if (current && l.some((pY) => pY.id === current)) p2(current);
    else {
      if (l.length) p2(C()[0].id);
    }
  },
};
