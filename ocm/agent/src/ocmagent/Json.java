package ocmagent;

/** Minimal JSON helpers (Java 6). */
final class Json {
    private Json() {}

    static String q(String s) {
        if (s == null) return "null";
        StringBuilder sb = new StringBuilder(s.length() + 2);
        sb.append('"');
        for (int i = 0; i < s.length(); i++) {
            char c = s.charAt(i);
            switch (c) {
                case '"': sb.append("\\\""); break;
                case '\\': sb.append("\\\\"); break;
                case '\n': sb.append("\\n"); break;
                case '\r': sb.append("\\r"); break;
                case '\t': sb.append("\\t"); break;
                default:
                    if (c < 0x20) sb.append(String.format("\\u%04x", Integer.valueOf(c)));
                    else sb.append(c);
            }
        }
        sb.append('"');
        return sb.toString();
    }

    static String err(String msg) {
        return "{\"ok\":false,\"error\":" + q(msg) + "}";
    }

    static String ok(String body) {
        return "{\"ok\":true," + body + "}";
    }
}
