import { initApi, api, settings } from './api.js';
import { initTheme } from './theme.js';
import { h, clear, icon, toast } from './ui.js';
import { openMic, meter, pickMic } from './mic-pick.js';
const root = document.getElementById('call'),
  $ = {};
let S = null,
  cid = null,
  pc = null,
  ctl = null,
  ended = false,
  backendInfo = null;
const local = {
    mic: null,
    cam: null,
    screen: null,
    micOn: true,
  },
  remote = {
    mic: true,
    cam: false,
    screen: false,
    audio: new MediaStream(),
    cam$: new MediaStream(),
    screen$: new MediaStream(),
  };
let tx = {
    audio: null,
    cam: null,
    screen: null,
  },
  pendingIce = [];
const seenIce = new Set();
let outIce = [],
  outIceTimer = null,
  connectedAt = 0,
  sas = null,
  quality = {
    level: null,
    rtt: null,
    loss: null,
    relay: null,
  },
  compact = true,
  restarting = false,
  turnIps = [];
const SAS = [
    ['🐶', 'собака'],
    ['🐱', 'кот'],
    ['🦊', 'лиса'],
    ['🐻', 'медведь'],
    ['🐼', 'панда'],
    ['🐨', 'коала'],
    ['🐯', 'тигр'],
    ['🦁', 'лев'],
    ['🐮', 'корова'],
    ['🐷', 'свинья'],
    ['🐸', 'лягушка'],
    ['🐵', 'обезьяна'],
    ['🐔', 'курица'],
    ['🐧', 'пингвин'],
    ['🐦', 'птица'],
    ['🦉', 'сова'],
    ['🦄', 'единорог'],
    ['🐝', 'пчела'],
    ['🦋', 'бабочка'],
    ['🐢', 'черепаха'],
    ['🐙', 'осьминог'],
    ['🐬', 'дельфин'],
    ['🐳', 'кит'],
    ['🦈', 'акула'],
    ['🐘', 'слон'],
    ['🦒', 'жираф'],
    ['🦓', 'зебра'],
    ['🐪', 'верблюд'],
    ['🦔', 'ёж'],
    ['🐿️', 'белка'],
    ['🦀', 'краб'],
    ['🐌', 'улитка'],
    ['🍎', 'яблоко'],
    ['🍌', 'банан'],
    ['🍇', 'виноград'],
    ['🍓', 'клубника'],
    ['🍒', 'вишня'],
    ['🍋', 'лимон'],
    ['🍉', 'арбуз'],
    ['🥕', 'морковь'],
    ['🌽', 'кукуруза'],
    ['🍄', 'гриб'],
    ['🌵', 'кактус'],
    ['🌲', 'ёлка'],
    ['🌻', 'подсолнух'],
    ['🌹', 'роза'],
    ['🍀', 'клевер'],
    ['⭐', 'звезда'],
    ['🌙', 'луна'],
    ['☀️', 'солнце'],
    ['⚡', 'молния'],
    ['🔥', 'огонь'],
    ['❄️', 'снежинка'],
    ['🌈', 'радуга'],
    ['⚓', 'якорь'],
    ['🚀', 'ракета'],
    ['✈️', 'самолёт'],
    ['🚲', 'велосипед'],
    ['🎸', 'гитара'],
    ['🎈', 'шарик'],
    ['🔑', 'ключ'],
    ['🔔', 'колокольчик'],
    ['⏰', 'будильник'],
    ['🎁', 'подарок'],
  ],
  COLORS = [
    '#7c5cff',
    '#3b82f6',
    '#22c55e',
    '#f59e0b',
    '#ef4444',
    '#06b6d4',
    '#ec4899',
    '#a855f7',
    '#14b8a6',
    '#f97316',
  ],
  colorOf = (o = '') =>
    COLORS[[...o].reduce((l, D) => (l * 31 + D.charCodeAt(0)) >>> 0, 7) % COLORS.length],
  pref = (o, l) => {
    try {
      if (l === undefined) return localStorage.getItem('call.' + o) || '';
      localStorage.setItem('call.' + o, l);
    } catch {
      return '';
    }
    return l;
  },
  fmt = (o) => {
    o = Math.max(0, Math.floor(o));
    const l = Math.floor(o / 3600),
      D = Math.floor(o / 60) % 60,
      W = String(o % 60).padStart(2, '0');
    return l ? l + ':' + String(D).padStart(2, '0') + ':' + W : D + ':' + W;
  };
init().catch((error) => {
  console.error(error);
  showError(error.message || String(error));
});
async function init() {
  await initApi();
  backendInfo = await window.omni.invoke('backend:info').catch(() => null);
  await settings.load().catch(() => {});
  try {
    initTheme('other');
  } catch {}
  api.on('msg.call', onEvent);
  const callData = await api.get('/messenger/call');
  if (!callData?.call) return window.close();
  S = callData.call;
  cid = S.id;
  window.addEventListener('beforeunload', () => {
    if (!ended && cid) beaconEnd();
  });
  document.addEventListener('keydown', (event) => {
    if (event.key === 'Escape' && document.fullscreenElement) document.exitFullscreen();
    event.ctrlKey && event.key.toLowerCase() === 'd' && (event.preventDefault(), toggleMic());
    event.ctrlKey && event.key.toLowerCase() === 'e' && (event.preventDefault(), toggleCam());
  });
  build();
  if (S.outgoing) await startOutgoing();
  else {
    if (S.answered) await acceptIncoming();
    else (ring('in'), render());
  }
  setInterval(tick, 1000);
  setInterval(heartbeat, 4000);
}
function onEvent(o) {
  if (o.ev === 'open' && ended) return location.reload();
  if (o.ev === 'ended') {
    if (o.extra?.cid === cid) finish(o.extra);
    return;
  }
  if (!o.call || o.call.id !== cid) return;
  const l = S;
  S = o.call;
  if (o.ev === 'signal') onSignal(o.extra || {});
  if (S.outgoing && S.peerRinging && !l?.peerRinging && !S.answered) ring('back');
  render();
}
async function startOutgoing() {
  render();
  await getMedia(S.video);
  await makePc();
  const o = await pc.createOffer();
  await pc.setLocalDescription(o);
  await signal('offer', {
    sdp: o.sdp,
    fp: fpOfSdp(o.sdp),
  });
}
async function accept(o) {
  stopRing();
  S.video = !!o;
  try {
    const l = await api.post('/messenger/call/' + cid + '/accept');
    S = l.call;
  } catch (error) {
    return finish({
      result: 'gone',
      reason: error.message,
    });
  }
  await acceptIncoming(o);
}
async function acceptIncoming(o = S.video) {
  render();
  const offer = S.offer;
  if (!offer?.sdp) return hangup('failed');
  if (offer.fp && fpOfSdp(offer.sdp) !== normFp(offer.fp)) return hangup('mismatch');
  await getMedia(o);
  await makePc();
  await pc.setRemoteDescription({
    type: 'offer',
    sdp: offer.sdp,
  });
  await bindTransceivers();
  const D = await pc.createAnswer();
  await pc.setLocalDescription(D);
  await signal('answer', {
    sdp: D.sdp,
    fp: fpOfSdp(D.sdp),
  });
  for (const W of S.ice || []) addIce(W);
  flushIce();
  if (o) setCompact(false);
}
function decline() {
  stopRing();
  hangup('decline');
}
async function makePc() {
  const turnData = await api.get('/messenger/call/turn');
  turnIps = (turnData.iceServers || [])
    .flatMap((l) => [].concat(l.urls || []))
    .map((l) => /^turns?:\[?([^\]?]+?)\]?(:\d+)?(\?|$)/.exec(l)?.[1])
    .filter(Boolean);
  pc = new RTCPeerConnection({
    iceServers: turnData.iceServers,
    iceTransportPolicy: 'relay',
    bundlePolicy: 'max-bundle',
    rtcpMuxPolicy: 'require',
    iceCandidatePoolSize: 0,
  });
  pc.onicecandidate = (l) => {
    if (!l.candidate || !l.candidate.candidate) return;
    const D = l.candidate.toJSON();
    if (!/ typ relay/.test(D.candidate)) return;
    D.candidate = D.candidate.replace(/ raddr \S+ rport \d+/, ' raddr 0.0.0.0 rport 0');
    outIce.push(D);
    clearTimeout(outIceTimer);
    outIceTimer = setTimeout(sendIce, 120);
  };
  pc.onconnectionstatechange = () => {
    const connectionState = pc.connectionState;
    if (connectionState === 'connected') onConnected();
    if (connectionState === 'failed') {
      if (S.outgoing && !restarting) restartIce();
    }
    render();
  };
  pc.oniceconnectionstatechange = () => {
    if (pc.iceConnectionState === 'disconnected')
      setTimeout(() => {
        if (pc?.iceConnectionState === 'disconnected' && S.outgoing && !restarting) restartIce();
      }, 4000);
  };
  pc.ontrack = (l) => {
    const track = l.track;
    if (track.kind === 'audio')
      (remote.audio.getTracks().forEach((W) => remote.audio.removeTrack(W)),
        remote.audio.addTrack(track),
        ($.audio.srcObject = remote.audio),
        $.audio.play().catch(() => {}),
        watchLevel());
    else
      l.transceiver === pc.getTransceivers().filter((W) => W.receiver.track.kind === 'video')[1]
        ? (remote.screen$.getTracks().forEach((W) => remote.screen$.removeTrack(W)),
          remote.screen$.addTrack(track))
        : (remote.cam$.getTracks().forEach((W) => remote.cam$.removeTrack(W)),
          remote.cam$.addTrack(track));
    track.onunmute = render;
    track.onmute = render;
    render();
  };
  ctl = pc.createDataChannel('ctl', {
    negotiated: true,
    id: 0,
    ordered: true,
  });
  ctl.onopen = sendState;
  ctl.onmessage = (l) => {
    try {
      const parsed = JSON.parse(l.data);
      if (parsed.t === 'state') {
        const W = remote.cam || remote.screen;
        remote.mic = parsed.mic !== false;
        remote.cam = !!parsed.cam;
        remote.screen = !!parsed.screen;
        if (!W && (remote.cam || remote.screen) && compact) setCompact(false);
        render();
      }
    } catch {}
  };
  S.outgoing &&
    ((tx.audio = pc.addTransceiver('audio', {
      direction: 'sendrecv',
      streams: [],
    })),
    (tx.cam = pc.addTransceiver('video', {
      direction: 'sendrecv',
    })),
    (tx.screen = pc.addTransceiver('video', {
      direction: 'sendrecv',
    })),
    await applyTracks());
  pc.onnegotiationneeded = async () => {
    if (!restarting || !S.outgoing) return;
    try {
      const l = await pc.createOffer({
        iceRestart: true,
      });
      await pc.setLocalDescription(l);
      await signal('sdp', {
        type: 'offer',
        sdp: l.sdp,
        fp: fpOfSdp(l.sdp),
      });
    } catch (error) {
      console.error('restart', error);
    }
  };
}
async function bindTransceivers() {
  const o = pc.getTransceivers();
  tx.audio = o.find((D) => D.receiver.track.kind === 'audio');
  const l = o.filter((D) => D.receiver.track.kind === 'video');
  tx.cam = l[0];
  tx.screen = l[1];
  for (const D of [tx.audio, tx.cam, tx.screen]) if (D) D.direction = 'sendrecv';
  await applyTracks();
}
async function applyTracks() {
  await tx.audio?.sender.replaceTrack(local.mic);
  await tx.cam?.sender.replaceTrack(local.cam);
  await tx.screen?.sender.replaceTrack(local.screen);
  tune(tx.cam, 1500000, 'maintain-framerate');
  tune(tx.screen, 2500000, 'maintain-resolution');
}
function tune(o, l, D) {
  if (!o) return;
  try {
    const W = o.sender.getParameters();
    if (!W.encodings?.length) W.encodings = [{}];
    W.encodings[0].maxBitrate = l;
    W.degradationPreference = D;
    o.sender.setParameters(W).catch(() => {});
  } catch {}
}
async function restartIce() {
  restarting = true;
  try {
    pc.restartIce();
  } catch {}
  setTimeout(() => (restarting = false), 15000);
}
async function onSignal(o) {
  try {
    if (o.op === 'answer' && pc && S.outgoing && !pc.currentRemoteDescription) {
      if (o.fp && fpOfSdp(o.sdp) !== normFp(o.fp)) return hangup('mismatch');
      stopRing();
      S.remoteFp = fpOfSdp(o.sdp);
      await pc.setRemoteDescription({
        type: 'answer',
        sdp: o.sdp,
      });
      for (const l of pendingIce.splice(0)) addIce(l);
    } else {
      if (o.op === 'ice') {
        for (const D of o.c || []) addIce(D);
      } else {
        if (o.op === 'sdp' && pc) {
          if (fpOfSdp(o.sdp) !== remoteFpExpected()) return hangup('mismatch');
          await pc.setRemoteDescription({
            type: o.type,
            sdp: o.sdp,
          });
          if (o.type === 'offer') {
            const W = await pc.createAnswer();
            await pc.setLocalDescription(W);
            await signal('sdp', {
              type: 'answer',
              sdp: W.sdp,
              fp: fpOfSdp(W.sdp),
            });
          } else restarting = false;
        }
      }
    }
  } catch (error) {
    console.error('signal', error);
  }
}
function addIce(o) {
  if (!o?.candidate || seenIce.has(o.candidate)) return;
  if (!pc || !pc.remoteDescription) {
    pendingIce.push(o);
    return;
  }
  seenIce.add(o.candidate);
  pc.addIceCandidate(o).catch((error) => console.warn('ice', error.message));
}
function flushIce() {
  for (const o of pendingIce.splice(0)) addIce(o);
}
async function sendIce() {
  const o = outIce.splice(0);
  if (o.length)
    await signal('ice', {
      c: o,
    });
}
async function signal(o, l) {
  if (ended) return;
  try {
    await api.post('/messenger/call/' + cid + '/signal', {
      op: o,
      ...l,
    });
  } catch (error) {
    if (/завершён/.test(error.message))
      finish({
        result: 'gone',
      });
    else console.error(o, error);
  }
}
const normFp = (o) =>
  String(o || '')
    .toLowerCase()
    .replace(/^sha-256\s+/, '')
    .replace(/[^0-9a-f]/g, '');
function fpOfSdp(o) {
  const l = /a=fingerprint:sha-256 ([0-9A-Fa-f:]+)/.exec(o || '');
  return l ? normFp(l[1]) : '';
}
const remoteFpExpected = () => S.remoteFp || (S.outgoing ? '' : fpOfSdp(S.offer?.sdp));
async function onConnected() {
  if (connectedAt) return;
  connectedAt = Date.now();
  stopRing();
  api
    .post('/messenger/call/' + cid + '/ping', {
      connected: true,
    })
    .catch(() => {});
  tune(tx.cam, 1500000, 'maintain-framerate');
  tune(tx.screen, 2500000, 'maintain-resolution');
  if ((local.cam || local.screen || remote.cam || remote.screen) && compact) setCompact(false);
  await verifyDtls();
  render();
}
async function verifyDtls() {
  const o = await pc.getStats();
  let l = null;
  o.forEach((x) => {
    if (x.type === 'transport' && x.dtlsState === 'connected') l = x;
  });
  const D = l && o.get(l.localCertificateId)?.fingerprint,
    W = l && o.get(l.remoteCertificateId)?.fingerprint;
  if (!D || !W) return;
  const J = remoteFpExpected();
  if (J && normFp(W) !== J) return hangup('mismatch');
  const z = [normFp(D), normFp(W)].sort(),
    bytes = new Uint8Array(
      await crypto.subtle.digest(
        'SHA-256',
        new TextEncoder().encode('OmniCall-SAS-v1|' + cid + '|' + z[0] + '|' + z[1])
      )
    );
  let j = 0,
    g = 0;
  const m = [];
  for (const x of bytes) {
    j = (j << 8) | x;
    g += 8;
    while (g >= 6 && m.length < 5) {
      m.push(SAS[(j >> (g - 6)) & 63]);
      g -= 6;
    }
    if (m.length >= 5) break;
  }
  sas = m;
}
let lastLoss = null;
async function heartbeat() {
  if (ended || !cid) return;
  if (pc && connectedAt) await measure().catch(() => {});
  const o = await api
    .post('/messenger/call/' + cid + '/ping', {
      connected: !!connectedAt && pc?.connectionState === 'connected',
      quality: quality.level,
    })
    .catch(() => null);
  if (o?.ended)
    finish({
      result: 'gone',
    });
}
async function measure() {
  const o = await pc.getStats();
  let l = null,
    D = 0,
    W = 0;
  o.forEach((g) => {
    if (g.type === 'transport' && g.selectedCandidatePairId) l = o.get(g.selectedCandidatePairId);
    g.type === 'inbound-rtp' &&
      g.kind === 'audio' &&
      ((D += g.packetsLost || 0), (W += g.packetsReceived || 0));
  });
  if (!l) return;
  const J = o.get(l.localCandidateId),
    z = o.get(l.remoteCandidateId),
    P = z?.address || z?.ip || '';
  quality.relay =
    J?.candidateType === 'relay' &&
    (z?.candidateType === 'relay' || (turnIps.length > 0 && turnIps.includes(P)));
  quality.pair = {
    local: J?.candidateType,
    remote: z?.candidateType,
    remoteAddr: P,
    protocol: J?.relayProtocol || J?.protocol,
  };
  if (!quality.relay && J && z) return hangup('failed');
  quality.rtt = l.currentRoundTripTime != null ? Math.round(l.currentRoundTripTime * 1000) : null;
  if (lastLoss) {
    const g = D - lastLoss.lost,
      m = W - lastLoss.recv;
    quality.loss = m + g > 0 ? Math.max(0, g / (m + g)) * 100 : 0;
  }
  lastLoss = {
    lost: D,
    recv: W,
  };
  const n = quality.rtt ?? 0,
    j = quality.loss ?? 0;
  quality.level = n < 250 && j < 2 ? 'good' : n < 500 && j < 8 ? 'fair' : 'poor';
}
const MIC = {
  echoCancellation: true,
  noiseSuppression: true,
  autoGainControl: true,
};
async function getMedia(o) {
  try {
    local.mic = (await openMic(MIC)).getAudioTracks()[0];
    local.mic.enabled = local.micOn;
    checkSilentMic(local.mic);
  } catch (error) {
    local.mic = null;
    toast('Микрофон недоступен', error.message, 'error');
  }
  if (o) await camOn();
}
let micChecked = false;
async function checkSilentMic(o) {
  if (micChecked || !o) return;
  let l, D;
  try {
    const deviceId = o.getSettings().deviceId;
    l = await navigator.mediaDevices.getUserMedia({
      audio: {
        deviceId: deviceId
          ? {
              exact: deviceId,
            }
          : undefined,
        echoCancellation: false,
        noiseSuppression: false,
        autoGainControl: false,
      },
    });
    D = meter(l);
  } catch {
    l?.getTracks().forEach((z) => z.stop());
    return;
  }
  const interval = setInterval(() => D.level(), 100);
  setTimeout(async () => {
    clearInterval(interval);
    D.level();
    const z = !D.heard;
    D.close();
    l.getTracks().forEach((j) => j.stop());
    if (!z || ended || local.mic !== o) return;
    micChecked = true;
    const P = o.label || 'по умолчанию',
      n = await pickMic({
        reason:
          'Микрофон «' + P + '» не передаёт звук — собеседник вас не услышит. Выберите другой микрофон.',
      });
    if (n != null && !ended) await switchMic();
  }, 2200);
}
async function switchMic() {
  const mic = local.mic;
  try {
    local.mic = (await openMic(MIC)).getAudioTracks()[0];
    local.mic.enabled = local.micOn;
    await tx.audio?.sender.replaceTrack(local.mic);
    if (mic && mic !== local.mic) mic.stop();
    sendState();
  } catch (error) {
    toast('Не удалось переключить микрофон', error.message, 'error');
  }
  render();
}
async function camOn() {
  try {
    const o = pref('cam');
    local.cam = (
      await navigator.mediaDevices.getUserMedia({
        video: {
          deviceId: o
            ? {
                ideal: o,
              }
            : undefined,
          width: {
            ideal: 1280,
          },
          height: {
            ideal: 720,
          },
          frameRate: {
            ideal: 30,
          },
        },
      })
    ).getVideoTracks()[0];
    local.cam.contentHint = 'motion';
  } catch (error) {
    local.cam = null;
    toast('Камера недоступна', error.message, 'error');
  }
}
function toggleMic() {
  local.micOn = !local.micOn;
  if (local.mic) local.mic.enabled = local.micOn;
  sendState();
  render();
}
async function toggleCam() {
  if (local.cam) (local.cam.stop(), (local.cam = null));
  else {
    await camOn();
    if (local.cam && compact) setCompact(false);
  }
  await tx.cam?.sender.replaceTrack(local.cam);
  sendState();
  render();
}
async function toggleScreen() {
  if (local.screen) return stopScreen();
  const o = await window.omni.invoke('call:sources').catch(() => []);
  if (!o.length) return toast('Нечего показать', 'Windows не отдал список экранов и окон', 'error');
  const l = await sourcePicker(o);
  if (!l) return;
  try {
    const D = await navigator.mediaDevices.getUserMedia({
      audio: false,
      video: {
        mandatory: {
          chromeMediaSource: 'desktop',
          chromeMediaSourceId: l.id,
          maxWidth: 1920,
          maxHeight: 1080,
          maxFrameRate: 30,
        },
      },
    });
    local.screen = D.getVideoTracks()[0];
    local.screen.contentHint = 'detail';
    local.screen.onended = stopScreen;
    local.screenName = l.name;
    await tx.screen?.sender.replaceTrack(local.screen);
    tune(tx.screen, 2500000, 'maintain-resolution');
    if (compact) setCompact(false);
  } catch (error) {
    toast('Не удалось начать показ', error.message, 'error');
  }
  sendState();
  render();
}
async function stopScreen() {
  if (!local.screen) return;
  local.screen.onended = null;
  local.screen.stop();
  local.screen = null;
  await tx.screen?.sender.replaceTrack(null);
  sendState();
  render();
}
function sendState() {
  if (ctl?.readyState === 'open')
    ctl.send(
      JSON.stringify({
        t: 'state',
        mic: local.micOn && !!local.mic,
        cam: !!local.cam,
        screen: !!local.screen,
      })
    );
}
async function hangup(o = 'hangup') {
  if (ended) return;
  const l = o;
  try {
    await api.post('/messenger/call/' + cid + '/end', {
      reason: l,
    });
  } catch {}
  finish({
    result:
      l === 'decline'
        ? 'declined'
        : l === 'mismatch'
          ? 'mismatch'
          : l === 'failed' && !connectedAt
            ? 'failed'
            : 'self',
    reason: l,
  });
}
function beaconEnd() {
  if (!backendInfo) return;
  try {
    fetch(backendInfo.url + '/api/messenger/call/' + cid + '/end', {
      method: 'POST',
      keepalive: true,
      headers: {
        'X-Omni-Token': backendInfo.token,
        'Content-Type': 'application/json',
      },
      body: '{"reason":"hangup"}',
    });
  } catch {}
}
const END_TEXT = {
  ok: 'Звонок завершён',
  self: 'Звонок завершён',
  missed: 'Звонок пропущен',
  declined: 'Звонок отклонён',
  busy: 'Собеседник занят',
  noanswer: 'Нет ответа',
  cancelled: 'Звонок отменён',
  denied: 'Собеседник не принимает ваши звонки',
  failed: 'Не удалось соединиться',
  mismatch: 'Ключи шифрования не совпали — звонок прерван',
  gone: 'Звонок завершён',
  locked: 'Мессенджер заблокирован',
};
function finish(o = {}) {
  if (ended) return;
  ended = true;
  stopRing();
  clearTimeout(outIceTimer);
  for (const W of [local.mic, local.cam, local.screen]) W?.stop();
  try {
    pc?.close();
  } catch {}
  const l = connectedAt ? (Date.now() - connectedAt) / 1000 : 0,
    D = END_TEXT[o.result] || (o.reason === 'busy' ? END_TEXT.busy : END_TEXT.ok);
  if (o.result !== 'ok' && o.result !== 'self' && !connectedAt) tone('end');
  clear(
    root,
    h(
      'div',
      {
        class: 'cl-end',
      },
      avatarEl(180),
      h('b', S?.title || ''),
      h(
        'div',
        {
          class: 'cl-sub',
        },
        D + (l ? ' · ' + fmt(l) : '')
      )
    )
  );
  window.omni.invoke('call:mode', 'compact').catch(() => {});
  setTimeout(() => window.close(), o.result === 'mismatch' ? 6000 : 1800);
}
let ac = null,
  ringTimer = null;
function tone(o) {
  ac ??= new AudioContext();
  const currentTime = ac.currentTime,
    D = (W, J, z, P = 0.18) => {
      const n = ac.createOscillator(),
        j = ac.createGain();
      n.type = 'sine';
      n.frequency.value = W;
      j.gain.setValueAtTime(0, currentTime + J);
      j.gain.linearRampToValueAtTime(P, currentTime + J + 0.02);
      j.gain.setValueAtTime(P, currentTime + J + z - 0.05);
      j.gain.linearRampToValueAtTime(0, currentTime + J + z);
      n.connect(j).connect(ac.destination);
      n.start(currentTime + J);
      n.stop(currentTime + J + z + 0.05);
    };
  if (o === 'in')
    [
      [659, 0],
      [784, 0.18],
      [988, 0.36],
      [784, 0.54],
      [659, 1],
      [784, 1.18],
      [988, 1.36],
      [784, 1.54],
    ].forEach(([W, J]) => D(W, J, 0.16));
  else {
    if (o === 'back') D(425, 0, 1, 0.08);
    else o === 'end' && (D(480, 0, 0.18, 0.1), D(480, 0.3, 0.18, 0.1), D(480, 0.6, 0.18, 0.1));
  }
}
function ring(o) {
  stopRing();
  tone(o);
  ringTimer = setInterval(() => tone(o), o === 'in' ? 3000 : 4000);
}
function stopRing() {
  clearInterval(ringTimer);
  ringTimer = null;
}
let levelTimer = null;
function watchLevel() {
  if (levelTimer) return;
  try {
    ac ??= new AudioContext();
    const o = ac.createMediaStreamSource(remote.audio),
      l = ac.createAnalyser();
    l.fftSize = 512;
    o.connect(l);
    const bytes = new Uint8Array(l.fftSize);
    levelTimer = setInterval(() => {
      l.getByteTimeDomainData(bytes);
      let W = 0;
      for (const J of bytes) W = Math.max(W, Math.abs(J - 128));
      $.stage?.classList.toggle('speaking', W > 14 && remote.mic);
    }, 120);
  } catch {}
}
function avatarEl(o) {
  const l = S?.title || '?',
    D = {
      width: o + 'px',
      height: o + 'px',
      fontSize: Math.round(o * 0.38) + 'px',
    };
  return S?.avatar
    ? h('img', {
        class: 'cl-ava',
        src: S.avatar,
        style: D,
        alt: '',
      })
    : h(
        'div',
        {
          class: 'cl-ava',
          style: {
            ...D,
            background: colorOf(S?.peer || l),
          },
        },
        [...l.trim()][0]?.toUpperCase() || '?'
      );
}
function build() {
  $.audio = h('audio', {
    autoplay: true,
  });
  const o = pref('out');
  if (o && $.audio.setSinkId) $.audio.setSinkId(o).catch(() => {});
  $.rvMain = h('video', {
    class: 'cl-v-main',
    autoplay: true,
    playsInline: true,
    muted: true,
  });
  $.rvPip = h('video', {
    class: 'cl-v-rpip',
    autoplay: true,
    playsInline: true,
    muted: true,
  });
  $.self = h('video', {
    class: 'cl-v-self',
    autoplay: true,
    playsInline: true,
    muted: true,
  });
  $.rvMain.addEventListener('dblclick', fullscreen);
  root.append($.audio);
  render();
}
function render() {
  if (ended || !S) return;
  const o = phaseOf();
  root.className = 'cl ' + (compact ? 'compact' : 'full') + ' ph-' + o.key;
  if (o.key === 'incoming') return renderIncoming(o);
  const l = remote.screen ? remote.screen$ : remote.cam ? remote.cam$ : null;
  if ($.rvMain.srcObject !== l) $.rvMain.srcObject = l;
  const D = remote.screen && remote.cam ? remote.cam$ : null;
  if ($.rvPip.srcObject !== D) $.rvPip.srcObject = D;
  const W = local.cam || local.screen,
    J = W
      ? $.selfStream?.getTracks()[0] === W
        ? $.selfStream
        : ($.selfStream = new MediaStream([W]))
      : null;
  if ($.self.srcObject !== J) $.self.srcObject = J;
  $.self.classList.toggle('mirror', !!local.cam);
  const z = ($.stage = h(
    'div',
    {
      class: ['cl-stage', l && 'has-video', $.stage?.classList.contains('speaking') && 'speaking'],
    },
    l
      ? $.rvMain
      : h(
          'div',
          {
            class: 'cl-who',
          },
          avatarEl(compact ? 120 : 150),
          h('b', S.title),
          h(
            'div',
            {
              class: 'cl-sub',
            },
            o.text
          ),
          !remote.mic && connectedAt
            ? h(
                'div',
                {
                  class: 'cl-badge',
                },
                icon('mic-off', 13),
                ' микрофон выключен'
              )
            : null
        ),
    D ? $.rvPip : null,
    J
      ? h(
          'div',
          {
            class: 'cl-selfbox',
          },
          $.self,
          local.screen && !local.cam ? h('span', 'Вы показываете экран') : null
        )
      : null,
    l && !remote.mic
      ? h(
          'div',
          {
            class: 'cl-badge corner',
          },
          icon('mic-off', 13)
        )
      : null
  ));
  clear(root, $.audio, topBar(o), z, controls());
  for (const P of [$.rvMain, $.rvPip, $.self]) if (P.srcObject && P.paused) P.play().catch(() => {});
}
function phaseOf() {
  if (!S.outgoing && !S.answered)
    return {
      key: 'incoming',
      text: S.video ? 'Входящий видеозвонок…' : 'Входящий звонок…',
    };
  if (connectedAt && pc?.connectionState === 'connected')
    return {
      key: 'active',
      text: fmt((Date.now() - connectedAt) / 1000),
    };
  if (connectedAt)
    return {
      key: 'reconnect',
      text: 'Связь прервалась, восстанавливаем…',
    };
  if (S.outgoing && !S.answered)
    return {
      key: 'calling',
      text: S.peerRinging ? 'Звоним…' : 'Вызываем…',
    };
  return {
    key: 'connecting',
    text: 'Соединяем…',
  };
}
function topBar(o) {
  const level = quality.level,
    D = level
      ? 'Качество связи: ' +
        {
          good: 'хорошее',
          fair: 'среднее',
          poor: 'плохое',
        }[level] +
        (quality.rtt != null ? ' · задержка ' + quality.rtt + ' мс' : '') +
        (quality.loss != null ? ' · потери ' + quality.loss.toFixed(1) + ' %' : '') +
        (quality.relay ? ' · через сервер OmniSliv' : '')
      : 'Качество связи измеряется…';
  return h(
    'div',
    {
      class: 'cl-top',
    },
    h(
      'div',
      {
        class: 'cl-title',
      },
      h('b', S.title),
      h(
        'span',
        {
          class: 'cl-time',
        },
        o.key === 'active' ? o.text : o.key === 'incoming' ? '' : o.text
      )
    ),
    connectedAt
      ? h(
          'span',
          {
            class: ['cl-q', level],
            title: D,
          },
          h('i'),
          h('i'),
          h('i')
        )
      : null,
    sas
      ? h(
          'button',
          {
            class: 'cl-sas',
            type: 'button',
            title:
              'Код проверки. Сравните его с собеседником (например, голосом): если у вас обоих одинаковые картинки, разговор никто не подслушивает. Нажмите, чтобы увидеть слова.',
            onClick: sasDialog,
          },
          icon('shield-check', 14),
          sas.map(([W]) => W).join(' ')
        )
      : h(
          'span',
          {
            class: 'cl-lock',
            title: 'Сквозное шифрование',
          },
          icon('lock', 13)
        ),
    h(
      'div',
      {
        class: 'cl-win',
      },
      h(
        'button',
        {
          type: 'button',
          title: compact ? 'Развернуть' : 'Свернуть в плашку',
          onClick: () => setCompact(!compact),
        },
        icon(compact ? 'maximize-2' : 'minimize-2', 15)
      ),
      h(
        'button',
        {
          type: 'button',
          title: 'Свернуть окно',
          onClick: () => window.omni.invoke('window:minimize'),
        },
        icon('minus', 15)
      ),
      h(
        'button',
        {
          type: 'button',
          class: 'x',
          title: 'Завершить звонок',
          onClick: () => hangup(),
        },
        icon('x', 15)
      )
    )
  );
}
function controls() {
  const o = (D, W, J, z, P = '') =>
      h(
        'button',
        {
          type: 'button',
          class: ['cl-btn', P, J === false && 'off'],
          title: W,
          onClick: z,
        },
        icon(D, 20)
      ),
    l = !!pc;
  return h(
    'div',
    {
      class: 'cl-bar',
    },
    o(
      local.micOn && local.mic ? 'mic' : 'mic-off',
      local.micOn ? 'Выключить микрофон (Ctrl+D)' : 'Включить микрофон (Ctrl+D)',
      local.micOn && !!local.mic,
      toggleMic
    ),
    l
      ? o(
          local.cam ? 'video' : 'video-off',
          local.cam ? 'Выключить камеру (Ctrl+E)' : 'Включить камеру (Ctrl+E)',
          !!local.cam,
          toggleCam
        )
      : null,
    l
      ? o(
          local.screen ? 'screen-share-off' : 'screen-share',
          local.screen ? 'Остановить демонстрацию' : 'Показать экран',
          local.screen ? true : null,
          toggleScreen,
          local.screen ? 'on' : ''
        )
      : null,
    o('settings-2', 'Микрофон, камера и динамики', null, devicesDialog),
    !compact ? o('expand', 'Во весь экран', null, fullscreen) : null,
    o('phone-off', 'Завершить', null, () => hangup(), 'hang')
  );
}
function renderIncoming(o) {
  clear(
    root,
    $.audio,
    h(
      'div',
      {
        class: 'cl-top',
      },
      h(
        'div',
        {
          class: 'cl-title',
        },
        h(
          'span',
          {
            class: 'cl-lock',
          },
          icon('lock', 12),
          ' Сквозное шифрование'
        )
      ),
      h(
        'div',
        {
          class: 'cl-win',
        },
        h(
          'button',
          {
            type: 'button',
            title: 'Свернуть окно',
            onClick: () => window.omni.invoke('window:minimize'),
          },
          icon('minus', 15)
        )
      )
    ),
    h(
      'div',
      {
        class: 'cl-stage ringing',
      },
      h(
        'div',
        {
          class: 'cl-who',
        },
        h(
          'div',
          {
            class: 'cl-pulse',
          },
          avatarEl(132)
        ),
        h('b', S.title),
        h(
          'div',
          {
            class: 'cl-sub',
          },
          o.text
        ),
        S.verified
          ? h(
              'div',
              {
                class: 'cl-badge ok',
              },
              icon('badge-check', 13),
              ' проверенный контакт'
            )
          : null
      )
    ),
    h(
      'div',
      {
        class: 'cl-bar answer',
      },
      h(
        'div',
        {
          class: 'cl-ans',
        },
        h(
          'button',
          {
            type: 'button',
            class: 'cl-btn hang big',
            title: 'Отклонить',
            onClick: decline,
          },
          icon('phone-off', 24)
        ),
        h('span', 'Отклонить')
      ),
      S.video
        ? h(
            'div',
            {
              class: 'cl-ans',
            },
            h(
              'button',
              {
                type: 'button',
                class: 'cl-btn ok big',
                title: 'Ответить без видео',
                onClick: () => accept(false),
              },
              icon('phone', 24)
            ),
            h('span', 'Без видео')
          )
        : null,
      h(
        'div',
        {
          class: 'cl-ans',
        },
        h(
          'button',
          {
            type: 'button',
            class: 'cl-btn ok big',
            title: S.video ? 'Ответить с видео' : 'Ответить',
            onClick: () => accept(S.video),
          },
          icon(S.video ? 'video' : 'phone', 24)
        ),
        h('span', S.video ? 'С видео' : 'Ответить')
      )
    )
  );
}
function setCompact(o) {
  compact = !!o;
  window.omni.invoke('call:mode', compact ? 'compact' : 'full').catch(() => {});
  render();
}
async function fullscreen() {
  if (compact) setCompact(false);
  await window.omni.invoke('call:fullscreen').catch(() => {});
}
function tick() {
  if (ended || !S) return;
  const clTimeElement = root.querySelector('.cl-time'),
    l = phaseOf();
  if (clTimeElement && l.key === 'active') clTimeElement.textContent = l.text;
  if (l.key === 'active' && !root.querySelector('.cl-q')) render();
}
function overlay(o, l) {
  document.querySelector('.cl-modal')?.remove();
  const D = () => {
      clModalElement.remove();
      clModalElement.onClose?.();
    },
    clModalElement = h(
      'div',
      {
        class: 'cl-modal',
        onClick: (J) => {
          if (J.target === clModalElement) D();
        },
      },
      h(
        'div',
        {
          class: 'cl-card',
        },
        h(
          'div',
          {
            class: 'cl-card-h',
          },
          h('b', o),
          h(
            'button',
            {
              type: 'button',
              onClick: D,
            },
            icon('x', 16)
          )
        ),
        l(D)
      )
    );
  document.body.append(clModalElement);
  return clModalElement;
}
function sasDialog() {
  overlay('Код проверки', () =>
    h(
      'div',
      {
        class: 'cl-sasbox',
      },
      h(
        'div',
        {
          class: 'cl-sasrow',
        },
        sas.map(([o, l]) => h('div', h('span', o), h('small', l)))
      ),
      h(
        'p',
        'Назовите собеседнику эти слова или покажите картинки в видео. У него должно быть то же самое в том же порядке.'
      ),
      h(
        'p',
        {
          class: 'muted',
        },
        'Код считается из ключей шифрования обеих сторон. Если бы кто-то встал посередине (даже сервер), коды у вас разошлись бы.'
      )
    )
  );
}
async function devicesDialog() {
  const o = await navigator.mediaDevices.enumerateDevices().catch(() => []),
    l = (D, W, J, z) => {
      const P = o.filter((j) => j.kind === D),
        n = h(
          'select',
          {
            class: 'input',
            onChange: () => z(n.value),
          },
          h(
            'option',
            {
              value: '',
            },
            'Как в Windows'
          ),
          ...P.filter(
            (j) => j.deviceId && j.deviceId !== 'default' && j.deviceId !== 'communications'
          ).map((j, g) =>
            h(
              'option',
              {
                value: j.deviceId,
                selected: j.deviceId === J,
              },
              j.label || 'Устройство ' + (g + 1)
            )
          )
        );
      return n;
    };
  overlay('Устройства', () =>
    h(
      'div',
      {
        class: 'cl-devs',
      },
      h('label', 'Микрофон'),
      h(
        'button',
        {
          type: 'button',
          class: 'btn',
          onClick: async () => {
            document.querySelector('.cl-modal')?.remove();
            const D = await pickMic({});
            if (D != null && !ended) await switchMic();
          },
        },
        icon('mic', 15),
        ' ',
        local.mic?.label || 'Выбрать микрофон…',
        h(
          'span',
          {
            class: 'muted',
          },
          ' — сменить'
        )
      ),
      h('label', 'Камера'),
      l('videoinput', 'cam', pref('cam'), async (D) => {
        pref('cam', D);
        if (!local.cam) return;
        local.cam.stop();
        await camOn();
        await tx.cam?.sender.replaceTrack(local.cam);
        render();
      }),
      $.audio.setSinkId
        ? [
            h('label', 'Динамики'),
            l('audiooutput', 'out', pref('out'), (D) => {
              pref('out', D);
              $.audio
                .setSinkId(D || '')
                .catch((error) => toast('Не удалось переключить динамики', error.message, 'error'));
            }),
          ]
        : null
    )
  );
}
function sourcePicker(o) {
  return new Promise((l) => {
    let D = false;
    const W = overlay('Что показать', (J) =>
      h(
        'div',
        {
          class: 'cl-src',
        },
        ...[
          ['Экраны', o.filter((z) => z.screen)],
          ['Окна', o.filter((z) => !z.screen)],
        ]
          .filter(([, z]) => z.length)
          .map(([z, P]) => [
            h(
              'div',
              {
                class: 'cl-src-h',
              },
              z
            ),
            h(
              'div',
              {
                class: 'cl-src-grid',
              },
              P.map((n) =>
                h(
                  'button',
                  {
                    type: 'button',
                    class: 'cl-src-it',
                    title: n.name,
                    onClick: () => {
                      D = true;
                      J();
                      l(n);
                    },
                  },
                  h('img', {
                    src: n.thumb,
                    alt: '',
                  }),
                  h(
                    'span',
                    n.icon
                      ? h('img', {
                          src: n.icon,
                          alt: '',
                        })
                      : null,
                    n.name
                  )
                )
              )
            ),
          ])
      )
    );
    W.onClose = () => {
      if (!D) l(null);
    };
  });
}
function showError(o) {
  clear(
    root,
    h(
      'div',
      {
        class: 'cl-end',
      },
      icon('phone-off', 40),
      h('b', 'Звонок не удался'),
      h(
        'div',
        {
          class: 'cl-sub',
        },
        o
      ),
      h(
        'button',
        {
          class: 'btn',
          type: 'button',
          onClick: () => {
            if (cid) hangup('failed');
            window.close();
          },
        },
        'Закрыть'
      )
    )
  );
}
window.__call = {
  get state() {
    return {
      cid: cid,
      phase: S && phaseOf().key,
      connected: !!connectedAt,
      pc: pc?.connectionState,
      quality: quality,
      sas: sas?.map((o) => o[1]).join(' '),
      remote: {
        mic: remote.mic,
        cam: remote.cam,
        screen: remote.screen,
      },
    };
  },
  pc: () => pc,
};
