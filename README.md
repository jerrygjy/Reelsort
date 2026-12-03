# ReelSort

**Preview. Sort. Reclaim your space.**

ReelSort turns a cluttered video and picture folder into an organised library. Watch a clip, send it where it
belongs with one key, and find out what is eating your drive. Free, open source and built for Windows.

![ReelSort main window with file list and video preview](docs/screenshots/main.png)

## Why ReelSort

- **See it before you move it.** Thumbnails and a built-in preview with seek, volume and rotation.
- **Sort at speed.** Number keys send files to your folders, pinned folders are one click away, and moves can be undone.
- **Spot the space hogs.** Folder sizes and share bars put your biggest files and folders in plain sight.
- **Clear out duplicates.** Matching copies are grouped, and you choose which one to keep.
- **Reorganize in one go.** Group videos into folders by resolution, or pull files out of subfolders, with a preview first.
- **Think before you delete.** Hover hints suggest what a file probably is.
- **Yours alone.** No accounts, no third-party packages and no network code of its own.

## Find what takes up space

![Files and folders sorted by size with share bars](docs/screenshots/storage.png)

## Clear out duplicates

Scan the listed files, then keep the oldest, newest or shortest-named copy of each match, or choose by hand.

## Warning

ReelSort moves, renames and deletes your files. Try it on copies first and keep a backup. It is provided
as is, without warranty.

- The "safe to delete" hints are guesses from a file's location, name and extension. The contents are not checked.
- Undo covers moves made since the app was opened. It does not cover renames or deletions.
- Double-clicking a file opens it with its Windows default program. For programs and scripts, that runs them.
- Duplicate results are only exact when "Compare whole files" is ticked.

## Build

Needs Windows 10 or 11 with .NET Framework 4.8. Put `ReelSort.cs` and `build.bat` in one folder and run
`build.bat`. A `ReelSort.sln` is included for Visual Studio.

## Use

See [README.txt](README.txt) for the controls and features.

## Data stored on your PC

ReelSort has no network code of its own. It keeps these files in `%AppData%\ReelSort\`:

| File | Contents |
|---|---|
| `settings.txt` | Last folder, base folder, window and display preferences |
| `moves.log` | Every move and rename, with full paths |
| `rotations.txt` | Saved preview rotation per file, with full paths |
| `pinned.txt` | Pinned folder paths |
| `favorites.txt` | Favorite folder paths |

Delete that folder to clear them. Check these files for private paths before attaching them to a bug report.

## License

[MIT](LICENSE)
