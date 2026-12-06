import { api } from '../api.js';
import {
  h,
  clear,
  icon,
  btn,
  iconBtn,
  input,
  select,
  seg,
  toggle,
  field,
  toast,
  guard,
  modal,
  confirmDialog,
  ctxMenu,
  debounce,
  uid,
  relTime,
  pickFiles,
} from '../ui.js';
import { createTerminal } from './servers-term.js';
import { createSftp } from './servers-sftp.js';
import { hostKeyBlock, trustHostKey, hostLabel } from './servers-ui.js';
const COLORS = ['', '#7c5cff', '#3b82f6', '#22c55e', '#f59e0b', '#ef4444', '#06b6d4', '#ec4899'];
function loadCss(o) {
  const href = new URL(o, import.meta.url).href;
  if ([...document.querySelectorAll('link[rel=stylesheet]')].some((D) => D.href === href)) return;
  document.head.appendChild(
    h('link', {
      rel: 'stylesheet',
      href: href,
    })
  );
}
export default {
  async mount(root, context) {
    loadCss('../../styles/servers.css');
    loadCss('../../vendor/xterm/xterm-6.0.0.css');
    let D = [],
      W = [],
      J = null,
      z = '',
      P = false;
    const srvListElement = h('div', {
        class: 'srv-list',
      }),
      S = input({
        placeholder: 'Поиск серверов',
        cls: 'sm',
        onInput: (V) => {
          z = V.trim().toLowerCase();
          f();
        },
      }),
      srvSideElement = h(
        'aside',
        {
          class: 'srv-side',
        },
        h(
          'div',
          {
            class: 'srv-side-head',
          },
          h('b', 'Серверы'),
          h('div', {
            class: 'grow',
          }),
          iconBtn('shield-check', 'Доверенные ключи серверов', () => q()),
          iconBtn('plus', 'Добавить сервер', () => u())
        ),
        S,
        srvListElement
      ),
      srvTabsElement = h('div', {
        class: 'srv-tabs',
      }),
      srvPanesElement = h('div', {
        class: 'srv-panes',
      }),
      srvEmptyElement = h('div', {
        class: 'srv-empty',
      }),
      srvMainElement = h(
        'div',
        {
          class: 'srv-main',
        },
        srvTabsElement,
        srvPanesElement,
        srvEmptyElement
      );
    clear(
      root,
      h(
        'div',
        {
          class: 'srv',
        },
        srvSideElement,
        srvMainElement
      )
    );
    const F = (v) => D.find((V) => V.id === v);
    async function U() {
      D = (await guard(() => api.get('/servers/profiles'))) || [];
      f();
      K();
      Y();
    }
    function f() {
      const v = (d) =>
          !z || (d.name + ' ' + d.host + ' ' + d.user + ' ' + (d.group || '')).toLowerCase().includes(z),
        V = new Map();
      for (const d of D.filter(v).sort((left, right) => left.name.localeCompare(right.name, 'ru'))) {
        const C = d.group || '';
        if (!V.has(C)) V.set(C, []);
        V.get(C).push(d);
      }
      const a = [...V.keys()].sort(
        (left, right) => (left === '') - (right === '') || left.localeCompare(right, 'ru')
      );
      clear(
        srvListElement,
        D.length === 0
          ? h(
              'div',
              {
                class: 'tiny muted srv-list-empty',
              },
              'Подключений пока нет'
            )
          : a.length === 0
            ? h(
                'div',
                {
                  class: 'tiny muted srv-list-empty',
                },
                'Ничего не найдено'
              )
            : a.map((L) => [
                a.length > 1 || L
                  ? h(
                      'div',
                      {
                        class: 'srv-group',
                      },
                      L || 'Без группы'
                    )
                  : null,
                V.get(L).map(i),
              ])
      );
    }
    function i(v) {
      const V = W.filter((d) => d.profile === v.id),
        a = V.some((d) => d.ctl.state === 'on');
      return h(
        'div',
        {
          class: ['srv-item', V.some((d) => d.id === J) && 'active'],
          title: hostLabel(v),
          onClick: () =>
            y(v.id, 'term', {
              reuse: true,
            }),
          onContextmenu: (d) => s(d, v),
        },
        h('span', {
          class: ['srv-dot', a ? 'on' : V.length ? 'off' : ''],
          style: v.color
            ? {
                background: v.color,
              }
            : null,
        }),
        h(
          'div',
          {
            class: 'grow',
          },
          h(
            'div',
            {
              class: 'ellipsis small',
            },
            v.name
          ),
          h(
            'div',
            {
              class: 'ellipsis tiny muted',
            },
            hostLabel(v)
          )
        ),
        h(
          'div',
          {
            class: 'srv-item-act',
          },
          iconBtn('square-terminal', 'Новый терминал', (event) => {
            event.stopPropagation();
            y(v.id, 'term');
          }),
          iconBtn('folder-open', 'Файлы (SFTP)', (event) => {
            event.stopPropagation();
            y(v.id, 'sftp', {
              reuse: true,
            });
          }),
          iconBtn('ellipsis-vertical', 'Ещё', (event) => {
            event.stopPropagation();
            s(event, v);
          })
        )
      );
    }
    function s(v, V) {
      ctxMenu(v, [
        {
          icon: 'square-terminal',
          label: 'Новый терминал',
          onClick: () => y(V.id, 'term'),
        },
        {
          icon: 'folder-open',
          label: 'Файлы (SFTP)',
          onClick: () => y(V.id, 'sftp'),
        },
        '-',
        {
          icon: 'pencil',
          label: 'Изменить',
          onClick: () => u(V),
        },
        {
          icon: 'copy-plus',
          label: 'Дублировать',
          onClick: () =>
            u({
              ...V,
              id: null,
              name: V.name + ' (копия)',
              hasPassword: false,
              hasPassphrase: false,
            }),
        },
        {
          icon: 'plug-zap',
          label: 'Проверить подключение',
          onClick: () => I(V),
        },
        {
          icon: 'copy',
          label: 'Копировать команду ssh',
          onClick: () =>
            window.omni
              .invoke(
                'clipboard:write',
                'ssh ' +
                  (V.port !== 22 ? '-p ' + V.port + ' ' : '') +
                  (V.auth === 'key' && V.keyPath ? '-i "' + V.keyPath + '" ' : '') +
                  V.user +
                  '@' +
                  V.host
              )
              .then(() => toast('Команда скопирована')),
        },
        '-',
        {
          icon: 'trash-2',
          label: 'Удалить',
          danger: true,
          onClick: () => M(V),
        },
      ]);
    }
    async function M(v) {
      if (
        !(await confirmDialog(
          'Удалить подключение «' +
            v.name +
            '»? Сохранённый пароль тоже удалится. На самом сервере ничего не изменится.',
          {
            title: 'Удаление подключения',
            ok: 'Удалить',
            danger: true,
          }
        ))
      )
        return;
      for (const V of W.filter((a) => a.profile === v.id)) Q(V.id);
      if (await guard(() => api.del('/servers/profiles/' + v.id))) U();
    }
    async function I(v, V = {}) {
      const a = await guard(() => api.post('/servers/profiles/' + v.id + '/test', V));
      if (!a) return false;
      if (a.hostkey) {
        const d = await new Promise((C) => {
          let L = false;
          modal({
            title: 'Ключ сервера',
            icon: 'shield-question',
            body: hostKeyBlock(a.hostkey),
            actions: [
              {
                label: 'Отмена',
              },
              {
                label: a.hostkey.status === 'changed' ? 'Доверять новому ключу' : 'Доверять',
                primary: a.hostkey.status !== 'changed',
                danger: a.hostkey.status === 'changed',
                onClick: async () => {
                  L = !!(await trustHostKey(a.hostkey));
                },
              },
            ],
            onClose: () => C(L),
          });
        });
        return d ? I(v, V) : false;
      }
      if (a.auth) {
        const C = input({
          type: 'password',
          placeholder: a.auth.need === 'passphrase' ? 'Фраза-пароль ключа' : 'Пароль',
        });
        let L = true;
        const w = await new Promise((N) => {
          let k = null;
          modal({
            title: hostLabel(v),
            icon: 'lock',
            body: h(
              'div',
              {
                class: 'col',
              },
              h(
                'div',
                {
                  class: 'small dim',
                },
                a.auth.message
              ),
              C,
              h(
                'label',
                {
                  class: 'row small',
                },
                toggle(true, (B) => (L = B)),
                'Сохранить'
              )
            ),
            actions: [
              {
                label: 'Отмена',
              },
              {
                label: 'Проверить',
                primary: true,
                onClick: () => {
                  k = {
                    [a.auth.need === 'passphrase' ? 'passphrase' : 'password']: C.value,
                    save: L,
                  };
                },
              },
            ],
            onClose: () => N(k),
          });
        });
        if (!w) return false;
        const R = await I(v, w);
        if (R && L) U();
        return R;
      }
      toast(
        'Подключение работает',
        [a.system, a.server].filter(Boolean).join(' · '),
        'success',
        null,
        7000
      );
      return true;
    }
    function u(v = null) {
      const V = !v?.id;
      v = {
        port: 22,
        user: 'root',
        auth: 'password',
        ...(v || {}),
      };
      let auth = v.auth,
        d = v.color || '',
        C = false;
      const L = input({
          value: v.name || '',
          placeholder: 'Например: Мой VPS в Москве',
        }),
        w = input({
          value: v.host || '',
          placeholder: '203.0.113.10 или server.example.com',
          cls: 'mono',
        }),
        R = input({
          value: String(v.port || 22),
          type: 'number',
          min: 1,
          max: 65535,
          style: {
            width: '90px',
          },
        }),
        N = input({
          value: v.user || '',
          placeholder: 'root',
          cls: 'mono',
        }),
        k = input({
          type: 'password',
          placeholder: v.hasPassword
            ? 'сохранён — оставьте пустым, чтобы не менять'
            : 'пусто — спрашивать при входе',
        }),
        B = input({
          value: v.keyPath || '',
          placeholder: 'пусто — ключи из папки .ssh',
          cls: 'mono grow',
        }),
        e = input({
          type: 'password',
          placeholder: v.hasPassphrase
            ? 'сохранена — оставьте пустым, чтобы не менять'
            : 'если ключ защищён фразой-паролем',
        }),
        b = [...new Set(D.map((p8) => p8.group).filter(Boolean))],
        T = 'srv-groups-' + uid(),
        O = input({
          value: v.group || '',
          placeholder: 'Работа, Игры, Клиенты…',
          list: T,
        }),
        p0 = input({
          value: v.startDir || '',
          placeholder: 'пусто — домашняя папка',
          cls: 'mono',
        }),
        p1 = h(
          'div',
          {
            class: 'col',
          },
          field(
            'Пароль',
            k,
            'Хранится зашифрованным (DPAPI Windows) только на этом ПК. В облачную копию в открытом виде не попадает.'
          ),
          v.hasPassword
            ? h(
                'label',
                {
                  class: 'row small',
                },
                toggle(false, (p8) => (C = p8)),
                'Забыть сохранённый пароль'
              )
            : null
        ),
        p2 = h(
          'div',
          {
            class: 'col',
          },
          field(
            'Приватный ключ',
            h(
              'div',
              {
                class: 'row',
              },
              B,
              btn('Выбрать…', {
                icon: 'file-key',
                onClick: async () => {
                  const p8 = await pickFiles({
                    title: 'Приватный ключ (id_ed25519, id_rsa, .pem)',
                  });
                  if (p8?.[0]) B.value = p8[0];
                },
              })
            ),
            'Формат OpenSSH или PEM. Ключи PuTTY (.ppk) сначала сконвертируйте в PuTTYgen: Conversions → Export OpenSSH key.'
          ),
          field('Фраза-пароль ключа', e)
        ),
        p3 = () => {
          p1.classList.toggle('hidden', auth !== 'password');
          p2.classList.toggle('hidden', auth !== 'key');
        },
        p4 = h('div', {
          class: 'row',
        }),
        p5 = () =>
          clear(
            p4,
            COLORS.map((p8) =>
              h('div', {
                class: ['srv-sw', p8 === d && 'on'],
                style: {
                  background: p8 || 'var(--panel-2)',
                },
                title: p8 ? '' : 'Без цвета',
                onClick: () => {
                  d = p8;
                  p5();
                },
              })
            )
          );
      p5();
      p3();
      const p6 = () => ({
          id: v.id || null,
          name: L.value,
          host: w.value,
          port: Number(R.value) || 22,
          user: N.value,
          auth: auth,
          keyPath: B.value,
          group: O.value,
          color: d,
          startDir: p0.value,
          password: k.value || null,
          passphrase: e.value || null,
          clearPassword: C,
        }),
        p7 = async () => {
          const p8 = await api.post('/servers/profiles', p6());
          await U();
          return p8;
        };
      modal({
        title: V ? 'Новый сервер' : 'Подключение: ' + v.name,
        icon: 'server',
        key: 'srv-edit-profile',
        body: h(
          'div',
          {
            class: 'col',
          },
          h(
            'datalist',
            {
              id: T,
            },
            b.map((p8) =>
              h('option', {
                value: p8,
              })
            )
          ),
          h(
            'div',
            {
              class: 'row',
              style: {
                alignItems: 'flex-end',
              },
            },
            h(
              'div',
              {
                class: 'grow',
              },
              field('Адрес сервера', w)
            ),
            field('Порт', R)
          ),
          h(
            'div',
            {
              class: 'grid c2',
            },
            field('Пользователь', N),
            field('Название', L)
          ),
          field(
            'Вход',
            seg(
              [
                ['password', 'По паролю'],
                ['key', 'По ключу'],
              ],
              auth,
              (p8) => {
                auth = p8;
                p3();
              }
            )
          ),
          p1,
          p2,
          h(
            'div',
            {
              class: 'grid c2',
            },
            field('Группа', O),
            field('Папка SFTP при открытии', p0)
          ),
          field('Цвет', p4)
        ),
        actions: [
          {
            label: 'Отмена',
          },
          {
            label: 'Проверить',
            icon: 'plug-zap',
            onClick: async () => {
              const p8 = await p7();
              v.id = p8.id;
              await I(p8);
              return false;
            },
          },
          {
            label: 'Подключиться',
            icon: 'square-terminal',
            onClick: async () => {
              const p8 = await p7();
              y(p8.id, 'term');
            },
          },
          {
            label: 'Сохранить',
            primary: true,
            default: true,
            onClick: async () => {
              await p7();
              toast('Сохранено', '', 'success');
            },
          },
        ],
      });
      setTimeout(() => (V ? w : L).focus(), 40);
    }
    async function q() {
      const v = (await guard(() => api.get('/servers/hostkeys'))) || [],
        V = h('div', {
          class: 'col',
        }),
        a = (d) =>
          clear(
            V,
            d.length
              ? d.map((C) =>
                  h(
                    'div',
                    {
                      class: 'srv-hk',
                    },
                    h(
                      'div',
                      {
                        class: 'grow',
                      },
                      h(
                        'div',
                        {
                          class: 'small mono',
                        },
                        C.host
                      ),
                      h(
                        'div',
                        {
                          class: 'tiny muted mono ellipsis',
                        },
                        C.type + ' SHA256:' + C.fingerprint
                      )
                    ),
                    iconBtn('trash-2', 'Забыть ключ (при следующем входе спросим снова)', async () => {
                      const L = /^\[(.+)\]:(\d+)$/.exec(C.host);
                      if (
                        await guard(() =>
                          api.post('/servers/hostkeys/forget', {
                            host: L ? L[1] : C.host,
                            port: L ? Number(L[2]) : 22,
                          })
                        )
                      )
                        a((await api.get('/servers/hostkeys')) || []);
                    })
                  )
                )
              : h(
                  'div',
                  {
                    class: 'small muted',
                  },
                  'Пока нет доверенных ключей.'
                )
          );
      a(v);
      modal({
        title: 'Доверенные ключи серверов',
        icon: 'shield-check',
        body: h(
          'div',
          {
            class: 'col',
          },
          h(
            'div',
            {
              class: 'tiny muted',
            },
            'Отпечатки, которым вы доверились. Если ключ сервера сменится, OmniDesk предупредит. Ключи из ~/.ssh/known_hosts тоже учитываются.'
          ),
          V
        ),
        actions: [
          {
            label: 'Закрыть',
            primary: true,
          },
        ],
      });
    }
    function y(v, V, { reuse = false, path: path, id: d, silent = false } = {}) {
      if (reuse) {
        const w = W.find((R) => R.profile === v && R.kind === V);
        if (w) return (c(w.id), w);
      }
      const C = {
          id: d || uid(),
          kind: V,
          profile: v,
          path: path,
        },
        L = {
          tab: C,
          profile: () => F(v),
          onState: () => {
            K();
            f();
          },
        };
      C.ctl =
        V === 'term'
          ? createTerminal({
              ...L,
              openSftp: () =>
                y(v, 'sftp', {
                  reuse: true,
                }),
              duplicate: () => y(v, 'term'),
            })
          : createSftp({
              ...L,
              path: path,
              onPath: (R) => {
                C.path = R;
                G();
              },
              openTerminal: (R) => H(v, R),
            });
      srvPanesElement.appendChild(C.ctl.el);
      W.push(C);
      if (!silent) c(C.id);
      else K();
      G();
      return C;
    }
    function H(v, V) {
      const a = y(v, 'term'),
        interval = setInterval(() => {
          if (!W.includes(a)) return clearInterval(interval);
          a.ctl.state === 'on' &&
            (clearInterval(interval), a.ctl.sendText?.("cd '" + V.replace(/'/g, "'\\''") + "'\r"));
        }, 300);
      setTimeout(() => clearInterval(interval), 30000);
    }
    function c(v) {
      J = v;
      for (const a of W) a.ctl.el.classList.toggle('active', a.id === v);
      K();
      f();
      Y();
      const V = W.find((d) => d.id === v);
      requestAnimationFrame(() => V?.ctl.focus());
      G();
    }
    function Q(v) {
      const V = W.findIndex((d) => d.id === v);
      if (V < 0) return;
      const [a] = W.splice(V, 1);
      a.ctl.dispose();
      a.ctl.el.remove();
      if (J === v) {
        const d = W[V] || W[V - 1];
        if (d) c(d.id);
        else ((J = null), K(), f(), Y());
      } else (K(), f());
      G();
    }
    function r(v) {
      const V = F(v.profile),
        a = W.filter((C) => C.profile === v.profile && C.kind === v.kind),
        d = a.length > 1 ? ' (' + (a.indexOf(v) + 1) + ')' : '';
      return (V?.name || 'Удалён') + d;
    }
    function K() {
      clear(
        srvTabsElement,
        W.map((v) => {
          const V = F(v.profile),
            a = h(
              'div',
              {
                class: ['srv-tab', v.id === J && 'active'],
                title: V ? hostLabel(V) + (v.kind === 'sftp' && v.path ? ' · ' + v.path : '') : '',
                onClick: () => c(v.id),
                onMousedown: (event) => {
                  event.button === 1 && (event.preventDefault(), Q(v.id));
                },
                onContextmenu: (d) =>
                  ctxMenu(d, [
                    {
                      icon: 'copy-plus',
                      label: 'Дублировать',
                      onClick: () =>
                        y(v.profile, v.kind, {
                          path: v.path,
                        }),
                    },
                    {
                      icon: v.kind === 'term' ? 'folder-open' : 'square-terminal',
                      label: v.kind === 'term' ? 'Файлы (SFTP)' : 'Терминал',
                      onClick: () =>
                        y(v.profile, v.kind === 'term' ? 'sftp' : 'term', {
                          reuse: v.kind === 'term',
                        }),
                    },
                    {
                      icon: 'refresh-cw',
                      label: 'Переподключиться',
                      onClick: () => v.ctl.reconnect(),
                    },
                    '-',
                    {
                      icon: 'x',
                      label: 'Закрыть',
                      key: 'Ср. кнопка',
                      onClick: () => Q(v.id),
                    },
                    {
                      icon: 'copy-x',
                      label: 'Закрыть остальные',
                      onClick: () => W.filter((C) => C !== v).forEach((C) => Q(C.id)),
                    },
                  ]),
                draggable: true,
              },
              h('span', {
                class: [
                  'srv-dot',
                  v.ctl.state === 'on' ? 'on' : v.ctl.state === 'connecting' ? 'wait' : 'off',
                ],
              }),
              icon(v.kind === 'term' ? 'square-terminal' : 'folder-open', 14),
              h(
                'span',
                {
                  class: 'ellipsis',
                },
                r(v)
              ),
              h(
                'button',
                {
                  class: 'srv-tab-x',
                  title: 'Закрыть',
                  onClick: (event) => {
                    event.stopPropagation();
                    Q(v.id);
                  },
                },
                icon('x', 13)
              )
            );
          a.addEventListener('dragstart', (event) => {
            event.dataTransfer.setData('application/x-omni-srv-tab', v.id);
          });
          a.addEventListener('dragover', (event) => {
            if ([...event.dataTransfer.types].includes('application/x-omni-srv-tab'))
              event.preventDefault();
          });
          a.addEventListener('drop', (event) => {
            const C = event.dataTransfer.getData('application/x-omni-srv-tab');
            if (!C || C === v.id) return;
            event.preventDefault();
            event.stopPropagation();
            const L = W.findIndex((R) => R.id === C),
              [w] = W.splice(L, 1);
            W.splice(W.indexOf(v), 0, w);
            K();
            G();
          });
          return a;
        }),
        W.length
          ? h(
              'div',
              {
                class: 'srv-tab-add',
                title: 'Новая вкладка',
                onClick: (v) => Z(v),
              },
              icon('plus', 15)
            )
          : null
      );
      srvTabsElement.classList.toggle('hidden', !W.length);
    }
    function Z(v) {
      const V = W.find((a) => a.id === J);
      ctxMenu(v, [
        V
          ? {
              icon: 'square-terminal',
              label: 'Терминал: ' + (F(V.profile)?.name || ''),
              onClick: () => y(V.profile, 'term'),
            }
          : null,
        V
          ? {
              icon: 'folder-open',
              label: 'Файлы: ' + (F(V.profile)?.name || ''),
              onClick: () => y(V.profile, 'sftp'),
            }
          : null,
        V ? '-' : null,
        ...D.filter((a) => a.id !== V?.profile)
          .slice(0, 12)
          .map((a) => ({
            icon: 'server',
            label: a.name,
            onClick: () => y(a.id, 'term'),
          })),
        '-',
        {
          icon: 'plus',
          label: 'Добавить сервер…',
          onClick: () => u(),
        },
      ]);
    }
    function Y() {
      srvEmptyElement.classList.toggle('hidden', W.length > 0);
      srvPanesElement.classList.toggle('hidden', W.length === 0);
      if (W.length) return;
      const v = [...D]
        .filter((V) => V.lastUsed)
        .sort((left, right) => right.lastUsed - left.lastUsed)
        .slice(0, 5);
      clear(
        srvEmptyElement,
        D.length === 0
          ? h(
              'div',
              {
                class: 'srv-empty-in',
              },
              h(
                'div',
                {
                  class: 'empty',
                },
                icon('server'),
                h('b', 'Нет подключений'),
                h(
                  'div',
                  'Добавьте VDS, VPS или выделенный сервер: терминал SSH и файлы по SFTP — прямо в OmniSliv.'
                ),
                btn('Добавить сервер', {
                  icon: 'plus',
                  cls: 'primary',
                  onClick: () => u(),
                })
              )
            )
          : h(
              'div',
              {
                class: 'srv-empty-in',
              },
              h(
                'div',
                {
                  class: 'empty',
                },
                icon('square-terminal'),
                h('b', 'Выберите сервер слева'),
                h('div', 'Клик — терминал. Файлы — кнопка с папкой или правый клик.')
              ),
              v.length
                ? h(
                    'div',
                    {
                      class: 'card col srv-recent',
                    },
                    h(
                      'div',
                      {
                        class: 'tiny muted',
                      },
                      'Недавние'
                    ),
                    v.map((V) =>
                      h(
                        'div',
                        {
                          class: 'srv-item',
                          onClick: () =>
                            y(V.id, 'term', {
                              reuse: true,
                            }),
                        },
                        h('span', {
                          class: 'srv-dot',
                          style: V.color
                            ? {
                                background: V.color,
                              }
                            : null,
                        }),
                        h(
                          'div',
                          {
                            class: 'grow',
                          },
                          h(
                            'div',
                            {
                              class: 'small',
                            },
                            V.name
                          ),
                          h(
                            'div',
                            {
                              class: 'tiny muted',
                            },
                            hostLabel(V)
                          )
                        ),
                        h(
                          'span',
                          {
                            class: 'tiny muted',
                          },
                          relTime(V.lastUsed)
                        )
                      )
                    )
                  )
                : null
            )
      );
    }
    const G = debounce(() => {
      if (!P) return;
      api
        .put('/servers/tabs', {
          tabs: W.map((v) => ({
            id: v.id,
            kind: v.kind,
            profile: v.profile,
            path: v.kind === 'sftp' ? v.path || null : null,
          })),
          active: J,
        })
        .catch(() => {});
    }, 400);
    await U();
    const A = (await api.get('/servers/tabs').catch(() => null)) || {};
    for (const v of A.tabs || [])
      if (F(v.profile) && (v.kind === 'term' || v.kind === 'sftp'))
        y(v.profile, v.kind, {
          id: v.id,
          path: v.path || undefined,
          silent: true,
        });
    P = true;
    if (W.length) c(W.some((V) => V.id === A.active) ? A.active : W[0].id);
    else Y();
    this._fit = () => W.find((V) => V.id === J)?.ctl.fit();
    this._reload = () => U();
    this._open = (V) => {
      if (V?.profile && F(V.profile))
        y(V.profile, V.kind === 'sftp' ? 'sftp' : 'term', {
          reuse: true,
        });
    };
    this._open(context?.params);
  },
  show(params) {
    requestAnimationFrame(() => this._fit?.());
    this._reload?.();
    this._open?.(params);
  },
};
