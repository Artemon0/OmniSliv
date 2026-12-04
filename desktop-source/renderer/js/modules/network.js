import { api } from '../api.js';
import {
  h,
  clear,
  icon,
  btn,
  iconBtn,
  pageHead,
  tabs,
  guard,
  toast,
  input,
  select,
  copy,
  seg,
  dateTime,
  empty,
  modal,
  promptDialog,
  sparkline,
  num,
} from '../ui.js';
let tab = 'speed';
const TABS = [
    ['speed', 'Скорость', 'gauge'],
    ['ping', 'Пинг и трассировка', 'route'],
    ['dns', 'DNS', 'server'],
    ['wifi', 'Пароли Wi-Fi', 'wifi'],
    ['lan', 'Устройства в сети', 'network'],
  ],
  mbps = (o) => (o == null ? '—' : o >= 100 ? o.toFixed(0) : o >= 10 ? o.toFixed(1) : o.toFixed(2)),
  ms = (o) => (o == null ? '—' : o < 10 ? o.toFixed(1) : Math.round(o));
export default {
  async mount(root, { params: params }) {
    const D = h('div'),
      W = {},
      J = tabs(TABS, tab, (X) => {
        tab = X;
        z();
      });
    clear(
      root,
      pageHead(
        'network',
        'Сеть',
        'Скорость интернета, пинг и трассировка, DNS, пароли Wi-Fi и устройства в локальной сети'
      ),
      J,
      D
    );
    function z() {
      W[tab] ||= {
        speed: n,
        ping: j,
        dns: g,
        wifi: m,
        lan: x,
      }[tab]();
      clear(D, W[tab].el);
      W[tab].onShow?.();
    }
    async function P(X, F, U, f) {
      try {
        await api.stream(
          X,
          F,
          (i) => {
            if (i.t === 'err') throw new Error(i.v);
            U(i);
          },
          f
        );
        return true;
      } catch (error) {
        if (error.name !== 'AbortError') toast('Ошибка', error.message, 'error', null, 7000);
        return false;
      }
    }
    function n() {
      let X = null,
        F = 10;
      const U = {
          ping: S('Пинг', 'мс', 'activity'),
          down: S('Загрузка', 'Мбит/с', 'arrow-down-circle'),
          up: S('Отдача', 'Мбит/с', 'arrow-up-circle'),
        },
        f = h(
          'div',
          {
            class: 'small muted',
          },
          'Нажмите «Начать» — тест займёт около 30 секунд'
        ),
        i = h(
          'div',
          {
            class: 'progress',
          },
          h('i', {
            style: {
              width: '0%',
            },
          })
        ),
        netChartElement = h('div', {
          class: 'net-chart',
        }),
        M = h('div', {
          class: 'small muted',
        }),
        I = h('div', {
          class: 'row wrap',
        }),
        u = h('div'),
        q = btn('Начать', {
          icon: 'play',
          cls: 'primary lg',
          onClick: () => (X ? c() : H()),
        }),
        y = h(
          'div',
          {
            class: 'col',
          },
          h(
            'div',
            {
              class: 'card col',
            },
            h(
              'div',
              {
                class: 'net-gauges',
              },
              U.ping.el,
              U.down.el,
              U.up.el
            ),
            netChartElement,
            i,
            h(
              'div',
              {
                class: 'row wrap',
              },
              q,
              seg(
                [
                  [6, 'Быстро'],
                  [10, 'Обычно'],
                  [20, 'Точно'],
                ],
                F,
                (K) => (F = +K)
              ),
              h('div', {
                class: 'grow',
              }),
              f
            ),
            M,
            I,
            h(
              'div',
              {
                class: 'tiny muted',
              },
              'Сервер — ближайший узел Cloudflare (speed.cloudflare.com); если он недоступен — Hetzner или OVH (там измеряется только загрузка). Если включён VPN или Game Booster, измеряется скорость через него.'
            )
          ),
          h(
            'div',
            {
              class: 'card col',
            },
            h(
              'div',
              {
                class: 'card-head',
              },
              h('h3', 'История замеров'),
              h(
                'div',
                {
                  class: 'actions',
                },
                iconBtn('trash-2', 'Очистить историю', () =>
                  guard(async () => {
                    await api.del('/net/speed/history');
                    r();
                  })
                )
              )
            ),
            u
          )
        );
      async function H() {
        X = new AbortController();
        clear(q, icon('square'), h('span', 'Остановить'));
        for (const v of Object.values(U)) v.set(null);
        clear(I);
        const K = [],
          Z = [];
        let Y = '';
        const G = {},
          A = await P(
            '/net/speed',
            {
              seconds: F,
            },
            (V) => {
              if (V.t === 'info')
                M.textContent =
                  (V.cloudflare === false
                    ? 'Сервер ' + V.server + ' (Cloudflare недоступен — запасной)'
                    : 'Сервер Cloudflare ' +
                      (V.colo || '?') +
                      ' · ваш IP ' +
                      (V.ip || '?') +
                      (V.loc ? ' (' + V.loc + ')' : '')) +
                  (V.direct
                    ? ' · напрямую, мимо VPN/прокси (через него сервер замера не открылся)'
                    : '');
              else {
                if (V.t === 'phase') {
                  Y = V.v;
                  f.textContent = {
                    ping: 'Измеряю задержку…',
                    download: 'Загрузка…',
                    upload: 'Отдача…',
                  }[V.v];
                  for (const [a, d] of Object.entries(U))
                    d.active(
                      a ===
                        {
                          ping: 'ping',
                          download: 'down',
                          upload: 'up',
                        }[V.v]
                    );
                  K.length = 0;
                  Z.length = 0;
                } else {
                  if (V.t === 'ping')
                    (U.ping.set(V.ms, 'live'),
                      (i.firstChild.style.width = Math.min(100, (V.n / 13) * 100) + '%'));
                  else {
                    if (V.t === 'latency')
                      ((G.ping = V.ping),
                        (G.jitter = V.jitter),
                        U.ping.set(V.ping, 'джиттер ' + ms(V.jitter) + ' мс'));
                    else {
                      if (V.t === 'progress')
                        (K.push(V.mbps),
                          Z.push(Date.now()),
                          (Y === 'upload' ? U.up : U.down).set(V.mbps, 'live'),
                          (i.firstChild.style.width = V.pct + '%'),
                          clear(
                            netChartElement,
                            sparkline(K, {
                              height: 60,
                              color: Y === 'upload' ? 'var(--warn, #f59e0b)' : 'var(--accent)',
                              times: Z,
                              label: Y === 'upload' ? 'Отдача' : 'Загрузка',
                              fmt: (C) => mbps(C) + ' Мбит/с',
                            })
                          ));
                      else {
                        if (V.t === 'download') ((G.down = V.mbps), U.down.set(V.mbps));
                        else {
                          if (V.t === 'upload') {
                            G.up = V.mbps;
                            G.upSkipped = V.mbps == null;
                            if (V.mbps != null) U.up.set(V.mbps);
                            if (V.note) toast('Отдача не измерена', V.note, 'warning');
                          } else {
                            if (V.t === 'done') r();
                          }
                        }
                      }
                    }
                  }
                }
              }
            },
            X.signal
          );
        for (const V of Object.values(U)) V.active(false);
        i.firstChild.style.width = '0%';
        f.textContent = A && (G.up != null || G.upSkipped) ? 'Готово' : 'Остановлено';
        if (G.down != null) Q(G);
        X = null;
        clear(q, icon('play'), h('span', 'Ещё раз'));
      }
      function c() {
        X?.abort();
      }
      function Q(K) {
        const Z = (Y, G) =>
          h(
            'span',
            {
              class: ['chip', Y ? 'active' : ''],
              title: Y ? 'Хватает' : 'Может не хватать',
            },
            icon(Y ? 'check' : 'x', 13),
            G
          );
        clear(
          I,
          Z(K.down >= 25, 'Видео 4K'),
          Z(K.down >= 5, 'Видео Full HD'),
          Z((K.ping ?? 999) < 60 && (K.jitter ?? 99) < 20, 'Онлайн-игры'),
          Z((K.ping ?? 999) < 150 && (K.up ?? 0) >= 3, 'Видеозвонки'),
          Z((K.up ?? 0) >= 6, 'Стрим 1080p')
        );
      }
      async function r() {
        const K = await api.get('/net/speed/history').catch(() => []);
        clear(
          u,
          K.length
            ? h(
                'table',
                {
                  class: 'table',
                },
                h(
                  'thead',
                  h(
                    'tr',
                    h('th', 'Когда'),
                    h(
                      'th',
                      {
                        class: 'num',
                      },
                      'Загрузка'
                    ),
                    h(
                      'th',
                      {
                        class: 'num',
                      },
                      'Отдача'
                    ),
                    h(
                      'th',
                      {
                        class: 'num',
                      },
                      'Пинг'
                    ),
                    h(
                      'th',
                      {
                        class: 'num',
                      },
                      'Джиттер'
                    ),
                    h('th', 'Сервер'),
                    h('th', 'Сеть')
                  )
                ),
                h(
                  'tbody',
                  K.map((Z) =>
                    h(
                      'tr',
                      h('td', dateTime(Z.at)),
                      h(
                        'td',
                        {
                          class: 'num',
                        },
                        h('b', mbps(Z.download)),
                        ' Мбит/с'
                      ),
                      h(
                        'td',
                        {
                          class: 'num',
                        },
                        mbps(Z.upload),
                        ' Мбит/с'
                      ),
                      h(
                        'td',
                        {
                          class: 'num',
                        },
                        ms(Z.ping),
                        ' мс'
                      ),
                      h(
                        'td',
                        {
                          class: 'num',
                        },
                        ms(Z.jitter),
                        ' мс'
                      ),
                      h(
                        'td',
                        {
                          class: 'small muted',
                        },
                        [Z.colo, Z.ip].filter(Boolean).join(' · ')
                      ),
                      h(
                        'td',
                        {
                          class: 'small muted',
                        },
                        Z.adapter || ''
                      )
                    )
                  )
                )
              )
            : h(
                'div',
                {
                  class: 'muted small',
                },
                'Здесь появятся результаты замеров.'
              )
        );
      }
      r();
      return {
        el: y,
      };
    }
    function S(X, F, U) {
      const netValElement = h(
          'div',
          {
            class: 'net-val',
          },
          '—'
        ),
        i = h(
          'div',
          {
            class: 'tiny muted',
          },
          F
        ),
        netGaugeElement = h(
          'div',
          {
            class: 'net-gauge',
          },
          h(
            'div',
            {
              class: 'row small muted',
            },
            icon(U, 15),
            X
          ),
          netValElement,
          i
        );
      return {
        el: netGaugeElement,
        set(M, I) {
          netValElement.textContent = M == null ? '—' : F === 'мс' ? ms(M) : mbps(M);
          i.textContent = I && I !== 'live' ? F + ' · ' + I : F;
          netGaugeElement.classList.toggle('live', I === 'live');
        },
        active(M) {
          netGaugeElement.classList.toggle('on', !!M);
        },
      };
    }
    function j() {
      let X = null;
      const F = input({
          value: localStorage.getItem('net-host') || '1.1.1.1',
          placeholder: 'Домен или IP: google.com, 192.168.1.1',
          cls: 'grow',
          onEnter: () => I('ping'),
        }),
        U = select(
          [
            [4, '4 раза'],
            [10, '10 раз'],
            [30, '30 раз'],
            [0, 'Бесконечно'],
          ],
          10
        ),
        f = h('div', {
          class: 'col',
        }),
        i = h('div', {
          class: 'row wrap',
        }),
        element = btn('Стоп', {
          icon: 'square',
          cls: 'hidden',
          onClick: () => X?.abort(),
        }),
        M = h(
          'div',
          {
            class: 'col',
          },
          h(
            'div',
            {
              class: 'card col',
            },
            h(
              'div',
              {
                class: 'row wrap',
              },
              F,
              U,
              btn('Пинг', {
                icon: 'activity',
                cls: 'primary',
                onClick: () => I('ping'),
              }),
              btn('Трассировка', {
                icon: 'route',
                onClick: () => I('trace'),
              }),
              btn('Открытые порты', {
                icon: 'door-open',
                onClick: () => I('ports'),
              }),
              element
            ),
            i
          ),
          f
        );
      api
        .get('/net/adapters')
        .then((H) => {
          const c = H.find((Q) => Q.primary)?.gateways.find((Q) => !Q.includes(':'));
          clear(
            i,
            [
              ['1.1.1.1', 'Cloudflare'],
              ['8.8.8.8', 'Google DNS'],
              ['ya.ru', 'Яндекс'],
              ['google.com', 'Google'],
              ...(c ? [[c, 'Роутер']] : []),
            ].map(([Q, r]) =>
              h(
                'span',
                {
                  class: 'chip',
                  onClick: () => {
                    F.value = Q;
                    I('ping');
                  },
                },
                r,
                h(
                  'span',
                  {
                    class: 'tiny muted',
                  },
                  Q
                )
              )
            )
          );
        })
        .catch(() => {});
      async function I(H) {
        const c = F.value.trim();
        if (!c) return;
        localStorage.setItem('net-host', c);
        X?.abort();
        const Q = (X = new AbortController());
        element.classList.remove('hidden');
        try {
          if (H === 'ping') await u(c, Q.signal);
          else {
            if (H === 'trace') await q(c, Q.signal);
            else await y(c);
          }
        } finally {
          X === Q && ((X = null), element.classList.add('hidden'));
        }
      }
      async function u(H, c) {
        const Q = [],
          r = [];
        let K = 0,
          Z = 0;
        const Y = h(
            'div',
            {
              class: 'row',
            },
            h('b', 'Пинг ' + H),
            h('span', {
              class: 'small muted',
            })
          ),
          netStatsElement = h('div', {
            class: 'net-stats',
          }),
          netChartElement = h('div', {
            class: 'net-chart',
          }),
          netLogElement = h('div', {
            class: 'net-log mono small',
          });
        clear(
          f,
          h(
            'div',
            {
              class: 'card col',
            },
            Y,
            netStatsElement,
            netChartElement,
            netLogElement
          )
        );
        const V = () => {
          const a = Q.filter((L) => L != null),
            d = a.length ? a.reduce((L, w) => L + w, 0) / a.length : null,
            C =
              a.length > 1
                ? a.slice(1).reduce((L, w, R) => L + Math.abs(w - a[R]), 0) / (a.length - 1)
                : null;
          clear(
            netStatsElement,
            [
              ['Отправлено', K],
              ['Потеряно', Z + ' (' + (K ? Math.round((Z / K) * 100) : 0) + '%)'],
              ['Мин', a.length ? Math.min(...a) + ' мс' : '—'],
              ['Сред', d != null ? ms(d) + ' мс' : '—'],
              ['Макс', a.length ? Math.max(...a) + ' мс' : '—'],
              ['Джиттер', C != null ? ms(C) + ' мс' : '—'],
            ].map(([L, w]) =>
              h(
                'div',
                h(
                  'div',
                  {
                    class: 'tiny muted',
                  },
                  L
                ),
                h('b', String(w))
              )
            )
          );
          clear(
            netChartElement,
            sparkline(
              Q.slice(-120).map((L) => L ?? 0),
              {
                height: 50,
                raw: Q.slice(-120),
                times: r.slice(-120),
                label: 'Пинг ' + H,
                fmt: (L) => ms(L) + ' мс',
                nullText: 'потерян',
              }
            )
          );
        };
        await P(
          '/net/ping',
          {
            host: H,
            count: +U.value,
          },
          (a) => {
            if (a.t === 'start') Y.lastChild.textContent = a.ip !== H ? a.ip : '';
            else {
              if (a.t === 'reply') {
                K++;
                if (!a.ok) Z++;
                Q.push(a.ok ? a.ms : null);
                r.push(Date.now());
                netLogElement.prepend(
                  h(
                    'div',
                    {
                      class: a.ok ? '' : 'net-bad',
                    },
                    '#' + a.seq + '  ' + (a.ok ? a.ms + ' мс  TTL ' + (a.ttl ?? '—') : a.status)
                  )
                );
                while (netLogElement.childElementCount > 200) netLogElement.lastChild.remove();
                V();
              }
            }
          },
          c
        );
      }
      async function q(H, c) {
        const Q = new Map(),
          r = h('tbody'),
          K = h(
            'div',
            {
              class: 'row',
            },
            h('b', 'Трассировка до ' + H),
            h('span', {
              class: 'small muted',
            }),
            h('div', {
              class: 'grow',
            }),
            btn('Копировать', {
              icon: 'copy',
              cls: 'sm',
              onClick: () => copy([...Q.values()].map((Y) => Y.text()).join('\n')),
            })
          ),
          Z = h(
            'div',
            {
              class: 'tiny muted',
            },
            'Звёздочки — узел не отвечает на ICMP (это нормально для многих роутеров и VPN-туннелей).'
          );
        clear(
          f,
          h(
            'div',
            {
              class: 'card col',
            },
            K,
            h(
              'table',
              {
                class: 'table',
              },
              h(
                'thead',
                h(
                  'tr',
                  h('th', '#'),
                  h('th', 'Адрес'),
                  h('th', 'Имя'),
                  h(
                    'th',
                    {
                      class: 'num',
                    },
                    '1'
                  ),
                  h(
                    'th',
                    {
                      class: 'num',
                    },
                    '2'
                  ),
                  h(
                    'th',
                    {
                      class: 'num',
                    },
                    '3'
                  )
                )
              ),
              r
            ),
            Z
          )
        );
        await P(
          '/net/trace',
          {
            host: H,
            maxHops: 30,
          },
          (Y) => {
            if (Y.t === 'start') K.children[1].textContent = Y.ip !== H ? Y.ip : '';
            else {
              if (Y.t === 'hop') {
                const G = h('td', {
                    class: 'small muted ellipsis',
                    style: {
                      maxWidth: '320px',
                    },
                  }),
                  A = h(
                    'tr',
                    {
                      class: Y.reached ? 'selected' : '',
                    },
                    h('td', Y.hop),
                    h(
                      'td',
                      {
                        class: 'mono',
                      },
                      Y.ip || '*',
                      Y.isPrivate
                        ? h(
                            'span',
                            {
                              class: 'tiny muted',
                            },
                            '  локальный'
                          )
                        : null
                    ),
                    G,
                    Y.rtt.map((V) =>
                      h(
                        'td',
                        {
                          class: 'num mono',
                        },
                        V == null ? '*' : ms(V) + ' мс'
                      )
                    )
                  ),
                  v = {
                    tr: A,
                    name: G,
                    text: () =>
                      Y.hop +
                      '\t' +
                      (Y.ip || '*') +
                      '\t' +
                      G.textContent +
                      '\t' +
                      Y.rtt.map((V) => (V == null ? '*' : ms(V) + ' мс')).join('\t'),
                  };
                Q.set(Y.hop, v);
                r.append(A);
              } else {
                if (Y.t === 'name') {
                  const V = Q.get(Y.hop);
                  if (V) V.name.textContent = Y.name;
                } else {
                  if (Y.t === 'end')
                    Z.textContent = Y.reached
                      ? 'Узел достигнут.'
                      : 'Узел не ответил — трассировка остановлена на пределе прыжков.';
                }
              }
            }
          },
          c
        );
      }
      async function y(H) {
        clear(
          f,
          h(
            'div',
            {
              class: 'card row',
            },
            h('span', {
              class: 'spinner',
            }),
            'Проверяю популярные порты на ' + H + '…'
          )
        );
        const c = await guard(() =>
          api.post('/net/ports', {
            host: H,
          })
        );
        if (!c) return clear(f);
        clear(
          f,
          h(
            'div',
            {
              class: 'card col',
            },
            h('b', 'Открытые порты: ' + H),
            c.length
              ? h(
                  'div',
                  {
                    class: 'list',
                  },
                  c.map((Q) =>
                    h(
                      'div',
                      {
                        class: 'item',
                      },
                      icon('door-open'),
                      h(
                        'b',
                        {
                          class: 'mono',
                        },
                        Q.port
                      ),
                      h('span', Q.name),
                      [80, 8080, 8000, 8888, 5000].includes(Q.port)
                        ? btn('Открыть', {
                            cls: 'sm ghost',
                            icon: 'external-link',
                            onClick: () =>
                              window.omni.invoke('shell:external', 'http://' + H + ':' + Q.port),
                          })
                        : [443, 8443].includes(Q.port)
                          ? btn('Открыть', {
                              cls: 'sm ghost',
                              icon: 'external-link',
                              onClick: () =>
                                window.omni.invoke('shell:external', 'https://' + H + ':' + Q.port),
                            })
                          : null
                    )
                  )
                )
              : h(
                  'div',
                  {
                    class: 'muted small',
                  },
                  'Ни один из популярных портов не открыт (или их закрывает брандмауэр).'
                )
          )
        );
      }
      return {
        el: M,
      };
    }
    function g() {
      let X = [],
        F = [],
        U = null;
      const f = h('div', {
          class: 'col',
        }),
        i = h('div');
      async function s() {
        [X, F] = await Promise.all([
          api.get('/net/adapters'),
          F.length ? F : api.get('/net/dns/presets'),
        ]);
        const q = X.filter((y) => y.up && y.index >= 0);
        if (!q.some((y) => y.index === U)) U = (q.find((y) => y.primary) || q[0])?.index ?? null;
        M();
      }
      function M() {
        const q = X.filter((K) => K.up && K.index >= 0),
          y = X.find((K) => K.index === U),
          H = (y?.dns || []).join(', '),
          c = (K) =>
            y &&
            K.servers.filter((Z) => !Z.includes(':')).every((Z) => y.dns.includes(Z)) &&
            y.dnsStatic,
          Q = input({
            placeholder: 'Основной, например 1.1.1.1',
            cls: 'mono',
          }),
          r = input({
            placeholder: 'Дополнительный',
            cls: 'mono',
          });
        clear(
          f,
          h(
            'div',
            {
              class: 'banner',
            },
            icon('shield'),
            h(
              'div',
              'Смена DNS меняет настройки сетевого адаптера Windows — понадобятся права администратора, Windows покажет запрос. Вернуть как было — кнопка «Автоматически».'
            )
          ),
          h(
            'div',
            {
              class: 'card col',
            },
            h(
              'div',
              {
                class: 'row wrap',
              },
              h('b', 'Адаптер'),
              select(
                q.map((K) => [
                  K.index,
                  '' + K.name + (K.primary ? ' — основной' : '') + (K.virtual ? ' (виртуальный)' : ''),
                ]),
                U,
                (K) => {
                  U = +K;
                  M();
                },
                'grow'
              ),
              btn('Очистить кэш DNS', {
                icon: 'eraser',
                cls: 'sm',
                onClick: () =>
                  guard(async () => {
                    const K = await api.post('/net/dns/flush');
                    toast(
                      K.ok ? 'Кэш DNS очищен' : 'Не удалось',
                      K.ok ? '' : K.output,
                      K.ok ? 'success' : 'warning'
                    );
                  }),
              })
            ),
            y
              ? h(
                  'div',
                  {
                    class: 'kv',
                  },
                  h('div', 'Сейчас'),
                  h(
                    'div',
                    h(
                      'b',
                      {
                        class: 'mono',
                      },
                      H || 'нет'
                    ),
                    h(
                      'span',
                      {
                        class: 'small muted',
                      },
                      y.dnsStatic ? '  · задано вручную' : '  · автоматически (от роутера/DHCP)'
                    )
                  ),
                  h('div', 'Адрес'),
                  h(
                    'div',
                    {
                      class: 'mono small',
                    },
                    [...y.ipv4, ...y.ipv6.slice(0, 1)].join(', ') || '—'
                  ),
                  h('div', 'Шлюз'),
                  h(
                    'div',
                    {
                      class: 'mono small',
                    },
                    y.gateways.join(', ') || '—'
                  ),
                  h('div', 'Тип'),
                  h(
                    'div',
                    {
                      class: 'small',
                    },
                    '' +
                      y.type +
                      (y.speed > 0 ? ' · ' + num(y.speed / 1000000) + ' Мбит/с' : '') +
                      ' · ' +
                      y.description
                  )
                )
              : h(
                  'div',
                  {
                    class: 'muted small',
                  },
                  'Нет активных адаптеров'
                )
          ),
          h(
            'div',
            {
              class: 'grid c3',
            },
            h(
              'div',
              {
                class: ['card col net-dns', y && !y.dnsStatic && 'on'],
              },
              h('b', 'Автоматически'),
              h(
                'div',
                {
                  class: 'small muted',
                },
                'DNS от роутера или провайдера (как по умолчанию)'
              ),
              h('div', {
                class: 'grow',
              }),
              btn('Применить', {
                cls: 'sm',
                icon: 'rotate-ccw',
                onClick: () => I([]),
              })
            ),
            F.map((K) =>
              h(
                'div',
                {
                  class: ['card col net-dns', c(K) && 'on'],
                },
                h(
                  'div',
                  {
                    class: 'row',
                  },
                  h('b', K.name),
                  c(K)
                    ? h(
                        'span',
                        {
                          class: 'chip active',
                        },
                        'сейчас'
                      )
                    : null
                ),
                h(
                  'div',
                  {
                    class: 'small muted',
                  },
                  K.note
                ),
                h(
                  'div',
                  {
                    class: 'mono tiny muted',
                  },
                  K.servers.filter((Z) => !Z.includes(':')).join(' · ')
                ),
                h('div', {
                  class: 'grow',
                }),
                btn('Применить', {
                  cls: 'sm',
                  icon: 'check',
                  onClick: () => I(K.servers, K.name),
                })
              )
            ),
            h(
              'div',
              {
                class: 'card col net-dns',
              },
              h('b', 'Свои серверы'),
              Q,
              r,
              btn('Применить', {
                cls: 'sm',
                icon: 'check',
                onClick: () =>
                  I(
                    [Q.value, r.value].filter((K) => K.trim()),
                    'свои'
                  ),
              })
            )
          ),
          h(
            'div',
            {
              class: 'card col',
            },
            h(
              'div',
              {
                class: 'card-head',
              },
              h('h3', 'Какой DNS быстрее у вас'),
              h(
                'div',
                {
                  class: 'actions',
                },
                btn('Проверить', {
                  icon: 'timer',
                  cls: 'primary sm',
                  onClick: u,
                })
              )
            ),
            h(
              'div',
              {
                class: 'small muted',
              },
              'По 8 запросов к популярным сайтам у каждого сервера; меньше — лучше. Быстрый DNS ускоряет открытие сайтов, но не скорость загрузки.'
            ),
            i
          )
        );
      }
      async function I(q, y) {
        const H = await guard(() =>
          api.post('/net/dns', {
            index: U,
            servers: q,
          })
        );
        if (!H) return;
        X = H;
        toast(
          'DNS изменён',
          q.length
            ? y + ': ' + q.filter((c) => !c.includes(':')).join(', ')
            : 'Автоматически (от роутера)',
          'success'
        );
        M();
      }
      async function u() {
        const q = X.find((G) => G.index === U),
          y = (q?.dns || []).filter((G) => !G.includes(':')),
          H = [...new Set([...y, ...F.map((G) => G.servers[0])])];
        clear(
          i,
          h(
            'div',
            {
              class: 'row',
            },
            h('span', {
              class: 'spinner',
            }),
            'Проверяю…'
          )
        );
        const c = await guard(() =>
          api.post('/net/dns/bench', {
            servers: H,
          })
        );
        if (!c) return clear(i);
        const Q = (G) => F.find((A) => A.servers.includes(G))?.name || (y.includes(G) ? 'текущий' : G),
          K = c.sort((left, right) => (left.ms ?? 1000000000) - (right.ms ?? 1000000000)),
          Z = Math.max(...K.map((G) => G.ms || 0), 1),
          Y = K.find((G) => G.ms != null && F.some((A) => A.servers[0] === G.server));
        clear(
          i,
          h(
            'div',
            {
              class: 'col',
              style: {
                gap: '6px',
              },
            },
            K.map((G) =>
              h(
                'div',
                {
                  class: 'net-bench',
                },
                h(
                  'span',
                  {
                    class: 'ellipsis',
                  },
                  h('b', Q(G.server)),
                  h(
                    'span',
                    {
                      class: 'tiny muted mono',
                    },
                    '  ' + G.server
                  )
                ),
                h(
                  'div',
                  {
                    class: 'progress',
                  },
                  h('i', {
                    style: {
                      width: G.ms ? Math.max(3, (G.ms / Z) * 100) + '%' : '0%',
                    },
                  })
                ),
                h(
                  'span',
                  {
                    class: 'mono small',
                    style: {
                      textAlign: 'right',
                    },
                  },
                  G.ms != null ? ms(G.ms) + ' мс' : 'нет ответа'
                )
              )
            ),
            Y
              ? h(
                  'div',
                  {
                    class: 'row mt-s',
                  },
                  btn('Применить самый быстрый: ' + Q(Y.server), {
                    icon: 'zap',
                    cls: 'primary sm',
                    onClick: () => {
                      const G = F.find((A) => A.servers[0] === Y.server);
                      I(G.servers, G.name);
                    },
                  })
                )
              : null
          )
        );
      }
      s().catch((error) =>
        clear(
          f,
          h(
            'div',
            {
              class: 'card',
            },
            error.message
          )
        )
      );
      return {
        el: f,
        onShow: () => s().catch(() => {}),
      };
    }
    function m() {
      let X = null,
        F = '';
      const U = new Set(),
        f = h('div', {
          class: 'col',
        }),
        i = h(
          'div',
          {
            class: 'col',
          },
          h(
            'div',
            {
              class: 'row',
            },
            h(
              'div',
              {
                class: 'search-box grow',
              },
              icon('search'),
              input({
                placeholder: 'Поиск по сетям',
                onInput: (u) => {
                  F = u.toLowerCase();
                  M();
                },
              })
            ),
            btn('Обновить', {
              icon: 'refresh-cw',
              cls: 'sm',
              onClick: s,
            })
          ),
          f
        );
      async function s(u) {
        clear(
          f,
          h(
            'div',
            {
              class: 'card row',
            },
            h('span', {
              class: 'spinner',
            }),
            'Читаю сохранённые сети…'
          )
        );
        X = await guard(() => (u ? api.post('/net/wifi/elevated') : api.get('/net/wifi')));
        M();
      }
      function M() {
        if (!X) return clear(f);
        if (!X.available)
          return clear(
            f,
            h(
              'div',
              {
                class: 'card',
              },
              empty('wifi-off', 'Wi-Fi недоступен', X.reason)
            )
          );
        const u = X.profiles.filter(
          (q) => !F || q.name.toLowerCase().includes(F) || q.ssid.toLowerCase().includes(F)
        );
        clear(
          f,
          X.needAdmin
            ? h(
                'div',
                {
                  class: 'banner warn',
                },
                icon('shield-alert'),
                h(
                  'div',
                  {
                    class: 'grow',
                  },
                  'Windows не показала часть паролей обычной программе.'
                ),
                btn('Показать с правами администратора', {
                  cls: 'sm primary',
                  icon: 'shield',
                  onClick: () => s(true),
                })
              )
            : null,
          u.length
            ? h(
                'div',
                {
                  class: 'card',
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
                    h('tr', h('th', 'Сеть'), h('th', 'Защита'), h('th', 'Пароль'), h('th', ''))
                  ),
                  h(
                    'tbody',
                    u.map((q) => {
                      const y = U.has(q.name);
                      return h(
                        'tr',
                        h(
                          'td',
                          h(
                            'div',
                            {
                              class: 'row',
                            },
                            icon(q.connected ? 'wifi' : 'wifi-low', 15),
                            h('b', q.name),
                            q.connected
                              ? h(
                                  'span',
                                  {
                                    class: 'chip active',
                                  },
                                  'подключено'
                                )
                              : null
                          ),
                          q.ssid !== q.name
                            ? h(
                                'div',
                                {
                                  class: 'tiny muted',
                                },
                                'SSID: ' + q.ssid
                              )
                            : null,
                          h(
                            'div',
                            {
                              class: 'tiny muted',
                            },
                            '' + q.interface + (q.auto ? ' · подключаться автоматически' : '')
                          )
                        ),
                        h(
                          'td',
                          {
                            class: 'small',
                          },
                          q.auth,
                          q.cipher && q.cipher !== 'none'
                            ? h(
                                'div',
                                {
                                  class: 'tiny muted',
                                },
                                q.cipher
                              )
                            : null
                        ),
                        h(
                          'td',
                          {
                            class: 'mono',
                          },
                          q.key == null
                            ? h(
                                'span',
                                {
                                  class: 'muted small',
                                },
                                q.keyProtected
                                  ? 'скрыт Windows'
                                  : q.auth === 'Открытая'
                                    ? 'без пароля'
                                    : '—'
                              )
                            : y
                              ? q.key
                              : '••••••••'
                        ),
                        h(
                          'td',
                          {
                            style: {
                              whiteSpace: 'nowrap',
                              textAlign: 'right',
                            },
                          },
                          q.key != null
                            ? iconBtn(y ? 'eye-off' : 'eye', y ? 'Скрыть' : 'Показать', () => {
                                y ? U.delete(q.name) : U.add(q.name);
                                M();
                              })
                            : null,
                          q.key != null
                            ? iconBtn('copy', 'Копировать пароль', () =>
                                copy(q.key, 'Пароль скопирован')
                              )
                            : null,
                          iconBtn('qr-code', 'QR-код для подключения телефона', () => I(q))
                        )
                      );
                    })
                  )
                )
              )
            : h(
                'div',
                {
                  class: 'muted small',
                },
                'Сохранённых сетей нет.'
              )
        );
      }
      async function I(u) {
        const q = (Q) => String(Q).replace(/([\\;,:"])/g, '\\$1'),
          y = u.auth === 'Открытая' ? 'nopass' : u.auth === 'WEP' ? 'WEP' : 'WPA';
        if (y !== 'nopass' && u.key == null)
          return toast('Пароль скрыт', 'Сначала покажите пароли с правами администратора', 'warning');
        const H =
            'WIFI:T:' +
            y +
            ';S:' +
            q(u.ssid) +
            ';' +
            (y !== 'nopass' ? 'P:' + q(u.key) + ';' : '') +
            ';',
          c = await guard(() =>
            api.post('/qr', {
              text: H,
            })
          );
        if (!c) return;
        modal({
          title: 'Wi-Fi «' + u.ssid + '»',
          icon: 'qr-code',
          body: h(
            'div',
            {
              class: 'col',
              style: {
                alignItems: 'center',
              },
            },
            h('div', {
              class: 'qr-box',
              html: c.svg,
            }),
            h(
              'div',
              {
                class: 'small muted',
                style: {
                  textAlign: 'center',
                },
              },
              'Наведите камеру телефона — он предложит подключиться к сети.'
            )
          ),
        });
      }
      s();
      return {
        el: i,
      };
    }
    function x() {
      let X = null,
        F = new Map(),
        U = null,
        f = null,
        i = {};
      const s = h(
          'div',
          {
            class: 'progress',
          },
          h('i', {
            style: {
              width: '0%',
            },
          })
        ),
        M = h(
          'div',
          {
            class: 'small muted',
          },
          'Найдёт телефоны, компьютеры, роутер, телевизоры и умные устройства в вашей сети.'
        ),
        I = h('div'),
        u = h('span'),
        q = btn('Сканировать', {
          icon: 'radar',
          cls: 'primary',
          onClick: () => (X ? X.abort() : c()),
        }),
        y = btn('Определить производителей', {
          icon: 'factory',
          cls: 'sm',
          onClick: A,
        }),
        H = h(
          'div',
          {
            class: 'col',
          },
          h(
            'div',
            {
              class: 'card col',
            },
            h(
              'div',
              {
                class: 'row wrap',
              },
              q,
              u,
              h('div', {
                class: 'grow',
              }),
              y
            ),
            s,
            M
          ),
          I
        );
      api
        .get('/net/adapters')
        .then((v) => {
          const V = v.filter((d) => d.up && d.ipv4.length);
          f = (V.find((d) => d.primary) || V[0])?.id || null;
          clear(
            u,
            select(
              V.map((d) => [d.id, d.name + ' — ' + d.ipv4[0]]),
              f,
              (a) => (f = a)
            )
          );
        })
        .catch(() => {});
      api.store
        .list('netdevices')
        .then((v) => {
          i = Object.fromEntries(v.map((V) => [V.id, V.name]));
          Y();
        })
        .catch(() => {});
      async function c() {
        X = new AbortController();
        F = new Map();
        clear(q, icon('square'), h('span', 'Остановить'));
        await P(
          '/net/lan',
          {
            adapterId: f,
          },
          (V) => {
            if (V.t === 'start')
              ((U = V),
                (M.textContent =
                  V.adapter +
                  ': сеть ' +
                  V.network +
                  ', адресов ' +
                  V.total +
                  (V.limited ? ' (большая сеть — проверяется только ваша /24)' : '')));
            else {
              if (V.t === 'progress') s.firstChild.style.width = (V.done / V.total) * 100 + '%';
              else {
                if (V.t === 'device') {
                  const a = F.get(V.ip) || {
                    ip: V.ip,
                  };
                  for (const [d, C] of Object.entries(V))
                    if (d !== 't' && C !== null && C !== undefined) a[d] = C;
                  F.set(V.ip, a);
                  r();
                } else {
                  if (V.t === 'end') M.textContent += ' · найдено устройств: ' + V.count;
                }
              }
            }
          },
          X.signal
        );
        X = null;
        s.firstChild.style.width = '0%';
        clear(q, icon('radar'), h('span', 'Сканировать снова'));
        Y();
      }
      let Q = 0;
      const r = () => {
          clearTimeout(Q);
          Q = setTimeout(Y, 120);
        },
        K = (v) => (v.mac || v.ip).replace(/[^0-9A-Fa-f.]/g, ''),
        Z = (v) => v.split('.').reduce((V, d) => V * 256 + +d, 0);
      function Y() {
        const v = [...F.values()].sort((left, right) => Z(left.ip) - Z(right.ip));
        if (!v.length)
          return clear(
            I,
            X
              ? null
              : h(
                  'div',
                  {
                    class: 'card',
                  },
                  empty('network', 'Нажмите «Сканировать»', 'Проверка занимает 5–15 секунд.')
                )
          );
        clear(
          I,
          h(
            'div',
            {
              class: 'card',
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
                  h('th', 'Устройство'),
                  h('th', 'IP'),
                  h('th', 'MAC'),
                  h(
                    'th',
                    {
                      class: 'num',
                    },
                    'Пинг'
                  ),
                  h('th', '')
                )
              ),
              h(
                'tbody',
                v.map((V) => {
                  const a =
                      i[K(V)] ||
                      (V.self
                        ? 'Этот компьютер (' + (V.name || '') + ')'
                        : V.gateway
                          ? 'Роутер'
                          : V.name || ''),
                    C = V.self
                      ? 'monitor'
                      : V.gateway
                        ? 'router'
                        : V.randomMac
                          ? 'smartphone'
                          : 'circle-dot';
                  return h(
                    'tr',
                    {
                      class: V.self ? 'selected' : '',
                    },
                    h(
                      'td',
                      h(
                        'div',
                        {
                          class: 'row',
                        },
                        icon(C, 15),
                        h(
                          'b',
                          a ||
                            h(
                              'span',
                              {
                                class: 'muted',
                              },
                              'Неизвестное устройство'
                            )
                        )
                      ),
                      h(
                        'div',
                        {
                          class: 'tiny muted',
                        },
                        [
                          V.name && a !== V.name ? V.name : null,
                          V.vendor,
                          V.randomMac ? 'случайный MAC — скорее всего телефон или ноутбук' : null,
                          V.ping === false ? 'не отвечает на ping' : null,
                        ]
                          .filter(Boolean)
                          .join(' · ')
                      )
                    ),
                    h(
                      'td',
                      {
                        class: 'mono',
                      },
                      V.ip
                    ),
                    h(
                      'td',
                      {
                        class: 'mono small',
                      },
                      V.mac || '—'
                    ),
                    h(
                      'td',
                      {
                        class: 'num mono small',
                      },
                      V.rtt != null ? V.rtt + ' мс' : '—'
                    ),
                    h(
                      'td',
                      {
                        style: {
                          whiteSpace: 'nowrap',
                          textAlign: 'right',
                        },
                      },
                      iconBtn('pencil', 'Подписать устройство', async () => {
                        const L = await promptDialog(
                          'Название устройства',
                          i[K(V)] || a,
                          'Например: Телевизор в зале'
                        );
                        if (L === null) return;
                        i[K(V)] = L;
                        await api.store
                          .put('netdevices', {
                            id: K(V),
                            name: L,
                            ip: V.ip,
                            mac: V.mac || null,
                          })
                          .catch(() => {});
                        Y();
                      }),
                      iconBtn('door-open', 'Открытые порты', () => G(V)),
                      iconBtn('globe', 'Открыть в браузере (http)', () =>
                        window.omni.invoke('shell:external', 'http://' + V.ip)
                      ),
                      V.mac && !V.self
                        ? iconBtn('power', 'Разбудить по сети (Wake-on-LAN)', () =>
                            guard(async () => {
                              await api.post('/net/wol', {
                                mac: V.mac,
                              });
                              toast('Пакет пробуждения отправлен', V.mac, 'success');
                            })
                          )
                        : null,
                      iconBtn('copy', 'Копировать IP', () => copy(V.ip))
                    )
                  );
                })
              )
            )
          )
        );
      }
      async function G(v) {
        const V = h(
          'div',
          {
            class: 'row',
          },
          h('span', {
            class: 'spinner',
          }),
          'Проверяю порты…'
        );
        modal({
          title: 'Порты ' + v.ip,
          icon: 'door-open',
          body: V,
        });
        const a = await api
          .post('/net/ports', {
            host: v.ip,
          })
          .catch((error) => ({
            error: error.message,
          }));
        if (a.error) return clear(V, a.error);
        clear(
          V,
          a.length
            ? h(
                'div',
                {
                  class: 'list',
                },
                a.map((C) =>
                  h(
                    'div',
                    {
                      class: 'item',
                    },
                    h(
                      'b',
                      {
                        class: 'mono',
                      },
                      C.port
                    ),
                    h('span', C.name),
                    [80, 8080, 8000, 443, 8443].includes(C.port)
                      ? btn('Открыть', {
                          cls: 'sm ghost',
                          icon: 'external-link',
                          onClick: () =>
                            window.omni.invoke(
                              'shell:external',
                              ([443, 8443].includes(C.port) ? 'https' : 'http') +
                                '://' +
                                v.ip +
                                ':' +
                                C.port
                            ),
                        })
                      : null
                  )
                )
              )
            : h(
                'div',
                {
                  class: 'muted small',
                },
                'Открытых популярных портов нет.'
              )
        );
      }
      async function A() {
        const v = [...F.values()].filter((V) => V.mac && !V.randomMac && !V.vendor && !V.self);
        if (!v.length)
          return toast(
            'Нечего определять',
            'Сначала просканируйте сеть. У случайных (скрытых) MAC производителя не узнать.',
            'info'
          );
        y.disabled = true;
        for (const V of v) {
          try {
            const a = await api.get('/net/vendor?mac=' + encodeURIComponent(V.mac));
            V.vendor = a.vendor || 'производитель неизвестен';
            Y();
          } catch (error) {
            toast('Производители', error.message, 'warning');
            break;
          }
          await new Promise((L) => setTimeout(L, 1100));
        }
        y.disabled = false;
      }
      Y();
      return {
        el: H,
      };
    }
    z();
    this.open = (X) => {
      X?.tab && TABS.some(([F]) => F === X.tab) && ((tab = X.tab), J.set(tab), z());
    };
  },
  show(params) {
    this.open?.(params);
  },
};
