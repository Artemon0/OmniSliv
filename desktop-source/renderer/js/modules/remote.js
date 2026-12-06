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
  modal,
  field,
  toggle,
  select,
  input,
  confirmDialog,
  copy,
  seg,
} from '../ui.js';
const KIND = {
    paired: ['smartphone', 'Сопряжён'],
    connected: ['plug-zap', 'Подключился'],
    disconnected: ['unplug', 'Отключился'],
    power: ['power', 'Питание'],
    button: ['square-mouse-pointer', 'Своя кнопка'],
    revoked: ['unlink', 'Отвязан'],
    blocked: ['shield-alert', 'Заблокирован адрес (неверные ключи)'],
  },
  BTN_KINDS = [
    ['keys', 'Сочетание клавиш'],
    ['open', 'Открыть программу / сайт / файл'],
    ['text', 'Напечатать текст'],
  ],
  HINT = {
    keys: 'Например: Ctrl+Shift+M, Win+V, F11, MediaPlayPause',
    open: 'Путь к программе или файлу, адрес сайта, ms-settings: и т. п.',
    text: 'Этот текст напечатается там, где стоит курсор',
  };
function ago(o) {
  if (!o) return 'ещё не заходил';
  const l = (Date.now() - o) / 1000;
  if (l < 60) return 'только что';
  if (l < 3600) return Math.round(l / 60) + ' мин назад';
  if (l < 86400) return Math.round(l / 3600) + ' ч назад';
  return new Date(o).toLocaleDateString('ru-RU', {
    day: 'numeric',
    month: 'short',
    year: 'numeric',
  });
}
const hm = (o) =>
    new Date(o).toLocaleTimeString('ru-RU', {
      hour: '2-digit',
      minute: '2-digit',
    }),
  newId = () => Math.random().toString(36).slice(2, 10);
export default {
  async mount(root) {
    let remoteData = await api.get('/remote'),
      D = null;
    const qrBoxElement = h('div', {
        class: 'qr-box big',
      }),
      J = h('div', {
        class: 'col',
      }),
      z = h('div', {
        class: 'col',
      });
    clear(
      root,
      pageHead(
        'monitor-smartphone',
        'Пульт с телефона',
        'Телефон — тачпад, клавиатура, пульт для музыки, громкости и презентаций. По QR-коду, без приложений'
      ),
      h(
        'div',
        {
          class: 'share-layout',
        },
        J,
        z
      )
    );
    const P = (i) =>
      guard(() =>
        settings.patch({
          phoneRemote: i,
        })
      );
    async function n() {
      const i = await guard(() => api.post('/remote/pair'));
      i && ((remoteData = i), F());
    }
    let S = 0;
    async function j() {
      const i = ++S,
        s = remoteData.devices.filter((c) => c.online),
        M = h(
          'div',
          {
            class: 'row',
          },
          remoteData.running
            ? h('span', {
                class: 'dot-live',
              })
            : icon('monitor-smartphone'),
          h(
            'b',
            {
              class: 'grow',
            },
            remoteData.running ? 'Пульт включён' : 'Пульт с телефона'
          ),
          toggle(remoteData.enabled, (c) =>
            P({
              enabled: c,
            })
          )
        ),
        I = remoteData.shutdownAt
          ? h(
              'div',
              {
                class: 'banner warn',
              },
              icon('power'),
              h(
                'div',
                {
                  class: 'grow',
                },
                'С телефона запущено выключение — в ' + hm(remoteData.shutdownAt)
              ),
              btn('Отменить', {
                cls: 'sm',
                icon: 'x',
                onClick: () =>
                  guard(async () => {
                    remoteData = await api.post('/remote/cancel-shutdown');
                    F();
                    toast('Выключение отменено', '', 'success');
                  }),
              })
            )
          : null;
      if (!remoteData.enabled)
        return (
          (D = null),
          clear(
            J,
            h(
              'div',
              {
                class: 'card col share-off',
              },
              M,
              h(
                'div',
                {
                  class: 'share-hero',
                },
                icon('monitor-smartphone', 42),
                h(
                  'div',
                  h('h2', 'Управляйте компьютером с дивана'),
                  h(
                    'div',
                    {
                      class: 'small muted',
                    },
                    'Мышь и клавиатура, громкость, плеер, листание слайдов, окна, сон и выключение, вид экрана. Телефон один раз сканирует QR — страницу можно добавить на главный экран. Только ваша локальная сеть, у каждого телефона свой ключ.'
                  )
                )
              ),
              btn('Включить', {
                icon: 'power',
                cls: 'primary lg',
                onClick: () =>
                  P({
                    enabled: true,
                  }),
              }),
              h(
                'div',
                {
                  class: 'tiny muted',
                },
                'Лёгкий сервер работает, пока запущен OmniSliv (в том числе свёрнутым в трей).'
              ),
              I
            )
          )
        );
      const u = remoteData.addresses.find((c) => c.ip === remoteData.ip);
      let q;
      if (!remoteData.running)
        q = remoteData.error
          ? h(
              'div',
              {
                class: 'banner warn',
              },
              icon('alert-triangle'),
              remoteData.error
            )
          : h(
              'div',
              {
                class: 'small muted',
              },
              'Запуск…'
            );
      else {
        if (remoteData.pending?.url) {
          if (D !== remoteData.pending.url) {
            D = remoteData.pending.url;
            const Q = await api
              .post('/qr', {
                text: remoteData.pending.url,
              })
              .catch(() => null);
            qrBoxElement.innerHTML = Q?.svg || '';
            if (i !== S) return;
          }
          const c = Math.max(0, Math.round((remoteData.pending.expiresAt - Date.now()) / 60000));
          q = h(
            'div',
            {
              class: 'col',
            },
            h(
              'div',
              {
                class: 'small',
              },
              h('b', 'Отсканируйте камерой телефона'),
              ' — откроется «Пульт ПК».'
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
                remoteData.pending.url
              ),
              iconBtn('copy', 'Копировать адрес', () => copy(remoteData.pending.url))
            ),
            h(
              'div',
              {
                class: 'row tiny muted',
              },
              h(
                'span',
                {
                  class: 'grow',
                },
                'Код одноразовый: действует ' + c + ' мин или до первого сканирования.'
              ),
              btn('Отменить', {
                cls: 'sm',
                onClick: () =>
                  guard(async () => {
                    remoteData = await api.del('/remote/pair');
                    F();
                  }),
              })
            )
          );
        } else
          ((D = null),
            (q = h(
              'div',
              {
                class: 'col',
              },
              btn(remoteData.devices.length ? 'Сопрячь ещё телефон' : 'Сопрячь телефон', {
                icon: 'qr-code',
                cls: 'primary lg',
                onClick: n,
              }),
              h(
                'div',
                {
                  class: 'tiny muted',
                },
                'Появится одноразовый QR-код. Телефон с этим ключом сможет управлять компьютером — отвязать его можно в списке справа.'
              )
            )));
      }
      const y = select(
          [
            ['', 'Автоматически'],
            ...remoteData.addresses.map((K) => [
              K.ip,
              K.ip + ' — ' + K.adapter + (K.virtual ? ' (виртуальный)' : ''),
            ]),
          ],
          remoteData.chosenIp || '',
          (K) =>
            P({
              ip: K,
            })
        ),
        H = input({
          value: remoteData.wantPort,
          type: 'number',
          min: 1024,
          max: 65535,
          style: {
            width: '110px',
          },
          onChange: (K) => {
            const Z = +K;
            if (Z >= 1024 && Z <= 65535)
              P({
                port: Z,
              });
          },
        });
      clear(
        J,
        h(
          'div',
          {
            class: 'card col share-on',
          },
          M,
          I,
          s.length
            ? h(
                'div',
                {
                  class: 'banner',
                },
                icon('smartphone'),
                h(
                  'div',
                  {
                    class: 'grow',
                  },
                  'Сейчас управляет: ' +
                    s.map((K) => K.name + (K.screen ? ' (смотрит экран)' : '')).join(', ')
                ),
                btn('Отключить', {
                  cls: 'sm',
                  icon: 'unplug',
                  onClick: () =>
                    guard(async () => {
                      remoteData = await api.post('/remote/disconnect');
                      F();
                    }),
                })
              )
            : null,
          q,
          remoteData.running && remoteData.error
            ? h(
                'div',
                {
                  class: 'banner warn',
                },
                icon('alert-triangle'),
                remoteData.error
              )
            : null,
          u?.virtual
            ? h(
                'div',
                {
                  class: 'banner warn',
                },
                icon('alert-triangle'),
                'Выбран виртуальный адаптер «' + u.adapter + '» — телефон, скорее всего, его не увидит.'
              )
            : null,
          remoteData.running && !remoteData.ip
            ? h(
                'div',
                {
                  class: 'banner warn',
                },
                icon('wifi-off'),
                'Компьютер не подключён к локальной сети.'
              )
            : null,
          remoteData.running && remoteData.firewall === false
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
                      remoteData = await api.post('/remote/firewall');
                      F();
                      toast('Брандмауэр', 'Доступ для OmniSliv разрешён', 'success');
                    }),
                })
              )
            : null,
          remoteData.addresses.length > 1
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
                  h('div', 'Сеть для QR-кода'),
                  h(
                    'div',
                    {
                      class: 'tiny muted',
                    },
                    'Адрес, который увидит телефон: Wi-Fi того же роутера'
                  )
                ),
                y
              )
            : null,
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
              h('div', 'Порт'),
              h(
                'div',
                {
                  class: 'tiny muted',
                },
                'Входит в адрес на телефоне. Поменяете — телефоны нужно сопрячь заново.'
              )
            ),
            H
          )
        )
      );
    }
    function g(i) {
      let name = i.name;
      modal({
        title: 'Имя устройства',
        icon: 'pencil',
        body: field(
          'Как подписывать в журнале',
          input({
            value: name,
            maxlength: 60,
            onInput: (M) => (name = M),
            autofocus: true,
          })
        ),
        actions: [
          {
            label: 'Отмена',
          },
          {
            label: 'Сохранить',
            primary: true,
            onClick: () =>
              guard(async () => {
                remoteData = await api.patch('/remote/devices/' + i.id, {
                  name: name,
                });
                F();
              }),
          },
        ],
      });
    }
    async function m(i) {
      if (
        !(await confirmDialog(
          'Отвязать «' +
            i.name +
            '»?\nПульт на телефоне перестанет работать сразу. Подключить снова — новым QR-кодом.',
          {
            title: 'Отвязать телефон',
            ok: 'Отвязать',
            danger: true,
          }
        ))
      )
        return;
      const s = await guard(() => api.del('/remote/devices/' + i.id));
      s && ((remoteData = s), F(), toast('Телефон отвязан', i.name, 'success', null, 2000));
    }
    function x(i) {
      const s = {
          id: i?.id || newId(),
          label: i?.label || '',
          icon: i?.icon || '',
          kind: i?.kind || 'keys',
          value: i?.value || '',
        },
        M = h(
          'div',
          {
            class: 'tiny muted',
          },
          HINT[s.kind]
        ),
        I = input({
          value: s.value,
          placeholder: HINT[s.kind],
          onInput: (u) => (s.value = u),
        });
      modal({
        title: i ? 'Кнопка пульта' : 'Новая кнопка пульта',
        icon: 'square-plus',
        body: h(
          'div',
          {
            class: 'col',
          },
          h(
            'div',
            {
              class: 'row',
            },
            field(
              'Значок',
              input({
                value: s.icon,
                maxlength: 4,
                placeholder: '🎬',
                style: {
                  width: '70px',
                },
                onInput: (u) => (s.icon = u),
              })
            ),
            h(
              'div',
              {
                class: 'grow',
              },
              field(
                'Подпись',
                input({
                  value: s.label,
                  maxlength: 30,
                  placeholder: 'Например: OBS — сцена 2',
                  autofocus: true,
                  onInput: (u) => (s.label = u),
                })
              )
            )
          ),
          field(
            'Что делает',
            select(BTN_KINDS, s.kind, (u) => {
              s.kind = u;
              M.textContent = HINT[u];
              I.placeholder = HINT[u];
            })
          ),
          field('Значение', I),
          M
        ),
        actions: [
          {
            label: 'Отмена',
          },
          {
            label: 'Сохранить',
            primary: true,
            onClick: () => {
              if (!s.label.trim() || !s.value.trim())
                return (toast('Кнопка', 'Заполните подпись и значение', 'error'), false);
              const u = [...remoteData.buttons],
                q = u.findIndex((y) => y.id === s.id);
              if (q >= 0) u[q] = s;
              else u.push(s);
              P({
                buttons: u,
              });
            },
          },
        ],
      });
    }
    function X() {
      const i = remoteData.devices.length
          ? remoteData.devices.map((u) =>
              h(
                'div',
                {
                  class: 'item',
                },
                h('span', {
                  class: u.online ? 'dot-live' : 'cb-dot-off',
                  title: u.online ? 'Пульт открыт на телефоне' : 'Не на связи',
                }),
                icon(/iPhone|iPad/.test(u.model) ? 'smartphone' : 'tablet-smartphone', 18),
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
                    h('b', u.name),
                    u.name !== u.model
                      ? h(
                          'span',
                          {
                            class: 'muted',
                          },
                          ' · ' + u.model
                        )
                      : null
                  ),
                  h(
                    'div',
                    {
                      class: 'tiny muted ellipsis',
                    },
                    [
                      u.online ? (u.screen ? 'на связи · смотрит экран' : 'на связи') : ago(u.lastSeen),
                      u.lastIp,
                      'сопряжён ' + new Date(u.created).toLocaleDateString('ru-RU'),
                    ]
                      .filter(Boolean)
                      .join(' · ')
                  )
                ),
                iconBtn('pencil', 'Переименовать', () => g(u), 'sm ghost'),
                iconBtn('unlink', 'Отвязать', () => m(u), 'sm ghost danger')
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
              'Пока ни одного. Включите и нажмите «Сопрячь телефон».'
            ),
        s = (u, q, y) =>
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
              h('div', q),
              h(
                'div',
                {
                  class: 'tiny muted',
                },
                y
              )
            ),
            toggle(remoteData[u], (H) =>
              P({
                [u]: H,
              })
            )
          ),
        M = remoteData.buttons.length
          ? remoteData.buttons.map((u, q) =>
              h(
                'div',
                {
                  class: 'item',
                },
                h(
                  'span',
                  {
                    style: {
                      width: '22px',
                      textAlign: 'center',
                    },
                  },
                  u.icon || '▫️'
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
                      class: 'ellipsis',
                    },
                    h('b', u.label)
                  ),
                  h(
                    'div',
                    {
                      class: 'tiny muted ellipsis',
                    },
                    (BTN_KINDS.find((y) => y[0] === u.kind)?.[1] || u.kind) + ': ' + u.value
                  )
                ),
                q > 0
                  ? iconBtn(
                      'arrow-up',
                      'Выше',
                      () => {
                        const y = [...remoteData.buttons];
                        [y[q - 1], y[q]] = [y[q], y[q - 1]];
                        P({
                          buttons: y,
                        });
                      },
                      'sm ghost'
                    )
                  : null,
                iconBtn('pencil', 'Изменить', () => x(u), 'sm ghost'),
                iconBtn(
                  'trash-2',
                  'Удалить',
                  () =>
                    P({
                      buttons: remoteData.buttons.filter((y) => y.id !== u.id),
                    }),
                  'sm ghost danger'
                )
              )
            )
          : h(
              'div',
              {
                class: 'tiny muted',
              },
              'Свои кнопки появятся на телефоне во вкладке «ПК»: сочетание клавиш (сцена OBS, микрофон в Discord), запуск программы или сайта, готовый текст.'
            ),
        I = remoteData.log.length
          ? remoteData.log.slice(0, 30).map((u) => {
              const [q, y] = KIND[u.kind] || ['circle', u.kind];
              return h(
                'div',
                {
                  class: 'share-log',
                },
                icon(q, 15),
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
                    h('b', y),
                    u.device ? ' · ' + u.device : '',
                    u.text
                      ? h(
                          'span',
                          {
                            class: 'muted',
                          },
                          ' · ' + u.text
                        )
                      : ''
                  ),
                  h(
                    'div',
                    {
                      class: 'tiny muted',
                    },
                    [hm(u.at), u.from].filter(Boolean).join(' · ')
                  )
                )
              );
            })
          : h(
              'div',
              {
                class: 'tiny muted',
              },
              'Здесь будет видно, кто и когда подключался.'
            );
      clear(
        z,
        h(
          'div',
          {
            class: 'card col',
          },
          h('h3', 'Сопряжённые телефоны'),
          h(
            'div',
            {
              class: 'list',
            },
            i
          )
        ),
        h(
          'div',
          {
            class: 'card col',
          },
          h('h3', 'Что разрешено телефону'),
          s(
            'allowInput',
            'Мышь, клавиатура и слайды',
            'Тачпад, набор текста, сочетания клавиш, листание презентаций'
          ),
          s('allowScreen', 'Просмотр экрана', 'Телефон видит экран и может нажимать прямо по нему'),
          s('allowWindows', 'Окна', 'Список открытых окон: переключить, свернуть, закрыть'),
          s('allowPower', 'Питание', 'Блокировка, выключение экрана, сон, перезагрузка и выключение'),
          h(
            'div',
            {
              class: 'tiny muted',
            },
            'Громкость и плеер доступны всегда.'
          )
        ),
        h(
          'div',
          {
            class: 'card col',
          },
          h('h3', 'Презентации и выключение'),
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
              h('div', 'Кнопки «Вперёд / Назад»'),
              h(
                'div',
                {
                  class: 'tiny muted',
                },
                'Стрелки подходят почти везде; PageDown/PageUp — для PDF и некоторых программ'
              )
            ),
            seg(
              [
                ['arrows', '→ / ←'],
                ['pages', 'PgDn / PgUp'],
                ['space', 'Пробел / ⌫'],
              ],
              remoteData.slideKeys,
              (u) =>
                P({
                  slideKeys: u,
                })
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
              h('div', 'Отсрочка выключения'),
              h(
                'div',
                {
                  class: 'tiny muted',
                },
                'Сколько секунд есть, чтобы отменить выключение или перезагрузку'
              )
            ),
            select(
              [
                [0, 'Сразу'],
                [15, '15 с'],
                [30, '30 с'],
                [60, '1 мин'],
                [120, '2 мин'],
              ],
              remoteData.shutdownDelay,
              (u) =>
                P({
                  shutdownDelay: +u,
                })
            )
          )
        ),
        h(
          'div',
          {
            class: 'card col',
          },
          h(
            'div',
            {
              class: 'row',
            },
            h(
              'h3',
              {
                class: 'grow',
                style: {
                  margin: 0,
                },
              },
              'Мои кнопки'
            ),
            btn('Добавить', {
              cls: 'sm',
              icon: 'plus',
              onClick: () => x(null),
            })
          ),
          h(
            'div',
            {
              class: 'list',
            },
            M
          )
        ),
        h(
          'div',
          {
            class: 'card col',
          },
          h('h3', 'Что умеет пульт'),
          h(
            'div',
            {
              class: 'small col',
              style: {
                gap: '6px',
              },
            },
            h(
              'div',
              '🖱 Мышь: касание — клик, два пальца — прокрутка, касание двумя — правый клик, двойное касание с удержанием — перетаскивание. Клавиатура телефона печатает прямо на ПК.'
            ),
            h(
              'div',
              '🎵 Плеер: что сейчас играет, обложка, перемотка, общая громкость и громкость каждого приложения.'
            ),
            h(
              'div',
              '📊 Слайды: огромная кнопка «Вперёд», запуск показа, чёрный экран, указка и таймер выступления.'
            ),
            h('div', '🖥 Экран: видно, что на мониторе, и можно нажимать прямо по картинке.'),
            h(
              'div',
              '⚡ ПК: окна, рабочий стол, диспетчер задач, скриншот, блокировка, сон, выключение и ваши кнопки.'
            )
          )
        ),
        h(
          'div',
          {
            class: 'card col',
          },
          h('h3', 'Журнал'),
          h(
            'div',
            {
              class: 'col',
              style: {
                gap: '4px',
              },
            },
            I
          )
        )
      );
    }
    function F() {
      j();
      X();
    }
    const U = [
        api.on('remote.state', (i) => {
          remoteData = i;
          F();
        }),
        api.on('remote.event', (i) => {
          remoteData.log = [i, ...remoteData.log];
          X();
        }),
        api.on('$connected', async () => {
          remoteData = await api.get('/remote').catch(() => remoteData);
          F();
        }),
      ],
      interval = setInterval(() => {
        if ((remoteData.pending || remoteData.shutdownAt) && root.isConnected) j();
      }, 30000);
    F();
    this.destroy = () => {
      U.forEach((i) => i());
      clearInterval(interval);
    };
  },
};
