# Work with projects in Studio

Choose **File → Projects** to search recent projects by name or path.
Studio also reads the installed Worldsmith's favorites and recent folders.
**Pin** keeps a folder near the top of Studio's list. **Open** accepts a
project folder. For Steam uploads, use [My Workshop items](studio-play.md#find-a-previous-upload).

## Create a project

Install Jump King and Worldsmith. If Studio can't find them, use
**File → Studio settings** and locate the two executables. Studio reads
the installed templates and uses a background compiler. You can leave
Worldsmith closed.

Choose **File → New project** and an empty folder.

| Project | Start here |
| --- | --- |
| Map | [Choose a room count and collision resolution](studio.md#edit-a-map). Open **Tools** for screen objects, atmosphere, terrain and scene controls. |
| Skin | Edit the base image. Open **Settings** to edit cosmetic fields. |
| Set | Open **Settings** to edit the set definition or add a reskin. Import images and edit them on the canvas. |
| Tileset | [Select tiles, edit tags and test a stamp](studio-tilesets.md). |
| Mod | Enter a C# project name and author ID. The stock .NET Framework 4.5 template builds with the Windows C# 5 compiler. SDK projects need a compatible .NET SDK. |

## Edit a map

Open a room and choose **Map → Map settings**. Enter the title and one
map tag per line. You can edit the Steam listing separately in Workshop.
**Apply** adds one change to the map's undo history. Save the map to
write it to disk. Apply or cancel before switching tools.

| To change | Open | What to set |
| --- | --- | --- |
| Area names | **Map → Areas** | Add an area, name it and set its first, last and unlock rooms. Both ends of the range count. Adjacent areas can share a room. **Here** uses the room you're editing. |
| Spawn | **Map settings → Start** | Select the room and click the preview at the king's feet. Adjust initial velocity or turn off **Custom start** to restore the default. |
| Endings | **Map → Text and story → Endings** | Choose the main, second or third ending. Set its room, reward and images. **Choose PNG** takes an existing image or imports a new one into `ending`. |
| Credits | **Map → Text and story → Credits** | Add a heading and one name per line. Move sections up or down to change their order. |
| Equipment art | **Tools → Project → Wardrobe** | Choose an item, enter its texture name under `king` and select the sprite layers it replaces. |
| Room count or resolution | **Map → Project → Screen count and resolution** | Create an editable copy. If the artwork extends past the collision map, keep the extra rooms and draw their collision in the copy. |

Open **Map → Text & languages** to find dialogue and names by room or key.
A room button previews the destination. Use the picker to change a reference.
In the project file editor, **Fields** searches XML paths and values across
the entire document. **More** shows another page and the remaining count.

### Place objects

In **Tools → Screens**, choose **Messages** to edit the text and trigger
area. Click the preview to position the trigger. Switch on **Place text
anchor** to move the speech bubble instead. **Raven** edits a `.ravset`
file. Add the stops in flight order and set the texture, flight sound
and treasure. In **World items**, choose a room and click the preview to
place a pickup. Room `0` uses world coordinates.

### Set weather and sound

- **Map → Atmosphere → Weather** assigns a particle folder, frame rate and drawing
  layer to rooms. Enter rooms and ranges such as `1, 3-5, 8`. Jump King
  uses the first matching weather entry. **Map → Atmosphere → Earthquakes** uses the
  same range format.
- **Tools → Atmosphere → Particles** previews the PNGs in each particle
  folder. Play the animation, scrub to a frame and choose **Edit PNG**.
  Open **Snow spans** to change where snow collects.
- **Map → Atmosphere → Background sounds** lists consecutive sections starting at
  room 1. Changing a section's room count moves the later sections.
  Choose **Split out room** to give the current room its own mix while
  keeping the surrounding rooms intact. **Sound settings** controls
  each sound's channel, restart behavior and fades.
- **Map → Atmosphere → Music events** pairs a room with an event sound.

## Edit and build a package

Open **File → Project workspace** to return to the active project's files.
Search for a resource and double-click to edit it. Use **Import** for
new files. **Settings** opens the definition where available. Switch to
**Source** to edit the XML directly. Save the settings and open images
before building. A compiled texture needs **Recover copy** before painting.
Choose an empty destination outside the original folder. Recovery can
extract supported textures and sounds. It can't reconstruct source code
or the author's editable layers.

Saving a layered, single-frame package image updates its PNG and keeps
editable layers under `.worldsmith-extension/studio/package-layers`.
Keep that folder with the project. Store standalone drawings outside
the package and export animations as sheets.

- **Build** exports a checked `content` folder. Choose a new destination
  outside the project. Open **Build log** if a resource fails to compile.
- **Test** uses a private build. For a mod, check the proposed installation
  path carefully. Confirming replaces installed files and keeps a backup.
  Close Jump King before installing a test mod.
- **Workshop** prepares a submission for review. Choose an existing ID
  for an update. Check the account, category, destination and files.
  You can cancel before the final submission.

Building a C# project can execute its MSBuild tasks. Only approve projects
you trust. If you already have a release, open the folder containing its
managed DLL. Keep source files and personal settings out of that folder.

Editable maps use the [map build and test workflow](studio-play.md).
You can test unsaved map changes, retry a jump and [update the running room](studio-live.md).
