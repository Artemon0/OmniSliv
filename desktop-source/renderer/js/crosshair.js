import { drawCrosshair, extent, isAnimated } from './crosshair-draw.js';
const canvas = document.getElementById('c'),
  ctx = canvas.getContext('2d');
let style = null,
  center = null,
  raf = 0,
  reported = 0;
const t0 = performance.now();
function fit() {
  const o = Math.round(window.innerWidth * window.devicePixelRatio),
    l = Math.round(window.innerHeight * window.devicePixelRatio);
  (canvas.width !== o || canvas.height !== l) && ((canvas.width = o), (canvas.height = l));
}
function frame() {
  raf = 0;
  fit();
  ctx.clearRect(0, 0, canvas.width, canvas.height);
  if (style) {
    const o = center ? center.x : Math.floor(canvas.width / 2),
      l = center ? center.y : Math.floor(canvas.height / 2);
    drawCrosshair(ctx, o, l, style, (performance.now() - t0) / 1000);
    if (isAnimated(style)) raf = requestAnimationFrame(frame);
  }
}
const redraw = () => {
  if (!raf) raf = requestAnimationFrame(frame);
};
window.omni.on('crosshair:style', (o) => {
  style = o?.style || null;
  center = o?.center || null;
  const l = 2 * extent(style || {}) + 4;
  l !== reported && ((reported = l), window.omni.invoke('crosshair:size', l));
  raf && (cancelAnimationFrame(raf), (raf = 0));
  redraw();
});
window.addEventListener('resize', redraw);
window.omni.invoke('crosshair:ready');
