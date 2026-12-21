using System.Collections.Immutable;

using R3;

using Tunar.Models;

namespace Tunar.ViewModels.Abstractions;

public interface IWaveformSeriesViewModel
{
	uint StreamId { get; }
	PropertyRef Target { get; }
	IReadOnlyBindableReactiveProperty<string> Label { get; }
	uint PeriodMs { get; }
	IReadOnlyBindableReactiveProperty<bool> Enabled { get; }
	IReadOnlyBindableReactiveProperty<StreamStats> Stats { get; }
	ReactiveCommand<Unit> RemoveCommand { get; }
}

public interface IWaveformWindowViewModel : IDisposable
{
	int WindowId { get; }
	IReadOnlyBindableReactiveProperty<string> Title { get; }
	IReadOnlyBindableReactiveProperty<ImmutableArray<IWaveformSeriesViewModel>> Series { get; }
	IReadOnlyBindableReactiveProperty<bool> IsPaused { get; }
	IReadOnlyBindableReactiveProperty<bool> IsTrackMode { get; }
	IReadOnlyBindableReactiveProperty<bool> IsRecording { get; }
	IReadOnlyBindableReactiveProperty<int> RecordedSampleCount { get; }

	/// <summary>
	/// Active-series, pause-gated sample stream for imperative plot rendering (ScottPlot 5)
	/// </summary>
	Observable<StreamSample> Samples { get; }

	/// <summary>
	/// Fires when the plot view should clear rendered buffers
	/// </summary>
	Observable<Unit> Cleared { get; }

	ReactiveCommand<Unit> TogglePauseCommand { get; }
	ReactiveCommand<Unit> ToggleTrackModeCommand { get; }
	ReactiveCommand<bool> SetTrackModeCommand { get; }
	ReactiveCommand<Unit> ClearCommand { get; }
	ReactiveCommand<Unit> ToggleRecordCommand { get; }
	ReactiveCommand<string> ExportCsvCommand { get; }
}
