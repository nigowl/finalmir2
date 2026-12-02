using System.Buffers.Binary;

namespace Client.MirObjects;

public sealed record CursorImage(int Width, int Height, int HotspotX, int HotspotY, byte[] Pixels);

public static class CursorReader
{
    public static CursorImage Read(byte[] bytes)
    {
        if (bytes.Length is < 62 or > 1048576) throw new InvalidDataException("光标文件大小无效。");
        int U16(int at) => BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(at, 2));
        int I32(int at) => BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(at, 4));
        if (U16(0) != 0 || U16(2) != 2 || U16(4) != 1) throw new InvalidDataException("光标必须是单帧CUR文件。");
        var width = bytes[6] == 0 ? 256 : bytes[6]; var height = bytes[7] == 0 ? 256 : bytes[7];
        var x = U16(10); var y = U16(12); var length = I32(14); var offset = I32(18);
        if (width > 128 || height > 128 || x >= width || y >= height || offset < 22 || offset > bytes.Length - 40 ||
            length < 40 || length > bytes.Length - offset) throw new InvalidDataException("光标尺寸、热点或图像边界无效。");
        var stride = (width + 31) / 32 * 4;
        var pixelLength = width * height * 4;
        // 原版光标为未压缩32位DIB，AND透明掩码紧随颜色数据，不接受未知格式静默解码。
        if (I32(offset) != 40 || I32(offset + 4) != width || I32(offset + 8) != height * 2 || U16(offset + 12) != 1 ||
            U16(offset + 14) != 32 || I32(offset + 16) != 0 || length < 40 + pixelLength + stride * height)
            throw new InvalidDataException("不支持此光标图像格式。");
        var pixels = new byte[pixelLength]; var alpha = false;
        for (var i = offset + 43; i < offset + 40 + pixelLength; i += 4) alpha |= bytes[i] != 0;
        for (var row = 0; row < height; row++)
        for (var column = 0; column < width; column++)
        {
            var source = offset + 40 + ((height - 1 - row) * width + column) * 4;
            var target = (row * width + column) * 4;
            var mask = bytes[offset + 40 + pixelLength + (height - 1 - row) * stride + column / 8];
            pixels[target] = bytes[source + 2]; pixels[target + 1] = bytes[source + 1]; pixels[target + 2] = bytes[source];
            pixels[target + 3] = (mask & (128 >> (column % 8))) != 0 ? (byte)0 : alpha ? bytes[source + 3] : (byte)255;
        }
        return new(width, height, x, y, pixels);
    }
}
