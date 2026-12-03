// ToolHub Setup - WinForms installer + updater around bootstrap.ps1 (embedded as a resource).
// Build: installer\build.ps1 (uses the C# compiler that ships with Windows, nothing to install).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("ToolHub Setup")]
[assembly: AssemblyProduct("ToolHub")]
[assembly: AssemblyCompany("Said Gaziyev")]
[assembly: AssemblyDescription("ToolHub installer and updater")]
[assembly: AssemblyVersion("1.4.0.0")]

namespace ToolhubSetup
{
    static partial class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            // --demo: plays every screen with fake data; nothing is run, written or changed
            bool demo = false;
            string page = "";
            // seasonal theme: on automatically 1 Dec - 10 Jan; --theme=xmas / --theme=none override
            DateTime now = DateTime.Now;
            bool xmas = (now.Month == 12) || (now.Month == 1 && now.Day <= 10);
            foreach (string a in args)
            {
                if (string.Equals(a, "--theme=xmas", StringComparison.OrdinalIgnoreCase)) { xmas = true; continue; }
                if (string.Equals(a, "--theme=none", StringComparison.OrdinalIgnoreCase)) { xmas = false; continue; }
                if (string.Equals(a, "--demo", StringComparison.OrdinalIgnoreCase) || string.Equals(a, "/demo", StringComparison.OrdinalIgnoreCase))
                    demo = true;
                else if (a.StartsWith("--page=", StringComparison.OrdinalIgnoreCase))
                    page = a.Substring(7);   // demo only: open a page directly (creds | behind | blocked | auth | uptodate)
                else if (a.StartsWith("--write-icon=", StringComparison.OrdinalIgnoreCase))
                {
                    WriteIcon(a.Substring(13));   // used by installer\build.ps1: the app icon is the same drawing as the header mark
                    return;
                }
                else if (a.StartsWith("--selftest-secrets=", StringComparison.OrdinalIgnoreCase))
                {
                    // developer check of the secrets.env writer on a scratch folder; no window
                    Dictionary<string, string> v = new Dictionary<string, string>();
                    v["PORTAL_USER"] = "test.user"; v["PORTAL_PASS"] = "p@ss=word";
                    v["TFS_USER"] = "tfsuser"; v["TFS_PASSWORD"] = "x";
                    v["TESTRAIL_USER"] = "a@b.c"; v["TESTRAIL_API_KEY"] = "KEY123";
                    v["OCM_USERNAME"] = "ocm"; v["OCM_PASSWORD"] = "y"; v["OCM_TEST_NUMBERS"] = "0000000, 1111111";
                    MainForm.WriteSecrets(a.Substring(19), v);
                    return;
                }
            }
            MainForm f = new MainForm(demo);
            if (demo) f.StartPage = page;
            f.SetXmas(xmas);
            Application.Run(f);
        }
    }

    static partial class Program
    {
        // multi-size .ico (PNG entries 16, 32, 48, 256) drawn with UI.DrawHubMark
        static void WriteIcon(string path)
        {
            int[] sizes = { 16, 32, 48, 256 };
            List<byte[]> pngs = new List<byte[]>();
            foreach (int s in sizes)
            {
                using (Bitmap bmp = new Bitmap(s, s))
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    UI.Smooth(g);
                    g.Clear(Color.Transparent);
                    int pad = Math.Max(1, s / 32);
                    UI.DrawHubMark(g, new Rectangle(pad, pad, s - pad * 2 - 1, s - pad * 2 - 1));
                    using (MemoryStream ms = new MemoryStream())
                    {
                        bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
                        pngs.Add(ms.ToArray());
                    }
                }
            }
            using (FileStream fs = File.Create(path))
            using (BinaryWriter w = new BinaryWriter(fs))
            {
                w.Write((ushort)0); w.Write((ushort)1); w.Write((ushort)sizes.Length);
                int offset = 6 + 16 * sizes.Length;
                for (int i = 0; i < sizes.Length; i++)
                {
                    w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i])); w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                    w.Write((byte)0); w.Write((byte)0);
                    w.Write((ushort)1); w.Write((ushort)32);
                    w.Write((uint)pngs[i].Length); w.Write((uint)offset);
                    offset += pngs[i].Length;
                }
                foreach (byte[] p in pngs) w.Write(p);
            }
        }
    }

    static class UI
    {
        public static readonly Color Bg = Color.FromArgb(248, 250, 252);
        public static readonly Color Head = Color.FromArgb(11, 18, 38);     // header left edge = title bar color
        public static readonly Color Accent2 = Color.FromArgb(79, 70, 229); // indigo end of the primary gradient
        public static readonly Color Ink = Color.FromArgb(15, 23, 42);
        public static readonly Color Muted = Color.FromArgb(100, 116, 139);
        public static readonly Color Accent = Color.FromArgb(37, 99, 235);
        public static readonly Color AccentDark = Color.FromArgb(29, 78, 216);
        public static readonly Color Line = Color.FromArgb(226, 232, 240);
        public static readonly Color Ok = Color.FromArgb(22, 163, 74);
        public static readonly Color Err = Color.FromArgb(220, 38, 38);

        public static GraphicsPath Round(Rectangle r, int d)
        {
            GraphicsPath p = new GraphicsPath();
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void Smooth(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        }

        // Windows 11 ships "Segoe UI Variable"; older systems fall back to Segoe UI
        public static Font Display(float size, bool bold)
        {
            Font f = new Font("Segoe UI Variable Display", size, bold ? FontStyle.Bold : FontStyle.Regular);
            if (f.Name == "Segoe UI Variable Display") return f;
            f.Dispose();
            return new Font(bold ? "Segoe UI Semibold" : "Segoe UI", size);
        }

        // ToolHub mark: gradient tile with a hub (center node + 4 linked tools) and a glass highlight
        public static void DrawHubMark(Graphics g, Rectangle r)
        {
            int rad = Math.Max(8, r.Width * 30 / 100);
            using (GraphicsPath tile = Round(r, rad))
            {
                using (LinearGradientBrush b = new LinearGradientBrush(r, Color.FromArgb(34, 211, 238), Color.FromArgb(99, 102, 241), 45f))
                    g.FillPath(b, tile);
                g.SetClip(tile);
                using (SolidBrush gloss = new SolidBrush(Color.FromArgb(46, 255, 255, 255)))
                    g.FillEllipse(gloss, r.X - r.Width * 0.3f, r.Y - r.Height * 0.75f, r.Width * 1.6f, r.Height * 1.15f);
                g.ResetClip();
                using (Pen edge = new Pen(Color.FromArgb(90, 255, 255, 255), Math.Max(1f, r.Width / 48f)))
                    g.DrawPath(edge, tile);
            }
            float cx = r.X + r.Width * 0.5f, cy = r.Y + r.Height * 0.5f, u = r.Width / 64f;
            // satellites on an orbit, rotated so the mark is not a plain cross
            double[] ang = { -2.35, -0.62, 0.62, 2.25 };
            float[] rs = { 4.6f, 3.8f, 4.6f, 3.8f };
            float orbit = 19f * u;
            using (Pen ring = new Pen(Color.FromArgb(70, 255, 255, 255), 1.2f * u))
                g.DrawEllipse(ring, cx - orbit, cy - orbit, orbit * 2, orbit * 2);
            using (Pen spoke = new Pen(Color.FromArgb(215, 255, 255, 255), 2.2f * u))
            {
                spoke.StartCap = LineCap.Round; spoke.EndCap = LineCap.Round;
                for (int i = 0; i < ang.Length; i++)
                    g.DrawLine(spoke, cx, cy, cx + (float)Math.Cos(ang[i]) * orbit, cy + (float)Math.Sin(ang[i]) * orbit);
            }
            using (SolidBrush node = new SolidBrush(Color.White))
            {
                for (int i = 0; i < ang.Length; i++)
                {
                    float sx = cx + (float)Math.Cos(ang[i]) * orbit, sy = cy + (float)Math.Sin(ang[i]) * orbit, sr = rs[i] * u;
                    g.FillEllipse(node, sx - sr, sy - sr, sr * 2, sr * 2);
                }
                float c = 8.5f * u;
                g.FillEllipse(node, cx - c, cy - c, c * 2, c * 2);
            }
            using (SolidBrush core = new SolidBrush(Color.FromArgb(79, 70, 229)))
            {
                float c = 3.6f * u;
                g.FillEllipse(core, cx - c, cy - c, c * 2, c * 2);
            }
        }

        public static string Version()
        {
            Version v = Assembly.GetExecutingAssembly().GetName().Version;
            return "v" + v.Major + "." + v.Minor;
        }
    }

    // ---------- header with gradient + monogram ----------
    class HeaderPanel : Control
    {
        public bool Demo;
        public bool Xmas;   // seasonal theme: snow, lights, hat (all drawn in code, no images)

        // snowflakes: x, y, speed, radius, drift phase
        readonly float[] fx = new float[46], fy = new float[46], fs = new float[46], fr = new float[46], fp = new float[46];
        readonly Random rnd = new Random();
        int tick;

        public HeaderPanel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            for (int i = 0; i < fx.Length; i++)
            {
                fx[i] = (float)rnd.NextDouble() * 640;
                fy[i] = (float)rnd.NextDouble() * 120;
                fs[i] = 0.25f + (float)rnd.NextDouble() * 0.55f;
                fr[i] = 1.2f + (float)rnd.NextDouble() * 2.0f;
                fp[i] = (float)rnd.NextDouble() * 6.28f;
            }
        }

        // called by the form timer (every 30 ms); cheap: moves 46 dots and repaints the header only
        public void Step()
        {
            if (!Xmas || !Visible) return;
            tick++;
            for (int i = 0; i < fx.Length; i++)
            {
                fy[i] += fs[i];
                fx[i] += (float)Math.Sin(fp[i] + tick * 0.03f) * 0.25f;
                if (fy[i] > Height + 4) { fy[i] = -4; fx[i] = (float)rnd.NextDouble() * Width; }
                if (fx[i] < -4) fx[i] = Width + 2; else if (fx[i] > Width + 4) fx[i] = -2;
            }
            Invalidate();
        }

        void DrawXmasBack(Graphics g)
        {
            // garland along the top edge: sagging wire + twinkling bulbs
            Color[] bulbs = { Color.FromArgb(239, 68, 68), Color.FromArgb(250, 204, 21), Color.FromArgb(34, 197, 94), Color.FromArgb(56, 189, 248) };
            int span = 64;
            using (Pen wire = new Pen(Color.FromArgb(90, 15, 23, 42), 1.5f))
                for (int x = 0; x < Width; x += span)
                    g.DrawArc(wire, x, -10, span, 20, 0, 180);
            int n = 0;
            for (int x = span / 2; x < Width; x += span, n++)
            {
                Color c = bulbs[n % bulbs.Length];
                bool on = ((tick / 18) + n) % 3 != 0;
                int a = on ? 255 : 110;
                using (SolidBrush glow = new SolidBrush(Color.FromArgb(on ? 70 : 0, c)))
                    g.FillEllipse(glow, x - 8, 2, 16, 16);
                using (SolidBrush b = new SolidBrush(Color.FromArgb(a, c)))
                    g.FillEllipse(b, x - 4, 6, 8, 10);
                using (SolidBrush cap = new SolidBrush(Color.FromArgb(160, 203, 213, 225)))
                    g.FillRectangle(cap, x - 2, 3, 4, 3);
            }
        }

        void DrawXmasFront(Graphics g)
        {
            // snow
            using (SolidBrush s = new SolidBrush(Color.FromArgb(220, 255, 255, 255)))
                for (int i = 0; i < fx.Length; i++)
                    g.FillEllipse(s, fx[i] - fr[i], fy[i] - fr[i], fr[i] * 2, fr[i] * 2);

            // snow bank on the bottom edge (blends into the light window background)
            using (SolidBrush bank = new SolidBrush(UI.Bg))
            {
                g.FillEllipse(bank, -40, Height - 12, 220, 34);
                g.FillEllipse(bank, 140, Height - 8, 260, 30);
                g.FillEllipse(bank, 360, Height - 14, 200, 38);
                g.FillEllipse(bank, 520, Height - 9, 200, 30);
                g.FillRectangle(bank, 0, Height - 3, Width, 3);
            }

            // Santa hat on the ToolHub mark (mark is at 32,28 64x64)
            using (GraphicsPath hat = new GraphicsPath())
            {
                hat.AddBezier(new PointF(42, 32), new PointF(52, 6), new PointF(84, 2), new PointF(104, 22));
                hat.AddLine(new PointF(104, 22), new PointF(92, 30));
                hat.AddBezier(new PointF(92, 30), new PointF(82, 24), new PointF(66, 26), new PointF(42, 32));
                hat.CloseFigure();
                using (SolidBrush red = new SolidBrush(Color.FromArgb(220, 38, 38))) g.FillPath(red, hat);
            }
            using (SolidBrush fur = new SolidBrush(Color.White))
            {
                using (GraphicsPath band = UI.Round(new Rectangle(34, 26, 62, 13), 12))
                    g.FillPath(fur, band);
                g.FillEllipse(fur, 98, 15, 13, 13);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            UI.Smooth(g);
            // background: navy -> indigo -> blue
            using (LinearGradientBrush b = new LinearGradientBrush(ClientRectangle, Color.Black, Color.Black, 12f))
            {
                ColorBlend cb = new ColorBlend();
                cb.Colors = new Color[] { UI.Head, Color.FromArgb(30, 41, 110), Color.FromArgb(37, 99, 235) };
                cb.Positions = new float[] { 0f, 0.55f, 1f };
                b.InterpolationColors = cb;
                g.FillRectangle(b, ClientRectangle);
            }
            // dot grid that fades in to the right
            for (int x = 14; x < Width; x += 16)
            {
                int a = Math.Min(60, 6 + x * 54 / Math.Max(1, Width));
                using (SolidBrush d = new SolidBrush(Color.FromArgb(a, 255, 255, 255)))
                    for (int y = 12; y < Height; y += 16)
                        g.FillEllipse(d, x - 1, y - 1, 2, 2);
            }
            // soft glow behind the mark
            using (GraphicsPath gp = new GraphicsPath())
            {
                gp.AddEllipse(-30, -40, 190, 190);
                using (PathGradientBrush pg = new PathGradientBrush(gp))
                {
                    pg.CenterColor = Color.FromArgb(90, 56, 189, 248);
                    pg.SurroundColors = new Color[] { Color.FromArgb(0, 56, 189, 248) };
                    g.FillPath(pg, gp);
                }
            }
            if (Xmas) DrawXmasBack(g);

            UI.DrawHubMark(g, new Rectangle(32, 28, 64, 64));

            using (Font tf = UI.Display(26F, true))
            {
                TextRenderer.DrawText(g, "ToolHub", tf, new Point(112, 20), Color.White, TextFormatFlags.NoPadding);
                int w = TextRenderer.MeasureText(g, "ToolHub", tf, Size.Empty, TextFormatFlags.NoPadding).Width;
                Rectangle chip = new Rectangle(112 + w + 10, 34, 44, 20);
                using (GraphicsPath cp = UI.Round(chip, 18))
                using (SolidBrush cbg = new SolidBrush(Color.FromArgb(38, 255, 255, 255)))
                using (Pen cpen = new Pen(Color.FromArgb(70, 255, 255, 255), 1f))
                {
                    g.FillPath(cbg, cp);
                    g.DrawPath(cpen, cp);
                }
                using (Font vf = new Font("Segoe UI Semibold", 8.5F))
                    TextRenderer.DrawText(g, UI.Version(), vf, chip, Color.FromArgb(224, 231, 255),
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            }
            using (Font sf = UI.Display(10.5F, false))
                TextRenderer.DrawText(g, "Tools for the QA team", sf, new Point(115, 68), Color.FromArgb(199, 210, 254), TextFormatFlags.NoPadding);
            if (Xmas) DrawXmasFront(g);

            if (Demo)
            {
                Rectangle pill = new Rectangle(Width - 104, 20, 80, 28);
                using (GraphicsPath p = UI.Round(pill, 26))
                using (SolidBrush b = new SolidBrush(Color.FromArgb(245, 158, 11)))
                    g.FillPath(b, p);
                using (Font f = new Font("Segoe UI Semibold", 10F))
                    TextRenderer.DrawText(g, "DEMO", f, pill, Color.White,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            }
        }
    }

    // ---------- rounded button ----------
    class RoundButton : Control
    {
        public Color Fill = UI.Accent;
        public Color Hover = UI.AccentDark;
        public Color TextColor = Color.White;
        bool over, down;

        public RoundButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            Cursor = Cursors.Hand;
            Font = new Font("Segoe UI Semibold", 10.5F);
        }

        protected override void OnMouseEnter(EventArgs e) { over = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { over = false; down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : UI.Bg);
            UI.Smooth(g);
            bool primary = Fill == UI.Accent;
            // primary: soft colored shadow under a blue -> indigo gradient, lifts on hover
            int lift = primary && Enabled && over && !down ? 1 : 0;
            Rectangle r = new Rectangle(0, 0 + (primary ? 1 - lift : 0), Width - 1, Height - 1 - (primary ? 4 : 0));
            if (primary && Enabled)
            {
                Rectangle sh = new Rectangle(4, 6, Width - 9, Height - 7);
                using (GraphicsPath sp = UI.Round(sh, 14))
                using (SolidBrush sb = new SolidBrush(Color.FromArgb(over ? 70 : 45, 37, 99, 235)))
                    g.FillPath(sb, sp);
            }
            using (GraphicsPath p = UI.Round(r, 14))
            {
                if (primary && Enabled)
                {
                    Color a = down ? UI.AccentDark : UI.Accent, z = down ? Color.FromArgb(67, 56, 202) : UI.Accent2;
                    using (LinearGradientBrush b = new LinearGradientBrush(r, a, z, 0f))
                        g.FillPath(b, p);
                    using (Pen hl = new Pen(Color.FromArgb(50, 255, 255, 255), 1f))
                        g.DrawLine(hl, r.X + 12, r.Y + 1, r.Right - 12, r.Y + 1);
                }
                else
                {
                    Color c = !Enabled ? Color.FromArgb(148, 163, 184) : (over || down) ? Hover : Fill;
                    using (SolidBrush b = new SolidBrush(c))
                        g.FillPath(b, p);
                }
            }
            TextRenderer.DrawText(g, Text, Font, r, Enabled ? TextColor : Color.White,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        }
    }

    // ---------- rounded text input ----------
    class InputBox : Control
    {
        public readonly TextBox Box = new TextBox();

        public InputBox()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Box.BorderStyle = BorderStyle.None;
            Box.Font = new Font("Segoe UI", 10F);
            Box.BackColor = Color.White;
            Box.ForeColor = UI.Ink;
            Box.Enter += delegate { Invalidate(); };
            Box.Leave += delegate { Invalidate(); };
            Controls.Add(Box);
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            Box.SetBounds(14, (Height - Box.Height) / 2, Math.Max(10, Width - 28), Box.Height);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : UI.Bg);
            UI.Smooth(g);
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath p = UI.Round(r, 14))
            using (SolidBrush b = new SolidBrush(Box.Enabled ? Color.White : Color.FromArgb(241, 245, 249)))
            using (Pen pen = new Pen(Box.Focused ? UI.Accent : UI.Line, Box.Focused ? 1.8f : 1.2f))
            {
                g.FillPath(b, p);
                g.DrawPath(pen, p);
            }
        }
    }

    // ---------- slim progress bar ----------
    class SlimBar : Control
    {
        public float Value;
        public bool Busy;     // shimmer runs over the filled part while something is in progress
        public float Phase;

        public SlimBar()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : UI.Bg);
            UI.Smooth(g);
            Rectangle track = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath p = UI.Round(track, Height - 1))
            using (SolidBrush b = new SolidBrush(UI.Line))
                g.FillPath(b, p);
            int w = (int)Math.Round((Width - 1) * Math.Max(0f, Math.Min(100f, Value)) / 100f);
            if (w >= Height)
            {
                Rectangle fill = new Rectangle(0, 0, w, Height - 1);
                using (GraphicsPath p = UI.Round(fill, Height - 1))
                using (LinearGradientBrush b = new LinearGradientBrush(fill, Color.FromArgb(34, 211, 238), UI.Accent2, 0f))
                    g.FillPath(b, p);
                if (Busy)
                {
                    float sx = (Phase % 1f) * (w + 120) - 120;
                    RectangleF band = new RectangleF(sx, 0, 120, Height);
                    using (GraphicsPath clip = UI.Round(fill, Height - 1))
                    using (LinearGradientBrush sh = new LinearGradientBrush(band, Color.FromArgb(0, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 0f))
                    {
                        ColorBlend cb = new ColorBlend();
                        cb.Colors = new Color[] { Color.FromArgb(0, 255, 255, 255), Color.FromArgb(150, 255, 255, 255), Color.FromArgb(0, 255, 255, 255) };
                        cb.Positions = new float[] { 0f, 0.5f, 1f };
                        sh.InterpolationColors = cb;
                        g.SetClip(clip);
                        g.FillRectangle(sh, band);
                        g.ResetClip();
                    }
                }
            }
        }
    }

    // ---------- step list with status icons ----------
    class StepsPanel : Control
    {
        public string[] Names;
        public string[] Details;   // short muted hint after each name
        public int[] States;   // 0 pending, 1 active, 2 done, 3 error
        public int Angle;

        public StepsPanel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : UI.Bg);
            UI.Smooth(g);
            if (Names == null) return;
            int rowH = 34;
            for (int i = 0; i < Names.Length; i++)
            {
                int y = i * rowH;
                Rectangle ic = new Rectangle(4, y + 5, 22, 22);
                int s = States[i];
                if (i < Names.Length - 1)
                {
                    using (Pen line = new Pen(s == 2 ? Color.FromArgb(134, 239, 172) : UI.Line, 2f))
                        g.DrawLine(line, ic.X + 11, ic.Bottom + 1, ic.X + 11, y + rowH + 4);
                }
                if (s == 2)
                {
                    using (SolidBrush b = new SolidBrush(UI.Ok)) g.FillEllipse(b, ic);
                    using (Pen p = new Pen(Color.White, 2.2f))
                    {
                        p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; p.LineJoin = LineJoin.Round;
                        g.DrawLines(p, new Point[] { new Point(ic.X + 6, ic.Y + 11), new Point(ic.X + 10, ic.Y + 15), new Point(ic.X + 16, ic.Y + 7) });
                    }
                }
                else if (s == 3)
                {
                    using (SolidBrush b = new SolidBrush(UI.Err)) g.FillEllipse(b, ic);
                    using (Pen p = new Pen(Color.White, 2.2f))
                    {
                        p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                        g.DrawLine(p, ic.X + 7, ic.Y + 7, ic.X + 15, ic.Y + 15);
                        g.DrawLine(p, ic.X + 15, ic.Y + 7, ic.X + 7, ic.Y + 15);
                    }
                }
                else if (s == 1)
                {
                    using (Pen track = new Pen(Color.FromArgb(191, 219, 254), 2.5f)) g.DrawEllipse(track, ic.X + 1, ic.Y + 1, 20, 20);
                    using (Pen arc = new Pen(UI.Accent, 2.5f))
                    {
                        arc.StartCap = LineCap.Round; arc.EndCap = LineCap.Round;
                        g.DrawArc(arc, ic.X + 1, ic.Y + 1, 20, 20, Angle, 100);
                    }
                }
                else
                {
                    using (Pen p = new Pen(Color.FromArgb(203, 213, 225), 2f)) g.DrawEllipse(p, ic.X + 1, ic.Y + 1, 20, 20);
                }
                Font f = new Font("Segoe UI", 10.5F, s == 1 ? FontStyle.Bold : FontStyle.Regular);
                Color tc = s == 0 ? Color.FromArgb(148, 163, 184) : s == 3 ? UI.Err : UI.Ink;
                TextRenderer.DrawText(g, Names[i], f, new Point(40, y + 6), tc, TextFormatFlags.NoPadding);
                if (Details != null && i < Details.Length && Details[i].Length > 0)
                {
                    int nw = TextRenderer.MeasureText(g, Names[i], f, Size.Empty, TextFormatFlags.NoPadding).Width;
                    using (Font df = new Font("Segoe UI", 9F))
                        TextRenderer.DrawText(g, "·  " + Details[i], df, new Point(40 + nw + 10, y + 8),
                            s == 0 ? Color.FromArgb(203, 213, 225) : UI.Muted, TextFormatFlags.NoPadding);
                }
                f.Dispose();
            }
        }
    }

    // ---------- colored info card (title + wrapped body) ----------
    class InfoCard : Control
    {
        string title = "", body = "", kind = "gray";
        Color bg, fg, accent;

        public InfoCard()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Set("gray", "", "");
        }

        public void Set(string kind, string t, string b)
        {
            title = t; body = b; this.kind = kind;
            switch (kind)
            {
                case "ok": bg = Color.FromArgb(240, 253, 244); fg = Color.FromArgb(20, 83, 45); accent = UI.Ok; break;
                case "info": bg = Color.FromArgb(239, 246, 255); fg = Color.FromArgb(30, 58, 138); accent = UI.Accent; break;
                case "warn": bg = Color.FromArgb(255, 251, 235); fg = Color.FromArgb(120, 53, 15); accent = Color.FromArgb(245, 158, 11); break;
                case "err": bg = Color.FromArgb(254, 242, 242); fg = Color.FromArgb(127, 29, 29); accent = UI.Err; break;
                default: bg = Color.FromArgb(241, 245, 249); fg = UI.Ink; accent = Color.FromArgb(148, 163, 184); break;
            }
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : UI.Bg);
            UI.Smooth(g);
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath p = UI.Round(r, 14))
            {
                using (SolidBrush b = new SolidBrush(bg)) g.FillPath(b, p);
                g.SetClip(p);
                using (SolidBrush a = new SolidBrush(accent)) g.FillRectangle(a, 0, 0, 6, Height);
                g.ResetClip();
            }
            // status icon: colored circle with a glyph
            Rectangle ic = new Rectangle(24, 14, 26, 26);
            using (SolidBrush b = new SolidBrush(accent)) g.FillEllipse(b, ic);
            using (Pen p = new Pen(Color.White, 2.4f))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; p.LineJoin = LineJoin.Round;
                int cx = ic.X + 13, cy = ic.Y + 13;
                if (kind == "ok")
                    g.DrawLines(p, new Point[] { new Point(cx - 6, cy), new Point(cx - 2, cy + 4), new Point(cx + 6, cy - 4) });
                else if (kind == "err")
                {
                    g.DrawLine(p, cx - 5, cy - 5, cx + 5, cy + 5);
                    g.DrawLine(p, cx + 5, cy - 5, cx - 5, cy + 5);
                }
                else if (kind == "warn")
                {
                    g.DrawLine(p, cx, cy - 6, cx, cy + 1);
                    using (SolidBrush w = new SolidBrush(Color.White)) g.FillEllipse(w, cx - 1.6f, cy + 4, 3.2f, 3.2f);
                }
                else if (kind == "info")
                {
                    g.DrawLine(p, cx, cy - 1, cx, cy + 6);
                    using (SolidBrush w = new SolidBrush(Color.White)) g.FillEllipse(w, cx - 1.6f, cy - 6.5f, 3.2f, 3.2f);
                }
                else
                    using (SolidBrush w = new SolidBrush(Color.White))
                        for (int i = -1; i <= 1; i++) g.FillEllipse(w, cx + i * 6 - 1.8f, cy - 1.8f, 3.6f, 3.6f);
            }
            using (Font tf = UI.Display(13F, true))
                TextRenderer.DrawText(g, title, tf, new Point(60, 15), fg, TextFormatFlags.NoPadding);
            using (Font bf = new Font("Segoe UI", 10F))
                TextRenderer.DrawText(g, body, bf, new Rectangle(60, 48, Width - 80, Height - 58), fg,
                    TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.Left | TextFormatFlags.Top);
        }
    }

    // ---------- main window ----------
    class MainForm : Form
    {
        static readonly string[] InstallSteps = new string[]
        {
            "Checking the environment", "Git", "Python", "Downloading ToolHub", "Dependencies and configuration"
        };
        static readonly string[] UpdateSteps = new string[]
        {
            "Comparing with GitHub", "Getting changes", "Dependencies and configuration"
        };
        static readonly string[] InstallDetails = new string[]
        {
            "Git, Python, Node.js", "portable, no admin", "3.12, current user only", "GitHub sign-in may open", "packages, Kiro MCP servers"
        };
        static readonly string[] UpdateDetails = new string[]
        {
            "origin/main", "git pull, fast-forward only", "only what changed"
        };
        static readonly float[] InstallTargets = new float[] { 4, 12, 30, 50, 55 };
        static readonly float[] UpdateTargets = new float[] { 10, 35, 45 };

        readonly HeaderPanel header = new HeaderPanel();
        readonly Label lblDir = new Label();
        readonly InputBox inputDir = new InputBox();
        readonly RoundButton btnBrowse = new RoundButton();
        readonly StepsPanel steps = new StepsPanel();
        readonly SlimBar bar = new SlimBar();
        readonly Label lblStatus = new Label();
        readonly LinkLabel lnkLog = new LinkLabel();
        readonly LinkLabel lnkRepair = new LinkLabel();
        readonly TextBox txtLog = new TextBox();
        readonly InfoCard card = new InfoCard();
        readonly Label footer = new Label();
        readonly RoundButton btnMain = new RoundButton();
        readonly RoundButton btnAlt = new RoundButton();
        readonly LinkLabel lnkCreds = new LinkLabel();
        readonly Panel credPanel = new Panel();
        readonly FlowLayoutPanel demoBar = new FlowLayoutPanel();
        readonly System.Windows.Forms.Timer fakeTimer = new System.Windows.Forms.Timer();
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();

        // credentials page: key, group, label, secret, full width
        static readonly string[][] CredFields = new string[][]
        {
            new string[] { "PORTAL_USER", "Portal", "User", "", "" },
            new string[] { "PORTAL_PASS", "Portal", "Password", "1", "" },
            new string[] { "TFS_USER", "TFS", "User", "", "" },
            new string[] { "TFS_PASSWORD", "TFS", "Password", "1", "" },
            new string[] { "TESTRAIL_USER", "TestRail", "E-mail", "", "" },
            new string[] { "TESTRAIL_API_KEY", "TestRail", "API key (My Settings > API Keys)", "1", "" },
            new string[] { "OCM_USERNAME", "OCM", "User", "", "" },
            new string[] { "OCM_PASSWORD", "OCM", "Password", "1", "" },
            new string[] { "OCM_TEST_NUMBERS", "OCM", "Test numbers you may search (comma separated)", "", "1" },
        };
        readonly Dictionary<string, InputBox> credBoxes = new Dictionary<string, InputBox>();

        readonly bool demo;
        public string StartPage = "";
        int off;                          // extra top offset for the demo bar
        string afterCreds = "install";    // what the credentials page returns to: install | status
        Queue<KeyValuePair<int, string>> fakeLines;
        Action<int> fakeDone;
        readonly string logFile = Path.Combine(Path.GetTempPath(), "toolhub-setup.log");

        readonly Dictionary<string, string> kv = new Dictionary<string, string>();
        readonly List<string> reasons = new List<string>();
        readonly List<string> files = new List<string>();
        readonly List<string> ufiles = new List<string>();
        readonly List<string> moved = new List<string>();

        static string ShortList(List<string> l)
        {
            string s = string.Join(", ", l.GetRange(0, Math.Min(4, l.Count)).ToArray());
            if (l.Count > 4) s += " (+" + (l.Count - 4) + ")";
            return s;
        }

        Process proc;
        bool running, logVisible, showRepair;
        string view = "install";       // install | progress | done | status
        string curAction = "Install";  // Install | Update | Fix | Status
        string mainAction = "install"; // install | update | fix | recheck | retry | open | close | none
        string lastCheckedDir = "";
        int stage = -1;
        float target;

        public MainForm(bool demoMode)
        {
            demo = demoMode;
            off = demo ? 34 : 0;
            Text = demo ? "ToolHub Setup (demo)" : "ToolHub Setup";
            ClientSize = new Size(640, 534);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = UI.Bg;
            Font = new Font("Segoe UI", 9.5F);
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            header.SetBounds(0, 0, 640, 120);
            header.Demo = demo;

            lblDir.Text = "Install folder";
            lblDir.Font = new Font("Segoe UI Semibold", 9.5F);
            lblDir.ForeColor = UI.Muted;
            lblDir.SetBounds(30, 138 + off, 300, 20);

            inputDir.SetBounds(30, 162 + off, 450, 38);
            inputDir.Box.Text = DefaultDir();
            inputDir.Box.Leave += delegate { if (!running) CheckStatus(false); };
            inputDir.Box.KeyDown += delegate (object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; if (!running) CheckStatus(true); }
            };

            btnBrowse.Text = "Browse...";
            btnBrowse.Fill = UI.Line;
            btnBrowse.Hover = Color.FromArgb(203, 213, 225);
            btnBrowse.TextColor = UI.Ink;
            btnBrowse.SetBounds(490, 162 + off, 120, 38);
            btnBrowse.Click += OnBrowse;

            SetSteps(InstallSteps);
            steps.SetBounds(30, 218 + off, 580, InstallSteps.Length * 34);

            lblStatus.ForeColor = UI.Muted;
            lblStatus.AutoEllipsis = true;
            lblStatus.Text = "Ready. Click \"Install\" to start.";

            lnkLog.Text = "Show details";
            lnkLog.LinkColor = UI.Accent;
            lnkLog.ActiveLinkColor = UI.AccentDark;
            lnkLog.LinkBehavior = LinkBehavior.HoverUnderline;
            lnkLog.AutoSize = false;
            lnkLog.LinkClicked += delegate { logVisible = !logVisible; ApplyLayout(); };

            lnkRepair.Text = "Reinstall (repair)";
            lnkRepair.LinkColor = UI.Accent;
            lnkRepair.ActiveLinkColor = UI.AccentDark;
            lnkRepair.LinkBehavior = LinkBehavior.HoverUnderline;
            lnkRepair.AutoSize = false;
            lnkRepair.Visible = false;
            lnkRepair.LinkClicked += delegate { if (!running) StartRun("Install"); };

            txtLog.Multiline = true;
            txtLog.ReadOnly = true;
            txtLog.ScrollBars = ScrollBars.Vertical;
            txtLog.BorderStyle = BorderStyle.None;
            txtLog.Font = new Font("Consolas", 8.5F);
            txtLog.BackColor = UI.Ink;
            txtLog.ForeColor = Color.FromArgb(203, 213, 225);
            txtLog.Visible = false;

            card.Visible = false;

            footer.Text = "Made by Said Gaziyev";
            footer.ForeColor = Color.FromArgb(148, 163, 184);
            footer.Font = new Font("Segoe UI", 8.5F);

            btnMain.Text = "Install";
            btnMain.Click += OnMainClick;

            btnAlt.Fill = UI.Line;
            btnAlt.Hover = Color.FromArgb(203, 213, 225);
            btnAlt.TextColor = UI.Ink;
            btnAlt.Visible = false;
            btnAlt.Click += delegate { FinishCreds(false); };

            lnkCreds.Text = "Edit credentials";
            lnkCreds.LinkColor = UI.Accent;
            lnkCreds.ActiveLinkColor = UI.AccentDark;
            lnkCreds.LinkBehavior = LinkBehavior.HoverUnderline;
            lnkCreds.AutoSize = false;
            lnkCreds.Visible = false;
            lnkCreds.LinkClicked += delegate { if (!running) ShowCredentials("status"); };

            BuildCredPanel();
            BuildDemoBar();

            Controls.AddRange(new Control[] { header, demoBar, lblDir, inputDir, btnBrowse, steps, bar, lblStatus, lnkLog, lnkRepair, lnkCreds, txtLog, card, credPanel, footer, btnAlt, btnMain });
            ApplyLayout();

            timer.Interval = 30;
            timer.Tick += OnTick;
            timer.Start();
            fakeTimer.Tick += OnFakeTick;
            FormClosing += OnFormClosing;
            Shown += delegate
            {
                if (!demo) { CheckStatus(true); return; }
                if (StartPage == "creds") { ShowInstallView(); ShowCredentials("install"); }
                else DemoScenario(StartPage.Length > 0 ? StartPage : "fresh");
            };
        }

        [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        // Windows 11: title bar in the header color with white text, so window and header look like one piece.
        // Older Windows ignores these attributes.
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                int dark = 1, caption = UI.Head.R | (UI.Head.G << 8) | (UI.Head.B << 16), text = 0x00FFFFFF;
                DwmSetWindowAttribute(Handle, 20, ref dark, 4);     // DWMWA_USE_IMMERSIVE_DARK_MODE
                DwmSetWindowAttribute(Handle, 35, ref caption, 4);  // DWMWA_CAPTION_COLOR
                DwmSetWindowAttribute(Handle, 36, ref text, 4);     // DWMWA_TEXT_COLOR
            }
            catch { }
        }

        public void SetXmas(bool on)
        {
            header.Xmas = on;
            header.Invalidate();
        }

        // ---- demo ----
        void BuildDemoBar()
        {
            demoBar.Visible = demo;
            demoBar.SetBounds(30, 128, 590, 26);
            demoBar.WrapContents = false;
            demoBar.BackColor = UI.Bg;
            Label l = new Label();
            l.Text = "Demo, nothing is changed. Scenario:";
            l.AutoSize = true;
            l.ForeColor = Color.FromArgb(180, 83, 9);
            l.Margin = new Padding(0, 4, 6, 0);
            demoBar.Controls.Add(l);
            string[][] sc = new string[][]
            {
                new string[] { "fresh", "Fresh install" }, new string[] { "behind", "New version" },
                new string[] { "blocked", "Blocked" }, new string[] { "auth", "Sign-in" },
                new string[] { "uptodate", "Latest" }
            };
            foreach (string[] s in sc)
            {
                LinkLabel k = new LinkLabel();
                k.Text = s[1];
                k.Tag = s[0];
                k.AutoSize = true;
                k.LinkColor = UI.Accent;
                k.ActiveLinkColor = UI.AccentDark;
                k.LinkBehavior = LinkBehavior.HoverUnderline;
                k.Margin = new Padding(4, 4, 4, 0);
                k.LinkClicked += delegate (object o, LinkLabelLinkClickedEventArgs ev)
                {
                    if (!running) DemoScenario((string)((LinkLabel)o).Tag);
                };
                demoBar.Controls.Add(k);
            }
        }

        void DemoScenario(string name)
        {
            logVisible = false;
            kv.Clear(); reasons.Clear(); files.Clear(); ufiles.Clear(); moved.Clear();
            if (name == "fresh") { ShowInstallView(); return; }
            curAction = "Status";
            view = "status";
            kv["BRANCH"] = name == "blocked" ? "feature" : "main";
            kv["LOCAL"] = name == "uptodate" ? "77d1a09" : "564acee";
            kv["REMOTE"] = "77d1a09";
            kv["BEHIND"] = name == "uptodate" ? "0" : "4";
            kv["DATE"] = DateTime.Now.ToString("dd.MM.yyyy HH:mm");
            kv["SUBJECT"] = "MCP guard: only ToolHub servers stay enabled in Kiro";
            if (name == "blocked")
            {
                reasons.Add("dirty"); files.Add("src/config/contacts.json");
                reasons.Add("untracked"); ufiles.Add("scripts/my_daily_report.py");
                reasons.Add("branch");
            }
            kv["STATE"] = name;
            OnStatusDone(0);
        }

        static void Q(Queue<KeyValuePair<int, string>> q, int ms, string line) { q.Enqueue(new KeyValuePair<int, string>(ms, line)); }

        void FakeRun(string action, string dir, Action<int> onDone)
        {
            Queue<KeyValuePair<int, string>> q = new Queue<KeyValuePair<int, string>>();
            if (action == "SignIn")
            {
                Q(q, 2500, "== Signing in to GitHub (demo: no browser is opened)");
                Q(q, 10, "@@SIGNIN=ok");
                fakeLines = q; fakeDone = onDone; running = true; SetBusy(true);
                fakeTimer.Interval = 300; fakeTimer.Start();
                return;
            }
            if (action == "Install")
            {
                Q(q, 500, "== Checking prerequisites");
                Q(q, 500, "Git:    missing");
                Q(q, 300, "Python: missing (need 3.11 or newer)");
                Q(q, 600, "== Installing portable Git (current user, no admin)");
                Q(q, 1200, "Downloading https://github.com/git-for-windows/git/releases/... (demo)");
                Q(q, 900, "Git installed: " + Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + "\\tools\\git");
                Q(q, 500, "== Installing Python 3.12.10 (current user, no admin)");
                Q(q, 2000, "Downloading https://www.python.org/ftp/python/3.12.10/... (demo)");
                Q(q, 900, "Python installed (demo)");
                Q(q, 500, "== Cloning https://github.com/SeidQ/ToolHub.git -> " + dir + " (GitHub sign-in may open in the browser)");
                Q(q, 1800, "Cloning into '" + dir + "'... done (demo)");
            }
            else
            {
                Q(q, 500, "== Fetching changes");
                if (action == "Fix")
                {
                    Q(q, 700, "Local changes -> git stash");
                    Q(q, 10, "@@STASHED=1");
                    Q(q, 500, "Moved personal file scripts/my_daily_report.py -> " + dir + "\\local\\_moved\\...");
                    Q(q, 10, "@@MOVED=scripts/my_daily_report.py");
                    Q(q, 10, "@@MOVEDTO=" + dir + "\\local\\_moved\\" + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
                    Q(q, 500, "Switching to main");
                }
                Q(q, 600, "== Updating");
                Q(q, 1200, "Updating 564acee..77d1a09  Fast-forward (demo)");
                Q(q, 10, "@@NEW=77d1a09");
            }
            Q(q, 500, "== Running setup.bat in " + dir);
            string[] st = new string[]
            {
                "[1/7] Creating .venv ...", "[2/7] Installing packages - this can take a few minutes ...",
                "[3/7] Installing Playwright Chromium ...", "[4/7] secrets.env ...",
                "[5/7] Installing the teams MCP server ...", "[6/7] OCM server: agent + Java policy grant ...",
                "[7/7] Registering servers in Kiro config (~/.kiro/settings/mcp.json) ..."
            };
            foreach (string s in st) Q(q, action == "Install" ? 1100 : 500, s);
            Q(q, 600, "DONE. (demo - nothing was installed)");
            fakeLines = q;
            fakeDone = onDone;
            running = true;
            SetBusy(true);
            fakeTimer.Interval = 300;
            fakeTimer.Start();
        }

        void OnFakeTick(object sender, EventArgs e)
        {
            fakeTimer.Stop();
            if (fakeLines == null || fakeLines.Count == 0)
            {
                Action<int> d = fakeDone;
                fakeLines = null; fakeDone = null;
                if (d != null) d(0);
                return;
            }
            KeyValuePair<int, string> it = fakeLines.Dequeue();
            HandleLine(it.Value);
            fakeTimer.Interval = Math.Max(10, it.Key);
            fakeTimer.Start();
        }

        // ---- credentials page (src\secrets.env) ----
        void BuildCredPanel()
        {
            credPanel.Visible = false;
            credPanel.BackColor = UI.Bg;
            Label intro = new Label();
            intro.Text = "Saved only on this PC in src\\secrets.env (never in git). You can change them later from this window.";
            intro.ForeColor = UI.Muted;
            intro.SetBounds(0, 0, 580, 36);
            credPanel.Controls.Add(intro);
            int y = 40;
            string group = null;
            int col = 0;
            foreach (string[] f in CredFields)
            {
                bool full = f[4] == "1";
                if (f[1] != group)
                {
                    if (group != null) y += 66;
                    group = f[1];
                    col = 0;
                    Label g = new Label();
                    g.Text = group;
                    g.Font = new Font("Segoe UI Semibold", 10.5F);
                    g.ForeColor = UI.Ink;
                    g.SetBounds(0, y, 300, 22);
                    credPanel.Controls.Add(g);
                    y += 24;
                }
                else if (full || col == 2) { y += 62; col = 0; }
                int x = col == 0 ? 0 : 296;
                int w = full ? 580 : 284;
                Label l = new Label();
                l.Text = f[2];
                l.ForeColor = UI.Muted;
                l.SetBounds(x, y, w, 18);
                InputBox b = new InputBox();
                b.SetBounds(x, y + 20, w, 36);
                b.Box.UseSystemPasswordChar = f[3] == "1";
                credPanel.Controls.Add(l);
                credPanel.Controls.Add(b);
                credBoxes[f[0]] = b;
                col = full ? 2 : col + 1;
            }
            credPanel.Height = y + 62;
        }

        string SecretsPath() { return Path.Combine(CurDir(), "src\\secrets.env"); }

        static bool IsPlaceholder(string v)
        {
            return v.Length == 0 || (v.StartsWith("<") && v.EndsWith(">")) ||
                   string.Equals(v, "name.surname@azercell.com", StringComparison.OrdinalIgnoreCase);
        }

        void ShowCredentials(string after)
        {
            afterCreds = after;
            foreach (InputBox b in credBoxes.Values) b.Box.Text = "";
            if (!demo)
            {
                try
                {
                    string p = SecretsPath();
                    if (File.Exists(p))
                        foreach (string raw in File.ReadAllLines(p))
                        {
                            string line = raw.Trim();
                            int eq = line.IndexOf('=');
                            if (line.StartsWith("#") || eq <= 0) continue;
                            string k = line.Substring(0, eq).Trim(), v = line.Substring(eq + 1).Trim();
                            InputBox b;
                            if (credBoxes.TryGetValue(k, out b) && !IsPlaceholder(v)) b.Box.Text = v;
                        }
                }
                catch { }
            }
            view = "creds";
            mainAction = "savecreds";
            btnMain.Text = "Save";
            btnMain.Enabled = true;
            btnAlt.Text = "Skip for now";
            ApplyLayout();
        }

        void SaveCreds()
        {
            string nums = credBoxes["OCM_TEST_NUMBERS"].Box.Text.Trim();
            foreach (char c in nums)
                if (!(char.IsDigit(c) || c == ',' || c == ' ' || c == '+'))
                {
                    MessageBox.Show(this, "Test numbers: use digits separated by commas.", "ToolHub", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
            if (demo) { FinishCreds(true); return; }
            try
            {
                Dictionary<string, string> values = new Dictionary<string, string>();
                foreach (KeyValuePair<string, InputBox> b in credBoxes) values[b.Key] = b.Value.Box.Text;
                WriteSecrets(CurDir(), values);
            }
            catch (Exception exn)
            {
                MessageBox.Show(this, "Could not save src\\secrets.env: " + exn.Message, "ToolHub", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            FinishCreds(true);
        }

        // Updates only the given keys in <repo>\src\secrets.env (created from the example when missing);
        // every other line and comment stays as it is.
        public static void WriteSecrets(string repoDir, Dictionary<string, string> values)
        {
            string p = Path.Combine(repoDir, "src\\secrets.env");
            string ex = Path.Combine(repoDir, "src\\secrets.env.example");
            List<string> lines = new List<string>();
            if (File.Exists(p)) lines.AddRange(File.ReadAllLines(p));
            else if (File.Exists(ex)) lines.AddRange(File.ReadAllLines(ex));
            HashSet<string> done = new HashSet<string>();
            for (int i = 0; i < lines.Count; i++)
            {
                string line = lines[i].Trim();
                int eq = line.IndexOf('=');
                if (line.StartsWith("#") || eq <= 0) continue;
                string k = line.Substring(0, eq).Trim();
                string v;
                if (values.TryGetValue(k, out v) && !done.Contains(k))
                {
                    lines[i] = k + "=" + v.Replace("\r", "").Replace("\n", "").Trim();
                    done.Add(k);
                }
            }
            foreach (KeyValuePair<string, string> kvp in values)
                if (!done.Contains(kvp.Key))
                    lines.Add(kvp.Key + "=" + kvp.Value.Replace("\r", "").Replace("\n", "").Trim());
            Directory.CreateDirectory(Path.GetDirectoryName(p));
            File.WriteAllLines(p, lines.ToArray(), new UTF8Encoding(false));
        }

        void FinishCreds(bool saved)
        {
            if (afterCreds == "status" && !demo) { CheckStatus(true); return; }
            view = "done";
            string first = saved
                ? (demo ? "1.  Credentials: demo, nothing was saved.\n" : "1.  Credentials are saved in src\\secrets.env.\n")
                : "1.  Fill in your credentials later: run this setup again and click \"Edit credentials\".\n";
            card.Set("ok", demo ? "Done! (demo)" : "Done! ToolHub is installed.",
                first +
                "2.  In Kiro, open the ToolHub folder (File > Open Folder).\n" +
                "3.  Restart Kiro (or reconnect the MCP servers).");
            mainAction = "open";
            btnMain.Text = "Open folder";
            ApplyLayout();
        }

        // ---- helpers ----
        string CurDir() { return inputDir.Box.Text.Trim().TrimEnd('\\'); }

        string Kv(string key) { string v; return kv.TryGetValue(key, out v) ? v : ""; }

        void SetSteps(string[] names)
        {
            steps.Names = names;
            steps.Details = names == InstallSteps ? InstallDetails : names == UpdateSteps ? UpdateDetails : null;
            steps.States = new int[names.Length];
            steps.Height = names.Length * 34;
            steps.Invalidate();
        }

        static string DefaultDir()
        {
            string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string dir = Path.Combine(profile, "Projects\\toolhub");
            // the OCM agent needs a path without spaces
            if (dir.IndexOf(' ') >= 0)
                dir = Path.Combine(Environment.GetEnvironmentVariable("SystemDrive") ?? "C:", "toolhub");
            return dir;
        }

        // ---- layout ----
        void ApplyLayout()
        {
            int bottom;
            bool status = view == "status";
            bool creds = view == "creds";
            lblDir.Visible = !creds; inputDir.Visible = !creds; btnBrowse.Visible = !creds;
            credPanel.Visible = creds;
            btnAlt.Visible = creds;
            steps.Visible = !status && !creds;
            lnkRepair.Visible = status && showRepair;
            lnkCreds.Visible = status && showRepair;
            if (creds)
            {
                bar.Visible = false; lblStatus.Visible = false; lnkLog.Visible = false; txtLog.Visible = false;
                card.Visible = false;
                credPanel.SetBounds(30, 136 + off, 580, credPanel.Height);
                bottom = credPanel.Bottom + 12;
                btnAlt.SetBounds(240, bottom, 180, 46);
            }
            else if (status)
            {
                bar.Visible = false; lblStatus.Visible = false; lnkLog.Visible = false; txtLog.Visible = false;
                card.Visible = true;
                card.SetBounds(30, 218 + off, 580, 196);
                lnkRepair.SetBounds(30, 424 + off, 180, 20);
                lnkCreds.SetBounds(220, 424 + off, 180, 20);
                bottom = 474 + off;
            }
            else if (view == "done")
            {
                bar.Visible = false; lblStatus.Visible = false; lnkLog.Visible = false; txtLog.Visible = false;
                int cy = steps.Bottom + 14;
                card.Visible = true;
                card.SetBounds(30, cy, 580, 118);
                bottom = cy + 118 + 20;
            }
            else
            {
                card.Visible = false;
                int sy = steps.Bottom + 14;
                bar.Visible = true; lblStatus.Visible = true; lnkLog.Visible = true;
                bar.SetBounds(30, sy, 580, 8);
                lblStatus.SetBounds(30, sy + 16, 580, 20);
                lnkLog.SetBounds(30, sy + 42, 200, 20);
                lnkLog.Text = logVisible ? "Hide details" : "Show details";
                if (logVisible)
                {
                    txtLog.Visible = true;
                    txtLog.SetBounds(30, sy + 70, 580, 170);
                    bottom = sy + 70 + 170 + 20;
                }
                else
                {
                    txtLog.Visible = false;
                    bottom = sy + 78;
                }
            }
            btnMain.SetBounds(430, bottom, 180, 46);
            footer.SetBounds(30, bottom + 14, creds ? 200 : 380, 20);
            ClientSize = new Size(640, bottom + 46 + 24);
        }

        void OnBrowse(object sender, EventArgs e)
        {
            using (FolderBrowserDialog d = new FolderBrowserDialog())
            {
                d.Description = "Choose the ToolHub folder (an existing install itself, or the parent folder for a new one)";
                if (d.ShowDialog(this) == DialogResult.OK)
                {
                    inputDir.Box.Text = Directory.Exists(Path.Combine(d.SelectedPath, ".git"))
                        ? d.SelectedPath : Path.Combine(d.SelectedPath, "toolhub");
                    CheckStatus(true);
                }
            }
        }

        // ---- animation ----
        void OnTick(object sender, EventArgs e)
        {
            if (WindowState != FormWindowState.Minimized) header.Step();   // no-op unless the seasonal theme is on
            bool busy = running && curAction != "Status" && bar.Visible;
            if (busy || bar.Busy)
            {
                bar.Busy = busy;
                bar.Phase += 0.012f;
                bar.Invalidate();
            }
            if (running)
            {
                steps.Angle = (steps.Angle + 12) % 360;
                steps.Invalidate();
            }
            if (Math.Abs(bar.Value - target) > 0.05f)
            {
                bar.Value += (target - bar.Value) * 0.07f;
                bar.Invalidate();
            }
        }

        // ---- views ----
        void ShowInstallView()
        {
            view = "install";
            txtLog.Clear();
            curAction = "Install";
            showRepair = false;
            SetSteps(InstallSteps);
            stage = -1;
            target = 0;
            bar.Value = 0;
            lblStatus.ForeColor = UI.Muted;
            lblStatus.Text = "Ready. Click \"Install\" to start.";
            mainAction = "install";
            btnMain.Text = "Install";
            btnMain.Enabled = true;
            ApplyLayout();
        }

        // ---- status check (is an existing checkout up to date?) ----
        void CheckStatus(bool force)
        {
            if (running || demo) return;   // demo: scenarios are chosen in the demo bar
            string dir = CurDir();
            if (!force && string.Equals(dir, lastCheckedDir, StringComparison.OrdinalIgnoreCase)) return;
            lastCheckedDir = dir;
            if (dir.Length == 0 || !Directory.Exists(Path.Combine(dir, ".git")))
            {
                ShowInstallView();
                return;
            }
            curAction = "Status";
            view = "status";
            showRepair = false;
            mainAction = "none";
            btnMain.Text = "Checking...";
            btnMain.Enabled = false;
            card.Set("gray", "Checking version...", "Comparing with GitHub. This can take a few seconds.");
            ApplyLayout();
            kv.Clear(); reasons.Clear(); files.Clear(); ufiles.Clear(); moved.Clear();
            RunPs("Status", dir, OnStatusDone);
        }

        string InstallerNote(string dir)
        {
            if (demo) return "";
            try
            {
                string repoExe = Path.Combine(dir, "ToolHubSetup.exe");
                string me = Application.ExecutablePath;
                if (!File.Exists(repoExe) || string.Equals(Path.GetFullPath(repoExe), Path.GetFullPath(me), StringComparison.OrdinalIgnoreCase))
                    return "";
                using (SHA256 sha = SHA256.Create())
                {
                    string a = BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(repoExe)));
                    string b = BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(me)));
                    if (a != b) return "\nA newer installer is available: ToolHubSetup.exe in the ToolHub folder.";
                }
            }
            catch { }
            return "";
        }

        void OnStatusDone(int code)
        {
            running = false;
            btnMain.Enabled = true;
            btnBrowse.Enabled = true;
            inputDir.Box.Enabled = true;
            inputDir.Invalidate();
            string state = Kv("STATE");
            string dir = CurDir();
            string version = Kv("LOCAL") + "  •  " + Kv("DATE");
            showRepair = false;
            if (code != 0 || state.Length == 0)
            {
                card.Set("err", "Check failed", "Could not check the version (PowerShell error). Log: " + logFile);
                mainAction = "recheck"; btnMain.Text = "Check again";
            }
            else if (state == "missing")
            {
                ShowInstallView();
                return;
            }
            else if (state == "uptodate")
            {
                string body = "Commit: " + Kv("LOCAL") + "  •  " + Kv("DATE") + "\nLatest change: " + Kv("SUBJECT") +
                              "\n\nNothing to update.";
                if (Kv("PIN") == "1") body += "\nNote: auto-update is turned off (.no-autoupdate file).";
                body += InstallerNote(dir);
                card.Set("ok", "You have the latest version", body);
                mainAction = "close"; btnMain.Text = "Close";
                showRepair = true;
            }
            else if (state == "behind")
            {
                card.Set("info", "A new version is available",
                    Kv("BEHIND") + " new change(s).\nLatest change: " + Kv("SUBJECT") + "\nNew: " + Kv("REMOTE") + "  •  " + Kv("DATE") +
                    "\nCurrent: " + Kv("LOCAL") + "\n\n\"Update\" downloads the changes and installs whatever is needed." + InstallerNote(dir));
                mainAction = "update"; btnMain.Text = "Update";
            }
            else if (state == "blocked")
            {
                StringBuilder sb = new StringBuilder();
                bool fixable = true;
                foreach (string r in reasons)
                {
                    if (r == "dirty")
                    {
                        sb.AppendLine("•  Local changes conflict with the update: " + ShortList(files) + ". Fix: they are put aside with git stash, nothing is deleted.");
                    }
                    else if (r == "untracked")
                        sb.AppendLine("•  Your own files have the same name as new ToolHub files: " + ShortList(ufiles) +
                                      ". Fix: they are moved to local\\_moved\\, nothing is deleted. Keep personal files in local\\ to avoid this.");
                    else if (r == "branch")
                        sb.AppendLine("•  The repo is on branch '" + Kv("BRANCH") + "', 'main' is needed. Fix: switches to main.");
                    else if (r == "pin")
                        sb.AppendLine("•  Auto-update is turned off (.no-autoupdate). Fix: deletes the file.");
                    else if (r == "diverged")
                    {
                        fixable = false;
                        sb.AppendLine("•  There are local commits that diverged from main. This cannot be fixed automatically, resolve it by hand.");
                    }
                }
                card.Set("warn", "Update is blocked", sb.ToString().TrimEnd());
                if (fixable) { mainAction = "fix"; btnMain.Text = "Fix and update"; }
                else { mainAction = "recheck"; btnMain.Text = "Check again"; }
            }
            else if (state == "auth")
            {
                card.Set("warn", "Sign in to GitHub",
                    "The ToolHub repository is private. Sign in once with the GitHub account that has access; " +
                    "after that updates run silently again.\n\n\"Sign in to GitHub\" opens the sign-in in your browser.\n" +
                    "No access yet? Ask Said Gaziyev to add your GitHub account to the repository.\nLocal version: " + version);
                mainAction = "signin"; btnMain.Text = "Sign in to GitHub";
            }
            else if (state == "offline")
            {
                card.Set("err", "Cannot reach GitHub",
                    "Check the VPN and internet connection, then check again.\nLocal version: " + version);
                mainAction = "recheck"; btnMain.Text = "Check again";
            }
            else
            {
                card.Set("err", "Unknown state", state);
                mainAction = "recheck"; btnMain.Text = "Check again";
            }
            ApplyLayout();
        }

        // ---- GitHub sign-in (private repo) ----
        void StartSignIn()
        {
            curAction = "Status";   // no progress list, only the card
            view = "status";
            showRepair = false;
            mainAction = "none";
            btnMain.Text = "Waiting...";
            btnMain.Enabled = false;
            card.Set("gray", "Waiting for GitHub sign-in...",
                "Finish the sign-in in the browser window (or the small \"Git Credential Manager\" window).\n" +
                "Use the GitHub account that has access to ToolHub.");
            ApplyLayout();
            kv.Clear(); reasons.Clear(); files.Clear(); ufiles.Clear(); moved.Clear();
            RunPs("SignIn", CurDir(), OnSignInDone);
        }

        void OnSignInDone(int code)
        {
            running = false;
            SetBusy(false);
            string r = Kv("SIGNIN");
            if (r == "ok") { if (demo) DemoScenario("uptodate"); else CheckStatus(true); return; }
            if (r == "denied")
                card.Set("err", "GitHub refused access",
                    "Either the sign-in was cancelled or this GitHub account has no access to ToolHub.\n" +
                    "Ask Said Gaziyev to add your account (Collaborator, Read), then try again.");
            else
                card.Set("err", "Cannot reach GitHub", "Check the VPN and internet connection, then try again.");
            mainAction = "signin"; btnMain.Text = "Try again";
            ApplyLayout();
        }

        // ---- steps / progress ----
        void SetStage(int s, string text)
        {
            float[] targets = curAction == "Install" ? InstallTargets : UpdateTargets;
            if (s > stage) stage = s;
            if (stage >= steps.States.Length) stage = steps.States.Length - 1;
            for (int i = 0; i < steps.States.Length; i++)
                steps.States[i] = i < stage ? 2 : (i == stage ? 1 : 0);
            target = targets[Math.Min(stage, targets.Length - 1)];
            lblStatus.ForeColor = UI.Muted;
            lblStatus.Text = text;
            steps.Invalidate();
        }

        void Track(string line)
        {
            bool install = curAction == "Install";
            if (line.StartsWith("== "))
            {
                string t = line.Substring(3);
                if (install)
                {
                    if (t.StartsWith("Checking")) SetStage(0, "Checking the environment...");
                    else if (t.StartsWith("Installing portable Git")) SetStage(1, "Installing Git...");
                    else if (t.StartsWith("Installing Python")) SetStage(2, "Installing Python... this can take a few minutes");
                    else if (t.StartsWith("Cloning") || t.StartsWith("Repo already")) SetStage(3, "Downloading ToolHub... (GitHub sign-in may open in the browser)");
                    else if (t.StartsWith("Running setup.bat")) SetStage(4, "Installing dependencies...");
                }
                else
                {
                    if (t.StartsWith("Fetching")) SetStage(0, "Comparing with GitHub...");
                    else if (t.StartsWith("Updating")) SetStage(1, "Downloading changes...");
                    else if (t.StartsWith("Running setup.bat")) SetStage(2, "Checking dependencies...");
                }
            }
            else if (stage == (install ? 4 : 2) && line.StartsWith("[") && line.IndexOf(']') > 0 && line.IndexOf('/') > 0 && line.IndexOf('/') < line.IndexOf(']'))
            {
                int n, m;
                int slash = line.IndexOf('/');
                int close = line.IndexOf(']');
                float[] targets = install ? InstallTargets : UpdateTargets;
                float baseV = targets[targets.Length - 1];
                if (int.TryParse(line.Substring(1, slash - 1), out n) && int.TryParse(line.Substring(slash + 1, close - slash - 1), out m) && m > 0)
                    target = baseV + (97 - baseV) * n / m;
                lblStatus.Text = line;
            }
        }

        // ---- running bootstrap.ps1 ----
        void OnMainClick(object sender, EventArgs e)
        {
            switch (mainAction)
            {
                case "install": StartRun("Install"); break;
                case "update": StartRun("Update"); break;
                case "fix": StartRun("Fix"); break;
                case "retry": StartRun(curAction); break;
                case "recheck": CheckStatus(true); break;
                case "close": Close(); break;
                case "savecreds": SaveCreds(); break;
                case "signin": StartSignIn(); break;
                case "open":
                    if (demo)
                        MessageBox.Show(this, "Demo: this would open " + CurDir() + " in Explorer.", "ToolHub (demo)", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    else
                        try { Process.Start("explorer.exe", "\"" + CurDir() + "\""); } catch { }
                    break;
            }
        }

        void StartRun(string action)
        {
            string dir = CurDir();
            if (dir.Length == 0)
            {
                MessageBox.Show(this, "Enter the folder path.", "ToolHub", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (action == "Install" && dir.IndexOf(' ') >= 0 &&
                MessageBox.Show(this, "The path contains spaces. The OCM agent may not work in such a path. Continue anyway?",
                    "ToolHub", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;

            curAction = action;
            view = "progress";
            showRepair = false;
            SetSteps(action == "Install" ? InstallSteps : UpdateSteps);
            stage = -1;
            bar.Value = 0;
            target = 2;
            steps.States[0] = 1;
            kv.Clear(); reasons.Clear(); files.Clear(); ufiles.Clear(); moved.Clear();
            txtLog.Clear();
            lblStatus.ForeColor = UI.Muted;
            lblStatus.Text = action == "Install" ? "Installation started..." : "Update started...";
            ApplyLayout();
            RunPs(action, dir, Done);
        }

        void RunPs(string action, string dir, Action<int> onDone)
        {
            if (demo) { FakeRun(action, dir, onDone); return; }
            string ps1 = Path.Combine(Path.GetTempPath(), "toolhub-bootstrap.ps1");
            try
            {
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("bootstrap.ps1"))
                using (FileStream f = File.Create(ps1))
                    s.CopyTo(f);
                File.WriteAllText(logFile, "");
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Could not prepare the script: " + ex.Message, "ToolHub", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            ProcessStartInfo psi = new ProcessStartInfo("powershell.exe",
                "-NoProfile -ExecutionPolicy Bypass -File \"" + ps1 + "\" -Action " + action + " -Dir \"" + dir + "\"");
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.RedirectStandardInput = true;
            psi.StandardOutputEncoding = new UTF8Encoding(false);
            psi.StandardErrorEncoding = new UTF8Encoding(false);
            psi.EnvironmentVariables["TOOLHUB_NOPAUSE"] = "1";

            Process p = new Process();
            p.StartInfo = psi;
            p.OutputDataReceived += OnLine;
            p.ErrorDataReceived += OnLine;
            try
            {
                p.Start();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "PowerShell did not start: " + ex.Message, "ToolHub", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            p.StandardInput.Close();   // a prompt must fail instead of hanging the window
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
            proc = p;
            running = true;
            SetBusy(true);

            Thread t = new Thread(delegate ()
            {
                p.WaitForExit();
                int code = p.ExitCode;
                try { BeginInvoke(new Action(delegate { onDone(code); })); } catch { }
            });
            t.IsBackground = true;
            t.Start();
        }

        void OnLine(object sender, DataReceivedEventArgs e)
        {
            if (e.Data == null) return;
            string line = e.Data;
            try { File.AppendAllText(logFile, line + Environment.NewLine); } catch { }
            try { BeginInvoke(new Action(delegate { HandleLine(line); })); } catch { }
        }

        // runs on the UI thread (real output and demo lines)
        void HandleLine(string line)
        {
            if (line.StartsWith("@@"))
            {
                int eq = line.IndexOf('=');
                if (eq > 2)
                {
                    string k = line.Substring(2, eq - 2), v = line.Substring(eq + 1);
                    if (k == "REASON") reasons.Add(v);
                    else if (k == "FILE") files.Add(v);
                    else if (k == "UFILE") ufiles.Add(v);
                    else if (k == "MOVED") moved.Add(v);
                    else kv[k] = v;
                }
                return;
            }
            if (curAction == "Status") return;
            txtLog.AppendText(line + Environment.NewLine);
            Track(line);
        }

        void Done(int code)
        {
            running = false;
            SetBusy(false);
            bool install = curAction == "Install";
            if (code == 0)
            {
                for (int i = 0; i < steps.States.Length; i++) steps.States[i] = 2;
                steps.Invalidate();
                target = 100;
                bar.Value = 100;
                view = "done";
                if (install)
                {
                    ShowCredentials("install");   // next page: fill in src\secrets.env
                    return;
                }
                else
                {
                    string body = "Version: " + Kv("NEW") + ". Restart Kiro to load the new version.";
                    if (Kv("STASHED") == "1")
                        body += "\n\nYour local changes were not lost, they are saved in git stash (restore with: git stash pop).";
                    if (moved.Count > 0)
                        body += "\n\nYour files " + ShortList(moved) + " were moved to " + Kv("MOVEDTO") + ".";
                    card.Set("ok", "Updated!", body);
                }
                mainAction = "open";
                btnMain.Text = "Open folder";
            }
            else
            {
                int s = stage < 0 ? 0 : stage;
                for (int i = 0; i < steps.States.Length; i++)
                    steps.States[i] = i < s ? 2 : (i == s ? 3 : 0);
                steps.Invalidate();
                lblStatus.ForeColor = UI.Err;
                lblStatus.Text = "Error (code " + code + "). Check the VPN and GitHub access. Log: " + logFile;
                if (install) { mainAction = "retry"; btnMain.Text = "Try again"; }
                else
                {
                    // re-run the check: it explains exactly what blocks the update
                    mainAction = "recheck"; btnMain.Text = "Show the reason";
                }
                logVisible = true;
            }
            ApplyLayout();
        }

        void SetBusy(bool busy)
        {
            btnMain.Enabled = !busy;
            if (busy && curAction != "Status") btnMain.Text = curAction == "Install" ? "Installing..." : "Updating...";
            btnBrowse.Enabled = !busy;
            inputDir.Box.Enabled = !busy;
            inputDir.Invalidate();
        }

        void OnFormClosing(object sender, FormClosingEventArgs e)
        {
            if (demo) { fakeTimer.Stop(); return; }
            if (!running) return;
            if (curAction == "Status")
            {
                try { Process.Start(new ProcessStartInfo("taskkill", "/T /F /PID " + proc.Id) { CreateNoWindow = true, UseShellExecute = false }); } catch { }
                return;
            }
            if (MessageBox.Show(this, "An operation is in progress. Stop it?", "ToolHub",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            {
                e.Cancel = true;
                return;
            }
            try
            {
                Process.Start(new ProcessStartInfo("taskkill", "/T /F /PID " + proc.Id) { CreateNoWindow = true, UseShellExecute = false });
            }
            catch { }
        }
    }
}
