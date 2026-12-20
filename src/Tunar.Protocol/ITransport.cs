namespace Tunar.Protocol;

public enum TransportState
{
	Disconnected,
	Connecting,
	Connected,
}

public interface ITransport : IAsyncDisposable
{
	TransportState State { get; }
	event Action<TransportState>? StateChanged;

	Task ConnectAsync(string host, int port, CancellationToken cancellationToken = default);
	Task DisconnectAsync(CancellationToken cancellationToken = default);
	ValueTask SendAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default);
	ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default);
}
