/**
 * LOCAL ADDITION (not part of upstream msteams-mcp 0.32.1).
 *
 * Calendar write tools via Microsoft Graph (Teams session token, Calendars.ReadWrite):
 *   teams_create_meeting, teams_add_calendar_event, teams_update_meeting,
 *   teams_cancel_meeting, teams_respond_meeting.
 *
 * Every tool defaults to dryRun=true: it returns a preview and changes nothing.
 * Call again with dryRun=false after the user has confirmed.
 */
import { z } from 'zod';
import { handleApiResult } from './index.js';
import { ok, err } from '../types/result.js';
import { ErrorCode, createError } from '../types/errors.js';
import { buildEventPayload, createEvent, getEvent, updateEvent, cancelOrDeleteEvent, respondToEvent, summarizeEvent, toGraphDateTime, DEFAULT_TIME_ZONE, } from '../api/graph-calendar-api.js';

const email = z.string().trim().email();
const timeHelp = 'Local time "YYYY-MM-DDTHH:MM" in timeZone (default Azerbaijan Standard Time, Baku), or ISO with Z/offset.';
const dryRunProp = {
    type: 'boolean',
    description: 'Default true: only return a preview, change nothing. Show the preview to the user and call again with dryRun=false after they confirm.',
};
const common = {
    subject: { type: 'string', description: 'Title' },
    start: { type: 'string', description: `Start. ${timeHelp}` },
    end: { type: 'string', description: `End (optional). ${timeHelp}` },
    durationMinutes: { type: 'number', description: 'Used when end is omitted (default 30)' },
    timeZone: { type: 'string', description: `Windows time zone name (default "${DEFAULT_TIME_ZONE}")` },
    body: { type: 'string', description: 'Description / agenda' },
    bodyIsHtml: { type: 'boolean', description: 'true if body is HTML (default plain text)' },
    location: { type: 'string', description: 'Location text' },
    reminderMinutes: { type: 'number', description: 'Reminder before start in minutes; -1 = no reminder' },
};
const baseSchema = {
    subject: z.string().min(1),
    start: z.string().min(1),
    end: z.string().optional(),
    durationMinutes: z.number().int().min(1).max(1440 * 14).optional(),
    timeZone: z.string().optional(),
    body: z.string().optional(),
    bodyIsHtml: z.boolean().optional(),
    location: z.string().optional(),
    reminderMinutes: z.number().int().min(-1).max(40320).optional(),
    dryRun: z.boolean().optional().default(true),
};

function preview(action, data) {
    return ok({ dryRun: true, action, wouldSend: data, note: 'Nothing was changed. Show this to the user; call again with dryRun=false to apply.' });
}

// ─── teams_create_meeting ────────────────────────────────────────────────────
const CreateMeetingSchema = z.object({
    ...baseSchema,
    attendees: z.array(email).min(1),
    optionalAttendees: z.array(email).optional(),
    isOnlineMeeting: z.boolean().optional(),
    allowNewTimeProposals: z.boolean().optional(),
});
async function handleCreateMeeting(input) {
    const p = buildEventPayload(input, 'meeting');
    if (!p.ok)
        return handleApiResult(p, v => v);
    if (input.dryRun)
        return handleApiResult(preview('create_meeting (invitations will be e-mailed to attendees)', p.value), v => v);
    return handleApiResult(await createEvent(p.value), v => ({ created: true, event: v }));
}
const createMeetingTool = {
    definition: {
        name: 'teams_create_meeting',
        description: 'Create a meeting in your Outlook/Teams calendar and send invitations to attendees. By default it is a Teams online meeting (join link included). dryRun defaults to true (preview only).',
        inputSchema: {
            type: 'object',
            properties: {
                ...common,
                attendees: { type: 'array', items: { type: 'string' }, description: 'Required attendee e-mail addresses (use teams_search_people to resolve names)' },
                optionalAttendees: { type: 'array', items: { type: 'string' }, description: 'Optional attendee e-mails' },
                isOnlineMeeting: { type: 'boolean', description: 'Default true: create as Teams meeting with join link' },
                allowNewTimeProposals: { type: 'boolean', description: 'Allow attendees to propose a new time' },
                dryRun: dryRunProp,
            },
            required: ['subject', 'start', 'attendees'],
        },
    },
    schema: CreateMeetingSchema,
    handler: handleCreateMeeting,
};

// ─── teams_add_calendar_event ────────────────────────────────────────────────
const AddEventSchema = z.object({
    ...baseSchema,
    showAs: z.enum(['free', 'tentative', 'busy', 'oof', 'workingElsewhere']).optional(),
    isAllDay: z.boolean().optional(),
});
async function handleAddEvent(input) {
    const p = buildEventPayload(input, 'event');
    if (!p.ok)
        return handleApiResult(p, v => v);
    if (input.dryRun)
        return handleApiResult(preview('add_calendar_event (personal, no invitations)', p.value), v => v);
    return handleApiResult(await createEvent(p.value), v => ({ created: true, event: v }));
}
const addEventTool = {
    definition: {
        name: 'teams_add_calendar_event',
        description: 'Add a personal entry to your own calendar (no attendees, no invitations): reminder, focus time, out-of-office block. For all-day entries set isAllDay=true and start/end to midnight ("YYYY-MM-DDT00:00"). dryRun defaults to true.',
        inputSchema: {
            type: 'object',
            properties: {
                ...common,
                showAs: { type: 'string', enum: ['free', 'tentative', 'busy', 'oof', 'workingElsewhere'], description: 'Free/busy status (default busy)' },
                isAllDay: { type: 'boolean', description: 'All-day entry' },
                dryRun: dryRunProp,
            },
            required: ['subject', 'start'],
        },
    },
    schema: AddEventSchema,
    handler: handleAddEvent,
};

// ─── teams_update_meeting ────────────────────────────────────────────────────
const UpdateSchema = z.object({
    eventId: z.string().min(1),
    subject: z.string().min(1).optional(),
    start: z.string().optional(),
    end: z.string().optional(),
    timeZone: z.string().optional(),
    body: z.string().optional(),
    bodyIsHtml: z.boolean().optional(),
    location: z.string().optional(),
    addAttendees: z.array(email).optional(),
    removeAttendees: z.array(email).optional(),
    dryRun: z.boolean().optional().default(true),
});
async function handleUpdate(input) {
    const cur = await getEvent(input.eventId);
    if (!cur.ok)
        return handleApiResult(cur, v => v);
    const ev = cur.value;
    if (!ev.isOrganizer)
        return handleApiResult(err(createError(ErrorCode.ACCESS_DENIED, 'Only the organizer can change this meeting. Use teams_respond_meeting to accept/decline it.', { retryable: false })), v => v);
    const tz = input.timeZone || DEFAULT_TIME_ZONE;
    const patch = {};
    if (input.subject)
        patch.subject = input.subject;
    if (input.start) {
        const s = toGraphDateTime(input.start, tz);
        if (!s)
            return handleApiResult(err(createError(ErrorCode.INVALID_INPUT, 'start has an invalid format')), v => v);
        patch.start = s;
    }
    if (input.end) {
        const e = toGraphDateTime(input.end, tz);
        if (!e)
            return handleApiResult(err(createError(ErrorCode.INVALID_INPUT, 'end has an invalid format')), v => v);
        patch.end = e;
    }
    if (input.start && !input.end)
        return handleApiResult(err(createError(ErrorCode.INVALID_INPUT, 'When changing start, also pass end (the meeting length is not kept automatically).')), v => v);
    if (input.body !== undefined)
        patch.body = { contentType: input.bodyIsHtml ? 'HTML' : 'Text', content: input.body };
    if (input.location !== undefined)
        patch.location = { displayName: input.location };
    if (input.addAttendees?.length || input.removeAttendees?.length) {
        const remove = new Set((input.removeAttendees || []).map(a => a.toLowerCase()));
        const kept = (ev.attendees || []).filter(a => !remove.has((a.emailAddress?.address || '').toLowerCase()))
            .map(a => ({ emailAddress: { address: a.emailAddress.address, name: a.emailAddress.name }, type: a.type }));
        const have = new Set(kept.map(a => a.emailAddress.address.toLowerCase()));
        for (const a of input.addAttendees || [])
            if (!have.has(a.toLowerCase()))
                kept.push({ emailAddress: { address: a }, type: 'required' });
        patch.attendees = kept;
    }
    if (Object.keys(patch).length === 0)
        return handleApiResult(err(createError(ErrorCode.INVALID_INPUT, 'Nothing to change')), v => v);
    if (input.dryRun)
        return handleApiResult(preview('update_meeting (attendees get an update)', { current: summarizeEvent(ev), changes: patch }), v => v);
    return handleApiResult(await updateEvent(input.eventId, patch), v => ({ updated: true, event: v }));
}
const updateTool = {
    definition: {
        name: 'teams_update_meeting',
        description: 'Change a meeting/event you organize: subject, time, body, location, add/remove attendees. eventId = id from teams_get_meetings or from teams_create_meeting. Only changed fields are sent. dryRun defaults to true.',
        inputSchema: {
            type: 'object',
            properties: {
                eventId: { type: 'string', description: 'Event id (teams_get_meetings "id")' },
                subject: common.subject,
                start: { type: 'string', description: `New start (pass end too). ${timeHelp}` },
                end: { type: 'string', description: `New end. ${timeHelp}` },
                timeZone: common.timeZone,
                body: common.body,
                bodyIsHtml: common.bodyIsHtml,
                location: common.location,
                addAttendees: { type: 'array', items: { type: 'string' }, description: 'E-mails to add as required attendees' },
                removeAttendees: { type: 'array', items: { type: 'string' }, description: 'E-mails to remove' },
                dryRun: dryRunProp,
            },
            required: ['eventId'],
        },
    },
    schema: UpdateSchema,
    handler: handleUpdate,
};

// ─── teams_cancel_meeting ────────────────────────────────────────────────────
const CancelSchema = z.object({
    eventId: z.string().min(1),
    comment: z.string().optional(),
    dryRun: z.boolean().optional().default(true),
});
async function handleCancel(input) {
    const cur = await getEvent(input.eventId);
    if (!cur.ok)
        return handleApiResult(cur, v => v);
    const ev = cur.value;
    if (!ev.isOrganizer && (ev.attendees || []).length > 0)
        return handleApiResult(err(createError(ErrorCode.ACCESS_DENIED, 'You are not the organizer. Use teams_respond_meeting with response=decline instead.', { retryable: false })), v => v);
    if (input.dryRun) {
        const how = (ev.attendees || []).length > 0 ? 'cancel (cancellation e-mailed to attendees)' : 'delete (personal entry, nobody notified)';
        return handleApiResult(preview(how, { event: summarizeEvent(ev), comment: input.comment || '' }), v => v);
    }
    return handleApiResult(await cancelOrDeleteEvent(ev, input.comment), v => ({ ...v, eventId: input.eventId, subject: ev.subject }));
}
const cancelTool = {
    definition: {
        name: 'teams_cancel_meeting',
        description: 'Cancel a meeting you organize (attendees get a cancellation with the optional comment) or delete your own personal calendar entry. For a recurring series pass the series master id; an occurrence id cancels only that occurrence. dryRun defaults to true.',
        inputSchema: {
            type: 'object',
            properties: {
                eventId: { type: 'string', description: 'Event id (teams_get_meetings "id")' },
                comment: { type: 'string', description: 'Message included in the cancellation' },
                dryRun: dryRunProp,
            },
            required: ['eventId'],
        },
    },
    schema: CancelSchema,
    handler: handleCancel,
};

// ─── teams_respond_meeting ───────────────────────────────────────────────────
const RespondSchema = z.object({
    eventId: z.string().min(1),
    response: z.enum(['accept', 'tentative', 'decline']),
    comment: z.string().optional(),
    sendResponse: z.boolean().optional(),
    dryRun: z.boolean().optional().default(true),
});
async function handleRespond(input) {
    const cur = await getEvent(input.eventId);
    if (!cur.ok)
        return handleApiResult(cur, v => v);
    const ev = cur.value;
    if (ev.isOrganizer)
        return handleApiResult(err(createError(ErrorCode.INVALID_INPUT, 'You are the organizer of this meeting; there is no invitation to answer.', { retryable: false })), v => v);
    if (input.dryRun)
        return handleApiResult(preview(`respond: ${input.response}`, { event: summarizeEvent(ev), comment: input.comment || '', sendResponse: input.sendResponse !== false }), v => v);
    return handleApiResult(await respondToEvent(input.eventId, input.response, input.comment, input.sendResponse), v => ({ ...v, eventId: input.eventId, subject: ev.subject }));
}
const respondTool = {
    definition: {
        name: 'teams_respond_meeting',
        description: 'Accept, tentatively accept or decline a meeting invitation (eventId from teams_get_meetings). sendResponse=false answers without notifying the organizer. dryRun defaults to true.',
        inputSchema: {
            type: 'object',
            properties: {
                eventId: { type: 'string', description: 'Event id (teams_get_meetings "id")' },
                response: { type: 'string', enum: ['accept', 'tentative', 'decline'] },
                comment: { type: 'string', description: 'Optional message to the organizer' },
                sendResponse: { type: 'boolean', description: 'Default true: notify the organizer' },
                dryRun: dryRunProp,
            },
            required: ['eventId', 'response'],
        },
    },
    schema: RespondSchema,
    handler: handleRespond,
};

export const calendarWriteTools = [createMeetingTool, addEventTool, updateTool, cancelTool, respondTool];
