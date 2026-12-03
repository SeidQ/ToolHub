// toolhub Setup - small WinForms wrapper around bootstrap.ps1 (embedded as a resource).
// Build: installer\build.ps1 (uses the C# compiler that ships with Windows, nothing to install).
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("toolhub Setup")]
[assembly: AssemblyProduct("toolhub")]
[assembly: AssemblyCompany("Said Gaziyev")]
[assembly: AssemblyDescription("toolhub quraşdırıcısı")]
[assembly: AssemblyVersion("1.0.0.0")]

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

    class MainForm : Form
    {
        readonly TextBox txtDir = new TextBox();
        readonly TextBox txtLog = new TextBox();
        readonly Button btnBrowse = new Button();
        readonly Button btnInstall = new Button();
        readonly Button btnClose = new Button();
        readonly ProgressBar bar = new ProgressBar();
        readonly Label lblStatus = new Label();
        readonly string logFile = Path.Combine(Path.GetTempPath(), "toolhub-setup.log");

        Process proc;
        bool running;
        bool finishedOk;

        public MainForm()
        {
            Text = "toolhub Quraşdırma";
            ClientSize = new Size(560, 470);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 9F);

            Label title = new Label();
            title.Text = "toolhub";
            title.Font = new Font("Segoe UI", 20F, FontStyle.Bold);
            title.SetBounds(20, 12, 520, 40);

            Label sub = new Label();
            sub.Text = "QA komandası üçün MCP alətləri. Git, Python və bütün asılılıqlar avtomatik quraşdırılır. Admin hüququ lazım deyil.";
            sub.SetBounds(22, 56, 516, 38);

            Label lblDir = new Label();
            lblDir.Text = "Quraşdırma qovluğu:";
            lblDir.SetBounds(22, 102, 300, 18);

            txtDir.SetBounds(22, 122, 410, 24);
            txtDir.Text = DefaultDir();

            btnBrowse.Text = "Seç...";
            btnBrowse.SetBounds(442, 120, 96, 27);
            btnBrowse.Click += OnBrowse;

            bar.SetBounds(22, 160, 516, 16);
            bar.Style = ProgressBarStyle.Marquee;
            bar.MarqueeAnimationSpeed = 30;
            bar.Visible = false;

            lblStatus.SetBounds(22, 182, 516, 18);
            lblStatus.Text = "Hazırdır. \"Quraşdır\" düyməsinə basın.";

            txtLog.SetBounds(22, 206, 516, 188);
            txtLog.Multiline = true;
            txtLog.ReadOnly = true;
            txtLog.ScrollBars = ScrollBars.Vertical;
            txtLog.Font = new Font("Consolas", 8.5F);
            txtLog.BackColor = Color.White;

            Label footer = new Label();
            footer.Text = "Said Gaziyev tərəfindən hazırlanıb";
            footer.ForeColor = Color.Gray;
            footer.SetBounds(22, 432, 300, 20);

            btnInstall.Text = "Quraşdır";
            btnInstall.SetBounds(330, 420, 100, 32);
            btnInstall.Click += OnInstallClick;

            btnClose.Text = "Bağla";
            btnClose.SetBounds(438, 420, 100, 32);
            btnClose.Click += delegate { Close(); };

            Controls.AddRange(new Control[] { title, sub, lblDir, txtDir, btnBrowse, bar, lblStatus, txtLog, footer, btnInstall, btnClose });
            AcceptButton = btnInstall;
            FormClosing += OnFormClosing;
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
                d.Description = "toolhub üçün qovluq seçin (yolda boşluq olmasın)";
                if (d.ShowDialog(this) == DialogResult.OK)
                    txtDir.Text = Path.Combine(d.SelectedPath, "toolhub");
            }
        }

        void OnInstallClick(object sender, EventArgs e)
        {
            if (finishedOk)
            {
                try { Process.Start("explorer.exe", "\"" + txtDir.Text.TrimEnd('\\') + "\""); } catch { }
                return;
            }
            Start();
        }

        void Start()
        {
            string dir = txtDir.Text.Trim().TrimEnd('\\');
            if (dir.Length == 0)
            {
                MessageBox.Show(this, "Qovluq yolunu yazın.", "toolhub", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (dir.IndexOf(' ') >= 0 &&
                MessageBox.Show(this, "Yolda boşluq var. OCM agent belə yolda işləməyə bilər. Yenə də davam edilsin?",
                    "toolhub", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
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
                MessageBox.Show(this, "Skript hazırlana bilmədi: " + ex.Message, "toolhub", MessageBoxButtons.OK, MessageBoxIcon.Error);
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
                MessageBox.Show(this, "PowerShell başlamadı: " + ex.Message, "toolhub", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            p.StandardInput.Close();   // a prompt must fail instead of hanging the window
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
            proc = p;
            running = true;
            SetBusy(true);
            lblStatus.Text = "Quraşdırma gedir... bir neçə dəqiqə çəkə bilər.";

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
                    if (line.StartsWith("== ")) lblStatus.Text = line.Substring(3);
                    else if (line.StartsWith("[") && line.IndexOf(']') > 0 && line.IndexOf('/') > 0 && line.IndexOf('/') < line.IndexOf(']'))
                        lblStatus.Text = line;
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
                lblStatus.Text = "Hazırdır!";
                btnInstall.Text = "Qovluğu aç";
                MessageBox.Show(this,
                    "Quraşdırma tamamlandı.\n\n" +
                    "Növbəti addımlar:\n" +
                    "1. src\\secrets.env faylını öz məlumatlarınızla doldurun (açılan Notepad pəncərəsi).\n" +
                    "2. Kiro-da File > Open Folder ilə toolhub qovluğunu açın.\n" +
                    "3. Kiro-nu yenidən başladın.",
                    "toolhub", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            else
            {
                lblStatus.Text = "Xəta baş verdi (kod " + code + ").";
                btnInstall.Text = "Yenidən cəhd et";
                MessageBox.Show(this,
                    "Quraşdırma uğursuz oldu. Jurnalın son sətirlərinə baxın.\n\n" +
                    "VPN-in qoşulu və GitHub-da repo-ya girişinizin olduğunu yoxlayın.\n" +
                    "Jurnal faylı: " + logFile,
                    "toolhub", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        void SetBusy(bool busy)
        {
            bar.Visible = busy;
            btnInstall.Enabled = !busy;
            btnBrowse.Enabled = !busy;
            txtDir.Enabled = !busy;
        }

        void OnFormClosing(object sender, FormClosingEventArgs e)
        {
            if (!running) return;
            if (MessageBox.Show(this, "Quraşdırma davam edir. Dayandırılsın?", "toolhub",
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
