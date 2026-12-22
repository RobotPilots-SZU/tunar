using System.Collections.Immutable;

using R3;

using Tunar.Models;

namespace Tunar.ViewModels.Abstractions;

public interface IWaveformWindowItemViewModel
{
	int Id { get; }
	BindableReactiveProperty<string> Title { get; }
	IReadOnlyBindableReactiveProperty<int> StreamCount { get; }
}

public interface IMainViewModel : IDisposable
{
	IConnectionViewModel Connection { get; }
	IReadOnlyBindableReactiveProperty<bool> IsStreamingEnabled { get; }
	IReadOnlyBindableReactiveProperty<int> AllocatedStreamCount { get; }
	IReadOnlyBindableReactiveProperty<int> PausedStreamCount { get; }
	IReadOnlyBindableReactiveProperty<string?> StatusMessage { get; }
	IReadOnlyBindableReactiveProperty<ImmutableArray<IWaveformWindowItemViewModel>> WaveformWindows
	{ get; }
	ReactiveCommand<Unit> ToggleStreamingCommand { get; }
	ReactiveCommand<Unit> ReleasePausedStreamsCommand { get; }
	ReactiveCommand<Unit> ClearStreamsCommand { get; }
	ReactiveCommand<string> SavePresetCommand { get; }
	ReactiveCommand<string> LoadPresetCommand { get; }
	ReactiveCommand<Unit> OpenPropertyWindowCommand { get; }
	ReactiveCommand<Unit> CreateWaveformWindowCommand { get; }
	ReactiveCommand<int> OpenWaveformWindowCommand { get; }
	ReactiveCommand<int> RemoveWaveformWindowCommand { get; }
	Observable<IPropertyWindowViewModel> PropertyWindowRequested { get; }
	Observable<IWaveformWindowViewModel> WaveformWindowRequested { get; }
}
