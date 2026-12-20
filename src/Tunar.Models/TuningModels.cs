using System.Collections.Immutable;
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
public readonly union PropertyValue(float, int, uint, bool, byte)
{
	public PropertyType Type => this switch
	{
		float => PropertyType.F32,
		int => PropertyType.I32,
		uint => PropertyType.U32,
		bool => PropertyType.Bool,
		byte => PropertyType.Enum8,
		_ => PropertyType.Unspecified,
	};

	public double ToNumericDouble() => this switch
	{
		float f => f,
		int i => i,
		uint u => u,
		bool b => b ? 1.0 : 0.0,
		byte e => e,
		_ => double.NaN,
	};

	public override string ToString() => this switch
	{
		float f => f.ToString("G9", CultureInfo.InvariantCulture),
		int i => i.ToString(CultureInfo.InvariantCulture),
		uint u => u.ToString(CultureInfo.InvariantCulture),
		bool b => b ? "true" : "false",
		byte e => e.ToString(CultureInfo.InvariantCulture),
		_ => "unspecified",
	};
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
	ImmutableArray<PropertyDescriptor> Properties);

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
	ImmutableArray<StreamConfig> Streams);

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

public sealed record WaveformWindowConfig(
	string Id,
	string Title,
	ImmutableArray<uint> StreamIds);

public sealed record PropertyMapping(
	string? Alias,
	ImmutableDictionary<byte, string> EnumLabels);

public sealed record InstanceTemplate(
	string TemplateName,
	string? InstanceAlias,
	ImmutableDictionary<string, PropertyMapping> Properties);

public sealed record EnumMappingRule(
	string RuleName,
	ImmutableArray<string> Patterns,
	ImmutableDictionary<byte, string> EnumLabels);

public sealed class TuningProtocolException(TuningStatusCode statusCode, string message)
	: Exception(message)
{
	public TuningStatusCode StatusCode { get; } = statusCode;
}
