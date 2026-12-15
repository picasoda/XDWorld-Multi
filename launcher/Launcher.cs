// XDWorld-Multi 실행기 (exe)
// - GitHub 최신 커밋 확인 → 바뀌었으면 zip 으로 받아 설치 폴더에 덮어쓰기
// - 설치 폴더의 파일을 내 PC(localhost) 에서만 열리는 서버로 제공 → 브라우저로 그림판 열기
// - 창에서 설치 위치·버전·업데이트 상태를 보고, 준비가 끝나면 방 만들기 / 방 코드 입장
// 빌드: launcher\build.ps1 (Windows 기본 C# 컴파일러, .NET Framework 4.x, C# 5 문법)
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("XDWorld-Multi 실행기")]
[assembly: AssemblyProduct("XDWorld-Multi")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072;   // TLS 1.2
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new LauncherForm(args));
    }
}

class UpdateResult
{
    public bool Ok;
    public string Message;
    public bool LauncherReplaced;   // 실행 중인 exe 자신이 새 버전으로 바뀜 → 다시 시작 필요
}

/* 설치 폴더, 버전, 업데이트 */
class AppFiles
{
    public const string Repo = "picasoda/XDWorld-Multi";
    public const string Branch = "main";
    public const string ExeName = "XDWorld-Multi.exe";
    const string RegKey = @"Software\XDWorld-Multi";
    static readonly object UpdateLock = new object();

    public string Dir;
    public bool Dev;   // 개발 폴더(.git 있음): 덮어쓰지 않음

    public static string ExePath { get { return Path.GetFullPath(Application.ExecutablePath); } }
    public static string ExeDir { get { return Path.GetDirectoryName(ExePath); } }
    public static string DefaultDir
    {
        get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "XDWorld-Multi"); }
    }

    public static AppFiles Resolve(string overrideDir)
    {
        var a = new AppFiles();
        if (overrideDir != null) a.Dir = Path.GetFullPath(overrideDir);
        else if (Directory.Exists(Path.Combine(ExeDir, ".git"))) a.Dir = ExeDir;
        else if (File.Exists(Path.Combine(ExeDir, ".version"))) a.Dir = ExeDir;   // 설치 폴더 안의 exe
        else a.Dir = LoadSavedDir() ?? DefaultDir;
        a.Dev = Directory.Exists(Path.Combine(a.Dir, ".git"));
        return a;
    }

    static string LoadSavedDir()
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

    static WebClient Client()
    {
        var w = new WebClient();
        w.Headers[HttpRequestHeader.UserAgent] = "XDWorld-Multi-Launcher";
        return w;
    }

    public static string LatestVersion()
    {
        using (var w = Client())
        {
            w.Headers[HttpRequestHeader.Accept] = "application/vnd.github.sha";
            return w.DownloadString("https://api.github.com/repos/" + Repo + "/commits/" + Branch).Trim();
        }
    }

    /* 최신 버전으로 맞추기. progress(퍼센트 0~100 또는 -1, 설명) */
    public UpdateResult Update(Action<int, string> progress)
    {
        lock (UpdateLock)
        {
            var r = new UpdateResult();
            if (Dev)
            {
                r.Ok = true;
                r.Message = "개발 폴더라 자동 업데이트 안 함 (git pull 사용)";
                return r;
            }

            progress(-1, "최신 버전 확인 중…");
            string latest;
            try { latest = LatestVersion(); }
            catch
            {
                r.Message = "최신 버전 확인 실패 (인터넷 연결 확인)";
                return r;
            }
            if (Installed && latest == FullVersion())
            {
                r.Ok = true;
                r.Message = "이미 최신 버전";
                return r;
            }

            string temp = Path.Combine(Path.GetTempPath(), "xdworld-multi-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(temp);
                Directory.CreateDirectory(Dir);
                string zip = Path.Combine(temp, "app.zip");
                using (var w = Client())
                {
                    w.DownloadProgressChanged += delegate (object s, DownloadProgressChangedEventArgs e)
                    {
                        progress(e.ProgressPercentage, string.Format("받는 중… {0:0.0} MB", e.BytesReceived / 1048576.0));
                    };
                    w.DownloadFileTaskAsync(new Uri("https://codeload.github.com/" + Repo + "/zip/" + latest), zip).Wait();
                }

                progress(-1, "설치 중…");
                string extracted = Path.Combine(temp, "x");
                ZipFile.ExtractToDirectory(zip, extracted);
                string root = Directory.GetDirectories(extracted)[0];
                foreach (string src in Directory.GetFiles(root, "*", SearchOption.AllDirectories))
                {
                    string dest = Path.Combine(Dir, src.Substring(root.Length + 1));
                    Directory.CreateDirectory(Path.GetDirectoryName(dest));
                    if (string.Equals(Path.GetFullPath(dest), ExePath, StringComparison.OrdinalIgnoreCase))
                    {
                        // 실행 중인 exe 는 덮어쓸 수 없지만 이름은 바꿀 수 있음 → .old 로 비키고 새 파일 넣기
                        if (FilesEqual(src, dest)) continue;
                        string old = dest + ".old";
                        if (File.Exists(old)) File.Delete(old);
                        File.Move(dest, old);
                        r.LauncherReplaced = true;
                    }
                    File.Copy(src, dest, true);
                }
                File.WriteAllText(VersionFile, latest);
                r.Ok = true;
                r.Message = "업데이트 완료";
            }
            catch (Exception e)
            {
                Exception inner = e is AggregateException && e.InnerException != null ? e.InnerException : e;
                r.Message = "업데이트 실패: " + inner.Message;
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
    public void CleanupOld()
    {
        foreach (string dir in new[] { Dir, ExeDir })
        {
            try
            {
                foreach (string f in Directory.GetFiles(dir, "*.old")) { try { File.Delete(f); } catch { } }
            }
            catch { }
        }
    }
}

/* 설치 폴더 파일을 내 PC 에서만 제공하는 서버 + 페이지가 쓰는 /launcher/info, /launcher/update */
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
    public Func<AppFiles> Files;            // 설치 폴더가 바뀔 수 있어서 매번 물어봄
    public Func<UpdateResult> RunUpdate;    // 페이지의 [업데이트] 버튼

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

class LauncherForm : Form
{
    AppFiles files;
    readonly FileServer server = new FileServer();
    readonly bool testMode;          // --test: 창을 숨기고 바로가기·넘겨주기 안 함 (자동 시험용)
    readonly string overrideDir;     // --dir 경로: 설치 위치 지정 (시험용, 저장 안 함)
    readonly string removeOriginal;  // --remove-original 경로: 설치를 마친 뒤 처음 받은 exe 지우기
    bool busy;

    TextBox txtDir, txtCode;
    Label lblCurrent, lblLatest, lblStatus;
    ProgressBar progress;
    Button btnChange, btnOpenDir, btnCheck, btnShortcut, btnHost, btnJoin, btnSolo;
    GroupBox grpRoom;

    public LauncherForm(string[] args)
    {
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--test") testMode = true;
            if (args[i] == "--dir" && i + 1 < args.Length) overrideDir = args[++i];
            if (args[i] == "--remove-original" && i + 1 < args.Length) removeOriginal = args[++i];
        }
        files = AppFiles.Resolve(overrideDir);
        server.Files = delegate { return files; };
        server.RunUpdate = delegate { return RunUpdateFromPage(); };
        BuildUi();
        if (testMode)
        {
            ShowInTaskbar = false;
            WindowState = FormWindowState.Minimized;
        }
    }

    void BuildUi()
    {
        Text = "XDWorld-Multi 실행기";
        try { Icon = Icon.ExtractAssociatedIcon(AppFiles.ExePath); } catch { }
        Font = new Font("맑은 고딕", 9f);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(500, 330);

        var title = new Label { Text = "XDWorld-Multi", Font = new Font("맑은 고딕", 15f, FontStyle.Bold), Location = new Point(16, 12), AutoSize = true };
        Controls.Add(title);

        Controls.Add(new Label { Text = "설치 위치", Location = new Point(16, 58), AutoSize = true });
        txtDir = new TextBox { Location = new Point(90, 55), Width = 238, ReadOnly = true };
        btnChange = new Button { Text = "변경", Location = new Point(334, 53), Width = 60 };
        btnOpenDir = new Button { Text = "폴더 열기", Location = new Point(400, 53), Width = 84 };
        btnChange.Click += delegate { ChangeDir(); };
        btnOpenDir.Click += delegate { if (Directory.Exists(files.Dir)) Process.Start("explorer.exe", "\"" + files.Dir + "\""); };
        Controls.AddRange(new Control[] { txtDir, btnChange, btnOpenDir });

        Controls.Add(new Label { Text = "현재 버전", Location = new Point(16, 92), AutoSize = true });
        lblCurrent = new Label { Location = new Point(90, 92), AutoSize = true };
        Controls.Add(new Label { Text = "최신 버전", Location = new Point(200, 92), AutoSize = true });
        lblLatest = new Label { Text = "-", Location = new Point(274, 92), AutoSize = true };
        btnCheck = new Button { Text = "업데이트 확인", Location = new Point(384, 87), Width = 100 };
        btnCheck.Click += async delegate { await RunUpdateAsync(); };
        Controls.AddRange(new Control[] { lblCurrent, lblLatest, btnCheck });

        progress = new ProgressBar { Location = new Point(16, 124), Width = 468, Height = 16 };
        lblStatus = new Label { Location = new Point(16, 146), Width = 468, Height = 20 };
        Controls.AddRange(new Control[] { progress, lblStatus });

        grpRoom = new GroupBox { Text = "그림판", Location = new Point(16, 172), Size = new Size(468, 92), Enabled = false };
        btnHost = new Button { Text = "방 만들기", Location = new Point(14, 26), Size = new Size(110, 30) };
        txtCode = new TextBox { Location = new Point(150, 30), Width = 80, MaxLength = 5, CharacterCasing = CharacterCasing.Upper };
        btnJoin = new Button { Text = "입장", Location = new Point(236, 26), Size = new Size(70, 30) };
        btnSolo = new Button { Text = "혼자 열기", Location = new Point(344, 26), Size = new Size(110, 30) };
        var hint = new Label { Text = "방 코드 5글자를 넣고 입장. 방장은 [방 만들기] 후 나온 코드를 알려 주세요.", Location = new Point(14, 64), AutoSize = true, ForeColor = Color.DimGray };
        btnHost.Click += delegate { OpenPage("?host=1"); };
        btnJoin.Click += delegate { Join(); };
        txtCode.KeyDown += delegate (object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Join(); } };
        btnSolo.Click += delegate { OpenPage(""); };
        grpRoom.Controls.AddRange(new Control[] { btnHost, txtCode, btnJoin, btnSolo, hint });
        Controls.Add(grpRoom);

        btnShortcut = new Button { Text = "바탕화면 바로가기", Location = new Point(16, 280), Width = 140 };
        btnShortcut.Click += delegate { CreateShortcut(true); };
        Controls.Add(btnShortcut);
        Controls.Add(new Label { Text = "이 창을 닫으면 그림판이 멈춰요 (최소화는 괜찮아요)", Location = new Point(166, 286), AutoSize = true, ForeColor = Color.DimGray });

        RefreshInfo();
    }

    void RefreshInfo()
    {
        txtDir.Text = files.Dir + (files.Dev ? "  (개발 폴더)" : "");
        lblCurrent.Text = files.Installed ? files.ShortVersion() : "설치 안 됨";
        btnChange.Enabled = !files.Dev && !busy;
        btnCheck.Enabled = !busy;
    }

    void SetStatus(int percent, string text)
    {
        if (percent < 0)
        {
            progress.Style = ProgressBarStyle.Marquee;
        }
        else
        {
            progress.Style = ProgressBarStyle.Continuous;
            progress.Value = Math.Max(0, Math.Min(100, percent));
        }
        lblStatus.Text = text;
    }

    void Progress(int percent, string text)
    {
        if (IsHandleCreated) BeginInvoke((Action)delegate { SetStatus(percent, text); });
    }

    protected override async void OnShown(EventArgs e)
    {
        base.OnShown(e);
        files.CleanupOld();
        bool removed = await Task.Run(() => RemoveOriginal());
        await RunUpdateAsync();
        if (removed) lblStatus.Text += " · 처음 받은 실행기는 지웠어요 (바탕화면 바로가기로 실행)";
    }

    /* 다운로드·바탕화면 등에서 처음 실행한 exe 를 지움. 그 exe 가 끝날 때까지 잠깐 기다림.
       이 실행기(XDWorld-Multi)인 것이 확실할 때만 지움 */
    bool RemoveOriginal()
    {
        if (string.IsNullOrEmpty(removeOriginal)) return false;
        string path;
        try { path = Path.GetFullPath(removeOriginal); } catch { return false; }
        if (string.Equals(path, AppFiles.ExePath, StringComparison.OrdinalIgnoreCase)) return false;
        if (!Path.GetFileName(path).Equals(AppFiles.ExeName, StringComparison.OrdinalIgnoreCase)) return false;
        for (int i = 0; i < 40; i++)
        {
            try
            {
                if (!File.Exists(path)) return i > 0;
                if (FileVersionInfo.GetVersionInfo(path).ProductName != "XDWorld-Multi") return false;
                File.Delete(path);
                return true;
            }
            catch { Thread.Sleep(250); }   // 아직 실행 중이면 지울 수 없음 → 최대 10초 대기
        }
        return false;
    }

    /* 업데이트 → (필요하면 실행기 넘겨주기) → 서버 켜기 → 방 기능 열기 */
    async Task RunUpdateAsync()
    {
        if (busy) return;
        busy = true;
        RefreshInfo();
        grpRoom.Enabled = false;
        AppFiles target = files;
        UpdateResult r = await Task.Run(() => target.Update(Progress));
        busy = false;
        ShowLatest();

        if (r.LauncherReplaced && !testMode)
        {
            SetStatus(100, "실행기가 새 버전으로 바뀌어 다시 시작합니다…");
            await Task.Delay(800);
            Restart(AppFiles.ExePath);
            return;
        }
        // 내려받은 exe(다운로드 폴더 등)로 처음 설치한 경우: 설치 폴더의 실행기로 넘겨주고 바탕화면 바로가기
        string installedExe = Path.Combine(files.Dir, AppFiles.ExeName);
        bool runningOutside = !string.Equals(Path.GetDirectoryName(AppFiles.ExePath), files.Dir, StringComparison.OrdinalIgnoreCase);
        if (r.Ok && runningOutside && !files.Dev && File.Exists(installedExe))
        {
            if (overrideDir == null) AppFiles.SaveDir(files.Dir);
            CreateShortcut(false);
            SetStatus(100, "설치 완료. 설치 폴더의 실행기로 다시 시작합니다…");
            await Task.Delay(800);
            string args = "--remove-original \"" + AppFiles.ExePath + "\"";
            if (testMode) args += " --test";
            if (overrideDir != null) args += " --dir \"" + files.Dir + "\"";
            Restart(installedExe, args);
            return;
        }

        RefreshInfo();
        if (!files.Installed)
        {
            SetStatus(0, r.Message + " · 프로그램 파일이 없어 실행할 수 없어요. [업데이트 확인]으로 다시 시도하세요");
            return;
        }
        if (server.Port == 0 && !server.Start())
        {
            SetStatus(0, "포트 8765~8769 가 모두 사용 중이에요. 이미 열린 실행기가 있는지 확인하세요");
            return;
        }
        SetStatus(100, r.Message + (r.Ok ? " · 준비 완료" : " · 지금 파일로 실행해요"));
        grpRoom.Enabled = true;
        txtCode.Focus();
    }

    void ShowLatest()
    {
        // 최신 번호는 업데이트 결과로 판단: 성공이면 현재가 최신
        lblLatest.Text = "확인 중…";
        Task.Run(() =>
        {
            string v;
            try { v = AppFiles.Short(AppFiles.LatestVersion()); } catch { v = "확인 실패"; }
            if (IsHandleCreated) BeginInvoke((Action)delegate { lblLatest.Text = v; });
        });
    }

    /* 페이지의 [업데이트] 버튼 (서버 스레드에서 호출) */
    UpdateResult RunUpdateFromPage()
    {
        UpdateResult r = files.Update(Progress);
        if (IsHandleCreated) BeginInvoke((Action)delegate
        {
            RefreshInfo();
            ShowLatest();
            SetStatus(100, r.Message + (r.LauncherReplaced ? " · 실행기는 다음 실행 때 새 버전" : ""));
        });
        return r;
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

    void ChangeDir()
    {
        using (var dlg = new FolderBrowserDialog())
        {
            dlg.Description = "설치할 위치를 고르세요. 그 안에 XDWorld-Multi 폴더를 만들어요.";
            if (dlg.ShowDialog(this) != DialogResult.OK) return;
            string dir = dlg.SelectedPath;
            if (!Path.GetFileName(dir.TrimEnd('\\')).Equals("XDWorld-Multi", StringComparison.OrdinalIgnoreCase))
                dir = Path.Combine(dir, "XDWorld-Multi");
            files = AppFiles.Resolve(dir);
            if (overrideDir == null) AppFiles.SaveDir(files.Dir);
            RefreshInfo();
            var _ = RunUpdateAsync();   // 새 위치에 설치. 서버는 같은 포트로 새 위치의 파일을 제공
        }
    }

    void CreateShortcut(bool showMessage)
    {
        if (testMode) return;
        try
        {
            string exe = Path.Combine(files.Dir, AppFiles.ExeName);
            if (!File.Exists(exe)) exe = AppFiles.ExePath;
            string link = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "XDWorld-Multi.lnk");
            Type t = Type.GetTypeFromProgID("WScript.Shell");
            object shell = Activator.CreateInstance(t);
            object sc = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { link });
            Type st = sc.GetType();
            st.InvokeMember("TargetPath", BindingFlags.SetProperty, null, sc, new object[] { exe });
            st.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, sc, new object[] { Path.GetDirectoryName(exe) });
            st.InvokeMember("IconLocation", BindingFlags.SetProperty, null, sc, new object[] { exe + ",0" });
            st.InvokeMember("Save", BindingFlags.InvokeMethod, null, sc, null);
            if (showMessage) SetStatus(100, "바탕화면에 바로가기를 만들었어요");
        }
        catch (Exception ex)
        {
            if (showMessage) SetStatus(0, "바로가기 만들기 실패: " + ex.Message);
        }
    }

    void Restart(string exe, string args = "")
    {
        server.Stop();
        try { Process.Start(exe, args); } catch { }
        Close();
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        server.Stop();
        base.OnFormClosed(e);
    }
}
