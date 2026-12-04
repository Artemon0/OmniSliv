const SAVE = {
    k: 'saveTo',
    label: 'Сохранить результат в переменную',
    type: 'var',
    ph: 'result',
  },
  ADMIN = {
    k: 'adminOnly',
    label: 'Только для админов (список в «Подключениях»)',
    type: 'bool',
  },
  MATCH = {
    k: 'match',
    label: 'Как сравнивать',
    type: 'select',
    def: 'contains',
    opts: [
      ['contains', 'содержит'],
      ['exact', 'совпадает целиком'],
      ['starts', 'начинается с'],
      ['regex', 'регулярное выражение'],
    ],
  },
  TG_CHAT = {
    k: 'chatId',
    label: 'Чат (chatId)',
    type: 'text',
    ph: 'пусто — тот, откуда пришло сообщение',
  },
  TG_PARSE = {
    k: 'parseMode',
    label: 'Разметка',
    type: 'select',
    def: 'none',
    opts: [
      ['none', 'обычный текст'],
      ['HTML', 'HTML (<b>, <i>, <a>)'],
      ['MarkdownV2', 'MarkdownV2'],
    ],
  },
  TG_BUTTONS = {
    k: 'buttons',
    label: 'Кнопки под сообщением',
    type: 'area',
    rows: 3,
    ph: 'Да|yes ; Нет|no\nСайт|https://example.com',
    hint: 'Строка — ряд кнопок, кнопки в ряду через «;». «Текст|данные» — нажатие запустит триггер «Нажата кнопка», «Текст|https://…» — ссылка.',
  },
  DC_MSG = [
    {
      k: 'content',
      label: 'Текст',
      type: 'area',
      rows: 3,
    },
    {
      k: 'embedTitle',
      label: 'Карточка: заголовок',
      type: 'text',
    },
    {
      k: 'embedText',
      label: 'Карточка: текст',
      type: 'area',
      rows: 2,
    },
    {
      k: 'embedColor',
      label: 'Карточка: цвет',
      type: 'text',
      ph: '#7c5cff',
    },
    {
      k: 'buttons',
      label: 'Кнопки',
      type: 'area',
      rows: 2,
      ph: 'Принять|accept ; Отказаться|decline',
      hint: 'Строка — ряд (до 5), кнопки через «;». «Текст|id» — триггер «Нажата кнопка», «Текст|https://…» — ссылка.',
    },
  ],
  HWND = {
    k: 'hwnd',
    label: 'Окно',
    type: 'expr',
    ph: 'win.hwnd',
    hint: 'Переменная из «Найти окно» (например win или win.hwnd) или число hwnd.',
  },
  EV = {
    common: ['event.source'],
    tg: [
      'event.text',
      'event.chatId',
      'event.userId',
      'event.user',
      'event.username',
      'event.messageId',
      'event.isAdmin',
    ],
    dc: [
      'event.text',
      'event.channelId',
      'event.guildId',
      'event.userId',
      'event.user',
      'event.messageId',
      'event.isAdmin',
    ],
  };
export const GROUPS = [
  {
    id: 'trigger',
    title: 'Триггеры — с чего начать',
    icon: 'zap',
  },
  {
    id: 'logic',
    title: 'Логика и переменные',
    icon: 'git-branch',
  },
  {
    id: 'pc',
    title: 'Компьютер',
    icon: 'monitor',
  },
  {
    id: 'file',
    title: 'Файлы и сеть',
    icon: 'folder',
  },
  {
    id: 'ai',
    title: 'ИИ и данные',
    icon: 'sparkles',
  },
  {
    id: 'telegram',
    title: 'Telegram',
    icon: 'send',
  },
  {
    id: 'discord',
    title: 'Discord',
    icon: 'message-circle',
  },
];
export const PORT_LABELS = {
  out: 'далее',
  true: 'да',
  false: 'нет',
  body: 'повторять',
  done: 'после цикла',
  try: 'попробовать',
  catch: 'если ошибка',
  found: 'найдено',
  notFound: 'не найдено',
  fail: 'ошибка',
  default: 'иначе',
};
export const NODES = {
  'core.manual': {
    title: 'Запуск вручную',
    group: 'trigger',
    icon: 'play',
    trigger: true,
    help: 'Кнопка «Тест» и узел «Запустить бота» начинают отсюда.',
    fields: [
      {
        k: 'single',
        label: 'Не начинать, пока идёт прошлый запуск',
        type: 'bool',
      },
    ],
    vars: EV.common,
  },
  'pc.hotkey': {
    title: 'Горячая клавиша',
    group: 'trigger',
    icon: 'keyboard',
    trigger: true,
    fields: [
      {
        k: 'combo',
        label: 'Сочетание',
        type: 'hotkey',
      },
      {
        k: 'single',
        label: 'Не начинать, пока идёт прошлый запуск',
        type: 'bool',
        def: true,
      },
    ],
    vars: ['event.combo'],
    sum: (o) => o.combo || 'не задано',
  },
  'pc.schedule': {
    title: 'По расписанию',
    group: 'trigger',
    icon: 'clock',
    trigger: true,
    fields: [
      {
        k: 'mode',
        label: 'Когда',
        type: 'select',
        def: 'interval',
        opts: [
          ['interval', 'каждые N секунд/минут/часов'],
          ['daily', 'в определённое время'],
        ],
      },
      {
        k: 'every',
        label: 'Каждые',
        type: 'num',
        def: 5,
        show: (o) => (o.mode || 'interval') === 'interval',
      },
      {
        k: 'unit',
        label: 'Единица',
        type: 'select',
        def: 'm',
        opts: [
          ['s', 'секунд'],
          ['m', 'минут'],
          ['h', 'часов'],
        ],
        show: (o) => (o.mode || 'interval') === 'interval',
      },
      {
        k: 'now',
        label: 'Сработать сразу при включении бота',
        type: 'bool',
        show: (o) => (o.mode || 'interval') === 'interval',
      },
      {
        k: 'time',
        label: 'Время',
        type: 'time',
        def: '09:00',
        show: (o) => o.mode === 'daily',
      },
      {
        k: 'days',
        label: 'Дни недели',
        type: 'days',
        def: '1234567',
        show: (o) => o.mode === 'daily',
      },
    ],
    vars: ['event.time', 'event.date'],
    sum: (o) =>
      o.mode === 'daily'
        ? 'в ' + (o.time || '09:00')
        : 'каждые ' +
          (o.every ?? 5) +
          ' ' +
          {
            s: 'сек',
            m: 'мин',
            h: 'ч',
          }[o.unit || 'm'],
  },
  'pc.start': {
    title: 'При включении бота',
    group: 'trigger',
    icon: 'power',
    trigger: true,
    help: 'Срабатывает один раз, когда бот включается (в том числе при старте OmniDesk с автозапуском).',
    vars: EV.common,
  },
  'pc.idle': {
    title: 'Компьютер простаивает',
    group: 'trigger',
    icon: 'coffee',
    trigger: true,
    fields: [
      {
        k: 'seconds',
        label: 'Без мыши и клавиатуры, секунд',
        type: 'num',
        def: 300,
      },
    ],
    help: 'Срабатывает один раз, когда простой достиг порога; снова — после того как вы вернулись.',
    vars: ['event.seconds'],
    sum: (o) => (o.seconds ?? 300) + ' с без активности',
  },
  'pc.process': {
    title: 'Программа запущена/закрыта',
    group: 'trigger',
    icon: 'app-window',
    trigger: true,
    fields: [
      {
        k: 'name',
        label: 'Процесс',
        type: 'text',
        ph: 'notepad или chrome.exe',
      },
      {
        k: 'event',
        label: 'Событие',
        type: 'select',
        def: 'start',
        opts: [
          ['start', 'запустилась'],
          ['stop', 'закрылась'],
          ['both', 'и то, и другое'],
        ],
      },
    ],
    vars: ['event.kind', 'event.name'],
    sum: (o) => o.name || 'не задано',
  },
  'pc.window': {
    title: 'Переключились на окно',
    group: 'trigger',
    icon: 'panel-top',
    trigger: true,
    fields: [
      {
        k: 'title',
        label: 'Заголовок содержит',
        type: 'text',
      },
      {
        k: 'process',
        label: 'Процесс',
        type: 'text',
        ph: 'например steam',
      },
    ],
    vars: ['event.title', 'event.process', 'event.hwnd'],
  },
  'pc.file': {
    title: 'Файл в папке',
    group: 'trigger',
    icon: 'folder-search',
    trigger: true,
    fields: [
      {
        k: 'path',
        label: 'Папка',
        type: 'folder',
        ph: '%USERPROFILE%\\Downloads',
      },
      {
        k: 'filter',
        label: 'Маска',
        type: 'text',
        ph: '*.pdf',
        def: '*',
      },
      {
        k: 'events',
        label: 'Событие',
        type: 'select',
        def: 'created',
        opts: [
          ['created', 'появился'],
          ['changed', 'изменился'],
          ['deleted', 'удалён'],
          ['renamed', 'переименован'],
          ['all', 'любое'],
        ],
      },
      {
        k: 'subdirs',
        label: 'Включая подпапки',
        type: 'bool',
      },
    ],
    vars: ['event.path', 'event.name', 'event.ext', 'event.dir', 'event.kind'],
    sum: (o) => o.path || 'папка не выбрана',
  },
  'pc.clipboard': {
    title: 'Скопирован текст',
    group: 'trigger',
    icon: 'clipboard',
    trigger: true,
    fields: [
      {
        k: 'pattern',
        label: 'Только если текст…',
        type: 'text',
        ph: 'пусто — любой',
      },
      MATCH,
    ],
    vars: ['event.text', 'event.match'],
  },
  'pc.usb': {
    title: 'Флешка подключена',
    group: 'trigger',
    icon: 'usb',
    trigger: true,
    fields: [
      {
        k: 'event',
        label: 'Событие',
        type: 'select',
        def: 'inserted',
        opts: [
          ['inserted', 'подключена'],
          ['removed', 'извлечена'],
          ['both', 'и то, и другое'],
        ],
      },
    ],
    vars: ['event.drive', 'event.label', 'event.kind'],
  },
  'pc.webhook': {
    title: 'Вебхук (HTTP-запрос)',
    group: 'trigger',
    icon: 'webhook',
    trigger: true,
    fields: [
      {
        k: 'key',
        label: 'Ключ в адресе',
        type: 'text',
        ph: 'пусто — id узла',
      },
      {
        k: 'port',
        label: 'Порт',
        type: 'num',
        def: 48090,
      },
      {
        k: 'lan',
        label: 'Принимать из локальной сети (не только с этого ПК)',
        type: 'bool',
      },
      {
        k: 'wait',
        label: 'Ждать цепочку и вернуть ответ из «Ответ вебхуку»',
        type: 'bool',
      },
    ],
    help: 'Адрес: http://127.0.0.1:<порт>/hook/<ключ>. Тело и параметры — в event.body, event.json, event.query.',
    vars: ['event.method', 'event.body', 'event.json', 'event.query', 'event.headers'],
  },
  'telegram.command': {
    title: 'Telegram: команда',
    group: 'trigger',
    icon: 'terminal',
    trigger: true,
    fields: [
      {
        k: 'command',
        label: 'Команда',
        type: 'text',
        ph: '/start',
        hint: 'Пусто — любая команда. Текст после команды — в event.args.',
      },
      {
        k: 'chatType',
        label: 'Где',
        type: 'select',
        def: 'any',
        opts: [
          ['any', 'везде'],
          ['private', 'только в личке'],
          ['group', 'только в группах'],
        ],
      },
      ADMIN,
    ],
    vars: [...EV.tg, 'event.command', 'event.args'],
    sum: (o) => (o.command ? '/' + String(o.command).replace(/^\//, '') : 'любая команда'),
  },
  'telegram.text': {
    title: 'Telegram: сообщение',
    group: 'trigger',
    icon: 'message-square',
    trigger: true,
    fields: [
      {
        k: 'pattern',
        label: 'Текст',
        type: 'text',
        ph: 'пусто — любое сообщение',
      },
      MATCH,
      {
        k: 'commands',
        label: 'Реагировать и на /команды',
        type: 'bool',
      },
      {
        k: 'chatType',
        label: 'Где',
        type: 'select',
        def: 'any',
        opts: [
          ['any', 'везде'],
          ['private', 'только в личке'],
          ['group', 'только в группах'],
        ],
      },
      ADMIN,
    ],
    vars: [...EV.tg, 'event.match'],
    sum: (o) => o.pattern || 'любое сообщение',
  },
  'telegram.callback': {
    title: 'Telegram: нажата кнопка',
    group: 'trigger',
    icon: 'mouse-pointer-click',
    trigger: true,
    fields: [
      {
        k: 'data',
        label: 'Данные кнопки',
        type: 'text',
        ph: 'пусто — любая кнопка',
      },
      MATCH,
      ADMIN,
    ],
    help: 'Данные — то, что после «|» в поле «Кнопки». Отвечать на нажатие необязательно — бот подтвердит сам.',
    vars: [...EV.tg, 'event.data'],
    sum: (o) => o.data || 'любая кнопка',
  },
  'telegram.file': {
    title: 'Telegram: прислали файл',
    group: 'trigger',
    icon: 'paperclip',
    trigger: true,
    fields: [
      {
        k: 'kinds',
        label: 'Тип',
        type: 'select',
        def: 'any',
        opts: [
          ['any', 'любой'],
          ['photo', 'фото'],
          ['document', 'документ'],
          ['voice', 'голосовое'],
          ['video', 'видео'],
          ['audio', 'аудио'],
        ],
      },
      ADMIN,
    ],
    vars: [...EV.tg, 'event.fileId', 'event.fileName', 'event.fileKind'],
  },
  'discord.slash': {
    title: 'Discord: слэш-команда',
    group: 'trigger',
    icon: 'slash',
    trigger: true,
    fields: [
      {
        k: 'command',
        label: 'Команда',
        type: 'text',
        ph: 'ping',
        hint: 'Латиница в нижнем регистре, цифры, «-», «_».',
      },
      {
        k: 'description',
        label: 'Описание в Discord',
        type: 'text',
      },
      {
        k: 'options',
        label: 'Параметры',
        type: 'area',
        rows: 2,
        ph: 'город!:Название города\nдни:Сколько дней',
        hint: 'По одному в строке «имя:описание», «!» после имени — обязательный. Значения — event.options.имя',
      },
      {
        k: 'ephemeral',
        label: 'Ответ видит только автор',
        type: 'bool',
      },
      ADMIN,
    ],
    vars: [...EV.dc, 'event.command', 'event.options'],
    sum: (o) => '/' + (o.command || '…'),
  },
  'discord.message': {
    title: 'Discord: сообщение',
    group: 'trigger',
    icon: 'message-circle',
    trigger: true,
    fields: [
      {
        k: 'pattern',
        label: 'Текст',
        type: 'text',
        ph: '!привет — пусто: любое',
      },
      MATCH,
      {
        k: 'channelId',
        label: 'Только в канале (ID)',
        type: 'text',
      },
      ADMIN,
    ],
    help: 'Чтобы бот видел текст, в Discord Developer Portal → Bot включите «Message Content Intent».',
    vars: [...EV.dc, 'event.match', 'event.isDm'],
    sum: (o) => o.pattern || 'любое сообщение',
  },
  'discord.button': {
    title: 'Discord: нажата кнопка',
    group: 'trigger',
    icon: 'mouse-pointer-click',
    trigger: true,
    fields: [
      {
        k: 'customId',
        label: 'ID кнопки',
        type: 'text',
        ph: 'пусто — любая',
      },
      MATCH,
    ],
    vars: [...EV.dc, 'event.customId'],
  },
  'discord.join': {
    title: 'Discord: новый участник',
    group: 'trigger',
    icon: 'user-plus',
    trigger: true,
    help: 'Нужен «Server Members Intent» в Developer Portal.',
    vars: ['event.userId', 'event.user', 'event.guildId'],
  },
  'discord.reaction': {
    title: 'Discord: реакция',
    group: 'trigger',
    icon: 'smile-plus',
    trigger: true,
    fields: [
      {
        k: 'emoji',
        label: 'Эмодзи',
        type: 'text',
        ph: '👍 — пусто: любая',
      },
    ],
    vars: [...EV.dc, 'event.emoji'],
  },
  'logic.if': {
    title: 'Если',
    group: 'logic',
    icon: 'git-branch',
    ports: ['true', 'false'],
    fields: [
      {
        k: 'cond',
        label: 'Условие',
        type: 'expr',
        ph: 'event.text contains "привет"',
        hint: 'Примеры: x > 5 · event.text == "да" · isAdmin and len(event.args) > 0',
      },
    ],
    sum: (o) => o.cond || 'условие не задано',
  },
  'logic.switch': {
    title: 'Выбор по значению',
    group: 'logic',
    icon: 'list-tree',
    fields: [
      {
        k: 'value',
        label: 'Значение',
        type: 'text',
        ph: '{{event.data}}',
      },
      {
        k: 'cases',
        label: 'Варианты (по одному в строке)',
        type: 'area',
        rows: 4,
      },
    ],
    ports: (o) => [
      ...String(o.cases || '')
        .split('\n')
        .map((l) => l.trim())
        .filter(Boolean)
        .map((l) => 'c:' + l),
      'default',
    ],
  },
  'logic.set': {
    title: 'Задать переменную',
    group: 'logic',
    icon: 'variable',
    fields: [
      {
        k: 'name',
        label: 'Переменная',
        type: 'var',
        ph: 'count',
        hint: 'bot.x — живёт, пока бот включён; store.x и ustore.x (на пользователя) — сохраняются навсегда.',
      },
      {
        k: 'mode',
        label: 'Значение — это',
        type: 'select',
        def: 'text',
        opts: [
          ['text', 'текст (можно {{вставки}})'],
          ['expr', 'выражение'],
        ],
      },
      {
        k: 'value',
        label: 'Значение',
        type: 'text',
      },
    ],
    sum: (o) => (o.name ? o.name + ' = ' + (o.value ?? '') : ''),
  },
  'logic.wait': {
    title: 'Подождать',
    group: 'logic',
    icon: 'timer',
    fields: [
      {
        k: 'ms',
        label: 'Сколько',
        type: 'num',
        def: 1,
      },
      {
        k: 'unit',
        label: 'Единица',
        type: 'select',
        def: 's',
        opts: [
          ['ms', 'мс'],
          ['s', 'секунд'],
          ['m', 'минут'],
        ],
      },
    ],
    sum: (o) =>
      (o.ms ?? 1) +
      ' ' +
      {
        ms: 'мс',
        s: 'с',
        m: 'мин',
      }[o.unit || 's'],
  },
  'logic.loop': {
    title: 'Повторять',
    group: 'logic',
    icon: 'repeat',
    ports: ['body', 'done'],
    fields: [
      {
        k: 'mode',
        label: 'Как',
        type: 'select',
        def: 'count',
        opts: [
          ['count', 'N раз'],
          ['list', 'для каждого элемента списка'],
          ['while', 'пока условие верно'],
          ['forever', 'бесконечно (до остановки)'],
        ],
      },
      {
        k: 'count',
        label: 'Сколько раз',
        type: 'num',
        def: 3,
        show: (o) => (o.mode || 'count') === 'count',
      },
      {
        k: 'list',
        label: 'Список',
        type: 'expr',
        ph: 'store.items',
        show: (o) => o.mode === 'list',
      },
      {
        k: 'cond',
        label: 'Условие',
        type: 'expr',
        show: (o) => o.mode === 'while',
      },
      {
        k: 'var',
        label: 'Текущий элемент в переменной',
        type: 'var',
        def: 'item',
        show: (o) => o.mode === 'list',
      },
    ],
    help: 'Номер шага — переменная index. «Прервать цикл» выходит досрочно.',
  },
  'logic.try': {
    title: 'Попробовать',
    group: 'logic',
    icon: 'shield',
    ports: ['try', 'catch', 'out'],
    help: 'Если в ветке «попробовать» ошибка — выполнится «если ошибка», текст ошибки в переменной error.',
  },
  'logic.log': {
    title: 'Записать в журнал',
    group: 'logic',
    icon: 'scroll-text',
    fields: [
      {
        k: 'text',
        label: 'Текст',
        type: 'text',
        ph: 'Пришло: {{event.text}}',
      },
      {
        k: 'level',
        label: 'Уровень',
        type: 'select',
        def: 'info',
        opts: [
          ['info', 'инфо'],
          ['warn', 'предупреждение'],
          ['error', 'ошибка'],
        ],
      },
    ],
    sum: (o) => o.text || '',
  },
  'logic.respond': {
    title: 'Ответ вебхуку / боту',
    group: 'logic',
    icon: 'reply',
    fields: [
      {
        k: 'body',
        label: 'Ответ',
        type: 'area',
        rows: 3,
      },
    ],
  },
  'logic.runBot': {
    title: 'Запустить бота',
    group: 'logic',
    icon: 'bot',
    fields: [
      {
        k: 'bot',
        label: 'Бот',
        type: 'pick',
        pick: 'bots',
      },
      {
        k: 'input',
        label: 'Передать (event.input)',
        type: 'text',
      },
      {
        k: 'wait',
        label: 'Дождаться результата',
        type: 'bool',
        def: true,
      },
      SAVE,
    ],
  },
  'logic.break': {
    title: 'Прервать цикл',
    group: 'logic',
    icon: 'corner-up-left',
    ports: [],
  },
  'logic.stop': {
    title: 'Стоп',
    group: 'logic',
    icon: 'octagon',
    ports: [],
    help: 'Завершает текущий запуск цепочки.',
  },
  'logic.comment': {
    title: 'Заметка',
    group: 'logic',
    icon: 'sticky-note',
    fields: [
      {
        k: 'text',
        label: 'Текст',
        type: 'area',
        rows: 3,
      },
    ],
    sum: (o) => o.text || '',
  },
  'ai.ask': {
    title: 'Спросить ИИ',
    group: 'ai',
    icon: 'sparkles',
    fields: [
      {
        k: 'prompt',
        label: 'Запрос',
        type: 'area',
        rows: 3,
        ph: '{{event.text}}',
      },
      {
        k: 'system',
        label: 'Роль / инструкция',
        type: 'area',
        rows: 2,
        ph: 'Ты вежливый помощник, отвечай коротко',
      },
      {
        k: 'memory',
        label: 'Помнить последних сообщений (0 — без памяти)',
        type: 'num',
        def: 0,
      },
      {
        ...SAVE,
        def: 'answer',
      },
    ],
    help: 'Провайдер, модель и ключи — из модуля «ИИ ассистент».',
  },
  'data.store': {
    title: 'Хранилище',
    group: 'ai',
    icon: 'database',
    fields: [
      {
        k: 'scope',
        label: 'Где',
        type: 'select',
        def: 'ustore',
        opts: [
          ['ustore', 'у пользователя (ustore)'],
          ['store', 'общее (store)'],
        ],
      },
      {
        k: 'action',
        label: 'Действие',
        type: 'select',
        def: 'set',
        opts: [
          ['set', 'записать'],
          ['get', 'прочитать'],
          ['inc', 'прибавить число'],
          ['push', 'добавить в список'],
          ['delete', 'удалить'],
        ],
      },
      {
        k: 'key',
        label: 'Ключ',
        type: 'text',
      },
      {
        k: 'value',
        label: 'Значение',
        type: 'text',
        show: (o) => (o.action || 'set') !== 'delete',
      },
      {
        k: 'max',
        label: 'Хранить не больше элементов',
        type: 'num',
        show: (o) => o.action === 'push',
      },
      SAVE,
    ],
    sum: (o) => (o.action || 'set') + ' ' + (o.scope || 'ustore') + '.' + (o.key || '?'),
  },
  'pc.notify': {
    title: 'Уведомление',
    group: 'pc',
    icon: 'bell',
    fields: [
      {
        k: 'title',
        label: 'Заголовок',
        type: 'text',
      },
      {
        k: 'text',
        label: 'Текст',
        type: 'area',
        rows: 2,
      },
    ],
    sum: (o) => o.title || o.text || '',
  },
  'pc.type': {
    title: 'Напечатать текст',
    group: 'pc',
    icon: 'type',
    fields: [
      {
        k: 'text',
        label: 'Текст',
        type: 'area',
        rows: 3,
      },
      {
        k: 'delay',
        label: 'Пауза между символами, мс',
        type: 'num',
        def: 10,
      },
    ],
    sum: (o) => o.text || '',
  },
  'pc.key': {
    title: 'Нажать клавиши',
    group: 'pc',
    icon: 'keyboard',
    fields: [
      {
        k: 'key',
        label: 'Клавиша или сочетание',
        type: 'hotkey',
        hint: 'Например Enter, Ctrl+C, Alt+Tab, Win+D',
      },
      {
        k: 'repeat',
        label: 'Повторить раз',
        type: 'num',
        def: 1,
      },
    ],
    sum: (o) => o.key || '',
  },
  'pc.click': {
    title: 'Клик мыши',
    group: 'pc',
    icon: 'mouse-pointer-click',
    fields: [
      {
        k: 'button',
        label: 'Кнопка',
        type: 'select',
        def: 'left',
        opts: [
          ['left', 'левая'],
          ['right', 'правая'],
          ['middle', 'средняя'],
        ],
      },
      {
        k: 'x',
        label: 'X',
        type: 'text',
        ph: 'пусто — где курсор',
        pickXY: true,
      },
      {
        k: 'y',
        label: 'Y',
        type: 'text',
        ph: 'пусто — где курсор',
      },
      {
        k: 'count',
        label: 'Кликов подряд',
        type: 'num',
        def: 1,
      },
    ],
    sum: (o) => (o.x || o.y ? '(' + (o.x || '·') + ', ' + (o.y || '·') + ')' : 'там, где курсор'),
  },
  'pc.move': {
    title: 'Переместить мышь',
    group: 'pc',
    icon: 'move',
    fields: [
      {
        k: 'x',
        label: 'X',
        type: 'text',
        pickXY: true,
      },
      {
        k: 'y',
        label: 'Y',
        type: 'text',
      },
    ],
    sum: (o) => '(' + (o.x ?? 0) + ', ' + (o.y ?? 0) + ')',
  },
  'pc.scroll': {
    title: 'Прокрутить колесо',
    group: 'pc',
    icon: 'mouse',
    fields: [
      {
        k: 'amount',
        label: 'Щелчков (минус — вниз)',
        type: 'num',
        def: -3,
      },
      {
        k: 'dir',
        label: 'Направление',
        type: 'select',
        def: 'v',
        opts: [
          ['v', 'вертикально'],
          ['h', 'горизонтально'],
        ],
      },
    ],
  },
  'pc.run': {
    title: 'Запустить программу',
    group: 'pc',
    icon: 'square-terminal',
    ports: ['out', 'fail'],
    fields: [
      {
        k: 'cmd',
        label: 'Программа или команда',
        type: 'file',
        ph: 'notepad.exe',
      },
      {
        k: 'args',
        label: 'Аргументы',
        type: 'text',
      },
      {
        k: 'shell',
        label: 'Через',
        type: 'select',
        def: 'none',
        opts: [
          ['none', 'напрямую'],
          ['cmd', 'cmd'],
          ['powershell', 'PowerShell'],
        ],
      },
      {
        k: 'cwd',
        label: 'Рабочая папка',
        type: 'folder',
      },
      {
        k: 'wait',
        label: 'Дождаться завершения и получить вывод',
        type: 'bool',
      },
      {
        k: 'timeout',
        label: 'Не дольше, сек',
        type: 'num',
        def: 300,
        show: (o) => o.wait,
      },
      {
        ...SAVE,
        show: (o) => o.wait,
        hint: 'Объект: .exitCode, .stdout, .stderr',
      },
    ],
    sum: (o) => o.cmd || '',
  },
  'pc.open': {
    title: 'Открыть файл или сайт',
    group: 'pc',
    icon: 'external-link',
    fields: [
      {
        k: 'target',
        label: 'Путь или адрес',
        type: 'file',
        ph: 'https://… или C:\\…',
      },
    ],
    sum: (o) => o.target || '',
  },
  'pc.window.find': {
    title: 'Найти окно',
    group: 'pc',
    icon: 'app-window',
    ports: ['found', 'notFound'],
    fields: [
      {
        k: 'title',
        label: 'Заголовок содержит',
        type: 'text',
        pickWin: true,
      },
      {
        k: 'process',
        label: 'Процесс',
        type: 'text',
      },
      {
        ...SAVE,
        def: 'win',
        hint: 'Объект: .hwnd, .title, .process, .pid',
      },
    ],
  },
  'pc.window.focus': {
    title: 'Активировать окно',
    group: 'pc',
    icon: 'focus',
    fields: [HWND],
  },
  'pc.window.state': {
    title: 'Свернуть / развернуть',
    group: 'pc',
    icon: 'maximize-2',
    fields: [
      HWND,
      {
        k: 'state',
        label: 'Сделать',
        type: 'select',
        def: 'restore',
        opts: [
          ['restore', 'восстановить'],
          ['maximize', 'развернуть'],
          ['minimize', 'свернуть'],
        ],
      },
    ],
  },
  'pc.window.close': {
    title: 'Закрыть окно',
    group: 'pc',
    icon: 'x-square',
    fields: [HWND],
  },
  'pc.screenshot': {
    title: 'Снимок экрана',
    group: 'pc',
    icon: 'camera',
    fields: [
      {
        k: 'all',
        label: 'Все мониторы',
        type: 'bool',
      },
      {
        k: 'file',
        label: 'Сохранить в файл',
        type: 'text',
        ph: 'пусто — Изображения\\OmniDesk Bots',
      },
      {
        ...SAVE,
        def: 'shot',
        hint: 'Путь к PNG — его можно отправить «Telegram: фото».',
      },
    ],
  },
  'pc.findImage': {
    title: 'Найти картинку на экране',
    group: 'pc',
    icon: 'scan-search',
    ports: ['found', 'notFound'],
    fields: [
      {
        k: 'image',
        label: 'Образец (PNG)',
        type: 'file',
      },
      {
        k: 'threshold',
        label: 'Точность 0.5–1',
        type: 'num',
        def: 0.85,
      },
      {
        k: 'wait',
        label: 'Ждать появления, сек',
        type: 'num',
        def: 0,
      },
      {
        k: 'click',
        label: 'Кликнуть по найденному',
        type: 'bool',
      },
      {
        ...SAVE,
        def: 'pos',
        hint: 'Объект: .x, .y (центр), .w, .h',
      },
    ],
  },
  'pc.clipboard.get': {
    title: 'Взять из буфера',
    group: 'pc',
    icon: 'clipboard-paste',
    fields: [
      {
        ...SAVE,
        def: 'clip',
      },
    ],
  },
  'pc.clipboard.set': {
    title: 'Положить в буфер',
    group: 'pc',
    icon: 'clipboard-copy',
    fields: [
      {
        k: 'text',
        label: 'Текст',
        type: 'area',
        rows: 2,
      },
    ],
  },
  'pc.file.read': {
    title: 'Прочитать файл',
    group: 'file',
    icon: 'file-text',
    fields: [
      {
        k: 'path',
        label: 'Файл',
        type: 'file',
      },
      {
        ...SAVE,
        def: 'text',
      },
    ],
  },
  'pc.file.write': {
    title: 'Записать в файл',
    group: 'file',
    icon: 'file-pen',
    fields: [
      {
        k: 'path',
        label: 'Файл',
        type: 'text',
        ph: 'C:\\журнал.txt',
      },
      {
        k: 'text',
        label: 'Текст',
        type: 'area',
        rows: 3,
      },
      {
        k: 'append',
        label: 'Дописать в конец',
        type: 'bool',
        def: true,
      },
      {
        k: 'newline',
        label: 'С новой строки',
        type: 'bool',
        def: true,
      },
    ],
  },
  'pc.file.op': {
    title: 'Переместить / копировать файл',
    group: 'file',
    icon: 'folder-input',
    fields: [
      {
        k: 'op',
        label: 'Действие',
        type: 'select',
        def: 'move',
        opts: [
          ['move', 'переместить'],
          ['copy', 'копировать'],
          ['delete', 'в корзину'],
        ],
      },
      {
        k: 'from',
        label: 'Что',
        type: 'text',
        ph: '{{event.path}}',
      },
      {
        k: 'to',
        label: 'Куда (папка или новый путь)',
        type: 'folder',
        show: (o) => (o.op || 'move') !== 'delete',
      },
      SAVE,
    ],
  },
  'pc.http': {
    title: 'HTTP-запрос',
    group: 'file',
    icon: 'globe',
    ports: ['out', 'fail'],
    fields: [
      {
        k: 'method',
        label: 'Метод',
        type: 'select',
        def: 'GET',
        opts: [
          ['GET', 'GET'],
          ['POST', 'POST'],
          ['PUT', 'PUT'],
          ['PATCH', 'PATCH'],
          ['DELETE', 'DELETE'],
        ],
      },
      {
        k: 'url',
        label: 'Адрес',
        type: 'text',
        ph: 'https://api.example.com/…',
      },
      {
        k: 'headers',
        label: 'Заголовки',
        type: 'area',
        rows: 2,
        ph: 'Authorization: Bearer …',
      },
      {
        k: 'body',
        label: 'Тело',
        type: 'area',
        rows: 3,
        show: (o) => (o.method || 'GET') !== 'GET',
      },
      {
        ...SAVE,
        def: 'resp',
        hint: 'Объект: .status, .ok, .body, .json',
      },
    ],
    sum: (o) => (o.method || 'GET') + ' ' + (o.url || ''),
  },
  'telegram.send': {
    title: 'Telegram: сообщение',
    group: 'telegram',
    icon: 'send',
    fields: [
      {
        k: 'text',
        label: 'Текст',
        type: 'area',
        rows: 4,
        ph: 'Привет, {{event.user}}!',
      },
      TG_CHAT,
      TG_PARSE,
      TG_BUTTONS,
      {
        k: 'keyboard',
        label: 'Клавиатура вместо обычной',
        type: 'area',
        rows: 2,
        ph: 'Помощь ; Настройки',
        hint: 'Строка — ряд, кнопки через «;». Нажатие отправляет текст кнопки.',
      },
      {
        k: 'removeKeyboard',
        label: 'Убрать клавиатуру',
        type: 'bool',
      },
      {
        k: 'reply',
        label: 'Ответом на сообщение',
        type: 'bool',
      },
      {
        k: 'silent',
        label: 'Без звука',
        type: 'bool',
      },
      SAVE,
    ],
    sum: (o) => o.text || '',
  },
  'telegram.photo': {
    title: 'Telegram: фото',
    group: 'telegram',
    icon: 'image',
    fields: [
      {
        k: 'photo',
        label: 'Фото: файл, ссылка или file_id',
        type: 'file',
        ph: '{{shot}}',
      },
      {
        k: 'caption',
        label: 'Подпись',
        type: 'text',
      },
      TG_CHAT,
      TG_BUTTONS,
      SAVE,
    ],
  },
  'telegram.document': {
    title: 'Telegram: файл',
    group: 'telegram',
    icon: 'file-up',
    fields: [
      {
        k: 'file',
        label: 'Файл, ссылка или file_id',
        type: 'file',
      },
      {
        k: 'caption',
        label: 'Подпись',
        type: 'text',
      },
      TG_CHAT,
      SAVE,
    ],
  },
  'telegram.edit': {
    title: 'Telegram: изменить сообщение',
    group: 'telegram',
    icon: 'pencil',
    fields: [
      {
        k: 'text',
        label: 'Новый текст',
        type: 'area',
        rows: 3,
      },
      {
        k: 'messageId',
        label: 'Сообщение (id)',
        type: 'text',
        ph: 'пусто — то, под которым нажали кнопку',
      },
      TG_CHAT,
      TG_PARSE,
      TG_BUTTONS,
    ],
  },
  'telegram.answer': {
    title: 'Telegram: ответ на кнопку',
    group: 'telegram',
    icon: 'message-square-reply',
    fields: [
      {
        k: 'text',
        label: 'Всплывающий текст',
        type: 'text',
      },
      {
        k: 'alert',
        label: 'Окном, а не подсказкой',
        type: 'bool',
      },
    ],
  },
  'telegram.broadcast': {
    title: 'Telegram: рассылка',
    group: 'telegram',
    icon: 'megaphone',
    fields: [
      {
        k: 'text',
        label: 'Текст',
        type: 'area',
        rows: 3,
      },
      SAVE,
    ],
    help: 'Получают все, кто написал боту /start в личке (и не заблокировал его).',
  },
  'telegram.subscribe': {
    title: 'Telegram: подписка',
    group: 'telegram',
    icon: 'user-check',
    fields: [
      {
        k: 'action',
        label: 'Действие',
        type: 'select',
        def: 'add',
        opts: [
          ['add', 'подписать на рассылку'],
          ['remove', 'отписать'],
        ],
      },
      TG_CHAT,
    ],
  },
  'discord.reply': {
    title: 'Discord: ответить',
    group: 'discord',
    icon: 'reply',
    fields: [
      ...DC_MSG,
      {
        k: 'ephemeral',
        label: 'Видит только автор (для команд)',
        type: 'bool',
      },
      SAVE,
    ],
    sum: (o) => o.content || o.embedTitle || '',
  },
  'discord.send': {
    title: 'Discord: сообщение в канал',
    group: 'discord',
    icon: 'send',
    fields: [
      {
        k: 'channelId',
        label: 'Канал (ID)',
        type: 'text',
        ph: 'пусто — канал события',
      },
      ...DC_MSG,
      SAVE,
    ],
    sum: (o) => o.content || o.embedTitle || '',
  },
  'discord.dm': {
    title: 'Discord: в личку',
    group: 'discord',
    icon: 'mail',
    fields: [
      {
        k: 'userId',
        label: 'Пользователь (ID)',
        type: 'text',
        ph: 'пусто — автор события',
      },
      ...DC_MSG,
    ],
  },
  'discord.react': {
    title: 'Discord: поставить реакцию',
    group: 'discord',
    icon: 'smile-plus',
    fields: [
      {
        k: 'emoji',
        label: 'Эмодзи',
        type: 'text',
        ph: '👍',
      },
      {
        k: 'channelId',
        label: 'Канал',
        type: 'text',
        ph: 'пусто — из события',
      },
      {
        k: 'messageId',
        label: 'Сообщение',
        type: 'text',
        ph: 'пусто — из события',
      },
    ],
  },
  'discord.role': {
    title: 'Discord: роль',
    group: 'discord',
    icon: 'shield-check',
    fields: [
      {
        k: 'action',
        label: 'Действие',
        type: 'select',
        def: 'add',
        opts: [
          ['add', 'выдать'],
          ['remove', 'снять'],
        ],
      },
      {
        k: 'roleId',
        label: 'Роль (ID)',
        type: 'text',
      },
      {
        k: 'userId',
        label: 'Пользователь',
        type: 'text',
        ph: 'пусто — автор события',
      },
      {
        k: 'guildId',
        label: 'Сервер',
        type: 'text',
        ph: 'пусто — из события',
      },
    ],
  },
};
export function portsOf(o) {
  const l = NODES[o.type];
  if (!l) return ['out'];
  const ports = l.ports;
  if (typeof ports === 'function') return ports(o.props || {});
  return ports || ['out'];
}
export const portLabel = (o) => (o.startsWith('c:') ? o.slice(2) : PORT_LABELS[o] || o);
export function defaults(o) {
  const l = {};
  for (const D of NODES[o]?.fields || []) if (D.def !== undefined) l[D.k] = D.def;
  return l;
}
const n = (o, l, D, W, J = {}, z) => ({
    id: o,
    type: l,
    x: D,
    y: W,
    label: z,
    props: {
      ...defaults(l),
      ...J,
    },
  }),
  e = (o, l, D = 'out') => ({
    from: o,
    port: D,
    to: l,
  });
export const TEMPLATES = [
  {
    id: 'empty',
    title: 'Пустой бот',
    icon: 'file',
    desc: 'Только «Запуск вручную»',
    make: () => ({
      nodes: [n('t1', 'core.manual', 80, 60)],
      edges: [],
    }),
  },
  {
    id: 'reminder',
    title: 'Напоминание',
    icon: 'bell-ring',
    desc: 'Каждые 45 минут — «встань и разомнись»',
    make: () => ({
      nodes: [
        n('t1', 'pc.schedule', 80, 60, {
          every: 45,
          unit: 'm',
        }),
        n('a1', 'pc.notify', 80, 220, {
          title: 'Перерыв',
          text: 'Встань, разомнись и попей воды 💧',
        }),
      ],
      edges: [e('t1', 'a1')],
    }),
  },
  {
    id: 'hotkey-text',
    title: 'Шаблон текста по клавише',
    icon: 'keyboard',
    desc: 'Ctrl+Alt+P печатает подпись',
    make: () => ({
      nodes: [
        n('t1', 'pc.hotkey', 80, 60, {
          combo: 'Ctrl+Alt+P',
        }),
        n('a1', 'pc.type', 80, 220, {
          text: 'С уважением,\nИван',
        }),
      ],
      edges: [e('t1', 'a1')],
    }),
  },
  {
    id: 'downloads',
    title: 'Сортировка загрузок',
    icon: 'folder-input',
    desc: 'PDF из «Загрузок» → «Документы\\PDF»',
    make: () => ({
      nodes: [
        n('t1', 'pc.file', 80, 60, {
          path: '%USERPROFILE%\\Downloads',
          filter: '*.pdf',
          events: 'created',
        }),
        n('a1', 'pc.file.op', 80, 240, {
          op: 'move',
          from: '{{event.path}}',
          to: '%USERPROFILE%\\Documents\\PDF',
        }),
        n('a2', 'pc.notify', 80, 400, {
          title: 'Загрузки',
          text: 'Перенёс {{event.name}}',
        }),
      ],
      edges: [e('t1', 'a1'), e('a1', 'a2')],
    }),
  },
  {
    id: 'tg-echo',
    title: 'Telegram: приветствие и эхо',
    icon: 'send',
    desc: '/start и ответ на любое сообщение',
    make: () => ({
      nodes: [
        n('t1', 'telegram.command', 60, 60, {
          command: 'start',
        }),
        n('a1', 'telegram.send', 60, 240, {
          text: 'Привет, {{event.user}}! Напиши что-нибудь 🙂',
          buttons: 'Как дела?|how',
        }),
        n('t2', 'telegram.text', 340, 60),
        n('a2', 'telegram.send', 340, 240, {
          text: 'Ты написал: {{event.text}}',
          reply: true,
        }),
        n('t3', 'telegram.callback', 620, 60, {
          data: 'how',
        }),
        n('a3', 'telegram.send', 620, 240, {
          text: 'Отлично! 👍',
        }),
      ],
      edges: [e('t1', 'a1'), e('t2', 'a2'), e('t3', 'a3')],
    }),
  },
  {
    id: 'tg-ai',
    title: 'Telegram: ИИ-собеседник',
    icon: 'sparkles',
    desc: 'Отвечает через ИИ и помнит диалог',
    make: () => ({
      nodes: [
        n('t1', 'telegram.text', 80, 60),
        n('a1', 'ai.ask', 80, 230, {
          prompt: '{{event.text}}',
          system: 'Ты дружелюбный помощник. Отвечай кратко, по-русски.',
          memory: 10,
          saveTo: 'answer',
        }),
        n('a2', 'telegram.send', 80, 430, {
          text: '{{answer}}',
          reply: true,
        }),
      ],
      edges: [e('t1', 'a1'), e('a1', 'a2')],
    }),
  },
  {
    id: 'tg-pc',
    title: 'Telegram: пульт ПК',
    icon: 'monitor-smartphone',
    desc: '/shot — скриншот, только для админов',
    make: () => ({
      nodes: [
        n('t1', 'telegram.command', 80, 60, {
          command: 'shot',
          adminOnly: true,
        }),
        n('a1', 'pc.screenshot', 80, 240, {
          saveTo: 'shot',
        }),
        n('a2', 'telegram.photo', 80, 400, {
          photo: '{{shot}}',
          caption: 'Экран в {{now}}',
        }),
      ],
      edges: [e('t1', 'a1'), e('a1', 'a2')],
    }),
  },
  {
    id: 'dc-ping',
    title: 'Discord: /ping',
    icon: 'message-circle',
    desc: 'Слэш-команда с ответом',
    make: () => ({
      nodes: [
        n('t1', 'discord.slash', 80, 60, {
          command: 'ping',
          description: 'Проверить бота',
        }),
        n('a1', 'discord.reply', 80, 260, {
          content: 'Понг! 🏓 {{event.user}}',
        }),
      ],
      edges: [e('t1', 'a1')],
    }),
  },
];
