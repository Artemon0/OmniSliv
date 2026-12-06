import { api, settings } from '../api.js';
import {
  h,
  clear,
  icon,
  btn,
  pageHead,
  tabs,
  duration,
  guard,
  modal,
  field,
  input,
  confirmDialog,
  toast,
  toggle,
} from '../ui.js';
import { actionsEditor, describeAction } from '../actions.js';
import { worldTab, mapTab } from './clock-world.js';
import { widgetsTab, openClockWidget } from './clock-widgets.js';
import { LOOK_DEFAULTS } from '../clock-face.js';
const DAYS = ['Вс', 'Пн', 'Вт', 'Ср', 'Чт', 'Пт', 'Сб'];
let tab = 'world',
  raf;
const stopLoop = () => {
  if (raf?.r) cancelAnimationFrame(raf.r);
  if (raf?.t) clearTimeout(raf.t);
  raf = null;
};
export default {
  async mount(root) {
    const l = h('div');
    let D = [],
      W = [],
      J = {
        now: Date.now(),
        items: [],
      },
      z = 0;
    const P = (r, K) =>
        window.omni
          .invoke('widget:open', r, {
            id: K,
            look: {
              ...LOOK_DEFAULTS,
            },
          })
          .then(() =>
            toast(
              'Виджет на рабочем столе',
              'Перетащите к краю экрана — прилипнет. Вид — во вкладке «Виджеты».',
              'success'
            )
          ),
      n = tabs(
        [
          ['world', 'Мировое время', 'globe'],
          ['map', 'Карта', 'map'],
          ['timers', 'Таймеры', 'timer'],
          ['alarms', 'Будильники', 'alarm-clock'],
          ['stopwatch', 'Секундомеры', 'watch'],
          ['widgets', 'Виджеты', 'app-window'],
        ],
        tab,
        (r) => {
          tab = r;
          y();
        }
      );
    clear(
      root,
      pageHead(
        'clock',
        'Умные часы',
        'Время в любом городе мира и карта часовых поясов; таймеры, будильники и секундомеры с действиями; настраиваемые виджеты поверх всех окон.',
        [
          btn('Часы на рабочий стол', {
            icon: 'app-window',
            cls: 'sm',
            onClick: () => openClockWidget({}),
          }),
          btn('Отменить выключение ПК', {
            icon: 'ban',
            cls: 'sm',
            onClick: () =>
              guard(
                () =>
                  api.post('/actions/run', {
                    action: {
                      type: 'cancelShutdown',
                    },
                  }),
                'Запланированное выключение отменено'
              ),
          }),
        ]
      ),
      n,
      l
    );
    this.setTab = (r) => {
      tab = r;
      n.set(r);
      y();
    };
    const S = ['1m', '3m', '5m', '10m', '15m', '25m', '45m', '1h'];
    function j(r) {
      const K = !r;
      r = r
        ? structuredClone(r)
        : {
            id: crypto.randomUUID().slice(0, 16).replace(/-/g, ''),
            label: 'Таймер',
            durationMs: 5 * 60000,
            state: 'idle',
            repeat: false,
            actions: [],
          };
      const Z = input({
          type: 'number',
          value: Math.floor(r.durationMs / 3600000),
          min: 0,
          style: {
            width: '80px',
          },
        }),
        Y = input({
          type: 'number',
          value: Math.floor((r.durationMs % 3600000) / 60000),
          min: 0,
          max: 59,
          style: {
            width: '80px',
          },
        }),
        G = input({
          type: 'number',
          value: Math.floor((r.durationMs % 60000) / 1000),
          min: 0,
          max: 59,
          style: {
            width: '80px',
          },
        }),
        A = input({
          value: r.label,
        }),
        v = toggle(r.repeat),
        V = actionsEditor(r.actions);
      modal({
        title: K ? 'Новый таймер' : 'Таймер',
        icon: 'timer',
        wide: true,
        body: [
          field('Название', A),
          field(
            'Длительность',
            h(
              'div',
              {
                class: 'row',
              },
              Z,
              'ч',
              Y,
              'мин',
              G,
              'сек'
            )
          ),
          h(
            'label',
            {
              class: 'row',
            },
            v,
            'Повторять по кругу'
          ),
          field('Действия по окончании', V),
        ],
        actions: [
          {
            label: 'Отмена',
          },
          {
            label: K ? 'Создать и запустить' : 'Сохранить',
            primary: true,
            onClick: async () => {
              r.label = A.value || 'Таймер';
              r.durationMs = ((+Z.value || 0) * 3600 + (+Y.value || 0) * 60 + (+G.value || 0)) * 1000;
              r.repeat = v.input.checked;
              r.actions = V.get();
              if (r.durationMs <= 0) throw new Error('Укажите длительность');
              await api.put('/timers/' + r.id, r);
              if (K) await api.post('/timers/' + r.id + '/start');
            },
          },
        ],
      });
    }
    const g = (r) =>
      h('div', {
        class: 'tm-ring',
        style: {
          '--p': Math.round(r * 100),
        },
      });
    function m() {
      if (tab !== 'timers') return;
      clear(
        l,
        h(
          'div',
          {
            class: 'row wrap mb',
          },
          h(
            'span',
            {
              class: 'muted small',
            },
            'Быстрый старт:'
          ),
          S.map((r) =>
            btn(r.replace('m', ' мин').replace('1h', '1 ч'), {
              cls: 'sm',
              onClick: () =>
                guard(() =>
                  api.post('/timers/quick', {
                    spec: r,
                    label: null,
                  })
                ),
            })
          ),
          h('div', {
            class: 'grow',
          }),
          btn('Новый таймер', {
            icon: 'plus',
            cls: 'primary',
            onClick: () => j(),
          })
        ),
        D.length
          ? h(
              'div',
              {
                class: 'grid auto',
              },
              D.map((r) => {
                const K =
                    r.state === 'running'
                      ? r.endsAt - Date.now()
                      : r.state === 'idle'
                        ? r.durationMs
                        : r.remainingMs,
                  Z = r.durationMs ? 1 - K / r.durationMs : 0;
                return h(
                  'div',
                  {
                    class: ['card tm-card', r.state],
                  },
                  h(
                    'div',
                    {
                      class: 'row between',
                    },
                    h(
                      'b',
                      {
                        class: 'ellipsis',
                      },
                      r.label
                    ),
                    h(
                      'div',
                      {
                        class: 'row',
                      },
                      r.repeat
                        ? h(
                            'span',
                            {
                              class: 'badge',
                            },
                            icon('repeat', 11),
                            'повтор'
                          )
                        : null,
                      btn('', {
                        icon: 'app-window',
                        cls: 'sm ghost icon',
                        title: 'На рабочий стол',
                        onClick: () => P('timer', r.id),
                      }),
                      btn('', {
                        icon: 'pencil',
                        cls: 'sm ghost icon',
                        onClick: () => j(r),
                      }),
                      btn('', {
                        icon: 'trash-2',
                        cls: 'sm ghost icon danger',
                        onClick: () => guard(() => api.del('/timers/' + r.id)),
                      })
                    )
                  ),
                  h(
                    'div',
                    {
                      class: 'tm-mid',
                    },
                    g(Math.max(0, Math.min(1, Z))),
                    h(
                      'div',
                      {
                        class: 'tm-time mono',
                        dataset: {
                          ends: r.state === 'running' ? r.endsAt : '',
                        },
                      },
                      duration(Math.max(0, K))
                    )
                  ),
                  r.actions?.length
                    ? h(
                        'div',
                        {
                          class: 'tiny muted ellipsis',
                        },
                        '→ ',
                        r.actions.map(describeAction).join(', ')
                      )
                    : null,
                  h(
                    'div',
                    {
                      class: 'row',
                    },
                    r.state === 'running'
                      ? btn('Пауза', {
                          icon: 'pause',
                          cls: 'sm',
                          onClick: () => x(r, 'pause'),
                        })
                      : btn(r.state === 'paused' ? 'Продолжить' : 'Старт', {
                          icon: 'play',
                          cls: 'sm primary',
                          onClick: () => x(r, 'start'),
                        }),
                    btn('+1 мин', {
                      cls: 'sm',
                      onClick: () => x(r, 'add1m'),
                    }),
                    btn('Сброс', {
                      icon: 'rotate-ccw',
                      cls: 'sm ghost',
                      onClick: () => x(r, 'reset'),
                    })
                  )
                );
              })
            )
          : h(
              'div',
              {
                class: 'card',
              },
              h(
                'div',
                {
                  class: 'empty',
                },
                icon('timer'),
                h('b', 'Таймеров пока нет'),
                'Запустите быстрый таймер или создайте свой с действиями.'
              )
            )
      );
    }
    const x = (r, K) => guard(() => api.post('/timers/' + r.id + '/' + K));
    function X(r) {
      const K = !r;
      r = r
        ? structuredClone(r)
        : {
            id: crypto.randomUUID().replace(/-/g, '').slice(0, 16),
            label: 'Будильник',
            time: '08:00',
            days: [1, 2, 3, 4, 5],
            enabled: true,
            actions: [],
          };
      const Z = input({
          type: 'time',
          value: r.time,
          style: {
            width: '140px',
            fontSize: '18px',
            height: '40px',
          },
        }),
        Y = input({
          value: r.label,
        }),
        G = new Set(r.days),
        A = h('div', {
          class: 'row',
        }),
        v = () =>
          clear(
            A,
            [1, 2, 3, 4, 5, 6, 0].map((C) =>
              h(
                'span',
                {
                  class: ['chip', G.has(C) && 'active'],
                  onClick: () => {
                    G.has(C) ? G.delete(C) : G.add(C);
                    v();
                  },
                },
                DAYS[C]
              )
            ),
            h(
              'span',
              {
                class: 'muted small',
              },
              G.size ? '' : 'однократно'
            )
          );
      v();
      const V = actionsEditor(r.actions);
      modal({
        title: K ? 'Новый будильник' : 'Будильник',
        icon: 'alarm-clock',
        wide: true,
        body: [
          h(
            'div',
            {
              class: 'row',
            },
            field('Время', Z),
            h(
              'div',
              {
                class: 'grow',
              },
              field('Название', Y)
            )
          ),
          field('Дни недели', A),
          field('Действия (например: запустить программу, открыть сайт, выключить ПК)', V),
        ],
        actions: [
          {
            label: 'Отмена',
          },
          {
            label: 'Сохранить',
            primary: true,
            onClick: async () => {
              r.time = Z.value;
              r.label = Y.value || 'Будильник';
              r.days = [...G];
              r.actions = V.get();
              r.enabled = true;
              await api.put('/alarms/' + r.id, r);
            },
          },
        ],
      });
    }
    function F() {
      if (tab !== 'alarms') return;
      clear(
        l,
        h(
          'div',
          {
            class: 'row mb',
          },
          h(
            'div',
            {
              class: 'grow muted small',
            },
            'Будильники срабатывают, пока OmniSliv запущен (в том числе свёрнутым в трей).'
          ),
          btn('Новый будильник', {
            icon: 'plus',
            cls: 'primary',
            onClick: () => X(),
          })
        ),
        W.length
          ? h(
              'div',
              {
                class: 'grid auto',
              },
              W.map((r) =>
                h(
                  'div',
                  {
                    class: ['card', !r.enabled && 'off'],
                  },
                  h(
                    'div',
                    {
                      class: 'row between',
                    },
                    h(
                      'div',
                      {
                        class: 'al-time',
                      },
                      r.time
                    ),
                    toggle(r.enabled, (K) =>
                      guard(() =>
                        api.put('/alarms/' + r.id, {
                          ...r,
                          enabled: K,
                        })
                      )
                    )
                  ),
                  h('b', r.label),
                  h(
                    'div',
                    {
                      class: 'small muted',
                    },
                    r.days.length
                      ? r.days.length === 7
                        ? 'Каждый день'
                        : [1, 2, 3, 4, 5, 6, 0]
                            .filter((K) => r.days.includes(K))
                            .map((K) => DAYS[K])
                            .join(', ')
                      : 'Однократно'
                  ),
                  r.actions?.length
                    ? h(
                        'div',
                        {
                          class: 'tiny muted ellipsis mt-s',
                        },
                        '→ ',
                        r.actions.map(describeAction).join(', ')
                      )
                    : null,
                  h(
                    'div',
                    {
                      class: 'row mt-s',
                    },
                    btn('Изменить', {
                      cls: 'sm',
                      icon: 'pencil',
                      onClick: () => X(r),
                    }),
                    btn('', {
                      icon: 'trash-2',
                      cls: 'sm ghost icon danger',
                      onClick: async () =>
                        (await confirmDialog('Удалить будильник «' + r.label + '»?', {
                          danger: true,
                        })) && guard(() => api.del('/alarms/' + r.id)),
                    })
                  )
                )
              )
            )
          : h(
              'div',
              {
                class: 'card',
              },
              h(
                'div',
                {
                  class: 'empty',
                },
                icon('alarm-clock'),
                h('b', 'Будильников нет')
              )
            )
      );
    }
    const U = (r) => r.accumulatedMs + (r.running && r.startedAt ? Date.now() + z - r.startedAt : 0);
    function f(r) {
      r = structuredClone(r);
      const K = h('div', {
          class: 'col',
        }),
        Z = r.triggers.map((G) => ({
          ...G,
        })),
        Y = () =>
          clear(
            K,
            Z.map((G, A) => {
              const v = input({
                  value: duration(G.atMs),
                  placeholder: '05:00',
                  style: {
                    width: '110px',
                  },
                  onInput: (a) => {
                    const d = a.split(':').map(Number);
                    G.atMs =
                      (d.length === 3
                        ? d[0] * 3600 + d[1] * 60 + d[2]
                        : d.length === 2
                          ? d[0] * 60 + d[1]
                          : d[0] * 60) * 1000;
                  },
                }),
                V = actionsEditor(G.actions, {
                  compact: true,
                });
              G.get = () => V.get();
              return h(
                'div',
                {
                  class: 'card tight col',
                },
                h(
                  'div',
                  {
                    class: 'row',
                  },
                  'Когда секундомер достигнет',
                  v,
                  h('div', {
                    class: 'grow',
                  }),
                  btn('', {
                    icon: 'trash-2',
                    cls: 'sm ghost icon danger',
                    onClick: () => {
                      Z.splice(A, 1);
                      Y();
                    },
                  })
                ),
                V
              );
            }),
            btn('Добавить триггер', {
              icon: 'plus',
              cls: 'sm',
              onClick: () => {
                Z.push({
                  atMs: 300000,
                  actions: [
                    {
                      type: 'notify',
                      value: '5 минут прошло',
                    },
                  ],
                });
                Y();
              },
            })
          );
      Y();
      modal({
        title: 'Действия секундомера «' + r.label + '»',
        icon: 'zap',
        wide: true,
        body: K,
        actions: [
          {
            label: 'Отмена',
          },
          {
            label: 'Сохранить',
            primary: true,
            onClick: async () => {
              r.triggers = Z.map((G) => ({
                atMs: G.atMs,
                fired: false,
                actions: G.get ? G.get() : G.actions,
              }));
              await api.put('/stopwatches/' + r.id, r);
            },
          },
        ],
      });
    }
    function i() {
      if (tab !== 'stopwatch') return;
      clear(
        l,
        h(
          'div',
          {
            class: 'row mb',
          },
          h('div', {
            class: 'grow',
          }),
          btn('Новый секундомер', {
            icon: 'plus',
            cls: 'primary',
            onClick: async () => {
              const r = crypto.randomUUID().replace(/-/g, '').slice(0, 16);
              await guard(() =>
                api.put('/stopwatches/' + r, {
                  id: r,
                  label: 'Секундомер ' + (J.items.length + 1),
                  triggers: [],
                })
              );
            },
          })
        ),
        J.items.length
          ? h(
              'div',
              {
                class: 'grid c2',
              },
              J.items.map((r) =>
                h(
                  'div',
                  {
                    class: 'card',
                  },
                  h(
                    'div',
                    {
                      class: 'row between',
                    },
                    h('b', r.label),
                    h(
                      'div',
                      {
                        class: 'row',
                      },
                      btn('', {
                        icon: 'app-window',
                        cls: 'sm ghost icon',
                        title: 'На рабочий стол',
                        onClick: () => P('stopwatch', r.id),
                      }),
                      btn('Действия', {
                        icon: 'zap',
                        cls: 'sm ghost',
                        onClick: () => f(r),
                      }),
                      btn('', {
                        icon: 'trash-2',
                        cls: 'sm ghost icon danger',
                        onClick: () => guard(() => api.del('/stopwatches/' + r.id)),
                      })
                    )
                  ),
                  h(
                    'div',
                    {
                      class: 'sw-time mono',
                      dataset: {
                        sw: r.id,
                      },
                    },
                    duration(U(r), true)
                  ),
                  h(
                    'div',
                    {
                      class: 'row',
                    },
                    r.running
                      ? btn('Стоп', {
                          icon: 'pause',
                          cls: 'primary',
                          onClick: () => s(r, 'stop'),
                        })
                      : btn('Старт', {
                          icon: 'play',
                          cls: 'primary',
                          onClick: () => s(r, 'start'),
                        }),
                    btn('Круг', {
                      icon: 'flag',
                      onClick: () => s(r, 'lap'),
                      disabled: !r.running,
                    }),
                    btn('Сброс', {
                      icon: 'rotate-ccw',
                      cls: 'ghost',
                      onClick: () => s(r, 'reset'),
                    })
                  ),
                  r.triggers?.length
                    ? h(
                        'div',
                        {
                          class: 'tiny muted mt-s',
                        },
                        r.triggers
                          .map(
                            (K) =>
                              duration(K.atMs) +
                              ' → ' +
                              K.actions.map(describeAction).join(', ') +
                              (K.fired ? ' ✓' : '')
                          )
                          .join(' · ')
                      )
                    : null,
                  r.laps.length
                    ? h(
                        'div',
                        {
                          class: 'sw-laps mt-s',
                        },
                        [...r.laps].reverse().map((K, Z, Y) => {
                          const G = Y.length - Z,
                            A = r.laps[G - 2] || 0;
                          return h(
                            'div',
                            {
                              class: 'row between small',
                            },
                            h(
                              'span',
                              {
                                class: 'muted',
                              },
                              'Круг ' + G
                            ),
                            h(
                              'span',
                              {
                                class: 'mono',
                              },
                              '+' + duration(K - A, true)
                            ),
                            h(
                              'span',
                              {
                                class: 'mono',
                              },
                              duration(K, true)
                            )
                          );
                        })
                      )
                    : null
                )
              )
            )
          : h(
              'div',
              {
                class: 'card',
              },
              h(
                'div',
                {
                  class: 'empty',
                },
                icon('watch'),
                h('b', 'Секундомеров нет'),
                'Создайте секундомер — можно добавить действия на заданное время.'
              )
            )
      );
    }
    const s = (r, K) => guard(() => api.post('/stopwatches/' + r.id + '/' + K)),
      M = {},
      I = {};
    function u(r, K) {
      I[r] ||= h('div');
      M[r] ||= K(I[r]);
      clear(l, I[r]);
      if (r === 'world') M.world.redraw();
      if (r === 'widgets') M.widgets.reload();
    }
    const q = (r, K) => (r === 'clock' ? openClockWidget(K) : P(r, K?.id));
    function y() {
      if (tab === 'timers') m();
      else {
        if (tab === 'alarms') F();
        else {
          if (tab === 'stopwatch') i();
          else {
            if (tab === 'world')
              u('world', (r) =>
                worldTab(r, {
                  openWidget: q,
                })
              );
            else {
              if (tab === 'map') u('map', (r) => mapTab(r));
              else {
                if (tab === 'widgets') u('widgets', (r) => widgetsTab(r));
              }
            }
          }
        }
      }
    }
    let H = 0;
    const c = () => {
        for (const K of l.querySelectorAll('.tm-time[data-ends]'))
          if (K.dataset.ends) {
            const Z = Math.max(0, Number(K.dataset.ends) - Date.now()),
              Y = duration(Z);
            if (K.textContent !== Y) K.textContent = Y;
            const G = K.closest('.tm-card'),
              A = D.find((v) => String(v.endsAt) === K.dataset.ends);
            if (A && G)
              G.querySelector('.tm-ring')?.style.setProperty(
                '--p',
                Math.round((1 - Z / A.durationMs) * 100)
              );
          }
        for (const v of l.querySelectorAll('[data-sw]')) {
          const V = J.items.find((d) => d.id === v.dataset.sw);
          if (!V) continue;
          const a = duration(U(V), true);
          if (v.textContent !== a) v.textContent = a;
        }
        const r = Math.floor(Date.now() / 1000);
        r !== H && ((H = r), M[tab]?.tick?.());
        Q();
      },
      Q = () => {
        stopLoop();
        if (tab === 'stopwatch' && J.items?.some((r) => r.running))
          raf = {
            r: requestAnimationFrame(c),
          };
        else
          raf = {
            t: setTimeout(c, 250),
          };
      };
    api.on('timers.changed', (r) => {
      D = r;
      m();
    });
    api.on('alarms.changed', (r) => {
      W = r;
      F();
    });
    api.on('stopwatches.changed', (r) => {
      J = r;
      z = r.now - Date.now();
      i();
    });
    [D, W, J] = await Promise.all([api.get('/timers'), api.get('/alarms'), api.get('/stopwatches')]);
    z = J.now - Date.now();
    y();
    this.loop = c;
    this.views = M;
    c();
  },
  show(o = {}) {
    stopLoop();
    this.loop?.();
    if (o.tab) this.setTab?.(o.tab);
    if (o.widget) setTimeout(() => this.views?.widgets?.select(o.widget), 50);
    if (o.country) setTimeout(() => this.views?.map?.open(o.country), 1200);
  },
  hide() {
    stopLoop();
  },
};
