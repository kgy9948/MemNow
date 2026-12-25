using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using NowKit;

namespace MemNow
{
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            Kit.Meta = new AppMeta
            {
                Name = "MemUp", OldNames = new[] { "MemNow" }, Repo = "kgy9948/MemUp", Brand = Color.FromArgb(0x0B, 0x74, 0x70), BrandDark = Color.FromArgb(0x10, 0xA7, 0xA1),
                DescKo = "메모리 정보 · 정리 · 누수 감지", DescEn = "Memory info, cleanup and leak detection",
                UpdateKo = "메모리 정리와 누수 감시가 몇 초 멈췄다가, 다시 열리면 이어집니다.",
                UpdateEn = "Memory cleanup and leak detection pause for a few seconds and resume when the app reopens.",
                NeedsAdmin = true, ExtraThemes = false, Cli = true, TrayArg = "--autostart admin-uac",
                Auto = new AutoStartSpec
                {
                    Notes = { ["normal"] = "사용률 표시 · 메모리 경고 · 누수 감지만 됩니다. 정리와 제한은 꺼져 있습니다.", ["admin-quiet"] = "정리 · 제한 · 자동 정리까지 모두 됩니다. 확인 창은 뜨지 않습니다 (지금 한 번만 확인).", ["admin-notify"] = "모두 되고, 켜졌다고 알림을 한 번 보여 줍니다.", ["admin-uac"] = "허용하면 모두 됩니다. 취소하면 켜지지 않습니다." },
                    Testing = true, NoBoot = "로그인하기 전에는 정리하거나 지켜볼 앱이 없어서 MemUp 에는 이 방식이 없습니다.", OldRun = a => "admin-uac",
                },
            };
            if (Updater.HandleApplyUpdate(args)) return 0;
            if (AutoStart.Handle(args, out int ac)) return ac;
            if (args.Length > 0 && args[0] == "--unregister") return Unregister();
            if (args.Length >= 2 && args[0] == "--shot") { DevShot.Run(args, () => { MainForm.Demo(); return new MainForm(); }, (f, k) => { if (int.TryParse(Environment.GetEnvironmentVariable("MEMUP_SHOT_SCROLL"), out int y)) MainForm.DemoScroll(f, y); }); return 0; }
            if (args.Length >= 2 && args[0] == "--wizard-shot") { FirstRun.Shot(args); return 0; }
            if (args.Length > 0 && !args[0].StartsWith("--")) return CliMain(args);
            if (args.Length > 0 && (args[0] == "--help" || args[0] == "-h" || args[0] == "/?")) return CliMain(new[] { "help" });
            var auto = AutoStart.Begin(args);
            if (AutoStart.Gate(args, auto, true)) return 0;
            if (!Kit.SingleInstance()) return 0;
            MainForm.Started = auto;
            FirstRun.Init();   // 설정 파일이 이미 있으면 (업데이트) 첫 실행 마법사를 띄우지 않음 — 무엇이 설정을 쓰기 전에
            Acts.Leftovers();   // 지난번에 갑자기 꺼져서 낮춘 채로 남은 메모리 우선순위
            Monitor.Start();
            try { Kit.RunGui(() => new MainForm()); }
            finally { Sleep.WakeAll("MemUp 끝"); Prep.End(null); Acts.UndoAll(); Day.Flush(); }
            return Kit.ExitCode;
        }

        /// <summary>제거할 때: 자동 실행(작업 · 보호된 복사본)과 실험실이 바꾼 Windows 설정을 원래대로. 관리자 확인은 한 번만</summary>
        static int Unregister()
        {
            if (!Kit.IsAdmin && SysTweaks.All.Any(t => SysTweaks.HasBackup(t) && !SysTweaks.CanWrite(t))) { AutoStart.RemoveRun(); if (Kit.RelaunchElevated("--unregister", true)) return 0; }
            bool ok = AutoStart.RemoveAll();
            foreach (var e in SysTweaks.RevertAll()) { Kit.Log("제거: 실험실 되돌리기 실패 — " + e); ok = false; }
            return ok ? 0 : 1;
        }

        static int CliMain(string[] argv)
        {
            Cli.Begin();
            var a = Cli.Parse(argv);
            string cmd = a[0].ToLowerInvariant(); a.RemoveAt(0);
            try
            {
                switch (cmd)
                {
                    case "status": return Status();
                    case "modules": return ModulesCmd();
                    case "top": return Top(a);
                    case "clean": return Clean(a);
                    case "leaks": return Leaks(a);
                    case "limit": return Limit(a);
                    case "trim": return Trim(a);
                    case "alert": return AlertCmd(a);
                    case "history": return HistoryCmd(a);
                    case "exclude": return ExcludeCmd(a);
                    case "export": return ExportCmd(a);
                    case "pagefile": return PageFileCmd();
                    case "labs": return LabsCmd(a);
                    case "photo": return PhotoCmd(a);
                    case "why": return WhyCmd(a);
                    case "day": return DayCmd(a);
                    case "forecast": return ForecastCmd();
                    case "budget": return BudgetCmd(a);
                    case "autostart": return AutoStart.Cli(a);
                    case "update": return Updater.Command(a);
                    case "version": Cli.Out("MemUp " + Kit.Version); return 0;
                    case "help": case "-h": case "--help": case "/?": Help(); return 0;
                    default: Cli.Err(I18n.F("알 수 없는 명령: {0}", cmd)); Help(); return 2;
                }
            }
            catch (Exception ex) { Cli.ProgressEnd(); Cli.Err(ex.GetBaseException().Message); return 1; }
        }

        static void Help()
        {
            Cli.Out("MemUp " + Kit.Version + " — " + I18n.T("메모리 정보 · 정리 · 누수 감지"));
            Cli.Out("");
            Cli.Out(I18n.T("사용법: memup <명령> [옵션] [--json] [-q] [-y]"));
            Cli.Out("");
            foreach (var (u, d) in new[] {
                ("status", "메모리 사용량 · 구성 (대기 · 수정됨 · 여유는 관리자 터미널에서)"),
                ("modules", "RAM 모듈 · 슬롯 · 속도 · 제조사 · 제품명"),
                ("top [--n 20] [--all]", "메모리를 많이 쓰는 앱 (--all: 프로세스마다)"),
                ("clean [--light|--standby|--all]", "정리 (관리자): 가볍게 · 대기 메모리 · 모두 (기본 --standby)"),
                ("trim <이름|PID>", "그 앱의 작업 집합 비우기"),
                ("leaks [--watch 300]", "지정한 초 동안 지켜보고 꾸준히 느는 앱 찾기"),
                ("limit list | add <exe> <MB> [--hard|--low] | remove <exe>", "제한 규칙 (MemUp 창이 켜져 있을 때 적용)"),
                ("alert status|on|off|<80-95>|check", "메모리 경고 (MemUp 이 켜져 있을 때 알림). check: 지금 기준을 넘는지 확인"),
                ("history [--n 20]", "정리 기록 (수동 · 프리셋 · 명령 줄 · 실험 기능)"),
                ("exclude list | add <exe> | remove <exe>", "자동 정리 제외 앱 (프리셋 · 실험 기능이 건드리지 않음)"),
                ("export <파일.csv>", "프로세스 메모리 목록을 CSV 로 저장"),
                ("photo take [--note <이름>] | list | compare [번호] [번호] | remove <번호>", "전후 사진: 지금 모습을 남기고, 지금이나 다른 사진과 비교 (번호는 list 에 나오는 것)"),
                ("why [앱]", "왜 이만큼 쓰는지 한 줄로 (앱을 안 주면 PC 전체)"),
                ("day <앱> [--days 1-14]", "5분마다 모은 하루 기록 (MemUp 이 켜져 있을 때 쌓임)"),
                ("forecast", "누수 예보 (추정): 최근 7일 기록에서 바닥이 계속 오르는 앱"),
                ("budget list | add <exe> <MB> [--trim|--low] | remove <exe>", "앱 예산: 넘으면 알림 (MemUp 이 켜져 있을 때)"),
                ("pagefile", "페이지 파일 (가상 메모리) 크기 · 사용량 · 최고"),
                (AutoStart.CliHelp, "Windows 와 함께 켜기 (관리자 방식은 확인 창이 한 번 뜸)"),
                ("labs [list|revert]", "실험실 시스템 튜닝 상태 · 바꾼 Windows 설정을 모두 원래대로 (제거할 때도 자동)") })
            { Cli.Out("  " + u); Cli.Out("      " + I18n.T(d)); }
        }

        /// <summary>메모리 경고 설정. status 는 종료 코드 0 = 켜짐, 1 = 꺼짐. check 는 지금 기준을 넘으면 1</summary>
        static int AlertCmd(List<string> a)
        {
            string sub = a.Count > 0 ? a[0].ToLowerInvariant() : "status";
            if (sub == "on" || sub == "off") Alerts.On = sub == "on";
            else if (int.TryParse(sub.TrimEnd('%'), out var pc))
            {
                if (pc < 50 || pc > 99) { Cli.Err(I18n.T("기준은 50 ~ 99 (%) 사이로 주세요.")); return 2; }
                Alerts.Percent = pc; Alerts.On = true;
            }
            else if (sub == "check")
            {
                var ps = Procs.Snapshot(); var s = Mem.Status();
                string msg = null; Alerts.Fired += m => msg = m;
                Alerts.Tick(s, ps);
                Cli.Out(msg ?? I18n.F("기준({0}%) 아래입니다 — 지금 {1}%", Alerts.Percent, (int)Math.Round(s.UsedRatio * 100)));
                return msg != null ? 1 : 0;
            }
            else if (sub != "status") { Cli.Err(I18n.F("알 수 없는 명령: {0}", a[0])); return 2; }
            Cli.Out(I18n.F("메모리 경고: {0} (기준 {1}%)", Alerts.On ? I18n.T("켜짐") : I18n.T("꺼짐"), Alerts.Percent));
            return Alerts.On ? 0 : 1;
        }

        static int HistoryCmd(List<string> a)
        {
            int n = int.TryParse(Cli.Opt(a, "--n"), out var nn) ? nn : 20;
            var h = History.Read(n);
            if (Cli.Json) { Cli.JsonOut(h.Select(x => new Dictionary<string, object> { ["time"] = x.Time.ToString("yyyy-MM-ddTHH:mm:ss"), ["source"] = x.Source, ["freed"] = x.Freed, ["availableAfter"] = x.After, ["done"] = x.Done }).ToList()); return 0; }
            if (h.Count == 0) { Cli.Out(I18n.T("아직 정리한 기록이 없습니다.")); return 0; }
            Cli.Table(new[] { I18n.T("시각"), I18n.T("방식"), I18n.T("확보"), I18n.T("한 일") }, h.Select(x => (IList<string>)new[] { x.Time.ToString("yyyy-MM-dd HH:mm"), I18n.T(x.Source), Kit.Size(x.Freed), History.DoneText(x.Done) }));
            return 0;
        }

        static int ExcludeCmd(List<string> a)
        {
            string sub = a.Count > 0 ? a[0].ToLowerInvariant() : "list";
            if (sub == "add" && a.Count >= 2) { bool ok = Exclusions.Add(a[1]); Cli.Out(ok ? I18n.F("제외 추가: {0}", Exclusions.Norm(a[1])) : I18n.F("이미 있습니다: {0}", Exclusions.Norm(a[1]))); return 0; }
            if (sub == "remove" && a.Count >= 2) { bool ok = Exclusions.Remove(a[1]); Cli.Out(ok ? I18n.F("제외 삭제: {0}", Exclusions.Norm(a[1])) : I18n.F("목록에 없습니다: {0}", Exclusions.Norm(a[1]))); return ok ? 0 : 3; }
            if (sub != "list") { Help(); return 2; }
            var l = Exclusions.List;
            if (Cli.Json) { Cli.JsonOut(l.Select(x => (object)x).ToList()); return 0; }
            Cli.Out(l.Count == 0 ? I18n.T("제외 앱이 없습니다.") : string.Join("\n", l.Select(x => x + ".exe")));
            return 0;
        }

        static int ExportCmd(List<string> a)
        {
            if (a.Count == 0) { Cli.Err(I18n.T("저장할 파일 경로를 주세요 (예: memup export procs.csv)")); return 2; }
            string file = System.IO.Path.GetFullPath(a[0]);
            int n = Export.Csv(file, Procs.Snapshot());
            Cli.Out(I18n.F("프로세스 {0}개를 저장했습니다: {1}", n, file));
            return 0;
        }

        /// <summary>실험실 시스템 튜닝: list = 상태, revert = 바꾼 값을 모두 원래대로 (관리자 값이 있으면 UAC)</summary>
        static int LabsCmd(List<string> a)
        {
            string sub = a.Count > 0 ? a[0].ToLowerInvariant() : "list";
            if (sub == "revert")
            {
                if (!SysTweaks.AnyBackup) { if (!Cli.Quiet) Cli.Out(I18n.T("실험실이 바꾼 Windows 설정이 없습니다.")); return 0; }
                if (SysTweaks.All.Any(t => SysTweaks.HasBackup(t) && !SysTweaks.CanWrite(t)))
                {
                    if (!Cli.Quiet) Cli.Out(I18n.T("관리자 권한으로 되돌립니다 (UAC)…"));
                    if (Kit.RelaunchElevated("labs revert -q", true)) Thread.Sleep(700);   // 설정 파일을 다시 읽도록 (0.5초 캐시)
                }
                var fails = SysTweaks.RevertAll();
                foreach (var e in fails) Cli.Err(e);
                if (fails.Count == 0 && !Cli.Quiet) Cli.Out(I18n.T("실험실이 바꾼 Windows 설정을 모두 원래대로 되돌렸습니다."));
                return fails.Count == 0 ? 0 : 1;
            }
            if (sub != "list") { Cli.Err(I18n.F("알 수 없는 명령: {0}", a[0])); return 2; }
            if (Cli.Json) { Cli.JsonOut(SysTweaks.All.Select(t => new Dictionary<string, object> { ["id"] = t.Id, ["changed"] = SysTweaks.HasBackup(t), ["applied"] = SysTweaks.IsApplied(t) }).ToList()); return 0; }
            Cli.Table(new[] { I18n.T("실험 기능"), I18n.T("상태"), I18n.T("바꾸는 값") }, SysTweaks.All.Select(t => (IList<string>)new[] { I18n.T(t.Name), SysTweaks.HasBackup(t) ? I18n.T(SysTweaks.IsApplied(t) ? "켜짐 (되돌릴 수 있음)" : "켜짐 (지금 값이 다름)") : I18n.T("꺼짐"), string.Join("; ", t.Vals.Select(v => v.Name + "=" + v.Value)) }));
            return 0;
        }

        static int PhotoCmd(List<string> a)
        {
            string sub = a.Count > 0 ? a[0].ToLowerInvariant() : "list"; var all = Photos.List();
            Photo At(string s) => int.TryParse(s, out int i) && i >= 1 && i <= all.Count ? all[i - 1] : null;
            if (sub == "take") { var p = Photos.Take(DateTime.Now, Mem.Status(), Procs.Snapshot(), Cli.Opt(a, "--note", "")); if (Cli.Json) Cli.JsonOut(new Dictionary<string, object> { ["id"] = p.Id, ["apps"] = p.Apps.Count }); else Cli.Out(I18n.F("사진을 남겼습니다: {0}", p.Label)); return 0; }
            if (sub == "list")
            {
                if (Cli.Json) { Cli.JsonOut(all.Select((p, i) => new Dictionary<string, object> { ["number"] = i + 1, ["id"] = p.Id, ["time"] = p.Time.ToString("yyyy-MM-ddTHH:mm:ss"), ["note"] = p.Note, ["used"] = p.Used }).ToList()); return 0; }
                if (all.Count == 0) { Cli.Out(I18n.T("남긴 사진이 없습니다. memup photo take 로 찍으세요.")); return 0; }
                Cli.Table(new[] { "#", I18n.T("시각"), I18n.T("사용 중"), I18n.T("이름") }, all.Select((p, i) => (IList<string>)new[] { (i + 1).ToString(), p.Time.ToString("yyyy-MM-dd HH:mm"), Kit.Size(p.Used), p.Note })); return 0;
            }
            if (sub == "remove" && a.Count >= 2) { var p = At(a[1]); if (p == null || !Photos.Remove(p.Id)) { Cli.Err(I18n.F("그런 사진이 없습니다: {0}", a[1])); return 3; } Cli.Out(I18n.F("지웠습니다: {0}", p.Label)); return 0; }
            if (sub != "compare") { Help(); return 2; }
            var x = At(a.Count >= 2 ? a[1] : "1"); var y = a.Count >= 3 ? At(a[2]) : Photo.From(DateTime.Now, Mem.Status(), Procs.Snapshot());
            if (x == null || y == null) { Cli.Err(I18n.T("비교할 사진이 없습니다. memup photo list 로 번호를 확인하세요.")); return 3; }
            if (y.Time < x.Time) { var z = x; x = y; y = z; }
            var d = Photos.Compare(x, y);
            if (Cli.Json) { Cli.JsonOut(new Dictionary<string, object> { ["from"] = x.Time.ToString("yyyy-MM-ddTHH:mm:ss"), ["to"] = y.Time.ToString("yyyy-MM-ddTHH:mm:ss"), ["usedChange"] = y.Used - x.Used, ["apps"] = d.Select(q => new Dictionary<string, object> { ["name"] = q.Name, ["before"] = q.A, ["after"] = q.B, ["change"] = q.Delta, ["processesBefore"] = q.CountA, ["processesAfter"] = q.CountB }).ToList() }); return 0; }
            string Sign(long v) => (v < 0 ? "-" : "+") + Kit.Size(Math.Abs(v));
            Cli.Out(x.Label + "  →  " + (a.Count >= 3 ? y.Label : I18n.T("지금")) + "   " + Sign(y.Used - x.Used));
            Cli.Table(new[] { I18n.T("이름"), I18n.T("그때"), I18n.T("나중"), I18n.T("달라진 만큼"), I18n.T("왜") }, d.Select(q => (IList<string>)new[] { q.Name, Kit.Size(q.A), Kit.Size(q.B), Sign(q.Delta), q.Reason() }));
            return 0;
        }

        static int WhyCmd(List<string> a)
        {
            var ps = Procs.Snapshot(); var td = Day.Load(DateTime.Today); string s;
            if (a.Count == 0) s = Why.Pc(Mem.Status(), ps, td, DateTime.Now);
            else { string n = Exclusions.Norm(a[0]); var g = ps.Where(p => string.Equals(p.Name, n, StringComparison.OrdinalIgnoreCase)).ToList(); if (g.Count == 0) { Cli.Err(I18n.F("찾지 못했습니다: {0}", a[0])); return 3; } s = Why.App(n, g, td, null, DateTime.Now); }
            if (Cli.Json) Cli.JsonOut(new Dictionary<string, object> { ["why"] = s }); else Cli.Out(s); return 0;
        }

        static int DayCmd(List<string> a)
        {
            int days = int.TryParse(Cli.Opt(a, "--days"), out int dn) ? Math.Max(1, Math.Min(Day.KeepDays, dn)) : 1; if (a.Count == 0) { Cli.Err(I18n.T("앱 이름을 먼저 적으세요 (예: chrome).")); return 2; }
            string n = Exclusions.Norm(a[0]); var pts = Day.LoadRange(DateTime.Today, days).SelectMany(d => d.Of(n)).ToList();
            if (Cli.Json) { Cli.JsonOut(pts.Select(p => new Dictionary<string, object> { ["time"] = Day.ToTime(p.Min).ToString("yyyy-MM-ddTHH:mm"), ["privateMb"] = p.Priv, ["commitMb"] = p.Commit, ["processes"] = p.Count }).ToList()); return 0; }
            if (pts.Count == 0) { Cli.Out(I18n.F("{0} 의 기록이 없습니다.", n)); return 3; }
            Cli.Table(new[] { I18n.T("시각"), I18n.T("메모리"), I18n.T("커밋"), I18n.T("개수") }, pts.Select(p => (IList<string>)new[] { Day.ToTime(p.Min).ToString("MM-dd HH:mm"), p.Priv + " MB", p.Commit + " MB", p.Count.ToString() })); return 0;
        }

        static int ForecastCmd()
        {
            var st = Mem.Status(); var l = Forecasts.Make(Day.LoadRange(DateTime.Today, 7), (st.CommitLimit - st.CommitTotal) >> 20, new HashSet<string>(Procs.Snapshot().Select(p => p.Name), StringComparer.OrdinalIgnoreCase));
            if (Cli.Json) { Cli.JsonOut(l.Select(f => new Dictionary<string, object> { ["name"] = f.Name, ["estimate"] = true, ["mbPerHour"] = Math.Round(f.Rate, 1), ["low"] = Math.Round(f.Low, 1), ["high"] = Math.Round(f.High, 1), ["commitMb"] = f.NowMb, ["hoursWatched"] = Math.Round(f.Hours, 1), ["samples"] = f.Samples, ["hoursToLimit"] = f.LimitSoon < 0 ? null : (object)Math.Round(f.LimitSoon, 1) }).ToList()); return 0; }
            if (l.Count == 0) { Cli.Out(I18n.T("바닥이 계속 오르는 앱이 없거나 기록이 모자랍니다 (켜 둔 채로 세 시간 넘게 필요).")); return 0; }
            Cli.Table(new[] { I18n.T("이름"), I18n.T("시간마다"), I18n.T("이대로면"), I18n.T("근거") }, l.Select(f => (IList<string>)new[] { f.Name, "+" + f.Rate.ToString("0") + " MB", Forecasts.Outlook(f), Forecasts.Basis(f) })); Cli.Out(I18n.T("추정이라 빗나갈 수 있습니다.")); return 0;
        }

        static int BudgetCmd(List<string> a)
        {
            string sub = a.Count > 0 ? a[0].ToLowerInvariant() : "list";
            if (sub == "add" && a.Count >= 3)
            {
                string act = Cli.Flag(a, "--trim") ? "trim" : Cli.Flag(a, "--low") ? "low" : "tell"; if (a.Count < 3 || !int.TryParse(a[2], out int mb) || mb < 64) { Cli.Err(I18n.T("예산(MB)을 64 이상으로 주세요.")); return 2; }
                Budgets.Set(a[1], mb, act); Cli.Out(I18n.F("예산을 정했습니다: {0} {1} MB", Exclusions.Norm(a[1]), mb)); return 0;
            }
            if (sub == "remove" && a.Count >= 2) { bool ok = Budgets.Remove(a[1]); if (ok) Cli.Out(I18n.F("예산을 지웠습니다: {0}", Exclusions.Norm(a[1]))); else Cli.Err(I18n.F("그 앱의 예산이 없습니다: {0}", Exclusions.Norm(a[1]))); return ok ? 0 : 3; }
            if (sub != "list") { Help(); return 2; }
            var ps = Procs.Snapshot(); long Now(Budget b) => ps.Where(p => string.Equals(p.Name, b.App, StringComparison.OrdinalIgnoreCase)).Sum(p => p.PrivateWs);
            if (Cli.Json) { Cli.JsonOut(Budgets.List.Select(b => new Dictionary<string, object> { ["app"] = b.App, ["mb"] = b.Mb, ["action"] = b.Act, ["now"] = Now(b) }).ToList()); return 0; }
            if (Budgets.List.Count == 0) { Cli.Out(I18n.T("정해 둔 예산이 없습니다.")); return 0; }
            Cli.Table(new[] { I18n.T("앱"), I18n.T("예산 (MB)"), I18n.T("지금"), I18n.T("넘으면") }, Budgets.List.Select(b => (IList<string>)new[] { b.App, b.Mb.ToString(), Kit.Size(Now(b)), I18n.T(Budgets.ActNames[Array.IndexOf(Budgets.ActIds, b.Act)]) })); return 0;
        }

        static int PageFileCmd()
        {
            Mem.Status();
            var pf = PageFiles.Read();
            if (Cli.Json) { Cli.JsonOut(pf.Select(x => new Dictionary<string, object> { ["path"] = x.Path, ["size"] = x.Size, ["inUse"] = x.InUse, ["peak"] = x.Peak }).ToList()); return 0; }
            if (pf.Count == 0) { Cli.Out(I18n.T("페이지 파일이 없습니다. 커밋 한도가 RAM 크기에 묶여 RAM 이 남아 있어도 '메모리 부족' 오류가 날 수 있습니다.")); return 0; }
            Cli.Table(new[] { I18n.T("파일"), I18n.T("크기"), I18n.T("사용"), I18n.T("최고") }, pf.Select(x => (IList<string>)new[] { x.Path, Kit.Size(x.Size), Kit.Size(x.InUse), Kit.Size(x.Peak) }));
            return 0;
        }

        static int Status()
        {
            Procs.Snapshot();
            var s = Mem.Status();
            if (Cli.Json) { Cli.JsonOut(new Dictionary<string, object> { ["total"] = s.Total, ["available"] = s.Available, ["inUse"] = s.InUse, ["standby"] = s.Standby, ["modified"] = s.Modified, ["free"] = s.Free, ["compressed"] = s.Compressed, ["cache"] = s.Cache, ["commit"] = s.CommitTotal, ["commitLimit"] = s.CommitLimit, ["load"] = s.Load }); return 0; }
            var rows = new List<IList<string>>
            {
                new[] { I18n.T("사용 중"), Kit.Size(s.InUse) + " / " + Kit.Size(s.Total) + "  (" + (int)Math.Round(s.UsedRatio * 100) + "%)" },
                new[] { I18n.T("사용 가능"), Kit.Size(s.Available) },
            };
            if (s.Standby >= 0) { rows.Add(new[] { I18n.T("대기 (캐시)"), Kit.Size(s.Standby) }); rows.Add(new[] { I18n.T("수정됨"), Kit.Size(s.Modified) }); rows.Add(new[] { I18n.T("여유"), Kit.Size(s.Free) }); }
            if (s.Compressed >= 0) rows.Add(new[] { I18n.T("압축됨"), Kit.Size(s.Compressed) });
            rows.Add(new[] { I18n.T("커밋"), Kit.Size(s.CommitTotal) + " / " + Kit.Size(s.CommitLimit) });
            rows.Add(new[] { I18n.T("캐시"), Kit.Size(s.Cache) });
            Cli.Table(new[] { "", "" }, rows);
            if (s.Standby < 0) Cli.Out(I18n.T("(대기 · 수정됨 · 여유는 관리자 터미널에서 볼 수 있습니다)"));
            return 0;
        }

        static int ModulesCmd()
        {
            var r = Modules.Read();
            if (Cli.Json) { Cli.JsonOut(new Dictionary<string, object> { ["slots"] = r.Slots, ["maxCapacity"] = r.MaxCapacity, ["modules"] = r.Modules.Where(m => !m.Empty).Select(m => new Dictionary<string, object> { ["slot"] = m.Slot, ["bank"] = m.Bank, ["capacity"] = m.Capacity, ["type"] = m.Type, ["speed"] = m.Speed, ["configured"] = m.Configured, ["maker"] = m.Maker, ["part"] = m.Part, ["voltageMv"] = m.VoltageMv }).ToList() }); return 0; }
            if (r.Error != null) Cli.Err(r.Error);
            Cli.Table(new[] { I18n.T("슬롯"), I18n.T("용량"), I18n.T("종류"), I18n.T("속도 (정격/실제)"), I18n.T("제조사"), I18n.T("제품명") },
                r.Modules.Select(m => (IList<string>)(m.Empty ? new[] { I18n.T("(빈 슬롯)"), "", "", "", "", "" } : new[] { m.Slot, Kit.Size(m.Capacity), m.Type, m.Speed + "/" + (m.Configured > 0 ? m.Configured : m.Speed), m.Maker, m.Part })));
            Cli.Out(I18n.F("합계 {0} · 슬롯 {1}/{2} · {3}", Kit.Size(r.Total), r.Used, r.Slots, I18n.T(r.Channel)));
            return 0;
        }

        static int Top(List<string> a)
        {
            int n = int.TryParse(Cli.Opt(a, "--n"), out var nn) ? nn : 20; bool all = Cli.Flag(a, "--all");
            var ps = Procs.Snapshot();
            var rows = all ? ps.Select(p => (p.Name, p.Pid.ToString(), p.PrivateWs, p.Commit, p.WorkingSet)).ToList()
                           : ps.GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase).Select(g => (g.Key, g.Count() > 1 ? "×" + g.Count() : g.First().Pid.ToString(), g.Sum(x => x.PrivateWs), g.Sum(x => x.Commit), g.Sum(x => x.WorkingSet))).ToList();
            rows = rows.OrderByDescending(x => x.Item3).Take(n).ToList();
            if (Cli.Json) { Cli.JsonOut(rows.Select(x => new Dictionary<string, object> { ["name"] = x.Item1, ["pid"] = x.Item2, ["private"] = x.Item3, ["commit"] = x.Item4, ["workingSet"] = x.Item5 }).ToList()); return 0; }
            Cli.Table(new[] { I18n.T("이름"), all ? "PID" : I18n.T("PID · 개수"), I18n.T("메모리"), I18n.T("커밋"), I18n.T("작업 집합") }, rows.Select(x => (IList<string>)new[] { x.Item1, x.Item2, Kit.Size(x.Item3), Kit.Size(x.Item4), Kit.Size(x.Item5) }));
            return 0;
        }

        static int Clean(List<string> a)
        {
            if (!Cli.NeedAdmin()) return 5;
            bool light = Cli.Flag(a, "--light"), all = Cli.Flag(a, "--all");
            var r = all ? Mem.Clean(true, true, true, false, true, true, "CLI") : light ? Mem.Clean(false, false, true, true, false, false, "CLI") : Mem.Clean(false, false, true, false, false, false, "CLI");
            if (Cli.Json) { Cli.JsonOut(new Dictionary<string, object> { ["freed"] = r.Freed, ["before"] = r.Before, ["after"] = r.After, ["done"] = r.Done.ToList() }); return 0; }
            Cli.Out(I18n.F("{0} 확보 · {1}", Kit.Size(r.Freed), string.Join(" · ", r.Done.Select(I18n.T))));
            return r.Done.Length > 0 ? 0 : 1;
        }

        static int Trim(List<string> a)
        {
            if (a.Count == 0) { Cli.Err("이름이나 PID 를 주세요."); return 2; }
            var ps = Procs.Snapshot();
            var hit = int.TryParse(a[0], out var pid) ? ps.Where(p => p.Pid == pid).ToList() : ps.Where(p => string.Equals(p.Name, a[0].Replace(".exe", ""), StringComparison.OrdinalIgnoreCase)).ToList();
            if (hit.Count == 0) { Cli.Err(I18n.F("찾지 못했습니다: {0}", a[0])); return 3; }
            int n = hit.Count(p => Procs.Trim(p.Pid));
            Cli.Out(I18n.F("{0}개 중 {1}개 비움", hit.Count, n));
            return n > 0 ? 0 : 1;
        }

        static int Leaks(List<string> a)
        {
            int sec = int.TryParse(Cli.Opt(a, "--watch"), out var w) ? w : 300;
            var end = DateTime.Now.AddSeconds(sec);
            while (true)
            {
                var ps = Procs.Snapshot();
                Procs.Record(ps, Mem.Status(), true);
                if (DateTime.Now >= end) break;
                Cli.Progress(I18n.F("관찰 중… {0}초 남음", (int)(end - DateTime.Now).TotalSeconds));
                Thread.Sleep(Math.Min(10000, Math.Max(1000, sec * 1000 / 12)));
            }
            Cli.ProgressEnd();
            var leaks = Procs.Leaks(Math.Min(5, sec / 60.0 * 0.8), 1, 20L << 20);
            if (Cli.Json) { Cli.JsonOut(leaks.Select(l => new Dictionary<string, object> { ["name"] = l.Name, ["pid"] = l.Pid, ["mbPerMin"] = Math.Round(l.MbPerMin, 2), ["start"] = l.Start, ["now"] = l.Now, ["minutes"] = Math.Round(l.Minutes, 1), ["r2"] = Math.Round(l.R2, 3) }).ToList()); return 0; }
            if (leaks.Count == 0) { Cli.Out(I18n.F("{0}초 동안 꾸준히 늘어나는 앱이 없습니다.", sec)); return 0; }
            Cli.Table(new[] { I18n.T("이름"), "PID", "MB/min", I18n.T("처음 → 지금"), "R²" }, leaks.Select(l => (IList<string>)new[] { l.Name, l.Pid.ToString(), l.MbPerMin.ToString("0.0"), Kit.Size(l.Start) + " → " + Kit.Size(l.Now), l.R2.ToString("0.00") }));
            return 0;
        }

        static int Limit(List<string> a)
        {
            string sub = a.Count > 0 ? a[0].ToLowerInvariant() : "list";
            if (sub == "list")
            {
                if (Cli.Json) { Cli.JsonOut(Procs.Rules.Select(r => new Dictionary<string, object> { ["exe"] = r.Exe, ["mode"] = r.Mode, ["mb"] = r.Mb }).ToList()); return 0; }
                if (Procs.Rules.Count == 0) { Cli.Out("규칙이 없습니다."); return 0; }
                Cli.Table(new[] { "exe", I18n.T("방식"), "MB" }, Procs.Rules.Select(r => (IList<string>)new[] { r.Exe, r.Mode, r.Mode == "low" ? "" : r.Mb.ToString() }));
                return 0;
            }
            if (sub == "add" && a.Count >= 2)
            {
                bool hard = Cli.Flag(a, "--hard"), low = Cli.Flag(a, "--low");
                string exe = a[1]; if (!exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) exe += ".exe";
                int mb = a.Count >= 3 && int.TryParse(a[2], out var m) ? m : 0;
                if (!low && mb < 16) { Cli.Err("상한(MB)을 16 이상으로 주세요."); return 2; }
                Procs.Rules.RemoveAll(r => string.Equals(r.Exe, exe, StringComparison.OrdinalIgnoreCase));
                Procs.Rules.Add(new Rule { Exe = exe, Mode = hard ? "hard" : low ? "low" : "ws", Mb = mb });
                Procs.SaveRules();
                Cli.Out(I18n.F("규칙 추가: {0}", exe));
                return 0;
            }
            if (sub == "remove" && a.Count >= 2)
            {
                string exe = a[1]; if (!exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) exe += ".exe";
                int n = Procs.Rules.RemoveAll(r => string.Equals(r.Exe, exe, StringComparison.OrdinalIgnoreCase));
                Procs.SaveRules();
                Cli.Out(n > 0 ? I18n.F("규칙 삭제: {0}", exe) : I18n.F("규칙이 없습니다: {0}", exe));
                return n > 0 ? 0 : 3;
            }
            Help(); return 2;
        }
    }
}
