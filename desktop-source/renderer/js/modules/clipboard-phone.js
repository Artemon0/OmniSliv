import { api, settings } from '../api.js';
import {
  h,
  clear,
  icon,
  btn,
  iconBtn,
  guard,
  toast,
  modal,
  field,
  toggle,
  select,
  input,
  confirmDialog,
  copy,
  bytes,
  num,
} from '../ui.js';
const COUNTS = [
    [10, '10'],
    [20, '20'],
    [50, '50'],
    [100, '100'],
  ],
  KIND = {
    paired: ['smartphone', 'Сопряжён'],
    text: ['type', 'Текст с телефона'],
    image: ['image', 'Картинка с телефона'],
    revoked: ['unlink', 'Отвязан'],
    blocked: ['shield-alert', 'Заблокирован адрес (неверные ключи)'],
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
  });
export async function mountPhone(o) {
  let phoneclipData = await api.get('/phoneclip'),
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
    o,
    h(
      'div',
      {
        class: 'share-layout',
      },
      J,
      z
    )
  );
  const P = (f) =>
    guard(() =>
      settings.patch({
        phoneClip: f,
      })
    );
  async function n() {
    const f = await guard(() => api.post('/phoneclip/pair'));
    f && ((phoneclipData = f), X());
  }
  let S = 0;
  async function j() {
    const f = ++S,
      i = h(
        'div',
        {
          class: 'row',
        },
        phoneclipData.running
          ? h('span', {
              class: 'dot-live',
            })
          : icon('smartphone'),
        h(
          'b',
          {
            class: 'grow',
          },
          phoneclipData.running ? 'Телефон как буфер обмена — включён' : 'Телефон как буфер обмена'
        ),
        toggle(phoneclipData.enabled, (y) =>
          P({
            enabled: y,
          })
        )
      ),
      s = select(
        [
          ['', 'Автоматически'],
          ...phoneclipData.addresses.map((y) => [
            y.ip,
            y.ip + ' — ' + y.adapter + (y.virtual ? ' (виртуальный)' : ''),
          ]),
        ],
        phoneclipData.chosenIp || '',
        (y) =>
          P({
            ip: y,
          })
      ),
      M = input({
        value: phoneclipData.wantPort,
        type: 'number',
        min: 1024,
        max: 65535,
        style: {
          width: '110px',
        },
        onChange: (y) => {
          const H = +y;
          if (H >= 1024 && H <= 65535)
            P({
              port: H,
            });
        },
      }),
      I = h(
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
            h('div', 'Показывать телефону, что я копирую'),
            h(
              'div',
              {
                class: 'tiny muted',
              },
              'Живой список последних копирований с кнопкой «Копировать». Выключите — телефон сможет только отправлять на ПК.'
            )
          ),
          toggle(phoneclipData.shareHistory, (y) =>
            P({
              shareHistory: y,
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
            'Сколько последних показывать'
          ),
          select(COUNTS, phoneclipData.historyCount, (y) =>
            P({
              historyCount: +y,
            })
          )
        ),
        phoneclipData.addresses.length > 1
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
              s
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
              'Постоянный — входит в адрес на телефоне. Поменяете — телефоны нужно сопрячь заново.'
            )
          ),
          M
        )
      );
    if (!phoneclipData.enabled)
      return (
        (D = null),
        clear(
          J,
          h(
            'div',
            {
              class: 'card col share-off',
            },
            i,
            h(
              'div',
              {
                class: 'share-hero',
              },
              icon('smartphone', 42),
              h(
                'div',
                h('h2', 'Копируйте на телефоне — вставляйте на ПК'),
                h(
                  'div',
                  {
                    class: 'small muted',
                  },
                  'И наоборот. Без приложений: телефон один раз сканирует QR, страницу можно добавить на главный экран. Работает только в вашей локальной сети, у каждого телефона свой ключ.'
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
              'Лёгкий сервер работает всё время, пока запущен OmniDesk (в том числе свёрнутым в трей).'
            ),
            I
          )
        )
      );
    const u = phoneclipData.addresses.find((y) => y.ip === phoneclipData.ip);
    let q;
    if (!phoneclipData.running)
      q = phoneclipData.error
        ? h(
            'div',
            {
              class: 'banner warn',
            },
            icon('alert-triangle'),
            phoneclipData.error
          )
        : h(
            'div',
            {
              class: 'small muted',
            },
            'Запуск…'
          );
    else {
      if (phoneclipData.pending?.url) {
        if (D !== phoneclipData.pending.url) {
          D = phoneclipData.pending.url;
          const H = await api
            .post('/qr', {
              text: phoneclipData.pending.url,
            })
            .catch(() => null);
          qrBoxElement.innerHTML = H?.svg || '';
          if (f !== S) return;
        }
        const y = Math.max(0, Math.round((phoneclipData.pending.expiresAt - Date.now()) / 60000));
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
            ' — откроется страница «Буфер ПК».'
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
              phoneclipData.pending.url
            ),
            iconBtn('copy', 'Копировать адрес', () => copy(phoneclipData.pending.url)),
            iconBtn(
              'external-link',
              'Открыть здесь (проверить страницу) — это сопряжёт браузер ПК',
              () => window.omni.invoke('shell:external', phoneclipData.pending.url)
            )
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
              'Код одноразовый: действует ' + y + ' мин или до первого сканирования.'
            ),
            btn('Отменить', {
              cls: 'sm',
              onClick: () =>
                guard(async () => {
                  phoneclipData = await api.del('/phoneclip/pair');
                  X();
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
            btn(phoneclipData.devices.length ? 'Сопрячь ещё телефон' : 'Сопрячь телефон', {
              icon: 'qr-code',
              cls: 'primary lg',
              onClick: n,
            }),
            h(
              'div',
              {
                class: 'tiny muted',
              },
              'Появится одноразовый QR-код. Каждый телефон получает свой ключ — его можно отвязать в списке справа.'
            )
          )));
    }
    clear(
      J,
      h(
        'div',
        {
          class: 'card col share-on',
        },
        i,
        q,
        phoneclipData.running && phoneclipData.error
          ? h(
              'div',
              {
                class: 'banner warn',
              },
              icon('alert-triangle'),
              phoneclipData.error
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
        phoneclipData.running && !phoneclipData.ip
          ? h(
              'div',
              {
                class: 'banner warn',
              },
              icon('wifi-off'),
              'Компьютер не подключён к локальной сети.'
            )
          : null,
        phoneclipData.running && phoneclipData.firewall === false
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
                    phoneclipData = await api.post('/phoneclip/firewall');
                    X();
                    toast('Брандмауэр', 'Доступ для OmniDesk разрешён', 'success');
                  }),
              })
            )
          : null,
        I
      )
    );
  }
  function g(f) {
    let name = f.name;
    modal({
      title: 'Имя устройства',
      icon: 'pencil',
      body: field(
        'Как подписывать в истории буфера',
        input({
          value: name,
          maxlength: 60,
          onInput: (s) => (name = s),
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
              phoneclipData = await api.patch('/phoneclip/devices/' + f.id, {
                name: name,
              });
              X();
            }),
        },
      ],
    });
  }
  async function m(f) {
    if (
      !(await confirmDialog(
        'Отвязать «' +
          f.name +
          '»?\nСтраница на телефоне перестанет работать сразу. Подключить снова — новым QR-кодом.',
        {
          title: 'Отвязать телефон',
          ok: 'Отвязать',
          danger: true,
        }
      ))
    )
      return;
    const i = await guard(() => api.del('/phoneclip/devices/' + f.id));
    i && ((phoneclipData = i), X(), toast('Телефон отвязан', f.name, 'success', null, 2000));
  }
  function x() {
    const f = phoneclipData.devices.length
        ? phoneclipData.devices.map((s) =>
            h(
              'div',
              {
                class: 'item',
              },
              h('span', {
                class: s.online ? 'dot-live' : 'cb-dot-off',
                title: s.online ? 'Страница открыта на телефоне' : 'Не на связи',
              }),
              icon(/iPhone|iPad/.test(s.model) ? 'smartphone' : 'tablet-smartphone', 18),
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
                  h('b', s.name),
                  s.name !== s.model
                    ? h(
                        'span',
                        {
                          class: 'muted',
                        },
                        ' · ' + s.model
                      )
                    : null
                ),
                h(
                  'div',
                  {
                    class: 'tiny muted ellipsis',
                  },
                  [
                    s.online ? 'на связи' : ago(s.lastSeen),
                    s.lastIp,
                    'отправил ' + num(s.sent),
                    'сопряжён ' + new Date(s.created).toLocaleDateString('ru-RU'),
                  ]
                    .filter(Boolean)
                    .join(' · ')
                )
              ),
              iconBtn('pencil', 'Переименовать', () => g(s), 'sm ghost'),
              iconBtn('unlink', 'Отвязать', () => m(s), 'sm ghost danger')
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
      i = phoneclipData.log.length
        ? phoneclipData.log.slice(0, 30).map((s) => {
            const [M, I] = KIND[s.kind] || ['circle', s.kind];
            return h(
              'div',
              {
                class: 'share-log',
              },
              icon(M, 15),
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
                  h('b', I),
                  s.device ? ' · ' + s.device : '',
                  s.kind === 'image'
                    ? h(
                        'span',
                        {
                          class: 'muted',
                        },
                        ' · ' + s.w + '×' + s.h + ' · ' + bytes(s.size)
                      )
                    : ''
                ),
                s.kind === 'text'
                  ? h(
                      'div',
                      {
                        class: 'share-text',
                      },
                      s.text
                    )
                  : null,
                h(
                  'div',
                  {
                    class: 'tiny muted',
                  },
                  [hm(s.at), s.from].filter(Boolean).join(' · ')
                )
              )
            );
          })
        : h(
            'div',
            {
              class: 'tiny muted',
            },
            'Здесь будет видно, что пришло с телефона.'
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
          f
        )
      ),
      h(
        'div',
        {
          class: 'card col',
        },
        h('h3', 'Как пользоваться'),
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
            '📤 На телефоне: вставьте в большое поле и нажмите «Отправить на ПК» — на компьютере сразу Ctrl+V. Картинки и скриншоты — кнопкой «Картинка».'
          ),
          h('div', '📥 Скопировали на ПК — через секунду это на телефоне, кнопка «Копировать».'),
          h(
            'div',
            '📌 «Добавить на главный экран» — значок откроет страницу сразу, телефон останется сопряжённым.'
          ),
          h(
            'div',
            {
              class: 'muted',
            },
            'Браузер не даёт странице без нажатия читать или менять буфер телефона, поэтому одно касание всё-таки нужно. Режим «Авто» на телефоне отправляет вставленное сразу, без кнопки.'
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
          i
        )
      )
    );
  }
  function X() {
    j();
    x();
  }
  const F = [
      api.on('phoneclip.state', (f) => {
        phoneclipData = f;
        X();
      }),
      api.on('phoneclip.event', (f) => {
        phoneclipData.log = [f, ...phoneclipData.log];
        x();
      }),
    ],
    interval = setInterval(() => {
      if (phoneclipData.pending && o.isConnected) j();
    }, 30000);
  X();
  return {
    pair: () => {
      if (phoneclipData.running && !phoneclipData.pending) n();
    },
    destroy: () => {
      F.forEach((i) => i());
      clearInterval(interval);
    },
  };
}
