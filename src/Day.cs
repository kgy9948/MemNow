// 1.9.0 하루 기록: 5분마다 앱별 메모리를 적어 하루 곡선 · 한 줄 이유 · 누수 예보에 씀.
//  data\days\yyyy-MM-dd.tsv (이 PC 에만, 14일 보관). 싸게 쓰려고
//   · 작은 앱은 빼고 · 지난번과 거의 같은 앱은 적지 않고(달라진 것만) · 15분치를 모아 한 번에 디스크에 씀.
//  줄: "n 번호 이름" · "g" (MemUp 이 새로 켜짐: 번호와 값을 처음부터) · "s 분 사용MB 전체MB 커밋MB 번호:메모리,커밋,개수 …" ("번호:" = 꺼짐)
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using NowKit;

namespace MemNow
{
    public struct DayPoint { public long Min; public int Priv, Commit, Count; }
    public struct SysPoint { public long Min; public int Used, Total, Commit; }

    public sealed class DayData
    {
        public DateTime Date;
        public readonly List<SysPoint> Sys = new List<SysPoint>();
        public readonly Dictionary<string, List<DayPoint>> Apps = new Dictionary<string, List<DayPoint>>(StringComparer.OrdinalIgnoreCase);
        /// <summary>MemUp 이 새로 켜진 자리 (그 뒤 첫 표본의 분)</summary>
        public readonly HashSet<long> Starts = new HashSet<long>();
        public List<DayPoint> Of(string name) => Apps.TryGetValue(name, out var l) ? l : new List<DayPoint>();
    }

    public static class Day
    {
        public const int Step = 5, FlushEvery = 3, KeepDays = 14;
        static readonly DateTime Epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        public static long ToMin(DateTime local) => (long)Math.Floor((local.ToUniversalTime() - Epoch).TotalMinutes);
        public static DateTime ToTime(long min) => Epoch.AddMinutes(min).ToLocalTime();

        /// <summary>시험용 폴더 (null 이면 설정 폴더)</summary>
        public static string Root;
        public static string Dir => Root ?? Path.Combine(Kit.DataDir, "days");
        static string FileOf(DateTime d) => Path.Combine(Dir, d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".tsv");
        public static bool On { get => Kit.GetBool("day.on", true); set { Kit.Set("day.on", value); if (!value) Flush(); } }

        static readonly object Lock = new object();
        static long _next = -1;
        static DateTime _date;
        static readonly StringBuilder _pend = new StringBuilder();
        static int _pendN;
        static readonly Dictionary<string, int> _ids = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<int, (int p, int c, int n)> _last = new Dictionary<int, (int, int, int)>();
        /// <summary>표본이 더해질 때마다 1씩 (화면이 다시 읽을지 판단)</summary>
        public static int Version;

        /// <summary>표본마다 불림 (백그라운드). 5분 자리가 될 때만 일함</summary>
        public static void Tick(DateTime now, MemStatus st, List<PInfo> ps)
        {
            long m = ToMin(now);
            if (_next < 0 || _next - m > Step * 2) { _next = m / Step * Step + Step; return; }   // 처음 (또는 시계를 뒤로 돌림): 다음 5분 자리부터
            if (m < _next) return;
            _next = m / Step * Step + Step;
            if (Procs.DryRun || !On || st == null || st.Total <= 0) return;
            try { Add(now, m, st, ps); } catch (Exception ex) { Kit.Log("하루 기록 실패: " + ex.Message); }
        }

        static int Mb(long b) => (int)Math.Min(int.MaxValue, b >> 20);
        static bool Far(int a, int b) => Math.Abs(a - b) >= Math.Max(2, Math.Max(a, b) * 3 / 100);

        public static void Add(DateTime now, long min, MemStatus st, List<PInfo> ps)
        {
            var sum = new Dictionary<string, (long p, long c, int n)>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in ps)
            {
                if (p.Pid <= 4 || string.IsNullOrEmpty(p.Name)) continue;
                sum.TryGetValue(p.Name, out var v); sum[p.Name] = (v.p + p.PrivateWs, v.c + p.Commit, v.n + 1);
            }
            lock (Lock)
            {
                if (now.Date != _date) { FlushLocked(); _date = now.Date; _ids.Clear(); _last.Clear(); if (!File.Exists(FileOf(_date))) { _pend.Append("MEMUP-DAY\t1\n"); Prune(now.Date); } _pend.Append("g\n"); }
                var line = new StringBuilder();
                var seen = new HashSet<int>();
                foreach (var kv in sum)
                {
                    int p = Mb(kv.Value.p), c = Mb(kv.Value.c), n = kv.Value.n;
                    bool known = _ids.TryGetValue(kv.Key, out int id) && _last.ContainsKey(id);
                    if (known ? p < 6 && c < 18 : p < 8 && c < 24) continue;   // 작은 앱은 적지 않음 (경계에서 들락거리지 않게 조금 다르게)
                    if (id == 0) { _ids[kv.Key] = id = _ids.Count + 1; _pend.Append("n\t").Append(id).Append('\t').Append(kv.Key.Replace('\t', ' ')).Append('\n'); }
                    seen.Add(id);
                    if (known) { var o = _last[id]; if (o.n == n && !Far(o.p, p) && !Far(o.c, c)) continue; }
                    _last[id] = (p, c, n);
                    line.Append(' ').Append(id).Append(':').Append(p).Append(',').Append(c).Append(',').Append(n);
                }
                foreach (var id in _last.Keys.Where(k => !seen.Contains(k)).ToList()) { _last.Remove(id); line.Append(' ').Append(id).Append(':'); }
                _pend.Append("s\t").Append(min).Append('\t').Append(Mb(st.InUse)).Append('\t').Append(Mb(st.Total)).Append('\t').Append(Mb(st.CommitTotal)).Append('\t');
                if (line.Length > 0) _pend.Append(line.ToString(1, line.Length - 1));
                _pend.Append('\n');
                Version++;
                if (++_pendN >= FlushEvery) FlushLocked();
            }
        }

        /// <summary>모아 둔 것을 디스크에 (15분마다 · 끝낼 때)</summary>
        public static void Flush() { lock (Lock) FlushLocked(); }
        static void FlushLocked()
        {
            if (_pend.Length == 0) { _pendN = 0; return; }
            try { Directory.CreateDirectory(Dir); File.AppendAllText(FileOf(_date), _pend.ToString(), new UTF8Encoding(false)); }
            catch (Exception ex) { Kit.Log("하루 기록 저장 실패: " + ex.Message); if (_pend.Length < 200000) return; }   // 다음에 다시
            _pend.Clear(); _pendN = 0;
        }

        static IEnumerable<(DateTime d, string file)> Files()
        {
            if (!Directory.Exists(Dir)) yield break;
            foreach (var f in Directory.GetFiles(Dir, "????-??-??.tsv"))
                if (DateTime.TryParseExact(Path.GetFileNameWithoutExtension(f), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) yield return (d, f);
        }
        static void Prune(DateTime today) { try { foreach (var (d, f) in Files().ToList()) if ((today - d).TotalDays >= KeepDays) File.Delete(f); } catch (Exception ex) { Kit.Log("하루 기록 정리 실패: " + ex.Message); } }
        public static (int days, long bytes) Stored() { try { var l = Files().ToList(); return (l.Count, l.Sum(x => new FileInfo(x.file).Length)); } catch { return (0, 0); } }
        public static void Clear()
        {
            lock (Lock)
            {
                _pend.Clear(); _pendN = 0; _date = default; Version++;
                try { foreach (var (_, f) in Files().ToList()) File.Delete(f); } catch (Exception ex) { Kit.Log("하루 기록 지우기 실패: " + ex.Message); }
                _cache.Clear();
            }
        }
        /// <summary>시험용: 껐다 켠 것처럼</summary>
        public static void ResetForTest() { lock (Lock) { _pend.Clear(); _pendN = 0; _date = default; _next = -1; _ids.Clear(); _last.Clear(); _cache.Clear(); } }

        // ── 읽기 (오늘 · 어제만 기억해 둠) ──
        static readonly Dictionary<DateTime, (int ver, DayData data)> _cache = new Dictionary<DateTime, (int, DayData)>();
        /// <summary>화면용: 앱 기록을 채워 넣은 예시 (null 이면 진짜)</summary>
        public static Func<DateTime, DayData> Fake;
        public static DayData Load(DateTime day, bool cache = true)
        {
            day = day.Date;
            if (Fake != null) return Fake(day);
            lock (Lock)
            {
                if (cache && _cache.TryGetValue(day, out var c) && (c.ver == Version || day != _date)) return c.data;
                string text = "";
                try { if (File.Exists(FileOf(day))) using (var s = new FileStream(FileOf(day), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) using (var r = new StreamReader(s, Encoding.UTF8)) text = r.ReadToEnd(); }
                catch (Exception ex) { Kit.Log("하루 기록 읽기 실패: " + ex.Message); }
                if (day == _date) text += _pend;
                var d = Parse(day, text);
                if (cache) { foreach (var k in _cache.Keys.Where(k => k < DateTime.Today.AddDays(-1)).ToList()) _cache.Remove(k); _cache[day] = (Version, d); }
                return d;
            }
        }
        public static List<DayData> LoadRange(DateTime today, int days) => Enumerable.Range(0, days).Select(i => today.Date.AddDays(i - days + 1)).Select(d => Load(d, d >= today.Date.AddDays(-1))).Where(d => d.Sys.Count > 0).ToList();

        /// <summary>깨진 줄은 건너뜀. 모르는 줄도 건너뜀 (나중 버전이 더 적어도 읽히게)</summary>
        public static DayData Parse(DateTime day, string text)
        {
            var d = new DayData { Date = day };
            var names = new Dictionary<int, string>(); var state = new Dictionary<int, (int p, int c, int n)>();
            bool fresh = false; long prev = long.MinValue;
            foreach (var raw in text.Split('\n'))
            {
                var l = raw.TrimEnd('\r'); if (l.Length == 0) continue;
                var c = l.Split('\t');
                if (c[0] == "g") { names.Clear(); state.Clear(); fresh = true; }
                else if (c[0] == "n" && c.Length >= 3 && int.TryParse(c[1], out int nid)) names[nid] = c[2];
                else if (c[0] == "s" && c.Length >= 6 && long.TryParse(c[1], out long min) && int.TryParse(c[2], out int used) && int.TryParse(c[3], out int total) && int.TryParse(c[4], out int commit))
                {
                    foreach (var part in c[5].Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        int k = part.IndexOf(':'); if (k <= 0 || !int.TryParse(part.Substring(0, k), out int id)) continue;
                        if (k == part.Length - 1) { state.Remove(id); continue; }
                        var v = part.Substring(k + 1).Split(',');
                        if (v.Length >= 3 && int.TryParse(v[0], out int p) && int.TryParse(v[1], out int cm) && int.TryParse(v[2], out int n)) state[id] = (p, cm, n);
                    }
                    if (min <= prev) continue;   // 시계를 뒤로 돌린 자리
                    prev = min;
                    if (fresh) { d.Starts.Add(min); fresh = false; }
                    d.Sys.Add(new SysPoint { Min = min, Used = used, Total = total, Commit = commit });
                    foreach (var kv in state)
                    {
                        if (!names.TryGetValue(kv.Key, out var nm)) continue;
                        if (!d.Apps.TryGetValue(nm, out var list)) d.Apps[nm] = list = new List<DayPoint>();
                        list.Add(new DayPoint { Min = min, Priv = kv.Value.p, Commit = kv.Value.c, Count = kv.Value.n });
                    }
                }
            }
            return d;
        }
    }

    /// <summary>한 줄 이유: 왜 이만큼 쓰는지 · 왜 늘고 줄었는지를 기록에서 읽어 한 문장으로. 짐작이 필요하면 짐작이라고 적음</summary>
    public static class Why
    {
        static string Size(long mb) => Kit.Size(mb * 1048576.0);
        public static string Ago(long min) => min < 55 ? I18n.F("{0}분 전", min) : I18n.F("{0}시간 전", (int)Math.Round(min / 60.0));

        /// <summary>한 시간 전쯤의 기록 (없으면 20분보다 오래된 것 가운데 가장 이른 것)</summary>
        static bool Ref<TP>(List<TP> l, Func<TP, long> at, long now, out TP r)
        {
            r = default; bool ok = false;
            foreach (var x in l)
            {
                long age = now - at(x); if (age < 20 || age > 100) continue;
                if (!ok || Math.Abs(age - 60) < Math.Abs(now - at(r) - 60)) { r = x; ok = true; }
            }
            return ok;
        }

        public static string App(string name, List<PInfo> g, DayData today, List<Leak> leaks, DateTime now)
        {
            if (g == null || g.Count == 0) return "";
            long priv = g.Sum(p => p.PrivateWs) >> 20, commit = g.Sum(p => p.Commit) >> 20; int n = g.Count;
            long m = Day.ToMin(now);
            var lk = leaks?.Where(l => string.Equals(l.Name, name, StringComparison.OrdinalIgnoreCase)).OrderByDescending(l => l.MbPerMin).FirstOrDefault();
            if (lk != null) return I18n.F("{0}분째 쉬지 않고 늘고 있습니다 (분당 {1} MB). 메모리 누수일 수 있습니다.", (int)lk.Minutes, lk.MbPerMin.ToString("0.0"));
            var born = g.Where(p => p.Started > DateTime.MinValue).Select(p => p.Started).DefaultIfEmpty(DateTime.MinValue).Min();
            double age = born == DateTime.MinValue ? 1e9 : (now - born).TotalMinutes;
            if (age >= 0 && age < 5) return I18n.F("켠 지 {0}분밖에 안 돼서 아직 불러오는 중일 수 있습니다.", Math.Max(1, (int)age));
            var pts = today?.Of(name) ?? new List<DayPoint>();
            if (Ref(pts, x => x.Min, m, out var r))
            {
                long d = priv - r.Priv; string ago = Ago(m - r.Min);
                if (Math.Abs(d) >= Math.Max(80, r.Priv * 15 / 100))
                {
                    if (d > 0) return n >= r.Count + Math.Max(1, r.Count / 5)
                        ? I18n.F("{0}보다 {1} 늘었습니다. 프로세스가 {2}개에서 {3}개로 늘어난 만큼입니다 (창이나 탭을 더 열면 이렇게 늡니다).", ago, Size(d), r.Count, n)
                        : I18n.F("{0}보다 {1} 늘었습니다. 프로세스 수는 비슷하니 앱이 안에서 더 쓰는 것입니다.", ago, Size(d));
                    if (n < r.Count) return I18n.F("{0}보다 {1} 줄었습니다. 프로세스가 {2}개에서 {3}개로 줄었습니다.", ago, Size(-d), r.Count, n);
                    if (commit > r.Commit * 9 / 10) return I18n.F("{0}보다 {1} 줄었지만 예약한 메모리는 그대로입니다. 정리했거나 쉬는 동안 RAM 에서 밀려난 것이라 다시 쓰면 돌아옵니다.", ago, Size(-d));
                    return I18n.F("{0}보다 {1} 줄었습니다. 앱이 메모리를 돌려준 것입니다.", ago, Size(-d));
                }
            }
            var top = g.OrderByDescending(p => p.PrivateWs).First(); long tp = top.PrivateWs >> 20;
            if (n >= 3 && priv >= 200 && tp >= priv * 6 / 10) return I18n.F("프로세스 {0}개 가운데 하나(PID {1})가 {2} 를 씁니다.", n, top.Pid, Size(tp));
            if (n >= 5) return I18n.F("프로세스 {0}개가 평균 {1} 씩 씁니다.", n, Size(priv / n));
            if (commit >= 800 && commit >= priv * 5 / 2) return I18n.F("{0} 를 예약해 두고 RAM 은 {1} 만 씁니다. 나머지는 디스크에 있거나 아직 쓰지 않은 것입니다.", Size(commit), Size(priv));
            if (pts.Count >= 12)
            {
                int lo = pts.Min(x => x.Priv), hi = pts.Max(x => x.Priv);
                return hi - lo <= Math.Max(40, hi / 5) ? I18n.T("오늘 내내 비슷하게 쓰고 있습니다.") : I18n.F("한 시간 전과 비슷합니다. 오늘은 {0} 에서 {1} 사이였습니다.", Size(lo), Size(hi));
            }
            return I18n.T("아직 비교할 기록이 모자랍니다. 켜 두면 늘고 준 까닭도 알려 드립니다.");
        }

        /// <summary>한눈에 페이지: PC 전체가 왜 늘고 줄었나</summary>
        public static string Pc(MemStatus st, List<PInfo> ps, DayData today, DateTime now)
        {
            if (st == null || ps == null || st.Total <= 0) return "";
            long m = Day.ToMin(now), used = st.InUse >> 20, total = st.Total >> 20;
            var cur = ps.Where(p => p.Pid > 4).GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.Sum(p => p.PrivateWs) >> 20, StringComparer.OrdinalIgnoreCase);
            var big = cur.OrderByDescending(x => x.Value).Take(3).ToList();
            string Tops() => string.Join(" · ", big.Select(x => x.Key + " " + Size(x.Value)));
            if (today == null || !Ref(today.Sys, x => x.Min, m, out var r)) return I18n.F("많이 쓰는 앱: {0}", Tops());
            long d = used - r.Used; string ago = Ago(m - r.Min);
            if (Math.Abs(d) < Math.Max(300, total * 3 / 100)) return I18n.F("{0}과 비슷합니다. 많이 쓰는 앱: {1}", ago, Tops());
            var was = today.Apps.Select(a => (a.Key, a.Value.LastOrDefault(x => x.Min == r.Min))).Where(x => x.Item2.Min == r.Min && r.Min != 0).ToDictionary(x => x.Key, x => (long)x.Item2.Priv, StringComparer.OrdinalIgnoreCase);
            var diff = cur.Keys.Union(was.Keys, StringComparer.OrdinalIgnoreCase).Select(k => (k, v: (cur.TryGetValue(k, out var a) ? a : 0) - (was.TryGetValue(k, out var b) ? b : 0))).Where(x => Math.Sign(x.v) == Math.Sign(d) && Math.Abs(x.v) >= 60).OrderByDescending(x => Math.Abs(x.v)).Take(2).ToList();
            string who = string.Join(" · ", diff.Select(x => x.k + " " + (x.v > 0 ? "+" : "−") + Size(Math.Abs(x.v))));
            if (who == "") return I18n.F(d > 0 ? "{0}보다 {1} 늘었습니다. 한 앱이 아니라 Windows 와 여러 앱이 조금씩 늘었습니다." : "{0}보다 {1} 줄었습니다. 한 앱이 아니라 Windows 와 여러 앱이 조금씩 줄었습니다.", ago, Size(Math.Abs(d)));
            return I18n.F(d > 0 ? "{0}보다 {1} 늘었습니다. 주로 {2}" : "{0}보다 {1} 줄었습니다. 주로 {2}", ago, Size(Math.Abs(d)), who);
        }
    }

    // ── 전후 사진 ──
    public sealed class Photo
    {
        public string Id = "", Note = "";
        public DateTime Time;
        public long Used, Total, Commit, CommitLimit;
        public readonly Dictionary<string, (long priv, long commit, int count)> Apps = new Dictionary<string, (long, long, int)>(StringComparer.OrdinalIgnoreCase);
        public string Label => (Time.Date == DateTime.Today ? Time.ToString("HH:mm") : Time.ToString("MM-dd HH:mm")) + (Note != "" ? "  " + Note : "");
        public static Photo From(DateTime now, MemStatus st, List<PInfo> ps, string note = "")
        {
            var p = new Photo { Time = now, Note = Photos.CleanNote(note), Used = st.InUse, Total = st.Total, Commit = st.CommitTotal, CommitLimit = st.CommitLimit };
            foreach (var x in ps) { if (x.Pid <= 4 || string.IsNullOrEmpty(x.Name)) continue; p.Apps.TryGetValue(x.Name, out var v); p.Apps[x.Name] = (v.priv + x.PrivateWs, v.commit + x.Commit, v.count + 1); }
            return p;
        }
    }
    public sealed class PhotoDiff
    {
        public string Name; public long A, B, CommitA, CommitB; public int CountA, CountB;
        public long Delta => B - A;
        public string Reason()
        {
            if (CountA == 0) return I18n.T("새로 켜짐");
            if (CountB == 0) return I18n.T("꺼짐");
            if (CountA != CountB) return I18n.F("프로세스 {0}개 → {1}개", CountA, CountB);
            if (Math.Abs(Delta) < 8L << 20) return I18n.T("거의 그대로");
            if (Delta > 0) return CommitB > CommitA + (Delta / 2) ? I18n.T("같은 프로세스가 더 씀") : I18n.T("쉬다가 다시 쓰기 시작함");
            return CommitB > CommitA * 9 / 10 ? I18n.T("RAM 에서만 밀려남 (예약은 그대로)") : I18n.T("앱이 돌려줌");
        }
    }

    public static class Photos
    {
        public const int Keep = 30;
        public static string Root;
        static string Dir => Root ?? Path.Combine(Kit.DataDir, "photos");
        public static string CleanNote(string s) { s = (s ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ').Trim(); return s.Length > 40 ? s.Substring(0, 40) : s; }
        static readonly List<Photo> _demo = new List<Photo>();
        public static bool Demo;
        public static void DemoAdd(Photo p) { Demo = true; p.Id = "demo" + _demo.Count; _demo.Add(p); }

        public static Photo Take(DateTime now, MemStatus st, List<PInfo> ps, string note = "")
        {
            var p = Photo.From(now, st, ps, note);
            p.Id = now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture);
            if (Demo) { _demo.Add(p); return p; }
            Directory.CreateDirectory(Dir); Write(p);
            // 오래된 것부터 치움. 이름을 붙인 사진은 나중에
            var all = List();
            foreach (var x in all.OrderBy(x => x.Note != "").ThenBy(x => x.Time).Where(x => x.Id != p.Id).Take(Math.Max(0, all.Count - Keep)).ToList()) Remove(x.Id);
            return p;
        }
        static void Write(Photo p)
        {
            var sb = new StringBuilder("MEMUP-PHOTO\t1\n");
            sb.Append("t\t").Append(p.Time.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture)).Append("\nnote\t").Append(p.Note).Append('\n');
            sb.Append("sys\t").Append(p.Used).Append('\t').Append(p.Total).Append('\t').Append(p.Commit).Append('\t').Append(p.CommitLimit).Append('\n');
            foreach (var a in p.Apps.OrderByDescending(a => a.Value.priv)) sb.Append("a\t").Append(a.Key).Append('\t').Append(a.Value.priv).Append('\t').Append(a.Value.commit).Append('\t').Append(a.Value.count).Append('\n');
            string f = Path.Combine(Dir, p.Id + ".tsv"), tmp = f + ".tmp";
            File.WriteAllText(tmp, sb.ToString(), new UTF8Encoding(false));
            if (File.Exists(f)) File.Replace(tmp, f, null); else File.Move(tmp, f);
        }
        static Photo Read(string file)
        {
            var p = new Photo { Id = Path.GetFileNameWithoutExtension(file) }; bool head = false;
            foreach (var l in File.ReadAllLines(file, Encoding.UTF8))
            {
                var c = l.Split('\t');
                if (c[0] == "MEMUP-PHOTO") head = true;
                else if (c[0] == "t" && c.Length > 1) DateTime.TryParse(c[1], CultureInfo.InvariantCulture, DateTimeStyles.None, out p.Time);
                else if (c[0] == "note" && c.Length > 1) p.Note = c[1];
                else if (c[0] == "sys" && c.Length > 4) { long.TryParse(c[1], out p.Used); long.TryParse(c[2], out p.Total); long.TryParse(c[3], out p.Commit); long.TryParse(c[4], out p.CommitLimit); }
                else if (c[0] == "a" && c.Length > 4 && long.TryParse(c[2], out var v) && long.TryParse(c[3], out var cm) && int.TryParse(c[4], out var n)) p.Apps[c[1]] = (v, cm, n);
            }
            return head && p.Time != default ? p : null;
        }
        /// <summary>최근 것부터 (읽을 수 없는 파일은 건너뜀)</summary>
        public static List<Photo> List()
        {
            if (Demo) return _demo.OrderByDescending(x => x.Time).ToList();
            var r = new List<Photo>();
            try { if (Directory.Exists(Dir)) foreach (var f in Directory.GetFiles(Dir, "*.tsv")) { try { var p = Read(f); if (p != null) r.Add(p); } catch (Exception ex) { Kit.Log("사진 읽기 실패: " + ex.Message); } } } catch { }
            return r.OrderByDescending(x => x.Time).ThenByDescending(x => x.Id).ToList();
        }
        static bool Ok(string id) => !string.IsNullOrEmpty(id) && id.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;
        public static bool Remove(string id) { if (Demo) return _demo.RemoveAll(x => x.Id == id) > 0; try { string f = Path.Combine(Dir, id + ".tsv"); if (!Ok(id) || !File.Exists(f)) return false; File.Delete(f); return true; } catch { return false; } }
        public static void Rename(Photo p, string note) { p.Note = CleanNote(note); if (!Demo) Write(p); }

        /// <summary>많이 달라진 것부터 (늘어난 것 먼저). 조금(4 MB 미만) 달라진 앱은 뺌</summary>
        public static List<PhotoDiff> Compare(Photo a, Photo b, long min = 4L << 20)
        {
            var r = new List<PhotoDiff>();
            foreach (var k in a.Apps.Keys.Union(b.Apps.Keys, StringComparer.OrdinalIgnoreCase))
            {
                a.Apps.TryGetValue(k, out var x); b.Apps.TryGetValue(k, out var y);
                var d = new PhotoDiff { Name = k, A = x.priv, B = y.priv, CommitA = x.commit, CommitB = y.commit, CountA = x.count, CountB = y.count };
                if (Math.Abs(d.Delta) >= min) r.Add(d);
            }
            return r.OrderByDescending(d => d.Delta).ToList();
        }
    }

    // ── 누수 예보 (추정) ──
    public sealed class Forecast
    {
        public string Name;
        /// <summary>본 시간 (켜져 있던 시간만) · 표본 수 · 바닥 수</summary>
        public double Hours; public int Samples;
        /// <summary>한 시간에 느는 MB: 낮게 · 가운데 · 높게</summary>
        public double Low, Rate, High;
        public int FirstMb, NowMb, Count;
        /// <summary>바닥이 계속 올라간 비율 (0~1)</summary>
        public double Rising;
        /// <summary>커밋 한도까지 남은 시간 (빠르면 · 늦으면). 한 달보다 멀면 -1</summary>
        public double LimitSoon = -1, LimitLate = -1;
        /// <summary>켜져 있던 시간(시) 과 커밋 MB: 표본 전부 · 구간마다 가장 낮았던 값</summary>
        public List<(double h, int mb)> Data = new List<(double, int)>(), Floors = new List<(double, int)>();
        public int Tomorrow(double rate) => (int)Math.Min(int.MaxValue, NowMb + rate * 24);
    }

    /// <summary>앱은 메모리를 늘렸다 줄였다 하므로, 구간마다 '가장 낮았던 값(바닥)' 이 계속 올라가는지 본다. 며칠에 걸친 느린 누수를 찾기 위한 추정</summary>
    public static class Forecasts
    {
        public const double MinHours = 3, MinRate = 8;

        public static List<Forecast> Make(List<DayData> days, long freeCommitMb, HashSet<string> alive = null)
        {
            var r = new List<Forecast>();
            foreach (var name in days.SelectMany(d => d.Apps.Keys).Distinct(StringComparer.OrdinalIgnoreCase).ToList())
            {
                if (alive != null && !alive.Contains(name)) continue;   // 지금 꺼져 있는 앱은 예보할 것이 없음
                var f = One(name, days, freeCommitMb); if (f != null) r.Add(f);
            }
            return r.OrderByDescending(f => f.Rate).ToList();
        }

        /// <summary>마지막으로 켜진 뒤의 표본만 잇는다: MemUp 이 새로 켜짐 · 앱이 꺼졌다 켜짐 · 크게(40%) 줄어듦에서 끊음. PC 가 잠든 시간은 세지 않음</summary>
        static List<(double h, int mb, int n)> Segment(string name, List<DayData> days)
        {
            var seg = new List<(double, int, int)>(); int slot = 0; long prevSys = 0;
            foreach (var d in days)
            {
                var pts = d.Of(name); int k = 0;
                foreach (var s in d.Sys)
                {
                    if (d.Starts.Contains(s.Min) && !(prevSys > 0 && s.Min - prevSys <= Day.Step + 1)) { seg.Clear(); slot = 0; }   // 자정에 새 파일로 넘어간 것은 이어진 것
                    prevSys = s.Min;
                    while (k < pts.Count && pts[k].Min < s.Min) k++;
                    if (k >= pts.Count || pts[k].Min != s.Min) { seg.Clear(); slot = 0; continue; }
                    var p = pts[k];
                    if (seg.Count > 0 && p.Commit < seg[seg.Count - 1].Item2 * 6 / 10) { seg.Clear(); slot = 0; }
                    seg.Add((slot++ * Day.Step / 60.0, p.Commit, p.Count));
                }
            }
            return seg;
        }

        static double Median(List<double> l) { l.Sort(); return l.Count == 0 ? 0 : l[l.Count / 2]; }
        static List<double> Slopes(List<(double h, int mb)> f)
        {
            var s = new List<double>();
            for (int i = 0; i < f.Count; i++) for (int j = i + 1; j < f.Count; j++) if (f[j].h - f[i].h > 0) s.Add((f[j].mb - f[i].mb) / (f[j].h - f[i].h));
            s.Sort(); return s;
        }

        static Forecast One(string name, List<DayData> days, long freeCommitMb)
        {
            var seg = Segment(name, days);
            const int warm = 6;   // 켜고 30분은 불러오느라 늘어나므로 뺌
            if (seg.Count < warm + (int)(MinHours * 60 / Day.Step)) return null;
            var use = seg.Skip(warm).ToList();
            int size = Math.Max(6, use.Count / 24);   // 구간 하나 = 30분 이상, 많아야 24개쯤
            var floors = new List<(double h, int mb)>(); var per = new List<(double h, int mb)>();
            for (int i = 0; i + size <= use.Count; i += size)
            {
                var b = use.GetRange(i, size); var lo = b.OrderBy(x => x.mb).First();
                floors.Add((lo.h, lo.mb)); per.Add((lo.h, lo.mb / Math.Max(1, lo.n)));
            }
            if (floors.Count < 6) return null;
            int grow = floors[floors.Count - 1].mb - floors[0].mb;
            if (grow < Math.Max(60, floors[0].mb * 8 / 100)) return null;
            int up = 0; for (int i = 1; i < floors.Count; i++) if (floors[i].mb >= floors[i - 1].mb) up++;
            double rising = up / (double)(floors.Count - 1);
            var sl = Slopes(floors); double rate = sl[sl.Count / 2], low = sl[sl.Count / 4], high = sl[sl.Count * 3 / 4];
            if (rate < MinRate || low < rate * 0.35 || rising < 0.75) return null;   // 속도가 들쭉날쭉하면(일하는 만큼 느는 앱) 누수로 보지 않음
            // 처음에만 늘고 이제 멈춘 앱은 누수가 아님: 마지막 3분의 1에서도 늘고 있어야 함
            var tail = floors.Skip(floors.Count - Math.Max(3, floors.Count / 3)).ToList();
            if (Median(Slopes(tail)) < rate * 0.35) return null;
            // 프로세스가 늘어난 만큼 는 것(탭을 더 연 것)은 누수가 아님
            int perGrow = per[per.Count - 1].mb - per[0].mb;
            if (use[use.Count - 1].n > use[0].n && perGrow < per[0].mb * 5 / 100) return null;
            var last = seg[seg.Count - 1];
            var f = new Forecast { Name = name, Hours = (seg.Count - 1) * Day.Step / 60.0, Samples = seg.Count, Low = low, Rate = rate, High = high, FirstMb = floors[0].mb, NowMb = last.mb, Count = last.n, Rising = rising, Data = seg.Select(x => (x.h, x.mb)).ToList(), Floors = floors };
            if (freeCommitMb > 0) { double a = freeCommitMb / high, b = freeCommitMb / low; if (a <= 24 * 30) { f.LimitSoon = a; f.LimitLate = b <= 24 * 30 ? b : -1; } }
            return f;
        }

        static string Span(double h) => h < 48 ? I18n.F("{0}시간", Math.Max(1, (int)Math.Round(h))) : I18n.F("{0}일", (int)Math.Round(h / 24));
        /// <summary>이대로면 어떻게 되나 (한 줄)</summary>
        public static string Outlook(Forecast f)
        {
            string size(double mb) => Kit.Size(mb * 1048576.0);
            string day = I18n.F("하루 뒤 {0} ~ {1}", size(f.Tomorrow(f.Low)), size(f.Tomorrow(f.High)));
            if (f.LimitSoon < 0) return day;
            return day + " · " + (f.LimitLate > 0 && Span(f.LimitLate) != Span(f.LimitSoon) ? I18n.F("커밋 한도까지 {0} ~ {1}", Span(f.LimitSoon), Span(f.LimitLate)) : I18n.F("커밋 한도까지 빠르면 {0}", Span(f.LimitSoon)));
        }
        public static string Basis(Forecast f) => I18n.F("{0}시간 · 표본 {1}개 · 오름 {2}%", f.Hours.ToString("0.#"), f.Samples, (int)Math.Round(f.Rising * 100));
    }
}
