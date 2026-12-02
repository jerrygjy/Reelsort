# ReelSort

A Windows file browser for sorting videos and pictures: preview, quick-move into folders, see what uses
storage, and find duplicates. One C# source file, WPF, no third-party packages.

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

Delete that folder to clear them. Check these files for private paths before attaching them to a bug report.

## License

[MIT](LICENSE)
