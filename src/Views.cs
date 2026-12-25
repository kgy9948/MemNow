// 1.9.0 화면 조각: 하루 곡선 줄 · 누수 예보 그래프 · 앱 예산 / 한 일 / 잠재우기 / 게임 앞 준비 카드
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using NowKit;
using NowKit.UI;

namespace MemNow
{
    /// <summary>고른 앱의 오늘 (0 ~ 24시, 옅은 선 = 어제) + 한 줄 이유</summary>
    sealed class DayStrip : Control
    {
        string _name = "", _why = ""; long _now;
        DayData _today, _yday; int _hover = -1;
        static readonly TextFormatFlags TF = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
        public DayStrip()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = T.Cur.Window; Height = T.Fh(150); AccessibleRole = AccessibleRole.Graphic;
        }
        public void Show(string name, long nowBytes, string why, DayData today, DayData yday)
        {
            _name = name ?? ""; _now = nowBytes; _why = why ?? ""; _today = today; _yday = yday;
            AccessibleName = _name + ". " + _why; Invalidate();
        }
        static string Mb(long mb) => Kit.Size(mb * 1048576.0);
        Rectangle Plot() { int top = T.Fh(46), left = T.Dpi(4), right = T.Dpi(76); return new Rectangle(left, top, Math.Max(10, Width - left - right), Math.Max(10, Height - top - T.Fh(20))); }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); var r = Plot(); int h = r.Contains(e.Location) || e.Y > r.Top && e.Y < r.Bottom && e.X >= r.Left && e.X <= r.Right ? e.X : -1; if (h != _hover) { _hover = h; Invalidate(); } }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); if (_hover >= 0) { _hover = -1; Invalidate(); } }

        protected override void OnPaint(PaintEventArgs e)
        {
            var t = T.Cur; var g = e.Graphics; g.Clear(BackColor);
            if (_name == "") return;
            int nw = Math.Min(Width / 2, TextRenderer.MeasureText(g, _name, t.Bold, Size.Empty, TF).Width);
            TextRenderer.DrawText(g, _name, t.Bold, new Rectangle(T.Dpi(4), T.Dpi(6), nw, T.Fh(20)), t.Text, TF | TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(g, Kit.Size(_now), t.Font, new Rectangle(T.Dpi(12) + nw, T.Dpi(6), T.Dpi(140), T.Fh(20)), t.Accent, TF);
            TextRenderer.DrawText(g, _why, t.Font, new Rectangle(T.Dpi(4), T.Dpi(6) + T.Fh(19), Width - T.Dpi(8), T.Fh(20)), t.SubText, TF | TextFormatFlags.EndEllipsis);

            var r = Plot(); var td = _today?.Of(_name) ?? new List<DayPoint>(); var yd = _yday?.Of(_name) ?? new List<DayPoint>();
            for (int h = 0; h <= 24; h += 6)
            {
                int x = r.Left + r.Width * h / 24; using (var p = new Pen(t.Border)) g.DrawLine(p, x, r.Top, x, r.Bottom);
                string s = I18n.F("{0}시", h); int w = TextRenderer.MeasureText(g, s, t.Small, Size.Empty, TF).Width;
                TextRenderer.DrawText(g, s, t.Small, new Point(h == 24 ? x - w : h == 0 ? x : x - w / 2, r.Bottom + T.Dpi(3)), t.SubText, TF);
            }
            using (var p = new Pen(t.Border)) g.DrawLine(p, r.Left, r.Bottom, r.Right, r.Bottom);
            if (!Day.On && td.Count == 0) { Center(g, r, I18n.T("하루 기록이 꺼져 있습니다 (설정 › 하루 기록).")); return; }
            if (td.Count + yd.Count < 2) { Center(g, r, I18n.T("5분마다 하나씩 모아 하루 곡선을 그립니다. 켜 두면 여기에 나타납니다.")); return; }
            int max = Math.Max(1, Math.Max(td.Count > 0 ? td.Max(x => x.Priv) : 0, yd.Count > 0 ? yd.Max(x => x.Priv) : 0)); max = max * 11 / 10 + 1;
            Theme.HQ(g);
            Curve(g, r, yd, DateTime.Today.AddDays(-1), max, Color.FromArgb(t.Dark ? 110 : 130, t.SubText), false);
            Curve(g, r, td, DateTime.Today, max, t.Accent, true);
            g.SmoothingMode = SmoothingMode.None;
            // 오른쪽: 오늘 최고 · 최저
            if (td.Count > 0)
            {
                int hi = td.Max(x => x.Priv), lo = td.Min(x => x.Priv);
                TextRenderer.DrawText(g, I18n.T("최고") + "\n" + Mb(hi), t.Small, new Point(r.Right + T.Dpi(8), r.Top), t.SubText, TF);
                if (r.Height > T.Fh(66)) TextRenderer.DrawText(g, I18n.T("최저") + "\n" + Mb(lo), t.Small, new Point(r.Right + T.Dpi(8), r.Top + T.Fh(36)), t.SubText, TF);
            }
            if (_hover >= 0 && td.Count > 0)
            {
                long m0 = Day.ToMin(DateTime.Today), m = m0 + (long)((_hover - r.Left) / (double)r.Width * 1440);
                var q = td.OrderBy(x => Math.Abs(x.Min - m)).First(); if (Math.Abs(q.Min - m) > 20) return;
                int x0 = r.Left + (int)((q.Min - m0) * r.Width / 1440); using (var p = new Pen(t.SubText)) g.DrawLine(p, x0, r.Top, x0, r.Bottom);
                string s = Day.ToTime(q.Min).ToString("HH:mm") + "  " + Mb(q.Priv) + "  ·  " + I18n.F("{0}개", q.Count); var sz = TextRenderer.MeasureText(g, s, t.Small, Size.Empty, TF);
                var b = new Rectangle(Math.Min(r.Right - sz.Width - T.Dpi(12), x0 + T.Dpi(6)), r.Top, sz.Width + T.Dpi(12), sz.Height + T.Dpi(6));
                using (var br = new SolidBrush(t.Surface2)) g.FillRectangle(br, b); using (var p = new Pen(t.Border)) g.DrawRectangle(p, b);
                TextRenderer.DrawText(g, s, t.Small, new Point(b.X + T.Dpi(6), b.Y + T.Dpi(3)), t.Text, TF);
            }
        }
        static void Center(Graphics g, Rectangle r, string s) { using (var b = new SolidBrush(T.Cur.Window)) g.FillRectangle(b, r.Left, r.Top, r.Width + 1, r.Height); TextRenderer.DrawText(g, s, T.Cur.Small, r, T.Cur.SubText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix); }
        static void Curve(Graphics g, Rectangle r, List<DayPoint> l, DateTime day, int max, Color c, bool fill)
        {
            long m0 = Day.ToMin(day); var seg = new List<PointF>(); long prev = 0;
            void End()
            {
                if (seg.Count == 1) using (var b = new SolidBrush(c)) g.FillEllipse(b, seg[0].X - 1.5f, seg[0].Y - 1.5f, 3, 3);
                if (seg.Count > 1)
                {
                    if (fill) { var f = new List<PointF>(seg) { new PointF(seg[seg.Count - 1].X, r.Bottom), new PointF(seg[0].X, r.Bottom) }; using (var b = new SolidBrush(Color.FromArgb(T.Cur.Dark ? 60 : 45, c))) g.FillPolygon(b, f.ToArray()); }
                    using (var p = new Pen(c, fill ? T.DpiScale * 1.8f : T.DpiScale * 1.2f)) g.DrawLines(p, seg.ToArray());
                }
                seg.Clear();
            }
            foreach (var x in l)
            {
                if (prev > 0 && x.Min - prev > Day.Step * 2 + 2) End();   // MemUp 이나 앱이 꺼져 있던 동안은 잇지 않음
                prev = x.Min; seg.Add(new PointF(r.Left + (x.Min - m0) * r.Width / 1440f, r.Bottom - x.Priv * (float)r.Height / max));
            }
            End();
        }
    }

    /// <summary>누수 예보의 근거: 표본(옅은 선) · 구간마다 가장 낮았던 값(점) · 앞으로의 범위(옅은 부채꼴)</summary>
    sealed class ForecastGraph : Control
    {
        public Forecast F; static readonly TextFormatFlags TF = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
        public ForecastGraph() { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true); BackColor = T.Cur.Window; Height = T.Fh(192); AccessibleRole = AccessibleRole.Graphic; }
        protected override void OnPaint(PaintEventArgs e)
        {
            var t = T.Cur; var g = e.Graphics; g.Clear(BackColor); if (F == null || F.Data.Count < 2) return;
            TextRenderer.DrawText(g, F.Name + "  ·  " + I18n.F("시간마다 약 {0} MB (낮으면 {1} · 높으면 {2})", F.Rate.ToString("0"), F.Low.ToString("0"), F.High.ToString("0")), t.Bold, new Rectangle(T.Dpi(4), T.Dpi(6), Width - T.Dpi(8), T.Fh(20)), t.Text, TF | TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(g, Forecasts.Outlook(F) + "  ·  " + Forecasts.Basis(F), t.Small, new Rectangle(T.Dpi(4), T.Dpi(6) + T.Fh(20), Width - T.Dpi(8), T.Fh(18)), t.SubText, TF | TextFormatFlags.EndEllipsis);
            var r = new Rectangle(T.Dpi(4), T.Fh(54), Math.Max(10, Width - T.Dpi(84)), Math.Max(10, Height - T.Fh(54) - T.Fh(38)));
            double h1 = F.Data[F.Data.Count - 1].h, h2 = h1 * 1.5; double top = Math.Max(F.Data.Max(x => x.mb), F.NowMb + F.High * (h2 - h1)) * 1.05, bot = F.Data.Min(x => x.mb) * 0.9;
            PointF Pt(double h, double mb) => new PointF((float)(r.Left + h / h2 * r.Width), (float)(r.Bottom - (mb - bot) / Math.Max(1, top - bot) * r.Height));
            using (var p = new Pen(t.Border)) { g.DrawLine(p, r.Left, r.Bottom, r.Right, r.Bottom); var x = Pt(h1, bot).X; g.DrawLine(p, x, r.Top, x, r.Bottom); }
            Theme.HQ(g);
            var a = Pt(h1, F.Floors[F.Floors.Count - 1].mb);
            using (var b = new SolidBrush(Color.FromArgb(t.Dark ? 60 : 45, t.Warn))) g.FillPolygon(b, new[] { a, Pt(h2, F.Floors[F.Floors.Count - 1].mb + F.High * (h2 - h1)), Pt(h2, F.Floors[F.Floors.Count - 1].mb + F.Low * (h2 - h1)) });
            using (var p = new Pen(t.Warn, T.DpiScale * 1.6f) { DashStyle = DashStyle.Dash }) g.DrawLine(p, a, Pt(h2, F.Floors[F.Floors.Count - 1].mb + F.Rate * (h2 - h1)));
            using (var p = new Pen(Color.FromArgb(150, t.SubText), T.DpiScale)) g.DrawLines(p, F.Data.Select(x => Pt(x.h, x.mb)).ToArray());
            float d = T.Dpi(6); using (var b = new SolidBrush(t.Accent)) foreach (var f in F.Floors) { var q = Pt(f.h, f.mb); g.FillEllipse(b, q.X - d / 2, q.Y - d / 2, d, d); }
            g.SmoothingMode = SmoothingMode.None;
            TextRenderer.DrawText(g, Kit.Size(top * 1048576), t.Small, new Point(r.Right + T.Dpi(8), r.Top), t.SubText, TF); TextRenderer.DrawText(g, Kit.Size(bot * 1048576), t.Small, new Point(r.Right + T.Dpi(8), r.Bottom - T.Fh(14)), t.SubText, TF);
            string now = I18n.T("지금"), far = I18n.F("{0}시간 뒤", (h2 - h1).ToString("0.#")); int nx = (int)Pt(h1, bot).X, nw = TextRenderer.MeasureText(g, now, t.Small, Size.Empty, TF).Width, fw = TextRenderer.MeasureText(g, far, t.Small, Size.Empty, TF).Width;
            TextRenderer.DrawText(g, now, t.Small, new Point(nx - nw / 2, r.Bottom + T.Dpi(2)), t.SubText, TF); TextRenderer.DrawText(g, far, t.Small, new Point(r.Right - fw, r.Bottom + T.Dpi(2)), t.SubText, TF);
            TextRenderer.DrawText(g, I18n.T("회색 선: 잰 값 · 점: 구간마다 가장 낮았던 값 · 부채꼴: 이대로 늘 때의 범위 (추정)"), t.Small, new Rectangle(T.Dpi(4), r.Bottom + T.Fh(19), Width - T.Dpi(8), T.Fh(18)), t.SubText, TF | TextFormatFlags.EndEllipsis);
        }
    }

    static class Cards
    {
        static Label Bold(string s) => new Label { Text = s, AutoSize = true, Font = T.Cur.Bold, ForeColor = T.Cur.Text, BackColor = Color.Transparent };
        static void Under(TCard c, Label l, bool warn = false) { KitForm.Full(c, l); l.Margin = new Padding(T.Dpi(30), 0, 0, T.Dpi(6)); if (warn) l.ForeColor = T.Cur.Warn; }

        // ── 앱 예산 (제한 페이지) ──
        internal static string NewApp; internal static int NewMb;
        public static TCard Budget(IWin32Window owner, Action refresh, out Action live)
        {
            var t = T.Cur; var c = new TCard("앱 예산", "앱 하나가 이만큼까지만 쓰면 좋겠다고 정해 두면, 넘었을 때 알려 줍니다. 막지는 않습니다 (막으려면 위의 새 규칙)");
            var app = new TInput(240); app.Box.Text = NewApp ?? ""; var mb = new TNumber(64, 262144, 110) { Increment = 64 }; mb.Value = NewMb > 0 ? NewMb : 2048;
            var sug = new TButton("평소에 맞추기"); var act = new TCombo(260, Budgets.ActNames.Select(x => (object)I18n.T(x)).ToArray()) { SelectedIndex = 0 }; var ok = new TButton("예산 정하기", BtnKind.Primary);
            var hint = KitForm.Sub(I18n.T(Budgets.ActDescs[0])); var said = KitForm.Sub(""); said.Visible = false;
            KitForm.Row(c, "앱", app); KitForm.Row(c, "예산 (MB)", L.Row(mb, sug)); KitForm.Row(c, "넘으면", act); KitForm.Full(c, hint); KitForm.Full(c, said); KitForm.Full(c, ok);
            act.SelectedIndexChanged += (s, e) => hint.Text = I18n.T(Budgets.ActDescs[Math.Max(0, act.SelectedIndex)]);
            sug.Click += (s, e) =>
            {
                string n = Exclusions.Norm(app.Box.Text); int v = n == "" ? 0 : Budgets.Suggest(n, Day.LoadRange(DateTime.Today, 7)); said.Visible = true;
                if (v > 0) { mb.Value = Math.Max(64, v); said.Text = I18n.F("지난 7일 기록에서 {0} 이(가) 평소 쓰는 만큼보다 15% 넉넉하게 잡았습니다.", n); }
                else said.Text = n == "" ? I18n.T("앱 이름을 먼저 적으세요 (예: chrome).") : I18n.F("{0} 의 기록이 두 시간보다 적어서 아직 고를 수 없습니다.", n);
            };
            ok.Click += (s, e) =>
            {
                string n = Exclusions.Norm(app.Box.Text); if (n == "") { said.Visible = true; said.Text = I18n.T("앱 이름을 먼저 적으세요 (예: chrome)."); return; }
                Budgets.Set(n, (int)mb.Value, Budgets.ActIds[act.SelectedIndex]); NewApp = null; NewMb = 0; refresh();
            };
            var rows = new List<(Budget b, Label l, TProgress p)>();
            foreach (var b0 in Budgets.List)
            {
                var b = b0; var st = L.Text("", true, 620); var pr = new TProgress(360); var del = new TButton("빼기"); del.Click += (s, e) => { Budgets.Remove(b.App); refresh(); };
                KitForm.Full(c, L.Row(Bold(b.App), L.Text(I18n.F("예산 {0} · {1}", Kit.Size((double)b.Mb * 1048576), I18n.T(Budgets.ActNames[Array.IndexOf(Budgets.ActIds, b.Act)])), true), del)); KitForm.Full(c, pr); KitForm.Full(c, st); rows.Add((b, st, pr));
            }
            live = () =>
            {
                var ps = Monitor.Processes;
                foreach (var (b, l, p) in rows)
                {
                    long now = ps.Where(x => string.Equals(x.Name, b.App, StringComparison.OrdinalIgnoreCase)).Sum(x => x.PrivateWs), cap = (long)b.Mb << 20; bool over = now > cap;
                    p.Value = now / (double)cap; string s = now == 0 ? I18n.T("지금은 꺼져 있습니다") : I18n.F("지금 {0} · 예산의 {1}%", Kit.Size(now), (int)(now * 100 / cap)); if (b.Today > 0) s += " · " + I18n.F("오늘 {0}번 넘음", b.Today); if (b.Lowered != null) s += " · " + I18n.T("메모리 우선순위를 낮춰 둠");
                    if (l.Text != s) l.Text = s; l.ForeColor = over ? t.Warn : t.SubText;
                }
            };
            live();
            return c;
        }

        /// <summary>MemUp 이 앱에 한 일. 없으면 null</summary>
        public static TCard Done(Action refresh)
        {
            List<Act> l; lock (Acts.List) l = Acts.List.Take(8).ToList(); if (l.Count == 0) return null;
            var c = new TCard("MemUp 이 앱에 한 일", "이번에 켠 뒤의 내역입니다. 작업 집합 비우기는 앱이 다시 쓰면 저절로 돌아오므로 되돌릴 것이 없습니다");
            foreach (var a0 in l)
            {
                var a = a0; string s = a.Time.ToString("HH:mm") + "   " + a.App + "   " + I18n.T(a.What) + "   " + a.Why + (a.Undone ? "   (" + I18n.T("되돌림") + ")" : "");
                if (!a.CanUndo) { KitForm.Full(c, L.Text(s, true, 640)); continue; }
                var b = new TButton("되돌리기"); b.Click += (x, e) => { Acts.Undo(a); refresh(); }; KitForm.Full(c, L.Row(L.Text(s, true, 520), b));
            }
            return c;
        }

        // ── 실험실: 쉬는 창 잠재우기 ──
        static List<Nap> _naps; static int _napSkip;
        internal static void DemoNaps() { var p = Procs.Snapshot(); _naps = Sleep.Plan(p, p, 2, DateTime.Now, out _napSkip); }
        /// <summary>자는 앱 목록 + 깨우기. 없으면 null</summary>
        public static TCard Asleep(Action refresh)
        {
            var l = Sleep.List; if (l.Count == 0) return null;
            var c = new TCard("🧪 " + I18n.T("재워 둔 앱"), I18n.F("창을 다시 열면 깨어납니다. 깨어나지 않으면 여기서 깨우세요. {0}시간이 지나거나 MemUp 을 끄면 모두 깨웁니다", Sleep.MaxHours));
            foreach (var s0 in l) { var s = s0; var b = new TButton("깨우기"); b.Click += (x, e) => { Sleep.Wake(s.Name, "사용자"); refresh(); }; KitForm.Full(c, L.Row(Bold(s.Name), L.Text(I18n.F("{0}부터 · 재우기 전 {1}", s.Since.ToString("HH:mm"), Kit.Size(s.Mb * 1048576.0)), true), b)); }
            if (l.Count > 1) { var all = new TButton("모두 깨우기", BtnKind.Primary); all.Click += (x, e) => { Sleep.WakeAll("사용자"); refresh(); }; KitForm.Full(c, all); }
            return c;
        }
        public static TCard SleepPlan(IWin32Window owner, Action refresh)
        {
            var t = T.Cur; var c = new TCard("🧪 " + I18n.T("쉬는 창 잠재우기"), "먼저 살펴보고, 고른 앱만 재웁니다. MemUp 이 알아서 재우는 일은 없습니다");
            if (!Freezer.Supported) { var no = KitForm.Sub("이 Windows 에는 앱을 안전하게 재우는 기능이 없습니다 (Windows 11 부터). 그래서 쓸 수 없습니다."); no.ForeColor = t.Warn; KitForm.Full(c, no); return c; }
            KitForm.Full(c, KitForm.Sub("재운 앱은 완전히 멈추고 RAM 에서 내려갑니다. 그동안 알림 · 내려받기 · 음악 · 자동 저장도 멈추고, 인터넷 연결이 끊길 수 있습니다. 저장하지 않은 글이 있는 앱은 먼저 저장하세요."));
            var look = new TButton(_naps == null ? "살펴보기" : "다시 살펴보기", _naps == null ? BtnKind.Primary : BtnKind.Normal); var put = new TButton("고른 앱 재우기", BtnKind.Primary); var msg = KitForm.Sub("");
            var checks = new List<(Nap n, TCheck k)>();
            if (_naps != null)
            {
                foreach (var n in _naps.Take(12)) { var k = new TCheck(n.Name + "  ·  " + Kit.Size(n.Mb * 1048576.0)) { Checked = n.Pick }; KitForm.Full(c, k); Under(c, KitForm.Sub(n.Note()), !n.V.Free || n.Busy || n.Kids); checks.Add((n, k)); }
                msg.Text = (_naps.Count == 0 ? I18n.T("재울 만한 앱이 없습니다.") : I18n.F("{0}분 넘게 쉬고 최소화된 앱만 골라 두었습니다.", Sleep.RestMinutes)) + (_napSkip > 0 ? " " + I18n.F("Windows · 보호된 게임 · 지금 쓰는 창 같은 {0}개는 뺐습니다.", _napSkip) : "");
            }
            KitForm.Full(c, msg); KitForm.Full(c, _naps != null && _naps.Count > 0 ? L.Row(put, look) : L.Row(look));
            look.Click += async (s, e) =>
            {
                look.Enabled = put.Enabled = false; msg.Text = I18n.T("앱이 일하고 있는지 2초 동안 보고 있습니다…");
                var r = await Task.Run(() => { var a = Procs.Snapshot(); System.Threading.Thread.Sleep(Procs.Fake != null ? 0 : 2000); var b = Procs.Snapshot(); var p = Sleep.Plan(a, b, 2, DateTime.Now, out int k); return (p, k); });
                _naps = r.p; _napSkip = r.k; if (!c.IsDisposed) refresh();
            };
            put.Click += async (s, e) =>
            {
                var names = checks.Where(x => x.k.Checked).Select(x => x.n).ToList(); if (names.Count == 0) { msg.Text = I18n.T("재울 앱을 하나 이상 고르세요."); return; }
                var risky = names.Where(n => !n.V.Free || n.Busy || n.Kids).ToList();
                if (risky.Count > 0 && !Dialogs.Confirm(owner, I18n.T("걸리는 것이 있는 앱도 골랐습니다. 재우는 동안 하던 일이 멈춥니다.") + "\n\n" + string.Join("\n", risky.Select(n => n.Name + ": " + n.Note())), "그래도 재우기", "취소", true)) return;
                look.Enabled = put.Enabled = false;
                var err = await Task.Run(() => names.Select(n => (n.Name, e: Sleep.Put(n.Name, DateTime.Now))).Where(x => x.e != null).ToList());
                _naps = null; if (err.Count > 0) Acts.Say("쉬는 창 잠재우기", I18n.T("재우지 못한 앱") + ": " + string.Join(" · ", err.Select(x => x.Name + " (" + x.e + ")")));
                if (!c.IsDisposed) refresh();
            };
            return c;
        }

        // ── 실험실: 게임 앞 준비 ──
        public static TCard GamePrep(Action refresh)
        {
            var c = new TCard("🧪 " + I18n.T("게임 앞 준비"), "게임에 남겨 둘 만큼만, 다른 앱을 RAM 에서 잠깐 내립니다. 앱을 끄거나 멈추지 않습니다");
            if (Prep.Active)
            {
                var st = L.Text(Prep.Game != "" ? I18n.F("{0} 이(가) 끝나면 저절로 되돌립니다.", Prep.Game) : I18n.T("준비했습니다. 게임(전체 화면)을 켜면 끝날 때까지 지켜보고, 끝나면 저절로 되돌립니다."), false, 640);
                var un = new TButton("지금 되돌리기", BtnKind.Primary); un.Click += (s, e) => { Prep.End(null); refresh(); }; KitForm.Full(c, st); KitForm.Full(c, un); return c;
            }
            var m = Monitor.Status; long total = m == null ? 0 : m.Total >> 30, avail = m == null ? 0 : m.Available >> 20;
            var opts = new[] { 4, 6, 8, 12, 16, 24, 32 }.Where(x => x < Math.Max(5, total)).ToArray(); int gb = opts.Contains(Prep.TargetGb) ? Prep.TargetGb : opts.LastOrDefault(x => x <= Prep.TargetGb); if (gb == 0) gb = opts[0];
            var target = new TCombo(110, opts.Select(x => (object)(x + " GB")).ToArray()) { SelectedIndex = Array.IndexOf(opts, gb) }; target.SelectedIndexChanged += (s, e) => { Prep.TargetGb = opts[target.SelectedIndex]; refresh(); };
            KitForm.Row(c, "게임에 남겨 둘 만큼", target);
            var plan = Prep.Plan(Monitor.Processes, avail, gb * 1024L, out long need);
            KitForm.Full(c, L.Text(need <= 0 ? I18n.F("지금 쓸 수 있는 메모리가 {0} 라서 넉넉합니다. 준비할 것이 없습니다.", Kit.Size(avail * 1048576.0)) : I18n.F("지금 쓸 수 있는 메모리는 {0}. {1} 가 더 필요합니다.", Kit.Size(avail * 1048576.0), Kit.Size(need * 1048576.0)), false, 640));
            var checks = new List<(Give g, TCheck k)>();
            foreach (var g in plan.Take(8)) { var k = new TCheck(g.Name + "  ·  " + Kit.Size(g.Mb * 1048576.0)) { Checked = g.Pick }; KitForm.Full(c, k); if (g.V.Soft != null) Under(c, KitForm.Sub(I18n.T(g.V.Soft)), true); checks.Add((g, k)); }
            var msg = KitForm.Sub("고른 앱의 작업 집합을 비우고 메모리 우선순위를 낮춥니다. 앱을 다시 쓰면 그 앱은 바로 원래대로 돌아오고, 처음 몇 초는 느릴 수 있습니다."); KitForm.Full(c, msg);
            var go = new TButton("준비하기", BtnKind.Primary); var re = new TButton("다시 살펴보기"); re.Click += (s, e) => refresh(); KitForm.Full(c, L.Row(go, re));
            go.Click += async (s, e) =>
            {
                var names = checks.Where(x => x.k.Checked).Select(x => x.g.Name).ToList(); if (names.Count == 0) { msg.Text = I18n.T("내릴 앱을 하나 이상 고르세요."); return; }
                go.Enabled = re.Enabled = false; msg.Text = I18n.T("준비하는 중…");
                var r = await Task.Run(() => { long a = Mem.Status().Available; int n = Prep.Do(names, DateTime.Now); System.Threading.Thread.Sleep(3000); return (n, d: Mem.Status().Available - a); });
                Acts.Say("게임 앞 준비", r.n == 0 ? I18n.T("내릴 수 있는 앱이 없었습니다 (권한이 없거나 그사이 꺼짐).") : I18n.F("앱 {0}개를 내렸습니다. 쓸 수 있는 메모리가 {1} 늘었습니다.", r.n, Kit.Size(Math.Max(0, r.d))));
                if (!c.IsDisposed) refresh();
            };
            return c;
        }

        // ── 설정: 하루 기록 ──
        public static TCard DayCard(IWin32Window owner)
        {
            var c = new TCard("하루 기록", "앱마다 메모리를 5분에 한 번 적어 하루 곡선 · 한 줄 이유 · 누수 예보에 씁니다. 이 PC 에만 저장하고 14일이 지나면 지웁니다");
            var on = new TCheck("하루 기록하기") { Checked = Day.On }; var st = KitForm.Sub("");
            void Fill() { var (d, b) = Day.Stored(); st.Text = d == 0 ? I18n.T("아직 저장한 기록이 없습니다.") : I18n.F("{0}일치 · {1}", d, Kit.Size(b)); }
            on.CheckedChanged += (s, e) => Day.On = on.Checked; var del = new TButton("기록 지우기");
            del.Click += (s, e) => { if (Dialogs.Confirm(owner, "모아 둔 하루 기록을 모두 지웁니다. 되돌릴 수 없습니다.", "지우기", "취소", true)) { Day.Clear(); Fill(); } };
            Fill(); KitForm.Full(c, on); KitForm.Full(c, st); KitForm.Full(c, del); return c;
        }
    }
}
