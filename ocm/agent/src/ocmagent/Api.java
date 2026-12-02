package ocmagent;

import java.awt.Component;
import java.awt.Window;
import java.util.List;
import java.util.Map;
import java.util.concurrent.atomic.AtomicReference;
import javax.swing.AbstractButton;
import javax.swing.JComboBox;
import javax.swing.JTabbedPane;
import javax.swing.JTable;
import javax.swing.SwingUtilities;
import javax.swing.text.JTextComponent;

/**
 * HTTP endpoints. All Swing access happens on the EDT.
 *
 * GET /ping
 * GET /windows
 * GET /tree?window=0&depth=40&all=0
 * GET /find?window=&name=&text=&class=
 * GET /events?since=0
 * GET /click?path=  | name= | text=   (+ optional window=)
 * GET /fill?path=|name=&value=
 * GET /select?path=|name=&value=     (JComboBox item text) or &index=
 * GET /tab?path=|name=&index=|title=
 * GET /table?path=|name=&max=200
 * GET /read?path=|name=
 */
final class Api {
    private Api() {}

    interface EdtCall { String call() throws Exception; }

    static String onEdt(final EdtCall c) throws Exception {
        if (SwingUtilities.isEventDispatchThread()) return c.call();
        final AtomicReference<String> res = new AtomicReference<String>();
        final AtomicReference<Exception> err = new AtomicReference<Exception>();
        SwingUtilities.invokeAndWait(new Runnable() {
            public void run() {
                try { res.set(c.call()); } catch (Exception e) { err.set(e); }
            }
        });
        if (err.get() != null) throw err.get();
        return res.get();
    }

    /** For actions that may open a modal dialog: do not block the HTTP thread. */
    static void later(final Runnable r) {
        SwingUtilities.invokeLater(r);
    }

    static String dispatch(String path, final Map<String, String> q) throws Exception {
        if ("/ping".equals(path)) {
            return Json.ok("\"agent\":\"ocm-agent\",\"java\":" + Json.q(System.getProperty("java.version")) + ",\"pid\":" + Json.q(OcmAgent.pid()));
        }
        if ("/events".equals(path)) {
            long s = 0;
            try { s = Long.parseLong(q.containsKey("since") ? q.get("since") : "0"); } catch (NumberFormatException ignored) {}
            return Json.ok(EventLog.since(s));
        }
        if ("/windows".equals(path)) return onEdt(new EdtCall() { public String call() { return windows(); } });
        if ("/tree".equals(path)) return onEdt(new EdtCall() { public String call() { return tree(q); } });
        if ("/find".equals(path)) return onEdt(new EdtCall() { public String call() { return find(q); } });
        if ("/read".equals(path)) return onEdt(new EdtCall() { public String call() { return read(q); } });
        if ("/table".equals(path)) return onEdt(new EdtCall() { public String call() { return table(q); } });
        if ("/fill".equals(path)) return onEdt(new EdtCall() { public String call() { return fill(q); } });
        if ("/select".equals(path)) return onEdt(new EdtCall() { public String call() { return select(q); } });
        if ("/tab".equals(path)) return onEdt(new EdtCall() { public String call() { return tab(q); } });
        if ("/click".equals(path)) return click(q);
        if ("/screenshot".equals(path)) return screenshot(q);
        if ("/trace_install".equals(path)) return Json.ok(Trace.install());
        if ("/trace".equals(path)) {
            long s = 0;
            try { s = Long.parseLong(q.containsKey("since") ? q.get("since") : "0"); } catch (NumberFormatException ignored) {}
            return Json.ok(Trace.since(s));
        }
        if ("/tree_items".equals(path)) return onEdt(new EdtCall() { public String call() { return treeItems(q); } });
        if ("/tree_click".equals(path)) return treeClick(q);
        if ("/table_click".equals(path)) return tableClick(q);
        if ("/mouse".equals(path)) return mouse(q);
        return null;
    }

    // ------------------------------------------------------------ JTree
    static javax.swing.JTree treeAt(Map<String, String> q) {
        String p = q.get("path") != null ? q.get("path") : Ui.find(null, null, null, "JTree");
        Component c = p == null ? null : Ui.byPath(p);
        return c instanceof javax.swing.JTree ? (javax.swing.JTree) c : null;
    }

    static String treeItems(Map<String, String> q) {
        javax.swing.JTree t = treeAt(q);
        if (t == null) return Json.err("JTree not found");
        if ("1".equals(q.get("expand_all"))) {
            for (int i = 0; i < t.getRowCount(); i++) t.expandRow(i);
        }
        StringBuilder sb = new StringBuilder("\"rows\":[");
        for (int i = 0; i < t.getRowCount(); i++) {
            javax.swing.tree.TreePath tp = t.getPathForRow(i);
            Object node = tp.getLastPathComponent();
            if (i > 0) sb.append(',');
            sb.append("{\"row\":").append(i)
              .append(",\"text\":").append(Json.q(String.valueOf(node)))
              .append(",\"depth\":").append(tp.getPathCount() - 1)
              .append(",\"leaf\":").append(t.getModel().isLeaf(node))
              .append(",\"expanded\":").append(t.isExpanded(i))
              .append(",\"selected\":").append(t.isRowSelected(i))
              .append('}');
        }
        sb.append("],\"row_count\":").append(t.getRowCount());
        return Json.ok(sb.toString());
    }

    /** Select a tree row (by row index or exact node text) and send real mouse events to it. */
    static String treeClick(final Map<String, String> q) throws Exception {
        final int clicks = intParam(q, "clicks", 1);
        final java.awt.Rectangle[] rb = new java.awt.Rectangle[1];
        final javax.swing.JTree[] tr = new javax.swing.JTree[1];
        String err = onEdt(new EdtCall() {
            public String call() {
                javax.swing.JTree t = treeAt(q);
                if (t == null) return "JTree not found";
                int row = intParam(q, "row", -1);
                String text = q.get("text");
                if (row < 0 && text != null) {
                    for (int i = 0; i < t.getRowCount(); i++) {
                        if (String.valueOf(t.getPathForRow(i).getLastPathComponent()).trim().equals(text.trim())) { row = i; break; }
                    }
                }
                if (row < 0 || row >= t.getRowCount()) return "tree row not found";
                t.scrollRowToVisible(row);
                t.setSelectionRow(row);
                rb[0] = t.getRowBounds(row);
                tr[0] = t;
                return null;
            }
        });
        if (err != null) return Json.err(err);
        java.awt.Rectangle r = rb[0];
        postMouse(tr[0], r.x + Math.min(20, r.width / 2), r.y + r.height / 2, clicks);
        return Json.ok("\"queued\":true,\"bounds\":[" + r.x + "," + r.y + "," + r.width + "," + r.height + "]");
    }

    // ------------------------------------------------------------ JTable
    static String tableClick(final Map<String, String> q) throws Exception {
        final int clicks = intParam(q, "clicks", 1);
        final java.awt.Rectangle[] rb = new java.awt.Rectangle[1];
        final JTable[] tb = new JTable[1];
        String err = onEdt(new EdtCall() {
            public String call() {
                String p = resolvePath(q);
                Component c = p == null ? null : Ui.byPath(p);
                if (!(c instanceof JTable)) return "not a JTable: " + p;
                JTable t = (JTable) c;
                int row = intParam(q, "row", 0), col = intParam(q, "col", 0);
                if (row < 0 || row >= t.getRowCount()) return "row out of range";
                t.changeSelection(row, col, false, false);
                rb[0] = t.getCellRect(row, col, true);
                t.scrollRectToVisible(rb[0]);
                tb[0] = t;
                return null;
            }
        });
        if (err != null) return Json.err(err);
        java.awt.Rectangle r = rb[0];
        postMouse(tb[0], r.x + r.width / 2, r.y + r.height / 2, clicks);
        return Json.ok("\"queued\":true");
    }

    /** Mouse click at component-relative x,y (default: centre). */
    static String mouse(final Map<String, String> q) throws Exception {
        final Component[] cc = new Component[1];
        final int[] xy = new int[2];
        String err = onEdt(new EdtCall() {
            public String call() {
                String p = resolvePath(q);
                Component c = p == null ? null : Ui.byPath(p);
                if (c == null) return "not found";
                cc[0] = c;
                xy[0] = intParam(q, "x", c.getWidth() / 2);
                xy[1] = intParam(q, "y", c.getHeight() / 2);
                return null;
            }
        });
        if (err != null) return Json.err(err);
        postMouse(cc[0], xy[0], xy[1], intParam(q, "clicks", 1));
        return Json.ok("\"queued\":true");
    }

    /** Dispatch press/release/click sequences on the EDT (async, so modal dialogs cannot block). */
    static void postMouse(final Component c, final int x, final int y, final int clicks) {
        later(new Runnable() {
            public void run() {
                long now = System.currentTimeMillis();
                for (int n = 1; n <= clicks; n++) {
                    int mods = java.awt.event.InputEvent.BUTTON1_MASK;
                    c.dispatchEvent(new java.awt.event.MouseEvent(c, java.awt.event.MouseEvent.MOUSE_PRESSED, now, mods, x, y, n, false, java.awt.event.MouseEvent.BUTTON1));
                    c.dispatchEvent(new java.awt.event.MouseEvent(c, java.awt.event.MouseEvent.MOUSE_RELEASED, now, mods, x, y, n, false, java.awt.event.MouseEvent.BUTTON1));
                    c.dispatchEvent(new java.awt.event.MouseEvent(c, java.awt.event.MouseEvent.MOUSE_CLICKED, now, mods, x, y, n, false, java.awt.event.MouseEvent.BUTTON1));
                }
            }
        });
    }

    /** Area actually covered by a label's text and icon (labels are often much larger than their text). */
    static java.awt.Rectangle labelContentRect(javax.swing.JLabel l, java.awt.Rectangle all) {
        String text = l.getText();
        if (text == null || text.length() == 0 || text.trim().toLowerCase().startsWith("<html")) return all;
        java.awt.Insets in = l.getInsets();
        java.awt.Rectangle view = new java.awt.Rectangle(in.left, in.top,
                l.getWidth() - in.left - in.right, l.getHeight() - in.top - in.bottom);
        java.awt.Rectangle icon = new java.awt.Rectangle(), tr = new java.awt.Rectangle();
        javax.swing.SwingUtilities.layoutCompoundLabel(l, l.getFontMetrics(l.getFont()), text, l.getIcon(),
                l.getVerticalAlignment(), l.getHorizontalAlignment(), l.getVerticalTextPosition(),
                l.getHorizontalTextPosition(), view, icon, tr, l.getIconTextGap());
        java.awt.Rectangle r = l.getIcon() != null ? tr.union(icon) : tr;
        return r.width > 0 && r.height > 0 ? r : all;
    }

    /**
     * Capture a window (default: focused or 0) to a PNG under %TEMP%/ocm-shots.
     * The window paints itself into an image (printAll), so the result is correct even when
     * OCM is behind other windows or minimised-to-background. Title bar is not included.
     */
    static String screenshot(final Map<String, String> q) throws Exception {
        final java.awt.image.BufferedImage[] out = new java.awt.image.BufferedImage[1];
        String err = onEdt(new EdtCall() {
            public String call() {
                List<Window> ws = Ui.windows();
                if (ws.isEmpty()) return "no windows";
                int wi = intParam(q, "window", -1);
                if (wi < 0) {
                    wi = 0;
                    for (int i = 0; i < ws.size(); i++) if (ws.get(i).isFocused()) wi = i;
                }
                if (wi >= ws.size()) return "no window " + wi;
                Window w = ws.get(wi);
                Component target = w;
                if (w instanceof javax.swing.RootPaneContainer) {
                    target = ((javax.swing.RootPaneContainer) w).getRootPane();
                }
                int width = Math.max(1, target.getWidth()), height = Math.max(1, target.getHeight());
                java.awt.image.BufferedImage img = new java.awt.image.BufferedImage(width, height, java.awt.image.BufferedImage.TYPE_INT_RGB);
                java.awt.Graphics2D g = img.createGraphics();
                try {
                    g.setColor(java.awt.Color.WHITE);
                    g.fillRect(0, 0, width, height);
                    target.printAll(g);
                    String mark = q.get("mark");
                    if (mark != null && mark.length() > 0) {
                        g.setColor(java.awt.Color.RED);
                        g.setStroke(new java.awt.BasicStroke(3f));
                        String[] ps = mark.split(",");
                        for (int i = 0; i < ps.length; i++) {
                            Component m = Ui.byPath(ps[i].trim());
                            if (m == null || !m.isShowing()) continue;
                            java.awt.Rectangle r = new java.awt.Rectangle(0, 0, m.getWidth(), m.getHeight());
                            if (m instanceof javax.swing.JLabel) r = labelContentRect((javax.swing.JLabel) m, r);
                            java.awt.Point p = javax.swing.SwingUtilities.convertPoint(m, r.x, r.y, target);
                            g.drawRect(p.x - 4, p.y - 4, r.width + 7, r.height + 7);
                        }
                    }
                } finally {
                    g.dispose();
                }
                out[0] = img;
                return null;
            }
        });
        if (err != null) return Json.err(err);
        java.awt.image.BufferedImage img = out[0];
        java.io.File dir = new java.io.File(System.getProperty("java.io.tmpdir"), "ocm-shots");
        dir.mkdirs();
        String name = q.get("name");
        if (name == null || !name.matches("[A-Za-z0-9_.-]{1,80}")) {
            name = "ocm_" + new java.text.SimpleDateFormat("yyyyMMdd_HHmmss_SSS").format(new java.util.Date());
        }
        java.io.File f = new java.io.File(dir, name.endsWith(".png") ? name : name + ".png");
        javax.imageio.ImageIO.write(img, "png", f);
        return Json.ok("\"file\":" + Json.q(f.getAbsolutePath()));
    }

    static String windows() {
        List<Window> ws = Ui.windows();
        StringBuilder sb = new StringBuilder("\"windows\":[");
        for (int i = 0; i < ws.size(); i++) {
            Window w = ws.get(i);
            if (i > 0) sb.append(',');
            sb.append("{\"index\":").append(i)
              .append(",\"title\":").append(Json.q(Ui.title(w)))
              .append(",\"class\":").append(Json.q(w.getClass().getName()))
              .append(",\"focused\":").append(w.isFocused())
              .append(",\"message_type\":").append(Json.q(Ui.messageType(w)))
              .append('}');
        }
        sb.append(']');
        return Json.ok(sb.toString());
    }

    static String tree(Map<String, String> q) {
        int wi = intParam(q, "window", 0);
        int depth = intParam(q, "depth", 60);
        boolean all = "1".equals(q.get("all"));
        List<Window> ws = Ui.windows();
        if (wi < 0 || wi >= ws.size()) return Json.err("no window " + wi);
        StringBuilder sb = new StringBuilder("\"components\":[");
        int[] count = new int[] {0};
        Ui.tree(ws.get(wi), "w" + wi, 0, depth, !all, sb, count);
        sb.append("],\"count\":").append(count[0]);
        return Json.ok(sb.toString());
    }

    static String resolvePath(Map<String, String> q) {
        if (q.get("path") != null) return q.get("path");
        Integer wi = q.get("window") != null ? Integer.valueOf(intParam(q, "window", 0)) : null;
        return Ui.find(wi, q.get("name"), q.get("text"), q.get("class"));
    }

    static String find(Map<String, String> q) {
        String p = resolvePath(q);
        if (p == null) return Json.err("not found");
        Component c = Ui.byPath(p);
        return Json.ok("\"component\":" + Ui.describe(c, p) + "}");
    }

    static String read(Map<String, String> q) {
        String p = resolvePath(q);
        Component c = p == null ? null : Ui.byPath(p);
        if (c == null) return Json.err("not found");
        return Json.ok("\"path\":" + Json.q(p) + ",\"text\":" + Json.q(Ui.allText(c)));
    }

    static String table(Map<String, String> q) {
        String p = resolvePath(q);
        Component c = p == null ? null : Ui.byPath(p);
        if (!(c instanceof JTable)) return Json.err("not a JTable: " + p);
        JTable t = (JTable) c;
        int max = intParam(q, "max", 200);
        StringBuilder sb = new StringBuilder("\"path\":" + Json.q(p) + ",\"columns\":[");
        for (int i = 0; i < t.getColumnCount(); i++) {
            if (i > 0) sb.append(',');
            sb.append(Json.q(t.getColumnName(i)));
        }
        sb.append("],\"row_count\":").append(t.getRowCount()).append(",\"rows\":[");
        int n = Math.min(max, t.getRowCount());
        for (int r = 0; r < n; r++) {
            if (r > 0) sb.append(',');
            sb.append('[');
            for (int col = 0; col < t.getColumnCount(); col++) {
                if (col > 0) sb.append(',');
                Object v = t.getValueAt(r, col);
                sb.append(Json.q(v == null ? "" : String.valueOf(v)));
            }
            sb.append(']');
        }
        sb.append(']');
        return Json.ok(sb.toString());
    }

    static String fill(Map<String, String> q) {
        String p = resolvePath(q);
        Component c = p == null ? null : Ui.byPath(p);
        if (!(c instanceof JTextComponent)) return Json.err("not a text field: " + p);
        JTextComponent tc = (JTextComponent) c;
        if (!tc.isEditable() || !tc.isEnabled()) return Json.err("field not editable: " + p);
        tc.requestFocusInWindow();
        tc.setText(q.get("value") == null ? "" : q.get("value"));
        return Json.ok("\"path\":" + Json.q(p));
    }

    static String select(Map<String, String> q) {
        String p = resolvePath(q);
        Component c = p == null ? null : Ui.byPath(p);
        if (!(c instanceof JComboBox)) return Json.err("not a combo box: " + p);
        JComboBox cb = (JComboBox) c;
        if (q.get("index") != null) {
            cb.setSelectedIndex(intParam(q, "index", 0));
        } else {
            String v = q.get("value");
            int found = -1;
            for (int i = 0; i < cb.getItemCount(); i++) {
                if (String.valueOf(cb.getItemAt(i)).trim().equals(v)) { found = i; break; }
            }
            if (found < 0) {
                StringBuilder items = new StringBuilder("[");
                for (int i = 0; i < cb.getItemCount(); i++) {
                    if (i > 0) items.append(',');
                    items.append(Json.q(String.valueOf(cb.getItemAt(i))));
                }
                return "{\"ok\":false,\"error\":\"item not found\",\"items\":" + items.append(']') + "}";
            }
            cb.setSelectedIndex(found);
        }
        return Json.ok("\"path\":" + Json.q(p) + ",\"selected\":" + Json.q(String.valueOf(cb.getSelectedItem())));
    }

    static String tab(Map<String, String> q) {
        String p = resolvePath(q);
        Component c = p == null ? null : Ui.byPath(p);
        if (!(c instanceof JTabbedPane)) return Json.err("not a tabbed pane: " + p);
        JTabbedPane tp = (JTabbedPane) c;
        if (q.get("title") != null) {
            int i = tp.indexOfTab(q.get("title"));
            if (i < 0) return Json.err("tab not found");
            tp.setSelectedIndex(i);
        } else {
            tp.setSelectedIndex(intParam(q, "index", 0));
        }
        return Json.ok("\"path\":" + Json.q(p) + ",\"selected_tab\":" + tp.getSelectedIndex());
    }

    /** Click is posted asynchronously so a modal dialog it opens cannot block the API. */
    static String click(final Map<String, String> q) throws Exception {
        final String p = onEdt(new EdtCall() {
            public String call() {
                String path = resolvePath(q);
                Component c = path == null ? null : Ui.byPath(path);
                if (!(c instanceof AbstractButton)) return null;
                if (!c.isEnabled()) return "!disabled:" + path;
                return path;
            }
        });
        if (p == null) return Json.err("button not found");
        if (p.startsWith("!disabled:")) return Json.err("button disabled: " + p.substring(10));
        later(new Runnable() {
            public void run() {
                Component c = Ui.byPath(p);
                if (c instanceof AbstractButton) ((AbstractButton) c).doClick();
            }
        });
        return Json.ok("\"path\":" + Json.q(p) + ",\"queued\":true");
    }

    static int intParam(Map<String, String> q, String k, int def) {
        try { return q.get(k) == null ? def : Integer.parseInt(q.get(k)); } catch (NumberFormatException e) { return def; }
    }
}
