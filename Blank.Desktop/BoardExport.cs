using SkiaSharp;
using System.Globalization;

internal static class BoardExport
{
    static SKRect Box(Item i) => SKRect.Create((float)i.X, (float)i.Y, (float)i.W, (float)i.H);
    static SKPoint Center(SKRect r) => new(r.MidX, r.MidY);
    static SKRect Bounds(Item i)
    {
        var r = Box(i);
        var (s, c) = MathF.SinCos((float)(i.Angle * Math.PI / 180));
        float w = (Math.Abs(c * r.Width) + Math.Abs(s * r.Height)) / 2, h = (Math.Abs(c * r.Height) + Math.Abs(s * r.Width)) / 2;
        return new(r.MidX - w, r.MidY - h, r.MidX + w, r.MidY + h);
    }
    static SKPoint Port(SKRect r, SKPoint p, string mode)
    {
        var dx = p.X - r.MidX; var dy = p.Y - r.MidY;
        float k = Math.Max(.001f, Math.Max(Math.Abs(dx) / Math.Max(1, r.Width / 2), Math.Abs(dy) / Math.Max(1, r.Height / 2)));
        return mode switch
        {
            "left" => new(r.Left, r.MidY),
            "right" => new(r.Right, r.MidY),
            "top" => new(r.MidX, r.Top),
            "bottom" => new(r.MidX, r.Bottom),
            _ => new(r.MidX + dx / k, r.MidY + dy / k)
        };
    }
    public static byte[] Render(List<Item> items, bool dark, string ext, Func<Item, Stream> openImage = null)
    {
        var objects = items.Where(i => i.Kind != "edge").ToDictionary(i => i.Id);
        if (objects.Count == 0) throw new InvalidOperationException("На доске нет объектов");
        var boxes = objects.Values.Select(Bounds).ToArray();
        float x = boxes.Min(r => r.Left) - 48, y = boxes.Min(r => r.Top) - 48;
        float w = boxes.Max(r => r.Right) - x + 48, h = boxes.Max(r => r.Bottom) - y + 48;
        float k = Math.Min(ext == "png" ? 2 : 1, 8192 / Math.Max(w, h));
        using var output = new MemoryStream();
        void Draw(SKCanvas c)
        {
            using var background = new SKPaint { Color = SKColor.Parse(dark ? "#181A1E" : "#F7F8FA") };
            c.DrawRect(0, 0, MathF.Ceiling(w * k), MathF.Ceiling(h * k), background);
            c.Scale(k); c.Translate(-x, -y);
            var fg = SKColor.Parse(dark ? "#F5F5F5" : "#24252A");
            using var face = SKTypeface.FromFamilyName("Segoe UI");
            using var font = new SKFont(face, 14);
            using var ink = new SKPaint { IsAntialias = true };
            using var pen = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 2, StrokeCap = SKStrokeCap.Round };
            using var fill = new SKPaint { IsAntialias = true };
            foreach (var i in items.Where(t => t.Kind == "edge"))
            {
                var a = Box(objects[i.A]); var b = Box(objects[i.B]);
                var p = Port(a, Center(b), i.StartPort); var q = Port(b, Center(a), i.EndPort);
                float m = (p.X + q.X) / 2;
                SKPoint u = new(m, p.Y), v = new(m, q.Y);
                using var path = new SKPath();
                path.MoveTo(p);
                bool bend = i.Route is "curve" or "elbow";
                if (i.Route == "curve") path.CubicTo(u, v, q);
                else { if (bend) { path.LineTo(u); path.LineTo(v); } path.LineTo(q); }
                pen.Color = SKColor.TryParse(i.Stroke, out var stroke) ? stroke : fg; c.DrawPath(path, pen);
                void Head(SKPoint to, SKPoint from)
                {
                    float angle = MathF.Atan2(to.Y - from.Y, to.X - from.X);
                    foreach (float t in new[] { angle - .47f, angle + .47f })
                        c.DrawLine(to.X, to.Y, to.X - 12 * MathF.Cos(t), to.Y - 12 * MathF.Sin(t), pen);
                }
                if (i.Arrow is "start" or "both") Head(p, bend && Math.Abs(m - p.X) > 1 ? u : q);
                if (i.Arrow is "end" or "both") Head(q, bend && Math.Abs(m - q.X) > 1 ? v : p);
                ink.Color = fg; c.DrawText(i.Text, m, (p.Y + q.Y) / 2 - 9, SKTextAlign.Left, font, ink);
            }
            foreach (var i in objects.Values)
            {
                var r = Box(i);
                c.Save(); c.RotateDegrees((float)i.Angle, r.MidX, r.MidY);
                SKColor Alpha(SKColor color) => color.WithAlpha((byte)(color.Alpha * Math.Clamp(i.Opacity, 0, 1)));
                var color = SKColor.TryParse(i.Color, out var fc) ? fc : i.Kind is "text" or "frame" ? SKColors.Transparent : SKColor.Parse(i.Kind == "sticky" ? "#FFE595" : dark ? "#303036" : "#FFFFFF");
                bool thin = i.Kind is "pen" or "line";
                pen.Color = Alpha(SKColor.TryParse(i.Stroke, out var sc) ? sc : thin ? fg : SKColor.Parse(dark ? "#626B7D" : "#A5AFBF"));
                pen.StrokeWidth = thin ? 2 : 1; fill.Color = Alpha(color);
                switch (i.Kind)
                {
                    case "ellipse": c.DrawOval(r, fill); c.DrawOval(r, pen); break;
                    case "line": c.DrawLine(r.Left, i.Points == "up" ? r.Bottom : r.Top, r.Right, i.Points == "up" ? r.Top : r.Bottom, pen); break;
                    case "pen":
                        {
                            SKPoint? prev = null;
                            foreach (var pair in i.Points.Split(' '))
                            {
                                var xy = pair.Split(',');
                                if (xy.Length != 2) continue;
                                var pt = new SKPoint(r.Left + r.Width * float.Parse(xy[0], CultureInfo.InvariantCulture), r.Top + r.Height * float.Parse(xy[1], CultureInfo.InvariantCulture));
                                if (prev.HasValue) c.DrawLine(prev.Value, pt, pen); prev = pt;
                            }
                            break;
                        }
                    case "image":
                        {
                            using var source = openImage?.Invoke(i) ?? new MemoryStream(Convert.FromBase64String(i.Data));
                            using var img = SKImage.FromEncodedData(source) ?? throw new IOException("Повреждено изображение");
                            fill.Color = Alpha(SKColors.White); c.DrawImage(img, r, fill); break;
                        }
                    case "sticky": c.DrawRoundRect(r, 5, 5, fill); break;
                    default: c.DrawRoundRect(r, 8, 8, fill); if (i.Kind != "text") c.DrawRoundRect(r, 8, 8, pen); break;
                }
                if (i.Kind != "image")
                {
                    c.ClipRect(r);
                    ink.Color = Alpha(color.Alpha < 100 ? fg : color.Red * .3 + color.Green * .6 + color.Blue * .1 > 155 ? SKColor.Parse("#202531") : SKColors.White);
                    int pad = i.Kind == "text" ? 10 : 16;
                    float top = r.Top + pad;
                    if (i.Kind is "card" or "file" or "url" or "code")
                    {
                        font.Size = 12; c.DrawText(i.Kind switch { "file" => "Вложение", "card" => "Markdown", "code" => "Код", _ => "Веб-страница" }, r.Left + pad, top + 12, SKTextAlign.Left, font, ink); top += 25;
                    }
                    font.Size = (float)Math.Clamp(i.Font, 6, 300);
                    void Line(string value) { c.DrawText(value, r.Left + pad, top - font.Metrics.Ascent, SKTextAlign.Left, font, ink); top += font.Spacing; }
                    foreach (var paragraph in i.Text.Replace("\r", "").Split('\n'))
                    {
                        string line = "";
                        foreach (var word in paragraph.Split(' '))
                        {
                            var next = line == "" ? word : line + " " + word;
                            if (line != "" && font.MeasureText(next) > r.Width - 2 * pad) { Line(line); line = word; } else line = next;
                            if (top > r.Bottom) break;
                        }
                        Line(line); if (top > r.Bottom) break;
                    }
                }
                c.Restore();
            }
            c.Flush();
        }
        if (ext == "svg") { using var c = SKSvgCanvas.Create(SKRect.Create(w * k, h * k), output); Draw(c); }
        else if (ext == "pdf") { using var doc = SKDocument.CreatePdf(output); Draw(doc.BeginPage(w * k, h * k)); doc.EndPage(); doc.Close(); }
        else
        {
            using var surface = SKSurface.Create(new SKImageInfo((int)MathF.Ceiling(w * k), (int)MathF.Ceiling(h * k)));
            Draw(surface.Canvas); using var img = surface.Snapshot(); using var png = img.Encode(SKEncodedImageFormat.Png, 100); png.SaveTo(output);
        }
        return output.ToArray();
    }
}

