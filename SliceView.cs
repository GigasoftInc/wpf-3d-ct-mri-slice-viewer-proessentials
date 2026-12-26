using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Gigasoft.ProEssentials;
using Gigasoft.ProEssentials.Enums;

namespace HeadScanWpf
{
    /// <summary>
    /// A flat slice in a Pesgo chart. The heat map draws one cell per position, and PointColors gives every cell its color.
    /// Two lines mark where the other slices are.
    /// </summary>
    public sealed class SliceView
    {
        readonly PesgoWpf chart;
        readonly float width, height, cell;
        readonly bool topDown;
        readonly int columns, rows;
        readonly int[] colors;
        bool cellsChanged = true;

        /// <summary>Raised with a position in mm when the user clicks or drags in the slice.</summary>
        public event Action<float, float> Picked;

        /// <param name="width">Size of the slice in mm, left to right.</param>
        /// <param name="height">Size of the slice in mm, bottom to top.</param>
        /// <param name="cell">Size of one cell in mm.</param>
        /// <param name="topDown">True when the vertical position counts from the top.</param>
        public SliceView(PesgoWpf chart, string title, float width, float height, float cell, bool topDown, Color verticalLine, Color horizontalLine)
        {
            this.chart = chart; this.width = width; this.height = height; this.cell = cell; this.topDown = topDown;
            columns = (int)(width / cell) + 1;
            rows = (int)(height / cell) + 1;
            colors = new int[columns * rows];

            chart.PeConfigure.RenderEngine = RenderEngine.Direct3D;
            chart.PeConfigure.PrepareImages = true;
            chart.PeConfigure.CacheBmp = true;

            chart.PeString.MainTitle = title;
            chart.PeString.SubTitle = "";
            chart.PeFont.MainTitle.Font = "Segoe UI";
            chart.PeColor.BitmapGradientMode = false;
            chart.PeColor.QuickStyle = QuickStyle.DarkNoBorder;
            chart.PeColor.Desk = Colors.Black;
            chart.PeColor.GraphBackground = Colors.Black;
            chart.PeConfigure.BorderTypes = TABorder.NoBorder;
            chart.PeGrid.LineControl = GridLineControl.None;
            chart.PeGrid.GridBands = false;
            chart.PeGrid.Option.ShowXAxis = ShowAxis.Empty;
            chart.PeGrid.Option.ShowYAxis = ShowAxis.Empty;
            chart.PeLegend.Show = false;

            chart.PeUserInterface.Allow.Zooming = AllowZooming.None;
            chart.PeUserInterface.Allow.FocalRect = false;
            chart.PeUserInterface.Allow.Popup = false;
            chart.PeUserInterface.HotSpot.Data = false;
            chart.PeUserInterface.Cursor.PromptTracking = false;

            // Every row has the same x positions and every column the same y positions.
            chart.PeData.Subsets = rows;
            chart.PeData.Points = columns;
            chart.PeData.DuplicateDataX = DuplicateData.PointIncrement;
            chart.PeData.DuplicateDataY = DuplicateData.SubsetIncrement;
            chart.PeData.X.FastCopyFrom(Enumerable.Range(0, columns).Select(i => i * cell).ToArray(), columns);
            chart.PeData.Y.FastCopyFrom(Enumerable.Range(0, rows).Select(i => i * cell).ToArray(), rows);
            // The heat map needs Z values. Here the colors come from PointColors instead.
            chart.PeData.Z.FastCopyFrom(Enumerable.Range(0, colors.Length).Select(i => (float)i).ToArray(), colors.Length);
            chart.PePlot.Allow.RectHeatmap = true;
            chart.PePlot.Method = SGraphPlottingMethod.RectHeatmap;
            chart.PeData.ComputeShader = true;

            chart.PeAnnotation.Show = true;
            chart.PeAnnotation.InFront = true;
            chart.PeAnnotation.Line.XAxisShow = true;
            chart.PeAnnotation.Line.XAxisType[0] = LineAnnotationType.ThinSolid;
            chart.PeAnnotation.Line.XAxisColor[0] = verticalLine;
            chart.PeAnnotation.Line.YAxisShow = true;
            chart.PeAnnotation.Line.YAxisType[0] = LineAnnotationType.ThinSolid;
            chart.PeAnnotation.Line.YAxisColor[0] = horizontalLine;

            chart.SizeChanged += (s, e) => { FitToChart(); Redraw(); };
            chart.PreviewMouseLeftButtonDown += (s, e) => Pick();
            chart.MouseMove += (s, e) => { if (e.LeftButton == MouseButtonState.Pressed) Pick(); };
        }

        /// <summary>Colors the slice. The function gets positions in mm and is called from several threads.</summary>
        public void SetColors(Func<float, float, int> colorAt)
        {
            Parallel.For(0, rows, row =>
            {
                float v = Flip(row * cell);
                for (int column = 0; column < columns; column++)
                    colors[row * columns + column] = colorAt(column * cell, v);
            });
            chart.PePlot.PointColors.FastCopyFrom(colors, colors.Length);
            cellsChanged = true;
        }

        /// <summary>Moves the two lines to a position in mm.</summary>
        public void SetLines(float x, float y)
        {
            chart.PeAnnotation.Line.XAxis[0] = x;
            chart.PeAnnotation.Line.YAxis[0] = Flip(y);
        }

        public void Redraw()
        {
            // The cells are only built again when they changed. Moving the lines is much cheaper.
            if (cellsChanged)
            {
                chart.PeFunction.Force3dxNewColors = true;
                chart.PeFunction.Force3dxVerticeRebuild = true;
                chart.PeFunction.Reinitialize();
                cellsChanged = false;
            }
            chart.Invalidate();
        }

        /// <summary>Chooses the axis ranges so that one mm has the same length in both directions.</summary>
        public void FitToChart()
        {
            chart.PeFunction.Reinitialize();
            chart.PeFunction.ResetImage((int)chart.ActualWidth, (int)chart.ActualHeight);
            Rect area = chart.PeFunction.GetRectGraph();
            if (area.Width < 1 || area.Height < 1) return;

            double mmPerPixel = Math.Max(width / area.Width, height / area.Height);
            double halfWidth = area.Width * mmPerPixel / 2, halfHeight = area.Height * mmPerPixel / 2;
            chart.PeGrid.Configure.ManualScaleControlX = ManualScaleControl.MinMax;
            chart.PeGrid.Configure.ManualMinX = width / 2 - halfWidth;
            chart.PeGrid.Configure.ManualMaxX = width / 2 + halfWidth;
            chart.PeGrid.Configure.ManualScaleControlY = ManualScaleControl.MinMax;
            chart.PeGrid.Configure.ManualMinY = height / 2 - halfHeight;
            chart.PeGrid.Configure.ManualMaxY = height / 2 + halfHeight;
            cellsChanged = true;
        }

        void Pick()
        {
            Point mouse = chart.PeUserInterface.Cursor.LastMouseMove;
            int axis = 0, pixelX = (int)mouse.X, pixelY = (int)mouse.Y;
            double x = 0, y = 0;
            chart.PeFunction.ConvPixelToGraph(ref axis, ref pixelX, ref pixelY, ref x, ref y, false, false, false);
            Picked?.Invoke((float)Math.Clamp(x, 0, width), Flip((float)Math.Clamp(y, 0, height)));
        }

        float Flip(float v) => topDown ? height - v : v;
    }
}
