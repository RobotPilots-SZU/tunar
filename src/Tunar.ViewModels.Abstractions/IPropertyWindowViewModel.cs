using System.Collections.Immutable;

using R3;

using Tunar.Models;

namespace Tunar.ViewModels.Abstractions;

public interface IPropertyWindowViewModel : IDisposable
{
	IReadOnlyBindableReactiveProperty<ImmutableArray<InstanceViewModel>> Instances { get; }
	IReadOnlyBindableReactiveProperty<ImmutableArray<WaveformWindowConfig>> AvailableWaveformWindows { get; }
	IReadOnlyBindableReactiveProperty<ImmutableArray<string>> AvailableWaveformWindowIds { get; }
	IReadOnlyBindableReactiveProperty<bool> CanUndo { get; }
	IReadOnlyBindableReactiveProperty<bool> CanRedo { get; }
	IReadOnlyBindableReactiveProperty<string?> StatusMessage { get; }
	ReactiveCommand<Unit> DiscoverCommand { get; }
	ReactiveCommand<Unit> UndoCommand { get; }
	ReactiveCommand<Unit> RedoCommand { get; }
}
