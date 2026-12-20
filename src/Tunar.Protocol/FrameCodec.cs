using System.Buffers.Binary;

namespace Tunar.Protocol;

public static class FrameConstants
{
	public const byte Sof0 = 0x52; // 'R'
	public const byte Sof1 = 0x50; // 'P'
	public const int HeaderSize = 4; // SOF(2) + LEN(2)
	public const int CrcSize = 2;
	public const int OverheadSize = HeaderSize + CrcSize;
	public const int DefaultMaxPayloadSize = 1024;
}

public static class FrameEncoder
{
	public static byte[] Encode(ReadOnlySpan<byte> payload)
	{
		if (payload.Length > ushort.MaxValue)
		{
			throw new ArgumentOutOfRangeException(
				nameof(payload),
				payload.Length,
				"Frame payload exceeds uint16 length limit");
		}

		byte[] buffer = new byte[FrameConstants.OverheadSize + payload.Length];
		_ = Encode(payload, buffer);
		return buffer;
	}

	public static int Encode(ReadOnlySpan<byte> payload, Span<byte> destination)
	{
		if (payload.Length > ushort.MaxValue)
		{
			throw new ArgumentOutOfRangeException(
				nameof(payload),
				payload.Length,
				"Frame payload exceeds uint16 length limit");
		}

		int totalLength = FrameConstants.OverheadSize + payload.Length;
		if (destination.Length < totalLength)
		{
			throw new ArgumentException("Destination buffer is too small", nameof(destination));
		}

		destination[0] = FrameConstants.Sof0;
		destination[1] = FrameConstants.Sof1;
		BinaryPrimitives.WriteUInt16LittleEndian(destination[2..], (ushort)payload.Length);
		payload.CopyTo(destination[FrameConstants.HeaderSize..]);

		int crcRangeLength = 2 + payload.Length;
		ushort crc = Crc16Mcrf4xx.Compute(destination.Slice(2, crcRangeLength));
		BinaryPrimitives.WriteUInt16LittleEndian(
			destination[(FrameConstants.HeaderSize + payload.Length)..],
			crc);

		return totalLength;
	}
}

/// <summary>
/// Streaming frame decoder supporting split packets, sticky packets, and resync after errors
/// </summary>
public sealed class FrameDecoder(int maxPayloadSize = FrameConstants.DefaultMaxPayloadSize)
{
	enum DecodeState : byte
	{
		WaitSof0,
		WaitSof1,
		ReadLenLo,
		ReadLenHi,
		ReadPayload,
		ReadCrcLo,
		ReadCrcHi,
	}

	readonly byte[] payloadBuffer = new byte[maxPayloadSize];
	DecodeState state = DecodeState.WaitSof0;
	ushort payloadLength;
	int payloadPosition;
	ushort crcCalculated = Crc16Mcrf4xx.DefaultInit;
	ushort crcReceived;

	public uint CrcErrorCount { get; private set; }
	public uint LengthErrorCount { get; private set; }
	public ReadOnlyMemory<byte> Payload => payloadBuffer.AsMemory(0, payloadLength);

	public void Reset()
	{
		state = DecodeState.WaitSof0;
		payloadLength = 0;
		payloadPosition = 0;
		crcCalculated = Crc16Mcrf4xx.DefaultInit;
		crcReceived = 0;
	}

	public bool PushByte(byte value)
	{
		switch (state)
		{
			case DecodeState.WaitSof0:
				if (value == FrameConstants.Sof0)
				{
					state = DecodeState.WaitSof1;
				}

				return false;

			case DecodeState.WaitSof1:
				if (value == FrameConstants.Sof1)
				{
					payloadLength = 0;
					payloadPosition = 0;
					crcCalculated = Crc16Mcrf4xx.DefaultInit;
					crcReceived = 0;
					state = DecodeState.ReadLenLo;
				}
				else if (value != FrameConstants.Sof0)
				{
					state = DecodeState.WaitSof0;
				}

				return false;

			case DecodeState.ReadLenLo:
				payloadLength = value;
				crcCalculated = Crc16Mcrf4xx.UpdateByte(crcCalculated, value);
				state = DecodeState.ReadLenHi;
				return false;

			case DecodeState.ReadLenHi:
				payloadLength = (ushort)(payloadLength | (value << 8));
				crcCalculated = Crc16Mcrf4xx.UpdateByte(crcCalculated, value);
				if (payloadLength > payloadBuffer.Length)
				{
					LengthErrorCount++;
					state = value == FrameConstants.Sof0
						? DecodeState.WaitSof1
						: DecodeState.WaitSof0;
					return false;
				}

				state = payloadLength == 0 ? DecodeState.ReadCrcLo : DecodeState.ReadPayload;
				return false;

			case DecodeState.ReadPayload:
				payloadBuffer[payloadPosition++] = value;
				crcCalculated = Crc16Mcrf4xx.UpdateByte(crcCalculated, value);
				if (payloadPosition >= payloadLength)
				{
					state = DecodeState.ReadCrcLo;
				}

				return false;

			case DecodeState.ReadCrcLo:
				crcReceived = value;
				state = DecodeState.ReadCrcHi;
				return false;

			case DecodeState.ReadCrcHi:
				crcReceived = (ushort)(crcReceived | (value << 8));
				state = DecodeState.WaitSof0;
				if (crcReceived == crcCalculated)
				{
					return true;
				}

				CrcErrorCount++;
				if (value == FrameConstants.Sof0)
				{
					state = DecodeState.WaitSof1;
				}

				return false;

			default:
				state = DecodeState.WaitSof0;
				return false;
		}
	}
}
