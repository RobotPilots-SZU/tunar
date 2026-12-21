using System.Diagnostics;

using Tunar.Models;

using Pb = Robotpilots.Proto.Tuning;

namespace Tunar.Protocol;

/// <summary>
/// In-memory simulated wave generator device speaking RP protobuf messages
/// </summary>
sealed class MockTuningDevice
{
	const uint ProtocolVersion = 1;
	const uint WaveInstanceId = 1;
	const uint MaxStreamSlots = 8;
	const uint MinPeriodMs = 10;
	const uint MaxFramePayload = 512;

	static readonly PropertyRef TypeRef = new(WaveInstanceId, 1);
	static readonly PropertyRef FreqRef = new(WaveInstanceId, 2);
	static readonly PropertyRef AmpRef = new(WaveInstanceId, 3);
	static readonly PropertyRef OffsetRef = new(WaveInstanceId, 4);
	static readonly PropertyRef EnableRef = new(WaveInstanceId, 5);
	static readonly PropertyRef OutRef = new(WaveInstanceId, 6);

	static readonly Pb.InstanceInfo[] Instances =
	[
		new Pb.InstanceInfo
		{
			InstanceId = WaveInstanceId,
			Name = "wave",
			PropertyCount = 6,
		},
	];

	static readonly Pb.PropertyInfo[] WaveProperties =
	[
		new Pb.PropertyInfo
		{
			PropertyId = TypeRef.PropertyId,
			Name = "type",
			Type = ProtoMapper.ToProto(PropertyType.Enum8),
			ReadOnly = false,
		},
		new Pb.PropertyInfo
		{
			PropertyId = FreqRef.PropertyId,
			Name = "freq",
			Type = ProtoMapper.ToProto(PropertyType.F32),
			ReadOnly = false,
		},
		new Pb.PropertyInfo
		{
			PropertyId = AmpRef.PropertyId,
			Name = "amp",
			Type = ProtoMapper.ToProto(PropertyType.F32),
			ReadOnly = false,
		},
		new Pb.PropertyInfo
		{
			PropertyId = OffsetRef.PropertyId,
			Name = "offset",
			Type = ProtoMapper.ToProto(PropertyType.F32),
			ReadOnly = false,
		},
		new Pb.PropertyInfo
		{
			PropertyId = EnableRef.PropertyId,
			Name = "enable",
			Type = ProtoMapper.ToProto(PropertyType.Bool),
			ReadOnly = false,
		},
		new Pb.PropertyInfo
		{
			PropertyId = OutRef.PropertyId,
			Name = "out",
			Type = ProtoMapper.ToProto(PropertyType.F32),
			ReadOnly = true,
		},
	];

	readonly Lock sync = new();
	readonly Stopwatch clock = Stopwatch.StartNew();
	readonly Dictionary<PropertyRef, MockPropertyEntry> properties = new()
	{
		[TypeRef] = new(PropertyType.Enum8, isReadOnly: false, new PropertyValue((byte)0)),
		[FreqRef] = new(PropertyType.F32, isReadOnly: false, 1.0f),
		[AmpRef] = new(PropertyType.F32, isReadOnly: false, 1.0f),
		[OffsetRef] = new(PropertyType.F32, isReadOnly: false, 0.0f),
		[EnableRef] = new(PropertyType.Bool, isReadOnly: false, true),
		[OutRef] = new(PropertyType.F32, isReadOnly: true, 0.0f),
	};
	readonly Dictionary<uint, MockStreamEntry> streams = [];
	bool streamingEnabled = true;

	public Pb.TuningResponse HandleRequest(Pb.TuningRequest request) => request.PayloadCase switch
	{
		Pb.TuningRequest.PayloadOneofCase.Hello => new Pb.TuningResponse
		{
			RequestId = request.RequestId,
			Status = Pb.StatusCode.Ok,
			Hello = new Pb.HelloResponse
			{
				ProtocolVersion = ProtocolVersion,
				InstanceCount = (uint)Instances.Length,
				MaxStreams = MaxStreamSlots,
				MinStreamPeriodMs = MinPeriodMs,
				MaxFramePayloadBytes = MaxFramePayload,
			},
		},

		Pb.TuningRequest.PayloadOneofCase.ListInstances => HandleListInstances(
			request.RequestId,
			request.ListInstances),

		Pb.TuningRequest.PayloadOneofCase.ListProperties => HandleListProperties(
			request.RequestId,
			request.ListProperties),

		Pb.TuningRequest.PayloadOneofCase.GetProperty => HandleGetProperty(
			request.RequestId,
			request.GetProperty),

		Pb.TuningRequest.PayloadOneofCase.SetProperty => HandleSetProperty(
			request.RequestId,
			request.SetProperty),

		Pb.TuningRequest.PayloadOneofCase.SetStream => HandleSetStream(
			request.RequestId,
			request.SetStream),

		Pb.TuningRequest.PayloadOneofCase.RemoveStream => HandleRemoveStream(
			request.RequestId,
			request.RemoveStream),

		Pb.TuningRequest.PayloadOneofCase.SetStreamingEnabled => HandleSetStreamingEnabled(
			request.RequestId,
			request.SetStreamingEnabled),

		Pb.TuningRequest.PayloadOneofCase.ListStreams => HandleListStreams(
			request.RequestId,
			request.ListStreams),

		_ => CreateStatusResponse(request.RequestId, Pb.StatusCode.NotSupported),
	};

	public List<Pb.StreamData> PollDueStreams()
	{
		var due = new List<Pb.StreamData>();
		lock (sync)
		{
			if (!streamingEnabled || streams.Count == 0)
			{
				return due;
			}

			long nowMs = clock.ElapsedMilliseconds;
			foreach (var entry in streams.Values)
			{
				if (!entry.Config.Enabled || nowMs < entry.NextEmitMs)
				{
					continue;
				}

				if (!properties.TryGetValue(entry.Config.Target, out var prop))
				{
					continue;
				}

				entry.Seq++;
				entry.NextEmitMs = nowMs + entry.Config.PeriodMs;
				var value = ReadPropertyValueLocked(entry.Config.Target, prop, nowMs);
				due.Add(new Pb.StreamData
				{
					StreamId = entry.Config.StreamId,
					Seq = entry.Seq,
					TimestampMs = unchecked((uint)nowMs),
					Value = ProtoMapper.ToProto(value),
				});
			}
		}

		return due;
	}

	public void ResetStreams()
	{
		lock (sync)
		{
			streams.Clear();
		}
	}

	static Pb.TuningResponse HandleListInstances(uint requestId, Pb.ListInstancesRequest req)
	{
		var page = SlicePage(Instances, req.Offset, req.Limit);
		var payload = new Pb.ListInstancesResponse { Total = (uint)Instances.Length };
		payload.Instances.AddRange(page);
		return new Pb.TuningResponse
		{
			RequestId = requestId,
			Status = Pb.StatusCode.Ok,
			ListInstances = payload,
		};
	}

	static Pb.TuningResponse HandleListProperties(uint requestId, Pb.ListPropertiesRequest req)
	{
		if (req.InstanceId != WaveInstanceId)
		{
			return CreateStatusResponse(requestId, Pb.StatusCode.NotFound);
		}

		var page = SlicePage(WaveProperties, req.Offset, req.Limit);
		var payload = new Pb.ListPropertiesResponse { Total = (uint)WaveProperties.Length };
		payload.Properties.AddRange(page);
		return new Pb.TuningResponse
		{
			RequestId = requestId,
			Status = Pb.StatusCode.Ok,
			ListProperties = payload,
		};
	}

	Pb.TuningResponse HandleGetProperty(uint requestId, Pb.GetPropertyRequest req)
	{
		if (req.Target is null)
		{
			return CreateStatusResponse(requestId, Pb.StatusCode.InvalidArgument);
		}

		var target = ProtoMapper.ToDomain(req.Target);
		lock (sync)
		{
			if (!properties.TryGetValue(target, out var entry))
			{
				return CreateStatusResponse(requestId, Pb.StatusCode.NotFound);
			}

			var value = ReadPropertyValueLocked(target, entry, clock.ElapsedMilliseconds);
			return new Pb.TuningResponse
			{
				RequestId = requestId,
				Status = Pb.StatusCode.Ok,
				GetProperty = new Pb.GetPropertyResponse
				{
					Type = ProtoMapper.ToProto(entry.Type),
					Value = ProtoMapper.ToProto(value),
				},
			};
		}
	}

	Pb.TuningResponse HandleSetProperty(uint requestId, Pb.SetPropertyRequest req)
	{
		if (req.Target is null || req.Value is null)
		{
			return CreateStatusResponse(requestId, Pb.StatusCode.InvalidArgument);
		}

		PropertyValue value;
		try
		{
			value = ProtoMapper.ToDomain(req.Value);
		}
		catch (InvalidDataException)
		{
			return CreateStatusResponse(requestId, Pb.StatusCode.InvalidArgument);
		}

		var target = ProtoMapper.ToDomain(req.Target);
		lock (sync)
		{
			if (!properties.TryGetValue(target, out var entry))
			{
				return CreateStatusResponse(requestId, Pb.StatusCode.NotFound);
			}

			if (entry.IsReadOnly)
			{
				return CreateStatusResponse(requestId, Pb.StatusCode.ReadOnly);
			}

			if (value.Type != entry.Type)
			{
				return CreateStatusResponse(requestId, Pb.StatusCode.TypeMismatch);
			}

			entry.Value = value;
			return new Pb.TuningResponse
			{
				RequestId = requestId,
				Status = Pb.StatusCode.Ok,
				SetProperty = new Pb.SetPropertyResponse(),
			};
		}
	}

	Pb.TuningResponse HandleSetStream(uint requestId, Pb.SetStreamRequest req)
	{
		if (req.Config?.Target is null)
		{
			return CreateStatusResponse(requestId, Pb.StatusCode.InvalidArgument);
		}

		var config = ProtoMapper.ToDomain(req.Config);
		if (config.StreamId >= MaxStreamSlots || config.PeriodMs < MinPeriodMs)
		{
			return CreateStatusResponse(requestId, Pb.StatusCode.InvalidArgument);
		}

		lock (sync)
		{
			if (!properties.ContainsKey(config.Target))
			{
				return CreateStatusResponse(requestId, Pb.StatusCode.NotFound);
			}

			streams[config.StreamId] = new MockStreamEntry(config, clock.ElapsedMilliseconds);
			return CreateStatusResponse(requestId, Pb.StatusCode.Ok);
		}
	}

	Pb.TuningResponse HandleRemoveStream(uint requestId, Pb.RemoveStreamRequest req)
	{
		lock (sync)
		{
			if (req.ClearAll)
			{
				streams.Clear();
				return CreateStatusResponse(requestId, Pb.StatusCode.Ok);
			}

			return streams.Remove(req.StreamId)
				? CreateStatusResponse(requestId, Pb.StatusCode.Ok)
				: CreateStatusResponse(requestId, Pb.StatusCode.NotFound);
		}
	}

	Pb.TuningResponse HandleSetStreamingEnabled(
		uint requestId,
		Pb.SetStreamingEnabledRequest req)
	{
		lock (sync)
		{
			streamingEnabled = req.Enabled;
			return CreateStatusResponse(requestId, Pb.StatusCode.Ok);
		}
	}

	Pb.TuningResponse HandleListStreams(uint requestId, Pb.ListStreamsRequest req)
	{
		lock (sync)
		{
			var ordered = streams.Values
				.OrderBy(static entry => entry.Config.StreamId)
				.Select(static entry => ProtoMapper.ToProto(entry.Config))
				.ToArray();
			var page = SlicePage(ordered, req.Offset, req.Limit);
			var payload = new Pb.ListStreamsResponse
			{
				Total = (uint)ordered.Length,
				StreamingEnabled = streamingEnabled,
			};
			payload.Streams.AddRange(page);
			return new Pb.TuningResponse
			{
				RequestId = requestId,
				Status = Pb.StatusCode.Ok,
				ListStreams = payload,
			};
		}
	}

	PropertyValue ReadPropertyValueLocked(
		PropertyRef target,
		MockPropertyEntry entry,
		long elapsedMs)
	{
		if (target != OutRef)
		{
			return entry.Value;
		}

		bool enable = properties[EnableRef].Value.ToNumericDouble() != 0.0;
		double offset = properties[OffsetRef].Value.ToNumericDouble();
		if (!enable)
		{
			return (float)offset;
		}

		int waveType = (int)properties[TypeRef].Value.ToNumericDouble();
		double freq = properties[FreqRef].Value.ToNumericDouble();
		double amp = properties[AmpRef].Value.ToNumericDouble();
		double t = elapsedMs / 1000.0;
		double raw = waveType switch
		{
			1 => Math.Sin(2.0 * Math.PI * freq * t) >= 0.0 ? 1.0 : -1.0,
			2 => 2.0 / Math.PI * Math.Asin(Math.Sin(2.0 * Math.PI * freq * t)),
			3 => 1.4 * Math.Exp(-(t % 4.0) * 1.1) * Math.Sin(2.0 * Math.PI * freq * (t % 4.0)),
			_ => Math.Sin(2.0 * Math.PI * freq * t),
		};

		return (float)(offset + amp * raw);
	}

	static IEnumerable<T> SlicePage<T>(T[] items, uint offset, uint limit)
	{
		if (offset >= items.Length)
		{
			return [];
		}

		int start = (int)offset;
		int count = limit == 0
			? items.Length - start
			: (int)Math.Min(limit, (uint)(items.Length - start));
		return items.Skip(start).Take(count);
	}

	static Pb.TuningResponse CreateStatusResponse(uint requestId, Pb.StatusCode status) => new()
	{
		RequestId = requestId,
		Status = status,
	};

	sealed class MockPropertyEntry(PropertyType type, bool isReadOnly, PropertyValue value)
	{
		public PropertyType Type { get; } = type;
		public bool IsReadOnly { get; } = isReadOnly;
		public PropertyValue Value { get; set; } = value;
	}

	sealed class MockStreamEntry(StreamConfig config, long nextEmitMs)
	{
		public StreamConfig Config { get; } = config;
		public long NextEmitMs { get; set; } = nextEmitMs;
		public uint Seq { get; set; }
	}
}
