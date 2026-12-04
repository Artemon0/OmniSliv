// Статистика игр в userData/stats.json: сколько играли, сколько с ускорением, пинг, потери.
// Хранится по дням (локальная дата), чтобы легко собрать неделю. Старше 180 дней — удаляется.
const fs = require('fs');
const path = require('path');

const KEEP_DAYS = 180;
const DAY = 86400000;

let file = null;
let data = { days: {}, lastPlayed: {}, weekSeen: null };
let dirty = false;

const pad = (n) => String(n).padStart(2, '0');
const dayKey = (t) => {
  const d = new Date(t);
  return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}`;
};
// Понедельник недели, в которую попадает t (00:00 по местному времени).
function weekStart(t) {
  const d = new Date(t);
  d.setHours(0, 0, 0, 0);
  d.setDate(d.getDate() - ((d.getDay() + 6) % 7));
  return d.getTime();
}

function init(userData) {
  file = path.join(userData, 'stats.json');
  try {
    data = { ...data, ...JSON.parse(fs.readFileSync(file, 'utf8')) };
  } catch {}
}

function save() {
  if (!dirty || !file) return;
  const cutoff = dayKey(Date.now() - KEEP_DAYS * DAY);
  for (const k of Object.keys(data.days)) if (k < cutoff) delete data.days[k];
  fs.mkdirSync(path.dirname(file), { recursive: true });
  fs.writeFileSync(file, JSON.stringify(data));
  dirty = false;
}

function rec(id, t = Date.now()) {
  const day = (data.days[dayKey(t)] ||= {});
  return (day[id] ||= { play: 0, boost: 0, pingSum: 0, pingN: 0, directSum: 0, directN: 0, lossSum: 0, lossN: 0, bytes: 0, rescued: 0 });
}

// Раз в несколько секунд: какие игры запущены и что с ними. sec — сколько секунд прошло.
// sample: { id, boosted, ping, direct, loss, bytes, rescued }
function tick(sec, samples) {
  const now = Date.now();
  for (const s of samples) {
    const r = rec(s.id, now);
    r.play += sec;
    if (s.boosted) r.boost += sec;
    if (s.ping != null) { r.pingSum += s.ping; r.pingN++; }
    if (s.direct != null) { r.directSum += s.direct; r.directN++; }
    if (s.loss != null) { r.lossSum += s.loss; r.lossN++; }
    r.bytes += s.bytes || 0;
    r.rescued += s.rescued || 0;
    data.lastPlayed[s.id] = now;
  }
  if (samples.length) dirty = true;
}

function touch(id) {
  data.lastPlayed[id] = Date.now();
  dirty = true;
}

// Последний запуск: наш учёт или Steam (LastPlayed в localconfig.vdf) — что позже.
function lastPlayed(id, steamTime) {
  return Math.max(data.lastPlayed[id] || 0, steamTime || 0) || null;
}

// Сводка за неделю: offset 0 — текущая, 1 — прошлая.
function week(offset, nameOf) {
  const from = weekStart(Date.now()) - offset * 7 * DAY;
  const days = [];
  const games = {};
  const total = { play: 0, boost: 0, pingSum: 0, pingN: 0, directSum: 0, directN: 0, lossSum: 0, lossN: 0, bytes: 0, rescued: 0 };
  for (let i = 0; i < 7; i++) {
    // +12 ч: так переход на летнее время не сдвигает день.
    const key = dayKey(from + i * DAY + 12 * 3600000);
    const day = data.days[key] || {};
    let play = 0;
    let boost = 0;
    for (const [id, r] of Object.entries(day)) {
      play += r.play;
      boost += r.boost;
      const g = (games[id] ||= { id, play: 0, boost: 0, pingSum: 0, pingN: 0, directSum: 0, directN: 0 });
      for (const k of Object.keys(total)) {
        total[k] += r[k] || 0;
        if (k in g) g[k] += r[k] || 0;
      }
    }
    days.push({ date: key, play, boost });
  }
  const avg = (sum, n) => (n ? Math.round(sum / n) : null);
  const ping = avg(total.pingSum, total.pingN);
  const direct = avg(total.directSum, total.directN);
  return {
    from,
    to: from + 7 * DAY - 1,
    play: total.play,
    boost: total.boost,
    ping,
    direct,
    gain: ping != null && direct != null ? direct - ping : null,
    loss: total.lossN ? Math.round((total.lossSum / total.lossN) * 10) / 10 : null,
    bytes: total.bytes,
    rescued: total.rescued,
    days,
    top: Object.values(games)
      .sort((a, b) => b.play - a.play)
      .slice(0, 6)
      .map((g) => ({ id: g.id, name: nameOf(g.id), play: g.play, boost: g.boost, ping: avg(g.pingSum, g.pingN) })),
  };
}

// Итоги прошлой недели показываем один раз — в первый запуск новой недели.
function weekToShow() {
  const current = weekStart(Date.now());
  if (data.weekSeen === current) return false;
  data.weekSeen = current;
  dirty = true;
  return true;
}

module.exports = { init, save, tick, touch, lastPlayed, week, weekToShow, weekStart };
