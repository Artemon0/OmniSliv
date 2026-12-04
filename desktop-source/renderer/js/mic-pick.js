import { h, icon, modal, toast } from './ui.js';
const KEY = 'omni-mic';
export const savedMic = () => {
  try {
    return localStorage.getItem(KEY) || '';
  } catch {
    return '';
  }
};
const saveMic = (o) => {
  try {
    o ? localStorage.setItem(KEY, o) : localStorage.removeItem(KEY);
  } catch {}
};
export async function micList() {
  let o = (await navigator.mediaDevices.enumerateDevices()).filter((l) => l.kind === 'audioinput');
  if (o.length && !o[0].label) {
    try {
      (
        await navigator.mediaDevices.getUserMedia({
          audio: true,
        })
      )
        .getTracks()
        .forEach((l) => l.stop());
    } catch {}
    o = (await navigator.mediaDevices.enumerateDevices()).filter((l) => l.kind === 'audioinput');
  }
  return o.filter((l) => l.deviceId !== 'communications');
}
export async function openMic(o = {}) {
  const l = savedMic();
  if (l)
    try {
      return await navigator.mediaDevices.getUserMedia({
        audio: {
          ...o,
          deviceId: {
            exact: l,
          },
        },
      });
    } catch {
      saveMic('');
    }
  return navigator.mediaDevices.getUserMedia({
    audio: o,
  });
}
export function meter(o) {
  const l = new AudioContext(),
    D = l.createAnalyser();
  D.fftSize = 1024;
  l.createMediaStreamSource(o).connect(D);
  const W = new Float32Array(D.fftSize),
    J = {
      heard: false,
      level() {
        D.getFloatTimeDomainData(W);
        let z = 0;
        for (const P of W) {
          const n = Math.abs(P);
          if (n > z) z = n;
        }
        if (z > 0) J.heard = true;
        return z;
      },
      close() {
        l.close().catch(() => {});
      },
    };
  return J;
}
const RAW = {
  echoCancellation: false,
  noiseSuppression: false,
  autoGainControl: false,
};
export async function rawMeter(o) {
  const deviceId = o.getAudioTracks()[0]?.getSettings().deviceId;
  try {
    const D = await navigator.mediaDevices.getUserMedia({
        audio: {
          ...RAW,
          ...(deviceId
            ? {
                deviceId: {
                  exact: deviceId,
                },
              }
            : {}),
        },
      }),
      W = meter(D),
      close = W.close;
    W.close = () => {
      close();
      D.getTracks().forEach((z) => z.stop());
    };
    return W;
  } catch {
    return meter(o);
  }
}
const levelPct = (o) =>
  Math.max(0, Math.min(100, ((20 * Math.log10(Math.max(o, 0.00001)) + 60) / 60) * 100));
export function pickMic({ reason: reason } = {}) {
  return new Promise(async (l) => {
    let D = [];
    try {
      D = await micList();
    } catch (error) {
      toast('Нет доступа к микрофону', error.message, 'error');
      return l(null);
    }
    if (!D.length)
      return (
        toast('Микрофоны не найдены', 'Подключите микрофон и попробуйте ещё раз', 'warning'),
        l(null)
      );
    const W = savedMic() || 'default',
      J = [];
    let z = false;
    const P = (X) => {
        if (z) return;
        z = true;
        for (const F of J) {
          F.m?.close();
          F.s?.getTracks().forEach((U) => U.stop());
        }
        cancelAnimationFrame(j);
        l(X);
      },
      n = D.map((X) => {
        const micLvlFillElement = h('div', {
            class: 'mic-lvl-fill',
          }),
          U = h(
            'span',
            {
              class: 'tiny muted',
            },
            'проверяю…'
          ),
          f = h(
            'div',
            {
              class: ['mic-row', X.deviceId === W && 'active'],
              onClick: () => {
                saveMic(X.deviceId === 'default' ? '' : X.deviceId);
                P(X.deviceId);
                m.close();
              },
            },
            icon(X.deviceId === W ? 'circle-check' : 'mic', 16),
            h(
              'div',
              {
                class: 'grow',
                style: {
                  minWidth: 0,
                },
              },
              h(
                'div',
                {
                  class: 'ellipsis',
                },
                X.label || 'Микрофон'
              ),
              U
            ),
            h(
              'div',
              {
                class: 'mic-lvl',
              },
              micLvlFillElement
            )
          ),
          i = {
            d: X,
            bar: micLvlFillElement,
            note: U,
            s: null,
            m: null,
            max: 0,
          };
        J.push(i);
        navigator.mediaDevices
          .getUserMedia({
            audio: {
              ...RAW,
              deviceId: {
                exact: X.deviceId,
              },
            },
          })
          .then((M) => {
            if (z) return M.getTracks().forEach((I) => I.stop());
            i.s = M;
            i.m = meter(M);
          })
          .catch(() => {
            i.note.textContent = 'не открывается';
          });
        return f;
      }),
      S = performance.now();
    let j = 0;
    const g = () => {
      for (const X of J) {
        if (!X.m) continue;
        const F = X.m.level();
        X.max = Math.max(X.max * 0.97, F);
        X.bar.style.width = levelPct(X.max) + '%';
        if (performance.now() - S > 1500)
          X.note.textContent = !X.m.heard
            ? 'звук не идёт — этот не подойдёт'
            : X.max > 0.02
              ? 'слышит вас'
              : 'тихо — скажите что-нибудь';
      }
      j = requestAnimationFrame(g);
    };
    j = requestAnimationFrame(g);
    const m = modal({
      title: 'Микрофон для записи',
      icon: 'mic',
      onClose: () => P(null),
      body: h(
        'div',
        {
          class: 'col',
          style: {
            gap: '8px',
            minWidth: '420px',
            maxWidth: '520px',
          },
        },
        reason
          ? h(
              'div',
              {
                class: 'banner warn',
              },
              icon('alert-triangle'),
              reason
            )
          : null,
        h(
          'div',
          {
            class: 'small muted',
          },
          'Скажите что-нибудь: у нужного микрофона полоска будет двигаться. Нажмите на него, чтобы выбрать.'
        ),
        h(
          'div',
          {
            class: 'col',
            style: {
              gap: '4px',
            },
          },
          n
        )
      ),
      actions: [
        {
          label: 'Отмена',
        },
      ],
    });
  });
}
export const silentMicText = (o) =>
  'Микрофон «' +
  (o || 'по умолчанию') +
  '» не передаёт звук — запись получается пустой. Выберите другой микрофон.';
