using System;

namespace HeadScanWpf
{
    public enum SliceSource { Ct, Mri, Photo }

    public enum Palette { Grey, Bone, Hot }

    /// <summary>
    /// Decides the color of every position in the head, for the flat slices and for the cut in 3D.
    /// Colors are packed the way TriangleData.PolyColor and PointColors expect them, with red in the low byte.
    /// </summary>
    public sealed class SliceColors
    {
        static readonly int[][] Grey = { new[] { 0, 0, 0 }, new[] { 255, 255, 255 } };
        static readonly int[][] Bone = { new[] { 0, 0, 0 }, new[] { 84, 84, 116 }, new[] { 167, 199, 199 }, new[] { 255, 255, 255 } };
        static readonly int[][] Hot = { new[] { 0, 0, 0 }, new[] { 230, 30, 0 }, new[] { 255, 210, 0 }, new[] { 255, 255, 255 } };

        readonly Volume ct, mri;
        readonly PhotoStack photos;
        readonly float skinLevel;
        readonly int[] greyTable = MakeTable(Grey);
        int[] table;

        /// <param name="skinLevel">CT value of the skin. The photos are only shown inside it.</param>
        public SliceColors(Volume ct, Volume mri, PhotoStack photos, float skinLevel)
        {
            this.ct = ct; this.mri = mri; this.photos = photos; this.skinLevel = skinLevel;
            SetPalette(Palette.Grey);
            SetSource(SliceSource.Ct);
        }

        public SliceSource Source { get; private set; }

        /// <summary>Value in the middle of the palette, and the range of values the palette covers.</summary>
        public float Level { get; set; }
        public float Window { get; set; }

        /// <summary>Selects the scan and a level and window that suit it.</summary>
        public void SetSource(SliceSource source)
        {
            Source = source;
            Level = source == SliceSource.Mri ? 95 : 250;
            Window = source == SliceSource.Mri ? 190 : 1100;
        }

        public void SetPalette(Palette palette) => table = MakeTable(palette == Palette.Bone ? Bone : palette == Palette.Hot ? Hot : Grey);

        /// <summary>Packed color at a position in mm.</summary>
        public int At(float x, float y, float z)
        {
            if (Source == SliceSource.Mri) return Lookup(Value(mri, x, y, z), Level, Window, table);
            if (Source == SliceSource.Ct) return Lookup(Value(ct, x, y, z), Level, Window, table);

            float value = Value(ct, x, y, z);
            if (value < skinLevel) return Pack(0, 0, 0);

            // The photos do not reach the outer ears and the tip of the nose. The CT fills in there.
            return photos.TryGetColor(x, y, z, out byte red, out byte green, out byte blue)
                ? Pack(red, green, blue)
                : Lookup(value, 50, 700, greyTable);
        }

        static float Value(Volume volume, float x, float y, float z) =>
            volume.Sample(x / volume.SpacingX, y / volume.SpacingY, z / volume.SpacingZ);

        static int Lookup(float value, float level, float window, int[] table) =>
            table[(int)Math.Clamp((value - level) / window * 255 + 127.5f, 0, 255)];

        static int[] MakeTable(int[][] stops)
        {
            var result = new int[256];
            for (int i = 0; i < 256; i++)
            {
                float p = i / 255f * (stops.Length - 1);
                int k = Math.Min((int)p, stops.Length - 2);
                int Mix(int c) => (int)(stops[k][c] + (stops[k + 1][c] - stops[k][c]) * (p - k) + 0.5f);
                result[i] = Pack(Mix(0), Mix(1), Mix(2));
            }
            return result;
        }

        static int Pack(int red, int green, int blue) => unchecked((int)0xFF000000) | blue << 16 | green << 8 | red;
    }
}
