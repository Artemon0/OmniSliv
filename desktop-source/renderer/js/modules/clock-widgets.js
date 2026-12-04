import { api } from '../api.js';
import {
  h,
  clear,
  icon,
  btn,
  iconBtn,
  select,
  toggle,
  seg,
  input,
  empty,
  debounce,
  toast,
} from '../ui.js';
import { clockFace, applyLook, CLOCK_DEFAULTS, LOOK_DEFAULTS } from '../clock-face.js';
import { LOCAL_TZ, zoneCity } from '../geo.js';
import { myClocks } from './clock-world.js';
const TYPES = {
  clock: ['Часы', 'clock'],
  timer: ['Таймер', 'timer'],
  stopwatch: ['Секундомер', 'watch'],
};
export const PRESETS = [
  [
    'Тёмное стекло',
    {
      bg: '#12141b',
      bgOpacity: 0.78,
      color: '#f2f4fa',
      accent: '#7c5cff',
      border: true,
      shadow: true,
      radius: 16,
    },
  ],
  [
    'Светлый',
    {
      bg: '#ffffff',
      bgOpacity: 0.92,
      color: '#1b1e27',
      accent: '#3b82f6',
      border: true,
      shadow: true,
      radius: 16,
    },
  ],
  [
    'Неон',
    {
      bg: '#07060f',
      bgOpacity: 0.85,
      color: '#7df9ff',
      accent: '#ff3cac',
      border: true,
      shadow: true,
      radius: 12,
      font: 'mono',
    },
  ],
  [
    'Только цифры',
    {
      bg: '#000000',
      bgOpacity: 0,
      color: '#ffffff',
      accent: '#ffffff',
      border: false,
      shadow: false,
      radius: 0,
    },
  ],
  [
    'Терминал',
    {
      bg: '#0b0f0b',
      bgOpacity: 0.9,
      color: '#39ff14',
      accent: '#39ff14',
      border: true,
      shadow: false,
      radius: 6,
      font: 'mono',
    },
  ],
  [
    'Закат',
    {
      bg: '#2b1331',
      bgOpacity: 0.85,
      color: '#ffe3c2',
      accent: '#ff7a59',
      border: false,
      shadow: true,
      radius: 22,
      font: 'rounded',
    },
  ],
];
export const FONTS = [
  ['system', 'Системный'],
  ['thin', 'Тонкий'],
  ['mono', 'Моноширинный'],
  ['rounded', 'Округлый'],
  ['serif', 'С засечками'],
];
export const LAYERS = [
  ['below', 'Под ярлыками', 'layers-3'],
  ['desktop', 'Над ярлыками', 'monitor'],
  ['top', 'Поверх окон', 'app-window'],
  ['top-full', 'Поверх всего', 'maximize'],
];
export const LAYER_SHORT = {
  below: 'в обоях',
  desktop: 'на рабочем столе',
  top: 'поверх окон',
  'top-full': 'поверх всего',
};
export const LAYER_HINT = {
  below:
    'Встроен в обои: ярлыки поверх виджета, клики до него не доходят. Чтобы подвинуть или нажать кнопки — переключите слой здесь.',
  desktop:
    'На рабочем столе над ярлыками: любое окно его закрывает, а «Свернуть все» (Win+D) не прячет.',
  top: 'Всегда поверх окон программ.',
  'top-full':
    'Поверх всего, даже полноэкранных окон (в играх в эксклюзивном полноэкранном режиме Windows не покажет).',
};
export const DOCK_GRID = [
  ['top-left', 'top', 'top-right'],
  ['left', 'none', 'right'],
  ['bottom-left', 'bottom', 'bottom-right'],
];
export function windowToggles(o, l) {
  const D = (W, J, z, P) =>
    h(
      'label',
      {
        class: 'ws-check',
        title: P,
      },
      toggle(J, (n) => l(z(n))),
      W
    );
  return h(
    'div',
    {
      class: 'ws-row',
    },
    h(
      'span',
      {
        class: 'muted small',
      },
      'Виджет'
    ),
    h(
      'div',
      {
        class: 'ws-checks',
      },
      D(
        'Закреплён на месте',
        !!o.locked,
        (W) => ({
          locked: W,
        }),
        'Не двигается и не меняет размер'
      ),
      D(
        'Кнопки при наведении',
        o.bar !== false,
        (W) => ({
          bar: W,
        }),
        'Панель с кнопками в углу виджета. Без неё при наведении видна только шестерёнка настроек'
      )
    )
  );
}
export function widgetsTab(o) {
  let l = [],
    D = null,
    W = [],
    J = [];
  const z = h('div', {
      class: 'col',
    }),
    P = h('div');
  clear(
    o,
    h(
      'div',
      {
        class: 'ws-layout',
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
          h('h3', 'Новый виджет'),
          h(
            'div',
            {
              class: 'grid c3',
            },
            Object.entries(TYPES).map(([x, [X, F]]) =>
              h(
                'button',
                {
                  class: 'ws-new',
                  onClick: () => S(x),
                },
                icon(F, 22),
                X
              )
            )
          ),
          h(
            'div',
            {
              class: 'tiny muted',
            },
            'Виджеты живут на рабочем столе: перетащите к краю экрана — прилипнет. Правый клик по виджету — быстрое меню.'
          )
        ),
        h(
          'div',
          {
            class: 'card col',
          },
          h('h3', 'На рабочем столе'),
          z
        )
      ),
      P
    )
  );
  async function n() {
    [l, W, J] = await Promise.all([
      window.omni.invoke('widget:instances'),
      api.get('/timers').catch(() => []),
      api
        .get('/stopwatches')
        .then((x) => x.items)
        .catch(() => []),
    ]);
    l = l.filter((x) => TYPES[x.type]);
    if (!l.some((x) => x.id === D)) D = l[0]?.id || null;
    j();
    m();
  }
  async function S(x) {
    const X =
      x === 'clock'
        ? {
            ...CLOCK_DEFAULTS,
            zones: [],
            look: {
              ...LOOK_DEFAULTS,
            },
          }
        : x === 'timer'
          ? {
              id: W.find((F) => F.state === 'running')?.id || W[0]?.id || null,
              look: {
                ...LOOK_DEFAULTS,
              },
            }
          : {
              id: J[0]?.id || null,
              hundredths: true,
              look: {
                ...LOOK_DEFAULTS,
              },
            };
    D = await window.omni.invoke('widget:open', x, X);
    setTimeout(n, 300);
  }
  function j() {
    clear(
      z,
      l.length
        ? l.map((x) =>
            h(
              'div',
              {
                class: ['ws-item', x.id === D && 'sel'],
                onClick: () => {
                  D = x.id;
                  j();
                  m();
                },
              },
              icon(TYPES[x.type][1], 16),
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
                  g(x)
                ),
                h(
                  'div',
                  {
                    class: 'tiny muted',
                  },
                  [LAYER_SHORT[x.layer] || 'на рабочем столе', x.dock !== 'none' ? 'у края' : '']
                    .filter(Boolean)
                    .join(' · ')
                )
              ),
              iconBtn(
                'x',
                'Закрыть виджет',
                (event) => {
                  event.stopPropagation();
                  window.omni.invoke('widget:closeId', x.id).then(() => setTimeout(n, 200));
                },
                'sm ghost'
              )
            )
          )
        : h(
            'div',
            {
              class: 'muted small',
            },
            'Пока ни одного — создайте выше.'
          )
    );
  }
  function g(x) {
    if (x.type === 'clock') {
      const X = x.opts?.zones || [];
      return (
        'Часы: ' + (X.length ? X.map((F) => F.label || zoneCity(F.tz)).join(', ') : 'местное время')
      );
    }
    if (x.type === 'timer')
      return 'Таймер: ' + (W.find((F) => F.id === x.opts?.id)?.label || 'активный');
    return 'Секундомер: ' + (J.find((F) => F.id === x.opts?.id)?.label || 'первый');
  }
  function m() {
    const x = l.find((Y) => Y.id === D);
    if (!x)
      return clear(
        P,
        h(
          'div',
          {
            class: 'card',
          },
          empty('app-window', 'Выберите или создайте виджет', 'Здесь появятся настройки и предпросмотр.')
        )
      );
    const X = structuredClone(x.opts || {});
    X.look = {
      ...LOOK_DEFAULTS,
      ...(X.look || {}),
    };
    const F = debounce(
        () =>
          window.omni
            .invoke('widget:update', x.id, {
              opts: X,
            })
            .then((Y) => {
              if (Y) Object.assign(x, Y);
              j();
            }),
        120
      ),
      U = (Y) =>
        window.omni.invoke('widget:update', x.id, Y).then((G) => {
          if (G) Object.assign(x, G);
          j();
          clear(r, K());
        }),
      wsPreviewElement = h('div', {
        class: 'ws-preview',
      });
    let i = null;
    function s() {
      clear(wsPreviewElement);
      if (x.type === 'clock') {
        const Y = h('div'),
          G = h(
            'div',
            {
              class: 'wlook',
            },
            Y
          );
        applyLook(G, X.look);
        wsPreviewElement.append(G);
        i = clockFace(Y, X);
      } else {
        const A = x.type === 'timer',
          v = A ? W.find((a) => a.id === X.id) || W[0] : J.find((a) => a.id === X.id) || J[0],
          V = h(
            'div',
            {
              class: ['wlook wt', X.compact && 'compact'],
            },
            h(
              'div',
              {
                class: 'wt-ring',
                style: {
                  '--p': 35,
                },
              },
              icon(A ? 'timer' : 'watch')
            ),
            h(
              'div',
              {
                class: 'wt-main',
              },
              h(
                'div',
                {
                  class: 'wt-label',
                },
                v?.label || (A ? 'Таймер' : 'Секундомер')
              ),
              h(
                'div',
                {
                  class: 'wt-time',
                },
                A ? '04:59' : X.hundredths !== false ? '01:23.45' : '01:23'
              ),
              h(
                'div',
                {
                  class: 'wt-sub',
                },
                A ? 'закончится в 18:30' : 'идёт'
              ),
              X.hideControls
                ? null
                : h(
                    'div',
                    {
                      class: 'wt-ctl',
                    },
                    h(
                      'button',
                      {
                        class: 'pri',
                      },
                      icon('pause')
                    ),
                    h('button', icon(A ? 'plus' : 'flag')),
                    h('button', icon('rotate-ccw'))
                  )
            )
          );
        applyLook(V, X.look);
        wsPreviewElement.append(V);
        i = null;
      }
    }
    const M = () => {
        s();
        F();
      },
      I = (Y, G) =>
        h(
          'div',
          {
            class: 'ws-row',
          },
          h(
            'span',
            {
              class: 'muted small',
            },
            Y
          ),
          G
        ),
      u = (Y, G, t = X) =>
        h(
          'label',
          {
            class: 'ws-check',
          },
          toggle(t[G] ?? CLOCK_DEFAULTS[G], (A) => {
            t[G] = A;
            M();
          }),
          Y
        ),
      q = (Y, G, t, A, v, V) => {
        const a = h(
            'span',
            {
              class: 'small mono',
              style: {
                width: '44px',
                textAlign: 'right',
              },
            },
            V(Y[G])
          ),
          d = h('input', {
            type: 'range',
            min: t,
            max: A,
            step: v,
            value: Y[G],
            class: 'grow',
            onInput: (C) => {
              Y[G] = +C.target.value;
              a.textContent = V(Y[G]);
              M();
            },
          });
        return h(
          'div',
          {
            class: 'row grow',
          },
          d,
          a
        );
      },
      y = (Y, G) =>
        h('input', {
          type: 'color',
          class: 'ws-color',
          value: Y[G],
          onInput: (t) => {
            Y[G] = t.target.value;
            M();
          },
        });
    let H;
    if (x.type === 'clock') {
      X.zones ||= [];
      const Y = h('div', {
          class: 'col',
          style: {
            gap: '6px',
          },
        }),
        G = [
          {
            tz: LOCAL_TZ,
            label: 'Местное время',
          },
          ...myClocks(),
        ],
        t = () =>
          clear(
            Y,
            X.zones.length
              ? X.zones.map((A, v) =>
                  h(
                    'div',
                    {
                      class: 'row ws-zone',
                    },
                    icon('map-pin', 14),
                    input({
                      value: A.label || '',
                      placeholder: zoneCity(A.tz),
                      cls: 'grow',
                      onInput: (V) => {
                        A.label = V;
                        M();
                      },
                    }),
                    h(
                      'span',
                      {
                        class: 'tiny muted',
                      },
                      A.tz
                    ),
                    iconBtn(
                      'arrow-up',
                      'Выше',
                      () => {
                        v && (([X.zones[v - 1], X.zones[v]] = [X.zones[v], X.zones[v - 1]]), t(), M());
                      },
                      'sm ghost'
                    ),
                    iconBtn(
                      'x',
                      'Убрать',
                      () => {
                        X.zones.splice(v, 1);
                        t();
                        M();
                      },
                      'sm ghost'
                    )
                  )
                )
              : h(
                  'div',
                  {
                    class: 'tiny muted',
                  },
                  'Пусто — показывается местное время.'
                ),
            h(
              'div',
              {
                class: 'row',
              },
              select(
                [
                  ['', 'Добавить город из «Моих часов»…'],
                  ...G.map((A, v) => [String(v), A.label + ' — ' + zoneCity(A.tz)]),
                ],
                '',
                (A) => {
                  if (A === '') return;
                  const V = G[+A];
                  X.zones.push({
                    tz: V.tz,
                    label: V.tz === LOCAL_TZ ? '' : V.label,
                  });
                  t();
                  M();
                },
                'grow'
              )
            ),
            h(
              'div',
              {
                class: 'tiny muted',
              },
              'Других городов добавьте во вкладке «Мировое время» или «Карта» — они появятся в этом списке.'
            )
          );
      t();
      H = [
        I(
          'Стиль',
          seg(
            [
              ['digital', 'Цифровые'],
              ['analog', 'Стрелки'],
              ['minimal', 'Минимализм'],
              ['bold', 'Крупные'],
            ],
            X.style || 'digital',
            (A) => {
              X.style = A;
              M();
            }
          )
        ),
        I('Города', Y),
        I(
          'Расположение',
          seg(
            [
              ['row', 'В ряд'],
              ['column', 'Столбиком'],
            ],
            X.layout || 'row',
            (A) => {
              X.layout = A;
              M();
            }
          )
        ),
        I(
          'Показывать',
          h(
            'div',
            {
              class: 'ws-checks',
            },
            u('Секунды', 'seconds'),
            u('12-часовой формат', 'h12'),
            u('Дата', 'date'),
            u('День недели', 'weekday'),
            u('Название города', 'label'),
            u('Разница с местным', 'diff'),
            u('Цифры на циферблате', 'numerals')
          )
        ),
      ];
    } else {
      const A = x.type === 'timer',
        v = A ? W : J;
      H = [
        I(
          A ? 'Таймер' : 'Секундомер',
          v.length
            ? select(
                [...(A ? [['', 'Активный (запущенный)']] : []), ...v.map((V) => [V.id, V.label])],
                X.id || '',
                (V) => {
                  X.id = V || null;
                  M();
                },
                'grow'
              )
            : h(
                'span',
                {
                  class: 'small muted',
                },
                A
                  ? 'Создайте таймер во вкладке «Таймеры».'
                  : 'Создайте секундомер во вкладке «Секундомеры».'
              )
        ),
        I(
          'Показывать',
          h(
            'div',
            {
              class: 'ws-checks',
            },
            u('Без кольца (компактно)', 'compact'),
            u('Кнопки — только при наведении', 'hideControls'),
            A ? null : u('Сотые доли секунды', 'hundredths')
          )
        ),
      ];
    }
    const look = X.look,
      Q = [
        I(
          'Темы',
          h(
            'div',
            {
              class: 'row wrap',
            },
            PRESETS.map(([V, a]) =>
              h(
                'button',
                {
                  class: 'ws-preset',
                  onClick: () => {
                    Object.assign(look, a);
                    x.opts = structuredClone(X);
                    F();
                    m();
                  },
                },
                h(
                  'span',
                  {
                    class: 'ws-swatch',
                    style: {
                      background: a.bg,
                      color: a.color,
                      borderColor: a.accent,
                    },
                  },
                  '12'
                ),
                V
              )
            )
          )
        ),
        I(
          'Шрифт',
          select(FONTS, look.font, (V) => {
            look.font = V;
            M();
          })
        ),
        I(
          'Размер',
          q(look, 'scale', 0.6, 3, 0.05, (V) => Math.round(V * 100) + '%')
        ),
        I(
          'Цвета',
          h(
            'div',
            {
              class: 'row',
            },
            h(
              'span',
              {
                class: 'tiny muted',
              },
              'текст'
            ),
            y(look, 'color'),
            h(
              'span',
              {
                class: 'tiny muted',
              },
              'акцент'
            ),
            y(look, 'accent'),
            h(
              'span',
              {
                class: 'tiny muted',
              },
              'фон'
            ),
            y(look, 'bg')
          )
        ),
        I(
          'Фон',
          q(look, 'bgOpacity', 0, 1, 0.01, (V) => Math.round(V * 100) + '%')
        ),
        I(
          'Скругление',
          q(look, 'radius', 0, 40, 1, (V) => V + 'px')
        ),
        I(
          'Рамка и тень',
          h(
            'div',
            {
              class: 'ws-checks',
            },
            u('Рамка', 'border', look),
            u('Тень', 'shadow', look)
          )
        ),
      ],
      r = h('div', {
        class: 'col',
      });
    function K() {
      return [
        windowToggles(x, U),
        I(
          'Слой',
          h(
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
                class: 'ws-layers',
              },
              LAYERS.map(([V, a, d]) =>
                h(
                  'button',
                  {
                    class: ['ws-layer', (x.layer || 'desktop') === V && 'on'],
                    onClick: () =>
                      U({
                        layer: V,
                      }),
                  },
                  icon(d, 16),
                  a
                )
              )
            ),
            h(
              'div',
              {
                class: 'tiny muted',
              },
              LAYER_HINT[x.layer || 'desktop']
            )
          )
        ),
        I(
          'Край экрана',
          h(
            'div',
            {
              class: 'ws-dock',
            },
            DOCK_GRID.flat().map((V) =>
              h(
                'button',
                {
                  class: ['ws-dock-cell', x.dock === V && 'on'],
                  title: V === 'none' ? 'Свободно' : V,
                  onClick: () =>
                    U({
                      dock: V,
                    }),
                },
                V === 'none' ? icon('move', 14) : h('i')
              )
            )
          )
        ),
        I(
          'Прозрачность окна',
          (() => {
            const V = h(
                'span',
                {
                  class: 'small mono',
                  style: {
                    width: '44px',
                    textAlign: 'right',
                  },
                },
                Math.round((x.opacity ?? 1) * 100) + '%'
              ),
              a = debounce(
                (d) =>
                  window.omni
                    .invoke('widget:update', x.id, {
                      opacity: d,
                    })
                    .then((C) => C && Object.assign(x, C)),
                80
              );
            return h(
              'div',
              {
                class: 'row grow',
              },
              h('input', {
                type: 'range',
                min: 0.3,
                max: 1,
                step: 0.05,
                value: x.opacity ?? 1,
                class: 'grow',
                onInput: (d) => {
                  V.textContent = Math.round(d.target.value * 100) + '%';
                  a(+d.target.value);
                },
              }),
              V
            );
          })()
        ),
      ];
    }
    clear(r, K());
    function Z() {
      s();
      clear(
        P,
        h(
          'div',
          {
            class: 'col',
          },
          h(
            'div',
            {
              class: 'card ws-stage',
            },
            wsPreviewElement
          ),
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
              h('h3', x.type === 'clock' ? 'Часы' : TYPES[x.type][0]),
              H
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
                h('h3', 'Оформление'),
                Q
              ),
              h(
                'div',
                {
                  class: 'card col',
                },
                h('h3', 'Окно'),
                r
              )
            )
          )
        )
      );
    }
    Z();
    clearInterval(P.tickTimer);
    P.tickTimer = setInterval(() => i?.tick(), 1000);
  }
  window.omni.on(
    'widgets:changed',
    debounce(
      () =>
        window.omni.invoke('widget:instances').then((x) => {
          const X = new Set(l.map((U) => U.id)),
            F = x.filter((U) => TYPES[U.type]);
          if (F.length !== l.length || F.some((U) => !X.has(U.id))) n();
        }),
      300
    )
  );
  n();
  return {
    select: (x) => {
      D = x;
      n();
    },
    reload: n,
  };
}
export function openClockWidget(o) {
  return window.omni
    .invoke('widget:open', 'clock', {
      ...CLOCK_DEFAULTS,
      ...o,
      look: {
        ...LOOK_DEFAULTS,
        ...(o?.look || {}),
      },
    })
    .then(() =>
      toast(
        'Виджет на рабочем столе',
        'Настроить вид — вкладка «Виджеты» или правый клик по виджету',
        'success'
      )
    );
}
