import { h, clear, icon, btn, input, renderMd, empty } from '../ui.js';
import { MODULES, byId } from '../registry.js';
import { GUIDES } from '../docs/guides.js';
import { DOCS_A } from '../docs/modules-a.js';
import { DOCS_B } from '../docs/modules-b.js';
import { DOCS_C } from '../docs/modules-c.js';
import { CHANGES, TYPE } from '../docs/changes.js';
import { api } from '../api.js';
const DOCS = {
    ...DOCS_A,
    ...DOCS_B,
    ...DOCS_C,
  },
  DIAG_FOR = {
    audio: ['vbcable', 'mic', 'whisper', 'cpu', 'gpu'],
    ai: ['internet', 'ollama', 'gpu', 'ram'],
    localai: ['ollama', 'gpu', 'ram', 'disk', 'cpu', 'proxy'],
    settings: ['hotkeys', 'license', 'region'],
    keys: ['hotkeys'],
    messenger: ['server', 'internet'],
    downloader: ['internet', 'disk', 'proxy'],
    linkview: ['internet'],
    pcbuilder: ['internet', 'region'],
    giveaways: ['internet', 'region'],
    weather: ['internet'],
    translator: ['internet'],
    recorder: ['disk', 'gpu', 'cpu'],
    booster: ['internet'],
    system: ['cpu', 'ram', 'gpu', 'disk'],
    maintenance: ['disk', 'windows'],
    support: ['server', 'internet'],
    space: ['disk'],
    scanner: ['disk'],
    imaging: ['disk', 'internet'],
    tablet: ['windows'],
    phonecam: ['windows'],
    remote: ['windows'],
  };
let diagCache = null;
const diag = () => (diagCache ??= api.get('/support/diag').catch(() => null));
function changesMd() {
  return CHANGES.map(
    (o) =>
      '## Версия ' +
      o.version +
      ' · ' +
      new Date(o.date).toLocaleDateString('ru-RU', {
        dateStyle: 'long',
      }) +
      '\n' +
      o.items
        .map((l) => '- **' + (TYPE[l.type]?.[0] || '') + ': ' + l.title + '** — ' + l.text)
        .join('\n')
  ).join('\n\n');
}
function problemsMd() {
  const o = [];
  for (const l of MODULES) {
    const D = DOCS[l.id],
      W = D?.indexOf('### Частые проблемы');
    if (!D || W < 0) continue;
    const J = D.slice(W + '### Частые проблемы'.length),
      z = J.search(/\n### /);
    o.push('## ' + l.title + '\n' + (z >= 0 ? J.slice(0, z) : J).trim());
  }
  return (
    'Решения частых проблем, собранные со страниц модулей. Не нашли своё — «Поддержка → Проверка ПК», а затем «Сообщить о проблеме».\n\n' +
    o.join('\n\n')
  );
}
const GROUP_ORDER = [
    null,
    'Файлы',
    'Продуктивность',
    'Разработка',
    'Интернет',
    'Система',
    'Утилиты',
    '$bottom',
  ],
  GROUP_TITLE = {
    null: 'Главное',
    $bottom: 'Оформление и настройки',
  };
export default {
  async mount(root, { navigate: navigate, params: params }) {
    let W = params?.topic || localStorage.getItem('docs-topic') || 'start',
      J = '';
    const dcNavElement = h('div', {
        class: 'dc-nav',
      }),
      dcPageElement = h('div', {
        class: 'dc-page',
      }),
      n = input({
        placeholder: 'Поиск по справке',
        onInput: (F) => {
          J = F.trim().toLowerCase();
          g();
        },
      });
    clear(
      root,
      h(
        'div',
        {
          class: 'dc',
        },
        h(
          'div',
          {
            class: 'dc-side',
          },
          h(
            'div',
            {
              class: 'search-box',
              style: {
                margin: '12px',
              },
            },
            icon('search'),
            n
          ),
          dcNavElement
        ),
        dcPageElement
      )
    );
    const S = () => [
        ...GUIDES.map((F) => ({
          id: F.id,
          title: F.title,
          icon: F.icon,
          md: F.md,
          group: 'Справка',
          guide: true,
        })),
        {
          id: 'problems',
          title: 'Частые проблемы',
          icon: 'wrench',
          md: problemsMd(),
          group: 'Справка',
          guide: true,
          keywords: 'не работает ошибка проблема помощь решение',
        },
        {
          id: 'changes',
          title: 'История версий',
          icon: 'sparkles',
          md: changesMd(),
          group: 'Справка',
          guide: true,
          keywords: 'что нового обновление версия изменения',
        },
        ...MODULES.filter((F) => DOCS[F.id]).map((F) => ({
          id: F.id,
          title: F.title,
          icon: F.icon,
          md: DOCS[F.id],
          group: F.group,
          keywords: F.keywords,
        })),
      ],
      j = (F) => !J || (F.title + ' ' + (F.keywords || '') + ' ' + F.md).toLowerCase().includes(J);
    function g() {
      const F = S().filter(j),
        U = [
          ['Справка', F.filter((f) => f.guide)],
          ...GROUP_ORDER.map((f) => [GROUP_TITLE[f] ?? f, F.filter((i) => !i.guide && i.group === f)]),
        ].filter(([, f]) => f.length);
      clear(
        dcNavElement,
        U.length
          ? U.map(([f, i]) =>
              h(
                'div',
                {
                  class: 'dc-group',
                },
                h(
                  'div',
                  {
                    class: 'dc-gtitle',
                  },
                  f
                ),
                i.map((s) =>
                  h(
                    'div',
                    {
                      class: ['dc-item', s.id === W && 'active'],
                      onClick: () => m(s.id),
                    },
                    icon(s.icon, 15),
                    h(
                      'span',
                      {
                        class: 'ellipsis',
                      },
                      s.title
                    )
                  )
                )
              )
            )
          : h(
              'div',
              {
                class: 'small muted',
                style: {
                  padding: '12px',
                },
              },
              'Ничего не найдено'
            )
      );
    }
    function m(F) {
      const U = S().find((u) => u.id === F) || S()[0];
      W = U.id;
      try {
        localStorage.setItem('docs-topic', U.id);
      } catch {}
      const dcMdElement = h('div', {
        class: 'md dc-md',
      });
      renderMd(dcMdElement, U.md);
      if (J) {
        for (const element of dcMdElement.querySelectorAll('p, li, td'))
          if (element.textContent.toLowerCase().includes(J)) element.classList.add('dc-hit');
      }
      const i = byId[U.id],
        s = h('div'),
        M = CHANGES.flatMap((y) =>
          y.items
            .filter((H) => H.module === U.id)
            .map((H) => ({
              ...H,
              version: y.version,
            }))
        ),
        I = i
          ? MODULES.filter((y) => y.group === i.group && y.id !== i.id && DOCS[y.id]).slice(0, 8)
          : [];
      clear(
        dcPageElement,
        h(
          'div',
          {
            class: 'row dc-head',
            style: {
              flexWrap: 'wrap',
              gap: '8px',
            },
          },
          h(
            'div',
            {
              class: 'dc-ico',
            },
            icon(U.icon, 22)
          ),
          h(
            'h2',
            {
              class: 'grow',
            },
            U.title
          ),
          i && X(i.id)
            ? btn('Тур', {
                icon: 'route',
                onClick: () => X(i.id)(),
              })
            : null,
          i
            ? btn('Сообщить о проблеме', {
                icon: 'life-buoy',
                onClick: async () =>
                  (await import('../support.js')).openReport({
                    module: i.title,
                  }),
              })
            : null,
          i
            ? btn('Открыть модуль', {
                icon: 'arrow-right',
                cls: 'primary',
                onClick: () => navigate(i.id),
              })
            : null,
          U.id === 'changes'
            ? btn('Окно «Что нового»', {
                icon: 'sparkles',
                cls: 'primary',
                onClick: async () =>
                  (await import('../whatsnew.js')).showWhatsNew({
                    navigate: navigate,
                    all: true,
                  }),
              })
            : null
        ),
        s,
        dcMdElement,
        M.length
          ? h(
              'div',
              {
                class: 'card col dc-extra',
              },
              h(
                'h3',
                {
                  style: {
                    margin: 0,
                  },
                },
                'Изменения в этом модуле'
              ),
              M.map((y) =>
                h(
                  'div',
                  {
                    class: 'small',
                  },
                  h(
                    'span',
                    {
                      class: 'badge',
                    },
                    y.version
                  ),
                  ' ',
                  h('b', (TYPE[y.type]?.[0] || '') + ': ' + y.title),
                  ' — ',
                  y.text
                )
              )
            )
          : null,
        I.length
          ? h(
              'div',
              {
                class: 'card col dc-extra',
              },
              h(
                'h3',
                {
                  style: {
                    margin: 0,
                  },
                },
                'Похожие разделы'
              ),
              h(
                'div',
                {
                  class: 'row wrap',
                  style: {
                    gap: '6px',
                  },
                },
                I.map((y) =>
                  btn(y.title, {
                    cls: 'sm',
                    icon: y.icon,
                    onClick: () => m(y.id),
                  })
                )
              )
            )
          : null
      );
      if (i && DIAG_FOR[i.id]) {
        const y = DIAG_FOR[i.id];
        diag().then((H) => {
          if (!H || W !== U.id) return;
          const c = y.map((r) => H.checks.find((K) => K.id === r)).filter(Boolean);
          if (!c.length) return;
          const Q = {
            ok: ['check-circle-2', 'var(--success, #22c55e)'],
            warn: ['alert-triangle', 'var(--warning, #f59e0b)'],
            fail: ['x-circle', 'var(--danger, #ef4444)'],
            info: ['info', 'var(--text-dim)'],
          };
          clear(
            s,
            h(
              'div',
              {
                class: 'card col dc-extra',
                style: {
                  gap: '4px',
                },
              },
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
                  'На вашем ПК'
                ),
                btn('Вся проверка', {
                  cls: 'sm ghost',
                  onClick: () =>
                    navigate('support', {
                      tab: 'check',
                    }),
                })
              ),
              c.map((r) =>
                h(
                  'div',
                  {
                    class: 'row small',
                    style: {
                      gap: '8px',
                      alignItems: 'flex-start',
                    },
                  },
                  h(
                    'span',
                    {
                      style: {
                        color: Q[r.status]?.[1],
                        flex: 'none',
                      },
                    },
                    icon(Q[r.status]?.[0], 15)
                  ),
                  h(
                    'div',
                    {
                      class: 'grow',
                    },
                    h('b', r.title),
                    ' — ',
                    r.value,
                    r.hint && r.status !== 'ok'
                      ? h(
                          'div',
                          {
                            class: 'tiny muted',
                          },
                          r.hint
                        )
                      : null
                  ),
                  r.module && r.status !== 'ok' && r.module !== i.id
                    ? btn(r.fixLabel || 'Открыть', {
                        cls: 'sm',
                        onClick: () => navigate(r.module),
                      })
                    : null
                )
              )
            )
          );
        });
      }
      dcPageElement.scrollTop = 0;
      g();
    }
    let x = null;
    import('../tour.js')
      .then((F) => {
        x = F;
        if (byId[W]) m(W);
      })
      .catch(() => {});
    const X = (F) =>
      x?.hasTour(F)
        ? () =>
            x.startTour(F, {
              navigate: navigate,
            })
        : null;
    g();
    m(W);
    this.open = m;
  },
  show(params) {
    if (params?.topic) this.open?.(params.topic);
  },
};
