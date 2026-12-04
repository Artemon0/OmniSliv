import { api } from '../api.js';
import { h, clear, icon, btn, pageHead, guard, toast, bytes, speed, progress } from '../ui.js';
export default {
  async mount(root) {
    let l = await api.get('/tools').catch(() => ({
        tools: [],
      })),
      D = await api.get('/dl/jobs').catch(() => ({
        queue: [],
        active: [],
        history: [],
      })),
      W = null,
      J = false;
    const z = h('input', {
        class: 'input grow',
        placeholder:
          'Вставьте ссылку на видео или фото (YouTube, TikTok, Instagram, VK, Pinterest, Twitter...)',
        spellcheck: false,
      }),
      dlProbeCardElement = h('div', {
        class: 'card dl-probe-card',
        style: {
          display: 'none',
          marginTop: '12px',
        },
      }),
      n = h('div', {
        class: 'col',
        style: {
          gap: '8px',
          marginTop: '16px',
        },
      }),
      S = h('div', {
        class: 'card mt',
      });
    async function j() {
      l = await api.get('/tools').catch(() => ({
        tools: [],
      }));
      F();
    }
    async function g() {
      D = await api.get('/dl/jobs').catch(() => ({
        queue: [],
        active: [],
        history: [],
      }));
      X();
    }
    async function m(i) {
      if (!i || !i.startsWith('http')) return;
      J = true;
      dlProbeCardElement.style.display = 'block';
      clear(
        dlProbeCardElement,
        h(
          'div',
          {
            class: 'row',
          },
          icon('loader-2', 20, 'spin'),
          h('span', 'Получение информации о видео/фото...')
        )
      );
      try {
        W = await api.post('/dl/probe', {
          url: i,
        });
        x();
      } catch (error) {
        clear(
          dlProbeCardElement,
          h(
            'div',
            {
              class: 'row text-danger',
            },
            icon('alert-circle'),
            h('span', 'Ошибка: ' + error.message)
          )
        );
      } finally {
        J = false;
      }
    }
    function x() {
      if (!W) {
        dlProbeCardElement.style.display = 'none';
        return;
      }
      dlProbeCardElement.style.display = 'block';
      const i = h(
          'select',
          {
            class: 'select',
          },
          h(
            'option',
            {
              value: 'video',
            },
            'Видео со звуком (MP4)'
          ),
          h(
            'option',
            {
              value: 'audio',
            },
            'Только аудио (MP3)'
          ),
          h(
            'option',
            {
              value: 'photos',
            },
            'Фото / Карусель без водяного знака'
          )
        ),
        s = h(
          'select',
          {
            class: 'select',
          },
          h(
            'option',
            {
              value: 'best',
            },
            'Максимальное качество'
          ),
          h(
            'option',
            {
              value: '1080',
            },
            '1080p Full HD'
          ),
          h(
            'option',
            {
              value: '720',
            },
            '720p HD'
          ),
          h(
            'option',
            {
              value: '480',
            },
            '480p'
          )
        ),
        M = guard(async () => {
          await api.post('/dl/jobs', {
            url: W.url,
            kind: i.value,
            quality: s.value,
            title: W.title,
            thumbnail: W.thumbnail,
            site: W.site,
            duration: W.duration,
            entries: W.entries,
          });
          toast('Добавлено в загрузки');
          W = null;
          x();
          z.value = '';
          g();
        });
      clear(
        dlProbeCardElement,
        h(
          'div',
          {
            class: 'row',
            style: {
              alignItems: 'flex-start',
              gap: '14px',
            },
          },
          W.thumbnail
            ? h('img', {
                src: W.thumbnail,
                style: {
                  width: '120px',
                  height: '70px',
                  objectFit: 'cover',
                  borderRadius: '8px',
                },
              })
            : null,
          h(
            'div',
            {
              class: 'col grow',
            },
            h(
              'b',
              {
                style: {
                  fontSize: '15px',
                },
              },
              W.title || 'Медиа'
            ),
            h(
              'div',
              {
                class: 'dim small',
              },
              [W.site, W.duration ? Math.round(W.duration) + ' сек.' : null].filter(Boolean).join(' · ')
            ),
            h(
              'div',
              {
                class: 'row wrap mt',
                style: {
                  gap: '8px',
                },
              },
              i,
              s,
              btn('Скачать', {
                icon: 'download',
                cls: 'primary',
                onClick: M,
              })
            )
          )
        )
      );
    }
    function X() {
      const i = [...(D.active || []), ...(D.queue || []), ...(D.history || [])];
      if (!i.length) {
        clear(
          n,
          h(
            'div',
            {
              class: 'dim text-center py',
            },
            'Очередь загрузок пуста. Вставьте ссылку выше, чтобы скачать.'
          )
        );
        return;
      }
      const s = {
          queued: 'В очереди',
          running: 'Загрузка',
          paused: 'Пауза',
          done: 'Готово',
          error: 'Ошибка',
          canceled: 'Отменено',
        },
        M = i.map((I) => {
          const u = I.status === 'done',
            q = I.status === 'error',
            y = I.status === 'running',
            H = I.status === 'paused',
            c = (I.files || []).find(Boolean) || null,
            Q = c || I.dir || null,
            r = Math.round((I.progress || 0) * 100),
            K = q
              ? I.error || s.error
              : y && I.stage
                ? I.stage + ' ' + r + '%'
                : s[I.status] || I.status;
          return h(
            'div',
            {
              class: 'card row',
              style: {
                gap: '12px',
                alignItems: 'center',
              },
            },
            icon(
              u ? 'check-circle' : q ? 'alert-triangle' : y ? 'arrow-down-circle' : 'clock',
              24,
              u ? 'text-ok' : q ? 'text-danger' : 'text-accent'
            ),
            h(
              'div',
              {
                class: 'col grow',
                style: {
                  minWidth: 0,
                },
              },
              h(
                'div',
                {
                  class: 'ellipsis',
                },
                h('b', I.title || I.url)
              ),
              h(
                'div',
                {
                  class: 'dim small row wrap',
                  style: {
                    gap: '8px',
                  },
                },
                h('span', I.site || 'Сеть'),
                y && I.speed ? h('span', speed(I.speed)) : null,
                I.downloaded
                  ? h('span', '' + bytes(I.downloaded) + (I.total ? ' из ' + bytes(I.total) : ''))
                  : null,
                h(
                  'span',
                  {
                    class: u ? 'text-ok' : q ? 'text-danger' : '',
                  },
                  K
                )
              ),
              u && Q
                ? h(
                    'div',
                    {
                      class: 'tiny muted ellipsis',
                      title: Q,
                    },
                    (c ? 'Файл: ' : 'Папка: ') + Q
                  )
                : null,
              y ? progress(r, 100) : null
            ),
            h(
              'div',
              {
                class: 'row',
                style: {
                  gap: '6px',
                },
              },
              u && c
                ? btn('Показать в папке', {
                    icon: 'folder-open',
                    onClick: () => window.omni.invoke('shell:show', c),
                  })
                : null,
              u && !c && I.dir
                ? btn('Открыть папку', {
                    icon: 'folder-open',
                    onClick: () => window.omni.invoke('shell:open', I.dir),
                  })
                : null,
              y
                ? btn('Пауза', {
                    icon: 'pause',
                    onClick: async () => {
                      await api.post('/dl/jobs/' + I.id + '/pause');
                      g();
                    },
                  })
                : null,
              H || q
                ? btn(q ? 'Повторить' : 'Продолжить', {
                    icon: 'play',
                    onClick: async () => {
                      await api.post('/dl/jobs/' + I.id + '/resume');
                      g();
                    },
                  })
                : null,
              btn('', {
                icon: 'trash-2',
                cls: 'icon danger',
                onClick: async () => {
                  await api.delete('/dl/jobs/' + I.id);
                  g();
                },
              })
            )
          );
        });
      clear(n, M);
    }
    function F() {
      const i = l.tools || [];
      clear(
        S,
        h(
          'div',
          {
            class: 'row',
            style: {
              justifyContent: 'space-between',
              marginBottom: '8px',
            },
          },
          h('b', 'Утилиты загрузки (yt-dlp, FFmpeg, gallery-dl)'),
          btn('Обновить yt-dlp', {
            icon: 'refresh-cw',
            cls: 'small',
            onClick: () =>
              guard(async () => {
                await api.post('/tools/yt-dlp/update');
                toast('yt-dlp обновлен');
                j();
              }),
          })
        ),
        h(
          'div',
          {
            class: 'grid c3',
            style: {
              gap: '8px',
            },
          },
          i.map((s) => {
            const M = String(s.version || '').match(/\d+(?:\.\d+){1,2}/)?.[0];
            return h(
              'div',
              {
                class: 'row',
                style: {
                  gap: '10px',
                  padding: '10px 12px',
                  border: '1px solid var(--border)',
                  borderRadius: '10px',
                  background: 'var(--panel-2)',
                  minHeight: '48px',
                },
              },
              h(
                'b',
                {
                  class: 'grow',
                },
                s.name
              ),
              s.installed
                ? h(
                    'span',
                    {
                      class: 'badge ok',
                      title: s.version ? 'Версия: ' + s.version : '',
                    },
                    M ? 'установлен · ' + M : 'установлен'
                  )
                : btn('Установить', {
                    icon: 'download',
                    cls: 'sm',
                    onClick: async () => {
                      await api.post('/tools/install', {
                        ids: [s.id],
                      });
                      toast('Установка начата');
                      j();
                    },
                  })
            );
          })
        )
      );
    }
    z.addEventListener('keydown', (event) => {
      if (event.key === 'Enter') m(z.value.trim());
    });
    const U = btn('Вставить', {
        icon: 'clipboard',
        onClick: async () => {
          const i = await navigator.clipboard.readText().catch(() => '');
          i && ((z.value = i), m(i.trim()));
        },
      }),
      f = btn('Найти', {
        icon: 'search',
        cls: 'primary',
        onClick: () => m(z.value.trim()),
      });
    api.on('dl.job', () => g());
    api.on('tools.status', () => j());
    clear(
      root,
      pageHead(
        'download',
        'Загрузчик медиа',
        'Скачивание видео, фото и аудио с YouTube, TikTok без водяных знаков, Instagram, VK, Pinterest и сотен сайтов',
        [
          btn('Очистить историю', {
            icon: 'trash',
            onClick: async () => {
              await api.post('/dl/clear', {
                scope: 'history',
              });
              g();
            },
          }),
        ]
      ),
      h(
        'div',
        {
          class: 'card',
        },
        h(
          'div',
          {
            class: 'row',
            style: {
              gap: '8px',
            },
          },
          z,
          U,
          f
        ),
        dlProbeCardElement
      ),
      h(
        'h3',
        {
          class: 'mt',
          style: {
            fontSize: '16px',
          },
        },
        'Загрузки'
      ),
      n,
      S
    );
    j();
    g();
  },
};
