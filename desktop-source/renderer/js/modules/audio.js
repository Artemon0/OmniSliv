import { h, clear, pageHead, tabs } from '../ui.js';
import { mixerView } from '../audio-mixer.js';
import { voicePane } from './audio-voice.js';
import { padPane } from './audio-pad.js';
import { translatePane } from './audio-translate.js';
import { OS } from '../registry.js';
const ALL_TABS = [
    ['mixer', 'Микшер', 'sliders-vertical'],
    ['voice', 'Войсченджер', 'audio-lines'],
    ['translate', 'Живой перевод', 'languages'],
    ['pad', 'Саундпад', 'layout-grid'],
  ],
  TABS = OS === 'win' ? ALL_TABS : ALL_TABS.filter(([o]) => o === 'mixer');
let tab = 'mixer';
try {
  tab = localStorage.getItem('audio-tab') || 'mixer';
} catch {}
let panes = {},
  active = false,
  tabsEl;
function select(o) {
  if (!TABS.some(([l]) => l === o)) o = 'mixer';
  tab = o;
  try {
    localStorage.setItem('audio-tab', o);
  } catch {}
  for (const [l, D] of Object.entries(panes)) D.root.classList.toggle('hidden', l !== o);
  tabsEl?.set(o);
  if (o === 'mixer' && active) panes.mixer.view.show();
  else panes.mixer.view.hide();
  if (o === 'voice') panes.voice.view.load().catch(console.error);
  if (o === 'pad') panes.pad.view.load().catch(console.error);
  if (o === 'translate') panes.translate.view.load().catch(console.error);
}
export default {
  async mount(root, { params: params } = {}) {
    const D = () =>
      h('div', {
        class: 'hidden',
      });
    panes = {
      mixer: {
        root: D(),
      },
      voice: {
        root: D(),
      },
      translate: {
        root: D(),
      },
      pad: {
        root: D(),
      },
    };
    panes.mixer.view = mixerView(panes.mixer.root);
    if (OS === 'win')
      ((panes.voice.view = voicePane(panes.voice.root)),
        (panes.pad.view = padPane(panes.pad.root)),
        (panes.translate.view = translatePane(panes.translate.root)));
    else {
      const W = {
        load: async () => {},
      };
      panes.voice.view = W;
      panes.pad.view = W;
      panes.translate.view = W;
    }
    tabsEl = tabs(TABS, tab, (J) => select(J));
    clear(
      root,
      pageHead(
        'audio-waveform',
        'Аудио-студия',
        OS === 'win'
          ? 'Громкость и устройства каждого приложения, изменение голоса для Discord/Telegram/игр и саундпад — на одном звуковом движке'
          : 'Громкость и устройства каждого приложения (PulseAudio / PipeWire). Войсченджер и саундпад пока есть только в Windows'
      ),
      tabsEl,
      panes.mixer.root,
      panes.voice.root,
      panes.translate.root,
      panes.pad.root
    );
    active = true;
    select(params?.tab || tab);
  },
  show(params) {
    active = true;
    select(params?.tab || tab);
  },
  hide() {
    active = false;
    panes.mixer?.view.hide();
  },
};
