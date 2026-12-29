namespace VssttMod;

// All input and layout use logical GUI units. Only the renderer deals in texture pixels.
internal sealed class TreeViewport
{
    internal const double CardW = 212, CardH = 76, PitchX = 260, PitchY = 102;
    private const double Margin = 24, Depth = 6;
    private TreeLayout layout = null!;
    private double startX, startY, lastX, lastY;
    private string? pressed;
    private bool moved;
    public bool Holding { get; private set; }
    public double X { get; private set; }
    public double Y { get; private set; }
    public double Width { get; private set; }
    public double Height { get; private set; }
    public double ContentWidth => (layout.Columns - 1) * PitchX + CardW + 2 * Margin + Depth;
    public double ContentHeight => (layout.Rows - 1) * PitchY + CardH + 2 * Margin + Depth;
    public double CanvasWidth => Math.Max(Width, ContentWidth);
    public double CanvasHeight => Math.Max(Height, ContentHeight);

    public void SetLayout(TreeLayout value, double width, double height, string? focus)
    {
        Cancel();
        layout = value;
        Width = width;
        Height = height;
        if (focus != null)
        {
            var (x, y) = Point(focus);
            MoveTo(x + (CardW - Width) / 2, y + (CardH - Height) / 2);
        }
        else MoveTo(X, Y);
    }

    public (double X, double Y) Point(string id)
    {
        var p = layout.Positions[id];
        return (Margin + (CanvasWidth - ContentWidth) / 2 + p.Column * PitchX,
                Margin + (CanvasHeight - ContentHeight) / 2 + p.Row * PitchY);
    }

    public void MoveTo(double x, double y)
    {
        X = Math.Clamp(x, 0, CanvasWidth - Width);
        Y = Math.Clamp(y, 0, CanvasHeight - Height);
    }

    public void Wheel(double steps, bool horizontal)
    {
        if (horizontal || CanvasHeight == Height) MoveTo(X - steps * 88, Y);
        else MoveTo(X, Y - steps * 72);
    }

    private string? Hit(double x, double y)
    {
        if (x < 0 || y < 0 || x >= Width || y >= Height) return null;
        foreach (var id in layout.Positions.Keys)
        {
            var (left, top) = Point(id);
            if (x + X >= left && x + X < left + CardW && y + Y >= top && y + Y < top + CardH) return id;
        }
        return null;
    }

    public void Press(double x, double y)
    {
        Holding = true;
        moved = false;
        startX = lastX = x;
        startY = lastY = y;
        pressed = Hit(x, y);
    }

    public void Drag(double x, double y)
    {
        if (!Holding) return;
        var dx = x - startX;
        var dy = y - startY;
        if (!moved && dx * dx + dy * dy < 16) return;
        moved = true;
        // Incremental displacement lets the user reverse immediately after hitting an edge.
        MoveTo(X + lastX - x, Y + lastY - y);
        lastX = x;
        lastY = y;
    }

    public string? Release(double x, double y)
    {
        Drag(x, y);
        var selection = Holding && !moved && pressed == Hit(x, y) ? pressed : null;
        Cancel();
        return selection;
    }

    public void Cancel()
    {
        Holding = false;
        pressed = null;
    }
}
