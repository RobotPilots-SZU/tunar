using System.Globalization;
using System.Text;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;

using R3;

using ScottPlot;
using ScottPlot.Interactivity;
using ScottPlot.Interactivity.UserActionResponses;
using ScottPlot.Plottables;

using Tunar.Models;
using Tunar.ViewModels;
using Tunar.ViewModels.Abstractions;
using Tunar.ViewModels.Resources;

using SpColor = ScottPlot.Color;

namespace Tunar.App.Views;

public partial class WaveformWindow : Window
{
	const int PaletteSize = 8;
	const int RefreshIntervalMs = 33;
	const double DefaultWindowSeconds = 5.0;
	const double VerticalPaddingFraction = 0.10;
	static readonly CompositeFormat StreamFallbackLabelFormat =
		CompositeFormat.Parse(Strings.StreamFallbackLabel);

	readonly IWaveformWindowViewModel viewModel = null!;
	readonly Dictionary<uint, SeriesPlotState> seriesStates = [];
	readonly CompositeDisposable disposables = [];
	bool hasInitializedAxes;
	double? latestX;

	public WaveformWindow()
	{
		InitializeComponent();
	}

	public WaveformWindow(IWaveformWindowViewModel viewModel) : this()
	{
		this.viewModel = viewModel;
		DataContext = viewModel;

		ConfigurePlotInteraction();

		var seriesLabelSubscriptions = new SerialDisposable().AddTo(disposables);

		_ = viewModel.Series
			.AsObservable()
			.ObserveOnUIThreadDispatcher()
			.Subscribe(series => ObserveSeriesLabels(series, seriesLabelSubscriptions))
			.AddTo(disposables);

		_ = viewModel.IsTrackMode
			.AsObservable()
			.ObserveOnUIThreadDispatcher()
			.Subscribe(OnTrackModeChanged)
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

	void ConfigurePlotInteraction()
	{
		if (PlotView.Plot.ZoomRectangle is ZoomRectangle zoomRect)
		{
			var accent = GetAccentColor();
			zoomRect.FillStyle.Color = accent.WithAlpha(60);
			zoomRect.LineStyle.Color = accent.WithAlpha(220);
		}

		var responses = PlotView.UserInputProcessor.UserActionResponses;
		for (int i = 0; i < responses.Count; i++)
		{
			if (responses[i] is MouseDragPan
				or MouseDragZoomRectangle
				or SingleClickAutoscale
				or KeyboardAutoscale)
			{
				responses[i] = new XRangeChangeNotifyingResponse(responses[i], ExitTrackMode);
			}
		}
	}

	void OnTrackModeChanged(bool isTracking)
	{
		if (isTracking && hasInitializedAxes && latestX is double x)
		{
			SnapToLatest(x);
			PlotView.Refresh();
		}
	}

	void ExitTrackMode()
	{
		if (viewModel.IsTrackMode.Value)
		{
			viewModel.SetTrackModeCommand.Execute(false);
		}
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
					if (seriesStates.TryGetValue(streamId, out var state)
						&& state.Segments.Count > 0
						&& !string.Equals(
							state.Segments[0].LegendText,
							label,
							StringComparison.Ordinal))
					{
						state.Segments[0].LegendText = label;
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

		bool addedValidSample = false;

		foreach (var sample in batch)
		{
			var state = GetOrCreateSeriesState(sample.StreamId);
			var (label, periodMs) = ResolveSeriesMetadata(sample.StreamId);
			if (state.Segments.Count > 0)
			{
				state.Segments[0].LegendText = label;
			}

			double x = sample.TimestampMs / 1000.0;
			double y = sample.Value.ToNumericDouble();

			if (!double.IsFinite(y))
			{
				state.Cursor = new WaveformSampleCursor(true, sample.Seq, sample.TimestampMs);
				state.CurrentSegment = null;
				state.NeedsNewSegment = true;
				continue;
			}

			bool startNew = state.NeedsNewSegment
				|| state.CurrentSegment is null
				|| WaveformGapPolicy.ShouldStartNewSegment(
					state.Cursor,
					sample.Seq,
					sample.TimestampMs,
					periodMs);

			if (startNew)
			{
				bool isFirstSegment = state.Segments.Count == 0;
				var segment = PlotView.Plot.Add.DataLogger();
				// Window controller owns axis limits so multi-series and manual zoom never fight
				segment.ManageAxisLimits = false;
				segment.Color = state.Color;
				segment.LegendText = isFirstSegment ? label : string.Empty;
				state.Segments.Add(segment);
				state.CurrentSegment = segment;
				state.NeedsNewSegment = false;
			}

			state.CurrentSegment!.Add(x, y);
			state.Cursor = new WaveformSampleCursor(true, sample.Seq, sample.TimestampMs);

			if (!latestX.HasValue || x > latestX.Value)
			{
				latestX = x;
			}

			addedValidSample = true;
		}

		if (addedValidSample && latestX is double maxX)
		{
			if (!hasInitializedAxes)
			{
				PlotView.Plot.Axes.SetLimitsX(maxX - DefaultWindowSeconds, maxX);
				ApplyInitialYLimits();
				hasInitializedAxes = true;
			}
			else if (viewModel.IsTrackMode.Value)
			{
				SnapToLatest(maxX);
			}
		}

		PlotView.Refresh();
	}

	void SnapToLatest(double maxX)
	{
		var current = PlotView.Plot.Axes.Bottom.Range;
		double span = current.Max - current.Min;
		if (!double.IsFinite(span) || span <= 0)
		{
			span = DefaultWindowSeconds;
		}

		PlotView.Plot.Axes.SetLimitsX(maxX - span, maxX);
	}

	void ApplyInitialYLimits()
	{
		double minY = double.PositiveInfinity;
		double maxY = double.NegativeInfinity;

		foreach (var state in seriesStates.Values)
		{
			foreach (var segment in state.Segments)
			{
				foreach (var coord in segment.Data.Coordinates)
				{
					if (!double.IsFinite(coord.Y))
					{
						continue;
					}

					minY = Math.Min(minY, coord.Y);
					maxY = Math.Max(maxY, coord.Y);
				}
			}
		}

		if (!double.IsFinite(minY) || !double.IsFinite(maxY))
		{
			return;
		}

		double ySpan = maxY - minY;
		double pad = ySpan > 0 ? ySpan * VerticalPaddingFraction : 1.0;
		PlotView.Plot.Axes.SetLimitsY(minY - pad, maxY + pad);
	}

	void ClearPlots()
	{
		foreach (var state in seriesStates.Values)
		{
			foreach (var segment in state.Segments)
			{
				PlotView.Plot.Remove(segment);
			}
		}

		seriesStates.Clear();
		hasInitializedAxes = false;
		latestX = null;
		PlotView.Refresh();
	}

	SeriesPlotState GetOrCreateSeriesState(uint streamId)
	{
		if (seriesStates.TryGetValue(streamId, out var existing))
		{
			return existing;
		}

		var created = new SeriesPlotState(GetSeriesColor(seriesStates.Count));
		seriesStates[streamId] = created;
		return created;
	}

	(string Label, uint PeriodMs) ResolveSeriesMetadata(uint streamId)
	{
		foreach (var item in viewModel.Series.Value)
		{
			if (item.StreamId == streamId)
			{
				return (item.Label.Value, item.PeriodMs);
			}
		}

		return (string.Format(
			CultureInfo.CurrentCulture,
			StreamFallbackLabelFormat,
			streamId), 0);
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
			&& resource is Avalonia.Media.Color c
			? new SpColor(c.R, c.G, c.B, c.A)
			: SpColor.FromHex("#2F81F7");
	}

	static SpColor GetAccentColor()
	{
		var app = Application.Current;
		return app is not null
			&& app.TryFindResource(
				"Brush.Accent.Primary",
				app.ActualThemeVariant,
				out object? resource)
			&& resource is ISolidColorBrush brush
			? new SpColor(
				brush.Color.R,
				brush.Color.G,
				brush.Color.B,
				brush.Color.A)
			: SpColor.FromHex("#1F6FEB");
	}

	sealed class SeriesPlotState(SpColor color)
	{
		public SpColor Color { get; } = color;
		public List<DataLogger> Segments { get; } = [];
		public DataLogger? CurrentSegment { get; set; }
		public WaveformSampleCursor Cursor { get; set; }
		public bool NeedsNewSegment { get; set; }
	}

	sealed class XRangeChangeNotifyingResponse(
		IUserActionResponse inner,
		Action onXRangeChanged) : IUserActionResponse
	{
		public void ResetState(IPlotControl plotControl) => inner.ResetState(plotControl);

		public ResponseInfo Execute(
			IPlotControl plotControl,
			IUserAction userInput,
			KeyboardState keys)
		{
			var before = plotControl.Plot.Axes.Bottom.Range;
			var info = inner.Execute(plotControl, userInput, keys);
			if (info.RefreshNeeded && plotControl.Plot.Axes.Bottom.Range != before)
			{
				onXRangeChanged();
			}

			return info;
		}
	}
}
