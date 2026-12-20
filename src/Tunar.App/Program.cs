using Avalonia;

namespace Tunar.App;

sealed class Program
{
	[STAThread]
	public static void Main(string[] args)
	{
		App.UseDesignMode = args.Contains("--design", StringComparer.OrdinalIgnoreCase);
		_ = BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
	}

	public static AppBuilder BuildAvaloniaApp()
		=> AppBuilder
			.Configure<App>()
			.UsePlatformDetect()
			.UseWayland()
			.WithInterFont()
			.LogToTrace();
}
