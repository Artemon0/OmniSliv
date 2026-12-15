import { api } from '../api.js';
import {
  h,
  clear,
  icon,
  btn,
  pageHead,
  toast,
  guard,
  confirmDialog,
  relTime,
  toggle,
  input,
} from '../ui.js';
import { MODULES } from '../registry.js';
const ok = (o, l, D, W = 'нет данных') =>
  h(
    'span',
    {
      class: ['badge', o === true ? 'ok' : o === false ? 'warn' : ''],
    },
    icon(o === true ? 'check' : o === false ? 'x' : 'minus', 12),
    o === true ? l : o === false ? D : W
  );
export default {
  async mount(root, { navigate: navigate }) {
    const D = h('div', {
      class: 'col',
      style: {
        gap: '14px',
      },
    });
    clear(
      root,
      h(
        'div',
        {
          class: 'page',
        },
        pageHead(
          'smartphone',
          'Телефон',
          'OmniSliv для Android подключается по Wi-Fi для управления компьютером, обмена файлами и работы с камерой.'
        ),
        D
      )
    );
    let W = null,
      J = null,
      z = null,
      P = null,
      n = false,
      S = false,
      legacyPairing = false;
    const j = async (i) =>
        (
          await api.post('/qr', {
            text: i,
            dark: '#000000',
            light: '#ffffff',
          })
        ).svg,
      g = (i) =>
        guard(async () => {
          W = await api.post('/phonelink/config', i);
          m();
        });
    async function m() {
      W = await api.get('/phonelink').catch((error) => ({
        error: error.message,
      }));
      const i = W.addresses?.find((G) => G.primary)?.ip || W.addresses?.[0]?.ip,
        s = i ? 'http://' + i + ':' + W.apkPort + '/app.apk' : null,
        M = W.devices || [],
        I = MODULES.filter((G) => G.phone),
        u =
          !W.running && !M.length
            ? h(
                'div',
                {
                  class: 'card col',
                  style: {
                    gap: '12px',
                  },
                },
                h(
                  'h3',
                  {
                    style: {
                      margin: 0,
                    },
                  },
                  'Подключите телефон'
                ),
                h(
                  'div',
                  {
                    class: 'small muted',
                  },
                  'После подключения в меню появятся модули телефона:'
                ),
                h(
                  'div',
                  {
                    class: 'row wrap',
                    style: {
                      gap: '6px',
                    },
                  },
                  [
                    ...I.map((G) =>
                      h(
                        'span',
                        {
                          class: 'badge',
                        },
                        icon(G.icon, 12),
                        G.title
                      )
                    ),
                    h(
                      'span',
                      {
                        class: 'badge',
                      },
                      icon('clipboard-copy', 12),
                      'Буфер телефона'
                    ),
                  ]
                ),
                h(
                  'div',
                  {
                    class: 'row wrap',
                    style: {
                      gap: '8px',
                    },
                  },
                  btn('Подключить телефон', {
                    cls: 'primary',
                    icon: 'smartphone',
                    onClick: () =>
                      guard(async () => {
                        await api.post('/phonelink/enable', {
                          on: true,
                        });
                        await f();
                      }),
                  }),
                  W.modules
                    ? null
                    : btn('Только показать модули (без приложения)', {
                        cls: 'ghost',
                        icon: 'layout-grid',
                        title:
                          'Пульт, вебка и передача по QR работают и в браузере телефона — например, на iPhone',
                        onClick: () =>
                          g({
                            modules: true,
                          }),
                      })
                )
              )
            : null,
        q = h(
          'div',
          {
            class: 'card col',
            style: {
              gap: '10px',
            },
          },
          h(
            'h3',
            {
              style: {
                margin: 0,
              },
            },
            '1. Установите приложение'
          ),
          W.apk && s && W.running
            ? h(
                'div',
                {
                  class: 'row wrap',
                  style: {
                    gap: '16px',
                    alignItems: 'center',
                  },
                },
                h('div', {
                  class: 'qr-box',
                  style: {
                    width: '180px',
                    height: '180px',
                    background: '#fff',
                    borderRadius: '10px',
                    padding: '10px',
                    boxSizing: 'border-box',
                    flex: 'none',
                  },
                  innerHTML: await j(s).catch(() => ''),
                }),
                h(
                  'div',
                  {
                    class: 'col grow',
                    style: {
                      gap: '6px',
                      minWidth: '220px',
                    },
                  },
                  h(
                    'div',
                    'Отсканируйте камерой телефона — скачается OmniSliv.apk. Откройте его и разрешите установку из этого источника (Android спросит один раз).'
                  ),
                  h(
                    'div',
                    {
                      class: 'small muted mono',
                    },
                    s
                  ),
                  h(
                    'div',
                    {
                      class: 'tiny muted',
                    },
                    'Телефон должен быть в той же сети Wi-Fi. Обновления приложения приходят сами.'
                  )
                )
              )
            : h(
                'div',
                {
                  class: 'small muted',
                },
                !W.running
                  ? 'Сначала включите связь с телефоном (шаг 2).'
                  : 'Приложение для Android ещё не собрано в этой версии OmniSliv.'
              )
        ),
        y = h(
          'div',
          {
            class: 'card col',
            style: {
              gap: '10px',
            },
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
              '2. Свяжите телефон с этим ПК'
            ),
            W.running
              ? btn('Выключить связь', {
                  cls: 'sm ghost',
                  onClick: () =>
                    guard(async () => {
                      await api.post('/phonelink/enable', {
                        on: false,
                      });
                      J = null;
                      m();
                    }),
                })
              : null
          ),
          W.error
            ? h(
                'div',
                {
                  class: 'banner warn',
                },
                icon('alert-triangle'),
                W.error
              )
            : null,
          !W.running
            ? h(
                'div',
                {
                  class: 'col',
                  style: {
                    gap: '8px',
                  },
                },
                h(
                  'div',
                  {
                    class: 'small muted',
                  },
                  'Телефон будет работать с OmniSliv на этом компьютере — дома по Wi-Fi, вне дома через сервер. Доступ — только телефонам, которые вы связали QR-кодом.'
                ),
                h(
                  'div',
                  btn('Включить связь с телефоном', {
                    cls: 'primary',
                    icon: 'smartphone',
                    onClick: () =>
                      guard(async () => {
                        await api.post('/phonelink/enable', {
                          on: true,
                        });
                        m();
                      }),
                  })
                )
              )
            : J
              ? h(
                  'div',
                  {
                    class: 'row wrap',
                    style: {
                      gap: '16px',
                      alignItems: 'center',
                    },
                  },
                  h('div', {
                    class: 'qr-box',
                    style: {
                      width: '270px',
                      height: '270px',
                      background: '#fff',
                      borderRadius: '12px',
                      padding: '12px',
                      boxSizing: 'border-box',
                      flex: 'none',
                    },
                    innerHTML: await j(legacyPairing ? J.qr : J.companion || J.qr).catch(() => ''),
                  }),
                  h(
                    'div',
                    {
                      class: 'col grow',
                      style: {
                        gap: '6px',
                        minWidth: '220px',
                      },
                    },
                    h('b', legacyPairing ? 'QR-код для прежнего приложения OmniDesk' : 'OmniSliv для Android → Сканировать QR-код'),
                    h(
                      'div',
                      {
                        class: 'small muted',
                      },
                      'Телефон и ПК должны быть в одной локальной сети. Подтвердите подключение на телефоне.'
                    ),
                    h(
                      'div',
                      {
                        class: 'row',
                        style: {
                          gap: '8px',
                        },
                      },
                      h(
                        'span',
                        {
                          class: 'small',
                        },
                        'Адрес:'
                      ),
                      h(
                        'span',
                        {
                          class: 'mono',
                        },
                        (J.hosts || [])[0] || '—'
                      ),
                      h(
                        'span',
                        {
                          class: 'small',
                        },
                        'Код:'
                      ),
                      h(
                        'b',
                        {
                          class: 'mono',
                          style: {
                            fontSize: '18px',
                          },
                        },
                        J.code
                      )
                    ),
                    h(
                      'div',
                      {
                        class: 'tiny muted',
                      },
                      'Отпечаток ПК: ' + (W.fingerprint || '—') + ' · код действует 5 минут'
                    ),
                    h(
                      'div',
                      btn('Новый код', {
                        cls: 'sm',
                        icon: 'refresh-cw',
                        onClick: () => f(),
                      }),
                      J.companion
                        ? btn('Копировать приглашение Android', {
                            cls: 'sm',
                            icon: 'copy',
                            onClick: () => guard(async () => {
                              await window.omni.invoke('clipboard:write', J.companion);
                              toast('Приглашение скопировано', 'Вставьте его в OmniSliv на Android', 'success');
                            }),
                          })
                        : null,
                      J.companion
                        ? btn(legacyPairing ? 'QR для OmniSliv' : 'QR для прежнего OmniDesk', {
                            cls: 'sm',
                            onClick: () => {
                              legacyPairing = !legacyPairing;
                              m().catch(console.error);
                            },
                          })
                        : null
                    )
                  )
                )
              : h(
                  'div',
                  btn('Подключить телефон', {
                    cls: 'primary',
                    icon: 'qr-code',
                    onClick: () => f(),
                  })
                ),
          W.running && W.firewall === false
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
                  'Брандмауэр Windows может не пустить телефон.'
                ),
                btn('Разрешить', {
                  cls: 'sm',
                  onClick: () =>
                    guard(async () => {
                      await api.post('/share/firewall');
                      m();
                    }),
                })
              )
            : null
        ),
        H = h(
          'div',
          {
            class: 'card col',
            style: {
              gap: '8px',
            },
          },
          h(
            'h3',
            {
              style: {
                margin: 0,
              },
            },
            'Связанные телефоны' + (M.length ? ' (' + M.length + ')' : '')
          ),
          M.length
            ? M.map((G) =>
                h(
                  'div',
                  {
                    class: 'set-row',
                  },
                  h(
                    'div',
                    {
                      class: 'row grow',
                      style: {
                        gap: '10px',
                      },
                    },
                    icon('smartphone', 18),
                    h(
                      'div',
                      {
                        class: 'grow',
                      },
                      h('div', G.name || 'Телефон'),
                      h(
                        'div',
                        {
                          class: 'tiny muted',
                        },
                        [
                          G.model,
                          G.android ? 'Android ' + G.android : null,
                          G.appVersion ? 'приложение ' + G.appVersion : null,
                          G.lastSeen
                            ? 'был ' +
                              relTime(G.lastSeen) +
                              (G.via === 'relay' ? ' через сервер' : G.via === 'lan' ? ' дома' : '')
                            : null,
                        ]
                          .filter(Boolean)
                          .join(' · ')
                      )
                    )
                  ),
                  btn('Отвязать', {
                    cls: 'sm ghost danger',
                    onClick: () =>
                      guard(async () => {
                        if (
                          !(await confirmDialog(
                            '«' + G.name + '» перестанет работать с этим компьютером.',
                            {
                              title: 'Отвязать телефон?',
                              ok: 'Отвязать',
                              danger: true,
                            }
                          ))
                        )
                          return;
                        await api.post('/phonelink/unpair', {
                          id: G.id,
                        });
                        m();
                      }),
                  })
                )
              )
            : h(
                'div',
                {
                  class: 'small muted',
                },
                'Пока ни одного.'
              )
        ),
        c = W.relay || {},
        Q = !c.on
          ? h(
              'span',
              {
                class: 'badge',
              },
              'выключено'
            )
          : c.state === 'online'
            ? h(
                'span',
                {
                  class: 'badge ok',
                },
                icon('check', 12),
                'на связи'
              )
            : c.state === 'error'
              ? h(
                  'span',
                  {
                    class: 'badge warn',
                  },
                  icon('alert-triangle', 12),
                  c.error || 'нет связи'
                )
              : h(
                  'span',
                  {
                    class: 'badge',
                  },
                  'подключаюсь…'
                ),
        K = W.running
          ? h(
              'div',
              {
                class: 'card col',
                style: {
                  gap: '8px',
                },
              },
              h(
                'div',
                {
                  class: 'row',
                  style: {
                    gap: '10px',
                  },
                },
                icon('globe-lock', 20),
                h(
                  'h3',
                  {
                    class: 'grow',
                    style: {
                      margin: 0,
                    },
                  },
                  'Вне дома'
                ),
                Q,
                toggle(c.on !== false, (G) =>
                  g({
                    relay: G,
                  })
                )
              ),
              h(
                'div',
                {
                  class: 'small muted',
                },
                'Телефон сам выбирает путь: дома — напрямую по Wi-Fi, вне дома — через сервер OmniSliv. Сервер только пересылает зашифрованные данные: шифрование идёт от телефона прямо до этого ПК (его сертификат телефон запомнил при связке), поэтому сервер не может прочитать ни запросы, ни файлы, ни ключ телефона.'
              ),
              h(
                'div',
                {
                  class: 'tiny muted',
                },
                'Сервер: ' +
                  (c.server || '—') +
                  '. Телефон узнаёт путь через сервер, когда подключится к ПК дома хотя бы раз (приложение 0.2.1 или новее).'
              )
            )
          : null,
        Z = h(
          'div',
          {
            class: 'card col',
            style: {
              gap: '8px',
            },
          },
          h(
            'div',
            {
              class: 'row',
              style: {
                gap: '10px',
              },
            },
            icon('layout-grid', 20),
            h(
              'h3',
              {
                class: 'grow',
                style: {
                  margin: 0,
                },
              },
              'Модули телефона'
            ),
            h(
              'span',
              {
                class: 'small muted',
              },
              'в меню'
            ),
            toggle(!!W.modules, (G) =>
              g({
                modules: G,
              })
            )
          ),
          h(
            'div',
            {
              class: 'row wrap',
              style: {
                gap: '8px',
              },
            },
            I.map((G) =>
              btn(G.title, {
                cls: 'sm',
                icon: G.icon,
                onClick: () => navigate(G.id),
              })
            ),
            btn('Буфер телефона', {
              cls: 'sm',
              icon: 'clipboard-copy',
              onClick: () =>
                navigate('clipboard', {
                  tab: 'phone',
                }),
            })
          ),
          h(
            'div',
            {
              class: 'tiny muted',
            },
            'Пульт, вебка и передача по QR работают и без приложения — в браузере телефона (в том числе iPhone).'
          )
        ),
        Y = h(
          'div',
          {
            class: 'card col',
            style: {
              gap: '6px',
            },
          },
          h(
            'h3',
            {
              style: {
                margin: 0,
              },
            },
            'Что умеет приложение'
          ),
          ...[
            [
              'layout-grid',
              'Модули OmniSliv на телефоне — заметки, ИИ, мессенджер, переводчик, погода, буфер и другие, с вашими данными',
            ],
            [
              'monitor',
              'Управление ПК: громкость, музыка, запуск программ и сайтов, блокировка, сон, перезагрузка, выключение',
            ],
            ['power', 'Включение компьютера с телефона (Wake-on-LAN) — дома и вне дома'],
            ['globe-lock', 'Вне дома — через сервер OmniSliv, зашифровано от телефона до ПК'],
            [
              'disc-3',
              'Плеер: что играет на ПК — обложка, перемотка, громкость и караоке с подсветкой текста',
            ],
            [
              'clipboard-copy',
              'Общий буфер обмена: текст с телефона — на ПК, скопированное на ПК — на телефон',
            ],
            ['bell', 'Уведомления телефона (сообщения, звонки) — во всплывающих уведомлениях на ПК'],
            [
              'folder-open',
              'Файлы и галерея телефона, а для модулей — выбор файлов и папок на компьютере',
            ],
            ['webcam', 'Камера телефона — вебка для ПК'],
            ['pen-tool', 'Телефон — графический планшет или второй экран'],
          ].map(([G, A]) =>
            h(
              'div',
              {
                class: 'row small',
                style: {
                  gap: '8px',
                },
              },
              icon(G, 16),
              A
            )
          )
        );
      clear(
        D,
        u,
        u ? null : q,
        u ? null : y,
        u ? null : H,
        K,
        W.running || M.length || W.helper ? x() : null,
        Z,
        Y
      );
    }
    function x() {
      const i = h('div', {
          class: 'card col',
          style: {
            gap: '10px',
          },
        }),
        s = h(
          'div',
          {
            class: 'row',
            style: {
              gap: '10px',
            },
          },
          icon('power', 20),
          h(
            'h3',
            {
              class: 'grow',
              style: {
                margin: 0,
              },
            },
            'Включение с телефона'
          ),
          btn(n ? 'Свернуть' : 'Настроить', {
            cls: 'sm',
            icon: n ? 'chevron-up' : 'wand-sparkles',
            onClick: async () => {
              n = !n;
              if (n && !P) await X();
              else m();
            },
          })
        );
      i.append(
        s,
        h(
          'div',
          {
            class: 'small muted',
          },
          'Кнопка «Включить компьютер» в приложении на телефоне. Дома телефон сам отправляет «волшебный пакет» Wake-on-LAN. Вне дома выключенный компьютер ничего не слышит — будить его должно устройство, которое всегда включено в вашей сети: второй компьютер с OmniSliv или роутер.'
        )
      );
      if (!n) return i;
      if (!P)
        return (
          i.append(
            h(
              'div',
              {
                class: 'small muted',
              },
              'Проверяю настройки…'
            )
          ),
          i
        );
      const windows = P.windows,
        I = P.wake?.targets || [],
        u = P.wake?.helpers || [],
        wan = P.wake?.wan,
        y = (windows?.adapters || []).filter((G) => G.mac),
        H = h(
          'div',
          {
            class: 'col',
            style: {
              gap: '8px',
            },
          },
          h('b', '1. Сетевая карта этого ПК'),
          P.error
            ? h(
                'div',
                {
                  class: 'banner warn',
                },
                icon('alert-triangle'),
                P.error
              )
            : null,
          y.length
            ? y.map((G) => {
                const t = G.magic === false || G.s5 === false || !G.armed;
                return h(
                  'div',
                  {
                    class: 'set-row',
                    style: {
                      alignItems: 'flex-start',
                    },
                  },
                  h(
                    'div',
                    {
                      class: 'col grow',
                      style: {
                        gap: '4px',
                      },
                    },
                    h(
                      'div',
                      {
                        class: 'row',
                        style: {
                          gap: '8px',
                        },
                      },
                      icon(G.wifi ? 'wifi' : 'cable', 16),
                      h('b', G.name),
                      h(
                        'span',
                        {
                          class: 'tiny muted',
                        },
                        G.desc + ' · ' + G.mac.match(/../g).join(':') + (G.up ? '' : ' · не подключён')
                      )
                    ),
                    h(
                      'div',
                      {
                        class: 'row wrap',
                        style: {
                          gap: '6px',
                        },
                      },
                      ok(
                        G.magic,
                        'будит волшебный пакет',
                        'волшебный пакет выключен',
                        'волшебный пакет — не видно'
                      ),
                      ok(
                        G.s5,
                        'из выключенного состояния',
                        'только из сна',
                        'из выключенного — не видно'
                      ),
                      ok(G.armed, 'может будить ПК', 'не может будить ПК'),
                      G.pattern === true
                        ? h(
                            'span',
                            {
                              class: 'badge',
                              title: 'ПК может просыпаться от обычного трафика сети',
                            },
                            'будит и любой трафик'
                          )
                        : null
                    ),
                    G.wifi
                      ? h(
                          'div',
                          {
                            class: 'tiny muted',
                          },
                          'По Wi-Fi пробуждение из выключенного состояния почти никогда не работает — для включения с телефона подключите ПК кабелем.'
                        )
                      : null
                  ),
                  t || G.pattern === true
                    ? btn('Включить', {
                        cls: 'sm primary',
                        icon: 'shield',
                        title: 'Попросит права администратора',
                        onClick: () => F(G.name, null),
                      })
                    : null
                );
              })
            : h(
                'div',
                {
                  class: 'small muted',
                },
                'Физических сетевых адаптеров не найдено.'
              ),
          windows?.fastStartup === true
            ? h(
                'div',
                {
                  class: 'banner warn',
                },
                icon('zap'),
                h(
                  'div',
                  {
                    class: 'grow',
                  },
                  h('b', 'Включён «быстрый запуск» Windows. '),
                  'С ним «Завершение работы» — это полу-гибернация, и многие сетевые карты после неё не ждут пакета. Пробуждение из сна это не затрагивает.'
                ),
                btn('Выключить', {
                  cls: 'sm',
                  icon: 'shield',
                  onClick: () => F(null, false),
                })
              )
            : windows?.fastStartup === false
              ? h(
                  'div',
                  {
                    class: 'row small',
                    style: {
                      gap: '8px',
                    },
                  },
                  ok(true, 'быстрый запуск выключен', '')
                )
              : null,
          h(
            'details',
            {
              class: 'small',
            },
            h('summary', 'Настройка BIOS / UEFI (один раз)'),
            h(
              'div',
              {
                class: 'col muted',
                style: {
                  gap: '4px',
                  marginTop: '6px',
                },
              },
              h(
                'div',
                'При включении ПК нажмите Del или F2 и найдите в разделе питания (Power / APM / Advanced):'
              ),
              h(
                'div',
                '• «Wake on LAN», «Power On By PCI-E», «Resume by LAN», «PME Event Wake Up» — Enabled;'
              ),
              h(
                'div',
                '• «ErP», «EuP 2013», «Deep Sleep» — Disabled (иначе в выключенном ПК обесточивается сетевая карта);'
              ),
              h(
                'div',
                'Проверка: выключите ПК — огоньки сетевого разъёма должны гореть. Не горят — карта обесточена и пакет не услышит.'
              )
            )
          ),
          h(
            'div',
            {
              class: 'tiny muted',
            },
            'Из сна компьютер просыпается надёжнее, чем из выключения: если собираетесь включать его издалека, выбирайте на телефоне «Сон», а не «Выключить».'
          )
        ),
        c = h(
          'div',
          {
            class: 'col',
            style: {
              gap: '6px',
            },
          },
          h('b', '2. Дома — по Wi-Fi'),
          I.length
            ? h(
                'div',
                {
                  class: 'row small',
                  style: {
                    gap: '8px',
                  },
                },
                ok(true, 'работает', ''),
                h(
                  'span',
                  {
                    class: 'muted',
                  },
                  'Телефон в домашней сети сам отправит пакет на ' +
                    I.map((G) => G.mac.match(/../g).join(':')).join(', ') +
                    '.'
                )
              )
            : h(
                'div',
                {
                  class: 'small muted',
                },
                'Нет подключённого физического адаптера — нечем будить.'
              )
        ),
        Q = toggle(!!W.helper, (G) =>
          g({
            helper: G,
          })
        ),
        r = input({
          value: wan?.host || '',
          placeholder: P.publicIp || 'IP или имя (DDNS)',
          style: {
            flex: '1',
            minWidth: '160px',
          },
        }),
        K = input({
          value: String(wan?.port || 9),
          type: 'number',
          style: {
            width: '90px',
          },
        }),
        Z = h(
          'div',
          {
            class: 'col',
            style: {
              gap: '8px',
            },
          },
          h('b', '3. Вне дома'),
          h(
            'div',
            {
              class: 'small',
            },
            h('b', 'Помощник в домашней сети. '),
            'Второй компьютер с OmniSliv, который остаётся включённым: телефон попросит сервер, сервер — помощника, а тот отправит пакет в вашей сети. Включите на том компьютере «Телефон» → «Связь с телефоном» и «Этот ПК будит другие компьютеры», затем нажмите здесь «Найти».'
          ),
          h(
            'div',
            {
              class: 'row wrap',
              style: {
                gap: '8px',
              },
            },
            u.length
              ? u.map((G) =>
                  h(
                    'span',
                    {
                      class: 'badge ok',
                    },
                    icon('monitor', 12),
                    '' + G.name + (G.ip ? ' (' + G.ip + ')' : '')
                  )
                )
              : h(
                  'span',
                  {
                    class: 'badge',
                  },
                  'помощников нет'
                ),
            btn(S ? 'Ищу…' : 'Найти в сети', {
              cls: 'sm',
              icon: 'radar',
              disabled: S,
              onClick: U,
            })
          ),
          h(
            'div',
            {
              class: 'small',
            },
            h('b', 'Проброс порта на роутере. '),
            'Телефон отправит пакет прямо на ваш домашний адрес. Нужен «белый» IP (не CGNAT — уточните у провайдера) или DDNS-имя, а на роутере — проброс UDP-порта на широковещательный адрес сети или на IP этого ПК с привязкой IP к MAC (иначе роутер через пару минут «забывает» выключенный ПК). Многие роутеры так не умеют; у Keenetic, ASUS, MikroTik есть своё «Включить компьютер» в приложении роутера — это тоже вариант.'
          ),
          h(
            'div',
            {
              class: 'row wrap',
              style: {
                gap: '8px',
                alignItems: 'center',
              },
            },
            r,
            K,
            btn('Сохранить', {
              cls: 'sm',
              onClick: () =>
                guard(async () => {
                  await api.post('/phonelink/wol/wan', {
                    host: r.value.trim() || null,
                    port: Number(K.value) || 9,
                  });
                  toast('Сохранено', 'Телефон получит это при следующем подключении', 'success');
                  await X();
                }),
            }),
            wan
              ? btn('Убрать', {
                  cls: 'sm ghost',
                  onClick: () =>
                    guard(async () => {
                      await api.post('/phonelink/wol/wan', {
                        host: null,
                      });
                      await X();
                    }),
                })
              : null
          ),
          P.publicIp
            ? h(
                'div',
                {
                  class: 'tiny muted',
                },
                'Сервер видит ваш дом по адресу ' +
                  P.publicIp +
                  '. Если он меняется (динамический IP) — нужен DDNS.'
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
              h('div', 'Этот ПК будит другие компьютеры сети'),
              h(
                'div',
                {
                  class: 'tiny muted',
                },
                'Для второго, постоянно включённого компьютера: по просьбе телефона он отправит пакет Wake-on-LAN в вашей сети'
              )
            ),
            Q
          )
        ),
        Y = h(
          'div',
          {
            class: 'banner',
          },
          icon('info'),
          h(
            'div',
            {
              class: 'col',
              style: {
                gap: '4px',
              },
            },
            h('b', 'Честно об ограничениях'),
            h(
              'div',
              'Выключенный компьютер не подключён к интернету — без помощника в сети или проброса порта вне дома его не включить.'
            ),
            h(
              'div',
              'Wake-on-LAN работает по кабелю; после отключения питания из розетки ПК пакет не услышит, пока его не включат кнопкой.'
            ),
            h(
              'div',
              'Телефон запоминает, чем будить этот ПК, когда подключается к нему. После изменений здесь откройте приложение на телефоне, пока ПК включён.'
            )
          )
        );
      i.append(H, c, Z, Y);
      return i;
    }
    async function X() {
      P = await api.get('/phonelink/wol').catch((error) => ({
        error: error.message,
      }));
      m();
    }
    async function F(i, s) {
      await guard(async () => {
        await api.post('/phonelink/wol/fix', {
          adapter: i,
          fastStartup: s,
        });
        toast(
          'Готово',
          i ? 'Настройки сетевой карты вступят в силу после перезагрузки' : 'Быстрый запуск выключен',
          'success'
        );
        await X();
      });
    }
    async function U() {
      S = true;
      m();
      await guard(async () => {
        const i = await api.post('/phonelink/wol/scan');
        toast(
          i.helpers.length ? 'Помощников: ' + i.helpers.length : 'Помощников не нашлось',
          i.helpers.length
            ? i.helpers.map((s) => s.name).join(', ')
            : 'На втором ПК включите «Связь с телефоном» и «Этот ПК будит другие компьютеры»',
          i.helpers.length ? 'success' : 'info'
        );
      });
      S = false;
      await X();
    }
    async function f() {
      await guard(async () => {
        J = await api.post('/phonelink/pair');
        legacyPairing = false;
        await m();
        clearTimeout(z);
        z = setTimeout(
          () => {
            J = null;
            m();
          },
          5 * 60 * 1000
        );
      });
    }
    api.on('phonelink.changed', (i) => {
      W &&
        i &&
        (i.devices?.length || 0) > (W.devices?.length || 0) &&
        ((J = null), toast('Телефон связан', i.devices[0]?.name || '', 'success'));
      if (root.isConnected) m();
    });
    m();
  },
};
