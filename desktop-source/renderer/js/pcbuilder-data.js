export const SOURCE_NOTE =
  'Цены, фото и наличие — магазин Regard (обновляются раз в 6 часов). Сравнить цены в DNS, Яндекс Маркете и Ситилинке — кнопкой корзины у детали.';
export const CATEGORIES = [
  {
    id: 'cpu',
    title: 'Процессор',
    icon: 'cpu',
    required: true,
  },
  {
    id: 'mobo',
    title: 'Материнская плата',
    icon: 'circuit-board',
    required: true,
  },
  {
    id: 'ram',
    title: 'Оперативная память',
    icon: 'memory-stick',
    required: true,
  },
  {
    id: 'gpu',
    title: 'Видеокарта',
    icon: 'gpu',
    required: false,
  },
  {
    id: 'storage',
    title: 'Накопители',
    icon: 'hard-drive',
    required: true,
    multi: 4,
  },
  {
    id: 'cooler',
    title: 'Охлаждение процессора',
    icon: 'fan',
    required: false,
  },
  {
    id: 'psu',
    title: 'Блок питания',
    icon: 'plug-zap',
    required: true,
  },
  {
    id: 'case',
    title: 'Корпус',
    icon: 'box',
    required: true,
  },
];
const num = (o, l, D = null) => {
    const W = o.exec(l);
    return W ? parseFloat(W[1].replace(',', '.')) : D;
  },
  SOCKET = (o) => {
    const l = /\b(AM5|AM4|LGA\s?1851|LGA\s?1700|LGA\s?1200)\b/i.exec(o);
    return l ? l[1].toUpperCase().replace(/\s/g, '') : null;
  },
  GPU_TDP = [
    [/RTX\s?5090/i, 575],
    [/RTX\s?5080/i, 360],
    [/RTX\s?5070\s?Ti/i, 300],
    [/RTX\s?5070/i, 250],
    [/RTX\s?5060\s?Ti/i, 180],
    [/RTX\s?5060/i, 145],
    [/RTX\s?5050/i, 130],
    [/RTX\s?4090/i, 450],
    [/RTX\s?4080/i, 320],
    [/RTX\s?4070\s?Ti/i, 285],
    [/RTX\s?4070\s?SUPER/i, 220],
    [/RTX\s?4070/i, 200],
    [/RTX\s?4060\s?Ti/i, 160],
    [/RTX\s?4060/i, 115],
    [/RTX\s?3090/i, 350],
    [/RTX\s?3080/i, 320],
    [/RTX\s?3070\s?Ti/i, 290],
    [/RTX\s?3070/i, 220],
    [/RTX\s?3060\s?Ti/i, 200],
    [/RTX\s?3060/i, 170],
    [/RTX\s?3050/i, 130],
    [/RTX\s?2080/i, 215],
    [/RTX\s?2070/i, 175],
    [/RTX\s?2060\s?Super/i, 175],
    [/RTX\s?2060/i, 160],
    [/GTX\s?1660/i, 125],
    [/GTX\s?1050/i, 75],
    [/GTX\s?1650/i, 75],
    [/GTX\s?1630/i, 75],
    [/GT\s?1030/i, 30],
    [/GT\s?730|GT\s?710/i, 25],
    [/RX\s?9070\s?XT/i, 304],
    [/RX\s?9070/i, 220],
    [/RX\s?9060\s?XT/i, 160],
    [/RX\s?7900\s?XTX/i, 355],
    [/RX\s?7900/i, 315],
    [/RX\s?7800/i, 263],
    [/RX\s?7700/i, 245],
    [/RX\s?7600/i, 165],
    [/RX\s?6750/i, 250],
    [/RX\s?6700/i, 220],
    [/RX\s?6650|RX\s?6600/i, 160],
    [/RX\s?6500|RX\s?6400/i, 75],
    [/RX\s?580|RX\s?570/i, 185],
    [/RX\s?550/i, 50],
    [/Arc\s?B580/i, 190],
    [/Arc\s?B570/i, 150],
    [/Arc\s?A770/i, 225],
    [/Arc\s?A750/i, 225],
    [/Arc\s?A380/i, 75],
    [/Arc\s?A310/i, 75],
  ],
  NEEDS_16PIN = /RTX\s?(5090|5080|5070|4090|4080|4070\s?Ti)/i;
export function parse(o, l) {
  const D = l.name || '',
    W = l.brief || '',
    J = {
      id: l.id,
      name: D,
      price: l.price,
      img: l.img,
      photos: l.photos,
      url: l.url,
      brief: W,
      popular: l.popular || 0,
    };
  switch (o) {
    case 'cpu': {
      const z = SOCKET(W);
      if (!z) return null;
      const P = num(/TDP\s(\d+)/i, W, 65),
        n = num(/макс\.\s*(\d+)/i, W),
        S = /AMD/i.test(D),
        j = /\bBOX\b/i.test(D);
      return {
        ...J,
        brand: S ? 'AMD' : 'Intel',
        socket: z,
        cores: num(/(\d+)-ядерн/i, W),
        boost: num(/Turbo:\s*(\d+)/i, W),
        tdp: P,
        power: n || Math.round(S ? P * 1.35 : P * 1.5),
        igpu: /Graphics|Vega|UHD|Iris|Radeon\s\d/i.test(W),
        cooler: j && !/\d(K|X3D|X)\b|KF\b/i.test(D),
        box: j,
      };
    }
    case 'mobo': {
      const g = SOCKET(W),
        m = /(\d+)x(DDR[45])/i.exec(W) || /(DDR[45])/i.exec(W);
      if (!g || !m) return null;
      const x = (m[2] || m[1]).toUpperCase(),
        X = m[2] ? +m[1] : 2,
        F = /^E-ATX/i.test(W)
          ? 'E-ATX'
          : /^mATX|Micro-ATX/i.test(W)
            ? 'mATX'
            : /^Mini-ITX|^ITX/i.test(W)
              ? 'ITX'
              : /^ATX/i.test(W)
                ? 'ATX'
                : /\bmATX\b/i.test(W)
                  ? 'mATX'
                  : /ITX/i.test(W)
                    ? 'ITX'
                    : 'ATX',
        U = /(\d+)xM\.2/i.exec(W) ? +/(\d+)xM\.2/i.exec(W)[1] : /M\.2/i.test(W) ? 1 : 0;
      return {
        ...J,
        socket: g,
        chipset: (/чипсет\s(?:AMD|Intel)\s(\w+)/i.exec(W) || [])[1] || '',
        form: F,
        memory: x,
        slots: X,
        maxMem: X * (x === 'DDR5' ? 64 : 32),
        m2: U,
        wifi: /Wi-?Fi/i.test(W),
      };
    }
    case 'ram': {
      if (/SO-?DIMM|Registered|RDIMM|\bECC\b|LRDIMM|ноутбук/i.test(D + ' ' + W)) return null;
      const f = (/DDR[345]/i.exec(W) || /DDR[345]/i.exec(D) || [])[0],
        i = num(/(\d+)\s?ГБ/i, W) || num(/(\d+)\s?GB/i, D);
      if (!f || !i) return null;
      return {
        ...J,
        type: f.toUpperCase(),
        size: i,
        modules: num(/(\d+)\sмодул/i, W, 1),
        speed: num(/(\d{4,5})\s?MHz/i, D) || num(/(\d{4,5})\s?МГц/i, W),
      };
    }
    case 'gpu': {
      const s = num(/длина\s(\d+)\s?мм/i, W),
        M = GPU_TDP.find(([I]) => I.test(D))?.[1] ?? null;
      if (!M) return null;
      return {
        ...J,
        vendor: /NVIDIA|GeForce|RTX|GTX/i.test(D)
          ? 'NVIDIA'
          : /Radeon|AMD|\bRX\b/i.test(D)
            ? 'AMD'
            : 'Intel',
        vram: num(/(\d+)\s?ГБ\sпамят/i, W) || num(/(\d+)GB/i, D),
        length: s,
        tdp: M,
        plug: NEEDS_16PIN.test(D) ? '12V-2x6' : '8-pin',
      };
    }
    case 'storage': {
      const I = /HDD/i.test(W),
        u = /M\.2/i.test(W),
        q = num(/(\d+)\s?ГБ/i, W);
      if (!q || /внешн/i.test(W)) return null;
      return {
        ...J,
        kind: u ? 'nvme' : 'sata',
        hdd: I,
        nvme: /NVMe/i.test(W),
        size: q,
        read: num(/чтение:\s*(\d+)/i, W),
      };
    }
    case 'cooler': {
      const y = [];
      if (/AM5/i.test(W)) y.push('AM5');
      if (/AM4/i.test(W)) y.push('AM4');
      if (/\b1700\b/.test(W)) y.push('LGA1700');
      if (/\b1851\b/.test(W)) y.push('LGA1851');
      if (/\b1200\b/.test(W)) y.push('LGA1200');
      if (!y.length) return null;
      const H = /(\d)x(120|140)\s?мм/i.exec(W),
        c = /СЖО|жидкост/i.test(W + D) || (l.section || '').includes('zidkostnoe');
      return {
        ...J,
        kind: c ? 'aio' : 'air',
        sockets: y,
        tdp: num(/TDP\s(\d+)/i, W),
        height: c ? null : num(/высота\s(\d+)/i, W),
        radiator: c && H ? +H[1] * +H[2] : null,
      };
    }
    case 'psu': {
      const Q = num(/(\d{3,4})\s?Вт/i, W) || num(/(\d{3,4})W/i, D);
      if (!Q) return null;
      return {
        ...J,
        watt: Q,
        form: /SFX/i.test(D + W) ? 'SFX' : 'ATX',
        cert: (/80\s?PLUS\s(\w+)/i.exec(W) || [])[1] || '',
        native12v: /12V-?2x6|12VHPWR|ATX\s?3/i.test(D + W),
      };
    }
    case 'case': {
      const r = [];
      if (/E-ATX/i.test(W)) r.push('E-ATX');
      if (/(^|[\s,])ATX/i.test(W.replace(/E-ATX/gi, ''))) r.push('ATX');
      if (/mATX|Micro-ATX/i.test(W)) r.push('mATX');
      if (/ITX/i.test(W)) r.push('ITX');
      if (!r.length) return null;
      return {
        ...J,
        forms: r,
        gpuMax: num(/видеокарт[а-яё]*\sдо\s(\d+)/i, W),
        coolerMax: num(/кулера\sдо\s(\d+)/i, W),
        psuForms: /SFX/i.test(W) && !/ATX\sБП|БП\sATX/i.test(W) ? ['SFX'] : ['ATX', 'SFX'],
        radiators: null,
      };
    }
    default:
      return null;
  }
}
export function specs(o, l) {
  const D = (W, J, z) => (W ? J : z);
  switch (o) {
    case 'cpu':
      return [
        l.socket,
        l.cores ? l.cores + ' ядер' : null,
        l.boost ? 'до ' + (l.boost / 1000).toFixed(1) + ' ГГц' : null,
        'до ' + l.power + ' Вт',
        D(l.igpu, 'встроенная графика', 'без графики'),
        l.box ? (l.cooler ? 'BOX, кулер в комплекте' : 'BOX') : 'OEM, без кулера',
      ].filter(Boolean);
    case 'mobo':
      return [
        l.socket,
        l.chipset,
        l.form,
        l.slots + '×' + l.memory,
        'M.2: ' + l.m2,
        D(l.wifi, 'Wi-Fi', null),
      ].filter(Boolean);
    case 'ram':
      return [l.type, l.size + ' ГБ', l.modules + ' шт.', l.speed ? l.speed + ' МГц' : null].filter(
        Boolean
      );
    case 'gpu':
      return [
        l.vram ? l.vram + ' ГБ' : null,
        l.length ? 'длина ' + l.length + ' мм' : 'длина не указана',
        '~' + l.tdp + ' Вт',
        l.plug === '12V-2x6' ? 'питание 12V-2x6' : null,
      ].filter(Boolean);
    case 'storage':
      return [
        l.hdd ? 'HDD' : l.kind === 'nvme' ? (l.nvme ? 'M.2 NVMe' : 'M.2') : 'SATA SSD',
        l.size >= 1000 ? +(l.size / 1000).toFixed(1) + ' ТБ' : l.size + ' ГБ',
        l.read ? 'чтение ' + l.read + ' МБ/с' : null,
      ].filter(Boolean);
    case 'cooler':
      return [
        l.kind === 'aio'
          ? 'СЖО' + (l.radiator ? ' ' + l.radiator + ' мм' : '')
          : 'башня' + (l.height ? ' ' + l.height + ' мм' : ''),
        l.tdp ? 'до ' + l.tdp + ' Вт' : null,
        l.sockets.join(', '),
      ].filter(Boolean);
    case 'psu':
      return [
        l.watt + ' Вт',
        l.form,
        l.cert ? '80+ ' + l.cert : null,
        l.native12v ? '12V-2x6' : null,
      ].filter(Boolean);
    case 'case':
      return [
        l.forms.join(' / '),
        l.gpuMax ? 'видеокарта до ' + l.gpuMax + ' мм' : null,
        l.coolerMax ? 'кулер до ' + l.coolerMax + ' мм' : null,
      ].filter(Boolean);
    default:
      return [];
  }
}
