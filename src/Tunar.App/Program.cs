using Avalonia;

namespace Tunar.App;

sealed class Program
{
	[STAThread]
	public static int Main(string[] args)
	{
		if (!AppModeParser.TryParse(args, out var mode, out string? errorMessage))
		{
			Console.Error.WriteLine(errorMessage);
			return 1;
		}

		App.Mode = mode;
		return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
	}

	public static AppBuilder BuildAvaloniaApp()
		=> AppBuilder
			.Configure<App>()
			.UsePlatformDetect()
#if LINUX
			.UseWaylandWithFallback()
#endif
			.WithInterFont()
			.LogToTrace();
}
