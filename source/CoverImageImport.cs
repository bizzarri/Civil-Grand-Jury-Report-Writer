using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

internal static class CoverImageImport
{
    internal const int StoredByteLimit = 2 * 1024 * 1024; // Go engine draft limit
    internal const int MaxEdge = 1800;
    private const int SourceByteLimit = 40 * 1024 * 1024;
    private const long SourcePixelLimit = 64L * 1000 * 1000;

    internal static byte[] Read(string path)
    {
        using (var file = File.OpenRead(path))
        {
            if (file.Length > SourceByteLimit)
                throw new IOException("Choose a PNG or JPEG cover image of 40 MB or less.");

            try
            {
                using (var image = Image.FromStream(file, useEmbeddedColorManagement: true))
                {
                    bool jpeg = image.RawFormat.Equals(ImageFormat.Jpeg);
                    if (!jpeg && !image.RawFormat.Equals(ImageFormat.Png))
                        throw new IOException("Choose a readable PNG or JPEG cover image.");

                    if ((long)image.Width * image.Height > SourcePixelLimit)
                        throw new IOException("Choose a cover image of 64 megapixels or less.");

                    RotateFlipType rotation = jpeg ? ReadOrientation(image) : RotateFlipType.RotateNoneFlipNone;
                    if (file.Length <= StoredByteLimit && Math.Max(image.Width, image.Height) <= MaxEdge &&
                        rotation == RotateFlipType.RotateNoneFlipNone)
                    {
                        file.Position = 0;
                        using (var reader = new BinaryReader(file, System.Text.Encoding.UTF8, leaveOpen: true))
                        {
                            int length = (int)file.Length;
                            byte[] original = reader.ReadBytes(length);
                            if (original.Length != length)
                                throw new IOException("The cover image changed while it was being read. Please choose it again.");
                            return original;
                        }
                    }

                    if (rotation != RotateFlipType.RotateNoneFlipNone)
                        image.RotateFlip(rotation);

                    return Resize(image, jpeg);
                }
            }
            catch (ArgumentException error)
            {
                throw new IOException("The cover image could not be read. Choose a readable PNG or JPEG.", error);
            }
            catch (ExternalException error)
            {
                throw new IOException("The cover image could not be prepared. Choose another PNG or JPEG.", error);
            }
        }
    }

    private static byte[] Resize(Image original, bool jpeg)
    {
        int longestEdge = Math.Max(original.Width, original.Height);
        int targetEdge = Math.Min(longestEdge, MaxEdge);
        ImageCodecInfo jpegEncoder = jpeg ? ImageCodecInfo.GetImageEncoders().Single(codec => codec.FormatID == ImageFormat.Jpeg.Guid) : null;
        using (var quality = new EncoderParameters(1))
        {
            quality.Param[0] = new EncoderParameter(Encoder.Quality, 90L);
            while (targetEdge > 0)
            {
                double scale = (double)targetEdge / longestEdge;
                int width = Math.Max(1, (int)Math.Round(original.Width * scale));
                int height = Math.Max(1, (int)Math.Round(original.Height * scale));
                using (var bitmap = new Bitmap(width, height, jpeg ? PixelFormat.Format24bppRgb : PixelFormat.Format32bppArgb))
                using (var output = new MemoryStream())
                {
                    using (var graphics = Graphics.FromImage(bitmap))
                    using (var attributes = new ImageAttributes())
                    {
                        graphics.CompositingMode = CompositingMode.SourceCopy;
                        graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        attributes.SetWrapMode(WrapMode.TileFlipXY);
                        graphics.DrawImage(original, new Rectangle(0, 0, width, height),
                            0, 0, original.Width, original.Height, GraphicsUnit.Pixel, attributes);
                    }

                    if (jpeg)
                        bitmap.Save(output, jpegEncoder, quality);
                    else
                        bitmap.Save(output, ImageFormat.Png);

                    if (output.Length <= StoredByteLimit)
                        return output.ToArray();
                }

                // A detailed PNG can still be large after the first pass. Keep its alpha
                // channel and render the next size from the original.
                targetEdge = targetEdge * 4 / 5;
            }
        }

        throw new IOException("The cover image could not be reduced to the draft size limit.");
    }

    private static RotateFlipType ReadOrientation(Image image)
    {
        const int exifOrientation = 0x0112;
        if (!image.PropertyIdList.Contains(exifOrientation))
            return RotateFlipType.RotateNoneFlipNone;

        byte[] value = image.GetPropertyItem(exifOrientation).Value;
        if (value == null || value.Length < 2)
            return RotateFlipType.RotateNoneFlipNone;

        switch (BitConverter.ToUInt16(value, 0))
        {
            case 2: return RotateFlipType.RotateNoneFlipX;
            case 3: return RotateFlipType.Rotate180FlipNone;
            case 4: return RotateFlipType.Rotate180FlipX;
            case 5: return RotateFlipType.Rotate90FlipX;
            case 6: return RotateFlipType.Rotate90FlipNone;
            case 7: return RotateFlipType.Rotate270FlipX;
            case 8: return RotateFlipType.Rotate270FlipNone;
            default: return RotateFlipType.RotateNoneFlipNone;
        }
    }
}
