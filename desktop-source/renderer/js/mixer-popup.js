import { initApi, api, settings } from './api.js';
import { h, clear, icon, iconBtn } from './ui.js';
import { mixerView } from './audio-mixer.js';
await initApi();
await settings.load().catch(() => {});
const applyTheme = () => {
  const theme = settings.get().theme;
  document.documentElement.dataset.theme =
    theme === 'system'
      ? matchMedia('(prefers-color-scheme: dark)').matches
        ? 'dark'
        : 'light'
      : theme || 'dark';
  if (settings.get().accent)
    document.documentElement.style.setProperty('--accent', settings.get().accent);
};
applyTheme();
settings.onChange(applyTheme);
const voice = h('span', {
  class: 'badge',
});
async function drawVoice() {
  const o = await api.get('/audio/voice').catch(() => null);
  voice.textContent = o?.running ? '🎙 голос: ' + o.latency + ' мс' : 'голос выкл.';
  voice.className = 'badge ' + (o?.running ? 'ok' : '');
}
api.on('audio.voice', drawVoice);
clear(
  document.getElementById('head'),
  h('h3', icon('sliders-vertical'), 'Быстрый микшер'),
  voice,
  iconBtn('square', 'Остановить звуки саундпада', () => api.post('/audio/sounds/stop', {})),
  iconBtn('external-link', 'Открыть Аудио-студию', () => {
    window.omni.invoke('main:show', 'audio', {
      tab: 'mixer',
    });
    window.omni.invoke('mixer:hide');
  }),
  iconBtn('x', 'Закрыть', () => window.omni.invoke('mixer:hide'))
);
const view = mixerView(document.getElementById('body'), {
    compact: true,
  }),
  sync = () => {
    if (document.visibilityState === 'visible') (view.show(), drawVoice());
    else view.hide();
  };
document.addEventListener('visibilitychange', sync);
window.addEventListener('focus', () => {
  view.show();
  drawVoice();
});
window.addEventListener('keydown', (event) => {
  if (event.key === 'Escape') window.omni.invoke('mixer:hide');
});
sync();
