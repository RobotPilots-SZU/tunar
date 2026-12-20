using System.Globalization;

namespace Tunar.Models;

public enum PropertyType : byte
{
	Unspecified = 0,
	F32 = 1,
	I32 = 2,
	U32 = 3,
	Bool = 4,
	Enum8 = 5,
}

public enum TuningStatusCode : byte
{
	Unspecified = 0,
	Ok = 1,
	NotFound = 2,
	ReadOnly = 3,
	TypeMismatch = 4,
	InvalidArgument = 5,
	NotSupported = 6,
	ResourceExhausted = 7,
	InternalError = 8,
}

public enum ConnectionState : byte
{
	Disconnected = 0,
	Connecting = 1,
	Connected = 2,
}

public readonly record struct PropertyRef(uint InstanceId, uint PropertyId);

/// <summary>
/// Lossless strongly-typed property value matching rp-proto PropertyValue oneof
/// </summary>
public readonly record struct PropertyValue
{
	readonly float f32Value;
	readonly int i32Value;
	readonly uint u32Value;
	readonly bool boolValue;
	readonly byte enum8Value;

	public PropertyType Type { get; }

	PropertyValue(
		PropertyType type,
		float f32Value = 0,
		int i32Value = 0,
		uint u32Value = 0,
		bool boolValue = false,
		byte enum8Value = 0)
	{
		Type = type;
		this.f32Value = f32Value;
		this.i32Value = i32Value;
		this.u32Value = u32Value;
		this.boolValue = boolValue;
		this.enum8Value = enum8Value;
	}

	public static PropertyValue FromF32(float value) => new(PropertyType.F32, f32Value: value);
	public static PropertyValue FromI32(int value) => new(PropertyType.I32, i32Value: value);
	public static PropertyValue FromU32(uint value) => new(PropertyType.U32, u32Value: value);
	public static PropertyValue FromBool(bool value) => new(PropertyType.Bool, boolValue: value);
	public static PropertyValue FromEnum8(byte value) => new(PropertyType.Enum8, enum8Value: value);

	public float AsF32() => EnsureType(PropertyType.F32, f32Value);
	public int AsI32() => EnsureType(PropertyType.I32, i32Value);
	public uint AsU32() => EnsureType(PropertyType.U32, u32Value);
	public bool AsBool() => EnsureType(PropertyType.Bool, boolValue);
	public byte AsEnum8() => EnsureType(PropertyType.Enum8, enum8Value);

	public double ToNumericDouble() => Type switch
	{
		PropertyType.F32 => f32Value,
		PropertyType.I32 => i32Value,
		PropertyType.U32 => u32Value,
		PropertyType.Bool => boolValue ? 1.0 : 0.0,
		PropertyType.Enum8 => enum8Value,
		_ => double.NaN,
	};

	public override string ToString() => Type switch
	{
		PropertyType.F32 => f32Value.ToString("G9", CultureInfo.InvariantCulture),
		PropertyType.I32 => i32Value.ToString(CultureInfo.InvariantCulture),
		PropertyType.U32 => u32Value.ToString(CultureInfo.InvariantCulture),
		PropertyType.Bool => boolValue ? "true" : "false",
		PropertyType.Enum8 => enum8Value.ToString(CultureInfo.InvariantCulture),
		_ => "unspecified",
	};

	T EnsureType<T>(PropertyType expected, T value)
	{
		if (Type != expected)
		{
			throw new InvalidOperationException(
				$"Expected property type {expected}, got {Type}");
		}

		return value;
	}
}

public sealed record PropertyDescriptor(
	uint PropertyId,
	string Name,
	PropertyType Type,
	bool ReadOnly);

public sealed record InstanceDescriptor(
	uint InstanceId,
	string Name,
	uint PropertyCount,
	IReadOnlyList<PropertyDescriptor> Properties);

public sealed record DeviceCapabilities(
	uint ProtocolVersion,
	uint InstanceCount,
	uint MaxStreams,
	uint MinStreamPeriodMs,
	uint MaxFramePayloadBytes);

public sealed record StreamConfig(
	uint StreamId,
	PropertyRef Target,
	uint PeriodMs,
	bool Enabled);

public sealed record StreamTableSnapshot(
	bool StreamingEnabled,
	IReadOnlyList<StreamConfig> Streams);

public readonly record struct StreamSample(
	uint StreamId,
	uint Seq,
	uint TimestampMs,
	PropertyValue Value);

public readonly record struct StreamStats(
	uint StreamId,
	uint ReceivedCount,
	uint DroppedCount,
	double EstimatedHz);

public sealed class TuningProtocolException(TuningStatusCode statusCode, string message)
	: Exception(message)
{
	public TuningStatusCode StatusCode { get; } = statusCode;
}
