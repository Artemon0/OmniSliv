const URL_RX = /\b(?:https?:\/\/|www\.)[^\s<>"'`«»]+/gi;
export function extractUrls(o) {
  const l = [];
  for (let D of String(o || '').match(URL_RX) || []) {
    for (;;) {
      const J = D.at(-1);
      if (/[.,;:!?'"»]/.test(J)) D = D.slice(0, -1);
      else {
        if (J === ')' && (D.match(/\(/g) || []).length < (D.match(/\)/g) || []).length)
          D = D.slice(0, -1);
        else break;
      }
    }
    const W = normalizeUrl(D);
    if (W && !l.includes(W)) l.push(W);
  }
  return l;
}
export function normalizeUrl(o) {
  o = String(o || '').trim();
  if (!o) return null;
  if (o.startsWith('//')) o = 'https:' + o;
  if (!/^[a-z][a-z0-9+.-]*:\/\//i.test(o)) {
    if (!/^(www\.)?[a-zа-яё0-9-]+(\.[a-zа-яё0-9-]+)*\.[a-zа-яё]{2,}(:\d+)?([/?#]\S*)?$/i.test(o))
      return null;
    o = 'https://' + o;
  }
  try {
    const url = new URL(o);
    return /^https?:$/.test(url.protocol) && url.hostname ? url.href : null;
  } catch {
    return null;
  }
}
export const isSingleUrl = (o) => /^(https?:\/\/|www\.)\S+$/i.test(String(o || '').trim());
function seconds(o) {
  if (!o) return 0;
  if (/^\d+$/.test(o)) return +o;
  const l = String(o).match(/^(?:(\d+)h)?(?:(\d+)m)?(?:(\d+)s)?$/);
  return l ? (+l[1] || 0) * 3600 + (+l[2] || 0) * 60 + (+l[3] || 0) : 0;
}
const TWITCH_RESERVED = new Set([
  'directory',
  'videos',
  'p',
  'settings',
  'downloads',
  'jobs',
  'turbo',
  'search',
  'subscriptions',
  'inventory',
  'wallet',
  'drops',
  'friends',
  'messages',
]);
export function detectEmbed(o) {
  let l;
  try {
    l = new URL(o);
  } catch {
    return null;
  }
  const D = l.hostname.toLowerCase().replace(/^(www\.|m\.|mobile\.)/, ''),
    pathname = l.pathname,
    searchParams = l.searchParams;
  if (
    D === 'youtu.be' ||
    D === 'youtube.com' ||
    D === 'music.youtube.com' ||
    D === 'youtube-nocookie.com'
  ) {
    const z = pathname.match(/^\/(shorts|embed|live|v)\/([\w-]{6,})/),
      P = D === 'youtu.be' ? pathname.slice(1).split('/')[0] : searchParams.get('v') || z?.[2],
      n = searchParams.get('list'),
      S = seconds(searchParams.get('t') || searchParams.get('start')),
      j = '' + (S ? '&start=' + S : '') + (n ? '&list=' + encodeURIComponent(n) : '');
    if (P && /^[\w-]{6,}$/.test(P) && P !== 'videoseries')
      return {
        provider: 'youtube',
        name: 'YouTube',
        id: P,
        embed: 'https://www.youtube-nocookie.com/embed/' + P + '?autoplay=1&rel=0' + j,
        thumb: 'https://i.ytimg.com/vi/' + P + '/hqdefault.jpg',
        vertical: z?.[1] === 'shorts',
      };
    if (n)
      return {
        provider: 'youtube',
        name: 'YouTube',
        id: n,
        embed:
          'https://www.youtube-nocookie.com/embed/videoseries?list=' +
          encodeURIComponent(n) +
          '&autoplay=1',
      };
    return null;
  }
  if (D === 'vimeo.com' || D === 'player.vimeo.com') {
    const g = pathname.match(
      /^\/(?:video\/|channels\/[\w-]+\/|groups\/[\w-]+\/videos\/|album\/\d+\/video\/)?(\d{5,})(?:\/([\da-f]{6,}))?/
    );
    if (!g) return null;
    const x = g[2] || searchParams.get('h');
    return {
      provider: 'vimeo',
      name: 'Vimeo',
      id: g[1],
      embed: 'https://player.vimeo.com/video/' + g[1] + '?autoplay=1' + (x ? '&h=' + x : ''),
    };
  }
  if (D === 'twitch.tv' || D === 'clips.twitch.tv' || D === 'player.twitch.tv') {
    const X = 'parent=localhost';
    if (D === 'clips.twitch.tv') {
      const U = searchParams.get('clip') || pathname.split('/').filter(Boolean).pop();
      return U
        ? {
            provider: 'twitch',
            name: 'Twitch',
            id: U,
            embed:
              'https://clips.twitch.tv/embed?clip=' + encodeURIComponent(U) + '&' + X + '&autoplay=true',
          }
        : null;
    }
    if (D === 'player.twitch.tv') {
      const f = searchParams.get('video'),
        i = searchParams.get('channel');
      if (f)
        return {
          provider: 'twitch',
          name: 'Twitch',
          id: f,
          embed: 'https://player.twitch.tv/?video=' + encodeURIComponent(f) + '&' + X + '&autoplay=true',
        };
      if (i)
        return {
          provider: 'twitch',
          name: 'Twitch',
          id: i,
          embed:
            'https://player.twitch.tv/?channel=' + encodeURIComponent(i) + '&' + X + '&autoplay=true',
        };
      return null;
    }
    let F = pathname.match(/^\/videos\/(\d+)/);
    if (F)
      return {
        provider: 'twitch',
        name: 'Twitch',
        id: F[1],
        embed: 'https://player.twitch.tv/?video=v' + F[1] + '&' + X + '&autoplay=true',
      };
    F = pathname.match(/^\/[\w-]+\/clip\/([\w-]+)/);
    if (F)
      return {
        provider: 'twitch',
        name: 'Twitch',
        id: F[1],
        embed: 'https://clips.twitch.tv/embed?clip=' + F[1] + '&' + X + '&autoplay=true',
      };
    F = pathname.match(/^\/(\w{3,25})\/?$/);
    if (F && !TWITCH_RESERVED.has(F[1].toLowerCase()))
      return {
        provider: 'twitch',
        name: 'Twitch',
        id: F[1],
        embed: 'https://player.twitch.tv/?channel=' + F[1] + '&' + X + '&autoplay=true',
      };
    return null;
  }
  if (D === 'vk.com' || D === 'vk.ru' || D === 'vkvideo.ru' || D === 'vk.video') {
    if (pathname === '/video_ext.php' && searchParams.get('oid') && searchParams.get('id'))
      return {
        provider: 'vk',
        name: 'VK Видео',
        id: searchParams.get('oid') + '_' + searchParams.get('id'),
        embed: l.href.replace(/^http:/, 'https:'),
      };
    const s = (pathname + ' ' + (searchParams.get('z') || '')).match(/(?:video|clip)(-?\d+)_(\d+)/);
    if (!s) return null;
    return {
      provider: 'vk',
      name: 'VK Видео',
      id: s[1] + '_' + s[2],
      embed: 'https://vk.com/video_ext.php?oid=' + s[1] + '&id=' + s[2] + '&hd=2&autoplay=1',
      vertical: /clip/.test(pathname),
    };
  }
  if (D === 'rutube.ru') {
    const M = pathname.match(/^\/(?:video|shorts|play\/embed)\/(?:private\/)?([\da-f]{32})/i);
    if (!M) return null;
    const I = searchParams.get('p');
    return {
      provider: 'rutube',
      name: 'Rutube',
      id: M[1],
      embed: 'https://rutube.ru/play/embed/' + M[1] + (I ? '?p=' + encodeURIComponent(I) : ''),
      vertical: pathname.startsWith('/shorts'),
    };
  }
  if (D === 'tiktok.com') {
    const y = pathname.match(/\/(?:video|embed\/v2|player\/v1|v)\/(\d{8,})/);
    if (!y) return null;
    return {
      provider: 'tiktok',
      name: 'TikTok',
      id: y[1],
      embed: 'https://www.tiktok.com/player/v1/' + y[1] + '?autoplay=1&rel=0',
      vertical: true,
    };
  }
  if (D === 'dailymotion.com' || D === 'dai.ly') {
    const H =
      D === 'dai.ly' ? pathname.match(/^\/(\w+)/) : pathname.match(/^\/(?:embed\/)?video\/(\w+)/);
    if (!H) return null;
    return {
      provider: 'dailymotion',
      name: 'Dailymotion',
      id: H[1],
      embed: 'https://www.dailymotion.com/embed/video/' + H[1] + '?autoplay=1',
      thumb: 'https://www.dailymotion.com/thumbnail/video/' + H[1],
    };
  }
  return null;
}
export const isShortLink = (o) => {
  try {
    return /^(vm|vt)\.tiktok\.com$|^clck\.ru$|^bit\.ly$|^t\.co$|^goo\.gl$|^tinyurl\.com$/.test(
      new URL(o).hostname
    );
  } catch {
    return false;
  }
};
