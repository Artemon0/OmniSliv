let backendInfo = null,
  eventSocket = null;
const eventListeners = new Map();
let resolveReady;
const ready = new Promise((resolve) => {
  resolveReady = resolve;
});
export async function initApi() {
  backendInfo = await window.omni.invoke('backend:info');
  connect();
  window.omni.on('backend:changed', async () => {
    backendInfo = await window.omni.invoke('backend:info');
    try {
      eventSocket?.close();
    } catch {}
  });
  resolveReady();
}
function connect() {
  eventSocket = new WebSocket(backendInfo.url.replace('http', 'ws') + '/ws?token=' + backendInfo.token);
  eventSocket.onmessage = (event) => {
    let message;
    try {
      message = JSON.parse(event.data);
    } catch {
      return;
    }
    for (const listener of eventListeners.get(message.type) || []) safe(listener, message.data, message);
    for (const listener of eventListeners.get('*') || []) safe(listener, message.data, message);
  };
  eventSocket.onopen = () => {
    for (const listener of eventListeners.get('$connected') || []) safe(listener);
  };
  eventSocket.onclose = () => setTimeout(connect, 1200);
  eventSocket.onerror = () => {};
}
function safe(listener, ...args) {
  try {
    listener(...args);
  } catch (error) {
    console.error(error);
  }
}
async function request(method, route, body, { signal } = {}) {
  await ready;
  const response = await fetch(backendInfo.url + '/api' + route, {
      method,
      headers: {
        'X-Omni-Token': backendInfo.token,
        ...(body !== undefined
          ? {
              'Content-Type': 'application/json',
            }
          : {}),
      },
      body: body !== undefined ? JSON.stringify(body) : undefined,
      signal,
    }),
    responseText = await response.text();
  let payload = null;
  try {
    payload = responseText ? JSON.parse(responseText) : null;
  } catch {
    payload = responseText;
  }
  if (!response.ok) throw new Error(payload?.error || 'Ошибка ' + response.status);
  return payload;
}
export const qs = (params) =>
  Object.entries(params)
    .filter(([, value]) => value !== undefined && value !== null && value !== '')
    .map(([key, value]) => encodeURIComponent(key) + '=' + encodeURIComponent(value))
    .join('&');
export const api = {
  get: (route, options) => request('GET', route, undefined, options),
  post: (route, body, options) => request('POST', route, body ?? {}, options),
  put: (route, body, options) => request('PUT', route, body ?? {}, options),
  patch: (route, body, options) => request('PATCH', route, body ?? {}, options),
  del: (route, options) => request('DELETE', route, undefined, options),
  ready: () => ready,
  url: (route) =>
    backendInfo.url + '/api' + route + (route.includes('?') ? '&' : '?') + 'token=' + backendInfo.token,
  async stream(route, body, onRecord, signal) {
    await ready;
    const response = await fetch(backendInfo.url + '/api' + route, {
      method: 'POST',
      headers: {
        'X-Omni-Token': backendInfo.token,
        'Content-Type': 'application/json',
      },
      body: JSON.stringify(body),
      signal,
    });
    if (!response.ok) {
      const errorText = await response.text();
      let errorMessage = errorText;
      try {
        errorMessage = JSON.parse(errorText).error;
      } catch {}
      throw new Error(errorMessage || 'Ошибка ' + response.status);
    }
    const reader = response.body.getReader(),
      decoder = new TextDecoder();
    let buffer = '';
    for (;;) {
      const { value: chunk, done } = await reader.read();
      if (done) break;
      buffer += decoder.decode(chunk, {
        stream: true,
      });
      let newline;
      while ((newline = buffer.indexOf('\n')) >= 0) {
        const line = buffer.slice(0, newline).trim();
        buffer = buffer.slice(newline + 1);
        if (line) onRecord(JSON.parse(line));
      }
    }
  },
  on(eventType, listener) {
    if (!eventListeners.has(eventType)) eventListeners.set(eventType, new Set());
    eventListeners.get(eventType).add(listener);
    return () => eventListeners.get(eventType)?.delete(listener);
  },
  store: {
    list: (collection) => request('GET', '/store/' + collection),
    get: (collection, id) => request('GET', '/store/' + collection + '/' + id),
    put: (collection, document) =>
      document.id
        ? request('PUT', '/store/' + collection + '/' + document.id, document)
        : request('POST', '/store/' + collection, document),
    patch: (collection, id, updates) => request('PATCH', '/store/' + collection + '/' + id, updates),
    del: (collection, id) => request('DELETE', '/store/' + collection + '/' + id),
  },
};
let settingsCache = null;
const settingsListeners = new Set();
export const settings = {
  async load() {
    settingsCache = await api.get('/settings');
    return settingsCache;
  },
  get: () => settingsCache || {},
  async patch(updates) {
    settingsCache = await api.patch('/settings', updates);
    const failedHotkeys = await window.omni.invoke('settings:changed', settingsCache);
    for (const listener of settingsListeners) safe(listener, settingsCache);
    return {
      settings: settingsCache,
      failedHotkeys: failedHotkeys || [],
    };
  },
  onChange(listener) {
    settingsListeners.add(listener);
    return () => settingsListeners.delete(listener);
  },
};
const comparableSettings = (value) =>
  JSON.stringify({
    ...value,
    widgets: null,
  });
api.on('settings.changed', (nextSettings) => {
  if (!nextSettings || !settingsCache) return;
  const changed = comparableSettings(nextSettings) !== comparableSettings(settingsCache);
  settingsCache = nextSettings;
  if (changed) {
    for (const listener of settingsListeners) safe(listener, settingsCache);
  }
});
