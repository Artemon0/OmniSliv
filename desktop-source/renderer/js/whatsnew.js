import { api } from './api.js';
import { h, icon, btn, modal } from './ui.js';
import { byId } from './registry.js';
import { CHANGES, TYPE, cmpVersion } from './docs/changes.js';
const SEEN = 'whatsnew-seen';
export function newModuleIds() {
  return (CHANGES[0]?.items || []).filter((o) => o.newModule && o.module).map((o) => o.module);
}
async function appVersion() {
  try {
    return (await window.omni.invoke('app:info'))?.version || CHANGES[0].version;
  } catch {
    return CHANGES[0].version;
  }
}
export async function afterStart({ navigate: navigate, firstRun = false }) {
  const l = await appVersion();
  let D = null;
  try {
    D = localStorage.getItem(SEEN);
  } catch {}
  try {
    localStorage.setItem(SEEN, l);
  } catch {}
  if (firstRun) {
    if (await offerCloudRestore()) return;
    const { startTour: startTour } = await import('./tour.js');
    return startTour('intro', {
      navigate: navigate,
      first: true,
    });
  }
  if (!D || cmpVersion(l, D) > 0)
    return showWhatsNew({
      navigate: navigate,
      since: D,
    });
}
async function offerCloudRestore() {
  let o = [];
  try {
    o = (await api.get('/cloud')).items || [];
  } catch {
    return false;
  }
  if (!o.length) return false;
  const l = o[0],
    D = new Date(l.created).toLocaleString('ru-RU', {
      dateStyle: 'long',
      timeStyle: 'short',
    });
  return new Promise((W) => {
    modal({
      title: 'Найдена облачная копия',
      icon: 'cloud-download',
      key: 'cloud-offer',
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
          'По вашему ключу OmniDesk есть копия настроек и данных от ' +
            D +
            ' (' +
            (l.device || 'другой компьютер') +
            ').'
        ),
        h(
          'div',
          {
            class: 'small muted',
          },
          'Восстановить её здесь? Настройки, заметки и данные модулей станут как там, OmniDesk перезапустится. Позже это можно сделать в «Настройки → Облачная копия».'
        )
      ),
      actions: [
        {
          label: 'Не сейчас',
          onClick: () => W(true),
        },
        {
          label: 'Восстановить',
          primary: true,
          icon: 'rotate-ccw',
          onClick: async () => {
            await api.post('/cloud/restore', {
              id: l.id,
            });
            W(true);
            setTimeout(() => window.omni.invoke('app:relaunch'), 800);
          },
        },
      ],
      onClose: () => W(true),
    });
  });
}
export async function showWhatsNew({ navigate: navigate, since = null, all = false } = {}) {
  const l = await appVersion();
  let D = CHANGES.filter((x) => cmpVersion(x.version, l) <= 0 || all);
  if (!all) D = D.filter((x) => (since ? cmpVersion(x.version, since) > 0 : x === D[0]));
  if (!D.length) D = CHANGES.slice(0, 1);
  let W = {};
  try {
    W = (await api.get('/usage/modules')).modules || {};
  } catch {}
  const J = (x) =>
      (x.module && W[x.module]?.ms ? -Math.log10(W[x.module].ms + 10) : 0) +
      ({
        new: 0,
        better: 0.1,
        fix: 0.2,
      }[x.type] || 0),
    { hasTour: hasTour, startTour: startTour } = await import('./tour.js'),
    n = (x, X) => {
      const [F, U, f] = TYPE[x.type] || TYPE.new,
        s = x.module && W[x.module]?.ms > 60000;
      return h(
        'div',
        {
          class: 'wn-item',
        },
        h(
          'div',
          {
            class: 'wn-ic',
            style: {
              color: f,
            },
          },
          icon(U, 18)
        ),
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
              class: 'row wrap',
              style: {
                gap: '6px',
                alignItems: 'center',
              },
            },
            h('b', x.title),
            h(
              'span',
              {
                class: 'badge',
                style: {
                  color: f,
                  borderColor: f,
                },
              },
              F
            ),
            s
              ? h(
                  'span',
                  {
                    class: 'badge',
                    title: 'Вы пользуетесь этим модулем',
                  },
                  '★ ваш модуль'
                )
              : null
          ),
          h(
            'div',
            {
              class: 'small muted',
              style: {
                marginTop: '2px',
              },
            },
            x.text
          ),
          x.module || (x.tour && hasTour(x.tour))
            ? h(
                'div',
                {
                  class: 'row',
                  style: {
                    gap: '6px',
                    marginTop: '6px',
                  },
                },
                x.module && byId[x.module]
                  ? btn('Открыть «' + byId[x.module].title + '»', {
                      cls: 'sm',
                      icon: 'arrow-right',
                      onClick: () => {
                        X();
                        navigate(x.module, x.params || {});
                      },
                    })
                  : null,
                x.tour && hasTour(x.tour)
                  ? btn('Показать', {
                      cls: 'sm primary',
                      icon: 'play',
                      onClick: () => {
                        X();
                        startTour(x.tour, {
                          navigate: navigate,
                        });
                      },
                    })
                  : null
              )
            : null
        )
      );
    };
  let S;
  const j = () => S?.close(),
    g = h(
      'div',
      {
        class: 'col wn',
        style: {
          gap: '16px',
          width: 'min(720px, 86vw)',
          maxHeight: '68vh',
          overflow: 'auto',
          paddingRight: '4px',
        },
      },
      D.map((x) =>
        h(
          'div',
          {
            class: 'col',
            style: {
              gap: '8px',
            },
          },
          h(
            'div',
            {
              class: 'row',
              style: {
                gap: '8px',
                alignItems: 'baseline',
              },
            },
            h(
              'h3',
              {
                style: {
                  margin: 0,
                },
              },
              'Версия ' + x.version
            ),
            h(
              'span',
              {
                class: 'tiny muted',
              },
              new Date(x.date).toLocaleDateString('ru-RU', {
                dateStyle: 'long',
              })
            )
          ),
          [...x.items].sort((left, right) => J(left) - J(right)).map((X) => n(X, j))
        )
      )
    );
  S = modal({
    title: all ? 'История изменений OmniDesk' : 'Что нового в OmniDesk ' + l,
    icon: 'sparkles',
    body: g,
    wide: true,
    key: 'whatsnew',
    actions: [
      {
        label: 'Тур по OmniDesk',
        icon: 'map',
        onClick: () => {
          j();
          startTour('intro', {
            navigate: navigate,
          });
        },
      },
      {
        label: 'Понятно',
        primary: true,
      },
    ],
  });
}
