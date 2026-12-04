import { api } from '../api.js';
import {
  h,
  clear,
  icon,
  btn,
  pageHead,
  guard,
  toast,
  toggle,
  input,
  bytes,
  pickFiles,
  pickFolder,
} from '../ui.js';
function strength(o) {
  let l = 0;
  if (o.length >= 8) l++;
  if (o.length >= 12) l++;
  if (/[a-zа-я]/.test(o) && /[A-ZА-Я]/.test(o)) l++;
  if (/\d/.test(o)) l++;
  if (/[^\p{L}\p{N}]/u.test(o)) l++;
  return o.length < 6 ? 0 : Math.min(4, l);
}
const LEVELS = [
  ['слишком короткий', 'var(--danger)'],
  ['слабый', 'var(--danger)'],
  ['средний', 'var(--warn)'],
  ['хороший', 'var(--ok)'],
  ['отличный', 'var(--ok)'],
];
export default {
  async mount(root, context) {
    let D = [];
    const W = h('div', {
        class: 'col',
      }),
      J = h('div', {
        class: 'col',
      }),
      z = h('div', {
        class: 'col',
      }),
      P = input({
        type: 'password',
        placeholder: 'Пароль (минимум 6 символов)',
      }),
      n = input({
        type: 'password',
        placeholder: 'Пароль ещё раз',
      }),
      S = h('div', {
        class: 'tiny',
      });
    let j = false;
    P.addEventListener('input', () => {
      const F = strength(P.value);
      S.textContent = P.value ? 'Надёжность: ' + LEVELS[F][0] : '';
      S.style.color = LEVELS[F][1];
    });
    const dropHintElement = h(
      'div',
      {
        class: 'drop-hint',
      },
      icon('lock', 26),
      h(
        'div',
        'Перетащите сюда файлы и папки — зашифрованные .omnienc будут расшифрованы, остальные зашифрованы'
      ),
      h(
        'div',
        {
          class: 'row mt-s',
          style: {
            justifyContent: 'center',
          },
        },
        btn('Файлы', {
          icon: 'file-plus',
          onClick: async () =>
            m(
              await pickFiles({
                multi: true,
                title: 'Что зашифровать или расшифровать',
              })
            ),
        }),
        btn('Папка', {
          icon: 'folder-plus',
          onClick: async () => {
            const F = await pickFolder('Папка для шифрования');
            if (F) m([F]);
          },
        })
      )
    );
    dropHintElement.addEventListener('dragover', (event) => {
      event.preventDefault();
      event.stopPropagation();
      dropHintElement.classList.add('over');
    });
    dropHintElement.addEventListener('dragleave', () => dropHintElement.classList.remove('over'));
    dropHintElement.addEventListener('drop', (event) => {
      event.preventDefault();
      event.stopPropagation();
      dropHintElement.classList.remove('over');
      m([...event.dataTransfer.files].map((U) => window.omni.pathForFile(U)));
    });
    clear(
      root,
      pageHead(
        'file-lock',
        'Шифрование файлов',
        'Файлы и папки под паролем: AES-256 — без пароля их не откроет никто, включая OmniDesk'
      ),
      h(
        'div',
        {
          class: 'grid c2',
          style: {
            alignItems: 'start',
          },
        },
        h(
          'div',
          {
            class: 'col',
          },
          h(
            'div',
            {
              class: 'card col',
            },
            dropHintElement,
            W
          ),
          J,
          z
        ),
        h(
          'div',
          {
            class: 'card col',
          },
          h(
            'h3',
            {
              style: {
                margin: 0,
              },
            },
            'Пароль'
          ),
          P,
          S,
          n,
          h(
            'label',
            {
              class: 'row',
              style: {
                gap: '8px',
              },
            },
            toggle(false, (F) => (j = F)),
            h(
              'div',
              h('div', 'Удалить оригиналы после шифрования'),
              h(
                'div',
                {
                  class: 'tiny muted',
                },
                'Файлы перезаписываются нулями и удаляются (на SSD полную невосстановимость не гарантирует ни одна программа)'
              )
            )
          ),
          h(
            'div',
            {
              class: 'banner warn',
            },
            icon('alert-triangle'),
            'Пароль нигде не сохраняется. Забудете его — файлы не восстановить никак. Запишите пароль в надёжное место (например, в менеджер паролей).'
          ),
          h(
            'div',
            {
              class: 'row',
            },
            btn('Зашифровать', {
              icon: 'lock',
              cls: 'primary',
              onClick: () => X('encrypt'),
            }),
            btn('Расшифровать', {
              icon: 'lock-open',
              onClick: () => X('decrypt'),
            })
          )
        )
      )
    );
    function m(F) {
      for (const U of F || []) if (U && !D.includes(U)) D.push(U);
      x();
    }
    function x() {
      clear(
        W,
        D.map((F) =>
          h(
            'div',
            {
              class: 'mt-row',
            },
            icon(
              F.toLowerCase().endsWith('.omnienc')
                ? 'file-lock'
                : /\.[^\\/]+$/.test(F)
                  ? 'file'
                  : 'folder',
              16
            ),
            h(
              'div',
              {
                class: 'grow ellipsis small mono',
                title: F,
              },
              F
            ),
            btn('', {
              icon: 'x',
              cls: 'sm ghost icon',
              title: 'Убрать',
              onClick: () => {
                D = D.filter((U) => U !== F);
                x();
              },
            })
          )
        )
      );
    }
    async function X(F) {
      const U = D.filter((q) => (F === 'decrypt') === q.toLowerCase().endsWith('.omnienc'));
      if (!U.length)
        return toast(
          F === 'encrypt' ? 'Нечего шифровать' : 'Нечего расшифровывать',
          F === 'encrypt' ? 'Добавьте файлы или папки' : 'Добавьте файлы .omnienc',
          'warning'
        );
      if (F === 'encrypt') {
        if (P.value.length < 6) return toast('Пароль слишком короткий', 'Минимум 6 символов', 'warning');
        if (P.value !== n.value) return toast('Пароли не совпадают', '', 'warning');
      } else {
        if (!P.value) return toast('Введите пароль', '', 'warning');
      }
      const f = Math.random().toString(36).slice(2, 10),
        i = h('i', {
          style: {
            width: '2%',
          },
        }),
        s = h(
          'div',
          {
            class: 'small muted',
          },
          F === 'encrypt' ? 'Шифрование…' : 'Расшифровка…'
        ),
        M = h(
          'div',
          {
            class: 'card col',
          },
          s,
          h(
            'div',
            {
              class: 'progress',
            },
            i
          )
        );
      J.prepend(M);
      const I = api.on('crypt.progress', (q) => {
          if (q.id !== f) return;
          s.textContent = q.stage;
          if (q.total) i.style.width = q.percent + '%';
        }),
        u = await guard(() =>
          api.post('/crypt/' + F, {
            paths: U,
            password: P.value,
            deleteOriginal: j,
            id: f,
          })
        );
      I();
      M.remove();
      if (!u) return;
      D = D.filter((q) => !U.includes(q));
      x();
      F === 'decrypt' && ((P.value = ''), (n.value = ''));
      toast(F === 'encrypt' ? 'Зашифровано' : 'Расшифровано', u.length + ' шт.', 'success');
      for (const q of u)
        z.prepend(
          h(
            'div',
            {
              class: 'card mt-row',
            },
            icon(F === 'encrypt' ? 'file-lock' : 'file-check', 18),
            h(
              'div',
              {
                class: 'grow ellipsis small mono',
                title: q.output,
              },
              q.output
            ),
            q.size
              ? h(
                  'span',
                  {
                    class: 'tiny muted',
                  },
                  bytes(q.size)
                )
              : null,
            btn('Показать', {
              cls: 'sm',
              icon: 'folder-search',
              onClick: () => window.omni.invoke('shell:show', q.output),
            })
          )
        );
    }
    this.open = (F) => {
      if (F?.paths) m(F.paths);
    };
    this.open(context?.params);
  },
  show(params) {
    this.open?.(params);
  },
};
