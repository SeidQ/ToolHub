/**
 * Transcript API client for meeting transcript operations.
 *
 * Uses Substrate WorkingSetFiles API to fetch meeting transcripts.
 * The transcript is embedded as JSON in the WorkingSetFiles response,
 * using the same Substrate token already used for search.
 *
 * Flow: threadId → Substrate WorkingSetFiles (filter by MeetingThreadId) → parse TranscriptJson
 */
import { httpRequest } from '../utils/http.js';
import { ok, err } from '../types/result.js';
import { ErrorCode, createError } from '../types/errors.js';
import { requireMessageAuth, requireSubstrateTokenAsync } from '../utils/auth-guards.js';
import { formatTranscriptText, parseVttTranscript } from '../utils/parsers.js';
import { getThreadMessages } from './chatsvc-messaging.js';
import { MAX_THREAD_LIMIT } from '../constants.js';
// ─────────────────────────────────────────────────────────────────────────────
// Constants
// ─────────────────────────────────────────────────────────────────────────────
/** Substrate WorkingSetFiles endpoint for finding meeting recordings + transcripts. */
const WORKING_SET_FILES_URL = 'https://substrate.office.com/api/beta/me/WorkingSetFiles/';
/** Fields to select from WorkingSetFiles. */
const WORKING_SET_SELECT = [
    'SharePointItem',
    'Visualization',
    'ItemProperties/Default/MeetingCallId',
    'ItemProperties/Default/DriveId',
    'ItemProperties/Default/RecordingStartDateTime',
    'ItemProperties/Default/RecordingEndDateTime',
    'ItemProperties/Default/TranscriptJson',
    'ItemProperties/Default/DocumentLink',
].join(',');
// ─────────────────────────────────────────────────────────────────────────────
// API Functions
// ─────────────────────────────────────────────────────────────────────────────
/**
 * Gets the transcript for a meeting by its thread ID.
 *
 * Uses Substrate WorkingSetFiles to find the recording associated with the
 * meeting thread, then extracts the embedded TranscriptJson.
 *
 * @param threadId - The meeting thread ID (e.g., "19:meeting_xxx@thread.v2")
 * @param meetingDate - ISO date string of the meeting (used to narrow the search window)
 * @returns Parsed transcript with entries and formatted text
 */
export async function getTranscriptContent(threadId, meetingDate) {
    const authResult = await requireSubstrateTokenAsync();
    if (!authResult.ok) {
        // LOCAL PATCH: Substrate token unavailable -> try the meeting chat (skype token) path.
        const fromChat = await getTranscriptFromMeetingChat(threadId, meetingDate);
        if (fromChat && fromChat.ok)
            return fromChat;
        return authResult;
    }
    const token = authResult.value;
    // Build date filter: search ±1 day around the meeting date, or last 30 days
    let dateFilter = '';
    if (meetingDate) {
        const date = new Date(meetingDate);
        const dayBefore = new Date(date);
        dayBefore.setDate(dayBefore.getDate() - 1);
        const dayAfter = new Date(date);
        dayAfter.setDate(dayAfter.getDate() + 1);
        dateFilter = ` AND FileCreatedTime gt ${dayBefore.toISOString()} AND FileCreatedTime lt ${dayAfter.toISOString()}`;
    }
    const filter = `ItemProperties/Default/MeetingThreadId eq '${threadId}'${dateFilter}`;
    const url = `${WORKING_SET_FILES_URL}?$filter=${encodeURIComponent(filter)}&$orderby=${encodeURIComponent('FileCreatedTime desc')}&$select=${encodeURIComponent(WORKING_SET_SELECT)}`;
    const response = await httpRequest(url, {
        method: 'GET',
        headers: {
            'Authorization': `Bearer ${token}`,
            'Accept': 'application/json',
            'Content-Type': 'application/json',
            'Prefer': 'substrate.flexibleschema,outlook.data-source="Substrate",exchange.behavior="SubstrateFiles"',
        },
    });
    if (!response.ok) {
        // LOCAL PATCH: Substrate WorkingSetFiles can return 401/403 for this tenant
        // (reported as AUTH_EXPIRED). The meeting chat amsTranscript path still works, so fall back to it.
        const fromChat = await getTranscriptFromMeetingChat(threadId, meetingDate);
        if (fromChat && fromChat.ok)
            return fromChat;
        return response;
    }
    const data = response.value.data;
    const items = data.value;
    if (!items || items.length === 0) {
        // WorkingSetFiles only indexes recordings in the user's own working set; a recording
        // stored in another organiser's OneDrive is reachable via the meeting chat instead.
        const fromChat = await getTranscriptFromMeetingChat(threadId, meetingDate);
        if (fromChat)
            return fromChat;
        return err(createError(ErrorCode.NOT_FOUND, 'No recording found for this meeting. Transcription may not have been enabled, or the recording has not finished processing.', { suggestions: [
                'Check that transcription/recording was enabled during the meeting',
                'Wait a few minutes if the meeting just ended',
                'The meeting organiser must have recording enabled',
            ] }));
    }
    const item = items[0];
    const props = item.ItemProperties?.Default;
    const viz = item.Visualization;
    // Extract TranscriptJson
    const transcriptJsonStr = props?.TranscriptJson;
    if (!transcriptJsonStr) {
        return err(createError(ErrorCode.NOT_FOUND, 'Recording found but no transcript available. Transcription may not have been enabled for this meeting.', { suggestions: ['Check that transcription was enabled during the meeting'] }));
    }
    // Parse the transcript JSON
    let transcriptData;
    try {
        transcriptData = JSON.parse(transcriptJsonStr);
    }
    catch (parseError) {
        return err(createError(ErrorCode.UNKNOWN, `Failed to parse transcript data: ${parseError instanceof Error ? parseError.message : 'unknown error'}`));
    }
    const rawEntries = transcriptData.entries || [];
    if (rawEntries.length === 0) {
        return err(createError(ErrorCode.NOT_FOUND, 'Transcript is empty — no speech was detected during the meeting.'));
    }
    // Map to TranscriptEntry format
    // Substrate returns timestamps with microsecond precision (extra 4 trailing zeros) — normalise to milliseconds
    const entries = rawEntries.map(e => ({
        startTime: (e.startOffset || '').replace(/0{4}$/, ''),
        endTime: (e.endOffset || '').replace(/0{4}$/, ''),
        speaker: e.speakerDisplayName || '',
        text: e.text || '',
    }));
    return ok(buildTranscriptResult(threadId, entries, {
        meetingTitle: viz?.Title,
        recordingStartTime: props?.RecordingStartDateTime,
        recordingEndTime: props?.RecordingEndDateTime,
    }));
}
function buildTranscriptResult(threadId, entries, meta) {
    return {
        ...meta,
        threadId,
        entries,
        formattedText: formatTranscriptText(entries),
        entryCount: entries.length,
        speakers: [...new Set(entries.map(e => e.speaker).filter(s => s.length > 0))],
    };
}
/**
 * Fallback: finds the newest recording message in the meeting chat and fetches its
 * `amsTranscript` (WebVTT) from the Teams async media gateway with the skype token.
 * Returns null when the chat has no transcript link, so the caller reports NOT_FOUND.
 */
async function getTranscriptFromMeetingChat(threadId, meetingDate) {
    const auth = requireMessageAuth();
    if (!auth.ok)
        return auth;
    // shortcut: only scans the newest MAX_THREAD_LIMIT messages, page back if busy meeting chats miss recordings
    const thread = await getThreadMessages(threadId, { limit: MAX_THREAD_LIMIT });
    if (!thread.ok)
        return thread;
    const withTranscript = thread.value.messages.filter(m => m.links?.some(l => l.contentType === 'amsTranscript'));
    // LOCAL PATCH: for recurring meetings pick the recording closest to meetingDate (default: newest).
    let recording = withTranscript[0];
    if (meetingDate && withTranscript.length > 1) {
        const target = new Date(meetingDate).getTime();
        if (!Number.isNaN(target)) {
            recording = withTranscript.reduce((best, m) => Math.abs(new Date(m.timestamp).getTime() - target) < Math.abs(new Date(best.timestamp).getTime() - target) ? m : best, withTranscript[0]);
        }
    }
    const transcriptUrl = recording?.links?.find(l => l.contentType === 'amsTranscript')?.url;
    if (!recording || !transcriptUrl)
        return null;
    const response = await httpRequest(transcriptUrl, {
        method: 'GET',
        headers: { 'Authorization': `skype_token ${auth.value.skypeToken}` },
    });
    if (!response.ok)
        return response;
    const entries = parseVttTranscript(String(response.value.data));
    if (entries.length === 0) {
        return err(createError(ErrorCode.NOT_FOUND, 'Transcript is empty — no speech was detected during the meeting.'));
    }
    return ok(buildTranscriptResult(threadId, entries, {
        meetingTitle: recording.content.replace(/\s*Play$/, '') || undefined,
        recordingEndTime: recording.timestamp,
    }));
}
