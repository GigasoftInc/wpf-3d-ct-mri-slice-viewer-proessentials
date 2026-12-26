using System;
using System.Collections.Generic;
using System.Numerics;
using Gigasoft.ProEssentials.Structs;

namespace HeadScanWpf
{
    /// <summary>Fills the cut through a volume with colored triangles that end exactly at the outline of the solid.</summary>
    public static class SliceMesh
    {
        /// <param name="color">Packed color for a voxel position in the slice.</param>
        public static void Build(Volume volume, float level, int z, Func<int, int, int> color, List<TriangleData> result)
        {
            Span<Vector3> outline = stackalloc Vector3[8];
            Span<int> cornerX = stackalloc int[] { 0, 1, 1, 0 }, cornerY = stackalloc int[] { 0, 0, 1, 1 };
            Span<float> value = stackalloc float[4];

            for (int y = 0; y < volume.Height - 1; y++)
                for (int x = 0; x < volume.Width - 1; x++)
                {
                    int solidCorner = -1;
                    for (int k = 0; k < 4; k++)
                    {
                        value[k] = volume[x + cornerX[k], y + cornerY[k], z];
                        if (solidCorner < 0 && value[k] >= level) solidCorner = k;
                    }
                    if (solidCorner < 0) continue;

                    int n = 0;
                    for (int k = 0; k < 4; k++)
                    {
                        int next = (k + 1) % 4;
                        if (value[k] >= level) outline[n++] = Point(volume, x + cornerX[k], y + cornerY[k], z);
                        if (value[k] >= level != value[next] >= level)
                        {
                            float t = (level - value[k]) / (value[next] - value[k]);
                            outline[n++] = Point(volume, x + cornerX[k] + (cornerX[next] - cornerX[k]) * t, y + cornerY[k] + (cornerY[next] - cornerY[k]) * t, z);
                        }
                    }

                    int c = color(x + cornerX[solidCorner], y + cornerY[solidCorner]);
                    for (int k = 2; k < n; k++)
                        result.Add(new TriangleData
                        {
                            Vertice0X = outline[0].X, Vertice0Y = outline[0].Y, Vertice0Z = outline[0].Z,
                            Vertice1X = outline[k - 1].X, Vertice1Y = outline[k - 1].Y, Vertice1Z = outline[k - 1].Z,
                            Vertice2X = outline[k].X, Vertice2Y = outline[k].Y, Vertice2Z = outline[k].Z,
                            PolyColor = c
                        });
                }
        }

        static Vector3 Point(Volume volume, float x, float y, float z)
        {
            var p = volume.ToChart(x, y, z);
            return new Vector3(p.X, p.Y, p.Z);
        }
    }
}
