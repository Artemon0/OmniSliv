import { api, qs } from '../api.js';
import {
  h,
  clear,
  icon,
  btn,
  iconBtn,
  guard,
  toast,
  modal,
  field,
  input,
  confirmDialog,
  pickFolder,
  ctxMenu,
  fileIcon,
  relTime,
} from '../ui.js';
import { loadMonaco, monacoTheme, langFor } from '../monaco.js';
const TYPE_ICONS = {
  Rust: 'cog',
  '.NET': 'hash',
  'Node.js': 'hexagon',
  React: 'atom',
  Vue: 'triangle',
  Python: 'snake',
  Go: 'gauge',
  Docker: 'container',
  Electron: 'atom',
  'Next.js': 'triangle',
};
export default {
  async mount(root, { params: params }) {
    let D = [],
      W = [],
      J = [],
      z = null,
      P = 'console',
      n = null;
    const S = new Map(),
      pjListElement = h('div', {
        class: 'pj-list',
      }),
      pjMainElement = h('div', {
        class: 'pj-main',
      });
    clear(
      root,
      h(
        'div',
        {
          class: 'pj',
        },
        h(
          'div',
          {
            class: 'pj-side',
          },
          h(
            'div',
            {
              class: 'row',
              style: {
                padding: '12px',
              },
            },
            h(
              'b',
              {
                class: 'grow',
              },
              'Проекты'
            ),
            iconBtn('folder-plus', 'Добавить проект', () => F(), 'primary')
          ),
          pjListElement
        ),
        pjMainElement
      )
    );
    async function m() {
      [D, J] = await Promise.all([api.store.list('projects'), api.get('/runs')]);
      D.sort(
        (left, right) =>
          (right.pinned ? 1 : 0) - (left.pinned ? 1 : 0) || (right.openedAt || 0) - (left.openedAt || 0)
      );
      X();
      z && ((z = D.find((N) => N.id === z.id) || null), Q());
    }
    const x = (N) => J.filter((k) => k.projectId === N.id && k.running);
    function X() {
      clear(
        pjListElement,
        D.length
          ? D.map((N) =>
              h(
                'div',
                {
                  class: ['pj-item', z?.id === N.id && 'active'],
                  onClick: () => s(N),
                  onContextmenu: (k) =>
                    ctxMenu(k, [
                      {
                        label: N.pinned ? 'Открепить' : 'Закрепить',
                        icon: 'pin',
                        onClick: () =>
                          f(N, {
                            pinned: !N.pinned,
                          }),
                      },
                      {
                        label: 'Открыть в Проводнике',
                        icon: 'folder-open',
                        onClick: () =>
                          api.post('/projects/open', {
                            path: N.path,
                            target: 'explorer',
                          }),
                      },
                      {
                        label: 'Терминал',
                        icon: 'terminal',
                        onClick: () =>
                          api.post('/projects/open', {
                            path: N.path,
                            target: 'terminal',
                          }),
                      },
                      {
                        label: 'Пересканировать команды',
                        icon: 'refresh-cw',
                        onClick: () => U(N),
                      },
                      '-',
                      {
                        label: 'Убрать из списка',
                        icon: 'x',
                        danger: true,
                        onClick: () => i(N),
                      },
                    ]),
                },
                h(
                  'div',
                  {
                    class: 'icon-tile',
                    style: {
                      width: '32px',
                      height: '32px',
                      background: (N.color || '#7c5cff') + '22',
                      color: N.color || 'var(--accent)',
                    },
                  },
                  icon(TYPE_ICONS[N.type] || 'folder-code', 16)
                ),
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
                    },
                    h(
                      'b',
                      {
                        class: 'ellipsis',
                      },
                      N.name
                    ),
                    N.pinned ? icon('pin', 12) : null
                  ),
                  h(
                    'div',
                    {
                      class: 'tiny muted ellipsis',
                    },
                    N.type
                  )
                ),
                x(N).length
                  ? h('span', {
                      class: 'pj-live',
                      title: 'Запущено',
                    })
                  : null
              )
            )
          : h(
              'div',
              {
                class: 'empty small',
              },
              icon('folder-git-2'),
              'Добавьте папку проекта',
              btn('Добавить', {
                cls: 'sm primary',
                onClick: () => F(),
              })
            )
      );
    }
    async function F(N) {
      N ||= await pickFolder('Папка проекта');
      if (!N) return;
      const k = D.find((b) => b.path.toLowerCase() === N.toLowerCase());
      if (k) return s(k);
      const B = await guard(() =>
        api.post('/projects/detect', {
          path: N,
        })
      );
      if (!B) return;
      const e = await guard(() =>
        api.store.put('projects', {
          name: B.name,
          path: B.path,
          type: B.type,
          types: B.types,
          commands: B.commands,
          color: '#7c5cff',
          pinned: false,
          openedAt: Date.now(),
        })
      );
      if (!e) return;
      D.unshift(e);
      toast(
        'Проект добавлен',
        B.name + ' · ' + B.types.join(', ') + ' · команд: ' + B.commands.length,
        'success'
      );
      s(e);
    }
    async function U(N) {
      const k = await guard(() =>
        api.post('/projects/detect', {
          path: N.path,
        })
      );
      k &&
        (await f(N, {
          type: k.type,
          types: k.types,
          commands: k.commands,
        }),
        toast('Обновлено', 'Команд: ' + k.commands.length, 'success'));
    }
    async function f(N, k) {
      const B = await guard(() => api.store.patch('projects', N.id, k));
      if (B) {
        Object.assign(N, B);
        X();
        if (z?.id === N.id) Q();
      }
    }
    async function i(N) {
      if (!(await confirmDialog('Убрать «' + N.name + '» из списка? Файлы проекта не удаляются.')))
        return;
      await api.store.del('projects', N.id);
      if (z?.id === N.id) z = null;
      m();
      Q();
    }
    function s(N) {
      z = N;
      n = x(N)[0]?.id || J.find((k) => k.projectId === N.id)?.id || null;
      api.store
        .patch('projects', N.id, {
          openedAt: Date.now(),
        })
        .catch(() => {});
      X();
      Q();
    }
    const element = h('span', {
        class: 'small muted',
      }),
      pjTermElement = h('div', {
        class: 'term pj-term',
      }),
      pjRuntabsElement = h('div', {
        class: 'row wrap pj-runtabs',
      }),
      pjFilesElement = h('div', {
        class: 'pj-files',
      });
    let y = null,
      H = null,
      c = null;
    function Q() {
      if (!z)
        return clear(
          pjMainElement,
          h(
            'div',
            {
              class: 'empty',
              style: {
                height: '100%',
              },
            },
            icon('folder-git-2'),
            h('b', 'Режим разработки'),
            h(
              'div',
              {
                style: {
                  maxWidth: '520px',
                },
              },
              'Добавьте папку — OmniDesk определит стек (Node, Rust, .NET, Java, Go, Python, Docker…), предложит команды запуска, покажет git-статус и откроет проект в установленной IDE: IntelliJ IDEA, RustRover, WebStorm, VS Code и других.'
            ),
            btn('Добавить проект', {
              icon: 'folder-plus',
              cls: 'primary',
              onClick: () => F(),
            })
          )
        );
      const N = z,
        k = W.slice(0, 6).map((e) =>
          btn(e.name.replace(/ \(.+\)$/, ''), {
            cls: 'sm',
            icon: 'app-window',
            title: e.exe,
            onClick: () =>
              guard(() =>
                api.post('/projects/open', {
                  path: N.path,
                  target: e.id,
                })
              ),
          })
        ),
        B = (N.commands || []).map((e) => {
          const b = J.find((T) => T.projectId === N.id && T.command === e.name && T.running);
          return h(
            'div',
            {
              class: ['pj-cmd', b && 'running'],
            },
            h(
              'div',
              {
                class: 'grow',
                style: {
                  minWidth: 0,
                },
              },
              h('b', e.name),
              h(
                'div',
                {
                  class: 'tiny muted mono ellipsis',
                },
                e.cmd
              )
            ),
            b
              ? btn('Стоп', {
                  icon: 'square',
                  cls: 'sm danger',
                  onClick: () => api.post('/runs/' + b.id + '/stop'),
                })
              : btn('', {
                  icon: 'play',
                  cls: 'sm icon primary',
                  title: 'Запустить',
                  onClick: () => t(e.name),
                })
          );
        });
      clear(
        pjMainElement,
        h(
          'div',
          {
            class: 'pj-head',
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
              'h2',
              {
                style: {
                  margin: 0,
                },
              },
              N.name
            ),
            h(
              'div',
              {
                class: 'row small muted',
              },
              h(
                'span',
                {
                  class: 'mono ellipsis',
                },
                N.path
              ),
              element
            )
          ),
          h(
            'div',
            {
              class: 'row wrap',
            },
            k,
            iconBtn('terminal', 'Терминал', () =>
              api.post('/projects/open', {
                path: N.path,
                target: 'terminal',
              })
            ),
            iconBtn('folder-open', 'Проводник', () =>
              api.post('/projects/open', {
                path: N.path,
                target: 'explorer',
              })
            ),
            iconBtn('settings-2', 'Настроить команды', () => v(N))
          )
        ),
        h(
          'div',
          {
            class: 'pj-body',
          },
          h(
            'div',
            {
              class: 'pj-cmds',
            },
            h(
              'div',
              {
                class: 'row between',
              },
              h(
                'h3',
                {
                  style: {
                    margin: 0,
                  },
                },
                'Команды'
              ),
              btn('', {
                icon: 'plus',
                cls: 'sm ghost icon',
                title: 'Добавить',
                onClick: () => v(N),
              })
            ),
            B.length
              ? B
              : h(
                  'div',
                  {
                    class: 'muted small',
                  },
                  'Команды не найдены — добавьте свои'
                ),
            h(
              'div',
              {
                class: 'tiny muted mt-s',
              },
              'Stack: ',
              (N.types || [N.type]).join(', ')
            )
          ),
          h(
            'div',
            {
              class: 'pj-work',
            },
            h(
              'div',
              {
                class: 'toolbar',
              },
              h(
                'div',
                {
                  class: 'seg',
                },
                h(
                  'button',
                  {
                    class: P === 'console' ? 'active' : '',
                    onClick: () => {
                      P = 'console';
                      Q();
                    },
                  },
                  'Консоль'
                ),
                h(
                  'button',
                  {
                    class: P === 'files' ? 'active' : '',
                    onClick: () => {
                      P = 'files';
                      Q();
                    },
                  },
                  'Файлы и редактор'
                )
              ),
              P === 'console'
                ? pjRuntabsElement
                : h(
                    'span',
                    {
                      class: 'small muted ellipsis',
                    },
                    c || 'Выберите файл слева'
                  )
            ),
            P === 'console' ? r() : V()
          )
        )
      );
      api
        .get(
          '/projects/git?' +
            qs({
              path: N.path,
            })
        )
        .then((e) => {
          if (!e.repo) return (element.textContent = '');
          element.replaceChildren(
            icon('git-branch', 12),
            ' ' +
              (e.branch || '') +
              ' · ' +
              (e.changes ? e.changes + ' изменений' : 'чисто') +
              (e.lastCommit ? ' · «' + e.lastCommit + '» ' + e.lastCommitWhen : '')
          );
        })
        .catch(() => {});
      K();
    }
    function r() {
      const N = input({
        placeholder: 'Ввод в процесс (stdin) или команда для запуска в папке проекта…',
        cls: 'mono',
        onEnter: async (k) => {
          if (!k.trim()) return;
          const B = J.find((e) => e.id === n);
          if (B?.running)
            await guard(() =>
              api.post('/runs/' + B.id + '/input', {
                text: k,
              })
            );
          else {
            const e = await guard(() =>
              api.post('/runs/adhoc', {
                cmd: k,
                cwd: z.path,
                name: k.split(' ')[0],
              })
            );
            e && (S.set(e.id, []), (n = e.id), await A());
          }
          N.value = '';
        },
      });
      return h(
        'div',
        {
          class: 'pj-console',
        },
        pjTermElement,
        h(
          'div',
          {
            class: 'row',
            style: {
              padding: '8px',
            },
          },
          icon('chevron-right', 16),
          N
        )
      );
    }
    function K() {
      if (!z) return;
      const N = J.filter((k) => k.projectId === z.id || (k.projectId === '' && k.cwd === z.path));
      clear(
        pjRuntabsElement,
        N.slice(0, 8).map((k) =>
          h(
            'span',
            {
              class: ['chip', n === k.id && 'active'],
              onClick: () => {
                n = k.id;
                Z();
                K();
              },
            },
            h('span', {
              class: 'color-dot',
              style: {
                background: k.running ? 'var(--ok)' : k.exitCode ? 'var(--danger)' : 'var(--text-3)',
              },
            }),
            k.command,
            !k.running
              ? h(
                  'span',
                  {
                    title: 'Убрать',
                    onClick: (event) => {
                      event.stopPropagation();
                      api.del('/runs/' + k.id).then(A);
                    },
                  },
                  icon('x', 11)
                )
              : h(
                  'span',
                  {
                    title: 'Остановить',
                    onClick: (event) => {
                      event.stopPropagation();
                      api.post('/runs/' + k.id + '/stop');
                    },
                  },
                  icon('square', 11)
                )
          )
        )
      );
      Z();
    }
    async function Z() {
      if (!n)
        return clear(
          pjTermElement,
          h(
            'span',
            {
              class: 'muted',
            },
            'Запустите команду — вывод появится здесь.'
          )
        );
      if (!S.has(n)) S.set(n, await api.get('/runs/' + n + '/output').catch(() => []));
      const N = S.get(n);
      pjTermElement.replaceChildren(...N.slice(-3000).map(G));
      pjTermElement.scrollTop = pjTermElement.scrollHeight;
    }
    const Y = /(https?:\/\/(?:localhost|127\.0\.0\.1|0\.0\.0\.0|\[::1\])[^\s'"]*)/g;
    function G(N) {
      const k = h('div', {
          class: N.err ? 'err' : N.system ? 'sys' : '',
        }),
        B = N.line.split(Y);
      B.forEach((e, b) =>
        k.append(
          b % 2
            ? h(
                'a',
                {
                  href: '#',
                  onClick: (event) => {
                    event.preventDefault();
                    window.omni.invoke('shell:external', e.replace('0.0.0.0', 'localhost'));
                  },
                },
                e
              )
            : e
        )
      );
      return k;
    }
    async function t(N) {
      const k = await guard(() =>
        api.post('/projects/' + z.id + '/start', {
          command: N,
        })
      );
      if (!k) return;
      S.set(k.id, []);
      n = k.id;
      P = 'console';
      await A();
      Q();
    }
    async function A() {
      J = await api.get('/runs');
      X();
      K();
    }
    function v(N) {
      const k = (N.commands || []).map((T) => ({
          ...T,
        })),
        B = h('div', {
          class: 'col',
        }),
        e = () =>
          clear(
            B,
            k.map((T, O) =>
              h(
                'div',
                {
                  class: 'row',
                },
                h('input', {
                  class: 'input',
                  style: {
                    width: '140px',
                  },
                  value: T.name,
                  placeholder: 'имя',
                  onInput: (p0) => (T.name = p0.target.value),
                }),
                h('input', {
                  class: 'input grow mono',
                  value: T.cmd,
                  placeholder: 'npm run dev',
                  onInput: (p0) => (T.cmd = p0.target.value),
                }),
                btn('', {
                  icon: 'trash-2',
                  cls: 'sm ghost icon danger',
                  onClick: () => {
                    k.splice(O, 1);
                    e();
                  },
                })
              )
            ),
            btn('Добавить команду', {
              icon: 'plus',
              cls: 'sm',
              onClick: () => {
                k.push({
                  name: '',
                  cmd: '',
                });
                e();
              },
            })
          );
      e();
      const b = input({
        value: N.name,
      });
      modal({
        title: 'Настройки проекта',
        icon: 'settings-2',
        wide: true,
        body: [
          field('Название', b),
          field('Команды запуска', B, 'Выполняются через cmd в папке проекта'),
        ],
        actions: [
          {
            label: 'Отмена',
          },
          {
            label: 'Сохранить',
            primary: true,
            onClick: () =>
              f(N, {
                name: b.value,
                commands: k.filter((T) => T.name && T.cmd),
              }),
          },
        ],
      });
    }
    function V() {
      H ||= h('div', {
        class: 'pj-editor',
      });
      const pjFilesplitElement = h(
        'div',
        {
          class: 'pj-filesplit',
        },
        pjFilesElement,
        H
      );
      C();
      L();
      return pjFilesplitElement;
    }
    const a = new Set(),
      d = new Set([
        'node_modules',
        '.git',
        'bin',
        'obj',
        'target',
        'dist',
        'build',
        '.idea',
        '.vs',
        '.next',
        '__pycache__',
        '.venv',
        'venv',
      ]);
    async function C() {
      const N = z,
        k = async (e, b) => {
          const T = await api
              .get(
                '/fs/list?' +
                  qs({
                    path: e,
                  })
              )
              .catch(() => ({
                items: [],
              })),
            O = T.items
              .filter((p1) => !(p1.isDir && d.has(p1.name)))
              .sort((p1, p2) =>
                p1.isDir !== p2.isDir ? (p1.isDir ? -1 : 1) : p1.name.localeCompare(p2.name)
              ),
            p0 = [];
          for (const p1 of O) {
            const p2 = h(
              'div',
              {
                class: ['pj-node', c === p1.path && 'active'],
                style: {
                  paddingLeft: 8 + b * 14 + 'px',
                },
                onClick: async () => {
                  if (p1.isDir) (a.has(p1.path) ? a.delete(p1.path) : a.add(p1.path), C());
                  else w(p1.path);
                },
              },
              p1.isDir
                ? icon(a.has(p1.path) ? 'chevron-down' : 'chevron-right', 13)
                : h('span', {
                    style: {
                      width: '13px',
                    },
                  }),
              fileIcon(p1),
              h(
                'span',
                {
                  class: 'ellipsis',
                },
                p1.name
              )
            );
            p0.push(p2);
            if (p1.isDir && a.has(p1.path)) p0.push(...(await k(p1.path, b + 1)));
          }
          return p0;
        },
        B = await k(N.path, 0);
      if (z !== N) return;
      clear(pjFilesElement, B);
    }
    async function L() {
      if (y) return y;
      const N = await loadMonaco();
      y = N.editor.create(H, {
        theme: monacoTheme(),
        automaticLayout: true,
        fontFamily: 'Cascadia Code, Consolas, monospace',
        fontSize: 13,
        minimap: {
          enabled: false,
        },
        scrollBeyondLastLine: false,
        value: '// Выберите файл в дереве слева',
      });
      y.addCommand(N.KeyMod.CtrlCmd | N.KeyCode.KeyS, R);
      return y;
    }
    async function w(N) {
      const k = await guard(() =>
        api.get(
          '/fs/read?' +
            qs({
              path: N,
            })
        )
      );
      if (!k) return;
      if (k.binary) return toast('Бинарный файл', 'Откройте его в модуле «Открытие файлов»', 'info');
      const B = await loadMonaco();
      await L();
      c = N;
      const e = B.editor.createModel(k.text, langFor(N)),
        b = y.getModel();
      y.setModel(e);
      b?.dispose();
      Q();
    }
    async function R() {
      if (!c) return;
      await guard(
        () =>
          api.post('/fs/write', {
            path: c,
            text: y.getValue(),
          }),
        'Сохранено'
      );
    }
    api.on('proc.output', ({ runId: runId, lines: lines }) => {
      if (!S.has(runId)) S.set(runId, []);
      const B = S.get(runId);
      B.push(...lines);
      if (B.length > 5000) B.splice(0, B.length - 5000);
      if (runId === n && P === 'console' && pjTermElement.isConnected) {
        const e = pjTermElement.scrollHeight - pjTermElement.scrollTop - pjTermElement.clientHeight < 40;
        pjTermElement.append(...lines.map(G));
        while (pjTermElement.childNodes.length > 3000) pjTermElement.firstChild.remove();
        if (e) pjTermElement.scrollTop = pjTermElement.scrollHeight;
      }
    });
    api.on('proc.changed', (N) => {
      J = N;
      X();
      if (z && P === 'console') Q();
    });
    this.add = F;
    W = await api.get('/projects/ides').catch(() => []);
    await m();
    Q();
    if (params.add) F(params.add);
    this.skipAdd = params.add;
  },
  show(params) {
    if (params?.add && params.add !== this.skipAdd) this.add?.(params.add);
    this.skipAdd = null;
  },
};
