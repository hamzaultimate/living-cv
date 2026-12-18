// Accessibility audit: starts the app once per shipped template (tools/a11y-audit/Program.cs: real Kestrel, in-memory SQLite, the template's
// sample content) and runs axe-core through Playwright over its public pages, in the light and in the dark theme.
// Fails (exit 1) on any serious or critical violation, on a page that does not load, or on too few pages audited.
//
//   node audit.mjs [--templates software,healthcare] [--themes light,dark] [--json results.json]
//
// axe sees only the resting state of a page. Hover and focus colours are covered by the stylesheet contrast tests (ThemeStylesheetTests).
import { spawn, spawnSync } from 'node:child_process';
import { createRequire } from 'node:module';
import { readdirSync, writeFileSync, existsSync } from 'node:fs';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { createInterface } from 'node:readline';

const require = createRequire(import.meta.url);
const { chromium } = require('playwright');
const AxeBuilder = require('@axe-core/playwright').default ?? require('@axe-core/playwright');

const here = dirname(fileURLToPath(import.meta.url));
const repo = resolve(here, '..', '..');
const host = join(here, 'bin', 'Release', 'net10.0', 'A11yAudit.dll');
const MIN_PAGES_PER_TEMPLATE = 10; // 13 public pages exist; a few can be switched off by a template, not most of them

const arg = (name, fallback) => { const i = process.argv.indexOf(`--${name}`); return i > 0 ? process.argv[i + 1] : fallback; };
const allKeys = readdirSync(join(repo, 'src', 'Portfolio.Web', 'Templates'), { withFileTypes: true })
  .filter(d => d.isDirectory() && !d.name.startsWith('_')).map(d => d.name).sort();
const keys = arg('templates', allKeys.join(',')).split(',').filter(Boolean);
const themes = arg('themes', 'light,dark').split(',').filter(Boolean);
for (const k of keys) if (!allKeys.includes(k)) { console.error(`Unknown template '${k}'. Shipped: ${allKeys.join(', ')}`); process.exit(2); }

if (!existsSync(host)) {
  const build = spawnSync('dotnet', ['build', join(here, 'A11yAudit.csproj'), '-c', 'Release', '-p:TailwindRequired=true', '-v', 'q'], { stdio: 'inherit' });
  if (build.status !== 0) process.exit(build.status ?? 1);
}

/** Starts the app for one template; resolves with { url, paths, stop }. */
function startApp(key) {
  return new Promise((resolveStart, reject) => {
    const child = spawn('dotnet', [host, key], { stdio: ['pipe', 'pipe', 'pipe'] });
    let stderr = '';
    child.stderr.on('data', d => { stderr += d; if (stderr.length > 20000) stderr = stderr.slice(-20000); });
    const timer = setTimeout(() => { child.kill(); reject(new Error(`${key}: the app did not start in 90 s.\n${stderr}`)); }, 90000);
    createInterface({ input: child.stdout }).on('line', line => {
      try {
        const info = JSON.parse(line);
        clearTimeout(timer);
        resolveStart({ ...info, stop: () => new Promise(r => { child.once('exit', r); child.stdin.end(); setTimeout(() => child.kill(), 5000); }) });
      } catch { /* not the ready line */ }
    });
    child.once('exit', code => { clearTimeout(timer); reject(new Error(`${key}: the app exited with ${code} before it was ready.\n${stderr}`)); });
  });
}

const browser = await chromium.launch();
const results = [];
const problems = [];

try {
  for (const key of keys) {
    const app = await startApp(key);
    try {
      for (const theme of themes) {
        const context = await browser.newContext({ viewport: { width: 1280, height: 900 } });
        await context.addInitScript(t => { try { localStorage.setItem('theme', t); } catch { /* ignore */ } }, theme);
        let audited = 0;
        for (const path of app.paths) {
          const page = await context.newPage();
          const response = await page.goto(app.url + path, { waitUntil: 'networkidle' });
          const status = response?.status() ?? 0;
          if (status === 404 && path !== '/') { await page.close(); results.push({ key, theme, path, status, skipped: true }); continue; }
          if (status !== 200) { problems.push(`${key} ${theme} ${path}: HTTP ${status}`); await page.close(); continue; }
          const state = await page.evaluate(() => ({ theme: document.documentElement.dataset.theme, template: document.documentElement.dataset.template,
            styled: getComputedStyle(document.body).backgroundColor !== 'rgba(0, 0, 0, 0)' }));
          // An unstyled page would pass every colour check without proving anything.
          if (!state.styled) problems.push(`${key} ${theme} ${path}: the page has no stylesheet applied`);
          // Software is the base look: it has no data-template attribute.
          if (state.theme !== theme || (state.template ?? 'software') !== key)
            problems.push(`${key} ${theme} ${path}: the page rendered data-template=${state.template} data-theme=${state.theme}`);
          const axe = await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'best-practice']).analyze();
          audited++;
          for (const v of axe.violations)
            results.push({ key, theme, path, status, rule: v.id, impact: v.impact, nodes: v.nodes.length, target: v.nodes[0]?.target?.join(' '), help: v.help });
          await page.close();
        }
        await context.close();
        if (audited < MIN_PAGES_PER_TEMPLATE) problems.push(`${key} ${theme}: only ${audited} pages were audited (at least ${MIN_PAGES_PER_TEMPLATE} expected).`);
        results.push({ key, theme, summary: true, audited });
      }
    } finally { await app.stop(); }
  }
} finally { await browser.close(); }

const summaries = results.filter(r => r.summary);
const violations = results.filter(r => r.rule);
const blocking = violations.filter(v => v.impact === 'serious' || v.impact === 'critical');
const skipped = results.filter(r => r.skipped);

console.log('\nTemplate / theme: pages audited, violations (serious+critical / all)');
for (const s of summaries) {
  const mine = violations.filter(v => v.key === s.key && v.theme === s.theme);
  console.log(`  ${s.key.padEnd(20)} ${s.theme.padEnd(5)} ${String(s.audited).padStart(2)} pages, ${mine.filter(v => blocking.includes(v)).length} / ${mine.length}`);
}
console.log(`\nPages audited: ${summaries.reduce((n, s) => n + s.audited, 0)} (${keys.length} templates x ${themes.length} themes); skipped as 404 (section switched off): ${skipped.length}`);
console.log(`Violations: ${blocking.length} serious or critical, ${violations.length - blocking.length} moderate or minor`);
for (const v of violations)
  console.log(`  [${v.impact}] ${v.key} ${v.theme} ${v.path}: ${v.rule} (${v.nodes} node${v.nodes === 1 ? '' : 's'}) ${v.target ?? ''}`);
for (const p of problems) console.log(`  PROBLEM ${p}`);

const out = arg('json');
if (out) writeFileSync(out, JSON.stringify({ keys, themes, summaries, violations, skipped, problems }, null, 2));

process.exit(blocking.length > 0 || problems.length > 0 ? 1 : 0);
