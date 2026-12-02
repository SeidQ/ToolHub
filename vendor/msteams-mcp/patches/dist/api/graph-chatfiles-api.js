/**
 * LOCAL ADDITION (not part of upstream msteams-mcp 0.32.1).
 *
 * Send a local file into a Teams chat, the way the Teams client does it:
 *   1. upload to the sender's OneDrive folder "Microsoft Teams Chat Files" (Graph, Files.ReadWrite.All
 *      from the Teams session token);
 *   2. give the chat recipients read access (Graph /invite, no e-mail invitation);
 *   3. post a chat message whose properties.files references the uploaded item, so Teams shows the
 *      file card. The message text also carries a link to the file as a fallback.
 */
import { readFile, stat } from 'node:fs/promises';
import { basename, extname, isAbsolute } from 'node:path';
import { httpRequest } from '../utils/http.js';
import { ok, err } from '../types/result.js';
import { ErrorCode, createError } from '../types/errors.js';
import { requireGraphTokenAsync, requireMessageAuthWithConfig } from '../utils/auth-guards.js';
import { CHATSVC_API, getMessagingHeaders } from '../utils/api-config.js';
import { getUserDisplayName } from '../auth/token-extractor.js';
import { escapeHtmlChars } from '../utils/parsers.js';
import { generateClientMessageId } from './chatsvc-messaging.js';

const GRAPH = 'https://graph.microsoft.com/v1.0';
export const CHAT_FILES_FOLDER = 'Microsoft Teams Chat Files';
export const MAX_FILE_BYTES = 50 * 1024 * 1024;
const SIMPLE_UPLOAD_LIMIT = 4 * 1024 * 1024;
const CHUNK = 5 * 1024 * 1024; // multiple of 320 KiB as required by upload sessions

/** Direct fetch so that network failures keep their cause (httpRequest reports only "fetch failed"). */
async function graph(method, path, body, extraHeaders = {}) {
    const tok = await requireGraphTokenAsync();
    if (!tok.ok)
        return tok;
    const url = path.startsWith('https://') ? path : GRAPH + path;
    let response;
    try {
        response = await fetch(url, {
            method,
            headers: { Authorization: `Bearer ${tok.value}`, Accept: 'application/json', ...extraHeaders },
            body,
            signal: AbortSignal.timeout(120000),
        });
    }
    catch (e) {
        const cause = e?.cause ? ` (${e.cause.code || ''} ${e.cause.message || e.cause})` : '';
        return err(createError(ErrorCode.NETWORK_ERROR, `${method} ${url.split('?')[0]}: ${e?.message || e}${cause}`, { retryable: true }));
    }
    const text = await response.text().catch(() => '');
    if (!response.ok) {
        const code = response.status === 401 ? ErrorCode.AUTH_EXPIRED : response.status === 403 ? ErrorCode.ACCESS_DENIED : response.status === 404 ? ErrorCode.NOT_FOUND : ErrorCode.API_ERROR;
        return err(createError(code, `${method} ${url.split('?')[0]}: HTTP ${response.status} ${text.slice(0, 400)}`, { retryable: false }));
    }
    let data = {};
    try {
        data = text ? JSON.parse(text) : {};
    }
    catch {
        data = text;
    }
    return ok(data);
}

/** Validates the local file and returns its metadata. */
export async function inspectLocalFile(filePath) {
    if (!filePath || !isAbsolute(filePath))
        return err(createError(ErrorCode.INVALID_INPUT, 'filePath must be an absolute path'));
    let st;
    try {
        st = await stat(filePath);
    }
    catch (e) {
        return err(createError(ErrorCode.INVALID_INPUT, `File not found: ${filePath}`, { retryable: false }));
    }
    if (!st.isFile())
        return err(createError(ErrorCode.INVALID_INPUT, `Not a file: ${filePath}`, { retryable: false }));
    if (st.size === 0)
        return err(createError(ErrorCode.INVALID_INPUT, 'File is empty', { retryable: false }));
    if (st.size > MAX_FILE_BYTES)
        return err(createError(ErrorCode.INVALID_INPUT, `File is larger than ${MAX_FILE_BYTES / 1024 / 1024} MB`, { retryable: false }));
    const name = basename(filePath);
    return ok({ name, size: st.size, ext: extname(name).replace('.', '').toLowerCase() });
}

function itemPath(name) {
    return `/me/drive/root:/${encodeURIComponent(CHAT_FILES_FOLDER)}/${encodeURIComponent(name)}`;
}

/** Uploads the file; an existing file with the same name is kept and the new one is renamed. */
export async function uploadChatFile(filePath) {
    const info = await inspectLocalFile(filePath);
    if (!info.ok)
        return info;
    const data = await readFile(filePath);
    let item;
    if (data.length <= SIMPLE_UPLOAD_LIMIT) {
        const r = await graph('PUT', `${itemPath(info.value.name)}:/content?@microsoft.graph.conflictBehavior=rename`, data, { 'Content-Type': 'application/octet-stream' });
        if (!r.ok)
            return r;
        item = r.value;
    }
    else {
        const s = await graph('POST', `${itemPath(info.value.name)}:/createUploadSession`, JSON.stringify({ item: { '@microsoft.graph.conflictBehavior': 'rename' } }), { 'Content-Type': 'application/json' });
        if (!s.ok)
            return s;
        const uploadUrl = s.value.uploadUrl;
        for (let start = 0; start < data.length; start += CHUNK) {
            const end = Math.min(start + CHUNK, data.length);
            // The upload URL is pre-authenticated: no Authorization header.
            const res = await httpRequest(uploadUrl, {
                method: 'PUT',
                maxRetries: 2,
                timeoutMs: 180000,
                headers: { 'Content-Length': String(end - start), 'Content-Range': `bytes ${start}-${end - 1}/${data.length}` },
                body: data.subarray(start, end),
            });
            if (!res.ok)
                return res;
            if (end === data.length)
                item = res.value.data;
        }
    }
    if (!item?.id)
        return err(createError(ErrorCode.API_ERROR, 'Upload did not return a drive item'));
    const full = await graph('GET', `/me/drive/items/${item.id}?$select=id,name,size,webUrl,sharepointIds,parentReference,file`);
    if (!full.ok)
        return full;
    const drive = await graph('GET', '/me/drive?$select=webUrl');
    if (!drive.ok)
        return drive;
    const it = full.value;
    const sp = it.sharepointIds || {};
    const siteUrl = (sp.siteUrl || '').replace(/\/$/, '');
    // Direct file URL (Graph webUrl for Office files is a Doc.aspx viewer link).
    const objectUrl = `${drive.value.webUrl.replace(/\/$/, '')}/${encodeURIComponent(CHAT_FILES_FOLDER)}/${encodeURIComponent(it.name)}`;
    return ok({
        itemId: it.id,
        uniqueId: (sp.listItemUniqueId || '').toLowerCase(),
        name: it.name,
        size: it.size,
        ext: extname(it.name).replace('.', '').toLowerCase(),
        webUrl: it.webUrl,
        objectUrl,
        siteUrl,
    });
}

/** Read access for the given e-mails, without sending an e-mail invitation. */
export async function grantRead(itemId, emails) {
    if (!emails?.length)
        return ok({ granted: [] });
    const body = {
        requireSignIn: true,
        sendInvitation: false,
        roles: ['read'],
        recipients: emails.map(e => ({ email: e })),
    };
    const r = await graph('POST', `/me/drive/items/${itemId}/invite`, JSON.stringify(body), { 'Content-Type': 'application/json' });
    if (!r.ok)
        return r;
    return ok({ granted: emails });
}

/** properties.files entry in the format the Teams web client posts. */
export function buildFilesProperty(f) {
    return JSON.stringify([{
            '@type': 'http://schema.skype.com/File',
            version: 2,
            id: f.uniqueId,
            baseUrl: `${f.siteUrl}/`,
            type: f.ext,
            title: f.name,
            state: 'active',
            objectUrl: f.objectUrl,
            providerData: '',
            itemid: f.uniqueId,
            fileName: f.name,
            fileType: f.ext,
            fileInfo: {
                itemId: null,
                fileUrl: f.objectUrl,
                siteUrl: `${f.siteUrl}/`,
                serverRelativeUrl: '',
                shareUrl: null,
                shareId: null,
            },
            botFileProperties: {},
            permissionScope: 'users',
            filePreview: {},
            fileChicletState: { serviceName: 'p2p', state: 'active' },
        }]);
}

/** Posts the message with the file card. */
export async function postFileMessage(conversationId, file, text) {
    const authResult = requireMessageAuthWithConfig();
    if (!authResult.ok)
        return authResult;
    const { auth, region, baseUrl } = authResult.value;
    const parts = [];
    if (text && text.trim())
        parts.push(`<p>${escapeHtmlChars(text.trim()).replace(/\n/g, '<br>')}</p>`);
    parts.push(`<p><a href="${escapeHtmlChars(file.webUrl)}">${escapeHtmlChars(file.name)}</a></p>`);
    const clientMessageId = generateClientMessageId();
    const body = {
        content: parts.join(''),
        messagetype: 'RichText/Html',
        contenttype: 'text',
        imdisplayname: getUserDisplayName() || 'User',
        clientmessageid: clientMessageId,
        properties: { files: buildFilesProperty(file) },
    };
    const res = await httpRequest(CHATSVC_API.messages(region, conversationId, undefined, baseUrl), {
        method: 'POST',
        maxRetries: 1,
        headers: getMessagingHeaders(auth.skypeToken, auth.authToken, baseUrl),
        body: JSON.stringify(body),
    });
    if (!res.ok) {
        if (res.error.code === ErrorCode.NOT_FOUND) {
            return err(createError(ErrorCode.NOT_FOUND, 'Chat not found. If this 1:1 chat was never used, send a short text with teams_send_message first, then retry.', { retryable: false }));
        }
        return res;
    }
    return ok({ messageId: clientMessageId, serverMessageId: res.value.data?.OriginalArrivalTime ? String(res.value.data.OriginalArrivalTime) : undefined });
}
