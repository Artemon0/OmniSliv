import { h, icon } from './ui.js';
const MIN = 0.1,
  MAX = 16;
export function openImageViewer(o, l = 0) {
  if (!o.length) return;
  let D = Math.max(0, Math.min(l, o.length - 1)),
    W = 1,
    J = 1,
    z = 0,
    P = 0,
    n = 0,
    S = true,
    j = null;
  const ivImgElement = h('img', {
      class: 'iv-img',
      alt: '',
      draggable: false,
    }),
    ivStageElement = h(
      'div',
      {
        class: 'iv-stage',
      },
      ivImgElement
    ),
    ivPctButton = h('button', {
      class: 'iv-pct',
      title: 'Масштаб: щелчок — 100 %',
    }),
    ivTitleElement = h('div', {
      class: 'iv-title ellipsis',
    }),
    ivCountElement = h('div', {
      class: 'iv-count',
    }),
    f = (V, a, d) =>
      h(
        'button',
        {
          class: 'iv-btn',
          title: a,
          onClick: (event) => {
            event.stopPropagation();
            d();
          },
        },
        icon(V, 18)
      ),
    s = f('download', 'Сохранить', () => o[D].onSave?.()),
    ivNavButton = h(
      'button',
      {
        class: 'iv-nav prev',
        title: 'Предыдущая (←)',
        onClick: (event) => {
          event.stopPropagation();
          G(-1);
        },
      },
      icon('chevron-left', 28)
    ),
    ivNavButton2 = h(
      'button',
      {
        class: 'iv-nav next',
        title: 'Следующая (→)',
        onClick: (event) => {
          event.stopPropagation();
          G(1);
        },
      },
      icon('chevron-right', 28)
    ),
    ivBarElement = h(
      'div',
      {
        class: 'iv-bar',
        onClick: (event) => event.stopPropagation(),
      },
      ivTitleElement,
      ivCountElement,
      h('div', {
        class: 'grow',
      }),
      f('zoom-out', 'Отдалить (−)', () => Z(1 / 1.25)),
      ivPctButton,
      f('zoom-in', 'Приблизить (+)', () => Z(1.25)),
      f('maximize', 'По размеру окна (0)', () => r()),
      f('rotate-cw', 'Повернуть (R)', () => {
        n = (n + 90) % 360;
        r();
      }),
      s,
      f('x', 'Закрыть (Esc)', () => v())
    ),
    element = h(
      'div',
      {
        class: 'iv',
        tabIndex: -1,
      },
      ivStageElement,
      ivBarElement,
      ivNavButton,
      ivNavButton2
    );
  ivPctButton.addEventListener('click', (event) => {
    event.stopPropagation();
    K(1, H());
  });
  const H = () => ({
    x: ivStageElement.clientWidth / 2,
    y: ivStageElement.clientHeight / 2,
  });
  function c() {
    const naturalWidth = ivImgElement.naturalWidth,
      naturalHeight = ivImgElement.naturalHeight;
    ivImgElement.style.transform =
      'translate(' +
      z +
      'px, ' +
      P +
      'px) scale(' +
      W +
      ') translate(' +
      naturalWidth / 2 +
      'px, ' +
      naturalHeight / 2 +
      'px) rotate(' +
      n +
      'deg) translate(' +
      -naturalWidth / 2 +
      'px, ' +
      -naturalHeight / 2 +
      'px)';
    ivPctButton.textContent = Math.round(W * 100) + ' %';
    element.classList.toggle('zoomed', W > J * 1.01);
  }
  function Q() {
    const V = ivImgElement.naturalWidth || 1,
      a = ivImgElement.naturalHeight || 1;
    return n % 180
      ? {
          w: a,
          h: V,
        }
      : {
          w: V,
          h: a,
        };
  }
  function r() {
    const V = Q();
    J = Math.min(1, (ivStageElement.clientWidth - 40) / V.w, (ivStageElement.clientHeight - 40) / V.h);
    W = J;
    S = true;
    z = (ivStageElement.clientWidth - ivImgElement.naturalWidth * W) / 2;
    P = (ivStageElement.clientHeight - ivImgElement.naturalHeight * W) / 2;
    c();
  }
  function K(V, a) {
    V = Math.max(MIN, Math.min(MAX, V));
    const d = V / W;
    z = a.x - (a.x - z) * d;
    P = a.y - (a.y - P) * d;
    W = V;
    S = false;
    c();
  }
  const Z = (V, a = H()) => K(W * V, a);
  function Y() {
    const V = o[D];
    ivTitleElement.textContent = V.name || '';
    ivCountElement.textContent = o.length > 1 ? D + 1 + ' из ' + o.length : '';
    ivNavButton.hidden = ivNavButton2.hidden = o.length < 2;
    s.hidden = !V.onSave;
    n = 0;
    ivImgElement.style.opacity = '0';
    ivImgElement.onload = () => {
      ivImgElement.style.opacity = '1';
      r();
    };
    ivImgElement.src = V.url;
  }
  function G(V) {
    if (o.length < 2) return;
    D = (D + V + o.length) % o.length;
    Y();
  }
  ivStageElement.addEventListener(
    'wheel',
    (event) => {
      event.preventDefault();
      const a = ivStageElement.getBoundingClientRect();
      Z(Math.exp(-event.deltaY * (event.ctrlKey ? 0.01 : 0.0018)), {
        x: event.clientX - a.left,
        y: event.clientY - a.top,
      });
    },
    {
      passive: false,
    }
  );
  ivStageElement.addEventListener('dblclick', (event) => {
    const a = ivStageElement.getBoundingClientRect(),
      d = {
        x: event.clientX - a.left,
        y: event.clientY - a.top,
      };
    if (W > J * 1.01) r();
    else K(Math.max(1, J * 2.5), d);
  });
  ivStageElement.addEventListener('pointerdown', (event) => {
    if (event.button !== 0) return;
    j = {
      sx: event.clientX,
      sy: event.clientY,
      x: z,
      y: P,
      moved: false,
    };
    ivStageElement.setPointerCapture(event.pointerId);
  });
  ivStageElement.addEventListener('pointermove', (event) => {
    if (!j) return;
    const a = event.clientX - j.sx,
      d = event.clientY - j.sy;
    if (Math.abs(a) + Math.abs(d) > 3) j.moved = true;
    z = j.x + a;
    P = j.y + d;
    S = false;
    c();
  });
  ivStageElement.addEventListener('pointerup', (event) => {
    if (j && !j.moved && event.target === ivStageElement) v();
    j = null;
  });
  function t(event) {
    if (event.key === 'Escape') v();
    else {
      if (event.key === 'ArrowLeft') G(-1);
      else {
        if (event.key === 'ArrowRight') G(1);
        else {
          if (event.key === '+' || event.key === '=') Z(1.25);
          else {
            if (event.key === '-') Z(1 / 1.25);
            else {
              if (event.key === '0') r();
              else {
                if (event.key.toLowerCase() === 'r' || event.key.toLowerCase() === 'к')
                  ((n = (n + 90) % 360), r());
                else return;
              }
            }
          }
        }
      }
    }
    event.preventDefault();
    event.stopPropagation();
  }
  const A = () => {
    if (S) r();
  };
  function v() {
    window.removeEventListener('keydown', t, true);
    window.removeEventListener('resize', A);
    element.remove();
  }
  window.addEventListener('keydown', t, true);
  window.addEventListener('resize', A);
  document.body.appendChild(element);
  window.lucide?.createIcons?.();
  element.focus();
  Y();
  return {
    close: v,
  };
}
