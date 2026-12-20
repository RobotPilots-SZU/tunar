using R3;

using Tunar.Models;
using Tunar.ViewModels.Abstractions;

namespace Tunar.ViewModels.Design;

public sealed class DesignConnectionViewModel : IConnectionViewModel
{
	readonly BindableReactiveProperty<ConnectionState> state =
		new(ConnectionState.Connected);
	readonly BindableReactiveProperty<DeviceCapabilities?> capabilities =
		new(new DeviceCapabilities(1, 1, 8, 10, 512));
	readonly BindableReactiveProperty<string?> errorMessage = new(null);
	DisposableBag disposables;

	public DesignConnectionViewModel()
	{
		ConnectCommand = new ReactiveCommand<Unit>();
		_ = ConnectCommand.Subscribe(_ =>
		{
			errorMessage.Value = null;
			state.Value = ConnectionState.Connected;
		}).AddTo(ref disposables);

		DisconnectCommand = new ReactiveCommand<Unit>();
		_ = DisconnectCommand.Subscribe(_ =>
		{
			errorMessage.Value = null;
			state.Value = ConnectionState.Disconnected;
		}).AddTo(ref disposables);
	}

	public BindableReactiveProperty<string> Host { get; } = new("127.0.0.1");

	public BindableReactiveProperty<int> Port { get; } = new(19002);

	public IReadOnlyBindableReactiveProperty<ConnectionState> State => state;

	public IReadOnlyBindableReactiveProperty<DeviceCapabilities?> Capabilities
		=> capabilities;

	public IReadOnlyBindableReactiveProperty<string?> ErrorMessage => errorMessage;

	public ReactiveCommand<Unit> ConnectCommand { get; }

	public ReactiveCommand<Unit> DisconnectCommand { get; }

	public void Dispose()
	{
		disposables.Dispose();
		ConnectCommand.Dispose();
		DisconnectCommand.Dispose();
		Host.Dispose();
		Port.Dispose();
		state.Dispose();
		capabilities.Dispose();
		errorMessage.Dispose();
	}
}
