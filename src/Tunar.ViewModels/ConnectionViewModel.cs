using R3;

using Tunar.Core.Services;
using Tunar.Models;
using Tunar.Protocol;
using Tunar.ViewModels.Abstractions;
using Tunar.ViewModels.Resources;

namespace Tunar.ViewModels;

public sealed class ConnectionViewModel : IConnectionViewModel
{
	readonly ITuningService tuningService;
	readonly CompositeDisposable disposables = [];
	readonly Subject<string?> errorStream = new();

	public ConnectionViewModel(ITuningService tuningService)
	{
		this.tuningService = tuningService;

		var state = tuningService.ConnectionState;
		State = state.ToReadOnlyBindableReactiveProperty();
		ErrorMessage = errorStream.ToReadOnlyBindableReactiveProperty(null);

		_ = Host.AddTo(disposables);
		_ = Port.AddTo(disposables);
		_ = State.AddTo(disposables);
		_ = ErrorMessage.AddTo(disposables);
		_ = errorStream.AddTo(disposables);

		ConnectCommand = state
			.Select(static s => s == ConnectionState.Disconnected)
			.ObserveOnCurrentSynchronizationContext()
			.ToReactiveCommand(state.CurrentValue == ConnectionState.Disconnected)
			.AddTo(disposables);

		var connectCapabilities = ConnectCommand
			.SelectAwait(async (_, ct) => await ConnectCoreAsync(ct), AwaitOperation.Drop);

		var disconnectedCapabilities = tuningService.ConnectionState
			.Where(static s => s == ConnectionState.Disconnected)
			.Select(static _ => (DeviceCapabilities?)null);

		Capabilities = Observable
			.Merge(connectCapabilities, disconnectedCapabilities)
			.ToReadOnlyBindableReactiveProperty(null);
		_ = Capabilities.AddTo(disposables);

		DisconnectCommand = state
			.Select(static s => s != ConnectionState.Disconnected)
			.ObserveOnCurrentSynchronizationContext()
			.ToReactiveCommand(state.CurrentValue != ConnectionState.Disconnected)
			.AddTo(disposables);

		_ = DisconnectCommand
			.SubscribeAwait(async (_, ct) => await DisconnectAsync(ct), AwaitOperation.Drop)
			.AddTo(disposables);
	}

	public BindableReactiveProperty<string> Host { get; } = new(TcpTransport.DefaultHost);
	public BindableReactiveProperty<int> Port { get; } = new(TcpTransport.DefaultPort);
	public IReadOnlyBindableReactiveProperty<ConnectionState> State { get; }
	public IReadOnlyBindableReactiveProperty<DeviceCapabilities?> Capabilities { get; }
	public IReadOnlyBindableReactiveProperty<string?> ErrorMessage { get; }
	public ReactiveCommand<Unit> ConnectCommand { get; }
	public ReactiveCommand<Unit> DisconnectCommand { get; }

	public void Dispose() => disposables.Dispose();

	async ValueTask<DeviceCapabilities?> ConnectCoreAsync(CancellationToken cancellationToken)
	{
		errorStream.OnNext(null);

		string host = Host.Value.Trim();
		if (host.Length == 0)
		{
			errorStream.OnNext(Strings.ConnectionHostEmpty);
			return null;
		}

		int port = Port.Value;
		if (port is < 1 or > 65535)
		{
			errorStream.OnNext(Strings.ConnectionPortOutOfRange);
			return null;
		}

		bool connected = false;
		try
		{
			await tuningService.ConnectAsync(host, port, cancellationToken)
				.ConfigureAwait(false);
			connected = true;

			return await tuningService
				.HelloAsync(cancellationToken: cancellationToken)
				.ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
			if (connected)
			{
				await SafeDisconnectAsync().ConfigureAwait(false);
			}

			return null;
		}
		catch (Exception ex)
		{
			errorStream.OnNext(ex.Message);
			if (connected)
			{
				await SafeDisconnectAsync().ConfigureAwait(false);
			}

			return null;
		}
	}

	async ValueTask DisconnectAsync(CancellationToken cancellationToken)
	{
		errorStream.OnNext(null);
		try
		{
			await tuningService.DisconnectAsync(cancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
		}
		catch (Exception ex)
		{
			errorStream.OnNext(ex.Message);
		}
	}

	async Task SafeDisconnectAsync()
	{
		try
		{
			await tuningService.DisconnectAsync(CancellationToken.None).ConfigureAwait(false);
		}
		catch
		{
			// Ignore disconnect errors during rollback
		}
	}
}
