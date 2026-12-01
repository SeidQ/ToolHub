// Dump the RAW chatsvc messages of a Teams conversation (incl. properties.cards / attachments).
// Uses the msteams-mcp session of the current user. Tokens are never printed.
// Usage: node scripts/teams_raw_message.mjs <conversationId> [limit] [outFile]
import { writeFileSync } from 'node:fs';
import { dirname, resolve } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';

const here = dirname(fileURLToPath(import.meta.url));
const dist = resolve(here, '..', 'vendor', 'msteams-mcp', 'node_modules', 'msteams-mcp', 'dist');
const imp = (rel) => import(pathToFileURL(resolve(dist, rel)).href);

const { requireMessageAuthWithConfig } = await imp('utils/auth-guards.js');
const { CHATSVC_API, getSkypeAuthHeaders } = await imp('utils/api-config.js');
const { buildThreadMessagesUrl } = await imp('api/chatsvc-messaging.js');
const { httpRequest } = await imp('utils/http.js');

const conversationId = process.argv[2];
const limit = Number(process.argv[3] || 5);
const outFile = process.argv[4] || resolve(here, '..', 'artifacts', 'teams_raw_messages.json');
if (!conversationId) {
  console.error('conversationId required');
  process.exit(2);
}

const authResult = requireMessageAuthWithConfig();
if (!authResult.ok) {
  writeFileSync(outFile, JSON.stringify({ error: 'auth', detail: authResult.error }, null, 2));
  process.exit(1);
}
const { auth, region, baseUrl } = authResult.value;
const url = buildThreadMessagesUrl(CHATSVC_API.messages(region, conversationId, undefined, baseUrl), { limit });
const res = await httpRequest(url, { method: 'GET', headers: getSkypeAuthHeaders(auth.skypeToken, auth.authToken, baseUrl) });
if (!res.ok) {
  writeFileSync(outFile, JSON.stringify({ error: 'http', detail: res.error }, null, 2));
  process.exit(1);
}
const msgs = (res.value.data.messages || []).map((m) => ({
  id: m.id,
  messagetype: m.messagetype,
  contenttype: m.contenttype,
  from: m.from,
  originalarrivaltime: m.originalarrivaltime,
  content: m.content,
  properties: m.properties,
  attachments: m.attachments,
}));
writeFileSync(outFile, JSON.stringify(msgs, null, 2), 'utf8');
console.log(`wrote ${msgs.length} messages -> ${outFile}`);
