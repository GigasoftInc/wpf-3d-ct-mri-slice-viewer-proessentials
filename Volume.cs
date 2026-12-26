using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace HeadScanWpf
{
    public enum VoxelFormat { UInt8, Int16, UInt16, Float32 }

    /// <summary>
    /// A block of evenly spaced values: a CT or MRI scan, an industrial part scan, a simulation result.
    /// Values are ordered x first, then y, then z. In the chart, z points up.
    /// For DICOM medical data, read the slices with a DICOM library and pass the values and spacing to this class.
    /// </summary>
    public sealed class Volume
    {
        public int Width { get; }
        public int Height { get; }
        public int Depth { get; }

        /// <summary>Distance between neighboring values, in any unit as long as it is the same for all three.</summary>
        public float SpacingX { get; }
        public float SpacingY { get; }
        public float SpacingZ { get; }

        public float[] Values { get; }

        public Volume(int width, int height, int depth, float[] values, float spacingX = 1, float spacingY = 1, float spacingZ = 1)
        {
            if (width < 1 || height < 1 || depth < 1)
                throw new ArgumentException("Width, height and depth must be at least 1.");
            if (!(spacingX > 0 && spacingY > 0 && spacingZ > 0))
                throw new ArgumentException("Spacing must be greater than zero.");
            if (values.LongLength != (long)width * height * depth)
                throw new ArgumentException($"Expected {(long)width * height * depth} values, got {values.LongLength}.");

            Width = width; Height = height; Depth = depth; Values = values;
            SpacingX = spacingX; SpacingY = spacingY; SpacingZ = spacingZ;
            ChartScale = 20f / Math.Max(1e-20f, Math.Max((width - 1) * spacingX, Math.Max((height - 1) * spacingY, (depth - 1) * spacingZ)));
        }

        public float this[int x, int y, int z] => Values[(z * Height + y) * Width + x];

        /// <summary>Value between the voxels, by linear interpolation. Positions outside are moved to the edge.</summary>
        public float Sample(float x, float y, float z)
        {
            x = Math.Clamp(x, 0, Width - 1); y = Math.Clamp(y, 0, Height - 1); z = Math.Clamp(z, 0, Depth - 1);
            int x0 = (int)x, y0 = (int)y, z0 = (int)z;
            int x1 = Math.Min(x0 + 1, Width - 1), y1 = Math.Min(y0 + 1, Height - 1), z1 = Math.Min(z0 + 1, Depth - 1);
            float fx = x - x0, fy = y - y0, fz = z - z0;

            float Row(int row, int plane) { float a = this[x0, row, plane]; return a + (this[x1, row, plane] - a) * fx; }
            float low = Row(y0, z0), high = Row(y0, z1);
            low += (Row(y1, z0) - low) * fy;
            high += (Row(y1, z1) - high) * fy;
            return low + (high - low) * fz;
        }

        /// <summary>
        /// Reads a raw file without a header. Each value becomes stored value * scale + offset.
        /// </summary>
        public static Volume Load(string path, int width, int height, int depth, VoxelFormat format,
            float spacingX = 1, float spacingY = 1, float spacingZ = 1, float scale = 1, float offset = 0, bool bigEndian = false)
        {
            int bytesPerValue = format == VoxelFormat.UInt8 ? 1 : format == VoxelFormat.Float32 ? 4 : 2;
            long count = (long)width * height * depth;

            using FileStream file = File.OpenRead(path);
            if (file.Length != count * bytesPerValue)
                throw new InvalidDataException($"{Path.GetFileName(path)} has {file.Length} bytes. " +
                    $"{width} x {height} x {depth} values of type {format} need {count * bytesPerValue}.");
            if (count > Array.MaxLength)
                throw new NotSupportedException("The volume has too many values for one array.");

            float[] values = new float[count];
            int rowValues = width * height;
            byte[] slice = new byte[rowValues * bytesPerValue];
            for (int z = 0; z < depth; z++)
            {
                file.ReadExactly(slice);
                Convert(slice, values.AsSpan(z * rowValues, rowValues), format, bigEndian, scale, offset);
            }
            return new Volume(width, height, depth, values, spacingX, spacingY, spacingZ);
        }

        static void Convert(byte[] from, Span<float> to, VoxelFormat format, bool bigEndian, float scale, float offset)
        {
            if (format == VoxelFormat.UInt8)
            {
                for (int i = 0; i < to.Length; i++) to[i] = from[i] * scale + offset;
            }
            else if (format == VoxelFormat.Float32)
            {
                Span<int> bits = MemoryMarshal.Cast<byte, int>(from);
                for (int i = 0; i < to.Length; i++)
                    to[i] = BitConverter.Int32BitsToSingle(bigEndian ? BinaryPrimitives.ReverseEndianness(bits[i]) : bits[i]) * scale + offset;
            }
            else
            {
                Span<short> words = MemoryMarshal.Cast<byte, short>(from);
                for (int i = 0; i < to.Length; i++)
                {
                    short w = bigEndian ? BinaryPrimitives.ReverseEndianness(words[i]) : words[i];
                    to[i] = (format == VoxelFormat.Int16 ? w : (ushort)w) * scale + offset;
                }
            }
        }

        /// <summary>
        /// Chart units per unit of spacing. TriangleData uses a fixed space of -10 to 10, and the longest side fills it.
        /// </summary>
        public float ChartScale { get; }

        /// <summary>Chart position of a voxel position. Chart X is x, chart Y (up) is z, chart Z is y.</summary>
        public (float X, float Y, float Z) ToChart(float x, float y, float z)
        {
            float s = ChartScale;
            return ((x - (Width - 1) * 0.5f) * SpacingX * s, (z - (Depth - 1) * 0.5f) * SpacingZ * s, (y - (Height - 1) * 0.5f) * SpacingY * s);
        }

        /// <summary>
        /// Removes loose solid pieces and fills enclosed cavities, so a mesh of the result shows the outside only.
        /// Keeps the largest piece, or every piece of at least minimumVoxels when that is given.
        /// </summary>
        public Volume Isolate(float level, int minimumVoxels = 0)
        {
            byte[] mark = new byte[Values.Length];
            int[] queue = new int[Values.Length];

            var pieces = new List<(int Start, int Size)>();
            for (int i = 0; i < Values.Length; i++)
                if (mark[i] == 0 && Values[i] >= level)
                    pieces.Add((i, Fill(i, true, level, 1, mark, queue)));
            if (pieces.Count == 0) return this;

            pieces.Sort((a, b) => b.Size.CompareTo(a.Size));
            Array.Clear(mark);
            for (int k = 0; k < pieces.Count; k++)
                if (k == 0 || minimumVoxels > 0 && pieces[k].Size >= minimumVoxels)
                    Fill(pieces[k].Start, true, level, 1, mark, queue);

            // Everything reachable from the faces of the block without crossing a kept piece is outside.
            for (int z = 0; z < Depth; z++)
                for (int y = 0; y < Height; y++)
                {
                    bool face = z == 0 || z == Depth - 1 || y == 0 || y == Height - 1;
                    for (int x = 0; x < Width; x += face ? 1 : Math.Max(1, Width - 1))
                    {
                        int i = (z * Height + y) * Width + x;
                        if (mark[i] == 0) Fill(i, false, level, 2, mark, queue);
                    }
                }

            float empty = float.MaxValue;
            foreach (float v in Values) if (v < empty) empty = v;
            if (!(empty < level)) empty = level - 1;

            float[] result = new float[Values.Length];
            for (int i = 0; i < result.Length; i++)
            {
                float v = Values[i];
                bool solid = v >= level;
                if (mark[i] == 2) result[i] = solid ? empty : v;
                else result[i] = solid ? v : level;
            }
            return new Volume(Width, Height, Depth, result, SpacingX, SpacingY, SpacingZ);
        }

        // Marks all voxels connected to the start. Solid only, or everything that is not yet marked.
        int Fill(int start, bool solidOnly, float level, byte value, byte[] mark, int[] queue)
        {
            int head = 0, tail = 0, layer = Width * Height;
            mark[start] = value;
            queue[tail++] = start;
            while (head < tail)
            {
                int i = queue[head++], x = i % Width, y = i / Width % Height, z = i / layer;
                if (x > 0) Visit(i - 1);
                if (x < Width - 1) Visit(i + 1);
                if (y > 0) Visit(i - Width);
                if (y < Height - 1) Visit(i + Width);
                if (z > 0) Visit(i - layer);
                if (z < Depth - 1) Visit(i + layer);
            }
            return tail;

            void Visit(int i)
            {
                if (mark[i] != 0 || solidOnly && !(Values[i] >= level)) return;
                mark[i] = value;
                queue[tail++] = i;
            }
        }
    }
}
