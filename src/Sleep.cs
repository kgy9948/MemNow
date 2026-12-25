// 1.9.0 실험실: 쉬는 창 잠재우기 · 게임 앞 준비.
//  잠재우기는 Windows 11 의 '프로세스 상태 바꾸기' 개체를 씀: 개체가 닫히면 Windows 가 저절로 깨우므로
//  MemUp 이 끝나거나 갑자기 꺼지거나 강제로 종료돼도 멈춘 채로 남는 앱이 없음 (Windows 10 에는 없어서 이 기능을 켤 수 없음).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using NowKit;

namespace MemNow
{
    public static class Freezer
    {
        [DllImport("ntdll.dll")] static extern int NtCreateProcessStateChange(out IntPtr h, uint access, IntPtr attr, IntPtr proc, ulong reserved);
        [DllImport("ntdll.dll")] static extern int NtChangeProcessState(IntPtr h, IntPtr proc, int type, IntPtr ext, IntPtr len, ulong reserved);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string n);
        [DllImport("kernel32.dll", CharSet = CharSet.Ansi)] static extern IntPtr GetProcAddress(IntPtr m, string n);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll")] static extern bool SetProcessShutdownParameters(uint level, uint flags);

        static bool? _ok;
        /// <summary>이 Windows 에서 안전하게(꺼져도 저절로 깨어나게) 재울 수 있는지</summary>
        public static bool Supported { get { if (_ok == null) try { var m = GetModuleHandle("ntdll.dll"); _ok = IntPtr.Size == 8 && GetProcAddress(m, "NtCreateProcessStateChange") != IntPtr.Zero && GetProcAddress(m, "NtChangeProcessState") != IntPtr.Zero; } catch { _ok = false; } return _ok.Value; } }

        sealed class Hold : IDisposable { IntPtr _h; public Hold(IntPtr h) { _h = h; } public void Dispose() { var h = Interlocked.Exchange(ref _h, IntPtr.Zero); if (h != IntPtr.Zero) CloseHandle(h); } ~Hold() { Dispose(); } }

        public static IDisposable Freeze(int pid)
        {
            if (!Supported) return null;
            var p = OpenProcess(0x0200 | 0x0800 | 0x1000 /*SET_INFORMATION · SUSPEND_RESUME · QUERY_LIMITED*/, false, pid);
            if (p == IntPtr.Zero) return null;
            try
            {
                if (NtCreateProcessStateChange(out var h, 0x1F0001, IntPtr.Zero, p, 0) != 0) return null;
                if (NtChangeProcessState(h, p, 0 /*Suspend*/, IntPtr.Zero, IntPtr.Zero, 0) != 0) { CloseHandle(h); return null; }
                try { SetProcessShutdownParameters(0x3FF, 0); } catch { }   // Windows 를 끌 때 MemUp 이 먼저 불려서 재운 앱을 깨우게
                return new Hold(h);
            }
            finally { CloseHandle(p); }
        }
    }

    /// <summary>앱마다 마지막으로 앞에 나온 때 (잠재우기를 켰을 때만 봄)</summary>
    public static class Rest
    {
        static readonly Dictionary<string, DateTime> _seen = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        static DateTime _since;
        public static void Tick(DateTime now, List<PInfo> ps)
        {
            if (!Labs.On(Sleep.Key)) { if (_since != default) lock (_seen) { _seen.Clear(); _since = default; } return; }
            int fg = Facts.Foreground(); var p = ps.FirstOrDefault(x => x.Pid == fg);
            lock (_seen) { if (_since == default) _since = now; if (p != null) _seen[p.Name] = now; }
        }
        /// <summary>쉰 시간(분). sure = 마지막으로 쓴 때를 앎 (아니면 '적어도')</summary>
        public static double Minutes(string name, DateTime started, DateTime now, out bool sure)
        {
            lock (_seen)
            {
                if (_seen.TryGetValue(name, out var t)) { sure = true; return Math.Max(0, (now - t).TotalMinutes); }
                sure = false; if (_since == default) return 0;
                return Math.Max(0, (now - (started > _since ? started : _since)).TotalMinutes);
            }
        }
        public static void SetForTest(string name, DateTime? seen, DateTime since) { lock (_seen) { _since = since; if (seen != null) _seen[name] = seen.Value; } }
    }

    /// <summary>재워도 될지 살펴본 앱 하나</summary>
    public sealed class Nap
    {
        public string Name, Title; public List<PInfo> Ps; public long Mb; public double Rest; public bool Sure, AllMin, Busy, Kids;
        public Verdict V;
        /// <summary>처음부터 골라 둘지 (쉬고 있고 · 최소화돼 있고 · 걸리는 것이 없음)</summary>
        public bool Pick => V.Free && AllMin && !Busy && !Kids && Rest >= Sleep.RestMinutes;
        public string Note()
        {
            string r = Rest < 1 ? I18n.T("방금까지 썼음") : I18n.F(Sure ? "{0}분째 쓰지 않음" : "적어도 {0}분째 쓰지 않음", (int)Rest);
            if (V.Soft != null) return r + " · " + I18n.T(V.Soft);
            if (Busy) return r + " · " + I18n.T("뒤에서 일하는 중 (CPU 나 디스크 · 인터넷을 씀)");
            if (Kids) return r + " · " + I18n.T("이 앱이 켠 다른 프로그램이 돌고 있음");
            if (!AllMin) return r + " · " + I18n.T("창이 최소화되어 있지 않음");
            return r;
        }
    }

    public sealed class Sleeper { public string Name; public long Mb; public DateTime Since; public List<(int pid, DateTime started, IDisposable hold)> P = new List<(int, DateTime, IDisposable)>(); }

    /// <summary>🧪 쉬는 창 잠재우기: 살펴보고 사용자가 고른 앱만 멈추고 RAM 에서 내림. 앱을 다시 열면 · 3시간이 지나면 · MemUp 이 끝나면 깨움</summary>
    public static class Sleep
    {
        public const string Key = "lab.sleep";
        public const int RestMinutes = 30, MaxHours = 3;
        static readonly List<Sleeper> _list = new List<Sleeper>();
        static Timer _watch;
        public static int Version;
        public static List<Sleeper> List { get { lock (_list) return _list.ToList(); } }
        public static bool Any { get { lock (_list) return _list.Count > 0; } }

        /// <summary>a, b = 잠깐 사이를 둔 두 표본 (그사이 CPU · 읽고 쓰기를 봄). 고를 수 없는 앱은 빼고 그 수만 돌려줌</summary>
        public static List<Nap> Plan(List<PInfo> a, List<PInfo> b, double seconds, DateTime now, out int skipped)
        {
            var r = new List<Nap>(); skipped = 0;
            var sounding = Facts.Sounding(); int fg = Facts.Foreground(), full = Facts.Fullscreen();
            var old = new Dictionary<int, PInfo>(); foreach (var p in a) old[p.Pid] = p;
            var asleep = new HashSet<string>(List.Select(s => s.Name), StringComparer.OrdinalIgnoreCase);
            var byPid = new Dictionary<int, PInfo>(); foreach (var p in b) byPid[p.Pid] = p;
            foreach (var w in Facts.Windows().Where(w => byPid.ContainsKey(w.Pid)).GroupBy(w => byPid[w.Pid].Name, StringComparer.OrdinalIgnoreCase))
            {
                if (asleep.Contains(w.Key)) continue;
                var g = b.Where(p => string.Equals(p.Name, w.Key, StringComparison.OrdinalIgnoreCase)).ToList();
                var v = Guard.Check(w.Key, g, sounding, fg, full, true);
                if (v.Hard != null) { skipped++; continue; }
                long cpu = 0, io = 0; foreach (var p in g) if (old.TryGetValue(p.Pid, out var o) && o.Started == p.Started) { cpu += p.Cpu - o.Cpu; io += p.Io - o.Io; }
                var pids = new HashSet<int>(g.Select(p => p.Pid));
                double rest = Rest.Minutes(w.Key, g.Min(p => p.Started), now, out bool sure);
                r.Add(new Nap
                {
                    Name = w.Key, Title = w.Select(x => x.Title).First(), Ps = g, Mb = g.Sum(p => p.PrivateWs) >> 20, V = v, Rest = rest, Sure = sure, AllMin = w.All(x => x.Min),
                    Busy = seconds > 0 && (cpu / 1e7 / seconds > 0.02 || io / seconds > 200 * 1024),
                    Kids = b.Any(p => pids.Contains(p.Parent) && !pids.Contains(p.Pid) && p.Started >= g.Where(x => x.Pid == p.Parent).Select(x => x.Started).First() && !Helper(p.Name)),
                });
            }
            return r.OrderByDescending(n => n.Pick).ThenByDescending(n => n.Mb).ToList();
        }
        static bool Helper(string n) => n.Equals("conhost", StringComparison.OrdinalIgnoreCase) || n.Equals("msedgewebview2", StringComparison.OrdinalIgnoreCase) || n.IndexOf("crashpad", StringComparison.OrdinalIgnoreCase) >= 0;

        /// <summary>재움. 하나라도 안 되면 그 앱은 바로 되돌리고 이유를 돌려줌 (성공하면 null)</summary>
        public static string Put(string name, DateTime now)
        {
            if (!Labs.On(Key)) return I18n.T("실험실에서 꺼져 있습니다");
            var ps = Procs.Snapshot(); var g = ps.Where(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)).ToList();
            if (g.Count == 0) return I18n.T("이미 꺼져 있습니다");
            if (List.Any(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase))) return null;
            var v = Guard.Check(name, g, Facts.Sounding(), Facts.Foreground(), Facts.Fullscreen(), true);   // 살펴본 뒤로 달라졌을 수 있음
            if (v.Hard != null) return I18n.T(v.Hard);
            var s = new Sleeper { Name = g[0].Name, Since = now, Mb = g.Sum(p => p.PrivateWs) >> 20 };
            foreach (var p in g)
            {
                var h = Acts.Ops.Freeze(p.Pid);
                if (h == null) { foreach (var x in s.P) x.hold.Dispose(); Kit.Log("잠재우기 실패 " + name + " (" + p.Pid + ")"); return I18n.T("Windows 가 허락하지 않았습니다 (권한)"); }
                s.P.Add((p.Pid, p.Started, h));
            }
            lock (_list) { _list.Add(s); if (_watch == null) _watch = new Timer(_ => Watch(DateTime.Now), null, 300, 300); }
            Version++;
            Acts.Trim(s.Name, g, I18n.T("쉬는 창 잠재우기"));
            Kit.Log("잠재움 " + s.Name + " ×" + g.Count);
            return null;
        }

        public static bool Wake(string name, string why)
        {
            Sleeper s; lock (_list) { s = _list.FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase)); if (s == null) return false; _list.Remove(s); if (_list.Count == 0) { _watch?.Dispose(); _watch = null; } }
            foreach (var p in s.P) p.hold.Dispose();
            Version++; Kit.Log("깨움 " + s.Name + " — " + why);
            return true;
        }
        public static int WakeAll(string why) { int n = 0; foreach (var s in List) if (Wake(s.Name, why)) n++; return n; }

        static int _busy, _blank;
        /// <summary>0.3초마다 (재운 앱이 있을 때만): 앞에 나온 앱은 바로 깨움</summary>
        public static void Watch(DateTime now)
        {
            if (Interlocked.Exchange(ref _busy, 1) == 1) return;
            try
            {
                int fg = Facts.Foreground(); var poked = Facts.Poked();
                if (!Facts.NoFront()) _blank = 0; else if (++_blank >= 3) { _blank = 0; WakeAll("앞 창을 알 수 없음"); return; }   // 재운 창이 불려 나왔을 수 있으니 깨우는 쪽으로
                foreach (var s in List)
                {
                    if (s.P.Any(p => p.pid == fg || poked.Contains(p.pid))) Wake(s.Name, "앱을 다시 엶");
                    else if ((now - s.Since).TotalHours >= MaxHours || now < s.Since.AddMinutes(-5)) Wake(s.Name, "오래 지남");
                }
            }
            catch (Exception ex) { Kit.Log("잠재우기 확인 실패: " + ex.Message); WakeAll("오류"); }
            finally { Interlocked.Exchange(ref _busy, 0); }
        }
    }

    /// <summary>게임에 내줄 앱 하나</summary>
    public sealed class Give { public string Name; public List<PInfo> Ps; public long Mb; public Verdict V; public bool Pick; }

    /// <summary>🧪 게임 앞 준비: 게임에 남겨 둘 만큼만 다른 앱을 RAM 에서 내리고, 게임이 끝나면 되돌림</summary>
    public static class Prep
    {
        public const string Key = "lab.prep";
        public const int MinMb = 100, MaxHours = 3;
        public static int TargetGb { get => (int)Kit.GetNum("prep.gb", 8); set => Kit.Set("prep.gb", value); }
        static readonly object Lock = new object();
        static readonly List<Act> _acts = new List<Act>();
        public static bool Active { get; private set; }
        public static DateTime Since; public static string Game = ""; static int _game; static DateTime _gameStart;
        public static int Version;

        /// <summary>need = 더 필요한 MB. 걸리는 것이 없는 큰 앱부터, 모자란 만큼만 고름 (비운 것의 70% 쯤이 바로 돌아온다고 어림)</summary>
        public static List<Give> Plan(List<PInfo> ps, long availMb, long targetMb, out long need)
        {
            need = Math.Max(0, targetMb - availMb);
            var sounding = Facts.Sounding(); int fg = Facts.Foreground(), full = Facts.Fullscreen(); var r = new List<Give>();
            foreach (var g0 in ps.Where(p => p.Pid > 4 && !string.IsNullOrEmpty(p.Name)).GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase))
            {
                var g = g0.ToList(); long mb = g.Sum(p => p.PrivateWs) >> 20; if (mb < MinMb) continue;
                var v = Guard.Check(g0.Key, g, sounding, fg, full, false); if (v.Hard != null) continue;
                r.Add(new Give { Name = g0.Key, Ps = g, Mb = mb, V = v });
            }
            r = r.OrderBy(x => x.V.Soft != null).ThenByDescending(x => x.Mb).ToList();
            double got = 0; foreach (var x in r) { if (x.V.Soft != null || got >= need) break; x.Pick = true; got += x.Mb * 0.7; }
            return r;
        }

        /// <summary>고른 앱의 우선순위를 낮추고 작업 집합을 비움. 한 앱 수</summary>
        public static int Do(IEnumerable<string> names, DateTime now)
        {
            End(null);
            var ps = Procs.Snapshot(); var sounding = Facts.Sounding(); int fg = Facts.Foreground(), full = Facts.Fullscreen(), n = 0; string why = I18n.T("게임 앞 준비");
            foreach (var name in names)
            {
                var g = ps.Where(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)).ToList();
                if (g.Count == 0 || Guard.Check(name, g, sounding, fg, full, false).Hard != null) continue;
                var a = Acts.Lower(name, g, why); int t = Acts.Trim(name, g, why);
                if (a != null) lock (Lock) _acts.Add(a);
                if (a != null || t > 0) n++;
            }
            lock (Lock) { Active = n > 0; Since = now; _game = 0; Game = ""; }
            Version++;
            return n;
        }
        /// <summary>되돌림. why 가 있으면 알림</summary>
        public static void End(string why, List<PInfo> ps = null)
        {
            List<Act> l; lock (Lock) { if (!Active) return; Active = false; l = _acts.ToList(); _acts.Clear(); }
            ps = ps ?? Procs.Snapshot(); foreach (var a in l) Acts.Undo(a, ps);
            Version++;
            if (why != null) Acts.Say("게임 앞 준비", why);
        }
        public static void Tick(DateTime now, List<PInfo> ps)
        {
            if (!Active) return;
            // 준비한 앱을 다시 쓰기 시작하면 그 앱은 바로 원래 우선순위로
            int fg = Facts.Foreground(); List<Act> l; lock (Lock) l = _acts.Where(a => a.CanUndo && a.Prio.Any(p => p.pid == fg)).ToList();
            foreach (var a in l) { Acts.Undo(a, ps); lock (Lock) _acts.Remove(a); }
            if (_game == 0)
            {
                int f = Facts.Fullscreen(); var p = f > 0 ? ps.FirstOrDefault(x => x.Pid == f) : null;
                if (p != null && !Guard.IsWeb(p.Name)) { _game = f; _gameStart = p.Started; Game = p.Name; Version++; }
                else if ((now - Since).TotalHours >= MaxHours) End(I18n.F("{0}시간 동안 게임이 켜지지 않아 원래대로 되돌렸습니다.", MaxHours), ps);
            }
            else if (!ps.Any(x => x.Pid == _game && x.Started == _gameStart)) End(I18n.F("{0} 이(가) 끝나서 다른 앱의 메모리 우선순위를 원래대로 되돌렸습니다.", Game), ps);
        }
    }
}
