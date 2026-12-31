const { chromium } = require('playwright');
const path = require('path');

(async () => {
  const dir = __dirname;
  const html = 'file:///' + path.join(dir, 'timeline-mockup.html').replace(/\\/g, '/');
  const browser = await chromium.launch();
  const page = await browser.newPage({ viewport: { width: 1320, height: 1400 }, deviceScaleFactor: 2 });
  await page.goto(html);
  await page.evaluate(() => document.fonts.ready);
  await page.waitForTimeout(300);

  const targets = [
    ['#main', '01_主窗口.png'],
    ['#kf', '02_关键帧窗口.png'],
    ['#spec', '03_设计规范.png'],
  ];
  for (const [sel, name] of targets) {
    const el = await page.$(sel);
    await el.screenshot({ path: path.join(dir, name) });
    console.log('saved', name);
  }
  await browser.close();
})();
