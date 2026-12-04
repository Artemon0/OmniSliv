import { h, clear, icon, btn, keycaps, matchHotkey } from './ui.js';
import { TOURS } from './docs/tours.js';
let active = null;
export const hasTour = (o) => !!TOURS[o];
export function startTour(o, { navigate: navigate, first = false } = {}) {
  const D = TOURS[o];
  if (!D) return false;
  active?.stop(false);
  active = run(o, D, navigate, first);
  return true;
}
function run(o, l, D, W) {
  const steps = l.steps;
  let z = 0,
    P = false,
    n = null,
    S = null;
  const j = 6,
    g = [0, 1, 2, 3].map(() =>
      h('div', {
        class: 'tour-shade',
      })
    ),
    tourRingElement = h('div', {
      class: 'tour-ring',
    }),
    tourBubbleElement = h('div', {
      class: 'tour-bubble',
      role: 'dialog',
    }),
    tourArrowElement = h('div', {
      class: 'tour-arrow',
    }),
    tourLayerElement = h(
      'div',
      {
        class: 'tour-layer',
      },
      ...g,
      tourRingElement,
      tourBubbleElement,
      tourArrowElement
    );
  document.body.appendChild(tourLayerElement);
  const U = (q) => {
      if (P) return;
      P = true;
      clearInterval(S);
      tourLayerElement.remove();
      document.removeEventListener('keydown', f, true);
      window.removeEventListener('resize', M);
      if (q)
        try {
          localStorage.setItem('tour-done-' + o, '1');
        } catch {}
      if (active?.id === o) active = null;
    },
    f = (event) => {
      const y = steps[z];
      if (y?.wait?.hotkey && matchHotkey(event, y.wait.hotkey)) {
        setTimeout(() => I(z + 1), 250);
        return;
      }
      if (event.key === 'Escape') (event.preventDefault(), event.stopPropagation(), U(false));
      else {
        if ((event.key === 'ArrowRight' || event.key === 'Enter') && !y?.wait)
          (event.preventDefault(), event.stopPropagation(), I(z + 1));
        else event.key === 'ArrowLeft' && (event.preventDefault(), event.stopPropagation(), I(z - 1));
      }
    };
  document.addEventListener('keydown', f, true);
  window.addEventListener('resize', () => M());
  const s = (q) => {
    if (!q.target) return null;
    const y = typeof q.target === 'function' ? q.target() : document.querySelector(q.target);
    if (!y) return null;
    const H = y.getBoundingClientRect();
    return H.width > 0 && H.height > 0 ? y : null;
  };
  function M() {
    if (P) return;
    const q = innerWidth,
      y = innerHeight,
      c = n ? n.getBoundingClientRect() : null;
    if (!c) {
      Object.assign(g[0].style, {
        left: '0',
        top: '0',
        width: q + 'px',
        height: y + 'px',
      });
      for (const N of g.slice(1)) N.style.width = '0';
      tourRingElement.style.display = 'none';
      tourArrowElement.style.display = 'none';
      const R = tourBubbleElement.getBoundingClientRect();
      Object.assign(tourBubbleElement.style, {
        left: Math.round((q - R.width) / 2) + 'px',
        top: Math.round((y - R.height) / 2) + 'px',
      });
      return;
    }
    const Q = Math.max(0, c.left - j),
      K = Math.max(0, c.top - j),
      Z = Math.min(q, c.right + j),
      Y = Math.min(y, c.bottom + j);
    Object.assign(g[0].style, {
      left: '0',
      top: '0',
      width: q + 'px',
      height: K + 'px',
    });
    Object.assign(g[1].style, {
      left: '0',
      top: Y + 'px',
      width: q + 'px',
      height: Math.max(0, y - Y) + 'px',
    });
    Object.assign(g[2].style, {
      left: '0',
      top: K + 'px',
      width: Q + 'px',
      height: Y - K + 'px',
    });
    Object.assign(g[3].style, {
      left: Z + 'px',
      top: K + 'px',
      width: Math.max(0, q - Z) + 'px',
      height: Y - K + 'px',
    });
    tourRingElement.style.display = '';
    Object.assign(tourRingElement.style, {
      left: Q + 'px',
      top: K + 'px',
      width: Z - Q + 'px',
      height: Y - K + 'px',
    });
    const G = tourBubbleElement.getBoundingClientRect(),
      t = 16,
      A = [
        ['right', q - Z, () => [Z + t, clamp(K + (Y - K) / 2 - G.height / 2, 10, y - G.height - 10)]],
        ['bottom', y - Y, () => [clamp(Q + (Z - Q) / 2 - G.width / 2, 10, q - G.width - 10), Y + t]],
        [
          'left',
          Q,
          () => [Q - t - G.width, clamp(K + (Y - K) / 2 - G.height / 2, 10, y - G.height - 10)],
        ],
        ['top', K, () => [clamp(Q + (Z - Q) / 2 - G.width / 2, 10, q - G.width - 10), K - t - G.height]],
      ],
      v = A.filter(([k, B]) => B >= (k === 'left' || k === 'right' ? G.width : G.height) + t + 10),
      [V, , a] = v[0] || ['center', 0, () => [(q - G.width) / 2, (y - G.height) / 2]],
      [d, C] = a();
    Object.assign(tourBubbleElement.style, {
      left: Math.round(d) + 'px',
      top: Math.round(C) + 'px',
    });
    tourArrowElement.style.display = V === 'center' ? 'none' : '';
    tourArrowElement.className = 'tour-arrow ' + V;
    const L =
        V === 'right'
          ? d - 8
          : V === 'left'
            ? d + G.width - 8
            : clamp(Q + (Z - Q) / 2 - 8, d + 12, d + G.width - 28),
      w =
        V === 'bottom'
          ? C - 8
          : V === 'top'
            ? C + G.height - 8
            : clamp(K + (Y - K) / 2 - 8, C + 12, C + G.height - 28);
    Object.assign(tourArrowElement.style, {
      left: Math.round(L) + 'px',
      top: Math.round(w) + 'px',
    });
  }
  async function I(q) {
    if (P) return;
    if (q < 0) return;
    if (q >= steps.length) return U(true);
    z = q;
    const y = steps[z];
    clearInterval(S);
    document.querySelector('.ctxmenu')?.remove();
    n?.removeEventListener('click', u, true);
    n = null;
    if (y.module && D) await D(y.module, y.params || {});
    for (let c = 0; c < 40 && !(n = s(y)) && y.target; c++) await new Promise((Q) => setTimeout(Q, 100));
    if (P) return;
    if (n) {
      n.scrollIntoView?.({
        block: 'nearest',
        behavior: 'instant',
      });
      if (y.wait === 'click') n.addEventListener('click', u, true);
    }
    const H = typeof y.text === 'function' ? y.text() : y.text;
    clear(
      tourBubbleElement,
      h(
        'div',
        {
          class: 'row',
          style: {
            gap: '8px',
            alignItems: 'center',
          },
        },
        y.icon
          ? h(
              'span',
              {
                class: 'tour-ic',
              },
              icon(y.icon, 18)
            )
          : null,
        h(
          'b',
          {
            class: 'grow',
          },
          y.title
        ),
        h(
          'span',
          {
            class: 'tiny muted',
          },
          z + 1 + ' / ' + steps.length
        )
      ),
      h(
        'div',
        {
          class: 'small tour-text',
        },
        H
      ),
      y.keys
        ? h(
            'div',
            {
              class: 'row wrap',
              style: {
                gap: '6px',
                marginTop: '8px',
              },
            },
            [].concat(y.keys).map((Q) => keycaps(Q))
          )
        : null,
      y.wait
        ? h(
            'div',
            {
              class: 'tiny tour-try',
            },
            icon('mouse-pointer-click', 13),
            y.wait === 'click'
              ? ' Попробуйте: нажмите на подсвеченное'
              : ' Попробуйте: нажмите ' + y.wait.hotkey
          )
        : null,
      y.choices
        ? h(
            'div',
            {
              class: 'row wrap',
              style: {
                gap: '6px',
                marginTop: '10px',
              },
            },
            y.choices.map((Q) =>
              btn(Q.label, {
                cls: 'sm',
                icon: Q.icon,
                onClick: () => {
                  U(true);
                  startTour(Q.tour, {
                    navigate: D,
                  });
                },
              })
            )
          )
        : null,
      h(
        'div',
        {
          class: 'row',
          style: {
            gap: '6px',
            marginTop: '12px',
          },
        },
        h(
          'button',
          {
            class: 'btn sm ghost',
            type: 'button',
            onClick: () => U(z === steps.length - 1),
          },
          z === steps.length - 1 ? 'Закрыть' : 'Пропустить тур'
        ),
        h('span', {
          class: 'grow',
        }),
        z > 0
          ? btn('Назад', {
              cls: 'sm',
              onClick: () => I(z - 1),
            })
          : null,
        btn(z === steps.length - 1 ? 'Готово' : y.wait ? 'Пропустить шаг' : 'Далее', {
          cls: 'sm primary',
          onClick: () => I(z + 1),
        })
      )
    );
    requestAnimationFrame(M);
    S = setInterval(M, 300);
  }
  function u() {
    setTimeout(() => I(z + 1), 350);
  }
  I(0);
  return {
    id: o,
    stop: U,
  };
}
const clamp = (o, l, D) => Math.max(l, Math.min(D, o));
