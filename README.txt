REELSORT
===============
1. Put ReelSort.cs and build.bat in one folder (e.g. Desktop\ReelSort).
2. Double-click build.bat. It compiles ReelSort.exe with the compiler built into Windows
   (no installs, no internet) and launches it. Afterwards just double-click ReelSort.exe.

Using it
- Left: drive/folder tree. Middle: files (click a column header to sort, e.g. Size to find the biggest).
  Double-click a folder to enter it; double-click a file to open it in your default player.
- Right: preview panel (plays muted by default, seek bar, Mute/Volume, Open in player, Show in Explorer).
  Space = play/pause. Videos that Windows has no codec for (some .mkv/.avi/.webm) will say so; use "Open in player".
- Toolbar: Filter/Min MB narrow the list; View > "Include subfolders" lists everything below the folder;
  status bar shows shown/selected counts and sizes.
- Move: set "Base folder" (where your sorted folders live), type or pick a "Folder name", select files
  (Ctrl/Shift-click), press "Move selected". The folder is created if missing; name clashes become "name (1).mp4".
  "Undo last move" reverses the last batch. Every move is also logged in %AppData%\ReelSort\moves.log.
- F2 renames, Del sends to the Recycle Bin (asks first), F5 reloads. If a file can only be deleted
  permanently, Windows should ask again before doing it.
- Quick move: the numbered buttons under the preview (or keys 1-9) move the selection to that folder in the
  Base folder. Most-used folders come first. After a move or delete the next file is selected.
- Enter in "Folder name" moves, Enter on a file opens it, Ctrl+Z undoes the last move, Backspace goes up.
- Back button (Alt+Left or the mouse Back button) returns to the previous folder.
- Left/Right in the file list skips the video 5 seconds. Ctrl+F jumps to Filter; Enter goes to the first match, Esc clears it.
- The last folder, Base folder, sort order, window size and sound settings are remembered (%AppData%\ReelSort\settings.txt).
- Folder sizes: each folder shows the total of everything inside it, counted in the background. "Largest first" (or
  click Size) ranks folders and files together; open the big folder to drill down. The Share bar compares with the
  largest item listed, the percentage is of the folder total. F5 recounts. View > Show folder sizes turns it off.
  Folders Windows will not let the app read are not counted. The red "Recycle" button under the preview acts on selected files only.
- Hover over a file or folder for what it probably is, what it does and whether it is safe to delete (also shown
  under the preview). This is an estimate from location, name and extension, not a check of the contents.
  Program and system files only show if you turn off View > Videos & images only.
- Videos and pictures show the same thumbnails Windows Explorer does; other files get a coloured icon with the
  extension. No thumbnail means Windows cannot make one (missing codec) or the file is online-only in the cloud.
  View > Show thumbnails turns them off.
- Rotate: buttons under the preview, or R / Shift+R. The choice is remembered per file and follows moves and renames
  made in ReelSort. The file itself is not changed, so other players are unaffected.
- Tools > Preferences: text size (also Ctrl +, Ctrl -, Ctrl 0), whether rotation is remembered and shown on
  thumbnails, and forgetting saved rotations. Windows confirmation pop-ups keep the Windows text size.
- "File info" and "Move buttons" boxes under the preview (keys I and M) hide those sections to enlarge the video.
  Keys 1-9 still move files while the buttons are hidden.
- Pinned folders: "+ Pin folder…" under the preview, or right-click a folder in the tree or list. Click a pin (or
  Ctrl+1-9) to move the selected files there. To remove a pin, click the X beside it, right-click it, right-click the folder, or use
  Tools > Unpin folder (which also offers Unpin all). Unpinning never changes the folder or its files.
- Folder sizes include OneDrive folders; links and junctions are not followed. Find duplicates skips online-only files.
- Resize: drag the divider left of the preview for width, and the bar under the playback controls for video height
  (double-click that bar to reset). Both sizes are remembered.
- Find duplicates: scans the files currently listed (turn on View > Include subfolders first for a whole tree).
  It groups by size, compares samples, then (default) compares whole files with SHA-256. Choose which copy to keep
  (Oldest, Newest, Shortest name, or tick files / press Space), then Move marked (to _Duplicates by default) or
  Recycle marked. Rows to be removed are tinted. At least one copy of each group is always kept.
- Drag and drop: drag files or folders onto a folder in the left-hand tree, or onto a folder in the list.
  Rest on a closed folder to open it. Undo last move reverses it.
- Recycle and Move also work on folders (with everything inside), after asking. System folders, main user
  folders and folder links are not recycled. Folders can only be moved within the same drive.
- While files move, a progress bar shows which file, how much is done and, across drives, the speed and time
  left. Cancel keeps the file being copied where it was and leaves the rest; files already moved can be undone.
- Favorites (top left) are places to jump to. Press Add for the folder being shown, drag a folder onto the box, or
  right-click any folder. Click to open; the X removes it. Files can be dropped on a favorite to move them.
  (Pinned folders, under the preview, are one-click move targets.)

Area names (View > Show section names turns the labels off)
- Toolbar        top row: Open folder, Back, Up, path, Filter, Min MB, View, Tools
- Favorites      top left        - Folders       folder tree below it
- Files          middle list     - Preview       picture or video, top right
- Playback       buttons under the preview
- Quick actions  Recycle button, Pinned folders, Move to
- File info      description of the selected file
- Message bar    appears after an action      - Progress bar   appears while files move
- Move bar       Base folder, Folder name, Move, Undo, Rename, Select all
- Status bar     bottom line with counts and sizes
- Find duplicates window: Scan bar, Results, Keep bar, Remove bar

Visual Studio / MSBuild
- Open ReelSort.sln in Visual Studio 2019/2022 (workload ".NET desktop development") and press F5, or run
  "msbuild ReelSort.sln /p:Configuration=Release". Output goes to bin\Release\ReelSort.exe.
- build.bat does the same without Visual Studio.

Organize and flatten (Tools menu, or right-click a folder in the tree)
- Organize videos by resolution: moves videos into 8K, 4K, 1440p, 1080p, 720p or SD folders
  (or exact sizes such as 1920x1080). Videos Windows cannot read stay where they are.
  Subtitle files are not moved with their videos.
- Bring subfolder files into this folder: moves files out of all subfolders. Hidden and system
  files and the _Duplicates folder are left alone.
- Both show a preview first, and Undo reverses the whole run until ReelSort is closed.
- Area names in these windows: Options bar, Preview list, Action bar.
