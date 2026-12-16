// XDWorld-Multi 실행기 (exe)
// - 실행기는 사용자가 둔 그 자리에서만 실행·업데이트됨 (복사본·바로가기를 만들지 않음)
// - 그림판 파일(index.html, xdworld/, resource/)은 데이터 폴더에 받음. 기본 %LOCALAPPDATA%\XDWorld-Multi
// - GitHub 최신 커밋 확인 → 바뀌었으면 zip 으로 받아 데이터 폴더를 갱신, 실행기 자신도 그 자리에서 교체
// - 데이터 폴더 파일을 내 PC(localhost) 에서만 열리는 서버로 제공 → 창의 버튼으로 방 만들기 / 방 코드 입장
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
[assembly: AssemblyVersion("1.1.0.0")]
[assembly: AssemblyFileVersion("1.1.0.0")]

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
    public bool LauncherReplaced;   // 실행 중인 exe 가 그 자리에서 새 버전으로 바뀜 → 다시 시작 필요
}

/* 데이터 폴더, 버전, 업데이트 */
class AppFiles
{
    public const string Repo = "picasoda/XDWorld-Multi";
    public const string Branch = "main";
    public const string ExeName = "XDWorld-Multi.exe";
    const string RegKey = @"Software\XDWorld-Multi";
    static readonly string[] RuntimePaths = { "index.html", "xdworld\\", "resource\\" };   // 데이터 폴더에 받는 것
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

    public static AppFiles Resolve(string overrideDir)
    {
        var a = new AppFiles();
        if (overrideDir != null) a.Dir = Path.GetFullPath(overrideDir);
        else if (ExeIsDev) a.Dir = ExeDir;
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

                // 그림판 실행에 필요한 파일만 데이터 폴더로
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

                // 실행기 자신은 그 자리에서 교체. 실행 중인 exe 는 덮어쓸 수 없지만 이름은 바꿀 수 있음 → .old 로 비키고 새 파일 넣기
                string newExe = Path.Combine(root, ExeName);
                if (!ExeIsDev && File.Exists(newExe) && !FilesEqual(newExe, ExePath))
                {
                    try
                    {
                        string old = ExePath + ".old";
                        if (File.Exists(old)) File.Delete(old);
                        File.Move(ExePath, old);
                        File.Copy(newExe, ExePath);
                        r.LauncherReplaced = true;
                    }
                    catch { }   // 쓸 수 없는 위치면 실행기는 그대로 두고 그림판만 업데이트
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

/* 데이터 폴더 파일을 내 PC 에서만 제공하는 서버 + 페이지가 쓰는 /launcher/info, /launcher/update */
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
    public Func<AppFiles> Files;            // 데이터 폴더가 바뀔 수 있어서 매번 물어봄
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

/* 창: 업데이트 화면 → (준비되면) 메인 화면. 메인 화면 = 방 만들기 · 내 방 목록 · 코드 입장 */
class LauncherForm : Form
{
    AppFiles files;
    readonly FileServer server = new FileServer();
    readonly bool testMode;          // --test: 창을 숨김 (자동 시험용)
    readonly string overrideDir;     // --dir 경로: 데이터 폴더 지정 (시험용, 저장 안 함)
    bool busy;
    bool stayOnUpdate;               // 사용자가 직접 업데이트 화면을 연 경우: 끝나도 메인으로 자동 이동 안 함

    Panel pnlUpdate, pnlMain;
    TextBox txtDir, txtCode;
    Label lblCurrent, lblLatest, lblStatus, lblVersion, lblEmpty;
    ProgressBar progress;
    Button btnChange, btnOpenDir, btnCheck, btnBack, btnOpenRoom, btnRemoveRoom;
    ListView lstRooms;

    public LauncherForm(string[] args)
    {
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--test") testMode = true;
            if (args[i] == "--dir" && i + 1 < args.Length) overrideDir = args[++i];
        }
        files = AppFiles.Resolve(overrideDir);
        RoomList.FilePath = Path.Combine(overrideDir != null ? files.Dir : AppFiles.DefaultDir, "rooms.txt");
        server.Files = delegate { return files; };
        server.RunUpdate = delegate { return RunUpdateFromPage(); };
        server.RoomsChanged = delegate { if (IsHandleCreated) BeginInvoke((Action)LoadRooms); };
        BuildUi();
        if (testMode)
        {
            ShowInTaskbar = false;
            WindowState = FormWindowState.Minimized;
        }
    }

    void BuildUi()
    {
        Text = "XDWorld-Multi";
        try { Icon = Icon.ExtractAssociatedIcon(AppFiles.ExePath); } catch { }
        Font = new Font("맑은 고딕", 9f);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(420, 430);

        pnlUpdate = new Panel { Dock = DockStyle.Fill };
        pnlMain = new Panel { Dock = DockStyle.Fill, Visible = false };
        BuildUpdatePanel();
        BuildMainPanel();
        Controls.Add(pnlUpdate);
        Controls.Add(pnlMain);
        RefreshInfo();
        LoadRooms();
    }

    static Label Title(string text)
    {
        return new Label { Text = text, Font = new Font("맑은 고딕", 15f, FontStyle.Bold), Location = new Point(16, 12), AutoSize = true };
    }

    void BuildUpdatePanel()
    {
        var p = pnlUpdate.Controls;
        p.Add(Title("업데이트"));

        p.Add(new Label { Text = "현재 버전", Location = new Point(20, 72), AutoSize = true });
        lblCurrent = new Label { Location = new Point(100, 72), AutoSize = true };
        p.Add(new Label { Text = "최신 버전", Location = new Point(20, 100), AutoSize = true });
        lblLatest = new Label { Text = "-", Location = new Point(100, 100), AutoSize = true };
        p.AddRange(new Control[] { lblCurrent, lblLatest });

        progress = new ProgressBar { Location = new Point(20, 142), Width = 380, Height = 16 };
        lblStatus = new Label { Location = new Point(20, 168), Width = 380, Height = 40 };
        p.AddRange(new Control[] { progress, lblStatus });

        btnCheck = new Button { Text = "업데이트 확인", Location = new Point(20, 216), Size = new Size(380, 32) };
        btnCheck.Click += async delegate { await RunUpdateAsync(); };
        p.Add(btnCheck);

        p.Add(new Label { Text = "파일 위치", Location = new Point(20, 280), AutoSize = true });
        txtDir = new TextBox { Location = new Point(20, 304), Width = 380, ReadOnly = true };
        btnChange = new Button { Text = "변경", Location = new Point(20, 334), Size = new Size(80, 28) };
        btnOpenDir = new Button { Text = "폴더 열기", Location = new Point(108, 334), Size = new Size(90, 28) };
        btnChange.Click += delegate { ChangeDir(); };
        btnOpenDir.Click += delegate { if (Directory.Exists(files.Dir)) Process.Start("explorer.exe", "\"" + files.Dir + "\""); };
        p.AddRange(new Control[] { txtDir, btnChange, btnOpenDir });

        btnBack = new Button { Text = "메인으로", Location = new Point(310, 386), Size = new Size(90, 30), Visible = false };
        btnBack.Click += delegate { ShowMain(); };
        p.Add(btnBack);
    }

    void BuildMainPanel()
    {
        var p = pnlMain.Controls;
        p.Add(Title("XDWorld-Multi"));

        var btnHost = new Button { Text = "새 방 만들기", Location = new Point(20, 58), Size = new Size(380, 36) };
        btnHost.Click += delegate { OpenPage("?host=1"); };
        p.Add(btnHost);

        p.Add(new Label { Text = "내 방 목록", Location = new Point(20, 112), AutoSize = true });
        lstRooms = new ListView { Location = new Point(20, 136), Size = new Size(380, 140), View = View.Details, FullRowSelect = true, MultiSelect = false, HideSelection = false };
        lstRooms.Columns.Add("방 코드", 130);
        lstRooms.Columns.Add("마지막으로 연 시간", 225);
        lstRooms.SelectedIndexChanged += delegate { RefreshRoomButtons(); };
        lstRooms.DoubleClick += delegate { OpenSelectedRoom(); };
        lblEmpty = new Label { Text = "만든 방이 여기에 나와요", Location = new Point(140, 200), AutoSize = true, ForeColor = Color.DimGray, BackColor = SystemColors.Window };
        p.Add(lblEmpty);
        p.Add(lstRooms);

        btnOpenRoom = new Button { Text = "열기", Location = new Point(20, 284), Size = new Size(90, 28) };
        btnRemoveRoom = new Button { Text = "목록에서 빼기", Location = new Point(118, 284), Size = new Size(120, 28) };
        btnOpenRoom.Click += delegate { OpenSelectedRoom(); };
        btnRemoveRoom.Click += delegate
        {
            if (lstRooms.SelectedItems.Count == 0) return;
            string code = lstRooms.SelectedItems[0].Text;
            if (MessageBox.Show(this, code + " 방을 목록에서 뺄까요?", "목록에서 빼기", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            RoomList.Remove(code);
            LoadRooms();
        };
        p.AddRange(new Control[] { btnOpenRoom, btnRemoveRoom });

        p.Add(new Label { Text = "방 코드로 입장", Location = new Point(20, 334), AutoSize = true });
        txtCode = new TextBox { Location = new Point(130, 331), Width = 90, MaxLength = 5, CharacterCasing = CharacterCasing.Upper };
        var btnJoin = new Button { Text = "입장", Location = new Point(228, 328), Size = new Size(70, 28) };
        var btnSolo = new Button { Text = "혼자 열기", Location = new Point(306, 328), Size = new Size(94, 28) };
        btnJoin.Click += delegate { Join(); };
        txtCode.KeyDown += delegate (object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Join(); } };
        btnSolo.Click += delegate { OpenPage(""); };
        p.AddRange(new Control[] { txtCode, btnJoin, btnSolo });

        lblVersion = new Label { Location = new Point(20, 394), AutoSize = true, ForeColor = Color.DimGray };
        var btnUpdate = new Button { Text = "업데이트", Location = new Point(310, 386), Size = new Size(90, 30) };
        btnUpdate.Click += delegate { ShowUpdate(true); };
        p.AddRange(new Control[] { lblVersion, btnUpdate });
    }

    void ShowMain()
    {
        stayOnUpdate = false;
        pnlUpdate.Visible = false;
        pnlMain.Visible = true;
        LoadRooms();
        txtCode.Focus();
    }

    void ShowUpdate(bool byUser)
    {
        stayOnUpdate = byUser;
        pnlMain.Visible = false;
        pnlUpdate.Visible = true;
        btnBack.Visible = files.Installed && server.Port != 0 && !busy;
    }

    void LoadRooms()
    {
        lstRooms.BeginUpdate();
        lstRooms.Items.Clear();
        foreach (KeyValuePair<string, string> room in RoomList.Load())
            lstRooms.Items.Add(new ListViewItem(new[] { room.Key, room.Value }));
        lstRooms.EndUpdate();
        lblEmpty.Visible = lstRooms.Items.Count == 0;
        if (lblEmpty.Visible) lblEmpty.BringToFront();
        RefreshRoomButtons();
    }

    void RefreshRoomButtons()
    {
        btnOpenRoom.Enabled = btnRemoveRoom.Enabled = lstRooms.SelectedItems.Count > 0;
    }

    void OpenSelectedRoom()
    {
        if (lstRooms.SelectedItems.Count > 0) OpenPage("?host=" + lstRooms.SelectedItems[0].Text);
    }

    void RefreshInfo()
    {
        txtDir.Text = files.Dir + (files.Dev ? "  (개발 폴더)" : "");
        lblCurrent.Text = files.Installed ? files.ShortVersion() : "받기 전";
        lblVersion.Text = files.Installed ? "v " + files.ShortVersion() : "";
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
        AppFiles.CleanupOld();
        await RunUpdateAsync();
    }

    /* 업데이트 → (실행기가 바뀌었으면 다시 시작) → 서버 켜기 → 메인 화면 */
    async Task RunUpdateAsync()
    {
        if (busy) return;
        busy = true;
        RefreshInfo();
        btnBack.Visible = false;
        AppFiles target = files;
        UpdateResult r = await Task.Run(() => target.Update(Progress));
        busy = false;
        ShowLatest();

        if (r.LauncherReplaced && !testMode)
        {
            SetStatus(100, "실행기가 새 버전으로 바뀌어 다시 시작합니다…");
            await Task.Delay(800);
            server.Stop();
            try { Process.Start(AppFiles.ExePath); } catch { }
            Close();
            return;
        }

        RefreshInfo();
        if (!files.Installed)
        {
            SetStatus(0, r.Message + " · 그림판 파일이 없어 실행할 수 없어요. [업데이트 확인]으로 다시 시도하세요");
            return;
        }
        if (server.Port == 0 && !server.Start())
        {
            SetStatus(0, "포트 8765~8769 가 모두 사용 중이에요. 이미 열린 실행기가 있는지 확인하세요");
            return;
        }
        SetStatus(100, r.Message);
        if (stayOnUpdate) btnBack.Visible = true;
        else ShowMain();
    }

    void ShowLatest()
    {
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
            dlg.Description = "그림판 파일을 받을 위치를 고르세요. 그 안에 XDWorld-Multi 폴더를 만들어요.";
            if (dlg.ShowDialog(this) != DialogResult.OK) return;
            string dir = dlg.SelectedPath;
            if (!Path.GetFileName(dir.TrimEnd('\\')).Equals("XDWorld-Multi", StringComparison.OrdinalIgnoreCase))
                dir = Path.Combine(dir, "XDWorld-Multi");
            files = AppFiles.Resolve(dir);
            if (overrideDir == null) AppFiles.SaveDir(files.Dir);
            RefreshInfo();
            var _ = RunUpdateAsync();   // 새 위치에 받기. 서버는 같은 포트로 새 위치의 파일을 제공
        }
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        server.Stop();
        base.OnFormClosed(e);
    }
}
