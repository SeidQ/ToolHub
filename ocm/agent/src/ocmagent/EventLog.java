package ocmagent;

import java.awt.AWTEvent;
import java.awt.Toolkit;
import java.awt.Window;
import java.awt.event.AWTEventListener;
import java.awt.event.WindowEvent;
import java.text.SimpleDateFormat;
import java.util.ArrayList;
import java.util.Date;
import java.util.LinkedList;
import java.util.List;

/**
 * Records window/dialog open and close events (including JOptionPane pop-ups)
 * with their visible text, so error pop-ups are never missed.
 */
final class EventLog {
    static final int MAX = 500;
    private static final LinkedList<String> events = new LinkedList<String>();
    private static long seq = 0;

    private EventLog() {}

    static void install() {
        Toolkit.getDefaultToolkit().addAWTEventListener(new AWTEventListener() {
            public void eventDispatched(AWTEvent e) {
                if (!(e instanceof WindowEvent)) return;
                int id = e.getID();
                if (id != WindowEvent.WINDOW_OPENED && id != WindowEvent.WINDOW_CLOSED) return;
                Object src = e.getSource();
                if (!(src instanceof Window)) return;
                Window w = (Window) src;
                String kind = id == WindowEvent.WINDOW_OPENED ? "window_opened" : "window_closed";
                String text = id == WindowEvent.WINDOW_OPENED ? Ui.allText(w) : "";
                add(kind, Ui.title(w), w.getClass().getName(), Ui.messageType(w), text);
            }
        }, AWTEvent.WINDOW_EVENT_MASK);
    }

    static synchronized void add(String kind, String title, String cls, String msgType, String text) {
        seq++;
        String ts = new SimpleDateFormat("yyyy-MM-dd'T'HH:mm:ss.SSSZ").format(new Date());
        String ev = "{\"seq\":" + seq + ",\"time\":" + Json.q(ts) + ",\"kind\":" + Json.q(kind)
                + ",\"title\":" + Json.q(title) + ",\"class\":" + Json.q(cls)
                + ",\"message_type\":" + Json.q(msgType) + ",\"text\":" + Json.q(text) + "}";
        events.addLast(seq + "\u0000" + ev);
        while (events.size() > MAX) events.removeFirst();
    }

    static synchronized String since(long s) {
        List<String> out = new ArrayList<String>();
        for (String e : events) {
            int i = e.indexOf('\u0000');
            long n = Long.parseLong(e.substring(0, i));
            if (n > s) out.add(e.substring(i + 1));
        }
        StringBuilder sb = new StringBuilder();
        sb.append("\"last_seq\":").append(seq).append(",\"events\":[");
        for (int i = 0; i < out.size(); i++) {
            if (i > 0) sb.append(',');
            sb.append(out.get(i));
        }
        sb.append(']');
        return sb.toString();
    }
}
