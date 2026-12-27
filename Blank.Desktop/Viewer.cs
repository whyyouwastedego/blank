using System.Diagnostics;
using System.Net;
using System.Text.RegularExpressions;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Markdig;

partial class Shell
{
    Window ViewWindow(string title) => new() { Title = title, Width = 900, Height = 620, MinWidth = 450, MinHeight = 280, WindowStartupLocation = WindowStartupLocation.CenterOwner, RequestedThemeVariant = RequestedThemeVariant, Background = panel };
    static void External(string address) => Process.Start(new ProcessStartInfo(address) { UseShellExecute = true });
    void Browser(Uri uri, string local = null)
    {
        var window = ViewWindow(local == null ? uri.Host : Path.GetFileName(local));
        var browser = new NativeWebView();
        var status = Label(local == null ? uri.Host : "Локальный файл", 12, false, Secondary);
        var launch = Entry("edge", "Открыть отдельно", () => External(local ?? uri.AbsoluteUri));
        launch.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right;
        var bar = Box(ArrangeDock(status, (launch, Dock.Right)));
        window.Content = ArrangeDock(browser, (bar, Dock.Top));
        browser.NavigationStarted += (_, a) =>
        {
            if (a.Request is not Uri target) return;
            a.Cancel = local == null ? target.Scheme is not ("https" or "http" or "about") : target != uri && target.Scheme != "about";
            if (!a.Cancel && local == null) status.Text = target.Host;
        };
        browser.NewWindowRequested += (_, a) => a.Handled = true;
        browser.NavigationCompleted += (_, a) => { if (!a.IsSuccess) status.Text = "Не удалось открыть. Используйте «Открыть отдельно»."; };
        window.PropertyChanged += (_, e) =>
        {
            if (e.Property == WindowStateProperty && window.WindowState == WindowState.Minimized)
                Guard(() => browser.InvokeScript("document.querySelectorAll('video,audio').forEach(m=>m.pause())"));
        };
        window.Closing += (_, _) => { try { browser.Stop(); } catch { } window.Content = null; };
        window.Closed += (_, _) => { if (local != null && uri.LocalPath != local) try { File.Delete(uri.LocalPath); } catch (IOException) { } };
        window.Show(this); browser.Source = uri;
    }
    async void ViewMaterial(Item i)
    {
        try
        {
            var project = path;
            if (i.Kind == "image")
            {
                using var data = ResourceStream(project, i); var bitmap = new Bitmap(data); var w = ViewWindow(i.Text);
                w.Content = new Image { Source = bitmap, Stretch = Stretch.Uniform }; w.Closed += (_, _) => bitmap.Dispose(); w.Show(this); return;
            }
            var ext = Path.GetExtension(string.IsNullOrEmpty(i.Resource) ? i.Text : i.Resource).ToLowerInvariant();
            if (!media.Contains(ext))
            {
                if (await Dest("Вложение.bin") is not string dest) return;
                using var stream = ResourceStream(project, i); using var output = new FileStream(dest, FileMode.CreateNew); await stream.CopyToAsync(output); return;
            }
            string local;
            if (string.IsNullOrEmpty(i.Resource))
            {
                using var stream = ResourceStream(project, i);
                local = Asset(project, await Store(project, stream, ext));
            }
            else local = Asset(project, i.Resource);
            if (!File.Exists(local)) throw new IOException("Файл не найден в папке ресурсов проекта");
            var uri = new Uri(Path.GetFullPath(local));
            if (ext == ".pdf") { Browser(uri, local); return; }
            var tag = ext is ".mp3" or ".wav" or ".m4a" or ".flac" or ".ogg" ? "audio" : "video";
            string html = Path.Combine(Path.GetTempPath(), "blank-player-" + Guid.NewGuid().ToString("N") + ".html");
            File.WriteAllText(html, $"<meta charset=utf-8><meta http-equiv='Content-Security-Policy' content=\"default-src 'none';media-src file:;style-src 'unsafe-inline'\"><body style='margin:0;background:#17181c;display:grid;place-items:center'><{tag} style='width:100%;max-height:100vh' src='{WebUtility.HtmlEncode(uri.AbsoluteUri)}' controls></{tag}>");
            Browser(new Uri(html), local);
        }
        catch (Exception e) { Error(e); }
    }
    static readonly MarkdownPipeline MarkdownRules = new MarkdownPipelineBuilder().UseAdvancedExtensions().DisableHtml().Build();
    static string Highlight(string encoded)
    {
        var src = WebUtility.HtmlDecode(encoded);
        return Regex.Replace(src, @"(?<comment>//[^\n]*|\#[^\n]*)|(?<literal>""[^""\n]*""|'[^'\n]*'|\b\d+(\.\d+)?\b)|(?<keyword>\b(if|else|return|for|while|in|let|var|const|new|class|def|function|public|bool|int|string|void|static|true|false|null|use|import|fn|mut|enum|using|async|await|try|except|catch|from|select|where)\b)|[<>&]", m =>
        {
            var value = WebUtility.HtmlEncode(m.Value); if (m.Length == 1 && "<>&".Contains(m.Value)) return value;
            var kind = m.Groups["comment"].Success ? "comment" : m.Groups["literal"].Success ? "literal" : "keyword";
            return $"<span class='{kind}'>{value}</span>";
        }, RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1));
    }
    string Page(string source, bool code = false)
    {
        var body = code ? "<pre><code>" + WebUtility.HtmlEncode(source) + "</code></pre>" : Markdown.ToHtml(source, MarkdownRules);
        body = Regex.Replace(body, @"(<pre><code[^>]*>)([\s\S]*?)(</code></pre>)", m => m.Groups[1].Value + Highlight(m.Groups[2].Value) + m.Groups[3].Value, RegexOptions.None, TimeSpan.FromSeconds(1));
        return "<meta charset=utf-8><meta http-equiv='Content-Security-Policy' content=\"default-src 'none'; style-src 'unsafe-inline'; img-src https: data:; base-uri 'none';form-action 'none'\"><style>body{font:15px/1.65 Segoe UI;margin:24px;overflow-wrap:anywhere;color:" + (dark ? "#e6e9ef;background:#212328" : "#232832;background:white") + "}h1,h2,h3{line-height:1.2}h1{font-size:25px}h2{font-size:19px}table{border-collapse:collapse}td,th{padding:8px;border:1px solid #8887}blockquote{border-left:3px solid #397aff;padding-left:16px;margin-left:0}img{max-width:100%}pre{overflow:auto;padding:14px;background:#8881;border-radius:6px}code{font:14px/1.65 Consolas}.comment{color:#859487}.literal{color:" + (dark ? "#ffbc91" : "#ab4914") + "}a,.keyword{color:" + (dark ? "#89baff" : "#1553c5") + "}</style>" + body;
    }
    NativeWebView ReadingPane()
    {
        var browser = new NativeWebView();
        browser.NewWindowRequested += (_, a) => a.Handled = true;
        browser.NavigationStarted += (_, a) =>
        {
            if (a.Request is not Uri u || u.Scheme == "about") return; a.Cancel = true;
            if (u.Scheme is "http" or "https") Guard(() => Browser(u));
        };
        return browser;
    }
    void CodeWindow(Item i)
    {
        var w = ViewWindow(i.Text); var editor = new TextBox { Text = i.Body, FontFamily = "Consolas", AcceptsTab = true, AcceptsReturn = true, Padding = new(14), IsReadOnly = i.Locked };
        var grid = new Grid { ColumnDefinitions = new("*,*") }; grid.Children.Add(editor);
        var view = ReadingPane(); Grid.SetColumn(view, 1); grid.Children.Add(view);
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
        timer.Tick += (_, _) => { timer.Stop(); Guard(() => view.NavigateToString(Page(editor.Text ?? "", true))); };
        editor.TextChanged += (_, _) => { timer.Stop(); timer.Start(); };
        var owner = db;
        w.Closing += (_, e) => { timer.Stop(); if (!i.Locked && editor.Text != i.Body && db == owner && Find(i.Id) is Item old) try { Edit([old with { Body = editor.Text ?? "" }]); } catch (Exception ex) { e.Cancel = true; Error(ex); } };
        w.Content = ArrangeDock(grid, (Box(ArrangeDock(Label(i.Text, 14, true), (B("Готово", w.Close, true), Dock.Right))), Dock.Top)); w.Opened += (_, _) => timer.Start(); w.ShowDialog(this);
    }
}
