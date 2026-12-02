/**
 * Tool registry - centralised tool management.
 *
 * All tools are registered here and can be looked up by name.
 */
import { ErrorCode, createError } from '../types/errors.js';
import { sectionTools } from './section-tools.js';
import { searchTools } from './search-tools.js';
import { messageTools } from './message-tools.js';
import { peopleTools } from './people-tools.js';
import { authTools } from './auth-tools.js';
import { meetingTools } from './meeting-tools.js';
import { fileTools } from './file-tools.js';
import { tagTools } from './tag-tools.js';
import { assignmentTools } from './assignment-tools.js';
// LOCAL ADDITION: calendar write tools via Graph (see calendar-write-tools.js)
import { calendarWriteTools } from './calendar-write-tools.js';
// LOCAL ADDITION: send a local file to a chat (see chat-file-tools.js)
import { chatFileTools } from './chat-file-tools.js';
// ─────────────────────────────────────────────────────────────────────────────
// Registry
// ─────────────────────────────────────────────────────────────────────────────
/** All registered tools (cast to base type for registry). */
const allTools = [
    ...searchTools,
    ...messageTools,
    ...sectionTools,
    ...peopleTools,
    ...authTools,
    ...meetingTools,
    ...calendarWriteTools,
    ...fileTools,
    ...chatFileTools,
    ...tagTools,
    ...assignmentTools,
];
/**
 * Tool names grouped by category, for `msteams help`. Derived from the same
 * arrays as the registry, so a new tool appears in help automatically.
 */
export const toolCategories = [
    { name: 'Account', tools: [...authTools, ...peopleTools].map(t => t.definition.name) },
    { name: 'Search', tools: searchTools.map(t => t.definition.name) },
    { name: 'Messages', tools: [...messageTools, ...sectionTools].map(t => t.definition.name) },
    { name: 'Meetings', tools: [...meetingTools, ...calendarWriteTools].map(t => t.definition.name) },
    { name: 'Files', tools: [...fileTools, ...chatFileTools, ...tagTools].map(t => t.definition.name) },
    { name: 'Assignments', tools: assignmentTools.map(t => t.definition.name) },
];
/** Lookup map for tools by name. */
const toolsByName = new Map(allTools.map(tool => [tool.definition.name, tool]));
// ─────────────────────────────────────────────────────────────────────────────
// Public API
// ─────────────────────────────────────────────────────────────────────────────
/**
 * Gets all tool definitions for MCP ListTools.
 */
export function getToolDefinitions() {
    return allTools.map(tool => tool.definition);
}
/**
 * Gets a tool by name.
 */
export function getTool(name) {
    return toolsByName.get(name);
}
/**
 * Invokes a tool by name with the given arguments.
 */
export async function invokeTool(name, args) {
    const tool = toolsByName.get(name);
    if (!tool) {
        return {
            success: false,
            error: createError(ErrorCode.INVALID_INPUT, `Unknown tool: ${name}`, { retryable: false }),
        };
    }
    // Validate input
    const parseResult = tool.schema.safeParse(args);
    if (!parseResult.success) {
        return {
            success: false,
            error: createError(ErrorCode.INVALID_INPUT, `Invalid input: ${parseResult.error.message}`, { retryable: false }),
        };
    }
    // Invoke handler
    return tool.handler(parseResult.data);
}
/**
 * Checks if a tool exists.
 */
export function hasTool(name) {
    return toolsByName.has(name);
}
