import { api } from '../api.js';
import {
  h,
  clear,
  icon,
  btn,
  iconBtn,
  pageHead,
  guard,
  toast,
  modal,
  copy,
  confirmDialog,
  select,
} from '../ui.js';
import { CATEGORIES, parse, specs, SOURCE_NOTE } from '../pcbuilder-data.js';
const COL = 'pcbuilds',
  PAGE = 48;
let money = {
  cur: 'RUB',
  rate: 1,
};
const rub = (D) => {
    const W = (D || 0) * money.rate;
    if (money.cur === 'RUB') return '~' + Math.round(W).toLocaleString('ru-RU') + ' ₽';
    try {
      return (
        '~' +
        W.toLocaleString('ru-RU', {
          style: 'currency',
          currency: money.cur,
          maximumFractionDigits: 0,
        })
      );
    } catch {
      return '~' + Math.round(W) + ' ' + money.cur;
    }
  },
  foreignNote = () =>
    money.cur === 'RUB'
      ? ''
      : ' Цены российского магазина пересчитаны в ' +
        money.cur +
        ' по курсу — это ориентир: в местных магазинах цены другие, их видно по кнопке «Открыть в магазине».',
  E = encodeURIComponent,
  SHOPS_BY_COUNTRY = {
    RU: [
      ['DNS', (D) => 'https://www.dns-shop.ru/search/?q=' + E(D)],
      ['Яндекс Маркет', (D) => 'https://market.yandex.ru/search?text=' + E(D)],
      ['Ситилинк', (D) => 'https://www.citilink.ru/search/?text=' + E(D)],
      ['Ozon', (D) => 'https://www.ozon.ru/search/?text=' + E(D)],
    ],
    BY: [
      ['Onliner', (D) => 'https://catalog.onliner.by/search?query=' + E(D)],
      ['21vek', (D) => 'https://www.21vek.by/search/?term=' + E(D)],
      ['Ozon', (D) => 'https://www.ozon.by/search/?text=' + E(D)],
    ],
    KZ: [
      ['Kaspi', (D) => 'https://kaspi.kz/shop/search/?text=' + E(D)],
      ['Shop.kz', (D) => 'https://shop.kz/search/?q=' + E(D)],
      ['Technodom', (D) => 'https://www.technodom.kz/search?recruitFinalText=' + E(D)],
      ['Ozon', (D) => 'https://www.ozon.kz/search/?text=' + E(D)],
    ],
    UA: [
      ['Hotline', (D) => 'https://hotline.ua/sr/?q=' + E(D)],
      ['Rozetka', (D) => 'https://rozetka.com.ua/search/?text=' + E(D)],
    ],
    UZ: [
      ['Uzum Market', (D) => 'https://uzum.uz/ru/search?query=' + E(D)],
      ['Mediapark', (D) => 'https://mediapark.uz/search?q=' + E(D)],
      ['Wildberries', (D) => 'https://www.wildberries.uz/catalog/0/search.aspx?search=' + E(D)],
    ],
    KG: [
      ['Sulpak', (D) => 'https://www.sulpak.kg/search?query=' + E(D)],
      ['Wildberries', (D) => 'https://www.wildberries.kg/catalog/0/search.aspx?search=' + E(D)],
    ],
    TJ: [
      ['Wildberries', (D) => 'https://www.wildberries.tj/catalog/0/search.aspx?search=' + E(D)],
      ['Ozon', (D) => 'https://www.ozon.ru/search/?text=' + E(D)],
    ],
    AM: [
      ['Zigzag', (D) => 'https://www.zigzag.am/ru/catalogsearch/result/?q=' + E(D)],
      ['Wildberries', (D) => 'https://www.wildberries.am/catalog/0/search.aspx?search=' + E(D)],
    ],
    GE: [
      ['Zoommer', (D) => 'https://zoommer.ge/en/search?q=' + E(D)],
      ['Alta', (D) => 'https://alta.ge/search?q=' + E(D)],
    ],
    AZ: [
      ['Kontakt Home', (D) => 'https://kontakt.az/catalogsearch/result/?q=' + E(D)],
      ['Amazon', (D) => 'https://www.amazon.de/s?k=' + E(D)],
    ],
    MD: [
      ['Darwin', (D) => 'https://darwin.md/ru/search?search=' + E(D)],
      ['PandaShop', (D) => 'https://www.pandashop.md/ru/search/?text=' + E(D)],
    ],
    DE: [
      ['Geizhals', (D) => 'https://geizhals.de/?fs=' + E(D)],
      ['idealo', (D) => 'https://www.idealo.de/preisvergleich/MainSearchProductCategory.html?q=' + E(D)],
      ['Mindfactory', (D) => 'https://www.mindfactory.de/search_result.php?search_query=' + E(D)],
      ['Amazon', (D) => 'https://www.amazon.de/s?k=' + E(D)],
    ],
    AT: [
      ['Geizhals', (D) => 'https://geizhals.at/?fs=' + E(D)],
      ['Amazon', (D) => 'https://www.amazon.de/s?k=' + E(D)],
    ],
    CH: [
      ['Toppreise', (D) => 'https://www.toppreise.ch/produktsuche?q=' + E(D)],
      ['Digitec', (D) => 'https://www.digitec.ch/de/search?q=' + E(D)],
    ],
    PL: [
      ['Ceneo', (D) => 'https://www.ceneo.pl/;szukaj-' + E(D)],
      ['x-kom', (D) => 'https://www.x-kom.pl/szukaj?q=' + E(D)],
      ['Morele', (D) => 'https://www.morele.net/wyszukiwarka/?q=' + E(D)],
    ],
    CZ: [
      ['Heureka', (D) => 'https://www.heureka.cz/?h%5Bfraze%5D=' + E(D)],
      ['Alza', (D) => 'https://www.alza.cz/search.htm?exps=' + E(D)],
    ],
    SK: [
      ['Heureka', (D) => 'https://www.heureka.sk/?h%5Bfraze%5D=' + E(D)],
      ['Alza', (D) => 'https://www.alza.sk/search.htm?exps=' + E(D)],
    ],
    HU: [
      ['Árukereső', (D) => 'https://www.arukereso.hu/CategorySearch.php?st=' + E(D)],
      ['eMAG', (D) => 'https://www.emag.hu/search/' + E(D)],
    ],
    RO: [
      ['Compari', (D) => 'https://www.compari.ro/CategorySearch.php?st=' + E(D)],
      ['eMAG', (D) => 'https://www.emag.ro/search/' + E(D)],
    ],
    BG: [
      ['eMAG', (D) => 'https://www.emag.bg/search/' + E(D)],
      ['Pazaruvaj', (D) => 'https://www.pazaruvaj.com/CategorySearch.php?st=' + E(D)],
    ],
    RS: [
      ['KupujemProdajem', (D) => 'https://www.kupujemprodajem.com/pretraga?keywords=' + E(D)],
      ['Amazon', (D) => 'https://www.amazon.de/s?k=' + E(D)],
    ],
    GR: [['Skroutz', (D) => 'https://www.skroutz.gr/search?keyphrase=' + E(D)]],
    TR: [
      ['Akakçe', (D) => 'https://www.akakce.com/arama/?q=' + E(D)],
      ['Hepsiburada', (D) => 'https://www.hepsiburada.com/ara?q=' + E(D)],
    ],
    GB: [
      ['PriceSpy', (D) => 'https://pricespy.co.uk/search?search=' + E(D)],
      ['Scan', (D) => 'https://www.scan.co.uk/search?q=' + E(D)],
      ['Amazon', (D) => 'https://www.amazon.co.uk/s?k=' + E(D)],
    ],
    IE: [
      ['Amazon', (D) => 'https://www.amazon.co.uk/s?k=' + E(D)],
      ['Geizhals', (D) => 'https://geizhals.eu/?fs=' + E(D)],
    ],
    FR: [
      ['LDLC', (D) => 'https://www.ldlc.com/recherche/' + E(D) + '/'],
      ['Amazon', (D) => 'https://www.amazon.fr/s?k=' + E(D)],
    ],
    BE: [
      ['Tweakers', (D) => 'https://tweakers.net/zoeken/?keyword=' + E(D)],
      ['Amazon', (D) => 'https://www.amazon.com.be/s?k=' + E(D)],
    ],
    NL: [
      ['Tweakers', (D) => 'https://tweakers.net/zoeken/?keyword=' + E(D)],
      ['Amazon', (D) => 'https://www.amazon.nl/s?k=' + E(D)],
    ],
    ES: [
      ['PcComponentes', (D) => 'https://www.pccomponentes.com/buscar/?query=' + E(D)],
      ['Amazon', (D) => 'https://www.amazon.es/s?k=' + E(D)],
    ],
    PT: [
      ['KuantoKusta', (D) => 'https://www.kuantokusta.pt/search?q=' + E(D)],
      ['Amazon', (D) => 'https://www.amazon.es/s?k=' + E(D)],
    ],
    IT: [
      ['Trovaprezzi', (D) => 'https://www.trovaprezzi.it/prezzi_' + E(D) + '.aspx'],
      ['Amazon', (D) => 'https://www.amazon.it/s?k=' + E(D)],
    ],
    SE: [
      ['Prisjakt', (D) => 'https://www.prisjakt.nu/search?search=' + E(D)],
      ['Komplett', (D) => 'https://www.komplett.se/search?q=' + E(D)],
    ],
    NO: [
      ['Prisjakt', (D) => 'https://www.prisjakt.no/search?search=' + E(D)],
      ['Komplett', (D) => 'https://www.komplett.no/search?q=' + E(D)],
    ],
    DK: [
      ['Pricerunner', (D) => 'https://www.pricerunner.dk/results?q=' + E(D)],
      ['Komplett', (D) => 'https://www.komplett.dk/search?q=' + E(D)],
    ],
    FI: [
      ['Hinta.fi', (D) => 'https://hinta.fi/haku?q=' + E(D)],
      ['Verkkokauppa', (D) => 'https://www.verkkokauppa.com/fi/search?query=' + E(D)],
    ],
    EE: [
      ['Hinnavaatlus', (D) => 'https://www.hinnavaatlus.ee/search/?query=' + E(D)],
      ['Kaup24', (D) => 'https://www.kaup24.ee/et/search?q=' + E(D)],
    ],
    LV: [
      ['1a.lv', (D) => 'https://www.1a.lv/search?q=' + E(D)],
      ['Salidzini', (D) => 'https://www.salidzini.lv/cena?q=' + E(D)],
    ],
    LT: [
      ['Pigu', (D) => 'https://pigu.lt/lt/search?q=' + E(D)],
      ['Kaina24', (D) => 'https://www.kaina24.lt/search?q=' + E(D)],
    ],
    US: [
      ['Newegg', (D) => 'https://www.newegg.com/p/pl?d=' + E(D)],
      ['Amazon', (D) => 'https://www.amazon.com/s?k=' + E(D)],
    ],
    CA: [
      ['Newegg', (D) => 'https://www.newegg.ca/p/pl?d=' + E(D)],
      ['Amazon', (D) => 'https://www.amazon.ca/s?k=' + E(D)],
    ],
    IL: [
      ['Zap', (D) => 'https://www.zap.co.il/search.aspx?keyword=' + E(D)],
      ['Amazon', (D) => 'https://www.amazon.com/s?k=' + E(D)],
    ],
    AE: [
      ['Amazon', (D) => 'https://www.amazon.ae/s?k=' + E(D)],
      ['Noon', (D) => 'https://www.noon.com/uae-en/search/?q=' + E(D)],
    ],
  },
  CIS = new Set(['TM']),
  SHOPS_CIS = [
    ['Ozon', (D) => 'https://www.ozon.ru/search/?text=' + E(D)],
    ['Wildberries', (D) => 'https://www.wildberries.ru/catalog/0/search.aspx?search=' + E(D)],
  ],
  SHOPS_EU = [
    ['Geizhals', (D) => 'https://geizhals.eu/?fs=' + E(D)],
    ['Amazon', (D) => 'https://www.amazon.de/s?k=' + E(D)],
  ];
let country = 'RU';
const loadCountry = () =>
    api
      .get('/region')
      .then(async (D) => {
        country = D?.current?.country || 'RU';
        const W = (D?.current?.currency || 'RUB').toUpperCase();
        if (W === 'RUB') {
          money = {
            cur: W,
            rate: 1,
          };
          return;
        }
        const J = await api.get('/currency/convert?from=rub&to=' + W.toLowerCase()).catch(() => null);
        money = J?.rate
          ? {
              cur: W,
              rate: J.rate,
            }
          : {
              cur: 'RUB',
              rate: 1,
            };
      })
      .catch(() => {}),
  shopList = () => SHOPS_BY_COUNTRY[country] || (CIS.has(country) ? SHOPS_CIS : SHOPS_EU),
  empty = () => ({
    id: null,
    name: 'Моя сборка',
    parts: {
      storage: [],
    },
  }),
  get = (D, W) => (W === 'storage' ? D.parts.storage || [] : D.parts[W] || null);
export function powerOf(D) {
  const W = get(D, 'cpu'),
    J = get(D, 'gpu');
  return (W?.power || 0) + (J?.tdp || 0) + 60 + get(D, 'storage').length * 8;
}
export function incompat(D, W, J) {
  const z = {
    ...J,
    parts: {
      ...J.parts,
    },
  };
  if (D !== 'storage') z.parts[D] = W;
  const P = get(z, 'cpu'),
    n = get(z, 'mobo'),
    S = get(z, 'ram'),
    j = get(z, 'gpu'),
    g = get(z, 'cooler'),
    m = get(z, 'psu'),
    X = get(z, 'case');
  if (P && n && P.socket !== n.socket) return 'сокет ' + P.socket + ' ≠ ' + n.socket;
  if (S && n && S.type !== n.memory) return 'плата под ' + n.memory + ', а память ' + S.type;
  if (S && n && S.modules > n.slots) return S.modules + ' модуля, а у платы ' + n.slots + ' слота';
  if (P && S && P.socket === 'AM4' && S.type !== 'DDR4') return 'AM4 работает только с DDR4';
  if ((P?.socket === 'AM5' || P?.socket === 'LGA1851') && S && S.type !== 'DDR5')
    return P.socket + ' работает только с DDR5';
  if (n && X && !X.forms.includes(n.form))
    return 'плата ' + n.form + ' не влезет в корпус (' + X.forms.join('/') + ')';
  if (j?.length && X?.gpuMax && j.length > X.gpuMax)
    return 'видеокарта ' + j.length + ' мм, в корпус влезает до ' + X.gpuMax + ' мм';
  if (g && P && !g.sockets.includes(P.socket)) return 'кулер не ставится на ' + P.socket;
  if (g?.kind === 'air' && g.height && X?.coolerMax && g.height > X.coolerMax)
    return 'кулер ' + g.height + ' мм, в корпус влезает до ' + X.coolerMax + ' мм';
  if (m && X && !X.psuForms.includes(m.form)) return 'корпус под БП ' + X.psuForms.join('/');
  if (m && m.watt < powerOf(z)) return 'мало мощности: нужно от ' + powerOf(z) + ' Вт';
  if (D === 'storage' && n) {
    const F = [...get(J, 'storage'), W];
    if (F.filter((U) => U.kind === 'nvme').length > n.m2) return 'у платы ' + n.m2 + ' слот(а) M.2';
  }
  return null;
}
export function review(D) {
  const W = {
      errors: [],
      warnings: [],
      ok: [],
    },
    J = get(D, 'cpu'),
    z = get(D, 'mobo'),
    P = get(D, 'ram'),
    n = get(D, 'gpu'),
    S = get(D, 'cooler'),
    j = get(D, 'psu'),
    g = get(D, 'case'),
    m = get(D, 'storage');
  for (const X of CATEGORIES)
    if (X.required && (X.id === 'storage' ? !m.length : !get(D, X.id)))
      W.errors.push('Не выбрано: ' + X.title.toLowerCase());
  for (const F of CATEGORIES) {
    const U = F.id === 'storage' ? m : get(D, F.id) ? [get(D, F.id)] : [];
    for (const f of U) {
      const i =
          F.id === 'storage'
            ? {
                ...D,
                parts: {
                  ...D.parts,
                  storage: m.filter((M) => M !== f),
                },
              }
            : D,
        s = incompat(F.id, f, i);
      if (s && !W.errors.includes(f.name + ': ' + s)) W.errors.push(f.name + ': ' + s);
    }
  }
  if (J && !J.igpu && !n)
    W.errors.push('У ' + J.name + ' нет встроенной графики — без видеокарты не будет изображения');
  if (J && !J.cooler && !S) W.errors.push(J.name + ' — без кулера в комплекте, выберите охлаждение');
  if (J && S?.tdp && S.tdp < J.power)
    W.warnings.push(
      'Кулер рассчитан на ' +
        S.tdp +
        ' Вт, процессор под нагрузкой до ' +
        J.power +
        ' Вт — возможен перегрев и сброс частот'
    );
  if (J && !S && J.cooler && J.power > 120)
    W.warnings.push('Комплектный кулер слабоват для такого процессора под нагрузкой');
  if (n && !n.length)
    W.warnings.push('У ' + n.name + ' магазин не указал длину — проверьте, что она влезет в корпус');
  if (S?.kind === 'aio' && g)
    W.warnings.push(
      'Проверьте, что в корпус ' +
        g.name +
        ' ставится радиатор СЖО' +
        (S.radiator ? ' ' + S.radiator + ' мм' : '')
    );
  if (S?.kind === 'air' && (!S.height || !g?.coolerMax) && g)
    W.warnings.push('Высоту кулера и корпуса магазин указал не полностью — сверьте, что кулер влезет');
  const x = powerOf(D);
  if (j) {
    const M = Math.ceil((x * 1.3) / 50) * 50;
    if (j.watt >= x && j.watt < M)
      W.warnings.push(
        'Блок питания ' +
          j.watt +
          ' Вт работает почти на пределе (нагрузка ~' +
          x +
          ' Вт) — лучше от ' +
          M +
          ' Вт'
      );
    else {
      if (j.watt >= M) W.ok.push('Блок питания с запасом: ' + j.watt + ' Вт при нагрузке ~' + x + ' Вт');
    }
    if (n?.plug === '12V-2x6' && !j.native12v)
      W.warnings.push(
        n.name +
          ' питается разъёмом 12V-2x6 — у этого БП его может не быть, понадобится переходник из комплекта видеокарты'
      );
  }
  if (P && P.modules === 1)
    W.warnings.push('Один модуль памяти — двухканальный режим не работает, лучше комплект из двух');
  if (z && !z.wifi) W.ok.push('Wi-Fi на плате нет — подключение кабелем или отдельный адаптер');
  if (J && z && P && J.socket === z.socket && P.type === z.memory)
    W.ok.push('Процессор, плата и память совместимы (' + J.socket + ', ' + P.type + ')');
  if (n?.length && g?.gpuMax && n.length <= g.gpuMax)
    W.ok.push('Видеокарта влезает в корпус: ' + n.length + ' из ' + g.gpuMax + ' мм');
  return W;
}
export function total(D) {
  let W = 0;
  for (const J of CATEGORIES) {
    if (J.id === 'storage') {
      for (const z of get(D, 'storage')) W += z.price || 0;
    } else {
      if (get(D, J.id)) W += get(D, J.id).price || 0;
    }
  }
  return W;
}
const SVG_NS = 'http://www.w3.org/2000/svg';
function art(D, W) {
  const J =
      D === 'cpu'
        ? W.brand === 'AMD'
          ? '#ed1c24'
          : '#0071c5'
        : D === 'gpu'
          ? {
              NVIDIA: '#76b900',
              AMD: '#ed1c24',
              Intel: '#0071c5',
            }[W.vendor]
          : 'var(--accent)',
    z = (m, x, X = []) => {
      const element = document.createElementNS(SVG_NS, m);
      for (const [U, f] of Object.entries(x)) element.setAttribute(U, f);
      for (const M of X) element.appendChild(M);
      return element;
    },
    P = (m, X, F, U = 11, f = '#fff', M = 700) => {
      const I = z('text', {
        x: m,
        y: X,
        'font-size': U,
        fill: f,
        'font-weight': M,
        'text-anchor': 'middle',
        'font-family': 'Segoe UI, sans-serif',
      });
      I.textContent = F;
      return I;
    },
    S = [],
    j = '#1d2130',
    g = '#3a4156';
  switch (D) {
    case 'cpu':
      S.push(
        z('rect', {
          x: 30,
          y: 10,
          width: 60,
          height: 60,
          rx: 6,
          fill: '#b9bdc7',
        }),
        z('rect', {
          x: 38,
          y: 18,
          width: 44,
          height: 44,
          rx: 4,
          fill: '#d7dae1',
          stroke: '#9aa0ad',
        }),
        P(60, 38, W.brand, 10, J),
        P(
          60,
          52,
          W.name
            .replace(/^(AMD|Intel) /, '')
            .replace('Core ', '')
            .slice(0, 14),
          7,
          '#222',
          600
        )
      );
      break;
    case 'mobo':
      S.push(
        z('rect', {
          x: 25,
          y: 6,
          width: 70,
          height: 68,
          rx: 3,
          fill: '#11151f',
          stroke: g,
        }),
        z('rect', {
          x: 40,
          y: 16,
          width: 22,
          height: 22,
          fill: '#2b3142',
          stroke: '#596179',
        }),
        ...[0, 1, 2, 3].slice(0, W.slots).map((m) =>
          z('rect', {
            x: 70 + m * 5,
            y: 12,
            width: 3,
            height: 32,
            fill: '#566',
          })
        ),
        z('rect', {
          x: 32,
          y: 50,
          width: 56,
          height: 4,
          fill: '#556',
        }),
        z('rect', {
          x: 32,
          y: 60,
          width: 56,
          height: 4,
          fill: '#556',
        }),
        P(60, 80, W.form, 8, '#9aa3b5', 600)
      );
      break;
    case 'ram':
      for (let m = 0; m < Math.min(W.modules, 4); m++)
        S.push(
          z('rect', {
            x: 20 + m * 10,
            y: 14 + m * 4,
            width: 80,
            height: 22,
            rx: 2,
            fill: W.type === 'DDR5' ? '#2a2f40' : '#1f3a2a',
            stroke: '#596179',
          })
        );
      S.push(P(60, 70, W.type + ' · ' + W.size + ' ГБ', 9, '#cfd5e2', 600));
      break;
    case 'gpu': {
      const x = W.length >= 300 ? 3 : 2;
      S.push(
        z('rect', {
          x: 8,
          y: 20,
          width: 104,
          height: 40,
          rx: 6,
          fill: j,
          stroke: g,
        }),
        z('rect', {
          x: 8,
          y: 60,
          width: 60,
          height: 4,
          fill: '#c9a227',
        })
      );
      for (let X = 0; X < x; X++) {
        const F = 8 + (104 / (x + 1)) * (X + 1);
        S.push(
          z('circle', {
            cx: F,
            cy: 40,
            r: x === 3 ? 14 : 16,
            fill: '#11141c',
            stroke: '#4a5168',
          }),
          z('circle', {
            cx: F,
            cy: 40,
            r: 4,
            fill: J,
          })
        );
      }
      S.push(P(60, 77, W.vendor + ' · ' + W.vram + ' ГБ', 8, '#9aa3b5', 600));
      break;
    }
    case 'storage':
      if (W.kind === 'nvme')
        S.push(
          z('rect', {
            x: 12,
            y: 30,
            width: 96,
            height: 20,
            rx: 2,
            fill: '#13261b',
            stroke: '#3b6b4c',
          }),
          z('rect', {
            x: 24,
            y: 34,
            width: 22,
            height: 12,
            fill: '#222',
          }),
          z('rect', {
            x: 52,
            y: 34,
            width: 22,
            height: 12,
            fill: '#222',
          })
        );
      else
        S.push(
          z('rect', {
            x: 30,
            y: 12,
            width: 60,
            height: 52,
            rx: 5,
            fill: j,
            stroke: g,
          })
        );
      S.push(P(60, 78, W.size >= 1000 ? W.size / 1000 + ' ТБ' : W.size + ' ГБ', 9, '#cfd5e2', 600));
      break;
    case 'cooler':
      if (W.kind === 'aio') {
        const U = W.radiator / 120 > 2 ? 3 : 2;
        S.push(
          z('rect', {
            x: 10,
            y: 14,
            width: 100,
            height: 30,
            rx: 4,
            fill: j,
            stroke: g,
          })
        );
        for (let f = 0; f < U; f++)
          S.push(
            z('circle', {
              cx: 10 + (100 / (U + 1)) * (f + 1),
              cy: 29,
              r: 12,
              fill: '#11141c',
              stroke: '#4a5168',
            })
          );
        S.push(
          z('circle', {
            cx: 60,
            cy: 62,
            r: 10,
            fill: '#2b3142',
            stroke: '#596179',
          })
        );
      } else {
        for (let M = 0; M < 9; M++)
          S.push(
            z('rect', {
              x: 34,
              y: 10 + M * 6,
              width: 52,
              height: 3,
              fill: '#aab0bd',
            })
          );
        S.push(
          z('circle', {
            cx: 60,
            cy: 36,
            r: 20,
            fill: 'none',
            stroke: '#4a5168',
            'stroke-width': 3,
          })
        );
      }
      break;
    case 'psu':
      S.push(
        z('rect', {
          x: 18,
          y: 14,
          width: 84,
          height: 52,
          rx: 4,
          fill: j,
          stroke: g,
        }),
        z('circle', {
          cx: 60,
          cy: 40,
          r: 20,
          fill: '#11141c',
          stroke: '#4a5168',
        }),
        P(60, 78, W.watt + ' Вт', 9, '#cfd5e2', 600)
      );
      break;
    case 'case':
      S.push(
        z('rect', {
          x: 34,
          y: 4,
          width: 52,
          height: 72,
          rx: 4,
          fill: j,
          stroke: g,
        }),
        z('rect', {
          x: 40,
          y: 10,
          width: 40,
          height: 50,
          rx: 2,
          fill: 'color-mix(in srgb, var(--accent) 22%, #0d1018)',
        }),
        z('circle', {
          cx: 74,
          cy: 68,
          r: 2,
          fill: J,
        })
      );
      break;
    default:
  }
  return z(
    'svg',
    {
      viewBox: '0 0 120 84',
      class: 'pcb-art',
    },
    S
  );
}
function artBox(D, W) {
  const element = h('div', {
    class: ['pcb-art-box', W.img && 'photo'],
  });
  if (!W.img) return (element.appendChild(art(D, W)), element);
  const z = h('img', {
    src: W.img,
    alt: '',
    loading: 'lazy',
    referrerPolicy: 'no-referrer',
    onError: () => {
      z.remove();
      element.classList.remove('photo');
      element.prepend(art(D, W));
    },
  });
  element.append(z);
  return element;
}
const catalog = {};
async function loadCat(D, W = '') {
  const J = (catalog[D] ||= {
    items: [],
    loading: false,
  });
  if (J.loading || (J.items.length && !W)) return J;
  if (W === 'refresh') W = '';
  J.loading = W === 'more' ? 'more' : true;
  J.error = null;
  try {
    const z = await api.get(
      '/pcparts/' + D + (W === 'force' ? '?force=true' : W === 'more' ? '?more=true' : '')
    );
    J.items = (z.items || []).map((P) => parse(D, P)).filter(Boolean);
    J.updated = z.updated;
    J.complete = z.complete !== false;
    J.notice = z.notice || null;
  } catch (error) {
    J.error = error.message || String(error);
  } finally {
    J.loading = false;
  }
  return J;
}
async function searchShop(D, W) {
  const J = (catalog[D] ||= {
      items: [],
      loading: false,
    }),
    z = await api.get('/pcparts/' + D + '/search?q=' + encodeURIComponent(W)),
    P = new Set(J.items.map((S) => S.id));
  let n = 0;
  for (const S of z || []) {
    const j = parse(D, S);
    j && !P.has(j.id) && (J.items.push(j), P.add(j.id), n++);
  }
  return n;
}
export default {
  async mount(root) {
    await loadCountry();
    let W = empty(),
      J = 'cpu',
      z = false,
      P = '',
      n = 'popular',
      S = PAGE;
    const pcbSideElement = h('div', {
        class: 'pcb-side',
      }),
      pcbPickElement = h('div', {
        class: 'pcb-pick',
      }),
      pcbSumElement = h('div', {
        class: 'pcb-sum',
      }),
      pcbNameElement = h('input', {
        class: 'input pcb-name',
        value: W.name,
        onInput: (G) => {
          W.name = G.target.value;
        },
      });
    clear(
      root,
      pageHead(
        'cpu',
        'Конструктор ПК',
        'Соберите компьютер из реального каталога магазина: живые цены и фото, в списке — только совместимые с уже выбранным детали. В конце — отчёт.',
        [
          btn('Новая', {
            icon: 'file-plus',
            cls: 'sm',
            onClick: async () => {
              (await confirmDialog('Начать новую сборку? Несохранённые изменения пропадут.', {
                title: 'Новая сборка',
              })) && ((W = empty()), (pcbNameElement.value = W.name), M('cpu'));
            },
          }),
          btn('Мои сборки', {
            icon: 'folder-open',
            cls: 'sm',
            onClick: () => K(),
          }),
          btn('Сохранить', {
            icon: 'save',
            cls: 'sm',
            onClick: () => r(),
          }),
          btn('Отчёт', {
            icon: 'file-text',
            cls: 'sm primary',
            onClick: () => Y(),
          }),
        ]
      ),
      h(
        'div',
        {
          class: 'pcb',
        },
        h(
          'div',
          {
            class: 'pcb-left',
          },
          pcbNameElement,
          pcbSideElement,
          pcbSumElement,
          h(
            'div',
            {
              class: 'tiny muted',
            },
            SOURCE_NOTE + foreignNote()
          )
        ),
        pcbPickElement
      )
    );
    function X() {
      I();
      H();
      Q();
    }
    const F = api.on('pcparts.changed', async ({ cat: cat }) => {
      if (!catalog[cat] || catalog[cat].loading || !root.isConnected) return;
      await loadCat(cat, 'refresh');
      if (J === cat) (H.refreshList || H)();
    });
    let U = 0;
    function f(G) {
      clearTimeout(U);
      U = setTimeout(async () => {
        if (!root.isConnected || J !== G) return;
        await loadCat(G, 'force');
        if (J === G) H();
        if (catalog[G]?.error) f(G);
      }, 60000);
    }
    let i = 0,
      s = '';
    async function M(G) {
      J = G;
      P = '';
      S = PAGE;
      X();
      if (!catalog[G]?.items.length) {
        await loadCat(G);
        if (J === G) H();
      }
    }
    function I() {
      const G = get(W, 'cpu');
      clear(
        pcbSideElement,
        CATEGORIES.map((t) => {
          const A = t.id === 'storage' ? get(W, 'storage') : get(W, t.id) ? [get(W, t.id)] : [],
            v =
              !t.required && !(t.id === 'cooler' && G && !G.cooler) && !(t.id === 'gpu' && G && !G.igpu);
          return h(
            'div',
            {
              class: ['pcb-slot', J === t.id && 'active', A.length && 'filled'],
              onClick: () => M(t.id),
            },
            h(
              'div',
              {
                class: 'pcb-slot-ico',
              },
              icon(t.icon, 18)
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
                  class: 'tiny muted',
                },
                t.title,
                v ? ' · по желанию' : ''
              ),
              A.length
                ? A.map((V, a) =>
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
                          class: 'ellipsis grow small',
                          title: V.name,
                        },
                        V.name
                      ),
                      h(
                        'b',
                        {
                          class: 'small',
                        },
                        rub(V.price)
                      ),
                      iconBtn(
                        'x',
                        'Убрать',
                        (event) => {
                          event.stopPropagation();
                          u(t.id, a);
                        },
                        'sm ghost'
                      )
                    )
                  )
                : h(
                    'div',
                    {
                      class: 'small muted',
                    },
                    '+ выбрать'
                  )
            )
          );
        })
      );
    }
    function u(G, t) {
      if (G === 'storage') W.parts.storage.splice(t, 1);
      else delete W.parts[G];
      X();
    }
    function y(G, t) {
      const A = CATEGORIES.find((V) => V.id === G);
      if (G === 'storage') {
        if (W.parts.storage.length >= A.multi)
          return toast('Хватит накопителей', 'Не больше ' + A.multi, 'warning');
        W.parts.storage.push(t);
        return X();
      }
      W.parts[G] = t;
      const v = CATEGORIES.find(
        (V) => V.required && (V.id === 'storage' ? !W.parts.storage.length : !W.parts[V.id])
      );
      if (v) M(v.id);
      else X();
    }
    function H() {
      const G = CATEGORIES.find((d) => d.id === J),
        t = catalog[J] || {
          items: [],
          loading: true,
        },
        A = h(
          'div',
          {
            class: 'row wrap',
            style: {
              gap: '8px',
            },
          },
          h(
            'h3',
            {
              class: 'grow',
              style: {
                margin: 0,
              },
            },
            G.title
          ),
          h('input', {
            class: 'input',
            placeholder: 'Поиск: ' + G.title.toLowerCase(),
            value: P,
            onInput: (d) => {
              P = d.target.value;
              S = PAGE;
              V();
              clearTimeout(i);
              const C = P.trim();
              if (C.length < 3) return;
              const L = J;
              i = setTimeout(async () => {
                s = C;
                V();
                try {
                  await searchShop(L, C);
                } catch (error) {
                  toast('Поиск в магазине', error.message || String(error), 'warning', null, 3000);
                }
                s = '';
                if (J === L) V();
              }, 900);
            },
          }),
          select(
            [
              ['popular', 'Популярные'],
              ['cheap', 'Сначала дешёвые'],
              ['expensive', 'Сначала дорогие'],
            ],
            n,
            (d) => {
              n = d;
              V();
            }
          ),
          iconBtn(
            'refresh-cw',
            'Обновить цены из магазина',
            async () => {
              const d = loadCat(J, 'force');
              H();
              await d;
              H();
            },
            'sm ghost'
          )
        ),
        v = h('div', {
          class: 'col',
          style: {
            gap: '10px',
          },
        });
      clear(pcbPickElement, A, v);
      function V() {
        if (t.loading === true)
          return clear(
            v,
            h(
              'div',
              {
                class: 'row muted',
              },
              h('span', {
                class: 'spinner',
              }),
              'Загружаю ' + G.title.toLowerCase() + ' из каталога магазина…'
            )
          );
        if (t.error && !t.items.length)
          return (
            f(J),
            clear(
              v,
              h(
                'div',
                {
                  class: 'card col',
                },
                h(
                  'div',
                  {
                    style: {
                      color: 'var(--warn)',
                    },
                  },
                  t.error
                ),
                btn('Повторить', {
                  icon: 'refresh-cw',
                  cls: 'sm',
                  onClick: async () => {
                    const R = loadCat(J, 'force');
                    H();
                    await R;
                    H();
                  },
                })
              )
            )
          );
        const d = P.toLowerCase().split(/\s+/).filter(Boolean),
          C = (R) => {
            const N = (R.name + ' ' + (R.brief || '')).toLowerCase();
            return d.every((k) => N.includes(k));
          };
        let L = t.items
          .map((R) => ({
            p: R,
            why: incompat(J, R, W),
          }))
          .filter(({ p: R, why: why }) => (z || !why) && (!d.length || C(R)));
        if (n === 'cheap') L.sort((left, right) => left.p.price - right.p.price);
        else {
          if (n === 'expensive') L.sort((left, right) => right.p.price - left.p.price);
        }
        const length = t.items.filter((R) => incompat(J, R, W)).length;
        clear(
          v,
          t.notice
            ? h(
                'div',
                {
                  class: 'small',
                  style: {
                    color: 'var(--warn)',
                  },
                },
                t.notice
              )
            : null,
          s
            ? h(
                'div',
                {
                  class: 'row small muted',
                },
                h('span', {
                  class: 'spinner',
                }),
                'Ищу «' + s + '» во всём каталоге магазина…'
              )
            : null,
          h(
            'div',
            {
              class: 'row tiny muted wrap',
            },
            'Загружено: ' + t.items.length + (t.complete ? '' : ' (догружаю остальное в фоне)') + '. ',
            length && !z ? 'Скрыто несовместимых: ' + length + '. ' : '',
            length
              ? h(
                  'a',
                  {
                    href: '#',
                    onClick: (event) => {
                      event.preventDefault();
                      z = !z;
                      V();
                    },
                  },
                  z ? 'Скрыть несовместимые' : 'Показать почему'
                )
              : null,
            t.updated
              ? h(
                  'span',
                  ' · цены от ' +
                    new Date(t.updated).toLocaleString('ru-RU', {
                      dateStyle: 'short',
                      timeStyle: 'short',
                    })
                )
              : null
          ),
          L.length
            ? h(
                'div',
                {
                  class: 'pcb-grid',
                },
                L.slice(0, S).map(({ p: R, why: why }) => a(R, why))
              )
            : h(
                'div',
                {
                  class: 'card muted small',
                },
                d.length
                  ? 'Ничего не найдено.'
                  : 'Совместимых вариантов нет — замените уже выбранную деталь (например, корпус или плату).'
              ),
          h(
            'div',
            {
              class: 'row',
            },
            h('div', {
              class: 'grow',
            }),
            L.length > S
              ? btn('Показать ещё (' + (L.length - S) + ')', {
                  cls: 'sm',
                  onClick: () => {
                    S += PAGE;
                    V();
                  },
                })
              : null,
            !t.complete
              ? btn(t.loading === 'more' ? 'Загружаю…' : 'Загрузить ещё из магазина', {
                  cls: 'sm',
                  icon: 'download',
                  disabled: !!t.loading,
                  onClick: async () => {
                    const R = loadCat(J, 'more');
                    V();
                    await R;
                    J === G.id && ((S = Infinity), V(), (S = PAGE));
                  },
                })
              : null,
            h('div', {
              class: 'grow',
            })
          )
        );
      }
      function a(d, C) {
        const L = J === 'storage' ? W.parts.storage.some((w) => w.id === d.id) : W.parts[J]?.id === d.id;
        return h(
          'div',
          {
            class: ['pcb-card', C && 'bad', L && 'chosen'],
          },
          artBox(J, d),
          h(
            'div',
            {
              class: 'pcb-card-body',
            },
            h(
              'b',
              {
                class: 'pcb-card-name',
                title: d.name,
              },
              d.name
            ),
            h(
              'div',
              {
                class: 'pcb-specs',
              },
              specs(J, d).map((w) => h('span', w))
            ),
            C
              ? h(
                  'div',
                  {
                    class: 'tiny',
                    style: {
                      color: 'var(--danger)',
                    },
                  },
                  icon('ban', 12),
                  ' ',
                  C
                )
              : null,
            h(
              'div',
              {
                class: 'row',
                style: {
                  gap: '6px',
                  marginTop: 'auto',
                },
              },
              h(
                'b',
                {
                  class: 'grow pcb-price',
                },
                rub(d.price)
              ),
              iconBtn('shopping-cart', 'Открыть в магазине и сравнить цены', (w) => c(w, d), 'sm ghost'),
              C
                ? null
                : btn(L ? (J === 'storage' ? 'Ещё' : 'Выбрано') : 'Выбрать', {
                    cls: ['sm', !L && 'primary'].filter(Boolean).join(' '),
                    icon: L ? 'check' : 'plus',
                    onClick: () => y(J, d),
                  })
            )
          )
        );
      }
      H.refreshList = V;
      V();
    }
    function c(event, t) {
      event.stopPropagation();
      const A = t.name
        .replace(/\(.*?\)/g, '')
        .replace(/\b(OEM|BOX)\b/g, '')
        .trim();
      modal({
        title: t.name,
        icon: 'shopping-cart',
        body: h(
          'div',
          {
            class: 'col',
            style: {
              gap: '8px',
            },
          },
          t.photos?.length > 1
            ? h(
                'div',
                {
                  class: 'pcb-photos',
                },
                t.photos.map((v) =>
                  h('img', {
                    src: v,
                    alt: '',
                    loading: 'lazy',
                    referrerPolicy: 'no-referrer',
                    onError: (V) => V.target.remove(),
                  })
                )
              )
            : null,
          h(
            'div',
            {
              class: 'small',
            },
            t.brief
          ),
          h(
            'div',
            {
              class: 'row wrap',
              style: {
                gap: '6px',
              },
            },
            t.url
              ? btn('Regard — ' + rub(t.price), {
                  icon: 'external-link',
                  cls: 'sm primary',
                  onClick: () => window.omni.invoke('shell:external', t.url),
                })
              : null,
            shopList().map(([v, V]) =>
              btn(v, {
                icon: 'search',
                cls: 'sm',
                onClick: () => window.omni.invoke('shell:external', V(A)),
              })
            )
          )
        ),
        actions: [
          {
            label: 'Закрыть',
            primary: true,
          },
        ],
      });
    }
    function Q() {
      const G = review(W);
      clear(
        pcbSumElement,
        h(
          'div',
          {
            class: 'row',
          },
          h(
            'span',
            {
              class: 'grow muted small',
            },
            'Итого, примерно'
          ),
          h(
            'b',
            {
              class: 'pcb-total',
              title: 'Приблизительная сумма: цены в магазине меняются, точная — при заказе',
            },
            rub(total(W))
          )
        ),
        h(
          'div',
          {
            class: 'tiny muted',
          },
          'Сумма приблизительная — точная цена в магазине при заказе'
        ),
        h(
          'div',
          {
            class: 'row small',
          },
          h(
            'span',
            {
              class: 'grow muted',
            },
            'Потребление под нагрузкой'
          ),
          h('b', '~' + powerOf(W) + ' Вт')
        ),
        G.errors.length
          ? h(
              'div',
              {
                class: 'pcb-st bad',
              },
              icon('circle-alert', 14),
              ' ' + (G.errors.length === 1 ? G.errors[0] : 'Проблем: ' + G.errors.length + ' — в отчёте')
            )
          : G.warnings.length
            ? h(
                'div',
                {
                  class: 'pcb-st warn',
                },
                icon('triangle-alert', 14),
                ' Совместимо, замечаний: ' + G.warnings.length
              )
            : h(
                'div',
                {
                  class: 'pcb-st ok',
                },
                icon('circle-check', 14),
                ' Всё совместимо'
              )
      );
    }
    async function r() {
      const G = {
          name: (W.name || 'Сборка').trim(),
          parts: W.parts,
          total: total(W),
          updated: Date.now(),
        },
        t = await guard(() =>
          W.id ? api.put('/store/' + COL + '/' + W.id, G) : api.post('/store/' + COL, G)
        );
      t && ((W.id = t.id || W.id), toast('Сборка сохранена', G.name, 'success', null, 1500));
    }
    async function K() {
      const G = (await api.get('/store/' + COL).catch(() => [])) || [],
        t = h('div', {
          class: 'col',
          style: {
            gap: '6px',
            minWidth: '420px',
          },
        }),
        A = modal({
          title: 'Мои сборки',
          icon: 'folder-open',
          body: t,
          actions: [
            {
              label: 'Закрыть',
              primary: true,
            },
          ],
        }),
        v = (V) =>
          clear(
            t,
            V.length
              ? V.sort((left, right) => (right.updated || 0) - (left.updated || 0)).map((a) =>
                  h(
                    'div',
                    {
                      class: 'row pcb-saved',
                    },
                    h(
                      'div',
                      {
                        class: 'grow',
                      },
                      h('b', a.name),
                      h(
                        'div',
                        {
                          class: 'tiny muted',
                        },
                        rub(a.total || 0) +
                          ' · ' +
                          new Date(a.updated || 0).toLocaleString('ru-RU', {
                            dateStyle: 'short',
                            timeStyle: 'short',
                          })
                      )
                    ),
                    btn('Открыть', {
                      cls: 'sm primary',
                      onClick: () => {
                        const C = {
                          storage: [],
                          ...a.parts,
                        };
                        if (typeof C.cpu === 'string' || C.storage.some((L) => typeof L === 'string'))
                          return toast(
                            'Сборка из старого каталога',
                            'Детали нужно выбрать заново — каталог теперь живой',
                            'warning'
                          );
                        W = {
                          id: a.id,
                          name: a.name,
                          parts: C,
                        };
                        pcbNameElement.value = W.name;
                        A.close();
                        M('cpu');
                      },
                    }),
                    iconBtn(
                      'trash-2',
                      'Удалить',
                      async () => {
                        if (
                          !(await confirmDialog('Удалить сборку «' + a.name + '»?', {
                            danger: true,
                            ok: 'Удалить',
                          }))
                        )
                          return;
                        await guard(() => api.del('/store/' + COL + '/' + a.id));
                        v(V.filter((C) => C.id !== a.id));
                      },
                      'sm ghost'
                    )
                  )
                )
              : h(
                  'div',
                  {
                    class: 'muted small',
                  },
                  'Сохранённых сборок пока нет.'
                )
          );
      v(G);
    }
    function Z() {
      const G = review(W),
        t = ['Сборка ПК: ' + W.name, 'Дата: ' + new Date().toLocaleString('ru-RU'), ''];
      for (const A of CATEGORIES) {
        const v = A.id === 'storage' ? get(W, 'storage') : get(W, A.id) ? [get(W, A.id)] : [];
        for (const V of v)
          t.push(
            A.title + ': ' + V.name + ' — ' + rub(V.price),
            '   ' + specs(A.id, V).join(', '),
            V.url ? '   ' + V.url : ''
          );
      }
      t.push(
        '',
        'Итого, примерно: ' + rub(total(W)) + ' (точная сумма — в магазине при заказе)',
        'Потребление под нагрузкой: ~' + powerOf(W) + ' Вт',
        ''
      );
      if (G.errors.length)
        t.push('Проблемы (так не заработает):', ...G.errors.map((a) => ' ✗ ' + a), '');
      if (G.warnings.length) t.push('Замечания:', ...G.warnings.map((a) => ' ! ' + a), '');
      if (G.ok.length) t.push('Проверено:', ...G.ok.map((a) => ' ✓ ' + a), '');
      t.push(SOURCE_NOTE + foreignNote());
      return t.filter((d, C, L) => d !== '' || L[C - 1] !== '').join('\n');
    }
    function Y() {
      const G = review(W),
        t = [];
      for (const v of CATEGORIES) {
        const V = v.id === 'storage' ? get(W, 'storage') : get(W, v.id) ? [get(W, v.id)] : [];
        for (const a of V)
          t.push(
            h(
              'tr',
              h(
                'td',
                {
                  style: {
                    width: '64px',
                  },
                },
                a.img
                  ? h('img', {
                      src: a.img,
                      class: 'pcb-rep-img',
                      referrerPolicy: 'no-referrer',
                      onError: (d) => d.target.remove(),
                    })
                  : null
              ),
              h(
                'td',
                h(
                  'div',
                  {
                    class: 'tiny muted',
                  },
                  v.title
                ),
                h('b', a.name),
                h(
                  'div',
                  {
                    class: 'tiny muted',
                  },
                  specs(v.id, a).join(' · ')
                )
              ),
              h(
                'td',
                {
                  style: {
                    textAlign: 'right',
                    whiteSpace: 'nowrap',
                  },
                },
                rub(a.price)
              )
            )
          );
      }
      const A = (d, C, L) =>
        d.map((w) =>
          h(
            'div',
            {
              class: 'pcb-check ' + C,
            },
            icon(L, 14),
            h('span', w)
          )
        );
      modal({
        title: 'Отчёт: ' + W.name,
        icon: 'file-text',
        wide: true,
        body: h(
          'div',
          {
            class: 'col',
            style: {
              gap: '10px',
            },
          },
          t.length
            ? h(
                'table',
                {
                  class: 'pcb-report',
                },
                h(
                  'tbody',
                  t,
                  h(
                    'tr',
                    h('td'),
                    h(
                      'td',
                      h('b', 'Итого, примерно'),
                      h(
                        'div',
                        {
                          class: 'tiny muted',
                        },
                        'точная сумма — в магазине при заказе'
                      )
                    ),
                    h(
                      'td',
                      {
                        style: {
                          textAlign: 'right',
                        },
                      },
                      h('b', rub(total(W)))
                    )
                  )
                )
              )
            : h(
                'div',
                {
                  class: 'muted',
                },
                'Сборка пустая'
              ),
          h(
            'div',
            {
              class: 'small',
            },
            'Потребление под нагрузкой: ~' + powerOf(W) + ' Вт',
            get(W, 'psu') ? ' · блок питания ' + get(W, 'psu').watt + ' Вт' : ''
          ),
          ...A(G.errors, 'bad', 'circle-x'),
          ...A(G.warnings, 'warn', 'triangle-alert'),
          ...A(G.ok, 'ok', 'circle-check'),
          h(
            'div',
            {
              class: 'tiny muted',
            },
            SOURCE_NOTE + foreignNote()
          )
        ),
        actions: [
          {
            label: 'Копировать',
            onClick: () => {
              copy(Z());
              return false;
            },
          },
          {
            label: 'Сохранить в файл',
            onClick: async () => {
              const d = await window.omni.invoke('dialog:save', {
                title: 'Отчёт о сборке',
                defaultPath: (W.name || 'Сборка').replace(/[\\/:*?"<>|]/g, '_') + '.txt',
                filters: [
                  {
                    name: 'Текст',
                    extensions: ['txt'],
                  },
                ],
              });
              d &&
                (await guard(() =>
                  api.post('/fs/write', {
                    path: d,
                    text: Z(),
                  })
                ),
                toast('Отчёт сохранён', d, 'success'));
              return false;
            },
          },
          {
            label: 'Закрыть',
            primary: true,
          },
        ],
      });
    }
    M('cpu');
  },
};
