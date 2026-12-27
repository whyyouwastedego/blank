using Avalonia.Input;
using Avalonia;
using Avalonia.VisualTree;
using System.Text.Json;
if (args.Contains("--discord"))
{
    // Explicit opt-in only. Normal tests must never publish a real activity.
    using var rpc = new DiscordPresence();
    var replies = System.Threading.Channels.Channel.CreateUnbounded<JsonElement>();
    rpc.Acknowledged += data => replies.Writer.TryWrite(data);
    using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(25));
    foreach (var view in new[] { WorkspaceView.Library, WorkspaceView.Board })
    {
        rpc.Show(view);
        var response = await replies.Reader.ReadAsync(deadline.Token);
        var expected = Activity(rpc, view);
        var logo = response.GetProperty("assets").GetProperty("large_image").GetString();
        var start = response.GetProperty("timestamps").GetProperty("start").GetInt64();
        if (response.GetProperty("application_id").ToString() != DiscordPresence.ApplicationId ||
            response.GetProperty("details").GetString() != expected.GetProperty("details").GetString() ||
            start != expected.GetProperty("timestamps").GetProperty("start").GetInt64() * 1000 ||
            !ulong.TryParse(logo, out _))
            throw new Exception("Unexpected Discord activity");
        Console.WriteLine($"Discord RPC {view} OK, logo {logo}, start {start}");
    }
    return;
}
if (args.Contains("--window"))
{
    AppBuilder.Configure<WindowTest>().UsePlatformDetect().WithInterFont().StartWithClassicDesktopLifetime(args); return;
}
static JsonElement Activity(DiscordPresence rpc, WorkspaceView view) =>
    JsonSerializer.Deserialize<JsonElement>(rpc.Activity(view, "test")).GetProperty("args").GetProperty("activity");
using (var rpc = new DiscordPresence())
{
    var activities = Enum.GetValues<WorkspaceView>().Select(v => Activity(rpc, v)).ToArray();
    if (activities.Select(a => a.GetProperty("details").GetString()).Distinct().Count() != 4 ||
        activities.Select(a => a.GetProperty("timestamps").GetProperty("start").GetInt64()).Distinct().Count() != 1 ||
        activities.Any(a => a.EnumerateObject().Count() != 4 || a.GetProperty("type").GetInt32() != 0 ||
            a.GetProperty("assets").GetProperty("large_image").GetString() != "blank"))
        throw new Exception("Discord activity");
    if (!Enumerable.Range(0, 7).Select(DiscordPresence.RetrySeconds).SequenceEqual(new[] {5, 15, 30, 60, 120, 300, 300}))
        throw new Exception("Discord backoff");
    Console.WriteLine("Discord activity templates OK");
}
await DiscordTests.CheckSession();
var file = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".blank");
using (var c = new Core(file))
{
    var board = c.Call(new { op = "list" }).Items.Single();
    var n = new Item { Kind = "sticky", Text = "Привет 👋", Parent = board.Id };
    c.Call(new { op = "edit", put = new[] { n }, del = Array.Empty<string>() });
    if (c.Call(new { op = "query", parent = board.Id, x = 1, y = 1, w = 10, h = 10 }).Items.Single() != n) throw new Exception("Query");
    if (c.Call(new { op = "undo" }).Items.Count != 1) throw new Exception("Undo");
    c.Call(new { op = "redo" });
    c.Call(new { op = "state", value = "✓" });
}
using (var c = new Core(file))
{
    var s = c.Call(new { op = "list" });
    if (s.State != "✓" || !s.Items.Any(i => i.Text == "Привет 👋") || c.Call(new { op = "graph" }).Edges.Count == 0) throw new Exception("Persistence");
}
File.Delete(file);
Console.WriteLine("FFI OK");
var output = Path.Combine(Path.GetTempPath(), "Blank-Test-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(output);
var project = Path.Combine(output, "test.blank");
var zipped = Path.Combine(output, "test.zip");
var restored = Path.Combine(output, "restored.blank");
var payload = "local resource"u8.ToArray();
var key = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(payload)) + ".bin";
Shell.Seed(project);
using (var core = new Core(project))
{
    var items = core.Call(new { op = "list" }).Items;
    var id = items.Single(i => i.Kind == "board").Id;
    var note = items.Single(i => i.Kind == "note");
    if (!core.Call(new { op = "search", q = "сформулировать" }).Items.Any(i => i.Id == note.Id)) throw new Exception("Search");
    var board = items.Where(i => i.Parent == id).ToList();
    var png = BoardExport.Render(board, true, "png");
    var pdf = BoardExport.Render(board, false, "pdf");
    var svg = System.Text.Encoding.UTF8.GetString(BoardExport.Render(board, false, "svg"));
    if (png[0] != 137 || !pdf.AsSpan().StartsWith("%PDF"u8) || !svg.Contains("<svg") || svg.Contains("data:image")) throw new Exception("Board export");
    Console.WriteLine($"Whole board exports OK  png {png.Length}  pdf {pdf.Length}  svg {svg.Length}");
    var linked = new Item { Kind = "file", Parent = id, Resource = key, Text = "test.bin" };
    core.Call(new { op = "edit", put = new[] { linked } });
    var batch = Enumerable.Range(0, 2000).Select(i => new Item { Kind = "rect", Parent = id, X = 1000 + i * 250, Y = 700 }).ToList();
    core.Call(new { op = "edit", put = batch });
    if (core.Call(new { op = "visible", x = 1000, y = 700, w = 400, h = 140, parent = id }).Items.Count != 2) throw new Exception("Culling");
    core.Call(new { op = "undo" });
    Console.WriteLine("2000 items, search and culling OK");
}
using (var zip = System.IO.Compression.ZipFile.Open(zipped, System.IO.Compression.ZipArchiveMode.Create))
{
    using (var data = zip.CreateEntry("project.blank").Open()) data.Write(File.ReadAllBytes(project));
    using (var data = zip.CreateEntry("assets/" + key).Open()) data.Write(payload);
}
await Shell.RestoreArchive(zipped, restored);
var resource = Path.Combine(restored + ".assets", key);
if (!File.ReadAllBytes(resource).SequenceEqual(payload)) throw new Exception("Resources");
using (var zip = System.IO.Compression.ZipFile.Open(zipped, System.IO.Compression.ZipArchiveMode.Update)) zip.CreateEntry("assets/../outside");
try { await Shell.RestoreArchive(zipped, Path.Combine(output, "bad.blank")); throw new Exception("Unsafe entry accepted"); }
catch (IOException) { }
File.Delete(resource); Directory.Delete(restored + ".assets"); File.Delete(zipped); File.Delete(project); File.Delete(restored); Directory.Delete(output);
Console.WriteLine("Portable archive and traversal rejection OK");

class WindowTest : Application
{
    public override void Initialize() => Styles.Add(new Avalonia.Themes.Fluent.FluentTheme());
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is not Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop) return;
        var w = new Shell(enableDiscord: false); desktop.MainWindow = w;
        var frames = Environment.GetEnvironmentVariable("BLANK_INTRO_PREVIEW");
        if (frames != null)
        {
            w.Width = 1280; w.Height = 720;
            w.StartPage(Array.Empty<string>());
        }
        w.Opened += async (_, _) =>
        {
            var path = Path.Combine(Path.GetTempPath(), "Blank-UI-" + Guid.NewGuid().ToString("N") + ".blank");
            try
            {
                if (frames != null)
                {
                    Directory.CreateDirectory(frames);
                    await Task.Delay(200);
                    var root = (Avalonia.Controls.Control)w.Content;
                    var waves = root.GetVisualDescendants().OfType<LibraryWaves>().Single();
                    int count = (int)Math.Ceiling(LibraryWaves.Duration * 60);
                    var size = PixelSize.FromSize(root.Bounds.Size, 1);
                    for (int i = 0; i <= count; i++)
                    {
                        waves.Seek(i / 60d);
                        using var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(size);
                        bitmap.Render(root);
                        bitmap.Save(Path.Combine(frames, $"{i:D3}.png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
                        if (i % 6 == 0) await Task.Yield();
                    }
                    Console.WriteLine($"Intro {count+1} frames at {size}");
                    return;
                }
                var intro = w.GetVisualDescendants().OfType<LibraryWaves>().Single();
                for (int wait = 0; wait < 60 && intro.Elapsed == 0; wait++) await Task.Delay(50);
                if (intro.Elapsed <= 0) throw new Exception("Library animation stalled");
                intro.Skip();
                if (intro.Skip() || intro.Elapsed != LibraryWaves.Duration) throw new Exception("Library skip");
                Console.WriteLine("Library intro and skip OK");
                Shell.Seed(path); List<Item> list;
                using (var c = new Core(path)) list = c.Call(new { op = "list" }).Items;
                w.Load(path, false); await Task.Delay(300);
                w.Go(list.Single(i => i.Kind == "note").Id); await Task.Delay(400);
                w.Go("@"); await Task.Delay(600);
                w.Jump(list.Single(i => i.Kind == "card")); w.Title = "Blank. · Inspector"; await Task.Delay(550);
                var view = w.InspectorView;
                if (!view.IsVisible || view.Bounds.Width < 240) throw new Exception("Inspector layout");
                if (Environment.GetEnvironmentVariable("BLANK_TEST_RENDER") is string folder)
                {
                    using var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(PixelSize.FromSize(view.Bounds.Size, 1));
                    bitmap.Render(view); bitmap.Save(Path.Combine(folder, "inspector.png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
                }
                Console.WriteLine("Window navigation OK");
                var board = w.Surface.Children.OfType<Board>().Single();
                var text = BoardGeometry.Measure(new Item { Kind = "text", Text = "Текст", X = 20, Y = 40, W = 340, H = 285, Font = 16 });
                if (text.W >= 90 || text.H >= 50 || text.W < 32) throw new Exception("Tight text bounds");
                var turned = text with { Angle = 151 };
                var fixedCorner = BoardGeometry.Rotate(turned, new Point(turned.X, turned.Y));
                var otherCorner = fixedCorner + BoardGeometry.Turn(new Point(text.W * 2, text.H * 2), turned.Angle);
                var scaled = BoardGeometry.Resize(turned, fixedCorner, otherCorner);
                if (Math.Abs(scaled.Font - 32) > .0001 || ((Vector)(BoardGeometry.Rotate(scaled, new Point(scaled.X, scaled.Y)) - fixedCorner)).Length > .001) throw new Exception("Resized text");
                var port = BoardGeometry.Port(scaled, text, "top");
                var local = BoardGeometry.Turn(port - BoardGeometry.Center(scaled), -scaled.Angle);
                if (Math.Abs(local.Y + scaled.H / 2) > .001 || Math.Abs(local.X) > .001) throw new Exception("Port");
                Console.WriteLine("Text, scaling, rotated anchors OK");
                void Snapshot(string name)
                {
                    if (Environment.GetEnvironmentVariable("BLANK_TEST_RENDER") is not string target) return;
                    using var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(PixelSize.FromSize(w.Surface.Bounds.Size, 1));
                    bitmap.Render(w.Surface); bitmap.Save(Path.Combine(target, name + ".png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
                }
                var sticky = board.Items.First(x => x.Kind == "sticky"); board.Selected = [sticky.Id]; board.FocusItem(sticky); board.Zoom = 1; board.FocusItem(sticky);
                w.TypeOnBoard(sticky); await Task.Delay(350); Snapshot("sticky");
                if (board.Editing?.Id != sticky.Id) throw new Exception("No live editor");
                board.Focus(); await Task.Delay(100);
                text = text with { X = 100, Y = 154, Font = 24 };
                var a = BoardGeometry.Measure(text);
                var b = a with { Id = "second", X = 338, Y = 326, Angle = -23 };
                board.Query = null; board.PanX = board.PanY = 0; board.Items = [a, b, new Item { Kind = "edge", A = a.Id, B = b.Id }]; board.Selected = [b.Id]; board.Refresh(); await Task.Delay(200); Snapshot("ports");
                List<Item> updates = [];
                board.Commit = changes => updates = changes; board.Changed = () => { };
                void Drag(Point start, Point finish)
                {
                    using var pointer = new Pointer(45, PointerType.Mouse, true);
                    start = board.TranslatePoint(start, w)!.Value; finish = board.TranslatePoint(finish, w)!.Value;
                    var down = new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed);
                    var move = new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.Other);
                    var up = new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.LeftButtonReleased);
                    board.RaiseEvent(new PointerEventArgs(InputElement.PointerMovedEvent, board, pointer, w, start, 1, new PointerPointProperties(), KeyModifiers.None));
                    board.RaiseEvent(new PointerPressedEventArgs(board, pointer, w, start, 2, down, KeyModifiers.None, 1));
                    board.RaiseEvent(new PointerEventArgs(InputElement.PointerMovedEvent, board, pointer, w, finish, 3, move, KeyModifiers.None));
                    board.RaiseEvent(new PointerReleasedEventArgs(board, pointer, w, finish, 4, up, KeyModifiers.None, MouseButton.Left));
                }
                board.Selected.Clear();
                Drag(new Point(a.X + a.W + 6, a.Y + a.H / 2), BoardGeometry.Center(b));
                if (updates.Count != 1 || updates[0].Kind != "edge" || updates[0].Arrow != "end" || updates[0].A != a.Id || updates[0].B != b.Id) throw new Exception($"Port drag {updates.Count}, selected {board.Selected.Count}, editing {board.Editing?.Kind}");
                board.Selected = [b.Id]; updates.Clear();
                var corner = BoardGeometry.Rotate(b, new Point(b.X + b.W, b.Y + b.H));
                Drag(corner, corner + BoardGeometry.Turn(new Point(b.W, b.H), b.Angle));
                if (updates.Count != 1 || Math.Abs(updates[0].Font - b.Font * 2) > .01) throw new Exception("Text corner drag");
                Console.WriteLine("Pointer link and resize OK");
                foreach (var kind in new[] { "sticky", "rect", "ellipse", "frame", "card", "file", "code", "url" })
                {
                    var obj = sticky with { Kind = kind, Text = "Идея", X = 75, Y = 155, W = 156, H = 122, Font = 16 };
                    board.Items = [obj]; board.Selected = [obj.Id]; board.Refresh(); updates.Clear();
                    Drag(new Point(obj.X + obj.W, obj.Y + obj.H), new Point(obj.X + obj.W * 2, obj.Y + obj.H * 2));
                    if (updates.Count != 1 || updates[0].Font != 32 || updates[0].W != 312 || updates[0].H != 244) throw new Exception("Scaling " + kind);
                    if (BoardGeometry.WithSize(obj, 312, 244, true).Font != 16) throw new Exception("Alt resize");
                }
                var first = sticky with { X = 86, Y = 135, W = 154, H = 122, Text = "Идея", Font = 16 };
                var second = BoardGeometry.WithSize(first, 308, 244) with { Id = "larger", X = 400, Y = 265 };
                board.Items = [first, second, new Item { Kind = "edge", A = first.Id, B = second.Id }]; board.Selected = []; board.Refresh();
                await Task.Delay(180); Snapshot("resized");
                var file = Path.Combine(Path.GetDirectoryName(path)!, "Проект.blank");
                var conflict = w.NameConflict(file);
                var pending = conflict.ShowDialog<string>(w);
                await Task.Delay(220);
                if (Environment.GetEnvironmentVariable("BLANK_TEST_RENDER") is string capture)
                {
                    var panel = (Avalonia.Controls.Control)conflict.Content!;
                    using var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(PixelSize.FromSize(panel.Bounds.Size, 1));
                    bitmap.Render(panel); bitmap.Save(Path.Combine(capture, "conflict.png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
                }
                conflict.Close(); await pending;
                var message = w.ErrorDialog(new IOException("Откройте доску, чтобы добавить изображение."));
                var showing = message.ShowDialog(w); await Task.Delay(200);
                if (Environment.GetEnvironmentVariable("BLANK_TEST_RENDER") is string outPath)
                {
                    var panel = (Avalonia.Controls.Control)message.Content!;
                    using var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(PixelSize.FromSize(panel.Bounds.Size, 1));
                    bitmap.Render(panel); bitmap.Save(Path.Combine(outPath, "error-dialog.png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
                }
                message.Close(); await showing;
                if (Shell.FreeName(path) == path) throw new Exception("Conflict path");
                Console.WriteLine("Caption scaling, arrows, dialog OK");
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); desktop.Shutdown(1); }
            finally { if (w.IsVisible) w.Close(); File.Delete(path); }
        }; base.OnFrameworkInitializationCompleted();
    }
}










