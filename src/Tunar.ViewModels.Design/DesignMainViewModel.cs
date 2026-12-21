using System.Collections.Immutable;

using R3;

using Tunar.Models;
using Tunar.ViewModels.Abstractions;

namespace Tunar.ViewModels.Design;

public sealed class DesignMainViewModel : IMainViewModel
{
	readonly DesignConnectionViewModel connection = new();
	readonly BindableReactiveProperty<bool> isStreamingEnabled = new();
	readonly BindableReactiveProperty<int> allocatedStreamCount = new();
	readonly BindableReactiveProperty<int> pausedStreamCount = new();
	readonly BindableReactiveProperty<string?> statusMessage = new();
	readonly BindableReactiveProperty<ImmutableArray<WaveformWindowConfig>> waveformWindows =
		new([]);

	public IConnectionViewModel Connection => connection;

	public IReadOnlyBindableReactiveProperty<bool> IsStreamingEnabled => isStreamingEnabled;

	public IReadOnlyBindableReactiveProperty<int> AllocatedStreamCount => allocatedStreamCount;

	public IReadOnlyBindableReactiveProperty<int> PausedStreamCount => pausedStreamCount;

	public IReadOnlyBindableReactiveProperty<string?> StatusMessage => statusMessage;

	public IReadOnlyBindableReactiveProperty<ImmutableArray<WaveformWindowConfig>>
		WaveformWindows => waveformWindows;

	public ReactiveCommand<Unit> ToggleStreamingCommand { get; } = new();

	public ReactiveCommand<Unit> ReleasePausedStreamsCommand { get; } = new();

	public ReactiveCommand<Unit> ClearStreamsCommand { get; } = new();

	public ReactiveCommand<string> SavePresetCommand { get; } = new();

	public ReactiveCommand<string> LoadPresetCommand { get; } = new();

	public ReactiveCommand<Unit> OpenPropertyWindowCommand { get; } = new();

	public ReactiveCommand<Unit> CreateWaveformWindowCommand { get; } = new();

	public ReactiveCommand<int> OpenWaveformWindowCommand { get; } = new();

	public ReactiveCommand<int> RemoveWaveformWindowCommand { get; } = new();

	public ReactiveCommand<WaveformWindowRenameRequest> RenameWaveformWindowCommand { get; } =
		new();

	public Observable<IPropertyWindowViewModel> PropertyWindowRequested
		=> Observable.Empty<IPropertyWindowViewModel>();

	public Observable<IWaveformWindowViewModel> WaveformWindowRequested
		=> Observable.Empty<IWaveformWindowViewModel>();

	public void Dispose()
	{
		ToggleStreamingCommand.Dispose();
		ReleasePausedStreamsCommand.Dispose();
		ClearStreamsCommand.Dispose();
		SavePresetCommand.Dispose();
		LoadPresetCommand.Dispose();
		OpenPropertyWindowCommand.Dispose();
		CreateWaveformWindowCommand.Dispose();
		OpenWaveformWindowCommand.Dispose();
		RemoveWaveformWindowCommand.Dispose();
		RenameWaveformWindowCommand.Dispose();
		connection.Dispose();
		isStreamingEnabled.Dispose();
		allocatedStreamCount.Dispose();
		pausedStreamCount.Dispose();
		statusMessage.Dispose();
		waveformWindows.Dispose();
	}
}
