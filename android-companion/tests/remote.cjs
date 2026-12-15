// Run with playwright-core installed. Uses the real remote page with a simulated PC.
const { chromium } = require('playwright-core');
const assert = require('node:assert/strict');
const path = require('node:path');
const fs = require('node:fs');
const html = fs.readFileSync(path.resolve(__dirname, '../../backend-source/OmniDesk/Services/PhoneRemote/Web/remote.html'));

(async () => {
  const browser = await chromium.launch({ headless: true, executablePath: process.env.CHROMIUM_PATH });
  try {
    const page = await browser.newPage({ viewport: { width: 390, height: 844 }, isMobile: true, hasTouch: true });
    const errors = [];
    page.on('pageerror', e => errors.push(e.message));
    await page.route('**/*', route => route.fulfill({ contentType: 'text/html', body: html }));
    await page.addInitScript(() => {
      window.OmniNative = {};
      window.sockets = [];
      window.sent = [];
      window.WebSocket = class {
        constructor() {
          sockets.push(this);
          this.readyState = 1;
          setTimeout(() => {
            this.onopen();
            this.onmessage({ data: JSON.stringify({ t: 'hello', perms: { input: true, screen: true } }) });
          }, 5);
        }
        send(s) { sent.push(JSON.parse(s)); }
      };
    });
    await page.goto('http://127.0.0.1:45678/r/test/');
    await page.waitForFunction(() => sent.some(m => m.t === 'ping'));
    const check = await page.evaluate(() => {
      const pad = document.querySelector('#pad');
      function emit(type, x) {
        pad.dispatchEvent(new PointerEvent(type, { pointerId: 7, clientX: x, clientY: 90, bubbles: true, pointerType: 'touch' }));
      }
      emit('pointerdown', 10);
      emit('pointercancel', 10);
      emit('pointerdown', 10);
      emit('pointermove', 16);
      const immediate = sent.some(m => m.t === 'm');
      for (let x = 17; x <= 90; x++) emit('pointermove', x);
      emit('pointerup', 90);
      return { immediate, clicks: sent.filter(m => m.t === 'b').length, moves: sent.filter(m => m.t === 'm').length };
    });
    assert.equal(check.clicks, 0);
    assert.ok(check.immediate);
    assert.ok(check.moves >= 2 && check.moves < 20);
    await page.locator('nav [data-v=screen]').click();
    const start = await page.evaluate(() => sent.find(m => m.t === 'screen'));
    assert.ok(start.on && start.w <= 640);
    await page.evaluate(async () => {
      const canvas = document.createElement('canvas');
      canvas.width = 640;
      canvas.height = 360;
      const jpg = await new Promise(resolve => canvas.toBlob(resolve, 'image/jpeg'));
      sockets[0].onmessage({data: JSON.stringify({ t: 'frame', cx: 0.5, cy: 0.5 })});
      sockets[0].onmessage({data: jpg});
    });
    await page.waitForFunction(() => sent.some(m => m.t === 'ack'));
    assert.equal(await page.locator('#scrImg').evaluate(i => i.naturalWidth), 640);
    await page.evaluate(() => {
      sockets[0].onclose();
      document.dispatchEvent(new Event('visibilitychange'));
    });
    await page.waitForTimeout(650);
    assert.equal(await page.evaluate(() => sockets.length), 2);
    assert.equal(await page.evaluate(() => sent.filter(m => m.t === 'screen' && m.on).length), 2);
    await page.locator('nav [data-v=pad]').click();
    assert.equal(await page.evaluate(() => sent.filter(m => m.t === 'screen').at(-1).on), false);
    assert.deepEqual(errors, []);
    console.log('Remote OK: movement, cancellation, batching, JPEG, ACK, reconnect, unsubscribe');
  } finally { await browser.close(); }
})().catch(e => { console.error(e); process.exitCode = 1; });
