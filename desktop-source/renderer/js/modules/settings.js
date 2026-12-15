import { api, settings } from '../api.js';
import {
  h,
  clear,
  icon,
  btn,
  iconBtn,
  pageHead,
  toggle,
  seg,
  field,
  toast,
  kv,
  guard,
  select,
  keycaps,
  hotkeyLabel,
  hotkeyText,
  hotkeyTokens,
  modal,
  confirmDialog,
  dateTime,
  bytes,
  duration,
} from '../ui.js';
import { GROUPS, GROUP_TITLES } from '../streamer.js';
import { recordHotkey } from '../hotkey-recorder.js';
import { MODULES, OS } from '../registry.js';
const HOTKEYS = [
    ['palette', 'Палитра команд', 'command'],
    ['colorPicker', 'Пипетка', 'pipette'],
    ['ruler', 'Линейка', 'ruler'],
    ['marker', 'Маркер на экране', 'highlighter'],
    ['awake', 'Переключить «Не спать»', 'coffee'],
    ['showMain', 'Показать OmniSliv', 'app-window'],
    ['gbToggle', 'Game Booster: подключить / отключить', 'rocket'],
    ['newNote', 'Новая заметка', 'notebook-pen'],
    ['voiceNote', 'Голосовая заметка: начать / закончить запись', 'mic'],
    ['clipboard', 'Открыть буфер обмена', 'clipboard-list'],
    ['crosshair', 'Прицел: показать / убрать', 'crosshair'],
    ['crosshairNext', 'Прицел: следующий из моих', 'crosshair'],
    ['streamer', 'Режим стримера: включить / выключить', 'eye-off'],
    ['ocrTranslate', 'Перевод с экрана: выделить область', 'scan-text'],
    ['ocrLive', 'Живой перевод области экрана', 'scan-eye'],
    ['quickMixer', 'Быстрый микшер (Аудио-студия)', 'sliders-vertical'],
  ],
  LOCAL_HOTKEYS = [
    ['quick', 'Быстрые команды', 'search'],
    ['sidebar', 'Свернуть меню', 'panel-left'],
  ],
  ACCENTS = ['#7c5cff', '#3b82f6', '#06b6d4', '#22c55e', '#f59e0b', '#ef4444', '#ec4899', '#a855f7'];
export default {
  show(params) {
    if (params?.section)
      setTimeout(
        () =>
          document.getElementById('set-' + params.section)?.scrollIntoView({
            behavior: 'smooth',
            block: 'start',
          }),
        150
      );
  },
  async mount(root) {
    const l = settings.get(),
      D = await window.omni.invoke('app:info'),
      W = await api.get('/health').catch(() => ({})),
      J = h('div', {
        class: 'col',
      }),
      z = (g, m) =>
        guard(async () => {
          const x = await settings.patch(g);
          if (x.failedHotkeys?.length)
            toast(
              'Не удалось назначить',
              'Сочетания заняты другой программой: ' + x.failedHotkeys.join(', '),
              'warning'
            );
          else {
            if (m) toast(m, '', 'success', null, 1500);
          }
        });
    async function P() {
      const g = settings.get(),
        m = g.hotkeys || {},
        x = g.localHotkeys || {},
        X = await api.get('/hotkeys').catch(() => ({
          active: false,
          conflicts: [],
        })),
        F = new Set(X.conflicts.flat()),
        U = (M) =>
          Object.fromEntries([
            ...HOTKEYS.filter(([I]) => I !== M && m[I]).map(([I, u]) => [m[I], u]),
            ...LOCAL_HOTKEYS.filter(([I]) => I !== M && x[I]).map(([I, u]) => [x[I], u]),
          ]),
        f = (M, I, u, q, y) =>
          h(
            'div',
            {
              class: ['hk-row', F.has(I) && 'conflict'],
            },
            icon(q, 16),
            h(
              'span',
              {
                class: 'grow',
              },
              u
            ),
            h(
              'button',
              {
                class: 'hk-btn',
                type: 'button',
                title: 'Нажмите, чтобы задать сочетание',
                onClick: () => i(M, I, u, y),
              },
              keycaps(y)
            ),
            y
              ? iconBtn('x', 'Удалить сочетание', () =>
                  z(
                    {
                      [M]: {
                        [I]: '',
                      },
                    },
                    'Сочетание удалено'
                  ).then(P)
                )
              : h('span', {
                  class: 'hk-gap',
                })
          );
      async function i(M, I, u, q) {
        const y = await recordHotkey({
          title: 'Сочетание: ' + u,
          current: q,
          used: U(I),
        });
        if (y === null) return;
        const H = {
          [M]: {
            [I]: y,
          },
        };
        if (y) {
          for (const [c] of HOTKEYS)
            if (c !== I && m[c] && hotkeyText(hotkeyTokens(m[c])) === y) (H.hotkeys ||= {})[c] = '';
          for (const [Q] of LOCAL_HOTKEYS)
            if (Q !== I && x[Q] && hotkeyText(hotkeyTokens(x[Q])) === y) (H.localHotkeys ||= {})[Q] = '';
        }
        await z(H, y ? u + ': ' + hotkeyLabel(y) : 'Сочетание удалено');
        P();
      }
      clear(
        J,
        h(
          'div',
          {
            class: ['banner', !X.active && 'warn'],
          },
          icon(X.active ? 'keyboard' : 'alert-triangle'),
          h(
            'div',
            X.active
              ? 'Глобальные сочетания ловит перехват клавиатуры OmniDesk: левый и правый Ctrl / Alt / Shift / Win различаются, а сочетания, занятые другими программами, всё равно работают.'
              : 'Перехват клавиатуры не запустился — сочетания регистрируются в Windows обычным способом: без различия левых и правых клавиш, и занятые другими программами не сработают.'
          )
        ),
        h(
          'div',
          {
            class: 'hk-group',
          },
          'Во всех программах'
        ),
        HOTKEYS.map(([M, I, u]) => f('hotkeys', M, I, u, m[M] || '')),
        h(
          'div',
          {
            class: 'hk-group',
          },
          'В окне OmniSliv'
        ),
        LOCAL_HOTKEYS.map(([M, I, u]) => f('localHotkeys', M, I, u, x[M] || '')),
        X.conflicts.length
          ? h(
              'div',
              {
                class: 'small',
                style: {
                  color: 'var(--danger)',
                },
              },
              'Одно сочетание назначено на несколько действий — сработает первое.'
            )
          : null,
        h(
          'div',
          {
            class: 'tiny muted',
          },
          'Нажмите на сочетание, чтобы задать новое.'
        )
      );
    }
    const linux = OS === 'linux',
      n = linux ? [] : await api.get('/shell/monitors').catch(() => []),
      S = linux ? select([['desktop', 'Рабочий стол'], ['menu', 'Меню приложений']], 'desktop') : select(
        [
          ...n.map((g) => [
            g.number,
            'Монитор ' + g.number + ' — ' + g.width + '×' + g.height + (g.primary ? ', основной' : ''),
          ]),
          ['none', 'Без выбора места'],
        ],
        n[0]?.number ?? 'none'
      ),
      j = (g, m, x) =>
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
            h('div', g),
            x
              ? h(
                  'div',
                  {
                    class: 'tiny muted',
                  },
                  x
                )
              : null
          ),
          m
        );
    clear(
      root,
      pageHead('settings', 'Настройки', null, [
        btn('Все сочетания', {
          icon: 'keyboard',
          cls: 'sm primary',
          title: 'Все горячие клавиши OmniSliv: что на что назначено, изменить, отключить',
          onClick: () =>
            document.getElementById('set-allkeys')?.scrollIntoView({
              behavior: 'smooth',
              block: 'start',
            }),
        }),
        btn('Окна модулей', {
          icon: 'app-window',
          cls: 'sm',
          title: 'Какие модули открываются в отдельном окне',
          onClick: () =>
            document.getElementById('set-windows')?.scrollIntoView({
              behavior: 'smooth',
              block: 'start',
            }),
        }),
        btn('Клавиши Fn', {
          icon: 'keyboard',
          cls: 'sm',
          title: 'Переназначение Fn и мультимедийных клавиш',
          onClick: () =>
            document.getElementById('set-remaps')?.scrollIntoView({
              behavior: 'smooth',
              block: 'start',
            }),
        }),
        btn('Сброс настроек', {
          icon: 'rotate-ccw',
          cls: 'sm',
          onClick: () =>
            document.getElementById('set-reset')?.scrollIntoView({
              behavior: 'smooth',
              block: 'start',
            }),
        }),
      ]),
      h(
        'div',
        {
          class: 'grid c2',
        },
        h(
          'div',
          {
            class: 'card col',
          },
          h('h3', 'Оформление'),
          j(
            'Тема',
            seg(
              [
                ['dark', 'Тёмная'],
                ['light', 'Светлая'],
                ['system', 'Как в Windows'],
              ],
              l.theme || 'dark',
              (g) =>
                z({
                  theme: g,
                })
            )
          ),
          j(
            'Акцентный цвет',
            h(
              'div',
              {
                class: 'row',
              },
              ACCENTS.map((g) =>
                h('span', {
                  class: 'swatch',
                  style: {
                    background: g,
                  },
                  onClick: () =>
                    z({
                      accent: g,
                    }),
                })
              ),
              h('input', {
                type: 'color',
                value: l.accent || '#7c5cff',
                onChange: (g) =>
                  z({
                    accent: g.target.value,
                  }),
              })
            )
          ),
          j(
            'Масштаб по умолчанию',
            select(
              [0.7, 0.75, 0.8, 0.9, 1, 1.1, 1.2, 1.3, 1.4, 1.5].map((g) => [
                String(g),
                Math.round(g * 100) + '%' + (g === 1 ? ' (обычный)' : ''),
              ]),
              String(Math.max(0.7, Math.min(1.5, Number(l.look?.scale) || 1))),
              (g) =>
                z({
                  look: {
                    scale: Number(g),
                  },
                })
            ),
            'Ctrl + «+» — крупнее, Ctrl + «−» — мельче (с Shift или без, и на цифровом блоке), Ctrl + 0 — вернуть этот масштаб'
          )
        ),
        h(
          'div',
          {
            class: 'card col',
          },
          h('h3', 'Поведение'),
          j(
            'Сворачивать в трей при закрытии',
            toggle(l.closeToTray !== false, (g) =>
              z({
                closeToTray: g,
              })
            ),
            'Таймеры, будильники и напоминания продолжают работать'
          ),
          j(
            'Запускать вместе с Windows',
            toggle(!!l.autostart, (g) =>
              z({
                autostart: g,
              })
            ),
            D.packaged ? null : 'Работает в установленной версии приложения'
          ),
          j(
            'Запускать свёрнутым',
            toggle(!!l.startMinimized, (g) =>
              z({
                startMinimized: g,
              })
            )
          ),
          j(
            'Системные уведомления',
            toggle(l.notifications !== false, (g) =>
              z({
                notifications: g,
              })
            )
          ),
          j(
            'Автокопирование кодов из временной почты',
            toggle(l.mail?.autoCopyCode !== false, (g) =>
              z({
                mail: {
                  autoCopyCode: g,
                },
              })
            )
          ),
          j(
            linux ? 'Ярлык OmniSliv' : 'Ярлык на рабочем столе',
            h(
              'div',
              {
                class: 'row',
              },
              S,
              btn('Создать', {
                icon: 'monitor',
                cls: 'sm',
                onClick: () =>
                  guard(async () => {
                    const g = await window.omni.invoke(
                      'app:desktopShortcut',
                      linux ? S.value : S.value === 'none' ? null : Number(S.value)
                    );
                    toast(
                      'Ярлык создан',
                      g.placed ? 'Значок стоит в центре монитора ' + S.value : g.note || g.path,
                      linux || g.placed || S.value === 'none' ? 'success' : 'warning'
                    );
                  }),
              })
            ),
            linux ? 'После перемещения AppImage создайте ярлык заново. Оболочка может попросить разрешить запуск.'
              : 'Значок OmniSliv ставится в центр выбранного монитора'
          )
        ),
        streamerCard(z, j),
        h(
          'div',
          {
            class: 'card col',
            id: 'set-hotkeys',
          },
          h('h3', 'Горячие клавиши'),
          J
        ),
        allKeysCard(),
        remapCard(),
        versionCard(D),
        regionCard(),
        windowsCard(l, z),
        resetCard(),
        backupCard(),
        cloudCard(),
        usageCard(),
        telemetryCard(),
        h(
          'div',
          {
            class: 'card col',
          },
          h('h3', 'О программе'),
          kv(
            'Версия',
            D.version,
            'Chromium',
            D.chrome,
            'Node.js',
            D.node,
            'C# бэкенд',
            '.NET ' + (W.dotnet || '?') + ' (PID ' + (W.pid || '?') + ')',
            'Данные',
            D.userData
          ),
          h(
            'div',
            {
              class: 'row wrap mt-s',
            },
            btn('Папка данных OmniSliv', {
              icon: 'folder-open',
              cls: 'sm',
              onClick: () => window.omni.invoke('shell:open', D.userData),
            }),
            btn('Открыть журнал бэкенда', {
              icon: 'scroll-text',
              cls: 'sm',
              onClick: () => window.omni.invoke('shell:open', D.userData + '\\logs\\backend.log'),
            })
          ),
          h(
            'div',
            {
              class: 'banner mt-s',
            },
            icon('shield-check'),
            'API ключи и токены облаков шифруются Windows DPAPI и хранятся только на этом компьютере. Бэкенд принимает запросы только с 127.0.0.1 и по одноразовому токену.'
          )
        )
      )
    );
    P();
  },
};
const KEY_WINDOW = new Set(['calculator', 'clipboard', 'explorer', 'notes', 'player']);
function windowsCard(o, l) {
  const D = h('div', {
      class: 'col',
      style: {
        gap: '2px',
        maxHeight: '360px',
        overflow: 'auto',
      },
    }),
    W = h('input', {
      class: 'input',
      placeholder: 'Найти модуль',
      style: {
        width: '100%',
      },
    }),
    J = () => settings.get().windows || {},
    z = () => {
      const n = W.value.trim().toLowerCase(),
        S = MODULES.filter(
          (j) => !j.window && j.id !== 'settings' && (!n || j.title.toLowerCase().includes(n))
        );
      clear(
        D,
        S.map((j) =>
          h(
            'div',
            {
              class: 'set-row',
              style: {
                padding: '4px 0',
              },
            },
            h(
              'div',
              {
                class: 'row grow',
                style: {
                  gap: '8px',
                },
              },
              icon(j.icon, 15),
              h(
                'div',
                {
                  class: 'grow',
                },
                h('div', j.title),
                h(
                  'div',
                  {
                    class: 'tiny muted',
                  },
                  KEY_WINDOW.has(j.id)
                    ? 'По умолчанию: из меню — главное окно, клавишей — отдельное'
                    : 'По умолчанию: главное окно'
                )
              )
            ),
            select(
              [
                ['', 'По умолчанию'],
                ['main', 'Главное окно'],
                ['window', 'Отдельное окно'],
              ],
              J()[j.id] || '',
              (g) =>
                l({
                  windows: {
                    [j.id]: g || null,
                  },
                })
            )
          )
        )
      );
    };
  W.addEventListener('input', z);
  z();
  const P = btn('Сбросить по умолчанию', {
    icon: 'rotate-ccw',
    cls: 'sm',
    onClick: async () => {
      const n = J(),
        S = Object.fromEntries(Object.keys(n).map((j) => [j, null]));
      if (!Object.keys(S).length) return toast('Уже по умолчанию', '', 'info', null, 1500);
      await l({
        windows: S,
      });
      z();
      toast('Окна модулей — по умолчанию', '', 'success', null, 1800);
    },
  });
  return h(
    'div',
    {
      class: 'card col',
      id: 'set-windows',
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
        },
        'Окна модулей'
      ),
      P
    ),
    h(
      'div',
      {
        class: 'tiny muted',
      },
      'Где открывать модуль из меню, Ctrl+K и уведомлений. «Отдельное окно» — у модуля своё окно, которое можно закрепить поверх остальных.'
    ),
    W,
    D
  );
}
function regionCard() {
  const o = h(
      'div',
      {
        class: 'col',
        style: {
          gap: '6px',
        },
      },
      h(
        'div',
        {
          class: 'row small muted',
        },
        h('span', {
          class: 'spinner sm',
        }),
        'Определяю…'
      )
    ),
    l = {
      provider: 'по провайдеру',
      internet: 'по интернет-адресу',
      windows: 'по региону Windows',
      manual: 'выбрана вручную',
    },
    D = (W) => {
      const current = W.current;
      clear(
        o,
        h(
          'div',
          {
            class: 'row wrap',
            style: {
              gap: '14px',
            },
          },
          h(
            'div',
            h(
              'div',
              {
                class: 'tiny muted',
              },
              'Страна'
            ),
            h('b', current.countryName + ' (' + current.country + ')'),
            h(
              'span',
              {
                class: 'muted',
              },
              ' · ' + (l[current.source] || current.source)
            )
          ),
          h(
            'div',
            h(
              'div',
              {
                class: 'tiny muted',
              },
              'Валюта'
            ),
            h('b', current.currency)
          ),
          current.isp
            ? h(
                'div',
                h(
                  'div',
                  {
                    class: 'tiny muted',
                  },
                  'Провайдер'
                ),
                h('b', current.isp)
              )
            : null
        ),
        current.vpn
          ? h(
              'div',
              {
                class: 'banner',
              },
              icon('shield'),
              'Замечен VPN: через него сайты видят страну ' +
                (current.vpnCountry || '?') +
                '. OmniSliv берёт страну вашего провайдера.'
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
            h('div', 'Страна для магазинов и цен'),
            h(
              'div',
              {
                class: 'tiny muted',
              },
              'Автоматически — по вашему провайдеру, без учёта VPN'
            )
          ),
          select(
            [
              [
                '',
                'Автоматически' +
                  (current.detected && current.source === 'manual' ? ' (' + current.detected + ')' : ''),
              ],
              ...W.countries.map((z) => [z.code, z.name + ' (' + z.code + ')']),
            ],
            current.source === 'manual' ? current.country : '',
            (z) =>
              guard(async () => {
                D(
                  await api.post('/region', {
                    country: z,
                  })
                );
                toast(
                  'Страна',
                  'Магазины и цены переключатся при следующем открытии разделов',
                  'success'
                );
              })
          )
        ),
        h(
          'div',
          {
            class: 'row',
          },
          h(
            'div',
            {
              class: 'grow tiny muted',
            },
            'От страны зависят магазины и валюта в «Конструкторе ПК», раздачи и цены Epic и Steam.'
          ),
          btn('Определить заново', {
            cls: 'sm',
            icon: 'refresh-cw',
            onClick: () =>
              guard(async () => {
                clear(
                  o,
                  h(
                    'div',
                    {
                      class: 'row small muted',
                    },
                    h('span', {
                      class: 'spinner sm',
                    }),
                    'Определяю…'
                  )
                );
                D(await api.post('/region/detect'));
              }),
          })
        )
      );
      window.lucide?.createIcons?.();
    };
  api
    .get('/region')
    .then(D)
    .catch((error) =>
      clear(
        o,
        h(
          'div',
          {
            class: 'tiny muted',
          },
          error.message
        )
      )
    );
  return h(
    'div',
    {
      class: 'card col',
      id: 'set-region',
    },
    h('h3', 'Страна и регион'),
    o
  );
}
function resetCard() {
  return h(
    'div',
    {
      class: 'card col',
      id: 'set-reset',
    },
    h('h3', 'Сброс настроек'),
    h(
      'div',
      {
        class: 'small muted',
      },
      'Вернуть все настройки OmniSliv по умолчанию: оформление, горячие клавиши, виджеты, окна модулей и параметры модулей. Заметки, переписка, лицензия, файлы и бекапы не затрагиваются. Прежние настройки сохраняются копией в папке данных (settings-backups).'
    ),
    h(
      'div',
      {
        class: 'row',
      },
      h('div', {
        class: 'grow',
      }),
      btn('Сбросить все настройки', {
        icon: 'rotate-ccw',
        cls: 'sm danger',
        onClick: async () => {
          if (
            !(await confirmDialog(
              'Все настройки OmniSliv вернутся по умолчанию. Копия текущих останется в папке данных (settings-backups).',
              {
                title: 'Сбросить настройки?',
                ok: 'Сбросить',
                danger: true,
              }
            ))
          )
            return;
          const o = await guard(() => api.post('/settings/reset'));
          o && (await window.omni.invoke('settings:changed', o), location.reload());
        },
      })
    )
  );
}
function backupCard() {
  const o = (W, J, z) =>
      new Promise((P) => {
        const n = h('input', {
            type: 'password',
            class: 'input',
            placeholder: 'Пароль бекапа',
          }),
          S = z
            ? h('input', {
                type: 'password',
                class: 'input',
                placeholder: 'Повторите пароль',
              })
            : null,
          j = h('div', {
            class: 'tiny',
            style: {
              color: 'var(--danger, #f66)',
              minHeight: '14px',
            },
          });
        modal({
          title: W,
          icon: 'shield',
          body: h(
            'div',
            {
              class: 'col',
              style: {
                gap: '8px',
                minWidth: '320px',
              },
            },
            h(
              'div',
              {
                class: 'muted small',
              },
              z
                ? 'Этим паролем файл бекапа шифруется. Без него восстановить данные нельзя — запишите его отдельно.'
                : 'Введите пароль, которым был зашифрован этот бекап.'
            ),
            n,
            S,
            j
          ),
          actions: [
            {
              label: 'Отмена',
              onClick: () => P(null),
            },
            {
              label: J,
              primary: true,
              default: true,
              onClick: () => {
                const value = n.value;
                if (!value || value.length < 4) return ((j.textContent = 'Минимум 4 символа'), false);
                if (z && value !== S.value) return ((j.textContent = 'Пароли не совпадают'), false);
                P(value);
              },
            },
          ],
          onClose: () => P(undefined),
        });
        setTimeout(() => n.focus(), 50);
      }),
    l = () =>
      guard(async () => {
        const W = await o('Создать бекап', 'Сохранить', true);
        if (!W) return;
        const J = await window.omni.invoke('backup:create', W);
        if (!J || J.canceled) return;
        toast('Бекап создан', J.path, 'success');
      }),
    D = () =>
      guard(async () => {
        const W = await window.omni.invoke('backup:pick');
        if (!W) return;
        const J = await o('Восстановить из бекапа', 'Далее', false);
        if (!J) return;
        const z = await window.omni.invoke('backup:peek', J, W),
          P = z.created
            ? new Date(z.created * 1000).toLocaleString('ru-RU', {
                dateStyle: 'long',
                timeStyle: 'short',
              })
            : '—',
          n = await confirmDialog(
            'Бекап от ' +
              P +
              ' · ' +
              (z.device || '?') +
              ' · OmniSliv ' +
              (z.appVersion || '?') +
              '.\nТекущие настройки, данные' +
              (z.hasKey ? ', ключ лицензии' : '') +
              ' и токены будут заменены данными из бекапа, приложение перезапустится. Продолжить?',
            {
              title: 'Восстановление из бекапа',
              ok: 'Восстановить',
              danger: true,
            }
          );
        if (!n) return;
        const S = await window.omni.invoke('backup:restore', J, W);
        let j = 'Данные восстановлены.';
        if (S?.license?.needsActivation) j += ' Ключ нужно активировать заново на этом компьютере.';
        toast('Готово', j + ' Перезапуск…', 'success');
        setTimeout(() => window.omni.invoke('app:relaunch'), 1600);
      });
  return h(
    'div',
    {
      class: 'card col',
    },
    h('h3', 'Бекап и восстановление'),
    h(
      'div',
      {
        class: 'muted small',
      },
      'Один зашифрованный файл .omnibackup со всеми настройками, данными модулей, ключом лицензии и токенами облаков. Пригодится при переустановке Windows или переносе на другой компьютер.'
    ),
    h(
      'div',
      {
        class: 'row wrap mt-s',
      },
      btn('Создать бекап', {
        icon: 'shield-check',
        cls: 'sm primary',
        onClick: l,
      }),
      btn('Восстановить из бекапа', {
        icon: 'rotate-ccw',
        cls: 'sm',
        onClick: D,
      })
    ),
    h(
      'div',
      {
        class: 'banner mt-s',
      },
      icon('info'),
      'Файл защищён паролем (AES-256). Без пароля данные не восстановить — храните пароль отдельно от файла.'
    )
  );
}
function allKeysCard() {
  const o = h('div', {
      class: 'card col',
      id: 'set-allkeys',
      style: {
        gridColumn: 'span 2',
        gap: '10px',
      },
    }),
    l = h('div', {
      class: 'col',
      style: {
        gap: '4px',
      },
    }),
    D = h('input', {
      class: 'input',
      placeholder: 'Найти: действие или клавиша (например «Print» или «Ctrl+Alt»)',
      style: {
        flex: 1,
        minWidth: '220px',
      },
    });
  let W = null,
    J = null;
  const z = async (g) => {
      W = await api.get('/hotkeys/all' + (g ? '?find=' + encodeURIComponent(g) : '')).catch((error) => ({
        error: error.message,
        items: [],
      }));
      J = W.find || null;
      j();
    },
    P = async (g, m) => {
      await guard(async () => {
        await api.post('/hotkeys/binding', {
          id: g.id,
          keys: m,
        });
        if (g.group === 'global' || g.group === 'local') await settings.load();
        toast(
          m ? '«' + g.title + '»: ' + hotkeyLabel(m) : '«' + g.title + '» отключено',
          '',
          'success',
          null,
          1800
        );
      });
      z();
    },
    n = async (g) => {
      const m = Object.fromEntries(W.items.filter((X) => X.id !== g.id).map((X) => [X.keys, X.title])),
        x = await recordHotkey({
          title: 'Сочетание: ' + g.title,
          current: g.keys,
          used: m,
        });
      if (x === null || x === g.keys) return;
      P(g, x);
    },
    S = async () => {
      const g = await recordHotkey({
        title: 'Нажмите сочетание — покажу, на что оно назначено',
        current: '',
        used: {},
      });
      if (!g) return;
      D.value = '';
      await z(g);
      if (!W.items.some((m) => m.norm === J))
        toast(
          hotkeyLabel(g) + ' — ни на что не назначено в OmniSliv',
          'Значит, клавиша работает как обычно (Windows или другая программа)',
          'info',
          null,
          5000
        );
    };
  D.addEventListener('input', () => {
    J = null;
    j();
  });
  function j() {
    if (W?.error)
      return clear(
        l,
        h(
          'div',
          {
            class: 'small',
            style: {
              color: 'var(--danger)',
            },
          },
          W.error
        )
      );
    const m = D.value.trim().toLowerCase(),
      x = (W?.items || []).filter((U) =>
        J
          ? U.norm === J
          : !m ||
            (U.title + ' ' + U.keys + ' ' + hotkeyLabel(U.keys) + ' ' + U.groupTitle)
              .toLowerCase()
              .includes(m)
      ),
      X = [];
    for (const U of x) {
      let f = X.find((i) => i.title === U.groupTitle);
      if (!f)
        X.push(
          (f = {
            title: U.groupTitle,
            items: [],
          })
        );
      f.items.push(U);
    }
    const length = (W?.items || []).filter((i) => i.conflict).length;
    clear(
      l,
      J
        ? h(
            'div',
            {
              class: 'banner',
            },
            icon('search'),
            h(
              'div',
              {
                class: 'grow',
              },
              x.length
                ? 'Это сочетание назначено: ' + x.length
                : 'Это сочетание ни на что не назначено в OmniSliv'
            ),
            btn('Показать все', {
              cls: 'sm',
              onClick: () => {
                J = null;
                j();
              },
            })
          )
        : null,
      length
        ? h(
            'div',
            {
              class: 'banner warn',
            },
            icon('triangle-alert'),
            'Одно сочетание назначено на несколько действий (' +
              length +
              ') — сработает только одно. Такие строки подсвечены.'
          )
        : null,
      W && !W.hookActive
        ? h(
            'div',
            {
              class: 'banner warn',
            },
            icon('triangle-alert'),
            'Перехват клавиатуры не запущен — сочетания модулей сейчас не срабатывают. Перезапустите OmniSliv.'
          )
        : null,
      X.length
        ? X.map((i) =>
            h(
              'div',
              {
                class: 'col',
                style: {
                  gap: '2px',
                },
              },
              h(
                'div',
                {
                  class: 'hk-group',
                },
                i.title
              ),
              i.items.map((s) =>
                h(
                  'div',
                  {
                    class: ['hk-row', s.conflict && 'conflict'],
                  },
                  h(
                    'div',
                    {
                      class: 'grow',
                      style: {
                        minWidth: 0,
                      },
                    },
                    h('div', s.title),
                    s.note
                      ? h(
                          'div',
                          {
                            class: 'tiny muted',
                          },
                          s.note
                        )
                      : null
                  ),
                  s.editable
                    ? h(
                        'button',
                        {
                          class: 'hk-btn',
                          type: 'button',
                          title: 'Нажмите, чтобы задать другое сочетание',
                          onClick: () => n(s),
                        },
                        keycaps(s.keys)
                      )
                    : keycaps(s.keys),
                  s.canDisable
                    ? iconBtn('x', 'Отключить', () => P(s, ''))
                    : h('span', {
                        class: 'hk-gap',
                      }),
                  s.module && s.module !== 'settings'
                    ? iconBtn('arrow-right', 'Открыть, где это настраивается', () =>
                        window.omni.invoke('main:show', s.module)
                      )
                    : h('span', {
                        class: 'hk-gap',
                      })
                )
              )
            )
          )
        : h(
            'div',
            {
              class: 'small muted',
            },
            W ? 'Ничего не найдено' : 'Загружаю…'
          )
    );
  }
  clear(
    o,
    h(
      'div',
      {
        class: 'row',
        style: {
          gap: '8px',
        },
      },
      h(
        'h3',
        {
          class: 'grow',
          style: {
            margin: 0,
          },
        },
        'Все сочетания клавиш'
      ),
      btn('Обновить', {
        cls: 'sm ghost',
        icon: 'refresh-cw',
        onClick: () => z(),
      })
    ),
    h(
      'div',
      {
        class: 'small muted',
      },
      'Всё, на что OmniSliv перехватывает клавиши: общие сочетания, особые клавиши (Калькулятор, Print Screen…), плеер, войсченджер, саундпад, автокликер, макросы. Нажмите на сочетание, чтобы изменить, «×» — отключить (клавиша снова будет работать как обычно).'
    ),
    h(
      'div',
      {
        class: 'row wrap',
        style: {
          gap: '8px',
        },
      },
      D,
      btn('Найти по нажатию', {
        cls: 'sm',
        icon: 'keyboard',
        title: 'Нажмите клавишу или сочетание — покажу, что на нём висит',
        onClick: S,
      })
    ),
    l
  );
  z();
  api.on('settings.changed', () => {
    if (o.isConnected) z();
  });
  return o;
}
function telemetryCard() {
  const o = h('div', {
      class: 'col',
      style: {
        gap: '8px',
      },
    }),
    l = async () => {
      const D = await api.get('/telemetry').catch(() => null);
      if (!D)
        return clear(
          o,
          h(
            'div',
            {
              class: 'small muted',
            },
            'Недоступно'
          )
        );
      clear(
        o,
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
            h('div', 'Отправлять анонимную статистику'),
            h(
              'div',
              {
                class: 'tiny muted',
              },
              D.lastSent ? 'Последняя отправка: ' + dateTime(D.lastSent) : 'Ещё не отправлялась'
            )
          ),
          toggle(D.enabled, (W) =>
            guard(async () => {
              await api.post('/telemetry', {
                on: W,
              });
              toast(W ? 'Статистика включена' : 'Статистика выключена', '', 'success', null, 1500);
              l();
            })
          )
        ),
        h(
          'div',
          btn('Посмотреть, что отправляется', {
            cls: 'sm',
            icon: 'eye',
            onClick: () =>
              modal({
                title: 'Что отправляется',
                icon: 'shield-check',
                wide: true,
                body: h(
                  'div',
                  {
                    class: 'col',
                    style: {
                      gap: '8px',
                      maxWidth: '640px',
                    },
                  },
                  h(
                    'div',
                    {
                      class: 'small muted',
                    },
                    'Ровно это уходит на сервер OmniSliv раз в несколько часов. «iid» — случайный номер установки, не связанный с ключом и компьютером. Модули — сколько раз открывали и сколько миллисекунд они были на экране сегодня.'
                  ),
                  h(
                    'pre',
                    {
                      class: 'mono small',
                      style: {
                        maxHeight: '50vh',
                        overflow: 'auto',
                        whiteSpace: 'pre-wrap',
                      },
                    },
                    JSON.stringify(D.preview, null, 2)
                  )
                ),
                actions: [
                  {
                    label: 'Закрыть',
                    primary: true,
                  },
                ],
              }),
          })
        )
      );
    };
  l();
  return h(
    'div',
    {
      class: 'card col',
      id: 'set-telemetry',
    },
    h('h3', 'Анонимная статистика'),
    h(
      'div',
      {
        class: 'muted small',
      },
      'Помогает понять, какие модули нужны и где тормозит. Без ключа, имени компьютера, файлов, текстов и IP — только версия, Windows, страна, класс железа, какие модули открывали и сколько, время запуска и число ошибок.'
    ),
    o
  );
}
function cloudCard() {
  const o = h(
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
          class: 'row small muted',
        },
        h('span', {
          class: 'spinner sm',
        }),
        'Загружаю…'
      )
    ),
    l = h('div', {
      class: 'small muted',
    });
  api.on('cloud.progress', (W) => {
    l.textContent = W?.stage || '';
  });
  const D = async () => {
    let W;
    try {
      W = await api.get('/cloud');
    } catch (error) {
      return clear(
        o,
        h(
          'div',
          {
            class: 'small',
            style: {
              color: 'var(--danger)',
            },
          },
          error.message
        ),
        btn('Повторить', {
          cls: 'sm',
          icon: 'refresh-cw',
          onClick: D,
        })
      );
    }
    const J = W.items || [];
    clear(
      o,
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
          h('div', 'Копировать автоматически раз в сутки'),
          h(
            'div',
            {
              class: 'tiny muted',
            },
            W.last ? 'Последняя копия: ' + dateTime(W.last) : 'Копий с этого компьютера ещё не было'
          )
        ),
        toggle(!!W.auto, (P) =>
          guard(async () => {
            await api.post('/cloud/auto', {
              on: P,
            });
            toast(P ? 'Автокопия включена' : 'Автокопия выключена', '', 'success', null, 1500);
          })
        )
      ),
      h(
        'div',
        {
          class: 'row wrap',
        },
        btn('Сохранить копию сейчас', {
          icon: 'cloud-upload',
          cls: 'sm primary',
          onClick: () =>
            guard(async () => {
              const P = await api.post('/cloud/backup');
              toast('Копия сохранена в облаке', bytes(P.size), 'success');
              D();
            }),
        }),
        l
      ),
      J.length
        ? h(
            'div',
            {
              class: 'col',
              style: {
                gap: '4px',
              },
            },
            J.map((P) =>
              h(
                'div',
                {
                  class: 'set-row',
                  style: {
                    padding: '4px 0',
                  },
                },
                h(
                  'div',
                  {
                    class: 'grow',
                  },
                  h('div', dateTime(P.created) + ' · ' + (P.device || '?')),
                  h(
                    'div',
                    {
                      class: 'tiny muted',
                    },
                    bytes(P.size) + ' · OmniSliv ' + (P.version || '?')
                  )
                ),
                btn('Восстановить', {
                  cls: 'sm',
                  icon: 'rotate-ccw',
                  onClick: () =>
                    guard(async () => {
                      if (
                        !(await confirmDialog(
                          'Копия от ' +
                            dateTime(P.created) +
                            ' (' +
                            (P.device || '?') +
                            ').\nТекущие настройки и данные модулей будут заменены, OmniSliv перезапустится. Продолжить?',
                          {
                            title: 'Восстановить из облака',
                            ok: 'Восстановить',
                            danger: true,
                          }
                        ))
                      )
                        return;
                      await api.post('/cloud/restore', {
                        id: P.id,
                      });
                      toast('Готово', 'Данные восстановлены. Перезапуск…', 'success');
                      setTimeout(() => window.omni.invoke('app:relaunch'), 1500);
                    }),
                }),
                iconBtn('trash-2', 'Удалить эту копию', () =>
                  guard(async () => {
                    await api.post('/cloud/delete', {
                      id: P.id,
                    });
                    D();
                  })
                )
              )
            )
          )
        : h(
            'div',
            {
              class: 'tiny muted',
            },
            'В облаке пока нет копий.'
          )
    );
  };
  D();
  return h(
    'div',
    {
      class: 'card col',
      id: 'set-cloud',
    },
    h('h3', 'Облачная копия по ключу'),
    h(
      'div',
      {
        class: 'muted small',
      },
      'Настройки, заметки, данные модулей и токены — на сервер OmniSliv. Шифруется на этом компьютере ключом OmniSliv: сервер хранит только зашифрованный файл. На новом компьютере активируйте ключ и нажмите «Восстановить». Хранятся 3 последние копии.'
    ),
    o
  );
}
function usageCard() {
  const o = h('div', {
      class: 'col',
      style: {
        gap: '6px',
      },
    }),
    l = async () => {
      const D = await api.get('/usage/modules').catch(() => ({
          modules: {},
        })),
        W = D.modules || {},
        J = MODULES.filter((g) => !g.window)
          .map((g) => ({
            m: g,
            ms: W[g.id]?.ms || 0,
            opens: W[g.id]?.opens || 0,
            last: W[g.id]?.last,
          }))
          .sort((left, right) => right.ms - left.ms),
        z = J.filter((g) => g.opens > 0),
        P = J.filter(
          (g) =>
            g.opens === 0 && !['settings', 'customize', 'docs', 'support', 'dashboard'].includes(g.m.id)
        ),
        n = Math.max(1, ...z.map((g) => g.ms)),
        S = new Set(settings.get().look?.sidebar?.hidden || []),
        j = async (g) => {
          const m = settings.get().look?.sidebar || {};
          await settings.patch({
            look: {
              sidebar: {
                ...m,
                hidden: [...new Set([...(m.hidden || []), ...g])],
              },
            },
          });
          toast('Скрыто из меню', 'Вернуть — «Оформление → Меню»', 'success');
          l();
        };
      clear(
        o,
        h(
          'div',
          {
            class: 'tiny muted',
          },
          'С ' +
            new Date(D.since || Date.now()).toLocaleDateString('ru-RU') +
            ' · только на этом компьютере, никуда не отправляется'
        ),
        z.length
          ? z.slice(0, 15).map((g) =>
              h(
                'div',
                {
                  class: 'row',
                  style: {
                    gap: '8px',
                    alignItems: 'center',
                  },
                },
                icon(g.m.icon, 15),
                h(
                  'span',
                  {
                    class: 'small',
                    style: {
                      width: '170px',
                      flex: 'none',
                    },
                    title: g.m.title,
                  },
                  g.m.title
                ),
                h(
                  'div',
                  {
                    class: 'progress grow',
                  },
                  h('i', {
                    style: {
                      width: Math.max(2, Math.round((g.ms / n) * 100)) + '%',
                    },
                  })
                ),
                h(
                  'span',
                  {
                    class: 'tiny muted',
                    style: {
                      width: '150px',
                      textAlign: 'right',
                      flex: 'none',
                    },
                  },
                  duration(g.ms) + ' · ' + g.opens + ' раз'
                )
              )
            )
          : h(
              'div',
              {
                class: 'small muted',
              },
              'Статистика появится, когда вы поработаете в модулях.'
            ),
        P.length
          ? h(
              'details',
              h(
                'summary',
                {
                  class: 'small',
                  style: {
                    cursor: 'pointer',
                  },
                },
                'Не открывали ни разу: ' + P.length
              ),
              h(
                'div',
                {
                  class: 'row wrap',
                  style: {
                    gap: '6px',
                    marginTop: '8px',
                  },
                },
                P.map((g) =>
                  h(
                    'span',
                    {
                      class: 'badge',
                      style: {
                        opacity: S.has(g.m.id) ? 0.5 : 1,
                      },
                    },
                    icon(g.m.icon, 12),
                    ' ',
                    g.m.title,
                    S.has(g.m.id) ? ' (скрыт)' : ''
                  )
                )
              ),
              h(
                'div',
                {
                  class: 'row',
                  style: {
                    gap: '8px',
                    marginTop: '8px',
                  },
                },
                btn('Скрыть их из меню', {
                  cls: 'sm',
                  icon: 'eye-off',
                  onClick: () => j(P.map((g) => g.m.id)),
                }),
                h(
                  'span',
                  {
                    class: 'tiny muted',
                  },
                  'Модули останутся доступны через поиск (Ctrl+K).'
                )
              )
            )
          : null,
        h(
          'div',
          btn('Сбросить статистику', {
            cls: 'sm ghost',
            icon: 'rotate-ccw',
            onClick: () =>
              guard(async () => {
                (await confirmDialog('Обнулить статистику модулей?', {
                  title: 'Сброс статистики',
                  ok: 'Сбросить',
                })) && (await api.post('/usage/reset'), l());
              }),
          })
        )
      );
    };
  l();
  return h(
    'div',
    {
      class: 'card col',
      id: 'set-usage',
    },
    h('h3', 'Статистика модулей'),
    o
  );
}
function versionCard(appInfo) {
  const status = h('span');
  function updateLabel(state) {
    status.textContent = ({
      idle: 'Автоматическая проверка включена',
      checking: 'Проверяем GitHub…',
      downloading: 'Загружается ' + state.version,
      current: 'Установлена актуальная версия',
      ready: 'Готова ' + state.version + '. Выйдите из приложения через меню в трее для установки.',
      error: 'Не удалось проверить или загрузить обновление. Повторите позже.',
    })[state.status] || '';
  }
  if (appInfo.update) updateLabel(appInfo.update);
  const check = btn('Проверить обновления', {
    icon: 'refresh-cw', cls: 'sm', onClick: () => guard(async () => {
      check.disabled = true;
      status.textContent = 'Проверяем версию и загружаем обновление, если оно доступно…';
      try { updateLabel(await window.omni.invoke('app:update-check')); }
      finally { check.disabled = false; }
    }),
  });
  return h(
    'div',
    {
      class: 'card col',
    },
    h('h3', 'OmniSliv'),
    kv('Версия приложения', appInfo.version),
    appInfo.update && h('div', { class: 'row wrap' }, check, status)
  );
}
function streamerCard(o, l) {
  const D = () => settings.get().streamer || {},
    element = h('div', {
      class: 'banner',
    }),
    J = (n) =>
      n
        ? new Date(n).toLocaleTimeString('ru-RU', {
            hour: '2-digit',
            minute: '2-digit',
          })
        : '',
    z = (n) => {
      if (!n) return;
      const S = (n.signals || [])
          .map(
            (g) => '' + g.app + (g.detail ? ' — ' + g.detail : '') + (g.since ? ' с ' + J(g.since) : '')
          )
          .join(', '),
        j = n.active
          ? S
            ? 'Включён: идёт трансляция (' + S + ')'
            : 'Включён вручную'
          : n.detected
            ? 'Трансляция идёт (' + S + '), но режим выключен вами до её конца'
            : 'Выключен — трансляций сейчас нет';
      clear(
        element,
        icon(n.active ? 'eye-off' : 'eye'),
        h(
          'div',
          {
            class: 'grow',
          },
          j
        ),
        btn(n.active ? 'Выключить' : 'Включить', {
          cls: 'sm',
          onClick: () =>
            guard(() =>
              api.post('/streamer', {
                on: !n.active,
              })
            ),
        })
      );
      element.classList.toggle('warn', !!n.active);
    };
  api
    .get('/streamer')
    .then(z)
    .catch(() => {});
  api.on('streamer.changed', z);
  const P = (n, S = true) => D()[n] ?? S;
  return h(
    'div',
    {
      class: 'card col',
    },
    h('h3', 'Режим стримера'),
    h(
      'div',
      {
        class: 'tiny muted',
      },
      'Во время трансляции окна OmniSliv размывают личные данные: открыть размытое — кликом по нему, спрятать — увести мышь.'
    ),
    element,
    l(
      'Включать сам во время трансляции',
      toggle(P('auto'), (n) =>
        o({
          streamer: {
            auto: n,
          },
        })
      )
    ),
    l(
      'Discord и Discord Canary',
      toggle(P('discord'), (n) =>
        o({
          streamer: {
            discord: n,
          },
        })
      ),
      'Go Live и демонстрация экрана — по журналу Discord и отметкам захвата экрана Windows'
    ),
    l(
      'OBS Studio',
      toggle(P('obs'), (n) =>
        o({
          streamer: {
            obs: n,
          },
        })
      ),
      'Трансляция или запись'
    ),
    l(
      'Любой другой захват экрана',
      toggle(P('anyCapture', false), (n) =>
        o({
          streamer: {
            anyCapture: n,
          },
        })
      ),
      'Teams, браузеры, Telegram и др. через Windows Graphics Capture. Ножницы и скриншотеры тоже включат режим на миг'
    ),
    h(
      'div',
      {
        class: 'hk-group',
      },
      'Что размывать'
    ),
    Object.keys(GROUPS).map((n) =>
      l(
        GROUP_TITLES[n],
        toggle(D().hide?.[n] !== false, (S) =>
          o({
            streamer: {
              hide: {
                [n]: S,
              },
            },
          })
        )
      )
    ),
    h(
      'div',
      {
        class: 'tiny muted',
      },
      'Ключи API и токены размыты всегда, даже без режима стримера, — откройте кликом.'
    ),
    l(
      'Как открыть размытое',
      seg(
        [
          ['click', 'Кликом'],
          ['hover', 'Наведением'],
        ],
        P('reveal', 'click'),
        (n) =>
          o({
            streamer: {
              reveal: n,
            },
          })
      )
    ),
    l(
      'Прятать коды в уведомлениях Windows',
      toggle(P('maskNotify'), (n) =>
        o({
          streamer: {
            maskNotify: n,
          },
        })
      ),
      'Коды, адреса и пути заменяются на «Содержимое скрыто»'
    ),
    l(
      'Убирать окна OmniSliv из трансляции',
      toggle(P('hideWindows', false), (n) =>
        o({
          streamer: {
            hideWindows: n,
          },
        })
      ),
      'Зрители увидят на месте окон то, что под ними; прицел — по своей настройке'
    ),
    l(
      'Метка «Режим стримера» в окнах',
      toggle(P('indicator'), (n) =>
        o({
          streamer: {
            indicator: n,
          },
        })
      )
    ),
    h(
      'div',
      {
        class: 'row wrap',
      },
      btn('Проверить обнаружение', {
        icon: 'radar',
        cls: 'sm',
        onClick: () => guard(probeDialog),
      }),
      h(
        'span',
        {
          class: 'tiny muted',
        },
        'Сочетание клавиш — в разделе «Горячие клавиши»'
      )
    )
  );
}
async function probeDialog() {
  const probeData = await api.get('/streamer/probe'),
    l = (W) => (W ? new Date(W).toLocaleString('ru-RU') : '—'),
    D = (W, J, z, P) =>
      h(
        'div',
        {
          class: 'row',
          style: {
            alignItems: 'flex-start',
          },
        },
        icon(W, 16),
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
            J
          ),
          h(
            'div',
            {
              class: 'tiny muted',
            },
            z
          )
        ),
        P == null
          ? null
          : h(
              'span',
              {
                class: ['badge', P && 'ok'],
              },
              P ? 'идёт' : 'нет'
            )
      );
  modal({
    title: 'Обнаружение трансляций',
    icon: 'radar',
    wide: true,
    body: h(
      'div',
      {
        class: 'col',
      },
      h(
        'div',
        {
          class: 'hk-group',
        },
        'Журналы Discord'
      ),
      probeData.discordLogs.length
        ? probeData.discordLogs.map((W) =>
            D(
              'message-circle',
              W.file.replace(/^.*\\(discord[^\\]*)\\.*$/i, '$1'),
              W.streaming
                ? 'Эфир: ' + (W.source || 'источник неизвестен') + ', с ' + l(W.since)
                : 'Своего эфира в журнале нет',
              W.streaming
            )
          )
        : h(
            'div',
            {
              class: 'tiny muted',
            },
            'Журналов Discord не найдено'
          ),
      h(
        'div',
        {
          class: 'hk-group',
        },
        'Захват экрана Windows (последние отметки)'
      ),
      probeData.wgc
        .slice(0, 8)
        .map((W) =>
          D(
            'monitor',
            W.exe,
            W.path +
              ' · начало ' +
              l(W.start) +
              ' · ' +
              (W.active ? 'идёт сейчас' : 'конец ' + l(W.stop)) +
              (W.running ? '' : ' · не запущено'),
            W.active
          )
        ),
      probeData.obsLogs.length
        ? [
            h(
              'div',
              {
                class: 'hk-group',
              },
              'OBS Studio'
            ),
            probeData.obsLogs.map((W) =>
              D(
                'video',
                'Журнал OBS',
                W.streaming ? 'идёт трансляция' : W.recording ? 'идёт запись' : 'не транслирует',
                W.streaming || W.recording
              )
            ),
          ]
        : null
    ),
    actions: [
      {
        label: 'Закрыть',
        primary: true,
      },
    ],
  });
}
function remapCard() {
  const o = h('div', {
    class: 'card col',
    id: 'set-remaps',
    style: {
      gridColumn: 'span 2',
    },
  });
  let l = false,
    D = null;
  const W = [
      ['calc', '🧮 Калькулятор OmniSliv в отдельном окне'],
      ['clipboard', '📋 Буфер обмена в отдельном окне'],
      ['explorer', '📁 Проводник файлов в отдельном окне'],
      ['mouse', '⚡ Плавающий ползунок сенсы мыши'],
      ['notes', '📝 Быстрые заметки'],
      ['player', '🎵 Плеер медиа'],
      ['audio', '🎙️ Аудио-студия и войсченджер'],
      ['winsnip', '✂️ Ножницы Windows (снимок, как обычно)'],
      ['marker', '📸 Снимок с пометками (маркер OmniSliv)'],
      ['recorder', '🔴 Запись экрана (начать / остановить)'],
      ['block', '🚫 Заблокировать клавишу (глушить)'],
    ],
    J = h(
      'div',
      {
        class: 'banner warn',
        style: {
          display: 'none',
          alignItems: 'center',
          gap: '10px',
          background: 'rgba(234, 179, 8, 0.15)',
          borderColor: 'rgba(234, 179, 8, 0.4)',
        },
      },
      icon('scan', 20),
      h(
        'div',
        {
          class: 'grow',
        },
        h('b', 'Режим сканирования активен: '),
        h(
          'span',
          'Нажмите особую клавишу: мультимедиа-кнопку, на ноутбуке — Fn + клавишу со значком, или сочетание вроде Win+E…'
        )
      ),
      btn('Отмена', {
        cls: 'sm ghost',
        onClick: () => S(),
      })
    ),
    z = h('div', {
      class: 'col',
      style: {
        gap: '10px',
        marginTop: '12px',
      },
    });
  async function P() {
    const F = await api.get('/remaps').catch(() => ({
        catalog: [],
        rules: [],
      })),
      U = F.catalog || [],
      f = F.rules || [],
      i = new Map(f.map((Q) => [Q.id, Q])),
      s = F.keyboard || {
        keys: [],
      },
      M = new Map((s.keys || []).map((Q) => [Q.id, Q])),
      I = (Q) =>
        ({
          has: 0,
          maybe: 1,
          no: 2,
        })[M.get(Q)?.status] ?? 1,
      u = [...U].sort(
        (left, right) =>
          I(left.id) - I(right.id) ||
          (i.get(right.id)?.enabled ? 1 : 0) - (i.get(left.id)?.enabled ? 1 : 0)
      ),
      q = (Q) => {
        const r = M.get(Q);
        if (!r || r.status === 'has') return r?.why ? '✓ ' + r.why : '';
        return s.laptop
          ? 'На ноутбуке обычно Fn + F-клавиша с таким значком. Нажмите её — OmniSliv запомнит, что она есть.'
          : r.why;
      },
      y = (Q) =>
        Q.map((r) => {
          const K = i.get(r.id) || {
              id: r.id,
              key: r.key,
              title: r.title,
              enabled: false,
              action: r.defaultAction,
            },
            Z = !!K.enabled,
            Y = K.action || r.defaultAction,
            element = h('select', {
              class: 'select sm',
              style: {
                minWidth: '240px',
                background: 'var(--panel)',
              },
              onChange: async (A) => {
                K.action = A.target.value;
                await api.post('/remaps', K);
                toast('Действие для ' + r.key + ' изменено', '', 'success', null, 1200);
              },
            });
          for (const [A, v] of W) {
            const V = h(
              'option',
              {
                value: A,
              },
              v
            );
            if (A === Y) V.selected = true;
            element.appendChild(V);
          }
          const cardSubElement = h(
            'div',
            {
              class: 'card-sub p-sm',
              id: 'remap-row-' + r.key.replace(/[^a-zA-Z0-9]/g, ''),
              style: {
                display: 'flex',
                alignItems: 'center',
                justifyContent: 'space-between',
                gap: '12px',
                background: Z ? 'rgba(99, 102, 241, 0.08)' : 'var(--card-sub)',
                border: Z ? '1px solid rgba(99, 102, 241, 0.4)' : '1px solid var(--border)',
                borderRadius: '10px',
                transition: 'all 0.2s ease',
              },
            },
            h(
              'div',
              {
                class: 'row',
                style: {
                  gap: '12px',
                  alignItems: 'center',
                  flex: 1,
                },
              },
              h(
                'div',
                {
                  style: {
                    width: '36px',
                    height: '36px',
                    borderRadius: '8px',
                    background: Z ? 'var(--accent)' : 'rgba(255, 255, 255, 0.06)',
                    color: Z ? '#fff' : 'var(--text-dim)',
                    display: 'flex',
                    alignItems: 'center',
                    justifyContent: 'center',
                  },
                },
                icon(r.icon || 'keyboard', 18)
              ),
              h(
                'div',
                {
                  class: 'col',
                  style: {
                    gap: '2px',
                    flex: 1,
                  },
                },
                h(
                  'div',
                  {
                    class: 'row',
                    style: {
                      gap: '8px',
                      alignItems: 'center',
                    },
                  },
                  h('b', r.title),
                  h(
                    'span',
                    {
                      class: 'badge',
                      style: {
                        background: Z ? 'rgba(99, 102, 241, 0.25)' : 'rgba(255, 255, 255, 0.08)',
                        color: Z ? '#c7d2fe' : 'var(--text-dim)',
                        fontFamily: 'ui-monospace, monospace',
                        fontSize: '11px',
                      },
                    },
                    r.key
                  )
                ),
                h(
                  'div',
                  {
                    class: 'dim tiny',
                  },
                  'Поведение Windows: ' + r.defaultWindows
                ),
                q(r.id)
                  ? h(
                      'div',
                      {
                        class: 'tiny',
                        style: {
                          color: M.get(r.id)?.status === 'has' ? 'var(--success)' : 'var(--text-dim)',
                        },
                      },
                      q(r.id)
                    )
                  : null
              )
            ),
            h(
              'div',
              {
                class: 'row',
                style: {
                  gap: '10px',
                  alignItems: 'center',
                },
              },
              element,
              btn('▶ Тест', {
                cls: 'sm ghost',
                title: 'Проверить открытие действия прямо сейчас',
                onClick: () => {
                  if (Y === 'calc') window.omni.invoke('standalone:open', 'calculator');
                  else {
                    if (Y === 'clipboard') window.omni.invoke('standalone:open', 'clipboard');
                    else {
                      if (Y === 'explorer') window.omni.invoke('standalone:open', 'explorer');
                      else {
                        if (Y === 'mouse') window.omni.invoke('mouse:toggle-hud');
                        else {
                          if (Y === 'notes') window.omni.invoke('standalone:open', 'notes');
                          else {
                            if (Y === 'player') window.omni.invoke('standalone:open', 'player');
                            else {
                              if (Y === 'audio') window.omni.invoke('main:show', 'audio');
                              else {
                                if (Y === 'recorder') api.post('/recorder/toggle');
                                else {
                                  if (Y === 'marker') window.omni.invoke('overlay:open', 'marker');
                                  else {
                                    if (Y === 'winsnip')
                                      window.omni.invoke('shell:external', 'ms-screenclip:');
                                    else toast('Тест действия: ' + Y);
                                  }
                                }
                              }
                            }
                          }
                        }
                      }
                    }
                  }
                },
              }),
              toggle(Z, async (a) => {
                K.enabled = a;
                await api.post('/remaps/' + r.id + '/toggle', {
                  enabled: a,
                });
                toast(
                  a
                    ? 'Перехват ' + r.key + ' включен'
                    : 'Перехват ' + r.key + ' выключен (стандарт Windows)',
                  '',
                  'success',
                  null,
                  1500
                );
                P();
              }),
              btn('↺ Сброс', {
                cls: 'sm ghost',
                title: 'Сбросить к стандарту Windows',
                onClick: async () => {
                  await api.post('/remaps/' + r.id + '/reset');
                  toast('Сброшено к стандарту Windows: ' + r.key);
                  P();
                },
              })
            )
          );
          return cardSubElement;
        }),
      H = u.filter((Q) => M.get(Q.id)?.status !== 'no' || i.get(Q.id)?.enabled),
      c = u.filter((Q) => !H.includes(Q));
    clear(
      z,
      h(
        'div',
        {
          class: 'tiny muted',
        },
        'Клавиатура: ' +
          ((s.keyboards || []).join(', ') || 'не определена') +
          ' · ' +
          (s.laptop ? 'ноутбук' : 'компьютер') +
          '. Сверху — клавиши, которые есть у вашей клавиатуры; «Fn + …» Windows не видит, поэтому клавиши названы по их значку.'
      ),
      y(H),
      c.length
        ? h(
            'details',
            h(
              'summary',
              {
                class: 'small muted',
                style: {
                  cursor: 'pointer',
                },
              },
              'Клавиш, которых на вашей клавиатуре нет (' + c.length + ')'
            ),
            h(
              'div',
              {
                class: 'col',
                style: {
                  gap: '10px',
                  marginTop: '10px',
                },
              },
              y(c)
            )
          )
        : null
    );
  }
  function n() {
    l = true;
    J.style.display = 'flex';
    api.post('/remaps/scan').catch(() => {});
    clearTimeout(D);
    D = setTimeout(S, 15000);
  }
  function S() {
    l = false;
    g.clear();
    J.style.display = 'none';
    clearTimeout(D);
    api
      .post('/hotkeys/record', {
        on: false,
      })
      .catch(() => {});
  }
  const j = {
      LCtrl: 'Ctrl',
      RCtrl: 'Ctrl',
      LAlt: 'Alt',
      RAlt: 'Alt',
      LShift: 'Shift',
      RShift: 'Shift',
      LWin: 'Win',
      RWin: 'Win',
    },
    g = new Set(),
    m = (F) => F === 44 || F === 19 || F === 145 || (F >= 124 && F <= 135) || (F >= 166 && F <= 183),
    x = (F) => F >= 112 && F <= 123;
  api.on('hotkey.rec', async (F) => {
    if (!l || !F) return;
    if (F.cancel) return (S(), toast('Сканирование отменено', '', 'info', null, 1500));
    if (F.modifier) {
      const u = j[F.token];
      if (u) F.down ? g.add(u) : g.delete(u);
      return;
    }
    if (!F.down) return;
    const U = F.token || (F.vk ? '#' + F.vk : null);
    if (!U) return;
    const f = ['Ctrl', 'Alt', 'Shift', 'Win'].filter((q) => g.has(q)),
      i = [...f, U].join('+');
    S();
    const s = f.some((q) => q !== 'Shift');
    if (!s && !m(F.vk) && !x(F.vk))
      return modal({
        title: '«' + i + '» — обычная клавиша',
        icon: 'triangle-alert',
        body: h(
          'div',
          {
            class: 'col',
            style: {
              gap: '8px',
              maxWidth: '480px',
            },
          },
          h(
            'div',
            'Windows получил обычную клавишу «' +
              i +
              '». Клавиша Fn не видна системе: если на клавиатуре у комбинации Fn нет своей мультимедийной функции, она приходит как обычная буква или цифра.'
          ),
          h(
            'div',
            'Перехватывать такую клавишу нельзя — она перестала бы печататься во всех программах. Попробуйте клавишу со значком калькулятора/почты (часто Fn+F12, Fn+F1…), F13–F24 или сочетание с Ctrl, Alt или Win.'
          )
        ),
        actions: [
          {
            label: 'Понятно',
            primary: true,
          },
        ],
      });
    if (
      !s &&
      x(F.vk) &&
      !(await confirmDialog(
        'Windows получил обычную клавишу ' +
          i +
          ' (без Fn-функции). Если её перехватить, ' +
          i +
          ' перестанет работать во всех программах (например, F12 в браузере). Назначить всё равно?',
        {
          title: 'Перехватить ' + i + '?',
          ok: 'Назначить',
        }
      ))
    )
      return;
    toast('Распознана клавиша: ' + i, 'Код: ' + F.vk, 'success');
    const M = 'remap-row-' + i.replace(/[^a-zA-Z0-9]/g, ''),
      I = document.getElementById(M);
    I
      ? (I.scrollIntoView({
          behavior: 'smooth',
          block: 'center',
        }),
        (I.style.borderColor = 'var(--green, #10b981)'),
        (I.style.background = 'rgba(16, 185, 129, 0.15)'),
        setTimeout(() => P(), 2000))
      : api
          .post('/remaps', {
            id: 'custom_' + Date.now(),
            key: i,
            title: 'Клавиша ' + i,
            enabled: true,
            action: 'calc',
          })
          .then(() => P());
  });
  const X = h(
    'div',
    {
      class: 'row between',
      style: {
        alignItems: 'flex-start',
      },
    },
    h(
      'div',
      {
        style: {
          maxWidth: '700px',
        },
      },
      h(
        'h3',
        {
          style: {
            margin: '0 0 6px 0',
            display: 'flex',
            alignItems: 'center',
            gap: '8px',
          },
        },
        icon('repeat', 20),
        'Переназначение особых клавиш (мультимедиа, Print Screen, Win + …)'
      ),
      h(
        'div',
        {
          class: 'dim small',
          style: {
            lineHeight: 1.5,
          },
        },
        'Особые клавиши клавиатуры (например, ',
        h('b', '«Калькулятор»'),
        ' — на ноутбуках обычно Fn + F-клавиша со значком; Win+E, Win+V, почта) могут открывать окна OmniSliv вместо программ Windows. У каждой клавиатуры свой набор таких клавиш — OmniSliv определяет его сам. В любой момент можно вернуть стандартное поведение Windows.'
      )
    ),
    h(
      'div',
      {
        class: 'row',
        style: {
          gap: '8px',
        },
      },
      btn('🔍 Сканировать клавишу', {
        cls: 'sm primary',
        icon: 'scan',
        title: 'Нажмите особую клавишу (или Fn + клавишу со значком) — OmniSliv её определит',
        onClick: () => n(),
      }),
      btn('↩️ Сбросить всё к стандарту Windows', {
        cls: 'sm danger',
        title: 'Отключить все перехваты и вернуть стандартное поведение Windows',
        onClick: async () => {
          await api.post('/remaps/reset-all');
          toast('Все системные клавиши сброшены к поведению Windows по умолчанию');
          P();
        },
      })
    )
  );
  clear(o, X, J, z);
  P();
  return o;
}
