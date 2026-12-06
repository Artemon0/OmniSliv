import { api } from '../api.js';
import {
  h,
  clear,
  icon,
  btn,
  pageHead,
  guard,
  toast,
  toggle,
  tabs,
  seg,
  select,
  input,
  field,
  modal,
  confirmDialog,
  copy,
  bytes,
  dateTime,
  relTime,
  num,
  progress,
  empty,
  pickFolder,
  pickFiles,
} from '../ui.js';
const BROWSER_ICONS = {
    chrome: 'aperture',
    edge: 'globe',
    yandex: 'globe',
    firefox: 'flame',
    operagx: 'gamepad-2',
    opera: 'circle',
    brave: 'shield',
    vivaldi: 'globe',
  },
  WEEKDAYS = [
    [1, 'понедельник'],
    [2, 'вторник'],
    [3, 'среда'],
    [4, 'четверг'],
    [5, 'пятница'],
    [6, 'суббота'],
    [0, 'воскресенье'],
  ],
  CSV_HELP = [
    ['Google Chrome', 'chrome://password-manager/settings', '«Экспортировать пароли» → «Скачать файл»'],
    ['Microsoft Edge', 'edge://wallet/passwords', '⋯ → «Экспорт паролей»'],
    ['Яндекс Браузер', 'browser://passwords', '⋯ вверху списка → «Экспорт паролей»'],
    ['Opera / Opera GX', 'opera://settings/passwords', '⋮ у «Сохранённые пароли» → «Экспорт паролей»'],
    ['Brave', 'brave://password-manager/settings', '«Экспортировать пароли»'],
    ['Vivaldi', 'vivaldi://settings/passwords', '«Экспорт паролей»'],
    ['Firefox', 'about:logins', '⋯ → «Экспорт паролей»'],
  ],
  CSV_IMPORT =
    'Импорт на новом ПК: Chrome / Brave — chrome://password-manager/settings → «Импорт паролей»; Edge — edge://wallet/passwords → «Импорт»; Яндекс — browser://passwords → ⋯ → «Импорт»; Opera — opera://settings/passwords → «Импорт»; Firefox — about:logins → ⋯ → «Импорт из файла». После импорта удалите CSV.',
  plabel = (o) => o.browser + ' · ' + o.name,
  bicon = (o) => icon(BROWSER_ICONS[o] || 'globe'),
  check = (o, l) => {
    const D = h('input', {
      type: 'checkbox',
      checked: o,
    });
    D.addEventListener('change', () => l?.(D.checked));
    return D;
  };
export default {
  async mount(root) {
    const l = {
        tab: 'backup',
        profiles: [],
        categories: [],
        defaultDest: '',
        sel: new Set(),
        cats: new Set(),
        csv: [],
        dest: '',
        incremental: false,
        note: '',
        progress: null,
        archive: null,
        archivePwd: '',
        inspected: null,
      },
      D = h('div', {
        class: 'col bb',
      }),
      W = tabs(
        [
          ['backup', 'Бэкап', 'hard-drive-download'],
          ['restore', 'Восстановление', 'archive-restore'],
          ['schedule', 'Расписание', 'calendar-clock'],
          ['history', 'История', 'history'],
        ],
        l.tab,
        (H) => {
          l.tab = H;
          S();
        }
      ),
      J = (H, c) => {
        l.tab = H;
        W.set(H);
        if (c?.file) l.archive = c.file;
        S();
      };
    this.go = J;
    clear(
      root,
      pageHead(
        'archive',
        'Бэкап браузеров',
        'Закладки, вкладки, история, расширения, настройки, пароли и cookies всех браузеров — в один зашифрованный архив',
        []
      ),
      W,
      D
    );
    async function z(H = true) {
      const c = await api.get('/bbackup/profiles?sizes=' + H);
      l.profiles = c.profiles;
      l.categories = c.categories;
      l.defaultDest = c.defaultDest;
      if (!l.sel.size) c.profiles.forEach((Q) => l.sel.add(Q.key));
      if (!l.cats.size) c.categories.forEach((Q) => l.cats.add(Q.id));
      for (const Q of [...l.sel]) if (!c.profiles.some((K) => K.key === Q)) l.sel.delete(Q);
    }
    let P = 0;
    const n = (H) => H !== P;
    function S() {
      P++;
      if (l.tab === 'backup') x();
      else {
        if (l.tab === 'restore') X();
        else {
          if (l.tab === 'schedule') S();
          else S();
        }
      }
    }
    const j = h('div');
    function g() {
      const progress2 = l.progress;
      if (!progress2 || (!progress2.running && !progress2.result && !progress2.error)) return clear(j);
      if (progress2.running) {
        const Q = progress2.totalBytes ? (progress2.bytes / progress2.totalBytes) * 100 : 0;
        return clear(
          j,
          h(
            'div',
            {
              class: 'card',
            },
            h(
              'div',
              {
                class: 'row between',
              },
              h('b', progress2.auto ? 'Бэкап по расписанию…' : 'Идёт бэкап…'),
              btn('Отменить', {
                cls: 'sm ghost',
                icon: 'x',
                onClick: () => api.post('/bbackup/cancel'),
              })
            ),
            h(
              'div',
              {
                class: 'small dim mt-s',
              },
              progress2.label || '…'
            ),
            h(
              'div',
              {
                class: 'mt-s',
              },
              progress(Q, 'ok')
            ),
            h(
              'div',
              {
                class: 'tiny muted mt-s',
              },
              num(progress2.done) +
                ' из ' +
                num(progress2.total) +
                ' файлов · ' +
                bytes(progress2.bytes) +
                ' из ' +
                bytes(progress2.totalBytes)
            )
          )
        );
      }
      if (progress2.error)
        return clear(
          j,
          h(
            'div',
            {
              class: 'banner warn',
            },
            icon('alert-triangle'),
            h('div', h('b', 'Бэкап не выполнен: '), progress2.error)
          )
        );
      const result = progress2.result;
      clear(
        j,
        h(
          'div',
          {
            class: 'card',
          },
          h(
            'div',
            {
              class: 'row',
            },
            icon('check-circle-2'),
            h(
              'b',
              {
                class: 'grow',
              },
              'Готово: ' + bytes(result.size)
            ),
            h(
              'span',
              {
                class: 'badge ' + (result.kind === 'full' ? 'accent' : ''),
              },
              result.kind === 'full' ? 'полный' : 'инкрементальный'
            )
          ),
          h(
            'div',
            {
              class: 'small dim mt-s',
            },
            'Файлов в бэкапе: ' + num(result.files) + ', записано новых: ' + num(result.stored)
          ),
          result.skipped
            ? h(
                'div',
                {
                  class: 'banner warn mt-s',
                },
                icon('lock'),
                h(
                  'div',
                  'Пропущено ' +
                    result.skipped +
                    ' файлов — их держит открытый браузер (обычно cookies и текущая сессия). Для полной копии закройте браузер и повторите.'
                )
              )
            : null,
          result.warnings?.map((K) =>
            h(
              'div',
              {
                class: 'tiny muted mt-s',
              },
              '⚠ ' + K
            )
          ),
          h(
            'div',
            {
              class: 'row mt-s wrap',
            },
            btn('Показать в папке', {
              cls: 'sm',
              icon: 'folder-open',
              onClick: () => window.omni.invoke('shell:show', result.file),
            }),
            btn('Открыть в «Восстановлении»', {
              cls: 'sm ghost',
              icon: 'archive-restore',
              onClick: () =>
                J('restore', {
                  file: result.file,
                }),
            })
          )
        )
      );
    }
    let m;
    async function x() {
      const H = P;
      if (!l.profiles.length) {
        clear(
          D,
          h(
            'div',
            {
              class: 'card muted',
            },
            'Ищу браузеры и считаю размер профилей…'
          )
        );
        await guard(() => z());
        if (n(H)) return;
      }
      if (!l.profiles.length)
        return clear(
          D,
          empty(
            'globe',
            'Браузеры не найдены',
            'Поддерживаются Chrome, Edge, Яндекс, Opera / Opera GX, Brave, Vivaldi, Chromium и Firefox.'
          )
        );
      const c = h('div', {
          class: 'small dim',
        }),
        Q = () => {
          let B = 0;
          for (const e of l.profiles)
            if (l.sel.has(e.key)) {
              for (const b of l.cats) B += e.sizes?.[b] || 0;
            }
          clear(
            c,
            'Будет сохранено примерно ' +
              bytes(B) +
              ' (в архиве меньше — данные сжимаются)' +
              (l.incremental ? '; инкрементальный запишет только изменившиеся файлы' : '')
          );
        },
        r = l.profiles.filter((B) => B.running && l.sel.has(B.key)),
        K = r.length
          ? h(
              'div',
              {
                class: 'banner warn',
              },
              icon('lock'),
              h(
                'div',
                h('b', [...new Set(r.map((B) => B.browser))].join(', ') + ' сейчас открыт. '),
                'Бэкап пройдёт, но cookies и текущую сессию браузер держит занятыми — они будут пропущены. Для полной копии закройте браузер (и в трее) и нажмите «Проверить снова».',
                h(
                  'div',
                  {
                    class: 'mt-s',
                  },
                  btn('Проверить снова', {
                    cls: 'sm',
                    icon: 'refresh-cw',
                    onClick: async () => {
                      await guard(() => z());
                      S();
                    },
                  })
                )
              )
            )
          : null,
        Z = {};
      for (const B of l.profiles) (Z[B.browser] ||= []).push(B);
      const Y = h(
          'div',
          {
            class: 'card',
          },
          h(
            'div',
            {
              class: 'card-head',
            },
            h('h3', 'Профили')
          ),
          Object.entries(Z).map(([e, T]) =>
            h(
              'div',
              {
                class: 'bb-group',
              },
              h(
                'div',
                {
                  class: 'row small dim',
                },
                bicon(T[0].browserId),
                h('b', e),
                T[0].running
                  ? h(
                      'span',
                      {
                        class: 'badge warn',
                      },
                      'открыт'
                    )
                  : null,
                T[0].exe
                  ? null
                  : h(
                      'span',
                      {
                        class: 'badge',
                      },
                      'программа не найдена'
                    )
              ),
              T.map((O) =>
                h(
                  'label',
                  {
                    class: 'row bb-line',
                  },
                  check(l.sel.has(O.key), (p0) => {
                    p0 ? l.sel.add(O.key) : l.sel.delete(O.key);
                    Q();
                  }),
                  h(
                    'span',
                    {
                      class: 'grow',
                    },
                    O.name,
                    O.profileDir
                      ? h(
                          'span',
                          {
                            class: 'tiny muted',
                          },
                          '  ' + O.profileDir
                        )
                      : null
                  ),
                  h(
                    'span',
                    {
                      class: 'tiny muted',
                    },
                    O.total != null ? bytes(O.total) : ''
                  )
                )
              )
            )
          )
        ),
        G = h(
          'div',
          {
            class: 'card',
          },
          h(
            'div',
            {
              class: 'card-head',
            },
            h('h3', 'Что сохранить')
          ),
          l.categories.map((e) => {
            let b = 0;
            for (const T of l.profiles) if (l.sel.has(T.key)) b += T.sizes?.[e.id] || 0;
            return h(
              'label',
              {
                class: 'row bb-line',
              },
              check(l.cats.has(e.id), (O) => {
                O ? l.cats.add(e.id) : l.cats.delete(e.id);
                Q();
              }),
              h(
                'div',
                {
                  class: 'grow',
                },
                h(
                  'div',
                  e.title,
                  e.secret
                    ? h(
                        'span',
                        {
                          class: 'badge',
                          style: {
                            marginLeft: '6px',
                          },
                        },
                        icon('lock'),
                        'зашифровано браузером'
                      )
                    : null
                ),
                h(
                  'div',
                  {
                    class: 'tiny muted',
                  },
                  e.hint
                )
              ),
              h(
                'span',
                {
                  class: 'tiny muted',
                },
                bytes(b)
              )
            );
          }),
          h(
            'div',
            {
              class: 'tiny muted mt-s',
            },
            'Сохранённые пароли и cookies копируются в зашифрованном виде: они откроются в том же браузере под той же учётной записью Windows. Пароли Firefox переносятся и на другой ПК (logins.json + key4.db).'
          )
        ),
        t = h('div', {
          class: 'col',
        }),
        A = () =>
          clear(
            t,
            l.csv.map((e, b) =>
              h(
                'div',
                {
                  class: 'row small',
                },
                icon('file-key'),
                h(
                  'span',
                  {
                    class: 'grow ellipsis',
                  },
                  e.browser + ': ' + e.path
                ),
                h(
                  'label',
                  {
                    class: 'row tiny nowrap',
                  },
                  check(e.delete, (T) => (e.delete = T)),
                  'удалить файл после бэкапа'
                ),
                btn('', {
                  cls: 'sm ghost icon',
                  icon: 'x',
                  onClick: () => {
                    l.csv.splice(b, 1);
                    A();
                  },
                })
              )
            )
          );
      A();
      const v = select(CSV_HELP.map(([e]) => e)),
        V = h(
          'details',
          {
            class: 'card',
          },
          h(
            'summary',
            {
              class: 'row',
            },
            icon('key-round'),
            h('b', 'Пароли для переноса на другой ПК (CSV)')
          ),
          h(
            'div',
            {
              class: 'small dim mt-s',
            },
            'Зашифрованные пароли Chromium не откроются на другом компьютере или под другим пользователем Windows. Выгрузите их из самого браузера в CSV и добавьте сюда — файл попадёт в зашифрованный архив.'
          ),
          h(
            'div',
            {
              class: 'bb-help mt-s',
            },
            CSV_HELP.map(([e, T, O]) =>
              h(
                'div',
                {
                  class: 'row small',
                },
                h(
                  'span',
                  {
                    class: 'bb-hb',
                  },
                  e
                ),
                h(
                  'code',
                  {
                    class: 'grow',
                  },
                  T
                ),
                h(
                  'span',
                  {
                    class: 'tiny muted',
                  },
                  O
                ),
                btn('', {
                  cls: 'sm ghost icon',
                  icon: 'copy',
                  title: 'Скопировать адрес — вставьте в адресную строку браузера',
                  onClick: () => copy(T),
                })
              )
            )
          ),
          h(
            'div',
            {
              class: 'row mt-s',
            },
            v,
            btn('Добавить CSV…', {
              cls: 'sm',
              icon: 'plus',
              onClick: async () => {
                const e = await pickFiles({
                  filters: [
                    {
                      name: 'CSV',
                      extensions: ['csv'],
                    },
                  ],
                  title: 'CSV с паролями',
                });
                e[0] &&
                  (l.csv.push({
                    browser: v.value,
                    path: e[0],
                    delete: true,
                  }),
                  A());
              },
            })
          ),
          t,
          h(
            'div',
            {
              class: 'tiny muted mt-s',
            },
            CSV_IMPORT
          )
        ),
        a = input({
          value: l.dest,
          placeholder: l.defaultDest,
          cls: 'grow',
          onInput: (e) => (l.dest = e),
        }),
        d = input({
          type: 'password',
          placeholder: 'Пароль архива (от 8 символов)',
          autocomplete: 'new-password',
        }),
        C = input({
          type: 'password',
          placeholder: 'Повторите пароль',
          autocomplete: 'new-password',
        }),
        L = input({
          value: l.note,
          placeholder: 'Заметка (необязательно)',
          onInput: (e) => (l.note = e),
        }),
        w = toggle(l.incremental, (e) => {
          l.incremental = e;
          Q();
        }),
        R = btn('Создать бэкап', {
          cls: 'primary',
          icon: 'hard-drive-download',
          onClick: () => k(),
        }),
        N = h(
          'div',
          {
            class: 'card',
          },
          h(
            'div',
            {
              class: 'card-head',
            },
            h('h3', 'Архив')
          ),
          field(
            'Куда сохранить',
            h(
              'div',
              {
                class: 'row',
              },
              a,
              btn('', {
                icon: 'folder-open',
                cls: 'icon',
                onClick: async () => {
                  const e = await pickFolder();
                  e && ((a.value = e), (l.dest = e));
                },
              })
            )
          ),
          h(
            'div',
            {
              class: 'grid c2',
            },
            field('Пароль', d),
            field('Ещё раз', C)
          ),
          h(
            'div',
            {
              class: 'tiny muted',
            },
            'AES-256-GCM, ключ из пароля через PBKDF2-SHA256 (600 000 итераций). Пароль нигде не сохраняется — без него архив не открыть.'
          ),
          field('Заметка', L),
          h(
            'label',
            {
              class: 'row small mt-s',
            },
            w,
            h(
              'div',
              h('div', 'Инкрементальный'),
              h(
                'div',
                {
                  class: 'tiny muted',
                },
                'Только изменения с прошлого бэкапа в этой папке (тот же пароль). Старые архивы цепочки нужно хранить рядом.'
              )
            )
          ),
          h(
            'div',
            {
              class: 'row mt',
            },
            R,
            c
          )
        );
      async function k() {
        if (!l.sel.size) return toast('Выберите профили', '', 'warning');
        if (!l.cats.size) return toast('Выберите, что сохранить', '', 'warning');
        if (d.value.length < 8) return toast('Пароль слишком короткий', 'Минимум 8 символов', 'warning');
        if (d.value !== C.value) return toast('Пароли не совпадают', '', 'warning');
        const e = await guard(() =>
          api.post('/bbackup/run', {
            profiles: [...l.sel],
            categories: [...l.cats],
            password: d.value,
            dest: l.dest || null,
            incremental: l.incremental,
            csv: l.csv,
            note: l.note || null,
          })
        );
        e &&
          ((l.csv = []),
          (l.progress = {
            running: true,
            label: 'Подготовка…',
          }),
          g());
      }
      clear(
        D,
        K,
        h(
          'div',
          {
            class: 'grid c2 bb-top',
          },
          Y,
          G
        ),
        V,
        N,
        j
      );
      Q();
      g();
    }
    async function X() {
      const H = P,
        c = (await api.get('/bbackup/history').catch(() => [])).filter((t) => t.exists);
      if (n(H)) return;
      const Q = input({
          value: l.archive || '',
          placeholder: 'Файл .omnibak',
          cls: 'grow',
          onInput: (t) => (l.archive = t),
        }),
        r = c.length
          ? select(
              [
                ['', 'Из истории…'],
                ...c.map((t) => [
                  t.file,
                  dateTime(t.createdAt) +
                    ' · ' +
                    bytes(t.size) +
                    ' · ' +
                    (t.kind === 'full' ? 'полный' : 'инкр.'),
                ]),
              ],
              '',
              (t) => {
                t && ((Q.value = t), (l.archive = t));
              }
            )
          : null,
        K = input({
          type: 'password',
          value: l.archivePwd,
          placeholder: 'Пароль архива',
          onEnter: () => G(),
        }),
        Z = h('div', {
          class: 'col',
        }),
        Y = h('div');
      async function G() {
        l.archive = Q.value.trim();
        l.archivePwd = K.value;
        if (!l.archive) return toast('Выберите архив', '', 'warning');
        clear(
          Z,
          h(
            'div',
            {
              class: 'card muted',
            },
            'Проверяю пароль и читаю архив…'
          )
        );
        const t = await guard(() =>
          api.post('/bbackup/inspect', {
            file: l.archive,
            password: l.archivePwd,
          })
        );
        l.inspected = t;
        if (!t) return clear(Z);
        F(Z);
      }
      clear(
        D,
        h(
          'div',
          {
            class: 'card',
          },
          h(
            'div',
            {
              class: 'row wrap',
            },
            Q,
            btn('', {
              icon: 'folder-open',
              cls: 'icon',
              onClick: async () => {
                const t = await pickFiles({
                  filters: [
                    {
                      name: 'Бэкап OmniSliv',
                      extensions: ['omnibak'],
                    },
                  ],
                });
                t[0] && ((Q.value = t[0]), (l.archive = t[0]));
              },
            }),
            r
          ),
          h(
            'div',
            {
              class: 'row mt-s',
            },
            K,
            btn('Открыть', {
              cls: 'primary',
              icon: 'unlock',
              onClick: G,
            })
          )
        ),
        Z,
        Y
      );
      if (l.inspected && l.inspected.file === l.archive) F(Z);
      M(Y);
    }
    function F(element) {
      const inspected = l.inspected;
      inspected.file = l.archive;
      const Q = [];
      if (!inspected.sameUser)
        Q.push(
          h(
            'div',
            {
              class: 'banner warn',
            },
            icon('user-x'),
            h(
              'div',
              h('b', 'Бэкап сделан на ' + inspected.machine + ' пользователем ' + inspected.user + '. '),
              'Зашифрованные пароли и cookies Chromium здесь не откроются — перенесите пароли через CSV (если добавляли его в бэкап) и импорт в браузере. Закладки, вкладки, история, расширения и настройки восстановятся.'
            )
          )
        );
      if (inspected.missing?.length)
        Q.push(
          h(
            'div',
            {
              class: 'banner warn',
            },
            icon('link-2-off'),
            h(
              'div',
              'Не найдены предыдущие архивы цепочки (' +
                inspected.missing.length +
                '). Положите их в ту же папку — без них инкрементальный бэкап восстановится не полностью.'
            )
          )
        );
      element.replaceChildren(
        h(
          'div',
          {
            class: 'card',
          },
          h(
            'div',
            {
              class: 'row wrap',
            },
            h(
              'b',
              {
                class: 'grow',
              },
              'Бэкап от ' + dateTime(inspected.createdAt)
            ),
            h(
              'span',
              {
                class: 'badge',
              },
              inspected.kind === 'full' ? 'полный' : 'инкрементальный'
            ),
            h(
              'span',
              {
                class: 'badge',
              },
              inspected.machine + ' · ' + inspected.user
            )
          ),
          inspected.note
            ? h(
                'div',
                {
                  class: 'small dim mt-s',
                },
                inspected.note
              )
            : null,
          inspected.warnings?.map((r) =>
            h(
              'div',
              {
                class: 'tiny muted mt-s',
              },
              '⚠ ' + r
            )
          ),
          h(
            'div',
            {
              class: 'row mt-s wrap',
            },
            btn('Извлечь читаемые копии…', {
              cls: 'sm',
              icon: 'file-down',
              onClick: () => U(false),
            }),
            inspected.passwordCsv?.length
              ? btn('Извлечь CSV паролей (' + inspected.passwordCsv.length + ')…', {
                  cls: 'sm ghost',
                  icon: 'key-round',
                  onClick: () => U(true),
                })
              : null
          )
        ),
        ...Q,
        ...inspected.profiles.map((r) => f(r))
      );
    }
    async function U(H) {
      const inspected = l.inspected;
      if (
        H &&
        !(await confirmDialog(
          'CSV содержит пароли открытым текстом. Извлеките его, импортируйте в браузер и сразу удалите файл. Продолжить?',
          {
            ok: 'Извлечь',
          }
        ))
      )
        return;
      const Q = await pickFolder('Куда извлечь');
      if (!Q) return;
      const K = await guard(() =>
        api.post('/bbackup/extract', {
          file: inspected.file,
          password: l.archivePwd,
          dest: Q,
          passwords: H,
        })
      );
      if (!K) return;
      toast('Извлечено', K.files + ' файлов', 'success');
      if (H)
        (window.omni.invoke('shell:open', K.dest),
          modal({
            title: 'Импорт паролей',
            icon: 'key-round',
            body: h(
              'div',
              {
                class: 'small',
              },
              CSV_IMPORT
            ),
            actions: [
              {
                label: 'Понятно',
                primary: true,
              },
            ],
          }));
      else window.omni.invoke('shell:open', K.index);
    }
    function f(H) {
      const c = H.stats || {},
        Q = (r, K) =>
          h(
            'div',
            {
              class: 'stat',
            },
            h(
              'div',
              {
                class: 'label',
              },
              r
            ),
            h(
              'div',
              {
                class: 'value',
              },
              num(K)
            )
          );
      return h(
        'div',
        {
          class: 'card',
        },
        h(
          'div',
          {
            class: 'card-head',
          },
          bicon(H.browserId),
          h('h3', plabel(H)),
          H.existsHere
            ? null
            : h(
                'span',
                {
                  class: 'badge',
                },
                'нет на этом ПК'
              ),
          H.keyMatches === false
            ? h(
                'span',
                {
                  class: 'badge warn',
                  title: 'Ключ шифрования браузера отличается от сохранённого',
                },
                'другой ключ'
              )
            : null
        ),
        h(
          'div',
          {
            class: 'grid c4',
          },
          Q('Закладки', c.bookmarks),
          Q('Вкладки', c.tabs),
          Q('История', c.history),
          Q('Расширения', c.extensions)
        ),
        h(
          'div',
          {
            class: 'row wrap mt-s',
          },
          H.categories.map((r) =>
            h(
              'span',
              {
                class: 'chip',
              },
              l.categories.find((K) => K.id === r)?.title || r
            )
          )
        ),
        H.skipped?.length
          ? h(
              'div',
              {
                class: 'tiny muted mt-s',
              },
              'Не попали в бэкап (браузер был открыт): ' + H.skipped.map((r) => r.p).join(', ')
            )
          : null,
        H.tabsNote
          ? h(
              'div',
              {
                class: 'tiny muted mt-s',
              },
              H.tabsNote
            )
          : null,
        H.notes?.map((r) =>
          h(
            'div',
            {
              class: 'tiny muted mt-s',
            },
            r
          )
        ),
        h(
          'div',
          {
            class: 'row mt wrap',
          },
          btn('Восстановить…', {
            cls: 'primary sm',
            icon: 'archive-restore',
            onClick: () => i(H),
          }),
          H.tabs?.windows?.length
            ? btn('Открыть вкладки (' + c.tabs + ')…', {
                cls: 'sm',
                icon: 'panels-top-left',
                onClick: () => I(H),
              })
            : null,
          H.extensions?.length
            ? btn('Расширения', {
                cls: 'sm ghost',
                icon: 'puzzle',
                onClick: () => u(H),
              })
            : null
        )
      );
    }
    async function i(H) {
      if (!l.profiles.length) await guard(() => z(false));
      const c = new Set(H.categories),
        Q = h(
          'div',
          {
            class: 'col',
          },
          H.categories.map((d) => {
            const C = l.categories.find((L) => L.id === d);
            return h(
              'label',
              {
                class: 'row small',
              },
              check(true, (L) => (L ? c.add(d) : c.delete(d))),
              C?.title || d,
              C?.secret
                ? h(
                    'span',
                    {
                      class: 'tiny muted',
                    },
                    ' — зашифровано браузером'
                  )
                : null
            );
          })
        ),
        r = l.profiles.filter((d) => d.family === H.family),
        K = r.map((d) => [d.key, plabel(d) + (d.key === H.key ? ' (тот же)' : '')]);
      let Z = 'same';
      const Y = select(K, r.find((d) => d.key === H.key)?.key || K[0]?.[0]),
        G = [
          ...new Map(
            l.profiles.filter((d) => d.family === H.family).map((d) => [d.browserId, d.browser])
          ).entries(),
        ];
      if (!G.some(([d]) => d === H.browserId)) G.unshift([H.browserId, H.browser]);
      const t = select(G, H.browserId),
        A = input({
          value: H.name + ' (из бэкапа)',
        }),
        v = toggle(false),
        V = h('div'),
        a = () =>
          clear(
            V,
            Z === 'profile' ? field('Профиль', Y) : null,
            Z === 'new'
              ? h(
                  'div',
                  {
                    class: 'grid c2',
                  },
                  field('Браузер', t),
                  field('Название профиля', A)
                )
              : null,
            Z === 'same'
              ? h(
                  'div',
                  {
                    class: 'tiny muted',
                  },
                  H.existsHere
                    ? 'Файлы выбранных категорий в профиле заменятся на сохранённые.'
                    : 'Профиля на этом ПК нет — он будет создан.'
                )
              : null
          );
      a();
      modal({
        title: 'Восстановить: ' + plabel(H),
        icon: 'archive-restore',
        wide: true,
        body: [
          field('Что восстановить', Q),
          field(
            'Куда',
            seg(
              [
                ['same', 'В тот же профиль'],
                ['profile', 'В другой профиль'],
                ['new', 'В новый профиль'],
              ],
              Z,
              (d) => {
                Z = d;
                a();
              }
            )
          ),
          V,
          H.family === 'chromium'
            ? h(
                'label',
                {
                  class: 'row small mt-s',
                },
                v,
                h(
                  'div',
                  h('div', 'Заменить ключ шифрования браузера сохранённым'),
                  h(
                    'div',
                    {
                      class: 'tiny muted',
                    },
                    'Нужно, только если пароли и cookies не открываются после восстановления (например, браузер переустанавливали). Пароли других профилей, сохранённые после бэкапа, перестанут открываться; откат вернёт всё как было.'
                  )
                )
              )
            : null,
          h(
            'div',
            {
              class: 'banner',
            },
            icon('shield-check'),
            h(
              'div',
              'Перед восстановлением закройте браузер. Заменённые файлы OmniSliv отложит — восстановление можно откатить.'
            )
          ),
        ],
        actions: [
          {
            label: 'Отмена',
          },
          {
            label: 'Восстановить',
            primary: true,
            onClick: async () => {
              if (!c.size) throw new Error('Выберите, что восстановить');
              const d = await api.post('/bbackup/restore', {
                file: l.inspected.file,
                password: l.archivePwd,
                profile: H.key,
                mode: Z,
                target: Z === 'profile' ? Y.value : null,
                browserId: Z === 'new' ? t.value : null,
                newName: Z === 'new' ? A.value : null,
                categories: [...c],
                replaceKey: v.input.checked,
              });
              l.profiles = [];
              s(d);
            },
          },
        ],
      });
    }
    function s(H) {
      modal({
        title: 'Восстановлено',
        icon: 'check-circle-2',
        wide: true,
        body: [
          h(
            'div',
            {
              class: 'small',
            },
            H.browser +
              ' · ' +
              H.profile +
              ': файлов — ' +
              H.restored +
              '. Прежние файлы (' +
              H.moved +
              ') отложены для отката.'
          ),
          h(
            'div',
            {
              class: 'tiny muted mt-s',
            },
            H.target
          ),
          H.warnings?.length
            ? h(
                'div',
                {
                  class: 'col mt-s',
                },
                H.warnings.map((c) =>
                  h(
                    'div',
                    {
                      class: 'banner warn',
                    },
                    icon('alert-triangle'),
                    h('div', c)
                  )
                )
              )
            : null,
        ],
        actions: [
          {
            label: 'Откатить',
            onClick: async () => {
              await api.post('/bbackup/undo', {
                undo: H.undo,
              });
              toast('Откат выполнен', '', 'success');
              S();
            },
          },
          {
            label: 'Готово',
            primary: true,
            onClick: () => S(),
          },
        ],
      });
    }
    async function M(H) {
      const c = await api.get('/bbackup/undo').catch(() => []);
      if (!c.length) return clear(H);
      clear(
        H,
        h(
          'div',
          {
            class: 'card',
          },
          h(
            'div',
            {
              class: 'card-head',
            },
            h('h3', 'Недавние восстановления')
          ),
          c.slice(0, 10).map((Q) =>
            h(
              'div',
              {
                class: 'row small bb-line',
              },
              icon('undo-2'),
              h(
                'span',
                {
                  class: 'grow',
                },
                Q.browser + ' — ' + relTime(Q.createdAt)
              ),
              h(
                'span',
                {
                  class: 'tiny muted',
                },
                'заменено ' + Q.moved + ', записано ' + Q.created
              ),
              btn('Откатить', {
                cls: 'sm ghost',
                onClick: async () => {
                  if (
                    !(await confirmDialog(
                      'Вернуть профиль «' +
                        Q.browser +
                        '» к состоянию до восстановления? Закройте браузер перед этим.'
                    ))
                  )
                    return;
                  if (
                    await guard(
                      () =>
                        api.post('/bbackup/undo', {
                          undo: Q.dir,
                        }),
                      'Откат выполнен'
                    )
                  )
                    M(H);
                },
              })
            )
          )
        )
      );
    }
    async function I(H) {
      if (!l.profiles.length) await guard(() => z(false));
      const c = new Set(),
        Q = (Z) => /^(https?|ftp|file):/i.test(Z),
        bbTabsElement = h(
          'div',
          {
            class: 'col bb-tabs',
          },
          H.tabs.windows.map((Z, Y) => {
            const G = Z.tabs.map((A) => {
              if (Q(A.url)) c.add(A.url);
              return h(
                'label',
                {
                  class: ['row small bb-tab', !Q(A.url) && 'muted'],
                },
                check(Q(A.url), (V) => (V ? c.add(A.url) : c.delete(A.url))),
                A.pinned ? icon('pin') : null,
                h(
                  'span',
                  {
                    class: 'grow ellipsis',
                    title: A.url,
                  },
                  A.title || A.url
                ),
                h(
                  'span',
                  {
                    class: 'tiny muted ellipsis bb-url',
                  },
                  A.url
                )
              );
            });
            return h(
              'details',
              {
                open: Y < 3,
              },
              h(
                'summary',
                h('b', 'Окно ' + (Y + 1)),
                h(
                  'span',
                  {
                    class: 'tiny muted',
                  },
                  ' · ' + Z.tabs.length + ' вкладок'
                )
              ),
              G
            );
          })
        ),
        K = select(
          [
            ['default', 'Браузер по умолчанию'],
            ...l.profiles.filter((Z) => Z.exe).map((Z) => [Z.key, plabel(Z)]),
          ],
          l.profiles.find((Z) => Z.key === H.key && Z.exe)?.key || 'default'
        );
      modal({
        title: 'Вкладки: ' + plabel(H),
        icon: 'panels-top-left',
        wide: true,
        body: [
          H.tabs.sourceDate
            ? h(
                'div',
                {
                  class: 'tiny muted',
                },
                'Сессия от ' + dateTime(H.tabs.sourceDate)
              )
            : null,
          H.tabs.note
            ? h(
                'div',
                {
                  class: 'tiny muted',
                },
                H.tabs.note
              )
            : null,
          bbTabsElement,
          field('Открыть в', K),
          h(
            'div',
            {
              class: 'tiny muted',
            },
            'Служебные страницы браузера (chrome://, about:) не открываются.'
          ),
        ],
        actions: [
          {
            label: 'Скопировать ссылки',
            onClick: () => {
              copy([...c].join('\n'), 'Ссылки скопированы');
              return false;
            },
          },
          {
            label: 'Открыть',
            primary: true,
            onClick: async () => {
              if (!c.size) throw new Error('Не выбрано ни одной вкладки');
              if (c.size > 40 && !(await confirmDialog('Открыть ' + c.size + ' вкладок?'))) return false;
              const Z = await api.post('/bbackup/launch', {
                target: K.value,
                urls: [...c],
                newWindow: true,
              });
              toast('Открыто вкладок', String(Z.opened), 'success');
            },
          },
        ],
      });
    }
    function u(H) {
      modal({
        title: 'Расширения: ' + plabel(H),
        icon: 'puzzle',
        wide: true,
        body: [
          h(
            'div',
            {
              class: 'tiny muted',
            },
            'Сами расширения и их данные восстанавливаются вместе с категорией «Расширения». В другом браузере их можно поставить заново по ссылкам:'
          ),
          h(
            'div',
            {
              class: 'col mt-s',
            },
            H.extensions.map((c) =>
              h(
                'div',
                {
                  class: 'row small bb-line',
                },
                icon('puzzle'),
                h(
                  'span',
                  {
                    class: 'grow',
                  },
                  c.name,
                  h(
                    'span',
                    {
                      class: 'tiny muted',
                    },
                    '  ' + (c.version || '') + (c.enabled ? '' : ' · выключено')
                  )
                ),
                c.url
                  ? btn('Магазин', {
                      cls: 'sm ghost',
                      icon: 'external-link',
                      onClick: () => window.omni.invoke('shell:external', c.url),
                    })
                  : h(
                      'span',
                      {
                        class: 'tiny muted',
                      },
                      'распакованное'
                    )
              )
            )
          ),
        ],
        actions: [
          {
            label: 'Закрыть',
            primary: true,
          },
        ],
      });
    }
    async function q() {
      const H = P,
        [Q] = await Promise.all([api.get('/bbackup/config'), l.profiles.length ? null : z(false)]);
      if (n(H)) return;
      const r = structuredClone(Q),
        K = toggle(r.enabled),
        Z = seg(
          [
            ['daily', 'Каждый день'],
            ['weekly', 'Раз в неделю'],
          ],
          r.frequency,
          (B) => {
            r.frequency = B;
            element.classList.toggle('hidden', B !== 'weekly');
          }
        ),
        Y = select(
          Array.from(
            {
              length: 24,
            },
            (B, e) => [e, String(e).padStart(2, '0') + ':00']
          ),
          r.hour
        ),
        G = select(WEEKDAYS, r.weekday),
        element = field('День недели', G);
      element.classList.toggle('hidden', r.frequency !== 'weekly');
      const A = input({
          type: 'number',
          value: r.keep,
          min: 1,
          style: {
            width: '90px',
          },
        }),
        v = input({
          type: 'number',
          value: r.fullEvery,
          min: 1,
          style: {
            width: '90px',
          },
        }),
        V = toggle(r.incremental),
        a = input({
          value: r.dest || '',
          placeholder: l.defaultDest,
          cls: 'grow',
        }),
        d = input({
          type: 'password',
          placeholder: r.hasPassword
            ? 'Пароль сохранён — введите новый, чтобы сменить'
            : 'Пароль архива (от 8 символов)',
          autocomplete: 'new-password',
        }),
        C = new Set(r.profiles),
        L = new Set(r.categories.length ? r.categories : l.categories.map((B) => B.id)),
        w = h(
          'div',
          {
            class: 'col',
          },
          h(
            'div',
            {
              class: 'tiny muted',
            },
            'Ничего не отмечено — все профили, в том числе новые'
          ),
          l.profiles.map((B) =>
            h(
              'label',
              {
                class: 'row small',
              },
              check(C.has(B.key), (e) => (e ? C.add(B.key) : C.delete(B.key))),
              bicon(B.browserId),
              plabel(B)
            )
          )
        ),
        R = h(
          'div',
          {
            class: 'col',
          },
          l.categories.map((B) =>
            h(
              'label',
              {
                class: 'row small',
              },
              check(L.has(B.id), (e) => (e ? L.add(B.id) : L.delete(B.id))),
              B.title
            )
          )
        ),
        N = () => ({
          ...r,
          enabled: K.input.checked,
          hour: +Y.value,
          weekday: +G.value,
          keep: +A.value || 7,
          fullEvery: +v.value || 7,
          incremental: V.input.checked,
          dest: a.value.trim() || null,
          profiles: [...C],
          categories: [...L],
        }),
        k = async () => {
          const B = await guard(
            () =>
              api.put('/bbackup/config', {
                config: N(),
                password: d.value || null,
              }),
            'Расписание сохранено'
          );
          if (B) S();
          return B;
        };
      clear(
        D,
        h(
          'div',
          {
            class: 'card',
          },
          h(
            'label',
            {
              class: 'row',
            },
            K,
            h('b', 'Автоматический бэкап'),
            h('span', {
              class: 'grow',
            }),
            Q.enabled && Q.nextRun
              ? h(
                  'span',
                  {
                    class: 'badge accent',
                  },
                  'следующий: ' + dateTime(Q.nextRun)
                )
              : null
          ),
          Q.lastRun
            ? h(
                'div',
                {
                  class: 'tiny muted mt-s',
                },
                'Последний: ' + dateTime(Q.lastRun) + ' — ' + (Q.lastResult || '')
              )
            : null,
          h(
            'div',
            {
              class: 'row wrap mt',
            },
            Z,
            field('Время', Y),
            element
          ),
          h(
            'div',
            {
              class: 'tiny muted',
            },
            'Если компьютер был выключен — бэкап выполнится при следующем запуске OmniSliv. Открытый браузер не мешает: занятые файлы будут пропущены, об этом придёт уведомление.'
          ),
          field(
            'Папка',
            h(
              'div',
              {
                class: 'row',
              },
              a,
              btn('', {
                icon: 'folder-open',
                cls: 'icon',
                onClick: async () => {
                  const B = await pickFolder();
                  if (B) a.value = B;
                },
              })
            )
          ),
          field(
            'Пароль архива',
            d,
            'Для бэкапов без вашего участия пароль хранится в OmniSliv под защитой Windows (DPAPI).'
          ),
          h(
            'div',
            {
              class: 'row wrap',
            },
            field('Хранить последних', A),
            h(
              'label',
              {
                class: 'row small',
              },
              V,
              'Инкрементальные'
            ),
            field('Полный каждые N', v)
          ),
          h(
            'div',
            {
              class: 'tiny muted',
            },
            'Старые архивы удаляются автоматически, но только те, от которых не зависят оставшиеся инкрементальные.'
          ),
          h(
            'div',
            {
              class: 'grid c2 mt',
            },
            field('Профили', w),
            field('Что сохранять', R)
          ),
          h(
            'div',
            {
              class: 'row mt',
            },
            btn('Сохранить', {
              cls: 'primary',
              icon: 'save',
              onClick: k,
            }),
            btn('Запустить сейчас', {
              icon: 'play',
              onClick: async () => {
                if (await k()) {
                  const B = await guard(() => api.post('/bbackup/config/run'));
                  B &&
                    ((l.tab = 'backup'),
                    W.set('backup'),
                    (l.progress = {
                      running: true,
                      auto: true,
                    }),
                    S());
                }
              },
            })
          )
        )
      );
    }
    async function y() {
      const H = P,
        c = await guard(() => api.get('/bbackup/history'));
      if (!c || n(H)) return;
      const Q = c.filter((r) => r.exists).reduce((r, K) => r + K.size, 0);
      clear(
        D,
        h(
          'div',
          {
            class: 'row',
          },
          h(
            'div',
            {
              class: 'small dim grow',
            },
            'Архивов: ' + c.length + ', занимают ' + bytes(Q)
          ),
          btn('Найти архивы в папке…', {
            cls: 'sm',
            icon: 'folder-search',
            onClick: async () => {
              const K = await pickFolder();
              if (K) {
                const Z = await guard(() =>
                  api.post('/bbackup/scan-folder', {
                    path: K,
                  })
                );
                Z && (toast('Найдено новых', String(Z.added), 'success'), S());
              }
            },
          })
        ),
        c.length
          ? h(
              'div',
              {
                class: 'card',
                style: {
                  padding: 0,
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
                    h('th', 'Дата'),
                    h('th', 'Тип'),
                    h('th', 'Профили'),
                    h(
                      'th',
                      {
                        class: 'num',
                      },
                      'Размер'
                    ),
                    h('th', '')
                  )
                ),
                h(
                  'tbody',
                  c.map((r) =>
                    h(
                      'tr',
                      {
                        class: r.exists ? '' : 'muted',
                      },
                      h(
                        'td',
                        {
                          class: 'small nowrap',
                        },
                        dateTime(r.createdAt),
                        r.auto
                          ? h(
                              'div',
                              {
                                class: 'tiny muted',
                              },
                              'по расписанию'
                            )
                          : null
                      ),
                      h(
                        'td',
                        h(
                          'span',
                          {
                            class: 'badge ' + (r.kind === 'full' ? 'accent' : ''),
                          },
                          r.kind === 'full' ? 'полный' : 'инкр.'
                        ),
                        r.skipped
                          ? h(
                              'span',
                              {
                                class: 'badge warn',
                                title: 'Файлы были заняты открытым браузером',
                              },
                              'пропущено ' + r.skipped
                            )
                          : null,
                        r.exists
                          ? null
                          : h(
                              'span',
                              {
                                class: 'badge danger',
                              },
                              'файла нет'
                            )
                      ),
                      h(
                        'td',
                        {
                          class: 'small',
                        },
                        r.profiles?.join(', ') || r.note || '—'
                      ),
                      h(
                        'td',
                        {
                          class: 'num small',
                        },
                        bytes(r.size)
                      ),
                      h(
                        'td',
                        {
                          class: 'nowrap',
                        },
                        r.exists
                          ? btn('', {
                              cls: 'sm ghost icon',
                              icon: 'archive-restore',
                              title: 'Восстановить',
                              onClick: () =>
                                J('restore', {
                                  file: r.file,
                                }),
                            })
                          : null,
                        r.exists
                          ? btn('', {
                              cls: 'sm ghost icon',
                              icon: 'folder-open',
                              title: 'Показать в папке',
                              onClick: () => window.omni.invoke('shell:show', r.file),
                            })
                          : null,
                        btn('', {
                          cls: 'sm ghost icon danger',
                          icon: 'trash-2',
                          title: 'Удалить',
                          onClick: async () => {
                            const K =
                              r.exists &&
                              (await confirmDialog(
                                'Удалить архив ' + bytes(r.size) + ' с диска? Это нельзя отменить.',
                                {
                                  danger: true,
                                  ok: 'Удалить файл',
                                }
                              ));
                            if (!K && r.exists) return;
                            if (
                              await guard(() =>
                                api.del('/bbackup/history/' + r.id + (K ? '?file=true' : ''))
                              )
                            )
                              S();
                          },
                        })
                      )
                    )
                  )
                )
              )
            )
          : empty('history', 'Бэкапов пока нет', 'Создайте первый на вкладке «Бэкап»')
      );
    }
    api.on('bbackup.progress', (H) => {
      l.progress = H;
      if (l.tab === 'backup') g();
      if (!H.running && H.result && l.tab === 'history') S();
    });
    api.on('bbackup.changed', () => {
      if (l.tab === 'history') S();
    });
    l.progress = await api.get('/bbackup/state').catch(() => null);
    S();
  },
  show(params) {
    if (params?.tab) this.go?.(params.tab, params);
  },
};
