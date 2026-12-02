/**
 * Launcher for the teams MCP server (msteams-mcp) that works with and without the corporate VPN.
 *
 * On VPN, direct connections to Microsoft cloud (graph.microsoft.com, *.sharepoint.com,
 * login.microsoftonline.com) time out; Windows apps use the corporate proxy found via WPAD,
 * but Node.js ignores Windows proxy settings. This launcher checks once at start whether the
 * proxy is reachable and, if so, starts the server with Node's built-in env proxy support
 * (NODE_USE_ENV_PROXY=1 + HTTPS_PROXY/HTTP_PROXY/NO_PROXY, Node >= 24).
 *
 * Env overrides: TEAMS_PROXY (default http://10.0.139.95:8080), TEAMS_PROXY_MODE=auto|on|off,
 * TEAMS_NO_PROXY (extra hosts). After switching VPN on/off, reconnect the teams MCP server.
 * Diagnostics go to stderr (stdout is the MCP stdio channel).
 */
import net from 'node:net';
import { spawn } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import path from 'node:path';

const here = path.dirname(fileURLToPath(import.meta.url));
const SERVER = path.join(here, '..', 'vendor', 'msteams-mcp', 'node_modules', 'msteams-mcp', 'dist', 'index.js');
const PROXY = process.env.TEAMS_PROXY || 'http://10.0.139.95:8080';
const MODE = (process.env.TEAMS_PROXY_MODE || 'auto').toLowerCase();
const BASE_NO_PROXY = ['localhost', '127.0.0.1', '::1', '.azercell.com', '10.3.153.109', '10.3.153.110'];

function reachable(url, timeoutMs = 1500) {
    return new Promise(resolve => {
        let u;
        try { u = new URL(url); } catch { return resolve(false); }
        const s = net.connect({ host: u.hostname, port: Number(u.port) || 8080 });
        const done = ok => { s.destroy(); resolve(ok); };
        s.setTimeout(timeoutMs, () => done(false));
        s.once('connect', () => done(true));
        s.once('error', () => done(false));
    });
}

const env = { ...process.env };
let useProxy = MODE === 'on' || (MODE === 'auto' && await reachable(PROXY));
if (useProxy) {
    const noProxy = [...BASE_NO_PROXY, ...(env.NO_PROXY || '').split(','), ...(env.TEAMS_NO_PROXY || '').split(',')]
        .map(s => s.trim()).filter(Boolean);
    env.NODE_USE_ENV_PROXY = '1';
    env.HTTPS_PROXY = env.HTTP_PROXY = PROXY;
    env.NO_PROXY = [...new Set(noProxy)].join(',');
}
else {
    delete env.NODE_USE_ENV_PROXY;
}
process.stderr.write(`[teams-launch] proxy ${useProxy ? 'ON ' + PROXY : 'OFF (direct)'} mode=${MODE}\n`);

const child = spawn(process.execPath, [SERVER, ...process.argv.slice(2)], { env, stdio: 'inherit', windowsHide: true });
child.on('exit', (code, signal) => process.exit(code ?? (signal ? 1 : 0)));
for (const sig of ['SIGINT', 'SIGTERM'])
    process.on(sig, () => child.kill(sig));
