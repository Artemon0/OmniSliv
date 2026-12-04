import { api } from '../api.js';
import { h, clear, icon, btn, tabs, pageHead, toast, guard, dateTime } from '../ui.js';
import { reportForm, diagList, CATEGORIES } from '../support.js';
const STATUS = {
  new: ['Получено', 'var(--accent)'],
  progress: ['В работе', 'var(--warning, #f59e0b)'],
  done: ['Решено', 'var(--success, #22c55e)'],
  rejected: ['Закрыто', 'var(--text-dim)'],
};
export default {
  async mount(root, { navigate: navigate, params: params }) {
    let W = params?.tab || 'check';
    const J = h('div', {
        class: 'col',
        style: {
          gap: '14px',
        },
      }),
      z = h('div');
    clear(
      root,
      h(
        'div',
        {
          class: 'page',
        },
        pageHead(
          'life-buoy',
          'Поддержка',
          'Проверка компьютера, сообщение о проблеме разработчику и ответы на ваши обращения'
        ),
        z,
        J
      )
    );
    const P = () =>
      clear(
        z,
        tabs(
          [
            ['check', 'Проверка ПК'],
            ['report', 'Сообщить о проблеме'],
            ['mine', 'Мои обращения'],
          ],
          W,
          (m) => {
            W = m;
            P();
            g();
          }
        )
      );
    let n = null;
    async function S() {
      clear(
        J,
        h(
          'div',
          {
            class: 'card row',
            style: {
              gap: '10px',
            },
          },
          h('span', {
            class: 'spinner',
          }),
          'Проверяю компьютер: железо, место, интернет, сервер, звук… (несколько секунд)'
        )
      );
      n = await api.get('/support/diag').catch((error) => ({
        error: error.message,
      }));
      g();
    }
    async function j(m) {
      clear(
        m,
        h(
          'div',
          {
            class: 'row small',
            style: {
              gap: '8px',
            },
          },
          h('span', {
            class: 'spinner',
          }),
          'Скажите что-нибудь — слушаю все микрофоны 2 секунды…'
        )
      );
      const x = await api.get('/livetr/mics').catch((error) => ({
        error: error.message,
      }));
      if (x.error)
        return clear(
          m,
          h(
            'div',
            {
              class: 'small',
              style: {
                color: 'var(--danger)',
              },
            },
            x.error
          )
        );
      const X = Math.max(...x.mics.map((F) => F.peak), 0.0001);
      clear(
        m,
        h(
          'div',
          {
            class: 'col',
            style: {
              gap: '4px',
            },
          },
          x.mics.map((F) =>
            h(
              'div',
              {
                class: 'row',
                style: {
                  gap: '8px',
                  alignItems: 'center',
                },
              },
              h(
                'span',
                {
                  class: 'small grow ellipsis',
                },
                F.name
              ),
              h(
                'div',
                {
                  class: 'progress',
                  style: {
                    width: '160px',
                    flex: 'none',
                  },
                },
                h('i', {
                  style: {
                    width: Math.round(Math.sqrt(F.peak / X) * 100) + '%',
                  },
                })
              ),
              h(
                'span',
                {
                  class: 'tiny muted',
                  style: {
                    width: '90px',
                    textAlign: 'right',
                  },
                },
                F.peak < 0.002 ? 'тишина' : F.peak === X ? 'громче всех' : 'есть звук'
              )
            )
          ),
          h(
            'div',
            {
              class: 'tiny muted',
            },
            'Микрофон, в который вы говорили, должен быть «громче всех». Если это не тот, что выбран в Windows по умолчанию, — выберите его в нужном модуле (войсченджер, живой перевод) или в параметрах звука Windows.'
          )
        )
      );
    }
    async function g() {
      if (W === 'check') {
        if (!n) return S();
        if (n.error)
          return clear(
            J,
            h(
              'div',
              {
                class: 'card',
                style: {
                  color: 'var(--danger)',
                },
              },
              n.error
            ),
            btn('Повторить', {
              icon: 'refresh-cw',
              onClick: S,
            })
          );
        const summary = n.summary,
          x = h('div');
        clear(
          J,
          h(
            'div',
            {
              class: 'card row wrap',
              style: {
                gap: '14px',
                alignItems: 'center',
              },
            },
            icon(summary.fail ? 'x-circle' : summary.warn ? 'alert-triangle' : 'check-circle-2', 28),
            h(
              'div',
              {
                class: 'grow',
              },
              h(
                'b',
                summary.fail
                  ? 'Есть проблемы: ' + summary.fail
                  : summary.warn
                    ? 'Всё работает, но есть замечания: ' + summary.warn
                    : 'Всё в порядке'
              ),
              h(
                'div',
                {
                  class: 'small muted',
                },
                'Проверено ' +
                  dateTime(n.at) +
                  ' · в порядке ' +
                  summary.ok +
                  ', замечаний ' +
                  summary.warn +
                  ', проблем ' +
                  summary.fail
              )
            ),
            btn('Проверить снова', {
              cls: 'sm',
              icon: 'refresh-cw',
              onClick: S,
            }),
            btn('Сообщить о проблеме', {
              cls: 'sm primary',
              icon: 'life-buoy',
              onClick: () => {
                W = 'report';
                P();
                g();
              },
            })
          ),
          diagList(n, navigate),
          h(
            'div',
            {
              class: 'card col',
              style: {
                gap: '8px',
              },
            },
            h(
              'h3',
              {
                style: {
                  margin: 0,
                },
              },
              'Микрофоны'
            ),
            h(
              'div',
              {
                class: 'small muted',
              },
              'Нет звука в войсченджере или живом переводе? Нажмите и скажите пару слов — увидите, какой микрофон вас слышит.'
            ),
            h(
              'div',
              btn('Проверить микрофоны', {
                cls: 'sm',
                icon: 'mic',
                onClick: () => j(x),
              })
            ),
            x
          )
        );
      } else {
        if (W === 'report') {
          const X = h('div');
          clear(
            J,
            h(
              'div',
              {
                class: 'card col',
                style: {
                  gap: '10px',
                  maxWidth: '760px',
                },
              },
              h(
                'div',
                {
                  class: 'small muted',
                },
                'Сообщение уйдёт разработчику OmniDesk. Ответ появится во вкладке «Мои обращения». Журналы и результат проверки ПК помогают найти причину — в них нет паролей, ключей и ваших файлов.'
              ),
              X
            )
          );
          reportForm(X, {
            onSent: () => {
              W = 'mine';
              P();
              g();
            },
          });
        } else {
          clear(
            J,
            h(
              'div',
              {
                class: 'card row',
                style: {
                  gap: '10px',
                },
              },
              h('span', {
                class: 'spinner',
              }),
              'Загружаю…'
            )
          );
          const F = await api.get('/support/reports').catch(() => []),
            U = Object.fromEntries(CATEGORIES);
          clear(
            J,
            F.length
              ? F.map((f) => {
                  const [i, M] = STATUS[f.status] || ['Отправлено', 'var(--text-dim)'];
                  return h(
                    'div',
                    {
                      class: 'card col',
                      style: {
                        gap: '6px',
                      },
                    },
                    h(
                      'div',
                      {
                        class: 'row wrap',
                        style: {
                          gap: '8px',
                        },
                      },
                      h('b', (U[f.category] || '') + ' ' + (f.title || '')),
                      h(
                        'span',
                        {
                          class: 'badge',
                          style: {
                            color: M,
                            borderColor: M,
                          },
                        },
                        i
                      ),
                      h('span', {
                        class: 'grow',
                      }),
                      h(
                        'span',
                        {
                          class: 'tiny muted',
                        },
                        '№ ' + f.id + ' · ' + dateTime(f.created)
                      )
                    ),
                    f.reply
                      ? h(
                          'div',
                          {
                            class: 'banner',
                            style: {
                              whiteSpace: 'pre-wrap',
                            },
                          },
                          icon('message-square-reply'),
                          h(
                            'div',
                            h('b', 'Ответ разработчика: '),
                            f.reply,
                            f.repliedAt
                              ? h(
                                  'div',
                                  {
                                    class: 'tiny muted',
                                  },
                                  dateTime(f.repliedAt)
                                )
                              : null
                          )
                        )
                      : h(
                          'div',
                          {
                            class: 'small muted',
                          },
                          'Ответа пока нет — он появится здесь.'
                        )
                  );
                })
              : h(
                  'div',
                  {
                    class: 'card muted',
                  },
                  'Вы ещё не отправляли обращений.'
                )
          );
        }
      }
    }
    P();
    g();
    this._go = (m) => {
      m?.tab && m.tab !== W && ((W = m.tab), P(), g());
    };
  },
  show(params) {
    this._go?.(params);
  },
};
