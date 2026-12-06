import { initApi, api, settings } from './api.js';
import { initStreamer } from './streamer.js';
import { h, clear, icon, renderMd, toast, keyOf } from './ui.js';
import { suggest } from './commands.js';
import { initTheme, applyLook } from './theme.js';
await initApi();
await settings.load().catch(() => {});
initStreamer();
const applyTheme = () => applyLook(settings.get());
initTheme('palette');
const pal = document.getElementById('pal'),
  inp = h('input', {
    placeholder: 'calc 256*8 · timer 10m · ai вопрос · tr текст · ws Гейминг · pick',
    spellcheck: false,
  }),
  list = h('div', {
    class: 'pal-list',
  }),
  answer = h('div', {
    class: 'pal-answer md hidden',
  }),
  msg = h('div', {
    class: 'pal-foot',
  });
pal.append(
  h(
    'div',
    {
      class: 'pal-input',
    },
    icon('command'),
    inp
  ),
  list,
  answer,
  msg
);
let items = [],
  sel = 0,
  token = 0,
  aiCtrl = null,
  lastH = 0;
const resize = () =>
    requestAnimationFrame(() => {
      const o = pal.offsetHeight + 16;
      if (o === lastH) return;
      lastH = o;
      window.omni.invoke('palette:resize', o);
    }),
  hide = () => {
    aiCtrl?.abort();
    window.omni.invoke('palette:hide');
  },
  env = {
    nav: (o, l) => {
      window.omni.invoke('main:show', o, l);
      hide();
    },
    close: hide,
    ai: (o) => askAi(o),
  };
function mark() {
  [...list.children].forEach((element, l) => element.classList.toggle('active', l === sel));
  list.children[sel]?.scrollIntoView({
    block: 'nearest',
  });
}
function render() {
  clear(
    list,
    items.map((o, l) =>
      h(
        'div',
        {
          class: ['pal-item', l === sel && 'active'],
          onMousedown: (event) => {
            if (event.button !== 0) return;
            event.preventDefault();
            run(o);
          },
          onMousemove: () => {
            sel !== l && ((sel = l), mark());
          },
        },
        icon(o.icon || 'chevron-right'),
        h(
          'div',
          {
            style: {
              minWidth: 0,
            },
          },
          h(
            'div',
            {
              class: 't ellipsis',
            },
            o.title
          ),
          o.sub
            ? h(
                'div',
                {
                  class: 's ellipsis',
                },
                o.sub
              )
            : null
        ),
        o.hint
          ? h(
              'span',
              {
                class: 'k',
              },
              o.hint
            )
          : null
      )
    )
  );
  list.classList.toggle('hidden', !items.length);
  resize();
}
async function update() {
  const o = ++token,
    l = await suggest(inp.value, env).catch((error) => [
      {
        icon: 'alert-triangle',
        title: 'Ошибка',
        sub: error.message,
      },
    ]);
  if (o !== token) return;
  items = l;
  sel = 0;
  render();
}
async function run(o) {
  if (!o) return;
  if (o.fill) {
    inp.value = o.fill;
    inp.focus();
    update();
    return;
  }
  if (o.copy) {
    await window.omni.invoke('clipboard:write', o.copy);
    flash(o.copyLabel || 'Скопировано: ' + o.copy);
    setTimeout(hide, 500);
    return;
  }
  if (!o.run) return;
  try {
    const l = await o.run();
    if (typeof l === 'string') (flash(l), setTimeout(hide, 900));
    else {
      if (!o.keep) hide();
    }
  } catch (error) {
    flash('Ошибка: ' + error.message);
  }
}
function flash(o) {
  clear(
    msg,
    h(
      'span',
      {
        style: {
          color: 'var(--ok)',
        },
      },
      o
    )
  );
  resize();
  setTimeout(() => {
    clear(msg);
    resize();
  }, 2500);
}
async function askAi(o) {
  aiCtrl?.abort();
  aiCtrl = new AbortController();
  items = [];
  render();
  answer.classList.remove('hidden');
  clear(
    answer,
    h('span', {
      class: 'spinner',
    })
  );
  resize();
  let l = '';
  try {
    await api.stream(
      '/ai/chat',
      {
        messages: [
          {
            role: 'user',
            content: o,
          },
        ],
      },
      (D) => {
        D.t === 'd' &&
          ((l += D.v), renderMd(answer, l), resize(), (answer.scrollTop = answer.scrollHeight));
        D.t === 'err' &&
          (clear(
            answer,
            h(
              'div',
              {
                class: 'banner warn',
              },
              icon('alert-triangle'),
              D.v
            )
          ),
          resize());
      },
      aiCtrl.signal
    );
    if (l) clear(msg, h('span', 'Ctrl+C — копировать ответ'));
    answer.dataset.text = l;
  } catch (error) {
    if (error.name !== 'AbortError')
      clear(
        answer,
        h(
          'div',
          {
            class: 'banner warn',
          },
          icon('alert-triangle'),
          error.message
        )
      );
  }
  resize();
}
let timer;
inp.addEventListener('input', () => {
  answer.classList.add('hidden');
  clearTimeout(timer);
  timer = setTimeout(update, 120);
});
inp.addEventListener('keydown', (event) => {
  if (event.key === 'ArrowDown')
    ((sel = Math.min(items.length - 1, sel + 1)), mark(), event.preventDefault());
  else {
    if (event.key === 'ArrowUp') ((sel = Math.max(0, sel - 1)), mark(), event.preventDefault());
    else {
      if (event.key === 'Tab') {
        event.preventDefault();
        const l = items[sel];
        if (l?.fill) inp.value = l.fill;
        update();
      } else {
        if (event.key === 'Enter' && event.ctrlKey && answer.dataset.text)
          env.nav('ai', {
            ask: inp.value.replace(/^(ai|ask|ии|\?)\s+/i, ''),
          });
        else {
          if (event.key === 'Enter') run(items[sel]);
          else {
            if (event.key === 'Escape') hide();
            else
              keyOf(event) === 'c' &&
                event.ctrlKey &&
                !inp.selectionEnd &&
                answer.dataset.text &&
                (window.omni.invoke('clipboard:write', answer.dataset.text), flash('Ответ скопирован'));
          }
        }
      }
    }
  }
});
window.omni.on('palette:show', async () => {
  lastH = 0;
  clearTimeout(timer);
  inp.value = '';
  answer.classList.add('hidden');
  delete answer.dataset.text;
  inp.focus();
  update();
  await settings.load().catch(() => {});
  applyTheme();
});
await window.omni.invoke('palette:ready');
