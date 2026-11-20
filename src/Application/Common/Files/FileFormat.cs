using System.Text;

namespace BHMS_Backend.Application.Common.Files;

/// <summary>
/// Identifies a supported image or PDF by its first bytes. The client's content type and file
/// name are never trusted: the type returned here is the one stored and served. Which of these
/// formats a module accepts is that module's decision.
/// </summary>
public static class FileFormat
{
    /// <summary>Enough bytes for every check below.</summary>
    public const int HeaderLength = 32;

    // Byte arrays, because a UTF-8 string literal would encode each high byte as two bytes.
    private static readonly byte[] s_jpeg = [0xFF, 0xD8, 0xFF];
    private static readonly byte[] s_png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    private static readonly string[] s_heifBrands =
    [
        "heic",
        "heix",
        "hevc",
        "hevx",
        "heim",
        "heis",
        "hevm",
        "hevs",
        "heif",
        "mif1",
        "msf1",
    ];

    private static readonly uint[] s_bmpHeaderSizes = [12, 40, 52, 56, 64, 108, 124];

    /// <summary>The content type of a supported file, or null when the bytes are none of them.</summary>
    public static string? Detect(ReadOnlySpan<byte> header)
    {
        if (header.StartsWith(s_jpeg))
        {
            return "image/jpeg";
        }
        if (header.StartsWith(s_png))
        {
            return "image/png";
        }
        if (header.StartsWith("GIF87a"u8) || header.StartsWith("GIF89a"u8))
        {
            return "image/gif";
        }
        if (
            header.Length >= 12
            && header[..4].SequenceEqual("RIFF"u8)
            && header[8..12].SequenceEqual("WEBP"u8)
        )
        {
            return "image/webp";
        }
        if (header.StartsWith("%PDF-"u8))
        {
            return "application/pdf";
        }
        if (header.StartsWith("II*\0"u8) || header.StartsWith("MM\0*"u8))
        {
            return "image/tiff";
        }
        if (IsBmp(header))
        {
            return "image/bmp";
        }
        if (IsHeif(header))
        {
            return "image/heif";
        }

        return null;
    }

    // "BM" alone is too weak, so the DIB header size at offset 14 must be a known one.
    private static bool IsBmp(ReadOnlySpan<byte> header) =>
        header.Length >= 18
        && header.StartsWith("BM"u8)
        && s_bmpHeaderSizes.Contains(BitConverter.ToUInt32(header[14..18]));

    private static bool IsHeif(ReadOnlySpan<byte> header) =>
        header.Length >= 12
        && header[4..8].SequenceEqual("ftyp"u8)
        && s_heifBrands.Contains(Encoding.ASCII.GetString(header[8..12]));
}
