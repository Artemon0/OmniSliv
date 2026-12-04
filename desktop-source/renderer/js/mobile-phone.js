import { h, clear, icon, btn, toast, bytes, dateTime, seg } from './ui.js';
const native = window.OmniNative || null,
  cbs = new Map();
let seq = 0;
window.__omniCb = (l, D) => {
  const W = cbs.get(l);
  if (!W) return;
  const parsed = JSON.parse(D);
  if (parsed.type === 'progress') return W.progress?.(parsed);
  cbs.delete(l);
  W.resolve(parsed);
};
const accessFns = new Set();
window.__omniAccess = (o) => accessFns.forEach((l) => l(o));
function call(o, ...l) {
  return new Promise((D) => {
    const W = 'c' + ++seq;
    cbs.set(W, {
      resolve: D,
    });
    native[o](...l, W);
  });
}
async function callData(o, ...l) {
  const D = await call(o, ...l);
  if (!D.ok) throw new Error(D.error || 'Ошибка');
  return D.data;
}
const thumb = (o, l = 256) => '/__phone/thumb?u=' + encodeURIComponent(o) + '&s=' + l,
  full = (o) => '/__phone/file?u=' + encodeURIComponent(o),
  isImage = (o) => /^image\//.test(o || ''),
  isVideo = (o) => /^video\//.test(o || '');
export function sendToPc(o) {
  if (!o.length) return;
  const l = h('i', {
      style: {
        width: '0%',
      },
    }),
    D = h(
      'div',
      {
        class: 'small',
      },
      'Отправляю на ПК: 0 из ' + o.length + '…'
    ),
    mSendboxElement = h(
      'div',
      {
        class: 'm-sendbox card col',
        style: {
          gap: '6px',
        },
      },
      D,
      h(
        'div',
        {
          class: 'progress',
        },
        l
      )
    );
  document.body.appendChild(mSendboxElement);
  return new Promise((J) => {
    const z = 'c' + ++seq;
    cbs.set(z, {
      progress: (P) => {
        const n = P.total > 0 ? P.sent / P.total : 0;
        l.style.width = Math.round(((P.i + n) / P.n) * 100) + '%';
        D.textContent =
          'Отправляю на ПК: ' +
          (P.i + 1) +
          ' из ' +
          P.n +
          ' · ' +
          bytes(P.sent) +
          (P.total > 0 ? ' из ' + bytes(P.total) : '');
      },
      resolve: (P) => {
        mSendboxElement.remove();
        if (P.ok)
          (toast(
            'Отправлено на ПК: ' + P.paths.length,
            'Папка «Загрузки\\OmniDesk\\С телефона» на компьютере',
            'success'
          ),
            native.vibrate?.(30));
        else
          toast(
            'Не всё отправилось',
            '' + P.error + (P.sent ? ' (отправлено ' + P.sent + ')' : ''),
            'error'
          );
        J(P);
      },
    });
    native.sendToPc(JSON.stringify(o), z);
  });
}
function viewer(o, l) {
  const mViewerElement = h(
      'div',
      {
        class: 'm-viewer',
      },
      h('img', {
        src: full(o.target),
        alt: '',
      }),
      h(
        'div',
        {
          class: 'm-viewer-bar',
        },
        h(
          'div',
          {
            class: 'small ellipsis grow',
          },
          o.name
        ),
        btn('На ПК', {
          cls: 'sm primary',
          icon: 'monitor-up',
          onClick: () => sendToPc([o.target]),
        }),
        btn('', {
          cls: 'sm',
          icon: 'share-2',
          title: 'Поделиться',
          onClick: () => native.fileShare(JSON.stringify([o.target])),
        }),
        btn('', {
          cls: 'sm',
          icon: 'external-link',
          title: 'Открыть в другом приложении',
          onClick: () => native.fileOpen(o.target),
        }),
        btn('', {
          cls: 'sm',
          icon: 'x',
          title: 'Закрыть',
          onClick: () => W(),
        })
      )
    ),
    W = () => {
      mViewerElement.remove();
      l?.();
    };
  document.body.appendChild(mViewerElement);
  return W;
}
function noApp(o) {
  clear(
    o,
    h(
      'div',
      {
        class: 'm-page',
      },
      h(
        'div',
        {
          class: 'card small muted',
        },
        'Доступно в приложении OmniDesk для Android.'
      )
    )
  );
}
export const gallery = {
  title: 'Галерея',
  async mount(root) {
    if (!native?.mediaList) return noApp(root);
    let l = 'image',
      D = '',
      W = [],
      J = 0,
      z = false,
      P = null;
    const n = new Set(),
      S = h('div', {
        class: 'col',
        style: {
          gap: '8px',
        },
      }),
      mGalleryElement = h('div', {
        class: 'm-gallery',
      }),
      g = h('div', {
        class: 'small muted',
        style: {
          textAlign: 'center',
          padding: '12px',
        },
      });
    clear(
      root,
      h(
        'div',
        {
          class: 'm-page',
        },
        S,
        mGalleryElement,
        g
      )
    );
    const m = async () => {
        const s = await callData('mediaAlbums', l).catch(() => []),
          M = h(
            'select',
            {
              class: 'input',
              onChange: (I) => {
                D = I.target.value;
                U();
              },
            },
            h(
              'option',
              {
                value: '',
              },
              'Все ' + (l === 'video' ? 'видео' : 'фото')
            ),
            s.map((I) =>
              h(
                'option',
                {
                  value: I.name,
                  selected: I.name === D,
                },
                I.name + ' (' + I.count + ')'
              )
            )
          );
        clear(
          S,
          seg(
            [
              ['image', 'Фото'],
              ['video', 'Видео'],
            ],
            l,
            (I) => {
              l = I;
              D = '';
              m();
              U();
            }
          ),
          M,
          n.size
            ? h(
                'div',
                {
                  class: 'row',
                  style: {
                    gap: '6px',
                    alignItems: 'center',
                  },
                },
                h(
                  'b',
                  {
                    class: 'grow',
                  },
                  'Выбрано: ' + n.size
                ),
                btn('На ПК', {
                  cls: 'sm primary',
                  icon: 'monitor-up',
                  onClick: async () => {
                    await sendToPc([...n]);
                    n.clear();
                    m();
                    X();
                  },
                }),
                btn('', {
                  cls: 'sm',
                  icon: 'share-2',
                  onClick: () => native.fileShare(JSON.stringify([...n])),
                }),
                btn('', {
                  cls: 'sm',
                  icon: 'x',
                  onClick: () => {
                    n.clear();
                    m();
                    X();
                  },
                })
              )
            : null
        );
      },
      x = (s) => {
        s.uri = s.uri || s.target;
        let M = 0,
          I = false;
        const u = h(
            'div',
            {
              class: ['m-gcell', n.has(s.uri) && 'sel'],
            },
            h('img', {
              src: thumb(s.uri),
              loading: 'lazy',
              alt: '',
            }),
            s.duration
              ? h(
                  'span',
                  {
                    class: 'm-gdur',
                  },
                  Math.floor(s.duration / 60000) +
                    ':' +
                    String(Math.floor(s.duration / 1000) % 60).padStart(2, '0')
                )
              : null,
            n.size
              ? h(
                  'span',
                  {
                    class: 'm-gcheck',
                  },
                  icon(n.has(s.uri) ? 'check-circle-2' : 'circle', 18)
                )
              : null
          ),
          q = () => {
            n.has(s.uri) ? n.delete(s.uri) : n.add(s.uri);
            native.vibrate?.(10);
            m();
            X();
          };
        u.addEventListener('pointerdown', () => {
          I = false;
          M = setTimeout(() => {
            I = true;
            q();
          }, 450);
        });
        u.addEventListener('pointerup', () => clearTimeout(M));
        u.addEventListener('pointercancel', () => clearTimeout(M));
        u.addEventListener('click', () => {
          if (I) return;
          if (n.size) return q();
          if (isVideo(s.mime)) return native.fileOpen(s.uri);
          P = viewer(
            {
              target: s.uri,
              name: s.name,
            },
            () => {
              P = null;
            }
          );
        });
        return u;
      },
      X = () => clear(mGalleryElement, W.map(x)),
      F = async () => {
        if (z || (W.length && W.length >= J)) return;
        z = true;
        g.textContent = 'Загружаю…';
        try {
          const s = await callData('mediaList', l, W.length, 120, D);
          J = s.total;
          W.push(...s.items);
          mGalleryElement.append(...s.items.map(x));
          g.textContent = W.length
            ? W.length < J
              ? ''
              : J + ' ' + (l === 'video' ? 'видео' : 'фото')
            : 'Здесь пусто';
        } catch (error) {
          g.textContent = error.message;
        }
        z = false;
      },
      U = () => {
        W = [];
        J = 0;
        clear(mGalleryElement);
        F();
      },
      f = async () => {
        if (!native.pickMedia)
          return toast('Обновите приложение', 'Выбор без доступа есть в версии 0.1.2', 'info');
        const s = await call('pickMedia'),
          M = s.ok ? s.data : [];
        if (!M.length) return;
        W = M.map((I) => ({
          ...I,
          picked: true,
        }));
        J = W.length;
        n.clear();
        M.forEach((I) => n.add(I.uri));
        clear(
          S,
          h(
            'div',
            {
              class: 'row',
              style: {
                gap: '6px',
                alignItems: 'center',
              },
            },
            h(
              'b',
              {
                class: 'grow',
              },
              'Выбрано: ' + M.length
            ),
            btn('На ПК', {
              cls: 'sm primary',
              icon: 'monitor-up',
              onClick: () => sendToPc(M.map((I) => I.uri)),
            }),
            btn('', {
              cls: 'sm',
              icon: 'share-2',
              onClick: () => native.fileShare(JSON.stringify(M.map((I) => I.uri))),
            }),
            btn('Выбрать другие', {
              cls: 'sm',
              onClick: f,
            })
          )
        );
        X();
        g.textContent = '';
      },
      i = async () => {
        const s = native.filesAccess();
        if (s === 'none') {
          clear(mGalleryElement);
          g.textContent = '';
          clear(
            S,
            h(
              'div',
              {
                class: 'card col',
                style: {
                  gap: '10px',
                },
              },
              h('b', 'Нужен доступ к фото и видео'),
              h(
                'div',
                {
                  class: 'small muted',
                },
                'Фото никуда не уходят, пока вы сами не нажмёте «На ПК». В окне Android выберите «Разрешить все» — тогда видна вся галерея.'
              ),
              btn('Разрешить доступ', {
                cls: 'primary',
                icon: 'image',
                onClick: () => native.filesRequest('media'),
              }),
              h(
                'div',
                {
                  class: 'tiny muted',
                },
                'Окно не появляется? Android перестаёт спрашивать после отказа — откройте настройки: «Разрешения» → «Фото и видео» → «Разрешить все».'
              ),
              btn('Открыть настройки разрешений', {
                cls: 'sm',
                icon: 'settings',
                onClick: () => native.filesRequest('settings'),
              }),
              h(
                'div',
                {
                  class: 'tiny muted',
                },
                'Или без всякого доступа — выберите нужные фото в окне Android:'
              ),
              btn('Выбрать фото вручную', {
                cls: 'sm',
                icon: 'images',
                onClick: f,
              })
            )
          );
          return;
        }
        await m();
        if (s === 'partial')
          S.prepend(
            h(
              'div',
              {
                class: 'banner',
                style: {
                  flexWrap: 'wrap',
                  gap: '8px',
                },
              },
              icon('info'),
              h(
                'div',
                {
                  class: 'grow small',
                },
                'Видны только фото, которые вы выбрали в окне Android.'
              ),
              btn('Выбрать ещё', {
                cls: 'sm',
                onClick: () => native.filesRequest('media'),
              }),
              btn('Разрешить все', {
                cls: 'sm',
                onClick: () => native.filesRequest('settings'),
              })
            )
          );
        U();
      };
    accessFns.add(() => i());
    document.getElementById('content').addEventListener(
      'scroll',
      (event) => {
        const target = event.target;
        if (
          root.classList.contains('active') &&
          target.scrollTop + target.clientHeight > target.scrollHeight - 600
        )
          F();
      },
      {
        passive: true,
      }
    );
    this.back = () => {
      if (P) return (P(), true);
      if (n.size) return (n.clear(), m(), X(), true);
      return false;
    };
    i();
  },
};
const FILE_ICON = (o) =>
  o.dir
    ? 'folder'
    : isImage(o.mime)
      ? 'image'
      : isVideo(o.mime)
        ? 'film'
        : /^audio\//.test(o.mime)
          ? 'music'
          : /pdf/.test(o.mime)
            ? 'file-text'
            : /zip|rar|7z|compressed/.test(o.mime)
              ? 'file-archive'
              : /android\.package/.test(o.mime)
                ? 'package'
                : 'file';
export const files = {
  title: 'Файлы телефона',
  async mount(root) {
    if (!native?.filesList) return noApp(root);
    let l = null,
      D = null;
    const W = new Set(),
      mPageElement = h('div', {
        class: 'm-page',
      });
    clear(root, mPageElement);
    const z = async (S) => {
        try {
          l = await callData('filesList', S || '');
          W.clear();
          P();
          document.getElementById('content').scrollTop = 0;
        } catch (error) {
          toast('Не открылось', error.message, 'error');
        }
      },
      P = () => {
        const S = l.path.slice(l.root.length).split('/').filter(Boolean),
          mCrumbsElement = h(
            'div',
            {
              class: 'm-crumbs',
            },
            h(
              'button',
              {
                type: 'button',
                onClick: () => z(''),
              },
              icon('smartphone', 15),
              'Телефон'
            ),
            S.map((m, x) => [
              h(
                'span',
                {
                  class: 'muted',
                },
                '›'
              ),
              h(
                'button',
                {
                  type: 'button',
                  onClick: () => z(l.root + '/' + S.slice(0, x + 1).join('/')),
                },
                m
              ),
            ])
          ),
          g = l.items.map((m) => {
            let x = 0,
              X = false;
            const F = h(
                'div',
                {
                  class: ['m-frow', W.has(m.path) && 'sel'],
                },
                isImage(m.mime)
                  ? h('img', {
                      class: 'm-fthumb',
                      src: thumb(m.path, 96),
                      loading: 'lazy',
                      alt: '',
                    })
                  : h(
                      'span',
                      {
                        class: 'm-fic',
                      },
                      icon(FILE_ICON(m), 20)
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
                      class: 'ellipsis',
                    },
                    m.name
                  ),
                  h(
                    'div',
                    {
                      class: 'tiny muted',
                    },
                    m.dir ? m.size + ' элементов' : bytes(m.size) + ' · ' + dateTime(m.modified)
                  )
                ),
                W.size && !m.dir
                  ? icon(W.has(m.path) ? 'check-circle-2' : 'circle', 18)
                  : m.dir
                    ? icon('chevron-right', 16)
                    : null
              ),
              U = () => {
                if (m.dir) return;
                W.has(m.path) ? W.delete(m.path) : W.add(m.path);
                native.vibrate?.(10);
                P();
              };
            F.addEventListener('pointerdown', () => {
              X = false;
              x = setTimeout(() => {
                X = true;
                U();
              }, 450);
            });
            F.addEventListener('pointerup', () => clearTimeout(x));
            F.addEventListener('pointercancel', () => clearTimeout(x));
            F.addEventListener('click', () => {
              if (X) return;
              if (W.size && !m.dir) return U();
              if (m.dir) return z(m.path);
              if (isImage(m.mime)) {
                D = viewer(
                  {
                    target: m.path,
                    name: m.name,
                  },
                  () => {
                    D = null;
                  }
                );
                return;
              }
              native.fileOpen(m.path);
            });
            return F;
          });
        clear(
          mPageElement,
          mCrumbsElement,
          h(
            'div',
            {
              class: 'tiny muted',
            },
            'Свободно ' + bytes(l.free) + ' из ' + bytes(l.total) + ' · долгое нажатие — выбрать файлы'
          ),
          W.size
            ? h(
                'div',
                {
                  class: 'row',
                  style: {
                    gap: '6px',
                    alignItems: 'center',
                  },
                },
                h(
                  'b',
                  {
                    class: 'grow',
                  },
                  'Выбрано: ' + W.size
                ),
                btn('На ПК', {
                  cls: 'sm primary',
                  icon: 'monitor-up',
                  onClick: async () => {
                    await sendToPc([...W]);
                    W.clear();
                    P();
                  },
                }),
                btn('', {
                  cls: 'sm',
                  icon: 'share-2',
                  onClick: () => native.fileShare(JSON.stringify([...W])),
                }),
                btn('', {
                  cls: 'sm',
                  icon: 'x',
                  onClick: () => {
                    W.clear();
                    P();
                  },
                })
              )
            : null,
          h(
            'div',
            {
              class: 'card m-flist',
            },
            g.length
              ? g
              : h(
                  'div',
                  {
                    class: 'small muted',
                    style: {
                      padding: '12px',
                    },
                  },
                  'Папка пуста'
                )
          )
        );
      },
      n = () => {
        if (native.filesAccess() !== 'full') {
          clear(
            mPageElement,
            h(
              'div',
              {
                class: 'card col',
                style: {
                  gap: '8px',
                },
              },
              h('b', 'Нужен доступ ко всем файлам'),
              h(
                'div',
                {
                  class: 'small muted',
                },
                'Чтобы показывать папки телефона (Загрузки, Документы, Telegram…), Android просит «Доступ ко всем файлам». Включите его для OmniDesk на открывшемся экране и вернитесь назад.'
              ),
              btn('Открыть настройки доступа', {
                cls: 'primary',
                icon: 'folder-open',
                onClick: () => native.filesRequest('full'),
              })
            )
          );
          return;
        }
        z(l?.path || '');
      };
    accessFns.add(() => {
      if (!l) n();
    });
    this.back = () => {
      if (D) return (D(), true);
      if (W.size) return (W.clear(), P(), true);
      if (l?.parent) return (z(l.parent), true);
      return false;
    };
    n();
  },
};
