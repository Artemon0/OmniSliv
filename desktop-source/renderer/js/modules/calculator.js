import { api } from '../api.js';
import { h, clear, icon, btn, pageHead, copy, seg, debounce, guard } from '../ui.js';
export default {
  async mount(root) {
    let l = localStorage.getItem('calc-deg') === '1',
      parsed = JSON.parse(localStorage.getItem('calc-history') || '[]'),
      W = null;
    const calcInputElement = h('input', {
        class: 'input calc-input',
        placeholder: '2^10 + 15%   ·   10 km in mi   ·   100 usd в rub',
        spellcheck: false,
      }),
      calcResultElement = h(
        'div',
        {
          class: 'calc-result',
        },
        '0'
      ),
      calcExtraElement = h('div', {
        class: 'calc-extra',
      }),
      calcHistoryElement = h('div', {
        class: 'list calc-history',
      }),
      S = h('div', {
        class: 'row wrap',
      }),
      j = async (M = false) => {
        const I = calcInputElement.value.trim();
        if (!I) {
          calcResultElement.textContent = '0';
          clear(calcExtraElement);
          return;
        }
        const u = await api
          .post('/calc', {
            expr: I,
            degrees: l,
          })
          .catch((error) => ({
            ok: false,
            error: error.message,
          }));
        W = u;
        calcResultElement.classList.toggle('err', !u.ok);
        calcResultElement.textContent = u.ok ? u.display : u.error;
        clear(
          calcExtraElement,
          u.ok && u.hex ? [g('HEX', u.hex), g('BIN', u.bin), g('OCT', u.oct)] : null,
          u.ok && u.kind === 'currency'
            ? h(
                'span',
                {
                  class: 'badge accent',
                },
                'курс обновляется раз в час'
              )
            : null
        );
        M &&
          u.ok &&
          ((parsed = [
            {
              expr: I,
              display: u.display,
              value: u.value,
            },
            ...parsed.filter((q) => q.expr !== I),
          ].slice(0, 100)),
          localStorage.setItem('calc-history', JSON.stringify(parsed)),
          f(),
          i());
      },
      g = (M, I) =>
        h(
          'span',
          {
            class: 'chip',
            title: 'Копировать',
            onClick: () => copy(I),
          },
          h('b', M),
          h(
            'span',
            {
              class: 'mono',
            },
            I
          )
        ),
      m = debounce(() => j(false), 160);
    calcInputElement.addEventListener('input', m);
    calcInputElement.addEventListener('keydown', (event) => {
      event.key === 'Enter' && (j(true), calcInputElement.select());
      event.key === 'Escape' && ((calcInputElement.value = ''), j());
    });
    const x = (M) => {
        const I = calcInputElement.selectionStart ?? calcInputElement.value.length,
          u = calcInputElement.selectionEnd ?? calcInputElement.value.length;
        calcInputElement.value =
          calcInputElement.value.slice(0, I) + M + calcInputElement.value.slice(u);
        const q = I + M.length - (M.endsWith('()') ? 1 : 0);
        calcInputElement.focus();
        calcInputElement.setSelectionRange(q, q);
        m();
      },
      X = (M, I, u = '') =>
        h(
          'button',
          {
            class: 'calc-key ' + u,
            onClick: I,
          },
          M
        ),
      F = (M, I = M, u = '') => X(M, () => x(I), u),
      calcKeysElement = h(
        'div',
        {
          class: 'calc-keys',
        },
        F('sin', 'sin()', 'fn'),
        F('cos', 'cos()', 'fn'),
        F('tan', 'tan()', 'fn'),
        F('ln', 'ln()', 'fn'),
        F('log', 'log()', 'fn'),
        F('√', 'sqrt()', 'fn'),
        F('x²', '^2', 'fn'),
        F('xʸ', '^', 'fn'),
        F('π', 'pi', 'fn'),
        F('e', 'e', 'fn'),
        F('(', '(', 'op'),
        F(')', ')', 'op'),
        F('%', '%', 'op'),
        F('n!', '!', 'op'),
        X(
          '⌫',
          () => {
            calcInputElement.value = calcInputElement.value.slice(0, -1);
            m();
          },
          'op'
        ),
        F('7'),
        F('8'),
        F('9'),
        F('÷', '/', 'op'),
        X(
          'C',
          () => {
            calcInputElement.value = '';
            j();
            calcInputElement.focus();
          },
          'danger'
        ),
        F('4'),
        F('5'),
        F('6'),
        F('×', '*', 'op'),
        F('ans', 'ans', 'op'),
        F('1'),
        F('2'),
        F('3'),
        F('−', '-', 'op'),
        X('=', () => j(true), 'eq tall'),
        F('0', '0', 'wide'),
        F('.', '.'),
        F('+', '+', 'op')
      ),
      f = () =>
        clear(
          calcHistoryElement,
          parsed.length
            ? parsed.map((M) =>
                h(
                  'div',
                  {
                    class: 'item col calc-h',
                    onClick: () => {
                      calcInputElement.value = M.expr;
                      j();
                      calcInputElement.focus();
                    },
                  },
                  h(
                    'div',
                    {
                      class: 'small muted ellipsis',
                    },
                    M.expr
                  ),
                  h(
                    'div',
                    {
                      class: 'row between',
                    },
                    h(
                      'b',
                      {
                        class: 'mono',
                      },
                      M.display
                    ),
                    h(
                      'button',
                      {
                        class: 'btn sm ghost icon',
                        title: 'Копировать',
                        onClick: (event) => {
                          event.stopPropagation();
                          copy(M.value ?? M.display);
                        },
                      },
                      icon('copy')
                    )
                  )
                )
              )
            : h(
                'div',
                {
                  class: 'muted small',
                  style: {
                    padding: '10px',
                  },
                },
                'История пуста. Нажмите Enter, чтобы сохранить результат.'
              )
        ),
      i = async () => {
        const M = await api.get('/calc/vars').catch(() => ({})),
          I = Object.entries(M);
        clear(
          S,
          I.length
            ? I.map(([u, q]) =>
                h(
                  'span',
                  {
                    class: 'chip',
                    onClick: () => x(u),
                  },
                  h('b', u),
                  '=',
                  String(+q.toFixed(10))
                )
              )
            : h(
                'span',
                {
                  class: 'muted small',
                },
                'Нет переменных. Пример: rate = 0.13'
              ),
          I.length
            ? btn('Сбросить', {
                cls: 'sm ghost',
                onClick: () =>
                  guard(async () => {
                    await api.del('/calc/vars');
                    i();
                  }),
              })
            : null
        );
      },
      s = [
        ['Проценты', '1500 + 20%', '15% от 3200', '2500 - 10%'],
        ['Единицы', '10 km in mi', '100 c to f', '5 GiB in MB', '90 km/h in m/s', '2 h in min'],
        ['Валюты', '100 usd в rub', '50 eur to usd', '0.01 btc in usd'],
        ['Программисту', '0xff | 0b1010', '1 << 10', '0o777 xor 7'],
        ['Функции', 'sqrt(2)', 'hypot(3, 4)', 'round(pi, 4)', 'max(3, 9, 4)', 'ncr(10, 3)', '170!'],
      ];
    clear(
      root,
      pageHead(
        'calculator',
        'Умный калькулятор',
        'Выражения, проценты, переменные, функции, системы счисления, конвертация единиц и валют',
        [
          seg(
            [
              ['rad', 'Радианы'],
              ['deg', 'Градусы'],
            ],
            l ? 'deg' : 'rad',
            (M) => {
              l = M === 'deg';
              localStorage.setItem('calc-deg', l ? '1' : '');
              j();
            }
          ),
        ]
      ),
      h(
        'div',
        {
          class: 'calc-layout',
        },
        h(
          'div',
          {
            class: 'col',
          },
          h(
            'div',
            {
              class: 'card calc-display',
            },
            calcInputElement,
            calcResultElement,
            calcExtraElement,
            h(
              'div',
              {
                class: 'row mt-s',
              },
              btn('Копировать результат', {
                cls: 'sm',
                icon: 'copy',
                onClick: () => W?.ok && copy(W.unit ? W.display : W.value),
              })
            )
          ),
          h(
            'div',
            {
              class: 'card',
            },
            calcKeysElement
          ),
          h(
            'div',
            {
              class: 'card',
            },
            h('h3', 'Переменные'),
            S
          )
        ),
        h(
          'div',
          {
            class: 'col',
          },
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
                  padding: '0 6px 6px',
                },
              },
              h(
                'h3',
                {
                  style: {
                    margin: 0,
                  },
                },
                'История'
              ),
              btn('Очистить', {
                cls: 'sm ghost',
                onClick: () => {
                  parsed = [];
                  localStorage.removeItem('calc-history');
                  f();
                },
              })
            ),
            calcHistoryElement
          ),
          h(
            'div',
            {
              class: 'card',
            },
            h('h3', 'Примеры'),
            s.map(([M, ...I]) =>
              h(
                'div',
                {
                  class: 'mt-s',
                },
                h(
                  'div',
                  {
                    class: 'small muted',
                  },
                  M
                ),
                h(
                  'div',
                  {
                    class: 'row wrap mt-s',
                  },
                  I.map((u) =>
                    h(
                      'span',
                      {
                        class: 'chip mono',
                        onClick: () => {
                          calcInputElement.value = u;
                          j();
                          calcInputElement.focus();
                        },
                      },
                      u
                    )
                  )
                )
              )
            )
          )
        )
      )
    );
    f();
    i();
    setTimeout(() => calcInputElement.focus(), 50);
    this.focus = () => calcInputElement.focus();
  },
  show() {
    setTimeout(() => this.focus?.(), 30);
  },
};
