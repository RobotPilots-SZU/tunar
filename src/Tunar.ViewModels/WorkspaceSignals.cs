using R3;

using Tunar.Models;

namespace Tunar.ViewModels;

/// <summary>
/// Cross-window navigation and notification signals shared across ViewModels
/// </summary>
public sealed class WorkspaceSignals : IDisposable
{
	readonly CompositeDisposable disposables = [];
	readonly Subject<Unit> propertyWindowRequested = new();
	readonly Subject<WaveformWindowConfig> waveformWindowRequested = new();
	readonly Subject<string?> statusNotification = new();

	public WorkspaceSignals()
	{
		_ = propertyWindowRequested.AddTo(disposables);
		_ = waveformWindowRequested.AddTo(disposables);
		_ = statusNotification.AddTo(disposables);
	}

	public Observable<Unit> PropertyWindowRequested => propertyWindowRequested;
	public Observable<WaveformWindowConfig> WaveformWindowRequested => waveformWindowRequested;
	public Observable<string?> StatusNotification => statusNotification;

	public void RequestPropertyWindow() => propertyWindowRequested.OnNext(Unit.Default);

	public void RequestWaveformWindow(WaveformWindowConfig config)
		=> waveformWindowRequested.OnNext(config);

	public void NotifyStatus(string message) => statusNotification.OnNext(message);

	public void Dispose() => disposables.Dispose();
}
