using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace DSHLauncher;

public enum PclBtnColor { None, Normal, Highlight, Red }
public enum PclRadioKind { None, Nav, Pill }

/// <summary>
/// PCL2 MyButton / MyRadioButton 的动画复刻（颜色渐变 + 按下缩放回弹）。
/// 数值取自 Hex-Dragon/PCL2 Controls/MyButton.xaml.vb 与 MyRadioButton.xaml.vb。
/// </summary>
public static class PclAnim
{
    public static readonly DependencyProperty ColorTypeProperty = DependencyProperty.RegisterAttached(
        "ColorType", typeof(PclBtnColor), typeof(PclAnim), new PropertyMetadata(PclBtnColor.None, OnColorTypeChanged));

    private static void OnColorTypeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not Button b) return;
        b.ClearValue(BtnStateProperty);
        if (b.IsLoaded)
            AnimateButtonColors(b, b.IsMouseOver && b.IsEnabled, ButtonColorInMs);
    }
    public static PclBtnColor GetColorType(DependencyObject o) => (PclBtnColor)o.GetValue(ColorTypeProperty);
    public static void SetColorType(DependencyObject o, PclBtnColor v) => o.SetValue(ColorTypeProperty, v);

    public static readonly DependencyProperty RadioKindProperty = DependencyProperty.RegisterAttached(
        "RadioKind", typeof(PclRadioKind), typeof(PclAnim), new PropertyMetadata(PclRadioKind.None));
    public static PclRadioKind GetRadioKind(DependencyObject o) => (PclRadioKind)o.GetValue(RadioKindProperty);
    public static void SetRadioKind(DependencyObject o, PclRadioKind v) => o.SetValue(RadioKindProperty, v);

    // PCL 调色板：跟随 ThemeManager 当前主题（不再写死 #1370F3 等）
    private static Color ColBrush1 => ThemeManager.C1;
    private static Color ColBrush2 => ThemeManager.C2;
    private static Color ColBrush3 => ThemeManager.C3;
    private static Color ColBrush7 => ThemeManager.C7;
    private static Color ColThird => ThemeManager.C3;
    private static Color ColHalfWhite => ThemeManager.HalfWhite;
    private static Color ColRedBack => ThemeManager.RedBack;
    private static Color ColRedLight => ThemeManager.RedLight;
    private static Color ColRedDark => ThemeManager.RedDark;
    private static Color ColGray4 => ThemeManager.Gray4.ToWpf();
    private static Color ColNavText => ThemeManager.NavText;
    private static Color ColWhite => ThemeManager.White;

    // 主题切换时用弱引用找回已动画过的按钮/单选，重刷一次目标色
    private static readonly List<WeakReference<Button>> TrackedButtons = new();
    private static readonly List<WeakReference<RadioButton>> TrackedRadios = new();

    // PCL 时长常量
    private const int ButtonColorInMs = 100;
    private const int ButtonColorOutMs = 200;
    private const int RadioMouseInMs = 90;
    private const int RadioMouseOutMs = 150;
    private const int RadioCheckMs = 120;

    private sealed class BtnState
    {
        public bool Down;
        public Border? Bd;
        public ContentPresenter? Cp;
        public SolidColorBrush? Bg;
        public SolidColorBrush? Border;
        public SolidColorBrush? Fg;
    }

    private sealed class RadioState
    {
        public Border? Bd;
        public TextBlock? Tx;
        public SolidColorBrush? Bg;
        public SolidColorBrush? Fg;
    }

    private static readonly DependencyProperty BtnStateProperty = DependencyProperty.RegisterAttached(
        "BtnState", typeof(BtnState), typeof(PclAnim), new PropertyMetadata(null));
    private static readonly DependencyProperty RadioStateProperty = DependencyProperty.RegisterAttached(
        "RadioState", typeof(RadioState), typeof(PclAnim), new PropertyMetadata(null));

    private static bool _registered;

    public static void Register()
    {
        if (_registered) return;
        _registered = true;

        EventManager.RegisterClassHandler(typeof(Button), Mouse.MouseEnterEvent, new MouseEventHandler(OnButtonEnter));
        EventManager.RegisterClassHandler(typeof(Button), Mouse.MouseLeaveEvent, new MouseEventHandler(OnButtonLeave));
        EventManager.RegisterClassHandler(typeof(Button), UIElement.PreviewMouseLeftButtonDownEvent, new MouseButtonEventHandler(OnButtonDown));
        EventManager.RegisterClassHandler(typeof(Button), UIElement.PreviewMouseLeftButtonUpEvent, new MouseButtonEventHandler(OnButtonUp));

        EventManager.RegisterClassHandler(typeof(RadioButton), Mouse.MouseEnterEvent, new MouseEventHandler(OnRadioEnter));
        EventManager.RegisterClassHandler(typeof(RadioButton), Mouse.MouseLeaveEvent, new MouseEventHandler(OnRadioLeave));
        EventManager.RegisterClassHandler(typeof(RadioButton), ToggleButton.CheckedEvent, new RoutedEventHandler(OnRadioCheckedChanged));
        EventManager.RegisterClassHandler(typeof(RadioButton), ToggleButton.UncheckedEvent, new RoutedEventHandler(OnRadioCheckedChanged));
        EventManager.RegisterClassHandler(typeof(RadioButton), FrameworkElement.LoadedEvent, new RoutedEventHandler(OnRadioLoaded));

        ThemeManager.ThemeApplied += RefreshThemeColors;
    }

    private static void RefreshThemeColors()
    {
        for (int i = TrackedButtons.Count - 1; i >= 0; i--)
        {
            if (!TrackedButtons[i].TryGetTarget(out var b)) { TrackedButtons.RemoveAt(i); continue; }
            AnimateButtonColors(b, b.IsMouseOver && b.IsEnabled, 0);
        }
        for (int i = TrackedRadios.Count - 1; i >= 0; i--)
        {
            if (!TrackedRadios[i].TryGetTarget(out var r)) { TrackedRadios.RemoveAt(i); continue; }
            UpdateRadio(r, 0);
        }
    }

    // ================= Button =================

    private static (Color border, Color bg) Palette(PclBtnColor type, bool hover)
    {
        return type switch
        {
            PclBtnColor.Normal => (hover ? ColBrush3 : ColBrush1, hover ? ColBrush7 : ColHalfWhite),
            PclBtnColor.Highlight => (hover ? ColBrush3 : ColBrush2, hover ? ColBrush7 : ColHalfWhite),
            PclBtnColor.Red => (hover ? ColRedLight : ColRedDark, hover ? ColRedBack : ColHalfWhite),
            _ => (ColBrush1, ColHalfWhite),
        };
    }

    private static BtnState? EnsureBtnState(Button b)
    {
        if (b.GetValue(BtnStateProperty) is BtnState existing) return existing;
        var type = GetColorType(b);
        if (type == PclBtnColor.None) return null;
        try { b.ApplyTemplate(); } catch { }
        if (b.Template?.FindName("bd", b) is not Border bd) return null;
        var cp = b.Template.FindName("cp", b) as ContentPresenter;
        var (idleBorder, idleBg) = Palette(type, false);
        var st = new BtnState
        {
            Bd = bd,
            Cp = cp,
            Bg = new SolidColorBrush(idleBg),
            Border = new SolidColorBrush(idleBorder),
            Fg = new SolidColorBrush(idleBorder),
        };
        bd.Background = st.Bg;
        bd.BorderBrush = st.Border;
        if (cp != null) cp.SetValue(TextElement.ForegroundProperty, st.Fg);
        b.SetValue(BtnStateProperty, st);
        TrackedButtons.Add(new WeakReference<Button>(b));
        return st;
    }

    private static void AnimateButtonColors(Button b, bool hover, int ms)
    {
        var st = EnsureBtnState(b);
        if (st == null) return;
        var type = GetColorType(b);
        var (targetBorder, targetBg) = Palette(type, hover);
        if (!b.IsEnabled)
        {
            targetBorder = ColGray4;
            targetBg = ColHalfWhite;
        }
        var ease = new QuadraticEase { EasingMode = EasingMode.EaseOut };
        AnimateColor(st.Border!, targetBorder, ms, ease);
        AnimateColor(st.Bg!, targetBg, ms, ease);
        AnimateColor(st.Fg!, targetBorder, ms, ease);
    }

    private static void OnButtonEnter(object sender, MouseEventArgs e)
    {
        if (sender is Button b && b.IsEnabled && GetColorType(b) != PclBtnColor.None)
            AnimateButtonColors(b, true, ButtonColorInMs);
    }

    private static void OnButtonLeave(object sender, MouseEventArgs e)
    {
        if (sender is not Button b) return;
        if (GetColorType(b) == PclBtnColor.None) return;
        AnimateButtonColors(b, false, ButtonColorOutMs);
        if (b.GetValue(BtnStateProperty) is BtnState st && st.Down)
        {
            st.Down = false;
            if (st.Bd != null) AnimateScaleTo(st.Bd, 1, 800, 0, new CubicEase { EasingMode = EasingMode.EaseOut });
        }
    }

    private static void OnButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not Button b || !b.IsEnabled || GetColorType(b) == PclBtnColor.None) return;
        var st = EnsureBtnState(b);
        if (st?.Bd == null) return; // 仅支持带 bd 模板的 PCL 风格按钮
        st.Down = true;
        var scale = EnsureScale(st.Bd);
        var strong = new CubicEase { EasingMode = EasingMode.EaseOut };
        var middle = new QuadraticEase { EasingMode = EasingMode.EaseOut };
        // PCL：0.955 - 当前值 在 80ms 内压到 0.955，再 -0.01 over 700ms → 0.945
        foreach (var prop in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty })
        {
            var anim = new DoubleAnimationUsingKeyFrames();
            anim.KeyFrames.Add(new EasingDoubleKeyFrame(0.955, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(80)), strong));
            anim.KeyFrames.Add(new EasingDoubleKeyFrame(0.945, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(780)), middle));
            scale.BeginAnimation(prop, anim);
        }
    }

    private static void OnButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is not Button b) return;
        if (b.GetValue(BtnStateProperty) is not BtnState st || !st.Down) return;
        st.Down = false;
        if (st.Bd != null) AnimateScaleTo(st.Bd, 1, 300, 10, new QuadraticEase { EasingMode = EasingMode.EaseOut });
    }

    private static void OnButtonEnabledChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is Button b && GetColorType(b) != PclBtnColor.None)
            AnimateButtonColors(b, b.IsMouseOver && b.IsEnabled, ButtonColorOutMs);
    }

    private static ScaleTransform EnsureScale(Border bd)
    {
        if (bd.RenderTransform is ScaleTransform s && !s.IsFrozen) return s;
        bd.RenderTransformOrigin = new Point(0.5, 0.5);
        s = new ScaleTransform(1, 1);
        bd.RenderTransform = s;
        return s;
    }

    private static void AnimateScaleTo(Border bd, double to, int ms, int delayMs, IEasingFunction ease)
    {
        var s = EnsureScale(bd);
        var dur = TimeSpan.FromMilliseconds(ms);
        var begin = TimeSpan.FromMilliseconds(delayMs);
        s.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(to, dur) { BeginTime = begin, EasingFunction = ease });
        s.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(to, dur) { BeginTime = begin, EasingFunction = ease });
    }

    // ================= RadioButton =================

    private static void UpdateRadio(RadioButton r, int ms)
    {
        var kind = GetRadioKind(r);
        if (kind == PclRadioKind.None) return;
        RadioState? st;
        try { r.ApplyTemplate(); } catch { /* ignore template apply timing */ }
        if (r.GetValue(RadioStateProperty) is RadioState existing)
        {
            st = existing;
        }
        else
        {
            if (r.Template?.FindName("bd", r) is not Border bd) return;
            var tx = r.Template.FindName("tx", r) as TextBlock;
            st = new RadioState
            {
                Bd = bd,
                Tx = tx,
                Bg = new SolidColorBrush(Colors.Transparent),
                Fg = new SolidColorBrush(kind == PclRadioKind.Nav ? ColNavText : ColBrush3),
            };
            bd.Background = st.Bg;
            if (tx != null) tx.Foreground = st.Fg;
            r.SetValue(RadioStateProperty, st);
            TrackedRadios.Add(new WeakReference<RadioButton>(r));
        }

        Color bg, fg;
        if (r.IsChecked == true)
        {
            bg = kind == PclRadioKind.Nav ? ThemeManager.NearWhite : ColBrush3;
            fg = kind == PclRadioKind.Nav ? ColBrush3 : ThemeManager.OnAccentColor;
        }
        else if (r.IsMouseOver)
        {
            bg = kind == PclRadioKind.Nav ? Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF) : ColBrush7;
            fg = kind == PclRadioKind.Nav ? ColWhite : ColBrush3;
        }
        else
        {
            bg = Colors.Transparent;
            fg = kind == PclRadioKind.Nav ? ColNavText : ColBrush3;
        }
        var ease = new QuadraticEase { EasingMode = EasingMode.EaseOut };
        AnimateColor(st.Bg!, bg, ms, ease);
        if (st.Fg != null) AnimateColor(st.Fg, fg, ms, ease);
    }

    private static void OnRadioEnter(object sender, MouseEventArgs e)
    {
        if (sender is RadioButton r && GetRadioKind(r) != PclRadioKind.None)
            UpdateRadio(r, r.IsChecked == true ? RadioCheckMs : RadioMouseInMs);
    }

    private static void OnRadioLeave(object sender, MouseEventArgs e)
    {
        if (sender is RadioButton r && GetRadioKind(r) != PclRadioKind.None)
            UpdateRadio(r, RadioMouseOutMs);
    }

    private static void OnRadioCheckedChanged(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton r && GetRadioKind(r) != PclRadioKind.None)
            UpdateRadio(r, RadioCheckMs);
    }

    private static void OnRadioLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton r && GetRadioKind(r) != PclRadioKind.None)
            UpdateRadio(r, 1);
    }

    // ================= common =================

    private static void AnimateColor(SolidColorBrush brush, Color to, int ms, IEasingFunction ease)
    {
        if (brush.IsFrozen) return;
        var anim = new ColorAnimation(to, TimeSpan.FromMilliseconds(Math.Max(1, ms))) { EasingFunction = ease };
        brush.BeginAnimation(SolidColorBrush.ColorProperty, anim);
    }

    /// <summary>PCL AniEaseOutFluent：1 - (1 - t)^p，p=2 Weak / 3 Middle / 4 Strong / 5 ExtraStrong。</summary>
    public static IEasingFunction EaseOutFluent(double power = 3) => new PclEaseOutFluent(power);
    /// <summary>PCL AniEaseInFluent：t^p。</summary>
    public static IEasingFunction EaseInFluent(double power = 3) => new PclEaseInFluent(power);
    /// <summary>PCL AniEaseOutBack：1 - (1 - t)^(3 - power/2) * cos(1.5πt)，Middle(power=3) → p=1.5。</summary>
    public static IEasingFunction EaseOutBack(double power = 3) => new PclEaseOutBack(power);
}

public sealed class PclEaseOutFluent : IEasingFunction
{
    private readonly double _p;
    public PclEaseOutFluent(double power = 3) { _p = power; }
    public double Ease(double t)
    {
        t = Math.Max(0, Math.Min(1, t));
        return 1 - Math.Pow(1 - t, _p);
    }
}

public sealed class PclEaseInFluent : IEasingFunction
{
    private readonly double _p;
    public PclEaseInFluent(double power = 3) { _p = power; }
    public double Ease(double t)
    {
        t = Math.Max(0, Math.Min(1, t));
        return Math.Pow(t, _p);
    }
}

public sealed class PclEaseOutBack : IEasingFunction
{
    private readonly double _p;
    public PclEaseOutBack(double power = 3) { _p = 3 - power * 0.5; }
    public double Ease(double t)
    {
        t = Math.Max(0, Math.Min(1, t));
        return 1 - Math.Pow(1 - t, _p) * Math.Cos(1.5 * Math.PI * t);
    }
}
