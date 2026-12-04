import { api } from '../api.js';
import {
  h,
  clear,
  icon,
  btn,
  iconBtn,
  pageHead,
  guard,
  copy,
  relTime,
  confirmDialog,
  toast,
} from '../ui.js';
export default {
  async mount(root) {
    let l = [],
      D = null,
      W = [],
      J = null;
    const z = h('div', {
        class: 'col',
      }),
      P = h('div', {
        class: 'list',
      }),
      mailReaderElement = h('div', {
        class: 'mail-reader',
      });
    clear(
      root,
      pageHead(
        'mail',
        'Временная почта',
        'Одноразовые адреса для регистрации на сомнительных сайтах. Письма и коды подтверждения приходят в уведомления, код сразу копируется в буфер.',
        [
          btn('Новый адрес', {
            icon: 'plus',
            cls: 'primary',
            onClick: S,
          }),
        ]
      ),
      h(
        'div',
        {
          class: 'mail',
        },
        h(
          'div',
          {
            class: 'card',
          },
          h('h3', 'Мои адреса'),
          z
        ),
        h(
          'div',
          {
            class: 'card',
            style: {
              padding: '10px',
            },
          },
          h(
            'div',
            {
              class: 'row between',
              style: {
                padding: '0 6px 8px',
              },
            },
            h(
              'h3',
              {
                style: {
                  margin: 0,
                },
              },
              'Входящие'
            ),
            iconBtn('refresh-cw', 'Обновить', () => x())
          ),
          P
        ),
        h(
          'div',
          {
            class: 'card',
          },
          mailReaderElement
        )
      )
    );
    async function S() {
      const U = await guard(() => api.post('/mail'));
      if (!U) return;
      await copy(U.address, 'Адрес создан и скопирован');
      await j();
      m(U.id);
    }
    async function j() {
      l = await api.get('/mail');
      if (!D && l[0]) D = l[0].id;
      g();
    }
    function g() {
      clear(
        z,
        l.length
          ? l.map((U) =>
              h(
                'div',
                {
                  class: ['mail-box', D === U.id && 'active'],
                  onClick: () => m(U.id),
                },
                h(
                  'div',
                  {
                    class: 'row',
                  },
                  icon('at-sign', 15),
                  h(
                    'b',
                    {
                      class: 'ellipsis grow mono small',
                    },
                    U.address
                  )
                ),
                h(
                  'div',
                  {
                    class: 'row',
                  },
                  btn('Копировать', {
                    cls: 'sm',
                    icon: 'copy',
                    onClick: (event) => {
                      event.stopPropagation();
                      copy(U.address);
                    },
                  }),
                  btn('', {
                    cls: 'sm ghost icon danger',
                    icon: 'trash-2',
                    title: 'Удалить ящик',
                    onClick: async (event) => {
                      event.stopPropagation();
                      if (
                        await confirmDialog('Удалить ящик ' + U.address + '?', {
                          danger: true,
                        })
                      ) {
                        await api.del('/mail/' + U.id);
                        if (D === U.id) D = null;
                        j();
                        X();
                      }
                    },
                  })
                )
              )
            )
          : h(
              'div',
              {
                class: 'empty small',
              },
              icon('inbox'),
              'Создайте временный адрес'
            )
      );
    }
    function m(U) {
      D = U;
      J = null;
      g();
      x();
    }
    async function x() {
      if (!D) {
        W = [];
        X();
        return;
      }
      clear(
        P,
        h(
          'div',
          {
            class: 'empty small',
          },
          h('span', {
            class: 'spinner',
          })
        )
      );
      W = await api.get('/mail/' + D + '/messages').catch((error) => {
        toast('Почта недоступна', error.message, 'error');
        return [];
      });
      X();
    }
    function X() {
      clear(
        P,
        W.length
          ? W.map((U) =>
              h(
                'div',
                {
                  class: ['item col mail-item', J === U.id && 'active'],
                  onClick: () => F(U.id),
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
                    U.subject || '(без темы)'
                  ),
                  U.code
                    ? h(
                        'span',
                        {
                          class: 'badge accent mono',
                          title: 'Скопировать код',
                          onClick: (event) => {
                            event.stopPropagation();
                            copy(U.code);
                          },
                        },
                        U.code
                      )
                    : null
                ),
                h(
                  'div',
                  {
                    class: 'small muted ellipsis',
                  },
                  U.fromName || U.from
                ),
                h(
                  'div',
                  {
                    class: 'tiny muted',
                  },
                  relTime(U.createdAt)
                )
              )
            )
          : h(
              'div',
              {
                class: 'empty small',
              },
              icon('mail-open'),
              D ? 'Писем пока нет — они появятся автоматически' : 'Выберите адрес'
            )
      );
      if (!J)
        clear(
          mailReaderElement,
          h(
            'div',
            {
              class: 'empty',
            },
            icon('mail'),
            'Выберите письмо'
          )
        );
    }
    async function F(U) {
      J = U;
      X();
      clear(
        mailReaderElement,
        h('span', {
          class: 'spinner',
        })
      );
      const f = await guard(() => api.get('/mail/' + D + '/messages/' + U));
      if (!f) return;
      const mailFrameElement = h('iframe', {
        class: 'mail-frame',
        sandbox: '',
        referrerpolicy: 'no-referrer',
      });
      mailFrameElement.srcdoc =
        f.html ||
        '<pre style="white-space:pre-wrap;font-family:sans-serif">' +
          (f.text || '').replace(/[<&]/g, (s) => (s === '<' ? '&lt;' : '&amp;')) +
          '</pre>';
      clear(
        mailReaderElement,
        h('h2', f.subject || '(без темы)'),
        h(
          'div',
          {
            class: 'row small muted mb',
          },
          'От: ' + f.from,
          ' · ',
          new Date(f.createdAt).toLocaleString('ru-RU')
        ),
        f.code
          ? h(
              'div',
              {
                class: 'banner mb',
              },
              icon('key-round'),
              h(
                'div',
                'Код подтверждения: ',
                h(
                  'b',
                  {
                    class: 'mono',
                  },
                  f.code
                )
              ),
              h('div', {
                class: 'grow',
              }),
              btn('Копировать', {
                cls: 'sm',
                onClick: () => copy(f.code),
              })
            )
          : null,
        mailFrameElement
      );
    }
    api.on('mail.new', (U) => {
      if (U?.mailbox === D) x();
    });
    api.on('mail.changed', j);
    await j();
    x();
  },
};
