using System.Threading.Channels;

using Google.Protobuf;

using Pb = Robotpilots.Proto.Tuning;

namespace Tunar.Protocol;

/// <summary>
/// In-memory loopback transport routing framed protobuf messages to MockTuningDevice
/// </summary>
public sealed class MockTransport : ITransport
{
	const int TickIntervalMs = 10;

	readonly Lock sync = new();
	readonly FrameDecoder decoder = new(FrameConstants.DefaultMaxPayloadSize);
	readonly MockTuningDevice device = new();

	Channel<byte[]>? channel;
	ReadOnlyMemory<byte> pendingRead;
	Timer? streamTimer;
	bool disposed;

	public TransportState State
	{
		get;
		private set
		{
			if (field == value)
			{
				return;
			}

			field = value;
			StateChanged?.Invoke(value);
		}
	} = TransportState.Disconnected;

	public event Action<TransportState>? StateChanged;

	public async Task ConnectAsync(
		string host,
		int port,
		CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();
		await DisconnectAsync(cancellationToken).ConfigureAwait(false);

		lock (sync)
		{
			ObjectDisposedException.ThrowIf(disposed, this);
		}

		State = TransportState.Connecting;
		lock (sync)
		{
			ObjectDisposedException.ThrowIf(disposed, this);
			decoder.Reset();
			pendingRead = ReadOnlyMemory<byte>.Empty;
			channel = Channel.CreateUnbounded<byte[]>(new UnboundedChannelOptions
			{
				SingleReader = true,
				SingleWriter = false,
			});
			streamTimer = new Timer(OnStreamTick, null, TickIntervalMs, TickIntervalMs);
		}

		State = TransportState.Connected;
	}

	public async Task DisconnectAsync(CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();

		Timer? timerToDispose;
		Channel<byte[]>? channelToComplete;
		lock (sync)
		{
			timerToDispose = streamTimer;
			streamTimer = null;
			channelToComplete = channel;
			channel = null;
		}

		if (timerToDispose is not null)
		{
			await timerToDispose.DisposeAsync().ConfigureAwait(false);
		}

		_ = channelToComplete?.Writer.TryComplete();
		State = TransportState.Disconnected;
	}

	public ValueTask SendAsync(
		ReadOnlyMemory<byte> data,
		CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();

		List<byte[]>? responses = null;
		ChannelWriter<byte[]> writer;
		lock (sync)
		{
			writer = channel?.Writer
				?? throw new IOException("Mock transport is not connected");

			foreach (byte b in data.Span)
			{
				if (!decoder.PushByte(b))
				{
					continue;
				}

				var request = Pb.TuningRequest.Parser.ParseFrom(decoder.Payload.Span);
				var response = device.HandleRequest(request);
				byte[] frame = EncodeMessage(new Pb.TuningMessage { Response = response });
				responses ??= [];
				responses.Add(frame);
			}
		}

		if (responses is not null)
		{
			foreach (byte[] frame in responses)
			{
				_ = writer.TryWrite(frame);
			}
		}

		return ValueTask.CompletedTask;
	}

	public async ValueTask<int> ReadAsync(
		Memory<byte> buffer,
		CancellationToken cancellationToken = default)
	{
		if (pendingRead.IsEmpty)
		{
			ChannelReader<byte[]> reader;
			lock (sync)
			{
				if (channel is null)
				{
					return 0;
				}

				reader = channel.Reader;
			}

			try
			{
				pendingRead = await reader.ReadAsync(cancellationToken).ConfigureAwait(false);
			}
			catch (ChannelClosedException)
			{
				return 0;
			}
		}

		int count = Math.Min(buffer.Length, pendingRead.Length);
		pendingRead.Span[..count].CopyTo(buffer.Span);
		pendingRead = pendingRead[count..];
		return count;
	}

	public async ValueTask DisposeAsync()
	{
		Timer? timerToDispose;
		Channel<byte[]>? channelToComplete;
		lock (sync)
		{
			if (disposed)
			{
				return;
			}

			disposed = true;
			timerToDispose = streamTimer;
			streamTimer = null;
			channelToComplete = channel;
			channel = null;
			device.ResetStreams();
		}

		if (timerToDispose is not null)
		{
			await timerToDispose.DisposeAsync().ConfigureAwait(false);
		}

		_ = channelToComplete?.Writer.TryComplete();
		State = TransportState.Disconnected;
	}

	void OnStreamTick(object? state)
	{
		ChannelWriter<byte[]>? writer;
		lock (sync)
		{
			if (disposed || channel is null)
			{
				return;
			}

			writer = channel.Writer;
		}

		var dueSamples = device.PollDueStreams();
		foreach (var sample in dueSamples)
		{
			byte[] frame = EncodeMessage(new Pb.TuningMessage { StreamData = sample });
			_ = writer.TryWrite(frame);
		}
	}

	static byte[] EncodeMessage(Pb.TuningMessage message)
		=> FrameEncoder.Encode(message.ToByteArray());
}
