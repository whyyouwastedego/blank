using Avalonia;
if (args.Contains("--window"))
{
    AppBuilder.Configure<WindowTest>().UsePlatformDetect().WithInterFont().StartWithClassicDesktopLifetime(args); return;
}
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
        var w = new Shell(); desktop.MainWindow = w;
        w.Opened += async (_, _) =>
        {
            var path = Path.Combine(Path.GetTempPath(), "Blank-UI-" + Guid.NewGuid().ToString("N") + ".blank");
            try
            {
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
            }
            finally { w.Close(); File.Delete(path); }
        }; base.OnFrameworkInitializationCompleted();
    }
}


