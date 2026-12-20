using System.Collections.Immutable;

using R3;

using Tunar.Models;

namespace Tunar.ViewModels.Abstractions;

public interface IMainViewModel : IDisposable
{
	IConnectionViewModel Connection { get; }
	IReadOnlyBindableReactiveProperty<bool> IsStreamingEnabled { get; }
	IReadOnlyBindableReactiveProperty<string?> StatusMessage { get; }
	IReadOnlyBindableReactiveProperty<ImmutableArray<WaveformWindowConfig>> WaveformWindows { get; }
	ReactiveCommand<Unit> ToggleStreamingCommand { get; }
	ReactiveCommand<string> SavePresetCommand { get; }
	ReactiveCommand<string> LoadPresetCommand { get; }
	ReactiveCommand<Unit> OpenPropertyWindowCommand { get; }
	ReactiveCommand<Unit> CreateWaveformWindowCommand { get; }
	ReactiveCommand<string> OpenWaveformWindowCommand { get; }
	ReactiveCommand<string> RemoveWaveformWindowCommand { get; }
	Observable<IPropertyWindowViewModel> PropertyWindowRequested { get; }
	Observable<IWaveformWindowViewModel> WaveformWindowRequested { get; }
}
