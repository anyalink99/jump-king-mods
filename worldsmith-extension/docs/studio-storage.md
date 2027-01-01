# Manage Studio build storage

Open **Play > Build storage** or press **Ctrl+K** and search for
**Build storage**. The meter combines all projects and remembered cache
locations. The maximum is **4 GB** (4,000,000,000 bytes). Select a lower
limit of 1, 2 or 3 GB if you prefer. Click **Apply** to save changes.
Older settings above 4 GB use the new maximum.

The meter counts the installed package, Studio files, recovery data,
temporary builds, failed tests, saves inside test folders and older
Worldsmith Extension builds, tests, updates and news. The portable
edition uses the sizes in its release manifest. An installed update
already in the data folder counts once. The updater reserves room for
the download and extraction before it starts. Hard links in caches
count once. Your own maps, exports, the installed game and Steam
downloads have their own storage.

Studio estimates peak space before preparing a build. It allows for
uncompressed images, audio, temporary files and validation data, even
when a cached file might be reusable. A shared lock keeps two editors
from spending the same free space. If the estimate won't fit, Studio
can retire verified compiled files, oldest first. Even the newest
inactive build can be reclaimed. A missing drive, protected data or a
single large project can prevent a new build.

Existing data can already exceed the limit. Files written by Jump King
or other applications can also increase usage. Studio preserves saves,
recovery files, changed assets and source snapshots. It stops a new
build if it can't make room safely. If a recovery write has to wait,
the previous recovery stays in place. Check the status message and keep
the project open until the next recovery or a successful save.

## Choose a drive

1. Click **Browse** and choose a local drive or parent folder. Studio adds a
   separate **Worldsmith Studio Cache** folder. You can also enter a path to
   an empty local folder outside your projects. Keep the path under 113
   characters. Long asset names can still reach the compiler's 260-character
   path limit.
2. Choose whether to **Prepare Play when I open a compatible map**.
   Background preparation uses the same storage budget as **F5**.
3. Click **Apply**. New builds use the new location. Existing files stay
   where they are and count toward the same limit.

**Default** selects %LOCALAPPDATA%\WorldsmithExtension\Studio for new
builds. Drawings, recovery files and preferences stay there.

## Reclaim space

Click **Clear compiled files**. To include older Studio and classic
Worldsmith Extension builds, select **Include older builds in manual
cleanup** first. Close the game and any other editor using those builds.
Older packages may require a full content hash check before cleanup.

Studio removes verified compiled XNB files. The next test rebuilds
missing outputs. Active or unverified copies are skipped. Click
**Refresh** to measure usage again. If usage remains high, review
the locations shown in the dialog before removing any personal files.

On local NTFS drives, a small index holds paths and hashes for up to
2,048 verified audio files. Studio checks file identity, size, write and
change times before using it. Clearing compiled files leaves the index
available for the next build.
