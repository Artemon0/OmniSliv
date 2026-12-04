import { api } from '../api.js';
import { h, clear, icon, btn, toast, pickFiles } from '../ui.js';
export const QUICK = ['👍', '❤️', '😂', '😮', '😢', '🔥', '🎉', '👎'];
const EMOJI = {
    Смайлы:
      '😀😃😄😁😆😅🤣😂🙂🙃😉😊😇🥰😍🤩😘😗😚😙😋😛😜🤪😝🤑🤗🤭🤫🤔🤐🤨😐😑😶😏😒🙄😬😌😔😪🤤😴😷🤒🤕🤢🤮🥵🥶🥴😵🤯🤠🥳😎🤓🧐😕😟🙁😮😯😲😳🥺😦😧😨😰😥😢😭😱😖😣😞😓😩😫🥱😤😡😠🤬😈👿💀💩🤡👻👽🤖😺😸😹😻😼😽🙀😿😾',
    'Жесты и люди':
      '👋🤚🖐️✋🖖👌🤌🤏✌️🤞🤟🤘🤙👈👉👆🖕👇☝️👍👎✊👊🤛🤜👏🙌👐🤲🤝🙏✍️💪🦾👀🧠👶🧒👦👧🧑👨👩🧓👴👵🙋🙅🙆🤷🤦💃🕺👯',
    Сердечки: '❤️🧡💛💚💙💜🖤🤍🤎💔❣️💕💞💓💗💖💘💝💟',
    'Животные и природа':
      '🐶🐱🐭🐹🐰🦊🐻🐼🐨🐯🦁🐮🐷🐸🐵🙈🙉🙊🐔🐧🐦🐤🦆🦅🦉🦇🐺🐗🐴🦄🐝🐛🦋🐌🐞🐢🐍🦖🐙🦑🦀🐬🐳🦈🌵🌲🌴🌱🍀🍁🌸🌹🌻🌞🌝🌚⭐🌈☀️⛅🌧️❄️☃️🌊',
    Еда: '🍏🍎🍐🍊🍋🍌🍉🍇🍓🍒🍑🥭🍍🥥🥝🍅🥑🥕🌽🍞🧀🥚🍳🥓🍔🍟🍕🌭🥪🌮🌯🍣🍜🍝🍩🍪🎂🍰🧁🍫🍬🍭🍿☕🍵🥤🍺🍻🥂🍷',
    Занятия: '⚽🏀🏈⚾🎾🏐🏉🎱🏓🏸🥊🎮🕹️🎲🧩♟️🎯🎳🏆🥇🥈🥉🎸🎹🥁🎤🎧🎬🎨🎭🚗🏎️✈️🚀🛸🏠💻🖥️⌨️🖱️📱📷🎥',
    Символы: '✅☑️❌⭕❗❓‼️⁉️💯🔥✨⚡💥💫⭐🌟🎉🎊🎁🎈💡📌📎🔒🔓🔑⏰⏳💬💭🗯️👁️‍🗨️🆗🆕🆒🆙🔝➕➖✖️➗♾️💲',
  },
  segmenter = new Intl.Segmenter('ru', {
    granularity: 'grapheme',
  });
export const graphemes = (o) => [...segmenter.segment(o)].map((l) => l.segment);
export const onlyEmoji = (o) => {
  const l = (o || '').trim();
  if (!l || l.length > 40) return false;
  const D = graphemes(l);
  return D.length <= 3 && D.every((W) => /\p{Extended_Pictographic}|\p{Regional_Indicator}/u.test(W));
};
let pop = null;
export function closePop() {
  if (!pop) return;
  pop.el.remove();
  document.removeEventListener('mousedown', pop.away, true);
  document.removeEventListener('keydown', pop.esc, true);
  pop = null;
}
function popover(o, l, D) {
  closePop();
  const imPopElement = h(
    'div',
    {
      class: 'im-pop',
    },
    l
  );
  document.body.appendChild(imPopElement);
  const J = o
      ? o.getBoundingClientRect()
      : {
          left: D?.x ?? 100,
          top: D?.y ?? 100,
          bottom: D?.y ?? 100,
        },
    offsetWidth = imPopElement.offsetWidth,
    offsetHeight = imPopElement.offsetHeight,
    n = Math.min(innerWidth - offsetWidth - 8, Math.max(8, J.left - (o ? 0 : offsetWidth / 2)));
  let S = J.top - offsetHeight - 6;
  if (S < 8) S = Math.min(innerHeight - offsetHeight - 8, J.bottom + 6);
  imPopElement.style.left = n + 'px';
  imPopElement.style.top = S + 'px';
  const j = (m) => {
      if (!imPopElement.contains(m.target)) closePop();
    },
    g = (event) => {
      event.key === 'Escape' && (event.stopPropagation(), closePop());
    };
  setTimeout(() => document.addEventListener('mousedown', j, true));
  document.addEventListener('keydown', g, true);
  pop = {
    el: imPopElement,
    away: j,
    esc: g,
  };
  return imPopElement;
}
const RECENT = 'im-emoji-recent',
  recent = () => {
    try {
      return JSON.parse(localStorage.getItem(RECENT) || '[]');
    } catch {
      return [];
    }
  },
  remember = (o) => {
    try {
      localStorage.setItem(RECENT, JSON.stringify([o, ...recent().filter((l) => l !== o)].slice(0, 24)));
    } catch {}
  };
export function reactionBar(o, l, D) {
  popover(
    o,
    h(
      'div',
      {
        class: 'im-quick',
      },
      QUICK.map((W) =>
        h(
          'button',
          {
            class: 'im-qr',
            type: 'button',
            onClick: () => {
              closePop();
              remember(W);
              l(W);
            },
          },
          W
        )
      ),
      h(
        'button',
        {
          class: 'im-qr more',
          type: 'button',
          title: 'Все эмодзи',
          onClick: () =>
            emojiPicker(
              o,
              (W) => {
                closePop();
                l(W);
              },
              {
                at: D,
              }
            ),
        },
        icon('plus', 16)
      )
    ),
    D
  );
}
export function emojiPicker(o, l, { at: D, stickers: stickers, keepOpen: keepOpen } = {}) {
  let z = 'emoji';
  const imEpTabsElement = h('div', {
      class: 'im-ep-tabs',
    }),
    imEpBodyElement = h('div', {
      class: 'im-ep-body',
    }),
    S = (m) => {
      remember(m);
      if (!keepOpen) closePop();
      l(m);
    },
    j = (m) =>
      h(
        'div',
        {
          class: 'im-ep-grid',
        },
        m.map((x) =>
          h(
            'button',
            {
              class: 'im-ep-e',
              type: 'button',
              onClick: () => S(x),
            },
            x
          )
        )
      ),
    g = () => {
      clear(
        imEpTabsElement,
        h(
          'button',
          {
            class: ['im-ep-tab', z === 'emoji' && 'on'],
            type: 'button',
            onClick: () => {
              z = 'emoji';
              g();
            },
          },
          icon('face-slightly-smiling', 14),
          'Эмодзи'
        ),
        stickers
          ? h(
              'button',
              {
                class: ['im-ep-tab', z === 'stickers' && 'on'],
                type: 'button',
                onClick: () => {
                  z = 'stickers';
                  g();
                },
              },
              icon('sticker', 14),
              'Стикеры и GIF'
            )
          : null
      );
      if (z === 'stickers') return stickers.draw(imEpBodyElement);
      const m = recent();
      clear(
        imEpBodyElement,
        m.length
          ? [
              h(
                'div',
                {
                  class: 'im-ep-cat',
                },
                'Недавние'
              ),
              j(m),
            ]
          : null,
        Object.entries(EMOJI).flatMap(([x, X]) => [
          h(
            'div',
            {
              class: 'im-ep-cat',
            },
            x
          ),
          j(graphemes(X)),
        ])
      );
    };
  popover(
    o,
    h(
      'div',
      {
        class: 'im-ep',
      },
      imEpTabsElement,
      imEpBodyElement
    ),
    D
  );
  g();
}
const COL = 'imstickers',
  MAX_STICKER = 2 * 1024 * 1024,
  blobB64 = (o) =>
    new Promise((l, D) => {
      const fileReader = new FileReader();
      fileReader.onload = () => l(String(fileReader.result).split(',')[1]);
      fileReader.onerror = () => D(fileReader.error);
      fileReader.readAsDataURL(o);
    }),
  MIME = {
    gif: 'image/gif',
    png: 'image/png',
    webp: 'image/webp',
    jpg: 'image/jpeg',
    jpeg: 'image/jpeg',
  },
  fileUrl = (o) =>
    'file:///' +
    String(o)
      .replace(/\\/g, '/')
      .split('/')
      .map(encodeURIComponent)
      .join('/')
      .replace(/^([A-Za-z])%3A/, '$1:');
export async function saveSticker(o, l, D) {
  if (!l.startsWith('image/') || l.includes('svg'))
    throw new Error('Стикером может быть только картинка или GIF');
  if (D.size > MAX_STICKER) throw new Error('Стикер больше 2 МБ');
  await api.store.put(COL, {
    name: o.replace(/^sticker-/, ''),
    mime: l,
    data: await blobB64(D),
    size: D.size,
    added: Date.now(),
  });
  toast('Сохранено в стикеры', o.replace(/^sticker-/, ''), 'success');
}
export function stickerPanel({ onSend: onSend }) {
  const l = {
    async draw(D) {
      const W = (await api.store.list(COL).catch(() => [])).sort(
        (left, right) => (right.added || 0) - (left.added || 0)
      );
      clear(
        D,
        h(
          'div',
          {
            class: 'im-ep-cat row',
          },
          h(
            'span',
            {
              class: 'grow',
            },
            'Мои стикеры и GIF'
          ),
          btn('Добавить', {
            icon: 'plus',
            cls: 'sm',
            onClick: async () => {
              await addFromFiles();
              l.draw(D);
            },
          })
        ),
        W.length
          ? h(
              'div',
              {
                class: 'im-st-grid',
              },
              W.map((J) =>
                h(
                  'button',
                  {
                    class: 'im-st',
                    type: 'button',
                    title: J.name + ' — правый клик, чтобы удалить',
                    onClick: () => {
                      closePop();
                      onSend(J);
                    },
                    onContextmenu: async (event) => {
                      event.preventDefault();
                      await api.store.del(COL, J.id);
                      l.draw(D);
                    },
                  },
                  h('img', {
                    src: 'data:' + J.mime + ';base64,' + J.data,
                    alt: J.name,
                    loading: 'lazy',
                  })
                )
              )
            )
          : h(
              'div',
              {
                class: 'small muted',
                style: {
                  padding: '8px 10px',
                },
              },
              'Пока пусто. Добавьте картинки и GIF с компьютера — или нажмите правой кнопкой на картинку в чате → «Сохранить в стикеры».'
            )
      );
    },
  };
  return l;
}
async function addFromFiles() {
  const o = await pickFiles({
    multi: true,
    title: 'Стикеры: картинки и GIF (до 2 МБ)',
    filters: [
      {
        name: 'Картинки',
        extensions: Object.keys(MIME),
      },
    ],
  });
  for (const l of o || []) {
    const D = l.split(/[\\/]/).pop();
    try {
      const W = await (await fetch(fileUrl(l))).blob();
      await saveSticker(D, MIME[D.split('.').pop().toLowerCase()] || W.type, W);
    } catch (error) {
      toast('Не добавлено', D + ': ' + error.message, 'error');
    }
  }
}
