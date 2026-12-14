using Avalonia;
using Avalonia.Headless;
using Muralis.Desktop;

[assembly: AvaloniaTestApplication(typeof(Muralis.Desktop.Tests.TestApp))]

namespace Muralis.Desktop.Tests;

/// <summary>La vraie <see cref="App"/> (thème FluentAvalonia compris), sans démarrage des
/// services : en headless, le cycle de vie n'est pas celui d'une app de bureau.</summary>
public static class TestApp
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}
