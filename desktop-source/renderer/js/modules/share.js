import { api } from '../api.js';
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
  toggle,
  copy,
  bytes,
  time,
  empty,
  pickFiles,
  pickFolder,
  debounce,
} from '../ui.js';
export default {
  async mount(root, { params: params }) {
    let shareData = await api.get('/share'),
      W = null;
    const J = new Map(),
      qrBoxElement = h('div', {
        class: 'qr-box big',
      }),
      P = h('div', {
        class: 'col',
      }),
      n = h('div', {
        class: 'col',
      });
    clear(
      root,
      pageHead(
        'qr-code',
        'Передача по QR',
        'Телефон сканирует код и скачивает или отправляет файлы через Wi-Fi — без приложений и проводов'
      ),
      h(
        'div',
        {
          class: 'share-layout',
        },
        n,
        P
      )
    );
    const S = h('textarea', {
      class: 'input',
      rows: 4,
      placeholder: 'Ссылка, адрес, код — появится на странице у телефона, там его можно скопировать',
    });
    S.value = shareData.text || '';
    S.addEventListener(
      'input',
      debounce(
        () =>
          api
            .post('/share/text', {
              text: S.value,
            })
            .catch(() => {}),
        400
      )
    );
    const dropHintElement = h(
      'div',
      {
        class: 'drop-hint',
      },
      icon('upload', 26),
      h('div', 'Перетащите сюда файлы и папки, которые нужно отдать телефону'),
      h(
        'div',
        {
          class: 'row mt-s',
          style: {
            justifyContent: 'center',
          },
        },
        btn('Файлы', {
          icon: 'file-plus',
          onClick: async () =>
            X(
              await pickFiles({
                multi: true,
                title: 'Файлы для телефона',
              })
            ),
        }),
        btn('Папка', {
          icon: 'folder-plus',
          onClick: async () => {
            const q = await pickFolder('Папка для телефона (отдаётся ZIP-архивом)');
            if (q) X([q]);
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
      X([...event.dataTransfer.files].map((y) => window.omni.pathForFile(y)));
    });
    const g = h('div', {
        class: 'list',
      }),
      m = h('div', {
        class: 'col',
        style: {
          gap: '4px',
        },
      }),
      x = h('div', {
        class: 'col',
      });
    clear(
      P,
      h(
        'div',
        {
          class: 'card col',
        },
        h(
          'div',
          {
            class: 'card-head',
          },
          h('h3', 'Отдать на телефон'),
          h(
            'div',
            {
              class: 'actions',
            },
            iconBtn('trash-2', 'Убрать все', () =>
              guard(async () => {
                shareData = await api.del('/share/items');
                F();
              })
            )
          )
        ),
        dropHintElement,
        g
      ),
      h(
        'div',
        {
          class: 'card col',
        },
        h('h3', 'Текст для телефона'),
        S
      ),
      h(
        'div',
        {
          class: 'card col',
        },
        h('h3', 'Журнал'),
        x,
        m
      )
    );
    async function X(q) {
      if (!q?.length) return;
      const y = await guard(() =>
        api.post('/share/items', {
          paths: q,
        })
      );
      y && ((shareData = y), F());
    }
    function F() {
      clear(
        g,
        shareData.items.length
          ? shareData.items.map((q) =>
              h(
                'div',
                {
                  class: 'item',
                },
                icon(q.isDir ? 'folder' : 'file', 16),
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
                      class: 'ellipsis',
                    },
                    q.name
                  ),
                  h(
                    'div',
                    {
                      class: 'tiny muted ellipsis',
                    },
                    q.isDir ? 'папка — скачается ZIP-архивом' : bytes(q.size)
                  )
                ),
                iconBtn(
                  'folder-search',
                  'Показать в папке',
                  () => window.omni.invoke('shell:show', q.path),
                  'sm ghost'
                ),
                iconBtn(
                  'x',
                  'Убрать',
                  () =>
                    guard(async () => {
                      shareData = await api.del('/share/items/' + q.id);
                      F();
                    }),
                  'sm ghost'
                )
              )
            )
          : h(
              'div',
              {
                class: 'tiny muted',
                style: {
                  padding: '6px 2px',
                },
              },
              'Пока ничего — телефон сможет только отправлять файлы сюда.'
            )
      );
    }
    async function U() {
      const q = select(
          shareData.addresses.map((K) => [
            K.ip,
            K.ip + ' — ' + K.adapter + (K.virtual ? ' (виртуальный)' : ''),
          ]),
          shareData.ip || shareData.addresses[0]?.ip,
          (K) => f(K)
        ),
        y = select(
          [
            [10, '10 минут'],
            [30, '30 минут'],
            [60, '1 час'],
            [180, '3 часа'],
            [0, 'никогда'],
          ],
          shareData.idleMinutes,
          (K) =>
            s({
              idleMinutes: +K,
            })
        ),
        H = toggle(shareData.allowUpload, (K) =>
          s({
            allowUpload: K,
          })
        ),
        c = h(
          'div',
          {
            class: 'col',
          },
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
              'Принимать файлы с телефона'
            ),
            H
          ),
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
              h('div', 'Папка для полученных'),
              h(
                'div',
                {
                  class: 'tiny muted ellipsis',
                },
                shareData.uploadDir
              )
            ),
            btn('Изменить', {
              cls: 'sm',
              onClick: async () => {
                const K = await pickFolder('Куда сохранять файлы с телефона');
                if (K)
                  s({
                    uploadDir: K,
                  });
              },
            }),
            iconBtn('folder-open', 'Открыть папку', () =>
              window.omni.invoke('shell:open', shareData.uploadDir)
            )
          ),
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
              'Выключить после простоя'
            ),
            y
          ),
          shareData.addresses.length > 1
            ? h(
                'div',
                {
                  class: 'set-row',
                },
                h(
                  'div',
                  {
                    class: 'grow',
                  },
                  h('div', 'Сеть'),
                  h(
                    'div',
                    {
                      class: 'tiny muted',
                    },
                    'Телефон должен быть в той же сети (Wi-Fi того же роутера)'
                  )
                ),
                q
              )
            : null
        );
      if (!shareData.running)
        return (
          (W = null),
          clear(
            n,
            h(
              'div',
              {
                class: 'card col share-off',
              },
              h(
                'div',
                {
                  class: 'share-hero',
                },
                icon('smartphone', 42),
                h(
                  'div',
                  h('h2', 'Передача выключена'),
                  h(
                    'div',
                    {
                      class: 'small muted',
                    },
                    'Включите — появится QR-код. Телефон должен быть подключён к той же сети, что и компьютер.'
                  )
                )
              ),
              shareData.addresses.length
                ? btn('Включить передачу', {
                    icon: 'power',
                    cls: 'primary lg',
                    onClick: () => f(q.value),
                  })
                : h(
                    'div',
                    {
                      class: 'banner warn',
                    },
                    icon('wifi-off'),
                    'Компьютер не подключён к локальной сети.'
                  ),
              c
            )
          )
        );
      if (W !== shareData.url) {
        W = shareData.url;
        const K = await api
          .post('/qr', {
            text: shareData.url,
          })
          .catch(() => null);
        qrBoxElement.innerHTML = K?.svg || '';
      }
      const Q = shareData.addresses.find((Z) => Z.ip === shareData.ip);
      clear(
        n,
        h(
          'div',
          {
            class: 'card col share-on',
          },
          h(
            'div',
            {
              class: 'row',
            },
            h('span', {
              class: 'dot-live',
            }),
            h('b', 'Передача включена'),
            h('div', {
              class: 'grow',
            }),
            btn('Выключить', {
              icon: 'power-off',
              cls: 'sm danger',
              onClick: i,
            })
          ),
          qrBoxElement,
          h(
            'div',
            {
              class: 'row share-url',
            },
            h(
              'span',
              {
                class: 'mono ellipsis grow',
              },
              shareData.url
            ),
            iconBtn('copy', 'Копировать адрес', () => copy(shareData.url)),
            iconBtn('external-link', 'Открыть здесь (проверить страницу)', () =>
              window.omni.invoke('shell:external', shareData.url)
            )
          ),
          h(
            'div',
            {
              class: 'small muted',
            },
            'Отсканируйте камерой телефона. Адрес работает только в вашей сети и только пока передача включена; ключ в адресе меняется при каждом включении.'
          ),
          Q?.virtual
            ? h(
                'div',
                {
                  class: 'banner warn',
                },
                icon('alert-triangle'),
                'Выбран виртуальный адаптер «' + Q.adapter + '» — телефон, скорее всего, его не увидит.'
              )
            : null,
          shareData.firewall === false
            ? h(
                'div',
                {
                  class: 'banner warn',
                },
                icon('shield-alert'),
                h(
                  'div',
                  {
                    class: 'grow',
                  },
                  'Если телефон не открывает страницу — брандмауэр Windows блокирует входящие подключения (часто в «общественной» сети).'
                ),
                btn('Разрешить', {
                  cls: 'sm',
                  icon: 'shield-check',
                  onClick: () =>
                    guard(async () => {
                      shareData = await api.post('/share/firewall');
                      U();
                      toast('Брандмауэр', 'Доступ для OmniDesk разрешён', 'success');
                    }),
                })
              )
            : null,
          c
        )
      );
    }
    async function f(q) {
      const y = await guard(() =>
        api.post('/share/start', {
          ip: q,
          uploadDir: shareData.uploadDir,
          allowUpload: shareData.allowUpload,
          idleMinutes: shareData.idleMinutes,
        })
      );
      y && ((shareData = y), U());
    }
    async function i() {
      const q = await guard(() => api.post('/share/stop'));
      q && ((shareData = q), U());
    }
    async function s(q) {
      const y = await guard(() =>
        api.post('/share/config', {
          uploadDir: shareData.uploadDir,
          allowUpload: shareData.allowUpload,
          idleMinutes: shareData.idleMinutes,
          ...q,
        })
      );
      y && ((shareData = y), U());
    }
    const M = {
      visit: ['smartphone', 'Открыта страница'],
      download: ['download', 'Скачано'],
      upload: ['upload', 'Получен файл'],
      text: ['message-square', 'Текст с телефона'],
    };
    function I() {
      clear(
        m,
        shareData.log.length
          ? shareData.log.slice(0, 40).map((q) => {
              const [y, H] = M[q.kind] || ['circle', q.kind];
              return h(
                'div',
                {
                  class: 'share-log',
                },
                icon(y, 15),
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
                    h('b', H),
                    q.name ? ' · ' + q.name : '',
                    q.size
                      ? h(
                          'span',
                          {
                            class: 'muted',
                          },
                          ' · ' + bytes(q.size)
                        )
                      : ''
                  ),
                  q.kind === 'text'
                    ? h(
                        'div',
                        {
                          class: 'share-text',
                        },
                        q.text
                      )
                    : null,
                  h(
                    'div',
                    {
                      class: 'tiny muted',
                    },
                    [time(q.at), q.device, q.from].filter(Boolean).join(' · ')
                  )
                ),
                q.kind === 'text' ? iconBtn('copy', 'Копировать', () => copy(q.text), 'sm ghost') : null,
                q.kind === 'upload' && q.path
                  ? iconBtn(
                      'folder-search',
                      'Показать в папке',
                      () => window.omni.invoke('shell:show', q.path),
                      'sm ghost'
                    )
                  : null
              );
            })
          : h(
              'div',
              {
                class: 'tiny muted',
              },
              'Здесь будет видно, кто открыл страницу и какие файлы переданы.'
            )
      );
    }
    function u() {
      clear(
        x,
        [...J.entries()].map(([q, y]) =>
          h(
            'div',
            {
              class: 'col',
              style: {
                gap: '4px',
              },
            },
            h(
              'div',
              {
                class: 'row small',
              },
              icon('upload', 14),
              h(
                'span',
                {
                  class: 'ellipsis grow',
                },
                q
              ),
              h(
                'span',
                {
                  class: 'muted',
                },
                y.total ? bytes(y.received) + ' из ' + bytes(y.total) : bytes(y.received)
              )
            ),
            h(
              'div',
              {
                class: 'progress',
              },
              h('i', {
                style: {
                  width: y.total ? (y.received / y.total) * 100 + '%' : '30%',
                },
              })
            )
          )
        )
      );
    }
    api.on('share.state', (q) => {
      const y =
        q.url !== shareData.url ||
        q.running !== shareData.running ||
        q.firewall !== shareData.firewall ||
        q.addresses.length !== shareData.addresses.length;
      shareData = q;
      F();
      I();
      if (y) U();
    });
    api.on('share.event', (q) => {
      shareData.log = [q, ...shareData.log];
      I();
    });
    api.on('share.progress', (q) => {
      if (q.done || q.failed) J.delete(q.name);
      else J.set(q.name, q);
      u();
      if (q.failed) toast('Передача прервалась', q.name, 'warning');
    });
    F();
    I();
    U();
    this.open = async (q) => {
      if (q?.paths?.length) await X(q.paths);
      if (q?.start && !shareData.running && shareData.addresses.length) f(shareData.addresses[0].ip);
    };
  },
  show(params) {
    this.open?.(params);
  },
};
