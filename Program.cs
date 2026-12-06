// 柒嘿指针 v1.4 — 以柒嘿(黑猫)为主题的 Windows 鼠标指针美化工具
// 单文件 WPF + GDI+ 矢量绘制, csc 编译, 不驻留、不注入, 只写 .cur 与系统光标注册表
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using SD = System.Drawing;
using SD2 = System.Drawing.Drawing2D;
using SDI = System.Drawing.Imaging;
using WF = System.Windows.Forms;

namespace QiheiCursor
{
    internal static class Program
    {
        public static string Root;
        public static string CurDir;
        public static string DataDir;

        // 生成一整套光标(静态 .cur + 动画 .ani)
        internal static void Generate(string dir, int size, bool rgb)
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Directory.CreateDirectory(dir);
            foreach (var r in Roles.All)
            {
                int hx = (int)Math.Round(r.HX * size / 32.0);
                int hy = (int)Math.Round(r.HY * size / 32.0);
                if (rgb && (r.Key == "Arrow" || r.Key == "Hand"))
                {
                    int nf = 24;
                    var rgbFrames = new List<byte[]>();
                    for (int f = 0; f < nf; f++)
                    {
                        Art.ApplyRgb(360.0 * f / nf);
                        using (var bmp = Art.Render(r.Key, size))
                            rgbFrames.Add(CurWriter.Bytes(bmp, hx, hy));
                    }
                    AniWriter.Write(Path.Combine(dir, r.Key + ".ani"), rgbFrames, 3);
                    Art.ApplyRgb(0);
                }
                int n = Art.AniFrames(r.Key);
                if (n > 0)
                {
                    var frames = new List<byte[]>();
                    for (int f = 0; f < n; f++)
                    {
                        using (var bmp = Art.RenderAni(r.Key, size, f, n))
                            frames.Add(CurWriter.Bytes(bmp, hx, hy));
                    }
                    AniWriter.Write(Path.Combine(dir, r.Key + ".ani"), frames, Art.AniRate(r.Key));
                }
                using (var bmp = Art.Render(r.Key, size))
                    CurWriter.Write(Path.Combine(dir, r.Key + ".cur"), bmp, hx, hy);
            }
        }
        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);
        private static Mutex _inst;
        [STAThread]
        private static void Main(string[] args)
        {
            if (args != null && args.Length >= 2 && args[0] == "--dump")
            {
                int dumpSize = 128;
                if (args.Length >= 3) int.TryParse(args[2], out dumpSize);
                foreach (var r in Roles.All)
                {
                    using (var bmp = Art.Render(r.Key, dumpSize))
                        bmp.Save(Path.Combine(args[1], r.Key + ".png"), SDI.ImageFormat.Png);
                }
                return;
            }
            if (args != null && args.Length >= 2 && args[0] == "--make-logo")
            {
                using (var bmp = Art.CatIcon(512)) bmp.Save(args[1] + ".png", SDI.ImageFormat.Png);
                CurWriter.WriteIco(args[1] + ".ico", new[] { 16, 24, 32, 48, 64, 128, 256 });
                return;
            }
            if (args != null && args.Length >= 1 && args[0] == "--check-update")
            {
                var ev = new System.Threading.ManualResetEvent(false);
                Updater.Info got = null;
                string gerr = null;
                Updater.Check(delegate(Updater.Info i, string e) { got = i; gerr = e; ev.Set(); });
                ev.WaitOne(20000);
                string line = got == null ? ("ERR=" + (gerr == null ? "timeout" : gerr))
                    : ("LATEST=" + got.Tag + " URL=" + got.Url + " CMP=" + Updater.Compare(Updater.AppVer, got.Tag));
                System.IO.File.WriteAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "qc_check.txt"), line);
                return;
            }            if (args != null && args.Length >= 2 && args[0] == "--make-ico")
            {
                CurWriter.WriteIco(args[1], new[] { 16, 24, 32, 48, 64, 256 });
                return;
            }

            bool firstInst = true;
            try { _inst = new Mutex(true, "QiheiCursor_Single_App", out firstInst); } catch { }
            if (!firstInst)
            {
                var me = System.Diagnostics.Process.GetCurrentProcess();
                foreach (var pr in System.Diagnostics.Process.GetProcessesByName(me.ProcessName))
                {
                    if (pr.Id == me.Id) continue;
                    IntPtr h = pr.MainWindowHandle;
                    if (h == IntPtr.Zero) continue;
                    ShowWindow(h, 9);
                    SetForegroundWindow(h);
                    break;
                }
                return;
            }
            DataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "QiheiCursor");
            Directory.CreateDirectory(DataDir);
            CurDir = Path.Combine(DataDir, "cursors");
            Directory.CreateDirectory(CurDir);

            var app = new App();
            app.InitializeComponent();

            if (args != null && args.Length >= 1)
            {
                if (args[0] == "--apply")
                {
                    int sz = 48;
                    if (args.Length > 1) int.TryParse(args[1], out sz);
                    var th = Themes.Get(Cfg.Get("theme", "ink"));
                    Themes.Use(th);
                    string dir = Path.Combine(CurDir, "s" + sz);
                    Generate(dir, sz, th.Rgb);
                    CursorSys.Apply(dir, sz);
                    return;
                }
                if (args[0] == "--restore") { CursorSys.Restore(); return; }
                if (args[0] == "--skin")
                {
                    // --skin <slug|链接>  下载并应用在线皮肤; --skin off 回到柒嘿
                    if (args.Length < 2) return;
                    if (args[1] == "off") Packs.Clear();
                    else
                    {
                        Packs.Fetched fr = Packs.Fetch(args[1], null);
                        if (fr.Err != null)
                        {
                            System.IO.File.WriteAllText(Path.Combine(Path.GetTempPath(), "qc_skin.txt"), "ERR=" + fr.Err, Encoding.UTF8);
                            return;
                        }
                        Packs.Commit(fr);
                        Packs.BuildThumb(fr.Id);
                        System.IO.File.WriteAllText(Path.Combine(Path.GetTempPath(), "qc_skin.txt"), "OK=" + fr.Name, Encoding.UTF8);
                    }
                    int sk = Cfg.GetInt("size", 32);
                    var th2 = Themes.Get(Cfg.Get("theme", "ink"));
                    Themes.Use(th2);
                    string d2 = Path.Combine(CurDir, "s" + sk);
                    if (!Directory.Exists(d2)) Generate(d2, sk, th2.Rgb);
                    CursorSys.Apply(d2, sk);
                    return;
                }
            }

            app.Run(new MainWindow());
        }
    }

    internal static class Cfg
    {
        public static string File { get { return Path.Combine(Program.DataDir, "cfg.txt"); } }

        private static Dictionary<string, string> Load()
        {
            var map = new Dictionary<string, string>();
            try
            {
                if (!System.IO.File.Exists(File)) return map;
                foreach (var line in System.IO.File.ReadAllLines(File, Encoding.UTF8))
                {
                    int i = line.IndexOf('=');
                    if (i > 0) map[line.Substring(0, i)] = line.Substring(i + 1);
                }
            }
            catch { }
            return map;
        }

        public static string Get(string key, string def)
        {
            var map = Load();
            string v;
            return map.TryGetValue(key, out v) ? v : def;
        }

        public static int GetInt(string key, int def)
        {
            int v;
            return int.TryParse(Get(key, ""), out v) ? v : def;
        }

        public static void Set(string key, string val)
        {
            var map = Load();
            map[key] = val;
            var sb = new StringBuilder();
            foreach (var kv in map) sb.AppendLine(kv.Key + "=" + kv.Value);
            try { System.IO.File.WriteAllText(File, sb.ToString(), new UTF8Encoding(false)); } catch { }
        }
    }

    // ==================== 在线皮肤（GitHub 精简包） ====================
    internal static class Packs
    {
        public static string SkinDir { get { return Path.Combine(Program.DataDir, "skin"); } }
        public static string CacheDir { get { return Path.Combine(Program.DataDir, "packs"); } }
        public static string ThumbDir { get { return Path.Combine(Program.DataDir, "thumbs"); } }

        public class Pack
        {
            public string Id;
            public string Name;
            public string Cat;
            public string Desc;
            public string Tint;
            public Pack(string id, string name, string cat, string desc, string tint)
            {
                this.Id = id; this.Name = name; this.Cat = cat; this.Desc = desc; this.Tint = tint;
            }
        }

        // 直连 GitHub 在国内经常被掐断，默认走加速通道，失败再依次回退
        public static string[] Urls(string id)
        {
            string raw = "https://github.com/xiaowu-fox/qihei-cursor/releases/download/packs-v1/" + id + ".zip";
            return new string[]
            {
                "https://gh-proxy.com/" + raw,
                "https://ghproxy.net/" + raw,
                raw
            };
        }

        public static readonly Pack[] All = new Pack[]
        {
            new Pack("bibata-modern-classic", "Bibata 现代·黑", "极简", "细长锐角的黑箭头，业界标杆", "111418"),
            new Pack("bibata-modern-ice",    "Bibata 现代·冰", "极简", "同款造型的白色版，深色壁纸友好", "E8ECF2"),
            new Pack("macos",                "macOS 指针",     "极简", "苹果那套，柔和圆角", "1B1D22"),
            new Pack("breezex-black",        "BreezeX 黑",     "极简", "KDE 风格，厚实稳重", "15171C")
        };

        public static Pack Find(string id)
        {
            for (int i = 0; i < All.Length; i++) if (All[i].Id == id) return All[i];
            return null;
        }

        public static string ActiveId { get { return Cfg.Get("skin", ""); } }
        public static string ActiveName { get { return Cfg.Get("skinname", ""); } }
        public static bool Active { get { return ActiveId.Length > 0; } }

        public static string SkinFile(string key)
        {
            string a = Path.Combine(SkinDir, key + ".ani");
            if (File.Exists(a)) return a;
            string c = Path.Combine(SkinDir, key + ".cur");
            if (File.Exists(c)) return c;
            return null;
        }

        public static string ThumbFile(string id)
        {
            return Path.Combine(ThumbDir, id + ".png");
        }

        public static bool IsCached(string id)
        {
            string z = Path.Combine(CacheDir, id + ".zip");
            try { return File.Exists(z) && new FileInfo(z).Length > 5000; }
            catch { return false; }
        }

        public static void Clear()
        {
            try { if (Directory.Exists(SkinDir)) Directory.Delete(SkinDir, true); }
            catch { }
            Cfg.Set("skin", "");
            Cfg.Set("skinname", "");
        }

        public class Fetched
        {
            public string Err;
            public string Id;
            public string Name;
            public string Dir;
        }

        // 编译时嵌在 exe 里的精简包，不联网也能装
        private static bool FromBundle(string id, string path)
        {
            try
            {
                var asm = typeof(Packs).Assembly;
                using (var s = asm.GetManifestResourceStream("QiheiCursor.packs." + id + ".zip"))
                {
                    if (s == null) return false;
                    using (var f = File.Create(path))
                    {
                        byte[] buf = new byte[16384];
                        int rd;
                        while ((rd = s.Read(buf, 0, buf.Length)) > 0) f.Write(buf, 0, rd);
                    }
                    return true;
                }
            }
            catch { return false; }
        }

        // 下载并解到一个临时目录，等用户确认后再 Commit
        public static Fetched Fetch(string id, Action<int> progress)
        {
            var r = new Fetched();
            r.Id = id;
            Pack p = Find(id);
            r.Name = p != null ? p.Name : id;
            try
            {
                System.Net.ServicePointManager.SecurityProtocol = (System.Net.SecurityProtocolType)3072;
                Directory.CreateDirectory(CacheDir);
                string zip = Path.Combine(CacheDir, id + ".zip");
                if (!IsCached(id))
                {
                    if (File.Exists(zip)) File.Delete(zip);
                    // 先用 exe 里自带的包；没有这个 id 才走网络
                    if (FromBundle(id, zip)) { }
                    else if (!DownloadResume(Urls(id), zip, progress))
                    {
                        try { File.Delete(zip); } catch { }
                        r.Err = "网络不通，换个网络再试";
                        return r;
                    }
                }
                if (progress != null) progress(100);

                string temp = Path.Combine(Path.GetTempPath(), "qp_" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(temp);
                int n = 0;
                using (var fs = File.OpenRead(zip))
                using (var za = new System.IO.Compression.ZipArchive(fs, System.IO.Compression.ZipArchiveMode.Read))
                {
                    foreach (var e in za.Entries)
                    {
                        string fn = Path.GetFileName(e.FullName);
                        if (fn.Length == 0) continue;
                        string low = fn.ToLowerInvariant();
                        if (!low.EndsWith(".cur") && !low.EndsWith(".ani")) continue;
                        string key = Path.GetFileNameWithoutExtension(fn);
                        if (!IsRole(key)) continue;
                        string dst = Path.Combine(temp, key + (low.EndsWith(".ani") ? ".ani" : ".cur"));
                        if (File.Exists(dst)) continue;
                        using (var s = e.Open())
                        using (var d = File.Create(dst))
                        {
                            byte[] buf = new byte[8192];
                            int rd;
                            while ((rd = s.Read(buf, 0, buf.Length)) > 0) d.Write(buf, 0, rd);
                        }
                        n++;
                    }
                }
                if (n == 0)
                {
                    try { Directory.Delete(temp, true); } catch { }
                    r.Err = "包内没有识别到光标文件";
                    return r;
                }
                r.Dir = temp;
                return r;
            }
            catch (Exception ex) { r.Err = ex.Message; return r; }
        }

        // 这个网络对 GitHub 的单连接会拦腰截断，所以要能接着上一段续传；
        // 一个源彻底不行就换下一个，已下的部分接着用
        private static bool DownloadResume(string[] urls, string path, Action<int> progress)
        {
            for (int ui = 0; ui < urls.Length; ui++)
            {
                string url = urls[ui];
                long total = 0;
                long lastLen = -1;
                for (int attempt = 0; attempt < 3; attempt++)
                {
                    long have = File.Exists(path) ? new FileInfo(path).Length : 0;
                    if (total > 0 && have >= total) break;
                    try
                    {
                        var req = (System.Net.HttpWebRequest)System.Net.WebRequest.Create(url);
                        req.UserAgent = "qihei-cursor";
                        req.Timeout = 9000;
                        req.ReadWriteTimeout = 9000;
                        long before = have;
                        if (have > 0) req.AddRange(have);
                        using (var resp = req.GetResponse())
                        using (var s = resp.GetResponseStream())
                        using (var f = new FileStream(path, before > 0 ? FileMode.Append : FileMode.Create, FileAccess.Write))
                        {
                            // 总长直接从 GET 的响应头拿, 省掉一次 HEAD 往返
                            if (total <= 0 && resp.ContentLength > 0) total = before + resp.ContentLength;
                            byte[] buf = new byte[32768];
                            int rd;
                            while ((rd = s.Read(buf, 0, buf.Length)) > 0)
                            {
                                f.Write(buf, 0, rd);
                                have += rd;
                                if (progress != null && total > 0) progress((int)Math.Min(99, have * 100 / total));
                            }
                        }
                    }
                    catch { }
                    Thread.Sleep(150);

                    long got = File.Exists(path) ? new FileInfo(path).Length : 0;
                    if (total > 0 && got >= total) break;
                    if (got <= lastLen) break;   // 完全没有进展，别死磕，换下一个源
                    lastLen = got;
                }

                long fin = File.Exists(path) ? new FileInfo(path).Length : 0;
                if (fin > 20000 && (total <= 0 || fin >= total))
                {
                    if (progress != null) progress(100);
                    return true;
                }
            }
            return false;
        }

        private static bool IsRole(string key)
        {
            foreach (var role in Roles.All)
                if (string.Equals(role.Key, key, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        public static bool HasBoth(string dir)
        {
            bool a = File.Exists(Path.Combine(dir, "Arrow.cur")) || File.Exists(Path.Combine(dir, "Arrow.ani"));
            bool h = File.Exists(Path.Combine(dir, "Hand.cur")) || File.Exists(Path.Combine(dir, "Hand.ani"));
            return a && h;
        }

        public static bool HasRole(string dir, string role)
        {
            if (dir == null) return false;
            return File.Exists(Path.Combine(dir, role + ".cur")) || File.Exists(Path.Combine(dir, role + ".ani"));
        }

        public static string FindRole(string dir, string role)
        {
            if (dir == null) return null;
            string a = Path.Combine(dir, role + ".ani");
            if (File.Exists(a)) return a;
            string c = Path.Combine(dir, role + ".cur");
            if (File.Exists(c)) return c;
            return null;
        }

        // 柒嘿自己的指针按尺寸分目录存（cursors\s42 之类），挨个找一遍
        public static string FindRoleLocal(string role)
        {
            try
            {
                string sz = Cfg.Get("size", "42");
                string f = FindRole(Path.Combine(Program.CurDir, "s" + sz), role);
                if (f != null) return f;
                foreach (var sub in Directory.GetDirectories(Program.CurDir))
                {
                    f = FindRole(sub, role);
                    if (f != null) return f;
                }
                return FindRole(Program.CurDir, role);
            }
            catch { return null; }
        }

        // 用户点了「使用这套」之后才落到 skin 目录
        public static void Commit(Fetched f)
        {
            try { if (Directory.Exists(SkinDir)) Directory.Delete(SkinDir, true); }
            catch { }
            Directory.CreateDirectory(SkinDir);
            foreach (var file in Directory.GetFiles(f.Dir))
            {
                string name = Path.GetFileName(file);
                File.Copy(file, Path.Combine(SkinDir, name), true);
            }
            try { Directory.Delete(f.Dir, true); } catch { }
            Cfg.Set("skin", f.Id);
            Cfg.Set("skinname", f.Name);
            Cfg.Set("skindesc", "");
        }

        // 用已安装的皮肤文件生成一张预览图（左箭头右手型，深色渐变底，像个小展柜）
        public static void BuildThumb(string id)
        {
            try
            {
                string a = Path.Combine(SkinDir, "Arrow.ani");
                if (!File.Exists(a)) a = Path.Combine(SkinDir, "Arrow.cur");
                string h = Path.Combine(SkinDir, "Hand.ani");
                if (!File.Exists(h)) h = Path.Combine(SkinDir, "Hand.cur");
                if (!File.Exists(a) && !File.Exists(h)) return;

                Directory.CreateDirectory(ThumbDir);
                int W = 180, H = 102;
                using (var bmp = new SD.Bitmap(W, H))
                using (var g = SD.Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SD2.SmoothingMode.HighQuality;
                    g.InterpolationMode = SD2.InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = SD2.PixelOffsetMode.HighQuality;
                    g.CompositingQuality = SD2.CompositingQuality.HighQuality;

                    using (var bg = new SD2.LinearGradientBrush(new SD.Rectangle(0, 0, W, H),
                        SD.Color.FromArgb(255, 48, 51, 61), SD.Color.FromArgb(255, 14, 15, 19), 90f))
                        g.FillRectangle(bg, 0, 0, W, H);

                    // 左上角一团柔光，让指针浮起来
                    using (var gp = new SD2.GraphicsPath())
                    {
                        gp.AddEllipse(-70, -90, W + 90, H + 120);
                        using (var pb = new SD2.PathGradientBrush(gp))
                        {
                            pb.CenterColor = SD.Color.FromArgb(46, 255, 255, 255);
                            pb.SurroundColors = new SD.Color[] { SD.Color.FromArgb(0, 255, 255, 255) };
                            g.FillPath(pb, gp);
                        }
                    }

                    if (File.Exists(a)) DrawCursor(g, a, new SD.Rectangle(20, 18, 72, 66));
                    if (File.Exists(h)) DrawCursor(g, h, new SD.Rectangle(116, 32, 44, 50));

                    bmp.Save(ThumbFile(id), SDI.ImageFormat.Png);
                }
            }
            catch { }
        }

        public static void DrawCursor(SD.Graphics g, string path, SD.Rectangle box)
        {
            using (var src = CurReader.Load(path))
            {
                if (src == null) return;
                // 先裁掉四周透明边，再按最大边放大，缩略图里才不会显得又小又空
                int x0 = src.Width, y0 = src.Height, x1 = -1, y1 = -1;
                for (int y = 0; y < src.Height; y++)
                {
                    for (int x = 0; x < src.Width; x++)
                    {
                        if (src.GetPixel(x, y).A <= 8) continue;
                        if (x < x0) x0 = x;
                        if (y < y0) y0 = y;
                        if (x > x1) x1 = x;
                        if (y > y1) y1 = y;
                    }
                }
                if (x1 <= x0 || y1 <= y0) { x0 = 0; y0 = 0; x1 = src.Width - 1; y1 = src.Height - 1; }
                int cw = x1 - x0 + 1, ch = y1 - y0 + 1;
                float sc = Math.Min((float)box.Width / cw, (float)box.Height / ch);
                int w = Math.Max(1, (int)(cw * sc));
                int hh = Math.Max(1, (int)(ch * sc));
                g.DrawImage(src,
                    new SD.Rectangle(box.X + (box.Width - w) / 2, box.Y + (box.Height - hh) / 2, w, hh),
                    new SD.Rectangle(x0, y0, cw, ch),
                    SD.GraphicsUnit.Pixel);
            }
        }
    }

    // ==================== 读 .cur / .ani 位图 ====================
    internal static class CurReader
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct ICONINFO { public bool fIcon; public int x, y; public IntPtr hbmMask, hbmColor; }
        [StructLayout(LayoutKind.Sequential)]
        private struct BITMAP { public int bmType, bmWidth, bmHeight, bmWidthBytes; public ushort bmPlanes, bmBitsPixel; public IntPtr bmBits; }
        [StructLayout(LayoutKind.Sequential)]
        private struct BIH
        {
            public uint biSize; public int biWidth, biHeight; public ushort biPlanes, biBitCount;
            public uint biCompression, biSizeImage; public int a, b; public uint c, d;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr LoadCursorFromFile(string path);
        [DllImport("user32.dll")]
        private static extern bool GetIconInfo(IntPtr h, out ICONINFO i);
        [DllImport("gdi32.dll")]
        private static extern int GetObject(IntPtr h, int n, ref BITMAP b);
        [DllImport("gdi32.dll")]
        private static extern int GetDIBits(IntPtr dc, IntPtr hbm, uint start, uint lines, byte[] bits, ref BIH bi, uint usage);
        [DllImport("user32.dll")]
        private static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")]
        private static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr h);
        [DllImport("user32.dll")]
        private static extern bool DestroyCursor(IntPtr h);

        public static SD.Bitmap Load(string path)
        {
            IntPtr h = IntPtr.Zero;
            try { h = LoadCursorFromFile(path); }
            catch { }
            if (h == IntPtr.Zero) return null;
            try
            {
                ICONINFO ii;
                if (!GetIconInfo(h, out ii)) return null;
                try
                {
                    BITMAP bm = new BITMAP();
                    GetObject(ii.hbmColor, Marshal.SizeOf(bm), ref bm);
                    int w = bm.bmWidth, hh = bm.bmHeight;
                    if (w <= 0 || hh <= 0) return null;
                    BIH bi = new BIH();
                    bi.biSize = (uint)Marshal.SizeOf(bi);
                    bi.biWidth = w; bi.biHeight = hh; bi.biPlanes = 1; bi.biBitCount = 32;
                    byte[] buf = new byte[w * hh * 4];
                    IntPtr dc = GetDC(IntPtr.Zero);
                    GetDIBits(dc, ii.hbmColor, 0, (uint)hh, buf, ref bi, 0);
                    ReleaseDC(IntPtr.Zero, dc);
                    var bmp = new SD.Bitmap(w, hh, SDI.PixelFormat.Format32bppArgb);
                    for (int y = 0; y < hh; y++)
                    {
                        int row = (hh - 1 - y) * w * 4;
                        for (int x = 0; x < w; x++)
                        {
                            int o = row + x * 4;
                            if (buf[o + 3] == 0) continue;
                            bmp.SetPixel(x, y, SD.Color.FromArgb(buf[o + 3], buf[o + 2], buf[o + 1], buf[o]));
                        }
                    }
                    return bmp;
                }
                finally
                {
                    if (ii.hbmColor != IntPtr.Zero) DeleteObject(ii.hbmColor);
                    if (ii.hbmMask != IntPtr.Zero) DeleteObject(ii.hbmMask);
                }
            }
            finally { try { DestroyCursor(h); } catch { } }
        }
    }

    internal static class AutoStart
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string Name = "QiheiCursor";

        public static bool IsOn()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(RunKey))
                {
                    if (k == null) return false;
                    return k.GetValue(Name) != null;
                }
            }
            catch { return false; }
        }

        public static void Set(bool on)
        {
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (k == null) return;
                    if (on)
                    {
                        string exe = System.Reflection.Assembly.GetEntryAssembly().Location;
                        k.SetValue(Name, "\"" + exe + "\" --tray", RegistryValueKind.String);
                    }
                    else k.DeleteValue(Name, false);
                }
            }
            catch { }
        }
    }
    internal class App : Application
    {
        public void InitializeComponent()
        {
            var res = new ResourceDictionary();
            Resources = res;
        }
    }

    // ==================== 光标角色 ====================
    internal class Role
    {
        public string Key;          // 注册表键名 + 文件名
        public string Name;         // 中文名
        public int HX, HY;          // 热点(设计坐标 32 网格)
        public Action<SD.Graphics> Draw;
    }

    internal static class Roles
    {
        public static readonly List<Role> All = new List<Role>();

        static Roles()
        {
            Add("Arrow", "正常选择", 2, 1, Art.Arrow);
            Add("Help", "帮助选择", 2, 1, Art.Help);
            Add("AppStarting", "后台运行", 6, 8, Art.AppStarting);
            Add("Wait", "忙", 16, 16, Art.Wait);
            Add("Crosshair", "精确选择", 16, 16, Art.Crosshair);
            Add("IBeam", "文本选择", 16, 14, Art.IBeam);
            Add("NWPen", "手写", 14, 2, Art.Pen);
            Add("No", "不可用", 16, 16, Art.No);
            Add("SizeNS", "垂直调整", 16, 16, Art.SizeNS);
            Add("SizeWE", "水平调整", 16, 16, Art.SizeWE);
            Add("SizeNWSE", "对角线调整1", 16, 16, Art.SizeNWSE);
            Add("SizeNESW", "对角线调整2", 16, 16, Art.SizeNESW);
            Add("SizeAll", "移动", 16, 16, Art.SizeAll);
            Add("UpArrow", "备选选择", 16, 2, Art.UpArrow);
            Add("Hand", "链接选择", 8, 2, Art.Hand);
            Add("Pin", "位置选择", 12, 2, Art.Pin);
            Add("Person", "个人选择", 8, 2, Art.Person);
        }

        private static void Add(string key, string name, int hx, int hy, Action<SD.Graphics> draw)
        {
            All.Add(new Role { Key = key, Name = name, HX = hx, HY = hy, Draw = draw });
        }

        public static Role Get(string key)
        {
            foreach (var r in All) if (r.Key == key) return r;
            return All[0];
        }
    }

    // ==================== 光标绘制(设计坐标 32x32) ====================
    internal static class Art
    {
        // ---------- 柒嘿调色 ----------
        public static SD.Color Ink = SD.Color.FromArgb(255, 12, 13, 17);
        public static SD.Color InkHi = SD.Color.FromArgb(255, 46, 48, 57);
        public static SD.Color EyeC = SD.Color.FromArgb(255, 214, 242, 74);
        public static readonly SD.Color PupilC = SD.Color.FromArgb(255, 9, 9, 11);
        public static SD.Color RimC = SD.Color.FromArgb(110, 255, 255, 255);
        public static readonly SD.Color PaperC = SD.Color.FromArgb(255, 244, 245, 248);

        private const float RimW = 0.85f;    // 外描边宽度
        private const float RoundR = 1.3f;   // 圆角扩张半径

        // ---------- 主题 ----------
        public static SD.Color Hsv(double h, double s, double v)
        {
            h = ((h % 360) + 360) % 360;
            double c = v * s;
            double x = c * (1 - Math.Abs((h / 60.0) % 2 - 1));
            double m = v - c;
            double r = 0, g = 0, b = 0;
            if (h < 60) { r = c; g = x; }
            else if (h < 120) { r = x; g = c; }
            else if (h < 180) { g = c; b = x; }
            else if (h < 240) { g = x; b = c; }
            else if (h < 300) { r = x; b = c; }
            else { r = c; b = x; }
            return SD.Color.FromArgb(255,
                (int)Math.Round((r + m) * 255), (int)Math.Round((g + m) * 255), (int)Math.Round((b + m) * 255));
        }

        public static SD.Color Hex(string s)
        {
            s = s.Trim().TrimStart('#');
            int v = int.Parse(s, NumberStyles.HexNumber);
            return SD.Color.FromArgb(255, (v >> 16) & 0xFF, (v >> 8) & 0xFF, v & 0xFF);
        }

        public static void ApplyTheme(SD.Color body, SD.Color accent)
        {
            Ink = body;
            InkHi = SD.Color.FromArgb(255,
                Math.Min(255, body.R + 28), Math.Min(255, body.G + 30), Math.Min(255, body.B + 36));
            EyeC = accent;
            RimC = SD.Color.FromArgb(205, 255, 255, 255);
        }

        public static void ApplyRgb(double hue)
        {
            Ink = Hsv(hue, 0.62, 0.84);
            InkHi = Hsv(hue, 0.42, 0.97);
            EyeC = Hsv(hue + 168, 0.92, 1.0);
            RimC = SD.Color.FromArgb(212, 255, 255, 255);
        }
        private static SD.SolidBrush B(SD.Color c) { return new SD.SolidBrush(c); }


        private static SD.Pen RimPen(float w)
        {
            return new SD.Pen(RimC, w) { LineJoin = SD2.LineJoin.Round, StartCap = SD2.LineCap.Round, EndCap = SD2.LineCap.Round };
        }

        // ---------- 核心: 细白边 + 圆角实心 ----------
        private static void Solid(SD.Graphics g, SD2.GraphicsPath p, SD.Color fill, float round)
        {
            using (var pen = RimPen((round + RimW) * 2)) g.DrawPath(pen, p);
            if (round > 0)
            {
                using (var pen = new SD.Pen(fill, round * 2) { LineJoin = SD2.LineJoin.Round })
                    g.DrawPath(pen, p);
            }
            using (var b = B(fill)) g.FillPath(b, p);
        }

        private static SD.Color Lighten(SD.Color c, float f)
        {
            int rr, gg, bb2;
            if (f >= 0)
            {
                rr = (int)(c.R + (255 - c.R) * f);
                gg = (int)(c.G + (255 - c.G) * f);
                bb2 = (int)(c.B + (255 - c.B) * f);
            }
            else
            {
                rr = (int)(c.R * (1 + f));
                gg = (int)(c.G * (1 + f));
                bb2 = (int)(c.B * (1 + f));
            }
            if (rr < 0) rr = 0; if (rr > 255) rr = 255;
            if (gg < 0) gg = 0; if (gg > 255) gg = 255;
            if (bb2 < 0) bb2 = 0; if (bb2 > 255) bb2 = 255;
            return SD.Color.FromArgb(c.A, rr, gg, bb2);
        }

        // 可指定描边宽度的版本(并集图形用: 描全部子路径 -> 填充覆盖内部白线)
        private static void SolidRim(SD.Graphics g, SD2.GraphicsPath p, SD.Color fill, float round, float rim)
        {
            using (var pen = RimPen((round + rim) * 2)) g.DrawPath(pen, p);
            if (round > 0)
            {
                using (var pen = new SD.Pen(fill, round * 2) { LineJoin = SD2.LineJoin.Round })
                    g.DrawPath(pen, p);
            }
            using (var b = B(fill)) g.FillPath(b, p);
        }

        // 竖直朝上的小三角耳(根部略插进主体, 保证轮廓连续)
        private static void AddEar(SD2.GraphicsPath p, float cx, float rootY, float halfW, float h)
        {
            p.AddPolygon(new SD.PointF[] {
                new SD.PointF(cx - halfW, rootY + 1.0f),
                new SD.PointF(cx + halfW, rootY + 1.0f),
                new SD.PointF(cx, rootY - h)
            });
        }

        private static void Filled(SD.Graphics g, SD2.GraphicsPath p, SD.Color fill)
        {
            using (var b = B(fill)) g.FillPath(b, p);
        }

        // ---------- 猫眼 ----------
        private static void Eyes(SD.Graphics g, float cx, float cy, float dx, float rx, float ry)
        {
            using (var eb = B(EyeC))
            {
                g.FillEllipse(eb, cx - dx - rx, cy - ry, rx * 2, ry * 2);
                g.FillEllipse(eb, cx + dx - rx, cy - ry, rx * 2, ry * 2);
            }
            using (var pb = B(PupilC))
            {
                g.FillEllipse(pb, cx - dx - rx * 0.34f, cy - ry * 0.80f, rx * 0.68f, ry * 1.60f);
                g.FillEllipse(pb, cx + dx - rx * 0.34f, cy - ry * 0.80f, rx * 0.68f, ry * 1.60f);
            }
            if (rx >= 1.0f)
            {
                using (var hb = new SD.SolidBrush(SD.Color.FromArgb(235, 255, 255, 255)))
                {
                    g.FillEllipse(hb, cx - dx - rx * 0.66f, cy - ry * 0.66f, rx * 0.36f, ry * 0.38f);
                    g.FillEllipse(hb, cx + dx - rx * 0.66f, cy - ry * 0.66f, rx * 0.36f, ry * 0.38f);
                }
            }
        }

        // ---------- 宽底三角耳 ----------
        private static void EarPair(SD.Graphics g, float cx, float topY, float halfW, float h, float spread, float tilt)
        {
            // 左耳
            using (var p = new SD2.GraphicsPath())
            {
                p.AddPolygon(new SD.PointF[] {
                    new SD.PointF(cx - spread - halfW, topY),
                    new SD.PointF(cx - spread + halfW, topY),
                    new SD.PointF(cx - spread - tilt, topY - h)
                });
                Solid(g, p, Ink, RoundR * 0.7f);
            }
            // 右耳
            using (var p = new SD2.GraphicsPath())
            {
                p.AddPolygon(new SD.PointF[] {
                    new SD.PointF(cx + spread - halfW, topY),
                    new SD.PointF(cx + spread + halfW, topY),
                    new SD.PointF(cx + spread + tilt, topY - h)
                });
                Solid(g, p, Ink, RoundR * 0.7f);
            }
        }

        // ---------- 猫脸(圆脸 + 宽耳 + 大眼) ----------
        private static void CatFace(SD.Graphics g, float cx, float cy, float rx, float ry, float eyeScale)
        {
            float earSpread = rx * 0.62f;
            float earHalf = rx * 0.26f;
            float earH = ry * 0.52f;
            EarPair(g, cx, cy - ry * 0.80f, earHalf, earH, earSpread, rx * 0.10f);

            using (var p = new SD2.GraphicsPath())
            {
                p.AddEllipse(cx - rx, cy - ry, rx * 2, ry * 2);
                Solid(g, p, Ink, 0);
            }
            Eyes(g, cx, cy + ry * 0.02f, rx * 0.40f, rx * 0.20f * eyeScale, ry * 0.24f * eyeScale);
        }

        // ---------- 单眼(准星中心) ----------
        private static void SingleEye(SD.Graphics g, float cx, float cy, float rx, float ry)
        {
            using (var eb = B(EyeC)) g.FillEllipse(eb, cx - rx, cy - ry, rx * 2, ry * 2);
            using (var pb = B(PupilC)) g.FillEllipse(pb, cx - rx * 0.36f, cy - ry * 0.8f, rx * 0.72f, ry * 1.6f);
            using (var hb = new SD.SolidBrush(SD.Color.FromArgb(235, 255, 255, 255)))
                g.FillEllipse(hb, cx - rx * 0.66f, cy - ry * 0.66f, rx * 0.36f, ry * 0.38f);
        }

        // ---------- 卷尾 ----------
        private static void Tail(SD.Graphics g, float x0, float y0, float x1, float y1, float x2, float y2, float x3, float y3, float w)
        {
            using (var p = new SD2.GraphicsPath())
            {
                p.AddBezier(x0, y0, x1, y1, x2, y2, x3, y3);
                using (var wp = RimPen(w + 1.0f)) g.DrawPath(wp, p);
                using (var pen = new SD.Pen(Ink, w) { StartCap = SD2.LineCap.Round, EndCap = SD2.LineCap.Round })
                    g.DrawPath(pen, p);
            }
        }

        // ---- 参考 Bibata Modern 的箭头几何(256 画布) ----
        public static SD2.GraphicsPath BibataArrow()
        {
            var p = new SD2.GraphicsPath();
            p.StartFigure();
            p.AddLine(61.8367f, 133.54f, 171.314f, 36.4935f);
            p.AddBezier(171.314f, 36.4935f, 176.485f, 31.7659f, 181.573f, 27.9549f, 186.458f, 25.525f);
            p.AddBezier(186.458f, 25.525f, 191.233f, 23.1497f, 196.914f, 21.5569f, 202.587f, 23.1213f);
            p.AddBezier(202.587f, 23.1213f, 208.688f, 24.8039f, 212.512f, 29.4674f, 214.636f, 34.759f);
            p.AddBezier(214.636f, 34.759f, 216.688f, 39.8715f, 217.5f, 46.2787f, 217.5f, 53.5383f);
            p.AddLine(217.5f, 53.5383f, 217.5f, 200.431f);
            p.AddBezier(217.5f, 200.431f, 217.378f, 208.862f, 212.572f, 217.843f, 207.004f, 223.894f);
            p.AddBezier(207.004f, 223.894f, 204.106f, 227.043f, 200.484f, 229.986f, 196.329f, 231.742f);
            p.AddBezier(196.329f, 231.742f, 192.083f, 233.537f, 186.783f, 234.254f, 181.531f, 231.884f);
            p.AddBezier(181.531f, 231.884f, 177.246f, 229.951f, 173.324f, 226.055f, 170.143f, 222.651f);
            p.AddBezier(170.143f, 222.651f, 168.316f, 220.695f, 166.166f, 218.252f, 163.964f, 215.749f);
            p.AddBezier(163.964f, 215.749f, 162.29f, 213.847f, 160.586f, 211.91f, 158.97f, 210.126f);
            p.AddBezier(158.97f, 210.126f, 150.811f, 201.122f, 141.653f, 192.286f, 130.839f, 187.407f);
            p.AddBezier(130.839f, 187.407f, 119.987f, 182.511f, 107.191f, 181.375f, 95.0372f, 181.146f);
            p.AddBezier(95.0372f, 181.146f, 92.041f, 181.089f, 89.1501f, 181.087f, 86.35f, 181.085f);
            p.AddBezier(86.35f, 181.085f, 83.5527f, 181.083f, 80.8362f, 181.081f, 78.338f, 181.019f);
            p.AddBezier(78.338f, 181.019f, 73.7693f, 180.906f, 68.3566f, 180.609f, 64.2232f, 178.88f);
            p.AddBezier(64.2232f, 178.88f, 54.2889f, 174.723f, 52.0279f, 163.838f, 52.2468f, 156.445f);
            p.AddBezier(52.2468f, 156.445f, 52.4791f, 148.596f, 55.4298f, 139.272f, 61.8367f, 133.54f);
            p.CloseFigure();
            using (var m = new SD2.Matrix())
            {
                m.Scale(32f / 256f, 32f / 256f);
                p.Transform(m);
            }
            return p;
        }

        private static void Poly(SD.Graphics g, float round, SD.PointF[] pts)
        {
            using (var p = new SD2.GraphicsPath()) { p.AddPolygon(pts); Solid(g, p, Ink, round); }
        }

        // 小箭头(帮助/后台光标用)
        private static SD.PointF[] SmallArrow()
        {
            return new SD.PointF[] {
                new SD.PointF(1.6f, 1.4f), new SD.PointF(1.6f, 17.6f), new SD.PointF(5.5f, 13.9f),
                new SD.PointF(8.3f, 20.2f), new SD.PointF(10.9f, 18.7f), new SD.PointF(8.2f, 12.5f),
                new SD.PointF(13.4f, 11.9f)
            };
        }

        // ============ 1 正常选择 ============
        public static void Arrow(SD.Graphics g)
        {
            Poly(g, 0.38f, new SD.PointF[] {
                new SD.PointF(1.7f, 1.3f), new SD.PointF(1.7f, 20.6f), new SD.PointF(5.9f, 18.4f),
                new SD.PointF(7.6f, 23.6f), new SD.PointF(10.6f, 22.2f), new SD.PointF(8.8f, 14.6f),
                new SD.PointF(14.4f, 12.0f)
            });
        }

        // ============ 2 帮助 ============
        public static void Help(SD.Graphics g)
        {
            Poly(g, 0.9f, SmallArrow());
            using (var f = new SD.Font("Segoe UI", 17f, SD.FontStyle.Bold, SD.GraphicsUnit.Pixel))
            using (var sf = new SD.StringFormat { Alignment = SD.StringAlignment.Center, LineAlignment = SD.StringAlignment.Center })
            using (var b = B(EyeC))
                g.DrawString("?", f, b, new SD.RectangleF(12.6f, 13.0f, 16.0f, 16.0f), sf);
        }

        // ============ 3 后台运行 ============
        public static void AppStarting(SD.Graphics g) { AppStartingAt(g, 0, 8); }

        public static void AppStartingAt(SD.Graphics g, int frame, int total)
        {
            Poly(g, 0.9f, SmallArrow());
            float start = (frame * 360f / total) - 90f;
            using (var wp = new SD.Pen(RimC, 4.2f) { StartCap = SD2.LineCap.Round, EndCap = SD2.LineCap.Round })
            using (var pen = new SD.Pen(Ink, 2.4f) { StartCap = SD2.LineCap.Round, EndCap = SD2.LineCap.Round })
            {
                g.DrawArc(wp, 18.9f, 18.3f, 8.6f, 8.6f, start, 268f);
                g.DrawArc(pen, 18.9f, 18.3f, 8.6f, 8.6f, start, 268f);
            }
        }
        // ============ 4 忙 ============
        public static void Wait(SD.Graphics g) { WaitAt(g, 1.0f); }

        // p: 1 = 上腔满, 0 = 上腔空
        public static void WaitAt(SD.Graphics g, float p)
        {
            Poly(g, 0.8f, new SD.PointF[] {
                new SD.PointF(6.2f, 2.4f), new SD.PointF(25.8f, 2.4f), new SD.PointF(25.8f, 6.2f),
                new SD.PointF(23.4f, 6.2f), new SD.PointF(16.0f, 15.9f), new SD.PointF(23.4f, 25.8f),
                new SD.PointF(25.8f, 25.8f), new SD.PointF(25.8f, 29.6f), new SD.PointF(6.2f, 29.6f),
                new SD.PointF(6.2f, 25.8f), new SD.PointF(8.6f, 25.8f), new SD.PointF(16.0f, 15.9f),
                new SD.PointF(8.6f, 6.2f), new SD.PointF(6.2f, 6.2f)
            });
            if (p < 0.04f) p = 0.04f;
            float q = 1.0f - p;
            // 上腔剩沙
            using (var p2 = new SD2.GraphicsPath())
            {
                p2.AddPolygon(new SD.PointF[] {
                    new SD.PointF(16.0f - 4.6f * p, 7.6f), new SD.PointF(16.0f + 4.6f * p, 7.6f),
                    new SD.PointF(16.0f, 7.6f + 5.8f * p) });
                Filled(g, p2, EyeC);
            }
            // 下腔积沙
            using (var p3 = new SD2.GraphicsPath())
            {
                p3.AddPolygon(new SD.PointF[] {
                    new SD.PointF(16.0f - 4.6f * q, 26.2f), new SD.PointF(16.0f + 4.6f * q, 26.2f),
                    new SD.PointF(16.0f, 26.2f - 5.8f * q) });
                Filled(g, p3, EyeC);
            }
            // 落沙细流
            if (p > 0.06f && p < 0.94f)
            {
                using (var pen = new SD.Pen(SD.Color.FromArgb(210, 214, 242, 74), 0.9f)
                    { StartCap = SD2.LineCap.Round, EndCap = SD2.LineCap.Round })
                    g.DrawLine(pen, 16.0f, 12.4f, 16.0f, 21.6f);
            }
        }
        // ============ 5 精确选择 ============
        public static void Crosshair(SD.Graphics g) { CrosshairAt(g, 1.0f); }

        public static void CrosshairAt(SD.Graphics g, float s)
        {
            using (var wp = new SD.Pen(RimC, 4.4f) { StartCap = SD2.LineCap.Round, EndCap = SD2.LineCap.Round })
            using (var pen = new SD.Pen(Ink, 2.4f) { StartCap = SD2.LineCap.Round, EndCap = SD2.LineCap.Round })
            {
                g.DrawLine(wp, 16, 1.8f, 16, 30.2f); g.DrawLine(pen, 16, 1.8f, 16, 30.2f);
                g.DrawLine(wp, 1.8f, 16, 30.2f, 16); g.DrawLine(pen, 1.8f, 16, 30.2f, 16);
            }
            using (var p = new SD2.GraphicsPath()) { p.AddEllipse(10.8f, 10.8f, 10.4f, 10.4f); Solid(g, p, Ink, 0); }
            float r = 1.7f * s;
            using (var b = B(EyeC)) g.FillEllipse(b, 16 - r, 16 - r, r * 2, r * 2);
        }
        // ============ 6 文本选择 ============
        public static void IBeam(SD.Graphics g)
        {
            using (var wp = new SD.Pen(RimC, 3.8f) { StartCap = SD2.LineCap.Round, EndCap = SD2.LineCap.Round })
            using (var pen = new SD.Pen(Ink, 2.2f) { StartCap = SD2.LineCap.Round, EndCap = SD2.LineCap.Round })
            {
                g.DrawLine(wp, 16, 4.4f, 16, 27.6f); g.DrawLine(pen, 16, 4.4f, 16, 27.6f);
            }
            Poly(g, 0.7f, new SD.PointF[] {
                new SD.PointF(12.4f, 2.8f), new SD.PointF(19.6f, 2.8f), new SD.PointF(19.6f, 5.6f), new SD.PointF(12.4f, 5.6f) });
            Poly(g, 0.7f, new SD.PointF[] {
                new SD.PointF(12.4f, 26.4f), new SD.PointF(19.6f, 26.4f), new SD.PointF(19.6f, 29.2f), new SD.PointF(12.4f, 29.2f) });
        }

        // ============ 7 手写 ============
        public static void Pen(SD.Graphics g)
        {
            Poly(g, 0.9f, new SD.PointF[] {
                new SD.PointF(15.4f, 2.4f), new SD.PointF(22.2f, 9.2f),
                new SD.PointF(11.2f, 24.4f), new SD.PointF(5.2f, 27.2f), new SD.PointF(7.4f, 21.0f) });
            using (var p = new SD2.GraphicsPath())
            {
                p.AddPolygon(new SD.PointF[] {
                    new SD.PointF(5.2f, 27.2f), new SD.PointF(7.4f, 21.0f), new SD.PointF(9.9f, 23.8f) });
                Filled(g, p, EyeC);
            }
            using (var pen = new SD.Pen(InkHi, 1.6f) { StartCap = SD2.LineCap.Round, EndCap = SD2.LineCap.Round })
                g.DrawLine(pen, 14.4f, 6.6f, 9.8f, 12.8f);
        }

        // ============ 8 不可用 ============
        public static void No(SD.Graphics g)
        {
            var red = SD.Color.FromArgb(255, 231, 72, 72);
            using (var wp = new SD.Pen(RimC, 4.2f))
            using (var pen = new SD.Pen(red, 2.8f) { StartCap = SD2.LineCap.Round, EndCap = SD2.LineCap.Round })
            {
                g.DrawEllipse(wp, 5.2f, 5.2f, 21.6f, 21.6f);
                g.DrawEllipse(pen, 5.2f, 5.2f, 21.6f, 21.6f);
                g.DrawLine(wp, 8.2f, 23.8f, 23.8f, 8.2f);
                g.DrawLine(pen, 8.2f, 23.8f, 23.8f, 8.2f);
            }
        }

        // ============ 双向箭头 ============
        private static void Head(SD.Graphics g, float x, float y, float ux, float uy, float size)
        {
            float nx = -uy, ny = ux;
            using (var p = new SD2.GraphicsPath())
            {
                p.AddPolygon(new SD.PointF[] {
                    new SD.PointF(x, y),
                    new SD.PointF(x + ux * size + nx * size * 0.58f, y + uy * size + ny * size * 0.58f),
                    new SD.PointF(x + ux * size * 0.70f, y + uy * size * 0.70f),
                    new SD.PointF(x + ux * size - nx * size * 0.58f, y + uy * size - ny * size * 0.58f)
                });
                Solid(g, p, Ink, 0.9f);
            }
        }

        private static void Bar(SD.Graphics g, float x1, float y1, float x2, float y2, float w)
        {
            using (var wp = new SD.Pen(RimC, w + 2.0f) { StartCap = SD2.LineCap.Round, EndCap = SD2.LineCap.Round })
            using (var pen = new SD.Pen(Ink, w) { StartCap = SD2.LineCap.Round, EndCap = SD2.LineCap.Round })
            {
                g.DrawLine(wp, x1, y1, x2, y2);
                g.DrawLine(pen, x1, y1, x2, y2);
            }
        }

        public static void SizeNS(SD.Graphics g)
        {
            Bar(g, 16, 8.8f, 16, 23.2f, 2.6f);
            Head(g, 16, 4.2f, 0, 1, 5.2f);
            Head(g, 16, 27.8f, 0, -1, 5.2f);
        }

        public static void SizeWE(SD.Graphics g)
        {
            Bar(g, 8.8f, 16, 23.2f, 16, 2.6f);
            Head(g, 4.2f, 16, 1, 0, 5.2f);
            Head(g, 27.8f, 16, -1, 0, 5.2f);
        }

        public static void SizeNWSE(SD.Graphics g)
        {
            Bar(g, 10.6f, 10.6f, 21.4f, 21.4f, 2.5f);
            Head(g, 4.4f, 4.4f, 0.707f, 0.707f, 5.0f);
            Head(g, 27.6f, 27.6f, -0.707f, -0.707f, 5.0f);
        }

        public static void SizeNESW(SD.Graphics g)
        {
            Bar(g, 21.4f, 10.6f, 10.6f, 21.4f, 2.5f);
            Head(g, 27.6f, 4.4f, -0.707f, 0.707f, 5.0f);
            Head(g, 4.4f, 27.6f, 0.707f, -0.707f, 5.0f);
        }

        public static void SizeAll(SD.Graphics g)
        {
            Bar(g, 16, 9.4f, 16, 22.6f, 2.3f);
            Bar(g, 9.4f, 16, 22.6f, 16, 2.3f);
            Head(g, 16, 4.4f, 0, 1, 4.8f);
            Head(g, 16, 27.6f, 0, -1, 4.8f);
            Head(g, 4.4f, 16, 1, 0, 4.8f);
            Head(g, 27.6f, 16, -1, 0, 4.8f);
        }

        // ============ 备选选择(上箭头) ============
        public static void UpArrow(SD.Graphics g)
        {
            Poly(g, 0.9f, new SD.PointF[] {
                new SD.PointF(16, 2.8f), new SD.PointF(25.6f, 13.2f), new SD.PointF(20.2f, 13.2f),
                new SD.PointF(20.2f, 28.6f), new SD.PointF(11.8f, 28.6f), new SD.PointF(11.8f, 13.2f),
                new SD.PointF(6.4f, 13.2f)
            });
        }

        private static void Cap(SD2.GraphicsPath p, float x1, float y1, float x2, float y2, float w)
        {
            float hw = w / 2f, dx = x2 - x1, dy = y2 - y1;
            float len = (float)System.Math.Sqrt(dx * dx + dy * dy);
            if (len < 0.01f) { p.AddEllipse(x1 - hw, y1 - hw, w, w); return; }
            float nx = -dy / len * hw, ny = dx / len * hw;
            p.AddPolygon(new SD.PointF[] {
                new SD.PointF(x1 + nx, y1 + ny), new SD.PointF(x2 + nx, y2 + ny),
                new SD.PointF(x2 - nx, y2 - ny), new SD.PointF(x1 - nx, y1 - ny)
            });
            p.AddEllipse(x1 - hw, y1 - hw, w, w);
            p.AddEllipse(x2 - hw, y2 - hw, w, w);
        }

        // ============ 链接选择(手) ============
        public static void Hand(SD.Graphics g)
        {
            using (var p = new SD2.GraphicsPath(SD2.FillMode.Winding))
            {
                p.AddEllipse(8.2f, 15.4f, 15.8f, 13.6f);        // 手掌
                Cap(p, 10.4f, 12.2f, 10.6f, 18.2f, 3.4f);       // 无名指
                Cap(p, 15.6f, 10.6f, 15.6f, 17.6f, 3.6f);       // 中指
                Cap(p, 20.8f, 12.2f, 20.4f, 18.2f, 3.4f);       // 食指
                Cap(p, 9.8f, 21.0f, 5.8f, 23.8f, 3.4f);         // 拇指
                SolidRim(g, p, Ink, 0.9f, 1.0f);
            }
        }

        // ============ 位置选择(图钉) ============
        public static void Pin(SD.Graphics g)
        {
            using (var p = new SD2.GraphicsPath(SD2.FillMode.Winding))
            {
                p.AddEllipse(10.8f, 3.6f, 10.4f, 10.4f);
                p.AddPolygon(new SD.PointF[] {
                    new SD.PointF(14.7f, 12.4f), new SD.PointF(17.3f, 12.4f), new SD.PointF(16.0f, 28.6f) });
                SolidRim(g, p, Ink, 0.9f, 1.0f);
            }
        }

        // ============ 个人选择 ============
        public static void Person(SD.Graphics g)
        {
            using (var p = new SD2.GraphicsPath())
            {
                p.AddEllipse(10.9f, 2.6f, 10.2f, 10.0f);
                Solid(g, p, Ink, 0.9f);
            }
            using (var p = new SD2.GraphicsPath())
            {
                p.AddBezier(4.8f, 29.6f, 5.0f, 20.4f, 10.4f, 16.6f, 16.0f, 16.6f);
                p.AddBezier(16.0f, 16.6f, 21.6f, 16.6f, 27.0f, 20.4f, 27.2f, 29.6f);
                p.CloseFigure();
                Solid(g, p, Ink, 1.7f);
            }
        }
        // ==================== 动画帧 ====================
        public static int AniFrames(string key)
        {
            if (key == "Wait") return 14;
            if (key == "AppStarting") return 8;
            if (key == "Crosshair") return 16;
            return 0;
        }

        // 每帧间隔(1/60 秒): Wait 慢一点, 旋转快一点
        public static int AniRate(string key)
        {
            if (key == "Wait") return 5;
            if (key == "AppStarting") return 4;
            return 4;
        }

        public static SD.Bitmap RenderAni(string key, int size, int frame, int total)
        {
            var bmp = new SD.Bitmap(size, size, SDI.PixelFormat.Format32bppArgb);
            using (var g = SD.Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SD2.SmoothingMode.AntiAlias;
                g.PixelOffsetMode = SD2.PixelOffsetMode.Half;
                g.InterpolationMode = SD2.InterpolationMode.HighQualityBicubic;
                g.Clear(SD.Color.Transparent);
                float k = size / 32f;
                g.ScaleTransform(k, k);
                if (key == "Wait")
                {
                    WaitAt(g, 1.0f - (float)frame / total);
                }
                else if (key == "AppStarting")
                {
                    AppStartingAt(g, frame, total);
                }
                else if (key == "Crosshair")
                {
                    double ph = System.Math.Sin(frame * 2.0 * System.Math.PI / total);
                    CrosshairAt(g, 1.0f + 0.42f * (float)ph);
                }
                else
                {
                    Roles.Get(key).Draw(g);
                }
            }
            return bmp;
        }
        // ==================== 渲染 ====================
        public static SD.Bitmap Render(string key, int size)
        {
            var role = Roles.Get(key);
            int ss = 4;
            if (size < 24) ss = 6;
            using (var big = new SD.Bitmap(size * ss, size * ss, SDI.PixelFormat.Format32bppArgb))
            {
                using (var g = SD.Graphics.FromImage(big))
                {
                    g.SmoothingMode = SD2.SmoothingMode.AntiAlias;
                    g.PixelOffsetMode = SD2.PixelOffsetMode.HighQuality;
                    g.Clear(SD.Color.Transparent);
                    float k = (size * ss) / 32f;
                    g.ScaleTransform(k, k);
                    role.Draw(g);
                }
                var bmp = new SD.Bitmap(size, size, SDI.PixelFormat.Format32bppArgb);
                using (var g2 = SD.Graphics.FromImage(bmp))
                {
                    g2.InterpolationMode = SD2.InterpolationMode.HighQualityBicubic;
                    g2.PixelOffsetMode = SD2.PixelOffsetMode.HighQuality;
                    g2.CompositingQuality = SD2.CompositingQuality.HighQuality;
                    g2.SmoothingMode = SD2.SmoothingMode.HighQuality;
                    g2.DrawImage(big, new SD.Rectangle(0, 0, size, size), new SD.Rectangle(0, 0, size * ss, size * ss), SD.GraphicsUnit.Pixel);
                }
                return bmp;
            }
        }

        // 应用图标
        // 新 LOGO: 深色圆角方块 + 柒嘿黄绿箭头
        public static SD.Bitmap CatIcon(int size)
        {
            var bmp = new SD.Bitmap(size, size, SDI.PixelFormat.Format32bppArgb);
            using (var g = SD.Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SD2.SmoothingMode.AntiAlias;
                g.PixelOffsetMode = SD2.PixelOffsetMode.HighQuality;
                g.InterpolationMode = SD2.InterpolationMode.HighQualityBicubic;
                g.Clear(SD.Color.Transparent);

                float pad = size * 0.035f;
                var rect = new SD.RectangleF(pad, pad, size - pad * 2, size - pad * 2);
                float rad = size * 0.235f;
                using (var path = RR(rect, rad))
                {
                    using (var lg = new SD2.LinearGradientBrush(rect,
                        SD.Color.FromArgb(255, 34, 36, 45), SD.Color.FromArgb(255, 15, 16, 20), 55f))
                        g.FillPath(lg, path);
                    using (var pen = new SD.Pen(SD.Color.FromArgb(75, 255, 255, 255), Math.Max(1f, size / 160f)))
                        g.DrawPath(pen, path);
                }

                // 箭头(临时换色, 无白边)
                SD.Color oldInk = Ink, oldRim = RimC;
                Ink = SD.Color.FromArgb(255, 214, 242, 74);
                RimC = SD.Color.FromArgb(0, 255, 255, 255);
                int a = (int)(size * 1.6);
                using (var arrow = Render("Arrow", a))
                {
                    int x0 = a, y0 = a, x1 = -1, y1 = -1;
                    for (int y = 0; y < a; y++)
                    {
                        for (int x = 0; x < a; x++)
                        {
                            if (arrow.GetPixel(x, y).A > 24)
                            {
                                if (x < x0) x0 = x;
                                if (y < y0) y0 = y;
                                if (x > x1) x1 = x;
                                if (y > y1) y1 = y;
                            }
                        }
                    }
                    if (x1 > x0 && y1 > y0)
                    {
                        int bw = x1 - x0 + 1, bh = y1 - y0 + 1;
                        float target = size * 0.58f;
                        double sc = Math.Min((double)target / bw, (double)target / bh);
                        int nw = (int)Math.Round(bw * sc), nh = (int)Math.Round(bh * sc);
                        int dx = (int)Math.Round((size - nw) / 2.0);
                        int dy = (int)Math.Round((size - nh) / 2.0);
                        g.DrawImage(arrow, new SD.Rectangle(dx, dy, nw, nh),
                            new SD.Rectangle(x0, y0, bw, bh), SD.GraphicsUnit.Pixel);
                    }
                }
                Ink = oldInk; RimC = oldRim;
            }
            return bmp;
        }

        private static SD2.GraphicsPath RR(SD.RectangleF r, float rad)
        {
            var p = new SD2.GraphicsPath();
            float d = rad * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
    }

    // ==================== CUR 写入 ====================
    internal class Theme
    {
        public string Id;
        public string Name;
        public string BodyHex;
        public string AccentHex;
        public SD.Color Body;
        public SD.Color Accent;
        public bool Rgb;

        public Theme(string id, string name, string bodyHex, string accentHex, bool rgb)
        {
            Id = id; Name = name; BodyHex = bodyHex; AccentHex = accentHex; Rgb = rgb;
            Body = Art.Hex(bodyHex); Accent = Art.Hex(accentHex);
        }
    }

    internal static class Themes
    {
        public static readonly List<Theme> All = new List<Theme>
        {
            new Theme("ink",      "柒嘿墨",   "#0C0D11", "#D6F24A", false),
            new Theme("cinnabar", "朱砂",     "#3A1517", "#FF5A4E", false),
            new Theme("ocean",    "深海",     "#10243A", "#4FC3FF", false),
            new Theme("amber",    "琥珀",     "#3A2A12", "#FFB43C", false),
            new Theme("sakura",   "樱花",     "#351C26", "#FF8FC4", false),
            new Theme("jade",     "青瓷",     "#10302A", "#5CE0B0", false),
            new Theme("violet",   "夜紫",     "#241836", "#B48CFF", false),
            new Theme("rgb",      "RGB 炫彩", "#17181D", "#D6F24A", true)
        };

        public static Theme Get(string id)
        {
            if (id == null) return All[0];
            foreach (var t in All) if (t.Id == id) return t;
            return All[0];
        }

        public static void Use(Theme t)
        {
            if (t == null) return;
            if (t.Rgb) Art.ApplyRgb(0); else Art.ApplyTheme(t.Body, t.Accent);
        }
    }
    internal static class CurWriter
    {
        public static byte[] Bytes(SD.Bitmap bmp, int hotspotX, int hotspotY)
        {
            int w = bmp.Width, h = bmp.Height;
            byte[] dib = ToDib(bmp);
            using (var ms = new MemoryStream())
            using (var bw = new BinaryWriter(ms))
            {
                bw.Write((ushort)0);            // reserved
                bw.Write((ushort)2);            // type = cursor
                bw.Write((ushort)1);            // count
                bw.Write((byte)(w >= 256 ? 0 : w));
                bw.Write((byte)(h >= 256 ? 0 : h));
                bw.Write((byte)0);              // colors
                bw.Write((byte)0);              // reserved
                bw.Write((ushort)hotspotX);
                bw.Write((ushort)hotspotY);
                bw.Write((uint)dib.Length);
                bw.Write((uint)22);
                bw.Write(dib);
                return ms.ToArray();
            }
        }

        public static void Write(string path, SD.Bitmap bmp, int hotspotX, int hotspotY)
        {
            File.WriteAllBytes(path, Bytes(bmp, hotspotX, hotspotY));
        }

        private static byte[] ToDib(SD.Bitmap bmp)
        {
            int w = bmp.Width, h = bmp.Height;
            int stride = w * 4;
            int maskStride = ((w + 31) / 32) * 4;
            var ms = new MemoryStream();
            using (var bw = new BinaryWriter(ms, Encoding.Default, true))
            {
                bw.Write(40);            // biSize
                bw.Write(w);             // biWidth
                bw.Write(h * 2);         // biHeight (XOR + AND)
                bw.Write((short)1);      // planes
                bw.Write((short)32);     // bitcount
                bw.Write(0);             // compression BI_RGB
                bw.Write(0);             // sizeImage
                bw.Write(0); bw.Write(0); bw.Write(0); bw.Write(0);

                var data = bmp.LockBits(new SD.Rectangle(0, 0, w, h), SDI.ImageLockMode.ReadOnly, SDI.PixelFormat.Format32bppArgb);
                try
                {
                    var line = new byte[stride];
                    for (int y = h - 1; y >= 0; y--)
                    {
                        Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), line, 0, stride);
                        bw.Write(line);
                    }
                }
                finally { bmp.UnlockBits(data); }

                var mask = new byte[maskStride * h];
                bw.Write(mask);
            }
            return ms.ToArray();
        }

        public static void WriteIco(string path, int[] sizes)
        {
            var images = new List<byte[]>();
            var dims = new List<int>();
            foreach (int s in sizes)
            {
                using (var bmp = Art.CatIcon(s))
                {
                    if (s >= 256)
                    {
                        using (var ms = new MemoryStream())
                        {
                            bmp.Save(ms, SDI.ImageFormat.Png);
                            images.Add(ms.ToArray());
                        }
                    }
                    else
                    {
                        images.Add(ToDib(bmp));
                    }
                }
                dims.Add(s);
            }
            using (var fs = new FileStream(path, FileMode.Create, FileAccess.Write))
            using (var bw = new BinaryWriter(fs))
            {
                bw.Write((ushort)0); bw.Write((ushort)1); bw.Write((ushort)images.Count);
                int offset = 6 + 16 * images.Count;
                for (int i = 0; i < images.Count; i++)
                {
                    int s = dims[i];
                    bw.Write((byte)(s >= 256 ? 0 : s));
                    bw.Write((byte)(s >= 256 ? 0 : s));
                    bw.Write((byte)0); bw.Write((byte)0);
                    bw.Write((short)1); bw.Write((short)32);
                    bw.Write(images[i].Length);
                    bw.Write(offset);
                    offset += images[i].Length;
                }
                foreach (var img in images) bw.Write(img);
            }
        }
    }

    // ==================== ANI 写入(动画光标) ====================
    internal static class AniWriter
    {
        public static void Write(string path, List<byte[]> frames, int rate)
        {
            var ms = new MemoryStream();
            var bw = new BinaryWriter(ms, Encoding.Default, true);
            bw.Write(Encoding.ASCII.GetBytes("RIFF"));
            bw.Write(0);
            bw.Write(Encoding.ASCII.GetBytes("ACON"));

            bw.Write(Encoding.ASCII.GetBytes("anih"));
            bw.Write(36);
            bw.Write(36);                       // cbSize
            bw.Write(frames.Count);             // cFrames
            bw.Write(frames.Count);             // cSteps
            bw.Write(0);                        // cx
            bw.Write(0);                        // cy
            bw.Write(0);                        // cBitCount
            bw.Write(0);                        // cPlanes
            bw.Write(rate);                     // iDispRate (1/60 秒)
            bw.Write(1);                        // bfAttributes = AF_ICON

            bw.Write(Encoding.ASCII.GetBytes("rate"));
            bw.Write(frames.Count * 4);
            for (int i = 0; i < frames.Count; i++) bw.Write(rate);

            bw.Write(Encoding.ASCII.GetBytes("LIST"));
            long listPos = ms.Position;
            bw.Write(0);
            bw.Write(Encoding.ASCII.GetBytes("fram"));
            foreach (var f in frames)
            {
                bw.Write(Encoding.ASCII.GetBytes("icon"));
                bw.Write(f.Length);
                bw.Write(f);
                if ((f.Length & 1) == 1) bw.Write((byte)0);
            }
            long end = ms.Position;
            bw.Seek((int)listPos, SeekOrigin.Begin);
            bw.Write((int)(end - listPos - 4));
            bw.Seek(4, SeekOrigin.Begin);
            bw.Write((int)(end - 8));
            bw.Flush();
            File.WriteAllBytes(path, ms.ToArray());
        }
    }
    // ==================== 系统光标应用 ====================
    internal static class CursorSys
    {
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SystemParametersInfo(uint uiAction, uint uiParam, IntPtr pvParam, uint fWinIni);

        private const string RegPath = @"Control Panel\Cursors";
        private const uint SPI_SETCURSORS = 0x0057;
        private const uint SPIF_UPDATEINIFILE = 0x01;
        private const uint SPIF_SENDCHANGE = 0x02;

        public static void Refresh()
        {
            SystemParametersInfo(SPI_SETCURSORS, 0, IntPtr.Zero, SPIF_UPDATEINIFILE | SPIF_SENDCHANGE);
        }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr LoadCursorFromFile(string path);
        [DllImport("user32.dll")]
        private static extern bool SetSystemCursor(IntPtr hcur, uint id);
        [DllImport("user32.dll")]
        private static extern IntPtr LoadCursor(IntPtr hInst, IntPtr name);

        private static readonly Dictionary<string, uint> OcrMap = new Dictionary<string, uint>
        {
            { "Arrow", 32512 }, { "IBeam", 32513 }, { "Wait", 32514 }, { "Crosshair", 32515 },
            { "UpArrow", 32516 }, { "SizeNWSE", 32642 }, { "SizeNESW", 32643 }, { "SizeWE", 32644 },
            { "SizeNS", 32645 }, { "SizeAll", 32646 }, { "No", 32648 }, { "Hand", 32649 },
            { "AppStarting", 32650 }, { "Help", 32651 }, { "NWPen", 32631 }, { "Pin", 32671 },
            { "Person", 32672 }
        };

        public static void ApplyNative(string dir)
        {
            foreach (var r in Roles.All)
            {
                uint id;
                if (!OcrMap.TryGetValue(r.Key, out id)) continue;
                string file = ResolveFile(dir, r.Key);
                if (file == null) continue;
                try
                {
                    IntPtr h = LoadCursorFromFile(file);
                    if (h != IntPtr.Zero) SetSystemCursor(h, id);
                }
                catch { }
            }
        }

        // 皮肤优先：先查在线皮肤目录，再回落到本地生成的柒嘿套件
        public static string ResolveFile(string dir, string key)
        {
            string sk = Packs.SkinFile(key);
            if (sk != null) return sk;
            string f = Path.Combine(dir, key + ".ani");
            if (File.Exists(f)) return f;
            f = Path.Combine(dir, key + ".cur");
            if (File.Exists(f)) return f;
            return null;
        }

        public static void RestoreNative()
        {
            foreach (var kv in OcrMap)
            {
                try
                {
                    IntPtr h = LoadCursor(IntPtr.Zero, (IntPtr)(int)kv.Value);
                    if (h != IntPtr.Zero) SetSystemCursor(h, kv.Value);
                }
                catch { }
            }
        }

        public static string BackupFile { get { return Path.Combine(Program.DataDir, "backup.txt"); } }

        public static void BackupIfNeeded()
        {
            if (File.Exists(BackupFile)) return;
            var sb = new StringBuilder();
            using (var k = Registry.CurrentUser.OpenSubKey(RegPath))
            {
                if (k != null)
                {
                    foreach (var r in Roles.All)
                    {
                        object v = k.GetValue(r.Key);
                        sb.AppendLine(r.Key + "=" + (v == null ? "" : v.ToString()));
                    }
                    object scheme = k.GetValue("");
                    sb.AppendLine("__scheme__=" + (scheme == null ? "" : scheme.ToString()));
                }
            }
            File.WriteAllText(BackupFile, sb.ToString(), new UTF8Encoding(false));
        }

        public static string Apply(string dir, int size)
        {
            BackupIfNeeded();
            using (var k = Registry.CurrentUser.CreateSubKey(RegPath))
            {
                if (k == null) return "无法打开光标注册表";
                foreach (var r in Roles.All)
                {
                    string file = ResolveFile(dir, r.Key);
                    if (file == null) continue;
                    k.SetValue(r.Key, file, RegistryValueKind.ExpandString);
                }
                k.SetValue("", (Packs.Active ? "柒嘿指针 · " + Packs.ActiveName : "柒嘿指针 " + size + "px"), RegistryValueKind.String);
            }
            ApplyNative(dir);
            try
            {
                using (var kb = Registry.CurrentUser.CreateSubKey(RegPath))
                {
                    if (kb != null) kb.SetValue("CursorBaseSize", size, RegistryValueKind.DWord);
                }
            }
            catch { }
            Refresh();
            SaveState(dir, size);
            return null;
        }

        public static string Restore()
        {
            if (!File.Exists(BackupFile)) return "没有备份，无法还原";
            var map = new Dictionary<string, string>();
            foreach (var line in File.ReadAllLines(BackupFile, Encoding.UTF8))
            {
                int i = line.IndexOf('=');
                if (i <= 0) continue;
                map[line.Substring(0, i)] = line.Substring(i + 1);
            }
            using (var k = Registry.CurrentUser.CreateSubKey(RegPath))
            {
                if (k == null) return "无法打开光标注册表";
                foreach (var kv in map)
                {
                    if (kv.Key == "__scheme__")
                    {
                        k.SetValue("", kv.Value, RegistryValueKind.String);
                        continue;
                    }
                    if (kv.Value.Length == 0) k.DeleteValue(kv.Key, false);
                    else k.SetValue(kv.Key, kv.Value, RegistryValueKind.ExpandString);
                }
            }
            RestoreNative();
            try
            {
                using (var kb = Registry.CurrentUser.CreateSubKey(RegPath))
                {
                    if (kb != null) kb.SetValue("CursorBaseSize", 32, RegistryValueKind.DWord);
                }
            }
            catch { }
            Refresh();
            File.Delete(BackupFile);
            return null;
        }

        private static void SaveState(string dir, int size)
        {
            File.WriteAllText(Path.Combine(Program.DataDir, "state.txt"),
                size + "\n" + dir, new UTF8Encoding(false));
        }

        public static bool IsApplied()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(RegPath))
                {
                    if (k == null) return false;
                    string v = k.GetValue("Arrow") as string;
                    return v != null && v.IndexOf("QiheiCursor", StringComparison.OrdinalIgnoreCase) >= 0;
                }
            }
            catch { return false; }
        }

        public static int LastSize()
        {
            try
            {
                string f = Path.Combine(Program.DataDir, "state.txt");
                if (File.Exists(f))
                {
                    string[] l = File.ReadAllLines(f);
                    int s;
                    if (l.Length > 0 && int.TryParse(l[0], out s)) return s;
                }
            }
            catch { }
            return 48;
        }
    }

    // ==================== 点击特效 ====================
    // 一个点击穿透的全屏透明层: 监听全局点击, 在落点画一圈扩散的柒嘿光
    internal class ClickFx : Window
    {
        private const int WH_MOUSE_LL = 14;
        private const int WM_LBUTTONDOWN = 0x0201;
        private const int WM_RBUTTONDOWN = 0x0204;
        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TRANSPARENT = 0x20;
        private const int WS_EX_LAYERED = 0x80000;
        private const int WS_EX_NOACTIVATE = 0x8000000;
        private const int WS_EX_TOOLWINDOW = 0x80;

        private delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SetWindowsHookEx(int idHook, HookProc lpfn, IntPtr hMod, uint dwThreadId);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UnhookWindowsHookEx(IntPtr hhk);
        [DllImport("user32.dll")]
        private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr GetModuleHandle(string lpModuleName);
        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hWnd, int nIndex);
        [DllImport("user32.dll")]
        private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT { public int X; public int Y; }
        [StructLayout(LayoutKind.Sequential)]
        private struct MSLLHOOKSTRUCT
        {
            public POINT pt; public uint mouseData; public uint flags; public uint time; public IntPtr dwExtraInfo;
        }

        private class Fx { public double X, Y; public DateTime T0; public bool Right; }

        private IntPtr _hook = IntPtr.Zero;
        private HookProc _proc;
        private readonly List<Fx> _items = new List<Fx>();
        private DispatcherTimer _timer;
        private const double Life = 560.0;

        public int FxStyle = 0;                                   // 0 光环 1 爪印 2 星芒 3 涟漪
        public Color Tint = Color.FromRgb(0xD6, 0xF2, 0x4A);    // 左键颜色

        public ClickFx()
        {
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ShowActivated = false;
            ResizeMode = ResizeMode.NoResize;
            Focusable = false;
            IsHitTestVisible = false;
            Left = SystemParameters.VirtualScreenLeft;
            Top = SystemParameters.VirtualScreenTop;
            Width = SystemParameters.VirtualScreenWidth;
            Height = SystemParameters.VirtualScreenHeight;
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            IntPtr h = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            int ex = GetWindowLong(h, GWL_EXSTYLE);
            SetWindowLong(h, GWL_EXSTYLE, ex | WS_EX_TRANSPARENT | WS_EX_LAYERED | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW);
        }

        public void Start()
        {
            if (_hook != IntPtr.Zero) return;
            _proc = HookCallback;
            _hook = SetWindowsHookEx(WH_MOUSE_LL, _proc, GetModuleHandle(null), 0);
            _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
            _timer.Tick += delegate { Tick(); };
            _timer.Start();
        }

        public void Stop()
        {
            if (_timer != null) { _timer.Stop(); _timer = null; }
            if (_hook != IntPtr.Zero) { UnhookWindowsHookEx(_hook); _hook = IntPtr.Zero; }
            lock (_items) { _items.Clear(); }
            InvalidateVisual();
        }

        private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                int msg = (int)wParam;
                if (msg == WM_LBUTTONDOWN || msg == WM_RBUTTONDOWN)
                {
                    var info = (MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(MSLLHOOKSTRUCT));
                    int px = info.pt.X, py = info.pt.Y;
                    bool right = (msg == WM_RBUTTONDOWN);
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        var pt = PointFromScreen(new System.Windows.Point(px, py));
                        lock (_items)
                        {
                            _items.Add(new Fx { X = pt.X, Y = pt.Y, T0 = DateTime.Now, Right = right });
                            if (_items.Count > 10) _items.RemoveAt(0);
                        }
                        InvalidateVisual();
                    }));
                }
            }
            return CallNextHookEx(_hook, nCode, wParam, lParam);
        }

        private void Tick()
        {
            int live;
            lock (_items) { live = _items.Count; }
            if (live == 0) return;
            InvalidateVisual();
            DateTime now = DateTime.Now;
            lock (_items)
            {
                _items.RemoveAll(delegate (Fx f) { return (now - f.T0).TotalMilliseconds > Life; });
            }
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            List<Fx> snap;
            lock (_items) { snap = new List<Fx>(_items); }
            DateTime now = DateTime.Now;
            foreach (var f in snap)
            {
                double t = (now - f.T0).TotalMilliseconds / Life;
                if (t < 0 || t > 1) continue;
                Color c = f.Right ? Color.FromRgb(0xC9, 0xA6, 0xFF) : Tint;
                switch (FxStyle)
                {
                    case 1: DrawPaw(dc, f, t, c); break;
                    case 2: DrawStar(dc, f, t, c); break;
                    case 3: DrawRipple(dc, f, t, c); break;
                    default: DrawRing(dc, f, t, c); break;
                }
            }
        }

        private void DrawRing(DrawingContext dc, Fx f, double t, Color c)
        {
            double e = 1.0 - Math.Pow(1.0 - t, 3.0);
            double a = t < 0.38 ? 1.0 : 1.0 - (t - 0.38) / 0.62;
            var pt = new System.Windows.Point(f.X, f.Y);
            var pen = new Pen(new SolidColorBrush(Color.FromArgb((byte)(a * 215), c.R, c.G, c.B)), 0.5 + 2.4 * a);
            pen.Freeze();
            dc.DrawEllipse(null, pen, pt, 4.0 + 33.0 * e, 4.0 + 33.0 * e);
            var pen2 = new Pen(new SolidColorBrush(Color.FromArgb((byte)(a * 110), c.R, c.G, c.B)), 0.4 + 1.4 * a);
            pen2.Freeze();
            dc.DrawEllipse(null, pen2, pt, 1.5 + 14.0 * e, 1.5 + 14.0 * e);
            if (t < 0.42)
            {
                var dot = new SolidColorBrush(Color.FromArgb((byte)((1.0 - t / 0.42) * 240), c.R, c.G, c.B));
                dot.Freeze();
                dc.DrawEllipse(dot, null, pt, 2.8 * (1.0 - t * 0.6), 2.8 * (1.0 - t * 0.6));
            }
        }

        private void DrawPaw(DrawingContext dc, Fx f, double t, Color c)
        {
            double e = 1.0 - Math.Pow(1.0 - t, 3.0);
            double a = t < 0.34 ? 1.0 : 1.0 - (t - 0.34) / 0.66;
            var pt = new System.Windows.Point(f.X, f.Y);
            var ring = new Pen(new SolidColorBrush(Color.FromArgb((byte)(a * 130), c.R, c.G, c.B)), 1.4);
            ring.Freeze();
            dc.DrawEllipse(null, ring, pt, 11 + 24 * e, 11 + 24 * e);

            double s = 0.55 + 0.62 * e;
            var brush = new SolidColorBrush(Color.FromArgb((byte)(a * 238), c.R, c.G, c.B));
            brush.Freeze();
            dc.DrawEllipse(brush, null, new System.Windows.Point(f.X, f.Y + 3.4 * s), 4.3 * s, 3.3 * s);
            double[] ang = { -54, -19, 19, 54 };
            for (int i = 0; i < 4; i++)
            {
                double rad = ang[i] * Math.PI / 180.0;
                double rx = Math.Sin(rad) * 6.6 * s;
                double ry = -Math.Cos(rad) * 6.2 * s;
                dc.DrawEllipse(brush, null, new System.Windows.Point(f.X + rx, f.Y + ry - 0.8 * s), 2.0 * s, 2.4 * s);
            }
        }

        private void DrawStar(DrawingContext dc, Fx f, double t, Color c)
        {
            double e = 1.0 - Math.Pow(1.0 - t, 4.0);
            double a = t < 0.30 ? 1.0 : 1.0 - (t - 0.30) / 0.70;
            var pt = new System.Windows.Point(f.X, f.Y);
            var longPen = new Pen(new SolidColorBrush(Color.FromArgb((byte)(a * 235), c.R, c.G, c.B)), 1.0 + 1.6 * a);
            longPen.Freeze();
            for (int i = 0; i < 4; i++)
            {
                double ang = Math.PI / 2 * i;
                dc.DrawLine(longPen,
                    new System.Windows.Point(f.X + Math.Cos(ang) * (3.5 + 9 * e), f.Y + Math.Sin(ang) * (3.5 + 9 * e)),
                    new System.Windows.Point(f.X + Math.Cos(ang) * (7 + 30 * e), f.Y + Math.Sin(ang) * (7 + 30 * e)));
            }
            var shortPen = new Pen(new SolidColorBrush(Color.FromArgb((byte)(a * 165), c.R, c.G, c.B)), 0.8 + 0.9 * a);
            shortPen.Freeze();
            for (int i = 0; i < 4; i++)
            {
                double ang = Math.PI / 2 * i + Math.PI / 4;
                dc.DrawLine(shortPen,
                    new System.Windows.Point(f.X + Math.Cos(ang) * (2.5 + 6 * e), f.Y + Math.Sin(ang) * (2.5 + 6 * e)),
                    new System.Windows.Point(f.X + Math.Cos(ang) * (5 + 19 * e), f.Y + Math.Sin(ang) * (5 + 19 * e)));
            }
            var b = new SolidColorBrush(Color.FromArgb((byte)(a * 230), c.R, c.G, c.B));
            b.Freeze();
            dc.DrawEllipse(b, null, pt, 2.2 * (1 - t * 0.4), 2.2 * (1 - t * 0.4));
        }

        private void DrawRipple(DrawingContext dc, Fx f, double t, Color c)
        {
            var pt = new System.Windows.Point(f.X, f.Y);
            for (int i = 0; i < 3; i++)
            {
                double ti = (t - i * 0.13) / 0.74;
                if (ti < 0 || ti > 1) continue;
                double e = 1.0 - Math.Pow(1.0 - ti, 2.6);
                double a = (1.0 - ti) * 0.88;
                var pen = new Pen(new SolidColorBrush(Color.FromArgb((byte)(a * 215), c.R, c.G, c.B)), 0.6 + 1.6 * a);
                pen.Freeze();
                double r = 5 + 30 * e;
                dc.DrawEllipse(null, pen, pt, r, r);
            }
        }
    }
    // ==================== 主窗口 ====================
    internal class MainWindow : Window
    {
        private string _selected = "Arrow";
        private int _size = 48;
        private Theme _theme = Themes.All[0];
        private int _fxStyle = 0;
        private string _fxTintHex = "";
        private SettingsWindow _settings;
        private readonly Dictionary<string, Image> _tiles = new Dictionary<string, Image>();
        private Image _bigPreview;
        private TextBlock _bigName, _bigHint, _status, _sizeLabel;
        private Border _applyBtn, _restoreBtn;

        internal static readonly Color C_BG = Color.FromRgb(0x17, 0x18, 0x1D);
        internal static readonly Color C_CARD = Color.FromRgb(0x1F, 0x21, 0x28);
        internal static readonly Color C_LINE = Color.FromRgb(0x2C, 0x2F, 0x39);
        internal static readonly Color C_TEXT = Color.FromRgb(0xF2, 0xF3, 0xF5);
        internal static readonly Color C_MUTED = Color.FromRgb(0x8B, 0x90, 0x9E);
        internal static readonly Color C_ACCENT = Color.FromRgb(0xD4, 0xF0, 0x44);

        public MainWindow()
        {
            Title = "柒嘿指针";
            Width = 880; Height = 700;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ResizeMode = ResizeMode.NoResize;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);

            _size = CursorSys.LastSize();
            if (_size <= 0) _size = 48;

            _theme = Themes.Get(Cfg.Get("theme", "ink"));
            _fxStyle = Cfg.GetInt("fxstyle", 0);
            _fxTintHex = Cfg.Get("fxtint", "");
            _size = Math.Max(20, Math.Min(128, Cfg.GetInt("size", 48)));
            Themes.Use(_theme);
            BuildUi();
            GenerateAll();
            RefreshPreviews();
            SetupAnimation();
            Loaded += delegate
            {
                InitTray();
                UpdateStatus();
                bool on = false;
                try { on = File.Exists(FxFile) && File.ReadAllText(FxFile).Trim() == "1"; } catch { }
                if (on) SetFx(true); else UpdateFxChip();
                if (Array.IndexOf(Environment.GetCommandLineArgs(), "--tray") > 0) Hide();
            };
            Closing += delegate (object s, System.ComponentModel.CancelEventArgs e)
            {
                e.Cancel = true;
                WindowState = WindowState.Minimized;
            };
        }

        private WF.NotifyIcon _tray;

        private void InitTray()
        {
            if (_tray != null) return;
            _tray = new WF.NotifyIcon();
            try
            {
                string ico = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "柒嘿指针.ico");
                if (File.Exists(ico)) _tray.Icon = new SD.Icon(ico);
                else _tray.Icon = SD.SystemIcons.Application;
            }
            catch { _tray.Icon = SD.SystemIcons.Application; }
            _tray.Text = "柒嘿指针";
            var menu = new WF.ContextMenuStrip();
            menu.Items.Add("打开面板", null, delegate { ShowPanel(); });
            menu.Items.Add("应用柒嘿指针", null, delegate { DoApply(); });
            menu.Items.Add("还原默认指针", null, delegate { DoRestore(); });
            menu.Items.Add(new WF.ToolStripSeparator());
            menu.Items.Add("退出", null, delegate
            {
                if (_fx != null) { _fx.Stop(); _fx.Close(); }
                _tray.Visible = false;
                _tray.Dispose();
                System.Windows.Application.Current.Shutdown();
            });
            _tray.ContextMenuStrip = menu;
            _tray.DoubleClick += delegate { ShowPanel(); };
            _tray.Visible = true;
        }

        private void ShowPanel()
        {
            Show();
            WindowState = WindowState.Normal;
            Activate();
        }

        // ---------- UI ----------
        private void BuildUi()
        {
            var outer = new Border
            {
                Margin = new Thickness(16),
                CornerRadius = new CornerRadius(20),
                Background = new SolidColorBrush(C_BG),
                BorderBrush = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                Effect = new DropShadowEffect { BlurRadius = 34, ShadowDepth = 0, Opacity = 0.55, Color = Colors.Black }
            };
            var root = new Grid();
            outer.Child = root;
            Content = outer;

            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(58) });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(96) });

            // ---- 标题栏 ----
            var bar = new Grid { Margin = new Thickness(18, 0, 10, 0) };
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            bar.MouseLeftButtonDown += delegate (object s, MouseButtonEventArgs e) { try { DragMove(); } catch { } };
            root.Children.Add(bar);

            var logo = new Image
            {
                Width = 30, Height = 30, VerticalAlignment = VerticalAlignment.Center,
                Source = ToWpf(Art.CatIcon(64))
            };
            var logoBox = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            logoBox.Children.Add(logo);
            var tt = new StackPanel { Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            tt.Children.Add(new TextBlock { Text = "柒嘿指针", Foreground = new SolidColorBrush(C_TEXT), FontSize = 16, FontWeight = FontWeights.SemiBold, FontFamily = new FontFamily("Microsoft YaHei") });
            tt.Children.Add(new TextBlock { Text = "QIHEI  CURSOR  ·  v" + Updater.AppVer, Foreground = new SolidColorBrush(C_MUTED), FontSize = 10.5, Margin = new Thickness(0, 1, 0, 0) });
            logoBox.Children.Add(tt);
            bar.Children.Add(logoBox);

            var win = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            win.Children.Add(CircleBtn("—", delegate { WindowState = WindowState.Minimized; }));
            win.Children.Add(CircleBtn("✕", delegate { HideToTray(); }));
            Grid.SetColumn(win, 2);
            bar.Children.Add(win);

            // ---- 主体 ----
            var body = new Grid { Margin = new Thickness(18, 4, 18, 0) };
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(238) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Grid.SetRow(body, 1);
            root.Children.Add(body);

            BuildPreviewCard(body);
            BuildGrid(body);

            // ---- 底栏 ----
            var bottom = new Grid { Margin = new Thickness(18, 10, 18, 14) };
            bottom.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            bottom.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            bottom.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetRow(bottom, 2);
            root.Children.Add(bottom);

            var sizePanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            sizePanel.Children.Add(new TextBlock
            {
                Text = "大小", Foreground = new SolidColorBrush(C_MUTED), FontSize = 11.5,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0)
            });
            var sizeSlider = new Slider
            {
                Width = 140, Minimum = 20, Maximum = 128, Value = _size,
                VerticalAlignment = VerticalAlignment.Center, SmallChange = 1, LargeChange = 8
            };
            _sizeLabel = new TextBlock
            {
                Text = _size + "px", FontSize = 11.5, Foreground = new SolidColorBrush(C_TEXT), Width = 42,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0),
                FontFamily = new FontFamily("Microsoft YaHei")
            };
            var sizeTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(420) };
            sizeTimer.Tick += delegate
            {
                sizeTimer.Stop();
                GenerateAll();
                RefreshPreviews();
                if (CursorSys.IsApplied()) DoApply(); else UpdateStatus();
            };
            sizeSlider.ValueChanged += delegate
            {
                _size = (int)Math.Round(sizeSlider.Value);
                _sizeLabel.Text = _size + "px";
                RefreshPreviews();
                sizeTimer.Stop();
                sizeTimer.Start();
            };
            sizePanel.Children.Add(sizeSlider);
            sizePanel.Children.Add(_sizeLabel);
            bottom.Children.Add(sizePanel);

            var midBar = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _fxLabel = new TextBlock
            {
                Text = "点击特效", FontSize = 11.5, Foreground = new SolidColorBrush(C_MUTED),
                VerticalAlignment = VerticalAlignment.Center,
                FontFamily = new FontFamily("Microsoft YaHei")
            };
            _fxChip = new Border
            {
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(11, 6, 11, 6),
                Margin = new Thickness(14, 0, 0, 0),
                Background = new SolidColorBrush(C_CARD),
                BorderBrush = new SolidColorBrush(C_LINE),
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand,
                Child = _fxLabel
            };
            _fxChip.MouseLeftButtonUp += delegate { SetFx(!_fxOn); };
            midBar.Children.Add(_fxChip);

            _status = new TextBlock
            {
                Text = "", Foreground = new SolidColorBrush(C_MUTED), FontSize = 11.5,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 10, 0),
                FontFamily = new FontFamily("Microsoft YaHei")
            };
            midBar.Children.Add(_status);
            Grid.SetColumn(midBar, 1);
            bottom.Children.Add(midBar);

            var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _restoreBtn = Pill("还原默认", false, delegate { DoRestore(); });
            _applyBtn = Pill("应用柒嘿指针", true, delegate { DoApply(); });
            actions.Children.Add(Pill("设置", false, delegate { OpenSettings(); }));
            actions.Children.Add(_restoreBtn);
            actions.Children.Add(_applyBtn);
            Grid.SetColumn(actions, 2);
            bottom.Children.Add(actions);

            UpdateSizeChips();
        }

        private readonly List<Border> _sizeChips = new List<Border>();

        // ---------- 点击特效 ----------
        private ClickFx _fx;
        private bool _fxOn;
        private Border _fxChip;
        private TextBlock _fxLabel;

        private static string FxFile { get { return Path.Combine(Program.DataDir, "fx.txt"); } }

        private void SetFx(bool on)
        {
            _fxOn = on;
            try
            {
                if (on)
                {
                    if (_fx == null)
                    {
                        _fx = new ClickFx();
                        _fx.FxStyle = _fxStyle;
                        _fx.Show();
                        _fx.Start();
                        ApplyFxTint();
                    }
                }
                else if (_fx != null)
                {
                    _fx.Stop();
                    _fx.Close();
                    _fx = null;
                }
            }
            catch { }
            try { File.WriteAllText(FxFile, on ? "1" : "0"); } catch { }
            UpdateFxChip();
        }

        private void UpdateFxChip()
        {
            if (_fxChip == null) return;
            _fxChip.BorderBrush = new SolidColorBrush(_fxOn ? Color.FromArgb(170, 0xD4, 0xF0, 0x44) : C_LINE);
            _fxChip.Background = new SolidColorBrush(_fxOn ? Color.FromArgb(26, 0xD4, 0xF0, 0x44) : C_CARD);
            _fxLabel.Foreground = new SolidColorBrush(_fxOn ? Color.FromRgb(0xD4, 0xF0, 0x44) : C_MUTED);
            _fxLabel.Text = _fxOn ? "点击特效 开" : "点击特效";
        }

        // ---------- 主题与特效设置 ----------
        internal Theme CurTheme { get { return _theme; } }
        internal int CurFxStyle { get { return _fxStyle; } }
        internal string CurFxTintHex { get { return _fxTintHex; } }

        internal void SetTheme(string id)
        {
            _theme = Themes.Get(id);
            Cfg.Set("theme", _theme.Id);
            GenerateAll();
            RefreshPreviews();
            ApplyFxTint();
            if (CursorSys.IsApplied()) DoApply(); else UpdateStatus();
        }

        internal void SetFxStyle(int s)
        {
            _fxStyle = s;
            Cfg.Set("fxstyle", s.ToString());
            if (_fx != null) _fx.FxStyle = s;
        }

        internal void SetFxTintHex(string hex)
        {
            _fxTintHex = hex == null ? "" : hex;
            Cfg.Set("fxtint", _fxTintHex);
            ApplyFxTint();
        }

        private void ApplyFxTint()
        {
            if (_fx == null) return;
            Color c = Color.FromRgb(_theme.Accent.R, _theme.Accent.G, _theme.Accent.B);
            if (_fxTintHex.Length >= 6)
            {
                try
                {
                    SD.Color sd = Art.Hex(_fxTintHex);
                    c = Color.FromRgb(sd.R, sd.G, sd.B);
                }
                catch { }
            }
            _fx.Tint = c;
        }

        internal void OpenSettings()
        {
            if (_settings == null)
            {
                _settings = new SettingsWindow(this);
                _settings.Closed += delegate { _settings = null; };
                _settings.Show();
            }
            else { _settings.Activate(); }
        }
        private void UpdateSizeChips()
        {
            int[] vals = { 32, 48, 64, 96 };
            for (int i = 0; i < _sizeChips.Count && i < vals.Length; i++)
            {
                bool on = vals[i] == _size;
                _sizeChips[i].Background = new SolidColorBrush(on ? Color.FromArgb(38, 0xD4, 0xF0, 0x44) : C_CARD);
                _sizeChips[i].BorderBrush = new SolidColorBrush(on ? Color.FromArgb(150, 0xD4, 0xF0, 0x44) : C_LINE);
                var tb = _sizeChips[i].Child as TextBlock;
                if (tb != null)
                    tb.Foreground = new SolidColorBrush(on ? C_ACCENT : C_MUTED);
            }
        }

        private Border CircleBtn(string text, Action act)
        {
            var b = new Border
            {
                Width = 30, Height = 30, Margin = new Thickness(6, 0, 0, 0),
                CornerRadius = new CornerRadius(9),
                Background = Brushes.Transparent,
                Cursor = Cursors.Hand,
                Child = new TextBlock
                {
                    Text = text, Foreground = new SolidColorBrush(C_MUTED), FontSize = 12,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            b.MouseEnter += delegate { b.Background = new SolidColorBrush(Color.FromArgb(26, 255, 255, 255)); };
            b.MouseLeave += delegate { b.Background = Brushes.Transparent; };
            b.MouseLeftButtonDown += delegate (object s2, MouseButtonEventArgs e2) { e2.Handled = true; };
            b.MouseLeftButtonUp += delegate { act(); };
            return b;
        }

        private Border Pill(string text, bool primary, Action act)
        {
            var b = new Border
            {
                CornerRadius = new CornerRadius(11),
                Padding = new Thickness(18, 9, 18, 9),
                Margin = new Thickness(8, 0, 0, 0),
                Cursor = Cursors.Hand,
                Background = new SolidColorBrush(primary ? C_ACCENT : C_CARD),
                BorderBrush = new SolidColorBrush(primary ? C_ACCENT : C_LINE),
                BorderThickness = new Thickness(1),
                Child = new TextBlock
                {
                    Text = text, FontSize = 12.5,
                    FontFamily = new FontFamily("Microsoft YaHei"),
                    FontWeight = primary ? FontWeights.SemiBold : FontWeights.Normal,
                    Foreground = new SolidColorBrush(primary ? Color.FromRgb(0x14, 0x15, 0x18) : C_TEXT)
                }
            };
            b.MouseLeftButtonUp += delegate { act(); };
            b.MouseEnter += delegate { b.Opacity = 0.88; };
            b.MouseLeave += delegate { b.Opacity = 1; };
            return b;
        }

        private void BuildPreviewCard(Grid body)
        {
            var card = new Border
            {
                CornerRadius = new CornerRadius(16),
                Background = new SolidColorBrush(C_CARD),
                BorderBrush = new SolidColorBrush(C_LINE),
                BorderThickness = new Thickness(1)
            };
            var sp = new StackPanel();
            card.Child = sp;

            var stage = new Border
            {
                Height = 300, Margin = new Thickness(10, 10, 10, 0),
                CornerRadius = new CornerRadius(12),
                Background = new SolidColorBrush(Color.FromRgb(0x12, 0x13, 0x17))
            };
            _bigPreview = new Image
            {
                Width = 210, Height = 210,
                Stretch = Stretch.Uniform
            };
            RenderOptions.SetBitmapScalingMode(_bigPreview, BitmapScalingMode.HighQuality);
            stage.Child = _bigPreview;
            sp.Children.Add(stage);

            _bigName = new TextBlock
            {
                Text = "正常选择", Foreground = new SolidColorBrush(C_TEXT), FontSize = 15,
                FontWeight = FontWeights.SemiBold, Margin = new Thickness(16, 12, 16, 0),
                FontFamily = new FontFamily("Microsoft YaHei")
            };
            sp.Children.Add(_bigName);

            _bigHint = new TextBlock
            {
                Text = "热点在箭头尖端", Foreground = new SolidColorBrush(C_MUTED), FontSize = 11,
                Margin = new Thickness(16, 4, 16, 0), TextWrapping = TextWrapping.Wrap,
                FontFamily = new FontFamily("Microsoft YaHei")
            };
            sp.Children.Add(_bigHint);

            body.Children.Add(card);
        }

        private void BuildGrid(Grid body)
        {
            var card = new Border
            {
                CornerRadius = new CornerRadius(16),
                Background = new SolidColorBrush(C_CARD),
                BorderBrush = new SolidColorBrush(C_LINE),
                BorderThickness = new Thickness(1)
            };
            var scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Margin = new Thickness(8),
                Padding = new Thickness(4)
            };
            var wrap = new WrapPanel { Orientation = Orientation.Horizontal };
            scroll.Content = wrap;
            _wrapPanel = wrap;
            card.Child = scroll;
            Grid.SetColumn(card, 2);
            body.Children.Add(card);

            foreach (var r in Roles.All)
            {
                var tile = new Border
                {
                    Width = 100, Height = 88, Margin = new Thickness(4),
                    CornerRadius = new CornerRadius(12),
                    Background = new SolidColorBrush(Color.FromRgb(0x18, 0x1A, 0x20)),
                    BorderBrush = new SolidColorBrush(C_LINE),
                    BorderThickness = new Thickness(1),
                    Cursor = Cursors.Hand,
                    Tag = r.Key
                };
                var st = new StackPanel();
                var img = new Image { Width = 44, Height = 44, Margin = new Thickness(0, 10, 0, 0) };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                st.Children.Add(img);
                st.Children.Add(new TextBlock
                {
                    Text = r.Name, FontSize = 10.5, Foreground = new SolidColorBrush(C_MUTED),
                    HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 5, 0, 0),
                    FontFamily = new FontFamily("Microsoft YaHei")
                });
                tile.Child = st;
                tile.MouseLeftButtonUp += delegate
                {
                    _selected = (string)tile.Tag;
                    RefreshPreviews();
                };
                tile.MouseEnter += delegate { tile.Background = new SolidColorBrush(Color.FromRgb(0x22, 0x25, 0x2D)); };
                tile.MouseLeave += delegate { tile.Background = new SolidColorBrush(Color.FromRgb(0x18, 0x1A, 0x20)); };
                _tiles[r.Key] = img;
                wrap.Children.Add(tile);
            }
        }

        // ---------- 生成 ----------
        private void GenerateAll()
        {
            string dir = Path.Combine(Program.CurDir, "s" + _size);
            Themes.Use(_theme);
            Program.Generate(dir, _size, _theme != null && _theme.Rgb);
            Themes.Use(_theme);
            _currentDir = dir;
        }

        private string _currentDir = "";

        private void RefreshPreviews()
        {
            foreach (var kv in _tiles)
            {
                using (var bmp = Art.Render(kv.Key, 64))
                    kv.Value.Source = ToWpf(bmp);
            }
            var role = Roles.Get(_selected);
            using (var big = Art.Render(_selected, 128))
                _bigPreview.Source = ToWpf(big);
            _bigName.Text = role.Name;
            _bigHint.Text = HintFor(role.Key);

            foreach (var t in _wrapPanel.Children)
            {
                var b = t as Border;
                if (b == null) continue;
                bool on = (string)b.Tag == _selected;
                b.BorderBrush = new SolidColorBrush(on ? Color.FromArgb(170, 0xD4, 0xF0, 0x44) : C_LINE);
                b.Background = new SolidColorBrush(on ? Color.FromArgb(26, 0xD4, 0xF0, 0x44) : Color.FromRgb(0x18, 0x1A, 0x20));
            }
        }

        private WrapPanel _wrapPanel;

        // ---------- 界面里的动画预览 ----------
        private DispatcherTimer _aniTimer;
        private int _aniTick;
        private readonly Dictionary<string, List<BitmapSource>> _ani64 = new Dictionary<string, List<BitmapSource>>();
        private readonly Dictionary<string, List<BitmapSource>> _ani128 = new Dictionary<string, List<BitmapSource>>();

        private void SetupAnimation()
        {
            foreach (var r in Roles.All)
            {
                int n = Art.AniFrames(r.Key);
                if (n <= 0) continue;
                var l64 = new List<BitmapSource>();
                var l128 = new List<BitmapSource>();
                for (int f = 0; f < n; f++)
                {
                    using (var b = Art.RenderAni(r.Key, 64, f, n)) l64.Add(ToWpf(b));
                    using (var b = Art.RenderAni(r.Key, 128, f, n)) l128.Add(ToWpf(b));
                }
                _ani64[r.Key] = l64;
                _ani128[r.Key] = l128;
            }
            _aniTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(72) };
            _aniTimer.Tick += delegate
            {
                _aniTick++;
                foreach (var kv in _ani64)
                {
                    Image img;
                    if (!_tiles.TryGetValue(kv.Key, out img)) continue;
                    if (kv.Value.Count == 0) continue;
                    img.Source = kv.Value[_aniTick % kv.Value.Count];
                }
                List<BitmapSource> big;
                if (_ani128.TryGetValue(_selected, out big) && big.Count > 0)
                    _bigPreview.Source = big[_aniTick % big.Count];
            };
            _aniTimer.Start();
        }

        private static string HintFor(string key)
        {
            switch (key)
            {
                case "Arrow": return "柒嘿主指针 · 点击热点在左上角";
                case "Help": return "箭头 + 问号";
                case "AppStarting": return "箭头 + 小沙漏, 后台忙时出现";
                case "Wait": return "沙漏, 系统忙时出现";
                case "Crosshair": return "十字准星 + 柒嘿黄绿点";
                case "IBeam": return "工字形, 选中文字时出现";
                case "NWPen": return "铅笔, 手写输入时出现";
                case "No": return "红色禁止符, 拖到无效区域时出现";
                case "SizeNS": return "上下拉伸";
                case "SizeWE": return "左右拉伸";
                case "SizeNWSE": return "左上到右下拉伸";
                case "SizeNESW": return "右上到左下拉伸";
                case "SizeAll": return "四向移动";
                case "UpArrow": return "向上箭头备选指针";
                case "Hand": return "手掌, 悬停链接时出现";
                case "Pin": return "图钉, 位置选择";
                default: return "人形, 个人选择";
            }
        }

        // ---------- 动作 ----------
        private void DoApply()
        {
            try
            {
                if (_currentDir.Length == 0 || !Directory.Exists(_currentDir)) GenerateAll();
                string err = CursorSys.Apply(_currentDir, _size);
                if (err != null) { SetStatus(err, true); return; }
                Cfg.Set("size", _size.ToString());
                SetStatus("已应用 · " + _size + "px " + _theme.Name + (_size != 32 ? " · 大小需注销后生效" : ""), false);
                if (_tray != null) _tray.ShowBalloonTip(1600, "柒嘿指针", "已换上柒嘿指针喵~ 想换回随时点「还原默认」", WF.ToolTipIcon.None);
            }
            catch (Exception ex) { SetStatus("应用失败: " + ex.Message, true); }
        }

        // 外部皮肤(在线下载)装上后重新落地一次, 走同一套应用链
        internal void ApplyExternal(string label)
        {
            try
            {
                if (_currentDir.Length == 0 || !Directory.Exists(_currentDir)) GenerateAll();
                string err = CursorSys.Apply(_currentDir, _size);
                if (err != null) { SetStatus(err, true); return; }
                SetStatus("当前皮肤: " + label, false);
                if (_tray != null) _tray.ShowBalloonTip(1600, "柒嘿指针", "已换上「" + label + "」", WF.ToolTipIcon.None);
            }
            catch (Exception ex) { SetStatus("应用失败: " + ex.Message, true); }
        }

        private void DoRestore()
        {
            try
            {
                string err = CursorSys.Restore();
                SetStatus(err ?? "已还原 Windows 默认指针", err != null);
                if (err == null && _tray != null) _tray.ShowBalloonTip(1600, "柒嘿指针", "已还原为 Windows 默认指针", WF.ToolTipIcon.None);
            }
            catch (Exception ex) { SetStatus("还原失败: " + ex.Message, true); }
        }

        private void UpdateStatus()
        {
            SetStatus(CursorSys.IsApplied() ? (Packs.Active ? "当前皮肤: " + Packs.ActiveName : "当前正在使用柒嘿指针") : "当前为系统默认指针", false);
        }

        internal void SetStatus(string text, bool error)
        {
            _status.Text = text;
            _status.Foreground = new SolidColorBrush(error ? Color.FromRgb(0xF0, 0x8A, 0x8A) : C_MUTED);
        }

        private void HideToTray()
        {
            WindowState = WindowState.Minimized;
        }

        private static Brush CheckerBrush()
        {
            var group = new DrawingGroup();
            var bg = new GeometryDrawing(new SolidColorBrush(Color.FromRgb(0x0E, 0x0F, 0x13)), null, new RectangleGeometry(new Rect(0, 0, 18, 18)));
            var sq1 = new GeometryDrawing(new SolidColorBrush(Color.FromRgb(0x14, 0x15, 0x1A)), null, new RectangleGeometry(new Rect(0, 0, 9, 9)));
            var sq2 = new GeometryDrawing(new SolidColorBrush(Color.FromRgb(0x14, 0x15, 0x1A)), null, new RectangleGeometry(new Rect(9, 9, 9, 9)));
            group.Children.Add(bg);
            group.Children.Add(sq1);
            group.Children.Add(sq2);
            var brush = new DrawingBrush(group)
            {
                TileMode = TileMode.Tile,
                Viewport = new Rect(0, 0, 18, 18),
                ViewportUnits = BrushMappingMode.Absolute,
                Stretch = Stretch.None
            };
            brush.Freeze();
            return brush;
        }
        private static BitmapSource ToWpf(SD.Bitmap bmp)
        {
            IntPtr h = bmp.GetHbitmap(SD.Color.FromArgb(0));
            try
            {
                var src = System.Windows.Interop.Imaging.CreateBitmapSourceFromHBitmap(
                    h, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                src.Freeze();
                return src;
            }
            finally
            {
                DeleteObject(h);
                bmp.Dispose();
            }
        }

        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr hObject);
    }

    // ==================== 皮肤预览窗 ====================
    internal class SkinPreviewWindow : Window
    {
        public SkinPreviewWindow(Packs.Pack pk, Packs.Fetched f)
        {
            Title = "皮肤预览";
            Width = 470; Height = 372;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ShowInTaskbar = false;

            var card = new Border
            {
                Margin = new Thickness(12),
                CornerRadius = new CornerRadius(18),
                Background = new SolidColorBrush(MainWindow.C_BG),
                BorderBrush = new SolidColorBrush(Color.FromArgb(45, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                Effect = new DropShadowEffect { BlurRadius = 28, ShadowDepth = 0, Opacity = 0.6, Color = Colors.Black }
            };
            var sp = new StackPanel { Margin = new Thickness(20, 16, 20, 16) };

            // 标题行：名字 + 分类胶囊 + 关闭
            var head = new Grid();
            var titleRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            titleRow.Children.Add(new TextBlock
            {
                Text = pk.Name, FontSize = 16, FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(MainWindow.C_TEXT), FontFamily = new FontFamily("Microsoft YaHei"),
                VerticalAlignment = VerticalAlignment.Center
            });
            var pill = new Border
            {
                CornerRadius = new CornerRadius(6), Padding = new Thickness(7, 2, 7, 3),
                Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
                Background = new SolidColorBrush(Color.FromArgb(28, 255, 255, 255))
            };
            pill.Child = new TextBlock
            {
                Text = pk.Cat, FontSize = 9, Foreground = new SolidColorBrush(MainWindow.C_MUTED),
                FontFamily = new FontFamily("Microsoft YaHei")
            };
            titleRow.Children.Add(pill);
            head.Children.Add(titleRow);

            var close = new TextBlock
            {
                Text = "✕", FontSize = 13, Foreground = new SolidColorBrush(MainWindow.C_MUTED),
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center,
                Cursor = Cursors.Hand, Margin = new Thickness(0, 0, 2, 0)
            };
            close.MouseLeftButtonUp += delegate { DialogResult = false; };
            head.Children.Add(close);
            sp.Children.Add(head);

            sp.Children.Add(new TextBlock
            {
                Text = pk.Desc, FontSize = 10.5, Margin = new Thickness(0, 5, 0, 14),
                Foreground = new SolidColorBrush(MainWindow.C_MUTED), FontFamily = new FontFamily("Microsoft YaHei")
            });

            // 三格预览
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(PreviewCell("正常选择", f.Dir, "Arrow"));
            row.Children.Add(PreviewCell("链接选择", f.Dir, "Hand"));
            row.Children.Add(PreviewCell("后台运行", f.Dir, "Wait"));
            sp.Children.Add(row);

            bool allIn = Packs.HasRole(f.Dir, "Arrow") && Packs.HasRole(f.Dir, "Hand") && Packs.HasRole(f.Dir, "Wait");
            sp.Children.Add(new TextBlock
            {
                Text = allIn ? "这套包的角色是齐的，装上后整组替换。" : "标「柒嘿」的那格这套包没有，会继续用柒嘿自己的指针。",
                FontSize = 9.5, Margin = new Thickness(0, 12, 0, 0),
                Foreground = new SolidColorBrush(Color.FromArgb(150, 150, 152, 160)),
                FontFamily = new FontFamily("Microsoft YaHei")
            });

            var btns = new StackPanel
            {
                Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 14, 0, 2)
            };
            var cancel = new Border
            {
                CornerRadius = new CornerRadius(10), Padding = new Thickness(18, 8, 18, 8),
                BorderThickness = new Thickness(1), BorderBrush = new SolidColorBrush(MainWindow.C_LINE),
                Background = new SolidColorBrush(MainWindow.C_CARD), Cursor = Cursors.Hand,
                Child = new TextBlock
                {
                    Text = "再看看", FontSize = 11.5, Foreground = new SolidColorBrush(MainWindow.C_TEXT),
                    FontFamily = new FontFamily("Microsoft YaHei")
                }
            };
            cancel.MouseLeftButtonUp += delegate { DialogResult = false; };

            var use = new Border
            {
                CornerRadius = new CornerRadius(10), Padding = new Thickness(20, 8, 20, 8), Margin = new Thickness(8, 0, 0, 0),
                Background = new SolidColorBrush(MainWindow.C_ACCENT), Cursor = Cursors.Hand,
                Child = new TextBlock
                {
                    Text = "使用这套", FontSize = 11.5, Foreground = new SolidColorBrush(Color.FromRgb(0x10, 0x11, 0x15)),
                    FontWeight = FontWeights.SemiBold, FontFamily = new FontFamily("Microsoft YaHei")
                }
            };
            use.MouseLeftButtonUp += delegate { DialogResult = true; };
            btns.Children.Add(cancel);
            btns.Children.Add(use);
            sp.Children.Add(btns);

            card.Child = sp;
            Content = card;
        }

        private FrameworkElement PreviewCell(string label, string dir, string role)
        {
            var cell = new StackPanel { Width = 132, Margin = new Thickness(0, 0, 9, 0) };
            var box = new Border
            {
                Width = 132, Height = 132, CornerRadius = new CornerRadius(14),
                Background = new SolidColorBrush(Color.FromRgb(0x0D, 0x0E, 0x12)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(34, 255, 255, 255)), BorderThickness = new Thickness(1),
                ClipToBounds = true
            };

            string file = Packs.FindRole(dir, role);
            bool fromPack = file != null;
            if (!fromPack) file = Packs.FindRoleLocal(role);
            var img = new Image { Stretch = Stretch.Uniform, Margin = new Thickness(14) };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            if (File.Exists(file))
            {
                using (var bmp = RenderCell(file, 124))
                {
                    if (bmp != null) img.Source = ToSource(bmp);
                }
            }
            box.Child = img;

            var lb = new TextBlock
            {
                Text = fromPack ? label : label + " · 柒嘿",
                FontSize = 9.5, HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 6, 0, 0),
                Foreground = new SolidColorBrush(fromPack ? MainWindow.C_MUTED : Color.FromArgb(140, 212, 240, 68)),
                FontFamily = new FontFamily("Microsoft YaHei")
            };
            cell.Children.Add(box);
            cell.Children.Add(lb);
            return cell;
        }

        // 把单色底的格子画成一个"小展柜"：渐变底 + 居中放大的指针
        private static SD.Bitmap RenderCell(string file, int size)
        {
            try
            {
                var bmp = new SD.Bitmap(size, size);
                using (var g = SD.Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SD2.SmoothingMode.HighQuality;
                    g.InterpolationMode = SD2.InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = SD2.PixelOffsetMode.HighQuality;
                    g.CompositingQuality = SD2.CompositingQuality.HighQuality;
                    int pad = size / 8;
                    Packs.DrawCursor(g, file, new SD.Rectangle(pad, pad, size - pad * 2, size - pad * 2));
                }
                return bmp;
            }
            catch { return null; }
        }

        private static BitmapSource ToSource(SD.Bitmap bmp)
        {
            using (var ms = new MemoryStream())
            {
                bmp.Save(ms, SDI.ImageFormat.Png);
                ms.Position = 0;
                var bi = new BitmapImage();
                bi.BeginInit();
                bi.StreamSource = ms;
                bi.CacheOption = BitmapCacheOption.OnLoad;
                bi.EndInit();
                bi.Freeze();
                return bi;
            }
        }
    }
    internal class SettingsWindow : Window
    {
        private readonly MainWindow _m;
        private readonly List<Border> _themeChips = new List<Border>();
        private readonly List<Border> _styleChips = new List<Border>();
        private readonly List<Border> _tintChips = new List<Border>();
        private readonly List<Border> _skinChips = new List<Border>();
        private TextBlock _skinLabel;
        private Border _skinOff;
        private TextBox _skinBox;
        private bool _busy;
        private Border _autoChip;
        private TextBlock _autoLabel;
        private TextBlock _updStatus;
        private Border _updGo;
        private Updater.Info _pending;

        private static readonly string[] TintPresets = { "", "D6F24A", "4FC3FF", "FF5A4E", "FFB43C", "B48CFF", "5CE0B0", "FF8FC4", "FFFFFF" };
        private static readonly string[] StyleNames = { "光环", "爪印", "星芒", "涟漪" };

        public SettingsWindow(MainWindow m)
        {
            _m = m;
            Title = "柒嘿指针 · 设置";
            Width = 452; Height = 780;
            Owner = m;
            ShowInTaskbar = false;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            Build();
        }

        private TextBlock Head(string s)
        {
            return new TextBlock
            {
                Text = s, Foreground = new SolidColorBrush(MainWindow.C_TEXT), FontSize = 12.5,
                FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 16, 0, 8),
                FontFamily = new FontFamily("Microsoft YaHei")
            };
        }

        private TextBlock Note(string s)
        {
            return new TextBlock
            {
                Text = s, Foreground = new SolidColorBrush(MainWindow.C_MUTED), FontSize = 10.5,
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 0),
                FontFamily = new FontFamily("Microsoft YaHei")
            };
        }

        private void Build()
        {
            var card = new Border
            {
                Margin = new Thickness(14),
                CornerRadius = new CornerRadius(18),
                Background = new SolidColorBrush(MainWindow.C_BG),
                BorderBrush = new SolidColorBrush(Color.FromArgb(45, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                Effect = new DropShadowEffect { BlurRadius = 26, ShadowDepth = 0, Opacity = 0.5, Color = Colors.Black }
            };
            var sp = new StackPanel { Margin = new Thickness(22, 14, 22, 18) };

            var head = new Grid();
            var title = new TextBlock
            {
                Text = "设置", FontSize = 16, FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(MainWindow.C_TEXT), FontFamily = new FontFamily("Microsoft YaHei")
            };
            var close = new TextBlock
            {
                Text = "✕", FontSize = 13, Foreground = new SolidColorBrush(MainWindow.C_MUTED),
                Cursor = Cursors.Hand, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 3, 0, 0)
            };
            close.MouseLeftButtonUp += delegate { Close(); };
            head.Children.Add(title);
            head.Children.Add(close);
            sp.Children.Add(head);

            // ---- 主题 ----
            sp.Children.Add(Head("配色主题"));
            var wp = new WrapPanel();
            foreach (var th in Themes.All)
            {
                Theme t = th;
                var cell = new StackPanel { Width = 62 };
                var dot = new Border
                {
                    Width = 34, Height = 34, CornerRadius = new CornerRadius(17),
                    HorizontalAlignment = HorizontalAlignment.Center
                };
                if (t.Rgb)
                {
                    var lg = new LinearGradientBrush();
                    lg.StartPoint = new System.Windows.Point(0, 0);
                    lg.EndPoint = new System.Windows.Point(1, 1);
                    for (int i = 0; i <= 6; i++)
                    {
                        SD.Color hc = Art.Hsv(i * 60, 0.75, 0.95);
                        lg.GradientStops.Add(new GradientStop(Color.FromRgb(hc.R, hc.G, hc.B), i / 6.0));
                    }
                    dot.Background = lg;
                }
                else dot.Background = new SolidColorBrush(Color.FromRgb(t.Accent.R, t.Accent.G, t.Accent.B));
                var name = new TextBlock
                {
                    Text = t.Name, FontSize = 10, Foreground = new SolidColorBrush(MainWindow.C_MUTED),
                    HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 5, 0, 0),
                    FontFamily = new FontFamily("Microsoft YaHei")
                };
                cell.Children.Add(dot);
                cell.Children.Add(name);
                var wrap = new Border
                {
                    Child = cell, Padding = new Thickness(3, 6, 3, 6), CornerRadius = new CornerRadius(10),
                    Background = Brushes.Transparent, BorderThickness = new Thickness(1), BorderBrush = Brushes.Transparent,
                    Cursor = Cursors.Hand, Tag = t.Id, Margin = new Thickness(0, 0, 2, 4)
                };
                wrap.MouseLeftButtonUp += delegate { _m.SetTheme(t.Id); UpdateSel(); };
                wp.Children.Add(wrap);
                _themeChips.Add(wrap);
            }
            sp.Children.Add(wp);

            // ---- 在线皮肤 ----
            sp.Children.Add(Head("在线皮肤 · GitHub"));
            var skinBar = new Grid { Margin = new Thickness(0, 0, 0, 9) };
            skinBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            skinBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _skinLabel = new TextBlock
            {
                Text = "", FontSize = 11, Foreground = new SolidColorBrush(MainWindow.C_MUTED),
                VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis,
                FontFamily = new FontFamily("Microsoft YaHei")
            };
            _skinOff = new Border
            {
                CornerRadius = new CornerRadius(9), Padding = new Thickness(11, 5, 11, 5),
                BorderThickness = new Thickness(1), Cursor = Cursors.Hand,
                Background = new SolidColorBrush(MainWindow.C_CARD), BorderBrush = new SolidColorBrush(MainWindow.C_LINE),
                Child = new TextBlock
                {
                    Text = "回到柒嘿", FontSize = 10.5, Foreground = new SolidColorBrush(MainWindow.C_TEXT),
                    FontFamily = new FontFamily("Microsoft YaHei")
                }
            };
            _skinOff.MouseLeftButtonUp += delegate
            {
                Packs.Clear();
                _m.ApplyExternal("柒嘿默认");
                UpdateSkinSel();
            };
            skinBar.Children.Add(_skinLabel);
            Grid.SetColumn(_skinOff, 1);
            skinBar.Children.Add(_skinOff);
            sp.Children.Add(skinBar);

            // 两列等宽铺满，卡片宽度跟着面板走，不会因为差几像素掉成一列
            var skWrap = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2, Margin = new Thickness(0, 0, 0, 4) };
            foreach (var pkItem in Packs.All)
            {
                Packs.Pack pk = pkItem;
                var cell = new StackPanel { Margin = new Thickness(0, 0, 9, 9) };

                var frame = new Border
                {
                    Height = 134, CornerRadius = new CornerRadius(15), HorizontalAlignment = HorizontalAlignment.Stretch,
                    Background = new SolidColorBrush(MainWindow.C_CARD),
                    BorderBrush = new SolidColorBrush(MainWindow.C_LINE), BorderThickness = new Thickness(1),
                    ClipToBounds = true, Cursor = Cursors.Hand, Tag = pk.Id
                };

                var grid = new Grid();

                // 上半：缩略图 / 占位
                var img = new Border { Height = 102, VerticalAlignment = VerticalAlignment.Top, Tag = "img" };
                string cache = Packs.ThumbFile(pk.Id);
                bool hasThumb = File.Exists(cache);
                if (hasThumb)
                {
                    try
                    {
                        var bi = new BitmapImage();
                        bi.BeginInit();
                        bi.StreamSource = new MemoryStream(File.ReadAllBytes(cache));
                        bi.CacheOption = BitmapCacheOption.OnLoad;
                        bi.DecodePixelWidth = 360;
                        bi.EndInit();
                        bi.Freeze();
                        img.Background = new ImageBrush(bi) { Stretch = Stretch.UniformToFill, AlignmentY = AlignmentY.Top };
                        frame.BorderBrush = new SolidColorBrush(Color.FromArgb(56, 255, 255, 255));
                    }
                    catch { hasThumb = false; }
                }
                if (!hasThumb)
                {
                    // 未下载：深灰渐变 + 主色光晕 + 箭头剪影，像一张预告片
                    SD.Color tc = Art.Hex(pk.Tint);
                    var tint = Color.FromRgb(tc.R, tc.G, tc.B);
                    var ph = new Grid();
                    var stops = new GradientStopCollection();
                    stops.Add(new GradientStop(Color.FromRgb(0x3C, 0x3F, 0x49), 0));
                    stops.Add(new GradientStop(Color.FromRgb(0x14, 0x15, 0x1A), 1));
                    ph.Children.Add(new Border
                    {
                        Background = new LinearGradientBrush(stops, new Point(0, 0), new Point(0.7, 1))
                    });
                    var glow = new RadialGradientBrush();
                    glow.Center = new Point(0.16, 0.04);
                    glow.GradientOrigin = new Point(0.16, 0.04);
                    glow.RadiusX = 0.85;
                    glow.RadiusY = 1.3;
                    glow.GradientStops.Add(new GradientStop(Color.FromArgb(165, tint.R, tint.G, tint.B), 0));
                    glow.GradientStops.Add(new GradientStop(Color.FromArgb(0, tint.R, tint.G, tint.B), 1));
                    ph.Children.Add(new Border { Background = glow });
                    var arrow = new System.Windows.Shapes.Path
                    {
                        Data = Geometry.Parse("M2,2 L2,20 L7,15.5 L11,23 L14,21.5 L10,14 L16,14 Z"),
                        Fill = new SolidColorBrush(Color.FromArgb(200, 255, 255, 255)),
                        Stretch = Stretch.Uniform
                    };
                    var vp = new Viewbox
                    {
                        Width = 34, Height = 34,
                        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
                    };
                    vp.Child = arrow;
                    ph.Children.Add(vp);
                    img.Child = ph;
                }
                grid.Children.Add(img);

                // 下半：名字条
                var bar = new Border
                {
                    Height = 32, VerticalAlignment = VerticalAlignment.Bottom,
                    Background = new SolidColorBrush(Color.FromArgb(240, 11, 12, 16))
                };
                var bp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                bp.Children.Add(new TextBlock
                {
                    Text = pk.Name, FontSize = 11.5, FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Center,
                    Foreground = new SolidColorBrush(MainWindow.C_TEXT), TextTrimming = TextTrimming.CharacterEllipsis,
                    FontFamily = new FontFamily("Microsoft YaHei")
                });
                bp.Children.Add(new TextBlock
                {
                    Text = "点我预览",
                    FontSize = 9, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 1, 0, 0),
                    Foreground = new SolidColorBrush(MainWindow.C_MUTED),
                    FontFamily = new FontFamily("Microsoft YaHei")
                });
                bar.Child = bp;
                grid.Children.Add(bar);

                // 下载进度
                var pct = new TextBlock
                {
                    Text = "", FontSize = 13, FontWeight = FontWeights.Bold,
                    Foreground = new SolidColorBrush(Color.FromRgb(0xEC, 0xED, 0xF1)),
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                    Visibility = Visibility.Collapsed, FontFamily = new FontFamily("Microsoft YaHei")
                };
                grid.Children.Add(pct);

                // 使用中标记
                var dot = new Border
                {
                    Width = 17, Height = 17, CornerRadius = new CornerRadius(9),
                    Background = new SolidColorBrush(MainWindow.C_ACCENT),
                    HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(0, 7, 7, 0), Tag = "dot", Visibility = Visibility.Collapsed,
                    Child = new TextBlock
                    {
                        Text = "✓", FontSize = 9, FontWeight = FontWeights.Bold,
                        Foreground = new SolidColorBrush(Color.FromRgb(0x10, 0x11, 0x15)),
                        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
                    }
                };
                grid.Children.Add(dot);

                frame.Child = grid;
                frame.MouseLeftButtonUp += delegate { StartPreview(pk, frame, pct); };
                frame.MouseEnter += delegate
                {
                    if (!(Packs.Active && pk.Id == Packs.ActiveId))
                        frame.BorderBrush = new SolidColorBrush(Color.FromArgb(110, 255, 255, 255));
                };
                frame.MouseLeave += delegate
                {
                    bool on = Packs.Active && pk.Id == Packs.ActiveId;
                    frame.BorderBrush = new SolidColorBrush(on ? MainWindow.C_ACCENT : MainWindow.C_LINE);
                };

                cell.Children.Add(frame);
                skWrap.Children.Add(cell);
                _skinChips.Add(frame);
            }
            sp.Children.Add(skWrap);
            sp.Children.Add(Note("点卡片先看预览, 确认了才换上。每套约 100~300KB, 下过一次就留在本地。"));

            // ---- 特效样式 ----
            sp.Children.Add(Head("点击特效样式"));
            var swp = new WrapPanel();
            for (int i = 0; i < 4; i++)
            {
                int idx = i;
                var b = new Border
                {
                    Width = 84, Height = 46, CornerRadius = new CornerRadius(10), Margin = new Thickness(0, 0, 5, 6),
                    Background = new SolidColorBrush(MainWindow.C_CARD),
                    BorderBrush = new SolidColorBrush(MainWindow.C_LINE), BorderThickness = new Thickness(1),
                    Cursor = Cursors.Hand, Tag = i,
                    Child = new TextBlock
                    {
                        Text = StyleNames[i], FontSize = 11.5, Foreground = new SolidColorBrush(MainWindow.C_TEXT),
                        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                        FontFamily = new FontFamily("Microsoft YaHei")
                    }
                };
                b.MouseLeftButtonUp += delegate { _m.SetFxStyle(idx); UpdateSel(); };
                swp.Children.Add(b);
                _styleChips.Add(b);
            }
            sp.Children.Add(swp);

            // ---- 特效颜色 ----
            sp.Children.Add(Head("点击特效颜色"));
            var twp = new WrapPanel();
            for (int i = 0; i < TintPresets.Length; i++)
            {
                string hex = TintPresets[i];
                var b = new Border
                {
                    Width = 26, Height = 26, CornerRadius = new CornerRadius(13), Margin = new Thickness(0, 0, 8, 6),
                    BorderThickness = new Thickness(2), BorderBrush = Brushes.Transparent, Cursor = Cursors.Hand, Tag = hex
                };
                if (hex.Length == 0)
                {
                    b.Background = new SolidColorBrush(MainWindow.C_CARD);
                    b.Child = new TextBlock
                    {
                        Text = "自", FontSize = 10, Foreground = new SolidColorBrush(MainWindow.C_MUTED),
                        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                        FontFamily = new FontFamily("Microsoft YaHei")
                    };
                    b.ToolTip = "跟随主题";
                }
                else
                {
                    var c = Art.Hex(hex);
                    b.Background = new SolidColorBrush(Color.FromRgb(c.R, c.G, c.B));
                }
                b.MouseLeftButtonUp += delegate { _m.SetFxTintHex(hex); UpdateSel(); };
                twp.Children.Add(b);
                _tintChips.Add(b);
            }
            sp.Children.Add(twp);
            sp.Children.Add(Note("第一个「自」表示跟随主题色, 其余为固定颜色。"));

            // ---- 开机自启 ----
            sp.Children.Add(Head("开机自启"));
            var autoRow = new Grid { Margin = new Thickness(0, 0, 0, 2) };
            autoRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            autoRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            autoRow.Children.Add(Note("开机后自动启动, 并缩到托盘, 点击特效保持生效。"));
            _autoChip = new Border
            {
                CornerRadius = new CornerRadius(9), Padding = new Thickness(12, 6, 12, 6),
                BorderThickness = new Thickness(1), Cursor = Cursors.Hand,
                Background = new SolidColorBrush(MainWindow.C_CARD), BorderBrush = new SolidColorBrush(MainWindow.C_LINE),
                VerticalAlignment = VerticalAlignment.Center
            };
            _autoLabel = new TextBlock
            {
                Text = "关", FontSize = 11, Foreground = new SolidColorBrush(MainWindow.C_MUTED),
                FontFamily = new FontFamily("Microsoft YaHei")
            };
            _autoChip.Child = _autoLabel;
            _autoChip.MouseLeftButtonUp += delegate
            {
                bool on = !AutoStart.IsOn();
                AutoStart.Set(on);
                UpdateAuto();
            };
            Grid.SetColumn(_autoChip, 1);
            autoRow.Children.Add(_autoChip);
            sp.Children.Add(autoRow);

            // ---- 更新 ----
            sp.Children.Add(Head("版本与更新"));
            var updRow = new Grid();
            updRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            updRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var ver = new TextBlock
            {
                Text = "当前版本 v" + Updater.AppVer, FontSize = 11, Foreground = new SolidColorBrush(MainWindow.C_MUTED),
                VerticalAlignment = VerticalAlignment.Center, FontFamily = new FontFamily("Microsoft YaHei")
            };
            updRow.Children.Add(ver);
            var btnCheck = new Border
            {
                CornerRadius = new CornerRadius(9), Padding = new Thickness(12, 6, 12, 6),
                Background = new SolidColorBrush(MainWindow.C_CARD), BorderBrush = new SolidColorBrush(MainWindow.C_LINE),
                BorderThickness = new Thickness(1), Cursor = Cursors.Hand,
                Child = new TextBlock
                {
                    Text = "检查更新", FontSize = 11, Foreground = new SolidColorBrush(MainWindow.C_TEXT),
                    FontFamily = new FontFamily("Microsoft YaHei")
                }
            };
            btnCheck.MouseLeftButtonUp += delegate { CheckNow(); };
            Grid.SetColumn(btnCheck, 1);
            updRow.Children.Add(btnCheck);
            sp.Children.Add(updRow);

            _updStatus = new TextBlock
            {
                Text = "自动检查已开启, 也可手动点上面的按钮。", FontSize = 10.5,
                Foreground = new SolidColorBrush(MainWindow.C_MUTED), Margin = new Thickness(0, 8, 0, 0),
                TextWrapping = TextWrapping.Wrap, FontFamily = new FontFamily("Microsoft YaHei")
            };
            sp.Children.Add(_updStatus);

            _updGo = new Border
            {
                CornerRadius = new CornerRadius(9), Padding = new Thickness(14, 8, 14, 8), Margin = new Thickness(0, 10, 0, 0),
                Background = new SolidColorBrush(MainWindow.C_ACCENT), Cursor = Cursors.Hand,
                Visibility = Visibility.Collapsed, HorizontalAlignment = HorizontalAlignment.Left,
                Child = new TextBlock
                {
                    Text = "立即更新并重启", FontSize = 11.5, Foreground = new SolidColorBrush(Color.FromRgb(0x15, 0x16, 0x1A)),
                    FontWeight = FontWeights.SemiBold, FontFamily = new FontFamily("Microsoft YaHei")
                }
            };
            _updGo.MouseLeftButtonUp += delegate
            {
                if (_pending == null) return;
                _updGo.IsEnabled = false;
                _updStatus.Text = "正在下载更新包, 完成后会自动重启...";
                try { Updater.Apply(_pending); }
                catch (Exception ex) { _updStatus.Text = "更新失败: " + ex.Message; }
            };
            sp.Children.Add(_updGo);

            var allScroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Padding = new Thickness(0)
            };
            allScroll.Content = sp;
            card.Child = allScroll;
            Content = card;
            UpdateSel();
            UpdateAuto();
            UpdateSkinSel();
        }

        private void UpdateSel()
        {
            string cur = _m.CurTheme.Id;
            foreach (var b in _themeChips)
            {
                bool on = (string)b.Tag == cur;
                b.BorderBrush = new SolidColorBrush(on ? MainWindow.C_ACCENT : Colors.Transparent);
                b.Background = new SolidColorBrush(on ? Color.FromArgb(24, 212, 240, 68) : Colors.Transparent);
            }
            foreach (var b in _styleChips)
            {
                bool on = (int)b.Tag == _m.CurFxStyle;
                b.BorderBrush = new SolidColorBrush(on ? MainWindow.C_ACCENT : MainWindow.C_LINE);
                b.Background = new SolidColorBrush(on ? Color.FromArgb(24, 212, 240, 68) : MainWindow.C_CARD);
            }
            foreach (var b in _tintChips)
            {
                bool on = (string)b.Tag == (_m.CurFxTintHex ?? "");
                b.BorderBrush = new SolidColorBrush(on ? Colors.White : Colors.Transparent);
            }
        }

        private void StartPreview(Packs.Pack pk, Border frame, TextBlock pct)
        {
            if (_busy) return;
            _busy = true;
            pct.Text = "连接中";
            pct.FontSize = 11;
            pct.Visibility = Visibility.Visible;
            var th = new Thread(delegate()
            {
                Packs.Fetched f = Packs.Fetch(pk.Id, delegate(int p)
                {
                    Dispatcher.BeginInvoke(new Action(delegate() { pct.Text = p + "%"; pct.FontSize = 13; }));
                });
                Dispatcher.BeginInvoke(new Action(delegate()
                {
                    _busy = false;
                    pct.Visibility = Visibility.Collapsed;
                    try
                    {
                        if (f.Err != null) { _m.SetStatus("下载失败: " + f.Err, true); return; }
                        var w = new SkinPreviewWindow(pk, f);
                        w.Owner = this;
                        bool? ok = w.ShowDialog();
                        if (ok == true)
                        {
                            Packs.BuildThumb(f.Id);
                            Packs.Commit(f);
                            _m.ApplyExternal(f.Name);
                            ReloadThumb(pk.Id);
                            UpdateSkinSel();
                        }
                        else
                        {
                            try { if (f.Dir != null) Directory.Delete(f.Dir, true); } catch { }
                        }
                    }
                    catch (Exception ex)
                    {
                        _m.SetStatus("预览出错: " + ex.Message, true);
                    }
                }));
            });
            th.IsBackground = true;
            th.Start();
        }

        private void ReloadThumb(string id)
        {
            try
            {
                string cache = Packs.ThumbFile(id);
                if (!File.Exists(cache)) return;
                foreach (var b in _skinChips)
                {
                    if ((b.Tag as string) != id) continue;
                    var g = b.Child as Grid;
                    if (g == null) continue;
                    Border im = null;
                    foreach (var c in g.Children)
                    {
                        var bd = c as Border;
                        if (bd != null && (bd.Tag as string) == "img") { im = bd; break; }
                    }
                    if (im == null) continue;
                    var bi = new BitmapImage();
                    bi.BeginInit();
                    bi.StreamSource = new MemoryStream(File.ReadAllBytes(cache));
                    bi.CacheOption = BitmapCacheOption.OnLoad;
                    bi.DecodePixelWidth = 360;
                    bi.EndInit();
                    bi.Freeze();
                    im.Background = new ImageBrush(bi) { Stretch = Stretch.UniformToFill, AlignmentY = AlignmentY.Top };
                    im.Child = null;
                    b.BorderBrush = new SolidColorBrush(Color.FromArgb(56, 255, 255, 255));
                    break;
                }
            }
            catch { }
        }

        private void UpdateSkinSel()
        {
            if (Packs.Active) _skinLabel.Text = "当前使用: " + Packs.ActiveName;
            else _skinLabel.Text = "当前使用: 柒嘿默认指针";
            _skinOff.Visibility = Packs.Active ? Visibility.Visible : Visibility.Collapsed;
            foreach (var b in _skinChips)
            {
                bool on = Packs.Active && (b.Tag as string) == Packs.ActiveId;
                b.BorderThickness = new Thickness(on ? 2 : 1);
                b.BorderBrush = new SolidColorBrush(on ? MainWindow.C_ACCENT : MainWindow.C_LINE);
                var g = b.Child as Grid;
                if (g == null) continue;
                foreach (var c in g.Children)
                {
                    var bd = c as Border;
                    if (bd != null && (bd.Tag as string) == "dot")
                        bd.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
                }
            }
        }

        private void UpdateAuto()
        {
            bool on = AutoStart.IsOn();
            _autoLabel.Text = on ? "开" : "关";
            _autoChip.BorderBrush = new SolidColorBrush(on ? MainWindow.C_ACCENT : MainWindow.C_LINE);
            _autoChip.Background = new SolidColorBrush(on ? Color.FromArgb(24, 212, 240, 68) : MainWindow.C_CARD);
            _autoLabel.Foreground = new SolidColorBrush(on ? MainWindow.C_ACCENT : MainWindow.C_MUTED);
        }

        private void CheckNow()
        {
            _updStatus.Text = "正在检查...";
            _updGo.Visibility = Visibility.Collapsed;
            Updater.Check(delegate (Updater.Info info, string err)
            {
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (err != null) { _updStatus.Text = "检查失败: " + err; return; }
                    if (info == null) { _updStatus.Text = "暂时拿不到更新信息, 稍后再试。"; return; }
                    if (Updater.Compare(info.Tag, Updater.AppVer) <= 0)
                    {
                        _updStatus.Text = "已是最新版本 (v" + Updater.AppVer + ")。";
                        return;
                    }
                    _pending = info;
                    _updStatus.Text = "发现新版本 v" + info.Tag + "\n" + (info.Notes == null ? "" : info.Notes);
                    _updGo.Visibility = Visibility.Visible;
                }));
            });
        }
    }


    internal static class Updater
    {
        public const string AppVer = "1.7.0";
        private const string Api = "https://api.github.com/repos/xiaowu-fox/qihei-cursor/releases/latest";

        internal class Info
        {
            public string Tag;
            public string Notes;
            public string Url;
            public long Size;
        }

        public static int Compare(string a, string b)
        {
            int[] x = Parse(a), y = Parse(b);
            int len = Math.Max(x.Length, y.Length);
            for (int i = 0; i < len; i++)
            {
                int xv = i < x.Length ? x[i] : 0;
                int yv = i < y.Length ? y[i] : 0;
                if (xv != yv) return xv > yv ? 1 : -1;
            }
            return 0;
        }

        private static int[] Parse(string s)
        {
            if (string.IsNullOrEmpty(s)) return new int[0];
            string t = s.Trim().TrimStart('v', 'V');
            var list = new List<int>();
            foreach (string seg in t.Split('.'))
            {
                int n = 0;
                string num = "";
                foreach (char ch in seg) { if (ch >= '0' && ch <= '9') num += ch; else break; }
                int.TryParse(num, out n);
                list.Add(n);
            }
            return list.ToArray();
        }

        private static string Unescape(string s)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] == '\\' && i + 1 < s.Length)
                {
                    char n = s[++i];
                    if (n == 'n') sb.Append('\n');
                    else if (n == 't') sb.Append('\t');
                    else if (n == 'r') sb.Append('\r');
                    else if (n == 'u' && i + 4 < s.Length)
                    {
                        sb.Append((char)Convert.ToInt32(s.Substring(i + 1, 4), 16));
                        i += 4;
                    }
                    else sb.Append(n);
                }
                else sb.Append(s[i]);
            }
            return sb.ToString();
        }

        public static void Check(Action<Info, string> done)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                Info info = null;
                string err = null;
                try
                {
                    try { System.Net.ServicePointManager.SecurityProtocol = (System.Net.SecurityProtocolType)3072; } catch { }
                    var req = (System.Net.HttpWebRequest)System.Net.WebRequest.Create(Api);
                    req.UserAgent = "QiheiCursor-Updater";
                    req.Timeout = 15000;
                    string json;
                    using (var resp = (System.Net.HttpWebResponse)req.GetResponse())
                    using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                        json = sr.ReadToEnd();
                    var mTag = System.Text.RegularExpressions.Regex.Match(json, "\"tag_name\"\\s*:\\s*\"([^\"]+)\"");
                    var mNotes = System.Text.RegularExpressions.Regex.Match(json, "\"body\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
                    var mUrl = System.Text.RegularExpressions.Regex.Match(json, "\"browser_download_url\"\\s*:\\s*\"([^\"]+\\.zip)\"");
                    if (mTag.Success)
                    {
                        info = new Info();
                        info.Tag = mTag.Groups[1].Value.TrimStart('v', 'V');
                        info.Notes = mNotes.Success ? Unescape(mNotes.Groups[1].Value) : "";
                        info.Url = mUrl.Success ? mUrl.Groups[1].Value : "";
                    }
                }
                catch (Exception ex) { err = ex.Message; }
                done(info, err);
            });
        }

        public static void Apply(Info info)
        {
            if (info == null || string.IsNullOrEmpty(info.Url)) throw new Exception("没有可下载的更新包");
            try { System.Net.ServicePointManager.SecurityProtocol = (System.Net.SecurityProtocolType)3072; } catch { }
            string tmp = Path.Combine(Path.GetTempPath(), "qihei_cursor_upd");
            if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
            Directory.CreateDirectory(tmp);
            string zip = Path.Combine(tmp, "new.zip");
            using (var wc = new System.Net.WebClient())
            {
                wc.Headers.Add("User-Agent", "QiheiCursor-Updater");
                wc.DownloadFile(info.Url, zip);
            }
            string appDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
            string exe = Path.Combine(appDir, "柒嘿指针.exe");
            string ps = Path.Combine(tmp, "apply.ps1");
            var sb = new StringBuilder();
            sb.AppendLine("$ErrorActionPreference='SilentlyContinue'");
            sb.AppendLine("$p = Get-Process -Id " + System.Diagnostics.Process.GetCurrentProcess().Id + " -ErrorAction SilentlyContinue");
            sb.AppendLine("if ($p) { try { $p.WaitForExit(20000) } catch {} }");
            sb.AppendLine("Start-Sleep -Milliseconds 900");
            sb.AppendLine("Expand-Archive -LiteralPath '" + zip + "' -DestinationPath '" + tmp + "\\x' -Force");
            sb.AppendLine("Get-ChildItem '" + tmp + "\\x' -Force | Copy-Item -Destination '" + appDir + "' -Recurse -Force");
            sb.AppendLine("Start-Process '" + exe + "'");
            File.WriteAllText(ps, sb.ToString(), new UTF8Encoding(true));
            var psi = new System.Diagnostics.ProcessStartInfo("powershell.exe",
                "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + ps + "\"");
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            System.Diagnostics.Process.Start(psi);
            Application.Current.Shutdown();
        }
    }

}
