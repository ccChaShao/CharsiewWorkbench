using System.Windows.Media;

namespace Workbench.App.Services;

public sealed record NotePalette(string Name, Color Background, Color BackgroundLight, Color Ink, Color InkSoft, Color Accent);

public static class NotePalettes
{
    public static readonly IReadOnlyList<NotePalette> Items = new[]
    {
        new NotePalette("奶油", Color.FromRgb(0xFF, 0xF0, 0xC2), Color.FromRgb(0xFF, 0xF8, 0xDF), Color.FromRgb(0x3A, 0x2D, 0x16), Color.FromRgb(0x78, 0x65, 0x43), Color.FromRgb(0xD6, 0x93, 0x22)),
        new NotePalette("蜜桃", Color.FromRgb(0xFF, 0xD8, 0xC9), Color.FromRgb(0xFF, 0xE9, 0xE0), Color.FromRgb(0x43, 0x26, 0x1F), Color.FromRgb(0x86, 0x59, 0x4D), Color.FromRgb(0xEB, 0x74, 0x52)),
        new NotePalette("薄荷", Color.FromRgb(0xCD, 0xEF, 0xE1), Color.FromRgb(0xE4, 0xF8, 0xF0), Color.FromRgb(0x18, 0x3D, 0x33), Color.FromRgb(0x4D, 0x73, 0x68), Color.FromRgb(0x2F, 0xA8, 0x86)),
        new NotePalette("晴空", Color.FromRgb(0xD3, 0xE5, 0xFF), Color.FromRgb(0xE8, 0xF2, 0xFF), Color.FromRgb(0x1E, 0x33, 0x50), Color.FromRgb(0x55, 0x6C, 0x89), Color.FromRgb(0x4A, 0x8C, 0xE8)),
        new NotePalette("丁香", Color.FromRgb(0xE4, 0xD9, 0xFF), Color.FromRgb(0xF1, 0xEC, 0xFF), Color.FromRgb(0x30, 0x23, 0x4F), Color.FromRgb(0x6A, 0x5C, 0x88), Color.FromRgb(0x8B, 0x6E, 0xE8)),
        new NotePalette("樱粉", Color.FromRgb(0xFF, 0xD6, 0xE3), Color.FromRgb(0xFF, 0xE9, 0xF0), Color.FromRgb(0x4A, 0x22, 0x33), Color.FromRgb(0x89, 0x5B, 0x6D), Color.FromRgb(0xE7, 0x6B, 0x96)),
    };

    private static readonly SolidColorBrush[] BackgroundBrushes = Items.Select(p => Freeze(p.Background)).ToArray();
    private static readonly SolidColorBrush[] AccentBrushes = Items.Select(p => Freeze(p.Accent)).ToArray();
    private static readonly SolidColorBrush[] InkBrushes = Items.Select(p => Freeze(p.Ink)).ToArray();
    private static readonly SolidColorBrush[] InkSoftBrushes = Items.Select(p => Freeze(p.InkSoft)).ToArray();

    public static NotePalette Get(int index) => Items[Math.Clamp(index, 0, Items.Count - 1)];

    public static Brush GetBackgroundBrush(int index) => BackgroundBrushes[Math.Clamp(index, 0, Items.Count - 1)];
    public static Brush GetAccentBrush(int index) => AccentBrushes[Math.Clamp(index, 0, Items.Count - 1)];
    public static Brush GetInkBrush(int index) => InkBrushes[Math.Clamp(index, 0, Items.Count - 1)];
    public static Brush GetInkSoftBrush(int index) => InkSoftBrushes[Math.Clamp(index, 0, Items.Count - 1)];

    public static LinearGradientBrush CreatePaperBrush(int index)
    {
        var palette = Get(index);
        var brush = new LinearGradientBrush
        {
            StartPoint = new System.Windows.Point(0, 0),
            EndPoint = new System.Windows.Point(1, 1),
        };
        brush.GradientStops.Add(new GradientStop(palette.BackgroundLight, 0));
        brush.GradientStops.Add(new GradientStop(palette.Background, 1));
        brush.Freeze();
        return brush;
    }

    private static SolidColorBrush Freeze(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
