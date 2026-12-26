# Head scan data

| File | Content |
| --- | --- |
| `head-ct.raw` | CT, 8 bit. CT value = byte x 8 - 500. Skin at -300, bone at 300. |
| `head-mri.raw` | MRI, T2 weighted, 8 bit. 0 outside the head. |
| `head-photos.zip` | 387 JPEG photos of the tissue, 329 x 409 pixels, 0.6 mm per pixel and per photo. |

CT and MRI are 198 x 246 x 233 voxels of 1 mm, without a header. Order: x first, then y, then z.
x runs to the donor's left, y to the back, z up from the neck. The photos use the same box, 0000.jpg is at the neck.

Air is about -490 in this CT, not -1000.

## Source

Visible Human 2.0 head, Brigham and Women's Hospital, for the U.S. National Library of Medicine (NLM).

**Courtesy of the U.S. National Library of Medicine.**

- Source files: https://data.lhncbc.nlm.nih.gov/public/Visible-Human/Additional-Head-Images/index.html
- Terms: https://www.nlm.nih.gov/databases/download/terms_and_conditions.html
- Ratiu P, Hillen B, Glaser J, Jenkins DB. Visible Human 2.0 - The Next Generation.
  Stud Health Technol Inform 2003;94:275-81.
  https://lhncbc.nlm.nih.gov/LHC-publications/pubs/VisibleHuman20TheNextGeneration.html

NLM has not endorsed this project. The files here are changed and do not reflect the most current or accurate data
available from NLM.

## Changes to the source data

- CT, MRI and photos aligned to each other and resampled to one box.
- Head rest and marker rods outside the skin removed. The holes of the rods in the skin are filled,
  the parts inside bone remain.
- Skin at the back of the head, where it lay on the head rest, taken from the MRI.
- MRI brightness evened between scan blocks.
- Photo colors at the skin line taken from the tissue just inside it. The photos do not reach the outer ears, the
  tip of the nose and the lowest part of the neck.

Not for diagnostic use.
