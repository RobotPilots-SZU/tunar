using System.Collections.Immutable;

using R3;

using Tunar.Models;
using Tunar.ViewModels.Abstractions;

namespace Tunar.ViewModels.Design;

public sealed class DesignWaveformWindowViewModel : IWaveformWindowViewModel
{
	readonly BindableReactiveProperty<string> title = new(string.Empty);
	readonly BindableReactiveProperty<ImmutableArray<IWaveformSeriesViewModel>> series = new([]);
	readonly BindableReactiveProperty<bool> isPaused = new();
	readonly BindableReactiveProperty<bool> isTrackMode = new();
	readonly BindableReactiveProperty<bool> isRecording = new();
	readonly BindableReactiveProperty<int> recordedSampleCount = new();

	public int WindowId { get; }

	public IReadOnlyBindableReactiveProperty<string> Title => title;

	public IReadOnlyBindableReactiveProperty<ImmutableArray<IWaveformSeriesViewModel>> Series
		=> series;

	public IReadOnlyBindableReactiveProperty<bool> IsPaused => isPaused;

	public IReadOnlyBindableReactiveProperty<bool> IsTrackMode => isTrackMode;

	public IReadOnlyBindableReactiveProperty<bool> IsRecording => isRecording;

	public IReadOnlyBindableReactiveProperty<int> RecordedSampleCount => recordedSampleCount;

	public Observable<StreamSample> Samples => Observable.Empty<StreamSample>();

	public Observable<Unit> Cleared => Observable.Empty<Unit>();

	public ReactiveCommand<Unit> TogglePauseCommand { get; } = new();

	public ReactiveCommand<Unit> ToggleTrackModeCommand { get; } = new();

	public ReactiveCommand<bool> SetTrackModeCommand { get; } = new();

	public ReactiveCommand<Unit> ClearCommand { get; } = new();

	public ReactiveCommand<Unit> ToggleRecordCommand { get; } = new();

	public ReactiveCommand<string> ExportCsvCommand { get; } = new();

	public void Dispose()
	{
		TogglePauseCommand.Dispose();
		ToggleTrackModeCommand.Dispose();
		SetTrackModeCommand.Dispose();
		ClearCommand.Dispose();
		ToggleRecordCommand.Dispose();
		ExportCsvCommand.Dispose();
		title.Dispose();
		series.Dispose();
		isPaused.Dispose();
		isTrackMode.Dispose();
		isRecording.Dispose();
		recordedSampleCount.Dispose();
	}
}
