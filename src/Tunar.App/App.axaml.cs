using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

using Tunar.App.Views;
using Tunar.ViewModels.Abstractions;
using Tunar.ViewModels.Design;

namespace Tunar.App;

public sealed class App : Application, IDisposable
{
	AppServiceProvider? serviceProvider;
	IMainViewModel? mainViewModel;

	public static bool UseDesignMode { get; set; }

	public override void Initialize() => AvaloniaXamlLoader.Load(this);

	public override void OnFrameworkInitializationCompleted()
	{
		if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
		{
			mainViewModel = CreateMainViewModel();
			var mainWindow = new MainWindow(mainViewModel);
			desktop.MainWindow = mainWindow;
			desktop.Exit += OnExit;
		}

		base.OnFrameworkInitializationCompleted();
	}

	IMainViewModel CreateMainViewModel()
	{
		if (UseDesignMode)
		{
			return new DesignMainViewModel();
		}

		// TODO: wire Jab TunarViewModelsModule after merging viewmodel branch
		serviceProvider = new AppServiceProvider();
		return serviceProvider.GetService<IMainViewModel>();
	}

	void OnExit(object? sender, ControlledApplicationLifetimeExitEventArgs e)
		=> Dispose();

	public void Dispose()
	{
		if (UseDesignMode)
		{
			mainViewModel?.Dispose();
			mainViewModel = null;
		}

		serviceProvider?.Dispose();
		serviceProvider = null;
	}
}
