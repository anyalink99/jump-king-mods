# Build a surface from collision

Open a native map room and choose **Map → Terrain → Surface recipe**. The panel
previews a generated Midground layer. For a project with generated
artwork, edit its renderer or open a separate editable export.

1. Choose a collision color or **All blocks**. A color-specific rule takes
   precedence over the shared rule. Use **Remove** to drop the selected
   rule. Other material rules stay in place.
2. Pick **Brick**, **Panel**, **Stone** or **Flat**. Set a seed and three
   opaque RGB colors. **Edge** marks an exposed top. **Shade** colors
   texture detail and sides. Flat uses only the base and top colors.
3. Choose the scope and compare **Before**, **After** and **Changes**.
   Changes shows generated pixels only. Red marks removals. Use the arrows
   to inspect each affected room and its changed pixel count.
4. **Apply** makes one undoable edit for all previewed rooms. Closing the
   panel discards the preview. If you edit the room while the panel is open,
   choose **Refresh** before applying.

| Scope | Effect |
| --- | --- |
| Room | Regenerate just this room, using adjacent collision at its boundaries. |
| Seams | Also update affected border pixels on existing neighboring surfaces with their own recipes. |
| Neighbors | Apply the selected rule across this room and its immediate neighbors. |

The room above supplies collision along the top row. A side link counts
only if the other room links back on the opposite side. The preview uses
the editor's slope contours. Inferred slopes are approximate. Generating
art doesn't change collision or physics.

The generated **Surface** layer starts locked below existing Midground
art. Paint corrections on a separate Midground layer above it. Regeneration
replaces pixels on Surface itself, including any you painted after unlocking
it. If an opaque layer covers the result, inspect **Changes** and adjust
the layer order. Save the map to retain the rules, seed and separate layers
in the room's Studio source alongside the rendered PNG.
