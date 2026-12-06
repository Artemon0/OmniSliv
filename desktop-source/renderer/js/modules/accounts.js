import { api } from '../api.js';
import {
  h,
  clear,
  icon,
  btn,
  iconBtn,
  pageHead,
  guard,
  toast,
  toggle,
  seg,
  select,
  input,
  field,
  modal,
  confirmDialog,
  ctxMenu,
  copy,
  date,
  relTime,
  num,
  progress,
  empty,
} from '../ui.js';
const PROVIDERS = [
    {
      id: 'gmail',
      name: 'Gmail',
      rx: /^(gmail|googlemail)\.com$/,
      host: 'imap.gmail.com',
      port: 993,
      appUrl: 'https://myaccount.google.com/apppasswords',
      help: 'Google не пускает по обычному паролю. Включите двухэтапную аутентификацию, создайте пароль приложения (16 букв) и вставьте его сюда.',
      search: (o) => 'https://mail.google.com/mail/u/0/#search/from%3A' + encodeURIComponent(o),
    },
    {
      id: 'yandex',
      name: 'Яндекс Почта',
      rx: /^(yandex\.(ru|com|by|kz|ua|com\.tr)|ya\.ru|narod\.ru)$/,
      host: 'imap.yandex.ru',
      port: 993,
      appUrl: 'https://id.yandex.ru/security/app-passwords',
      help: 'Создайте в Яндекс ID пароль приложения типа «Почта». Если вход не проходит — включите IMAP: Почта → Все настройки → Почтовые программы.',
      search: (o) => 'https://mail.yandex.ru/#search?request=' + encodeURIComponent(o),
    },
    {
      id: 'mailru',
      name: 'Mail.ru',
      rx: /^(mail|inbox|list|bk|internet)\.ru$/,
      host: 'imap.mail.ru',
      port: 993,
      appUrl: 'https://account.mail.ru/user/2-step-auth/passwords/',
      help: 'Создайте «пароль для внешнего приложения» в настройках безопасности Mail.ru (нужен для IMAP).',
      search: (o) => 'https://e.mail.ru/search/?q_query=' + encodeURIComponent(o),
    },
    {
      id: 'rambler',
      name: 'Рамблер Почта',
      rx: /^(rambler|lenta|ro|autorambler|myrambler)\.ru$/,
      host: 'imap.rambler.ru',
      port: 993,
      help: 'Включите доступ почтовым программам: Рамблер Почта → Настройки → Программы. Пароль — от почты.',
    },
    {
      id: 'icloud',
      name: 'iCloud',
      rx: /^(icloud|me|mac)\.com$/,
      host: 'imap.mail.me.com',
      port: 993,
      appUrl: 'https://account.apple.com/account/manage',
      help: 'Нужен пароль для приложения: Apple ID → Вход и безопасность → Пароли для приложений.',
    },
    {
      id: 'yahoo',
      name: 'Yahoo',
      rx: /^(yahoo\.[a-z.]+|ymail\.com)$/,
      host: 'imap.mail.yahoo.com',
      port: 993,
      appUrl: 'https://login.yahoo.com/account/security',
      help: 'Создайте пароль приложения в разделе безопасности аккаунта Yahoo.',
    },
    {
      id: 'outlook',
      name: 'Outlook / Hotmail',
      rx: /^(outlook|hotmail|live|msn)\.[a-z.]+$/,
      host: 'outlook.office365.com',
      port: 993,
      warn: 'Microsoft отключила вход по паролю для IMAP в личных ящиках Outlook и Hotmail — подключиться, скорее всего, не получится. Сервисы из браузеров найдутся всё равно.',
    },
    {
      id: 'gmx',
      name: 'GMX',
      rx: /^gmx\.[a-z.]+$/,
      host: 'imap.gmx.com',
      port: 993,
      help: 'Включите доступ по IMAP в настройках GMX.',
    },
    {
      id: 'proton',
      name: 'Proton Mail',
      rx: /^(proton\.me|protonmail\.com|pm\.me)$/,
      host: '127.0.0.1',
      port: 1143,
      warn: 'Proton открывает IMAP только через Proton Mail Bridge: запустите Bridge и возьмите из него логин, пароль и порт.',
    },
  ],
  providerOf = (o) => PROVIDERS.find((l) => l.rx.test(String(o).split('@')[1] || '')) || null,
  GUIDES = {
    gmail: {
      status: 'ok',
      badge: 'Работает бесплатно',
      note: 'IMAP в Gmail включён всегда — отдельно включать не нужно. Обычный пароль от Google не подойдёт, нужен пароль приложения.',
      steps: [
        [
          'Включите **двухэтапную аутентификацию**: Аккаунт Google › Безопасность › Двухэтапная аутентификация. Без неё пароли приложений не создаются.',
          'https://myaccount.google.com/signinoptions/twosv',
          'Двухэтапная аутентификация',
        ],
        [
          'Создайте **пароль приложения**: Аккаунт Google › Безопасность › Пароли приложений (или найдите «Пароли приложений» в поиске аккаунта). Название — любое, например OmniSliv.',
          'https://myaccount.google.com/apppasswords',
          'Пароли приложений',
        ],
        ['Скопируйте 16 букв и вставьте в поле «Пароль приложения». Пробелы OmniSliv уберёт сам.'],
      ],
      login: 'полный адрес — name@gmail.com',
      tip: 'Нет пункта «Пароли приложений»? Значит, не включена двухэтапная проверка, включена «Расширенная защита» или вход только по ключу доступа, либо это рабочий аккаунт Google Workspace, где администратор запретил такие пароли.',
    },
    yandex: {
      status: 'paid',
      badge: 'Нужна подписка Яндекс 360',
      note: 'С 29 июня 2026 Яндекс пускает почтовые программы по IMAP только при подписке Яндекс 360. Бесплатно остались лишь сайт и приложение Яндекс Почты — без подписки вход отклоняется даже с верным паролем.',
      steps: [
        [
          'Проверьте, что у аккаунта есть **подписка Яндекс 360** (любой тариф) — без неё дальше можно не продолжать.',
          'https://yandex.ru/support/mail/ya-360.html',
          'Тарифы Яндекс 360',
        ],
        [
          'Включите доступ: Яндекс Почта › ⚙ › Все настройки › **Почтовые программы** — отметьте «С сервера imap.yandex.ru по протоколу IMAP» и «Пароли приложений и OAuth-токены».',
          'https://mail.yandex.ru/#setup/client',
          'Почтовые программы',
        ],
        [
          'Создайте пароль: Яндекс ID › Безопасность › **Пароли приложений** › «Почта». Пароль показывают один раз — сразу скопируйте.',
          'https://id.yandex.ru/security/app-passwords',
          'Пароли приложений',
        ],
      ],
      login: 'логин до @ (name) или полный адрес',
    },
    mailru: {
      status: 'paid',
      badge: 'Нужен тариф Mail Space',
      note: 'С 12 июня 2026 Mail.ru открывает IMAP для сторонних программ только в тарифе Mail Space «для работы». Без него кнопки создания пароля может не быть, а вход отклоняется. Бесплатно — только сайт и приложение Почты Mail.',
      steps: [
        ['Проверьте, что подключён **тариф Mail Space «для работы»** — без него IMAP закрыт.'],
        [
          'Включите доступ: Почта Mail.ru › Настройки › Все настройки › **Почтовые программы** — разрешите доступ к ящику из почтовых клиентов.',
        ],
        [
          'Создайте пароль: Настройки › Безопасность › **Пароли для внешних приложений** › Добавить. Выберите доступ к почте (IMAP) и скопируйте пароль.',
          'https://account.mail.ru/user/2-step-auth/passwords/',
          'Пароли для внешних приложений',
        ],
      ],
      login: 'полный адрес — name@mail.ru',
      help: 'https://help.mail.ru/mail/security/protection/external',
    },
    outlook: {
      status: 'no',
      badge: 'С паролем не заработает',
      note: 'Честно: подключить не получится. Microsoft с сентября 2024 отключила вход по паролю (Basic Auth) для IMAP в личных ящиках Outlook.com, Hotmail и Live — теперь только вход через окно Microsoft (OAuth), а OmniSliv пока умеет только пароль. Пароль приложения тоже отклоняется. В рабочих и учебных ящиках Microsoft 365 то же самое.',
      steps: [
        ['Аккаунты всё равно найдутся по **браузерам** — их сканирование почту не требует.'],
        [
          'Обходной путь: Outlook.com › Настройки › Почта › **Пересылка** — пересылайте письма на Gmail и подключите Gmail. Старые письма так не перенесутся, только новые.',
          'https://outlook.live.com/mail/0/options/mail/forwarding',
          'Пересылка в Outlook',
        ],
      ],
      login: 'полный адрес',
    },
    icloud: {
      status: 'ok',
      badge: 'Работает бесплатно',
      note: 'Нужен пароль для приложения от Apple — пароль Apple ID почта не примет. В аккаунте должна быть включена Почта iCloud (адрес @icloud.com).',
      steps: [
        [
          'Убедитесь, что у Apple ID включена **двухфакторная аутентификация** (на iPhone: Настройки › ваше имя › Вход и безопасность).',
        ],
        [
          'Откройте account.apple.com › Вход и безопасность › **Пароли для приложений** › «+», название — OmniSliv.',
          'https://account.apple.com/account/manage',
          'Аккаунт Apple',
        ],
        ['Вставьте пароль вида xxxx-xxxx-xxxx-xxxx как есть, с дефисами.'],
      ],
      login: 'имя до @ (name); если не пускает — полный адрес',
    },
    rambler: {
      status: 'ok',
      badge: 'Работает бесплатно',
      note: 'Отдельный пароль приложения Рамблеру не нужен — подходит пароль от почты, но доступ для программ надо включить.',
      steps: [
        [
          'Рамблер Почта › Настройки › **Программы** — включите «Доступ к почтовому ящику с помощью почтовых клиентов». Рамблер может попросить ввести капчу.',
          'https://mail.rambler.ru/',
          'Рамблер Почта',
        ],
        ['В поле «Пароль приложения» введите **пароль от почты**.'],
      ],
      login: 'полный адрес — name@rambler.ru',
    },
    yahoo: {
      status: 'ok',
      badge: 'Работает бесплатно',
      note: 'IMAP в Yahoo включён всегда. Обычный пароль не подойдёт — нужен пароль приложения.',
      steps: [
        [
          'Yahoo › Информация об аккаунте › Безопасность › **Создать пароль приложения** (Generate app password), название — OmniSliv.',
          'https://login.yahoo.com/myaccount/security/app-password',
          'Пароль приложения Yahoo',
        ],
        ['Скопируйте 16 букв и вставьте в поле «Пароль приложения».'],
      ],
      login: 'полный адрес — name@yahoo.com',
    },
    gmx: {
      status: 'ok',
      badge: 'Работает бесплатно',
      steps: [
        ['GMX › Настройки › **POP3 & IMAP** — включите «Разрешить доступ по POP3 и IMAP».'],
        ['Пароль — от почты (или пароль приложения, если включена двухэтапная проверка).'],
      ],
      login: 'полный адрес',
    },
    proton: {
      status: 'no',
      badge: 'Только через Bridge',
      note: 'Proton шифрует почту и открывает IMAP только через программу Proton Mail Bridge (на платных тарифах).',
      steps: [
        [
          'Установите и запустите **Proton Mail Bridge**, войдите в нём.',
          'https://proton.me/mail/bridge',
          'Proton Mail Bridge',
        ],
        ['Возьмите из Bridge логин, пароль и порт IMAP (сервер 127.0.0.1) и вставьте сюда.'],
      ],
      login: 'из Proton Mail Bridge',
    },
    other: {
      status: '',
      badge: 'Другая почта',
      steps: [
        [
          'Найдите в справке вашей почты «**настройки IMAP**» или «почтовые программы». Сервер обычно imap.ваш-домен, порт 993 (SSL). Если доступ для программ выключается — включите.',
        ],
        [
          'Если включена двухэтапная проверка — создайте **пароль приложения** в настройках безопасности. Без неё обычно подходит пароль от почты.',
        ],
        [
          '**Рабочая или учебная почта** (Google Workspace, Microsoft 365, Яндекс 360 для бизнеса): IMAP и пароли приложений может запретить администратор — тогда спросите его.',
        ],
      ],
      login: 'обычно полный адрес',
    },
  },
  GUIDE_TABS = [
    ['gmail', 'Gmail'],
    ['yandex', 'Яндекс'],
    ['mailru', 'Mail.ru'],
    ['outlook', 'Outlook'],
    ['icloud', 'iCloud'],
    ['rambler', 'Рамблер'],
    ['yahoo', 'Yahoo'],
    ['other', 'Другая'],
  ],
  MAIL_ERRORS = [
    [
      'auth',
      'Неверный логин или пароль',
      'Почта не приняла пароль. Чаще всего ввели обычный пароль вместо пароля приложения, захватили лишний символ или пароль приложения удалён. Создайте новый пароль приложения и вставьте его заново, проверьте логин.',
    ],
    [
      'apppass',
      'Нужен пароль приложения',
      'Ящик защищён двухэтапной проверкой: обычный пароль программам не подходит. Создайте пароль приложения по шагам выше.',
    ],
    [
      'imap',
      'IMAP выключен или закрыт',
      'Доступ для почтовых программ выключен в настройках почты — включите его (шаг про IMAP / почтовые программы). Яндекс и Mail.ru отвечают так же, если нет платной подписки.',
    ],
    [
      'outlook',
      'Outlook / Hotmail не пускает',
      'Microsoft отключила пароли для IMAP: ни обычный, ни пароль приложения не подойдут. Это не ошибка ввода — используйте сканирование браузеров или пересылку на Gmail.',
    ],
    [
      'admin',
      'Рабочий или учебный аккаунт',
      'В Google Workspace, Microsoft 365 и корпоративной почте IMAP и пароли приложений может запретить администратор. Тогда подключиться не выйдет — обратитесь к нему.',
    ],
    [
      'weblogin',
      'Почта просит войти через браузер',
      'Сервис заподозрил необычный вход. Откройте почту в браузере, подтвердите, что это вы, и повторите через пару минут.',
    ],
    [
      'connect',
      'Не удаётся подключиться',
      'Проверьте сервер и порт (обычно 993), интернет и VPN. Антивирус или брандмауэр может блокировать порт 993.',
    ],
    [
      'tls',
      'Ошибка TLS / сертификата',
      'Порт 993 — шифрование сразу, 143 — STARTTLS. Антивирус с проверкой почты (Kaspersky, ESET и др.) подменяет сертификат — отключите в нём проверку почтового трафика.',
    ],
  ];
function mailErrorKind(o, l) {
  const D = String(o || '');
  if (/пароль приложения, а не|application-specific|app password/i.test(D)) return 'apppass';
  if (l?.id === 'outlook' && /не пустила|AUTHENTICAT|LOGIN failed|BasicAuth/i.test(D)) return 'outlook';
  if (/BasicAuthBlocked|basic auth/i.test(D)) return 'outlook';
  if (/web ?login|via your web browser|WEBALERT/i.test(D)) return 'weblogin';
  if (
    /access rights|not have access|IMAP (access )?(is )?(disabled|not enabled)|imap.*(выключ|отключ|запрещ)|Mail Space|подписк|тариф|subscription/i.test(
      D
    )
  )
    return 'imap';
  if (/administrator|your admin|domain policy|организаци/i.test(D)) return 'admin';
  if (
    /не пустила|AUTHENTICATIONFAILED|Invalid credentials|authentication failed|LOGIN failed|AUTHENTICATE failed|неверн/i.test(
      D
    )
  )
    return 'auth';
  if (/TLS|SSL|certificate|сертификат/i.test(D)) return 'tls';
  if (/не удалось подключиться|не отвечает|timed? ?out|No such host|refused|unreachable/i.test(D))
    return 'connect';
  return null;
}
function mailErrorHint(o, l) {
  const D = l && GUIDES[l.id]?.status === 'paid';
  if ((o === 'auth' || o === 'imap') && D)
    return (
      l.name +
      ' пускает почтовые программы только с платной подпиской (' +
      GUIDES[l.id].badge.replace(/^Нужн[аы] /, '') +
      '). Если она есть — проверьте, что IMAP включён и вставлен именно пароль приложения.'
    );
  if (o === 'auth' && l && GUIDES[l.id]?.login)
    return (
      'Почта не приняла пароль. Нужен пароль приложения, а не обычный. Логин: ' +
      GUIDES[l.id].login +
      '.'
    );
  const W = MAIL_ERRORS.find(([J]) => J === o);
  return W ? W[2] : 'Проверьте адрес, пароль приложения и сервер — подробности в инструкции.';
}
const rich = (o) =>
    String(o)
      .split(/\*\*(.+?)\*\*/)
      .map((l, D) => (D % 2 ? h('b', l) : l)),
  SSO_LINKS = [
    ['Google', 'https://myaccount.google.com/connections', 'Сайты и приложения со входом через Google'],
    ['Яндекс ID', 'https://id.yandex.ru/security', 'Устройства, сервисы и входы'],
    ['VK ID', 'https://id.vk.com/account/', 'Сервисы, подключённые к VK ID'],
    ['Apple', 'https://account.apple.com/account/manage', 'Вход с Apple — список приложений'],
    ['Microsoft', 'https://account.live.com/consent/Manage', 'Приложения с доступом к аккаунту'],
    ['GitHub', 'https://github.com/settings/applications', 'OAuth-приложения'],
    ['Facebook', 'https://www.facebook.com/settings?tab=applications', 'Приложения и сайты'],
    ['Утечки паролей', 'https://haveibeenpwned.com/', 'Проверить, засветился ли адрес в утечках'],
  ],
  CONF = {
    sure: ['Аккаунт есть', 'ok'],
    likely: ['Вероятно', 'warn'],
    maybe: ['Только письма', ''],
  },
  STATUS = {
    keep: ['Оставляю', 'ok', 'check'],
    delete: ['К удалению', 'danger', 'trash-2'],
    deleted: ['Удалён', '', 'circle-check-big'],
    ignored: ['Скрыт', '', 'eye-off'],
  },
  DIFF = {
    easy: ['легко', 'ok'],
    medium: ['средне', 'warn'],
    hard: ['сложно', 'danger'],
    limited: ['частично', 'warn'],
    impossible: ['нельзя удалить', 'danger'],
  },
  CAT = {
    reg: 'регистрация',
    security: 'безопасность',
    order: 'покупка',
    news: 'рассылка',
    other: 'письмо',
  },
  saved = (() => {
    try {
      return JSON.parse(localStorage.getItem('accounts-ui') || '{}');
    } catch {
      return {};
    }
  })(),
  f = {
    q: '',
    conf: 'all',
    status: 'active',
    source: 'all',
    sort: 'last',
    account: 'all',
    ...saved,
  },
  persist = () => {
    try {
      localStorage.setItem('accounts-ui', JSON.stringify(f));
    } catch {}
  },
  open = (o) => window.omni.invoke('shell:external', o),
  year = (o) => (o ? new Date(o).getFullYear() : '');
export default {
  async mount(root) {
    let l = {
        services: [],
        mailboxes: [],
        browsers: [],
        scan: {},
      },
      D = 150;
    const W = new Set(),
      J = h('div'),
      accSwitchElement = h('div', {
        class: 'acc-switch mt',
      });
    let P = [],
      n = new Map();
    const S = h('div', {
        class: 'grid c2 mt',
      }),
      j = h('div', {
        class: 'grid c4 mt',
      }),
      g = h('div', {
        class: 'col mt',
        style: {
          gap: '8px',
        },
      }),
      accListElement = h('div', {
        class: 'acc-list',
      }),
      x = btn('Сканировать всё', {
        icon: 'refresh-cw',
        onClick: () => U({}),
      });
    clear(
      root,
      pageHead(
        'user-search',
        'Мои аккаунты',
        'Находит сайты и сервисы, где вы регистрировались: по письмам в почте, сохранённым входам и истории браузеров. Помогает вспомнить забытые аккаунты и удалить лишние.',
        [
          btn('Добавить почту', {
            icon: 'mail-plus',
            cls: 'primary',
            onClick: () => u(),
          }),
          x,
          iconBtn('ellipsis-vertical', 'Ещё', (b) =>
            ctxMenu(b, [
              {
                icon: 'file-down',
                label: 'Экспорт в CSV',
                onClick: k,
              },
              {
                icon: 'rotate-ccw',
                label: 'Пересканировать почту целиком',
                onClick: () =>
                  U({
                    full: true,
                  }),
              },
              '-',
              {
                icon: 'trash-2',
                label: 'Стереть все найденные данные',
                danger: true,
                onClick: B,
              },
            ])
          ),
        ]
      ),
      h(
        'div',
        {
          class: 'banner',
        },
        icon('shield-check'),
        h(
          'div',
          'Всё происходит на этом компьютере. Из почты читаются только заголовки писем (отправитель, тема, дата) — тексты писем не скачиваются. Из браузеров берутся адреса сайтов и логины, пароли не расшифровываются. Пароль почты хранится зашифрованным (DPAPI).'
        )
      ),
      J,
      S,
      accSwitchElement,
      j,
      g,
      accListElement,
      h(
        'div',
        {
          class: 'card mt',
        },
        h(
          'div',
          {
            class: 'card-head',
          },
          icon('link'),
          h('h3', 'Входы через соцсети и почту')
        ),
        h(
          'div',
          {
            class: 'small muted mb',
          },
          'Сайты, куда вы входили кнопкой «Войти через…», там же можно отключить. Telegram: Настройки → Конфиденциальность → Активные сеансы → Сайты.'
        ),
        h(
          'div',
          {
            class: 'acc-sso',
          },
          SSO_LINKS.map(([b, T, O]) =>
            h(
              'div',
              {
                class: 'acc-sso-item',
                onClick: () => open(T),
              },
              icon('external-link', 15),
              h(
                'div',
                {
                  class: 'col',
                  style: {
                    gap: 0,
                    minWidth: 0,
                  },
                },
                h('b', b),
                h(
                  'span',
                  {
                    class: 'tiny muted ellipsis',
                  },
                  O
                )
              )
            )
          )
        )
      ),
      h(
        'div',
        {
          class: 'tiny muted mt',
        },
        'Ссылки «как удалить аккаунт» — из открытого справочника ',
        h(
          'a',
          {
            href: '#',
            onClick: (event) => {
              event.preventDefault();
              open('https://justdeleteme.xyz');
            },
          },
          'JustDeleteMe'
        ),
        '.'
      )
    );
    async function X() {
      l = await api.get('/accounts').catch((error) => {
        toast('Аккаунты', error.message, 'error');
        return l;
      });
      F();
    }
    function F() {
      H();
      i(l.scan);
      s();
      r();
      K();
      Y();
      V();
    }
    async function U(b) {
      const T = {
          browsers: true,
          full: false,
          ...b,
        },
        O = (T.mailboxes ? l.mailboxes.filter((p1) => T.mailboxes.includes(p1.id)) : l.mailboxes).filter(
          (p1) => !p1.remembered && !p1.session
        );
      if (O.length === 1 && T.mailboxes?.length === 1) {
        const p1 = await I(O[0]);
        if (!p1) return;
        T.password = p1;
      } else
        O.length &&
          (toast(
            'Не все ящики',
            'Пароль не сохранён для: ' +
              O.map((p2) => p2.email).join(', ') +
              ' — их пропущу. Нажмите «Сканировать» у ящика, чтобы ввести пароль.',
            'warn',
            null,
            8000
          ),
          (T.mailboxes = l.mailboxes.filter((p2) => p2.remembered || p2.session).map((p2) => p2.id)));
      const p0 = await guard(() => api.post('/accounts/scan', T));
      p0 && ((l.scan = p0), i(p0));
    }
    function i(b = {}) {
      x.disabled = !!b.running;
      if (b.running) {
        const T = b.total ? (b.done / b.total) * 100 : 0;
        clear(
          J,
          h(
            'div',
            {
              class: 'card mt acc-scan',
            },
            h(
              'div',
              {
                class: 'row',
              },
              h('span', {
                class: 'spinner',
              }),
              h(
                'b',
                {
                  class: 'grow ellipsis',
                },
                b.label || 'Сканирую…'
              ),
              b.total
                ? h(
                    'span',
                    {
                      class: 'small muted mono',
                    },
                    num(b.done) + ' / ' + num(b.total)
                  )
                : null,
              btn('Остановить', {
                cls: 'sm',
                icon: 'square',
                onClick: () => api.post('/accounts/cancel'),
              })
            ),
            b.total ? progress(T, 'ok') : null
          )
        );
      } else {
        if (b.error && b.finishedAt && Date.now() - b.finishedAt < 10 * 60000)
          clear(
            J,
            h(
              'div',
              {
                class: 'banner warn mt',
              },
              icon('triangle-alert'),
              h(
                'div',
                {
                  class: 'grow',
                  style: {
                    whiteSpace: 'pre-line',
                  },
                },
                b.error
              ),
              iconBtn('x', 'Скрыть', () => {
                b.error = null;
                clear(J);
              })
            )
          );
        else clear(J);
      }
    }
    function s() {
      const mailboxes = l.mailboxes;
      clear(
        S,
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
            icon('mail'),
            h('h3', 'Почтовые ящики'),
            h(
              'div',
              {
                class: 'actions',
              },
              btn('Добавить', {
                cls: 'sm',
                icon: 'plus',
                onClick: () => u(),
              })
            )
          ),
          mailboxes.length
            ? h(
                'div',
                {
                  class: 'list',
                },
                mailboxes.map((T) =>
                  h(
                    'div',
                    {
                      class: ['item acc-src acc-src-pick', f.account === 'mb:' + q(T.email) && 'active'],
                      title: 'Показать сервисы этого ящика',
                      onClick: (O) => {
                        if (!O.target.closest('button, .acc-src-err')) Q('mb:' + q(T.email));
                      },
                      onContextMenu: (O) => M(O, T),
                    },
                    icon(T.error ? 'mail-warning' : 'mail-check'),
                    h(
                      'div',
                      {
                        class: 'col grow',
                        style: {
                          gap: '1px',
                          minWidth: 0,
                        },
                      },
                      h(
                        'b',
                        {
                          class: 'ellipsis',
                        },
                        T.email
                      ),
                      h(
                        'span',
                        {
                          class: 'tiny muted ellipsis',
                        },
                        T.lastScan
                          ? num(T.messages) + ' писем · проверено ' + relTime(T.lastScan)
                          : 'ещё не сканировался',
                        !T.remembered ? ' · пароль не сохранён' : ''
                      ),
                      T.error
                        ? h(
                            'span',
                            {
                              class: 'tiny acc-src-err',
                              title: 'Как исправить — открыть настройки ящика с инструкцией',
                              onClick: () => u(T, T.error),
                            },
                            T.error,
                            ' ',
                            h('u', 'Как исправить?')
                          )
                        : null
                    ),
                    btn('', {
                      cls: 'sm ghost icon',
                      icon: 'refresh-cw',
                      title: 'Сканировать новые письма',
                      disabled: l.scan.running,
                      onClick: () =>
                        U({
                          mailboxes: [T.id],
                          browsers: false,
                        }),
                    }),
                    iconBtn('ellipsis-vertical', 'Ещё', (O) => M(O, T))
                  )
                )
              )
            : h(
                'div',
                {
                  class: 'empty small',
                  style: {
                    padding: '18px',
                  },
                },
                icon('mail-search'),
                'Подключите почту — по письмам «Добро пожаловать», «Подтвердите адрес», «Новый вход» найдутся почти все регистрации.',
                btn('Добавить почту', {
                  cls: 'sm primary',
                  icon: 'mail-plus',
                  onClick: () => u(),
                })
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
            icon('globe'),
            h('h3', 'Браузеры'),
            h(
              'div',
              {
                class: 'actions',
              },
              btn('Сканировать', {
                cls: 'sm',
                icon: 'refresh-cw',
                disabled: l.scan.running,
                onClick: () =>
                  U({
                    mailboxes: [],
                    browsers: true,
                  }),
              })
            )
          ),
          l.browsers.length
            ? h(
                'div',
                {
                  class: 'list',
                },
                l.browsers.map((T) =>
                  h(
                    'div',
                    {
                      class: ['item acc-src acc-src-pick', f.account === y(T) && 'active'],
                      title: 'Показать сервисы этого профиля',
                      onClick: () =>
                        n.has(y(T)) ? Q(y(T)) : toast('В этом профиле нет сохранённых входов'),
                    },
                    icon('app-window'),
                    h(
                      'div',
                      {
                        class: 'col grow',
                        style: {
                          gap: '1px',
                          minWidth: 0,
                        },
                      },
                      h(
                        'b',
                        {
                          class: 'ellipsis',
                        },
                        T.browser,
                        T.profile
                          ? h(
                              'span',
                              {
                                class: 'muted',
                                style: {
                                  fontWeight: 400,
                                },
                              },
                              ' · ' + T.profile
                            )
                          : null
                      ),
                      h(
                        'span',
                        {
                          class: 'tiny muted',
                        },
                        'сохранённых входов: ' + num(T.logins) + ' · сайтов в истории: ' + num(T.sites)
                      ),
                      T.error
                        ? h(
                            'span',
                            {
                              class: 'tiny',
                              style: {
                                color: 'var(--warn)',
                              },
                            },
                            T.error
                          )
                        : null
                    )
                  )
                )
              )
            : h(
                'div',
                {
                  class: 'empty small',
                  style: {
                    padding: '18px',
                  },
                },
                icon('globe'),
                l.browsersAt
                  ? 'Браузеры не найдены'
                  : 'Chrome, Edge, Яндекс Браузер, Opera, Brave, Vivaldi и Firefox: сохранённые входы, «Войти через Google/VK/…» и страницы регистрации в истории.'
              ),
          l.browsersAt
            ? h(
                'div',
                {
                  class: 'tiny muted mt-s',
                },
                'Проверено ' + relTime(l.browsersAt)
              )
            : null
        )
      );
    }
    function M(b, T) {
      ctxMenu(b, [
        {
          icon: 'refresh-cw',
          label: 'Сканировать новые письма',
          onClick: () =>
            U({
              mailboxes: [T.id],
              browsers: false,
            }),
        },
        {
          icon: 'rotate-ccw',
          label: 'Пересканировать целиком',
          onClick: () =>
            U({
              mailboxes: [T.id],
              browsers: false,
              full: true,
            }),
        },
        {
          icon: 'key-round',
          label: 'Сменить пароль / сервер',
          onClick: () => u(T),
        },
        '-',
        {
          icon: 'trash-2',
          label: 'Отключить ящик',
          danger: true,
          onClick: async () => {
            if (
              !(await confirmDialog(
                'Отключить ' +
                  T.email +
                  '? Найденные по нему письма и сохранённый пароль будут удалены.',
                {
                  danger: true,
                  ok: 'Отключить',
                }
              ))
            )
              return;
            await guard(() => api.del('/accounts/mailboxes/' + T.id));
            X();
          },
        },
      ]);
    }
    function I(b) {
      return new Promise((T) => {
        let O = null;
        const p0 = input({
            type: 'password',
            placeholder: 'Пароль приложения',
            onEnter: () => {
              O = p0.value;
              p1.close();
            },
          }),
          p1 = modal({
            title: 'Пароль для ' + b.email,
            icon: 'key-round',
            body: h(
              'div',
              {
                class: 'col',
              },
              h(
                'div',
                {
                  class: 'small muted',
                },
                'Пароль не был сохранён. Он понадобится только на время этого сканирования.'
              ),
              p0
            ),
            actions: [
              {
                label: 'Отмена',
              },
              {
                label: 'Сканировать',
                primary: true,
                onClick: () => {
                  O = p0.value;
                },
              },
            ],
            onClose: () => T(O || null),
          });
      });
    }
    function u(b, T) {
      let O = !!b,
        p0 = null,
        p1 = null,
        p2 = (() => {
          try {
            return localStorage.getItem('accounts-mail-guide') !== '0';
          } catch {
            return true;
          }
        })();
      const p3 = input({
          value: b?.email || '',
          placeholder: 'name@gmail.com',
          type: 'email',
          onInput: () => {
            p0 = null;
            pJ();
          },
        }),
        p4 = input({
          type: 'password',
          placeholder: 'Пароль приложения',
        }),
        p5 = input({
          value: b?.host || '',
          placeholder: 'imap.example.com',
          onInput: () => {
            O = true;
            pz();
          },
        }),
        p6 = input({
          value: String(b?.port || 993),
          type: 'number',
          style: {
            width: '90px',
          },
          onInput: () => {
            O = true;
            pz();
          },
        }),
        p7 = input({
          value: b && b.user !== b.email ? b.user : '',
          placeholder: 'обычно совпадает с адресом',
        }),
        p8 = toggle(true),
        p9 = h('div', {
          class: 'col',
          style: {
            gap: '8px',
          },
        }),
        pp = h('div'),
        accGuideElement = h('div', {
          class: 'acc-guide',
        }),
        po = h(
          'details',
          {
            class: 'acc-adv',
            open: !!b,
          },
          h('summary', 'Сервер IMAP'),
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
              field('Сервер', p5)
            ),
            field('Порт', p6)
          ),
          field('Логин', p7)
        ),
        pl = () => providerOf(p3.value.trim()),
        pD = () => p0 || pl()?.id || 'other';
      function pW(px) {
        if (!px || O) return;
        p5.value = px.host;
        p6.value = String(px.port);
      }
      function pJ() {
        const px = pl();
        pW(px);
        !px &&
          !O &&
          /@[^@]+\.[^@]+$/.test(p3.value) &&
          ((p5.value = 'imap.' + p3.value.split('@')[1].trim()), (po.open = true));
        const pX = px && GUIDES[px.id];
        clear(
          p9,
          !p2 && pX && pX.status !== 'ok'
            ? h(
                'div',
                {
                  class: 'banner warn',
                },
                icon('triangle-alert'),
                h(
                  'div',
                  {
                    class: 'col',
                    style: {
                      gap: '6px',
                    },
                  },
                  h('div', h('b', px.name + ': ' + pX.badge), ' — ', pX.note),
                  h(
                    'div',
                    btn('Как подключить?', {
                      cls: 'sm',
                      icon: 'circle-help',
                      onClick: () => pP(true),
                    })
                  )
                )
              )
            : null
        );
        pz();
      }
      function pz() {
        if (!p2) return;
        const px = pD(),
          pX = GUIDES[px],
          pF = PROVIDERS.find((pI) => pI.id === px),
          pU = pl(),
          pf = GUIDE_TABS.some(([pI]) => pI === px)
            ? GUIDE_TABS
            : [...GUIDE_TABS.slice(0, -1), [px, pF?.name || px], GUIDE_TABS.at(-1)],
          pi = pF
            ? pF.host + ':' + pF.port
            : p5.value.trim()
              ? p5.value.trim() + ':' + (p6.value || 993)
              : 'imap.ваш-домен:993',
          ps = pF && p5.value.trim() === pF.host && String(p6.value) === String(pF.port),
          pM =
            {
              ok: 'ok',
              paid: 'warn',
              no: 'danger',
            }[pX.status] || '';
        clear(
          accGuideElement,
          h(
            'div',
            {
              class: 'acc-g-head',
            },
            icon('book-open', 16),
            h(
              'b',
              {
                class: 'grow',
              },
              'Как подключить почту'
            ),
            iconBtn('x', 'Скрыть инструкцию', () => pP(false))
          ),
          h(
            'div',
            {
              class: 'acc-g-tabs',
            },
            pf.map(([pI, pu]) =>
              h(
                'span',
                {
                  class: ['chip', pI === px && 'active'],
                  title: pU?.id === pI ? 'Определено по адресу' : null,
                  onClick: () => {
                    p0 = pI;
                    const pq = PROVIDERS.find((py) => py.id === pI);
                    pq && !b && ((O = false), pW(pq));
                    pJ();
                  },
                },
                pu,
                pU?.id === pI ? icon('check', 12) : null
              )
            )
          ),
          h(
            'div',
            {
              class: ['acc-g-badge', pM],
            },
            icon(
              {
                ok: 'circle-check',
                paid: 'badge-russian-ruble',
                no: 'circle-x',
              }[pX.status] || 'info',
              14
            ),
            pX.badge
          ),
          pX.note
            ? h(
                'div',
                {
                  class: 'acc-g-note',
                },
                pX.note
              )
            : null,
          h(
            'ol',
            {
              class: 'acc-g-steps',
            },
            pX.steps.map(([pI, pu, pq]) =>
              h(
                'li',
                h('div', rich(pI)),
                pu
                  ? btn(pq || 'Открыть', {
                      cls: 'sm',
                      icon: 'external-link',
                      title: pu,
                      onClick: () => open(pu),
                    })
                  : null
              )
            )
          ),
          pX.tip
            ? h(
                'div',
                {
                  class: 'acc-g-tip',
                },
                icon('lightbulb', 14),
                h('div', pX.tip)
              )
            : null,
          h(
            'div',
            {
              class: 'acc-g-kv',
            },
            h('span', 'Сервер'),
            h(
              'span',
              {
                class: 'mono',
              },
              pi,
              ' · SSL/TLS',
              ps
                ? h(
                    'span',
                    {
                      class: 'acc-g-ok',
                      title: 'Уже подставлено в поля «Сервер IMAP»',
                    },
                    icon('check', 12),
                    'подставлено'
                  )
                : null
            ),
            h('span', 'Логин'),
            h('span', pX.login || 'полный адрес'),
            h('span', 'Пароль'),
            h(
              'span',
              pX.status === 'no'
                ? '—'
                : px === 'rambler'
                  ? 'пароль от почты'
                  : 'пароль приложения, не обычный'
            )
          ),
          pX.help
            ? h(
                'a',
                {
                  href: '#',
                  class: 'tiny',
                  onClick: (event) => {
                    event.preventDefault();
                    open(pX.help);
                  },
                },
                'Официальная справка ',
                h(
                  'span',
                  {
                    class: 'muted',
                  },
                  '↗'
                )
              )
            : null,
          h(
            'details',
            {
              class: 'acc-g-errs',
              open: !!p1,
            },
            h('summary', 'Частые ошибки и что они значат'),
            MAIL_ERRORS.filter(([pI]) => pI !== 'outlook' || px === 'outlook' || p1 === 'outlook').map(
              ([pI, pu, pq]) =>
                h(
                  'div',
                  {
                    class: ['acc-g-err', pI === p1 && 'hit'],
                  },
                  h('b', pu),
                  h('div', pq)
                )
            )
          )
        );
      }
      function pP(px) {
        p2 = px;
        try {
          localStorage.setItem('accounts-mail-guide', px ? '1' : '0');
        } catch {}
        pj.classList.toggle('guide-on', px);
        pg.el.classList.toggle('acc-mail-modal', px);
        pm.classList.toggle('active', px);
        if (px) accGuideElement.scrollTop = 0;
        pJ();
      }
      function pn(px) {
        const pX = providerOf(p3.value.trim()) || (p0 && PROVIDERS.find((pF) => pF.id === p0));
        p1 = mailErrorKind(px, pX);
        clear(
          pp,
          h(
            'div',
            {
              class: 'banner acc-err',
            },
            icon('circle-alert'),
            h(
              'div',
              {
                class: 'col grow',
                style: {
                  gap: '4px',
                  minWidth: 0,
                },
              },
              h('b', p1 ? MAIL_ERRORS.find(([pF]) => pF === p1)[1] : 'Не удалось подключить'),
              h('div', mailErrorHint(p1, pX)),
              h(
                'div',
                {
                  class: 'tiny muted acc-err-raw',
                },
                'Ответ: ',
                px
              ),
              h(
                'div',
                btn('Что делать — в инструкции', {
                  cls: 'sm',
                  icon: 'circle-help',
                  onClick: () => {
                    pP(true);
                    accGuideElement.querySelector('.acc-g-err.hit')?.scrollIntoView({
                      block: 'center',
                    });
                  },
                })
              )
            )
          )
        );
        p2 &&
          (pz(),
          accGuideElement.querySelector('.acc-g-err.hit')?.scrollIntoView({
            block: 'nearest',
          }));
      }
      const accMailFormElement = h(
          'div',
          {
            class: 'col acc-mail-form',
            style: {
              gap: '12px',
            },
          },
          field('Адрес почты', p3),
          field(
            'Пароль приложения',
            p4,
            'Специальный пароль для почтовых программ из настроек безопасности почты. Обычный пароль большинство почт по IMAP не принимают.'
          ),
          p9,
          po,
          h(
            'label',
            {
              class: 'ws-check',
            },
            p8,
            'Запомнить пароль (зашифрован, нужен для досканирования новых писем)'
          ),
          pp
        ),
        pj = h(
          'div',
          {
            class: ['acc-mail', p2 && 'guide-on'],
          },
          accMailFormElement,
          accGuideElement
        ),
        pg = modal({
          title: b ? 'Почта ' + b.email : 'Подключить почту',
          icon: 'mail-plus',
          wide: true,
          body: pj,
          actions: [
            {
              label: 'Отмена',
            },
            {
              label: b ? 'Сохранить и сканировать' : 'Подключить и сканировать',
              primary: true,
              icon: 'scan-search',
              onClick: async () => {
                const px = providerOf(p3.value.trim()),
                  pX = px?.id === 'gmail' ? p4.value.replace(/\s+/g, '') : p4.value;
                clear(pp);
                try {
                  const pF = await api.post('/accounts/mailboxes', {
                    email: p3.value.trim(),
                    password: pX,
                    host: p5.value.trim(),
                    port: Number(p6.value) || 993,
                    user: p7.value.trim() || null,
                    remember: p8.input.checked,
                    scan: true,
                  });
                  toast('Почта подключена', pF.email + ': читаю заголовки писем…', 'ok');
                  X();
                } catch (error) {
                  pn(error?.message || String(error));
                  return false;
                }
              },
            },
          ],
        }),
        pm = btn('Как подключить?', {
          cls: ['sm ghost acc-help-btn', p2 && 'active'].filter(Boolean).join(' '),
          icon: 'circle-help',
          onClick: () => pP(!p2),
        });
      pg.el.querySelector('.m-head').append(pm);
      pg.el.classList.toggle('acc-mail-modal', p2);
      pJ();
      if (T) pn(T);
    }
    const q = (b) =>
        String(b || '')
          .trim()
          .toLowerCase(),
      y = (T) => 'br:' + T.browser + (T.profile ? ' · ' + T.profile : '');
    function H() {
      const T = [],
        O = (p2, p3, p4, p5, p6) =>
          T.push({
            id: p2,
            kind: p3,
            label: p4,
            sub: p5,
            set: new Set(l.services.filter(p6).map((p7) => p7.domain)),
          }),
        p0 = new Set(l.mailboxes.map((p2) => q(p2.email)));
      for (const p2 of l.mailboxes) {
        const p3 = q(p2.email);
        O(
          'mb:' + p3,
          'mail',
          p2.email,
          'почта',
          (p4) =>
            (p4.mail?.mailboxes || []).some((p5) => q(p5) === p3) ||
            (p4.mail?.to || []).some((p5) => q(p5) === p3) ||
            p4.logins.some((p5) => q(p5.user) === p3)
        );
      }
      for (const p4 of l.browsers) {
        O(
          y(p4),
          'browser',
          p4.browser + (p4.profile ? ' · ' + p4.profile : ''),
          'профиль браузера',
          (p5) =>
            p5.logins.some(
              (p6) => p6.browser === p4.browser && (p6.profile || '') === (p4.profile || '')
            )
        );
      }
      const p1 = new Map();
      for (const p5 of l.services)
        for (const p6 of new Set(p5.logins.map((p7) => q(p7.user)).filter(Boolean)))
          p1.set(p6, (p1.get(p6) || 0) + 1);
      [...p1]
        .filter(([p7, p8]) => p8 >= 2 && !p0.has(p7))
        .sort((p7, p8) => p8[1] - p7[1])
        .slice(0, 12)
        .forEach(([p7]) =>
          O('lg:' + p7, 'login', p7, 'логин', (p8) => p8.logins.some((p9) => q(p9.user) === p7))
        );
      P = T.filter((p7) => p7.set.size > 0 || p7.kind === 'mail');
      n = new Map(P.map((p7) => [p7.id, p7.set]));
      f.account !== 'all' && !n.has(f.account) && ((f.account = 'all'), persist());
    }
    const c = (b) => f.account === 'all' || !!n.get(f.account)?.has(b.domain);
    function Q(b) {
      f.account = b === 'all' || f.account === b ? 'all' : b;
      persist();
      D = 150;
      s();
      r();
      K();
      Y();
      V();
    }
    function r() {
      if (P.length < 2 && f.account === 'all') return clear(accSwitchElement);
      const b = {
          mail: 'mail',
          browser: 'app-window',
          login: 'key-round',
        },
        T = (p2) =>
          l.services.filter((p3) => p3.status !== 'ignored' && (!p2 || p2.has(p3.domain))).length,
        O = (p2, p3, p4, p5, p6) =>
          h(
            'button',
            {
              type: 'button',
              class: ['acc-sw', f.account === p2 && 'active'],
              title: p6,
              onClick: () => Q(p2),
            },
            icon(p3, 14),
            h(
              'span',
              {
                class: 'ellipsis',
              },
              p4
            ),
            h(
              'span',
              {
                class: 'acc-sw-n',
              },
              num(p5)
            )
          ),
        p0 = P.find((p2) => p2.id === f.account),
        p1 = p0?.kind === 'mail' ? l.mailboxes.find((p2) => 'mb:' + q(p2.email) === p0.id) : null;
      clear(
        accSwitchElement,
        h(
          'div',
          {
            class: 'row',
            style: {
              gap: '8px',
              marginBottom: '8px',
            },
          },
          icon('users', 15),
          h('b', 'Аккаунт'),
          h(
            'span',
            {
              class: 'small muted grow ellipsis',
            },
            p0
              ? 'показаны только сервисы, связанные с ' + p0.label
              : 'выберите ящик, профиль браузера или логин — останутся только его сервисы'
          ),
          p1
            ? btn('Сканировать этот ящик', {
                cls: 'sm',
                icon: 'refresh-cw',
                disabled: l.scan.running,
                onClick: () =>
                  U({
                    mailboxes: [p1.id],
                    browsers: false,
                  }),
              })
            : null,
          p0
            ? btn('Все аккаунты', {
                cls: 'sm ghost',
                icon: 'x',
                onClick: () => Q('all'),
              })
            : null
        ),
        h(
          'div',
          {
            class: 'acc-sw-row',
          },
          O('all', 'layers', 'Все аккаунты', T(null), 'Сервисы со всех ящиков и браузеров'),
          P.map((p2) => O(p2.id, b[p2.kind], p2.label, T(p2.set), p2.sub + ': ' + p2.label))
        )
      );
    }
    function K() {
      const b = l.services.filter(c),
        T = b.filter((p0) => p0.status !== 'ignored'),
        O = (p0, p1, p2, p3, p4) =>
          h(
            'div',
            {
              class: ['card stat', p4 && 'hover'],
              onClick: p4,
            },
            h(
              'div',
              {
                class: 'row',
              },
              h(
                'div',
                {
                  class: 'label grow',
                },
                p0
              ),
              icon(p2, 16)
            ),
            h(
              'div',
              {
                class: 'value',
              },
              num(p1),
              p3 ? h('small', p3) : null
            )
          );
      clear(
        j,
        O('Найдено сервисов', T.length, 'globe', null, () =>
          Z({
            status: 'active',
            conf: 'all',
          })
        ),
        O(
          'Точно есть аккаунт',
          T.filter((p0) => p0.confidence === 'sure').length,
          'user-check',
          null,
          () =>
            Z({
              status: 'active',
              conf: 'sure',
            })
        ),
        O('Не разобраны', T.filter((p0) => !p0.status).length, 'list-todo', null, () =>
          Z({
            status: 'todo',
          })
        ),
        O(
          'К удалению',
          b.filter((p0) => p0.status === 'delete').length,
          'trash-2',
          b.some((p0) => p0.status === 'deleted')
            ? 'удалено ' + b.filter((p0) => p0.status === 'deleted').length
            : null,
          () =>
            Z({
              status: 'delete',
              conf: 'all',
            })
        )
      );
    }
    function Z(b) {
      Object.assign(f, b);
      persist();
      D = 150;
      Y();
      V();
    }
    function Y() {
      clear(
        g,
        h(
          'div',
          {
            class: 'row wrap',
          },
          h(
            'div',
            {
              class: 'search-box',
              style: {
                width: '260px',
              },
            },
            icon('search'),
            input({
              value: f.q,
              placeholder: 'Поиск: сайт, логин, тема письма',
              onInput: (b) => {
                f.q = b;
                persist();
                D = 150;
                V();
              },
            })
          ),
          seg(
            [
              ['all', 'Все'],
              ['sure', 'Точно'],
              ['likely', 'Вероятно'],
              ['maybe', 'Только письма'],
            ],
            f.conf,
            (b) =>
              Z({
                conf: b,
              })
          ),
          select(
            [
              ['all', 'Любой источник'],
              ['mail', 'Есть письма'],
              ['logins', 'Сохранён вход'],
              ['oauth', 'Вход через соцсеть'],
            ],
            f.source,
            (b) =>
              Z({
                source: b,
              })
          ),
          select(
            [
              ['last', 'Сначала недавние'],
              ['old', 'Сначала давно забытые'],
              ['first', 'По дате регистрации'],
              ['mail', 'Больше писем'],
              ['name', 'По названию'],
            ],
            f.sort,
            (b) =>
              Z({
                sort: b,
              })
          )
        ),
        h(
          'div',
          {
            class: 'row wrap',
            style: {
              gap: '6px',
            },
          },
          [
            ['active', 'Все'],
            ['todo', 'Не разобраны'],
            ['keep', 'Оставляю'],
            ['delete', 'К удалению'],
            ['deleted', 'Удалённые'],
            ['ignored', 'Скрытые'],
          ].map(([b, T]) =>
            h(
              'span',
              {
                class: ['chip', f.status === b && 'active'],
                onClick: () =>
                  Z({
                    status: b,
                  }),
              },
              T,
              h(
                'span',
                {
                  class: 'tiny muted',
                },
                t(b)
              )
            )
          )
        )
      );
    }
    const G = (b, T) =>
        T === 'active' ? b.status !== 'ignored' : T === 'todo' ? !b.status : b.status === T,
      t = (b) => l.services.filter((T) => c(T) && G(T, b)).length,
      A = (b) =>
        [
          b.name,
          b.domain,
          b.note,
          ...(b.logins || []).map((T) => T.user),
          ...(b.mail?.senders || []),
          ...(b.mail?.recent || []).map((T) => T.s),
          ...(b.mail?.key || []).map((T) => T.s),
        ]
          .join(' ')
          .toLowerCase();
    function v() {
      const b = f.q.trim().toLowerCase(),
        T = l.services.filter(
          (p1) =>
            c(p1) &&
            G(p1, f.status) &&
            (f.conf === 'all' || p1.confidence === f.conf) &&
            (f.source === 'all' ||
              (f.source === 'mail' && p1.mail) ||
              (f.source === 'logins' && p1.logins.length) ||
              (f.source === 'oauth' && p1.visits?.oauth?.length)) &&
            (!b || A(p1).includes(b))
        ),
        O =
          {
            last: (p1, p2) => (p2.last || 0) - (p1.last || 0),
            old: (p1, p2) => (p1.last || 0) - (p2.last || 0),
            first: (p1, p2) => (p1.first || Infinity) - (p2.first || Infinity),
            mail: (p1, p2) => (p2.mail?.total || 0) - (p1.mail?.total || 0),
            name: (p1, p2) => p1.name.localeCompare(p2.name, 'ru'),
          }[f.sort] || (() => 0),
        p0 = {
          sure: 0,
          likely: 1,
          maybe: 2,
        };
      return T.sort((p1, p2) => O(p1, p2) || p0[p1.confidence] - p0[p2.confidence]);
    }
    function V() {
      const b = v();
      if (!l.services.length)
        return clear(
          accListElement,
          empty(
            'user-search',
            'Пока ничего не найдено',
            'Подключите почту или просканируйте браузеры — здесь появятся сервисы, где у вас есть аккаунты.',
            h(
              'div',
              {
                class: 'row',
              },
              btn('Добавить почту', {
                cls: 'primary',
                icon: 'mail-plus',
                onClick: () => u(),
              }),
              btn('Сканировать браузеры', {
                icon: 'globe',
                onClick: () =>
                  U({
                    mailboxes: [],
                    browsers: true,
                  }),
              })
            )
          )
        );
      if (!b.length)
        return clear(
          accListElement,
          empty(
            'filter',
            'Ничего не подходит',
            f.account !== 'all'
              ? 'У выбранного аккаунта нет сервисов с такими фильтрами.'
              : 'Измените фильтры или поиск.',
            f.account !== 'all'
              ? btn('Показать все аккаунты', {
                  onClick: () => Q('all'),
                })
              : null
          )
        );
      clear(
        accListElement,
        h(
          'div',
          {
            class: 'tiny muted',
            style: {
              margin: '4px 2px',
            },
          },
          'Показано ' + num(Math.min(D, b.length)) + ' из ' + num(b.length)
        ),
        b.slice(0, D).map(C),
        b.length > D
          ? h(
              'div',
              {
                class: 'row',
                style: {
                  justifyContent: 'center',
                  padding: '10px',
                },
              },
              btn('Показать ещё ' + Math.min(150, b.length - D), {
                onClick: () => {
                  D += 150;
                  V();
                },
              })
            )
          : null
      );
    }
    function a(b) {
      let T = 0;
      for (const p0 of b.domain) T = (T * 31 + p0.charCodeAt(0)) | 0;
      const O = (b.name || b.domain).trim()[0]?.toUpperCase() || '?';
      return h(
        'div',
        {
          class: 'acc-ava',
          style: {
            background: 'hsl(' + (Math.abs(T) % 360) + ' 55% 42%)',
          },
        },
        O
      );
    }
    function d(b) {
      const T = [],
        [O, p0] = CONF[b.confidence] || CONF.maybe;
      T.push(
        h(
          'span',
          {
            class: 'badge ' + p0,
          },
          O
        )
      );
      if (b.status && STATUS[b.status])
        T.push(
          h(
            'span',
            {
              class: 'badge ' + STATUS[b.status][1],
            },
            icon(STATUS[b.status][2], 11),
            STATUS[b.status][0]
          )
        );
      if (b.mail) {
        if (b.mail.firstReg)
          T.push(
            h(
              'span',
              {
                class: 'badge accent',
                title: 'Первое письмо о регистрации',
              },
              icon('user-plus', 11),
              'регистрация ' + date(b.mail.firstReg)
            )
          );
        T.push(
          h(
            'span',
            {
              class: 'badge',
              title:
                'Регистрация: ' +
                b.mail.reg +
                ', безопасность: ' +
                b.mail.security +
                ', покупки: ' +
                b.mail.orders +
                ', рассылки: ' +
                b.mail.news,
            },
            icon('mail', 11),
            num(b.mail.total) + ' писем'
          )
        );
      }
      const p1 = b.logins.filter((p2) => !p2.never);
      if (p1.length) {
        const p2 = [...new Set(p1.map((p4) => p4.user).filter(Boolean))],
          p3 = [...new Set(p1.map((p4) => p4.browser))];
        T.push(
          h(
            'span',
            {
              class: 'badge ok',
              title: p1
                .map(
                  (p4) =>
                    '' +
                    p4.browser +
                    (p4.profile ? ' · ' + p4.profile : '') +
                    ': ' +
                    (p4.user || '(логин скрыт)')
                )
                .join('\n'),
            },
            icon('key-round', 11),
            p2.length ? (p2.length > 1 ? p2[0] + ' +' + (p2.length - 1) : p2[0]) : 'пароль в ' + p3[0]
          )
        );
      } else {
        if (b.logins.length)
          T.push(
            h(
              'span',
              {
                class: 'badge',
                title:
                  'Браузеру сказали «никогда не сохранять» пароль для этого сайта — значит, вы там входили',
              },
              icon('key-round', 11),
              'вход без сохранения'
            )
          );
      }
      for (const p4 of b.visits?.oauth || [])
        T.push(
          h(
            'span',
            {
              class: 'badge accent',
            },
            icon('log-in', 11),
            'через ' + p4
          )
        );
      if (!b.mail && !b.logins.length && !b.visits?.oauth?.length && b.visits?.loginPages)
        T.push(
          h(
            'span',
            {
              class: 'badge',
            },
            icon('log-in', 11),
            'открывали вход/регистрацию'
          )
        );
      if (b.deletion?.difficulty && DIFF[b.deletion.difficulty])
        T.push(
          h(
            'span',
            {
              class: 'badge ' + DIFF[b.deletion.difficulty][1],
              title: 'Сложность удаления аккаунта (JustDeleteMe)',
            },
            icon('user-x', 11),
            'удалить: ' + DIFF[b.deletion.difficulty][0]
          )
        );
      return T;
    }
    function C(b) {
      const T = W.has(b.domain),
        O = h('div', {
          class: [
            'acc-row',
            T && 'open',
            b.status === 'deleted' && 'done',
            b.status === 'ignored' && 'dim',
          ],
        }),
        p0 = h(
          'div',
          {
            class: 'acc-head',
            onClick: () => {
              T ? W.delete(b.domain) : W.add(b.domain);
              O.replaceWith(C(b));
            },
            onContextMenu: (p1) => L(p1, b),
          },
          a(b),
          h(
            'div',
            {
              class: 'col grow',
              style: {
                gap: '4px',
                minWidth: 0,
              },
            },
            h(
              'div',
              {
                class: 'row',
                style: {
                  gap: '8px',
                  minWidth: 0,
                },
              },
              h(
                'b',
                {
                  class: 'ellipsis',
                },
                b.name
              ),
              h(
                'span',
                {
                  class: 'small muted ellipsis',
                },
                b.domain
              )
            ),
            h(
              'div',
              {
                class: 'row wrap',
                style: {
                  gap: '5px',
                },
              },
              d(b)
            )
          ),
          h(
            'div',
            {
              class: 'acc-when tiny muted',
            },
            b.first ? h('div', 'с ' + year(b.first)) : null,
            b.last
              ? h(
                  'div',
                  {
                    title: new Date(b.last).toLocaleString('ru-RU'),
                  },
                  relTime(b.last)
                )
              : null
          ),
          h(
            'div',
            {
              class: 'row acc-acts',
              style: {
                gap: '2px',
              },
              onClick: (p1) => p1.stopPropagation(),
            },
            iconBtn(
              'check',
              'Оставляю',
              () => R(b, b.status === 'keep' ? '' : 'keep'),
              b.status === 'keep' ? 'ghost on-ok' : 'ghost'
            ),
            iconBtn(
              'trash-2',
              'Отметить к удалению',
              () => R(b, b.status === 'delete' ? '' : 'delete'),
              b.status === 'delete' ? 'ghost on-danger' : 'ghost'
            ),
            iconBtn('ellipsis-vertical', 'Ещё', (p1) => L(p1, b))
          )
        );
      O.append(p0);
      if (T) O.append(N(b));
      return O;
    }
    function L(b, T) {
      ctxMenu(b, [
        {
          icon: 'external-link',
          label: 'Открыть ' + T.domain,
          onClick: () => open('https://' + T.domain),
        },
        {
          icon: 'user-x',
          label: 'Как удалить аккаунт',
          onClick: () => w(T),
        },
        '-',
        {
          icon: 'check',
          label: 'Оставляю',
          onClick: () => R(T, 'keep'),
        },
        {
          icon: 'trash-2',
          label: 'К удалению',
          onClick: () => R(T, 'delete'),
        },
        {
          icon: 'circle-check-big',
          label: 'Уже удалил',
          onClick: () => R(T, 'deleted'),
        },
        {
          icon: 'eye-off',
          label: 'Скрыть (не аккаунт)',
          onClick: () => R(T, 'ignored'),
        },
        T.status
          ? {
              icon: 'rotate-ccw',
              label: 'Сбросить отметку',
              onClick: () => R(T, ''),
            }
          : null,
        '-',
        {
          icon: 'copy',
          label: 'Копировать домен',
          onClick: () => copy(T.domain),
        },
      ]);
    }
    function w(b) {
      const T = b.deletion || {},
        O = T.difficulty && DIFF[T.difficulty],
        p0 = b.logins?.find((p8) => p8.user)?.user,
        p1 =
          'https://www.google.com/search?q=' +
          encodeURIComponent(
            'как удалить аккаунт ' + (b.name !== b.domain ? b.name + ' ' : '') + b.domain
          ),
        p2 = T.emailSubject || 'Удаление аккаунта и персональных данных',
        p3 =
          T.emailBody ||
          'Здравствуйте!\n\nПрошу удалить мой аккаунт' +
            (p0 ? ' (' + p0 + ')' : '') +
            ' и все связанные с ним персональные данные.\n\nСпасибо.',
        p4 = T.email
          ? 'mailto:' +
            T.email +
            '?subject=' +
            encodeURIComponent(p2) +
            '&body=' +
            encodeURIComponent(p3)
          : null,
        p5 = (p8, p9, pp) =>
          h(
            'div',
            {
              class: 'acc-step',
            },
            h(
              'div',
              {
                class: 'acc-step-n',
              },
              String(p8)
            ),
            h(
              'div',
              {
                class: 'grow',
                style: {
                  minWidth: 0,
                },
              },
              h('b', p9),
              pp
            )
          );
      let p6 = 0;
      const p7 = [
        p5(
          ++p6,
          T.url ? 'Откройте страницу удаления' : 'Найдите, как удалить',
          h(
            'div',
            {
              class: 'mt-s',
            },
            T.url
              ? btn('Открыть страницу удаления', {
                  cls: 'sm primary',
                  icon: 'external-link',
                  onClick: () => open(T.url),
                })
              : btn('Искать в Google', {
                  cls: 'sm primary',
                  icon: 'search',
                  onClick: () => open(p1),
                }),
            T.notes
              ? h(
                  'div',
                  {
                    class: 'tiny muted mt-s',
                  },
                  T.notes
                )
              : null
          )
        ),
      ];
      if (p0)
        p7.push(
          p5(
            ++p6,
            'Войдите в аккаунт',
            h(
              'div',
              {
                class: 'tiny muted mt-s row',
                style: {
                  gap: '6px',
                  alignItems: 'center',
                },
              },
              'Сохранённый логин: ',
              h('b', p0),
              btn('Скопировать', {
                cls: 'sm ghost',
                icon: 'copy',
                onClick: () => {
                  copy(p0);
                  toast('Скопировано', p0);
                },
              })
            )
          )
        );
      if (p4)
        p7.push(
          p5(
            ++p6,
            'Отправьте запрос в поддержку',
            h(
              'div',
              {
                class: 'mt-s',
              },
              h(
                'div',
                {
                  class: 'tiny muted',
                },
                'Здесь удаляют по письму на ' + T.email + '. Готовый текст:'
              ),
              h(
                'textarea',
                {
                  class: 'input mt-s',
                  rows: 4,
                  readonly: true,
                  onClick: (p8) => p8.target.select(),
                },
                p3
              ),
              h(
                'div',
                {
                  class: 'row wrap mt-s',
                  style: {
                    gap: '6px',
                  },
                },
                btn('Написать письмо', {
                  cls: 'sm primary',
                  icon: 'send',
                  onClick: () => open(p4),
                }),
                btn('Скопировать текст', {
                  cls: 'sm ghost',
                  icon: 'copy',
                  onClick: () => {
                    copy(p3);
                    toast('Текст письма скопирован');
                  },
                })
              )
            )
          )
        );
      p7.push(
        p5(
          ++p6,
          'Перед удалением',
          h(
            'ul',
            {
              class: 'acc-tips tiny muted mt-s',
            },
            h('li', 'Скачайте нужные данные и файлы — после удаления их не вернуть.'),
            h('li', 'Отмените платные подписки, чтобы не списывали деньги.'),
            h('li', 'Проверьте, не входите ли через этот сервис на другие сайты.')
          )
        )
      );
      modal({
        title: 'Удаление аккаунта — ' + b.name,
        icon: 'user-x',
        wide: true,
        body: h(
          'div',
          {
            class: 'acc-assistant',
          },
          h(
            'div',
            {
              class: 'row',
              style: {
                gap: '8px',
                alignItems: 'center',
              },
            },
            h('b', b.domain),
            O
              ? h(
                  'span',
                  {
                    class: 'badge ' + O[1],
                  },
                  'сложность: ' + O[0]
                )
              : null,
            b.deletion
              ? null
              : h(
                  'span',
                  {
                    class: 'tiny muted',
                  },
                  'В справочнике нет — помогаю поиском'
                )
          ),
          h(
            'div',
            {
              class: 'acc-steps mt-s',
            },
            p7
          )
        ),
        actions: [
          {
            label: 'Закрыть',
          },
          {
            label: 'Я удалил аккаунт',
            primary: true,
            icon: 'circle-check-big',
            onClick: () => R(b, 'deleted'),
          },
        ],
      });
    }
    async function R(b, T) {
      const O = await guard(() =>
        api.patch('/accounts/services/' + encodeURIComponent(b.domain), {
          status: T,
        })
      );
      if (!O) return;
      b.status = T;
      b.markedAt = T ? Date.now() : null;
      if (T === 'deleted' || T === 'ignored') W.delete(b.domain);
      K();
      Y();
      V();
    }
    function N(b) {
      const mail = b.mail,
        O = (p2) =>
          h(
            'div',
            {
              class: 'acc-hit',
            },
            h(
              'span',
              {
                class: 'acc-cat c-' + p2.c,
              },
              CAT[p2.c] || p2.c
            ),
            h(
              'span',
              {
                class: 'grow ellipsis',
                title: p2.s,
              },
              p2.s || '(без темы)'
            ),
            h(
              'span',
              {
                class: 'tiny muted nowrap',
              },
              date(p2.at)
            )
          ),
        p0 = (mail?.mailboxes || [])
          .map((p2) => ({
            addr: p2,
            p: providerOf(p2),
          }))
          .filter((p2) => p2.p?.search),
        p1 = h('textarea', {
          class: 'input',
          rows: 2,
          placeholder: 'Заметка: какой логин, что там было, зачем оставить…',
          value: b.note || '',
        });
      p1.addEventListener('change', () =>
        guard(() =>
          api.patch('/accounts/services/' + encodeURIComponent(b.domain), {
            note: p1.value,
          })
        ).then((p2) => {
          if (p2) b.note = p1.value;
        })
      );
      return h(
        'div',
        {
          class: 'acc-details',
        },
        h(
          'div',
          {
            class: 'row wrap',
            style: {
              gap: '6px',
            },
          },
          btn('Открыть сайт', {
            cls: 'sm',
            icon: 'external-link',
            onClick: () => open('https://' + b.domain),
          }),
          btn(b.deletion?.url ? 'Страница удаления аккаунта' : 'Найти, как удалить', {
            cls: 'sm',
            icon: 'user-x',
            onClick: () => w(b),
          }),
          b.deletion?.email
            ? btn('Написать в поддержку', {
                cls: 'sm',
                icon: 'send',
                onClick: () =>
                  open(
                    'mailto:' + b.deletion.email + '?subject=' + encodeURIComponent('Удаление аккаунта')
                  ),
              })
            : null,
          p0.map((p2) =>
            btn(p0.length > 1 ? 'Письма в ' + p2.addr : 'Найти письма', {
              cls: 'sm',
              icon: 'mail-search',
              onClick: () => open(p2.p.search(b.domain)),
            })
          ),
          mail?.unsubscribe
            ? btn('Отписаться от рассылки', {
                cls: 'sm',
                icon: 'mail-x',
                onClick: () => open(mail.unsubscribe),
              })
            : null
        ),
        b.deletion?.notes
          ? h(
              'div',
              {
                class: 'banner mt-s',
              },
              icon('info'),
              h('div', h('b', 'Как удалить: '), b.deletion.notes)
            )
          : null,
        h(
          'div',
          {
            class: 'acc-grid mt-s',
          },
          b.logins.length
            ? h(
                'div',
                h(
                  'div',
                  {
                    class: 'acc-sub',
                  },
                  'Сохранённые входы'
                ),
                b.logins.map((p2) =>
                  h(
                    'div',
                    {
                      class: 'small acc-login',
                    },
                    icon('key-round', 13),
                    h('b', p2.user || (p2.never ? 'пароль не сохраняли' : 'логин зашифрован')),
                    h(
                      'span',
                      {
                        class: 'muted ellipsis',
                      },
                      ' · ' +
                        p2.browser +
                        (p2.profile ? ' · ' + p2.profile : '') +
                        ' · ' +
                        p2.origin.replace(/^https?:\/\//, '').replace(/\/$/, '')
                    ),
                    p2.created
                      ? h(
                          'span',
                          {
                            class: 'tiny muted nowrap',
                          },
                          ' · сохранён ' + date(p2.created)
                        )
                      : null
                  )
                )
              )
            : null,
          mail
            ? h(
                'div',
                h(
                  'div',
                  {
                    class: 'acc-sub',
                  },
                  'Почта'
                ),
                h(
                  'div',
                  {
                    class: 'kv small',
                  },
                  h('div', 'Писем'),
                  h(
                    'div',
                    num(mail.total) +
                      ' (регистрация ' +
                      mail.reg +
                      ', безопасность ' +
                      mail.security +
                      ', покупки ' +
                      mail.orders +
                      ', рассылки ' +
                      mail.news +
                      ')'
                  ),
                  h('div', 'Период'),
                  h('div', date(mail.first) + ' — ' + date(mail.last)),
                  h('div', 'Ящики'),
                  h('div', mail.mailboxes.join(', ')),
                  h('div', 'Отправители'),
                  h(
                    'div',
                    {
                      class: 'mono tiny',
                    },
                    mail.senders.join(', ')
                  ),
                  ...(mail.to.length
                    ? [
                        h('div', 'Другие адреса'),
                        h(
                          'div',
                          {
                            class: 'mono tiny',
                            title:
                              'Адреса получателя, отличные от ящика: алиасы, user+site@…, старые адреса',
                          },
                          mail.to.join(', ')
                        ),
                      ]
                    : [])
                )
              )
            : null,
          b.visits
            ? h(
                'div',
                h(
                  'div',
                  {
                    class: 'acc-sub',
                  },
                  'История браузера'
                ),
                h(
                  'div',
                  {
                    class: 'kv small',
                  },
                  h('div', 'Посещений'),
                  h('div', num(b.visits.count)),
                  h('div', 'Последнее'),
                  h('div', b.visits.last ? date(b.visits.last) : '—'),
                  ...(b.visits.oauth.length
                    ? [h('div', 'Вход через'), h('div', b.visits.oauth.join(', '))]
                    : []),
                  ...(b.visits.loginPages
                    ? [
                        h('div', 'Страницы входа'),
                        h('div', 'открывали ' + num(b.visits.loginPages) + ' раз'),
                      ]
                    : []),
                  h('div', 'Браузеры'),
                  h('div', b.visits.browsers.join(', '))
                )
              )
            : null
        ),
        mail?.key?.length
          ? h(
              'div',
              {
                class: 'mt-s',
              },
              h(
                'div',
                {
                  class: 'acc-sub',
                },
                'Регистрация и безопасность'
              ),
              mail.key.map(O)
            )
          : null,
        mail?.recent?.length
          ? h(
              'div',
              {
                class: 'mt-s',
              },
              h(
                'div',
                {
                  class: 'acc-sub',
                },
                'Последние письма'
              ),
              mail.recent.map(O)
            )
          : null,
        h(
          'div',
          {
            class: 'mt-s',
          },
          p1
        )
      );
    }
    async function k() {
      const b = await window.omni.invoke('dialog:save', {
        title: 'Экспорт аккаунтов',
        defaultPath: 'аккаунты.csv',
        filters: [
          {
            name: 'CSV',
            extensions: ['csv'],
          },
        ],
      });
      if (!b) return;
      const T = (p1) => '"' + String(p1 ?? '').replace(/"/g, '""') + '"',
        O = (p1) => (STATUS[p1] ? STATUS[p1][0] : 'не разобран'),
        p0 = [
          [
            'Сервис',
            'Домен',
            'Уверенность',
            'Статус',
            'Логины',
            'Вход через',
            'Писем',
            'Регистрация',
            'Первое появление',
            'Последняя активность',
            'Удаление',
            'Заметка',
          ]
            .map(T)
            .join(';'),
        ];
      for (const p1 of v()) {
        p0.push(
          [
            p1.name,
            p1.domain,
            CONF[p1.confidence]?.[0],
            O(p1.status),
            [...new Set(p1.logins.map((p2) => p2.user).filter(Boolean))].join(', '),
            (p1.visits?.oauth || []).join(', '),
            p1.mail?.total || 0,
            p1.mail?.firstReg ? date(p1.mail.firstReg) : '',
            p1.first ? date(p1.first) : '',
            p1.last ? date(p1.last) : '',
            p1.deletion?.url || '',
            p1.note,
          ]
            .map(T)
            .join(';')
        );
      }
      await guard(
        () =>
          api.post('/fs/write', {
            path: b,
            text: p0.join('\r\n'),
            encoding: 'utf-8-bom',
          }),
        'Экспортировано'
      );
    }
    async function B() {
      if (
        !(await confirmDialog(
          'Стереть все найденные аккаунты, отметки, заметки, подключённые ящики и их сохранённые пароли? Почта и браузеры не затрагиваются.',
          {
            danger: true,
            ok: 'Стереть',
          }
        ))
      )
        return;
      await guard(() => api.del('/accounts'), 'Данные стёрты');
      W.clear();
      X();
    }
    let e = null;
    api.on('accounts.progress', (b) => {
      const running = l.scan?.running;
      l.scan = b;
      i(b);
      if (running && !b.running) X();
    });
    api.on('accounts.changed', () => {
      clearTimeout(e);
      e = setTimeout(X, 400);
    });
    await X();
  },
};
