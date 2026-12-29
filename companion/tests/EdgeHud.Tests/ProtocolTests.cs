using System.Text;
using EdgeHud.Core;

namespace EdgeHud.Tests;

public class ProtocolTests
{
    public static readonly CharacterSnapshot Sample = new()
    {
        Name = "Thörnwick", Realm = "Testrealm", Class = "HUNTER", Level = 23, Xp = 12_345, XpMax = 27_400,
        Rested = 70_000, Zone = "Duskwood", Subzone = "Raven Hill", LevelCap = 60,
    };

    internal static PixelImage Draw(byte[] bytes, int x = 30, int y = 8)
    {
        var image = new PixelImage(460, 30);
        new Random(1).NextBytes(image.Bgra);
        StripRenderer.Draw(image, x, y, bytes);
        return image;
    }

    internal static byte[] FrameFor(CharacterSnapshot s, byte sequence) =>
        Protocol.EncodeFrame(Protocol.Paginate(Protocol.EncodeCharacter(s), Protocol.CharacterMessage, sequence, sequence)[0]);

    [Fact]
    public void Crc_matches_the_published_check_value() =>
        Assert.Equal(0x29B1, Protocol.Crc16(Encoding.ASCII.GetBytes("123456789")));

    [Fact]
    public void Character_survives_encode_draw_and_decode()
    {
        Assert.Equal(Reject.None, new StripDecoder().Decode(Draw(FrameFor(Sample, 7)), 30, 8, out var frame));
        Assert.Equal(7, frame!.Sequence);
        Assert.Equal(Sample, Protocol.DecodeCharacter(frame.Payload));
    }

    [Fact]
    public void Missing_values_stay_missing()
    {
        var hidden = new CharacterSnapshot { Level = 5, Subzone = "" };
        Assert.Equal(hidden, Protocol.DecodeCharacter(Protocol.EncodeCharacter(hidden)));
    }

    [Fact]
    public void Long_text_is_cut_between_characters()
    {
        var decoded = Protocol.DecodeCharacter(Protocol.EncodeCharacter(new() { Zone = "a" + new string('é', 40) }));
        Assert.Equal("a" + new string('é', 23), decoded!.Zone);
    }

    [Fact]
    public void Unknown_fields_are_skipped()
    {
        byte[] payload = [200, 3, 1, 2, 3, .. Protocol.EncodeCharacter(Sample)];
        Assert.Equal(Sample, Protocol.DecodeCharacter(payload));
    }

    [Fact]
    public void Truncated_fields_are_refused() =>
        Assert.Null(Protocol.DecodeCharacter(Protocol.EncodeCharacter(Sample).AsSpan()[..^1]));

    [Fact]
    public void Every_single_bit_error_is_caught()
    {
        var good = FrameFor(Sample, 1);
        var used = Protocol.HeaderBytes + good[6] + Protocol.CrcBytes;
        for (var bit = 0; bit < used * 8; bit++)
        {
            var bad = (byte[])good.Clone();
            bad[bit / 8] ^= (byte)(1 << bit % 8);
            Assert.NotEqual(Reject.None, Protocol.DecodeFrame(bad, out _));
        }
    }

    [Fact]
    public void Random_bytes_never_throw()
    {
        var random = new Random(42);
        var bytes = new byte[Protocol.FrameBytes];
        for (var i = 0; i < 20_000; i++)
        {
            random.NextBytes(bytes);
            bytes[0] = Protocol.Version;
            Protocol.DecodeFrame(bytes, out _);
            Protocol.DecodeCharacter(bytes);
        }
    }

    [Fact]
    public void Pages_join_in_any_order_and_never_mix_messages()
    {
        var payload = new byte[300];
        new Random(3).NextBytes(payload);
        var pages = Protocol.Paginate(payload, 2, 9, 0);
        Assert.Equal(3, pages.Count);
        var assembler = new MessageAssembler();
        Assert.Null(assembler.Add(pages[0] with { MessageId = 8 }));
        Assert.Null(assembler.Add(pages[2]));
        Assert.Null(assembler.Add(pages[1]));
        Assert.Equal(payload, assembler.Add(pages[0]));
    }
}

public class StripDecoderTests
{
    private static readonly byte[] Bytes = ProtocolTests.FrameFor(ProtocolTests.Sample, 3);

    [Theory]
    [InlineData(0, 0)]
    [InlineData(-4, 4)]
    [InlineData(3, -2)]
    public void Finds_a_strip_slightly_out_of_place(int dx, int dy)
    {
        var image = ProtocolTests.Draw(Bytes, 30 + dx, 8 + dy);
        Assert.Equal(Reject.None, new StripDecoder().Decode(image, 30, 8, out var frame));
        Assert.Equal(ProtocolTests.Sample, Protocol.DecodeCharacter(frame!.Payload));
    }

    [Theory]
    [InlineData(0.35, 0, 1.0)]   // dim, as an SDR read of an HDR desktop can be
    [InlineData(0.5, 90, 1.0)]   // washed out
    [InlineData(1.0, 0, 0.45)]   // night light: weak blue
    public void Copes_with_changed_brightness_and_tint(double scale, int lift, double blue)
    {
        var image = ProtocolTests.Draw(Bytes);
        for (var i = 0; i < image.Bgra.Length; i++)
            image.Bgra[i] = (byte)Math.Min(255, image.Bgra[i] * scale * (i % 4 == 0 ? blue : 1) + lift);
        Assert.Equal(Reject.None, new StripDecoder().Decode(image, 30, 8, out _));
    }

    [Fact]
    public void Plain_and_noisy_pictures_are_not_a_strip()
    {
        Assert.Equal(Reject.NoStrip, new StripDecoder().Decode(new PixelImage(460, 30), 30, 8, out _));
        var noise = new PixelImage(460, 30);
        new Random(5).NextBytes(noise.Bgra);
        Assert.Equal(Reject.NoStrip, new StripDecoder().Decode(noise, 30, 8, out _));
    }

    [Fact]
    public void A_partly_covered_strip_is_rejected()
    {
        var image = ProtocolTests.Draw(Bytes);
        for (var y = 0; y < image.Height; y++)
            Array.Fill<byte>(image.Bgra, 128, (y * image.Width + 120) * 4, 60 * 4);
        Assert.NotEqual(Reject.None, new StripDecoder().Decode(image, 30, 8, out var frame));
        Assert.Null(frame);
    }

    [Fact]
    public void A_picture_too_small_for_the_strip_is_rejected() =>
        Assert.Equal(Reject.NoStrip, new StripDecoder().Decode(new PixelImage(10, 2), 0, 0, out _));
}
