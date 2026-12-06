import { api, qs } from '../api.js';
import { OS } from '../registry.js';
import {
  h,
  clear,
  icon,
  btn,
  iconBtn,
  bytes,
  dateTime,
  fileIcon,
  ctxMenu,
  guard,
  toast,
  confirmDialog,
  promptDialog,
  copy,
  input,
  modal,
  kv,
  debounce,
  escapeHtml,
  keyOf,
} from '../ui.js';
const IMG = ['.png', '.jpg', '.jpeg', '.gif', '.webp', '.bmp', '.svg', '.ico', '.avif'],
  TEXT = [
    '.txt',
    '.md',
    '.json',
    '.js',
    '.ts',
    '.jsx',
    '.tsx',
    '.css',
    '.html',
    '.xml',
    '.yml',
    '.yaml',
    '.toml',
    '.ini',
    '.cfg',
    '.log',
    '.cs',
    '.py',
    '.rs',
    '.go',
    '.java',
    '.kt',
    '.c',
    '.cpp',
    '.h',
    '.hpp',
    '.sh',
    '.bat',
    '.ps1',
    '.sql',
    '.csv',
    '.env',
    '.gitignore',
    '.vue',
    '.svelte',
    '.php',
    '.rb',
    '.lua',
    '.dart',
    '.swift',
  ],
  fileUrl = (o) =>
    'file:///' +
    o
      .replace(/\\/g, '/')
      .replace(/^\/+/, '')
      .split('/')
      .map(encodeURIComponent)
      .join('/')
      .replace(/^([A-Za-z])%3A/, '$1:'),
  SEP = OS === 'win' ? '\\' : '/',
  join = (o, l) => (o.endsWith(SEP) ? o : o + SEP) + l,
  baseName = (o) =>
    o
      .replace(/[\\/]+$/, '')
      .split(/[\\/]/)
      .pop() || o;
function parentOf(o) {
  if (OS === 'win') {
    const W = o.replace(/\\+$/, ''),
      J = W.lastIndexOf('\\');
    return J > 1 ? W.slice(0, J) + (J === 2 ? '\\' : '') : null;
  }
  const l = o.replace(/\/+$/, ''),
    D = l.lastIndexOf('/');
  return !l ? null : D <= 0 ? '/' : l.slice(0, D);
}
let state;
export default {
  async mount(root, { navigate: navigate, params: params }) {
    const path = (await api.get('/fs/places')).places[0].path;
    state = {
      tabs: [
        {
          path: params.path || path,
          back: [],
          fwd: [],
        },
      ],
      active: 0,
      items: [],
      selected: new Set(),
      anchor: null,
      sort: {
        key: 'name',
        dir: 1,
      },
      hidden: false,
      view: localStorage.getItem('explorer-view') || 'list',
      clipboard: null,
      searching: null,
      favorites: JSON.parse(localStorage.getItem('explorer-favs') || '[]'),
    };
    const exTabsElement = h('div', {
        class: 'ex-tabs',
      }),
      exCrumbsElement = h('div', {
        class: 'ex-crumbs grow',
      }),
      P = input({
        placeholder: 'Поиск в папке… (Enter)',
        cls: 'ex-search',
      }),
      exSideElement = h('div', {
        class: 'ex-side pane',
      }),
      exListElement = h('div', {
        class: 'ex-list pane',
        tabIndex: 0,
      }),
      exPreviewElement = h('div', {
        class: 'ex-preview pane',
      }),
      exStatusElement = h('div', {
        class: 'ex-status',
      }),
      element = iconBtn('eye-off', 'Показывать скрытые', () => {
        state.hidden = !state.hidden;
        element.classList.toggle('active', state.hidden);
        s();
      }),
      x = iconBtn(state.view === 'list' ? 'layout-grid' : 'list', 'Вид', () => {
        state.view = state.view === 'list' ? 'grid' : 'list';
        localStorage.setItem('explorer-view', state.view);
        clear(x, icon(state.view === 'list' ? 'layout-grid' : 'list'));
        H();
      }),
      X = () => state.tabs[state.active];
    clear(
      root,
      h(
        'div',
        {
          class: 'ex',
        },
        exTabsElement,
        h(
          'div',
          {
            class: 'toolbar',
          },
          iconBtn('arrow-left', 'Назад (Alt+←)', () => U()),
          iconBtn('arrow-right', 'Вперёд (Alt+→)', () => f()),
          iconBtn('arrow-up', 'Вверх (Backspace)', () => i()),
          iconBtn('refresh-cw', 'Обновить (F5)', () => s()),
          exCrumbsElement,
          h(
            'div',
            {
              class: 'search-box',
              style: {
                width: '260px',
              },
            },
            icon('search'),
            P
          ),
          element,
          x,
          iconBtn('folder-plus', 'Новая папка', () => V()),
          iconBtn('file-plus', 'Новый файл', () => a())
        ),
        h(
          'div',
          {
            class: 'ex-main',
          },
          exSideElement,
          h(
            'div',
            {
              class: 'ex-center',
            },
            exListElement,
            exStatusElement
          ),
          exPreviewElement
        )
      )
    );
    async function F(T, O = true) {
      const p0 = X();
      O && p0.path !== T && (p0.back.push(p0.path), (p0.fwd = []));
      p0.path = T;
      state.searching = null;
      P.value = '';
      await s();
    }
    const U = () => {
        const T = X();
        T.back.length && (T.fwd.push(T.path), F(T.back.pop(), false));
      },
      f = () => {
        const T = X();
        T.fwd.length && (T.back.push(T.path), F(T.fwd.pop(), false));
      },
      i = () => {
        const T = parentOf(X().path);
        if (T && T !== X().path) F(T);
      };
    async function s() {
      try {
        exListElement.classList.add('loading');
        const T = await api.get(
          '/fs/list?' +
            qs({
              path: X().path,
              hidden: state.hidden,
            })
        );
        X().path = T.path;
        state.items = T.items;
        state.selected.clear();
        I();
        q();
        H();
        v();
      } catch (error) {
        toast('Не удалось открыть папку', error.message, 'error');
      } finally {
        exListElement.classList.remove('loading');
      }
    }
    async function M(T) {
      if (!T.trim()) {
        s();
        return;
      }
      state.searching = T;
      clear(
        exListElement,
        h(
          'div',
          {
            class: 'empty',
          },
          h('span', {
            class: 'spinner',
          }),
          'Ищу «' + T + '» в ' + X().path + '…'
        )
      );
      try {
        const O = await api.get(
          '/fs/search?' +
            qs({
              root: X().path,
              q: T,
              limit: 1000,
            })
        );
        if (state.searching !== T) return;
        state.items = O.items;
        state.selected.clear();
        H();
        toast(
          'Поиск завершён',
          'Найдено: ' +
            O.items.length +
            (O.truncated ? ' (показаны первые)' : '') +
            ', просмотрено ' +
            O.scanned.toLocaleString('ru-RU') +
            ' элементов',
          'info'
        );
      } catch (p0) {
        toast('Ошибка поиска', p0.message, 'error');
      }
    }
    P.addEventListener('keydown', (event) => {
      if (event.key === 'Enter') M(P.value);
      event.key === 'Escape' && ((P.value = ''), s());
    });
    function I() {
      clear(
        exTabsElement,
        state.tabs.map((T, O) => {
          const p0 = baseName(T.path);
          return h(
            'div',
            {
              class: ['ex-tab', O === state.active && 'active'],
              onClick: () => {
                state.active = O;
                s();
              },
              onAuxclick: (p1) => p1.button === 1 && u(O),
            },
            icon('folder', 14),
            h(
              'span',
              {
                class: 'ellipsis',
              },
              p0
            ),
            state.tabs.length > 1
              ? h(
                  'span',
                  {
                    class: 'x',
                    onClick: (p1) => {
                      p1.stopPropagation();
                      u(O);
                    },
                  },
                  icon('x', 12)
                )
              : null
          );
        }),
        h(
          'div',
          {
            class: 'ex-tab add',
            title: 'Новая вкладка (Ctrl+T)',
            onClick: () => {
              state.tabs.push({
                path: X().path,
                back: [],
                fwd: [],
              });
              state.active = state.tabs.length - 1;
              s();
            },
          },
          icon('plus', 14)
        )
      );
    }
    function u(T) {
      state.tabs.splice(T, 1);
      state.active = Math.min(state.active, state.tabs.length - 1);
      s();
    }
    function q() {
      const path2 = X().path,
        O = path2.split(SEP).filter(Boolean),
        p0 = [];
      let p1 = OS === 'win' ? '' : '/';
      if (OS !== 'win')
        p0.push(
          h(
            'span',
            {
              class: 'ex-crumb',
              onClick: (p2) => {
                p2.stopPropagation();
                F('/');
              },
            },
            '/'
          )
        );
      O.forEach((p2, p3) => {
        p1 += p2 + SEP;
        const p4 = OS === 'win' ? p1 : p1.replace(/(.)\/$/, '$1');
        if (p3 || OS !== 'win')
          p0.push(
            h(
              'span',
              {
                class: 'ex-sep',
              },
              icon('chevron-right', 13)
            )
          );
        p0.push(
          h(
            'span',
            {
              class: 'ex-crumb',
              onClick: (p5) => {
                p5.stopPropagation();
                F(p4);
              },
            },
            p2
          )
        );
      });
      clear(exCrumbsElement, p0);
      exCrumbsElement.onclick = () => {
        const p2 = input({
          value: path2,
          cls: 'mono',
          onEnter: (p3) => F(p3.trim()),
        });
        p2.addEventListener('blur', () => q());
        p2.addEventListener('keydown', (p3) => p3.key === 'Escape' && q());
        clear(exCrumbsElement, p2);
        p2.focus();
        p2.select();
        exCrumbsElement.onclick = null;
      };
    }
    function y() {
      const { key: key, dir: dir } = state.sort;
      return [...state.items].sort((p0, p1) => {
        if (p0.isDir !== p1.isDir) return p0.isDir ? -1 : 1;
        let p2 = 0;
        if (key === 'name')
          p2 = p0.name.localeCompare(p1.name, 'ru', {
            numeric: true,
          });
        else {
          if (key === 'size') p2 = p0.size - p1.size;
          else {
            if (key === 'modified') p2 = new Date(p0.modified) - new Date(p1.modified);
            else {
              if (key === 'ext') p2 = p0.ext.localeCompare(p1.ext);
            }
          }
        }
        return p2 * dir;
      });
    }
    function H() {
      const T = y();
      state.view === 'grid' ? K(T) : r(T);
      Z();
    }
    const c = (T, O, p0 = '') =>
      h(
        'th',
        {
          class: 'sort ' + p0,
          onClick: () => {
            state.sort = {
              key: T,
              dir: state.sort.key === T ? -state.sort.dir : 1,
            };
            H();
          },
        },
        O,
        state.sort.key === T ? icon(state.sort.dir > 0 ? 'chevron-up' : 'chevron-down', 12) : null
      );
    function Q(T, O, p0) {
      return {
        class: state.selected.has(T.path) ? 'selected' : '',
        onClick: (p1) => Y(T, O, p0, p1),
        onDblclick: () => t(T),
        onContextmenu: (p1) => {
          if (!state.selected.has(T.path)) Y(T, O, p0, {});
          B(p1);
        },
      };
    }
    function r(T) {
      if (!T.length)
        return clear(
          exListElement,
          h(
            'div',
            {
              class: 'empty',
            },
            icon('folder-open'),
            h('b', state.searching ? 'Ничего не найдено' : 'Папка пуста')
          )
        );
      const O = T.slice(0, 3000).map((p0, p1) =>
        h(
          'tr',
          Q(p0, p1, T),
          h(
            'td',
            h(
              'div',
              {
                class: 'row ex-name',
              },
              fileIcon(p0),
              h(
                'span',
                {
                  class: ['ellipsis', p0.hidden && 'muted'],
                },
                p0.name
              ),
              state.searching
                ? h(
                    'span',
                    {
                      class: 'muted small ellipsis',
                    },
                    p0.path.slice(0, -p0.name.length - 1)
                  )
                : null
            )
          ),
          h(
            'td',
            {
              class: 'muted small nowrap',
            },
            dateTime(p0.modified)
          ),
          h(
            'td',
            {
              class: 'muted small',
            },
            p0.isDir ? 'Папка' : (p0.ext || '').replace('.', '').toUpperCase() || 'Файл'
          ),
          h(
            'td',
            {
              class: 'num small',
            },
            p0.isDir ? '' : bytes(p0.size)
          )
        )
      );
      clear(
        exListElement,
        h(
          'table',
          {
            class: 'table ex-table',
          },
          h(
            'thead',
            h(
              'tr',
              c('name', 'Имя'),
              c('modified', 'Изменён'),
              c('ext', 'Тип'),
              c('size', 'Размер', 'num')
            )
          ),
          h('tbody', O)
        )
      );
    }
    function K(T) {
      if (!T.length)
        return clear(
          exListElement,
          h(
            'div',
            {
              class: 'empty',
            },
            icon('folder-open'),
            h('b', 'Папка пуста')
          )
        );
      clear(
        exListElement,
        h(
          'div',
          {
            class: 'ex-grid',
          },
          T.slice(0, 2000).map((O, p0) => {
            const p1 = Q(O, p0, T),
              p2 =
                IMG.includes(O.ext) && O.size < 30 * 1024 * 1024
                  ? h('img', {
                      src: fileUrl(O.path),
                      loading: 'lazy',
                    })
                  : h(
                      'div',
                      {
                        class: 'ex-bigicon',
                      },
                      fileIcon(O, true, 48)
                    );
            return h(
              'div',
              {
                ...p1,
                class: ['ex-cell', state.selected.has(O.path) && 'selected'],
              },
              p2,
              h(
                'div',
                {
                  class: 'ex-cell-name',
                },
                O.name
              )
            );
          })
        )
      );
    }
    function Z() {
      const T = state.items.filter((p0) => state.selected.has(p0.path)),
        O = T.reduce((p0, p1) => p0 + (p1.isDir ? 0 : p1.size), 0);
      clear(
        exStatusElement,
        state.items.length + ' элементов',
        T.length ? ' · выбрано ' + T.length + (O ? ' (' + bytes(O) + ')' : '') : '',
        state.clipboard
          ? h(
              'span',
              {
                class: 'muted',
              },
              ' · в буфере: ' +
                state.clipboard.paths.length +
                ' (' +
                (state.clipboard.move ? 'вырезано' : 'скопировано') +
                ')'
            )
          : null
      );
    }
    function Y(T, O, p0, p1) {
      if (p1.shiftKey && state.anchor !== null) {
        const p2 = Math.min(state.anchor, O),
          p3 = Math.max(state.anchor, O);
        if (!p1.ctrlKey) state.selected.clear();
        for (let p4 = p2; p4 <= p3; p4++) state.selected.add(p0[p4].path);
      } else
        p1.ctrlKey
          ? (state.selected.has(T.path) ? state.selected.delete(T.path) : state.selected.add(T.path),
            (state.anchor = O))
          : ((state.selected = new Set([T.path])), (state.anchor = O));
      H();
      v();
    }
    const G = () => state.items.filter((T) => state.selected.has(T.path));
    async function t(T) {
      if (T.isDir) return F(T.path);
      if (
        TEXT.includes(T.ext) ||
        IMG.includes(T.ext) ||
        ['.pdf', '.mp4', '.webm', '.mp3', '.wav', '.ogg', '.flac', '.zip'].includes(T.ext)
      )
        navigate('viewer', {
          path: T.path,
        });
      else window.omni.invoke('shell:open', T.path);
    }
    let A = 0;
    async function v() {
      const T = G(),
        O = ++A;
      if (T.length !== 1) {
        clear(
          exPreviewElement,
          h(
            'div',
            {
              class: 'empty small',
            },
            icon('mouse-pointer-click'),
            T.length ? 'Выбрано: ' + T.length : 'Выберите файл для просмотра'
          )
        );
        return;
      }
      const p0 = T[0],
        p1 = h(
          'div',
          {
            class: 'ex-pv-head',
          },
          fileIcon(p0),
          h(
            'b',
            {
              class: 'ellipsis',
            },
            p0.name
          )
        ),
        p2 = kv(
          'Тип',
          p0.isDir ? 'Папка' : p0.ext || 'файл',
          'Размер',
          p0.isDir ? null : bytes(p0.size),
          'Изменён',
          dateTime(p0.modified),
          'Создан',
          dateTime(p0.created),
          'Путь',
          h(
            'span',
            {
              class: 'mono small',
            },
            p0.path
          )
        ),
        p3 = h('div', {
          class: 'ex-pv-body',
        }),
        p4 = h(
          'div',
          {
            class: 'row wrap',
          },
          btn('Открыть', {
            cls: 'sm',
            icon: 'external-link',
            onClick: () => t(p0),
          }),
          btn('Копировать путь', {
            cls: 'sm',
            icon: 'copy',
            onClick: () => copy(p0.path),
          })
        );
      if (p0.isDir)
        p4.append(
          btn('Размер папки', {
            cls: 'sm',
            icon: 'hard-drive',
            onClick: async () => {
              clear(
                p3,
                h('span', {
                  class: 'spinner',
                })
              );
              const p5 = await guard(() =>
                api.get(
                  '/fs/foldersize?' +
                    qs({
                      path: p0.path,
                    })
                )
              );
              if (p5)
                clear(
                  p3,
                  kv(
                    'Размер',
                    bytes(p5.size),
                    'Файлов',
                    p5.files.toLocaleString('ru-RU'),
                    'Папок',
                    p5.dirs.toLocaleString('ru-RU')
                  )
                );
            },
          })
        );
      clear(exPreviewElement, p1, p4, p3, p2);
      if (IMG.includes(p0.ext))
        p3.append(
          h('img', {
            src: fileUrl(p0.path),
            class: 'ex-pv-img',
          })
        );
      else {
        if (['.mp4', '.webm'].includes(p0.ext))
          p3.append(
            h('video', {
              src: fileUrl(p0.path),
              controls: true,
              class: 'ex-pv-img',
            })
          );
        else {
          if (['.mp3', '.wav', '.ogg', '.flac', '.m4a'].includes(p0.ext))
            p3.append(
              h('audio', {
                src: fileUrl(p0.path),
                controls: true,
                style: {
                  width: '100%',
                },
              })
            );
          else {
            if (!p0.isDir && (TEXT.includes(p0.ext) || p0.size < 256 * 1024)) {
              const p5 = await api
                .get(
                  '/fs/read?' +
                    qs({
                      path: p0.path,
                      max: 64 * 1024,
                    })
                )
                .catch(() => null);
              if (O !== A || !p5 || p5.binary) return;
              p3.append(
                h('pre', {
                  class: 'ex-pv-text',
                  html: escapeHtml(p5.text.slice(0, 20000)),
                })
              );
            }
          }
        }
      }
    }
    async function V() {
      const T = await promptDialog('Новая папка', 'Новая папка');
      if (T)
        guard(async () => {
          await api.post('/fs/mkdir', {
            path: join(X().path, T),
          });
          s();
        });
    }
    async function a() {
      const T = await promptDialog('Новый файл', 'новый.txt');
      if (T)
        guard(async () => {
          await api.post('/fs/newfile', {
            path: join(X().path, T),
          });
          s();
        });
    }
    async function d() {
      const T = G()[0];
      if (!T) return;
      const O = await promptDialog('Переименовать', T.name);
      if (O && O !== T.name)
        guard(async () => {
          await api.post('/fs/rename', {
            path: T.path,
            newName: O,
          });
          s();
        });
    }
    async function C(T) {
      const O = G();
      if (!O.length) return;
      const p0 = O.length === 1 ? '«' + O[0].name + '»' : O.length + ' элементов';
      if (
        !(await confirmDialog(
          T ? 'Удалить ' + p0 + ' навсегда? Это нельзя отменить.' : 'Переместить ' + p0 + ' в корзину?',
          {
            danger: T,
            ok: T ? 'Удалить навсегда' : 'В корзину',
          }
        ))
      )
        return;
      guard(async () => {
        await api.post('/fs/delete', {
          paths: O.map((p1) => p1.path),
          permanent: T,
        });
        s();
      });
    }
    const L = (T) => {
      const O = G();
      if (!O.length) return;
      state.clipboard = {
        paths: O.map((p0) => p0.path),
        move: T,
      };
      Z();
      toast(
        T ? 'Вырезано' : 'Скопировано',
        O.length + ' элем. — вставьте Ctrl+V в нужной папке',
        'info',
        null,
        2000
      );
    };
    async function w() {
      if (!state.clipboard) return;
      const { paths: paths, move: move } = state.clipboard;
      toast(move ? 'Перемещение…' : 'Копирование…', paths.length + ' элем.', 'info', null, 1500);
      await guard(async () => {
        await api.post('/fs/copy', {
          paths: paths,
          dest: X().path,
          move: move,
        });
        if (move) state.clipboard = null;
        s();
      }, 'Готово');
    }
    async function R() {
      const T = G(),
        O = T.length === 1 ? T[0].name.replace(/\.[^.]+$/, '') : 'Архив';
      guard(async () => {
        const p0 = await api.post('/tools/zip', {
          paths: T.map((p1) => p1.path),
          dest: join(X().path, O + '.zip'),
        });
        s();
        toast('Архив создан', p0.path, 'success');
      });
    }
    async function N(T) {
      guard(async () => {
        const O = await api.post('/tools/unzip', {
          path: T.path,
        });
        s();
        toast('Распаковано', O.path, 'success');
      });
    }
    function k(T) {
      const O = h(
        'div',
        kv(
          'Имя',
          T.name,
          'Путь',
          h(
            'span',
            {
              class: 'mono small',
            },
            T.path
          ),
          'Тип',
          T.isDir ? 'Папка' : T.ext,
          'Размер',
          T.isDir ? 'считаю…' : bytes(T.size) + ' (' + T.size.toLocaleString('ru-RU') + ' байт)',
          'Создан',
          dateTime(T.created),
          'Изменён',
          dateTime(T.modified),
          'Скрытый',
          T.hidden ? 'да' : 'нет',
          'Только чтение',
          T.readOnly ? 'да' : 'нет'
        )
      );
      modal({
        title: 'Свойства',
        icon: 'info',
        body: O,
        actions: [
          {
            label: 'Закрыть',
          },
        ],
      });
      if (T.isDir)
        api
          .get(
            '/fs/foldersize?' +
              qs({
                path: T.path,
              })
          )
          .then((p0) => {
            clear(
              O,
              kv(
                'Имя',
                T.name,
                'Путь',
                T.path,
                'Размер',
                '' + bytes(p0.size),
                'Содержит',
                p0.files.toLocaleString('ru-RU') +
                  ' файлов, ' +
                  p0.dirs.toLocaleString('ru-RU') +
                  ' папок',
                'Создан',
                dateTime(T.created),
                'Изменён',
                dateTime(T.modified)
              )
            );
          })
          .catch(() => {});
    }
    function B(T) {
      const O = G(),
        p0 = O[0];
      ctxMenu(T, [
        {
          label: 'Открыть',
          icon: 'external-link',
          key: 'Enter',
          onClick: () => t(p0),
        },
        !p0.isDir && {
          label: 'Открыть в OmniSliv',
          icon: 'file-code-2',
          onClick: () =>
            navigate('viewer', {
              path: p0.path,
            }),
        },
        !p0.isDir && {
          label: 'Открыть в системе',
          icon: 'app-window',
          onClick: () => window.omni.invoke('shell:open', p0.path),
        },
        p0.isDir && {
          label: 'Открыть в новой вкладке',
          icon: 'plus',
          onClick: () => {
            state.tabs.push({
              path: p0.path,
              back: [],
              fwd: [],
            });
            state.active = state.tabs.length - 1;
            s();
          },
        },
        {
          label: 'Показать в Проводнике Windows',
          icon: 'folder-search',
          onClick: () => window.omni.invoke('shell:show', p0.path),
        },
        '-',
        {
          label: 'Копировать',
          icon: 'copy',
          key: 'Ctrl+C',
          onClick: () => L(false),
        },
        {
          label: 'Вырезать',
          icon: 'scissors',
          key: 'Ctrl+X',
          onClick: () => L(true),
        },
        state.clipboard && {
          label: 'Вставить',
          icon: 'clipboard-paste',
          key: 'Ctrl+V',
          onClick: w,
        },
        {
          label: 'Переименовать',
          icon: 'pencil',
          key: 'F2',
          onClick: d,
        },
        {
          label: 'Копировать путь',
          icon: 'link',
          onClick: () => copy(O.map((p1) => p1.path).join('\n')),
        },
        '-',
        {
          label: 'Отправить на USB-устройство…',
          icon: 'usb',
          onClick: () =>
            navigate('usb', {
              upload: O.map((p1) => p1.path),
            }),
        },
        {
          label: 'Отправить на телефон по QR',
          icon: 'qr-code',
          onClick: () =>
            navigate('share', {
              paths: O.map((p1) => p1.path),
              start: true,
            }),
        },
        {
          label: 'Сжать в ZIP',
          icon: 'file-archive',
          onClick: R,
        },
        p0.ext === '.zip' && {
          label: 'Распаковать',
          icon: 'package-open',
          onClick: () => N(p0),
        },
        !p0.isDir &&
          [
            '.mp4',
            '.mp3',
            '.wav',
            '.mkv',
            '.avi',
            '.mov',
            '.webm',
            '.flac',
            '.m4a',
            '.ogg',
            '.aac',
            '.wmv',
          ].includes(p0.ext?.toLowerCase()) && {
            label: 'Конвертировать медиа',
            icon: 'film',
            onClick: () =>
              navigate('filetools', {
                tool: 'convert',
                path: p0.path,
              }),
          },
        !p0.isDir && {
          label: 'Хэш-суммы',
          icon: 'fingerprint',
          onClick: () =>
            navigate('filetools', {
              tool: 'hash',
              path: p0.path,
            }),
        },
        p0.isDir && {
          label: 'Открыть как проект',
          icon: 'folder-git-2',
          onClick: () =>
            navigate('projects', {
              add: p0.path,
            }),
        },
        p0.isDir && {
          label: 'Анализ места',
          icon: 'chart-pie',
          onClick: () =>
            navigate('space', {
              path: p0.path,
            }),
        },
        {
          label: 'Свойства',
          icon: 'info',
          onClick: () => k(p0),
        },
        '-',
        {
          label: 'В корзину',
          icon: 'trash-2',
          key: 'Del',
          danger: true,
          onClick: () => C(false),
        },
        {
          label: 'Удалить навсегда',
          icon: 'trash',
          key: 'Shift+Del',
          danger: true,
          onClick: () => C(true),
        },
      ]);
    }
    exListElement.addEventListener('contextmenu', (event) => {
      if (event.target.closest('tr, .ex-cell')) return;
      ctxMenu(event, [
        {
          label: 'Новая папка',
          icon: 'folder-plus',
          onClick: V,
        },
        {
          label: 'Новый файл',
          icon: 'file-plus',
          onClick: a,
        },
        state.clipboard && {
          label: 'Вставить',
          icon: 'clipboard-paste',
          onClick: w,
        },
        {
          label: 'Обновить',
          icon: 'refresh-cw',
          onClick: s,
        },
        {
          label: 'Открыть терминал здесь',
          icon: 'terminal',
          onClick: () =>
            api.post('/projects/open', {
              path: X().path,
              target: 'terminal',
            }),
        },
        {
          label: 'Добавить в избранное',
          icon: 'star',
          onClick: () => e(X().path),
        },
      ]);
    });
    exListElement.addEventListener('click', (event) => {
      !event.target.closest('tr, .ex-cell') && state.selected.size && (state.selected.clear(), H(), v());
    });
    root.addEventListener('keydown', (event) => {
      if (event.target.tagName === 'INPUT' || event.target.tagName === 'TEXTAREA') return;
      const key = event.key;
      if (key === 'Backspace') i();
      else {
        if (event.altKey && key === 'ArrowLeft') U();
        else {
          if (event.altKey && key === 'ArrowRight') f();
          else {
            if (key === 'F5') s();
            else {
              if (key === 'F2') d();
              else {
                if (key === 'Delete') C(event.shiftKey);
                else {
                  if (key === 'Enter') {
                    const p0 = G()[0];
                    if (p0) t(p0);
                  } else {
                    if (event.ctrlKey && keyOf(event) === 'c') L(false);
                    else {
                      if (event.ctrlKey && keyOf(event) === 'x') L(true);
                      else {
                        if (event.ctrlKey && keyOf(event) === 'v') w();
                        else {
                          if (event.ctrlKey && keyOf(event) === 'a')
                            ((state.selected = new Set(state.items.map((p1) => p1.path))), H());
                          else {
                            if (event.ctrlKey && keyOf(event) === 't')
                              (state.tabs.push({
                                path: X().path,
                                back: [],
                                fwd: [],
                              }),
                                (state.active = state.tabs.length - 1),
                                s());
                            else return;
                          }
                        }
                      }
                    }
                  }
                }
              }
            }
          }
        }
      }
      event.preventDefault();
    });
    function e(T) {
      if (!state.favorites.includes(T)) state.favorites.push(T);
      localStorage.setItem('explorer-favs', JSON.stringify(state.favorites));
      b();
    }
    async function b() {
      const [{ places: places, clouds: clouds }, p0] = await Promise.all([
          api.get('/fs/places'),
          api.get('/fs/drives'),
        ]),
        p1 = (p2, p3, p4, p5, p6) =>
          h(
            'div',
            {
              class: 'item',
              title: p4,
              onClick: () => F(p4),
              onContextmenu: p6,
            },
            icon(p2),
            h(
              'span',
              {
                class: 'ellipsis',
              },
              p3
            ),
            p5
              ? h(
                  'span',
                  {
                    class: 'meta',
                  },
                  p5
                )
              : null
          );
      clear(
        exSideElement,
        h(
          'div',
          {
            class: 'ex-side-title',
          },
          'Быстрый доступ'
        ),
        h(
          'div',
          {
            class: 'list',
          },
          places.map((p2) => p1(p2.icon, p2.name, p2.path))
        ),
        state.favorites.length
          ? [
              h(
                'div',
                {
                  class: 'ex-side-title',
                },
                'Избранное'
              ),
              h(
                'div',
                {
                  class: 'list',
                },
                state.favorites.map((p2) =>
                  p1('star', baseName(p2), p2, null, (p3) =>
                    ctxMenu(p3, [
                      {
                        label: 'Убрать из избранного',
                        icon: 'star-off',
                        onClick: () => {
                          state.favorites = state.favorites.filter((p4) => p4 !== p2);
                          localStorage.setItem('explorer-favs', JSON.stringify(state.favorites));
                          b();
                        },
                      },
                    ])
                  )
                )
              ),
            ]
          : null,
        h(
          'div',
          {
            class: 'ex-side-title',
          },
          'Диски'
        ),
        h(
          'div',
          {
            class: 'list',
          },
          p0
            .filter((p2) => p2.ready)
            .map((p2) =>
              h(
                'div',
                {
                  class: 'item col ex-drive',
                  onClick: () => F(p2.name),
                },
                h(
                  'div',
                  {
                    class: 'row',
                  },
                  icon(
                    p2.type === 'Removable' ? 'usb' : p2.type === 'Network' ? 'network' : 'hard-drive'
                  ),
                  h(
                    'span',
                    {
                      class: 'ellipsis grow',
                    },
                    (p2.label || 'Диск') +
                      ' (' +
                      (OS === 'win' ? p2.name.replace('\\', '') : p2.name) +
                      ')'
                  )
                ),
                h(
                  'div',
                  {
                    class: 'progress',
                    style: {
                      width: '100%',
                    },
                  },
                  h('i', {
                    style: {
                      width: 100 - (p2.free / p2.total) * 100 + '%',
                      background: p2.free / p2.total < 0.1 ? 'var(--danger)' : undefined,
                    },
                  })
                ),
                h(
                  'div',
                  {
                    class: 'tiny muted',
                  },
                  bytes(p2.free) + ' свободно из ' + bytes(p2.total)
                )
              )
            )
        ),
        clouds.length
          ? [
              h(
                'div',
                {
                  class: 'ex-side-title',
                },
                'Облака'
              ),
              h(
                'div',
                {
                  class: 'list',
                },
                clouds.map((p2) => p1('cloud', p2.name, p2.path))
              ),
            ]
          : null
      );
    }
    this.go = F;
    this.search = (T) => {
      P.value = T;
      M(T);
    };
    b();
    await s();
    this.mountedPath = params.path;
  },
  show(params) {
    if (params?.path && params.path !== this.mountedPath) this.go?.(params.path);
    this.mountedPath = null;
    if (params?.search) this.search?.(params.search);
  },
};
