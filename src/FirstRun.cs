// 1.3.0 첫 실행 설정 마법사
//  · 처음 켤 때(설정에 firstrun.done 이 없을 때) 화면 · 언어 → 시작 · 알림 영역 → 메모리 → 실험실 → 끝 을 차례로 보여 준다.
//  · 이미 쓰던 사람(설정 파일이 있음)은 업데이트 뒤에 뜨지 않게 시작할 때 완료로 표시. 열자마자 완료로 표시 (중간에 닫아도 '본 것').
//  · 기본값 = 지금 설정 그대로 (아무것도 안 고르면 동작이 바뀌지 않음). 설정 › 처음 설정 › '처음 설정 다시' 로 언제든 다시.
//  · 키보드: ↑↓ / Tab 고르기 · ←→ 값 바꾸기 · Space 켜고 끄기 · Enter 다음 · PageUp / PageDown 이전 · 다음 · Esc 건너뛰기
//  · 실험실 단계는 실험실 페이지와 같은 카드(LabsUI)를 써서 위험한 것은 원래 경고 창을 그대로 거친다.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using NowKit;
using NowKit.UI;

namespace MemNow
{
    public static class FirstRun
    {
        public const string Key = "firstrun.done";
        static string SettingsFile => Path.Combine(Kit.DataDir, "settings.json");

        /// <summary>프로그램 시작 때 (무엇이 설정을 쓰기 전에): 설정 파일이 이미 있으면 쓰던 사람 → 업데이트 뒤에 마법사를 띄우지 않음</summary>
        public static void Init()
        {
            try { if (!Kit.GetBool(Key, false) && File.Exists(SettingsFile)) Kit.Set(Key, true); } catch { }
        }
        public static bool Pending => !Kit.GetBool(Key, false);

        /// <summary>마법사 열기 (모달). 테마 · 언어를 바꾸면 마법사를 그 단계에서 다시 만들고, 끝나면 메인 창도 다시 만듦</summary>
        public static void Open(KitForm owner)
        {
            Kit.Set(Key, true);
            string theme0 = Kit.Get("theme", "auto"), lang0 = Kit.Get("lang", "auto");
            int step = 0, focus = -1;
            while (true)
            {
                int again;
                using (var w = new SetupWizard(step, focus))
                {
                    if (owner == null || !owner.Visible) { w.StartPosition = FormStartPosition.CenterScreen; w.ShowInTaskbar = true; w.ShowDialog(); }
                    else w.ShowDialog(owner);
                    again = w.RestartAt; focus = w.RestartFocus;
                }
                if (again < 0) break;
                step = again;
                I18n.Init(Kit.Get("lang", "auto")); Kit.ApplyTheme();
            }
            if (owner == null || owner.IsDisposed) return;
            if (Kit.Get("theme", "auto") != theme0 || Kit.Get("lang", "auto") != lang0) { owner.MarkRebuilding(); Kit.RequestRebuild(); }
            else owner.RefreshPage();
        }

        // ── (개발 · 검수용) 화면 밖에서 단계마다 찍고 키보드 동작을 시험:  MemNow.exe --wizard-shot <폴더> [--en]
        //    포터블 사본(시험용 data 폴더)에서만 쓸 것 — 테마 · 프리셋 등을 실제로 바꾼다.
        public static void Shot(string[] args)
        {
            DevShot.On = true;
            string dir = args[1];
            Directory.CreateDirectory(dir);
            var log = new StringBuilder();
            bool existed = File.Exists(SettingsFile);
            Init();
            log.AppendLine("settings.json existed=" + existed + " → wizard pending=" + Pending);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            bool en = args.Contains("--en");
            I18n.Init(en ? "en" : "ko");
            string keep = Kit.Get("theme", "auto");
            string sfx = en ? "-en" : "";
            try
            {
                foreach (var th in new[] { "light", "dark", "claude-light" })
                {
                    Kit.Set("theme", th); Kit.ApplyTheme();
                    for (int i = 0; i < SetupWizard.Steps; i++)
                    {
                        using (var w = Offscreen(new SetupWizard(i, -1)))
                        {
                            if (i == 2 && th == "light")
                            {
                                // 키보드: ↓ (프리셋) → ← (한 칸 왼쪽) → → (되돌림) → ↓↓ (경고 · 기준)
                                string p0 = Presets.Current;
                                w.Press(Keys.Down); log.AppendLine("admin=" + Kit.IsAdmin + " · first focus: " + w.FocusInfo);
                                w.Press(Keys.Left); Pump(100);
                                string p1 = Presets.Current;
                                w.Press(Keys.Right); Pump(100);
                                log.AppendLine("memory step: preset " + p0 + " → ←: " + p1 + " → →: " + Presets.Current + " (expect back to " + p0 + ")");
                                bool a0 = Alerts.On;
                                if (Kit.IsAdmin) w.Press(Keys.Down);
                                log.AppendLine("focus: " + w.FocusInfo);
                                w.Press(Keys.Space); Pump(100);
                                log.AppendLine("alert toggle via Space: " + a0 + " → " + Alerts.On);
                                w.Press(Keys.Space); Pump(100);
                                log.AppendLine("alert toggle back: " + Alerts.On);
                                w.Press(Keys.Down); Pump(200);
                            }
                            Snap(w, Path.Combine(dir, "MemUp-wizard-" + (i + 1) + "-" + th + sfx + ".png"));
                        }
                    }
                }
                // 단계 이동: PageDown 으로 끝까지 → 마지막에 Enter = 시작하기 (닫힘)
                using (var w = Offscreen(new SetupWizard(0, -1)))
                {
                    var seen = new List<int>();
                    for (int k = 0; k < SetupWizard.Steps + 1 && !w.IsDisposed && w.Visible; k++) { seen.Add(w.Step); w.Press(k < SetupWizard.Steps - 1 ? Keys.PageDown : Keys.Enter); Pump(150); }
                    log.AppendLine("PageDown walk: steps " + string.Join(",", seen.Select(x => x + 1)) + " · closed=" + (w.IsDisposed || !w.Visible) + " restart=" + w.RestartAt);
                }
                using (var w = Offscreen(new SetupWizard(0, -1)))
                {
                    // 테마 바꾸기 → 그 단계 · 그 초점에서 다시 만들도록 닫힘
                    string th0 = Kit.Get("theme", "auto");
                    w.Press(Keys.Down); w.Press(Keys.Left); Pump(200);
                    log.AppendLine("theme " + th0 + " → " + Kit.Get("theme", "auto") + " · wizard closed=" + (w.IsDisposed || !w.Visible) + " restartAt=" + w.RestartAt + " focus=" + w.RestartFocus);
                }
                using (var w = Offscreen(new SetupWizard(2, -1)))
                {
                    // 제외 앱 입력 → 다음 단계로 넘어갈 때 저장
                    var ex0 = Exclusions.List;
                    for (int k = 0; k < 6 && !w.FocusInfo.StartsWith("TInput"); k++) w.Press(Keys.Down);
                    if (w.ActiveControl is TextBox tb) { tb.Text = "obs64.exe, Game.exe"; w.Press(Keys.PageDown); Pump(100); log.AppendLine("exclusions saved on leave: [" + string.Join(";", Exclusions.List) + "] (step now " + (w.Step + 1) + ")"); Exclusions.List = ex0; }
                    else log.AppendLine("exclusions: input not focused (" + w.FocusInfo + ")");
                }
                using (var w = Offscreen(new SetupWizard(1, -1)))
                {
                    w.Press(Keys.PageUp); Pump(100); int s1 = w.Step;
                    w.Press(Keys.Escape); Pump(150);
                    log.AppendLine("PageUp from 2 → " + (s1 + 1) + " · Esc closed=" + (w.IsDisposed || !w.Visible));
                }
            }
            catch (Exception ex) { log.AppendLine("ERROR " + ex); }
            try
            {
                // 같은 카드를 쓰는 실험실 페이지 · '처음 설정 다시' 가 있는 설정 페이지
                Kit.Set("theme", "dark"); Kit.ApplyTheme();
                MainForm.Demo();
                var mf = new MainForm { StartPosition = FormStartPosition.Manual, Location = new Point(-20000, -20000), ShowInTaskbar = false };
                mf.Show(); Pump(500);
                foreach (var pg in new[] { "labs", "settings" }) { mf.ShowPage(pg); Pump(400); Snap(mf, Path.Combine(dir, "MemUp-main-" + pg + sfx + ".png")); }
                mf.Dispose();
            }
            catch (Exception ex) { log.AppendLine("ERROR main " + ex); }
            finally { Kit.Set("theme", keep); }
            log.AppendLine("firstrun.done=" + Kit.GetBool(Key, false));
            File.WriteAllText(Path.Combine(dir, "wizard-test" + sfx + ".txt"), log.ToString(), Encoding.UTF8);
        }
        static SetupWizard Offscreen(SetupWizard w)
        {
            w.StartPosition = FormStartPosition.Manual; w.Location = new Point(-20000, -20000); w.ShowInTaskbar = false;
            w.Show(); Pump(500);
            return w;
        }
        static void Snap(Form f, string path)
        {
            using (var bmp = new Bitmap(f.Width, f.Height))
            {
                f.DrawToBitmap(bmp, new Rectangle(Point.Empty, f.Size));
                bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
            }
        }
        static void Pump(int ms) { var end = DateTime.Now.AddMilliseconds(ms); while (DateTime.Now < end) { Application.DoEvents(); System.Threading.Thread.Sleep(15); } }
    }

    /// <summary>첫 실행 설정 마법사 창</summary>
    sealed class SetupWizard : ThemedForm
    {
        public const int Steps = 5;
        static readonly string[] Titles = { "화면 · 언어", "시작 · 알림 영역", "메모리", "실험실", "준비 끝" };
        static readonly string[] Descs =
        {
            "MemUp 을 어떤 모습 · 언어로 쓸지 고르세요. 지금 값이 그대로 기본입니다.",
            "창을 닫았을 때와 업데이트를 어떻게 할지 고르세요.",
            "자주 바꾸는 메모리 옵션입니다. 고르지 않으면 지금 동작 그대로입니다.",
            "아직 다듬는 중인 기능입니다. 모두 기본으로 꺼져 있고, 꺼 두면 MemUp 동작에 아무 영향이 없습니다.",
            "고른 설정입니다. 설정에서 언제든 바꿀 수 있습니다.",
        };

        public int RestartAt = -1, RestartFocus = -1;
        public int Step => _step;
        int _step;
        readonly Panel _mid;
        Control _host;
        readonly Label _count, _title, _desc;
        readonly TProgress _bar;
        readonly TButton _skip, _prev, _next;
        Action _onLeave;

        sealed class Item { public Control Row, Ctl; public Action Act; public Action<int> Lr; public bool Button; public TInput Input; }
        readonly List<Item> _items = new List<Item>();
        int _fi = -1;
        bool _kb;

        public SetupWizard(int step, int focus)
        {
            T.DpiScale = T.FormScale(this);
            var t = T.Cur;
            SuspendLayout();
            Text = I18n.T("MemUp 처음 설정");
            ShowMinMax = false; MinimizeBox = MaximizeBox = false; ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            KeyPreview = true;
            try { Icon = Icon.ExtractAssociatedIcon(Kit.ExePath); } catch { }
            var wa = Screen.FromPoint(Cursor.Position).WorkingArea;
            ClientSize = new Size(Math.Min(T.Dpi(780), wa.Width - 40), Math.Min(T.Dpi(640), wa.Height - 40));
            MinimumSize = new Size(Math.Min(T.Dpi(600), wa.Width - 40), Math.Min(T.Dpi(460), wa.Height - 40));

            var top = new FlowLayoutPanel { Dock = DockStyle.Top, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, BackColor = t.Window, Padding = new Padding(T.Dpi(28), T.Dpi(14), T.Dpi(28), T.Dpi(4)) };
            _count = new Label { AutoSize = true, ForeColor = t.Accent, BackColor = Color.Transparent, Font = t.Bold, Margin = new Padding(0, 0, 0, T.Dpi(2)) };
            _title = new Label { AutoSize = true, Font = t.Header, ForeColor = t.Text, BackColor = Color.Transparent, Margin = new Padding(0, 0, 0, T.Dpi(2)) };
            _desc = new Label { AutoSize = true, ForeColor = t.SubText, BackColor = Color.Transparent, Margin = new Padding(0, 0, 0, T.Dpi(8)) };
            _bar = new TProgress(300) { Margin = new Padding(0, 0, 0, T.Dpi(4)) };
            top.Controls.Add(_count); top.Controls.Add(_title); top.Controls.Add(_desc); top.Controls.Add(_bar);
            top.Resize += (s, e) => { int w = Math.Max(T.Dpi(200), top.ClientSize.Width - top.Padding.Horizontal); _desc.MaximumSize = new Size(w, 0); _bar.Width = w; };

            var bottom = new Panel { Dock = DockStyle.Bottom, Height = Math.Max(T.Fh(62), T.Ch(32) + T.Dpi(30)), BackColor = Kit.Mix(t.Window, t.Text, t.Dark ? 0.04 : 0.03), Padding = new Padding(T.Dpi(28), T.Dpi(14), T.Dpi(24), T.Dpi(12)) };
            var left = new FlowLayoutPanel { Dock = DockStyle.Left, AutoSize = true, WrapContents = false, BackColor = Color.Transparent };
            var right = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, WrapContents = false, FlowDirection = FlowDirection.RightToLeft, BackColor = Color.Transparent };
            _skip = new TButton("건너뛰기", BtnKind.Normal, "");
            var hint = new Label { AutoSize = true, ForeColor = t.SubText, BackColor = Color.Transparent, Font = t.Small, Text = I18n.T("↑↓ 고르기 · ←→ 바꾸기 · Space 켜기/끄기 · Enter 다음 · Esc 건너뛰기"), Margin = new Padding(T.Dpi(10), T.Dpi(9), 0, 0) };
            left.Controls.Add(_skip); left.Controls.Add(hint);
            _next = new TButton("다음", BtnKind.Primary, "") { Margin = new Padding(T.Dpi(6), 0, 0, 0) };
            _prev = new TButton("이전", BtnKind.Normal, "") { Margin = new Padding(T.Dpi(6), 0, 0, 0) };
            right.Controls.Add(_next); right.Controls.Add(_prev);
            bottom.Controls.Add(left); bottom.Controls.Add(right);
            _skip.Click += (s, e) => Close();
            _prev.Click += (s, e) => Prev();
            _next.Click += (s, e) => Next();

            _mid = new Panel { Dock = DockStyle.Fill, BackColor = t.Window };
            Controls.Add(_mid); Controls.Add(bottom); Controls.Add(top);
            ResumeLayout(false);

            ShowStep(Math.Max(0, Math.Min(Steps - 1, step)));
            if (focus >= 0) Shown += (s, e) => { _kb = true; _fi = Math.Min(focus, _items.Count - 1); Highlight(); };
            FormClosing += (s, e) => { _onLeave?.Invoke(); _onLeave = null; };
        }

        void Next() { if (_step >= Steps - 1) { Close(); return; } ShowStep(_step + 1); }
        void Prev() { if (_step > 0) ShowStep(_step - 1); }
        /// <summary>테마 · 언어가 바뀜 → 이 단계에서 마법사를 새로 만듦</summary>
        void Restart() { RestartAt = _step; RestartFocus = _kb ? _fi : -1; BeginInvoke(new Action(Close)); }

        void ShowStep(int i)
        {
            _onLeave?.Invoke(); _onLeave = null;
            _step = i; _items.Clear(); _fi = -1;
            _count.Text = I18n.F("{0} / {1} 단계", i + 1, Steps);
            _title.Text = I18n.T(Titles[i]);
            _desc.Text = I18n.T(Descs[i]);
            _bar.Value = (i + 1) / (double)Steps;
            _prev.Visible = i > 0;
            _skip.Visible = i < Steps - 1;
            _next.Text = i == Steps - 1 ? "시작하기" : "다음"; _next.Fit(); _next.Invalidate();
            var host = KitForm.CardHost(f => Build(i, f));
            host.Dock = DockStyle.Fill;
            NoFlicker.Freeze(_mid, () =>
            {
                _mid.SuspendLayout();
                if (_host != null) { _mid.Controls.Remove(_host); _host.Dispose(); }
                _host = host;
                _mid.Controls.Add(host);
                _mid.ResumeLayout(true);
                (host.Tag as Action)?.Invoke();
            });
            ActiveControl = null;
            if (_kb && _items.Count > 0) { _fi = 0; FocusMove(0); }
        }

        void Build(int i, FlowLayoutPanel f)
        {
            switch (i)
            {
                case 0: Look(f); break;
                case 1: Start(f); break;
                case 2: Memory(f); break;
                case 3: LabsStep(f); break;
                default: Summary(f); break;
            }
        }

        // ── 키보드 초점 (Kit 컨트롤은 마우스용이라 마법사가 줄 단위로 초점을 그림) ──
        Control Wrap(Control c, Action act, Action<int> lr = null, bool button = false)
        {
            var row = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, BackColor = TCard.CardFill, Padding = new Padding(T.Dpi(4), T.Dpi(3), T.Dpi(6), T.Dpi(3)) };
            c.Margin = Padding.Empty;
            row.Controls.Add(c);
            var it = new Item { Row = row, Ctl = c, Act = act, Lr = lr, Button = button, Input = c as TInput };
            _items.Add(it);
            return row;
        }
        static Action<int> SegKeys(TSegment s, int count) => d => { if (s.Enabled) s.SelectedIndex = Math.Max(0, Math.Min(count - 1, s.SelectedIndex + d)); };
        static Action SegNext(TSegment s, int count) => () => { if (s.Enabled) s.SelectedIndex = (s.SelectedIndex + 1) % count; };
        static Action Toggle(TCheck c) => () => { if (c.Enabled) c.Checked = !c.Checked; };

        void FocusMove(int d)
        {
            _kb = true;
            int n = _items.Count;
            if (n == 0) return;
            int i = _fi < 0 ? (d >= 0 ? 0 : n - 1) : _fi;
            if (_fi >= 0 && d != 0) i = (i + d + n) % n;
            for (int k = 0; k < n && !Usable(_items[i]); k++) i = (i + (d < 0 ? -1 : 1) + n) % n;
            _fi = i;
            Highlight();
        }
        static bool Usable(Item it) => it.Ctl.Enabled && it.Row.Visible;
        void Highlight()
        {
            var t = T.Cur;
            var on = Kit.Mix(TCard.CardFill, t.Accent, t.Dark ? 0.32 : 0.16);
            for (int k = 0; k < _items.Count; k++) _items[k].Row.BackColor = _kb && k == _fi ? on : TCard.CardFill;
            var cur = Cur;
            if (cur == null) return;
            if (cur.Input != null) cur.Input.Box.Focus(); else ActiveControl = null;
            if (_host is ScrollableControl sc) sc.ScrollControlIntoView(cur.Row);
        }
        Item Cur => _fi >= 0 && _fi < _items.Count ? _items[_fi] : null;

        public string FocusInfo => Cur == null ? "-" : Cur.Ctl.GetType().Name + (Cur.Ctl.Enabled ? "" : "(off)");
        /// <summary>시험용: 키 하나 누르기</summary>
        public void Press(Keys k) { var m = new Message(); ProcessCmdKey(ref m, k); }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            var cur = Cur;
            bool inText = cur?.Input != null && cur.Input.Box.Focused;
            switch (keyData)
            {
                case Keys.Escape: Close(); return true;
                case Keys.Enter:
                    if (_kb && cur != null && cur.Button) { cur.Act?.Invoke(); return true; }
                    Next(); return true;
                case Keys.PageDown: case Keys.Alt | Keys.Right: Next(); return true;
                case Keys.PageUp: case Keys.Alt | Keys.Left: Prev(); return true;
                case Keys.Down: case Keys.Tab: FocusMove(1); return true;
                case Keys.Up: case Keys.Shift | Keys.Tab: FocusMove(-1); return true;
                case Keys.Left: case Keys.Right:
                    if (!inText && cur?.Lr != null) { cur.Lr(keyData == Keys.Left ? -1 : 1); return true; }
                    break;
                case Keys.Space:
                    if (!inText && cur?.Act != null) { cur.Act(); return true; }
                    break;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        // ── ① 화면 · 언어 ──
        void Look(FlowLayoutPanel f)
        {
            var choices = Kit.ThemeChoices;
            var tc = new TCard("테마", "기본은 '자동' — Windows 의 밝은/어두운 모드를 따라 심플 라이트 · 심플 다크로 바뀝니다.");
            var th = new TCombo(300, choices.Select(k => (object)I18n.T(Kit.ThemeLabel(k))).ToArray());
            th.SelectedIndex = Math.Max(0, Array.IndexOf(choices, Kit.Get("theme", "auto")));
            th.SelectedIndexChanged += (s, e) => { Kit.Set("theme", choices[th.SelectedIndex]); Restart(); };
            KitForm.Full(tc, Wrap(th, () => th.SelectedIndex = (th.SelectedIndex + 1) % choices.Length, d => th.SelectedIndex = Math.Max(0, Math.Min(choices.Length - 1, th.SelectedIndex + d))));
            f.Controls.Add(tc);

            var langs = new[] { "auto", "ko", "en" };
            var lc = new TCard("언어", "자동은 Windows 표시 언어를 따릅니다 (한국어가 아니면 English).");
            var lg = new TSegment("자동 (Windows 언어)", "한국어", "English");
            lg.SelectedIndex = Math.Max(0, Array.IndexOf(langs, Kit.Get("lang", "auto")));
            lg.SelectedIndexChanged += (s, e) => { Kit.Set("lang", langs[lg.SelectedIndex]); Restart(); };
            KitForm.Full(lc, Wrap(lg, SegNext(lg, 3), SegKeys(lg, 3)));
            f.Controls.Add(lc);
        }

        // ── ② 시작 · 알림 영역 ──
        void Start(FlowLayoutPanel f)
        {
            var t = T.Cur;
            var c = new TCard("알림 영역", "자동 정리 프리셋 · 제한 규칙 · 메모리 경고는 MemUp 이 켜져 있을 때만 동작합니다");
            var tr = new TCheck("창을 닫으면 알림 영역에서 계속 실행 (프리셋 · 규칙 · 경고가 켜져 있을 때)") { Checked = Kit.GetBool("tray", true) };
            tr.CheckedChanged += (s, e) => { Kit.Set("tray", tr.Checked); MainForm.SyncTray(); };
            KitForm.Full(c, Wrap(tr, Toggle(tr)));
            var tp = new TCheck("알림 영역 아이콘에 메모리 사용률(%) 표시 — 창이 열려 있어도 늘 보임 (80% 주황 · 90% 빨강)") { Checked = Kit.GetBool("tray.percent", true) };
            tp.CheckedChanged += (s, e) => Kit.Set("tray.percent", tp.Checked);
            KitForm.Full(c, Wrap(tp, Toggle(tp)));
            f.Controls.Add(c);
            f.Controls.Add(AutoStart.Card(this));

            var up = new TCard("업데이트", "GitHub 릴리스에서 새 버전을 확인합니다");
            var auto = new TCheck("자동으로 확인 (하루 한 번)") { Checked = Updater.AutoCheck };
            auto.CheckedChanged += (s, e) => Kit.Set("update.auto", auto.Checked);
            var inst = new TCheck("받아 둔 새 버전을 창을 닫을 때 자동 설치") { Checked = Updater.AutoInstall };
            inst.CheckedChanged += (s, e) => Kit.Set("update.install", inst.Checked);
            KitForm.Full(up, Wrap(auto, Toggle(auto))); KitForm.Full(up, Wrap(inst, Toggle(inst)));
            f.Controls.Add(up);

            var ad = new TCard("권한");
            var al = L.Text(I18n.T(Kit.IsAdmin ? "관리자 권한으로 실행 중입니다 — 정리 · 대기 메모리 · 제한 · 자동 정리를 쓸 수 있습니다." : "관리자 권한이 없어 대기 메모리 · 정리 · 제한 기능이 꺼져 있습니다."), false, 640);
            if (!Kit.IsAdmin) al.ForeColor = t.Warn;
            KitForm.Full(ad, al);
            f.Controls.Add(ad);
        }

        // ── ③ 메모리 (핵심 옵션) ──
        void Memory(FlowLayoutPanel f)
        {
            var pc = new TCard("자동 정리 프리셋", "MemUp 이 켜져 있는 동안 (창을 닫아도 알림 영역에서 계속)");
            var seg = new TSegment(Presets.Names);
            int cur = Math.Max(0, Array.IndexOf(Presets.Ids, Presets.Current));
            seg.SelectedIndex = cur;
            var pd = L.Text(I18n.T(Presets.Descs[cur]), true, 640);
            seg.SelectedIndexChanged += (s, e) => { Presets.Current = Presets.Ids[seg.SelectedIndex]; pd.Text = I18n.T(Presets.Descs[seg.SelectedIndex]); };
            seg.Enabled = Kit.IsAdmin;
            KitForm.Full(pc, Wrap(seg, SegNext(seg, Presets.Ids.Length), SegKeys(seg, Presets.Ids.Length)));
            KitForm.Full(pc, pd);
            if (!Kit.IsAdmin) KitForm.Full(pc, KitForm.Sub("관리자 권한이 필요합니다"));
            f.Controls.Add(pc);

            var ac = new TCard("메모리 경고", "관리자 권한 없이도 동작합니다");
            var al = new TCheck("메모리 경고 — 사용률이 기준을 넘거나 커밋이 한도에 가까우면 알림") { Checked = Alerts.On };
            var opts = Alerts.Choices.Contains(Alerts.Percent) ? Alerts.Choices : Alerts.Choices.Concat(new[] { Alerts.Percent }).OrderBy(x => x).ToArray();
            var ps = new TSegment(opts.Select(x => x + "%").ToArray());
            ps.SelectedIndex = Math.Max(0, Array.IndexOf(opts, Alerts.Percent));
            ps.Enabled = al.Checked;
            al.CheckedChanged += (s, e) => { Alerts.On = al.Checked; ps.Enabled = al.Checked; ps.Invalidate(); };
            ps.SelectedIndexChanged += (s, e) => Alerts.Percent = opts[ps.SelectedIndex];
            KitForm.Full(ac, Wrap(al, Toggle(al)));
            KitForm.Row(ac, I18n.T("기준"), Wrap(ps, SegNext(ps, opts.Length), SegKeys(ps, opts.Length)));
            f.Controls.Add(ac);

            var ec = new TCard("자동 정리 제외", "프리셋(효율 · 극한) · 실험 기능이 건드리지 않을 앱 (게임 · 방송 · 음악 앱 등)");
            var ex = new TInput(460);
            string ex0 = string.Join(", ", Exclusions.List.Select(x => x + ".exe"));
            ex.Box.Text = ex0;
            KitForm.Full(ec, Wrap(ex, null));
            KitForm.Full(ec, KitForm.Sub("쉼표로 여러 개를 적습니다. 예: obs64.exe, game.exe — 프로세스 페이지에서 오른쪽 클릭으로도 넣을 수 있습니다."));
            f.Controls.Add(ec);
            _onLeave = () =>
            {
                string v = ex.Box.Text;
                if (v.Trim() == ex0.Trim()) return;
                Exclusions.List = v.Split(new[] { ',', ';', '\n' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).Where(x => x != "").ToList();
            };
        }

        // ── ④ 실험실 ──
        void LabsStep(FlowLayoutPanel f)
        {
            var t = T.Cur;
            var warn = new TCard("주의");
            var wl = L.Text(I18n.T("실험 기능은 불안정하거나 예고 없이 바뀌거나 빠질 수 있습니다. 문제가 생기면 끄세요."), false, 640); wl.ForeColor = t.Warn; wl.Font = t.Bold;
            KitForm.Full(warn, wl);
            KitForm.Full(warn, KitForm.Sub("왼쪽 메뉴의 실험실 페이지에서도 언제든 켜고 끌 수 있습니다."));
            f.Controls.Add(warn);
            f.Controls.Add(LabsUI.FeatureCard(this, (c, a) => Wrap(c, a)));
            f.Controls.Add(LabsUI.SysCard(this, msg => Dialogs.Info(this, msg), () => { int fi = _fi; ShowStep(_step); if (_kb && fi >= 0) { _fi = Math.Min(fi, _items.Count - 1); Highlight(); } }, (c, a) => Wrap(c, a, null, c is TButton)));
        }

        // ── ⑤ 끝 (요약) ──
        void Summary(FlowLayoutPanel f)
        {
            var c = new TCard("고른 설정");
            string lang = Kit.Get("lang", "auto");
            void R(string k, string v) => KitForm.Row(c, I18n.T(k), L.Text(v));
            R("테마", I18n.T(Kit.ThemeLabel(Kit.Get("theme", "auto"))));
            R("언어", lang == "ko" ? "한국어" : lang == "en" ? "English" : I18n.T("자동 (Windows 언어)"));
            R("알림 영역", I18n.T(Kit.GetBool("tray", true) ? "창을 닫으면 알림 영역에서 계속" : "창을 닫으면 끝냄") + (Kit.GetBool("tray.percent", true) ? " · " + I18n.T("사용률(%) 아이콘") : ""));
            R("업데이트", I18n.T(Updater.AutoCheck ? "자동으로 확인" : "직접 확인") + (Updater.AutoInstall ? " · " + I18n.T("닫을 때 자동 설치") : ""));
            int pi = Math.Max(0, Array.IndexOf(Presets.Ids, Presets.Current));
            R("자동 정리 프리셋", I18n.T(Presets.Names[pi]));
            R("메모리 경고", Alerts.On ? I18n.F("켜짐 ({0}%)", Alerts.Percent) : I18n.T("꺼짐"));
            var ex = Exclusions.List;
            R("자동 정리 제외", ex.Count == 0 ? I18n.T("없음") : string.Join(", ", ex.Select(x => x + ".exe")));
            var on = LabsUI.OnNames().ToList();
            R("실험 기능", on.Count == 0 ? I18n.T("모두 꺼짐") : string.Join(", ", on.Select(x => "🧪 " + I18n.T(x))));
            f.Controls.Add(c);

            var n = new TCard("언제든 바꾸기");
            KitForm.Full(n, L.Text(I18n.T("설정에서 언제든 바꿀 수 있습니다. 이 안내는 설정 › 처음 설정 › '처음 설정 다시' 로 다시 열 수 있습니다."), false, 640));
            KitForm.Full(n, KitForm.Sub("'시작하기' 를 누르면 MemUp 을 씁니다."));
            f.Controls.Add(n);
        }
    }

    /// <summary>실험실 카드 (실험실 페이지와 첫 실행 마법사가 같이 씀) — 켤 때 확인 · 시스템 튜닝 경고를 그대로 거침</summary>
    static class LabsUI
    {
        public sealed class Def { public string Key, Name, Desc, Confirm; public bool Admin; }
        public static readonly Def[] Features =
        {
            new Def { Key = Labs.IdleClean, Name = "유휴 정리", Admin = true, Desc = "5분 넘게 키보드 · 마우스를 쓰지 않으면 수정된 메모리 · 대기 메모리를 비우고 같은 페이지를 합칩니다 (자리를 비울 때마다 한 번). 돌아온 직후 앱이 잠깐 느릴 수 있습니다." },
            new Def { Key = Labs.GameClean, Name = "전체 화면 정리", Admin = true, Desc = "게임 등 전체 화면 앱이 앞에 오면 대기 메모리를 한 번 비우고 그 앱의 메모리 우선순위를 보통으로 올립니다. 전체 화면 동안에는 효율 · 극한 프리셋이 앱을 건드리지 않습니다." },
            new Def { Key = Labs.LeakGuard, Name = "누수 앱 자동 조치", Admin = true, Desc = "누수 감지 확신도 90% 이상 · 분당 5 MB 이상 느는 앱의 작업 집합을 비우고 메모리 우선순위를 낮춘 뒤 알립니다 (앱마다 한 번, 앞 창 · 제외 앱 빼고).",
                Confirm = "누수가 의심되는 다른 앱의 작업 집합을 MemUp 이 알아서 비우고 메모리 우선순위를 낮춥니다.\n\n그 앱이 느려질 수 있고, 정상적으로 메모리를 늘리는 앱을 잘못 판단할 수도 있습니다. 켤까요?" },
            new Def { Key = Labs.Forecast, Name = "가득 참 예측", Desc = "한눈에 페이지에 최근 5분 추세로 RAM 이 가득 차거나 커밋이 한도에 닿기까지 남은 시간을 보여 줍니다. 추세가 바뀌면 크게 틀릴 수 있습니다." },
            new Def { Key = Labs2.MinTrim, Name = "최소화 앱 비우기", Admin = true, Desc = "모든 창이 10분 넘게 최소화된 앱의 작업 집합을 한 번 비워 다른 앱이 RAM 을 쓰게 합니다 (제외 앱 빼고). 다시 열 때 잠깐 느릴 수 있습니다." },
            new Def { Key = Labs2.PagingWarn, Name = "페이징 경고", Desc = "RAM 이 모자라 디스크(페이지 파일)에서 계속 읽어 들이면 (최근 1분 평균 초당 2 MB 이상 · 사용률 85% 이상) 알리고, 한눈에 페이지에 지금 속도를 보여 줍니다." },
            new Def { Key = Sleep.Key, Name = "쉬는 창 잠재우기", Desc = "오래 쓰지 않고 최소화해 둔 앱을 살펴본 뒤, 고른 앱만 멈춰 두고 RAM 에서 내립니다 (Windows 11). 앱에 따라 다시 열 때 연결이 끊겨 있거나 잠깐 멈칫할 수 있습니다. 끄면 모두 깨어납니다." },
            new Def { Key = Prep.Key, Name = "게임 앞 준비", Desc = "게임을 켜기 전에, 남겨 둘 메모리에 모자란 만큼만 다른 앱을 RAM 에서 내리고 게임이 끝나면 되돌립니다. 다른 앱을 다시 열 때 처음 몇 초가 느릴 수 있고, 메모리가 이미 넉넉하면 효과가 없습니다." },
        };

        /// <summary>켜져 있는 실험 기능 이름 (한국어 그대로)</summary>
        public static IEnumerable<string> OnNames() => Features.Where(d => Labs.On(d.Key)).Select(d => d.Name).Concat(SysTweaks.All.Where(SysTweaks.HasBackup).Select(x => x.Name));

        static void Desc(TCard c, Label d) { c.Body.Controls.Add(d, 0, c.Body.RowCount++); c.Body.SetColumnSpan(d, 2); }

        /// <summary>실험 기능 켜고 끄기. wrap: 마법사가 키보드 초점 줄로 감쌀 때 (컨트롤, Space 동작)</summary>
        public static TCard FeatureCard(IWin32Window owner, Func<Control, Action, Control> wrap = null, Action<string> changed = null)
        {
            var c = new TCard("실험 기능");
            foreach (var d in Features)
            {
                var ck = new TCheck("🧪 " + I18n.T(d.Name)) { Checked = Labs.On(d.Key) };
                bool busy = false;
                var dd = d;
                ck.CheckedChanged += (s, e) =>
                {
                    if (busy) return;
                    if (ck.Checked && dd.Confirm != null && !Dialogs.Confirm(owner, I18n.T(dd.Confirm), "켜기", "취소", true)) { busy = true; ck.Checked = false; busy = false; return; }
                    if (!ck.Checked && dd.Key == Sleep.Key) Sleep.WakeAll("실험실에서 끔");
                    if (!ck.Checked && dd.Key == Prep.Key) Prep.End(null);
                    Labs.Set(dd.Key, ck.Checked); changed?.Invoke(dd.Key);
                };
                ck.Enabled = !d.Admin || Kit.IsAdmin;
                KitForm.Full(c, wrap == null ? ck : wrap(ck, () => { if (ck.Enabled) ck.Checked = !ck.Checked; }));
                var dl = KitForm.Sub(I18n.T(d.Desc) + (d.Admin && !Kit.IsAdmin ? "  " + I18n.T("(관리자 권한 필요)") : ""));
                dl.Margin = new Padding(T.Dpi(30), 0, 0, T.Dpi(10));
                Desc(c, dl);
            }
            return c;
        }

        /// <summary>시스템 튜닝: Windows 설정을 바꿈 — 켤 때 경고 · 원래 값 백업 · 끄면 정확히 복원</summary>
        public static TCard SysCard(IWin32Window owner, Action<string> notice, Action refresh, Func<Control, Action, Control> wrap = null)
        {
            var t = T.Cur;
            var sc = new TCard("시스템 튜닝", "Windows 설정(레지스트리)을 바꿔 메모리를 아낍니다. 켤 때 바꾸기 전 값을 저장해 두고, 끄면 정확히 그 값으로 되돌립니다.");
            var revert = new TButton("모두 되돌리기", BtnKind.Normal, "");
            foreach (var tw0 in SysTweaks.All)
            {
                var tw = tw0;
                bool has = SysTweaks.HasBackup(tw);
                var ck = new TCheck("🧪 " + I18n.T(tw.Name)) { Checked = has };
                bool busy = false;
                var st = KitForm.Sub("");
                var d = KitForm.Sub(I18n.T(tw.Desc) + (!SysTweaks.CanWrite(tw) ? "  " + I18n.T("(관리자 권한 필요)") : ""));
                void State()
                {
                    bool b = SysTweaks.HasBackup(tw);
                    st.Text = !b ? "" : SysTweaks.IsApplied(tw) ? I18n.T(tw.Reboot ? "적용됨 (다시 시작한 뒤부터 효과)" : "적용됨") : I18n.T("MemUp 이 바꿨지만 지금 값이 다릅니다 (다른 프로그램이 바꿈). 끄면 원래 값으로 되돌립니다.");
                    st.ForeColor = b ? t.Accent : t.SubText; st.Visible = b;
                    d.Margin = new Padding(T.Dpi(30), 0, 0, b ? 0 : T.Dpi(10));
                }
                ck.CheckedChanged += (s, e) =>
                {
                    if (busy) return;
                    string err;
                    if (ck.Checked)
                    {
                        if (tw.Id == SysTweaks.KernelRam && Monitor.Status != null && Monitor.Status.Total < (8L << 30)) { Dialogs.Info(owner, I18n.T("RAM 이 8 GB 보다 적은 PC 에서는 오히려 느려질 수 있어 켤 수 없습니다.")); busy = true; ck.Checked = false; busy = false; return; }
                        if (!SysWarn(owner, tw)) { busy = true; ck.Checked = false; busy = false; return; }
                        err = SysTweaks.Apply(tw);
                    }
                    else err = SysTweaks.Revert(tw);
                    if (err != null) { Dialogs.Error(owner, I18n.T(ck.Checked ? "바꾸지 못했습니다." : "되돌리지 못했습니다.") + "\n\n" + err); busy = true; ck.Checked = SysTweaks.HasBackup(tw); busy = false; }
                    Labs.Set(tw.Id, SysTweaks.HasBackup(tw));
                    if (err == null && tw.Reboot) notice?.Invoke(I18n.T("Windows 를 다시 시작해야 적용됩니다."));
                    State(); revert.Enabled = SysTweaks.AnyBackup;
                };
                ck.Enabled = SysTweaks.CanWrite(tw) || has;
                KitForm.Full(sc, wrap == null ? ck : wrap(ck, () => { if (ck.Enabled) ck.Checked = !ck.Checked; }));
                st.Margin = new Padding(T.Dpi(30), T.Dpi(2), 0, T.Dpi(10));
                Desc(sc, d); Desc(sc, st);
                State();
            }
            revert.Enabled = SysTweaks.AnyBackup;
            Action doRevert = () =>
            {
                if (!revert.Enabled) return;
                if (!Dialogs.Confirm(owner, I18n.T("실험실이 바꾼 Windows 설정을 모두 바꾸기 전 값으로 되돌립니다."), "되돌리기", "취소")) return;
                var fails = SysTweaks.RevertAll();
                if (fails.Count > 0) Dialogs.Error(owner, I18n.T("일부를 되돌리지 못했습니다.") + "\n\n" + string.Join("\n", fails));
                else Dialogs.Info(owner, I18n.T("모두 원래대로 되돌렸습니다. 커널 메모리 고정을 되돌렸다면 다시 시작해야 적용됩니다."));
                refresh?.Invoke();
            };
            revert.Click += (s, e) => doRevert();
            KitForm.Full(sc, wrap == null ? revert : wrap(revert, doRevert));
            KitForm.Full(sc, KitForm.Sub("MemUp 을 제거할 때도 자동으로 되돌립니다. 명령 줄: memup labs revert"));
            return sc;
        }

        /// <summary>시스템 튜닝 경고: 바꾸는 값 · 문제 · 되돌리는 법. 위험이 큰 것은 문구 입력</summary>
        public static bool SysWarn(IWin32Window owner, SysTweak tw)
        {
            string phrase = I18n.T("켭니다");
            TInput inp = null;
            int r = Dialogs.Custom(owner, "🧪 " + I18n.T(tw.Name) + " — " + I18n.T("시스템 설정 변경"), I18n.T(tw.Warn), new[] { "이해했고 켭니다", "취소" }, b =>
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
    }
}
