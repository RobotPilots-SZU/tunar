using System.Collections.Immutable;

using R3;

using Tunar.Core.Services;
using Tunar.Models;
using Tunar.ViewModels.Abstractions;

namespace Tunar.ViewModels;

public sealed class WaveformWindowViewModel : IWaveformWindowViewModel
{
	readonly ITuningService tuningService;
	readonly ICsvExportService csvExportService;
	readonly CompositeDisposable disposables = [];
	readonly Lock sync = new();
	readonly HashSet<uint> activeStreamIds = [];
	readonly Dictionary<uint, string> streamLabels = [];
	readonly List<StreamSample> recordedSamples = [];
	readonly BindableReactiveProperty<ImmutableArray<IWaveformSeriesViewModel>> series =
		new([]);
	readonly BindableReactiveProperty<int> recordedSampleCount = new(0);
	readonly Subject<StreamSample> samples = new();
	readonly Subject<Unit> cleared = new();

	public WaveformWindowViewModel(
		string title,
		ITuningService tuningService,
		ICsvExportService csvExportService,
		IEnumerable<(StreamConfig Config, string Label)>? initialSeries = null)
	{
		Title = title;
		this.tuningService = tuningService;
		this.csvExportService = csvExportService;

		_ = series.AddTo(disposables);
		_ = recordedSampleCount.AddTo(disposables);
		_ = samples.AddTo(disposables);
		_ = cleared.AddTo(disposables);

		TogglePauseCommand = new ReactiveCommand<Unit>().AddTo(disposables);
		IsPaused = TogglePauseCommand
			.Scan(false, static (paused, _) => !paused)
			.ToReadOnlyBindableReactiveProperty(false)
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

		if (initialSeries is not null)
		{
			foreach (var (config, label) in initialSeries)
			{
				AddSeries(config, label);
			}
		}

		_ = tuningService.StreamData
			.Subscribe(OnSampleReceived)
			.AddTo(disposables);
	}

	public string Title { get; }
	public IReadOnlyBindableReactiveProperty<ImmutableArray<IWaveformSeriesViewModel>>
		Series => series;
	public IReadOnlyBindableReactiveProperty<bool> IsPaused { get; }
	public IReadOnlyBindableReactiveProperty<bool> IsRecording { get; }
	public IReadOnlyBindableReactiveProperty<int> RecordedSampleCount => recordedSampleCount;
	public Observable<StreamSample> Samples => samples;
	public Observable<Unit> Cleared => cleared;
	public ReactiveCommand<Unit> TogglePauseCommand { get; }
	public ReactiveCommand<Unit> ClearCommand { get; }
	public ReactiveCommand<Unit> ToggleRecordCommand { get; }
	public ReactiveCommand<string> ExportCsvCommand { get; }

	public void AddSeries(StreamConfig config, string label)
	{
		var vm = new WaveformSeriesViewModel(config, label, tuningService, RemoveSeries);
		lock (sync)
		{
			_ = activeStreamIds.Add(config.StreamId);
			streamLabels[config.StreamId] = label;

			var current = series.Value;
			var builder = ImmutableArray.CreateBuilder<IWaveformSeriesViewModel>(
				current.Length + 1);
			foreach (var existing in current)
			{
				if (existing.StreamId == config.StreamId)
				{
					(existing as IDisposable)?.Dispose();
					continue;
				}

				builder.Add(existing);
			}

			builder.Add(vm);
			series.Value = builder.ToImmutable();
		}
	}

	public void RemoveSeries(IWaveformSeriesViewModel item)
	{
		bool removed;
		lock (sync)
		{
			removed = activeStreamIds.Remove(item.StreamId);
			_ = streamLabels.Remove(item.StreamId);

			var current = series.Value;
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

			if (removed)
			{
				series.Value = builder.ToImmutable();
			}
		}

		if (removed)
		{
			(item as IDisposable)?.Dispose();
		}
	}

	public void Dispose()
	{
		ImmutableArray<IWaveformSeriesViewModel> toDispose;
		lock (sync)
		{
			toDispose = series.Value;
			activeStreamIds.Clear();
			streamLabels.Clear();
			recordedSamples.Clear();
			series.Value = [];
		}

		foreach (var item in toDispose)
		{
			(item as IDisposable)?.Dispose();
		}

		disposables.Dispose();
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
			recordedSampleCount.Value = count;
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

		recordedSampleCount.Value = 0;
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
