import { api, settings } from '../api.js';
import { h, clear, icon, btn, pageHead, guard, toggle, duration, keycaps } from '../ui.js';
let timer;
export default {
  async mount(root) {
    let awakeData = await api.get('/awake'),
      D = true;
    const awCardElement = h('div', {
        class: 'card aw-card',
      }),
      J = (P, n) =>
        guard(async () => {
          awakeData = await api.post('/awake', {
            enabled: P,
            keepDisplay: D,
            minutes: n,
          });
          z();
        });
    function z() {
      const P = awakeData.until ? new Date(awakeData.until) - Date.now() : null;
      clear(
        awCardElement,
        h(
          'button',
          {
            class: ['aw-toggle', awakeData.enabled && 'on'],
            onClick: () => J(!awakeData.enabled),
            title: awakeData.enabled ? 'Выключить' : 'Включить',
          },
          icon('coffee', 64)
        ),
        h(
          'h2',
          {
            style: {
              fontSize: '24px',
              marginTop: '16px',
            },
          },
          awakeData.enabled ? 'Компьютер не уснёт' : 'Обычный режим сна'
        ),
        h(
          'div',
          {
            class: 'dim',
          },
          awakeData.enabled
            ? awakeData.until
              ? h(
                  'span',
                  'Осталось ',
                  h(
                    'b',
                    {
                      class: 'mono',
                      dataset: {
                        until: awakeData.until,
                      },
                    },
                    duration(P)
                  ),
                  ' — до ' +
                    new Date(awakeData.until).toLocaleTimeString('ru-RU', {
                      hour: '2-digit',
                      minute: '2-digit',
                    })
                )
              : 'Бессрочно, пока не выключите'
            : 'Компьютер и экран засыпают по настройкам Windows'
        ),
        h(
          'div',
          {
            class: 'row wrap mt',
            style: {
              justifyContent: 'center',
            },
          },
          [
            [30, '30 минут'],
            [60, '1 час'],
            [120, '2 часа'],
            [240, '4 часа'],
            [480, '8 часов'],
            [null, 'Бессрочно'],
          ].map(([n, S]) =>
            btn(S, {
              cls: awakeData.enabled && ((n === null && !awakeData.until) || false) ? 'active' : '',
              onClick: () => J(true, n),
            })
          )
        ),
        h(
          'label',
          {
            class: 'row mt',
            style: {
              justifyContent: 'center',
            },
          },
          toggle(D, (n) => {
            D = n;
            if (awakeData.enabled)
              J(
                true,
                awakeData.until ? Math.ceil((new Date(awakeData.until) - Date.now()) / 60000) : null
              );
          }),
          'Не гасить экран (иначе — только не засыпать)'
        ),
        h(
          'div',
          {
            class: 'row mt',
            style: {
              justifyContent: 'center',
            },
          },
          btn('Кнопка на рабочий стол', {
            icon: 'app-window',
            onClick: () => window.omni.invoke('widget:open', 'awake'),
          }),
          h(
            'span',
            {
              class: 'muted small',
            },
            'Горячая клавиша: ',
            keycaps(settings.get().hotkeys?.awake),
            ' · также в меню трея'
          )
        )
      );
    }
    api.on('awake.changed', (P) => {
      awakeData = P;
      z();
    });
    z();
    clear(
      root,
      pageHead(
        'coffee',
        'Режим «Не спать»',
        'Запрещает компьютеру уходить в сон, а экрану гаснуть — для загрузок, рендера, обучения нейросетей',
        []
      ),
      awCardElement,
      h(
        'div',
        {
          class: 'banner mt',
          style: {
            maxWidth: '640px',
            margin: '16px auto',
          },
        },
        icon('info'),
        'Работает через SetThreadExecutionState — тот же механизм, что у видеоплееров. Настройки Windows не меняются: после выключения режима всё вернётся как было.'
      )
    );
    timer = setInterval(() => {
      const P = awCardElement.querySelector('[data-until]');
      if (P) P.textContent = duration(new Date(P.dataset.until) - Date.now());
    }, 1000);
  },
};
