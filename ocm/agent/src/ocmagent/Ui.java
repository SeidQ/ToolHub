package ocmagent;

import java.awt.Component;
import java.awt.Container;
import java.awt.Dialog;
import java.awt.Frame;
import java.awt.Rectangle;
import java.awt.Window;
import java.util.ArrayList;
import java.util.List;
import javax.swing.AbstractButton;
import javax.swing.JComboBox;
import javax.swing.JLabel;
import javax.swing.JOptionPane;
import javax.swing.JPasswordField;
import javax.swing.JTabbedPane;
import javax.swing.JTable;
import javax.swing.JTree;
import javax.swing.text.JTextComponent;

/** Swing component inspection helpers. Must be called on the EDT. */
final class Ui {
    private Ui() {}

    static List<Window> windows() {
        List<Window> out = new ArrayList<Window>();
        Window[] all = Window.getWindows();
        for (int i = 0; i < all.length; i++) {
            if (all[i].isShowing()) out.add(all[i]);
        }
        return out;
    }

    static String title(Window w) {
        if (w instanceof Frame) return ((Frame) w).getTitle();
        if (w instanceof Dialog) return ((Dialog) w).getTitle();
        return "";
    }

    static String messageType(Window w) {
        JOptionPane op = findOptionPane(w);
        if (op == null) return "";
        switch (op.getMessageType()) {
            case JOptionPane.ERROR_MESSAGE: return "error";
            case JOptionPane.WARNING_MESSAGE: return "warning";
            case JOptionPane.INFORMATION_MESSAGE: return "info";
            case JOptionPane.QUESTION_MESSAGE: return "question";
            default: return "plain";
        }
    }

    static JOptionPane findOptionPane(Component c) {
        if (c instanceof JOptionPane) return (JOptionPane) c;
        if (c instanceof Container) {
            Component[] ch = ((Container) c).getComponents();
            for (int i = 0; i < ch.length; i++) {
                JOptionPane r = findOptionPane(ch[i]);
                if (r != null) return r;
            }
        }
        return null;
    }

    /** Visible text of component (never returns password contents). */
    static String text(Component c) {
        if (c instanceof JPasswordField) return "***";
        if (c instanceof AbstractButton) return ((AbstractButton) c).getText();
        if (c instanceof JLabel) return ((JLabel) c).getText();
        if (c instanceof JTextComponent) return ((JTextComponent) c).getText();
        if (c instanceof JComboBox) {
            Object s = ((JComboBox) c).getSelectedItem();
            return s == null ? "" : String.valueOf(s);
        }
        return null;
    }

    static String allText(Component c) {
        StringBuilder sb = new StringBuilder();
        collectText(c, sb);
        return sb.toString().trim();
    }

    private static void collectText(Component c, StringBuilder sb) {
        if (!c.isVisible()) return;
        String t = text(c);
        if (t != null && t.trim().length() > 0) {
            if (sb.length() > 0) sb.append(" | ");
            sb.append(t.trim());
        }
        if (c instanceof Container) {
            Component[] ch = ((Container) c).getComponents();
            for (int i = 0; i < ch.length; i++) collectText(ch[i], sb);
        }
    }

    /** Resolve "w<idx>/<i>/<j>..." to a component. */
    static Component byPath(String path) {
        if (path == null || !path.startsWith("w")) return null;
        String[] parts = path.split("/");
        int wi;
        try { wi = Integer.parseInt(parts[0].substring(1)); } catch (NumberFormatException e) { return null; }
        List<Window> ws = windows();
        if (wi < 0 || wi >= ws.size()) return null;
        Component cur = ws.get(wi);
        for (int k = 1; k < parts.length; k++) {
            if (!(cur instanceof Container)) return null;
            int idx;
            try { idx = Integer.parseInt(parts[k]); } catch (NumberFormatException e) { return null; }
            Component[] ch = ((Container) cur).getComponents();
            if (idx < 0 || idx >= ch.length) return null;
            cur = ch[idx];
        }
        return cur;
    }

    /** Find first visible component in window wi (or all) by name or exact text. */
    static String find(Integer wi, String name, String text, String cls) {
        List<Window> ws = windows();
        for (int i = 0; i < ws.size(); i++) {
            if (wi != null && wi.intValue() != i) continue;
            String r = findIn(ws.get(i), "w" + i, name, text, cls);
            if (r != null) return r;
        }
        return null;
    }

    private static String findIn(Component c, String path, String name, String text, String cls) {
        if (!c.isShowing()) return null;
        boolean ok = true;
        if (name != null && !name.equals(c.getName())) ok = false;
        if (ok && text != null) {
            String t = text(c);
            if (t == null || !t.trim().equals(text)) ok = false;
        }
        if (ok && cls != null && !c.getClass().getName().endsWith(cls)) ok = false;
        if (ok && (name != null || text != null || cls != null)) return path;
        if (c instanceof Container) {
            Component[] ch = ((Container) c).getComponents();
            for (int i = 0; i < ch.length; i++) {
                String r = findIn(ch[i], path + "/" + i, name, text, cls);
                if (r != null) return r;
            }
        }
        return null;
    }

    static String describe(Component c, String path) {
        Rectangle b = c.getBounds();
        StringBuilder sb = new StringBuilder();
        sb.append("{\"path\":").append(Json.q(path))
          .append(",\"class\":").append(Json.q(c.getClass().getName()))
          .append(",\"name\":").append(Json.q(c.getName()));
        String t = text(c);
        if (t != null) sb.append(",\"text\":").append(Json.q(t));
        if (c instanceof JLabel && ((JLabel) c).getLabelFor() != null) sb.append(",\"label_for\":true");
        if (c instanceof JTextComponent) sb.append(",\"editable\":").append(((JTextComponent) c).isEditable());
        if (c instanceof JTabbedPane) {
            JTabbedPane tp = (JTabbedPane) c;
            sb.append(",\"tabs\":[");
            for (int i = 0; i < tp.getTabCount(); i++) {
                if (i > 0) sb.append(',');
                sb.append(Json.q(tp.getTitleAt(i)));
            }
            sb.append("],\"selected_tab\":").append(tp.getSelectedIndex());
        }
        if (c instanceof JTable) {
            JTable tb = (JTable) c;
            sb.append(",\"rows\":").append(tb.getRowCount()).append(",\"cols\":").append(tb.getColumnCount());
        }
        if (c instanceof JTree) sb.append(",\"tree_rows\":").append(((JTree) c).getRowCount());
        if (c instanceof javax.swing.JToggleButton) sb.append(",\"selected\":").append(((javax.swing.JToggleButton) c).isSelected());
        if (c instanceof JLabel && c.getForeground() != null) {
            java.awt.Color fg = c.getForeground();
            sb.append(",\"fg\":\"").append(String.format("#%02x%02x%02x", Integer.valueOf(fg.getRed()), Integer.valueOf(fg.getGreen()), Integer.valueOf(fg.getBlue()))).append('"');
        }
        sb.append(",\"enabled\":").append(c.isEnabled())
          .append(",\"visible\":").append(c.isVisible())
          .append(",\"bounds\":[").append(b.x).append(',').append(b.y).append(',').append(b.width).append(',').append(b.height).append(']');
        // Position relative to the window, so the MCP server can pair labels with fields.
        int ax = 0, ay = 0;
        if (!(c instanceof Window)) {
            Window w = javax.swing.SwingUtilities.getWindowAncestor(c);
            if (w != null) {
                java.awt.Point p = javax.swing.SwingUtilities.convertPoint(c, 0, 0, w);
                ax = p.x; ay = p.y;
            }
        }
        sb.append(",\"abs\":[").append(ax).append(',').append(ay).append(',').append(b.width).append(',').append(b.height).append(']');
        return sb.toString();
    }

    static void tree(Component c, String path, int depth, int maxDepth, boolean onlyInteresting, StringBuilder out, int[] count) {
        if (!c.isShowing() || count[0] > 3000) return;
        boolean interesting = !onlyInteresting || text(c) != null || c instanceof JTable || c instanceof JTree
                || c instanceof JTabbedPane || (c.getName() != null && c.getName().length() > 0);
        if (interesting) {
            if (count[0] > 0) out.append(',');
            out.append(describe(c, path)).append(",\"depth\":").append(depth).append('}');
            count[0]++;
        }
        if (depth >= maxDepth) return;
        if (c instanceof Container) {
            Component[] ch = ((Container) c).getComponents();
            for (int i = 0; i < ch.length; i++) tree(ch[i], path + "/" + i, depth + 1, maxDepth, onlyInteresting, out, count);
        }
    }
}
