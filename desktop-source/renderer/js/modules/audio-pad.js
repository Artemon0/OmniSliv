import { api, settings } from '../api.js';
import {
  h,
  clear,
  icon,
  btn,
  iconBtn,
  toggle,
  seg,
  guard,
  toast,
  promptDialog,
  confirmDialog,
  keycaps,
  input,
  debounce,
  ctxMenu,
  modal,
  empty,
  pickFiles,
  pickFolder,
} from '../ui.js';
import { recordHotkey } from '../hotkey-recorder.js';
import { slider } from '../audio-mixer.js';
import { hotkeyButton } from './audio-voice.js';
const EXTS = ['mp3', 'wav', 'ogg', 'oga', 'flac', 'm4a', 'aac', 'wma', 'opus', 'mp4', 'webm'],
  padCfg = () => settings.get().audio?.soundpad || {},
  patchPad = (o) =>
    guard(() =>
      settings.patch({
        audio: {
          soundpad: o,
        },
      })
    ),
  fmtDur = (o) =>
    o >= 60
      ? Math.floor(o / 60) + ':' + String(Math.floor(o % 60)).padStart(2, '0')
      : (o || 0).toFixed(o < 10 ? 1 : 0) + ' с';
export function padPane(element) {
  let l = {
      items: [],
      playing: [],
    },
    D = '',
    W = '';
  const auPadsElement = h('div', {
      class: 'au-pads',
    }),
    z = h('div', {
      class: 'row wrap',
    }),
    P = h('div', {
      class: 'col',
    }),
    n = h('div'),
    S = input({
      placeholder: 'Поиск звука…',
      cls: 'sm',
      onInput: debounce((Z) => {
        D = Z;
        U();
      }, 120),
    }),
    j = btn('Стоп всё', {
      cls: 'sm danger',
      icon: 'square',
      onClick: () => api.post('/audio/sounds/stop', {}),
    });
  clear(
    element,
    h(
      'div',
      {
        class: 'col au-pad',
      },
      n,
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
          icon('library'),
          h('h3', 'Звуки'),
          h(
            'div',
            {
              class: 'actions',
            },
            S,
            btn('Файлы', {
              cls: 'sm',
              icon: 'file-plus',
              onClick: u,
            }),
            btn('Папка', {
              cls: 'sm',
              icon: 'folder-plus',
              onClick: y,
            }),
            j
          )
        ),
        z,
        auPadsElement,
        h(
          'div',
          {
            class: 'tiny muted mt',
          },
          'Перетащите сюда файлы или папки (mp3, wav, ogg, flac, m4a…). Подпапки становятся категориями. Правая кнопка — обрезка, громкость, сочетание.'
        )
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
          icon('settings-2'),
          h('h3', 'Как играть')
        ),
        P
      )
    )
  );
  element.addEventListener('dragover', (event) => {
    event.preventDefault();
    element.classList.add('au-drop');
  });
  element.addEventListener('dragleave', (event) => {
    if (!element.contains(event.relatedTarget)) element.classList.remove('au-drop');
  });
  element.addEventListener('drop', (event) => {
    event.preventDefault();
    element.classList.remove('au-drop');
    const Y = [...event.dataTransfer.files].map((G) => window.omni.pathForFile(G)).filter(Boolean);
    if (Y.length) H(Y);
  });
  async function g() {
    l = await api.get('/audio/sounds');
    m();
  }
  function m() {
    x();
    X();
    U();
    c();
  }
  function x() {
    const Z = padCfg();
    clear(
      n,
      !l.cable && Z.toMic !== false
        ? h(
            'div',
            {
              class: 'banner warn-banner',
            },
            icon('cable'),
            h(
              'div',
              {
                class: 'grow',
              },
              'Звуки слышно только вам: нет VB-CABLE, поэтому в Discord/игру они не попадут. Установка — во вкладке «Войсченджер» (там же можно выбрать выход вручную).'
            )
          )
        : null
    );
  }
  function X() {
    const Z = [...new Set(l.items.map((Y) => Y.category).filter(Boolean))].sort();
    clear(
      z,
      [['', 'Все · ' + l.items.length], ['★', '★ Избранные'], ...Z.map((Y) => [Y, Y])].map(([Y, G]) =>
        h(
          'span',
          {
            class: ['chip', W === Y && 'active'],
            onClick: () => {
              W = Y;
              X();
              U();
            },
          },
          G
        )
      )
    );
  }
  const F = () => new Set((l.playing || []).map((Z) => (typeof Z === 'string' ? Z : Z.id)));
  function U() {
    const Z = D.trim().toLowerCase(),
      Y = l.items.filter(
        (t) =>
          (!W || (W === '★' ? t.favorite : t.category === W)) &&
          (!Z || (t.name + ' ' + t.category).toLowerCase().includes(Z))
      ),
      G = F();
    if (!l.items.length) {
      clear(
        auPadsElement,
        empty(
          'audio-lines',
          'Библиотека пуста',
          'Добавьте звуки кнопками «Файлы» / «Папка» или перетащите их сюда',
          btn('Добавить файлы', {
            cls: 'primary',
            icon: 'file-plus',
            onClick: u,
          })
        )
      );
      return;
    }
    clear(
      auPadsElement,
      Y.map((t) =>
        h(
          'div',
          {
            class: ['au-padtile', G.has(t.id) && 'playing'],
            dataset: {
              id: t.id,
            },
            style: t.color
              ? {
                  '--c': t.color,
                }
              : null,
            title: t.name + '\n' + t.path,
            onClick: () => i(t),
            onContextmenu: (A) => M(A, t),
          },
          h(
            'div',
            {
              class: 'row',
            },
            h(
              'span',
              {
                class: 'au-pname grow ellipsis',
              },
              t.name
            ),
            h(
              'span',
              {
                class: ['au-star', t.favorite && 'on'],
                title: 'Избранное',
                onClick: (event) => {
                  event.stopPropagation();
                  s(t, {
                    favorite: !t.favorite,
                  });
                },
              },
              icon('star', 13)
            )
          ),
          h(
            'div',
            {
              class: 'row tiny muted',
            },
            h(
              'span',
              {
                class: 'grow ellipsis',
              },
              t.category || ' '
            ),
            h('span', fmtDur(f(t)))
          ),
          h(
            'div',
            {
              class: 'row tiny',
            },
            t.hotkey
              ? keycaps(t.hotkey)
              : h(
                  'span',
                  {
                    class: 'muted',
                  },
                  ' '
                ),
            h('span', {
              class: 'grow',
            }),
            t.volume !== 1
              ? h(
                  'span',
                  {
                    class: 'muted',
                  },
                  Math.round(t.volume * 100) + '%'
                )
              : null,
            iconBtn('headphones', 'Послушать только себе', (event) => {
              event.stopPropagation();
              i(t, true);
            })
          ),
          h('i', {
            class: 'au-padbar',
          })
        )
      )
    );
    if (!Y.length)
      auPadsElement.appendChild(
        h(
          'div',
          {
            class: 'small muted',
          },
          'Ничего не найдено'
        )
      );
  }
  const f = (Z) => Math.max(0, (Z.trimEnd > 0 ? Z.trimEnd : Z.duration) - (Z.trimStart || 0)),
    i = (Z, Y = false) =>
      guard(() =>
        api.post('/audio/sounds/' + Z.id + '/play', {
          meOnly: Y,
        })
      ),
    s = (Z, Y) =>
      guard(async () => {
        await api.patch('/audio/sounds/' + Z.id, Y);
        await g();
      });
  function M(Z, Y) {
    ctxMenu(Z, [
      {
        label: 'Играть',
        icon: 'play',
        onClick: () => i(Y),
      },
      {
        label: 'Послушать только себе',
        icon: 'headphones',
        onClick: () => i(Y, true),
      },
      '-',
      {
        label: 'Обрезка и громкость…',
        icon: 'scissors',
        onClick: () => I(Y),
      },
      {
        label: Y.hotkey ? 'Сменить сочетание…' : 'Назначить сочетание…',
        icon: 'keyboard',
        key: Y.hotkey || '',
        onClick: async () => {
          const G = await recordHotkey({
            title: 'Звук «' + Y.name + '»',
            current: Y.hotkey,
          });
          if (G !== null)
            s(Y, {
              hotkey: G,
            });
        },
      },
      {
        label: 'Переименовать…',
        icon: 'pencil',
        onClick: async () => {
          const G = await promptDialog('Название', Y.name);
          if (G)
            s(Y, {
              name: G,
            });
        },
      },
      {
        label: 'Категория…',
        icon: 'folder',
        onClick: async () => {
          const G = await promptDialog('Категория', Y.category, 'Мемы, Музыка, Игры…');
          if (G !== null)
            s(Y, {
              category: G,
            });
        },
      },
      {
        label: Y.favorite ? 'Убрать из избранного' : 'В избранное',
        icon: 'star',
        onClick: () =>
          s(Y, {
            favorite: !Y.favorite,
          }),
      },
      {
        label: 'Показать файл',
        icon: 'folder-open',
        onClick: () => window.omni.invoke('shell:show', Y.path),
      },
      '-',
      {
        label: 'Убрать из библиотеки',
        icon: 'trash-2',
        danger: true,
        onClick: async () => {
          if (
            await confirmDialog('Убрать «' + Y.name + '» из саундпада? Файл на диске останется.', {
              ok: 'Убрать',
              danger: true,
            })
          )
            guard(async () => {
              await api.del('/audio/sounds/' + Y.id);
              g();
            });
        },
      },
    ]);
  }
  async function I(Z) {
    const Y = await api.get('/audio/sounds/' + Z.id + '/peaks?n=600').catch((error) => {
      toast('Ошибка', error.message, 'error');
      return null;
    });
    if (!Y) return;
    const duration = Y.duration;
    let t = Z.trimStart || 0,
      A = Z.trimEnd > 0 ? Z.trimEnd : duration,
      v = Z.volume ?? 1;
    const auWaveElement = h('canvas', {
        class: 'au-wave',
        width: 1200,
        height: 200,
      }),
      d = h('div', {
        class: 'row small mono',
      }),
      C = () => {
        const k = auWaveElement.getContext('2d'),
          width = auWaveElement.width,
          height = auWaveElement.height,
          length = Y.peaks.length;
        k.clearRect(0, 0, width, height);
        const O =
          getComputedStyle(document.documentElement).getPropertyValue('--accent').trim() || '#7c5cff';
        for (let p0 = 0; p0 < length; p0++) {
          const p1 = (p0 / length) * duration,
            p2 = Y.peaks[p0] * v;
          k.fillStyle = p1 >= t && p1 <= A ? O : 'rgba(128,128,128,.35)';
          const p3 = Math.max(1, Math.min(1, p2) * height * 0.9);
          k.fillRect((p0 / length) * width, (height - p3) / 2, width / length + 0.5, p3);
        }
        k.fillStyle = '#fff';
        k.fillRect((t / duration) * width - 1, 0, 2, height);
        k.fillRect((A / duration) * width - 1, 0, 2, height);
        clear(
          d,
          h('span', 'Начало ' + t.toFixed(2) + ' с'),
          h('span', {
            class: 'grow',
          }),
          h('span', 'Длина ' + (A - t).toFixed(2) + ' с'),
          h('span', {
            class: 'grow',
          }),
          h('span', 'Конец ' + A.toFixed(2) + ' с')
        );
      };
    let L = null;
    const w = (k) => {
      const B = auWaveElement.getBoundingClientRect();
      return Math.min(duration, Math.max(0, ((k.clientX - B.left) / B.width) * duration));
    };
    auWaveElement.addEventListener('pointerdown', (event) => {
      const B = w(event);
      L = Math.abs(B - t) < Math.abs(B - A) ? 'a' : 'b';
      auWaveElement.setPointerCapture(event.pointerId);
      R(event);
    });
    const R = (k) => {
      if (!L) return;
      const B = w(k);
      if (L === 'a') t = Math.min(B, A - 0.05);
      else A = Math.max(B, t + 0.05);
      C();
    };
    auWaveElement.addEventListener('pointermove', R);
    auWaveElement.addEventListener('pointerup', () => {
      L = null;
    });
    const N = async () => {
      await api.patch('/audio/sounds/' + Z.id, {
        trimStart: +t.toFixed(3),
        trimEnd: A >= duration - 0.01 ? 0 : +A.toFixed(3),
        volume: +v.toFixed(2),
      });
      await g();
    };
    modal({
      title: 'Обрезка: ' + Z.name,
      icon: 'scissors',
      wide: true,
      body: h(
        'div',
        {
          class: 'col',
        },
        auWaveElement,
        d,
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
            'Громкость'
          ),
          slider({
            value: Math.round(v * 100),
            max: 200,
            onInput: (k) => {
              v = k / 100;
              C();
            },
          })
        ),
        h(
          'div',
          {
            class: 'row',
          },
          btn('Прослушать себе', {
            icon: 'headphones',
            onClick: async () => {
              await N();
              i(
                {
                  ...Z,
                },
                true
              );
            },
          }),
          btn('Сбросить обрезку', {
            icon: 'rotate-ccw',
            onClick: () => {
              t = 0;
              A = duration;
              C();
            },
          })
        ),
        h(
          'div',
          {
            class: 'tiny muted',
          },
          'Тяните белые метки: начало и конец. Края звука сглаживаются, щелчков не будет.'
        )
      ),
      actions: [
        {
          label: 'Отмена',
        },
        {
          label: 'Сохранить',
          primary: true,
          onClick: N,
        },
      ],
    });
    C();
  }
  async function u() {
    const Z = await pickFiles({
      multi: true,
      title: 'Звуки для саундпада',
      filters: [
        {
          name: 'Звук',
          extensions: EXTS,
        },
      ],
    });
    if (Z?.length) H(Z);
  }
  async function y() {
    const Z = await pickFolder('Папка со звуками');
    if (Z) H([Z]);
  }
  const H = (Z) =>
    guard(async () => {
      const Y = await api.post('/audio/sounds/import', {
        paths: Z,
        category: null,
      });
      toast(
        Y.length ? 'Добавлено звуков: ' + Y.length : 'Новых звуков нет',
        Y.length ? '' : 'Эти файлы уже в библиотеке или формат не поддерживается',
        Y.length ? 'success' : 'info'
      );
      g();
    });
  function c() {
    const Z = padCfg();
    clear(
      P,
      h(
        'div',
        {
          class: 'row wrap',
        },
        h(
          'span',
          {
            class: 'small muted au-lbl',
          },
          'Нажатие'
        ),
        seg(
          [
            ['overlap', 'Накладывать'],
            ['single', 'Один звук'],
            ['restart', 'Перезапуск'],
            ['toggle', 'Вкл/выкл'],
            ['queue', 'Очередь'],
          ],
          Z.mode || 'overlap',
          (Y) =>
            patchPad({
              mode: Y,
            })
        )
      ),
      h(
        'div',
        {
          class: 'au-form',
        },
        h('label', 'В микрофон'),
        h(
          'div',
          {
            class: 'row',
          },
          toggle(Z.toMic !== false, (Y) =>
            patchPad({
              toMic: Y,
            }).then(x)
          ),
          slider({
            value: Math.round((Z.micVolume ?? 0.8) * 100),
            max: 150,
            onInput: (Y) =>
              patchPad({
                micVolume: Y / 100,
              }),
          })
        ),
        h('label', 'Себе в наушники'),
        h(
          'div',
          {
            class: 'row',
          },
          toggle(Z.toMe !== false, (Y) =>
            patchPad({
              toMe: Y,
            })
          ),
          slider({
            value: Math.round((Z.meVolume ?? 0.6) * 100),
            max: 150,
            onInput: (Y) =>
              patchPad({
                meVolume: Y / 100,
              }),
          })
        ),
        h('label', 'Стоп всё'),
        hotkeyButton('Остановить все звуки', settings.get().audio?.hotkeys?.stopSounds, (Y) =>
          guard(() =>
            settings.patch({
              audio: {
                hotkeys: {
                  stopSounds: Y,
                },
              },
            })
          )
        )
      ),
      h(
        'div',
        {
          class: 'tiny muted',
        },
        '«Один звук» — новый останавливает остальные; «Перезапуск» — повторное нажатие начинает звук заново; «Вкл/выкл» — повторное нажатие останавливает; «Очередь» — по одному. Себе — на устройство «Слышать себя» из войсченджера.'
      )
    );
  }
  let Q = 0;
  const r = async () => {
      if (!(l.playing || []).length) return;
      const Z = await api.get('/audio/sounds').catch(() => null);
      if (!Z) return;
      l.playing = Z.playing;
      for (const element2 of auPadsElement.querySelectorAll('.au-padtile'))
        element2.classList.remove('playing');
      for (const G of Z.playing) {
        const element2 = auPadsElement.querySelector('[data-id="' + G.id + '"]');
        if (!element2) continue;
        element2.classList.add('playing');
        element2.querySelector('.au-padbar').style.width =
          Math.min(100, (G.pos / Math.max(1, G.duration)) * 100) + '%';
      }
    },
    K = [
      api.on('audio.pad', (Z) => {
        l.playing = (Z.playing || []).map((G) => ({
          id: G,
          pos: 0,
          duration: 1,
        }));
        const Y = new Set(Z.playing || []);
        for (const element2 of auPadsElement.querySelectorAll('.au-padtile')) {
          if (!element2.classList.contains('playing')) continue;
          element2.classList.remove('playing');
          element2.querySelector('.au-padbar').style.width = '0';
        }
        if (Y.size) r();
      }),
      settings.onChange(() => x()),
    ];
  Q = setInterval(r, 200);
  return {
    load: g,
    destroy: () => {
      clearInterval(Q);
      K.forEach((Z) => Z());
    },
  };
}
