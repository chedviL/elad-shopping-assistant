// Free browser acceptance checks (no advisor message is ever sent here).
//   node browser_free.mjs <base> <outDir>
import { chromium, devices } from 'playwright';
import { readFileSync, mkdirSync, writeFileSync } from 'node:fs';
import { createRequire } from 'node:module';

const [, , base, outDir] = process.argv;
mkdirSync(outDir, { recursive: true });
const require = createRequire(import.meta.url);
const axeSource = readFileSync(require.resolve('axe-core/axe.min.js'), 'utf8');
const report = { base, runs: [] };

async function axe(page) {
  await page.addScriptTag({ content: axeSource });
  return page.evaluate(async () => {
    const r = await window.axe.run(document, { resultTypes: ['violations'] });
    return r.violations.map((v) => ({ id: v.id, impact: v.impact, help: v.help, nodes: v.nodes.length,
      sample: v.nodes.slice(0, 2).map((n) => n.target.join(' ')) }));
  });
}

async function timing(page) {
  return page.evaluate(() => {
    const n = performance.getEntriesByType('navigation')[0];
    const lcp = performance.getEntriesByType('largest-contentful-paint').at(-1);
    return n ? { ttfb: Math.round(n.responseStart), dcl: Math.round(n.domContentLoadedEventEnd), load: Math.round(n.loadEventEnd),
      lcp: lcp ? Math.round(lcp.startTime) : null, transferKB: Math.round(performance.getEntriesByType('resource')
        .reduce((s, e) => s + (e.transferSize || 0), n.transferSize || 0) / 1024) } : null;
  });
}

for (const profile of ['desktop', 'mobile']) {
  const browser = await chromium.launch();
  const ctx = await browser.newContext(profile === 'desktop'
    ? { viewport: { width: 1366, height: 900 }, locale: 'he-IL' }
    : { ...devices['iPhone 13'], locale: 'he-IL' });
  const page = await ctx.newPage();
  const run = { profile, steps: [], console: [], failed: [], apiCalls: [] };
  page.on('console', (m) => { if (['error', 'warning'].includes(m.type())) run.console.push(`${m.type()}: ${m.text().slice(0, 300)}`); });
  page.on('requestfailed', (r) => run.failed.push(`${r.method()} ${r.url().slice(0, 160)} ${r.failure()?.errorText}`));
  page.on('response', (r) => { if (r.url().includes('/api/')) run.apiCalls.push(`${r.status()} ${r.request().method()} ${r.url().replace(base, '').slice(0, 120)}`); });
  const shot = async (name) => { await page.screenshot({ path: `${outDir}/${profile}-${name}.png`, fullPage: false }); return `${profile}-${name}.png`; };
  const step = async (name, fn) => {
    const t = Date.now();
    try { const data = await fn(); run.steps.push({ name, ok: true, ms: Date.now() - t, ...data }); }
    catch (e) { run.steps.push({ name, ok: false, ms: Date.now() - t, error: String(e).slice(0, 400) }); try { await shot(`${name}-error`); } catch {} }
  };

  await step('home', async () => {
    await page.goto(base + '/', { waitUntil: 'networkidle', timeout: 60000 });
    const dir = await page.evaluate(() => [document.documentElement.dir, document.documentElement.lang, document.title]);
    const cards = await page.locator('a[href^="/p/"]').count();
    return { dir, productLinks: cards, timing: await timing(page), axe: await axe(page), shot: await shot('01-home') };
  });
  await step('category', async () => {
    const link = page.locator('a[href^="/c/"]').first();
    const href = await link.getAttribute('href');
    await page.goto(base + href, { waitUntil: 'networkidle', timeout: 60000 });
    return { href, productLinks: await page.locator('a[href^="/p/"]').count(), timing: await timing(page), axe: await axe(page), shot: await shot('02-category') };
  });
  await step('product', async () => {
    const href = await page.locator('a[href^="/p/"]').first().getAttribute('href');
    await page.goto(base + href, { waitUntil: 'networkidle', timeout: 60000 });
    const before = await page.locator('main').innerText();
    const swatches = page.locator('[role="radio"], button[aria-pressed], [role="radiogroup"] button');
    const n = await swatches.count();
    let changed = null;
    if (n > 1) { await swatches.nth(1).click(); await page.waitForTimeout(800); changed = (await page.locator('main').innerText()) !== before; }
    const imgs = await page.evaluate(() => [...document.images].map((i) => ({ src: i.currentSrc.slice(0, 80), ok: i.complete && i.naturalWidth > 0, alt: i.alt })));
    return { href, choiceButtons: n, contentChangedOnChoice: changed, images: imgs.slice(0, 6), timing: await timing(page), axe: await axe(page), shot: await shot('03-product') };
  });
  await step('keyboard', async () => {
    await page.goto(base + '/', { waitUntil: 'networkidle', timeout: 60000 });
    const seq = [];
    for (let i = 0; i < 12; i++) {
      await page.keyboard.press('Tab');
      seq.push(await page.evaluate(() => {
        const e = document.activeElement; const s = e ? getComputedStyle(e) : null;
        return e ? `${e.tagName.toLowerCase()}|${(e.getAttribute('aria-label') || e.textContent || '').trim().slice(0, 30)}|outline:${s.outlineStyle !== 'none' || s.boxShadow !== 'none'}` : null;
      }));
    }
    return { tabSequence: seq };
  });
  await step('advisor-open', async () => {
    if (profile === 'mobile') {
      const fab = page.getByRole('button', { name: /יועץ|שאל/ }).first();
      if (await fab.count()) await fab.click();
      await page.waitForTimeout(800);
    }
    const panel = page.locator('#advisor-title');
    const visible = await panel.isVisible().catch(() => false);
    const input = page.locator('textarea, input[type="text"]').last();
    return { panelVisible: visible, inputPlaceholder: await input.getAttribute('placeholder').catch(() => null), shot: await shot('04-advisor-open') };
  });
  await step('dev-skeleton', async () => {
    const resp = await page.goto(base + '/dev/skeleton', { waitUntil: 'networkidle', timeout: 60000 });
    return { status: resp?.status(), url: page.url(), text: (await page.locator('body').innerText()).slice(0, 300), shot: await shot('05-dev-skeleton') };
  });
  await step('unknown-route', async () => {
    await page.goto(base + '/this-route-does-not-exist', { waitUntil: 'networkidle', timeout: 60000 });
    return { url: page.url(), shot: await shot('06-unknown') };
  });
  report.runs.push(run);
  await browser.close();
}
writeFileSync(`${outDir}/browser-free.json`, JSON.stringify(report, null, 1));
console.log('browser free done');
