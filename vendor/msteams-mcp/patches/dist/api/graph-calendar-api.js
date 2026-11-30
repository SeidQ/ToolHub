/**
 * LOCAL ADDITION (not part of upstream msteams-mcp 0.32.1).
 *
 * Calendar write operations through Microsoft Graph, using the Graph token that the Teams web
 * session already holds (scope Calendars.ReadWrite). Works with classic and new Outlook alike,
 * because it writes to the Exchange mailbox directly.
 *
 * Event IDs returned by teams_get_meetings are Exchange item IDs and resolve in Graph /me/events.
 */
import { httpRequest } from '../utils/http.js';
import { ok, err } from '../types/result.js';
import { ErrorCode, createError } from '../types/errors.js';
import { requireGraphTokenAsync } from '../utils/auth-guards.js';

const GRAPH = 'https://graph.microsoft.com/v1.0';
export const DEFAULT_TIME_ZONE = 'Azerbaijan Standard Time';
const EVENT_SELECT = 'id,subject,start,end,location,isOrganizer,isOnlineMeeting,onlineMeeting,attendees,organizer,responseStatus,isCancelled,webLink,type,seriesMasterId';

async function graph(method, path, body) {
    const tok = await requireGraphTokenAsync();
    if (!tok.ok)
        return tok;
    const res = await httpRequest(GRAPH + path, {
        method,
        // Writes are not retried: a retried POST could create a duplicate meeting.
        maxRetries: method === 'GET' ? 3 : 1,
        headers: {
            'Authorization': `Bearer ${tok.value}`,
            'Accept': 'application/json',
            'Content-Type': 'application/json',
            'Prefer': `outlook.timezone="${DEFAULT_TIME_ZONE}"`,
        },
        body: body === undefined ? undefined : JSON.stringify(body),
    });
    return res.ok ? ok(res.value.data) : res;
}

/** "2026-12-02T10:00" (local, in timeZone) or an ISO string with Z/offset (converted to UTC). */
export function toGraphDateTime(value, timeZone = DEFAULT_TIME_ZONE) {
    if (!value)
        return null;
    const v = String(value).trim();
    if (/([zZ]|[+-]\d\d:?\d\d)$/.test(v)) {
        const d = new Date(v);
        if (Number.isNaN(d.getTime()))
            return null;
        return { dateTime: d.toISOString().slice(0, 19), timeZone: 'UTC' };
    }
    if (!/^\d{4}-\d\d-\d\dT\d\d:\d\d(:\d\d)?$/.test(v))
        return null;
    return { dateTime: v.length === 16 ? v + ':00' : v, timeZone };
}

function addMinutes(gdt, minutes) {
    // Date arithmetic on the wall-clock value; the time zone label stays the same.
    const d = new Date(gdt.dateTime + 'Z');
    d.setUTCMinutes(d.getUTCMinutes() + minutes);
    return { dateTime: d.toISOString().slice(0, 19), timeZone: gdt.timeZone };
}

function attendeeList(required = [], optional = []) {
    const mk = (type) => (a) => ({ emailAddress: { address: String(a).trim() }, type });
    return [...required.map(mk('required')), ...optional.map(mk('optional'))];
}

export function summarizeEvent(e) {
    if (!e)
        return e;
    return {
        id: e.id,
        subject: e.subject,
        start: e.start,
        end: e.end,
        location: e.location?.displayName || undefined,
        isOrganizer: e.isOrganizer,
        organizer: e.organizer?.emailAddress?.address,
        isOnlineMeeting: e.isOnlineMeeting,
        joinUrl: e.onlineMeeting?.joinUrl,
        myResponse: e.responseStatus?.response,
        isCancelled: e.isCancelled,
        type: e.type,
        attendees: (e.attendees || []).map(a => ({ email: a.emailAddress?.address, type: a.type, response: a.status?.response })),
        webLink: e.webLink,
    };
}

/**
 * Builds the Graph event body. Returns { ok:false } on invalid input.
 * kind: 'meeting' (Teams online meeting with attendees) or 'event' (personal calendar entry).
 */
export function buildEventPayload(input, kind) {
    const tz = input.timeZone || DEFAULT_TIME_ZONE;
    const start = toGraphDateTime(input.start, tz);
    if (!start)
        return err(createError(ErrorCode.INVALID_INPUT, 'start must be "YYYY-MM-DDTHH:MM" (local time) or an ISO string with Z/offset'));
    let end = input.end ? toGraphDateTime(input.end, tz) : null;
    if (input.end && !end)
        return err(createError(ErrorCode.INVALID_INPUT, 'end has an invalid format'));
    if (!end)
        end = addMinutes(start, input.durationMinutes ?? (input.isAllDay ? 1440 : 30));
    const body = {
        subject: input.subject,
        start,
        end,
    };
    if (input.body)
        body.body = { contentType: input.bodyIsHtml ? 'HTML' : 'Text', content: input.body };
    if (input.location)
        body.location = { displayName: input.location };
    if (input.reminderMinutes !== undefined) {
        body.isReminderOn = input.reminderMinutes >= 0;
        if (input.reminderMinutes >= 0)
            body.reminderMinutesBeforeStart = input.reminderMinutes;
    }
    if (input.showAs)
        body.showAs = input.showAs;
    if (input.isAllDay)
        body.isAllDay = true;
    if (kind === 'meeting') {
        body.isOnlineMeeting = input.isOnlineMeeting !== false;
        if (body.isOnlineMeeting)
            body.onlineMeetingProvider = 'teamsForBusiness';
        body.attendees = attendeeList(input.attendees, input.optionalAttendees);
        if (input.allowNewTimeProposals !== undefined)
            body.allowNewTimeProposals = input.allowNewTimeProposals;
    }
    return ok(body);
}

export async function createEvent(payload) {
    const r = await graph('POST', '/me/events', payload);
    return r.ok ? ok(summarizeEvent(r.value)) : r;
}

export async function getEvent(eventId) {
    const r = await graph('GET', `/me/events/${encodeURIComponent(eventId)}?$select=${EVENT_SELECT}`);
    return r.ok ? ok(r.value) : r;
}

export async function updateEvent(eventId, patch) {
    const r = await graph('PATCH', `/me/events/${encodeURIComponent(eventId)}`, patch);
    return r.ok ? ok(summarizeEvent(r.value)) : r;
}

/** Organizer with attendees -> /cancel (sends cancellation). Own entry without attendees -> DELETE. */
export async function cancelOrDeleteEvent(event, comment) {
    const hasAttendees = (event.attendees || []).length > 0;
    if (event.isOrganizer && hasAttendees) {
        const r = await graph('POST', `/me/events/${encodeURIComponent(event.id)}/cancel`, { comment: comment || '' });
        return r.ok ? ok({ action: 'cancelled', notified: true }) : r;
    }
    const r = await graph('DELETE', `/me/events/${encodeURIComponent(event.id)}`);
    return r.ok ? ok({ action: 'deleted', notified: false }) : r;
}

const RESPONSE_PATH = { accept: 'accept', tentative: 'tentativelyAccept', decline: 'decline' };

export async function respondToEvent(eventId, response, comment, sendResponse) {
    const path = RESPONSE_PATH[response];
    const r = await graph('POST', `/me/events/${encodeURIComponent(eventId)}/${path}`, {
        comment: comment || '',
        sendResponse: sendResponse !== false,
    });
    return r.ok ? ok({ response, sent: sendResponse !== false }) : r;
}
