using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

using R3;

using Tunar.Models;
using Tunar.ViewModels.Abstractions;
using Tunar.ViewModels.Resources;

namespace Tunar.App.Views;

public partial class MainWindow : Window
{
	readonly IMainViewModel viewModel = null!;
	readonly Dictionary<int, Window> openWaveformWindows = [];
	readonly CompositeDisposable disposables = [];
	Window? openPropertyWindow;

	public MainWindow()
	{
		InitializeComponent();
	}

	public MainWindow(IMainViewModel viewModel) : this()
	{
		this.viewModel = viewModel;
		DataContext = viewModel;

		if (App.UseDesignMode)
		{
			Title = Strings.AppTitleDesign;
		}

		_ = viewModel.PropertyWindowRequested
			.Subscribe(propertyVm => Dispatcher.UIThread.Post(() => ShowPropertyWindow(propertyVm)))
			.AddTo(disposables);

		_ = viewModel.WaveformWindowRequested
			.Subscribe(waveformVm => Dispatcher.UIThread.Post(() => ShowWaveformWindow(waveformVm)))
			.AddTo(disposables);

		Closed += (_, _) => disposables.Dispose();
	}

	void ShowPropertyWindow(IPropertyWindowViewModel propertyVm)
	{
		if (openPropertyWindow is not null)
		{
			openPropertyWindow.Activate();
			return;
		}

		var window = new PropertyWindow(propertyVm);
		var handle = TrackChildWindow(
			window,
			() => openPropertyWindow = window,
			() => openPropertyWindow = null);
		_ = handle.AddTo(disposables);
		window.Show();
	}

	void ShowWaveformWindow(IWaveformWindowViewModel waveformVm)
	{
		if (openWaveformWindows.TryGetValue(waveformVm.WindowId, out var existing))
		{
			existing.Activate();
			return;
		}

		var window = new WaveformWindow(waveformVm);
		var handle = TrackChildWindow(
			window,
			() => openWaveformWindows[waveformVm.WindowId] = window,
			() => _ = openWaveformWindows.Remove(waveformVm.WindowId));
		_ = handle.AddTo(disposables);
		window.Show();
	}

	static IDisposable TrackChildWindow(Window window, Action register, Action unregister)
	{
		register();
		var registration = Disposable.Create(() =>
		{
			unregister();
			window.Close();
		});
		window.Closed += (_, _) => registration.Dispose();
		return registration;
	}

	void OnNewWaveformClick(object? sender, RoutedEventArgs e)
	{
		viewModel.CreateWaveformWindowCommand.Execute(Unit.Default);
		_ = Dispatcher.UIThread.InvokeAsync(
			() =>
			{
				int count = WaveformItems.ItemCount;
				if (count > 0
					&& WaveformItems.ContainerFromIndex(count - 1) is { } container)
				{
					var textBox = Avalonia.VisualTree.VisualExtensions
						.FindDescendantOfType<TextBox>(container);
					if (textBox is not null)
					{
						_ = textBox.Focus();
						textBox.SelectAll();
					}
				}
			},
			DispatcherPriority.Loaded);
	}

	void OnOpenWaveformItemClick(object? sender, RoutedEventArgs e)
	{
		if (sender is Button { DataContext: WaveformWindowConfig config })
		{
			viewModel.OpenWaveformWindowCommand.Execute(config.Id);
		}
	}

	void OnRenameWaveformLostFocus(object? sender, RoutedEventArgs e)
	{
		if (sender is TextBox { DataContext: WaveformWindowConfig config, Text: string text })
		{
			SubmitWaveformRename(config, text);
		}
	}

	void OnRenameWaveformKeyDown(object? sender, Avalonia.Input.KeyEventArgs e)
	{
		if (e.Key == Avalonia.Input.Key.Enter
			&& sender is TextBox { DataContext: WaveformWindowConfig config, Text: string text })
		{
			SubmitWaveformRename(config, text);
		}
	}

	void SubmitWaveformRename(WaveformWindowConfig config, string rawText)
	{
		string trimmed = rawText.Trim();
		if (string.IsNullOrEmpty(trimmed)
			|| string.Equals(trimmed, config.Title, StringComparison.Ordinal))
		{
			return;
		}

		int id = config.Id;
		Dispatcher.UIThread.Post(() =>
			viewModel.RenameWaveformWindowCommand.Execute(
				new WaveformWindowRenameRequest(id, trimmed)));
	}

	void OnRemoveWaveformItemClick(object? sender, RoutedEventArgs e)
	{
		if (sender is not Button { DataContext: WaveformWindowConfig config })
		{
			return;
		}

		if (openWaveformWindows.Remove(config.Id, out var window))
		{
			window.Close();
		}

		viewModel.RemoveWaveformWindowCommand.Execute(config.Id);
	}

	async void OnSavePresetClick(object? sender, RoutedEventArgs e)
	{
		var file = await StorageProvider.SaveFilePickerAsync(
			new FilePickerSaveOptions
			{
				Title = Strings.SavePresetTitle,
				SuggestedFileName = Strings.DefaultPresetName,
				DefaultExtension = "json",
				FileTypeChoices =
				[
					new FilePickerFileType(Strings.JsonFileType)
					{
						Patterns = ["*.json"],
					},
				],
			});

		string? path = file?.TryGetLocalPath();
		if (!string.IsNullOrEmpty(path))
		{
			viewModel.SavePresetCommand.Execute(path);
		}
	}

	async void OnLoadPresetClick(object? sender, RoutedEventArgs e)
	{
		var files = await StorageProvider.OpenFilePickerAsync(
			new FilePickerOpenOptions
			{
				Title = Strings.LoadPresetTitle,
				AllowMultiple = false,
				FileTypeFilter =
				[
					new FilePickerFileType(Strings.JsonFileType)
					{
						Patterns = ["*.json"],
					},
				],
			});

		string? path = files.Count > 0 ? files[0].TryGetLocalPath() : null;
		if (!string.IsNullOrEmpty(path))
		{
			viewModel.LoadPresetCommand.Execute(path);
		}
	}
}
