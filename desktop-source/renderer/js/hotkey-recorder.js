import { api } from './api.js';
import {
  h,
  clear,
  icon,
  btn,
  toggle,
  keycaps,
  keyLabel,
  isModToken,
  hotkeyTokens,
  hotkeyText,
  tokenOfCode,
} from './ui.js';
const BARE_OK = /^(F\d+|Pause|ScrollLock|PrintScreen|Insert|Apps|Num.+|Media.+|Volume.+)$/,
  plain = (o) => o.replace(/^[LR](?=Ctrl|Alt|Shift|Win)/, '');
export async function recordHotkey({ title: title, current = '', used = {} }) {
  const l = await api
    .get('/hotkeys')
    .then((g) => g.active)
    .catch(() => false);
  let D = hotkeyTokens(current).some((g) => /^[LR](Ctrl|Alt|Shift|Win)$/.test(g)),
    W = new Set(),
    J = [],
    z = null,
    P = [],
    n = [],
    S = hotkeyTokens(current),
    j = false;
  return new Promise((g) => {
    const hkLiveElement = h('div', {
        class: 'hk-live',
      }),
      hkOrderElement = h('div', {
        class: 'hk-order small',
      }),
      hkCharsElement = h('div', {
        class: 'hk-chars row wrap',
      }),
      hkResultElement = h('div', {
        class: 'hk-result',
      }),
      hkWarnElement = h('div', {
        class: 'hk-warn small',
      }),
      i = btn('Сохранить', {
        cls: 'primary',
        icon: 'check',
        onClick: () => r(hotkeyText(S)),
      }),
      modalBackElement = h('div', {
        class: 'modal-back',
      }),
      M = toggle(D, (Z) => {
        D = Z;
        I();
        q();
      });
    function I() {
      if (!z) return;
      S = [...P.map((Z) => (D ? Z : plain(Z))), z];
    }
    function u() {
      const Z = S.at(-1);
      return !!Z && !isModToken(Z) && (S.length > 1 || BARE_OK.test(Z));
    }
    function q() {
      const Z = W.size ? [...J] : z ? [...J] : [];
      clear(
        hkLiveElement,
        Z.length
          ? Z.map((A, v) => [
              v
                ? h(
                    'span',
                    {
                      class: 'kc-plus',
                    },
                    '+'
                  )
                : null,
              h(
                'kbd',
                {
                  class: ['kc', 'big', W.has(A) && 'down'],
                },
                keyLabel(A)
              ),
            ])
          : h(
              'span',
              {
                class: 'muted',
              },
              l ? 'Нажмите сочетание клавиш…' : 'Нажмите сочетание клавиш (окно должно быть активным)…'
            )
      );
      clear(hkOrderElement, J.length > 1 ? ['Порядок нажатия: ', J.map(keyLabel).join(' → ')] : '');
      clear(
        hkCharsElement,
        n.length && z
          ? [
              h(
                'span',
                {
                  class: 'muted small',
                },
                'Символы на клавише ' + keyLabel(z) + ':'
              ),
              ...n.map((t) =>
                h(
                  'span',
                  {
                    class: 'hk-char',
                  },
                  h('b', t.ch),
                  h('small', t.lang)
                )
              ),
            ]
          : null
      );
      clear(
        hkResultElement,
        h(
          'span',
          {
            class: 'muted small',
          },
          'Будет назначено:'
        ),
        keycaps(S, {
          empty: 'ничего',
          big: true,
        })
      );
      const Y = hotkeyText(S),
        G = Object.entries(used).find(([t]) => t && hotkeyText(hotkeyTokens(t)) === Y)?.[1];
      hkWarnElement.textContent =
        !u() && S.length
          ? 'Нужен хотя бы один модификатор (Ctrl, Alt, Shift, Win) — иначе клавиша перестанет работать при наборе текста.'
          : G
            ? 'Это сочетание уже назначено на «' + G + '» — там оно будет снято.'
            : '';
      hkWarnElement.className = 'hk-warn small ' + (G && u() ? 'info' : '');
      i.disabled = !u();
    }
    function y({ token: token, down: down, chars: G = [], cancel: cancel }) {
      if (j) return;
      if (cancel) return r(null);
      if (!token) return;
      if (down) {
        !W.size && ((J = []), (z = null), (n = []), (P = []));
        W.add(token);
        if (!J.includes(token)) J.push(token);
        !isModToken(token) && ((z = token), (n = G), (P = [...W].filter(isModToken)), I());
      } else W.delete(token);
      q();
    }
    const H = (event) => {
        event.preventDefault();
        event.stopPropagation();
        if (event.type === 'keydown' && event.repeat) return;
        if (
          event.type === 'keydown' &&
          event.code === 'Escape' &&
          !event.ctrlKey &&
          !event.altKey &&
          !event.shiftKey &&
          !event.metaKey
        )
          return y({
            cancel: true,
          });
        const Y = tokenOfCode(event.code);
        y({
          token: Y,
          down: event.type === 'keydown',
          chars:
            event.key.length === 1
              ? [
                  {
                    lang: '',
                    ch: event.key.toUpperCase(),
                  },
                ]
              : [],
        });
      },
      c = api.on('hotkey.rec', y);
    if (l)
      api
        .post('/hotkeys/record', {
          on: true,
        })
        .catch(() => {});
    else (window.addEventListener('keydown', H, true), window.addEventListener('keyup', H, true));
    const Q = l
      ? setInterval(
          () =>
            api
              .post('/hotkeys/record', {
                on: true,
              })
              .catch(() => {}),
          10000
        )
      : null;
    function r(Z) {
      if (j) return;
      j = true;
      c();
      clearInterval(Q);
      if (l)
        api
          .post('/hotkeys/record', {
            on: false,
          })
          .catch(() => {});
      window.removeEventListener('keydown', H, true);
      window.removeEventListener('keyup', H, true);
      modalBackElement.remove();
      g(Z);
    }
    const hkModalElement = h(
      'div',
      {
        class: 'modal hk-modal',
      },
      h(
        'div',
        {
          class: 'm-head',
        },
        icon('keyboard'),
        title
      ),
      h(
        'div',
        {
          class: 'm-body col',
        },
        hkLiveElement,
        hkOrderElement,
        hkCharsElement,
        h(
          'label',
          {
            class: 'row small hk-side',
          },
          M,
          h('span', 'Различать левые и правые клавиши'),
          h(
            'span',
            {
              class: 'muted',
            },
            '(Left Ctrl ≠ Right Ctrl)'
          )
        ),
        hkResultElement,
        hkWarnElement,
        h(
          'div',
          {
            class: 'tiny muted',
          },
          'Esc — отмена. Пока окно открыто, нажатия никуда больше не уходят.'
        )
      ),
      h(
        'div',
        {
          class: 'm-foot',
        },
        btn('Очистить', {
          cls: 'ghost danger',
          icon: 'eraser',
          onClick: () => r(''),
        }),
        h('div', {
          class: 'grow',
        }),
        btn('Отмена', {
          onClick: () => r(null),
        }),
        i
      )
    );
    modalBackElement.appendChild(hkModalElement);
    modalBackElement.addEventListener('mousedown', (event) => {
      if (event.target === modalBackElement) r(null);
    });
    document.body.appendChild(modalBackElement);
    q();
  });
}
