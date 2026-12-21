using System.Collections.Immutable;

using R3;

using Tunar.Models;

namespace Tunar.ViewModels.Abstractions;

public readonly record struct WaveformWindowRenameRequest(int WindowId, string Title);

public interface IMainViewModel : IDisposable
{
	IConnectionViewModel Connection { get; }
	IReadOnlyBindableReactiveProperty<bool> IsStreamingEnabled { get; }
	IReadOnlyBindableReactiveProperty<int> AllocatedStreamCount { get; }
	IReadOnlyBindableReactiveProperty<int> PausedStreamCount { get; }
	IReadOnlyBindableReactiveProperty<string?> StatusMessage { get; }
	IReadOnlyBindableReactiveProperty<ImmutableArray<WaveformWindowConfig>> WaveformWindows { get; }
	ReactiveCommand<Unit> ToggleStreamingCommand { get; }
	ReactiveCommand<Unit> ReleasePausedStreamsCommand { get; }
	ReactiveCommand<Unit> ClearStreamsCommand { get; }
	ReactiveCommand<string> SavePresetCommand { get; }
	ReactiveCommand<string> LoadPresetCommand { get; }
	ReactiveCommand<Unit> OpenPropertyWindowCommand { get; }
	ReactiveCommand<Unit> CreateWaveformWindowCommand { get; }
	ReactiveCommand<int> OpenWaveformWindowCommand { get; }
	ReactiveCommand<int> RemoveWaveformWindowCommand { get; }
	ReactiveCommand<WaveformWindowRenameRequest> RenameWaveformWindowCommand { get; }
	Observable<IPropertyWindowViewModel> PropertyWindowRequested { get; }
	Observable<IWaveformWindowViewModel> WaveformWindowRequested { get; }
}
