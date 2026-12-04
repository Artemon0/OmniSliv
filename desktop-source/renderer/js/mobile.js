const native = window.OmniNative || null;
let navigateRef = null;
window.omniMobile = true;
window.omni = {
  invoke: async (o, ...l) => {
    switch (o) {
      case 'backend:info':
        return {
          url: location.origin,
          token: '',
        };
      case 'app:info':
        return {
          version: native?.pcVersion?.() || '',
          packaged: true,
          userData: '',
          mobile: true,
          appVersion: native?.appVersion?.() || '',
        };
      case 'clipboard:write':
        if (native?.copy) native.copy(String(l[0]?.text ?? l[0] ?? ''));
        else await navigator.clipboard?.writeText(String(l[0] ?? ''));
        return true;
      case 'clipboard:read':
        return native?.clip?.() ?? (await navigator.clipboard?.readText?.().catch(() => '')) ?? '';
      case 'shell:external':
        if (native?.openUrl) native.openUrl(String(l[0]));
        else window.open(String(l[0]), '_blank');
        return true;
      case 'shell:open':
        return pcTool('open_file', {
          path: String(l[0]),
        });
      case 'shell:show':
        return pcTool('open_folder', {
          folder: String(l[0]).replace(/\\[^\\]*$/, ''),
        });
      case 'dialog:open':
        return (await import('./mobile-pick.js')).pickOnPc(l[0] || {});
      case 'dialog:save':
        return (await import('./mobile-pick.js')).saveOnPc(l[0] || {});
      case 'standalone:open':
      case 'main:show':
        navigateRef?.(l[0]);
        return true;
      case 'app:relaunch':
        location.reload();
        return true;
      default:
        return null;
    }
  },
  on() {},
  send() {},
  pathForFile: () => '',
};
const { initApi, api, settings } = await import('./api.js'),
  { h, clear, icon, btn, toast, confirmDialog, guard, seg, toggle: toggleEl } = await import('./ui.js'),
  { MODULES, byId } = await import('./registry.js'),
  { initTheme } = await import('./theme.js'),
  look = await import('./mobile-look.js'),
  phone = await import('./mobile-phone.js'),
  { playerTab, miniPlayer } = await import('./mobile-player.js'),
  MOBILE = new Set([
    'dashboard',
    'explorer',
    'notes',
    'calculator',
    'calendar',
    'clipboard',
    'clock',
    'board',
    'screentime',
    'workspaces',
    'player',
    'audiobooks',
    'ai',
    'localai',
    'messenger',
    'translator',
    'currency',
    'releases',
    'pcbuilder',
    'giveaways',
    'accounts',
    'linkview',
    'downloader',
    'mail',
    'weather',
    'system',
    'audio',
    'network',
    'booster',
    'maintenance',
    'notifications',
    'awake',
    'passwords',
    'recorder',
    'keys',
    'support',
    'docs',
    'servers',
    'projects',
    'parental',
    'space',
    'scanner',
    'janitor',
    'usb',
    'crypt',
    'cloud',
    'browserbackup',
    'customize',
  ]),
  GROUP_C = {
    Файлы: ['#3b82f6', '#06b6d4'],
    Продуктивность: ['#f59e0b', '#f97316'],
    Разработка: ['#64748b', '#0ea5e9'],
    Интернет: ['#06b6d4', '#10b981'],
    Система: ['#10b981', '#65a30d'],
    Утилиты: ['#ec4899', '#a855f7'],
    $bottom: ['#94a3b8', '#64748b'],
  },
  MOD_C = {
    ai: ['#8b5cf6', '#6366f1'],
    localai: ['#6366f1', '#0ea5e9'],
    messenger: ['#0ea5e9', '#2563eb'],
    player: ['#f43f5e', '#ec4899'],
    audiobooks: ['#f97316', '#e11d48'],
    weather: ['#38bdf8', '#2563eb'],
    notes: ['#facc15', '#f59e0b'],
    calendar: ['#ef4444', '#f97316'],
    clock: ['#0ea5e9', '#6366f1'],
    translator: ['#14b8a6', '#0891b2'],
    currency: ['#22c55e', '#0d9488'],
    passwords: ['#475569', '#1e293b'],
    booster: ['#ef4444', '#a855f7'],
    explorer: ['#3b82f6', '#1d4ed8'],
    clipboard: ['#a855f7', '#6366f1'],
    calculator: ['#f97316', '#ea580c'],
    system: ['#10b981', '#0d9488'],
    audio: ['#ec4899', '#db2777'],
    network: ['#06b6d4', '#0284c7'],
    servers: ['#334155', '#0ea5e9'],
    screentime: ['#8b5cf6', '#ec4899'],
    mail: ['#f59e0b', '#ef4444'],
    giveaways: ['#22c55e', '#84cc16'],
    releases: ['#6366f1', '#a855f7'],
    downloader: ['#ef4444', '#f97316'],
    dashboard: ['var(--accent)', 'var(--accent-2)'],
    board: ['#06b6d4', '#8b5cf6'],
    docs: ['#64748b', '#475569'],
    support: ['#0ea5e9', '#22c55e'],
  },
  colorsOf = (o) => MOD_C[o.id] || GROUP_C[o.group] || ['var(--accent)', 'var(--accent-2)'],
  chip = (o, l, D = 22) =>
    h(
      'span',
      {
        class: 'm-ic',
        style: {
          '--c1': l[0],
          '--c2': l[1],
        },
      },
      icon(o, D)
    ),
  content = document.getElementById('content'),
  titleEl = document.getElementById('m-title'),
  backEl = document.getElementById('m-back'),
  navEl = document.getElementById('m-nav'),
  topEl = document.querySelector('.m-top'),
  mounted = new Map();
let current = null;
const stack = [];
async function navigate(o, l = {}, { push = true } = {}) {
  if (!byId[o] && !TABS[o]) return false;
  if (push && current && current !== o) stack.push(current);
  if (current) {
    const W = mounted.get(current);
    W?.root.classList.remove('active');
    try {
      W?.mod?.hide?.();
    } catch {}
  }
  current = o;
  document.body.dataset.tab = o;
  titleEl.textContent = TABS[o]?.title || byId[o]?.title || 'OmniDesk';
  backEl.classList.toggle('on', stack.length > 0);
  syncNav();
  let D = mounted.get(o);
  D?.failed && (D.root.remove(), mounted.delete(o), (D = null));
  if (!D) {
    const element = h('section', {
      class: ['module', 'active', byId[o]?.full && !TABS[o] && 'full', TABS[o] && 'm-tab'],
      dataset: {
        module: o,
      },
    });
    content.appendChild(element);
    D = {
      root: element,
      mod: null,
    };
    mounted.set(o, D);
    element.appendChild(
      h(
        'div',
        {
          class: 'empty',
        },
        h('span', {
          class: 'spinner',
        })
      )
    );
    try {
      const z = TABS[o] ? TABS[o] : (await import('./modules/' + o + '.js')).default;
      D.mod = z;
      element.replaceChildren();
      await z.mount(element, {
        navigate: navigate,
        params: l,
        meta: byId[o],
      });
    } catch (error) {
      console.error(error);
      D.failed = true;
      clear(
        element,
        h(
          'div',
          {
            class: 'empty',
          },
          icon('bug'),
          h('b', 'Модуль не загрузился'),
          h(
            'div',
            {
              class: 'small muted',
            },
            String(error?.message || error)
          )
        )
      );
      return false;
    }
  } else
    (D.root.classList.add('active'),
      (D.root.style.animation = 'none'),
      void D.root.offsetWidth,
      (D.root.style.animation = ''));
  try {
    D.mod?.show?.(l);
  } catch {}
  content.scrollTop = 0;
  topEl.classList.remove('scrolled');
  if (!TABS[o])
    api
      .post('/usage/module', {
        id: o,
        ms: 0,
        opened: true,
      })
      .catch(() => {});
  return true;
}
navigateRef = navigate;
function syncNav() {
  const o = current,
    l = (W) =>
      W === 'player'
        ? 'player'
        : W.startsWith('phone')
          ? 'phone'
          : NAV.some(([J]) => J === W)
            ? W
            : 'modules',
    D = l(o);
  [...navEl.querySelectorAll('button')].forEach((element, J) => {
    const z = element.dataset.id === D;
    element.classList.toggle('active', z);
    if (z) navEl.style.setProperty('--i', J);
  });
}
function back() {
  try {
    if (mounted.get(current)?.mod?.back?.()) return;
  } catch {}
  const o = [...document.querySelectorAll('.modal-back')].pop();
  if (o) {
    o.dispatchEvent(
      new MouseEvent('mousedown', {
        bubbles: true,
      })
    );
    return;
  }
  const l = stack.pop();
  if (l)
    navigate(
      l,
      {},
      {
        push: false,
      }
    );
  else {
    if (current !== 'home')
      navigate(
        'home',
        {},
        {
          push: false,
        }
      );
    else native?.minimize?.();
  }
}
window.omniBack = back;
backEl.addEventListener('click', back);
backEl.appendChild(icon('arrow-left', 22));
content.addEventListener('scroll', () => topEl.classList.toggle('scrolled', content.scrollTop > 8), {
  passive: true,
});
function adaptLayout(o) {
  if (innerWidth > 760 || TABS[o.dataset.module]) return;
  const l = o.getBoundingClientRect().width || innerWidth;
  for (const element of o.querySelectorAll('*')) {
    if (element.classList.contains('m-stack') || element.closest('.modal, .ctxmenu')) continue;
    const W = getComputedStyle(element);
    if (
      W.display === 'flex' &&
      W.flexDirection === 'row' &&
      W.flexWrap === 'nowrap' &&
      !element.classList.contains('m-wrap') &&
      element.scrollWidth > element.clientWidth + 4 &&
      element.clientWidth > 0 &&
      !element.closest('.tabs, .m-nav, .m-top, .kar-bar') &&
      W.overflowX === 'visible'
    ) {
      element.classList.add('m-wrap');
      continue;
    }
    if (W.display !== 'grid') continue;
    const J = W.gridTemplateColumns.split(' ').filter(Boolean).map(parseFloat);
    if (J.length < 2 || J.length > 3) continue;
    if (element.getBoundingClientRect().width < l * 0.85 || Math.max(...J) < 160) continue;
    element.classList.add('m-stack');
    const z = [...element.children],
      P = z.map((S) => S.getBoundingClientRect().width),
      element2 = z[P.indexOf(Math.min(...P))];
    if (z.length >= 2 && element2) element2.classList.add('m-side');
  }
}
const adaptObserver = new MutationObserver((o) => {
  for (const l of o) {
    const D = l.target.closest?.('.module');
    D && (clearTimeout(D._adapt), (D._adapt = setTimeout(() => adaptLayout(D), 80)));
  }
});
adaptObserver.observe(document.getElementById('content'), {
  childList: true,
  subtree: true,
});
let tileN = 0;
const tile = (o, l, D = colorsOf(o)) =>
    h(
      'button',
      {
        class: 'm-tile',
        type: 'button',
        style: {
          '--d': (tileN++ % 12) * 22 + 'ms',
        },
        onClick: () => {
          buzz();
          l();
        },
      },
      chip(o.icon, D),
      h(
        'span',
        {
          class: 'm-tile-t',
        },
        o.title
      )
    ),
  action = (o, l, D, W) =>
    h(
      'button',
      {
        class: 'm-act',
        type: 'button',
        onClick: () => {
          buzz();
          W();
        },
      },
      chip(o, D, 20),
      h('span', l)
    ),
  section = (o, ...l) =>
    h(
      'div',
      {
        class: 'm-block',
      },
      o
        ? h(
            'div',
            {
              class: 'm-sec',
            },
            o
          )
        : null,
      ...l
    ),
  buzz = () => {
    try {
      native?.vibrate?.(8);
    } catch {}
  },
  greeting = () => {
    const o = new Date().getHours();
    return o < 5 ? 'Доброй ночи' : o < 12 ? 'Доброе утро' : o < 18 ? 'Добрый день' : 'Добрый вечер';
  },
  fmtUp = (o) => {
    const l = Math.floor(o / 86400),
      D = Math.floor((o % 86400) / 3600),
      W = Math.floor((o % 3600) / 60);
    return l ? l + ' д ' + D + ' ч' : D ? D + ' ч ' + W + ' мин' : W + ' мин';
  };
function ring(o) {
  const l = h('b', '—'),
    D = document.createElementNS('http://www.w3.org/2000/svg', 'circle'),
    W = document.createElementNS('http://www.w3.org/2000/svg', 'circle');
  for (const P of [W, D]) {
    P.setAttribute('cx', 22);
    P.setAttribute('cy', 22);
    P.setAttribute('r', 18);
  }
  W.setAttribute('class', 'rbg');
  D.setAttribute('class', 'rfg');
  const J = document.createElementNS('http://www.w3.org/2000/svg', 'svg');
  J.setAttribute('viewBox', '0 0 44 44');
  J.append(W, D);
  const mRingElement = h(
    'div',
    {
      class: 'm-ring',
    },
    J,
    h(
      'div',
      {
        class: 'm-ring-v',
      },
      l,
      h('small', o)
    )
  );
  return {
    el: mRingElement,
    set(n) {
      const S = Math.max(0, Math.min(100, Math.round(n)));
      l.textContent = S + '%';
      D.style.strokeDashoffset = String(113.1 * (1 - S / 100));
    },
  };
}
const TABS = {
  'phone-gallery': phone.gallery,
  'phone-files': phone.files,
  player: playerTab,
  home: {
    title: 'OmniDesk',
    async mount(root) {
      const mHelloElement = h(
          'div',
          {
            class: 'm-hello',
          },
          h(
            'div',
            {
              class: 'm-hello-t',
            },
            greeting()
          ),
          h(
            'div',
            {
              class: 'm-hello-s',
            },
            native?.pcName?.() ? 'Компьютер «' + native.pcName() + '» на связи' : 'Компьютер на связи'
          )
        ),
        D = ring('ЦП'),
        W = ring('ОЗУ'),
        J = h('b', 'Компьютер'),
        z = h('div', {
          class: 'small ellipsis',
        }),
        P = h('span'),
        mHeroButton = h(
          'button',
          {
            class: 'm-hero',
            type: 'button',
            onClick: () => navigate('pc'),
          },
          h(
            'div',
            {
              class: 'm-hero-top',
            },
            h(
              'span',
              {
                class: 'm-hero-ic',
              },
              icon('monitor', 24)
            ),
            h(
              'div',
              {
                class: 'grow',
                style: {
                  minWidth: 0,
                },
              },
              J,
              z
            ),
            h(
              'span',
              {
                class: 'm-live',
              },
              h('i'),
              'онлайн'
            )
          ),
          h(
            'div',
            {
              class: 'm-hero-bot',
            },
            D.el,
            W.el,
            h(
              'div',
              {
                class: 'm-hero-up',
              },
              h('small', 'Работает'),
              P
            )
          )
        ),
        mGridElement = h('div', {
          class: 'm-grid',
        }),
        j = h('div');
      fetch('/link/ping')
        .then((F) => F.json())
        .then((F) => {
          const U = native?.appVersion?.(),
            f = (s, M) => {
              const I = String(s).split('.').map(Number),
                q = String(M).split('.').map(Number);
              for (let H = 0; H < 3; H++)
                if ((I[H] || 0) !== (q[H] || 0)) return (I[H] || 0) > (q[H] || 0);
              return false;
            };
          if (U && F.apkVersion && f(F.apkVersion, U))
            clear(
              j,
              h(
                'div',
                {
                  class: 'card m-upd',
                },
                chip('download', ['#22c55e', '#0d9488'], 20),
                h(
                  'div',
                  {
                    class: 'grow',
                  },
                  h('b', 'Обновление ' + F.apkVersion),
                  h(
                    'div',
                    {
                      class: 'small muted',
                    },
                    'У вас ' + U + '. Скачается с компьютера.'
                  )
                ),
                btn('Обновить', {
                  cls: 'sm primary',
                  onClick: () => updateApp(F),
                })
              )
            );
        })
        .catch(() => {});
      tileN = 0;
      clear(
        root,
        h(
          'div',
          {
            class: 'm-page',
          },
          mHelloElement,
          j,
          mHeroButton,
          miniPlayer(() => navigate('player')),
          section(
            'Быстрые действия',
            h(
              'div',
              {
                class: 'm-acts',
              },
              action('play', 'Пауза', ['#f43f5e', '#ec4899'], () =>
                pcCmd('/media/cmd', {
                  cmd: 'toggle',
                })
              ),
              action('volume-x', 'Звук', ['#0ea5e9', '#6366f1'], () =>
                pcCmd('/media/volume', {
                  toggleMute: true,
                  scope: 'master',
                })
              ),
              action('lock', 'Блокировка', ['#64748b', '#334155'], () =>
                pcTool('lock_pc', {}, 'Заблокировать компьютер?')
              ),
              action('notebook-pen', 'Заметка', ['#facc15', '#f59e0b'], () =>
                navigate('notes', {
                  new: true,
                })
              ),
              action('bot', 'ИИ', ['#8b5cf6', '#6366f1'], () => navigate('ai')),
              action('clipboard-copy', 'Буфер', ['#a855f7', '#6366f1'], () => navigate('phone-clip'))
            )
          ),
          section('Частые модули', mGridElement)
        )
      );
      api
        .get('/sys/static')
        .then((F) => {
          J.textContent = F.os?.computer || 'Компьютер';
          z.textContent = [F.os?.name, F.cpu?.[0]?.name].filter(Boolean).join(' · ');
        })
        .catch(() => {});
      const g = (F) => {
        if (!F) return;
        D.set(F.cpu?.total || 0);
        W.set(F.mem?.load || 0);
        P.textContent = fmtUp(F.uptime || 0);
      };
      api
        .get('/sys/stats')
        .then(g)
        .catch(() => {});
      api.on('sys.stats', (F) => {
        if (root.classList.contains('active')) g(F);
      });
      const m = await api.get('/usage/modules').catch(() => ({
          modules: {},
        })),
        x = Object.entries(m.modules || {})
          .filter(([F]) => MOBILE.has(F) && F !== 'player')
          .sort((left, right) => right[1].ms - left[1].ms)
          .map(([F]) => F),
        X = [
          ...new Set([
            ...x,
            'notes',
            'ai',
            'messenger',
            'translator',
            'weather',
            'clipboard',
            'calculator',
            'system',
          ]),
        ]
          .filter((F) => byId[F])
          .slice(0, 8);
      clear(
        mGridElement,
        X.map((F) => tile(byId[F], () => navigate(F)))
      );
    },
  },
  modules: {
    title: 'Модули',
    mount(root) {
      const l = h('input', {
          class: 'input',
          placeholder: 'Найти модуль',
          type: 'search',
        }),
        mChipsElement = h('div', {
          class: 'm-chips',
        }),
        W = h('div', {
          class: 'col',
          style: {
            gap: '6px',
          },
        });
      let J = null;
      const z = (g) => (g.group === '$bottom' ? 'Ещё' : g.group || 'Главное'),
        P = MODULES.filter((g) => MOBILE.has(g.id)),
        n = [...new Set(P.map(z))],
        S = () =>
          clear(
            mChipsElement,
            [null, ...n].map((m) =>
              h(
                'button',
                {
                  class: ['m-chip', m === J && 'active'],
                  type: 'button',
                  onClick: () => {
                    J = m;
                    S();
                    j();
                  },
                },
                m || 'Все'
              )
            )
          ),
        j = () => {
          tileN = 0;
          const g = l.value.trim().toLowerCase(),
            X = P.filter(
              (U) =>
                (!J || z(U) === J) &&
                (!g || (U.title + ' ' + (U.keywords || '')).toLowerCase().includes(g))
            ),
            F = [];
          for (const U of X) {
            let f = F.find((i) => i.g === z(U));
            if (!f)
              F.push(
                (f = {
                  g: z(U),
                  items: [],
                })
              );
            f.items.push(U);
          }
          clear(
            W,
            F.length
              ? F.map((i) =>
                  section(
                    i.g,
                    h(
                      'div',
                      {
                        class: 'm-grid',
                      },
                      i.items.map((s) => tile(s, () => navigate(s.id)))
                    )
                  )
                )
              : h(
                  'div',
                  {
                    class: 'empty small muted',
                  },
                  icon('search-x', 28),
                  'Ничего не нашлось'
                )
          );
        };
      l.addEventListener('input', j);
      S();
      j();
      clear(
        root,
        h(
          'div',
          {
            class: 'm-page',
          },
          h(
            'div',
            {
              class: 'm-search',
            },
            icon('search', 18),
            l
          ),
          mChipsElement,
          W
        )
      );
    },
  },
  pc: {
    title: 'Компьютер',
    async mount(root) {
      const { paintRange: paintRange } = await import('./mobile-player.js'),
        mpRangeElement = h('input', {
          type: 'range',
          min: 0,
          max: 100,
          class: 'mp-range grow',
        }),
        mpPctElement = h('span', {
          class: 'mp-pct',
        }),
        J = async () => {
          const g = await api.get('/media/volume').catch(() => null),
            m = g?.master ?? g,
            x = Math.round((m?.volume ?? 0) * (m?.volume <= 1 ? 100 : 1));
          mpRangeElement.value = x;
          mpPctElement.textContent = x + '%';
          paintRange(mpRangeElement);
        };
      let z;
      mpRangeElement.addEventListener('input', () => {
        mpPctElement.textContent = mpRangeElement.value + '%';
        paintRange(mpRangeElement);
        clearTimeout(z);
        z = setTimeout(
          () =>
            pcCmd(
              '/media/volume',
              {
                volume: mpRangeElement.value / 100,
                scope: 'master',
              },
              true
            ),
          120
        );
      });
      const P = h('input', {
          class: 'input',
          placeholder: 'Программа: Telegram, Steam, Блокнот…',
        }),
        n = h('input', {
          class: 'input',
          placeholder: 'Сайт: youtube.com',
        }),
        S = h('textarea', {
          class: 'input',
          rows: 2,
          placeholder: 'Текст в буфер обмена ПК',
        }),
        j = (g, m, x, ...X) =>
          h(
            'div',
            {
              class: 'card m-card',
            },
            h(
              'div',
              {
                class: 'm-card-h',
              },
              chip(g, m, 18),
              h('b', x)
            ),
            ...X
          );
      tileN = 0;
      clear(
        root,
        h(
          'div',
          {
            class: 'm-page',
          },
          j(
            'volume-2',
            ['#0ea5e9', '#6366f1'],
            'Общая громкость',
            h(
              'div',
              {
                class: 'mp-vol',
              },
              h(
                'button',
                {
                  class: 'mp-ic',
                  type: 'button',
                  'aria-label': 'Без звука',
                  onClick: () =>
                    pcCmd('/media/volume', {
                      toggleMute: true,
                      scope: 'master',
                    }),
                },
                icon('volume-x', 20)
              ),
              mpRangeElement,
              mpPctElement
            ),
            h(
              'button',
              {
                class: 'm-link',
                type: 'button',
                onClick: () => navigate('player'),
              },
              icon('music', 16),
              'Музыка и караоке — в «Плеере»',
              icon('chevron-right', 16)
            )
          ),
          j(
            'rocket',
            ['#f97316', '#ef4444'],
            'Открыть на компьютере',
            h(
              'div',
              {
                class: 'm-inrow',
              },
              P,
              btn('', {
                icon: 'play',
                cls: 'primary',
                onClick: () =>
                  P.value.trim() &&
                  pcTool('open_app', {
                    name: P.value.trim(),
                  }),
              })
            ),
            h(
              'div',
              {
                class: 'm-inrow',
              },
              n,
              btn('', {
                icon: 'globe',
                cls: 'primary',
                onClick: () =>
                  n.value.trim() &&
                  pcTool('open_website', {
                    url: n.value.trim(),
                  }),
              })
            ),
            S,
            h(
              'div',
              btn('Отправить в буфер ПК', {
                cls: 'sm',
                icon: 'clipboard-paste',
                onClick: () =>
                  S.value &&
                  pcTool('copy_to_clipboard', {
                    text: S.value,
                  }),
              })
            )
          ),
          section(
            'Питание',
            h(
              'div',
              {
                class: 'm-grid',
              },
              tile(
                {
                  icon: 'lock',
                  title: 'Блокировка',
                },
                () => pcTool('lock_pc', {}, 'Заблокировать компьютер?'),
                ['#64748b', '#334155']
              ),
              tile(
                {
                  icon: 'moon',
                  title: 'Сон',
                },
                () =>
                  pcTool(
                    'power',
                    {
                      action: 'sleep',
                    },
                    'Перевести компьютер в сон?'
                  ),
                ['#6366f1', '#1e3a8a']
              ),
              tile(
                {
                  icon: 'rotate-ccw',
                  title: 'Перезагрузка',
                },
                () =>
                  pcTool(
                    'power',
                    {
                      action: 'restart',
                    },
                    'Перезагрузить компьютер через 60 секунд?'
                  ),
                ['#f59e0b', '#ea580c']
              ),
              tile(
                {
                  icon: 'power',
                  title: 'Выключить',
                },
                () =>
                  pcTool(
                    'power',
                    {
                      action: 'shutdown',
                    },
                    'Выключить компьютер через 60 секунд?'
                  ),
                ['#ef4444', '#b91c1c']
              ),
              tile(
                {
                  icon: 'circle-x',
                  title: 'Отмена выключения',
                },
                () =>
                  pcTool('power', {
                    action: 'cancel_shutdown',
                  }),
                ['#22c55e', '#0d9488']
              )
            )
          ),
          section(
            'Компьютер',
            h(
              'div',
              {
                class: 'm-grid',
              },
              [
                'system',
                'audio',
                'explorer',
                'maintenance',
                'recorder',
                'network',
                'space',
                'notifications',
              ]
                .filter((g) => byId[g])
                .map((g) => tile(byId[g], () => navigate(g)))
            )
          )
        )
      );
      J();
    },
  },
  phone: {
    title: 'Телефон',
    mount(root) {
      const l = [
          [
            'webcam',
            ['#0ea5e9', '#6366f1'],
            'Камера как вебка',
            'Камера телефона — веб-камера ПК для Discord, Zoom, OBS',
            'phonecam',
          ],
          [
            'pen-tool',
            ['#ec4899', '#a855f7'],
            'Планшет и второй экран',
            'Рисуйте пальцем или стилусом, или сделайте телефон монитором',
            'tablet',
          ],
          [
            'images',
            ['#f59e0b', '#ef4444'],
            'Галерея',
            'Фото и видео телефона — посмотреть и отправить на ПК',
            'phone-gallery',
          ],
          [
            'folder-open',
            ['#3b82f6', '#06b6d4'],
            'Файлы телефона',
            'Проводник по памяти телефона: открыть, поделиться, отправить на ПК',
            'phone-files',
          ],
          [
            'clipboard-copy',
            ['#a855f7', '#6366f1'],
            'Общий буфер обмена',
            'Текст с телефона — на ПК, скопированное на ПК — на телефон',
            'phone-clip',
          ],
        ],
        D = h('div');
      clear(
        root,
        h(
          'div',
          {
            class: 'm-page',
          },
          routeCard(),
          h(
            'div',
            {
              class: 'm-feats',
            },
            l.map(([W, J, z, P, n]) =>
              h(
                'button',
                {
                  class: 'card m-feat',
                  type: 'button',
                  onClick: () => {
                    buzz();
                    n.startsWith('phone-') ? navigate(n) : openPhoneFeature(n);
                  },
                },
                chip(W, J),
                h(
                  'div',
                  {
                    class: 'grow',
                    style: {
                      textAlign: 'left',
                      minWidth: 0,
                    },
                  },
                  h('b', z),
                  h(
                    'div',
                    {
                      class: 'small muted',
                    },
                    P
                  )
                ),
                icon('chevron-right', 18)
              )
            )
          ),
          D,
          lookCard(),
          h(
            'div',
            {
              class: 'card m-card',
            },
            h(
              'div',
              {
                class: 'm-card-h',
              },
              chip('link', ['#22c55e', '#0d9488'], 18),
              h('b', 'Связь с компьютером')
            ),
            h(
              'div',
              {
                class: 'small muted',
              },
              native
                ? 'Приложение ' + (native.appVersion?.() || '') + ' · ' + (native.pcName?.() || '')
                : 'Открыто в браузере'
            ),
            native?.unpair
              ? h(
                  'div',
                  btn('Отвязать от этого ПК', {
                    cls: 'sm danger',
                    icon: 'unlink',
                    onClick: async () => {
                      (await confirmDialog(
                        'Телефон перестанет работать с этим компьютером, пока вы не отсканируете QR снова.',
                        {
                          title: 'Отвязать?',
                          ok: 'Отвязать',
                          danger: true,
                        }
                      )) &&
                        (await fetch('/link/unpair', {
                          method: 'POST',
                        }).catch(() => {}),
                        native.unpair());
                    },
                  })
                )
              : null
          )
        )
      );
      drawNotify(D);
    },
  },
  'phone-clip': {
    title: 'Общий буфер обмена',
    mount(root) {
      const l = h('div', {
          class: 'col',
          style: {
            gap: '8px',
          },
        }),
        mClipMineElement = h('div', {
          class: 'small muted m-clip-mine',
        }),
        W = () => {
          const z = native?.clip?.() || '';
          mClipMineElement.textContent = z
            ? z.length > 160
              ? z.slice(0, 160) + '…'
              : z
            : 'Буфер телефона пуст';
          return z;
        },
        J = async () => {
          const z = await api.get('/clipboard/search?kind=text').catch((error) => ({
            error: error.message,
          }));
          if (z?.error)
            return clear(
              l,
              h(
                'div',
                {
                  class: 'small muted',
                },
                z.error
              )
            );
          const P = (Array.isArray(z) ? z : [])
            .flatMap((n) => n.items)
            .filter((n) => n.text)
            .slice(0, 40);
          clear(
            l,
            P.length
              ? P.map((n) =>
                  h(
                    'button',
                    {
                      class: 'card m-clip',
                      type: 'button',
                      onClick: () => {
                        native?.copy?.(n.text);
                        buzz();
                        toast('Скопировано на телефон', '', 'success', null, 1500);
                      },
                    },
                    h(
                      'div',
                      {
                        class: 'm-clip-t',
                      },
                      n.text.length > 300 ? n.text.slice(0, 300) + '…' : n.text
                    ),
                    h(
                      'div',
                      {
                        class: 'tiny muted',
                      },
                      [
                        n.app,
                        new Date(n.time).toLocaleString('ru-RU', {
                          day: 'numeric',
                          month: 'short',
                          hour: '2-digit',
                          minute: '2-digit',
                        }),
                      ]
                        .filter(Boolean)
                        .join(' · ')
                    )
                  )
                )
              : h(
                  'div',
                  {
                    class: 'empty small muted',
                  },
                  icon('clipboard', 28),
                  'На компьютере пока ничего не копировали'
                )
          );
        };
      clear(
        root,
        h(
          'div',
          {
            class: 'm-page',
          },
          h(
            'div',
            {
              class: 'card m-card',
            },
            h(
              'div',
              {
                class: 'm-card-h',
              },
              chip('smartphone', ['#a855f7', '#6366f1'], 18),
              h('b', 'С телефона на ПК')
            ),
            mClipMineElement,
            h(
              'div',
              {
                class: 'row',
                style: {
                  gap: '8px',
                },
              },
              btn('Отправить на ПК', {
                cls: 'primary',
                icon: 'send',
                onClick: () => {
                  const z = W();
                  if (!z) return toast('Буфер телефона пуст', 'Скопируйте текст на телефоне', 'info');
                  pcTool('copy_to_clipboard', {
                    text: z,
                  });
                },
              }),
              btn('', {
                icon: 'refresh-cw',
                onClick: W,
              })
            )
          ),
          section('С компьютера на телефон — нажмите, чтобы скопировать', l)
        )
      );
      W();
      J();
      api.on('clipboard.changed', () => {
        if (root.classList.contains('active')) J();
      });
      this._reload = () => {
        W();
        J();
      };
    },
    show() {
      this._reload?.();
    },
  },
};
function drawNotify(o) {
  if (!native?.notifyState) {
    const D = btn('Обновить приложение', {
      cls: 'sm primary',
      icon: 'download',
      onClick: () =>
        fetch('/link/ping')
          .then((W) => W.json())
          .then((W) => {
            if (W.apkVersion) updateApp(W);
            else toast('Обновление не найдено', 'На компьютере нет новой версии приложения', 'info');
          })
          .catch((error) => toast('Нет связи с компьютером', error.message, 'error')),
    });
    clear(
      o,
      h(
        'div',
        {
          class: 'card m-card',
        },
        h(
          'div',
          {
            class: 'm-card-h',
          },
          chip('bell', ['#f59e0b', '#ef4444'], 18),
          h('b', 'Уведомления телефона на ПК')
        ),
        h(
          'div',
          {
            class: 'small muted',
          },
          'Сообщения и звонки телефона — во всплывающих уведомлениях OmniDesk на компьютере. Нужна версия приложения 0.2.0 или новее.'
        ),
        h('div', D)
      )
    );
    return;
  }
  const l = (W) => {
    const J = toggleEl(!!(W.on && W.access), (P) => {
        if (P && !W.access) {
          native.notifySet(true, !!W.private);
          native.notifyRequest();
          return;
        }
        native.notifySet(P, !!W.private);
        l(JSON.parse(native.notifyState()));
      }),
      z = toggleEl(!!W.private, (P) => {
        native.notifySet(!!W.on, P);
        l(JSON.parse(native.notifyState()));
      });
    clear(
      o,
      h(
        'div',
        {
          class: 'card m-card',
        },
        h(
          'div',
          {
            class: 'm-card-h',
          },
          chip('bell', ['#f59e0b', '#ef4444'], 18),
          h(
            'b',
            {
              class: 'grow',
            },
            'Уведомления телефона на ПК'
          ),
          J
        ),
        h(
          'div',
          {
            class: 'small muted',
          },
          W.access
            ? 'Сообщения и звонки появляются во всплывающих уведомлениях OmniDesk на компьютере.'
            : 'Нужен доступ к уведомлениям: включите OmniDesk в настройках Android, которые откроются.'
        ),
        W.on && !W.access
          ? btn('Дать доступ', {
              cls: 'sm primary',
              icon: 'shield-check',
              onClick: () => native.notifyRequest(),
            })
          : null,
        W.on && W.access
          ? h(
              'div',
              {
                class: 'm-optrow',
              },
              h(
                'span',
                {
                  class: 'grow small',
                },
                'Скрывать текст (только «Новое уведомление»)'
              ),
              z
            )
          : null
      )
    );
  };
  window.__omniNotify = (W) => {
    try {
      l(JSON.parse(W));
    } catch {}
  };
  l(JSON.parse(native.notifyState()));
}
function lookCard() {
  const mCardElement = h('div', {
      class: 'card m-card',
    }),
    l = () => {
      const D = look.prefs(),
        W = look.effective();
      clear(
        mCardElement,
        h(
          'div',
          {
            class: 'm-card-h',
          },
          chip('palette', ['var(--accent)', 'var(--accent-2)'], 18),
          h('b', 'Оформление')
        ),
        h(
          'div',
          {
            class: 'small muted',
          },
          'Тема'
        ),
        h(
          'div',
          {
            class: 'm-segs',
          },
          look.MODES.map(([J, z]) =>
            h(
              'button',
              {
                class: ['m-chip', D.mode === J && 'active'],
                type: 'button',
                onClick: () => {
                  look.setPrefs({
                    mode: J,
                  });
                  l();
                },
              },
              z
            )
          )
        ),
        h(
          'div',
          {
            class: 'small muted',
          },
          'Акцент'
        ),
        h(
          'div',
          {
            class: 'm-swatches',
          },
          h(
            'button',
            {
              class: ['m-sw', 'pc', !D.accent && 'active'],
              type: 'button',
              title: 'Как на ПК',
              style: {
                '--c': settings.get().accent || '#7c5cff',
              },
              onClick: () => {
                look.setPrefs({
                  accent: null,
                });
                l();
              },
            },
            icon('monitor', 14)
          ),
          look.ACCENTS.map((J) =>
            h('button', {
              class: ['m-sw', D.accent === J && 'active'],
              type: 'button',
              style: {
                '--c': J,
              },
              onClick: () => {
                look.setPrefs({
                  accent: J,
                });
                l();
              },
            })
          )
        ),
        h(
          'div',
          {
            class: 'small muted',
          },
          'Фон'
        ),
        h(
          'div',
          {
            class: 'm-segs',
          },
          look.BGS.map(([J, z]) =>
            h(
              'button',
              {
                class: ['m-chip', D.bg === J && 'active'],
                type: 'button',
                onClick: () => {
                  look.setPrefs({
                    bg: J,
                  });
                  l();
                },
              },
              z
            )
          )
        ),
        h(
          'div',
          {
            class: 'tiny muted',
          },
          'Сейчас: ' +
            (W.theme === 'light' ? 'светлая' : 'тёмная') +
            ' тема. «Как на ПК» — цвета и обои из «Оформления» OmniDesk на компьютере.'
        )
      );
    };
  l();
  return mCardElement;
}
function routeCard() {
  const o = native?.route?.() === 'relay',
    mCardElement = h(
      'div',
      {
        class: 'card m-card',
      },
      h(
        'div',
        {
          class: 'm-card-h',
        },
        chip(o ? 'globe-lock' : 'wifi', o ? ['#8b5cf6', '#0ea5e9'] : ['#22c55e', '#0d9488'], 18),
        h(
          'b',
          {
            class: 'grow',
          },
          o ? 'Связь через сервер' : 'Связь по домашней сети'
        )
      ),
      h(
        'div',
        {
          class: 'small muted',
        },
        o
          ? 'Телефон не в одной сети с компьютером — данные идут через сервер OmniDesk в зашифрованном виде: прочитать их может только ваш компьютер. Дома приложение само переключится на прямую связь.'
          : native?.route
            ? 'Телефон и компьютер в одной сети Wi-Fi — связь напрямую. Вне дома приложение само подключится через сервер OmniDesk (зашифровано).'
            : 'Телефон и компьютер работают вместе, пока они в одной сети Wi-Fi. Обновите приложение, чтобы работать и вне дома.'
      )
    );
  if (native?.wakeInfo) {
    const parsed = JSON.parse(native.wakeInfo() || '{}'),
      W = [
        parsed.lan && 'дома — сразу',
        parsed.helpers && 'вне дома — через «' + parsed.helpers + '»',
        parsed.wan && 'вне дома — через роутер',
      ].filter(Boolean);
    mCardElement.appendChild(
      h(
        'div',
        {
          class: 'small muted',
        },
        W.length
          ? 'Если компьютер выключен, на экране подключения появится «Включить компьютер»: ' +
              W.join(', ') +
              '.'
          : 'Включение с телефона: на ПК откройте «Телефон» → «Включение с телефона».'
      )
    );
  }
  return mCardElement;
}
const sameOrigin = (o) => {
  try {
    const url = new URL(o);
    return location.origin + url.pathname + url.search;
  } catch {
    return o;
  }
};
async function openPhoneFeature(o) {
  if (o === 'phonecam') {
    const l = await api.get('/phonecam').catch(() => null);
    !l?.secureUrl &&
      (await api
        .post('/phonecam/config', {
          enabled: true,
        })
        .catch(() => {}),
      await new Promise((J) => setTimeout(J, 1500)));
    const D = await api.get('/phonecam').catch(() => null),
      W = D?.secureUrl && sameOrigin(D.secureUrl);
    if (W) return native?.openPage ? native.openPage(W) : (location.href = W);
    return toast('Камера не запустилась', 'Откройте на ПК «Вебка с телефона»', 'error');
  }
  if (o === 'tablet') {
    const J = await api.post('/tablet/pair').catch((error) => ({
        error: error.message,
      })),
      z = J?.pending?.url && sameOrigin(J.pending.url);
    if (z) return native?.openPage ? native.openPage(z) : (location.href = z);
    return toast(
      'Планшет не запустился',
      J?.error || 'Откройте на ПК «Графический планшет» и включите его',
      'error'
    );
  }
}
function updateApp(o) {
  if (!native?.updateApp)
    return native?.openUrl?.('http://' + location.hostname + ':' + o.apkPort + '/app.apk');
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
      'Скачиваю обновление с компьютера…'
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
  const J = 'u' + Date.now(),
    omniCb = window.__omniCb;
  window.__omniCb = (P, n) => {
    if (P !== J) return omniCb?.(P, n);
    const parsed = JSON.parse(n);
    if (parsed.type === 'progress') {
      if (parsed.stage === 'install') {
        D.textContent = 'Устанавливаю… приложение перезапустится само';
        l.style.width = '100%';
        return;
      }
      if (parsed.total > 0) l.style.width = Math.round((parsed.sent / parsed.total) * 100) + '%';
      return;
    }
    window.__omniCb = omniCb;
    mSendboxElement.remove();
    if (parsed.ok) toast('Обновлено', '', 'success');
    else
      toast(
        parsed.needPermission ? 'Нужно одно разрешение' : 'Обновление не установилось',
        parsed.error || '',
        parsed.needPermission ? 'info' : 'error',
        null,
        8000
      );
  };
  native.updateApp(J);
}
async function pcCmd(o, l, D) {
  try {
    await api.post(o, l);
    if (!D) native?.vibrate?.(20);
  } catch (error) {
    toast('Не получилось', error.message, 'error');
  }
}
async function pcTool(o, l, D) {
  if (
    D &&
    !(await confirmDialog(D, {
      title: 'Компьютер',
      ok: 'Да',
    }))
  )
    return;
  return guard(async () => {
    const W = await api.post('/pc/tool', {
      name: o,
      args: l,
    });
    toast(W.result || 'Готово', '', 'success', null, 2500);
    native?.vibrate?.(20);
  });
}
const NAV = [
  ['home', 'Главная', 'house'],
  ['modules', 'Модули', 'layout-grid'],
  ['player', 'Плеер', 'disc-3'],
  ['pc', 'ПК', 'monitor'],
  ['phone', 'Телефон', 'smartphone'],
];
clear(
  navEl,
  h('span', {
    class: 'm-nav-pill',
  }),
  NAV.map(([o, l, D]) =>
    h(
      'button',
      {
        type: 'button',
        dataset: {
          id: o,
        },
        onClick: () => {
          buzz();
          stack.length = 0;
          navigate(
            o,
            {},
            {
              push: false,
            }
          );
        },
      },
      h(
        'span',
        {
          class: 'm-nav-ic',
        },
        icon(D, 22)
      ),
      h('span', l)
    )
  )
);
try {
  await initApi();
  await settings.load();
  initTheme('mobile');
  look.initMobileLook();
  navigate(
    'home',
    {},
    {
      push: false,
    }
  );
} catch (error) {
  clear(
    content,
    h(
      'div',
      {
        class: 'empty',
      },
      icon('wifi-off'),
      h('b', 'Нет связи с компьютером'),
      h(
        'div',
        {
          class: 'small muted',
        },
        String(error?.message || error)
      ),
      btn('Повторить', {
        cls: 'primary',
        onClick: () => location.reload(),
      })
    )
  );
}
