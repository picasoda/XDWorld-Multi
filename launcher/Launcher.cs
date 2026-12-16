// XDWorld-Multi 설치기 · 실행기 (같은 소스를 두 번 빌드, 설치기는 SETUP 정의)
// - 설치기 XDWorld-Multi-Setup.exe: 설치 위치 고르기 → GitHub 최신 파일 받기 → 바탕화면 바로가기 → 실행
// - 실행기 XDWorld-Multi.exe: 시작할 때 최신 버전 확인. 새 버전이 있을 때만 업데이트 화면, 없으면 바로 메인 화면
//   설치 폴더 = 실행기가 있는 폴더. 실행기 자신도 그 자리에서 교체
//   설치 폴더 파일을 내 PC(localhost) 에서만 열리는 서버로 제공 → 메인 화면에서 새 방 / 내 방 / 코드 입장
// 빌드: launcher\build.ps1 (Windows 기본 C# 컴파일러, .NET Framework 4.x, C# 5 문법)
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

#if SETUP
[assembly: AssemblyTitle("XDWorld-Multi 설치")]
#else
[assembly: AssemblyTitle("XDWorld-Multi")]
#endif
[assembly: AssemblyProduct("XDWorld-Multi")]
[assembly: AssemblyVersion("2.0.0.0")]
[assembly: AssemblyFileVersion("2.0.0.0")]

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072;   // TLS 1.2
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        bool test = Array.IndexOf(args, "--test") >= 0;   // 시험용: 바로가기·실행·다시 시작을 하지 않음
        string dir = null;                                  // --dir 경로: 설치 폴더 지정 (시험용)
        for (int i = 0; i < args.Length - 1; i++) if (args[i] == "--dir") dir = args[i + 1];

#if SETUP
        Application.Run(new SetupForm(dir, test));
#else
        // 창을 띄우기 전에 최신 버전부터 확인 → 업데이트 화면을 보여 줄지 결정
        AppFiles files = AppFiles.Resolve(dir);
        string latest = null;
        if (!files.Dev)
        {
            try { latest = AppFiles.LatestVersion(3000); } catch { }
        }
        bool needUpdate = !files.Installed || (latest != null && latest != files.FullVersion());
        Application.Run(new LauncherForm(files, latest, needUpdate, test));
#endif
    }
}

class UpdateResult
{
    public bool Ok;
    public string Message;
    public bool LauncherReplaced;   // 실행 중인 exe 가 그 자리에서 새 버전으로 바뀜 → 다시 시작 필요
}

/* 설치 폴더, 버전, 업데이트 */
class AppFiles
{
    public const string Repo = "picasoda/XDWorld-Multi";
    public const string Branch = "main";
    public const string ExeName = "XDWorld-Multi.exe";
    const string RegKey = @"Software\XDWorld-Multi";
    static readonly string[] RuntimePaths = { "index.html", "xdworld\\", "resource\\" };   // 설치 폴더에 받는 것 (+ 실행기)
    static readonly object UpdateLock = new object();

    public string Dir;
    public bool Dev;   // 개발 폴더(.git 있음): 덮어쓰지 않음

    public static string ExePath { get { return Path.GetFullPath(Application.ExecutablePath); } }
    public static string ExeDir { get { return Path.GetDirectoryName(ExePath); } }
    static bool ExeIsDev { get { return Directory.Exists(Path.Combine(ExeDir, ".git")); } }
    public static string DefaultDir
    {
        get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "XDWorld-Multi"); }
    }

    /* 실행기의 설치 폴더: 개발 폴더 → 실행기 옆(.version 있음) → 설치기가 저장한 위치 → 기본 위치 */
    public static AppFiles Resolve(string overrideDir)
    {
        var a = new AppFiles();
        if (overrideDir != null) a.Dir = Path.GetFullPath(overrideDir);
        else if (ExeIsDev || File.Exists(Path.Combine(ExeDir, ".version"))) a.Dir = ExeDir;
        else a.Dir = LoadSavedDir() ?? DefaultDir;
        a.Dev = Directory.Exists(Path.Combine(a.Dir, ".git"));
        return a;
    }

    public static string LoadSavedDir()
    {
        try
        {
            using (var k = Registry.CurrentUser.OpenSubKey(RegKey))
                return k == null ? null : k.GetValue("InstallDir") as string;
        }
        catch { return null; }
    }

    public static void SaveDir(string dir)
    {
        try
        {
            using (var k = Registry.CurrentUser.CreateSubKey(RegKey))
                k.SetValue("InstallDir", dir);
        }
        catch { }
    }

    public bool Installed { get { return File.Exists(Path.Combine(Dir, "index.html")); } }
    string VersionFile { get { return Path.Combine(Dir, ".version"); } }

    public string FullVersion()
    {
        if (Dev) return GitHead();
        try { return File.Exists(VersionFile) ? File.ReadAllText(VersionFile).Trim() : ""; }
        catch { return ""; }
    }

    public string ShortVersion()
    {
        return Short(FullVersion());
    }

    public static string Short(string v)
    {
        return string.IsNullOrEmpty(v) ? "dev" : v.Substring(0, Math.Min(7, v.Length));
    }

    /* git 프로그램 없이 .git 폴더에서 현재 커밋 번호 읽기 */
    string GitHead()
    {
        try
        {
            string git = Path.Combine(Dir, ".git");
            string head = File.ReadAllText(Path.Combine(git, "HEAD")).Trim();
            if (!head.StartsWith("ref: ")) return head;
            string name = head.Substring(5);
            string refFile = Path.Combine(git, name.Replace('/', '\\'));
            if (File.Exists(refFile)) return File.ReadAllText(refFile).Trim();
            string packed = Path.Combine(git, "packed-refs");
            if (File.Exists(packed))
                foreach (string line in File.ReadAllLines(packed))
                    if (line.EndsWith(" " + name)) return line.Split(' ')[0];
        }
        catch { }
        return "";
    }

    public static string LatestVersion(int timeoutMs)
    {
        var req = (HttpWebRequest)WebRequest.Create("https://api.github.com/repos/" + Repo + "/commits/" + Branch);
        req.UserAgent = "XDWorld-Multi-Launcher";
        req.Accept = "application/vnd.github.sha";
        req.Timeout = timeoutMs;
        req.ReadWriteTimeout = timeoutMs;
        using (var res = req.GetResponse())
        using (var reader = new StreamReader(res.GetResponseStream()))
            return reader.ReadToEnd().Trim();
    }

    /* 최신 버전으로 맞추기. progress(퍼센트 0~100 또는 -1, 글자). latest 가 null 이면 직접 확인
       setup: 설치기. 항상 받고, 실행기를 설치 폴더에 넣음 (아니면 실행 중인 실행기 자신을 교체) */
    public UpdateResult Update(Action<int, string> progress, string latest, bool setup)
    {
        lock (UpdateLock)
        {
            var r = new UpdateResult();
            if (Dev)
            {
                r.Ok = true;
                r.Message = "개발 폴더";
                return r;
            }

            progress(-1, "확인 중");
            if (latest == null)
            {
                try { latest = LatestVersion(15000); }
                catch
                {
                    r.Message = "연결 실패";
                    return r;
                }
            }
            if (!setup && Installed && latest == FullVersion())
            {
                r.Ok = true;
                r.Message = "최신";
                return r;
            }

            string temp = Path.Combine(Path.GetTempPath(), "xdworld-multi-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(temp);
                Directory.CreateDirectory(Dir);
                string zip = Path.Combine(temp, "app.zip");
                using (var w = new WebClient())
                {
                    w.Headers[HttpRequestHeader.UserAgent] = "XDWorld-Multi-Launcher";
                    w.DownloadProgressChanged += delegate (object s, DownloadProgressChangedEventArgs e)
                    {
                        progress(e.TotalBytesToReceive > 0 ? e.ProgressPercentage : -1,
                                 string.Format("받는 중 {0:0.0} MB", e.BytesReceived / 1048576.0));
                    };
                    w.DownloadFileTaskAsync(new Uri("https://codeload.github.com/" + Repo + "/zip/" + latest), zip).Wait();
                }

                progress(-1, "설치 중");
                string extracted = Path.Combine(temp, "x");
                ZipFile.ExtractToDirectory(zip, extracted);
                string root = Directory.GetDirectories(extracted)[0];

                foreach (string src in Directory.GetFiles(root, "*", SearchOption.AllDirectories))
                {
                    string rel = src.Substring(root.Length + 1);
                    bool needed = false;
                    foreach (string p in RuntimePaths)
                        if (rel.Equals(p, StringComparison.OrdinalIgnoreCase) || rel.StartsWith(p, StringComparison.OrdinalIgnoreCase)) needed = true;
                    if (!needed) continue;
                    string dest = Path.Combine(Dir, rel);
                    Directory.CreateDirectory(Path.GetDirectoryName(dest));
                    File.Copy(src, dest, true);
                }

                // 실행기: 실행 중인 exe 는 덮어쓸 수 없지만 이름은 바꿀 수 있음 → .old 로 비키고 새 파일 넣기
                string newExe = Path.Combine(root, ExeName);
                string target = setup ? Path.Combine(Dir, ExeName) : ExePath;
                if ((setup || !ExeIsDev) && File.Exists(newExe) && !FilesEqual(newExe, target))
                {
                    try
                    {
                        if (File.Exists(target))
                        {
                            string old = target + ".old";
                            if (File.Exists(old)) File.Delete(old);
                            File.Move(target, old);
                        }
                        File.Copy(newExe, target);
                        r.LauncherReplaced = !setup;
                    }
                    catch
                    {
                        if (setup) throw;   // 설치기는 실행기가 꼭 있어야 함. 실행기는 그림판만 업데이트하고 계속
                    }
                }

                File.WriteAllText(VersionFile, latest);
                r.Ok = true;
                r.Message = "완료";
            }
            catch (Exception e)
            {
                Exception inner = e is AggregateException && e.InnerException != null ? e.InnerException : e;
                r.Message = "실패: " + inner.Message;
            }
            finally
            {
                try { Directory.Delete(temp, true); } catch { }
            }
            return r;
        }
    }

    static bool FilesEqual(string a, string b)
    {
        if (!File.Exists(b) || new FileInfo(a).Length != new FileInfo(b).Length) return false;
        byte[] x = File.ReadAllBytes(a), y = File.ReadAllBytes(b);
        for (int i = 0; i < x.Length; i++) if (x[i] != y[i]) return false;
        return true;
    }

    /* 지난번 업데이트에서 비켜 둔 옛 실행기 지우기 */
    public static void CleanupOld()
    {
        try
        {
            string old = ExePath + ".old";
            if (File.Exists(old)) File.Delete(old);
        }
        catch { }
    }
}

/* 바로가기(.lnk) 만들기: Windows 기본 WScript.Shell 사용 */
static class Shortcut
{
    public static void Create(string lnkPath, string target)
    {
        Type type = Type.GetTypeFromProgID("WScript.Shell");
        object shell = Activator.CreateInstance(type);
        try
        {
            object lnk = type.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });
            Type t = lnk.GetType();
            t.InvokeMember("TargetPath", BindingFlags.SetProperty, null, lnk, new object[] { target });
            t.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, lnk, new object[] { Path.GetDirectoryName(target) });
            t.InvokeMember("IconLocation", BindingFlags.SetProperty, null, lnk, new object[] { target + ",0" });
            t.InvokeMember("Save", BindingFlags.InvokeMethod, null, lnk, null);
            Marshal.ReleaseComObject(lnk);
        }
        finally
        {
            Marshal.ReleaseComObject(shell);
        }
    }
}

/* 화면 공통: 어두운 바탕, 평평한 버튼, 단어만 */
static class Ui
{
    public static readonly Color Back = Color.FromArgb(22, 27, 38);
    public static readonly Color Card = Color.FromArgb(33, 40, 54);
    public static readonly Color CardHover = Color.FromArgb(45, 54, 72);
    public static readonly Color Accent = Color.FromArgb(61, 123, 244);
    public static readonly Color AccentHover = Color.FromArgb(88, 143, 255);
    public static readonly Color Text = Color.FromArgb(232, 236, 243);
    public static readonly Color Dim = Color.FromArgb(132, 143, 162);
    public static readonly Color Bad = Color.FromArgb(240, 104, 104);

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr w, string l);

    public static Font F(float size, FontStyle style)
    {
        return new Font("맑은 고딕", size, style);
    }

    public static void Setup(Form f, string title, int w, int h)
    {
        f.Text = title;
        f.Font = F(9.5f, FontStyle.Regular);
        f.BackColor = Back;
        f.ForeColor = Text;
        f.FormBorderStyle = FormBorderStyle.FixedSingle;
        f.MaximizeBox = false;
        f.StartPosition = FormStartPosition.CenterScreen;
        f.ClientSize = new Size(w, h);
        try { f.Icon = Icon.ExtractAssociatedIcon(AppFiles.ExePath); } catch { }
        f.HandleCreated += delegate
        {
            int on = 1;   // 제목 표시줄도 어둡게 (Windows 10 20H1 이상)
            try { DwmSetWindowAttribute(f.Handle, 20, ref on, 4); } catch { }
        };
    }

    public static Label Label(string text, int x, int y, float size, FontStyle style, Color color)
    {
        return new Label { Text = text, Location = new Point(x, y), AutoSize = true, Font = F(size, style), ForeColor = color };
    }

    public static Button Button(string text, int x, int y, int w, int h, bool primary)
    {
        var b = new FlatButton
        {
            Text = text,
            Bounds = new Rectangle(x, y, w, h),
            FlatStyle = FlatStyle.Flat,
            BackColor = primary ? Accent : Card,
            ForeColor = Text,
            Font = F(10f, primary ? FontStyle.Bold : FontStyle.Regular),
            Cursor = Cursors.Hand,
            UseVisualStyleBackColor = false
        };
        b.FlatAppearance.BorderSize = 0;
        b.FlatAppearance.MouseOverBackColor = primary ? AccentHover : CardHover;
        b.FlatAppearance.MouseDownBackColor = primary ? AccentHover : CardHover;
        return b;
    }

    /* 테두리 없는 입력칸을 카드 안에 넣음 */
    public static Panel Input(TextBox box, int x, int y, int w, int h, float size)
    {
        var p = new Panel { Bounds = new Rectangle(x, y, w, h), BackColor = Card, Cursor = Cursors.IBeam };
        box.BorderStyle = BorderStyle.None;
        box.BackColor = Card;
        box.ForeColor = Text;
        box.Font = F(size, FontStyle.Regular);
        box.Bounds = new Rectangle(12, (h - box.PreferredHeight) / 2, w - 24, box.PreferredHeight);
        p.Controls.Add(box);
        p.Click += delegate { box.Focus(); };
        return p;
    }

    public static void Placeholder(TextBox box, string text)
    {
        box.HandleCreated += delegate { SendMessage(box.Handle, 0x1501, (IntPtr)1, text); };   // EM_SETCUEBANNER
    }
}

/* 평평한 버튼: 포커스·기본 버튼 테두리를 그리지 않음 */
class FlatButton : Button
{
    protected override bool ShowFocusCues { get { return false; } }
    public override void NotifyDefault(bool value) { base.NotifyDefault(false); }
}

/* 얇은 진행 막대. Value -1 이면 왕복 애니메이션 */
class Bar : Control
{
    int value, pos;
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 25 };

    public Bar()
    {
        DoubleBuffered = true;
        BackColor = Ui.Card;
        timer.Tick += delegate
        {
            pos = (pos + 5) % (Width + 90);
            Invalidate();
        };
    }

    public int Value
    {
        get { return value; }
        set
        {
            this.value = value;
            timer.Enabled = value < 0;
            Invalidate();
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        using (var b = new SolidBrush(Ui.Accent))
        {
            if (value < 0) e.Graphics.FillRectangle(b, pos - 90, 0, 90, Height);
            else e.Graphics.FillRectangle(b, 0, 0, Width * Math.Min(value, 100) / 100, Height);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) timer.Dispose();
        base.Dispose(disposing);
    }
}

#if SETUP
/* 설치기: 위치 → 설치 → 바탕화면 바로가기 → 실행 */
class SetupForm : Form
{
    readonly bool test;
    string dir;
    bool busy, done;
    TextBox txtDir;
    Button btnBrowse, btnGo;
    Bar bar;
    Label lblStatus;

    public SetupForm(string overrideDir, bool test)
    {
        this.test = test;
        dir = overrideDir != null ? Path.GetFullPath(overrideDir) : (AppFiles.LoadSavedDir() ?? AppFiles.DefaultDir);
        Ui.Setup(this, "XDWorld-Multi 설치", 400, 270);

        Controls.Add(Ui.Label("XDWorld-Multi", 26, 24, 16f, FontStyle.Bold, Ui.Text));
        Controls.Add(Ui.Label("설치 위치", 28, 84, 9f, FontStyle.Regular, Ui.Dim));
        txtDir = new TextBox { ReadOnly = true, Text = dir, TabStop = false };
        Controls.Add(Ui.Input(txtDir, 28, 106, 252, 38, 9.5f));
        txtDir.BackColor = Ui.Card;
        btnBrowse = Ui.Button("찾아보기", 288, 106, 84, 38, false);
        btnBrowse.Click += delegate { Browse(); };
        Controls.Add(btnBrowse);

        bar = new Bar { Bounds = new Rectangle(28, 166, 344, 4), Visible = false };
        lblStatus = new Label { Bounds = new Rectangle(28, 176, 344, 20), ForeColor = Ui.Dim, Font = Ui.F(9f, FontStyle.Regular) };
        Controls.AddRange(new Control[] { bar, lblStatus });

        btnGo = Ui.Button("설치", 28, 206, 344, 42, true);
        btnGo.Click += delegate { Go(); };
        Controls.Add(btnGo);
        AcceptButton = btnGo;
    }

    protected override async void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (!test) return;
        await Task.Delay(800);   // 시험: 첫 화면을 찍을 시간을 두고 바로 설치
        Go();
    }

    void Browse()
    {
        using (var dlg = new FolderBrowserDialog { SelectedPath = Directory.Exists(dir) ? dir : "" })
        {
            if (dlg.ShowDialog(this) != DialogResult.OK) return;
            string d = dlg.SelectedPath;
            if (!Path.GetFileName(d.TrimEnd('\\')).Equals("XDWorld-Multi", StringComparison.OrdinalIgnoreCase))
                d = Path.Combine(d, "XDWorld-Multi");
            dir = d;
            txtDir.Text = d;
        }
    }

    void Progress(int percent, string text)
    {
        if (IsHandleCreated) BeginInvoke((Action)delegate
        {
            bar.Value = percent;
            lblStatus.Text = text;
        });
    }

    async void Go()
    {
        string exe = Path.Combine(dir, AppFiles.ExeName);
        if (done)
        {
            if (!test) Process.Start(new ProcessStartInfo(exe) { WorkingDirectory = dir });
            Close();
            return;
        }
        if (busy) return;
        busy = true;
        btnGo.Enabled = btnBrowse.Enabled = false;
        bar.Visible = true;
        lblStatus.ForeColor = Ui.Dim;

        var files = new AppFiles { Dir = dir };
        UpdateResult r = await Task.Run(() => files.Update(Progress, null, true));
        busy = false;
        if (r.Ok)
        {
            try
            {
                // 시험 때는 바탕화면 대신 설치 폴더에 만듦
                string folder = test ? dir : Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                Shortcut.Create(Path.Combine(folder, "XDWorld-Multi.lnk"), exe);
                if (!test) AppFiles.SaveDir(dir);
            }
            catch (Exception e)
            {
                r.Ok = false;
                r.Message = "바로가기 실패: " + e.Message;
            }
        }
        if (!r.Ok)
        {
            bar.Visible = false;
            lblStatus.ForeColor = Ui.Bad;
            lblStatus.Text = r.Message;
            btnGo.Text = "재시도";
            btnGo.Enabled = btnBrowse.Enabled = true;
            return;
        }
        done = true;
        bar.Value = 100;
        lblStatus.Text = "완료";
        btnGo.Text = "실행";
        btnGo.Enabled = true;
    }
}
#else

/* 내가 만든 방 목록. 한 줄 = "코드<TAB>마지막으로 연 시간", 최근 것이 위 */
static class RoomList
{
    public static string FilePath;
    static readonly object Gate = new object();

    public static List<KeyValuePair<string, string>> Load()
    {
        var list = new List<KeyValuePair<string, string>>();
        lock (Gate)
        {
            try
            {
                if (File.Exists(FilePath))
                    foreach (string line in File.ReadAllLines(FilePath))
                    {
                        string[] a = line.Split('\t');
                        if (a.Length == 2 && Valid(a[0])) list.Add(new KeyValuePair<string, string>(a[0], a[1]));
                    }
            }
            catch { }
        }
        return list;
    }

    public static bool Valid(string code)
    {
        return code != null && System.Text.RegularExpressions.Regex.IsMatch(code, "^[A-Z2-9]{5}$");
    }

    public static void Touch(string code) { Change(code, true); }
    public static void Remove(string code) { Change(code, false); }

    static void Change(string code, bool add)
    {
        lock (Gate)
        {
            var list = Load();
            list.RemoveAll(r => r.Key == code);
            if (add) list.Insert(0, new KeyValuePair<string, string>(code, DateTime.Now.ToString("yyyy-MM-dd HH:mm")));
            var lines = new List<string>();
            foreach (var r in list) lines.Add(r.Key + "\t" + r.Value);
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            File.WriteAllLines(FilePath, lines.ToArray());
        }
    }
}

/* 설치 폴더 파일을 내 PC 에서만 제공하는 서버 + 페이지가 쓰는 /launcher/info, /launcher/update, /launcher/room */
class FileServer
{
    static readonly string[] PublicPaths = { "/index.html", "/xdworld/", "/resource/" };
    static readonly Dictionary<string, string> Mime = new Dictionary<string, string>
    {
        { ".html", "text/html; charset=utf-8" }, { ".js", "application/javascript; charset=utf-8" },
        { ".wasm", "application/wasm" }, { ".png", "image/png" }, { ".jpg", "image/jpeg" },
        { ".json", "application/json" }, { ".bin", "application/octet-stream" }
    };

    HttpListener listener;
    public int Port;
    public Func<AppFiles> Files;
    public Func<UpdateResult> RunUpdate;    // 페이지의 [업데이트] 버튼
    public Action RoomsChanged;             // 페이지가 방을 열어서 목록이 바뀜

    public bool Start()
    {
        for (int port = 8765; port <= 8769; port++)
        {
            var l = new HttpListener();
            l.Prefixes.Add("http://localhost:" + port + "/");
            try
            {
                l.Start();
                listener = l;
                Port = port;
                var t = new Thread(Loop);
                t.IsBackground = true;
                t.Start();
                return true;
            }
            catch { try { l.Close(); } catch { } }
        }
        return false;
    }

    public void Stop()
    {
        try { if (listener != null) listener.Close(); } catch { }
    }

    void Loop()
    {
        while (listener.IsListening)
        {
            HttpListenerContext ctx;
            try { ctx = listener.GetContext(); }
            catch { return; }
            ThreadPool.QueueUserWorkItem(delegate { Handle(ctx); });
        }
    }

    void Handle(HttpListenerContext ctx)
    {
        try
        {
            string path = Uri.UnescapeDataString(ctx.Request.Url.AbsolutePath);
            AppFiles files = Files();
            if (path == "/")
            {
                ctx.Response.Redirect("/index.html");
                ctx.Response.Close();
                return;
            }
            if (path == "/launcher/info")
            {
                SendJson(ctx, "{\"version\":\"" + files.ShortVersion() + "\"}");
                return;
            }
            if (path == "/launcher/update" && ctx.Request.HttpMethod == "POST")
            {
                UpdateResult r = RunUpdate();
                SendJson(ctx, "{\"ok\":" + (r.Ok ? "true" : "false") + ",\"message\":\"" + Escape(r.Message) +
                              "\",\"version\":\"" + Files().ShortVersion() + "\"}");
                return;
            }
            if (path == "/launcher/room" && ctx.Request.HttpMethod == "POST")
            {
                string code = ctx.Request.QueryString["code"];
                string origin = ctx.Request.Headers["Origin"];
                bool ok = RoomList.Valid(code) && origin == "http://localhost:" + Port;   // 이 실행기가 연 페이지만
                if (ok)
                {
                    RoomList.Touch(code);
                    RoomsChanged();
                }
                SendJson(ctx, "{\"ok\":" + (ok ? "true" : "false") + "}");
                return;
            }

            bool allowed = false;
            foreach (string p in PublicPaths) if (path.StartsWith(p)) allowed = true;
            string file = Path.GetFullPath(Path.Combine(files.Dir, path.TrimStart('/').Replace('/', '\\')));
            if (!allowed || !file.StartsWith(files.Dir + "\\", StringComparison.OrdinalIgnoreCase) || !File.Exists(file))
            {
                Send(ctx, 404, "text/plain", Encoding.ASCII.GetBytes("Not Found"));
                return;
            }
            string type;
            if (!Mime.TryGetValue(Path.GetExtension(file).ToLowerInvariant(), out type)) type = "application/octet-stream";
            Send(ctx, 200, type, File.ReadAllBytes(file));
        }
        catch
        {
            try { ctx.Response.Abort(); } catch { }
        }
    }

    static string Escape(string s)
    {
        return (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", " ").Replace("\n", " ");
    }

    static void SendJson(HttpListenerContext ctx, string json)
    {
        Send(ctx, 200, "application/json; charset=utf-8", Encoding.UTF8.GetBytes(json));
    }

    static void Send(HttpListenerContext ctx, int status, string type, byte[] body)
    {
        var res = ctx.Response;
        res.StatusCode = status;
        res.ContentType = type;
        res.Headers["Cache-Control"] = "no-cache";
        res.ContentLength64 = body.Length;
        res.OutputStream.Write(body, 0, body.Length);
        res.Close();
    }
}

class Room
{
    public string Code, Time;
    public override string ToString() { return Code; }
}

/* 실행기: 업데이트 화면(새 버전이 있을 때만) → 메인 화면 */
class LauncherForm : Form
{
    readonly AppFiles files;
    readonly FileServer server = new FileServer();
    readonly bool test;
    readonly bool needUpdate;
    string latest;
    bool busy;

    Panel pnlUpdate, pnlMain;
    Label lblFromTo, lblStatus, lblVersion, lblMainStatus;
    Bar bar;
    Button btnRetry, btnSkip, btnOpen, btnRemove;
    ListBox lstRooms;
    TextBox txtCode;

    public LauncherForm(AppFiles files, string latest, bool needUpdate, bool test)
    {
        this.files = files;
        this.latest = latest;
        this.needUpdate = needUpdate;
        this.test = test;
        RoomList.FilePath = Path.Combine(files.Dir, "rooms.txt");
        server.Files = delegate { return this.files; };
        server.RunUpdate = delegate { return RunUpdateFromPage(); };
        server.RoomsChanged = delegate { if (IsHandleCreated) BeginInvoke((Action)LoadRooms); };

        Ui.Setup(this, "XDWorld-Multi", 360, 470);
        pnlUpdate = new Panel { Dock = DockStyle.Fill, Visible = needUpdate };
        pnlMain = new Panel { Dock = DockStyle.Fill, Visible = !needUpdate };
        BuildUpdate();
        BuildMain();
        Controls.Add(pnlUpdate);
        Controls.Add(pnlMain);
        LoadRooms();
        RefreshVersion();
    }

    void BuildUpdate()
    {
        var c = pnlUpdate.Controls;
        c.Add(Ui.Label("업데이트", 26, 150, 16f, FontStyle.Bold, Ui.Text));
        lblFromTo = Ui.Label("", 28, 194, 11f, FontStyle.Regular, Ui.Dim);
        bar = new Bar { Bounds = new Rectangle(28, 236, 304, 4) };
        lblStatus = new Label { Bounds = new Rectangle(28, 248, 304, 40), ForeColor = Ui.Dim, Font = Ui.F(9f, FontStyle.Regular) };
        btnRetry = Ui.Button("재시도", 28, 296, 148, 40, true);
        btnSkip = Ui.Button("건너뛰기", 184, 296, 148, 40, false);
        btnRetry.Visible = btnSkip.Visible = false;
        btnRetry.Click += async delegate { latest = null; await RunUpdateAsync(); };
        btnSkip.Click += delegate { StartMain(); };
        c.AddRange(new Control[] { lblFromTo, bar, lblStatus, btnRetry, btnSkip });
    }

    void BuildMain()
    {
        var c = pnlMain.Controls;
        c.Add(Ui.Label("XDWorld-Multi", 22, 20, 16f, FontStyle.Bold, Ui.Text));
        lblVersion = new Label { Bounds = new Rectangle(236, 30, 100, 20), TextAlign = ContentAlignment.MiddleRight, ForeColor = Ui.Dim, Font = Ui.F(8.5f, FontStyle.Regular) };
        c.Add(lblVersion);

        var btnNew = Ui.Button("새 방", 24, 72, 312, 48, true);
        btnNew.Font = Ui.F(11f, FontStyle.Bold);
        btnNew.Click += delegate { OpenPage("?host=1"); };
        c.Add(btnNew);

        c.Add(Ui.Label("내 방", 24, 138, 9f, FontStyle.Regular, Ui.Dim));
        lstRooms = new ListBox
        {
            Bounds = new Rectangle(24, 160, 312, 168),
            BorderStyle = BorderStyle.None,
            BackColor = Ui.Card,
            ForeColor = Ui.Text,
            DrawMode = DrawMode.OwnerDrawFixed,
            ItemHeight = 38,
            IntegralHeight = false
        };
        var codeFont = Ui.F(10.5f, FontStyle.Bold);
        var timeFont = Ui.F(9f, FontStyle.Regular);
        lstRooms.DrawItem += delegate (object s, DrawItemEventArgs e)
        {
            if (e.Index < 0) return;
            var room = (Room)lstRooms.Items[e.Index];
            bool selected = (e.State & DrawItemState.Selected) != 0;
            using (var b = new SolidBrush(selected ? Ui.CardHover : Ui.Card)) e.Graphics.FillRectangle(b, e.Bounds);
            if (selected) using (var b = new SolidBrush(Ui.Accent)) e.Graphics.FillRectangle(b, e.Bounds.X, e.Bounds.Y, 3, e.Bounds.Height);
            var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine;
            TextRenderer.DrawText(e.Graphics, room.Code, codeFont, new Rectangle(e.Bounds.X + 16, e.Bounds.Y, 120, e.Bounds.Height), Ui.Text, flags);
            TextRenderer.DrawText(e.Graphics, room.Time, timeFont, new Rectangle(e.Bounds.Right - 160, e.Bounds.Y, 146, e.Bounds.Height), Ui.Dim, flags | TextFormatFlags.Right);
        };
        lstRooms.SelectedIndexChanged += delegate { RefreshRoomButtons(); };
        lstRooms.DoubleClick += delegate { OpenRoom(); };
        c.Add(lstRooms);

        btnOpen = Ui.Button("열기", 24, 336, 152, 36, false);
        btnRemove = Ui.Button("빼기", 184, 336, 152, 36, false);
        btnOpen.Click += delegate { OpenRoom(); };
        btnRemove.Click += delegate { RemoveRoom(); };
        c.AddRange(new Control[] { btnOpen, btnRemove });

        txtCode = new TextBox { MaxLength = 5, CharacterCasing = CharacterCasing.Upper };
        Ui.Placeholder(txtCode, "코드");
        txtCode.KeyDown += delegate (object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Join(); } };
        c.Add(Ui.Input(txtCode, 24, 388, 200, 42, 11f));
        var btnJoin = Ui.Button("입장", 232, 388, 104, 42, true);
        btnJoin.Click += delegate { Join(); };
        c.Add(btnJoin);

        var btnSolo = Ui.Button("혼자", 18, 438, 56, 26, false);
        btnSolo.BackColor = Ui.Back;
        btnSolo.ForeColor = Ui.Dim;
        btnSolo.Font = Ui.F(9f, FontStyle.Regular);
        btnSolo.Click += delegate { OpenPage(""); };
        lblMainStatus = new Label { Bounds = new Rectangle(80, 442, 256, 20), TextAlign = ContentAlignment.MiddleRight, ForeColor = Ui.Bad, Font = Ui.F(9f, FontStyle.Regular) };
        c.AddRange(new Control[] { btnSolo, lblMainStatus });
    }

    void LoadRooms()
    {
        lstRooms.BeginUpdate();
        lstRooms.Items.Clear();
        foreach (KeyValuePair<string, string> r in RoomList.Load())
            lstRooms.Items.Add(new Room { Code = r.Key, Time = r.Value.Length > 5 ? r.Value.Substring(5) : r.Value });
        lstRooms.EndUpdate();
        RefreshRoomButtons();
    }

    void RefreshRoomButtons()
    {
        btnOpen.Enabled = btnRemove.Enabled = lstRooms.SelectedItem != null;
    }

    void RefreshVersion()
    {
        lblVersion.Text = files.Installed ? "v " + files.ShortVersion() : "";
    }

    void OpenRoom()
    {
        var room = lstRooms.SelectedItem as Room;
        if (room != null) OpenPage("?host=" + room.Code);
    }

    void RemoveRoom()
    {
        var room = lstRooms.SelectedItem as Room;
        if (room == null) return;
        if (MessageBox.Show(this, room.Code + " 빼기", "내 방", MessageBoxButtons.OKCancel) != DialogResult.OK) return;
        RoomList.Remove(room.Code);
        LoadRooms();
    }

    void Join()
    {
        string code = txtCode.Text.Trim().ToUpperInvariant();
        if (code.Length == 0) { txtCode.Focus(); return; }
        OpenPage("?join=" + Uri.EscapeDataString(code));
    }

    void OpenPage(string query)
    {
        if (server.Port == 0) return;
        Process.Start("http://localhost:" + server.Port + "/index.html" + query);
    }

    void Progress(int percent, string text)
    {
        if (IsHandleCreated) BeginInvoke((Action)delegate
        {
            bar.Value = percent;
            lblStatus.Text = text;
        });
    }

    protected override async void OnShown(EventArgs e)
    {
        base.OnShown(e);
        AppFiles.CleanupOld();
        if (needUpdate) await RunUpdateAsync();
        else StartMain();
    }

    void ShowUpdatePanel()
    {
        pnlMain.Visible = false;
        pnlUpdate.Visible = true;
        btnRetry.Visible = btnSkip.Visible = false;
        lblStatus.ForeColor = Ui.Dim;
        lblFromTo.Text = (files.Installed ? files.ShortVersion() : "-") + "   →   " + (latest != null ? AppFiles.Short(latest) : "최신");
    }

    async Task RunUpdateAsync()
    {
        if (busy) return;
        busy = true;
        ShowUpdatePanel();
        AppFiles target = files;
        string want = latest;
        UpdateResult r = await Task.Run(() => target.Update(Progress, want, false));
        busy = false;

        if (r.LauncherReplaced && !test)
        {
            lblStatus.Text = "다시 시작";
            await Task.Delay(600);
            server.Stop();
            try { Process.Start(AppFiles.ExePath); } catch { }
            Close();
            return;
        }
        if (r.Ok)
        {
            StartMain();
            return;
        }
        bar.Value = 0;
        lblStatus.ForeColor = Ui.Bad;
        lblStatus.Text = r.Message;
        btnRetry.Visible = true;
        btnSkip.Visible = files.Installed;
    }

    /* 서버 켜기 → 메인 화면 */
    void StartMain()
    {
        RefreshVersion();
        pnlUpdate.Visible = false;
        pnlMain.Visible = true;
        if (server.Port == 0 && !server.Start()) lblMainStatus.Text = "포트 사용 중";
        else lblMainStatus.Text = "";
        txtCode.Focus();
    }

    /* 페이지의 [업데이트] 버튼 (서버 스레드에서 호출) */
    UpdateResult RunUpdateFromPage()
    {
        if (IsHandleCreated) BeginInvoke((Action)delegate { latest = null; ShowUpdatePanel(); });
        UpdateResult r = files.Update(Progress, null, false);
        if (IsHandleCreated) BeginInvoke((Action)delegate
        {
            if (r.Ok) StartMain();
            else
            {
                lblStatus.ForeColor = Ui.Bad;
                lblStatus.Text = r.Message;
                btnSkip.Visible = true;
            }
        });
        return r;
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        server.Stop();
        base.OnFormClosed(e);
    }
}
#endif
