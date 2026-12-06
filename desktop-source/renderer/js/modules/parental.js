import { api } from '../api.js';
import { h, clear, icon, btn, pageHead, guard, toast, toggle, input, select, empty } from '../ui.js';
const DAYS = [
    ['mon', 'Пн'],
    ['tue', 'Вт'],
    ['wed', 'Ср'],
    ['thu', 'Чт'],
    ['fri', 'Пт'],
    ['sat', 'Сб'],
    ['sun', 'Вс'],
  ],
  MINUTES = [
    [0, 'без лимита'],
    [30, '30 мин'],
    [60, '1 час'],
    [90, '1,5 часа'],
    [120, '2 часа'],
    [180, '3 часа'],
    [240, '4 часа'],
    [300, '5 часов'],
    [360, '6 часов'],
  ];
export default {
  async mount(root) {
    let l = null,
      D = await api.get('/parental').catch(() => ({}));
    const W = h('div', {
      class: 'col',
    });
    clear(
      root,
      pageHead(
        'baby',
        'Родительский контроль',
        'Сколько и когда можно сидеть за компьютером, какие программы и сайты запрещены — под PIN-кодом'
      ),
      W
    );
    const J = (F = 'PIN') =>
      input({
        type: 'password',
        inputmode: 'numeric',
        maxlength: 8,
        placeholder: F,
        style: {
          width: '160px',
          letterSpacing: '4px',
        },
      });
    function z() {
      if (!D.hasPin) return P();
      if (!D.unlocked) return j();
      g();
    }
    function P() {
      const F = J('Новый PIN'),
        U = J('Ещё раз');
      clear(
        W,
        h(
          'div',
          {
            class: 'card col',
            style: {
              maxWidth: '620px',
            },
          },
          h(
            'h3',
            {
              style: {
                margin: 0,
              },
            },
            'Придумайте PIN-код'
          ),
          h(
            'div',
            {
              class: 'small muted',
            },
            'От 4 до 8 цифр. Без него нельзя будет поменять настройки, отключить контроль или дать «ещё время». Ребёнку PIN не сообщайте.'
          ),
          h(
            'div',
            {
              class: 'row',
            },
            F,
            U,
            btn('Сохранить', {
              icon: 'key-round',
              cls: 'primary',
              onClick: () =>
                guard(async () => {
                  if (F.value !== U.value) return toast('PIN не совпадают', '', 'warning');
                  D = await api.post('/parental/pin', {
                    pin: F.value,
                  });
                  l = D.token;
                  z();
                }),
            })
          ),
          n()
        )
      );
    }
    function n() {
      return h(
        'div',
        {
          class: 'banner',
        },
        icon('info'),
        h(
          'div',
          {
            class: 'small',
          },
          'Контроль работает, пока запущен OmniSliv. Чтобы ребёнок не мог его просто закрыть или удалить, заведите ему ',
          h('b', 'отдельную учётную запись Windows без прав администратора'),
          ' (Параметры → Учётные записи → Семья) и установите OmniSliv там.'
        )
      );
    }
    function S() {
      const F = D.usedToday || 0;
      return h(
        'div',
        {
          class: ['card col', D.blockedNow && 'pc-blocked'],
        },
        h(
          'div',
          {
            class: 'row',
          },
          icon(!D.enabled ? 'shield-off' : D.blockedNow ? 'lock' : 'shield-check', 22),
          h(
            'div',
            {
              class: 'grow',
            },
            h(
              'b',
              !D.enabled
                ? 'Контроль выключен'
                : D.blockedNow
                  ? 'Сейчас компьютер недоступен'
                  : 'Контроль включён'
            ),
            h(
              'div',
              {
                class: 'small muted',
              },
              D.blockedNow ||
                (D.pausedUntil
                  ? 'Пауза до ' +
                    new Date(D.pausedUntil).toLocaleTimeString('ru-RU', {
                      hour: '2-digit',
                      minute: '2-digit',
                    })
                  : D.minutesLeft != null
                    ? 'Осталось сегодня: ' + D.minutesLeft + ' мин'
                    : '')
            )
          )
        ),
        D.limitToday
          ? h(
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
                  class: 'tiny muted',
                },
                'За компьютером сегодня: ' + F + ' из ' + D.limitToday + ' мин'
              ),
              h(
                'div',
                {
                  class: 'progress',
                },
                h('i', {
                  style: {
                    width: Math.min(100, (F / D.limitToday) * 100) + '%',
                  },
                })
              )
            )
          : h(
              'div',
              {
                class: 'tiny muted',
              },
              'За компьютером сегодня: ' + F + ' мин'
            )
      );
    }
    function j() {
      const F = J(),
        U = select(
          [
            [15, '15 минут'],
            [30, '30 минут'],
            [60, '1 час'],
            [120, '2 часа'],
          ],
          30
        );
      clear(
        W,
        S(),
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
              class: 'card col',
            },
            h(
              'h3',
              {
                style: {
                  margin: 0,
                },
              },
              'Настройки'
            ),
            h(
              'div',
              {
                class: 'small muted',
              },
              'Введите PIN, чтобы изменить расписание, лимиты и запреты.'
            ),
            h(
              'div',
              {
                class: 'row',
              },
              F,
              btn('Открыть', {
                icon: 'lock-open',
                cls: 'primary',
                onClick: () =>
                  guard(async () => {
                    D = await api.post('/parental/unlock', {
                      pin: F.value,
                    });
                    l = D.token;
                    z();
                  }),
              })
            )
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
              'Дать ещё времени'
            ),
            h(
              'div',
              {
                class: 'small muted',
              },
              'Добавить минут к сегодняшнему лимиту или поставить контроль на паузу.'
            ),
            (() => {
              const f = J();
              return h(
                'div',
                {
                  class: 'col',
                },
                h(
                  'div',
                  {
                    class: 'row',
                  },
                  U,
                  f
                ),
                h(
                  'div',
                  {
                    class: 'row',
                  },
                  btn('Добавить к лимиту', {
                    icon: 'plus',
                    cls: 'sm primary',
                    onClick: () =>
                      guard(async () => {
                        await api.post('/parental/extend', {
                          pin: f.value,
                          minutes: +U.value,
                        });
                        m();
                        toast('Время добавлено', '', 'success');
                      }),
                  }),
                  btn('Пауза контроля', {
                    icon: 'pause',
                    cls: 'sm',
                    onClick: () =>
                      guard(async () => {
                        await api.post('/parental/extend', {
                          pin: f.value,
                          minutes: +U.value,
                          pause: true,
                        });
                        m();
                      }),
                  })
                )
              );
            })()
          )
        ),
        n()
      );
    }
    function g() {
      const F = structuredClone(D.config),
        U = () =>
          guard(async () => {
            D = await api.put('/parental/config', {
              token: l,
              config: F,
            });
            l = D.token || l;
            z();
            toast('Сохранено', '', 'success');
          }),
        f = (q, y) => {
          const H = input({
            type: 'time',
            value: q,
            style: {
              width: '104px',
            },
          });
          H.addEventListener('change', () => y(H.value));
          return H;
        },
        i = input({
          placeholder: 'Имя программы, например roblox или steam',
          onEnter: (q) => s(q),
        }),
        s = (q) => {
          q = (q || '').trim().replace(/\.exe$/i, '');
          q && !F.blockedApps.includes(q) && (F.blockedApps.push(q), (i.value = ''), u());
        },
        M = input({
          placeholder: 'Сайт, например youtube.com',
          onEnter: (q) => I(q),
        }),
        I = (q) => {
          q = (q || '')
            .trim()
            .toLowerCase()
            .replace(/^https?:\/\//, '')
            .split('/')[0];
          q && !F.blockedSites.includes(q) && (F.blockedSites.push(q), (M.value = ''), u());
        };
      function u() {
        clear(
          W,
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
              toggle(F.enabled, (q) => {
                F.enabled = q;
              }),
              h(
                'b',
                {
                  class: 'grow',
                },
                'Родительский контроль включён'
              ),
              btn('Сохранить', {
                icon: 'save',
                cls: 'primary',
                onClick: U,
              }),
              btn('Закрыть', {
                icon: 'lock',
                cls: 'sm',
                onClick: () => {
                  l = null;
                  m();
                },
              })
            )
          ),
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
                    'Когда можно'
                  ),
                  toggle(F.scheduleOn, (q) => {
                    F.scheduleOn = q;
                    u();
                  })
                ),
                F.scheduleOn
                  ? DAYS.map(([q, y]) => {
                      const H = F.schedule[q];
                      return h(
                        'div',
                        {
                          class: 'set-row',
                        },
                        h(
                          'b',
                          {
                            style: {
                              width: '32px',
                            },
                          },
                          y
                        ),
                        toggle(H.on, (Q) => {
                          H.on = Q;
                          u();
                        }),
                        H.on
                          ? [
                              h(
                                'span',
                                {
                                  class: 'small muted',
                                },
                                'с'
                              ),
                              f(H.from, (Q) => (H.from = Q)),
                              h(
                                'span',
                                {
                                  class: 'small muted',
                                },
                                'до'
                              ),
                              f(H.to, (Q) => (H.to = Q)),
                            ]
                          : h(
                              'span',
                              {
                                class: 'small muted grow',
                              },
                              'весь день нельзя'
                            )
                      );
                    })
                  : h(
                      'div',
                      {
                        class: 'small muted',
                      },
                      'Без расписания — в любое время (с учётом дневного лимита).'
                    )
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
                  'Сколько можно в день'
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
                    'Будни'
                  ),
                  select(MINUTES, F.dailyMinutes, (q) => {
                    F.dailyMinutes = +q;
                  })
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
                    'Выходные',
                    h(
                      'div',
                      {
                        class: 'tiny muted',
                      },
                      '«без лимита» — как в будни'
                    )
                  ),
                  select(MINUTES, F.weekendMinutes, (q) => {
                    F.weekendMinutes = +q;
                  })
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
                    'Предупреждать за'
                  ),
                  select(
                    [
                      [0, 'не предупреждать'],
                      [5, '5 минут'],
                      [10, '10 минут'],
                      [15, '15 минут'],
                    ],
                    F.warnMinutes,
                    (q) => {
                      F.warnMinutes = +q;
                    }
                  )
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
                  'h3',
                  {
                    style: {
                      margin: 0,
                    },
                  },
                  'Запрещённые программы'
                ),
                h(
                  'div',
                  {
                    class: 'small muted',
                  },
                  'Закрываются сразу при запуске.'
                ),
                h(
                  'div',
                  {
                    class: 'row',
                  },
                  h(
                    'div',
                    {
                      class: 'grow',
                    },
                    i
                  ),
                  btn('Добавить', {
                    cls: 'sm',
                    icon: 'plus',
                    onClick: () => s(i.value),
                  })
                ),
                F.blockedApps.length
                  ? h(
                      'div',
                      {
                        class: 'row wrap',
                        style: {
                          gap: '6px',
                        },
                      },
                      F.blockedApps.map((q) =>
                        h(
                          'span',
                          {
                            class: 'chip',
                          },
                          q,
                          h(
                            'span',
                            {
                              class: 'pc-x',
                              onClick: () => {
                                F.blockedApps = F.blockedApps.filter((y) => y !== q);
                                u();
                              },
                            },
                            '×'
                          )
                        )
                      )
                    )
                  : null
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
                  'Запрещённые сайты'
                ),
                h(
                  'div',
                  {
                    class: 'small muted',
                  },
                  'Блокируются во всех браузерах через системный файл hosts — после сохранения нажмите «Применить» (окно Windows).'
                ),
                h(
                  'div',
                  {
                    class: 'row wrap',
                    style: {
                      gap: '6px',
                    },
                  },
                  Object.entries(D.presets || {}).map(([q, y]) =>
                    h(
                      'span',
                      {
                        class: 'chip',
                        onClick: () => {
                          for (const H of y) if (!F.blockedSites.includes(H)) F.blockedSites.push(H);
                          u();
                        },
                      },
                      '+ ',
                      q
                    )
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
                      class: 'grow',
                    },
                    M
                  ),
                  btn('Добавить', {
                    cls: 'sm',
                    icon: 'plus',
                    onClick: () => I(M.value),
                  })
                ),
                F.blockedSites.length
                  ? h(
                      'div',
                      {
                        class: 'row wrap',
                        style: {
                          gap: '6px',
                          maxHeight: '160px',
                          overflow: 'auto',
                        },
                      },
                      F.blockedSites.map((q) =>
                        h(
                          'span',
                          {
                            class: 'chip',
                          },
                          q,
                          h(
                            'span',
                            {
                              class: 'pc-x',
                              onClick: () => {
                                F.blockedSites = F.blockedSites.filter((y) => y !== q);
                                u();
                              },
                            },
                            '×'
                          )
                        )
                      )
                    )
                  : null,
                btn('Применить блокировку сайтов', {
                  icon: 'shield',
                  cls: 'sm',
                  onClick: () =>
                    guard(async () => {
                      await api.put('/parental/config', {
                        token: l,
                        config: F,
                      });
                      const q = await api.post('/parental/sites/apply', {
                        token: l,
                      });
                      toast('Сайты заблокированы', 'Записей в hosts: ' + q.count, 'success');
                    }),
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
                  'Сменить PIN'
                ),
                (() => {
                  const q = J('Старый'),
                    y = J('Новый');
                  return h(
                    'div',
                    {
                      class: 'row',
                    },
                    q,
                    y,
                    btn('Сменить', {
                      cls: 'sm',
                      onClick: () =>
                        guard(async () => {
                          D = await api.post('/parental/pin', {
                            oldPin: q.value,
                            pin: y.value,
                          });
                          l = D.token;
                          toast('PIN изменён', '', 'success');
                        }),
                    })
                  );
                })()
              )
            )
          ),
          n()
        );
      }
      u();
    }
    async function m() {
      D = await api.get('/parental' + (l ? '?token=' + l : '')).catch(() => D);
      if (!D.unlocked) l = null;
      z();
    }
    const x = api.on('parental.state', () => {
        if (!l) m();
      }),
      interval = setInterval(() => {
        if (!l) m();
      }, 60000);
    z();
    this.destroy = () => {
      x();
      clearInterval(interval);
    };
  },
};
