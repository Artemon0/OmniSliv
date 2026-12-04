import { initApi, api, settings } from './api.js';
import { createEngine } from './keysound-engine.js';
await initApi();
await settings.load().catch(() => {});
const engine = createEngine(),
  apply = (o) => {
    const l = o.keysound || {};
    engine.setConfig({
      pack: l.pack || 'synth:blue',
      volume: (l.volume ?? 70) / 100,
      pitch: l.pitch ?? 0.06,
    });
  };
apply(settings.get());
settings.onChange(apply);
async function connect() {
  const o = await window.omni.invoke('backend:info'),
    socket = new WebSocket(o.url.replace('http', 'ws') + '/api/keys/ws?token=' + o.token);
  socket.onmessage = (D) => {
    const W = String(D.data).split(','),
      J = W[0];
    if (J === 'd' || J === 'u') engine.key(+W[1], +W[2], W[3] === '1', J === 'u');
    else {
      if (J === 'm' || J === 'n') engine.mouse(J === 'n');
    }
  };
  socket.onclose = () => setTimeout(connect, 1500);
  socket.onerror = () => {};
}
connect();
