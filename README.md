# ProEssentials WPF 3D CT - MRI Medical Image Viewer, Axial, Coronal and Sagittal Slices

A ProEssentials v11 WPF .NET 8 demonstration of a 3D medical image viewer. One head as CT, MRI and color photos of the
real tissue, cut open in 3D, with linked axial, coronal and sagittal slices, also called multiplanar reconstruction (MPR).

**See it live first.** A very similar charting demo, replicated in JavaScript with the same scans, runs in your browser:
**[Live 3D CT - MRI medical image viewer, a JavaScript charting demo](https://gigasoft.com/javascript-ct-mri-viewer-live-demo/)**. Nothing to install, the browser needs WebGPU.

The same code shows industrial CT, core samples, or any other block of evenly spaced values.

![WPF 3D CT and MRI medical image viewer, human head cut open in 3D with tissue photos, axial, coronal and sagittal slices](docs/CT-MRI-Slice-Medical-Viewer-Charting-WPF-ProEssentials.png)

---

## What this WPF medical image viewer includes

| Feature | Value |
| --- | --- |
| 3D chart | `Pe3doWpf`, `PolyMode = PolygonData`, `TriangleData`, Direct3D, `ComputeShader` |
| 2D charts | 3 x `PesgoWpf`, `Method = RectHeatmap`, one `PointColors` color per cell |
| Skin | 701,044 triangles |
| Skull | 737,604 triangles |
| Scans | CT, MRI (T2) and photos of the same head, aligned |
| Input | Raw files, 8 bit, 16 bit or float, no header |
| Dependencies | ProEssentials NuGet package only |

Speed on an RTX 3090 with all four charts: 18 to 26 steps per second for the axial slice, which also cuts the head,
44 to 63 for the coronal and sagittal slices. The surfaces are built from the scan at startup, the window is ready
in 1.2 to 1.6 seconds. Memory is about 1.1 GB.

---

## Controls

| Input | Action |
| --- | --- |
| Scrollbars | Move the axial, coronal and sagittal slice |
| Click or drag in a slice | Moves the other two slices |
| Mouse wheel over a slice | Steps through that slice |
| Left drag on the head | Rotate |
| Shift + drag on the head | Pan |
| Mouse wheel over the head | Zoom |

Switches: skin or skull, CT, MRI or tissue photos, palette, window level and width, reset view. `Help ?` explains the
controls.

---

## How it works

### From scan to surface

`Volume` reads a raw file, `SurfaceMesh` builds the triangles where the values cross a level.

```csharp
Volume ct = Volume.Load("data/head-ct.raw", 198, 246, 233, VoxelFormat.UInt8, scale: 8, offset: -500);
SurfaceMesh skin = SurfaceMesh.Build(ct.Isolate(-300), -300, Color.FromRgb(222, 184, 150));

chart.PeFunction.Reset();
chart.PeConfigure.RenderEngine = RenderEngine.Direct3D;
chart.PePlot.PolyMode = PolyMode.PolygonData;
Api.PEvsetW(chart.PeSpecial.HObject, DllProperties.TriangleData, skin.Triangles, skin.Triangles.Length);
chart.PeData.ComputeShader = true;
chart.PeFunction.Force3dxVerticeRebuild = true;
```

`Reset` comes first, without it the triangles are not drawn. `ComputeShader` comes after the triangles.
Light, camera and colors are in `SolidView.cs`.

`Isolate` removes loose pieces and fills closed cavities. The skull is built with `Isolate(300, 2000)`, it keeps every
bone of at least 2,000 voxels.

### Cutting the head

The triangles are ordered from the bottom up. A cut sends the first part of the array, `CountBelow(z)`, plus the
trimmed triangles at the edge, `CutEdge(z, list)`, plus the slice from `SliceMesh`. No second surface, no clipping setup.

### A color for every cell in 2D

```csharp
chart.PePlot.Method = SGraphPlottingMethod.RectHeatmap;
chart.PePlot.PointColors.FastCopyFrom(colors, colors.Length);
```

CT and MRI go through a palette with window level and width. The photos are shown as they are. `SliceColors` holds the
colors for the 2D slices and the 3D cut.

### Charts and the Loaded event

Direct3D charts are set up from their own `Loaded` event. This window has four charts and starts after the last one.

---

## Use your own scan

```csharp
Volume part = Volume.Load("part.raw", 512, 512, 400, VoxelFormat.UInt16, 0.1f, 0.1f, 0.1f);
SurfaceMesh mesh = SurfaceMesh.Build(part.Isolate(level), level, Colors.Silver);
```

The demo reads raw values, not DICOM files. For DICOM medical data, read the slices with a DICOM library and pass the
values and the spacing to `new Volume(width, height, depth, values, spacingX, spacingY, spacingZ)`.
The first slice is the lowest one.

`level` is the value between air and material. Spacing can differ in x, y and z. `bigEndian: true` reads the other byte
order. File names, sizes and levels of this demo are in `MainWindow.xaml.cs`, `LoadScans`.

---

## Files

| File | Content |
| --- | --- |
| `MainWindow.xaml.cs` | Loads the scans, connects the charts and controls |
| `SolidView.cs` | The 3D chart: surface, cut, frames |
| `SliceView.cs` | One 2D slice chart |
| `SliceColors.cs` | Palettes, window level and width, photo colors |
| `SliceMesh.cs` | Triangles of the slice in 3D |
| `SurfaceMesh.cs` | Volume to triangles, surface nets, on all processor cores |
| `Volume.cs` | Raw file loader |
| `PhotoStack.cs` | Color pictures from a zip file |

---

## Prerequisites

- Visual Studio 2022
- .NET 8 SDK
- Dedicated GPU recommended
- Internet connection for NuGet restore

## How to run

```
1. Clone this repository
2. Open HeadScanWpf.sln in Visual Studio 2022
3. Build, Rebuild Solution (NuGet restore is automatic)
4. Press F5
```

The scan data ships with the repo.

## NuGet package

References [`ProEssentials.Chart.Net80.x64.Wpf`](https://www.nuget.org/packages/ProEssentials.Chart.Net80.x64.Wpf)
11.0.0.2 from nuget.org. Without a license the charts show an evaluation text.

---

## Scan data

**Courtesy of the U.S. National Library of Medicine.** The Visible Human 2.0 head, from a body donor.

NLM has not endorsed this project. The data here is changed and does not reflect the most current or accurate data
available from NLM. Source, terms and changes: [data/README.md](data/README.md).

**Not for diagnostic use.**

---

## The same viewer in other interfaces

- [WinForms, .NET 8](https://github.com/GigasoftInc/winforms-3d-ct-mri-slice-viewer-proessentials)
- [WinUI 3, .NET 10](https://github.com/GigasoftInc/winui-3d-ct-mri-slice-viewer-proessentials)
- [JavaScript, WebGPU](https://github.com/GigasoftInc/proessentials-js-ct-mri-slice-viewer)

---

## Related ProEssentials examples

- [WPF Quickstart](https://github.com/GigasoftInc/wpf-chart-quickstart-proessentials)
- [GigaPrime3D WPF, 3D Surface Height Map](https://github.com/GigasoftInc/wpf-chart-3d-surface-proessentials)
- [WPF 3D LiDAR Point Cloud](https://github.com/GigasoftInc/wpf-3d-lidar-point-cloud-computeshader-proessentials)
- [WPF 3D Realtime Surface](https://github.com/GigasoftInc/wpf-3d-surface-realtime-computeshader-proessentials)
- [GigaPrime2D WPF, 100 Million Points](https://github.com/GigasoftInc/wpf-chart-fast-100m-points-proessentials)
- [3D Scientific Charts](https://gigasoft.com/why-proessentials/3d-scientific-charts)
- [Full Evaluation Download](https://gigasoft.com/net-chart-component-wpf-winforms-download)

---

## License

Example code is MIT licensed. ProEssentials requires a commercial license for continued use.

---

**Topics:** WPF, 3D charting, CT, MRI, slice viewer, volume data, voxel, isosurface, surface nets, medical imaging,
industrial CT, multiplanar reconstruction, GPU compute shader, Direct3D, .NET 8, ProEssentials
