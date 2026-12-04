import { api, settings } from '../api.js';
import {
  h,
  clear,
  icon,
  btn,
  iconBtn,
  pageHead,
  guard,
  toast,
  modal,
  field,
  toggle,
  select,
  seg,
  input,
  confirmDialog,
  ctxMenu,
  debounce,
  bytes,
  num,
  keycaps,
} from '../ui.js';
const STANDALONE = /standalone\.html/.test(location.pathname),
  KINDS = [
    ['all', 'Все'],
    ['text', 'Текст'],
    ['image', 'Картинки'],
    ['files', 'Файлы'],
    ['pinned', 'Закреплённые'],
  ],
  KIND_ICON = {
    text: 'type',
    image: 'image',
    files: 'files',
  },
  KEEP = [
    [0, 'Всегда'],
    [7, '7 дней'],
    [30, '30 дней'],
    [90, '3 месяца'],
    [365, '1 год'],
  ],
  FIRST_DAYS = 3,
  pad = (o) => String(o).padStart(2, '0'),
  dayKey = (o = new Date()) => o.getFullYear() + '-' + pad(o.getMonth() + 1) + '-' + pad(o.getDate()),
  hm = (o) =>
    new Date(o).toLocaleTimeString('ru-RU', {
      hour: '2-digit',
      minute: '2-digit',
    }),
  cap = (o) => o.charAt(0).toUpperCase() + o.slice(1),
  plural = (o, [l, D, W]) => {
    const J = Math.abs(o) % 100,
      z = J % 10;
    return J > 10 && J < 20 ? W : z === 1 ? l : z >= 2 && z <= 4 ? D : W;
  },
  copies = (o) => num(o) + ' ' + plural(o, ['копирование', 'копирования', 'копирований']),
  fileName = (o) => o.split(/[\\/]/).filter(Boolean).pop() || o;
function dayTitle(o) {
  const date = new Date(o + 'T00:00:00'),
    D = Math.round((new Date(dayKey() + 'T00:00:00') - date) / 86400000),
    W = D === 0 ? 'Сегодня' : D === 1 ? 'Вчера' : D === 2 ? 'Позавчера' : null,
    J = date.toLocaleDateString('ru-RU', {
      weekday: 'long',
    }),
    z = date.toLocaleDateString('ru-RU', {
      day: 'numeric',
      month: 'long',
      year: 'numeric',
    });
  return {
    main: W || cap(J),
    sub: W ? J + ', ' + z : z,
    short:
      W ||
      date.toLocaleDateString('ru-RU', {
        weekday: 'short',
        day: 'numeric',
        month: 'short',
      }),
    month: cap(
      date.toLocaleDateString('ru-RU', {
        month: 'long',
        year: 'numeric',
      })
    ),
  };
}
function detect(o = '') {
  const l = o.trim(),
    D = !l.includes('\n');
  if (D && /^https?:\/\/\S+$/i.test(l))
    return {
      type: 'link',
      label: 'Ссылка',
      icon: 'link',
    };
  if (D && /^[\w.+-]+@[\w-]+(\.[\w-]+)+$/.test(l))
    return {
      type: 'email',
      label: 'Почта',
      icon: 'at-sign',
    };
  if (
    D &&
    (/^#([0-9a-f]{3,4}|[0-9a-f]{6}|[0-9a-f]{8})$/i.test(l) || /^(rgba?|hsla?)\([\d\s.,%/]+\)$/i.test(l))
  )
    return {
      type: 'color',
      label: 'Цвет',
      icon: 'palette',
      color: l,
    };
  if (D && /^\+?\d[\d\s()-]{8,}\d$/.test(l) && l.replace(/\D/g, '').length <= 15)
    return {
      type: 'phone',
      label: 'Телефон',
      icon: 'phone',
    };
  if (D && /^[-+]?[\d\s ]+([.,]\d+)?$/.test(l))
    return {
      type: 'number',
      label: 'Число',
      icon: 'hash',
    };
  if (D && /^([a-z]:\\|\\\\)/i.test(l))
    return {
      type: 'path',
      label: 'Путь',
      icon: 'folder',
    };
  if (
    !D &&
    /(^\s*(import|export|const|let|var|function|def|class|using|public|private|#include|SELECT|<\?php|<!DOCTYPE|<div)\b)|[{};]\s*$/m.test(
      l
    )
  )
    return {
      type: 'code',
      label: 'Код',
      icon: 'code',
    };
  return null;
}
async function blobToDataUrl(o) {
  return new Promise((l, D) => {
    const fileReader = new FileReader();
    fileReader.onload = () => l(fileReader.result);
    fileReader.onerror = D;
    fileReader.readAsDataURL(o);
  });
}
export default {
  async mount(root) {
    let stateData = await api.get('/clipboard/state'),
      D = [],
      W = '',
      J = 'all';
    const z = new Map(),
      P = new Map(),
      n = new Set(),
      S = new Set();
    let j;
    const g = (R, N) => api.url('/clipboard/image/' + R + '/' + N.id);
    async function m(R, N, k = false) {
      await guard(async () => {
        const B = await api.post('/clipboard/' + R + '/' + N.id + '/copy');
        if (B.by === 'image') {
          const b = await (await fetch(g(R, N))).blob();
          await window.omni.invoke('clipboard:image', await blobToDataUrl(b));
        }
        if (!k)
          toast(
            'Скопировано в буфер',
            N.kind === 'text'
              ? N.text.slice(0, 80)
              : N.kind === 'image'
                ? 'Картинка ' + N.w + '×' + N.h
                : N.files.length + ' ' + plural(N.files.length, ['файл', 'файла', 'файлов']),
            'success',
            null,
            1800
          );
        if (STANDALONE && !k) setTimeout(() => window.close(), 250);
      });
    }
    const x = (R, N) =>
        guard(async () => {
          await api.patch('/clipboard/' + R + '/' + N.id, {
            pinned: !N.pinned,
          });
        }),
      X = (R, N) =>
        guard(async () => {
          await api.del('/clipboard/' + R + '/' + N.id);
        });
    async function F(R) {
      const N = dayTitle(R);
      if (
        !(await confirmDialog(
          'Удалить все копирования за «' + N.main + '» (' + N.sub + ')?\nЗакреплённые останутся.',
          {
            title: 'Очистить день',
            ok: 'Очистить',
            danger: true,
          }
        ))
      )
        return;
      guard(async () => {
        const k = await api.del('/clipboard/day/' + R);
        toast('День очищен', 'Удалено: ' + k.removed, 'success', null, 2000);
      });
    }
    function U(R, N) {
      const k = R.text.trim();
      if (N?.type === 'link') window.omni.invoke('shell:external', k);
      else {
        if (N?.type === 'email') window.omni.invoke('shell:external', 'mailto:' + k);
        else {
          if (N?.type === 'path') window.omni.invoke('shell:show', k);
        }
      }
    }
    function f(R, N) {
      const k = dayTitle(R);
      let B;
      if (N.kind === 'text')
        B = h(
          'div',
          {
            class: 'col',
          },
          N.truncated
            ? h(
                'div',
                {
                  class: 'banner',
                },
                icon('info'),
                'Текст очень длинный — сохранён первый миллион символов'
              )
            : null,
          h(
            'pre',
            {
              class: 'cb-full selectable',
            },
            N.text
          )
        );
      else
        N.kind === 'image'
          ? (B = h(
              'div',
              {
                class: 'cb-full-img checker',
              },
              h('img', {
                src: g(R, N),
              })
            ))
          : (B = h(
              'div',
              {
                class: 'list',
              },
              N.files.map((b) =>
                h(
                  'div',
                  {
                    class: 'item',
                    onClick: () => window.omni.invoke('shell:show', b),
                  },
                  icon(/\.[^\\/]+$/.test(b) ? 'file-text' : 'folder'),
                  h(
                    'div',
                    {
                      class: 'grow',
                    },
                    h(
                      'div',
                      {
                        class: 'ellipsis',
                      },
                      fileName(b)
                    ),
                    h(
                      'div',
                      {
                        class: 'tiny muted ellipsis',
                      },
                      b
                    )
                  ),
                  icon('folder-open')
                )
              )
            ));
      modal({
        title: k.main + ', ' + hm(N.time) + (N.app ? ' · ' + N.app : ''),
        icon: KIND_ICON[N.kind],
        wide: true,
        body: B,
        actions: [
          {
            label: 'Закрыть',
          },
          {
            label: 'Копировать',
            icon: 'copy',
            primary: true,
            onClick: () => m(R, N),
          },
        ],
      });
    }
    function i(R, N) {
      const k = N.kind === 'text' ? detect(N.text) : null,
        B = (p0) => (p1) => {
          p1.stopPropagation();
          p0();
        };
      let b;
      if (N.kind === 'text') {
        const p0 = N.text.length > 700 ? N.text.slice(0, 700) + '…' : N.text;
        b = h(
          'div',
          {
            class: ['cb-text', k?.type === 'code' && 'mono', k?.type === 'link' && 'link'],
          },
          k?.type === 'color'
            ? h('span', {
                class: 'cb-swatch',
                style: {
                  background: k.color,
                },
              })
            : null,
          p0
        );
      } else
        N.kind === 'image'
          ? (b = h(
              'div',
              {
                class: 'cb-img checker',
              },
              h('img', {
                src: g(R, N),
                loading: 'lazy',
                draggable: false,
              })
            ))
          : (b = h(
              'div',
              {
                class: 'cb-files',
              },
              N.files.slice(0, 4).map((p1) =>
                h(
                  'div',
                  {
                    class: 'row',
                    title: p1,
                  },
                  icon(/\.[^\\/]+$/.test(p1) ? 'file-text' : 'folder'),
                  h(
                    'span',
                    {
                      class: 'ellipsis',
                    },
                    fileName(p1)
                  )
                )
              ),
              N.files.length > 4
                ? h(
                    'div',
                    {
                      class: 'tiny muted',
                    },
                    'и ещё ' + (N.files.length - 4)
                  )
                : null
            ));
      const T =
          N.kind === 'text'
            ? num(N.size) +
              ' ' +
              plural(N.size, ['символ', 'символа', 'символов']) +
              (N.truncated ? '+' : '')
            : N.kind === 'image'
              ? N.w + '×' + N.h + ' · ' + bytes(N.size)
              : N.files.length + ' ' + plural(N.files.length, ['объект', 'объекта', 'объектов']),
        element = h(
          'div',
          {
            class: ['cb-cell', N.pinned && 'pinned', S.has(N.id) && 'fresh', 'k-' + N.kind],
            title: 'Щелчок — скопировать, двойной — открыть целиком',
            onClick: () => {
              m(R, N);
              element.classList.add('copied');
              setTimeout(() => element.classList.remove('copied'), 600);
            },
            onDblclick: () => f(R, N),
            onContextmenu: (p1) =>
              ctxMenu(p1, [
                {
                  label: 'Копировать',
                  icon: 'copy',
                  onClick: () => m(R, N),
                },
                {
                  label: 'Открыть целиком',
                  icon: 'maximize-2',
                  onClick: () => f(R, N),
                },
                k?.type === 'link' && {
                  label: 'Открыть ссылку',
                  icon: 'external-link',
                  onClick: () => U(N, k),
                },
                k?.type === 'email' && {
                  label: 'Написать письмо',
                  icon: 'at-sign',
                  onClick: () => U(N, k),
                },
                k?.type === 'path' && {
                  label: 'Показать в папке',
                  icon: 'folder-open',
                  onClick: () => U(N, k),
                },
                N.kind === 'files' && {
                  label: 'Показать в папке',
                  icon: 'folder-open',
                  onClick: () => window.omni.invoke('shell:show', N.files[0]),
                },
                N.kind === 'text' && {
                  label: 'В новую заметку',
                  icon: 'notebook-pen',
                  onClick: () => s(N),
                },
                '-',
                {
                  label: N.pinned ? 'Открепить' : 'Закрепить',
                  icon: N.pinned ? 'pin-off' : 'pin',
                  onClick: () => x(R, N),
                },
                {
                  label: 'Удалить',
                  icon: 'trash-2',
                  danger: true,
                  onClick: () => X(R, N),
                },
              ]),
          },
          h(
            'div',
            {
              class: 'cb-head',
            },
            icon(k?.icon || KIND_ICON[N.kind]),
            h(
              'span',
              {
                class: 'cb-time mono',
              },
              hm(N.time)
            ),
            k
              ? h(
                  'span',
                  {
                    class: 'badge accent',
                  },
                  k.label
                )
              : null,
            N.count > 1
              ? h(
                  'span',
                  {
                    class: 'badge',
                    title:
                      'Копировали ' +
                      N.count +
                      ' ' +
                      plural(N.count, ['раз', 'раза', 'раз']) +
                      ', впервые в ' +
                      hm(N.first),
                  },
                  '×' + N.count
                )
              : null,
            h('span', {
              class: 'grow',
            }),
            N.pinned
              ? h(
                  'span',
                  {
                    class: 'cb-pin',
                    title: 'Закреплено — не удаляется при очистке',
                  },
                  icon('pin')
                )
              : null
          ),
          b,
          h(
            'div',
            {
              class: 'cb-foot',
            },
            h(
              'span',
              {
                class: 'tiny muted ellipsis grow',
                title: N.app || '',
              },
              N.app ? N.app + ' · ' + T : T
            ),
            h(
              'div',
              {
                class: 'cb-actions',
              },
              k && ['link', 'email', 'path'].includes(k.type)
                ? iconBtn(
                    k.type === 'path' ? 'folder-open' : 'external-link',
                    'Открыть',
                    B(() => U(N, k)),
                    'ghost sm'
                  )
                : null,
              N.kind === 'files'
                ? iconBtn(
                    'folder-open',
                    'Показать в папке',
                    B(() => window.omni.invoke('shell:show', N.files[0])),
                    'ghost sm'
                  )
                : null,
              iconBtn(
                N.pinned ? 'pin-off' : 'pin',
                N.pinned ? 'Открепить' : 'Закрепить',
                B(() => x(R, N)),
                'ghost sm'
              ),
              iconBtn(
                'trash-2',
                'Удалить',
                B(() => X(R, N)),
                'ghost sm danger'
              )
            )
          )
        );
      return element;
    }
    async function s(R) {
      await guard(async () => {
        const N = R.text.trim().split('\n')[0].slice(0, 60) || 'Из буфера обмена';
        await api.store.put('notes', {
          title: N,
          body: R.text,
          tags: [],
          pinned: false,
          color: '',
        });
        toast('Заметка создана', N, 'success', null, 2000);
      });
    }
    const cbToolbarElement = h('div', {
        class: 'cb-toolbar',
      }),
      cbIndexElement = h('div', {
        class: 'cb-index',
      }),
      cbFeedElement = h('div', {
        class: 'cb-feed',
      });
    function y() {
      const R = input({
        value: W,
        placeholder: 'Поиск по всему, что копировали…',
        cls: 'cb-search',
        onInput: debounce((N) => {
          W = N.trim();
          Y();
        }, 220),
      });
      clear(
        cbToolbarElement,
        h(
          'div',
          {
            class: 'cb-search-box',
          },
          icon('search'),
          R
        ),
        seg(KINDS, J, (N) => {
          J = N;
          Y();
        }),
        h('span', {
          class: 'grow',
        }),
        stateData.enabled
          ? h(
              'span',
              {
                class: 'badge ok',
                title: stateData.listening
                  ? 'Новые копирования сохраняются'
                  : 'Слежение не запустилось — смотрите backend.log',
              },
              h('span', {
                class: 'cb-dot',
              }),
              stateData.listening ? 'Запись идёт' : 'Нет доступа к буферу'
            )
          : h(
              'span',
              {
                class: 'badge warn',
              },
              icon('pause'),
              'На паузе'
            ),
        btn(stateData.enabled ? 'Пауза' : 'Возобновить', {
          icon: stateData.enabled ? 'pause' : 'play',
          onClick: () =>
            H({
              enabled: !stateData.enabled,
            }),
        }),
        iconBtn('settings-2', 'Настройки буфера', v, '')
      );
    }
    async function H(R) {
      await guard(async () => {
        await settings.patch({
          clipboard: R,
        });
        stateData = await api.get('/clipboard/state');
        y();
      });
    }
    function c(R) {
      let N = null;
      const k = [];
      for (const B of R) {
        const e = dayTitle(B.date);
        e.month !== N &&
          ((N = e.month),
          k.push(
            h(
              'div',
              {
                class: 'cb-month',
              },
              N
            )
          ));
        k.push(
          h(
            'div',
            {
              class: 'cb-iday',
              dataset: {
                date: B.date,
              },
              onClick: () => {
                n.delete(B.date);
                P.get(B.date)?.el.scrollIntoView({
                  behavior: 'smooth',
                  block: 'start',
                });
                Z(B.date);
              },
            },
            h(
              'span',
              {
                class: 'grow ellipsis',
              },
              e.short
            ),
            h(
              'span',
              {
                class: 'cb-count',
              },
              num(B.count)
            )
          )
        );
      }
      clear(
        cbIndexElement,
        k.length
          ? k
          : h(
              'div',
              {
                class: 'tiny muted',
                style: {
                  padding: '8px 10px',
                },
              },
              'Пока пусто'
            )
      );
    }
    function Q(R, N) {
      const k = dayTitle(R),
        cbGridElement = h('div', {
          class: 'cb-grid',
        }),
        e = h(
          'section',
          {
            class: ['cb-day', n.has(R) && 'collapsed'],
            dataset: {
              date: R,
            },
          },
          h(
            'div',
            {
              class: 'cb-day-head',
              onClick: (b) => {
                if (b.target.closest('button')) return;
                r(R);
              },
            },
            h(
              'span',
              {
                class: 'cb-chev',
              },
              icon('chevron-down')
            ),
            h(
              'div',
              {
                class: 'cb-date',
              },
              h(
                'div',
                {
                  class: 'cb-date-main',
                },
                k.main
              ),
              h(
                'div',
                {
                  class: 'cb-date-sub',
                },
                k.sub
              )
            ),
            h(
              'span',
              {
                class: 'badge',
              },
              copies(N)
            ),
            h('span', {
              class: 'grow',
            }),
            W || J !== 'all'
              ? null
              : iconBtn('eraser', 'Очистить день (кроме закреплённых)', () => F(R), 'ghost sm')
          ),
          cbGridElement
        );
      P.set(R, {
        el: e,
        grid: cbGridElement,
      });
      return e;
    }
    function r(R) {
      const N = P.get(R);
      if (n.has(R)) n.delete(R);
      else n.add(R);
      N?.el.classList.toggle('collapsed', n.has(R));
    }
    function K(R) {
      const N = P.get(R),
        k = z.get(R);
      if (!N || !k) return;
      const B = k.filter((b) => b.pinned),
        e = k.filter((b) => !b.pinned);
      clear(
        N.grid,
        [...B, ...e].map((b) => i(R, b))
      );
      N.el.classList.remove('pending');
    }
    async function Z(R) {
      if (z.has(R)) return;
      z.set(R, null);
      try {
        z.set(R, await api.get('/clipboard/day/' + R));
        K(R);
      } catch (error) {
        z.delete(R);
        throw error;
      }
    }
    async function Y() {
      j?.disconnect();
      P.clear();
      z.clear();
      if (W || J !== 'all') {
        const R =
          (await guard(() => api.get('/clipboard/search?q=' + encodeURIComponent(W) + '&kind=' + J))) ||
          [];
        c(
          R.map((k) => ({
            date: k.date,
            count: k.items.length,
          }))
        );
        const N = R.reduce((k, B) => k + B.items.length, 0);
        clear(
          cbFeedElement,
          h(
            'div',
            {
              class: 'small muted',
              style: {
                marginBottom: '10px',
              },
            },
            N ? 'Найдено: ' + copies(N) + (N >= 600 ? ' (показаны первые 600)' : '') : ''
          ),
          R.length
            ? R.map((k) => {
                const B = Q(k.date, k.items.length);
                z.set(k.date, k.items);
                K(k.date);
                return B;
              })
            : h(
                'div',
                {
                  class: 'empty',
                },
                icon('search'),
                h('b', 'Ничего не нашлось'),
                h('div', 'Попробуйте другое слово или фильтр')
              )
        );
        return;
      }
      D = (await guard(() => api.get('/clipboard/days'))) || [];
      c(D);
      if (!D.length) {
        clear(
          cbFeedElement,
          h(
            'div',
            {
              class: 'empty',
            },
            icon('clipboard-list'),
            h('b', 'Здесь появится всё, что вы скопируете'),
            h(
              'div',
              'Скопируйте любой текст, ссылку, картинку или файл (Ctrl+C) — он сразу окажется в ячейке сегодняшнего дня.'
            )
          )
        );
        return;
      }
      clear(
        cbFeedElement,
        D.map((k) => {
          const element = Q(k.date, k.count);
          element.classList.add('pending');
          return element;
        })
      );
      await Promise.all(D.slice(0, FIRST_DAYS).map((k) => Z(k.date).catch(() => {})));
      j = new IntersectionObserver(
        (k) => {
          for (const B of k)
            B.isIntersecting && (Z(B.target.dataset.date).catch(() => {}), j.unobserve(B.target));
        },
        {
          root: root,
          rootMargin: '600px',
        }
      );
      for (const k of D.slice(FIRST_DAYS)) j.observe(P.get(k.date).el);
    }
    const G = new Set(),
      t = debounce(async () => {
        const R = [...G];
        G.clear();
        if (W || J !== 'all') {
          Y();
          return;
        }
        const N = await api.get('/clipboard/days').catch(() => null);
        if (!N) return;
        const k = new Set(D.map((B) => B.date));
        D = N;
        if (N.some((B) => !k.has(B.date)) || N.length !== k.size) {
          Y();
          return;
        }
        c(D);
        for (const B of R) {
          const e = D.find((T) => T.date === B),
            b = P.get(B);
          if (!e || !b) continue;
          b.el.querySelector('.cb-day-head .badge').textContent = copies(e.count);
          z.has(B) && (z.delete(B), await Z(B).catch(() => {}));
        }
      }, 200),
      A = (R) => {
        if (R?.date) G.add(R.date);
        t();
      };
    api.on('clipboard.added', (R) => {
      S.add(R.entry.id);
      setTimeout(() => S.delete(R.entry.id), 1500);
      A(R);
    });
    api.on('clipboard.updated', A);
    api.on('clipboard.changed', A);
    api.on('clipboard.state', (R) => {
      stateData = R;
      y();
    });
    function v() {
      const R = settings.get().clipboard || {};
      let N = {
        enabled: R.enabled !== false,
        images: R.images !== false,
        keepDays: R.keepDays || 0,
        ignoreApps: (R.ignoreApps || []).join(', '),
      };
      const clipboard = settings.get().hotkeys?.clipboard;
      modal({
        title: 'Настройки буфера обмена',
        icon: 'settings-2',
        body: h(
          'div',
          {
            class: 'col',
          },
          h(
            'label',
            {
              class: 'row',
            },
            toggle(N.enabled, (B) => (N.enabled = B)),
            'Сохранять всё, что копирую'
          ),
          h(
            'label',
            {
              class: 'row',
            },
            toggle(N.images, (B) => (N.images = B)),
            'Сохранять картинки и скриншоты'
          ),
          field(
            'Хранить историю',
            select(KEEP, N.keepDays, (B) => (N.keepDays = +B)),
            'Старые дни удаляются автоматически. Закреплённое хранится всегда.'
          ),
          field(
            'Не сохранять из программ',
            input({
              value: N.ignoreApps,
              placeholder: 'keepass, bitwarden',
              onInput: (B) => (N.ignoreApps = B),
            }),
            'Имена exe через запятую. Менеджеры паролей, которые помечают копирование как секретное, и так пропускаются.'
          ),
          h(
            'div',
            {
              class: 'small dim',
            },
            'Открыть буфер из любой программы: ',
            keycaps(clipboard),
            ' — назначается в Настройки → Горячие клавиши.'
          ),
          h(
            'div',
            {
              class: 'row small muted',
            },
            icon('folder'),
            h(
              'span',
              {
                class: 'grow ellipsis',
                title: stateData.dir,
              },
              stateData.dir
            ),
            btn('Открыть папку', {
              cls: 'sm',
              onClick: () => window.omni.invoke('shell:open', stateData.dir),
            })
          )
        ),
        actions: [
          {
            label: 'Отмена',
          },
          {
            label: 'Сохранить',
            primary: true,
            onClick: () =>
              H({
                enabled: N.enabled,
                images: N.images,
                keepDays: N.keepDays,
                ignoreApps: N.ignoreApps
                  .split(/[,;\s]+/)
                  .map((B) => B.trim())
                  .filter(Boolean),
              }),
          },
        ],
      });
    }
    y();
    const V = h(
        'div',
        {},
        cbToolbarElement,
        h(
          'div',
          {
            class: 'cb-layout',
          },
          cbIndexElement,
          cbFeedElement
        )
      ),
      a = h('div', {
        style: {
          display: 'none',
        },
      });
    let d = null;
    const C = async (R) => {
        L.set(R);
        V.style.display = R === 'phone' ? 'none' : '';
        a.style.display = R === 'phone' ? '' : 'none';
        if (R === 'phone' && !d)
          d = await guard(async () => (await import('./clipboard-phone.js')).mountPhone(a));
        return d;
      },
      L = seg(
        [
          ['history', 'История'],
          ['phone', 'Телефон'],
        ],
        'history',
        C
      ),
      w = () => {
        L.style.display = settings.get().phone?.modules === true ? '' : 'none';
      };
    w();
    settings.onChange(w);
    this.tab = C;
    clear(
      root,
      pageHead(
        'clipboard-list',
        'Умный буфер обмена',
        'Всё, что вы копируете, сохраняется по дням: текст, ссылки, картинки и файлы. Щелчок по ячейке — снова в буфер.',
        [L]
      ),
      V,
      a
    );
    await Y();
  },
  show(params) {
    if (params?.tab)
      this.tab?.(params.tab).then((l) => {
        if (params.pair) l?.pair();
      });
  },
};
