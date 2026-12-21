using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

using Tunar.App.Views;
using Tunar.ViewModels.Abstractions;

namespace Tunar.App;

public sealed class App : Application, IDisposable
{
	IDisposable? serviceProvider;

	public static AppMode Mode { get; set; } = AppMode.Normal;

	public override void Initialize() => AvaloniaXamlLoader.Load(this);

	public override void OnFrameworkInitializationCompleted()
	{
		if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
		{
			var mainViewModel = CreateMainViewModel();
			desktop.MainWindow = new MainWindow(mainViewModel);
			desktop.Exit += OnExit;
		}

		base.OnFrameworkInitializationCompleted();
	}

	IMainViewModel CreateMainViewModel()
	{
		switch (Mode)
		{
			case AppMode.Normal:
				var normalProvider = new NormalAppServiceProvider();
				serviceProvider = normalProvider;
				return normalProvider.GetService<IMainViewModel>();
			case AppMode.Mock:
				var mockProvider = new MockAppServiceProvider();
				serviceProvider = mockProvider;
				return mockProvider.GetService<IMainViewModel>();
			case AppMode.Design:
				var designProvider = new DesignAppServiceProvider();
				serviceProvider = designProvider;
				return designProvider.GetService<IMainViewModel>();
			default:
				throw new ArgumentOutOfRangeException(nameof(Mode), Mode, "Unsupported app mode");
		}
	}

	void OnExit(object? sender, ControlledApplicationLifetimeExitEventArgs e)
		=> Dispose();

	public void Dispose()
	{
		serviceProvider?.Dispose();
		serviceProvider = null;
	}
}
