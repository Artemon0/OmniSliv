import { api } from '../api.js';
import { timeline } from '../chart-hover.js';
import {
  h,
  clear,
  icon,
  btn,
  bytes,
  speed,
  pct,
  num,
  sparkline,
  progress,
  uptime,
  pageHead,
  tabs,
  guard,
  confirmDialog,
  input,
  ctxMenu,
  copy,
  kv,
} from '../ui.js';
let visible = false,
  tab = 'live',
  procTimer;
export default {
  async mount(root) {
    const l = h('div'),
      D = {
        gpu: {},
        net: {},
      };
    let W = null,
      J = null;
    const z = tabs(
      [
        ['live', 'Мониторинг', 'activity'],
        ['hw', 'Железо', 'cpu'],
        ['devices', 'Устройства', 'usb'],
        ['procs', 'Процессы', 'list'],
      ],
      tab,
      (y) => {
        tab = y;
        q();
      }
    );
    clear(
      root,
      pageHead('cpu', 'Компьютер', 'Полное описание системы и мониторинг в реальном времени', [
        btn('Виджет на рабочий стол', {
          icon: 'app-window',
          onClick: () => window.omni.invoke('widget:open', 'stats'),
        }),
      ]),
      z,
      l
    );
    D.cpu = timeline();
    D.mem = timeline();
    D.disk = {};
    let P = null;
    const n = (y = timeline()) =>
        sparkline(y.col(0), {
          max: 100,
          color: '#f59e0b',
          times: y.t,
          label: 'Загрузка GPU',
          fmt: pct,
          pp: true,
          series: [
            {
              label: 'Видеопамять',
              values: y.col(1),
              raw: y.col(2),
              max: 100,
              color: '#a78bfa',
              fmt: bytes,
            },
          ],
        }),
      S = (y = timeline()) =>
        sparkline(y.col(0), {
          color: '#38bdf8',
          height: 30,
          times: y.t,
          label: '↓ Приём',
          fmt: speed,
          series: [
            {
              label: '↑ Отдача',
              values: y.col(1),
              color: '#f59e0b',
              fmt: speed,
            },
          ],
        }),
      j = (y = timeline()) => {
        const H = sparkline(y.col(0), {
          max: 100,
          color: '#a78bfa',
          height: 26,
          times: y.t,
          label: 'Активность',
          fmt: pct,
          pp: true,
          series: [
            {
              label: 'Чтение',
              raw: y.col(1),
              plot: false,
              fmt: speed,
            },
            {
              label: 'Запись',
              raw: y.col(2),
              plot: false,
              fmt: speed,
            },
          ],
        });
        H.style.height = '26px';
        H.style.marginTop = '4px';
        return H;
      },
      g = h('div'),
      m = (y) => {
        if (!y) return;
        if (y !== P) {
          P = y;
          const r = Date.now();
          D.cpu.push([y.cpu.total, y.cpu.mhz || null], r);
          D.mem.push([y.mem.load, y.mem.used, y.mem.avail], r);
          for (const K of y.gpu || [])
            (D.gpu[K.luid] ||= timeline()).push(
              [
                K.util,
                K.dedicatedTotal ? (K.dedicatedUsed / K.dedicatedTotal) * 100 : 0,
                K.dedicatedUsed,
              ],
              r
            );
          for (const Z of y.net) (D.net[Z.id] ||= timeline()).push([Z.rxBps, Z.txBps], r);
          for (const Y of y.disks)
            (D.disk[Y.name] ||= timeline()).push([Y.busy || 0, Y.readBps || 0, Y.writeBps || 0], r);
        }
        if (tab !== 'live') return;
        const cpu = D.cpu,
          mem = D.mem,
          Q = y.cpu.cores.map((G, A) =>
            h(
              'div',
              {
                class: 'core',
                title: 'Ядро ' + A + ': ' + pct(G),
              },
              h('i', {
                style: {
                  height: G + '%',
                  background: G > 85 ? 'var(--danger)' : G > 60 ? 'var(--warn)' : 'var(--accent)',
                },
              })
            )
          );
        clear(
          g,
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
              h(
                'div',
                {
                  class: 'card-head',
                },
                icon('cpu'),
                h('h3', 'Процессор'),
                h(
                  'div',
                  {
                    class: 'actions',
                  },
                  h('b', pct(y.cpu.total))
                )
              ),
              sparkline(cpu.col(0), {
                max: 100,
                times: cpu.t,
                label: 'Загрузка',
                fmt: pct,
                pp: true,
                series: y.cpu.mhz
                  ? [
                      {
                        label: 'Частота',
                        raw: cpu.col(1),
                        plot: false,
                        fmt: (G) => num(G) + ' МГц',
                      },
                    ]
                  : [],
              }),
              h(
                'div',
                {
                  class: 'cores mt-s',
                },
                Q
              ),
              h(
                'div',
                {
                  class: 'small muted mt-s',
                },
                y.cpu.cores.length + ' логических ядер',
                y.cpu.mhz ? ' · ' + num(y.cpu.mhz) + ' / ' + num(y.cpu.maxMhz) + ' МГц' : '',
                ' · аптайм ' + uptime(y.uptime)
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
                  class: 'card-head',
                },
                icon('memory-stick'),
                h('h3', 'Оперативная память'),
                h(
                  'div',
                  {
                    class: 'actions',
                  },
                  h('b', pct(y.mem.load))
                )
              ),
              sparkline(mem.col(0), {
                max: 100,
                color: '#22c55e',
                times: mem.t,
                label: 'Загрузка',
                fmt: pct,
                pp: true,
                series: [
                  {
                    label: 'Используется',
                    raw: mem.col(1),
                    plot: false,
                    fmt: bytes,
                  },
                  {
                    label: 'Доступно',
                    raw: mem.col(2),
                    plot: false,
                    fmt: bytes,
                  },
                ],
              }),
              kv(
                'Используется',
                bytes(y.mem.used),
                'Доступно',
                bytes(y.mem.avail),
                'Всего',
                bytes(y.mem.total),
                'Выделено (commit)',
                bytes(y.mem.commitTotal) + ' / ' + bytes(y.mem.commitLimit)
              )
            )
          ),
          h(
            'div',
            {
              class: 'grid c2 mt',
            },
            ...(y.gpu || []).map((G) =>
              h(
                'div',
                {
                  class: 'card',
                },
                h(
                  'div',
                  {
                    class: 'card-head',
                  },
                  icon('gpu'),
                  h(
                    'h3',
                    {
                      class: 'ellipsis',
                    },
                    G.name
                  ),
                  h(
                    'div',
                    {
                      class: 'actions',
                    },
                    h('b', pct(G.util))
                  )
                ),
                n(D.gpu[G.luid]),
                kv(
                  'Видеопамять',
                  bytes(G.dedicatedUsed) + ' / ' + bytes(G.dedicatedTotal),
                  'Общая память',
                  bytes(G.sharedUsed) + ' / ' + bytes(G.sharedTotal),
                  ...Object.entries(G.engines || {})
                    .filter(([, A]) => A > 0.5)
                    .sort((left, right) => right[1] - left[1])
                    .slice(0, 4)
                    .flatMap(([A, V]) => [A, pct(V)])
                )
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
                  class: 'card-head',
                },
                icon('hard-drive'),
                h('h3', 'Диски')
              ),
              h(
                'div',
                {
                  class: 'col',
                },
                y.disks.map((G) =>
                  h(
                    'div',
                    h(
                      'div',
                      {
                        class: 'row between small',
                      },
                      h('b', G.name + ' ' + (G.label || '')),
                      h(
                        'span',
                        {
                          class: 'muted',
                        },
                        bytes(G.free) + ' свободно из ' + bytes(G.total) + ' · ' + G.fs
                      )
                    ),
                    progress(100 - (G.free / G.total) * 100),
                    h(
                      'div',
                      {
                        class: 'small muted',
                      },
                      'Активность ' + pct(G.busy),
                      ' · чтение ' + speed(G.readBps),
                      ' · запись ' + speed(G.writeBps)
                    ),
                    j(D.disk[G.name])
                  )
                )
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
              h(
                'div',
                {
                  class: 'card-head',
                },
                icon('network'),
                h('h3', 'Сеть')
              ),
              h(
                'div',
                {
                  class: 'col',
                },
                y.net.length
                  ? y.net.map((G) =>
                      h(
                        'div',
                        h(
                          'div',
                          {
                            class: 'row between small',
                          },
                          h(
                            'b',
                            {
                              class: 'ellipsis',
                            },
                            G.name
                          ),
                          h(
                            'span',
                            {
                              class: 'muted nowrap',
                            },
                            '↓ ' + speed(G.rxBps) + '  ↑ ' + speed(G.txBps)
                          )
                        ),
                        S(D.net[G.id]),
                        h(
                          'div',
                          {
                            class: 'small muted ellipsis',
                          },
                          G.desc +
                            ' · ' +
                            (G.speed > 0 ? num(G.speed / 1000000) + ' Мбит/с' : '') +
                            ' · всего ↓' +
                            bytes(G.rx) +
                            ' ↑' +
                            bytes(G.tx)
                        )
                      )
                    )
                  : h(
                      'div',
                      {
                        class: 'muted',
                      },
                      'Нет активных подключений'
                    )
              )
            ),
            y.battery
              ? h(
                  'div',
                  {
                    class: 'card',
                  },
                  h(
                    'div',
                    {
                      class: 'card-head',
                    },
                    icon(y.battery.charging ? 'battery-charging' : 'battery'),
                    h('h3', 'Батарея'),
                    h(
                      'div',
                      {
                        class: 'actions',
                      },
                      h('b', y.battery.percent + '%')
                    )
                  ),
                  progress(y.battery.percent, y.battery.percent < 20 ? 'danger' : 'ok'),
                  kv(
                    'Питание',
                    y.battery.ac ? 'от сети' : 'от батареи',
                    'Состояние',
                    y.battery.charging ? 'заряжается' : '—',
                    'Осталось',
                    y.battery.secondsLeft > 0 ? uptime(y.battery.secondsLeft) : '—'
                  )
                )
              : null
          )
        );
      },
      x = async (y) => {
        (!W || y) &&
          (clear(
            l,
            h(
              'div',
              {
                class: 'empty',
              },
              h('span', {
                class: 'spinner',
              }),
              'Собираю информацию о системе…'
            )
          ),
          (W = await api.get('/sys/static' + (y ? '?refresh=true' : ''))));
        if (tab !== 'hw') return;
        const H = W,
          c = (r, K, Z) =>
            h(
              'div',
              {
                class: 'card',
              },
              h(
                'div',
                {
                  class: 'card-head',
                },
                icon(r),
                h('h3', K)
              ),
              Z
            ),
          Q = () => JSON.stringify(H, null, 2);
        clear(
          l,
          h(
            'div',
            {
              class: 'row mb',
            },
            btn('Обновить', {
              icon: 'refresh-cw',
              onClick: () => x(true),
            }),
            btn('Копировать отчёт (JSON)', {
              icon: 'copy',
              onClick: () => copy(Q(), 'Отчёт скопирован'),
            })
          ),
          h(
            'div',
            {
              class: 'grid c2',
            },
            c(
              'monitor',
              'Система',
              kv(
                'ОС',
                H.os.name + ' ' + (H.os.displayVersion || ''),
                'Версия',
                H.os.version + ' (сборка ' + H.os.build + ')',
                'Архитектура',
                H.os.arch,
                'Компьютер',
                H.os.computer,
                'Пользователь',
                H.os.user,
                'Производитель',
                H.system.manufacturer,
                'Модель',
                H.system.model,
                'Установлена',
                H.os.installDate,
                'Загружена',
                H.os.bootTime,
                '.NET бэкенда',
                H.dotnet
              )
            ),
            c(
              'cpu',
              'Процессор',
              H.cpu.map((r) =>
                kv(
                  'Модель',
                  r.name,
                  'Ядра / потоки',
                  r.cores + ' / ' + r.threads,
                  'Макс. частота',
                  r.maxMhz ? r.maxMhz + ' МГц' : null,
                  'Кэш L2 / L3',
                  (r.l2 ? r.l2 + ' КБ' : '—') + ' / ' + (r.l3 ? r.l3 + ' КБ' : '—'),
                  'Сокет',
                  r.socket,
                  'Виртуализация',
                  r.virtualization === true
                    ? 'включена'
                    : r.virtualization === false
                      ? 'выключена'
                      : null
                )
              )
            ),
            c(
              'layout-grid',
              'Материнская плата и BIOS',
              kv(
                'Плата',
                (H.board.manufacturer || '') + ' ' + (H.board.product || ''),
                'Версия',
                H.board.version,
                'BIOS',
                (H.bios.manufacturer || '') + ' ' + (H.bios.version || ''),
                'Дата BIOS',
                H.bios.date
              )
            ),
            c(
              'memory-stick',
              'Память — ' + bytes(H.ram.total),
              h(
                'div',
                {
                  class: 'col',
                },
                H.ram.modules.map((r) =>
                  kv(
                    'Слот',
                    r.slot,
                    'Объём',
                    bytes(r.capacity),
                    'Тип / частота',
                    (r.type || '') + ' ' + (r.speed ? r.speed + ' МГц' : ''),
                    'Модуль',
                    (r.manufacturer || '') + ' ' + (r.part || '')
                  )
                )
              )
            ),
            c(
              'gpu',
              'Видеокарты',
              h(
                'div',
                {
                  class: 'col',
                },
                H.gpu.map((r) =>
                  kv(
                    'Модель',
                    r.name,
                    'Видеопамять',
                    bytes(r.dedicated),
                    'Общая память',
                    bytes(r.shared),
                    'Драйвер',
                    r.driver ? r.driver + ' (' + (r.driverDate || '') + ')' : null,
                    'Режим',
                    r.resolution
                  )
                )
              )
            ),
            c(
              'hard-drive',
              'Накопители',
              h(
                'div',
                {
                  class: 'col',
                },
                H.disks.map((r) =>
                  kv(
                    'Модель',
                    r.name,
                    'Тип',
                    r.media + ' · ' + r.bus,
                    'Объём',
                    bytes(r.size),
                    'Состояние',
                    r.health
                  )
                )
              )
            ),
            c(
              'monitor-speaker',
              'Мониторы и звук',
              h(
                'div',
                {
                  class: 'col',
                },
                ...H.monitors.map((r) =>
                  kv('Монитор', r.name, 'Производитель', r.manufacturer, 'Год', r.year)
                ),
                ...H.sound.map((r) => kv('Звук', r.name, 'Статус', r.status))
              )
            ),
            c(
              'network',
              'Сетевые адаптеры',
              h(
                'div',
                {
                  class: 'col',
                },
                H.network.map((r) =>
                  kv(
                    'Адаптер',
                    r.name,
                    'MAC',
                    r.mac,
                    'Скорость',
                    r.speed ? num(r.speed / 1000000) + ' Мбит/с' : null,
                    'Подключён',
                    r.enabled ? 'да' : 'нет'
                  )
                )
              )
            ),
            H.battery.length
              ? c(
                  'battery',
                  'Батарея',
                  h(
                    'div',
                    {
                      class: 'col',
                    },
                    H.battery.map((r) =>
                      kv(
                        'Модель',
                        r.name,
                        'Заряд',
                        r.charge + '%',
                        'Ёмкость (проект / факт)',
                        (r.design || '—') + ' / ' + (r.full || '—')
                      )
                    )
                  )
                )
              : null
          )
        );
      };
    let X = null;
    const F = async () => {
      !X &&
        (clear(
          l,
          h(
            'div',
            {
              class: 'empty',
            },
            h('span', {
              class: 'spinner',
            }),
            'Читаю список устройств…'
          )
        ),
        (X = await api.get('/sys/devices')));
      if (tab !== 'devices') return;
      const y = h('div', {
          class: 'col',
        }),
        H = (c = '') => {
          c = c.toLowerCase();
          clear(
            y,
            X.map((Q) => {
              const r = Q.items.filter(
                (K) => !c || (K.name + ' ' + K.manufacturer + ' ' + Q.cls).toLowerCase().includes(c)
              );
              if (!r.length) return null;
              return h(
                'details',
                {
                  class: 'card tight dev-group',
                  open: !!c,
                },
                h(
                  'summary',
                  h('b', Q.cls),
                  h(
                    'span',
                    {
                      class: 'badge',
                    },
                    r.length
                  )
                ),
                h(
                  'table',
                  {
                    class: 'table mt-s',
                  },
                  h(
                    'tbody',
                    r.map((K) =>
                      h(
                        'tr',
                        h('td', K.name),
                        h(
                          'td',
                          {
                            class: 'muted small',
                          },
                          K.manufacturer || ''
                        ),
                        h(
                          'td',
                          h(
                            'span',
                            {
                              class: ['badge', K.status === 'OK' ? 'ok' : 'warn'],
                            },
                            K.status || '—'
                          )
                        )
                      )
                    )
                  )
                )
              );
            })
          );
        };
      clear(
        l,
        h(
          'div',
          {
            class: 'search-box mb',
          },
          icon('search'),
          input({
            placeholder: 'Поиск устройства…',
            onInput: H,
          })
        ),
        y
      );
      H();
    };
    let U = 'memory',
      f = '';
    const i = h('tbody'),
      s = async () => {
        if (tab !== 'procs' || !visible) return;
        const y = await api.get('/sys/processes').catch(() => []),
          H = y
            .filter(
              (c) => !f || c.name.toLowerCase().includes(f) || (c.title || '').toLowerCase().includes(f)
            )
            .sort((left, right) =>
              U === 'name' ? left.name.localeCompare(right.name) : right[U] - left[U]
            )
            .slice(0, 300);
        clear(
          i,
          H.map((c) =>
            h(
              'tr',
              {
                onContextmenu: (Q) =>
                  ctxMenu(Q, [
                    {
                      label: 'Завершить',
                      icon: 'x',
                      danger: true,
                      onClick: () => M(c),
                    },
                    {
                      label: 'Открыть расположение',
                      icon: 'folder-open',
                      onClick: () => c.path && window.omni.invoke('shell:show', c.path),
                    },
                    {
                      label: 'Копировать путь',
                      icon: 'copy',
                      onClick: () => c.path && copy(c.path),
                    },
                  ]),
              },
              h(
                'td',
                h(
                  'div',
                  {
                    class: 'ellipsis',
                    style: {
                      maxWidth: '260px',
                    },
                  },
                  c.name
                )
              ),
              h(
                'td',
                {
                  class: 'muted small',
                },
                h(
                  'div',
                  {
                    class: 'ellipsis',
                    style: {
                      maxWidth: '320px',
                    },
                  },
                  c.title || ''
                )
              ),
              h(
                'td',
                {
                  class: 'num',
                },
                c.pid
              ),
              h(
                'td',
                {
                  class: 'num',
                },
                c.cpu ? c.cpu.toFixed(1) + '%' : '0%'
              ),
              h(
                'td',
                {
                  class: 'num',
                },
                bytes(c.memory)
              ),
              h(
                'td',
                {
                  class: 'num',
                },
                c.threads
              ),
              h(
                'td',
                btn('', {
                  icon: 'x',
                  cls: 'sm ghost icon danger',
                  title: 'Завершить',
                  onClick: () => M(c),
                })
              )
            )
          )
        );
      },
      M = async (y) => {
        if (
          await confirmDialog(
            'Завершить процесс «' +
              y.name +
              '» (PID ' +
              y.pid +
              ')?\nНесохранённые данные будут потеряны.',
            {
              danger: true,
              ok: 'Завершить',
            }
          )
        )
          guard(async () => {
            await api.post('/sys/kill', {
              pids: [y.pid],
            });
            s();
          });
      },
      I = (y, H, c = '') =>
        h(
          'th',
          {
            class: 'sort ' + c,
            onClick: () => {
              U = y;
              s();
            },
          },
          H
        ),
      u = () => {
        clear(
          l,
          h(
            'div',
            {
              class: 'row mb',
            },
            h(
              'div',
              {
                class: 'search-box grow',
              },
              icon('search'),
              input({
                placeholder: 'Фильтр по имени или заголовку окна…',
                onInput: (y) => {
                  f = y.toLowerCase();
                  s();
                },
              })
            ),
            btn('Обновить', {
              icon: 'refresh-cw',
              onClick: s,
            })
          ),
          h(
            'div',
            {
              class: 'card tight',
              style: {
                padding: 0,
                overflow: 'auto',
                maxHeight: 'calc(100vh - 250px)',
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
                  I('name', 'Имя'),
                  h('th', 'Окно'),
                  h(
                    'th',
                    {
                      class: 'num',
                    },
                    'PID'
                  ),
                  I('cpu', 'ЦП', 'num'),
                  I('memory', 'Память', 'num'),
                  I('threads', 'Потоки', 'num'),
                  h('th')
                )
              ),
              i
            )
          )
        );
        s();
      },
      q = () => {
        clearInterval(procTimer);
        if (tab === 'live') (clear(l, g), m(J));
        else {
          if (tab === 'hw')
            x().catch((error) =>
              clear(
                l,
                h(
                  'div',
                  {
                    class: 'empty',
                  },
                  String(error.message)
                )
              )
            );
          else {
            if (tab === 'devices')
              F().catch((error) =>
                clear(
                  l,
                  h(
                    'div',
                    {
                      class: 'empty',
                    },
                    String(error.message)
                  )
                )
              );
            else (u(), (procTimer = setInterval(s, 3000)));
          }
        }
      };
    api.on('sys.stats', (y) => {
      J = y;
      if (visible) m(y);
    });
    api.get('/sys/stats').then((y) => {
      J = y;
      m(y);
    });
    visible = true;
    q();
    this.render = q;
  },
  show() {
    visible = true;
    if (tab === 'procs') this.render?.();
  },
  hide() {
    visible = false;
    clearInterval(procTimer);
  },
};
