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
using System.Drawing.Drawing2D;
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

/* 화면 공통: 흰 바탕, 둥근 모서리, 파란 그라데이션 주요 버튼, 선 아이콘(Segoe MDL2 Assets), 단어만 */
static class Ui
{
    public static readonly Color Back = Color.White;
    public static readonly Color Soft = Color.FromArgb(238, 243, 250);
    public static readonly Color SoftHover = Color.FromArgb(226, 235, 247);
    public static readonly Color Line = Color.FromArgb(221, 227, 236);
    public static readonly Color Selected = Color.FromArgb(225, 237, 253);
    public static readonly Color Accent = Color.FromArgb(42, 140, 255);
    public static readonly Color AccentDark = Color.FromArgb(11, 107, 216);
    public static readonly Color Text = Color.FromArgb(27, 35, 51);
    public static readonly Color Dim = Color.FromArgb(110, 119, 135);
    public static readonly Color Bad = Color.FromArgb(214, 69, 69);

    // Segoe MDL2 Assets 글자 아이콘
    public const string IcAdd = "", IcFolder = "", IcRemove = "", IcCode = "", IcEnter = "",
                        IcPerson = "", IcDownload = "", IcPlay = "", IcRefresh = "", IcNext = "";
    public const string IcHistory = "\uE81C", IcPeople = "\uE716", IcBack = "\uE72B";

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr w, string l);

    public static Font F(float size, FontStyle style)
    {
        return new Font("맑은 고딕", size, style);
    }

    public static Font IconFont(float size)
    {
        return new Font("Segoe MDL2 Assets", size, FontStyle.Regular);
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
    }

    public static Label Label(string text, int x, int y, float size, FontStyle style, Color color)
    {
        return new Label { Text = text, Location = new Point(x, y), AutoSize = true, Font = F(size, style), ForeColor = color };
    }

    public static RButton Button(string text, int x, int y, int w, int h, RButton.Kinds kind, string icon)
    {
        return new RButton
        {
            Text = text,
            Bounds = new Rectangle(x, y, w, h),
            Kind = kind,
            Icon = icon,
            Font = F(10f, kind == RButton.Kinds.Primary ? FontStyle.Bold : FontStyle.Regular)
        };
    }

    /* 둥근 흰 입력칸 (테두리 + 왼쪽 아이콘) */
    public static RoundBox Input(TextBox box, int x, int y, int w, int h, float size, string icon)
    {
        var p = new RoundBox { Bounds = new Rectangle(x, y, w, h), Fill = Back, Border = Line, Glyph = icon, Cursor = Cursors.IBeam };
        int left = icon != null ? 40 : 14;
        box.BorderStyle = BorderStyle.None;
        box.BackColor = Back;
        box.ForeColor = Text;
        box.Font = F(size, FontStyle.Regular);
        box.Bounds = new Rectangle(left, (h - box.PreferredHeight) / 2, w - left - 12, box.PreferredHeight);
        p.Controls.Add(box);
        p.Click += delegate { box.Focus(); };
        return p;
    }

    public static void Placeholder(TextBox box, string text)
    {
        box.HandleCreated += delegate { SendMessage(box.Handle, 0x1501, (IntPtr)1, text); };   // EM_SETCUEBANNER
    }

    public static GraphicsPath Round(RectangleF r, float radius)
    {
        float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        var p = new GraphicsPath();
        if (d <= 0) { p.AddRectangle(r); return p; }
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    /* 둥근 컨트롤의 모서리 밖은 부모 바탕색으로 */
    public static void ClearToParent(Control c, Graphics g)
    {
        g.Clear(c.Parent != null ? c.Parent.BackColor : Back);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
    }
}

/* 둥근 버튼: 주요(파란 그라데이션) / 연한 / 테두리 / 점선 / 글자만 */
class RButton : Control, IButtonControl
{
    public enum Kinds { Primary, Soft, Outline, Dashed, Ghost }

    Kinds kind;
    string icon;
    bool hover, down;
    public int Radius = 10;

    public RButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
        Cursor = Cursors.Hand;
    }

    public Kinds Kind { get { return kind; } set { kind = value; Invalidate(); } }
    public string Icon { get { return icon; } set { icon = value; Invalidate(); } }

    public DialogResult DialogResult { get; set; }
    public void NotifyDefault(bool value) { }
    public void PerformClick() { if (Enabled && Visible) OnClick(EventArgs.Empty); }

    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = down = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
    protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        Ui.ClearToParent(this, g);
        bool on = hover && Enabled;
        var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        Color fore = Ui.Text;
        using (GraphicsPath path = Ui.Round(r, Radius))
        {
            switch (kind)
            {
                case Kinds.Primary:
                    Color top = on ? Color.FromArgb(61, 151, 255) : Ui.Accent;
                    Color bottom = down ? Color.FromArgb(8, 92, 190) : (on ? Color.FromArgb(20, 116, 224) : Ui.AccentDark);
                    using (var b = new LinearGradientBrush(new RectangleF(0, 0, Width, Height), top, bottom, 90f)) g.FillPath(b, path);
                    fore = Color.White;
                    break;
                case Kinds.Soft:
                    using (var b = new SolidBrush(on ? Ui.SoftHover : Ui.Soft)) g.FillPath(b, path);
                    break;
                case Kinds.Outline:
                case Kinds.Dashed:
                    using (var b = new SolidBrush(on ? Color.FromArgb(243, 247, 252) : Ui.Back)) g.FillPath(b, path);
                    using (var p = new Pen(kind == Kinds.Dashed ? Color.FromArgb(195, 204, 217) : Ui.Line))
                    {
                        if (kind == Kinds.Dashed) p.DashPattern = new float[] { 4, 3 };
                        g.DrawPath(p, path);
                    }
                    break;
                default:
                    if (on) using (var b = new SolidBrush(Ui.Soft)) g.FillPath(b, path);
                    fore = Ui.Dim;
                    break;
            }
        }

        if (!Enabled) fore = Color.FromArgb(120, fore);
        var flags = TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter;
        Size ts = TextRenderer.MeasureText(g, Text, Font, Size.Empty, flags);
        int iw = 0;
        using (Font f = Ui.IconFont(Font.Size))
        {
            Size isz = Size.Empty;
            if (!string.IsNullOrEmpty(icon))
            {
                isz = TextRenderer.MeasureText(g, icon, f, Size.Empty, flags);
                iw = isz.Width + 7;
            }
            int x = (Width - iw - ts.Width) / 2;
            if (iw > 0) TextRenderer.DrawText(g, icon, f, new Rectangle(x, 1, isz.Width, Height), fore, flags);
            TextRenderer.DrawText(g, Text, Font, new Rectangle(x + iw, 0, ts.Width + 2, Height), fore, flags);
        }
        if (!Enabled) using (var b = new SolidBrush(Color.FromArgb(110, Color.White))) using (GraphicsPath path = Ui.Round(r, Radius)) g.FillPath(b, path);
    }
}

/* 둥근 판: 입력칸·목록의 바탕 */
class RoundBox : Panel
{
    public Color Fill = Ui.Soft;
    public Color Border = Color.Empty;
    public string Glyph;
    public int Radius = 10;

    public RoundBox()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        Ui.ClearToParent(this, g);
        using (GraphicsPath path = Ui.Round(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), Radius))
        {
            using (var b = new SolidBrush(Fill)) g.FillPath(b, path);
            if (Border != Color.Empty) using (var p = new Pen(Border)) g.DrawPath(p, path);
        }
        if (Glyph != null)
            using (Font f = Ui.IconFont(11f))
                TextRenderer.DrawText(g, Glyph, f, new Rectangle(14, 1, 22, Height), Ui.Dim, TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
    }
}

/* 둥근 진행 막대. Value -1 이면 왕복 애니메이션 */
class Bar : Control
{
    int value, pos;
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 25 };

    public Bar()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        timer.Tick += delegate
        {
            pos = (pos + 5) % (Width + 110);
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
        Graphics g = e.Graphics;
        Ui.ClearToParent(this, g);
        float rad = Height / 2f;
        using (GraphicsPath track = Ui.Round(new RectangleF(0, 0, Width, Height), rad))
        {
            using (var b = new SolidBrush(Color.FromArgb(230, 235, 242))) g.FillPath(b, track);
            g.SetClip(track);
            RectangleF fill = value < 0 ? new RectangleF(pos - 110, 0, 110, Height)
                                        : new RectangleF(0, 0, Width * Math.Min(value, 100) / 100f, Height);
            if (fill.Width > 0)
                using (GraphicsPath p = Ui.Round(fill, rad))
                using (var b = new LinearGradientBrush(new RectangleF(0, 0, Width, Height), Color.FromArgb(56, 156, 255), Ui.AccentDark, 0f))
                    g.FillPath(b, p);
            g.ResetClip();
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
    RButton btnBrowse, btnGo;
    Bar bar;
    Label lblStatus;

    public SetupForm(string overrideDir, bool test)
    {
        this.test = test;
        dir = overrideDir != null ? Path.GetFullPath(overrideDir) : (AppFiles.LoadSavedDir() ?? AppFiles.DefaultDir);
        Ui.Setup(this, "XDWorld-Multi 설치", 400, 270);

        Controls.Add(Ui.Label("XDWorld-Multi", 24, 22, 16f, FontStyle.Bold, Ui.Text));
        Controls.Add(Ui.Label("설치 위치", 26, 76, 9.5f, FontStyle.Bold, Ui.Text));
        txtDir = new TextBox { ReadOnly = true, Text = dir, TabStop = false };
        Controls.Add(Ui.Input(txtDir, 26, 102, 244, 42, 9.5f, Ui.IcFolder));
        txtDir.BackColor = Ui.Back;
        btnBrowse = Ui.Button("찾아보기", 278, 102, 96, 42, RButton.Kinds.Outline, Ui.IcFolder);
        btnBrowse.Click += delegate { Browse(); };
        Controls.Add(btnBrowse);

        bar = new Bar { Bounds = new Rectangle(26, 160, 348, 8), Visible = false };
        lblStatus = new Label { Bounds = new Rectangle(26, 174, 348, 20), ForeColor = Ui.Dim, Font = Ui.F(9f, FontStyle.Regular) };
        Controls.AddRange(new Control[] { bar, lblStatus });

        btnGo = Ui.Button("설치", 26, 204, 348, 46, RButton.Kinds.Primary, Ui.IcDownload);
        btnGo.Font = Ui.F(11f, FontStyle.Bold);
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
            btnGo.Icon = Ui.IcRefresh;
            btnGo.Enabled = btnBrowse.Enabled = true;
            return;
        }
        done = true;
        bar.Value = 100;
        lblStatus.Text = "완료";
        btnGo.Text = "실행";
        btnGo.Icon = Ui.IcPlay;
        btnGo.Enabled = true;
    }
}
#else

/* 이어하기 목록 (내가 만든 방 = 세이브). 한 줄 = "코드<TAB>마지막으로 연 시간<TAB>방 이름", 최근 것이 위 */
static class RoomList
{
    public static string FilePath;
    static readonly object Gate = new object();

    public static List<RoomItem> Load()
    {
        var list = new List<RoomItem>();
        lock (Gate)
        {
            try
            {
                if (File.Exists(FilePath))
                    foreach (string line in File.ReadAllLines(FilePath))
                    {
                        string[] a = line.Split('\t');
                        if (a.Length >= 2 && Valid(a[0]))
                            list.Add(new RoomItem { Code = a[0], Time = a[1], Name = a.Length > 2 ? a[2] : "" });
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

    public static string CleanName(string name)
    {
        name = (name ?? "").Replace("\t", " ").Replace("\r", " ").Replace("\n", " ").Trim();
        return name.Length > 30 ? name.Substring(0, 30) : name;
    }

    /* 방을 열 때마다 맨 위로. 이름이 비어 오면 전에 알던 이름을 유지 */
    public static void Touch(string code, string name)
    {
        lock (Gate)
        {
            var list = Load();
            RoomItem old = list.Find(r => r.Code == code);
            list.RemoveAll(r => r.Code == code);
            name = CleanName(name);
            if (name.Length == 0 && old != null) name = old.Name;
            list.Insert(0, new RoomItem { Code = code, Time = DateTime.Now.ToString("yyyy-MM-dd HH:mm"), Name = name });
            Save(list);
        }
    }

    public static void Remove(string code)
    {
        lock (Gate)
        {
            var list = Load();
            list.RemoveAll(r => r.Code == code);
            Save(list);
        }
    }

    static void Save(List<RoomItem> list)
    {
        var lines = new List<string>();
        foreach (var r in list) lines.Add(r.Code + "\t" + r.Time + "\t" + r.Name);
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
        File.WriteAllLines(FilePath, lines.ToArray());
    }
}

/* 참여하기 목록: Supabase 의 paint_list (방장이 150초 안에 "열려 있음" 신호를 보낸 방) */
static class OpenRooms
{
    const string Url = "https://cxgukkfubxpkpdfmcoww.supabase.co/rest/v1/rpc/paint_list";
    const string Key = "sb_publishable_Lo1dSxQiUsbml0rtWrAG7g_dJd9GR-c";   // 공개용 키 (index.html 과 같음)

    public static List<RoomItem> Fetch()
    {
        var req = (HttpWebRequest)WebRequest.Create(Url);
        req.Method = "POST";
        req.ContentType = "application/json";
        req.Headers["apikey"] = Key;
        req.Timeout = req.ReadWriteTimeout = 8000;
        byte[] body = Encoding.UTF8.GetBytes("{}");
        using (Stream s = req.GetRequestStream()) s.Write(body, 0, body.Length);
        string json;
        using (var res = req.GetResponse())
        using (var reader = new StreamReader(res.GetResponseStream(), Encoding.UTF8))
            json = reader.ReadToEnd();

        var list = new List<RoomItem>();
        var rows = new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<List<Dictionary<string, object>>>(json);
        if (rows != null)
            foreach (var row in rows)
            {
                string code = row.ContainsKey("code") ? row["code"] as string : null;
                if (!RoomList.Valid(code)) continue;
                int people = row.ContainsKey("people") && row["people"] is int ? (int)row["people"] : 0;
                list.Add(new RoomItem { Code = code, Name = RoomList.CleanName(row.ContainsKey("name") ? row["name"] as string : ""), People = people });
            }
        return list;
    }
}

class RoomItem
{
    public string Code, Time = "", Name = "";
    public int People;
    public string Title { get { return Name.Length > 0 ? Name : Code; } }
    public override string ToString() { return Code; }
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
                    RoomList.Touch(code, ctx.Request.QueryString["name"]);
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

/* 새로 만들기: 방 이름 정하는 창 */
class NameDialog : Form
{
    readonly TextBox txt = new TextBox { MaxLength = 30 };
    public string RoomName { get { return RoomList.CleanName(txt.Text); } }

    public NameDialog()
    {
        Ui.Setup(this, "새로 만들기", 320, 190);
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;

        Controls.Add(Ui.Label("방 이름", 22, 20, 10f, FontStyle.Bold, Ui.Text));
        Ui.Placeholder(txt, "이름");
        Controls.Add(Ui.Input(txt, 22, 48, 276, 44, 11f, null));

        var ok = Ui.Button("만들기", 22, 120, 180, 46, RButton.Kinds.Primary, Ui.IcAdd);
        ok.Font = Ui.F(11f, FontStyle.Bold);
        var cancel = Ui.Button("취소", 210, 120, 88, 46, RButton.Kinds.Outline, null);
        ok.Click += delegate
        {
            if (RoomName.Length == 0) { txt.Focus(); return; }
            DialogResult = DialogResult.OK;
        };
        cancel.Click += delegate { DialogResult = DialogResult.Cancel; };
        Controls.Add(ok);
        Controls.Add(cancel);
        AcceptButton = ok;
        CancelButton = cancel;
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        txt.Focus();
    }
}

/* 실행기: 업데이트 화면(새 버전이 있을 때만) → 첫 화면(새로 만들기 / 이어하기 / 참여하기) */
class LauncherForm : Form
{
    readonly AppFiles files;
    readonly FileServer server = new FileServer();
    readonly bool test;
    readonly bool needUpdate;
    readonly System.Windows.Forms.Timer joinTimer = new System.Windows.Forms.Timer { Interval = 10000 };
    string latest;
    bool busy, fetching;

    Panel pnlUpdate, pnlHome, pnlResume, pnlJoin;
    Label lblFromTo, lblStatus, lblVersion, lblHomeStatus, lblResumeStatus, lblJoinStatus;
    Bar bar;
    RButton btnRetry, btnSkip, btnOpen, btnRemove, btnEnter;
    ListBox lstSaves, lstOpen;

    public LauncherForm(AppFiles files, string latest, bool needUpdate, bool test)
    {
        this.files = files;
        this.latest = latest;
        this.needUpdate = needUpdate;
        this.test = test;
        RoomList.FilePath = Path.Combine(files.Dir, "rooms.txt");
        server.Files = delegate { return this.files; };
        server.RunUpdate = delegate { return RunUpdateFromPage(); };
        server.RoomsChanged = delegate { if (IsHandleCreated) BeginInvoke((Action)LoadSaves); };

        Ui.Setup(this, "XDWorld-Multi", 360, 470);
        pnlUpdate = new Panel { Dock = DockStyle.Fill, Visible = needUpdate };
        pnlHome = new Panel { Dock = DockStyle.Fill, Visible = !needUpdate };
        pnlResume = new Panel { Dock = DockStyle.Fill, Visible = false };
        pnlJoin = new Panel { Dock = DockStyle.Fill, Visible = false };
        BuildUpdate();
        BuildHome();
        BuildResume();
        BuildJoin();
        Controls.AddRange(new Control[] { pnlUpdate, pnlHome, pnlResume, pnlJoin });
        joinTimer.Tick += delegate { RefreshOpen(); };
        LoadSaves();
        RefreshVersion();
    }

    void Show(Panel p)
    {
        foreach (Panel x in new[] { pnlUpdate, pnlHome, pnlResume, pnlJoin }) x.Visible = x == p;
        joinTimer.Enabled = p == pnlJoin;
    }

    void BuildUpdate()
    {
        var c = pnlUpdate.Controls;
        c.Add(Ui.Label("업데이트", 26, 140, 18f, FontStyle.Bold, Ui.Text));
        lblFromTo = Ui.Label("", 28, 188, 12f, FontStyle.Regular, Ui.Text);
        bar = new Bar { Bounds = new Rectangle(28, 230, 304, 8) };
        lblStatus = new Label { Bounds = new Rectangle(28, 246, 304, 40), ForeColor = Ui.Dim, Font = Ui.F(9f, FontStyle.Regular) };
        btnRetry = Ui.Button("재시도", 28, 292, 148, 42, RButton.Kinds.Outline, Ui.IcRefresh);
        btnSkip = Ui.Button("건너뛰기", 184, 292, 148, 42, RButton.Kinds.Outline, Ui.IcNext);
        btnRetry.Visible = btnSkip.Visible = false;
        btnRetry.Click += async delegate { latest = null; await RunUpdateAsync(); };
        btnSkip.Click += delegate { StartMain(); };
        c.AddRange(new Control[] { lblFromTo, bar, lblStatus, btnRetry, btnSkip });
    }

    /* 첫 화면: 큰 버튼 3개 */
    void BuildHome()
    {
        var c = pnlHome.Controls;
        c.Add(Ui.Label("XDWorld-Multi", 22, 22, 16f, FontStyle.Bold, Ui.Text));
        lblVersion = new Label { Bounds = new Rectangle(236, 32, 100, 20), TextAlign = ContentAlignment.MiddleRight, ForeColor = Ui.Dim, Font = Ui.F(8.5f, FontStyle.Regular) };
        c.Add(lblVersion);

        var btnNew = BigButton("새로 만들기", 104, RButton.Kinds.Primary, Ui.IcAdd);
        var btnResume = BigButton("이어하기", 186, RButton.Kinds.Soft, Ui.IcHistory);
        var btnJoin = BigButton("참여하기", 268, RButton.Kinds.Soft, Ui.IcPeople);
        btnNew.Click += delegate { NewRoom(); };
        btnResume.Click += delegate { LoadSaves(); Show(pnlResume); };
        btnJoin.Click += delegate { Show(pnlJoin); RefreshOpen(); };
        c.AddRange(new Control[] { btnNew, btnResume, btnJoin });

        var btnSolo = Ui.Button("혼자", 18, 432, 74, 28, RButton.Kinds.Ghost, Ui.IcPerson);
        btnSolo.Font = Ui.F(9.5f, FontStyle.Regular);
        btnSolo.Click += delegate { OpenPage(""); };
        lblHomeStatus = StatusLabel(96, 436, 240);
        c.AddRange(new Control[] { btnSolo, lblHomeStatus });
    }

    static RButton BigButton(string text, int y, RButton.Kinds kind, string icon)
    {
        var b = Ui.Button(text, 24, y, 312, 66, kind, icon);
        b.Font = Ui.F(13f, FontStyle.Bold);
        b.Radius = 14;
        return b;
    }

    static Label StatusLabel(int x, int y, int w)
    {
        return new Label { Bounds = new Rectangle(x, y, w, 20), TextAlign = ContentAlignment.MiddleRight, ForeColor = Ui.Bad, Font = Ui.F(9f, FontStyle.Regular), AutoEllipsis = true };
    }

    /* 목록 화면 위쪽: 뒤로 + 제목 */
    void Header(Panel p, string title)
    {
        var back = Ui.Button("", 12, 16, 40, 38, RButton.Kinds.Ghost, Ui.IcBack);
        back.Click += delegate { Show(pnlHome); };
        p.Controls.Add(back);
        p.Controls.Add(Ui.Label(title, 54, 20, 15f, FontStyle.Bold, Ui.Text));
    }

    /* 둥근 판 안의 목록. 한 줄 = 제목(방 이름) + 아래 작은 글씨(코드) + 오른쪽 글씨 */
    ListBox MakeList(Panel parent, int y, int h, Func<RoomItem, string> right)
    {
        var box = new RoundBox { Bounds = new Rectangle(24, y, 312, h), Fill = Color.FromArgb(244, 247, 251), Radius = 12 };
        var list = new ListBox
        {
            Bounds = new Rectangle(6, 6, 300, h - 12),
            BorderStyle = BorderStyle.None,
            BackColor = box.Fill,
            ForeColor = Ui.Text,
            DrawMode = DrawMode.OwnerDrawFixed,
            ItemHeight = 50,
            IntegralHeight = false
        };
        var titleFont = Ui.F(10.5f, FontStyle.Bold);
        var smallFont = Ui.F(8.5f, FontStyle.Regular);
        var rightFont = Ui.F(9.5f, FontStyle.Regular);
        list.DrawItem += delegate (object s, DrawItemEventArgs e)
        {
            if (e.Index < 0) return;
            var item = (RoomItem)list.Items[e.Index];
            bool selected = (e.State & DrawItemState.Selected) != 0;
            Graphics g = e.Graphics;
            Rectangle r = e.Bounds;
            using (var b = new SolidBrush(box.Fill)) g.FillRectangle(b, r);
            if (selected)
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (GraphicsPath p = Ui.Round(new RectangleF(r.X, r.Y + 2, r.Width - 1, r.Height - 4), 9))
                using (var b = new SolidBrush(Ui.Selected)) g.FillPath(b, p);
            }
            var flags = TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding;
            TextRenderer.DrawText(g, item.Title, titleFont, new Rectangle(r.X + 14, r.Y + 7, 190, 20), Ui.Text, flags);
            TextRenderer.DrawText(g, item.Code, smallFont, new Rectangle(r.X + 14, r.Y + 28, 190, 16), Ui.Dim, flags);
            TextRenderer.DrawText(g, right(item), rightFont, new Rectangle(r.Right - 104, r.Y, 92, r.Height), Ui.Dim,
                                  flags | TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
        };
        box.Controls.Add(list);
        parent.Controls.Add(box);
        return list;
    }

    /* 이어하기: 내 세이브 → 방장으로 열기 (열려 있는 동안 참여하기 목록에 나옴) */
    void BuildResume()
    {
        Header(pnlResume, "이어하기");
        lstSaves = MakeList(pnlResume, 70, 272, item => item.Time.Length > 5 ? item.Time.Substring(5) : item.Time);
        lstSaves.SelectedIndexChanged += delegate { btnOpen.Enabled = btnRemove.Enabled = lstSaves.SelectedItem != null; };
        lstSaves.DoubleClick += delegate { OpenSave(); };

        btnOpen = Ui.Button("열기", 24, 354, 196, 46, RButton.Kinds.Primary, Ui.IcPlay);
        btnOpen.Font = Ui.F(11f, FontStyle.Bold);
        btnRemove = Ui.Button("빼기", 228, 354, 108, 46, RButton.Kinds.Soft, Ui.IcRemove);
        btnOpen.Click += delegate { OpenSave(); };
        btnRemove.Click += delegate { RemoveSave(); };
        lblResumeStatus = StatusLabel(24, 414, 312);
        pnlResume.Controls.AddRange(new Control[] { btnOpen, btnRemove, lblResumeStatus });
    }

    /* 참여하기: 지금 열린 방 전부 (10초마다 새로 받음) */
    void BuildJoin()
    {
        Header(pnlJoin, "참여하기");
        var refresh = Ui.Button("", 296, 16, 40, 38, RButton.Kinds.Ghost, Ui.IcRefresh);
        refresh.Click += delegate { RefreshOpen(); };
        pnlJoin.Controls.Add(refresh);
        lstOpen = MakeList(pnlJoin, 70, 272, item => item.People + "명");
        lstOpen.SelectedIndexChanged += delegate { btnEnter.Enabled = lstOpen.SelectedItem != null; };
        lstOpen.DoubleClick += delegate { EnterOpen(); };

        btnEnter = Ui.Button("입장", 24, 354, 312, 46, RButton.Kinds.Primary, Ui.IcEnter);
        btnEnter.Font = Ui.F(11f, FontStyle.Bold);
        btnEnter.Enabled = false;
        btnEnter.Click += delegate { EnterOpen(); };
        lblJoinStatus = StatusLabel(24, 414, 312);
        lblJoinStatus.TextAlign = ContentAlignment.MiddleCenter;
        lblJoinStatus.ForeColor = Ui.Dim;
        pnlJoin.Controls.AddRange(new Control[] { btnEnter, lblJoinStatus });
    }

    void NewRoom()
    {
        using (var dlg = new NameDialog())
        {
            if (dlg.ShowDialog(this) != DialogResult.OK) return;
            OpenPage("?host=1&name=" + Uri.EscapeDataString(dlg.RoomName));
        }
    }

    void LoadSaves()
    {
        string keep = lstSaves.SelectedItem != null ? ((RoomItem)lstSaves.SelectedItem).Code : null;
        lstSaves.BeginUpdate();
        lstSaves.Items.Clear();
        foreach (RoomItem r in RoomList.Load())
        {
            lstSaves.Items.Add(r);
            if (r.Code == keep) lstSaves.SelectedItem = r;
        }
        lstSaves.EndUpdate();
        btnOpen.Enabled = btnRemove.Enabled = lstSaves.SelectedItem != null;
        lblResumeStatus.ForeColor = Ui.Dim;
        lblResumeStatus.TextAlign = ContentAlignment.MiddleCenter;
        lblResumeStatus.Text = lstSaves.Items.Count == 0 ? "없음" : "";
    }

    void OpenSave()
    {
        var room = lstSaves.SelectedItem as RoomItem;
        if (room != null) OpenPage("?host=" + room.Code);
    }

    void RemoveSave()
    {
        var room = lstSaves.SelectedItem as RoomItem;
        if (room == null) return;
        if (MessageBox.Show(this, room.Title + " 빼기", "이어하기", MessageBoxButtons.OKCancel) != DialogResult.OK) return;
        RoomList.Remove(room.Code);
        LoadSaves();
    }

    async void RefreshOpen()
    {
        if (fetching) return;
        fetching = true;
        if (lstOpen.Items.Count == 0) lblJoinStatus.Text = "확인 중";
        List<RoomItem> rooms = null;
        try { rooms = await Task.Run(() => OpenRooms.Fetch()); } catch { }
        fetching = false;
        if (rooms == null)
        {
            lblJoinStatus.Text = "연결 실패";
            return;
        }
        string keep = lstOpen.SelectedItem != null ? ((RoomItem)lstOpen.SelectedItem).Code : null;
        lstOpen.BeginUpdate();
        lstOpen.Items.Clear();
        foreach (RoomItem r in rooms)
        {
            lstOpen.Items.Add(r);
            if (r.Code == keep) lstOpen.SelectedItem = r;
        }
        lstOpen.EndUpdate();
        btnEnter.Enabled = lstOpen.SelectedItem != null;
        lblJoinStatus.Text = rooms.Count == 0 ? "없음" : "";
    }

    void EnterOpen()
    {
        var room = lstOpen.SelectedItem as RoomItem;
        if (room != null) OpenPage("?join=" + room.Code);
    }

    void RefreshVersion()
    {
        lblVersion.Text = files.Installed ? "v " + files.ShortVersion() : "";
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
        Show(pnlUpdate);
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

    /* 서버 켜기 → 첫 화면 */
    void StartMain()
    {
        RefreshVersion();
        Show(pnlHome);
        if (server.Port == 0 && !server.Start()) lblHomeStatus.Text = "포트 사용 중";
        else lblHomeStatus.Text = "";
    }

    /* 페이지가 업데이트를 요청할 때 (서버 스레드에서 호출) */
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
        joinTimer.Dispose();
        server.Stop();
        base.OnFormClosed(e);
    }
}
#endif
