import { api } from '../api.js';
import { h, clear, icon, btn, pageHead, seg, copy, toggle, guard } from '../ui.js';
export default {
  async mount(root) {
    const l = JSON.parse(localStorage.getItem('pw-opts') || 'null') || {
        mode: 'memorable',
        words: 5,
        separator: '-',
        capitalize: true,
        digits: 3,
        symbol: true,
        length: 20,
        upper: true,
        lower: true,
        numbers: true,
        symbols: true,
        noAmbiguous: true,
        count: 8,
      },
      D = h('div', {
        class: 'col',
      }),
      W = h('div'),
      J = h('div', {
        class: 'col',
      }),
      z = () => localStorage.setItem('pw-opts', JSON.stringify(l));
    async function P() {
      z();
      const g = await guard(() => api.post('/passwords', l));
      if (!g) return;
      const m =
        {
          слабый: 1,
          средний: 2,
          хороший: 3,
          сильный: 4,
          'очень сильный': 5,
        }[g.strength] || 1;
      clear(
        W,
        h(
          'div',
          {
            class: 'row between',
          },
          h('b', 'Надёжность: ' + g.strength),
          h(
            'span',
            {
              class: 'small muted',
            },
            g.entropy + ' бит энтропии · перебор: ' + g.crackTime
          )
        ),
        h(
          'div',
          {
            class: 'pw-meter mt-s',
          },
          [1, 2, 3, 4, 5].map((x) =>
            h('i', {
              class: x <= m ? 'on l' + m : '',
            })
          )
        )
      );
      clear(
        D,
        g.passwords.map((x) =>
          h(
            'div',
            {
              class: 'pw-item',
              onClick: () => copy(x, 'Пароль скопирован'),
            },
            h(
              'span',
              {
                class: 'mono grow selectable',
              },
              x
            ),
            icon('copy', 16)
          )
        )
      );
    }
    const n = (g, m, x, X) =>
        h(
          'div',
          {
            class: 'field',
          },
          h(
            'label',
            h('span', g),
            ' ',
            h(
              'b',
              {
                dataset: {
                  v: m,
                },
              },
              l[m]
            )
          ),
          h('input', {
            type: 'range',
            min: x,
            max: X,
            value: l[m],
            onInput: (F) => {
              l[m] = +F.target.value;
              J.querySelector('[data-v="' + m + '"]').textContent = l[m];
              P();
            },
          })
        ),
      S = (g, m) =>
        h(
          'label',
          {
            class: 'row',
          },
          toggle(l[m], (x) => {
            l[m] = x;
            P();
          }),
          g
        );
    function j() {
      if (l.mode === 'memorable')
        clear(
          J,
          h(
            'div',
            {
              class: 'dim small',
            },
            'Фраза вида Прилагательное-Существительное-Глагол-…-число-символ. Легко запомнить и набрать, но сложно подобрать.'
          ),
          n('Слов', 'words', 2, 8),
          n('Цифр в конце', 'digits', 0, 6),
          h(
            'div',
            {
              class: 'field',
            },
            h('label', 'Разделитель'),
            seg(
              [
                ['-', '-'],
                ['.', '.'],
                ['_', '_'],
                [' ', 'пробел'],
                ['', 'нет'],
              ],
              l.separator,
              (g) => {
                l.separator = g;
                P();
              }
            )
          ),
          S('С заглавной буквы', 'capitalize'),
          S('Спецсимвол в конце', 'symbol')
        );
      else {
        if (l.mode === 'passphrase')
          clear(
            J,
            h(
              'div',
              {
                class: 'dim small',
              },
              'Случайные слова (как diceware). 6+ слов — очень надёжно.'
            ),
            n('Слов', 'words', 3, 12),
            h(
              'div',
              {
                class: 'field',
              },
              h('label', 'Разделитель'),
              seg(
                [
                  ['-', '-'],
                  [' ', 'пробел'],
                  ['.', '.'],
                  ['', 'нет'],
                ],
                l.separator,
                (g) => {
                  l.separator = g;
                  P();
                }
              )
            ),
            S('С заглавной буквы', 'capitalize')
          );
        else
          l.mode === 'random'
            ? clear(
                J,
                n('Длина', 'length', 6, 64),
                S('Заглавные A-Z', 'upper'),
                S('Строчные a-z', 'lower'),
                S('Цифры 0-9', 'numbers'),
                S('Символы !@#$', 'symbols'),
                S('Без похожих (I, l, 1, O, 0)', 'noAmbiguous')
              )
            : clear(J, n('Цифр', 'length', 4, 12));
      }
    }
    clear(
      root,
      pageHead(
        'key-round',
        'Генератор паролей',
        'Пароли создаются криптографически стойким генератором (RandomNumberGenerator) и нигде не сохраняются',
        []
      ),
      h(
        'div',
        {
          class: 'pw-layout',
        },
        h(
          'div',
          {
            class: 'card col',
          },
          seg(
            [
              ['memorable', 'Запоминающийся'],
              ['passphrase', 'Фраза'],
              ['random', 'Сложный'],
              ['pin', 'PIN'],
            ],
            l.mode,
            (g) => {
              l.mode = g;
              if (g === 'pin') l.length = 6;
              else {
                if (g === 'random') l.length = Math.max(l.length, 16);
              }
              j();
              P();
            }
          ),
          J
        ),
        h(
          'div',
          {
            class: 'card col',
          },
          W,
          D,
          h(
            'div',
            {
              class: 'row',
            },
            btn('Сгенерировать ещё', {
              icon: 'refresh-cw',
              cls: 'primary',
              onClick: P,
            }),
            h(
              'span',
              {
                class: 'muted small',
              },
              'Клик по паролю — копировать'
            )
          )
        )
      )
    );
    j();
    P();
  },
};
