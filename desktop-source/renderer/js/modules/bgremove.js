import { api } from '../api.js';
import {
  h,
  clear,
  icon,
  btn,
  iconBtn,
  seg,
  toggle,
  toast,
  guard,
  bytes,
  pickFiles,
  pickFolder,
  confirmDialog,
  dirName,
  pathJoin,
} from '../ui.js';
const IMAGE_EXTS = ['png', 'jpg', 'jpeg', 'webp', 'bmp', 'gif', 'avif', 'jfif'],
  opt = JSON.parse(localStorage.getItem('bg-opts') || '{}'),
  o = {
    model: 'silueta',
    mode: 'transparent',
    color: '#ffffff',
    blur: 24,
    edge: 'soft',
    crop: false,
    padding: 4,
    format: 'png',
    dest: '',
    ...opt,
  },
  saveOpts = () => localStorage.setItem('bg-opts', JSON.stringify(o));
let results = [],
  models = [],
  downloadSub = null;
export function bgTab(l, D) {
  const W = h('div', {
      class: 'col',
      style: {
        gap: '6px',
      },
    }),
    J = h('div', {
      class: 'col',
    }),
    bgResultsElement = h('div', {
      class: 'bg-results',
    }),
    P = h('div', {
      class: 'small muted',
    }),
    dropHintElement = h(
      'div',
      {
        class: 'drop-hint bg-drop',
      },
      icon('image-up', 30),
      h('div', 'Перетащите фото — получите PNG без фона'),
      h(
        'div',
        {
          class: 'tiny',
        },
        'Можно сразу много (пакетный режим). PNG, JPEG, WebP, BMP, GIF, AVIF.'
      ),
      h(
        'div',
        {
          class: 'row mt-s',
          style: {
            justifyContent: 'center',
          },
        },
        btn('Выбрать фото', {
          icon: 'folder-open',
          onClick: async () =>
            X(
              await pickFiles({
                multi: true,
                title: 'Фото для удаления фона',
                filters: [
                  {
                    name: 'Изображения',
                    extensions: IMAGE_EXTS,
                  },
                ],
              })
            ),
        }),
        btn('Папку целиком', {
          icon: 'folder-plus',
          onClick: async () => {
            const f = await pickFolder('Папка с фото');
            if (!f) return;
            const i = await guard(() => api.get('/fs/list?path=' + encodeURIComponent(f))),
              s = i?.items || i || [];
            X(
              s
                .filter(
                  (M) =>
                    !M.isDir &&
                    IMAGE_EXTS.includes(
                      String(M.ext || '')
                        .replace('.', '')
                        .toLowerCase()
                    )
                )
                .map((M) => M.path)
            );
          },
        })
      )
    );
  dropHintElement.addEventListener('dragover', (event) => {
    event.preventDefault();
    event.stopPropagation();
    dropHintElement.classList.add('over');
  });
  dropHintElement.addEventListener('dragleave', () => dropHintElement.classList.remove('over'));
  dropHintElement.addEventListener('drop', (event) => {
    event.preventDefault();
    event.stopPropagation();
    dropHintElement.classList.remove('over');
    X([...event.dataTransfer.files].map((i) => window.omni.pathForFile(i)));
  });
  clear(
    l,
    h(
      'div',
      {
        class: 'bg-layout',
      },
      h(
        'div',
        {
          class: 'col',
        },
        h(
          'div',
          {
            class: 'card col',
          },
          h('h3', 'Модель'),
          W,
          h(
            'div',
            {
              class: 'tiny muted',
            },
            'Модель скачивается один раз (с GitHub проекта rembg) и работает без интернета. Фото никуда не отправляются.'
          )
        ),
        h(
          'div',
          {
            class: 'card col',
          },
          h('h3', 'Результат'),
          J
        )
      ),
      h(
        'div',
        {
          class: 'col',
        },
        dropHintElement,
        h(
          'div',
          {
            class: 'row',
          },
          P,
          h('div', {
            class: 'grow',
          }),
          btn('Очистить', {
            icon: 'trash-2',
            cls: 'sm ghost',
            onClick: () => {
              for (const f of results) {
                if (f.url) URL.revokeObjectURL(f.url);
              }
              results = [];
              U();
            },
          })
        ),
        bgResultsElement
      )
    )
  );
  async function S() {
    models = await api.get('/bg/models').catch(() => []);
    if (!models.some((f) => f.id === o.model)) o.model = models[0]?.id || 'silueta';
    j();
  }
  function j() {
    clear(
      W,
      models.map((f) => {
        const i = f.total ? Math.round((f.received / f.total) * 100) : 0;
        return h(
          'label',
          {
            class: ['bg-model', o.model === f.id && 'on'],
          },
          h('input', {
            type: 'radio',
            name: 'bg-model',
            checked: o.model === f.id,
            onChange: () => {
              o.model = f.id;
              saveOpts();
              j();
            },
          }),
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
                class: 'row',
              },
              h('b', f.name),
              h(
                'span',
                {
                  class: 'tiny muted',
                },
                bytes(f.size, 0) + ' · ' + f.input + 'px'
              )
            ),
            h(
              'div',
              {
                class: 'tiny muted',
              },
              f.note
            ),
            f.downloading
              ? h(
                  'div',
                  {
                    class: 'row',
                    style: {
                      marginTop: '4px',
                    },
                  },
                  h(
                    'div',
                    {
                      class: 'progress grow',
                    },
                    h('i', {
                      style: {
                        width: i + '%',
                      },
                    })
                  ),
                  h(
                    'span',
                    {
                      class: 'tiny mono',
                    },
                    i + '%'
                  )
                )
              : null
          ),
          f.downloaded
            ? h(
                'span',
                {
                  class: 'row',
                },
                h(
                  'span',
                  {
                    class: 'chip active',
                    title: 'Скачана',
                  },
                  icon('check', 12),
                  'есть'
                ),
                iconBtn(
                  'trash-2',
                  'Удалить модель с диска',
                  async (event) => {
                    event.preventDefault();
                    if (
                      await confirmDialog(
                        'Удалить модель «' + f.name + '» (' + bytes(f.size, 0) + ')?',
                        {
                          ok: 'Удалить',
                          danger: true,
                        }
                      )
                    )
                      guard(async () => {
                        models = await api.del('/bg/models/' + f.id);
                        j();
                      });
                  },
                  'sm ghost'
                )
              )
            : f.downloading
              ? btn('Отмена', {
                  cls: 'sm',
                  onClick: (event) => {
                    event.preventDefault();
                    api.post('/bg/models/' + f.id + '/cancel').then((M) => {
                      models = M;
                      j();
                    });
                  },
                })
              : btn(f.received > 0 ? 'Докачать' : 'Скачать', {
                  cls: 'sm',
                  icon: 'download',
                  onClick: (event) => {
                    event.preventDefault();
                    g(f.id);
                  },
                })
        );
      })
    );
  }
  async function g(f) {
    const i = await guard(() => api.post('/bg/models/' + f + '/download'));
    i && ((models = i), j());
  }
  downloadSub?.();
  downloadSub = api.on('bg.download', (f) => {
    const i = models.find((s) => s.id === f.id);
    if (!i) return;
    Object.assign(i, {
      received: f.received,
      total: f.total,
      downloading: !(f.done || f.error || f.canceled),
      downloaded: !!f.done || i.downloaded,
    });
    if (f.error) toast('Модель не скачалась', f.error, 'error', null, 8000);
    f.done && (toast('Модель готова', i.name, 'success'), F());
    if (W.isConnected) j();
  });
  function m() {
    const f = (I, u, q) =>
        h(
          'div',
          {
            class: 'set-row',
          },
          h(
            'div',
            {
              class: 'grow',
            },
            h('div', I),
            q
              ? h(
                  'div',
                  {
                    class: 'tiny muted',
                  },
                  q
                )
              : null
          ),
          u
        ),
      wsColorElement = h('input', {
        type: 'color',
        class: 'ws-color',
        value: o.color,
        onInput: (I) => {
          o.color = I.target.value;
          saveOpts();
        },
      }),
      s = h('input', {
        type: 'range',
        min: 4,
        max: 80,
        step: 1,
        value: o.blur,
        onInput: (I) => {
          o.blur = +I.target.value;
          saveOpts();
          M.textContent = o.blur;
        },
      }),
      M = h(
        'span',
        {
          class: 'mono small',
        },
        o.blur
      );
    clear(
      J,
      f(
        'Фон',
        seg(
          [
            ['transparent', 'Прозрачный'],
            ['color', 'Цвет'],
            ['blur', 'Размытие'],
          ],
          o.mode,
          (I) => {
            o.mode = I;
            if (I !== 'transparent' && o.format === 'png') o.format = 'png';
            saveOpts();
            m();
          }
        )
      ),
      o.mode === 'color'
        ? f(
            'Цвет фона',
            h(
              'div',
              {
                class: 'row',
              },
              ['#ffffff', '#000000', '#f3f4f6', '#3b82f6', '#22c55e', '#ef4444'].map((I) =>
                h('span', {
                  class: 'swatch',
                  style: {
                    background: I,
                  },
                  onClick: () => {
                    o.color = I;
                    wsColorElement.value = I;
                    saveOpts();
                  },
                })
              ),
              wsColorElement
            )
          )
        : null,
      o.mode === 'blur'
        ? f(
            'Сила размытия',
            h(
              'div',
              {
                class: 'row',
              },
              s,
              M
            ),
            'Объект остаётся резким, фон — как на портретной камере'
          )
        : null,
      f(
        'Края',
        seg(
          [
            ['soft', 'Мягкие'],
            ['hard', 'Чёткие'],
          ],
          o.edge,
          (I) => {
            o.edge = I;
            saveOpts();
          }
        ),
        'Мягкие — для волос и меха; чёткие — для предметов и логотипов'
      ),
      f(
        'Обрезать по объекту',
        toggle(o.crop, (I) => {
          o.crop = I;
          saveOpts();
        }),
        'Убрать пустые поля вокруг (удобно для стикеров)'
      ),
      o.mode !== 'transparent'
        ? f(
            'Формат',
            seg(
              [
                ['png', 'PNG'],
                ['jpeg', 'JPEG'],
              ],
              o.format,
              (I) => {
                o.format = I;
                saveOpts();
              }
            )
          )
        : null,
      f(
        'Куда сохранять',
        h(
          'div',
          {
            class: 'row',
          },
          seg(
            [
              ['', 'Рядом с фото'],
              ['dir', 'В папку…'],
            ],
            o.dest ? 'dir' : '',
            async (I) => {
              if (I === 'dir') {
                const u = await pickFolder('Куда сохранять результаты');
                o.dest = u || '';
              } else o.dest = '';
              saveOpts();
              m();
            }
          )
        ),
        o.dest || 'Файл «имя_без_фона.png» рядом с исходным'
      )
    );
  }
  let x = false;
  function X(f) {
    const i = (f || []).filter((s) => IMAGE_EXTS.includes(s.split('.').pop().toLowerCase()));
    if (!i.length)
      return f?.length
        ? toast('Не картинки', 'Поддерживаются PNG, JPEG, WebP, BMP, GIF, AVIF', 'warning')
        : null;
    for (const s of i)
      results.unshift({
        src: s,
        name: s.split(/[\\/]/).pop(),
        state: 'queued',
      });
    U();
    F();
  }
  async function F() {
    if (x) return;
    const f = models.find((i) => i.id === o.model);
    if (results.some((i) => i.state === 'queued') && f && !f.downloaded) {
      if (!f.downloading)
        toast(
          'Нужна модель',
          'Скачиваю «' + f.name + '» (' + bytes(f.size, 0) + ') — обработка начнётся сама',
          'info'
        );
      if (!f.downloading) g(f.id);
      U();
      return;
    }
    x = true;
    try {
      for (
        let i = results.findLast((s) => s.state === 'queued');
        i;
        i = results.findLast((s) => s.state === 'queued')
      ) {
        i.state = 'busy';
        U();
        const s = performance.now();
        try {
          Object.assign(
            i,
            await processImage(
              i.src,
              models.find((M) => M.id === o.model),
              {
                ...o,
              }
            )
          );
          i.state = 'done';
          i.ms = Math.round(performance.now() - s);
        } catch (error) {
          i.state = 'error';
          i.error = error.message;
        }
        U();
      }
    } finally {
      x = false;
    }
  }
  function U() {
    const length = results.filter((M) => M.state === 'queued' || M.state === 'busy').length,
      length2 = results.filter((M) => M.state === 'done').length;
    P.textContent = results.length
      ? 'Готово: ' + length2 + ' из ' + results.length + (length ? ' · в очереди ' + length : '')
      : '';
    const s = models.find((M) => M.id === o.model);
    clear(
      bgResultsElement,
      results.map((M) => {
        if (M.state !== 'done')
          return h(
            'div',
            {
              class: 'bg-card',
            },
            h(
              'div',
              {
                class: 'bg-thumb center',
              },
              M.state === 'error'
                ? icon('x-circle', 28)
                : M.state === 'busy'
                  ? h('span', {
                      class: 'spinner',
                    })
                  : icon(s?.downloading ? 'download' : 'clock', 26)
            ),
            h(
              'div',
              {
                class: 'bg-meta',
              },
              h(
                'div',
                {
                  class: 'ellipsis small',
                },
                M.name
              ),
              h(
                'div',
                {
                  class: ['tiny', M.state === 'error' ? 'danger' : 'muted'],
                },
                M.state === 'error'
                  ? M.error
                  : M.state === 'busy'
                    ? 'Обрабатываю…'
                    : s?.downloading
                      ? 'Жду модель…'
                      : 'В очереди'
              )
            )
          );
        const bgThumbElement = h(
          'div',
          {
            class: 'bg-thumb bg-compare',
            style: {
              '--pos': '100%',
            },
          },
          h('img', {
            class: 'bg-after',
            src: M.url,
            alt: '',
          }),
          h('img', {
            class: 'bg-before',
            src: M.origUrl,
            alt: '',
          })
        );
        bgThumbElement.addEventListener('mousemove', (event) => {
          const q = bgThumbElement.getBoundingClientRect();
          bgThumbElement.style.setProperty('--pos', ((event.clientX - q.left) / q.width) * 100 + '%');
        });
        bgThumbElement.addEventListener('mouseleave', () =>
          bgThumbElement.style.setProperty('--pos', '100%')
        );
        return h(
          'div',
          {
            class: 'bg-card',
          },
          bgThumbElement,
          h(
            'div',
            {
              class: 'bg-meta',
            },
            h(
              'div',
              {
                class: 'ellipsis small',
                title: M.out,
              },
              M.out.split(/[\\/]/).pop()
            ),
            h(
              'div',
              {
                class: 'tiny muted',
              },
              M.w +
                '×' +
                M.h +
                ' · ' +
                bytes(M.size) +
                ' · ' +
                (M.ms / 1000).toFixed(1) +
                ' с · наведите — «до»'
            ),
            h(
              'div',
              {
                class: 'row',
                style: {
                  gap: '2px',
                },
              },
              iconBtn(
                'external-link',
                'Открыть',
                () => window.omni.invoke('shell:open', M.out),
                'sm ghost'
              ),
              iconBtn(
                'folder-search',
                'Показать в папке',
                () => window.omni.invoke('shell:show', M.out),
                'sm ghost'
              ),
              iconBtn(
                'copy',
                'Копировать картинку',
                async () => {
                  await window.omni.invoke('clipboard:image', M.dataUrl);
                  toast('Скопировано', 'Картинка в буфере обмена', 'success', null, 1500);
                },
                'sm ghost'
              ),
              iconBtn(
                'x',
                'Убрать из списка',
                () => {
                  URL.revokeObjectURL(M.url);
                  results = results.filter((u) => u !== M);
                  U();
                },
                'sm ghost'
              )
            )
          )
        );
      })
    );
  }
  S();
  m();
  U();
  if (D) X([D]);
}
function loadImage(l) {
  return new Promise((D, W) => {
    const image = new Image();
    image.crossOrigin = 'anonymous';
    image.onload = () => D(image);
    image.onerror = () => W(new Error('Не удалось открыть картинку (формат не поддерживается?)'));
    image.src = api.url('/media?path=' + encodeURIComponent(l));
  });
}
const canvas = (l, D) => {
  const W = document.createElement('canvas');
  W.width = l;
  W.height = D;
  return W;
};
async function processImage(l, D, J) {
  if (!D) throw new Error('Модель не выбрана');
  const z = await loadImage(l),
    naturalWidth = z.naturalWidth,
    naturalHeight = z.naturalHeight,
    input = D.input,
    canvas2 = canvas(input, input),
    m = canvas2.getContext('2d', {
      willReadFrequently: true,
    });
  m.imageSmoothingQuality = 'high';
  m.drawImage(z, 0, 0, input, input);
  const data = m.getImageData(0, 0, input, input).data,
    response = await fetch(
      api.url('/bg/mask?model=' + encodeURIComponent(D.id) + '&w=' + input + '&h=' + input),
      {
        method: 'POST',
        body: data,
        headers: {
          'Content-Type': 'application/octet-stream',
        },
      }
    );
  if (!response.ok)
    throw new Error((await response.json().catch(() => ({}))).error || 'Ошибка ' + response.status);
  const bytes2 = new Uint8Array(await response.arrayBuffer()),
    canvas3 = canvas(input, input),
    s = canvas3.getContext('2d'),
    M = s.createImageData(input, input);
  let I = input,
    u = input,
    q = -1,
    c = -1;
  for (let C = 0; C < input * input; C++) {
    let L = bytes2[C];
    if (J.edge === 'hard') L = L >= 128 ? 255 : 0;
    else L = L < 8 ? 0 : L > 247 ? 255 : L;
    M.data[C * 4 + 3] = L;
    if (L > 24) {
      const w = C % input,
        R = (C / input) | 0;
      if (w < I) I = w;
      if (w > q) q = w;
      if (R < u) u = R;
      if (R > c) c = R;
    }
  }
  if (q < 0) throw new Error('Объект не найден — модель считает всю картинку фоном');
  s.putImageData(M, 0, 0);
  const canvas4 = canvas(naturalWidth, naturalHeight),
    K = canvas4.getContext('2d');
  K.drawImage(z, 0, 0);
  K.globalCompositeOperation = 'destination-in';
  K.imageSmoothingEnabled = true;
  K.imageSmoothingQuality = 'high';
  K.drawImage(canvas3, 0, 0, naturalWidth, naturalHeight);
  K.globalCompositeOperation = 'source-over';
  let canvas5 = canvas4;
  if (J.mode !== 'transparent') {
    canvas5 = canvas(naturalWidth, naturalHeight);
    const N = canvas5.getContext('2d');
    if (J.mode === 'color') ((N.fillStyle = J.color), N.fillRect(0, 0, naturalWidth, naturalHeight));
    else {
      const k = Math.max(2, (J.blur * Math.max(naturalWidth, naturalHeight)) / 1000);
      N.filter = 'blur(' + k + 'px)';
      N.drawImage(z, -k * 2, -k * 2, naturalWidth + k * 4, naturalHeight + k * 4);
      N.filter = 'none';
    }
    N.drawImage(canvas4, 0, 0);
  }
  if (J.crop) {
    const B = (J.padding / 100) * Math.max(naturalWidth, naturalHeight),
      e = Math.max(0, Math.floor((I / input) * naturalWidth - B)),
      b = Math.max(0, Math.floor((u / input) * naturalHeight - B)),
      T = Math.min(naturalWidth, Math.ceil(((q + 1) / input) * naturalWidth + B)),
      O = Math.min(naturalHeight, Math.ceil(((c + 1) / input) * naturalHeight + B)),
      p0 = canvas(T - e, O - b);
    p0.getContext('2d').drawImage(canvas5, e, b, T - e, O - b, 0, 0, T - e, O - b);
    canvas5 = p0;
  }
  const Y = J.mode === 'transparent' || J.format === 'png' ? 'image/png' : 'image/jpeg',
    G = await new Promise((p1) => canvas5.toBlob(p1, Y, 0.92)),
    t = await new Promise((p1) => {
      const p2 = new FileReader();
      p2.onload = () => p1(p2.result);
      p2.readAsDataURL(G);
    }),
    A = J.dest || dirName(l),
    v = l
      .split(/[\\/]/)
      .pop()
      .replace(/\.[^.]+$/, ''),
    V = J.mode === 'transparent' ? '_без_фона' : J.mode === 'color' ? '_фон' : '_размытие',
    d = await freeName(pathJoin(A, '' + v + V), Y === 'image/png' ? 'png' : 'jpg');
  await window.omni.invoke('file:saveDataUrl', d, t);
  return {
    out: d,
    url: URL.createObjectURL(G),
    origUrl: z.src,
    dataUrl: t,
    w: canvas5.width,
    h: canvas5.height,
    size: G.size,
  };
}
async function freeName(l, D) {
  for (let W = 0; W < 1000; W++) {
    const J = W ? l + ' (' + W + ').' + D : l + '.' + D,
      z = await api
        .get('/fs/info?path=' + encodeURIComponent(J))
        .then(() => true)
        .catch(() => false);
    if (!z) return J;
  }
  return l + '-' + Date.now() + '.' + D;
}
