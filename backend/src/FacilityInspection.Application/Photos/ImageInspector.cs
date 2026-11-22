using System.Buffers.Binary;

namespace FacilityInspection.Application.Photos;

public sealed record ImageInfo(string ContentType, string[] Extensions, int Width, int Height);

/// <summary>
/// 画像の実体判定（詳細設計書 9.1）。クライアントが送る Content-Type や拡張子は信用せず、
/// 先頭のシグネチャとヘッダーから形式と縦横サイズを読む。JPEG / PNG / WebP のみ受け付ける。
/// 画素データの展開は行わない（圧縮爆弾をデコードしない）。
/// </summary>
public static class ImageInspector
{
    private const int MaxJpegSegments = 512;

    /// <returns>対応形式でヘッダーが妥当なら情報、それ以外は null。</returns>
    public static ImageInfo? Inspect(Stream stream)
    {
        try
        {
            Span<byte> head = stackalloc byte[32];
            if (ReadFully(stream, head) < 12)
            {
                return null;
            }

            if (head[0] == 0xFF && head[1] == 0xD8 && head[2] == 0xFF)
            {
                stream.Position = 2;
                return ReadJpeg(stream);
            }

            if (head[..8].SequenceEqual(stackalloc byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }))
            {
                return ReadPng(head);
            }

            if (head[..4].SequenceEqual("RIFF"u8) && head[8..12].SequenceEqual("WEBP"u8))
            {
                stream.Position = 12;
                return ReadWebp(stream);
            }

            return null;
        }
        catch (EndOfStreamException)
        {
            return null;
        }
    }

    private static ImageInfo? ReadPng(ReadOnlySpan<byte> head)
    {
        // 8: 長さ(4) 'IHDR'(4) 幅(4 BE) 高さ(4 BE)
        if (!head.Slice(12, 4).SequenceEqual("IHDR"u8))
        {
            return null;
        }

        var width = BinaryPrimitives.ReadInt32BigEndian(head.Slice(16, 4));
        var height = BinaryPrimitives.ReadInt32BigEndian(head.Slice(20, 4));
        return Valid("image/png", [".png"], width, height);
    }

    private static ImageInfo? ReadJpeg(Stream s)
    {
        Span<byte> buf = stackalloc byte[7];
        for (var i = 0; i < MaxJpegSegments; i++)
        {
            // マーカー（0xFF の詰め物を読み飛ばす）
            int b;
            do
            {
                b = ReadByte(s);
            }
            while (b != 0xFF);

            int marker;
            do
            {
                marker = ReadByte(s);
            }
            while (marker == 0xFF);

            if (marker is 0xD8 or 0x01 or (>= 0xD0 and <= 0xD7))
            {
                continue; // 長さを持たないマーカー
            }

            if (marker is 0xD9 or 0xDA)
            {
                return null; // SOF より前に画像データ／終端が来た
            }

            ReadExactly(s, buf[..2]);
            var length = BinaryPrimitives.ReadUInt16BigEndian(buf[..2]);
            if (length < 2)
            {
                return null;
            }

            var isSof = marker is (>= 0xC0 and <= 0xC3) or (>= 0xC5 and <= 0xC7) or (>= 0xC9 and <= 0xCB) or (>= 0xCD and <= 0xCF);
            if (isSof)
            {
                // 精度(1) 高さ(2) 幅(2)
                ReadExactly(s, buf[..5]);
                var height = BinaryPrimitives.ReadUInt16BigEndian(buf.Slice(1, 2));
                var width = BinaryPrimitives.ReadUInt16BigEndian(buf.Slice(3, 2));
                return Valid("image/jpeg", [".jpg", ".jpeg"], width, height);
            }

            Skip(s, length - 2);
        }

        return null;
    }

    private static ImageInfo? ReadWebp(Stream s)
    {
        Span<byte> chunk = stackalloc byte[8];
        Span<byte> data = stackalloc byte[10];
        ReadExactly(s, chunk);
        var fourCc = chunk[..4];
        if (fourCc.SequenceEqual("VP8 "u8))
        {
            // frame tag(3) start code 9D 01 2A, 幅(14bit LE) 高さ(14bit LE)
            ReadExactly(s, data);
            if (data[3] != 0x9D || data[4] != 0x01 || data[5] != 0x2A)
            {
                return null;
            }

            var width = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(6, 2)) & 0x3FFF;
            var height = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(8, 2)) & 0x3FFF;
            return Valid("image/webp", [".webp"], width, height);
        }

        if (fourCc.SequenceEqual("VP8L"u8))
        {
            // signature 0x2F, 幅-1(14bit) 高さ-1(14bit)
            ReadExactly(s, data[..5]);
            if (data[0] != 0x2F)
            {
                return null;
            }

            var bits = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(1, 4));
            return Valid("image/webp", [".webp"], (int)(bits & 0x3FFF) + 1, (int)((bits >> 14) & 0x3FFF) + 1);
        }

        if (fourCc.SequenceEqual("VP8X"u8))
        {
            // flags(1) reserved(3) 幅-1(24bit LE) 高さ-1(24bit LE)
            ReadExactly(s, data);
            var width = (data[4] | (data[5] << 8) | (data[6] << 16)) + 1;
            var height = (data[7] | (data[8] << 8) | (data[9] << 16)) + 1;
            return Valid("image/webp", [".webp"], width, height);
        }

        return null;
    }

    private static ImageInfo? Valid(string contentType, string[] extensions, int width, int height)
        => width > 0 && height > 0 ? new ImageInfo(contentType, extensions, width, height) : null;

    private static int ReadFully(Stream s, Span<byte> buffer)
    {
        var total = 0;
        while (total < buffer.Length)
        {
            var n = s.Read(buffer[total..]);
            if (n == 0)
            {
                break;
            }

            total += n;
        }

        return total;
    }

    private static void ReadExactly(Stream s, Span<byte> buffer)
    {
        if (ReadFully(s, buffer) != buffer.Length)
        {
            throw new EndOfStreamException();
        }
    }

    private static int ReadByte(Stream s)
    {
        var b = s.ReadByte();
        return b < 0 ? throw new EndOfStreamException() : b;
    }

    private static void Skip(Stream s, int count)
    {
        if (s.CanSeek)
        {
            if (s.Position + count > s.Length)
            {
                throw new EndOfStreamException();
            }

            s.Seek(count, SeekOrigin.Current);
            return;
        }

        Span<byte> sink = stackalloc byte[512];
        while (count > 0)
        {
            var n = s.Read(sink[..Math.Min(sink.Length, count)]);
            if (n == 0)
            {
                throw new EndOfStreamException();
            }

            count -= n;
        }
    }
}
