// The window: "Cleaning..." while it works, then the same window becomes the result dialog.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace OneClickCleaner
{
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            bool first;
            using (new Mutex(true, "OneClickCleaner.SingleInstance", out first))
            {
                if (!first) return; // a second click while it is working does nothing
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new MainForm(args.Contains("/dry")));
            }
        }
    }

    public class MainForm : Form
    {
        static readonly Color Ink = Color.FromArgb(24, 32, 38);
        static readonly Color Muted = Color.FromArgb(98, 110, 118);
        static readonly Color Accent = Color.FromArgb(0, 122, 108);

        readonly bool dryRun;
        readonly TableLayoutPanel body;
        bool working;

        public MainForm(bool dryRun)
        {
            this.dryRun = dryRun;
            Text = "One-Click Cleaner";
            Font = new Font("Segoe UI", 10f);
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96f, 96f);
            BackColor = Color.White;
            ForeColor = Ink;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch (Exception) { }

            body = new TableLayoutPanel
            {
                ColumnCount = 2,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(28, 22, 28, 22)
            };
            Controls.Add(body);
            ShowWorking();
        }

        protected override async void OnShown(EventArgs e)
        {
            base.OnShown(e);
            working = true;
            List<Result> results = null;
            string error = null;
            try { results = await Task.Run(() => new Cleaner(Places.Real(), dryRun).Run()); }
            catch (Exception ex) { error = (ex.InnerException ?? ex).Message; }
            working = false;

            if (error != null)
            {
                WriteLog("FAILED: " + error);
                MessageBox.Show(this, "Cleaning stopped early.\n\n" + error, Text,
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                Close();
                return;
            }
            WriteLog(Describe(results));
            ShowResults(results, RecycleBinSize(), DriveFree());
            Activate();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (working && e.CloseReason == CloseReason.UserClosing) e.Cancel = true;
            base.OnFormClosing(e);
        }

        void ShowWorking()
        {
            AddWide(MakeLabel(dryRun ? "Checking..." : "Cleaning...", 16f, Ink, true), 0);
            AddWide(MakeLabel("Usually under a minute. Your files are not touched.", 10f, Muted, false), 4);
            AddWide(new ProgressBar { Style = ProgressBarStyle.Marquee, Width = 380, Height = 6 }, 16);
        }

        public void ShowResults(List<Result> results, long recycleBin, long driveFree)
        {
            long total = results.Sum(r => r.Freed);
            SuspendLayout();
            body.SuspendLayout();
            foreach (Control c in body.Controls.Cast<Control>().ToList()) c.Dispose();
            body.Controls.Clear();

            string headline = total < 1024 * 1024 ? "Already clean"
                : Pretty(total) + (dryRun ? " can be freed" : " freed");
            AddWide(MakeLabel(headline, 22f, Accent, true), 0);
            AddWide(MakeLabel("C: drive has " + Pretty(driveFree) + " free" + (dryRun ? "." : " now."), 10f, Muted, false), 0);

            int top = 16;
            foreach (Result r in results.Where(x => x.Freed >= 1024 * 1024).OrderByDescending(x => x.Freed))
            {
                AddRow(r.Name, Pretty(r.Freed), top);
                top = 6;
            }

            top = 18;
            foreach (Result r in results.Where(x => x.OpenApp != null && x.Kept >= 1024 * 1024))
            {
                AddWide(MakeLabel(WhySkipped(r) + " Its " + Pretty(r.Kept) + " cache stayed.", 10f, Ink, false), top);
                top = 8;
            }
            foreach (Result r in results.Where(x => x.ClosedApp != null))
            {
                AddWide(MakeLabel(r.ClosedApp + " was running in the background with no window, so it was closed first.",
                    10f, Muted, false), top);
                top = 8;
            }
            if (recycleBin >= 1024 * 1024)
            {
                var link = new LinkLabel
                {
                    Text = "Recycle Bin holds " + Pretty(recycleBin) + ", not emptied. Open it",
                    AutoSize = true,
                    MaximumSize = new Size(380, 0),
                    LinkColor = Accent,
                    ActiveLinkColor = Ink
                };
                link.LinkArea = new LinkArea(link.Text.Length - 7, 7);
                link.LinkClicked += (s, e) => Process.Start("explorer.exe", "shell:RecycleBinFolder");
                AddWide(link, top);
            }

            var ok = new Button
            {
                Text = "OK",
                Size = new Size(96, 34),
                Anchor = AnchorStyles.Right,
                BackColor = Accent,
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat
            };
            ok.FlatAppearance.BorderSize = 0;
            ok.Click += (s, e) => Close();
            AddWide(ok, 22);
            AcceptButton = ok;
            CancelButton = ok;

            float scale = DeviceDpi / 96f;
            if (scale != 1f) foreach (Control c in body.Controls) ScaleControl(c, scale);
            body.ResumeLayout(true);
            ResumeLayout(true);
            CenterToScreen();
            ok.Focus();
        }

        static string WhySkipped(Result r)
        {
            if (r.State == AppState.Open) return r.OpenApp + " is open. Close its windows and run this again.";
            if (r.State == AppState.Automated) return "Another program is using " + r.OpenApp + ".";
            return r.OpenApp + " is still running in the background and did not close.";
        }

        // Controls added after the window is up miss WinForms' own DPI scaling, so do it by hand.
        static void ScaleControl(Control c, float scale)
        {
            Padding m = c.Margin;
            c.Margin = new Padding((int)(m.Left * scale), (int)(m.Top * scale), (int)(m.Right * scale), (int)(m.Bottom * scale));
            if (c.MaximumSize.Width > 0) c.MaximumSize = new Size((int)(c.MaximumSize.Width * scale), 0);
            if (!c.AutoSize) c.Size = new Size((int)(c.Width * scale), (int)(c.Height * scale));
        }

        static Label MakeLabel(string text, float size, Color color, bool bold)
        {
            return new Label
            {
                Text = text,
                AutoSize = true,
                MaximumSize = new Size(380, 0),
                ForeColor = color,
                Font = new Font(bold ? "Segoe UI Semibold" : "Segoe UI", size)
            };
        }

        void AddWide(Control c, int top)
        {
            c.Margin = new Padding(0, top, 0, 0);
            int row = body.RowCount++;
            body.Controls.Add(c, 0, row);
            body.SetColumnSpan(c, 2);
        }

        void AddRow(string name, string value, int top)
        {
            int row = body.RowCount++;
            Label left = MakeLabel(name, 10f, Ink, false);
            Label right = MakeLabel(value, 10f, Ink, true);
            left.Margin = new Padding(0, top, 120, 0);
            right.Margin = new Padding(0, top, 0, 0);
            right.Anchor = AnchorStyles.Right;
            body.Controls.Add(left, 0, row);
            body.Controls.Add(right, 1, row);
        }

        // ---- log and numbers -----------------------------------------------------------------

        public static string Pretty(long bytes)
        {
            double mb = bytes / 1048576.0;
            return mb >= 1024 ? (mb / 1024).ToString("0.0") + " GB" : mb.ToString("0") + " MB";
        }

        static long DriveFree()
        {
            return new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory)).AvailableFreeSpace;
        }

        string Describe(List<Result> results)
        {
            var b = new StringBuilder((dryRun ? "DRY RUN, nothing deleted. Would free " : "Freed ")
                + Pretty(results.Sum(r => r.Freed)));
            foreach (Result r in results)
                b.Append("\r\n    " + r.Name + ": " + Pretty(r.Freed) + ", " + r.Files + " files"
                    + (r.OpenApp != null ? ", skipped " + Pretty(r.Kept) + ". " + WhySkipped(r) : "")
                    + (r.ClosedApp != null ? ", closed background " + r.ClosedApp + " first" : "")
                    + (r.Busy > 0 ? ", " + r.Busy + " in use and left alone" : ""));
            return b.ToString();
        }

        static void WriteLog(string text)
        {
            try
            {
                File.AppendAllText(Path.Combine(Application.StartupPath, "log.txt"),
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + text + "\r\n");
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        [StructLayout(LayoutKind.Sequential)]
        struct BinInfo { public int Size; public long Bytes; public long Items; }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHQueryRecycleBin(string root, ref BinInfo info);

        static long RecycleBinSize()
        {
            var info = new BinInfo { Size = Marshal.SizeOf(typeof(BinInfo)) };
            return SHQueryRecycleBin(null, ref info) == 0 ? info.Bytes : 0;
        }
    }
}
