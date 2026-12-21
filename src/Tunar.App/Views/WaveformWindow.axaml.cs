using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;

using R3;

using ScottPlot.Plottables;

using Tunar.Models;
using Tunar.ViewModels.Abstractions;
using Tunar.ViewModels.Resources;

using SpColor = ScottPlot.Color;

namespace Tunar.App.Views;

public partial class WaveformWindow : Window
{
	const int PaletteSize = 8;
	const int RefreshIntervalMs = 33;

	readonly IWaveformWindowViewModel viewModel = null!;
	readonly Dictionary<uint, DataLogger> loggers = [];
	readonly CompositeDisposable disposables = [];

	public WaveformWindow()
	{
		InitializeComponent();
	}

	public WaveformWindow(IWaveformWindowViewModel viewModel) : this()
	{
		this.viewModel = viewModel;
		DataContext = viewModel;

		var seriesLabelSubscriptions = new SerialDisposable().AddTo(disposables);

		_ = viewModel.Series
			.AsObservable()
			.ObserveOnUIThreadDispatcher()
			.Subscribe(series => ObserveSeriesLabels(series, seriesLabelSubscriptions))
			.AddTo(disposables);

		_ = viewModel.Samples
			.Chunk(TimeSpan.FromMilliseconds(RefreshIntervalMs))
			.ObserveOnUIThreadDispatcher()
			.Subscribe(ApplySampleBatch)
			.AddTo(disposables);

		_ = viewModel.Cleared
			.ObserveOnUIThreadDispatcher()
			.Subscribe(_ => ClearPlots())
			.AddTo(disposables);

		Closed += (_, _) => disposables.Dispose();
	}

	void ObserveSeriesLabels(
		System.Collections.Immutable.ImmutableArray<IWaveformSeriesViewModel> series,
		SerialDisposable seriesLabelSubscriptions)
	{
		var subs = new CompositeDisposable();
		foreach (var item in series)
		{
			uint streamId = item.StreamId;
			_ = item.Label
				.AsObservable()
				.ObserveOnUIThreadDispatcher()
				.Subscribe(label =>
				{
					if (loggers.TryGetValue(streamId, out var logger)
						&& !string.Equals(logger.LegendText, label, StringComparison.Ordinal))
					{
						logger.LegendText = label;
						PlotView.Refresh();
					}
				})
				.AddTo(subs);
		}

		seriesLabelSubscriptions.Disposable = subs;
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
			logger.LegendText = ResolveSeriesLabel(sample.StreamId);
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
		foreach (var item in viewModel.Series.Value)
		{
			if (item.StreamId == streamId)
			{
				return item.Label.Value;
			}
		}

		return $"Stream {streamId}";
	}

	async void OnExportCsvClick(object? sender, RoutedEventArgs e)
	{
		var file = await StorageProvider.SaveFilePickerAsync(
			new FilePickerSaveOptions
			{
				Title = Strings.ExportCsvTitle,
				SuggestedFileName = Strings.DefaultCsvName,
				DefaultExtension = "csv",
				FileTypeChoices =
				[
					new FilePickerFileType(Strings.CsvFileType)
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
}
