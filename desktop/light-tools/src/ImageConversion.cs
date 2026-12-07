using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;

namespace LightTools
{
    internal enum PictureFormat { Png, Jpeg, Bmp }
    internal sealed class PictureInfo
    {
        internal int Width, Height;
        internal PictureFormat Format;
    }
    internal static class ImageConversion
    {
        internal const long MaxBytes = 32L * 1024 * 1024;
        internal const long MaxPixels = 8000000;
        internal const int MaxSide = 8192;
        internal static string Extension(PictureFormat format) { return format == PictureFormat.Png ? ".png" : format == PictureFormat.Jpeg ? ".jpg" : ".bmp"; }
        private static PictureFormat FileFormat(string path)
        {
            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".png") return PictureFormat.Png;
            if (ext == ".jpg" || ext == ".jpeg") return PictureFormat.Jpeg;
            if (ext == ".bmp") return PictureFormat.Bmp;
            throw new InvalidOperationException("不支持此格式。请选择 PNG、JPEG 或 BMP 图片。");
        }
        private static PictureInfo Dimensions(long width, long height, PictureFormat format)
        {
            if (width <= 0 || height <= 0 || width > MaxSide || height > MaxSide || width * height > MaxPixels)
                throw new InvalidOperationException("图片过大或尺寸无效：最多 800 万像素、单边 8192。");
            return new PictureInfo { Width = (int)width, Height = (int)height, Format = format };
        }
        private static uint Big32(BinaryReader r) { byte[] b = r.ReadBytes(4); if (b.Length != 4) throw new EndOfStreamException(); return ((uint)b[0] << 24) | ((uint)b[1] << 16) | ((uint)b[2] << 8) | b[3]; }
        private static int Big16(BinaryReader r) { return (r.ReadByte() << 8) | r.ReadByte(); }
        internal static PictureInfo Inspect(string path)
        { using (FileStream input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read)) return Inspect(input, path); }
        private static PictureInfo Inspect(FileStream input, string path)
        {
            if (input.Length > MaxBytes) throw new InvalidOperationException("文件过大：最大支持 32 MiB。");
            if (input.Length < 16) throw new InvalidOperationException("图片不完整或已损坏。");
            PictureFormat expected = FileFormat(path); PictureInfo info;
            try
            {
                BinaryReader r = new BinaryReader(input); input.Position = 0;
                byte[] magic = r.ReadBytes(8); input.Position = 0;
                if (magic.SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }))
                {
                    input.Position = 8; if (Big32(r) != 13 || Big32(r) != 0x49484452) throw new InvalidDataException();
                    long width = Big32(r), height = Big32(r); info = Dimensions(width, height, PictureFormat.Png);
                    // Reject animation explicitly; do not silently discard frames.
                    input.Position = 8;
                    int chunks = 0;
                    while (input.Position < input.Length)
                    {
                        if (++chunks > 4096) throw new InvalidOperationException("图片结构过于复杂，请先重新导出。");
                        uint length = Big32(r), type = Big32(r);
                        if (length > input.Length - input.Position - 4) throw new InvalidDataException();
                        if (type == 0x6163544c) throw new InvalidOperationException("暂不支持动画 PNG，请先导出静态图片。");
                        input.Position += length + 4L;
                        if (type == 0x49454e44) break;
                    }
                }
                else if (magic[0] == 0xff && magic[1] == 0xd8)
                {
                    input.Position = 2; info = null;
                    int segments = 0;
                    while (input.Position < input.Length)
                    {
                        if (++segments > 4096) throw new InvalidOperationException("图片结构过于复杂，请先重新导出。");
                        if (r.ReadByte() != 0xff) throw new InvalidDataException();
                        int marker; do { marker = r.ReadByte(); } while (marker == 0xff);
                        if (marker == 0xda || marker == 0xd9) break;
                        if (marker == 1 || (marker >= 0xd0 && marker <= 0xd7)) continue;
                        int length = Big16(r); if (length < 2 || length - 2 > input.Length - input.Position) throw new InvalidDataException();
                        if (marker == 0xc0 || marker == 0xc1 || marker == 0xc2)
                        {
                            if (length < 8 || r.ReadByte() != 8) throw new InvalidDataException();
                            int height = Big16(r), width = Big16(r); info = Dimensions(width, height, PictureFormat.Jpeg); break;
                        }
                        input.Position += length - 2;
                    }
                    if (info == null) throw new InvalidDataException();
                }
                else if (magic[0] == 'B' && magic[1] == 'M')
                {
                    input.Position = 2; uint declared = r.ReadUInt32(); r.ReadUInt32(); uint offset = r.ReadUInt32(), dib = r.ReadUInt32();
                    if (declared != input.Length || offset >= input.Length || (dib != 40 && dib != 108 && dib != 124) || offset < 14 + dib) throw new InvalidDataException();
                    long width = r.ReadInt32(), height = Math.Abs((long)r.ReadInt32()); int planes = r.ReadUInt16(), bits = r.ReadUInt16(); uint compression = r.ReadUInt32();
                    info = Dimensions(width, height, PictureFormat.Bmp);
                    if (planes != 1 || !new[] { 1, 4, 8, 16, 24, 32 }.Contains(bits) || (compression != 0 && compression != 3)) throw new InvalidDataException();
                    long bytes = ((width * bits + 31) / 32) * 4 * height;
                    if (bytes > input.Length - offset) throw new InvalidDataException();
                }
                else throw new InvalidOperationException("文件内容不是支持的 PNG、JPEG 或 BMP 图片。");
                if (info.Format != expected) throw new InvalidOperationException("扩展名与图片实际格式不符，请确认文件后重试。");
                return info;
            }
            catch (EndOfStreamException) { throw new InvalidOperationException("图片不完整或已损坏。"); }
            catch (InvalidDataException) { throw new InvalidOperationException("图片头无效或暂不支持此编码，请先导出标准图片。"); }
        }
        internal static void ValidateDestination(string source, string destination, PictureFormat format)
        {
            if (!Enum.IsDefined(typeof(PictureFormat), format)) throw new InvalidOperationException("不支持的目标格式。");
            if (String.Equals(Path.GetFullPath(source), Path.GetFullPath(destination), StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("不能覆盖原文件，请选择新的文件名。");
            if (File.Exists(destination) || Directory.Exists(destination)) throw new InvalidOperationException("目标已存在，请选择新的文件名；轻转换不覆盖已有文件。");
            if (FileFormat(destination) != format) throw new InvalidOperationException("目标扩展名与所选格式不符。");
        }
        // Decode only in the short-lived, memory-limited worker in production.
        internal static void EncodeToNewFile(string source, string staged, PictureFormat format)
        {
            using (FileStream input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                PictureInfo header = Inspect(input, source); input.Position = 0;
                using (Image image = Image.FromStream(input, false, true))
                {
                    if (image.Width != header.Width || image.Height != header.Height) throw new InvalidOperationException("图片尺寸与文件头不一致。");
                    Guid raw = header.Format == PictureFormat.Png ? ImageFormat.Png.Guid : header.Format == PictureFormat.Jpeg ? ImageFormat.Jpeg.Guid : ImageFormat.Bmp.Guid;
                    if (image.RawFormat.Guid != raw) throw new InvalidOperationException("图片格式不一致。");
                    using (Bitmap bitmap = new Bitmap(header.Width, header.Height, format == PictureFormat.Png ? PixelFormat.Format32bppArgb : PixelFormat.Format24bppRgb))
                    {
                        using (Graphics g = Graphics.FromImage(bitmap)) { g.Clear(format == PictureFormat.Png ? Color.Transparent : Color.White); g.DrawImageUnscaled(image, 0, 0); }
                        using (FileStream output = new FileStream(staged, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                        {
                            if (format == PictureFormat.Jpeg)
                            {
                                ImageCodecInfo codec = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid);
                                using (EncoderParameters quality = new EncoderParameters(1)) { quality.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 90L); bitmap.Save(output, codec, quality); }
                            }
                            else bitmap.Save(output, format == PictureFormat.Png ? ImageFormat.Png : ImageFormat.Bmp);
                            output.Flush(true);
                        }
                    }
                }
            }
        }
    }
}
