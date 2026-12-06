import { api } from '../api.js';
import {
  h,
  clear,
  icon,
  btn,
  iconBtn,
  toast,
  toastError,
  guard,
  modal,
  toggle,
  confirmDialog,
  promptDialog,
  ctxMenu,
  keycaps,
  uid,
  time,
  pickFiles,
  pickFolder,
  select,
} from '../ui.js';
import { recordHotkey } from '../hotkey-recorder.js';
import { NODES, GROUPS, TEMPLATES, portsOf, portLabel, defaults } from '../bots-catalog.js';
const NODE_W = 230,
  GRID = 10,
  LEVEL_ICON = {
    info: 'info',
    warn: 'triangle-alert',
    error: 'circle-x',
    debug: 'bug',
  },
  snap = (o) => Math.round(o / GRID) * GRID,
  def = (o) =>
    NODES[o] || {
      title: o,
      group: 'logic',
      icon: 'circle-help',
      unknown: true,
    },
  isTrigger = (o) => !!NODES[o]?.trigger,
  clone = (l) => JSON.parse(JSON.stringify(l));
export default {
  async mount(root, context) {
    let D = [],
      W = null,
      J = {
        running: false,
      },
      z = null,
      P = {
        x: 40,
        y: 30,
        z: 1,
      },
      n = [],
      S = 'all',
      j = null,
      g = Promise.resolve(),
      m = [],
      x = [],
      X = null,
      F = null,
      U = true,
      f = false;
    const bfListElement = h('div', {
        class: 'bf-list',
      }),
      bfSideElement = h(
        'div',
        {
          class: 'bf-side',
        },
        h(
          'div',
          {
            class: 'row between',
            style: {
              padding: '12px 12px 6px',
            },
          },
          h(
            'h3',
            {
              style: {
                margin: 0,
              },
            },
            'Боты'
          ),
          h(
            'div',
            {
              class: 'row',
              style: {
                gap: '4px',
              },
            },
            iconBtn('file-input', 'Импорт из файла', () => pu()),
            iconBtn('plus', 'Новый бот', () => pI(), 'primary')
          )
        ),
        bfListElement
      ),
      bfTopElement = h('div', {
        class: 'bf-top',
      }),
      bfWorldElement = h('div', {
        class: 'bf-world',
      }),
      bfEdgesElement = h('svg', {
        class: 'bf-edges',
      }),
      bfTempElement = h('path', {
        class: 'bf-temp',
      });
    bfEdgesElement.appendChild(bfTempElement);
    bfWorldElement.appendChild(bfEdgesElement);
    const y = h('span', {
        class: 'small mono',
      }),
      bfPauseElement = h('div', {
        class: 'bf-pause hidden',
      }),
      bfEmptyElement = h('div', {
        class: 'bf-empty hidden',
      }),
      bfStageElement = h(
        'div',
        {
          class: 'bf-stage',
          tabIndex: 0,
        },
        bfWorldElement,
        bfPauseElement,
        bfEmptyElement,
        h(
          'div',
          {
            class: 'bf-tools',
          },
          btn('Добавить узел', {
            icon: 'plus',
            cls: 'sm primary',
            onClick: (event) => pg(event.currentTarget),
          }),
          iconBtn('undo-2', 'Отменить (Ctrl+Z)', () => a()),
          iconBtn('redo-2', 'Повторить (Ctrl+Y)', () => d()),
          iconBtn('layout-grid', 'Выровнять схему', () => pz()),
          iconBtn('scan', 'Показать всё', () => p0()),
          iconBtn('zoom-out', 'Отдалить', () => O(0.85)),
          y,
          iconBtn('zoom-in', 'Приблизить', () => O(1.18))
        )
      ),
      bfInspElement = h('div', {
        class: 'bf-insp',
      }),
      bfLogListElement = h('div', {
        class: 'bf-log-list',
      }),
      bfLogHeadElement = h('div', {
        class: 'bf-log-head',
      }),
      bfLogElement = h(
        'div',
        {
          class: 'bf-log',
        },
        bfLogHeadElement,
        bfLogListElement
      ),
      bfMainElement = h(
        'div',
        {
          class: 'bf-main',
        },
        bfTopElement,
        h(
          'div',
          {
            class: 'bf-body',
          },
          bfStageElement,
          bfInspElement
        ),
        bfLogElement
      ),
      bfNobotElement = h('div', {
        class: 'bf-nobot',
      });
    clear(
      root,
      h(
        'div',
        {
          class: 'bf',
        },
        bfSideElement,
        bfMainElement,
        bfNobotElement
      )
    );
    async function A() {
      D = await api.get('/bots').catch(() => []);
      R();
    }
    async function v(pA) {
      await w();
      if (!pA) {
        W = null;
        pY();
        return;
      }
      try {
        W = await api.get('/bots/' + pA);
        W.nodes ||= [];
        W.edges ||= [];
        W.connectors ||= {};
        J = await api.get('/bots/' + pA + '/state').catch(() => ({
          running: false,
        }));
        n = await api.get('/bots/' + pA + '/logs').catch(() => []);
        z = null;
        F = null;
        m = [];
        x = [];
        try {
          localStorage.setItem('bots.last', pA);
        } catch {}
        pY();
        p0();
        pp();
      } catch (ph) {
        toastError(ph);
      }
    }
    function V() {
      m.push(
        JSON.stringify({
          nodes: W.nodes,
          edges: W.edges,
        })
      );
      if (m.length > 60) m.shift();
      x = [];
    }
    function a() {
      if (!W || !m.length) return;
      x.push(
        JSON.stringify({
          nodes: W.nodes,
          edges: W.edges,
        })
      );
      Object.assign(W, JSON.parse(m.pop()));
      z = null;
      p4();
      pf();
      L();
    }
    function d() {
      if (!W || !x.length) return;
      m.push(
        JSON.stringify({
          nodes: W.nodes,
          edges: W.edges,
        })
      );
      Object.assign(W, JSON.parse(x.pop()));
      z = null;
      p4();
      pf();
      L();
    }
    const bfSaveElement = h('span', {
      class: 'tiny muted bf-save',
    });
    function L(pA = 600) {
      if (!W) return;
      bfSaveElement.textContent = 'Изменено…';
      clearTimeout(j);
      const ph = W;
      j = setTimeout(() => {
        j = null;
        g = g.then(async () => {
          bfSaveElement.textContent = 'Сохраняю…';
          try {
            await api.post('/bots/' + ph.id, ph);
            if (ph === W) bfSaveElement.textContent = 'Сохранено';
            const pv = D.find((pV) => pV.id === ph.id);
            pv &&
              (pv.name !== ph.name || pv.nodes !== ph.nodes.length) &&
              ((pv.name = ph.name), (pv.nodes = ph.nodes.length), R());
          } catch (error) {
            bfSaveElement.textContent = 'Не сохранено';
            toastError(error);
          }
        });
      }, pA);
    }
    async function w() {
      if (j) {
        clearTimeout(j);
        j = null;
        const pA = W;
        g = g.then(() => api.post('/bots/' + pA.id, pA).catch(toastError));
      }
      await g;
    }
    function R() {
      clear(
        bfListElement,
        D.length
          ? D.map((pA) => {
              const ph = !!pA.running;
              return h(
                'div',
                {
                  class: ['bf-item', W?.id === pA.id && 'active'],
                  onClick: () => W?.id !== pA.id && v(pA.id),
                  onContextmenu: (pv) =>
                    ctxMenu(pv, [
                      {
                        label: ph ? 'Выключить' : 'Включить',
                        icon: ph ? 'square' : 'power',
                        onClick: () => k(pA.id, ph),
                      },
                      {
                        label: 'Дублировать',
                        icon: 'copy',
                        onClick: () => py(pA.id),
                      },
                      '-',
                      {
                        label: 'Удалить',
                        icon: 'trash-2',
                        danger: true,
                        onClick: () => pH(pA.id, pA.name),
                      },
                    ]),
                },
                h('span', {
                  class: ['bf-dot', ph && 'on', pA.lastError && ph && 'err'],
                }),
                h(
                  'div',
                  {
                    class: 'col grow',
                    style: {
                      minWidth: 0,
                      gap: '1px',
                    },
                  },
                  h(
                    'b',
                    {
                      class: 'ellipsis',
                    },
                    pA.name
                  ),
                  h(
                    'span',
                    {
                      class: 'tiny muted ellipsis',
                    },
                    ph
                      ? (pA.info || 'работает') + (pA.runs ? ' · выполняется ' + pA.runs : '')
                      : pA.nodes + ' узл. · выключен'
                  )
                ),
                pA.kinds?.length
                  ? h(
                      'div',
                      {
                        class: 'row',
                        style: {
                          gap: '2px',
                          color: 'var(--text-3)',
                        },
                      },
                      pA.kinds.map((pv) =>
                        icon(
                          {
                            telegram: 'send',
                            discord: 'message-circle',
                            pc: 'monitor',
                          }[pv],
                          13
                        )
                      )
                    )
                  : null
              );
            })
          : h(
              'div',
              {
                class: 'tiny muted',
                style: {
                  padding: '12px',
                },
              },
              'Пока нет ботов. Нажмите «+» и выберите шаблон.'
            )
      );
    }
    function N() {
      if (!W) return;
      const pA = !!J.running,
        ph = h('input', {
          class: 'bf-name',
          value: W.name,
          spellcheck: false,
          onInput: (pV) => {
            W.name = pV.target.value;
            L();
          },
          onKeydown: (event) => event.key === 'Enter' && event.target.blur(),
        }),
        pv = pA
          ? h(
              'span',
              {
                class: 'badge ok',
              },
              icon('circle-dot', 12),
              J.info || 'Работает',
              J.runs?.length ? ' · ' + J.runs.length + ' запуск.' : ''
            )
          : h(
              'span',
              {
                class: 'badge',
              },
              'Выключен'
            );
      clear(
        bfTopElement,
        h(
          'div',
          {
            class: 'col grow',
            style: {
              minWidth: 0,
              gap: '2px',
            },
          },
          h(
            'div',
            {
              class: 'row',
              style: {
                gap: '8px',
              },
            },
            ph,
            pv,
            bfSaveElement
          ),
          h('input', {
            class: 'bf-desc',
            value: W.description || '',
            placeholder: 'Описание бота…',
            onInput: (pV) => {
              W.description = pV.target.value;
              L();
            },
          })
        ),
        h(
          'div',
          {
            class: 'row',
            style: {
              gap: '6px',
              flexWrap: 'wrap',
              justifyContent: 'flex-end',
            },
          },
          btn('Тест', {
            icon: 'play',
            title: 'Запустить цепочку один раз (с выбранного триггера или с «Запуск вручную»)',
            onClick: () => e(),
          }),
          pA
            ? btn(J.debug ? 'Отладка: вкл' : 'Отладка', {
                icon: 'bug',
                cls: J.debug ? 'primary' : '',
                title: 'Пошаговое выполнение и точки останова',
                onClick: () => B(!J.debug),
              })
            : null,
          btn(pA ? 'Выключить' : 'Включить', {
            icon: pA ? 'square' : 'power',
            cls: pA ? 'danger' : 'primary',
            onClick: () => k(W.id, pA),
          }),
          btn('Подключения', {
            icon: 'plug',
            onClick: () => ps(),
          }),
          iconBtn('ellipsis-vertical', 'Ещё', (pV) =>
            ctxMenu(pV, [
              {
                label: W.autostart ? 'Не запускать с OmniSliv' : 'Запускать вместе с OmniSliv',
                icon: 'rocket',
                onClick: () => {
                  W.autostart = !W.autostart;
                  L(0);
                  toast(W.autostart ? 'Бот будет запускаться с OmniSliv' : 'Автозапуск выключен');
                },
              },
              {
                label: 'Экспорт в файл',
                icon: 'download',
                onClick: () => pq(),
              },
              {
                label: 'Дублировать',
                icon: 'copy',
                onClick: () => py(W.id),
              },
              {
                label: 'Данные бота (store)',
                icon: 'database',
                onClick: () => pM(),
              },
              '-',
              {
                label: 'Удалить бота',
                icon: 'trash-2',
                danger: true,
                onClick: () => pH(W.id, W.name),
              },
            ])
          )
        )
      );
    }
    async function k(pA, ph) {
      await w();
      await guard(async () => {
        await api.post('/bots/' + pA + '/' + (ph ? 'stop' : 'start'));
        if (W?.id === pA) J = await api.get('/bots/' + pA + '/state');
        await A();
        N();
      });
    }
    async function B(pA) {
      await guard(async () => {
        J = await api.post('/bots/' + W.id + '/debug', {
          on: pA,
        });
        !pA && ((F = null), pK());
        N();
        toast(
          pA ? 'Отладка включена' : 'Отладка выключена',
          pA ? 'Узлы с точкой останова (правый клик → «Точка останова») ставят цепочку на паузу.' : ''
        );
      });
    }
    async function e() {
      await w();
      const pA = z?.kind === 'node' ? W.nodes.find((pv) => pv.id === z.id) : null,
        ph = pA && isTrigger(pA.type) ? pA : null;
      if (!ph && !W.nodes.some((pv) => pv.type === 'core.manual' && !pv.disabled)) {
        toast(
          'Нечего запускать',
          'Выберите узел-триггер на схеме или добавьте «Запуск вручную».',
          'warn'
        );
        return;
      }
      await guard(async () => {
        const pv = await api.post('/bots/' + W.id + '/run', {
          nodeId: ph?.id,
          wait: false,
        });
        toast(
          'Тестовый запуск',
          ph
            ? 'С узла «' +
                (ph.label || def(ph.type).title) +
                '»' +
                (pv.temporary ? ' — бот выключится сам после запуска' : '')
            : pv.temporary
              ? 'Бот включён на время теста'
              : ''
        );
      });
    }
    function b() {
      bfWorldElement.style.transform = 'translate(' + P.x + 'px, ' + P.y + 'px) scale(' + P.z + ')';
      bfStageElement.style.backgroundPosition = P.x + 'px ' + P.y + 'px';
      bfStageElement.style.backgroundSize = 20 * P.z + 'px ' + 20 * P.z + 'px';
      y.textContent = Math.round(P.z * 100) + '%';
    }
    function T(pA, ph) {
      const pv = bfStageElement.getBoundingClientRect();
      return {
        x: (pA - pv.left - P.x) / P.z,
        y: (ph - pv.top - P.y) / P.z,
      };
    }
    function O(pA, ph, pv) {
      const pV = bfStageElement.getBoundingClientRect();
      ph ??= pV.left + pV.width / 2;
      pv ??= pV.top + pV.height / 2;
      const pa = Math.min(2, Math.max(0.25, P.z * pA)),
        pd = (ph - pV.left - P.x) / P.z,
        pC = (pv - pV.top - P.y) / P.z;
      P.x = ph - pV.left - pd * pa;
      P.y = pv - pV.top - pC * pa;
      P.z = pa;
      b();
    }
    function p0() {
      if (!W?.nodes.length) {
        P = {
          x: 40,
          y: 30,
          z: 1,
        };
        b();
        return;
      }
      const pA = bfStageElement.getBoundingClientRect();
      if (pA.width < 50 || pA.height < 50) {
        f = true;
        return;
      }
      f = false;
      const ph = 56,
        pv = W.nodes.map((pR) => pR.x),
        pV = W.nodes.map((pR) => pR.y),
        pa = Math.min(...pv) - 30,
        pd = Math.min(...pV) - 20,
        pC = Math.max(...pv) + NODE_W + 30,
        pL = Math.max(...pV) + 150,
        pw = Math.min(1, Math.max(0.3, Math.min(pA.width / (pC - pa), (pA.height - ph) / (pL - pd))));
      P = {
        z: pw,
        x: (pA.width - (pC - pa) * pw) / 2 - pa * pw,
        y: ph + Math.max(0, (pA.height - ph - (pL - pd) * pw) / 3) - pd * pw,
      };
      b();
    }
    const p1 = new Map();
    function p2(pA) {
      const ph = def(pA.type),
        pv = pA.props || {};
      try {
        if (ph.sum) return ph.sum(pv);
      } catch {}
      const pV = (ph.fields || []).find(
        (pa) => pv[pa.k] !== undefined && pv[pa.k] !== '' && pa.type !== 'bool' && pa.k !== 'saveTo'
      );
      return pV ? String(pv[pV.k]) : '';
    }
    function p3(pA) {
      const ph = def(pA.type),
        pv = isTrigger(pA.type),
        pV = portsOf(pA),
        pa = h(
          'div',
          {
            class: [
              'bf-node',
              pv && 'trigger',
              pA.disabled && 'disabled',
              pA.breakpoint && 'bp',
              ph.unknown && 'unknown',
              z?.kind === 'node' && z.id === pA.id && 'sel',
              'g-' + ph.group,
            ],
            dataset: {
              id: pA.id,
            },
            style: {
              left: pA.x + 'px',
              top: pA.y + 'px',
              width: NODE_W + 'px',
            },
          },
          pv
            ? null
            : h('div', {
                class: 'bf-in',
                title: 'Вход',
              }),
          h(
            'div',
            {
              class: 'bf-nh',
            },
            icon(ph.icon, 15),
            h(
              'span',
              {
                class: 'ellipsis grow',
              },
              pA.label || ph.title
            ),
            pA.breakpoint
              ? h('span', {
                  class: 'bf-bp',
                  title: 'Точка останова',
                })
              : null
          ),
          h(
            'div',
            {
              class: 'bf-ns ellipsis',
            },
            ph.unknown ? 'Неизвестный узел: ' + pA.type : p2(pA) || (pA.label ? ph.title : '')
          ),
          pA.props?.saveTo
            ? h(
                'div',
                {
                  class: 'bf-nv mono',
                },
                '→ ',
                pA.props.saveTo
              )
            : null,
          pV.length
            ? h(
                'div',
                {
                  class: 'bf-ports',
                },
                pV.map((pd) =>
                  h(
                    'div',
                    {
                      class: 'bf-port',
                      dataset: {
                        port: pd,
                      },
                      title: 'Потяните к следующему узлу',
                    },
                    h('span', portLabel(pd)),
                    h('i')
                  )
                )
              )
            : null
        );
      return pa;
    }
    function p4() {
      for (const pA of p1.values()) pA.remove();
      p1.clear();
      if (!W) return;
      for (const ph of W.nodes) {
        const pv = p3(ph);
        p1.set(ph.id, pv);
        bfWorldElement.appendChild(pv);
      }
      bfEmptyElement.classList.toggle('hidden', W.nodes.length > 0);
      clear(
        bfEmptyElement,
        h(
          'div',
          {
            class: 'col',
            style: {
              alignItems: 'center',
              gap: '8px',
            },
          },
          icon('workflow', 34),
          h('b', 'Схема пуста'),
          h(
            'span',
            {
              class: 'small muted',
            },
            'Начните с триггера — события, которое запускает бота.'
          ),
          btn('Добавить триггер', {
            icon: 'zap',
            cls: 'primary',
            onClick: (event) => pg(event.currentTarget, 'trigger'),
          })
        )
      );
      b();
      pp();
    }
    function p5(pA) {
      const ph = W.nodes.find((pa) => pa.id === pA),
        pv = p1.get(pA);
      if (!ph || !pv) return;
      const pV = p3(ph);
      pv.replaceWith(pV);
      p1.set(pA, pV);
      pp();
    }
    function p6(pA, ph) {
      const pv = p1.get(pA.id),
        pV = pv?.querySelector('.bf-port[data-port="' + CSS.escape(ph) + '"] i');
      if (!pv || !pV)
        return {
          x: pA.x + NODE_W / 2,
          y: pA.y + (pv?.offsetHeight || 60),
        };
      return {
        x: pA.x + pV.offsetLeft + pV.offsetWidth / 2 + pV.parentElement.offsetLeft,
        y: pA.y + pv.offsetHeight,
      };
    }
    const p7 = (pA) => ({
        x: pA.x + NODE_W / 2,
        y: pA.y,
      }),
      p8 = (pA, ph) => {
        const pv = Math.max(40, Math.abs(ph.y - pA.y) / 2);
        return (
          'M' +
          pA.x +
          ',' +
          pA.y +
          ' C' +
          pA.x +
          ',' +
          (pA.y + pv) +
          ' ' +
          ph.x +
          ',' +
          (ph.y - pv) +
          ' ' +
          ph.x +
          ',' +
          ph.y
        );
      },
      p9 = (pA) => pA.from + '|' + pA.port + '|' + pA.to;
    function pp() {
      if (!W) return;
      for (const ph of [...bfEdgesElement.querySelectorAll('g.bf-edge')]) ph.remove();
      const pA = new Map(W.nodes.map((pv) => [pv.id, pv]));
      for (const pv of W.edges) {
        const pV = pA.get(pv.from),
          pa = pA.get(pv.to);
        if (!pV || !pa) continue;
        const pd = p8(p6(pV, pv.port), p7(pa)),
          pC = z?.kind === 'edge' && p9(z) === p9(pv),
          pL = h(
            'g',
            {
              class: ['bf-edge', pC && 'sel', 'p-' + pv.port.replace(/[^a-z]/gi, '')],
            },
            h('path', {
              d: pd,
              class: 'hit',
            }),
            h('path', {
              d: pd,
              class: 'line',
            })
          );
        pL.addEventListener('mousedown', (pw) => {
          pw.stopPropagation();
          z = {
            kind: 'edge',
            ...pv,
          };
          pp();
          pf();
          bfStageElement.focus();
        });
        pL.addEventListener('dblclick', (pw) => {
          pw.stopPropagation();
          po(pv);
        });
        bfEdgesElement.insertBefore(pL, bfTempElement);
      }
    }
    function pE(pA) {
      z = pA;
      for (const [ph, pv] of p1) pv.classList.toggle('sel', pA?.kind === 'node' && pA.id === ph);
      pp();
      pf();
    }
    function po(pA) {
      V();
      W.edges = W.edges.filter((ph) => p9(ph) !== p9(pA));
      if (z?.kind === 'edge') z = null;
      pp();
      pf();
      L();
    }
    function pl(pA) {
      V();
      W.nodes = W.nodes.filter((ph) => ph.id !== pA);
      W.edges = W.edges.filter((ph) => ph.from !== pA && ph.to !== pA);
      if (z?.id === pA) z = null;
      p4();
      pf();
      L();
    }
    function pD(pA) {
      const ph = W.nodes.find((pV) => pV.id === pA);
      if (!ph) return;
      V();
      const pv = {
        ...clone(ph),
        id: 'n' + uid(),
        x: ph.x + 30,
        y: ph.y + 30,
      };
      W.nodes.push(pv);
      p4();
      pE({
        kind: 'node',
        id: pv.id,
      });
      L();
    }
    function pW(pA, ph, pv) {
      if (pA === pv) return false;
      const pV = W.nodes.find((pa) => pa.id === pv);
      if (!pV || isTrigger(pV.type))
        return (
          toast('Сюда нельзя', 'Триггер начинает цепочку — в него не ведут связи.', 'warn'),
          false
        );
      if (W.edges.some((pa) => pa.from === pA && pa.port === ph && pa.to === pv)) return false;
      V();
      W.edges.push({
        from: pA,
        port: ph,
        to: pv,
      });
      pp();
      L();
      return true;
    }
    function pJ(pA, ph, pv) {
      V();
      const pV = {
        id: 'n' + uid(),
        type: pA,
        x: 0,
        y: 0,
        props: defaults(pA),
      };
      if (ph) ((pV.x = snap(ph.x)), (pV.y = snap(ph.y)));
      else {
        if (pv) {
          const pa = W.nodes.find((pC) => pC.id === pv.id),
            pd = W.edges.filter((pC) => pC.from === pv.id).length;
          pV.x = snap(pa.x + pd * (NODE_W + 30) * (pv.port === portsOf(pa)[0] ? 0 : 1));
          pV.y = snap(pa.y + (p1.get(pa.id)?.offsetHeight || 90) + 60);
          while (W.nodes.some((pC) => Math.abs(pC.x - pV.x) < NODE_W && Math.abs(pC.y - pV.y) < 70))
            pV.x += NODE_W + 30;
        } else {
          const pC = bfStageElement.getBoundingClientRect(),
            pL = T(pC.left + pC.width / 2 - NODE_W / 2, pC.top + pC.height / 3);
          pV.x = snap(pL.x);
          pV.y = snap(pL.y);
          while (W.nodes.some((pw) => Math.abs(pw.x - pV.x) < 40 && Math.abs(pw.y - pV.y) < 40)) {
            pV.x += 30;
            pV.y += 30;
          }
        }
      }
      W.nodes.push(pV);
      if (pv && !isTrigger(pA))
        W.edges.push({
          from: pv.id,
          port: pv.port,
          to: pV.id,
        });
      p4();
      pE({
        kind: 'node',
        id: pV.id,
      });
      L();
      return pV;
    }
    function pz() {
      if (!W?.nodes.length) return;
      V();
      const pA = new Map(W.nodes.map((pd) => [pd.id, []])),
        ph = new Map(W.nodes.map((pd) => [pd.id, 0]));
      for (const pd of W.edges) {
        pA.get(pd.from)?.push(pd.to);
        ph.set(pd.to, (ph.get(pd.to) || 0) + 1);
      }
      const pv = new Map(),
        pV = W.nodes.filter((pC) => isTrigger(pC.type) || !ph.get(pC.id)).map((pC) => pC.id);
      for (const pC of pV) pv.set(pC, 0);
      for (let pL = 0; pL < pV.length; pL++) {
        const pw = pV[pL];
        for (const pR of pA.get(pw) || []) {
          const pN = pv.get(pw) + 1;
          (!pv.has(pR) || (pv.get(pR) < pN && pN < 60)) && (pv.set(pR, pN), pV.push(pR));
        }
      }
      for (const pk of W.nodes) if (!pv.has(pk.id)) pv.set(pk.id, 0);
      const pa = new Map();
      for (const pB of W.nodes) {
        const pe = pv.get(pB.id);
        if (!pa.has(pe)) pa.set(pe, []);
        pa.get(pe).push(pB);
      }
      for (const [pb, pT] of [...pa].sort((left, E0) => left[0] - E0[0])) {
        pT.sort((left, E0) => left.x - E0.x);
        pT.forEach((pO, E0) => {
          pO.x = 40 + E0 * (NODE_W + 40);
          pO.y = 40 + pb * 170;
        });
      }
      p4();
      p0();
      L();
    }
    let pP = null;
    bfStageElement.addEventListener('mousedown', (event) => {
      if (event.button !== 0 || !W) return;
      bfStageElement.focus({
        preventScroll: true,
      });
      const ph = event.target.closest('.bf-port'),
        pv = event.target.closest('.bf-node');
      if (ph && pv) {
        event.preventDefault();
        const pV = W.nodes.find((pa) => pa.id === pv.dataset.id);
        pP = {
          kind: 'link',
          from: pV.id,
          port: ph.dataset.port,
          a: p6(pV, ph.dataset.port),
        };
        return;
      }
      if (pv) {
        event.preventDefault();
        const pa = W.nodes.find((pC) => pC.id === pv.dataset.id);
        if (z?.kind !== 'node' || z.id !== pa.id)
          pE({
            kind: 'node',
            id: pa.id,
          });
        const pd = T(event.clientX, event.clientY);
        pP = {
          kind: 'node',
          n: pa,
          dx: pd.x - pa.x,
          dy: pd.y - pa.y,
          moved: false,
          before: JSON.stringify({
            nodes: W.nodes,
            edges: W.edges,
          }),
        };
        return;
      }
      if (event.target.closest('.bf-tools, .bf-pause, .bf-empty')) return;
      pP = {
        kind: 'pan',
        sx: event.clientX,
        sy: event.clientY,
        vx: P.x,
        vy: P.y,
        moved: false,
      };
    });
    const pn = (pA) => {
        if (!pP) return;
        if (pP.kind === 'pan') {
          const ph = pA.clientX - pP.sx,
            pv = pA.clientY - pP.sy;
          if (Math.abs(ph) + Math.abs(pv) > 3) pP.moved = true;
          P.x = pP.vx + ph;
          P.y = pP.vy + pv;
          b();
        } else {
          if (pP.kind === 'node') {
            const pV = T(pA.clientX, pA.clientY),
              pa = snap(pV.x - pP.dx),
              pd = snap(pV.y - pP.dy);
            if (pa === pP.n.x && pd === pP.n.y) return;
            pP.moved = true;
            pP.n.x = pa;
            pP.n.y = pd;
            const pC = p1.get(pP.n.id);
            pC.style.left = pa + 'px';
            pC.style.top = pd + 'px';
            pp();
          } else {
            if (pP.kind === 'link') {
              const pL = T(pA.clientX, pA.clientY);
              bfTempElement.setAttribute('d', p8(pP.a, pL));
              for (const element of p1.values()) element.classList.remove('drop');
              const pw = document.elementFromPoint(pA.clientX, pA.clientY)?.closest('.bf-node');
              if (pw && pw.dataset.id !== pP.from && !pw.classList.contains('trigger'))
                pw.classList.add('drop');
            }
          }
        }
      },
      pS = (pA) => {
        if (!pP) return;
        const ph = pP;
        pP = null;
        if (ph.kind === 'pan' && !ph.moved) pE(null);
        if (ph.kind === 'node' && ph.moved) {
          m.push(ph.before);
          if (m.length > 60) m.shift();
          x = [];
          L(300);
        }
        if (ph.kind === 'link') {
          bfTempElement.setAttribute('d', '');
          for (const element of p1.values()) element.classList.remove('drop');
          const pv = document.elementFromPoint(pA.clientX, pA.clientY)?.closest('.bf-node');
          if (pv) pW(ph.from, ph.port, pv.dataset.id);
          else {
            if (bfStageElement.contains(document.elementFromPoint(pA.clientX, pA.clientY))) {
              const pa = T(pA.clientX, pA.clientY);
              pg(
                {
                  x: pA.clientX,
                  y: pA.clientY,
                },
                null,
                (pd) =>
                  pJ(
                    pd,
                    {
                      x: pa.x - NODE_W / 2,
                      y: pa.y,
                    },
                    {
                      id: ph.from,
                      port: ph.port,
                    }
                  )
              );
            }
          }
        }
      };
    document.addEventListener('mousemove', pn);
    document.addEventListener('mouseup', pS);
    bfStageElement.addEventListener(
      'wheel',
      (event) => {
        if (!W) return;
        event.preventDefault();
        if (event.ctrlKey || !event.shiftKey)
          O(event.deltaY < 0 ? 1.1 : 1 / 1.1, event.clientX, event.clientY);
        else ((P.x -= event.deltaY), b());
      },
      {
        passive: false,
      }
    );
    bfStageElement.addEventListener('dblclick', (event) => {
      if (!W) return;
      const ph = event.target.closest('.bf-node');
      if (ph) return;
      if (event.target.closest('.bf-tools, .bf-pause, .bf-empty, .bf-edge')) return;
      const pv = T(event.clientX, event.clientY),
        pV = z?.kind === 'node' ? W.nodes.find((pa) => pa.id === z.id) : null;
      pg(
        {
          x: event.clientX,
          y: event.clientY,
        },
        null,
        (pa) =>
          pJ(
            pa,
            {
              x: pv.x - NODE_W / 2,
              y: pv.y,
            },
            pV && portsOf(pV).length
              ? {
                  id: pV.id,
                  port: portsOf(pV)[0],
                }
              : null
          )
      );
    });
    bfStageElement.addEventListener('contextmenu', (event) => {
      if (!W) return;
      const ph = event.target.closest('.bf-node');
      if (!ph) {
        const pV = T(event.clientX, event.clientY);
        ctxMenu(event, [
          {
            label: 'Добавить узел здесь',
            icon: 'plus',
            onClick: () =>
              pg(
                {
                  x: event.clientX,
                  y: event.clientY,
                },
                null,
                (pa) =>
                  pJ(pa, {
                    x: pV.x,
                    y: pV.y,
                  })
              ),
          },
          {
            label: 'Выровнять схему',
            icon: 'layout-grid',
            onClick: pz,
          },
        ]);
        return;
      }
      const pv = W.nodes.find((pa) => pa.id === ph.dataset.id);
      pE({
        kind: 'node',
        id: pv.id,
      });
      ctxMenu(event, [
        isTrigger(pv.type)
          ? {
              label: 'Запустить отсюда (тест)',
              icon: 'play',
              onClick: () => e(),
            }
          : null,
        {
          label: 'Следующий шаг…',
          icon: 'plus',
          onClick: () =>
            pg(
              {
                x: event.clientX,
                y: event.clientY,
              },
              null,
              (pa) =>
                pJ(pa, null, {
                  id: pv.id,
                  port: portsOf(pv)[0] || 'out',
                })
            ),
        },
        {
          label: 'Дублировать',
          icon: 'copy',
          key: 'Ctrl+D',
          onClick: () => pD(pv.id),
        },
        {
          label: pv.disabled ? 'Включить узел' : 'Выключить узел',
          icon: pv.disabled ? 'eye' : 'eye-off',
          onClick: () => {
            V();
            pv.disabled = !pv.disabled;
            p5(pv.id);
            pf();
            L();
          },
        },
        {
          label: pv.breakpoint ? 'Убрать точку останова' : 'Точка останова',
          icon: 'circle-dot',
          onClick: () => {
            V();
            pv.breakpoint = !pv.breakpoint;
            p5(pv.id);
            L();
            if (pv.breakpoint && !J.debug)
              toast('Точка останова', 'Срабатывает в режиме «Отладка» у включённого бота.');
          },
        },
        {
          label: 'Убрать все связи узла',
          icon: 'unlink',
          onClick: () => {
            V();
            W.edges = W.edges.filter((pa) => pa.from !== pv.id && pa.to !== pv.id);
            pp();
            L();
          },
        },
        '-',
        {
          label: 'Удалить',
          icon: 'trash-2',
          key: 'Del',
          danger: true,
          onClick: () => pl(pv.id),
        },
      ]);
    });
    bfStageElement.addEventListener('keydown', (event) => {
      if (!W || event.target !== bfStageElement) return;
      if ((event.key === 'Delete' || event.key === 'Backspace') && z) {
        event.preventDefault();
        if (z.kind === 'node') pl(z.id);
        else po(z);
      } else {
        if (event.ctrlKey && event.code === 'KeyZ' && !event.shiftKey) (event.preventDefault(), a());
        else {
          if (event.ctrlKey && (event.code === 'KeyY' || (event.code === 'KeyZ' && event.shiftKey)))
            (event.preventDefault(), d());
          else {
            if (event.ctrlKey && event.code === 'KeyD' && z?.kind === 'node')
              (event.preventDefault(), pD(z.id));
            else {
              if (event.key === 'Escape') pE(null);
            }
          }
        }
      }
    });
    let pj = null;
    function pg(pA, ph, pv) {
      pj?.remove();
      const pV = !pv && z?.kind === 'node' ? W.nodes.find((pB) => pB.id === z.id) : null,
        pa =
          pv ||
          ((pB) =>
            pJ(
              pB,
              null,
              pV && portsOf(pV).length && !isTrigger(pB)
                ? {
                    id: pV.id,
                    port: portsOf(pV)[0],
                  }
                : null
            )),
        pd = h('input', {
          class: 'input',
          placeholder: 'Поиск узла…',
        }),
        bfPalBodyElement = h('div', {
          class: 'bf-pal-body',
        }),
        pL = () => {
          const pB = pd.value.trim().toLowerCase();
          clear(
            bfPalBodyElement,
            GROUPS.filter((pe) => !ph || pe.id === ph).map((pe) => {
              const pb = Object.entries(NODES).filter(
                ([pT, pO]) =>
                  pO.group === pe.id && (!pB || pO.title.toLowerCase().includes(pB) || pT.includes(pB))
              );
              if (!pb.length) return null;
              return h(
                'div',
                {
                  class: 'bf-pal-group',
                },
                h(
                  'div',
                  {
                    class: 'bf-pal-title',
                  },
                  icon(pe.icon, 13),
                  pe.title
                ),
                pb.map(([pT, pO]) =>
                  h(
                    'div',
                    {
                      class: 'bf-pal-item g-' + pO.group,
                      title: pO.help || '',
                      onClick: () => {
                        pk();
                        pa(pT);
                      },
                    },
                    icon(pO.icon, 15),
                    h('span', pO.title)
                  )
                )
              );
            })
          );
        };
      pd.addEventListener('input', pL);
      pd.addEventListener('keydown', (event) => {
        if (event.key === 'Escape') pk();
        if (event.key === 'Enter') bfPalBodyElement.querySelector('.bf-pal-item')?.click();
      });
      pj = h(
        'div',
        {
          class: 'bf-palette',
        },
        h(
          'div',
          {
            class: 'tiny muted',
            style: {
              padding: '0 2px 6px',
            },
          },
          pV
            ? 'Следующий шаг после «' + (pV.label || def(pV.type).title) + '»'
            : pv
              ? 'Новый узел'
              : 'Добавить на схему'
        ),
        pd,
        bfPalBodyElement
      );
      pL();
      document.body.appendChild(pj);
      const pw =
          pA instanceof Element
            ? pA.getBoundingClientRect()
            : {
                left: pA.x,
                bottom: pA.y,
                top: pA.y,
              },
        pR = pj.getBoundingClientRect();
      pj.style.left = Math.max(8, Math.min(pw.left, innerWidth - pR.width - 8)) + 'px';
      pj.style.top = Math.max(8, Math.min(pw.bottom + 4, innerHeight - pR.height - 8)) + 'px';
      setTimeout(() => pd.focus(), 20);
      const pN = (pB) => {
        if (!pj?.contains(pB.target)) pk();
      };
      function pk() {
        pj?.remove();
        pj = null;
        document.removeEventListener('mousedown', pN, true);
      }
      setTimeout(() => document.addEventListener('mousedown', pN, true));
    }
    function pm() {
      const pA = new Set(['now', 'isAdmin']);
      for (const ph of W.nodes) {
        const pv = def(ph.type);
        if (pv.trigger) (pv.vars || []).forEach((pV) => pA.add(pV));
        if (ph.props?.saveTo) pA.add(ph.props.saveTo);
        if (ph.type === 'logic.set' && ph.props?.name) pA.add(ph.props.name);
        if (ph.type === 'logic.loop') {
          pA.add('index');
          if (ph.props?.mode === 'list') pA.add(ph.props.var || 'item');
        }
        if (ph.type === 'logic.try') pA.add('error');
      }
      return [...pA];
    }
    function px(pA) {
      const ph = X;
      if (!ph || !document.contains(ph)) {
        navigator.clipboard?.writeText('{{' + pA + '}}');
        toast('Скопировано', '{{' + pA + '}} — вставьте в нужное поле');
        return;
      }
      const pv = ph.dataset.kind === 'expr' || ph.dataset.kind === 'var',
        pV = pv ? pA : '{{' + pA + '}}',
        pa = ph.selectionStart ?? ph.value.length,
        pd = ph.selectionEnd ?? ph.value.length;
      ph.value = ph.value.slice(0, pa) + pV + ph.value.slice(pd);
      ph.focus();
      ph.setSelectionRange(pa + pV.length, pa + pV.length);
      ph.dispatchEvent(new Event('input'));
    }
    function pX(pA, ph, pv) {
      const pV = (pA.props ||= {}),
        pa = pV[ph.k] ?? ph.def ?? '',
        pd = (pw, pR = false) => {
          if (pw === '' || pw === undefined) delete pV[ph.k];
          else pV[ph.k] = pw;
          p5(pA.id);
          L();
          if (pR) pv();
        },
        pC = (pw) => {
          pw.dataset.kind = ph.type;
          pw.addEventListener('focus', () => {
            X = pw;
          });
          return pw;
        },
        pL = (pw = '') =>
          pC(
            h('input', {
              class: 'input ' + pw,
              value: pa,
              placeholder: ph.ph || '',
              spellcheck: false,
              onInput: (pR) => pd(pR.target.value, ph.k === 'mode'),
            })
          );
      switch (ph.type) {
        case 'bool':
          return toggle(!!(pV[ph.k] ?? ph.def), (pw) => pd(pw, true));
        case 'num':
          return pC(
            h('input', {
              class: 'input',
              type: 'number',
              value: pa,
              placeholder: ph.ph || '',
              step: 'any',
              onInput: (pw) => pd(pw.target.value === '' ? '' : Number(pw.target.value)),
            })
          );
        case 'area':
          return pC(
            h('textarea', {
              class: 'input',
              rows: ph.rows || 3,
              value: pa,
              placeholder: ph.ph || '',
              spellcheck: false,
              onInput: (pw) => pd(pw.target.value, pA.type === 'logic.switch'),
            })
          );
        case 'select':
          return select(ph.opts, pa, (pw) => pd(pw, true));
        case 'time':
          return h('input', {
            class: 'input',
            type: 'time',
            value: pa,
            onInput: (pw) => pd(pw.target.value),
          });
        case 'expr':
        case 'var':
          return pL('mono');
        case 'days': {
          const pw = String(pV[ph.k] ?? ph.def ?? '1234567');
          return h(
            'div',
            {
              class: 'row',
              style: {
                gap: '4px',
              },
            },
            ['Пн', 'Вт', 'Ср', 'Чт', 'Пт', 'Сб', 'Вс'].map((pR, pN) => {
              const pk = pw.includes(String(pN + 1));
              return h(
                'button',
                {
                  class: ['chip', pk && 'active'],
                  type: 'button',
                  onClick: () =>
                    pd(
                      [...'1234567']
                        .filter((pB) => (pB === String(pN + 1) ? !pk : pw.includes(pB)))
                        .join(''),
                      true
                    ),
                },
                pR
              );
            })
          );
        }
        case 'hotkey': {
          const pR = pL('mono');
          return h(
            'div',
            {
              class: 'row',
              style: {
                gap: '6px',
              },
            },
            pR,
            btn('', {
              icon: 'keyboard',
              cls: 'icon',
              title: 'Записать сочетание',
              onClick: async () => {
                const pN = await recordHotkey({
                  title: ph.label,
                  current: pV[ph.k] || '',
                });
                pN !== null && ((pR.value = pN), pd(pN));
              },
            })
          );
        }
        case 'file':
        case 'folder': {
          const pN = pL();
          return h(
            'div',
            {
              class: 'row',
              style: {
                gap: '6px',
              },
            },
            pN,
            btn('', {
              icon: ph.type === 'folder' ? 'folder-open' : 'file-search',
              cls: 'icon',
              title: 'Выбрать',
              onClick: async () => {
                const pk = ph.type === 'folder' ? await pickFolder() : (await pickFiles())?.[0];
                pk && ((pN.value = pk), pd(pk));
              },
            })
          );
        }
        case 'pick': {
          const pk = select([['', '— этот бот —'], ...D.map((pB) => [pB.id, pB.name])], pa, (pB) =>
            pd(pB)
          );
          return pk;
        }
        default:
          return pL();
      }
    }
    function pF(pA) {
      const ph = def(pA.type),
        pv = () => pf(),
        pV = (ph.fields || []).filter((pL) => !pL.show || pL.show(pA.props || {})),
        pa = [];
      if (ph.fields?.some((pL) => pL.pickXY))
        pa.push(
          btn('Взять позицию курсора (через 3 с)', {
            icon: 'crosshair',
            cls: 'sm',
            onClick: async () => {
              for (let pw = 3; pw > 0; pw--) {
                toast('Наведите курсор… ' + pw, '', 'info', null, 900);
                await new Promise((pR) => setTimeout(pR, 1000));
              }
              const cursorData = await api.get('/bots/cursor');
              pA.props.x = String(cursorData.x);
              pA.props.y = String(cursorData.y);
              p5(pA.id);
              L();
              pv();
            },
          })
        );
      if (ph.fields?.some((pL) => pL.pickWin))
        pa.push(
          btn('Выбрать из открытых окон', {
            icon: 'app-window',
            cls: 'sm',
            onClick: () => pi(pA, pv),
          })
        );
      const pd = portsOf(pA),
        pC = W.edges.filter((pL) => pL.from === pA.id);
      clear(
        bfInspElement,
        h(
          'div',
          {
            class: 'bf-ih',
          },
          h(
            'span',
            {
              class: 'bf-ic g-' + ph.group,
            },
            icon(ph.icon, 16)
          ),
          h(
            'div',
            {
              class: 'col grow',
              style: {
                minWidth: 0,
              },
            },
            h('b', ph.title),
            h(
              'span',
              {
                class: 'tiny muted mono',
              },
              pA.type
            )
          ),
          iconBtn('trash-2', 'Удалить узел', () => pl(pA.id), 'ghost danger')
        ),
        ph.help
          ? h(
              'div',
              {
                class: 'bf-help',
              },
              icon('info', 13),
              h('span', ph.help)
            )
          : null,
        h(
          'div',
          {
            class: 'field',
          },
          h('label', 'Подпись на схеме'),
          h('input', {
            class: 'input',
            value: pA.label || '',
            placeholder: ph.title,
            onInput: (pL) => {
              pA.label = pL.target.value || undefined;
              p5(pA.id);
              L();
            },
          })
        ),
        pV.map((pL) =>
          h(
            'div',
            {
              class: ['field', pL.type === 'bool' && 'bf-bool'],
            },
            pL.type === 'bool'
              ? [pX(pA, pL, pv), h('label', pL.label)]
              : [h('label', pL.label), pX(pA, pL, pv)],
            pL.hint
              ? h(
                  'div',
                  {
                    class: 'hint',
                  },
                  pL.hint
                )
              : null
          )
        ),
        pa.length
          ? h(
              'div',
              {
                class: 'row wrap',
                style: {
                  gap: '6px',
                },
              },
              pa
            )
          : null,
        h(
          'div',
          {
            class: 'row',
            style: {
              gap: '14px',
              marginTop: '4px',
            },
          },
          h(
            'label',
            {
              class: 'row small',
              style: {
                gap: '6px',
              },
            },
            toggle(!pA.disabled, (pL) => {
              V();
              pA.disabled = !pL;
              p5(pA.id);
              L();
            }),
            'Узел включён'
          ),
          h(
            'label',
            {
              class: 'row small',
              style: {
                gap: '6px',
              },
            },
            toggle(!!pA.breakpoint, (pL) => {
              pA.breakpoint = pL;
              p5(pA.id);
              L();
            }),
            'Точка останова'
          )
        ),
        pd.length
          ? h(
              'div',
              {
                class: 'bf-sec',
              },
              h(
                'div',
                {
                  class: 'bf-sec-t',
                },
                'Выходы'
              ),
              pd.map((pL) => {
                const pw = pC
                  .filter((pR) => pR.port === pL)
                  .map((pR) => W.nodes.find((pN) => pN.id === pR.to))
                  .filter(Boolean);
                return h(
                  'div',
                  {
                    class: 'bf-out',
                  },
                  h(
                    'span',
                    {
                      class: 'badge',
                    },
                    portLabel(pL)
                  ),
                  pw.length
                    ? h(
                        'span',
                        {
                          class: 'small ellipsis grow',
                        },
                        pw.map((pR) => pR.label || def(pR.type).title).join(', ')
                      )
                    : h(
                        'span',
                        {
                          class: 'small muted grow',
                        },
                        'никуда'
                      ),
                  iconBtn(
                    'plus',
                    'Добавить шаг на этот выход',
                    (event) =>
                      pg(event.currentTarget, null, (pN) =>
                        pJ(pN, null, {
                          id: pA.id,
                          port: pL,
                        })
                      ),
                    'ghost sm'
                  )
                );
              })
            )
          : null,
        pU()
      );
    }
    function pU() {
      const pA = pm();
      return h(
        'div',
        {
          class: 'bf-sec',
        },
        h(
          'div',
          {
            class: 'bf-sec-t',
          },
          'Переменные',
          h(
            'span',
            {
              class: 'tiny muted',
              style: {
                fontWeight: 400,
              },
            },
            ' — клик вставит в поле'
          )
        ),
        h(
          'div',
          {
            class: 'row wrap',
            style: {
              gap: '4px',
            },
          },
          pA.map((ph) =>
            h(
              'button',
              {
                class: 'chip mono',
                type: 'button',
                onMousedown: (pv) => pv.preventDefault(),
                onClick: () => px(ph),
              },
              ph
            )
          )
        ),
        h(
          'div',
          {
            class: 'hint',
            style: {
              marginTop: '6px',
            },
          },
          'В текстовых полях — {{переменная}}, можно выражения: {{upper(event.text)}}, {{count + 1}}. Функции: len, upper, lower, trim, replace, split, join, contains, startsWith, match, random, pick, round, num, now("HH:mm"), today, json, default, fileName, ext.'
        )
      );
    }
    function pf() {
      if (!W) return clear(bfInspElement);
      if (z?.kind === 'node') {
        const ph = W.nodes.find((pv) => pv.id === z.id);
        if (ph) return pF(ph);
      }
      if (z?.kind === 'edge') {
        const pv = W.nodes.find((pa) => pa.id === z.from),
          pV = W.nodes.find((pa) => pa.id === z.to);
        return clear(
          bfInspElement,
          h(
            'div',
            {
              class: 'bf-ih',
            },
            h(
              'span',
              {
                class: 'bf-ic',
              },
              icon('spline', 16)
            ),
            h(
              'b',
              {
                class: 'grow',
              },
              'Связь'
            )
          ),
          h(
            'div',
            {
              class: 'small',
            },
            '«' + (pv?.label || def(pv?.type).title) + '» → ',
            h(
              'span',
              {
                class: 'badge',
              },
              portLabel(z.port)
            ),
            ' → «' + (pV?.label || def(pV?.type).title) + '»'
          ),
          h(
            'div',
            {
              class: 'hint',
            },
            'Двойной клик по связи или Delete — удалить.'
          ),
          btn('Удалить связь', {
            icon: 'unlink',
            cls: 'danger',
            onClick: () => po(z),
          })
        );
      }
      const pA = W.nodes.filter((pa) => isTrigger(pa.type));
      clear(
        bfInspElement,
        h(
          'div',
          {
            class: 'bf-ih',
          },
          h(
            'span',
            {
              class: 'bf-ic',
            },
            icon('workflow', 16)
          ),
          h(
            'b',
            {
              class: 'grow',
            },
            'Как это работает'
          )
        ),
        h(
          'ol',
          {
            class: 'bf-howto small',
          },
          h(
            'li',
            'Добавьте ',
            h('b', 'триггер'),
            ' — событие, с которого всё начинается (команда в Telegram, горячая клавиша, расписание…).'
          ),
          h(
            'li',
            'Нажмите на узел и добавьте ',
            h('b', 'следующий шаг'),
            ' — он сам соединится. Или потяните кружок внизу узла к другому узлу.'
          ),
          h(
            'li',
            'Настройте поля справа. Ответ из прошлого шага — через ',
            h(
              'span',
              {
                class: 'mono',
              },
              '{{переменные}}'
            ),
            '.'
          ),
          h(
            'li',
            h('b', 'Тест'),
            ' — запустить один раз, ',
            h('b', 'Включить'),
            ' — бот работает в фоне.'
          )
        ),
        !pA.length && W.nodes.length
          ? h(
              'div',
              {
                class: 'bf-help warn',
              },
              icon('triangle-alert', 13),
              'В боте нет ни одного триггера — сам он ничего делать не будет.'
            )
          : null,
        h(
          'div',
          {
            class: 'bf-sec',
          },
          h(
            'div',
            {
              class: 'bf-sec-t',
            },
            'Быстро добавить'
          ),
          h(
            'div',
            {
              class: 'col',
              style: {
                gap: '4px',
              },
            },
            [
              'core.manual',
              'pc.hotkey',
              'pc.schedule',
              'telegram.command',
              'telegram.text',
              'discord.slash',
            ].map((pa) =>
              h(
                'div',
                {
                  class: 'bf-pal-item g-' + def(pa).group,
                  onClick: () => pJ(pa),
                },
                icon(def(pa).icon, 15),
                h('span', def(pa).title)
              )
            ),
            btn('Все узлы…', {
              icon: 'layout-list',
              cls: 'sm',
              onClick: (pa) => pg(pa.currentTarget),
            })
          )
        ),
        W.nodes.length ? pU() : null
      );
    }
    async function pi(pA, ph) {
      const pv = await api.get('/bots/windows').catch(() => []),
        pV = modal({
          title: 'Выберите окно',
          icon: 'app-window',
          wide: true,
          body: h(
            'div',
            {
              class: 'col',
              style: {
                gap: '4px',
                maxHeight: '60vh',
                overflow: 'auto',
              },
            },
            pv
              .filter((pa) => pa.title)
              .map((pa) =>
                h(
                  'div',
                  {
                    class: 'bf-pal-item',
                    onClick: () => {
                      pA.props.title = pa.title;
                      pA.props.process = pa.process;
                      p5(pA.id);
                      L();
                      ph();
                      pV.close();
                    },
                  },
                  icon('app-window', 15),
                  h(
                    'span',
                    {
                      class: 'grow ellipsis',
                    },
                    pa.title
                  ),
                  h(
                    'span',
                    {
                      class: 'tiny muted mono',
                    },
                    pa.process
                  )
                )
              )
          ),
          actions: [
            {
              label: 'Отмена',
            },
          ],
        });
    }
    async function ps() {
      const pA = await api.get('/bots/' + W.id + '/tokens').catch(() => ({})),
        ph = (W.connectors ||= {}),
        pv = (ph.telegram ||= {}),
        pV = (ph.discord ||= {}),
        pa = h('input', {
          class: 'input mono',
          type: 'password',
          placeholder: pA.telegram
            ? '•••••••• сохранён — введите новый, чтобы заменить'
            : '123456789:AA…',
        }),
        pd = h('input', {
          class: 'input mono',
          type: 'password',
          placeholder: pA.discord ? '•••••••• сохранён — введите новый, чтобы заменить' : 'MTA…',
        }),
        pC = h('input', {
          class: 'input mono',
          value: pv.admins || '',
          placeholder: '123456789, @username',
        }),
        pL = h('input', {
          class: 'input mono',
          value: pv.allow || '',
          placeholder: 'пусто — бот отвечает всем',
        }),
        pw = h('input', {
          class: 'input mono',
          value: pV.guildId || '',
          placeholder: 'ID сервера — команды появятся сразу',
        }),
        pR = h('input', {
          class: 'input mono',
          value: pV.admins || '',
          placeholder: 'ID пользователей через запятую',
        }),
        pN = (pk) =>
          h(
            'span',
            {
              class: ['badge', pk && 'ok'],
            },
            pk ? 'токен сохранён' : 'нет токена'
          );
      modal({
        title: 'Подключения',
        icon: 'plug',
        wide: true,
        body: h(
          'div',
          {
            class: 'bf-conn',
          },
          h(
            'div',
            {
              class: 'card tight col',
              style: {
                gap: '10px',
              },
            },
            h(
              'div',
              {
                class: 'row',
                style: {
                  gap: '8px',
                },
              },
              icon('send'),
              h(
                'b',
                {
                  class: 'grow',
                },
                'Telegram'
              ),
              pN(pA.telegram)
            ),
            h(
              'div',
              {
                class: 'field',
              },
              h('label', 'Токен бота'),
              pa,
              h(
                'div',
                {
                  class: 'hint',
                },
                'Создайте бота у @BotFather (/newbot) и вставьте токен. Хранится зашифрованным (DPAPI).'
              )
            ),
            h(
              'div',
              {
                class: 'field',
              },
              h('label', 'Админы'),
              pC,
              h(
                'div',
                {
                  class: 'hint',
                },
                'ID или @username. Свой ID подскажет @userinfobot. Для узлов «только для админов» и event.isAdmin.'
              )
            ),
            h(
              'div',
              {
                class: 'field',
              },
              h('label', 'Разрешённые пользователи'),
              pL
            ),
            pA.telegram
              ? btn('Удалить токен', {
                  cls: 'sm danger',
                  onClick: async () => {
                    await api.post('/bots/' + W.id + '/tokens/telegram', {
                      token: '',
                    });
                    toast('Токен Telegram удалён');
                  },
                })
              : null
          ),
          h(
            'div',
            {
              class: 'card tight col',
              style: {
                gap: '10px',
              },
            },
            h(
              'div',
              {
                class: 'row',
                style: {
                  gap: '8px',
                },
              },
              icon('message-circle'),
              h(
                'b',
                {
                  class: 'grow',
                },
                'Discord'
              ),
              pN(pA.discord)
            ),
            h(
              'div',
              {
                class: 'field',
              },
              h('label', 'Токен бота'),
              pd,
              h(
                'div',
                {
                  class: 'hint',
                },
                'discord.com/developers → New Application → Bot → Reset Token. Там же включите Message Content Intent. Пригласите бота: OAuth2 → URL Generator → bot + applications.commands.'
              )
            ),
            h(
              'div',
              {
                class: 'field',
              },
              h('label', 'Сервер для слэш-команд'),
              pw
            ),
            h(
              'div',
              {
                class: 'field',
              },
              h('label', 'Админы'),
              pR
            ),
            pA.discord
              ? btn('Удалить токен', {
                  cls: 'sm danger',
                  onClick: async () => {
                    await api.post('/bots/' + W.id + '/tokens/discord', {
                      token: '',
                    });
                    toast('Токен Discord удалён');
                  },
                })
              : null
          )
        ),
        actions: [
          {
            label: 'Отмена',
          },
          {
            label: 'Сохранить',
            primary: true,
            onClick: async () => {
              pv.admins = pC.value.trim();
              pv.allow = pL.value.trim();
              pV.guildId = pw.value.trim();
              pV.admins = pR.value.trim();
              if (pa.value.trim())
                await api.post('/bots/' + W.id + '/tokens/telegram', {
                  token: pa.value.trim(),
                });
              if (pd.value.trim())
                await api.post('/bots/' + W.id + '/tokens/discord', {
                  token: pd.value.trim(),
                });
              clearTimeout(j);
              j = null;
              await api.post('/bots/' + W.id, W);
              toast(
                'Подключения сохранены',
                J.running
                  ? 'Бот перезапускается с новыми настройками'
                  : 'Включите бота, чтобы он начал работать'
              );
              await new Promise((pk) => setTimeout(pk, 400));
              J = await api.get('/bots/' + W.id + '/state');
              N();
              A();
            },
          },
        ],
      });
    }
    async function pM() {
      const pA = await api.get('/bots/' + W.id + '/storage').catch((ph) => ({
        error: ph.message,
      }));
      modal({
        title: 'Данные бота',
        icon: 'database',
        wide: true,
        body: h(
          'div',
          {
            class: 'col',
            style: {
              gap: '8px',
            },
          },
          h(
            'div',
            {
              class: 'small muted',
            },
            'store.* — общие, ustore.* — у каждого пользователя. Подписчиков рассылки: ' +
              (pA.subscribers ?? 0) +
              '.'
          ),
          h(
            'pre',
            {
              class: 'bf-pre',
            },
            JSON.stringify(
              {
                store: pA.global,
                ustore: pA.users,
              },
              null,
              2
            )
          )
        ),
        actions: [
          {
            label: 'Очистить всё',
            danger: true,
            onClick: async () => {
              if (
                !(await confirmDialog('Удалить store, ustore и подписчиков бота?', {
                  danger: true,
                  ok: 'Очистить',
                }))
              )
                return false;
              await api.del('/bots/' + W.id + '/storage');
              toast('Данные бота очищены');
            },
          },
          {
            label: 'Закрыть',
            primary: true,
          },
        ],
      });
    }
    function pI() {
      let pA = TEMPLATES[0];
      const ph = h('input', {
          class: 'input',
          value: '',
          placeholder: 'Название бота',
        }),
        pv = h('div', {
          class: 'bf-tpl',
        }),
        pV = () =>
          clear(
            pv,
            TEMPLATES.map((pa) =>
              h(
                'div',
                {
                  class: ['bf-tpl-item', pA === pa && 'active'],
                  onClick: () => {
                    pA = pa;
                    pV();
                  },
                },
                icon(pa.icon, 20),
                h('b', pa.title),
                h(
                  'span',
                  {
                    class: 'tiny muted',
                  },
                  pa.desc
                )
              )
            )
          );
      pV();
      modal({
        title: 'Новый бот',
        icon: 'bot',
        wide: true,
        body: h(
          'div',
          {
            class: 'col',
            style: {
              gap: '12px',
            },
          },
          ph,
          h(
            'div',
            {
              class: 'small muted',
            },
            'Шаблон:'
          ),
          pv
        ),
        actions: [
          {
            label: 'Отмена',
          },
          {
            label: 'Создать',
            primary: true,
            onClick: async () => {
              const pa = 'bot_' + Date.now().toString(36),
                { nodes: pd, edges: edges } = pA.make(),
                pL = new Map(pd.map((pR) => [pR.id, 'n' + uid()])),
                pw = {
                  id: pa,
                  name: ph.value.trim() || (pA.id === 'empty' ? 'Новый бот' : pA.title),
                  icon: 'bot',
                  description: pA.id === 'empty' ? '' : pA.desc,
                  nodes: pd.map((pR) => ({
                    ...pR,
                    id: pL.get(pR.id),
                  })),
                  edges: edges.map((pR) => ({
                    ...pR,
                    from: pL.get(pR.from),
                    to: pL.get(pR.to),
                  })),
                  connectors: {},
                };
              await api.post('/bots/' + pa, pw);
              await A();
              await v(pa);
              if (
                pw.nodes.some((pR) => pR.type.startsWith('telegram.') || pR.type.startsWith('discord.'))
              )
                setTimeout(
                  () =>
                    toast(
                      'Нужен токен',
                      'Откройте «Подключения» и вставьте токен бота.',
                      'warn',
                      () => ps(),
                      7000
                    ),
                  400
                );
            },
          },
        ],
      });
      setTimeout(() => ph.focus(), 50);
    }
    async function pu() {
      const [pA] =
        (await pickFiles({
          title: 'Импорт бота',
          filters: [
            {
              name: 'Бот OmniSliv',
              extensions: ['json'],
            },
          ],
        })) || [];
      if (!pA) return;
      await guard(async () => {
        const ph = await api.get('/fs/read?path=' + encodeURIComponent(pA)),
          pv = JSON.parse(ph.text ?? ph.content ?? ph),
          pV = await api.post('/bots/import', pv);
        await A();
        await v(pV.id);
        toast('Бот импортирован', 'Токены не переносятся — задайте их в «Подключениях».');
      });
    }
    async function pq() {
      await w();
      const pA = await window.omni.invoke('dialog:save', {
        title: 'Экспорт бота',
        defaultPath: W.name.replace(/[\\/:*?"<>|]/g, '_') + '.json',
        filters: [
          {
            name: 'JSON',
            extensions: ['json'],
          },
        ],
      });
      if (!pA) return;
      const { id: ph, createdAt: pv, updatedAt: updatedAt, ...pa } = W;
      await guard(
        () =>
          api.post('/fs/write', {
            path: pA,
            text: JSON.stringify(pa, null, 2),
          }),
        'Бот сохранён в файл (без токенов)'
      );
    }
    async function py(pA) {
      await w();
      await guard(async () => {
        const ph = await api.get('/bots/' + pA),
          pv = await api.post('/bots/import', {
            ...ph,
            name: ph.name + ' (копия)',
          });
        await A();
        await v(pv.id);
      });
    }
    async function pH(pA, ph) {
      if (
        !(await confirmDialog(
          'Удалить бота «' + ph + '»?\nСхема, токены и сохранённые данные бота будут удалены.',
          {
            title: 'Удалить бота',
            ok: 'Удалить',
            danger: true,
          }
        ))
      )
        return;
      await guard(async () => {
        W?.id === pA && (clearTimeout(j), (j = null));
        await api.del('/bots/' + pA);
        await A();
        if (W?.id === pA) v(D[0]?.id || null);
        toast('Бот удалён');
      });
    }
    function pc(pA) {
      const ph = pA.node ? W?.nodes.find((pv) => pv.id === pA.node) : null;
      return h(
        'div',
        {
          class: ['bf-lr', pA.level],
          onClick: ph
            ? () => {
                pE({
                  kind: 'node',
                  id: ph.id,
                });
                pr(ph);
              }
            : null,
        },
        h(
          'span',
          {
            class: 'tiny muted mono',
          },
          new Date(pA.ts).toLocaleTimeString('ru-RU')
        ),
        icon(LEVEL_ICON[pA.level] || 'info', 13),
        ph
          ? h(
              'span',
              {
                class: 'badge',
              },
              ph.label || def(ph.type).title
            )
          : null,
        h(
          'span',
          {
            class: 'bf-lt',
          },
          pA.text
        )
      );
    }
    function pQ() {
      const pA = n
        .filter(
          (pv) => S === 'all' || (S === 'errors' ? pv.level === 'error' || pv.level === 'warn' : true)
        )
        .slice(-300);
      clear(
        bfLogListElement,
        pA.length
          ? pA.map(pc)
          : h(
              'div',
              {
                class: 'tiny muted',
                style: {
                  padding: '8px 12px',
                },
              },
              'Журнал пуст. Включите бота или нажмите «Тест».'
            )
      );
      bfLogListElement.scrollTop = bfLogListElement.scrollHeight;
      const ph = n.filter((pv) => pv.level === 'error').length;
      clear(
        bfLogHeadElement,
        h(
          'b',
          {
            class: 'row',
            style: {
              gap: '6px',
              cursor: 'pointer',
            },
            onClick: () => {
              U = !U;
              bfLogElement.classList.toggle('collapsed', !U);
            },
          },
          icon(U ? 'chevron-down' : 'chevron-up', 14),
          'Журнал',
          ph
            ? h(
                'span',
                {
                  class: 'badge warn',
                },
                'ошибок: ' + ph
              )
            : null
        ),
        h(
          'div',
          {
            class: 'row',
            style: {
              gap: '4px',
              marginLeft: 'auto',
            },
          },
          select(
            [
              ['all', 'всё'],
              ['errors', 'ошибки и предупреждения'],
            ],
            S,
            (pv) => {
              S = pv;
              pQ();
            },
            'sm'
          ),
          iconBtn(
            'eraser',
            'Очистить',
            () => {
              n = [];
              pQ();
            },
            'ghost sm'
          )
        )
      );
    }
    function pr(pA) {
      const ph = bfStageElement.getBoundingClientRect();
      P.x = ph.width / 2 - (pA.x + NODE_W / 2) * P.z;
      P.y = ph.height / 3 - pA.y * P.z;
      b();
    }
    function pK() {
      bfPauseElement.classList.toggle('hidden', !F);
      if (!F) return;
      const pA = W?.nodes.find((ph) => ph.id === F.node);
      clear(
        bfPauseElement,
        h(
          'div',
          {
            class: 'row',
            style: {
              gap: '8px',
            },
          },
          icon('pause', 16),
          h(
            'b',
            {
              class: 'grow',
            },
            'Пауза на «' + (pA ? pA.label || def(pA.type).title : F.node) + '»'
          ),
          btn('Шаг', {
            icon: 'step-forward',
            cls: 'sm',
            onClick: () =>
              api
                .post('/bots/' + W.id + '/continue', {
                  run: F.run,
                  step: true,
                })
                .catch(toastError),
          }),
          btn('Продолжить', {
            icon: 'play',
            cls: 'sm primary',
            onClick: () =>
              api
                .post('/bots/' + W.id + '/continue', {
                  run: F.run,
                  step: false,
                })
                .catch(toastError),
          })
        ),
        F.vars
          ? h(
              'pre',
              {
                class: 'bf-pre',
              },
              JSON.stringify(F.vars, null, 2)
            )
          : null
      );
    }
    const pZ = [
      api.on('bots.state', (pA) => {
        D = pA || [];
        R();
        if (W) {
          const ph = D.find((pV) => pV.id === W.id),
            pv = !!ph?.running;
          (pv !== !!J.running || (ph && ph.info !== J.info)) &&
            api
              .get('/bots/' + W.id + '/state')
              .then((pV) => {
                J = pV;
                !pV.running && ((F = null), pK());
                N();
              })
              .catch(() => {});
        }
      }),
      api.on('bots.log', ({ bot: bot, entry: ph }) => {
        if (!W || bot !== W.id) return;
        n.push(ph);
        if (n.length > 1000) n.splice(0, n.length - 1000);
        !U && ph.level === 'error' && ((U = true), bfLogElement.classList.remove('collapsed'));
        const pv =
          bfLogListElement.scrollHeight - bfLogListElement.scrollTop - bfLogListElement.clientHeight <
          30;
        if (S === 'all' || ph.level === 'error' || ph.level === 'warn') {
          bfLogListElement.querySelector('.tiny.muted:only-child')?.remove();
          bfLogListElement.appendChild(pc(ph));
          if (pv) bfLogListElement.scrollTop = bfLogListElement.scrollHeight;
        }
        if (ph.level === 'error' && !bfLogHeadElement.querySelector('.badge.warn')) pQ();
      }),
      api.on('bots.step', (pA) => {
        if (!W || pA.bot !== W.id) return;
        if (pA.status === 'end') {
          F?.run === pA.run && ((F = null), pK());
          return;
        }
        const ph = p1.get(pA.node);
        if (!ph) return;
        if (pA.status === 'run') {
          ph.classList.add('running');
          clearTimeout(ph._t);
          ph._t = setTimeout(() => ph.classList.remove('running'), 700);
          F?.run === pA.run && ((F = null), pK());
          for (const pv of p1.values()) pv.classList.remove('paused');
        } else {
          if (pA.status === 'paused') {
            for (const element of p1.values()) element.classList.remove('paused');
            ph.classList.add('paused');
            F = {
              run: pA.run,
              node: pA.node,
              vars: pA.vars,
            };
            pK();
          } else
            pA.status === 'error' &&
              (ph.classList.add('error'),
              clearTimeout(ph._e),
              (ph._e = setTimeout(() => ph.classList.remove('error'), 5000)));
        }
      }),
    ];
    function pY() {
      const pA = !!W;
      bfMainElement.classList.toggle('hidden', !pA);
      bfNobotElement.classList.toggle('hidden', pA);
      if (!pA) {
        clear(
          bfNobotElement,
          h(
            'div',
            {
              class: 'col',
              style: {
                alignItems: 'center',
                gap: '10px',
                maxWidth: '420px',
                textAlign: 'center',
              },
            },
            icon('workflow', 40),
            h(
              'h2',
              {
                style: {
                  margin: 0,
                },
              },
              'Конструктор ботов'
            ),
            h(
              'div',
              {
                class: 'muted',
              },
              'Автоматизация рутины на ПК, боты для Telegram и Discord — без кода: соединяйте блоки «событие → действия».'
            ),
            btn('Создать бота', {
              icon: 'plus',
              cls: 'primary',
              onClick: () => pI(),
            })
          )
        );
        R();
        return;
      }
      R();
      N();
      p4();
      pf();
      pQ();
      pK();
    }
    await A();
    let pG = null;
    try {
      pG = localStorage.getItem('bots.last');
    } catch {}
    const pt = D.find((pA) => pA.id === pG)?.id || D[0]?.id || null;
    if (pt) await v(pt);
    else pY();
    this._cleanup = () => {
      pZ.forEach((pA) => pA());
      document.removeEventListener('mousemove', pn);
      document.removeEventListener('mouseup', pS);
      pj?.remove();
    };
    this._flush = w;
    this._show = () => {
      if (f)
        setTimeout(() => {
          p0();
          pp();
        }, 0);
    };
  },
  show() {
    this._show?.();
  },
  hide() {
    this._flush?.();
  },
  unmount() {
    this._cleanup?.();
  },
};
