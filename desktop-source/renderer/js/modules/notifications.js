import { api, settings } from '../api.js';
import { h, clear, icon, btn, pageHead, guard, toggle, select, input, empty, time } from '../ui.js';
import { MODULES, byId } from '../registry.js';
const KIND_ICON = {
  success: 'circle-check',
  warning: 'alert-triangle',
  error: 'circle-x',
  info: 'bell',
};
export default {
  async mount(root, { navigate: navigate }) {
    let D = await api.get('/notify').catch(() => ({
      dnd: {},
      log: [],
      settings: {},
    }));
    const W = h('div', {
        class: 'col',
      }),
      J = h('div', {
        class: 'col',
      });
    clear(
      root,
      pageHead(
        'bell-ring',
        'Центр уведомлений',
        'История уведомлений OmniDesk, «Не беспокоить» и какие модули могут вас отвлекать'
      ),
      h(
        'div',
        {
          class: 'nc-layout',
        },
        W,
        J
      )
    );
    const z = () => settings.get().notify || {},
      P = (m) =>
        guard(async () => {
          await settings.patch({
            notify: m,
          });
          D = await api.get('/notify');
          j();
        });
    function n() {
      const m = new Map();
      for (const x of D.log) {
        const X = new Date(x.at).toLocaleDateString('ru-RU', {
          day: 'numeric',
          month: 'long',
        });
        if (!m.has(X)) m.set(X, []);
        m.get(X).push(x);
      }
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
            h(
              'h3',
              {
                class: 'grow',
                style: {
                  margin: 0,
                },
              },
              'История'
            ),
            btn('Проверить', {
              icon: 'bell',
              cls: 'sm',
              onClick: () => guard(() => api.post('/notify/test')),
            }),
            D.log.length
              ? btn('Очистить', {
                  icon: 'trash-2',
                  cls: 'sm ghost',
                  onClick: () =>
                    guard(async () => {
                      D = await api.post('/notify/clear');
                      j();
                    }),
                })
              : null
          ),
          D.log.length
            ? [...m].map(([F, U]) =>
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
                      class: 'tiny muted nc-day',
                    },
                    F
                  ),
                  U.map((f) => {
                    const i = f.module ? byId[f.module] : null;
                    return h(
                      'div',
                      {
                        class: ['nc-item', !f.shown && 'muted-n'],
                        title: f.shown ? '' : 'Не показано: «Не беспокоить» или модуль выключен',
                        onClick: () => i && navigate(i.id),
                      },
                      h(
                        'div',
                        {
                          class: 'nc-ico k-' + f.kind,
                        },
                        icon(i?.icon || KIND_ICON[f.kind] || 'bell', 16)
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
                            class: 'row',
                            style: {
                              gap: '6px',
                            },
                          },
                          h(
                            'b',
                            {
                              class: 'ellipsis grow',
                            },
                            f.title
                          ),
                          !f.shown ? icon('bell-off', 13) : null,
                          h(
                            'span',
                            {
                              class: 'tiny muted',
                            },
                            time(f.at)
                          )
                        ),
                        f.body
                          ? h(
                              'div',
                              {
                                class: 'small muted nc-body',
                              },
                              f.body
                            )
                          : null,
                        i
                          ? h(
                              'div',
                              {
                                class: 'tiny muted',
                              },
                              i.title
                            )
                          : null
                      )
                    );
                  })
                )
              )
            : empty(
                'bell',
                'Уведомлений пока нет',
                'Здесь будут все уведомления OmniDesk — даже те, что пришли в режиме «Не беспокоить».'
              )
        )
      );
    }
    function S() {
      const m = z(),
        x = D.dnd || {},
        X = m.schedule || {},
        F = input({
          type: 'time',
          value: X.from || '23:00',
          style: {
            width: '110px',
          },
        }),
        U = input({
          type: 'time',
          value: X.to || '08:00',
          style: {
            width: '110px',
          },
        }),
        f = () =>
          P({
            schedule: {
              ...X,
              from: F.value,
              to: U.value,
            },
          });
      F.addEventListener('change', f);
      U.addEventListener('change', f);
      const i = (u, q, y) =>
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
              h('div', u),
              q
                ? h(
                    'div',
                    {
                      class: 'tiny muted',
                    },
                    q
                  )
                : null
            ),
            y
          ),
        s = m.muted || {},
        M = new Set(D.log.map((u) => u.module).filter(Boolean)),
        I = MODULES.filter((u) => u.group !== '$bottom').sort(
          (left, right) =>
            M.has(right.id) - M.has(left.id) || left.title.localeCompare(right.title, 'ru')
        );
      clear(
        J,
        h(
          'div',
          {
            class: ['card col', x.on && 'nc-dnd-on'],
          },
          h(
            'div',
            {
              class: 'row',
            },
            icon(x.on ? 'moon' : 'bell', 20),
            h(
              'div',
              {
                class: 'grow',
              },
              h('b', x.on ? 'Не беспокоить — включено' : 'Уведомления включены'),
              x.on && x.why
                ? h(
                    'div',
                    {
                      class: 'tiny muted',
                    },
                    x.why
                  )
                : null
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
            x.on
              ? btn('Выключить', {
                  cls: 'sm primary',
                  icon: 'bell',
                  onClick: () =>
                    guard(async () => {
                      await settings.patch({
                        notify: {
                          dnd: false,
                        },
                      });
                      D = await api.post('/notify/dnd', {
                        minutes: 0,
                      });
                      j();
                    }),
                })
              : [
                  [60, 'На час'],
                  [180, 'На 3 часа'],
                  [480, 'До утра (8 ч)'],
                ].map(([u, q]) =>
                  btn(q, {
                    cls: 'sm',
                    icon: 'moon',
                    onClick: () =>
                      guard(async () => {
                        D = await api.post('/notify/dnd', {
                          minutes: u,
                        });
                        j();
                      }),
                  })
                ),
            x.on
              ? null
              : btn('Пока не выключу', {
                  cls: 'sm',
                  icon: 'moon-star',
                  onClick: () =>
                    P({
                      dnd: true,
                    }),
                })
          ),
          i(
            'По расписанию',
            'каждый день в это время',
            toggle(!!X.on, (u) =>
              P({
                schedule: {
                  ...X,
                  on: u,
                  from: F.value,
                  to: U.value,
                },
              })
            )
          ),
          X.on
            ? h(
                'div',
                {
                  class: 'row',
                  style: {
                    gap: '8px',
                  },
                },
                'с',
                F,
                'до',
                U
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
            'Общие'
          ),
          i(
            'Уведомления Windows',
            'когда окно OmniDesk свёрнуто или вы в другой программе',
            toggle(settings.get().notifications !== false, (u) =>
              guard(async () => {
                await settings.patch({
                  notifications: u,
                });
                j();
              })
            )
          ),
          i(
            'Звук',
            null,
            toggle(m.sound !== false, (u) =>
              P({
                sound: u,
              })
            )
          ),
          i(
            'Хранить историю',
            null,
            select(
              [
                [1, '1 день'],
                [7, 'неделю'],
                [30, 'месяц'],
                [90, '3 месяца'],
              ],
              m.keepDays || 7,
              (u) =>
                P({
                  keepDays: +u,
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
            'h3',
            {
              style: {
                margin: 0,
              },
            },
            'Модули'
          ),
          h(
            'div',
            {
              class: 'small muted',
            },
            'Выключенный модуль не отвлекает, но его уведомления остаются в истории.'
          ),
          h(
            'div',
            {
              class: 'col nc-mods',
            },
            I.map((u) =>
              h(
                'div',
                {
                  class: 'set-row',
                },
                icon(u.icon, 16),
                h(
                  'div',
                  {
                    class: 'grow',
                  },
                  u.title,
                  M.has(u.id)
                    ? h(
                        'span',
                        {
                          class: 'tiny muted',
                        },
                        ' · присылал'
                      )
                    : null
                ),
                toggle(!s[u.id], (q) =>
                  P({
                    muted: {
                      [u.id]: !q,
                    },
                  })
                )
              )
            )
          )
        )
      );
    }
    function j() {
      n();
      S();
    }
    const g = [
      api.on('notify.log', (m) => {
        D.log = [m, ...D.log];
        n();
      }),
      api.on('notify.cleared', () => {
        D.log = [];
        n();
      }),
    ];
    j();
    this.destroy = () => g.forEach((m) => m());
  },
};
