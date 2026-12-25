// 프로세스 메모리: 한 번의 NtQuerySystemInformation 으로 모든 프로세스의 개인 작업 집합(작업 관리자 '메모리')
// · 커밋 · 작업 집합을 읽는다 (프로세스를 열지 않으므로 빠르고 권한 문제도 없음).
// + 기록(누수 감지) · 제한 규칙(작업 집합 상한 / 하드 상한 / 메모리 우선순위) · 프리셋 자동 정리.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using NowKit;

namespace MemNow
{
    public sealed class PInfo
    {
        public int Pid, Parent, Session, Threads, Handles;
        public string Name;
        public long PrivateWs, WorkingSet, Commit, PeakWorkingSet;
        /// <summary>켜진 뒤로 쓴 CPU 시간(100ns) · 읽고 쓴 바이트 (쉬고 있는지 볼 때)</summary>
        public long Cpu, Io;
        public DateTime Started;
        string _path; bool _pathTried;
        public string Path { get { if (!_pathTried) { _pathTried = true; _path = Procs.ImagePath(Pid); } return _path; } set { _pathTried = true; _path = value; } }
        // 표본마다 새로 만들어도 같은 프로세스면 같은 것으로 (목록에서 고른 줄이 풀리지 않게)
        public override bool Equals(object o) => o is PInfo p && p.Pid == Pid && p.Started == Started;
        public override int GetHashCode() => Pid;
    }

    public sealed class Leak { public int Pid; public string Name; public double MbPerMin; public long Start, Now; public double Minutes, R2; }

    public sealed class Rule
    {
        public string Exe;           // 실행 파일 이름 (예: chrome.exe)
        public string Mode = "ws";   // ws = 작업 집합 상한(부드럽게) · hard = 커밋 상한(넘으면 할당 실패) · low = 메모리 우선순위 낮춤
        public int Mb;
        public override string ToString() => Exe + "\t" + Mode + "\t" + Mb;
        public static Rule Parse(string l) { var c = l.Split('\t'); return c.Length >= 3 && int.TryParse(c[2], out var mb) ? new Rule { Exe = c[0], Mode = c[1], Mb = mb } : null; }
    }

    public static class Procs
    {
        [DllImport("ntdll.dll")] static extern int NtQuerySystemInformation(int cls, IntPtr buf, int len, out int ret);
        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder sb, ref int size);
        [DllImport("psapi.dll")] static extern bool EmptyWorkingSet(IntPtr h);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool SetProcessWorkingSetSizeEx(IntPtr h, IntPtr min, IntPtr max, int flags);
        [DllImport("kernel32.dll")] static extern bool SetProcessInformation(IntPtr h, int cls, ref MEMORY_PRIORITY_INFORMATION info, int size);
        [StructLayout(LayoutKind.Sequential)] struct MEMORY_PRIORITY_INFORMATION { public uint MemoryPriority; }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateJobObject(IntPtr sa, string name);
        [DllImport("kernel32.dll")] static extern bool SetInformationJobObject(IntPtr job, int cls, ref JOBOBJECT_EXTENDED_LIMIT_INFORMATION info, int len);
        [DllImport("kernel32.dll")] static extern bool AssignProcessToJobObject(IntPtr job, IntPtr proc);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h, out int pid);
        [StructLayout(LayoutKind.Sequential)]
        struct JOBOBJECT_BASIC_LIMIT_INFORMATION { public long PerProcessUserTimeLimit, PerJobUserTimeLimit; public uint LimitFlags; public UIntPtr MinimumWorkingSetSize, MaximumWorkingSetSize; public uint ActiveProcessLimit; public UIntPtr Affinity; public uint PriorityClass, SchedulingClass; }
        [StructLayout(LayoutKind.Sequential)] struct IO_COUNTERS { public ulong a, b, c, d, e, f; }
        [StructLayout(LayoutKind.Sequential)]
        struct JOBOBJECT_EXTENDED_LIMIT_INFORMATION { public JOBOBJECT_BASIC_LIMIT_INFORMATION Basic; public IO_COUNTERS Io; public UIntPtr ProcessMemoryLimit, JobMemoryLimit, PeakProcessMemoryUsed, PeakJobMemoryUsed; }

        const uint QUERY_LIMITED = 0x1000, SET_QUOTA = 0x0100, SET_INFO = 0x0200, TERMINATE = 0x0001;

        public static List<PInfo> Last;
        /// <summary>시연(스크린샷) 모드: 규칙 · 프리셋을 실제로 적용하지 않음</summary>
        public static bool DryRun;
        /// <summary>시험 · 스크린샷용 가짜 프로세스 목록 (null 이면 진짜)</summary>
        public static Func<List<PInfo>> Fake;
        static int _bufSize = 1 << 20;

        /// <summary>모든 프로세스 한 번에 (64비트 구조 기준, 32비트면 Process 클래스로)</summary>
        public static List<PInfo> Snapshot()
        {
            if (Fake != null) return Last = Fake();
            var list = new List<PInfo>();
            if (IntPtr.Size != 8) { foreach (var p in Process.GetProcesses()) try { list.Add(new PInfo { Pid = p.Id, Name = p.ProcessName, WorkingSet = p.WorkingSet64, PrivateWs = p.PrivateMemorySize64, Commit = p.PrivateMemorySize64 }); } catch { } return Last = list; }
            IntPtr buf = IntPtr.Zero;
            try
            {
                for (int tries = 0; tries < 6; tries++)
                {
                    buf = Marshal.AllocHGlobal(_bufSize);
                    int st = NtQuerySystemInformation(5, buf, _bufSize, out int need);
                    if (st == 0) break;
                    Marshal.FreeHGlobal(buf); buf = IntPtr.Zero;
                    _bufSize = Math.Max(_bufSize * 2, need + (1 << 16));
                }
                if (buf == IntPtr.Zero) return Last = list;
                int off = 0;
                while (true)
                {
                    IntPtr e = buf + off;
                    int next = Marshal.ReadInt32(e, 0);
                    var p = new PInfo
                    {
                        Threads = Marshal.ReadInt32(e, 4),
                        PrivateWs = Marshal.ReadInt64(e, 8),
                        Pid = (int)Marshal.ReadInt64(e, 80),
                        Parent = (int)Marshal.ReadInt64(e, 88),
                        Handles = Marshal.ReadInt32(e, 96),
                        Session = Marshal.ReadInt32(e, 100),
                        PeakWorkingSet = Marshal.ReadInt64(e, 136),
                        WorkingSet = Marshal.ReadInt64(e, 144),
                        Commit = Marshal.ReadInt64(e, 184),
                        Cpu = Marshal.ReadInt64(e, 40) + Marshal.ReadInt64(e, 48),
                        Io = Marshal.ReadInt64(e, 232) + Marshal.ReadInt64(e, 240) + Marshal.ReadInt64(e, 248),
                    };
                    long ct = Marshal.ReadInt64(e, 32);
                    try { p.Started = ct > 0 ? DateTime.FromFileTime(ct) : DateTime.MinValue; } catch { }
                    int nlen = Marshal.ReadInt16(e, 56) & 0xFFFF; IntPtr nbuf = Marshal.ReadIntPtr(e, 64);
                    p.Name = nbuf != IntPtr.Zero && nlen > 0 ? Marshal.PtrToStringUni(nbuf, nlen / 2) : p.Pid == 0 ? "System Idle Process" : "System";
                    if (p.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) p.Name = p.Name.Substring(0, p.Name.Length - 4);
                    if (p.Pid != 0) list.Add(p);
                    if (next == 0) break;
                    off += next;
                }
            }
            finally { if (buf != IntPtr.Zero) Marshal.FreeHGlobal(buf); }
            return Last = list;
        }

        public static string ImagePath(int pid)
        {
            if (Fake != null) return null;
            var h = OpenProcess(QUERY_LIMITED, false, pid);
            if (h == IntPtr.Zero) return null;
            try { var sb = new StringBuilder(1024); int n = sb.Capacity; return QueryFullProcessImageName(h, 0, sb, ref n) ? sb.ToString() : null; }
            finally { CloseHandle(h); }
        }

        public static int ForegroundPid() { GetWindowThreadProcessId(GetForegroundWindow(), out int pid); return pid; }

        /// <summary>작업 집합 비우기 (그 앱이 다시 쓰면 돌아옴)</summary>
        public static bool Trim(int pid)
        {
            var h = OpenProcess(QUERY_LIMITED | SET_QUOTA, false, pid);
            if (h == IntPtr.Zero) return false;
            try { return EmptyWorkingSet(h); } finally { CloseHandle(h); }
        }
        public static bool Kill(int pid) { try { Process.GetProcessById(pid).Kill(); return true; } catch { return false; } }

        /// <summary>메모리 우선순위 (1 매우 낮음 ~ 5 보통): 낮으면 메모리가 모자랄 때 먼저 밀려남</summary>
        public static bool SetPriority(int pid, uint prio)
        {
            var h = OpenProcess(SET_INFO, false, pid);
            if (h == IntPtr.Zero) return false;
            try { var mp = new MEMORY_PRIORITY_INFORMATION { MemoryPriority = prio }; return SetProcessInformation(h, 0 /*ProcessMemoryPriority*/, ref mp, 4); }
            finally { CloseHandle(h); }
        }

        [DllImport("kernel32.dll")] static extern bool GetProcessInformation(IntPtr h, int cls, out MEMORY_PRIORITY_INFORMATION info, int size);
        /// <summary>지금 메모리 우선순위 (0 = 읽지 못함). 낮추기 전에 읽어 두었다가 그대로 되돌림</summary>
        public static uint GetPriority(int pid)
        {
            var h = OpenProcess(QUERY_LIMITED, false, pid);
            if (h == IntPtr.Zero) return 0;
            try { return GetProcessInformation(h, 0, out var mp, 4) ? mp.MemoryPriority : 0; }
            finally { CloseHandle(h); }
        }

        /// <summary>작업 집합 상한 (넘으면 디스크/대기 목록으로 밀어냄 — 앱은 계속 동작)</summary>
        public static bool LimitWs(int pid, long max)
        {
            var h = OpenProcess(QUERY_LIMITED | SET_QUOTA, false, pid);
            if (h == IntPtr.Zero) return false;
            try { return SetProcessWorkingSetSizeEx(h, new IntPtr(Math.Min(max / 4, 64L << 20)), new IntPtr(max), 0x4 /*HARDWS_MAX_ENABLE*/ | 0x2 /*MIN_DISABLE*/); }
            finally { CloseHandle(h); }
        }
        static readonly List<IntPtr> _jobs = new List<IntPtr>();
        /// <summary>커밋 하드 상한 (Job Object) — 넘으면 그 앱의 메모리 할당이 실패</summary>
        public static bool LimitHard(int pid, long max)
        {
            var h = OpenProcess(SET_QUOTA | TERMINATE, false, pid);
            if (h == IntPtr.Zero) return false;
            try
            {
                var job = CreateJobObject(IntPtr.Zero, null);
                if (job == IntPtr.Zero) return false;
                var info = new JOBOBJECT_EXTENDED_LIMIT_INFORMATION();
                info.Basic.LimitFlags = 0x100 /*PROCESS_MEMORY*/;
                info.ProcessMemoryLimit = new UIntPtr((ulong)max);
                if (!SetInformationJobObject(job, 9, ref info, Marshal.SizeOf(typeof(JOBOBJECT_EXTENDED_LIMIT_INFORMATION))) || !AssignProcessToJobObject(job, h)) { CloseHandle(job); return false; }
                lock (_jobs) _jobs.Add(job);
                return true;
            }
            finally { CloseHandle(h); }
        }

        // ── 규칙 ──
        static string RulesPath => System.IO.Path.Combine(Kit.DataDir, "rules.tsv");
        public static List<Rule> Rules = LoadRules();
        static List<Rule> LoadRules() { try { return File.Exists(RulesPath) ? File.ReadAllLines(RulesPath).Select(Rule.Parse).Where(r => r != null).ToList() : new List<Rule>(); } catch { return new List<Rule>(); } }
        public static void SaveRules() { try { Directory.CreateDirectory(Kit.DataDir); File.WriteAllLines(RulesPath, Rules.Select(r => r.ToString())); } catch { } lock (_applied) _applied.Clear(); }
        static readonly HashSet<string> _applied = new HashSet<string>();
        /// <summary>새로 뜬 프로세스에 규칙 적용 (pid + 시작 시각으로 한 번만)</summary>
        public static int ApplyRules(List<PInfo> ps)
        {
            int n = 0;
            if (Rules.Count == 0 || DryRun) return 0;
            foreach (var p in ps)
            {
                var r = Rules.FirstOrDefault(x => string.Equals(System.IO.Path.GetFileNameWithoutExtension(x.Exe), p.Name, StringComparison.OrdinalIgnoreCase));
                if (r == null) continue;
                string key = p.Pid + "@" + p.Started.Ticks + "@" + r;
                lock (_applied) { if (_applied.Contains(key)) continue; _applied.Add(key); }
                bool ok = r.Mode == "hard" ? LimitHard(p.Pid, (long)r.Mb << 20) : r.Mode == "low" ? SetPriority(p.Pid, 1) : LimitWs(p.Pid, (long)r.Mb << 20);
                if (ok) n++; else Kit.Log("규칙 적용 실패 " + p.Name + " (" + p.Pid + ") " + r.Mode);
            }
            return n;
        }

        // ── 기록 · 누수 감지 ──
        sealed class Hist { public string Name; public DateTime Started; public List<(DateTime t, long v)> S = new List<(DateTime, long)>(); }
        static readonly Dictionary<int, Hist> _hist = new Dictionary<int, Hist>();
        public static readonly List<(DateTime t, long used, long commit)> SysHist = new List<(DateTime, long, long)>();
        static DateTime _lastRec;

        /// <summary>표본 기록 (10초마다 1개, 30분 보관)</summary>
        public static void Record(List<PInfo> ps, MemStatus st, bool force = false)
        {
            var now = DateTime.Now;
            lock (SysHist)
            {
                SysHist.Add((now, st.InUse, st.CommitTotal));
                while (SysHist.Count > 0 && (now - SysHist[0].t).TotalMinutes > 10) SysHist.RemoveAt(0);
            }
            if (!force && (now - _lastRec).TotalSeconds < 9.5) return;
            _lastRec = now;
            lock (_hist)
            {
                var alive = new HashSet<int>();
                foreach (var p in ps)
                {
                    alive.Add(p.Pid);
                    if (!_hist.TryGetValue(p.Pid, out var h) || h.Started != p.Started) _hist[p.Pid] = h = new Hist { Name = p.Name, Started = p.Started };
                    h.S.Add((now, p.Commit));
                    while (h.S.Count > 0 && (now - h.S[0].t).TotalMinutes > 30) h.S.RemoveAt(0);
                }
                foreach (var dead in _hist.Keys.Where(k => !alive.Contains(k)).ToList()) _hist.Remove(dead);
            }
        }
        public static double WatchedMinutes { get { lock (_hist) return _hist.Count == 0 ? 0 : _hist.Values.Max(h => h.S.Count > 1 ? (h.S.Last().t - h.S[0].t).TotalMinutes : 0); } }

        /// <summary>꾸준히 늘기만 하는 프로세스: 최소 minMinutes 관찰, 기울기 ≥ minRate MB/분, 직선에 잘 맞음(R²), 총 증가 ≥ minGrowth</summary>
        public static List<Leak> Leaks(double minMinutes = 5, double minRate = 1, long minGrowth = 40L << 20)
        {
            var res = new List<Leak>();
            lock (_hist)
                foreach (var kv in _hist)
                {
                    var s = kv.Value.S;
                    if (s.Count < 6) continue;
                    double mins = (s.Last().t - s[0].t).TotalMinutes;
                    if (mins < minMinutes) continue;
                    long grow = s.Last().v - s[0].v;
                    if (grow < minGrowth) continue;
                    // 최소제곱 직선
                    double n = s.Count, sx = 0, sy = 0, sxx = 0, sxy = 0, syy = 0;
                    var t0 = s[0].t;
                    foreach (var (t, v) in s) { double x = (t - t0).TotalMinutes, y = v / 1048576.0; sx += x; sy += y; sxx += x * x; sxy += x * y; syy += y * y; }
                    double den = n * sxx - sx * sx; if (den <= 0) continue;
                    double slope = (n * sxy - sx * sy) / den;
                    double r = (n * sxy - sx * sy) / Math.Sqrt(Math.Max(1e-9, den * (n * syy - sy * sy)));
                    double r2 = r * r;
                    if (slope < minRate || r2 < 0.8) continue;
                    res.Add(new Leak { Pid = kv.Key, Name = kv.Value.Name, MbPerMin = slope, Start = s[0].v, Now = s.Last().v, Minutes = mins, R2 = r2 });
                }
            return res.OrderByDescending(l => l.MbPerMin).ToList();
        }
        /// <summary>시연용 기록</summary>
        public static void Seed(int pid, string name, long start, double mbPerMin, int minutes)
        {
            var r = new Random(pid); var h = new Hist { Name = name, Started = DateTime.Now.AddHours(-1) };
            for (int i = 0; i <= minutes * 6; i++) h.S.Add((DateTime.Now.AddSeconds(-(minutes * 60) + i * 10), start + (long)((i / 6.0 * mbPerMin + (r.NextDouble() - .5) * mbPerMin * .4) * 1048576)));
            lock (_hist) _hist[pid] = h;
        }
        public static List<(DateTime t, long v)> HistoryOf(int pid) { lock (_hist) return _hist.TryGetValue(pid, out var h) ? h.S.ToList() : new List<(DateTime, long)>(); }
    }

    /// <summary>자동 정리 프리셋 (MemNow 가 켜져 있는 동안)</summary>
    public static class Presets
    {
        public static readonly string[] Ids = { "off", "optimal", "efficient", "extreme" };
        public static readonly string[] Names = { "끔", "최적", "효율", "극한" };
        public static readonly string[] Descs =
        {
            "자동으로 아무것도 하지 않습니다.",
            "사용 가능 메모리가 15% 아래로 떨어지면 우선순위가 낮은 대기 메모리만 비웁니다. 성능 손해가 거의 없어 대부분에게 알맞습니다.",
            "사용 가능 메모리가 25% 아래면 대기 메모리를 비우고, 뒤에서 쉬고 있는 앱의 작업 집합을 줄입니다 (10분에 한 번까지).",
            "3분마다 모든 작업 집합 · 수정된 메모리 · 대기 메모리를 비우고 같은 페이지를 합치며, 뒤에 있는 앱의 메모리 우선순위를 낮춥니다. 메모리는 가장 많이 확보되지만 앱이 다시 불러오느라 잠깐씩 느려질 수 있습니다.",
        };
        public static string Current { get => Kit.Get("preset", "optimal"); set => Kit.Set("preset", value); }
        static DateTime _last = DateTime.MinValue;
        public static event Action<Mem.CleanResult> Cleaned;

        /// <summary>표본마다 불림 (백그라운드 스레드)</summary>
        public static void Tick(MemStatus st, List<PInfo> ps)
        {
            if (!Kit.IsAdmin || Procs.DryRun) return;
            string p = Current;
            if (p == "off") return;
            // 🧪 전체 화면 정리가 켜져 있으면 게임 등 전체 화면 앱이 앞에 있는 동안 앱을 건드리지 않음
            if (Labs.FullscreenActive && p != "optimal") return;
            double avail = st.Total > 0 ? st.Available / (double)st.Total : 1;
            var since = DateTime.Now - _last;
            Mem.CleanResult r = null;
            string src = "프리셋: " + Names[Math.Max(0, Array.IndexOf(Ids, p))];   // 한국어로 저장, 보일 때 번역
            var ex = Exclusions.Set();
            if (p == "optimal" && avail < 0.15 && since.TotalMinutes >= 2)
                r = Mem.Clean(false, false, true, true, false, false, src);
            else if (p == "efficient" && avail < 0.25 && since.TotalMinutes >= 10)
            {
                int fg = Procs.ForegroundPid(), me = Process.GetCurrentProcess().Id;
                foreach (var x in ps.Where(x => x.Session > 0 && x.Pid != fg && x.Pid != me && x.WorkingSet > (150L << 20) && !ex.Contains(x.Name))) Procs.Trim(x.Pid);
                r = Mem.Clean(false, false, true, false, false, false, src);
            }
            else if (p == "extreme" && since.TotalMinutes >= 3)
            {
                int fg = Procs.ForegroundPid(), me = Process.GetCurrentProcess().Id;
                foreach (var x in ps.Where(x => x.Session > 0 && x.Pid != fg && x.Pid != me && !ex.Contains(x.Name))) Procs.SetPriority(x.Pid, 2);
                if (fg > 0) Procs.SetPriority(fg, 5);
                if (ex.Count == 0) r = Mem.Clean(true, true, true, false, true, true, src);
                else
                {
                    // 제외 앱이 있으면 시스템 전체 '작업 집합 비우기' 대신 제외 앱만 빼고 하나씩
                    foreach (var x in ps.Where(x => x.Pid > 4 && x.Pid != me && !ex.Contains(x.Name))) Procs.Trim(x.Pid);
                    r = Mem.Clean(false, true, true, false, true, true, src);
                }
            }
            if (r != null) { _last = DateTime.Now; Kit.Log("자동 정리(" + p + ") " + Kit.Size(r.Freed)); Cleaned?.Invoke(r); }
        }
    }

    /// <summary>백그라운드 표본 수집 (2초마다): 상태 · 프로세스 · 기록 · 규칙 · 프리셋</summary>
    /// <summary>메모리 경고: RAM 사용률이 기준을 넘거나 커밋이 한도에 가까우면 한 번 알림 (내려갔다 다시 넘어야 또 알림, 최소 10분 간격)</summary>
    public static class Alerts
    {
        public static bool On { get => Kit.GetBool("alert.on", true); set => Kit.Set("alert.on", value); }
        public static int Percent { get => (int)Kit.GetNum("alert.percent", 90); set => Kit.Set("alert.percent", value); }
        public static readonly int[] Choices = { 80, 85, 90, 95 };
        public static event Action<string> Fired;
        static bool _ramArmed = true, _commitArmed = true;
        static DateTime _last = DateTime.MinValue;

        /// <summary>앱 이름별 개인 작업 집합 합 → 가장 큰 앱</summary>
        public static (string name, long size) Top(List<PInfo> ps)
        {
            var g = ps.Where(p => p.Pid > 4 && !string.IsNullOrEmpty(p.Name)).GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase).Select(x => (x.Key, x.Sum(p => p.PrivateWs))).OrderByDescending(x => x.Item2).FirstOrDefault();
            return g;
        }

        public static void Tick(MemStatus st, List<PInfo> ps)
        {
            if (!On || st.Total <= 0) return;
            int used = (int)Math.Round(st.UsedRatio * 100);
            int commit = st.CommitLimit > 0 ? (int)Math.Round(st.CommitTotal * 100.0 / st.CommitLimit) : 0;
            if (used < Percent - 5) _ramArmed = true;
            if (commit < 85) _commitArmed = true;
            if ((DateTime.Now - _last).TotalMinutes < 10) return;
            string msg = null;
            var top = Top(ps);
            string who = top.name != null ? I18n.F("가장 많이 쓰는 앱: {0} ({1})", top.name, Kit.Size(top.size)) : "";
            if (_commitArmed && commit >= 90)
            {
                _commitArmed = false;
                msg = I18n.F("커밋이 한도의 {0}% 입니다 — 곧 '메모리 부족' 오류가 날 수 있습니다.", commit) + "\n" + who;
            }
            else if (_ramArmed && used >= Percent)
            {
                _ramArmed = false;
                msg = I18n.F("메모리 {0}% 사용 중 ({1} / {2})", used, Kit.Size(st.Total - st.Available), Kit.Size(st.Total)) + "\n" + who;
            }
            if (msg == null) return;
            _last = DateTime.Now;
            Kit.Log("경고: " + msg.Replace("\n", " · "));
            Fired?.Invoke(msg);
        }
    }

    public static class Monitor
    {
        public static MemStatus Status;
        public static List<PInfo> Processes = new List<PInfo>();
        public static event Action Updated;
        static Timer _t;
        static int _busy;
        public static void Start(int ms = 2000)
        {
            if (_t != null) return;
            Sample();
            _t = new Timer(_ => Sample(), null, ms, ms);
        }
        public static void Sample()
        {
            if (Interlocked.Exchange(ref _busy, 1) == 1) return;
            try
            {
                var ps = Procs.Snapshot();
                var st = Mem.Status();
                Processes = ps; Status = st;
                Procs.Record(ps, st);
                Procs.ApplyRules(ps);
                Presets.Tick(st, ps);
                Alerts.Tick(st, ps);
                Labs.Tick(st, ps);
                Labs2.Tick(st, ps);
                Day.Tick(DateTime.Now, st, ps);
                Budgets.Tick(DateTime.Now, ps);
                Rest.Tick(DateTime.Now, ps);
                Prep.Tick(DateTime.Now, ps);
                Updated?.Invoke();
            }
            catch (Exception ex) { Kit.Log("표본 실패: " + ex.Message); }
            finally { Interlocked.Exchange(ref _busy, 0); }
        }
    }
}
