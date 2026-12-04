import { api } from '../api.js';
import {
  h,
  clear,
  icon,
  btn,
  pageHead,
  tabs,
  guard,
  toast,
  input,
  field,
  select,
  copy,
  bytes,
  pickFiles,
  pickFolder,
  kv,
  seg,
  toggle,
  iconBtn,
  dirName,
  pathJoin,
} from '../ui.js';
import { bgTab as o } from './bgremove.js';
let tab = 'convert';
export default {
  async mount(root, { params: params }) {
    const W = h('div'),
      J = tabs(
        [
          ['convert', 'Медиа-конвертер', 'film'],
          ['image', 'Изображения', 'image'],
          ['bg', 'Удаление фона', 'eraser'],
          ['hash', 'Хэш-суммы', 'fingerprint'],
          ['rename', 'Массовое переименование', 'text-cursor-input'],
          ['archive', 'Архивы', 'file-archive'],
          ['split', 'Разрезать / склеить', 'scissors'],
          ['text', 'Текст и кодирование', 'binary'],
        ],
        tab,
        (U) => {
          tab = U;
          F();
        }
      );
    clear(root, pageHead('wrench', 'Инструменты для работы с файлами', null, []), J, W);
    const z = (U, f, i = true) => {
      const dropHintElement = h(
        'div',
        {
          class: 'drop-hint',
        },
        icon('upload', 28),
        h('div', U),
        h(
          'div',
          {
            class: 'mt-s',
          },
          btn('Выбрать', {
            icon: 'folder-open',
            onClick: async () =>
              f(
                await pickFiles({
                  multi: i,
                })
              ),
          })
        )
      );
      dropHintElement.addEventListener('dragover', (event) => {
        event.preventDefault();
        event.stopPropagation();
        dropHintElement.classList.add('over');
      });
      dropHintElement.addEventListener('dragleave', () => dropHintElement.classList.remove('over'));
      dropHintElement.addEventListener('drop', (event) => {
        event.preventDefault();
        event.stopPropagation();
        dropHintElement.classList.remove('over');
        f([...event.dataTransfer.files].map((I) => window.omni.pathForFile(I)));
      });
      return dropHintElement;
    };
    function P(U) {
      const f = h('div', {
          class: 'col',
        }),
        i = input({
          placeholder: 'Вставьте ожидаемый хэш для проверки',
          cls: 'mono',
        }),
        s = async (M) => {
          for (const I of M) {
            const u = h(
              'div',
              {
                class: 'card',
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
                  'span',
                  {
                    class: 'ellipsis',
                  },
                  I
                )
              )
            );
            f.prepend(u);
            const q = await api
              .post('/tools/hash', {
                path: I,
              })
              .catch((error) => ({
                error: error.message,
              }));
            if (q.error) {
              clear(
                u,
                h(
                  'div',
                  {
                    class: 'banner warn',
                  },
                  icon('alert-triangle'),
                  I + ': ' + q.error
                )
              );
              continue;
            }
            const y = i.value.trim().toLowerCase(),
              H = (Q, K) =>
                h(
                  'div',
                  {
                    class: ['cp-row', y && K === y && 'match'],
                    onClick: () => copy(K),
                  },
                  h(
                    'span',
                    {
                      class: 'muted small',
                      style: {
                        width: '64px',
                      },
                    },
                    Q
                  ),
                  h(
                    'span',
                    {
                      class: 'mono small grow selectable',
                      style: {
                        overflowWrap: 'anywhere',
                      },
                    },
                    K
                  ),
                  y && K === y
                    ? h(
                        'span',
                        {
                          class: 'badge ok',
                        },
                        'совпадает'
                      )
                    : icon('copy', 14)
                ),
              c = y && [q.md5, q.sha1, q.sha256, q.sha512, q.crc32, q.xxh64].includes(y);
            clear(
              u,
              h(
                'div',
                {
                  class: 'row mb',
                },
                icon('file'),
                h(
                  'b',
                  {
                    class: 'ellipsis grow',
                  },
                  I.split(/[\\/]/).pop()
                ),
                h(
                  'span',
                  {
                    class: 'muted small',
                  },
                  bytes(q.size)
                ),
                y
                  ? h(
                      'span',
                      {
                        class: ['badge', c ? 'ok' : 'danger'],
                      },
                      c ? 'Хэш совпал' : 'Хэш НЕ совпал'
                    )
                  : null
              ),
              H('MD5', q.md5),
              H('SHA-1', q.sha1),
              H('SHA-256', q.sha256),
              H('SHA-512', q.sha512),
              H('CRC32', q.crc32),
              H('xxHash64', q.xxh64)
            );
          }
        };
      clear(
        W,
        h(
          'div',
          {
            class: 'col',
          },
          i,
          z('Перетащите файлы сюда — посчитаю MD5, SHA-1, SHA-256, SHA-512, CRC32 и xxHash64', s),
          f
        )
      );
      if (U) s([U]);
    }
    function n() {
      let U = [],
        f = [];
      const i = input({
          placeholder: 'Найти',
        }),
        s = input({
          placeholder: 'Заменить на',
        }),
        M = h('input', {
          type: 'checkbox',
        }),
        I = input({
          placeholder: 'Шаблон: {name}_{n} — пусто, чтобы не менять',
        }),
        u = input({
          type: 'number',
          value: 2,
          min: 0,
          max: 6,
          style: {
            width: '70px',
          },
        }),
        q = input({
          type: 'number',
          value: 1,
          style: {
            width: '80px',
          },
        }),
        y = select(
          [
            ['', 'Без изменений'],
            ['lower', 'строчные'],
            ['upper', 'ПРОПИСНЫЕ'],
            ['title', 'Каждое Слово'],
            ['lowerext', 'расширение строчными'],
          ],
          ''
        ),
        H = h('tbody'),
        c = async () => {
          if (!U.length) return clear(H);
          f = await api
            .post('/tools/rename/preview', {
              paths: U,
              find: i.value,
              replace: s.value,
              regex: M.checked,
              template: I.value,
              caseMode: y.value,
              start: +q.value,
              pad: +u.value,
            })
            .catch((error) => {
              toast('Ошибка', error.message, 'error');
              return [];
            });
          clear(
            H,
            f.map((Q) =>
              h(
                'tr',
                h(
                  'td',
                  {
                    class: 'small',
                  },
                  Q.oldName
                ),
                h('td', icon('arrow-right', 14)),
                h(
                  'td',
                  {
                    class: ['small', Q.oldName !== Q.newName && 'changed'],
                  },
                  Q.newName
                )
              )
            )
          );
        };
      for (const Q of [i, s, I, u, q]) Q.addEventListener('input', c);
      M.addEventListener('change', c);
      y.addEventListener('change', c);
      clear(
        W,
        h(
          'div',
          {
            class: 'grid c2',
          },
          h(
            'div',
            {
              class: 'card col',
            },
            z('Перетащите файлы для переименования', (r) => {
              U = [...new Set([...U, ...r])];
              c();
            }),
            h(
              'div',
              {
                class: 'grid c2',
              },
              i,
              s
            ),
            h(
              'label',
              {
                class: 'row small',
              },
              M,
              'Регулярное выражение'
            ),
            field(
              'Шаблон имени',
              I,
              'Переменные: {name} — имя, {n} — номер, {date} — дата изменения, {parent} — папка, {ext} — расширение'
            ),
            h(
              'div',
              {
                class: 'row',
              },
              field('Нумерация с', q),
              field('Цифр', u),
              h(
                'div',
                {
                  class: 'grow',
                },
                field('Регистр', y)
              )
            ),
            h(
              'div',
              {
                class: 'row',
              },
              btn('Переименовать', {
                icon: 'check',
                cls: 'primary',
                onClick: () =>
                  guard(async () => {
                    const K = await api.post(
                      '/tools/rename/apply',
                      f
                        .filter((Z) => Z.oldName !== Z.newName)
                        .map((Z) => ({
                          path: Z.path,
                          newName: Z.newName,
                        }))
                    );
                    toast(
                      'Готово',
                      'Переименовано: ' +
                        K.done +
                        (K.errors.length ? ', ошибок: ' + K.errors.length : ''),
                      K.errors.length ? 'warning' : 'success'
                    );
                    U = f.map((Z) => pathJoin(dirName(Z.path), Z.newName));
                    c();
                  }),
              }),
              btn('Очистить список', {
                cls: 'ghost',
                onClick: () => {
                  U = [];
                  c();
                },
              })
            )
          ),
          h(
            'div',
            {
              class: 'card',
              style: {
                maxHeight: '70vh',
                overflow: 'auto',
              },
            },
            h('h3', 'Предпросмотр'),
            h(
              'table',
              {
                class: 'table',
              },
              H
            )
          )
        )
      );
    }
    function S() {
      let U = [];
      const f = h('div', {
          class: 'list',
        }),
        i = input({
          value: 'Архив.zip',
        }),
        s = () =>
          clear(
            f,
            U.map((M, I) =>
              h(
                'div',
                {
                  class: 'item',
                },
                icon('file'),
                h(
                  'span',
                  {
                    class: 'ellipsis grow small',
                  },
                  M
                ),
                btn('', {
                  icon: 'x',
                  cls: 'sm ghost icon',
                  onClick: () => {
                    U.splice(I, 1);
                    s();
                  },
                })
              )
            )
          );
      clear(
        W,
        h(
          'div',
          {
            class: 'grid c2',
          },
          h(
            'div',
            {
              class: 'card col',
            },
            h('h3', 'Создать ZIP'),
            z('Файлы и папки для архива', (M) => {
              U.push(...M);
              s();
            }),
            f,
            h(
              'div',
              {
                class: 'row',
              },
              i,
              btn('Добавить папку', {
                icon: 'folder-plus',
                cls: 'ghost',
                onClick: async () => {
                  const M = await pickFolder();
                  M && (U.push(M), s());
                },
              }),
              btn('Создать', {
                icon: 'file-archive',
                cls: 'primary',
                onClick: async () => {
                  if (!U.length) return toast('Добавьте файлы', '', 'warning');
                  const M = await pickFolder('Куда сохранить архив');
                  if (M)
                    guard(async () => {
                      const I = await api.post('/tools/zip', {
                        paths: U,
                        dest: pathJoin(M, i.value),
                      });
                      toast('Архив создан', I.path, 'success', () =>
                        window.omni.invoke('shell:show', I.path)
                      );
                    });
                },
              })
            )
          ),
          h(
            'div',
            {
              class: 'card col',
            },
            h('h3', 'Распаковать ZIP'),
            z('Перетащите .zip — распакую в папку рядом', async (M) => {
              for (const I of M)
                await guard(async () => {
                  const u = await api.post('/tools/unzip', {
                    path: I,
                  });
                  toast('Распаковано', u.path, 'success', () =>
                    window.omni.invoke('shell:open', u.path)
                  );
                });
            }),
            h(
              'div',
              {
                class: 'muted small',
              },
              'Поддерживается формат ZIP (а также .jar, .nupkg, .docx — это тоже zip).'
            )
          )
        )
      );
    }
    function j() {
      const U = input({
        type: 'number',
        value: 100,
        min: 1,
        style: {
          width: '110px',
        },
      });
      clear(
        W,
        h(
          'div',
          {
            class: 'grid c2',
          },
          h(
            'div',
            {
              class: 'card col',
            },
            h('h3', 'Разрезать большой файл'),
            h(
              'div',
              {
                class: 'row',
              },
              'Размер части',
              U,
              'МБ'
            ),
            z(
              'Перетащите файл — рядом появятся части .001, .002…',
              async (i) => {
                for (const s of i)
                  await guard(async () => {
                    const M = await api.post('/tools/split', {
                      path: s,
                      partMb: +U.value,
                    });
                    toast('Готово', 'Частей: ' + M.parts.length, 'success');
                  });
              },
              false
            )
          ),
          h(
            'div',
            {
              class: 'card col',
            },
            h('h3', 'Склеить части'),
            z(
              'Перетащите первую часть (*.001)',
              async (i) => {
                await guard(async () => {
                  const s = await api.post('/tools/join', {
                    path: i[0],
                  });
                  toast('Склеено', s.path, 'success', () => window.omni.invoke('shell:show', s.path));
                });
              },
              false
            )
          )
        )
      );
    }
    function g() {
      const U = select(
          [
            ['png', 'PNG'],
            ['jpeg', 'JPEG'],
          ],
          'jpeg'
        ),
        f = input({
          type: 'number',
          placeholder: 'Ширина',
          style: {
            width: '110px',
          },
        }),
        i = input({
          type: 'number',
          placeholder: 'Высота',
          style: {
            width: '110px',
          },
        }),
        s = input({
          type: 'number',
          value: 85,
          min: 10,
          max: 100,
          style: {
            width: '90px',
          },
        }),
        M = h('div', {
          class: 'col',
        });
      clear(
        W,
        h(
          'div',
          {
            class: 'card col',
            style: {
              maxWidth: '760px',
            },
          },
          h(
            'div',
            {
              class: 'row wrap',
            },
            field('Формат', U),
            field('Ширина, px', f),
            field('Высота, px', i),
            field('Качество JPEG', s)
          ),
          h(
            'div',
            {
              class: 'muted small',
            },
            'Оставьте одно из измерений пустым — пропорции сохранятся. Поддерживаются PNG, JPEG, BMP, ICO.'
          ),
          h(
            'div',
            {
              class: 'small',
            },
            'Нужно убрать фон? ',
            h(
              'a',
              {
                href: '#',
                onClick: (event) => {
                  event.preventDefault();
                  tab = 'bg';
                  J.set('bg');
                  F();
                },
              },
              'Удаление фона →'
            )
          ),
          z('Перетащите изображения для конвертации и изменения размера', async (I) => {
            for (const u of I) {
              const q = await window.omni
                .invoke('image:convert', {
                  path: u,
                  format: U.value,
                  width: +f.value || null,
                  height: +i.value || null,
                  quality: +s.value,
                })
                .catch((error) => ({
                  error: error.message,
                }));
              M.prepend(
                h(
                  'div',
                  {
                    class: 'row small',
                  },
                  q.error ? icon('x-circle') : icon('check-circle-2'),
                  q.error
                    ? u + ': ' + q.error
                    : h(
                        'a',
                        {
                          href: '#',
                          onClick: (event) => {
                            event.preventDefault();
                            window.omni.invoke('shell:show', q.path);
                          },
                        },
                        q.path + ' — ' + q.width + '×' + q.height + ', ' + bytes(q.size)
                      )
                )
              );
            }
          }),
          M
        )
      );
    }
    function m() {
      const U = h('textarea', {
          class: 'input mono',
          rows: 10,
          placeholder: 'Исходный текст',
        }),
        f = h('textarea', {
          class: 'input mono',
          rows: 10,
          placeholder: 'Результат',
          readOnly: true,
        }),
        i = (u) => () => {
          try {
            f.value = u(U.value);
          } catch (error) {
            f.value = 'Ошибка: ' + error.message;
          }
        },
        s = (u) => btoa(String.fromCharCode(...new TextEncoder().encode(u))),
        M = (u) => new TextDecoder().decode(Uint8Array.from(atob(u.trim()), (q) => q.charCodeAt(0))),
        I = async (u) =>
          [...new Uint8Array(await crypto.subtle.digest('SHA-256', new TextEncoder().encode(u)))]
            .map((q) => q.toString(16).padStart(2, '0'))
            .join('');
      clear(
        W,
        h(
          'div',
          {
            class: 'grid c2',
          },
          h(
            'div',
            {
              class: 'card col',
            },
            U
          ),
          h(
            'div',
            {
              class: 'card col',
            },
            f,
            btn('Копировать', {
              cls: 'sm',
              icon: 'copy',
              onClick: () => copy(f.value),
            })
          )
        ),
        h(
          'div',
          {
            class: 'row wrap mt',
          },
          btn('Base64 ←', {
            onClick: i(s),
          }),
          btn('Base64 →', {
            onClick: i(M),
          }),
          btn('URL encode', {
            onClick: i(encodeURIComponent),
          }),
          btn('URL decode', {
            onClick: i(decodeURIComponent),
          }),
          btn('JSON формат', {
            onClick: i((u) => JSON.stringify(JSON.parse(u), null, 2)),
          }),
          btn('JSON в строку', {
            onClick: i((u) => JSON.stringify(JSON.parse(u))),
          }),
          btn('ВЕРХНИЙ', {
            onClick: i((u) => u.toUpperCase()),
          }),
          btn('нижний', {
            onClick: i((u) => u.toLowerCase()),
          }),
          btn('Убрать дубли строк', {
            onClick: i((u) => [...new Set(u.split(/\r?\n/))].join('\n')),
          }),
          btn('Сортировать строки', {
            onClick: i((u) =>
              u
                .split(/\r?\n/)
                .sort((left, right) => left.localeCompare(right, 'ru'))
                .join('\n')
            ),
          }),
          btn('SHA-256', {
            onClick: async () => (f.value = await I(U.value)),
          }),
          btn('UUID', {
            onClick: () =>
              (f.value = Array.from(
                {
                  length: 10,
                },
                () => crypto.randomUUID()
              ).join('\n')),
          }),
          btn('Статистика', {
            onClick: i(
              (u) =>
                'Символов: ' +
                u.length +
                '\nБез пробелов: ' +
                u.replace(/\s/g, '').length +
                '\nСлов: ' +
                (u.match(/\S+/g) || []).length +
                '\nСтрок: ' +
                u.split(/\r?\n/).length
            ),
          })
        )
      );
    }
    let x = null;
    async function X(U) {
      x && (x(), (x = null));
      clear(
        W,
        h(
          'div',
          {
            class: 'row',
            style: {
              padding: '40px',
              justifyContent: 'center',
              gap: '10px',
              alignItems: 'center',
            },
          },
          h('span', {
            class: 'spinner',
          }),
          'Проверка FFmpeg…'
        )
      );
      let f = await window.omni.invoke('media:status').catch(() => ({
        installed: false,
      }));
      const i = new Set(['mp3', 'wav', 'aac', 'm4a', 'flac', 'ogg', 'opus', 'wma']),
        s = new Set(['mp4', 'mkv', 'avi', 'mov', 'webm', 'flv', 'wmv', 'ts', 'm4v']);
      let M = [],
        I = false,
        u = 'mp3',
        q = '192k',
        y = 'original',
        H = '23',
        c = 'wave',
        Q = null,
        r = null;
      if (U && typeof U === 'string') {
        const Z = (U.split('.').pop() || '').toLowerCase();
        if (i.has(Z)) u = 'mp4';
        M.push({
          id: 'item_' + Date.now() + '_0',
          path: U,
          name: U.split(/[\\/]/).pop(),
          ext: Z,
          status: 'ready',
          percent: 0,
          speed: '',
          outPath: null,
          error: null,
        });
      }
      function K() {
        if (!f.installed) {
          clear(
            W,
            h(
              'div',
              {
                class: 'card col',
                style: {
                  maxWidth: '640px',
                  margin: '30px auto',
                  gap: '16px',
                  textAlign: 'center',
                  padding: '36px',
                },
              },
              icon('film', 48, 'text-accent'),
              h(
                'h2',
                {
                  style: {
                    margin: 0,
                  },
                },
                'Медиа-конвертер (FFmpeg)'
              ),
              h(
                'p',
                {
                  class: 'dim',
                  style: {
                    margin: 0,
                    lineHeight: '1.6',
                    fontSize: '14px',
                  },
                },
                'Для конвертации видео в аудио (например, MP4 в MP3), аудио в видео, смены форматов, извлечения звуковых дорожек и создания GIF требуется официальный движок FFmpeg.'
              ),
              h(
                'div',
                {
                  class: 'row',
                  style: {
                    justifyContent: 'center',
                    gap: '12px',
                    marginTop: '10px',
                  },
                },
                btn('Скачать и установить FFmpeg', {
                  icon: 'download',
                  cls: 'primary',
                  onClick: () =>
                    guard(async () => {
                      toast('Установка FFmpeg начата…');
                      await api.post('/tools/install', {
                        ids: ['ffmpeg'],
                      });
                      const p3 = setInterval(async () => {
                        const p4 = await window.omni.invoke('media:status').catch(() => ({
                          installed: false,
                        }));
                        p4.installed &&
                          (clearInterval(p3),
                          (f = p4),
                          toast('FFmpeg успешно установлен!', '', 'success'),
                          K());
                      }, 2000);
                    }),
                }),
                btn('Проверить снова', {
                  icon: 'refresh-cw',
                  cls: 'secondary',
                  onClick: async () => {
                    f = await window.omni.invoke('media:status').catch(() => ({
                      installed: false,
                    }));
                    if (f.installed) toast('FFmpeg обнаружен!', '', 'success');
                    else toast('FFmpeg пока не найден на ПК', '', 'warning');
                    K();
                  },
                })
              )
            )
          );
          return;
        }
        const Y = select(
          [
            ['mp3', 'MP3 — аудио (универсальный формат)'],
            ['wav', 'WAV — аудио (без сжатия)'],
            ['aac', 'AAC / M4A — аудио (высокое качество)'],
            ['flac', 'FLAC — аудио (lossless)'],
            ['ogg', 'OGG — аудио (Vorbis)'],
            ['mp4', 'MP4 — видео (H.264 / AAC)'],
            ['webm', 'WebM — видео (для веба)'],
            ['mkv', 'MKV — видео (контейнер)'],
            ['gif', 'GIF — анимированное изображение'],
            ['copy', 'Быстрое извлечение звука (без перекодирования)'],
          ],
          u
        );
        Y.addEventListener('change', () => {
          u = Y.value;
          N();
        });
        const G = select(
          [
            ['320k', '320 kbps (Максимальное / Студийное)'],
            ['256k', '256 kbps (Очень высокое)'],
            ['192k', '192 kbps (Оптимальное — рекомендовано)'],
            ['128k', '128 kbps (Компактный размер)'],
          ],
          q
        );
        G.addEventListener('change', () => {
          q = G.value;
        });
        const A = select(
          [
            ['original', 'Исходное разрешение'],
            ['1080p', '1080p Full HD (1920×1080)'],
            ['720p', '720p HD (1280×720)'],
            ['480p', '480p SD (854×480)'],
          ],
          y
        );
        A.addEventListener('change', () => {
          y = A.value;
        });
        const v = select(
          [
            ['18', 'Высокое качество (CRF 18)'],
            ['23', 'Стандартное качество (CRF 23)'],
            ['28', 'Экономия места (CRF 28)'],
          ],
          H
        );
        v.addEventListener('change', () => {
          H = v.value;
        });
        const V = select(
            [
              ['wave', 'Анимированная звуковая волна (Waveform)'],
              ['black', 'Тёмный стильный фон'],
              ['custom', 'Своя картинка / обложка'],
            ],
            c
          ),
          a = h(
            'div',
            {
              class: 'row',
              style: {
                gap: '8px',
                alignItems: 'center',
              },
            },
            btn('Выбрать картинку', {
              icon: 'image',
              cls: 'sm secondary',
              onClick: async () => {
                const p3 = await pickFiles({
                  multi: false,
                });
                p3 && p3[0] && ((Q = p3[0]), K());
              },
            }),
            h(
              'span',
              {
                class: 'small dim ellipsis grow',
              },
              Q ? Q.split(/[\\/]/).pop() : 'Обложка не выбрана'
            )
          );
        V.addEventListener('change', () => {
          c = V.value;
          N();
        });
        const d = field('Качество звука / битрейт', G),
          C = field('Разрешение видео', A),
          L = field('Качество видео (CRF)', v),
          w = field('Режим видео из аудио (MP3 → MP4)', V),
          R = field('Фоновое изображение', a);
        function N() {
          const p3 = ['mp3', 'wav', 'aac', 'flac', 'ogg', 'opus'].includes(u),
            p4 = ['mp4', 'webm', 'mkv', 'avi', 'mov'].includes(u);
          d.style.display = (p3 && u !== 'wav' && u !== 'flac') || p4 ? '' : 'none';
          C.style.display = p4 ? '' : 'none';
          L.style.display = p4 ? '' : 'none';
          w.style.display = p4 ? '' : 'none';
          R.style.display = p4 && c === 'custom' ? '' : 'none';
        }
        N();
        const k = h('div', {
          class: 'col',
          style: {
            gap: '10px',
          },
        });
        function B() {
          if (!M.length) {
            clear(
              k,
              h(
                'div',
                {
                  class: 'card card-sub dim text-center py',
                  style: {
                    borderStyle: 'dashed',
                  },
                },
                h(
                  'div',
                  {
                    style: {
                      marginBottom: '8px',
                    },
                  },
                  icon('file-video', 28, 'text-accent')
                ),
                h(
                  'b',
                  {
                    style: {
                      display: 'block',
                      color: 'var(--fg)',
                      marginBottom: '4px',
                    },
                  },
                  'Очередь файлов пуста'
                ),
                h(
                  'div',
                  {
                    class: 'small',
                  },
                  'Перетащите сюда видео или аудио файлы (MP4, MP3, WAV, MKV, WebM, MOV, FLAC…).'
                )
              )
            );
            return;
          }
          clear(
            k,
            M.map((p3, p4) => {
              const p5 = i.has(p3.ext),
                p6 = p3.status === 'done',
                p7 = p3.status === 'converting',
                p8 = p3.status === 'error';
              return h(
                'div',
                {
                  class: 'card card-sub',
                  style: {
                    padding: '12px 16px',
                  },
                },
                h(
                  'div',
                  {
                    class: 'row',
                    style: {
                      justifyContent: 'space-between',
                      alignItems: 'center',
                    },
                  },
                  h(
                    'div',
                    {
                      class: 'row',
                      style: {
                        gap: '12px',
                        alignItems: 'center',
                        minWidth: 0,
                        flex: 1,
                      },
                    },
                    icon(
                      p5 ? 'music' : 'film',
                      22,
                      p6 ? 'text-ok' : p7 ? 'text-accent spin' : 'text-accent'
                    ),
                    h(
                      'div',
                      {
                        class: 'col',
                        style: {
                          minWidth: 0,
                          flex: 1,
                        },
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
                        h(
                          'b',
                          {
                            class: 'ellipsis',
                          },
                          p3.name
                        ),
                        h(
                          'span',
                          {
                            class: 'badge',
                          },
                          '.' + p3.ext
                        ),
                        icon('arrow-right', 14, 'dim'),
                        h(
                          'span',
                          {
                            class: 'badge ok',
                          },
                          '.' + (p3.targetFormat || u)
                        )
                      ),
                      h(
                        'div',
                        {
                          class: 'dim small',
                          style: {
                            marginTop: '2px',
                          },
                        },
                        p7
                          ? 'Конвертация… ' + p3.percent + '% ' + (p3.speed ? '· ' + p3.speed : '')
                          : p6
                            ? 'Готово · ' +
                              (p3.outPath ? p3.outPath.split(/[\\/]/).pop() : '') +
                              ' (' +
                              bytes(p3.outSize || 0) +
                              ')'
                            : p8
                              ? 'Ошибка: ' + p3.error
                              : 'Готов к конвертации'
                      )
                    )
                  ),
                  h(
                    'div',
                    {
                      class: 'row',
                      style: {
                        gap: '6px',
                      },
                    },
                    p6
                      ? btn('Открыть', {
                          icon: 'play',
                          cls: 'sm secondary',
                          onClick: () => window.omni.invoke('shell:open', p3.outPath),
                        })
                      : null,
                    p6
                      ? btn('В папке', {
                          icon: 'folder',
                          cls: 'sm secondary',
                          onClick: () => window.omni.invoke('shell:show', p3.outPath),
                        })
                      : null,
                    !p7
                      ? btn('', {
                          icon: 'trash-2',
                          cls: 'icon sm ghost danger',
                          title: 'Удалить из очереди',
                          onClick: () => {
                            M.splice(p4, 1);
                            B();
                          },
                        })
                      : null
                  )
                ),
                p7
                  ? h(
                      'div',
                      {
                        class: 'progress mt-xs',
                        style: {
                          marginTop: '8px',
                        },
                      },
                      h('i', {
                        style: {
                          width: (p3.percent || 0) + '%',
                        },
                      })
                    )
                  : null
              );
            })
          );
        }
        B();
        const e = btn('Конвертировать всё', {
            icon: 'play',
            cls: 'primary',
            disabled: I || M.length === 0,
            onClick: () => p0(),
          }),
          b = btn('Остановить', {
            icon: 'square',
            cls: 'danger',
            disabled: !I,
            onClick: () => {
              window.omni.invoke('media:cancel');
              I = false;
              toast('Конвертация остановлена', '', 'warning');
              K();
            },
          }),
          T = btn('Очистить список', {
            icon: 'trash-2',
            cls: 'ghost',
            disabled: I || M.length === 0,
            onClick: () => {
              M = [];
              B();
            },
          }),
          O = h(
            'div',
            {
              class: 'row',
              style: {
                gap: '10px',
                alignItems: 'center',
              },
            },
            btn(r ? 'Папка: ' + r.split(/[\\/]/).pop() : 'Рядом с исходным файлом', {
              icon: 'folder',
              cls: 'secondary sm',
              onClick: async () => {
                const p3 = await pickFolder('Выберите папку для сохранения готовых файлов');
                p3 && ((r = p3), K());
              },
            }),
            r
              ? btn('', {
                  icon: 'x',
                  cls: 'icon sm ghost',
                  title: 'Сбросить (сохранять рядом)',
                  onClick: () => {
                    r = null;
                    K();
                  },
                })
              : null
          );
        async function p0() {
          if (!M.length) return;
          I = true;
          K();
          for (let p3 = 0; p3 < M.length; p3++) {
            const p4 = M[p3];
            if (p4.status === 'done') continue;
            p4.status = 'converting';
            p4.percent = 0;
            p4.targetFormat = p4.targetFormat || u;
            B();
            try {
              const p5 = await window.omni.invoke('media:convert', {
                id: p4.id,
                src: p4.path,
                destDir: r,
                targetFormat: p4.targetFormat,
                bitrate: q,
                resolution: y,
                quality: H,
                mode: u === 'copy' ? 'copy' : 'auto',
                coverImage: c === 'custom' ? Q : null,
                visualizer: c === 'wave',
              });
              p4.status = 'done';
              p4.percent = 100;
              p4.outPath = p5.path;
              p4.outSize = p5.size;
              toast('Файл сконвертирован', p5.name, 'success');
            } catch (p6) {
              p4.status = 'error';
              p4.error = p6.message;
              toast('Ошибка конвертации', p6.message, 'error');
            }
            B();
          }
          I = false;
          K();
        }
        const p1 = (p3) => {
            for (const p4 of p3) {
              if (!p4 || M.some((p6) => p6.path === p4)) continue;
              const p5 = (p4.split('.').pop() || '').toLowerCase();
              if (M.length === 0) {
                if (s.has(p5)) u = 'mp3';
                else {
                  if (i.has(p5)) u = 'mp4';
                }
              }
              M.push({
                id: 'item_' + Date.now() + '_' + Math.random().toString(36).slice(2, 6),
                path: p4,
                name: p4.split(/[\\/]/).pop(),
                ext: p5,
                status: 'ready',
                percent: 0,
                speed: '',
                outPath: null,
                error: null,
              });
            }
            K();
          },
          p2 = z(
            'Перетащите видео или аудио файлы сюда (MP4, MP3, WAV, MKV, WebM, FLAC, AVI, MOV, OGG, GIF…)',
            p1,
            true
          );
        clear(
          W,
          h(
            'div',
            {
              class: 'grid c2',
              style: {
                gap: '16px',
              },
            },
            h(
              'div',
              {
                class: 'card col',
                style: {
                  gap: '14px',
                },
              },
              h(
                'div',
                {
                  class: 'row',
                  style: {
                    justifyContent: 'space-between',
                    alignItems: 'center',
                  },
                },
                h(
                  'b',
                  {
                    style: {
                      fontSize: '16px',
                    },
                  },
                  'Параметры конвертации'
                ),
                h(
                  'span',
                  {
                    class: 'badge ok',
                  },
                  'FFmpeg готов'
                )
              ),
              field('Целевой формат', Y),
              d,
              C,
              L,
              w,
              R,
              field('Папка сохранения', O),
              h(
                'div',
                {
                  class: 'row',
                  style: {
                    gap: '8px',
                    marginTop: '10px',
                  },
                },
                e,
                b,
                T
              )
            ),
            h(
              'div',
              {
                class: 'col',
                style: {
                  gap: '12px',
                },
              },
              p2,
              h(
                'div',
                {
                  class: 'row',
                  style: {
                    justifyContent: 'space-between',
                    alignItems: 'center',
                  },
                },
                h('b', 'Очередь файлов:'),
                h(
                  'span',
                  {
                    class: 'dim small',
                  },
                  M.length ? M.length + ' в очереди' : ''
                )
              ),
              k
            )
          )
        );
      }
      x = window.omni.on(
        'media:progress',
        ({ id: Y, percent: percent, speed: speed, status: status, outPath: outPath, size: size }) => {
          const d = M.find((C) => C.id === Y);
          if (d) {
            d.percent = percent;
            if (speed) d.speed = speed;
            status === 'done' && ((d.status = 'done'), (d.outPath = outPath), (d.outSize = size));
            const cardSubElements = W.querySelectorAll('.card-sub'),
              L = M.indexOf(d);
            if (cardSubElements[L]) {
              const progressElement = cardSubElements[L].querySelector('.progress > i');
              if (progressElement) progressElement.style.width = percent + '%';
              const smallElement = cardSubElements[L].querySelector('.dim.small');
              smallElement &&
                (smallElement.textContent =
                  status === 'done'
                    ? 'Готово · ' + bytes(size || 0)
                    : 'Конвертация… ' + percent + '% ' + (speed ? '· ' + speed : ''));
            }
          }
        }
      );
      K();
    }
    const F = (U) => {
      if (tab === 'convert') X(U);
      else {
        if (tab === 'hash') P(U);
        else {
          if (tab === 'rename') n();
          else {
            if (tab === 'archive') S();
            else {
              if (tab === 'split') j();
              else {
                if (tab === 'image') g();
                else {
                  if (tab === 'bg') o(W, U);
                  else m();
                }
              }
            }
          }
        }
      }
    };
    this.open = (U) => {
      U?.tool && ((tab = U.tool), J.set(tab), F(U.path));
    };
    F();
  },
  show(params) {
    this.open?.(params);
  },
};
