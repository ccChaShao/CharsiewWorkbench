using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace Workbench.App.Controls;

public sealed class DragGhostAdorner : Adorner
{
    private readonly ImageSource _snapshot;
    private readonly Size _size;
    private readonly Point _grabOffset;
    private Point _position;

    public DragGhostAdorner(UIElement adornedElement, ImageSource snapshot, Size size, Point grabOffset, Point initialPosition)
        : base(adornedElement)
    {
        _snapshot = snapshot;
        _size = size;
        _grabOffset = grabOffset;
        _position = initialPosition;
        IsHitTestVisible = false;
        Opacity = 0.88;
    }

    public void UpdatePosition(Point position)
    {
        _position = position;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        var origin = new Point(_position.X - _grabOffset.X, _position.Y - _grabOffset.Y);
        var rect = new Rect(origin, _size);
        drawingContext.PushTransform(new RotateTransform(-2.5, rect.X + rect.Width / 2, rect.Y + rect.Height / 2));
        drawingContext.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(0x55, 0, 0, 0)), null,
            new Rect(rect.X + 3, rect.Y + 8, rect.Width, rect.Height), 18, 18);
        drawingContext.DrawImage(_snapshot, rect);
        drawingContext.DrawRoundedRectangle(null, new Pen(new SolidColorBrush(Color.FromArgb(0xC0, 0xFF, 0x7A, 0x59)), 1.5), rect, 18, 18);
        drawingContext.Pop();
    }
}
