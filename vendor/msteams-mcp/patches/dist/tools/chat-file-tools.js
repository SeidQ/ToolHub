/**
 * LOCAL ADDITION (not part of upstream msteams-mcp 0.32.1).
 *
 * teams_send_file: send a local file to a Teams chat (upload to OneDrive "Microsoft Teams Chat Files",
 * share read-only with the recipients, post a message with the file card).
 * dryRun defaults to true (preview only, nothing uploaded or sent).
 */
import { z } from 'zod';
import { handleApiResult } from './index.js';
import { ok, err } from '../types/result.js';
import { ErrorCode, createError } from '../types/errors.js';
import { inspectLocalFile, uploadChatFile, grantRead, postFileMessage, CHAT_FILES_FOLDER } from '../api/graph-chatfiles-api.js';
import { SELF_CHAT_ID } from '../constants.js';

const SendFileSchema = z.object({
    conversationId: z.string().min(1),
    filePath: z.string().min(1),
    message: z.string().optional(),
    shareWith: z.array(z.string().trim().email()).optional(),
    dryRun: z.boolean().optional().default(true),
});

async function handleSendFile(input) {
    const info = await inspectLocalFile(input.filePath);
    if (!info.ok)
        return handleApiResult(info, v => v);
    const isSelf = input.conversationId === SELF_CHAT_ID;
    const shareWith = input.shareWith || [];
    if (!isSelf && shareWith.length === 0) {
        return handleApiResult(err(createError(ErrorCode.INVALID_INPUT, 'shareWith is required: e-mail(s) of the chat members who must be able to open the file (use teams_search_people).', { retryable: false })), v => v);
    }
    if (input.dryRun) {
        return handleApiResult(ok({
            dryRun: true,
            wouldSend: {
                conversationId: input.conversationId,
                file: info.value,
                uploadTo: `OneDrive/${CHAT_FILES_FOLDER}/${info.value.name}`,
                readAccessFor: shareWith,
                message: input.message || '',
            },
            note: 'Nothing was uploaded or sent. Show this to the user; call again with dryRun=false to send.',
        }), v => v);
    }
    let up;
    try {
        up = await uploadChatFile(input.filePath);
    }
    catch (e) {
        up = err(createError(ErrorCode.NETWORK_ERROR, `${e?.message || e}${e?.cause ? ' (' + (e.cause.code || e.cause.message || e.cause) + ')' : ''}`));
    }
    if (!up.ok)
        return handleApiResult(err(createError(up.error.code, `Step 1/3 (upload to OneDrive) failed: ${up.error.message}. Nothing was sent.`, { retryable: false })), v => v);
    const share = await grantRead(up.value.itemId, shareWith);
    if (!share.ok) {
        return handleApiResult(err(createError(share.error.code, `File uploaded (${up.value.webUrl}) but sharing failed: ${share.error.message}. Nothing was sent to the chat.`, { retryable: false })), v => v);
    }
    const sent = await postFileMessage(input.conversationId, up.value, input.message);
    if (!sent.ok) {
        return handleApiResult(err(createError(sent.error.code, `File uploaded and shared (${up.value.webUrl}) but the chat message failed: ${sent.error.message}`, { retryable: false })), v => v);
    }
    return handleApiResult(ok({
        sent: true,
        conversationId: input.conversationId,
        serverMessageId: sent.value.serverMessageId,
        file: { name: up.value.name, size: up.value.size, webUrl: up.value.webUrl },
        sharedWith: share.value.granted,
    }), v => v);
}

const sendFileTool = {
    definition: {
        name: 'teams_send_file',
        description: 'Send a local file to a Teams chat as a file attachment: uploads it to your OneDrive "Microsoft Teams Chat Files" folder, gives the recipients read access (no e-mail), and posts a message with the file card plus a link. conversationId from teams_get_chat / teams_list_chats ("48:notes" = yourself). dryRun defaults to true (preview only).',
        inputSchema: {
            type: 'object',
            properties: {
                conversationId: { type: 'string', description: 'Chat conversation ID (1:1 from teams_get_chat, group/meeting from teams_list_chats, or "48:notes")' },
                filePath: { type: 'string', description: 'Absolute path of the local file (max 50 MB)' },
                message: { type: 'string', description: 'Optional text shown with the file' },
                shareWith: { type: 'array', items: { type: 'string' }, description: 'E-mails of the chat members who get read access (required except for 48:notes)' },
                dryRun: { type: 'boolean', description: 'Default true: only return a preview. Call again with dryRun=false after the user confirms.' },
            },
            required: ['conversationId', 'filePath'],
        },
    },
    schema: SendFileSchema,
    handler: handleSendFile,
};

export const chatFileTools = [sendFileTool];
