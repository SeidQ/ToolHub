package ocmagent;

import java.io.ByteArrayInputStream;
import java.io.ByteArrayOutputStream;
import java.io.FilterInputStream;
import java.io.FilterOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.io.ObjectInputStream;
import java.io.ObjectStreamClass;
import java.io.OutputStream;
import java.lang.reflect.Array;
import java.lang.reflect.Field;
import java.lang.reflect.Method;
import java.net.HttpURLConnection;
import java.net.URL;
import java.net.URLConnection;
import java.net.URLStreamHandler;
import java.text.SimpleDateFormat;
import java.util.ArrayList;
import java.util.Collection;
import java.util.Date;
import java.util.Iterator;
import java.util.LinkedList;
import java.util.List;
import java.util.Map;

/**
 * Traces OCM client -> server calls (OCMHome.sendRequest: Java-serialized Vector over HTTP POST).
 * The servlet URL fields of OCMHome are replaced by URLs with a wrapping stream handler, so every
 * request/response is copied, decoded with OCM's class loader and summarised. Passwords and the
 * session key are never recorded.
 */
final class Trace {
    static final int MAX = 300;
    static final String[] FIELDS = {"servletURL", "servletURLLazy", "servletURL_"};
    private static final LinkedList<String> calls = new LinkedList<String>();
    private static long seq = 0;
    static volatile ClassLoader ocmLoader;

    private Trace() {}

    /** Wrap OCMHome servlet URLs (idempotent). Returns a JSON fragment describing the result. */
    static synchronized String install() {
        try {
            Class<?> mainCls = null;
            for (Window0 w : Window0.all()) {
                if (w.cls.getName().equals("com.azercell.ocm.gui.OCMMain")) { mainCls = w.cls; break; }
            }
            if (mainCls == null) return "\"installed\":false,\"reason\":\"OCMMain window not found\"";
            ocmLoader = mainCls.getClassLoader();
            Object main = mainCls.getMethod("getInstance").invoke(null);
            Object home = mainCls.getMethod("getHome").invoke(main);
            StringBuilder sb = new StringBuilder("\"installed\":true,\"fields\":{");
            int n = 0;
            for (int i = 0; i < FIELDS.length; i++) {
                Field f;
                try { f = home.getClass().getDeclaredField(FIELDS[i]); } catch (NoSuchFieldException e) { continue; }
                f.setAccessible(true);
                URL u = (URL) f.get(home);
                if (n++ > 0) sb.append(',');
                sb.append(Json.q(FIELDS[i])).append(':');
                if (u == null) { sb.append("null"); continue; }
                if ("ocmtrace".equals(u.getRef())) { sb.append(Json.q("already wrapped")); continue; }
                URL wrapped = new URL(u, u.toExternalForm() + "#ocmtrace", new Handler(u));
                f.set(home, wrapped);
                sb.append(Json.q(u.toExternalForm()));
            }
            return sb.append('}').toString();
        } catch (Throwable t) {
            return "\"installed\":false,\"reason\":" + Json.q(String.valueOf(t));
        }
    }

    static synchronized void add(String json) {
        seq++;
        calls.addLast(seq + "\u0000{\"seq\":" + seq + "," + json + "}");
        while (calls.size() > MAX) calls.removeFirst();
    }

    static synchronized String since(long s) {
        StringBuilder sb = new StringBuilder("\"last_seq\":").append(seq).append(",\"calls\":[");
        int n = 0;
        for (String e : calls) {
            int i = e.indexOf('\u0000');
            if (Long.parseLong(e.substring(0, i)) <= s) continue;
            if (n++ > 0) sb.append(',');
            sb.append(e.substring(i + 1));
        }
        return sb.append(']').toString();
    }

    static synchronized long lastSeq() { return seq; }

    // ------------------------------------------------------------------ decoding
    static Object decode(byte[] b) {
        if (b == null || b.length == 0) return null;
        try {
            final ClassLoader cl = ocmLoader;
            ObjectInputStream in = new ObjectInputStream(new ByteArrayInputStream(b)) {
                protected Class<?> resolveClass(ObjectStreamClass d) throws IOException, ClassNotFoundException {
                    try { return Class.forName(d.getName(), false, cl); } catch (ClassNotFoundException e) { return super.resolveClass(d); }
                }
            };
            try { return in.readObject(); } finally { in.close(); }
        } catch (Throwable t) {
            return new Undecodable(String.valueOf(t));
        }
    }

    static final class Undecodable {
        final String why;
        Undecodable(String w) { why = w; }
        public String toString() { return "<undecodable: " + why + ">"; }
    }

    static boolean secret(String cmd) {
        String c = cmd == null ? "" : cmd.toLowerCase();
        return c.indexOf("login") >= 0 || c.indexOf("pass") >= 0 || c.indexOf("memcached") >= 0 || c.indexOf("token") >= 0;
    }

    static String summary(Object o, int depth) {
        if (o == null) return "null";
        if (o instanceof String) return Json.q(trunc((String) o, 300));
        if (o instanceof Number || o instanceof Boolean) return String.valueOf(o);
        if (o instanceof Date) return Json.q(new SimpleDateFormat("yyyy-MM-dd'T'HH:mm:ss").format((Date) o));
        if (o instanceof Undecodable) return Json.q(o.toString());
        if (depth >= 3) return Json.q(type(o));
        if (o instanceof Collection) {
            Collection<?> c = (Collection<?>) o;
            StringBuilder sb = new StringBuilder("{\"type\":").append(Json.q(type(o))).append(",\"size\":").append(c.size()).append(",\"items\":[");
            int i = 0;
            for (Iterator<?> it = c.iterator(); it.hasNext() && i < 8; i++) {
                if (i > 0) sb.append(',');
                sb.append(summary(it.next(), depth + 1));
            }
            return sb.append("]}").toString();
        }
        if (o instanceof Map) {
            Map<?, ?> m = (Map<?, ?>) o;
            StringBuilder sb = new StringBuilder("{\"type\":").append(Json.q(type(o))).append(",\"size\":").append(m.size()).append(",\"entries\":{");
            int i = 0;
            for (Iterator<?> it = m.entrySet().iterator(); it.hasNext() && i < 12; i++) {
                Map.Entry<?, ?> e = (Map.Entry<?, ?>) it.next();
                if (i > 0) sb.append(',');
                sb.append(Json.q(String.valueOf(e.getKey()))).append(':').append(summary(e.getValue(), depth + 1));
            }
            return sb.append("}}").toString();
        }
        if (o.getClass().isArray()) {
            int len = Array.getLength(o);
            StringBuilder sb = new StringBuilder("{\"type\":").append(Json.q(type(o))).append(",\"size\":").append(len).append(",\"items\":[");
            for (int i = 0; i < Math.min(len, 8); i++) {
                if (i > 0) sb.append(',');
                sb.append(summary(Array.get(o, i), depth + 1));
            }
            return sb.append("]}").toString();
        }
        return "{\"type\":" + Json.q(type(o)) + ",\"text\":" + Json.q(trunc(String.valueOf(o), 300)) + "}";
    }

    static String type(Object o) {
        String n = o.getClass().getName();
        return n.substring(n.lastIndexOf('.') + 1);
    }

    static String trunc(String s, int n) { return s.length() <= n ? s : s.substring(0, n) + "...(" + s.length() + ")"; }

    /** Request = [command, args..., timestamp, office, "USER:VERSION:sessionKey"]. */
    static String requestJson(Object req) {
        if (!(req instanceof List)) return "\"command\":null,\"request\":" + summary(req, 0);
        List<?> v = (List<?>) req;
        String cmd = v.isEmpty() ? null : String.valueOf(v.get(0));
        int end = Math.max(1, v.size() - 3);
        StringBuilder sb = new StringBuilder("\"command\":").append(Json.q(cmd)).append(",\"args\":[");
        for (int i = 1; i < end; i++) {
            if (i > 1) sb.append(',');
            sb.append(secret(cmd) && i >= 2 ? "\"***\"" : summary(v.get(i), 1));
        }
        sb.append(']');
        if (v.size() >= 4) {
            sb.append(",\"client_time\":").append(summary(v.get(v.size() - 3), 1));
            sb.append(",\"office\":").append(summary(v.get(v.size() - 2), 1));
            String meta = String.valueOf(v.get(v.size() - 1));
            int c = meta.indexOf(':');
            sb.append(",\"user\":").append(Json.q(c > 0 ? meta.substring(0, c) : meta));
        }
        return sb.toString();
    }

    // ------------------------------------------------------------------ URL wrapping
    static final class Handler extends URLStreamHandler {
        final URL real;
        Handler(URL real) { this.real = real; }
        protected URLConnection openConnection(URL u) throws IOException {
            return new Conn(u, real.openConnection(), real);
        }
    }

    /** URLConnection that delegates to the real one and copies both bodies. */
    static final class Conn extends URLConnection {
        final URLConnection d;
        final URL real;
        final ByteArrayOutputStream reqBuf = new ByteArrayOutputStream();
        final ByteArrayOutputStream resBuf = new ByteArrayOutputStream();
        long t0;
        volatile boolean done;
        Object request;

        Conn(URL u, URLConnection d, URL real) { super(u); this.d = d; this.real = real; }

        public void connect() throws IOException { d.connect(); connected = true; }
        public void setDoOutput(boolean b) { d.setDoOutput(b); }
        public void setDoInput(boolean b) { d.setDoInput(b); }
        public boolean getDoOutput() { return d.getDoOutput(); }
        public boolean getDoInput() { return d.getDoInput(); }
        public void setUseCaches(boolean b) { d.setUseCaches(b); }
        public void setRequestProperty(String k, String v) { d.setRequestProperty(k, v); }
        public void addRequestProperty(String k, String v) { d.addRequestProperty(k, v); }
        public void setConnectTimeout(int t) { d.setConnectTimeout(t); }
        public void setReadTimeout(int t) { d.setReadTimeout(t); }
        public String getHeaderField(String n) { return d.getHeaderField(n); }
        public String getContentType() { return d.getContentType(); }
        public int getContentLength() { return d.getContentLength(); }

        public OutputStream getOutputStream() throws IOException {
            t0 = System.currentTimeMillis();
            return new FilterOutputStream(d.getOutputStream()) {
                public void write(int b) throws IOException { out.write(b); reqBuf.write(b); }
                public void write(byte[] b, int o, int l) throws IOException { out.write(b, o, l); reqBuf.write(b, o, l); }
                public void close() throws IOException { super.close(); request = decode(reqBuf.toByteArray()); }
            };
        }

        public InputStream getInputStream() throws IOException {
            if (t0 == 0) t0 = System.currentTimeMillis();
            final InputStream in;
            try {
                in = d.getInputStream();
            } catch (IOException e) {
                record(null, e);
                throw e;
            }
            return new FilterInputStream(in) {
                public int read() throws IOException {
                    int b = super.read();
                    if (b >= 0) resBuf.write(b);
                    return b;
                }
                public int read(byte[] b, int o, int l) throws IOException {
                    int n = super.read(b, o, l);
                    if (n > 0) resBuf.write(b, o, n);
                    return n;
                }
                public void close() throws IOException { super.close(); record(resBuf.toByteArray(), null); }
            };
        }

        void record(byte[] response, Throwable error) {
            if (done) return;
            done = true;
            try {
                long ms = System.currentTimeMillis() - t0;
                int status = -1;
                if (d instanceof HttpURLConnection) {
                    try { status = ((HttpURLConnection) d).getResponseCode(); } catch (Throwable ignored) {}
                }
                String cmd = request instanceof List && !((List<?>) request).isEmpty() ? String.valueOf(((List<?>) request).get(0)) : null;
                String path = real.getPath();
                StringBuilder sb = new StringBuilder();
                sb.append("\"time\":").append(Json.q(new SimpleDateFormat("yyyy-MM-dd'T'HH:mm:ss.SSSZ").format(new Date(t0))))
                  .append(",\"endpoint\":").append(Json.q("POST " + real.getProtocol() + "://" + real.getHost() + (real.getPort() > 0 ? ":" + real.getPort() : "") + path))
                  .append(",\"http_status\":").append(status)
                  .append(",\"ms\":").append(ms)
                  .append(',').append(requestJson(request))
                  .append(",\"request_bytes\":").append(reqBuf.size());
                if (error != null) {
                    sb.append(",\"error\":").append(Json.q(String.valueOf(error)));
                } else {
                    Object res = secret(cmd) ? "***" : decode(response);
                    sb.append(",\"response_bytes\":").append(response == null ? 0 : response.length)
                      .append(",\"response\":").append(summary(res, 0));
                    if (res instanceof String) {
                        String s = (String) res;
                        if (s.startsWith("ERROR") || s.equals("SESSION_INVALID") || s.equals("VERSION_INVALID") || s.equals("ENDPOINT_NOT_FOUND"))
                            sb.append(",\"server_error\":true");
                    }
                }
                add(sb.toString());
            } catch (Throwable t) {
                add("\"error\":" + Json.q("trace failure: " + t));
            }
        }
    }

    /** Small helper to find OCM classes from visible windows without touching OCM code. */
    static final class Window0 {
        final Class<?> cls;
        Window0(Class<?> c) { cls = c; }
        static List<Window0> all() {
            List<Window0> out = new ArrayList<Window0>();
            java.awt.Window[] ws = java.awt.Window.getWindows();
            for (int i = 0; i < ws.length; i++) out.add(new Window0(ws[i].getClass()));
            return out;
        }
    }

    // keep Method import used (Java 6 javac warns otherwise on some setups)
    static Method unused() { return null; }
}
