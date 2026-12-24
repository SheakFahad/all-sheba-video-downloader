// All Sheba Video Downloader - a small window around the open-source yt-dlp tool.
// Build with build.ps1 (uses the C# compiler that ships with Windows).
using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("All Sheba Video Downloader")]
[assembly: AssemblyProduct("All Sheba Video Downloader")]
[assembly: AssemblyVersion("1.1.0.0")]

public static class App
{
    public const string Name = "All Sheba Video Downloader";
    const string Id = "AllShebaVideoDownloader";
    const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + Id;

    public static string DataDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Id);
    public static string BinDir { get { return Path.Combine(DataDir, "bin"); } }
    static string InstalledExe { get { return Path.Combine(DataDir, Id + ".exe"); } }

    [STAThread]
    static void Main(string[] args)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        if (args.Length > 0 && args[0] == "/uninstall") { Uninstall(); return; }
        if (args.Length > 0 && args[0] == "/register")
        {
            try { Register(); } catch (Exception) { Environment.ExitCode = 1; }
            return;
        }
        Application.Run(new MainForm());
    }

    static string[] Shortcuts()
    {
        return new[] {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Name + ".lnk"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), Name + ".lnk")
        };
    }

    // Setup.exe unpacks the files, then calls this to add the icons and the entry in Installed apps.
    static void Register()
    {
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        foreach (string link in Shortcuts())
        {
            dynamic s = shell.CreateShortcut(link);
            s.TargetPath = InstalledExe;
            s.WorkingDirectory = DataDir;
            s.Save();
        }
        using (RegistryKey k = Registry.CurrentUser.CreateSubKey(UninstallKey))
        {
            k.SetValue("DisplayName", Name);
            k.SetValue("DisplayVersion", "1.1");
            k.SetValue("DisplayIcon", InstalledExe);
            k.SetValue("UninstallString", "\"" + InstalledExe + "\" /uninstall");
            k.SetValue("NoModify", 1);
            k.SetValue("NoRepair", 1);
        }
    }

    static void Uninstall()
    {
        if (MessageBox.Show("Remove " + Name + " from this PC?\n\nYour downloaded videos will not be deleted.",
            Name, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        foreach (string link in Shortcuts()) try { File.Delete(link); } catch (Exception) { }
        Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false);
        try { if (Directory.Exists(BinDir)) Directory.Delete(BinDir, true); } catch (Exception) { }
        // The running exe cannot delete itself, so let cmd remove the app folder just after exit.
        ProcessStartInfo p = new ProcessStartInfo("cmd.exe",
            "/c ping -n 3 127.0.0.1 >nul & rd /s /q \"" + DataDir + "\"");
        p.CreateNoWindow = true; p.UseShellExecute = false;
        p.WorkingDirectory = Path.GetTempPath();
        Process.Start(p);
    }
}

public class Engine
{
    const string YtReleases = "https://github.com/yt-dlp/yt-dlp/releases/";
    const string FfSite = "https://www.gyan.dev/ffmpeg/builds/";
    const string FfMirror = "https://github.com/GyanD/codexffmpeg/releases/download/";
    const string DenoUrl = "https://github.com/denoland/deno/releases/latest/download/deno-x86_64-pc-windows-msvc.zip";

    // Shared by every window of the app, so two of them never change the tools at the same time.
    static readonly Mutex toolLock = new Mutex(false, "AllShebaVideoDownloader.tools");

    static Engine() { ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12; }

    public Action<string, double> Status = delegate { };   // text, percent (-1 = unknown)
    volatile bool cancelled;
    Process current;

    public string SavedFile;
    public string LastError;

    static string Bin(string f) { return Path.Combine(App.BinDir, f); }

    public void Cancel()
    {
        cancelled = true;
        Process p = current;
        if (p == null) return;
        try
        {
            // yt-dlp starts child processes, so end the whole tree.
            ProcessStartInfo k = new ProcessStartInfo("taskkill.exe", "/T /F /PID " + p.Id);
            k.CreateNoWindow = true; k.UseShellExecute = false;
            Process.Start(k);
        }
        catch (Exception) { }
    }

    public void ThrowIfCancelled() { if (cancelled) throw new OperationCanceledException(); }

    // ---- helper tools (Setup.exe brings them; anything missing is downloaded) ----

    // yt-dlp sits in bin\yt-dlp-<version>\. This unpacked build starts seconds faster than the single
    // exe, which unpacks itself on every run. "ready" is written last, so a half-finished copy is ignored.
    static string YtExe()
    {
        string best = null;
        if (Directory.Exists(App.BinDir))
            foreach (string d in Directory.GetDirectories(App.BinDir, "yt-dlp-*"))
                if (File.Exists(Path.Combine(d, "ready")) && string.CompareOrdinal(d, best) > 0) best = d;
        return best == null ? null : Path.Combine(best, "yt-dlp.exe");
    }

    public static bool ToolsReady
    {
        get
        {
            return YtExe() != null && File.Exists(Bin("ffmpeg.exe")) && File.Exists(Bin("ffprobe.exe"))
                && File.Exists(Bin("deno.exe"));
        }
    }

    public void Prepare(bool forceUpdate)
    {
        Status("Getting ready...", -1);
        try { while (!toolLock.WaitOne(200)) ThrowIfCancelled(); }
        catch (AbandonedMutexException) { }   // another window closed half-way; the lock is ours now
        try { EnsureTools(); CheckForUpdate(forceUpdate); }
        finally { toolLock.ReleaseMutex(); }
    }

    void EnsureTools()
    {
        Directory.CreateDirectory(App.BinDir);
        if (YtExe() == null) InstallYt(LatestYtVersion(), "First-time setup 1/3: yt-dlp");
        if (!File.Exists(Bin("ffmpeg.exe")) || !File.Exists(Bin("ffprobe.exe")))
        {
            // GitHub has the same file as gyan.dev and is many times faster. The checksum comes from gyan.dev.
            string v = GetText(FfSite + "release-version").Trim();
            if (!Regex.IsMatch(v, @"^\d+(\.\d+)*$")) throw new Exception("Could not read the latest ffmpeg version.");
            FetchZip(FfMirror + v + "/ffmpeg-" + v + "-essentials_build.zip",
                FfSite + "ffmpeg-release-essentials.zip.sha256", "First-time setup 2/3: ffmpeg", "ffmpeg.exe", "ffprobe.exe");
        }
        if (!File.Exists(Bin("deno.exe")))
            FetchZip(DenoUrl, DenoUrl + ".sha256sum", "First-time setup 3/3: YouTube support", "deno.exe");
    }

    static string LatestYtVersion()
    {
        HttpWebRequest r = NewRequest(YtReleases + "latest");
        r.Method = "HEAD";
        r.AllowAutoRedirect = false;   // the redirect target ends with the version
        using (WebResponse resp = r.GetResponse())
        {
            string to = resp.Headers["Location"] ?? "";
            string v = to.Substring(to.LastIndexOf('/') + 1);
            if (!Regex.IsMatch(v, @"^\d{4}\.\d\d\.\d\d(\.\d+)?$")) throw new Exception("Could not read the latest yt-dlp version.");
            return v;
        }
    }

    void InstallYt(string version, string label)
    {
        string url = YtReleases + "download/" + version + "/";
        string zip = Bin("yt-dlp.zip.part"), dir = Bin("yt-dlp-" + version);
        Fetch(url + "yt-dlp_win.zip", zip, label);
        string sum = null;
        foreach (string line in GetText(url + "SHA2-256SUMS").Split('\n'))
            if (line.Trim().EndsWith(" yt-dlp_win.zip")) sum = line;
        Verify(zip, sum);
        Status(label + " (unpacking)", -1);
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
        ZipFile.ExtractToDirectory(zip, dir);
        File.WriteAllText(Path.Combine(dir, "ready"), "");
        File.Delete(zip);
        // Older versions go away, unless another window is still using one (then its exe is locked).
        foreach (string old in Directory.GetDirectories(App.BinDir, "yt-dlp-*"))
            if (old != dir)
                try { File.Delete(Path.Combine(old, "yt-dlp.exe")); Directory.Delete(old, true); } catch (Exception) { }
    }

    void FetchZip(string url, string sumUrl, string label, params string[] wanted)
    {
        string zip = Bin("setup.zip.part");
        Fetch(url, zip, label);
        Verify(zip, GetText(sumUrl));
        Status(label + " (unpacking)", -1);
        using (ZipArchive z = ZipFile.OpenRead(zip))
            foreach (string name in wanted)
            {
                bool found = false;
                foreach (ZipArchiveEntry e in z.Entries)
                    if (string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase))
                    {
                        string part = Bin(name + ".part");
                        e.ExtractToFile(part, true);
                        if (File.Exists(Bin(name))) File.Delete(Bin(name));
                        File.Move(part, Bin(name));
                        found = true;
                        break;
                    }
                if (!found) throw new Exception(name + " was missing from the setup download.");
            }
        File.Delete(zip);
    }

    void Fetch(string url, string dest, string label)
    {
        Status(label, 0);
        HttpWebRequest r = NewRequest(url);
        using (WebResponse resp = r.GetResponse())
        using (Stream s = resp.GetResponseStream())
        using (FileStream f = File.Create(dest))
        {
            byte[] buf = new byte[81920];
            long done = 0, total = resp.ContentLength;
            int n, last = -1;
            while ((n = s.Read(buf, 0, buf.Length)) > 0)
            {
                ThrowIfCancelled();
                f.Write(buf, 0, n);
                done += n;
                int pct = total > 0 ? (int)(done * 100 / total) : -1;
                if (pct != last)
                {
                    last = pct;
                    Status(string.Format("{0}  ({1} / {2} MB)", label, done >> 20, total >> 20), pct);
                }
            }
            if (total > 0 && done != total) throw new Exception("The setup download was interrupted. Please try again.");
        }
    }

    static HttpWebRequest NewRequest(string url)
    {
        HttpWebRequest r = (HttpWebRequest)WebRequest.Create(url);
        r.UserAgent = "Mozilla/5.0";
        r.Timeout = 15000;
        r.ReadWriteTimeout = 30000;
        return r;
    }

    static string GetText(string url)
    {
        using (WebResponse resp = NewRequest(url).GetResponse())
        using (StreamReader r = new StreamReader(resp.GetResponseStream()))
            return r.ReadToEnd();
    }

    public static void Verify(string file, string sumText)
    {
        Match m = Regex.Match(sumText ?? "", @"\b[0-9a-fA-F]{64}\b");
        string actual;
        using (SHA256 h = SHA256.Create())
        using (FileStream f = File.OpenRead(file))
            actual = BitConverter.ToString(h.ComputeHash(f)).Replace("-", "");
        if (!m.Success || !string.Equals(m.Value, actual, StringComparison.OrdinalIgnoreCase))
        {
            File.Delete(file);
            throw new Exception("A setup file failed its safety check and was deleted. Please try again.");
        }
    }

    // YouTube and Facebook change often, so look for a newer yt-dlp once a day.
    void CheckForUpdate(bool force)
    {
        string stamp = Bin("last-update-check.txt");
        if (!force && File.Exists(stamp) && DateTime.UtcNow - File.GetLastWriteTimeUtc(stamp) < TimeSpan.FromDays(1)) return;
        File.WriteAllText(stamp, "");
        try
        {
            string v = LatestYtVersion();
            if (!File.Exists(Path.Combine(Bin("yt-dlp-" + v), "ready"))) InstallYt(v, "Updating yt-dlp");
        }
        catch (Exception) { if (force || cancelled) throw; }   // offline: carry on with the version we have
    }

    // ---- download ----
    public static bool IsValidUrl(string s)
    {
        Uri u;
        return s.IndexOfAny(new[] { '"', ' ', '\t', '\r', '\n' }) < 0
            && Uri.TryCreate(s, UriKind.Absolute, out u)
            && (u.Scheme == "http" || u.Scheme == "https");
    }

    // quality: 0 = best, -1 = MP3, otherwise the maximum height.
    // fast: YouTube files are fetched in several pieces at once.
    public static string BuildArgs(string url, string folder, int quality, bool fast)
    {
        StringBuilder a = new StringBuilder();
        a.Append("--ignore-config --color never --encoding utf-8 --newline --no-playlist --playlist-items 1 ");
        if (fast) a.Append("-N 8 --extractor-args \"youtube:formats=dashy;skip=hls\" ");
        a.Append("--windows-filenames --no-mtime --progress ");
        a.Append("--progress-template \"download:PROG|%(progress._percent_str)s|%(progress._speed_str)s|%(progress._eta_str)s|%(info.vcodec)s\" ");
        a.Append("--no-simulate --print \"after_move:FILE|%(filepath)s\" ");
        a.Append("--ffmpeg-location \"" + App.BinDir + "\" ");
        if (File.Exists(Bin("deno.exe"))) a.Append("--js-runtimes \"deno:" + Bin("deno.exe") + "\" ");
        if (quality == -1)
            a.Append("-f \"ba/b\" -x --audio-format mp3 --audio-quality 0 ");
        else
        {
            // At equal resolution prefer H.264 + AAC, which every player can open, and direct files
            // over streams (proto), which are often twice the size.
            string res = quality == 0 ? "res" : "res:" + quality;
            a.Append("-f \"" + Formats(url, quality) + "\" -S \"" + res + ",vcodec:h264,acodec:aac,proto\" --merge-output-format mp4 ");
        }
        a.Append("-o \"%(title).100B [%(id)s].%(ext)s\" ");
        a.Append("-P \"" + folder.TrimEnd('\\') + "\\\\\" ");
        a.Append("-- \"" + url + "\"");
        return a.ToString();
    }

    // Facebook's separate video files are mostly AV1, which many players and editors cannot open.
    // Its ready-made "hd" and "sd" files are H.264, so take those unless the best quality is asked for.
    static string Formats(string url, int quality)
    {
        string host = new Uri(url).Host.ToLowerInvariant();
        bool facebook = host == "fb.watch" || host == "facebook.com" || host.EndsWith(".facebook.com");
        if (!facebook || quality == 0) return "bv*+ba/b";
        if (quality <= 480) return "sd/hd/bv*+ba/b";
        return (quality >= 1080 ? "bv*[vcodec^=avc1][width>=1000][height>=1000]+ba/" : "") + "hd/sd/bv*+ba/b";
    }

    public void Download(string url, string folder, int quality)
    {
        Directory.CreateDirectory(folder);
        foreach (bool fast in new[] { true, false })
        {
            Status(fast ? "Reading the link..." : "Trying another way...", -1);
            SavedFile = null;
            int code = Run(BuildArgs(url, folder, quality, fast), OnLine);
            ThrowIfCancelled();
            if (code == 0) return;
            if (LastError != null && Explain(LastError) != null) break;   // a second try would not help
        }
        throw new Exception(LastError ?? "The download did not work.");
    }

    void OnLine(string line)
    {
        if (line.StartsWith("FILE|")) SavedFile = line.Substring(5);
        if (!line.StartsWith("PROG|")) return;
        string[] p = line.Split('|');
        if (p.Length < 5) return;
        double pct;
        if (!double.TryParse(p[1].Trim().TrimEnd('%'), NumberStyles.Float, CultureInfo.InvariantCulture, out pct)) pct = -1;
        if (pct >= 100) Status("Finishing...", -1);
        else Status(string.Format("Downloading {0} {1}   {2}   time left {3}",
            p[4].Trim() == "none" ? "sound" : "video", p[1].Trim(), p[2].Trim(), p[3].Trim()), pct);
    }

    // A plain explanation for well-known failures, or null when the cause is unknown.
    public static string Explain(string m)
    {
        string l = m.ToLowerInvariant();
        if (l.Contains("not a bot"))
            return "YouTube is blocking this internet connection for now. Try again later, or use another network.";
        if (l.Contains("unsupported url")) return "This link is not a video this app can download.";
        if (l.Contains("private") || l.Contains("log in") || l.Contains("login") || l.Contains("sign in") || l.Contains("cookies"))
            return "This video is private or needs a login, so it cannot be downloaded.";
        if (l.Contains("getaddrinfo") || l.Contains("could not be resolved") || l.Contains("timed out"))
            return "No connection. Check your internet and try again.";
        return null;
    }

    int Run(string args, Action<string> onLine)
    {
        LastError = null;
        ThrowIfCancelled();
        ProcessStartInfo i = new ProcessStartInfo(YtExe(), args);
        i.UseShellExecute = false; i.CreateNoWindow = true;
        i.RedirectStandardOutput = true; i.RedirectStandardError = true;
        i.StandardOutputEncoding = Encoding.UTF8; i.StandardErrorEncoding = Encoding.UTF8;
        DataReceivedEventHandler h = delegate(object o, DataReceivedEventArgs e)
        {
            if (e.Data == null) return;
            if (e.Data.StartsWith("ERROR:")) LastError = e.Data.Substring(6).Trim();
            else onLine(e.Data);
        };
        using (Process p = new Process())
        {
            p.StartInfo = i;
            p.OutputDataReceived += h; p.ErrorDataReceived += h;
            p.Start();
            current = p;
            p.BeginOutputReadLine(); p.BeginErrorReadLine();
            if (cancelled) Cancel();
            p.WaitForExit();
            current = null;
            return p.ExitCode;
        }
    }
}

public class MainForm : Form
{
    static readonly Color Accent = Color.FromArgb(24, 95, 165);
    readonly int[] qualityValues = { 1080, 0, 720, 480, -1 };

    public TextBox Link = new TextBox();
    public TextBox Folder = new TextBox();
    public ComboBox Quality = new ComboBox();
    public Button Go = new Button();
    public Label Info = new Label();
    Button paste = new Button(), browse = new Button(), open = new Button(), update = new Button();
    ProgressBar bar = new ProgressBar();
    Engine engine;
    public bool Busy { get { return engine != null; } }

    public MainForm()
    {
        Text = App.Name;
        try { Icon = Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location); } catch (Exception) { }
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Segoe UI", 10f);
        BackColor = Color.White;
        ClientSize = new Size(620, 390);
        MinimumSize = new Size(560, 430);
        StartPosition = FormStartPosition.CenterScreen;

        TableLayoutPanel t = new TableLayoutPanel();
        t.Dock = DockStyle.Fill; t.Padding = new Padding(20, 16, 20, 16);
        t.ColumnCount = 2; t.RowCount = 10;
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        Controls.Add(t);

        Caption(t, "Video link (YouTube, Facebook and more)", 0);
        Fill(Link); t.Controls.Add(Link, 0, 1);
        Style(paste, "Paste"); t.Controls.Add(paste, 1, 1);

        Caption(t, "Quality", 2);
        Quality.DropDownStyle = ComboBoxStyle.DropDownList;
        Quality.Items.AddRange(new object[] { "Full HD video (up to 1080p)", "Best available, up to 4K (needs a modern player)",
            "HD video (up to 720p)", "Small video (up to 480p)", "Audio only (MP3)" });
        Quality.SelectedIndex = 0;
        Fill(Quality); t.Controls.Add(Quality, 0, 3); t.SetColumnSpan(Quality, 2);

        Caption(t, "Save to", 4);
        Folder.Text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        Folder.ReadOnly = true; Folder.TabStop = false; Folder.BackColor = Color.White;
        Fill(Folder); t.Controls.Add(Folder, 0, 5);
        Style(browse, "Change"); t.Controls.Add(browse, 1, 5);

        Style(Go, "Download");
        Go.BackColor = Accent; Go.ForeColor = Color.White; Go.FlatAppearance.BorderSize = 0;
        Go.Font = new Font("Segoe UI Semibold", 11f);
        Go.Dock = DockStyle.Fill; Go.MinimumSize = new Size(0, 42); Go.Margin = new Padding(3, 16, 3, 8);
        t.Controls.Add(Go, 0, 6); t.SetColumnSpan(Go, 2);

        bar.Dock = DockStyle.Fill; bar.Height = 8; bar.Maximum = 1000; bar.MarqueeAnimationSpeed = 30;
        t.Controls.Add(bar, 0, 7); t.SetColumnSpan(bar, 2);

        Info.Dock = DockStyle.Fill; Info.AutoEllipsis = true; Info.Margin = new Padding(0, 6, 0, 0);
        Info.UseMnemonic = false;
        Info.Text = "Paste a link, then press Download.";
        t.Controls.Add(Info, 0, 8); t.SetColumnSpan(Info, 2);

        FlowLayoutPanel f = new FlowLayoutPanel();
        f.AutoSize = true; f.Dock = DockStyle.Fill; f.Margin = new Padding(0);
        Style(open, "Open folder"); Style(update, "Update");
        f.Controls.Add(open); f.Controls.Add(update);
        t.Controls.Add(f, 0, 9); t.SetColumnSpan(f, 2);

        for (int r = 0; r < 10; r++)
            t.RowStyles.Add(r == 8 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.AutoSize));

        AcceptButton = Go;
        paste.Click += delegate { try { if (Clipboard.ContainsText()) Link.Text = Clipboard.GetText().Trim(); } catch (Exception) { } };
        browse.Click += delegate
        {
            using (FolderBrowserDialog d = new FolderBrowserDialog())
            {
                d.SelectedPath = Folder.Text;
                if (d.ShowDialog(this) == DialogResult.OK) Folder.Text = d.SelectedPath;
            }
        };
        open.Click += delegate { if (Directory.Exists(Folder.Text)) Process.Start("explorer.exe", "\"" + Folder.Text + "\""); };
        Go.Click += delegate { if (Busy) { Go.Enabled = false; engine.Cancel(); } else StartDownload(); };
        update.Click += delegate
        {
            StartJob(delegate(Engine e) { e.Prepare(true); return "Everything is up to date."; });
        };
        Shown += delegate
        {
            // Look for updates while the link is still being copied, so that Download can start at once.
            Thread th = new Thread(delegate() { try { if (Engine.ToolsReady) new Engine().Prepare(false); } catch (Exception) { } });
            th.IsBackground = true;
            th.Start();
        };
        FormClosing += delegate { if (Busy) engine.Cancel(); };
    }

    static void Caption(TableLayoutPanel t, string s, int row)
    {
        Label l = new Label(); l.Text = s; l.AutoSize = true; l.ForeColor = Color.FromArgb(80, 80, 80);
        l.Margin = new Padding(0, row == 0 ? 0 : 10, 0, 2);
        t.Controls.Add(l, 0, row); t.SetColumnSpan(l, 2);
    }
    static void Fill(Control c) { c.Dock = DockStyle.Fill; c.Margin = new Padding(3, 4, 3, 3); }
    static void Style(Button b, string s)
    {
        b.Text = s; b.AutoSize = true; b.FlatStyle = FlatStyle.Flat; b.MinimumSize = new Size(86, 30);
        b.FlatAppearance.BorderColor = Color.Silver; b.Padding = new Padding(4, 0, 4, 0);
    }

    void Say(string s, Color c) { Info.ForeColor = c; Info.Text = s; }

    public void StartDownload()
    {
        string url = Link.Text.Trim();
        if (!Engine.IsValidUrl(url))
        {
            Say("Please paste a full video link that starts with https://", Color.Firebrick);
            Link.Focus();
            return;
        }
        string folder = Folder.Text;
        int q = qualityValues[Quality.SelectedIndex];
        StartJob(delegate(Engine e)
        {
            e.Prepare(false);
            e.Download(url, folder, q);
            return "Done! Saved: " + (e.SavedFile == null ? folder : Path.GetFileName(e.SavedFile));
        });
    }

    void StartJob(Func<Engine, string> job)
    {
        Engine e = engine = new Engine();
        SetBusy(true);
        e.Status = delegate(string s, double pct) { Ui(delegate { Say(s, Color.Black); Progress(pct); }); };
        Thread th = new Thread(delegate()
        {
            string msg; Color c = Color.DarkGreen; int final = 100;
            try { msg = job(e); }
            catch (OperationCanceledException) { msg = "Cancelled."; c = Color.Black; final = 0; }
            catch (Exception ex) { msg = ex is IOException ? ex.Message : Friendly(ex.Message); c = Color.Firebrick; final = 0; }
            Ui(delegate { engine = null; SetBusy(false); Progress(final); Say(msg, c); });
        });
        th.IsBackground = true;
        th.Start();
    }

    static string Friendly(string m)
    {
        int cut = m.IndexOf("; please report");
        if (cut > 0) m = m.Substring(0, cut);
        return Engine.Explain(m) ?? m + "\nIf this keeps happening, press Update and try again.";
    }

    void SetBusy(bool b)
    {
        Go.Enabled = true;
        Go.Text = b ? "Cancel" : "Download";
        Go.BackColor = b ? Color.FromArgb(110, 110, 110) : Accent;
        Link.Enabled = Quality.Enabled = paste.Enabled = browse.Enabled = update.Enabled = !b;
    }

    void Progress(double pct)
    {
        if (pct < 0) { bar.Style = ProgressBarStyle.Marquee; return; }
        bar.Style = ProgressBarStyle.Continuous;
        bar.Value = Math.Max(0, Math.Min(1000, (int)(pct * 10)));
    }

    void Ui(MethodInvoker a)
    {
        try { if (IsHandleCreated && !IsDisposed) BeginInvoke(a); } catch (InvalidOperationException) { }
    }
}
