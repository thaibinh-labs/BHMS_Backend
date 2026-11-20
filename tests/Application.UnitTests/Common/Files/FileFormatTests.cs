using System.Text;
using BHMS_Backend.Application.Common.Files;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Application.UnitTests.Common.Files;

public sealed class FileFormatTests
{
    private static byte[] Ascii(string text) => Encoding.Latin1.GetBytes(text);

    private static byte[] Padded(params byte[] start) =>
        [.. start, .. new byte[FileFormat.HeaderLength]];

    private static byte[] Bmp(uint dibHeaderSize)
    {
        var bytes = new byte[FileFormat.HeaderLength];
        bytes[0] = (byte)'B';
        bytes[1] = (byte)'M';
        BitConverter.GetBytes(dibHeaderSize).CopyTo(bytes, 14);

        return bytes;
    }

    private static byte[] Heif(string brand) =>
        [0, 0, 0, 24, .. Ascii("ftyp" + brand), .. new byte[FileFormat.HeaderLength]];

    [Test]
    public void EverySupportedFormatShouldBeDetectedFromItsFirstBytes()
    {
        FileFormat.Detect(Padded(0xFF, 0xD8, 0xFF, 0xE0)).ShouldBe("image/jpeg");
        FileFormat
            .Detect(Padded(0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A))
            .ShouldBe("image/png");
        FileFormat.Detect(Ascii("GIF89a....")).ShouldBe("image/gif");
        FileFormat.Detect(Ascii("GIF87a....")).ShouldBe("image/gif");
        FileFormat
            .Detect([.. Ascii("RIFF"), 1, 2, 3, 4, .. Ascii("WEBPVP8 ")])
            .ShouldBe("image/webp");
        FileFormat.Detect(Ascii("%PDF-1.7\n")).ShouldBe("application/pdf");
        FileFormat.Detect(Padded(0x49, 0x49, 0x2A, 0x00)).ShouldBe("image/tiff");
        FileFormat.Detect(Padded(0x4D, 0x4D, 0x00, 0x2A)).ShouldBe("image/tiff");
        FileFormat.Detect(Bmp(40)).ShouldBe("image/bmp");
    }

    [TestCase("heic")]
    [TestCase("heix")]
    [TestCase("mif1")]
    [TestCase("heif")]
    public void HeifBrandsShouldBeDetected(string brand) =>
        FileFormat.Detect(Heif(brand)).ShouldBe("image/heif");

    [Test]
    public void LookalikesAndOtherFilesShouldNotBeDetected()
    {
        FileFormat.Detect([]).ShouldBeNull();
        FileFormat.Detect(Ascii("<html><script>alert(1)</script>")).ShouldBeNull();
        FileFormat.Detect(Ascii("MZ\x90\0\x03\0")).ShouldBeNull();
        FileFormat.Detect(Ascii("PK\x03\x04")).ShouldBeNull();
        // "BM" with an unknown header size, a RIFF that is not WebP, an MP4 brand.
        FileFormat.Detect(Bmp(7)).ShouldBeNull();
        FileFormat.Detect([.. Ascii("RIFF"), 1, 2, 3, 4, .. Ascii("WAVEfmt ")]).ShouldBeNull();
        FileFormat.Detect(Heif("isom")).ShouldBeNull();
        FileFormat.Detect(Ascii("GIF88a")).ShouldBeNull();
    }

    [Test]
    public void AShortHeaderShouldNeverThrow()
    {
        for (var length = 0; length < 20; length++)
        {
            FileFormat.Detect(new byte[length]).ShouldBeNull();
            FileFormat.Detect(Enumerable.Repeat((byte)'B', length).ToArray()).ShouldBeNull();
        }
    }
}
