using System.Text;
using BHMS_Backend.Application.Tenants;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Application.UnitTests.Tenants;

public sealed class TenantFileFormatTests
{
    private static byte[] Ascii(string text) => Encoding.Latin1.GetBytes(text);

    private static byte[] Padded(params byte[] start) =>
        [.. start, .. new byte[TenantFileFormat.HeaderLength]];

    private static byte[] Bmp(uint dibHeaderSize)
    {
        var bytes = new byte[TenantFileFormat.HeaderLength];
        bytes[0] = (byte)'B';
        bytes[1] = (byte)'M';
        BitConverter.GetBytes(dibHeaderSize).CopyTo(bytes, 14);

        return bytes;
    }

    private static byte[] Heif(string brand) =>
        [0, 0, 0, 24, .. Ascii("ftyp" + brand), .. new byte[TenantFileFormat.HeaderLength]];

    [Test]
    public void EverySupportedFormatShouldBeDetectedFromItsFirstBytes()
    {
        TenantFileFormat.Detect(Padded(0xFF, 0xD8, 0xFF, 0xE0)).ShouldBe("image/jpeg");
        TenantFileFormat
            .Detect(Padded(0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A))
            .ShouldBe("image/png");
        TenantFileFormat.Detect(Ascii("GIF89a....")).ShouldBe("image/gif");
        TenantFileFormat.Detect(Ascii("GIF87a....")).ShouldBe("image/gif");
        TenantFileFormat
            .Detect([.. Ascii("RIFF"), 1, 2, 3, 4, .. Ascii("WEBPVP8 ")])
            .ShouldBe("image/webp");
        TenantFileFormat.Detect(Ascii("%PDF-1.7\n")).ShouldBe("application/pdf");
        TenantFileFormat.Detect(Padded(0x49, 0x49, 0x2A, 0x00)).ShouldBe("image/tiff");
        TenantFileFormat.Detect(Padded(0x4D, 0x4D, 0x00, 0x2A)).ShouldBe("image/tiff");
        TenantFileFormat.Detect(Bmp(40)).ShouldBe("image/bmp");
    }

    [TestCase("heic")]
    [TestCase("heix")]
    [TestCase("mif1")]
    [TestCase("heif")]
    public void HeifBrandsShouldBeDetected(string brand) =>
        TenantFileFormat.Detect(Heif(brand)).ShouldBe("image/heif");

    [Test]
    public void LookalikesAndOtherFilesShouldNotBeDetected()
    {
        TenantFileFormat.Detect([]).ShouldBeNull();
        TenantFileFormat.Detect(Ascii("<html><script>alert(1)</script>")).ShouldBeNull();
        TenantFileFormat.Detect(Ascii("MZ\x90\0\x03\0")).ShouldBeNull();
        TenantFileFormat.Detect(Ascii("PK\x03\x04")).ShouldBeNull();
        // "BM" with an unknown header size, a RIFF that is not WebP, an MP4 brand.
        TenantFileFormat.Detect(Bmp(7)).ShouldBeNull();
        TenantFileFormat
            .Detect([.. Ascii("RIFF"), 1, 2, 3, 4, .. Ascii("WAVEfmt ")])
            .ShouldBeNull();
        TenantFileFormat.Detect(Heif("isom")).ShouldBeNull();
        TenantFileFormat.Detect(Ascii("GIF88a")).ShouldBeNull();
    }

    [Test]
    public void AShortHeaderShouldNeverThrow()
    {
        for (var length = 0; length < 20; length++)
        {
            TenantFileFormat.Detect(new byte[length]).ShouldBeNull();
            TenantFileFormat.Detect(Enumerable.Repeat((byte)'B', length).ToArray()).ShouldBeNull();
        }
    }
}
