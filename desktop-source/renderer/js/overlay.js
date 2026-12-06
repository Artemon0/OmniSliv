import { h, icon, keyOf, drawArrow } from './ui.js';

const omni = window.omni;
const bg = document.getElementById('bg');
const fg = document.getElementById('fg');
const lens = document.getElementById('lens');
let lastClosedSession = 0;
let activeOverlay;

omni.on('overlay:reset', (session) => {
  lastClosedSession = Math.max(lastClosedSession, session);
  if (activeOverlay?.session === session) activeOverlay.controller.abort();
});

// Держим страницу загруженной. Закрытие освобождает снимок и обработчики текущего режима.
for (;;) {
  const payload = await omni.invoke('overlay:init');
  if (!payload) break;
  if (payload.session <= lastClosedSession) continue;
  const controller = new AbortController();
  activeOverlay = { session: payload.session, controller };
  const closed = new Promise((resolve) => controller.signal.addEventListener('abort', resolve, { once: true }));
  try {
    startOverlay(payload, controller.signal);
    await closed;
  } catch (error) {
    console.error('overlay', error);
    await omni.invoke('overlay:close', payload.session);
    controller.abort();
  } finally {
    activeOverlay = undefined;
    lens.style.display = 'none';
    document.querySelectorAll('.hint, .frame, .mk-bar, .txt-in, .marker-preview').forEach((element) => element.remove());
    for (const canvas of [bg, fg]) {
      canvas.width = 1;
      canvas.height = 1;
    }
  }
}

function startOverlay(payload, signal) {
  const viewportWidth = innerWidth;
  const viewportHeight = innerHeight;
  const dpr = devicePixelRatio || 1;
  for (const canvas of [bg, fg]) {
    canvas.width = Math.round(viewportWidth * dpr);
    canvas.height = Math.round(viewportHeight * dpr);
  }
  const bctx = bg.getContext('2d');
  const ctx = fg.getContext('2d');
  ctx.setTransform(dpr, 0, 0, dpr, 0, 0);

  const shot = decodeScreenshot(payload.image);
  const shotCanvas = shot?.canvas;
  const scaleX = shot ? shot.w / viewportWidth : dpr;
  const scaleY = shot ? shot.h / viewportHeight : dpr;

  const listen = (target, event, listener) => target.addEventListener(event, listener, { signal });
  const invokeOverlay = (channel, ...args) => omni.invoke(channel, payload.session, ...args);
  const onOverlay = (channel, listener) => {
    const unsubscribe = omni.on(channel, (session, ...args) => {
      if (session === payload.session) listener(...args);
    });
    signal.addEventListener('abort', unsubscribe, { once: true });
  };

  function drawBackground(visible = true) {
    bctx.clearRect(0, 0, bg.width, bg.height);
    if (visible && shotCanvas) bctx.drawImage(shotCanvas, 0, 0, bg.width, bg.height);
  }
  function pixel(x, y) {
    if (!shot) return [0, 0, 0];
    const column = Math.max(0, Math.min(shot.w - 1, Math.round(x)));
    const row = Math.max(0, Math.min(shot.h - 1, Math.round(y)));
    const offset = (row * shot.w + column) * 4;
    return [shot.px[offset], shot.px[offset + 1], shot.px[offset + 2]];
  }
  const hex = (rgb) => '#' + rgb.map((value) => value.toString(16).padStart(2, '0')).join('').toUpperCase();
  const close = () => invokeOverlay('overlay:close');
  const hint = (text) => document.body.appendChild(h('div', { class: 'hint' }, text));

  listen(window, 'keydown', (event) => {
    if (event.key === 'Escape' && !document.querySelector('.txt-in')) close();
  });
  listen(window, 'contextmenu', (event) => {
    event.preventDefault();
    if (payload.mode !== 'marker') close();
  });
  let lastFocusRequest = 0;
  listen(window, 'mousemove', () => {
    if (document.hasFocus() || Date.now() - lastFocusRequest < 300) return;
    lastFocusRequest = Date.now();
    invokeOverlay('overlay:focus');
  });

  if (payload.mode === 'picker') picker();
  else if (payload.mode === 'ruler') ruler();
  else if (payload.mode === 'ocr' || payload.mode === 'ocrlive') ocrRegion();
  else marker();

  onOverlay('overlay:shown', () => {
    requestAnimationFrame(() => requestAnimationFrame(() => {
      if (!signal.aborted) invokeOverlay('overlay:painted');
    }));
  });
  invokeOverlay('overlay:ready');

  function picker() {
    drawBackground();
    const lensElement = document.getElementById('lens'),
      canvas = lensElement.querySelector('canvas'),
      lensContext = canvas.getContext('2d'),
      swElement = lensElement.querySelector('.sw'),
      txtElement = lensElement.querySelector('.txt');
    let sampleSize = 11,
      cursorX = payload.cursor?.x ?? viewportWidth / 2,
      cursorY = payload.cursor?.y ?? viewportHeight / 2;
    lensElement.style.display = payload.cursor ? 'flex' : 'none';
    if (payload.active)
      hint(
        'Клик — копировать HEX · Shift+клик — RGB · колесо — масштаб · стрелки — точная наводка · Esc — выход'
      );
    const renderLens = () => {
      const imageX = cursorX * scaleX,
        imageY = cursorY * scaleY,
        gridSize = sampleSize | 1,
        cellSize = canvas.width / gridSize;
      lensContext.imageSmoothingEnabled = false;
      lensContext.clearRect(0, 0, canvas.width, canvas.height);
      for (let column = 0; column < gridSize; column++)
        for (let row = 0; row < gridSize; row++) {
          const sample = pixel(imageX - (gridSize >> 1) + column, imageY - (gridSize >> 1) + row);
          lensContext.fillStyle = 'rgb(' + sample[0] + ',' + sample[1] + ',' + sample[2] + ')';
          lensContext.fillRect(column * cellSize, row * cellSize, Math.ceil(cellSize), Math.ceil(cellSize));
        }
      lensContext.strokeStyle = 'rgba(255,255,255,.9)';
      lensContext.lineWidth = 2;
      lensContext.strokeRect((gridSize >> 1) * cellSize, (gridSize >> 1) * cellSize, cellSize, cellSize);
      lensContext.strokeStyle = 'rgba(0,0,0,.6)';
      lensContext.lineWidth = 1;
      lensContext.strokeRect((gridSize >> 1) * cellSize - 1, (gridSize >> 1) * cellSize - 1, cellSize + 2, cellSize + 2);
      const color = pixel(imageX, imageY);
      swElement.style.background = hex(color);
      txtElement.textContent =
        hex(color) + '  rgb(' + color.join(', ') + ')  ' + Math.round(imageX) + ',' + Math.round(imageY);
      const lensWidth = lensElement.offsetWidth || 190,
        lensHeight = lensElement.offsetHeight || 210;
      let left = cursorX + 24,
        top = cursorY + 24;
      if (left + lensWidth > viewportWidth) left = cursorX - lensWidth - 24;
      if (top + lensHeight > viewportHeight) top = cursorY - lensHeight - 24;
      left = Math.max(4, Math.min(viewportWidth - lensWidth - 4, left));
      top = Math.max(4, Math.min(viewportHeight - lensHeight - 4, top));
      lensElement.style.left = left + 'px';
      lensElement.style.top = top + 'px';
    };
    listen(window, 'mousemove', (event) => {
      cursorX = event.clientX;
      cursorY = event.clientY;
      lensElement.style.display = 'flex';
      renderLens();
    });
    listen(document, 'mouseleave', () => {
      lensElement.style.display = 'none';
    });
    listen(window, 'wheel', (event) => {
      sampleSize = Math.max(5, Math.min(41, sampleSize + (event.deltaY > 0 ? 2 : -2)));
      renderLens();
    });
    listen(window, 'keydown', (event) => {
      const step = event.shiftKey ? 10 : 1;
      switch (event.key) {
        case 'ArrowLeft': cursorX -= step / scaleX; break;
        case 'ArrowRight': cursorX += step / scaleX; break;
        case 'ArrowUp': cursorY -= step / scaleY; break;
        case 'ArrowDown': cursorY += step / scaleY; break;
        case 'Enter': return copyColor(event.shiftKey);
        default: return;
      }
      renderLens();
    });
    listen(window, 'click', (event) => copyColor(event.shiftKey));
    renderLens();
    async function copyColor(forceRgb) {
      const color = pixel(cursorX * scaleX, cursorY * scaleY),
        format = forceRgb ? 'rgb' : payload.picker?.format || 'hex',
        [red, green, blue] = color;
      let value = hex(color);
      if (format === 'rgb') value = 'rgb(' + red + ', ' + green + ', ' + blue + ')';
      if (format === 'hsl') {
        const max = Math.max(red, green, blue) / 255,
          min = Math.min(red, green, blue) / 255,
          lightness = (max + min) / 2;
        let hue = 0,
          saturation = 0;
        if (max !== min) {
          const delta = max - min;
          saturation = lightness > 0.5 ? delta / (2 - max - min) : delta / (max + min);
          const redRatio = red / 255,
            greenRatio = green / 255,
            blueRatio = blue / 255;
          hue = (max === redRatio ? (greenRatio - blueRatio) / delta + (greenRatio < blueRatio ? 6 : 0) : max === greenRatio ? (blueRatio - redRatio) / delta + 2 : (redRatio - greenRatio) / delta + 4) * 60;
        }
        value = 'hsl(' + Math.round(hue) + ', ' + Math.round(saturation * 100) + '%, ' + Math.round(lightness * 100) + '%)';
      }
      await window.omni.invoke('clipboard:write', value);
      if (signal.aborted) return;
      window.omni.invoke('overlay:picked', hex(color));
      close();
    }
  }
  function ruler() {
    drawBackground();
    let threshold = 18,
      mode = 'auto',
      dragStart = null,
      measurement = '',
      cursorX = payload.cursor?.x ?? null,
      cursorY = payload.cursor?.y ?? null;
    if (payload.active)
      hint(
        'Наведите — поиск краёв · зажмите и тяните — прямоугольник · колесо — чувствительность · C — копировать размер · Esc — выход'
      );
    const colorDistance = (first, second) => Math.abs(first[0] - second[0]) + Math.abs(first[1] - second[1]) + Math.abs(first[2] - second[2]),
      countMatchingPixels = (x, y, stepX, stepY) => {
        const initialColor = pixel(x, y);
        let distance = 0,
          column = x,
          row = y;
        while (true) {
          column += stepX;
          row += stepY;
          if (column < 0 || row < 0 || column >= (shot?.w || 0) || row >= (shot?.h || 0)) break;
          if (colorDistance(pixel(column, row), initialColor) > threshold) break;
          distance++;
        }
        return distance;
      },
      drawLabel = (text, x, y) => {
        ctx.font = '600 12px Segoe UI';
        const labelWidth = ctx.measureText(text).width + 12;
        ctx.fillStyle = 'rgba(15,17,23,.92)';
        ctx.beginPath();
        ctx.roundRect(x - labelWidth / 2, y - 11, labelWidth, 22, 6);
        ctx.fill();
        ctx.fillStyle = '#fff';
        ctx.textAlign = 'center';
        ctx.textBaseline = 'middle';
        ctx.fillText(text, x, y + 1);
      },
      drawLine = (x1, y1, x2, y2) => {
        ctx.strokeStyle = '#ff3b8d';
        ctx.lineWidth = 1;
        ctx.beginPath();
        ctx.moveTo(x1, y1);
        ctx.lineTo(x2, y2);
        ctx.stroke();
      };
    function redraw() {
      ctx.clearRect(0, 0, viewportWidth, viewportHeight);
      if (cursorX == null) return;
      if (dragStart) {
        const left = Math.min(dragStart.x, cursorX),
          top = Math.min(dragStart.y, cursorY),
          width = Math.abs(cursorX - dragStart.x),
          height = Math.abs(cursorY - dragStart.y);
        ctx.fillStyle = 'rgba(124,92,255,.15)';
        ctx.fillRect(left, top, width, height);
        ctx.strokeStyle = '#7c5cff';
        ctx.lineWidth = 1;
        ctx.strokeRect(left + 0.5, top + 0.5, width, height);
        const pixelWidth = Math.round(width * scaleX),
          pixelHeight = Math.round(height * scaleY);
        measurement = pixelWidth + ' × ' + pixelHeight;
        drawLabel(pixelWidth + ' × ' + pixelHeight + ' px', left + width / 2, top + height + 18 > viewportHeight ? top - 16 : top + height + 16);
        return;
      }
      const imageX = Math.round(cursorX * scaleX),
        imageY = Math.round(cursorY * scaleY),
        leftPixels = countMatchingPixels(imageX, imageY, -1, 0),
        rightPixels = countMatchingPixels(imageX, imageY, 1, 0),
        topPixels = countMatchingPixels(imageX, imageY, 0, -1),
        bottomPixels = countMatchingPixels(imageX, imageY, 0, 1),
        toCssPixels = (pixels, scale) => pixels / scale,
        left = cursorX - toCssPixels(leftPixels, scaleX),
        right = cursorX + toCssPixels(rightPixels + 1, scaleX),
        top = cursorY - toCssPixels(topPixels, scaleY),
        bottom = cursorY + toCssPixels(bottomPixels + 1, scaleY);
      drawLine(left, cursorY + 0.5, right, cursorY + 0.5);
      drawLine(cursorX + 0.5, top, cursorX + 0.5, bottom);
      for (const [x1, y1, x2, y2] of [
        [left, cursorY - 4, left, cursorY + 4],
        [right, cursorY - 4, right, cursorY + 4],
        [cursorX - 4, top, cursorX + 4, top],
        [cursorX - 4, bottom, cursorX + 4, bottom],
      ])
        drawLine(x1, y1, x2, y2);
      const width = leftPixels + rightPixels + 1,
        height = topPixels + bottomPixels + 1;
      measurement = width + ' × ' + height;
      drawLabel(width + ' × ' + height, cursorX + 50, cursorY - 18);
    }
    listen(window, 'mousemove', (event) => {
      cursorX = event.clientX;
      cursorY = event.clientY;
      redraw();
    });
    listen(window, 'mousedown', (event) => {
      event.button === 0 &&
        ((dragStart = {
          x: event.clientX,
          y: event.clientY,
        }),
        redraw());
    });
    listen(window, 'mouseup', () => {
      if (dragStart && Math.abs(cursorX - dragStart.x) < 3 && Math.abs(cursorY - dragStart.y) < 3) dragStart = null;
      redraw();
      dragStart = null;
    });
    listen(window, 'wheel', (event) => {
      threshold = Math.max(0, Math.min(200, threshold + (event.deltaY > 0 ? 6 : -6)));
      redraw();
    });
    listen(document, 'mouseleave', () => {
      cursorX = null;
      dragStart = null;
      redraw();
    });
    listen(window, 'keydown', (event) => {
      if (keyOf(event) === 'c') window.omni.invoke('clipboard:write', measurement);
    });
    redraw();
  }
  function ocrRegion() {
    drawBackground();
    let dragStart = null,
      cursorX = payload.cursor?.x ?? null,
      cursorY = payload.cursor?.y ?? null;
    if (payload.active)
      hint(
        payload.mode === 'ocrlive'
          ? 'Выделите область, которую переводить постоянно (субтитры, чат игры) · Esc — отмена'
          : 'Выделите текст для перевода · Esc — отмена'
      );
    function redraw() {
      ctx.clearRect(0, 0, viewportWidth, viewportHeight);
      ctx.fillStyle = 'rgba(8,10,16,.45)';
      if (!dragStart) {
        ctx.fillRect(0, 0, viewportWidth, viewportHeight);
        return;
      }
      const left = Math.min(dragStart.x, cursorX),
        top = Math.min(dragStart.y, cursorY),
        width = Math.abs(cursorX - dragStart.x),
        height = Math.abs(cursorY - dragStart.y);
      ctx.fillRect(0, 0, viewportWidth, top);
      ctx.fillRect(0, top + height, viewportWidth, viewportHeight - top - height);
      ctx.fillRect(0, top, left, height);
      ctx.fillRect(left + width, top, viewportWidth - left - width, height);
      ctx.strokeStyle = '#7c5cff';
      ctx.lineWidth = 2;
      ctx.strokeRect(left, top, width, height);
    }
    listen(window, 'mousemove', (event) => {
      cursorX = event.clientX;
      cursorY = event.clientY;
      if (dragStart) redraw();
    });
    listen(window, 'mousedown', (event) => {
      event.button === 0 &&
        ((dragStart = {
          x: event.clientX,
          y: event.clientY,
        }),
        (cursorX = event.clientX),
        (cursorY = event.clientY),
        redraw());
    });
    listen(window, 'mouseup', (event) => {
      if (!dragStart || event.button !== 0) return;
      const left = Math.min(dragStart.x, cursorX),
        top = Math.min(dragStart.y, cursorY),
        width = Math.abs(cursorX - dragStart.x),
        height = Math.abs(cursorY - dragStart.y);
      dragStart = null;
      if (width < 8 || height < 8) {
        redraw();
        return;
      }
      invokeOverlay('overlay:region', {
        x: payload.bounds.x + left,
        y: payload.bounds.y + top,
        width: width,
        height: height,
        live: payload.mode === 'ocrlive',
      });
    });
    redraw();
  }
  function marker() {
    let frozen = !!shotCanvas;
    drawBackground(frozen);
    const colors = ['#ff3b30', '#ff9500', '#ffcc00', '#34c759', '#00c7be', '#0a84ff', '#bf5af2', '#ffffff'];
    let tool = 'pen',
      color = colors[0],
      strokeWidth = 4,
      strokes = [],
      currentStroke = null;
    const frame = h('div', {
      class: 'frame',
    });
    document.body.appendChild(frame);
    const mkBarElement = h('div', {
      class: 'mk-bar',
    });
    document.body.appendChild(mkBarElement);
    const syncTools = () =>
      invokeOverlay('overlay:sync', {
        tool: tool,
        color: color,
        width: strokeWidth,
        frozen: frozen,
      });
    onOverlay('overlay:sync', (state) => {
      ({ tool: tool, color: color, width: strokeWidth } = state);
      state.frozen !== frozen && shotCanvas && ((frozen = state.frozen), drawBackground(frozen));
      renderToolbar(false);
    });
    const tools = [
      ['pen', 'pen-line', 'Перо (P)'],
      ['hl', 'highlighter', 'Маркер (H)'],
      ['arrow', 'move-up-right', 'Стрелка (A)'],
      ['rect', 'square', 'Прямоугольник (R)'],
      ['ellipse', 'circle', 'Эллипс (O)'],
      ['text', 'type', 'Текст (T)'],
      ['eraser', 'eraser', 'Ластик (E)'],
    ];
    function renderToolbar(broadcast = true) {
      if (broadcast) syncTools();
      mkBarElement.replaceChildren(
        ...tools.map(([id, iconName, title]) =>
          h(
            'button',
            {
              class: tool === id ? 'active' : '',
              title: title,
              onClick: () => {
                tool = id;
                renderToolbar();
              },
            },
            icon(iconName)
          )
        ),
        h('div', {
          class: 'sep',
        }),
        ...colors.map((swatch) =>
          h('span', {
            class: ['c', swatch === color && 'active'],
            style: {
              background: swatch,
            },
            onClick: () => {
              color = swatch;
              renderToolbar();
            },
          })
        ),
        h('div', {
          class: 'sep',
        }),
        h(
          'button',
          {
            title: 'Толще ]',
            onClick: () => {
              strokeWidth = Math.min(30, strokeWidth + 2);
              syncTools();
            },
          },
          icon('plus')
        ),
        h(
          'button',
          {
            title: 'Тоньше [',
            onClick: () => {
              strokeWidth = Math.max(1, strokeWidth - 2);
              syncTools();
            },
          },
          icon('minus')
        ),
        h('div', {
          class: 'sep',
        }),
        shotCanvas
          ? h(
              'button',
              {
                class: frozen ? 'active' : '',
                title: frozen
                  ? 'Экран заморожен (F) — нажмите для рисования поверх живого экрана'
                  : 'Заморозить экран (F)',
                onClick: toggleFreeze,
              },
              icon(frozen ? 'snowflake' : 'monitor-play')
            )
          : null,
        h(
          'button',
          {
            title: 'Отменить (Ctrl+Z)',
            onClick: () => {
              strokes.pop();
              redraw();
            },
          },
          icon('undo-2')
        ),
        h(
          'button',
          {
            title: 'Очистить (Del)',
            onClick: () => {
              strokes = [];
              redraw();
            },
          },
          icon('trash-2')
        ),
        h(
          'button',
          {
            title: 'Копировать снимок (Ctrl+C)',
            onClick: () => exportImage(false),
          },
          icon('copy')
        ),
        h(
          'button',
          {
            title: 'Сохранить снимок (Ctrl+S)',
            onClick: () => exportImage(true),
          },
          icon('save')
        ),
        h(
          'button',
          {
            title: 'Выйти (Esc)',
            onClick: close,
          },
          icon('x')
        )
      );
    }
    function toggleFreeze() {
      frozen = !frozen;
      drawBackground(frozen);
      renderToolbar();
    }
    function drawStroke(context, stroke) {
      context.save();
      context.strokeStyle = stroke.c;
      context.fillStyle = stroke.c;
      context.lineWidth = stroke.w;
      context.lineCap = 'round';
      context.lineJoin = 'round';
      stroke.t === 'hl' && ((context.globalAlpha = 0.35), (context.lineWidth = stroke.w * 4), (context.lineCap = 'square'));
      if (stroke.t === 'pen' || stroke.t === 'hl') {
        const pts = stroke.pts;
        context.beginPath();
        if (pts.length === 1) (context.arc(pts[0][0], pts[0][1], context.lineWidth / 2, 0, Math.PI * 2), context.fill());
        else {
          context.moveTo(pts[0][0], pts[0][1]);
          for (let index = 1; index < pts.length - 1; index++)
            context.quadraticCurveTo(
              pts[index][0],
              pts[index][1],
              (pts[index][0] + pts[index + 1][0]) / 2,
              (pts[index][1] + pts[index + 1][1]) / 2
            );
          context.lineTo(pts[pts.length - 1][0], pts[pts.length - 1][1]);
          context.stroke();
        }
      } else {
        if (stroke.t === 'arrow') drawArrow(context, stroke.x1, stroke.y1, stroke.x2, stroke.y2, stroke.w);
        else {
          if (stroke.t === 'rect') context.strokeRect(stroke.x1, stroke.y1, stroke.x2 - stroke.x1, stroke.y2 - stroke.y1);
          else {
            if (stroke.t === 'ellipse')
              (context.beginPath(),
                context.ellipse(
                  (stroke.x1 + stroke.x2) / 2,
                  (stroke.y1 + stroke.y2) / 2,
                  Math.abs(stroke.x2 - stroke.x1) / 2,
                  Math.abs(stroke.y2 - stroke.y1) / 2,
                  0,
                  0,
                  Math.PI * 2
                ),
                context.stroke());
            else
              stroke.t === 'text' &&
                ((context.font = '600 ' + (12 + stroke.w * 3) + 'px Segoe UI, sans-serif'),
                (context.textBaseline = 'top'),
                (context.lineWidth = 4),
                (context.strokeStyle = 'rgba(0,0,0,.6)'),
                stroke.text.split('\n').forEach((line, index) => {
                  context.strokeText(line, stroke.x, stroke.y + index * (16 + stroke.w * 3));
                  context.fillText(line, stroke.x, stroke.y + index * (16 + stroke.w * 3));
                }));
          }
        }
      }
      context.restore();
    }
    const canvas = h('canvas', {
      class: 'marker-preview',
      width: fg.width,
      height: fg.height,
      style: {
        position: 'fixed',
        inset: '0',
        width: '100vw',
        height: '100vh',
        pointerEvents: 'none',
      },
    });
    fg.after(canvas);
    const previewContext = canvas.getContext('2d');
    previewContext.setTransform(dpr, 0, 0, dpr, 0, 0);
    let previewScheduled = false,
      previousPreview = null;
    const expandBounds = (stroke, x, y) => {
      const bounds =
        stroke.bb ||
        (stroke.bb = {
          x1: x,
          y1: y,
          x2: x,
          y2: y,
        });
      bounds.x1 = Math.min(bounds.x1, x);
      bounds.y1 = Math.min(bounds.y1, y);
      bounds.x2 = Math.max(bounds.x2, x);
      bounds.y2 = Math.max(bounds.y2, y);
    };
    function previewBounds(stroke) {
      const padding = (stroke.t === 'hl' ? stroke.w * 4 : stroke.w) + (stroke.t === 'arrow' ? 14 + stroke.w * 3 : 0) + 4,
        bounds = stroke.pts
          ? stroke.bb
          : {
              x1: Math.min(stroke.x1, stroke.x2),
              y1: Math.min(stroke.y1, stroke.y2),
              x2: Math.max(stroke.x1, stroke.x2),
              y2: Math.max(stroke.y1, stroke.y2),
            };
      return {
        x: bounds.x1 - padding,
        y: bounds.y1 - padding,
        w: bounds.x2 - bounds.x1 + padding * 2,
        h: bounds.y2 - bounds.y1 + padding * 2,
      };
    }
    function renderPreview() {
      previewScheduled = false;
      if (previousPreview) previewContext.clearRect(previousPreview.x, previousPreview.y, previousPreview.w, previousPreview.h);
      previousPreview = null;
      currentStroke && currentStroke.t !== 'eraser' && (drawStroke(previewContext, currentStroke), (previousPreview = previewBounds(currentStroke)));
    }
    const schedulePreview = () => {
      !previewScheduled && ((previewScheduled = true), requestAnimationFrame(renderPreview));
    };
    function redraw() {
      ctx.clearRect(0, 0, viewportWidth, viewportHeight);
      for (const stroke of strokes) drawStroke(ctx, stroke);
      renderPreview();
    }
    function commitStroke(stroke) {
      strokes.push(stroke);
      drawStroke(ctx, stroke);
    }
    const hitsStroke = (stroke, x, y) => {
        const points = stroke.pts || [
          [stroke.x1, stroke.y1],
          [stroke.x2, stroke.y2],
          [stroke.x, stroke.y],
        ];
        return points.some((point) => point && point[0] !== undefined && Math.hypot(point[0] - x, point[1] - y) < 14 + stroke.w);
      },
      eraseAt = (x, y) => {
        const length = strokes.length;
        strokes = strokes.filter((stroke) => !hitsStroke(stroke, x, y));
        if (strokes.length !== length) redraw();
      };
    listen(fg, 'pointerdown', (event) => {
      if (event.button !== 0) return;
      const clientX = event.clientX,
        clientY = event.clientY;
      if (tool === 'text') return editText(clientX, clientY);
      fg.setPointerCapture(event.pointerId);
      if (tool === 'eraser') {
        currentStroke = {
          t: 'eraser',
        };
        eraseAt(clientX, clientY);
        return;
      }
      currentStroke =
        tool === 'pen' || tool === 'hl'
          ? {
              t: tool,
              c: color,
              w: strokeWidth,
              pts: [[clientX, clientY]],
            }
          : {
              t: tool,
              c: color,
              w: strokeWidth,
              x1: clientX,
              y1: clientY,
              x2: clientX,
              y2: clientY,
            };
      if (currentStroke.pts) expandBounds(currentStroke, clientX, clientY);
      schedulePreview();
    });
    listen(fg, 'pointermove', (event) => {
      if (!currentStroke) return;
      const coalesced = event.getCoalescedEvents?.() || [];
      for (const sample of coalesced.length ? coalesced : [event]) {
        const clientX = sample.clientX,
          clientY = sample.clientY;
        if (currentStroke.t === 'eraser') eraseAt(clientX, clientY);
        else {
          if (currentStroke.pts) {
            const lastPoint = currentStroke.pts[currentStroke.pts.length - 1];
            Math.hypot(clientX - lastPoint[0], clientY - lastPoint[1]) >= 0.75 &&
              (currentStroke.pts.push([clientX, clientY]), expandBounds(currentStroke, clientX, clientY));
          } else ((currentStroke.x2 = clientX), (currentStroke.y2 = clientY));
        }
      }
      schedulePreview();
    });
    const finishStroke = () => {
      if (currentStroke && currentStroke.t !== 'eraser') commitStroke(currentStroke);
      currentStroke = null;
      renderPreview();
    };
    listen(fg, 'pointerup', finishStroke);
    listen(fg, 'pointercancel', finishStroke);
    function editText(x, y) {
      const txtInElement = h('div', {
        class: 'txt-in',
        contentEditable: 'true',
        style: {
          left: x + 'px',
          top: y + 'px',
          color: color,
          fontSize: 12 + strokeWidth * 3 + 'px',
        },
      });
      document.body.appendChild(txtInElement);
      setTimeout(() => txtInElement.focus());
      const commitText = () => {
        const text = txtInElement.innerText.trim();
        txtInElement.remove();
        text &&
          (strokes.push({
            t: 'text',
            c: color,
            w: strokeWidth,
            x: x + 6,
            y: y + 2,
            text: text,
          }),
          redraw());
      };
      listen(txtInElement, 'blur', commitText);
      listen(txtInElement, 'keydown', (event) => {
        event.key === 'Escape' &&
          ((txtInElement.innerText = ''), txtInElement.blur(), event.stopPropagation());
        event.key === 'Enter' && !event.shiftKey && (event.preventDefault(), txtInElement.blur());
      });
    }
    async function exportImage(save) {
      const canvas2 = h('canvas', {
          width: shot ? shot.w : Math.round(viewportWidth * dpr),
          height: shot ? shot.h : Math.round(viewportHeight * dpr),
        }),
        exportContext = canvas2.getContext('2d');
      if (frozen && shotCanvas) exportContext.drawImage(shotCanvas, 0, 0);
      exportContext.scale(canvas2.width / viewportWidth, canvas2.height / viewportHeight);
      for (const stroke of strokes) drawStroke(exportContext, stroke);
      const dataUrl = canvas2.toDataURL('image/png');
      if (save) await window.omni.invoke('overlay:save', dataUrl);
      else await window.omni.invoke('clipboard:image', dataUrl);
      frame.style.borderColor = '#22c55e';
      setTimeout(() => (frame.style.borderColor = ''), 600);
    }
    listen(window, 'keydown', (event) => {
      if (document.querySelector('.txt-in')) return;
      const key = event.key === 'Delete' ? 'delete' : keyOf(event),
        toolKeys = {
          p: 'pen',
          h: 'hl',
          a: 'arrow',
          r: 'rect',
          o: 'ellipse',
          t: 'text',
          e: 'eraser',
        };
      if (event.ctrlKey && key === 'z') {
        strokes.pop();
        redraw();
      } else if (event.ctrlKey && key === 's') {
        event.preventDefault();
        exportImage(true);
      } else if (event.ctrlKey && key === 'c') {
        exportImage(false);
      } else if (key === 'delete') {
        strokes = [];
        redraw();
      } else if (key === 'f' && shotCanvas) {
        toggleFreeze();
      } else if (key === '[' || key === ']') {
        strokeWidth = Math.max(1, Math.min(30, strokeWidth + (key === '[' ? -2 : 2)));
        syncTools();
      } else if (/^[1-8]$/.test(key)) {
        color = colors[Number(key) - 1];
        renderToolbar();
      } else if (!event.ctrlKey && toolKeys[key]) {
        tool = toolKeys[key];
        renderToolbar();
      }
    });
    renderToolbar(false);
  }
}

function decodeScreenshot(image) {
  if (!image) return null;
  const { width, height, data } = image;
  const bgra = data instanceof Uint8Array ? data : new Uint8Array(data);
  if (bgra.byteLength !== width * height * 4) return null;
  const aligned = bgra.byteOffset % 4 ? bgra.slice() : bgra;
  const input = new Uint32Array(aligned.buffer, aligned.byteOffset, width * height);
  const pixels = new Uint8ClampedArray(bgra.byteLength);
  const rgba = new Uint32Array(pixels.buffer);
  for (let i = 0; i < input.length; i++) {
    const color = input[i];
    rgba[i] = 0xff000000 | (color & 0xff00) | ((color & 0xff) << 16) | ((color >>> 16) & 0xff);
  }
  const canvas = h('canvas', { width, height });
  canvas.getContext('2d').putImageData(new ImageData(pixels, width, height), 0, 0);
  return { w: width, h: height, px: pixels, canvas };
}
