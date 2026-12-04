import { api } from '../api.js';
import {
  h,
  clear,
  icon,
  btn,
  iconBtn,
  debounce,
  promptDialog,
  confirmDialog,
  guard,
  toast,
  relTime,
  ctxMenu,
  keyOf,
  drawArrow,
} from '../ui.js';
const TOOLS = [
    ['select', 'mouse-pointer-2', 'Выделение и перемещение (V)'],
    ['hand', 'hand', 'Рука — панорама (H / пробел)'],
    ['pen', 'pen-line', 'Перо (P)'],
    ['marker', 'highlighter', 'Маркер (M)'],
    ['eraser', 'eraser', 'Ластик (E)'],
    ['line', 'minus', 'Линия (L)'],
    ['arrow', 'move-up-right', 'Стрелка (A)'],
    ['rect', 'square', 'Прямоугольник (R)'],
    ['ellipse', 'circle', 'Эллипс (O)'],
    ['text', 'type', 'Текст (T)'],
    ['sticky', 'sticky-note', 'Стикер (S)'],
  ],
  KEYS = {
    v: 'select',
    h: 'hand',
    p: 'pen',
    m: 'marker',
    e: 'eraser',
    l: 'line',
    a: 'arrow',
    r: 'rect',
    o: 'ellipse',
    t: 'text',
    s: 'sticky',
  },
  PALETTE = [
    '#e6e8ef',
    '#1b1e27',
    '#ef4444',
    '#f59e0b',
    '#eab308',
    '#22c55e',
    '#14b8a6',
    '#3b82f6',
    '#7c5cff',
    '#ec4899',
  ];
let disposeKeys = null;
export default {
  async mount(root) {
    let l = [],
      D = null,
      W = {
        x: 0,
        y: 0,
        z: 1,
      },
      J = 'pen',
      z = PALETTE[8],
      P = 4,
      n = false,
      S = new Set(),
      j = [],
      g = [],
      m = null,
      X = false,
      F = false;
    const bdCanvasElement = h('canvas', {
        class: 'bd-canvas',
      }),
      f = bdCanvasElement.getContext('2d'),
      i = h('div', {
        class: 'list',
      }),
      bdToolsElement = h('div', {
        class: 'bd-tools',
      }),
      bdPropsElement = h('div', {
        class: 'bd-props',
      }),
      I = h('span', {
        class: 'small mono',
        style: {
          minWidth: '48px',
          textAlign: 'center',
        },
      }),
      u = h('b', {
        class: 'ellipsis',
      }),
      q = h('span', {
        class: 'tiny muted',
      }),
      bdSideElement = h(
        'div',
        {
          class: 'bd-side',
        },
        h(
          'div',
          {
            class: 'row between',
            style: {
              padding: '12px',
            },
          },
          h(
            'h3',
            {
              style: {
                margin: 0,
              },
            },
            'Доски'
          ),
          iconBtn('plus', 'Новая доска', () => pz(), 'primary')
        ),
        i
      );
    clear(
      root,
      h(
        'div',
        {
          class: 'bd',
        },
        bdSideElement,
        h(
          'div',
          {
            class: 'bd-main',
          },
          h(
            'div',
            {
              class: 'toolbar',
            },
            iconBtn('panel-left', 'Список досок', () => bdSideElement.classList.toggle('hidden')),
            u,
            q,
            h('div', {
              class: 'grow',
            }),
            iconBtn('undo-2', 'Отменить (Ctrl+Z)', () => N()),
            iconBtn('redo-2', 'Повторить (Ctrl+Y)', () => k()),
            h('div', {
              class: 'sep-v',
            }),
            iconBtn('zoom-out', 'Отдалить', () => O(0.8)),
            I,
            iconBtn('zoom-in', 'Приблизить', () => O(1.25)),
            iconBtn('scan', 'Показать всё', () => p1()),
            iconBtn('locate', 'В начало координат', () => {
              W = {
                x: 0,
                y: 0,
                z: 1,
              };
              A();
            }),
            h('div', {
              class: 'sep-v',
            }),
            iconBtn('image-down', 'Экспорт PNG', () => pS())
          ),
          h(
            'div',
            {
              class: 'bd-stage',
            },
            bdCanvasElement,
            bdToolsElement,
            bdPropsElement
          )
        )
      )
    );
    const c = (pg, pm) => ({
        x: (pg - bdCanvasElement.clientWidth / 2) / W.z + W.x,
        y: (pm - bdCanvasElement.clientHeight / 2) / W.z + W.y,
      }),
      Q = (pg) => {
        if (pg.bb) return pg.bb;
        let pm;
        if (pg.type === 'stroke') {
          let px = Infinity,
            pX = Infinity,
            pF = -Infinity,
            pU = -Infinity;
          for (let pf = 0; pf < pg.pts.length; pf += 2) {
            px = Math.min(px, pg.pts[pf]);
            pF = Math.max(pF, pg.pts[pf]);
            pX = Math.min(pX, pg.pts[pf + 1]);
            pU = Math.max(pU, pg.pts[pf + 1]);
          }
          pm = {
            x1: px - pg.w,
            y1: pX - pg.w,
            x2: pF + pg.w,
            y2: pU + pg.w,
          };
        } else {
          if (pg.type === 'text') {
            const pi = pg.text.split('\n');
            pm = {
              x1: pg.x,
              y1: pg.y,
              x2: pg.x + Math.max(...pi.map((ps) => ps.length)) * pg.size * 0.6,
              y2: pg.y + pi.length * pg.size * 1.25,
            };
          } else
            pm = {
              x1: Math.min(pg.x1, pg.x2) - pg.w,
              y1: Math.min(pg.y1, pg.y2) - pg.w,
              x2: Math.max(pg.x1, pg.x2) + pg.w,
              y2: Math.max(pg.y1, pg.y2) + pg.w,
            };
        }
        Object.defineProperty(pg, 'bb', {
          value: pm,
          writable: true,
          enumerable: false,
          configurable: true,
        });
        return pm;
      },
      r = (pg) => {
        pg.bb = null;
      },
      K = (pg, pm) => pg.x1 <= pm.x2 && pg.x2 >= pm.x1 && pg.y1 <= pm.y2 && pg.y2 >= pm.y1,
      Z = (pg, pm, pX, pF, pU, pf) => {
        const pi = pU - pX,
          ps = pf - pF,
          pM =
            pi || ps
              ? Math.max(0, Math.min(1, ((pg - pX) * pi + (pm - pF) * ps) / (pi * pi + ps * ps)))
              : 0;
        return Math.hypot(pg - (pX + pM * pi), pm - (pF + pM * ps));
      };
    function Y(pg, pm, px) {
      const pX = Q(pg);
      if (pm.x < pX.x1 - px || pm.x > pX.x2 + px || pm.y < pX.y1 - px || pm.y > pX.y2 + px) return false;
      if (pg.type === 'stroke') {
        for (let pF = 2; pF < pg.pts.length; pF += 2)
          if (Z(pm.x, pm.y, pg.pts[pF - 2], pg.pts[pF - 1], pg.pts[pF], pg.pts[pF + 1]) < pg.w / 2 + px)
            return true;
        return pg.pts.length === 2 && Math.hypot(pm.x - pg.pts[0], pm.y - pg.pts[1]) < pg.w + px;
      }
      if (pg.type === 'line' || pg.type === 'arrow')
        return Z(pm.x, pm.y, pg.x1, pg.y1, pg.x2, pg.y2) < pg.w / 2 + px;
      if (pg.type === 'rect' && !pg.fill && pg.type !== 'sticky') {
        const {
          x1: pU,
          y1: pf,
          x2: pi,
          y2: ps,
        } = {
          x1: Math.min(pg.x1, pg.x2),
          y1: Math.min(pg.y1, pg.y2),
          x2: Math.max(pg.x1, pg.x2),
          y2: Math.max(pg.y1, pg.y2),
        };
        return (
          Math.min(Math.abs(pm.x - pU), Math.abs(pm.x - pi), Math.abs(pm.y - pf), Math.abs(pm.y - ps)) <
            pg.w + px || false
        );
      }
      return true;
    }
    function G() {
      const pg = devicePixelRatio || 1;
      bdCanvasElement.width = bdCanvasElement.clientWidth * pg;
      bdCanvasElement.height = bdCanvasElement.clientHeight * pg;
      A();
    }
    new ResizeObserver(G).observe(bdCanvasElement);
    let t = 0;
    function A() {
      if (t) return;
      t = requestAnimationFrame(() => {
        t = 0;
        v(f, bdCanvasElement.clientWidth, bdCanvasElement.clientHeight, W, true);
        I.textContent = Math.round(W.z * 100) + '%';
      });
    }
    function v(pg, pm, px, pX, pF) {
      const pU = pF ? devicePixelRatio || 1 : 1;
      pg.setTransform(pU, 0, 0, pU, 0, 0);
      const pf = document.documentElement.dataset.theme !== 'light';
      pg.fillStyle = pf ? '#0f1117' : '#fbfbfd';
      pg.fillRect(0, 0, pm, px);
      if (pF) V(pg, pm, px, pX, pf);
      pg.save();
      pg.translate(pm / 2, px / 2);
      pg.scale(pX.z, pX.z);
      pg.translate(-pX.x, -pX.y);
      const pi = {
        x1: pX.x - pm / 2 / pX.z,
        y1: pX.y - px / 2 / pX.z,
        x2: pX.x + pm / 2 / pX.z,
        y2: pX.y + px / 2 / pX.z,
      };
      for (const ps of D?.elements || []) if (K(Q(ps), pi)) d(pg, ps, pf);
      if (m?.el) d(pg, m.el, pf);
      if (pF) {
        pg.lineWidth = 1 / pX.z;
        pg.setLineDash([5 / pX.z, 4 / pX.z]);
        pg.strokeStyle = '#7c5cff';
        for (const pM of D?.elements || [])
          if (S.has(pM)) {
            const pI = Q(pM);
            pg.strokeRect(
              pI.x1 - 4 / pX.z,
              pI.y1 - 4 / pX.z,
              pI.x2 - pI.x1 + 8 / pX.z,
              pI.y2 - pI.y1 + 8 / pX.z
            );
          }
        if (m?.marquee) {
          const pu = m.marquee;
          pg.strokeRect(pu.x1, pu.y1, pu.x2 - pu.x1, pu.y2 - pu.y1);
        }
        pg.setLineDash([]);
      }
      pg.restore();
    }
    function V(pg, pm, px, pX, pF) {
      let pU = 40 * pX.z;
      while (pU < 18) pU *= 4;
      const pf = (((pm / 2 - pX.x * pX.z) % pU) + pU) % pU,
        pi = (((px / 2 - pX.y * pX.z) % pU) + pU) % pU;
      pg.fillStyle = pF ? 'rgba(255,255,255,0.07)' : 'rgba(0,0,0,0.09)';
      for (let ps = pf; ps < pm; ps += pU)
        for (let pM = pi; pM < px; pM += pU) pg.fillRect(ps - 1, pM - 1, 2, 2);
    }
    function a(pg, pm) {
      if (!pm && pg === '#e6e8ef') return '#1b1e27';
      if (pm && pg === '#1b1e27') return '#e6e8ef';
      return pg;
    }
    function d(pg, pm, px) {
      pg.lineCap = 'round';
      pg.lineJoin = 'round';
      const pX = a(pm.c, px);
      pg.strokeStyle = pX;
      pg.fillStyle = pX;
      pg.lineWidth = pm.w;
      pg.globalAlpha = pm.alpha ?? 1;
      if (pm.type === 'stroke') {
        const pts = pm.pts;
        pg.beginPath();
        if (pts.length === 2) (pg.arc(pts[0], pts[1], pm.w / 2, 0, Math.PI * 2), pg.fill());
        else {
          pg.moveTo(pts[0], pts[1]);
          for (let pU = 2; pU < pts.length - 2; pU += 2)
            pg.quadraticCurveTo(
              pts[pU],
              pts[pU + 1],
              (pts[pU] + pts[pU + 2]) / 2,
              (pts[pU + 1] + pts[pU + 3]) / 2
            );
          pg.lineTo(pts[pts.length - 2], pts[pts.length - 1]);
          pg.stroke();
        }
      } else {
        if (pm.type === 'line')
          (pg.beginPath(), pg.moveTo(pm.x1, pm.y1), pg.lineTo(pm.x2, pm.y2), pg.stroke());
        else {
          if (pm.type === 'arrow') drawArrow(pg, pm.x1, pm.y1, pm.x2, pm.y2, pm.w);
          else {
            if (pm.type === 'rect' || pm.type === 'sticky') {
              const pf = Math.min(pm.x1, pm.x2),
                pi = Math.min(pm.y1, pm.y2),
                ps = Math.abs(pm.x2 - pm.x1),
                pM = Math.abs(pm.y2 - pm.y1);
              if (pm.type === 'sticky')
                ((pg.fillStyle = pm.c),
                  (pg.globalAlpha = 0.9),
                  (pg.shadowColor = 'rgba(0,0,0,.25)'),
                  (pg.shadowBlur = 12),
                  pg.fillRect(pf, pi, ps, pM),
                  (pg.shadowBlur = 0),
                  (pg.globalAlpha = 1),
                  (pg.fillStyle = '#1b1e27'),
                  (pg.font = (pm.size || 18) + 'px "Segoe UI", sans-serif'),
                  C(pg, pm.text || '', pf + 12, pi + 10, ps - 24, (pm.size || 18) * 1.3));
              else {
                if (pm.fill)
                  ((pg.globalAlpha = 0.25),
                    pg.fillRect(pf, pi, ps, pM),
                    (pg.globalAlpha = 1),
                    pg.strokeRect(pf, pi, ps, pM));
                else pg.strokeRect(pf, pi, ps, pM);
              }
            } else {
              if (pm.type === 'ellipse')
                (pg.beginPath(),
                  pg.ellipse(
                    (pm.x1 + pm.x2) / 2,
                    (pm.y1 + pm.y2) / 2,
                    Math.abs(pm.x2 - pm.x1) / 2,
                    Math.abs(pm.y2 - pm.y1) / 2,
                    0,
                    0,
                    Math.PI * 2
                  ),
                  pm.fill && ((pg.globalAlpha = 0.25), pg.fill(), (pg.globalAlpha = 1)),
                  pg.stroke());
              else
                pm.type === 'text' &&
                  ((pg.font = pm.size + 'px "Segoe UI", sans-serif'),
                  (pg.textBaseline = 'top'),
                  pm.text
                    .split('\n')
                    .forEach((pI, pu) => pg.fillText(pI, pm.x, pm.y + pu * pm.size * 1.25)));
            }
          }
        }
      }
      pg.globalAlpha = 1;
    }
    function C(pg, pm, px, pX, pF, pU) {
      pg.textBaseline = 'top';
      let pf = pX;
      for (const pi of pm.split('\n')) {
        let ps = '';
        for (const pM of pi.split(' ')) {
          const pI = ps ? ps + ' ' + pM : pM;
          if (pg.measureText(pI).width > pF && ps) (pg.fillText(ps, px, pf), (pf += pU), (ps = pM));
          else ps = pI;
        }
        pg.fillText(ps, px, pf);
        pf += pU;
      }
    }
    const L = () => JSON.stringify(D.elements);
    function w(pg) {
      j.push(pg);
      if (j.length > 200) j.shift();
      g = [];
      pE();
    }
    function R(pg) {
      D.elements = JSON.parse(pg);
      S.clear();
      pE();
      A();
    }
    const N = () => {
        j.length && (g.push(L()), R(j.pop()));
      },
      k = () => {
        g.length && (j.push(L()), R(g.pop()));
      };
    bdCanvasElement.addEventListener('pointerdown', (pg) => {
      if (!D) return;
      bdCanvasElement.setPointerCapture(pg.pointerId);
      const pm = bdCanvasElement.getBoundingClientRect(),
        px = pg.clientX - pm.left,
        pX = pg.clientY - pm.top,
        pF = c(px, pX),
        pU = pg.button === 1 || F ? 'hand' : pg.button === 2 ? null : J;
      if (!pU) return;
      if (pU === 'hand') {
        m = {
          mode: 'pan',
          sx: px,
          sy: pX,
          vx: W.x,
          vy: W.y,
        };
        bdCanvasElement.style.cursor = 'grabbing';
        return;
      }
      const pf = L();
      if (pU === 'pen' || pU === 'marker')
        m = {
          mode: 'draw',
          before: pf,
          el: {
            type: 'stroke',
            pts: [e(pF.x), e(pF.y)],
            c: z,
            w: pU === 'marker' ? P * 4 : P,
            alpha: pU === 'marker' ? 0.35 : 1,
          },
        };
      else {
        if (['line', 'arrow', 'rect', 'ellipse', 'sticky'].includes(pU))
          m = {
            mode: 'shape',
            before: pf,
            el: {
              type: pU,
              x1: pF.x,
              y1: pF.y,
              x2: pF.x,
              y2: pF.y,
              c: pU === 'sticky' ? '#fde68a' : z,
              w: P,
              fill: n,
              text: '',
              size: 18,
            },
          };
        else {
          if (pU === 'eraser')
            ((m = {
              mode: 'erase',
              before: pf,
              removed: false,
            }),
              T(pF));
          else {
            if (pU === 'text') p5(pF, px, pX);
            else {
              if (pU === 'select') {
                const pi = 6 / W.z,
                  ps = [...D.elements].reverse().find((pM) => Y(pM, pF, pi));
                if (ps) {
                  if (!S.has(ps)) {
                    if (!pg.shiftKey) S.clear();
                    S.add(ps);
                  }
                  m = {
                    mode: 'move',
                    before: pf,
                    last: pF,
                    moved: false,
                  };
                } else {
                  if (!pg.shiftKey) S.clear();
                  m = {
                    mode: 'marquee',
                    marquee: {
                      x1: pF.x,
                      y1: pF.y,
                      x2: pF.x,
                      y2: pF.y,
                    },
                    start: pF,
                  };
                }
                A();
              }
            }
          }
        }
      }
    });
    bdCanvasElement.addEventListener('pointermove', (pg) => {
      if (!m) return;
      const pm = bdCanvasElement.getBoundingClientRect(),
        px = pg.clientX - pm.left,
        pX = pg.clientY - pm.top,
        pF = c(px, pX);
      if (m.mode === 'pan') {
        W.x = m.vx - (px - m.sx) / W.z;
        W.y = m.vy - (pX - m.sy) / W.z;
        A();
        return;
      }
      if (m.mode === 'draw') {
        const pts = m.el.pts,
          pf = pg.getCoalescedEvents?.() || [];
        for (const pi of pf.length ? pf : [pg]) {
          const ps = c(pi.clientX - pm.left, pi.clientY - pm.top),
            pM = pts[pts.length - 2],
            pI = pts[pts.length - 1];
          if (Math.hypot(ps.x - pM, ps.y - pI) * W.z >= 0.75) pts.push(e(ps.x), e(ps.y));
        }
        r(m.el);
      } else {
        if (m.mode === 'shape') {
          let { x: pu, y: pq } = pF;
          if (
            pg.shiftKey &&
            (m.el.type === 'rect' || m.el.type === 'ellipse' || m.el.type === 'sticky')
          ) {
            const py = Math.max(Math.abs(pu - m.el.x1), Math.abs(pq - m.el.y1));
            pu = m.el.x1 + Math.sign(pu - m.el.x1) * py;
            pq = m.el.y1 + Math.sign(pq - m.el.y1) * py;
          }
          m.el.x2 = pu;
          m.el.y2 = pq;
          r(m.el);
        } else {
          if (m.mode === 'erase') T(pF);
          else {
            if (m.mode === 'move') {
              const pH = pF.x - m.last.x,
                pc = pF.y - m.last.y;
              for (const pQ of S) b(pQ, pH, pc);
              m.last = pF;
              m.moved = true;
            } else {
              if (m.mode === 'marquee') {
                const pr = m.start;
                m.marquee = {
                  x1: Math.min(pr.x, pF.x),
                  y1: Math.min(pr.y, pF.y),
                  x2: Math.max(pr.x, pF.x),
                  y2: Math.max(pr.y, pF.y),
                };
              }
            }
          }
        }
      }
      A();
    });
    const B = () => {
      if (!m) return;
      const pg = m;
      m = null;
      bdCanvasElement.style.cursor = '';
      if (pg.mode === 'draw' || pg.mode === 'shape') {
        const pm = pg.el;
        if (pg.mode === 'shape' && Math.hypot(pm.x2 - pm.x1, pm.y2 - pm.y1) < 3) {
          if (pm.type === 'sticky') ((pm.x2 = pm.x1 + 220), (pm.y2 = pm.y1 + 160));
          else {
            A();
            return;
          }
        }
        D.elements.push(pm);
        w(pg.before);
        if (pm.type === 'sticky') p7(pm);
      } else {
        if (pg.mode === 'erase' && pg.removed) w(pg.before);
        else {
          if (pg.mode === 'move' && pg.moved) w(pg.before);
          else {
            if (pg.mode === 'marquee') {
              for (const px of D.elements) if (K(Q(px), pg.marquee)) S.add(px);
            }
          }
        }
      }
      A();
    };
    bdCanvasElement.addEventListener('pointerup', B);
    bdCanvasElement.addEventListener('pointercancel', B);
    bdCanvasElement.addEventListener('dblclick', (pg) => {
      const pm = bdCanvasElement.getBoundingClientRect(),
        px = c(pg.clientX - pm.left, pg.clientY - pm.top),
        pX = [...(D?.elements || [])]
          .reverse()
          .find((pF) => (pF.type === 'text' || pF.type === 'sticky') && Y(pF, px, 4));
      if (pX?.type === 'sticky') p7(pX);
      else {
        if (pX?.type === 'text') p6(pX);
      }
    });
    bdCanvasElement.addEventListener('contextmenu', (pg) => {
      if (!S.size) return;
      ctxMenu(pg, [
        {
          label: 'Удалить',
          icon: 'trash-2',
          danger: true,
          onClick: p2,
        },
        {
          label: 'Дублировать',
          icon: 'copy',
          onClick: p3,
        },
        {
          label: 'Наверх',
          icon: 'bring-to-front',
          onClick: () => p4(1),
        },
        {
          label: 'Вниз',
          icon: 'send-to-back',
          onClick: () => p4(-1),
        },
        {
          label: 'Применить текущий цвет',
          icon: 'palette',
          onClick: () => {
            const pm = L();
            for (const px of S) px.c = z;
            w(pm);
            A();
          },
        },
      ]);
    });
    bdCanvasElement.addEventListener(
      'wheel',
      (pg) => {
        pg.preventDefault();
        const pm = bdCanvasElement.getBoundingClientRect();
        pg.ctrlKey ||
        (!pg.shiftKey &&
          Math.abs(pg.deltaY) > 0 &&
          !pg.deltaX &&
          pg.deltaMode === 0 &&
          Math.abs(pg.deltaY) >= 50)
          ? O(Math.exp(-pg.deltaY * 0.0015), pg.clientX - pm.left, pg.clientY - pm.top)
          : ((W.x += (pg.shiftKey ? pg.deltaY : pg.deltaX) / W.z),
            (W.y += (pg.shiftKey ? 0 : pg.deltaY) / W.z),
            A());
      },
      {
        passive: false,
      }
    );
    const e = (pg) => Math.round(pg * 10) / 10;
    function b(pg, pm, px) {
      if (pg.type === 'stroke')
        for (let pX = 0; pX < pg.pts.length; pX += 2) {
          pg.pts[pX] += pm;
          pg.pts[pX + 1] += px;
        }
      else
        pg.type === 'text'
          ? ((pg.x += pm), (pg.y += px))
          : ((pg.x1 += pm), (pg.y1 += px), (pg.x2 += pm), (pg.y2 += px));
      r(pg);
    }
    function T(pg) {
      const pm = Math.max(6, P * 2) / W.z,
        px = D.elements.length;
      D.elements = D.elements.filter((pX) => !Y(pX, pg, pm));
      D.elements.length !== px && ((m.removed = true), A());
    }
    function O(pg, pm = bdCanvasElement.clientWidth / 2, px = bdCanvasElement.clientHeight / 2) {
      const pX = c(pm, px);
      W.z = Math.max(0.02, Math.min(12, W.z * pg));
      const pF = c(pm, px);
      W.x += pX.x - pF.x;
      W.y += pX.y - pF.y;
      A();
    }
    function p0() {
      if (!D?.elements.length) return null;
      return D.elements.map(Q).reduce((pg, pm) => ({
        x1: Math.min(pg.x1, pm.x1),
        y1: Math.min(pg.y1, pm.y1),
        x2: Math.max(pg.x2, pm.x2),
        y2: Math.max(pg.y2, pm.y2),
      }));
    }
    function p1() {
      const pg = p0();
      if (!pg) return;
      W.x = (pg.x1 + pg.x2) / 2;
      W.y = (pg.y1 + pg.y2) / 2;
      W.z = Math.max(
        0.02,
        Math.min(
          4,
          Math.min(
            bdCanvasElement.clientWidth / (pg.x2 - pg.x1 + 80),
            bdCanvasElement.clientHeight / (pg.y2 - pg.y1 + 80)
          )
        )
      );
      A();
    }
    function p2() {
      if (!S.size) return;
      const pg = L();
      D.elements = D.elements.filter((pm) => !S.has(pm));
      S.clear();
      w(pg);
      A();
    }
    function p3() {
      const pg = L(),
        pm = [...S].map((px) => {
          const parsed = JSON.parse(JSON.stringify(px));
          b(parsed, 20, 20);
          return parsed;
        });
      D.elements.push(...pm);
      S = new Set(pm);
      w(pg);
      A();
    }
    function p4(pg) {
      const pm = L(),
        px = D.elements.filter((pF) => S.has(pF)),
        pX = D.elements.filter((pF) => !S.has(pF));
      D.elements = pg > 0 ? [...pX, ...px] : [...px, ...pX];
      w(pm);
      A();
    }
    async function p5(pg) {
      const pm = await promptDialog('Текст', '', 'Введите текст', {
        multiline: true,
      });
      if (!pm) return;
      const px = L();
      D.elements.push({
        type: 'text',
        x: pg.x,
        y: pg.y,
        text: pm,
        c: z,
        size: Math.max(12, P * 5),
        w: 0,
      });
      w(px);
      A();
    }
    async function p6(pg) {
      const pm = await promptDialog('Изменить текст', pg.text, '', {
        multiline: true,
      });
      if (pm === null) return;
      const px = L();
      pg.text = pm;
      r(pg);
      w(px);
      A();
    }
    async function p7(pg) {
      const pm = await promptDialog('Текст стикера', pg.text || '', '', {
        multiline: true,
      });
      if (pm === null) return;
      const px = L();
      pg.text = pm;
      w(px);
      A();
    }
    const p8 = (pg) => {
      if (!root.classList.contains('active') || pg.target.closest('input, textarea, .modal')) return;
      if (pg.code === 'Space') {
        F = pg.type === 'keydown';
        bdCanvasElement.style.cursor = F ? 'grab' : '';
        pg.preventDefault();
        return;
      }
      if (pg.type !== 'keydown') return;
      const pm = keyOf(pg);
      if (pg.ctrlKey && pm === 'z') (pg.preventDefault(), pg.shiftKey ? k() : N());
      else {
        if (pg.ctrlKey && pm === 'y') (pg.preventDefault(), k());
        else {
          if (pg.ctrlKey && pm === 'd') (pg.preventDefault(), p3());
          else {
            if (pg.ctrlKey && pm === 'a') (pg.preventDefault(), (S = new Set(D.elements)), A());
            else {
              if (pm === 'delete' || pm === 'backspace') p2();
              else {
                if (pm === 'escape') (S.clear(), A());
                else {
                  if (!pg.ctrlKey && KEYS[pm]) p9(KEYS[pm]);
                  else {
                    if (pm === '+' || pm === '=') O(1.25);
                    else {
                      if (pm === '-') O(0.8);
                    }
                  }
                }
              }
            }
          }
        }
      }
    };
    document.addEventListener('keydown', p8);
    document.addEventListener('keyup', p8);
    disposeKeys = () => {
      document.removeEventListener('keydown', p8);
      document.removeEventListener('keyup', p8);
    };
    root.addEventListener('paste', (pg) => {
      const pm = pg.clipboardData?.getData('text');
      if (pm && D) {
        const px = L();
        D.elements.push({
          type: 'text',
          x: W.x,
          y: W.y,
          text: pm,
          c: z,
          size: 20,
          w: 0,
        });
        w(px);
        A();
      }
    });
    function p9(pg) {
      J = pg;
      S.clear();
      pp();
      bdCanvasElement.dataset.tool = pg;
      A();
    }
    function pp() {
      clear(
        bdToolsElement,
        TOOLS.map(([pg, pm, px]) =>
          h(
            'button',
            {
              class: ['bd-tool', J === pg && 'active'],
              title: px,
              onClick: () => p9(pg),
            },
            icon(pm)
          )
        )
      );
      clear(
        bdPropsElement,
        PALETTE.map((pg) =>
          h('span', {
            class: ['bd-color', z === pg && 'active'],
            style: {
              background: pg,
            },
            onClick: () => {
              z = pg;
              pp();
            },
          })
        ),
        h('input', {
          type: 'color',
          value: z,
          title: 'Свой цвет',
          onInput: (pg) => {
            z = pg.target.value;
          },
        }),
        h('div', {
          class: 'sep-v',
        }),
        [2, 4, 8, 16].map((pg) =>
          h(
            'button',
            {
              class: ['bd-width', P === pg && 'active'],
              title: 'Толщина ' + pg,
              onClick: () => {
                P = pg;
                pp();
              },
            },
            h('i', {
              style: {
                width: pg + 'px',
                height: pg + 'px',
              },
            })
          )
        ),
        h('div', {
          class: 'sep-v',
        }),
        h(
          'button',
          {
            class: ['bd-tool', n && 'active'],
            title: 'Заливка фигур',
            onClick: () => {
              n = !n;
              pp();
            },
          },
          icon('paint-bucket')
        )
      );
    }
    const pE = () => {
        X = true;
        q.textContent = 'изменено';
        po();
      },
      po = debounce(pl, 1200);
    async function pl() {
      if (!D || !X) return;
      X = false;
      const pg = D.elements;
      try {
        await api.put('/store/boarddata/' + D.id, {
          elements: pg,
          view: W,
        });
        await api.put('/store/boards/' + D.id, {
          name: D.name,
          count: pg.length,
        });
        q.textContent = 'сохранено';
        const pm = l.find((px) => px.id === D.id);
        pm && ((pm.count = pg.length), (pm.updatedAt = Date.now()));
        pW();
      } catch (px) {
        X = true;
        q.textContent = 'ошибка сохранения';
      }
    }
    async function pD() {
      l = (await api.store.list('boards')).sort((pg, pm) => pm.updatedAt - pg.updatedAt);
      pW();
    }
    function pW() {
      clear(
        i,
        l.map((pg) =>
          h(
            'div',
            {
              class: ['item', D?.id === pg.id && 'active'],
              onClick: () => pJ(pg.id),
              onContextmenu: (pm) =>
                ctxMenu(pm, [
                  {
                    label: 'Переименовать',
                    icon: 'pencil',
                    onClick: async () => {
                      const px = await promptDialog('Название доски', pg.name);
                      px &&
                        ((pg.name = px),
                        D?.id === pg.id && ((D.name = px), (u.textContent = px)),
                        await api.put('/store/boards/' + pg.id, {
                          name: px,
                          count: pg.count,
                        }),
                        pW());
                    },
                  },
                  {
                    label: 'Удалить',
                    icon: 'trash-2',
                    danger: true,
                    onClick: () => pP(pg),
                  },
                ]),
            },
            icon('presentation'),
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
                pg.name
              ),
              h(
                'div',
                {
                  class: 'tiny muted',
                },
                (pg.count || 0) + ' эл. · ' + relTime(pg.updatedAt)
              )
            )
          )
        )
      );
    }
    async function pJ(pg) {
      await pl();
      const pm = l.find((pX) => pX.id === pg),
        px = await api.store.get('boarddata', pg).catch(() => ({
          elements: [],
        }));
      D = {
        id: pg,
        name: pm?.name || 'Доска',
        elements: px.elements || [],
      };
      W = px.view || {
        x: 0,
        y: 0,
        z: 1,
      };
      j = [];
      g = [];
      S.clear();
      u.textContent = D.name;
      q.textContent = '';
      localStorage.setItem('board-last', pg);
      pW();
      A();
    }
    async function pz() {
      const pg = await promptDialog('Новая доска', 'Доска ' + (l.length + 1));
      if (!pg) return;
      const pm = await guard(() =>
        api.store.put('boards', {
          name: pg,
          count: 0,
        })
      );
      if (!pm) return;
      await api.put('/store/boarddata/' + pm.id, {
        elements: [],
        view: {
          x: 0,
          y: 0,
          z: 1,
        },
      });
      l.unshift(pm);
      pJ(pm.id);
    }
    async function pP(pg) {
      if (
        !(await confirmDialog('Удалить доску «' + pg.name + '»? Это нельзя отменить.', {
          danger: true,
          ok: 'Удалить',
        }))
      )
        return;
      await api.store.del('boards', pg.id);
      await api.store.del('boarddata', pg.id).catch(() => {});
      l = l.filter((pm) => pm.id !== pg.id);
      D?.id === pg.id && ((D = null), l[0] ? pJ(l[0].id) : pn());
      pW();
    }
    async function pn() {
      const pg = await api.store.put('boards', {
        name: 'Моя доска',
        count: 0,
      });
      await api.put('/store/boarddata/' + pg.id, {
        elements: [],
        view: {
          x: 0,
          y: 0,
          z: 1,
        },
      });
      l.unshift(pg);
      await pJ(pg.id);
    }
    async function pS() {
      const pg = p0();
      if (!pg) return toast('Доска пуста', '', 'warning');
      const pm = 40,
        px = Math.min(2, 8000 / Math.max(pg.x2 - pg.x1, pg.y2 - pg.y1)),
        pX = Math.ceil((pg.x2 - pg.x1 + pm * 2) * px),
        pF = Math.ceil((pg.y2 - pg.y1 + pm * 2) * px),
        canvas = h('canvas', {
          width: pX,
          height: pF,
        });
      v(
        canvas.getContext('2d'),
        pX,
        pF,
        {
          x: (pg.x1 + pg.x2) / 2,
          y: (pg.y1 + pg.y2) / 2,
          z: px,
        },
        false
      );
      const pf = await window.omni.invoke('dialog:save', {
        defaultPath: D.name + '.png',
        filters: [
          {
            name: 'PNG',
            extensions: ['png'],
          },
        ],
      });
      if (!pf) return;
      const pi = canvas.toDataURL('image/png');
      await window.omni.invoke('clipboard:image', pi);
      await guard(
        () => window.omni.invoke('file:saveDataUrl', pf, pi),
        'PNG сохранён и скопирован в буфер'
      );
    }
    pp();
    bdCanvasElement.dataset.tool = J;
    await pD();
    const pj = localStorage.getItem('board-last');
    if (l.find((pg) => pg.id === pj)) await pJ(pj);
    else {
      if (l[0]) await pJ(l[0].id);
      else await pn();
    }
    this.save = pl;
  },
  hide() {
    this.save?.();
  },
};
