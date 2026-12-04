import { api, qs } from '../api.js';
import {
  h,
  clear,
  icon,
  btn,
  iconBtn,
  input,
  toggle,
  toast,
  guard,
  modal,
  confirmDialog,
  promptDialog,
  ctxMenu,
  bytes,
  dateTime,
  uid,
  pickFiles,
  pickFolder,
} from '../ui.js';
import { loadMonaco, monacoTheme, langFor } from '../monaco.js';
import { overlay } from './servers-ui.js';
const parentOf = (o) => {
    const l = o.replace(/\/+$/, ''),
      D = l.lastIndexOf('/');
    return D <= 0 ? '/' : l.slice(0, D);
  },
  join = (o, l) => (o.endsWith('/') ? o + l : o + '/' + l),
  baseName = (o) => o.replace(/\/+$/, '').split('/').pop() || '/',
  TEXT_EXT =
    /\.(txt|log|md|conf|cfg|ini|env|json|ya?ml|toml|xml|html?|css|s?js|mjs|ts|py|rb|php|go|rs|java|kt|cs|c|h|cpp|sh|bash|zsh|service|timer|socket|sql|csv|lua|pl|properties|gitignore|dockerignore|htaccess|caddyfile|nginx|vhost|rules|list|sources|pub|crt|pem|key)$/i,
  looksText = (o) => TEXT_EXT.test(o.name) || !/\.[^./]+$/.test(o.name) || o.name.startsWith('.'),
  lastDir = {
    get: () => {
      try {
        return localStorage.getItem('servers-download-dir') || '';
      } catch {
        return '';
      }
    },
    set: (o) => {
      try {
        localStorage.setItem('servers-download-dir', o);
      } catch {}
    },
  };
export function createSftp(o) {
  let l = null,
    D = o.path || '',
    W = [],
    J = new Set(),
    z = 'name',
    P = 1,
    n = null,
    S = false,
    j = 'idle';
  const g = new Map(),
    m = input({
      cls: 'mono grow',
      placeholder: '/путь/к/папке',
      onEnter: (N) => q(N.trim() || '/'),
    }),
    srvFilesElement = h('div', {
      class: 'srv-files',
    }),
    srvFstatusElement = h('div', {
      class: 'srv-fstatus tiny muted',
    }),
    srvTransfersElement = h('div', {
      class: 'srv-transfers',
    }),
    srvFtoolElement = h(
      'div',
      {
        class: 'srv-ftool',
      },
      iconBtn('arrow-up', 'Вверх', () => q(parentOf(D))),
      iconBtn('house', 'Домашняя папка', () => q(s)),
      iconBtn('refresh-cw', 'Обновить (F5)', () => y()),
      m,
      btn('Папка', {
        icon: 'folder-plus',
        cls: 'sm',
        title: 'Новая папка',
        onClick: () => t(),
      }),
      btn('Загрузить', {
        icon: 'upload',
        cls: 'sm',
        title: 'Загрузить файлы с ПК',
        onClick: async () =>
          C(
            await pickFiles({
              multi: true,
              title: 'Что загрузить на сервер',
            })
          ),
      }),
      iconBtn('folder-up', 'Загрузить папку с ПК', async () => {
        const N = await pickFolder('Какую папку загрузить на сервер');
        if (N) C([N]);
      }),
      btn('Скачать', {
        icon: 'download',
        cls: 'sm',
        title: 'Скачать выделенное на ПК',
        onClick: () => L([...J]),
      }),
      iconBtn('square-terminal', 'Терминал в этой папке', () => o.openTerminal?.(D))
    ),
    srvPaneElement = h(
      'div',
      {
        class: 'srv-pane srv-sftp',
      },
      srvFtoolElement,
      srvFilesElement,
      srvTransfersElement,
      srvFstatusElement
    ),
    i = overlay(srvPaneElement);
  let s = '/';
  const M = (N) => {
      j = N;
      o.onState?.(N);
    },
    I = (N, k, B) => api[N]('/servers/sftp/' + l + k, B);
  async function u(N = {}) {
    if (S) return;
    const k = o.profile();
    if (!k) {
      M('off');
      i.error('Подключение удалено', 'Этого сервера больше нет в списке.');
      return;
    }
    M('connecting');
    i.busy('SFTP: подключение к ' + k.user + '@' + k.host + '…');
    let B;
    try {
      B = await api.post('/servers/sftp/open', {
        profile: k.id,
        ...N,
      });
    } catch (error) {
      M('off');
      i.error('Не подключиться', error.message, () => u());
      return;
    }
    if (S) {
      if (B?.sid) api.del('/servers/sftp/' + B.sid).catch(() => {});
      return;
    }
    if (B.hostkey) {
      M('off');
      i.hostkey(
        B.hostkey,
        () => u(N),
        () => i.error('Подключение отменено', 'Ключ сервера не подтверждён.', () => u())
      );
      return;
    }
    if (B.auth) {
      M('off');
      i.auth(
        k,
        B.auth.need,
        B.auth.message,
        (T) => u(T),
        () => i.error('Подключение отменено', '', () => u())
      );
      return;
    }
    l = B.sid;
    s = B.home || '/';
    i.hide();
    M('on');
    await q(D || B.start || s, true);
  }
  async function q(N, k = false) {
    if (!l) return;
    try {
      const B = await I(
        'get',
        '/list?' +
          qs({
            path: N,
          })
      );
      D = B.path;
      W = B.items;
      J = new Set();
      m.value = D;
      o.onPath?.(D);
      Q();
    } catch (error) {
      if (/закрыта/.test(error.message)) {
        l = null;
        u();
        return;
      }
      if (k && N !== s) return q(s);
      toast('Не открыть папку', error.message, 'error');
    }
  }
  const y = () => q(D);
  function H() {
    const N = z;
    return [...W].sort(
      (left, right) =>
        right.dir - left.dir ||
        P *
          (N === 'name'
            ? left.name.localeCompare(right.name, 'ru', {
                numeric: true,
                sensitivity: 'base',
              })
            : (left[N] ?? 0) > (right[N] ?? 0)
              ? 1
              : (left[N] ?? 0) < (right[N] ?? 0)
                ? -1
                : 0)
    );
  }
  function c(N, k, B) {
    return h(
      'div',
      {
        class: ['srv-fh', B],
        onClick: () => {
          P = z === N ? -P : 1;
          z = N;
          Q();
        },
      },
      k,
      z === N ? icon(P > 0 ? 'chevron-up' : 'chevron-down', 12) : null
    );
  }
  function Q() {
    const N = H(),
      srvFrowElement = h(
        'div',
        {
          class: 'srv-frow srv-fhead',
        },
        c('name', 'Имя', 'n'),
        c('size', 'Размер', 's'),
        c('mtime', 'Изменён', 'm'),
        c('mode', 'Права', 'p')
      ),
      B =
        D !== '/'
          ? r({
              name: '..',
              path: parentOf(D),
              dir: true,
              up: true,
            })
          : null;
    clear(
      srvFilesElement,
      srvFrowElement,
      B,
      N.map(r),
      N.length
        ? null
        : h(
            'div',
            {
              class: 'empty small',
            },
            icon('folder-open'),
            'Папка пуста — перетащите сюда файлы с ПК'
          )
    );
    const e = W.filter((b) => J.has(b.path));
    srvFstatusElement.textContent =
      W.length +
      ' шт.' +
      (e.length
        ? ' · выделено ' +
          e.length +
          (e.some((b) => !b.dir)
            ? ', ' + bytes(e.filter((b) => !b.dir).reduce((b, T) => b + T.size, 0))
            : '')
        : '');
  }
  function r(N) {
    const element = h(
      'div',
      {
        class: ['srv-frow', J.has(N.path) && 'sel', N.dir && 'dir'],
        draggable: !N.up,
        title: N.link ? 'Символическая ссылка' : '',
        onClick: (B) => K(N, B),
        onDblclick: () => Z(N),
        onContextmenu: (B) => {
          !N.up && !J.has(N.path) && ((J = new Set([N.path])), Q());
          Y(B, N);
        },
      },
      h(
        'div',
        {
          class: 'n',
        },
        icon(
          N.up
            ? 'corner-left-up'
            : N.dir
              ? N.link
                ? 'folder-symlink'
                : 'folder'
              : N.link
                ? 'file-symlink'
                : 'file',
          16
        ),
        h(
          'span',
          {
            class: 'ellipsis',
          },
          N.name
        )
      ),
      h(
        'div',
        {
          class: 's',
        },
        N.dir ? '' : bytes(N.size)
      ),
      h(
        'div',
        {
          class: 'm',
        },
        N.mtime ? dateTime(N.mtime) : ''
      ),
      h(
        'div',
        {
          class: 'p mono',
          title: N.perms,
        },
        N.up ? '' : N.mode
      )
    );
    if (!N.up)
      element.addEventListener('dragstart', (event) => {
        !J.has(N.path) && ((J = new Set([N.path])), Q());
        event.dataTransfer.setData('application/x-omni-sftp', JSON.stringify([...J]));
        event.dataTransfer.effectAllowed = 'move';
      });
    N.dir &&
      (element.addEventListener('dragover', (event) => {
        event.preventDefault();
        event.stopPropagation();
        element.classList.add('over');
      }),
      element.addEventListener('dragleave', () => element.classList.remove('over')),
      element.addEventListener('drop', (event) => {
        event.preventDefault();
        event.stopPropagation();
        element.classList.remove('over');
        G(event, N.path);
      }));
    return element;
  }
  function K(N, k) {
    if (N.up) return;
    const B = H();
    if (k.shiftKey && n) {
      const T = B.findIndex((p0) => p0.path === n),
        O = B.findIndex((p0) => p0.path === N.path);
      if (!k.ctrlKey) J = new Set();
      for (let p0 = Math.min(T, O); p0 <= Math.max(T, O); p0++) J.add(B[p0].path);
    } else
      k.ctrlKey
        ? (J.has(N.path) ? J.delete(N.path) : J.add(N.path), (n = N.path))
        : ((J = new Set([N.path])), (n = N.path));
    Q();
  }
  function Z(N) {
    if (N.dir) return q(N.path);
    if (looksText(N) || N.size < 512 * 1024) return d(N);
    L([N.path]);
  }
  function Y(N, k) {
    const B = J.size > 1;
    ctxMenu(N, [
      k.up
        ? null
        : k.dir
          ? {
              icon: 'folder-open',
              label: 'Открыть',
              onClick: () => q(k.path),
            }
          : {
              icon: 'file-pen',
              label: 'Открыть в редакторе',
              onClick: () => d(k),
            },
      k.up
        ? null
        : {
            icon: 'download',
            label: B ? 'Скачать (' + J.size + ')' : 'Скачать…',
            onClick: () => L([...J]),
          },
      k.up || B
        ? null
        : {
            icon: 'pencil',
            label: 'Переименовать',
            key: 'F2',
            onClick: () => v(k),
          },
      k.up || B
        ? null
        : {
            icon: 'shield',
            label: 'Права доступа…',
            onClick: () => a(k),
          },
      k.up || B
        ? null
        : {
            icon: 'copy',
            label: 'Копировать путь',
            onClick: () =>
              window.omni.invoke('clipboard:write', k.path).then(() => toast('Путь скопирован', k.path)),
          },
      '-',
      {
        icon: 'folder-plus',
        label: 'Новая папка',
        onClick: () => t(),
      },
      {
        icon: 'file-plus',
        label: 'Новый файл',
        onClick: () => A(),
      },
      {
        icon: 'refresh-cw',
        label: 'Обновить',
        key: 'F5',
        onClick: () => y(),
      },
      k.up ? null : '-',
      k.up
        ? null
        : {
            icon: 'trash-2',
            label: B ? 'Удалить (' + J.size + ')' : 'Удалить',
            key: 'Del',
            danger: true,
            onClick: () => V([...J]),
          },
    ]);
  }
  srvFilesElement.addEventListener('contextmenu', (event) => {
    if (event.target !== srvFilesElement && !event.target.classList?.contains('empty')) return;
    ctxMenu(event, [
      {
        icon: 'folder-plus',
        label: 'Новая папка',
        onClick: () => t(),
      },
      {
        icon: 'file-plus',
        label: 'Новый файл',
        onClick: () => A(),
      },
      {
        icon: 'upload',
        label: 'Загрузить файлы…',
        onClick: async () =>
          C(
            await pickFiles({
              multi: true,
            })
          ),
      },
      {
        icon: 'refresh-cw',
        label: 'Обновить',
        onClick: () => y(),
      },
    ]);
  });
  srvPaneElement.tabIndex = -1;
  srvPaneElement.addEventListener('keydown', (event) => {
    if (event.target.tagName === 'INPUT') return;
    const k = W.find((B) => J.size === 1 && J.has(B.path));
    if (event.key === 'F5') (event.preventDefault(), y());
    else {
      if (event.key === 'Delete' && J.size) V([...J]);
      else {
        if (event.key === 'F2' && k) v(k);
        else {
          if (event.key === 'Enter' && k) Z(k);
          else {
            if (event.key === 'Backspace') q(parentOf(D));
            else
              event.ctrlKey &&
                event.code === 'KeyA' &&
                (event.preventDefault(), (J = new Set(W.map((B) => B.path))), Q());
          }
        }
      }
    }
  });
  srvFilesElement.addEventListener('dragover', (event) => {
    event.preventDefault();
    event.stopPropagation();
    srvFilesElement.classList.add('over');
  });
  srvFilesElement.addEventListener('dragleave', (event) => {
    if (event.target === srvFilesElement) srvFilesElement.classList.remove('over');
  });
  srvFilesElement.addEventListener('drop', (event) => {
    event.preventDefault();
    event.stopPropagation();
    srvFilesElement.classList.remove('over');
    G(event, D);
  });
  async function G(N, k) {
    const B = N.dataTransfer.getData('application/x-omni-sftp');
    if (B) {
      const T = JSON.parse(B).filter((O) => O !== k && parentOf(O) !== k && !k.startsWith(O + '/'));
      if (!T.length) return;
      for (const O of T)
        if (
          !(await guard(() =>
            I('post', '/rename', {
              path: O,
              to: join(k, baseName(O)),
            })
          ))
        )
          break;
      return y();
    }
    const b = [...N.dataTransfer.files].map((p0) => window.omni.pathForFile(p0)).filter(Boolean);
    if (b.length) C(b, k);
  }
  async function t() {
    const N = (await promptDialog('Новая папка', '', 'Имя папки'))?.trim();
    if (!N) return;
    if (
      await guard(() =>
        I('post', '/mkdir', {
          path: join(D, N),
        })
      )
    )
      y();
  }
  async function A() {
    const N = (await promptDialog('Новый файл', '', 'Имя файла, например config.yml'))?.trim();
    if (!N) return;
    const k = join(D, N);
    if (W.some((B) => B.name === N)) return toast('Такое имя уже есть', N, 'warning');
    (await guard(() =>
      I('post', '/write', {
        path: k,
        text: '',
      })
    )) &&
      (await y(),
      d({
        name: N,
        path: k,
        size: 0,
      }));
  }
  async function v(N) {
    const k = (await promptDialog('Переименовать', N.name, 'Новое имя'))?.trim();
    if (!k || k === N.name) return;
    if (
      await guard(() =>
        I('post', '/rename', {
          path: N.path,
          to: k.startsWith('/') ? k : join(parentOf(N.path), k),
        })
      )
    )
      y();
  }
  async function V(N) {
    if (!N.length) return;
    const k = W.filter((b) => N.includes(b.path)),
      length = k.filter((b) => b.dir && !b.link).length,
      e =
        N.length === 1
          ? 'Удалить «' + baseName(N[0]) + '»' + (length ? ' вместе со всем содержимым' : '') + '?'
          : 'Удалить ' +
            N.length +
            ' шт.' +
            (length ? ' (папок: ' + length + ', со всем содержимым)' : '') +
            '?';
    if (
      !(await confirmDialog(e + '\nНа сервере корзины нет — удалённое не вернуть.', {
        title: 'Удаление на сервере',
        ok: 'Удалить',
        danger: true,
      }))
    )
      return;
    if (
      await guard(() =>
        I('post', '/delete', {
          paths: N,
        })
      )
    )
      y();
  }
  async function a(N) {
    let k = (N.mode || '644').slice(-3).split('').map(Number),
      B = false;
    const e = [
        [4, 'Чтение'],
        [2, 'Запись'],
        [1, 'Выполнение'],
      ],
      b = ['Владелец', 'Группа', 'Остальные'],
      T = input({
        cls: 'mono',
        value: k.join(''),
        maxLength: 3,
        style: {
          width: '80px',
        },
        onInput: (p1) => {
          /^[0-7]{3}$/.test(p1) && ((k = p1.split('').map(Number)), p0());
        },
      }),
      srvChmodElement = h('div', {
        class: 'srv-chmod',
      });
    function p0() {
      clear(
        srvChmodElement,
        h('div'),
        e.map(([, p1]) =>
          h(
            'div',
            {
              class: 'tiny muted',
            },
            p1
          )
        ),
        b.map((p1, p2) => [
          h(
            'div',
            {
              class: 'small',
            },
            p1
          ),
          e.map(([p3]) => {
            const p4 = h('input', {
              type: 'checkbox',
              checked: !!(k[p2] & p3),
            });
            p4.addEventListener('change', () => {
              k[p2] = p4.checked ? k[p2] | p3 : k[p2] & ~p3;
              T.value = k.join('');
            });
            return h('div', p4);
          }),
        ])
      );
    }
    p0();
    modal({
      title: 'Права: ' + N.name,
      icon: 'shield',
      body: h(
        'div',
        {
          class: 'col',
        },
        srvChmodElement,
        h(
          'div',
          {
            class: 'row',
          },
          h(
            'span',
            {
              class: 'small dim',
            },
            'Числом:'
          ),
          T,
          h(
            'span',
            {
              class: 'tiny muted mono',
            },
            N.perms || ''
          )
        ),
        N.dir
          ? h(
              'label',
              {
                class: 'row small',
              },
              toggle(false, (p1) => (B = p1)),
              'Применить ко всему внутри папки'
            )
          : null
      ),
      actions: [
        {
          label: 'Отмена',
        },
        {
          label: 'Применить',
          primary: true,
          onClick: async () => {
            const p1 = await I('post', '/chmod', {
              path: N.path,
              mode: T.value,
              recursive: B,
            });
            toast(
              'Права изменены',
              '' + T.value + (p1.count > 1 ? ' · ' + p1.count + ' шт.' : ''),
              'success'
            );
            y();
          },
        },
      ],
    });
  }
  async function d(N) {
    const k = await guard(() =>
      I(
        'get',
        '/read?' +
          qs({
            path: N.path,
          })
      )
    );
    if (!k) return;
    const B = await loadMonaco(),
      srvEditorElement = h('div', {
        class: 'srv-editor',
      }),
      b = h(
        'span',
        {
          class: 'tiny muted',
        },
        N.path + ' · ' + bytes(k.size) + (k.crlf ? ' · CRLF' : '')
      );
    let text = k.text,
      O = null;
    const p0 = async () => {
      const p3 = O.getValue();
      (await guard(() =>
        I('post', '/write', {
          path: N.path,
          text: p3,
          bom: k.bom,
        })
      )) &&
        ((text = p3),
        (b.textContent = N.path + ' · сохранено ' + new Date().toLocaleTimeString('ru-RU')),
        y());
    };
    let p1;
    const p2 = async () => {
      if (
        O.getValue() !== text &&
        !(await confirmDialog('Изменения не сохранены. Закрыть без сохранения?', {
          title: N.name,
          ok: 'Закрыть',
          danger: true,
        }))
      )
        return false;
      return true;
    };
    p1 = modal({
      title: N.name,
      icon: 'file-pen',
      wide: true,
      key: 'srv-edit-' + N.path,
      body: h(
        'div',
        {
          class: 'col',
        },
        srvEditorElement,
        b
      ),
      actions: [
        {
          label: 'Закрыть',
          onClick: p2,
        },
        {
          label: 'Сохранить',
          icon: 'save',
          primary: true,
          onClick: async () => {
            await p0();
            return false;
          },
        },
      ],
      onClose: () => O?.dispose(),
    });
    p1.el.classList.add('srv-edit-modal');
    O = B.editor.create(srvEditorElement, {
      value: k.text,
      language: langFor(N.name),
      theme: monacoTheme(),
      automaticLayout: true,
      fontSize: 13.5,
      fontFamily: 'Cascadia Code, JetBrains Mono, Consolas, monospace',
      minimap: {
        enabled: false,
      },
      scrollBeyondLastLine: false,
    });
    O.addCommand(B.KeyMod.CtrlCmd | B.KeyCode.KeyS, () => p0());
    srvEditorElement.addEventListener('keydown', (p3) => p3.stopPropagation());
    setTimeout(() => O.focus(), 60);
  }
  async function C(N, k = D) {
    if (!N?.length || !l) return;
    const B = N.map((O) => O.split(/[\\/]/).pop()),
      e = k === D ? B.filter((O) => W.some((p0) => p0.name === O)) : [];
    if (
      e.length &&
      !(await confirmDialog(
        'На сервере уже есть: ' + e.slice(0, 5).join(', ') + (e.length > 5 ? '…' : '') + '.\nЗаменить?',
        {
          title: 'Загрузка',
          ok: 'Заменить',
        }
      ))
    )
      return;
    const b = uid();
    w(b, 'up', B.length === 1 ? B[0] : B.length + ' шт.', k);
    const T = await guard(() =>
      I('post', '/upload', {
        paths: N,
        dir: k,
        id: b,
      })
    );
    if (!T) g.get(b)?.el.remove();
  }
  async function L(N) {
    if (!N.length || !l) return toast('Выделите файлы или папки', '', 'warning');
    const k = await window.omni.invoke('dialog:open', {
        title: 'Куда сохранить',
        properties: ['openDirectory', 'createDirectory'],
        defaultPath: lastDir.get() || undefined,
      }),
      B = k?.[0];
    if (!B) return;
    lastDir.set(B);
    const e = uid();
    w(e, 'down', N.length === 1 ? baseName(N[0]) : N.length + ' шт.', B);
    const b = await guard(() =>
      I('post', '/download', {
        paths: N,
        dest: B,
        id: e,
      })
    );
    if (!b) g.get(e)?.el.remove();
  }
  function w(N, k, B, e) {
    const b = h('i', {
        style: {
          width: '0%',
        },
      }),
      T = h(
        'span',
        {
          class: 'tiny muted',
        },
        'подготовка…'
      ),
      O = h(
        'div',
        {
          class: 'row',
        },
        iconBtn('x', 'Отменить', () => api.post('/servers/transfer/' + N + '/cancel').catch(() => {}))
      ),
      p0 = h(
        'div',
        {
          class: 'srv-tr',
        },
        icon(k === 'up' ? 'upload' : 'download', 15),
        h(
          'div',
          {
            class: 'grow col',
            style: {
              gap: '3px',
            },
          },
          h(
            'div',
            {
              class: 'row small',
            },
            h(
              'span',
              {
                class: 'ellipsis grow',
              },
              B
            ),
            T
          ),
          h(
            'div',
            {
              class: 'progress',
            },
            b
          )
        ),
        O
      );
    srvTransfersElement.prepend(p0);
    g.set(N, {
      el: p0,
      bar: b,
      info: T,
      actions: O,
      kind: k,
      target: e,
    });
  }
  const R = api.on('servers.transfer', (N) => {
    const k = g.get(N.id);
    if (!k) return;
    const B = N.total ? Math.round((N.done / N.total) * 100) : N.state === 'done' ? 100 : 0;
    k.bar.style.width = B + '%';
    if (N.state === 'run')
      k.info.textContent =
        N.filesDone + '/' + N.files + ' · ' + bytes(N.done) + ' из ' + bytes(N.total) + ' · ' + B + '%';
    else {
      k.info.textContent =
        N.state === 'done'
          ? 'готово · ' + bytes(N.total)
          : N.state === 'canceled'
            ? 'отменено'
            : 'ошибка: ' + N.error;
      k.el.classList.add(N.state);
      clear(
        k.actions,
        N.state === 'done' && k.kind === 'down'
          ? iconBtn('folder-search', 'Показать на ПК', () => window.omni.invoke('shell:open', k.target))
          : null,
        iconBtn('x', 'Убрать', () => {
          k.el.remove();
          g.delete(N.id);
        })
      );
      if (N.state === 'done' && k.kind === 'up') y();
      if (N.state === 'done')
        setTimeout(() => {
          k.el.remove();
          g.delete(N.id);
        }, 15000);
    }
  });
  u();
  return {
    el: srvPaneElement,
    focus: () =>
      srvPaneElement.focus({
        preventScroll: true,
      }),
    fit: () => {},
    reconnect: () => {
      l = null;
      u();
    },
    get state() {
      return j;
    },
    get path() {
      return D;
    },
    dispose() {
      S = true;
      R();
      if (l) api.del('/servers/sftp/' + l).catch(() => {});
    },
  };
}
