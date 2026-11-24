namespace Md2Docx.Renderer.Renderers;

/// <summary>Читает размеры PNG/JPEG/GIF без внешних зависимостей.</summary>
internal static class ImageSize
{
    private const long EmuPerPixel = 9525; // 96 dpi

    public static (long Width, long Height) Read(string path)
    {
        var bytes = File.ReadAllBytes(path);
        var ext = Path.GetExtension(path).ToLowerInvariant();

        try
        {
            return ext switch
            {
                ".png" => Png(bytes),
                ".jpg" or ".jpeg" => Jpeg(bytes),
                ".gif" => Gif(bytes),
                _ => (1000 * EmuPerPixel, 1000 * EmuPerPixel)
            };
        }
        catch (Exception ex) when (ex is IndexOutOfRangeException or ArgumentOutOfRangeException)
        {
            return (1000 * EmuPerPixel, 1000 * EmuPerPixel);
        }
    }

    private static (long, long) Png(byte[] b)
    {
        var width = ReadBigEndian(b, 16);
        var height = ReadBigEndian(b, 20);
        return (width * EmuPerPixel, height * EmuPerPixel);
    }

    private static (long, long) Gif(byte[] b)
    {
        var width = b[6] | (b[7] << 8);
        var height = b[8] | (b[9] << 8);
        return (width * EmuPerPixel, height * EmuPerPixel);
    }

    private static (long, long) Jpeg(byte[] b)
    {
        var i = 2;
        while (i + 9 < b.Length)
        {
            if (b[i] != 0xFF)
            {
                i++;
                continue;
            }

            var marker = b[i + 1];
            if (marker is 0xD8 or 0xD9 or 0x01 || marker >= 0xD0 && marker <= 0xD7)
            {
                i += 2;
                continue;
            }

            var length = (b[i + 2] << 8) | b[i + 3];
            if (marker is >= 0xC0 and <= 0xC3 or >= 0xC5 and <= 0xC7 or >= 0xC9 and <= 0xCB or >= 0xCD and <= 0xCF)
            {
                var height = (b[i + 5] << 8) | b[i + 6];
                var width = (b[i + 7] << 8) | b[i + 8];
                return (width * EmuPerPixel, height * EmuPerPixel);
            }

            i += 2 + length;
        }

        return (1000 * EmuPerPixel, 1000 * EmuPerPixel);
    }

    private static int ReadBigEndian(byte[] b, int offset) =>
        (b[offset] << 24) | (b[offset + 1] << 16) | (b[offset + 2] << 8) | b[offset + 3];
}
