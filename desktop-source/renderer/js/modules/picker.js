import { settings } from '../api.js';
import { h, clear, icon, btn, pageHead, copy, input, seg, keycaps } from '../ui.js';
export const hexToRgb = (o) => {
  const l = parseInt(o.replace('#', ''), 16);
  return [(l >> 16) & 255, (l >> 8) & 255, l & 255];
};
export const rgbToHex = (o, l, D) =>
  '#' +
  [o, l, D]
    .map((W) => Math.round(W).toString(16).padStart(2, '0'))
    .join('')
    .toUpperCase();
export function rgbToHsl(o, D, W) {
  o /= 255;
  D /= 255;
  W /= 255;
  const J = Math.max(o, D, W),
    z = Math.min(o, D, W);
  let P = 0,
    n = 0;
  const S = (J + z) / 2;
  if (J !== z) {
    const j = J - z;
    n = S > 0.5 ? j / (2 - J - z) : j / (J + z);
    P = J === o ? (D - W) / j + (D < W ? 6 : 0) : J === D ? (W - o) / j + 2 : (o - D) / j + 4;
    P *= 60;
  }
  return [Math.round(P), Math.round(n * 100), Math.round(S * 100)];
}
function hslToRgb(o, D, W) {
  D /= 100;
  W /= 100;
  const J = (S) => (S + o / 30) % 12,
    z = D * Math.min(W, 1 - W),
    P = (S) => W - z * Math.max(-1, Math.min(J(S) - 3, Math.min(9 - J(S), 1)));
  return [P(0) * 255, P(8) * 255, P(4) * 255];
}
export default {
  async mount(root) {
    let l = (settings.get().picker?.history || [])[0] || '#7C5CFF';
    const D = settings.get().hotkeys || {},
      cpPreviewElement = h('div', {
        class: 'cp-preview',
      }),
      J = h('div', {
        class: 'col',
      }),
      z = h('div', {
        class: 'col',
      }),
      P = h('div', {
        class: 'row wrap',
      }),
      cpNativeElement = h('input', {
        type: 'color',
        class: 'cp-native',
        value: l,
        title: 'Выбрать цвет',
        onInput: (X) => j(X.target.value),
      }),
      S = input({
        value: l,
        cls: 'mono',
        onInput: (X) =>
          /^#?[0-9a-f]{6}$/i.test(X.trim()) && j(X.trim().startsWith('#') ? X.trim() : '#' + X.trim()),
      });
    function j(X) {
      l = X.toUpperCase();
      cpNativeElement.value = l;
      if (document.activeElement !== S) S.value = l;
      m();
    }
    function g(X, F) {
      return h(
        'div',
        {
          class: 'cp-row',
          onClick: () => copy(F),
        },
        h(
          'span',
          {
            class: 'muted small',
            style: {
              width: '64px',
            },
          },
          X
        ),
        h(
          'span',
          {
            class: 'mono grow selectable',
          },
          F
        ),
        icon('copy', 14)
      );
    }
    function m() {
      const [X, F, U] = hexToRgb(l),
        [f, i, M] = rgbToHsl(X, F, U);
      cpPreviewElement.style.background = l;
      const I = (0.299 * X + 0.587 * F + 0.114 * U) / 255;
      cpPreviewElement.style.color = I > 0.6 ? '#111' : '#fff';
      clear(cpPreviewElement, h('b', l));
      clear(
        J,
        g('HEX', l),
        g('RGB', 'rgb(' + X + ', ' + F + ', ' + U + ')'),
        g('HSL', 'hsl(' + f + ', ' + i + '%, ' + M + '%)'),
        g('CSS var', '--color: ' + l + ';'),
        g('C# / WPF', 'Color.FromRgb(' + X + ', ' + F + ', ' + U + ')'),
        g('0x', '0x' + l.slice(1)),
        g('Float', (X / 255).toFixed(3) + ', ' + (F / 255).toFixed(3) + ', ' + (U / 255).toFixed(3))
      );
      const u = (y) =>
          h(
            'div',
            {
              class: 'row',
            },
            y.map((H) =>
              h('div', {
                class: 'cp-swatch',
                style: {
                  background: H,
                },
                title: H,
                onClick: () => j(H),
              })
            )
          ),
        q = (y, H = 0, c = 0) =>
          rgbToHex(
            ...hslToRgb(
              (f + y + 360) % 360,
              Math.max(0, Math.min(100, i + H)),
              Math.max(0, Math.min(100, M + c))
            )
          );
      clear(
        z,
        h(
          'div',
          {
            class: 'small muted',
          },
          'Оттенки'
        ),
        u([-40, -28, -16, -8, 0, 8, 16, 28, 40].map((y) => q(0, 0, y))),
        h(
          'div',
          {
            class: 'small muted mt-s',
          },
          'Комплементарный / триада / аналоги'
        ),
        u([q(0), q(180), q(120), q(240), q(-30), q(30)])
      );
    }
    function x() {
      const X = settings.get().picker?.history || [];
      clear(
        P,
        X.length
          ? X.map((F) =>
              h('div', {
                class: 'cp-swatch lg',
                style: {
                  background: F,
                },
                title: F + ' — клик: выбрать, ПКМ: копировать',
                onClick: () => j(F),
                onContextmenu: (event) => {
                  event.preventDefault();
                  copy(F);
                },
              })
            )
          : h(
              'span',
              {
                class: 'muted small',
              },
              'Цвета, взятые пипеткой, появятся здесь'
            )
      );
    }
    clear(
      root,
      pageHead(
        'pipette',
        'Пипетка и экранная линейка',
        'Возьмите цвет с любой точки экрана или измерьте расстояние в пикселях',
        []
      ),
      h(
        'div',
        {
          class: 'grid c2',
        },
        h(
          'div',
          {
            class: 'card hover cp-launch',
            onClick: () => window.omni.invoke('overlay:open', 'picker'),
          },
          h(
            'div',
            {
              class: 'icon-tile',
            },
            icon('pipette')
          ),
          h(
            'div',
            h('h3', 'Пипетка'),
            h(
              'div',
              {
                class: 'small dim',
              },
              'Наведите на любой пиксель экрана, кликните — код цвета в буфере. Колесо мыши — масштаб лупы, Shift+клик — RGB, Esc — отмена.'
            )
          ),
          keycaps(D.colorPicker)
        ),
        h(
          'div',
          {
            class: 'card hover cp-launch',
            onClick: () => window.omni.invoke('overlay:open', 'ruler'),
          },
          h(
            'div',
            {
              class: 'icon-tile',
            },
            icon('ruler')
          ),
          h(
            'div',
            h('h3', 'Линейка'),
            h(
              'div',
              {
                class: 'small dim',
              },
              'Наведите курсор — линейка сама найдёт края элементов. Зажмите и тяните — измерит прямоугольник. C — скопировать размер.'
            )
          ),
          keycaps(D.ruler)
        )
      ),
      h(
        'div',
        {
          class: 'grid c2 mt',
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
            cpNativeElement,
            S
          ),
          cpPreviewElement,
          J,
          h(
            'div',
            {
              class: 'field',
            },
            h('label', 'Формат копирования пипеткой'),
            seg(
              [
                ['hex', 'HEX'],
                ['rgb', 'RGB'],
                ['hsl', 'HSL'],
              ],
              settings.get().picker?.format || 'hex',
              (X) =>
                settings.patch({
                  picker: {
                    format: X,
                  },
                })
            )
          )
        ),
        h(
          'div',
          {
            class: 'card col',
          },
          h('h3', 'Гармонии'),
          z,
          h('div', {
            class: 'sep',
          }),
          h(
            'div',
            {
              class: 'row between',
            },
            h(
              'h3',
              {
                style: {
                  margin: 0,
                },
              },
              'История пипетки'
            ),
            btn('Очистить', {
              cls: 'sm ghost',
              onClick: () =>
                settings
                  .patch({
                    picker: {
                      history: [],
                    },
                  })
                  .then(x),
            })
          ),
          P
        )
      )
    );
    j(l);
    x();
    this.refresh = async () => {
      await settings.load();
      x();
      const X = settings.get().picker?.history?.[0];
      if (X) j(X);
    };
    window.omni.on('picker:picked', (X) => {
      j(X);
      settings
        .load()
        .then(x)
        .catch(() => {});
    });
  },
  show() {
    this.refresh?.();
  },
};
