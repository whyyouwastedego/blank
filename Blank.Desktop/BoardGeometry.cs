using Avalonia.Media.TextFormatting;

internal static class BoardGeometry
{
    public const int TextInset = 5;
    public static readonly FontFamily Family = new("avares://Avalonia.Fonts.Inter/Assets#Inter");
    static readonly Typeface Face = new(Family);

    public static Point Turn(Point v, double degrees)
    {
        var (s, c) = Math.SinCos(degrees * Math.PI / 180);
        return new(c * v.X - s * v.Y, s * v.X + c * v.Y);
    }
    public static Point Center(Item i) => new(i.X + i.W * .5, i.Y + i.H * .5);
    public static Point Rotate(Item i, Point pt) => Center(i) + Turn(pt - Center(i), i.Angle);
    public static Rect Bounds(Item i)
    {
        var (s, c) = Math.SinCos(i.Angle * Math.PI / 180);
        var w = Math.Abs(c * i.W) + Math.Abs(s * i.H);
        var h = Math.Abs(c * i.H) + Math.Abs(s * i.W);
        return new(Center(i).X - w / 2, Center(i).Y - h / 2, w, h);
    }
    public static Point Port(Item i, Item other, string port)
    {
        var v = Turn(Center(other) - Center(i), -i.Angle);
        double x = Math.Max(.5, i.W / 2), y = Math.Max(.5, i.H / 2);
        double rx = v.X / x, ry = v.Y / y;
        double divisor = i.Kind == "ellipse" ? Math.Sqrt(rx * rx + ry * ry) : Math.Max(Math.Abs(rx), Math.Abs(ry));
        Point offset = port switch
        {
            "left" => new(-x, 0),
            "right" => new(x, 0),
            "top" => new(0, -y),
            "bottom" => new(0, y),
            _ => v / Math.Max(.000001, divisor)
        };
        return Center(i) + Turn(offset, i.Angle);
    }
    public static int Pad(Item item) => item.Kind == "text" ? TextInset : 16;
    public static TextLayout Layout(Item i, IBrush color, double width) => new(i.Text, Face, Math.Clamp(i.Font, 6, 300), color,
        textWrapping: TextWrapping.Wrap, maxWidth: Math.Max(1, width));
    // Reposition a resized object while keeping its local origin fixed in world space.
    static Item Anchor(Item i, Point origin)
    {
        var half = new Point(i.W * .5, i.H * .5); var pos = origin + Turn(half, i.Angle) - half;
        return i with { X = pos.X, Y = pos.Y };
    }
    public static Item Measure(Item i, bool growSticky = false)
    {
        if (i.Kind != "text" && !(i.Kind == "sticky" && growSticky)) return i;
        var origin = Rotate(i, new Point(i.X, i.Y));
        if (i.Kind == "sticky")
        {
            using var lines = Layout(i, Brushes.Black, i.W - 32);
            return Anchor(i with { H = Math.Max(i.H, Math.Ceiling(lines.Height) + 34) }, origin);
        }
        if (i.WrapWidth < 0)
        {
            // Old documents used 10 units of inset even for single words.
            origin += Turn(new Point(10 - TextInset, 10 - TextInset), i.Angle);
            var oldWidth = Math.Max(1, i.W - 20);
            using var natural = Layout(i, Brushes.Black, double.PositiveInfinity);
            i = i with { WrapWidth = natural.Width > oldWidth + .5 ? oldWidth : 0 };
        }
        var max = i.WrapWidth > 0 ? i.WrapWidth : double.PositiveInfinity;
        using var text = Layout(i, Brushes.Black, max);
        double width = Math.Max(6, Math.Ceiling(text.WidthIncludingTrailingWhitespace) + 1);
        double height = Math.Ceiling(Math.Max(text.Height, i.Font * 1.15)) + 1;
        return Anchor(i with { W = width + 2 * TextInset, H = height + 2 * TextInset }, origin);
    }
    public static Item Resize(Item item, Point fixedCorner, Point cursor)
    {
        var axis = Turn(cursor - fixedCorner, -item.Angle);
        double width = Math.Max(4, Math.Abs(axis.X)), height = Math.Max(4, Math.Abs(axis.Y));
        Item changed;
        if (item.Kind == "text")
        {
            double scale = (width * item.W + height * item.H) / Math.Max(1, item.W * item.W + item.H * item.H);
            var font = Math.Clamp(item.Font * scale, 6, 300);
            changed = Measure(item with { Font = font, WrapWidth = item.WrapWidth * font / Math.Max(1, item.Font) });
        }
        else changed = item with { W = width, H = height };
        var diagonal = new Point(axis.X < 0 ? -changed.W : changed.W, axis.Y < 0 ? -changed.H : changed.H);
        var center = fixedCorner + Turn(diagonal / 2, item.Angle);
        return changed with { X = center.X - changed.W / 2, Y = center.Y - changed.H / 2 };
    }
}
