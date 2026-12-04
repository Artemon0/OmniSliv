import { api } from '../api.js';
import {
  h,
  clear,
  icon,
  btn,
  pageHead,
  guard,
  modal,
  field,
  input,
  confirmDialog,
  toast,
} from '../ui.js';
import { actionsEditor, describeAction } from '../actions.js';
const ICONS = [
    'gamepad-2',
    'code',
    'graduation-cap',
    'radio',
    'briefcase',
    'music',
    'film',
    'palette',
    'book-open',
    'coffee',
    'moon',
    'rocket',
    'layout-grid',
    'headphones',
    'pen-tool',
    'dumbbell',
  ],
  COLORS = ['#7c5cff', '#3b82f6', '#22c55e', '#f59e0b', '#ef4444', '#ec4899', '#14b8a6', '#64748b'];
export default {
  async mount(root) {
    let l = {
      items: [],
      presets: [],
      state: {},
    };
    const D = h('div', {
        class: 'grid auto',
      }),
      W = h('div', {
        class: 'grid auto',
      }),
      J = h('div');
    clear(
      root,
      pageHead(
        'layout-grid',
        'Рабочие пространства',
        'Режимы в один клик: запуск программ и сайтов, план питания, «Не спать», таймеры, закрытие лишнего. При выключении режима — откат.',
        [
          btn('Создать в мастерской', {
            icon: 'plus',
            cls: 'primary',
            onClick: () => n(),
          }),
        ]
      ),
      J,
      h('h2', 'Мои пространства'),
      D,
      h(
        'h2',
        {
          class: 'mt',
        },
        'Шаблоны'
      ),
      h(
        'div',
        {
          class: 'muted small mb',
        },
        'Возьмите шаблон как основу и настройте под себя — пути к программам у всех разные.'
      ),
      W
    );
    async function z() {
      l = await api.get('/workspaces');
      const active = l.state.active;
      clear(
        J,
        active
          ? h(
              'div',
              {
                class: 'card mb row',
              },
              h('span', {
                class: 'color-dot',
                style: {
                  background: l.items.find((j) => j.id === active)?.color,
                  width: '12px',
                  height: '12px',
                },
              }),
              h('b', 'Активно: ' + (l.items.find((j) => j.id === active)?.name || active)),
              h(
                'span',
                {
                  class: 'small muted grow ellipsis',
                },
                (l.state.log || []).join(' · ')
              ),
              btn('Выключить', {
                icon: 'power',
                cls: 'danger',
                onClick: () =>
                  guard(async () => {
                    await api.post('/workspaces/deactivate');
                    z();
                  }),
              })
            )
          : null
      );
      clear(
        D,
        l.items.length
          ? l.items.map((j) => P(j, active === j.id))
          : h(
              'div',
              {
                class: 'card empty',
              },
              icon('layout-grid'),
              h('b', 'Пока пусто'),
              'Создайте пространство или возьмите шаблон ниже'
            )
      );
      clear(
        W,
        l.presets.map((j) =>
          h(
            'div',
            {
              class: 'card col ws-card',
              style: {
                '--c': j.color,
              },
            },
            h(
              'div',
              {
                class: 'row',
              },
              h(
                'div',
                {
                  class: 'icon-tile',
                  style: {
                    background: j.color + '22',
                    color: j.color,
                  },
                },
                icon(j.icon)
              ),
              h(
                'div',
                h('b', j.name),
                h(
                  'div',
                  {
                    class: 'small muted',
                  },
                  j.description
                )
              )
            ),
            h(
              'div',
              {
                class: 'tiny muted',
              },
              j.actions.map(describeAction).join(' · ')
            ),
            btn('Взять за основу', {
              icon: 'copy',
              cls: 'sm',
              onClick: () =>
                n({
                  ...structuredClone(j),
                  id: undefined,
                  name: j.name,
                }),
            })
          )
        )
      );
    }
    function P(S, j) {
      return h(
        'div',
        {
          class: ['card col ws-card', j && 'active'],
          style: {
            '--c': S.color,
          },
        },
        h(
          'div',
          {
            class: 'row',
          },
          h(
            'div',
            {
              class: 'icon-tile',
              style: {
                background: S.color + '22',
                color: S.color,
              },
            },
            icon(S.icon || 'layout-grid')
          ),
          h(
            'div',
            {
              class: 'grow',
              style: {
                minWidth: 0,
              },
            },
            h('b', S.name),
            h(
              'div',
              {
                class: 'small muted ellipsis',
              },
              S.description || S.actions.length + ' действий'
            )
          ),
          j
            ? h(
                'span',
                {
                  class: 'badge ok',
                },
                'активно'
              )
            : null
        ),
        h(
          'div',
          {
            class: 'col ws-actions',
          },
          S.actions.slice(0, 5).map((g) =>
            h(
              'div',
              {
                class: 'tiny dim ellipsis',
              },
              '• ',
              describeAction(g)
            )
          ),
          S.actions.length > 5
            ? h(
                'div',
                {
                  class: 'tiny muted',
                },
                'и ещё ' + (S.actions.length - 5)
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
          j
            ? btn('Выключить', {
                icon: 'power',
                onClick: () =>
                  guard(async () => {
                    await api.post('/workspaces/deactivate');
                    z();
                  }),
              })
            : btn('Включить', {
                icon: 'play',
                cls: 'primary',
                onClick: () =>
                  guard(async () => {
                    await api.post('/workspaces/' + S.id + '/activate');
                    z();
                  }),
              }),
          btn('', {
            icon: 'pencil',
            cls: 'ghost icon',
            title: 'Изменить',
            onClick: () => n(S),
          }),
          btn('', {
            icon: 'trash-2',
            cls: 'ghost icon danger',
            title: 'Удалить',
            onClick: async () => {
              if (
                await confirmDialog('Удалить «' + S.name + '»?', {
                  danger: true,
                })
              )
                guard(async () => {
                  await api.del('/workspaces/' + S.id);
                  z();
                });
            },
          })
        )
      );
    }
    function n(S) {
      const j = !S?.id;
      S = S
        ? structuredClone(S)
        : {
            name: 'Новый режим',
            icon: 'layout-grid',
            color: COLORS[0],
            description: '',
            actions: [],
            onDeactivate: [],
          };
      S.id ||= Math.random().toString(36).slice(2, 12);
      const g = input({
          value: S.name,
        }),
        m = input({
          value: S.description,
          placeholder: 'Короткое описание',
        });
      let icon2 = S.icon,
        color = S.color;
      const F = h('div', {
          class: 'row wrap',
        }),
        U = h('div', {
          class: 'row',
        }),
        f = () =>
          clear(
            F,
            ICONS.map((I) =>
              h(
                'button',
                {
                  class: ['btn icon sm', I === icon2 && 'active'],
                  onClick: () => {
                    icon2 = I;
                    f();
                  },
                },
                icon(I)
              )
            )
          ),
        i = () =>
          clear(
            U,
            COLORS.map((I) =>
              h('span', {
                class: 'swatch',
                style: {
                  background: I,
                  outline: I === color ? '2px solid var(--text)' : 'none',
                  outlineOffset: '2px',
                },
                onClick: () => {
                  color = I;
                  i();
                },
              })
            )
          );
      f();
      i();
      const s = actionsEditor(S.actions),
        M = actionsEditor(S.onDeactivate || []);
      modal({
        title: j ? 'Мастерская: новый режим' : 'Мастерская: ' + S.name,
        icon: 'wand-sparkles',
        wide: true,
        body: [
          h(
            'div',
            {
              class: 'grid c2',
            },
            field('Название', g),
            field('Описание', m)
          ),
          field('Иконка', F),
          field('Цвет', U),
          field('При включении (выполняются по порядку)', s),
          field('При выключении (программы с отметкой «закрывать» закроются автоматически)', M),
        ],
        actions: [
          {
            label: 'Отмена',
          },
          {
            label: 'Сохранить',
            primary: true,
            onClick: async () => {
              Object.assign(S, {
                name: g.value || 'Режим',
                description: m.value,
                icon: icon2,
                color: color,
                actions: s.get(),
                onDeactivate: M.get(),
              });
              await api.put('/workspaces/' + S.id, S);
              toast('Сохранено', S.name, 'success', null, 1500);
              z();
            },
          },
        ],
      });
    }
    api.on('workspace.changed', z);
    z();
  },
};
