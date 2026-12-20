using R3;

using Tunar.Core.Services;
using Tunar.Models;
using Tunar.ViewModels.Abstractions;

namespace Tunar.ViewModels;

public sealed class WaveformSeriesViewModel : IWaveformSeriesViewModel, IDisposable
{
	readonly CompositeDisposable disposables = [];

	public WaveformSeriesViewModel(
		StreamConfig config,
		string label,
		ITuningService tuningService,
		Action<IWaveformSeriesViewModel> onRemove)
	{
		StreamId = config.StreamId;
		Target = config.Target;
		Label = label;
		PeriodMs = config.PeriodMs;

		Enabled = Observable
			.Return(config.Enabled)
			.ToReadOnlyBindableReactiveProperty(config.Enabled)
			.AddTo(disposables);

		Stats = tuningService.StreamStats
			.Where(s => s.StreamId == StreamId)
			.ToReadOnlyBindableReactiveProperty(new StreamStats(config.StreamId, 0, 0, 0))
			.AddTo(disposables);

		RemoveCommand = new ReactiveCommand<Unit>().AddTo(disposables);
		_ = RemoveCommand.Subscribe(_ => onRemove(this)).AddTo(disposables);
	}

	public uint StreamId { get; }
	public PropertyRef Target { get; }
	public string Label { get; }
	public uint PeriodMs { get; }
	public IReadOnlyBindableReactiveProperty<bool> Enabled { get; }
	public IReadOnlyBindableReactiveProperty<StreamStats> Stats { get; }
	public ReactiveCommand<Unit> RemoveCommand { get; }

	public void Dispose() => disposables.Dispose();
}
