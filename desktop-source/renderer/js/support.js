import { api } from './api.js';
import { h, clear, icon, btn, toast, modal, guard } from './ui.js';
export const CATEGORIES = [
  ['bug', '🐞 Ошибка'],
  ['idea', '💡 Предложение'],
  ['question', '❓ Вопрос'],
  ['other', '✉️ Другое'],
];
const MAX_FILE = 15 * 1024 * 1024,
  readAsDataUrl = (o) =>
    new Promise((l, D) => {
      const fileReader = new FileReader();
      fileReader.onload = () => l(fileReader.result);
      fileReader.onerror = () => D(fileReader.error);
      fileReader.readAsDataURL(o);
    });
export function reportForm(o, { preset = {}, onSent: onSent, compact = false } = {}) {
  let D = preset.category || 'bug';
  const W = [],
    J = h('input', {
      class: 'input',
      placeholder: 'Коротко: что случилось (необязательно)',
      maxLength: 200,
    }),
    z = h('textarea', {
      class: 'input',
      rows: compact ? 6 : 9,
      style: {
        resize: 'vertical',
      },
      placeholder:
        'Опишите подробно:\n• что делали перед этим (модуль, кнопка, файл);\n• что ожидали и что получилось на самом деле;\n• повторяется ли — и как это повторить.\n\nМожно вставить снимок экрана прямо сюда (Ctrl+V).',
    });
  if (preset.text) z.value = preset.text;
  const P = h('input', {
    class: 'input',
    placeholder: 'Как с вами связаться, если нужно уточнить: Telegram, почта (необязательно)',
    maxLength: 200,
  });
  try {
    P.value = localStorage.getItem('report-contact') || '';
  } catch {}
  const n = h('input', {
      type: 'checkbox',
      checked: true,
    }),
    S = h('div', {
      class: 'row wrap',
      style: {
        gap: '6px',
      },
    }),
    j = h('div', {
      class: 'row wrap',
      style: {
        gap: '8px',
      },
    }),
    g = h('div', {
      class: 'small muted',
    }),
    m = () =>
      clear(
        S,
        CATEGORIES.map(([i, s]) =>
          h(
            'button',
            {
              class: ['btn sm', D === i && 'primary'],
              type: 'button',
              onClick: () => {
                D = i;
                m();
              },
            },
            s
          )
        )
      ),
    x = () =>
      clear(
        j,
        W.map((s, M) =>
          h(
            'div',
            {
              class: 'report-att',
              title: s.name,
            },
            s.data.startsWith('data:image/')
              ? h('img', {
                  src: s.data,
                  alt: '',
                })
              : h(
                  'div',
                  {
                    class: 'report-att-file',
                  },
                  icon('file', 22),
                  h(
                    'span',
                    {
                      class: 'tiny ellipsis',
                    },
                    s.name
                  )
                ),
            h(
              'button',
              {
                class: 'report-att-x',
                type: 'button',
                title: 'Убрать',
                onClick: () => {
                  W.splice(M, 1);
                  x();
                },
              },
              '×'
            )
          )
        )
      ),
    X = (i, s) => {
      if (W.length >= 10) return toast('Не больше 10 вложений', '', 'error');
      W.push({
        name: i,
        data: s,
      });
      x();
    },
    F = async (i) => {
      for (const s of i) {
        if (s.size > MAX_FILE) {
          toast(
            '«' + s.name + '» больше 15 МБ',
            'Пришлите его через облако и вставьте ссылку в текст',
            'error'
          );
          continue;
        }
        X(s.name, await readAsDataUrl(s));
      }
    },
    U = h('input', {
      type: 'file',
      multiple: true,
      style: {
        display: 'none',
      },
      onChange: async (i) => {
        await F([...i.target.files]);
        i.target.value = '';
      },
    });
  z.addEventListener('paste', async (event) => {
    const s = [...(event.clipboardData?.files || [])].filter((M) => M.type.startsWith('image/'));
    if (!s.length) return;
    event.preventDefault();
    await F(
      s.map(
        (M, I) =>
          new File(
            [M],
            M.name && M.name !== 'image.png' ? M.name : 'вставка-' + Date.now() + '-' + I + '.png',
            {
              type: M.type,
            }
          )
      )
    );
  });
  if (preset.shot) X('окно OmniSliv.png', preset.shot);
  const f = btn('Отправить', {
    cls: 'primary',
    icon: 'send',
  });
  f.addEventListener('click', () =>
    guard(async () => {
      if (z.value.trim().length < 5)
        return (z.focus(), toast('Опишите проблему хотя бы парой слов', '', 'error'));
      f.disabled = true;
      g.textContent = 'Отправляю…';
      try {
        localStorage.setItem('report-contact', P.value.trim());
      } catch {}
      try {
        const i = await api.post('/support/report', {
          category: D,
          title: J.value.trim() || null,
          contact: P.value.trim() || null,
          text: z.value.trim() + (preset.module ? '\n\n(Открыто из модуля: ' + preset.module + ')' : ''),
          includeLogs: n.checked,
          includeDiag: n.checked,
          attachments: W.map((s) => ({
            name: s.name,
            data: s.data,
          })),
        });
        i.ok
          ? ((g.textContent = ''),
            toast(
              'Обращение отправлено',
              'Номер ' + i.id + '. Ответ разработчика появится в «Поддержка → Мои обращения».',
              'success',
              null,
              8000
            ),
            (z.value = ''),
            (J.value = ''),
            (W.length = 0),
            x(),
            onSent?.(i))
          : ((g.textContent = ''),
            modal({
              title: 'Не удалось отправить',
              icon: 'wifi-off',
              body: h(
                'div',
                {
                  class: 'col',
                  style: {
                    gap: '8px',
                    maxWidth: '460px',
                  },
                },
                h('div', 'Причина: ' + (i.error || 'нет связи с сервером') + '.'),
                h(
                  'div',
                  'Обращение сохранено архивом — его можно отправить разработчику вручную (Telegram, почта):'
                ),
                h(
                  'div',
                  {
                    class: 'mono small',
                    style: {
                      wordBreak: 'break-all',
                    },
                  },
                  i.saved
                )
              ),
              actions: [
                {
                  label: 'Показать файл',
                  icon: 'folder-open',
                  onClick: () => window.omni.invoke('shell:show', i.saved),
                },
                {
                  label: 'Закрыть',
                  primary: true,
                },
              ],
            }));
      } finally {
        f.disabled = false;
        if (g.textContent === 'Отправляю…') g.textContent = '';
      }
    })
  );
  clear(
    o,
    h(
      'div',
      {
        class: 'col',
        style: {
          gap: '10px',
        },
      },
      S,
      J,
      z,
      h(
        'div',
        {
          class: 'row wrap',
          style: {
            gap: '8px',
          },
        },
        btn('Снимок окна', {
          cls: 'sm',
          icon: 'app-window',
          title: 'Снимок этого окна OmniSliv',
          onClick: () =>
            guard(async () => X('окно-' + Date.now() + '.png', await window.omni.invoke('app:capture'))),
        }),
        btn('Снимок экрана', {
          cls: 'sm',
          icon: 'monitor',
          title: 'Снимок всего экрана (окно OmniSliv на мгновение скроется)',
          onClick: () =>
            guard(async () =>
              X('экран-' + Date.now() + '.png', await window.omni.invoke('app:captureScreen'))
            ),
        }),
        btn('Прикрепить файл', {
          cls: 'sm',
          icon: 'paperclip',
          onClick: () => U.click(),
        }),
        U
      ),
      j,
      P,
      h(
        'label',
        {
          class: 'row',
          style: {
            gap: '8px',
            cursor: 'pointer',
          },
        },
        n,
        h(
          'span',
          {
            class: 'small',
          },
          'Приложить журналы OmniSliv и результат «Проверки ПК» — без паролей, ключей и ваших файлов. Сильно помогает найти причину.'
        )
      ),
      h(
        'div',
        {
          class: 'row',
          style: {
            gap: '10px',
            alignItems: 'center',
          },
        },
        f,
        g
      )
    )
  );
  m();
  x();
  setTimeout(() => z.focus(), 50);
}
export async function openReport(o = {}) {
  let l = null;
  try {
    l = await window.omni.invoke('app:capture');
  } catch {}
  const D = h('div', {
      style: {
        width: 'min(640px, 86vw)',
      },
    }),
    W = modal({
      title: 'Сообщить о проблеме',
      icon: 'life-buoy',
      body: D,
      key: 'report',
      wide: true,
    });
  reportForm(D, {
    preset: {
      ...o,
      shot: l,
    },
    onSent: () => W.close(),
    compact: true,
  });
}
const ST = {
  ok: ['check-circle-2', 'var(--success, #22c55e)'],
  warn: ['alert-triangle', 'var(--warning, #f59e0b)'],
  fail: ['x-circle', 'var(--danger, #ef4444)'],
  info: ['info', 'var(--text-dim)'],
};
export function diagList(o, l) {
  const D = [];
  for (const W of o.checks) {
    let J = D.find((z) => z.name === W.group);
    if (!J)
      D.push(
        (J = {
          name: W.group,
          items: [],
        })
      );
    J.items.push(W);
  }
  return h(
    'div',
    {
      class: 'col',
      style: {
        gap: '14px',
      },
    },
    D.map((z) =>
      h(
        'div',
        {
          class: 'card col',
          style: {
            gap: '2px',
          },
        },
        h(
          'h3',
          {
            style: {
              margin: '0 0 6px',
            },
          },
          z.name
        ),
        z.items.map((P) =>
          h(
            'div',
            {
              class: 'row',
              style: {
                gap: '10px',
                alignItems: 'flex-start',
                padding: '7px 0',
                borderTop: '1px solid var(--border)',
              },
            },
            h(
              'span',
              {
                style: {
                  color: ST[P.status]?.[1],
                  flex: 'none',
                  marginTop: '1px',
                },
              },
              icon(ST[P.status]?.[0] || 'circle', 18)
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
                    gap: '8px',
                  },
                },
                h('b', P.title),
                h(
                  'span',
                  {
                    class: 'muted small',
                    style: {
                      wordBreak: 'break-word',
                    },
                  },
                  P.value
                )
              ),
              P.hint
                ? h(
                    'div',
                    {
                      class: 'small',
                      style: {
                        color: P.status === 'info' ? 'var(--text-dim)' : ST[P.status]?.[1],
                        marginTop: '2px',
                      },
                    },
                    P.hint
                  )
                : null
            ),
            P.module && l
              ? btn(P.fixLabel || 'Открыть', {
                  cls: 'sm',
                  onClick: () => l(P.module),
                })
              : null
          )
        )
      )
    )
  );
}
