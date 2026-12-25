// 1.9.0 다른 앱에 손대는 일은 모두 여기를 거침: 건드리면 안 되는 앱 거르기(Guard) · 한 일 적기와 되돌리기(Acts) · 앱 예산(Budgets).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using NowKit;

namespace MemNow
{
    /// <summary>실제로 앱을 건드리는 네 가지 동작. 시험에서는 가짜로 바꿔 끼움</summary>
    public interface IOps
    {
        bool Trim(int pid);
        uint GetPriority(int pid);
        bool SetPriority(int pid, uint prio);
        /// <summary>재움. 돌려받은 것을 닫으면 깨어남 (MemUp 이 갑자기 꺼져도 Windows 가 닫아 줌). 안 되면 null</summary>
        IDisposable Freeze(int pid);
    }
    public sealed class WinOps : IOps
    {
        public bool Trim(int pid) => Procs.Trim(pid);
        public uint GetPriority(int pid) => Procs.GetPriority(pid);
        public bool SetPriority(int pid, uint prio) => Procs.SetPriority(pid, prio);
        public IDisposable Freeze(int pid) => Freezer.Freeze(pid);
    }

    public sealed class WinInfo { public int Pid; public string Title; public bool Min; }

    /// <summary>지금 PC 가 어떤지 (앞 창 · 소리 · 창 목록 …). 시험에서는 바꿔 끼움</summary>
    public static class Facts
    {
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll")] static extern bool IsProcessCritical(IntPtr h, out bool critical);
        [DllImport("kernel32.dll")] static extern bool GetProcessInformation(IntPtr h, int cls, out uint info, int size);
        delegate bool EnumProc(IntPtr h, IntPtr l);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc f, IntPtr l);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int InternalGetWindowText(IntPtr h, StringBuilder sb, int n);
        [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h, out int pid);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int size);

        public static Func<int> Foreground = Procs.ForegroundPid;
        public static Func<int> Fullscreen = Labs.FullscreenPid;
        /// <summary>소리를 내거나 마이크를 쓰는 프로세스. null = 알아내지 못함 (그러면 아무것도 저절로 건드리지 않음)</summary>
        public static Func<HashSet<int>> Sounding = Sound.Active;
        public static Func<List<WinInfo>> Windows = RealWindows;
        /// <summary>Windows 가 지키는 프로세스 (꺼지면 PC 가 멈추거나 보호된 것). 열 수 없으면 true</summary>
        public static Func<int, bool> Shielded = RealShielded;
        public static readonly int Me = Process.GetCurrentProcess().Id;
        public static readonly int MySession = Process.GetCurrentProcess().SessionId;

        [DllImport("user32.dll")] static extern IntPtr HungWindowFromGhostWindow(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder sb, int n);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern IntPtr OpenInputDesktop(uint flags, bool inherit, uint access);
        [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr d);
        [DllImport("user32.dll")] static extern IntPtr GetThreadDesktop(uint tid);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetUserObjectInformation(IntPtr h, int idx, StringBuilder sb, int len, out int need);
        /// <summary>멈춰 있는 앱을 사용자가 건드린 흔적: Windows 가 응답 없는 창 대신 띄운 창(Ghost)의 원래 주인들</summary>
        public static Func<HashSet<int>> Poked = RealPoked;
        static HashSet<int> RealPoked()
        {
            var r = new HashSet<int>(); var sb = new StringBuilder(16);
            EnumWindows((h, l) =>
            {
                sb.Clear(); if (GetClassName(h, sb, 16) == 0 || sb.ToString() != "Ghost") return true;
                try { var o = HungWindowFromGhostWindow(h); if (o != IntPtr.Zero) { GetWindowThreadProcessId(o, out int pid); r.Add(pid); } } catch (EntryPointNotFoundException) { return false; }
                return true;
            }, IntPtr.Zero);
            return r;
        }
        /// <summary>내 화면인데도 앞 창이 없음: 멈춘 창이 막 불려 나왔을 때 이렇게 보임 (잠금 화면 · 관리자 확인 창에서는 false)</summary>
        public static Func<bool> NoFront = RealNoFront;
        static string DeskName(IntPtr d) { var sb = new StringBuilder(128); return GetUserObjectInformation(d, 2 /*UOI_NAME*/, sb, 256, out _) ? sb.ToString() : null; }
        static bool RealNoFront()
        {
            if (GetForegroundWindow() != IntPtr.Zero) return false;
            var d = OpenInputDesktop(0, false, 1); if (d == IntPtr.Zero) return false;
            try { var a = DeskName(d); return a != null && a == DeskName(GetThreadDesktop(GetCurrentThreadId())); } finally { CloseDesktop(d); }
        }

        static bool RealShielded(int pid)
        {
            var h = OpenProcess(0x1000, false, pid); if (h == IntPtr.Zero) return true;
            try
            {
                if (IsProcessCritical(h, out bool c) && c) return true;
                return GetProcessInformation(h, 7 /*ProcessProtectionLevelInfo*/, out uint lv, 4) && lv != 0xFFFFFFFE /*PROTECTION_LEVEL_NONE*/;
            }
            catch { return true; }
            finally { CloseHandle(h); }
        }
        /// <summary>작업 표시줄에 나올 만한 창 (멈춘 창에 말을 걸지 않는 방법으로만 읽음)</summary>
        static List<WinInfo> RealWindows()
        {
            var r = new List<WinInfo>(); var sb = new StringBuilder(256);
            EnumWindows((h, l) =>
            {
                if (!IsWindowVisible(h) || GetWindow(h, 4) != IntPtr.Zero) return true;
                try { if (DwmGetWindowAttribute(h, 14 /*CLOAKED*/, out int ck, 4) == 0 && ck != 0) return true; } catch { }
                sb.Clear(); if (InternalGetWindowText(h, sb, 256) == 0) return true;
                GetWindowThreadProcessId(h, out int pid); r.Add(new WinInfo { Pid = pid, Title = sb.ToString(), Min = IsIconic(h) });
                return true;
            }, IntPtr.Zero);
            return r;
        }
    }

    /// <summary>건드리면 안 되는 앱 거르기. Hard = 고를 수도 없음, Soft = 기본으로 빼 두지만 사용자가 고르면 됨</summary>
    public sealed class Verdict { public string Hard, Soft; public bool Free => Hard == null && Soft == null; }

    public static class Guard
    {
        static HashSet<string> Set(string s) => new HashSet<string>(s.Split(' '), StringComparer.OrdinalIgnoreCase);
        // Windows 가 돌아가는 데 필요한 것
        static readonly HashSet<string> Sys = Set("System Registry smss csrss wininit winlogon services lsass lsaiso svchost fontdrvhost dwm explorer sihost taskhostw ctfmon conhost dllhost RuntimeBroker ShellExperienceHost StartMenuExperienceHost SearchHost SearchApp ShellHost TextInputHost ApplicationFrameHost LockApp LogonUI consent Taskmgr audiodg spoolsv WmiPrvSE SecurityHealthSystray SecurityHealthService MsMpEng NisSrv SystemSettings ChsIME osk Narrator Magnify Widgets backgroundTaskHost UserOOBEBroker WUDFHost Memory\u00A0Compression");
        // 부정행위 방지 프로그램
        static readonly HashSet<string> Ac = Set("EasyAntiCheat EasyAntiCheat_EOS EasyAntiCheat_launcher start_protected_game BEService BEService_x64 BEDaisy vgc vgtray vgm GameMon GameMon64 GameGuard xhunter1 xigncode x3 ucldr_battlegrounds_gl zksvc FACEIT faceitservice faceitclient EAAntiCheat.GameService EAAntiCheat.GameServiceLauncher ACE-Guard SGuard64 SGuardSvc64 PnkBstrA PnkBstrB nProtect npggsvc BlackCipher64 BlackCipher BlackXchg");
        static readonly string[] AcDirs = { "easyanticheat", "battleye", "gameguard", "xigncode", "anticheatexpert", "nprotect", "eaanticheat", "blackcipher", "faceit" };
        static readonly string[] GameDirs = { @"\steamapps\common\", @"\riot games\", @"\xboxgames\", @"\epic games\", @"\battle.net games\", @"\nexon\", @"\ea games\", @"\ubisoft game launcher\games\", @"\gog galaxy\games\" };
        static readonly HashSet<string> Web = Set("chrome msedge firefox whale brave opera opera_gx vivaldi iexplore librewolf waterfox arc thorium ConNet msedgewebview2");
        // 키보드 · 마우스 입력을 듣는 일이 많은 것: 재우면 PC 전체의 입력이 늦어질 수 있음
        static readonly HashSet<string> Input = Set("AutoHotkey AutoHotkey32 AutoHotkey64 AutoHotkeyU64 AutoHotkeyUX PowerToys PowerToys.KeyboardManagerEngine PowerToys.MouseUtils Discord DiscordPTB DiscordCanary steam steamwebhelper lghub lghub_agent LogiOptionsPlus logioptionsplus_agent Razer\u00A0Synapse RazerCentralService iCUE SteelSeriesGG SteelSeriesEngine XMouseButtonControl obs64 obs32 ShareX Medal Overwolf Ditto KakaoTalk Everything Playnite GameBar GameBarFTServer NVIDIA\u00A0Overlay nvcontainer RadeonSoftware mstsc TeamViewer AnyDesk Parsec parsecd reWASD joystickgremlin DS4Windows SoundSwitch EarTrumpet");
        static bool In(HashSet<string> s, string n) => s.Contains(n) || s.Contains(n.Replace(' ', '\u00A0'));
        public static bool IsWeb(string name) => In(Web, name);
        public static bool IsAntiCheat(string name) => In(Ac, name);

        public const string Loud = "소리를 내거나 마이크를 쓰는 중", LoudUnknown = "소리를 내는지 확인하지 못함";
        static readonly Dictionary<string, string> _folder = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        /// <summary>폴더로 보는 판단: "sys" Windows 안 · "ac" 부정행위 방지 프로그램이 든 게임 · "game" 게임 폴더 · "" 보통</summary>
        public static string Folder(string path)
        {
            if (string.IsNullOrEmpty(path)) return "";
            lock (_folder) if (_folder.TryGetValue(path, out var v)) return v;
            string r = "";
            try
            {
                string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows) + "\\", low = path.ToLowerInvariant();
                if (path.StartsWith(win, StringComparison.OrdinalIgnoreCase)) r = "sys";
                else
                {
                    if (GameDirs.Any(low.Contains) && !low.EndsWith("launcher.exe")) r = "game";
                    var d = Path.GetDirectoryName(path);
                    for (int i = 0; i < 4 && d != null && r != "ac"; i++)
                    {
                        string nm = Path.GetFileName(d).ToLowerInvariant();
                        if (nm == "" || nm.StartsWith("program files") || nm == "common" || nm == "programs" || nm == "games" || nm == "appdata" || nm == "local" || nm == "roaming" || nm == "desktop" || nm == "downloads") break;
                        if (Directory.Exists(d) && (Directory.EnumerateDirectories(d).Any(x => AcDirs.Any(a => Path.GetFileName(x).ToLowerInvariant().Replace(" ", "").Contains(a))) || File.Exists(Path.Combine(d, "start_protected_game.exe")))) r = "ac";
                        d = Path.GetDirectoryName(d);
                    }
                }
            }
            catch { r = "ac"; }   // 볼 수 없으면 안전하게
            lock (_folder) { if (_folder.Count > 500) _folder.Clear(); _folder[path] = r; }
            return r;
        }

        /// <summary>앱 하나(같은 이름의 프로세스들)를 건드려도 되는지. sleep = 재우기(더 엄격)</summary>
        public static Verdict Check(string name, List<PInfo> g, HashSet<int> sounding, int fg, int full, bool sleep)
        {
            var v = new Verdict();
            string path = g.Select(p => p.Path).FirstOrDefault(p => p != null);
            string f = Folder(path);
            if (g.Any(p => p.Pid == Facts.Me) || string.Equals(name, "MemUp", StringComparison.OrdinalIgnoreCase) || string.Equals(name, "MemNow", StringComparison.OrdinalIgnoreCase)) v.Hard = "MemUp 자신";
            else if (g.Any(p => p.Pid <= 4 || p.Session != Facts.MySession) || In(Sys, name) || f == "sys") v.Hard = "Windows 가 쓰는 프로그램";
            else if (In(Ac, name) || f == "ac") v.Hard = "부정행위 방지 프로그램이 지키는 게임";
            else if (g.Any(p => Facts.Shielded(p.Pid))) v.Hard = "보호되었거나 권한이 더 높은 프로그램";
            else if (full > 0 && g.Any(p => p.Pid == full)) v.Hard = "지금 전체 화면으로 쓰는 중";
            else if (fg > 0 && g.Any(p => p.Pid == fg)) v.Hard = "지금 쓰는 창";
            else if (sleep && In(Input, name)) v.Hard = "키보드 · 마우스나 화면을 지켜보는 프로그램이라 재우면 PC 가 느려질 수 있음";
            if (v.Hard != null) return v;
            if (sounding == null) v.Soft = LoudUnknown;
            else if (g.Any(p => sounding.Contains(p.Pid))) v.Soft = Loud;
            else if (Exclusions.Set().Contains(name)) v.Soft = "자동 정리 제외 목록에 있음";
            else if (f == "game") v.Soft = "게임";
            else if (In(Web, name)) v.Soft = "브라우저 (열어 둔 탭이 멈추거나 느려질 수 있음)";
            return v;
        }
    }

    /// <summary>MemUp 이 앱에 한 일 (이번에 켠 뒤). 되돌릴 수 있는 것은 바로 되돌림</summary>
    public sealed class Act
    {
        public DateTime Time; public string App, What, Why; public bool Undone;
        internal List<(int pid, DateTime started, uint old)> Prio;
        /// <summary>사용자가 직접 한 것: MemUp 을 꺼도 그대로 둠</summary>
        public bool Keep;
        public bool CanUndo => !Undone && Prio != null && Prio.Count > 0;
    }

    public static class Acts
    {
        public static IOps Ops = new WinOps();
        public static readonly List<Act> List = new List<Act>();
        public static int Version;
        /// <summary>알림으로 보낼 글 (제목, 내용)</summary>
        public static event Action<string, string> Notice;
        public static void Say(string title, string msg) => Notice?.Invoke(title, msg);

        public static string Root;
        static string UndoPath => Path.Combine(Root ?? Kit.DataDir, "undo.tsv");

        static Act Add(Act a) { lock (List) { List.Insert(0, a); while (List.Count > 60) { int i = List.FindLastIndex(x => !x.CanUndo); List.RemoveAt(i < 0 ? List.Count - 1 : i); } } Version++; return a; }

        /// <summary>작업 집합 비우기: 앱이 다시 쓰면 저절로 돌아오므로 되돌릴 것이 없음</summary>
        public static int Trim(string app, List<PInfo> g, string why)
        {
            int n = g.Count(p => Ops.Trim(p.Pid));
            if (n > 0) { Add(new Act { Time = DateTime.Now, App = app, What = "작업 집합 비우기", Why = why }); Kit.Log("작업 집합 비우기 " + app + " ×" + n + " — " + why); }
            return n;
        }

        /// <summary>메모리 우선순위 낮추기. 원래 값을 먼저 적어 둠 (MemUp 이 갑자기 꺼져도 다음에 켤 때 되돌림)</summary>
        public static Act Lower(string app, List<PInfo> g, string why, uint to = 1, bool keep = false)
        {
            var old = new List<(int, DateTime, uint)>();
            foreach (var p in g) { uint o = Ops.GetPriority(p.Pid); if (o > to) old.Add((p.Pid, p.Started, o)); }
            if (old.Count == 0) return null;
            var a = new Act { Time = DateTime.Now, App = app, What = "메모리 우선순위 낮추기", Why = why, Prio = old, Keep = keep };
            lock (List) List.Insert(0, a);
            SaveUndo();
            var done = old.Where(x => Ops.SetPriority(x.Item1, to)).ToList();
            lock (List) { List.Remove(a); if (done.Count > 0) a.Prio = done; }
            if (done.Count > 0) Add(a);
            SaveUndo();
            if (done.Count == 0) return null;
            Kit.Log("메모리 우선순위 낮추기 " + app + " ×" + done.Count + " — " + why);
            return a;
        }
        /// <summary>이미 낮춘 앱에 새로 뜬 프로세스도 같이</summary>
        public static void LowerMore(Act a, List<PInfo> g, uint to = 1)
        {
            bool any = false;
            foreach (var p in g)
            {
                if (a.Prio.Any(x => x.pid == p.Pid && x.started == p.Started)) continue;
                uint o = Ops.GetPriority(p.Pid); if (o <= to || !Ops.SetPriority(p.Pid, to)) { a.Prio.Add((p.Pid, p.Started, 0)); continue; }
                a.Prio.Add((p.Pid, p.Started, o)); any = true;
            }
            if (any) SaveUndo();
        }

        static bool Same(int pid, DateTime started, List<PInfo> ps) => ps.Any(p => p.Pid == pid && p.Started == started);
        public static int Undo(Act a, List<PInfo> ps = null)
        {
            if (a == null || a.Undone || a.Prio == null) return 0;
            ps = ps ?? Procs.Snapshot(); int n = 0;
            foreach (var (pid, st, old) in a.Prio) if (old > 0 && Same(pid, st, ps) && Ops.SetPriority(pid, old)) n++;
            a.Undone = true; Version++; SaveUndo();
            Kit.Log("되돌림 " + a.App + " ×" + n);
            return n;
        }
        public static void UndoAll() { List<Act> l; lock (List) l = List.Where(x => x.CanUndo && !x.Keep).ToList(); if (l.Count == 0) return; var ps = Procs.Snapshot(); foreach (var a in l) Undo(a, ps); }

        static void SaveUndo()
        {
            if (Procs.DryRun) return;
            try
            {
                List<string> l;
                lock (List) l = List.Where(x => x.CanUndo && !x.Keep).SelectMany(a => a.Prio.Where(p => p.old > 0).Select(p => string.Join("\t", p.pid, p.started.Ticks, p.old, a.App))).ToList();
                if (l.Count == 0) { if (File.Exists(UndoPath)) File.Delete(UndoPath); }
                else File.WriteAllLines(UndoPath, l, new UTF8Encoding(false));
            }
            catch (Exception ex) { Kit.Log("되돌리기 기록 실패: " + ex.Message); }
        }
        /// <summary>지난번에 갑자기 꺼져서 되돌리지 못한 것을 되돌림 (켤 때 한 번)</summary>
        public static int Leftovers()
        {
            try
            {
                if (!File.Exists(UndoPath)) return 0;
                var ps = Procs.Snapshot(); int n = 0;
                foreach (var l in File.ReadAllLines(UndoPath))
                {
                    var c = l.Split('\t');
                    if (c.Length >= 3 && int.TryParse(c[0], out int pid) && long.TryParse(c[1], out long tk) && uint.TryParse(c[2], out uint old) && old >= 1 && old <= 5 && ps.Any(p => p.Pid == pid && p.Started.Ticks == tk) && Ops.SetPriority(pid, old)) n++;
                }
                File.Delete(UndoPath);
                if (n > 0) Kit.Log("지난번에 낮춘 메모리 우선순위를 되돌림 ×" + n);
                return n;
            }
            catch (Exception ex) { Kit.Log("지난번 되돌리기 실패: " + ex.Message); return 0; }
        }
    }

    // ── 앱 예산 ──
    public sealed class Budget
    {
        public string App; public int Mb; public string Act = "tell";   // tell = 알리기만 · trim = 작업 집합 비우기 · low = 메모리 우선순위 낮추기 (내려가면 되돌림)
        // 지금 상태 (저장하지 않음)
        public DateTime? Over; public bool Hit, Wait; public DateTime Told, Did; public int Today; public DateTime Day; public long Now; public Act Lowered;
        public override string ToString() => App + "\t" + Mb.ToString(CultureInfo.InvariantCulture) + "\t" + Act;
        public static Budget Parse(string l) { var c = l.Split('\t'); return c.Length >= 3 && c[0] != "" && int.TryParse(c[1], out int mb) && mb > 0 && Array.IndexOf(Budgets.ActIds, c[2]) >= 0 ? new Budget { App = c[0], Mb = mb, Act = c[2] } : null; }
    }

    public static class Budgets
    {
        public static readonly string[] ActIds = { "tell", "trim", "low" };
        public static readonly string[] ActNames = { "알리기만", "작업 집합 비우기", "메모리 우선순위 낮추기" };
        public static readonly string[] ActDescs =
        {
            "넘은 채로 1분이 지나면 알립니다. 앱은 건드리지 않습니다.",
            "알리고, 그 앱의 작업 집합을 한 번 비웁니다. 데이터는 사라지지 않고 앱이 다시 쓰면 돌아오지만, 그때 잠깐 느릴 수 있습니다.",
            "알리고, 메모리가 모자랄 때 그 앱부터 밀려나게 합니다. 예산 아래로 내려가면 저절로 되돌립니다.",
        };
        public const int Seconds = 60, RetellMinutes = 30, RedoMinutes = 10;
        public static string Root;
        static string PathOf => Path.Combine(Root ?? Kit.DataDir, "budgets.tsv");
        static List<Budget> _list; static DateTime _time; static DateTime _check;
        static readonly object Lock = new object();
        /// <summary>명령 줄에서 바꾼 것도 보이게 10초에 한 번 파일을 확인</summary>
        public static List<Budget> List
        {
            get
            {
                lock (Lock)
                {
                    if (_list != null && (DateTime.Now - _check).TotalSeconds < 10) return _list;
                    _check = DateTime.Now; DateTime t = default;
                    try { if (File.Exists(PathOf)) t = File.GetLastWriteTimeUtc(PathOf); } catch { }
                    if (_list != null && t == _time) return _list;
                    var old = _list; var l = new List<Budget>();
                    try { if (t != default) l = File.ReadAllLines(PathOf, Encoding.UTF8).Select(Budget.Parse).Where(x => x != null).ToList(); } catch { if (old != null) return old; }
                    if (old != null) for (int i = 0; i < l.Count; i++) { var o = old.FirstOrDefault(x => x.ToString() == l[i].ToString()); if (o != null) l[i] = o; }
                    if (old != null) foreach (var o in old) if (!l.Contains(o)) MemNow.Acts.Undo(o.Lowered);
                    _time = t; return _list = l;
                }
            }
        }
        public static void Save(List<Budget> l)
        {
            lock (Lock)
            {
                if (_list != null) foreach (var o in _list) if (!l.Contains(o)) { MemNow.Acts.Undo(o.Lowered); o.Lowered = null; }
                _list = l;
                if (Procs.DryRun) return;
                try { Directory.CreateDirectory(Path.GetDirectoryName(PathOf)); File.WriteAllLines(PathOf, l.Select(x => x.ToString()), new UTF8Encoding(false)); _time = File.GetLastWriteTimeUtc(PathOf); } catch (Exception ex) { Kit.Log("예산 저장 실패: " + ex.Message); }
            }
        }
        public static void Set(string app, int mb, string act) { app = Exclusions.Norm(app); var l = List.Where(x => !string.Equals(x.App, app, StringComparison.OrdinalIgnoreCase)).ToList(); l.Add(new Budget { App = app, Mb = mb, Act = act }); Save(l); }
        public static bool Remove(string app) { app = Exclusions.Norm(app); var l = List.Where(x => !string.Equals(x.App, app, StringComparison.OrdinalIgnoreCase)).ToList(); if (l.Count == List.Count) return false; Save(l); return true; }
        public static void ResetForTest() { lock (Lock) { _list = null; _time = default; _check = default; } }

        /// <summary>기록에서 고른 알맞은 예산: 평소(95%) 보다 15% 넉넉하게, 100 MB 단위. 기록이 모자라면 0</summary>
        public static int Suggest(string app, List<DayData> days)
        {
            var v = days.SelectMany(d => d.Of(app)).Select(p => p.Priv).OrderBy(x => x).ToList();
            if (v.Count < 24) return 0;   // 두 시간
            return (int)Math.Ceiling(v[(int)((v.Count - 1) * 0.95)] * 1.15 / 100) * 100;
        }

        public static void Tick(DateTime now, List<PInfo> ps)
        {
            var list = List; if (list.Count == 0) return;
            foreach (var b in list.ToList())
            {
                long sum = 0; foreach (var p in ps) if (string.Equals(p.Name, b.App, StringComparison.OrdinalIgnoreCase)) sum += p.PrivateWs;
                b.Now = sum;
                if (b.Day != now.Date) { b.Day = now.Date; b.Today = 0; }
                long cap = (long)b.Mb << 20;
                if (sum < cap * 9 / 10) { b.Over = null; b.Hit = false; b.Wait = false; if (b.Lowered != null) { MemNow.Acts.Undo(b.Lowered, ps); b.Lowered = null; } continue; }
                if (sum <= cap && !b.Hit) { b.Over = null; continue; }
                if (sum <= cap) continue;
                if (b.Over == null) b.Over = now;
                if ((now - b.Over.Value).TotalSeconds < Seconds) continue;
                List<PInfo> g = null; List<PInfo> G() => g ?? (g = ps.Where(p => string.Equals(p.Name, b.App, StringComparison.OrdinalIgnoreCase)).ToList());
                bool first = !b.Hit;
                if (first) { b.Hit = true; b.Today++; b.Wait = b.Act != "tell"; }
                else if (b.Act == "trim" && !b.Wait && (now - b.Did).TotalMinutes >= RedoMinutes) b.Wait = true;
                if (b.Lowered != null) { MemNow.Acts.LowerMore(b.Lowered, G()); }
                string did = "";
                if (b.Wait && !Procs.DryRun && (first || (now - b.Did).TotalSeconds >= 30))
                {
                    b.Did = now;
                    // 예산은 사용자가 고른 앱이지만, 지금 쓰는 창이거나 소리를 내는 동안에는 미룸
                    var v = Guard.Check(b.App, G(), Facts.Sounding(), Facts.Foreground(), Facts.Fullscreen(), false);
                    string stop = v.Hard ?? (v.Soft == Guard.Loud || v.Soft == Guard.LoudUnknown ? v.Soft : null);
                    string why = I18n.F("예산 {0} 를 넘음 ({1})", Kit.Size(cap), Kit.Size(sum));
                    if (stop != null) did = I18n.F("지금은 건드리지 않았습니다: {0}.", I18n.T(stop));
                    else if (b.Act == "trim") { b.Wait = false; int n = MemNow.Acts.Trim(b.App, G(), why); did = n > 0 ? I18n.T("작업 집합을 한 번 비웠습니다.") : I18n.T("작업 집합을 비우지 못했습니다 (권한)."); }
                    else { b.Wait = false; b.Lowered = MemNow.Acts.Lower(b.App, G(), why); did = b.Lowered != null ? I18n.T("메모리 우선순위를 낮췄고, 예산 아래로 내려가면 되돌립니다.") : I18n.T("메모리 우선순위를 낮추지 못했습니다 (권한이 없거나 이미 낮음)."); }
                }
                if (first && (now - b.Told).TotalMinutes >= RetellMinutes)
                {
                    b.Told = now;
                    MemNow.Acts.Say("앱 예산", I18n.F("{0} 이(가) 예산 {1} 를 넘었습니다. 지금 {2} 입니다.", b.App, Kit.Size(cap), Kit.Size(sum)) + (did != "" ? "\n" + did : ""));
                }
            }
        }
    }
}
