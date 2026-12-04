import { api, settings } from './api.js';
import { MODULES, SHORTCUTS } from './registry.js';
import { weatherItems } from './weather-core.js';
const MATH_RX = /^[\s\d.,+\-*/^()%!πa-zа-я√]+$/i,
  looksLikeMath = (o) =>
    MATH_RX.test(o) &&
    /\d/.test(o) &&
    (/[+\-*/^%!√]/.test(o) || /\s(in|to|в)\s/i.test(o) || /^[a-z]+\(/i.test(o)),
  ALIASES = {
    calc: ['calc', '=', 'calculate', 'калк', 'посчитай'],
    timer: ['timer', 't', 'таймер'],
    ai: ['ai', 'ask', 'ии', 'gpt', '?'],
    tr: ['tr', 'translate', 'перевод', 'переведи'],
    pass: ['pass', 'password', 'пароль'],
    mail: ['mail', 'email', 'почта'],
    awake: ['awake', 'caffeine', 'неспать', 'кофе'],
    pick: ['pick', 'color', 'пипетка', 'цвет'],
    ruler: ['ruler', 'линейка'],
    marker: ['marker', 'draw', 'маркер'],
    ws: ['ws', 'workspace', 'пространство', 'пространства'],
    stream: ['стрим', 'стример', 'стримера', 'стримерский', 'streamer', 'stream', 'трансляция'],
    note: ['note', 'заметка'],
    run: ['run', 'start', 'запуск'],
    find: ['find', 'search', 'поиск', 'найти'],
    widget: ['widget', 'виджет'],
    gb: ['gb', 'booster', 'бустер', 'ускорить', 'play', 'играть'],
    click: ['click', 'clicker', 'autoclick', 'кликер', 'автокликер'],
    macro: ['macro', 'макрос'],
    np: ['np', 'now', 'music', 'музыка', 'трек', 'песня', 'song', 'media', 'медиа'],
    speed: ['speed', 'speedtest', 'скорость', 'спидтест'],
    dns: ['dns', 'днс'],
    wifi: ['wifi', 'wi-fi', 'вайфай', 'вифи'],
    qr: ['qr', 'share', 'телефон', 'передать', 'куар'],
    bg: ['bg', 'фон', 'rembg', 'removebg'],
    net: ['ping', 'пинг', 'trace', 'tracert', 'трассировка', 'net', 'сеть'],
    free: ['free', 'giveaway', 'халява', 'раздачи', 'бесплатно', 'epic'],
    usb: ['usb', 'юсб', 'флешка', 'mtp', 'android'],
    weather: ['weather', 'погода', 'pogoda', 'прогноз', 'wx'],
    voice: ['voice', 'голос', 'войс', 'войсченджер', 'vc'],
    pad: ['pad', 'soundpad', 'саундпад', 'звук', 'sound'],
    mixer: ['mixer', 'микшер', 'громкость', 'vol'],
    mouse: ['mouse', 'sens', 'сенса', 'мышь', 'мышка', 'чувствительность', 'dpi'],
  },
  mediaCmd = (o, l) =>
    api.post('/media/cmd', {
      cmd: o,
      id: l || null,
    }),
  trackName = (o) => [o.title, o.artist].filter(Boolean).join(' — ') || o.name;
async function nowPlayingItems(o, l) {
  const D = [],
    W = await api.get('/media/state').catch(() => null);
  if (!W) return D;
  const J = W.sources.find((z) => z.id === W.target);
  if (J) {
    D.push({
      icon: J.playing ? 'pause' : 'play',
      title: (J.playing ? 'Пауза' : 'Играть') + ': ' + trackName(J),
      sub: J.name + ' · Enter — ' + (J.playing ? 'пауза' : 'воспроизвести'),
      run: () => mediaCmd('toggle').then(() => (J.playing ? 'На паузе' : 'Играет')),
    });
    if (J.canNext)
      D.push({
        icon: 'skip-forward',
        title: 'Следующий трек',
        sub: J.name,
        run: () => mediaCmd('next').then(() => 'Следующий трек'),
      });
    if (J.canPrev)
      D.push({
        icon: 'skip-back',
        title: 'Предыдущий трек',
        sub: J.name,
        run: () => mediaCmd('prev').then(() => 'Предыдущий трек'),
      });
  } else
    D.push({
      icon: 'music',
      title: 'Ничего не играет',
      sub: 'Включите музыку в Spotify, Яндекс Музыке или браузере',
    });
  for (const z of W.sources.filter(
    (P) => P.id !== W.target && (!o || fuzzy(P.name + ' ' + P.title + ' ' + P.artist, o))
  ))
    D.push({
      icon: 'mouse-pointer-2',
      title: 'Управлять: ' + z.name,
      sub: trackName(z),
      run: () =>
        api
          .post('/media/select', {
            id: z.id,
          })
          .then(() => 'Теперь клавиши управляют: ' + z.name),
    });
  D.push({
    icon: 'radio',
    title: 'Открыть «Сейчас играет»',
    sub: 'Привязка приложения, горячие клавиши, виджет',
    run: () =>
      l.nav('player', {
        tab: 'now',
      }),
  });
  return D;
}
const CMD = Object.fromEntries(Object.entries(ALIASES).flatMap(([o, l]) => l.map((D) => [D, o]))),
  norm = (o) =>
    String(o || '')
      .toLowerCase()
      .replace(/[ёэ]/g, 'е');
function compact(o, l) {
  if (l.length < 3) return false;
  for (let D = o.indexOf(l[0]); D !== -1; D = o.indexOf(l[0], D + 1)) {
    let W = 1,
      J = D + 1;
    for (; J < o.length && W < l.length && J - D <= l.length + 2; J++) if (o[J] === l[W]) W++;
    if (W === l.length) return true;
  }
  return false;
}
function fuzzy(o, l) {
  o = norm(o);
  l = norm(l);
  if (o.includes(l)) return 100 - o.indexOf(l);
  return compact(o, l) ? 10 : 0;
}
function wordScore(o, l) {
  const D = norm(o.title),
    W = D.split(/[\s\-«»]+/),
    J = norm(o.keywords).split(/\s+/);
  if (D.startsWith(l)) return 300;
  if (W.some((z) => z.startsWith(l))) return 250;
  if (D.includes(l)) return 200;
  if (norm(o.id).startsWith(l)) return 160;
  if (J.some((z) => z.startsWith(l))) return 150;
  if (l.length >= 5 && J.some((z) => z.length >= 4 && l.startsWith(z))) return 140;
  if (W.some((z) => z.length >= 4 && l.startsWith(z))) return 140;
  if (l.length >= 4 && J.some((z) => z.includes(l))) return 90;
  if (compact(D, l)) return 20;
  return 0;
}
function moduleScore(o, l) {
  const D = norm(l).split(/\s+/).filter(Boolean);
  let W = 0;
  for (const J of D) {
    const z = wordScore(o, J);
    if (!z) return 0;
    W += z;
  }
  return W / D.length;
}
async function calc(o) {
  const l = await api.post('/calc', {
    expr: o,
  });
  if (!l.ok) return null;
  return {
    icon: 'calculator',
    title: '= ' + l.display,
    sub: [o, l.hex && l.hex + ' · ' + (l.bin?.length <= 40 ? l.bin : '')].filter(Boolean).join('  ·  '),
    hint: 'Enter — копировать',
    copy: l.unit ? l.display : String(l.value),
  };
}
const WIDGET_TYPES = [
  ['clock', 'Часы'],
  ['timers', 'Таймеры'],
  ['stopwatch', 'Секундомер'],
  ['player', 'Сейчас играет'],
  ['stats', 'Монитор ПК'],
  ['awake', 'Не спать'],
  ['calendar', 'События'],
  ['note', 'Стикер'],
  ['weather', 'Погода'],
];
export async function suggest(o, l) {
  const D = o.trim(),
    W = [];
  if (!D) {
    const F = await nowPlayingItems('', l).catch(() => []);
    return [...(F[0]?.run ? [F[0]] : []), ...defaults(l)];
  }
  const J = D.split(/\s+/)[0],
    z = D.slice(J.length).trim(),
    P = CMD[J.toLowerCase()];
  switch (P) {
    case 'calc':
      if (z) {
        const U = await calc(z).catch(() => null);
        if (U) W.push(U);
      }
      break;
    case 'timer': {
      const [f, ...i] = z.split(/\s+/);
      if (f)
        W.push({
          icon: 'timer',
          title: 'Запустить таймер на ' + f,
          sub: i.join(' ') || 'Без названия',
          run: () =>
            api
              .post('/timers/quick', {
                spec: f,
                label: i.join(' ') || null,
              })
              .then(() => 'Таймер запущен'),
        });
      else
        W.push({
          icon: 'timer',
          title: 'timer 10m [название]',
          sub: 'Например: timer 25m Помодоро, timer 1h30m, timer 5:00',
        });
      break;
    }
    case 'ai':
      if (z)
        W.push({
          icon: 'bot',
          title: 'Спросить ИИ: ' + z,
          sub: 'Ответ появится прямо здесь',
          run: () => l.ai(z),
          keep: true,
        });
      else
        W.push({
          icon: 'bot',
          title: 'ai <вопрос>',
          sub: 'Например: ai как отцентрировать div',
        });
      break;
    case 'tr':
      if (z) {
        const M = settings.get().translator?.to || 'ru';
        try {
          let I = await api.post('/translate', {
            text: z,
            from: 'auto',
            to: M,
          });
          if (I.src === M)
            I = await api.post('/translate', {
              text: z,
              from: M,
              to: M === 'en' ? 'ru' : 'en',
            });
          W.push({
            icon: 'languages',
            title: I.text,
            sub: I.src + ' → перевод · Enter — копировать',
            copy: I.text,
          });
        } catch (error) {
          W.push({
            icon: 'alert-triangle',
            title: 'Перевод недоступен',
            sub: error.message,
          });
        }
      }
      break;
    case 'pass': {
      const q = await api.post('/passwords', {
        count: 1,
        mode: z.includes('random') ? 'random' : 'memorable',
      });
      W.push({
        icon: 'key-round',
        title: q.passwords[0],
        sub: q.strength + ' · ' + q.entropy + ' бит · Enter — копировать',
        copy: q.passwords[0],
      });
      break;
    }
    case 'mail':
      W.push({
        icon: 'mail',
        title: 'Создать временный email',
        sub: 'Адрес будет скопирован, письма придут в уведомления',
        run: async () => {
          const y = await api.post('/mail');
          await window.omni.invoke('clipboard:write', y.address);
          return 'Скопировано: ' + y.address;
        },
      });
      break;
    case 'awake':
      W.push({
        icon: 'coffee',
        title: 'Переключить «Не спать»',
        run: async () =>
          (await api.post('/awake/toggle')).enabled
            ? 'Компьютер не будет засыпать'
            : 'Режим «Не спать» выключен',
      });
      break;
    case 'pick':
      W.push({
        icon: 'pipette',
        title: 'Пипетка — взять цвет с экрана',
        run: () => overlay('picker', l),
      });
      break;
    case 'ruler':
      W.push({
        icon: 'ruler',
        title: 'Экранная линейка',
        run: () => overlay('ruler', l),
      });
      break;
    case 'marker':
      W.push({
        icon: 'highlighter',
        title: 'Маркер поверх экрана',
        run: () => overlay('marker', l),
      });
      break;
    case 'note':
      if (z)
        W.push({
          icon: 'notebook-pen',
          title: 'Создать заметку: ' + z,
          run: () =>
            api.store
              .put('notes', {
                title: z.slice(0, 60),
                body: z,
                tags: [],
                pinned: false,
              })
              .then(() => 'Заметка сохранена'),
        });
      break;
    case 'find':
      if (z)
        W.push({
          icon: 'search',
          title: 'Искать файлы: ' + z,
          sub: 'В домашней папке',
          run: () =>
            l.nav('explorer', {
              search: z,
            }),
        });
      break;
    case 'ws': {
      const { items: items } = await api.get('/workspaces');
      for (const H of items.filter((Q) => !z || fuzzy(Q.name, z)))
        W.push({
          icon: H.icon || 'layout-grid',
          title: 'Включить «' + H.name + '»',
          sub: H.description,
          run: () =>
            api.post('/workspaces/' + H.id + '/activate').then(() => '«' + H.name + '» включено'),
        });
      W.push({
        icon: 'power-off',
        title: 'Выключить текущее пространство',
        run: () => api.post('/workspaces/deactivate').then(() => 'Выключено'),
      });
      break;
    }
    case 'run': {
      const Q = await api.store.list('projects');
      for (const K of Q.filter((Z) => !z || fuzzy(Z.name, z)).slice(0, 8))
        W.push({
          icon: 'play',
          title: 'Запустить ' + K.name,
          sub: K.path,
          run: () => api.post('/projects/' + K.id + '/start', {}).then(() => K.name + ' запущен'),
        });
      break;
    }
    case 'gb': {
      const Z = await window.omni.invoke('gb:state'),
        Y = Z.status.state === 'connected' || Z.status.state === 'connecting';
      if (!z)
        W.push({
          icon: Y ? 'zap-off' : 'zap',
          title: Y ? 'Game Booster: отключить' : 'Game Booster: подключить',
          sub: Z.profile ? 'Сервер: ' + Z.profile.name : 'Сначала добавьте ключ сервера',
          run: () =>
            window.omni
              .invoke(Y ? 'gb:disconnect' : 'gb:connect')
              .then(() => (Y ? 'Отключено' : 'Подключаюсь…')),
        });
      const G = new Set(Z.pinned),
        t = Z.games
          .filter(
            (A) =>
              !Z.hidden.includes(A.id) && (z ? fuzzy(A.name, z) : G.has(A.id) || Z.boost.includes(A.id))
          )
          .sort(
            (left, right) => G.has(right.id) - G.has(left.id) || (right.last || 0) - (left.last || 0)
          )
          .slice(0, 8);
      for (const A of t)
        W.push({
          icon: 'gamepad-2',
          title: 'Ускорить и запустить ' + A.name,
          sub: 'Game Booster',
          run: async () => {
            const h = await window.omni.invoke('gb:play', A.id, {
              launch: true,
            });
            if (!h.ok) throw new Error(h.error);
            return 'Ускорение включено, запускаю ' + A.name;
          },
        });
      W.push({
        icon: 'rocket',
        title: 'Открыть Game Booster',
        run: () => l.nav('booster'),
      });
      break;
    }
    case 'click': {
      const state = (await api.get('/clicker')).state;
      W.push({
        icon: state.running === 'clicker' ? 'square' : 'mouse-pointer-click',
        title: state.running === 'clicker' ? 'Остановить автокликер' : 'Запустить автокликер',
        sub: 'С текущими настройками',
        run: async () =>
          (await api.post('/clicker/toggle')).running === 'clicker'
            ? 'Автокликер работает'
            : 'Автокликер остановлен',
      });
      W.push({
        icon: 'settings-2',
        title: 'Настройки автокликера и макросы',
        run: () => window.omni.invoke('clicker:open'),
      });
      break;
    }
    case 'macro': {
      const v = await api.get('/macros').catch(() => []);
      for (const V of v.filter((a) => !z || fuzzy(a.name, z)).slice(0, 8))
        W.push({
          icon: 'play',
          title: 'Воспроизвести «' + V.name + '»',
          sub: (V.steps?.length || 0) + ' шагов',
          run: () => api.post('/macros/' + V.id + '/play').then(() => 'Макрос «' + V.name + '» запущен'),
        });
      W.push({
        icon: 'circle-dot',
        title: 'Записать макрос',
        sub: 'Закончить — тем же сочетанием или в трее',
        run: () =>
          api
            .post('/macros/record/start', settings.get().clicker?.record || {})
            .then(() => 'Идёт запись макроса'),
      });
      W.push({
        icon: 'list-video',
        title: 'Открыть макросы',
        run: () => window.omni.invoke('clicker:open', 'macros'),
      });
      break;
    }
    case 'widget':
      for (const [a, C] of WIDGET_TYPES.filter(([L, R]) => !z || fuzzy(R + ' ' + L, z)))
        W.push({
          icon: 'app-window',
          title: 'Виджет: ' + C,
          run: () => window.omni.invoke('widget:open', a),
        });
      break;
    case 'np':
      W.push(...(await nowPlayingItems(z, l)));
      break;
    case 'speed':
      W.push({
        icon: 'gauge',
        title: 'Тест скорости интернета',
        sub: 'Загрузка, отдача, пинг и джиттер',
        run: () =>
          l.nav('network', {
            tab: 'speed',
          }),
      });
      break;
    case 'net':
      W.push({
        icon: 'route',
        title: 'Пинг и трассировка',
        sub: z ? 'Хост: ' + z : 'Сеть → Пинг и трассировка',
        run: () => {
          try {
            if (z) localStorage.setItem('net-host', z);
          } catch {}
          return l.nav('network', {
            tab: 'ping',
          });
        },
      });
      W.push({
        icon: 'network',
        title: 'Устройства в локальной сети',
        run: () =>
          l.nav('network', {
            tab: 'lan',
          }),
      });
      break;
    case 'dns': {
      const [L, R] = await Promise.all([api.get('/net/adapters'), api.get('/net/dns/presets')]).catch(
          () => [[], []]
        ),
        N = L.find((k) => k.primary);
      if (!N) {
        W.push({
          icon: 'alert-triangle',
          title: 'Нет активного сетевого адаптера',
        });
        break;
      }
      for (const k of R.filter((B) => !z || fuzzy(B.name, z)))
        W.push({
          icon: 'server',
          title: 'DNS: ' + k.name,
          sub: k.note + ' · ' + N.name + ' · нужны права администратора',
          run: () =>
            api
              .post('/net/dns', {
                index: N.index,
                servers: k.servers,
              })
              .then(() => 'DNS: ' + k.name),
        });
      W.push({
        icon: 'rotate-ccw',
        title: 'DNS: автоматически (от роутера)',
        sub: N.name,
        run: () =>
          api
            .post('/net/dns', {
              index: N.index,
              servers: [],
            })
            .then(() => 'DNS — автоматически'),
      });
      W.push({
        icon: 'eraser',
        title: 'Очистить кэш DNS',
        run: () => api.post('/net/dns/flush').then((B) => (B.ok ? 'Кэш DNS очищен' : B.output)),
      });
      break;
    }
    case 'wifi': {
      const B = await api.get('/net/wifi').catch(() => null);
      if (!B?.available) {
        W.push({
          icon: 'wifi-off',
          title: 'Wi-Fi недоступен',
          sub: B?.reason || '',
        });
        break;
      }
      for (const b of B.profiles.filter((T) => !z || fuzzy(T.name, z)).slice(0, 10))
        W.push(
          b.key != null
            ? {
                icon: b.connected ? 'wifi' : 'wifi-low',
                title: b.name,
                sub: b.auth + ' · Enter — копировать пароль',
                copy: b.key,
                copyLabel: 'Пароль «' + b.name + '» скопирован',
              }
            : {
                icon: 'wifi-low',
                title: b.name,
                sub: b.keyProtected
                  ? 'Пароль скрыт Windows — откройте Сеть → Пароли Wi-Fi'
                  : 'Без пароля',
                run: () =>
                  l.nav('network', {
                    tab: 'wifi',
                  }),
              }
        );
      break;
    }
    case 'qr':
      W.push({
        icon: 'qr-code',
        title: 'Передать файлы на телефон по QR',
        sub: 'Включит сервер и покажет QR-код',
        run: () =>
          l.nav('share', {
            start: true,
          }),
      });
      W.push({
        icon: 'smartphone',
        title: 'Буфер обмена с телефоном',
        sub: 'Копировать на телефоне — вставлять на ПК и наоборот',
        run: () =>
          l.nav('clipboard', {
            tab: 'phone',
            pair: true,
          }),
      });
      break;
    case 'usb': {
      const T = await api.get('/usb/devices').catch(() => []);
      for (const O of T) {
        W.push({
          icon: 'usb',
          title: 'Открыть ' + O.name,
          sub: O.hint || O.storages.map((p0) => p0.name).join(', '),
          run: () => l.nav('usb'),
        });
        if (O.storages.length)
          W.push({
            icon: 'images',
            title: 'Импорт фото и видео с ' + O.name,
            sub: 'В «Изображения\\OmniDesk», только новые',
            run: () =>
              api
                .post('/usb/import', {
                  device: O.id,
                })
                .then((p0) => 'Импорт начат → ' + p0.dest),
          });
      }
      if (!T.length)
        W.push({
          icon: 'usb',
          title: 'USB-устройства не подключены',
          sub: 'Телефон, планшет, VR-шлем, флешка — подключите кабель',
          run: () => l.nav('usb'),
        });
      break;
    }
    case 'voice': {
      const p0 = await api.get('/audio/voice').catch(() => null);
      if (p0)
        W.push({
          icon: 'power',
          title: p0.running ? 'Выключить войсченджер' : 'Включить войсченджер',
          sub: p0.running ? p0.latency + ' мс' : 'Микрофон → эффекты → VB-CABLE',
          run: () =>
            api
              .post(p0.running ? '/audio/voice/stop' : '/audio/voice/start')
              .then((p2) => (p2.running ? 'Войсченджер включён' : 'Войсченджер выключен')),
        });
      const p1 = await api.get('/audio/presets').catch(() => []);
      for (const p2 of p1
        .filter((p3) => !z || fuzzy(p3.name + ' ' + p3.category, z))
        .slice(0, z ? 8 : 5))
        W.push({
          icon: p2.icon || 'mic',
          title: 'Голос: ' + p2.name,
          sub: p2.hint || p2.category,
          run: () =>
            api
              .post('/audio/voice/preset', {
                id: p2.id,
              })
              .then(() => 'Голос «' + p2.name + '»'),
        });
      W.push({
        icon: 'audio-lines',
        title: 'Открыть войсченджер',
        run: () =>
          l.nav('audio', {
            tab: 'voice',
          }),
      });
      break;
    }
    case 'pad': {
      const p3 = await api.get('/audio/sounds').catch(() => ({
        items: [],
      }));
      for (const p4 of p3.items.filter((p5) => !z || fuzzy(p5.name + ' ' + p5.category, z)).slice(0, 8))
        W.push({
          icon: 'play',
          title: 'Звук: ' + p4.name,
          sub: p4.category,
          keep: true,
          run: () => api.post('/audio/sounds/' + p4.id + '/play', {}).then(() => '▶ ' + p4.name),
        });
      W.push({
        icon: 'square',
        title: 'Остановить все звуки',
        run: () => api.post('/audio/sounds/stop', {}).then(() => 'Звуки остановлены'),
      });
      W.push({
        icon: 'layout-grid',
        title: 'Открыть саундпад',
        run: () =>
          l.nav('audio', {
            tab: 'pad',
          }),
      });
      break;
    }
    case 'mixer':
      W.push({
        icon: 'sliders-vertical',
        title: 'Открыть микшер',
        sub: 'Громкость и устройство каждого приложения',
        run: () =>
          l.nav('audio', {
            tab: 'mixer',
          }),
      });
      break;
    case 'free': {
      const p5 = await api.get('/giveaways').catch(() => ({
          items: [],
        })),
        p6 = p5.items
          .filter((p7) => !p7.hidden && !p7.claimed && (!z || fuzzy(p7.title + ' ' + p7.platform, z)))
          .sort(
            (p7, p8) =>
              p7.upcoming - p8.upcoming ||
              (p8.platform === 'epic') - (p7.platform === 'epic') ||
              p8.worthValue - p7.worthValue
          )
          .slice(0, 8);
      for (const p7 of p6)
        W.push({
          icon: p7.upcoming ? 'calendar-clock' : 'gift',
          title: '' + (p7.upcoming ? 'Скоро: ' : 'Забрать: ') + p7.title,
          sub: [
            p7.platform === 'epic' ? 'Epic Games' : p7.platform,
            p7.deadline,
            p7.worth && 'обычно ' + p7.worth,
          ]
            .filter(Boolean)
            .join(' · '),
          run: () =>
            window.omni.invoke('shell:external', p7.url).then(() => 'Открываю страницу раздачи'),
        });
      W.push({
        icon: 'gift',
        title: 'Все бесплатные игры',
        sub: 'Фильтры, «уже забрал», уведомления',
        run: () => l.nav('giveaways'),
      });
      break;
    }
    case 'bg':
      W.push({
        icon: 'eraser',
        title: 'Удалить фон с картинки',
        sub: 'Локально, без загрузки в интернет',
        run: () =>
          l.nav('filetools', {
            tool: 'bg',
          }),
      });
      break;
    case 'mouse':
      W.push({
        icon: 'external-link',
        title: 'Плавающий ползунок сенсы без фона',
        sub: 'Открыть компактный HUD поверх всех окон и игр',
        run: () => window.omni.invoke('mouse:toggle-hud').then(() => 'Плавающий ползунок мыши'),
      });
      W.push({
        icon: 'mouse',
        title: 'Настройки мыши и чувствительности',
        sub: 'Сенса, акселерация, колесико, кнопки',
        run: () => l.nav('mouse'),
      });
      break;
    case 'weather':
      W.push(...(await weatherItems(z, l)));
      break;
    case 'stream': {
      const p8 = await api.get('/streamer').catch(() => null);
      if (p8)
        W.push({
          icon: p8.active ? 'eye' : 'eye-off',
          title: p8.active ? 'Режим стримера: выключить' : 'Режим стримера: включить',
          sub: p8.active
            ? p8.signals?.length
              ? 'Сейчас идёт трансляция — выключится до её конца'
              : 'Включён вручную'
            : 'Размыть личные данные во всех окнах',
          run: () =>
            api
              .post('/streamer', {
                on: !p8.active,
              })
              .then((p9) => (p9.active ? 'Режим стримера включён' : 'Режим стримера выключен')),
        });
      W.push({
        icon: 'settings',
        title: 'Настройки режима стримера',
        sub: 'Что размывать, Discord, OBS, автовключение',
        run: () => l.nav('settings'),
      });
      break;
    }
  }
  if (P && z) return W;
  const n = {
    tr: {
      icon: 'languages',
      title: 'tr <текст> — перевести здесь',
      sub: 'Например: tr привет мир',
      fill: 'tr ',
    },
    find: {
      icon: 'search',
      title: 'найти <имя файла>',
      sub: 'Поиск файлов в домашней папке',
      fill: 'find ',
    },
    note: {
      icon: 'notebook-pen',
      title: 'заметка <текст>',
      sub: 'Быстрая заметка',
      fill: 'note ',
    },
    calc: {
      icon: 'calculator',
      title: 'calc <выражение>',
      sub: 'Например: calc 256*8, 100 usd в rub',
      fill: 'calc ',
    },
  };
  if (P && n[P] && !W.length) W.push(n[P]);
  !P &&
    D.split(/\s+/).some((p9) => CMD[p9.toLowerCase()] === 'stream') &&
    W.push(...(await suggest('стрим', l)).filter((p9) => p9.run && p9.title.startsWith('Режим')));
  if (!P && looksLikeMath(D)) {
    const p9 = await calc(D).catch(() => null);
    if (p9) W.push(p9);
  }
  const j = new Set(W.map((pp) => pp.title)),
    x = MODULES.filter((module) => !module.unavailable)
      .map((pp) => ({
        m: pp,
        score: moduleScore(pp, D),
      }))
      .filter((pp) => pp.score > 0)
      .sort((pp, right) => right.score - pp.score)
      .slice(0, 6);
  for (const { m: pp } of x)
    if (!j.has(pp.title))
      W.push({
        icon: pp.icon,
        title: pp.title,
        sub: 'Открыть модуль',
        run: () => l.nav(pp.id),
      });
  const X = SHORTCUTS.map((pE) => ({
    s: pE,
    score: moduleScore(
      {
        id: pE.module,
        title: pE.title,
        keywords: pE.keywords,
      },
      D
    ),
  }))
    .filter((pE) => pE.score > 0)
    .sort((left, po) => po.score - left.score)
    .slice(0, 4);
  for (const { s: pE } of X)
    if (!j.has(pE.title))
      W.push({
        icon: pE.icon,
        title: pE.title,
        sub: MODULES.find((po) => po.id === pE.module)?.title || '',
        run: () => l.nav(pE.module, pE.params),
      });
  if (P) return W;
  W.push({
    icon: 'bot',
    title: 'Спросить ИИ: ' + D,
    sub: 'ai',
    run: () => l.ai(D),
    keep: true,
  });
  W.push({
    icon: 'search',
    title: 'Искать файлы: ' + D,
    sub: 'find',
    run: () =>
      l.nav('explorer', {
        search: D,
      }),
  });
  return W;
}
async function overlay(o, l) {
  l.close?.();
  await new Promise((D) => setTimeout(D, 180));
  await window.omni.invoke('overlay:open', o);
}
function defaults(o) {
  return [
    {
      icon: 'timer',
      title: 'timer 25m',
      sub: 'Помодоро-таймер',
      fill: 'timer 25m Помодоро',
    },
    {
      icon: 'calculator',
      title: 'calc 256*8',
      sub: 'Калькулятор, единицы, валюты: 100 usd в rub',
      fill: 'calc ',
    },
    {
      icon: 'bot',
      title: 'ai вопрос',
      sub: 'Спросить ИИ без открытия главного окна',
      fill: 'ai ',
    },
    {
      icon: 'languages',
      title: 'tr текст',
      sub: 'Перевести',
      fill: 'tr ',
    },
    {
      icon: 'pipette',
      title: 'Пипетка',
      sub: 'pick',
      run: () => overlay('picker', o),
    },
    {
      icon: 'highlighter',
      title: 'Маркер на экране',
      sub: 'marker',
      run: () => overlay('marker', o),
    },
    {
      icon: 'coffee',
      title: 'Не спать',
      sub: 'awake',
      fill: 'awake',
    },
    {
      icon: 'key-round',
      title: 'Пароль',
      sub: 'pass',
      fill: 'pass',
    },
    {
      icon: 'mail',
      title: 'Временная почта',
      sub: 'mail',
      fill: 'mail',
    },
    {
      icon: 'layout-grid',
      title: 'Рабочие пространства',
      sub: 'ws',
      fill: 'ws ',
    },
    {
      icon: 'rocket',
      title: 'Game Booster',
      sub: 'gb — подключить, gb cs2 — ускорить и запустить игру',
      fill: 'gb ',
    },
    {
      icon: 'mouse-pointer-click',
      title: 'Автокликер',
      sub: 'click — старт/стоп, macro — макросы',
      fill: 'click',
    },
    {
      icon: 'radio',
      title: 'Сейчас играет',
      sub: 'np — пауза, следующий трек, выбрать приложение',
      fill: 'np ',
    },
    {
      icon: 'gauge',
      title: 'Сеть',
      sub: 'speed — тест скорости, dns, wifi — пароли, ping',
      fill: 'speed',
    },
    {
      icon: 'qr-code',
      title: 'Передать на телефон',
      sub: 'qr — файлы по QR-коду через Wi-Fi',
      fill: 'qr',
    },
    {
      icon: 'cloud-sun',
      title: 'Погода',
      sub: 'погода — здесь, погода Казань — другой город',
      fill: 'погода ',
    },
  ];
}
