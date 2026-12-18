// 1.2.0 실험실 2차
//  · 시스템 튜닝 (레지스트리): 🧪 커널 메모리 고정 · 🧪 Edge 미리 실행 끄기 · 🧪 백그라운드 앱 끄기
//    바꾸기 전 원래 값(값이 없었는지 · 키가 없었는지까지)을 설정 lab.<이름>.backup 에 저장하고, 끄면 정확히 되돌린다.
//    '실험실 › 모두 되돌리기' 버튼, `memnow labs revert`, 제거할 때(setup.ini cleanup.exec) 되돌림.
//  · 🧪 최소화 앱 비우기 · 🧪 페이징 경고 (시스템은 건드리지 않음)
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;
using NowKit;

namespace MemNow
{
    public sealed class RegVal
    {
        public bool Machine; public string Key, Name; public int Value;
        public RegVal(bool machine, string key, string name, int value) { Machine = machine; Key = key; Name = name; Value = value; }
        public override string ToString() => (Machine ? "HKLM\\" : "HKCU\\") + Key + " : " + Name + " = " + Value;
    }

    public sealed class SysTweak
    {
        public string Id, Name, Desc, Warn;
        public bool Reboot, Typed;
        public RegVal[] Vals;
        public bool Machine => Vals.Any(v => v.Machine);
    }

    /// <summary>시스템 튜닝 실험 기능. 원래 값 백업 → 적용 → 끄면 정확히 복원</summary>
    public static class SysTweaks
    {
        /// <summary>시험용: null 이 아니면 모든 값을 HKCU\&lt;Root&gt;\... 아래로 바꿔 씀</summary>
        public static string Root;
        /// <summary>백업 저장소 (기본 = 앱 설정). 시험 때 바꿔 끼움</summary>
        public static Func<string, string> Load = k => Kit.Get(k, "");
        public static Action<string, string> Store = (k, v) => Kit.Set(k, string.IsNullOrEmpty(v) ? null : v);

        const string MM = @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management";
        public const string KernelRam = "lab.kernelram", EdgeBoost = "lab.edgeboost", BgApps = "lab.bgapps";

        public static readonly SysTweak[] All =
        {
            new SysTweak
            {
                Id = KernelRam, Name = "커널 메모리 고정", Reboot = true, Typed = true,
                Desc = "Windows 커널 · 드라이버 코드를 디스크(페이지 파일)로 내보내지 않고 RAM 에 둡니다. 오래 쉬었다 돌아올 때나 메모리를 많이 쓸 때 끊김이 줄 수 있습니다 (RAM 16 GB 이상 권장, 다시 시작 후 적용).",
                Warn = "이 기능은 Windows 시스템 설정(레지스트리)을 바꿉니다.\n\n바꾸는 값:\nHKLM\\SYSTEM\\CurrentControlSet\\Control\\Session Manager\\Memory Management\n  DisablePagingExecutive = 1 (DWORD)\n\n생길 수 있는 문제: 커널 · 드라이버가 쓰는 RAM(보통 수백 MB)을 다른 앱이 쓸 수 없게 됩니다. RAM 이 적은 PC 에서는 오히려 느려질 수 있고, 다시 시작해야 적용됩니다.\n\n되돌리는 법: 이 기능을 끄거나 실험실 › 모두 되돌리기 (또는 명령 줄 memnow labs revert). 바꾸기 전 값을 저장해 두었다가 그대로 되돌리며, 되돌린 뒤에도 다시 시작해야 적용됩니다.",
                Vals = new[] { new RegVal(true, MM, "DisablePagingExecutive", 1) },
            },
            new SysTweak
            {
                Id = EdgeBoost, Name = "Edge 미리 실행 끄기",
                Desc = "Microsoft Edge 의 '시작 부스트'와 '창을 닫은 뒤에도 백그라운드 실행'을 끕니다. Edge 를 쓰지 않을 때 늘 떠 있던 msedge 프로세스(수백 MB)가 사라집니다. Edge 를 다시 열면 적용.",
                Warn = "이 기능은 Windows 시스템 설정(Edge 정책 레지스트리)을 바꿉니다.\n\n바꾸는 값:\nHKLM\\SOFTWARE\\Policies\\Microsoft\\Edge\n  StartupBoostEnabled = 0 (DWORD)\n  BackgroundModeEnabled = 0 (DWORD)\n\n생길 수 있는 문제: Edge 첫 실행이 조금 느려지고, Edge 를 닫으면 확장 프로그램 · 웹 알림도 멈춥니다. Edge 설정에 '조직에서 관리하는 브라우저' 표시가 나오고 이 두 항목을 Edge 안에서 바꿀 수 없게 됩니다.\n\n되돌리는 법: 이 기능을 끄거나 실험실 › 모두 되돌리기 (또는 memnow labs revert). 원래 값이 없었으면 값과 MemNow 가 만든 키까지 지웁니다.",
                Vals = new[] { new RegVal(true, @"SOFTWARE\Policies\Microsoft\Edge", "StartupBoostEnabled", 0), new RegVal(true, @"SOFTWARE\Policies\Microsoft\Edge", "BackgroundModeEnabled", 0) },
            },
            new SysTweak
            {
                Id = BgApps, Name = "백그라운드 앱 끄기",
                Desc = "Microsoft Store 앱(날씨 · 휴대폰과 연결 · 메일 등)이 창을 열지 않았을 때 백그라운드에서 돌지 못하게 해 메모리 · 배터리를 아낍니다 (현재 사용자만).",
                Warn = "이 기능은 Windows 사용자 설정(레지스트리)을 바꿉니다.\n\n바꾸는 값:\nHKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\BackgroundAccessApplications\n  GlobalUserDisabled = 1 (DWORD)\nHKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\Search\n  BackgroundAppGlobalToggle = 0 (DWORD)\n\n생길 수 있는 문제: Store 앱의 알림 · 동기화 · 라이브 타일이 앱을 열 때까지 멈춥니다 (휴대폰과 연결 · 메일 알림 등). Windows 버전에 따라 효과가 작을 수 있습니다.\n\n되돌리는 법: 이 기능을 끄거나 실험실 › 모두 되돌리기 (또는 memnow labs revert). 바꾸기 전 값으로 정확히 되돌립니다.",
                Vals = new[] { new RegVal(false, @"Software\Microsoft\Windows\CurrentVersion\BackgroundAccessApplications", "GlobalUserDisabled", 1), new RegVal(false, @"Software\Microsoft\Windows\CurrentVersion\Search", "BackgroundAppGlobalToggle", 0) },
            },
        };

        public static SysTweak Find(string id) => All.FirstOrDefault(x => x.Id == id);
        static string BK(SysTweak t) => t.Id + ".backup";
        public static bool HasBackup(SysTweak t) => Load(BK(t)).Length > 0;
        public static bool AnyBackup => All.Any(HasBackup);
        public static bool CanWrite(SysTweak t) => Root != null || !t.Machine || Kit.IsAdmin;

        static RegistryKey Base(RegVal v) => RegistryKey.OpenBaseKey(Root != null || !v.Machine ? RegistryHive.CurrentUser : RegistryHive.LocalMachine, RegistryView.Registry64);
        static string KeyOf(RegVal v) => Root != null ? Root + "\\" + (v.Machine ? "HKLM\\" : "HKCU\\") + v.Key : v.Key;

        /// <summary>지금 값: "nokey" (키 없음) · "absent" (값 없음) · "dword:N" · "other:종류"</summary>
        public static string Read(RegVal v)
        {
            using (var b = Base(v)) using (var k = b.OpenSubKey(KeyOf(v)))
            {
                if (k == null) return "nokey";
                if (!k.GetValueNames().Contains(v.Name, StringComparer.OrdinalIgnoreCase)) return "absent";
                var kind = k.GetValueKind(v.Name);
                if (kind != RegistryValueKind.DWord) return "other:" + kind;
                return "dword:" + Convert.ToInt32(k.GetValue(v.Name));
            }
        }

        public static bool IsApplied(SysTweak t) { try { return t.Vals.All(v => Read(v) == "dword:" + v.Value); } catch { return false; } }

        /// <summary>원래 값을 저장한 뒤 바꿈. 성공하면 null, 실패하면 이유 (실패하면 바꾼 것을 되돌림)</summary>
        public static string Apply(SysTweak t)
        {
            if (!CanWrite(t)) return I18n.T("관리자 권한이 필요합니다");
            try
            {
                if (!HasBackup(t))
                {
                    var olds = t.Vals.Select(Read).ToList();
                    int bad = olds.FindIndex(o => o.StartsWith("other:"));
                    if (bad >= 0) return I18n.F("{0} 값이 DWORD 가 아니라서 건드리지 않았습니다", t.Vals[bad].Name);
                    Store(BK(t), string.Join("|", olds));   // 바꾸기 전에 먼저 저장
                    Kit.Log("실험실 백업 " + t.Id + " = " + string.Join("|", olds));
                }
                foreach (var v in t.Vals)
                    using (var b = Base(v)) using (var k = b.CreateSubKey(KeyOf(v), true)) k.SetValue(v.Name, v.Value, RegistryValueKind.DWord);
                if (!IsApplied(t)) { Revert(t); return I18n.T("값을 썼지만 확인되지 않아 되돌렸습니다"); }
                Kit.Log("실험실 적용 " + t.Id + ": " + string.Join(", ", t.Vals.Select(x => x.ToString())));
                return null;
            }
            catch (Exception ex) { try { if (HasBackup(t)) Revert(t); } catch { } return ex.GetBaseException().Message; }
        }

        /// <summary>저장해 둔 원래 값으로 정확히 되돌림 (없던 값은 지우고, 없던 키는 비어 있으면 지움). 성공하면 null</summary>
        public static string Revert(SysTweak t)
        {
            string bk = Load(BK(t));
            if (bk.Length == 0) return null;   // 바꾼 적 없음
            if (!CanWrite(t)) return I18n.T("관리자 권한이 필요합니다");
            var olds = bk.Split('|');
            if (olds.Length != t.Vals.Length) return I18n.T("백업이 손상되어 되돌릴 수 없습니다");
            var errs = new List<string>();
            // 값 먼저, 키는 나중에 (같은 키에 값이 여러 개일 수 있음)
            for (int i = 0; i < t.Vals.Length; i++)
            {
                var v = t.Vals[i]; string o = olds[i];
                try
                {
                    using (var b = Base(v)) using (var k = b.OpenSubKey(KeyOf(v), true))
                    {
                        if (k == null) continue;
                        if (o.StartsWith("dword:")) k.SetValue(v.Name, int.Parse(o.Substring(6)), RegistryValueKind.DWord);
                        else k.DeleteValue(v.Name, false);   // absent · nokey
                    }
                }
                catch (Exception ex) { errs.Add(v.Name + ": " + ex.GetBaseException().Message); }
            }
            for (int i = 0; i < t.Vals.Length; i++)
            {
                if (olds[i] != "nokey") continue;
                var v = t.Vals[i];
                try
                {
                    using (var b = Base(v))
                    {
                        bool empty;
                        using (var k = b.OpenSubKey(KeyOf(v))) empty = k != null && k.ValueCount == 0 && k.SubKeyCount == 0;
                        if (empty) b.DeleteSubKey(KeyOf(v), false);
                    }
                }
                catch (Exception ex) { errs.Add(v.Key + ": " + ex.GetBaseException().Message); }
            }
            if (errs.Count > 0) return string.Join("\n", errs);
            for (int i = 0; i < t.Vals.Length; i++)
            {
                string now = Read(t.Vals[i]), want = olds[i];
                bool same = now == want || (want == "nokey" && now == "absent");   // 다른 값이 남아 있어 키를 못 지운 경우
                if (!same) return I18n.F("{0} 이(가) 원래대로 돌아오지 않았습니다 ({1} → {2})", t.Vals[i].Name, want, now);
            }
            Store(BK(t), null);
            Kit.Log("실험실 되돌림 " + t.Id + " = " + bk);
            return null;
        }

        /// <summary>바꾼 것을 모두 되돌림. 실패한 것만 돌려줌</summary>
        public static List<string> RevertAll()
        {
            var fails = new List<string>();
            foreach (var t in All.Where(HasBackup))
            {
                string e;
                try { e = Revert(t); } catch (Exception ex) { e = ex.GetBaseException().Message; }
                if (e == null) Kit.Set(t.Id, false); else fails.Add(I18n.T(t.Name) + ": " + e);
            }
            return fails;
        }
    }

    /// <summary>🧪 최소화 앱 비우기 · 🧪 페이징 경고</summary>
    public static class Labs2
    {
        public const string MinTrim = "lab.mintrim", PagingWarn = "lab.pagingwarn";
        public const int MinTrimMinutes = 10;

        delegate bool EnumProc(IntPtr h, IntPtr l);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc f, IntPtr l);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
        [DllImport("user32.dll")] static extern int GetWindowTextLength(IntPtr h);
        [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h, out int pid);

        /// <summary>창이 있는 앱마다 '모든 창이 최소화됨' 여부</summary>
        public static Dictionary<int, bool> WindowStates()
        {
            var d = new Dictionary<int, bool>();
            EnumWindows((h, l) =>
            {
                if (!IsWindowVisible(h) || GetWindow(h, 4 /*GW_OWNER*/) != IntPtr.Zero || GetWindowTextLength(h) == 0) return true;
                GetWindowThreadProcessId(h, out int pid);
                bool min = IsIconic(h);
                d[pid] = d.TryGetValue(pid, out var was) ? was && min : min;
                return true;
            }, IntPtr.Zero);
            return d;
        }

        static readonly Dictionary<string, DateTime> _minSince = new Dictionary<string, DateTime>();
        static readonly HashSet<string> _trimmed = new HashSet<string>();
        static DateTime _lastMin = DateTime.MinValue;
        static PerformanceCounter _pin;
        static readonly Queue<(DateTime t, double v)> _pages = new Queue<(DateTime, double)>();
        static DateTime _lastWarn = DateTime.MinValue;
        /// <summary>최근 1분 평균 디스크에서 읽어 들인 페이지/초 (-1 = 아직 모름)</summary>
        public static double PagesPerSec = -1;

        public static void Tick(MemStatus st, List<PInfo> ps)
        {
            if (Procs.DryRun) return;
            if (Labs.On(MinTrim) && Kit.IsAdmin && (DateTime.Now - _lastMin).TotalSeconds >= 30)
            {
                _lastMin = DateTime.Now;
                try { MinTick(ps); } catch (Exception ex) { Kit.Log("최소화 앱 비우기 오류: " + ex.Message); }
            }
            if (Labs.On(PagingWarn)) { try { PagingTick(st, ps); } catch (Exception ex) { Kit.Log("페이징 경고 오류: " + ex.Message); PagesPerSec = -1; } }
            else if (_pin != null) { _pin.Dispose(); _pin = null; _pages.Clear(); PagesPerSec = -1; }
        }

        // 🧪 최소화 앱 비우기: 모든 창이 10분 넘게 최소화된 앱의 작업 집합을 한 번 비움 (다시 열었다 최소화하면 또)
        static void MinTick(List<PInfo> ps)
        {
            var states = WindowStates();
            var ex = Exclusions.Set(); int self = Process.GetCurrentProcess().Id, fg = Procs.ForegroundPid();
            var seen = new HashSet<string>();
            foreach (var kv in states)
            {
                int pid = kv.Key; if (pid == self || pid == fg || pid <= 4) continue;
                var p = ps.FirstOrDefault(x => x.Pid == pid); if (p == null) continue;
                string key = pid + "@" + p.Started.Ticks;
                if (!kv.Value) { _minSince.Remove(key); _trimmed.Remove(key); continue; }
                seen.Add(key);
                if (!_minSince.ContainsKey(key)) { _minSince[key] = DateTime.Now; continue; }
                if (_trimmed.Contains(key) || ex.Contains(p.Name) || (DateTime.Now - _minSince[key]).TotalMinutes < MinTrimMinutes) continue;
                _trimmed.Add(key);
                if (Procs.Trim(pid)) Kit.Log("최소화 앱 비우기 " + p.Name + " (" + pid + ")");
            }
            foreach (var k in _minSince.Keys.Where(k => !seen.Contains(k)).ToList()) { _minSince.Remove(k); _trimmed.Remove(k); }
        }

        // 🧪 페이징 경고: 최근 1분 평균 초당 500 페이지(약 2 MB/s) 넘게 디스크에서 읽고 RAM 이 85% 넘게 차 있으면 30분에 한 번 알림
        static void PagingTick(MemStatus st, List<PInfo> ps)
        {
            if (_pin == null) { _pin = new PerformanceCounter("Memory", "Pages Input/sec", true); _pin.NextValue(); return; }
            double v = _pin.NextValue();
            var now = DateTime.Now;
            _pages.Enqueue((now, v));
            while (_pages.Count > 0 && (now - _pages.Peek().t).TotalSeconds > 60) _pages.Dequeue();
            PagesPerSec = _pages.Count >= 5 ? _pages.Average(x => x.v) : -1;
            if (PagesPerSec >= 500 && st != null && st.UsedRatio >= 0.85 && (now - _lastWarn).TotalMinutes >= 30)
            {
                _lastWarn = now;
                var top = ps.OrderByDescending(x => x.PrivateWs).FirstOrDefault();
                Labs.Raise(I18n.F("🧪 RAM 이 모자라 디스크(페이지 파일)에서 초당 {0} MB 를 읽고 있습니다. 그래서 느려질 수 있습니다. 가장 많이 쓰는 앱: {1} ({2})",
                    (PagesPerSec * 4096 / 1048576).ToString("0.0"), top?.Name ?? "-", Kit.Size(top?.PrivateWs ?? 0)));
            }
        }
    }
}
