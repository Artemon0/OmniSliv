import { api, settings } from '../api.js';
import {
  h,
  clear,
  icon,
  btn,
  iconBtn,
  select,
  toggle,
  seg,
  guard,
  toast,
  promptDialog,
  confirmDialog,
  keycaps,
  input,
  debounce,
} from '../ui.js';
import { recordHotkey } from '../hotkey-recorder.js';
import { meter, slider } from '../audio-mixer.js';
const CABLE_URL = 'https://vb-audio.com/Cable/',
  voiceCfg = () => settings.get().audio?.voice || {},
  audioHk = () => settings.get().audio?.hotkeys || {},
  patchVoice = (o) =>
    guard(() =>
      settings.patch({
        audio: {
          voice: o,
        },
      })
    ),
  shortName = (o) =>
    String(o || '').replace(/\s*\((?:High Definition Audio|Realtek.*?|NVIDIA.*?)\)\s*$/i, '');
export function hotkeyButton(o, l, D) {
  const auHkButton = h(
    'button',
    {
      class: 'btn sm au-hk',
      type: 'button',
      title: 'Нажмите, чтобы назначить сочетание',
    },
    keycaps(l, {
      empty: 'назначить',
    })
  );
  auHkButton.addEventListener('click', async () => {
    const J = await recordHotkey({
      title: o,
      current: l,
    });
    if (J === null) return;
    await D(J);
    clear(
      auHkButton,
      keycaps(J, {
        empty: 'назначить',
      })
    );
  });
  return auHkButton;
}
const deepClone = (o) => JSON.parse(JSON.stringify(o ?? null));
export function voicePane(o) {
  let l = null,
    D = [],
    W = [],
    J = [],
    z = null,
    P = false,
    n = '',
    S = '',
    j = null,
    g = false;
  const m = meter('big'),
    x = meter('big'),
    auStatusElement = h('div', {
      class: 'col au-status',
    }),
    F = h('div', {
      class: 'col',
    }),
    U = h('div', {
      class: 'col',
    }),
    f = h('div', {
      class: 'col',
    }),
    i = h('div', {
      class: 'col',
    }),
    s = h('div', {
      class: 'col',
    }),
    M = h('div', {
      class: 'col',
    }),
    I = h('div'),
    u = h(
      'span',
      {
        class: 'badge',
        title: 'Микрофон → эффекты → выход. Discord и игры добавляют свою задержку сети.',
      },
      '— мс'
    ),
    q = h(
      'span',
      {
        class: 'badge',
      },
      'говорите'
    );
  clear(
    o,
    h(
      'div',
      {
        class: 'col au-voice',
      },
      I,
      h(
        'div',
        {
          class: 'grid au-grid',
        },
        h(
          'div',
          {
            class: 'card',
          },
          auStatusElement,
          h(
            'div',
            {
              class: 'au-levels',
            },
            h(
              'div',
              {
                class: 'row small',
              },
              h(
                'span',
                {
                  class: 'au-lbl muted',
                },
                'Микрофон'
              ),
              m
            ),
            h(
              'div',
              {
                class: 'row small',
              },
              h(
                'span',
                {
                  class: 'au-lbl muted',
                },
                'В выход'
              ),
              x
            )
          ),
          F
        ),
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
            icon('sparkles'),
            h('h3', 'Чистка голоса'),
            h(
              'div',
              {
                class: 'actions',
              },
              h(
                'span',
                {
                  class: 'tiny muted',
                },
                'до эффектов'
              )
            )
          ),
          U
        )
      ),
      h(
        'div',
        {
          class: 'card',
        },
        s
      ),
      h(
        'div',
        {
          class: 'card',
        },
        M
      ),
      h(
        'div',
        {
          class: 'grid au-grid',
        },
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
            icon('radio'),
            h('h3', 'Кнопка рации и сочетания')
          ),
          f
        ),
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
            icon('headphones'),
            h('h3', 'Проба A/B')
          ),
          i
        )
      )
    )
  );
  async function y() {
    const [B, e, b, T] = await Promise.all([
      api.get('/audio/voice'),
      api
        .get('/audio/devices')
        .then((O) => [
          ...(O.inputs || []).map((p0) => ({
            ...p0,
            flow: 'capture',
          })),
          ...(O.outputs || []).map((p0) => ({
            ...p0,
            flow: 'render',
          })),
        ])
        .catch(() =>
          api
            .get('/audio/mixer')
            .then((O) => O.devices)
            .catch(() => [])
        ),
      api.get('/audio/presets'),
      J.length ? J : api.get('/audio/effects'),
    ]);
    l = B;
    D = e;
    W = b;
    J = T;
    if (!l.cable?.installed) j = await api.get('/audio/vbcable').catch(() => null);
    c();
  }
  const H = async () => {
    l = await api.get('/audio/voice');
    r();
    Y();
  };
  function c() {
    Q();
    r();
    Y();
    G();
    w();
    N();
    t();
    a();
  }
  function Q() {
    if (l.cable?.installed) {
      clear(
        I,
        h(
          'div',
          {
            class: 'banner ok-banner',
          },
          icon('check-circle-2'),
          h(
            'div',
            {
              class: 'grow',
            },
            h('b', 'VB-CABLE установлен. '),
            'Голос идёт в «' +
              l.cable.inputName +
              '». В Discord, Telegram или игре выберите микрофоном ',
            h('b', '«' + (l.cable.outputName || 'CABLE Output') + '»'),
            '. Или назначьте его приложению в «Микшере» (Микрофон приложения).'
          )
        )
      );
      return;
    }
    const B = D.find((T) => T.flow === 'render' && /Steam Streaming Microphone/i.test(T.name)),
      e = j || {
        state: 'idle',
      };
    e.state === 'idle' &&
      !g &&
      ((g = true),
      api
        .post('/audio/vbcable/download')
        .then((T) => {
          j = T;
          Q();
        })
        .catch(() => {}));
    const b =
      e.state === 'downloading'
        ? h(
            'div',
            {
              class: 'row small',
            },
            h('span', {
              class: 'spinner',
            }),
            'Скачиваю VB-CABLE с vb-audio.com' + (e.progress ? ' — ' + e.progress + '%' : '') + '…'
          )
        : e.state === 'ready'
          ? btn('Установить VB-CABLE', {
              cls: 'sm primary',
              icon: 'download',
              onClick: () =>
                guard(async () => {
                  j = await api.post('/audio/vbcable/install');
                  Q();
                }),
            })
          : e.state === 'launched'
            ? h(
                'div',
                {
                  class: 'small',
                },
                h('b', 'Установщик открыт. '),
                'Нажмите в нём «Install Driver», дождитесь сообщения об успехе и перезагрузите компьютер — после этого OmniSliv сам направит голос в кабель.'
              )
            : e.state === 'error'
              ? h(
                  'div',
                  {
                    class: 'row wrap',
                  },
                  h(
                    'span',
                    {
                      class: 'small',
                      style: {
                        color: 'var(--warn)',
                      },
                    },
                    e.error || 'Не удалось скачать'
                  ),
                  btn('Повторить', {
                    cls: 'sm',
                    icon: 'refresh-cw',
                    onClick: () =>
                      guard(async () => {
                        j = await api.post('/audio/vbcable/download');
                        Q();
                      }),
                  })
                )
              : null;
    clear(
      I,
      h(
        'div',
        {
          class: 'banner warn-banner',
        },
        icon('cable'),
        h(
          'div',
          {
            class: 'grow col',
            style: {
              gap: '6px',
            },
          },
          h(
            'b',
            'Чтобы Discord, Telegram и игры слышали изменённый голос и звуки, нужен драйвер VB-CABLE'
          ),
          h(
            'div',
            'Windows не даёт программам подмешивать звук в настоящий микрофон без драйвера. Бесплатный VB-CABLE добавляет устройство «CABLE Output»: OmniDesk отправляет туда голос и звуки саундпада, а в Discord/игре вы выбираете его микрофоном. OmniDesk сам скачивает драйвер с официального сайта vb-audio.com и проверяет подпись автора.'
          ),
          b,
          h(
            'div',
            {
              class: 'tiny muted',
            },
            'После установки и перезагрузки: Discord/Telegram/игра → Микрофон → «CABLE Output». Свой звук и наушники не трогаются.'
          ),
          B
            ? h(
                'div',
                {
                  class: 'small muted',
                },
                'Без установки можно попробовать «Steam Streaming Microphone»: выберите выходом «',
                B.name,
                '», а в программе — микрофон «Microphone (Steam Streaming Microphone)». Он заметно громче — уменьшите «Выход».'
              )
            : null,
          h(
            'div',
            {
              class: 'row',
            },
            btn('Проверить снова', {
              cls: 'sm',
              icon: 'refresh-cw',
              onClick: y,
            }),
            btn('Сайт VB-Audio', {
              cls: 'sm ghost',
              icon: 'external-link',
              onClick: () => window.omni.invoke('shell:external', CABLE_URL),
            })
          )
        )
      )
    );
  }
  function r() {
    const running = l.running;
    clear(
      auStatusElement,
      h(
        'div',
        {
          class: 'row',
        },
        h(
          'button',
          {
            class: ['au-power', running && 'on'],
            title: running ? 'Выключить войсченджер' : 'Включить войсченджер',
            onClick: () =>
              guard(async () => {
                l = await api.post(running ? '/audio/voice/stop' : '/audio/voice/start');
                r();
                N();
              }),
          },
          icon('power', 26)
        ),
        h(
          'div',
          {
            class: 'grow col',
            style: {
              gap: '2px',
            },
          },
          h('b', running ? 'Войсченджер работает' : 'Войсченджер выключен'),
          h(
            'div',
            {
              class: 'small muted ellipsis',
            },
            running
              ? shortName(l.input) +
                  ' → ' +
                  (l.output ? shortName(l.output) : 'никуда (нет кабеля)') +
                  (l.monitor && voiceCfg().monitor ? ' · слышу себя' : '')
              : 'Голос не обрабатывается, микрофон не занят'
          ),
          l.error
            ? h(
                'div',
                {
                  class: 'small',
                  style: {
                    color: 'var(--warn)',
                  },
                },
                l.error
              )
            : null,
          K()
        ),
        h(
          'div',
          {
            class: 'col',
            style: {
              alignItems: 'flex-end',
              gap: '4px',
            },
          },
          running ? u : null,
          running && voiceCfg().ptt && voiceCfg().ptt !== 'off' ? q : null,
          voiceCfg().bypass
            ? h(
                'span',
                {
                  class: 'badge warn',
                },
                'эффекты выкл.'
              )
            : null
        )
      )
    );
    u.textContent = l.latency ? l.latency + ' мс' : '— мс';
    Z(l.talking);
  }
  function K() {
    const defaults = l.defaults;
    if (!defaults || (!defaults.outputIsCable && !defaults.inputIsCable)) return null;
    const e = [
      defaults.outputIsCable ? 'вывод звука Windows — «' + shortName(defaults.outputName) + '»' : null,
      defaults.inputIsCable ? 'микрофон Windows — «' + shortName(defaults.inputName) + '»' : null,
    ]
      .filter(Boolean)
      .join(', ');
    return h(
      'div',
      {
        class: 'banner warn',
        style: {
          marginTop: '6px',
        },
      },
      icon('alert-triangle'),
      h(
        'div',
        {
          class: 'grow',
        },
        h('b', 'VB-CABLE стал устройством Windows по умолчанию'),
        h(
          'div',
          {
            class: 'small',
          },
          'Сейчас ' +
            e +
            '. Из-за этого Discord играет голос собеседника прямо в кабель, и собеседники слышат сами себя (или появляется эхо). Кабель нужно выбирать только микрофоном в Discord/Zoom.'
        )
      ),
      btn('Исправить', {
        cls: 'sm primary',
        icon: 'wrench',
        onClick: () =>
          guard(async () => {
            const b = await api.post('/audio/fix-defaults');
            toast(
              'Устройства Windows',
              b.changed.length ? 'Вернул: ' + b.changed.join(', ') : 'Менять нечего',
              'success'
            );
            l = await api.get('/audio/voice');
            r();
          }),
      })
    );
  }
  function Z(B) {
    q.textContent = B ? '🎙 в эфире' : 'молчит';
    q.className = 'badge ' + (B ? 'ok' : '');
  }
  function Y() {
    const B = voiceCfg(),
      e = D.filter((p2) => p2.flow === 'capture'),
      b = D.filter((p2) => p2.flow === 'render'),
      T = b.find((p2) => p2.cable && /input/i.test(p2.name)),
      O = select(
        [['', 'Микрофон Windows по умолчанию'], ...e.map((p2) => [p2.id, shortName(p2.name)])],
        B.inputId || '',
        (p2) =>
          patchVoice({
            inputId: p2,
          }).then(H)
      ),
      p0 = select(
        [
          ['', T ? 'Авто: ' + shortName(T.name) : 'Авто: VB-CABLE (не найден)'],
          ...b.map((p2) => [p2.id, shortName(p2.name)]),
        ],
        B.outputId || '',
        (p2) =>
          patchVoice({
            outputId: p2,
          }).then(H)
      ),
      p1 = select(
        [
          ['', 'Устройство по умолчанию'],
          ...b.filter((p2) => !p2.cable).map((p2) => [p2.id, shortName(p2.name)]),
        ],
        B.monitorId || '',
        (p2) =>
          patchVoice({
            monitorId: p2,
          })
      );
    clear(
      F,
      h(
        'div',
        {
          class: 'au-form',
        },
        h('label', 'Микрофон'),
        O,
        h(
          'label',
          {
            title: 'Сюда уходит обработанный голос. Для Discord/игр — CABLE Input.',
          },
          'Голос в'
        ),
        p0,
        h('label', 'Слышать себя'),
        h(
          'div',
          {
            class: 'row',
          },
          toggle(!!B.monitor, (p2) =>
            patchVoice({
              monitor: p2,
            })
          ),
          p1
        ),
        h('label', 'Громкость себе'),
        slider({
          value: Math.round((B.monitorVolume ?? 0.8) * 100),
          max: 150,
          onInput: (p2) =>
            patchVoice({
              monitorVolume: p2 / 100,
            }),
        }),
        h('label', 'Выход'),
        slider({
          value: B.outputGain ?? 0,
          min: -24,
          max: 12,
          step: 0.5,
          fmt: (p2) => '' + (p2 > 0 ? '+' : '') + p2 + ' дБ',
          onInput: (p2) =>
            patchVoice({
              outputGain: p2,
            }),
        })
      ),
      h(
        'label',
        {
          class: 'row small',
        },
        toggle(!!B.autoStart, (p2) =>
          patchVoice({
            autoStart: p2,
          })
        ),
        'Включать при запуске OmniSliv'
      )
    );
  }
  function G() {
    const B = voiceCfg();
    clear(
      U,
      h(
        'div',
        {
          class: 'au-form',
        },
        h('label', 'Усиление'),
        slider({
          value: B.inputGain ?? 0,
          min: -12,
          max: 30,
          step: 0.5,
          fmt: (e) => '' + (e > 0 ? '+' : '') + e + ' дБ',
          onInput: (e) =>
            patchVoice({
              inputGain: e,
            }),
        }),
        h('label', 'Срез гула'),
        h(
          'div',
          {
            class: 'row small',
          },
          toggle(B.hpf !== false, (e) =>
            patchVoice({
              hpf: e,
            })
          ),
          h(
            'span',
            {
              class: 'muted',
            },
            'ниже 80 Гц — стол, вентилятор, «бубнение»'
          )
        ),
        h('label', 'Шумодав'),
        h(
          'div',
          {
            class: 'row',
          },
          toggle(B.denoise !== false, (e) =>
            patchVoice({
              denoise: e,
            })
          ),
          slider({
            value: B.denoiseAmount ?? 55,
            onInput: (e) =>
              patchVoice({
                denoiseAmount: e,
              }),
          })
        ),
        h('label', 'Гейт'),
        h(
          'div',
          {
            class: 'row',
          },
          toggle(B.gate !== false, (e) =>
            patchVoice({
              gate: e,
            })
          ),
          slider({
            value: B.gateThreshold ?? -52,
            min: -80,
            max: -10,
            fmt: (e) => e + ' дБ',
            onInput: (e) =>
              patchVoice({
                gateThreshold: e,
              }),
          })
        ),
        h('label', 'Компрессор'),
        h(
          'div',
          {
            class: 'row small',
          },
          toggle(!!B.compressor, (e) =>
            patchVoice({
              compressor: e,
            })
          ),
          h(
            'span',
            {
              class: 'muted',
            },
            'ровная громкость: тихое громче, крик тише'
          )
        )
      ),
      h(
        'div',
        {
          class: 'tiny muted',
        },
        'Гейт закрывает микрофон в паузах (порог — где «тишина» на индикаторе). Шумодав убирает постоянный фон.'
      )
    );
  }
  function t() {
    const B = voiceCfg().preset || 'clean',
      e = [...new Set(W.map((p0) => p0.category))],
      b = n.trim().toLowerCase(),
      T = W.filter(
        (p0) =>
          (!S || (S === '★' ? p0.favorite : p0.category === S)) &&
          (!b || (p0.name + ' ' + p0.hint + ' ' + p0.category).toLowerCase().includes(b))
      ),
      O = input({
        value: n,
        placeholder: 'Поиск голоса…',
        cls: 'sm',
        onInput: debounce((p0) => {
          n = p0;
          t();
          O.focus();
        }, 150),
      });
    clear(
      s,
      h(
        'div',
        {
          class: 'card-head',
        },
        icon('drama'),
        h('h3', 'Голоса'),
        h(
          'div',
          {
            class: 'actions',
          },
          O,
          btn(voiceCfg().bypass ? 'Эффекты выключены' : 'Эффекты включены', {
            cls: 'sm ' + (voiceCfg().bypass ? 'danger' : ''),
            icon: voiceCfg().bypass ? 'eye-off' : 'eye',
            onClick: () =>
              patchVoice({
                bypass: !voiceCfg().bypass,
              }).then(() => {
                t();
                r();
              }),
          })
        )
      ),
      h(
        'div',
        {
          class: 'row wrap',
          style: {
            marginBottom: '10px',
          },
        },
        [['', 'Все'], ['★', '★ Избранные'], ...e.map((p0) => [p0, p0])].map(([p0, p1]) =>
          h(
            'span',
            {
              class: ['chip', S === p0 && 'active'],
              onClick: () => {
                S = p0;
                t();
              },
            },
            p1
          )
        )
      ),
      h(
        'div',
        {
          class: 'au-presets',
        },
        T.map((p0) =>
          h(
            'div',
            {
              class: ['au-preset', p0.id === B && 'active'],
              title: p0.hint,
              onClick: () =>
                guard(async () => {
                  await api.post('/audio/voice/preset', {
                    id: p0.id,
                  });
                  await settings.load();
                  z = null;
                  P = false;
                  t();
                  a();
                  H();
                }),
            },
            icon(p0.icon || 'mic', 22),
            h(
              'div',
              {
                class: 'grow',
              },
              h(
                'div',
                {
                  class: 'au-pname ellipsis',
                },
                p0.name
              ),
              h(
                'div',
                {
                  class: 'tiny muted ellipsis',
                },
                p0.builtin ? p0.category : 'свой'
              )
            ),
            p0.hotkey
              ? h(
                  'span',
                  {
                    class: 'tiny muted',
                  },
                  keycaps(p0.hotkey)
                )
              : null,
            h(
              'span',
              {
                class: ['au-star', p0.favorite && 'on'],
                title: 'В избранное (по сочетанию «следующий голос» переключаются избранные)',
                onClick: (p1) => {
                  p1.stopPropagation();
                  A(p0, {
                    favorite: !p0.favorite,
                  });
                },
              },
              icon('star', 14)
            )
          )
        ),
        T.length
          ? null
          : h(
              'div',
              {
                class: 'small muted',
              },
              'Ничего не найдено'
            )
      )
    );
  }
  async function A(B, e) {
    await guard(async () => {
      await api.post('/audio/presets', {
        ...B,
        ...e,
      });
      W = await api.get('/audio/presets');
      t();
      a();
    });
  }
  const v = debounce(
      () =>
        api
          .post('/audio/voice/chain', {
            chain: z,
          })
          .catch(() => {}),
      60
    ),
    V = () => W.find((B) => B.id === (voiceCfg().preset || 'clean'));
  function a() {
    const B = V();
    if (!B) {
      clear(M);
      return;
    }
    if (!z) z = deepClone(B.chain || []);
    const e = JSON.stringify(z) !== JSON.stringify(B.chain || []),
      b = select(
        [['', '+ Добавить эффект…'], ...J.map((T) => [T.type, T.title])],
        '',
        (T) => {
          if (!T) return;
          z.push({
            type: T,
            on: true,
            params: {},
          });
          P = true;
          v();
          a();
        },
        'sm'
      );
    clear(
      M,
      h(
        'div',
        {
          class: 'card-head',
        },
        icon(B.icon || 'mic'),
        h('h3', B.name),
        h(
          'span',
          {
            class: 'small muted',
          },
          B.hint
        ),
        h(
          'div',
          {
            class: 'actions',
          },
          hotkeyButton('Голос «' + B.name + '»', B.hotkey, (T) =>
            A(B, {
              hotkey: T,
            })
          ),
          e
            ? btn('Сбросить', {
                cls: 'sm',
                icon: 'undo-2',
                onClick: () => {
                  z = deepClone(B.chain);
                  api.post('/audio/voice/chain', {
                    chain: null,
                  });
                  a();
                },
              })
            : null,
          !B.builtin && e
            ? btn('Сохранить', {
                cls: 'sm primary',
                icon: 'save',
                onClick: () => C(B, false),
              })
            : null,
          btn('Сохранить как свой…', {
            cls: 'sm',
            icon: 'copy-plus',
            onClick: () => C(B, true),
          }),
          !B.builtin ? iconBtn('trash-2', 'Удалить пресет', () => L(B), 'ghost danger') : null,
          btn(P ? 'Свернуть' : 'Настроить', {
            cls: 'sm',
            icon: P ? 'chevron-up' : 'sliders-horizontal',
            onClick: () => {
              P = !P;
              a();
            },
          })
        )
      ),
      h(
        'div',
        {
          class: 'row wrap au-chainline',
        },
        z.length
          ? z
              .map((T, O) => {
                const p0 = J.find((p1) => p1.type === T.type);
                return h(
                  'span',
                  {
                    class: ['chip', T.on !== false && 'active'],
                    title: p0?.hint,
                    onClick: () => {
                      T.on = T.on === false;
                      v();
                      a();
                    },
                  },
                  icon(p0?.icon || 'circle', 12),
                  p0?.title || T.type
                );
              })
              .flatMap((T, O) => [
                O
                  ? h(
                      'span',
                      {
                        class: 'muted',
                      },
                      '→'
                    )
                  : null,
                T,
              ])
          : h(
              'span',
              {
                class: 'small muted',
              },
              'Без эффектов — только чистка голоса'
            ),
        b
      ),
      P
        ? h(
            'div',
            {
              class: 'au-fxlist',
            },
            z.map((T, O) => d(T, O))
          )
        : null
    );
  }
  function d(B, e) {
    const b = J.find((p0) => p0.type === B.type);
    if (!b) return null;
    B.params ||= {};
    const T = (p0) => {
        const p1 = e + p0;
        if (p1 < 0 || p1 >= z.length) return;
        [z[e], z[p1]] = [z[p1], z[e]];
        v();
        a();
      },
      O = b.params.map((p0) => {
        const p1 = B.params[p0.key] ?? p0.def,
          p2 = (p3) => {
            B.params[p0.key] = p3;
            v();
          };
        if (p0.text) {
          const p3 = input({
            value: p1 || '',
            placeholder: 'C:\\models\\voice.onnx',
            cls: 'sm grow',
            onChange: (p4) => p2(p4),
          });
          return h(
            'div',
            {
              class: 'au-param wide',
            },
            h('label', p0.title),
            h(
              'div',
              {
                class: 'row',
              },
              p3,
              btn('Файл…', {
                cls: 'sm',
                onClick: async () => {
                  const p4 = await window.omni.invoke('dialog:open', {
                    properties: ['openFile'],
                    filters: [
                      {
                        name: 'ONNX',
                        extensions: ['onnx'],
                      },
                    ],
                  });
                  p4?.[0] && ((p3.value = p4[0]), p2(p4[0]));
                },
              })
            )
          );
        }
        if (p0.options)
          return h(
            'div',
            {
              class: 'au-param',
            },
            h('label', p0.title),
            seg(
              p0.options.map((p4, p5) => [p5, p4]),
              Number(p1),
              (p4) => {
                p2(Number(p4));
              }
            )
          );
        return h(
          'div',
          {
            class: 'au-param',
          },
          h('label', p0.title),
          slider({
            value: p1,
            min: p0.min,
            max: p0.max,
            step: p0.step,
            fmt: (p4) =>
              '' +
              Number(p4).toFixed(p0.step < 1 ? (p0.step < 0.1 ? 2 : 1) : 0) +
              (p0.unit ? ' ' + p0.unit : ''),
            onInput: p2,
          })
        );
      });
    return h(
      'div',
      {
        class: ['au-fx', B.on === false && 'off'],
      },
      h(
        'div',
        {
          class: 'row',
        },
        toggle(B.on !== false, (p0) => {
          B.on = p0;
          v();
          a();
        }),
        icon(b.icon, 16),
        h('b', b.title),
        h(
          'span',
          {
            class: 'tiny muted grow ellipsis',
          },
          b.hint
        ),
        iconBtn('arrow-up', 'Выше', () => T(-1)),
        iconBtn('arrow-down', 'Ниже', () => T(1)),
        iconBtn('rotate-ccw', 'По умолчанию', () => {
          B.params = {};
          v();
          a();
        }),
        iconBtn('x', 'Убрать', () => {
          z.splice(e, 1);
          v();
          a();
        })
      ),
      h(
        'div',
        {
          class: 'au-params',
        },
        O
      )
    );
  }
  async function C(B, e) {
    let name = B.name;
    if (e) {
      name = await promptDialog('Название своего голоса', B.builtin ? B.name + ' (мой)' : B.name + ' 2');
      if (!name) return;
    }
    await guard(async () => {
      const T = await api.post('/audio/presets', {
        id: e ? '' : B.id,
        name: name,
        category: 'Свои',
        icon: B.icon,
        hint: e ? 'На основе «' + B.name + '»' : B.hint,
        chain: z,
        hotkey: e ? '' : B.hotkey,
        favorite: B.favorite,
      });
      W = await api.get('/audio/presets');
      await api.post('/audio/voice/preset', {
        id: T.id,
      });
      await settings.load();
      z = null;
      toast('Голос сохранён', name, 'success');
      t();
      a();
    });
  }
  async function L(B) {
    if (
      !(await confirmDialog('Удалить голос «' + B.name + '»?', {
        danger: true,
        ok: 'Удалить',
      }))
    )
      return;
    await guard(async () => {
      await api.del('/audio/presets/' + B.id);
      await api.post('/audio/voice/preset', {
        id: 'clean',
      });
      await settings.load();
      W = await api.get('/audio/presets');
      z = null;
      t();
      a();
    });
  }
  function w() {
    const B = voiceCfg(),
      e = audioHk(),
      b = (T) => (O) =>
        guard(() =>
          settings.patch({
            audio: {
              hotkeys: {
                [T]: O,
              },
            },
          })
        );
    clear(
      f,
      h(
        'div',
        {
          class: 'row wrap',
        },
        seg(
          [
            ['off', 'Всегда в эфире'],
            ['hold', 'Пока зажата'],
            ['toggle', 'Нажал — вкл/выкл'],
          ],
          B.ptt || 'off',
          (T) =>
            patchVoice({
              ptt: T,
            }).then(H)
        )
      ),
      h(
        'div',
        {
          class: 'au-form',
        },
        h('label', 'Рация'),
        hotkeyButton('Кнопка рации (push-to-talk)', e.ptt, b('ptt')),
        h('label', 'Войсченджер'),
        hotkeyButton('Включить / выключить войсченджер', e.voice, b('voice')),
        h('label', 'Эффекты'),
        hotkeyButton('Эффекты вкл/выкл (чистый голос)', e.bypass, b('bypass')),
        h('label', 'Следующий голос'),
        hotkeyButton('Следующий голос (из избранных)', e.nextPreset, b('nextPreset'))
      ),
      h(
        'div',
        {
          class: 'tiny muted',
        },
        'Сочетания работают в любых программах и играх. Клавиша рации «съедается» — игре она не придёт. Звуки саундпада играют и при выключенной рации.'
      )
    );
  }
  let R = '';
  function N() {
    const B = R === 'recording';
    clear(
      i,
      h(
        'div',
        {
          class: 'small muted',
        },
        'Запишите 5 секунд, затем сравните оригинал и голос с эффектом — себе в наушники (в выход не уходит).'
      ),
      h(
        'div',
        {
          class: 'row wrap',
        },
        btn(B ? 'Запись…' : 'Записать 5 с', {
          cls: 'primary',
          icon: B ? 'loader' : 'circle-dot',
          disabled: B,
          onClick: () =>
            guard(async () => {
              await api.post('/audio/voice/test', {
                seconds: 5,
              });
              R = 'recording';
              N();
              H();
            }),
        }),
        btn('A — оригинал', {
          icon: 'play',
          disabled: !l.hasTest || B,
          onClick: () =>
            guard(() =>
              api.post('/audio/voice/test/play', {
                which: 'dry',
              })
            ),
        }),
        btn('B — с эффектом', {
          icon: 'play',
          disabled: !l.hasTest || B,
          onClick: () =>
            guard(() =>
              api.post('/audio/voice/test/play', {
                which: 'wet',
              })
            ),
        }),
        iconBtn('square', 'Стоп', () => api.post('/audio/voice/test/stop')),
        l.hasTest
          ? h(
              'a',
              {
                class: 'btn sm ghost',
                href: api.url('/audio/voice/test/wav?which=wet'),
                download: 'omnidesk-voice.wav',
                title: 'Сохранить пробу с эффектом в WAV',
              },
              icon('download'),
              'WAV'
            )
          : null
      ),
      h(
        'div',
        {
          class: 'tiny muted',
        },
        'Цепочка добавляет ' +
          (l.chainLatency ?? 0) +
          ' мс; полная задержка с буферами устройств — на индикаторе сверху.'
      )
    );
  }
  const k = [
    api.on('audio.level', (B) => {
      m.set(B.input);
      x.set(B.output);
      u.textContent = B.latency + ' мс';
      Z(B.talking);
    }),
    api.on('audio.voice', (B) => {
      l = B;
      r();
      N();
    }),
    api.on('audio.talk', (B) => Z(B.talking)),
    api.on('audio.test', async (B) => {
      R = B.state;
      l = await api.get('/audio/voice');
      N();
      if (B.state === 'ready') toast('Проба записана', 'Сравните A и B', 'success', null, 2000);
    }),
    api.on('audio.preset', async () => {
      await settings.load();
      z = null;
      t();
      a();
    }),
    api.on('audio.devices', () => y()),
    api.on('vbcable.state', (B) => {
      j = B;
      if (!l?.cable?.installed) Q();
    }),
    settings.onChange(() => {
      if (!l) return;
      r();
    }),
  ];
  return {
    load: y,
    destroy: () => k.forEach((B) => B()),
  };
}
