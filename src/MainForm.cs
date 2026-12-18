using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using NowKit;
using NowKit.UI;

namespace MemNow
{
    /// <summary>메모리 구성 막대 (사용 중 · 수정됨 · 대기 · 여유)</summary>
    sealed class StackBar : Control
    {
        public (long v, Color c, string label)[] Parts = new (long, Color, string)[0];
        public long Total;
        public StackBar(int w) { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true); BackColor = Color.Transparent; Size = new Size(w, T.Dpi(54)); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var t = T.Cur; var g = e.Graphics; Theme.HQ(g);
            var r = new Rectangle(0, 0, Width - 1, T.Dpi(22));
            using (var p = Theme.RoundRect(r, T.Dpi(7))) { using (var b = new SolidBrush(t.Surface2)) g.FillPath(b, p); g.SetClip(p); }
            float x = 0;
            foreach (var (v, c, _) in Parts)
            {
                if (v <= 0 || Total <= 0) continue;
                float w = (float)(v / (double)Total * r.Width);
                using (var b = new SolidBrush(c)) g.FillRectangle(b, x, 0, w + 0.5f, r.Height);
                x += w;
            }
            g.ResetClip();
            int lx = 0, ly = T.Dpi(30);
            foreach (var (v, c, label) in Parts)
            {
                if (v < 0) continue;
                using (var b = new SolidBrush(c)) g.FillEllipse(b, lx, ly + T.Dpi(4), T.Dpi(9), T.Dpi(9));
                string s = I18n.T(label) + " " + Kit.Size(v);
                TextRenderer.DrawText(g, s, t.Small, new Point(lx + T.Dpi(13), ly), t.SubText, TextFormatFlags.NoPadding);
                lx += T.Dpi(13) + TextRenderer.MeasureText(g, s, t.Small, Size.Empty, TextFormatFlags.NoPadding).Width + T.Dpi(16);
            }
        }
    }

    /// <summary>최근 사용량 그래프</summary>
    sealed class Spark : Control
    {
        public List<double> Values = new List<double>();
        public Color Line = Color.Empty;
        public bool Fit;
        public Spark(int w, int h) { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true); BackColor = Color.Transparent; Size = new Size(w, h); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var t = T.Cur; var g = e.Graphics; Theme.HQ(g);
            var c = Line.IsEmpty ? t.Accent : Line;
            using (var p = new Pen(t.Border)) { for (int i = 1; i < 4; i++) { int y = Height * i / 4; g.DrawLine(p, 0, y, Width, y); } }
            if (Values.Count < 2) return;
            var pts = new List<PointF>();
            int n = Values.Count; float step = (Width - 2) / (float)Math.Max(1, Fit ? n - 1 : 299);
            float x0 = Width - 1 - step * (n - 1);
            for (int i = 0; i < n; i++) pts.Add(new PointF(x0 + i * step, (float)(Height - 2 - Math.Min(1, Math.Max(0, Values[i])) * (Height - 4))));
            var fill = new List<PointF>(pts) { new PointF(pts.Last().X, Height), new PointF(pts[0].X, Height) };
            using (var b = new LinearGradientBrush(new Rectangle(0, 0, Width, Height), Color.FromArgb(t.Dark ? 90 : 70, c), Color.FromArgb(0, c), 90f)) g.FillPolygon(b, fill.ToArray());
            using (var p = new Pen(c, T.Dpi(2))) g.DrawLines(p, pts.ToArray());
        }
    }

    public sealed class MainForm : KitForm
    {
        static NotifyIcon _tray;
        static bool _exit;
        static RamInfo _ram;
        static bool _group = true;

        public MainForm() : base(1100, 740)
        {
            AddPage("home", "한눈에", "", BuildHome);
            AddPage("modules", "RAM 모듈", "", BuildModules);
            AddFillPage("procs", "프로세스", "", BuildProcs);
            AddFillPage("leaks", "누수 감지", "", BuildLeaks);
            AddPage("limits", "제한", "", BuildLimits);
            ExtraSettings = BuildMore;
            AddSettingsPage();
            AddPage("labs", "실험실", "", BuildLabs);
            Monitor.Updated += OnSample;
            Presets.Cleaned += OnAutoClean;
            Alerts.Fired += OnAlert;
            Labs.Notice += OnLabNotice;
            FormClosed += (s, e) => { Monitor.Updated -= OnSample; Presets.Cleaned -= OnAutoClean; Alerts.Fired -= OnAlert; Labs.Notice -= OnLabNotice; };
            if (!Kit.IsAdmin && !DevShot.On) Shown += (s, e) => Banner("관리자 권한이 없어 대기 메모리 · 정리 · 제한 기능이 꺼져 있습니다.", ("닫기", () => Banner(null), false));
            SetupTray();
        }

        static bool TrayOn => Kit.GetBool("tray", true);
        /// <summary>알림 영역에 사용률(%) 아이콘을 늘 표시</summary>
        static bool TrayPercent { get => Kit.GetBool("tray.percent", true); set => Kit.Set("tray.percent", value); }
        static Timer _trayTimer;
        static int _trayPct = -1;
        static void UpdateTray()
        {
            if (_tray == null) return;
            var s = Monitor.Status;
            if (TrayPercent && s != null && s.Total > 0)
            {
                int pct = (int)Math.Round(s.UsedRatio * 100);
                if (pct != _trayPct) { _trayPct = pct; try { _tray.Icon = TrayGlyph.Make(pct, Kit.Meta.Brand); } catch (Exception ex) { Kit.Log("알림 영역 아이콘 실패: " + ex.Message); } }
                string tip = "MemNow · " + I18n.F("메모리 {0}% ({1} / {2})", pct, Kit.Size(s.InUse), Kit.Size(s.Total));
                _tray.Text = tip.Length > 63 ? tip.Substring(0, 63) : tip;
                if (!_tray.Visible) _tray.Visible = true;
            }
            else if (_trayPct != -1)
            {
                _trayPct = -1; _tray.Text = "MemNow";
                var f = Application.OpenForms.OfType<MainForm>().FirstOrDefault();
                if (f != null) { _tray.Icon = f.Icon; if (f.Visible) _tray.Visible = false; }
            }
        }
        void SetupTray()
        {
            if (_tray != null) return;
            _tray = new NotifyIcon { Icon = Icon, Text = "MemNow", Visible = false };
            Application.ApplicationExit += (s, e) => { try { _tray.Visible = false; _tray.Dispose(); } catch { } };
            _trayTimer = new Timer { Interval = 2000 };
            _trayTimer.Tick += (s, e) => UpdateTray();
            if (!DevShot.On) { _trayTimer.Start(); UpdateTray(); }
            var m = new ContextMenuStrip { Renderer = new TMenuRenderer() };
            m.Items.Add(I18n.T("열기"), null, (s, e) => ShowMain());
            m.Items.Add(I18n.T("지금 정리"), null, (s, e) => Task.Run(() => Mem.Clean(true, true, true, false, false, false, "알림 영역")));
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(I18n.T("끝내기"), null, (s, e) => { _exit = true; _tray.Visible = false; foreach (Form f in Application.OpenForms.Cast<Form>().ToList()) f.Close(); });
            _tray.ContextMenuStrip = m;
            _tray.DoubleClick += (s, e) => ShowMain();
        }
        static void ShowMain() { var f = Application.OpenForms.OfType<MainForm>().FirstOrDefault(); if (f == null) return; f.Show(); f.WindowState = FormWindowState.Normal; f.Activate(); _tray.Visible = TrayPercent; }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // 프리셋 · 제한이 켜져 있으면 창을 닫아도 알림 영역에서 계속 (설정으로 끔)
            bool busy = Kit.IsAdmin && (Presets.Current != "off" || Procs.Rules.Count > 0) || Alerts.On;
            if (!_exit && e.CloseReason == CloseReason.UserClosing && TrayOn && busy)
            {
                e.Cancel = true; Hide();
                if (!TrayPercent) _tray.Icon = Icon;
                _tray.Visible = true;
                if (!Kit.GetBool("tray.told", false)) { Kit.Set("tray.told", true); _tray.ShowBalloonTip(4000, "MemNow", I18n.T("알림 영역에서 자동 정리 · 제한을 계속합니다. 끝내려면 아이콘을 오른쪽 클릭하세요."), ToolTipIcon.Info); }
            }
            base.OnFormClosing(e);
        }

        void OnAutoClean(Mem.CleanResult r) { }

        /// <summary>메모리 경고: 창이 보이면 배너, 알림 영역에 있으면 풍선 알림</summary>
        void OnAlert(string msg) => Notify(msg, "메모리 경고");
        void OnLabNotice(string msg) => Notify(msg, "MemNow 실험실");
        void Notify(string msg, string title)
        {
            try
            {
                BeginInvoke(new Action(() =>
                {
                    if (IsDisposed) return;
                    if (Visible && WindowState != FormWindowState.Minimized)
                        Banner(msg.Replace("\n", "   ·   "), ("프로세스 보기", () => { Banner(null); ShowPage("procs"); }, true), ("닫기", () => Banner(null), false));
                    else
                    {
                        bool was = _tray.Visible; if (!TrayPercent) _tray.Icon = Icon; _tray.Visible = true;
                        _tray.ShowBalloonTip(8000, I18n.T(title), msg, ToolTipIcon.Warning);
                        if (!was) { var tm = new Timer { Interval = 12000 }; tm.Tick += (s, e) => { tm.Dispose(); if (Visible && !TrayPercent) _tray.Visible = false; }; tm.Start(); }
                    }
                }));
            }
            catch { }
        }

        // ── 표본이 들어올 때마다 보이는 페이지만 갱신 ──
        Action _live;
        void OnSample()
        {
            if (IsDisposed || !Visible) return;
            try { BeginInvoke(new Action(() => { if (!IsDisposed) _live?.Invoke(); })); } catch { }
        }
        protected override void OnLeavePage(string key) { _live = null; }

        // ── 한눈에 ──
        void BuildHome(FlowLayoutPanel f)
        {
            var t = T.Cur;
            Header(f, "메모리", "지금 메모리를 어디에 쓰고 있는지, 그리고 정리 · 자동 정리 프리셋.");
            int w = T.Dpi(640);
            var card = new TCard("사용량");
            var big = new Label { AutoSize = true, Font = t.Huge, ForeColor = t.Text, BackColor = Color.Transparent, Margin = new Padding(0, 0, 0, T.Dpi(2)) };
            var sub = L.Text("", true);
            var fc = L.Text("", true, 640); fc.ForeColor = t.Warn;
            bool fcOn = Labs.On(Labs.Forecast);
            var pg = L.Text("", true, 640);
            bool pgOn = Labs.On(Labs2.PagingWarn);
            var bar = new StackBar(w);
            var spark = new Spark(w, T.Dpi(90)) { Margin = new Padding(0, T.Dpi(8), 0, 0) };
            Full(card, big); Full(card, sub); if (fcOn) Full(card, fc); if (pgOn) Full(card, pg); Full(card, bar); Full(card, spark);
            f.Controls.Add(card);

            var clean = new TCard("정리", Kit.IsAdmin ? "쓰지 않는 메모리를 비워 사용 가능 메모리를 늘립니다" : "관리자 권한이 필요합니다");
            var b1 = new TButton("가볍게", BtnKind.Normal, ""); var b2 = new TButton("대기 메모리 비우기", BtnKind.Normal, ""); var b3 = new TButton("모두 정리", BtnKind.Primary, "");
            var res = L.Text("", true);
            Full(clean, L.Row(b1, b2, b3)); Full(clean, res);
            Full(clean, Sub("가볍게: 우선순위가 낮은 대기 메모리만 · 대기 메모리 비우기: 캐시해 둔 파일 데이터 전부 · 모두 정리: 작업 집합 · 수정된 메모리 · 대기 메모리 · 같은 페이지 합치기 (앱이 잠깐 느려질 수 있음)"));
            foreach (var b in new[] { b1, b2, b3 }) b.Enabled = Kit.IsAdmin;
            async void Run(TButton b, bool ws, bool mod, bool sb, bool low, bool comb)
            {
                foreach (var x in new[] { b1, b2, b3 }) x.Enabled = false;
                res.Text = I18n.T("정리 중…");
                var r = await Task.Run(() => Mem.Clean(ws, mod, sb, low, comb, ws, "수동"));
                if (res.IsDisposed) return;
                res.Text = r.Done.Length == 0 ? I18n.T("정리하지 못했습니다 (권한 확인)") : I18n.F("{0} 확보 · {1}", Kit.Size(r.Freed), string.Join(" · ", r.Done.Select(I18n.T)));
                foreach (var x in new[] { b1, b2, b3 }) x.Enabled = true;
                Monitor.Sample();
            }
            b1.Click += (s, e) => Run(b1, false, false, true, true, false);
            b2.Click += (s, e) => Run(b2, false, false, true, false, false);
            b3.Click += (s, e) => Run(b3, true, true, true, false, true);
            f.Controls.Add(clean);

            var pc = new TCard("자동 정리 프리셋", "MemNow 가 켜져 있는 동안 (창을 닫아도 알림 영역에서 계속)");
            var seg = new TSegment(Presets.Names.Select(I18n.T).ToArray());
            int cur = Array.IndexOf(Presets.Ids, Presets.Current); seg.SelectedIndex = Math.Max(0, cur);
            var pd = L.Text(I18n.T(Presets.Descs[Math.Max(0, cur)]), true, 620);
            seg.SelectedIndexChanged += (s, e) => { Presets.Current = Presets.Ids[seg.SelectedIndex]; pd.Text = I18n.T(Presets.Descs[seg.SelectedIndex]); };
            seg.Enabled = Kit.IsAdmin;
            Full(pc, seg); Full(pc, pd);
            f.Controls.Add(pc);

            var det = new TCard("자세히");
            var grid = new TableLayoutPanel { AutoSize = true, ColumnCount = 4, BackColor = Color.Transparent, Margin = Padding.Empty };
            var vals = new Dictionary<string, Label>();
            foreach (var k in new[] { "커밋", "캐시", "압축됨", "커널 (페이징 · 비페이징)", "프로세스", "스레드 · 핸들" })
            {
                grid.Controls.Add(new Label { Text = I18n.T(k), AutoSize = true, ForeColor = t.SubText, BackColor = Color.Transparent, Margin = new Padding(0, T.Dpi(3), T.Dpi(14), T.Dpi(3)) });
                var v = new Label { AutoSize = true, ForeColor = t.Text, BackColor = Color.Transparent, Margin = new Padding(0, T.Dpi(3), T.Dpi(36), T.Dpi(3)) };
                grid.Controls.Add(v); vals[k] = v;
            }
            Full(det, grid);
            f.Controls.Add(det);

            // 페이지 파일 (가상 메모리)
            var pfs = PageFiles.Read();
            var pf = new TCard("페이지 파일", "RAM 이 모자랄 때 디스크에 옮겨 두는 곳. 커밋 한도 = RAM + 페이지 파일");
            if (pfs.Count == 0) { var w0 = L.Text(I18n.T("페이지 파일이 없습니다. 커밋 한도가 RAM 크기에 묶여 RAM 이 남아 있어도 '메모리 부족' 오류가 날 수 있습니다."), false, 620); w0.ForeColor = t.Warn; Full(pf, w0); }
            foreach (var x in pfs)
            {
                var v = L.Text(I18n.F("{0} 사용 / 크기 {1} · 최고 {2}", Kit.Size(x.InUse), Kit.Size(x.Size), Kit.Size(x.Peak)));
                if (x.Size > 0 && x.InUse >= x.Size * 0.9) v.ForeColor = t.Warn;
                Row(pf, x.Path == "" ? "?" : x.Path, v);
            }
            if (pfs.Count > 0 && pfs.Any(x => x.Size > 0 && x.Peak >= x.Size * 0.95)) Full(pf, Sub("페이지 파일이 거의 가득 찬 적이 있습니다. Windows 가 크기를 관리하게 두거나 크기를 늘리면 '메모리 부족' 오류를 줄일 수 있습니다."));
            f.Controls.Add(pf);

            // 정리 기록
            var hc = new TCard("정리 기록", "수동 · 알림 영역 · 프리셋 · 명령 줄 · 실험 기능으로 정리한 내역 (최근 500개 보관)");
            var hsum = L.Text("", false, 620);
            var hlist = L.Text("", true, 640);
            var hclear = new TButton("기록 지우기", BtnKind.Normal, "");
            hclear.Click += (s, e) => { if (Dialogs.Confirm(this, "정리 기록을 모두 지웁니다.", "지우기", "취소", true)) History.Clear(); };
            Full(hc, hsum); Full(hc, hlist); Full(hc, hclear);
            f.Controls.Add(hc);
            int hver = -1;
            void FillHistory()
            {
                hver = History.Version;
                var all = History.Read(500);
                var today = all.Where(x => x.Time.Date == DateTime.Today).ToList();
                hsum.Text = all.Count == 0 ? I18n.T("아직 정리한 기록이 없습니다.") : I18n.F("오늘 {0}번 · {1} 확보  ·  전체 {2}번 · {3} 확보", today.Count, Kit.Size(today.Sum(x => x.Freed)), all.Count, Kit.Size(all.Sum(x => x.Freed)));
                hlist.Text = string.Join("\n", all.Take(6).Select(x => x.Time.ToString(x.Time.Date == DateTime.Today ? "HH:mm" : "MM-dd HH:mm") + "   " + I18n.T(x.Source) + "   +" + Kit.Size(x.Freed) + "   " + History.DoneText(x.Done)));
                hlist.Visible = all.Count > 0; hclear.Visible = all.Count > 0;
            }
            FillHistory();

            void Update()
            {
                var s = Monitor.Status; if (s == null) return;
                big.Text = Kit.Size(s.InUse) + "  /  " + Kit.Size(s.Total);
                sub.Text = I18n.F("{0}% 사용 중 · 사용 가능 {1}", (int)Math.Round(s.UsedRatio * 100), Kit.Size(s.Available));
                var parts = new List<(long, Color, string)> { (s.InUse - Math.Max(0, s.Modified), t.Accent, "사용 중") };
                if (s.Modified >= 0) parts.Add((s.Modified, Kit.Mix(t.Accent, t.Warn, 0.7), "수정됨"));
                if (s.Standby >= 0) { parts.Add((s.Standby, Kit.Mix(t.Surface2, t.Accent, 0.35), "대기 (캐시)")); parts.Add((s.Free, t.Surface2, "여유")); }
                else parts.Add((s.Available, t.Surface2, "사용 가능"));
                bar.Total = s.Total; bar.Parts = parts.ToArray(); bar.Invalidate();
                lock (Procs.SysHist) spark.Values = Procs.SysHist.Select(x => s.Total > 0 ? x.used / (double)s.Total : 0).ToList();
                spark.Invalidate();
                vals["커밋"].Text = Kit.Size(s.CommitTotal) + " / " + Kit.Size(s.CommitLimit);
                vals["캐시"].Text = Kit.Size(s.Cache);
                vals["압축됨"].Text = s.Compressed >= 0 ? Kit.Size(s.Compressed) : "—";
                vals["커널 (페이징 · 비페이징)"].Text = Kit.Size(s.KernelPaged) + " · " + Kit.Size(s.KernelNonpaged);
                vals["프로세스"].Text = s.Processes.ToString("N0");
                vals["스레드 · 핸들"].Text = s.Threads.ToString("N0") + " · " + s.Handles.ToString("N0");
                if (hver != History.Version) FillHistory();
                if (fcOn)
                {
                    var (ram, com) = Labs.Predict(s);
                    string Mins(double m) => m < 60 ? I18n.F("{0}분", Math.Max(1, (int)m)) : I18n.F("{0}시간", (m / 60).ToString("0.0"));
                    fc.Text = ram == -2 ? I18n.T("🧪 예측: 기록을 모으는 중입니다…")
                        : ram >= 0 && (com < 0 || ram <= com) ? I18n.F("🧪 예측: 이 속도면 약 {0} 뒤 RAM 이 가득 찹니다", Mins(ram))
                        : com >= 0 ? I18n.F("🧪 예측: 이 속도면 약 {0} 뒤 커밋이 한도에 닿습니다 ('메모리 부족' 오류)", Mins(com))
                        : I18n.T("🧪 예측: 최근 5분 동안 메모리가 꾸준히 늘지 않았습니다");
                    fc.ForeColor = (ram >= 0 && ram < 30) || (com >= 0 && com < 30) ? t.Danger : t.SubText;
                }
                if (pgOn)
                {
                    double pps = Labs2.PagesPerSec;
                    pg.Text = pps < 0 ? I18n.T("🧪 페이징: 재는 중…") : I18n.F("🧪 페이징: 디스크에서 초당 {0} MB 읽는 중 (최근 1분 평균)", (pps * 4096 / 1048576).ToString("0.00"));
                    pg.ForeColor = pps >= 500 ? t.Danger : pps >= 100 ? t.Warn : t.SubText;
                }
            }
            Update();
            _live = Update;
        }

        // ── RAM 모듈 ──
        void BuildModules(FlowLayoutPanel f)
        {
            var t = T.Cur;
            Header(f, "RAM 모듈", "메인보드가 알려 주는(SMBIOS) 메모리 모듈 정보입니다.");
            if (_ram == null) _ram = Modules.Read();
            var r = _ram;
            var sum = new TCard(Kit.Size(r.Total) + (r.Modules.FirstOrDefault(m => !m.Empty)?.Type is string ty && ty != "" ? "  " + ty : ""), r.Error != null ? I18n.T("모듈 정보를 읽지 못했습니다: ") + r.Error : null);
            var used = r.Modules.Where(m => !m.Empty).ToList();
            Row(sum, "슬롯", L.Text(r.Slots > 0 ? I18n.F("{0}개 중 {1}개 사용 · 빈 슬롯 {2}개", r.Slots, r.Used, Math.Max(0, r.Slots - r.Used)) : I18n.F("모듈 {0}개 (슬롯 수를 알 수 없음)", r.Used)));
            Row(sum, "채널", L.Text(I18n.T(r.Channel)));
            if (used.Count > 0)
            {
                int rated = used.Max(m => m.Speed), conf = used.Min(m => m.Configured > 0 ? m.Configured : m.Speed);
                var sp = L.Text(I18n.F("정격 {0} MT/s · 실제 {1} MT/s", rated, conf));
                if (conf > 0 && rated > 0 && conf < rated) sp.ForeColor = t.Warn;
                Row(sum, "속도", sp);
                if (conf > 0 && rated > 0 && conf < rated) Full(sum, Sub("실제 속도가 정격보다 낮습니다. BIOS 에서 XMP / EXPO 프로필을 켜면 정격 속도로 동작할 수 있습니다 (메인보드 · CPU 지원 범위 안에서)."));
            }
            if (r.MaxCapacity > 0) Row(sum, "최대 용량", L.Text(I18n.F("메인보드 기준 {0}", Kit.Size(r.MaxCapacity))));
            f.Controls.Add(sum);
            foreach (var m in r.Modules)
            {
                var c = new TCard(m.Empty ? I18n.T("빈 슬롯") : (m.Slot + (m.Bank != "" && m.Bank != m.Slot ? "  ·  " + m.Bank : "")), m.Empty ? I18n.T("모듈을 더 꽂을 수 있습니다") : null);
                if (!m.Empty)
                {
                    Row(c, "용량", L.Text(Kit.Size(m.Capacity) + (m.Type != "" ? "  " + m.Type : "") + (m.Form != "" ? "  " + m.Form : "")));
                    Row(c, "속도", L.Text(m.Configured > 0 && m.Configured != m.Speed ? I18n.F("정격 {0} MT/s · 실제 {1} MT/s", m.Speed, m.Configured) : m.Speed + " MT/s"));
                    Row(c, "제조사", L.Text(m.Maker == "" ? "—" : m.Maker));
                    Row(c, "제품명", L.Text(m.Part == "" ? "—" : m.Part));
                    if (m.VoltageMv > 0) Row(c, "전압", L.Text((m.VoltageMv / 1000.0).ToString("0.00") + " V"));
                }
                f.Controls.Add(c);
            }
            var re = new TButton("다시 읽기", BtnKind.Normal, "");
            re.Click += (s, e) => { _ram = null; RefreshPage(); };
            f.Controls.Add(re);
        }

        // ── 프로세스 ──
        Control ListFrame(string title, string desc, TList list, out FlowLayoutPanel tools, out Label status)
        {
            var t = T.Cur;
            var p = new Panel { BackColor = t.Window, Padding = new Padding(T.Dpi(28), T.Dpi(20), T.Dpi(20), T.Dpi(14)) };
            var head = new FlowLayoutPanel { Dock = DockStyle.Top, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, BackColor = t.Window };
            Header(head, title, desc);
            var tl = tools = new FlowLayoutPanel { AutoSize = true, WrapContents = true, BackColor = t.Window, Margin = new Padding(0, 0, 0, T.Dpi(10)) };
            head.Controls.Add(tl);
            status = new Label { Dock = DockStyle.Bottom, Height = T.Fh(30), ForeColor = t.SubText, BackColor = t.Window, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true };
            var frame = new Panel { Dock = DockStyle.Fill, BackColor = t.Border, Padding = new Padding(1) };
            list.Dock = DockStyle.Fill; list.SetRowHeight(30);
            frame.Controls.Add(list);
            p.Controls.Add(frame); p.Controls.Add(status); p.Controls.Add(head);
            p.Resize += (s, e) => tl.MaximumSize = new Size(Math.Max(100, p.ClientSize.Width - p.Padding.Horizontal), 0);
            return p;
        }

        sealed class Group { public string Name; public List<PInfo> Ps; public long Priv, Commit, Ws; }

        Control BuildProcs()
        {
            var t = T.Cur;
            var list = new TList { BarColumn = 5 };
            list.Col("이름", 240).Col("메모리", 100, 1).Col("커밋", 100, 1).Col("작업 집합", 100, 1).Col("PID · 개수", 90, 1).Col("차지하는 비율", 200);
            var page = ListFrame("프로세스", "메모리 = 작업 관리자와 같은 '개인 작업 집합'. 커밋 = 그 앱이 예약한 전체 메모리. 오른쪽 클릭으로 정리 · 제한 · 끝내기.", list, out var tools, out var status);
            var grp = new TCheck("앱별로 묶기") { Checked = _group };
            var search = new TInput(T.Dpi(220)); search.Box.Text = "";
            var csv = new TButton("CSV 로 저장", BtnKind.Normal, "") { Margin = new Padding(T.Dpi(12), 0, 0, 0) };
            csv.Click += (s, e) => SaveCsv();
            tools.Controls.Add(grp); tools.Controls.Add(search); tools.Controls.Add(csv);
            try { SendMessage(search.Box.Handle, 0x1501, (IntPtr)1, I18n.T("이름으로 찾기")); } catch { }
            list.Sortable = true;
            void Fill()
            {
                var ps = Monitor.Processes; var st = Monitor.Status;
                if (ps == null || st == null) return;
                string q = search.Box.Text.Trim();
                var rows = new List<TRow>();
                long total = Math.Max(1, st.Total);
                if (_group)
                {
                    foreach (var g in ps.GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase).Select(g => new Group { Name = g.Key, Ps = g.ToList(), Priv = g.Sum(x => x.PrivateWs), Commit = g.Sum(x => x.Commit), Ws = g.Sum(x => x.WorkingSet) }))
                    {
                        if (q != "" && g.Name.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0) continue;
                        rows.Add(new TRow(g, g.Name, Kit.Size(g.Priv), Kit.Size(g.Commit), Kit.Size(g.Ws), g.Ps.Count > 1 ? I18n.F("{0}개", g.Ps.Count) : g.Ps[0].Pid.ToString(), Pct(g.Priv, total)) { Bar = g.Priv / (double)total }
                            .K(g.Name, g.Priv, g.Commit, g.Ws, g.Ps.Count, g.Priv));
                    }
                }
                else
                    foreach (var p in ps)
                    {
                        if (q != "" && p.Name.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0) continue;
                        rows.Add(new TRow(p, p.Name, Kit.Size(p.PrivateWs), Kit.Size(p.Commit), Kit.Size(p.WorkingSet), p.Pid.ToString(), Pct(p.PrivateWs, total)) { Bar = p.PrivateWs / (double)total }
                            .K(p.Name, p.PrivateWs, p.Commit, p.WorkingSet, p.Pid, p.PrivateWs));
                    }
                if (list.Rows.Count == 0 && !_sorted) { rows.Sort((a, b) => ((long)b.Keys[1]).CompareTo((long)a.Keys[1])); }
                int top = list.TopItem?.Index ?? 0;
                list.SetRows(rows);
                try { if (top > 0 && top < rows.Count) list.TopItem = list.Items[top]; } catch { }
                status.Text = I18n.F("프로세스 {0}개 · 개인 작업 집합 합계 {1}", ps.Count, Kit.Size(ps.Sum(p => p.PrivateWs)));
            }
            list.ColumnClick += (s, e) => _sorted = true;
            grp.CheckedChanged += (s, e) => { _group = grp.Checked; list.SetRows(new TRow[0]); Fill(); };
            search.Box.TextChanged += (s, e) => Fill();
            list.RowMenu = r => ProcMenu(r);
            list.RowActivated += r => { var p = (r.Tag as PInfo) ?? (r.Tag as Group)?.Ps[0]; if (p?.Path != null) Kit.Reveal(p.Path); };
            Fill();
            _live = Fill;
            return page;
        }
        static bool _sorted;

        void SaveCsv()
        {
            var ps = Monitor.Processes;
            if (ps == null || ps.Count == 0) return;
            using (var d = new SaveFileDialog { Filter = "CSV (*.csv)|*.csv", FileName = "MemNow-" + DateTime.Now.ToString("yyyyMMdd-HHmm") + ".csv", Title = I18n.T("프로세스 목록 저장") })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    int n = Export.Csv(d.FileName, ps.ToList());
                    string file = d.FileName;
                    Banner(I18n.F("프로세스 {0}개를 저장했습니다: {1}", n, Path.GetFileName(file)), ("폴더 열기", () => { Kit.Reveal(file); Banner(null); }, false), ("닫기", () => Banner(null), false));
                }
                catch (Exception ex) { Dialogs.Error(this, I18n.T("저장하지 못했습니다: ") + ex.Message); }
            }
        }
        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, string l);
        static string Pct(long v, long total) => (v * 100.0 / total).ToString(v * 100.0 / total < 10 ? "0.0" : "0") + "%";

        ContextMenuStrip ProcMenu(TRow r)
        {
            var ps = r.Tag is Group g ? g.Ps : new List<PInfo> { (PInfo)r.Tag };
            string name = ps[0].Name;
            var m = new ContextMenuStrip();
            m.Items.Add(I18n.T("작업 집합 비우기"), null, (s, e) => { int n = ps.Count(p => Procs.Trim(p.Pid)); Banner(I18n.F("{0}: {1}개 프로세스의 작업 집합을 비웠습니다.", name, n), ("닫기", () => Banner(null), false)); Monitor.Sample(); });
            m.Items.Add(I18n.T("메모리 우선순위 낮추기"), null, (s, e) => { int n = ps.Count(p => Procs.SetPriority(p.Pid, 1)); Banner(I18n.F("{0}: {1}개 프로세스의 메모리 우선순위를 낮췄습니다.", name, n), ("닫기", () => Banner(null), false)); });
            m.Items.Add(I18n.T("제한 규칙 만들기…"), null, (s, e) => { _newRuleExe = name + ".exe"; _newRuleMb = (int)Math.Max(64, ps.Max(p => p.PrivateWs) / 1048576 / 64 * 64); ShowPage("limits"); });
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(I18n.T("파일 위치 열기"), null, (s, e) => { var p = ps.FirstOrDefault(x => x.Path != null); if (p != null) Kit.Reveal(p.Path); });
            m.Items.Add(I18n.T("끝내기"), null, (s, e) =>
            {
                if (!Dialogs.Confirm(this, I18n.F("{0} ({1}개 프로세스)를 끝냅니다. 저장하지 않은 내용은 사라집니다.", name, ps.Count), "끝내기", "취소", true)) return;
                foreach (var p in ps) Procs.Kill(p.Pid);
                Monitor.Sample();
            });
            foreach (ToolStripItem it in m.Items) it.Enabled = Kit.IsAdmin || it.Text == I18n.T("파일 위치 열기") || it.Text == I18n.T("끝내기");
            bool excluded = Exclusions.Set().Contains(name);
            m.Items.Insert(3, new ToolStripMenuItem(I18n.T(excluded ? "자동 정리 제외 풀기" : "자동 정리에서 제외"), null, (s, e) =>
            {
                if (excluded) Exclusions.Remove(name); else Exclusions.Add(name);
                Banner(I18n.F(excluded ? "{0}: 다시 자동 정리 대상입니다." : "{0}: 자동 정리 프리셋 · 실험 기능이 이 앱을 건드리지 않습니다.", name), ("닫기", () => Banner(null), false));
            }));
            return m;
        }

        // ── 누수 감지 ──
        Control BuildLeaks()
        {
            var t = T.Cur;
            var list = new TList();
            list.Col("이름", 220).Col("PID", 80, 1).Col("증가 속도", 120, 1).Col("처음 → 지금", 200, 1).Col("관찰", 90, 1).Col("확신도", 90, 1);
            var page = ListFrame("누수 감지", "MemNow 가 켜져 있는 동안 10초마다 각 앱의 커밋 메모리를 기록해, 꾸준히 늘기만 하는 앱을 찾습니다 (5분 이상 관찰 · 분당 1 MB 이상 · 직선에 가까운 증가).", list, out var tools, out var status);
            var spark = new Spark(T.Dpi(420), T.Dpi(46)) { Line = t.Warn, Fit = true, Margin = new Padding(T.Dpi(12), 0, 0, 0) };
            tools.Controls.Add(spark);
            void Fill()
            {
                var leaks = Procs.Leaks();
                list.SetRows(leaks.Select(l => new TRow(l, l.Name, l.Pid.ToString(), I18n.F("{0} MB/분", l.MbPerMin.ToString("0.0")), Kit.Size(l.Start) + " → " + Kit.Size(l.Now), I18n.F("{0}분", (int)l.Minutes), (l.R2 * 100).ToString("0") + "%") { Fore = l.MbPerMin > 10 ? t.Danger : t.Warn }
                    .K(l.Name, l.Pid, l.MbPerMin, l.Now - l.Start, l.Minutes, l.R2)));
                double w = Procs.WatchedMinutes;
                status.Text = leaks.Count > 0 ? I18n.F("의심 {0}개 · {1}분째 관찰 중", leaks.Count, (int)w) : w < 5 ? I18n.F("관찰 중… ({0}분 / 최소 5분) — 창을 닫아도 알림 영역에서 계속 기록합니다.", (int)w) : I18n.F("{0}분 동안 꾸준히 늘어나는 앱이 없습니다.", (int)w);
                var sel = list.SelectedRows.FirstOrDefault()?.Tag as Leak ?? leaks.FirstOrDefault();
                if (sel != null) { var h = Procs.HistoryOf(sel.Pid); long mx = Math.Max(1, h.Count > 0 ? h.Max(x => x.v) : 1); spark.Values = h.Select(x => x.v / (double)mx).ToList(); } else spark.Values.Clear();
                spark.Visible = spark.Values.Count > 1; spark.Invalidate();
            }
            list.SelectedIndexChanged += (s, e) => Fill();
            list.RowMenu = r => { var l = (Leak)r.Tag; var p = Monitor.Processes.FirstOrDefault(x => x.Pid == l.Pid); return p == null ? null : ProcMenu(new TRow(p)); };
            Fill();
            int tick = 0;
            _live = () => { if (++tick % 5 == 0) Fill(); };
            return page;
        }

        // ── 제한 ──
        static string _newRuleExe; static int _newRuleMb = 1024;
        void BuildLimits(FlowLayoutPanel f)
        {
            var t = T.Cur;
            Header(f, "메모리 제한", "앱마다 메모리 상한이나 우선순위를 정합니다. MemNow 가 켜져 있는 동안 새로 실행되는 프로세스에도 자동으로 적용됩니다.");
            var add = new TCard("새 규칙");
            var exe = new TInput(T.Dpi(240)); exe.Box.Text = _newRuleExe ?? "";
            var mode = new TCombo(T.Dpi(260), I18n.T("작업 집합 상한 (부드럽게)"), I18n.T("커밋 하드 상한 (엄격)"), I18n.T("메모리 우선순위 낮춤"));
            mode.SelectedIndex = 0;
            var mb = new TNumber(64, 262144, 110) { Increment = 64 }; mb.Value = _newRuleMb;
            var ok = new TButton("추가", BtnKind.Primary, "");
            Row(add, "실행 파일", exe);
            Row(add, "방식", mode);
            Row(add, "상한 (MB)", mb);
            var hint = Sub("");
            void Hint() { hint.Text = I18n.T(mode.SelectedIndex == 0 ? "넘는 부분은 디스크 · 대기 목록으로 밀려납니다. 앱은 계속 동작하지만 느려질 수 있습니다." : mode.SelectedIndex == 1 ? "넘으면 그 앱의 메모리 할당이 실패합니다. 앱이 오류를 내거나 꺼질 수 있으니 조심해서 쓰세요." : "메모리가 모자랄 때 이 앱의 메모리부터 밀려납니다. 상한은 쓰지 않습니다."); mb.Enabled = mode.SelectedIndex != 2; }
            mode.SelectedIndexChanged += (s, e) => Hint(); Hint();
            Full(add, hint); Full(add, ok);
            ok.Click += (s, e) =>
            {
                string x = exe.Box.Text.Trim();
                if (x == "") { Dialogs.Info(this, "실행 파일 이름을 적으세요 (예: chrome.exe)."); return; }
                if (!x.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) x += ".exe";
                Procs.Rules.RemoveAll(r => string.Equals(r.Exe, x, StringComparison.OrdinalIgnoreCase));
                Procs.Rules.Add(new Rule { Exe = x, Mode = new[] { "ws", "hard", "low" }[mode.SelectedIndex], Mb = (int)mb.Value });
                Procs.SaveRules(); _newRuleExe = null;
                Monitor.Sample(); RefreshPage();
            };
            add.Enabled = Kit.IsAdmin;
            f.Controls.Add(add);
            var cur = new TCard("규칙", Procs.Rules.Count == 0 ? I18n.T("아직 규칙이 없습니다. 프로세스 페이지에서 오른쪽 클릭 → '제한 규칙 만들기' 로도 만들 수 있습니다.") : null);
            foreach (var r in Procs.Rules.ToList())
            {
                string desc = r.Mode == "hard" ? I18n.F("커밋 하드 상한 {0} MB", r.Mb) : r.Mode == "low" ? I18n.T("메모리 우선순위 낮춤") : I18n.F("작업 집합 상한 {0} MB", r.Mb);
                var del = new TButton("삭제", BtnKind.Normal, "");
                var rr = r;
                del.Click += (s, e) => { Procs.Rules.Remove(rr); Procs.SaveRules(); RefreshPage(); };
                var row = L.Row(new Label { Text = r.Exe, AutoSize = true, Font = t.Bold, ForeColor = t.Text, BackColor = Color.Transparent, Margin = new Padding(0, T.Dpi(8), T.Dpi(12), 0) }, L.Text(desc, true), del);
                Full(cur, row);
            }
            Full(cur, Sub("규칙은 다음에 프로세스가 실행될 때도 적용됩니다. 이미 걸린 하드 상한은 그 프로세스가 끝날 때까지 유지됩니다."));
            f.Controls.Add(cur);

            // 자동 정리 제외 앱
            var exl = Exclusions.List;
            var exc = new TCard("자동 정리 제외", "여기 있는 앱은 자동 정리 프리셋(효율 · 극한)과 실험 기능이 작업 집합을 비우거나 메모리 우선순위를 낮추지 않습니다 (게임 · 방송 · 음악 앱 등)");
            var exIn = new TInput(T.Dpi(240)); exIn.Box.Text = "";
            try { SendMessage(exIn.Box.Handle, 0x1501, (IntPtr)1, I18n.T("예: obs64.exe")); } catch { }
            var exAdd = new TButton("추가", BtnKind.Primary, "");
            exAdd.Click += (s, e) => { if (Exclusions.Add(exIn.Box.Text)) RefreshPage(); else if (Exclusions.Norm(exIn.Box.Text) == "") Dialogs.Info(this, "실행 파일 이름을 적으세요 (예: chrome.exe)."); };
            Full(exc, L.Row(exIn, exAdd));
            if (exl.Count == 0) Full(exc, Sub("아직 없습니다. 프로세스 페이지에서 오른쪽 클릭 → '자동 정리에서 제외' 로도 넣을 수 있습니다."));
            foreach (var x in exl)
            {
                var del = new TButton("빼기", BtnKind.Normal, "");
                var xx = x;
                del.Click += (s, e) => { Exclusions.Remove(xx); RefreshPage(); };
                Full(exc, L.Row(new Label { Text = x + ".exe", AutoSize = true, Font = t.Bold, ForeColor = t.Text, BackColor = Color.Transparent, Margin = new Padding(0, T.Dpi(8), T.Dpi(12), 0) }, del));
            }
            f.Controls.Add(exc);
        }

        // ── 설정 ──
        void BuildMore(FlowLayoutPanel f)
        {
            var c = new TCard("알림 영역", "자동 정리 프리셋 · 제한 규칙 · 메모리 경고는 MemNow 가 켜져 있을 때만 동작합니다");
            var tr = new TCheck("창을 닫으면 알림 영역에서 계속 실행 (프리셋 · 규칙 · 경고가 켜져 있을 때)") { Checked = TrayOn };
            tr.CheckedChanged += (s, e) => Kit.Set("tray", tr.Checked);
            Full(c, tr);
            var tp = new TCheck("알림 영역 아이콘에 메모리 사용률(%) 표시 — 창이 열려 있어도 늘 보임 (80% 주황 · 90% 빨강)") { Checked = TrayPercent };
            tp.CheckedChanged += (s, e) => { TrayPercent = tp.Checked; UpdateTray(); };
            Full(c, tp);
            var al = new TCheck("메모리 경고 — 사용률이 기준을 넘거나 커밋이 한도에 가까우면 알림") { Checked = Alerts.On };
            var opts = Alerts.Choices.Contains(Alerts.Percent) ? Alerts.Choices : Alerts.Choices.Concat(new[] { Alerts.Percent }).OrderBy(x => x).ToArray();   // CLI 로 정한 값도 보이게
            var pc = new TCombo(110, opts.Select(x => (object)(x + "%")).ToArray());
            pc.SelectedIndex = Math.Max(0, Array.IndexOf(opts, Alerts.Percent));
            pc.Enabled = al.Checked;
            al.CheckedChanged += (s, e) => { Alerts.On = al.Checked; pc.Enabled = al.Checked; };
            pc.SelectedIndexChanged += (s, e) => Alerts.Percent = opts[pc.SelectedIndex];
            Full(c, al);
            Full(c, L.Row(L.Text(I18n.T("기준"), false), pc));
            Full(c, Sub("MemNow 는 Windows 시작 시 자동으로 실행되지 않습니다. 필요할 때 켜 두세요."));
            f.Controls.Add(c);
        }

        // ── 실험실 ──
        void BuildLabs(FlowLayoutPanel f)
        {
            var t = T.Cur;
            Header(f, "실험실", "아직 다듬는 중인 기능입니다. 모두 기본으로 꺼져 있고, 꺼 두면 MemNow 동작에 아무 영향이 없습니다.");
            var warn = new TCard("주의");
            var wl = L.Text(I18n.T("실험 기능은 불안정하거나 예고 없이 바뀌거나 빠질 수 있습니다. 문제가 생기면 끄세요."), false, 640); wl.ForeColor = t.Warn; wl.Font = t.Bold;
            Full(warn, wl);
            f.Controls.Add(warn);

            var c = new TCard("실험 기능");
            void Lab(string key, string name, string desc, bool needAdmin, string confirm = null, Action changed = null)
            {
                var ck = new TCheck("🧪 " + I18n.T(name)) { Checked = Labs.On(key) };
                bool busy = false;
                ck.CheckedChanged += (s, e) =>
                {
                    if (busy) return;
                    if (ck.Checked && confirm != null && !Dialogs.Confirm(this, confirm, "켜기", "취소", true)) { busy = true; ck.Checked = false; busy = false; return; }
                    Labs.Set(key, ck.Checked);
                    changed?.Invoke();
                };
                ck.Enabled = !needAdmin || Kit.IsAdmin;
                Full(c, ck);
                var d = Sub(I18n.T(desc) + (needAdmin && !Kit.IsAdmin ? "  " + I18n.T("(관리자 권한 필요)") : ""));
                d.Margin = new Padding(T.Dpi(30), 0, 0, T.Dpi(10));
                c.Body.Controls.Add(d, 0, c.Body.RowCount++); c.Body.SetColumnSpan(d, 2);
            }
            Lab(Labs.IdleClean, "유휴 정리", "5분 넘게 키보드 · 마우스를 쓰지 않으면 수정된 메모리 · 대기 메모리를 비우고 같은 페이지를 합칩니다 (자리를 비울 때마다 한 번). 돌아온 직후 앱이 잠깐 느릴 수 있습니다.", true);
            Lab(Labs.GameClean, "전체 화면 정리", "게임 등 전체 화면 앱이 앞에 오면 대기 메모리를 한 번 비우고 그 앱의 메모리 우선순위를 보통으로 올립니다. 전체 화면 동안에는 효율 · 극한 프리셋이 앱을 건드리지 않습니다.", true);
            Lab(Labs.LeakGuard, "누수 앱 자동 조치", "누수 감지 확신도 90% 이상 · 분당 5 MB 이상 느는 앱의 작업 집합을 비우고 메모리 우선순위를 낮춘 뒤 알립니다 (앱마다 한 번, 앞 창 · 제외 앱 빼고).", true,
                I18n.T("누수가 의심되는 다른 앱의 작업 집합을 MemNow 가 알아서 비우고 메모리 우선순위를 낮춥니다.\n\n그 앱이 느려질 수 있고, 정상적으로 메모리를 늘리는 앱을 잘못 판단할 수도 있습니다. 켤까요?"));
            Lab(Labs.Forecast, "가득 참 예측", "한눈에 페이지에 최근 5분 추세로 RAM 이 가득 차거나 커밋이 한도에 닿기까지 남은 시간을 보여 줍니다. 추세가 바뀌면 크게 틀릴 수 있습니다.", false);
            Lab(Labs2.MinTrim, "최소화 앱 비우기", "모든 창이 10분 넘게 최소화된 앱의 작업 집합을 한 번 비워 다른 앱이 RAM 을 쓰게 합니다 (제외 앱 빼고). 다시 열 때 잠깐 느릴 수 있습니다.", true);
            Lab(Labs2.PagingWarn, "페이징 경고", "RAM 이 모자라 디스크(페이지 파일)에서 계속 읽어 들이면 (최근 1분 평균 초당 2 MB 이상 · 사용률 85% 이상) 알리고, 한눈에 페이지에 지금 속도를 보여 줍니다.", false);
            f.Controls.Add(c);

            // 시스템 튜닝: Windows 설정을 바꿈 — 켤 때 경고 · 원래 값 백업 · 끄면 정확히 복원
            var sc = new TCard("시스템 튜닝", "Windows 설정(레지스트리)을 바꿔 메모리를 아낍니다. 켤 때 바꾸기 전 값을 저장해 두고, 끄면 정확히 그 값으로 되돌립니다.");
            var revert = new TButton("모두 되돌리기", BtnKind.Normal, "");
            void SysLab(SysTweak tw)
            {
                bool has = SysTweaks.HasBackup(tw);
                var ck = new TCheck("🧪 " + I18n.T(tw.Name)) { Checked = has };
                bool busy = false;
                var st = Sub("");
                var d = Sub(I18n.T(tw.Desc) + (!SysTweaks.CanWrite(tw) ? "  " + I18n.T("(관리자 권한 필요)") : ""));
                void State()
                {
                    bool b = SysTweaks.HasBackup(tw);
                    st.Text = !b ? "" : SysTweaks.IsApplied(tw) ? I18n.T(tw.Reboot ? "적용됨 (다시 시작한 뒤부터 효과)" : "적용됨") : I18n.T("MemNow 가 바꿨지만 지금 값이 다릅니다 (다른 프로그램이 바꿈). 끄면 원래 값으로 되돌립니다.");
                    st.ForeColor = b ? t.Accent : t.SubText; st.Visible = b;
                    d.Margin = new Padding(T.Dpi(30), 0, 0, b ? 0 : T.Dpi(10));
                }
                ck.CheckedChanged += (s, e) =>
                {
                    if (busy) return;
                    string err;
                    if (ck.Checked)
                    {
                        if (tw.Id == SysTweaks.KernelRam && Monitor.Status != null && Monitor.Status.Total < (8L << 30)) { Dialogs.Info(this, I18n.T("RAM 이 8 GB 보다 적은 PC 에서는 오히려 느려질 수 있어 켤 수 없습니다.")); busy = true; ck.Checked = false; busy = false; return; }
                        if (!SysWarn(tw)) { busy = true; ck.Checked = false; busy = false; return; }
                        err = SysTweaks.Apply(tw);
                    }
                    else err = SysTweaks.Revert(tw);
                    if (err != null) { Dialogs.Error(this, I18n.T(ck.Checked ? "바꾸지 못했습니다." : "되돌리지 못했습니다.") + "\n\n" + err); busy = true; ck.Checked = SysTweaks.HasBackup(tw); busy = false; }
                    Labs.Set(tw.Id, SysTweaks.HasBackup(tw));
                    if (err == null && tw.Reboot) Banner(I18n.T("Windows 를 다시 시작해야 적용됩니다."), ("닫기", () => Banner(null), false));
                    State(); revert.Enabled = SysTweaks.AnyBackup;
                };
                ck.Enabled = SysTweaks.CanWrite(tw) || has;
                Full(sc, ck);
                st.Margin = new Padding(T.Dpi(30), T.Dpi(2), 0, T.Dpi(10));
                sc.Body.Controls.Add(d, 0, sc.Body.RowCount++); sc.Body.SetColumnSpan(d, 2);
                sc.Body.Controls.Add(st, 0, sc.Body.RowCount++); sc.Body.SetColumnSpan(st, 2);
                State();
            }
            foreach (var tw in SysTweaks.All) SysLab(tw);
            revert.Enabled = SysTweaks.AnyBackup;
            revert.Click += (s, e) =>
            {
                if (!Dialogs.Confirm(this, I18n.T("실험실이 바꾼 Windows 설정을 모두 바꾸기 전 값으로 되돌립니다."), "되돌리기", "취소")) return;
                var fails = SysTweaks.RevertAll();
                if (fails.Count > 0) Dialogs.Error(this, I18n.T("일부를 되돌리지 못했습니다.") + "\n\n" + string.Join("\n", fails));
                else Dialogs.Info(this, I18n.T("모두 원래대로 되돌렸습니다. 커널 메모리 고정을 되돌렸다면 다시 시작해야 적용됩니다."));
                RefreshPage();
            };
            Full(sc, revert);
            Full(sc, Sub("MemNow 를 제거할 때도 자동으로 되돌립니다. 명령 줄: memnow labs revert"));
            f.Controls.Add(sc);
        }

        /// <summary>시스템 튜닝 경고: 바꾸는 값 · 문제 · 되돌리는 법. 위험이 큰 것은 문구 입력</summary>
        bool SysWarn(SysTweak tw)
        {
            string phrase = I18n.T("켭니다");
            TInput inp = null;
            int r = Dialogs.Custom(this, "🧪 " + I18n.T(tw.Name) + " — " + I18n.T("시스템 설정 변경"), I18n.T(tw.Warn), new[] { "이해했고 켭니다", "취소" }, b =>
            {
                if (!tw.Typed) return;
                var t = T.Cur;
                b.Body.Controls.Add(new Label { Text = I18n.F("확인을 위해 아래에 '{0}' 라고 입력하세요.", phrase), AutoSize = true, ForeColor = t.Warn, BackColor = Color.Transparent, Font = t.Bold, Margin = new Padding(0, T.Dpi(4), 0, T.Dpi(4)) });
                inp = new TInput(300);
                b.Body.Controls.Add(inp);
                b.CanClose = i => i != 0 || inp.Box.Text.Trim() == phrase;
                b.Shown += (s, e) => inp.Box.Focus();
            }, 620);
            return r == 0;
        }

        // DevShot 용 예시
        public static void Demo()
        {
            Procs.DryRun = true;
            _ram = new RamInfo { Slots = 4, MaxCapacity = 128L << 30 };
            _ram.Modules.Add(new RamModule { Slot = "DIMM_A2", Bank = "BANK 1", Maker = "SK hynix", Part = "HMCG88AGBUA081N", Capacity = 16L << 30, Speed = 5600, Configured = 4800, VoltageMv = 1100, Type = "DDR5", Form = "DIMM" });
            _ram.Modules.Add(new RamModule { Slot = "DIMM_B2", Bank = "BANK 3", Maker = "SK hynix", Part = "HMCG88AGBUA081N", Capacity = 16L << 30, Speed = 5600, Configured = 4800, VoltageMv = 1100, Type = "DDR5", Form = "DIMM" });
            _ram.Modules.Add(new RamModule { Empty = true, Slot = "(빈 슬롯)" }); _ram.Modules.Add(new RamModule { Empty = true, Slot = "(빈 슬롯)" });
            Monitor.Sample();
            var s = Monitor.Status; if (s.Standby < 0) { s.Standby = s.Available * 6 / 10; s.Free = s.Available - s.Standby; s.Modified = 300L << 20; s.Compressed = 420L << 20; }
            var rnd = new Random(3);
            lock (Procs.SysHist) { Procs.SysHist.Clear(); double v = 0.55; for (int i = 0; i < 300; i++) { v = Math.Max(0.3, Math.Min(0.9, v + (rnd.NextDouble() - 0.48) * 0.02)); Procs.SysHist.Add((DateTime.Now.AddSeconds(-600 + i * 2), (long)(v * s.Total), 0)); } }
            Procs.Seed(91234, "ExampleApp", 420L << 20, 6.5, 18); Procs.Seed(91235, "browser-helper", 180L << 20, 1.6, 25);
            if (Procs.Rules.Count == 0) { Procs.Rules.Add(new Rule { Exe = "chrome.exe", Mode = "ws", Mb = 4096 }); Procs.Rules.Add(new Rule { Exe = "Discord.exe", Mode = "low", Mb = 0 }); }
        }
    }
}
