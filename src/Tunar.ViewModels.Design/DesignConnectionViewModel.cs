using R3;

using Tunar.Models;
using Tunar.ViewModels.Abstractions;

namespace Tunar.ViewModels.Design;

public sealed class DesignConnectionViewModel : IConnectionViewModel
{
	readonly BindableReactiveProperty<ConnectionState> state = new();
	readonly BindableReactiveProperty<DeviceCapabilities?> capabilities = new();
	readonly BindableReactiveProperty<string?> errorMessage = new();

	public BindableReactiveProperty<string> Host { get; } = new(string.Empty);

	public BindableReactiveProperty<int> Port { get; } = new();

	public IReadOnlyBindableReactiveProperty<ConnectionState> State => state;

	public IReadOnlyBindableReactiveProperty<DeviceCapabilities?> Capabilities
		=> capabilities;

	public IReadOnlyBindableReactiveProperty<string?> ErrorMessage => errorMessage;

	public ReactiveCommand<Unit> ConnectCommand { get; } = new();

	public ReactiveCommand<Unit> DisconnectCommand { get; } = new();

	public void Dispose()
	{
		ConnectCommand.Dispose();
		DisconnectCommand.Dispose();
		Host.Dispose();
		Port.Dispose();
		state.Dispose();
		capabilities.Dispose();
		errorMessage.Dispose();
	}
}
