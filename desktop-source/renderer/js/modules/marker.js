import { settings } from '../api.js';
import { h, clear, icon, btn, pageHead, keycaps } from '../ui.js';
export default {
  async mount(root) {
    const l = settings.get().hotkeys?.marker || '',
      D = [
        ['P', 'Перо'],
        ['H', 'Маркер (полупрозрачный)'],
        ['A', 'Стрелка'],
        ['R', 'Прямоугольник'],
        ['O', 'Эллипс'],
        ['T', 'Текст'],
        ['E', 'Ластик'],
        ['1–8', 'Цвет'],
        ['[ ]', 'Толщина'],
        ['F', 'Заморозить / разморозить экран'],
        ['Ctrl+Z', 'Отменить'],
        ['Del', 'Очистить всё'],
        ['Ctrl+S', 'Сохранить снимок с рисунком (и скопировать)'],
        ['Ctrl+C', 'Скопировать снимок в буфер'],
        ['Esc', 'Выйти'],
      ];
    clear(
      root,
      pageHead(
        'highlighter',
        'Маркер поверх экрана',
        'Рисуйте стрелки, рамки и текст прямо поверх любых окон, сайтов и игр — для стрима, созвона или скриншота',
        []
      ),
      h(
        'div',
        {
          class: 'card mk-hero',
        },
        h(
          'div',
          {
            class: 'icon-tile',
            style: {
              width: '64px',
              height: '64px',
            },
          },
          icon('highlighter', 32)
        ),
        h(
          'div',
          {
            class: 'grow',
          },
          h('h2', 'Нажмите горячую клавишу в любой программе'),
          h(
            'div',
            {
              class: 'dim',
            },
            'Экран «замирает» (делается снимок) и над ним появляется холст. Нажмите F, чтобы рисовать поверх живого экрана — например, поверх видео или игры в оконном режиме.'
          )
        ),
        h(
          'div',
          {
            class: 'col',
            style: {
              alignItems: 'center',
            },
          },
          keycaps(l, {
            big: true,
          }),
          btn('Начать сейчас', {
            icon: 'pen-line',
            cls: 'primary',
            onClick: () => window.omni.invoke('overlay:open', 'marker'),
          })
        )
      ),
      h(
        'div',
        {
          class: 'card mt',
        },
        h('h3', 'Клавиши'),
        h(
          'div',
          {
            class: 'mk-keys',
          },
          D.map(([W, J]) =>
            h(
              'div',
              {
                class: 'row',
              },
              h(
                'span',
                {
                  class: 'kbd',
                },
                W
              ),
              h(
                'span',
                {
                  class: 'dim',
                },
                J
              )
            )
          )
        )
      ),
      h(
        'div',
        {
          class: 'banner mt',
        },
        icon('info'),
        'Снимки сохраняются в папку «Изображения\\OmniDesk». Полноэкранные игры в эксклюзивном режиме не дают рисовать поверх себя — переключите игру в «оконный без рамки».'
      )
    );
  },
};
