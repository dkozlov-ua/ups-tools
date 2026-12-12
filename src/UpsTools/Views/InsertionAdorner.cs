using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace UpsTools.Views;

/// <summary>The line that shows where a dragged row (a script, a UPS) will land: above or below the row under the mouse.</summary>
internal sealed class InsertionAdorner : Adorner
{
    private readonly Brush _brush;

    public InsertionAdorner(UIElement row, bool after, Brush brush) : base(row)
    {
        After = after;
        _brush = brush;
        IsHitTestVisible = false;
    }

    public bool After { get; }

    protected override void OnRender(DrawingContext dc)
    {
        var size = AdornedElement.RenderSize;
        var y = After ? size.Height : 0;
        dc.DrawRoundedRectangle(_brush, null, new Rect(0, y - 1.5, size.Width, 3), 1.5, 1.5);
    }
}
