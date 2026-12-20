using Tunar.Protocol;
using Xunit;

namespace Tunar.Protocol.Tests;

public sealed class FrameCodecTests
{
	[Fact]
	public void Crc16MatchesStandardCheckVector()
	{
		ReadOnlySpan<byte> data = "123456789"u8;
		ushort crc = Crc16Mcrf4xx.Compute(data);
		Assert.Equal((ushort)0x6F91, crc);
	}

	[Fact]
	public void DecodeHandlesGarbageEmbeddedSofAndCrcResync()
	{
		byte[] payloadA = [0x08, 0x01, 0x12, 0x02, 0xAA];
		byte[] payloadB = [FrameConstants.Sof0, FrameConstants.Sof1];
		byte[] frameA = FrameEncoder.Encode(payloadA);
		byte[] frameB = FrameEncoder.Encode(payloadB);

		var decoder = new FrameDecoder(16);

		Assert.False(decoder.PushByte(0x00));
		Assert.False(decoder.PushByte(FrameConstants.Sof0));
		Assert.False(decoder.PushByte(FrameConstants.Sof0));

		bool gotA = false;
		foreach (byte value in frameA)
		{
			if (!decoder.PushByte(value))
			{
				continue;
			}

			gotA = true;
			Assert.Equal(payloadA, decoder.Payload.ToArray());
		}

		Assert.True(gotA);

		byte[] corrupted = (byte[])frameB.Clone();
		corrupted[^1] ^= 0xFF;
		foreach (byte value in corrupted)
		{
			Assert.False(decoder.PushByte(value));
		}

		Assert.Equal(1u, decoder.CrcErrorCount);

		bool gotB = false;
		foreach (byte value in frameB)
		{
			if (!decoder.PushByte(value))
			{
				continue;
			}

			gotB = true;
			Assert.Equal(payloadB, decoder.Payload.ToArray());
		}

		Assert.True(gotB);
	}

	[Fact]
	public void DecodeRejectsOversizedLength()
	{
		var decoder = new FrameDecoder(8);

		Assert.False(decoder.PushByte(FrameConstants.Sof0));
		Assert.False(decoder.PushByte(FrameConstants.Sof1));
		Assert.False(decoder.PushByte(0x20));
		Assert.False(decoder.PushByte(0x00));
		Assert.Equal(1u, decoder.LengthErrorCount);
	}
}
