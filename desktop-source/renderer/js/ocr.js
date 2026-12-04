import { initApi, api, settings } from './api.js';
import { initTheme } from './theme.js';
import { h, clear, icon } from './ui.js';
const searchParams = new URLSearchParams(location.search),
  rect = {
    x: +searchParams.get('x'),
    y: +searchParams.get('y'),
    w: +searchParams.get('w'),
    h: +searchParams.get('h'),
  };
let live = searchParams.get('live') === '1';
const session = 'w' + Math.random().toString(36).slice(2),
  LANGS = [
    ['ru', 'Русский'],
    ['en', 'Английский'],
    ['uk', 'Украинский'],
    ['de', 'Немецкий'],
    ['fr', 'Французский'],
    ['es', 'Испанский'],
    ['it', 'Итальянский'],
    ['pl', 'Польский'],
    ['tr', 'Турецкий'],
    ['zh-CN', 'Китайский'],
    ['ja', 'Японский'],
    ['ko', 'Корейский'],
    ['kk', 'Казахский'],
  ],
  root = document.getElementById('oc'),
  trEl = h(
    'div',
    {
      class: 'oc-tr',
    },
    'Распознаю текст…'
  ),
  srcEl = h('div', {
    class: 'oc-src',
  }),
  status = h('span'),
  dot = h('span', {
    class: 'dot',
  });
let to = 'ru',
  showSrc = true,
  paused = false,
  timer = 0,
  busy = false,
  lastText = '';
const btn = (o, l, D) => {
  const ocBtnButton = h(
    'button',
    {
      class: 'oc-btn',
      title: l,
      onClick: D,
    },
    icon(o)
  );
  return ocBtnButton;
};
function render() {
  const o = h(
      'select',
      {
        title: 'Язык перевода',
        onChange: (D) => {
          to = D.target.value;
          settings
            .patch({
              translator: {
                to: to,
              },
            })
            .catch(() => {});
          lastText = '';
          tick(true);
        },
      },
      LANGS.map(([D, W]) =>
        h(
          'option',
          {
            value: D,
            selected: D === to,
          },
          W
        )
      )
    ),
    element = btn(
      live ? (paused ? 'play' : 'pause') : 'radio',
      live
        ? paused
          ? 'Продолжить живой перевод'
          : 'Пауза'
        : 'Сделать живым: переводить эту область постоянно',
      () => {
        if (!live) ((live = true), (paused = false));
        else paused = !paused;
        render();
        schedule();
      }
    );
  if (live && !paused) element.classList.add('on');
  clear(
    root,
    h(
      'div',
      {
        class: 'oc-head',
      },
      icon(live ? 'scan-eye' : 'scan-text'),
      h(
        'span',
        {
          class: 'grow',
        },
        live ? 'Живой перевод' : 'Перевод с экрана'
      ),
      o,
      element,
      btn('refresh-cw', 'Перевести заново', () => {
        lastText = '';
        tick(true);
      }),
      btn('copy', 'Копировать перевод', () => window.omni.invoke('clipboard:write', trEl.textContent)),
      (() => {
        const element2 = btn('text', 'Показать / скрыть оригинал', () => {
          showSrc = !showSrc;
          srcEl.hidden = !showSrc;
          element2.classList.toggle('on', showSrc);
        });
        element2.classList.toggle('on', showSrc);
        return element2;
      })(),
      btn('x', 'Закрыть', () => window.omni.invoke('ocr:close'))
    ),
    h(
      'div',
      {
        class: 'oc-body',
      },
      trEl,
      srcEl
    ),
    h(
      'div',
      {
        class: 'oc-foot',
      },
      dot,
      status
    )
  );
  dot.classList.toggle('live', live && !paused);
  window.lucide?.createIcons?.();
}
async function tick(o = false) {
  if (busy) return;
  busy = true;
  try {
    const l = await api.post('/ocr/translate', {
      ...rect,
      to: to,
      from: 'auto',
      session: o ? null : session,
    });
    if (l.same) return;
    if (l.empty) {
      !lastText && ((trEl.textContent = 'В области нет текста'), (srcEl.textContent = ''));
      status.textContent = live ? 'Жду текст…' : 'Текст не найден — выделите область точнее';
      return;
    }
    lastText = l.text;
    trEl.textContent = l.translated || '—';
    srcEl.textContent = l.text;
    status.textContent =
      '' +
      (l.src ? l.src.toUpperCase() + ' → ' : '') +
      to.toUpperCase() +
      ' · ' +
      new Date().toLocaleTimeString('ru-RU');
  } catch (error) {
    status.textContent = error?.message || String(error);
    if (!lastText) trEl.textContent = 'Не удалось перевести';
  } finally {
    busy = false;
  }
}
function schedule() {
  clearTimeout(timer);
  if (!live || paused) return;
  timer = setTimeout(async () => {
    await tick();
    schedule();
  }, 1200);
}
window.addEventListener('keydown', (event) => {
  if (event.key === 'Escape') window.omni.invoke('ocr:close');
});
(async () => {
  await initApi();
  await settings.load().catch(() => {});
  initTheme('other');
  to = settings.get().translator?.to || 'ru';
  render();
  await tick(true);
  schedule();
})();
