import { api, settings } from '../api.js';
import { h, clear, icon, btn, pageHead, guard, toast, toggle } from '../ui.js';
import { SYNTH_PACKS, createEngine, K } from '../keysound-engine.js';
export default {
  livePoll: null,
  async mount(root) {
    let l = await api.get('/keys/live').catch(() => ({
        kpm: 0,
        peak: 0,
        today: 0,
        clicks: 0,
        meters: 0,
      })),
      D = await api.get('/keys/stats').catch(() => ({
        days: [],
        topKeys: [],
        topApps: [],
      })),
      W = await api.get('/keys/packs').catch(() => []),
      J = settings.get(),
      z = J.keysound || {
        enabled: false,
        volume: 80,
        pack: 'synth:blue',
      };
    const P = h(
        'div',
        {
          class: 'mono',
          style: {
            fontSize: '42px',
            fontWeight: 800,
            color: 'var(--accent)',
          },
        },
        '0'
      ),
      n = h(
        'div',
        {
          class: 'mono',
          style: {
            fontSize: '24px',
            fontWeight: 700,
          },
        },
        '0'
      ),
      S = h(
        'div',
        {
          class: 'mono',
          style: {
            fontSize: '24px',
            fontWeight: 700,
          },
        },
        '0'
      ),
      j = h(
        'div',
        {
          class: 'mono',
          style: {
            fontSize: '24px',
            fontWeight: 700,
          },
        },
        '0'
      ),
      g = h('div', {
        class: 'row wrap',
        style: {
          gap: '8px',
        },
      }),
      m = h('div', {
        class: 'col',
        style: {
          gap: '6px',
        },
      });
    function x(c) {
      if (!c) return;
      P.textContent = String(c.kpm ?? 0);
      n.textContent = ((c.today ?? c.dayKeys) || 0).toLocaleString();
      S.textContent = ((c.clicks ?? c.dayClicks) || 0).toLocaleString();
      j.textContent = String(c.peak ?? 0);
    }
    function X() {
      const c = D.topKeys || [
        {
          name: 'Space',
          count: 1240,
        },
        {
          name: 'E',
          count: 890,
        },
        {
          name: 'T',
          count: 760,
        },
        {
          name: 'A',
          count: 720,
        },
        {
          name: 'O',
          count: 680,
        },
        {
          name: 'Enter',
          count: 540,
        },
        {
          name: 'Backspace',
          count: 510,
        },
        {
          name: 'Shift',
          count: 480,
        },
        {
          name: 'W',
          count: 420,
        },
        {
          name: 'S',
          count: 390,
        },
      ];
      clear(
        g,
        c.map((r) =>
          h(
            'div',
            {
              class: 'card-sub p-sm',
              style: {
                minWidth: '75px',
                textAlign: 'center',
                background: 'var(--card-sub)',
                borderRadius: '8px',
              },
            },
            h(
              'b',
              {
                style: {
                  fontSize: '16px',
                },
              },
              r.name || String(r.code || '')
            ),
            h(
              'div',
              {
                class: 'dim tiny',
              },
              (r.count || 0).toLocaleString()
            )
          )
        )
      );
      const Q = D.topApps || [];
      Q.length &&
        clear(
          m,
          Q.slice(0, 5).map((r) =>
            h(
              'div',
              {
                class: 'row',
                style: {
                  justifyContent: 'space-between',
                  padding: '4px 0',
                },
              },
              h('span', r.app || r.name),
              h(
                'b',
                {
                  class: 'mono',
                },
                (r.count || 0).toLocaleString()
              )
            )
          )
        );
    }
    const element = h('select', {
        class: 'select',
      }),
      U = [
        ...SYNTH_PACKS.map((c) => ({
          id: c.id,
          label: c.name + ' (' + c.desc + ')',
        })),
        ...(Array.isArray(W)
          ? W.map((c) => ({
              id: c.id,
              label: 'Mechvibes: ' + (c.name || c.id),
            }))
          : []),
      ];
    for (const c of U) {
      const Q = h(
        'option',
        {
          value: c.id,
        },
        c.label
      );
      if (c.id === (z.pack || 'synth:blue')) Q.selected = true;
      element.appendChild(Q);
    }
    const f = h('input', {
      type: 'range',
      min: '0',
      max: '100',
      value: String(z.volume ?? 70),
      style: {
        width: '140px',
      },
    });
    let i = null,
      s = null;
    const M = this,
      I = () => (i ||= M._preview = createEngine()),
      u = () =>
        I().setConfig({
          pack: z.pack || 'synth:blue',
          volume: (z.volume ?? 70) / 100,
          pitch: z.pitch ?? 0.06,
        }),
      q = async () => {
        u();
        await I().ready?.();
        const r = [65, K.SPACE, 84, K.ENTER, 69];
        for (let Z = 0; Z < r.length; Z++) setTimeout(() => I().key(r[Z]), Z * 110);
      },
      y = () => {
        clearTimeout(s);
        s = setTimeout(
          () =>
            settings.patch({
              keysound: z,
            }),
          300
        );
      };
    element.addEventListener('change', () => {
      z.pack = element.value;
      J.keysound = z;
      y();
      q();
    });
    f.addEventListener('input', () => {
      z.volume = parseInt(f.value, 10);
      J.keysound = z;
      if (i)
        I().setConfig({
          volume: z.volume / 100,
        });
      y();
    });
    f.addEventListener('change', () => {
      if (z.volume > 0) q();
    });
    const H = toggle(!!z.enabled, async (r) => {
      z.enabled = r;
      J.keysound = z;
      await settings.patch({
        keysound: z,
      });
      toast(r ? 'Озвучка клавиатуры включена' : 'Озвучка клавиатуры выключена');
    });
    if (this.livePoll) clearInterval(this.livePoll);
    this.livePoll = setInterval(async () => {
      l = await api.get('/keys/live').catch(() => l);
      x(l);
    }, 1000);
    x(l);
    X();
    clear(
      root,
      pageHead(
        'keyboard',
        'Клавиатура и статистика клавиш',
        'Счётчик всех нажатий клавиш и мыши, скорость печати KPM и озвучка нажатий (keysound Mechvibes)',
        [
          btn('Сбросить статистику', {
            icon: 'rotate-ccw',
            onClick: async () => {
              await api.post('/keys/reset', {
                range: 'all',
              });
              l = await api.get('/keys/live');
              x(l);
              toast('Статистика сброшена');
            },
          }),
        ]
      ),
      l.hint
        ? h(
            'div',
            {
              class: 'card',
              style: {
                borderColor: 'var(--warning, #d9a400)',
                marginBottom: '12px',
              },
            },
            l.hint
          )
        : null,
      h(
        'div',
        {
          class: 'grid c4',
          style: {
            gap: '12px',
          },
        },
        h(
          'div',
          {
            class: 'card text-center',
          },
          h(
            'div',
            {
              class: 'dim small',
            },
            'Скорость печати (KPM)'
          ),
          P
        ),
        h(
          'div',
          {
            class: 'card text-center',
          },
          h(
            'div',
            {
              class: 'dim small',
            },
            'Нажатий клавиш сегодня'
          ),
          n
        ),
        h(
          'div',
          {
            class: 'card text-center',
          },
          h(
            'div',
            {
              class: 'dim small',
            },
            'Кликов мыши сегодня'
          ),
          S
        ),
        h(
          'div',
          {
            class: 'card text-center',
          },
          h(
            'div',
            {
              class: 'dim small',
            },
            'Рекорд KPM'
          ),
          j
        )
      ),
      h(
        'div',
        {
          class: 'card mt',
        },
        h(
          'div',
          {
            class: 'row',
            style: {
              justifyContent: 'space-between',
              alignItems: 'center',
              marginBottom: '12px',
            },
          },
          h('b', 'Озвучка клавиатуры при наборе (Keysound Mechvibes)'),
          h(
            'label',
            {
              class: 'row',
              style: {
                gap: '8px',
                cursor: 'pointer',
              },
            },
            H,
            'Включить звук'
          )
        ),
        h(
          'div',
          {
            class: 'row wrap',
            style: {
              gap: '16px',
              alignItems: 'center',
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
              'Пакет звуков (переключатели):'
            ),
            element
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
              'Громкость:'
            ),
            f
          ),
          btn('Тест звука', {
            icon: 'volume-2',
            onClick: () => q(),
          })
        ),
        h(
          'div',
          {
            class: 'row wrap mt-s',
            style: {
              gap: '18px',
            },
          },
          h(
            'label',
            {
              class: 'row small',
              style: {
                gap: '8px',
                cursor: 'pointer',
              },
            },
            toggle(z.muteFullscreen !== false, (r) => {
              z.muteFullscreen = r;
              J.keysound = z;
              settings.patch({
                keysound: z,
              });
            }),
            'Тихо в полноэкранных окнах (игры, видео)'
          ),
          h(
            'label',
            {
              class: 'row small',
              style: {
                gap: '8px',
                cursor: 'pointer',
              },
            },
            toggle(z.release !== false, (r) => {
              z.release = r;
              J.keysound = z;
              settings.patch({
                keysound: z,
              });
            }),
            'Звук отпускания клавиш'
          )
        ),
        h(
          'div',
          {
            class: 'tiny muted mt-xs',
          },
          z.enabled
            ? 'Звук играет при наборе в любом приложении (кроме полноэкранных, если включено «Тихо»). Нажмите «Тест звука», чтобы прослушать пакет.'
            : 'Включите «Звук», чтобы OmniSliv озвучивал набор во всех приложениях. Прослушать пакет можно и сейчас — «Тест звука».'
        )
      ),
      h(
        'div',
        {
          class: 'card mt',
        },
        h(
          'h3',
          {
            style: {
              fontSize: '16px',
              marginBottom: '10px',
            },
          },
          'Самые частые клавиши (тепловая карта)'
        ),
        g
      )
    );
  },
  unmount() {
    this.livePoll && (clearInterval(this.livePoll), (this.livePoll = null));
    try {
      this._preview?.close?.();
    } catch {}
    this._preview = null;
  },
};
