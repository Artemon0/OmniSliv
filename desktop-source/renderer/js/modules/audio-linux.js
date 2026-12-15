import { api } from '../api.js';
import { h, clear, field, btn, select, guard, pickFiles, toast } from '../ui.js';

export function linuxAudio(speech, pad) {
  const text = h('textarea', { class: 'input', maxLength: 2000, rows: 5,
    style: { minHeight: '120px', resize: 'vertical' }, placeholder: 'Введите текст для озвучки…' });
  const language = select([['ru', 'Русский'], ['uk', 'Українська'], ['en', 'English'],
    ['de', 'Deutsch'], ['fr', 'Français'], ['pl', 'Polski'], ['es', 'Español'], ['it', 'Italiano']],
    localStorage.getItem('speech-lang') || 'ru', value => localStorage.setItem('speech-lang', value));
  const rate = select(['0.5', '0.75', '1', '1.25', '1.5', '2'].map(n => [n, n + '×']), '1');
  const player = h('audio', { controls: true, style: { width: '100%' } });
  const save = h('a', { class: 'btn', download: 'OmniSliv.wav', style: { display: 'none' } }, 'Скачать WAV');
  let url, task;
  const render = btn('Озвучить', { icon: 'play', cls: 'primary', onClick: () => guard(async () => {
    if (!text.value.trim()) return text.focus();
    task = new AbortController();
    render.disabled = true;
    player.pause();
    try {
      const backend = await window.omni.invoke('backend:info');
      const res = await fetch(backend.url + '/api/tts/local', {
        method: 'POST', signal: task.signal,
        headers: { 'Content-Type': 'application/json', 'X-Omni-Token': backend.token },
        body: JSON.stringify({ text: text.value, lang: language.value, rate: Number(rate.value) }),
      });
      if (!res.ok) throw new Error((await res.json()).error || 'Не удалось озвучить текст');
      const blob = await res.blob();
      if (task.signal.aborted) return;
      if (url) URL.revokeObjectURL(url);
      url = URL.createObjectURL(blob);
      save.href = player.src = url;
      save.style.display = '';
      await player.play();
    } catch (error) {
      if (!task.signal.aborted) throw error;
    } finally {
      task = null;
      render.disabled = false;
    }
  }) });
  clear(speech, h('div', { class: 'card col' },
    h('h3', 'Озвучка текста'), field('Текст', text, 'До 2000 символов. Озвучка работает без интернета через espeak-ng.'),
    h('div', { class: 'row wrap' }, field('Язык', language), field('Скорость', rate)),
    h('div', { class: 'row wrap' }, render, save), player));

  const key = 'linux-soundpad-files';
  const clips = new Map();
  const grid = h('div', { style: { display: 'grid', gap: '10px', gridTemplateColumns: 'repeat(auto-fill,minmax(220px,1fr))' } });
  const volume = h('input', { type: 'range', min: 0, max: 1, step: 0.01, value: 0.8,
    onInput: () => { for (const audio of clips.values()) audio.volume = Number(volume.value); } });
  function stop() {
    for (const audio of clips.values()) { audio.pause(); audio.currentTime = 0; }
  }
  function refresh() {
    clear(grid);
    for (const [path, audio] of clips) {
      const name = path.split('/').pop();
      const play = btn(name, { icon: 'play', title: path, onClick: () => guard(async () => {
        if (!audio.src || audio.error) audio.src = api.url('/audiobooks/stream?path=' + encodeURIComponent(path));
        audio.volume = Number(volume.value);
        audio.currentTime = 0;
        try { await audio.play(); }
        catch { throw new Error('Не удалось воспроизвести ' + name + '. Проверьте путь и формат файла.'); }
      }) });
      play.style.cssText = 'min-width:0;overflow:hidden;flex:1';
      audio.onplay = () => play.classList.add('primary');
      audio.onpause = () => play.classList.remove('primary');
      grid.append(h('div', { class: 'row' }, play, btn('', { icon: 'x', title: 'Убрать с панели', onClick: () => {
        audio.pause();
        clips.delete(path);
        refresh();
      } })));
    }
    if (!clips.size) grid.append(h('span', { class: 'muted' }, 'Добавьте звуки с компьютера.'));
    localStorage.setItem(key, JSON.stringify([...clips.keys()]));
  }
  function add(paths) {
    for (const path of paths) {
      if (clips.size >= 48) { toast('На панели помещается 48 звуков'); break; }
      if (typeof path === 'string' && !clips.has(path)) clips.set(path, new Audio());
    }
    refresh();
  }
  const choose = btn('Добавить звуки', { icon: 'plus', cls: 'primary', onClick: () => guard(async () => {
    add(await pickFiles({ multi: true, filters: [{ name: 'Аудио', extensions: ['mp3', 'wav', 'ogg', 'flac', 'opus', 'm4a'] }] }));
  }) });
  clear(pad, h('div', { class: 'card col' }, h('h3', 'Саундпад'),
    h('div', { class: 'muted' }, 'Звук идёт на устройство вывода. Микрофон остаётся без изменений.'),
    h('div', { class: 'row wrap' }, choose, btn('Остановить всё', { icon: 'square', onClick: stop }), field('Громкость', volume)), grid));
  try { add(JSON.parse(localStorage.getItem(key) || '[]')); } catch { refresh(); }
  return { pause() { task?.abort(); player.pause(); }, stop };
}
