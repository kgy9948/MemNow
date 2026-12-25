// 스크린샷(--shot)용 지어낸 자료. 진짜 프로세스 · 기록은 읽지 않음
using System;
using System.Collections.Generic;
using System.Linq;

namespace MemNow
{
    static class DemoData
    {
        const long M = 1L << 20;
        static readonly (string n, int mb, int commit, int count, string shape)[] Apps =
        {
            ("chrome", 3180, 4300, 24, "work"), ("Code", 1240, 1900, 11, "work"), ("ExampleApp", 860, 1420, 1, "leak"), ("Discord", 520, 760, 6, "flat"), ("PhotoStudio", 940, 2600, 2, "noon"),
            ("Spotify", 310, 480, 5, "flat"), ("explorer", 240, 330, 1, "flat"), ("Notes", 190, 260, 2, "flat"), ("MailBox", 260, 420, 3, "work"), ("Slides", 420, 610, 1, "noon"), ("dwm", 180, 420, 1, "flat"), ("svchost", 640, 900, 62, "flat"), ("SyncTool", 120, 300, 1, "leak"),
        };
        static double Shape(string s, double h, int seed)
        {
            double wob = 1 + 0.05 * Math.Sin(h * 3 + seed) + 0.03 * Math.Sin(h * 11 + seed * 2);
            if (s == "work") return wob * (h < 9 ? 0.25 : h < 11 ? 0.45 + (h - 9) * 0.1 : h < 13 ? 0.68 : h < 14 ? 0.55 : 0.6 + 0.4 * Math.Min(1, (h - 14) / 2));
            if (s == "noon") return wob * (h < 13 ? 0.02 : 0.9);
            if (s == "leak") return 0.62 + 0.38 * h / 16 + 0.05 * Math.Abs(Math.Sin(h * 5 + seed));
            return wob * 0.97;
        }
        public static void Install()
        {
            var now = DateTime.Now; var boot = now.Date.AddHours(-30); int k = 0;
            Procs.Fake = () =>
            {
                var l = new List<PInfo>(); int pid = 1000;
                foreach (var a in Apps) for (int i = 0; i < a.count; i++) l.Add(new PInfo { Pid = pid += 4, Name = a.n, PrivateWs = a.mb * M / a.count, WorkingSet = a.mb * M * 13 / 10 / a.count, Commit = a.commit * M / a.count, Session = a.n == "svchost" ? 0 : Facts.MySession, Started = boot, Threads = 12, Handles = 300, Path = a.n == "svchost" || a.n == "dwm" || a.n == "explorer" ? Environment.GetFolderPath(Environment.SpecialFolder.Windows) + "\\" + a.n + ".exe" : @"X:\Apps\" + a.n + ".exe" });
                return l;
            };
            Mem.Fake = () => new MemStatus { Total = 32L << 30, Available = 12600 * M, InUse = (32L << 30) - 12600 * M, Standby = 8900 * M, Free = 3700 * M, Modified = 310 * M, Compressed = 420 * M, Cache = 9100 * M, CommitTotal = 24300 * M, CommitLimit = 38900 * M, KernelPaged = 880 * M, KernelNonpaged = 640 * M, Processes = 119, Threads = 2310, Handles = 98200 };
            var made = new Dictionary<DateTime, DayData>();
            Day.Fake = day =>
            {
                if (made.TryGetValue(day, out var have)) return have;
                var d = made[day] = new DayData { Date = day }; long m0 = Day.ToMin(day); int until = day < now.Date ? 24 * 60 : (int)now.TimeOfDay.TotalMinutes; if (day < now.Date.AddDays(-1)) return d;
                double t0 = Math.Max(6, now.TimeOfDay.TotalHours); bool today = day == now.Date;
                for (int m = today ? 5 : 8 * 60; m < until; m += 5)
                {
                    // 오늘은 언제 찍어도 같은 모양이 되게 지금을 16시로 맞춰 늘림
                    double h = today ? m / 60.0 * 16 / t0 : m / 60.0; long sum = 0; k = 0;
                    foreach (var a in Apps) { double f = Shape(a.shape, h, ++k); if (f < 0.05) continue; if (!d.Apps.TryGetValue(a.n, out var l)) d.Apps[a.n] = l = new List<DayPoint>(); if (!today && a.shape == "leak") continue; l.Add(new DayPoint { Min = m0 + m, Priv = (int)(a.mb * f), Commit = (int)(a.commit * f), Count = Math.Max(1, (int)Math.Round(a.count * (a.shape == "work" ? f : 1))) }); sum += (int)(a.mb * f); }
                    d.Sys.Add(new SysPoint { Min = m0 + m, Used = (int)(sum + 11200), Total = 32768, Commit = (int)(sum * 1.4 + 11000) });
                }
                return d;
            };
            Photo Before(int minutes, string note, params (string n, double f, int count)[] ch)
            {
                var ps = Procs.Fake(); var l = new List<PInfo>();
                foreach (var g in ps.GroupBy(p => p.Name)) { var c = ch.FirstOrDefault(x => x.n == g.Key); int n = c.n == null ? g.Count() : c.count; double f = c.n == null ? 1 : c.f; long tot = g.Sum(p => p.PrivateWs), com = g.Sum(p => p.Commit); for (int i = 0; i < n; i++) l.Add(new PInfo { Pid = 5000 + l.Count, Name = g.Key, PrivateWs = (long)(tot * f / n), Commit = (long)(com * (f < 1 ? f : 1) / n) }); }
                var st = Mem.Fake(); long dUsed = ps.Sum(p => p.PrivateWs) - l.Sum(p => p.PrivateWs); st.InUse -= dUsed; st.CommitTotal -= dUsed; return Photo.From(now.AddMinutes(-minutes), st, l, note);
            }
            Photos.DemoAdd(Before(95, "일 시작", ("chrome", 0.35, 9), ("PhotoStudio", 0, 0), ("Slides", 0, 0), ("Code", 0.6, 8), ("ExampleApp", 0.86, 1)));
            Photos.DemoAdd(Before(24, NowKit.I18n.T("사진 편집 전"), ("chrome", 0.72, 17), ("PhotoStudio", 0, 0), ("Notes", 1.9, 2), ("ExampleApp", 0.93, 1), ("Spotify", 1.4, 5)));
            Budgets.Save(new List<Budget> { new Budget { App = "chrome", Mb = 3000, Act = "tell", Today = 2, Day = now.Date }, new Budget { App = "Discord", Mb = 900, Act = "trim", Day = now.Date } });
            Acts.List.Add(new Act { Time = now.AddMinutes(-12), App = "MailBox", What = "메모리 우선순위 낮추기", Why = NowKit.I18n.T("직접 고름"), Prio = new List<(int, DateTime, uint)> { (1, now, 5) } });
            Facts.Foreground = () => 0; Facts.Fullscreen = () => 0; Facts.Sounding = () => new HashSet<int>(Procs.Fake().Where(p => p.Name == "Spotify").Select(p => p.Pid)); Facts.Shielded = p => false;
            Facts.Windows = () => Procs.Fake().GroupBy(p => p.Name).Where(g => g.Key != "svchost" && g.Key != "dwm" && g.Key != "SyncTool").Select(g => new WinInfo { Pid = g.First().Pid, Title = g.Key, Min = g.Key != "chrome" && g.Key != "Code" }).ToList();
            Rest.SetForTest("chrome", now.AddMinutes(-2), now.AddHours(-3)); Rest.SetForTest("Slides", now.AddMinutes(-52), now.AddHours(-3)); Rest.SetForTest("Code", now.AddMinutes(-6), now.AddHours(-3));
        }
    }
}
