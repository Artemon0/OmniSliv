import { api } from './api.js';
import { h, clear, icon, btn, pickFiles } from './ui.js';
export const ACTION_TYPES = {
  notify: {
    label: 'Уведомление',
    value: 'Текст уведомления',
    icon: 'bell',
  },
  ring: {
    label: 'Сигнал со звуком',
    value: 'Текст сигнала',
    icon: 'bell-ring',
  },
  run: {
    label: 'Запустить программу',
    value: 'Путь к .exe',
    args: 'Аргументы',
    browse: true,
    close: true,
    icon: 'app-window',
  },
  open: {
    label: 'Открыть файл / папку / сайт',
    value: 'Путь или https://…',
    browse: true,
    icon: 'external-link',
  },
  command: {
    label: 'Команда (cmd)',
    value: 'Например: ipconfig /flushdns',
    icon: 'terminal',
  },
  kill: {
    label: 'Закрыть процессы',
    value: 'chrome, Discord, Teams',
    icon: 'circle-x',
  },
  shutdown: {
    label: 'Выключить компьютер',
    value: 'Задержка, сек (60)',
    icon: 'power',
  },
  restart: {
    label: 'Перезагрузить',
    value: 'Задержка, сек (60)',
    icon: 'rotate-ccw',
  },
  cancelShutdown: {
    label: 'Отменить выключение',
    icon: 'ban',
  },
  sleep: {
    label: 'Спящий режим',
    icon: 'moon',
  },
  hibernate: {
    label: 'Гибернация',
    icon: 'moon-star',
  },
  lock: {
    label: 'Заблокировать экран',
    icon: 'lock',
  },
  awake: {
    label: 'Не спать',
    options: [
      ['on', 'Включить'],
      ['off', 'Выключить'],
      ['toggle', 'Переключить'],
    ],
    args: 'Минут (пусто — бессрочно)',
    icon: 'coffee',
  },
  powerplan: {
    label: 'План электропитания',
    options: [
      ['high', 'Высокая производительность'],
      ['balanced', 'Сбалансированный'],
      ['saver', 'Экономия'],
      ['ultimate', 'Максимальная производительность'],
    ],
    icon: 'zap',
  },
  boost: {
    label: 'Game Booster',
    options: [
      ['on', 'Ускорить'],
      ['off', 'Вернуть как было'],
    ],
    icon: 'rocket',
  },
  workspace: {
    label: 'Рабочее пространство',
    source: 'workspaces',
    icon: 'layout-grid',
  },
  project: {
    label: 'Запустить проект',
    source: 'projects',
    args: 'Команда (пусто — по умолчанию)',
    icon: 'folder-git-2',
  },
  timer: {
    label: 'Запустить таймер',
    value: '25m',
    args: 'Название',
    icon: 'timer',
  },
  wallpaper: {
    label: 'Сменить обои',
    value: 'Путь к картинке',
    browse: true,
    icon: 'image',
  },
  ui: {
    label: 'Открыть в OmniSliv',
    options: [
      ['gb:connect', 'Game Booster: подключить'],
      ['gb:disconnect', 'Game Booster: отключить'],
      ['module:booster', 'Game Booster'],
      ['module:notes', 'Заметки'],
      ['module:projects', 'Проекты'],
      ['module:ai', 'ИИ'],
      ['module:calendar', 'Календарь'],
      ['module:player', 'Плеер'],
      ['widget:clock', 'Виджет часов'],
      ['widget:timers', 'Виджет таймеров'],
      ['widget:stats', 'Виджет монитора ПК'],
      ['widget:player', 'Мини-плеер'],
      ['marker', 'Маркер экрана'],
      ['picker', 'Пипетка'],
      ['palette', 'Палитра команд'],
      ['clicker', 'Автокликер и макросы'],
      ['crosshair', 'Прицел: показать / убрать'],
      ['crosshair:next', 'Прицел: следующий'],
    ],
    icon: 'layout-dashboard',
  },
  macro: {
    label: 'Запустить макрос',
    source: 'macros',
    icon: 'list-video',
  },
  clicker: {
    label: 'Автокликер',
    options: [
      ['on', 'Запустить'],
      ['off', 'Остановить'],
      ['toggle', 'Переключить'],
    ],
    icon: 'mouse-pointer-click',
  },
  delay: {
    label: 'Пауза',
    value: 'Миллисекунды (1000)',
    icon: 'hourglass',
  },
};
let sources = null;
async function loadSources() {
  if (sources) return sources;
  const [o, l, D] = await Promise.all([
    api.get('/workspaces').catch(() => ({
      items: [],
    })),
    api.store.list('projects').catch(() => []),
    api.get('/macros').catch(() => []),
  ]);
  sources = {
    workspaces: o.items.map((W) => [W.id, W.name]),
    projects: l.map((W) => [W.id, W.name]),
    macros: D.map((W) => [W.id, W.name]),
  };
  setTimeout(() => (sources = null), 10000);
  return sources;
}
export function actionsEditor(o = [], { compact = false } = {}) {
  let l = o.map((J) => ({
    ...J,
  }));
  const actEditorElement = h('div', {
      class: 'act-editor',
    }),
    W = async () => {
      const J = await loadSources();
      clear(
        actEditorElement,
        l.length
          ? null
          : h(
              'div',
              {
                class: 'muted small',
              },
              'Действий нет — по умолчанию будет показан сигнал со звуком.'
            ),
        l.map((z, P) => {
          const n = ACTION_TYPES[z.type] || ACTION_TYPES.notify,
            S = h(
              'select',
              {
                class: 'select',
                onChange: () => {
                  z.type = S.value;
                  z.value = '';
                  z.args = '';
                  W();
                },
              },
              Object.entries(ACTION_TYPES).map(([X, F]) =>
                h(
                  'option',
                  {
                    value: X,
                    selected: X === z.type,
                  },
                  F.label
                )
              )
            );
          let j = null;
          if (n.options || n.source) {
            const X = n.options || J[n.source] || [];
            if (!z.value && X[0]) z.value = X[0][0];
            j = h(
              'select',
              {
                class: 'select grow',
                onChange: () => (z.value = j.value),
              },
              X.map(([F, U]) =>
                h(
                  'option',
                  {
                    value: F,
                    selected: F === z.value,
                  },
                  U
                )
              )
            );
          } else
            n.value &&
              (j = h('input', {
                class: 'input grow',
                placeholder: n.value,
                value: z.value || '',
                onInput: () => (z.value = j.value),
              }));
          const g = n.args
              ? h('input', {
                  class: 'input',
                  style: {
                    width: compact ? '120px' : '170px',
                  },
                  placeholder: n.args,
                  value: z.args || '',
                  onInput: () => (z.args = g.value),
                })
              : null,
            m = n.browse
              ? btn('', {
                  icon: 'folder-open',
                  cls: 'icon',
                  title: 'Выбрать',
                  onClick: async () => {
                    const F = await pickFiles({});
                    F[0] && ((z.value = F[0]), W());
                  },
                })
              : null,
            x = n.close
              ? h(
                  'label',
                  {
                    class: 'row small nowrap',
                    title: 'Закрыть программу при выключении рабочего пространства',
                  },
                  h('input', {
                    type: 'checkbox',
                    checked: !!z.closeOnExit,
                    onChange: (F) => (z.closeOnExit = F.target.checked),
                  }),
                  'закрывать'
                )
              : null;
          return h(
            'div',
            {
              class: 'act-row',
            },
            h(
              'span',
              {
                class: 'act-num',
              },
              P + 1
            ),
            icon(n.icon),
            S,
            j,
            m,
            g,
            x,
            btn('', {
              icon: 'arrow-up',
              cls: 'sm ghost icon',
              title: 'Выше',
              onClick: () => {
                P > 0 && (([l[P - 1], l[P]] = [l[P], l[P - 1]]), W());
              },
            }),
            btn('', {
              icon: 'trash-2',
              cls: 'sm ghost icon danger',
              title: 'Удалить',
              onClick: () => {
                l.splice(P, 1);
                W();
              },
            })
          );
        }),
        h(
          'div',
          btn('Добавить действие', {
            cls: 'sm',
            icon: 'plus',
            onClick: () => {
              l.push({
                type: 'notify',
                value: '',
              });
              W();
            },
          })
        )
      );
    };
  W();
  actEditorElement.get = () =>
    l
      .filter((J) => J.type)
      .map((J) => ({
        type: J.type,
        value: J.value || null,
        args: J.args || null,
        closeOnExit: !!J.closeOnExit,
      }));
  return actEditorElement;
}
export function describeAction(o) {
  const l = ACTION_TYPES[o.type];
  if (!l) return o.type;
  const D = l.options?.find(([W]) => W === o.value)?.[1];
  return '' + l.label + (D ? ': ' + D : o.value ? ': ' + o.value : '');
}
