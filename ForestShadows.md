# Forest palette shadows

**GameSession** owns the forest and dark forest materials for the active run.
In SampleScene, these default to **GreenForestColors** and **DarkGreenForestColors 1**.
Ground, obstacles, tree trunks, and canopies use **Forest Material Binding** to pick
up the forest material. Assign additional forest renderers to a binding to include
them. All shadow casters use the session's dark forest material.

At runtime, call `GameSession.instance.SetForestMaterials(forest, darkForest)`
to change the pair. The switch updates active scenery and shadows and carries forward
when a new run begins. Both materials use the Sprite Color Replacer shader.

## Simple sprite mask

Put a sprite on a GameObject's **Sprite Renderer** and add **Shadow Maker**.
The sprite's alpha defines the shadow shape, so opaque pixels of any color cast
the same shadow and transparent pixels leave the ground clear. Move, scale,
rotate, or flip the GameObject to position the mask. The original sprite is hidden
while the component is enabled. No tree, Tilemap, offset setup, or extra renderer is
required. `ForestProps-Spritesheet_18` and `_19` are ready-to-use masks.

**Shadow Maker** also supports **Draw Mode: Sliced**. Resize through the Sprite
Renderer's **Size X/Y** fields: the mask follows the full width and height while
respecting the sprite's 9-slice borders. Center regions stretch and border regions
keep their authored thickness. Size changes automatically rebuild the shadow.
Simple sprites continue to use their native dimensions and Transform scale.

**Strength** controls the palette blend, and **Excluded Renderers** optionally
keeps chosen renderers unaffected by all forest palette shadows. Affected surfaces
use the forest material with **Receive Forest Palette Shadows** enabled.
Shadow Maker can use textures with **Read/Write** disabled.
Masks share the existing overlap behavior, so overlapping masks do not darken twice.
Selecting the object shows its bounds while the source sprite is hidden.
Disabling Shadow Maker removes its shadow and restores the sprite's original
rendering state.

When Shadow Maker is on a frog or one of its children, its mask automatically
disappears as soon as the frog is picked up. It stays hidden during carry and the
drop animation, then returns when the frog reaches the ground. This uses the
shared frog carry state, including guard retrieval. Run **Tools > Forest Shadows >
Run Frog Carry Shadow Test** for the focused pickup/carry/drop check on both sizes.

BigTree and LittleTree use **Forest Palette Shadow** with
`ForestProps-Spritesheet_18` and `_19`, respectively. Their white pixels are
masks, not visible white overlays. Each shadow is centered at the tree's base
regardless of its source sprite pivot.

The default forest material has **Receive Forest Palette Shadows** enabled.
Inside the mask, its seven source colors use the corresponding replacement from
**DarkGreenForestColors 1**. Alpha, sprite tint, and 2D lighting are preserved.
Transparent mask pixels leave the normal palette unchanged; overlapping masks
combine without darkening repeatedly. The foliage renderer is excluded, while
ground tiles, trunks, and other sprites using the receiving material can be shaded.
Materials already using the dark palette do not receive another palette change.

**Excluded Renderers** accepts a list of Sprite Renderers or Tilemap Renderers
that should ignore palette shadows. The tree prefabs already list their foliage.
Add the root trunk renderer to keep the trunk unaffected too. These are receiver
exclusions for all forest palette shadows, without duplicating materials. Removing
an entry or disabling the component restores the renderer's previous settings.

Tune **Local Offset** and **Local Scale** on the tree's shadow component to position
the footprint. Selecting a tree shows its shadow bounds. **Strength** defaults to
1 for the exact dark palette, or can blend toward it at lower values. Disable the
component to remove that tree's shadow.

The CPU builds a shared mask only when a caster changes; the palette shader samples
it in world space, so it does not depend on camera sorting-layer captures. The mask
uses 16 pixels per world unit and is capped at 2048 pixels per dimension. Very large
or widely separated groups reduce mask resolution. Tree movement rebuilds the mask;
this system is intended for mostly static scenery. Use unpacked sprites for
shadow sources. **Forest Palette Shadow** and **Tilemap Palette Shadow** require
textures with **Read/Write** enabled, as the forest sheet has.
After editing the source artwork, use **Rebuild Shadow Mask** from a component's
context menu if a refresh is needed.

## Painted foliage Tilemaps

Select a foliage Tilemap and use **Tools > Forest Shadows > Add Shadows to Selected
Tilemap**. This adds **Tilemap Palette Shadow**, which uses the run's dark
forest material.
It reuses the same sprites already painted on that Tilemap as alpha
masks; no duplicate tileset, Tilemap, or GameObjects per tile are needed.

**Local Offset** moves the shadow in Tilemap-local units (default X=0, Y=-0.5).
Tile anchors, map transforms, and tile flips/rotations are respected. Painting
or erasing tiles updates the mask. Put only shadow-casting scenery on this
Tilemap: every painted sprite contributes its silhouette. For example, use a
foliage layer separate from ground and trunks. **Strength** blends toward the
dark palette. Its **Excluded Renderers** list starts with the source Tilemap;
add any other sprite or tile layer that should ignore palette shadows.
The tiles' textures need **Read/Write** enabled; the forest, hedge, and ground
tilesets are configured for this. An unreadable source texture logs a warning
rather than failing silently. Static painted scenery is supported;
animated tile sprite changes are not tracked frame by frame. Procedural changes
can also call **Rebuild Shadow Mask** on the component to force a refresh.

In Unity, run **Tools > Forest Shadows > Run Palette Shadow Tests** for the
focused checks, including a material switch in Play Mode. Then visually check the
ground, paths, and characters beneath both trees, including where shadows overlap.

## Fading painted foliage

Select a foliage or Obstacles Tilemap and use **Tools > Forest Shadows > Add Fade
to Selected Tilemap**, or add **Tilemap Foliage Fade** directly. During Play Mode,
only tiles covering a player behind their base fade; other tiles stay unchanged.
The overlap check tests visible sprite pixels, ignoring transparent padding.
**Check Enemies** optionally includes enemies. **Faded Opacity** defaults to 0.7
and **Fade Duration** to 0.5 seconds. **Behind Y Offset** adjusts each tile's base
threshold if its artwork is anchored above or below the logical cell position.

The component restores colors and tile lock flags, leaves collisions unchanged,
and keeps palette shadow strength independent of the visual fade. Use a separate
foliage Tilemap if trunks should never fade: all painted sprites on the chosen map
are eligible. Static tiles are supported; animated sprites are not tracked frame
by frame. Use **Tools > Forest Shadows > Run Tilemap Fade Test** for the single
Play Mode integration check, rather than rerunning the full enemy suite.
