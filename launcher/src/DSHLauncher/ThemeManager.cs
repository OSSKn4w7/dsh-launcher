using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace DSHLauncher;

/// <summary>外观模式：自动跟随系统、浅色、深色。</summary>
public enum AppearanceMode
{
    Auto = 0,
    Light = 1,
    Dark = 2,
}

/// <summary>内置主题风格说明（风格语言取自公开设计体系的通用特征，配色为自有取值）。</summary>
public sealed record ThemeInfo(int Id, string Vendor, string Name, string Hint);

/// <summary>主题的形状语言预览（主题画廊用）。</summary>
public readonly record struct ThemePreview(double CardRadius, double ControlRadius, double PillRadius, double WindowRadius);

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
/// 主题引擎：11 套「设计语言」风格（Apple 液态玻璃 / Microsoft Mica / Google Material You / GitHub Primer …），
/// 每套同时定义配色种子与形状语言（圆角、阴影、边框强度、表面透明度、字体、窗口圆角），
/// 并在「自动 / 浅色 / 深色」三种外观模式下输出对应配色与资源。
/// 资源键名沿用 ColorBrush1..8 等旧键名，保证既有界面绑定不需要改名。
/// </summary>
public static class ThemeManager
{
    private sealed class Spec
    {
        public required string Vendor { get; init; }
        public required string Name { get; init; }
        public required string Hint { get; init; }
        public required uint Accent { get; init; }
        public required uint AccentDeep { get; init; }
        public required uint AccentBright { get; init; }
        public required uint LightBgA { get; init; }
        public required uint LightBgB { get; init; }
        public required uint LightSurface { get; init; }
        public required uint DarkBgA { get; init; }
        public required uint DarkBgB { get; init; }
        public required uint DarkSurface { get; init; }
        public required uint Ink { get; init; }
        public double CardRadius { get; init; } = 12;
        public double ControlRadius { get; init; } = 7;
        public double InputRadius { get; init; } = 6;
        public double PillRadius { get; init; } = 999;
        public double CardPadding { get; init; } = 16;
        public double ShadowBlur { get; init; } = 16;
        public double ShadowOpacity { get; init; } = 0.14;
        public double ShadowDepth { get; init; } = 2;
        public double LightAlpha { get; init; } = 1.0;
        public double DarkAlpha { get; init; } = 1.0;
        public double BorderStrength { get; init; } = 0.10;
        public double WindowRadius { get; init; } = 10;
        public double SectionSize { get; init; } = 15;
        public uint TopEnd { get; init; }
        public string Font { get; init; } = "Segoe UI Variable Text, Segoe UI, Microsoft YaHei UI";
    }

    // 风格语言参考公开设计体系的通用特征（圆角尺度 / 材质 / 层次 / 字体取向），配色数值均为自有取值。
    private static readonly Spec[] Specs =
    {
        new()
        {
            Vendor = "Apple", Name = "液态玻璃", Hint = "iOS · macOS：胶囊控件、磨砂表面、柔和阴影",
            Accent = 0x2F7DE1, AccentDeep = 0x1F5CB8, AccentBright = 0x6BA5F2,
            LightBgA = 0xE6EFFC, LightBgB = 0xF3EDFB, LightSurface = 0xFFFFFF,
            DarkBgA = 0x0D111C, DarkBgB = 0x1A1B2E, DarkSurface = 0x1E2233, Ink = 0x13203A,
            CardRadius = 22, ControlRadius = 16, InputRadius = 14, PillRadius = 999, CardPadding = 20,
            ShadowBlur = 26, ShadowOpacity = 0.16, ShadowDepth = 2, LightAlpha = 0.62, DarkAlpha = 0.58,
            BorderStrength = 0.10, WindowRadius = 14, SectionSize = 15.5,
            Font = "Segoe UI Variable Display, Segoe UI, Microsoft YaHei UI",
        },
        new()
        {
            Vendor = "Microsoft", Name = "Mica 云母", Hint = "Windows 11：8px 圆角、云母灰背景、细描边",
            Accent = 0x2A6CB8, AccentDeep = 0x1B4F91, AccentBright = 0x5C97DB,
            LightBgA = 0xF2F1EF, LightBgB = 0xEAF0F7, LightSurface = 0xFFFFFF,
            DarkBgA = 0x1B1B1B, DarkBgB = 0x1A212B, DarkSurface = 0x2A2A2A, Ink = 0x1A1A1A,
            CardRadius = 8, ControlRadius = 4, InputRadius = 4, PillRadius = 4, CardPadding = 16,
            ShadowBlur = 14, ShadowOpacity = 0.10, ShadowDepth = 1, LightAlpha = 0.96, DarkAlpha = 0.94,
            BorderStrength = 0.09, WindowRadius = 8, SectionSize = 14.5,
            Font = "Segoe UI Variable Text, Segoe UI, Microsoft YaHei UI",
        },
        new()
        {
            Vendor = "Google", Name = "Material You", Hint = "Android：大圆角、色调表面、无边框、胶囊按钮",
            Accent = 0x4F5FCB, AccentDeep = 0x3847A3, AccentBright = 0x7C8CE8,
            LightBgA = 0xF7F2FB, LightBgB = 0xEDF3FF, LightSurface = 0xFEF9FF,
            DarkBgA = 0x121217, DarkBgB = 0x161822, DarkSurface = 0x1D1E27, Ink = 0x1C1B1F,
            CardRadius = 26, ControlRadius = 20, InputRadius = 12, PillRadius = 999, CardPadding = 20,
            ShadowBlur = 16, ShadowOpacity = 0.14, ShadowDepth = 2, LightAlpha = 1.0, DarkAlpha = 1.0,
            BorderStrength = 0.0, WindowRadius = 20, SectionSize = 14.5,
            Font = "Roboto, Microsoft YaHei UI",
        },
        new()
        {
            Vendor = "GitHub", Name = "Primer", Hint = "GitHub：6px 圆角、扁平、1px 实线边框、无阴影",
            Accent = 0x2368C4, AccentDeep = 0x17509E, AccentBright = 0x4E8AD9,
            LightBgA = 0xF6F8FA, LightBgB = 0xF1F4F8, LightSurface = 0xFFFFFF,
            DarkBgA = 0x0D1117, DarkBgB = 0x0F141C, DarkSurface = 0x161B22, Ink = 0x1F2328,
            CardRadius = 6, ControlRadius = 6, InputRadius = 6, PillRadius = 6, CardPadding = 16,
            ShadowBlur = 0, ShadowOpacity = 0, ShadowDepth = 0, LightAlpha = 1.0, DarkAlpha = 1.0,
            BorderStrength = 0.14, WindowRadius = 6, SectionSize = 14,
            Font = "Segoe UI, Microsoft YaHei UI",
        },
        new()
        {
            Vendor = "Discord", Name = "Blurple 紫", Hint = "聊天客户端质感：16px 卡片、高饱和紫强调色",
            Accent = 0x5661D9, AccentDeep = 0x3F49B8, AccentBright = 0x7A84F2,
            LightBgA = 0xF4F5FA, LightBgB = 0xECEEF7, LightSurface = 0xFFFFFF,
            DarkBgA = 0x1E1F22, DarkBgB = 0x26282E, DarkSurface = 0x2B2D31, Ink = 0x202128,
            CardRadius = 16, ControlRadius = 10, InputRadius = 8, PillRadius = 999, CardPadding = 18,
            ShadowBlur = 18, ShadowOpacity = 0.24, ShadowDepth = 3, LightAlpha = 1.0, DarkAlpha = 1.0,
            BorderStrength = 0.08, WindowRadius = 12, SectionSize = 15,
            Font = "Segoe UI Variable Text, Segoe UI, Microsoft YaHei UI",
        },
        new()
        {
            Vendor = "Notion", Name = "纸白极简", Hint = "极简白：4px 小圆角、无阴影、细线分隔",
            Accent = 0x35322D, AccentDeep = 0x26241F, AccentBright = 0x55514A,
            LightBgA = 0xFFFFFF, LightBgB = 0xFAF9F7, LightSurface = 0xFFFFFF,
            DarkBgA = 0x191919, DarkBgB = 0x1D1D1D, DarkSurface = 0x222222, Ink = 0x2E2D2A,
            CardRadius = 4, ControlRadius = 4, InputRadius = 4, PillRadius = 4, CardPadding = 16,
            ShadowBlur = 0, ShadowOpacity = 0, ShadowDepth = 0, LightAlpha = 1.0, DarkAlpha = 1.0,
            BorderStrength = 0.10, WindowRadius = 6, SectionSize = 14,
            Font = "Segoe UI Variable Text, Segoe UI, Microsoft YaHei UI",
        },
        new()
        {
            Vendor = "Linear", Name = "Linear 靛蓝", Hint = "深色优先：10px 圆角、微光阴影、靛蓝强调",
            Accent = 0x6C79E8, AccentDeep = 0x505DCB, AccentBright = 0x939DF5,
            LightBgA = 0xF7F8FB, LightBgB = 0xEEF1F8, LightSurface = 0xFFFFFF,
            DarkBgA = 0x0D0E13, DarkBgB = 0x12131B, DarkSurface = 0x16171F, Ink = 0x1A1C26,
            CardRadius = 10, ControlRadius = 7, InputRadius = 7, PillRadius = 999, CardPadding = 16,
            ShadowBlur = 22, ShadowOpacity = 0.28, ShadowDepth = 4, LightAlpha = 0.98, DarkAlpha = 0.96,
            BorderStrength = 0.09, WindowRadius = 10, SectionSize = 14.5,
            Font = "Inter, Segoe UI Variable Text, Segoe UI, Microsoft YaHei UI",
        },
        new()
        {
            Vendor = "Vercel", Name = "Geist 黑白", Hint = "单色极简：黑底白字、8px 圆角、胶囊按钮",
            Accent = 0x2D2D2D, AccentDeep = 0x1A1A1A, AccentBright = 0x4F4F4F,
            LightBgA = 0xFAFAFA, LightBgB = 0xF2F2F2, LightSurface = 0xFFFFFF,
            DarkBgA = 0x090909, DarkBgB = 0x0D0D0D, DarkSurface = 0x111111, Ink = 0x101010,
            CardRadius = 8, ControlRadius = 6, InputRadius = 6, PillRadius = 999, CardPadding = 16,
            ShadowBlur = 20, ShadowOpacity = 0.10, ShadowDepth = 1, LightAlpha = 1.0, DarkAlpha = 1.0,
            BorderStrength = 0.10, WindowRadius = 10, SectionSize = 14.5,
            Font = "Inter, Segoe UI, Microsoft YaHei UI",
        },
        new()
        {
            Vendor = "Spotify", Name = "黑胶绿", Hint = "黑底荧光绿：胶囊按钮、深色优先",
            Accent = 0x178F4F, AccentDeep = 0x0F6E3C, AccentBright = 0x3CB873,
            LightBgA = 0xF7F8F7, LightBgB = 0xEEF2EF, LightSurface = 0xFFFFFF,
            DarkBgA = 0x0A0A0A, DarkBgB = 0x101010, DarkSurface = 0x181818, Ink = 0x121212,
            CardRadius = 12, ControlRadius = 999, InputRadius = 8, PillRadius = 999, CardPadding = 18,
            ShadowBlur = 18, ShadowOpacity = 0.28, ShadowDepth = 2, LightAlpha = 1.0, DarkAlpha = 1.0,
            BorderStrength = 0.08, WindowRadius = 10, SectionSize = 15,
            Font = "Segoe UI Variable Display, Segoe UI, Microsoft YaHei UI",
        },
        new()
        {
            Vendor = "Raycast", Name = "Raycast 磨砂", Hint = "深色磨砂面板、红橙强调色、大圆角、强阴影",
            Accent = 0xD9483D, AccentDeep = 0xB3352C, AccentBright = 0xF2796E,
            LightBgA = 0xF8F3F3, LightBgB = 0xF1EFF7, LightSurface = 0xFFFFFF,
            DarkBgA = 0x1A0F12, DarkBgB = 0x150E1B, DarkSurface = 0x241A20, Ink = 0x2A1F22,
            CardRadius = 14, ControlRadius = 12, InputRadius = 10, PillRadius = 999, CardPadding = 18,
            ShadowBlur = 28, ShadowOpacity = 0.32, ShadowDepth = 5, LightAlpha = 0.74, DarkAlpha = 0.68,
            BorderStrength = 0.11, WindowRadius = 16, SectionSize = 15,
            Font = "Inter, Segoe UI Variable Text, Segoe UI, Microsoft YaHei UI",
        },
        new()
        {
            Vendor = "Microsoft", Name = "经典窗口", Hint = "Win32 经典：直角、灰色面板、深蓝标题栏",
            Accent = 0x0A4A9E, AccentDeep = 0x083A7C, AccentBright = 0x3F78C4,
            LightBgA = 0xC0C0C0, LightBgB = 0xC8C8C8, LightSurface = 0xC0C0C0,
            DarkBgA = 0x2B2B2B, DarkBgB = 0x303030, DarkSurface = 0x383838, Ink = 0x111111,
            CardRadius = 0, ControlRadius = 0, InputRadius = 0, PillRadius = 0, CardPadding = 12,
            ShadowBlur = 0, ShadowOpacity = 0, ShadowDepth = 0, LightAlpha = 1.0, DarkAlpha = 1.0,
            BorderStrength = 0.42, WindowRadius = 0, SectionSize = 14,
            Font = "Tahoma, Segoe UI, Microsoft YaHei UI",
            TopEnd = 0x1084D0,
        },
    };

    public static readonly IReadOnlyList<ThemeInfo> Themes =
        Specs.Select((s, i) => new ThemeInfo(i, s.Vendor, s.Name, s.Hint)).ToList();

    public static int ThemeNow { get; private set; } = -1;
    public static AppearanceMode Appearance { get; private set; } = AppearanceMode.Auto;
    public static bool BackgroundGradient { get; private set; } = true;
    /// <summary>当前实际生效的外观是否为深色（自动模式下取系统值）。</summary>
    public static bool IsDark { get; private set; }

    /// <summary>放在强调色底上的文字颜色（强调色偏亮时改用深色文字）。</summary>
    public static Color OnAccentColor { get; private set; } = Colors.White;
    public static bool SystemDark { get; private set; }
    public static double WindowRadius { get; private set; } = 10;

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

    /// <summary>主题色带（风格画廊预览用）：亮端 → 深端。</summary>
    public static (Color Start, Color End) Swatch(int id)
    {
        var s = Specs[Math.Clamp(id, 0, Specs.Length - 1)];
        return (Hx(s.AccentBright), Hx(s.AccentDeep));
    }

    /// <summary>主题的形状语言（风格画廊预览用）。</summary>
    public static ThemePreview Preview(int id)
    {
        var s = Specs[Math.Clamp(id, 0, Specs.Length - 1)];
        return new ThemePreview(s.CardRadius, s.ControlRadius, s.PillRadius, s.WindowRadius);
    }

    public static string AppearanceName() => IsDark ? "深色" : "浅色";

    private static double Luminance(Color c)
    {
        static double Lin(byte v) { var x = v / 255.0; return x <= 0.03928 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4); }
        return 0.2126 * Lin(c.R) + 0.7152 * Lin(c.G) + 0.0722 * Lin(c.B);
    }

    private static double Contrast(Color a, Color b)
    {
        var la = Luminance(a) + 0.05;
        var lb = Luminance(b) + 0.05;
        return la > lb ? la / lb : lb / la;
    }

    private static void Build(Spec s, bool dark)
    {
        Color bgA = Hx(dark ? s.DarkBgA : s.LightBgA);
        Color bgB = Hx(dark ? s.DarkBgB : s.LightBgB);
        Color surfaceSolid = Hx(dark ? s.DarkSurface : s.LightSurface);
        Color surface = dark ? WithAlpha(surfaceSolid, AlphaOf(s.DarkAlpha)) : WithAlpha(surfaceSolid, AlphaOf(s.LightAlpha));
        Color ink = dark ? Mix(Color.FromRgb(0xF3, 0xF6, 0xFB), Hx(s.Accent), 0.05) : Hx(s.Ink);

        Color accent = dark ? Mix(Hx(s.Accent), Colors.White, 0.14) : Hx(s.Accent);
        Color accentPressed;
        Color accentHover;
        if (dark)
        {
            // 深炭色强调（Notion / Geist / 经典窗口）在深色底上文字对比不足：逐步提亮直到对表面色 ≥ 3.2
            var lift = 0.14;
            while (lift < 0.90 && Contrast(accent, surfaceSolid) < 3.2)
            {
                lift += 0.05;
                accent = Mix(Hx(s.Accent), Colors.White, lift);
            }
            accentPressed = Mix(accent, Colors.Black, 0.16);
            accentHover = Mix(accent, Colors.White, 0.16);
        }
        else
        {
            accentPressed = Hx(s.AccentDeep);
            accentHover = Hx(s.AccentBright);
        }

        Color ink1 = ink;
        Color ink2 = Mix(ink, bgA, dark ? 0.34 : 0.40);
        Color ink3 = Mix(ink, bgA, dark ? 0.52 : 0.58);
        Color disabled = Mix(ink, bgA, 0.72);
        Color line = s.BorderStrength <= 0.001
            ? surfaceSolid
            : (dark ? Mix(surfaceSolid, Colors.White, s.BorderStrength) : Mix(surfaceSolid, ink, s.BorderStrength));
        Color lineStrong = dark ? Mix(surfaceSolid, Colors.White, 0.20) : Mix(surfaceSolid, ink, 0.20);
        Color surfaceAlt = dark ? Mix(surfaceSolid, Colors.White, 0.05) : Mix(surfaceSolid, bgA, 0.55);
        Color hoverSurface = dark ? Mix(surfaceSolid, accent, 0.16) : Mix(surfaceSolid, accent, 0.08);
        Color accentLight = dark ? Mix(accentHover, Colors.White, 0.30) : Mix(accent, Colors.White, 0.34);
        Color accentSoftBorder = dark ? Mix(surfaceSolid, accent, 0.42) : Mix(surfaceSolid, accent, 0.26);
        Color accentSoft = dark ? Mix(surfaceSolid, accent, 0.22) : Mix(surfaceSolid, accent, 0.12);
        Color accentWash = dark ? Mix(surfaceSolid, accent, 0.10) : Mix(surfaceSolid, accent, 0.055);
        Color bg0 = Mix(bgA, accent, dark ? 0.18 : 0.10);
        Color bg1 = hoverSurface;

        OnAccentColor = Contrast(Colors.White, accent) >= 2.6 ? Colors.White : Color.FromRgb(0x10, 0x12, 0x18);
        C1 = ink1; C2 = accentPressed; C3 = accent; C4 = accentHover;
        C5 = accentLight; C6 = accentSoftBorder; C7 = accentSoft; C8 = accentWash;
        CBg0 = bg0; CBg1 = bg1;

        Gray1 = UiColor.From(ink1); Gray2 = UiColor.From(ink2); Gray3 = UiColor.From(ink3);
        Gray4 = UiColor.From(disabled); Gray5 = UiColor.From(lineStrong); Gray6 = UiColor.From(line);
        Gray7 = UiColor.From(surfaceAlt); Gray8 = UiColor.From(bgB);

        SurfaceColor = surface;
        SurfaceSolidColor = surfaceSolid;
        CardBorderColor = line;
        WindowRadius = s.WindowRadius;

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
        res["ColorBrushTopBar"] = BuildTopBar(spec);
        res["ColorBrushAvatar"] = BuildAvatar(spec);
        var pageBg = BuildPageBg(spec, IsDark, BackgroundGradient);
        res["ColorBrushPageBg"] = pageBg;
        res["PageBg"] = pageBg;

        // ===== 形状语言（风格主题的关键：圆角 / 阴影 / 边框 / 字体） =====
        res["UiCornerCard"] = new CornerRadius(spec.CardRadius);
        res["UiCornerControl"] = new CornerRadius(spec.ControlRadius);
        res["UiCornerInput"] = new CornerRadius(spec.InputRadius);
        res["UiCornerPill"] = new CornerRadius(spec.PillRadius);
        res["UiCornerWindow"] = new CornerRadius(spec.WindowRadius);
        res["UiCardPadding"] = new Thickness(spec.CardPadding);
        res["UiSectionTitleSize"] = spec.SectionSize;

        var shadow = new DropShadowEffect
        {
            BlurRadius = spec.ShadowBlur,
            ShadowDepth = spec.ShadowDepth,
            Direction = 270,
            Opacity = Math.Clamp(spec.ShadowOpacity, 0, 1),
            Color = IsDark ? Colors.Black : Hx(spec.DarkBgA),
            RenderingBias = RenderingBias.Performance,
        };
        if (spec.ShadowBlur <= 0 || spec.ShadowOpacity <= 0)
        {
            shadow.BlurRadius = 0;
            shadow.Opacity = 0;
            shadow.ShadowDepth = 0;
        }
        shadow.Freeze();
        res["UiCardShadow"] = shadow;

        // 字体：个别风格（Material 用 Roboto、Linear 用 Inter）按可用的回退链切换
        res["AppFont"] = new FontFamily(spec.Font);
    }
}
