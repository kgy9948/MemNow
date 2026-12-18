// 1.1.0 에 더한 기능: 정리 기록 · 자동 정리 제외 앱 · 페이지 파일 정보 · 알림 영역 사용률 아이콘 · CSV 내보내기
// + 실험실(Labs): 유휴 정리 · 전체 화면 정리 · 누수 앱 자동 조치 · 가득 참 예측 (모두 기본 꺼짐, 설정 키 lab.<이름>)
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using NowKit;
using NowKit.UI;

namespace MemNow
{
    /// <summary>정리 기록 (수동 · 알림 영역 · 프리셋 · CLI · 실험 기능). data\history.tsv 에 최근 500개</summary>
    public static class History
    {
        public sealed class Entry { public DateTime Time; public string Source; public long Freed, After; public string Done; }
        static string PathOf => Path.Combine(Kit.DataDir, "history.tsv");
        static readonly object Lock = new object();
        public static event Action Added;
        public static int Version;

        public static void Add(string source, Mem.CleanResult r)
        {
            if (r == null || r.Done == null || r.Done.Length == 0) return;
            try
            {
                lock (Lock)
                {
                    Directory.CreateDirectory(Kit.DataDir);
                    string line = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss") + "\t" + (source ?? "").Replace('\t', ' ') + "\t" + r.Freed + "\t" + r.After + "\t" + string.Join(" · ", r.Done);
                    File.AppendAllText(PathOf, line + Environment.NewLine, Encoding.UTF8);
                    var all = File.ReadAllLines(PathOf, Encoding.UTF8);
                    if (all.Length > 600) File.WriteAllLines(PathOf, all.Skip(all.Length - 500), Encoding.UTF8);
                }
            }
            catch (Exception ex) { Kit.Log("정리 기록 저장 실패: " + ex.Message); }
            System.Threading.Interlocked.Increment(ref Version);
            Added?.Invoke();
        }

        /// <summary>최근 것부터</summary>
        public static List<Entry> Read(int n = 500)
        {
            var res = new List<Entry>();
            try
            {
                string[] lines;
                lock (Lock) lines = File.Exists(PathOf) ? File.ReadAllLines(PathOf, Encoding.UTF8) : new string[0];
                for (int i = lines.Length - 1; i >= 0 && res.Count < n; i--)
                {
                    var c = lines[i].Split('\t');
                    if (c.Length < 5 || !DateTime.TryParse(c[0], System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var t)) continue;
                    long.TryParse(c[2], out var freed); long.TryParse(c[3], out var after);
                    res.Add(new Entry { Time = t, Source = c[1], Freed = freed, After = after, Done = c[4] });
                }
            }
            catch { }
            return res;
        }

        public static void Clear() { try { lock (Lock) if (File.Exists(PathOf)) File.Delete(PathOf); } catch { } System.Threading.Interlocked.Increment(ref Version); Added?.Invoke(); }

        /// <summary>정리 방식 이름(한국어 그대로 저장) → 화면 글자</summary>
        public static string DoneText(string done) => string.Join(" · ", done.Split(new[] { " · " }, StringSplitOptions.RemoveEmptyEntries).Select(I18n.T));
    }

    /// <summary>자동 정리 제외 앱: 프리셋(효율 · 극한)과 실험 기능이 작업 집합을 비우거나 우선순위를 낮추지 않음</summary>
    public static class Exclusions
    {
        public static List<string> List
        {
            get => Kit.Get("preset.exclude", "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries).Select(Norm).Where(x => x != "").Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            set => Kit.Set("preset.exclude", string.Join(";", value.Select(Norm).Where(x => x != "").Distinct(StringComparer.OrdinalIgnoreCase)));
        }
        public static string Norm(string s) { s = (s ?? "").Trim().Trim('"'); s = Path.GetFileName(s); return s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? s.Substring(0, s.Length - 4) : s; }
        public static bool Add(string name) { var n = Norm(name); if (n == "") return false; var l = List; if (l.Any(x => string.Equals(x, n, StringComparison.OrdinalIgnoreCase))) return false; l.Add(n); List = l; return true; }
        public static bool Remove(string name) { var n = Norm(name); var l = List; int c = l.RemoveAll(x => string.Equals(x, n, StringComparison.OrdinalIgnoreCase)); if (c > 0) List = l; return c > 0; }
        /// <summary>표본마다 여러 번 불리므로 표본 하나 동안 쓰는 집합</summary>
        public static HashSet<string> Set() => new HashSet<string>(List, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>페이지 파일 (가상 메모리) — NtQuerySystemInformation(SystemPageFileInformation), 관리자 권한 필요 없음</summary>
    public static class PageFiles
    {
        public sealed class Info { public string Path; public long Size, InUse, Peak; }
        [DllImport("ntdll.dll")] static extern int NtQuerySystemInformation(int cls, IntPtr buf, int len, out int ret);

        public static List<Info> Read()
        {
            var res = new List<Info>();
            int size = 4096; IntPtr buf = IntPtr.Zero;
            try
            {
                for (int tries = 0; tries < 5; tries++)
                {
                    buf = Marshal.AllocHGlobal(size);
                    int st = NtQuerySystemInformation(18, buf, size, out int need);
                    if (st == 0) break;
                    Marshal.FreeHGlobal(buf); buf = IntPtr.Zero;
                    if ((uint)st != 0xC0000004 /*INFO_LENGTH_MISMATCH*/) return res;
                    size = Math.Max(size * 2, need + 256);
                }
                if (buf == IntPtr.Zero) return res;
                long ps = Mem.PageSize;
                int bufOff = 16 + IntPtr.Size;   // UNICODE_STRING.Buffer (x64: 24, x86: 20)
                int off = 0;
                for (int guard = 0; guard < 64; guard++)
                {
                    IntPtr e = buf + off;
                    int next = Marshal.ReadInt32(e, 0);
                    long total = (uint)Marshal.ReadInt32(e, 4), used = (uint)Marshal.ReadInt32(e, 8), peak = (uint)Marshal.ReadInt32(e, 12);
                    int nlen = Marshal.ReadInt16(e, 16) & 0xFFFF; IntPtr nb = Marshal.ReadIntPtr(e, bufOff);
                    string name = nb != IntPtr.Zero && nlen > 0 ? Marshal.PtrToStringUni(nb, nlen / 2) : "";
                    if (name.StartsWith(@"\??\")) name = name.Substring(4);
                    if (total > 0 || name != "") res.Add(new Info { Path = name, Size = total * ps, InUse = used * ps, Peak = peak * ps });
                    if (next == 0) break;
                    off += next;
                }
            }
            catch (Exception ex) { Kit.Log("페이지 파일 읽기 실패: " + ex.Message); }
            finally { if (buf != IntPtr.Zero) Marshal.FreeHGlobal(buf); }
            return res;
        }
    }

    /// <summary>프로세스 목록 CSV (Excel 에서 바로 열리게 UTF-8 BOM)</summary>
    public static class Export
    {
        static string Q(string s) => s == null ? "" : s.IndexOfAny(new[] { ',', '"', '\n', '\r' }) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
        public static int Csv(string file, List<PInfo> ps)
        {
            var sb = new StringBuilder();
            sb.AppendLine("name,pid,parent,private_bytes,commit_bytes,working_set_bytes,peak_working_set_bytes,threads,handles,session,started,path");
            foreach (var p in ps.OrderByDescending(x => x.PrivateWs))
                sb.AppendLine(string.Join(",", Q(p.Name), p.Pid, p.Parent, p.PrivateWs, p.Commit, p.WorkingSet, p.PeakWorkingSet, p.Threads, p.Handles, p.Session,
                    p.Started > DateTime.MinValue ? p.Started.ToString("yyyy-MM-dd HH:mm:ss") : "", Q(p.Path)));
            File.WriteAllText(file, sb.ToString(), new UTF8Encoding(true));
            return ps.Count;
        }
    }

    /// <summary>알림 영역 아이콘에 그릴 사용률 숫자</summary>
    public static class TrayGlyph
    {
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
        static IntPtr _last;
        /// <summary>새 아이콘을 만들고 이전 것은 지움 (GDI 핸들 누수 방지). 받은 아이콘을 NotifyIcon 에 넣은 뒤 다음 호출에서 지워진다</summary>
        public static Icon Make(int pct, Color brand)
        {
            int sz = Math.Max(16, System.Windows.Forms.SystemInformation.SmallIconSize.Width);
            pct = Math.Max(0, Math.Min(100, pct));
            Color bg = pct >= 90 ? Color.FromArgb(0xD9, 0x3B, 0x3B) : pct >= 80 ? Color.FromArgb(0xE0, 0x8A, 0x1E) : brand;
            using (var bmp = new Bitmap(sz, sz))
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    g.Clear(Color.Transparent);
                    using (var p = Theme.RoundRect(new Rectangle(0, 0, sz - 1, sz - 1), Math.Max(2, sz / 5)))
                    using (var b = new SolidBrush(bg)) g.FillPath(b, p);
                    string s = pct >= 100 ? "!!" : pct.ToString();
                    float fs = sz * (s.Length >= 2 ? 0.58f : 0.7f);
                    using (var f = new Font("Segoe UI", fs, FontStyle.Bold, GraphicsUnit.Pixel))
                    using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                        g.DrawString(s, f, Brushes.White, new RectangleF(-1, 0, sz + 2, sz + 1), sf);
                }
                var h = bmp.GetHicon();
                var ic = Icon.FromHandle(h);
                if (_last != IntPtr.Zero) DestroyIcon(_last);
                _last = h;
                return ic;
            }
        }
    }

    /// <summary>실험실 (Labs). 모두 기본 꺼짐 — 꺼져 있으면 Tick 이 아무것도 하지 않음</summary>
    public static class Labs
    {
        public const string IdleClean = "lab.idleclean", GameClean = "lab.gameclean", LeakGuard = "lab.leakguard", Forecast = "lab.forecast";
        public static bool On(string key) => Kit.GetBool(key, false);
        public static void Set(string key, bool on) { Kit.Set(key, on); Kit.Log("실험 기능 " + key + " = " + on); }
        /// <summary>알림으로 보낼 글 (MainForm 이 경고와 같은 방식으로 보여 줌)</summary>
        public static event Action<string> Notice;
        public static void Raise(string msg) => Notice?.Invoke(msg);
        /// <summary>지금 전체 화면 앱(게임 등)이 앞에 있음 — GameClean 이 켜져 있을 때만 판단</summary>
        public static volatile bool FullscreenActive;

        [StructLayout(LayoutKind.Sequential)] struct LASTINPUTINFO { public uint cbSize, dwTime; }
        [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUTINFO p);
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)] struct MONITORINFO { public int cbSize; public RECT Monitor, Work; public uint Flags; }
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
        [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr m, ref MONITORINFO mi);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder sb, int n);
        [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h, out int pid);
        [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] static extern IntPtr GetDesktopWindow();

        public static double IdleMinutes()
        {
            var li = new LASTINPUTINFO { cbSize = (uint)Marshal.SizeOf(typeof(LASTINPUTINFO)) };
            if (!GetLastInputInfo(ref li)) return 0;
            return unchecked((uint)Environment.TickCount - li.dwTime) / 60000.0;
        }

        /// <summary>앞 창이 모니터를 꽉 채우면 그 PID (바탕 화면 · 작업 표시줄 · 자기 자신은 제외)</summary>
        public static int FullscreenPid()
        {
            var h = GetForegroundWindow();
            if (h == IntPtr.Zero || h == GetShellWindow() || h == GetDesktopWindow()) return 0;
            var sb = new StringBuilder(64); GetClassName(h, sb, 64);
            string cls = sb.ToString();
            if (cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd" || cls == "Windows.UI.Core.CoreWindow") return 0;
            if (!GetWindowRect(h, out var r)) return 0;
            var mi = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
            if (!GetMonitorInfo(MonitorFromWindow(h, 2), ref mi)) return 0;
            if (r.L > mi.Monitor.L || r.T > mi.Monitor.T || r.R < mi.Monitor.R || r.B < mi.Monitor.B) return 0;
            GetWindowThreadProcessId(h, out int pid);
            return pid == Process.GetCurrentProcess().Id ? 0 : pid;
        }

        static bool _idleDone;
        static string _lastFull = "";
        static DateTime _lastFullClean = DateTime.MinValue, _lastLeakCheck = DateTime.MinValue;
        static readonly HashSet<string> _guarded = new HashSet<string>();

        /// <summary>표본마다 불림 (백그라운드 스레드)</summary>
        public static void Tick(MemStatus st, List<PInfo> ps)
        {
            if (Procs.DryRun) return;
            // 🧪 유휴 정리: 5분 넘게 입력이 없으면 한 번 (다시 쓰기 시작하면 다음 유휴 때 또)
            if (On(IdleClean) && Kit.IsAdmin)
            {
                double idle = IdleMinutes();
                if (idle < 1) _idleDone = false;
                else if (idle >= 5 && !_idleDone)
                {
                    _idleDone = true;
                    var r = Mem.Clean(false, true, true, false, true, false, "🧪 유휴 정리");
                    Kit.Log("유휴 정리 " + Kit.Size(r.Freed));
                }
            }
            // 🧪 전체 화면 정리: 게임 등 전체 화면 앱이 새로 앞에 오면 대기 메모리를 비우고 그 앱의 메모리 우선순위를 보통으로
            if (On(GameClean))
            {
                int fp = FullscreenPid();
                FullscreenActive = fp > 0;
                if (fp > 0 && Kit.IsAdmin)
                {
                    var p = ps.FirstOrDefault(x => x.Pid == fp);
                    string key = fp + "@" + (p?.Started.Ticks ?? 0);
                    if (key != _lastFull && (DateTime.Now - _lastFullClean).TotalMinutes >= 5)
                    {
                        _lastFull = key; _lastFullClean = DateTime.Now;
                        Procs.SetPriority(fp, 5);
                        var r = Mem.Clean(false, false, true, false, false, false, "🧪 전체 화면 정리");
                        Kit.Log("전체 화면 정리 (" + (p?.Name ?? fp.ToString()) + ") " + Kit.Size(r.Freed));
                    }
                }
            }
            else FullscreenActive = false;
            // 🧪 누수 앱 자동 조치: 확신도 90% 이상 · 분당 5 MB 이상 느는 앱의 작업 집합을 비우고 메모리 우선순위를 낮춤 (앱마다 한 번)
            if (On(LeakGuard) && Kit.IsAdmin && (DateTime.Now - _lastLeakCheck).TotalSeconds >= 30)
            {
                _lastLeakCheck = DateTime.Now;
                var ex = Exclusions.Set(); int fg = Procs.ForegroundPid();
                foreach (var l in Procs.Leaks().Where(l => l.R2 >= 0.9 && l.MbPerMin >= 5))
                {
                    if (l.Pid == fg || ex.Contains(l.Name)) continue;
                    var p = ps.FirstOrDefault(x => x.Pid == l.Pid);
                    string key = l.Pid + "@" + (p?.Started.Ticks ?? 0);
                    lock (_guarded) { if (_guarded.Contains(key)) continue; _guarded.Add(key); }
                    bool t = Procs.Trim(l.Pid), pr = Procs.SetPriority(l.Pid, 1);
                    Kit.Log("누수 앱 자동 조치 " + l.Name + " (" + l.Pid + ") trim=" + t + " prio=" + pr);
                    if (t || pr) Notice?.Invoke(I18n.F("🧪 누수 의심 앱 {0} ({1} MB/분) 의 작업 집합을 비우고 메모리 우선순위를 낮췄습니다.", l.Name, l.MbPerMin.ToString("0.0")));
                }
            }
        }

        /// <summary>🧪 가득 참 예측: 최근 5분 추세로 RAM · 커밋이 가득 찰 때까지 남은 분. 늘지 않으면 -1, 기록이 모자라면 -2</summary>
        public static (double ramMin, double commitMin) Predict(MemStatus st)
        {
            List<(DateTime t, long used, long commit)> h;
            lock (Procs.SysHist) h = Procs.SysHist.Where(x => (DateTime.Now - x.t).TotalMinutes <= 5).ToList();
            if (h.Count < 20 || st == null) return (-2, -2);   // 아직 기록이 모자람
            double Slope(Func<(DateTime t, long used, long commit), double> f)
            {
                var t0 = h[0].t; double n = h.Count, sx = 0, sy = 0, sxx = 0, sxy = 0;
                foreach (var x in h) { double a = (x.t - t0).TotalMinutes, b = f(x); sx += a; sy += b; sxx += a * a; sxy += a * b; }
                double den = n * sxx - sx * sx; return den <= 0 ? 0 : (n * sxy - sx * sy) / den;   // 바이트/분
            }
            double su = Slope(x => x.used), sc = Slope(x => x.commit);
            double ram = su > (2L << 20) ? (st.Total - st.InUse) / su : -1;
            double com = sc > (2L << 20) && st.CommitLimit > 0 ? (st.CommitLimit - st.CommitTotal) / sc : -1;
            return (ram, com);
        }
    }
}
