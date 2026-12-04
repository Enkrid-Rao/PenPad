using System.Globalization;
using System.Windows.Media;

namespace PenPad.UI;

internal static class Theme
{
    /// <summary>
    /// 西文优先用 Segoe UI（Windows 上最接近 SF 的中性无衬线），中文回退到 Noto Sans SC，
    /// 再回退到系统雅黑。不要在窗口里单独写字体，保证所有面板同一套字。
    /// </summary>
    public const string UiFontStack = "Segoe UI Variable Text, Segoe UI, Noto Sans SC, Microsoft YaHei UI";
    public static readonly FontFamily UiFamily = new(UiFontStack);

    public static readonly Color Bg = Color.FromArgb(0xF2, 0x10, 0x10, 0x12);
    public static readonly Color BgSoft = Color.FromArgb(0xE6, 0x16, 0x16, 0x18);
    public static readonly Color Card = Color.FromArgb(0x0F, 0xFF, 0xFF, 0xFF);
    public static readonly Color CardHover = Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF);
    public static readonly Color Border = Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF);
    public static readonly Color Text = Color.FromArgb(0xFF, 0xF5, 0xF5, 0xF7);
    public static readonly Color TextDim = Color.FromArgb(0xFF, 0xA1, 0xA1, 0xA6);
    public static readonly Color TextFaint = Color.FromArgb(0xFF, 0x6E, 0x6E, 0x73);
    public static readonly Color Accent = Color.FromArgb(0xFF, 0x0A, 0x84, 0xFF);
    public static readonly Color AccentSoft = Color.FromArgb(0xFF, 0x5A, 0xC8, 0xFA);
    public static readonly Color Paper = Color.FromArgb(0xFF, 0xF7, 0xF2, 0xE8);
    public static readonly Color PaperCool = Color.FromArgb(0xFF, 0xE9, 0xEF, 0xF8);
    public static readonly Color Selected = Color.FromArgb(0xF7, 0xFF, 0xFF, 0xFF);
    public static readonly Color SelectedText = Color.FromArgb(0xFF, 0x10, 0x13, 0x18);
    public static readonly Color Danger = Color.FromArgb(0xFF, 0xFF, 0x45, 0x3A);

    public static readonly Brush BgBrush = Freeze(new SolidColorBrush(Bg));
    public static readonly Brush BgSoftBrush = Freeze(new SolidColorBrush(BgSoft));
    public static readonly Brush CardBrush = Freeze(new SolidColorBrush(Card));
    public static readonly Brush BorderBrush = Freeze(new SolidColorBrush(Border));
    public static readonly Brush TextBrush = Freeze(new SolidColorBrush(Text));
    public static readonly Brush TextDimBrush = Freeze(new SolidColorBrush(TextDim));
    public static readonly Brush TextFaintBrush = Freeze(new SolidColorBrush(TextFaint));
    public static readonly Brush AccentBrush = Freeze(new SolidColorBrush(Accent));
    public static readonly Brush SelectedBrush = Freeze(new SolidColorBrush(Selected));
    public static readonly Brush SelectedTextBrush = Freeze(new SolidColorBrush(SelectedText));

    /// <summary>选中扇区的“纸面”渐变：暖白到冷白，像一张被灯照到的纸。</summary>
    public static readonly Brush PaperBrush = Freeze(new LinearGradientBrush(
        Color.FromRgb(0xFB, 0xF7, 0xEE), Color.FromRgb(0xE6, 0xED, 0xF9), 90));

    /// <summary>未选中扇区的玻璃底。</summary>
    public static readonly Brush GlassBrush = Freeze(new LinearGradientBrush(
        Color.FromArgb(0x1C, 0xFF, 0xFF, 0xFF), Color.FromArgb(0x08, 0xFF, 0xFF, 0xFF), 90));

    public static readonly Brush GlassHoverBrush = Freeze(new LinearGradientBrush(
        Color.FromArgb(0x2C, 0xFF, 0xFF, 0xFF), Color.FromArgb(0x10, 0xFF, 0xFF, 0xFF), 90));

    public static readonly Typeface Ui = new(UiFamily,
        FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
    public static readonly Typeface UiMedium = new(UiFamily,
        FontStyles.Normal, FontWeights.Medium, FontStretches.Normal);
    public static readonly Typeface UiBold = new(UiFamily,
        FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
    public static readonly FontFamily MonoFamily = new("Cascadia Mono, Consolas");
    public static readonly Typeface Mono = new(MonoFamily,
        FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

    public static Brush Freeze(Brush brush)
    {
        brush.Freeze();
        return brush;
    }

    public static SolidColorBrush Brush(byte a, byte r, byte g, byte b)
        => (SolidColorBrush)Freeze(new SolidColorBrush(Color.FromArgb(a, r, g, b)));

    public static SolidColorBrush Brush(Color c, byte alpha = 255)
        => (SolidColorBrush)Freeze(new SolidColorBrush(Color.FromArgb(alpha, c.R, c.G, c.B)));

    public static Color ParseColor(string? hex, Color fallback)
    {
        if (string.IsNullOrWhiteSpace(hex)) return fallback;
        hex = new string(hex.Where(Uri.IsHexDigit).ToArray());
        if (hex.Length == 6 && uint.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v))
            return Color.FromRgb((byte)(v >> 16), (byte)(v >> 8), (byte)v);
        return fallback;
    }

    public static Color WithAlpha(Color c, byte a) => Color.FromArgb(a, c.R, c.G, c.B);
}
