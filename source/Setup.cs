// All Sheba Video Downloader Setup - one double-click installs the app and opens it.
// The app and its helper tools travel inside this exe (see build.ps1), so no download is needed.
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("All Sheba Video Downloader Setup")]
[assembly: AssemblyProduct("All Sheba Video Downloader")]
[assembly: AssemblyVersion("1.1.0.0")]

class Setup : Form
{
    const string AppName = "All Sheba Video Downloader";
    static readonly string Dir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AllShebaVideoDownloader");
    static readonly string Exe = Path.Combine(Dir, "AllShebaVideoDownloader.exe");

    Label text = new Label();
    ProgressBar bar = new ProgressBar();

    [STAThread]
    static void Main()
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        if (!Environment.Is64BitOperatingSystem || Environment.OSVersion.Version.Major < 10)
        {
            MessageBox.Show(AppName + " needs 64-bit Windows 10 or 11.", AppName,
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        Application.Run(new Setup());
    }

    Setup()
    {
        Text = AppName + " Setup";
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch (Exception) { }
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Segoe UI", 10f);
        BackColor = Color.White;
        ClientSize = new Size(440, 120);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        text.SetBounds(24, 22, 392, 44);
        text.Text = "Installing " + AppName + "...\nIt will open by itself when it is ready.";
        bar.SetBounds(24, 76, 392, 16);
        Controls.Add(text); Controls.Add(bar);
        Shown += delegate { Thread th = new Thread(Work); th.IsBackground = true; th.Start(); };
    }

    void Work()
    {
        try
        {
            Directory.CreateDirectory(Dir);
            WriteApp();
            UnpackTools(Path.Combine(Dir, "bin"));
            using (Process p = Process.Start(Exe, "/register"))
            {
                p.WaitForExit();
                if (p.ExitCode != 0) throw new Exception("The Desktop icon could not be made.");
            }
            Process.Start(Exe);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            Ask("Setup did not finish: " + ex.Message, MessageBoxButtons.OK);
        }
        try { Invoke((MethodInvoker)Close); } catch (InvalidOperationException) { }
    }

    DialogResult Ask(string message, MessageBoxButtons buttons)
    {
        return (DialogResult)Invoke((Func<DialogResult>)delegate
        {
            return MessageBox.Show(this, message, Text, buttons, MessageBoxIcon.Warning);
        });
    }

    static Stream Resource(string name) { return Assembly.GetExecutingAssembly().GetManifestResourceStream(name); }

    void WriteApp()
    {
        while (true)
        {
            try
            {
                using (Stream s = Resource("app.exe"))
                using (FileStream f = File.Create(Exe)) s.CopyTo(f);
                return;
            }
            catch (Exception)
            {
                // Windows locks the file while an earlier copy of the app is open.
                if (Process.GetProcessesByName("AllShebaVideoDownloader").Length == 0) throw;
            }
            if (Ask(AppName + " is open. Please close it, then press Retry.", MessageBoxButtons.RetryCancel) != DialogResult.Retry)
                throw new OperationCanceledException();
        }
    }

    void UnpackTools(string bin)
    {
        string root = Path.GetFullPath(bin) + "\\";
        using (ZipArchive zip = new ZipArchive(Resource("tools.zip"), ZipArchiveMode.Read))
        {
            long total = 0, done = 0;
            foreach (ZipArchiveEntry e in zip.Entries) total += e.Length;
            byte[] buf = new byte[1 << 20];
            int shown = -1;
            foreach (ZipArchiveEntry e in zip.Entries)
            {
                string path = Path.GetFullPath(Path.Combine(root, e.FullName));
                if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new Exception("Bad file name in setup.");
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                using (Stream s = e.Open())
                using (FileStream f = File.Create(path))
                {
                    int n;
                    while ((n = s.Read(buf, 0, buf.Length)) > 0)
                    {
                        f.Write(buf, 0, n);
                        done += n;
                        int pct = (int)(done * 100 / total);
                        if (pct == shown) continue;
                        shown = pct;
                        BeginInvoke((MethodInvoker)delegate { bar.Value = pct; });
                    }
                }
            }
        }
    }
}
