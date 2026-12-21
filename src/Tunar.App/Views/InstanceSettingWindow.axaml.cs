using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;

using R3;

using Tunar.ViewModels.Abstractions;
using Tunar.ViewModels.Resources;

namespace Tunar.App.Views;

public partial class InstanceSettingWindow : Window
{
	readonly CompositeDisposable disposables = [];

	public InstanceSettingWindow()
	{
		InitializeComponent();
	}

	public InstanceSettingWindow(IInstanceSettingViewModel viewModel) : this()
	{
		DataContext = viewModel;
		_ = viewModel.AddTo(disposables);

		if (App.UseDesignMode)
		{
			Title = Strings.InstanceSettingTitleDesign;
		}

		_ = viewModel.Saved
			.Subscribe(_ => Dispatcher.UIThread.Post(Close))
			.AddTo(disposables);

		Closed += (_, _) => disposables.Dispose();
	}

	void OnCancelClick(object? sender, RoutedEventArgs e) => Close();
}
