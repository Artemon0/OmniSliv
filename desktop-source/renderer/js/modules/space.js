import { api, qs } from '../api.js';
import {
  h,
  clear,
  icon,
  btn,
  pageHead,
  bytes,
  num,
  guard,
  pickFolder,
  progress,
  ctxMenu,
  confirmDialog,
  toast,
  dirName,
  PSEP,
} from '../ui.js';
function squarify(o, l, D, W, J) {
  const z = [],
    P = o.reduce((U, f) => U + f.size, 0);
  if (!P || W <= 0 || J <= 0) return z;
  const S = (W * J) / P,
    j = o
      .filter((U) => U.size > 0)
      .map((U) => ({
        item: U,
        area: U.size * S,
      }));
  let g = [],
    m = {
      x: l,
      y: D,
      w: W,
      h: J,
    };
  const X = (U, f) => {
      const i = U.reduce((u, q) => u + q.area, 0),
        M = Math.max(...U.map((u) => u.area)),
        I = Math.min(...U.map((u) => u.area));
      return Math.max((f * f * M) / (i * i), (i * i) / (f * f * I));
    },
    F = (U) => {
      const f = U.reduce((i, M) => i + M.area, 0);
      if (m.w >= m.h) {
        const i = f / m.h;
        let M = m.y;
        for (const I of U) {
          const u = I.area / i;
          z.push({
            item: I.item,
            x: m.x,
            y: M,
            w: i,
            h: u,
          });
          M += u;
        }
        m = {
          x: m.x + i,
          y: m.y,
          w: m.w - i,
          h: m.h,
        };
      } else {
        const q = f / m.w;
        let H = m.x;
        for (const c of U) {
          const Q = c.area / q;
          z.push({
            item: c.item,
            x: H,
            y: m.y,
            w: Q,
            h: q,
          });
          H += Q;
        }
        m = {
          x: m.x,
          y: m.y + q,
          w: m.w,
          h: m.h - q,
        };
      }
    };
  for (const U of j) {
    const f = Math.min(m.w, m.h);
    if (!g.length || X([...g, U], f) <= X(g, f)) g.push(U);
    else (F(g), (g = [U]));
  }
  if (g.length) F(g);
  return z;
}
export default {
  async mount(root, { navigate: navigate, params: params }) {
    let W = null,
      J = [],
      z = null;
    const spCanvasElement = h('canvas', {
        class: 'sp-canvas',
      }),
      n = spCanvasElement.getContext('2d'),
      spTipElement = h('div', {
        class: 'sp-tip hidden',
      }),
      j = h('div', {
        class: 'row wrap small',
      }),
      g = h('div', {
        class: 'col',
      }),
      m = h('div'),
      x = h('div', {
        class: 'row wrap',
      });
    clear(
      root,
      pageHead(
        'chart-pie',
        'Рентген дисков',
        'Карта занятого места: чем больше прямоугольник — тем тяжелее папка или файл. Клик — войти в папку, ПКМ — действия.',
        [
          btn('Выбрать папку', {
            icon: 'folder-search',
            onClick: async () => {
              const H = await pickFolder();
              if (H) F(H);
            },
          }),
        ]
      ),
      x,
      m,
      h(
        'div',
        {
          class: 'sp-layout mt',
        },
        h(
          'div',
          {
            class: 'card sp-map',
          },
          j,
          h(
            'div',
            {
              class: 'sp-wrap',
            },
            spCanvasElement,
            spTipElement
          )
        ),
        h(
          'div',
          {
            class: 'card',
            style: {
              maxHeight: '72vh',
              overflow: 'auto',
            },
          },
          h('h3', 'Самое тяжёлое'),
          g
        )
      )
    );
    async function X() {
      const drivesData = await api.get('/fs/drives');
      clear(
        x,
        drivesData
          .filter((c) => c.ready)
          .map((c) =>
            h(
              'div',
              {
                class: 'card tight hover sp-drive',
                onClick: () => F(c.name),
              },
              h(
                'div',
                {
                  class: 'row',
                },
                icon('hard-drive', 16),
                h('b', c.name),
                h(
                  'span',
                  {
                    class: 'small muted',
                  },
                  c.label
                )
              ),
              progress(100 - (c.free / c.total) * 100),
              h(
                'div',
                {
                  class: 'tiny muted',
                },
                bytes(c.total - c.free) + ' занято из ' + bytes(c.total)
              )
            )
          )
      );
    }
    async function F(H) {
      await guard(() =>
        api.post('/space/start', {
          path: H,
        })
      );
    }
    function U(H) {
      if (!H) return clear(m);
      if (H.state === 'running')
        clear(
          m,
          h(
            'div',
            {
              class: 'card mt row',
            },
            h('span', {
              class: 'spinner',
            }),
            h('b', 'Сканирую…'),
            h(
              'span',
              {
                class: 'muted small',
              },
              num(H.files) + ' файлов, ' + bytes(H.bytes)
            ),
            h(
              'span',
              {
                class: 'tiny muted ellipsis grow',
              },
              H.current || ''
            ),
            btn('Стоп', {
              cls: 'sm',
              onClick: () => api.post('/space/cancel'),
            })
          )
        );
      else clear(m);
    }
    async function f(H) {
      W = await api
        .get(
          '/space/node?' +
            qs({
              path: H,
              depth: 2,
            })
        )
        .catch((error) => {
          toast('Ошибка', error.message, 'error');
          return null;
        });
      s();
    }
    const i = (H) => (H * 47 + 250) % 360;
    function s() {
      if (!W) {
        clear(
          g,
          h(
            'div',
            {
              class: 'muted small',
            },
            'Выберите диск или папку'
          )
        );
        clear(j);
        n.clearRect(0, 0, spCanvasElement.width, spCanvasElement.height);
        return;
      }
      const H = W.path.split(/[\\/]/).filter(Boolean);
      let c = PSEP === '/' ? '/' : '';
      clear(
        j,
        H.map((r, K) => {
          c += r + PSEP;
          const Z = c;
          return [
            K ? icon('chevron-right', 12) : null,
            h(
              'span',
              {
                class: 'ex-crumb',
                onClick: () =>
                  f(
                    PSEP === '/'
                      ? Z.length > 1
                        ? Z.slice(0, -1)
                        : Z
                      : Z.length === 3
                        ? Z
                        : Z.slice(0, -1)
                  ),
              },
              r
            ),
          ];
        }),
        h(
          'span',
          {
            class: 'muted',
          },
          ' — ' + bytes(W.size) + ', ' + num(W.files) + ' файлов'
        )
      );
      const Q = (W.children || []).filter((r) => r.size > 0);
      clear(
        g,
        Q.slice(0, 60).map((r, K) =>
          h(
            'div',
            {
              class: 'sp-row',
              onClick: () => r.isDir && !r.synthetic && f(r.path),
              onContextmenu: (Z) => q(Z, r),
            },
            h(
              'div',
              {
                class: 'row small',
              },
              icon(r.isDir ? 'folder' : 'file', 14),
              h(
                'span',
                {
                  class: 'ellipsis grow',
                },
                r.name
              ),
              h('b', bytes(r.size))
            ),
            h(
              'div',
              {
                class: 'sp-bar',
              },
              h('i', {
                style: {
                  width: (r.size / W.size) * 100 + '%',
                  background: 'hsl(' + i(K) + ' 65% 55%)',
                },
              })
            )
          )
        )
      );
      M();
    }
    function M() {
      const c = devicePixelRatio || 1,
        clientWidth = spCanvasElement.clientWidth,
        clientHeight = spCanvasElement.clientHeight;
      spCanvasElement.width = clientWidth * c;
      spCanvasElement.height = clientHeight * c;
      n.setTransform(c, 0, 0, c, 0, 0);
      n.clearRect(0, 0, clientWidth, clientHeight);
      J = [];
      if (!W) return;
      const K = squarify(
        (W.children || []).filter((Z) => Z.size > 0),
        0,
        0,
        clientWidth,
        clientHeight
      );
      K.forEach((Z, Y) => {
        const item = Z.item,
          t = i(Y);
        J.push({
          ...Z,
          depth: 0,
        });
        n.fillStyle = item.synthetic
          ? 'hsl(220 10% 35%)'
          : 'hsl(' + t + ' 55% ' + (item.isDir ? 32 : 42) + '%)';
        n.fillRect(Z.x, Z.y, Z.w, Z.h);
        if (item.isDir && item.children?.length && Z.w > 60 && Z.h > 50) {
          const A = squarify(
            item.children.filter((v) => v.size > 0),
            Z.x + 3,
            Z.y + 20,
            Z.w - 6,
            Z.h - 23
          );
          for (const v of A) {
            J.push({
              ...v,
              depth: 1,
              parent: item,
            });
            n.fillStyle = 'hsl(' + t + ' 60% ' + (v.item.isDir ? 46 : 58) + '%)';
            n.fillRect(v.x + 0.5, v.y + 0.5, Math.max(0, v.w - 1), Math.max(0, v.h - 1));
            if (v.w > 70 && v.h > 22) I(v.item.name, bytes(v.item.size), v.x + 4, v.y + 3, v.w - 8, 11);
          }
        }
        n.strokeStyle = 'rgba(0,0,0,.45)';
        n.lineWidth = 1;
        n.strokeRect(Z.x + 0.5, Z.y + 0.5, Z.w - 1, Z.h - 1);
        if (Z.w > 50 && Z.h > 16) I(item.name, bytes(item.size), Z.x + 5, Z.y + 4, Z.w - 10, 12.5, true);
      });
      z &&
        ((n.strokeStyle = '#fff'), (n.lineWidth = 2), n.strokeRect(z.x + 1, z.y + 1, z.w - 2, z.h - 2));
    }
    function I(H, c, Q, r, K, Z, Y) {
      n.font = (Y ? 600 : 400) + ' ' + Z + 'px Segoe UI';
      n.textBaseline = 'top';
      n.fillStyle = 'rgba(255,255,255,.95)';
      let G = H + '  ' + c;
      if (n.measureText(G).width > K) G = H;
      while (G.length > 1 && n.measureText(G).width > K) G = G.slice(0, -2);
      if (G.length > 1) n.fillText(G === H || G.endsWith(c) ? G : G + '…', Q, r);
    }
    const u = (H) => {
      const c = spCanvasElement.getBoundingClientRect(),
        Q = H.clientX - c.left,
        K = H.clientY - c.top,
        Z = J.filter((Y) => Q >= Y.x && Q <= Y.x + Y.w && K >= Y.y && K <= Y.y + Y.h);
      return Z.sort((left, right) => right.depth - left.depth)[0] || null;
    };
    spCanvasElement.addEventListener('mousemove', (event) => {
      const c = u(event);
      c !== z && ((z = c), M());
      if (!c) {
        spTipElement.classList.add('hidden');
        return;
      }
      const item = c.item;
      clear(
        spTipElement,
        h('b', item.name),
        h(
          'div',
          bytes(item.size) + (W.size ? ' · ' + ((item.size / W.size) * 100).toFixed(1) + '%' : '')
        ),
        item.files > 1
          ? h(
              'div',
              {
                class: 'tiny',
              },
              num(item.files) + ' файлов'
            )
          : null,
        h(
          'div',
          {
            class: 'tiny muted',
          },
          item.path
        )
      );
      spTipElement.classList.remove('hidden');
      const K = spCanvasElement.getBoundingClientRect();
      spTipElement.style.left = Math.min(event.clientX - K.left + 14, K.width - 260) + 'px';
      spTipElement.style.top = Math.min(event.clientY - K.top + 14, K.height - 90) + 'px';
    });
    spCanvasElement.addEventListener('mouseleave', () => {
      z = null;
      spTipElement.classList.add('hidden');
      M();
    });
    spCanvasElement.addEventListener('click', (event) => {
      const c = u(event);
      if (!c) return;
      const Q = c.item.isDir && !c.item.synthetic ? c.item : c.parent;
      if (Q?.isDir) f(Q.path);
    });
    spCanvasElement.addEventListener('contextmenu', (event) => {
      const c = u(event);
      if (c) q(event, c.item);
    });
    function q(H, c) {
      if (c.synthetic) return;
      ctxMenu(H, [
        c.isDir && {
          label: 'Открыть в карте',
          icon: 'zoom-in',
          onClick: () => f(c.path),
        },
        {
          label: 'Открыть в проводнике OmniDesk',
          icon: 'folder-open',
          onClick: () =>
            navigate('explorer', {
              path: c.isDir ? c.path : dirName(c.path),
            }),
        },
        {
          label: 'Показать в Проводнике Windows',
          icon: 'folder-search',
          onClick: () => window.omni.invoke('shell:show', c.path),
        },
        '-',
        {
          label: 'В корзину',
          icon: 'trash-2',
          danger: true,
          onClick: async () => {
            if (
              await confirmDialog('Переместить «' + c.name + '» (' + bytes(c.size) + ') в корзину?', {
                ok: 'В корзину',
              })
            )
              guard(async () => {
                await api.post('/fs/delete', {
                  paths: [c.path],
                });
                toast('Удалено', 'Карта обновится после повторного сканирования', 'success');
              });
          },
        },
      ]);
    }
    new ResizeObserver(() => M()).observe(spCanvasElement);
    api.on('scan.progress', (H) => {
      if (H.kind !== 'space') return;
      U(H);
      if (H.state === 'done') f(null);
    });
    await X();
    const y = await api.get('/space/status').catch(() => null);
    U(y);
    if (y?.state === 'done') f(null);
    else s();
    this.start = F;
    this.skipPath = params.path;
    if (params.path) F(params.path);
  },
  show(params) {
    if (params?.path && params.path !== this.skipPath) this.start?.(params.path);
    this.skipPath = null;
  },
};
