export const MODULES = [
  {
    id: 'dashboard',
    title: 'Обзор',
    icon: 'layout-dashboard',
    group: null,
    keywords: 'главная домой dashboard',
  },
  {
    id: 'explorer',
    title: 'Проводник',
    icon: 'folder-open',
    group: 'Файлы',
    keywords: 'файлы папки explorer',
    full: true,
  },
  {
    id: 'viewer',
    title: 'Открытие файлов',
    icon: 'file-code-2',
    group: 'Файлы',
    keywords: 'редактор просмотр viewer editor код',
    full: true,
  },
  {
    id: 'filetools',
    title: 'Инструменты файлов',
    icon: 'wrench',
    group: 'Файлы',
    keywords:
      'хэш переименование архив zip split конвертер медиа видео аудио mp4 mp3 wav flac gif webm из видео в аудио m4a',
  },
  {
    id: 'cloud',
    title: 'Облака',
    icon: 'cloud',
    group: 'Файлы',
    keywords: 'яндекс google drive dropbox onedrive облако',
  },
  {
    id: 'scanner',
    title: 'Дубликаты и мусор',
    icon: 'scan-search',
    group: 'Файлы',
    keywords: 'deep scanner дубликаты мусор очистка',
  },
  {
    id: 'space',
    title: 'Рентген дисков',
    icon: 'chart-pie',
    group: 'Файлы',
    keywords: 'space mapper место диск treemap',
  },
  {
    id: 'janitor',
    title: 'Санитар загрузок',
    icon: 'sparkles',
    group: 'Файлы',
    keywords: 'downloads janitor загрузки уборка',
  },
  {
    id: 'usb',
    title: 'USB-устройства',
    icon: 'usb',
    group: 'Файлы',
    keywords:
      'usb телефон планшет android mtp флешка карта памяти quest vr шлем камера телевизор передать файлы импорт фото otg переходник',
  },
  {
    id: 'crypt',
    title: 'Шифрование файлов',
    icon: 'file-lock',
    group: 'Файлы',
    keywords:
      'шифрование зашифровать расшифровать пароль на файл папку защитить файлы aes encrypt decrypt veracrypt архив с паролем секретные файлы',
  },
  {
    id: 'share',
    title: 'Передача по QR',
    icon: 'qr-code',
    group: 'Файлы',
    phone: true,
    keywords: 'qr телефон передать файлы отправить на телефон wifi share android iphone',
  },
  {
    id: 'calculator',
    title: 'Калькулятор',
    icon: 'calculator',
    group: 'Продуктивность',
    keywords: 'calc вычисления конвертер',
  },
  {
    id: 'calendar',
    title: 'Календарь',
    icon: 'calendar-days',
    group: 'Продуктивность',
    keywords: 'события напоминания calendar',
  },
  {
    id: 'notes',
    title: 'Заметки',
    icon: 'notebook-pen',
    group: 'Продуктивность',
    keywords: 'notes markdown записи',
    full: true,
  },
  {
    id: 'clipboard',
    title: 'Буфер обмена',
    icon: 'clipboard-list',
    group: 'Продуктивность',
    keywords: 'clipboard буфер обмена история копирования вставка ctrl+c скопированное',
  },
  {
    id: 'clock',
    title: 'Умные часы',
    icon: 'clock',
    group: 'Продуктивность',
    keywords: 'таймер будильник секундомер часы мировое время часовой пояс карта мира виджет',
  },
  {
    id: 'board',
    title: 'Доска',
    icon: 'pen-tool',
    group: 'Продуктивность',
    keywords: 'рисование whiteboard доска холст',
    full: true,
  },
  {
    id: 'player',
    title: 'Плеер',
    icon: 'circle-play',
    group: 'Продуктивность',
    keywords:
      'музыка видео плеер player караоке karaoke текст песни lyrics сейчас играет now playing spotify яндекс музыка youtube vk медиа треки',
    full: true,
  },
  {
    id: 'audiobooks',
    title: 'Аудиокниги',
    icon: 'book-headphones',
    group: 'Продуктивность',
    keywords:
      'аудиокниги аудиокнига книги слушать книгу audiobook audiobooks m4b mp3 главы закладки таймер сна скорость чтения литрес storytel audible букмейт',
    full: true,
  },
  {
    id: 'screentime',
    title: 'Экранное время',
    icon: 'hourglass',
    group: 'Продуктивность',
    keywords:
      'экранное время screen time сколько сижу за компьютером статистика программ приложений время в играх лимит родительский контроль трекер времени продуктивность rescuetime',
  },
  {
    id: 'workspaces',
    title: 'Рабочие пространства',
    icon: 'layout-grid',
    group: 'Продуктивность',
    keywords: 'режимы workspace мастерская студия',
  },
  {
    id: 'projects',
    title: 'Проекты',
    icon: 'folder-git-2',
    group: 'Разработка',
    keywords: 'ide разработка запуск projects',
    full: true,
  },
  {
    id: 'bots',
    title: 'Конструктор ботов',
    icon: 'workflow',
    group: 'Разработка',
    keywords: 'конструктор ботов автоматизация рутина кликер telegram discord бот сценарии flows',
    full: true,
  },
  {
    id: 'servers',
    title: 'Серверы (SSH / SFTP)',
    icon: 'server',
    group: 'Разработка',
    keywords:
      'сервер серверы ssh sftp терминал консоль vds vps выделенный хостинг putty winscp filezilla termius mobaxterm linux ubuntu debian root удалённый доступ файлы на сервере chmod',
    full: true,
  },
  {
    id: 'ai',
    title: 'ИИ ассистент',
    icon: 'bot',
    group: 'Интернет',
    keywords: 'ai chat gpt claude ollama нейросеть',
    full: true,
  },
  {
    id: 'localai',
    title: 'Локальные нейросети',
    icon: 'cpu',
    group: 'Интернет',
    keywords:
      'ollama локальные модели нейросеть llm llama qwen gemma deepseek скачать модель офлайн без интернета видеокарта',
  },
  {
    id: 'messenger',
    title: 'Мессенджер',
    unavailable: 'Пока недоступно',
    icon: 'message-circle-more',
    group: 'Интернет',
    keywords:
      'мессенджер чат переписка сообщения друзья контакты группы шифрование e2e приватный анонимный секретный signal telegram messenger chat',
    full: true,
  },
  {
    id: 'translator',
    title: 'Переводчик',
    icon: 'languages',
    group: 'Интернет',
    keywords: 'перевод перевести переводчик translate translator google язык языки',
  },
  {
    id: 'currency',
    title: 'Валюты',
    icon: 'coins',
    group: 'Интернет',
    keywords: 'курс валют конвертер currency',
  },
  {
    id: 'releases',
    title: 'Календарь игр',
    icon: 'calendar-range',
    group: 'Интернет',
    keywords:
      'календарь игр релизы игр скоро выйдут дата выхода новые игры ожидаемые игры трейлеры steam gog epic playstation ps5 плойка xbox иксбокс nintendo switch консоли upcoming games release dates',
  },
  {
    id: 'pcbuilder',
    title: 'Конструктор ПК',
    icon: 'cpu',
    group: 'Утилиты',
    keywords:
      'конструктор пк сборка компьютера собрать пк конфигуратор комплектующие совместимость процессор видеокарта материнская плата блок питания корпус dns pc builder configurator',
  },
  {
    id: 'giveaways',
    title: 'Бесплатные игры',
    icon: 'gift',
    group: 'Интернет',
    keywords: 'раздачи халява бесплатно epic games steam gog prime gaming giveaway free игры dlc',
  },
  {
    id: 'accounts',
    title: 'Мои аккаунты',
    icon: 'user-search',
    group: 'Интернет',
    keywords:
      'аккаунты учётные записи регистрации где зарегистрирован сайты сервисы удалить аккаунт почта gmail яндекс mail.ru imap логины забытые подписки отписаться войти через google vk privacy',
  },
  {
    id: 'linkview',
    title: 'Просмотр по ссылке',
    icon: 'link',
    group: 'Интернет',
    keywords:
      'ссылка url link открыть картинка видео youtube vimeo twitch vk rutube tiktok m3u8 hls dash поток pdf превью og браузер галерея',
    full: true,
  },
  {
    id: 'downloader',
    title: 'Загрузчик медиа',
    icon: 'download',
    group: 'Интернет',
    keywords: 'скачать видео тикток ютуб фото без водяного знака download yt-dlp tiktok youtube reel',
  },
  {
    id: 'browserbackup',
    title: 'Бэкап браузеров',
    icon: 'archive',
    group: 'Интернет',
    keywords:
      'бэкап резервная копия браузер закладки вкладки история расширения пароли cookies восстановить перенос chrome edge яндекс opera firefox brave vivaldi backup restore',
  },
  {
    id: 'mail',
    title: 'Временная почта',
    icon: 'mail',
    group: 'Интернет',
    keywords: 'disposable email почта одноразовая',
  },
  {
    id: 'weather',
    title: 'Погода',
    icon: 'cloud-sun',
    group: 'Интернет',
    keywords:
      'погода прогноз weather температура дождь снег ветер осадки влажность качество воздуха восход закат',
  },
  {
    id: 'system',
    title: 'Компьютер',
    icon: 'cpu',
    group: 'Система',
    keywords: 'железо cpu gpu ram мониторинг устройства',
  },
  {
    id: 'audio',
    title: 'Аудио-студия',
    icon: 'audio-waveform',
    group: 'Система',
    keywords:
      'озвучка текста espeak wav звук микшер громкость приложений eartrumpet войсченджер voice changer войсмод изменить голос discord микрофон vb-cable саундпад soundpad звуки мемы наушники колонки устройство вывода живой перевод разговора переводчик голоса синхронный перевод whisper',
  },
  {
    id: 'network',
    title: 'Сеть',
    icon: 'network',
    group: 'Система',
    keywords:
      'интернет скорость speedtest пинг ping traceroute трассировка dns wifi пароль вайфай устройства локальная сеть lan',
  },
  {
    id: 'booster',
    title: 'Game Booster',
    icon: 'rocket',
    group: 'Система',
    keywords: 'игры ускорение booster',
    os: ['win'],
    osNote: 'Ускоритель работает через службу Windows и драйвер TUN. Версия для Linux — в планах.',
  },
  {
    id: 'maintenance',
    title: 'Обслуживание ПК',
    icon: 'hammer',
    group: 'Система',
    keywords:
      'обслуживание оптимизация ускорение автозагрузка автозапуск удаление программ деинсталлятор uninstaller revo остатки кэш очистка реестр regedit ccleaner дефрагментация defrag trim ssd hdd точка восстановления откат sfc dism целостность системных файлов',
  },
  {
    id: 'parental',
    title: 'Родительский контроль',
    icon: 'baby',
    group: 'Система',
    keywords:
      'родительский контроль дети ребёнок ограничение времени лимит расписание блокировка программ сайтов parental control kids pin',
  },
  {
    id: 'notifications',
    title: 'Центр уведомлений',
    icon: 'bell-ring',
    group: 'Система',
    keywords:
      'уведомления настройка уведомлений оповещения не беспокоить dnd тихий режим история уведомлений notifications звук',
  },
  {
    id: 'awake',
    title: 'Не спать',
    icon: 'coffee',
    group: 'Система',
    keywords: 'caffeine keep awake сон',
  },
  {
    id: 'passwords',
    title: 'Пароли',
    icon: 'key-round',
    group: 'Утилиты',
    keywords: 'генератор паролей password',
  },
  {
    id: 'picker',
    title: 'Пипетка и линейка',
    icon: 'pipette',
    group: 'Утилиты',
    keywords: 'цвет color picker ruler линейка',
  },
  {
    id: 'marker',
    title: 'Маркер экрана',
    icon: 'highlighter',
    group: 'Утилиты',
    keywords: 'рисование поверх экрана screen marker',
  },
  {
    id: 'recorder',
    title: 'Запись экрана',
    icon: 'video',
    group: 'Утилиты',
    keywords:
      'запись экрана screen recorder obs видео захват микрофон звук запись рабочего стола window',
  },
  {
    id: 'phonelink',
    title: 'Телефон',
    icon: 'smartphone',
    group: 'Утилиты',
    keywords:
      'телефон включить компьютер с телефона wake on lan wol разбудить пк удалённо вне дома через интернет приложение android андроид apk мобильное приложение смартфон связать телефон подключить телефон omnidesk на телефоне управление пк с телефона',
  },
  {
    id: 'remote',
    title: 'Пульт с телефона',
    icon: 'monitor-smartphone',
    group: 'Утилиты',
    phone: true,
    keywords:
      'пульт телефон как пульт управление пк с телефона remote control тачпад мышь с телефона клавиатура с телефона громкость плеер музыка слайды презентация powerpoint листать указка выключить компьютер с телефона сон блокировка окна экран unified remote remote mouse kde connect qr',
  },
  {
    id: 'phonecam',
    title: 'Вебка с телефона',
    icon: 'webcam',
    group: 'Утилиты',
    phone: true,
    keywords:
      'вебка веб-камера вебкамера камера телефона телефон как веб-камера телефон как вебка webcam web camera phone camera droidcam iriun epoccam camo ivcam виртуальная камера virtual camera obs discord zoom стрим трансляция созвон фронтальная задняя камера qr',
  },
  {
    id: 'tablet',
    title: 'Графический планшет',
    icon: 'pen-tool',
    group: 'Утилиты',
    phone: true,
    keywords:
      'графический планшет телефон как планшет стилус перо рисовать на телефоне s pen apple pencil photoshop krita второй экран второй монитор телефон как монитор дополнительный экран',
    os: ['win'],
    osNote: 'Перо передаётся в Windows Ink; версия для Linux (uinput) — в планах.',
  },
  {
    id: 'imaging',
    title: 'Образы и флешки',
    icon: 'disc-3',
    group: 'Утилиты',
    keywords:
      'rufus руфус загрузочная флешка bootable usb записать iso на флешку установщик windows linux ventoy etcher dd img создать iso образ диска imgburn ultraiso',
  },
  {
    id: 'keys',
    title: 'Клавиатура',
    icon: 'keyboard',
    group: 'Утилиты',
    keywords: 'клавиатура счетчик кнопок клики kpm keysound звук клавиш mechvibes статистика нажатий',
  },
  {
    id: 'crosshair',
    title: 'Прицел',
    icon: 'crosshair',
    group: 'Утилиты',
    keywords: 'прицел crosshair перекрестие игры fps шутер точка поверх экрана оверлей overlay',
  },
  {
    id: 'mouse',
    title: 'Мышь и сенса',
    icon: 'mouse',
    group: 'Утилиты',
    keywords:
      'мышь mouse сенса чувствительность курсор скорость dpi ускорение ползунок hud hud-ползунок',
  },
  {
    id: 'clicker',
    title: 'Автокликер',
    icon: 'mouse-pointer-click',
    group: 'Утилиты',
    keywords: 'autoclicker кликер макрос macro автонажатие запись мыши клавиатуры',
    window: true,
  },
  {
    id: 'support',
    title: 'Поддержка',
    icon: 'life-buoy',
    group: '$bottom',
    keywords:
      'поддержка проверка пк диагностика сообщить о проблеме ошибка баг багрепорт жалоба предложение идея связаться с разработчиком обращение тормозит не работает',
  },
  {
    id: 'docs',
    title: 'Справка',
    icon: 'book-open',
    group: '$bottom',
    full: true,
    keywords:
      'справка помощь документация инструкция как пользоваться руководство help docs faq вопросы',
  },
  {
    id: 'customize',
    title: 'Оформление',
    icon: 'palette',
    group: '$bottom',
    keywords:
      'тема темы оформления цвет цвета шрифты акрил mica дизайн вид виджеты кастомизация обои фон wallpaper живые градиент картинка прозрачность стекло инструменты скрыть модули',
  },
  {
    id: 'settings',
    title: 'Настройки',
    icon: 'settings',
    group: '$bottom',
    keywords:
      'параметры settings горячие клавиши режим стример стримера трансляция streamer бекап бэкап backup резервная копия восстановить восстановление ключ лицензия активация обновления версия автозапуск трей',
  },
];
export const byId = Object.fromEntries(MODULES.map((o) => [o.id, o]));
export const phoneModulesShown = (settings) => settings?.phone?.modules === true;
const PLATFORM = globalThis.omni?.platform || 'win32';
export const OS = PLATFORM === 'win32' ? 'win' : PLATFORM === 'darwin' ? 'mac' : 'linux';
export const supported = (module) => !module?.os || module.os.includes(OS);
export const SHORTCUTS = [
  {
    module: 'maintenance',
    params: {
      tab: 'startup',
    },
    title: 'Автозагрузка',
    icon: 'rocket',
    keywords: 'автозагрузка автозапуск startup фоновые программы ускорить запуск включение windows',
  },
  {
    module: 'maintenance',
    params: {
      tab: 'apps',
    },
    title: 'Удаление программ',
    icon: 'package-x',
    keywords: 'удалить программу деинсталлятор uninstaller revo остатки установка и удаление программ',
  },
  {
    module: 'maintenance',
    params: {
      tab: 'cache',
    },
    title: 'Очистка кэша приложений',
    icon: 'brush-cleaning',
    keywords: 'кэш cache очистка discord telegram steam шейдеры nvidia temp освободить место',
  },
  {
    module: 'maintenance',
    params: {
      tab: 'registry',
    },
    title: 'Оптимизация реестра',
    icon: 'list-tree',
    keywords: 'реестр registry ошибки реестра ccleaner чистка',
  },
  {
    module: 'maintenance',
    params: {
      tab: 'disks',
    },
    title: 'Дефрагментация дисков',
    icon: 'hard-drive',
    keywords: 'дефрагментация defrag оптимизация дисков trim ssd hdd',
  },
  {
    module: 'maintenance',
    params: {
      tab: 'restore',
    },
    title: 'Точки восстановления',
    icon: 'rotate-ccw-clock',
    keywords: 'восстановление системы точка восстановления откат system restore rstrui',
  },
  {
    module: 'maintenance',
    params: {
      tab: 'check',
    },
    title: 'Проверка системных файлов',
    icon: 'shield-check',
    keywords: 'sfc scannow dism целостность системных файлов проверка windows',
  },
];
