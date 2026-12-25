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
            AddPage("home", "한눈에", "\uE9D9", BuildHome);
            AddPage("modules", "RAM 모듈", "\uE950", BuildModules);
            AddFillPage("procs", "프로세스", "\uE9F5", BuildProcs);
            AddFillPage("leaks", "누수 감지", "\uEB42", BuildLeaks);
            AddPage("limits", "제한", "\uE9E9", BuildLimits);
            ExtraSettings = BuildMore;
            AddSettingsPage();
            AddPage("labs", "실험실", "\uE9CA", BuildLabs);
            Monitor.Updated += OnSample;
            Presets.Cleaned += OnAutoClean;
            Alerts.Fired += OnAlert;
            Labs.Notice += OnLabNotice; Acts.Notice += OnActNotice;
            FormClosed += (s, e) => { Monitor.Updated -= OnSample; Presets.Cleaned -= OnAutoClean; Alerts.Fired -= OnAlert; Labs.Notice -= OnLabNotice; Acts.Notice -= OnActNotice; };
            if (!Kit.IsAdmin && !DevShot.On) Shown += (s, e) => Banner("관리자 권한이 없어 대기 메모리 · 정리 · 제한 기능이 꺼져 있습니다.", ("닫기", () => Banner(null), false));
            SetupTray();
            // 첫 실행 설정 마법사 (처음 켤 때 한 번 — 이미 쓰던 사람은 Program 에서 완료로 표시)
            if (!DevShot.On) Shown += (s, e) => { if (Started != null) { var st = Started; Started = null; BeginInvoke(new Action(() => AutoStarted(st))); } AutoStart.Check(this); };
            Kit.ShowRequested -= ShowFromOther; Kit.ShowRequested += ShowFromOther;
            if (FirstRun.Pending && Started == null && !DevShot.On) Shown += (s, e) => BeginInvoke(new Action(() => { if (!IsDisposed && FirstRun.Pending) FirstRun.Open(this); }));
        }

        /// <summary>Windows 와 함께 저절로 켜졌음 (첫 창에서 한 번 씀)</summary>
        internal static AutoLaunch Started;
        static bool _auto;   // 저절로 켜진 실행에서는 창을 닫아도 알림 영역에 남음
        void AutoStarted(AutoLaunch a)
        {
            if (IsDisposed) return; _auto = true;
            if (!a.Window && !Kit.ShowAsked) { Hide(); if (!TrayPercent) _tray.Icon = Icon; _tray.Visible = true; }
            if (a.Notify) _tray.ShowBalloonTip(4000, "MemUp", I18n.F("{0} 을(를) 관리자 권한으로 켰습니다.", "MemUp"), ToolTipIcon.Info);
        }
        static void ShowFromOther() { var f = Application.OpenForms.OfType<MainForm>().FirstOrDefault(); try { f?.BeginInvoke(new Action(ShowMain)); } catch { } }
        static bool TrayOn => Kit.GetBool("tray", true);
        /// <summary>알림 영역 아이콘은 '계속 실행' 을 켜 두면 늘 보임 (창을 열고 닫을 때마다 사라졌다 생기지 않게)</summary>
        internal static void SyncTray(bool windowOpen = true) { if (_tray != null && !DevShot.On) _tray.Visible = TrayPercent || TrayOn || !windowOpen; }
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
                string tip = "MemUp · " + I18n.F("메모리 {0}% ({1} / {2})", pct, Kit.Size(s.InUse), Kit.Size(s.Total));
                _tray.Text = tip.Length > 63 ? tip.Substring(0, 63) : tip;
                if (!_tray.Visible) _tray.Visible = true;
            }
            else if (_trayPct != -1)
            {
                _trayPct = -1; _tray.Text = "MemUp";
                var f = Application.OpenForms.OfType<MainForm>().FirstOrDefault();
                if (f != null) { _tray.Icon = f.Icon; SyncTray(f.Visible); }
            }
        }
        void SetupTray()
        {
            if (_tray != null) return;
            _tray = new NotifyIcon { Icon = Icon, Text = "MemUp", Visible = false };
            NoFlicker.KeepTrayIcon(_tray); SyncTray();
            _trayTimer = new Timer { Interval = 2000 };
            _trayTimer.Tick += (s, e) => UpdateTray();
            if (!DevShot.On) { _trayTimer.Start(); UpdateTray(); }
            var m = new ContextMenuStrip { Renderer = new TMenuRenderer() };
            m.Items.Add(I18n.T("열기"), null, (s, e) => ShowMain());
            m.Items.Add(I18n.T("지금 정리"), null, (s, e) => Task.Run(() => Mem.Clean(true, true, true, false, false, false, "알림 영역")));
            var wake = m.Items.Add(I18n.T("재워 둔 앱 모두 깨우기"), null, (s, e) => Sleep.WakeAll("알림 영역"));
            m.Opening += (s, e) => wake.Visible = Sleep.Any;
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(I18n.T("끝내기"), null, (s, e) => { _exit = true; _tray.Visible = false; foreach (Form f in Application.OpenForms.Cast<Form>().ToList()) f.Close(); });
            _tray.ContextMenuStrip = m;
            _tray.DoubleClick += (s, e) => ShowMain();
        }
        static void ShowMain() { var f = Application.OpenForms.OfType<MainForm>().FirstOrDefault(); if (f == null) return; f.Show(); f.WindowState = FormWindowState.Normal; f.Activate(); SyncTray(); }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.WindowsShutDown) { Sleep.WakeAll("Windows 를 끔"); Day.Flush(); }
            // 프리셋 · 제한이 켜져 있으면 창을 닫아도 알림 영역에서 계속 (설정으로 끔)
            bool busy = Kit.IsAdmin && (Presets.Current != "off" || Procs.Rules.Count > 0) || Alerts.On || _auto || Budgets.List.Count > 0 || Sleep.Any || Prep.Active;
            if (!_exit && !Rebuilding && e.CloseReason == CloseReason.UserClosing && TrayOn && busy)
            {
                e.Cancel = true; Hide();
                if (!TrayPercent) _tray.Icon = Icon;
                _tray.Visible = true;
                if (!Kit.GetBool("tray.told", false)) { Kit.Set("tray.told", true); _tray.ShowBalloonTip(4000, "MemUp", I18n.T("알림 영역에서 자동 정리 · 제한을 계속합니다. 끝내려면 아이콘을 오른쪽 클릭하세요."), ToolTipIcon.Info); }
            }
            base.OnFormClosing(e);
        }

        void OnAutoClean(Mem.CleanResult r) { }

        /// <summary>메모리 경고: 창이 보이면 배너, 알림 영역에 있으면 풍선 알림</summary>
        void OnAlert(string msg) => Notify(msg, "메모리 경고");
        void OnLabNotice(string msg) => Notify(msg, "MemUp 실험실");
        void OnActNotice(string title, string msg) => Notify(msg, title);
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
                        if (!was) { var tm = new Timer { Interval = 12000 }; tm.Tick += (s, e) => { tm.Dispose(); if (Visible) SyncTray(); }; tm.Start(); }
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
            // 지금 재워 두었거나 게임 준비 중이면 맨 위에 (바로 되돌릴 수 있게)
            int labVer = Sleep.Version + Prep.Version;
            var asleep = Cards.Asleep(RefreshPage); if (asleep != null) f.Controls.Add(asleep);
            if (Prep.Active) f.Controls.Add(Cards.GamePrep(RefreshPage));
            var card = new TCard("사용량");
            var big = new Label { AutoSize = true, Font = t.Huge, ForeColor = t.Text, BackColor = Color.Transparent, Margin = new Padding(0, 0, 0, T.Dpi(2)) };
            var sub = L.Text("", true);
            var why = L.Text("", false, 640); int whyTick = 0;
            var fc = L.Text("", true, 640); fc.ForeColor = t.Warn;
            bool fcOn = Labs.On(Labs.Forecast);
            var pg = L.Text("", true, 640);
            bool pgOn = Labs.On(Labs2.PagingWarn);
            var bar = new StackBar(w);
            var spark = new Spark(w, T.Dpi(90)) { Margin = new Padding(0, T.Dpi(8), 0, 0) };
            Full(card, big); Full(card, sub); Full(card, why); if (fcOn) Full(card, fc); if (pgOn) Full(card, pg); Full(card, bar); Full(card, spark);
            f.Controls.Add(card);

            var clean = new TCard("정리", Kit.IsAdmin ? "쓰지 않는 메모리를 비워 사용 가능 메모리를 늘립니다" : "관리자 권한이 필요합니다");
            var b1 = new TButton("가볍게", BtnKind.Normal, ""); var b2 = new TButton("대기 메모리 비우기", BtnKind.Normal, ""); var b3 = new TButton("모두 정리", BtnKind.Primary, "");
            var res = L.Text("", true);
            Full(clean, Actions(b1, b2, b3)); Full(clean, res);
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

            var pc = new TCard("자동 정리 프리셋", "MemUp 이 켜져 있는 동안 (창을 닫아도 알림 영역에서 계속)");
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
                if (labVer != Sleep.Version + Prep.Version) { RefreshSoon(); return; }
                if (whyTick++ % 5 == 0) { string y = Why.Pc(s, Monitor.Processes, Day.Load(DateTime.Today), DateTime.Now); if (why.Text != y) why.Text = y; }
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

        sealed class Group
        {
            public string Name; public List<PInfo> Ps; public long Priv, Commit, Ws;
            public override bool Equals(object o) => o is Group g && string.Equals(g.Name, Name, StringComparison.OrdinalIgnoreCase);
            public override int GetHashCode() => StringComparer.OrdinalIgnoreCase.GetHashCode(Name ?? "");
        }

        // ── 전후 사진 (프로세스 페이지 안) ──
        static string _photoA, _photoB;   // 비교하는 두 장의 Id (B 가 null 이면 '지금')
        void TakePhoto()
        {
            var ps = Monitor.Processes; var st = Monitor.Status; if (ps == null || st == null) return;
            try { var p = Photos.Take(DateTime.Now, st, ps); Banner(I18n.F("{0} 의 모습을 사진으로 남겼습니다. 앱을 켜거나 쓴 뒤에 비교해 보세요.", p.Time.ToString("HH:mm")), ("지금과 비교", () => { Banner(null); _photoA = p.Id; _photoB = null; RefreshPage(); }, true), ("닫기", () => Banner(null), false)); if (_photoA == null) RefreshPage(); }
            catch (Exception ex) { Dialogs.Error(this, I18n.T("저장하지 못했습니다: ") + ex.Message); }
        }
        Control BuildCompare(List<Photo> all, Photo a)
        {
            var t = T.Cur; var list = new TList();
            list.Col("이름", 150).Col("그때", 80, 1).Col("나중", 80, 1).Col("달라진 만큼", 95, 1).Col("왜", 205);
            var page = ListFrame("전후 비교", "두 순간 사이에 어떤 앱이 얼마나 늘고 줄었는지 봅니다. 4 MB 보다 적게 달라진 앱은 빼고 보여 줍니다.", list, out var tools, out var status);
            var ca = new TCombo(190, all.Select(x => (object)x.Label).ToArray()) { SelectedIndex = all.IndexOf(a) };
            var cb = new TCombo(190, new object[] { I18n.T("지금") }.Concat(all.Select(x => (object)x.Label)).ToArray()) { SelectedIndex = _photoB == null ? 0 : 1 + all.FindIndex(x => x.Id == _photoB) };
            var arrow = L.Text("→"); arrow.Margin = new Padding(0, T.Dpi(7), T.Dpi(6), 0);
            var name = new TButton("이름 붙이기"); var del = new TButton("사진 지우기"); var back = new TButton("비교 끝내기", BtnKind.Primary);
            foreach (var c in new Control[] { ca, arrow, cb, back, name, del }) tools.Controls.Add(c);
            ca.SelectedIndexChanged += (s, e) => { _photoA = all[ca.SelectedIndex].Id; RefreshPage(); };
            cb.SelectedIndexChanged += (s, e) => { _photoB = cb.SelectedIndex <= 0 ? null : all[cb.SelectedIndex - 1].Id; RefreshPage(); };
            back.Click += (s, e) => { _photoA = _photoB = null; RefreshPage(); };
            name.Click += (s, e) => { var v = Dialogs.Input(this, "왼쪽 사진에 붙일 이름 (예: 게임 켜기 전)", a.Note); if (v == null) return; try { Photos.Rename(a, v); } catch (Exception ex) { Dialogs.Error(this, I18n.T("저장하지 못했습니다: ") + ex.Message); } RefreshPage(); };
            del.Click += (s, e) => { if (!Dialogs.Confirm(this, I18n.F("왼쪽 사진 ({0}) 을 지웁니다.", a.Label), "지우기", "취소", true)) return; Photos.Remove(a.Id); if (_photoB == a.Id) _photoB = null; _photoA = null; RefreshPage(); };
            var fixedB = _photoB == null ? null : all.FirstOrDefault(x => x.Id == _photoB);
            void Fill()
            {
                var b = fixedB ?? Photo.From(DateTime.Now, Monitor.Status, Monitor.Processes);
                var d = Photos.Compare(a, b); string Sign(long v) => (v > 0 ? "+" : v < 0 ? "−" : "") + Kit.Size(Math.Abs(v));
                int top = list.TopItem?.Index ?? 0;
                list.SetRows(d.Select(x => new TRow(x.Name, x.Name, x.CountA == 0 ? "—" : Kit.Size(x.A), x.CountB == 0 ? "—" : Kit.Size(x.B), Sign(x.Delta), x.Reason()) { Fore = x.Delta >= 300L << 20 ? t.Warn : (Color?)null }.K(x.Name, x.A, x.B, x.Delta, x.Reason())));
                try { if (top > 0 && top < list.Rows.Count) list.TopItem = list.Items[top]; } catch { }
                status.Text = I18n.F("PC 전체 {0} → {1} ({2}) · 늘어난 앱 {3}개 · 줄어든 앱 {4}개", Kit.Size(a.Used), Kit.Size(b.Used), Sign(b.Used - a.Used), d.Count(x => x.Delta > 0), d.Count(x => x.Delta < 0));
            }
            Fill(); if (fixedB == null) _live = Fill;
            return page;
        }

        Control BuildProcs()
        {
            var t = T.Cur;
            var photos = Photos.List(); var pa = _photoA == null ? null : photos.FirstOrDefault(x => x.Id == _photoA);
            if (pa != null) return BuildCompare(photos, pa);
            var list = new TList { BarColumn = 5 };
            list.Col("이름", 240).Col("메모리", 100, 1).Col("커밋", 100, 1).Col("작업 집합", 100, 1).Col("PID · 개수", 90, 1).Col("차지하는 비율", 200);
            var page = ListFrame("프로세스", "메모리 = 작업 관리자와 같은 '개인 작업 집합'. 커밋 = 그 앱이 예약한 전체 메모리. 오른쪽 클릭으로 정리 · 제한 · 끝내기.", list, out var tools, out var status);
            var grp = new TCheck("앱별로 묶기") { Checked = _group };
            var search = new TInput(T.Dpi(220)); search.Box.Text = "";
            var csv = new TButton("CSV 로 저장", BtnKind.Normal, "") { Margin = new Padding(T.Dpi(12), 0, 0, 0) };
            csv.Click += (s, e) => SaveCsv();
            tools.Controls.Add(grp); tools.Controls.Add(search); tools.Controls.Add(csv);
            var shot = new TButton("사진 찍기"); shot.Click += (s, e) => TakePhoto(); tools.Controls.Add(shot);
            if (photos.Count > 0) { var cmp = new TButton("전후 비교"); cmp.Click += (s, e) => { _photoA = photos[0].Id; _photoB = null; RefreshPage(); }; tools.Controls.Add(cmp); }
            // 고른 앱의 하루 곡선과 한 줄 이유 (고르지 않았으면 가장 많이 쓰는 앱)
            var strip = new DayStrip { Dock = DockStyle.Bottom }; page.Controls.Add(strip); page.Controls.SetChildIndex(strip, 1);
            page.Resize += (s, e) => strip.Visible = page.ClientSize.Height >= T.Fh(430);
            bool filling = false, sorted = false;   // 머리글을 누르기 전에는 늘 많이 쓰는 순서
            void Strip()
            {
                if (filling) return; var tag = (list.SelectedRows.FirstOrDefault() ?? list.Rows.OrderByDescending(x => (long)x.Keys[1]).FirstOrDefault())?.Tag;
                string n = (tag as Group)?.Name ?? (tag as PInfo)?.Name; if (n == null) { strip.Show("", 0, "", null, null); return; }
                var g = Monitor.Processes.Where(x => string.Equals(x.Name, n, StringComparison.OrdinalIgnoreCase)).ToList(); var td = Day.Load(DateTime.Today);
                strip.Show(n, g.Sum(x => x.PrivateWs), Why.App(n, g, td, Procs.Leaks(), DateTime.Now), td, Day.Load(DateTime.Today.AddDays(-1)));
            }
            list.SelectedIndexChanged += (s, e) => Strip(); list.VirtualItemsSelectionRangeChanged += (s, e) => Strip();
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
                if (!sorted) { rows.Sort((a, b) => ((long)b.Keys[1]).CompareTo((long)a.Keys[1])); }
                int top = list.TopItem?.Index ?? 0;
                filling = true; list.SetRows(rows); filling = false; Strip();
                try { if (top > 0 && top < rows.Count) list.TopItem = list.Items[top]; } catch { }
                status.Text = I18n.F("프로세스 {0}개 · 개인 작업 집합 합계 {1}", ps.Count, Kit.Size(ps.Sum(p => p.PrivateWs)));
            }
            list.ColumnClick += (s, e) => sorted = true;
            grp.CheckedChanged += (s, e) => { _group = grp.Checked; list.SetRows(new TRow[0]); Fill(); };
            search.Box.TextChanged += (s, e) => Fill();
            list.RowMenu = r => ProcMenu(r);
            list.RowActivated += r => { var p = (r.Tag as PInfo) ?? (r.Tag as Group)?.Ps[0]; if (p?.Path != null) Kit.Reveal(p.Path); };
            Fill();
            _live = Fill;
            return page;
        }

        void SaveCsv()
        {
            var ps = Monitor.Processes;
            if (ps == null || ps.Count == 0) return;
            using (var d = new SaveFileDialog { Filter = "CSV (*.csv)|*.csv", FileName = "MemUp-" + DateTime.Now.ToString("yyyyMMdd-HHmm") + ".csv", Title = I18n.T("프로세스 목록 저장") })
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
            m.Items.Add(I18n.T("메모리 우선순위 낮추기"), null, (s, e) =>
            {
                var a = Acts.Lower(name, ps, I18n.T("직접 고름"), 1, true);
                if (a == null) { Banner(I18n.F("{0}: 낮추지 못했습니다 (권한이 없거나 이미 낮음).", name), ("닫기", () => Banner(null), false)); return; }
                Banner(I18n.F("{0}: {1}개 프로세스의 메모리 우선순위를 낮췄습니다.", name, a.Prio.Count), ("되돌리기", () => { Acts.Undo(a); Banner(null); }, false), ("닫기", () => Banner(null), false));
            });
            m.Items.Add(I18n.T("예산 정하기…"), null, (s, e) => { Cards.NewApp = name; Cards.NewMb = (int)Math.Max(64, ps.Sum(p => p.PrivateWs) / 1048576 * 6 / 5 / 64 * 64); ShowPage("limits"); });
            m.Items.Add(I18n.T("제한 규칙 만들기…"), null, (s, e) => { _newRuleExe = name + ".exe"; _newRuleMb = (int)Math.Max(64, ps.Max(p => p.PrivateWs) / 1048576 / 64 * 64); ShowPage("limits"); });
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(I18n.T("파일 위치 열기"), null, (s, e) => { var p = ps.FirstOrDefault(x => x.Path != null); if (p != null) Kit.Reveal(p.Path); });
            m.Items.Add(I18n.T("끝내기"), null, (s, e) =>
            {
                if (!Dialogs.Confirm(this, I18n.F("{0} ({1}개 프로세스)를 끝냅니다. 저장하지 않은 내용은 사라집니다.", name, ps.Count), "끝내기", "취소", true)) return;
                foreach (var p in ps) Procs.Kill(p.Pid);
                Monitor.Sample();
            });
            foreach (ToolStripItem it in m.Items) it.Enabled = Kit.IsAdmin || it.Text == I18n.T("예산 정하기…") || it.Text == I18n.T("파일 위치 열기") || it.Text == I18n.T("끝내기");
            bool excluded = Exclusions.Set().Contains(name);
            m.Items.Insert(3, new ToolStripMenuItem(I18n.T(excluded ? "자동 정리 제외 풀기" : "자동 정리에서 제외"), null, (s, e) =>
            {
                if (excluded) Exclusions.Remove(name); else Exclusions.Add(name);
                Banner(I18n.F(excluded ? "{0}: 다시 자동 정리 대상입니다." : "{0}: 자동 정리 프리셋 · 실험 기능이 이 앱을 건드리지 않습니다.", name), ("닫기", () => Banner(null), false));
            }));
            return m;
        }

        // ── 누수 감지 ──
        static bool _ahead;   // 누수 감지 페이지에서 예보를 보는 중
        TSegment LeakTabs() { var g = new TSegment(I18n.T("지금 (최근 30분)"), I18n.T("예보 (며칠 · 추정)")) { SelectedIndex = _ahead ? 1 : 0, Margin = new Padding(0, 0, T.Dpi(12), 0) }; g.SelectedIndexChanged += (s, e) => { _ahead = g.SelectedIndex == 1; BeginInvoke(new Action(RefreshPage)); }; return g; }
        Control BuildForecast()
        {
            var t = T.Cur; var list = new TList();
            list.Col("이름", 140).Col("지금", 75, 1).Col("시간마다", 80, 1).Col("이대로면", 310).Col("근거", 200);
            var page = ListFrame("누수 예보", "하루 기록에서 가장 낮을 때의 커밋까지 계속 올라가는 앱을 찾아, 이대로 두면 어떻게 될지 어림합니다. 추정이라 빗나갈 수 있습니다.", list, out var tools, out var status);
            tools.Controls.Add(LeakTabs());
            var graph = new ForecastGraph { Dock = DockStyle.Bottom, Visible = false }; page.Controls.Add(graph); page.Controls.SetChildIndex(graph, 1);
            int ver = -1; bool busy = false; List<Forecast> l = null;
            void Pick() { graph.F = list.SelectedRows.FirstOrDefault()?.Tag as Forecast ?? l?.FirstOrDefault(); graph.Visible = graph.F != null; graph.Invalidate(); }
            async void Fill()
            {
                if (busy || ver == Day.Version) return; busy = true; ver = Day.Version; if (l == null) status.Text = I18n.T("기록을 읽는 중…");
                var st = Monitor.Status; var alive = new HashSet<string>(Monitor.Processes.Select(p => p.Name), StringComparer.OrdinalIgnoreCase);
                long free = st == null ? 0 : (st.CommitLimit - st.CommitTotal) >> 20; double hours = 0;
                var r = await Task.Run(() => { var d = Day.LoadRange(DateTime.Today, 7); hours = d.Sum(x => x.Sys.Count) * Day.Step / 60.0; return Forecasts.Make(d, free, alive); });
                busy = false; if (page.IsDisposed) return; l = r;
                list.SetRows(l.Select(x => new TRow(x, x.Name, Kit.Size(x.NowMb * 1048576.0), "+" + x.Rate.ToString("0") + " MB", Forecasts.Outlook(x), Forecasts.Basis(x)) { Fore = x.LimitSoon >= 0 && x.LimitSoon < 48 ? t.Danger : t.Warn }.K(x.Name, x.NowMb, x.Rate, x.LimitSoon < 0 ? 1e9 : x.LimitSoon, x.Hours)));
                status.Text = !Day.On ? I18n.T("하루 기록이 꺼져 있습니다 (설정 › 하루 기록).") : l.Count > 0 ? I18n.F("추정 {0}개 · 최근 7일 가운데 기록 {1}시간 · 시간은 PC 가 켜져 있는 동안만 셉니다", l.Count, (int)hours) : hours < Forecasts.MinHours + 0.5 ? I18n.F("기록이 {0}시간뿐입니다. 앱이 켜진 채로 세 시간 넘게 모이면 예보할 수 있습니다.", hours.ToString("0.#")) : I18n.F("기록 {0}시간에서 바닥이 계속 오르는 앱이 없습니다.", (int)hours);
                Pick();
            }
            list.SelectedIndexChanged += (s, e) => Pick(); list.VirtualItemsSelectionRangeChanged += (s, e) => Pick();
            list.RowMenu = r => { var ps = Monitor.Processes.Where(x => string.Equals(x.Name, ((Forecast)r.Tag).Name, StringComparison.OrdinalIgnoreCase)).ToList(); return ps.Count == 0 ? null : ProcMenu(new TRow(new Group { Name = ps[0].Name, Ps = ps })); };
            Fill(); _live = Fill;
            return page;
        }
        Control BuildLeaks()
        {
            if (_ahead) return BuildForecast();
            var t = T.Cur;
            var list = new TList();
            list.Col("이름", 220).Col("PID", 80, 1).Col("증가 속도", 120, 1).Col("처음 → 지금", 200, 1).Col("관찰", 90, 1).Col("확신도", 90, 1);
            var page = ListFrame("누수 감지", "MemUp 이 켜져 있는 동안 10초마다 각 앱의 커밋 메모리를 기록해, 꾸준히 늘기만 하는 앱을 찾습니다 (5분 이상 관찰 · 분당 1 MB 이상 · 직선에 가까운 증가).", list, out var tools, out var status);
            var spark = new Spark(T.Dpi(420), T.Dpi(46)) { Line = t.Warn, Fit = true, Margin = new Padding(T.Dpi(12), 0, 0, 0) };
            tools.Controls.Add(LeakTabs()); tools.Controls.Add(spark);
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
            Header(f, "메모리 제한", "앱마다 메모리 상한이나 우선순위를 정합니다. MemUp 이 켜져 있는 동안 새로 실행되는 프로세스에도 자동으로 적용됩니다.");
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

            var bud = Cards.Budget(this, RefreshPage, out var live); f.Controls.Add(bud);
            var done = Cards.Done(RefreshPage); if (done != null) f.Controls.Add(done);
            _live = live;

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
            var c = new TCard("알림 영역", "자동 정리 프리셋 · 제한 규칙 · 메모리 경고는 MemUp 이 켜져 있을 때만 동작합니다");
            var tr = new TCheck("창을 닫으면 알림 영역에서 계속 실행 (프리셋 · 규칙 · 경고가 켜져 있을 때)") { Checked = TrayOn };
            tr.CheckedChanged += (s, e) => { Kit.Set("tray", tr.Checked); SyncTray(); };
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
            f.Controls.Add(AutoStart.Card(this));
            f.Controls.Add(c);
            f.Controls.Add(Cards.DayCard(this));

            var fr = new TCard("처음 설정", "화면 · 언어 → 시작 · 알림 영역 → 메모리 → 실험실 순서로 고르는 안내를 다시 엽니다");
            var again = new TButton("처음 설정 다시", BtnKind.Normal, "");
            again.Click += (s, e) => FirstRun.Open(this);
            Full(fr, again);
            f.Controls.Add(fr);
        }

        // ── 실험실 ──
        void BuildLabs(FlowLayoutPanel f)
        {
            var t = T.Cur;
            Header(f, "실험실", "아직 다듬는 중인 기능입니다. 모두 기본으로 꺼져 있고, 꺼 두면 MemUp 동작에 아무 영향이 없습니다.");
            var warn = new TCard("주의");
            var wl = L.Text(I18n.T("실험 기능은 불안정하거나 예고 없이 바뀌거나 빠질 수 있습니다. 문제가 생기면 끄세요."), false, 640); wl.ForeColor = t.Warn; wl.Font = t.Bold;
            Full(warn, wl);
            f.Controls.Add(warn);

            f.Controls.Add(LabsUI.FeatureCard(this, null, k => { if (k == Sleep.Key || k == Prep.Key) BeginInvoke(new Action(RefreshPage)); }));
            int ver = Sleep.Version + Prep.Version;
            if (Labs.On(Sleep.Key)) { var a = Cards.Asleep(RefreshPage); if (a != null) f.Controls.Add(a); f.Controls.Add(Cards.SleepPlan(this, RefreshPage)); }
            if (Labs.On(Prep.Key)) f.Controls.Add(Cards.GamePrep(RefreshPage));
            _live = () => { if (ver != Sleep.Version + Prep.Version) { ver = Sleep.Version + Prep.Version; RefreshSoon(); } };
            f.Controls.Add(LabsUI.SysCard(this, msg => Banner(msg, ("닫기", () => Banner(null), false)), RefreshPage));
        }

        internal static void DemoScroll(KitForm f, int y) { foreach (var p in ((MainForm)f).Content.Controls.OfType<Panel>().Where(p => p.AutoScroll)) p.AutoScrollPosition = new Point(0, T.Dpi(y)); }
        // DevShot 용 예시
        public static void Demo()
        {
            Procs.DryRun = true; DemoData.Install(); if (Environment.GetEnvironmentVariable("MEMUP_SHOT_LABS") != null) { Labs.Set(Sleep.Key, true); Labs.Set(Prep.Key, true); Prep.TargetGb = 16; Cards.DemoNaps(); }
            if (Environment.GetEnvironmentVariable("MEMUP_SHOT_AHEAD") != null) { _ahead = true; _photoA = "demo1"; }
            AutoStart.Demo = new AutoState { Mode = "admin-quiet", Delay = 10, Copy = true };
            _ram = new RamInfo { Slots = 4, MaxCapacity = 128L << 30 };
            _ram.Modules.Add(new RamModule { Slot = "DIMM_A2", Bank = "BANK 1", Maker = "SK hynix", Part = "HMCG88AGBUA081N", Capacity = 16L << 30, Speed = 5600, Configured = 4800, VoltageMv = 1100, Type = "DDR5", Form = "DIMM" });
            _ram.Modules.Add(new RamModule { Slot = "DIMM_B2", Bank = "BANK 3", Maker = "SK hynix", Part = "HMCG88AGBUA081N", Capacity = 16L << 30, Speed = 5600, Configured = 4800, VoltageMv = 1100, Type = "DDR5", Form = "DIMM" });
            _ram.Modules.Add(new RamModule { Empty = true, Slot = "(빈 슬롯)" }); _ram.Modules.Add(new RamModule { Empty = true, Slot = "(빈 슬롯)" });
            Monitor.Sample();
            var s = Monitor.Status;
            var rnd = new Random(3);
            lock (Procs.SysHist) { Procs.SysHist.Clear(); double v = 0.55; for (int i = 0; i < 300; i++) { v = Math.Max(0.3, Math.Min(0.9, v + (rnd.NextDouble() - 0.48) * 0.02)); Procs.SysHist.Add((DateTime.Now.AddSeconds(-600 + i * 2), (long)(v * s.Total), 0)); } }
            Procs.Seed(91234, "ExampleApp", 420L << 20, 6.5, 18); Procs.Seed(91235, "browser-helper", 180L << 20, 1.6, 25);
            if (Procs.Rules.Count == 0) { Procs.Rules.Add(new Rule { Exe = "chrome.exe", Mode = "ws", Mb = 4096 }); Procs.Rules.Add(new Rule { Exe = "Discord.exe", Mode = "low", Mb = 0 }); }
        }
    }
}
