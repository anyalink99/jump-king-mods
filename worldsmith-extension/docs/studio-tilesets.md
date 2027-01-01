# Paint with a tileset

Open a drawing or an editable room. Press **Ctrl+K**, choose **Tileset
manager** and select a folder containing `tileset.png`. Studio can reopen
the last sheet. Use **Open** to switch projects or **Installed** to use an
installed Workshop sheet. Installed sheets are read-only.

1. Click a tile or drag across several tiles. The selection becomes a stamp.
2. Choose **Layer** if you want to paint on another layer. When you select
   a stamp from collision mode, Studio switches to an unlocked midground.
3. Paint on the canvas. The stamp snaps to its own width and height.
   Transparent pixels leave the artwork underneath untouched. Use
   **Transform stamp** to rotate or flip it. **Use stamp** returns to the
   selection after switching tools.

Stamps paint ordinary pixels. They don't change collision or keep a link
to the source atlas. To reuse edits within a drawing, use **Link matching
tiles**. A generated map needs a separate editable copy.

## Try a sheet

Choose **Test** in the manager or run **Test tileset** from **Ctrl+K**.
Studio opens a separate 480 × 360 canvas with three layers. Use **Save**
to keep a layered WSS sample or **PNG** to export the image. Your map and
the source atlas stay unchanged.

## Make a tileset

Choose **New project** and select **Tileset**. Pick an empty folder.
Studio copies the installed Worldsmith template and creates its settings.
Use **Edit PNG** to draw the sheet. Keep both image dimensions divisible
by 8. Return to the manager to test the current image. **Refresh** picks
up changes to the sheet. Save the original PNG before choosing **Build**.

For an existing PNG-only folder, choose **Create settings**. Select
one or more tiles and enter a tag. **Add tag** writes the change to
`tileset_settings.xml`. Click a tag's **×** to remove it from the
selection. **Find** cycles through matching tiles. The manager preserves
existing tile groups. Use **XML** for fields outside the tag controls.
