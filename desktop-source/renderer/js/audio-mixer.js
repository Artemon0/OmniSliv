import { api, settings } from './api.js';
import {
  h,
  clear,
  icon,
  btn,
  iconBtn,
  select,
  toggle,
  guard,
  toast,
  promptDialog,
  confirmDialog,
  empty,
} from './ui.js';
const ROUTE_HINT =
  'Windows запоминает выбор для приложения. Уже открытый звук переедет сам у большинства программ; если нет — перезапустите воспроизведение (или игру).';
export function meter(o = '') {
  const l = h('i'),
    element = h(
      'div',
      {
        class: ['au-meter', o],
      },
      l
    );
  let W = 0;
  element.set = (J) => {
    J = Math.min(1, Math.max(0, J || 0));
    W = J > W ? J : W * 0.82 + J * 0.18;
    const z = W > 0.001 ? 20 * Math.log10(W) : -60,
      P = Math.max(0, Math.min(100, ((z + 60) / 60) * 100));
    l.style.width = P.toFixed(1) + '%';
    element.classList.toggle('hot', W > 0.89);
  };
  return element;
}
export function slider({
  value = 0,
  min = 0,
  max = 100,
  step = 1,
  onInput: onInput,
  fmt = (n) => Math.round(n) + '%',
  cls = '',
}) {
  const l = h('input', {
      type: 'range',
      min: min,
      max: max,
      step: step,
      value: value,
      class: 'grow',
    }),
    auValElement = h(
      'span',
      {
        class: 'au-val mono small',
      },
      fmt(Number(value))
    );
  let W = 0,
    J = null;
  const z = () => {
    W = 0;
    if (J !== null) {
      const n = J;
      J = null;
      onInput?.(n);
    }
  };
  l.addEventListener('input', () => {
    const n = Number(l.value);
    auValElement.textContent = fmt(n);
    J = n;
    if (!W) W = setTimeout(z, 60);
  });
  l.addEventListener('pointerdown', () => {
    P.dragging = true;
  });
  l.addEventListener('pointerup', () => {
    P.dragging = false;
  });
  l.addEventListener('wheel', () => l.blur(), {
    passive: true,
  });
  const P = h(
    'div',
    {
      class: ['row au-slider', cls],
    },
    l,
    auValElement
  );
  P.set = (n) => {
    if (P.dragging || document.activeElement === l) return;
    l.value = n;
    auValElement.textContent = fmt(Number(n));
  };
  P.input = l;
  return P;
}
const appIcon = (o) =>
    o.path
      ? h('img', {
          class: 'au-appicon',
          src: api.url('/fs/icon?path=' + encodeURIComponent(o.path) + '&size=32'),
          alt: '',
        })
      : h(
          'span',
          {
            class: 'au-appicon ph',
          },
          icon(o.system ? 'bell' : 'app-window', 18)
        ),
  shortName = (o) =>
    String(o || '').replace(/\s*\((?:High Definition Audio|Realtek.*?|NVIDIA.*?)\)\s*$/i, '');
export function mixerView(o, { compact = false } = {}) {
  let l = null,
    D = [],
    W = false,
    J = 0,
    z = 0;
  const P = new Map(),
    n = new Map(),
    S = new Map(),
    auListElement = h('div', {
      class: 'col au-list',
    }),
    auListElement2 = h('div', {
      class: 'col au-list',
    }),
    auListElement3 = h('div', {
      class: 'col au-list',
    }),
    x = h('div', {
      class: 'row wrap',
    }),
    X = h('div', {
      class: 'tiny muted',
    }),
    F = (Q, r, K) =>
      h(
        'div',
        {
          class: 'card-head',
        },
        icon(Q),
        h('h3', r),
        h(
          'div',
          {
            class: 'actions',
          },
          K || null
        )
      );
  if (compact)
    clear(
      o,
      h(
        'div',
        {
          class: 'col au-compact',
        },
        h(
          'div',
          {
            class: 'au-sec',
          },
          icon('speaker'),
          'Устройства вывода'
        ),
        auListElement,
        h(
          'div',
          {
            class: 'au-sec',
          },
          icon('app-window'),
          'Приложения'
        ),
        auListElement3
      )
    );
  else {
    const Q = toggle(settings.get().audio?.micMeters !== false, (r) =>
      guard(() =>
        settings.patch({
          audio: {
            micMeters: r,
          },
        })
      )
    );
    clear(
      o,
      h(
        'div',
        {
          class: 'col au-mixer',
        },
        h(
          'div',
          {
            class: 'card',
          },
          F(
            'bookmark',
            'Профили микшера',
            btn('Сохранить текущее', {
              cls: 'sm',
              icon: 'save',
              onClick: q,
            })
          ),
          x,
          h(
            'div',
            {
              class: 'tiny muted mt',
            },
            'Профиль запоминает громкость и звук устройств и приложений, а также их устройства вывода/ввода. «Игра», «Стрим», «Ночь»…'
          )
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
            F('speaker', 'Устройства вывода'),
            auListElement
          ),
          h(
            'div',
            {
              class: 'card',
            },
            F(
              'mic',
              'Микрофоны',
              h(
                'label',
                {
                  class: 'row small muted',
                  title:
                    'Чтобы показать уровень микрофона, его нужно слушать (как окно «Звук» Windows) — пока открыт микшер, Windows покажет значок микрофона.',
                },
                Q,
                'уровень'
              )
            ),
            auListElement2
          )
        ),
        h(
          'div',
          {
            class: 'card',
          },
          F(
            'app-window',
            'Приложения',
            h(
              'span',
              {
                class: 'tiny muted',
              },
              'выход и вход — у каждого свой'
            )
          ),
          auListElement3,
          X
        )
      )
    );
  }
  function U(r) {
    const K = meter(),
      element = iconBtn(
        r.muted ? 'volume-x' : r.flow === 'render' ? 'volume-2' : 'mic',
        r.muted ? 'Включить звук' : 'Выключить звук',
        () =>
          v({
            muted: !A.muted,
          })
      ),
      Y = slider({
        value: r.volume,
        onInput: (C) =>
          v({
            volume: C,
          }),
      }),
      G = h('span', {
        class: 'row',
        style: {
          gap: '4px',
        },
      }),
      auExtraElement = h('div', {
        class: 'col au-extra',
      });
    let A = r;
    const v = (C) =>
        guard(async () => {
          const L = await api.post('/audio/device', {
            id: A.id,
            ...C,
          });
          A = {
            ...A,
            ...L,
          };
          a(A);
        }),
      auRowElement = h(
        'div',
        {
          class: 'au-row',
        },
        h(
          'div',
          {
            class: 'row',
          },
          h(
            'span',
            {
              class: 'au-name grow ellipsis',
              title: r.name,
            },
            shortName(r.name)
          ),
          G
        ),
        h(
          'div',
          {
            class: 'row',
          },
          element,
          Y,
          K
        ),
        auExtraElement
      );
    function a(C) {
      A = C;
      Y.set(C.volume);
      clear(element, icon(C.muted ? 'volume-x' : C.flow === 'render' ? 'volume-2' : 'mic'));
      element.classList.toggle('danger', !!C.muted);
      clear(
        G,
        C.isDefault
          ? h(
              'span',
              {
                class: 'badge ok',
                title: 'Устройство по умолчанию',
              },
              'по умолч.'
            )
          : null,
        C.isDefaultComm && !C.isDefault
          ? h(
              'span',
              {
                class: 'badge',
                title: 'Устройство связи по умолчанию (Discord, Skype…)',
              },
              'связь'
            )
          : null,
        C.cable
          ? h(
              'span',
              {
                class: 'badge warn',
                title: 'VB-Audio Virtual Cable',
              },
              'VB-CABLE'
            )
          : null
      );
      if (compact || C.flow !== 'capture') return;
      if (auRowElement.contains(document.activeElement)) return;
      const L = (l?.devices || []).filter((e) => e.flow === 'render'),
        w = C.boost
          ? h(
              'div',
              {
                class: 'row small',
              },
              h(
                'span',
                {
                  class: 'muted au-lbl',
                  title: C.boost.name,
                },
                'Усиление'
              ),
              slider({
                value: C.boost.db,
                min: C.boost.min,
                max: C.boost.max,
                step: C.boost.step || 1,
                fmt: (e) => '' + (e > 0 ? '+' : '') + Number(e).toFixed(1) + ' дБ',
                onInput: (e) =>
                  guard(() =>
                    api.post('/audio/device/boost', {
                      id: C.id,
                      db: e,
                    })
                  ),
              })
            )
          : null,
        R = !!C.listen,
        N = select(
          [['', 'Устройство по умолчанию'], ...L.map((e) => [e.id, shortName(e.name)])],
          C.listen?.target || '',
          (e) => B(true, e),
          'sm'
        ),
        k = slider({
          value: Math.round((C.listen?.volume ?? 0.8) * 100),
          max: 150,
          onInput: (e) => R && B(true, N.value, e / 100),
        }),
        B = (e, b = N.value, T = Number(k.input.value) / 100) =>
          guard(async () => {
            const O = await api.post('/audio/device/listen', {
              id: C.id,
              on: e,
              target: b,
              volume: T,
            });
            if (e && O.latencyMs)
              toast(
                'Слышно себя',
                'Задержка около ' + O.latencyMs + ' мс. Наденьте наушники, чтобы не было эха.',
                'info',
                null,
                2500
              );
            M();
          });
      clear(
        auExtraElement,
        w,
        h(
          'div',
          {
            class: 'row small',
          },
          toggle(R, (e) => B(e)),
          h(
            'span',
            {
              class: 'au-lbl',
            },
            'Слышать себя'
          ),
          R ? N : null
        ),
        R
          ? h(
              'div',
              {
                class: 'row small',
              },
              h(
                'span',
                {
                  class: 'muted au-lbl',
                },
                'Громкость'
              ),
              k
            )
          : null
      );
    }
    a(r);
    return {
      el: auRowElement,
      update: a,
      meter: K,
    };
  }
  function f(r) {
    const K = meter();
    let Z = r;
    const element = iconBtn('volume-2', 'Выключить звук', () =>
        A({
          muted: !Z.muted,
        })
      ),
      G = slider({
        value: r.volume,
        onInput: (C) =>
          A({
            volume: C,
          }),
      }),
      auRoutesElement = h('div', {
        class: 'row wrap au-routes',
      }),
      A = (C) =>
        guard(async () => {
          await api.post('/audio/app', {
            key: Z.key,
            ...C,
          });
          Z = {
            ...Z,
            ...C,
          };
          d(Z);
        }),
      v = (C, L) =>
        guard(async () => {
          await api.post('/audio/app/route', {
            key: Z.key,
            flow: C,
            deviceId: L || null,
          });
          toast(L ? 'Устройство назначено' : 'Как в системе', ROUTE_HINT, 'success', null, 3500);
          M();
        }),
      auRowElement = h(
        'div',
        {
          class: 'au-row au-app',
        },
        h(
          'div',
          {
            class: 'row',
          },
          appIcon(r),
          h(
            'span',
            {
              class: 'au-name grow ellipsis',
              title: r.path || r.name,
            },
            r.name
          ),
          r.active
            ? null
            : h(
                'span',
                {
                  class: 'tiny muted',
                },
                'тихо'
              )
        ),
        h(
          'div',
          {
            class: 'row',
          },
          element,
          G,
          K
        ),
        auRoutesElement
      );
    function d(C) {
      Z = C;
      G.set(C.volume);
      clear(element, icon(C.muted ? 'volume-x' : 'volume-2'));
      element.classList.toggle('danger', !!C.muted);
      if (C.system || !l?.routing || auRowElement.contains(document.activeElement)) {
        clear(auRoutesElement);
        return;
      }
      const L = (l.devices || []).filter((k) => k.flow === 'render'),
        w = (l.devices || []).filter((k) => k.flow === 'capture'),
        R = select(
          [['', 'Выход: как в системе'], ...L.map((k) => [k.id, '→ ' + shortName(k.name)])],
          C.render || '',
          (k) => v('render', k),
          'sm grow'
        );
      R.title = 'Куда это приложение выводит звук';
      if (compact) {
        clear(auRoutesElement, R);
        return;
      }
      const N = select(
        [['', 'Микрофон: как в системе'], ...w.map((k) => [k.id, '🎙 ' + shortName(k.name)])],
        C.capture || '',
        (k) => v('capture', k),
        'sm grow'
      );
      N.title =
        'Какой микрофон слышит это приложение (например, CABLE Output — голос из войсченджера для игры)';
      clear(auRoutesElement, R, N);
    }
    d(r);
    return {
      el: auRowElement,
      update: d,
      meter: K,
    };
  }
  function i(K, element, Y, G, t) {
    const A = new Set();
    for (const v of Y) {
      const V = t(v);
      A.add(V);
      let a = K.get(V);
      if (!a) ((a = G(v)), K.set(V, a));
      else a.update(v);
      element.appendChild(a.el);
    }
    for (const [d, C] of K) !A.has(d) && (C.el.remove(), K.delete(d));
  }
  function s() {
    if (!l) return;
    const r = l.devices.filter((Z) => Z.flow === 'render'),
      K = l.devices.filter((Z) => Z.flow === 'capture');
    i(P, auListElement, r, U, (Z) => Z.id);
    if (!compact) i(n, auListElement2, K, U, (Z) => Z.id);
    i(S, auListElement3, l.apps, f, (Z) => Z.key);
    if (!l.apps.length && !auListElement3.querySelector('.empty'))
      auListElement3.appendChild(
        empty(
          'volume-x',
          'Ничего не играет',
          'Приложения появятся, как только начнут воспроизводить звук'
        )
      );
    else {
      if (l.apps.length) auListElement3.querySelector('.empty')?.remove();
    }
    X.textContent = l.routing
      ? ROUTE_HINT
      : 'Эта версия Windows не даёт выбирать устройство для отдельного приложения.';
  }
  async function M() {
    try {
      l = await api.get('/audio/mixer');
      s();
    } catch (error) {
      console.error(error);
    }
  }
  async function I() {
    if (compact) return;
    D = await api.get('/audio/profiles').catch(() => []);
    clear(
      x,
      D.length
        ? D.map((r) =>
            h(
              'div',
              {
                class: 'chip au-prof',
              },
              h(
                'span',
                {
                  onClick: () => u(r),
                },
                icon('play', 12),
                r.name
              ),
              h(
                'span',
                {
                  class: 'au-x',
                  title: 'Перезаписать текущими',
                  onClick: () => q(r),
                },
                icon('save', 12)
              ),
              h(
                'span',
                {
                  class: 'au-x',
                  title: 'Удалить',
                  onClick: () => y(r),
                },
                icon('x', 12)
              )
            )
          )
        : h(
            'span',
            {
              class: 'small muted',
            },
            'Профилей пока нет'
          )
    );
  }
  const u = (r) =>
    guard(async () => {
      const K = await api.post('/audio/profiles/' + r.id + '/apply');
      toast(
        'Профиль «' + r.name + '»',
        'Применено: устройств ' + K.devices + ', приложений ' + K.apps,
        'success'
      );
      M();
    });
  async function q(r) {
    const K = r?.name || (await promptDialog('Название профиля', '', 'Игра, Стрим, Ночь…'));
    if (!K) return;
    await guard(async () => {
      await api.post('/audio/profiles', {
        name: K,
        id: r?.id,
      });
      toast('Профиль сохранён', K, 'success');
      I();
    });
  }
  async function y(r) {
    if (
      !(await confirmDialog('Удалить профиль «' + r.name + '»?', {
        danger: true,
        ok: 'Удалить',
      }))
    )
      return;
    await guard(async () => {
      await api.del('/audio/profiles/' + r.id);
      I();
    });
  }
  const H = api.on('audio.meters', (K) => {
      if (!W) return;
      for (const [Z, Y] of P) Y.meter.set(K.d?.[Z] ?? 0);
      for (const [G, t] of n) t.meter.set(K.d?.[G] ?? 0);
      for (const [A, v] of S) v.meter.set(K.a?.[A] ?? 0);
    }),
    c = api.on('audio.devices', () => W && M());
  return {
    show() {
      if (W) return;
      W = true;
      M();
      I();
      const r = () =>
        api
          .post('/audio/meters', {
            on: true,
          })
          .catch(() => {});
      r();
      z = setInterval(r, 4000);
      J = setInterval(M, 2500);
    },
    hide() {
      W = false;
      clearInterval(z);
      clearInterval(J);
      api
        .post('/audio/meters', {
          on: false,
        })
        .catch(() => {});
    },
    refresh: M,
    destroy() {
      this.hide();
      H();
      c();
    },
  };
}
