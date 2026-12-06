import { api } from '../api.js';
import {
  h,
  clear,
  icon,
  btn,
  bytes,
  pct,
  speed,
  sparkline,
  progress,
  duration,
  guard,
  toast,
} from '../ui.js';
import { timeline } from '../chart-hover.js';
import { weatherChip } from '../weather-core.js';
let unsub = [],
  tick;
export default {
  async mount(root, { navigate: navigate }) {
    const dashHelloElement = h('div', {
        class: 'dash-hello',
      }),
      W = weatherChip(() => navigate('weather')),
      J = h('div', {
        class: 'grid c4',
      }),
      z = h('div', {
        class: 'col',
      }),
      P = h('div', {
        class: 'col',
      }),
      n = h('div', {
        class: 'col',
      }),
      S = h('div', {
        class: 'row wrap',
      }),
      j = {
        cpu: timeline(),
        mem: timeline(),
        gpu: timeline(),
        disk: timeline(),
      };
    let g = null;
    const m = (u, q, y, H) =>
        h(
          'div',
          {
            class: 'card hover dash-action',
            onClick: H,
          },
          h(
            'div',
            {
              class: 'icon-tile',
            },
            icon(u)
          ),
          h(
            'div',
            h('b', q),
            h(
              'div',
              {
                class: 'small muted',
              },
              y
            )
          )
        ),
      autoSElement = h(
        'div',
        {
          class: 'grid auto-s',
        },
        m('timer', 'Помодоро 25 мин', 'Таймер с сигналом', () =>
          guard(
            () =>
              api.post('/timers/quick', {
                spec: '25m',
                label: 'Помодоро',
              }),
            'Таймер запущен'
          )
        ),
        m('coffee', 'Не спать', 'Переключить режим', () =>
          guard(async () =>
            toast(
              (await api.post('/awake/toggle')).enabled ? 'Компьютер не уснёт' : 'Режим выключен',
              '',
              'success'
            )
          )
        ),
        m('pipette', 'Пипетка', 'Цвет с экрана', () => window.omni.invoke('overlay:open', 'picker')),
        m('highlighter', 'Маркер', 'Рисовать поверх экрана', () =>
          window.omni.invoke('overlay:open', 'marker')
        ),
        m('rocket', 'Game Booster', 'Игры через ваш сервер', () => navigate('booster')),
        m('notebook-pen', 'Новая заметка', 'Быстрая запись', () =>
          navigate('notes', {
            create: true,
          })
        ),
        m('bot', 'Спросить ИИ', 'Чат с ассистентом', () => navigate('ai')),
        m('scan-search', 'Найти дубликаты', 'Освободить место', () => navigate('scanner'))
      ),
      X = (u, q, y, H) =>
        h(
          'div',
          {
            class: 'card',
          },
          h(
            'div',
            {
              class: 'card-head',
            },
            icon(q),
            h('h3', u),
            H
              ? h(
                  'div',
                  {
                    class: 'actions',
                  },
                  H
                )
              : null
          ),
          y
        );
    clear(
      root,
      dashHelloElement,
      h(
        'h2',
        {
          class: 'mt',
        },
        'Система'
      ),
      J,
      h(
        'h2',
        {
          class: 'mt',
        },
        'Быстрые действия'
      ),
      autoSElement,
      h(
        'div',
        {
          class: 'grid c3 mt',
        },
        X(
          'Таймеры',
          'alarm-clock',
          z,
          btn('', {
            icon: 'arrow-right',
            cls: 'sm ghost icon',
            onClick: () => navigate('clock'),
          })
        ),
        X(
          'Ближайшие события',
          'calendar-days',
          P,
          btn('', {
            icon: 'arrow-right',
            cls: 'sm ghost icon',
            onClick: () => navigate('calendar'),
          })
        ),
        X(
          'Последние заметки',
          'notebook-pen',
          n,
          btn('', {
            icon: 'arrow-right',
            cls: 'sm ghost icon',
            onClick: () => navigate('notes'),
          })
        )
      ),
      h(
        'h2',
        {
          class: 'mt',
        },
        'Рабочие пространства'
      ),
      S
    );
    const timeLabel = h('div', { class: 'dash-time' });
    const dateLabel = h('div', { class: 'dim' });
    const greeting = h('div', { class: 'dash-greet' });
    dashHelloElement.append(h('div', timeLabel, dateLabel), W, greeting);
    let displayedMinute;
    const updateClock = (date) => {
      const localMinute = Math.floor(date.getTime() / 60000) - date.getTimezoneOffset();
      if (localMinute === displayedMinute) return;
      displayedMinute = localMinute;
      timeLabel.textContent = date.toLocaleTimeString('ru-RU', { hour: '2-digit', minute: '2-digit' });
      const dateText = date.toLocaleDateString('ru-RU', {
        weekday: 'long',
        day: 'numeric',
        month: 'long',
        year: 'numeric',
      });
      if (dateLabel.textContent !== dateText) dateLabel.textContent = dateText;
      const hour = date.getHours();
      const greetingText = hour < 6 ? 'Доброй ночи' : hour < 12 ? 'Доброе утро' : hour < 18 ? 'Добрый день' : 'Добрый вечер';
      if (greeting.textContent !== greetingText) greeting.textContent = greetingText;
    };
    const U = (u, q, y, H, c, Q, r, K = []) =>
        h(
          'div',
          {
            class: 'card stat',
          },
          h(
            'div',
            {
              class: 'row between',
            },
            h(
              'div',
              {
                class: 'label',
              },
              u
            ),
            h(
              'div',
              {
                class: 'small muted',
              },
              y
            )
          ),
          h(
            'div',
            {
              class: 'value',
            },
            q
          ),
          sparkline(H.col(0), {
            max: 100,
            color: c,
            times: H.t,
            label: r,
            fmt: pct,
            pp: true,
            series: K.map(([Z, Y, G]) => ({
              label: Z,
              raw: H.col(Y),
              plot: false,
              fmt: G,
            })),
          }),
          Q !== undefined ? progress(Q) : null
        ),
      f = (u) => {
        if (!u) return;
        const q = u.gpu?.[0],
          y = u.disks.find((Q) => Q.name === 'C:') || u.disks[0],
          H = u.net.reduce((Q, r) => Q + r.rxBps, 0),
          c = u.net.reduce((Q, r) => Q + r.txBps, 0);
        if (u !== g) {
          g = u;
          const Q = Date.now();
          j.cpu.push([u.cpu.total, u.cpu.mhz || null], Q);
          j.mem.push([u.mem.load, u.mem.used], Q);
          j.gpu.push([q?.util || 0, q ? q.dedicatedUsed : null], Q);
          j.disk.push([y?.busy || 0, y?.readBps ?? null, y?.writeBps ?? null, H, c], Q);
        }
        clear(
          J,
          U(
            'Процессор',
            pct(u.cpu.total),
            u.cpu.mhz ? (u.cpu.mhz / 1000).toFixed(2) + ' ГГц' : '',
            j.cpu,
            'var(--accent)',
            undefined,
            'Загрузка',
            u.cpu.mhz ? [['Частота', 1, (r) => (r / 1000).toFixed(2) + ' ГГц']] : []
          ),
          U(
            'Память',
            pct(u.mem.load),
            bytes(u.mem.used) + ' / ' + bytes(u.mem.total),
            j.mem,
            '#22c55e',
            undefined,
            'Загрузка',
            [['Используется', 1, bytes]]
          ),
          U(
            'Видеокарта',
            q ? pct(q.util) : '—',
            q ? bytes(q.dedicatedUsed) + ' VRAM' : 'нет данных',
            j.gpu,
            '#f59e0b',
            undefined,
            'Загрузка',
            q ? [['Видеопамять', 1, bytes]] : []
          ),
          y
            ? U(
                'Диск ' + y.name,
                bytes(y.free) + ' своб.',
                '↓' + bytes(H) + '/с ↑' + bytes(c) + '/с',
                j.disk,
                '#38bdf8',
                100 - (y.free / y.total) * 100,
                'Активность диска',
                [
                  ['Чтение', 1, speed],
                  ['Запись', 2, speed],
                  ['Сеть ↓', 3, speed],
                  ['Сеть ↑', 4, speed],
                ]
              )
            : null
        );
      },
      i = (u) => {
        const q = (u || []).filter((y) => y.state === 'running' || y.state === 'paused');
        if (!q.length)
          return clear(
            z,
            h(
              'div',
              {
                class: 'muted small',
              },
              'Нет активных таймеров'
            ),
            btn('Запустить 25 мин', {
              cls: 'sm',
              icon: 'play',
              onClick: () =>
                api.post('/timers/quick', {
                  spec: '25m',
                  label: 'Помодоро',
                }),
            })
          );
        clear(
          z,
          q.slice(0, 5).map((y) => {
            const H = y.state === 'running' ? y.endsAt - Date.now() : y.remainingMs;
            return h(
              'div',
              {
                class: 'row between',
              },
              h(
                'span',
                {
                  class: 'ellipsis',
                },
                y.label
              ),
              h(
                'b',
                {
                  class: 'mono',
                  dataset: {
                    ends: y.state === 'running' ? y.endsAt : '',
                  },
                },
                duration(H)
              )
            );
          })
        );
      },
      s = async () => {
        const u = await api.store.list('events').catch(() => []),
          date = new Date(),
          y = u
            .map((H) => ({
              ...H,
              d: new Date(H.start),
            }))
            .filter(
              (H) =>
                H.d >= new Date(date.getFullYear(), date.getMonth(), date.getDate()) &&
                H.d - date < 14 * 86400000
            )
            .sort((left, right) => left.d - right.d)
            .slice(0, 5);
        clear(
          P,
          y.length
            ? y.map((H) =>
                h(
                  'div',
                  {
                    class: 'row',
                  },
                  h('span', {
                    class: 'color-dot',
                    style: {
                      background: H.color || 'var(--accent)',
                    },
                  }),
                  h(
                    'span',
                    {
                      class: 'grow ellipsis',
                    },
                    H.title
                  ),
                  h(
                    'span',
                    {
                      class: 'small muted nowrap',
                    },
                    H.d.toLocaleDateString('ru-RU', {
                      day: 'numeric',
                      month: 'short',
                    }) +
                      (H.allDay
                        ? ''
                        : ' ' +
                          H.d.toLocaleTimeString('ru-RU', {
                            hour: '2-digit',
                            minute: '2-digit',
                          }))
                  )
                )
              )
            : h(
                'div',
                {
                  class: 'muted small',
                },
                'На ближайшие две недели событий нет'
              )
        );
      },
      M = async () => {
        const u = (await api.store.list('notes').catch(() => []))
          .sort((left, right) => right.updatedAt - left.updatedAt)
          .slice(0, 5);
        clear(
          n,
          u.length
            ? u.map((q) =>
                h(
                  'div',
                  {
                    class: 'row dash-link',
                    onClick: () =>
                      navigate('notes', {
                        id: q.id,
                      }),
                  },
                  icon('file-text', 14),
                  h(
                    'span',
                    {
                      class: 'ellipsis grow',
                    },
                    q.title || 'Без названия'
                  )
                )
              )
            : h(
                'div',
                {
                  class: 'muted small',
                },
                'Заметок пока нет'
              )
        );
      },
      I = async () => {
        const u = await api.get('/workspaces').catch(() => ({
          items: [],
          state: {},
        }));
        clear(
          S,
          u.items.length
            ? u.items.map((q) =>
                h(
                  'button',
                  {
                    class: ['btn', u.state.active === q.id && 'active'],
                    onClick: () =>
                      guard(() =>
                        api.post(
                          u.state.active === q.id
                            ? '/workspaces/deactivate'
                            : '/workspaces/' + q.id + '/activate'
                        )
                      ),
                  },
                  h('span', {
                    class: 'color-dot',
                    style: {
                      background: q.color,
                    },
                  }),
                  q.name
                )
              )
            : btn('Создать в мастерской', {
                icon: 'plus',
                onClick: () => navigate('workspaces'),
              })
        );
      };
    updateClock(new Date());
    tick = setInterval(() => {
      const now = new Date();
      updateClock(now);
      for (const label of z.querySelectorAll('[data-ends]')) {
        if (!label.dataset.ends) continue;
        const text = duration(Number(label.dataset.ends) - now.getTime());
        if (label.textContent !== text) label.textContent = text;
      }
    }, 1000);
    unsub.push(api.on('sys.stats', f));
    unsub.push(api.on('timers.changed', i));
    unsub.push(api.on('workspace.changed', I));
    api
      .get('/sys/stats')
      .then(f)
      .catch(() => {});
    api
      .get('/timers')
      .then(i)
      .catch(() => {});
    s();
    M();
    I();
    this.refresh = () => {
      s();
      M();
      I();
      W.refresh();
    };
  },
  show() {
    this.refresh?.();
  },
};
