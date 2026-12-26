using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading.Tasks;
using System.Windows.Media;
using Gigasoft.ProEssentials.Structs;

namespace HeadScanWpf
{
    /// <summary>
    /// Turns a volume into triangles for a Pe3do chart with PolyMode.PolygonData and DllProperties.TriangleData.
    /// The surface runs where the values cross the level. It is closed, also where the solid reaches the edge of the volume.
    ///
    /// Triangles are ordered from the bottom up. To show only the part below a horizontal plane,
    /// send the first CountBelow(plane) triangles plus the ones from CutEdge(plane).
    /// </summary>
    public sealed class SurfaceMesh
    {
        // Marks positions next to the volume, where there is no data.
        const float Outside = float.NegativeInfinity;

        readonly Volume volume;
        readonly int[] layerStart;

        public TriangleData[] Triangles { get; }

        SurfaceMesh(Volume volume, TriangleData[] triangles, int[] layerStart)
        {
            this.volume = volume;
            this.layerStart = layerStart;
            Triangles = triangles;
        }

        /// <summary>Number of triangles, from the start of the array, that lie completely below voxel plane z.</summary>
        public int CountBelow(int z) => layerStart[Math.Clamp(z + 1, 0, layerStart.Length - 1)];

        /// <summary>
        /// Adds the triangles that cross voxel plane z, trimmed to the part below it, so the cut has a clean edge.
        /// </summary>
        public void CutEdge(int z, List<TriangleData> result)
        {
            if (z < 0 || z >= volume.Depth) return;
            float height = volume.ToChart(0, 0, z).Y;
            Span<Vector3> corner = stackalloc Vector3[3], kept = stackalloc Vector3[4];

            for (int i = CountBelow(z), end = CountBelow(z + 1); i < end; i++)
            {
                TriangleData t = Triangles[i];
                corner[0] = new Vector3(t.Vertice0X, t.Vertice0Y, t.Vertice0Z);
                corner[1] = new Vector3(t.Vertice1X, t.Vertice1Y, t.Vertice1Z);
                corner[2] = new Vector3(t.Vertice2X, t.Vertice2Y, t.Vertice2Z);

                int n = 0;
                for (int k = 0; k < 3; k++)
                {
                    Vector3 a = corner[k], b = corner[(k + 1) % 3];
                    if (a.Y <= height) kept[n++] = a;
                    if (a.Y < height && b.Y > height || a.Y > height && b.Y < height)
                    {
                        // Always from the lower to the upper end, so neighboring triangles get the same point.
                        Vector3 low = a.Y < b.Y ? a : b, high = a.Y < b.Y ? b : a;
                        Vector3 p = Vector3.Lerp(low, high, (height - low.Y) / (high.Y - low.Y));
                        p.Y = height;
                        kept[n++] = p;
                    }
                }
                if (n >= 3) result.Add(Triangle(kept[0], kept[1], kept[2], t.PolyColor));
                if (n == 4) result.Add(Triangle(kept[0], kept[2], kept[3], t.PolyColor));
            }
        }

        /// <summary>Builds the surface on all processor cores. Values equal to or above the level are solid.</summary>
        public static SurfaceMesh Build(Volume volume, float level, Color color)
        {
            // Red is the low byte of PolyColor.
            int polyColor = color.A << 24 | color.B << 16 | color.G << 8 | color.R;

            // Layer z lies between voxel planes z and z + 1. The first and last one touch the outside.
            int layers = volume.Depth + 1;
            int parts = Math.Min(layers, Environment.ProcessorCount * 4);
            var partTriangles = new List<TriangleData>[parts];
            int[] layerCount = new int[layers];

            Parallel.For(0, parts, part =>
            {
                int first = (int)((long)layers * part / parts) - 1;
                int last = (int)((long)layers * (part + 1) / parts) - 1;
                partTriangles[part] = BuildLayers(volume, level, polyColor, first, last, layerCount);
            });

            int[] layerStart = new int[layers + 1];
            for (int i = 0; i < layers; i++) layerStart[i + 1] = checked(layerStart[i] + layerCount[i]);

            var triangles = new TriangleData[layerStart[layers]];
            Parallel.For(0, parts, part => partTriangles[part].CopyTo(triangles, layerStart[(int)((long)layers * part / parts)]));
            return new SurfaceMesh(volume, triangles, layerStart);
        }

        // Surface nets: one point in every cell the surface passes through, one quad for every crossed grid edge.
        static List<TriangleData> BuildLayers(Volume volume, float level, int color, int first, int last, int[] layerCount)
        {
            int stride = volume.Width + 2, rows = volume.Height + 2;
            float[] low = new float[stride * rows], high = new float[stride * rows];
            var points = new Vector3[stride * rows];
            var pointsBelow = new Vector3[stride * rows];
            var result = new List<TriangleData>();

            ReadPlane(volume, first - 1, low);
            ReadPlane(volume, first, high);
            FindPoints(volume, level, first - 1, low, high, points);

            for (int z = first; z < last; z++)
            {
                (low, high) = (high, low);
                (points, pointsBelow) = (pointsBelow, points);
                ReadPlane(volume, z + 1, high);
                FindPoints(volume, level, z, low, high, points);

                int before = result.Count;
                for (int y = 0; y < rows - 1; y++)
                    for (int x = 0; x < stride - 1; x++)
                    {
                        int i = y * stride + x;
                        bool solid = low[i] >= level;
                        if (y > 0 && solid != low[i + 1] >= level)
                            AddQuad(result, solid, points[i], points[i - stride], pointsBelow[i - stride], pointsBelow[i], color);
                        if (x > 0 && solid != low[i + stride] >= level)
                            AddQuad(result, solid, points[i], pointsBelow[i], pointsBelow[i - 1], points[i - 1], color);
                        if (x > 0 && y > 0 && solid != high[i] >= level)
                            AddQuad(result, solid, points[i], points[i - 1], points[i - 1 - stride], points[i - stride], color);
                    }
                layerCount[z + 1] = result.Count - before;
            }
            return result;
        }

        // Copies one voxel plane with a border of one outside position all around.
        static void ReadPlane(Volume volume, int z, float[] plane)
        {
            Array.Fill(plane, Outside);
            if (z < 0 || z >= volume.Depth) return;
            int width = volume.Width, stride = width + 2;
            for (int y = 0; y < volume.Height; y++)
                Array.Copy(volume.Values, (z * volume.Height + y) * width, plane, (y + 1) * stride + 1, width);
        }

        // The point of a cell is the average of the places where the surface crosses the cell's edges.
        static void FindPoints(Volume volume, float level, int z, float[] low, float[] high, Vector3[] points)
        {
            int stride = volume.Width + 2;
            Span<float> v = stackalloc float[8];
            for (int y = 0; y <= volume.Height; y++)
                for (int x = 0; x <= volume.Width; x++)
                {
                    int i = y * stride + x;
                    v[0] = low[i]; v[1] = low[i + 1]; v[2] = low[i + stride]; v[3] = low[i + stride + 1];
                    v[4] = high[i]; v[5] = high[i + 1]; v[6] = high[i + stride]; v[7] = high[i + stride + 1];

                    int solid = 0;
                    for (int c = 0; c < 8; c++) if (v[c] >= level) solid++;
                    if (solid == 0 || solid == 8) continue;

                    Vector3 sum = Vector3.Zero;
                    int crossings = 0;
                    for (int c = 0; c < 8; c++)
                        for (int axis = 1; axis < 8; axis <<= 1)
                        {
                            if ((c & axis) != 0) continue;
                            float a = v[c], b = v[c | axis];
                            if (a >= level == b >= level) continue;

                            float t = a == Outside ? 1 : b == Outside ? 0 : (level - a) / (b - a);
                            sum += new Vector3((c & 1) + (axis == 1 ? t : 0), (c >> 1 & 1) + (axis == 2 ? t : 0), (c >> 2) + (axis == 4 ? t : 0));
                            crossings++;
                        }
                    sum /= crossings;
                    var p = volume.ToChart(x - 1 + sum.X, y - 1 + sum.Y, z + sum.Z);
                    points[i] = new Vector3(p.X, p.Y, p.Z);
                }
        }

        // The corner order decides which side is lit. It is chosen so that the light falls on the outside.
        static void AddQuad(List<TriangleData> result, bool solid, Vector3 a, Vector3 b, Vector3 c, Vector3 d, int color)
        {
            if (!solid) (b, d) = (d, b);
            result.Add(Triangle(a, b, c, color));
            result.Add(Triangle(a, c, d, color));
        }

        static TriangleData Triangle(Vector3 a, Vector3 b, Vector3 c, int color) => new TriangleData
        {
            Vertice0X = a.X, Vertice0Y = a.Y, Vertice0Z = a.Z,
            Vertice1X = b.X, Vertice1Y = b.Y, Vertice1Z = b.Z,
            Vertice2X = c.X, Vertice2Y = c.Y, Vertice2Z = c.Z,
            PolyColor = color
        };
    }
}
