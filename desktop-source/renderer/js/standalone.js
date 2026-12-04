import { initApi, api, settings } from './api.js';
import { initStreamer } from './streamer.js';
import { initTheme } from './theme.js';
import { byId, supported } from './registry.js';
const params = new URLSearchParams(window.location.search),
  moduleId = params.get('module') || 'calculator',
  stApp = document.getElementById('stApp'),
  stBody = document.getElementById('stBody'),
  stTitleText = document.getElementById('stTitleText'),
  stIcon = document.getElementById('stIcon'),
  btnPin = document.getElementById('btnPin'),
  pinText = document.getElementById('pinText');
let isPinned = false;
if (stApp) stApp.dataset.module = moduleId;
const meta = byId[moduleId] || {
  id: moduleId,
  title: moduleId.charAt(0).toUpperCase() + moduleId.slice(1),
  icon: 'layout-grid',
  full: false,
};
meta.full && stApp && stApp.classList.add('is-full');
document.title = meta.title + ' — OmniDesk';
if (stTitleText) stTitleText.textContent = meta.title;
if (stIcon) stIcon.setAttribute('data-lucide', meta.icon || 'layout-grid');
btnPin?.addEventListener('click', async () => {
  isPinned = !isPinned;
  btnPin.classList.toggle('active', isPinned);
  btnPin.title = isPinned ? 'Открепить окно (поверх всех окон)' : 'Закрепить поверх всех окон';
  if (pinText) pinText.textContent = isPinned ? 'Закреплено' : 'Закрепить';
  try {
    await window.omni.invoke('window:setOnTop', isPinned);
  } catch (error) {
    console.error('Failed to toggle always on top:', error);
  }
});
async function init() {
  await initApi();
  await settings.load().catch(() => {});
  initStreamer({
    badge: false,
  });
  initTheme('other');
  const o = {
    navigate: (l, D = {}) => {
      if (l === moduleId) return;
      window.omni.invoke('standalone:open', l);
    },
    params: Object.fromEntries(params.entries()),
    meta: meta,
  };
  if (!supported(meta)) {
    const l = document.createElement('div');
    l.className = 'empty';
    const D = document.createElement('b');
    D.textContent = '«' + meta.title + '» пока работает только в Windows';
    const W = document.createElement('div');
    W.className = 'muted';
    W.textContent = meta.osNote || '';
    l.append(D, W);
    stBody.replaceChildren(l);
    return;
  }
  try {
    const J = await import('./modules/' + moduleId + '.js');
    if (J.default && typeof J.default.mount === 'function') await J.default.mount(stBody, o);
    else throw new Error('Модуль "' + moduleId + '" не экспортирует метод mount()');
  } catch (error) {
    console.error('Failed to mount standalone module ' + moduleId + ':', error);
    stBody.innerHTML =
      '\n      <div class="card" style="margin: 20px; border-color: var(--danger); color: var(--text);">\n        <h3 style="color: var(--danger); margin-top: 0;">Ошибка загрузки модуля</h3>\n        <p class="muted">' +
      error.message +
      '</p>\n        <pre class="mono small" style="background: var(--input); padding: 8px; border-radius: 6px; overflow: auto;">' +
      (error.stack || '') +
      '</pre>\n      </div>\n    ';
  }
  window.lucide && window.lucide.createIcons();
}
init();
