using System.Collections.Immutable;

using R3;

namespace Tunar.ViewModels.Abstractions;

public interface IMainViewModel : IDisposable
{
	IConnectionViewModel Connection { get; }
	IReadOnlyBindableReactiveProperty<ImmutableArray<InstanceViewModel>> Instances { get; }
	IReadOnlyBindableReactiveProperty<bool> IsStreamingEnabled { get; }
	IReadOnlyBindableReactiveProperty<bool> CanUndo { get; }
	IReadOnlyBindableReactiveProperty<bool> CanRedo { get; }
	IReadOnlyBindableReactiveProperty<string?> StatusMessage { get; }
	ReactiveCommand<Unit> DiscoverCommand { get; }
	ReactiveCommand<Unit> ToggleStreamingCommand { get; }
	ReactiveCommand<Unit> UndoCommand { get; }
	ReactiveCommand<Unit> RedoCommand { get; }
	ReactiveCommand<string> SavePresetCommand { get; }
	ReactiveCommand<string> LoadPresetCommand { get; }
	ReactiveCommand<Unit> OpenWaveformWindowCommand { get; }
	Observable<IWaveformWindowViewModel> WaveformWindowRequested { get; }
}
