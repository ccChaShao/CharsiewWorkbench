using System.Windows;
using System.Windows.Media;

namespace Workbench.App.Services;

public sealed record BackgroundPreset(string Name, string Hint, Color C0, Color C1, Color C2)
{
    public LinearGradientBrush CreateBrush()
    {
        var brush = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(1, 1),
        };
        brush.GradientStops.Add(new GradientStop(C0, 0));
        brush.GradientStops.Add(new GradientStop(C1, 0.52));
        brush.GradientStops.Add(new GradientStop(C2, 1));
        brush.Freeze();
        return brush;
    }
}

public static class BackgroundPresets
{
    public static readonly IReadOnlyList<BackgroundPreset> Items = new[]
    {
        new BackgroundPreset("暮色流光", "紫罗兰与落日珊瑚", Color.FromRgb(0x1A, 0x12, 0x35), Color.FromRgb(0x58, 0x2A, 0x59), Color.FromRgb(0xD2, 0x60, 0x4A)),
        new BackgroundPreset("极光海岸", "深海青与极光绿", Color.FromRgb(0x08, 0x1B, 0x2B), Color.FromRgb(0x0C, 0x58, 0x63), Color.FromRgb(0x48, 0xB8, 0xA4)),
        new BackgroundPreset("暖砂日落", "赤陶棕与琥珀金", Color.FromRgb(0x2A, 0x16, 0x0D), Color.FromRgb(0x88, 0x45, 0x25), Color.FromRgb(0xE8, 0x99, 0x52)),
        new BackgroundPreset("松林晨雾", "墨绿与柔和鼠尾草", Color.FromRgb(0x0B, 0x1E, 0x19), Color.FromRgb(0x22, 0x58, 0x49), Color.FromRgb(0x8A, 0xB6, 0x99)),
        new BackgroundPreset("午夜蓝调", "午夜蓝与冷调钴蓝", Color.FromRgb(0x07, 0x0B, 0x1E), Color.FromRgb(0x1A, 0x29, 0x62), Color.FromRgb(0x4B, 0x63, 0xC8)),
        new BackgroundPreset("樱雾暮粉", "深梅紫与雾粉", Color.FromRgb(0x22, 0x10, 0x1F), Color.FromRgb(0x68, 0x2C, 0x51), Color.FromRgb(0xD0, 0x77, 0x98)),
    };
}
