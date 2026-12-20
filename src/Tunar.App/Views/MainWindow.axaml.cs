using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

using R3;

using Tunar.ViewModels.Abstractions;

namespace Tunar.App.Views;

public partial class MainWindow : Window
{
	readonly IMainViewModel? viewModel;
	IDisposable? waveformSubscription;

	public MainWindow()
	{
		InitializeComponent();
	}

	public MainWindow(IMainViewModel viewModel)
	{
		this.viewModel = viewModel;
		DataContext = viewModel;
		InitializeComponent();

		if (App.UseDesignMode)
		{
			Title = GetStringResource("String.App.TitleDesign", "Tunar (Design)");
		}

		waveformSubscription = viewModel.WaveformWindowRequested.Subscribe(
			waveformVm => Dispatcher.UIThread.Post(() => OpenWaveformWindow(waveformVm)));

		Closed += OnClosed;
	}

	static void OpenWaveformWindow(IWaveformWindowViewModel waveformVm)
	{
		var window = new WaveformWindow(waveformVm);
		window.Show();
	}

	async void OnSavePresetClick(object? sender, RoutedEventArgs e)
	{
		if (viewModel is null)
		{
			return;
		}

		string title = GetStringResource("String.Dialog.SavePresetTitle", "Save Preset");
		string defaultName = GetStringResource("String.Dialog.DefaultPresetName", "preset.json");
		string fileTypeName = GetStringResource("String.Dialog.JsonFileType", "JSON Preset");

		var file = await StorageProvider.SaveFilePickerAsync(
			new FilePickerSaveOptions
			{
				Title = title,
				SuggestedFileName = defaultName,
				DefaultExtension = "json",
				FileTypeChoices =
				[
					new FilePickerFileType(fileTypeName)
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
		if (viewModel is null)
		{
			return;
		}

		string title = GetStringResource("String.Dialog.LoadPresetTitle", "Load Preset");
		string fileTypeName = GetStringResource("String.Dialog.JsonFileType", "JSON Preset");

		var files = await StorageProvider.OpenFilePickerAsync(
			new FilePickerOpenOptions
			{
				Title = title,
				AllowMultiple = false,
				FileTypeFilter =
				[
					new FilePickerFileType(fileTypeName)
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

	void OnClosed(object? sender, EventArgs e)
	{
		waveformSubscription?.Dispose();
		waveformSubscription = null;
	}

	static string GetStringResource(string key, string fallback)
	{
		var app = Application.Current;
		return app is not null
			&& app.TryFindResource(key, app.ActualThemeVariant, out object? resource)
			&& resource is string text
			? text
			: fallback;
	}
}
