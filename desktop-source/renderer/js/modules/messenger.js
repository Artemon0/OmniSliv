import { api } from '../api.js';
import {
  h,
  clear,
  icon,
  btn,
  iconBtn,
  guard,
  toast,
  toastError,
  modal,
  field,
  input,
  select,
  toggle,
  confirmDialog,
  promptDialog,
  time,
  copy,
  ctxMenu,
  bytes,
  pickFiles,
  debounce,
} from '../ui.js';
import {
  reactionBar,
  emojiPicker,
  stickerPanel,
  saveSticker,
  closePop,
  onlyEmoji,
} from './messenger-extras.js';
import { openImageViewer } from '../image-viewer.js';
import { openMic, pickMic, rawMeter, silentMicText } from '../mic-pick.js';
const STANDALONE = /standalone\.html/.test(location.pathname),
  TTLS = [
    [0, 'Выключены'],
    [30, '30 секунд'],
    [300, '5 минут'],
    [3600, '1 час'],
    [86400, '1 день'],
    [604800, '1 неделя'],
  ],
  ttlLabel = (o) => (TTLS.find((l) => l[0] === o)?.[1] || o + ' с').toLowerCase(),
  COLORS = [
    '#7c5cff',
    '#3b82f6',
    '#22c55e',
    '#f59e0b',
    '#ef4444',
    '#06b6d4',
    '#ec4899',
    '#a855f7',
    '#14b8a6',
    '#f97316',
  ],
  colorOf = (o = '') =>
    COLORS[[...o].reduce((l, D) => (l * 31 + D.charCodeAt(0)) >>> 0, 7) % COLORS.length];
function avatar(o, l, D = 40, W) {
  if (l)
    return h('img', {
      class: 'im-ava',
      src: l,
      style: {
        width: D + 'px',
        height: D + 'px',
      },
      alt: '',
    });
  const J =
    (o || '?')
      .trim()
      .split(/\s+/)
      .slice(0, 2)
      .map((z) => z[0])
      .join('')
      .toUpperCase() || '?';
  return h(
    'div',
    {
      class: 'im-ava',
      style: {
        width: D + 'px',
        height: D + 'px',
        background: colorOf(W || o),
        fontSize: Math.round(D * 0.38) + 'px',
      },
    },
    J
  );
}
function chatAva(o, l) {
  if (o.room)
    return h(
      'div',
      {
        class: 'im-ava group official',
        style: {
          width: l + 'px',
          height: l + 'px',
        },
      },
      icon(o.kind === 'channel' ? 'megaphone' : 'messages-square', Math.round(l * 0.45))
    );
  if (o.kind === 'group')
    return h(
      'div',
      {
        class: 'im-ava group',
        style: {
          background: colorOf(o.id),
          width: l + 'px',
          height: l + 'px',
        },
      },
      icon('users', Math.round(l * 0.43))
    );
  return avatar(o.title, o.avatar, l, o.peer);
}
const MAX_FILE = 5 * 1024 * 1024;
function dayLabel(o) {
  const date = new Date(o),
    date2 = new Date(),
    date3 = new Date();
  date3.setDate(date3.getDate() - 1);
  if (date.toDateString() === date2.toDateString()) return 'Сегодня';
  if (date.toDateString() === date3.toDateString()) return 'Вчера';
  return date.toLocaleDateString('ru-RU', {
    day: 'numeric',
    month: 'long',
    year: date.getFullYear() === date2.getFullYear() ? undefined : 'numeric',
  });
}
function shortTime(o) {
  if (!o) return '';
  const date = new Date(o);
  if (date.toDateString() === new Date().toDateString()) return time(o);
  return date.toLocaleDateString('ru-RU', {
    day: '2-digit',
    month: '2-digit',
  });
}
function richText(o) {
  const imTextElement = h('div', {
      class: 'im-text',
    }),
    D = /(https?:\/\/[^\s<>"']+)/g;
  let W = 0;
  for (const J of o.matchAll(D)) {
    if (J.index > W) imTextElement.append(o.slice(W, J.index));
    const z = J[0];
    imTextElement.append(
      h(
        'a',
        {
          href: '#',
          onClick: (event) => {
            event.preventDefault();
            window.omni.invoke('shell:external', z);
          },
        },
        z
      )
    );
    W = J.index + z.length;
  }
  if (W < o.length) imTextElement.append(o.slice(W));
  return imTextElement;
}
function pickAvatar() {
  return new Promise((o) => {
    const l = h('input', {
      type: 'file',
      accept: 'image/png,image/jpeg,image/webp,image/gif,image/bmp',
    });
    l.onchange = () => {
      const D = l.files?.[0];
      if (!D) return o(null);
      const image = new Image();
      image.onload = () => {
        const J = Math.min(image.width, image.height),
          canvas = document.createElement('canvas');
        canvas.width = canvas.height = 256;
        canvas
          .getContext('2d')
          .drawImage(image, (image.width - J) / 2, (image.height - J) / 2, J, J, 0, 0, 256, 256);
        URL.revokeObjectURL(image.src);
        o(canvas.toDataURL('image/jpeg', 0.85));
      };
      image.onerror = () => o(null);
      image.src = URL.createObjectURL(D);
    };
    l.click();
  });
}
const b64 = (o) => {
  const bytes2 = new Uint8Array(o);
  let D = '';
  for (let W = 0; W < bytes2.length; W += 32768)
    D += String.fromCharCode(...bytes2.subarray(W, W + 32768));
  return btoa(D);
};
export default {
  async mount(root, { params: params }) {
    let D = null,
      W = [],
      J = [],
      z = null,
      P = null,
      n = [],
      S = false,
      j = null,
      g = null,
      m = true,
      x = '';
    const X = new Map();
    root.classList.add('im-root');
    const imMeElement = h('div', {
        class: 'im-me',
      }),
      U = input({
        placeholder: 'Поиск чатов',
        cls: 'sm',
        onInput: (pb) => {
          x = pb.trim().toLowerCase();
          R();
        },
      }),
      imListElement = h('div', {
        class: 'im-list',
      }),
      imHeadElement = h('div', {
        class: 'im-head',
      }),
      imMsgsElement = h('div', {
        class: 'im-msgs',
      }),
      imFindElement = h('div', {
        class: 'im-find',
        hidden: true,
      }),
      imPinbarElement = h('div', {
        class: 'im-pinbar',
        hidden: true,
      }),
      imBarElement = h('div', {
        class: 'im-bar',
      }),
      q = iconBtn('paperclip', 'Прикрепить файлы', () => pr()),
      imInputElement = h('textarea', {
        class: 'im-input',
        rows: 1,
        placeholder: 'Сообщение…',
      }),
      element = iconBtn('mic', 'Голосовое сообщение (правый клик — выбрать микрофон)', () => pY());
    element.addEventListener('contextmenu', (pb) => {
      pb.preventDefault();
      if (!pZ) pickMic();
    });
    const c = btn('', {
        icon: 'send-horizontal',
        cls: 'primary icon',
        title: 'Отправить',
        onClick: () => pH(),
      }),
      Q = iconBtn('face-slightly-smiling', 'Эмодзи, стикеры и GIF', () =>
        emojiPicker(Q, pf, {
          keepOpen: true,
          stickers: stickerPanel({
            onSend: pi,
          }),
        })
      ),
      imComposerElement = h(
        'div',
        {
          class: 'im-composer',
        },
        imBarElement,
        h(
          'div',
          {
            class: 'im-box',
          },
          Q,
          q,
          imInputElement,
          element,
          c
        )
      ),
      imMainElement = h(
        'div',
        {
          class: 'im-main',
        },
        imHeadElement,
        imFindElement,
        imPinbarElement,
        imMsgsElement,
        imComposerElement
      ),
      Z = h(
        'div',
        {
          class: 'im',
        },
        h(
          'div',
          {
            class: 'im-side',
          },
          imMeElement,
          h(
            'div',
            {
              class: 'row',
              style: {
                padding: '0 10px 8px',
                gap: '6px',
              },
            },
            h(
              'div',
              {
                class: 'grow',
              },
              U
            ),
            iconBtn('user-plus', 'Добавить контакт', () => pA()),
            iconBtn('users', 'Новая группа', () => pV()),
            STANDALONE
              ? null
              : iconBtn('app-window', 'Открыть мессенджер в отдельном окне', () =>
                  window.omni.invoke('standalone:open', 'messenger')
                )
          ),
          imListElement
        ),
        imMainElement
      );
    imInputElement.addEventListener('input', () => {
      imInputElement.style.height = 'auto';
      imInputElement.style.height = Math.min(200, imInputElement.scrollHeight) + 'px';
      if (z && imInputElement.value && !g) pK();
    });
    imInputElement.addEventListener('keydown', (pb) => {
      pb.key === 'Enter' && !pb.shiftKey && !pb.isComposing && (pb.preventDefault(), pH());
      pb.key === 'Escape' && (j || g) && ((j = null), (g = null), (imInputElement.value = ''), ps());
      if (pb.key === 'ArrowUp' && !imInputElement.value && !L(z)?.room) {
        const pT = [...n].reverse().find((pO) => pO.from === '' && pO.kind === 'msg' && pO.text);
        pT && (pb.preventDefault(), pW(pT));
      }
    });
    imMainElement.addEventListener('paste', async (pb) => {
      if (!z || !w()) return;
      const pT = [...(pb.clipboardData?.files || [])];
      if (pT.length) {
        pb.preventDefault();
        const E0 = pT.find((E1) => E1.size > MAX_FILE);
        if (E0) return toast('Файл больше 5 МБ', E0.name, 'error');
        py(
          await Promise.all(
            pT.map(async (E1) => ({
              name: E1.name || 'image.png',
              mime: E1.type || 'application/octet-stream',
              data: b64(await E1.arrayBuffer()),
              size: E1.size,
            }))
          )
        );
        return;
      }
      if (pb.clipboardData?.getData('text')) return;
      const pO = await window.omni.invoke('clipboard:files').catch(() => []);
      pO?.length && (pb.preventDefault(), pq(pO));
    });
    imMainElement.addEventListener('dragover', (pb) => {
      z && (pb.preventDefault(), pb.stopPropagation(), imMainElement.classList.add('drop'));
    });
    imMainElement.addEventListener('dragleave', () => imMainElement.classList.remove('drop'));
    imMainElement.addEventListener('drop', (pb) => {
      if (!z) return;
      pb.preventDefault();
      pb.stopPropagation();
      imMainElement.classList.remove('drop');
      const pT = [...(pb.dataTransfer?.files || [])]
        .map((pO) => window.omni.pathForFile(pO))
        .filter(Boolean);
      if (pT.length) pq(pT);
    });
    let Y = true;
    const G = () => {
      imMsgsElement.scrollTop = imMsgsElement.scrollHeight;
    };
    imMsgsElement.addEventListener('scroll', () => {
      Y = imMsgsElement.scrollHeight - imMsgsElement.scrollTop - imMsgsElement.clientHeight < 40;
      if (imMsgsElement.scrollTop < 60 && S && !Y) e();
    });
    imMsgsElement.addEventListener(
      'load',
      () => {
        if (Y) G();
      },
      true
    );
    imMsgsElement.addEventListener(
      'loadedmetadata',
      () => {
        if (Y) G();
      },
      true
    );
    new ResizeObserver(() => {
      if (Y) G();
    }).observe(imMsgsElement);
    async function t() {
      D = await api.get('/messenger/state');
      if (D.broken) return v();
      if (!D.exists) return A();
      if (D.locked) return V();
      if (!root.contains(Z)) clear(root, Z);
      a();
      await d();
    }
    function A() {
      const pb = input({
          placeholder: 'Как вас будут видеть собеседники',
        }),
        pT = btn('Создать аккаунт', {
          icon: 'message-circle-more',
          cls: 'primary',
          onClick: async () => {
            pT.disabled = true;
            try {
              await api.post('/messenger/setup', {
                name: pb.value,
                password: null,
              });
              await t();
            } catch (error) {
              toastError(error);
            } finally {
              pT.disabled = false;
            }
          },
        });
      pb.addEventListener('keydown', (event) => {
        if (event.key === 'Enter') pT.click();
      });
      clear(
        root,
        h(
          'div',
          {
            class: 'im-welcome',
          },
          h(
            'div',
            {
              class: 'card im-card',
            },
            h(
              'div',
              {
                class: 'im-logo',
              },
              icon('message-circle-more', 30)
            ),
            h('h2', 'Мессенджер'),
            field('Ваше имя', pb),
            h(
              'div',
              {
                class: 'row',
                style: {
                  marginTop: '14px',
                },
              },
              h('div', {
                class: 'grow',
              }),
              pT
            )
          )
        )
      );
      setTimeout(() => pb.focus(), 30);
    }
    function v() {
      const pb = btn('Попробовать снова', {
          icon: 'refresh-cw',
          onClick: async () => {
            pb.disabled = true;
            try {
              await api.post('/messenger/reopen');
              await t();
            } catch (error) {
              toastError(error);
            } finally {
              pb.disabled = false;
            }
          },
        }),
        pT = btn('Создать новый аккаунт', {
          icon: 'user-plus',
          cls: 'primary',
          onClick: async () => {
            if (
              !(await confirmDialog(
                'Нечитаемая переписка будет перенесена в отдельную папку рядом с данными OmniDesk (не удаляется), а здесь начнётся новый аккаунт с новым ID. Контактам нужно будет добавить вас заново.',
                {
                  title: 'Создать новый аккаунт?',
                  ok: 'Создать новый',
                  danger: true,
                }
              ))
            )
              return;
            const pO = await guard(() => api.post('/messenger/set-aside'));
            pO && (toast('Переписка отложена', pO.folder, 'info', null, 9000), await t());
          },
        });
      clear(
        root,
        h(
          'div',
          {
            class: 'im-welcome',
          },
          h(
            'div',
            {
              class: 'card im-card narrow',
            },
            h(
              'div',
              {
                class: 'im-logo',
              },
              icon('triangle-alert', 28)
            ),
            h('h2', 'Переписка не открывается'),
            h(
              'p',
              {
                class: 'muted',
              },
              D.broken
            ),
            h(
              'p',
              {
                class: 'small muted',
              },
              'Если вы восстанавливали бекап, восстановите его ещё раз целиком и нажмите «Попробовать снова». Если переписка не нужна — создайте новый аккаунт.'
            ),
            h(
              'div',
              {
                class: 'row wrap',
                style: {
                  marginTop: '12px',
                  gap: '8px',
                },
              },
              h('div', {
                class: 'grow',
              }),
              pb,
              pT
            )
          )
        )
      );
    }
    function V() {
      const pb = input({
          type: 'password',
          placeholder: 'Пароль мессенджера',
          style: {
            width: '100%',
          },
        }),
        pT = btn('Открыть', {
          icon: 'lock-open',
          cls: 'primary',
          onClick: pO,
        });
      async function pO() {
        pT.disabled = true;
        try {
          await api.post('/messenger/unlock', {
            password: pb.value,
          });
          await t();
        } catch (E0) {
          toastError(E0);
          pb.select();
        } finally {
          pT.disabled = false;
        }
      }
      pb.addEventListener('keydown', (E0) => {
        if (E0.key === 'Enter') pO();
      });
      clear(
        root,
        h(
          'div',
          {
            class: 'im-welcome',
          },
          h(
            'div',
            {
              class: 'card im-card narrow',
            },
            h(
              'div',
              {
                class: 'im-logo',
              },
              icon('lock', 28)
            ),
            h('h2', 'Мессенджер заблокирован'),
            h(
              'p',
              {
                class: 'muted',
              },
              'Переписка зашифрована вашим паролем. Пока она закрыта, новые сообщения ждут на сервере в зашифрованном виде.'
            ),
            pb,
            h(
              'div',
              {
                class: 'row',
                style: {
                  marginTop: '12px',
                },
              },
              h('div', {
                class: 'grow',
              }),
              pT
            )
          )
        )
      );
      setTimeout(() => pb.focus(), 30);
    }
    function a() {
      const pb = D.me || {};
      clear(
        imMeElement,
        h(
          'div',
          {
            class: 'im-me-ava',
            onClick: () => pt(),
            title: 'Мой профиль',
          },
          avatar(pb.name, pb.avatar, 38, pb.id),
          h('span', {
            class: ['im-dot', D.online ? 'on' : 'off'],
            title: D.online ? 'На связи с сервером' : D.error || 'Нет связи',
          })
        ),
        h(
          'div',
          {
            class: 'grow im-me-text',
            onClick: () => pt(),
          },
          h(
            'b',
            {
              class: 'ellipsis',
            },
            pb.name || 'Без имени'
          ),
          h(
            'div',
            {
              class: 'tiny muted ellipsis',
            },
            (pb.num ? 'ID ' + pb.num + ' · ' : '') +
              (D.online ? (D.outbox ? 'отправка: ' + D.outbox : 'на связи') : D.error || 'нет связи')
          )
        ),
        D.mode === 'password'
          ? iconBtn('lock', 'Заблокировать', async () => {
              await guard(() => api.post('/messenger/lock'));
              t();
            })
          : null,
        iconBtn('settings-2', 'Настройки мессенджера', () => pN())
      );
    }
    async function d() {
      [W, J] = await Promise.all([api.get('/messenger/chats'), api.get('/messenger/contacts')]);
      R();
      z && !W.find((pb) => pb.id === z) && ((z = null), (n = []));
      if (!z && params?.chat) z = params.chat;
      B();
    }
    const C = debounce(async () => {
      if (!D || D.locked || !D.exists) return;
      try {
        [W, J] = await Promise.all([api.get('/messenger/chats'), api.get('/messenger/contacts')]);
      } catch {
        return;
      }
      R();
      T();
      pg();
    }, 120);
    function L(pb) {
      return W.find((pT) => pT.id === pb);
    }
    function w(pb = L(z)) {
      return !!pb && pb.state !== 'left' && pb.state !== 'blocked' && pb.canPost !== false;
    }
    function R() {
      const pb = W.filter(
        (pT) => !x || pT.title.toLowerCase().includes(x) || (pT.lastText || '').toLowerCase().includes(x)
      );
      if (!W.length) {
        clear(
          imListElement,
          h(
            'div',
            {
              class: 'im-empty',
            },
            icon('message-circle-plus', 28),
            h('b', 'Чатов пока нет'),
            h(
              'div',
              {
                class: 'small muted',
              },
              'Отправьте другу свой ID и добавьте его ID у себя.'
            ),
            btn('Мой ID', {
              icon: 'hash',
              cls: 'sm',
              onClick: () => pt(),
            }),
            btn('Добавить контакт', {
              icon: 'user-plus',
              cls: 'sm primary',
              onClick: () => pA(),
            })
          )
        );
        return;
      }
      clear(
        imListElement,
        pb.map((pT) => {
          const pO = X.get(pT.id),
            E0 = pO && pO.until > Date.now();
          return h(
            'div',
            {
              class: ['im-item', pT.id === z && 'active'],
              onClick: () => k(pT.id),
              onContextmenu: (E1) => N(E1, pT),
            },
            h(
              'div',
              {
                class: 'im-ava-wrap',
              },
              chatAva(pT, 42),
              pT.presence?.online
                ? h('span', {
                    class: 'im-on',
                    title: 'В сети',
                  })
                : null
            ),
            h(
              'div',
              {
                class: 'grow im-item-text',
              },
              h(
                'div',
                {
                  class: 'row',
                },
                h(
                  'b',
                  {
                    class: 'ellipsis grow',
                  },
                  pT.title
                ),
                pT.official
                  ? h(
                      'span',
                      {
                        class: 'im-official',
                        title: 'Официальный чат OmniDesk — закреплён у всех',
                      },
                      icon('badge-check', 13)
                    )
                  : null,
                pT.verified
                  ? h(
                      'span',
                      {
                        class: 'im-verified',
                        title: 'Код безопасности сверен',
                      },
                      icon('badge-check', 13)
                    )
                  : null,
                pT.ttl
                  ? h(
                      'span',
                      {
                        class: 'muted',
                        title: 'Исчезающие: ' + ttlLabel(pT.ttl),
                      },
                      icon('timer', 12)
                    )
                  : null,
                h(
                  'span',
                  {
                    class: 'tiny muted',
                  },
                  shortTime(pT.lastTs)
                )
              ),
              h(
                'div',
                {
                  class: 'row',
                },
                h(
                  'span',
                  {
                    class: ['small ellipsis grow im-last', E0 && 'accent'],
                  },
                  E0
                    ? 'печатает…'
                    : pT.state === 'request'
                      ? 'Хочет добавить вас в контакты'
                      : pT.state === 'left'
                        ? 'Вы не в группе'
                        : pT.lastText || ' '
                ),
                pT.pinned
                  ? h(
                      'span',
                      {
                        class: 'muted',
                      },
                      icon('pin', 12)
                    )
                  : null,
                pT.state === 'request'
                  ? h(
                      'span',
                      {
                        class: 'badge warn',
                      },
                      'запрос'
                    )
                  : null,
                pT.unread
                  ? h(
                      'span',
                      {
                        class: 'im-unread',
                      },
                      pT.unread > 99 ? '99+' : pT.unread
                    )
                  : null
              )
            )
          );
        })
      );
    }
    function N(pb, pT) {
      if (pT.room)
        return ctxMenu(pb, [
          {
            label: 'Очистить историю у меня',
            icon: 'eraser',
            onClick: () => pw(pT),
          },
        ]);
      ctxMenu(pb, [
        {
          label: pT.pinned ? 'Открепить' : 'Закрепить',
          icon: 'pin',
          onClick: () =>
            guard(() =>
              api.post('/messenger/chats/' + pT.id + '/pin', {
                pinned: !pT.pinned,
              })
            ),
        },
        {
          label: 'Очистить историю',
          icon: 'eraser',
          onClick: () => pw(pT),
        },
        {
          label: pT.kind === 'group' ? 'Выйти и удалить' : 'Удалить чат',
          icon: 'trash-2',
          danger: true,
          onClick: () => pR(pT),
        },
      ]);
    }
    async function k(pb) {
      pb !== z && ((pM = []), (pj = -1), px(false));
      z = pb;
      j = null;
      g = null;
      R();
      await B();
      imInputElement.focus();
    }
    async function B() {
      T();
      ps();
      const pb = L(z);
      imComposerElement.style.display = w(pb) ? '' : 'none';
      imMainElement.querySelector('.im-readonly')?.remove();
      if (pb && pb.canPost === false)
        imComposerElement.before(
          h(
            'div',
            {
              class: 'im-readonly small muted',
            },
            icon('megaphone', 14),
            ' Это официальный канал — писать в него могут только администраторы'
          )
        );
      if (!pb) {
        clear(
          imMsgsElement,
          h(
            'div',
            {
              class: 'im-empty big',
            },
            icon('message-circle-more', 40),
            h('b', 'Выберите чат'),
            h(
              'div',
              {
                class: 'small muted',
              },
              'Все сообщения зашифрованы на этом компьютере и расшифровываются только у собеседника.'
            )
          )
        );
        return;
      }
      if (imMsgsElement.dataset.chat !== pb.id) clear(imMsgsElement);
      imMsgsElement.dataset.chat = pb.id;
      const pT = await api.get('/messenger/chats/' + z + '/messages?limit=80').catch((error) => {
        toastError(error);
        return {
          messages: [],
          more: false,
        };
      });
      if (pb.id !== z) return;
      n = pT.messages;
      S = pT.more;
      p5(true);
      pg();
      b();
    }
    async function e() {
      if (!n.length || e.busy) return;
      e.busy = true;
      try {
        const pb = await api.get('/messenger/chats/' + z + '/messages?limit=80&before=' + n[0].ts),
          scrollHeight = imMsgsElement.scrollHeight;
        n = [...pb.messages, ...n];
        S = pb.more;
        p5(false);
        imMsgsElement.scrollTop = imMsgsElement.scrollHeight - scrollHeight;
      } finally {
        e.busy = false;
      }
    }
    function b() {
      const pb = L(z);
      if (!pb || !m || !document.hasFocus()) return;
      if (pb.unread || n.some((pT) => pT.from && pT.status === 'new'))
        api.post('/messenger/chats/' + z + '/read').catch(() => {});
    }
    function T() {
      const pb = L(z);
      if (!pb) {
        clear(imHeadElement);
        imHeadElement.style.display = 'none';
        return;
      }
      imHeadElement.style.display = '';
      const pT = X.get(pb.id),
        pO =
          pT && pT.until > Date.now()
            ? h(
                'span',
                {
                  class: 'accent',
                },
                (pb.kind === 'group' ? pT.name + ' ' : '') + 'печатает…'
              )
            : pb.room
              ? pb.kind === 'channel'
                ? 'официальный канал OmniDesk'
                : 'общий чат всех пользователей OmniDesk'
              : pb.kind === 'group'
                ? (pb.members?.length || 0) +
                  ' участн.' +
                  (pb.ttl ? ' · исчезают через ' + ttlLabel(pb.ttl) : '')
                : [
                    pX(pb.presence),
                    pb.presence ? ' · ' : '',
                    pb.verified
                      ? h(
                          'span',
                          {
                            class: 'im-verified',
                          },
                          icon('badge-check', 12),
                          ' проверен'
                        )
                      : h('span', icon('lock', 11), ' шифрование'),
                    pb.ttl ? ' · исчезают через ' + ttlLabel(pb.ttl) : '',
                  ];
      clear(
        imHeadElement,
        h(
          'div',
          {
            class: 'row grow',
            style: {
              cursor: 'pointer',
              minWidth: 0,
            },
            onClick: () => pd(pb),
          },
          chatAva(pb, 36),
          h(
            'div',
            {
              style: {
                minWidth: 0,
              },
            },
            h(
              'b',
              {
                class: 'ellipsis',
                style: {
                  display: 'block',
                },
              },
              pb.title
            ),
            h(
              'div',
              {
                class: 'tiny muted',
              },
              pO
            )
          )
        ),
        O(pb) ? iconBtn('phone', 'Позвонить', () => p0(pb, false)) : null,
        O(pb) ? iconBtn('video', 'Видеозвонок', () => p0(pb, true)) : null,
        iconBtn('search', 'Поиск по переписке (Ctrl+F)', () => px()),
        pb.room ? null : iconBtn('timer', 'Исчезающие сообщения', () => pa(pb)),
        iconBtn('info', 'Информация', () => pd(pb))
      );
      imMainElement.querySelector('.im-callbar')?.remove();
      if (P) imHeadElement.after(p1());
      pb.state === 'request' && imHeadElement.after(p3(pb));
      imMainElement.querySelectorAll('.im-request').forEach((E0, E1, E2) => {
        if (pb.state !== 'request' || E1 < E2.length - 1) E0.remove();
      });
    }
    const O = (pb) => pb?.kind === 'direct' && pb.state === 'contact';
    async function p0(pb, pT) {
      if (P) return window.omni.invoke('call:focus');
      await guard(() =>
        api.post('/messenger/call/start', {
          peer: pb.peer,
          video: pT,
        })
      );
    }
    function p1() {
      const pb = P.phase === 'active' ? 'Идёт разговор' : P.outgoing ? 'Вызов…' : 'Входящий звонок';
      return h(
        'div',
        {
          class: 'banner im-callbar',
        },
        icon(P.video ? 'video' : 'phone'),
        h(
          'div',
          {
            class: 'grow',
          },
          h('b', pb + ': ' + P.title)
        ),
        btn('Вернуться к звонку', {
          cls: 'primary sm',
          icon: 'phone',
          onClick: () => window.omni.invoke('call:focus'),
        })
      );
    }
    function p2(pb, pT) {
      const pO = pb.call || {},
        E0 = pO.result !== 'ok',
        E1 =
          pO.result === 'missed'
            ? 'phone-missed'
            : E0
              ? pO.dir === 'out'
                ? 'phone-off'
                : 'phone-missed'
              : pO.dir === 'out'
                ? 'phone-outgoing'
                : 'phone-incoming';
      return h(
        'div',
        {
          class: ['im-call', pb.from === '' ? 'mine' : '', pO.result === 'missed' && 'missed'],
          'data-id': pb.id,
        },
        h(
          'div',
          {
            class: 'im-call-ic',
          },
          icon(pO.video ? (E0 ? 'video-off' : 'video') : E1, 18)
        ),
        h(
          'div',
          {
            class: 'im-call-t',
          },
          h('b', pb.text),
          h(
            'span',
            {
              class: 'tiny muted',
            },
            shortTime(pb.ts)
          )
        ),
        O(pT) ? iconBtn(pO.video ? 'video' : 'phone', 'Перезвонить', () => p0(pT, !!pO.video)) : null
      );
    }
    function p3(pb) {
      return h(
        'div',
        {
          class: 'banner im-request',
        },
        icon('user-plus'),
        h(
          'div',
          {
            class: 'grow',
          },
          h('b', pb.title + ' хочет переписываться с вами'),
          h(
            'div',
            {
              class: 'small muted',
            },
            'Пока вы не примете запрос, он не узнает ваше имя и аватар. Ответ на сообщение тоже принимает запрос.'
          )
        ),
        btn('Принять', {
          cls: 'primary sm',
          icon: 'check',
          onClick: () =>
            guard(() =>
              api.put('/messenger/contacts/' + pb.peer, {
                action: 'accept',
              })
            ),
        }),
        btn('Заблокировать', {
          cls: 'sm danger',
          icon: 'ban',
          onClick: async () => {
            await guard(() =>
              api.put('/messenger/contacts/' + pb.peer, {
                action: 'block',
              })
            );
          },
        })
      );
    }
    function p4(pb, pT) {
      const pO = pb?.members?.find((E1) => E1.id === pT);
      if (pO) return pO.name;
      const E0 = J.find((E1) => E1.id === pT);
      return E0?.name || (pb?.kind === 'direct' ? pb.title : pT.slice(0, 8) + '…');
    }
    function p5(pb) {
      const pT = L(z),
        pO = imMsgsElement.scrollHeight - imMsgsElement.scrollTop - imMsgsElement.clientHeight < 120,
        E0 = [];
      if (S)
        E0.push(
          h(
            'div',
            {
              class: 'im-sys',
            },
            h('span', {
              class: 'spinner sm',
            })
          )
        );
      let E1 = '',
        E2 = null;
      for (const E3 of n) {
        const E4 = dayLabel(E3.ts);
        E4 !== E1 &&
          (E0.push(
            h(
              'div',
              {
                class: 'im-day',
              },
              h('span', E4)
            )
          ),
          (E1 = E4),
          (E2 = null));
        if (E3.kind === 'sys') {
          E0.push(
            h(
              'div',
              {
                class: 'im-sys',
              },
              h('span', E3.text)
            )
          );
          E2 = null;
          continue;
        }
        if (E3.kind === 'call') {
          E0.push(p2(E3, pT));
          E2 = null;
          continue;
        }
        const E5 = E2 && E2.from === E3.from && E3.ts - E2.ts < 5 * 60000;
        E0.push(p7(E3, pT, E5));
        E2 = E3;
      }
      if (!n.length)
        E0.push(
          h(
            'div',
            {
              class: 'im-empty',
            },
            icon('message-circle-more', 26),
            h(
              'div',
              {
                class: 'small muted',
              },
              'Здесь пока пусто.'
            )
          )
        );
      clear(imMsgsElement, E0);
      (pb || pO) && ((Y = true), G());
    }
    function p6(pb) {
      const pT = {
          queued: ['clock', 'В очереди — отправится при связи с сервером'],
          sent: ['check', 'Отправлено'],
          delivered: ['check-check', 'Доставлено'],
          read: ['check-check', 'Прочитано'],
          failed: ['circle-alert', 'Не отправлено'],
        },
        [pO, E0] = pT[pb.status] || pT.sent;
      return h(
        'span',
        {
          class: ['im-st', pb.status],
          title: E0,
        },
        icon(pO, 13)
      );
    }
    function p7(pb, pT, pO) {
      const E0 = pb.from === '',
        E1 = pb.reply ? n.find((E4) => E4.id === pb.reply) : null,
        E2 =
          !pb.text &&
          pb.atts?.length === 1 &&
          pb.atts[0].name?.startsWith('sticker-') &&
          pb.atts[0].state === 'ok',
        E3 = h(
          'div',
          {
            class: ['im-bubble', E2 && 'sticker', onlyEmoji(pb.text) && !pb.atts?.length && 'bigemoji'],
          },
          !E0 && pT?.kind === 'group' && !pO
            ? h(
                'div',
                {
                  class: 'im-from',
                  style: {
                    color: colorOf(pb.from),
                  },
                  onClick: (E4) => pF(E4, pT, pb.from),
                  onContextmenu: (E4) => pF(E4, pT, pb.from),
                },
                p4(pT, pb.from),
                pT.room && pT.members?.find((E4) => E4.id === pb.from)?.admin
                  ? h(
                      'span',
                      {
                        class: 'im-admin-tag',
                      },
                      'админ'
                    )
                  : null
              )
            : null,
          pb.reply
            ? h(
                'div',
                {
                  class: 'im-quote',
                  onClick: () => pE(pb.reply),
                },
                h('b', E1 ? (E1.from === '' ? 'Вы' : p4(pT, E1.from)) : 'Сообщение'),
                h(
                  'div',
                  {
                    class: 'ellipsis',
                  },
                  E1 ? E1.text || (E1.atts?.length ? '📎 вложение' : '') : 'удалено или не загружено'
                )
              )
            : null,
          pb.atts?.map((E4, E5) => p8(pb, E4, E5)),
          pb.text ? richText(pb.text) : null,
          pS(pb, pT),
          h(
            'div',
            {
              class: 'im-meta',
            },
            pb.expires
              ? h(
                  'span',
                  {
                    title: 'Исчезнет ' + new Date(pb.expires).toLocaleString('ru-RU'),
                  },
                  icon('timer', 11)
                )
              : null,
            pb.edited ? h('span', 'изменено') : null,
            h('span', time(pb.ts)),
            E0 ? p6(pb) : null
          )
        );
      return h(
        'div',
        {
          class: ['im-msg', E0 ? 'mine' : 'theirs', pO && 'grouped'],
          dataset: {
            id: pb.id,
          },
          onContextmenu: (E4) => po(E4, pb),
        },
        !E0 && pT?.kind === 'group'
          ? pO
            ? h('div', {
                class: 'im-ava-gap',
              })
            : h(
                'div',
                {
                  class: 'im-ava-btn',
                  title: 'Написать лично',
                  onClick: (E4) => pF(E4, pT, pb.from),
                  onContextmenu: (E4) => pF(E4, pT, pb.from),
                },
                avatar(p4(pT, pb.from), pT.members?.find((E4) => E4.id === pb.from)?.avatar, 30, pb.from)
              )
          : null,
        E3,
        pz(pT) && pb.kind === 'msg'
          ? h(
              'button',
              {
                class: 'im-react-add',
                type: 'button',
                title: 'Реакция',
                onClick: (E4) => {
                  E4.stopPropagation();
                  reactionBar(E4.currentTarget, (E5) => pn(pb, E5, true));
                },
              },
              icon('face-slightly-smiling-plus', 15)
            )
          : null
      );
    }
    function p8(pb, pT, pO) {
      const E0 = api.url('/messenger/file/' + pb.chat + '/' + pb.id + '/' + pO);
      if (pT.state !== 'ok')
        return h(
          'div',
          {
            class: 'im-file',
          },
          icon(pT.state === 'error' ? 'file-x' : 'file-down', 22),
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
              pT.voice ? 'Голосовое сообщение' : pT.name
            ),
            h(
              'div',
              {
                class: 'tiny muted',
              },
              bytes(pT.size),
              pT.state === 'loading'
                ? ' · загрузка…'
                : pT.state === 'error'
                  ? ' · не удалось скачать'
                  : ''
            )
          ),
          pT.state === 'loading'
            ? h('span', {
                class: 'spinner sm',
              })
            : iconBtn(pT.state === 'error' ? 'refresh-cw' : 'download', 'Скачать и расшифровать', () =>
                guard(() => api.post('/messenger/file/' + pb.chat + '/' + pb.id + '/' + pO + '/fetch'))
              )
        );
      if (pT.voice || pT.mime.startsWith('audio/'))
        return h(
          'div',
          {
            class: 'im-audio',
          },
          pT.voice ? icon('mic', 15) : icon('music', 15),
          h('audio', {
            controls: true,
            preload: 'metadata',
            src: E0,
          })
        );
      if (pT.mime.startsWith('image/') && !pT.mime.includes('svg'))
        return h('img', {
          class: ['im-img', pT.name?.startsWith('sticker-') && 'im-sticker'],
          src: E0,
          loading: 'lazy',
          onClick: () => pp(E0, pT.name),
        });
      if (pT.mime.startsWith('video/'))
        return h('video', {
          class: 'im-img',
          controls: true,
          preload: 'metadata',
          src: E0,
        });
      return h(
        'div',
        {
          class: 'im-file',
        },
        icon('file', 22),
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
            pT.name
          ),
          h(
            'div',
            {
              class: 'tiny muted',
            },
            bytes(pT.size)
          )
        ),
        iconBtn('download', 'Сохранить в «Загрузки»', () => p9(pb, pO))
      );
    }
    async function p9(pb, pT, pO) {
      let E0 = null;
      if (pO) {
        const E2 = await window.omni.invoke('dialog:open', {
          properties: ['openDirectory'],
          title: 'Куда сохранить',
        });
        if (!E2?.[0]) return;
        E0 = E2[0];
      }
      const E1 = await guard(() =>
        api.post('/messenger/file/' + pb.chat + '/' + pb.id + '/' + pT + '/save', {
          dir: E0,
        })
      );
      if (E1)
        toast('Файл сохранён', E1.path, 'success', () => window.omni.invoke('shell:show', E1.path));
    }
    function pp(pb) {
      const pT = [];
      for (const E0 of n)
        (E0.atts || []).forEach((E1, E2) => {
          if (
            E1.state !== 'ok' ||
            !E1.mime?.startsWith('image/') ||
            E1.mime.includes('svg') ||
            E1.name?.startsWith('sticker-')
          )
            return;
          pT.push({
            url: api.url('/messenger/file/' + E0.chat + '/' + E0.id + '/' + E2),
            name: E1.name,
            onSave: () => p9(E0, E2, true),
          });
        });
      const pO = pT.findIndex((E1) => E1.url === pb);
      if (pO < 0)
        pT.unshift({
          url: pb,
          name: '',
        });
      openImageViewer(pT, Math.max(0, pO));
    }
    function pE(pb) {
      const element2 = imMsgsElement.querySelector('[data-id="' + pb + '"]');
      if (!element2) return;
      element2.scrollIntoView({
        block: 'center',
        behavior: 'smooth',
      });
      element2.classList.add('flash');
      setTimeout(() => element2.classList.remove('flash'), 1200);
    }
    function po(pb, pT) {
      const pO = pT.from === '',
        E0 = L(z),
        E1 = (E0?.pins || []).includes(pT.id),
        E2 = [
          pz(E0) && pT.kind === 'msg'
            ? {
                label: 'Реакция…',
                icon: 'face-slightly-smiling-plus',
                onClick: () =>
                  reactionBar(null, (E3) => pn(pT, E3, true), {
                    x: pb.clientX,
                    y: pb.clientY,
                  }),
              }
            : null,
          w(E0)
            ? {
                label: 'Ответить',
                icon: 'reply',
                onClick: () => {
                  j = pT;
                  g = null;
                  ps();
                  imInputElement.focus();
                },
              }
            : null,
          pP(E0)
            ? {
                label: E1 ? 'Открепить' : 'Закрепить',
                icon: E1 ? 'pin-off' : 'pin',
                onClick: () =>
                  guard(() =>
                    api.post('/messenger/chats/' + z + '/pin-message', {
                      id: pT.id,
                      on: !E1,
                    })
                  ),
              }
            : null,
          pT.text
            ? {
                label: 'Копировать текст',
                icon: 'copy',
                onClick: () => copy(pT.text),
              }
            : null,
          pO && pT.text && E0?.state !== 'left' && !E0?.room
            ? {
                label: 'Изменить',
                icon: 'pencil',
                onClick: () => pW(pT),
              }
            : null,
          ...(pT.atts || []).map((E3, E4) =>
            E3.state === 'ok'
              ? {
                  label: 'Сохранить «' + (E3.voice ? 'голосовое' : E3.name) + '» как…',
                  icon: 'download',
                  onClick: () => p9(pT, E4, true),
                }
              : null
          ),
          ...(pT.atts || []).map((E3, E4) =>
            E3.state === 'ok' &&
            E3.mime.startsWith('image/') &&
            !E3.mime.includes('svg') &&
            E3.size <= 2 * 1024 * 1024
              ? {
                  label: 'Сохранить в стикеры',
                  icon: 'sticker',
                  onClick: () =>
                    guard(async () =>
                      saveSticker(
                        E3.name,
                        E3.mime,
                        await (
                          await fetch(api.url('/messenger/file/' + pT.chat + '/' + pT.id + '/' + E4))
                        ).blob()
                      )
                    ),
                }
              : null
          ),
          pO && pT.status === 'failed'
            ? {
                label: 'Отправить ещё раз',
                icon: 'refresh-cw',
                onClick: () => pl(pT),
              }
            : null,
          {
            label: 'Удалить у меня',
            icon: 'trash',
            onClick: () => pD([pT.id], false),
          },
          (pO || (E0?.room && E0.isAdmin)) && E0?.state !== 'left'
            ? {
                label: 'Удалить у всех',
                icon: 'trash-2',
                danger: true,
                onClick: () => pD([pT.id], true),
              }
            : null,
        ].filter(Boolean);
      ctxMenu(pb, E2);
    }
    async function pl(pb) {
      if (pb.atts?.length) return toast('Файл нужно прикрепить заново', '', 'warn');
      await pD([pb.id], false);
      imInputElement.value = pb.text;
      pH();
    }
    async function pD(pb, pT) {
      if (
        pT &&
        !(await confirmDialog('Сообщение удалится и у собеседника. Продолжить?', {
          danger: true,
          ok: 'Удалить у всех',
        }))
      )
        return;
      await guard(() =>
        api.post('/messenger/chats/' + z + '/delete', {
          ids: pb,
          everyone: pT,
        })
      );
    }
    function pW(pb) {
      g = pb;
      j = null;
      imInputElement.value = pb.text;
      ps();
      imInputElement.focus();
      imInputElement.dispatchEvent(new Event('input'));
    }
    function pJ(pb = L(z)) {
      return !!pb && !pb.room && pb.state !== 'left' && pb.state !== 'blocked';
    }
    function pz(pb = L(z)) {
      return !!pb && (pb.room ? true : pJ(pb));
    }
    function pP(pb = L(z)) {
      return !!pb && (pb.room ? !!pb.canPin : pJ(pb));
    }
    function pn(pb, pT, pO) {
      return guard(() =>
        api.post('/messenger/chats/' + z + '/react', {
          id: pb.id,
          emoji: pT,
          on: pO,
        })
      );
    }
    function pS(pb, pT) {
      const reactions = pb.reactions;
      if (!reactions || !Object.keys(reactions).length) return null;
      return h(
        'div',
        {
          class: 'im-reacts',
        },
        Object.entries(reactions).map(([E0, E1]) => {
          const E2 = E1.includes('');
          return h(
            'button',
            {
              class: ['im-react', E2 && 'mine'],
              type: 'button',
              title: E1.map((E3) => (E3 === '' ? 'Вы' : p4(pT, E3))).join(', '),
              onClick: (E3) => {
                E3.stopPropagation();
                if (pz(pT)) pn(pb, E0, !E2);
              },
            },
            h('span', E0),
            E1.length > 1 ? h('b', E1.length) : null
          );
        })
      );
    }
    let pj = -1;
    function pg() {
      const pb = L(z),
        pT = pb?.pins || [];
      if (!pb || !pT.length) {
        imPinbarElement.hidden = true;
        clear(imPinbarElement);
        return;
      }
      if (pj < 0 || pj >= pT.length) pj = pT.length - 1;
      const pO = pT[pj],
        E0 = n.find((E1) => E1.id === pO);
      imPinbarElement.hidden = false;
      clear(
        imPinbarElement,
        icon('pin', 15),
        h(
          'div',
          {
            class: 'grow im-pin-text',
            title: 'Перейти к сообщению',
            onClick: () => {
              pm(pO);
              pT.length > 1 && ((pj = (pj - 1 + pT.length) % pT.length), pg());
            },
          },
          h(
            'div',
            {
              class: 'tiny accent',
            },
            pT.length > 1
              ? 'Закреплённое сообщение ' + (pj + 1) + ' из ' + pT.length
              : 'Закреплённое сообщение'
          ),
          h(
            'div',
            {
              class: 'small ellipsis',
            },
            E0
              ? E0.text ||
                  (E0.atts?.length ? '📎 ' + (E0.atts[0].voice ? 'голосовое' : E0.atts[0].name) : '')
              : 'нажмите, чтобы перейти'
          )
        ),
        pP(pb)
          ? iconBtn(
              'x',
              'Открепить',
              () =>
                guard(() =>
                  api.post('/messenger/chats/' + z + '/pin-message', {
                    id: pO,
                    on: false,
                  })
                ),
              'sm ghost'
            )
          : null
      );
    }
    async function pm(pb) {
      for (let pT = 0; pT < 60 && !n.some((pO) => pO.id === pb) && S; pT++) {
        if (e.busy) {
          await new Promise((pO) => setTimeout(pO, 80));
          continue;
        }
        await e();
      }
      if (!n.some((pO) => pO.id === pb))
        return toast('Сообщение не найдено', 'Возможно, оно удалено', 'warning');
      pE(pb);
    }
    function px(pb = imFindElement.hidden) {
      if (!pb || !z) {
        imFindElement.hidden = true;
        clear(imFindElement);
        return;
      }
      const imFindResElement = h('div', {
          class: 'im-find-res',
        }),
        pO = (E2, E3) => {
          const E4 = E2.toLowerCase().indexOf(E3.toLowerCase());
          if (E4 < 0) return E2.slice(0, 160);
          const E5 = Math.max(0, E4 - 40);
          return [
            E5 > 0 ? '…' : '',
            E2.slice(E5, E4),
            h('mark', E2.slice(E4, E4 + E3.length)),
            E2.slice(E4 + E3.length, E4 + E3.length + 120),
          ];
        },
        E0 = debounce(async (E2) => {
          E2 = E2.trim();
          if (!E2) return clear(imFindResElement);
          const E3 = await api
              .get('/messenger/chats/' + z + '/search?q=' + encodeURIComponent(E2))
              .catch(() => ({
                results: [],
              })),
            E4 = L(z);
          clear(
            imFindResElement,
            E3.results.length
              ? [
                  h(
                    'div',
                    {
                      class: 'tiny muted im-find-count',
                    },
                    'Найдено: ' + E3.results.length
                  ),
                  ...E3.results.map((E5) =>
                    h(
                      'div',
                      {
                        class: 'im-find-item',
                        onClick: () => pm(E5.id),
                      },
                      h(
                        'div',
                        {
                          class: 'row tiny muted',
                        },
                        h('b', E5.from === '' ? 'Вы' : p4(E4, E5.from)),
                        h('span', {
                          class: 'grow',
                        }),
                        dayLabel(E5.ts) + ', ' + time(E5.ts)
                      ),
                      h(
                        'div',
                        {
                          class: 'small',
                        },
                        pO(E5.text || E5.file || '', E2)
                      )
                    )
                  ),
                ]
              : h(
                  'div',
                  {
                    class: 'small muted',
                    style: {
                      padding: '6px 10px',
                    },
                  },
                  'Ничего не найдено'
                )
          );
        }, 220),
        E1 = input({
          placeholder: 'Поиск по переписке',
          cls: 'sm',
          onInput: (E2) => E0(E2),
        });
      E1.addEventListener('keydown', (E2) => {
        E2.key === 'Escape' && (E2.stopPropagation(), px(false));
      });
      imFindElement.hidden = false;
      clear(
        imFindElement,
        h(
          'div',
          {
            class: 'row',
          },
          icon('search', 15),
          h(
            'div',
            {
              class: 'grow',
            },
            E1
          ),
          iconBtn('x', 'Закрыть поиск', () => px(false), 'sm ghost')
        ),
        imFindResElement
      );
      E1.focus();
    }
    imMainElement.addEventListener('keydown', (pb) => {
      (pb.ctrlKey || pb.metaKey) && pb.code === 'KeyF' && z && (pb.preventDefault(), px(true));
    });
    function pX(pb) {
      if (!pb) return null;
      if (pb.online)
        return h(
          'span',
          {
            class: 'im-online',
          },
          'в сети'
        );
      if (pb.recently || !pb.seen) return 'был(а) недавно';
      const pT = Math.round((Date.now() - pb.seen) / 60000);
      if (pT < 1) return 'был(а) только что';
      if (pT < 60) return 'был(а) ' + pT + ' мин назад';
      return 'был(а) ' + dayLabel(pb.seen).toLowerCase() + ' в ' + time(pb.seen);
    }
    function pF(pb, pT, pO) {
      pb.preventDefault();
      pb.stopPropagation();
      if (!pO || pO === D.me?.id) return;
      const E0 = J.find((E1) => E1.id === pO);
      ctxMenu(
        pb,
        [
          {
            label: 'Написать лично',
            icon: 'message-circle',
            onClick: () => pU(pO, pT),
          },
          !E0 || E0.state !== 'contact'
            ? {
                label: 'Добавить в контакты',
                icon: 'user-plus',
                onClick: () =>
                  guard(async () => {
                    await api.post('/messenger/contacts', {
                      code: pO,
                    });
                    toast('Добавлено в контакты', p4(pT, pO), 'success');
                    C();
                  }),
              }
            : null,
          {
            label: 'Скопировать ID',
            icon: 'hash',
            onClick: () => copy(pO),
          },
        ].filter(Boolean)
      );
    }
    async function pU(pb, pT) {
      if (pT?.room && !J.some((E0) => E0.id === pb)) {
        if (
          !(await guard(() =>
            api.post('/messenger/contacts', {
              code: pb,
            })
          ))
        )
          return;
      }
      const pO = await guard(() => api.post('/messenger/direct/' + pb));
      if (!pO) return;
      await ph();
      k(pO.chat);
    }
    function pf(pb) {
      const pT = imInputElement.selectionStart ?? imInputElement.value.length,
        pO = imInputElement.selectionEnd ?? pT;
      imInputElement.value = imInputElement.value.slice(0, pT) + pb + imInputElement.value.slice(pO);
      imInputElement.selectionStart = imInputElement.selectionEnd = pT + pb.length;
      imInputElement.focus();
      imInputElement.dispatchEvent(new Event('input'));
    }
    async function pi(pb) {
      if (!z || !w()) return;
      await pQ([
        {
          name: 'sticker-' + pb.name,
          mime: pb.mime,
          data: pb.data,
          size: pb.size,
        },
      ]);
    }
    function ps() {
      const pb = L(z),
        pT = g
          ? h(
              'div',
              {
                class: 'im-barbox',
              },
              icon('pencil', 14),
              h(
                'div',
                {
                  class: 'grow ellipsis',
                },
                h('b', 'Редактирование: '),
                g.text
              ),
              iconBtn('x', 'Отмена', () => {
                g = null;
                imInputElement.value = '';
                ps();
              })
            )
          : j
            ? h(
                'div',
                {
                  class: 'im-barbox',
                },
                icon('reply', 14),
                h(
                  'div',
                  {
                    class: 'grow ellipsis',
                  },
                  h('b', (j.from === '' ? 'Вы' : p4(pb, j.from)) + ': '),
                  j.text || 'вложение'
                ),
                iconBtn('x', 'Отмена', () => {
                  j = null;
                  ps();
                })
              )
            : null,
        pO =
          pM.length && !g
            ? h(
                'div',
                {
                  class: 'im-tray',
                },
                pM.map((E0) =>
                  h(
                    'div',
                    {
                      class: 'im-tray-item',
                      title: E0.name,
                    },
                    E0.preview
                      ? h('img', {
                          src: E0.preview,
                          alt: '',
                        })
                      : h(
                          'div',
                          {
                            class: 'im-tray-file',
                          },
                          icon(
                            E0.mime?.startsWith('audio/')
                              ? 'music'
                              : E0.mime?.startsWith('video/')
                                ? 'film'
                                : 'file',
                            20
                          ),
                          h(
                            'span',
                            {
                              class: 'ellipsis',
                            },
                            E0.name
                          )
                        ),
                    h(
                      'button',
                      {
                        class: 'im-tray-x',
                        title: 'Убрать',
                        onClick: () => {
                          pM = pM.filter((E1) => E1 !== E0);
                          ps();
                        },
                      },
                      icon('x', 12)
                    )
                  )
                )
              )
            : null;
      clear(imBarElement, pT, pO);
    }
    let pM = [];
    const pI = /\.(png|jpe?g|gif|webp|bmp|avif)$/i,
      pu = (pb) =>
        'file:///' +
        String(pb)
          .replace(/\\/g, '/')
          .split('/')
          .map(encodeURIComponent)
          .join('/')
          .replace(/^([A-Za-z])%3A/, '$1:');
    function pq(pb) {
      if (!z) return;
      for (const pT of pb) {
        const pO = pT.split(/[\\/]/).pop();
        pM.push({
          path: pT,
          name: pO,
          mime: pI.test(pO) ? 'image/*' : '',
          preview: pI.test(pO) ? pu(pT) : null,
        });
      }
      ps();
      imInputElement.focus();
    }
    function py(pb) {
      if (!z) return;
      for (const pT of pb) {
        if (pT.size > MAX_FILE) {
          toast('Файл больше 5 МБ', pT.name, 'error');
          continue;
        }
        pM.push({
          inline: {
            name: pT.name,
            mime: pT.mime,
            data: pT.data,
          },
          name: pT.name,
          mime: pT.mime,
          preview: pT.mime.startsWith('image/') ? 'data:' + pT.mime + ';base64,' + pT.data : null,
        });
      }
      ps();
      imInputElement.focus();
    }
    async function pH() {
      const pb = imInputElement.value.trim();
      if (!z || (!pb && !pM.length)) return;
      if (g) {
        if (!pb) return;
        const E3 = g;
        g = null;
        imInputElement.value = '';
        ps();
        await guard(() =>
          api.post('/messenger/chats/' + z + '/edit', {
            id: E3.id,
            text: pb,
          })
        );
        return;
      }
      const pT = j,
        pO = pM;
      imInputElement.value = '';
      imInputElement.style.height = 'auto';
      j = null;
      pM = [];
      ps();
      const E0 = pO.filter((E4) => E4.path).map((E4) => E4.path),
        E1 = pO.filter((E4) => E4.inline).map((E4) => E4.inline);
      if (pO.length) c.disabled = true;
      const E2 = await guard(() =>
        api.post('/messenger/chats/' + z + '/send', {
          text: pb,
          reply: pT?.id,
          files: E0.length ? E0 : undefined,
          inline: E1.length ? E1 : undefined,
        })
      );
      c.disabled = false;
      if (!E2) {
        imInputElement.value = pb;
        j = pT;
        pM = pO;
        ps();
        return;
      }
      pG(E2);
    }
    async function pc(pb) {
      if (!z) return;
      toast('Отправляю…', pb.length > 1 ? pb.length + ' файла(ов)' : pb[0].split(/[\\/]/).pop(), 'info');
      const pT = imInputElement.value.trim(),
        pO = await guard(() =>
          api.post('/messenger/chats/' + z + '/send', {
            text: pT,
            files: pb,
            reply: j?.id,
          })
        );
      pO && ((imInputElement.value = ''), (j = null), ps(), pG(pO));
    }
    async function pQ(pb) {
      if (!z) return;
      const pT = await guard(() =>
        api.post('/messenger/chats/' + z + '/send', {
          text: '',
          inline: pb,
          reply: j?.id,
        })
      );
      pT && ((j = null), ps());
      if (pT) pG(pT);
    }
    async function pr() {
      if (!z) return;
      const pb = await pickFiles({
        multi: true,
        title: 'Файлы для отправки (до 5 МБ каждый)',
      });
      if (pb?.length) pq(pb);
    }
    const pK = (() => {
      let pb = 0;
      return () => {
        if (Date.now() - pb < 4000) return;
        pb = Date.now();
        api.post('/messenger/chats/' + z + '/typing').catch(() => {});
      };
    })();
    let pZ = null;
    async function pY() {
      if (pZ) {
        pZ.stop();
        return;
      }
      if (!z) return;
      let pb;
      try {
        pb = await openMic({
          echoCancellation: true,
          noiseSuppression: true,
        });
      } catch (E9) {
        return toast('Нет доступа к микрофону', E9.message, 'error');
      }
      const pT = pb.getAudioTracks()[0]?.label || '',
        pO = await rawMeter(pb),
        E0 = [],
        E1 = Date.now(),
        E2 = new MediaRecorder(pb, {
          mimeType: 'audio/webm;codecs=opus',
          audioBitsPerSecond: 32000,
        });
      pZ = E2;
      let E3 = false;
      element.classList.add('rec');
      element.title = 'Остановить и отправить';
      clear(element, icon('square'));
      const E4 = h(
          'span',
          {
            class: 'im-rec-lvl',
          },
          h('i')
        ),
        E5 = h('span', '0:00'),
        E6 = h(
          'span',
          {
            class: 'im-rec',
          },
          '● ',
          E5,
          E4,
          h(
            'span',
            {
              class: 'muted',
            },
            ' — нажмите ещё раз, чтобы отправить'
          )
        );
      imBarElement.prepend(E6);
      let E7 = 0;
      const E8 = setInterval(() => {
        const Ep = Date.now() - E1,
          EE = Math.floor(Ep / 1000);
        E5.textContent = Math.floor(EE / 60) + ':' + String(EE % 60).padStart(2, '0');
        E7 = Math.max(E7 * 0.85, pO.level());
        E4.firstChild.style.width =
          Math.max(0, Math.min(100, ((20 * Math.log10(Math.max(E7, 0.00001)) + 60) / 60) * 100)) + '%';
        Ep > 1800 && !pO.heard && !E3 && ((E3 = true), E2.stop());
        if (EE >= 600 && E2.state === 'recording') E2.stop();
      }, 100);
      E2.ondataavailable = (Ep) => Ep.data.size && E0.push(Ep.data);
      E2.onstop = async () => {
        clearInterval(E8);
        E6.remove();
        pO.close();
        pb.getTracks().forEach((Eo) => Eo.stop());
        pZ = null;
        element.classList.remove('rec');
        element.title = 'Голосовое сообщение (правый клик — выбрать микрофон)';
        clear(element, icon('mic'));
        const Ep = new Blob(E0, {
          type: 'audio/webm',
        });
        if (E3 || Ep.size < 600) {
          if (
            await pickMic({
              reason: silentMicText(pT),
            })
          )
            toast('Микрофон выбран', 'Нажмите на микрофон ещё раз, чтобы записать голосовое', 'success');
          return;
        }
        const EE = (Date.now() - E1) / 1000;
        if (EE < 0.7) return;
        if (Ep.size > 5 * 1024 * 1024)
          return toast(
            'Голосовое слишком большое',
            bytes(Ep.size) + ' — в мессенджере можно отправить до 5 МБ',
            'error'
          );
        await pQ([
          {
            name: 'voice-' + new Date().toISOString().slice(0, 19).replace(/[:T]/g, '-') + '.webm',
            mime: 'audio/webm',
            data: b64(await Ep.arrayBuffer()),
            voice: true,
            duration: Math.round(EE),
          },
        ]);
      };
      E2.start(500);
    }
    function pG(pb) {
      if (pb.chat !== z) return;
      const pT = n.findIndex((pO) => pO.id === pb.id);
      if (pT >= 0) n[pT] = pb;
      else (n.push(pb), n.sort((left, E0) => left.ts - E0.ts));
      p5(pb.from === '');
    }
    function pt() {
      const pb = D.me;
      let avatar2 = pb.avatar;
      const imAvaEditElement = h('div', {
          class: 'im-ava-edit',
        }),
        E0 = () =>
          clear(
            imAvaEditElement,
            avatar(pb.name, avatar2, 84, pb.id),
            h(
              'div',
              {
                class: 'col',
                style: {
                  gap: '6px',
                },
              },
              btn('Выбрать фото', {
                cls: 'sm',
                icon: 'image',
                onClick: async () => {
                  const E3 = await pickAvatar();
                  E3 && ((avatar2 = E3), E0());
                },
              }),
              avatar2
                ? btn('Убрать', {
                    cls: 'sm ghost',
                    icon: 'x',
                    onClick: () => {
                      avatar2 = null;
                      E0();
                    },
                  })
                : null
            )
          );
      E0();
      const E1 = input({
          value: pb.name,
        }),
        E2 = h(
          'textarea',
          {
            class: 'input',
            rows: 3,
            maxLength: 300,
            placeholder: 'Пару слов о себе — видят только ваши контакты',
          },
          pb.bio || ''
        );
      modal({
        title: 'Мой профиль',
        icon: 'user-round',
        body: h(
          'div',
          {
            class: 'col',
            style: {
              gap: '12px',
            },
          },
          imAvaEditElement,
          field('Имя', E1),
          field('О себе', E2),
          field(
            'Мой ID',
            h(
              'div',
              {
                class: 'row',
              },
              h(
                'code',
                {
                  class: 'im-code im-num grow',
                },
                pb.num ? String(pb.num) : 'появится после подключения к серверу'
              ),
              pb.num
                ? btn('Копировать', {
                    icon: 'copy',
                    cls: 'sm',
                    onClick: () => copy(String(pb.num), 'ID скопирован — отправьте его другу'),
                  })
                : null
            ),
            'Отправьте ID другу — он добавит вас по нему.'
          )
        ),
        actions: [
          {
            label: 'Отмена',
          },
          {
            label: 'Сохранить',
            primary: true,
            onClick: async () => {
              await api.put('/messenger/profile', {
                name: E1.value,
                bio: E2.value,
                avatar: avatar2,
              });
              await t();
            },
          },
        ],
      });
    }
    function pA() {
      const pb = input({
          placeholder: 'Например 482913',
          cls: 'mono',
          inputmode: 'numeric',
        }),
        pT = input({
          placeholder: 'Необязательно — как подписать у себя',
        });
      modal({
        title: 'Добавить контакт',
        icon: 'user-plus',
        body: h(
          'div',
          {
            class: 'col',
            style: {
              gap: '10px',
            },
          },
          field(
            'ID собеседника',
            pb,
            'Попросите собеседника прислать свой ID (он в «Мой профиль»).' +
              (D.me.num ? ' Ваш ID: ' + D.me.num : '')
          ),
          field('Подпись', pT)
        ),
        actions: [
          {
            label: 'Отмена',
          },
          {
            label: 'Добавить',
            primary: true,
            onClick: async () => {
              const pO = await api.post('/messenger/contacts', {
                code: pb.value,
                alias: pT.value,
              });
              toast('Запрос отправлен', 'Собеседник увидит ваше имя и сможет ответить', 'success');
              await ph();
              k(pO.chat);
            },
          },
        ],
      });
    }
    async function ph() {
      [W, J] = await Promise.all([api.get('/messenger/chats'), api.get('/messenger/contacts')]);
      R();
    }
    function pv(pb, pT = []) {
      const pO = J.filter((E0) => E0.state === 'contact' && !pT.includes(E0.id));
      if (!pO.length)
        return h(
          'div',
          {
            class: 'small muted',
          },
          'Нет подходящих контактов. Сначала добавьте людей по их коду.'
        );
      return h(
        'div',
        {
          class: 'im-pick',
        },
        pO.map((E0) => {
          const E1 = h('input', {
            type: 'checkbox',
            checked: pb.has(E0.id),
            onChange: (E2) => (E2.target.checked ? pb.add(E0.id) : pb.delete(E0.id)),
          });
          return h(
            'label',
            {
              class: 'im-pick-item',
            },
            E1,
            avatar(E0.name, E0.avatar, 28, E0.id),
            h(
              'span',
              {
                class: 'ellipsis',
              },
              E0.name
            )
          );
        })
      );
    }
    function pV() {
      const pb = input({
          placeholder: 'Название группы',
        }),
        pT = new Set();
      modal({
        title: 'Новая группа',
        icon: 'users',
        body: h(
          'div',
          {
            class: 'col',
            style: {
              gap: '10px',
            },
          },
          field('Название', pb),
          field('Участники', pv(pT)),
          h(
            'div',
            {
              class: 'hint',
            },
            'Каждое сообщение шифруется отдельно для каждого участника. Участники увидят имена друг друга.'
          )
        ),
        actions: [
          {
            label: 'Отмена',
          },
          {
            label: 'Создать',
            primary: true,
            onClick: async () => {
              const pO = await api.post('/messenger/groups', {
                name: pb.value,
                members: [...pT],
              });
              await ph();
              k(pO.chat);
            },
          },
        ],
      });
    }
    function pa(pb) {
      let pT = pb.ttl || 0;
      modal({
        title: 'Исчезающие сообщения',
        icon: 'timer',
        body: h(
          'div',
          {
            class: 'col',
            style: {
              gap: '10px',
            },
          },
          h(
            'div',
            {
              class: 'small muted',
            },
            'Новые сообщения в этом чате удалятся у всех участников через выбранное время после отправки — вместе с файлами.'
          ),
          select(
            TTLS.map(([pO, E0]) => [String(pO), E0]),
            String(pT),
            (pO) => (pT = +pO)
          )
        ),
        actions: [
          {
            label: 'Отмена',
          },
          {
            label: 'Применить',
            primary: true,
            onClick: () =>
              api.post('/messenger/chats/' + pb.id + '/ttl', {
                seconds: pT,
              }),
          },
        ],
      });
    }
    async function pd(pb) {
      if (pb.room) return pC(pb);
      if (pb.kind === 'group') return pL(pb);
      const pT = J.find((E3) => E3.id === pb.peer) || {
          id: pb.peer,
          name: pb.title,
          alias: '',
          state: pb.state,
        },
        imSafetyElement = h(
          'div',
          {
            class: 'im-safety',
          },
          h('span', {
            class: 'spinner sm',
          })
        );
      api
        .get('/messenger/contacts/' + pb.peer + '/safety')
        .then((E3) => clear(imSafetyElement, ...E3.number.split(' ').map((E4) => h('span', E4))))
        .catch((E3) =>
          clear(
            imSafetyElement,
            h(
              'span',
              {
                class: 'small muted',
              },
              E3.message
            )
          )
        );
      const E0 = input({
        value: pT.alias || '',
        placeholder: pT.profileName || 'Своя подпись',
      });
      let E1 = !!pb.verified;
      const E2 = modal({
        title: pb.title,
        icon: 'user-round',
        wide: false,
        body: h(
          'div',
          {
            class: 'col',
            style: {
              gap: '12px',
            },
          },
          h(
            'div',
            {
              class: 'row',
            },
            avatar(pb.title, pb.avatar, 64, pb.peer),
            h(
              'div',
              {
                class: 'grow',
              },
              h('b', pT.profileName || pb.title),
              pb.bio
                ? h(
                    'div',
                    {
                      class: 'small muted',
                      style: {
                        whiteSpace: 'pre-wrap',
                      },
                    },
                    pb.bio
                  )
                : null,
              h(
                'div',
                {
                  class: 'tiny muted',
                  style: {
                    marginTop: '4px',
                  },
                },
                pT.num || pb.num ? 'ID ' + (pT.num || pb.num) : ''
              )
            )
          ),
          field('Подпись у меня', E0),
          field(
            'Код безопасности',
            h(
              'div',
              imSafetyElement,
              h(
                'div',
                {
                  class: 'row',
                  style: {
                    marginTop: '8px',
                  },
                },
                toggle(E1, (E3) => (E1 = E3)),
                h('span', 'Сверили вживую — совпадает')
              )
            ),
            'Сравните эти 60 цифр с собеседником при встрече или по видеосвязи. Совпали — между вами точно никто не встроился, даже сервер.'
          ),
          h(
            'div',
            {
              class: 'row wrap',
              style: {
                gap: '6px',
              },
            },
            pT.state === 'blocked'
              ? btn('Разблокировать', {
                  cls: 'sm',
                  icon: 'shield-check',
                  onClick: async () => {
                    await api.put('/messenger/contacts/' + pb.peer, {
                      action: 'unblock',
                    });
                    E2.close();
                  },
                })
              : btn('Заблокировать', {
                  cls: 'sm',
                  icon: 'ban',
                  onClick: async () => {
                    (await confirmDialog(
                      'Заблокировать ' + pb.title + '? Сообщения от него перестанут приходить.',
                      {
                        danger: true,
                      }
                    )) &&
                      (await api.put('/messenger/contacts/' + pb.peer, {
                        action: 'block',
                      }),
                      E2.close());
                  },
                }),
            btn('Очистить историю', {
              cls: 'sm',
              icon: 'eraser',
              onClick: async () => {
                E2.close();
                pw(pb);
              },
            }),
            btn('Удалить контакт', {
              cls: 'sm danger',
              icon: 'trash-2',
              onClick: async () => {
                if (
                  !(await confirmDialog(
                    'Удалить ' + pb.title + ' вместе с перепиской и ключами сессии?',
                    {
                      danger: true,
                    }
                  ))
                )
                  return;
                await guard(() => api.del('/messenger/contacts/' + pb.peer));
                E2.close();
                z = null;
                await ph();
                B();
              },
            })
          )
        ),
        actions: [
          {
            label: 'Закрыть',
          },
          {
            label: 'Сохранить',
            primary: true,
            onClick: () =>
              api.put('/messenger/contacts/' + pb.peer, {
                alias: E0.value,
                verified: E1,
              }),
          },
        ],
      });
    }
    function pC(pb) {
      const pT = (pb.members || []).filter((pO) => !pO.name.endsWith('(вы)'));
      modal({
        title: pb.title,
        icon: pb.kind === 'channel' ? 'megaphone' : 'messages-square',
        body: h(
          'div',
          {
            class: 'col',
            style: {
              gap: '12px',
            },
          },
          h(
            'div',
            {
              class: 'small',
            },
            pb.bio
          ),
          h(
            'div',
            {
              class: 'small muted',
            },
            'Официальный чат OmniDesk, закреплён у всех. Его видят все пользователи — личное лучше писать в личных чатах.'
          ),
          pT.length
            ? field(
                'Писали недавно (' + pT.length + ')',
                h(
                  'div',
                  {
                    class: 'im-pick',
                  },
                  pT.map((pO) =>
                    h(
                      'div',
                      {
                        class: 'im-pick-item',
                      },
                      avatar(pO.name, pO.avatar, 28, pO.id),
                      h(
                        'span',
                        {
                          class: 'ellipsis grow',
                        },
                        pO.name
                      ),
                      pO.num
                        ? h(
                            'span',
                            {
                              class: 'tiny muted',
                            },
                            'ID ' + pO.num
                          )
                        : null,
                      pO.admin
                        ? h(
                            'span',
                            {
                              class: 'badge',
                            },
                            'админ'
                          )
                        : null
                    )
                  )
                )
              )
            : null
        ),
        actions: [
          {
            label: 'Закрыть',
            primary: true,
          },
        ],
      });
    }
    function pL(pb) {
      const pT = input({
          value: pb.title,
          disabled: !pb.isAdmin,
        }),
        pO = new Set(),
        E0 = pb.members.map((E2) => E2.id),
        E1 = modal({
          title: pb.title,
          icon: 'users',
          body: h(
            'div',
            {
              class: 'col',
              style: {
                gap: '12px',
              },
            },
            field('Название', pT),
            field(
              'Участники (' + pb.members.length + ')',
              h(
                'div',
                {
                  class: 'im-pick',
                },
                pb.members.map((E2) =>
                  h(
                    'div',
                    {
                      class: 'im-pick-item',
                    },
                    avatar(E2.name, E2.avatar, 28, E2.id),
                    h(
                      'span',
                      {
                        class: 'ellipsis grow',
                      },
                      E2.name
                    ),
                    E2.admin
                      ? h(
                          'span',
                          {
                            class: 'badge',
                          },
                          'админ'
                        )
                      : null,
                    pb.isAdmin && !E2.name.endsWith('(вы)')
                      ? iconBtn('user-minus', 'Исключить', async () => {
                          if (
                            !(await confirmDialog('Исключить ' + E2.name + ' из группы?', {
                              danger: true,
                            }))
                          )
                            return;
                          await guard(() =>
                            api.put('/messenger/groups/' + pb.id.slice(2), {
                              remove: [E2.id],
                            })
                          );
                          E1.close();
                        })
                      : null
                  )
                )
              )
            ),
            pb.isAdmin && pb.state !== 'left' ? field('Добавить участников', pv(pO, E0)) : null,
            pb.state === 'left'
              ? h(
                  'div',
                  {
                    class: 'banner',
                  },
                  icon('info'),
                  'Вы больше не участник этой группы — история осталась только у вас.'
                )
              : null
          ),
          actions: [
            {
              label: pb.state === 'left' ? 'Удалить чат' : 'Выйти из группы',
              danger: true,
              onClick: async () => {
                if (
                  !(await confirmDialog(
                    pb.state === 'left'
                      ? 'Удалить историю группы?'
                      : 'Выйти из группы? История удалится с этого компьютера.',
                    {
                      danger: true,
                    }
                  ))
                )
                  return false;
                await pR(pb, true);
              },
            },
            {
              label: 'Закрыть',
            },
            pb.isAdmin && pb.state !== 'left'
              ? {
                  label: 'Сохранить',
                  primary: true,
                  onClick: () =>
                    api.put('/messenger/groups/' + pb.id.slice(2), {
                      name: pT.value,
                      add: [...pO],
                    }),
                }
              : null,
          ].filter(Boolean),
        });
    }
    async function pw(pb) {
      if (
        !(await confirmDialog(
          'Удалить всю историю этого чата с компьютера? У собеседника она останется.',
          {
            danger: true,
          }
        ))
      )
        return;
      await guard(() => api.post('/messenger/chats/' + pb.id + '/clear'));
      pb.id === z && ((n = []), p5(true));
    }
    async function pR(pb, pT) {
      if (
        !pT &&
        !(await confirmDialog(
          pb.kind === 'group'
            ? 'Выйти из группы «' + pb.title + '» и удалить историю?'
            : 'Удалить чат с ' + pb.title + '? Контакт останется.',
          {
            danger: true,
          }
        ))
      )
        return;
      await guard(() => api.del('/messenger/chats/' + pb.id));
      pb.id === z && ((z = null), (n = []));
      await ph();
      B();
    }
    function pN() {
      const pb = D.config;
      let pT = pb.notify || 'full',
        pO = pb.inApp !== false,
        E0 = pb.showOnline !== false;
      const E1 = input({
          value: pb.server === pb.defaultServer ? '' : pb.server,
          placeholder: pb.defaultServer + ' (по умолчанию)',
        }),
        E2 = modal({
          title: 'Мессенджер: настройки',
          icon: 'settings',
          wide: true,
          body: h(
            'div',
            {
              class: 'col',
              style: {
                gap: '14px',
              },
            },
            field(
              'Уведомления о сообщениях',
              select(
                [
                  ['full', 'Ник, аватарка и текст сообщения'],
                  ['name', 'Ник и аватарка, без текста'],
                  ['none', 'Только «Новое сообщение»'],
                  ['off', 'Не показывать'],
                ],
                pT,
                (E3) => (pT = E3)
              ),
              'Окно OmniDesk открыто — уведомление всплывает прямо в приложении. Свёрнуто или вы в другой программе — приходит уведомление Windows.'
            ),
            h(
              'label',
              {
                class: 'row',
                style: {
                  gap: '8px',
                },
              },
              toggle(pO, (E3) => (pO = E3)),
              h('span', 'Всплывающие уведомления внутри приложения')
            ),
            h(
              'label',
              {
                class: 'row',
                style: {
                  gap: '8px',
                },
              },
              toggle(E0, (E3) => (E0 = E3)),
              h(
                'div',
                h('div', 'Показывать, что я в сети'),
                h(
                  'div',
                  {
                    class: 'tiny muted',
                  },
                  'Выключено — контакты увидят «был(а) недавно», а вы не увидите точного времени у них, как в Telegram.'
                )
              )
            ),
            D.mode !== 'password'
              ? h(
                  'div',
                  {
                    class: 'banner',
                  },
                  icon('key-round'),
                  h(
                    'div',
                    {
                      class: 'grow',
                    },
                    'Пароль на мессенджер: без него переписку откроет любой, кто вошёл в вашу учётную запись Windows.'
                  ),
                  btn('Поставить пароль', {
                    cls: 'sm primary',
                    icon: 'lock',
                    onClick: () => {
                      E2.close();
                      pk(false);
                    },
                  })
                )
              : null,
            h(
              'details',
              {
                class: 'im-adv',
              },
              h(
                'summary',
                {
                  class: 'small muted',
                },
                'Дополнительно'
              ),
              h(
                'div',
                {
                  class: 'col',
                  style: {
                    gap: '10px',
                    marginTop: '10px',
                  },
                },
                field('Свой сервер-ретранслятор', E1, 'Оставьте пустым — сервер OmniDesk.'),
                h(
                  'div',
                  {
                    class: 'row wrap',
                    style: {
                      gap: '6px',
                    },
                  },
                  D.mode === 'password'
                    ? btn('Убрать пароль', {
                        cls: 'sm',
                        icon: 'lock-open',
                        onClick: () => pk(true),
                      })
                    : null,
                  h('div', {
                    class: 'grow',
                  }),
                  btn('Удалить аккаунт', {
                    cls: 'sm danger',
                    icon: 'trash-2',
                    onClick: async () => {
                      E2.close();
                      pB();
                    },
                  })
                )
              )
            )
          ),
          actions: [
            {
              label: 'Закрыть',
            },
            {
              label: 'Сохранить',
              primary: true,
              onClick: async () => {
                await api.put('/messenger/config', {
                  notify: pT,
                  inApp: pO,
                  showOnline: E0,
                  server: E1.value.trim(),
                });
                await t();
              },
            },
          ],
        });
    }
    function pk(pb) {
      if (pb)
        return confirmDialog(
          'Без пароля переписку откроет любой, кто вошёл в вашу учётку Windows. Убрать пароль?',
          {
            danger: true,
            ok: 'Убрать',
          }
        ).then(async (E0) => {
          E0 &&
            (await guard(
              () =>
                api.post('/messenger/password', {
                  password: null,
                }),
              'Пароль убран'
            ),
            t());
        });
      const pT = input({
          type: 'password',
          placeholder: 'Минимум 8 символов',
        }),
        pO = input({
          type: 'password',
          placeholder: 'Ещё раз',
        });
      modal({
        title: 'Пароль мессенджера',
        icon: 'key-round',
        body: h(
          'div',
          {
            class: 'col',
            style: {
              gap: '10px',
            },
          },
          field('Новый пароль', pT),
          field('Повтор', pO),
          h(
            'div',
            {
              class: 'hint warn-text',
            },
            icon('triangle-alert', 13),
            ' Восстановить забытый пароль невозможно — переписка будет потеряна.'
          )
        ),
        actions: [
          {
            label: 'Отмена',
          },
          {
            label: 'Сохранить',
            primary: true,
            onClick: async () => {
              if (pT.value !== pO.value) return (toast('Пароли не совпадают', '', 'error'), false);
              await api.post('/messenger/password', {
                password: pT.value,
              });
              toast(
                'Пароль установлен',
                'Теперь мессенджер можно заблокировать кнопкой с замком',
                'success'
              );
              await t();
            },
          },
        ],
      });
    }
    async function pB() {
      const pb = await promptDialog(
        'Удалить аккаунт навсегда? Будут стёрты ключи, контакты и вся переписка на этом ПК, а на сервере — ваш аккаунт и непрочитанные сообщения. Для подтверждения введите УДАЛИТЬ',
        '',
        'УДАЛИТЬ'
      );
      if (pb?.trim().toUpperCase() !== 'УДАЛИТЬ') return;
      await guard(
        () =>
          api.post('/messenger/wipe', {
            confirm: 'DELETE',
          }),
        'Аккаунт удалён'
      );
      z = null;
      t();
    }
    api.on('msg.state', (pb) => {
      const locked = D?.locked,
        exists = D?.exists;
      D = pb;
      if (pb.exists !== exists || pb.locked !== locked) t();
      else {
        if (root.contains(Z)) a();
      }
    });
    api.on('msg.chats', () => C());
    api.on('msg.call', (pb) => {
      const pT = !!P;
      P = pb.ev === 'ended' ? null : pb.call || null;
      if (pT !== !!P || P) T();
    });
    api
      .get('/messenger/call')
      .then((pb) => {
        P = pb?.call || null;
        if (P) T();
      })
      .catch(() => {});
    api.on('msg.message', (pb) => {
      pb.chat === z && (pG(pb.message), b());
      C();
    });
    api.on('msg.update', (pb) => {
      if (pb.chat === z) pG(pb.message);
    });
    api.on('msg.deleted', (pb) => {
      if (pb.chat !== z) return;
      n = n.filter((pT) => !pb.ids.includes(pT.id));
      p5(false);
    });
    api.on('msg.presence', (pb) => {
      let pT = false;
      for (const pO of W) pO.peer === pb.peer && ((pO.presence = pb), (pT = true));
      if (!pT) return;
      R();
      if (L(z)?.peer === pb.peer) T();
    });
    setInterval(() => {
      if (m && L(z)?.presence && !L(z).presence.online) T();
    }, 60000);
    api.on('msg.typing', (pb) => {
      X.set(pb.chat, {
        name: pb.name,
        until: Date.now() + 5000,
      });
      R();
      if (pb.chat === z) T();
      setTimeout(() => {
        R();
        if (pb.chat === z) T();
      }, 5200);
    });
    api.on('$connected', () => t().catch(() => {}));
    window.addEventListener('focus', () => b());
    setInterval(() => {
      window.__omniImChat = m && document.hasFocus() && !document.hidden ? z : null;
    }, 500);
    this._show = (pb) => {
      m = true;
      if (pb?.chat && D && !D.locked) k(pb.chat);
      else b();
    };
    this._hide = () => {
      m = false;
    };
    async function pe() {
      try {
        await t();
      } catch (pb) {
        clear(
          root,
          h(
            'div',
            {
              class: 'im-welcome',
            },
            h(
              'div',
              {
                class: 'card im-card narrow',
              },
              h(
                'div',
                {
                  class: 'im-logo',
                },
                icon('triangle-alert', 28)
              ),
              h('h2', 'Мессенджер не открылся'),
              h(
                'p',
                {
                  class: 'muted',
                },
                pb?.message || String(pb)
              ),
              h(
                'div',
                {
                  class: 'row',
                  style: {
                    marginTop: '12px',
                  },
                },
                h('div', {
                  class: 'grow',
                }),
                btn('Повторить', {
                  icon: 'refresh-cw',
                  cls: 'primary',
                  onClick: pe,
                })
              )
            )
          )
        );
      }
    }
    await pe();
  },
  show(params) {
    this._show?.(params);
  },
  hide() {
    this._hide?.();
  },
};
