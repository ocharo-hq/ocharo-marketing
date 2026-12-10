const fs = require('node:fs'), path = require('node:path'), { spawn } = require('node:child_process');
const { chromium } = require(process.env.OCHARO_PLAYWRIGHT_MODULE || 'playwright');
const root = __dirname, FPS = 30, DUR = 15, W = 1080, H = 1920;
const stills = (process.argv.find(a => a.startsWith('--stills=')) || '').slice(9);

(async () => {
  const browser = await chromium.launch({ headless: true });
  const page = await browser.newPage({ viewport: { width: W, height: H }, deviceScaleFactor: 1 });
  await page.goto('file://' + path.join(root, 'ocharo-promo-15s.html') + '?render');
  await page.waitForFunction(() => window.promoReady === true);
  const shot = async t => { await page.evaluate(t => window.seek(t), t); return page.screenshot({ type: 'png' }); };

  if (stills) {
    fs.mkdirSync(path.join(root, 'stills'), { recursive: true });
    for (const s of stills.split(',')) fs.writeFileSync(path.join(root, 'stills', `t${s}.png`), await shot(+s));
  } else {
    const out = path.join(root, 'ocharo-promo-15s.mp4');
    const ff = spawn('ffmpeg', ['-y', '-v', 'error', '-f', 'image2pipe', '-framerate', String(FPS), '-c:v', 'png', '-i', '-',
      '-c:v', 'libx264', '-preset', 'slow', '-crf', '16', '-pix_fmt', 'yuv420p', '-movflags', '+faststart', out],
      { stdio: ['pipe', 'inherit', 'inherit'] });
    const done = new Promise((res, rej) => ff.on('close', c => c === 0 ? res() : rej(new Error('ffmpeg exited ' + c))));
    for (let f = 0; f < FPS * DUR; f++) {
      if (!ff.stdin.write(await shot(f / FPS))) await new Promise(r => ff.stdin.once('drain', r));
      if (f % FPS === 0) console.log(`frame ${f}/${FPS * DUR}`);
    }
    ff.stdin.end();
    await done;
    console.log(out);
  }
  await browser.close();
})().catch(e => { console.error(e); process.exit(1); });
