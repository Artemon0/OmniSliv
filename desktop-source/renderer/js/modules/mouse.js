import { api } from '../api.js';
import { h, clear, icon, btn, pageHead, toast, toastError, toggle, confirmDialog } from '../ui.js';
const PRESETS = [
    {
      name: 'Киберспорт / шутеры',
      speed: 5,
      precision: false,
      desc: 'Низкая скорость без акселерации — точность 1:1',
    },
    {
      name: 'Стандарт Windows',
      speed: 10,
      precision: true,
      desc: 'Как после установки Windows',
    },
    {
      name: 'Работа и сёрфинг',
      speed: 12,
      precision: true,
      desc: 'Быстрее между мониторами',
    },
    {
      name: 'Высокая скорость',
      speed: 16,
      precision: true,
      desc: 'Минимум движений рукой',
    },
  ],
  DEFAULTS = {
    speed: 10,
    precision: true,
    scrollLines: 3,
    swapButtons: false,
    doubleClickMs: 500,
  };
export default {
  async mount(root) {
    let l = await api.get('/mouse').catch(() => ({
      ...DEFAULTS,
    }));
    const D = [];
    async function W(U, f) {
      try {
        l = await api.post(U, f);
      } catch (error) {
        toastError(error);
      }
      x();
    }
    function J({ min: min, max: max, step: step, get: get, fmt: fmt, send: send }) {
      const msValElement = h('span', {
          class: 'mono ms-val',
        }),
        msRangeElement = h('input', {
          type: 'range',
          min: min,
          max: max,
          step: step,
          class: 'ms-range',
        });
      let y = null;
      const H = (K, Z) => {
        K = Math.max(min, Math.min(max, Number(K)));
        msRangeElement.value = String(K);
        msValElement.textContent = fmt(K);
        clearTimeout(y);
        y = setTimeout(() => send(K), Z ? 0 : 120);
      };
      msRangeElement.addEventListener('input', () => H(msRangeElement.value));
      const c = btn('', {
          icon: 'minus',
          cls: 'icon sm',
          title: 'Меньше',
          onClick: () => H(Number(msRangeElement.value) - step, true),
        }),
        Q = btn('', {
          icon: 'plus',
          cls: 'icon sm',
          title: 'Больше',
          onClick: () => H(Number(msRangeElement.value) + step, true),
        }),
        msSliderElement = h(
          'div',
          {
            class: 'ms-slider',
          },
          c,
          msRangeElement,
          Q,
          msValElement
        );
      msSliderElement.sync = () => {
        document.activeElement !== msRangeElement &&
          ((msRangeElement.value = String(get())), (msValElement.textContent = fmt(get())));
      };
      return msSliderElement;
    }
    const z = J({
        min: 1,
        max: 20,
        step: 1,
        get: () => l.speed,
        fmt: (U) => U + ' / 20',
        send: (U) =>
          W('/mouse/speed', {
            speed: U,
          }),
      }),
      P = J({
        min: 1,
        max: 20,
        step: 1,
        get: () => l.scrollLines,
        fmt: (U) => U + ' стр.',
        send: (U) =>
          W('/mouse/scroll', {
            lines: U,
          }),
      }),
      n = J({
        min: 150,
        max: 900,
        step: 25,
        get: () => l.doubleClickMs,
        fmt: (U) => U + ' мс',
        send: (U) =>
          W('/mouse/doubleclick', {
            ms: U,
          }),
      }),
      S = toggle(!!l.precision, (U) =>
        W('/mouse/precision', {
          enabled: U,
        })
      ),
      j = toggle(!!l.swapButtons, (U) =>
        W('/mouse/swap', {
          swap: U,
        })
      ),
      msPresetsElement = h('div', {
        class: 'ms-presets',
      });
    function m() {
      clear(
        msPresetsElement,
        PRESETS.map((U) => {
          const f = l.speed === U.speed && !!l.precision === U.precision;
          return h(
            'button',
            {
              type: 'button',
              class: ['ms-preset', f && 'active'],
              onClick: async () => {
                await W('/mouse/speed', {
                  speed: U.speed,
                });
                await W('/mouse/precision', {
                  enabled: U.precision,
                });
                toast(
                  'Пресет применён',
                  U.name + ': скорость ' + U.speed + ', акселерация ' + (U.precision ? 'вкл' : 'выкл'),
                  'success'
                );
              },
            },
            h(
              'div',
              {
                class: 'row',
                style: {
                  justifyContent: 'space-between',
                  gap: '8px',
                },
              },
              h('b', U.name),
              h(
                'span',
                {
                  class: 'badge',
                },
                '' + U.speed + (U.precision ? '' : ' · без акселерации')
              )
            ),
            h(
              'div',
              {
                class: 'tiny muted',
              },
              U.desc
            )
          );
        })
      );
    }
    function x() {
      z.sync();
      P.sync();
      n.sync();
      S.input.checked = !!l.precision;
      j.input.checked = !!l.swapButtons;
      m();
    }
    const msTestElement = h(
      'div',
      {
        class: 'ms-test',
      },
      icon('mouse-pointer-click', 22),
      h('b', 'Дважды щёлкните здесь для проверки'),
      h(
        'span',
        {
          class: 'tiny muted',
        },
        'Рамка загорится зелёным, если двойной щелчок распознан'
      )
    );
    msTestElement.addEventListener('dblclick', () => {
      msTestElement.classList.add('ok');
      setTimeout(() => msTestElement.classList.remove('ok'), 700);
    });
    const F = (U, f, i) =>
      h(
        'div',
        {
          class: 'ms-row',
        },
        h(
          'div',
          {
            class: 'col',
            style: {
              gap: '2px',
              minWidth: 0,
            },
          },
          h('b', U),
          h(
            'span',
            {
              class: 'tiny muted',
            },
            f
          )
        ),
        i
      );
    D.push(
      api.on('mouse.changed', (U) => {
        U && ((l = U), x());
      })
    );
    clear(
      root,
      pageHead(
        'mouse',
        'Мышь и чувствительность',
        'Скорость курсора, акселерация, колесо и двойной щелчок — меняются сразу в Windows',
        [
          btn('Стандарт Windows', {
            icon: 'rotate-ccw',
            title: 'Вернуть настройки мыши по умолчанию',
            onClick: async () => {
              if (
                !(await confirmDialog(
                  'Вернуть скорость 10, акселерацию, прокрутку 3 строки, двойной щелчок 500 мс и обычные кнопки?',
                  {
                    title: 'Сбросить настройки мыши',
                    ok: 'Сбросить',
                  }
                ))
              )
                return;
              await W('/mouse/speed', {
                speed: DEFAULTS.speed,
              });
              await W('/mouse/precision', {
                enabled: DEFAULTS.precision,
              });
              await W('/mouse/scroll', {
                lines: DEFAULTS.scrollLines,
              });
              await W('/mouse/doubleclick', {
                ms: DEFAULTS.doubleClickMs,
              });
              await W('/mouse/swap', {
                swap: DEFAULTS.swapButtons,
              });
              toast('Настройки мыши сброшены', '', 'success');
            },
          }),
          btn('Плавающий ползунок', {
            icon: 'external-link',
            cls: 'primary',
            title: 'Окно без фона поверх игр и окон',
            onClick: () => window.omni.invoke('mouse:toggle-hud'),
          }),
        ]
      ),
      h(
        'div',
        {
          class: 'grid c2',
        },
        h(
          'div',
          {
            class: 'card col',
          },
          h(
            'h3',
            {
              class: 'row',
              style: {
                gap: '8px',
                margin: 0,
              },
            },
            icon('mouse', 18),
            'Скорость указателя'
          ),
          h(
            'div',
            {
              class: 'tiny muted',
            },
            'От 1 (медленно) до 20 (очень быстро). Стандарт Windows — 10.'
          ),
          z,
          h(
            'div',
            {
              class: 'small muted',
              style: {
                marginTop: '6px',
              },
            },
            'Готовые пресеты'
          ),
          msPresetsElement
        ),
        h(
          'div',
          {
            class: 'card col',
          },
          h(
            'h3',
            {
              class: 'row',
              style: {
                gap: '8px',
                margin: 0,
              },
            },
            icon('sliders-horizontal', 18),
            'Указатель и колесо'
          ),
          F(
            'Повышенная точность (акселерация)',
            'Быстрое движение рукой уводит курсор дальше. В шутерах её обычно выключают.',
            S
          ),
          F('Прокрутка колесом', 'Строк за один щелчок колеса', P),
          F('Поменять кнопки местами', 'Режим для левшей: левая ↔ правая', j),
          F('Скорость двойного щелчка', 'Сколько можно ждать между щелчками', n),
          msTestElement
        )
      )
    );
    x();
    this._off = D;
  },
  unmount() {
    this._off?.forEach((o) => o());
  },
};
