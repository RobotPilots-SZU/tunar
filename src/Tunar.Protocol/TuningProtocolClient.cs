using System.Collections.Concurrent;
using System.Collections.Immutable;

using Google.Protobuf;

using Tunar.Models;

using Pb = Robotpilots.Proto.Tuning;

namespace Tunar.Protocol;

public sealed class TuningProtocolClient : ITuningProtocolClient
{
	const int ReceiveBufferSize = 1024;
	static readonly TimeSpan DefaultRequestTimeout = TimeSpan.FromSeconds(2);

	readonly ITransport transport;
	readonly TimeSpan requestTimeout;
	readonly ConcurrentDictionary<uint, TaskCompletionSource<Pb.TuningResponse>> pending = new();

	CancellationTokenSource? receiveCts;
	Task? receiveLoop;
	int nextRequestId;

	public TuningProtocolClient(ITransport transport, TimeSpan? requestTimeout = null)
	{
		this.transport = transport;
		this.requestTimeout = requestTimeout ?? DefaultRequestTimeout;
		transport.StateChanged += OnTransportStateChanged;
	}

	public ConnectionState ConnectionState => ProtoMapper.ToConnectionState(transport.State);
	public event Action<ConnectionState>? ConnectionStateChanged;
	public event Action<StreamSample>? StreamDataReceived;

	public async Task ConnectAsync(
		string host,
		int port,
		CancellationToken cancellationToken = default)
	{
		await DisconnectAsync(cancellationToken).ConfigureAwait(false);
		await transport.ConnectAsync(host, port, cancellationToken).ConfigureAwait(false);

		receiveCts = new CancellationTokenSource();
		receiveLoop = Task.Run(() => ReceiveLoopAsync(receiveCts.Token), CancellationToken.None);
	}

	public async Task DisconnectAsync(CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();

		var cts = receiveCts;
		receiveCts = null;
		if (cts is not null)
		{
			await cts.CancelAsync().ConfigureAwait(false);
		}

		await transport.DisconnectAsync(cancellationToken).ConfigureAwait(false);

		if (receiveLoop is not null)
		{
			try
			{
				await receiveLoop.ConfigureAwait(false);
			}
			catch (OperationCanceledException)
			{
			}

			receiveLoop = null;
		}

		cts?.Dispose();
		FailAllPending(new IOException("Disconnected from tuning device"));
	}

	public async Task<DeviceCapabilities> HelloAsync(
		uint clientProtocolVersion = 1,
		CancellationToken cancellationToken = default)
	{
		var response = await SendRequestAsync(
			new Pb.TuningRequest
			{
				Hello = new Pb.HelloRequest { ClientProtocolVersion = clientProtocolVersion },
			},
			cancellationToken).ConfigureAwait(false);
		EnsureOk(response);

		var hello = response.Hello
			?? throw new InvalidDataException("Missing HelloResponse payload");
		return new DeviceCapabilities(
			hello.ProtocolVersion,
			hello.InstanceCount,
			hello.MaxStreams,
			hello.MinStreamPeriodMs,
			hello.MaxFramePayloadBytes);
	}

	public async Task<ImmutableArray<InstanceDescriptor>> DiscoverAllAsync(
		CancellationToken cancellationToken = default)
	{
		var instances = new List<(uint Id, string Name, uint PropCount)>();
		uint offset = 0;
		uint total = uint.MaxValue;

		while (offset < total)
		{
			var response = await SendRequestAsync(
				new Pb.TuningRequest
				{
					ListInstances = new Pb.ListInstancesRequest { Offset = offset, Limit = 0 },
				},
				cancellationToken).ConfigureAwait(false);
			EnsureOk(response);

			var page = response.ListInstances
				?? throw new InvalidDataException("Missing ListInstancesResponse payload");
			total = page.Total;
			if (page.Instances.Count == 0)
			{
				break;
			}

			foreach (var item in page.Instances)
			{
				instances.Add((item.InstanceId, item.Name, item.PropertyCount));
			}

			offset += (uint)page.Instances.Count;
		}

		var builder = ImmutableArray.CreateBuilder<InstanceDescriptor>(instances.Count);
		foreach (var (id, name, propCount) in instances)
		{
			var props = await DiscoverPropertiesAsync(id, cancellationToken).ConfigureAwait(false);
			builder.Add(new InstanceDescriptor(id, name, propCount, props));
		}

		return builder.MoveToImmutable();
	}

	public async Task<(PropertyType Type, PropertyValue Value)> GetPropertyAsync(
		PropertyRef target,
		CancellationToken cancellationToken = default)
	{
		var response = await SendRequestAsync(
			new Pb.TuningRequest
			{
				GetProperty = new Pb.GetPropertyRequest { Target = ProtoMapper.ToProto(target) },
			},
			cancellationToken).ConfigureAwait(false);
		EnsureOk(response);

		var payload = response.GetProperty
			?? throw new InvalidDataException("Missing GetPropertyResponse payload");
		return (ProtoMapper.ToDomain(payload.Type), ProtoMapper.ToDomain(payload.Value));
	}

	public async Task SetPropertyAsync(
		PropertyRef target,
		PropertyValue value,
		CancellationToken cancellationToken = default)
	{
		var response = await SendRequestAsync(
			new Pb.TuningRequest
			{
				SetProperty = new Pb.SetPropertyRequest
				{
					Target = ProtoMapper.ToProto(target),
					Value = ProtoMapper.ToProto(value),
				},
			},
			cancellationToken).ConfigureAwait(false);
		EnsureOk(response);
	}

	public async Task SetStreamAsync(
		StreamConfig config,
		CancellationToken cancellationToken = default)
	{
		var response = await SendRequestAsync(
			new Pb.TuningRequest
			{
				SetStream = new Pb.SetStreamRequest { Config = ProtoMapper.ToProto(config) },
			},
			cancellationToken).ConfigureAwait(false);
		EnsureOk(response);
	}

	public async Task RemoveStreamAsync(
		uint streamId,
		CancellationToken cancellationToken = default)
	{
		var response = await SendRequestAsync(
			new Pb.TuningRequest
			{
				RemoveStream = new Pb.RemoveStreamRequest { ClearAll = false, StreamId = streamId },
			},
			cancellationToken).ConfigureAwait(false);
		EnsureOk(response);
	}

	public async Task ClearStreamsAsync(CancellationToken cancellationToken = default)
	{
		var response = await SendRequestAsync(
			new Pb.TuningRequest
			{
				RemoveStream = new Pb.RemoveStreamRequest { ClearAll = true },
			},
			cancellationToken).ConfigureAwait(false);
		EnsureOk(response);
	}

	public async Task SetStreamingEnabledAsync(
		bool enabled,
		CancellationToken cancellationToken = default)
	{
		var response = await SendRequestAsync(
			new Pb.TuningRequest
			{
				SetStreamingEnabled = new Pb.SetStreamingEnabledRequest { Enabled = enabled },
			},
			cancellationToken).ConfigureAwait(false);
		EnsureOk(response);
	}

	public async Task<StreamTableSnapshot> ListStreamsAsync(
		CancellationToken cancellationToken = default)
	{
		var builder = ImmutableArray.CreateBuilder<StreamConfig>();
		bool streamingEnabled = false;
		uint offset = 0;
		uint total = uint.MaxValue;

		while (offset < total)
		{
			var response = await SendRequestAsync(
				new Pb.TuningRequest
				{
					ListStreams = new Pb.ListStreamsRequest { Offset = offset, Limit = 0 },
				},
				cancellationToken).ConfigureAwait(false);
			EnsureOk(response);

			var page = response.ListStreams
				?? throw new InvalidDataException("Missing ListStreamsResponse payload");
			streamingEnabled = page.StreamingEnabled;
			total = page.Total;
			if (page.Streams.Count == 0)
			{
				break;
			}

			foreach (var item in page.Streams)
			{
				builder.Add(ProtoMapper.ToDomain(item));
			}

			offset += (uint)page.Streams.Count;
		}

		return new StreamTableSnapshot(streamingEnabled, builder.ToImmutable());
	}

	public async ValueTask DisposeAsync()
	{
		transport.StateChanged -= OnTransportStateChanged;
		await DisconnectAsync().ConfigureAwait(false);
		await transport.DisposeAsync().ConfigureAwait(false);
	}

	async Task<ImmutableArray<PropertyDescriptor>> DiscoverPropertiesAsync(
		uint instanceId,
		CancellationToken cancellationToken)
	{
		var builder = ImmutableArray.CreateBuilder<PropertyDescriptor>();
		uint offset = 0;
		uint total = uint.MaxValue;

		while (offset < total)
		{
			var response = await SendRequestAsync(
				new Pb.TuningRequest
				{
					ListProperties = new Pb.ListPropertiesRequest
					{
						InstanceId = instanceId,
						Offset = offset,
						Limit = 0,
					},
				},
				cancellationToken).ConfigureAwait(false);
			EnsureOk(response);

			var page = response.ListProperties
				?? throw new InvalidDataException("Missing ListPropertiesResponse payload");
			total = page.Total;
			if (page.Properties.Count == 0)
			{
				break;
			}

			foreach (var item in page.Properties)
			{
				builder.Add(new PropertyDescriptor(
					item.PropertyId,
					item.Name,
					ProtoMapper.ToDomain(item.Type),
					item.ReadOnly));
			}

			offset += (uint)page.Properties.Count;
		}

		return builder.ToImmutable();
	}

	async Task<Pb.TuningResponse> SendRequestAsync(
		Pb.TuningRequest request,
		CancellationToken cancellationToken)
	{
		uint requestId = unchecked((uint)Interlocked.Increment(ref nextRequestId));
		request.RequestId = requestId;

		var tcs = new TaskCompletionSource<Pb.TuningResponse>(
			TaskCreationOptions.RunContinuationsAsynchronously);
		if (!pending.TryAdd(requestId, tcs))
		{
			throw new InvalidOperationException($"Duplicate request id: {requestId}");
		}

		using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		timeoutCts.CancelAfter(requestTimeout);
		using var registration = timeoutCts.Token.Register(
			static state =>
			{
				var (map, id, source) =
					((ConcurrentDictionary<uint, TaskCompletionSource<Pb.TuningResponse>>,
						uint,
						TaskCompletionSource<Pb.TuningResponse>))state!;
				if (map.TryRemove(id, out _))
				{
					_ = source.TrySetException(new TimeoutException($"Tuning request {id} timed out"));
				}
			},
			(pending, requestId, tcs));

		try
		{
			byte[] payload = request.ToByteArray();
			byte[] frame = FrameEncoder.Encode(payload);
			await transport.SendAsync(frame, timeoutCts.Token).ConfigureAwait(false);
			return await tcs.Task.ConfigureAwait(false);
		}
		catch
		{
			_ = pending.TryRemove(requestId, out _);
			throw;
		}
	}

	async Task ReceiveLoopAsync(CancellationToken cancellationToken)
	{
		byte[] buffer = new byte[ReceiveBufferSize];
		var decoder = new FrameDecoder(FrameConstants.DefaultMaxPayloadSize);

		try
		{
			while (!cancellationToken.IsCancellationRequested)
			{
				int read = await transport.ReadAsync(buffer, cancellationToken)
					.ConfigureAwait(false);
				if (read <= 0)
				{
					break;
				}

				for (int i = 0; i < read; i++)
				{
					if (!decoder.PushByte(buffer[i]))
					{
						continue;
					}

					HandleIncomingPayload(decoder.Payload.Span);
				}
			}
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
		}
		catch (Exception ex)
		{
			FailAllPending(ex);
		}
		finally
		{
			FailAllPending(new IOException("Tuning receive loop stopped"));
		}
	}

	void HandleIncomingPayload(ReadOnlySpan<byte> payload)
	{
		Pb.TuningMessage message;
		try
		{
			message = Pb.TuningMessage.Parser.ParseFrom(payload);
		}
		catch (InvalidProtocolBufferException)
		{
			return;
		}

		switch (message.KindCase)
		{
			case Pb.TuningMessage.KindOneofCase.Response:
				if (pending.TryRemove(message.Response.RequestId, out var tcs))
				{
					_ = tcs.TrySetResult(message.Response);
				}

				break;

			case Pb.TuningMessage.KindOneofCase.StreamData:
				HandleStreamData(message.StreamData);
				break;
		}
	}

	void HandleStreamData(Pb.StreamData data)
	{
		PropertyValue value;
		try
		{
			value = ProtoMapper.ToDomain(data.Value);
		}
		catch (InvalidDataException)
		{
			return;
		}

		StreamDataReceived?.Invoke(
			new StreamSample(data.StreamId, data.Seq, data.TimestampMs, value));
	}

	void OnTransportStateChanged(TransportState state)
		=> ConnectionStateChanged?.Invoke(ProtoMapper.ToConnectionState(state));

	void FailAllPending(Exception exception)
	{
		foreach (var (id, tcs) in pending)
		{
			if (pending.TryRemove(id, out _))
			{
				_ = tcs.TrySetException(exception);
			}
		}
	}

	static void EnsureOk(Pb.TuningResponse response)
	{
		var status = ProtoMapper.ToDomain(response.Status);
		if (status != TuningStatusCode.Ok)
		{
			throw new TuningProtocolException(
				status,
				$"Tuning request {response.RequestId} failed with status {status}");
		}
	}
}
