import { initApi, api, settings } from './api.js';
import { initStreamer } from './streamer.js';
import { h, clear, icon, toast, modal, copy, matchHotkey, hotkeyLabel, ctxMenu } from './ui.js';
import { MODULES, byId, supported } from './registry.js';
import { suggest } from './commands.js';
import {
  initTheme,
  sidebarLayout,
  setSessionScale,
  currentScale,
  defaultScale,
  SCALE_STEPS,
} from './theme.js';
const mountedModules = new Map();
let currentModuleId = null,
  usageSince = Date.now();
function flushUsage(opened) {
  if (!currentModuleId) return;
  const elapsedMs = document.hidden ? 0 : Date.now() - usageSince;
  usageSince = Date.now();
  if (elapsedMs < 1000 && !opened) return;
  api
    .post('/usage/module', {
      id: currentModuleId,
      ms: elapsedMs,
      opened: !!opened,
    })
    .catch(() => {});
}
document.addEventListener('visibilitychange', () => {
  if (document.hidden) flushUsage(false);
  else usageSince = Date.now();
});
setInterval(() => flushUsage(false), 60000);
let sidebarKey = '';
function buildSidebar() {
  const layoutSettings = settings.get().look?.sidebar || {},
    layoutKey = JSON.stringify([
      layoutSettings,
      settings.get().localHotkeys?.sidebar,
      settings.get().phone?.modules,
    ]);
  if (layoutKey === sidebarKey) return;
  sidebarKey = layoutKey;
  const sidebar = document.getElementById('sidebar'),
    navigationItems = [],
    sections = sidebarLayout(MODULES, layoutSettings);
  for (const section of sections.filter((P) => P.group !== '$bottom')) {
    if (section.group)
      navigationItems.push(
        h(
          'div',
          {
            class: 'group',
          },
          section.group
        )
      );
    for (const module of section.items) navigationItems.push(navItem(module));
  }
  navigationItems.push(
    h('div', {
      class: 'spacer',
    })
  );
  for (const bottomModule of sections.find((S) => S.group === '$bottom')?.items || [])
    navigationItems.push(navItem(bottomModule));
  navigationItems.push(
    h(
      'div',
      {
        class: 'nav',
        title: 'Свернуть меню (' + hotkeyLabel(settings.get().localHotkeys?.sidebar ?? 'Ctrl+B') + ')',
        onClick: toggleSidebar,
      },
      icon('panel-left'),
      h('span', 'Свернуть')
    )
  );
  clear(sidebar, navigationItems);
  if (currentModuleId) {
    for (const navElement of sidebar.querySelectorAll('.nav'))
      navElement.classList.toggle('active', navElement.dataset.id === currentModuleId);
  }
}
function navItem(module) {
  if (module.unavailable) {
    return h(
      'div',
      {
        class: 'nav nav-unavailable',
        dataset: {
          id: module.id,
        },
        role: 'button',
        'aria-disabled': 'true',
        title: module.title + ' — ' + module.unavailable,
      },
      icon(module.icon),
      h(
        'span',
        {
          class: 'nav-unavailable-label',
        },
        module.title,
        h(
          'small',
          {
            class: 'nav-unavailable-status',
          },
          module.unavailable
        )
      )
    );
  }
  return h(
    'div',
    {
      class: 'nav',
      dataset: {
        id: module.id,
      },
      title: module.title,
      style: module.color
        ? {
            '--nav-color': module.color,
          }
        : null,
      onClick: () => navigate(module.id),
    },
    icon(module.icon),
    h('span', module.title),
    newModules.has(module.id)
      ? h(
          'span',
          {
            class: 'nav-new',
            title: 'Новое в этой версии',
          },
          'NEW'
        )
      : null
  );
}
let newModules = new Set();
function markSeen(moduleId) {
  if (!newModules.has(moduleId)) return;
  newModules.delete(moduleId);
  try {
    localStorage.setItem('seen-new-' + moduleId, '1');
  } catch {}
  document.querySelector('.sidebar .nav[data-id="' + moduleId + '"] .nav-new')?.remove();
}
async function helpMenu(event) {
  const activeModule = byId[currentModuleId],
    { hasTour: hasTour, startTour: startTour } = await import('./tour.js');
  ctxMenu(event, [
    activeModule
      ? {
          icon: 'book-open',
          label: 'Справка: «' + activeModule.title + '»',
          onClick: () =>
            navigate('docs', {
              topic: currentModuleId,
            }),
        }
      : null,
    activeModule && hasTour(currentModuleId)
      ? {
          icon: 'route',
          label: 'Тур по «' + activeModule.title + '»',
          onClick: () =>
            startTour(currentModuleId, {
              navigate: navigate,
            }),
        }
      : null,
    {
      icon: 'map',
      label: 'Тур по OmniDesk',
      onClick: () =>
        startTour('intro', {
          navigate: navigate,
        }),
    },
    {
      icon: 'sparkles',
      label: 'Что нового',
      onClick: async () =>
        (await import('./whatsnew.js')).showWhatsNew({
          navigate: navigate,
          all: true,
        }),
    },
    '-',
    {
      icon: 'stethoscope',
      label: 'Проверка ПК',
      onClick: () =>
        navigate('support', {
          tab: 'check',
        }),
    },
    {
      icon: 'life-buoy',
      label: 'Сообщить о проблеме',
      onClick: async () =>
        (await import('./support.js')).openReport({
          module: activeModule?.title,
        }),
    },
    {
      icon: 'inbox',
      label: 'Мои обращения',
      onClick: () =>
        navigate('support', {
          tab: 'mine',
        }),
    },
  ]);
}
function toggleSidebar() {
  const body = document.getElementById('body');
  body.classList.toggle('collapsed');
  try {
    localStorage.setItem('sidebar-collapsed', body.classList.contains('collapsed') ? '1' : '');
  } catch {}
}
export async function navigate(moduleId, params = {}) {
  const moduleInfo = byId[moduleId];
  if (!moduleInfo) return false;
  if (moduleInfo.unavailable) {
    toast(moduleInfo.title, moduleInfo.unavailable, 'info');
    return true;
  }
  if (moduleInfo.window) return (window.omni.invoke('clicker:open', params?.tab), true);
  if (settings.get().windows?.[moduleId] === 'window' && !params?.restore)
    return (window.omni.invoke('standalone:open', moduleId), true);
  for (const navElement of document.querySelectorAll('.sidebar .nav'))
    navElement.classList.toggle('active', navElement.dataset.id === moduleId);
  currentModuleId !== moduleId && (flushUsage(false), markSeen(moduleId));
  if (currentModuleId && currentModuleId !== moduleId) {
    const previousModule = mountedModules.get(currentModuleId);
    previousModule?.root.classList.remove('active');
    try {
      previousModule?.mod?.hide?.();
    } catch (error) {
      console.error(error);
    }
  }
  const changedModule = currentModuleId !== moduleId;
  currentModuleId = moduleId;
  changedModule &&
    ((usageSince = Date.now()),
    api
      .post('/usage/module', {
        id: moduleId,
        ms: 0,
        opened: true,
      })
      .catch(() => {}));
  try {
    localStorage.setItem('last-module', moduleId);
  } catch {}
  let mountedModule = mountedModules.get(moduleId);
  mountedModule?.failed &&
    (mountedModule.root.remove(), mountedModules.delete(moduleId), (mountedModule = null));
  if (!mountedModule) {
    const moduleRoot = h('section', {
      class: ['module', moduleInfo.full && 'full'],
      dataset: {
        module: moduleId,
      },
    });
    document.getElementById('content').appendChild(moduleRoot);
    mountedModule = {
      root: moduleRoot,
      mod: null,
    };
    mountedModules.set(moduleId, mountedModule);
    moduleRoot.classList.add('active');
    if (!supported(moduleInfo))
      return (
        moduleRoot.appendChild(
          h(
            'div',
            {
              class: 'empty',
            },
            icon(moduleInfo.icon || 'monitor'),
            h('b', '«' + moduleInfo.title + '» пока работает только в Windows'),
            moduleInfo.osNote
              ? h(
                  'div',
                  {
                    class: 'muted',
                    style: {
                      maxWidth: '520px',
                      textAlign: 'center',
                    },
                  },
                  moduleInfo.osNote
                )
              : null
          )
        ),
        (mountedModule.mod = null),
        true
      );
    moduleRoot.appendChild(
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
      const module = (await import('./modules/' + moduleId + '.js')).default;
      mountedModule.mod = module;
      moduleRoot.replaceChildren();
      await module.mount(moduleRoot, {
        navigate: navigate,
        params: params,
        meta: moduleInfo,
      });
    } catch (error) {
      console.error(error);
      clear(
        moduleRoot,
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
              class: 'mono small',
            },
            String(error?.stack || error)
          )
        )
      );
      mountedModule.failed = true;
      mountedModule.mod = null;
      return false;
    }
  } else mountedModule.root.classList.add('active');
  try {
    mountedModule.mod?.show?.(params);
  } catch (error) {
    console.error(error);
  }
  return true;
}
let quickOpen = null;
function openQuick() {
  if (quickOpen?.isConnected) {
    const x = quickOpen.querySelector('input');
    x?.focus();
    x?.select();
    return;
  }
  const o = h('input', {
      class: 'input lg',
      placeholder: 'Команда, модуль или выражение… (timer 10m, calc 2^10, ai вопрос)',
    }),
    l = h('div', {
      class: 'list',
      style: {
        maxHeight: '50vh',
        overflow: 'auto',
      },
    });
  let D = [],
    W = 0,
    J = 0;
  const z = {
      nav: async (X, F) => {
        const U = await navigate(X, F);
        g.close();
        if (U === false)
          toast(
            'Не удалось открыть',
            'Модуль не загрузился — смотрите подробности на его странице',
            'error'
          );
      },
      ai: (X) => {
        g.close();
        navigate('ai', {
          ask: X,
        });
      },
      close: () => g.close(),
    },
    P = () =>
      clear(
        l,
        D.map((X, F) =>
          h(
            'div',
            {
              class: ['item', F === W && 'active'],
              onClick: () => S(X),
              onMouseenter: () => {
                W = F;
                P();
              },
            },
            icon(X.icon || 'chevron-right'),
            h(
              'div',
              {
                class: 'grow',
              },
              h(
                'div',
                {
                  class: 'ellipsis',
                },
                X.title
              ),
              X.sub
                ? h(
                    'div',
                    {
                      class: 'small muted ellipsis',
                    },
                    X.sub
                  )
                : null
            ),
            X.hint
              ? h(
                  'span',
                  {
                    class: 'meta',
                  },
                  X.hint
                )
              : null
          )
        )
      ),
    n = async () => {
      const X = ++J,
        F = await suggest(o.value, z).catch((error) => [
          {
            icon: 'alert-triangle',
            title: 'Ошибка',
            sub: error.message,
          },
        ]);
      if (X !== J) return;
      D = F;
      W = 0;
      P();
    },
    S = async (X) => {
      if (X.fill) {
        o.value = X.fill;
        o.focus();
        n();
        return;
      }
      if (X.copy) {
        await copy(X.copy);
        g.close();
        return;
      }
      if (!X.run) return;
      try {
        const F = await X.run();
        if (typeof F === 'string') toast(F, '', 'success');
        if (!X.keep) g.close();
      } catch (error) {
        toast('Ошибка', error.message, 'error');
      }
    };
  let j;
  o.addEventListener('input', () => {
    clearTimeout(j);
    j = setTimeout(n, 140);
  });
  o.addEventListener('keydown', (event) => {
    event.key === 'ArrowDown' && ((W = Math.min(D.length - 1, W + 1)), P(), event.preventDefault());
    event.key === 'ArrowUp' && ((W = Math.max(0, W - 1)), P(), event.preventDefault());
    if (event.key === 'Enter' && D[W]) S(D[W]);
  });
  const g = modal({
    title: 'Быстрые команды',
    icon: 'command',
    body: h(
      'div',
      {
        class: 'col',
      },
      o,
      l
    ),
    wide: true,
    onClose: () => {
      quickOpen = null;
    },
  });
  quickOpen = g.el;
  n();
}
function titleStatus() {
  const titleStatusElement = document.getElementById('title-status');
  let l = false,
    D = null;
  const W = h(
      'button',
      {
        class: 'btn sm icon ghost',
        title: 'Справка, тур, что нового, сообщить о проблеме',
        dataset: {
          tour: 'help',
        },
        onClick: helpMenu,
      },
      icon('circle-help')
    ),
    J = () =>
      clear(
        titleStatusElement,
        W,
        l
          ? h(
              'button',
              {
                class: 'btn sm active',
                title: 'Режим «Не спать» включён',
                onClick: () => navigate('awake'),
              },
              icon('coffee'),
              'Не спать'
            )
          : null,
        D
          ? h(
              'button',
              {
                class: 'btn sm',
                title: 'Активное рабочее пространство',
                onClick: () => navigate('workspaces'),
              },
              icon('layout-grid'),
              D
            )
          : null
      );
  api
    .get('/awake')
    .then((P) => {
      l = P.enabled;
      J();
    })
    .catch(() => {});
  api.on('awake.changed', (P) => {
    l = P.enabled;
    J();
  });
  const z = async () => {
    try {
      const workspacesData = await api.get('/workspaces');
      D = workspacesData.items.find((n) => n.id === workspacesData.state.active)?.name || null;
      J();
    } catch {}
  };
  z();
  api.on('workspace.changed', z);
}
async function main() {
  await initApi();
  const o = await settings.load();
  initTheme('main');
  settings.onChange(() => buildSidebar());
  try {
    if (localStorage.getItem('sidebar-collapsed'))
      document.getElementById('body').classList.add('collapsed');
  } catch {}
  buildSidebar();
  const quickSearchElement = document.getElementById('quick-search');
  clear(
    quickSearchElement,
    icon('search', 15),
    h('span', 'Поиск модулей и команд'),
    h(
      'span',
      {
        class: 'kbd',
      },
      hotkeyLabel(settings.get().localHotkeys?.quick ?? 'Ctrl+K')
    )
  );
  quickSearchElement.addEventListener('click', openQuick);
  titleStatus();
  initStreamer();
  window.omni.on('navigate', (n, S) => navigate(n, S));
  document.addEventListener('keydown', (event) => {
    if (!(event.ctrlKey || event.metaKey) || event.altKey) return;
    const S =
      event.code === 'Equal' || event.code === 'NumpadAdd' || event.key === '+'
        ? 1
        : event.code === 'Minus' || event.code === 'NumpadSubtract'
          ? -1
          : (event.code === 'Digit0' || event.code === 'Numpad0') && !event.shiftKey
            ? 0
            : null;
    if (S === null) return;
    event.preventDefault();
    D(S);
  });
  window.omni.on('zoom:step', (n) => D(n));
  function D(n) {
    const S = currentScale(),
      j =
        n === 0
          ? defaultScale()
          : n > 0
            ? (SCALE_STEPS.find((g) => g > S + 0.001) ?? 1.5)
            : ([...SCALE_STEPS].reverse().find((g) => g < S - 0.001) ?? 0.7);
    setSessionScale(j);
    toast(
      'Масштаб ' + Math.round(j * 100) + '%',
      n === 0
        ? 'Вернули масштаб по умолчанию'
        : 'По умолчанию — ' + Math.round(defaultScale() * 100) + '% (Настройки → Масштаб)',
      'info',
      null,
      1600
    );
  }
  api.on('notify', (n) => {
    if (!document.hasFocus()) return;
    if (n.extra?.im) return W(n);
    toast(n.title, n.body, n.kind || 'info', n.module ? () => navigate(n.module) : null);
  });
  function W(n) {
    const S = n.extra || {};
    if (S.inApp === false || window.__omniImChat === S.chat) return;
    const toastsElement = document.getElementById('toasts');
    if (!toastsElement) return;
    const g = [
        '#7c5cff',
        '#3b82f6',
        '#22c55e',
        '#f59e0b',
        '#ef4444',
        '#06b6d4',
        '#ec4899',
        '#a855f7',
        '#14b8a6',
        '#f97316',
      ],
      m = S.seed || S.name || '',
      X = (S.name || '')
        .trim()
        .split(/\s+/)
        .slice(0, 2)
        .map((f) => f[0])
        .join('')
        .toUpperCase(),
      F = S.avatar
        ? h('img', {
            class: 'im-toast-ava',
            src: S.avatar,
            alt: '',
          })
        : h(
            'div',
            {
              class: 'im-toast-ava',
              style: {
                background: g[[...m].reduce((f, i) => (f * 31 + i.charCodeAt(0)) >>> 0, 7) % g.length],
              },
            },
            X || icon('message-circle-more', 18)
          ),
      imToastElement = h(
        'div',
        {
          class: 'toast im-toast',
        },
        F,
        h(
          'div',
          {
            class: 'grow',
            style: {
              minWidth: 0,
            },
          },
          h(
            'b',
            S.name || n.title || 'Мессенджер',
            S.group
              ? h(
                  'span',
                  {
                    class: 'im-toast-group',
                  },
                  ' · ' + S.group
                )
              : null
          ),
          n.body
            ? h(
                'div',
                {
                  class: 'tb im-toast-text',
                },
                n.body
              )
            : null
        )
      );
    imToastElement.addEventListener('click', () => {
      imToastElement.remove();
      navigate(
        'messenger',
        S.chat
          ? {
              chat: S.chat,
            }
          : {}
      );
    });
    toastsElement.appendChild(imToastElement);
    while (toastsElement.children.length > 3) toastsElement.firstChild.remove();
    setTimeout(() => imToastElement.remove(), 6000);
  }
  document.addEventListener('keydown', (event) => {
    const S = settings.get().localHotkeys || {};
    matchHotkey(event, S.quick ?? 'Ctrl+K') && (event.preventDefault(), openQuick());
    matchHotkey(event, S.sidebar ?? 'Ctrl+B') &&
      !event.target.closest('.monaco-editor, textarea, input') &&
      (event.preventDefault(), toggleSidebar());
  });
  document.addEventListener('dragover', (event) => event.preventDefault());
  document.addEventListener('drop', (event) => {
    event.preventDefault();
    const S = event.dataTransfer?.files?.[0];
    if (S)
      navigate('viewer', {
        path: window.omni.pathForFile(S),
      });
  });
  let J = false;
  try {
    J = !localStorage.getItem('last-module') && !localStorage.getItem('whatsnew-seen');
  } catch {}
  try {
    const n = await import('./whatsnew.js');
    newModules = n
      .newModuleIds()
      .filter((S) => {
        try {
          return !localStorage.getItem('seen-new-' + S);
        } catch {
          return true;
        }
      })
      .reduce((S, j) => S.add(j), new Set());
    sidebarKey = '';
    buildSidebar();
    setTimeout(
      () =>
        n
          .afterStart({
            navigate: navigate,
            firstRun: J,
          })
          .catch((error) => console.error(error)),
      1200
    );
  } catch (error) {
    console.error(error);
  }
  const z = await window.omni.invoke('app:pendingFile');
  let P = 'dashboard';
  try {
    P = localStorage.getItem('last-module') || 'dashboard';
  } catch {}
  if (z)
    navigate('viewer', {
      path: z,
    });
  else
    navigate(
      byId[P] && !byId[P].unavailable && settings.get().windows?.[P] !== 'window' ? P : 'dashboard',
      {
        restore: true,
      }
    );
}
main().catch((error) => {
  console.error(error);
  document.body.append(
    h(
      'div',
      {
        class: 'empty',
        style: {
          position: 'fixed',
          inset: 0,
          background: 'var(--bg)',
        },
      },
      h('b', 'Не удалось подключиться к бэкенду'),
      String(error)
    )
  );
});
