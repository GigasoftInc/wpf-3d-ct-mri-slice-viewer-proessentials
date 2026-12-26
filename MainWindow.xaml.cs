using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace HeadScanWpf
{
    /// <summary>
    /// A head scan in one Pe3do and three Pesgo charts. CT, MRI and tissue photos of the same head share one position.
    ///
    /// Scrollbars            move the slices
    /// Click or drag         in a slice moves the other two
    /// Mouse wheel           over a slice steps through it, over the head zooms
    /// Drag                  on the head rotates it
    /// </summary>
    public partial class MainWindow : Window
    {
        // CT values where skin and bone begin in this scan.
        const float SkinLevel = -300, BoneLevel = 300;

        // The vertebrae and the lower jaw are separate bones. Smaller pieces are left out.
        const int SmallestBone = 2000;

        // Cell size of the flat slices in mm, the same as one photo pixel.
        const float CellSize = 0.6f;

        static readonly Color AxialColor = Color.FromRgb(0x40, 0xE0, 0x70);
        static readonly Color CoronalColor = Color.FromRgb(0x50, 0xB0, 0xFF);
        static readonly Color SagittalColor = Color.FromRgb(0xFF, 0xC0, 0x40);

        Volume ct;
        SurfaceMesh skin, skull;
        SliceColors colors;
        SolidView solid;
        SliceView axial, coronal, sagittal;
        int chartsLoaded;
        bool ready;

        public MainWindow()
        {
            InitializeComponent();
        }

        // A chart accepts data and settings from its own Loaded event on, so the setup waits for the last of the four.
        void Chart_Loaded(object sender, RoutedEventArgs e)
        {
            if (++chartsLoaded != 4) return;
            try
            {
                LoadScans();
            }
            catch (Exception error) when (error is IOException or InvalidDataException)
            {
                MessageBox.Show(error.Message, Title);
                Close();
                return;
            }
            SetUpCharts();
            ready = true;
            Reset_Click(null, null);
        }

        void LoadScans()
        {
            string folder = Path.Combine(AppContext.BaseDirectory, "data");
            Volume scan = Volume.Load(Path.Combine(folder, "head-ct.raw"), 198, 246, 233, VoxelFormat.UInt8, scale: 8, offset: -500);
            Volume mri = Volume.Load(Path.Combine(folder, "head-mri.raw"), 198, 246, 233, VoxelFormat.UInt8);
            PhotoStack photos = PhotoStack.Load(Path.Combine(folder, "head-photos.zip"), CellSize);

            Volume bone = null;
            Parallel.Invoke(() => ct = scan.Isolate(SkinLevel), () => bone = scan.Isolate(BoneLevel, SmallestBone));
            skin = SurfaceMesh.Build(ct, SkinLevel, Color.FromRgb(222, 184, 150));
            skull = SurfaceMesh.Build(bone, BoneLevel, Color.FromRgb(232, 224, 200));
            colors = new SliceColors(ct, mri, photos, SkinLevel);
        }

        void SetUpCharts()
        {
            float width = (ct.Width - 1) * ct.SpacingX, depth = (ct.Height - 1) * ct.SpacingY, height = (ct.Depth - 1) * ct.SpacingZ;
            axial = new SliceView(AxialChart, "Axial, seen from below", width, depth, CellSize, true, SagittalColor, CoronalColor);
            coronal = new SliceView(CoronalChart, "Coronal, seen from the front", width, height, CellSize, false, SagittalColor, AxialColor);
            sagittal = new SliceView(SagittalChart, "Sagittal, seen from the left", depth, height, CellSize, false, CoronalColor, AxialColor);

            axial.Picked += (x, y) => { SagittalBar.Value = x / ct.SpacingX; CoronalBar.Value = y / ct.SpacingY; };
            coronal.Picked += (x, z) => { SagittalBar.Value = x / ct.SpacingX; AxialBar.Value = z / ct.SpacingZ; };
            sagittal.Picked += (y, z) => { CoronalBar.Value = y / ct.SpacingY; AxialBar.Value = z / ct.SpacingZ; };

            solid = new SolidView(HeadChart, ct);
            solid.SetMesh(skin);

            AxialBar.Maximum = ct.Depth - 1;
            CoronalBar.Maximum = ct.Height - 1;
            SagittalBar.Maximum = ct.Width - 1;
        }

        int SliceX => (int)Math.Round(SagittalBar.Value);
        int SliceY => (int)Math.Round(CoronalBar.Value);
        int SliceZ => (int)Math.Round(AxialBar.Value);

        void DrawAll()
        {
            if (!ready) return;
            DrawAxial();
            DrawCoronal();
            DrawSagittal();
            MarkPositions();
        }

        // The axial slice also cuts the head.
        void DrawAxial()
        {
            int slice = SliceZ;
            float z = slice * ct.SpacingZ;
            axial.SetColors((x, y) => colors.At(x, y, z));

            solid.Slice.Clear();
            SliceMesh.Build(ct, SkinLevel, slice, (x, y) => colors.At(x * ct.SpacingX, y * ct.SpacingY, z), solid.Slice);
            solid.Cut(slice);
        }

        void DrawCoronal()
        {
            float y = SliceY * ct.SpacingY;
            coronal.SetColors((x, z) => colors.At(x, y, z));
        }

        void DrawSagittal()
        {
            float x = SliceX * ct.SpacingX;
            sagittal.SetColors((y, z) => colors.At(x, y, z));
        }

        void MarkPositions()
        {
            float x = SliceX * ct.SpacingX, y = SliceY * ct.SpacingY, z = SliceZ * ct.SpacingZ;
            axial.SetLines(x, y);
            coronal.SetLines(x, z);
            sagittal.SetLines(y, z);
            solid.SetFrames(SliceX, SliceY, SliceZ, SagittalColor, CoronalColor, AxialColor);

            AxialText.Text = $"{z:0} mm";
            CoronalText.Text = $"{y:0} mm";
            SagittalText.Text = $"{x:0} mm";

            axial.Redraw();
            coronal.Redraw();
            sagittal.Redraw();
            solid.Redraw();
        }

        void AxialBar_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (!ready) return;
            DrawAxial();
            MarkPositions();
        }

        void SideBar_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (!ready) return;
            if (sender == CoronalBar) DrawCoronal(); else DrawSagittal();
            MarkPositions();
        }

        void Slice_MouseWheel(object sender, MouseWheelEventArgs e)
        {
            ScrollBar bar = sender == AxialChart ? AxialBar : sender == CoronalChart ? CoronalBar : SagittalBar;
            bar.Value += Math.Sign(e.Delta);
            e.Handled = true;
        }

        void Surface_Checked(object sender, RoutedEventArgs e)
        {
            if (!ready) return;
            solid.SetMesh(SkullButton.IsChecked == true ? skull : skin);
            solid.Cut(SliceZ);
            solid.Redraw();
        }

        void Source_Checked(object sender, RoutedEventArgs e)
        {
            if (!ready) return;
            SelectSource();
            DrawAll();
        }

        void SelectSource()
        {
            colors.SetSource(CtButton.IsChecked == true ? SliceSource.Ct : MriButton.IsChecked == true ? SliceSource.Mri : SliceSource.Photo);
            ValuePanel.IsEnabled = colors.Source != SliceSource.Photo;
            ValueNote.Text = colors.Source == SliceSource.Photo
                ? "The photos show the real tissue colors. Palette, level and width are for CT and MRI."
                : "Level is the value in the middle of the palette. A smaller width gives more contrast.";

            bool wasReady = ready;
            ready = false;
            bool isMri = colors.Source == SliceSource.Mri;
            LevelSlider.Minimum = isMri ? 0 : -500;
            LevelSlider.Maximum = isMri ? 255 : 1500;
            WidthSlider.Minimum = isMri ? 10 : 50;
            WidthSlider.Maximum = isMri ? 510 : 2000;
            LevelSlider.Value = colors.Level;
            WidthSlider.Value = colors.Window;
            ready = wasReady;
        }

        void Palette_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!ready) return;
            colors.SetPalette((Palette)PaletteBox.SelectedIndex);
            DrawAll();
        }

        void Window_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (!ready) return;
            colors.Level = (float)LevelSlider.Value;
            colors.Window = (float)WidthSlider.Value;
            DrawAll();
        }

        void Reset_Click(object sender, RoutedEventArgs e)
        {
            ready = false;
            AxialBar.Value = Math.Round(ct.Depth * 0.64);
            CoronalBar.Value = ct.Height / 2;
            SagittalBar.Value = ct.Width / 2;
            SelectSource();
            solid.ResetCamera();
            ready = true;

            axial.FitToChart();
            coronal.FitToChart();
            sagittal.FitToChart();
            DrawAll();
        }

        void Help_Click(object sender, RoutedEventArgs e)
        {
            string help = """
                3D CT - MRI Medical Image Viewer

                One head as CT, MRI and tissue photos, cut open in 3D. The 3D head and the slices always show the same position.

                Slices
                1. Scrollbars move the axial, coronal and sagittal slice. The axial slice cuts the head.
                2. Click or drag in a slice moves the other two.
                3. Mouse Wheel over a slice steps through it.

                3D Head
                1. Left button and drag to rotate.
                2. Shift + Left button drag to translate.
                3. Mouse Wheel zooms in and out.

                Palette, Window level and Window width work with CT and MRI. They are disabled for the tissue photos, which have their own colors.
                Window level is the scan value in the middle of the palette.
                Window width is the range of values the palette covers. A smaller width gives more contrast.

                Grey parts in the photo slices, such as the ears, are CT. The photos do not reach there.

                This demo reads raw CT and MRI values, not DICOM files. To view DICOM medical data, read the files with a DICOM library and pass the values to the Volume class.

                Reset view returns to the first position and view.

                Scans courtesy of the U.S. National Library of Medicine. Not for diagnostic use.
                """;
            MessageBox.Show(this, help, "3D CT - MRI Medical Image Viewer Help");
        }
    }
}
