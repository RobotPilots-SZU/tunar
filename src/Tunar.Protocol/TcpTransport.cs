using System.Net.Sockets;

namespace Tunar.Protocol;

public sealed class TcpTransport : ITransport
{
	public const string DefaultHost = "127.0.0.1";
	public const int DefaultPort = 1902;

	readonly SemaphoreSlim writeLock = new(1, 1);
	TcpClient? client;
	NetworkStream? stream;
	TransportState state = TransportState.Disconnected;

	public TransportState State
	{
		get => state;
		private set
		{
			if (state == value)
			{
				return;
			}
			state = value;
			StateChanged?.Invoke(value);
		}
	}

	public event Action<TransportState>? StateChanged;

	public async Task ConnectAsync(
		string host,
		int port,
		CancellationToken cancellationToken = default)
	{
		await DisconnectAsync(cancellationToken).ConfigureAwait(false);

		State = TransportState.Connecting;
		var nextClient = new TcpClient { NoDelay = true };
		try
		{
			await nextClient.ConnectAsync(host, port, cancellationToken).ConfigureAwait(false);
			client = nextClient;
			stream = nextClient.GetStream();
			State = TransportState.Connected;
		}
		catch
		{
			nextClient.Dispose();
			State = TransportState.Disconnected;
			throw;
		}
	}

	public Task DisconnectAsync(CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();

		stream?.Dispose();
		stream = null;
		client?.Dispose();
		client = null;
		State = TransportState.Disconnected;
		return Task.CompletedTask;
	}

	public async ValueTask SendAsync(
		ReadOnlyMemory<byte> data,
		CancellationToken cancellationToken = default)
	{
		var current = stream ?? throw new InvalidOperationException("Transport is not connected");
		await writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
		try
		{
			await current.WriteAsync(data, cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			writeLock.Release();
		}
	}

	public ValueTask<int> ReadAsync(
		Memory<byte> buffer,
		CancellationToken cancellationToken = default)
	{
		var current = stream ?? throw new InvalidOperationException("Transport is not connected");
		return current.ReadAsync(buffer, cancellationToken);
	}

	public async ValueTask DisposeAsync()
	{
		await DisconnectAsync().ConfigureAwait(false);
		writeLock.Dispose();
	}
}
