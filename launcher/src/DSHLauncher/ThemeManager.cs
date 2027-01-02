using System.Windows;
using System.Windows.Media;

namespace DSHLauncher;

/// <summary>外观模式：自动跟随系统、浅色、深色。</summary>
public enum AppearanceMode
{
    Auto = 0,
    Light = 1,
    Dark = 2,
}

/// <summary>内置主题说明（原创配色）。</summary>
public sealed record ThemeInfo(int Id, string Name, string Hint);

/// <summary>RGB 浮点颜色，用于主题派生色计算。</summary>
public readonly record struct UiColor(double R, double G, double B)
{
    public static UiColor From(Color c) => new(c.R, c.G, c.B);

    public Color ToWpf(byte alpha = 255)
    {
        static byte Clamp(double d) => (byte)Math.Clamp(Math.Round(d), 0, 255);
        return Color.FromArgb(alpha, Clamp(R), Clamp(G), Clamp(B));
    }
}

/// <summary>
/// 主题引擎：内置原创主题（各自提供浅色 / 深色两套配色）、
/// 「自动 / 浅色 / 深色」三种外观模式，并把语义色写入应用资源。
/// 资源键名沿用 ColorBrush1..8 等旧键名，保证既有界面绑定不需要改名。
/// </summary>
public static class ThemeManager
{
    private sealed record Spec(
        string Name, string Hint,
        uint Accent, uint AccentDeep, uint AccentBright,
        uint LightBgA, uint LightBgB, uint LightSurface,
        uint DarkBgA, uint DarkBgB, uint DarkSurface,
        uint Ink, uint TopEnd = 0, double SurfaceAlpha = 1.0, double DarkSurfaceAlpha = 1.0);

    // 每个主题只给一组「设计种子」：强调色三档、浅色/深色背景两档、表面色、墨色；
    // 其余的语义色（悬停、边框、次级文字、禁用、软背景……）由 Build 统一推导。
    private static readonly Spec[] Specs =
    {
        new("晴空", "清透的天蓝，干净利落", 0x2E7CE4, 0x1A57B8, 0x5FA2F5, 0xEBF3FE, 0xF5F9FF, 0xFFFFFF, 0x0F1726, 0x16213A, 0x18233A, 0x1C2A3F),
        new("海盐", "低饱和青蓝，像海风", 0x27949C, 0x166E78, 0x54BCC2, 0xEAF6F6, 0xF3FBFA, 0xFFFFFF, 0x0D1B1D, 0x13272A, 0x152A2D, 0x163135),
        new("薄荷", "清凉的绿，带一点甜", 0x23946A, 0x167554, 0x4FB98A, 0xECF9F2, 0xF6FDF9, 0xFFFFFF, 0x0D1D17, 0x132A21, 0x152C23, 0x163126),
        new("苔绿", "森林苔藓的自然绿", 0x6F9B4B, 0x4E7830, 0x93BD69, 0xF2F7EA, 0xF9FCF3, 0xFFFFFF, 0x141C11, 0x1E2A19, 0x1F2B1B, 0x232E1B),
        new("琥珀", "暖阳般的琥珀金", 0xB37719, 0x8F5C0E, 0xD99B3F, 0xFBF3E6, 0xFEFAF1, 0xFFFFFF, 0x1F170C, 0x2B2113, 0x2C2315, 0x32240F),
        new("珊瑚", "温柔的珊瑚红", 0xE0614B, 0xBC4230, 0xF28C78, 0xFEF0EC, 0xFFF7F4, 0xFFFFFF, 0x21110E, 0x311B17, 0x321D19, 0x39201A),
        new("樱桃", "明媚的樱桃粉", 0xD1437A, 0xA92B5A, 0xEC7199, 0xFDEFF4, 0xFFF7FA, 0xFFFFFF, 0x210F1A, 0x31192A, 0x321B2C, 0x3A1E2E),
        new("紫藤", "梦幻的紫藤花", 0x7A67DE, 0x5745B8, 0xA08FF0, 0xF1EFFE, 0xF8F7FF, 0xFFFFFF, 0x141229, 0x1E1B3A, 0x1F1D3C, 0x241F44),
        new("暮霭", "黄昏时分的蓝紫", 0x5A6BD4, 0x3C4AAE, 0x8291EA, 0xEEF0FB, 0xF7F8FE, 0xFFFFFF, 0x11142A, 0x1B2040, 0x1C2243, 0x222A4E),
        new("焦糖", "焦糖奶茶的暖棕", 0xA9764A, 0x83562E, 0xC99A6E, 0xF7F0E8, 0xFCF8F2, 0xFFFFFF, 0x1D1610, 0x292016, 0x2A2117, 0x31261B),
        new("石墨", "冷静的中性灰", 0x56606F, 0x3B4453, 0x7A8799, 0xEDF0F4, 0xF6F8FA, 0xFFFFFF, 0x0D1015, 0x191E26, 0x1A2028, 0x1B222C),
        new("液态玻璃", "半透明磨砂质感", 0x3D7CDC, 0x2B5FBF, 0x78AFF5, 0xD9E8FF, 0xEDF3FF, 0xFFFFFF, 0x0E1422, 0x1A2340, 0x1C2842, 0x1A2640, 0x9BC0F7, 0.58, 0.55),
        new("极光", "青绿到淡紫的渐变", 0x1F8F86, 0x146B74, 0x5FC9BC, 0xE4F5F7, 0xF2ECFA, 0xFFFFFF, 0x0B141F, 0x151329, 0x141E2E, 0x16242B, 0x8FD9D0),
        new("霓虹", "赛博感的冷光", 0x1489A0, 0x0B6E86, 0x45C6DC, 0xE9F5FB, 0xF2EEFC, 0xFFFFFF, 0x070B18, 0x0E0A24, 0x121A30, 0x181C2E, 0xA78BFA),
        new("纸墨", "宣纸与朱砂的书卷气", 0xA04A2E, 0x7B3520, 0xC26848, 0xF5F0E6, 0xFBF8F1, 0xFFFDF8, 0x1D1914, 0x27211B, 0x29231C, 0x2A241C),
        new("莫兰迪", "低饱和的灰调色", 0x7B8A9E, 0x5F6D80, 0x9DA9BA, 0xEFEDE8, 0xF6F4F0, 0xFBFAF7, 0x191816, 0x23211E, 0x252320, 0x2B2823),
    };

    public static readonly IReadOnlyList<ThemeInfo> Themes =
        Specs.Select((s, i) => new ThemeInfo(i, s.Name, s.Hint)).ToList();

    public static int ThemeNow { get; private set; } = -1;
    public static AppearanceMode Appearance { get; private set; } = AppearanceMode.Auto;
    public static bool BackgroundGradient { get; private set; } = true;
    /// <summary>当前实际生效的外观是否为深色（自动模式下取系统值）。</summary>
    public static bool IsDark { get; private set; }
    public static bool SystemDark { get; private set; }

    public static event Action? ThemeApplied;

    // ===== 供 PclAnim / 代码后置使用的当前颜色快照 =====
    public static Color C1 { get; private set; }
    public static Color C2 { get; private set; }
    public static Color C3 { get; private set; }
    public static Color C4 { get; private set; }
    public static Color C5 { get; private set; }
    public static Color C6 { get; private set; }
    public static Color C7 { get; private set; }
    public static Color C8 { get; private set; }
    public static Color CBg0 { get; private set; }
    public static Color CBg1 { get; private set; }
    public static UiColor Gray1 { get; private set; }
    public static UiColor Gray2 { get; private set; }
    public static UiColor Gray3 { get; private set; }
    public static UiColor Gray4 { get; private set; }
    public static UiColor Gray5 { get; private set; }
    public static UiColor Gray6 { get; private set; }
    public static UiColor Gray7 { get; private set; }
    public static UiColor Gray8 { get; private set; }

    public static Color HalfWhite { get; private set; } = Color.FromArgb(0x55, 255, 255, 255);
    public static Color RedBack { get; private set; } = Color.FromArgb(0x33, 0xC0, 0x30, 0x2A);
    public static Color RedLight { get; private set; } = Color.FromRgb(0xD9, 0x48, 0x3F);
    public static Color RedDark { get; private set; } = Color.FromRgb(0xC0, 0x30, 0x2A);
    public static Color NavText { get; private set; } = Color.FromRgb(0xF2, 0xF6, 0xFF);
    public static Color White => Colors.White;
    public static Color NearWhite { get; private set; } = Color.FromRgb(0xFE, 0xFE, 0xFE);

    public static Color SurfaceColor { get; private set; } = Colors.White;
    public static Color SurfaceSolidColor { get; private set; } = Colors.White;
    public static Color SuccessColor { get; private set; } = Color.FromRgb(0x15, 0x97, 0x6A);
    public static Color SuccessBgColor { get; private set; } = Color.FromRgb(0xE3, 0xF5, 0xEC);
    public static Color DangerColor { get; private set; } = Color.FromRgb(0xC0, 0x30, 0x2A);
    public static Color DangerSoftColor { get; private set; } = Color.FromArgb(0x24, 0xC0, 0x30, 0x2A);
    public static Color StarColor { get; private set; } = Color.FromRgb(0xE0, 0x94, 0x00);
    public static Color TerminalBgColor { get; private set; } = Color.FromRgb(0x0E, 0x17, 0x26);
    public static Color TerminalFgColor { get; private set; } = Color.FromRgb(0xD8, 0xE4, 0xF5);
    public static Color CardBorderColor { get; private set; } = Color.FromRgb(0xE1, 0xE9, 0xF2);
    public static Color SemiTransparentColor { get; private set; } = Color.FromArgb(6, 0xF0, 0xF6, 0xFD);

    // ===== 调色板 =====

    private static Color Hx(uint v) => Color.FromRgb((byte)(v >> 16), (byte)(v >> 8), (byte)v);

    private static Color Mix(Color a, Color b, double t)
    {
        t = Math.Clamp(t, 0, 1);
        return Color.FromRgb(
            (byte)Math.Round(a.R + (b.R - a.R) * t),
            (byte)Math.Round(a.G + (b.G - a.G) * t),
            (byte)Math.Round(a.B + (b.B - a.B) * t));
    }

    private static Color WithAlpha(Color c, byte alpha) => Color.FromArgb(alpha, c.R, c.G, c.B);

    private static byte AlphaOf(double alpha) => (byte)Math.Round(Math.Clamp(alpha, 0, 1) * 255);

    /// <summary>读取 Windows「应用模式」：浅色为 1、深色为 0。</summary>
    public static bool DetectSystemDark()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            if (key?.GetValue("AppsUseLightTheme") is int v) return v == 0;
        }
        catch { /* registry unavailable: fall back to light */ }
        return false;
    }

    /// <summary>
    /// 应用主题：newTheme &lt; 0 表示沿用当前主题；mode 为空表示沿用当前外观模式。
    /// 状态没有变化且非 force 时返回 false（不重复刷新资源）。
    /// </summary>
    public static bool Apply(int newTheme = -1, AppearanceMode? mode = null, bool? backgroundGradient = null, bool force = false)
    {
        int idx = newTheme >= 0 ? Math.Clamp(newTheme, 0, Specs.Length - 1) : (ThemeNow < 0 ? 0 : ThemeNow);
        var m = mode ?? Appearance;
        bool gradient = backgroundGradient ?? BackgroundGradient;
        SystemDark = DetectSystemDark();
        bool dark = m == AppearanceMode.Dark || (m == AppearanceMode.Auto && SystemDark);
        if (!force && idx == ThemeNow && m == Appearance && gradient == BackgroundGradient && dark == IsDark) return false;

        ThemeNow = idx;
        Appearance = m;
        BackgroundGradient = gradient;
        IsDark = dark;
        Build(Specs[idx], dark);
        WriteResources();
        ThemeApplied?.Invoke();
        return true;
    }

    /// <summary>定时调用：自动模式下系统外观发生变化时重新应用。</summary>
    public static bool RefreshForSystem()
    {
        if (ThemeNow < 0 || Appearance != AppearanceMode.Auto) return false;
        bool sys = DetectSystemDark();
        if (sys == SystemDark) return false;
        return Apply(ThemeNow, Appearance, BackgroundGradient, force: true);
    }

    /// <summary>主题色带（画廊预览用）：亮端 → 深端。</summary>
    public static (Color Start, Color End) Swatch(int id)
    {
        var s = Specs[Math.Clamp(id, 0, Specs.Length - 1)];
        return (Hx(s.AccentBright), Hx(s.AccentDeep));
    }

    public static string AppearanceName() => IsDark ? "深色" : "浅色";

    private static void Build(Spec s, bool dark)
    {
        Color bgA = Hx(dark ? s.DarkBgA : s.LightBgA);
        Color bgB = Hx(dark ? s.DarkBgB : s.LightBgB);
        Color surfaceSolid = Hx(dark ? s.DarkSurface : s.LightSurface);
        Color surface = dark
            ? WithAlpha(surfaceSolid, AlphaOf(s.DarkSurfaceAlpha))
            : WithAlpha(surfaceSolid, AlphaOf(s.SurfaceAlpha));
        Color ink = dark ? Mix(Color.FromRgb(0xF3, 0xF6, 0xFB), Hx(s.Accent), 0.05) : Hx(s.Ink);

        Color accent = dark ? Mix(Hx(s.Accent), Colors.White, 0.14) : Hx(s.Accent);
        Color accentPressed = dark ? Hx(s.Accent) : Hx(s.AccentDeep);
        Color accentHover = dark ? Mix(Hx(s.AccentBright), Colors.White, 0.08) : Hx(s.AccentBright);

        Color ink1 = ink;
        Color ink2 = Mix(ink, bgA, dark ? 0.34 : 0.40);
        Color ink3 = Mix(ink, bgA, dark ? 0.52 : 0.58);
        Color disabled = Mix(ink, bgA, 0.72);
        Color line = dark ? Mix(surfaceSolid, Colors.White, 0.10) : Mix(surfaceSolid, ink, 0.10);
        Color lineStrong = dark ? Mix(surfaceSolid, Colors.White, 0.20) : Mix(surfaceSolid, ink, 0.20);
        Color surfaceAlt = dark ? Mix(surfaceSolid, Colors.White, 0.05) : Mix(surfaceSolid, bgA, 0.55);
        Color hoverSurface = dark ? Mix(surfaceSolid, accent, 0.16) : Mix(surfaceSolid, accent, 0.08);
        Color accentLight = dark ? Mix(accentHover, Colors.White, 0.30) : Mix(accent, Colors.White, 0.34);
        Color accentSoftBorder = dark ? Mix(surfaceSolid, accent, 0.42) : Mix(surfaceSolid, accent, 0.26);
        Color accentSoft = dark ? Mix(surfaceSolid, accent, 0.22) : Mix(surfaceSolid, accent, 0.12);
        Color accentWash = dark ? Mix(surfaceSolid, accent, 0.10) : Mix(surfaceSolid, accent, 0.055);
        Color bg0 = Mix(bgA, accent, dark ? 0.18 : 0.10);
        Color bg1 = hoverSurface;

        C1 = ink1;
        C2 = accentPressed;
        C3 = accent;
        C4 = accentHover;
        C5 = accentLight;
        C6 = accentSoftBorder;
        C7 = accentSoft;
        C8 = accentWash;
        CBg0 = bg0;
        CBg1 = bg1;

        Gray1 = UiColor.From(ink1);
        Gray2 = UiColor.From(ink2);
        Gray3 = UiColor.From(ink3);
        Gray4 = UiColor.From(disabled);
        Gray5 = UiColor.From(lineStrong);
        Gray6 = UiColor.From(line);
        Gray7 = UiColor.From(surfaceAlt);
        Gray8 = UiColor.From(bgB);

        SurfaceColor = surface;
        SurfaceSolidColor = surfaceSolid;
        CardBorderColor = line;

        SuccessColor = dark ? Color.FromRgb(0x4C, 0xD6, 0x92) : Color.FromRgb(0x15, 0x97, 0x6A);
        SuccessBgColor = Mix(surfaceSolid, SuccessColor, dark ? 0.20 : 0.13);
        DangerColor = dark ? Color.FromRgb(0xFF, 0x7A, 0x7A) : Color.FromRgb(0xC0, 0x30, 0x2A);
        RedDark = DangerColor;
        RedLight = dark ? Color.FromRgb(0xFF, 0x9B, 0x9B) : Color.FromRgb(0xD9, 0x48, 0x3F);
        DangerSoftColor = WithAlpha(DangerColor, dark ? (byte)0x33 : (byte)0x1F);
        RedBack = DangerSoftColor;
        StarColor = dark ? Color.FromRgb(0xFF, 0xCA, 0x6B) : Color.FromRgb(0xE0, 0x94, 0x00);
        TerminalBgColor = dark ? Color.FromRgb(0x08, 0x0C, 0x16) : Color.FromRgb(0x0E, 0x17, 0x26);
        TerminalFgColor = Color.FromRgb(0xD8, 0xE4, 0xF5);
        HalfWhite = dark ? Color.FromArgb(0x20, 255, 255, 255) : Color.FromArgb(0x55, 255, 255, 255);
        SemiTransparentColor = WithAlpha(accentWash, 0x06);
        NavText = Color.FromRgb(0xF2, 0xF6, 0xFF);
        NearWhite = dark ? surfaceSolid : Colors.White;
    }

    // ===== 渐变 =====

    private static LinearGradientBrush Gradient(Point start, Point end, params (Color C, double Pos)[] stops)
    {
        var g = new LinearGradientBrush { StartPoint = start, EndPoint = end };
        foreach (var (c, pos) in stops) g.GradientStops.Add(new GradientStop(c, pos));
        g.Freeze();
        return g;
    }

    private static Brush BuildTopBar(Spec s)
    {
        // 主色栏：深色端 → 主强调色 → 浅色端，统一下压 12% 保证白字对比度
        Color a = Mix(Hx(s.AccentDeep), Colors.Black, 0.10);
        Color b = Mix(Hx(s.Accent), Colors.Black, 0.12);
        Color c = Mix(Hx(s.TopEnd != 0 ? s.TopEnd : s.AccentBright), Colors.Black, 0.12);
        return Gradient(new Point(0, 0), new Point(1, 0), (a, 0), (b, 0.55), (c, 1));
    }

    private static Brush BuildAvatar(Spec s)
    {
        Color a = Mix(Hx(s.AccentBright), Colors.White, 0.10);
        Color b = Hx(s.Accent);
        return Gradient(new Point(0, 0), new Point(1, 1), (a, 0), (b, 1));
    }

    private static Brush BuildPageBg(Spec s, bool dark, bool gradient)
    {
        Color bgA = Hx(dark ? s.DarkBgA : s.LightBgA);
        Color bgB = Hx(dark ? s.DarkBgB : s.LightBgB);
        if (!gradient) return new SolidColorBrush(bgA);
        Color tail = Mix(bgB, Hx(s.Accent), dark ? 0.14 : 0.08);
        return Gradient(new Point(0, 0), new Point(1, 1), (bgA, 0), (bgB, 0.55), (tail, 1));
    }

    // ===== 写入应用资源 =====

    private static void WriteResources()
    {
        var res = Application.Current?.Resources;
        if (res == null) return;

        void ColorBrush(string key, Color c) => res[key] = new SolidColorBrush(c);
        void ColorAndBrush(string prefix, int i, Color c) => res[$"{prefix}{i}"] = c;

        ColorBrush("ColorBrush1", C1); ColorAndBrush("ColorObject", 1, C1);
        ColorBrush("ColorBrush2", C2); ColorAndBrush("ColorObject", 2, C2);
        ColorBrush("ColorBrush3", C3); ColorAndBrush("ColorObject", 3, C3);
        ColorBrush("ColorBrush4", C4); ColorAndBrush("ColorObject", 4, C4);
        ColorBrush("ColorBrush5", C5); ColorAndBrush("ColorObject", 5, C5);
        ColorBrush("ColorBrush6", C6); ColorAndBrush("ColorObject", 6, C6);
        ColorBrush("ColorBrush7", C7); ColorAndBrush("ColorObject", 7, C7);
        ColorBrush("ColorBrush8", C8); ColorAndBrush("ColorObject", 8, C8);
        ColorBrush("ColorBrushBg0", CBg0); res["ColorObjectBg0"] = CBg0;
        ColorBrush("ColorBrushBg1", CBg1); res["ColorObjectBg1"] = CBg1;

        // 中性色阶（浅色模式下是墨色梯度，深色模式下是反相梯度）
        ColorBrush("ColorBrushGray1", Gray1.ToWpf());
        ColorBrush("ColorBrushGray2", Gray2.ToWpf());
        ColorBrush("ColorBrushGray3", Gray3.ToWpf());
        ColorBrush("ColorBrushGray4", Gray4.ToWpf());
        ColorBrush("ColorBrushGray5", Gray5.ToWpf());
        ColorBrush("ColorBrushGray6", Gray6.ToWpf());
        ColorBrush("ColorBrushGray7", Gray7.ToWpf());
        ColorBrush("ColorBrushGray8", Gray8.ToWpf());
        ColorBrush("ColorBrush7Gray", Gray7.ToWpf());

        ColorBrush("ColorBrushSemiTransparent", SemiTransparentColor);
        ColorBrush("ColorBrushHalfWhite", HalfWhite);
        ColorBrush("ColorBrushRedBack", RedBack);
        ColorBrush("ColorBrushRedLight", RedLight);
        ColorBrush("ColorBrushRedDark", RedDark);

        // 语义键（旧界面/样式仍在引用）
        ColorBrush("Accent", C3);
        ColorBrush("AccentDark", C2);
        ColorBrush("AccentLight", C4);
        ColorBrush("TextPrimary", C1);
        ColorBrush("TextSecondary", Gray2.ToWpf());
        ColorBrush("CardBorder", CardBorderColor);
        ColorBrush("LogBg", CBg1);
        ColorBrush("Danger", DangerColor);
        ColorBrush("Success", SuccessColor);

        ColorBrush("ColorBrushCardBorder", CardBorderColor);
        ColorBrush("ColorBrushSurface", SurfaceColor);
        ColorBrush("ColorBrushSurfaceSolid", SurfaceSolidColor);
        ColorBrush("ColorBrushSuccess", SuccessColor);
        ColorBrush("ColorBrushSuccessBg", SuccessBgColor);
        ColorBrush("ColorBrushDanger", DangerColor);
        ColorBrush("ColorBrushDangerSoft", DangerSoftColor);
        ColorBrush("ColorBrushStar", StarColor);
        ColorBrush("ColorBrushTerminalBg", TerminalBgColor);
        ColorBrush("ColorBrushTerminalFg", TerminalFgColor);

        var spec = Specs[Math.Clamp(ThemeNow, 0, Specs.Length - 1)];
        var topBar = BuildTopBar(spec);
        var avatar = BuildAvatar(spec);
        var pageBg = BuildPageBg(spec, IsDark, BackgroundGradient);
        res["ColorBrushTopBar"] = topBar;
        res["ColorBrushAvatar"] = avatar;
        res["ColorBrushPageBg"] = pageBg;
        res["PageBg"] = pageBg;
    }
}
