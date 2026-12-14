// Live browser check of the deployed store + advisor, run by deploy/gcp/verify.ps1 inside Cloud Build: a fresh
// Chromium profile (like a private window), no Google identity, no local network. Saves screenshots to <out>.
// Usage: node browser.mjs <api-url> <out-dir>. About 5 advisor turns (real model calls, ~5 cents).
// The store is behind sign-in: desktop uses demo account 1, mobile demo account 2, through the demo cards on the
// sign-in screen (public credentials by design). Ends with logout and a switch of user on the same browser.
import { chromium } from 'playwright-core';
import fs from 'node:fs';

const [BASE, out] = [process.argv[2].replace(/\/$/, ''), process.argv[3]];
fs.mkdirSync(out, { recursive: true });
const browser = await chromium.launch();
const problems = [];
const log = (...a) => console.log(...a);
const watch = (p, name) => {
  p.on('console', (m) => m.type() === 'error' && problems.push(`${name} console: ${m.text().slice(0, 200)}`));
  p.on('pageerror', (e) => problems.push(`${name} pageerror: ${e.message.slice(0, 200)}`));
  p.on('response', (r) => r.status() >= 400 && problems.push(`${name} ${r.status()} ${r.url().slice(0, 120)}`));
};
const shot = async (p, name) => {
  await p.waitForTimeout(1000);
  await p.screenshot({ path: `${out}/${name}.png` });
  const imgs = await p.$$eval('img', (els) => els
    .filter((e) => e.src.includes('storage.googleapis.com') && e.getBoundingClientRect().top < innerHeight && e.complete)
    .map((e) => ({ width: e.naturalWidth, opacity: getComputedStyle(e).opacity })));
  const broken = imgs.filter((i) => i.width === 0).length;
  const hidden = imgs.filter((i) => i.width > 0 && i.opacity === '0').length; // loaded but never faded in
  if (broken) problems.push(`${name}: ${broken} visible product images failed to load`);
  if (hidden) problems.push(`${name}: ${hidden} loaded product images stayed invisible`);
  log(`shot ${name} (visible product images: ${imgs.length}, broken: ${broken}, invisible: ${hidden})`);
};
const answers = (p) => p.$$eval('.msg--assistant', (e) => e.length);
const ask = async (p, text) => {
  const before = await answers(p);
  await p.fill('#advisor-input', text);
  await p.waitForTimeout(300);
  await p.keyboard.press('Enter');
  const t = Date.now();
  await p.waitForFunction((n) => document.querySelectorAll('.msg--assistant').length > n, before, { timeout: 90_000 });
  const last = await p.$$eval('.msg--assistant', (e) => e.at(-1).innerText.replace(/\s+/g, ' ').slice(0, 220));
  log(`answer in ${((Date.now() - t) / 1000).toFixed(1)}s to "${text}": ${last}`);
};
const signIn = async (p, index, prefix) => {
  await p.goto(BASE + '/', { waitUntil: 'networkidle', timeout: 60_000 });
  await p.waitForSelector('button.demo__card');
  await shot(p, `${prefix}-00-login`);
  await p.click(`button.demo__card >> nth=${index}`);
  await p.click('button[type=submit]');
  await p.waitForURL((u) => !u.pathname.startsWith('/login'), { timeout: 30_000 });
  await p.waitForLoadState('networkidle');
};
const step = async (name, fn) => {
  try { await fn(); } catch (e) { problems.push(`step ${name}: ${e.message.split('\n')[0]}`); log(`STEP FAILED ${name}`); }
};

// Desktop 1440
const dctx = await browser.newContext({ viewport: { width: 1440, height: 900 }, locale: 'he-IL' });
const d = await dctx.newPage(); watch(d, 'desktop');
await step('login', () => signIn(d, 0, 'd'));
await step('home', async () => { await d.goto(BASE + '/', { waitUntil: 'networkidle', timeout: 60_000 }); await shot(d, 'd-01-home'); });
await step('category', async () => { await d.goto(BASE + '/c/footwear', { waitUntil: 'networkidle' }); await shot(d, 'd-02-category'); });
await step('product', async () => {
  await d.click('.pcard__link >> nth=0'); await d.waitForSelector('.pdp__name'); await shot(d, 'd-03-product');
});
await step('recommendations', async () => {
  await d.goto(BASE + '/', { waitUntil: 'networkidle' });
  await ask(d, 'נעלי ספורט לבנות במידה 38 עד 300 ש"ח');
  await shot(d, 'd-04-recommendations');
});
await step('follow-up', async () => { await ask(d, 'מה ההבדל בין הראשונה לשנייה?'); await shot(d, 'd-05-follow-up'); });
await step('no-match', async () => { await ask(d, 'מעיל במידה XXL עד 50 ש"ח'); await shot(d, 'd-06-no-match'); });
await step('cancel', async () => {
  await d.fill('#advisor-input', 'תיק גב שחור לעבודה'); await d.waitForTimeout(300); await d.keyboard.press('Enter');
  await d.waitForSelector('.send-button--stop', { timeout: 10_000 }); await d.waitForTimeout(800);
  await d.click('.send-button--stop'); await d.waitForTimeout(800); await shot(d, 'd-07-cancelled');
});
await step('reload', async () => {
  await d.reload({ waitUntil: 'networkidle' }); await d.waitForSelector('.msg--assistant', { timeout: 30_000 });
  log('messages after reload:', await d.$$eval('.msg', (e) => e.length)); await shot(d, 'd-08-after-reload');
});
await step('product-from-rec', async () => {
  await d.click('a[href*="from=rec"]:visible >> nth=0'); await d.waitForSelector('.pdp__name'); await shot(d, 'd-09-product-from-rec');
});
await step('history', async () => {
  await d.click('button[aria-label="השיחות שלי"]'); await d.waitForSelector('.history__item, .history__empty', { timeout: 30_000 });
  log('history items:', await d.$$eval('.history__item', (e) => e.length)); await shot(d, 'd-10-history');
});
await step('logout-and-switch', async () => {
  const mine = await d.$$eval('.msg', (e) => e.map((x) => x.innerText).join(' | '));
  await d.click('button[aria-label^="יציאה מהחשבון"]'); await d.waitForURL((u) => u.pathname.startsWith('/login'), { timeout: 30_000 });
  await shot(d, 'd-11-after-logout');
  await d.click('button.demo__card >> nth=1'); await d.click('button[type=submit]');
  await d.waitForURL((u) => !u.pathname.startsWith('/login'), { timeout: 30_000 }); await d.waitForLoadState('networkidle');
  const other = await d.$$eval('.msg', (e) => e.map((x) => x.innerText).join(' | '));
  if (mine && other.includes(mine.slice(0, 60))) problems.push('user switch: previous user messages still visible');
  log('messages visible after switching user:', await d.$$eval('.msg', (e) => e.length)); await shot(d, 'd-12-switched-user');
});

// Mobile 390
const mctx = await browser.newContext({ viewport: { width: 390, height: 844 }, deviceScaleFactor: 2, locale: 'he-IL', isMobile: true, hasTouch: true });
const m = await mctx.newPage(); watch(m, 'mobile');
await step('m-login', () => signIn(m, 1, 'm'));
await step('m-home', async () => { await m.goto(BASE + '/', { waitUntil: 'networkidle', timeout: 60_000 }); await shot(m, 'm-01-home'); });
await step('m-advisor', async () => { await m.click('.launcher'); await m.waitForSelector('#advisor-input'); await shot(m, 'm-02-advisor'); });
await step('m-answer', async () => { await ask(m, 'תיק גב עם תא למחשב'); await shot(m, 'm-03-answer'); });
await step('m-product', async () => { await m.click('.advisor__body a[href*="from=rec"]:visible >> nth=0'); await m.waitForSelector('.pdp__name'); await shot(m, 'm-04-product'); });
await step('m-category', async () => { await m.goto(BASE + '/c/clothing', { waitUntil: 'networkidle' }); await shot(m, 'm-05-category'); });

await browser.close();
log('problems:', problems.length ? JSON.stringify(problems, null, 1) : 'none');
log('RESULT:', problems.length ? 'FAIL' : 'PASS');
process.exit(problems.length ? 1 : 0);
