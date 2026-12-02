package ocmagent;

import com.sun.net.httpserver.HttpExchange;
import com.sun.net.httpserver.HttpHandler;
import com.sun.net.httpserver.HttpServer;

import java.io.File;
import java.io.FileOutputStream;
import java.io.IOException;
import java.io.OutputStream;
import java.lang.instrument.Instrumentation;
import java.net.InetSocketAddress;
import java.net.URLDecoder;
import java.security.SecureRandom;
import java.util.HashMap;
import java.util.Map;
import java.util.concurrent.Executors;

/**
 * Java agent for OCM UI testing. Loaded via -javaagent (JAVA_TOOL_OPTIONS).
 * Exposes a localhost-only HTTP API protected by a random token.
 * Java 6 compatible: no lambdas, no diamond, no try-with-resources.
 */
public final class OcmAgent {
    static final int DEFAULT_PORT = 17321;
    static String token;
    static volatile boolean started = false;

    private OcmAgent() {}

    public static void premain(String args, Instrumentation inst) {
        start(args);
    }

    public static void agentmain(String args, Instrumentation inst) {
        start(args);
    }

    static synchronized void start(String args) {
        if (started) return;
        started = true;
        int port = DEFAULT_PORT;
        if (args != null && args.trim().length() > 0) {
            try { port = Integer.parseInt(args.trim()); } catch (NumberFormatException ignored) {}
        }
        try {
            EventLog.install();
            token = newToken();
            writeTokenFile(port);
            HttpServer server = HttpServer.create(new InetSocketAddress("127.0.0.1", port), 0);
            server.createContext("/", new Router());
            server.setExecutor(Executors.newFixedThreadPool(2));
            server.start();
            log("listening on 127.0.0.1:" + port);
        } catch (Throwable t) {
            log("failed to start: " + t);
        }
    }

    static String newToken() {
        SecureRandom r = new SecureRandom();
        byte[] b = new byte[16];
        r.nextBytes(b);
        StringBuilder sb = new StringBuilder();
        for (int i = 0; i < b.length; i++) {
            sb.append(Integer.toHexString((b[i] & 0xff) | 0x100).substring(1));
        }
        return sb.toString();
    }

    static void writeTokenFile(int port) throws IOException {
        String tmp = System.getProperty("java.io.tmpdir");
        File f = new File(tmp, "ocm-agent.json");
        FileOutputStream out = new FileOutputStream(f);
        try {
            String s = "{\"port\":" + port + ",\"token\":\"" + token + "\",\"pid\":\"" + pid() + "\"}";
            out.write(s.getBytes("UTF-8"));
        } finally {
            out.close();
        }
        log("token file: " + f.getAbsolutePath());
    }

    static String pid() {
        String n = java.lang.management.ManagementFactory.getRuntimeMXBean().getName();
        int i = n.indexOf('@');
        return i > 0 ? n.substring(0, i) : n;
    }

    static void log(String s) {
        System.err.println("[ocm-agent] " + s);
    }

    static Map<String, String> query(HttpExchange ex) {
        Map<String, String> m = new HashMap<String, String>();
        String q = ex.getRequestURI().getRawQuery();
        if (q == null) return m;
        String[] parts = q.split("&");
        for (int i = 0; i < parts.length; i++) {
            String p = parts[i];
            int eq = p.indexOf('=');
            try {
                if (eq < 0) m.put(URLDecoder.decode(p, "UTF-8"), "");
                else m.put(URLDecoder.decode(p.substring(0, eq), "UTF-8"), URLDecoder.decode(p.substring(eq + 1), "UTF-8"));
            } catch (Exception ignored) {}
        }
        return m;
    }

    static void send(HttpExchange ex, int code, String body) throws IOException {
        byte[] b = body.getBytes("UTF-8");
        ex.getResponseHeaders().set("Content-Type", "application/json; charset=utf-8");
        ex.sendResponseHeaders(code, b.length);
        OutputStream os = ex.getResponseBody();
        try { os.write(b); } finally { os.close(); }
    }

    static final class Router implements HttpHandler {
        public void handle(HttpExchange ex) throws IOException {
            try {
                if (!"127.0.0.1".equals(ex.getRemoteAddress().getAddress().getHostAddress())) {
                    send(ex, 403, Json.err("forbidden"));
                    return;
                }
                Map<String, String> q = query(ex);
                String t = ex.getRequestHeaders().getFirst("X-Token");
                if (t == null) t = q.get("token");
                if (t == null || !t.equals(token)) {
                    send(ex, 401, Json.err("bad token"));
                    return;
                }
                String path = ex.getRequestURI().getPath();
                String out = Api.dispatch(path, q);
                send(ex, out == null ? 404 : 200, out == null ? Json.err("unknown endpoint " + path) : out);
            } catch (Throwable th) {
                send(ex, 500, Json.err(String.valueOf(th)));
            }
        }
    }
}
