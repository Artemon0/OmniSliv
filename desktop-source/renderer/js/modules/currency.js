import { api, settings } from '../api.js';
import {
  h,
  clear,
  icon,
  btn,
  iconBtn,
  pageHead,
  input,
  debounce,
  copy,
  toast,
  sparkline,
  seg,
  searchSelect,
} from '../ui.js';
const dayTime = (o) => {
    const [l, D, W] = String(o).slice(0, 10).split('-').map(Number);
    return new Date(l, (D || 1) - 1, W || 1).getTime();
  },
  fmt = (o) =>
    o >= 1
      ? o.toLocaleString('ru-RU', {
          maximumFractionDigits: 4,
        })
      : o.toLocaleString('ru-RU', {
          maximumSignificantDigits: 6,
        }),
  REGION_CUR = {
    RU: 'rub',
    UA: 'uah',
    KZ: 'kzt',
    BY: 'byn',
    UZ: 'uzs',
    AM: 'amd',
    GE: 'gel',
    AZ: 'azn',
    KG: 'kgs',
    TJ: 'tjs',
    MD: 'mdl',
    TR: 'try',
    PL: 'pln',
    CZ: 'czk',
    US: 'usd',
    GB: 'gbp',
    CN: 'cny',
    JP: 'jpy',
    CH: 'chf',
    CA: 'cad',
    AU: 'aud',
    IN: 'inr',
    IL: 'ils',
    DE: 'eur',
    FR: 'eur',
    ES: 'eur',
    IT: 'eur',
    NL: 'eur',
    BE: 'eur',
    AT: 'eur',
    FI: 'eur',
    IE: 'eur',
    PT: 'eur',
    GR: 'eur',
    EE: 'eur',
    LV: 'eur',
    LT: 'eur',
    SK: 'eur',
    SI: 'eur',
    HR: 'eur',
    LU: 'eur',
    MT: 'eur',
    CY: 'eur',
  },
  RU_ALIASES = {
    usd: 'доллар баксы бакс',
    eur: 'евро',
    rub: 'рубль рубли',
    jpy: 'йена иена йены',
    cny: 'юань юани',
    gbp: 'фунт фунты',
    uah: 'гривна гривны',
    kzt: 'тенге',
    byn: 'белорусский рубль',
    try: 'лира лиры',
    pln: 'злотый',
    chf: 'франк',
    inr: 'рупия',
    krw: 'вона',
    btc: 'биткоин биток bitcoin',
    eth: 'эфир эфириум ethereum',
    usdt: 'тезер тетер tether',
    ton: 'тон тонкоин toncoin',
    sol: 'солана',
    doge: 'доги догикоин',
    ltc: 'лайткоин',
    xrp: 'рипл',
  };
function regionCurrency() {
  try {
    return REGION_CUR[new Intl.Locale(navigator.language).maximize().region] || 'rub';
  } catch {
    return 'rub';
  }
}
export default {
  async mount(root) {
    const l = this,
      D = settings.get().currency || {};
    let W = D.baseChosen ? D.base : D.base && D.base !== 'usd' ? D.base : regionCurrency(),
      J = D.favorites || ['usd', 'eur', 'rub'];
    if (!J.includes(W)) J = [W, ...J];
    if (!D.baseChosen && (W !== D.base || J !== D.favorites))
      settings
        .patch({
          currency: {
            base: W,
            favorites: J,
            baseChosen: true,
          },
        })
        .catch(() => {});
    let z = {},
      P = {},
      n = {},
      S = 1,
      j = W,
      g = J.find((a) => a !== W) || 'eur',
      m = '',
      x = 30;
    const X = input({
        type: 'text',
        value: '1',
        cls: 'cur-amount',
        onInput: (a) => {
          S = parseFloat(a.replace(',', '.').replace(/\s/g, '')) || 0;
          K();
        },
      }),
      curResultElement = h('div', {
        class: 'cur-result',
      }),
      U = h('div', {
        class: 'small muted',
      }),
      curChartElement = h('div', {
        class: 'cur-chart',
      }),
      autoSElement = h('div', {
        class: 'grid auto-s',
      }),
      s = h('tbody'),
      M = h('span', {
        class: 'small muted',
      }),
      I = searchSelect(
        [],
        j,
        (a) => {
          j = a;
          Y();
        },
        {
          placeholder: 'Валюта: код или название…',
          width: '240px',
        }
      ),
      u = searchSelect(
        [],
        g,
        (a) => {
          g = a;
          Y();
        },
        {
          placeholder: 'Валюта: код или название…',
          width: '240px',
        }
      ),
      q = searchSelect(
        [],
        W,
        async (a) => {
          await settings.patch({
            currency: {
              base: a,
              baseChosen: true,
            },
          });
          clear(root);
          l.mount(root);
        },
        {
          placeholder: 'Ваша валюта…',
          width: '220px',
        }
      ),
      y = (() => {
        try {
          return new Intl.DisplayNames(['ru'], {
            type: 'currency',
          });
        } catch {
          return null;
        }
      })(),
      H = (a) => {
        try {
          const d = y?.of(a.toUpperCase());
          return d && d.toUpperCase() !== a.toUpperCase() ? d : '';
        } catch {
          return '';
        }
      },
      c = (a) => a.toUpperCase() + ' — ' + (H(a) || z[a] || '');
    async function Q() {
      const a = await api.get('/currency/rates?base=' + W);
      P = a.rates;
      n = a;
      M.textContent =
        'Курсы на ' +
        a.date +
        (a.offline ? ' (офлайн, из кэша)' : '') +
        ' · ' +
        Object.keys(P).length +
        ' валют и криптовалют';
    }
    async function r(a, d) {
      if (a === W) return P[d];
      if (d === W) return 1 / P[a];
      return P[d] / P[a];
    }
    async function K() {
      const a = await r(j, g);
      if (!a) {
        curResultElement.textContent = '—';
        return;
      }
      curResultElement.textContent = fmt(S * a) + ' ' + g.toUpperCase();
      U.textContent =
        '1 ' +
        j.toUpperCase() +
        ' = ' +
        fmt(a) +
        ' ' +
        g.toUpperCase() +
        ' · 1 ' +
        g.toUpperCase() +
        ' = ' +
        fmt(1 / a) +
        ' ' +
        j.toUpperCase();
    }
    async function Z() {
      clear(
        curChartElement,
        h('span', {
          class: 'spinner',
        })
      );
      try {
        const a = await api.get('/currency/history?from=' + j + '&to=' + g + '&days=' + x);
        if (a.length < 2)
          return clear(
            curChartElement,
            h(
              'div',
              {
                class: 'muted small',
              },
              'Нет данных истории'
            )
          );
        const d = a.map((N) => N.rate),
          C = Math.min(...d),
          L = Math.max(...d),
          w = ((d.at(-1) - d[0]) / d[0]) * 100,
          R = d.map((N) => (L === C ? 50 : ((N - C) / (L - C)) * 90 + 5));
        clear(
          curChartElement,
          h(
            'div',
            {
              class: 'row between small',
            },
            h(
              'span',
              {
                class: 'muted',
              },
              a[0].date + ' — ' + a.at(-1).date
            ),
            h(
              'b',
              {
                style: {
                  color: w >= 0 ? 'var(--ok)' : 'var(--danger)',
                },
              },
              (w >= 0 ? '▲' : '▼') + ' ' + Math.abs(w).toFixed(2) + '%'
            )
          ),
          sparkline(R, {
            max: 100,
            height: 90,
            color: w >= 0 ? '#22c55e' : '#ef4444',
            raw: d,
            times: a.map((N) => dayTime(N.date)),
            timeMode: 'date',
            signColors: true,
            label: '1 ' + j.toUpperCase(),
            fmt: (N) => fmt(N) + ' ' + g.toUpperCase(),
          }),
          h(
            'div',
            {
              class: 'row between tiny muted',
            },
            h('span', 'мин ' + fmt(C)),
            h('span', 'макс ' + fmt(L))
          )
        );
      } catch (error) {
        clear(
          curChartElement,
          h(
            'div',
            {
              class: 'muted small',
            },
            error.message
          )
        );
      }
    }
    function Y() {
      K();
      Z();
    }
    function G() {
      clear(
        autoSElement,
        J.filter((a) => a !== W).map((a) => {
          const d = P[a];
          return h(
            'div',
            {
              class: 'card tight cur-fav',
              onClick: () => {
                g = a;
                u.set(a);
                Y();
              },
            },
            h(
              'div',
              {
                class: 'row between',
              },
              h('b', a.toUpperCase()),
              iconBtn(
                'star-off',
                'Убрать из избранного',
                (event) => {
                  event.stopPropagation();
                  t(a);
                },
                'ghost sm'
              )
            ),
            h(
              'div',
              {
                class: 'tiny muted ellipsis',
              },
              H(a) || z[a] || ''
            ),
            h(
              'div',
              {
                class: 'cur-fav-v',
              },
              d ? fmt(1 / d) : '—'
            ),
            h(
              'div',
              {
                class: 'tiny muted',
              },
              W.toUpperCase() + ' за 1 ' + a.toUpperCase()
            )
          );
        })
      );
    }
    function t(a) {
      J = J.includes(a) ? J.filter((d) => d !== a) : [...J, a];
      settings.patch({
        currency: {
          favorites: J,
        },
      });
      G();
      A();
    }
    function A() {
      const a = Object.entries(P)
        .filter(
          ([d]) =>
            !m ||
            d.includes(m) ||
            (z[d] || '').toLowerCase().includes(m) ||
            H(d).toLowerCase().includes(m)
        )
        .sort(
          (left, right) =>
            (J.includes(right[0]) ? 1 : 0) - (J.includes(left[0]) ? 1 : 0) ||
            left[0].localeCompare(right[0])
        )
        .slice(0, 400);
      clear(
        s,
        a.map(([d, C]) =>
          h(
            'tr',
            h(
              'td',
              iconBtn(
                J.includes(d) ? 'star' : 'star',
                'Избранное',
                () => t(d),
                J.includes(d) ? 'ghost sm cur-star on' : 'ghost sm cur-star'
              )
            ),
            h('td', h('b', d.toUpperCase())),
            h(
              'td',
              {
                class: 'dim',
              },
              H(d) || z[d] || ''
            ),
            h(
              'td',
              {
                class: 'num mono',
              },
              fmt(C)
            ),
            h(
              'td',
              {
                class: 'num mono muted',
              },
              fmt(1 / C)
            ),
            h(
              'td',
              btn('', {
                icon: 'arrow-right-left',
                cls: 'sm ghost icon',
                title: 'В конвертер',
                onClick: () => {
                  g = d;
                  u.set(d);
                  Y();
                  root.scrollTo({
                    top: 0,
                    behavior: 'smooth',
                  });
                },
              })
            )
          )
        )
      );
    }
    function v() {
      const a = Object.keys(P)
          .concat(W)
          .filter((C, L, w) => w.indexOf(C) === L)
          .sort(
            (left, right) =>
              (J.includes(right) ? 1 : 0) - (J.includes(left) ? 1 : 0) || left.localeCompare(right)
          ),
        d = a.map((C) => [
          C,
          '' + (J.includes(C) ? '★ ' : '') + c(C),
          (z[C] || '') + ' ' + H(C) + ' ' + (RU_ALIASES[C] || ''),
        ]);
      for (const C of [I, u, q]) C.setOptions(d);
      I.set(j);
      u.set(g);
      q.set(W);
    }
    clear(
      root,
      pageHead('coins', 'Валютный менеджер', null, [
        M,
        h(
          'span',
          {
            class: 'small muted',
          },
          'Ваша валюта'
        ),
        q,
        btn('Обновить', {
          icon: 'refresh-cw',
          onClick: () => V(true),
        }),
      ]),
      h(
        'div',
        {
          class: 'grid c2',
        },
        h(
          'div',
          {
            class: 'card',
          },
          h('h3', 'Конвертер'),
          h(
            'div',
            {
              class: 'row',
            },
            X,
            I
          ),
          h(
            'div',
            {
              class: 'row',
              style: {
                justifyContent: 'center',
                margin: '6px 0',
              },
            },
            iconBtn('arrow-down-up', 'Поменять', () => {
              [j, g] = [g, j];
              I.set(j);
              u.set(g);
              Y();
            })
          ),
          h(
            'div',
            {
              class: 'row',
            },
            h(
              'div',
              {
                class: 'grow',
              },
              curResultElement
            ),
            u
          ),
          U,
          h(
            'div',
            {
              class: 'row mt-s',
            },
            btn('Копировать результат', {
              cls: 'sm',
              icon: 'copy',
              onClick: () => copy(curResultElement.textContent),
            })
          )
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
            h(
              'h3',
              {
                style: {
                  margin: 0,
                },
              },
              'Динамика курса'
            ),
            seg(
              [
                ['7', '7 дн'],
                ['30', '30 дн'],
                ['90', '90 дн'],
                ['365', 'Год'],
              ],
              String(x),
              (a) => {
                x = +a;
                Z();
              }
            )
          ),
          curChartElement
        )
      ),
      h(
        'h2',
        {
          class: 'mt',
        },
        'Избранное'
      ),
      autoSElement,
      h(
        'div',
        {
          class: 'row mt mb',
        },
        h(
          'h2',
          {
            style: {
              margin: 0,
            },
          },
          'Все курсы'
        ),
        h(
          'span',
          {
            class: 'muted small',
          },
          'относительно 1 ' + W.toUpperCase()
        ),
        h('div', {
          class: 'grow',
        }),
        h(
          'div',
          {
            class: 'search-box',
            style: {
              width: '260px',
            },
          },
          icon('search'),
          input({
            placeholder: 'Код или название…',
            onInput: debounce((a) => {
              m = a.toLowerCase();
              A();
            }, 150),
          })
        )
      ),
      h(
        'div',
        {
          class: 'card tight',
          style: {
            padding: 0,
          },
        },
        h(
          'table',
          {
            class: 'table',
          },
          h(
            'thead',
            h(
              'tr',
              h('th', ''),
              h('th', 'Код'),
              h('th', 'Валюта'),
              h(
                'th',
                {
                  class: 'num',
                },
                'За 1 ' + W.toUpperCase()
              ),
              h(
                'th',
                {
                  class: 'num',
                },
                '1 ед. в ' + W.toUpperCase()
              ),
              h('th', '')
            )
          ),
          s
        )
      )
    );
    async function V() {
      try {
        z = await api.get('/currency/names').catch(() => ({}));
        await Q();
        v();
        G();
        A();
        Y();
      } catch (error) {
        toast('Курсы недоступны', error.message, 'error');
      }
    }
    await V();
  },
};
