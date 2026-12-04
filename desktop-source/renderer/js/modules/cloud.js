import { api } from '../api.js';
import {
  h,
  clear,
  icon,
  btn,
  pageHead,
  guard,
  toast,
  modal,
  field,
  input,
  bytes,
  dateTime,
  pickFiles,
  pickFolder,
  ctxMenu,
  confirmDialog,
} from '../ui.js';
const PROVIDERS = {
  yandex: {
    name: 'Яндекс Диск',
    color: '#fc3f1d',
    help: 'Откройте «Полигон» Яндекс Диска, нажмите «Получить OAuth-токен» и вставьте его сюда.',
    url: 'https://yandex.ru/dev/disk/poligon/',
  },
  gdrive: {
    name: 'Google Диск',
    color: '#1fa463',
    help: 'В OAuth 2.0 Playground выберите Drive API v3 (scope …/auth/drive), авторизуйтесь и скопируйте Access token. Токен действует около часа.',
    url: 'https://developers.google.com/oauthplayground/',
  },
  dropbox: {
    name: 'Dropbox',
    color: '#0061ff',
    help: 'Создайте приложение в App Console (Scoped access, права files.content.read/write) и сгенерируйте Access token.',
    url: 'https://www.dropbox.com/developers/apps',
  },
  onedrive: {
    name: 'OneDrive',
    color: '#0078d4',
    help: 'В Graph Explorer войдите, выдайте права Files.ReadWrite и скопируйте Access token.',
    url: 'https://developer.microsoft.com/graph/graph-explorer',
  },
};
export default {
  async mount(root, { navigate: navigate }) {
    let D = [],
      W = null,
      J = null,
      z = [];
    const P = h('div', {
        class: 'grid auto',
      }),
      n = h('div', {
        class: 'grid c4',
      }),
      element = h('div', {
        class: 'card hidden',
      });
    clear(
      root,
      pageHead(
        'cloud',
        'Облака',
        'Папки синхронизации на этом ПК и прямой доступ к облакам через API',
        []
      ),
      h('h2', 'Найдено на компьютере'),
      P,
      h(
        'h2',
        {
          class: 'mt',
        },
        'Подключение через API'
      ),
      n,
      h(
        'div',
        {
          class: 'mt',
        },
        element
      )
    );
    async function j() {
      const q = await api.get('/cloud/local').catch(() => []);
      clear(
        P,
        q.length
          ? q.map((y) =>
              h(
                'div',
                {
                  class: 'card hover row',
                  onClick: () =>
                    navigate('explorer', {
                      path: y.path,
                    }),
                },
                h(
                  'div',
                  {
                    class: 'icon-tile',
                    style: {
                      background: (PROVIDERS[y.provider]?.color || '#7c5cff') + '22',
                      color: PROVIDERS[y.provider]?.color || 'var(--accent)',
                    },
                  },
                  icon('folder-sync')
                ),
                h(
                  'div',
                  {
                    style: {
                      minWidth: 0,
                    },
                  },
                  h('b', y.name),
                  h(
                    'div',
                    {
                      class: 'tiny muted ellipsis',
                    },
                    y.path
                  )
                )
              )
            )
          : h(
              'div',
              {
                class: 'card muted small',
              },
              'Клиенты облаков (OneDrive, Яндекс Диск, Google Drive, Dropbox, iCloud, MEGA) не найдены. Установите клиент или подключите облако через API ниже.'
            )
      );
    }
    async function g() {
      D = await api.get('/cloud/status');
      clear(
        n,
        Object.entries(PROVIDERS).map(([q, y]) => {
          const H = D.find((Q) => Q.provider === q),
            connected = H?.connected;
          return h(
            'div',
            {
              class: 'card col',
            },
            h(
              'div',
              {
                class: 'row',
              },
              h('span', {
                class: 'color-dot',
                style: {
                  background: y.color,
                  width: '14px',
                  height: '14px',
                },
              }),
              h('b', y.name),
              h('div', {
                class: 'grow',
              }),
              connected
                ? h(
                    'span',
                    {
                      class: ['badge', H?.permanent ? 'ok' : 'warn'],
                    },
                    H?.permanent ? 'бессрочно' : 'подключено'
                  )
                : null
            ),
            h(
              'div',
              {
                class: 'row',
                style: {
                  marginTop: 'auto',
                },
              },
              connected
                ? btn('Открыть', {
                    icon: 'folder-open',
                    cls: 'primary sm',
                    onClick: () => x(q),
                  })
                : null,
              btn(connected ? 'Токен' : 'Подключить', {
                icon: 'key-round',
                cls: 'sm',
                onClick: () => m(q),
              }),
              connected
                ? btn('', {
                    icon: 'unplug',
                    cls: 'sm ghost icon',
                    title: 'Отключить',
                    onClick: () =>
                      guard(async () => {
                        await api.put('/cloud/' + q + '/token', {
                          token: null,
                        });
                        g();
                      }),
                  })
                : null
            )
          );
        })
      );
    }
    function m(q) {
      const y = PROVIDERS[q],
        H = input({
          type: 'password',
          placeholder: 'Access token',
        }),
        c = input({
          type: 'password',
          placeholder: 'Refresh token (чтобы вход не кончался)',
        }),
        Q = input({
          placeholder: 'Client ID приложения',
        }),
        r = input({
          type: 'password',
          placeholder: 'Client secret (если требуется)',
        }),
        K = h(
          'div',
          {
            class: 'col',
            style: {
              gap: '8px',
              display: 'none',
            },
          },
          field('Refresh token', c, 'С ним access-токен обновляется сам — переподключаться не нужно.'),
          field('Client ID', Q),
          field('Client secret', r, 'Для Google и Dropbox нужен secret из вашего OAuth-приложения.')
        ),
        Z = h(
          'a',
          {
            href: '#',
            onClick: (event) => {
              event.preventDefault();
              const G = K.style.display === 'none';
              K.style.display = G ? 'flex' : 'none';
              Z.textContent = G ? 'Скрыть бессрочный вход' : 'Бессрочный вход (refresh token) →';
            },
          },
          'Бессрочный вход (refresh token) →'
        );
      modal({
        title: 'Подключить ' + y.name,
        icon: 'cloud',
        body: [
          h(
            'div',
            {
              class: 'dim small',
            },
            y.help
          ),
          h(
            'a',
            {
              href: '#',
              onClick: (event) => {
                event.preventDefault();
                window.omni.invoke('shell:external', y.url);
              },
            },
            'Открыть страницу получения токена →'
          ),
          field('Access token', H, 'Хранится зашифрованным (DPAPI) только на этом компьютере.'),
          Z,
          K,
          h(
            'div',
            {
              class: 'tiny muted',
            },
            q === 'yandex'
              ? 'У Яндекса OAuth-токен из «Полигона» действует около года — refresh не обязателен.'
              : 'Без refresh-токена access-токен живёт около часа, потом нужно подключиться заново.'
          ),
        ],
        actions: [
          {
            label: 'Отмена',
          },
          {
            label: 'Сохранить',
            primary: true,
            onClick: async () => {
              if (c.value.trim() || Q.value.trim())
                await api.put('/cloud/' + q + '/auth', {
                  access: H.value.trim() || null,
                  refresh: c.value.trim() || null,
                  clientId: Q.value.trim() || null,
                  clientSecret: r.value.trim() || null,
                });
              else {
                if (!H.value.trim()) return false;
                await api.put('/cloud/' + q + '/token', {
                  token: H.value.trim(),
                });
              }
              await g();
              x(q);
            },
          },
        ],
      });
    }
    async function x(q, y = null, H = true) {
      if (H && W === q && J !== null) z.push(J);
      if (W !== q) z = [];
      W = q;
      J = y;
      element.classList.remove('hidden');
      clear(
        element,
        h(
          'div',
          {
            class: 'empty',
          },
          h('span', {
            class: 'spinner',
          })
        )
      );
      try {
        const [c, Q] = await Promise.all([
          api.get('/cloud/' + q + '/list' + (y ? '?path=' + encodeURIComponent(y) : '')),
          api.get('/cloud/' + q + '/quota').catch(() => null),
        ]);
        clear(
          element,
          h(
            'div',
            {
              class: 'row mb',
            },
            btn('', {
              icon: 'arrow-left',
              cls: 'icon',
              disabled: !z.length,
              onClick: () => x(q, z.pop(), false),
            }),
            h('b', PROVIDERS[q].name),
            h(
              'span',
              {
                class: 'muted small mono ellipsis grow',
              },
              c.path
            ),
            Q?.total
              ? h(
                  'span',
                  {
                    class: 'small muted',
                  },
                  bytes(Q.used) + ' из ' + bytes(Q.total) + (Q.user ? ' · ' + Q.user : '')
                )
              : null,
            btn('Новая папка', {
              icon: 'folder-plus',
              cls: 'sm',
              onClick: () => u(),
            }),
            btn('Загрузить файлы', {
              icon: 'upload',
              cls: 'sm',
              onClick: () => F(c.path),
            })
          ),
          c.items.length
            ? h(
                'table',
                {
                  class: 'table',
                },
                h(
                  'thead',
                  h(
                    'tr',
                    h('th', 'Имя'),
                    h('th', 'Изменён'),
                    h(
                      'th',
                      {
                        class: 'num',
                      },
                      'Размер'
                    ),
                    h('th', '')
                  )
                ),
                h(
                  'tbody',
                  c.items.map((K) =>
                    h(
                      'tr',
                      {
                        onDblclick: () => (K.isDir ? x(q, K.id) : i(K)),
                        onContextmenu: (Z) => f(Z, K),
                      },
                      h(
                        'td',
                        h(
                          'div',
                          {
                            class: 'row',
                          },
                          icon(K.isDir ? 'folder' : 'file', 16),
                          h(
                            'span',
                            {
                              class: 'ellipsis',
                            },
                            K.name
                          )
                        )
                      ),
                      h(
                        'td',
                        {
                          class: 'muted small',
                        },
                        dateTime(K.modified)
                      ),
                      h(
                        'td',
                        {
                          class: 'num small',
                        },
                        K.isDir ? '' : bytes(K.size)
                      ),
                      h(
                        'td',
                        {
                          class: 'num',
                        },
                        btn('', {
                          icon: 'ellipsis-vertical',
                          cls: 'sm ghost icon',
                          title: 'Действия',
                          onClick: (Z) => f(Z, K),
                        })
                      )
                    )
                  )
                ),
                h(
                  'div',
                  {
                    class: 'tiny muted mt-s',
                  },
                  'Правый клик по файлу — открыть, переименовать, копия, удалить.'
                )
              )
            : h(
                'div',
                {
                  class: 'empty small',
                },
                'Папка пуста'
              )
        );
      } catch (error) {
        clear(
          element,
          h(
            'div',
            {
              class: 'banner warn',
            },
            icon('alert-triangle'),
            h('div', error.message, h('br'), 'Возможно, токен истёк — обновите его кнопкой «Токен».')
          )
        );
      }
    }
    async function X(q) {
      const y = await pickFolder('Куда сохранить');
      if (!y) return;
      toast('Загрузка…', q.name, 'info', null, 2000);
      await guard(async () => {
        const H = await api.post('/cloud/' + W + '/download', {
          id: q.id,
          name: q.name,
          dest: y,
        });
        toast('Скачано', H.path, 'success', () => window.omni.invoke('shell:show', H.path));
      });
    }
    async function F(q) {
      const y = await pickFiles({
        multi: true,
        title: 'Файлы для загрузки в облако',
      });
      for (const H of y) {
        toast('Отправка…', H.split(/[\\/]/).pop(), 'info', null, 2000);
        await guard(() =>
          api.post('/cloud/' + W + '/upload', {
            path: H,
            folder: W === 'dropbox' && q === '' ? '' : J,
          })
        );
      }
      y.length && (toast('Загружено', y.length + ' файл(ов)', 'success'), x(W, J, false));
    }
    function U(q, y, H = '') {
      return new Promise((c) => {
        const Q = input({
            value: H,
            placeholder: y,
            onEnter: () => r.click(),
          }),
          r = btn('OK');
        modal({
          title: q,
          icon: 'pencil',
          body: field(y, Q),
          actions: [
            {
              label: 'Отмена',
              onClick: () => c(null),
            },
            {
              label: 'OK',
              primary: true,
              default: true,
              onClick: () => {
                const K = Q.value.trim();
                if (!K) return false;
                c(K);
              },
            },
          ],
          onClose: () => c(undefined),
        });
        setTimeout(() => {
          Q.focus();
          Q.select?.();
        }, 50);
      });
    }
    function f(q, y) {
      ctxMenu(
        q,
        [
          y.isDir
            ? {
                label: 'Открыть',
                icon: 'folder-open',
                onClick: () => x(W, y.id),
              }
            : {
                label: 'Открыть',
                icon: 'external-link',
                onClick: () => i(y),
              },
          !y.isDir && {
            label: 'Скачать',
            icon: 'download',
            onClick: () => X(y),
          },
          '-',
          {
            label: 'Переименовать',
            icon: 'pencil',
            onClick: () => s(y),
          },
          !y.isDir && {
            label: 'Создать копию',
            icon: 'copy',
            onClick: () => M(y),
          },
          '-',
          {
            label: 'Удалить',
            icon: 'trash-2',
            danger: true,
            onClick: () => I(y),
          },
        ].filter(Boolean)
      );
    }
    async function i(q) {
      await guard(async () => {
        const y = await window.omni.invoke('app:tempDir');
        toast('Открываю…', q.name, 'info', null, 1500);
        const H = await api.post('/cloud/' + W + '/download', {
          id: q.id,
          name: q.name,
          dest: y,
        });
        navigate('viewer', {
          path: H.path,
        });
      });
    }
    async function s(q) {
      const y = await U('Переименовать', 'Новое имя', q.name);
      if (!y || y === q.name) return;
      await guard(async () => {
        await api.post('/cloud/' + W + '/rename', {
          id: q.id,
          name: y,
        });
        toast('Переименовано', y, 'success');
        x(W, J, false);
      });
    }
    async function M(q) {
      const y = q.name.lastIndexOf('.'),
        H = y > 0 ? q.name.slice(0, y) : q.name,
        c = y > 0 ? q.name.slice(y) : '',
        Q = await U('Создать копию', 'Имя копии', H + ' — копия' + c);
      if (!Q) return;
      await guard(async () => {
        await api.post('/cloud/' + W + '/copy', {
          id: q.id,
          name: Q,
        });
        toast('Копия создана', Q, 'success');
        x(W, J, false);
      });
    }
    async function I(q) {
      if (
        !(await confirmDialog(
          'Удалить «' + q.name + '» в корзину облака? Оттуда его можно восстановить.',
          {
            title: 'Удаление',
            ok: 'Удалить',
            danger: true,
          }
        ))
      )
        return;
      await guard(async () => {
        await api.post('/cloud/' + W + '/delete', {
          id: q.id,
        });
        toast('Удалено', q.name, 'success');
        x(W, J, false);
      });
    }
    async function u() {
      const q = await U('Новая папка', 'Имя папки', 'Новая папка');
      if (!q) return;
      await guard(async () => {
        await api.post('/cloud/' + W + '/mkdir', {
          parent: J,
          name: q,
        });
        toast('Папка создана', q, 'success');
        x(W, J, false);
      });
    }
    j();
    g();
  },
};
