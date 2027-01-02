using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace DSHLauncher;

// PCL2 ModAnimation 的最小忠实移植（只移植 P6 页面切换需要的部分）：
//   · 按“组”管理动画：AniStart 前先 AniStop 同名组（PCL 的 AniStart(list, Name) 语义）
//   · AaOpacity / AaTranslateX / AaTranslateY：值为“增量”（目标 = 起始 + Delta），同属性自动串联
//   · AaCode：Delay 毫秒后执行；After=true 表示所有动画结束后执行
//   · 组结束后把模型值落为基值并清掉 Animation，便于下一次 AniStart 从头读值（PCL 同款“刷新时间”语义）

public enum PclAniKind { Opacity, TranslateX, TranslateY, Code }

public sealed class PclAniData
{
    public FrameworkElement? Element { get; init; }
    public PclAniKind Kind { get; init; }
    public double Delta { get; init; }
    public int Duration { get; init; }
    public int Delay { get; init; }
    public IEasingFunction? Ease { get; init; }
    public Action? Code { get; init; }
    public bool After { get; init; }
}

public static class PclAni
{
    private sealed class St
    {
        public double Opacity;
        public bool HasOpacity;
        public double TX, TY;
        public bool HasT;
        public TranslateTransform? TT;
    }

    private sealed class PropRef
    {
        public FrameworkElement El = null!;
        public TranslateTransform? TT;
        public int Prop;      // 0=Opacity 1=TX 2=TY
        public double Final;
    }

    private sealed class GroupTrack
    {
        public readonly List<PropRef> Refs = new();
        public readonly List<DispatcherTimer> Timers = new();
    }

    private static readonly Dictionary<string, GroupTrack> _groups = new();
    private static readonly ConditionalWeakTable<FrameworkElement, St> _states = new();

    private static St StateOf(FrameworkElement el) => _states.GetOrCreateValue(el);

    private static TranslateTransform EnsureTranslate(FrameworkElement el, St st)
    {
        if (st.TT != null && ReferenceEquals(el.RenderTransform, st.TT)) return st.TT;

        if (el.RenderTransform is TranslateTransform existing && !existing.IsFrozen && st.TT == null)
        {
            st.TT = existing;
            st.TX = existing.X;
            st.TY = existing.Y;
            st.HasT = true;
            return existing;
        }

        var tt = new TranslateTransform(st.HasT ? st.TX : 0, st.HasT ? st.TY : 0);
        var cur = el.RenderTransform;
        if (cur == null || cur is TranslateTransform || cur.Value.IsIdentity)
        {
            el.RenderTransform = tt;
        }
        else if (cur is TransformGroup g && !g.IsFrozen)
        {
            g.Children.Add(tt);
        }
        else
        {
            var ng = new TransformGroup();
            ng.Children.Add(cur);
            ng.Children.Add(tt);
            el.RenderTransform = ng;
        }
        st.TT = tt;
        return tt;
    }

    /// <summary>把元素的取值模型与基值直接写成指定值（PCL 里是直接赋值 Opacity / new TranslateTransform）。</summary>
    public static void Prepare(FrameworkElement el, double opacity, double tx, double ty)
    {
        var st = StateOf(el);
        st.Opacity = opacity; st.HasOpacity = true;
        st.TX = tx; st.TY = ty; st.HasT = true;
        el.Opacity = opacity;
        var tt = EnsureTranslate(el, st);
        tt.BeginAnimation(TranslateTransform.XProperty, null);
        tt.BeginAnimation(TranslateTransform.YProperty, null);
        tt.X = tx; tt.Y = ty;
    }

    /// <summary>PCL AniStop：停掉组内动画与延时回调，把值落到终点并清掉 Animation。</summary>
    public static void AniStop(string group)
    {
        if (!_groups.TryGetValue(group, out var tr)) return;
        _groups.Remove(group);
        StopTrack(tr);
    }

    private static void StopTrack(GroupTrack tr)
    {
        foreach (var t in tr.Timers) t.Stop();
        tr.Timers.Clear();
        foreach (var r in tr.Refs)
        {
            var st = _states.TryGetValue(r.El, out var s) ? s : null;
            if (r.Prop == 0)
            {
                r.El.BeginAnimation(UIElement.OpacityProperty, null);
                r.El.Opacity = r.Final;
                if (st != null) { st.Opacity = r.Final; st.HasOpacity = true; }
            }
            else if (r.TT != null)
            {
                var dp = r.Prop == 1 ? TranslateTransform.XProperty : TranslateTransform.YProperty;
                r.TT.BeginAnimation(dp, null);
                if (r.Prop == 1) { r.TT.X = r.Final; if (st != null) { st.TX = r.Final; st.HasT = true; } }
                else { r.TT.Y = r.Final; if (st != null) { st.TY = r.Final; st.HasT = true; } }
            }
        }
        tr.Refs.Clear();
    }

    public static void AniStart(IEnumerable<PclAniData> list, string group, bool refreshTime = true)
    {
        AniStop(group);
        var track = new GroupTrack();
        _groups[group] = track;

        var ops = list as IList<PclAniData> ?? list.ToList();
        var chainVal = new Dictionary<(FrameworkElement, int), double>();
        var chainEnd = new Dictionary<(FrameworkElement, int), int>();
        var maxEnd = 0;

        foreach (var op in ops)
        {
            if (op.Kind == PclAniKind.Code)
            {
                if (op.Code != null) ScheduleCode(track, op.Code, op.After ? maxEnd : op.Delay);
                continue;
            }
            if (op.Element == null) continue;

            var el = op.Element;
            var st = StateOf(el);
            var prop = (int)op.Kind - 1;                     // 0 Opacity / 1 TX / 2 TY
            var key = (el, prop);

            double from;
            if (!chainVal.TryGetValue(key, out from))
            {
                from = prop switch
                {
                    0 => st.HasOpacity ? st.Opacity : el.Opacity,
                    1 => st.HasT ? st.TX : 0,
                    _ => st.HasT ? st.TY : 0,
                };
            }

            var prevEnd = chainEnd.TryGetValue(key, out var pe) ? pe : 0;
            var begin = Math.Max(op.Delay, prevEnd);
            var to = from + op.Delta;
            var end = begin + Math.Max(1, op.Duration);
            chainVal[key] = to;
            chainEnd[key] = end;
            if (end > maxEnd) maxEnd = end;

            var anim = new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(Math.Max(1, op.Duration)))
            {
                BeginTime = TimeSpan.FromMilliseconds(begin),
                EasingFunction = op.Ease,
                FillBehavior = FillBehavior.HoldEnd,
            };

            if (prop == 0)
            {
                el.Opacity = from;
                el.BeginAnimation(UIElement.OpacityProperty, anim);
                track.Refs.Add(new PropRef { El = el, TT = null, Prop = 0, Final = to });
            }
            else
            {
                var tt = EnsureTranslate(el, st);
                if (prop == 1) tt.X = from; else tt.Y = from;
                tt.BeginAnimation(prop == 1 ? TranslateTransform.XProperty : TranslateTransform.YProperty, anim);
                track.Refs.Add(new PropRef { El = el, TT = tt, Prop = prop, Final = to });
            }
        }

        // 动画全部结束后自动收拾：把终点值落基值并清掉 Animation（PCL 的 AniStop 刷新时机）。
        var total = maxEnd + 2;
        var done = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(Math.Max(1, total)) };
        done.Tick += (_, _) =>
        {
            done.Stop();
            if (_groups.TryGetValue(group, out var cur) && ReferenceEquals(cur, track))
            {
                _groups.Remove(group);
                StopTrack(track);
            }
        };
        done.Start();
        track.Timers.Add(done);
    }

    private static void ScheduleCode(GroupTrack track, Action code, int delayMs)
    {
        var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(Math.Max(0, delayMs)) };
        t.Tick += (_, _) =>
        {
            t.Stop();
            track.Timers.Remove(t);
            code();
        };
        t.Start();
        track.Timers.Add(t);
    }
}
