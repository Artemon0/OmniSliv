import { OS } from '../registry.js';
import { api, settings } from '../api.js';
import {
  h,
  clear,
  icon,
  btn,
  iconBtn,
  pageHead,
  copy,
  toast,
  toastError,
  searchSelect,
  pickFiles,
} from '../ui.js';
const STANDALONE = /standalone\.html/.test(location.pathname),
  LANGS = [
    ['auto', 'Определить язык'],
    ['ru', 'Русский'],
    ['en', 'Английский'],
    ['uk', 'Украинский'],
    ['be', 'Белорусский'],
    ['kk', 'Казахский'],
    ['de', 'Немецкий'],
    ['fr', 'Французский'],
    ['es', 'Испанский'],
    ['it', 'Итальянский'],
    ['pt', 'Португальский'],
    ['pl', 'Польский'],
    ['cs', 'Чешский'],
    ['tr', 'Турецкий'],
    ['zh-CN', 'Китайский'],
    ['ja', 'Японский'],
    ['ko', 'Корейский'],
    ['ar', 'Арабский'],
    ['hi', 'Хинди'],
    ['he', 'Иврит'],
    ['nl', 'Нидерландский'],
    ['sv', 'Шведский'],
    ['fi', 'Финский'],
    ['no', 'Норвежский'],
    ['da', 'Датский'],
    ['el', 'Греческий'],
    ['hu', 'Венгерский'],
    ['ro', 'Румынский'],
    ['bg', 'Болгарский'],
    ['sr', 'Сербский'],
    ['hy', 'Армянский'],
    ['ka', 'Грузинский'],
    ['az', 'Азербайджанский'],
    ['uz', 'Узбекский'],
    ['ky', 'Киргизский'],
    ['tg', 'Таджикский'],
    ['vi', 'Вьетнамский'],
    ['th', 'Тайский'],
    ['id', 'Индонезийский'],
    ['fa', 'Персидский'],
    ['la', 'Латынь'],
    ['eo', 'Эсперанто'],
  ],
  name = (o) => LANGS.find(([l]) => l === o)?.[1] || o;
export default {
  async mount(root) {
    const l = settings.get().translator || {};
    let D = l.from || 'auto',
      W = l.to || 'ru',
      parsed = JSON.parse(localStorage.getItem('tr-history') || '[]'),
      z = null;
    const trTextElement = h('textarea', {
        class: 'tr-text',
        placeholder: 'Введите текст или вставьте его (Ctrl+V)…',
        spellcheck: true,
      }),
      trTextElement2 = h('div', {
        class: 'tr-text tr-out selectable',
      }),
      S = h('span', {
        class: 'small muted',
      }),
      trTranslitElement = h('div', {
        class: 'small muted tr-translit',
      }),
      g = h('div', {
        class: 'col',
      }),
      m = h(
        'span',
        {
          class: 'tiny muted',
        },
        '0'
      ),
      x = h('div', {
        class: 'list',
      }),
      X = (() => {
        try {
          return new Intl.DisplayNames(['en'], {
            type: 'language',
          });
        } catch {
          return null;
        }
      })(),
      F = (a) => {
        try {
          return a === 'auto' ? 'auto detect' : X?.of(a) || '';
        } catch {
          return '';
        }
      },
      U = (a, d, C) =>
        searchSelect(
          LANGS.filter(([L]) => d || L !== 'auto').map(([L, w]) => [L, w, F(L)]),
          a,
          C,
          {
            placeholder: 'Язык…',
            width: '200px',
          }
        );
    let f = U(D, true, (a) => {
        D = a;
        s();
        A();
      }),
      i = U(W, false, (a) => {
        W = a;
        s();
        A();
      });
    const s = () =>
        settings
          .patch({
            translator: {
              from: D,
              to: W,
            },
          })
          .catch(() => {}),
      M = (a, d) => {
        if (!a.trim()) return;
        new Audio(
          api.url(
            '/translate/tts?text=' +
              encodeURIComponent(a.slice(0, 200)) +
              '&lang=' +
              encodeURIComponent(d)
          )
        )
          .play()
          .catch(() => toast('Озвучка недоступна', '', 'warning'));
      };
    let I = null,
      u = null,
      q = null,
      y = 0;
    const H = new Map(),
      c = (a) => D + '|' + W + '|' + a;
    let Q = {
      msg: '',
      at: 0,
    };
    const r = () => {
        m.textContent = trTextElement.value.length.toLocaleString('ru-RU') + ' симв.';
      },
      K = {
        gemini: 'Gemini',
        mymemory: 'MyMemory',
      },
      Z = (a, d) => {
        parsed = [
          {
            text: a.slice(0, 500),
            result: d.text.slice(0, 500),
            from: d.src || D,
            to: W,
          },
          ...parsed.filter((C) => C.text !== a.slice(0, 500)),
        ].slice(0, 50);
        localStorage.setItem('tr-history', JSON.stringify(parsed));
        V();
      },
      Y = (a) => {
        const d = Date.now();
        if (a === Q.msg && d - Q.at < 20000) return;
        Q = {
          msg: a,
          at: d,
        };
        toast('Перевод не удался', a, 'error', null, 9000);
      };
    async function G(a, d) {
      trTextElement2.textContent = 'Распознаю текст на картинке…';
      try {
        const C = await api.post(
          '/ocr/image',
          d
            ? {
                path: d,
                from: D,
                to: W,
              }
            : {
                image: a,
                from: D,
                to: W,
              }
        );
        if (C.empty)
          return (
            (trTextElement2.textContent = ''),
            toast('На картинке не найден текст', 'Попробуйте картинку крупнее или чётче', 'warning')
          );
        trTextElement.value = C.text;
        A(true);
      } catch (error) {
        trTextElement2.textContent = '';
        toastError(error);
      }
    }
    async function t() {
      const a = await pickFiles({
          title: 'Картинка с текстом',
          filters: [
            {
              name: 'Картинки',
              extensions: ['png', 'jpg', 'jpeg', 'bmp', 'gif', 'webp'],
            },
          ],
        }),
        d = Array.isArray(a) ? a[0] : null;
      if (d) G(null, d);
    }
    trTextElement.addEventListener('paste', (event) => {
      const d = [...(event.clipboardData?.items || [])].find((L) => L.type.startsWith('image/'));
      if (!d) return;
      event.preventDefault();
      const fileReader = new FileReader();
      fileReader.onload = () => G(fileReader.result);
      fileReader.readAsDataURL(d.getAsFile());
    });
    async function A(a = false) {
      clearTimeout(I);
      clearTimeout(u);
      q?.abort();
      q = null;
      const value = trTextElement.value;
      r();
      if (!value.trim()) {
        ++y;
        trTextElement2.classList.remove('loading');
        trTextElement2.textContent = '';
        clear(g);
        trTranslitElement.textContent = '';
        S.textContent = '';
        return;
      }
      const C = ++y,
        L = (q = new AbortController()),
        w = c(value),
        R = H.get(w);
      if (!R) trTextElement2.classList.add('loading');
      try {
        const N =
          R ||
          (await api.post(
            '/translate',
            {
              text: value,
              from: D,
              to: W,
            },
            {
              signal: L.signal,
            }
          ));
        if (C !== y) return;
        if (!R) {
          H.set(w, N);
          if (H.size > 300) H.delete(H.keys().next().value);
        }
        Q = {
          msg: '',
          at: 0,
        };
        trTextElement2.textContent = N.text;
        z = N.src || z;
        const k = K[N.provider] ? 'через ' + K[N.provider] : '';
        S.textContent = [D === 'auto' && N.src ? 'Определён: ' + name(N.src) : '', k]
          .filter(Boolean)
          .join(' · ');
        trTranslitElement.textContent = N.translit || '';
        clear(
          g,
          (N.dict || []).map((B) =>
            h(
              'div',
              h(
                'span',
                {
                  class: 'badge',
                },
                B.pos
              ),
              ' ',
              h(
                'span',
                {
                  class: 'dim',
                },
                (B.terms || []).join(', ')
              )
            )
          )
        );
        if (a) Z(value, N);
        else
          u = setTimeout(() => {
            if (trTextElement.value === value) Z(value, N);
          }, 2000);
      } catch (error) {
        if (C !== y || error?.name === 'AbortError') return;
        trTextElement2.textContent = '';
        Y(error?.message || String(error));
      } finally {
        C === y && (trTextElement2.classList.remove('loading'), (q = null));
      }
    }
    trTextElement.addEventListener('input', () => {
      r();
      clearTimeout(I);
      clearTimeout(u);
      if (H.has(c(trTextElement.value))) {
        A(false);
        return;
      }
      I = setTimeout(() => A(false), trTextElement.value.length > 3000 ? 600 : 150);
    });
    const v = () => {
      const a = D === 'auto' ? z || 'en' : D;
      [D, W] = [W, a];
      const d = U(D, true, (L) => {
          D = L;
          s();
          A();
        }),
        C = U(W, false, (L) => {
          W = L;
          s();
          A();
        });
      f.replaceWith(d);
      i.replaceWith(C);
      f = d;
      i = C;
      if (trTextElement2.textContent) trTextElement.value = trTextElement2.textContent;
      s();
      A();
    };
    function V() {
      clear(
        x,
        parsed.length
          ? parsed.map((a) =>
              h(
                'div',
                {
                  class: 'item col',
                  style: {
                    alignItems: 'stretch',
                    gap: '2px',
                  },
                  onClick: () => {
                    trTextElement.value = a.text;
                    A();
                  },
                },
                h(
                  'div',
                  {
                    class: 'tiny muted',
                  },
                  name(a.from) + ' → ' + name(a.to)
                ),
                h(
                  'div',
                  {
                    class: 'ellipsis',
                  },
                  a.text
                ),
                h(
                  'div',
                  {
                    class: 'ellipsis dim small',
                  },
                  a.result
                )
              )
            )
          : h(
              'div',
              {
                class: 'muted small',
                style: {
                  padding: '8px',
                },
              },
              'История пуста'
            )
      );
    }
    clear(
      root,
      pageHead(
        'languages',
        'Переводчик',
        'Работает через Google Переводчик (нужен интернет), при сбоях — через запасные сервисы. Длинные тексты переводятся по частям. Автоопределение языка, озвучка, словарь. ' +
          (OS === 'linux' ? 'Для распознавания текста установите Tesseract OCR и модели нужных языков.' : 'Текст с экрана и картинок распознаёт сама Windows.'),
        [
          btn('С экрана', {
            icon: 'scan-text',
            cls: 'sm',
            title:
              'Выделить область экрана и перевести текст в ней (горячая клавиша — в настройках, по умолчанию Ctrl+Alt+T)',
            onClick: () => window.omni.invoke('ocr:open', 'once'),
          }),
          btn('Живой перевод', {
            icon: 'scan-eye',
            cls: 'sm',
            title: 'Выделить область (субтитры, чат игры) — перевод обновляется сам, пока окно открыто',
            onClick: () => window.omni.invoke('ocr:open', 'live'),
          }),
          btn('С картинки', {
            icon: 'image',
            cls: 'sm',
            title: 'Распознать текст на картинке и перевести (или вставьте картинку в поле Ctrl+V)',
            onClick: () => t(),
          }),
          STANDALONE
            ? null
            : iconBtn('app-window', 'Открыть переводчик в отдельном окне', () =>
                window.omni.invoke('standalone:open', 'translator')
              ),
        ]
      ),
      h(
        'div',
        {
          class: 'tr-langs row',
        },
        f,
        iconBtn('arrow-left-right', 'Поменять языки', v),
        i,
        h('div', {
          class: 'grow',
        }),
        S
      ),
      h(
        'div',
        {
          class: 'grid c2',
        },
        h(
          'div',
          {
            class: 'card tr-pane',
          },
          trTextElement,
          h(
            'div',
            {
              class: 'row',
            },
            m,
            h('div', {
              class: 'grow',
            }),
            iconBtn('volume-2', 'Озвучить', () => M(trTextElement.value, D === 'auto' ? z || 'en' : D)),
            iconBtn('clipboard-paste', 'Вставить', async () => {
              trTextElement.value = await window.omni.invoke('clipboard:read');
              A(true);
            }),
            iconBtn('x', 'Очистить', () => {
              trTextElement.value = '';
              A();
              trTextElement.focus();
            })
          )
        ),
        h(
          'div',
          {
            class: 'card tr-pane',
          },
          trTextElement2,
          trTranslitElement,
          h(
            'div',
            {
              class: 'row',
            },
            h('div', {
              class: 'grow',
            }),
            iconBtn('volume-2', 'Озвучить', () => M(trTextElement2.textContent, W)),
            btn('Копировать', {
              cls: 'sm',
              icon: 'copy',
              onClick: () => trTextElement2.textContent && copy(trTextElement2.textContent),
            })
          )
        )
      ),
      h(
        'div',
        {
          class: 'grid c2 mt',
        },
        h(
          'div',
          {
            class: 'card',
          },
          h('h3', 'Словарь'),
          g
        ),
        h(
          'div',
          {
            class: 'card',
          },
          h(
            'div',
            {
              class: 'row between',
            },
            h('h3', 'История'),
            btn('Очистить', {
              cls: 'sm ghost',
              onClick: () => {
                parsed = [];
                localStorage.removeItem('tr-history');
                V();
              },
            })
          ),
          x
        )
      )
    );
    V();
    setTimeout(() => trTextElement.focus(), 50);
    api
      .post('/translate', {
        text: 'ok',
        from: 'en',
        to: W === 'en' ? 'ru' : W,
      })
      .catch(() => {});
  },
};
