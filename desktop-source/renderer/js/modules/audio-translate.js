import { api } from '../api.js';
import { h, clear, icon, btn, select, toggle, guard, toast, bytes } from '../ui.js';
const LANGS = [
  ['ru', 'Русский'],
  ['en', 'English'],
  ['uk', 'Українська'],
  ['de', 'Deutsch'],
  ['fr', 'Français'],
  ['es', 'Español'],
  ['it', 'Italiano'],
  ['pt', 'Português'],
  ['pl', 'Polski'],
  ['tr', 'Türkçe'],
  ['kk', 'Қазақша'],
  ['be', 'Беларуская'],
  ['zh', '中文'],
  ['ja', '日本語'],
  ['ko', '한국어'],
  ['ar', 'العربية'],
  ['hi', 'हिन्दी'],
  ['nl', 'Nederlands'],
  ['sv', 'Svenska'],
  ['cs', 'Čeština'],
  ['fi', 'Suomi'],
  ['vi', 'Tiếng Việt'],
  ['id', 'Indonesia'],
];
export function translatePane(element) {
  let l = null,
    D = {
      inputs: [],
      outputs: [],
    };
  const W = [],
    J = h('div', {
      class: 'col',
      style: {
        gap: '6px',
        maxHeight: '420px',
        overflow: 'auto',
      },
    }),
    z = async (H) => {
      l = (await guard(() => api.post('/livetr/config', H))) || l;
      u();
    };
  function P(H, c, Q, r) {
    return select(
      [['', r], ...H.map((K) => [K.id, K.name + (K.cable ? ' (VB-CABLE)' : '')])],
      c || '',
      Q
    );
  }
  let n = null;
  async function S() {
    n = 'scan';
    u();
    try {
      const micsData = await api.get('/livetr/mics'),
        c = micsData.mics.find((Q) => Q.peak >= 0.02 && Q.id !== micsData.current) || null;
      n = {
        found: c,
        mics: micsData.mics,
      };
    } catch (error) {
      n = {
        error: error.message,
      };
    }
    u();
  }
  function j(H) {
    const c = n;
    return h(
      'div',
      {
        class: 'banner warn col',
        style: {
          alignItems: 'stretch',
          gap: '8px',
        },
      },
      h(
        'div',
        {
          class: 'row',
          style: {
            gap: '8px',
          },
        },
        icon('mic-off'),
        h(
          'div',
          {
            class: 'grow',
          },
          h('b', 'С микрофона «' + H.input + '» не идёт звук.'),
          h(
            'div',
            {
              class: 'tiny',
            },
            'Скорее всего, вы говорите в другой микрофон, или он выключен кнопкой на гарнитуре.'
          )
        )
      ),
      c === 'scan'
        ? h(
            'div',
            {
              class: 'small',
            },
            '🎙 Говорите что-нибудь… слушаю все микрофоны'
          )
        : c?.found
          ? h(
              'div',
              {
                class: 'row',
                style: {
                  gap: '8px',
                },
              },
              h(
                'span',
                {
                  class: 'grow small',
                },
                'Голос слышен в «' + c.found.name + '».'
              ),
              btn('Переключить на него', {
                cls: 'sm primary',
                icon: 'check',
                onClick: () => {
                  const Q = c.found.id;
                  n = null;
                  z({
                    mic: Q,
                  });
                },
              })
            )
          : c?.mics
            ? h(
                'div',
                {
                  class: 'small',
                },
                'Ни один микрофон не слышит голоса. Проверьте, что микрофон подключён и не выключен на гарнитуре, и попробуйте ещё раз.'
              )
            : c?.error
              ? h(
                  'div',
                  {
                    class: 'small',
                  },
                  c.error
                )
              : null,
      c?.mics?.length
        ? h(
            'div',
            {
              class: 'col',
              style: {
                gap: '4px',
              },
            },
            c.mics.map((Q) =>
              h(
                'div',
                {
                  class: 'row',
                  style: {
                    gap: '8px',
                    alignItems: 'center',
                  },
                },
                h(
                  'span',
                  {
                    class: 'tiny grow ellipsis',
                    title: Q.name,
                  },
                  Q.name
                ),
                h(
                  'div',
                  {
                    class: 'progress',
                    style: {
                      width: '90px',
                      flex: 'none',
                    },
                  },
                  h('i', {
                    style: {
                      width: Math.min(100, Math.round(Math.sqrt(Q.peak) * 160)) + '%',
                    },
                  })
                ),
                Q.id === H.inputId
                  ? h(
                      'span',
                      {
                        class: 'tiny muted',
                        style: {
                          width: '74px',
                          textAlign: 'center',
                        },
                      },
                      'сейчас'
                    )
                  : btn('Выбрать', {
                      cls: 'sm ghost',
                      onClick: () => {
                        n = null;
                        z({
                          mic: Q.id,
                        });
                      },
                    })
              )
            )
          )
        : null,
      c === 'scan'
        ? null
        : h(
            'div',
            {
              class: 'row',
            },
            btn(c ? 'Искать ещё раз' : 'Найти, в какой микрофон я говорю', {
              cls: 'sm',
              icon: 'search',
              onClick: S,
            })
          )
    );
  }
  function g(H) {
    const config = l.config,
      r = H === 'me' ? l.me : l.them,
      K = r ? Math.min(100, Math.round(Math.sqrt(r.level || 0) * 220)) : 0,
      Z = H === 'me' ? 'Я говорю' : 'Мне говорят',
      Y =
        H === 'me'
          ? 'Говорите на «' +
            (LANGS.find((G) => G[0] === config.myLang)?.[1] || config.myLang) +
            '» — собеседник слышит «' +
            (LANGS.find((G) => G[0] === config.theirLang)?.[1] || config.theirLang) +
            '».'
          : 'Собеседник говорит на «' +
            (LANGS.find((G) => G[0] === config.theirLang)?.[1] || config.theirLang) +
            '» — вы слышите и читаете «' +
            (LANGS.find((G) => G[0] === config.myLang)?.[1] || config.myLang) +
            '».';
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
        icon(H === 'me' ? 'mic' : 'headphones', 18),
        h(
          'h3',
          {
            class: 'grow',
            style: {
              margin: 0,
            },
          },
          Z
        ),
        toggle(!!r, (G) =>
          guard(async () => {
            l = await api.post(G ? '/livetr/start' : '/livetr/stop', {
              dir: H,
            });
            u();
          })
        )
      ),
      h(
        'div',
        {
          class: 'small muted',
        },
        Y
      ),
      H === 'me'
        ? h(
            'div',
            {
              class: 'col',
              style: {
                gap: '6px',
              },
            },
            h(
              'div',
              {
                class: 'set-row',
              },
              h(
                'div',
                {
                  class: 'grow',
                },
                'Микрофон'
              ),
              P(
                D.inputs.filter((G) => !G.cable),
                config.mic,
                (G) =>
                  z({
                    mic: G,
                  }),
                'Микрофон по умолчанию'
              )
            ),
            h(
              'div',
              {
                class: 'set-row',
              },
              h(
                'div',
                {
                  class: 'grow',
                },
                h('div', 'Куда отправлять перевод'),
                h(
                  'div',
                  {
                    class: 'tiny muted',
                  },
                  'В Discord/Zoom/Telegram выберите микрофоном «CABLE Output»'
                )
              ),
              P(
                D.outputs,
                config.meOut,
                (G) =>
                  z({
                    meOut: G,
                  }),
                l.cable.installed ? 'VB-CABLE (рекомендуется)' : 'VB-CABLE не установлен'
              )
            ),
            !l.cable.installed
              ? h(
                  'div',
                  {
                    class: 'banner warn',
                  },
                  icon('alert-triangle'),
                  h(
                    'div',
                    'Нужен VB-CABLE — виртуальный микрофон. Установите его на вкладке «Войсченджер» (кнопка «Установить VB-CABLE»).'
                  )
                )
              : null
          )
        : h(
            'div',
            {
              class: 'col',
              style: {
                gap: '6px',
              },
            },
            h(
              'div',
              {
                class: 'set-row',
              },
              h(
                'div',
                {
                  class: 'grow',
                },
                h('div', 'Где звучит собеседник'),
                h(
                  'div',
                  {
                    class: 'tiny muted',
                  },
                  'Наушники или колонки, куда выводит звук Discord/Zoom'
                )
              ),
              P(
                D.outputs.filter((G) => !G.cable),
                config.theirSource,
                (G) =>
                  z({
                    theirSource: G,
                  }),
                'Устройство по умолчанию'
              )
            ),
            h(
              'div',
              {
                class: 'set-row',
              },
              h(
                'div',
                {
                  class: 'grow',
                },
                h('div', 'Озвучивать перевод'),
                h(
                  'div',
                  {
                    class: 'tiny muted',
                  },
                  'Иначе — только субтитры'
                )
              ),
              toggle(config.theirVoice, (G) =>
                z({
                  theirVoice: G,
                })
              )
            ),
            h(
              'div',
              {
                class: 'tiny muted',
              },
              'Слушаем всё, что звучит на этом устройстве, — игру и музыку лучше приглушить. Пока звучит перевод, собеседника не слушаем (чтобы не было эха).'
            )
          ),
      r?.silent || (H === 'me' && r && n === 'scan') ? j(r) : null,
      r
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
                  width: K + '%',
                  transition: 'width .1s',
                },
              })
            ),
            h(
              'div',
              {
                class: 'row tiny muted',
              },
              h('span', {
                class: 'dot-live',
              }),
              h(
                'span',
                {
                  class: 'grow',
                },
                r.status
              ),
              h('span', 'фраз: ' + r.phrases)
            )
          )
        : null
    );
  }
  const m = {};
  let x = null;
  const X = {
      high: 'высокое качество',
      medium: 'хорошее качество',
      low: 'быстрый',
      x_low: 'очень быстрый',
    },
    F = [
      ['auto', 'Авто'],
      ['piper', 'Нейроголоса на ПК'],
      ['windows', 'Голоса Windows'],
      ['google', 'Google онлайн'],
    ];
  async function U(H, c) {
    if (c || !m[H]) m[H] = await api.get('/tts/voices?lang=' + H).catch(() => null);
    return m[H];
  }
  function f(H, c) {
    try {
      x?.pause();
    } catch {}
    const searchParams = new URLSearchParams({
      lang: H,
      engine: c.engine || 'auto',
      voice: c.voice || '',
      rate: String(c.rate ?? 1),
      volume: String(c.volume ?? 1),
    });
    x = new Audio(api.url('/tts/preview?' + searchParams));
    x.play().catch((error) => toast('Не удалось прослушать', error.message, 'error'));
  }
  function i() {
    const config = l.config,
      Q = h(
        'div',
        {
          class: 'card col',
        },
        h(
          'div',
          {
            class: 'row',
          },
          icon('audio-lines', 18),
          h(
            'h3',
            {
              class: 'grow',
              style: {
                margin: 0,
              },
            },
            'Голос перевода'
          )
        ),
        h(
          'div',
          {
            class: 'small muted',
          },
          'Каким голосом звучит перевод. «Нейроголоса на ПК» (Piper) — живые голоса, по несколько на язык, работают без интернета и без пауз. Google — онлайн, один голос, длинные фразы режет на части.'
        )
      ),
      r = (K, Z, Y) => {
        const G = {
            engine: 'auto',
            voice: null,
            rate: 1,
            volume: 1,
            ...(config[K] || {}),
          },
          t = (V) =>
            z({
              [K]: {
                ...G,
                ...V,
              },
            }),
          A = h(
            'div',
            {
              class: 'col',
              style: {
                gap: '6px',
              },
            },
            h(
              'div',
              {
                class: 'row small muted',
              },
              h('span', {
                class: 'spinner sm',
              }),
              'Загружаю голоса…'
            )
          ),
          v = (V) => {
            const a = LANGS.find((L) => L[0] === Z)?.[1] || Z,
              d = h(
                'div',
                {
                  class: 'seg',
                },
                F.map(([L, w]) =>
                  h(
                    'button',
                    {
                      class: G.engine === L ? 'active' : '',
                      onClick: () =>
                        t({
                          engine: L,
                          voice: L === G.engine ? G.voice : null,
                        }),
                    },
                    w
                  )
                )
              );
            let C = null;
            if (!V)
              C = h(
                'div',
                {
                  class: 'tiny muted',
                },
                'Список голосов недоступен — проверьте интернет.'
              );
            else {
              if (G.engine === 'piper')
                C = !V.piperReady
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
                        'Нужен синтезатор Piper (22 МБ, один раз). Потом скачайте голос — он работает без интернета.'
                      ),
                      V.piperInstalling === 'installing'
                        ? h(
                            'div',
                            {
                              class: 'row small muted',
                            },
                            h('span', {
                              class: 'spinner sm',
                            }),
                            'Устанавливаю…'
                          )
                        : btn('Установить синтезатор', {
                            cls: 'sm primary',
                            icon: 'download',
                            onClick: () =>
                              guard(async () => {
                                await api.post('/tts/piper/install');
                                m[Z] = {
                                  ...V,
                                  piperInstalling: 'installing',
                                };
                                v(m[Z]);
                              }),
                          }),
                      String(V.piperInstalling || '').startsWith('error:')
                        ? h(
                            'div',
                            {
                              class: 'tiny',
                              style: {
                                color: 'var(--danger)',
                              },
                            },
                            V.piperInstalling.slice(6)
                          )
                        : null
                    )
                  : V.piper.length
                    ? h(
                        'div',
                        {
                          class: 'list',
                          style: {
                            maxHeight: '260px',
                            overflow: 'auto',
                          },
                        },
                        V.piper.map((L) => {
                          const w = typeof L.download === 'string' ? L.download : null,
                            R = G.voice === L.id;
                          return h(
                            'div',
                            {
                              class: ['item', R && 'sel'],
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
                                {
                                  class: 'ellipsis',
                                },
                                h('b', L.name),
                                R
                                  ? h(
                                      'span',
                                      {
                                        class: 'muted',
                                      },
                                      ' · выбран'
                                    )
                                  : null
                              ),
                              h(
                                'div',
                                {
                                  class: 'tiny muted',
                                },
                                [
                                  X[L.quality] || L.quality,
                                  bytes(L.size),
                                  w?.startsWith('downloading')
                                    ? 'скачиваю ' + w.split(' ')[1] + '%'
                                    : null,
                                  w?.startsWith('error:') ? w.slice(6) : null,
                                ]
                                  .filter(Boolean)
                                  .join(' · ')
                              )
                            ),
                            L.installed
                              ? btn('', {
                                  cls: 'sm ghost',
                                  icon: 'play',
                                  title: 'Прослушать',
                                  onClick: () =>
                                    f(Z, {
                                      ...G,
                                      engine: 'piper',
                                      voice: L.id,
                                    }),
                                })
                              : null,
                            L.installed
                              ? R
                                ? null
                                : btn('Выбрать', {
                                    cls: 'sm',
                                    onClick: () =>
                                      t({
                                        engine: 'piper',
                                        voice: L.id,
                                      }),
                                  })
                              : w?.startsWith('downloading')
                                ? h('span', {
                                    class: 'spinner sm',
                                  })
                                : btn('Скачать', {
                                    cls: 'sm',
                                    icon: 'download',
                                    onClick: () =>
                                      guard(async () => {
                                        await api.post('/tts/voices/' + L.id + '/download');
                                        L.download = 'downloading 0';
                                        v(V);
                                      }),
                                  }),
                            L.installed
                              ? btn('', {
                                  cls: 'sm ghost danger',
                                  icon: 'trash-2',
                                  title: 'Удалить голос',
                                  onClick: () =>
                                    guard(async () => {
                                      await api.del('/tts/voices/' + L.id);
                                      v(await U(Z, true));
                                    }),
                                })
                              : null
                          );
                        })
                      )
                    : h(
                        'div',
                        {
                          class: 'tiny muted',
                        },
                        'Для языка «' + a + '» нейроголосов пока нет — выберите Windows или Google.'
                      );
              else {
                if (G.engine === 'windows')
                  C = V.windows.length
                    ? h(
                        'div',
                        {
                          class: 'row',
                        },
                        select(
                          V.windows.map((L) => [
                            L.id,
                            '' + L.name + (L.gender === 'female' ? ' (жен.)' : ' (муж.)'),
                          ]),
                          G.voice || V.windows[0].id,
                          (L) =>
                            t({
                              engine: 'windows',
                              voice: L,
                            })
                        ),
                        btn('', {
                          cls: 'sm ghost',
                          icon: 'play',
                          title: 'Прослушать',
                          onClick: () =>
                            f(Z, {
                              ...G,
                              engine: 'windows',
                              voice: G.voice || V.windows[0].id,
                            }),
                        })
                      )
                    : h(
                        'div',
                        {
                          class: 'tiny muted',
                        },
                        'В Windows нет голоса для языка «' +
                          a +
                          '». Добавить: Параметры → Время и язык → Речь → «Добавить голоса».'
                      );
                else
                  G.engine === 'google'
                    ? (C = h(
                        'div',
                        {
                          class: 'tiny muted',
                        },
                        'Один голос на язык, нужен интернет. Длинные фразы Google режет на части по 200 символов.'
                      ))
                    : (C = h(
                        'div',
                        {
                          class: 'tiny muted',
                        },
                        'Сам выберет лучший доступный: скачанный нейроголос этого языка → голос Windows → Google.'
                      ));
              }
            }
            clear(
              A,
              h(
                'div',
                {
                  class: 'row',
                },
                h(
                  'b',
                  {
                    class: 'grow',
                  },
                  Y
                ),
                h(
                  'span',
                  {
                    class: 'tiny muted',
                  },
                  a
                )
              ),
              d,
              C,
              h(
                'div',
                {
                  class: 'row wrap',
                  style: {
                    gap: '14px',
                  },
                },
                h(
                  'label',
                  {
                    class: 'col',
                    style: {
                      gap: '2px',
                      minWidth: '160px',
                    },
                  },
                  h(
                    'span',
                    {
                      class: 'tiny muted',
                    },
                    'Скорость: ' + Number(G.rate).toFixed(1) + '×'
                  ),
                  h('input', {
                    type: 'range',
                    min: '0.6',
                    max: '1.8',
                    step: '0.1',
                    value: String(G.rate),
                    onChange: (L) =>
                      t({
                        rate: +L.target.value,
                      }),
                  })
                ),
                h(
                  'label',
                  {
                    class: 'col',
                    style: {
                      gap: '2px',
                      minWidth: '160px',
                    },
                  },
                  h(
                    'span',
                    {
                      class: 'tiny muted',
                    },
                    'Громкость: ' + Math.round(G.volume * 100) + '%'
                  ),
                  h('input', {
                    type: 'range',
                    min: '0.3',
                    max: '2',
                    step: '0.1',
                    value: String(G.volume),
                    onChange: (L) =>
                      t({
                        volume: +L.target.value,
                      }),
                  })
                ),
                btn('Прослушать', {
                  cls: 'sm',
                  icon: 'play',
                  onClick: () => f(Z, G),
                })
              ),
              h(
                'div',
                {
                  class: 'tiny muted',
                },
                'Фраза для проверки: «' + (V?.sample || '') + '»'
              )
            );
            window.lucide?.createIcons?.();
          };
        U(Z).then(v);
        return A;
      };
    Q.append(
      r('ttsMe', config.theirLang, 'Собеседник слышит'),
      h('hr', {
        style: {
          border: 0,
          borderTop: '1px solid var(--border)',
          width: '100%',
        },
      }),
      r('ttsThem', config.myLang, 'Вы слышите')
    );
    return Q;
  }
  function s() {
    const config = l.config,
      Q = l.models.some((r) => r.installed);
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
        icon('brain', 18),
        h(
          'h3',
          {
            class: 'grow',
            style: {
              margin: 0,
            },
          },
          'Распознавание речи'
        )
      ),
      h(
        'div',
        {
          class: 'small muted',
        },
        'Речь распознаётся прямо на компьютере (Whisper) — без отправки голоса в интернет. Перевод и озвучка — онлайн-переводчиком.'
      ),
      l.models.map((r) => {
        const download = r.download,
          Z = download && !download.finished;
        return h(
          'div',
          {
            class: 'item row',
            style: {
              gap: '8px',
            },
          },
          h('input', {
            type: 'radio',
            name: 'lt-model',
            checked: config.model === r.id,
            disabled: !r.installed,
            onChange: () =>
              z({
                model: r.id,
              }),
          }),
          h(
            'div',
            {
              class: 'grow',
              style: {
                minWidth: 0,
              },
            },
            h('b', r.title),
            h(
              'div',
              {
                class: 'tiny muted',
              },
              r.about
            ),
            Z
              ? h(
                  'div',
                  {
                    class: 'progress',
                    style: {
                      marginTop: '4px',
                    },
                  },
                  h('i', {
                    style: {
                      width: Math.max(2, Math.round((download.done / download.total) * 100)) + '%',
                    },
                  })
                )
              : null,
            download?.error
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
          r.installed
            ? h(
                'span',
                {
                  class: 'tiny muted',
                },
                config.model === r.id ? 'выбрана' : 'скачана'
              )
            : Z
              ? h(
                  'span',
                  {
                    class: 'tiny muted',
                  },
                  bytes(download.done) +
                    ' / ' +
                    bytes(download.total) +
                    (download.note ? ' · ' + download.note : '')
                )
              : btn('Скачать', {
                  cls: ['sm', r.id === 'good' ? 'primary' : ''].join(' '),
                  icon: 'download',
                  onClick: () =>
                    guard(async () => {
                      l = await api.post('/livetr/download', {
                        id: r.id,
                      });
                      u();
                    }),
                })
        );
      }),
      !Q
        ? h(
            'div',
            {
              class: 'tiny muted',
            },
            'Скачайте хотя бы одну — «Точная» подходит большинству.'
          )
        : null,
      l.engine
        ? h(
            'div',
            {
              class: 'tiny muted',
            },
            l.engine === 'gpu'
              ? '⚡ Распознавание идёт на видеокарте.'
              : '🐢 Распознавание идёт на процессоре (видеокарта не подошла) — если задержка большая, выберите «Быструю».'
          )
        : null,
      h(
        'div',
        {
          class: 'tiny muted',
        },
        'Задержка: фраза переводится, когда вы сделали паузу, — обычно через 1–4 секунды. Короче пауза — быстрее, но длинные фразы режутся на части.'
      ),
      h(
        'div',
        {
          class: 'set-row',
        },
        h(
          'div',
          {
            class: 'grow',
          },
          'Пауза конца фразы'
        ),
        select(
          [
            [400, '0.4 с — быстрее'],
            [600, '0.6 с'],
            [900, '0.9 с'],
            [1300, '1.3 с — длинные фразы'],
          ],
          config.pauseMs,
          (r) =>
            z({
              pauseMs: +r,
            })
        )
      )
    );
  }
  function M() {
    const config = l.config;
    return h(
      'div',
      {
        class: 'card col',
      },
      h(
        'div',
        {
          class: 'row wrap',
          style: {
            gap: '10px',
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
            'span',
            {
              class: 'tiny muted',
            },
            'Мой язык'
          ),
          select(LANGS, config.myLang, (Q) =>
            z({
              myLang: Q,
            })
          )
        ),
        btn('', {
          cls: 'sm ghost',
          icon: 'arrow-left-right',
          title: 'Поменять местами',
          onClick: () =>
            z({
              myLang: config.theirLang,
              theirLang: config.myLang,
            }),
        }),
        h(
          'div',
          {
            class: 'col',
            style: {
              gap: '4px',
            },
          },
          h(
            'span',
            {
              class: 'tiny muted',
            },
            'Язык собеседника'
          ),
          select(LANGS, config.theirLang, (Q) =>
            z({
              theirLang: Q,
            })
          )
        )
      ),
      l.me || l.them
        ? h(
            'div',
            {
              class: 'tiny muted',
            },
            'Изменения применяются сразу — перевод перезапускается сам.'
          )
        : null
    );
  }
  function I() {
    clear(
      J,
      W.length
        ? W.slice(-40)
            .reverse()
            .map((H) =>
              h(
                'div',
                {
                  class: 'card col',
                  style: {
                    gap: '2px',
                    padding: '8px 10px',
                  },
                },
                h(
                  'div',
                  {
                    class: 'row tiny muted',
                  },
                  icon(H.dir === 'me' ? 'mic' : 'headphones', 12),
                  H.dir === 'me' ? 'Вы' : 'Собеседник',
                  h('span', {
                    class: 'grow',
                  }),
                  new Date(H.at).toLocaleTimeString('ru-RU')
                ),
                h(
                  'div',
                  {
                    class: 'small muted',
                  },
                  H.original
                ),
                h('div', h('b', H.translated))
              )
            )
        : h(
            'div',
            {
              class: 'tiny muted',
            },
            'Здесь появятся фразы и их перевод.'
          )
    );
  }
  function u() {
    if (!l)
      return clear(
        element,
        h(
          'div',
          {
            class: 'row muted',
          },
          h('span', {
            class: 'spinner sm',
          }),
          'Загружаю…'
        )
      );
    clear(
      element,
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
          M(),
          g('me'),
          g('them'),
          i(),
          s()
        ),
        h(
          'div',
          {
            class: 'col',
          },
          h(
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
              'Разговор'
            ),
            J
          )
        )
      )
    );
    I();
    window.lucide?.createIcons?.();
  }
  let q = [],
    y = 0;
  return {
    async load() {
      !q.length &&
        ((q = [
          api.on('livetr.state', (H) => {
            l = H;
            u();
          }),
          api.on('tts.changed', () => {
            for (const H of Object.keys(m)) delete m[H];
            u();
          }),
          api.on('livetr.line', (H) => {
            W.push(H);
            I();
          }),
        ]),
        (y = setInterval(async () => {
          (l?.me || l?.them) &&
            element.isConnected &&
            !element.classList.contains('hidden') &&
            ((l = await api.get('/livetr').catch(() => l)), u());
        }, 700)));
      [l, D] = await Promise.all([
        api.get('/livetr'),
        api.get('/audio/devices').catch(() => ({
          inputs: [],
          outputs: [],
        })),
      ]);
      if (!W.length) W.push(...(l.lines || []));
      u();
    },
    destroy() {
      q.forEach((H) => H());
      clearInterval(y);
    },
  };
}
