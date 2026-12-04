let backendUrl = 'http://127.0.0.1:48080',
  backendToken = '',
  currentSpeed = 10,
  currentPrecision = false,
  isUpdating = false;
const valBadge = document.getElementById('valBadge'),
  sensSlider = document.getElementById('sensSlider'),
  btnMinus = document.getElementById('btnMinus'),
  btnPlus = document.getElementById('btnPlus'),
  btnClose = document.getElementById('btnClose'),
  precisionToggle = document.getElementById('precisionToggle'),
  precisionLabel = document.getElementById('precisionLabel'),
  chips = document.querySelectorAll('.chip');
window.lucide && window.lucide.createIcons();
async function init() {
  try {
    const o = await window.omni.invoke('backend:info');
    o && ((backendUrl = o.url), (backendToken = o.token));
  } catch (error) {
    console.error('Failed to get backend info:', error);
  }
  await fetchState();
  setupWebSocket();
}
async function apiRequest(o, l = 'GET', D = null) {
  try {
    const response = await fetch(backendUrl + '/api' + o, {
      method: l,
      headers: {
        'Content-Type': 'application/json',
        'X-Omni-Token': backendToken,
      },
      body: D ? JSON.stringify(D) : null,
    });
    return await response.json();
  } catch (error) {
    console.error('API request error:', o, error);
    return null;
  }
}
async function fetchState() {
  const o = await apiRequest('/mouse');
  o && typeof o.speed === 'number' && applyState(o);
}
function applyState(o) {
  currentSpeed = o.speed;
  currentPrecision = !!o.precision;
  sensSlider.value = String(currentSpeed);
  valBadge.textContent = currentSpeed + ' / 20';
  chips.forEach((element) => {
    const D = Number(element.dataset.speed);
    element.classList.toggle('active', D === currentSpeed);
  });
  precisionToggle.classList.toggle('on', currentPrecision);
  precisionLabel.textContent = 'Точность: ' + (currentPrecision ? 'Вкл' : 'Выкл');
}
async function setSpeed(o) {
  o = Math.max(1, Math.min(20, Math.round(o)));
  if (o === currentSpeed) return;
  currentSpeed = o;
  valBadge.textContent = currentSpeed + ' / 20';
  sensSlider.value = String(currentSpeed);
  chips.forEach((element) => {
    const D = Number(element.dataset.speed);
    element.classList.toggle('active', D === currentSpeed);
  });
  await apiRequest('/mouse/speed', 'POST', {
    speed: currentSpeed,
  });
}
async function togglePrecision() {
  const o = !currentPrecision;
  currentPrecision = o;
  precisionToggle.classList.toggle('on', currentPrecision);
  precisionLabel.textContent = 'Точность: ' + (currentPrecision ? 'Вкл' : 'Выкл');
  await apiRequest('/mouse/precision', 'POST', {
    enabled: o,
  });
}
function setupWebSocket() {
  if (!backendUrl) return;
  try {
    const o = backendUrl.replace('http', 'ws') + '/ws?token=' + backendToken,
      socket = new WebSocket(o);
    socket.onmessage = (D) => {
      try {
        const parsed = JSON.parse(D.data);
        parsed.type === 'mouse.changed' && parsed.data && applyState(parsed.data);
      } catch {}
    };
    socket.onclose = () => setTimeout(setupWebSocket, 2000);
  } catch {}
}
let sliderTimeout = null;
sensSlider.addEventListener('input', (event) => {
  const l = Number(event.target.value);
  currentSpeed = l;
  valBadge.textContent = l + ' / 20';
  chips.forEach((element) => {
    const W = Number(element.dataset.speed);
    element.classList.toggle('active', W === currentSpeed);
  });
  clearTimeout(sliderTimeout);
  sliderTimeout = setTimeout(() => {
    apiRequest('/mouse/speed', 'POST', {
      speed: l,
    });
  }, 15);
});
btnMinus.addEventListener('click', () => setSpeed(currentSpeed - 1));
btnPlus.addEventListener('click', () => setSpeed(currentSpeed + 1));
chips.forEach((o) => {
  o.addEventListener('click', () => {
    const l = Number(o.dataset.speed);
    if (l) setSpeed(l);
  });
});
precisionToggle.addEventListener('click', togglePrecision);
btnClose.addEventListener('click', () => {
  window.omni.invoke('mouse:hide-hud');
});
window.addEventListener('keydown', (event) => {
  if (event.key === 'Escape') window.omni.invoke('mouse:hide-hud');
  else {
    if (event.key === 'ArrowLeft' || event.key === 'ArrowDown') setSpeed(currentSpeed - 1);
    else (event.key === 'ArrowRight' || event.key === 'ArrowUp') && setSpeed(currentSpeed + 1);
  }
});
init();
