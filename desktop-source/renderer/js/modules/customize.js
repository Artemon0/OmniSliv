import { api, settings } from '../api.js';
import {
  h,
  clear,
  icon,
  btn,
  pageHead,
  guard,
  toast,
  toggle,
  seg,
  select,
  pickFiles,
  confirmDialog,
} from '../ui.js';
import { PRESETS, FONTS, presetPatch } from '../theme.js';
import { MODULES } from '../registry.js';
const GRADIENTS = [
    ['Ночь', '#1e1b4b', '#0f172a', 135],
    ['Океан', '#0ea5e9', '#1e3a8a', 160],
    ['Закат', '#f97316', '#7c2d12', 150],
    ['Аврора', '#10b981', '#312e81', 140],
    ['Лаванда', '#a78bfa', '#4c1d95', 135],
    ['Роза', '#f472b6', '#831843', 145],
    ['Графит', '#374151', '#0b0f14', 180],
    ['Мята', '#5eead4', '#134e4a', 135],
    ['Песок', '#fde68a', '#b45309', 160],
    ['Неон', '#1a0533', '#03111f', 160],
    ['Лёд', '#e0f2fe', '#93c5fd', 160],
    ['Персик', '#fed7aa', '#fb7185', 135],
  ],
  COLORS = [
    '#0e1016',
    '#111827',
    '#0b1220',
    '#1a1025',
    '#0f1a14',
    '#1c1410',
    '#f4f5f9',
    '#fdf2f8',
    '#ecfeff',
  ],
  LIVE = [
    ['comets', 'Кометы'],
    ['space', 'Космос'],
    ['constellations', 'Созвездия'],
    ['fireflies', 'Светлячки'],
    ['snow', 'Снег'],
    ['aurora', 'Северное сияние'],
    ['flow', 'Переливы'],
    ['waves', 'Волны'],
    ['stars', 'Звёзды'],
  ],
  ACCENTS = [
    '#7c5cff',
    '#3b82f6',
    '#22d3ee',
    '#10b981',
    '#84cc16',
    '#f59e0b',
    '#f97316',
    '#ef4444',
    '#ec4899',
    '#a855f7',
  ],
  BG_EMPTY = {
    type: 'none',
    src: '',
    color: null,
    gradient: null,
    live: null,
    colors: null,
    dim: 0.35,
    blur: 0,
    fit: 'cover',
  };
export default {
  async mount(root) {
    const l = () => settings.get(),
      D = () => l().look || {},
      W = (U) => guard(() => settings.patch(U)),
      J = (U) =>
        W({
          look: U,
        }),
      z = (U) =>
        J({
          bg: {
            ...BG_EMPTY,
            ...(D().bg || {}),
            ...U,
            fromPreset: null,
          },
        }),
      P = h('div', {
        class: 'col',
        style: {
          gap: '14px',
        },
      }),
      n = (U, f, i) =>
        h(
          'div',
          {
            class: 'cz-row',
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
            i
              ? h(
                  'span',
                  {
                    class: 'tiny muted',
                  },
                  i
                )
              : null
          ),
          f
        ),
      S = (U, f, i, M, I, u) => {
        const q = h(
            'span',
            {
              class: 'mono tiny',
              style: {
                minWidth: '44px',
                textAlign: 'right',
              },
            },
            u(M)
          ),
          msRangeElement = h('input', {
            type: 'range',
            min: U,
            max: f,
            step: i,
            value: M,
            class: 'ms-range',
          });
        let H;
        msRangeElement.addEventListener('input', () => {
          q.textContent = u(+msRangeElement.value);
          clearTimeout(H);
          H = setTimeout(() => I(+msRangeElement.value), 120);
        });
        return h(
          'div',
          {
            class: 'row',
            style: {
              gap: '8px',
              minWidth: '200px',
            },
          },
          msRangeElement,
          q
        );
      };
    function j() {
      const U = D().preset || 'default';
      return h(
        'div',
        {
          class: 'card col',
        },
        h(
          'h3',
          {
            style: {
              margin: 0,
            },
          },
          'Готовые темы'
        ),
        h(
          'div',
          {
            class: 'cz-presets',
          },
          PRESETS.map((f) => {
            const i = {
                ...(f.mode === 'light'
                  ? {
                      bg: '#f4f5f9',
                      panel: '#ffffff',
                      text: '#1b1e27',
                    }
                  : {
                      bg: '#0e1016',
                      panel: '#171a22',
                      text: '#e6e8ef',
                    }),
                ...f.colors,
              },
              M = f.bg?.gradient
                ? 'linear-gradient(' +
                  f.bg.gradient[2] +
                  'deg, ' +
                  f.bg.gradient[0] +
                  ', ' +
                  f.bg.gradient[1] +
                  ')'
                : i.bg;
            return h(
              'button',
              {
                type: 'button',
                class: ['cz-preset', U === f.id && 'active'],
                onClick: async () => {
                  await W(presetPatch(f));
                  toast('Тема применена', f.name, 'success');
                  F();
                },
              },
              h(
                'div',
                {
                  class: 'cz-swatch',
                  style: {
                    background: M,
                  },
                },
                h('span', {
                  style: {
                    background: i.panel,
                  },
                }),
                h('i', {
                  style: {
                    background: f.accent,
                  },
                })
              ),
              h('b', f.name),
              h(
                'span',
                {
                  class: 'tiny muted',
                },
                '' +
                  (f.mode === 'light' ? 'светлая' : f.mode === 'system' ? 'как в Windows' : 'тёмная') +
                  (f.material && f.material !== 'none' ? ' · ' + f.material : '')
              )
            );
          })
        )
      );
    }
    function g() {
      const U = D();
      return h(
        'div',
        {
          class: 'card col',
        },
        h(
          'h3',
          {
            style: {
              margin: 0,
            },
          },
          'Цвета и вид'
        ),
        n(
          'Режим',
          seg(
            [
              ['dark', 'Тёмный'],
              ['light', 'Светлый'],
              ['system', 'Как в Windows'],
            ],
            l().theme || 'dark',
            (f) =>
              W({
                theme: f,
              }).then(F)
          )
        ),
        n(
          'Акцентный цвет',
          h(
            'div',
            {
              class: 'row wrap',
              style: {
                gap: '6px',
              },
            },
            ACCENTS.map((f) =>
              h('span', {
                class: ['swatch', l().accent === f && 'on'],
                style: {
                  background: f,
                },
                title: f,
                onClick: () =>
                  W({
                    accent: f,
                  }).then(F),
              })
            ),
            h('input', {
              type: 'color',
              value: l().accent || '#7c5cff',
              onChange: (f) =>
                W({
                  accent: f.target.value,
                }),
            })
          )
        ),
        n(
          'Материал окна',
          select(
            [
              ['none', 'Обычный'],
              ['mica', 'Mica (Windows 11)'],
              ['acrylic', 'Акрил (Windows 11)'],
              ['tabbed', 'Tabbed'],
            ],
            U.material || 'none',
            (f) =>
              J({
                material: f,
              })
          ),
          'Размытие рабочего стола за окном'
        ),
        n(
          'Прозрачность панелей',
          S(
            0,
            0.9,
            0.05,
            Number(U.glass) || 0,
            (f) =>
              J({
                glass: f,
              }),
            (f) => Math.round(f * 100) + '%'
          )
        ),
        n(
          'Размытие за панелями',
          S(
            0,
            40,
            1,
            Number(U.blur) || 0,
            (f) =>
              J({
                blur: f,
              }),
            (f) => f + ' px'
          )
        ),
        n(
          'Скругление углов',
          S(
            0,
            24,
            1,
            U.radius ?? 10,
            (f) =>
              J({
                radius: f,
              }),
            (f) => f + ' px'
          )
        ),
        n(
          'Шрифт',
          select(FONTS, U.font || '', (f) =>
            J({
              font: f || null,
            })
          )
        ),
        n(
          'Масштаб по умолчанию',
          S(
            0.7,
            1.5,
            0.05,
            Number(U.scale) || 1,
            (f) =>
              J({
                scale: f,
              }),
            (f) => Math.round(f * 100) + '%'
          )
        ),
        n(
          'Плотность',
          seg(
            [
              ['compact', 'Плотно'],
              ['normal', 'Обычно'],
              ['comfy', 'Просторно'],
            ],
            U.density || 'normal',
            (f) =>
              J({
                density: f,
              })
          )
        ),
        n(
          'Анимации',
          toggle(U.anim?.enabled !== false, (f) =>
            J({
              anim: {
                enabled: f,
              },
            })
          )
        ),
        n(
          'Тень карточек',
          seg(
            [
              ['none', 'Нет'],
              ['soft', 'Мягкая'],
              ['strong', 'Сильная'],
              ['glow', 'Свечение'],
            ],
            U.shadow || 'soft',
            (f) =>
              J({
                shadow: f,
              })
          )
        )
      );
    }
    function m() {
      const U = {
          ...BG_EMPTY,
          ...(D().bg || {}),
        },
        f = U.type || 'none';
      let i;
      if (f === 'color')
        i = h(
          'div',
          {
            class: 'row wrap',
            style: {
              gap: '6px',
            },
          },
          COLORS.map((M) =>
            h('span', {
              class: ['swatch', U.color === M && 'on'],
              style: {
                background: M,
                border: '1px solid var(--border-2)',
              },
              onClick: () =>
                z({
                  color: M,
                }).then(F),
            })
          ),
          h('input', {
            type: 'color',
            value: U.color || '#101418',
            onChange: (M) =>
              z({
                color: M.target.value,
              }),
          })
        );
      else {
        if (f === 'gradient') {
          const M = U.gradient || GRADIENTS[0].slice(1);
          i = h(
            'div',
            {
              class: 'col',
              style: {
                gap: '8px',
              },
            },
            h(
              'div',
              {
                class: 'cz-grads',
              },
              GRADIENTS.map(([I, u, q, y]) =>
                h(
                  'button',
                  {
                    type: 'button',
                    title: I,
                    class: ['cz-grad', M[0] === u && M[1] === q && 'active'],
                    style: {
                      background: 'linear-gradient(' + y + 'deg, ' + u + ', ' + q + ')',
                    },
                    onClick: () =>
                      z({
                        gradient: [u, q, y],
                      }).then(F),
                  },
                  h('span', I)
                )
              )
            ),
            h(
              'div',
              {
                class: 'row wrap',
                style: {
                  gap: '10px',
                },
              },
              h(
                'span',
                {
                  class: 'small muted',
                },
                'Свой:'
              ),
              h('input', {
                type: 'color',
                value: M[0],
                onChange: (I) =>
                  z({
                    gradient: [I.target.value, M[1], M[2]],
                  }).then(F),
              }),
              h('input', {
                type: 'color',
                value: M[1],
                onChange: (I) =>
                  z({
                    gradient: [M[0], I.target.value, M[2]],
                  }).then(F),
              }),
              S(
                0,
                360,
                5,
                M[2] ?? 135,
                (I) =>
                  z({
                    gradient: [M[0], M[1], I],
                  }),
                (I) => I + '°'
              )
            )
          );
        } else {
          if (f === 'image' || f === 'video')
            i = h(
              'div',
              {
                class: 'col',
                style: {
                  gap: '8px',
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
                btn(f === 'image' ? 'Выбрать картинку' : 'Выбрать видео', {
                  icon: 'folder-open',
                  onClick: async () => {
                    const [I] =
                      (await pickFiles({
                        title: 'Обои OmniDesk',
                        filters:
                          f === 'image'
                            ? [
                                {
                                  name: 'Картинки',
                                  extensions: ['jpg', 'jpeg', 'png', 'webp', 'gif', 'bmp', 'avif'],
                                },
                              ]
                            : [
                                {
                                  name: 'Видео',
                                  extensions: ['mp4', 'webm', 'mov', 'mkv'],
                                },
                              ],
                      })) || [];
                    I &&
                      (await z({
                        src: I,
                      }),
                      F());
                  },
                }),
                f === 'image'
                  ? btn('Как на рабочем столе', {
                      icon: 'monitor',
                      title: 'Взять текущие обои Windows',
                      onClick: () =>
                        guard(async () => {
                          const wallpaperData = await api.get('/desk/wallpaper'),
                            u = (wallpaperData.monitors || wallpaperData.Monitors || [])
                              .map((q) => q.path || q.Path)
                              .find(Boolean);
                          if (!u)
                            return toast(
                              'Не нашёл обои Windows',
                              'Возможно, на рабочем столе сплошной цвет или слайд-шоу',
                              'warn'
                            );
                          await z({
                            src: u,
                          });
                          F();
                        }),
                    })
                  : null,
                btn('Где взять 4K-обои', {
                  icon: 'external-link',
                  cls: 'ghost',
                  onClick: () =>
                    window.omni.invoke(
                      'shell:external',
                      f === 'image'
                        ? 'https://unsplash.com/t/wallpapers'
                        : 'https://www.pexels.com/videos/'
                    ),
                })
              ),
              h(
                'div',
                {
                  class: 'tiny muted ellipsis',
                },
                U.src
                  ? U.src
                  : f === 'image'
                    ? 'Картинка не выбрана'
                    : 'Видео не выбрано — подойдут mp4/webm, лучше без звука'
              ),
              n(
                'Заполнение',
                seg(
                  [
                    ['cover', 'Заполнить'],
                    ['contain', 'Целиком'],
                  ],
                  U.fit || 'cover',
                  (I) =>
                    z({
                      fit: I,
                    })
                )
              )
            );
          else {
            if (f === 'live') {
              const I = U.colors || ['#7c5cff', '#22d3ee', '#0b0f1a'];
              i = h(
                'div',
                {
                  class: 'col',
                  style: {
                    gap: '8px',
                  },
                },
                Object.assign(
                  seg(LIVE, U.live || 'aurora', (u) =>
                    z({
                      live: u,
                      colors: I,
                    }).then(F)
                  ),
                  {
                    style: 'flex-wrap: wrap; max-width: 100%',
                  }
                ),
                h(
                  'div',
                  {
                    class: 'row wrap',
                    style: {
                      gap: '10px',
                    },
                  },
                  h(
                    'span',
                    {
                      class: 'small muted',
                    },
                    'Цвета:'
                  ),
                  I.map((u, q) =>
                    h('input', {
                      type: 'color',
                      value: u,
                      title: ['Первый', 'Второй', 'Фон'][q],
                      onChange: (y) => {
                        const H = [...I];
                        H[q] = y.target.value;
                        z({
                          live: U.live || 'aurora',
                          colors: H,
                        }).then(F);
                      },
                    })
                  )
                ),
                h(
                  'div',
                  {
                    class: 'tiny muted',
                  },
                  'Анимация останавливается, когда окно свёрнуто, и при выключенных анимациях.'
                )
              );
            }
          }
        }
      }
      return h(
        'div',
        {
          class: 'card col',
        },
        h(
          'h3',
          {
            style: {
              margin: 0,
            },
          },
          'Обои в приложении'
        ),
        seg(
          [
            ['none', 'Нет'],
            ['color', 'Цвет'],
            ['gradient', 'Градиент'],
            ['image', 'Картинка'],
            ['video', 'Видео'],
            ['live', 'Живые'],
          ],
          f,
          async (u) => {
            const q =
              u === 'gradient' && !U.gradient
                ? {
                    gradient: GRADIENTS[0].slice(1),
                  }
                : u === 'live' && !U.live
                  ? {
                      live: 'aurora',
                      colors: ['#7c5cff', '#22d3ee', '#0b0f1a'],
                    }
                  : u === 'color' && !U.color
                    ? {
                        color: '#0b1220',
                      }
                    : {};
            await z({
              type: u,
              ...q,
            });
            F();
          }
        ),
        i,
        f !== 'none'
          ? n(
              'Затемнение',
              S(
                0,
                0.9,
                0.05,
                Number(U.dim ?? 0.35),
                (u) =>
                  z({
                    dim: u,
                  }),
                (u) => Math.round(u * 100) + '%'
              ),
              'Чтобы текст читался поверх обоев'
            )
          : null,
        f === 'image' || f === 'video'
          ? n(
              'Размытие обоев',
              S(
                0,
                30,
                1,
                Number(U.blur) || 0,
                (u) =>
                  z({
                    blur: u,
                  }),
                (u) => u + ' px'
              )
            )
          : null
      );
    }
    let x = '';
    function X() {
      const U = D().sidebar || {},
        f = new Set(U.hidden || []),
        i = new Set(['settings', 'customize', 'dashboard']),
        M = MODULES.filter((y) => !y.window || true).filter(
          (y) => !x || y.title.toLowerCase().includes(x) || (y.keywords || '').toLowerCase().includes(x)
        ),
        I = [...new Set(M.map((y) => y.group || 'Главное'))],
        u = (y, H) => {
          const c = new Set(f);
          for (const Q of y) if (!i.has(Q)) H ? c.add(Q) : c.delete(Q);
          return J({
            sidebar: {
              hidden: [...c],
            },
          }).then(F);
        },
        element = h('input', {
          class: 'input',
          placeholder: 'Найти инструмент…',
          value: x,
          onInput: (y) => {
            x = y.target.value.toLowerCase();
            const selectionStart = y.target.selectionStart;
            F();
            const czToolsSearchElement = P.querySelector('.cz-tools-search');
            czToolsSearchElement?.focus();
            czToolsSearchElement?.setSelectionRange(selectionStart, selectionStart);
          },
        });
      element.classList.add('cz-tools-search');
      return h(
        'div',
        {
          class: 'card col',
        },
        h(
          'div',
          {
            class: 'row wrap',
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
              class: 'grow',
            },
            'Инструменты'
          ),
          h(
            'span',
            {
              class: 'small muted',
            },
            'показано ' + (MODULES.length - f.size) + ' из ' + MODULES.length
          ),
          btn('Показать все', {
            cls: 'sm',
            onClick: () =>
              J({
                sidebar: {
                  hidden: [],
                },
              }).then(F),
          })
        ),
        h(
          'div',
          {
            class: 'tiny muted',
          },
          'Выключенные инструменты пропадают из меню и не загружаются. Их по-прежнему можно найти поиском (Ctrl+K).'
        ),
        element,
        I.map((y) => {
          const H = M.filter((Q) => (Q.group || 'Главное') === y),
            c = H.every((Q) => !f.has(Q.id));
          return h(
            'div',
            {
              class: 'cz-tgroup',
            },
            h(
              'div',
              {
                class: 'row',
                style: {
                  gap: '8px',
                },
              },
              h(
                'b',
                {
                  class: 'grow small',
                },
                y === '$bottom' ? 'Внизу меню' : y
              ),
              h(
                'a',
                {
                  class: 'link tiny',
                  onClick: () =>
                    u(
                      H.map((Q) => Q.id),
                      c
                    ),
                },
                c ? 'скрыть группу' : 'показать группу'
              )
            ),
            h(
              'div',
              {
                class: 'cz-tools',
              },
              H.map((Q) =>
                h(
                  'label',
                  {
                    class: ['cz-tool', f.has(Q.id) && 'off'],
                    title: i.has(Q.id) ? 'Этот раздел нельзя скрыть' : '',
                  },
                  toggle(!f.has(Q.id) || i.has(Q.id), (r) => u([Q.id], !r)),
                  icon(Q.icon, 15),
                  h(
                    'span',
                    {
                      class: 'ellipsis',
                    },
                    Q.title
                  )
                )
              )
            )
          );
        })
      );
    }
    function F() {
      clear(
        P,
        j(),
        h(
          'div',
          {
            class: 'grid c2',
            style: {
              alignItems: 'start',
            },
          },
          g(),
          m()
        ),
        X()
      );
    }
    clear(
      root,
      pageHead('palette', 'Оформление', 'Темы, цвета, обои и какие инструменты показывать', [
        btn('Сбросить всё', {
          icon: 'rotate-ccw',
          onClick: async () => {
            if (
              !(await confirmDialog(
                'Вернуть оформление OmniDesk по умолчанию? Скрытые инструменты снова появятся.',
                {
                  title: 'Сбросить оформление',
                  ok: 'Сбросить',
                }
              ))
            )
              return;
            await W(presetPatch(PRESETS[0]));
            await J({
              font: null,
              scale: 1,
              density: 'normal',
              anim: {
                enabled: true,
              },
              sidebar: {
                hidden: [],
              },
            });
            toast('Оформление сброшено', '', 'success');
            F();
          },
        }),
      ]),
      P
    );
    F();
  },
};
