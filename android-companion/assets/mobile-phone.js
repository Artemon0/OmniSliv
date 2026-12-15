import { h, clear, btn, bytes, toast } from './ui.js';

function picker(title, media) {
  return {
    title,
    mount(root) {
      const input = document.createElement('input');
      input.type = 'file';
      input.multiple = true;
      input.hidden = true;
      if (media) input.accept = 'image/*,video/*';
      const list = h('div', { class: 'col', style: { gap: '12px' } });
      const status = h('div', { class: 'small muted' }, 'Доступ только к выбранным файлам');
      const choose = btn(media ? 'Выбрать фото и видео' : 'Выбрать файлы', {
        icon: media ? 'images' : 'folder-open', onClick: () => input.click(),
      });
      let pending = [];
      const urls = [];
      function release() {
        urls.splice(0).forEach(url => URL.revokeObjectURL(url));
      }
      function draw() {
        release();
        clear(list);
        send.disabled = !pending.length;
        status.textContent = pending.length
          ? 'Выбрано ' + pending.length + ' · ' + bytes(pending.reduce((sum, file) => sum + file.size, 0))
          : 'Доступ только к выбранным файлам';
        pending.forEach(file => {
          const row = h('div', { class: 'card col', style: { gap: '8px', overflowWrap: 'anywhere' } },
            h('b', file.name), h('span', { class: 'small muted' }, bytes(file.size)));
          if (/^(image|video)\//.test(file.type)) {
            const preview = document.createElement(file.type.startsWith('image/') ? 'img' : 'video');
            preview.controls = true;
            preview.loading = 'lazy';
            preview.preload = 'metadata';
            preview.style.cssText = 'width:100%;max-height:40vh;object-fit:contain;border-radius:12px';
            preview.src = URL.createObjectURL(file);
            urls.push(preview.src);
            row.prepend(preview);
          }
          list.append(row);
        });
      }
      input.onchange = () => {
        pending = [...input.files];
        input.value = '';
        draw();
      };
      const send = btn('Отправить на ПК', {
        cls: 'primary', icon: 'send',
        onClick: async () => {
          choose.disabled = send.disabled = true;
          const total = pending.length;
          try {
            while (pending.length) {
              const file = pending[0];
              status.textContent = 'Отправка ' + (total - pending.length + 1) + ' из ' + total + ' · ' + file.name;
              const response = await fetch('/link/upload?name=' + encodeURIComponent(file.name), {
                method: 'POST', headers: { 'Content-Type': 'application/octet-stream' }, body: file,
              });
              if (!response.ok || !(await response.json()).ok) throw new Error(file.name);
              pending.shift();
            }
            toast('Отправлено на ПК · ' + total, 'Загрузки → OmniDesk → С телефона', 'success');
          } catch {
            toast('Передача прервана', 'Осталось файлов: ' + pending.length + '. Проверьте связь и повторите.', 'error');
          } finally {
            choose.disabled = false;
            draw();
          }
        },
      });
      clear(root, h('div', { class: 'm-page' }, h('div', { class: 'card col', style: { gap: '12px' } },
        input, choose, send, status), list));
      draw();
      return release;
    },
  };
}
export const gallery = picker('Галерея', true);
export const files = picker('Файлы телефона', false);
