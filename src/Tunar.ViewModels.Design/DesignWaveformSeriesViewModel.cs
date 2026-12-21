using R3;

using Tunar.Models;
using Tunar.ViewModels.Abstractions;

namespace Tunar.ViewModels.Design;

public sealed class DesignWaveformSeriesViewModel : IWaveformSeriesViewModel, IDisposable
{
	readonly BindableReactiveProperty<string> label = new(string.Empty);
	readonly BindableReactiveProperty<bool> enabled = new();
	readonly BindableReactiveProperty<StreamStats> stats = new();

	public uint StreamId { get; }

	public PropertyRef Target { get; }

	public IReadOnlyBindableReactiveProperty<string> Label => label;

	public uint PeriodMs { get; }

	public IReadOnlyBindableReactiveProperty<bool> Enabled => enabled;

	public IReadOnlyBindableReactiveProperty<StreamStats> Stats => stats;

	public ReactiveCommand<Unit> RemoveCommand { get; } = new();

	public void Dispose()
	{
		RemoveCommand.Dispose();
		label.Dispose();
		enabled.Dispose();
		stats.Dispose();
	}
}
