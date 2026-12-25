// MemUp 1.9.0 시험. 진짜 앱은 건드리지 않음: 논리는 가짜 프로세스로, 실제 동작은 여기서 띄운 작은 프로세스(--dummy)로 확인.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using NowKit;

namespace MemNow.Tests
{
    static class Runner
    {
        static int _ok, _bad;
        static void Is(bool c, string what) { if (c) _ok++; else { _bad++; Console.WriteLine("  FAIL " + what); } }
        static void Eq<TV>(TV a, TV b, string what) => Is(EqualityComparer<TV>.Default.Equals(a, b), what + " — got " + a + ", want " + b);
        static string Tmp;
        static readonly string Self = Process.GetCurrentProcess().MainModule.FileName;

        static int Main(string[] a)
        {
            Kit.Meta = new AppMeta { Name = "MemUp", Repo = "x/y" };
            if (a.Length > 0 && a[0] == "--dummy") return Dummy(a);
            if (a.Length > 0 && a[0] == "--dummywin") { new Thread(() => { Dummy(a); Environment.Exit(0); }) { IsBackground = true }.Start(); System.Windows.Forms.Application.Run(new System.Windows.Forms.Form { Text = "Dummy window", WindowState = System.Windows.Forms.FormWindowState.Minimized }); return 0; }
            if (a.Length > 0 && a[0] == "--holder") return Holder(a);
            Console.OutputEncoding = Encoding.UTF8;
            Tmp = Path.Combine(Path.GetDirectoryName(Self), "t" + Process.GetCurrentProcess().Id); Directory.CreateDirectory(Tmp);
            File.WriteAllText(Path.Combine(Path.GetDirectoryName(Self), "portable.txt"), "");   // 설정 · 기록이 시험 폴더에만 생기게
            I18n.Init("ko");
            Day.Root = Path.Combine(Tmp, "days"); Photos.Root = Path.Combine(Tmp, "photos"); Acts.Root = Tmp; Budgets.Root = Tmp;
            try
            {
                foreach (var t in new (string, Action)[] { ("day", DayFile), ("day cost", DayCost), ("why", WhyLines), ("photos", PhotoTest), ("forecast", ForecastTest), ("guard", GuardTest), ("budget", BudgetTest), ("sleep plan", SleepPlan), ("prep", PrepTest), ("english", English), ("real", Real) })
                {
                    if (a.Length > 0 && !a.Contains(t.Item1)) continue;
                    int b = _bad; try { t.Item2(); } catch (Exception ex) { _bad++; Console.WriteLine("  FAIL " + t.Item1 + ": " + ex); }
                    Console.WriteLine((b == _bad ? "ok   " : "BAD  ") + t.Item1);
                }
            }
            finally { try { Directory.Delete(Tmp, true); } catch { } }
            Console.WriteLine(_ok + " passed, " + _bad + " failed");
            return _bad == 0 ? 0 : 1;
        }

        // ── 도우미 ──
        const long M = 1L << 20;
        static PInfo P(int pid, string name, long mb, long commit = 0, DateTime? started = null, int parent = 0) => new PInfo { Pid = pid, Name = name, PrivateWs = mb * M, WorkingSet = mb * M, Commit = (commit == 0 ? mb * 5 / 4 : commit) * M, Started = started ?? new DateTime(2026, 1, 1), Session = Facts.MySession, Parent = parent, Path = @"X:\Apps\" + name + @"\" + name + ".exe" };
        static MemStatus St(long usedMb = 8000, long totalMb = 16384, long commitMb = 12000) => new MemStatus { Total = totalMb * M, InUse = usedMb * M, Available = (totalMb - usedMb) * M, CommitTotal = commitMb * M, CommitLimit = 24000 * M };
        sealed class FakeOps : IOps
        {
            public readonly List<string> Log = new List<string>(); public readonly Dictionary<int, uint> Prio = new Dictionary<int, uint>(); public readonly HashSet<int> Frozen = new HashSet<int>(), Deny = new HashSet<int>();
            public bool Trim(int pid) { Log.Add("trim " + pid); return true; }
            public uint GetPriority(int pid) => Prio.TryGetValue(pid, out var v) ? v : 5;
            public bool SetPriority(int pid, uint p) { Log.Add("prio " + pid + "=" + p); Prio[pid] = p; return true; }
            public IDisposable Freeze(int pid) { if (Deny.Contains(pid)) return null; Frozen.Add(pid); return new H { Do = () => Frozen.Remove(pid) }; }
            sealed class H : IDisposable { public Action Do; public void Dispose() => Do(); }
        }
        static FakeOps Fake(List<PInfo> ps, int fg = 0, int full = 0, HashSet<int> sound = null, bool noSound = false, List<WinInfo> win = null)
        {
            var o = new FakeOps(); Acts.Ops = o; Acts.List.Clear(); Procs.Fake = () => ps;
            Facts.Foreground = () => fg; Facts.Fullscreen = () => full; Facts.Sounding = () => noSound ? null : sound ?? new HashSet<int>(); Facts.Shielded = p => false; Facts.Windows = () => win ?? new List<WinInfo>(); Facts.Poked = () => new HashSet<int>(); Facts.NoFront = () => false;
            return o;
        }

        // ── 하루 기록 ──
        static void DayFile()
        {
            Day.ResetForTest();
            var t = new DateTime(2026, 3, 10, 9, 1, 0);
            var ps = new List<PInfo> { P(100, "alpha", 300), P(101, "alpha", 100), P(102, "tiny", 2, 5), P(103, "beta", 50) };
            Day.Tick(t, St(), ps); Eq(Day.Version, 0, "처음 표본은 5분 자리까지 기다림");
            int v = Day.Version;
            for (int i = 0; i < 4; i++) { Day.Tick(new DateTime(2026, 3, 10, 9, 5 + i * 5, 0), St(8000 + i * 100), ps); if (i == 1) ps = new List<PInfo> { P(100, "alpha", 300), P(101, "alpha", 100), P(102, "tiny", 2, 5) }; }
            Eq(Day.Version - v, 4, "5분마다 하나");
            Day.Tick(new DateTime(2026, 3, 10, 9, 21, 0), St(), ps); Eq(Day.Version - v, 4, "같은 자리에서는 더 적지 않음");
            string f = Path.Combine(Day.Root, "2026-03-10.tsv");
            Eq(File.ReadAllLines(f).Count(l => l.StartsWith("s\t")), 3, "15분치씩 디스크에");
            var d = Day.Load(new DateTime(2026, 3, 10), false);
            Eq(d.Sys.Count, 4, "아직 쓰지 않은 것까지 읽힘"); Eq(d.Of("ALPHA").Count, 4, "달라지지 않은 앱도 이어짐"); Eq(d.Of("alpha")[3].Priv, 400, "같은 이름은 합침"); Eq(d.Of("alpha")[0].Count, 2, "개수");
            Eq(d.Of("beta").Count, 2, "꺼진 앱은 거기서 끝"); Is(!d.Apps.ContainsKey("tiny"), "작은 앱은 적지 않음"); Eq(d.Starts.Count, 1, "켜진 자리");
            Day.Flush(); Day.ResetForTest();
            Day.Tick(new DateTime(2026, 3, 10, 9, 31, 0), St(), ps); Day.Tick(new DateTime(2026, 3, 10, 9, 35, 0), St(), ps); Day.Flush();
            d = Day.Load(new DateTime(2026, 3, 10), false); Eq(d.Sys.Count, 5, "껐다 켜도 이어 적음"); Eq(d.Starts.Count, 2, "켜진 자리 둘"); Eq(d.Of("alpha").Count, 5, "번호가 새로 매겨져도 이름으로 이어짐");
            Day.Tick(new DateTime(2026, 3, 10, 8, 0, 0), St(), ps); Day.Tick(new DateTime(2026, 3, 10, 8, 5, 0), St(), ps); Day.Flush();   // 시계를 뒤로
            Eq(Day.Load(new DateTime(2026, 3, 10), false).Sys.Count, 5, "시계를 뒤로 돌린 자리는 읽을 때 건너뜀");
            File.AppendAllText(f, "s\t12\nzzz\ts\t1\ns\tx\ty\tz\tq\tw\n" + "future\tline\n"); Eq(Day.Load(new DateTime(2026, 3, 10), false).Sys.Count, 5, "깨진 줄 · 모르는 줄은 건너뜀");
            File.WriteAllText(Path.Combine(Day.Root, "2026-02-01.tsv"), "MEMUP-DAY\t1\n");
            Day.Tick(new DateTime(2026, 3, 11, 0, 5, 0), St(), ps); Day.Flush();
            Is(!File.Exists(Path.Combine(Day.Root, "2026-02-01.tsv")), "14일 지난 기록은 지움"); Eq(Day.Load(new DateTime(2026, 3, 11), false).Sys.Count, 1, "날이 바뀌면 새 파일");
            Day.Clear(); Eq(Day.Stored().days, 0, "모두 지우기");
        }
        static void DayCost()
        {
            Day.ResetForTest(); var rnd = new Random(5); var t0 = new DateTime(2026, 4, 1, 0, 0, 0);
            var val = Enumerable.Range(0, 90).Select(i => 10.0 + 900 * Math.Pow(rnd.NextDouble(), 4)).ToArray();
            var sw = Stopwatch.StartNew(); int writes = 0; long size = 0; string f = Path.Combine(Day.Root, "2026-04-01.tsv");
            Day.Tick(t0, St(), new List<PInfo>());
            for (int m = 5; m < 1440; m += 5)
            {
                var ps = new List<PInfo>(); int pid = 10;
                for (int i = 0; i < 90; i++) { val[i] *= 1 + (rnd.NextDouble() - 0.5) * (i % 3 == 0 ? 0.10 : 0.01); for (int k = 0; k <= i % 4; k++) ps.Add(P(pid++, "Application" + i, (long)val[i] / (i % 4 + 1))); }
                Day.Tick(t0.AddMinutes(m), St(), ps);
                long s = File.Exists(f) ? new FileInfo(f).Length : 0; if (s != size) { writes++; size = s; }
            }
            Day.Flush(); size = new FileInfo(f).Length; sw.Stop();
            var sw2 = Stopwatch.StartNew(); var d = Day.Load(t0, false); sw2.Stop();
            Console.WriteLine("  앱 90개 하루: " + size / 1024 + " KB · 디스크 쓰기 " + writes + "번 · 표본 만들기까지 " + sw.ElapsedMilliseconds + " ms/일 · 읽기 " + sw2.ElapsedMilliseconds + " ms");
            Eq(d.Sys.Count, 287, "하루 표본"); Is(size < 200 * 1024, "하루 200 KB 아래"); Is(writes <= 97, "디스크 쓰기는 하루 100번 아래"); Day.Clear();
        }
        static DayData Build(DateTime day, int from, int n, Func<int, (int mb, int commit, int count)> f, string name = "app", int[] starts = null, Func<int, int> used = null)
        {
            var d = new DayData { Date = day }; var l = d.Apps[name] = new List<DayPoint>(); long b = Day.ToMin(day.Date);
            for (int i = 0; i < n; i++)
            {
                long m = b + from + i * 5; d.Sys.Add(new SysPoint { Min = m, Used = used?.Invoke(i) ?? 8000, Total = 16384, Commit = 12000 });
                if (starts != null && starts.Contains(i)) d.Starts.Add(m);
                var v = f(i); if (v.count > 0) l.Add(new DayPoint { Min = m, Priv = v.mb, Commit = v.commit, Count = v.count });
            }
            return d;
        }

        // ── 한 줄 이유 ──
        static void WhyLines()
        {
            var day = new DateTime(2026, 3, 10); var now = day.AddHours(14); var none = new List<Leak>();
            List<PInfo> G(int n, long mb, long commit = 0, DateTime? st = null) => Enumerable.Range(1, n).Select(i => P(i * 10, "app", mb, commit, st)).ToList();
            DayData D(int mb, int c, int n) => Build(day, 600, 48, i => (mb, c, n));   // 10:00 ~ 13:55
            void Has(string s, params string[] w) { foreach (var x in w) Is(s.Contains(x), "'" + x + "' in: " + s); }
            Has(Why.App("app", G(20, 100), D(800, 1000, 8), none, now), "1시간 전보다", "8개에서 20개로");
            Has(Why.App("app", G(1, 2000), D(800, 1000, 1), none, now), "늘었습니다", "안에서 더 쓰는");
            Has(Why.App("app", G(4, 100, 250), D(800, 1000, 4), none, now), "줄었지만 예약한 메모리는 그대로");
            Has(Why.App("app", G(4, 100, 110), D(800, 1000, 4), none, now), "돌려준");
            Has(Why.App("app", G(2, 100), D(800, 1000, 4), none, now), "4개에서 2개로 줄었습니다");
            Has(Why.App("app", G(1, 800), D(800, 1000, 1), none, now), "내내 비슷");
            Has(Why.App("app", G(1, 800, 0, now.AddMinutes(-2)), null, none, now), "켠 지 2분");
            Has(Why.App("app", G(6, 100), null, none, now), "6개가 평균");
            Has(Why.App("app", new List<PInfo> { P(1, "app", 20), P(2, "app", 20), P(77, "app", 900) }, null, none, now), "PID 77");
            Has(Why.App("app", G(1, 300, 2000), null, none, now), "예약해 두고");
            Has(Why.App("app", G(1, 300), null, none, now), "기록이 모자랍니다");
            Has(Why.App("app", G(1, 300), null, new List<Leak> { new Leak { Name = "APP", MbPerMin = 3.2, Minutes = 12 } }, now), "12분째", "3.2 MB");
            var s = Build(day, 600, 48, i => (1000, 1200, 3), "chrome", null, i => 6000); var ps = new List<PInfo> { P(10, "chrome", 2500), P(11, "zed", 300) };
            Has(Why.Pc(St(8000), ps, s, now), "1시간 전보다", "늘었습니다", "chrome +1.4", "zed +300"); Has(Why.Pc(St(6010), ps, s, now), "비슷합니다", "많이 쓰는 앱"); Has(Why.Pc(St(8000), ps, null, now), "많이 쓰는 앱: chrome");
            Has(Why.Pc(St(4000), new List<PInfo> { P(11, "zed", 10) }, s, now), "줄었습니다", "chrome −1000 MB");
        }

        // ── 전후 사진 ──
        static void PhotoTest()
        {
            var t = new DateTime(2026, 3, 10, 12, 0, 0);
            var a = Photos.Take(t, St(7000), new List<PInfo> { P(1000, "chrome", 1000), P(1001, "chrome", 200), P(1002, "old", 300), P(1003, "same", 50), P(1004, "idle", 900, 1000) }, "켜기\t전\n");
            Eq(a.Note, "켜기 전", "메모에서 탭 · 줄바꿈 빼기");
            var b = Photos.Take(t.AddMinutes(9), St(9000), new List<PInfo> { P(1000, "chrome", 1000), P(1001, "chrome", 200), P(1005, "chrome", 900), P(1003, "same", 51), P(1006, "game", 4000), P(1004, "idle", 200, 1000) });
            var l = Photos.List(); Eq(l.Count, 2, "두 장"); Eq(l[1].Note, "켜기 전", "메모 다시 읽기"); Eq(l[0].Used, 9000 * M, "상태 다시 읽기");
            var d = Photos.Compare(l[1], l[0]); Eq(string.Join(",", d.Select(x => x.Name)), "game,chrome,old,idle", "많이 는 것부터, 거의 같은 것은 뺌");
            Eq(d[0].Reason(), "새로 켜짐", "새로"); Eq(d[1].Reason(), "프로세스 2개 → 3개", "개수"); Eq(d[2].Reason(), "꺼짐", "꺼짐"); Is(d[3].Reason().StartsWith("RAM 에서만"), "밀려남"); Eq(d[1].Delta, 900 * M, "달라진 만큼");
            Photos.Rename(l[0], "켠 뒤"); Eq(Photos.List()[0].Note, "켠 뒤", "이름 바꾸기");
            File.WriteAllText(Path.Combine(Photos.Root, "bad.tsv"), "nothing"); Eq(Photos.List().Count, 2, "깨진 사진은 건너뜀"); File.Delete(Path.Combine(Photos.Root, "bad.tsv"));
            for (int i = 0; i < 32; i++) Photos.Take(t.AddHours(1).AddMinutes(i), St(), new List<PInfo>());
            l = Photos.List(); Eq(l.Count, Photos.Keep, "30장까지"); Is(l.Any(x => x.Note == "켜기 전"), "이름 붙인 사진이 먼저 지워지지 않음");
            Is(!Photos.Remove(@"..\undo"), "폴더 밖은 지우지 못함"); Is(Photos.Remove(l[0].Id), "지우기");
        }

        // ── 누수 예보 ──
        static void ForecastTest()
        {
            var day = new DateTime(2026, 3, 10); var rnd = new Random(1);
            Forecast One(Func<int, (int, int, int)> f, int n = 144, int[] starts = null, long free = 8000) => Forecasts.Make(new List<DayData> { Build(day, 0, n, f, "app", starts) }, free).FirstOrDefault();
            Is(One(i => (300, 1000 + (i < 60 ? i / 4 : i < 100 ? 15 + (i - 60) * 20 : 815 + (i - 100) / 4), 1)) == null, "일하는 만큼 들쭉날쭉 는 앱은 아님");
            // 시간마다 40 MB 새면서 위로 들쭉날쭉한 앱
            var k = One(i => (300, 500 + i * 40 / 12 + rnd.Next(0, 150), 1));
            Is(k != null, "느린 누수를 찾음"); if (k != null) { Is(k.Rate > 30 && k.Rate < 50, "시간당 40 쯤: " + k.Rate.ToString("0")); Is(k.Low <= k.Rate && k.Rate <= k.High, "범위"); Is(k.LimitSoon > 8000 / 60.0 && k.LimitSoon < 8000 / 30.0, "한도까지 " + k.LimitSoon.ToString("0")); Is(Forecasts.Outlook(k).Contains("커밋 한도까지"), Forecasts.Outlook(k)); Is(Forecasts.Basis(k).Contains("표본 144개"), Forecasts.Basis(k)); }
            Is(One(i => (300, 500 + rnd.Next(0, 200), 1)) == null, "들쭉날쭉하기만 한 앱은 아님");
            Is(One(i => (300, 500 + (int)(900 * (1 - Math.Exp(-i / 15.0))), 1)) == null, "처음에만 늘고 멈춘 앱은 아님");
            Is(One(i => (300, 200 * (3 + i / 24), 3 + i / 24)) == null, "탭을 더 연 만큼 는 것은 아님");
            Is(One(i => (300, 500 + i * 5, 1), 30) == null, "3시간이 안 되면 말하지 않음");
            Is(One(i => (300, 500 + (i % 48) * 6, 1)) == null, "4시간마다 다 돌려주는 앱은 아님");
            Is(One(i => (300, i < 100 ? 500 + i * 8 : 520 + (i - 100), 1)) == null, "껐다 켠 뒤만 봄");
            Is(One(i => (300, 500 + i * 4, i == 130 ? 0 : 1)) == null, "꺼졌다 켜진 앱은 켜진 뒤만 봄");
            Is(Forecasts.Make(new List<DayData> { Build(day, 0, 130, i => (300, 500 + i * 4, 1)), Build(day, 800, 14, i => (300, 1100 + i * 4, 1), "app", new[] { 0 }) }, 0).Count == 0, "MemUp 이 꺼져 있던 앞은 잇지 않음");
            var two = Forecasts.Make(new List<DayData> { Build(day, 720, 144, i => (300, 500 + i * 3, 1), "app", new[] { 0 }), Build(day.AddDays(1), 0, 60, i => (300, 500 + (144 + i) * 3, 1), "app", new[] { 0 }) }, 0).FirstOrDefault();
            Is(two != null && two.Samples == 204, "자정을 넘겨도 이어짐: " + two?.Samples); Is(two != null && two.LimitSoon < 0, "한도를 모르면 말하지 않음");
            Eq(Forecasts.Make(new List<DayData> { Build(day, 0, 144, i => (300, 500 + i * 4, 1)) }, 0, new HashSet<string>()).Count, 0, "지금 꺼진 앱은 빼기");
        }

        // ── 건드리면 안 되는 앱 ──
        static void GuardTest()
        {
            string hard(PInfo p, int fg = 0, int full = 0, bool sleep = false) => Guard.Check(p.Name, new List<PInfo> { p }, new HashSet<int>(), fg, full, sleep).Hard;
            Fake(new List<PInfo>());
            foreach (var n in new[] { "explorer", "dwm", "csrss", "svchost", "Memory Compression", "Taskmgr", "MsMpEng" }) Is(hard(P(50, n, 100)) != null, n + " 은 안 됨");
            foreach (var n in new[] { "EasyAntiCheat", "BEService", "vgc", "GameMon64" }) Is(hard(P(50, n, 100))?.Contains("부정행위") == true, n + " 은 안 됨");
            Is(hard(P(Facts.Me, "x", 1)) != null, "자기 자신"); Is(hard(P(50, "app", 1), 50) != null, "쓰는 창"); Is(hard(P(50, "app", 1), 0, 50) != null, "전체 화면"); Is(hard(P(50, "app", 1)) == null, "보통 앱은 됨");
            var svc = P(50, "app", 1); svc.Session = 0; Is(Facts.MySession == 0 || hard(svc) != null, "서비스");
            var w = P(50, "app", 1); w.Path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "app.exe"); Is(hard(w) != null, "Windows 폴더");
            Is(hard(P(50, "Discord", 1), 0, 0, true) != null && hard(P(50, "Discord", 1)) == null, "입력을 듣는 앱은 재우지 않음");
            string gd = Path.Combine(Tmp, "SomeGame"); Directory.CreateDirectory(Path.Combine(gd, "Bin", "x64")); Directory.CreateDirectory(Path.Combine(gd, "EasyAntiCheat")); var gm = P(50, "game", 1); gm.Path = Path.Combine(gd, "Bin", "x64", "game.exe"); Is(hard(gm)?.Contains("부정행위") == true, "폴더에 부정행위 방지 프로그램");
            Facts.Shielded = p => p == 51; Is(hard(P(51, "app", 1)) != null, "보호된 프로세스"); Facts.Shielded = p => false;
            string soft(PInfo p, HashSet<int> s) => Guard.Check(p.Name, new List<PInfo> { p }, s, 0, 0, false).Soft;
            Is(soft(P(50, "player", 1), new HashSet<int> { 50 })?.StartsWith("소리") == true, "소리 내는 앱은 빼 둠"); Is(soft(P(50, "player", 1), null) != null, "소리를 확인하지 못하면 빼 둠"); Is(soft(P(50, "chrome", 1), new HashSet<int>())?.StartsWith("브라우저") == true, "브라우저는 빼 둠"); Is(soft(P(50, "app", 1), new HashSet<int>()) == null, "보통 앱");
            var st = P(50, "app", 1); st.Path = @"X:\Lib\steamapps\common\Foo\foo.exe"; Is(soft(st, new HashSet<int>()) == "게임", "게임 폴더");
        }

        // ── 예산 ──
        static void BudgetTest()
        {
            var said = new List<string>(); Action<string, string> on = (t0, m) => said.Add(m); Acts.Notice += on;
            Budgets.ResetForTest(); Procs.DryRun = false; var t = new DateTime(2026, 3, 10, 12, 0, 0);
            Budgets.Set("App.exe", 1000, "tell"); Budgets.ResetForTest(); Eq(Budgets.List.Count, 1, "저장 · 다시 읽기"); Eq(Budgets.List[0].App, "App", "이름만");
            var big = new List<PInfo> { P(1000, "app", 700), P(1001, "app", 700) }; var small = new List<PInfo> { P(1000, "app", 500) };
            var o = Fake(big);
            Budgets.Tick(t, big); Budgets.Tick(t.AddSeconds(50), big); Eq(said.Count, 0, "1분은 기다림"); Budgets.Tick(t.AddSeconds(61), big); Eq(said.Count, 1, "넘으면 한 번"); Budgets.Tick(t.AddMinutes(20), big); Eq(said.Count, 1, "같은 일로 또 알리지 않음"); Eq(o.Log.Count, 0, "알리기만은 건드리지 않음"); Eq(Budgets.List[0].Today, 1, "오늘 횟수");
            Budgets.Tick(t.AddMinutes(21), small); Is(Budgets.List[0].Over == null, "내려가면 처음부터");
            Budgets.Set("app", 1000, "trim"); Budgets.Tick(t, big); Budgets.Tick(t.AddSeconds(61), big); Eq(string.Join(",", o.Log), "trim 1000,trim 1001", "작업 집합 비우기"); Eq(Acts.List.Count, 1, "한 일에 적음");
            int fg = 1001; o = Fake(big); Facts.Foreground = () => fg; Budgets.Set("app", 1000, "low"); said.Clear();
            Budgets.Tick(t, big); Budgets.Tick(t.AddSeconds(61), big); Eq(o.Log.Count, 0, "쓰는 창은 미룸"); Is(said.Count == 1 && said[0].Contains("건드리지 않았습니다"), "미뤘다고 말함");
            fg = 0; Budgets.Tick(t.AddSeconds(100), big); Eq(o.Prio[1000], 1u, "뒤로 가면 낮춤"); Is(File.Exists(Path.Combine(Tmp, "undo.tsv")), "되돌릴 값을 적어 둠");
            var more = big.Concat(new[] { P(1002, "app", 300) }).ToList(); Budgets.Tick(t.AddSeconds(110), more); Eq(o.Prio[1002], 1u, "새로 뜬 프로세스도"); Procs.Fake = () => more;
            Budgets.Tick(t.AddMinutes(5), small.Concat(new[] { P(1002, "app", 10) }).ToList()); Eq(o.Prio[1000], 5u, "내려가면 되돌림"); Eq(o.Prio[1002], 5u, "새로 뜬 것도 되돌림"); Is(!File.Exists(Path.Combine(Tmp, "undo.tsv")), "되돌릴 것이 없으면 지움");
            o.Prio[1000] = 3; Budgets.Set("app", 1000, "low"); Procs.Fake = () => big; Budgets.Tick(t, big); Budgets.Tick(t.AddSeconds(61), big); Eq(o.Prio[1000], 1u, "다시 낮춤"); Budgets.Remove("app"); Eq(o.Prio[1000], 3u, "예산을 지우면 원래 값(3)으로"); Eq(Budgets.List.Count, 0, "지움");
            // 갑자기 꺼짐: 다음에 켤 때 되돌림
            o.Prio[1001] = 5; var a = Acts.Lower("app", big, "시험"); Is(a != null && o.Prio[1001] == 1u, "낮춤"); Acts.List.Clear(); Eq(Acts.Leftovers(), 2, "남은 것 되돌림"); Eq(o.Prio[1000], 3u, "원래 값"); Eq(Acts.Leftovers(), 0, "한 번만");
            File.WriteAllLines(Path.Combine(Tmp, "undo.tsv"), new[] { "1000\t1\t5\tapp", "junk", "1001\tx\t9" }); o.Log.Clear(); Eq(Acts.Leftovers(), 0, "PID 가 다른 프로그램에 다시 쓰였으면 건드리지 않음"); Eq(o.Log.Count, 0, "깨진 줄");
            Eq(Budgets.Suggest("app", new List<DayData> { Build(t, 0, 100, i => (i < 98 ? 1000 : 5000, 1, 1)) }), 1200, "추천은 튀는 값을 무시"); Eq(Budgets.Suggest("app", new List<DayData> { Build(t, 0, 10, i => (1000, 1, 1)) }), 0, "기록이 모자라면 추천 없음");
            Acts.Notice -= on;
        }

        // ── 잠재우기 (가짜) ──
        static void SleepPlan()
        {
            var now = new DateTime(2026, 3, 10, 15, 0, 0); var st = now.AddHours(-5);
            var ps = new List<PInfo> { P(1000, "notes", 300, 0, st), P(1001, "notes", 100, 0, st), P(1100, "busy", 400, 0, st), P(1200, "seen", 200, 0, st), P(1300, "ide", 900, 0, st), P(1301, "server", 50, 0, st.AddMinutes(1), 1300), P(1400, "player", 100, 0, st), P(1500, "Discord", 100, 0, st), P(1600, "front", 100, 0, st), P(1700, "open", 100, 0, st) };
            WinInfo W(int pid, bool min = true) => new WinInfo { Pid = pid, Title = "t", Min = min };
            var o = Fake(ps, 1600, 0, new HashSet<int> { 1400 }, false, new List<WinInfo> { W(1000), W(1100), W(1200), W(1300), W(1400), W(1500), W(1600, false), W(1700, false) });
            Rest.SetForTest("seen", now.AddMinutes(-3), now.AddHours(-4));
            var later = ps.Select(p => new PInfo { Pid = p.Pid, Name = p.Name, PrivateWs = p.PrivateWs, Started = p.Started, Session = p.Session, Parent = p.Parent, Path = p.Path, Cpu = p.Pid == 1100 ? 10000000 : 0 }).ToList();
            Labs.Set(Sleep.Key, true);
            var plan = Sleep.Plan(ps, later, 1.5, now, out int skip);
            Eq(string.Join(",", plan.Where(x => x.Pick).Select(x => x.Name)), "notes", "쉬는 앱만 골라 둠"); Eq(skip, 2, "뺀 앱 (Discord · 앞 창)"); Nap N(string n) => plan.First(x => x.Name == n);
            Is(N("busy").Busy && N("busy").Note().Contains("일하는 중"), "일하는 앱"); Is(N("ide").Kids && !N("ide").Pick, "다른 프로그램을 켜 둔 앱"); Is(N("player").V.Soft != null, "소리"); Is(N("open").Note().Contains("최소화되어 있지 않음"), "보이는 창"); Is(N("seen").Note().StartsWith("3분째"), N("seen").Note()); Is(N("notes").Note().StartsWith("적어도 240분째"), N("notes").Note());
            Eq(Sleep.Put("notes", now), null, "재움"); Eq(o.Frozen.Count, 2, "프로세스 모두"); Is(o.Log.Contains("trim 1000"), "RAM 에서 내림"); Eq(Sleep.Plan(ps, later, 1.5, now, out _).Count(x => x.Name == "notes"), 0, "자는 앱은 목록에 없음");
            Sleep.Watch(now); Eq(o.Frozen.Count, 2, "그대로"); Facts.Foreground = () => 1001; Sleep.Watch(now); Eq(o.Frozen.Count, 0, "다시 열면 깨어남"); Is(!Sleep.Any, "목록에서 빠짐");
            Is(Sleep.Put("notes", now) != null, "쓰는 창은 재우지 않음"); Facts.Foreground = () => 0;
            Sleep.Put("notes", now); Sleep.Watch(now.AddHours(3.1)); Eq(o.Frozen.Count, 0, "3시간이 지나면 깨움");
            Sleep.Put("notes", now); Facts.Poked = () => new HashSet<int> { 1001 }; Sleep.Watch(now); Eq(o.Frozen.Count, 0, "멈춘 창을 건드리면 깨움"); Facts.Poked = () => new HashSet<int>();
            Sleep.Put("notes", now); Facts.NoFront = () => true; Sleep.Watch(now); Sleep.Watch(now); Eq(o.Frozen.Count, 2, "잠깐은 기다림"); Sleep.Watch(now); Eq(o.Frozen.Count, 0, "앞 창이 계속 없으면 모두 깨움"); Facts.NoFront = () => false;
            o.Deny.Add(1001); Is(Sleep.Put("notes", now) != null, "하나라도 안 되면 실패"); Eq(o.Frozen.Count, 0, "반만 잠든 채로 두지 않음"); o.Deny.Clear();
            Sleep.Put("notes", now); Sleep.Put("seen", now); Eq(Sleep.WakeAll("끝"), 2, "모두 깨우기"); Eq(o.Frozen.Count, 0, "모두 깨어남");
            Labs.Set(Sleep.Key, false); Is(Sleep.Put("notes", now) != null && o.Frozen.Count == 0, "꺼져 있으면 재우지 않음"); Rest.Tick(now, ps);
        }

        static void PrepTest()
        {
            var said = new List<string>(); Action<string, string> on = (t0, m) => said.Add(m); Acts.Notice += on;
            var now = new DateTime(2026, 3, 10, 15, 0, 0); var ps = new List<PInfo> { P(1000, "big", 2000), P(1100, "mid", 1000), P(1200, "small", 400), P(1300, "chrome", 3000), P(1400, "tiny", 20), P(1500, "explorer", 500) };
            int fg = 0, full = 0; var o = Fake(ps); Facts.Foreground = () => fg; Facts.Fullscreen = () => full;
            var plan = Prep.Plan(ps, 6000, 8000, out long need); Eq(need, 2000L, "모자란 만큼"); Eq(string.Join(",", plan.Select(x => x.Name + (x.Pick ? "*" : ""))), "big*,mid*,small,chrome", "모자란 만큼만, 브라우저는 빼 둠"); Eq(Prep.Plan(ps, 9000, 8000, out need).Count(x => x.Pick), 0, "넉넉하면 고르지 않음");
            Eq(Prep.Do(new[] { "big", "mid", "explorer" }, now), 2, "explorer 는 시켜도 하지 않음"); Eq(o.Prio[1000], 1u, "낮춤"); Is(!o.Prio.ContainsKey(1500), "explorer 그대로"); Is(Prep.Active, "준비됨");
            fg = 1100; Prep.Tick(now.AddSeconds(2), ps); Eq(o.Prio[1100], 5u, "다시 쓰는 앱은 바로 되돌림"); Eq(o.Prio[1000], 1u, "나머지는 그대로");
            var with = ps.Concat(new[] { P(1900, "Game", 5000, 0, now) }).ToList(); fg = full = 1900; Prep.Tick(now.AddMinutes(1), with); Eq(Prep.Game, "Game", "게임을 알아봄"); full = 0; fg = 0; Prep.Tick(now.AddMinutes(2), with); Is(Prep.Active, "잠깐 나와도 그대로");
            Prep.Tick(now.AddMinutes(60), ps); Is(!Prep.Active && o.Prio[1000] == 5u, "끝나면 되돌림"); Is(said.Count == 1 && said[0].Contains("Game"), "알림");
            Prep.Do(new[] { "big" }, now); Prep.Tick(now.AddHours(3.1), ps); Is(!Prep.Active && o.Prio[1000] == 5u, "게임이 안 켜지면 3시간 뒤 되돌림"); Acts.Notice -= on;
        }

        // ── 영어 표: 새 파일의 한국어 글자가 모두 번역되어 있는지 ──
        static void English()
        {
            string src = Path.GetDirectoryName(Self); while (src != null && !File.Exists(Path.Combine(src, "src", "Day.cs"))) src = Path.GetDirectoryName(src);
            if (src == null) { Console.WriteLine("  (소스가 없어 건너뜀)"); return; }
            var keys = new HashSet<string>(File.ReadAllLines(Path.Combine(src, "src", "i18n_en.tsv")).Concat(File.ReadAllLines(Path.Combine(src, "src", "Kit", "kit.i18n_en.tsv"))).Where(l => l.Contains('\t')).Select(l => l.Substring(0, l.IndexOf('\t'))));
            var miss = new List<string>();
            foreach (var f in new[] { "Day.cs", "Acts.cs", "Sleep.cs", "Views.cs", "DemoData.cs", "MainForm.cs", "Program.cs", "FirstRun.cs", "Extras.cs", "Labs2.cs", "Procs.cs" })
            {
                string p = Path.Combine(src, "src", f); if (!File.Exists(p)) continue;
                foreach (var l in File.ReadAllLines(p))
                {
                    if (l.TrimStart().StartsWith("//") || l.Contains("Kit.Log(") && !l.Contains("I18n")) continue;
                    foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(l, "\"((?:[^\"\\\\]|\\\\.)*)\""))
                    {
                        string s = m.Groups[1].Value; int at = m.Index; if (!System.Text.RegularExpressions.Regex.IsMatch(s, "[가-힣]") || keys.Contains(s)) continue;
                        string before = l.Substring(0, at); if (before.Contains("Kit.Log(") || before.Contains("///") || System.Text.RegularExpressions.Regex.IsMatch(before, @"(DescKo|UpdateKo) = $|Wake(All)?\([^)]*$|Log\([^)]*$")) continue;
                        if (s == "프리셋: ") continue;   // 저장하는 말 (보일 때 통째로 번역)
                        miss.Add(f + ": " + s);
                    }
                }
            }
            foreach (var m in miss.Distinct()) Console.WriteLine("  번역 없음 " + m); Eq(miss.Distinct().Count(), 0, "번역 빠짐");
        }

        // ── 실제 동작: 여기서 띄운 작은 프로세스로만 ──
        static int Dummy(string[] a)
        {
            int mb = int.Parse(a[1]); string beat = a[2]; var keep = new List<byte[]>(); for (int i = 0; i < mb; i++) { var b = new byte[1 << 20]; for (int k = 0; k < b.Length; k += 4096) b[k] = 1; keep.Add(b); }
            var end = DateTime.UtcNow.AddMinutes(2); long n = 0;
            while (DateTime.UtcNow < end) { try { File.WriteAllText(beat, (++n).ToString()); } catch { } Thread.Sleep(50); }
            GC.KeepAlive(keep); return 0;
        }
        /// <summary>재우고 우선순위를 낮춘 채로 기다림 (시험이 강제로 끝냄)</summary>
        static int Holder(string[] a)
        {
            Procs.Fake = null; Acts.Root = a[2]; int pid = int.Parse(a[1]); var p = Procs.Snapshot().First(x => x.Pid == pid);
            Acts.Lower(p.Name, new List<PInfo> { p }, "test"); var h = Freezer.Freeze(pid); File.WriteAllText(Path.Combine(a[2], "held"), h == null ? "no" : "yes");
            Thread.Sleep(60000); GC.KeepAlive(h); return 0;
        }
        static Process Run(string args, string exe = null) => Process.Start(new ProcessStartInfo(exe ?? Self, args) { UseShellExecute = false, CreateNoWindow = true });
        static long Beat(string f) { for (int i = 0; i < 40; i++) { try { if (long.TryParse(File.ReadAllText(f), out var n)) return n; } catch { } Thread.Sleep(20); } return -1; }
        static bool Moves(string f, int ms = 700) { long a = Beat(f); Thread.Sleep(ms); return Beat(f) > a; }

        static void Real()
        {
            Procs.Fake = null; Acts.Ops = new WinOps(); Acts.List.Clear();
            var snd = Sound.Active(); Is(snd != null, "소리 세션을 읽음"); Console.WriteLine("  관리자 " + Kit.IsAdmin + " · 소리 내는 프로세스 " + (snd?.Count ?? -1) + "개 · 재우기 지원 " + Freezer.Supported);
            string beat = Path.Combine(Tmp, "beat"); string exe = Path.Combine(Path.GetDirectoryName(Self), "mudummy.exe"); File.Copy(Self, exe, true); var d = Run("--dummy 120 \"" + beat + "\"", exe);
            try
            {
                for (int i = 0; i < 100 && Beat(beat) < 5; i++) Thread.Sleep(50);
                PInfo Me() => Procs.Snapshot().First(x => x.Pid == d.Id);
                var p = Me(); Is(p.PrivateWs > 110 * M, "작은 프로세스가 메모리를 씀"); Is(Moves(beat), "움직임"); Is(!Facts0.Shielded(d.Id), "보통 프로세스"); Is(Facts0.Shielded(4), "System 은 보호됨");
                Is(Acts.Trim("dummy", new List<PInfo> { p }, "test") == 1 && Me().PrivateWs < 60 * M, "작업 집합 비우기");
                Eq(Acts.Ops.GetPriority(d.Id), 5u, "우선순위 읽기"); var a = Acts.Lower("dummy", new List<PInfo> { p }, "test"); Eq(Acts.Ops.GetPriority(d.Id), 1u, "낮춤"); Eq(Acts.Undo(a), 1, "되돌림"); Eq(Acts.Ops.GetPriority(d.Id), 5u, "원래 값");
                // 예산 · 게임 앞 준비를 진짜 프로세스에
                Facts.Foreground = () => 0; Facts.Fullscreen = () => 0; Facts.Sounding = () => new HashSet<int>(); Facts.Shielded = Facts0.Shielded; Thread.Sleep(200);
                foreach (var _ in new[] { 0 }) { Eq(Prep.Do(new[] { "mudummy" }, DateTime.Now), 1, "게임 앞 준비 (진짜)"); Eq(Acts.Ops.GetPriority(d.Id), 1u, "낮춤"); Prep.End(null); Eq(Acts.Ops.GetPriority(d.Id), 5u, "되돌림"); }
                Budgets.ResetForTest(); Budgets.Set("mudummy", 64, "low"); var big = Procs.Snapshot().Where(x => x.Pid == d.Id).ToList(); big[0].PrivateWs = 200 * M; var t0 = DateTime.Now; Budgets.Tick(t0, big); Budgets.Tick(t0.AddSeconds(61), big); Eq(Acts.Ops.GetPriority(d.Id), 1u, "예산을 넘어 낮춤 (진짜)"); Budgets.Remove("mudummy"); Eq(Acts.Ops.GetPriority(d.Id), 5u, "예산을 지우면 되돌림 (진짜)");
                if (!Freezer.Supported) { Console.WriteLine("  (이 Windows 는 재우기를 지원하지 않아 건너뜀)"); return; }
                using (var h = Freezer.Freeze(d.Id)) { Is(h != null, "재우기"); Thread.Sleep(200); Is(!Moves(beat), "멈춤"); }
                Thread.Sleep(200); Is(Moves(beat), "깨어남");
                var hd = Run("--holder " + d.Id + " \"" + Tmp + "\""); string held = Path.Combine(Tmp, "held"); for (int i = 0; i < 100 && !File.Exists(held); i++) Thread.Sleep(50); Thread.Sleep(100);
                Is(!Moves(beat), "다른 프로세스가 재움"); hd.Kill(); hd.WaitForExit(); Thread.Sleep(300);
                Is(Moves(beat), "재운 쪽이 강제로 꺼져도 저절로 깨어남"); Eq(Acts.Ops.GetPriority(d.Id), 1u, "우선순위는 남음"); Eq(Acts.Leftovers(), 1, "다음에 켤 때 되돌림"); Eq(Acts.Ops.GetPriority(d.Id), 5u, "원래 값으로");
            }
            finally { try { d.Kill(); } catch { } }
        }
        /// <summary>가짜로 바꾸기 전의 진짜 함수</summary>
        static class Facts0 { public static readonly Func<int, bool> Shielded = Facts.Shielded; }
        static Runner() { System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(Facts0).TypeHandle); }
    }
}
