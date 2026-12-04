import { api, settings } from '../api.js';
import {
  h,
  clear,
  icon,
  btn,
  iconBtn,
  renderMd,
  guard,
  toast,
  modal,
  field,
  input,
  select,
  toggle,
  confirmDialog,
  promptDialog,
  relTime,
  time,
  dateTime,
  pickFiles,
  copy,
  ctxMenu,
  escapeHtml,
} from '../ui.js';
const PROVIDERS = {
    openai: {
      label: 'OpenAI (облако)',
      short: 'OpenAI',
      keyUrl: 'https://platform.openai.com/api-keys',
      needsKey: true,
    },
    anthropic: {
      label: 'Anthropic Claude (облако)',
      short: 'Anthropic',
      keyUrl: 'https://console.anthropic.com/settings/keys',
      needsKey: true,
    },
    gemini: {
      label: 'Google Gemini (облако)',
      short: 'Gemini',
      keyUrl: 'https://aistudio.google.com/apikey',
      needsKey: true,
    },
    openrouter: {
      label: 'OpenRouter (сотни моделей)',
      short: 'OpenRouter',
      keyUrl: 'https://openrouter.ai/keys',
      needsKey: true,
      base: 'https://openrouter.ai/api/v1',
    },
    groq: {
      label: 'Groq (облако)',
      short: 'Groq',
      keyUrl: 'https://console.groq.com/keys',
      needsKey: true,
      base: 'https://api.groq.com/openai/v1',
    },
    deepseek: {
      label: 'DeepSeek (облако)',
      short: 'DeepSeek',
      keyUrl: 'https://platform.deepseek.com/api_keys',
      needsKey: true,
      base: 'https://api.deepseek.com/v1',
    },
    mistral: {
      label: 'Mistral (облако)',
      short: 'Mistral',
      keyUrl: 'https://console.mistral.ai/api-keys',
      needsKey: true,
      base: 'https://api.mistral.ai/v1',
    },
    ollama: {
      label: 'Ollama (локально)',
      short: 'Ollama',
      keyUrl: 'https://ollama.com/download',
      needsKey: false,
    },
    custom: {
      label: 'OpenAI-совместимый (LM Studio, vLLM, свой сервер…)',
      short: 'OpenAI-совм.',
      keyUrl: '',
      needsKey: false,
    },
  },
  STRATEGIES = {
    failover: {
      label: 'По порядку: первый рабочий ключ',
      hint: 'Всегда начинает с первого ключа в списке, следующий берётся только при ошибке. Удобно, когда есть основной ключ и запасные.',
    },
    roundrobin: {
      label: 'По кругу (round-robin)',
      hint: 'Каждый новый запрос начинается со следующего ключа, нагрузка делится поровну. Помогает не упираться в лимиты бесплатных ключей.',
    },
    leastused: {
      label: 'Наименее использованный',
      hint: 'Первым берётся ключ с наименьшим числом запросов. Хорошо работает, если ключи добавлялись в разное время.',
    },
  },
  chainLabel = (o) =>
    o
      .map((l) => '' + (PROVIDERS[l.provider]?.short || l.provider) + (l.model ? ' · ' + l.model : ''))
      .join(' → ');
export default {
  async mount(root, l = {}) {
    let D = [],
      W = null,
      J = null;
    const z = [],
      aiListElement = h('div', {
        class: 'list ai-list',
      }),
      aiMsgsElement = h('div', {
        class: 'ai-msgs',
      }),
      aiInputElement = h('textarea', {
        class: 'ai-input',
        rows: 1,
        placeholder: 'Напишите сообщение…',
      }),
      aiAttachElement = h('div', {
        class: 'row wrap ai-attach',
      }),
      g = btn('', {
        icon: 'send-horizontal',
        cls: 'primary icon',
        title: 'Отправить',
        onClick: () => K(),
      }),
      m = h('div', {
        class: 'row',
      });
    clear(
      root,
      h(
        'div',
        {
          class: 'ai',
        },
        h(
          'div',
          {
            class: 'ai-side',
          },
          h(
            'div',
            {
              style: {
                padding: '12px',
              },
            },
            btn('Новый чат', {
              icon: 'plus',
              cls: 'primary',
              onClick: () => u(),
            })
          ),
          aiListElement,
          h(
            'div',
            {
              style: {
                padding: '10px 12px',
                borderTop: '1px solid var(--border)',
              },
            },
            btn('Настройки ИИ', {
              icon: 'settings-2',
              cls: 'ghost',
              onClick: () => f(),
            })
          )
        ),
        h(
          'div',
          {
            class: 'ai-main',
          },
          h(
            'div',
            {
              class: 'toolbar',
            },
            m,
            h('div', {
              class: 'grow',
            }),
            iconBtn(
              'copy',
              'Копировать чат',
              () =>
                W &&
                copy(
                  W.messages
                    .map((A) => (A.role === 'user' ? 'Вы' : 'ИИ') + ': ' + A.content)
                    .join('\n\n')
                )
            ),
            iconBtn('trash-2', 'Удалить чат', () => W && y(W))
          ),
          aiMsgsElement,
          h(
            'div',
            {
              class: 'ai-composer',
            },
            aiAttachElement,
            h(
              'div',
              {
                class: 'ai-box',
              },
              iconBtn('paperclip', 'Прикрепить файл как контекст', () => Q()),
              aiInputElement,
              g
            )
          )
        )
      )
    );
    aiInputElement.addEventListener('input', () => {
      aiInputElement.style.height = 'auto';
      aiInputElement.style.height = Math.min(220, aiInputElement.scrollHeight) + 'px';
    });
    aiInputElement.addEventListener('keydown', (event) => {
      event.key === 'Enter' && !event.shiftKey && (event.preventDefault(), K());
    });
    async function x() {
      const A = settings.get().ai || {},
        v = A.provider || 'openai',
        V = A.providers?.[v]?.model || '';
      clear(
        m,
        select(
          Object.entries(PROVIDERS).map(([a, d]) => [a, d.label]),
          v,
          async (a) => {
            await settings.patch({
              ai: {
                provider: a,
              },
            });
            x();
          }
        ),
        h(
          'span',
          {
            class: 'chip',
            title: 'Сменить модель',
            onClick: () => U(),
          },
          icon('cpu', 13),
          V || (v === 'gemini' ? 'авто (новейшая Flash)' : 'модель не выбрана')
        ),
        X()
      );
    }
    function X() {
      const A = Array.isArray(W?.chain),
        v = A ? W.chain : settings.get().ai?.chain || [];
      return h(
        'span',
        {
          class: ['chip', A && 'active'],
          title: v.length ? 'Если модель не ответит: ' + chainLabel(v) : 'Запасных моделей нет',
          onClick: () => F(),
        },
        icon('git-branch', 13),
        v.length
          ? 'Запасные: ' + v.length + (A ? ' (свои)' : '')
          : A
            ? 'Запасных нет (свои)'
            : 'Запасные: нет'
      );
    }
    function F() {
      if (!W) u();
      let A = Array.isArray(W.chain);
      const v = h('div'),
        V = toggle(A, (C) => {
          A = C;
          d();
        }),
        a = i(A ? W.chain : settings.get().ai?.chain || []),
        d = () =>
          clear(
            v,
            A
              ? a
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
                      class: 'small muted',
                    },
                    'Используется общая цепочка из «Настроек ИИ»:'
                  ),
                  h(
                    'div',
                    {
                      class: 'small',
                    },
                    (settings.get().ai?.chain || []).length
                      ? chainLabel(settings.get().ai.chain)
                      : 'пусто'
                  )
                )
          );
      d();
      modal({
        title: 'Запасные модели для этого чата',
        icon: 'git-branch',
        wide: true,
        body: [
          h(
            'label',
            {
              class: 'row',
              style: {
                gap: '8px',
              },
            },
            V,
            'Своя цепочка для этого чата'
          ),
          h('div', {
            class: 'sep',
          }),
          v,
          h(
            'div',
            {
              class: 'hint',
            },
            'Сначала отвечает выбранная модель, затем по порядку модели из списка, если предыдущая недоступна или все её ключи на паузе.'
          ),
        ],
        actions: [
          {
            label: 'Отмена',
          },
          {
            label: 'Сохранить',
            primary: true,
            onClick: async () => {
              W.chain = A ? a.value() : null;
              if (W.id)
                await api.store.put('chats', {
                  id: W.id,
                  title: W.title,
                  messages: W.messages,
                  chain: W.chain,
                });
              x();
            },
          },
        ],
      });
    }
    async function U() {
      const A = settings.get().ai,
        provider = A.provider,
        V = h(
          'div',
          {
            class: 'list',
            style: {
              maxHeight: '50vh',
              overflow: 'auto',
            },
          },
          h('span', {
            class: 'spinner',
          })
        ),
        a = input({
          placeholder: 'или введите название модели',
          value: A.providers?.[provider]?.model || '',
        }),
        d = modal({
          title: 'Модель',
          icon: 'cpu',
          body: [V, a],
          actions: [
            {
              label: 'Отмена',
            },
            {
              label: 'Выбрать',
              primary: true,
              onClick: () => C(a.value),
            },
          ],
        }),
        C = async (L) => {
          await settings.patch({
            ai: {
              providers: {
                [provider]: {
                  model: L,
                },
              },
            },
          });
          x();
        };
      try {
        const L = await api.get('/ai/models?provider=' + provider),
          w =
            provider === 'gemini'
              ? h(
                  'div',
                  {
                    class: 'item',
                    onClick: async () => {
                      await C('');
                      d.close();
                    },
                  },
                  icon('sparkles'),
                  'Авто — новейшая рабочая Gemini Flash'
                )
              : null;
        clear(
          V,
          w,
          L.length
            ? L.map((R) =>
                h(
                  'div',
                  {
                    class: 'item',
                    onClick: async () => {
                      await C(R);
                      d.close();
                    },
                  },
                  icon('box'),
                  R
                )
              )
            : h(
                'div',
                {
                  class: 'muted small',
                },
                'Список пуст'
              )
        );
      } catch (error) {
        clear(
          V,
          h(
            'div',
            {
              class: 'banner warn',
            },
            icon('alert-triangle'),
            error.message
          )
        );
      }
    }
    async function f() {
      const A = settings.get().ai;
      let provider = A.provider;
      const V = h('div', {
          class: 'col',
        }),
        a = h('textarea', {
          class: 'input',
          rows: 4,
          value: A.systemPrompt || '',
        }),
        d = input({
          type: 'number',
          step: '0.1',
          min: 0,
          max: 2,
          value: A.temperature ?? 0.7,
          style: {
            width: '100px',
          },
        }),
        C = {
          strategy: 'failover',
          cooldownSec: 60,
          quotaCooldownMin: 60,
          firstTokenTimeoutSec: 60,
          ...(A.rotation || {}),
        },
        L = select(
          Object.entries(STRATEGIES).map(([O, p0]) => [O, p0.label]),
          C.strategy,
          () => {
            w.textContent = STRATEGIES[L.value].hint;
          }
        ),
        w = h(
          'div',
          {
            class: 'hint',
          },
          STRATEGIES[C.strategy]?.hint || ''
        ),
        R = (O, p0 = '90px') =>
          input({
            type: 'number',
            min: 1,
            value: O,
            style: {
              width: p0,
            },
          }),
        N = R(C.cooldownSec),
        k = R(C.quotaCooldownMin),
        B = R(C.firstTokenTimeoutSec),
        e = i(A.chain || []),
        b = {},
        T = () => {
          const O = PROVIDERS[provider],
            p0 = A.providers?.[provider] || {},
            p1 = input({
              value: p0.baseUrl || '',
            }),
            p2 = input({
              value: p0.model || '',
            });
          b[provider] ??= p0.keyId ?? '';
          clear(
            V,
            field(
              'Провайдер',
              select(
                Object.entries(PROVIDERS).map(([p3, p4]) => [p3, p4.label]),
                provider,
                (p3) => {
                  provider = p3;
                  T();
                }
              )
            ),
            provider !== 'anthropic' && provider !== 'gemini'
              ? field(
                  'Адрес API',
                  p1,
                  provider === 'ollama'
                    ? 'По умолчанию http://127.0.0.1:11434'
                    : O.base
                      ? 'По умолчанию ' + O.base
                      : 'Например https://api.openai.com/v1 или http://127.0.0.1:1234/v1'
                )
              : null,
            field(
              'Модель',
              p2,
              provider === 'anthropic'
                ? 'По умолчанию claude-opus-5-5'
                : provider === 'gemini'
                  ? 'Оставьте пустым — будет выбрана новейшая рабочая модель Gemini Flash. Или выберите из списка проверенных моделей ниже.'
                  : null
            ),
            provider !== 'ollama'
              ? s(provider, {
                  keyId: b[provider],
                  onKeyId: (p3) => {
                    b[provider] = p3;
                  },
                  onPickModel: (p3) => {
                    p2.value = p3;
                  },
                })
              : null,
            provider === 'ollama'
              ? h(
                  'div',
                  {
                    class: 'banner',
                  },
                  icon('info'),
                  h(
                    'div',
                    {
                      class: 'grow',
                    },
                    'Локальные модели работают без интернета. Скачать модель, подходящую вашему компьютеру, и установить Ollama — в разделе «Локальные нейросети». OmniDesk сам запускает Ollama и берёт скачанную модель, если выбранной нет.'
                  ),
                  btn('Открыть', {
                    cls: 'sm',
                    icon: 'cpu',
                    onClick: () => l.navigate?.('localai'),
                  })
                )
              : null,
            h('div', {
              class: 'sep',
            }),
            h(
              'div',
              {
                class: 'row',
              },
              icon('shuffle'),
              h('b', 'Ротация ключей и запасные модели')
            ),
            field('Порядок выбора ключа', L, w),
            h(
              'div',
              {
                class: 'row wrap',
                style: {
                  gap: '14px',
                },
              },
              field('Пауза после 429, с', N),
              field('Пауза при исчерпанной квоте, мин', k),
              field('Ждать первый токен, с', B)
            ),
            h(
              'div',
              {
                class: 'hint',
              },
              'Ключ с ошибкой 429, исчерпанной квотой или неверный (401/403) ставится на паузу, и запрос сразу уходит на следующий ключ. При 5xx или таймауте на короткую паузу ставится пара «ключ + модель». Если модель недоступна, запрос уходит на следующую модель цепочки. Уже показанный текст не повторяется: после первого токена ответ при сбое начинается заново, и об этом выводится уведомление.'
            ),
            field(
              'Запасные модели (для всех чатов)',
              e,
              'Если выбранная модель не ответила, пробуется следующая по списку, в том числе у другого провайдера. У отдельного чата может быть своя цепочка: кнопка «Запасные» над перепиской.'
            ),
            h('div', {
              class: 'sep',
            }),
            field('Системная инструкция', a),
            provider !== 'anthropic' ? field('Температура', d) : null
          );
          V.save = async () => {
            await settings.patch({
              ai: {
                provider: provider,
                systemPrompt: a.value,
                temperature: +d.value,
                providers: {
                  [provider]: {
                    baseUrl: p1.value || p0.baseUrl,
                    model: p2.value,
                  },
                  ...Object.fromEntries(
                    Object.entries(b).map(([p3, p4]) => [
                      p3,
                      {
                        keyId: p4,
                      },
                    ])
                  ),
                },
                rotation: {
                  strategy: L.value,
                  cooldownSec: +N.value || 60,
                  quotaCooldownMin: +k.value || 60,
                  firstTokenTimeoutSec: +B.value || 60,
                },
                chain: e.value(),
              },
            });
            x();
          };
        };
      T();
      modal({
        title: 'Настройки ИИ',
        icon: 'settings-2',
        wide: true,
        body: V,
        actions: [
          {
            label: 'Отмена',
          },
          {
            label: 'Сохранить',
            primary: true,
            onClick: () => V.save(),
          },
        ],
      });
    }
    function i(A) {
      const v = A.map((L) => ({
          provider: L.provider,
          model: L.model || '',
        })),
        V = h('div', {
          class: 'col',
          style: {
            gap: '6px',
          },
        }),
        a = {},
        d = (L) => {
          const w = 'ai-chain-models-' + Math.random().toString(36).slice(2),
            R = h('datalist', {
              id: w,
            }),
            N = input({
              value: L.model,
              placeholder:
                'модель (пусто — из настроек: ' +
                (settings.get().ai?.providers?.[L.provider]?.model || 'авто') +
                ')',
              list: w,
              style: {
                flex: 1,
              },
            });
          N.addEventListener('input', () => {
            L.model = N.value.trim();
          });
          N.addEventListener(
            'focus',
            async () => {
              a[L.provider] ??= api.get('/ai/models?provider=' + L.provider).catch(() => []);
              clear(
                R,
                (await a[L.provider]).map((k) =>
                  h('option', {
                    value: k,
                  })
                )
              );
            },
            {
              once: true,
            }
          );
          return [N, R];
        },
        C = () =>
          clear(
            V,
            v.length
              ? v.map((L, w) =>
                  h(
                    'div',
                    {
                      class: 'row',
                      style: {
                        gap: '6px',
                      },
                    },
                    h(
                      'span',
                      {
                        class: 'badge',
                        style: {
                          minWidth: '24px',
                          justifyContent: 'center',
                        },
                      },
                      String(w + 1)
                    ),
                    select(
                      Object.entries(PROVIDERS).map(([R, N]) => [R, N.short]),
                      L.provider,
                      (R) => {
                        L.provider = R;
                        L.model = '';
                        C();
                      }
                    ),
                    ...d(L),
                    iconBtn('arrow-up', 'Выше', () => {
                      w > 0 && (([v[w - 1], v[w]] = [v[w], v[w - 1]]), C());
                    }),
                    iconBtn('arrow-down', 'Ниже', () => {
                      w < v.length - 1 && (([v[w + 1], v[w]] = [v[w], v[w + 1]]), C());
                    }),
                    iconBtn('x', 'Убрать', () => {
                      v.splice(w, 1);
                      C();
                    })
                  )
                )
              : h(
                  'div',
                  {
                    class: 'muted small',
                  },
                  'Запасных моделей нет: при сбое перебираются только ключи выбранного провайдера.'
                ),
            h(
              'div',
              {
                class: 'row',
              },
              btn('Добавить модель', {
                icon: 'plus',
                cls: 'sm',
                onClick: () => {
                  v.push({
                    provider: settings.get().ai?.provider || 'openai',
                    model: '',
                  });
                  C();
                },
              })
            )
          );
      C();
      V.value = () =>
        v
          .filter((L) => L.provider)
          .map((L) => ({
            provider: L.provider,
            model: L.model || null,
          }));
      return V;
    }
    function s(A, v) {
      const V = PROVIDERS[A],
        a = A === 'gemini';
      let d = [],
        C = false,
        L = v.keyId || '';
      const w = h('div', {
          class: 'col',
          style: {
            gap: '10px',
          },
        }),
        R = h('textarea', {
          class: 'input',
          rows: 2,
          placeholder: a
            ? 'Вставьте один или несколько ключей (AQ.… или AIza…), каждый с новой строки'
            : 'Вставьте один или несколько ключей, каждый с новой строки',
        }),
        N = input({
          placeholder: 'Подпись (необязательно), например «Рабочий»',
          style: {
            maxWidth: '260px',
          },
        }),
        k = toggle(true),
        B = btn('Добавить', {
          icon: 'plus',
          onClick: () => p3(),
        }),
        e = btn('Проверить все', {
          icon: 'shield-check',
          cls: 'primary',
          onClick: () => p6(),
        }),
        b = h('div', {
          class: 'col',
          style: {
            gap: '8px',
          },
        }),
        T = (po) => {
          if (!po.enabled)
            return h(
              'span',
              {
                class: 'badge',
              },
              icon('pause-circle', 12),
              'выключен'
            );
          if (po.cooldownUntil)
            return h(
              'span',
              {
                class: 'badge warn',
                title: po.lastError || '',
              },
              icon('timer', 12),
              'пауза до ' +
                (po.cooldownUntil - Date.now() > 12 * 3600000
                  ? dateTime(po.cooldownUntil)
                  : time(po.cooldownUntil)) +
                ' · ' +
                po.cooldownReason
            );
          const pl = po.check;
          if (a && pl) {
            if (!pl.ok)
              return h(
                'span',
                {
                  class: 'badge danger',
                },
                icon('x-circle', 12),
                pl.models?.length ? 'нет рабочих моделей' : 'не работает'
              );
            return h(
              'span',
              {
                class: 'badge ok',
              },
              icon('check-circle-2', 12),
              pl.probed
                ? 'работает · ' + pl.working + ' из ' + pl.total + ' моделей'
                : 'работает · ' + pl.total + ' моделей'
            );
          }
          if (po.lastError)
            return h(
              'span',
              {
                class: 'badge danger',
                title: po.lastError,
              },
              icon('x-circle', 12),
              'последний запрос с ошибкой'
            );
          if (po.successes)
            return h(
              'span',
              {
                class: 'badge ok',
              },
              icon('check-circle-2', 12),
              'работает'
            );
          return h(
            'span',
            {
              class: 'badge',
            },
            'не проверен'
          );
        },
        O = (po, pl) => {
          const pD = pl.probed && !po.ok;
          return h(
            'div',
            {
              class: 'item',
              title: pD ? po.error : 'Выбрать эту модель для чата',
              style: {
                padding: '4px 8px',
                cursor: pD ? 'default' : 'pointer',
                opacity: pD ? 0.75 : 1,
                alignItems: 'flex-start',
              },
              onClick: () => {
                !pD &&
                  (v.onPickModel(po.name), toast('Модель выбрана', po.name + ' — нажмите «Сохранить»'));
              },
            },
            icon(!pl.probed ? 'box' : po.ok ? 'check' : 'x', 14),
            h(
              'div',
              {
                style: {
                  minWidth: 0,
                  flex: 1,
                },
              },
              h(
                'div',
                {
                  class: 'row',
                  style: {
                    gap: '6px',
                    flexWrap: 'wrap',
                  },
                },
                h('code', po.name),
                po.displayName && po.displayName !== po.name
                  ? h(
                      'span',
                      {
                        class: 'tiny muted',
                      },
                      po.displayName
                    )
                  : null,
                po.inputTokenLimit
                  ? h(
                      'span',
                      {
                        class: 'tiny muted',
                      },
                      'контекст ' + Math.round(po.inputTokenLimit / 1000) + 'K'
                    )
                  : null
              ),
              pD && po.error
                ? h(
                    'div',
                    {
                      class: 'tiny',
                      style: {
                        color: 'var(--danger)',
                      },
                    },
                    po.error
                  )
                : null
            )
          );
        },
        p0 = (po, pl) => {
          const check = po.check,
            pW = check?.models || [],
            pJ = h(
              'details',
              {
                open: pW.length > 0 && pW.length <= 12,
              },
              h(
                'summary',
                {
                  class: 'small muted',
                  style: {
                    cursor: 'pointer',
                  },
                },
                'Модели для чата (' + pW.length + ')'
              ),
              h(
                'div',
                {
                  class: 'list',
                  style: {
                    maxHeight: '240px',
                    overflow: 'auto',
                    marginTop: '6px',
                  },
                },
                pW.map((pP) => O(pP, check))
              )
            ),
            pz = [
              'запросов ' + po.requests,
              'успешно ' + po.successes,
              'ошибок ' + po.failures,
              po.lastUsedAt ? 'использован ' + relTime(po.lastUsedAt) : 'ещё не использовался',
            ].join(' · ');
          return h(
            'div',
            {
              style: {
                border: '1px solid var(--border)',
                borderRadius: '10px',
                padding: '10px 12px',
                background: 'var(--panel-2)',
                opacity: po.enabled ? 1 : 0.65,
              },
            },
            h(
              'div',
              {
                class: 'row',
                style: {
                  gap: '8px',
                  flexWrap: 'wrap',
                },
              },
              h(
                'span',
                {
                  class: 'badge',
                  title: 'Порядок для стратегии «по порядку»',
                },
                String(pl + 1)
              ),
              icon('key-round', 15),
              h('code', po.masked),
              po.label ? h('b', po.label) : null,
              T(po),
              L === po.id
                ? h(
                    'span',
                    {
                      class: 'badge accent',
                    },
                    'основной'
                  )
                : null,
              h('div', {
                class: 'grow',
              }),
              btn('Проверить', {
                icon: 'refresh-cw',
                cls: 'sm',
                disabled: C,
                onClick: () => p5(po),
              }),
              h(
                'label',
                {
                  class: 'row small',
                  style: {
                    gap: '4px',
                  },
                  title: 'Участвует в ротации',
                },
                toggle(po.enabled, (pP) =>
                  p7(po, {
                    enabled: pP,
                  })
                )
              ),
              po.cooldownUntil || po.lastError
                ? iconBtn('rotate-ccw', 'Снять паузу и ошибку', () => p8(po))
                : null,
              iconBtn('arrow-up', 'Выше (раньше в очереди)', () => p9(pl, -1)),
              iconBtn('arrow-down', 'Ниже', () => p9(pl, 1)),
              iconBtn(
                'star',
                L === po.id
                  ? 'Снять «основной»'
                  : 'Сделать основным: при стратегии «по порядку» всегда первым',
                () => {
                  L = L === po.id ? '' : po.id;
                  v.onKeyId(L);
                  p1();
                }
              ),
              iconBtn('pencil', 'Подпись ключа', () => pE(po)),
              iconBtn('trash-2', 'Удалить ключ', () => pp(po))
            ),
            h(
              'div',
              {
                class: 'tiny muted mt-s',
              },
              pz
            ),
            po.lastError
              ? h(
                  'div',
                  {
                    class: 'tiny mt-s',
                    style: {
                      color: po.cooldownUntil ? 'var(--warn)' : 'var(--danger)',
                    },
                  },
                  'Последняя ошибка' +
                    (po.lastErrorAt ? ' (' + relTime(po.lastErrorAt) + ')' : '') +
                    ': ' +
                    po.lastError
                )
              : null,
            a && check?.error
              ? h(
                  'div',
                  {
                    class: 'banner warn mt-s',
                  },
                  icon('alert-triangle'),
                  h('div', check.error)
                )
              : null,
            a && check
              ? h(
                  'div',
                  {
                    class: 'tiny muted mt-s',
                  },
                  'Проверено ' +
                    relTime(check.checkedAt) +
                    (check.probed ? ', с тестовым запросом к каждой модели' : ', без тестовых запросов')
                )
              : null,
            a && pW.length ? pJ : null
          );
        },
        p1 = () => {
          B.disabled = C;
          e.disabled = C || !d.length;
          clear(
            b,
            d.length
              ? d.map(p0)
              : h(
                  'div',
                  {
                    class: 'muted small',
                  },
                  V.needsKey
                    ? 'Ключей пока нет. Вставьте ключ выше; можно сразу несколько, тогда при лимитах запрос переключится на следующий ключ.'
                    : 'Ключ не обязателен: без ключа запросы идут без авторизации.'
                )
          );
          if (C)
            b.prepend(
              h(
                'div',
                {
                  class: 'row small muted',
                },
                h('span', {
                  class: 'spinner',
                }),
                a ? 'Проверяю ключи и модели…' : 'Проверяю ключ…'
              )
            );
        },
        p2 = async () => {
          d = await api.get('/ai/keys/' + A);
          p1();
        },
        p3 = async () => {
          if (!R.value.trim()) return;
          const po = await guard(() =>
            api.post('/ai/keys/' + A, {
              keys: R.value,
              label: N.value || null,
            })
          );
          if (!po) return;
          const pl = new Set(d.map((pW) => pW.id));
          d = po;
          R.value = '';
          N.value = '';
          const pD = d.filter((pW) => !pl.has(pW.id));
          if (!pD.length) {
            toast('Эти ключи уже добавлены');
            p1();
            return;
          }
          if (a) await p4(pD.length === 1 ? pD[0].id : null);
          else {
            p1();
            for (const pW of pD) await p5(pW, true);
          }
        },
        p4 = async (po) => {
          C = true;
          p1();
          try {
            d = await api.post('/ai/gemini/check', {
              id: po || null,
              probe: k.input.checked,
            });
          } catch (pl) {
            toast('Проверка не удалась', pl.message, 'error');
          } finally {
            C = false;
            p1();
          }
        },
        p5 = async (po, pl) => {
          if (a) return p4(po.id);
          C = true;
          p1();
          try {
            const pD = await api.post('/ai/keys/' + A + '/' + po.id + '/test', {});
            d = pD.keys;
            if (pD.ok) {
              if (!pl)
                toast(
                  'Ключ работает',
                  (po.label || po.masked) +
                    ' · ' +
                    pD.model +
                    (pD.ms != null ? ' · ' + pD.ms + ' мс' : ''),
                  'success'
                );
            } else
              toast(
                'Ключ не прошёл проверку',
                (po.label || po.masked) + ': ' + pD.error,
                'error',
                null,
                8000
              );
          } catch (error) {
            toast('Проверка не удалась', error.message, 'error');
          } finally {
            C = false;
            p1();
          }
        },
        p6 = async () => {
          if (a) return p4(null);
          for (const pl of [...d]) await p5(pl, true);
          const po = d.filter((pD) => pD.lastError && !pD.successes).length;
          toast(
            'Проверка завершена',
            po ? 'С ошибкой: ' + po + ' из ' + d.length : 'Все ключи работают (' + d.length + ')',
            po ? 'warning' : 'success'
          );
        },
        p7 = async (po, pl) => {
          d = await api.patch('/ai/keys/' + A + '/' + po.id, pl);
          p1();
        },
        p8 = async (po) => {
          d = await api.post('/ai/keys/' + A + '/' + po.id + '/reset', {});
          p1();
        },
        p9 = async (po, pl) => {
          const pD = po + pl;
          if (pD < 0 || pD >= d.length) return;
          const pW = d.map((pJ) => pJ.id);
          [pW[po], pW[pD]] = [pW[pD], pW[po]];
          d = await api.post('/ai/keys/' + A + '/order', {
            ids: pW,
          });
          p1();
        },
        pp = async (po) => {
          if (
            !(await confirmDialog(
              'Удалить ключ ' + (po.label ? '«' + po.label + '» ' : '') + po.masked + '?',
              {
                danger: true,
              }
            ))
          )
            return;
          d = await api.del('/ai/keys/' + A + '/' + po.id);
          L === po.id && ((L = ''), v.onKeyId(''));
          p1();
        },
        pE = async (po) => {
          const pl = await promptDialog('Подпись ключа', po.label || '', 'Например «Основной аккаунт»');
          if (pl == null) return;
          await p7(po, {
            label: pl,
          });
        };
      clear(
        w,
        h('div', {
          class: 'sep',
        }),
        h(
          'div',
          {
            class: 'row',
          },
          icon('key-round'),
          h('b', 'Ключи ' + V.short)
        ),
        R,
        h(
          'div',
          {
            class: 'row',
            style: {
              gap: '8px',
              flexWrap: 'wrap',
            },
          },
          N,
          B,
          e,
          h('div', {
            class: 'grow',
          }),
          a
            ? h(
                'label',
                {
                  class: 'row small',
                  style: {
                    gap: '6px',
                  },
                  title:
                    'Отправить каждой модели короткий запрос «Hi», чтобы убедиться в доступе. Тратит по одному запросу квоты на модель.',
                },
                k,
                'Тестовый запрос к каждой модели'
              )
            : null
        ),
        h(
          'div',
          {
            class: 'hint',
          },
          'Ключи хранятся зашифрованными (Windows DPAPI) и передаются только в ' +
            V.short +
            '. В интерфейсе видна только маска. ',
          V.keyUrl
            ? h(
                'a',
                {
                  href: '#',
                  onClick: (po) => {
                    po.preventDefault();
                    window.omni.invoke('shell:external', V.keyUrl);
                  },
                },
                'Получить ключ'
              )
            : null,
          a
            ? '. «Проверить» показывает модели, доступные каждому ключу; чат берёт ключ, которому доступна модель.'
            : '. «Проверить» отправляет модели из настроек короткий запрос (Anthropic: только список моделей).'
        ),
        b
      );
      p1();
      p2().catch((po) =>
        clear(
          b,
          h(
            'div',
            {
              class: 'banner warn',
            },
            icon('alert-triangle'),
            po.message
          )
        )
      );
      return w;
    }
    async function M() {
      D = (await api.store.list('chats')).sort((left, right) => right.updatedAt - left.updatedAt);
      I();
    }
    function I() {
      clear(
        aiListElement,
        D.map((A) =>
          h(
            'div',
            {
              class: ['item', W?.id === A.id && 'active'],
              onClick: () => q(A),
              onContextmenu: (v) =>
                ctxMenu(v, [
                  {
                    label: 'Удалить',
                    icon: 'trash-2',
                    danger: true,
                    onClick: () => y(A),
                  },
                ]),
            },
            icon('message-square'),
            h(
              'div',
              {
                style: {
                  minWidth: 0,
                },
              },
              h(
                'div',
                {
                  class: 'ellipsis',
                },
                A.title || 'Новый чат'
              ),
              h(
                'div',
                {
                  class: 'tiny muted',
                },
                relTime(A.updatedAt)
              )
            )
          )
        )
      );
    }
    function u() {
      W = {
        title: '',
        messages: [],
        chain: null,
      };
      I();
      c();
      x();
      aiInputElement.focus();
    }
    function q(A) {
      if (J) J.abort();
      W = A;
      I();
      c();
      x();
    }
    async function y(A) {
      if (
        !(await confirmDialog('Удалить этот чат?', {
          danger: true,
        }))
      )
        return;
      if (A.id) await api.store.del('chats', A.id);
      D = D.filter((v) => v !== A);
      if (W === A) u();
      I();
    }
    function H(A, v) {
      const aiContentElement = h('div', {
        class: 'ai-content',
      });
      if (A.role === 'user') aiContentElement.innerHTML = escapeHtml(A.content).replace(/\n/g, '<br>');
      else renderMd(aiContentElement, A.content || '…');
      return h(
        'div',
        {
          class: ['ai-msg', A.role],
        },
        h(
          'div',
          {
            class: 'ai-avatar',
          },
          icon(A.role === 'user' ? 'user' : 'bot')
        ),
        h(
          'div',
          {
            class: 'ai-bubble',
          },
          A.actions?.length
            ? h(
                'div',
                {
                  class: 'ai-actions col',
                  style: {
                    gap: '4px',
                    marginBottom: '6px',
                  },
                },
                A.actions.map((d) =>
                  d.confirm
                    ? h(
                        'div',
                        {
                          class: ['banner', d.state === 'wait' ? 'warn' : ''],
                        },
                        icon(
                          d.state === 'yes'
                            ? 'circle-check'
                            : d.state === 'no'
                              ? 'circle-x'
                              : 'shield-question'
                        ),
                        h(
                          'div',
                          {
                            class: 'grow',
                          },
                          h('b', d.title),
                          h(
                            'div',
                            {
                              class: 'small',
                            },
                            d.text
                          )
                        ),
                        d.state === 'wait'
                          ? h(
                              'div',
                              {
                                class: 'row',
                              },
                              btn('Разрешить', {
                                cls: 'sm primary',
                                onClick: () => Y(d, true),
                              }),
                              btn('Отклонить', {
                                cls: 'sm',
                                onClick: () => Y(d, false),
                              })
                            )
                          : h(
                              'span',
                              {
                                class: 'tiny muted',
                              },
                              d.state === 'yes' ? 'разрешено' : 'отклонено'
                            )
                      )
                    : h(
                        'div',
                        {
                          class: 'row tiny',
                          title: d.result || '',
                          style: {
                            gap: '6px',
                            color: d.ok ? 'var(--text-2)' : 'var(--danger)',
                          },
                        },
                        icon(d.ok ? 'wrench' : 'alert-triangle', 12),
                        h('b', d.title),
                        h(
                          'span',
                          {
                            class: 'ellipsis muted',
                          },
                          d.result || ''
                        )
                      )
                )
              )
            : null,
          aiContentElement,
          A.role === 'assistant' && A.content
            ? h(
                'div',
                {
                  class: 'ai-tools',
                },
                btn('', {
                  icon: 'copy',
                  cls: 'sm ghost icon',
                  title: 'Копировать',
                  onClick: () => copy(A.content),
                }),
                v === W.messages.length - 1
                  ? btn('', {
                      icon: 'refresh-cw',
                      cls: 'sm ghost icon',
                      title: 'Перегенерировать',
                      onClick: () => Z(),
                    })
                  : null
              )
            : null,
          A.notices?.length
            ? h(
                'div',
                {
                  class: 'ai-notices',
                },
                A.notices.map((a) =>
                  h(
                    'div',
                    {
                      class: 'tiny',
                      title: a.details || '',
                    },
                    icon(a.restart ? 'rotate-ccw' : 'shuffle', 12),
                    a.text
                  )
                )
              )
            : null,
          A.via
            ? h(
                'div',
                {
                  class: 'ai-via tiny muted',
                  title: A.via.key
                    ? 'Ответил ' + A.via.label + ' · ' + A.via.model + ' · ключ «' + A.via.key + '»'
                    : 'Ответил ' + A.via.label + ' · ' + A.via.model,
                },
                icon('cpu', 12),
                A.via.label + ' · ' + A.via.model,
                A.via.key
                  ? h(
                      'span',
                      {
                        class: 'badge',
                      },
                      icon('key-round', 11),
                      A.via.key
                    )
                  : null
              )
            : null,
          A.error
            ? h(
                'div',
                {
                  class: 'banner warn mt-s',
                },
                icon('alert-triangle'),
                h(
                  'div',
                  A.error,
                  ' ',
                  h(
                    'a',
                    {
                      href: '#',
                      onClick: (event) => {
                        event.preventDefault();
                        f();
                      },
                    },
                    'Открыть настройки'
                  )
                )
              )
            : null
        )
      );
    }
    function c() {
      if (!W?.messages.length) {
        const A = [
          'Объясни, как работает async/await в C#',
          'Напиши регулярку для email',
          'Составь план изучения Rust на месяц',
          'Как отцентрировать div?',
        ];
        return clear(
          aiMsgsElement,
          h(
            'div',
            {
              class: 'empty',
              style: {
                height: '100%',
              },
            },
            icon('bot'),
            h('b', 'Чем помочь?'),
            h(
              'div',
              {
                class: 'small',
              },
              'Облачные модели (OpenAI, Claude, Gemini) или локальные (Ollama, LM Studio). Можно прикрепить файлы как контекст.'
            ),
            h(
              'div',
              {
                class: 'row wrap mt',
                style: {
                  justifyContent: 'center',
                  maxWidth: '640px',
                },
              },
              A.map((v) =>
                h(
                  'span',
                  {
                    class: 'chip',
                    onClick: () => {
                      aiInputElement.value = v;
                      K();
                    },
                  },
                  v
                )
              )
            )
          )
        );
      }
      clear(aiMsgsElement, W.messages.map(H));
      aiMsgsElement.scrollTop = aiMsgsElement.scrollHeight;
    }
    async function Q() {
      const A = await pickFiles({
        multi: true,
        title: 'Файлы для контекста',
      });
      for (const v of A) {
        const V = await guard(() =>
          api.get('/fs/read?path=' + encodeURIComponent(v) + '&max=' + 200 * 1024)
        );
        if (!V) continue;
        if (V.binary) {
          toast('Пропущен бинарный файл', v, 'warning');
          continue;
        }
        z.push({
          name: v.split(/[\\/]/).pop(),
          text: V.text,
          truncated: V.truncated,
        });
      }
      r();
    }
    function r() {
      clear(
        aiAttachElement,
        z.map((A, v) =>
          h(
            'span',
            {
              class: 'chip',
            },
            icon('file-text', 13),
            A.name,
            A.truncated ? ' (обрезан)' : '',
            h(
              'span',
              {
                onClick: () => {
                  z.splice(v, 1);
                  r();
                },
              },
              icon('x', 12)
            )
          )
        )
      );
    }
    async function K(A = aiInputElement.value) {
      if (J) {
        J.abort();
        return;
      }
      A = A.trim();
      if (!A) return;
      if (!W) u();
      let v = A;
      z.length &&
        ((v =
          z.map((V) => 'Файл «' + V.name + '»:\n```\n' + V.text + '\n```').join('\n\n') + '\n\n' + A),
        (z.length = 0),
        r());
      W.messages.push({
        role: 'user',
        content: v,
      });
      if (!W.title) W.title = A.slice(0, 60);
      aiInputElement.value = '';
      aiInputElement.style.height = 'auto';
      await G();
    }
    async function Z() {
      if (W.messages.at(-1)?.role === 'assistant') W.messages.pop();
      await G();
    }
    async function Y(A, v) {
      A.state = v ? 'yes' : 'no';
      c();
      await api
        .post('/ai/confirm', {
          id: A.id,
          ok: v,
        })
        .catch(() => {});
    }
    async function G() {
      const A = {
        role: 'assistant',
        content: '',
      };
      W.messages.push(A);
      c();
      let aiContentElement = aiMsgsElement.lastChild.querySelector('.ai-content');
      const abortController = new AbortController();
      J = abortController;
      clear(g, icon('square'));
      g.title = 'Остановить';
      let a = false;
      const d = () => {
        a = false;
        renderMd(aiContentElement, A.content + ' ▍');
        aiMsgsElement.scrollTop = aiMsgsElement.scrollHeight;
      };
      try {
        const L = {
          messages: W.messages
            .slice(0, -1)
            .filter((w) => !w.error)
            .map((w) => ({
              role: w.role,
              content: w.content,
            })),
          restart: true,
          tools: true,
        };
        if (Array.isArray(W.chain)) L.chain = W.chain;
        await api.stream(
          '/ai/chat',
          L,
          (w) => {
            if (w.t === 'd') ((A.content += w.v), !a && ((a = true), requestAnimationFrame(d)));
            else {
              if (w.t === 'meta')
                ((A.via = {
                  provider: w.provider,
                  label: w.providerLabel,
                  model: w.model,
                  key: w.key || null,
                }),
                  w.provider === 'ollama' &&
                    /[:\-](0\.5|1|1\.5|2)b(?![a-z0-9])/i.test(w.model) &&
                    !W.tinyHint &&
                    ((W.tinyHint = true),
                    (A.notices ||= []).push({
                      text:
                        w.model +
                        ' — очень маленькая модель: часто не понимает просьбы и путает команды. Для разговора и управления ПК скачайте Qwen 2.5 · 7B или Qwen 3 · 8B в «Локальных нейросетях» (на вашей видеокарте пойдут быстро).',
                    })));
              else {
                if (w.t === 'switch')
                  ((A.notices ||= []).push({
                    text: 'Отвечает ' + w.to + '. Причина: ' + w.v,
                    details: ['Не ответили:', ...(w.failures || [])].join('\n'),
                  }),
                    toast('ИИ: переключение', w.from + ' → ' + w.to + '. ' + w.v, 'warning', null, 7000),
                    c(),
                    (aiContentElement = aiMsgsElement.lastChild.querySelector('.ai-content')));
                else {
                  if (w.t === 'clear')
                    ((A.content = ''),
                      c(),
                      (aiContentElement = aiMsgsElement.lastChild.querySelector('.ai-content')));
                  else {
                    if (w.t === 'reset')
                      ((A.content = ''),
                        (A.notices ||= []).push({
                          text: w.v,
                          restart: true,
                        }),
                        c(),
                        (aiContentElement = aiMsgsElement.lastChild.querySelector('.ai-content')));
                    else {
                      if (w.t === 'confirm')
                        ((A.actions ||= []).push({
                          confirm: true,
                          id: w.id,
                          title: w.title,
                          text: w.text,
                          state: 'wait',
                        }),
                          c(),
                          (aiContentElement = aiMsgsElement.lastChild.querySelector('.ai-content')));
                      else {
                        if (w.t === 'confirmed') {
                          const R = A.actions?.find((N) => N.id === w.id);
                          R &&
                            R.state === 'wait' &&
                            ((R.state = w.ok ? 'yes' : 'no'),
                            c(),
                            (aiContentElement = aiMsgsElement.lastChild.querySelector('.ai-content')));
                        } else {
                          if (w.t === 'tool')
                            ((A.actions ||= []).push({
                              title: w.title,
                              ok: w.ok,
                              result: w.result,
                            }),
                              c(),
                              (aiContentElement = aiMsgsElement.lastChild.querySelector('.ai-content')));
                          else {
                            if (w.t === 'err') A.error = w.v;
                          }
                        }
                      }
                    }
                  }
                }
              }
            }
          },
          abortController.signal
        );
      } catch (error) {
        if (error.name !== 'AbortError') A.error = error.message;
      } finally {
        J = null;
        clear(g, icon('send-horizontal'));
        g.title = 'Отправить';
      }
      c();
      const C = await api.store
        .put('chats', {
          id: W.id,
          title: W.title,
          messages: W.messages,
          ...(Array.isArray(W.chain)
            ? {
                chain: W.chain,
              }
            : {}),
        })
        .catch(() => null);
      C && !W.id && ((W.id = C.id), D.unshift(W));
      W.updatedAt = Date.now();
      I();
    }
    this.ask = (A) => {
      u();
      K(A);
    };
    const t = api.on('ai.navigate', (A) =>
      A.window ? window.omni.invoke('standalone:open', A.module) : l.navigate?.(A.module)
    );
    this.destroy = () => t();
    await M();
    x();
    u();
    settings.onChange(x);
  },
  show(params) {
    if (params?.ask) this.ask?.(params.ask);
  },
};
