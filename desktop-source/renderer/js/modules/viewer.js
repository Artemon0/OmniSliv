import { api, qs } from '../api.js';
import {
  h,
  clear,
  icon,
  btn,
  iconBtn,
  bytes,
  guard,
  toast,
  confirmDialog,
  renderMd,
  escapeHtml,
  pickFiles,
  dateTime,
  fileIcon,
  keyOf,
  searchSelect,
} from '../ui.js';
import { loadMonaco, monacoTheme, langFor } from '../monaco.js';
const IMG = ['png', 'jpg', 'jpeg', 'gif', 'webp', 'bmp', 'svg', 'ico', 'avif'],
  VIDEO = ['mp4', 'webm', 'mkv', 'mov', 'm4v', 'ogv'],
  AUDIO = ['mp3', 'wav', 'ogg', 'flac', 'm4a', 'aac', 'opus'],
  fileUrl = (o) =>
    'file:///' +
    o
      .replace(/\\/g, '/')
      .split('/')
      .map(encodeURIComponent)
      .join('/')
      .replace(/^([A-Za-z])%3A/, '$1:'),
  extOf = (o) => (o.split(/[\\/]/).pop().split('.').pop() || '').toLowerCase(),
  docs = [];
let active = -1;
export default {
  async mount(root, { params: params }) {
    const vwTabsElement = h('div', {
        class: 'vw-tabs',
      }),
      W = h('div', {
        class: 'toolbar',
      }),
      vwStageElement = h('div', {
        class: 'vw-stage',
      }),
      exStatusElement = h('div', {
        class: 'ex-status vw-status',
      });
    let P = null,
      n = null;
    clear(
      root,
      h(
        'div',
        {
          class: 'vw',
        },
        vwTabsElement,
        W,
        vwStageElement,
        exStatusElement
      )
    );
    const S = async () => {
      if (P) return P;
      n = await loadMonaco();
      const vwEditorElement = h('div', {
        class: 'vw-editor',
      });
      P = n.editor.create(vwEditorElement, {
        theme: monacoTheme(),
        automaticLayout: true,
        fontFamily: 'Cascadia Code, JetBrains Mono, Consolas, monospace',
        fontSize: 13.5,
        minimap: {
          enabled: true,
        },
        smoothScrolling: true,
        cursorSmoothCaretAnimation: 'on',
        renderWhitespace: 'selection',
        bracketPairColorization: {
          enabled: true,
        },
        stickyScroll: {
          enabled: true,
        },
        wordWrap: 'off',
        scrollBeyondLastLine: false,
      });
      P.host = vwEditorElement;
      P.addCommand(n.KeyMod.CtrlCmd | n.KeyCode.KeyS, () => U());
      P.onDidChangeCursorPosition(f);
      new MutationObserver(() => n.editor.setTheme(monacoTheme())).observe(document.documentElement, {
        attributes: true,
        attributeFilter: ['data-theme'],
      });
      return P;
    };
    async function j(Q) {
      const K = docs.findIndex((G) => G.path.toLowerCase() === Q.toLowerCase());
      if (K >= 0) return g(K);
      const Z = extOf(Q),
        Y = {
          path: Q,
          ext: Z,
          dirty: false,
        };
      if (IMG.includes(Z)) Y.kind = 'image';
      else {
        if (VIDEO.includes(Z)) Y.kind = 'video';
        else {
          if (AUDIO.includes(Z)) Y.kind = 'audio';
          else {
            if (Z === 'pdf') Y.kind = 'pdf';
            else {
              if (
                Z === 'zip' ||
                Z === 'jar' ||
                Z === 'nupkg' ||
                Z === 'docx' ||
                Z === 'xlsx' ||
                Z === 'apk'
              )
                Y.kind = 'zip';
              else {
                const G = await guard(() =>
                  api.get(
                    '/fs/read?' +
                      qs({
                        path: Q,
                      })
                  )
                );
                if (!G) return;
                if (G.binary) Y.kind = 'hex';
                else {
                  Y.kind = 'text';
                  Y.encoding = G.encoding;
                  Y.truncated = G.truncated;
                  Y.size = G.size;
                  await S();
                  Y.model = n.editor.createModel(G.text, langFor(Q), n.Uri.file(Q));
                  Y.saved = Y.model.getAlternativeVersionId();
                  Y.model.onDidChangeContent(() => {
                    Y.dirty = Y.model.getAlternativeVersionId() !== Y.saved;
                    X();
                    if (Y.mdPreview) i(Y);
                  });
                  if (Z === 'md' || Z === 'markdown') Y.mdPreview = true;
                  if (Z === 'csv' || Z === 'tsv') Y.csv = false;
                }
              }
            }
          }
        }
      }
      docs.push(Y);
      g(docs.length - 1);
      try {
        const t = JSON.parse(localStorage.getItem('viewer-recent') || '[]').filter((A) => A !== Q);
        localStorage.setItem('viewer-recent', JSON.stringify([Q, ...t].slice(0, 20)));
      } catch {}
    }
    function g(Q) {
      active = Q;
      X();
      y();
    }
    async function m(Q) {
      const r = docs[Q];
      if (
        r.dirty &&
        !(await confirmDialog('Файл «' + x(r.path) + '» изменён. Закрыть без сохранения?', {
          ok: 'Закрыть',
          danger: true,
        }))
      )
        return;
      r.model?.dispose();
      docs.splice(Q, 1);
      active = Math.min(active, docs.length - 1);
      X();
      y();
    }
    const x = (Q) => Q.split(/[\\/]/).pop();
    function X() {
      clear(
        vwTabsElement,
        docs.map((Q, r) =>
          h(
            'div',
            {
              class: ['ex-tab', r === active && 'active'],
              title: Q.path,
              onClick: () => g(r),
              onAuxclick: (K) => K.button === 1 && m(r),
            },
            fileIcon({
              path: Q.path,
              ext: '.' + Q.ext,
              isDir: false,
            }),
            h(
              'span',
              {
                class: 'ellipsis',
              },
              x(Q.path)
            ),
            Q.dirty
              ? h('span', {
                  class: 'vw-dot',
                })
              : null,
            h(
              'span',
              {
                class: 'x',
                onClick: (event) => {
                  event.stopPropagation();
                  m(r);
                },
              },
              icon('x', 12)
            )
          )
        ),
        h(
          'div',
          {
            class: 'ex-tab add',
            title: 'Открыть файл (Ctrl+O)',
            onClick: F,
          },
          icon('plus', 14)
        )
      );
    }
    async function F() {
      const Q = await pickFiles({
        multi: true,
        title: 'Открыть файлы',
      });
      for (const r of Q) await j(r);
    }
    async function U(Q = false) {
      const r = docs[active];
      if (!r?.model) return;
      let path = r.path;
      if (Q) {
        path = await window.omni.invoke('dialog:save', {
          defaultPath: r.path,
        });
        if (!path) return;
      }
      if (
        r.truncated &&
        !Q &&
        !(await confirmDialog(
          'Файл был открыт не полностью (слишком большой). Сохранение перезапишет его укороченной версией. Продолжить?',
          {
            danger: true,
          }
        ))
      )
        return;
      const Z = await guard(() =>
        api.post('/fs/write', {
          path: path,
          text: r.model.getValue(),
          encoding: r.encoding === 'utf-8' ? null : r.encoding,
        })
      );
      Z &&
        ((r.path = path),
        (r.saved = r.model.getAlternativeVersionId()),
        (r.dirty = false),
        X(),
        toast('Сохранено', path, 'success', null, 1500));
    }
    function f() {
      const Q = docs[active];
      if (!Q) return clear(exStatusElement, 'Нет открытых файлов');
      const r = [Q.path];
      if (Q.kind === 'text' && P) {
        const K = P.getPosition();
        r.push(
          'Стр ' + K?.lineNumber + ', стлб ' + K?.column,
          Q.model.getLanguageId(),
          (Q.encoding || 'utf-8').toUpperCase(),
          Q.model.getLineCount() + ' строк'
        );
        if (Q.truncated) r.push('⚠ открыт частично');
      }
      clear(exStatusElement, r.join('   ·   '));
    }
    function i(Q) {
      if (Q.mdEl) renderMd(Q.mdEl, Q.model.getValue());
    }
    function s(Q) {
      const r = [
          iconBtn('folder-open', 'Открыть файл (Ctrl+O)', F),
          Q
            ? iconBtn('folder-search', 'Показать в папке', () =>
                window.omni.invoke('shell:show', Q.path)
              )
            : null,
          Q
            ? iconBtn('app-window', 'Открыть в системной программе', () =>
                window.omni.invoke('shell:open', Q.path)
              )
            : null,
        ],
        K = [];
      if (Q?.kind === 'text') {
        K.push(
          h('div', {
            class: 'sep-v',
          }),
          btn('Сохранить', {
            cls: 'sm',
            icon: 'save',
            onClick: () => U(),
          }),
          btn('Сохранить как', {
            cls: 'sm',
            onClick: () => U(true),
          }),
          iconBtn('wrap-text', 'Перенос строк', () =>
            P.updateOptions({
              wordWrap: P.getRawOptions().wordWrap === 'on' ? 'off' : 'on',
            })
          ),
          iconBtn('search', 'Найти (Ctrl+F)', () => P.getAction('actions.find').run()),
          iconBtn('replace', 'Заменить (Ctrl+H)', () =>
            P.getAction('editor.action.startFindReplaceAction').run()
          ),
          iconBtn('align-left', 'Форматировать документ', () =>
            P.getAction('editor.action.formatDocument')?.run()
          )
        );
        if (Q.mdPreview !== undefined)
          K.push(
            btn(Q.mdPreview ? 'Скрыть превью' : 'Превью Markdown', {
              cls: 'sm',
              icon: 'eye',
              onClick: () => {
                Q.mdPreview = !Q.mdPreview;
                y();
              },
            })
          );
        if (Q.ext === 'json')
          K.push(
            btn('Форматировать JSON', {
              cls: 'sm',
              icon: 'braces',
              onClick: () => {
                try {
                  Q.model.setValue(JSON.stringify(JSON.parse(Q.model.getValue()), null, 2));
                } catch (error) {
                  toast('Неверный JSON', error.message, 'error');
                }
              },
            })
          );
        if (Q.csv !== undefined)
          K.push(
            btn(Q.csv ? 'Как текст' : 'Как таблица', {
              cls: 'sm',
              icon: 'table',
              onClick: () => {
                Q.csv = !Q.csv;
                y();
              },
            })
          );
        if (['html', 'htm', 'svg'].includes(Q.ext))
          K.push(
            btn('Открыть в браузере', {
              cls: 'sm',
              icon: 'globe',
              onClick: () => window.omni.invoke('shell:open', Q.path),
            })
          );
        K.push(
          h('div', {
            class: 'grow',
          }),
          M(Q)
        );
      }
      Q?.kind === 'image' &&
        K.push(
          h('div', {
            class: 'sep-v',
          }),
          iconBtn('zoom-in', 'Приблизить', () => u(1.25)),
          iconBtn('zoom-out', 'Отдалить', () => u(0.8)),
          iconBtn('maximize', 'По размеру', () => u(0)),
          iconBtn('rotate-cw', 'Повернуть', () => {
            Q.rot = ((Q.rot || 0) + 90) % 360;
            q();
          })
        );
      clear(W, r, K);
    }
    function M(Q) {
      const r = n.languages
        .getLanguages()
        .map((K) => [
          K.id,
          K.aliases?.[0] || K.id,
          [K.id, ...(K.aliases || []), ...(K.extensions || [])].join(' '),
        ])
        .sort((left, right) => left[1].localeCompare(right[1]));
      return searchSelect(
        r,
        Q.model.getLanguageId(),
        (K) => {
          n.editor.setModelLanguage(Q.model, K);
          f();
        },
        {
          placeholder: 'Язык…',
          width: '170px',
        }
      );
    }
    let I = null;
    const u = (Q) => {
        const r = docs[active];
        r.zoom = Q === 0 ? null : (r.zoom || 1) * Q;
        q();
      },
      q = () => {
        const Q = docs[active];
        if (!I) return;
        I.style.transform = 'rotate(' + (Q.rot || 0) + 'deg)';
        Q.zoom
          ? ((I.style.maxWidth = 'none'),
            (I.style.maxHeight = 'none'),
            (I.style.width = I.naturalWidth * Q.zoom + 'px'))
          : ((I.style.width = ''), (I.style.maxWidth = '100%'), (I.style.maxHeight = '100%'));
      };
    async function y() {
      const Q = docs[active];
      s(Q);
      f();
      if (!Q) {
        const parsed = JSON.parse(localStorage.getItem('viewer-recent') || '[]'),
          dropHintElement = h(
            'div',
            {
              class: 'drop-hint',
              style: {
                maxWidth: '560px',
                margin: '0 auto',
              },
            },
            icon('file-plus', 34),
            h('h2', 'Открыть файл'),
            h(
              'div',
              'Перетащите файл в окно или выберите его. Поддерживаются исходники 80+ языков, Markdown, JSON, CSV, изображения, видео, аудио, PDF, архивы и бинарные файлы (hex).'
            ),
            h(
              'div',
              {
                class: 'mt',
              },
              btn('Выбрать файлы', {
                cls: 'primary',
                icon: 'folder-open',
                onClick: F,
              })
            )
          );
        return clear(
          vwStageElement,
          h(
            'div',
            {
              class: 'vw-empty',
            },
            dropHintElement,
            parsed.length
              ? h(
                  'div',
                  {
                    class: 'card mt',
                    style: {
                      maxWidth: '560px',
                      margin: '16px auto',
                    },
                  },
                  h('h3', 'Недавние'),
                  h(
                    'div',
                    {
                      class: 'list',
                    },
                    parsed.map((Z) =>
                      h(
                        'div',
                        {
                          class: 'item',
                          onClick: () => j(Z),
                        },
                        icon('file'),
                        h(
                          'span',
                          {
                            class: 'ellipsis',
                          },
                          Z
                        )
                      )
                    )
                  )
                )
              : null
          )
        );
      }
      if (Q.kind === 'text') {
        await S();
        P.setModel(Q.model);
        if (Q.csv) return clear(vwStageElement, H(Q.model.getValue(), Q.ext === 'tsv' ? '\t' : null));
        if (Q.mdPreview)
          ((Q.mdEl = h('div', {
            class: 'vw-md pane',
          })),
            clear(
              vwStageElement,
              h(
                'div',
                {
                  class: 'vw-split',
                },
                P.host,
                Q.mdEl
              )
            ),
            i(Q));
        else clear(vwStageElement, P.host);
        P.layout();
        P.focus();
        return;
      }
      if (Q.kind === 'image')
        return (
          (I = h('img', {
            src: fileUrl(Q.path),
            class: 'vw-img',
            onLoad: () => {
              q();
              exStatusElement.append('   ·   ' + I.naturalWidth + '×' + I.naturalHeight + ' px');
            },
          })),
          clear(
            vwStageElement,
            h(
              'div',
              {
                class: 'vw-center checker',
              },
              I
            )
          )
        );
      if (Q.kind === 'video')
        return clear(
          vwStageElement,
          h(
            'div',
            {
              class: 'vw-center',
            },
            h('video', {
              src: fileUrl(Q.path),
              controls: true,
              autoplay: false,
              class: 'vw-media',
            })
          )
        );
      if (Q.kind === 'audio')
        return clear(
          vwStageElement,
          h(
            'div',
            {
              class: 'vw-center',
            },
            h(
              'div',
              {
                class: 'card col',
                style: {
                  width: '480px',
                  alignItems: 'center',
                },
              },
              icon('music', 48),
              h('b', x(Q.path)),
              h('audio', {
                src: fileUrl(Q.path),
                controls: true,
                style: {
                  width: '100%',
                },
              })
            )
          )
        );
      if (Q.kind === 'pdf')
        return clear(
          vwStageElement,
          h('iframe', {
            src: fileUrl(Q.path),
            class: 'vw-frame',
          })
        );
      if (Q.kind === 'zip') {
        const Z = await guard(() =>
          api.get(
            '/fs/zip?' +
              qs({
                path: Q.path,
              })
          )
        );
        if (!Z) return;
        const Y = Z.reduce((G, t) => G + t.size, 0);
        return clear(
          vwStageElement,
          h(
            'div',
            {
              class: 'pane',
              style: {
                padding: '16px',
              },
            },
            h(
              'div',
              {
                class: 'row mb',
              },
              h('b', Z.length + ' элементов, ' + bytes(Y) + ' в распакованном виде'),
              h('div', {
                class: 'grow',
              }),
              btn('Распаковать рядом', {
                icon: 'package-open',
                onClick: () =>
                  guard(async () =>
                    toast(
                      'Распаковано',
                      (
                        await api.post('/tools/unzip', {
                          path: Q.path,
                        })
                      ).path,
                      'success'
                    )
                  ),
              })
            ),
            h(
              'table',
              {
                class: 'table',
              },
              h(
                'thead',
                h(
                  'tr',
                  h('th', 'Имя'),
                  h(
                    'th',
                    {
                      class: 'num',
                    },
                    'Размер'
                  ),
                  h(
                    'th',
                    {
                      class: 'num',
                    },
                    'Сжато'
                  ),
                  h('th', 'Изменён')
                )
              ),
              h(
                'tbody',
                Z.slice(0, 5000).map((G) =>
                  h(
                    'tr',
                    h(
                      'td',
                      {
                        class: 'mono small',
                      },
                      G.name
                    ),
                    h(
                      'td',
                      {
                        class: 'num',
                      },
                      bytes(G.size)
                    ),
                    h(
                      'td',
                      {
                        class: 'num muted',
                      },
                      bytes(G.compressed)
                    ),
                    h(
                      'td',
                      {
                        class: 'muted small',
                      },
                      dateTime(G.modified)
                    )
                  )
                )
              )
            )
          )
        );
      }
      if (Q.kind === 'hex') return c(Q);
    }
    function H(Q, r) {
      const K = Q.split(/\r?\n/).filter(Boolean).slice(0, 5000);
      r ||= [',', ';', '\t']
        .map((t) => [t, (K[0] || '').split(t).length])
        .sort((left, right) => right[1] - left[1])[0][0];
      const Z = (t) => {
          const A = [];
          let v = '',
            V = false;
          for (let a = 0; a < t.length; a++) {
            const d = t[a];
            if (V) {
              if (d === '"' && t[a + 1] === '"') ((v += '"'), a++);
              else {
                if (d === '"') V = false;
                else v += d;
              }
            } else {
              if (d === '"') V = true;
              else {
                if (d === r) (A.push(v), (v = ''));
                else v += d;
              }
            }
          }
          A.push(v);
          return A;
        },
        [Y, ...G] = K.map(Z);
      return h(
        'div',
        {
          class: 'pane',
          style: {
            padding: '0',
          },
        },
        h(
          'table',
          {
            class: 'table',
          },
          h(
            'thead',
            h(
              'tr',
              h('th', '#'),
              (Y || []).map((t) => h('th', t))
            )
          ),
          h(
            'tbody',
            G.map((t, A) =>
              h(
                'tr',
                h(
                  'td',
                  {
                    class: 'muted small',
                  },
                  A + 1
                ),
                t.map((v) => h('td', v))
              )
            )
          )
        )
      );
    }
    async function c(Q) {
      const K = 4096;
      Q.offset ||= 0;
      const Z = await guard(() =>
        api.get(
          '/fs/bytes?' +
            qs({
              path: Q.path,
              offset: Q.offset,
              length: K,
            })
        )
      );
      if (!Z) return;
      const Y = Uint8Array.from(atob(Z.base64), (t) => t.charCodeAt(0));
      let G = '';
      for (let t = 0; t < Y.length; t += 16) {
        const A = Y.slice(t, t + 16),
          v = [...A]
            .map((a) => a.toString(16).padStart(2, '0'))
            .join(' ')
            .padEnd(47, ' '),
          V = [...A].map((a) => (a >= 32 && a < 127 ? String.fromCharCode(a) : '.')).join('');
        G +=
          '<span class="muted">' +
          (Z.offset + t).toString(16).padStart(8, '0') +
          '</span>  ' +
          v +
          '  <span class="hex-ascii">' +
          escapeHtml(V) +
          '</span>\n';
      }
      clear(
        vwStageElement,
        h(
          'div',
          {
            class: 'pane',
            style: {
              padding: '14px',
            },
          },
          h(
            'div',
            {
              class: 'row mb',
            },
            btn('', {
              icon: 'chevrons-left',
              cls: 'sm icon',
              onClick: () => {
                Q.offset = 0;
                c(Q);
              },
            }),
            btn('', {
              icon: 'chevron-left',
              cls: 'sm icon',
              onClick: () => {
                Q.offset = Math.max(0, Q.offset - K);
                c(Q);
              },
            }),
            h(
              'span',
              {
                class: 'small',
              },
              '0x' +
                Z.offset.toString(16) +
                ' — 0x' +
                (Z.offset + Y.length).toString(16) +
                ' из ' +
                bytes(Z.size)
            ),
            btn('', {
              icon: 'chevron-right',
              cls: 'sm icon',
              onClick: () => {
                Q.offset + K < Z.size && ((Q.offset += K), c(Q));
              },
            }),
            h(
              'span',
              {
                class: 'muted small',
              },
              'Бинарный файл — просмотр в шестнадцатеричном виде'
            )
          ),
          h('pre', {
            class: 'hex',
            html: G,
          })
        )
      );
    }
    root.addEventListener('keydown', (event) => {
      event.ctrlKey && keyOf(event) === 'o' && (event.preventDefault(), F());
      event.ctrlKey && keyOf(event) === 'w' && active >= 0 && (event.preventDefault(), m(active));
    });
    this.open = j;
    X();
    y();
  },
  show(params) {
    if (params?.path) this.open?.(params.path);
  },
};
