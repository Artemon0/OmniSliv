import { api } from '../api.js';
import { h, clear, icon, btn, input, toggle, guard } from '../ui.js';
const hostLabel = (o) => o.user + '@' + o.host + (o.port && o.port !== 22 ? ':' + o.port : '');
async function trust(o) {
  return guard(() =>
    api.post('/servers/hostkeys/trust', {
      host: o.host,
      port: o.port,
      type: o.type,
      fingerprint: o.fingerprint,
    })
  );
}
export function hostKeyBlock(o) {
  const l = o.status === 'changed';
  return h(
    'div',
    {
      class: 'col',
    },
    l
      ? h(
          'div',
          {
            class: 'banner srv-danger',
          },
          icon('shield-alert'),
          h(
            'div',
            h('b', 'Ключ сервера изменился!'),
            h(
              'div',
              {
                class: 'small',
              },
              'Так бывает после переустановки системы на сервере. Но это может быть и подмена сервера (атака «человек посередине»). Если вы не переустанавливали сервер — не подключайтесь и уточните у хостинга.'
            )
          )
        )
      : h(
          'div',
          {
            class: 'banner',
          },
          icon('shield-question'),
          h(
            'div',
            h('b', 'Первое подключение к ' + o.host + (o.port !== 22 ? ':' + o.port : '')),
            h(
              'div',
              {
                class: 'small',
              },
              'OmniSliv ещё не знает этот сервер. Сверьте отпечаток ключа с тем, что показывает хостинг или команда ssh-keygen -lf на сервере.'
            )
          )
        ),
    h(
      'div',
      {
        class: 'srv-fp',
      },
      h(
        'div',
        {
          class: 'tiny muted',
        },
        o.type
      ),
      h(
        'div',
        {
          class: 'mono small',
        },
        'SHA256:' + o.fingerprint
      ),
      l && o.oldFingerprint
        ? h(
            'div',
            {
              class: 'tiny muted mt-s',
            },
            'Было: ',
            h(
              'span',
              {
                class: 'mono',
              },
              o.oldFingerprint.startsWith('(') ? o.oldFingerprint : 'SHA256:' + o.oldFingerprint
            )
          )
        : null
    )
  );
}
function authBlock(o, l, D, W, J) {
  const z = l === 'passphrase';
  let P = true;
  const n = input({
      type: 'password',
      placeholder: z ? 'Фраза-пароль ключа' : 'Пароль',
      onEnter: () => S(),
    }),
    S = () => {
      if (n.value)
        W({
          [z ? 'passphrase' : 'password']: n.value,
          save: P,
        });
    };
  setTimeout(() => n.focus(), 50);
  return h(
    'div',
    {
      class: 'col',
    },
    h(
      'div',
      {
        class: 'row',
      },
      icon(z ? 'key-round' : 'lock'),
      h('b', hostLabel(o))
    ),
    D
      ? h(
          'div',
          {
            class: 'small dim',
          },
          D
        )
      : null,
    n,
    h(
      'label',
      {
        class: 'row small',
      },
      toggle(true, (j) => (P = j)),
      h('span', 'Сохранить (зашифровано на этом ПК)')
    ),
    h(
      'div',
      {
        class: 'row',
      },
      btn('Подключиться', {
        icon: 'log-in',
        cls: 'primary',
        onClick: S,
      }),
      J
        ? btn('Отмена', {
            onClick: J,
          })
        : null
    )
  );
}
export function overlay(element) {
  const srvOvBoxElement = h('div', {
      class: 'srv-ov-box',
    }),
    srvOvElement = h(
      'div',
      {
        class: 'srv-ov hidden',
      },
      srvOvBoxElement
    );
  element.appendChild(srvOvElement);
  const W = (...J) => {
    clear(srvOvBoxElement, J);
    srvOvElement.classList.remove('hidden');
  };
  return {
    hide: () => srvOvElement.classList.add('hidden'),
    busy: (J) =>
      W(
        h(
          'div',
          {
            class: 'row',
          },
          h('span', {
            class: 'spinner',
          }),
          h(
            'span',
            {
              class: 'dim',
            },
            J
          )
        )
      ),
    error: (J, z, P, n) =>
      W(
        h(
          'div',
          {
            class: 'row',
          },
          icon('plug-zap'),
          h('b', J)
        ),
        z
          ? h(
              'div',
              {
                class: 'small dim',
                style: {
                  whiteSpace: 'pre-line',
                },
              },
              z
            )
          : null,
        h(
          'div',
          {
            class: 'row',
          },
          P
            ? btn('Подключиться', {
                icon: 'refresh-cw',
                cls: 'primary',
                onClick: P,
              })
            : null,
          n
            ? btn('Не повторять', {
                onClick: n,
              })
            : null
        )
      ),
    hostkey: (J, z, P) =>
      W(
        hostKeyBlock(J),
        h(
          'div',
          {
            class: 'row',
          },
          btn(J.status === 'changed' ? 'Доверять новому ключу' : 'Доверять и подключиться', {
            icon: 'shield-check',
            cls: J.status === 'changed' ? 'danger solid' : 'primary',
            onClick: async () => {
              if (await trust(J)) z();
            },
          }),
          btn('Отмена', {
            onClick: P,
          })
        )
      ),
    auth: (J, z, P, n, S) => W(authBlock(J, z, P, n, S)),
  };
}
export { trust as trustHostKey, hostLabel };
