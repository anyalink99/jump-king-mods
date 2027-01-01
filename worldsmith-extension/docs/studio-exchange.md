# Move artwork between Studio and other editors

Keep your original files. When you open an ASE file, Studio creates an
editable drawing in memory. **Save** asks for a WSS destination. Use
**Export** to write a separate animation or image. Choose a fresh name
so replacing an older export won't lose data from another editor.

## Format table

| Format | How to use it | Limits |
| --- | --- | --- |
| WSS | Keep the working drawing here. Layers, masks, cel links, positions, opacity, tile links, tags and palette indices stay editable. | Studio writes version 3 and reads versions 1 to 3. |
| ASE and ASEPRITE | Exchange regular raster layers, frame timing, simple tags and linked cels. Both extensions open in Studio. Export writes an ASEPRITE file. | Check the import notice for changes. Keep the original for features outside the subset below. |
| PNG | Deliver a single frame with transparency or edit a flat source image. | A frame export combines visible layers. Saving a layered drawing asks for WSS. |
| GIF | Preview animation and timing. | Frames use palette colors. Delays round to centiseconds. There are no editable layers or links. |
| PNG sheet and JSON | Send frame artwork, rectangles, durations, names and regions to another tool. | A sheet combines visible layers. Optional shared trimming records the crop origin in JSON. Keep the WSS to make changes. |
| PNG sequence | Deliver individual frames numbered from 1. | Each file is a flat image. It doesn't store playback timing. |

## Drop an image into a room

Drop one PNG or GIF on a visible room. Choose **Open in tab** to keep
editing the original artwork separately. To place the image, choose one
of these destinations.

- **Native prop** adds a new texture, prop type and placement in the room.
  The drop point sets the initial X and Y.
- **Scrolling image** adds a native scrolling layer with its own texture.
  For horizontal scrolling, set the strip's bottom edge Y. For vertical
  scrolling, set its right edge X. Choose Background or Foreground. The
  speed multiplier uses the room's existing scroll speed. Negative values
  reverse movement. New scrolling files start at speed 8.
- **Artwork layer** places one frame on a new background, midground or
  foreground layer. Choose the top-left corner and a frame number. The
  whole frame must fit. Use an editable room export for generated artwork.

A regular PNG defaults to a 1 × 1 grid. For a uniform sheet without
padding, enter its columns, rows and frame duration in milliseconds.
For a Studio export, keep the same base name for the PNG and JSON files
and choose **Sheet**. You can also drop the JSON directly. Studio reads
frame arrays in order, including padding and shared trim bounds. Nested
frame rectangles must use a consistent canvas and can't be rotated.
GIFs and sheets with varying delays use native per-frame timing.

Use a new name for each native texture. An existing or staged texture
blocks the placement. Each drop stays in the map draft. **Undo** removes
the placement and its new sheet together. **Save** writes both.

## ASE exchange

- **RGBA** keeps four channels per pixel. Grayscale with alpha opens as
  RGBA with equal red, green and blue values. It exports as RGBA.
- **Indexed** drawings keep their palette entries, including identical
  colors at different indices, and per-entry alpha. Studio reserves index
  0 for transparency. When the source uses another transparent index,
  Studio swaps those two indices and reports the change. The transparent
  swatch becomes transparent black. Export writes one shared palette
  with up to 256 entries including transparency.
- **Cels** may be raw, compressed or linked to an earlier frame. Studio
  keeps negative offsets and separate opacity for each cel. A small cel
  uses transparent padding inside the editable canvas. Export writes
  full-canvas raw cels and preserves links. Expand the source canvas if
  a cel is wider or taller than it.
- **Layers** support Normal, Multiply, Screen, Overlay, Darken, Lighten
  and Add. Visibility, edit locks and opacity transfer. Studio's alpha
  lock is an editing aid and doesn't transfer to ASE.
- **Timing** uses 1 to 60,000 milliseconds per frame. A frame has one
  tag name. When tags overlap, the last name wins. Adjacent frames with
  the same name export as a single forward tag.

Studio reports omitted metadata such as color profiles, slice data,
palette names, user data and unknown chunk IDs. Color values are read
directly without profile conversion. The report describes the imported
copy. Exporting it won't restore those fields.

For unsupported structures, make a conversion copy in the source editor.
Convert animated palettes to RGB, convert indexed backgrounds to normal
layers, flatten groups and tilemaps, and remove reference layers and
custom Z offsets. Studio rejects these structures instead of guessing at
their appearance. Before exporting ASE from Studio, save the WSS and
remove masks, groups, reference roles and tile links from the export copy.

After exchange, reopen the result and compare a frame with transparency,
a linked pair and any frame with unusual timing. For a Jump King prop,
check the sheet and its in-game placement separately.
