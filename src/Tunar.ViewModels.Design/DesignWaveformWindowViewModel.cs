using System.Collections.Immutable;

using R3;

using Tunar.Models;
using Tunar.ViewModels.Abstractions;

namespace Tunar.ViewModels.Design;

public sealed class DesignWaveformWindowViewModel : IWaveformWindowViewModel
{
	const uint SamplePeriodMs = 20;
	const uint SineStreamId = 1;
	const uint SquareStreamId = 2;
	const uint TriangleStreamId = 3;
	const uint DampedStreamId = 4;

	readonly BindableReactiveProperty<string> title;
	readonly BindableReactiveProperty<ImmutableArray<IWaveformSeriesViewModel>> series;
	readonly BindableReactiveProperty<bool> isPaused = new(false);
	readonly BindableReactiveProperty<bool> isTrackMode = new(true);
	readonly BindableReactiveProperty<bool> isRecording = new(false);
	readonly BindableReactiveProperty<int> recordedSampleCount = new(0);
	readonly Subject<StreamSample> samples = new();
	readonly Subject<Unit> cleared = new();
	readonly List<DesignWaveformSeriesViewModel> seriesItems;
	DisposableBag disposables;

	uint seq;
	uint elapsedMs;

	public DesignWaveformWindowViewModel()
		: this("Waveform", 1)
	{
	}

	public DesignWaveformWindowViewModel(
		string title,
		int windowId = 1)
	{
		WindowId = windowId;
		this.title = new BindableReactiveProperty<string>(title);
		seriesItems =
		[
			new DesignWaveformSeriesViewModel(
				SineStreamId,
				new PropertyRef(1, 6),
				"wave.out (sine)",
				SamplePeriodMs,
				RemoveSeries),
			new DesignWaveformSeriesViewModel(
				SquareStreamId,
				new PropertyRef(1, 1),
				"wave.ref (square)",
				SamplePeriodMs,
				RemoveSeries),
			new DesignWaveformSeriesViewModel(
				TriangleStreamId,
				new PropertyRef(1, 2),
				"wave.tri (triangle)",
				SamplePeriodMs,
				RemoveSeries),
			new DesignWaveformSeriesViewModel(
				DampedStreamId,
				new PropertyRef(1, 3),
				"wave.step (damped)",
				SamplePeriodMs,
				RemoveSeries),
		];
		series = new BindableReactiveProperty<ImmutableArray<IWaveformSeriesViewModel>>(
			[.. seriesItems.Cast<IWaveformSeriesViewModel>()]);

		TogglePauseCommand = new ReactiveCommand<Unit>();
		_ = TogglePauseCommand.Subscribe(_ => isPaused.Value = !isPaused.Value)
			.AddTo(ref disposables);

		ToggleTrackModeCommand = new ReactiveCommand<Unit>();
		_ = ToggleTrackModeCommand.Subscribe(_ => isTrackMode.Value = !isTrackMode.Value)
			.AddTo(ref disposables);

		SetTrackModeCommand = new ReactiveCommand<bool>();
		_ = SetTrackModeCommand.Subscribe(value => isTrackMode.Value = value)
			.AddTo(ref disposables);

		ClearCommand = new ReactiveCommand<Unit>();
		_ = ClearCommand.Subscribe(_ =>
		{
			recordedSampleCount.Value = 0;
			cleared.OnNext(Unit.Default);
		}).AddTo(ref disposables);

		ToggleRecordCommand = new ReactiveCommand<Unit>();
		_ = ToggleRecordCommand.Subscribe(_ => isRecording.Value = !isRecording.Value)
			.AddTo(ref disposables);

		ExportCsvCommand = new ReactiveCommand<string>();

		_ = Observable
			.Interval(TimeSpan.FromMilliseconds(SamplePeriodMs))
			.Subscribe(_ => EmitSamples())
			.AddTo(ref disposables);
	}

	public int WindowId { get; }

	public IReadOnlyBindableReactiveProperty<string> Title => title;

	public void SetTitle(string newTitle) => title.Value = newTitle;

	public IReadOnlyBindableReactiveProperty<ImmutableArray<IWaveformSeriesViewModel>> Series
		=> series;

	public IReadOnlyBindableReactiveProperty<bool> IsPaused => isPaused;

	public IReadOnlyBindableReactiveProperty<bool> IsTrackMode => isTrackMode;

	public IReadOnlyBindableReactiveProperty<bool> IsRecording => isRecording;

	public IReadOnlyBindableReactiveProperty<int> RecordedSampleCount => recordedSampleCount;

	public Observable<StreamSample> Samples => samples;

	public Observable<Unit> Cleared => cleared;

	public ReactiveCommand<Unit> TogglePauseCommand { get; }

	public ReactiveCommand<Unit> ToggleTrackModeCommand { get; }

	public ReactiveCommand<bool> SetTrackModeCommand { get; }

	public ReactiveCommand<Unit> ClearCommand { get; }

	public ReactiveCommand<Unit> ToggleRecordCommand { get; }

	public ReactiveCommand<string> ExportCsvCommand { get; }

	void EmitSamples()
	{
		if (isPaused.Value)
		{
			return;
		}

		elapsedMs += SamplePeriodMs;
		seq++;
		double t = elapsedMs / 1000.0;
		double hz = 1000.0 / SamplePeriodMs;

		float sine = (float)Math.Sin(2.0 * Math.PI * 1.0 * t);
		float square = Math.Sin(2.0 * Math.PI * 0.5 * t) >= 0.0 ? 1.0f : -1.0f;
		float triangle = (float)(2.0 / Math.PI * Math.Asin(Math.Sin(2.0 * Math.PI * 0.75 * t)));
		double cycle = t % 4.0;
		float damped = (float)(1.4 * Math.Exp(-cycle * 1.1) * Math.Sin(2.0 * Math.PI * 2.0 * cycle));

		foreach (var item in seriesItems)
		{
			float value = item.StreamId switch
			{
				SineStreamId => sine,
				SquareStreamId => square,
				TriangleStreamId => triangle,
				DampedStreamId => damped,
				_ => 0.0f,
			};
			var sample = new StreamSample(item.StreamId, seq, elapsedMs, value);
			item.UpdateStats(seq, 0, hz);
			samples.OnNext(sample);

			if (isRecording.Value)
			{
				recordedSampleCount.Value++;
			}
		}
	}

	void RemoveSeries(uint streamId)
	{
		var target = seriesItems.FirstOrDefault(s => s.StreamId == streamId);
		if (target is null)
		{
			return;
		}

		_ = seriesItems.Remove(target);
		target.Dispose();
		series.Value = [.. seriesItems.Cast<IWaveformSeriesViewModel>()];
	}

	public void Dispose()
	{
		disposables.Dispose();
		TogglePauseCommand.Dispose();
		ToggleTrackModeCommand.Dispose();
		SetTrackModeCommand.Dispose();
		ClearCommand.Dispose();
		ToggleRecordCommand.Dispose();
		ExportCsvCommand.Dispose();

		foreach (var item in seriesItems)
		{
			item.Dispose();
		}

		seriesItems.Clear();
		title.Dispose();
		series.Dispose();
		isPaused.Dispose();
		isTrackMode.Dispose();
		isRecording.Dispose();
		recordedSampleCount.Dispose();
		samples.Dispose();
		cleared.Dispose();
	}
}
