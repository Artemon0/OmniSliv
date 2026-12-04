import { api, settings } from '../api.js';
import {
  h,
  clear,
  icon,
  btn,
  iconBtn,
  pageHead,
  guard,
  toast,
  select,
  bytes,
  empty,
  confirmDialog,
  promptDialog,
  pickFiles,
  pickFolder,
  dateTime,
  progress,
  dirName,
  pathJoin,
  PSEP,
} from '../ui.js';
const KIND = {
    phone: ['smartphone', 'Телефон'],
    tablet: ['tablet', 'Планшет'],
    vr: ['glasses', 'VR-шлем'],
    tv: ['tv', 'Телевизор'],
    camera: ['camera', 'Камера'],
    player: ['music', 'Плеер'],
    ebook: ['book-open', 'Электронная книга'],
    flash: ['usb', 'Флешка'],
    card: ['memory-stick', 'Карта памяти'],
    disk: ['hard-drive', 'Внешний диск'],
  },
  IMAGE = /\.(jpe?g|png|heic|heif|webp|gif|bmp|dng)$/i,
  VIDEO = /\.(mp4|mov|3gp|mkv|avi|m4v|webm)$/i,
  AUDIO = /\.(mp3|flac|wav|ogg|m4a|aac|opus)$/i,
  PLACES = [
    ['DCIM', 'Фото и видео', 'camera'],
    ['Download', 'Загрузки', 'download'],
    ['Pictures', 'Изображения', 'image'],
    ['Movies', 'Фильмы', 'film'],
    ['Music', 'Музыка', 'music'],
    ['Documents', 'Документы', 'file-text'],
    ['Oculus', 'Oculus (скриншоты, видео)', 'glasses'],
    ['Books', 'Книги', 'book-open'],
  ];
export default {
  async mount(root) {
    let l = [],
      D = null,
      W = null,
      J = null,
      z = [],
      P = [],
      n = new Set(),
      S = null;
    const g = new Map(),
      m = new Map(),
      x = h('div', {
        class: 'col',
        style: {
          gap: '8px',
        },
      }),
      X = h('div', {
        class: 'col',
      }),
      F = h('div', {
        class: 'col',
      });
    clear(
      root,
      pageHead(
        'usb',
        'USB-устройства',
        'Телефоны, планшеты, VR-шлемы, камеры, флешки и диски — в том числе через переходники и хабы',
        [
          btn('Обновить', {
            icon: 'refresh-cw',
            cls: 'sm',
            onClick: f,
          }),
        ]
      ),
      h(
        'div',
        {
          class: 'usb-layout',
        },
        h(
          'div',
          {
            class: 'col',
          },
          x
        ),
        h(
          'div',
          {
            class: 'col',
            style: {
              minWidth: 0,
            },
          },
          F,
          X
        )
      )
    );
    const U = () => settings.get().usb?.conflict || 'rename';
    async function f() {
      clear(
        x,
        h(
          'div',
          {
            class: 'card row',
          },
          h('span', {
            class: 'spinner',
          }),
          'Ищу устройства…'
        )
      );
      const v = await api
        .get('/usb/devices')
        .catch((error) => (toast('USB', error.message, 'error'), []));
      i(v);
    }
    function i(v) {
      l = v;
      D &&
        !l.some((V) => V.id === D.id) &&
        (toast('Устройство отключено', D.name, 'warning'), (D = null), (W = null));
      if (D) D = l.find((V) => V.id === D.id);
      if (!D && l.length) I(l.find((V) => V.storages.length) || l[0]);
      s();
      if (!D) H();
    }
    function s() {
      if (!l.length)
        return clear(
          x,
          h(
            'div',
            {
              class: 'card col',
            },
            empty('usb', 'Ничего не подключено', 'Подключите устройство — оно появится само.')
          ),
          M()
        );
      clear(
        x,
        l.map((v) => {
          const [V, a] = KIND[v.kind] || KIND.phone;
          return h(
            'div',
            {
              class: ['usb-dev', D?.id === v.id && 'on'],
              onClick: () => I(v),
            },
            h(
              'div',
              {
                class: 'row',
              },
              h(
                'div',
                {
                  class: 'icon-tile',
                },
                icon(V)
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
                    style: {
                      display: 'block',
                    },
                  },
                  v.name
                ),
                h(
                  'div',
                  {
                    class: 'tiny muted ellipsis',
                  },
                  [
                    a,
                    v.manufacturer,
                    v.model && v.model !== v.name ? v.model : null,
                    v.transport !== 'USB' ? v.transport : null,
                  ]
                    .filter(Boolean)
                    .join(' · ')
                )
              ),
              v.battery != null
                ? h(
                    'span',
                    {
                      class: 'tiny muted',
                      title: 'Заряд',
                    },
                    icon(v.battery > 20 ? 'battery-medium' : 'battery-low', 14),
                    ' ' + v.battery + '%'
                  )
                : null
            ),
            v.storages.map((C) =>
              C.total > 0
                ? h(
                    'div',
                    {
                      class: 'col',
                      style: {
                        gap: '3px',
                        marginTop: '6px',
                      },
                    },
                    h(
                      'div',
                      {
                        class: 'row tiny',
                      },
                      h(
                        'span',
                        {
                          class: 'ellipsis grow',
                        },
                        C.name
                      ),
                      h(
                        'span',
                        {
                          class: 'muted',
                        },
                        'свободно ' + bytes(C.free) + ' из ' + bytes(C.total)
                      )
                    ),
                    progress(((C.total - C.free) / C.total) * 100)
                  )
                : null
            ),
            v.hint
              ? h(
                  'div',
                  {
                    class: 'banner warn mt-s',
                    style: {
                      padding: '6px 10px',
                    },
                  },
                  icon('info'),
                  h(
                    'div',
                    {
                      class: 'tiny',
                    },
                    v.hint
                  )
                )
              : null
          );
        }),
        M(true)
      );
    }
    function M(v) {
      const V = [
        [
          'smartphone',
          'Android',
          'Разблокируйте телефон → шторка уведомлений → «USB» → «Передача файлов». Дешёвые кабели бывают «только для зарядки».',
        ],
        [
          'tablet',
          'iPhone и iPad',
          'Windows видит только фото и видео — работает «Импорт фото». Нажмите «Доверять этому компьютеру».',
        ],
        ['glasses', 'Meta Quest, Pico', 'Наденьте шлем и нажмите «Разрешить доступ к данным».'],
        [
          'tv',
          'Телевизор',
          'Чаще всего — через флешку: скопируйте файлы на неё здесь. Android TV с MTP — как телефон.',
        ],
        [
          'cable',
          'Переходники и хабы',
          'OTG-переходники, USB-C хабы и картридеры работают так же — устройство появится в списке.',
        ],
      ];
      return h(
        'details',
        {
          class: 'card usb-tips',
          open: !v,
        },
        h(
          'summary',
          {
            class: 'small',
          },
          icon('lightbulb', 14),
          ' Если устройство не видно'
        ),
        h(
          'div',
          {
            class: 'col',
            style: {
              gap: '8px',
              marginTop: '8px',
            },
          },
          V.map(([a, d, C]) =>
            h(
              'div',
              {
                class: 'row',
                style: {
                  alignItems: 'flex-start',
                },
              },
              icon(a, 16),
              h(
                'div',
                h(
                  'b',
                  {
                    class: 'small',
                  },
                  d
                ),
                h(
                  'div',
                  {
                    class: 'tiny muted',
                  },
                  C
                )
              )
            )
          )
        ),
        h(
          'label',
          {
            class: 'ws-check mt-s small',
          },
          (() => {
            const a = h('input', {
              type: 'checkbox',
              checked: settings.get().usb?.notifyConnect !== false,
              onChange: (d) =>
                settings.patch({
                  usb: {
                    notifyConnect: d.target.checked,
                  },
                }),
            });
            return a;
          })(),
          'Уведомлять при подключении'
        )
      );
    }
    function I(v) {
      D = v;
      n = new Set();
      const V = v.storages[0];
      J = V?.root || null;
      W = v.storages.length > 1 ? null : J;
      s();
      if (W) u();
      else H();
    }
    async function u(v = W) {
      W = v;
      n = new Set();
      clear(
        X,
        h(
          'div',
          {
            class: 'card row',
          },
          h('span', {
            class: 'spinner',
          }),
          'Читаю папку…'
        )
      );
      try {
        z = await api.get(
          '/usb/list?device=' + encodeURIComponent(D.id) + '&path=' + encodeURIComponent(W)
        );
        if (W === J) P = z.filter((V) => V.isDir).map((V) => V.name);
      } catch (error) {
        z = [];
        toast('Не удалось открыть', error.message, 'error');
      }
      H();
    }
    const q = () => {
      if (!W || !J) return [];
      const v = W.slice(J.length).split(/[\\/]/).filter(Boolean);
      return v.map((V, a) => [V, pathJoin(J, v.slice(0, a + 1).join(PSEP))]);
    };
    function y(v) {
      if (v.isDir) return icon('folder', 18);
      if (IMAGE.test(v.name)) {
        const V = D.id.startsWith('mtp:')
          ? api.url(
              '/usb/thumb?device=' + encodeURIComponent(D.id) + '&path=' + encodeURIComponent(v.path)
            )
          : api.url('/fs/icon?path=' + encodeURIComponent(v.path) + '&size=48');
        return h('img', {
          class: 'usb-thumb',
          src: V,
          loading: 'lazy',
          alt: '',
          onError: (a) => a.target.replaceWith(icon('image', 18)),
        });
      }
      return icon(
        VIDEO.test(v.name)
          ? 'film'
          : AUDIO.test(v.name)
            ? 'music'
            : /\.apk$/i.test(v.name)
              ? 'package'
              : 'file',
        18
      );
    }
    function H() {
      if (!D)
        return clear(
          X,
          l.length
            ? h(
                'div',
                {
                  class: 'card',
                },
                empty('mouse-pointer-2', 'Выберите устройство слева')
              )
            : null
        );
      if (!D.storages.length)
        return clear(
          X,
          h(
            'div',
            {
              class: 'card',
            },
            empty(
              'lock',
              'Нет доступа к файлам',
              D.hint || 'Разблокируйте устройство и разрешите передачу файлов.'
            ),
            h(
              'div',
              {
                class: 'row',
                style: {
                  justifyContent: 'center',
                },
              },
              btn('Проверить снова', {
                icon: 'refresh-cw',
                onClick: f,
              })
            )
          )
        );
      const v = D.id.startsWith('mtp:'),
        V = h(
          'div',
          {
            class: 'card col',
          },
          h(
            'div',
            {
              class: 'row wrap',
            },
            h(
              'div',
              {
                class: 'icon-tile',
              },
              icon((KIND[D.kind] || KIND.phone)[0])
            ),
            h(
              'div',
              {
                class: 'grow',
              },
              h('b', D.name),
              h(
                'div',
                {
                  class: 'tiny muted',
                },
                v ? 'MTP — без буквы диска' : 'Накопитель с буквой диска'
              )
            ),
            btn('Импорт фото и видео', {
              icon: 'images',
              cls: 'sm primary',
              onClick: r,
            }),
            !v
              ? btn('Извлечь', {
                  icon: 'log-out',
                  cls: 'sm',
                  onClick: G,
                })
              : null
          ),
          D.storages.length > 1
            ? h(
                'div',
                {
                  class: 'row wrap',
                },
                D.storages.map((N) =>
                  h(
                    'span',
                    {
                      class: ['chip', J === N.root && 'active'],
                      onClick: () => {
                        J = N.root;
                        u(N.root);
                      },
                    },
                    icon('hard-drive', 13),
                    N.name,
                    N.total
                      ? h(
                          'span',
                          {
                            class: 'tiny muted',
                          },
                          bytes(N.free) + ' свободно'
                        )
                      : null
                  )
                )
              )
            : null
        );
      if (!W)
        return clear(
          X,
          V,
          h(
            'div',
            {
              class: 'card',
            },
            empty('hard-drive', 'Выберите хранилище', 'Например, внутреннюю память или SD-карту.')
          )
        );
      const a = PLACES.filter(([N]) => P.some((k) => k.toLowerCase() === N.toLowerCase())),
        d = S
          ? h(
              'div',
              {
                class: 'banner',
              },
              icon('upload'),
              h(
                'div',
                {
                  class: 'grow',
                },
                'Отправить ' + S.length + ' шт. из Проводника в текущую папку?'
              ),
              btn('Отправить сюда', {
                cls: 'sm primary',
                onClick: () => {
                  const N = S;
                  S = null;
                  c(N);
                },
              }),
              iconBtn('x', 'Отмена', () => {
                S = null;
                H();
              })
            )
          : null,
        C = z.length > 0 && n.size === z.length,
        usbBarElement = h(
          'div',
          {
            class: 'row wrap usb-bar',
          },
          iconBtn('arrow-up', 'Вверх', () => {
            if (W !== J) u(dirName(W) || J);
          }),
          h(
            'div',
            {
              class: 'usb-crumbs grow',
            },
            h(
              'span',
              {
                class: 'crumb',
                onClick: () => u(J),
              },
              icon('hard-drive', 13),
              (D.storages.find((N) => N.root === J) || {}).name || J
            ),
            q().map(([N, k]) => [
              h(
                'span',
                {
                  class: 'muted',
                },
                '›'
              ),
              h(
                'span',
                {
                  class: 'crumb',
                  onClick: () => u(k),
                },
                N
              ),
            ])
          ),
          btn('Загрузить сюда', {
            icon: 'upload',
            cls: 'sm',
            onClick: async () =>
              c(
                await pickFiles({
                  multi: true,
                  title: 'Файлы на ' + D.name,
                })
              ),
          }),
          iconBtn('folder-up', 'Загрузить папку', async () => {
            const N = await pickFolder('Папка на ' + D.name);
            if (N) c([N]);
          }),
          btn(n.size ? 'Скачать (' + n.size + ')' : 'Скачать папку', {
            icon: 'download',
            cls: 'sm',
            onClick: Q,
          }),
          iconBtn('folder-plus', 'Новая папка', K),
          n.size === 1 ? iconBtn('pencil', 'Переименовать', Z) : null,
          n.size ? iconBtn('trash-2', 'Удалить', Y, 'ghost danger') : null,
          iconBtn('refresh-cw', 'Обновить', () => u()),
          select(
            [
              ['rename', 'Если есть — копия (1)'],
              ['skip', 'Если есть — пропустить'],
              ['replace', 'Если есть — заменить'],
            ],
            U(),
            (N) =>
              settings.patch({
                usb: {
                  conflict: N,
                },
              })
          )
        ),
        usbTableElement = h(
          'table',
          {
            class: 'table usb-table',
          },
          h(
            'thead',
            h(
              'tr',
              h(
                'th',
                {
                  style: {
                    width: '30px',
                  },
                },
                h('input', {
                  type: 'checkbox',
                  checked: C,
                  onChange: (N) => {
                    n = N.target.checked ? new Set(z.map((k) => k.path)) : new Set();
                    H();
                  },
                })
              ),
              h('th', 'Имя'),
              h(
                'th',
                {
                  class: 'num',
                },
                'Размер'
              ),
              h('th', 'Изменён')
            )
          ),
          h(
            'tbody',
            z.map((N) =>
              h(
                'tr',
                {
                  class: n.has(N.path) ? 'selected' : '',
                  onDblclick: () => (N.isDir ? u(N.path) : null),
                  onClick: (k) => {
                    if (k.target.closest('input')) return;
                    if (!k.ctrlKey && !k.shiftKey) n = new Set();
                    n.has(N.path) ? n.delete(N.path) : n.add(N.path);
                    H();
                  },
                },
                h(
                  'td',
                  h('input', {
                    type: 'checkbox',
                    checked: n.has(N.path),
                    onChange: (k) => {
                      k.target.checked ? n.add(N.path) : n.delete(N.path);
                      H();
                    },
                  })
                ),
                h(
                  'td',
                  h(
                    'div',
                    {
                      class: 'row',
                    },
                    h(
                      'span',
                      {
                        class: 'usb-ic',
                      },
                      y(N)
                    ),
                    h(
                      'span',
                      {
                        class: 'ellipsis',
                      },
                      N.name
                    )
                  )
                ),
                h(
                  'td',
                  {
                    class: 'num small muted',
                  },
                  N.isDir ? '' : bytes(N.size)
                ),
                h(
                  'td',
                  {
                    class: 'small muted',
                  },
                  N.modified ? dateTime(N.modified) : ''
                )
              )
            )
          )
        ),
        usbFilesElement = h(
          'div',
          {
            class: 'card usb-files',
            style: {
              padding: 0,
            },
          },
          z.length
            ? usbTableElement
            : h(
                'div',
                {
                  style: {
                    padding: '30px',
                  },
                },
                empty('folder-open', 'Папка пуста', 'Перетащите сюда файлы с компьютера.')
              )
        );
      usbFilesElement.addEventListener('dragover', (event) => {
        event.preventDefault();
        event.stopPropagation();
        usbFilesElement.classList.add('over');
      });
      usbFilesElement.addEventListener('dragleave', () => usbFilesElement.classList.remove('over'));
      usbFilesElement.addEventListener('drop', (event) => {
        event.preventDefault();
        event.stopPropagation();
        usbFilesElement.classList.remove('over');
        c([...event.dataTransfer.files].map((k) => window.omni.pathForFile(k)));
      });
      clear(
        X,
        V,
        d,
        a.length
          ? h(
              'div',
              {
                class: 'row wrap',
                style: {
                  gap: '6px',
                },
              },
              a.map(([N, k, B]) =>
                h(
                  'span',
                  {
                    class: 'chip',
                    onClick: () =>
                      u(
                        pathJoin(
                          J,
                          P.find((e) => e.toLowerCase() === N.toLowerCase())
                        )
                      ),
                  },
                  icon(B, 13),
                  k
                )
              )
            )
          : null,
        h(
          'div',
          {
            class: 'card col',
            style: {
              padding: '10px',
            },
          },
          usbBarElement
        ),
        usbFilesElement,
        h(
          'div',
          {
            class: 'tiny muted',
          },
          'Двойной клик — открыть папку, Ctrl+клик — выбрать несколько. Удаление на устройстве — без корзины.'
        )
      );
    }
    async function c(v) {
      if (!v?.length || !D || !W) return;
      const V = await guard(() =>
        api.post('/usb/upload', {
          device: D.id,
          sources: v,
          dest: W,
          conflict: U(),
        })
      );
      if (V) t(V);
    }
    async function Q() {
      const v = n.size ? [...n] : [W],
        V = await pickFolder('Куда сохранить на компьютере');
      if (!V) return;
      const a = await guard(() =>
        api.post('/usb/download', {
          device: D.id,
          sources: v,
          dest: V,
          conflict: U(),
        })
      );
      if (a) t(a);
    }
    async function r() {
      const v = await guard(() =>
        api.post('/usb/import', {
          device: D.id,
        })
      );
      v &&
        (t(v),
        toast(
          'Импорт фото и видео',
          'В ' + v.dest + ' — по месяцам. Уже импортированное пропускается.',
          'info'
        ));
    }
    async function K() {
      const v = await promptDialog('Новая папка', 'Новая папка');
      if (!v) return;
      if (
        await guard(() =>
          api.post('/usb/mkdir', {
            device: D.id,
            path: W,
            name: v,
          })
        )
      )
        u();
    }
    async function Z() {
      const v = [...n][0],
        V = z.find((d) => d.path === v),
        a = await promptDialog('Новое имя', V?.name || '');
      if (!a || a === V?.name) return;
      if (
        await guard(() =>
          api.post('/usb/rename', {
            device: D.id,
            path: v,
            name: a,
          })
        )
      )
        u();
    }
    async function Y() {
      const v = [...n];
      if (
        !(await confirmDialog(
          'Удалить ' +
            v.length +
            ' шт. с устройства «' +
            D.name +
            '»? Корзины на устройстве нет — восстановить не получится.',
          {
            ok: 'Удалить',
            danger: true,
          }
        ))
      )
        return;
      if (
        await guard(() =>
          api.post('/usb/delete', {
            device: D.id,
            items: v,
          })
        )
      )
        u();
    }
    async function G() {
      const v = await guard(() =>
        api.post('/usb/eject', {
          device: D.id,
          path: '',
        })
      );
      if (v)
        toast(
          v.ok ? 'Можно отключать' : 'Не удалось извлечь',
          v.ok ? D.name : 'Закройте файлы с этого диска в других программах',
          v.ok ? 'success' : 'warning'
        );
      f();
    }
    function t(v) {
      const V = m.get(v.id),
        a = Date.now();
      if (!V)
        m.set(v.id, {
          t: a,
          b: v.bytes,
          bps: 0,
        });
      else {
        if (a - V.t > 700)
          m.set(v.id, {
            t: a,
            b: v.bytes,
            bps: ((v.bytes - V.b) / (a - V.t)) * 1000 * 0.6 + V.bps * 0.4,
          });
      }
      const state = g.get(v.id)?.state;
      g.set(v.id, v);
      A();
      if (state === 'running' && v.state !== 'running' && D && v.device === D.id && v.kind === 'upload')
        u();
    }
    function A() {
      const v = [...g.values()].sort((left, right) => right.startedAt - left.startedAt).slice(0, 6),
        V = {
          upload: 'На устройство',
          download: 'На компьютер',
          import: 'Импорт фото и видео',
        };
      clear(
        F,
        v.map((a) => {
          const d = a.totalBytes ? (a.bytes / a.totalBytes) * 100 : a.state === 'done' ? 100 : 0,
            C = m.get(a.id)?.bps || 0,
            L = C > 0 && a.totalBytes ? Math.max(0, (a.totalBytes - a.bytes) / C) : null;
          return h(
            'div',
            {
              class: ['card col usb-job', a.state],
            },
            h(
              'div',
              {
                class: 'row',
              },
              icon(a.kind === 'upload' ? 'upload' : a.kind === 'import' ? 'images' : 'download', 16),
              h(
                'b',
                {
                  class: 'small',
                },
                V[a.kind] + ' · ' + a.deviceName
              ),
              h('div', {
                class: 'grow',
              }),
              a.state === 'running'
                ? iconBtn('x', 'Остановить', () => api.post('/usb/jobs/' + a.id + '/cancel'), 'sm ghost')
                : a.dest && a.kind !== 'upload'
                  ? btn('Открыть папку', {
                      cls: 'sm ghost',
                      icon: 'folder-open',
                      onClick: () => window.omni.invoke('shell:open', a.dest),
                    })
                  : null,
              a.state !== 'running'
                ? iconBtn(
                    'x',
                    'Убрать',
                    () => {
                      g.delete(a.id);
                      A();
                    },
                    'sm ghost'
                  )
                : null
            ),
            a.state === 'running' ? progress(d, 'ok') : null,
            h(
              'div',
              {
                class: 'tiny muted',
              },
              a.state === 'running'
                ? a.files +
                    ' из ' +
                    (a.totalFiles || '…') +
                    ' · ' +
                    bytes(a.bytes) +
                    ' из ' +
                    bytes(a.totalBytes) +
                    (C ? ' · ' + bytes(C) + '/с' : '') +
                    (L != null
                      ? ' · осталось ~' + (L < 60 ? Math.ceil(L) + ' с' : Math.ceil(L / 60) + ' мин')
                      : '') +
                    (a.current ? ' · ' + a.current : '')
                : a.state === 'done'
                  ? 'Готово: ' +
                    a.files +
                    ' файл(ов), ' +
                    bytes(a.totalBytes) +
                    (a.skipped ? ', пропущено ' + a.skipped : '') +
                    (a.failed?.length ? ', ошибок ' + a.failed.length : '')
                  : a.state === 'canceled'
                    ? 'Остановлено'
                    : 'Ошибка: ' + a.error
            ),
            a.failed?.length
              ? h(
                  'details',
                  {
                    class: 'tiny',
                  },
                  h('summary', 'Что не скопировалось'),
                  a.failed.slice(0, 30).map((w) =>
                    h(
                      'div',
                      {
                        class: 'muted',
                      },
                      w
                    )
                  )
                )
              : null
          );
        })
      );
    }
    api.on('usb.changed', (v) => i(v));
    api.on('usb.job', t);
    for (const v of await api.get('/usb/jobs').catch(() => [])) g.set(v.id, v);
    A();
    this.open = (V) => {
      if (V?.upload?.length) {
        S = V.upload;
        if (D && W) H();
        else
          toast('Подключите устройство', 'Файлы отправятся, когда выберете папку на устройстве', 'info');
      }
    };
    await f();
  },
  show(params) {
    this.open?.(params);
  },
};
