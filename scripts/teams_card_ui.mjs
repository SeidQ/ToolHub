// Drive the Teams web UI (headless, persistent msteams-mcp Edge profile) to look at / fill a Workflows card.
// Modes:
//   inspect  : open the message deep link, save screenshot + accessibility snapshot of the card.
//   capture  : fill the card from answers.json, press Submit but ABORT the submit request and log it
//              (nothing is sent). Used once to learn the submit endpoint.
//   submit   : fill the card and press Submit for real.
// Usage: node scripts/teams_card_ui.mjs <mode> <conversationId> <messageId> [answers.json]
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { dirname, resolve } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';

const here = dirname(fileURLToPath(import.meta.url));
const dist = resolve(here, '..', 'vendor', 'msteams-mcp', 'node_modules', 'msteams-mcp', 'dist');
const imp = (rel) => import(pathToFileURL(resolve(dist, rel)).href);
const art = resolve(here, '..', 'artifacts');
mkdirSync(art, { recursive: true });

const [mode, conversationId, messageId, answersFile] = process.argv.slice(2);
if (!mode || !conversationId || !messageId) {
  console.error('usage: teams_card_ui.mjs <inspect|capture|submit> <conversationId> <messageId> [answers.json]');
  process.exit(2);
}
const answers = answersFile ? JSON.parse(readFileSync(answersFile, 'utf8')) : null;
const log = [];
const note = (s) => { log.push(s); };

const { createBrowserContext, closeBrowser } = await imp('browser/context.js');
const { getTenantId } = await imp('utils/auth-guards.js');
const manager = await createBrowserContext({ headless: process.env.TEAMS_HEADLESS !== 'false' });
const { context, page } = manager;
let blocking = false;
const captured = [];

// Log every non-GET request after the card is open; in capture mode abort the card submit.
context.on('request', (r) => {
  if (r.method() !== 'GET' && !/telemetry|browser\.events|collector|aria\.microsoft|events\.data/i.test(r.url())) {
    note(`REQ ${r.method()} ${r.url().slice(0, 200)}`);
  }
});
if (mode === 'capture') {
  // From the moment Submit is pressed, EVERY non-GET/OPTIONS request is recorded and aborted,
  // so nothing can reach the server.
  await page.route('**/*', async (route) => {
    const req = route.request();
    const m = req.method();
    if (blocking && m !== 'GET' && m !== 'OPTIONS' && m !== 'HEAD') {
      captured.push({ url: req.url(), method: m, headers: req.headers(), body: (req.postData() || '').slice(0, 30000) });
      await route.abort();
      return;
    }
    await route.continue();
  });
}

try {
  // '/_#/l/message/...' is the web-app entry the launcher page itself redirects to.
  const tenantId = getTenantId() || process.env.TEAMS_TENANT_ID || '';
  const link = `https://teams.cloud.microsoft/_#/l/message/${conversationId}/${messageId}?tenantId=${tenantId}&context=${encodeURIComponent('{"contextType":"chat"}')}`;
  await page.goto(link, { waitUntil: 'domcontentloaded', timeout: 60000 });
  await page.waitForTimeout(4000);
  // The deep link first shows the "Teams desktop app" launcher page.
  const webBtn = page.getByText('Use the web app instead', { exact: false }).first();
  if (await webBtn.isVisible().catch(() => false)) {
    note('launcher page: clicking "Use the web app instead"');
    await webBtn.click();
  }
  await page.waitForTimeout(25000);
  await page.screenshot({ path: resolve(art, 'teams_card_page1.png') });
  note('URL ' + page.url());

  // Find the card by its heading text.
  const heading = page.getByText('Daily Check-in', { exact: true }).last();
  const found = await heading.count();
  note('heading count ' + found);
  if (found) {
    await heading.scrollIntoViewIfNeeded().catch(() => {});
  }
  await page.screenshot({ path: resolve(art, 'teams_card_page2.png') });

  if (mode === 'inspect') {
    const snap = await page.locator('body').ariaSnapshot().catch((e) => 'ariaSnapshot failed: ' + e.message);
    const idx = typeof snap === 'string' ? snap.indexOf('Daily Check-in') : -1;
    writeFileSync(resolve(art, 'teams_card_aria.txt'), idx >= 0 ? snap.slice(Math.max(0, idx - 1500), idx + 4000) : String(snap).slice(0, 6000));
  } else {
    if (!answers) throw new Error('answers.json required');
    const fillText = async (label, value) => {
      const loc = page.getByLabel(label, { exact: false }).last();
      await loc.fill(value);
    };
    await fillText('What did you complete yesterday?', answers.yesterday);
    await fillText('What is your plan for today?', answers.today);
    // Click the option label ("No"/"Yes") that sits right below the given question text.
    const chooseBelow = async (question, option) => {
      const q = page.getByText(question, { exact: false }).last();
      await q.scrollIntoViewIfNeeded();
      const qb = await q.boundingBox();
      const cands = page.getByText(option, { exact: true });
      const n = await cands.count();
      let best = null;
      for (let i = 0; i < n; i++) {
        const bb = await cands.nth(i).boundingBox().catch(() => null);
        if (bb && qb && bb.y > qb.y && bb.y - qb.y < 130 && (!best || bb.y < best.bb.y)) best = { i, bb };
      }
      if (!best) throw new Error(`option "${option}" not found below "${question}"`);
      await cands.nth(best.i).click();
      note(`chose "${option}" for "${question}"`);
    };
    await chooseBelow('Any blockers / risks?', answers.blockers);
    if (answers.blockers_details) await fillText('If Yes, please describe', answers.blockers_details);
    await chooseBelow('Do you need help?', answers.help);
    await page.screenshot({ path: resolve(art, 'teams_card_filled.png') });
    if (process.env.TEAMS_CARD_CONFIRM !== 'send' && mode === 'submit') {
      throw new Error('submit mode needs TEAMS_CARD_CONFIRM=send');
    }
    blocking = true;
    await page.getByRole('button', { name: 'Submit', exact: true }).last().click();
    await page.waitForTimeout(6000);
    blocking = false;
    await page.screenshot({ path: resolve(art, 'teams_card_after.png') });
    const noise = /OneCollector|events\.data|batchedDefinitions|\/ups\/|registrar|aggregatedEntitlements|useraggregatesettings|oauth2|skypetokenauth|aadtokenauth|logclient|users\/fetch|NLEditor|substrate\.office|sharepoint|presence|eligibilities|installApp/i;
    const interesting = captured.filter((c) => !noise.test(c.url));
    note(`captured ${captured.length} non-GET request(s) after Submit, ${interesting.length} not background noise`);
    for (const c of captured) note(`  ${noise.test(c.url) ? 'noise' : 'CAND '} ${c.method} ${c.url.slice(0, 160)}`);
    if (interesting.length) {
      const redact = (h) => Object.fromEntries(Object.entries(h).map(([k, v]) => [k, /^(authorization|cookie|x-ms-session-id)$/i.test(k) || /token/i.test(k) ? '<redacted>' : v]));
      writeFileSync(resolve(art, 'teams_card_submit_request.json'), JSON.stringify(interesting.map((c) => ({ ...c, headers: redact(c.headers), body: c.body.slice(0, 6000) })), null, 2), 'utf8');
      note('wrote artifacts/teams_card_submit_request.json (aborted, nothing sent)');
    } else {
      note('no non-GET request seen after Submit');
    }
  }
} catch (e) {
  note('ERROR ' + (e && e.stack ? e.stack : String(e)));
  await page.screenshot({ path: resolve(art, 'teams_card_error.png') }).catch(() => {});
} finally {
  writeFileSync(resolve(art, 'teams_card_ui_log.txt'), log.join('\n'), 'utf8');
  await closeBrowser(manager).catch(() => {});
}
console.log('done', mode);
