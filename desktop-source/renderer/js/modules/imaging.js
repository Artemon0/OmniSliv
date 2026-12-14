import { OS } from '../registry.js';
import { api } from '../api.js';
import {
  h,
  clear,
  icon,
  btn,
  pageHead,
  tabs,
  guard,
  toast,
  input,
  empty,
  bytes,
  pickFiles,
  pickFolder,
  confirmDialog,
  modal,
} from '../ui.js';
export default {
  async mount(root) {
    let l = 'usb';
    const D = h('div', {
        class: 'col',
      }),
      W = tabs(
        [
          ['usb', 'Загрузочная флешка', 'usb'],
          ['dl', 'Скачать образ', 'download'],
          ['iso', 'ISO из папки', 'disc'],
        ],
        l,
        (r) => {
          l = r;
          j();
        }
      );
    clear(
      root,
      pageHead(
        'disc-3',
        'Образы и загрузочные флешки',
        'Загрузочная флешка из ISO (как Rufus), готовые образы Windows и Linux, ISO-образ из папки'
      ),
      W,
      D
    );
    const J = new Map(),
      z = api.on('maint.job', (r) => {
        if (r.kind !== 'usb') return;
        J.set(r.id, r);
        if (l === 'usb') n();
      }),
      P = h('div', {
        class: 'col',
      });
    function n() {
      clear(
        P,
        [...J.values()]
          .sort((left, right) => right.started - left.started)
          .slice(0, 3)
          .map((r) =>
            h(
              'div',
              {
                class: ['card col mt-job', r.done && (r.error ? 'err' : 'ok')],
              },
              h(
                'div',
                {
                  class: 'row',
                },
                r.done
                  ? icon(r.error ? 'circle-x' : 'circle-check', 18)
                  : h('span', {
                      class: 'spinner sm',
                    }),
                h(
                  'b',
                  {
                    class: 'grow',
                  },
                  r.title
                ),
                !r.done && r.percent != null
                  ? h(
                      'span',
                      {
                        class: 'mono small',
                      },
                      Math.round(r.percent) + '%'
                    )
                  : null
              ),
              !r.done
                ? h(
                    'div',
                    {
                      class: 'progress',
                    },
                    h('i', {
                      style: {
                        width: (r.percent ?? 2) + '%',
                      },
                    })
                  )
                : null,
              h(
                'div',
                {
                  class: 'small muted ellipsis',
                },
                r.error ||
                  (r.done
                    ? 'Готово — флешку можно извлекать (через «Безопасное извлечение»).'
                    : r.text || '')
              ),
              r.log?.length
                ? h(
                    'details',
                    h(
                      'summary',
                      {
                        class: 'tiny muted',
                      },
                      'Подробности'
                    ),
                    h(
                      'pre',
                      {
                        class: 'mt-log',
                      },
                      r.log.join('\n')
                    )
                  )
                : null
            )
          )
      );
    }
    const S = api.on('images.job', (r) => {
      g.set(r.id, r);
      if (l === 'dl') X(r.id);
    });
    function j() {
      l === 'usb' ? y() : l === 'dl' ? U() : Q();
    }
    const g = new Map(),
      m = new Map(),
      x = (r) => (r / 1048576).toFixed(r > 1073741824 ? 0 : 1) + ' МБ';
    function X(r) {
      const K = m.get(r);
      if (!K) return;
      const Z = g.get(r) || null,
        entry = K.entry,
        G = ['resolving', 'downloading', 'verifying'].includes(Z?.state),
        t = !Z
          ? ''
          : {
              resolving: 'Ищу последнюю версию на официальном сайте…',
              downloading:
                'Скачиваю' +
                (Z.version ? ' ' + Z.version : '') +
                ': ' +
                (Z.total ? bytes(Z.done) + ' из ' + bytes(Z.total) : bytes(Z.done)) +
                (Z.speed ? ' · ' + x(Z.speed) + '/с' : ''),
              verifying: 'Проверяю контрольную сумму SHA-256… ' + Z.progress + '%',
              done:
                'Готово' + (Z.version ? ': версия ' + Z.version : '') + ', контрольная сумма совпала',
              launched:
                'Программа Microsoft запущена — выберите в ней «Создать установочный носитель» → флешку или ISO-файл.',
              canceled: 'Загрузка остановлена — при следующем запуске продолжится с того же места.',
              error: Z.error || 'Ошибка',
            }[Z.state] || '';
      clear(
        K.el,
        G
          ? h(
              'div',
              {
                class: 'progress',
              },
              h('i', {
                style: {
                  width: (Z.state === 'resolving' ? 2 : Math.max(2, Z.progress)) + '%',
                },
              })
            )
          : null,
        t
          ? h(
              'div',
              {
                class: ['tiny', Z.state === 'error' ? 'danger' : 'muted'],
              },
              t
            )
          : null,
        h(
          'div',
          {
            class: 'row wrap',
          },
          G
            ? btn('Остановить', {
                cls: 'sm',
                icon: 'square',
                onClick: () => api.post('/images/' + entry.id + '/cancel'),
              })
            : btn(
                entry.family === 'windows'
                  ? Z?.state === 'launched'
                    ? 'Запустить снова'
                    : 'Скачать программу Microsoft'
                  : Z?.state === 'done'
                    ? 'Скачать заново'
                    : Z?.state === 'canceled'
                      ? 'Продолжить'
                      : 'Скачать ISO',
                {
                  cls: ['sm', Z?.state !== 'done' && 'primary'].filter(Boolean).join(' '),
                  icon: 'download',
                  onClick: () =>
                    guard(async () => {
                      const A = await api.post('/images/' + entry.id + '/download');
                      g.set(entry.id, A);
                      X(entry.id);
                    }),
                }
              ),
          Z?.state === 'done' && Z.file
            ? btn('Записать на флешку', {
                cls: 'sm primary',
                icon: 'flame',
                onClick: () => F(Z.file),
              })
            : null,
          Z?.state === 'done' && Z.file
            ? btn('Показать', {
                cls: 'sm',
                icon: 'folder-search',
                onClick: () => window.omni.invoke('shell:show', Z.file),
              })
            : null,
          entry.site
            ? btn(entry.family === 'windows' ? 'Страница Microsoft' : 'Сайт', {
                cls: 'sm',
                icon: 'external-link',
                onClick: () => window.omni.invoke('shell:external', entry.site),
              })
            : null
        )
      );
      window.lucide?.createIcons?.();
    }
    async function F(r) {
      f = r;
      i = null;
      l = 'usb';
      W.set('usb');
      j();
      i = await guard(() =>
        api.post('/usb/inspect', {
          image: f,
        })
      );
      if (l === 'usb') y(false);
    }
    async function U() {
      const r = await guard(() => api.get('/images'));
      if (!r || l !== 'dl') return;
      for (const Y of r.jobs) g.set(Y.id, Y);
      m.clear();
      const K = (G) => {
          const t = h('div', {
            class: 'col',
            style: {
              gap: '6px',
            },
          });
          m.set(G.id, {
            entry: G,
            el: t,
          });
          return h(
            'div',
            {
              class: 'card col',
              style: {
                gap: '6px',
              },
            },
            h(
              'div',
              {
                class: 'row',
              },
              icon(G.family === 'windows' ? 'monitor' : 'terminal', 18),
              h(
                'b',
                {
                  class: 'grow',
                },
                G.title
              )
            ),
            h(
              'div',
              {
                class: 'small muted',
              },
              G.about
            ),
            t
          );
        },
        Z = r.files || [];
      clear(
        D,
        h(
          'div',
          {
            class: 'banner',
          },
          icon('shield-check'),
          'Образы скачиваются только с официальных сайтов. Linux проверяется по контрольной сумме SHA-256, программа Microsoft — по цифровой подписи. Папка: ',
          h(
            'span',
            {
              class: 'mono',
            },
            r.folder
          )
        ),
        h(
          'h3',
          {
            style: {
              margin: '4px 0 0',
            },
          },
          'Windows'
        ),
        h(
          'div',
          {
            class: 'small muted',
          },
          'У Microsoft нет постоянных прямых ссылок на ISO, поэтому скачивается её официальная программа: она сама запишет флешку или сохранит ISO. Домашняя и Pro — в одном образе, редакция выбирается при установке (или по ключу).'
        ),
        h(
          'div',
          {
            class: 'grid c2',
          },
          r.catalog.filter((G) => G.family === 'windows').map(K)
        ),
        h(
          'h3',
          {
            style: {
              margin: '4px 0 0',
            },
          },
          'Linux'
        ),
        h(
          'div',
          {
            class: 'grid c2',
          },
          r.catalog.filter((G) => G.family === 'linux').map(K)
        ),
        Z.length
          ? h(
              'div',
              {
                class: 'card col',
              },
              h(
                'h3',
                {
                  style: {
                    margin: 0,
                  },
                },
                'Уже скачанные'
              ),
              Z.map((G) =>
                h(
                  'div',
                  {
                    class: 'mt-row',
                  },
                  icon('disc-3', 18),
                  h(
                    'div',
                    {
                      class: 'grow small ellipsis',
                      title: G.path,
                    },
                    G.name
                  ),
                  h(
                    'span',
                    {
                      class: 'tiny muted',
                    },
                    bytes(G.size)
                  ),
                  btn('Записать на флешку', {
                    cls: 'sm',
                    icon: 'flame',
                    onClick: () => F(G.path),
                  })
                )
              )
            )
          : null
      );
      for (const G of r.catalog) X(G.id);
    }
    let f = null,
      i = null,
      s = null,
      M = 'auto',
      I = null,
      u = false;
    async function q() {
      if (u) return;
      u = true;
      try {
        I = await api.get('/usb/disks').catch(() => I || []);
      } finally {
        u = false;
      }
      if (s && !I.some((r) => r.number === s.number && r.serial === s.serial)) s = null;
      if (l === 'usb') y(false);
    }
    function y(r = true) {
      if (r) q();
      const K = M === 'auto' ? (i?.windows ? 'windows' : 'dd') : M;
      clear(
        D,
        h(
          'div',
          {
            class: 'grid c2',
            style: {
              alignItems: 'start',
            },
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
              h(
                'h3',
                {
                  style: {
                    margin: 0,
                  },
                },
                '1. Образ'
              ),
              f
                ? h(
                    'div',
                    {
                      class: 'mt-row',
                    },
                    icon('disc-3', 18),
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
                          class: 'small ellipsis mono',
                          title: f,
                        },
                        f
                      ),
                      h(
                        'div',
                        {
                          class: 'tiny muted',
                        },
                        i
                          ? bytes(i.size) +
                              ' · ' +
                              (i.windows ? 'образ Windows' : 'не Windows — запишется как есть')
                          : 'проверяю…'
                      )
                    )
                  )
                : h(
                    'div',
                    {
                      class: 'small muted',
                    },
                    'ISO или IMG — Windows, Linux, утилиты.'
                  ),
              btn(f ? 'Выбрать другой' : 'Выбрать образ', {
                icon: 'folder-open',
                onClick: async () => {
                  const Z = await pickFiles({
                    title: 'Образ для флешки',
                    filters: [
                      {
                        name: 'Образы',
                        extensions: ['iso', 'img'],
                      },
                    ],
                  });
                  if (!Z?.[0]) return;
                  f = Z[0];
                  i = null;
                  y(false);
                  i = await guard(() =>
                    api.post('/usb/inspect', {
                      image: f,
                    })
                  );
                  y(false);
                },
              })
            ),
            h(
              'div',
              {
                class: 'card col',
              },
              h(
                'h3',
                {
                  style: {
                    margin: 0,
                  },
                },
                '2. Флешка'
              ),
              I == null
                ? h(
                    'div',
                    {
                      class: 'row small muted',
                    },
                    h('span', {
                      class: 'spinner sm',
                    }),
                    'Ищу флешки…'
                  )
                : I.length
                  ? I.map((Z) =>
                      h(
                        'label',
                        {
                          class: ['mt-row', s?.number === Z.number && 'sel'],
                        },
                        h('input', {
                          type: 'radio',
                          name: 'usbdisk',
                          checked: s?.number === Z.number,
                          onChange: () => {
                            s = Z;
                            y(false);
                          },
                        }),
                        icon('usb', 18),
                        h(
                          'div',
                          {
                            class: 'grow',
                          },
                          h('b', Z.model || 'USB-накопитель'),
                          h(
                            'div',
                            {
                              class: 'tiny muted',
                            },
                            '' +
                              bytes(Z.size) +
                              (Z.letters.length ? ' · ' + Z.letters.map((Y) => Y + ':').join(' ') : '')
                          )
                        )
                      )
                    )
                  : h(
                      'div',
                      {
                        class: 'small muted',
                      },
                      'Флешек не найдено. Вставьте USB-флешку — системный диск и встроенные диски здесь никогда не показываются.'
                    ),
              btn('Обновить', {
                icon: 'refresh-cw',
                cls: 'sm',
                disabled: u,
                onClick: () => y(),
              })
            ),
            h(
              'div',
              {
                class: 'card col',
              },
              h(
                'h3',
                {
                  style: {
                    margin: 0,
                  },
                },
                '3. Способ записи'
              ),
              h(
                'div',
                {
                  class: 'seg',
                },
                [
                  ['auto', 'Автоматически'],
                  ['windows', 'Установщик Windows'],
                  ['dd', 'Образ как есть (DD)'],
                ].map(([Z, Y]) =>
                  h(
                    'button',
                    {
                      class: M === Z ? 'active' : '',
                      onClick: () => {
                        M = Z;
                        y(false);
                      },
                    },
                    Y
                  )
                )
              ),
              h(
                'div',
                {
                  class: 'tiny muted',
                },
                K === 'windows'
                  ? 'FAT32 + MBR: флешка загружается и на новых (UEFI), и на старых (BIOS) компьютерах. install.wim больше 4 ГБ автоматически разбивается на части.'
                  : 'Образ пишется на флешку побайтно, как в Rufus (режим DD) — для Linux, Ventoy-образов, утилит. После этого Windows может не видеть файлы на флешке — это нормально.'
              )
            )
          ),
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
              h(
                'div',
                {
                  class: 'banner warn',
                },
                icon('alert-triangle'),
                'Всё на выбранной флешке будет удалено. Нужны права администратора (окно Windows).'
              ),
              btn('Записать', {
                icon: 'flame',
                cls: 'primary lg',
                disabled: !f || !s || !i,
                onClick: H,
              })
            ),
            P
          )
        )
      );
      n();
    }
    async function H() {
      if (!f || !s) return;
      if (i && i.size > s.size)
        return toast(
          'Образ не помещается',
          'Образ ' + bytes(i.size) + ', флешка ' + bytes(s.size),
          'error'
        );
      const r = M === 'auto' ? (i?.windows ? 'windows' : 'dd') : M,
        K = h('input', {
          class: 'input',
          placeholder: 'Напишите: УДАЛИТЬ',
        }),
        Z = await new Promise((Y) =>
          modal({
            title: 'Стереть флешку и записать образ?',
            icon: 'alert-triangle',
            body: h(
              'div',
              {
                class: 'col',
              },
              h(
                'div',
                'Флешка: ' +
                  s.model +
                  ' (' +
                  bytes(s.size) +
                  (s.letters.length ? ', ' + s.letters.map((G) => G + ':').join(' ') : '') +
                  ')'
              ),
              h(
                'div',
                {
                  class: 'small muted',
                },
                'Все файлы на ней будут удалены без возможности восстановления. Чтобы продолжить, напишите «УДАЛИТЬ».'
              ),
              K
            ),
            actions: [
              {
                label: 'Отмена',
                onClick: () => Y(false),
              },
              {
                label: 'Стереть и записать',
                primary: true,
                onClick: () => {
                  if (K.value.trim().toUpperCase() !== 'УДАЛИТЬ')
                    return (toast('Напишите «УДАЛИТЬ»', '', 'warning'), false);
                  Y(true);
                },
              },
            ],
            onClose: () => Y(false),
          })
        );
      if (!Z) return;
      await guard(() =>
        api.post('/usb/write', {
          image: f,
          disk: s.number,
          serial: s.serial,
          size: s.size,
          mode: r,
          label: 'OMNIBOOT',
        })
      );
    }
    let c = null;
    function Q() {
      const r = input({
          placeholder: 'Метка диска (латиницей, до 32 символов)',
        }),
        K = h('div', {
          class: 'col',
        });
      clear(
        D,
        h(
          'div',
          {
            class: 'card col',
            style: {
              maxWidth: '640px',
            },
          },
          h(
            'div',
            {
              class: 'small muted',
            },
            OS === 'linux' ? 'Для создания ISO с Joliet и Rock Ridge установите xorriso.' : 'Образ ISO (ISO9660 + Joliet + UDF) открывается в Windows, Linux и macOS двойным щелчком, его можно записать на диск или флешку.'
          ),
          h(
            'div',
            {
              class: 'row',
            },
            icon('folder', 18),
            h(
              'div',
              {
                class: 'grow ellipsis small mono',
              },
              c || 'Папка не выбрана'
            ),
            btn('Выбрать папку', {
              icon: 'folder-open',
              onClick: async () => {
                const Z = await pickFolder('Папка для образа');
                Z && ((c = Z), Q());
              },
            })
          ),
          r,
          btn('Создать ISO', {
            icon: 'disc-3',
            cls: 'primary',
            disabled: !c,
            onClick: async () => {
              const Z = await window.omni.invoke('dialog:save', {
                title: 'Сохранить образ',
                defaultPath: c.split(/[\\/]/).pop() + '.iso',
                filters: [
                  {
                    name: 'ISO',
                    extensions: ['iso'],
                  },
                ],
              });
              if (!Z) return;
              const Y = Math.random().toString(36).slice(2, 10),
                G = h('i', {
                  style: {
                    width: '2%',
                  },
                }),
                t = h(
                  'div',
                  {
                    class: 'small muted',
                  },
                  'Собираю…'
                );
              clear(
                K,
                t,
                h(
                  'div',
                  {
                    class: 'progress',
                  },
                  G
                )
              );
              const A = api.on('iso.progress', (V) => {
                  V.id === Y && ((t.textContent = V.stage), (G.style.width = V.percent + '%'));
                }),
                v = await guard(() =>
                  api.post('/iso/build', {
                    folder: c,
                    output: Z,
                    label: r.value,
                    id: Y,
                  })
                );
              A();
              clear(
                K,
                v
                  ? h(
                      'div',
                      {
                        class: 'mt-row',
                      },
                      icon('circle-check', 18),
                      h(
                        'div',
                        {
                          class: 'grow small',
                        },
                        'Готово: ' + bytes(v.size) + ', метка ' + v.label
                      ),
                      btn('Показать', {
                        cls: 'sm',
                        icon: 'folder-search',
                        onClick: () => window.omni.invoke('shell:show', v.output),
                      })
                    )
                  : null
              );
            },
          }),
          K
        )
      );
    }
    j();
    this.destroy = () => {
      z();
      S();
    };
  },
};
