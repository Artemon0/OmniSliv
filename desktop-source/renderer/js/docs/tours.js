import { settings } from '../api.js';
import { hotkeyLabel } from '../ui.js';
const hk = (o, l) => {
    const D = settings.get().hotkeys?.[o];
    return D ? hotkeyLabel(D) : l;
  },
  nav = (o) => '.sidebar .nav[data-id="' + o + '"]';
export const TOURS = {
  intro: {
    title: 'Тур по OmniDesk',
    steps: [
      {
        icon: 'sparkles',
        title: 'Добро пожаловать в OmniDesk',
        text: 'Здесь десятки инструментов в одном окне: файлы, заметки, звук, запись экрана, ИИ, игры, обслуживание ПК.\nТур займёт пару минут — его можно прервать (Esc) и пройти снова кнопкой «?» в заголовке окна.',
      },
      {
        target: '#sidebar',
        icon: 'panel-left',
        title: 'Меню модулей',
        text: 'Все модули — слева, по группам. Порядок, названия, значки и скрытие лишнего — в «Оформление → Меню».',
        keys: 'Ctrl+B',
      },
      {
        target: '#quick-search',
        icon: 'search',
        title: 'Быстрый поиск',
        text: 'Самый быстрый способ попасть куда угодно: модуль, настройка, команда («timer 10m», «calc 2^10»), вопрос ИИ.',
        keys: 'Ctrl+K',
      },
      {
        target: '[data-tour=help]',
        icon: 'circle-help',
        title: 'Кнопка «?»',
        text: 'Справка и тур по открытому модулю, общий тур, «Что нового» после обновлений, проверка ПК и «Сообщить о проблеме».',
        wait: 'click',
      },
      {
        module: 'settings',
        params: {
          section: 'hotkeys',
        },
        target: '#set-hotkeys',
        icon: 'keyboard',
        title: 'Горячие клавиши — во всех программах',
        text: () =>
          'Работают поверх игр и любых окон:\n• палитра команд — ' +
          hk('palette', 'не задано') +
          '\n• пипетка — ' +
          hk('colorPicker', 'не задано') +
          '\n• перевод с экрана — ' +
          hk('ocrTranslate', 'не задано') +
          '\n• прицел — ' +
          hk('crosshair', 'не задано') +
          '\nЛюбое сочетание можно поменять — нажмите на него.',
      },
      {
        module: 'settings',
        params: {
          section: 'remaps',
        },
        target: '#set-remaps',
        icon: 'repeat',
        title: 'Особые клавиши клавиатуры',
        text: 'Калькулятор, почта, Print Screen, Win+E — можно открыть ими окна OmniDesk вместо программ Windows. OmniDesk сам определяет, какие клавиши есть у вашей клавиатуры.',
      },
      {
        icon: 'panel-bottom',
        title: 'OmniDesk живёт в трее',
        text: 'Если закрыть окно, OmniDesk остаётся в трее (у часов): таймеры, будильники, горячие клавиши и Game Booster продолжают работать. Полностью выйти — правой кнопкой по значку в трее → «Выход».',
      },
      {
        target: nav('support'),
        icon: 'life-buoy',
        title: 'Поддержка',
        text: 'Что-то не работает? «Проверка ПК» за пару секунд покажет причину, а «Сообщить о проблеме» отправит разработчику описание со снимками и журналами. Ответ придёт прямо сюда.',
      },
      {
        icon: 'route',
        title: 'Что вам интересно?',
        text: 'Покажу самое полезное для вас — или закройте тур и исследуйте сами.',
        choices: [
          {
            label: 'Игры',
            icon: 'gamepad-2',
            tour: 'games',
          },
          {
            label: 'Работа и учёба',
            icon: 'briefcase',
            tour: 'work',
          },
          {
            label: 'Звук, видео, стримы',
            icon: 'audio-lines',
            tour: 'media',
          },
          {
            label: 'Компьютер и обслуживание',
            icon: 'cpu',
            tour: 'pc',
          },
        ],
      },
    ],
  },
  games: {
    title: 'OmniDesk для игр',
    steps: [
      {
        target: nav('booster'),
        module: 'booster',
        icon: 'rocket',
        title: 'Game Booster',
        text: 'Ускоритель соединения для игр: меньше пинг и потерь. Подключается одной кнопкой или горячей клавишей.',
      },
      {
        target: nav('crosshair'),
        module: 'crosshair',
        icon: 'crosshair',
        title: 'Прицел поверх игры',
        text: () =>
          'Свой прицел поверх любой игры: форма, цвет, размер, несколько вариантов. Показать/убрать — ' +
          hk('crosshair', 'горячей клавишей') +
          '.',
      },
      {
        target: nav('mouse'),
        module: 'mouse',
        icon: 'mouse',
        title: 'Мышь и сенса',
        text: 'Чувствительность, ускорение, перевод сенсы между играми и плавающий ползунок поверх игры.',
      },
      {
        target: nav('giveaways'),
        module: 'giveaways',
        icon: 'gift',
        title: 'Бесплатные игры',
        text: 'Раздачи Epic, Steam, GOG — с ценами для вашей страны. OmniDesk напомнит о новых.',
      },
      {
        target: nav('audio'),
        module: 'audio',
        params: {
          tab: 'voice',
        },
        icon: 'audio-lines',
        title: 'Войсченджер и саундпад',
        text: 'Измените голос в Discord и играх, звуки по горячим клавишам — в «Аудио-студии».',
      },
    ],
  },
  work: {
    title: 'OmniDesk для работы',
    steps: [
      {
        target: nav('notes'),
        module: 'notes',
        icon: 'notebook-pen',
        title: 'Заметки',
        text: 'Markdown-заметки с поиском, тегами и закреплением. Новая заметка — горячей клавишей из любой программы.',
      },
      {
        target: nav('clipboard'),
        module: 'clipboard',
        icon: 'clipboard-list',
        title: 'Буфер обмена с историей',
        text: 'Всё, что вы копировали: текст, картинки, файлы. Закрепляйте нужное, ищите по старому.',
      },
      {
        target: nav('workspaces'),
        module: 'workspaces',
        icon: 'layout-grid',
        title: 'Рабочие пространства',
        text: 'Набор программ, окон и сайтов под задачу — открывается одной кнопкой.',
      },
      {
        target: nav('ai'),
        module: 'ai',
        icon: 'bot',
        title: 'ИИ-ассистент',
        text: 'Ответит, переведёт, напишет текст — и сам откроет программу, сайт или раздел OmniDesk по просьбе. Работает и без интернета через «Локальные нейросети».',
      },
      {
        target: nav('translator'),
        module: 'translator',
        icon: 'languages',
        title: 'Переводчик и перевод с экрана',
        text: () =>
          'Перевод текста, а ещё — любой области экрана (' +
          hk('ocrTranslate', 'горячая клавиша в настройках') +
          '): игры, видео, программы без перевода.',
      },
    ],
  },
  media: {
    title: 'Звук, видео и стримы',
    steps: [
      {
        target: nav('audio'),
        module: 'audio',
        params: {
          tab: 'mixer',
        },
        icon: 'sliders-vertical',
        title: 'Аудио-студия',
        text: 'Микшер громкости по программам, войсченджер, живой перевод разговора и саундпад.',
      },
      {
        target: nav('recorder'),
        module: 'recorder',
        icon: 'circle-dot',
        title: 'Запись экрана',
        text: 'Экран, окно или область — со звуком системы и микрофона.',
      },
      {
        target: nav('downloader'),
        module: 'downloader',
        icon: 'download',
        title: 'Загрузчик медиа',
        text: 'Видео и музыка с YouTube, TikTok, VK и ещё 1800 сайтов — без водяных знаков.',
      },
      {
        target: nav('player'),
        module: 'player',
        icon: 'play',
        title: 'Плеер',
        text: 'Видео и музыка любых форматов, плейлисты, субтитры.',
      },
    ],
  },
  pc: {
    title: 'Компьютер и обслуживание',
    steps: [
      {
        target: nav('system'),
        module: 'system',
        icon: 'cpu',
        title: 'Компьютер',
        text: 'Железо, температуры, загрузка, процессы — всё о вашем ПК.',
      },
      {
        target: nav('maintenance'),
        module: 'maintenance',
        icon: 'hammer',
        title: 'Обслуживание ПК',
        text: 'Автозагрузка, удаление программ с остатками, очистка кэша, проверка системных файлов, точки восстановления.',
      },
      {
        target: nav('space'),
        module: 'space',
        icon: 'chart-pie',
        title: 'Рентген дисков',
        text: 'Что занимает место на диске — наглядной картой.',
      },
      {
        target: nav('support'),
        module: 'support',
        icon: 'stethoscope',
        title: 'Проверка ПК',
        text: 'Быстрая проверка всего, от чего зависит OmniDesk: Windows, процессор, память, место, интернет, звук.',
      },
    ],
  },
  help: {
    title: 'Кнопка «?»',
    steps: [
      {
        target: '[data-tour=help]',
        icon: 'circle-help',
        title: 'Помощь всегда под рукой',
        text: 'Здесь — справка и тур по открытому модулю, общий тур, «Что нового», проверка ПК и «Сообщить о проблеме».',
      },
    ],
  },
  support: {
    title: 'Поддержка',
    steps: [
      {
        module: 'support',
        params: {
          tab: 'check',
        },
        target: '[data-module="support"] .tabs',
        icon: 'life-buoy',
        title: 'Поддержка',
        text: '«Проверка ПК» — что может мешать OmniDesk. «Сообщить о проблеме» — письмо разработчику со снимками и журналами. «Мои обращения» — ответы.',
      },
      {
        module: 'support',
        params: {
          tab: 'report',
        },
        target: '[data-module="support"] textarea',
        icon: 'message-square-text',
        title: 'Опишите проблему',
        text: 'Что делали, что ожидали, что получилось. Снимок окна или экрана — кнопками ниже, картинку можно вставить прямо в текст (Ctrl+V).',
      },
    ],
  },
  cloud: {
    title: 'Облачная копия',
    steps: [
      {
        module: 'settings',
        params: {
          section: 'cloud',
        },
        target: '#set-cloud',
        icon: 'cloud-upload',
        title: 'Облачная копия по ключу',
        text: 'Настройки и данные модулей — на сервер, зашифрованными вашим ключом. На новом ПК: активируйте ключ → «Восстановить». Включите автокопию — и забудьте.',
      },
    ],
  },
  settings: {
    title: 'Настройки',
    steps: [
      {
        module: 'settings',
        target: '#set-hotkeys',
        icon: 'keyboard',
        title: 'Горячие клавиши',
        text: 'Нажмите на сочетание, чтобы задать своё. Левые и правые Ctrl/Alt/Shift различаются.',
      },
      {
        module: 'settings',
        params: {
          section: 'remaps',
        },
        target: '#set-remaps',
        icon: 'repeat',
        title: 'Особые клавиши',
        text: 'Калькулятор, почта, Print Screen, Win+E — на окна OmniDesk.',
      },
      {
        module: 'settings',
        params: {
          section: 'cloud',
        },
        target: '#set-cloud',
        icon: 'cloud',
        title: 'Облачная копия',
        text: 'Копия всех настроек по ключу OmniDesk.',
      },
      {
        module: 'settings',
        params: {
          section: 'usage',
        },
        target: '#set-usage',
        icon: 'chart-bar',
        title: 'Статистика модулей',
        text: 'Чем пользуетесь — и что можно скрыть из меню.',
      },
    ],
  },
  audio: {
    title: 'Аудио-студия',
    steps: [
      {
        module: 'audio',
        params: {
          tab: 'mixer',
        },
        target: '[data-module="audio"] .tabs',
        icon: 'audio-lines',
        title: 'Четыре инструмента',
        text: 'Микшер (громкость каждой программы), Войсченджер (голос в Discord/играх), Живой перевод (разговор на другом языке) и Саундпад.',
      },
      {
        module: 'audio',
        params: {
          tab: 'voice',
        },
        icon: 'mic',
        title: 'VB-CABLE',
        text: 'Для войсченджера и перевода нужен виртуальный микрофон VB-CABLE — ставится одной кнопкой. В Discord/Zoom выберите микрофоном «CABLE Output».',
      },
    ],
  },
};
