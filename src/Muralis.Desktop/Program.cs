using Avalonia;

namespace Muralis.Desktop;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args) =>
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args, lifetime =>
            lifetime.ShutdownMode = Avalonia.Controls.ShutdownMode.OnExplicitShutdown);

    // Aussi utilisé par le previewer XAML.
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .LogToTrace();
}
