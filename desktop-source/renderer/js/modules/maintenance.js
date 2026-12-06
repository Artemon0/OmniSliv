import { api } from '../api.js';
import { OS } from '../registry.js';
import {
  h,
  clear,
  icon,
  btn,
  iconBtn,
  pageHead,
  tabs,
  guard,
  toast,
  toggle,
  input,
  empty,
  modal,
  confirmDialog,
  ctxMenu,
  bytes,
  pickFiles,
  fileIconUrl,
  debounce,
} from '../ui.js';
const ALL_TABS = [
    ['startup', 'Автозагрузка', 'rocket'],
    ['apps', 'Удаление программ', 'package-x'],
    ['cache', 'Кэш приложений', 'brush-cleaning'],
    ['registry', 'Реестр', 'list-tree'],
    ['disks', 'Диски', 'hard-drive'],
    ['restore', 'Восстановление', 'rotate-ccw-clock'],
    ['check', 'Проверка системы', 'shield-check'],
  ],
  LINUX_TABS = ['startup', 'cache'],
  TABS = OS === 'win' ? ALL_TABS : ALL_TABS.filter((o) => LINUX_TABS.includes(o[0])),
  exeIcon = (o) =>
    o
      ? h('img', {
          class: 'mt-ico',
          src: fileIconUrl(
            {
              path: o,
              ext: '.exe',
            },
            24
          ),
          alt: '',
          onError: (l) => l.target.replaceWith(icon('app-window', 22)),
        })
      : icon('app-window', 22),
  dateRu = (o) => (o ? new Date(o).toLocaleDateString('ru-RU') : '');
export default {
  async mount(root, { params: params }) {
    let D =
      params?.tab && TABS.some((c) => c[0] === params.tab)
        ? params.tab
        : localStorage.getItem('maint-tab') || 'startup';
    if (!TABS.some((c) => c[0] === D)) D = 'startup';
    const W = h('div', {
        class: 'col',
      }),
      J = tabs(TABS, D, (c) => {
        D = c;
        try {
          localStorage.setItem('maint-tab', c);
        } catch {}
        x();
      });
    clear(
      root,
      pageHead(
        'wrench',
        'Обслуживание ПК',
        OS === 'win'
          ? 'Автозагрузка, чистое удаление программ, кэш, реестр, диски и проверка Windows — встроенными средствами системы'
          : 'Автозагрузка (XDG) и очистка кэша программ. Реестр, точки восстановления и проверка системных файлов есть только в Windows'
      ),
      J,
      W
    );
    this.setTab = (c) => {
      TABS.some((Q) => Q[0] === c) && ((D = c), J.set?.(c), x());
    };
    const z = new Map();
    for (const c of await api.get('/maint/jobs').catch(() => [])) z.set(c.id, c);
    const P = new Set(),
      n = api.on('maint.job', (Q) => {
        z.set(Q.id, Q);
        P.forEach((r) => r(Q));
      }),
      S = (Q) => {
        const r = h('div', {
            class: ['card col mt-job', Q.done && (Q.error ? 'err' : 'ok')],
          }),
          K = (Y) =>
            clear(
              r,
              h(
                'div',
                {
                  class: 'row',
                },
                Y.done
                  ? icon(Y.error ? 'circle-x' : 'circle-check', 18)
                  : h('span', {
                      class: 'spinner sm',
                    }),
                h(
                  'b',
                  {
                    class: 'grow',
                  },
                  Y.title
                ),
                Y.percent != null && !Y.done
                  ? h(
                      'span',
                      {
                        class: 'mono small',
                      },
                      Math.round(Y.percent) + '%'
                    )
                  : null
              ),
              !Y.done
                ? h(
                    'div',
                    {
                      class: 'progress',
                    },
                    h('i', {
                      style: {
                        width: (Y.percent ?? 3) + '%',
                      },
                    })
                  )
                : null,
              Y.error
                ? h(
                    'div',
                    {
                      class: 'small',
                      style: {
                        color: 'var(--danger)',
                      },
                    },
                    Y.error
                  )
                : Y.done
                  ? g(Y)
                  : h(
                      'div',
                      {
                        class: 'small muted ellipsis',
                      },
                      Y.text || ''
                    ),
              Y.log?.length
                ? h(
                    'details',
                    h(
                      'summary',
                      {
                        class: 'tiny muted',
                      },
                      'Подробности'
                    ),
                    h(
                      'pre',
                      {
                        class: 'mt-log',
                      },
                      Y.log.join('\n')
                    )
                  )
                : null
            );
        K(Q);
        const Z = (Y) => {
          if (Y.id === Q.id) K(Y);
        };
        P.add(Z);
        return r;
      };
    function g(Q) {
      const K = Q.result || {},
        Z = {
          ok: ['circle-check', 'Повреждений не найдено — всё в порядке.'],
          repaired: ['wrench', 'Найдены и исправлены повреждённые файлы. Перезагрузите компьютер.'],
          repairable: [
            'alert-triangle',
            'Хранилище компонентов повреждено, но восстановимо — запустите «Восстановить» (DISM RestoreHealth).',
          ],
          broken: [
            'alert-triangle',
            'Найдены повреждения, которые SFC не смог исправить. Запустите DISM «Восстановить», затем SFC ещё раз.',
          ],
          reboot: ['refresh-cw', 'Нужна перезагрузка, чтобы завершить исправление.'],
          done: ['circle-check', 'Готово.'],
          error: ['circle-x', 'Завершилось с ошибкой — смотрите подробности.'],
        };
      if (Q.kind === 'defrag')
        return h(
          'div',
          {
            class: 'small',
          },
          K.fragmented != null ? 'Готово. Фрагментировано: ' + K.fragmented + '%' : 'Готово.'
        );
      if (Q.kind === 'restore')
        return h(
          'div',
          {
            class: 'small',
          },
          'Точка восстановления создана.'
        );
      const [Y, G] = Z[K.status] || Z.done;
      return h(
        'div',
        {
          class: 'row small',
        },
        icon(Y, 15),
        G
      );
    }
    const m = (Q) =>
      [...z.values()]
        .filter((r) => r.kind === Q)
        .sort((left, right) => right.started - left.started)
        .slice(0, 3);
    function x() {
      P.clear();
      ({
        startup: X,
        apps: i,
        cache: I,
        registry: u,
        disks: q,
        restore: y,
        check: H,
      })[D]();
    }
    async function X() {
      clear(
        W,
        h(
          'div',
          {
            class: 'card',
          },
          h('span', {
            class: 'spinner',
          })
        )
      );
      const Q = await guard(() => api.get('/maint/startup'));
      if (!Q) return;
      const length = Q.filter((Z) => Z.enabled).length,
        K = (Z) =>
          h(
            'div',
            {
              class: ['mt-row', !Z.enabled && 'off'],
            },
            Z.kind === 'store'
              ? h(
                  'div',
                  {
                    class: 'mt-ico',
                    style: {
                      display: 'grid',
                      placeItems: 'center',
                      width: '32px',
                    },
                  },
                  icon('store', 20)
                )
              : exeIcon(Z.path),
            h(
              'div',
              {
                class: 'grow',
                style: {
                  minWidth: 0,
                },
              },
              h(
                'div',
                {
                  class: 'row',
                  style: {
                    gap: '6px',
                  },
                },
                h(
                  'b',
                  {
                    class: 'ellipsis',
                  },
                  Z.name
                ),
                !Z.exists
                  ? h(
                      'span',
                      {
                        class: 'badge warn',
                        title: Z.path || Z.command,
                      },
                      'файл не найден'
                    )
                  : null,
                Z.kind === 'service'
                  ? h(
                      'span',
                      {
                        class: 'badge',
                        title:
                          'Служба Windows. Выключение ставит запуск «Вручную»: служба не стартует сама, но программа сможет запустить её, когда понадобится. Спросит права администратора.',
                      },
                      icon('cog', 11),
                      'служба'
                    )
                  : Z.kind === 'task'
                    ? h(
                        'span',
                        {
                          class: 'badge',
                          title:
                            'Задание Планировщика Windows: запускается при входе или при старте системы',
                        },
                        icon('calendar-clock', 11),
                        'планировщик'
                      )
                    : Z.kind === 'store'
                      ? h(
                          'span',
                          {
                            class: 'badge',
                            title: 'Приложение из Microsoft Store',
                          },
                          icon('store', 11),
                          'Store'
                        )
                      : Z.scope === 'machine'
                        ? h(
                            'span',
                            {
                              class: 'badge',
                              title:
                                'Запись для всех пользователей — изменение спросит права администратора',
                            },
                            icon('shield', 11),
                            'все пользователи'
                          )
                        : null
              ),
              h(
                'div',
                {
                  class: 'tiny muted ellipsis',
                  title: Z.command,
                },
                [
                  Z.publisher,
                  Z.description && Z.description !== Z.name ? Z.description : null,
                  Z.location,
                ]
                  .filter(Boolean)
                  .join(' · ')
              )
            ),
            toggle(Z.enabled, (Y) =>
              guard(async () => {
                await api.post('/maint/startup/toggle', {
                  id: Z.id,
                  enabled: Y,
                });
                toast(
                  Y ? 'Включено' : 'Выключено',
                  Z.name + ' ' + (Y ? 'будет' : 'не будет') + ' запускаться с Windows',
                  'success'
                );
                X();
              })
            ),
            iconBtn(
              'more-vertical',
              'Ещё',
              (Y) =>
                ctxMenu(
                  Y,
                  [
                    Z.path && Z.kind !== 'store'
                      ? {
                          label: 'Показать файл',
                          icon: 'folder-search',
                          onClick: () => window.omni.invoke('shell:show', Z.path),
                        }
                      : null,
                    Z.removable === false
                      ? null
                      : {
                          label: 'Убрать из автозагрузки',
                          icon: 'trash-2',
                          danger: true,
                          onClick: async () => {
                            if (
                              !(await confirmDialog(
                                'Убрать «' +
                                  Z.name +
                                  '» из автозагрузки совсем? Программа останется на компьютере. Обычно достаточно просто выключить переключатель.',
                                {
                                  danger: true,
                                  ok: 'Убрать',
                                }
                              ))
                            )
                              return;
                            await guard(
                              () =>
                                api.post('/maint/startup/remove', {
                                  id: Z.id,
                                }),
                              'Убрано из автозагрузки'
                            );
                            X();
                          },
                        },
                  ].filter(Boolean)
                ),
              'sm ghost'
            )
          );
      clear(
        W,
        h(
          'div',
          {
            class: 'banner',
          },
          icon('info'),
          h(
            'div',
            {
              class: 'grow',
            },
            'Запускаются с Windows: ' +
              length +
              ' из ' +
              Q.length +
              '. Выключенные программы не стартуют вместе с системой — компьютер загружается быстрее. Ничего не удаляется: включить можно в любой момент. Кроме записей из Диспетчера задач здесь же — задания Планировщика, службы и приложения Store.'
          ),
          btn('Добавить программу', {
            icon: 'plus',
            cls: 'sm',
            onClick: async () => {
              const Z = await pickFiles({
                title: 'Программа для автозагрузки',
                filters: [
                  {
                    name: 'Программы',
                    extensions: ['exe', 'bat', 'cmd', 'lnk'],
                  },
                ],
              });
              if (
                Z?.[0] &&
                (await guard(
                  () =>
                    api.post('/maint/startup/add', {
                      path: Z[0],
                    }),
                  'Добавлено в автозагрузку'
                ))
              )
                X();
            },
          })
        ),
        h(
          'div',
          {
            class: 'card col',
            style: {
              padding: '4px',
            },
          },
          Q.length
            ? Q.map(K)
            : empty('rocket', 'Автозагрузка пуста', 'Ни одна программа не запускается вместе с Windows.')
        )
      );
    }
    let F = '',
      U = 'name',
      f = null;
    async function i() {
      clear(
        W,
        h(
          'div',
          {
            class: 'card',
          },
          h('span', {
            class: 'spinner',
          })
        )
      );
      const Q = await guard(() => api.get('/maint/apps'));
      if (!Q) return;
      const r = (Y) => {
        let G = 0;
        for (const A of Q) Y[A.id] && !A.size && ((A.size = Y[A.id]), (A.sizeCalc = true), G++);
        return G;
      };
      api
        .get('/maint/apps/sizes')
        .then((Y) => {
          if (Y && r(Y.sizes)) Z();
        })
        .catch(() => {});
      f?.();
      f = api.on('maint.sizes', (Y) => {
        if (W.isConnected && r(Y.sizes || {})) Z();
      });
      const K = h('div', {
          class: 'card col',
          style: {
            padding: '4px',
          },
        }),
        Z = () => {
          const Y = F.trim().toLowerCase(),
            G = Q.filter(
              (A) => !Y || (A.name + ' ' + (A.publisher || '')).toLowerCase().includes(Y)
            ).sort((left, right) =>
              U === 'size'
                ? right.size - left.size
                : U === 'date'
                  ? String(right.installDate || '').localeCompare(String(left.installDate || ''))
                  : left.name.localeCompare(right.name, 'ru')
            );
          clear(
            K,
            G.length
              ? G.map((A) =>
                  h(
                    'div',
                    {
                      class: 'mt-row',
                    },
                    exeIcon(A.icon && /\.(exe|ico)$/i.test(A.icon) ? A.icon : null),
                    h(
                      'div',
                      {
                        class: 'grow',
                        style: {
                          minWidth: 0,
                        },
                      },
                      h(
                        'div',
                        {
                          class: 'row',
                          style: {
                            gap: '6px',
                          },
                        },
                        h(
                          'b',
                          {
                            class: 'ellipsis',
                          },
                          A.name
                        ),
                        A.orphan
                          ? h(
                              'span',
                              {
                                class: 'badge warn',
                                title: 'Файлов программы уже нет — осталась только запись в списке',
                              },
                              'файлов уже нет'
                            )
                          : null
                      ),
                      h(
                        'div',
                        {
                          class: 'tiny muted ellipsis',
                        },
                        [
                          A.publisher,
                          A.version,
                          A.installDate ? 'установлена ' + dateRu(A.installDate) : null,
                        ]
                          .filter(Boolean)
                          .join(' · ')
                      )
                    ),
                    A.size
                      ? h(
                          'span',
                          {
                            class: 'small muted mono',
                            style: {
                              whiteSpace: 'nowrap',
                            },
                            title: A.sizeCalc
                              ? 'Посчитано по папке программы (у игр размера в списке Windows нет)'
                              : 'Размер по данным Windows',
                          },
                          bytes(A.size)
                        )
                      : null,
                    A.orphan
                      ? btn('Убрать из списка', {
                          cls: 'sm',
                          icon: 'eraser',
                          onClick: () =>
                            guard(async () => {
                              await api.post('/maint/apps/forget', {
                                id: A.id,
                              });
                              toast('Запись убрана', A.name, 'success');
                              await M(A);
                              i();
                            }),
                        })
                      : btn('Удалить', {
                          cls: 'sm danger',
                          icon: 'trash-2',
                          onClick: () => s(A),
                        }),
                    iconBtn(
                      'more-vertical',
                      'Ещё',
                      (v) =>
                        ctxMenu(
                          v,
                          [
                            A.location
                              ? {
                                  label: 'Открыть папку программы',
                                  icon: 'folder-open',
                                  onClick: () => window.omni.invoke('shell:open', A.location),
                                }
                              : null,
                            {
                              label: 'Найти остатки',
                              icon: 'search',
                              onClick: () => M(A),
                            },
                          ].filter(Boolean)
                        ),
                      'sm ghost'
                    )
                  )
                )
              : empty('search', 'Ничего не найдено', '')
          );
        };
      clear(
        W,
        h(
          'div',
          {
            class: 'row wrap',
          },
          h(
            'div',
            {
              class: 'search-box',
              style: {
                width: '300px',
              },
            },
            icon('search'),
            input({
              value: F,
              placeholder: 'Поиск среди ' + Q.length + ' программ',
              onInput: debounce((Y) => {
                F = Y;
                Z();
              }, 120),
            })
          ),
          h(
            'div',
            {
              class: 'seg',
            },
            [
              ['name', 'По имени'],
              ['size', 'По размеру'],
              ['date', 'Новые'],
            ].map(([Y, G]) =>
              h(
                'button',
                {
                  class: U === Y ? 'active' : '',
                  onClick: () => {
                    U = Y;
                    i();
                  },
                },
                G
              )
            )
          ),
          h('div', {
            class: 'grow',
          }),
          h(
            'span',
            {
              class: 'small muted',
            },
            'После удаления OmniSliv найдёт оставшиеся папки и записи реестра'
          )
        ),
        K
      );
      Z();
    }
    async function s(Q) {
      if (
        !(await confirmDialog(
          'Удалить «' +
            Q.name +
            '»? Запустится деинсталлятор программы — следуйте его окну. Потом OmniSliv покажет, что от неё осталось.',
          {
            danger: true,
            ok: 'Удалить',
          }
        ))
      )
        return;
      const K = modal({
          title: 'Удаление: ' + Q.name,
          icon: 'trash-2',
          body: h(
            'div',
            {
              class: 'row',
            },
            h('span', {
              class: 'spinner',
            }),
            h('div', 'Идёт удаление — следуйте окну программы (оно может быть за этим окном)…')
          ),
        }),
        Z = await guard(() =>
          api.post('/maint/apps/uninstall', {
            id: Q.id,
          })
        );
      K.close();
      if (!Z) return;
      if (!Z.removed) toast('Программа осталась в списке', 'Удаление отменено или ещё идёт', 'warning');
      await M(Q, Z.removed);
      i();
    }
    async function M(Q, K) {
      const Z = await guard(() =>
        api.post('/maint/apps/leftovers', {
          name: Q.name,
          publisher: Q.publisher,
          location: Q.location,
        })
      );
      if (!Z) return;
      if (!Z.items.length) {
        if (K) toast('Чисто', 'От «' + Q.name + '» ничего не осталось', 'success');
        else toast('Остатков не найдено', Q.name, 'info');
        return;
      }
      const Y = new Set(Z.items.filter((V) => V.recommended).map((V) => V.id)),
        G = () => Z.items.filter((V) => Y.has(V.id)).reduce((V, d) => V + d.size, 0),
        A = h('div', {
          class: 'small muted',
        }),
        v = () => {
          A.textContent = 'Выбрано: ' + Y.size + (G() ? ' · ' + bytes(G()) : '');
        };
      v();
      modal({
        title: 'Остатки «' + Q.name + '»',
        icon: 'search',
        wide: true,
        body: h(
          'div',
          {
            class: 'col',
          },
          Z.stillInstalled
            ? h(
                'div',
                {
                  class: 'banner warn',
                },
                icon('alert-triangle'),
                'Программа ещё установлена — это её рабочие папки. Ничего не отмечено: удаляйте, только если уверены.'
              )
            : h(
                'div',
                {
                  class: 'small muted',
                },
                'Отмечено то, что почти наверняка принадлежит программе. Файлы уйдут в корзину, ветки реестра сохраняются в .reg перед удалением.'
              ),
          h(
            'div',
            {
              class: 'col mt-left',
            },
            Z.items.map((V) =>
              h(
                'label',
                {
                  class: 'mt-row',
                },
                (() => {
                  const d = h('input', {
                    type: 'checkbox',
                    checked: Y.has(V.id),
                  });
                  d.addEventListener('change', () => {
                    d.checked ? Y.add(V.id) : Y.delete(V.id);
                    v();
                  });
                  return d;
                })(),
                icon(V.kind === 'reg' ? 'list-tree' : 'folder', 16),
                h(
                  'div',
                  {
                    class: 'grow',
                    style: {
                      minWidth: 0,
                    },
                  },
                  h(
                    'div',
                    {
                      class: 'small ellipsis mono',
                      title: V.path,
                    },
                    V.path
                  ),
                  h(
                    'div',
                    {
                      class: 'tiny muted',
                    },
                    V.reason
                  )
                ),
                V.size
                  ? h(
                      'span',
                      {
                        class: 'tiny muted',
                      },
                      bytes(V.size)
                    )
                  : null
              )
            )
          ),
          A
        ),
        actions: [
          {
            label: 'Оставить',
          },
          {
            label: 'Удалить выбранное',
            primary: true,
            onClick: async () => {
              const V = await guard(() =>
                api.post('/maint/apps/leftovers/remove', {
                  token: Z.token,
                  ids: [...Y],
                })
              );
              if (V)
                toast('Остатки удалены', 'Папок: ' + V.files + ', веток реестра: ' + V.keys, 'success');
            },
          },
        ],
      });
    }
    async function I() {
      clear(
        W,
        h(
          'div',
          {
            class: 'card row',
          },
          h('span', {
            class: 'spinner',
          }),
          'Считаю кэш программ — это может занять до минуты…'
        )
      );
      const Q = await guard(() => api.get('/maint/cache'));
      if (!Q) return;
      const r = ['nvidia', 'amd', 'd3d'],
        K = new Set(Q.filter((G) => !r.includes(G.id) && G.size > 0).map((G) => G.id)),
        Z = h('b'),
        Y = () => {
          Z.textContent = bytes(Q.filter((G) => K.has(G.id)).reduce((G, A) => G + A.size, 0));
        };
      Y();
      clear(
        W,
        h(
          'div',
          {
            class: 'banner',
          },
          icon('info'),
          'Удаляется только кэш — то, что программа сама скачает или создаст заново. Логины, настройки, переписка и сохранения не трогаются. Кэш шейдеров видеокарты отключён по умолчанию: после очистки игры первые минуты могут подтормаживать.'
        ),
        h(
          'div',
          {
            class: 'card col',
            style: {
              padding: '4px',
            },
          },
          Q.map((G) =>
            h(
              'label',
              {
                class: 'mt-row',
              },
              (() => {
                const A = h('input', {
                  type: 'checkbox',
                  checked: K.has(G.id),
                });
                A.addEventListener('change', () => {
                  A.checked ? K.add(G.id) : K.delete(G.id);
                  Y();
                });
                return A;
              })(),
              icon(G.icon, 20),
              h(
                'div',
                {
                  class: 'grow',
                  style: {
                    minWidth: 0,
                  },
                },
                h(
                  'div',
                  {
                    class: 'row',
                    style: {
                      gap: '6px',
                    },
                  },
                  h('b', G.app),
                  G.running
                    ? h(
                        'span',
                        {
                          class: 'badge warn',
                          title: 'Закройте программу, чтобы удалить всё — занятые файлы будут пропущены',
                        },
                        'запущена'
                      )
                    : null
                ),
                h(
                  'div',
                  {
                    class: 'tiny muted ellipsis',
                  },
                  G.note
                )
              ),
              h(
                'span',
                {
                  class: 'mono small',
                  style: {
                    whiteSpace: 'nowrap',
                  },
                },
                bytes(G.size)
              )
            )
          )
        ),
        h(
          'div',
          {
            class: 'row',
          },
          h('span', 'Будет освобождено около '),
          Z,
          h('div', {
            class: 'grow',
          }),
          btn('Пересчитать', {
            icon: 'refresh-cw',
            cls: 'sm',
            onClick: I,
          }),
          btn('Очистить выбранное', {
            icon: 'brush-cleaning',
            cls: 'primary',
            onClick: async () => {
              if (!K.size) return;
              const G = await guard(() =>
                api.post('/maint/cache/clean', {
                  ids: [...K],
                })
              );
              G &&
                (toast(
                  'Кэш очищен',
                  'Освобождено ' +
                    bytes(G.freed) +
                    (G.skipped ? ' · пропущено занятых файлов: ' + G.skipped : ''),
                  'success'
                ),
                I());
            },
          })
        )
      );
    }
    async function u() {
      clear(
        W,
        h(
          'div',
          {
            class: 'col',
          },
          h(
            'div',
            {
              class: 'banner',
            },
            icon('info'),
            h(
              'div',
              {
                class: 'grow',
              },
              'Честно: «чистка реестра» почти не ускоряет Windows. Здесь только уборка — записи, которые ведут к уже удалённым программам и файлам. Перед каждым исправлением OmniSliv сохраняет копию, откатить можно одной кнопкой.'
            )
          ),
          h(
            'div',
            {
              class: 'row',
            },
            btn('Проверить реестр', {
              icon: 'search',
              cls: 'primary',
              onClick: Q,
            }),
            btn('Резервные копии', {
              icon: 'rotate-ccw-clock',
              onClick: r,
            })
          )
        )
      );
      async function Q() {
        clear(
          W,
          h(
            'div',
            {
              class: 'card row',
            },
            h('span', {
              class: 'spinner',
            }),
            'Проверяю…'
          )
        );
        const K = await guard(() => api.post('/maint/registry/scan'));
        if (!K) return u();
        const Z = new Set(K.items.filter((v) => v.category !== 'muicache').map((v) => v.id)),
          Y = Object.entries(K.categories)
            .map(([v, V]) => ({
              cat: v,
              title: V,
              items: K.items.filter((a) => a.category === v),
            }))
            .filter((v) => v.items.length),
          G = h('b'),
          A = () => {
            G.textContent = Z.size;
          };
        A();
        clear(
          W,
          Y.length
            ? null
            : h(
                'div',
                {
                  class: 'card',
                },
                empty(
                  'circle-check',
                  'Всё чисто',
                  'Записей, ведущих к удалённым программам, не найдено.'
                )
              ),
          Y.map((v) => {
            const V = h('input', {
              type: 'checkbox',
              checked: v.items.every((C) => Z.has(C.id)),
            });
            V.addEventListener('click', (event) => event.stopPropagation());
            const a = [];
            V.addEventListener('change', () => {
              for (const C of v.items) V.checked ? Z.add(C.id) : Z.delete(C.id);
              for (const L of a) L.checked = V.checked;
              A();
            });
            const mtLeftElement = h(
              'div',
              {
                class: 'col mt-left',
              },
              v.items.slice(0, 300).map((event) =>
                h(
                  'label',
                  {
                    class: 'mt-row',
                  },
                  (() => {
                    const L = h('input', {
                      type: 'checkbox',
                      checked: Z.has(event.id),
                    });
                    a.push(L);
                    L.addEventListener('change', () => {
                      L.checked ? Z.add(event.id) : Z.delete(event.id);
                      V.checked = v.items.every((w) => Z.has(w.id));
                      A();
                    });
                    return L;
                  })(),
                  h(
                    'div',
                    {
                      class: 'grow',
                      style: {
                        minWidth: 0,
                      },
                    },
                    h(
                      'div',
                      {
                        class: 'small ellipsis',
                      },
                      event.title
                    ),
                    h(
                      'div',
                      {
                        class: 'tiny muted ellipsis mono',
                        title: '' + event.key + (event.value ? ' → ' + event.value : ''),
                      },
                      event.target
                    )
                  ),
                  event.machine
                    ? h(
                        'span',
                        {
                          class: 'badge',
                          title: 'Исправление спросит права администратора',
                        },
                        icon('shield', 11)
                      )
                    : null
                )
              )
            );
            return h(
              'details',
              {
                class: 'card mt-cat',
                open: v.items.length <= 12,
              },
              h(
                'summary',
                {
                  class: 'row',
                },
                V,
                h(
                  'b',
                  {
                    class: 'grow',
                  },
                  v.title
                ),
                h(
                  'span',
                  {
                    class: 'badge',
                  },
                  v.items.length
                )
              ),
              mtLeftElement
            );
          }),
          Y.length
            ? h(
                'div',
                {
                  class: 'row',
                },
                h('span', 'Выбрано: '),
                G,
                h('div', {
                  class: 'grow',
                }),
                btn('Проверить заново', {
                  icon: 'refresh-cw',
                  cls: 'sm',
                  onClick: Q,
                }),
                btn('Исправить выбранное', {
                  icon: 'wand-sparkles',
                  cls: 'primary',
                  onClick: async () => {
                    if (!Z.size) return;
                    const v = await guard(() =>
                      api.post('/maint/registry/fix', {
                        ids: [...Z],
                      })
                    );
                    v &&
                      (toast(
                        'Готово',
                        'Исправлено: ' + v.fixedCount + '. Копия — во вкладке «Резервные копии».',
                        'success'
                      ),
                      Q());
                  },
                })
              )
            : null
        );
      }
      async function r() {
        const K = await guard(() => api.get('/maint/registry/backups'));
        if (!K) return;
        modal({
          title: 'Резервные копии реестра',
          icon: 'rotate-ccw-clock',
          wide: true,
          body: K.length
            ? h(
                'div',
                {
                  class: 'col',
                },
                K.map((Z) =>
                  h(
                    'div',
                    {
                      class: 'mt-row',
                    },
                    icon('file-archive', 18),
                    h(
                      'div',
                      {
                        class: 'grow',
                      },
                      h('b', new Date(Z.when).toLocaleString('ru-RU')),
                      h(
                        'div',
                        {
                          class: 'tiny muted',
                        },
                        'Записей: ' + Z.count
                      )
                    ),
                    btn('Откатить', {
                      cls: 'sm',
                      icon: 'undo-2',
                      onClick: async () => {
                        if (
                          await guard(() =>
                            api.post('/maint/registry/restore', {
                              session: Z.session,
                            })
                          )
                        )
                          toast('Восстановлено', 'Записи реестра возвращены', 'success');
                      },
                    })
                  )
                )
              )
            : empty('rotate-ccw-clock', 'Копий пока нет', 'Они появятся после первого исправления.'),
          actions: [
            {
              label: 'Закрыть',
              primary: true,
            },
          ],
        });
      }
    }
    async function q() {
      clear(
        W,
        h(
          'div',
          {
            class: 'card row',
          },
          h('span', {
            class: 'spinner',
          }),
          'Определяю диски…'
        )
      );
      const Q = await guard(() => api.get('/maint/volumes'));
      if (!Q) return;
      const r = (K, Z) =>
        guard(async () => {
          await api.post('/maint/defrag', {
            drive: K.letter,
            mode: Z,
          });
          q();
        });
      clear(
        W,
        h(
          'div',
          {
            class: 'banner',
          },
          icon('info'),
          'OmniSliv использует встроенную «Оптимизацию дисков» Windows: жёсткие диски (HDD) дефрагментируются, а для SSD выполняется TRIM — дефрагментация им не нужна и вредна, Windows её и не сделает. Потребуются права администратора.'
        ),
        h(
          'div',
          {
            class: 'grid c2',
          },
          Q.map((K) => {
            const Z = K.size ? (K.size - K.free) / K.size : 0,
              Y = K.media === 'ssd';
            return h(
              'div',
              {
                class: 'card col',
              },
              h(
                'div',
                {
                  class: 'row',
                },
                icon(Y ? 'memory-stick' : 'hard-drive', 22),
                h(
                  'div',
                  {
                    class: 'grow',
                  },
                  h('b', (K.label || 'Локальный диск') + ' (' + K.letter + ':)'),
                  h(
                    'div',
                    {
                      class: 'tiny muted',
                    },
                    [
                      Y ? 'SSD' : K.media === 'hdd' ? 'HDD (жёсткий диск)' : 'Тип не определён',
                      K.fs,
                      K.model,
                    ]
                      .filter(Boolean)
                      .join(' · ')
                  )
                )
              ),
              h(
                'div',
                {
                  class: 'progress',
                },
                h('i', {
                  style: {
                    width: Z * 100 + '%',
                  },
                })
              ),
              h(
                'div',
                {
                  class: 'tiny muted',
                },
                'Свободно ' + bytes(K.free) + ' из ' + bytes(K.size)
              ),
              h(
                'div',
                {
                  class: 'row',
                },
                Y
                  ? null
                  : btn('Анализ', {
                      icon: 'scan-search',
                      cls: 'sm',
                      onClick: () => r(K, 'analyze'),
                    }),
                btn(Y ? 'Оптимизировать (TRIM)' : 'Дефрагментировать', {
                  icon: 'zap',
                  cls: 'sm primary',
                  onClick: () => r(K, 'optimize'),
                })
              ),
              m('defrag')
                .filter((G) => G.title.endsWith(K.letter + ':'))
                .map(S)
            );
          })
        )
      );
    }
    async function y() {
      const Q = await api.get('/maint/restore/status').catch(() => ({
          protection: false,
        })),
        r = input({
          value: 'Перед изменениями (OmniSliv)',
          placeholder: 'Описание точки',
        }),
        K = h('div', {
          class: 'col',
        });
      clear(
        W,
        h(
          'div',
          {
            class: ['banner', !Q.protection && 'warn'],
          },
          icon(Q.protection ? 'shield-check' : 'shield-alert'),
          h(
            'div',
            {
              class: 'grow',
            },
            Q.protection
              ? 'Защита системы включена: Windows хранит точки восстановления и сама создаёт их перед обновлениями.'
              : 'Защита системы выключена — точки восстановления не создаются. Включите, чтобы можно было откатить Windows после неудачной установки драйвера или программы.'
          ),
          Q.protection
            ? null
            : btn('Включить защиту', {
                cls: 'sm primary',
                icon: 'shield',
                onClick: () =>
                  guard(async () => {
                    await api.post('/maint/restore/enable');
                    y();
                  }, 'Защита системы включена'),
              })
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
            h('h3', 'Создать точку восстановления'),
            h(
              'div',
              {
                class: 'small muted',
              },
              'Снимок системных файлов, драйверов и реестра. Личные файлы не затрагиваются.'
            ),
            r,
            btn('Создать', {
              icon: 'plus',
              cls: 'primary',
              onClick: () =>
                guard(async () => {
                  await api.post('/maint/restore/create', {
                    description: r.value,
                  });
                  y();
                }),
            }),
            m('restore').map(S)
          ),
          h(
            'div',
            {
              class: 'card col',
            },
            h('h3', 'Откатить систему'),
            h(
              'div',
              {
                class: 'small muted',
              },
              'Откроется мастер восстановления Windows: выберите точку, Windows перезагрузится и вернёт систему к тому состоянию. Документы и фото не пострадают, программы, установленные после точки, придётся поставить заново.'
            ),
            h(
              'div',
              {
                class: 'row',
              },
              btn('Открыть мастер восстановления', {
                icon: 'rotate-ccw-clock',
                onClick: () => api.post('/maint/restore/wizard'),
              }),
              btn('Показать точки', {
                icon: 'list',
                onClick: async () => {
                  clear(
                    K,
                    h('span', {
                      class: 'spinner',
                    })
                  );
                  const Z = await guard(() => api.post('/maint/restore/list')),
                    Y = (Z?.points || []).sort((left, right) => right.seq - left.seq);
                  clear(
                    K,
                    Y.length
                      ? Y.map((G) =>
                          h(
                            'div',
                            {
                              class: 'mt-row',
                            },
                            icon('bookmark', 16),
                            h(
                              'div',
                              {
                                class: 'grow',
                              },
                              h(
                                'div',
                                {
                                  class: 'small',
                                },
                                G.desc
                              ),
                              h(
                                'div',
                                {
                                  class: 'tiny muted',
                                },
                                new Date(G.time).toLocaleString('ru-RU')
                              )
                            )
                          )
                        )
                      : h(
                          'div',
                          {
                            class: 'small muted',
                          },
                          Z ? 'Точек пока нет.' : ''
                        )
                  );
                },
              })
            ),
            K
          )
        )
      );
    }
    function H() {
      const Q = (r, K) =>
        guard(async () => {
          await api.post(r, K || {});
          H();
        });
      clear(
        W,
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
            h('h3', 'Проверка системных файлов (SFC)'),
            h(
              'div',
              {
                class: 'small muted',
              },
              'Сверяет системные файлы Windows с эталоном и заменяет повреждённые. Занимает 5–15 минут. Пригодится, если Windows ведёт себя странно: падают встроенные программы, не открываются параметры.'
            ),
            btn('Запустить SFC', {
              icon: 'shield-check',
              cls: 'primary',
              onClick: () => Q('/maint/sfc'),
            }),
            m('sfc').map(S)
          ),
          h(
            'div',
            {
              class: 'card col',
            },
            h('h3', 'Хранилище компонентов (DISM)'),
            h(
              'div',
              {
                class: 'small muted',
              },
              'Источник, из которого SFC берёт исправные файлы. Если SFC не смог починить — сначала «Восстановить» здесь (нужен интернет), потом снова SFC.'
            ),
            h(
              'div',
              {
                class: 'row wrap',
              },
              btn('Быстрая проверка', {
                cls: 'sm',
                icon: 'scan',
                onClick: () =>
                  Q('/maint/dism', {
                    mode: 'check',
                  }),
              }),
              btn('Глубокая проверка', {
                cls: 'sm',
                icon: 'scan-search',
                onClick: () =>
                  Q('/maint/dism', {
                    mode: 'scan',
                  }),
              }),
              btn('Восстановить', {
                cls: 'sm primary',
                icon: 'wrench',
                onClick: () =>
                  Q('/maint/dism', {
                    mode: 'restore',
                  }),
              }),
              btn('Очистить старые компоненты', {
                cls: 'sm',
                icon: 'brush-cleaning',
                onClick: () =>
                  Q('/maint/dism', {
                    mode: 'cleanup',
                  }),
              })
            ),
            m('dism').map(S)
          )
        )
      );
    }
    x();
    this.destroy = () => n();
  },
  show(params) {
    if (params?.tab) this.setTab?.(params.tab);
  },
};
