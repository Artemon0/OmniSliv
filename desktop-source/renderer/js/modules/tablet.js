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
} from '../ui.js';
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
const newId = () => Math.random().toString(36).slice(2, 10),
  TIPS = {
    generic:
      'Программы с поддержкой Windows Ink получат нажим сами. Если линия без нажима — в настройках программы включите «Windows Ink» / «Pointer API».',
    photoshop:
      'Работает через Windows Ink — включено по умолчанию. Если нажима нет: в файле PSUserConfig.txt не должно быть строки «UseSystemStylus 0». Нажим управляет размером через кнопку ⊘ на панели кисти.',
    krita:
      'Настройки → Настроить Krita → Планшет → «API ввода»: Windows 8+ Pointer Input (Windows Ink). Обратный конец пера переключает ластик сам.',
    csp: 'Файл → Настройки → Планшет: «Использовать TabletPC» (Windows Ink). Затем «Настройки нажима пера» — подстройте под себя.',
    sai: 'Others → Options → Pen Tablet: «Use Windows Ink / Pointer». В SAI 2 — «Pointer API».',
    paintnet:
      'Paint.NET понимает перо Windows сам; нажим влияет на ширину кистей с включённой чувствительностью.',
    board:
      '«Доска» OmniSliv, браузеры и современные приложения Windows понимают перо с нажимом без настройки.',
  };
export default {
  async mount(root) {
    let tabletData = await api.get('/tablet'),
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
        'pen-line',
        'Графический планшет',
        'Телефон или планшет — как графический планшет: рисуйте пальцем или стилусом с нажимом в Photoshop, Krita и других программах'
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
    const P = (M) =>
      guard(() =>
        settings.patch({
          phoneTablet: M,
        })
      );
    async function n() {
      const M = await guard(() => api.post('/tablet/pair'));
      M && ((tabletData = M), f());
    }
    let S = 0;
    async function j() {
      const M = ++S,
        I = tabletData.devices.filter((Q) => Q.online),
        u = h(
          'div',
          {
            class: 'row',
          },
          tabletData.running
            ? h('span', {
                class: 'dot-live',
              })
            : icon('pen-line'),
          h(
            'b',
            {
              class: 'grow',
            },
            tabletData.running ? 'Планшет включён' : 'Графический планшет'
          ),
          toggle(tabletData.enabled, (Q) =>
            P({
              enabled: Q,
            })
          )
        );
      if (!tabletData.enabled)
        return (
          (D = null),
          clear(
            J,
            h(
              'div',
              {
                class: 'card col share-off',
              },
              u,
              h(
                'div',
                {
                  class: 'share-hero',
                },
                icon('pen-line', 42),
                h(
                  'div',
                  h('h2', 'Рисуйте на телефоне — линия появляется на ПК'),
                  h(
                    'div',
                    {
                      class: 'small muted',
                    },
                    'Стилус с нажимом и наклоном, ластик обратным концом, кнопки программы под рукой: отменить, размер кисти, рука, пипетка. На телефоне видно экран компьютера — щипком приближаете нужное место. Без приложений: один раз отсканировать QR.'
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
                'Лёгкий сервер работает, пока запущен OmniSliv (в том числе свёрнутым в трей). Только ваша локальная сеть.'
              )
            )
          )
        );
      const q = tabletData.addresses.find((Q) => Q.ip === tabletData.ip);
      let y;
      if (!tabletData.running)
        y = tabletData.error
          ? h(
              'div',
              {
                class: 'banner warn',
              },
              icon('alert-triangle'),
              tabletData.error
            )
          : h(
              'div',
              {
                class: 'small muted',
              },
              'Запуск…'
            );
      else {
        if (tabletData.pending?.url) {
          if (D !== tabletData.pending.url) {
            D = tabletData.pending.url;
            const K = await api
              .post('/qr', {
                text: tabletData.pending.url,
              })
              .catch(() => null);
            qrBoxElement.innerHTML = K?.svg || '';
            if (M !== S) return;
          }
          const Q = Math.max(0, Math.round((tabletData.pending.expiresAt - Date.now()) / 60000));
          y = h(
            'div',
            {
              class: 'col',
            },
            h(
              'div',
              {
                class: 'small',
              },
              h('b', 'Отсканируйте камерой телефона или планшета'),
              ' — откроется «Планшет ПК».'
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
                tabletData.pending.url
              ),
              iconBtn('copy', 'Копировать адрес', () => copy(tabletData.pending.url))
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
                'Код одноразовый: действует ' + Q + ' мин или до первого сканирования.'
              ),
              btn('Отменить', {
                cls: 'sm',
                onClick: () =>
                  guard(async () => {
                    tabletData = await api.del('/tablet/pair');
                    f();
                  }),
              })
            )
          );
        } else
          ((D = null),
            (y = h(
              'div',
              {
                class: 'col',
              },
              btn(tabletData.devices.length ? 'Сопрячь ещё устройство' : 'Сопрячь телефон или планшет', {
                icon: 'qr-code',
                cls: 'primary lg',
                onClick: n,
              }),
              h(
                'div',
                {
                  class: 'tiny muted',
                },
                'Появится одноразовый QR-код. Устройство с этим ключом сможет рисовать на компьютере — отвязать его можно в списке справа.'
              )
            )));
      }
      const H = select(
          [
            ['', 'Автоматически'],
            ...tabletData.addresses.map((Z) => [
              Z.ip,
              Z.ip + ' — ' + Z.adapter + (Z.virtual ? ' (виртуальный)' : ''),
            ]),
          ],
          tabletData.chosenIp || '',
          (Z) =>
            P({
              ip: Z,
            })
        ),
        c = input({
          value: tabletData.wantPort,
          type: 'number',
          min: 1024,
          max: 65535,
          style: {
            width: '110px',
          },
          onChange: (Z) => {
            const Y = +Z;
            if (Y >= 1024 && Y <= 65535)
              P({
                port: Y,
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
          u,
          I.length
            ? h(
                'div',
                {
                  class: 'banner',
                },
                icon(I.some((Z) => Z.drawing) ? 'pen-line' : 'tablet-smartphone'),
                h(
                  'div',
                  {
                    class: 'grow',
                  },
                  'Подключено: ',
                  I.map(
                    (Z) =>
                      Z.name +
                      ' (' +
                      (Z.mode === 'mouse' ? 'мышь' : 'перо') +
                      (Z.area ? ' · ' + Z.area : '') +
                      (Z.drawing ? ' · рисует' : '') +
                      ')'
                  ).join(', ')
                ),
                btn('Отключить', {
                  cls: 'sm',
                  icon: 'unplug',
                  onClick: () =>
                    guard(async () => {
                      tabletData = await api.post('/tablet/disconnect');
                      f();
                    }),
                })
              )
            : null,
          tabletData.penError
            ? h(
                'div',
                {
                  class: 'banner warn',
                },
                icon('alert-triangle'),
                tabletData.penError
              )
            : null,
          y,
          tabletData.running && tabletData.error
            ? h(
                'div',
                {
                  class: 'banner warn',
                },
                icon('alert-triangle'),
                tabletData.error
              )
            : null,
          q?.virtual
            ? h(
                'div',
                {
                  class: 'banner warn',
                },
                icon('alert-triangle'),
                'Выбран виртуальный адаптер «' + q.adapter + '» — телефон, скорее всего, его не увидит.'
              )
            : null,
          tabletData.running && !tabletData.ip
            ? h(
                'div',
                {
                  class: 'banner warn',
                },
                icon('wifi-off'),
                'Компьютер не подключён к локальной сети.'
              )
            : null,
          tabletData.running && tabletData.firewall === false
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
                      tabletData = await api.post('/tablet/firewall');
                      f();
                      toast('Брандмауэр', 'Доступ для OmniSliv разрешён', 'success');
                    }),
                })
              )
            : null,
          tabletData.addresses.length > 1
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
                H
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
                'Входит в адрес на телефоне. Поменяете — устройства нужно сопрячь заново.'
              )
            ),
            c
          )
        ),
        m()
      );
    }
    let g = null;
    function m() {
      if (g) return g.card;
      const tabTestElement = h('canvas', {
          class: 'tab-test',
        }),
        I = h(
          'div',
          {
            class: 'tiny muted mono',
          },
          'Нарисуйте здесь с телефона'
        ),
        u = tabTestElement.getContext('2d');
      let q = null;
      const y = () => {
        const K = tabTestElement.getBoundingClientRect();
        if (!K.width) return;
        const Z = devicePixelRatio || 1;
        tabTestElement.width !== Math.round(K.width * Z) &&
          ((tabTestElement.width = Math.round(K.width * Z)),
          (tabTestElement.height = Math.round(K.height * Z)),
          u.setTransform(Z, 0, 0, Z, 0, 0));
      };
      new ResizeObserver(y).observe(tabTestElement);
      const H = (K) => {
          const Z = tabTestElement.getBoundingClientRect();
          return {
            x: K.clientX - Z.left,
            y: K.clientY - Z.top,
          };
        },
        c = {
          pen: 'перо',
          mouse: 'мышь',
          touch: 'палец',
        };
      tabTestElement.addEventListener('pointerdown', (event) => {
        tabTestElement.setPointerCapture(event.pointerId);
        q = H(event);
      });
      tabTestElement.addEventListener('pointermove', (event) => {
        const Z = event.pointerType === 'pen' && event.buttons & 32;
        I.textContent =
          (c[event.pointerType] || event.pointerType) +
          ' · нажим ' +
          event.pressure.toFixed(2) +
          ' · наклон ' +
          (event.tiltX ?? 0) +
          '° / ' +
          (event.tiltY ?? 0) +
          '°' +
          (Z ? ' · ластик' : '') +
          (event.buttons & 2 ? ' · кнопка пера' : '');
        if (!q || !event.buttons) return;
        for (const Y of event.getCoalescedEvents?.() || [event]) {
          const G = H(Y);
          u.globalCompositeOperation = Z ? 'destination-out' : 'source-over';
          u.strokeStyle = getComputedStyle(tabTestElement).color;
          u.lineCap = 'round';
          u.lineWidth = Z ? 18 : 1 + (event.pointerType === 'mouse' ? 0.5 : Y.pressure) * 9;
          u.beginPath();
          u.moveTo(q.x, q.y);
          u.lineTo(G.x, G.y);
          u.stroke();
          q = G;
        }
      });
      const Q = () => {
        q = null;
      };
      tabTestElement.addEventListener('pointerup', Q);
      tabTestElement.addEventListener('pointercancel', Q);
      const r = h(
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
            'Проверка нажима'
          ),
          btn('Очистить', {
            cls: 'sm',
            icon: 'eraser',
            onClick: () => u.clearRect(0, 0, tabTestElement.width, tabTestElement.height),
          })
        ),
        h(
          'div',
          {
            class: 'tiny muted',
          },
          'Выберите на телефоне «Активное окно» или монитор с OmniSliv и порисуйте тут: толщина линии зависит от нажима. Если пишет «мышь» — на телефоне включён режим мыши или перо Windows недоступно.'
        ),
        tabTestElement,
        I
      );
      g = {
        card: r,
      };
      return r;
    }
    function x(M) {
      let name = M.name;
      modal({
        title: 'Имя устройства',
        icon: 'pencil',
        body: field(
          'Как подписывать',
          input({
            value: name,
            maxlength: 60,
            onInput: (u) => (name = u),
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
                tabletData = await api.patch('/tablet/devices/' + M.id, {
                  name: name,
                });
                f();
              }),
          },
        ],
      });
    }
    async function X(M) {
      if (
        !(await confirmDialog(
          'Отвязать «' +
            M.name +
            '»?\nПланшет на этом устройстве перестанет работать сразу. Подключить снова — новым QR-кодом.',
          {
            title: 'Отвязать устройство',
            ok: 'Отвязать',
            danger: true,
          }
        ))
      )
        return;
      const I = await guard(() => api.del('/tablet/devices/' + M.id));
      I && ((tabletData = I), f(), toast('Устройство отвязано', M.name, 'success', null, 2000));
    }
    function F(M) {
      const I = {
        id: M?.id || newId(),
        label: M?.label || '',
        icon: M?.icon || '',
        keys: M?.keys || '',
        hold: !!M?.hold,
      };
      modal({
        title: M ? 'Кнопка панели' : 'Новая кнопка панели',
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
                value: I.icon,
                maxlength: 4,
                placeholder: '🖌',
                style: {
                  width: '70px',
                },
                onInput: (u) => (I.icon = u),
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
                  value: I.label,
                  maxlength: 24,
                  placeholder: 'Например: Новый слой',
                  autofocus: true,
                  onInput: (u) => (I.label = u),
                })
              )
            )
          ),
          field(
            'Сочетание клавиш',
            input({
              value: I.keys,
              placeholder: 'Ctrl+Shift+N, Tab, F5, BracketLeft…',
              onInput: (u) => (I.keys = u),
            }),
            'Как в горячих клавишах OmniSliv: Ctrl, Alt, Shift, Win, буквы, F1–F12, Space, Tab, Esc'
          ),
          h(
            'label',
            {
              class: 'row',
            },
            toggle(I.hold, (u) => (I.hold = u)),
            h(
              'span',
              'Держать, пока включена ',
              h(
                'span',
                {
                  class: 'muted small',
                },
                '(как «Рука» на Пробеле — нажал на телефоне, держится, нажал ещё раз — отпустилось)'
              )
            )
          )
        ),
        actions: [
          {
            label: 'Отмена',
          },
          {
            label: 'Сохранить',
            primary: true,
            onClick: () => {
              if (!I.label.trim() || !I.keys.trim())
                return (toast('Кнопка', 'Заполните подпись и сочетание', 'error'), false);
              const u = [...tabletData.buttons],
                q = u.findIndex((y) => y.id === I.id);
              if (q >= 0) u[q] = I;
              else u.push(I);
              P({
                buttons: u,
              });
            },
          },
        ],
      });
    }
    function U() {
      const M = tabletData.devices.length
          ? tabletData.devices.map((H) =>
              h(
                'div',
                {
                  class: 'item',
                },
                h('span', {
                  class: H.online ? 'dot-live' : 'cb-dot-off',
                  title: H.online ? 'Страница планшета открыта' : 'Не на связи',
                }),
                icon(/iPad|Tab/.test(H.model) ? 'tablet' : 'smartphone', 18),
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
                    h('b', H.name),
                    H.name !== H.model
                      ? h(
                          'span',
                          {
                            class: 'muted',
                          },
                          ' · ' + H.model
                        )
                      : null
                  ),
                  h(
                    'div',
                    {
                      class: 'tiny muted ellipsis',
                    },
                    [
                      H.online ? (H.drawing ? 'рисует' : 'на связи') : ago(H.lastSeen),
                      H.strokes ? H.strokes.toLocaleString('ru-RU') + ' штрихов' : null,
                      H.lastIp,
                    ]
                      .filter(Boolean)
                      .join(' · ')
                  )
                ),
                iconBtn('pencil', 'Переименовать', () => x(H), 'sm ghost'),
                iconBtn('unlink', 'Отвязать', () => X(H), 'sm ghost danger')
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
              'Пока ни одного. Включите и нажмите «Сопрячь».'
            ),
        I = tabletData.presets.find((H) => H.id === tabletData.preset) || tabletData.presets[0],
        u = tabletData.buttons.length
          ? tabletData.buttons.map((H, c) =>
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
                  H.icon || '▫️'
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
                    h('b', H.label),
                    H.hold
                      ? h(
                          'span',
                          {
                            class: 'muted',
                          },
                          ' · держать'
                        )
                      : null
                  ),
                  h(
                    'div',
                    {
                      class: 'tiny muted ellipsis mono',
                    },
                    H.keys
                  )
                ),
                c > 0
                  ? iconBtn(
                      'arrow-up',
                      'Выше',
                      () => {
                        const Q = [...tabletData.buttons];
                        [Q[c - 1], Q[c]] = [Q[c], Q[c - 1]];
                        P({
                          buttons: Q,
                        });
                      },
                      'sm ghost'
                    )
                  : null,
                iconBtn('pencil', 'Изменить', () => F(H), 'sm ghost'),
                iconBtn(
                  'trash-2',
                  'Удалить',
                  () =>
                    P({
                      buttons: tabletData.buttons.filter((Q) => Q.id !== H.id),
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
              'Добавьте свои: новый слой, смена кисти, отражение холста — появятся на панели телефона после кнопок программы.'
            ),
        vdd = tabletData.vdd,
        y = h(
          'div',
          {
            class: 'card col',
          },
          h(
            'div',
            {
              class: 'row',
            },
            icon('monitor-smartphone', 18),
            h(
              'h3',
              {
                class: 'grow',
                style: {
                  margin: 0,
                },
              },
              'Телефон как второй экран'
            ),
            vdd === 'ready'
              ? h(
                  'span',
                  {
                    class: 'chip active',
                    style: {
                      cursor: 'default',
                    },
                  },
                  'готово'
                )
              : null
          ),
          h(
            'div',
            {
              class: 'small muted',
            },
            'На телефоне в меню «Где рисовать» выберите «📱 Новый экран» — Windows получит ещё один монитор, рабочий стол расширится на телефон. Сколько телефонов — столько новых экранов. Отключили телефон — монитор исчезает.'
          ),
          vdd === 'missing'
            ? h(
                'div',
                {
                  class: 'col',
                },
                h(
                  'div',
                  {
                    class: 'small',
                  },
                  'Для этого один раз нужен драйвер виртуального монитора — бесплатный Parsec Virtual Display Driver (его используют Parsec и другие программы). Скачивается с официального сайта Parsec, проверяется подпись. Перезагрузка не нужна.'
                ),
                btn('Установить драйвер', {
                  icon: 'download',
                  cls: 'primary',
                  onClick: () =>
                    guard(async () => {
                      toast(
                        'Драйвер второго экрана',
                        'Скачиваю и устанавливаю — подтвердите запрос Windows',
                        'info'
                      );
                      tabletData = await api.post('/tablet/display-driver');
                      f();
                      if (tabletData.vdd === 'ready')
                        toast('Готово', 'На телефоне выберите «📱 Новый экран»', 'success');
                    }),
                }),
                h(
                  'div',
                  {
                    class: 'tiny muted',
                  },
                  'Нужны права администратора (одно окно Windows).'
                )
              )
            : vdd === 'broken'
              ? h(
                  'div',
                  {
                    class: 'banner warn',
                  },
                  icon('alert-triangle'),
                  'Драйвер установлен, но Windows его ещё не запустила — перезагрузите компьютер.'
                )
              : vdd === 'unsupported'
                ? h(
                    'div',
                    {
                      class: 'banner warn',
                    },
                    icon('alert-triangle'),
                    'Нужна Windows 10 версии 1909 или новее.'
                  )
                : h(
                    'div',
                    {
                      class: 'tiny muted',
                    },
                    'Расположение и масштаб нового экрана меняются как у обычного монитора: «Параметры → Система → Дисплей».'
                  )
        );
      clear(
        z,
        h(
          'div',
          {
            class: 'card col',
          },
          h('h3', 'Устройства'),
          h(
            'div',
            {
              class: 'list',
            },
            M
          )
        ),
        y,
        h(
          'div',
          {
            class: 'card col',
          },
          h('h3', 'Программа'),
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
              h('div', 'В чём рисуете'),
              h(
                'div',
                {
                  class: 'tiny muted',
                },
                'От этого зависят кнопки на телефоне и как работает ластик'
              )
            ),
            select(
              tabletData.presets.map((H) => [H.id, H.name]),
              tabletData.preset,
              (H) =>
                P({
                  preset: H,
                })
            )
          ),
          h(
            'div',
            {
              class: 'tiny muted',
            },
            'Кнопки: ',
            I.actions.join(' · '),
            '. Ластик — ',
            I.eraserKeys ? 'клавишей инструмента программы.' : 'обратным концом пера (Windows Ink).'
          ),
          h(
            'div',
            {
              class: 'banner',
            },
            icon('lightbulb'),
            h(
              'div',
              {
                class: 'small',
              },
              TIPS[I.id] || TIPS.generic
            )
          ),
          tabletData.pen === false
            ? h(
                'div',
                {
                  class: 'banner warn',
                },
                icon('alert-triangle'),
                'Синтетическое перо недоступно в этой Windows (нужна Windows 10 1809 или новее) — рисование идёт мышью, без нажима.'
              )
            : null
        ),
        h(
          'div',
          {
            class: 'card col',
          },
          h('h3', 'Разрешения'),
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
              h('div', 'Показывать экран на устройстве'),
              h(
                'div',
                {
                  class: 'tiny muted',
                },
                'Видно, что под пером. Выключите, если не хотите, чтобы экран уходил на телефон'
              )
            ),
            toggle(tabletData.allowPreview, (H) =>
              P({
                allowPreview: H,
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
              onClick: () => F(null),
            })
          ),
          h(
            'div',
            {
              class: 'list',
            },
            u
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
              '✒️ Стилус (S Pen, Apple Pencil, активные стилусы Android) — с нажимом и наклоном. Обратный конец и кнопка пера работают как у планшета.'
            ),
            h(
              'div',
              '☝️ Пальцем тоже можно: нажим зависит от скорости. Если рисуете стилусом — выключите «Рисовать пальцем», и ладонь не помешает.'
            ),
            h(
              'div',
              '🔍 Два пальца — приблизить и сдвинуть: телефон рисует в выбранную часть экрана, точность растёт. ⤢ — вся область.'
            ),
            h('div', '✌️ Касание двумя пальцами — отменить, тремя — вернуть.'),
            h(
              'div',
              '🪟 «Активное окно» — область подстраивается под программу, в которой рисуете. Или выберите монитор.'
            ),
            h('div', '🖱 Режим мыши — для программ, которые не понимают перо Windows (линия без нажима).')
          )
        )
      );
    }
    function f() {
      j();
      U();
    }
    const i = [
        api.on('tablet.state', (M) => {
          tabletData = M;
          f();
        }),
        api.on('$connected', async () => {
          tabletData = await api.get('/tablet').catch(() => tabletData);
          f();
        }),
      ],
      interval = setInterval(() => {
        if (tabletData.pending && root.isConnected) j();
      }, 30000);
    f();
    this.destroy = () => {
      i.forEach((M) => M());
      clearInterval(interval);
    };
  },
};
