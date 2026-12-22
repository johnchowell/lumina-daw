using Avalonia;

namespace LuminaDaw.Desktop;

internal static class Program
{
    public static string? ScreenshotOutputPath { get; private set; }
    public static bool ForceSoftware { get; private set; }

    [STAThread]
    public static void Main(string[] args)
    {
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--screenshot" && i + 1 < args.Length)
                ScreenshotOutputPath = args[++i];
            else if (args[i] == "--software")
                ForceSoftware = true;
        }

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    /// <summary>
    /// Hardware-accelerated cross-platform Avalonia + Skia configuration:
    /// Windows (ANGLE Direct3D11 / Vulkan), macOS (Metal / OpenGL), Linux (GLX / EGL / Vulkan), with safe Software fallback.
    /// </summary>
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .With(new Win32PlatformOptions
            {
                RenderingMode = ForceSoftware
                    ? [Win32RenderingMode.Software]
                    : [Win32RenderingMode.AngleEgl, Win32RenderingMode.Vulkan, Win32RenderingMode.Wgl, Win32RenderingMode.Software]
            })
            .With(new X11PlatformOptions
            {
                RenderingMode = ForceSoftware
                    ? [X11RenderingMode.Software]
                    : [X11RenderingMode.Glx, X11RenderingMode.Egl, X11RenderingMode.Vulkan, X11RenderingMode.Software]
            })
            .With(new AvaloniaNativePlatformOptions
            {
                RenderingMode = ForceSoftware
                    ? [AvaloniaNativeRenderingMode.Software]
                    : [AvaloniaNativeRenderingMode.Metal, AvaloniaNativeRenderingMode.OpenGl, AvaloniaNativeRenderingMode.Software]
            })
            .LogToTrace();
}
