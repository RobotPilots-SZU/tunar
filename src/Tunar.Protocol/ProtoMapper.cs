using Tunar.Models;

using Pb = Robotpilots.Proto.Tuning;

namespace Tunar.Protocol;

static class ProtoMapper
{
	public static PropertyType ToDomain(Pb.PropertyType type) => type switch
	{
		Pb.PropertyType.F32 => PropertyType.F32,
		Pb.PropertyType.I32 => PropertyType.I32,
		Pb.PropertyType.U32 => PropertyType.U32,
		Pb.PropertyType.Bool => PropertyType.Bool,
		Pb.PropertyType.Enum8 => PropertyType.Enum8,
		_ => PropertyType.Unspecified,
	};

	public static Pb.PropertyType ToProto(PropertyType type) => type switch
	{
		PropertyType.F32 => Pb.PropertyType.F32,
		PropertyType.I32 => Pb.PropertyType.I32,
		PropertyType.U32 => Pb.PropertyType.U32,
		PropertyType.Bool => Pb.PropertyType.Bool,
		PropertyType.Enum8 => Pb.PropertyType.Enum8,
		_ => Pb.PropertyType.Unspecified,
	};

	public static TuningStatusCode ToDomain(Pb.StatusCode status) => status switch
	{
		Pb.StatusCode.Ok => TuningStatusCode.Ok,
		Pb.StatusCode.NotFound => TuningStatusCode.NotFound,
		Pb.StatusCode.ReadOnly => TuningStatusCode.ReadOnly,
		Pb.StatusCode.TypeMismatch => TuningStatusCode.TypeMismatch,
		Pb.StatusCode.InvalidArgument => TuningStatusCode.InvalidArgument,
		Pb.StatusCode.NotSupported => TuningStatusCode.NotSupported,
		Pb.StatusCode.ResourceExhausted => TuningStatusCode.ResourceExhausted,
		Pb.StatusCode.InternalError => TuningStatusCode.InternalError,
		_ => TuningStatusCode.Unspecified,
	};

	public static PropertyValue ToDomain(Pb.PropertyValue? value) => value is null
			? throw new InvalidDataException("Missing PropertyValue payload")
			: value.ValueCase switch
			{
				Pb.PropertyValue.ValueOneofCase.F32Value => value.F32Value,
				Pb.PropertyValue.ValueOneofCase.I32Value => value.I32Value,
				Pb.PropertyValue.ValueOneofCase.U32Value => value.U32Value,
				Pb.PropertyValue.ValueOneofCase.BoolValue => value.BoolValue,
				Pb.PropertyValue.ValueOneofCase.Enum8Value => value.Enum8Value <= byte.MaxValue
					? (byte)value.Enum8Value
					: throw new InvalidDataException(
						$"Enum8 value out of range: {value.Enum8Value}"),
				_ => throw new InvalidDataException("Empty PropertyValue oneof"),
			};

	public static Pb.PropertyValue ToProto(PropertyValue value) => value switch
	{
		float f => new Pb.PropertyValue { F32Value = f },
		int i => new Pb.PropertyValue { I32Value = i },
		uint u => new Pb.PropertyValue { U32Value = u },
		bool b => new Pb.PropertyValue { BoolValue = b },
		byte e => new Pb.PropertyValue { Enum8Value = e },
		_ => throw new ArgumentOutOfRangeException(
			nameof(value),
			value.Type,
			"Unsupported property type"),
	};

	public static Pb.PropertyRef ToProto(PropertyRef target) => new()
	{
		InstanceId = target.InstanceId,
		PropertyId = target.PropertyId,
	};

	public static PropertyRef ToDomain(Pb.PropertyRef target)
		=> new(target.InstanceId, target.PropertyId);

	public static StreamConfig ToDomain(Pb.StreamConfig config) => new(
		config.StreamId,
		ToDomain(config.Target),
		config.PeriodMs,
		config.Enabled);

	public static Pb.StreamConfig ToProto(StreamConfig config) => new()
	{
		StreamId = config.StreamId,
		Target = ToProto(config.Target),
		PeriodMs = config.PeriodMs,
		Enabled = config.Enabled,
	};

	public static ConnectionState ToConnectionState(TransportState state) => state switch
	{
		TransportState.Connecting => ConnectionState.Connecting,
		TransportState.Connected => ConnectionState.Connected,
		_ => ConnectionState.Disconnected,
	};
}
