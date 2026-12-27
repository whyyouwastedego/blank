using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Avalonia.Media.Imaging;

partial class Shell
{
    static readonly HashSet<string> media = [".mp4", ".webm", ".mp3", ".wav", ".ogg", ".m4a", ".pdf", ".mov", ".flac"];
    static readonly HashSet<string> pictures = [".jpg", ".jpeg", ".png", ".webp", ".bmp", ".gif"];
    static string Asset(string project, string name)
    {
        string folder = project + ".assets";
        if (!Regex.IsMatch(name ?? "", @"\A[A-F0-9]{64}\.[a-z0-9]{1,5}\z") ||
            !(pictures.Contains(Path.GetExtension(name)) || media.Contains(Path.GetExtension(name)) || name.EndsWith(".bin"))) throw new IOException("Неверное имя ресурса");
        string f = Path.Combine(folder, name);
        foreach (var p in new[] { folder, f }) if ((File.Exists(p) || Directory.Exists(p)) && File.GetAttributes(p).HasFlag(FileAttributes.ReparsePoint)) throw new IOException("Ссылки на внешние ресурсы запрещены");
        return f;
    }
    static Stream ResourceStream(string project, Item i) => string.IsNullOrEmpty(i.Resource) ? new MemoryStream(Convert.FromBase64String(i.Data)) : File.OpenRead(Asset(project, i.Resource));
    static async Task<string> Store(string project, Stream data, string ext, string expected = null)
    {
        var folder = project + ".assets"; Directory.CreateDirectory(folder);
        if (File.GetAttributes(folder).HasFlag(FileAttributes.ReparsePoint)) throw new IOException("Некорректный каталог ресурсов");
        var temp = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".part");
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        try
        {
            await using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 131072, true))
            {
                var buf = new byte[131072]; int n;
                while ((n = await data.ReadAsync(buf)) != 0)
                {
                    hash.AppendData(buf, 0, n); await file.WriteAsync(buf.AsMemory(0, n));
                }
            }
            var name = Convert.ToHexString(hash.GetHashAndReset()) + ext;
            if (expected != null && expected != name) throw new IOException("Повреждено вложение");
            var dest = Asset(project, name);
            if (!File.Exists(dest)) File.Move(temp, dest);
            return name;
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
    async void Attach(string f, double x, double y)
    {
        try
        {
            var project = path; var owner = db;
            var ext = Path.GetExtension(f).ToLowerInvariant();
            if (ext is ".md" or ".txt" or ".cs" or ".rs" or ".js" or ".ts" or ".py" or ".json" or ".sql" or ".css" or ".cpp")
            {
                if (new FileInfo(f).Length > 4 * 1024 * 1024) throw new IOException("Текстовые документы до 4 МБ");
                var body = File.ReadAllText(f);
                if (ext == ".md")
                {
                    var n = new Item { Kind = "note", Text = Path.GetFileNameWithoutExtension(f), Body = body, Parent = folder }; Edit([n]); Go(n.Id); return;
                }
                if (b.ParentId == "") throw new IOException("Откройте доску");
                Edit([Place("code", Path.GetFileName(f)) with { Body = body, X = x, Y = y, W = 260, H = 106 }]); return;
            }
            if (b.ParentId == "") throw new IOException("Откройте доску");
            bool image = pictures.Contains(ext);
            var item = Place(image ? "image" : "file", Path.GetFileName(f)) with { X = x, Y = y, W = 260, H = 96 };
            if (image)
            {
                using var bitmap = new Bitmap(f);
                item = item with { W = 320, H = 320 * bitmap.Size.Height / bitmap.Size.Width };
            }
            using var input = File.OpenRead(f);
            var name = await Task.Run(() => Store(project, input, image || media.Contains(ext) ? ext : ".bin"));
            if (owner != db || Find(item.Parent) == null) return;
            Edit([item with { Resource = name }]);
        }
        catch (Exception e) { Error(e); }
    }
    async void Archive()
    {
        try
        {
            if (await Dest("Blank.zip") is not string f) return;
            Save(); var project = path;
            if (Path.GetFullPath(f).Equals(Path.GetFullPath(project), StringComparison.OrdinalIgnoreCase)) throw new IOException("Выберите другое имя");
            string temp = f + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                var assets = all.Select(i => i.Resource).Where(i => !string.IsNullOrEmpty(i)).Distinct().ToArray();
                using (var zip = ZipFile.Open(temp, ZipArchiveMode.Create))
                {
                    zip.CreateEntryFromFile(project, "project.blank");
                    await Task.Run(() => { foreach (var name in assets) zip.CreateEntryFromFile(Asset(project, name), "assets/" + name, CompressionLevel.NoCompression); });
                }
                File.Move(temp, f, true);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
        catch (Exception e) { Error(e); }
    }
    internal static async Task RestoreArchive(string f, string dest)
    {
        if (File.Exists(dest) || Directory.Exists(dest + ".assets")) throw new IOException("Выберите новое имя проекта");
        using var zip = ZipFile.OpenRead(f);
        var main = zip.GetEntry("project.blank");
        if (main == null || main.Length > 512L * 1024 * 1024 || zip.Entries.Count > 50000) throw new IOException("Неверный архив Blank");
        var stage = dest + "." + Guid.NewGuid().ToString("N") + ".part";
        var keys = new HashSet<string>();
        foreach (var e in zip.Entries)
        {
            if (!keys.Add(e.FullName)) throw new IOException("Повторяющееся имя");
            if (e == main) continue;
            if (!e.FullName.StartsWith("assets/", StringComparison.Ordinal) || e.CompressedLength != e.Length && e.Length > 128L * 1024 * 1024) throw new IOException("Недопустимая запись");
            Asset(stage, e.FullName[7..]);
        }
        if (zip.Entries.Sum(e => e.Length) > new DriveInfo(Path.GetPathRoot(Path.GetFullPath(dest))).AvailableFreeSpace) throw new IOException("Мало места на диске");
        try
        {
            main.ExtractToFile(stage, false);
            using (var check = new Core(stage))
            {
                var items = check.Call(new { op = "list" }).Items;
                var allowed = items.Where(i => !string.IsNullOrEmpty(i.Resource)).Select(i => "assets/" + i.Resource).Append("project.blank").ToHashSet();
                if (!allowed.SetEquals(keys)) throw new IOException("Состав архива не совпадает с проектом");
            }
            foreach (var e in zip.Entries.Where(e => e != main))
            {
                using var data = e.Open(); await Store(stage, data, Path.GetExtension(e.Name), e.Name);
            }
            if (Directory.Exists(stage + ".assets")) Directory.Move(stage + ".assets", dest + ".assets");
            File.Move(stage, dest);
        }
        finally
        {
            if (File.Exists(stage)) File.Delete(stage);
            if (Directory.Exists(stage + ".assets"))
            {
                foreach (var entry in zip.Entries.Where(e => e != main)) File.Delete(Asset(stage, entry.Name));
                Directory.Delete(stage + ".assets");
            }
        }
    }
    async void Import()
    {
        try
        {
            if (await Source() is not string f || await ProjectDestination("Копия.blank") is not string dest) return;
            IsEnabled = false;
            await Task.Run(() => RestoreArchive(f, dest)); Load(dest);
        }
        catch (Exception e) { Error(e); }
        finally { IsEnabled = true; }
    }
}

