import { api, qs } from './api.js';
import { h, clear, icon, modal, bytes, pathJoin } from './ui.js';
const join = (o, l) => pathJoin(o, l);
export function pickOnPc(o = {}) {
  const l = o.properties || [],
    D = l.includes('openDirectory'),
    W = l.includes('multiSelections'),
    J = (o.filters || [])
      .flatMap((z) => z.extensions || [])
      .map((z) => z.toLowerCase())
      .filter((z) => z !== '*');
  return new Promise((z) => {
    let P = null,
      n = [];
    const S = new Set(),
      mPickPathElement = h('div', {
        class: 'm-pick-path',
      }),
      mPickListElement = h('div', {
        class: 'm-pick-list',
      }),
      x = h('button', {
        class: 'btn primary',
        type: 'button',
      }),
      X = h('span', {
        class: 'small muted grow',
      }),
      F = (u, q, y, H, c = '') =>
        h(
          'button',
          {
            class: 'm-pick-row ' + c,
            type: 'button',
            onClick: H,
          },
          h(
            'span',
            {
              class: 'm-pick-ic',
            },
            icon(u, 20)
          ),
          h(
            'span',
            {
              class: 'm-pick-t',
            },
            h('b', q),
            y ? h('small', y) : null
          ),
          c.includes('sel') ? icon('check', 18) : null
        );
    async function U(u) {
      P = u;
      clear(
        mPickListElement,
        h(
          'div',
          {
            class: 'empty',
          },
          h('span', {
            class: 'spinner',
          })
        )
      );
      if (!u) {
        clear(mPickPathElement, icon('monitor', 16), h('b', 'Компьютер'));
        const [{ places: places }, y] = await Promise.all([
          api.get('/fs/places').catch(() => ({
            places: [],
          })),
          api.get('/fs/drives').catch(() => []),
        ]);
        clear(
          mPickListElement,
          h(
            'div',
            {
              class: 'm-sec',
            },
            'Папки'
          ),
          (places || []).map((H) => F(H.icon || 'folder', H.name, null, () => U(H.path))),
          h(
            'div',
            {
              class: 'm-sec',
            },
            'Диски'
          ),
          (y || [])
            .filter((H) => H.ready)
            .map((H) =>
              F(
                'hard-drive',
                (H.label || 'Диск') + ' (' + H.name.replace(/\\$/, '') + ')',
                'свободно ' + bytes(H.free) + ' из ' + bytes(H.total),
                () => U(H.name)
              )
            )
        );
        M();
        return;
      }
      clear(
        mPickPathElement,
        h(
          'button',
          {
            class: 'btn icon sm ghost',
            type: 'button',
            onClick: () => U(i(u)),
          },
          icon('arrow-up', 18)
        ),
        h(
          'span',
          {
            class: 'ellipsis',
          },
          u
        )
      );
      try {
        const H = await api.get(
          '/fs/list?' +
            qs({
              path: u,
            })
        );
        f = H.parent;
        const c = H.items.filter(
          (Q) => Q.isDir || (!D && (!J.length || J.includes(String(Q.ext || '').replace('.', ''))))
        );
        c.sort(
          (left, right) =>
            right.isDir - left.isDir ||
            left.name.localeCompare(right.name, 'ru', {
              numeric: true,
            })
        );
        clear(
          mPickListElement,
          c.length
            ? c.map((Q) =>
                Q.isDir
                  ? F('folder', Q.name, null, () => U(Q.path))
                  : F(
                      fileIcon(Q.ext),
                      Q.name,
                      bytes(Q.size),
                      () => s(Q.path),
                      S.has(Q.path) ? 'sel' : ''
                    )
              )
            : h(
                'div',
                {
                  class: 'empty small muted',
                },
                D ? 'Вложенных папок нет — можно выбрать эту' : 'Подходящих файлов нет'
              )
        );
      } catch (error) {
        clear(
          mPickListElement,
          h(
            'div',
            {
              class: 'empty small muted',
            },
            error.message
          )
        );
      }
      M();
    }
    let f = null;
    const i = (u) => (/^[a-z]:\\?$/i.test(u) ? null : f);
    function s(u) {
      if (S.has(u)) S.delete(u);
      else {
        if (!W) S.clear();
        S.add(u);
      }
      if (!W && S.size) {
        n = [...S];
        I.close();
        return;
      }
      U(P);
    }
    function M() {
      D
        ? ((x.disabled = !P),
          (x.textContent = P ? 'Выбрать эту папку' : 'Откройте папку'),
          (X.textContent = ''))
        : ((x.disabled = !S.size),
          (x.textContent = S.size ? 'Выбрать (' + S.size + ')' : 'Выберите файлы'),
          (X.textContent = ''));
    }
    x.addEventListener('click', () => {
      if (D && P) n = [P];
      else {
        if (!D && S.size) n = [...S];
        else return;
      }
      I.close();
    });
    const I = modal({
      title: o.title || (D ? 'Папка на компьютере' : 'Файлы на компьютере'),
      icon: D ? 'folder-open' : 'file',
      key: 'm-pick',
      body: h(
        'div',
        {
          class: 'm-pick',
        },
        mPickPathElement,
        mPickListElement,
        h(
          'div',
          {
            class: 'm-pick-foot',
          },
          X,
          D || W ? x : null
        )
      ),
      onClose: () => z(n),
    });
    I.el.classList.add('m-sheet');
    U(null);
  });
}
function fileIcon(o) {
  const l = String(o || '').replace('.', '');
  if (/^(mp3|m4a|m4b|flac|ogg|opus|wav|aac|wma)$/.test(l)) return 'file-audio';
  if (/^(mp4|mkv|webm|avi|mov|m4v)$/.test(l)) return 'file-video';
  if (/^(png|jpe?g|gif|webp|bmp|heic)$/.test(l)) return 'file-image';
  if (/^(zip|rar|7z|tar|gz)$/.test(l)) return 'file-archive';
  return 'file';
}
export async function saveOnPc(o = {}) {
  const l = await pickOnPc({
    title: o.title || 'Куда сохранить на компьютере',
    properties: ['openDirectory'],
  });
  if (!l[0]) return null;
  const D = String(o.defaultPath || 'файл')
    .split(/[\\/]/)
    .pop();
  return join(l[0], D);
}
