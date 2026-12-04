import { api, settings } from '../api.js';
import {
  h,
  clear,
  icon,
  btn,
  pageHead,
  guard,
  toast,
  bytes,
  duration,
  toggle,
  pickFolder,
} from '../ui.js';
let intervalTimer;
export default {
  async mount(root) {
    let l = await api.get('/recorder/status').catch(() => ({
        status: 'idle',
      })),
      D = await api.get('/recorder/targets').catch(() => ({
        outputs: [],
        windows: [],
        playback: [],
        recording: [],
      })),
      W = await api.get('/recorder/list').catch(() => []),
      J = await api.get('/recorder/folder').catch(() => ({
        dir: '',
        isDefault: true,
      }));
    const z = settings.get().recorder?.opts || {},
      P = h(
        'select',
        {
          class: 'select',
        },
        h(
          'option',
          {
            value: 'display',
          },
          'Монитор (весь экран)'
        ),
        h(
          'option',
          {
            value: 'window',
          },
          'Окно программы'
        )
      ),
      n = h('select', {
        class: 'select',
      }),
      S = h('select', {
        class: 'select',
      }),
      j = h('select', {
        class: 'select',
      }),
      g = h(
        'select',
        {
          class: 'select',
        },
        h(
          'option',
          {
            value: '30',
          },
          '30 FPS'
        ),
        h(
          'option',
          {
            value: '60',
          },
          '60 FPS (плавно)'
        )
      ),
      m = h(
        'select',
        {
          class: 'select',
        },
        h(
          'option',
          {
            value: 'high',
          },
          'Высокое качество (CRF 18)'
        ),
        h(
          'option',
          {
            value: 'medium',
          },
          'Баланс (CRF 23)'
        ),
        h(
          'option',
          {
            value: 'low',
          },
          'Малый размер (CRF 28)'
        )
      );
    let x = z.systemAudio ?? true,
      X = z.microphone ?? false;
    if (z.fps) g.value = String(z.fps);
    if (z.quality) m.value = z.quality;
    const recControlElement = h('div', {
        class: 'card rec-control text-center py',
        style: {
          minHeight: '160px',
          display: 'flex',
          flexDirection: 'column',
          alignItems: 'center',
          justifyContent: 'center',
        },
      }),
      U = h('div', {
        class: 'col mt',
        style: {
          gap: '8px',
        },
      });
    function f() {
      const r = D.outputs || [];
      clear(
        n,
        r.length
          ? r.map((G, t) =>
              h(
                'option',
                {
                  value: String(t),
                },
                'Монитор ' + (t + 1) + ' (' + G.w + '×' + G.h + ')'
              )
            )
          : [
              h(
                'option',
                {
                  value: '0',
                },
                'Основной монитор'
              ),
            ]
      );
      const K = D.windows || [];
      clear(
        S,
        K.length
          ? K.map((G) =>
              h(
                'option',
                {
                  value: String(G.hwnd),
                },
                G.title + ' (' + G.exe + ')'
              )
            )
          : [
              h(
                'option',
                {
                  value: '0',
                },
                'Нет открытых окон'
              ),
            ]
      );
      const Z = D.recording || [];
      clear(
        j,
        Z.length
          ? Z.map((G) =>
              h(
                'option',
                {
                  value: G.id,
                },
                G.isDefault ? G.name + ' (по умолчанию)' : G.name
              )
            )
          : [
              h(
                'option',
                {
                  value: '',
                },
                'Микрофоны не найдены'
              ),
            ]
      );
      const Y = Z.find((G) => G.id === z.micDeviceId) || Z.find((G) => G.isDefault);
      if (Y) j.value = Y.id;
      if (z.display != null && z.display < r.length) n.value = String(z.display);
    }
    function i() {
      n.style.display = P.value === 'display' ? 'block' : 'none';
      S.style.display = P.value === 'window' ? 'block' : 'none';
      j.style.display = X ? 'block' : 'none';
    }
    const s = h('div', {
        class: 'mono small ellipsis grow',
        style: {
          minWidth: 0,
        },
      }),
      M = btn('По умолчанию', {
        cls: 'sm ghost',
        title: 'Вернуть стандартную папку',
        onClick: () => u(null),
      });
    function I() {
      s.textContent = J.dir || '';
      s.title = J.dir || '';
      M.style.display = J.isDefault ? 'none' : '';
    }
    const u = (r) =>
      guard(async () => {
        J = await api.post('/recorder/folder', {
          dir: r,
        });
        I();
        y();
        toast(r ? 'Записи будут сохраняться в выбранную папку' : 'Вернул стандартную папку записей');
      });
    async function q() {
      l = await api.get('/recorder/status').catch(() => ({
        status: 'idle',
      }));
      H();
    }
    async function y() {
      W = await api.get('/recorder/list').catch(() => []);
      c();
    }
    function H() {
      const r = l.status === 'recording';
      r
        ? clear(
            recControlElement,
            h(
              'div',
              {
                class: 'rec-badge mb-sm',
                style: {
                  color: 'var(--danger)',
                  fontWeight: 600,
                  display: 'flex',
                  alignItems: 'center',
                  gap: '8px',
                },
              },
              icon('disc', 20, 'spin'),
              h('span', 'ИДЁТ ЗАПИСЬ')
            ),
            h(
              'div',
              {
                class: 'mono',
                style: {
                  fontSize: '36px',
                  fontWeight: 700,
                },
              },
              duration((l.elapsed || 0) * 1000)
            ),
            h(
              'div',
              {
                class: 'dim small mb',
                style: {
                  marginTop: '4px',
                },
              },
              bytes(l.size || 0) + ' · ' + (l.fileName || '')
            ),
            h(
              'div',
              {
                class: 'row',
                style: {
                  gap: '12px',
                  marginTop: '12px',
                },
              },
              btn('Остановить запись', {
                icon: 'square',
                cls: 'danger',
                style: {
                  padding: '8px 24px',
                  fontSize: '15px',
                },
                onClick: () =>
                  guard(async () => {
                    const K = await api.post('/recorder/stop');
                    toast('Запись сохранена: ' + K.fileName);
                    q();
                    y();
                  }),
              })
            )
          )
        : clear(
            recControlElement,
            h(
              'div',
              {
                class: 'dim mb-sm',
              },
              'Настройте источник и параметры ниже, затем нажмите запись'
            ),
            btn('Начать запись экрана', {
              icon: 'circle-dot',
              cls: 'primary',
              style: {
                padding: '12px 32px',
                fontSize: '16px',
                borderRadius: '30px',
                background: 'var(--danger)',
                borderColor: 'var(--danger)',
              },
              onClick: () =>
                guard(async () => {
                  const K = {
                    target: P.value,
                    display: parseInt(n.value || '0', 10),
                    hwnd: parseInt(S.value || '0', 10),
                    fps: parseInt(g.value || '30', 10),
                    quality: m.value,
                    systemAudio: x,
                    microphone: X,
                    micDeviceId: j.value || null,
                  };
                  await api.post('/recorder/start', K);
                  settings
                    .patch({
                      recorder: {
                        opts: {
                          ...K,
                          target: 'display',
                          hwnd: 0,
                        },
                      },
                    })
                    .catch(() => {});
                  toast('Запись экрана началась');
                  q();
                }),
            })
          );
    }
    function c() {
      if (!W.length) {
        clear(
          U,
          h(
            'div',
            {
              class: 'dim text-center py',
            },
            'Записей пока нет. Готовые видео сохраняются в папку, указанную выше.'
          )
        );
        return;
      }
      const r = W.map((K) =>
        h(
          'div',
          {
            class: 'card row',
            style: {
              gap: '12px',
              alignItems: 'center',
            },
          },
          icon('video', 24, 'text-accent'),
          h(
            'div',
            {
              class: 'col grow',
              style: {
                minWidth: 0,
              },
            },
            h(
              'b',
              {
                class: 'ellipsis',
              },
              K.name
            ),
            h(
              'div',
              {
                class: 'dim small',
              },
              bytes(K.size) + ' · ' + new Date(K.createdAt).toLocaleString('ru-RU')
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
            btn('Открыть', {
              icon: 'folder-open',
              onClick: () => window.omni.invoke('shell:show', K.path),
            }),
            btn('', {
              icon: 'trash-2',
              cls: 'icon danger',
              onClick: async () => {
                await api.delete('/recorder/file/' + K.name);
                y();
              },
            })
          )
        )
      );
      clear(U, r);
    }
    f();
    H();
    c();
    api.on('recorder.state', (r) => {
      l = r;
      H();
    });
    clearInterval(intervalTimer);
    intervalTimer = setInterval(() => {
      l.status === 'recording' && ((l.elapsed = (l.elapsed || 0) + 1), H());
    }, 1000);
    const Q = h(
      'div',
      {
        class: 'card grid c2 mt',
        style: {
          gap: '14px',
        },
      },
      h(
        'div',
        {
          class: 'col',
        },
        h(
          'label',
          {
            class: 'dim small',
          },
          'Источник записи:'
        ),
        P,
        h(
          'div',
          {
            class: 'mt-xs',
          },
          n
        ),
        h(
          'div',
          {
            class: 'mt-xs',
          },
          S
        )
      ),
      h(
        'div',
        {
          class: 'col',
        },
        h(
          'label',
          {
            class: 'dim small',
          },
          'Частота кадров и качество:'
        ),
        h(
          'div',
          {
            class: 'row',
            style: {
              gap: '8px',
            },
          },
          g,
          m
        ),
        h(
          'div',
          {
            class: 'col mt-sm',
            style: {
              gap: '8px',
            },
          },
          h(
            'label',
            {
              class: 'row',
              style: {
                gap: '8px',
              },
            },
            toggle(x, (r) => (x = r)),
            'Записывать системный звук (WASAPI loopback)'
          ),
          h(
            'label',
            {
              class: 'row',
              style: {
                gap: '8px',
              },
            },
            toggle(X, (r) => {
              X = r;
              i();
            }),
            'Записывать микрофон'
          ),
          j
        )
      ),
      h(
        'div',
        {
          class: 'col',
          style: {
            gridColumn: '1 / -1',
            gap: '6px',
          },
        },
        h(
          'label',
          {
            class: 'dim small',
          },
          'Папка для записей:'
        ),
        h(
          'div',
          {
            class: 'row',
            style: {
              gap: '8px',
              alignItems: 'center',
            },
          },
          icon('folder', 16, 'dim'),
          s,
          btn('Изменить…', {
            icon: 'folder-input',
            cls: 'sm',
            onClick: async () => {
              const r = await pickFolder('Куда сохранять записи экрана');
              if (r) u(r);
            },
          }),
          btn('Открыть', {
            icon: 'folder-open',
            cls: 'sm ghost',
            onClick: () => window.omni.invoke('shell:open', J.dir),
          }),
          M
        )
      )
    );
    P.addEventListener('change', async () => {
      i();
      P.value === 'window' && ((D = await api.get('/recorder/targets').catch(() => D)), f());
    });
    i();
    I();
    clear(
      root,
      pageHead(
        'video',
        'Запись экрана',
        'Запись рабочего стола или окна программы с системным звуком и микрофоном (FFmpeg)',
        [
          btn('Открыть папку записей', {
            icon: 'folder',
            onClick: () => window.omni.invoke('shell:open', J.dir),
          }),
        ]
      ),
      recControlElement,
      Q,
      h(
        'h3',
        {
          class: 'mt',
          style: {
            fontSize: '16px',
          },
        },
        'Сохранённые записи'
      ),
      U
    );
  },
  unmount() {
    intervalTimer && (clearInterval(intervalTimer), (intervalTimer = null));
  },
};
