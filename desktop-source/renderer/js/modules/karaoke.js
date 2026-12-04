import { api, qs } from '../api.js';
import { h, clear, icon, iconBtn, btn, toast, modal, ctxMenu, duration } from '../ui.js';
const KIND = {
    exact: 'текст этой версии',
    original: 'текст оригинала',
    other: 'другая версия',
  },
  fmtOff = (o) =>
    (o > 0 ? '+' : o < 0 ? '−' : '') +
    Math.abs(o).toLocaleString('ru-RU', {
      minimumFractionDigits: 1,
      maximumFractionDigits: 2,
    }) +
    ' с';
export function createKaraoke({ clock: clock, host: host, track: track, onToggle: onToggle }) {
  const J = (() => {
    try {
      return JSON.parse(localStorage.getItem('karaoke') || '{}');
    } catch {
      return {};
    }
  })();
  let z = J.ball ?? true;
  const P = () =>
    localStorage.setItem(
      'karaoke',
      JSON.stringify({
        ball: z,
      })
    );
  let n = false,
    S = null,
    j = [],
    g = 0,
    m = null,
    x = 0,
    X = -2,
    F = [],
    U = [];
  const karStatusElement = h('div', {
      class: 'kar-status ellipsis',
    }),
    karOffElement = h(
      'span',
      {
        class: 'kar-off mono',
        title: 'Сдвиг текста. Плюс — текст позже, минус — раньше. Сохраняется для трека',
      },
      fmtOff(0)
    ),
    element = iconBtn('circle-dot', 'Прыгающий шарик над словами', () => {
      z = !z;
      P();
      y();
    }),
    karLinesElement = h('div', {
      class: 'kar-lines',
    }),
    karBallElement = h('div', {
      class: 'kar-ball',
    }),
    karBodyElement = h(
      'div',
      {
        class: 'kar-body',
      },
      karLinesElement
    ),
    element2 = h(
      'div',
      {
        class: 'kar hidden',
        onDblclick: (p3) => {
          if (p3.target === karBodyElement || p3.target === karLinesElement) H();
        },
      },
      h(
        'div',
        {
          class: 'kar-bar',
        },
        icon('mic-vocal', 16),
        karStatusElement,
        h('div', {
          class: 'grow',
        }),
        h(
          'div',
          {
            class: 'kar-sync',
          },
          h(
            'button',
            {
              class: 'btn sm ghost',
              title: 'Текст раньше на 0,1 с',
              onClick: () => v(-0.1),
            },
            '−0,1'
          ),
          karOffElement,
          h(
            'button',
            {
              class: 'btn sm ghost',
              title: 'Текст позже на 0,1 с',
              onClick: () => v(0.1),
            },
            '+0,1'
          ),
          h(
            'button',
            {
              class: 'btn sm ghost',
              title:
                'Подстроить: нажмите в момент, когда начинают петь строку (подсвеченную или следующую) — текст выровняется по ней',
              onClick: () => V(),
            },
            icon('crosshair', 14)
          )
        ),
        element,
        iconBtn('list', 'Другой вариант текста, поиск заново, свой текст', (p3) => T(p3)),
        iconBtn('maximize', 'Во весь экран', () => H()),
        iconBtn('x', 'Закрыть караоке', () => c(false))
      ),
      karBodyElement
    );
  host.append(element2);
  function y() {
    element.classList.toggle('active', z);
    karBallElement.classList.toggle('hidden', !z);
    if (z && n) R(true);
  }
  y();
  const H = () =>
    document.fullscreenElement === element2 ? document.exitFullscreen() : element2.requestFullscreen?.();
  function c(p3 = !n) {
    n = p3;
    element2.classList.toggle('hidden', !n);
    if (n) (r(), b());
    else {
      if (document.fullscreenElement === element2) document.exitFullscreen();
    }
    onToggle?.(n);
    return n;
  }
  function Q(p3, p4, p5, p6 = []) {
    j = [];
    F = [];
    U = [];
    X = -2;
    clear(
      karLinesElement,
      h(
        'div',
        {
          class: 'kar-msg',
        },
        p3
          ? icon(p3, 34)
          : h('div', {
              class: 'spinner',
            }),
        h(
          'div',
          {
            class: 'kar-msg-title',
          },
          p4
        ),
        p5
          ? h(
              'div',
              {
                class: 'muted',
              },
              p5
            )
          : null,
        p6.length
          ? h(
              'div',
              {
                class: 'row',
                style: {
                  justifyContent: 'center',
                  marginTop: '10px',
                },
              },
              p6
            )
          : null
      )
    );
    karLinesElement.style.transform = '';
  }
  async function r({ force = false, artist: p3, title: p4, quiet = false } = {}) {
    const p5 = track();
    if (!p5?.path)
      return (
        (m = null),
        (S = null),
        (karStatusElement.textContent = ''),
        Q('music', 'Ничего не играет', 'Включите трек — текст найдётся сам')
      );
    if (!force && !p3 && p5.path === m && S) return;
    m = p5.path;
    const p6 = ++x;
    karStatusElement.textContent = p5.title;
    if (!quiet)
      Q(
        null,
        p3 || p4 ? 'Ищу «' + [p3, p4].filter(Boolean).join(' — ') + '»…' : 'Ищу текст песни…',
        'LRCLIB, NetEase, lyrics.ovh'
      );
    if (!(clock.duration() > 0)) await clock.ready();
    if (p6 !== x) return;
    try {
      const p7 = await api.get(
        '/karaoke/lyrics?' +
          qs({
            path: m,
            duration: clock.duration() > 0 ? clock.duration().toFixed(2) : 0,
            force: force || undefined,
            artist: p3,
            title: p4,
          })
      );
      if (p6 !== x) return;
      t(p7);
    } catch (p8) {
      if (p6 !== x) return;
      S = null;
      Q('wifi-off', 'Не удалось найти текст', p8.message, [
        btn('Повторить', {
          icon: 'refresh-cw',
          cls: 'sm',
          onClick: () =>
            r({
              force: true,
            }),
        }),
      ]);
    }
  }
  let K = 0,
    Z = 0,
    Y = null;
  function G(p3) {
    clearTimeout(K);
    Y !== m && ((Y = m), (Z = 0));
    if (!p3.retry || Z >= 3) return;
    const p4 = m;
    K = setTimeout(() => {
      n &&
        m === p4 &&
        (Z++,
        r({
          force: true,
          quiet: !!S?.found,
        }));
    }, 61000);
  }
  function t(p3) {
    G(p3);
    S = p3;
    g = p3.offset || 0;
    karOffElement.textContent = fmtOff(g);
    const p4 = p3.query || {},
      p5 = [p4.artist, p4.title].filter(Boolean).join(' — ');
    if (!p3.found) {
      karStatusElement.textContent = p5;
      const p9 = p3.retry && Z < 3;
      return Q(
        p9 ? 'hourglass' : 'search-x',
        p9 ? 'Источники текста сейчас не отвечают' : 'Текст не найден',
        p9
          ? 'Искал: ' +
              p5 +
              '. Сервисы с текстами ограничивают частые запросы — повторю поиск сам через минуту.'
          : 'Искал: ' +
              (p5 || 'по имени файла') +
              '. Ничего не придумываю — можно поправить запрос или вставить свой текст.',
        [
          btn('Изменить запрос', {
            icon: 'pencil',
            cls: 'sm',
            onClick: p0,
          }),
          btn('Вставить свой текст', {
            icon: 'clipboard-paste',
            cls: 'sm',
            onClick: p1,
          }),
          btn('Искать заново', {
            icon: 'refresh-cw',
            cls: 'sm ghost',
            onClick: () =>
              r({
                force: true,
              }),
          }),
        ]
      );
    }
    const p6 = p3.lyrics,
      p7 = p3.candidates.find((pp) => pp.id === p3.chosen),
      p8 = [p7?.source, KIND[p6.kind] || ''];
    if (!p6.synced) p8.push('без таймингов — подсветка примерная');
    else {
      if (!p6.wordSynced) p8.push('слова — по строкам');
    }
    karStatusElement.textContent = [p5, p8.filter(Boolean).join(' · ')].join('  ·  ');
    karStatusElement.title = [
      p5,
      p7
        ? p7.artist +
          ' — ' +
          p7.title +
          (p7.album ? ' (' + p7.album + ')' : '') +
          ', ' +
          duration(p7.duration * 1000 || 0)
        : '',
      p6.note || '',
    ]
      .filter(Boolean)
      .join('\n');
    j = p6.lines.map((pp) => ({
      t: pp.t,
      e: pp.e,
      words: pp.words.map(([pE, po, pl]) => ({
        t: pE,
        e: po,
        w: pl,
      })),
    }));
    A(
      clock.note?.() ||
        (p6.note
          ? p6.note
          : !p6.synced
            ? 'Текст без тайм-кодов: строки идут примерно. Свой LRC — в меню «Варианты»'
            : '')
    );
  }
  function A(p3) {
    F = [];
    U = [];
    X = -2;
    d = null;
    const p4 = [];
    if (p3)
      p4.push(
        h(
          'div',
          {
            class: 'kar-note',
          },
          icon('info', 14),
          p3
        )
      );
    j.forEach((p5, p6) => {
      const p7 = p5.words.map((p9) =>
        h(
          'span',
          {
            class: 'kar-w',
          },
          p9.w
        )
      );
      U.push(p7);
      const p8 = h(
        'div',
        {
          class: 'kar-line',
          onClick: () => clock.seek(Math.max(0, p5.t + g - 0.2)),
        },
        p7
      );
      F.push(p8);
      p4.push(p8);
    });
    clear(karLinesElement, p4, karBallElement);
    R(true);
  }
  async function v(p3) {
    if (!m) return;
    g = Math.round((g + p3) * 100) / 100;
    karOffElement.textContent = fmtOff(g);
    R(true);
    clearTimeout(v.t);
    v.t = setTimeout(
      () =>
        api
          .post('/karaoke/offset', {
            path: m,
            offset: g,
          })
          .catch((p4) => toast('Сдвиг не сохранён', p4.message, 'warning')),
      400
    );
  }
  function V() {
    if (!j.length) return toast('Нечего подстраивать', 'Нет синхронного текста', 'info');
    const p3 = clock.time() - 0.15,
      p4 = p3 - g;
    let p5 = null;
    for (const p6 of j) if (!p5 || Math.abs(p6.t - p4) < Math.abs(p5.t - p4)) p5 = p6;
    if (Math.abs(p5.t - p4) > 15)
      return toast('Не понял, какая строка', 'Нажмите, когда начинают петь подсвеченную строку', 'info');
    v(Math.round((p3 - p5.t - g) * 100) / 100);
    toast('Текст подстроен', 'Сдвиг ' + fmtOff(g) + ' — сохранён для песни', 'success', null, 1600);
  }
  function a(p3) {
    let p4 = 0,
      p5 = j.length - 1,
      p6 = -1;
    while (p4 <= p5) {
      const p7 = (p4 + p5) >> 1;
      if (j[p7].t <= p3) ((p6 = p7), (p4 = p7 + 1));
      else p5 = p7 - 1;
    }
    return p6;
  }
  let d = null;
  const C = new Map();
  function L() {
    const p3 = Math.max(0, X),
      p4 = F[p3];
    if (!p4) {
      d = null;
      return;
    }
    d = U[p3].map((p6) => {
      const p7 = p6.textContent.endsWith(' ') ? 8 : 0;
      return {
        x: p4.offsetLeft + p6.offsetLeft + (p6.offsetWidth - p7) / 2,
        y: p4.offsetTop + p6.offsetTop,
      };
    });
    const p5 = karBodyElement.clientHeight * 0.4 - (p4.offsetTop + p4.offsetHeight / 2);
    karLinesElement.style.transform = 'translate3d(0, ' + Math.round(p5) + 'px, 0)';
  }
  function w(p3) {
    if (p3 === X) return;
    const p4 = X;
    X = p3;
    C.clear();
    const p5 = p4 >= -1 && Math.abs(p3 - p4) <= 2,
      p6 = p5 ? Math.max(0, Math.min(p4, p3) - 1) : 0,
      p7 = p5 ? Math.min(F.length - 1, Math.max(p4, p3) + 1) : F.length - 1;
    for (let p8 = p6; p8 <= p7; p8++) {
      const p9 = F[p8];
      p9.classList.toggle('past', p8 < p3);
      p9.classList.toggle('now', p8 === p3);
      p9.classList.toggle('next', p8 === p3 + 1 || (p3 < 0 && p8 === 0));
    }
    for (const pp of U[p3] || []) pp.style.setProperty('--p', '0%');
    L();
  }
  function R(p3) {
    if (!j.length) return;
    const p4 = clock.time() - g,
      p5 = a(p4);
    if (p3) X = -2;
    w(p5);
    const p6 = j[p5];
    if (!p6) {
      N(-1, 0, p4);
      return;
    }
    let p7 = -1;
    p6.words.forEach((p8, p9) => {
      const pp = p4 >= p8.e ? 100 : p4 <= p8.t ? 0 : Math.round(((p4 - p8.t) / (p8.e - p8.t)) * 200) / 2;
      C.get(p9) !== pp && (C.set(p9, pp), U[p5][p9].style.setProperty('--p', pp + '%'));
      if (p4 >= p8.t) p7 = p9;
    });
    N(p5, p7, p4);
  }
  function N(p3, p4, p5) {
    if (!z || !d?.length) return;
    const p6 = j[Math.max(0, p3)];
    let p7, p8, p9;
    if (p3 < 0 || p4 < 0) (({ x: p7, y: p8 } = d[0]), (p9 = Math.abs(Math.sin(p5 * Math.PI * 1.6)) * 8));
    else {
      const pp = d[p4],
        pE = d[p4 + 1],
        po = p6.words[p4],
        pl = p6.words[p4 + 1],
        pD = Math.max(0.12, (pl ? pl.t : po.e) - po.t),
        pW = Math.min(1, Math.max(0, (p5 - po.t) / pD));
      pE
        ? ((p7 = pp.x + (pE.x - pp.x) * pW),
          (p8 = pp.y + (pE.y - pp.y) * pW),
          (p9 =
            Math.sin(Math.PI * pW) *
            (pE.y === pp.y ? Math.min(34, 12 + Math.abs(pE.x - pp.x) * 0.25) : 26)))
        : (({ x: p7, y: p8 } = pp), (p9 = p5 < po.e ? Math.sin(Math.PI * pW) * 14 : 0));
    }
    karBallElement.style.transform =
      'translate3d(' + (p7 - 7).toFixed(1) + 'px, ' + (p8 - 10 - p9).toFixed(1) + 'px, 0)';
  }
  let k = 0,
    B = true;
  const e = () => {
      k = 0;
      if (!n || document.hidden || !B) return;
      R(false);
      if (!clock.paused()) k = requestAnimationFrame(e);
    },
    b = () => {
      if (!k) k = requestAnimationFrame(e);
    };
  clock.on(b);
  document.addEventListener('visibilitychange', b);
  new IntersectionObserver(([p3]) => {
    B = p3.isIntersecting;
    b();
  }).observe(element2);
  new ResizeObserver(() => {
    n && j.length && (L(), b());
  }).observe(karBodyElement);
  function T(p3) {
    const p4 = [],
      p5 = S?.candidates || [];
    for (const p6 of p5.slice(0, 14)) {
      const p7 = [
        p6.source,
        KIND[p6.kind],
        p6.synced ? (p6.words ? 'по словам' : 'синхр.') : 'без таймингов',
        p6.duration ? duration(p6.duration * 1000) : '',
      ]
        .filter(Boolean)
        .join(' · ');
      p4.push({
        label:
          '' +
          (p6.id === S.chosen ? '● ' : '') +
          (p6.artist ? p6.artist + ' — ' : '') +
          p6.title +
          '  (' +
          p7 +
          ')',
        icon: p6.id === 'user' ? 'clipboard-paste' : p6.synced ? 'audio-lines' : 'align-left',
        onClick: () => O(p6.id),
      });
    }
    if (p4.length) p4.push('-');
    p4.push({
      label: 'Искать заново',
      icon: 'refresh-cw',
      onClick: () =>
        r({
          force: true,
        }),
    });
    p4.push({
      label: 'Изменить запрос (исполнитель, название)…',
      icon: 'pencil',
      onClick: p0,
    });
    p4.push({
      label: 'Вставить свой текст или LRC…',
      icon: 'clipboard-paste',
      onClick: p1,
    });
    if (p5.some((p8) => p8.id === 'user'))
      p4.push({
        label: 'Убрать свой текст',
        icon: 'trash-2',
        danger: true,
        onClick: () => p2(''),
      });
    if (g)
      p4.push({
        label: 'Сбросить сдвиг',
        icon: 'rotate-ccw',
        onClick: () => v(-g),
      });
    ctxMenu(p3, p4);
  }
  async function O(p3) {
    try {
      t(
        await api.post('/karaoke/choose', {
          path: m,
          id: p3,
        })
      );
    } catch (p4) {
      toast('Не удалось выбрать', p4.message, 'error');
    }
  }
  function p0() {
    const p3 = S?.query || {},
      p4 = h('input', {
        class: 'input',
        value: p3.artist || '',
        placeholder: 'Исполнитель',
      }),
      p5 = h('input', {
        class: 'input',
        value: p3.title || '',
        placeholder: 'Название (с пометкой Remix, Slowed…, если есть)',
      });
    let p6 = false;
    modal({
      title: 'Искать текст по запросу',
      icon: 'search',
      body: h(
        'div',
        {
          class: 'col',
          style: {
            gap: '8px',
          },
        },
        p4,
        p5,
        h(
          'div',
          {
            class: 'tiny muted',
          },
          'Для ремикса укажите его в названии: «Песня (Имя Remix)». Не найдётся текст ремикса — возьму оригинал и помечу.'
        )
      ),
      actions: [
        {
          label: 'Отмена',
        },
        {
          label: 'Искать',
          primary: true,
          onClick: () => {
            p6 = true;
          },
        },
      ],
      onClose: () => {
        if (p6 && (p4.value.trim() || p5.value.trim()))
          r({
            force: true,
            artist: p4.value.trim(),
            title: p5.value.trim(),
          });
      },
    });
    setTimeout(() => p5.focus(), 40);
  }
  function p1() {
    const p3 = h('textarea', {
      class: 'input mono',
      rows: 14,
      placeholder: '[00:12.30]Первая строка\n[00:15.80]Вторая строка\n\nили просто текст без тайм-кодов',
      value: '',
    });
    let p4 = false;
    modal({
      title: 'Свой текст песни',
      icon: 'clipboard-paste',
      wide: true,
      body: h(
        'div',
        {
          class: 'col',
          style: {
            gap: '8px',
          },
        },
        p3,
        h(
          'div',
          {
            class: 'tiny muted',
          },
          'LRC с тайм-кодами [мм:сс.сс] — синхронно, слова <мм:сс.сс> — по словам. Просто текст — строки пойдут примерно.'
        )
      ),
      actions: [
        {
          label: 'Отмена',
        },
        {
          label: 'Сохранить для трека',
          primary: true,
          onClick: () => {
            p4 = true;
          },
        },
      ],
      onClose: () => {
        if (p4 && p3.value.trim()) p2(p3.value);
      },
    });
    setTimeout(() => p3.focus(), 40);
  }
  async function p2(p3) {
    try {
      t(
        await api.post('/karaoke/custom', {
          path: m,
          text: p3,
          duration: clock.duration() || 0,
        })
      );
    } catch (p4) {
      toast('Текст не сохранён', p4.message, 'error');
    }
  }
  return {
    el: element2,
    toggle: c,
    get open() {
      return n;
    },
    trackChanged() {
      if (n) r();
      else ((S = null), (m = null));
    },
  };
}
export function mediaClock(o) {
  return {
    time: () => o.currentTime,
    paused: () => o.paused,
    duration: () => (o.duration > 0 ? o.duration : 0),
    seek: (l) => {
      o.currentTime = l;
    },
    on: (l) => {
      for (const D of ['play', 'seeked', 'seeking', 'timeupdate']) o.addEventListener(D, l);
    },
    ready: () =>
      new Promise((l) => {
        o.addEventListener('loadedmetadata', l, {
          once: true,
        });
        setTimeout(l, 4000);
      }),
  };
}
