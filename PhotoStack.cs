using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HeadScanWpf
{
    /// <summary>A stack of equally large, equally spaced color pictures. Read from a zip file, in name order.</summary>
    public sealed class PhotoStack
    {
        readonly byte[][] slices;
        readonly int width, height;
        readonly float spacing;

        PhotoStack(byte[][] slices, int width, int height, float spacing)
        {
            this.slices = slices; this.width = width; this.height = height; this.spacing = spacing;
        }

        /// <param name="spacing">Distance between pixels and between pictures.</param>
        public static PhotoStack Load(string zipPath, float spacing)
        {
            byte[][] files;
            using (ZipArchive zip = ZipFile.OpenRead(zipPath))
                files = zip.Entries.OrderBy(e => e.FullName, StringComparer.Ordinal).Select(ReadAll).ToArray();

            var slices = new byte[files.Length][];
            var widths = new int[files.Length];
            var heights = new int[files.Length];
            Parallel.For(0, files.Length, i =>
            {
                var frame = BitmapFrame.Create(new MemoryStream(files[i]), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                var picture = new FormatConvertedBitmap(frame, PixelFormats.Bgr24, null, 0);
                widths[i] = picture.PixelWidth;
                heights[i] = picture.PixelHeight;
                slices[i] = new byte[widths[i] * heights[i] * 3];
                picture.CopyPixels(slices[i], widths[i] * 3, 0);
            });
            if (files.Length == 0 || widths.Distinct().Count() > 1 || heights.Distinct().Count() > 1)
                throw new InvalidDataException($"{Path.GetFileName(zipPath)} must hold pictures of one size.");
            return new PhotoStack(slices, widths[0], heights[0], spacing);
        }

        static byte[] ReadAll(ZipArchiveEntry entry)
        {
            using Stream from = entry.Open();
            using var to = new MemoryStream();
            from.CopyTo(to);
            return to.ToArray();
        }

        /// <summary>Color at a position. False where the pictures have no data, which is stored as black.</summary>
        public bool TryGetColor(float x, float y, float z, out byte red, out byte green, out byte blue)
        {
            int column = (int)(x / spacing + 0.5f), row = (int)(y / spacing + 0.5f), slice = (int)(z / spacing + 0.5f);
            red = green = blue = 0;
            if (column < 0 || row < 0 || slice < 0 || column >= width || row >= height || slice >= slices.Length) return false;

            byte[] pixels = slices[slice];
            int i = (row * width + column) * 3;
            blue = pixels[i]; green = pixels[i + 1]; red = pixels[i + 2];
            return red + green + blue > 24;
        }
    }
}
