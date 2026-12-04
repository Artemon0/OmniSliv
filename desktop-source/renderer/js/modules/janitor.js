import { api } from '../api.js';
import {
  h,
  clear,
  icon,
  btn,
  pageHead,
  guard,
  toast,
  modal,
  field,
  input,
  select,
  toggle,
  bytes,
  dateTime,
  relTime,
  confirmDialog,
  pickFolder,
} from '../ui.js';
const ACTIONS = [
    ['recycle', 'Удалять в корзину'],
    ['move', 'Перемещать в папку'],
    ['delete', 'Удалять навсегда'],
  ],
  INTERVALS = [
    [1, 'Каждый час'],
    [6, 'Каждые 6 часов'],
    [24, 'Раз в день'],
    [168, 'Раз в неделю'],
    [720, 'Раз в месяц'],
    [0, 'Только вручную'],
  ];
export default {
  async mount(root) {
    let l = {
      rules: [],
      downloads: '',
    };
    const D = h('div', {
        class: 'col',
      }),
      W = h('div', {
        class: 'col',
      });
    clear(
      root,
      pageHead(
        'sparkles',
        'Санитар папки «Загрузки»',
        'Автоматическая уборка по правилам: старые файлы — в корзину, установщики — в архив, сортировка по типам',
        [
          btn('Новое правило', {
            icon: 'plus',
            cls: 'primary',
            onClick: () => S(),
          }),
        ]
      ),
      h(
        'div',
        {
          class: 'jn-layout',
        },
        D,
        h(
          'div',
          {
            class: 'card',
          },
          h('h3', 'Журнал'),
          W
        )
      )
    );
    const J = (j) => {
      const g = [];
      if (j.extensions?.length) g.push(j.extensions.join(', '));
      else g.push('все файлы');
      if (j.namePattern) g.push('имя «' + j.namePattern + '»');
      if (j.olderThanDays) g.push('старше ' + j.olderThanDays + ' дн.');
      if (j.largerThanMb) g.push('больше ' + j.largerThanMb + ' МБ');
      const m =
        j.action === 'move'
          ? '→ ' + j.target
          : j.action === 'delete'
            ? '→ удалить навсегда'
            : '→ в корзину';
      return g.join(', ') + ' ' + m;
    };
    async function z() {
      l = await api.get('/janitor');
      clear(
        D,
        l.rules.length
          ? l.rules.map((g) =>
              h(
                'div',
                {
                  class: ['card', !g.enabled && 'off'],
                },
                h(
                  'div',
                  {
                    class: 'row',
                  },
                  toggle(g.enabled, (m) =>
                    guard(async () => {
                      await api.put('/janitor/' + g.id, {
                        ...g,
                        enabled: m,
                      });
                      z();
                    })
                  ),
                  h(
                    'b',
                    {
                      class: 'grow',
                    },
                    g.name
                  ),
                  h(
                    'span',
                    {
                      class: 'badge',
                    },
                    INTERVALS.find(([m]) => m === g.intervalHours)?.[1] ||
                      'каждые ' + g.intervalHours + ' ч'
                  )
                ),
                h(
                  'div',
                  {
                    class: 'small dim mt-s',
                  },
                  '' + (g.folder || l.downloads) + (g.recursive ? ' (с подпапками)' : '') + ': ' + J(g)
                ),
                h(
                  'div',
                  {
                    class: 'tiny muted',
                  },
                  g.lastRun ? 'Последний запуск: ' + relTime(g.lastRun) : 'Ещё не запускалось'
                ),
                h(
                  'div',
                  {
                    class: 'row mt-s',
                  },
                  btn('Предпросмотр', {
                    cls: 'sm',
                    icon: 'eye',
                    onClick: () => P(g),
                  }),
                  btn('Выполнить сейчас', {
                    cls: 'sm',
                    icon: 'play',
                    onClick: () => n(g),
                  }),
                  btn('Изменить', {
                    cls: 'sm ghost',
                    icon: 'pencil',
                    onClick: () => S(g),
                  }),
                  btn('', {
                    cls: 'sm ghost icon danger',
                    icon: 'trash-2',
                    onClick: async () => {
                      if (
                        await confirmDialog('Удалить правило «' + g.name + '»?', {
                          danger: true,
                        })
                      )
                        guard(async () => {
                          await api.del('/janitor/' + g.id);
                          z();
                        });
                    },
                  })
                )
              )
            )
          : h(
              'div',
              {
                class: 'card empty',
              },
              icon('sparkles'),
              'Правил нет'
            )
      );
      const j = await api.get('/janitor/log').catch(() => []);
      clear(
        W,
        j.length
          ? j.slice(0, 40).map((g) =>
              h(
                'div',
                {
                  class: 'small',
                },
                h(
                  'div',
                  h('b', g.rule),
                  ' — ' +
                    g.count +
                    ' файлов, ' +
                    bytes(g.bytes) +
                    (g.errors ? ', ошибок ' + g.errors : '')
                ),
                h(
                  'div',
                  {
                    class: 'tiny muted',
                  },
                  dateTime(+g.id)
                )
              )
            )
          : h(
              'div',
              {
                class: 'muted small',
              },
              'Пока пусто'
            )
      );
    }
    async function P(j) {
      const g = await guard(() => api.post('/janitor/' + j.id + '/preview'));
      if (!g) return;
      modal({
        title: 'Под правило «' + j.name + '» попадает файлов: ' + g.length,
        icon: 'eye',
        wide: true,
        body: g.length
          ? h(
              'table',
              {
                class: 'table',
              },
              h(
                'tbody',
                g.slice(0, 500).map((m) =>
                  h(
                    'tr',
                    h(
                      'td',
                      {
                        class: 'small',
                      },
                      m.name
                    ),
                    h(
                      'td',
                      {
                        class: 'num small',
                      },
                      bytes(m.size)
                    ),
                    h(
                      'td',
                      {
                        class: 'small muted',
                      },
                      dateTime(m.modified)
                    )
                  )
                )
              )
            )
          : h(
              'div',
              {
                class: 'muted',
              },
              'Ни один файл сейчас не подходит под условия.'
            ),
        actions: [
          {
            label: 'Закрыть',
          },
          g.length
            ? {
                label: 'Выполнить',
                primary: true,
                onClick: () => n(j, true),
              }
            : null,
        ].filter(Boolean),
      });
    }
    async function n(j, g = false) {
      if (!g && !(await confirmDialog('Выполнить правило «' + j.name + '» сейчас?'))) return;
      const m = await guard(() => api.post('/janitor/' + j.id + '/run'));
      m && (toast('Готово', 'Обработано файлов: ' + m.length, 'success'), z());
    }
    function S(j) {
      const g = !j;
      j = j
        ? structuredClone(j)
        : {
            id: Math.random().toString(36).slice(2, 12),
            name: 'Новое правило',
            enabled: true,
            folder: '',
            recursive: false,
            extensions: [],
            olderThanDays: 30,
            action: 'recycle',
            intervalHours: 24,
          };
      const m = input({
          value: j.name,
        }),
        x = input({
          value: j.folder,
          placeholder: l.downloads + ' (по умолчанию)',
          cls: 'grow',
        }),
        X = toggle(j.recursive),
        F = input({
          value: (j.extensions || []).join(', '),
          placeholder: '.exe, .msi, .zip (пусто — все файлы)',
        }),
        U = input({
          value: j.namePattern || '',
          placeholder: 'например: *screenshot*',
        }),
        f = input({
          type: 'number',
          value: j.olderThanDays ?? '',
          style: {
            width: '100px',
          },
        }),
        i = input({
          type: 'number',
          value: j.largerThanMb ?? '',
          style: {
            width: '100px',
          },
        }),
        s = select(ACTIONS, j.action),
        M = input({
          value: j.target || '',
          placeholder: l.downloads + '\\Архив\\{ext}',
          cls: 'grow',
        }),
        I = select(INTERVALS, j.intervalHours),
        element = h(
          'div',
          {
            class: 'col',
          },
          field(
            'Папка назначения',
            h(
              'div',
              {
                class: 'row',
              },
              M,
              btn('', {
                icon: 'folder-open',
                cls: 'icon',
                onClick: async () => {
                  const y = await pickFolder();
                  if (y) M.value = y;
                },
              })
            ),
            'Можно использовать {ext} — расширение, {yyyy-MM} — месяц изменения файла'
          )
        ),
        q = () => element.classList.toggle('hidden', s.value !== 'move');
      s.addEventListener('change', q);
      q();
      modal({
        title: g ? 'Новое правило' : 'Правило',
        icon: 'sparkles',
        wide: true,
        body: [
          field('Название', m),
          field(
            'Папка',
            h(
              'div',
              {
                class: 'row',
              },
              x,
              btn('', {
                icon: 'folder-open',
                cls: 'icon',
                onClick: async () => {
                  const y = await pickFolder();
                  if (y) x.value = y;
                },
              }),
              h(
                'label',
                {
                  class: 'row small nowrap',
                },
                X,
                'с подпапками'
              )
            )
          ),
          h(
            'div',
            {
              class: 'grid c2',
            },
            field('Расширения', F),
            field('Маска имени', U)
          ),
          h(
            'div',
            {
              class: 'row',
            },
            field('Старше, дней', f),
            field('Больше, МБ', i),
            h(
              'div',
              {
                class: 'grow',
              },
              field('Действие', s)
            ),
            field('Как часто', I)
          ),
          element,
          h(
            'div',
            {
              class: 'banner',
            },
            icon('shield-check'),
            'Незавершённые загрузки (.crdownload, .part, .tmp) и файлы в папке назначения никогда не трогаются.'
          ),
        ],
        actions: [
          {
            label: 'Отмена',
          },
          {
            label: 'Сохранить',
            primary: true,
            onClick: async () => {
              Object.assign(j, {
                name: m.value || 'Правило',
                folder: x.value.trim(),
                recursive: X.input.checked,
                extensions: F.value
                  .split(/[,\s]+/)
                  .filter(Boolean)
                  .map((y) => (y.startsWith('.') ? y : '.' + y).toLowerCase()),
                namePattern: U.value.trim() || null,
                olderThanDays: +f.value || null,
                largerThanMb: +i.value || null,
                action: s.value,
                target: M.value.trim() || null,
                intervalHours: +I.value,
              });
              if (j.action === 'move' && !j.target) throw new Error('Укажите папку назначения');
              await api.put('/janitor/' + j.id, j);
              z();
            },
          },
        ],
      });
    }
    api.on('janitor.changed', z);
    z();
  },
};
