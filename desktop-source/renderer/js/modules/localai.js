import { api, settings } from '../api.js';
import {
  h,
  clear,
  icon,
  btn,
  pageHead,
  guard,
  toast,
  confirmDialog,
  bytes,
  input,
  toggle,
  pickFolder,
} from '../ui.js';
const LEVEL = {
    fast: {
      cls: 'ok',
      label: 'Пойдёт быстро',
      ic: 'zap',
    },
    slow: {
      cls: 'warn',
      label: 'Медленно, возможны лаги',
      ic: 'turtle',
    },
    heavy: {
      cls: 'danger',
      label: 'Не потянет',
      ic: 'alert-octagon',
    },
  },
  gb = (o) =>
    o.toLocaleString('ru-RU', {
      maximumFractionDigits: 1,
    }) + ' ГБ';
export default {
  async mount(root) {
    let l = null;
    const D = new Map(),
      W = h('div', {
        class: 'col',
      });
    clear(
      root,
      pageHead(
        'cpu',
        'Локальные нейросети',
        'Модели работают на вашем компьютере: без интернета и без ключей. OmniSliv подскажет, что потянет ваш ПК.'
      ),
      W
    );
    async function J() {
      l = await guard(() => api.get('/localai'));
      for (const m of l?.pulls || []) D.set(m.name, m);
      j();
    }
    const z = (m) => {
      const x = LEVEL[m] || LEVEL.slow;
      return h(
        'span',
        {
          class: ['badge', x.cls],
        },
        icon(x.ic, 12),
        x.label
      );
    };
    async function P(m) {
      await settings.patch({
        ai: {
          provider: 'ollama',
          providers: {
            ollama: {
              model: m,
            },
          },
        },
      });
      l.current = m;
      toast('Модель выбрана', 'ИИ-ассистент теперь отвечает моделью ' + m, 'success');
      j();
    }
    async function n(x) {
      if (x.level !== 'fast') {
        const F = await confirmDialog(
          x.level === 'heavy'
            ? x.name +
                ' слишком тяжёлая для этого компьютера (' +
                x.rating.toLowerCase() +
                '). Ответы будут идти очень долго, а компьютер может зависать, пока модель работает. Всё равно скачать ' +
                gb(x.sizeGb) +
                '?'
            : x.name +
                ': ' +
                x.rating.toLowerCase() +
                '. Пока модель отвечает, игры и другие программы могут подтормаживать. Скачать ' +
                gb(x.sizeGb) +
                '?',
          {
            title: x.level === 'heavy' ? 'Модель не для этого ПК' : 'Возможны лаги',
            ok: 'Скачать',
            danger: x.level === 'heavy',
          }
        );
        if (!F) return;
      }
      const X = await guard(() =>
        api.post('/localai/pull', {
          name: x.id,
        })
      );
      X && (D.set(X.name, X), j());
    }
    function S(m) {
      const x = D.get(m);
      if (!x || (x.finished && !x.error)) return null;
      if (x.error)
        return h(
          'div',
          {
            class: 'tiny',
            style: {
              color: 'var(--danger)',
            },
          },
          x.error
        );
      const X = x.total ? Math.round((x.done / x.total) * 100) : 0;
      return h(
        'div',
        {
          class: 'col',
          style: {
            gap: '4px',
          },
        },
        h(
          'div',
          {
            class: 'progress',
          },
          h('i', {
            style: {
              width: Math.max(2, X) + '%',
            },
          })
        ),
        h(
          'div',
          {
            class: 'row tiny muted',
          },
          h(
            'span',
            {
              class: 'grow',
            },
            '' + x.status + (x.total ? ' ' + bytes(x.done) + ' из ' + bytes(x.total) : '')
          ),
          btn('Остановить', {
            cls: 'sm ghost',
            onClick: () =>
              api.post('/localai/pull/cancel', {
                name: m,
              }),
          })
        )
      );
    }
    function j() {
      if (!l)
        return clear(
          W,
          h(
            'div',
            {
              class: 'row muted',
            },
            h('span', {
              class: 'spinner sm',
            }),
            'Проверяю компьютер и Ollama…'
          )
        );
      const hardware = l.hardware,
        ollama = l.ollama,
        X = h(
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
            'Ваш компьютер'
          ),
          h(
            'div',
            {
              class: 'row wrap',
              style: {
                gap: '18px',
              },
            },
            h(
              'div',
              h(
                'div',
                {
                  class: 'tiny muted',
                },
                'Видеокарта'
              ),
              h('b', hardware.gpu || 'не найдена'),
              hardware.vramGb
                ? h(
                    'span',
                    {
                      class: 'muted',
                    },
                    ' · ' + gb(hardware.vramGb)
                  )
                : null
            ),
            h(
              'div',
              h(
                'div',
                {
                  class: 'tiny muted',
                },
                'Оперативная память'
              ),
              h('b', gb(hardware.ramGb)),
              h(
                'span',
                {
                  class: 'muted',
                },
                ' · свободно ' + gb(hardware.freeRamGb)
              )
            ),
            h(
              'div',
              h(
                'div',
                {
                  class: 'tiny muted',
                },
                'Процессор'
              ),
              h('b', hardware.cores + ' потоков')
            )
          ),
          h(
            'div',
            {
              class: 'tiny muted',
            },
            'Быстрее всего модели работают целиком в видеопамяти. Если модель не помещается — часть уходит на процессор: ответы медленнее, игры и программы могут подлагивать.'
          )
        );
      let F;
      if (!ollama.installed) {
        const installing = l.installing;
        F = h(
          'div',
          {
            class: 'card col',
          },
          h(
            'div',
            {
              class: 'row',
            },
            icon('download', 18),
            h(
              'h3',
              {
                class: 'grow',
                style: {
                  margin: 0,
                },
              },
              'Нужна Ollama'
            )
          ),
          h(
            'div',
            {
              class: 'small muted',
            },
            'Ollama — бесплатная программа, которая запускает нейросети на компьютере. OmniSliv скачает её с ollama.com, проверит подпись и установит (права администратора не нужны).'
          ),
          installing && !installing.finished
            ? h(
                'div',
                {
                  class: 'col',
                  style: {
                    gap: '4px',
                  },
                },
                h(
                  'div',
                  {
                    class: 'progress',
                  },
                  h('i', {
                    style: {
                      width:
                        (installing.total
                          ? Math.max(2, Math.round((installing.done / installing.total) * 100))
                          : 2) + '%',
                    },
                  })
                ),
                h(
                  'div',
                  {
                    class: 'tiny muted',
                  },
                  installing.status,
                  installing.total ? ' ' + bytes(installing.done) + ' из ' + bytes(installing.total) : ''
                )
              )
            : btn('Установить Ollama', {
                icon: 'download',
                cls: 'primary',
                onClick: () =>
                  guard(async () => {
                    l.installing = await api.post('/localai/install-ollama');
                    j();
                  }),
              }),
          installing?.error
            ? h(
                'div',
                {
                  class: 'tiny',
                  style: {
                    color: 'var(--danger)',
                  },
                },
                installing.error
              )
            : null
        );
      } else
        F = h(
          'div',
          {
            class: 'card col',
          },
          h(
            'div',
            {
              class: 'row',
            },
            h('span', {
              class: ollama.running ? 'dot-live' : 'cb-dot-off',
            }),
            h(
              'b',
              {
                class: 'grow',
              },
              ollama.running ? 'Ollama работает' : 'Ollama не запускается'
            ),
            h(
              'span',
              {
                class: 'tiny muted mono',
              },
              ollama.baseUrl
            )
          ),
          !ollama.running
            ? h(
                'div',
                {
                  class: 'small muted',
                },
                'OmniSliv пытался запустить её сам. Запустите Ollama из меню «Пуск» или проверьте адрес в настройках ИИ.'
              )
            : null
        );
      const U = l.installedModels || [],
        i = h(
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
            'Скачанные модели (' + U.length + ')'
          ),
          U.length
            ? h(
                'div',
                {
                  class: 'list',
                },
                U.map((Q) =>
                  h(
                    'div',
                    {
                      class: 'item',
                    },
                    icon(Q.name === l.current ? 'circle-check' : 'box', 18),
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
                          class: 'ellipsis',
                        },
                        h('b', Q.title || Q.name),
                        Q.name === l.current
                          ? h(
                              'span',
                              {
                                class: 'muted',
                              },
                              ' · выбрана в ассистенте'
                            )
                          : null
                      ),
                      h(
                        'div',
                        {
                          class: 'tiny muted ellipsis',
                        },
                        [
                          Q.title ? Q.name : null,
                          bytes(Q.size),
                          Q.tools ? 'умеет управлять ПК и OmniSliv' : 'только разговор',
                        ]
                          .filter(Boolean)
                          .join(' · ')
                      )
                    ),
                    z(Q.level),
                    Q.name !== l.current
                      ? btn('Выбрать', {
                          cls: 'sm',
                          onClick: () => P(Q.name),
                        })
                      : null,
                    btn('', {
                      cls: 'sm ghost danger',
                      icon: 'trash-2',
                      title: 'Удалить с диска',
                      onClick: async () => {
                        if (
                          !(await confirmDialog(
                            'Удалить ' + Q.name + ' (' + bytes(Q.size) + ') с диска?',
                            {
                              ok: 'Удалить',
                              danger: true,
                            }
                          ))
                        )
                          return;
                        await guard(() =>
                          api.post('/localai/delete', {
                            name: Q.name,
                          })
                        );
                        J();
                      },
                    })
                  )
                )
              )
            : h(
                'div',
                {
                  class: 'small muted',
                },
                'Пока ни одной. Выберите модель ниже — зелёные пойдут на вашем компьютере быстро.'
              )
        ),
        s = input({
          placeholder: 'Любая модель из ollama.com/library, например qwen2.5:14b',
        }),
        M = h(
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
            'Скачать модель'
          ),
          h(
            'div',
            {
              class: 'tiny muted',
            },
            '«Умеет управлять» — модель может пользоваться инструментами ассистента (открыть программу, громкость, заметки и т.д.). Остальные — только разговор.'
          ),
          h(
            'div',
            {
              class: 'list',
            },
            l.catalog.map((Q) =>
              h(
                'div',
                {
                  class: 'col',
                  style: {
                    gap: '4px',
                    padding: '8px 6px',
                    borderBottom: '1px solid var(--border)',
                  },
                },
                h(
                  'div',
                  {
                    class: 'row',
                  },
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
                      h('b', Q.name),
                      h(
                        'span',
                        {
                          class: 'muted',
                        },
                        ' · ' + gb(Q.sizeGb)
                      ),
                      Q.tools
                        ? h(
                            'span',
                            {
                              class: 'badge',
                              style: {
                                marginLeft: '6px',
                              },
                            },
                            icon('wrench', 12),
                            'умеет управлять'
                          )
                        : null
                    ),
                    h(
                      'div',
                      {
                        class: 'tiny muted',
                      },
                      Q.about
                    ),
                    h(
                      'div',
                      {
                        class: 'tiny',
                        style: {
                          color:
                            Q.level === 'fast'
                              ? 'var(--success)'
                              : Q.level === 'slow'
                                ? 'var(--warning)'
                                : 'var(--danger)',
                        },
                      },
                      Q.rating
                    )
                  ),
                  z(Q.level),
                  Q.installed
                    ? Q.id === l.current
                      ? h(
                          'span',
                          {
                            class: 'tiny muted',
                          },
                          'выбрана'
                        )
                      : btn('Выбрать', {
                          cls: 'sm',
                          onClick: () => P(Q.id),
                        })
                    : D.get(Q.id) && !D.get(Q.id).finished
                      ? null
                      : btn('Скачать', {
                          cls: ['sm', Q.level === 'fast' ? 'primary' : ''].join(' '),
                          icon: 'download',
                          disabled: !ollama.running,
                          onClick: () => n(Q),
                        })
                ),
                S(Q.id)
              )
            )
          ),
          h(
            'div',
            {
              class: 'row',
            },
            s,
            btn('Скачать', {
              cls: 'sm',
              icon: 'download',
              disabled: !ollama.running,
              onClick: () => {
                const Q = s.value.trim();
                if (Q)
                  n({
                    id: Q,
                    name: Q,
                    sizeGb: 0,
                    level: 'fast',
                  });
              },
            })
          ),
          [...D.values()]
            .filter((Q) => !l.catalog.some((r) => r.id === Q.name))
            .map((Q) =>
              h(
                'div',
                {
                  class: 'col',
                },
                h(
                  'b',
                  {
                    class: 'small',
                  },
                  Q.name
                ),
                S(Q.name)
              )
            )
        ),
        I = settings.get()?.ai?.tools?.enabled !== false,
        u = h(
          'div',
          {
            class: 'card col',
          },
          h(
            'div',
            {
              class: 'row',
            },
            icon('wrench', 18),
            h(
              'h3',
              {
                class: 'grow',
                style: {
                  margin: 0,
                },
              },
              'Управление компьютером'
            ),
            toggle(I, async (Q) => {
              await settings.patch({
                ai: {
                  tools: {
                    enabled: Q,
                  },
                },
              });
              j();
            })
          ),
          h(
            'div',
            {
              class: 'small muted',
            },
            'Модели с пометкой «умеет управлять» в ИИ-ассистенте могут по вашей просьбе: открыть программу или сайт, поменять громкость, переключить трек, открыть раздел OmniSliv, создать и найти заметку, поставить напоминание, скопировать текст.'
          ),
          h(
            'div',
            {
              class: 'small muted',
            },
            'Закрыть программу, заблокировать, усыпить или выключить компьютер — только после вашего «Разрешить» в чате. Команды из файлов и страниц модель выполнять не должна — только ваши просьбы.'
          )
        ),
        q = l.folder || {},
        y = (Q) =>
          !Q
            ? null
            : Q === 'importing'
              ? 'импортирую…'
              : Q.startsWith('done:')
                ? 'готово: ' + Q.slice(5)
                : Q.startsWith('error:')
                  ? 'ошибка: ' + Q.slice(6)
                  : Q,
        H = h(
          'div',
          {
            class: 'card col',
          },
          h(
            'div',
            {
              class: 'row',
            },
            icon('folder-open', 18),
            h(
              'h3',
              {
                class: 'grow',
                style: {
                  margin: 0,
                },
              },
              'Папка с моделями'
            )
          ),
          h(
            'div',
            {
              class: 'small mono ellipsis',
              title: q.active,
            },
            q.dir || q.defaultDir || ''
          ),
          h(
            'div',
            {
              class: 'tiny muted',
            },
            q.kind === 'ollama'
              ? 'Своя папка Ollama — модели из неё видны выше.'
              : q.kind === 'gguf'
                ? 'В папке файлы .gguf (LM Studio, Hugging Face). Чтобы ими пользоваться, импортируйте их в Ollama (файл копируется к моделям Ollama).'
                : q.kind === 'empty'
                  ? 'В этой папке нет моделей Ollama и файлов .gguf.'
                  : 'Стандартная папка Ollama. Если модели лежат в другом месте — выберите папку.'
          ),
          h(
            'div',
            {
              class: 'row',
            },
            btn('Выбрать папку', {
              cls: 'sm',
              icon: 'folder-search',
              onClick: async () => {
                const Q = await pickFolder('Папка с моделями (Ollama или .gguf)');
                if (!Q) return;
                toast('Папка с моделями', 'Перезапускаю Ollama с новой папкой…', 'info');
                l =
                  (await guard(() =>
                    api.post('/localai/models-dir', {
                      path: Q,
                    })
                  )) || l;
                j();
              },
            }),
            q.dir
              ? btn('Стандартная', {
                  cls: 'sm ghost',
                  onClick: async () => {
                    l =
                      (await guard(() =>
                        api.post('/localai/models-dir', {
                          path: '',
                        })
                      )) || l;
                    j();
                  },
                })
              : null
          ),
          (q.gguf || []).length
            ? h(
                'div',
                {
                  class: 'list',
                },
                q.gguf.map((Q) =>
                  h(
                    'div',
                    {
                      class: 'item',
                    },
                    icon('file-box', 16),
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
                          class: 'ellipsis small',
                          title: Q.path,
                        },
                        Q.name
                      ),
                      h(
                        'div',
                        {
                          class: 'tiny muted',
                        },
                        [bytes(Q.size), y(Q.state)].filter(Boolean).join(' · ')
                      )
                    ),
                    Q.state === 'importing'
                      ? h('span', {
                          class: 'spinner sm',
                        })
                      : (Q.state || '').startsWith('done:')
                        ? null
                        : btn('Импортировать', {
                            cls: 'sm',
                            icon: 'download',
                            onClick: () =>
                              guard(async () => {
                                await api.post('/localai/import', {
                                  path: Q.path,
                                });
                                J();
                              }),
                          })
                  )
                )
              )
            : null
        );
      clear(
        W,
        h(
          'div',
          {
            class: 'grid c2',
            style: {
              alignItems: 'start',
            },
          },
          h(
            'div',
            {
              class: 'col',
            },
            F,
            X,
            u,
            i,
            H
          ),
          h(
            'div',
            {
              class: 'col',
            },
            M
          )
        )
      );
      window.lucide?.createIcons?.();
    }
    const g = [
      api.on('localai.pull', (m) => {
        D.set(m.name, m);
        if (m.finished) J();
        else j();
      }),
      api.on('localai.changed', () => J()),
      api.on('localai.install', (m) => {
        if (l) {
          l.installing = m;
          if (m.finished) J();
          else j();
        }
      }),
    ];
    j();
    J();
    this.destroy = () => g.forEach((m) => m());
  },
};
