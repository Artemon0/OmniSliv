import { h, clear, pageHead, tabs } from '../ui.js';
import { mixerView } from '../audio-mixer.js';
import { voicePane } from './audio-voice.js';
import { padPane } from './audio-pad.js';
import { translatePane } from './audio-translate.js';
import { OS } from '../registry.js';
import { linuxAudio } from './audio-linux.js';
const ALL_TABS = [
    ['mixer', 'Микшер', 'sliders-vertical'],
    ['voice', 'Войсченджер', 'audio-lines'],
    ['translate', 'Живой перевод', 'languages'],
    ['pad', 'Саундпад', 'layout-grid'],
  ],
  TABS = OS === 'win' ? ALL_TABS : OS === 'linux'
    ? [ALL_TABS[0], ['speech', 'Озвучка', 'volume-2'], ALL_TABS[3]] : [ALL_TABS[0]];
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
  if (o === 'pad' && OS === 'win') panes.pad.view.load().catch(console.error);
  if (o !== 'speech') panes.speech?.view?.pause();
  if (o !== 'pad') panes.speech?.view?.stop();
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
    if (OS === 'linux') {
      panes.speech = { root: D() };
      panes.speech.view = linuxAudio(panes.speech.root, panes.pad.root);
    }
    tabsEl = tabs(TABS, tab, (J) => select(J));
    clear(
      root,
      pageHead(
        'audio-waveform',
        'Аудио-студия',
        OS === 'win'
          ? 'Громкость и устройства каждого приложения, изменение голоса для Discord/Telegram/игр и саундпад — на одном звуковом движке'
          : 'Микшер PulseAudio / PipeWire, локальная озвучка текста и воспроизведение звуков'
      ),
      tabsEl,
      panes.mixer.root,
      panes.speech?.root,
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
    panes.speech?.view?.pause();
    panes.speech?.view?.stop();
  },
};
