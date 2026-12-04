import { api, qs } from '../api.js';
import {
  h,
  clear,
  icon,
  btn,
  pageHead,
  tabs,
  guard,
  toast,
  confirmDialog,
  input,
  field,
  bytes,
  num,
  dateTime,
  pickFolder,
  progress,
  toggle,
} from '../ui.js';
let tab = 'dups';
export default {
  async mount(root) {
    const l = h('div'),
      D = tabs(
        [
          ['dups', 'Дубликаты по содержимому', 'copy'],
          ['junk', 'Мусор и кэш', 'trash-2'],
          ['empty', 'Пустые папки', 'folder-x'],
        ],
        tab,
        (M) => {
          tab = M;
          s();
        }
      );
    clear(
      root,
      pageHead(
        'scan-search',
        'Глубокий сканер',
        'Находит одинаковые файлы по хэшу содержимого (даже с разными именами), мусор, кэш и пустые папки',
        []
      ),
      D,
      l
    );
    let parsed = JSON.parse(localStorage.getItem('dup-roots') || '[]'),
      J = null,
      z = null;
    const P = new Set(),
      n = h('div'),
      S = h('div', {
        class: 'col',
      }),
      j = h('div');
    function g() {
      const M = h('div', {
          class: 'col',
        }),
        I = input({
          type: 'number',
          value: localStorage.getItem('dup-min') || 100,
          style: {
            width: '110px',
          },
        }),
        u = input({
          placeholder: 'например: png, jpg, dds, dll (пусто — все)',
          value: localStorage.getItem('dup-ext') || '',
        }),
        q = input({
          value:
            localStorage.getItem('dup-excl') ??
            'node_modules, .git, $RECYCLE.BIN, System Volume Information',
        });
      let y = false;
      const H = () =>
          clear(
            M,
            parsed.length
              ? parsed.map((Q, K) =>
                  h(
                    'div',
                    {
                      class: 'row',
                    },
                    icon('folder', 16),
                    h(
                      'span',
                      {
                        class: 'grow ellipsis small',
                      },
                      Q
                    ),
                    btn('', {
                      icon: 'x',
                      cls: 'sm ghost icon',
                      onClick: () => {
                        parsed.splice(K, 1);
                        c();
                        H();
                      },
                    })
                  )
                )
              : h(
                  'div',
                  {
                    class: 'muted small',
                  },
                  'Добавьте папки или диски для поиска'
                )
          ),
        c = () => localStorage.setItem('dup-roots', JSON.stringify(parsed));
      H();
      clear(
        l,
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
            h('h3', 'Где искать'),
            M,
            h(
              'div',
              {
                class: 'row',
              },
              btn('Добавить папку', {
                icon: 'folder-plus',
                cls: 'sm',
                onClick: async () => {
                  const Q = await pickFolder();
                  Q && !parsed.includes(Q) && (parsed.push(Q), c(), H());
                },
              })
            )
          ),
          h(
            'div',
            {
              class: 'card col',
            },
            h('h3', 'Параметры'),
            h(
              'div',
              {
                class: 'row',
              },
              field('Мин. размер, КБ', I),
              h(
                'label',
                {
                  class: 'row small',
                  style: {
                    marginTop: '18px',
                  },
                },
                toggle(false, (Q) => (y = Q)),
                'Скрытые и системные'
              )
            ),
            field('Только расширения', u),
            field('Пропускать папки', q),
            h(
              'div',
              {
                class: 'row',
              },
              btn('Начать сканирование', {
                icon: 'play',
                cls: 'primary',
                onClick: () =>
                  guard(async () => {
                    if (!parsed.length) throw new Error('Добавьте хотя бы одну папку');
                    localStorage.setItem('dup-min', I.value);
                    localStorage.setItem('dup-ext', u.value);
                    localStorage.setItem('dup-excl', q.value);
                    z = null;
                    P.clear();
                    clear(S);
                    J = await api.post('/dup/start', {
                      roots: parsed,
                      minSize: (+I.value || 0) * 1024,
                      hidden: y,
                      extensions: u.value.split(/[,\s]+/).filter(Boolean),
                      excludeDirs: q.value
                        .split(',')
                        .map((Q) => Q.trim())
                        .filter(Boolean),
                    });
                    m(J);
                  }),
              }),
              btn('Остановить', {
                icon: 'square',
                onClick: () => api.post('/dup/cancel'),
              })
            )
          )
        ),
        j,
        n,
        S
      );
      api.get('/dup/status').then((Q) => {
        if (Q) {
          J = Q;
          m(Q);
          if (Q.state === 'done') x();
        }
      });
    }
    function m(M) {
      if (!M || tab !== 'dups') return;
      const I = M.total ? (M.done / M.total) * 100 : 0;
      clear(
        j,
        h(
          'div',
          {
            class: 'card mt col',
          },
          h(
            'div',
            {
              class: 'row',
            },
            M.state === 'running'
              ? h('span', {
                  class: 'spinner',
                })
              : icon(M.state === 'done' ? 'circle-check' : 'circle-alert'),
            h(
              'b',
              M.state === 'running'
                ? M.phase
                : M.state === 'done'
                  ? 'Готово'
                  : M.state === 'cancelled'
                    ? 'Остановлено'
                    : 'Ошибка: ' + M.error
            ),
            h(
              'span',
              {
                class: 'muted small',
              },
              'файлов просмотрено: ' + num(M.files)
            ),
            M.bytes
              ? h(
                  'span',
                  {
                    class: 'muted small',
                  },
                  '· прочитано ' + bytes(M.bytes)
                )
              : null
          ),
          M.state === 'running' ? progress(M.phase === 'Сбор файлов' ? 0 : I) : null,
          M.current
            ? h(
                'div',
                {
                  class: 'tiny muted ellipsis',
                },
                M.current
              )
            : null
        )
      );
    }
    async function x() {
      z = await api.get('/dup/results?limit=500');
      X();
    }
    function X() {
      if (!z || tab !== 'dups') return;
      const M = z.groups
        .flatMap((I) => I.files.filter((u) => P.has(u.path)).map(() => I.size))
        .reduce((I, u) => I + u, 0);
      clear(
        S,
        h(
          'div',
          {
            class: 'card row mt',
          },
          icon('copy'),
          h('b', 'Групп дубликатов: ' + num(z.total)),
          h(
            'span',
            {
              class: 'dim',
            },
            'можно освободить ' + bytes(z.wasted)
          ),
          h('div', {
            class: 'grow',
          }),
          btn('Отметить все копии, кроме самой старой', {
            cls: 'sm',
            onClick: () => F('oldest'),
          }),
          btn('…кроме самой новой', {
            cls: 'sm',
            onClick: () => F('newest'),
          }),
          btn('Снять отметки', {
            cls: 'sm ghost',
            onClick: () => {
              P.clear();
              X();
            },
          }),
          btn('В корзину (' + P.size + ', ' + bytes(M) + ')', {
            icon: 'trash-2',
            cls: 'sm danger',
            disabled: !P.size,
            onClick: U,
          })
        ),
        z.groups.map((I) =>
          h(
            'div',
            {
              class: 'card tight dup-group',
            },
            h(
              'div',
              {
                class: 'row small',
              },
              h('b', bytes(I.size)),
              h(
                'span',
                {
                  class: 'muted',
                },
                '× ' + I.files.length + ' копий · лишнее ' + bytes(I.wasted)
              ),
              h('div', {
                class: 'grow',
              }),
              h(
                'span',
                {
                  class: 'tiny muted mono',
                },
                I.hash.slice(0, 16)
              )
            ),
            I.files.map((u) =>
              h(
                'label',
                {
                  class: ['dup-file', P.has(u.path) && 'marked'],
                },
                h('input', {
                  type: 'checkbox',
                  checked: P.has(u.path),
                  onChange: (q) => {
                    q.target.checked ? P.add(u.path) : P.delete(u.path);
                    X();
                  },
                }),
                h(
                  'span',
                  {
                    class: 'grow ellipsis small mono',
                    title: u.path,
                  },
                  u.path
                ),
                h(
                  'span',
                  {
                    class: 'tiny muted nowrap',
                  },
                  dateTime(u.modified)
                ),
                btn('', {
                  icon: 'folder-search',
                  cls: 'sm ghost icon',
                  title: 'Показать в папке',
                  onClick: (event) => {
                    event.preventDefault();
                    window.omni.invoke('shell:show', u.path);
                  },
                })
              )
            )
          )
        ),
        z.total > z.groups.length
          ? h(
              'div',
              {
                class: 'muted small',
              },
              'Показаны первые ' + z.groups.length + ' групп'
            )
          : null
      );
    }
    function F(M) {
      P.clear();
      for (const I of z.groups) {
        const u = [...I.files].sort((left, right) => new Date(left.modified) - new Date(right.modified)),
          q = M === 'oldest' ? u[0] : u.at(-1);
        for (const y of I.files) if (y !== q) P.add(y.path);
      }
      X();
    }
    async function U() {
      for (const M of z.groups)
        if (M.files.every((I) => P.has(I.path)))
          return toast(
            'Осторожно',
            'Отмечены все копии файла ' +
              M.files[0].path.split(/[\\/]/).pop() +
              ' — оставьте хотя бы одну.',
            'warning'
          );
      if (
        !(await confirmDialog('Переместить в корзину ' + P.size + ' файлов?', {
          ok: 'В корзину',
        }))
      )
        return;
      await guard(async () => {
        await api.post('/dup/delete', {
          paths: [...P],
        });
        P.clear();
        await x();
      }, 'Перемещено в корзину');
    }
    async function f() {
      clear(
        l,
        h(
          'div',
          {
            class: 'empty',
          },
          h('span', {
            class: 'spinner',
          }),
          'Оцениваю мусор…'
        )
      );
      const M = await api.get('/junk/scan').catch((error) => {
          toast('Ошибка', error.message, 'error');
          return [];
        }),
        I = new Set(
          M.filter((y) => ['temp', 'thumbs', 'dumps', 'browsers'].includes(y.id) && y.size > 0).map(
            (y) => y.id
          )
        ),
        u = h('b'),
        q = () => (u.textContent = bytes(M.filter((y) => I.has(y.id)).reduce((y, H) => y + H.size, 0)));
      clear(
        l,
        h(
          'div',
          {
            class: 'col',
          },
          M.map((y) =>
            h(
              'label',
              {
                class: 'card tight row junk-row',
              },
              h('input', {
                type: 'checkbox',
                checked: I.has(y.id),
                onChange: (H) => {
                  H.target.checked ? I.add(y.id) : I.delete(y.id);
                  q();
                },
              }),
              h(
                'div',
                {
                  class: 'grow',
                },
                h('b', y.name),
                h(
                  'div',
                  {
                    class: 'small muted',
                  },
                  y.description
                )
              ),
              h(
                'div',
                {
                  style: {
                    textAlign: 'right',
                  },
                },
                h('b', bytes(y.size)),
                h(
                  'div',
                  {
                    class: 'tiny muted',
                  },
                  num(y.count) + ' файлов'
                )
              ),
              y.paths?.[0]
                ? btn('', {
                    icon: 'folder-open',
                    cls: 'sm ghost icon',
                    title: 'Открыть',
                    onClick: (event) => {
                      event.preventDefault();
                      window.omni.invoke('shell:open', y.paths[0]);
                    },
                  })
                : null
            )
          )
        ),
        h(
          'div',
          {
            class: 'row mt',
          },
          'Выбрано:',
          u,
          h('div', {
            class: 'grow',
          }),
          btn('Пересканировать', {
            icon: 'refresh-cw',
            onClick: f,
          }),
          btn('Очистить выбранное', {
            icon: 'sparkles',
            cls: 'primary',
            onClick: async () => {
              if (!I.size) return;
              if (
                !(await confirmDialog(
                  'Удалить выбранные категории мусора? Кэш и временные файлы удаляются без корзины. Закройте браузеры перед очисткой их кэша.',
                  {
                    ok: 'Очистить',
                    danger: true,
                  }
                ))
              )
                return;
              const y = await guard(() =>
                api.post('/junk/clean', {
                  ids: [...I],
                })
              );
              y &&
                (toast(
                  'Очищено',
                  'Освобождено ' +
                    bytes(y.freed) +
                    ', файлов: ' +
                    num(y.deleted) +
                    (y.failed ? ', занятых пропущено: ' + num(y.failed) : ''),
                  'success'
                ),
                f());
            },
          })
        ),
        h(
          'div',
          {
            class: 'banner mt',
          },
          icon('info'),
          'Некоторые файлы заняты запущенными программами — они будут пропущены. Кэш обновлений Windows требует запуска от имени администратора.'
        )
      );
      q();
    }
    function i() {
      const M = h('div', {
        class: 'col',
      });
      clear(
        l,
        h(
          'div',
          {
            class: 'card col',
          },
          h(
            'div',
            {
              class: 'row',
            },
            btn('Выбрать папку для поиска', {
              icon: 'folder-search',
              cls: 'primary',
              onClick: async () => {
                const I = await pickFolder();
                if (!I) return;
                clear(
                  M,
                  h('span', {
                    class: 'spinner',
                  })
                );
                const u = await guard(() =>
                  api.get(
                    '/junk/empty?' +
                      qs({
                        path: I,
                      })
                  )
                );
                if (!u) return clear(M);
                clear(
                  M,
                  u.length
                    ? [
                        h(
                          'div',
                          {
                            class: 'row',
                          },
                          h('b', 'Пустых папок: ' + u.length),
                          h('div', {
                            class: 'grow',
                          }),
                          btn('Удалить все в корзину', {
                            icon: 'trash-2',
                            cls: 'danger',
                            onClick: async () => {
                              if (
                                await confirmDialog(
                                  'Переместить ' + u.length + ' пустых папок в корзину?'
                                )
                              )
                                guard(async () => {
                                  await api.post('/fs/delete', {
                                    paths: u,
                                  });
                                  clear(
                                    M,
                                    h(
                                      'div',
                                      {
                                        class: 'muted',
                                      },
                                      'Готово'
                                    )
                                  );
                                }, 'Удалено');
                            },
                          })
                        ),
                        h(
                          'div',
                          {
                            class: 'list',
                          },
                          u.slice(0, 1000).map((q) =>
                            h(
                              'div',
                              {
                                class: 'item small mono',
                              },
                              icon('folder-x'),
                              q
                            )
                          )
                        ),
                      ]
                    : h(
                        'div',
                        {
                          class: 'muted',
                        },
                        'Пустых папок не найдено'
                      )
                );
              },
            })
          ),
          M
        )
      );
    }
    function s() {
      if (tab === 'dups') g();
      else {
        if (tab === 'junk') f();
        else i();
      }
    }
    api.on('scan.progress', (M) => {
      if (M.kind !== 'duplicates') return;
      J = M;
      m(M);
      if (M.state === 'done') x();
    });
    s();
  },
};
