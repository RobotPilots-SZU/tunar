using R3;

using Tunar.Models;
using Tunar.ViewModels.Abstractions;

namespace Tunar.ViewModels.Design;

public sealed class DesignWaveformSeriesViewModel : IWaveformSeriesViewModel, IDisposable
{
	readonly BindableReactiveProperty<bool> enabled = new(true);
	readonly BindableReactiveProperty<StreamStats> stats;
	DisposableBag disposables;

	public DesignWaveformSeriesViewModel(
		uint streamId,
		PropertyRef target,
		string label,
		uint periodMs,
		Action<uint>? onRemove = null)
	{
		StreamId = streamId;
		Target = target;
		Label = label;
		PeriodMs = periodMs;
		stats = new BindableReactiveProperty<StreamStats>(new StreamStats(streamId, 0, 0, 0));

		RemoveCommand = new ReactiveCommand<Unit>();
		_ = RemoveCommand.Subscribe(_ =>
		{
			enabled.Value = false;
			onRemove?.Invoke(streamId);
		}).AddTo(ref disposables);
	}

	public uint StreamId { get; }

	public PropertyRef Target { get; }

	public string Label { get; }

	public uint PeriodMs { get; }

	public IReadOnlyBindableReactiveProperty<bool> Enabled => enabled;

	public IReadOnlyBindableReactiveProperty<StreamStats> Stats => stats;

	public ReactiveCommand<Unit> RemoveCommand { get; }

	public void UpdateStats(uint receivedCount, uint droppedCount, double estimatedHz)
		=> stats.Value = new StreamStats(StreamId, receivedCount, droppedCount, estimatedHz);

	public void Dispose()
	{
		disposables.Dispose();
		RemoveCommand.Dispose();
		enabled.Dispose();
		stats.Dispose();
	}
}
