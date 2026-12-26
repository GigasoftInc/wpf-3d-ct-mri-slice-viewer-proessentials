using System;
using System.Collections.Generic;
using System.Windows.Media;
using Gigasoft.ProEssentials;
using Gigasoft.ProEssentials.Enums;
using Gigasoft.ProEssentials.Structs;

namespace HeadScanWpf
{
    /// <summary>The solid in a Pe3do chart, cut open at a height, with the slice on the cut and a frame for each slice position.</summary>
    public sealed class SolidView
    {
        readonly Pe3doWpf chart;
        readonly Volume volume;
        readonly List<TriangleData> edge = new List<TriangleData>();
        SurfaceMesh mesh;
        TriangleData[] buffer = Array.Empty<TriangleData>();
        int borrowedStart, borrowedCount, lastCount;

        /// <summary>Triangles that lie on the cut.</summary>
        public List<TriangleData> Slice { get; } = new List<TriangleData>();

        public SolidView(Pe3doWpf chart, Volume volume)
        {
            this.chart = chart;
            this.volume = volume;

            chart.PeFunction.Reset();

            // The render engine is set before QuickStyle and ComputeShader.
            chart.PeConfigure.RenderEngine = RenderEngine.Direct3D;
            chart.PeConfigure.PrepareImages = true;
            chart.PeConfigure.CacheBmp = true;

            chart.PeString.MainTitle = "";
            chart.PeString.SubTitle = "";
            chart.PeColor.BitmapGradientMode = false;
            chart.PeColor.QuickStyle = QuickStyle.DarkNoBorder;
            chart.PeColor.Desk = Colors.Black;
            chart.PeColor.GraphBackground = Colors.Black;

            chart.PePlot.PolyMode = PolyMode.PolygonData;
            chart.PePlot.Method = ThreeDGraphPlottingMethod.Two;
            chart.PePlot.Allow.WireFrame = false;
            chart.PePlot.Option.DxFitControlShape = false;
            chart.PeGrid.Option.ShowXAxis = ShowAxis.Empty;
            chart.PeGrid.Option.ShowYAxis = ShowAxis.Empty;
            chart.PeGrid.Option.ShowZAxis = ShowAxis.Empty;

            // Axis ranges equal to the space of TriangleData, so annotations use the same positions.
            chart.PeGrid.Configure.ManualScaleControlX = ManualScaleControl.MinMax;
            chart.PeGrid.Configure.ManualMinX = -10;
            chart.PeGrid.Configure.ManualMaxX = 10;
            chart.PeGrid.Configure.ManualScaleControlY = ManualScaleControl.MinMax;
            chart.PeGrid.Configure.ManualMinY = -10;
            chart.PeGrid.Configure.ManualMaxY = 10;
            chart.PeGrid.Configure.ManualScaleControlZ = ManualScaleControl.MinMax;
            chart.PeGrid.Configure.ManualMinZ = -10;
            chart.PeGrid.Configure.ManualMaxZ = 10;

            chart.PeFunction.SetLight(0, 4F, 3.5F, 6.5F);
            chart.PePlot.Option.LightStrength = 0.4F;
            chart.PePlot.Option.BackLight = 100;

            chart.PeUserInterface.Allow.FocalRect = false;
            chart.PeUserInterface.Allow.Popup = false;
            chart.PeUserInterface.HotSpot.Data = false;
            chart.PeUserInterface.Cursor.PromptTracking = false;
            chart.PeUserInterface.Scrollbar.MouseDraggingX = true;
            chart.PeUserInterface.Scrollbar.MouseDraggingY = true;
            chart.PeUserInterface.Scrollbar.ScrollSmoothness = 4;
            chart.PeUserInterface.Scrollbar.MouseWheelZoomSmoothness = 4;

            chart.PeAnnotation.Show = true;
            chart.PeAnnotation.Graph.Show = true;
            chart.PeAnnotation.InFront = false;
            ResetCamera();
        }

        public void ResetCamera()
        {
            chart.PeUserInterface.Scrollbar.DegreeOfRotation = 215;
            chart.PeUserInterface.Scrollbar.ViewingHeight = 24;
            chart.PePlot.Option.DxZoom = 0.4F;
            chart.PePlot.Option.DxViewportX = 0F;
            chart.PePlot.Option.DxViewportY = 0F;
        }

        public void SetMesh(SurfaceMesh newMesh)
        {
            mesh = newMesh;
            buffer = (TriangleData[])newMesh.Triangles.Clone();
            borrowedCount = 0;
        }

        /// <summary>Sends the solid below voxel plane z, the trimmed edge of the cut, and the slice.</summary>
        public void Cut(int z)
        {
            // The last cut used places behind its own solid part. They get their triangles back first.
            int restore = Math.Min(borrowedCount, mesh.Triangles.Length - borrowedStart);
            if (restore > 0) Array.Copy(mesh.Triangles, borrowedStart, buffer, borrowedStart, restore);

            edge.Clear();
            mesh.CutEdge(z, edge);

            int count = borrowedStart = mesh.CountBelow(z);
            borrowedCount = edge.Count + Slice.Count + 1;
            if (count + borrowedCount > buffer.Length) Array.Resize(ref buffer, count + borrowedCount);
            edge.CopyTo(buffer, count);
            count += edge.Count;
            Slice.CopyTo(buffer, count);
            count += Slice.Count;

            // The chart takes over new triangles when their number changes, so an empty one is added when it did not.
            if (count == lastCount) buffer[count++] = default;
            lastCount = count;

            Api.PEvsetW(chart.PeSpecial.HObject, DllProperties.TriangleData, buffer, count);
            chart.PeData.ComputeShader = true;    // needs the triangles to be there first
            chart.PeFunction.Force3dxVerticeRebuild = true;
        }

        /// <summary>Places a frame around the volume at each slice position, given in voxels.</summary>
        public void SetFrames(int x, int y, int z, Color sagittal, Color coronal, Color axial)
        {
            var low = volume.ToChart(0, 0, 0);
            var high = volume.ToChart(volume.Width - 1, volume.Height - 1, volume.Depth - 1);
            var at = volume.ToChart(x, y, z);

            int i = 0;
            Frame(ref i, axial, k => (k == 1 || k == 2 ? high.X : low.X, at.Y, k == 2 || k == 3 ? high.Z : low.Z));
            Frame(ref i, coronal, k => (k == 1 || k == 2 ? high.X : low.X, k == 2 || k == 3 ? high.Y : low.Y, at.Z));
            Frame(ref i, sagittal, k => (at.X, k == 2 || k == 3 ? high.Y : low.Y, k == 1 || k == 2 ? high.Z : low.Z));
            chart.PeFunction.Force3dxAnnotVerticeRebuild = true;
        }

        void Frame(ref int i, Color color, Func<int, (float X, float Y, float Z)> corner)
        {
            for (int k = 0; k <= 4; k++, i++)
            {
                var p = corner(k % 4);
                chart.PeAnnotation.Graph.X[i] = p.X;
                chart.PeAnnotation.Graph.Y[i] = p.Y;
                chart.PeAnnotation.Graph.Z[i] = p.Z;
                chart.PeAnnotation.Graph.Type[i] = (int)(k == 0 ? GraphAnnotationType.ThickSolidLine : GraphAnnotationType.LineContinue);
                chart.PeAnnotation.Graph.Color[i] = color;
                chart.PeAnnotation.Graph.Text[i] = "";
            }
        }

        public void Redraw()
        {
            chart.PeFunction.Reinitialize();
            chart.Invalidate();
        }
    }
}
