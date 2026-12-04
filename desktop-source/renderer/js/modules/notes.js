import { api } from '../api.js';
import { OS } from '../registry.js';
import {
  h,
  clear,
  icon,
  btn,
  iconBtn,
  input,
  debounce,
  relTime,
  renderMd,
  confirmDialog,
  guard,
  toast,
  seg,
  modal,
  ctxMenu,
  copy,
  keyOf,
  select,
  pickFolder,
  pickFiles,
  bytes,
} from '../ui.js';
const COLORS = ['', '#7c5cff', '#3b82f6', '#22c55e', '#f59e0b', '#ef4444', '#ec4899'],
  wikiLinks = (o) =>
    String(o || '').replace(
      /\[\[([^\]|#]+)(?:#[^\]|]*)?(?:\|([^\]]+))?\]\]/g,
      (l, D, W) => '[' + (W || D).trim() + '](#wiki:' + encodeURIComponent(D.trim()) + ')'
    ),
  extractTags = (o) => [
    ...new Set(
      (o.match(/(^|\s)#([\p{L}\d_-]{2,30})/gu) || []).map((l) => l.trim().slice(1).toLowerCase())
    ),
  ],
  fmtSec = (o) => Math.floor(o / 60) + ':' + String(Math.floor(o % 60)).padStart(2, '0'),
  levelPct = (o) =>
    Math.max(0, Math.min(100, ((20 * Math.log10(Math.max(o, 0.00001)) + 60) / 60) * 100)),
  LANGS = [
    ['ru', 'Русский'],
    ['en', 'English'],
    ['uk', 'Українська'],
    ['auto', 'Определять сам'],
  ];
function voiceNotes({ onDone: onDone }) {
  let l = {
      phase: 'idle',
    },
    D = null;
  const element = iconBtn(
      'mic',
      'Голосовая заметка: говорите — текст появится сам (правый клик — микрофон и язык)',
      () => n()
    ),
    ntVoiceElement = h('div', {
      class: 'nt-voice',
      hidden: true,
    }),
    z = () => {
      ntVoiceElement.hidden = element.hidden || (l.phase === 'idle' && !D);
    },
    P = () => {
      element.classList.toggle('rec', l.phase === 'recording');
      if (l.phase === 'recording')
        clear(
          ntVoiceElement,
          h(
            'div',
            {
              class: 'row',
              style: {
                gap: '8px',
              },
            },
            h('span', {
              class: 'nt-voice-dot',
            }),
            h('b', fmtSec(l.seconds || 0)),
            h(
              'div',
              {
                class: 'nt-voice-lvl grow',
              },
              h('i', {
                style: {
                  width: levelPct(l.level || 0) + '%',
                },
              })
            )
          ),
          l.mic
            ? h(
                'div',
                {
                  class: 'tiny muted ellipsis',
                },
                l.mic
              )
            : null,
          h(
            'div',
            {
              class: 'row',
              style: {
                gap: '6px',
              },
            },
            btn('Готово', {
              icon: 'check',
              cls: 'sm primary',
              onClick: () => guard(() => api.post('/voicenotes/stop')),
            }),
            btn('Отмена', {
              cls: 'sm',
              onClick: () => guard(() => api.post('/voicenotes/cancel')),
            })
          )
        );
      else {
        if (l.phase === 'transcribing')
          clear(
            ntVoiceElement,
            h(
              'div',
              {
                class: 'row',
                style: {
                  gap: '8px',
                },
              },
              h('span', {
                class: 'spinner',
              }),
              h('span', 'Распознаю речь…')
            )
          );
        else {
          if (D)
            clear(
              ntVoiceElement,
              h(
                'div',
                {
                  class: 'row',
                  style: {
                    gap: '8px',
                    alignItems: 'flex-start',
                  },
                },
                icon('alert-triangle', 15),
                h(
                  'div',
                  {
                    class: 'grow small',
                  },
                  D
                )
              ),
              h(
                'div',
                {
                  class: 'row',
                  style: {
                    gap: '6px',
                  },
                },
                btn('Выбрать микрофон', {
                  icon: 'settings',
                  cls: 'sm',
                  onClick: () => {
                    D = null;
                    P();
                    j();
                  },
                }),
                btn('Закрыть', {
                  cls: 'sm',
                  onClick: () => {
                    D = null;
                    P();
                  },
                })
              )
            );
          else clear(ntVoiceElement);
        }
      }
      z();
    };
  api.on('voicenote.state', (m) => {
    if (l.phase !== 'idle' && m.phase === 'idle' && m.error) D = m.error;
    l = m;
    P();
  });
  api.on('voicenote.done', (m) => {
    D = null;
    P();
    onDone?.(m.id);
  });
  api
    .get('/voicenotes')
    .then((m) => {
      l = m;
      P();
    })
    .catch(() => {});
  element.addEventListener('contextmenu', (event) => {
    event.preventDefault();
    j();
  });
  async function n() {
    if (l.phase === 'transcribing') return;
    if (l.phase === 'idle') {
      const x = await api.get('/voicenotes').catch(() => null);
      if (x && !x.hasModel) return S();
    }
    D = null;
    const m = await guard(() => api.post('/voicenotes/toggle'));
    m && ((l = m), P());
  }
  function S() {
    const m = h('div', {
        class: 'col',
        style: {
          gap: '8px',
        },
      }),
      x = (U) =>
        clear(
          m,
          (U.models || []).map((f) => {
            const download = f.download,
              s = download && !download.finished;
            return h(
              'div',
              {
                class: 'card row',
                style: {
                  gap: '10px',
                  padding: '10px 12px',
                },
              },
              h(
                'div',
                {
                  class: 'grow',
                },
                h('b', f.title),
                h(
                  'div',
                  {
                    class: 'tiny muted',
                  },
                  f.about
                ),
                s
                  ? h(
                      'div',
                      {
                        class: 'tiny',
                      },
                      'Скачиваю… ' +
                        bytes(download.done) +
                        ' из ' +
                        bytes(download.total) +
                        (download.note ? ' — ' + download.note : '')
                    )
                  : download?.error
                    ? h(
                        'div',
                        {
                          class: 'tiny',
                          style: {
                            color: 'var(--danger)',
                          },
                        },
                        download.error
                      )
                    : null
              ),
              f.installed
                ? h(
                    'span',
                    {
                      class: 'small',
                      style: {
                        color: 'var(--ok)',
                      },
                    },
                    'скачана'
                  )
                : btn(s ? '…' : 'Скачать', {
                    cls: 'sm' + (f.id === 'good' ? ' primary' : ''),
                    onClick: () => {
                      if (!s)
                        guard(() =>
                          api.post('/livetr/download', {
                            id: f.id,
                          })
                        ).then((M) => M && x(M));
                    },
                  })
            );
          })
        ),
      X = api.on('livetr.state', (U) => {
        x(U);
        U.models?.some((f) => f.installed) &&
          (X(), F.close(), toast('Модель скачана', 'Нажмите на микрофон и говорите', 'success'));
      }),
      F = modal({
        title: 'Нужна модель распознавания речи',
        icon: 'mic',
        onClose: () => X(),
        actions: [
          {
            label: 'Закрыть',
          },
        ],
        body: h(
          'div',
          {
            class: 'col',
            style: {
              gap: '10px',
              maxWidth: '500px',
            },
          },
          h(
            'div',
            {
              class: 'small',
            },
            'Речь распознаётся прямо на этом ПК (Whisper) — запись никуда не отправляется. Модель скачивается один раз, та же используется в «Живом переводе».'
          ),
          m
        ),
      });
    api
      .get('/livetr')
      .then(x)
      .catch((error) =>
        clear(
          m,
          h(
            'div',
            {
              class: 'banner warn',
            },
            error.message
          )
        )
      );
  }
  function j() {
    const m = h(
      'div',
      {
        class: 'col',
        style: {
          gap: '12px',
          minWidth: '440px',
          maxWidth: '520px',
        },
      },
      h(
        'div',
        {
          class: 'row small muted',
          style: {
            gap: '8px',
          },
        },
        h('span', {
          class: 'spinner',
        }),
        'Проверяю микрофоны — скажите что-нибудь…'
      )
    );
    modal({
      title: 'Голосовые заметки',
      icon: 'mic',
      body: m,
      actions: [
        {
          label: 'Расшифровать аудиофайл…',
          icon: 'file-audio',
          onClick: () => g(),
        },
        {
          label: 'Готово',
          primary: true,
        },
      ],
    });
    Promise.all([api.get('/voicenotes/mics'), api.get('/voicenotes'), api.get('/livetr')])
      .then(([x, X, F]) => {
        const U = X.config || {},
          f = (q) => guard(() => api.post('/voicenotes/config', q));
        let i = x.current || '';
        const s = h('div', {
            class: 'col',
            style: {
              gap: '4px',
            },
          }),
          M = x.mics.find((q) => q.id === x.default)?.name || '',
          I = () =>
            clear(
              s,
              [
                {
                  id: '',
                  name: 'Как в Windows (микрофон по умолчанию)',
                  def: true,
                },
                ...x.mics,
              ].map((q) => {
                const y = x.mics.find((Q) => Q.id === x.default),
                  H = q.def
                    ? M + (y?.silent ? ' — звук не идёт, выберите микрофон ниже' : '')
                    : q.failed
                      ? 'не открывается'
                      : q.silent
                        ? 'звук не идёт — этот не подойдёт'
                        : q.peak > 0.02
                          ? 'слышит вас'
                          : 'тихо',
                  c = q.def ? !!y?.silent : q.silent || q.failed;
                return h(
                  'div',
                  {
                    class: ['mic-row', i === q.id && 'active'],
                    onClick: () => {
                      i = q.id;
                      f({
                        mic: q.id || null,
                      });
                      I();
                    },
                  },
                  icon(i === q.id ? 'circle-check' : 'mic', 16),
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
                      q.name
                    ),
                    h(
                      'div',
                      {
                        class: 'tiny',
                        style: {
                          color: c ? 'var(--warn)' : 'var(--text-3)',
                        },
                      },
                      H
                    )
                  ),
                  q.def
                    ? null
                    : h(
                        'div',
                        {
                          class: 'mic-lvl',
                        },
                        h('div', {
                          class: 'mic-lvl-fill',
                          style: {
                            width: levelPct(q.peak > 0 ? q.peak : 0) + '%',
                          },
                        })
                      )
                );
              })
            );
        I();
        const u = (F.models || []).filter((q) => q.installed);
        clear(
          m,
          h(
            'div',
            {
              class: 'small muted',
            },
            'Микрофон'
          ),
          s,
          h(
            'div',
            {
              class: 'row',
              style: {
                gap: '10px',
                flexWrap: 'wrap',
              },
            },
            h(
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
                  class: 'small muted',
                },
                'Язык речи'
              ),
              select(
                LANGS,
                U.lang || 'ru',
                (q) =>
                  f({
                    lang: q,
                  }),
                'sm'
              )
            ),
            u.length > 1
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
                      class: 'small muted',
                    },
                    'Модель'
                  ),
                  select(
                    [['', 'Как в живом переводе'], ...u.map((q) => [q.id, q.title])],
                    U.model || '',
                    (q) =>
                      f({
                        model: q || null,
                      }),
                    'sm'
                  )
                )
              : null
          ),
          u.length
            ? null
            : h(
                'div',
                {
                  class: 'banner warn',
                },
                icon('alert-triangle'),
                'Модель распознавания не скачана — OmniDesk предложит скачать её при первой записи.'
              ),
          h(
            'div',
            {
              class: 'tiny muted',
            },
            'Записывать из любой программы: Настройки → Горячие клавиши → «Голосовая заметка». Нажали — говорите, нажали ещё раз — заметка готова.'
          )
        );
      })
      .catch((error) =>
        clear(
          m,
          h(
            'div',
            {
              class: 'banner warn',
            },
            icon('alert-triangle'),
            error.message
          )
        )
      );
  }
  async function g() {
    const m = await api.get('/voicenotes').catch(() => null);
    if (m && !m.hasModel) {
      S();
      return;
    }
    const x = await pickFiles({
      title: 'Аудио или видео для расшифровки',
      filters: [
        {
          name: 'Аудио и видео',
          extensions: [
            'mp3',
            'm4a',
            'wav',
            'ogg',
            'opus',
            'aac',
            'wma',
            'flac',
            'mp4',
            'webm',
            'mkv',
            'mov',
            'amr',
            '3gp',
          ],
        },
      ],
    });
    if (!x?.length) return;
    const X = await guard(() =>
      api.post('/voicenotes/file', {
        path: x[0],
      })
    );
    X && ((l = X), P());
  }
  return {
    button: element,
    panel: ntVoiceElement,
    toggle: n,
    sync: z,
  };
}
function voiceStrip(o) {
  return h(
    'div',
    {
      class: 'nt-voice-strip',
    },
    icon('mic', 15),
    h('audio', {
      controls: true,
      preload: 'metadata',
      src: api.url('/voicenotes/' + encodeURIComponent(o.id) + '/audio'),
    }),
    o.voice.seconds
      ? h(
          'span',
          {
            class: 'tiny muted',
          },
          fmtSec(o.voice.seconds)
        )
      : null
  );
}
export default {
  async mount(root, { params: params }) {
    let D = [],
      W = null,
      J = '',
      z = null,
      P = localStorage.getItem('notes-mode') || 'split',
      n = localStorage.getItem('notes-source') || 'omni',
      S = localStorage.getItem('notes-vault') || '',
      j = [];
    const g = () => n === 'obsidian',
      ntSrcElement = h('div', {
        class: 'col nt-src',
      }),
      ntListElement = h('div', {
        class: 'nt-list',
      }),
      ntTagsElement = h('div', {
        class: 'row wrap nt-tags',
      }),
      ntEditorElement = h('div', {
        class: 'nt-editor',
      }),
      U = input({
        placeholder: 'Поиск по заметкам…',
        onInput: (V) => {
          J = V.toLowerCase();
          q();
        },
      }),
      f =
        OS !== 'win'
          ? null
          : voiceNotes({
              onDone: async (V) => {
                if (g()) return;
                await M();
                Q(V);
              },
            });
    clear(
      root,
      h(
        'div',
        {
          class: 'nt',
        },
        h(
          'div',
          {
            class: 'nt-side',
          },
          ntSrcElement,
          h(
            'div',
            {
              class: 'row',
              style: {
                padding: '12px',
              },
            },
            h(
              'div',
              {
                class: 'search-box grow',
              },
              icon('search'),
              U
            ),
            f?.button,
            iconBtn('plus', 'Новая заметка (Ctrl+N)', () => y(), 'primary')
          ),
          f?.panel,
          ntTagsElement,
          ntListElement
        ),
        ntEditorElement
      )
    );
    function i() {
      const V = j.length
        ? select(
            j.map((a) => [a.path, a.name + (a.default ? ' — основное' : a.detected ? '' : ' (папка)')]),
            S,
            (a) => {
              S = a;
              localStorage.setItem('notes-vault', a);
              W = null;
              M();
              G();
            },
            'sm'
          )
        : null;
      if (V)
        Object.assign(V.style, {
          width: '100%',
          minWidth: '0',
        });
      clear(
        ntSrcElement,
        h(
          'div',
          {
            style: {
              padding: '12px 12px 0',
            },
          },
          seg(
            [
              ['omni', 'OmniDesk'],
              ['obsidian', 'Obsidian'],
            ],
            n,
            (a) => {
              n = a;
              localStorage.setItem('notes-source', a);
              W = null;
              M();
              G();
            }
          )
        ),
        g() && S
          ? h(
              'div',
              {
                style: {
                  padding: '8px 12px 0',
                },
              },
              Object.assign(
                btn('Открыть в Obsidian', {
                  icon: 'external-link',
                  cls: 'sm',
                  title: 'Открыть хранилище (или выбранную заметку) в самом приложении Obsidian',
                  onClick: () => s(),
                }),
                {
                  style: 'width:100%;justify-content:center',
                }
              )
            )
          : null,
        g()
          ? h(
              'div',
              {
                class: 'row',
                style: {
                  padding: '8px 12px 0',
                  gap: '6px',
                },
              },
              V
                ? h(
                    'div',
                    {
                      class: 'grow',
                      style: {
                        minWidth: '0',
                      },
                    },
                    V
                  )
                : h(
                    'div',
                    {
                      class: 'grow small muted',
                    },
                    'Хранилище Obsidian не найдено'
                  ),
              iconBtn('folder-plus', 'Подключить папку-хранилище', () =>
                guard(async () => {
                  const a = await pickFolder('Папка хранилища Obsidian');
                  if (!a) return;
                  j = await api.post('/obsidian/vaults', {
                    path: a,
                  });
                  S = a;
                  localStorage.setItem('notes-vault', a);
                  M();
                })
              ),
              S
                ? iconBtn('more-vertical', 'Ещё', (a) =>
                    ctxMenu(a, [
                      {
                        label: 'Экспортировать заметки OmniDesk сюда',
                        icon: 'upload',
                        onClick: () =>
                          guard(async () => {
                            const d = await api.post('/obsidian/export', {
                              vault: S,
                            });
                            toast(
                              'Экспортировано',
                              d.count + ' заметок → папка «' + d.folder + '»',
                              'success'
                            );
                            M();
                          }),
                      },
                      {
                        label: 'Обновить список',
                        icon: 'refresh-cw',
                        onClick: () => M(),
                      },
                    ])
                  )
                : null
            )
          : null
      );
    }
    async function s() {
      const V = await guard(() =>
        api.post('/obsidian/open', {
          vault: S,
          rel: W?.obs ? W.id : null,
        })
      );
      if (!V || V.opened) return;
      const a = await api.get('/obsidian/app').catch(() => ({})),
        d = h('div', {
          class: 'small muted',
        }),
        C = (R) =>
          clear(
            d,
            R.state === 'downloading'
              ? 'Скачиваю Obsidian… ' +
                  (R.progress || 0) +
                  '%' +
                  (R.total
                    ? ' (' +
                      Math.round((R.done || 0) / 1048576) +
                      ' из ' +
                      Math.round(R.total / 1048576) +
                      ' МБ)'
                    : '') +
                  (R.note ? ' — ' + R.note : '')
              : R.state === 'installing'
                ? 'Идёт установка — следуйте окну установщика Obsidian'
                : R.state === 'error'
                  ? h(
                      'span',
                      {
                        style: {
                          color: 'var(--warn)',
                        },
                      },
                      R.error
                    )
                  : ''
          );
      C(a);
      const L = api.on('obsidian.app', (R) => {
          C(R);
          R.installed &&
            R.state === 'idle' &&
            (L(), w.close(), toast('Obsidian установлен', 'Открываю хранилище', 'success'), s());
        }),
        w = modal({
          title: 'Obsidian не установлен',
          icon: 'notebook-tabs',
          onClose: () => L(),
          body: h(
            'div',
            {
              class: 'col',
              style: {
                gap: '8px',
                maxWidth: '460px',
              },
            },
            h(
              'div',
              'Чтобы смотреть заметки в самом Obsidian, его нужно установить. OmniDesk скачает последнюю версию с официального GitHub разработчиков (~340 МБ), проверит подпись и запустит установку — права администратора не нужны.'
            ),
            h(
              'div',
              {
                class: 'small muted',
              },
              'Заметки уже лежат в папке хранилища: после установки OmniDesk сам добавит её в Obsidian и откроет.'
            ),
            d
          ),
          actions: [
            {
              label: 'Сайт obsidian.md',
              onClick: () => {
                window.omni.invoke('shell:external', 'https://obsidian.md/download');
                return false;
              },
            },
            {
              label: 'Установить Obsidian',
              primary: true,
              onClick: () => {
                guard(() => api.post('/obsidian/app/install')).then((R) => R && C(R));
                return false;
              },
            },
          ],
        });
    }
    async function M() {
      if (g()) {
        j = await api.get('/obsidian/vaults').catch(() => []);
        if (!j.some((d) => d.path === S)) S = j[0]?.path || '';
        i();
        const V = S
            ? await api.get('/obsidian/notes?vault=' + encodeURIComponent(S)).catch((error) => {
                toast('Obsidian', error.message, 'error');
                return [];
              })
            : [],
          a = new Map(D.filter((d) => d.obs && d.loaded).map((d) => [d.id, d]));
        D = V.map((d) =>
          a.get(d.rel) && a.get(d.rel).modified === d.modified
            ? a.get(d.rel)
            : {
                id: d.rel,
                obs: true,
                title: d.title,
                body: d.snippet,
                tags: d.tags,
                updatedAt: d.modified,
                modified: d.modified,
                folder: d.folder,
                loaded: false,
              }
        );
      } else (i(), (D = await api.store.list('notes')));
      q();
    }
    async function I(V) {
      const a = j.find((C) => C.path === S)?.name || '',
        d = await window.omni.invoke(
          'shell:launcher',
          'obsidian://open?vault=' +
            encodeURIComponent(a) +
            '&file=' +
            encodeURIComponent(V.id.replace(/\.md$/i, '')),
          null
        );
      if (!d)
        toast(
          'Obsidian не установлен',
          'Скачайте его с obsidian.md — заметки и так открыты здесь',
          'info'
        );
    }
    const u = () =>
      D.filter((V) => !z || (V.tags || []).includes(z))
        .filter((V) => !J || (V.title + ' ' + V.body).toLowerCase().includes(J))
        .sort(
          (left, right) =>
            (right.pinned ? 1 : 0) - (left.pinned ? 1 : 0) || right.updatedAt - left.updatedAt
        );
    function q() {
      const V = [...new Set(D.flatMap((d) => d.tags || []))].sort();
      clear(
        ntTagsElement,
        V.length
          ? [
              h(
                'span',
                {
                  class: ['chip', !z && 'active'],
                  onClick: () => {
                    z = null;
                    q();
                  },
                },
                'Все'
              ),
              V.map((d) =>
                h(
                  'span',
                  {
                    class: ['chip', z === d && 'active'],
                    onClick: () => {
                      z = z === d ? null : d;
                      q();
                    },
                  },
                  '#' + d
                )
              ),
            ]
          : null
      );
      const a = u();
      clear(
        ntListElement,
        a.length
          ? a.map((d) =>
              h(
                'div',
                {
                  class: ['nt-item', W?.id === d.id && 'active'],
                  style: d.color
                    ? {
                        borderLeftColor: d.color,
                      }
                    : null,
                  onClick: () => Q(d.id),
                  onContextmenu: (C) =>
                    ctxMenu(
                      C,
                      d.obs
                        ? [
                            {
                              label: 'Открыть в Obsidian',
                              icon: 'external-link',
                              onClick: () => I(d),
                            },
                            {
                              label: 'Скопировать в заметки OmniDesk',
                              icon: 'copy',
                              onClick: () =>
                                guard(async () => {
                                  await api.post('/obsidian/import', {
                                    vault: S,
                                    rels: [d.id],
                                  });
                                  toast('Скопировано в OmniDesk', d.title, 'success');
                                }),
                            },
                            '-',
                            {
                              label: 'Удалить (в корзину)',
                              icon: 'trash-2',
                              danger: true,
                              onClick: () => c(d),
                            },
                          ]
                        : [
                            {
                              label: d.pinned ? 'Открепить' : 'Закрепить',
                              icon: 'pin',
                              onClick: () =>
                                H(d, {
                                  pinned: !d.pinned,
                                }),
                            },
                            {
                              label: 'Стикер на рабочий стол',
                              icon: 'sticky-note',
                              onClick: () =>
                                window.omni.invoke('widget:open', 'note', {
                                  noteId: d.id,
                                }),
                            },
                            {
                              label: 'Дублировать',
                              icon: 'copy',
                              onClick: () =>
                                guard(async () => {
                                  await api.store.put('notes', {
                                    ...d,
                                    id: undefined,
                                    title: d.title + ' (копия)',
                                  });
                                  M();
                                }),
                            },
                            '-',
                            {
                              label: 'Удалить',
                              icon: 'trash-2',
                              danger: true,
                              onClick: () => c(d),
                            },
                          ]
                    ),
                },
                h(
                  'div',
                  {
                    class: 'row',
                  },
                  d.pinned ? icon('pin', 13) : null,
                  d.voice ? icon('mic', 13) : null,
                  h(
                    'b',
                    {
                      class: 'ellipsis grow',
                    },
                    d.title || 'Без названия'
                  )
                ),
                h(
                  'div',
                  {
                    class: 'nt-snippet',
                  },
                  (d.body || '').replace(/[#*`>\-\[\]]/g, '').slice(0, 120) || 'Пустая заметка'
                ),
                h(
                  'div',
                  {
                    class: 'tiny muted',
                  },
                  relTime(d.updatedAt),
                  d.folder ? ' · ' + d.folder : '',
                  (d.tags || []).length ? ' · ' + d.tags.map((C) => '#' + C).join(' ') : ''
                )
              )
            )
          : h(
              'div',
              {
                class: 'empty small',
              },
              icon('notebook'),
              J ? 'Ничего не найдено' : 'Заметок пока нет'
            )
      );
    }
    async function y(V = '') {
      if (g()) {
        if (!S) return toast('Подключите хранилище Obsidian', '', 'warning');
        const d = await guard(() =>
          api.post('/obsidian/note', {
            vault: S,
            title: 'Без названия',
            text: V,
          })
        );
        if (!d) return;
        D.unshift({
          id: d.rel,
          obs: true,
          title: d.rel.split('/').pop().replace(/\.md$/i, ''),
          body: V,
          tags: [],
          updatedAt: d.modified,
          modified: d.modified,
          folder: '',
          loaded: true,
        });
        return Q(d.rel, true);
      }
      const a = await guard(() =>
        api.store.put('notes', {
          title: '',
          body: V,
          tags: [],
          pinned: false,
          color: '',
        })
      );
      if (!a) return;
      D.push(a);
      Q(a.id, true);
    }
    async function H(V, a) {
      const d = await guard(() => api.store.patch('notes', V.id, a));
      if (d) {
        Object.assign(V, d);
        q();
        if (W?.id === V.id) G();
      }
    }
    async function c(V) {
      if (
        !(await confirmDialog(
          'Удалить заметку «' +
            (V.title || 'Без названия') +
            '»?' +
            (V.obs ? ' Файл уйдёт в корзину.' : ''),
          {
            danger: true,
            ok: 'Удалить',
          }
        ))
      )
        return;
      if (V.obs)
        await guard(() =>
          api.post('/obsidian/delete', {
            vault: S,
            rel: V.id,
          })
        );
      else await guard(() => api.store.del('notes', V.id));
      D = D.filter((a) => a.id !== V.id);
      if (W?.id === V.id) W = null;
      q();
      G();
    }
    async function Q(V, a = false) {
      W = D.find((d) => d.id === V) || null;
      if (W?.obs && !W.loaded) {
        const d = await guard(() =>
          api.get('/obsidian/note?vault=' + encodeURIComponent(S) + '&rel=' + encodeURIComponent(V))
        );
        if (!d) return ((W = null), M());
        Object.assign(W, {
          body: d.text,
          modified: d.modified,
          loaded: true,
        });
      }
      q();
      G(a);
    }
    function r(V) {
      const a = V.toLowerCase().replace(/\.md$/, ''),
        d = D.find(
          (C) =>
            (C.title || '').toLowerCase() === a ||
            (C.obs && C.id.toLowerCase().replace(/\.md$/, '') === a) ||
            (C.obs && C.id.toLowerCase().endsWith('/' + a + '.md'))
        );
      if (d) Q(d.id);
      else {
        if (g())
          guard(async () => {
            const C = await api.post('/obsidian/note', {
              vault: S,
              title: V,
              text: '',
            });
            await M();
            Q(C.rel, false);
          });
        else toast('Заметка не найдена', V, 'info');
      }
    }
    async function K(V, a) {
      try {
        const d = await api.put('/obsidian/note', {
          vault: S,
          rel: V.id,
          text: V.body,
          modified: V.modified,
          force: a,
        });
        V.modified = d.modified;
        V.updatedAt = d.modified;
        V.tags = extractTags(V.body);
        Y.textContent =
          'Сохранено в Obsidian ' +
          new Date().toLocaleTimeString('ru-RU', {
            hour: '2-digit',
            minute: '2-digit',
          });
        q();
      } catch (error) {
        if (!/изменили в Obsidian/.test(error.message))
          return toast('Не сохранено', error.message, 'error');
        toast(
          'Заметку изменили в Obsidian',
          'Нажмите, чтобы перезаписать своей версией. Или выберите заметку заново — подтянется версия из Obsidian.',
          'warning',
          () => K(V, true),
          15000
        );
      }
    }
    const Z = debounce(async () => {
        if (!W) return;
        const V = W;
        if (V.obs) return K(V, false);
        V.tags = extractTags(V.body);
        const a = await api.store
          .put('notes', {
            id: V.id,
            title: V.title,
            body: V.body,
            tags: V.tags,
            pinned: V.pinned,
            color: V.color,
            voice: V.voice,
          })
          .catch((error) => toast('Не сохранено', error.message, 'error'));
        a &&
          ((V.updatedAt = a.updatedAt),
          (Y.textContent =
            'Сохранено ' +
            new Date().toLocaleTimeString('ru-RU', {
              hour: '2-digit',
              minute: '2-digit',
            })),
          q());
      }, 600),
      Y = h('span', {
        class: 'tiny muted',
      });
    function G(V) {
      if (!W)
        return clear(
          ntEditorElement,
          h(
            'div',
            {
              class: 'empty',
              style: {
                height: '100%',
              },
            },
            icon('notebook-pen'),
            h('b', 'Выберите заметку или создайте новую'),
            h('div', 'Markdown, чек-листы [ ], теги #работа, закрепление и стикеры на рабочий стол'),
            btn('Новая заметка', {
              icon: 'plus',
              cls: 'primary',
              onClick: () => y(),
            })
          )
        );
      const a = W,
        ntTitleElement = h('input', {
          class: 'nt-title',
          placeholder: 'Заголовок',
          value: a.title || '',
          onInput: () => {
            a.title = ntTitleElement.value;
            if (!a.obs) Z();
          },
        });
      if (a.obs)
        ntTitleElement.addEventListener('change', () =>
          guard(async () => {
            const e = await api.post('/obsidian/rename', {
              vault: S,
              rel: a.id,
              title: ntTitleElement.value,
            });
            a.id = e.rel;
            a.title = e.rel.split('/').pop().replace(/\.md$/i, '');
            ntTitleElement.value = a.title;
            q();
          })
        );
      const ntBodyElement = h('textarea', {
          class: 'nt-body',
          placeholder: '# Начните писать…\n\n- [ ] задача\n**жирный**, _курсив_, `код`, #тег',
          value: a.body || '',
          spellcheck: true,
        }),
        ntPreviewElement = h('div', {
          class: 'nt-preview md',
        }),
        w = () => {
          renderMd(ntPreviewElement, wikiLinks(a.body) || '*Пусто*');
          ntPreviewElement.querySelectorAll('a[href^="#wiki:"]').forEach((e) =>
            e.addEventListener('click', (event) => {
              event.preventDefault();
              r(decodeURIComponent(e.getAttribute('href').slice(6)));
            })
          );
          ntPreviewElement.querySelectorAll('input[type=checkbox]').forEach((e, b) => {
            e.disabled = false;
            e.addEventListener('change', () => {
              let T = -1;
              a.body = a.body.replace(/^(\s*[-*] )\[( |x|X)\]/gm, (O, p0, p1) =>
                ++T === b ? p0 + '[' + (e.checked ? 'x' : ' ') + ']' : O
              );
              ntBodyElement.value = a.body;
              Z();
            });
          });
        };
      ntBodyElement.addEventListener('input', () => {
        a.body = ntBodyElement.value;
        Z();
        if (P !== 'edit') w();
      });
      ntBodyElement.addEventListener('keydown', (event) => {
        event.key === 'Tab' && (event.preventDefault(), document.execCommand('insertText', false, '  '));
        if (event.key === 'Enter') {
          const T = ntBodyElement.value.slice(0, ntBodyElement.selectionStart),
            O = T.split('\n').pop(),
            p0 = O.match(/^(\s*)([-*] \[[ xX]\] |[-*] |\d+\. )/);
          if (p0) {
            event.preventDefault();
            if (O.trim() === p0[2].trim()) {
              document.execCommand('delete');
              return;
            }
            const p1 = p0[2].match(/^\d+/)
              ? +p0[2].match(/^\d+/)[0] + 1 + '. '
              : p0[2].replace(/\[[xX]\]/, '[ ]');
            document.execCommand('insertText', false, '\n' + p0[1] + p1);
          }
        }
      });
      const R = (b, T = b) => {
          const selectionStart = ntBodyElement.selectionStart,
            p0 = ntBodyElement.selectionEnd;
          ntBodyElement.focus();
          document.execCommand(
            'insertText',
            false,
            b + ntBodyElement.value.slice(selectionStart, p0) + T
          );
        },
        N = (e) => {
          ntBodyElement.focus();
          const selectionStart = ntBodyElement.selectionStart,
            T = ntBodyElement.value.lastIndexOf('\n', selectionStart - 1) + 1;
          ntBodyElement.setSelectionRange(T, T);
          document.execCommand('insertText', false, e);
        },
        k = h(
          'div',
          {
            class: 'row',
          },
          COLORS.map((e) =>
            h('span', {
              class: 'color-dot',
              title: 'Цвет',
              style: {
                background: e || 'var(--border-2)',
                width: '14px',
                height: '14px',
                cursor: 'pointer',
                outline: (a.color || '') === e ? '2px solid var(--text-2)' : 'none',
                outlineOffset: '2px',
              },
              onClick: () =>
                H(a, {
                  color: e,
                }),
            })
          )
        ),
        B =
          P === 'edit'
            ? ntBodyElement
            : P === 'preview'
              ? ntPreviewElement
              : h(
                  'div',
                  {
                    class: 'nt-split',
                  },
                  ntBodyElement,
                  ntPreviewElement
                );
      clear(
        ntEditorElement,
        h(
          'div',
          {
            class: 'toolbar',
          },
          iconBtn('bold', 'Жирный', () => R('**')),
          iconBtn('italic', 'Курсив', () => R('_')),
          iconBtn('strikethrough', 'Зачёркнутый', () => R('~~')),
          iconBtn('code', 'Код', () => R('`')),
          iconBtn('heading', 'Заголовок', () => N('## ')),
          iconBtn('list', 'Список', () => N('- ')),
          iconBtn('list-checks', 'Чек-лист', () => N('- [ ] ')),
          iconBtn('quote', 'Цитата', () => N('> ')),
          iconBtn('link', 'Ссылка', () => R('[', '](https://)')),
          iconBtn('table', 'Таблица', () => {
            ntBodyElement.focus();
            document.execCommand('insertText', false, '\n| Колонка | Колонка |\n|---|---|\n| | |\n');
          }),
          h('div', {
            class: 'sep-v',
          }),
          seg(
            [
              ['edit', 'Текст'],
              ['split', 'Оба'],
              ['preview', 'Просмотр'],
            ],
            P,
            (e) => {
              P = e;
              localStorage.setItem('notes-mode', e);
              G();
            }
          ),
          h('div', {
            class: 'grow',
          }),
          Y,
          a.obs
            ? iconBtn('external-link', 'Открыть в Obsidian', () => I(a))
            : [
                k,
                iconBtn(a.pinned ? 'pin-off' : 'pin', a.pinned ? 'Открепить' : 'Закрепить', () =>
                  H(a, {
                    pinned: !a.pinned,
                  })
                ),
                iconBtn('sticky-note', 'Стикер на рабочий стол', () =>
                  window.omni.invoke('widget:open', 'note', {
                    noteId: a.id,
                  })
                ),
              ],
          iconBtn('sparkles', 'ИИ: краткое содержание и задачи', () => A(a)),
          iconBtn('download', 'Экспорт в .md', () => t(a)),
          iconBtn('trash-2', 'Удалить', () => c(a))
        ),
        h(
          'div',
          {
            class: 'nt-doc',
          },
          ntTitleElement,
          a.voice && !a.obs ? voiceStrip(a) : null,
          B
        )
      );
      if (P !== 'edit') w();
      setTimeout(() => (V ? ntTitleElement : ntBodyElement).focus(), 30);
    }
    async function t(V) {
      const a = await window.omni.invoke('dialog:save', {
        defaultPath: (V.title || 'note').replace(/[\\/:*?"<>|]/g, '_') + '.md',
        filters: [
          {
            name: 'Markdown',
            extensions: ['md'],
          },
        ],
      });
      if (a)
        guard(
          () =>
            api.post('/fs/write', {
              path: a,
              text: '# ' + V.title + '\n\n' + V.body,
            }),
          'Экспортировано'
        );
    }
    function A(V) {
      const a = h(
        'div',
        {
          class: 'md',
          style: {
            minHeight: '120px',
          },
        },
        h('span', {
          class: 'spinner',
        })
      );
      let d = '';
      const abortController = new AbortController();
      modal({
        title: 'ИИ: разбор заметки',
        icon: 'sparkles',
        wide: true,
        body: a,
        onClose: () => abortController.abort(),
        actions: [
          {
            label: 'Копировать',
            onClick: () => {
              copy(d);
              return false;
            },
          },
          {
            label: 'Добавить в заметку',
            primary: true,
            onClick: () => {
              V.body += '\n\n---\n' + d;
              Z();
              G();
            },
          },
        ],
      });
      api
        .stream(
          '/ai/chat',
          {
            messages: [
              {
                role: 'user',
                content:
                  'Сделай краткое содержание этой заметки (3-5 пунктов), затем выдели список задач в формате чек-листа Markdown "- [ ]". Отвечай на языке заметки.\n\nЗаголовок: ' +
                  V.title +
                  '\n\n' +
                  V.body,
              },
            ],
          },
          (L) => {
            L.t === 'd' && ((d += L.v), renderMd(a, d));
            if (L.t === 'err')
              clear(
                a,
                h(
                  'div',
                  {
                    class: 'banner warn',
                  },
                  icon('alert-triangle'),
                  L.v + ' — настройте ИИ в модуле «ИИ ассистент».'
                )
              );
          },
          abortController.signal
        )
        .catch(
          (error) =>
            error.name !== 'AbortError' &&
            clear(
              a,
              h(
                'div',
                {
                  class: 'banner warn',
                },
                icon('alert-triangle'),
                error.message
              )
            )
        );
    }
    root.addEventListener('keydown', (event) => {
      event.ctrlKey && keyOf(event) === 'n' && (event.preventDefault(), y());
    });
    const v = () => {
      if (!f) return;
      f.button.hidden = g();
      f.sync();
    };
    ntSrcElement.addEventListener('click', () => setTimeout(v, 0));
    v();
    this.openNote = Q;
    this.voice = f;
    this.create = y;
    this.load = M;
    await M();
    G();
  },
  async show(params) {
    if (params?.voice) this.voice?.toggle();
    else {
      if (params?.create) this.create?.();
      else params?.id && (await this.load?.(), this.openNote?.(params.id));
    }
  },
};
