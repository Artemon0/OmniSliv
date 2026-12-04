import { settings } from '../api.js';
import {
  h,
  clear,
  icon,
  btn,
  iconBtn,
  pageHead,
  toggle,
  seg,
  select,
  toast,
  guard,
  keycaps,
  copy,
  promptDialog,
  confirmDialog,
  uid,
  debounce,
} from '../ui.js';
import {
  PRESETS,
  presetStyle,
  normalize,
  drawCrosshair,
  isAnimated,
  encodeStyle,
  decodeStyle,
} from '../crosshair-draw.js';
const SWATCHES = [
    '#00ff6a',
    '#7cff00',
    '#ffe600',
    '#ffb020',
    '#ff3b3b',
    '#ff2d55',
    '#ff4fd8',
    '#a855ff',
    '#00e5ff',
    '#3b82f6',
    '#ffffff',
    '#000000',
  ],
  BACKDROPS = [
    ['dark', 'Тёмный'],
    ['light', 'Светлый'],
    ['sky', 'Небо'],
    ['grass', 'Трава'],
    ['check', 'Клетка'],
  ],
  ZOOMS = [
    ['1', '1×'],
    ['2', '2×'],
    ['4', '4×'],
    ['8', '8×'],
  ];
function paintBackdrop(o, l, D) {
  if (D === 'check') {
    const z = 8;
    for (let P = 0; P < l; P += z)
      for (let S = 0; S < l; S += z) {
        o.fillStyle = ((S + P) / z) % 2 ? '#5b6270' : '#8a919e';
        o.fillRect(S, P, z, z);
      }
    return;
  }
  const W = o.createLinearGradient(0, 0, 0, l),
    J = {
      dark: [
        ['#10131a', 0],
        ['#232836', 1],
      ],
      light: [
        ['#f4f4f1', 0],
        ['#cfd3d8', 1],
      ],
      sky: [
        ['#4f8fe0', 0],
        ['#a9d1f5', 0.62],
        ['#c9b48a', 0.63],
        ['#8c7650', 1],
      ],
      grass: [
        ['#86a95b', 0],
        ['#4f7a2c', 0.5],
        ['#2f4d1a', 1],
      ],
    }[D] || [
      ['#10131a', 0],
      ['#232836', 1],
    ];
  for (const [j, m] of J) W.addColorStop(m, j);
  o.fillStyle = W;
  o.fillRect(0, 0, l, l);
}
export default {
  async mount(root, { navigate: navigate }) {
    const D = structuredClone(settings.get().crosshair || {});
    D.profiles = Array.isArray(D.profiles) ? D.profiles : [];
    !D.profiles.length &&
      (D.profiles.push({
        id: uid(),
        name: PRESETS[0][0],
        style: presetStyle(0),
      }),
      (D.active = D.profiles[0].id),
      settings
        .patch({
          crosshair: {
            profiles: D.profiles,
            active: D.active,
          },
        })
        .catch(() => {}));
    const W = () => D.profiles.find((B) => B.id === D.active) || D.profiles[0];
    let J = (W().style = normalize(W().style)),
      z = 'sky',
      P = 4,
      n = true,
      S = 0;
    const j = performance.now(),
      g = debounce(
        () =>
          guard(() =>
            settings.patch({
              crosshair: {
                profiles: D.profiles,
                active: D.active,
              },
            })
          ),
        400
      );
    let m = 0;
    const x = () => {
        if (!D.enabled || m) return;
        m = setTimeout(() => {
          m = 0;
          window.omni.invoke('crosshair:preview', J);
        }, 30);
      },
      X = () => {
        i();
        M();
        x();
        g();
      },
      F = (B) =>
        guard(async () => {
          Object.assign(D, B);
          await settings.patch({
            crosshair: B,
          });
          y();
        }),
      xhCanvasElement = h('canvas', {
        class: 'xh-canvas',
      }),
      canvas = document.createElement('canvas');
    function i() {
      const B = 320,
        e = Math.round(B * devicePixelRatio);
      xhCanvasElement.width !== e && ((xhCanvasElement.width = e), (xhCanvasElement.height = e));
      const b = Math.ceil(e / P) | 1;
      canvas.width !== b && ((canvas.width = b), (canvas.height = b));
      const T = canvas.getContext('2d');
      paintBackdrop(T, b, z);
      drawCrosshair(T, (b - 1) / 2, (b - 1) / 2, J, (performance.now() - j) / 1000);
      const O = xhCanvasElement.getContext('2d');
      O.imageSmoothingEnabled = false;
      const p0 = Math.round((e - b * P) / 2);
      O.drawImage(canvas, 0, 0, b, b, p0, p0, b * P, b * P);
    }
    const s = () => {
        S = 0;
        if (!n) return;
        i();
        if (isAnimated(J)) S = requestAnimationFrame(s);
      },
      M = () => {
        if (!S) S = requestAnimationFrame(s);
      },
      xhPreviewElement = h(
        'div',
        {
          class: 'card xh-preview',
        },
        h(
          'div',
          {
            class: 'xh-stage',
          },
          xhCanvasElement
        ),
        h(
          'div',
          {
            class: 'row wrap',
            style: {
              justifyContent: 'space-between',
            },
          },
          seg(BACKDROPS, z, (B) => {
            z = B;
            i();
          }),
          seg(ZOOMS, String(P), (B) => {
            P = +B;
            i();
          })
        ),
        h(
          'div',
          {
            class: 'tiny muted',
          },
          'Увеличение — как прицел ляжет на пиксели экрана. 1× — настоящий размер.'
        )
      ),
      xhTopElement = h('div', {
        class: 'card xh-top',
      }),
      q = await window.omni.invoke('crosshair:displays').catch(() => []);
    function y() {
      const B = settings.get().hotkeys || {};
      clear(
        xhTopElement,
        h(
          'button',
          {
            class: ['xh-power', D.enabled && 'on'],
            title: D.enabled ? 'Убрать прицел' : 'Показать прицел',
            onClick: () =>
              F({
                enabled: !D.enabled,
              }),
          },
          icon('crosshair', 34)
        ),
        h(
          'div',
          {
            class: 'col',
            style: {
              gap: '4px',
              minWidth: '180px',
            },
          },
          h(
            'b',
            {
              style: {
                fontSize: '16px',
              },
            },
            D.enabled ? 'Прицел на экране' : 'Прицел выключен'
          ),
          h(
            'div',
            {
              class: 'small muted',
            },
            D.enabled
              ? '«' + W().name + '» — поверх игр и всех окон'
              : 'Нажмите кнопку или горячую клавишу'
          ),
          h(
            'div',
            {
              class: 'small muted row wrap',
              style: {
                gap: '6px',
              },
            },
            'Вкл/выкл:',
            keycaps(B.crosshair),
            'Следующий:',
            keycaps(B.crosshairNext),
            h(
              'a',
              {
                class: 'small',
                href: '#',
                onClick: (event) => {
                  event.preventDefault();
                  navigate('settings');
                },
              },
              'изменить'
            )
          )
        ),
        h(
          'div',
          {
            class: 'xh-place',
          },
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
              'Монитор'
            ),
            select([['', 'Основной'], ...q.map((e) => [e.id, e.label])], D.display || '', (e) =>
              F({
                display: e,
              })
            )
          ),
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
              'Сдвиг'
            ),
            h(
              'div',
              {
                class: 'row',
              },
              H('offsetX', '←', '→'),
              H('offsetY', '↑', '↓'),
              iconBtn(
                'locate-fixed',
                'Ровно в центр',
                () =>
                  F({
                    offsetX: 0,
                    offsetY: 0,
                  }),
                'sm ghost'
              )
            )
          ),
          h(
            'label',
            {
              class: 'ws-check',
            },
            toggle(!!D.hideCapture, (e) =>
              F({
                hideCapture: e,
              })
            ),
            'Не показывать на записи и стриме'
          )
        )
      );
    }
    function H(B, e, b) {
      const xhNumElement = h('input', {
        class: 'input xh-num',
        type: 'number',
        value: D[B] || 0,
        onChange: (O) =>
          F({
            [B]: Math.round(+O.target.value || 0),
          }),
      });
      return h(
        'div',
        {
          class: 'row',
          style: {
            gap: '2px',
          },
        },
        h(
          'button',
          {
            class: 'btn sm ghost',
            onClick: () =>
              F({
                [B]: (D[B] || 0) - 1,
              }),
          },
          e
        ),
        xhNumElement,
        h(
          'button',
          {
            class: 'btn sm ghost',
            onClick: () =>
              F({
                [B]: (D[B] || 0) + 1,
              }),
          },
          b
        )
      );
    }
    const c = h('div', {
      class: 'card col',
    });
    function Q() {
      clear(
        c,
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
            'Мои прицелы'
          ),
          iconBtn(
            'plus',
            'Новый — копия текущего',
            () => K(W().name + ' (копия)', structuredClone(J)),
            'sm ghost'
          ),
          iconBtn('clipboard-paste', 'Вставить код прицела', G, 'sm ghost')
        ),
        h(
          'div',
          {
            class: 'col',
            style: {
              gap: '2px',
            },
          },
          D.profiles.map((B) =>
            h(
              'div',
              {
                class: ['xh-prof', B.id === W().id && 'sel'],
                onClick: () => r(B.id),
              },
              t(B.style, 2, 28),
              h(
                'span',
                {
                  class: 'grow ellipsis',
                },
                B.name
              ),
              iconBtn(
                'pencil',
                'Переименовать',
                (event) => {
                  event.stopPropagation();
                  Z(B);
                },
                'sm ghost'
              ),
              iconBtn(
                'copy',
                'Скопировать код, чтобы поделиться',
                (event) => {
                  event.stopPropagation();
                  copy(encodeStyle(B.style, B.name), 'Код прицела скопирован');
                },
                'sm ghost'
              ),
              D.profiles.length > 1
                ? iconBtn(
                    'trash-2',
                    'Удалить',
                    (event) => {
                      event.stopPropagation();
                      Y(B);
                    },
                    'sm ghost'
                  )
                : null
            )
          )
        ),
        h(
          'div',
          {
            class: 'tiny muted',
          },
          'Переключать прицелы прямо в игре — клавишей «Следующий прицел» или из меню в трее.'
        )
      );
    }
    function r(B) {
      D.active = B;
      J = W().style = normalize(W().style);
      k();
      guard(() =>
        settings.patch({
          crosshair: {
            active: B,
          },
        })
      );
    }
    function K(B, e) {
      const b = {
        id: uid(),
        name: B,
        style: normalize(e),
      };
      D.profiles.push(b);
      D.active = b.id;
      J = b.style;
      k();
      guard(() =>
        settings.patch({
          crosshair: {
            profiles: D.profiles,
            active: b.id,
          },
        })
      );
    }
    async function Z(B) {
      const e = (await promptDialog('Название прицела', B.name))?.trim();
      if (!e) return;
      B.name = e;
      Q();
      y();
      g();
    }
    async function Y(B) {
      if (
        !(await confirmDialog('Удалить прицел «' + B.name + '»?', {
          ok: 'Удалить',
          danger: true,
        }))
      )
        return;
      D.profiles = D.profiles.filter((e) => e !== B);
      if (D.active === B.id) D.active = D.profiles[0].id;
      J = W().style = normalize(W().style);
      k();
      guard(() =>
        settings.patch({
          crosshair: {
            profiles: D.profiles,
            active: D.active,
          },
        })
      );
    }
    async function G() {
      const B = await promptDialog('Код прицела', '', 'OMNIXH1:…');
      if (!B) return;
      const e = decodeStyle(B);
      if (!e) return toast('Это не код прицела OmniDesk', 'Код начинается с OMNIXH1:', 'warning');
      K(e.name || 'Прицел из кода', e.style);
      toast('Прицел добавлен', e.name || '', 'success', null, 1500);
    }
    function t(B, e, b) {
      const xhThumbElement = h('canvas', {
          class: 'xh-thumb',
          style: {
            width: b + 'px',
            height: b + 'px',
          },
        }),
        O = Math.round(b * devicePixelRatio);
      xhThumbElement.width = O;
      xhThumbElement.height = O;
      const p0 = Math.ceil(O / e) | 1,
        p1 = document.createElement('canvas');
      p1.width = p0;
      p1.height = p0;
      const p2 = p1.getContext('2d');
      paintBackdrop(p2, p0, 'dark');
      drawCrosshair(p2, (p0 - 1) / 2, (p0 - 1) / 2, B, 0.3);
      const p3 = xhThumbElement.getContext('2d');
      p3.imageSmoothingEnabled = false;
      const p4 = Math.round((O - p0 * e) / 2);
      p3.drawImage(p1, 0, 0, p0, p0, p4, p4, p0 * e, p0 * e);
      return xhThumbElement;
    }
    const A = h(
      'div',
      {
        class: 'card col',
      },
      h('h3', 'Готовые варианты'),
      h(
        'div',
        {
          class: 'xh-presets',
        },
        PRESETS.map(([B], e) =>
          h(
            'button',
            {
              class: 'xh-preset',
              title: 'Применить «' + B + '» к текущему прицелу',
              onClick: () => v(e),
            },
            t(presetStyle(e), 2, 64),
            h('span', B)
          )
        )
      ),
      h(
        'div',
        {
          class: 'tiny muted',
        },
        'Вариант заменяет вид текущего прицела — дальше его можно докрутить ниже.'
      )
    );
    function v(B) {
      const e = presetStyle(B);
      Object.keys(J).forEach((b) => delete J[b]);
      Object.assign(J, e);
      if (/^(Классический|Новый|Прицел)/.test(W().name) || PRESETS.some(([b]) => b === W().name))
        W().name = PRESETS[B][0];
      k();
      X();
    }
    const xhEditorElement = h('div', {
        class: 'xh-editor',
      }),
      a = (B, e) =>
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
            B
          ),
          e
        ),
      d = (B, e, b) =>
        h(
          'label',
          {
            class: 'ws-check',
          },
          toggle(!!e[b], (T) => {
            e[b] = T;
            X();
          }),
          B
        );
    function C(B, e, b, T, O) {
      const p0 = h('input', {
          class: 'input xh-num',
          type: 'number',
          min: b,
          max: T,
          step: O,
          value: B[e],
        }),
        p1 = h('input', {
          type: 'range',
          min: b,
          max: T,
          step: O,
          value: B[e],
          class: 'grow',
        });
      p1.addEventListener('input', () => {
        B[e] = +p1.value;
        p0.value = p1.value;
        X();
      });
      p0.addEventListener('change', () => {
        const p2 = Math.min(T, Math.max(b, +p0.value || 0));
        B[e] = p2;
        p1.value = p2;
        p0.value = p2;
        X();
      });
      return h(
        'div',
        {
          class: 'row grow',
          style: {
            gap: '8px',
          },
        },
        p1,
        p0
      );
    }
    function L(B, e, b) {
      const T = h('div', {
          class: 'row wrap',
          style: {
            gap: '4px',
          },
        }),
        O = () => {
          const p0 = B[e];
          clear(
            T,
            b
              ? h(
                  'button',
                  {
                    class: ['xh-sw inherit', !p0 && 'on'],
                    title: 'Как основной цвет',
                    onClick: () => {
                      B[e] = '';
                      O();
                      X();
                    },
                  },
                  'общий'
                )
              : null,
            SWATCHES.map((p1) =>
              h('button', {
                class: ['xh-sw', p0 === p1 && 'on'],
                style: {
                  background: p1,
                },
                title: p1,
                onClick: () => {
                  B[e] = p1;
                  O();
                  X();
                },
              })
            ),
            h('input', {
              type: 'color',
              class: 'ws-color',
              value: p0 || J.color,
              onInput: (p1) => {
                B[e] = p1.target.value;
                X();
              },
              onChange: O,
            })
          );
        };
      O();
      return T;
    }
    function w(B, e, b, T) {
      const element = h(
        'div',
        {
          class: ['col', b && !b.on && 'xh-off'],
          style: {
            gap: '2px',
          },
        },
        T
      );
      return h(
        'div',
        {
          class: 'card col xh-part',
        },
        h(
          'div',
          {
            class: 'row',
          },
          icon(e, 16),
          h(
            'h3',
            {
              class: 'grow',
            },
            B
          ),
          b
            ? toggle(!!b.on, (p0) => {
                b.on = p0;
                element.classList.toggle('xh-off', !p0);
                X();
              })
            : null
        ),
        element
      );
    }
    function R(B) {
      const e = (b, T) =>
        h('button', {
          class: ['xh-arm', B[b] && 'on'],
          title: T,
          onClick: (event) => {
            B[b] = !B[b];
            event.currentTarget.classList.toggle('on', B[b]);
            X();
          },
        });
      return h(
        'div',
        {
          class: 'xh-arms',
        },
        h('i'),
        e('top', 'Верхняя'),
        h('i'),
        e('left', 'Левая'),
        h('i', {
          class: 'mid',
        }),
        e('right', 'Правая'),
        h('i'),
        e('bottom', 'Нижняя'),
        h('i')
      );
    }
    function N() {
      const B = J,
        e = B.tri.open ? 'open' : B.tri.filled ? 'fill' : 'line',
        b = B.box.corners ? 'corners' : B.box.filled ? 'fill' : 'line';
      clear(
        xhEditorElement,
        w('Цвет и размер', 'palette', null, [
          a('Цвет', L(B, 'color', false)),
          a('Прозрачность', C(B, 'opacity', 0.05, 1, 0.05)),
          a('Масштаб', C(B, 'scale', 0.5, 4, 0.1)),
          a('Поворот, °', C(B, 'rotation', 0, 359, 1)),
        ]),
        w('Линии', 'plus', B.arms, [
          a('Длина', C(B.arms, 'length', 0, 60, 1)),
          a('Толщина', C(B.arms, 'thickness', 1, 12, 1)),
          a('Зазор от центра', C(B.arms, 'gap', -6, 40, 1)),
          a(
            'Какие линии',
            h(
              'div',
              {
                class: 'row wrap',
                style: {
                  gap: '14px',
                },
              },
              R(B.arms),
              d('Наискосок (X)', B.arms, 'diagonal')
            )
          ),
          a('Свой цвет', L(B.arms, 'color', true)),
        ]),
        w('Точка в центре', 'dot', B.dot, [
          a('Размер', C(B.dot, 'size', 1, 20, 1)),
          a(
            'Форма',
            seg(
              [
                ['square', 'Квадрат'],
                ['circle', 'Круг'],
                ['diamond', 'Ромб'],
              ],
              B.dot.shape,
              (T) => {
                B.dot.shape = T;
                X();
              }
            )
          ),
          a('Свой цвет', L(B.dot, 'color', true)),
        ]),
        w('Круг', 'circle', B.ring, [
          a('Радиус', C(B.ring, 'radius', 2, 80, 0.5)),
          a('Толщина', C(B.ring, 'thickness', 0.5, 10, 0.5)),
          a('Доли', C(B.ring, 'segments', 0, 12, 1)),
          a('Разрыв между, °', C(B.ring, 'segGap', 4, 80, 1)),
          a(
            '',
            h(
              'span',
              {
                class: 'tiny muted',
              },
              'Доли 0 — сплошное кольцо.'
            )
          ),
          a('Свой цвет', L(B.ring, 'color', true)),
        ]),
        w('Квадрат', 'square', B.box, [
          a('Размер', C(B.box, 'size', 3, 80, 1)),
          a('Толщина', C(B.box, 'thickness', 1, 10, 1)),
          a(
            'Вид',
            seg(
              [
                ['line', 'Рамка'],
                ['fill', 'Заливка'],
                ['corners', 'Уголки'],
              ],
              b,
              (T) => {
                B.box.filled = T === 'fill';
                B.box.corners = T === 'corners';
                X();
              }
            )
          ),
          a('', d('Ромбом (повернуть на 45°)', B.box, 'diamond')),
          a('Свой цвет', L(B.box, 'color', true)),
        ]),
        w('Треугольник', 'triangle', B.tri, [
          a('Размер', C(B.tri, 'size', 3, 60, 0.5)),
          a('Толщина', C(B.tri, 'thickness', 0.5, 8, 0.5)),
          a(
            'Вид',
            seg(
              [
                ['line', 'Контур'],
                ['fill', 'Заливка'],
                ['open', 'Шеврон'],
              ],
              e,
              (T) => {
                B.tri.filled = T === 'fill';
                B.tri.open = T === 'open';
                X();
              }
            )
          ),
          a(
            'Направление',
            seg(
              [
                ['up', 'Вверх'],
                ['down', 'Вниз'],
              ],
              B.tri.down ? 'down' : 'up',
              (T) => {
                B.tri.down = T === 'down';
                X();
              }
            )
          ),
          a('Свой цвет', L(B.tri, 'color', true)),
        ]),
        w('Обводка', 'square-dashed', B.outline, [
          a('Толщина', C(B.outline, 'thickness', 1, 5, 1)),
          a('Непрозрачность', C(B.outline, 'opacity', 0.1, 1, 0.05)),
          a('Цвет', L(B.outline, 'color', false)),
          a(
            '',
            h(
              'span',
              {
                class: 'tiny muted',
              },
              'Тёмная обводка делает прицел видимым на любом фоне.'
            )
          ),
        ]),
        w('Свечение', 'sparkles', B.glow, [
          a('Размер', C(B.glow, 'size', 1, 40, 1)),
          a('Яркость', C(B.glow, 'strength', 1, 4, 1)),
          a('Свой цвет', L(B.glow, 'color', true)),
        ]),
        w('Анимации', 'activity', null, [
          a('Вращение, °/с', C(B.anim, 'spin', -720, 720, 10)),
          a('Пульсация, %', C(B.anim, 'pulse', 0, 60, 1)),
          a('Дыхание, %', C(B.anim, 'breathe', 0, 100, 5)),
          a('Расхождение, px', C(B.anim, 'spread', 0, 20, 1)),
          a('Радуга, °/с', C(B.anim, 'rainbow', 0, 720, 10)),
          a('Темп, раз/с', C(B.anim, 'speed', 0.1, 5, 0.1)),
          a(
            '',
            h(
              'div',
              {
                class: 'row wrap',
                style: {
                  gap: '14px',
                },
              },
              d('Мигание', B.anim, 'blink'),
              btn('Без анимаций', {
                cls: 'sm ghost',
                icon: 'circle-off',
                onClick: () => {
                  Object.assign(B.anim, {
                    spin: 0,
                    pulse: 0,
                    breathe: 0,
                    spread: 0,
                    rainbow: 0,
                    blink: false,
                  });
                  N();
                  X();
                },
              })
            )
          ),
          a(
            '',
            h(
              'span',
              {
                class: 'tiny muted',
              },
              'Пульсация, дыхание, расхождение и мигание идут в одном темпе. Вращение с минусом — против часовой.'
            )
          ),
        ])
      );
    }
    function k() {
      y();
      Q();
      N();
      i();
      M();
    }
    settings.onChange((B) => {
      const e = B.crosshair || {},
        b =
          e.enabled !== D.enabled ||
          (e.active && e.active !== D.active) ||
          e.display !== D.display ||
          e.offsetX !== D.offsetX ||
          e.offsetY !== D.offsetY ||
          e.hideCapture !== D.hideCapture;
      if (!b) return;
      Object.assign(D, {
        enabled: !!e.enabled,
        display: e.display || '',
        offsetX: e.offsetX || 0,
        offsetY: e.offsetY || 0,
        hideCapture: !!e.hideCapture,
      });
      if (e.active && e.active !== D.active && D.profiles.some((T) => T.id === e.active))
        ((D.active = e.active), (J = W().style = normalize(W().style)), k());
      else y();
    });
    clear(
      root,
      pageHead(
        'crosshair',
        'Прицел',
        'Свой прицел точно в центре экрана — поверх игр и всех окон, клики проходят сквозь него'
      ),
      xhTopElement,
      h(
        'div',
        {
          class: 'xh-layout',
        },
        h(
          'div',
          {
            class: 'col xh-side',
          },
          xhPreviewElement,
          c
        ),
        h(
          'div',
          {
            class: 'col',
            style: {
              minWidth: 0,
            },
          },
          A,
          xhEditorElement,
          h(
            'div',
            {
              class: 'banner',
            },
            icon('info'),
            h(
              'div',
              h(
                'div',
                'Прицел виден в оконном режиме и в режиме «Без рамки» (Borderless / оконный полноэкранный). В эксклюзивном полноэкранном режиме Windows не даёт рисовать поверх игры — переключите режим экрана в настройках игры.'
              ),
              h(
                'div',
                {
                  class: 'mt-s',
                },
                'Прицел — обычное окно поверх игры и не трогает её память. Но правила некоторых соревновательных игр и турниров запрещают сторонние прицелы — проверьте правила своей игры.'
              )
            )
          )
        )
      )
    );
    k();
    this.show = () => {
      n = true;
      M();
    };
    this.hide = () => {
      n = false;
      window.omni.invoke('crosshair:preview', null);
    };
  },
};
