using System.Collections.Immutable;

using R3;

using Tunar.Core.Services;
using Tunar.Models;
using Tunar.ViewModels.Abstractions;

namespace Tunar.ViewModels;

public sealed class WaveformWindowViewModel : IWaveformWindowViewModel
{
	readonly ITuningService tuningService;
	readonly IStreamService streamService;
	readonly ICsvExportService csvExportService;
	readonly WaveformWindowRegistry windowRegistry;
	readonly StreamSessionService streamSession;
	readonly MappingStoreService mappingStore;
	readonly WorkspaceSignals signals;
	readonly CompositeDisposable disposables = [];
	readonly Lock sync = new();
	readonly HashSet<uint> activeStreamIds = [];
	readonly Dictionary<uint, string> streamLabels = [];
	readonly List<StreamSample> recordedSamples = [];
	readonly Subject<string> titleStream = new();
	readonly Subject<ImmutableArray<IWaveformSeriesViewModel>> seriesStream = new();
	readonly Subject<int> recordedSampleCountStream = new();
	readonly Subject<StreamSample> samples = new();
	readonly Subject<Unit> cleared = new();
	readonly Subject<IWaveformSeriesViewModel> removeSeriesRequested = new();
	bool initialized;

	public WaveformWindowViewModel(
		ITuningService tuningService,
		IStreamService streamService,
		ICsvExportService csvExportService,
		WaveformWindowRegistry windowRegistry,
		StreamSessionService streamSession,
		MappingStoreService mappingStore,
		WorkspaceSignals signals)
	{
		this.tuningService = tuningService;
		this.streamService = streamService;
		this.csvExportService = csvExportService;
		this.windowRegistry = windowRegistry;
		this.streamSession = streamSession;
		this.mappingStore = mappingStore;
		this.signals = signals;

		_ = titleStream.AddTo(disposables);
		_ = seriesStream.AddTo(disposables);
		_ = recordedSampleCountStream.AddTo(disposables);
		_ = samples.AddTo(disposables);
		_ = cleared.AddTo(disposables);
		_ = removeSeriesRequested.AddTo(disposables);

		Title = titleStream
			.ToReadOnlyBindableReactiveProperty(string.Empty)
			.AddTo(disposables);

		Series = seriesStream
			.ToReadOnlyBindableReactiveProperty([])
			.AddTo(disposables);

		RecordedSampleCount = recordedSampleCountStream
			.ToReadOnlyBindableReactiveProperty(0)
			.AddTo(disposables);

		TogglePauseCommand = new ReactiveCommand<Unit>().AddTo(disposables);
		IsPaused = TogglePauseCommand
			.Scan(false, static (paused, _) => !paused)
			.ToReadOnlyBindableReactiveProperty(false)
			.AddTo(disposables);

		ToggleTrackModeCommand = new ReactiveCommand<Unit>().AddTo(disposables);
		SetTrackModeCommand = new ReactiveCommand<bool>().AddTo(disposables);
		IsTrackMode = Observable
			.Merge(
				ToggleTrackModeCommand.Select(static _ => (bool?)null), // null 表示切换. 懒得开枚举了
				SetTrackModeCommand.Select(static value => (bool?)value))
			.Scan(true, static (tracking, next) => next ?? !tracking)
			.ToReadOnlyBindableReactiveProperty(true)
			.AddTo(disposables);

		ToggleRecordCommand = new ReactiveCommand<Unit>().AddTo(disposables);
		IsRecording = ToggleRecordCommand
			.Scan(false, static (recording, _) => !recording)
			.ToReadOnlyBindableReactiveProperty(false)
			.AddTo(disposables);

		ClearCommand = new ReactiveCommand<Unit>().AddTo(disposables);
		_ = ClearCommand.Subscribe(_ => Clear()).AddTo(disposables);

		ExportCsvCommand = new ReactiveCommand<string>().AddTo(disposables);
		_ = ExportCsvCommand
			.SubscribeAwait(ExportCsvAsync, AwaitOperation.Drop)
			.AddTo(disposables);

		_ = removeSeriesRequested
			.SubscribeAwait(RemoveSeriesAsync, AwaitOperation.Sequential)
			.AddTo(disposables);
	}

	public int WindowId { get; private set; }
	public IReadOnlyBindableReactiveProperty<string> Title { get; }
	public IReadOnlyBindableReactiveProperty<ImmutableArray<IWaveformSeriesViewModel>> Series
	{ get; }
	public IReadOnlyBindableReactiveProperty<bool> IsPaused { get; }
	public IReadOnlyBindableReactiveProperty<bool> IsTrackMode { get; }
	public IReadOnlyBindableReactiveProperty<bool> IsRecording { get; }
	public IReadOnlyBindableReactiveProperty<int> RecordedSampleCount { get; }
	public Observable<StreamSample> Samples => samples;
	public Observable<Unit> Cleared => cleared;
	public ReactiveCommand<Unit> TogglePauseCommand { get; }
	public ReactiveCommand<Unit> ToggleTrackModeCommand { get; }
	public ReactiveCommand<bool> SetTrackModeCommand { get; }
	public ReactiveCommand<Unit> ClearCommand { get; }
	public ReactiveCommand<Unit> ToggleRecordCommand { get; }
	public ReactiveCommand<string> ExportCsvCommand { get; }

	public WaveformWindowViewModel Initialize(
		WaveformWindowConfig config,
		IEnumerable<(StreamConfig Config, string Label)>? initialSeries = null)
	{
		if (initialized)
		{
			throw new InvalidOperationException("WaveformWindowViewModel is already initialized");
		}

		initialized = true;
		WindowId = config.Id;
		titleStream.OnNext(config.Title);

		var seed = initialSeries ?? streamSession.ResolveSeriesForWindow(config.Id);
		SyncSeries(seed);

		_ = windowRegistry.WaveformWindowsChanged
			.Select(list => list.FirstOrDefault(w => w.Id == WindowId)?.Title)
			.Where(static title => !string.IsNullOrEmpty(title))
			.Select(static title => title!)
			.Subscribe(titleStream.OnNext)
			.AddTo(disposables);

		_ = streamSession.StreamsChanged
			.Subscribe(_ => SyncSeries(streamSession.ResolveSeriesForWindow(WindowId)))
			.AddTo(disposables);

		_ = tuningService.StreamData
			.Subscribe(OnSampleReceived)
			.AddTo(disposables);

		return this;
	}

	public void Dispose()
	{
		ImmutableArray<IWaveformSeriesViewModel> toDispose;
		lock (sync)
		{
			toDispose = Series.Value;
			activeStreamIds.Clear();
			streamLabels.Clear();
			recordedSamples.Clear();
		}

		foreach (var item in toDispose)
		{
			(item as IDisposable)?.Dispose();
		}

		disposables.Dispose();
	}

	void SyncSeries(IEnumerable<(StreamConfig Config, string Label)> targetSeries)
	{
		var list = targetSeries.ToList();
		var targetIds = list.Select(static item => item.Config.StreamId).ToHashSet();

		List<IWaveformSeriesViewModel> toDispose = [];
		ImmutableArray<IWaveformSeriesViewModel> nextSeries;
		lock (sync)
		{
			activeStreamIds.Clear();
			streamLabels.Clear();

			var existingById = Series.Value.ToDictionary(static item => item.StreamId);
			var builder = ImmutableArray.CreateBuilder<IWaveformSeriesViewModel>(list.Count);

			foreach (var (config, label) in list)
			{
				if (config.Enabled)
				{
					_ = activeStreamIds.Add(config.StreamId);
				}

				streamLabels[config.StreamId] = label;

				if (existingById.TryGetValue(config.StreamId, out var existing)
					&& existing.PeriodMs == config.PeriodMs
					&& existing.Target == config.Target
					&& existing.Enabled.Value == config.Enabled)
				{
					builder.Add(existing);
					continue;
				}

				if (existing is not null)
				{
					toDispose.Add(existing);
				}

				builder.Add(new WaveformSeriesViewModel(
					config,
					label,
					tuningService,
					mappingStore,
					RemoveSeries));
			}

			foreach (var (id, existing) in existingById)
			{
				if (!targetIds.Contains(id))
				{
					toDispose.Add(existing);
				}
			}

			nextSeries = builder.ToImmutable();
		}

		seriesStream.OnNext(nextSeries);
		foreach (var item in toDispose)
		{
			(item as IDisposable)?.Dispose();
		}
	}

	void RemoveSeries(IWaveformSeriesViewModel item) => removeSeriesRequested.OnNext(item);

	async ValueTask RemoveSeriesAsync(
		IWaveformSeriesViewModel item,
		CancellationToken cancellationToken)
	{
		try
		{
			_ = await streamService
				.ReleaseStreamAsync(item.StreamId, cancellationToken)
				.ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
			return;
		}
		catch (Exception ex)
		{
			signals.NotifyStatus(ex.Message);
			return;
		}

		RemoveSeriesLocally(item);
	}

	void RemoveSeriesLocally(IWaveformSeriesViewModel item)
	{
		bool removed;
		ImmutableArray<IWaveformSeriesViewModel> nextSeries;
		lock (sync)
		{
			removed = activeStreamIds.Remove(item.StreamId);
			_ = streamLabels.Remove(item.StreamId);

			var current = Series.Value;
			var builder = ImmutableArray.CreateBuilder<IWaveformSeriesViewModel>(
				current.Length);
			foreach (var existing in current)
			{
				if (ReferenceEquals(existing, item) || existing.StreamId == item.StreamId)
				{
					removed = true;
					continue;
				}

				builder.Add(existing);
			}

			nextSeries = builder.ToImmutable();
		}

		if (removed)
		{
			seriesStream.OnNext(nextSeries);
			(item as IDisposable)?.Dispose();
		}
	}

	void OnSampleReceived(StreamSample sample)
	{
		bool shouldEmit;
		int? newCount = null;
		lock (sync)
		{
			if (!activeStreamIds.Contains(sample.StreamId))
			{
				return;
			}

			if (IsRecording.Value)
			{
				recordedSamples.Add(sample);
				newCount = recordedSamples.Count;
			}

			shouldEmit = !IsPaused.Value;
		}

		if (newCount is int count)
		{
			recordedSampleCountStream.OnNext(count);
		}

		if (shouldEmit)
		{
			samples.OnNext(sample);
		}
	}

	void Clear()
	{
		lock (sync)
		{
			recordedSamples.Clear();
		}

		recordedSampleCountStream.OnNext(0);
		cleared.OnNext(Unit.Default);
	}

	async ValueTask ExportCsvAsync(string filePath, CancellationToken cancellationToken)
	{
		if (string.IsNullOrWhiteSpace(filePath))
		{
			return;
		}

		StreamSample[] snapshotSamples;
		Dictionary<uint, string> snapshotNames;
		lock (sync)
		{
			snapshotSamples = [.. recordedSamples];
			snapshotNames = streamLabels.ToDictionary();
		}

		try
		{
			await csvExportService
				.ExportSamplesAsync(filePath, snapshotSamples, snapshotNames, cancellationToken)
				.ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
		}
	}
}
