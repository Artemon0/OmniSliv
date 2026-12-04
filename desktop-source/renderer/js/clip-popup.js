import { initApi, api, settings } from './api.js';
import { initTheme } from './theme.js';
import { h, clear, icon } from './ui.js';
const root = document.getElementById('cp');
let items = [],
  sel = 0,
  hwnd = 0,
  q = '',
  day = 'all',
  kind = 'all',
  days = [];
const pad = (o) => String(o).padStart(2, '0'),
  key = (o) => o.getFullYear() + '-' + pad(o.getMonth() + 1) + '-' + pad(o.getDate()),
  shift = (o) => {
    const date = new Date();
    date.setDate(date.getDate() - o);
    return key(date);
  };
function dayTitle(o) {
  if (o === shift(0)) return 'Сегодня';
  if (o === shift(1)) return 'Вчера';
  const [l, D, W] = o.split('-').map(Number);
  return new Date(l, D - 1, W).toLocaleDateString('ru-RU', {
    weekday: 'short',
    day: 'numeric',
    month: 'long',
    ...(l !== new Date().getFullYear()
      ? {
          year: 'numeric',
        }
      : {}),
  });
}
const time = (o) =>
    o
      ? new Date(o).toLocaleTimeString('ru-RU', {
          hour: '2-digit',
          minute: '2-digit',
        })
      : '',
  search = h('input', {
    class: 'cp-search',
    placeholder: 'Поиск в буфере обмена',
    spellcheck: false,
    onInput: (o) => {
      q = o.target.value;
      sel = 0;
      load();
    },
  }),
  datePick = h('input', {
    type: 'date',
    class: 'cp-date',
    title: 'Выбрать день',
    onChange: (o) => {
      o.target.value && ((day = o.target.value), (sel = 0), renderChips(), load());
    },
  }),
  chips = h('div', {
    class: 'cp-chips',
  }),
  kinds = h('div', {
    class: 'cp-kinds',
  }),
  list = h('div', {
    class: 'cp-list',
  }),
  foot = h('div', {
    class: 'cp-foot',
  }),
  viewer = h('div', {
    class: 'cp-view',
    hidden: true,
  });
clear(
  root,
  h(
    'div',
    {
      class: 'cp-head',
    },
    icon('clipboard-list'),
    search
  ),
  h(
    'div',
    {
      class: 'cp-filters',
    },
    chips,
    datePick
  ),
  kinds,
  list,
  foot,
  viewer
);
const ocrCache = new Map(),
  ocrObserver = new IntersectionObserver(
    (o) => {
      for (const l of o) {
        if (!l.isIntersecting) continue;
        ocrObserver.unobserve(l.target);
        fillOcr(l.target);
      }
    },
    {
      root: list,
      rootMargin: '200px',
    }
  );
async function ocrOf(o) {
  if (o.ocr != null) return o.ocr;
  const l = o.date + '/' + o.id;
  if (!ocrCache.has(l))
    ocrCache.set(
      l,
      api
        .get('/clipboard/' + o.date + '/' + o.id + '/text')
        .then((D) => D.text || '')
        .catch(() => '')
    );
  o.ocr = await ocrCache.get(l);
  return o.ocr;
}
async function fillOcr(o) {
  const l = items[+o.dataset.i];
  if (l) await ocrOf(l);
}
let viewing = -1;
function openViewer(o) {
  const l = items[o];
  if (!l || l.kind !== 'image') return;
  viewing = o;
  const D = h('img', {
      src: api.url('/clipboard/image/' + l.date + '/' + l.id),
      alt: '',
      title: 'Щелчок — в натуральную величину',
    }),
    cpViewImgElement = h(
      'div',
      {
        class: 'cp-view-img',
      },
      D
    );
  D.addEventListener('click', () => cpViewImgElement.classList.toggle('full'));
  clear(
    viewer,
    h(
      'div',
      {
        class: 'cp-view-bar',
      },
      h('b', (l.w || '?') + '×' + (l.h || '?')),
      h('span', [time(l.time), l.app].filter(Boolean).join(' · ')),
      h('span', {
        class: 'grow',
      }),
      h(
        'button',
        {
          class: 'cp-chip on',
          onClick: () => paste(o),
        },
        'Вставить'
      ),
      h(
        'button',
        {
          class: 'cp-chip',
          title: 'Esc',
          onClick: closeViewer,
        },
        'Назад'
      )
    ),
    cpViewImgElement
  );
  viewer.hidden = false;
}
function closeViewer() {
  viewer.hidden = true;
  viewing = -1;
  clear(viewer);
}
function renderChips() {
  const o = [
      ['all', 'Все'],
      ['today', 'Сегодня'],
      ['yesterday', 'Вчера'],
      ['week', '7 дней'],
    ],
    l = /^\d{4}-/.test(day);
  clear(
    chips,
    o.map(([W, J]) =>
      h(
        'button',
        {
          class: ['cp-chip', day === W && 'on'],
          onClick: () => {
            day = W;
            datePick.value = '';
            sel = 0;
            renderChips();
            load();
          },
        },
        J
      )
    ),
    l
      ? h(
          'button',
          {
            class: 'cp-chip on',
            title: 'Сбросить день',
            onClick: () => {
              day = 'all';
              datePick.value = '';
              renderChips();
              load();
            },
          },
          dayTitle(day),
          ' ×'
        )
      : null
  );
  const D = [
    ['all', 'Всё', 'layers'],
    ['text', 'Текст', 'type'],
    ['image', 'Картинки', 'image'],
    ['files', 'Файлы', 'file'],
    ['pinned', 'Закреплённые', 'pin'],
  ];
  clear(
    kinds,
    D.map(([W, J, z]) =>
      h(
        'button',
        {
          class: ['cp-kind', kind === W && 'on'],
          title: J,
          onClick: () => {
            kind = W;
            sel = 0;
            renderChips();
            load();
          },
        },
        icon(z),
        h('span', J)
      )
    )
  );
  window.lucide?.createIcons?.();
}
function preview(o, l) {
  if (o.kind === 'image') {
    const cpThumbElement = h(
      'div',
      {
        class: 'cp-thumb',
        dataset: {
          i: String(l),
        },
      },
      h('img', {
        src: api.url('/clipboard/image/' + o.date + '/' + o.id),
        alt: '',
        loading: 'lazy',
        width: o.w || undefined,
        height: o.h || undefined,
      }),
      h(
        'button',
        {
          class: 'cp-zoom',
          title: 'Посмотреть крупно (пробел)',
          onClick: (event) => {
            event.stopPropagation();
            openViewer(l);
          },
        },
        icon('zoom-in')
      )
    );
    if (o.ocr == null) ocrObserver.observe(cpThumbElement);
    return cpThumbElement;
  }
  if (o.kind === 'files')
    return h(
      'div',
      {
        class: 'cp-text',
      },
      (o.files || []).map((W) => W.split(/[\\/]/).pop()).join(', ')
    );
  return h(
    'div',
    {
      class: 'cp-text',
    },
    o.text || ''
  );
}
function render() {
  if (!items.length) {
    clear(
      list,
      h(
        'div',
        {
          class: 'cp-empty',
        },
        q || day !== 'all' || kind !== 'all' ? 'Ничего не найдено' : 'Буфер обмена пуст'
      )
    );
    foot.textContent = '';
    return;
  }
  const o = [];
  let l = null;
  items.forEach((D, W) => {
    const J = D.pinnedTop ? 'pinned' : D.date;
    J !== l &&
      (o.push(
        h(
          'div',
          {
            class: 'cp-day',
          },
          J === 'pinned' ? 'Закреплённые' : dayTitle(D.date)
        )
      ),
      (l = J));
    o.push(
      h(
        'div',
        {
          class: ['cp-item', W === sel && 'sel'],
          onClick: () => paste(W),
          onMousemove: () => {
            sel !== W && ((sel = W), mark(false));
          },
        },
        h(
          'span',
          {
            class: 'cp-num',
          },
          W < 9 ? String(W + 1) : ''
        ),
        h(
          'div',
          {
            class: 'cp-body',
          },
          preview(D, W),
          h(
            'div',
            {
              class: 'cp-meta',
            },
            [D.kind === 'image' && D.w ? D.w + '×' + D.h : null, time(D.time), D.app]
              .filter(Boolean)
              .join(' · ')
          )
        ),
        D.pinned
          ? h(
              'span',
              {
                class: 'cp-pin',
              },
              icon('pin')
            )
          : null
      )
    );
  });
  clear(list, o);
  foot.replaceChildren(
    h('span', items.length + ' записей'),
    h('span', '↑↓ выбор'),
    h('span', 'Enter / 1–9 — вставить'),
    h('span', 'Пробел — крупно'),
    h('span', 'Esc — закрыть')
  );
  window.lucide?.createIcons?.();
}
function mark(o = true) {
  list.querySelectorAll('.cp-item').forEach((element, D) => element.classList.toggle('sel', D === sel));
  if (o)
    list.querySelectorAll('.cp-item')[sel]?.scrollIntoView({
      block: 'nearest',
    });
}
function inDay(o) {
  if (day === 'all') return true;
  if (day === 'today') return o === shift(0);
  if (day === 'yesterday') return o === shift(1);
  if (day === 'week') return o >= shift(6);
  return o === day;
}
let loadSeq = 0;
async function load() {
  const o = ++loadSeq,
    l = kind === 'all' ? '' : '&kind=' + kind,
    D = !q && day === 'all' && kind === 'all',
    [W, J] = await Promise.all([
      api.get('/clipboard/search?q=' + encodeURIComponent(q) + l).catch(() => []),
      D ? api.get('/clipboard/pinned').catch(() => []) : Promise.resolve([]),
    ]);
  if (o !== loadSeq) return;
  const z = (n, S) =>
      (n || [])
        .filter((j) => S || inDay(j.date))
        .flatMap((j) =>
          j.items.map((m) => ({
            ...m,
            date: j.date,
            pinnedTop: S,
          }))
        ),
    P = new Set();
  items = [...z(J, true), ...z(W, false)].filter((n) => !P.has(n.id) && P.add(n.id)).slice(0, 400);
  render();
  list.scrollTop = 0;
}
async function loadDays() {
  days = await api.get('/clipboard/days').catch(() => []);
  const o = days.map((l) => l.date).sort();
  o.length && ((datePick.min = o[0]), (datePick.max = o.at(-1)));
}
async function paste(o) {
  const l = items[o];
  if (!l) return;
  try {
    const D = await api.post('/clipboard/' + l.date + '/' + l.id + '/copy');
    if (D?.by === 'image') {
      const W = await fetch(api.url('/clipboard/image/' + l.date + '/' + l.id)).then((z) => z.blob()),
        J = await new Promise((z) => {
          const fileReader = new FileReader();
          fileReader.onload = () => z(fileReader.result);
          fileReader.readAsDataURL(W);
        });
      await window.omni.invoke('clipboard:image', J);
    }
  } catch {
    return;
  }
  await window.omni.invoke('clippop:hide');
  await api.post('/clipboard/paste?hwnd=' + hwnd).catch(() => {});
}
window.addEventListener('keydown', (event) => {
  if (event.target === datePick) return;
  if (!viewer.hidden) {
    if (event.key === 'Escape' || event.key === ' ') (event.preventDefault(), closeViewer());
    else event.key === 'Enter' && (event.preventDefault(), paste(viewing));
    return;
  }
  if (event.key === ' ' && (!q || event.target !== search) && items[sel]?.kind === 'image') {
    event.preventDefault();
    openViewer(sel);
    return;
  }
  if (event.key === 'Escape') (event.preventDefault(), window.omni.invoke('clippop:hide'));
  else {
    if (event.key === 'ArrowDown')
      (event.preventDefault(), (sel = Math.min(items.length - 1, sel + 1)), mark());
    else {
      if (event.key === 'ArrowUp') (event.preventDefault(), (sel = Math.max(0, sel - 1)), mark());
      else {
        if (event.key === 'Enter') (event.preventDefault(), paste(sel));
        else /^[1-9]$/.test(event.key) && !q && (event.preventDefault(), paste(+event.key - 1));
      }
    }
  }
});
window.omni.on('clippop:show', (o) => {
  hwnd = o || 0;
  q = '';
  search.value = '';
  sel = 0;
  day = 'all';
  kind = 'all';
  datePick.value = '';
  closeViewer();
  list.scrollTop = 0;
  renderChips();
  loadDays();
  load().then(() => {
    list.scrollTop = 0;
  });
  setTimeout(() => search.focus(), 30);
});
(async () => {
  await initApi();
  await settings.load().catch(() => {});
  initTheme('other');
  hwnd = +new URLSearchParams(location.search).get('hwnd') || 0;
  renderChips();
  await Promise.all([loadDays(), load()]);
  search.focus();
})();
