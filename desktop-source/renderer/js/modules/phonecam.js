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
  select,
  toggle,
  seg,
  copy,
  input,
  debounce,
} from '../ui.js';
export default {
  async mount(root) {
    let phonecamData = await api.get('/phonecam'),
      D = null,
      W = true;
    const qrBoxElement = h('div', {
        class: 'qr-box big',
      }),
      z = h('div', {
        class: 'col',
      }),
      P = h('div', {
        class: 'col',
      });
    clear(
      root,
      pageHead(
        'webcam',
        'Вебка с телефона',
        'Телефон — веб-камера для стримов и созвонов: по QR-коду, без приложений, обе камеры'
      ),
      h(
        'div',
        {
          class: 'pc-layout',
        },
        P,
        z
      )
    );
    const pcImgElement = h('img', {
        class: 'pc-img',
        alt: '',
      }),
      pcEmptyElement = h('div', {
        class: 'pc-empty',
      }),
      cbDotOffElement = h('span', {
        class: 'cb-dot-off',
      }),
      g = h('span', {
        class: 'ellipsis',
      }),
      pcBadgeElement = h(
        'span',
        {
          class: 'pc-badge live',
          hidden: true,
        },
        icon('radio', 14),
        h('span')
      ),
      pcStatsElement = h('div', {
        class: 'pc-stats',
      }),
      pcStageElement = h(
        'div',
        {
          class: 'pc-stage',
        },
        pcImgElement,
        pcEmptyElement,
        h(
          'div',
          {
            class: 'pc-top',
          },
          h(
            'span',
            {
              class: 'pc-badge',
            },
            cbDotOffElement,
            g
          ),
          h('div', {
            class: 'grow',
          }),
          pcBadgeElement
        ),
        pcStatsElement
      );
    pcImgElement.addEventListener('error', () => setTimeout(U, 1500));
    const F = h('div', {
      class: 'col',
    });
    clear(
      P,
      h(
        'div',
        {
          class: 'card col',
        },
        pcStageElement,
        F
      )
    );
    function U() {
      const t = W && !document.hidden && !!phonecamData.phone;
      if (t && !pcImgElement.dataset.on)
        ((pcImgElement.dataset.on = '1'),
          (pcImgElement.src = api.url('/phonecam/preview?t=' + Date.now())));
      else
        !t &&
          pcImgElement.dataset.on &&
          (delete pcImgElement.dataset.on, pcImgElement.removeAttribute('src'));
    }
    document.addEventListener('visibilitychange', U);
    function f() {
      const phone = phonecamData.phone;
      pcStageElement.classList.toggle('has-video', !!phone);
      cbDotOffElement.className = phone ? 'dot-live' : 'cb-dot-off';
      g.textContent = phone
        ? '' +
          phone.device +
          (phone.info?.label ? ' · ' + i(phone.info) : '') +
          (phone.info?.paused ? ' · пауза' : '')
        : phonecamData.running
          ? 'Ждём телефон'
          : 'Выключено';
      const vcam = phonecamData.vcam;
      pcBadgeElement.hidden = !vcam.consumer;
      pcBadgeElement.lastChild.textContent = vcam.consumer
        ? 'Камеру смотрит приложение · ' + vcam.width + '×' + vcam.height
        : '';
      clear(
        pcEmptyElement,
        phone
          ? null
          : h(
              'div',
              {
                class: 'col',
                style: {
                  alignItems: 'center',
                  gap: '8px',
                },
              },
              icon(phonecamData.running ? 'scan-qr-code' : 'smartphone', 40),
              h('b', phonecamData.running ? 'Отсканируйте QR-код телефоном' : 'Включите вебку справа'),
              h(
                'div',
                {
                  class: 'small muted',
                  style: {
                    maxWidth: '380px',
                    textAlign: 'center',
                  },
                },
                phonecamData.running
                  ? 'Камера телефона → наведите на код → откройте ссылку. Телефон и компьютер должны быть в одной сети Wi-Fi.'
                  : 'Появится QR-код: телефон откроет его в обычном браузере — ничего устанавливать не нужно.'
              )
            )
      );
      U();
      s();
    }
    function i(t) {
      const A = t.facing === 'user' ? 'фронтальная' : t.facing === 'environment' ? 'основная' : '';
      return A || t.label || '';
    }
    function s() {
      const t = phonecamData.stats || {},
        A = phonecamData.phone?.info || {};
      if (!phonecamData.phone) return clear(pcStatsElement);
      const v = (V, a, d) =>
        h(
          'span',
          {
            class: 'pc-chip',
            title: d,
          },
          icon(V, 13),
          a
        );
      clear(
        pcStatsElement,
        v('gauge', (t.fps ?? 0) + ' к/с', 'Кадров в секунду приходит с телефона'),
        v(
          'timer',
          (t.latencyMs ?? 0) + ' мс',
          'Примерная задержка: сжатие на телефоне + сеть + обработка на ПК'
        ),
        v('wifi', ((t.kbps || 0) / 1000).toFixed(1) + ' Мбит/с', 'Поток по Wi-Fi'),
        t.width ? v('scan', t.width + '×' + t.height, 'Размер кадра с телефона') : null,
        A.battery
          ? v(
              A.battery.charging
                ? 'battery-charging'
                : A.battery.level < 20
                  ? 'battery-low'
                  : 'battery-medium',
              A.battery.level + '%',
              'Батарея телефона'
            )
          : null
      );
    }
    const M = (t) =>
        guard(async () => {
          phonecamData = await api.post('/phonecam/phone', t);
          q();
        }),
      I = (t) =>
        guard(async () => {
          phonecamData = await api.post('/phonecam/config', t);
          Y();
        });
    let u = '';
    function q() {
      const settings = phonecamData.settings,
        A = phonecamData.phone?.info || {},
        json = JSON.stringify([
          settings,
          A.cameras,
          A.torchSupported,
          A.zoom && [A.zoom.min, A.zoom.max],
          A.deviceId,
          phonecamData.fit,
          !!phonecamData.phone,
        ]);
      if (json === u) return;
      u = json;
      const V = A.cameras || [],
        a = A.facing || settings.facing,
        d = (w, R, N) =>
          h(
            'div',
            {
              class: 'set-row',
            },
            h(
              'div',
              {
                class: 'grow',
              },
              h('div', w),
              R
                ? h(
                    'div',
                    {
                      class: 'tiny muted',
                    },
                    R
                  )
                : null
            ),
            N
          ),
        pcRangeElement = h('input', {
          type: 'range',
          min: 0.4,
          max: 0.95,
          step: 0.05,
          value: settings.quality,
          class: 'pc-range',
        });
      pcRangeElement.addEventListener('change', () =>
        M({
          quality: +pcRangeElement.value,
        })
      );
      const L = A.zoom
        ? h('input', {
            type: 'range',
            min: A.zoom.min,
            max: A.zoom.max,
            step: A.zoom.step || 0.1,
            value: settings.zoom || A.zoom.value || A.zoom.min,
            class: 'pc-range',
          })
        : null;
      L?.addEventListener(
        'input',
        debounce(
          () =>
            M({
              zoom: +L.value,
            }),
          120
        )
      );
      clear(
        F,
        h(
          'div',
          {
            class: 'row wrap',
            style: {
              gap: '8px',
            },
          },
          seg(
            [
              ['environment', 'Основная камера'],
              ['user', 'Фронтальная'],
            ],
            a === 'user' ? 'user' : 'environment',
            (w) =>
              M({
                facing: w,
              })
          ),
          V.length > 2
            ? select(
                [['', 'Объектив…'], ...V.map((w) => [w.id, w.label])],
                A.deviceId || '',
                (w) =>
                  w &&
                  M({
                    deviceId: w,
                  })
              )
            : null,
          h('div', {
            class: 'grow',
          }),
          btn('Снимок', {
            icon: 'camera',
            cls: 'sm',
            disabled: !phonecamData.phone,
            onClick: y,
          })
        ),
        d(
          'Качество видео',
          'выше — чётче, но нужен хороший Wi-Fi',
          seg(
            [
              [360, '360p'],
              [480, '480p'],
              [720, '720p'],
              [1080, '1080p'],
            ],
            settings.res,
            (w) =>
              M({
                res: +w,
              })
          )
        ),
        d(
          'Кадров в секунду',
          null,
          seg(
            [
              [15, '15'],
              [24, '24'],
              [30, '30'],
            ],
            settings.fps,
            (w) =>
              M({
                fps: +w,
              })
          )
        ),
        d('Сжатие JPEG', 'меньше — плавнее по слабому Wi-Fi', pcRangeElement),
        L ? d('Зум', null, L) : null,
        d(
          'Зеркально',
          'отразить картинку по горизонтали',
          toggle(settings.mirror, (w) =>
            M({
              mirror: w,
            })
          )
        ),
        d(
          'Фонарик',
          A.torchSupported
            ? null
            : phonecamData.phone
              ? 'у этой камеры нет фонарика (обычно он есть только у основной)'
              : null,
          (() => {
            const w = toggle(!!settings.torch, (R) =>
              M({
                torch: R,
              })
            );
            w.input.disabled = !A.torchSupported;
            return w;
          })()
        ),
        d(
          'Кадр в виртуальной камере',
          'вертикальное видео с телефона: с полями по бокам или обрезать до 16:9',
          seg(
            [
              ['contain', 'Целиком'],
              ['cover', 'Заполнить'],
            ],
            phonecamData.fit,
            (w) =>
              I({
                fit: w,
              })
          )
        )
      );
    }
    async function y() {
      try {
        const response = await fetch(api.url('/phonecam/snapshot.jpg'));
        if (!response.ok) throw new Error('Нет кадра');
        const A = await response.blob();
        await navigator.clipboard.write([
          new ClipboardItem({
            'image/png': await H(A),
          }),
        ]);
        toast('Снимок скопирован', 'Кадр с телефона — в буфере обмена', 'success');
      } catch (error) {
        toast('Снимок', error.message, 'error');
      }
    }
    async function H(t) {
      const A = await createImageBitmap(t),
        canvas = h('canvas', {
          width: A.width,
          height: A.height,
        });
      canvas.getContext('2d').drawImage(A, 0, 0);
      return new Promise((V) => canvas.toBlob(V, 'image/png'));
    }
    const c = h('div', {
        class: 'card col',
      }),
      Q = h('div', {
        class: 'card col',
      });
    clear(z, Q, c);
    async function r() {
      const t = select(
        phonecamData.addresses.map((v) => [
          v.ip,
          v.ip + ' — ' + v.adapter + (v.virtual ? ' (виртуальный)' : ''),
        ]),
        phonecamData.ip || phonecamData.chosenIp || phonecamData.addresses[0]?.ip,
        (V) =>
          I({
            ip: V,
          })
      );
      if (!phonecamData.enabled)
        return (
          (D = null),
          clear(
            Q,
            h(
              'div',
              {
                class: 'share-hero',
              },
              icon('smartphone', 42),
              h(
                'div',
                h('h2', 'Вебка выключена'),
                h(
                  'div',
                  {
                    class: 'small muted',
                  },
                  'Включите — появится QR-код для телефона. Видео идёт только по вашей сети и никуда не отправляется.'
                )
              )
            ),
            phonecamData.addresses.length
              ? btn('Включить', {
                  icon: 'power',
                  cls: 'primary lg',
                  onClick: () =>
                    I({
                      enabled: true,
                    }),
                })
              : h(
                  'div',
                  {
                    class: 'banner warn',
                  },
                  icon('wifi-off'),
                  'Компьютер не подключён к локальной сети.'
                )
          )
        );
      if (phonecamData.url && D !== phonecamData.url) {
        D = phonecamData.url;
        const v = await api
          .post('/qr', {
            text: phonecamData.url,
          })
          .catch(() => null);
        qrBoxElement.innerHTML = v?.svg || '';
      }
      const A = phonecamData.addresses.find((V) => V.ip === phonecamData.ip);
      clear(
        Q,
        h(
          'div',
          {
            class: 'row',
          },
          h('span', {
            class: phonecamData.running ? 'dot-live' : 'cb-dot-off',
          }),
          h('b', phonecamData.running ? 'Вебка включена' : 'Запуск…'),
          h('div', {
            class: 'grow',
          }),
          iconBtn('refresh-cw', 'Новая ссылка (старая перестанет работать)', () =>
            guard(async () => {
              phonecamData = await api.post('/phonecam/reset-link');
              Y();
              toast('Ссылка обновлена', 'Отсканируйте новый QR-код', 'info');
            })
          ),
          btn('Выключить', {
            icon: 'power-off',
            cls: 'sm danger',
            onClick: () =>
              I({
                enabled: false,
              }),
          })
        ),
        phonecamData.error
          ? h(
              'div',
              {
                class: 'banner warn',
              },
              icon('alert-triangle'),
              phonecamData.error
            )
          : null,
        phonecamData.url ? qrBoxElement : null,
        phonecamData.url
          ? h(
              'div',
              {
                class: 'row share-url',
              },
              h(
                'span',
                {
                  class: 'mono ellipsis grow',
                },
                phonecamData.url
              ),
              iconBtn('copy', 'Копировать адрес', () => copy(phonecamData.url))
            )
          : null,
        h(
          'div',
          {
            class: 'small muted',
          },
          'Наведите камеру телефона на код и откройте ссылку. Браузер один раз предупредит о сертификате компьютера — на странице есть подсказка, что нажать.'
        ),
        h(
          'details',
          {
            class: 'pc-details',
          },
          h('summary', 'Как убрать предупреждение браузера'),
          h(
            'div',
            {
              class: 'small muted col',
              style: {
                gap: '6px',
                marginTop: '6px',
              },
            },
            h(
              'div',
              'Камера в браузере работает только по https. OmniDesk создал для этого собственный сертификат вашего компьютера — браузер ему пока не доверяет и спрашивает один раз.'
            ),
            h(
              'div',
              'Чтобы спрашивать перестал: на странице телефона откройте «Чтобы предупреждение больше не появлялось» и установите сертификат. Отпечаток для сверки:'
            ),
            h(
              'div',
              {
                class: 'mono pc-fp',
              },
              phonecamData.fingerprint || '—'
            )
          )
        ),
        A?.virtual
          ? h(
              'div',
              {
                class: 'banner warn',
              },
              icon('alert-triangle'),
              'Выбран виртуальный адаптер «' + A.adapter + '» — телефон, скорее всего, его не увидит.'
            )
          : null,
        phonecamData.firewall === false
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
                'Если телефон не открывает страницу — брандмауэр Windows блокирует входящие подключения.'
              ),
              btn('Разрешить', {
                cls: 'sm',
                icon: 'shield-check',
                onClick: () =>
                  guard(async () => {
                    phonecamData = await api.post('/phonecam/firewall');
                    Y();
                    toast('Брандмауэр', 'Доступ для OmniDesk разрешён', 'success');
                  }),
              })
            )
          : null,
        phonecamData.addresses.length > 1
          ? h(
              'div',
              {
                class: 'set-row',
              },
              h(
                'div',
                {
                  class: 'grow',
                },
                h('div', 'Сеть'),
                h(
                  'div',
                  {
                    class: 'tiny muted',
                  },
                  'Телефон должен быть в той же сети'
                )
              ),
              t
            )
          : null
      );
    }
    let K = null;
    function Z() {
      const vcam = phonecamData.vcam,
        A = (d) =>
          btn(d, {
            icon: 'shield-check',
            cls: 'primary',
            onClick: () =>
              guard(async () => {
                toast('Установка камеры', 'Подтвердите запрос Windows (права администратора)', 'info');
                phonecamData = await api.post('/phonecam/vcam/install');
                Y();
                if (phonecamData.vcam.active)
                  toast(
                    'Камера готова',
                    '«' + phonecamData.vcam.name + '» появилась в списке камер',
                    'success'
                  );
              }),
          }),
        V = h(
          'div',
          {
            class: 'row',
          },
          icon('video', 18),
          h(
            'h3',
            {
              style: {
                margin: 0,
              },
            },
            'Виртуальная камера'
          ),
          h('div', {
            class: 'grow',
          }),
          vcam.state === 'ready'
            ? toggle(vcam.enabled, (d) =>
                I({
                  vcam: d,
                })
              )
            : null
        );
      let a;
      if (vcam.state === 'unsupported')
        a = h(
          'div',
          {
            class: 'banner warn',
          },
          icon('alert-triangle'),
          'Виртуальная камера работает в Windows 10 и 11. Превью работает, но другие программы камеру не увидят.'
        );
      else {
        if (vcam.state === 'nodll')
          a = h(
            'div',
            {
              class: 'banner warn',
            },
            icon('alert-triangle'),
            'Не найден компонент камеры OmniDeskVCam.dll — переустановите OmniDesk.'
          );
        else {
          if (vcam.state === 'missing')
            a = h(
              'div',
              {
                class: 'col',
              },
              h(
                'div',
                {
                  class: 'small muted',
                },
                'Чтобы OBS, Discord, Zoom и браузеры видели телефон как обычную веб-камеру, Windows 11 нужно один раз зарегистрировать компонент камеры OmniDesk. Сторонние драйверы не ставятся — это встроенная в Windows 11 «виртуальная камера».'
              ),
              A('Установить камеру'),
              h(
                'div',
                {
                  class: 'tiny muted',
                },
                'Нужны права администратора (одно окно Windows).'
              )
            );
          else {
            if (vcam.state === 'outdated')
              a = h(
                'div',
                {
                  class: 'col',
                },
                h(
                  'div',
                  {
                    class: 'banner warn',
                  },
                  icon('refresh-cw'),
                  'Компонент камеры устарел после обновления OmniDesk.'
                ),
                A('Обновить компонент')
              );
            else {
              const d = input({
                value: K ?? vcam.name,
                placeholder: 'Имя камеры',
                maxlength: 60,
              });
              d.addEventListener('input', () => {
                K = d.value;
              });
              d.addEventListener('change', () => {
                const C = d.value.trim();
                K = null;
                if (C && C !== vcam.name)
                  I({
                    name: C,
                  });
              });
              a = h(
                'div',
                {
                  class: 'col',
                },
                !vcam.enabled
                  ? h(
                      'div',
                      {
                        class: 'small muted',
                      },
                      'Выключена — другие программы камеру не видят.'
                    )
                  : !phonecamData.enabled
                    ? h(
                        'div',
                        {
                          class: 'small muted',
                        },
                        'Появится, когда вы включите вебку.'
                      )
                    : vcam.error
                      ? h(
                          'div',
                          {
                            class: 'banner warn',
                          },
                          icon('alert-triangle'),
                          h(
                            'div',
                            {
                              class: 'grow',
                            },
                            vcam.error
                          ),
                          A('Переустановить')
                        )
                      : vcam.active
                        ? h(
                            'div',
                            {
                              class: 'col',
                              style: {
                                gap: '6px',
                              },
                            },
                            h(
                              'div',
                              {
                                class: 'row',
                              },
                              h('span', {
                                class: vcam.consumer ? 'dot-live' : 'cb-dot-off',
                              }),
                              h(
                                'b',
                                vcam.consumer
                                  ? 'Камеру использует приложение (' +
                                      vcam.width +
                                      '×' +
                                      vcam.height +
                                      ', ' +
                                      vcam.fps +
                                      ' к/с)'
                                  : 'Камера доступна, пока ни одно приложение её не открыло'
                              )
                            ),
                            h(
                              'div',
                              {
                                class: 'small muted',
                              },
                              'Выберите «' +
                                vcam.name +
                                '» в OBS (Источник → Устройство захвата видео), Discord, Zoom, Telegram или в браузере. Пока телефон не подключён, там показывается заставка.'
                            ),
                            vcam.mode === 'ds'
                              ? h(
                                  'div',
                                  {
                                    class: 'tiny muted',
                                  },
                                  'Windows 10: камера сделана через DirectShow — её видят OBS, Discord, Zoom, Skype, Telegram и браузеры. Встроенное приложение «Камера» и программы из Microsoft Store её не видят — это ограничение Windows 10. Если программа была открыта до включения камеры — перезапустите её.'
                                )
                              : null
                          )
                        : h(
                            'div',
                            {
                              class: 'small muted',
                            },
                            'Запуск камеры…'
                          ),
                vcam.status
                  ? h(
                      'div',
                      {
                        class: 'tiny muted',
                      },
                      'Источник: ' + vcam.status
                    )
                  : null,
                h(
                  'div',
                  {
                    class: 'set-row',
                  },
                  h(
                    'div',
                    {
                      class: 'grow',
                    },
                    h('div', 'Название камеры'),
                    h(
                      'div',
                      {
                        class: 'tiny muted',
                      },
                      'так её покажут другие программы'
                    )
                  ),
                  d
                ),
                h(
                  'div',
                  {
                    class: 'row',
                  },
                  h('div', {
                    class: 'grow',
                  }),
                  btn('Удалить компонент', {
                    cls: 'sm ghost',
                    icon: 'trash-2',
                    onClick: () =>
                      guard(async () => {
                        phonecamData = await api.post('/phonecam/vcam/uninstall');
                        Y();
                      }),
                  })
                )
              );
            }
          }
        }
      }
      clear(c, V, a);
    }
    function Y() {
      f();
      q();
      r();
      Z();
    }
    const G = [
      api.on('phonecam.state', (t) => {
        const A = phonecamData;
        phonecamData = t;
        f();
        q();
        if (
          A.url !== t.url ||
          A.enabled !== t.enabled ||
          A.running !== t.running ||
          A.firewall !== t.firewall ||
          A.error !== t.error ||
          A.addresses.length !== t.addresses.length
        )
          r();
        if (JSON.stringify(A.vcam) !== JSON.stringify(t.vcam) || A.enabled !== t.enabled) Z();
      }),
      api.on('phonecam.stats', (t) => {
        phonecamData.stats = t;
        phonecamData.vcam.consumer !== t.consumer && ((phonecamData.vcam.consumer = t.consumer), f());
        s();
      }),
      api.on('$connected', async () => {
        phonecamData = await api.get('/phonecam').catch(() => phonecamData);
        Y();
      }),
    ];
    Y();
    this.hide = () => {
      W = false;
      U();
    };
    this.showHook = () => {
      W = true;
      U();
    };
    this.destroy = () => {
      G.forEach((t) => t());
      document.removeEventListener('visibilitychange', U);
    };
  },
  show() {
    this.showHook?.();
  },
};
