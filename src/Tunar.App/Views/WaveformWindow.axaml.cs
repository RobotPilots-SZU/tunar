using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;

using R3;

using ScottPlot.Plottables;

using Tunar.Models;
using Tunar.ViewModels.Abstractions;

using SpColor = ScottPlot.Color;

namespace Tunar.App.Views;

public partial class WaveformWindow : Window
{
	const int PaletteSize = 8;
	const int RefreshIntervalMs = 33;

	readonly IWaveformWindowViewModel? viewModel;
	readonly Dictionary<uint, DataLogger> loggers = [];
	DisposableBag disposables;

	public WaveformWindow()
	{
		InitializeComponent();
	}

	public WaveformWindow(IWaveformWindowViewModel viewModel)
	{
		this.viewModel = viewModel;
		DataContext = viewModel;
		InitializeComponent();

		_ = viewModel.Samples
			.Chunk(TimeSpan.FromMilliseconds(RefreshIntervalMs))
			.ObserveOnUIThreadDispatcher()
			.Subscribe(ApplySampleBatch)
			.AddTo(ref disposables);

		_ = viewModel.Cleared
			.ObserveOnUIThreadDispatcher()
			.Subscribe(_ => ClearPlots())
			.AddTo(ref disposables);

		Closed += OnClosed;
	}

	void ApplySampleBatch(StreamSample[] batch)
	{
		if (batch.Length == 0)
		{
			return;
		}

		foreach (var sample in batch)
		{
			var logger = GetOrCreateLogger(sample.StreamId);
			double x = sample.TimestampMs / 1000.0;
			double y = sample.Value.ToNumericDouble();
			logger.Add(x, y);
		}

		PlotView.Refresh();
	}

	void ClearPlots()
	{
		foreach (var logger in loggers.Values)
		{
			logger.Clear();
		}

		PlotView.Refresh();
	}

	DataLogger GetOrCreateLogger(uint streamId)
	{
		if (loggers.TryGetValue(streamId, out var existing))
		{
			return existing;
		}

		var logger = PlotView.Plot.Add.DataLogger();
		logger.ManageAxisLimits = true;
		logger.Color = GetSeriesColor(loggers.Count);
		logger.LegendText = ResolveSeriesLabel(streamId);
		loggers[streamId] = logger;
		return logger;
	}

	string ResolveSeriesLabel(uint streamId)
	{
		if (viewModel is not null)
		{
			foreach (var item in viewModel.Series.Value)
			{
				if (item.StreamId == streamId)
				{
					return item.Label;
				}
			}
		}

		return $"Stream {streamId}";
	}

	async void OnExportCsvClick(object? sender, RoutedEventArgs e)
	{
		if (viewModel is null)
		{
			return;
		}

		string title = GetStringResource("String.Dialog.ExportCsvTitle", "Export Waveform CSV");
		string defaultName = GetStringResource("String.Dialog.DefaultCsvName", "waveform.csv");
		string fileTypeName = GetStringResource("String.Dialog.CsvFileType", "CSV File");

		var file = await StorageProvider.SaveFilePickerAsync(
			new FilePickerSaveOptions
			{
				Title = title,
				SuggestedFileName = defaultName,
				DefaultExtension = "csv",
				FileTypeChoices =
				[
					new FilePickerFileType(fileTypeName)
					{
						Patterns = ["*.csv"],
					},
				],
			});

		string? path = file?.TryGetLocalPath();
		if (!string.IsNullOrEmpty(path))
		{
			viewModel.ExportCsvCommand.Execute(path);
		}
	}

	void OnClosed(object? sender, EventArgs e)
	{
		disposables.Dispose();
		viewModel?.Dispose();
	}

	static SpColor GetSeriesColor(int index)
	{
		string key = $"Color.Stream.Palette.{index % PaletteSize}";
		var app = Application.Current;
		return app is not null
			&& app.TryFindResource(key, app.ActualThemeVariant, out object? resource)
			&& resource is Color c
			? new SpColor(c.R, c.G, c.B, c.A)
			: SpColor.FromHex("#2F81F7");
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
