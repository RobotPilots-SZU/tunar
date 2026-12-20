using R3;

using Tunar.Models;

namespace Tunar.ViewModels.Abstractions;

public interface IConnectionViewModel : IDisposable
{
	BindableReactiveProperty<string> Host { get; }
	BindableReactiveProperty<int> Port { get; }
	IReadOnlyBindableReactiveProperty<ConnectionState> State { get; }
	IReadOnlyBindableReactiveProperty<DeviceCapabilities?> Capabilities { get; }
	IReadOnlyBindableReactiveProperty<string?> ErrorMessage { get; }
	ReactiveCommand<Unit> ConnectCommand { get; }
	ReactiveCommand<Unit> DisconnectCommand { get; }
}
