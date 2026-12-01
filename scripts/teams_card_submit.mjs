// Answer a Teams Workflows Adaptive Card (e.g. DAILY CHECK-IN) through the chatsvc "agents/.../invoke" API.
// Uses the msteams-mcp session of the current user. Tokens are never printed or written to disk.
//
// Dry run (default): validates the answers against the card and prints what WOULD be sent.
//   node scripts/teams_card_submit.mjs <conversationId> <messageId> <answers.json>
// Real send (irreversible, posts the answers to the workflow):
//   node scripts/teams_card_submit.mjs <conversationId> <messageId> <answers.json> --send
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { dirname, resolve } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';

const here = dirname(fileURLToPath(import.meta.url));
const dist = resolve(here, '..', 'vendor', 'msteams-mcp', 'node_modules', 'msteams-mcp', 'dist');
const imp = (rel) => import(pathToFileURL(resolve(dist, rel)).href);
const art = resolve(here, '..', 'artifacts');
mkdirSync(art, { recursive: true });
const lines = [];
const out = (s) => { lines.push(s); console.log(s); };
const finish = (code) => {
  writeFileSync(resolve(art, 'teams_card_submit_log.txt'), lines.join('\n'), 'utf8');
  process.exit(code);
};

const argv = process.argv.slice(2);
const send = argv.includes('--send');
const [conversationId, messageId, answersFile] = argv.filter((a) => !a.startsWith('--'));
if (!conversationId || !messageId || !answersFile) {
  out('usage: teams_card_submit.mjs <conversationId> <messageId> <answers.json> [--send]');
  finish(2);
}
const answers = JSON.parse(readFileSync(answersFile, 'utf8'));
const APP_ID = process.env.TEAMS_WORKFLOWS_APP_ID || 'c3a1996d-db0f-4857-a6ea-7aabf0266b00'; // Workflows app (seen in the Teams web request)

const { requireMessageAuthWithConfig } = await imp('utils/auth-guards.js');
const { CHATSVC_API, getSkypeAuthHeaders } = await imp('utils/api-config.js');
const { buildThreadMessagesUrl } = await imp('api/chatsvc-messaging.js');
const { httpRequest } = await imp('utils/http.js');

// Cached tokens may be stale (the MCP server normally refreshes them on demand): refresh first.
const { refreshTokensViaBrowser } = await imp('auth/token-refresh.js');
const refreshed = await refreshTokensViaBrowser();
out('token refresh: ' + (refreshed.ok ? 'ok' : 'failed: ' + String(refreshed.error?.message).slice(0, 200)));
const authResult = requireMessageAuthWithConfig();
if (!authResult.ok) { out('auth error: ' + JSON.stringify(authResult.error)); finish(1); }
const { auth, region, baseUrl } = authResult.value;
const headers = {
  ...getSkypeAuthHeaders(auth.skypeToken, auth.authToken, baseUrl),
  behavioroverride: 'redirectAs404',
  'x-ms-migration': 'True',
  'x-ms-test-user': 'False',
  clientinfo: 'os=windows; osVer=NT 10.0; proc=x86; lcid=en-us; deviceType=1; country=us; clientName=skypeteams; clientVer=1415/26110100716; utcOffset=+04:00; timezone=Asia/Baku',
};

async function fetchMessage() {
  const url = buildThreadMessagesUrl(CHATSVC_API.messages(region, conversationId, undefined, baseUrl), { limit: 20 });
  const res = await httpRequest(url, { method: 'GET', headers, maxRetries: 2 });
  if (!res.ok) throw new Error('GET messages failed: ' + res.error.message.slice(0, 200));
  const msg = (res.value.data.messages || []).find((m) => m.id === messageId);
  if (!msg) throw new Error('message ' + messageId + ' not found in the last 20 messages');
  return msg;
}

function decodeCard(msg) {
  const b64 = /<Swift b64="([^"]+)"/.exec(msg.content || '')?.[1];
  if (!b64) throw new Error('no <Swift b64> card in the message');
  const swift = JSON.parse(Buffer.from(b64, 'base64').toString('utf8'));
  const card = swift.attachments?.[0]?.content;
  const inputs = [];
  const walk = (items) => {
    for (const it of items || []) {
      if (it.type && it.type.startsWith('Input.')) inputs.push(it);
      if (it.items) walk(it.items);
    }
  };
  walk(card?.body);
  return { swift, card, inputs };
}

const msg = await fetchMessage();
const { swift, card, inputs } = decodeCard(msg);
out(`message ${msg.id} (${msg.originalarrivaltime}), card inputs: ${inputs.map((i) => i.id).join(', ') || '(none)'}`);
if (!inputs.length) { out('The card has no inputs: it is already answered (or not a form). Nothing to do.'); finish(3); }

// Validate answers against the card.
const problems = [];
for (const i of inputs) {
  const v = answers[i.id];
  const empty = v === undefined || v === null || String(v).trim() === '';
  if (i.isRequired && empty) problems.push(`required "${i.id}" (${i.label}) is empty`);
  if (!empty && i.choices && !i.choices.some((c) => c.value === v)) problems.push(`"${i.id}" = "${v}" is not one of ${i.choices.map((c) => c.value).join('/')}`);
}
for (const k of Object.keys(answers)) if (!inputs.some((i) => i.id === k)) problems.push(`answer key "${k}" is not a card input`);
if (problems.length) { problems.forEach((p) => out('PROBLEM: ' + p)); finish(4); }

const action = (card.actions || []).find((a) => a.type === 'Action.Submit');
if (!action) { out('no Action.Submit in the card'); finish(5); }
const value = { ...(action.data || {}) };
for (const i of inputs) {
  const v = answers[i.id];
  if (v !== undefined && v !== null && String(v).trim() !== '') value[i.id] = v;
}
const botMri = /contacts\/(28:[0-9a-f-]+)/i.exec(msg.from || '')?.[1];
if (!botMri) { out('cannot read the bot id from message.from'); finish(5); }

const body = {
  name: 'messageback',
  appId: APP_ID,
  messageType: msg.messagetype,
  value,
  imdisplayname: swift.recipient?.name || '',
  userAadToken: auth.authToken,
  serverMessageId: msg.id,
  clientMessageId: msg.clientmessageid ?? msg.clientMessageId,
  conversation: { id: conversationId },
};
const url = `${baseUrl}/api/chatsvc/${region}/v1/agents/${botMri}/invoke`;

const redacted = JSON.parse(JSON.stringify(body));
redacted.userAadToken = `<${String(body.userAadToken).length} chars>`;
if (redacted.value.ProtectedContent) redacted.value.ProtectedContent = `<${String(body.value.ProtectedContent).length} chars>`;
out('POST ' + url);
out('headers: ' + Object.keys(headers).join(', '));
out('body: ' + JSON.stringify(redacted, null, 2));

if (!send) {
  out('DRY RUN: nothing was sent. Add --send to post the answers.');
  finish(0);
}

out('SENDING ...');
const res = await httpRequest(url, { method: 'POST', headers, body: JSON.stringify(body), maxRetries: 1, timeoutMs: 30000 });
if (!res.ok) {
  out('SEND FAILED: ' + res.error.message.slice(0, 500));
  finish(6);
}
out(`HTTP ${res.value.status} ${typeof res.value.data === 'string' ? res.value.data.slice(0, 300) : JSON.stringify(res.value.data).slice(0, 300)}`);

// Verify: the card should now be replaced by the "Thanks for your response" card (no inputs).
await new Promise((r) => setTimeout(r, 4000));
try {
  const after = decodeCard(await fetchMessage());
  out(after.inputs.length ? 'WARNING: the card still shows inputs (not confirmed).' : 'CONFIRMED: the card no longer has inputs (answered).');
} catch (e) {
  out('verify step failed: ' + e.message);
}
finish(0);
