using System.Windows;
using System.Windows.Media;

namespace DSHLauncher;

public sealed record PclTheme(int Id, string Name);

public readonly record struct PclColor(double R, double G, double B)
{
    public static PclColor operator *(PclColor c, double k) => new(c.R * k, c.G * k, c.B * k);
    public static PclColor operator +(PclColor a, PclColor b) => new(a.R + b.R, a.G + b.G, a.B + b.B);

    public static PclColor Lerp(PclColor a, PclColor b, double t) => a * (1.0 - t) + b * t;

    public Color ToWpf(byte alpha = 255) => Color.FromArgb(alpha, Clamp(R), Clamp(G), Clamp(B));

    private static byte Clamp(double d)
    {
        if (d < 0) d = 0;
        if (d > 255) d = 255;
        return (byte)Math.Round(d);
    }
}

/// <summary>
/// PCL2 主题引擎移植：ModSecret.ThemeRefresh / ThemeRefreshMain / ModBase.MyColor。
/// 颜色算法与主题参数逐项对齐（HSL2 的非线性明度修正也照搬），写入 Application.Resources：
/// ColorBrush1..8 / ColorBrushBg0 / ColorBrushBg1 / ColorObject1..8 / ColorObjectBg0-1。
/// </summary>
public static class ThemeManager
{
    public static readonly IReadOnlyList<PclTheme> Themes = new PclTheme[]
    {
        new(0, "龙猫蓝"), new(1, "甜柠青"), new(2, "小草绿"), new(3, "菠萝黄"), new(4, "橡木棕"),
        new(5, "玄素黑"), new(6, "铁杆粉"), new(7, "神秘紫"), new(8, "秋仪金"), new(9, "活跃橙"),
        new(10, "跳票红"), new(11, "极客蓝"), new(12, "滑稽彩"), new(13, "欧皇彩"), new(14, "自定义"),
    };

    public static int ThemeNow { get; private set; } = -1;
    public static int ColorHue { get; private set; } = 210;
    public static int ColorSat { get; private set; } = 85;
    public static int ColorLightAdjust { get; private set; }
    public static int[] ColorHueTopbarDelta { get; private set; } = new int[3];
    public static bool BackgroundColorful { get; private set; } = true;

    // 自定义主题（PCL 设置键 UiLauncherHue / UiLauncherSat / UiLauncherLight / UiLauncherDelta）
    public static int CustomHue { get; set; } = 210;
    public static int CustomSat { get; set; } = 85;
    public static int CustomLight { get; set; } = 20;
    public static int CustomDelta { get; set; } = 90;

    public static PclColor Color1 { get; private set; }
    public static PclColor Color2 { get; private set; }
    public static PclColor Color3 { get; private set; }
    public static PclColor Color4 { get; private set; }
    public static PclColor Color5 { get; private set; }
    public static PclColor Color6 { get; private set; }
    public static PclColor Color7 { get; private set; }
    public static PclColor Color8 { get; private set; }
    public static PclColor ColorBg0 { get; private set; }
    public static PclColor ColorBg1 { get; private set; }

    public static readonly PclColor Gray1 = new(64, 64, 64);
    public static readonly PclColor Gray2 = new(115, 115, 115);
    public static readonly PclColor Gray3 = new(140, 140, 140);
    public static readonly PclColor Gray4 = new(166, 166, 166);
    public static readonly PclColor Gray5 = new(204, 204, 204);
    public static readonly PclColor Gray6 = new(235, 235, 235);
    public static readonly PclColor Gray7 = new(240, 240, 240);
    public static readonly PclColor Gray8 = new(245, 245, 245);

    // PclAnim 用的 WPF 颜色快照（每次主题应用后刷新）
    public static Color C1 => Color1.ToWpf();
    public static Color C2 => Color2.ToWpf();
    public static Color C3 => Color3.ToWpf();
    public static Color C4 => Color4.ToWpf();
    public static Color C5 => Color5.ToWpf();
    public static Color C6 => Color6.ToWpf();
    public static Color C7 => Color7.ToWpf();
    public static Color C8 => Color8.ToWpf();

    public static readonly Color HalfWhite = Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF);
    public static readonly Color RedBack = Color.FromArgb(0x80, 0xFB, 0xDD, 0xDD);
    public static readonly Color RedLight = Color.FromRgb(0xFF, 0x4C, 0x4C);
    public static readonly Color RedDark = Color.FromRgb(0xCE, 0x21, 0x11);
    public static readonly Color NavText = Color.FromRgb(0xEA, 0xF2, 0xFF);
    public static readonly Color White = Colors.White;
    /// <summary>PCL 导航/列表选中态的"近白"填充（与 DSH 原 #FEFEFE 一致）。</summary>
    public static readonly Color NearWhite = Color.FromRgb(0xFE, 0xFE, 0xFE);

    /// <summary>每次主题重算并写入资源后触发（PclAnim 订阅以刷新已渲染的按钮/单选颜色）。</summary>
    public static event Action? ThemeApplied;

    private static bool _colorfulLoaded;
    private static int _colorHueDelta = 1;
    private static readonly int[] Zero = { 0, 0, 0 };

    /// <summary>
    /// 对应 PCL 的 ModSecret.ThemeRefresh(NewTheme)：newTheme &lt; 0 表示"按当前主题重算"。
    /// 同名主题重复应用会提前返回（与 PCL 一致，滑稽彩除外——需要重算时显式传 -1）。
    /// </summary>
    public static bool Apply(int newTheme = -1, bool backgroundColorful = true, bool force = false)
    {
        if (!force && ThemeNow == newTheme && newTheme >= 0 && newTheme != 12 && newTheme != 14 && BackgroundColorful == backgroundColorful) return false;
        if (newTheme >= 0) ThemeNow = newTheme;
        BackgroundColorful = backgroundColorful;

        switch (ThemeNow)
        {
            case 10: ColorHue = 5; ColorSat = 70; ColorLightAdjust = -5; ColorHueTopbarDelta = Zero; break;
            case 9: ColorHue = 25; ColorSat = 75; ColorLightAdjust = 5; ColorHueTopbarDelta = Zero; break;
            case 4: ColorHue = 35; ColorSat = 30; ColorLightAdjust = 0; ColorHueTopbarDelta = Zero; break;
            case 8: ColorHue = 50; ColorSat = 65; ColorLightAdjust = 10; ColorHueTopbarDelta = Zero; break;
            case 3: ColorHue = 75; ColorSat = 50; ColorLightAdjust = 0; ColorHueTopbarDelta = Zero; break;
            case 2: ColorHue = 130; ColorSat = 40; ColorLightAdjust = 0; ColorHueTopbarDelta = new[] { 5, -5, 5 }; break;
            case 42: ColorHue = 225; ColorSat = 60; ColorLightAdjust = -15; ColorHueTopbarDelta = Zero; break;
            case 1: ColorHue = 180; ColorSat = 50; ColorLightAdjust = 0; ColorHueTopbarDelta = Zero; break;
            case 0: ColorHue = 210; ColorSat = 85; ColorLightAdjust = 0; ColorHueTopbarDelta = Zero; break;
            case 5: ColorHue = 225; ColorSat = 10; ColorLightAdjust = -20; ColorHueTopbarDelta = Zero; break;
            case 11: ColorHue = 230; ColorSat = 60; ColorLightAdjust = -5; ColorHueTopbarDelta = Zero; break;
            case 7: ColorHue = 285; ColorSat = 50; ColorLightAdjust = 0; ColorHueTopbarDelta = Zero; break;
            case 13: ColorHue = 290; ColorSat = 50; ColorLightAdjust = 0; ColorHueTopbarDelta = new[] { -30, 10, 50 }; break;
            case 6: ColorHue = 345; ColorSat = 70; ColorLightAdjust = 15; ColorHueTopbarDelta = Zero; break;
            case 12:
                if (!_colorfulLoaded)
                {
                    _colorfulLoaded = true;
                    ColorHue = Random.Shared.Next(0, 360);
                    _colorHueDelta = (Random.Shared.Next(0, 2) * 2 - 1) * 4;
                }
                ColorHue = ((ColorHue + _colorHueDelta) % 360 + 360) % 360;
                ColorSat = 45;
                ColorLightAdjust = 0;
                ColorHueTopbarDelta = Zero;
                break;
            case 14:
                ColorHue = CustomHue;
                ColorSat = CustomSat;
                ColorLightAdjust = CustomLight - 20;
                {
                    // PCL：UiLauncherDelta 是"顶栏色相偏移"，90 为中性 → 单值 d 摊成 [-d, 0, d]
                    var d = CustomDelta - 90;
                    ColorHueTopbarDelta = new[] { -d, 0, d };
                }
                break;
            default:
                ColorHue = 210; ColorSat = 85; ColorLightAdjust = 0; ColorHueTopbarDelta = Zero; break;
        }

        Color1 = FromHsl2(ColorHue, ColorSat * 0.2, 25.0 + ColorLightAdjust * 0.3);
        Color2 = FromHsl2(ColorHue, ColorSat, 45 + ColorLightAdjust);
        Color3 = FromHsl2(ColorHue, ColorSat, 55 + ColorLightAdjust);
        Color4 = FromHsl2(ColorHue, ColorSat, 65 + ColorLightAdjust);
        Color5 = FromHsl2(ColorHue, ColorSat, 80.0 + ColorLightAdjust * 0.4);
        Color6 = FromHsl2(ColorHue, ColorSat, 91.0 + ColorLightAdjust * 0.1);
        Color7 = FromHsl2(ColorHue, ColorSat, 95.0);
        Color8 = FromHsl2(ColorHue, ColorSat, 97.0);
        ColorBg0 = Color4 * 0.4 + Color5 * 0.4 + Gray4 * 0.2;
        ColorBg1 = Color7; // 资源里按 190 透明度写入（PCL：new MyColor(190, Color7)）

        WriteResources();
        ThemeApplied?.Invoke();
        return true;
    }

    private static SolidColorBrush B(PclColor c, byte alpha = 255) => new(c.ToWpf(alpha));

    private static void WriteResources()
    {
        var res = Application.Current?.Resources;
        if (res == null) return;

        res["ColorBrush1"] = B(Color1);
        res["ColorBrush2"] = B(Color2);
        res["ColorBrush3"] = B(Color3);
        res["ColorBrush4"] = B(Color4);
        res["ColorBrush5"] = B(Color5);
        res["ColorBrush6"] = B(Color6);
        res["ColorBrush7"] = B(Color7);
        res["ColorBrush8"] = B(Color8);
        res["ColorBrushBg0"] = B(ColorBg0);
        res["ColorBrushBg1"] = B(ColorBg1, 190);
        res["ColorObject1"] = Color1.ToWpf();
        res["ColorObject2"] = Color2.ToWpf();
        res["ColorObject3"] = Color3.ToWpf();
        res["ColorObject4"] = Color4.ToWpf();
        res["ColorObject5"] = Color5.ToWpf();
        res["ColorObject6"] = Color6.ToWpf();
        res["ColorObject7"] = Color7.ToWpf();
        res["ColorObject8"] = Color8.ToWpf();
        res["ColorObjectBg0"] = ColorBg0.ToWpf();
        res["ColorObjectBg1"] = ColorBg1.ToWpf(190);

        // PCL 常量灰度（灰度不随主题变化，重写一遍保证键始终存在）
        res["ColorBrushGray1"] = B(Gray1);
        res["ColorBrushGray2"] = B(Gray2);
        res["ColorBrushGray3"] = B(Gray3);
        res["ColorBrushGray4"] = B(Gray4);
        res["ColorBrushGray5"] = B(Gray5);
        res["ColorBrushGray6"] = B(Gray6);
        res["ColorBrushGray7"] = B(Gray7);
        res["ColorBrush7Gray"] = B(Gray7);
        res["ColorBrushGray8"] = B(Gray8);
        res["ColorBrushSemiTransparent"] = B(Color8, 1);
        res["ColorBrushHalfWhite"] = new SolidColorBrush(HalfWhite);

        // DSH 兼容键（旧代码/样式仍在用）
        res["Accent"] = B(Color3);
        res["AccentDark"] = B(Color2);
        res["AccentLight"] = B(Color4);
        res["TextPrimary"] = B(Color1);
        res["TextSecondary"] = B(Gray2);
        res["CardBorder"] = B(PclColor.Lerp(Color6, Gray6, 0.5));
        res["Danger"] = B(new PclColor(0xCE, 0x21, 0x11));
        res["LogBg"] = B(ColorBg1, 190);

        // DSH 派生键（把原先散落的硬编码色收拢成主题派生色）
        res["ColorBrushCardBorder"] = B(PclColor.Lerp(Color6, Gray6, 0.5));
        res["ColorBrushTopBar"] = BuildTopBar();
        res["ColorBrushAvatar"] = BuildAvatar();
        var pageBg = BuildPageBg();
        res["ColorBrushPageBg"] = pageBg;
        res["PageBg"] = pageBg;
    }

    private static Brush BuildTopBar()
    {
        var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        if (ThemeNow == 5)
        {
            g.GradientStops.Add(new GradientStop(FromHsl2(ColorHue, ColorSat, 25.0).ToWpf(), 0));
            g.GradientStops.Add(new GradientStop(FromHsl2(ColorHue, ColorSat, 15.0).ToWpf(), 0.5));
            g.GradientStops.Add(new GradientStop(FromHsl2(ColorHue, ColorSat, 25.0).ToWpf(), 1));
        }
        else if (ThemeNow != 12)
        {
            var a = ColorHueTopbarDelta;
            g.GradientStops.Add(new GradientStop(FromHsl2(ColorHue + a[0], ColorSat, 48 + ColorLightAdjust).ToWpf(), 0));
            g.GradientStops.Add(new GradientStop(FromHsl2(ColorHue + a[1], ColorSat, 54 + ColorLightAdjust).ToWpf(), 0.5));
            g.GradientStops.Add(new GradientStop(FromHsl2(ColorHue + a[2], ColorSat, 48 + ColorLightAdjust).ToWpf(), 1));
        }
        else
        {
            g.GradientStops.Add(new GradientStop(FromHsl2(ColorHue - 21, ColorSat, 53 + ColorLightAdjust).ToWpf(), 0));
            g.GradientStops.Add(new GradientStop(FromHsl2(ColorHue - 7, ColorSat, 47 + ColorLightAdjust).ToWpf(), 0.33));
            g.GradientStops.Add(new GradientStop(FromHsl2(ColorHue + 7, ColorSat, 47 + ColorLightAdjust).ToWpf(), 0.67));
            g.GradientStops.Add(new GradientStop(FromHsl2(ColorHue + 21, ColorSat, 53 + ColorLightAdjust).ToWpf(), 1));
        }
        g.Freeze();
        return g;
    }

    private static Brush BuildAvatar()
    {
        var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        g.GradientStops.Add(new GradientStop(Color4.ToWpf(), 0));
        g.GradientStops.Add(new GradientStop(Color3.ToWpf(), 1));
        g.Freeze();
        return g;
    }

    private static Brush BuildPageBg()
    {
        if (!BackgroundColorful) return B(Gray8);
        var g = new LinearGradientBrush { StartPoint = new Point(0.9, 0.0), EndPoint = new Point(0.1, 1.0) };
        g.GradientStops.Add(new GradientStop(FromHsl2(ColorHue - 15, ColorSat * 0.8, 91.0).ToWpf(), -0.1));
        g.GradientStops.Add(new GradientStop(FromHsl2(ColorHue, ColorSat * 0.8, 91.0).ToWpf(), 0.4));
        g.GradientStops.Add(new GradientStop(FromHsl2(ColorHue + 15, ColorSat * 0.8, 91.0).ToWpf(), 1.1));
        g.Freeze();
        return g;
    }

    // ===== ModBase.MyColor.FromHSL2 / FromHSL / Hue 逐行移植 =====

    public static PclColor FromHsl2(double sH, double sS, double sL)
    {
        if (sS == 0.0)
        {
            var v = sL * 2.55;
            return new PclColor(v, v, v);
        }
        sH = (sH + 3600000.0) % 360.0;
        double[] a = { 0.1, -0.06, -0.3, -0.19, -0.15, -0.24, -0.32, -0.09, 0.18, 0.05, -0.12, -0.02, 0.1, -0.06 };
        var num = sH / 30.0;
        var i = (int)Math.Floor(num);
        num = 50.0 - ((1.0 - num + i) * a[i] + (num - i) * a[i + 1]) * sS;
        sL = (sL < num ? sL / num : 1.0 + (sL - num) / (100.0 - num)) * 50.0;
        return FromHsl(sH, sS, sL);
    }

    public static PclColor FromHsl(double sH, double sS, double sL)
    {
        if (sS == 0.0)
        {
            var v = sL * 2.55;
            return new PclColor(v, v, v);
        }
        var num = sH / 360.0;
        var num2 = sS / 100.0;
        var num3 = sL / 100.0;
        num2 = num3 < 0.5 ? num2 * num3 + num3 : num2 * (1.0 - num3) + num3;
        num3 = 2.0 * num3 - num2;
        return new PclColor(
            255.0 * Hue(num3, num2, num + 1.0 / 3.0),
            255.0 * Hue(num3, num2, num),
            255.0 * Hue(num3, num2, num - 1.0 / 3.0));
    }

    private static double Hue(double v1, double v2, double vH)
    {
        if (vH < 0.0) vH += 1.0;
        if (vH > 1.0) vH -= 1.0;
        if (vH < 0.16667) return v1 + (v2 - v1) * 6.0 * vH;
        if (vH < 0.5) return v2;
        if (vH < 0.66667) return v1 + (v2 - v1) * (4.0 - vH * 6.0);
        return v1;
    }
}
