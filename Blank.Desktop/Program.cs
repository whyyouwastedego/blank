global using Avalonia;
global using Avalonia.Controls;
global using Avalonia.Media;
global using Avalonia.Input;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent;
class App : Application
{
    [STAThread] static void Main(string[] args) { if (args is ["--tutorial", var file] && Path.GetExtension(file) == ".blank") { Shell.Seed(file); args = [file]; } AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont().StartWithClassicDesktopLifetime(args); }
    public override void Initialize() => Styles.Add(new FluentTheme());
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop) desktop.MainWindow = new Shell();
        base.OnFrameworkInitializationCompleted();
    }
}
