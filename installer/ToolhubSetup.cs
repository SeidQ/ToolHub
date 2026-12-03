// ToolHub Setup - modern WinForms wrapper around bootstrap.ps1 (embedded as a resource).
// Build: installer\build.ps1 (uses the C# compiler that ships with Windows, nothing to install).
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("ToolHub Setup")]
[assembly: AssemblyProduct("ToolHub")]
[assembly: AssemblyCompany("Said Gaziyev")]
[assembly: AssemblyDescription("ToolHub quraşdırıcısı")]
[assembly: AssemblyVersion("1.1.0.0")]

namespace ToolhubSetup
{
    static class Program
    {
        [STAThread]
        static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }

    static class UI
    {
        public static readonly Color Bg = Color.FromArgb(248, 250, 252);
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
    }

    // ---------- header with gradient + monogram ----------
    class HeaderPanel : Control
    {
        public HeaderPanel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            UI.Smooth(g);
            using (LinearGradientBrush b = new LinearGradientBrush(ClientRectangle, Color.FromArgb(15, 23, 42), Color.FromArgb(37, 99, 235), 20f))
                g.FillRectangle(b, ClientRectangle);

            // decorative soft circles
            using (SolidBrush c1 = new SolidBrush(Color.FromArgb(22, 255, 255, 255)))
            {
                g.FillEllipse(c1, Width - 150, -70, 220, 220);
                g.FillEllipse(c1, Width - 260, 40, 150, 150);
            }

            Rectangle logo = new Rectangle(32, 28, 64, 64);
            using (GraphicsPath p = UI.Round(logo, 18))
            using (SolidBrush fill = new SolidBrush(Color.FromArgb(46, 255, 255, 255)))
            using (Pen pen = new Pen(Color.FromArgb(90, 255, 255, 255), 1.5f))
            {
                g.FillPath(fill, p);
                g.DrawPath(pen, p);
            }
            TextRenderer.DrawText(g, "TH", new Font("Segoe UI Semibold", 20F), logo, Color.White,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);

            TextRenderer.DrawText(g, "ToolHub", new Font("Segoe UI Semibold", 26F), new Point(112, 22), Color.White,
                TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, "QA komandası üçün alətlər toplusu", new Font("Segoe UI", 10.5F), new Point(115, 68),
                Color.FromArgb(203, 213, 225), TextFormatFlags.NoPadding);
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
            Color c = !Enabled ? Color.FromArgb(148, 163, 184) : (over || down) ? Hover : Fill;
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath p = UI.Round(r, 14))
            using (SolidBrush b = new SolidBrush(c))
                g.FillPath(b, p);
            TextRenderer.DrawText(g, Text, Font, ClientRectangle, Enabled ? TextColor : Color.White,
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
                using (LinearGradientBrush b = new LinearGradientBrush(fill, UI.Accent, Color.FromArgb(14, 165, 233), 0f))
                    g.FillPath(b, p);
            }
        }
    }

    // ---------- step list with status icons ----------
    class StepsPanel : Control
    {
        public string[] Names;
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
                f.Dispose();
            }
        }
    }

    // ---------- main window ----------
    class MainForm : Form
    {
        static readonly string[] StepNames = new string[]
        {
            "Mühit yoxlanılır",
            "Git",
            "Python",
            "ToolHub yüklənir",
            "Asılılıqlar və tənzimləmə"
        };

        readonly HeaderPanel header = new HeaderPanel();
        readonly Label lblDir = new Label();
        readonly InputBox inputDir = new InputBox();
        readonly RoundButton btnBrowse = new RoundButton();
        readonly StepsPanel steps = new StepsPanel();
        readonly SlimBar bar = new SlimBar();
        readonly Label lblStatus = new Label();
        readonly LinkLabel lnkLog = new LinkLabel();
        readonly TextBox txtLog = new TextBox();
        readonly Label card = new Label();
        readonly Label footer = new Label();
        readonly RoundButton btnMain = new RoundButton();
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        readonly string logFile = Path.Combine(Path.GetTempPath(), "toolhub-setup.log");

        Process proc;
        bool running, finishedOk, failed, logVisible, doneMode;
        int stage = -1;
        float target;

        public MainForm()
        {
            Text = "ToolHub Quraşdırma";
            ClientSize = new Size(640, 534);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = UI.Bg;
            Font = new Font("Segoe UI", 9.5F);
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            header.SetBounds(0, 0, 640, 120);

            lblDir.Text = "Quraşdırma qovluğu";
            lblDir.Font = new Font("Segoe UI Semibold", 9.5F);
            lblDir.ForeColor = UI.Muted;
            lblDir.SetBounds(30, 138, 300, 20);

            inputDir.SetBounds(30, 162, 450, 38);
            inputDir.Box.Text = DefaultDir();

            btnBrowse.Text = "Seç...";
            btnBrowse.Fill = UI.Line;
            btnBrowse.Hover = Color.FromArgb(203, 213, 225);
            btnBrowse.TextColor = UI.Ink;
            btnBrowse.SetBounds(490, 162, 120, 38);
            btnBrowse.Click += OnBrowse;

            steps.Names = StepNames;
            steps.States = new int[StepNames.Length];
            steps.SetBounds(30, 218, 580, StepNames.Length * 34);

            bar.SetBounds(30, 396, 580, 8);

            lblStatus.ForeColor = UI.Muted;
            lblStatus.AutoEllipsis = true;
            lblStatus.Text = "Hazırdır. \"Quraşdır\" düyməsinə basın.";
            lblStatus.SetBounds(30, 412, 580, 20);

            lnkLog.Text = "Ətraflı göstər";
            lnkLog.LinkColor = UI.Accent;
            lnkLog.ActiveLinkColor = UI.AccentDark;
            lnkLog.LinkBehavior = LinkBehavior.HoverUnderline;
            lnkLog.SetBounds(30, 438, 200, 20);
            lnkLog.LinkClicked += delegate { logVisible = !logVisible; ApplyLayout(); };

            txtLog.Multiline = true;
            txtLog.ReadOnly = true;
            txtLog.ScrollBars = ScrollBars.Vertical;
            txtLog.BorderStyle = BorderStyle.None;
            txtLog.Font = new Font("Consolas", 8.5F);
            txtLog.BackColor = UI.Ink;
            txtLog.ForeColor = Color.FromArgb(203, 213, 225);
            txtLog.Visible = false;

            card.BackColor = Color.FromArgb(240, 253, 244);
            card.ForeColor = Color.FromArgb(20, 83, 45);
            card.Padding = new Padding(16, 12, 16, 12);
            card.Font = new Font("Segoe UI", 10F);
            card.Visible = false;

            footer.Text = "Said Gaziyev tərəfindən hazırlanıb";
            footer.ForeColor = Color.FromArgb(148, 163, 184);
            footer.Font = new Font("Segoe UI", 8.5F);

            btnMain.Text = "Quraşdır";
            btnMain.Click += OnMainClick;

            Controls.AddRange(new Control[] { header, lblDir, inputDir, btnBrowse, steps, bar, lblStatus, lnkLog, txtLog, card, footer, btnMain });
            ApplyLayout();

            timer.Interval = 30;
            timer.Tick += OnTick;
            timer.Start();
            FormClosing += OnFormClosing;
        }

        // ---- layout ----
        void ApplyLayout()
        {
            int bottom;
            if (doneMode)
            {
                bar.Visible = false; lblStatus.Visible = false; lnkLog.Visible = false; txtLog.Visible = false;
                card.Visible = true;
                card.SetBounds(30, 396, 580, 118);
                bottom = 534;
            }
            else
            {
                card.Visible = false;
                bar.Visible = true; lblStatus.Visible = true; lnkLog.Visible = true;
                lnkLog.Text = logVisible ? "Ətraflı gizlət" : "Ətraflı göstər";
                if (logVisible)
                {
                    txtLog.Visible = true;
                    txtLog.SetBounds(30, 466, 580, 170);
                    bottom = 656;
                }
                else
                {
                    txtLog.Visible = false;
                    bottom = 474;
                }
            }
            btnMain.SetBounds(430, bottom, 180, 46);
            footer.SetBounds(30, bottom + 14, 380, 20);
            ClientSize = new Size(640, bottom + 46 + 24);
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

        void OnBrowse(object sender, EventArgs e)
        {
            using (FolderBrowserDialog d = new FolderBrowserDialog())
            {
                d.Description = "ToolHub üçün qovluq seçin (yolda boşluq olmasın)";
                if (d.ShowDialog(this) == DialogResult.OK)
                    inputDir.Box.Text = Path.Combine(d.SelectedPath, "toolhub");
            }
        }

        // ---- animation ----
        void OnTick(object sender, EventArgs e)
        {
            bool dirty = false;
            if (running)
            {
                steps.Angle = (steps.Angle + 12) % 360;
                steps.Invalidate();
            }
            if (Math.Abs(bar.Value - target) > 0.05f)
            {
                bar.Value += (target - bar.Value) * 0.07f;
                dirty = true;
            }
            if (dirty) bar.Invalidate();
        }

        // ---- steps / progress ----
        void SetStage(int s, string text)
        {
            if (s > stage) stage = s;
            for (int i = 0; i < steps.States.Length; i++)
                steps.States[i] = i < stage ? 2 : (i == stage ? 1 : 0);
            switch (stage)
            {
                case 0: target = 4; break;
                case 1: target = 12; break;
                case 2: target = 30; break;
                case 3: target = 50; break;
                default: target = 55; break;
            }
            lblStatus.ForeColor = UI.Muted;
            lblStatus.Text = text;
            steps.Invalidate();
        }

        void Track(string line)
        {
            if (line.StartsWith("== "))
            {
                string t = line.Substring(3);
                if (t.StartsWith("Checking")) SetStage(0, "Mühit yoxlanılır...");
                else if (t.StartsWith("Installing portable Git")) SetStage(1, "Git quraşdırılır...");
                else if (t.StartsWith("Installing Python")) SetStage(2, "Python quraşdırılır... bir neçə dəqiqə çəkə bilər");
                else if (t.StartsWith("Cloning") || t.StartsWith("Repo already")) SetStage(3, "ToolHub yüklənir... (GitHub girişi brauzerdə açıla bilər)");
                else if (t.StartsWith("Running setup.bat")) SetStage(4, "Asılılıqlar quraşdırılır...");
            }
            else if (stage == 4 && line.StartsWith("[") && line.IndexOf('/') > 0 && line.IndexOf('/') < line.IndexOf(']'))
            {
                int n, m;
                int slash = line.IndexOf('/');
                int close = line.IndexOf(']');
                if (int.TryParse(line.Substring(1, slash - 1), out n) && int.TryParse(line.Substring(slash + 1, close - slash - 1), out m) && m > 0)
                    target = 55 + 42f * n / m;
                lblStatus.Text = line;
            }
        }

        // ---- run ----
        void OnMainClick(object sender, EventArgs e)
        {
            if (finishedOk)
            {
                try { Process.Start("explorer.exe", "\"" + inputDir.Box.Text.Trim().TrimEnd('\\') + "\""); } catch { }
                return;
            }
            Start();
        }

        void Start()
        {
            string dir = inputDir.Box.Text.Trim().TrimEnd('\\');
            if (dir.Length == 0)
            {
                MessageBox.Show(this, "Qovluq yolunu yazın.", "ToolHub", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (dir.IndexOf(' ') >= 0 &&
                MessageBox.Show(this, "Yolda boşluq var. OCM agent belə yolda işləməyə bilər. Yenə də davam edilsin?",
                    "ToolHub", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;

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
                MessageBox.Show(this, "Skript hazırlana bilmədi: " + ex.Message, "ToolHub", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            Encoding oem = Encoding.GetEncoding(System.Globalization.CultureInfo.CurrentCulture.TextInfo.OEMCodePage);
            ProcessStartInfo psi = new ProcessStartInfo("powershell.exe",
                "-NoProfile -ExecutionPolicy Bypass -File \"" + ps1 + "\" -Dir \"" + dir + "\"");
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.RedirectStandardInput = true;
            psi.StandardOutputEncoding = oem;
            psi.StandardErrorEncoding = oem;
            psi.EnvironmentVariables["TOOLHUB_NOPAUSE"] = "1";

            txtLog.Clear();
            failed = false;
            stage = -1;
            bar.Value = 0;
            target = 2;
            for (int i = 0; i < steps.States.Length; i++) steps.States[i] = 0;
            steps.States[0] = 1;
            steps.Invalidate();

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
                MessageBox.Show(this, "PowerShell başlamadı: " + ex.Message, "ToolHub", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            p.StandardInput.Close();   // a prompt must fail instead of hanging the window
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
            proc = p;
            running = true;
            SetBusy(true);
            lblStatus.ForeColor = UI.Muted;
            lblStatus.Text = "Quraşdırma başladı...";

            Thread t = new Thread(delegate ()
            {
                p.WaitForExit();
                int code = p.ExitCode;
                try { BeginInvoke(new Action(delegate { Done(code); })); } catch { }
            });
            t.IsBackground = true;
            t.Start();
        }

        void OnLine(object sender, DataReceivedEventArgs e)
        {
            if (e.Data == null) return;
            string line = e.Data;
            try { File.AppendAllText(logFile, line + Environment.NewLine); } catch { }
            try
            {
                BeginInvoke(new Action(delegate
                {
                    txtLog.AppendText(line + Environment.NewLine);
                    Track(line);
                }));
            }
            catch { }
        }

        void Done(int code)
        {
            running = false;
            SetBusy(false);
            if (code == 0)
            {
                finishedOk = true;
                for (int i = 0; i < steps.States.Length; i++) steps.States[i] = 2;
                steps.Invalidate();
                target = 100;
                bar.Value = 100;
                doneMode = true;
                card.Text = "Hazırdır! ToolHub quraşdırıldı.\n\n" +
                            "1.  src\\secrets.env faylını öz məlumatlarınızla doldurun (Notepad açılıb).\n" +
                            "2.  Kiro-da File > Open Folder ilə ToolHub qovluğunu açın.\n" +
                            "3.  Kiro-nu yenidən başladın.";
                btnMain.Text = "Qovluğu aç";
                ApplyLayout();
            }
            else
            {
                failed = true;
                int s = stage < 0 ? 0 : stage;
                for (int i = 0; i < steps.States.Length; i++)
                    steps.States[i] = i < s ? 2 : (i == s ? 3 : 0);
                steps.Invalidate();
                lblStatus.ForeColor = UI.Err;
                lblStatus.Text = "Xəta (kod " + code + "). VPN və GitHub girişini yoxlayın. Jurnal: " + logFile;
                btnMain.Text = "Yenidən cəhd et";
                logVisible = true;
                ApplyLayout();
            }
        }

        void SetBusy(bool busy)
        {
            btnMain.Enabled = !busy;
            btnMain.Text = busy ? "Quraşdırılır..." : "Quraşdır";
            btnBrowse.Enabled = !busy;
            inputDir.Box.Enabled = !busy;
            inputDir.Invalidate();
        }

        void OnFormClosing(object sender, FormClosingEventArgs e)
        {
            if (!running) return;
            if (MessageBox.Show(this, "Quraşdırma davam edir. Dayandırılsın?", "ToolHub",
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
