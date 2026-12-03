// ReelSort - a manual file browser / mover / duplicate finder for Windows (WPF, C# 5 compatible).
// Build with build.bat (uses the C# compiler that ships with Windows - nothing to install).
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace ReelSort
{
    public static class Program
    {
        [STAThread]
        public static void Main()
        {
            var app = new Application();
            app.DispatcherUnhandledException += (s, e) =>
            {
                MessageBox.Show(e.Exception.Message, "ReelSort - error", MessageBoxButton.OK, MessageBoxImage.Warning);
                e.Handled = true;
            };
            Theme.Apply(app);
            app.Run(new MainWindow());
        }
    }

    // ------------------------------------------------------------------ look: light theme, one accent colour
    public static class Theme
    {
        public static readonly Brush Page = Make(246, 247, 249);
        public static readonly Brush Line = Make(218, 222, 228);
        public static readonly Brush Muted = Make(100, 108, 120);
        public static readonly Brush Done = Make(232, 245, 236);
        public static readonly Brush Warn = Make(254, 243, 214);
        public static readonly Brush FileBar = Make(37, 99, 235);
        public static readonly Brush FolderBar = Make(217, 119, 6);
        public static readonly Brush BarTrack = Make(233, 236, 241);
        public static readonly Brush Ink = Make(17, 24, 39);
        public static readonly Brush DoneInk = Make(20, 83, 45);
        public static readonly Brush WarnInk = Make(113, 63, 18);
        public static readonly Brush Stop = Make(253, 226, 226);
        public static readonly Brush StopInk = Make(127, 29, 29);

        static Brush Make(byte r, byte g, byte b)
        {
            var br = new SolidColorBrush(Color.FromRgb(r, g, b));
            br.Freeze();
            return br;
        }

        const string Xaml = @"
<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                    xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
  <Style TargetType='Button'>
    <Setter Property='Background' Value='#FFFFFF'/>
    <Setter Property='Foreground' Value='#1F2937'/>
    <Setter Property='HorizontalContentAlignment' Value='Center'/>
    <Setter Property='BorderBrush' Value='#CBD1D9'/>
    <Setter Property='BorderThickness' Value='1'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='Button'>
          <Border x:Name='box' CornerRadius='5' Background='{TemplateBinding Background}'
                  BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}'>
            <ContentPresenter Margin='{TemplateBinding Padding}' HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}'
                              VerticalAlignment='Center' RecognizesAccessKey='True'/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='box' Property='Opacity' Value='0.85'/></Trigger>
            <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='box' Property='BorderBrush' Value='#2563EB'/></Trigger>
            <Trigger Property='IsPressed' Value='True'><Setter TargetName='box' Property='Opacity' Value='0.65'/></Trigger>
            <Trigger Property='IsEnabled' Value='False'><Setter TargetName='box' Property='Opacity' Value='0.4'/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
  <Style x:Key='Primary' TargetType='Button' BasedOn='{StaticResource {x:Type Button}}'>
    <Setter Property='Background' Value='#2563EB'/>
    <Setter Property='BorderBrush' Value='#2563EB'/>
    <Setter Property='Foreground' Value='#FFFFFF'/>
    <Setter Property='FontWeight' Value='SemiBold'/>
  </Style>
  <Style x:Key='Danger' TargetType='Button' BasedOn='{StaticResource {x:Type Button}}'>
    <Setter Property='Background' Value='#DC2626'/>
    <Setter Property='BorderBrush' Value='#DC2626'/>
    <Setter Property='Foreground' Value='#FFFFFF'/>
    <Setter Property='FontWeight' Value='SemiBold'/>
    <Style.Triggers>
      <Trigger Property='IsEnabled' Value='False'>
        <Setter Property='Background' Value='#FFFFFF'/>
        <Setter Property='BorderBrush' Value='#6B7280'/>
        <Setter Property='Foreground' Value='#374151'/>
      </Trigger>
    </Style.Triggers>
  </Style>
  <Style TargetType='ToolTip'>
    <Setter Property='Background' Value='#FFFFFF'/>
    <Setter Property='Foreground' Value='#111827'/>
    <Setter Property='BorderBrush' Value='#6B7280'/>
    <Setter Property='Padding' Value='12,10'/>
    <Setter Property='FontFamily' Value='Segoe UI'/>
    <Setter Property='FontSize' Value='13.5'/>
  </Style>
  <Style TargetType='TextBox'>
    <Setter Property='Padding' Value='4,3'/>
    <Setter Property='BorderBrush' Value='#CBD1D9'/>
  </Style>
</ResourceDictionary>";

        public static void Apply(Application app)
        {
            // If the styles cannot be loaded the app still starts, with the standard Windows look.
            try { app.Resources = (ResourceDictionary)XamlReader.Parse(Xaml); }
            catch (Exception ex) { Debug.WriteLine(ex.Message); }
        }
    }

    // ------------------------------------------------------------------ helpers
    public class MoveRec { public string From; public string To; public string Created; }   // Created: folder made for this move

    public class FileItem : INotifyPropertyChanged
    {
        public const double BarMax = 90;
        public event PropertyChangedEventHandler PropertyChanged;
        public string Name { get; set; }
        public string FullPath { get; set; }
        public long Size { get; set; }          // for a folder: everything inside it, once counted
        public DateTime Modified { get; set; }
        public bool IsDir { get; set; }
        public bool SizeKnown { get; set; }     // folders only
        public bool Counting { get; set; }      // folders only
        public string Ext { get; set; }
        public double BarWidth { get; private set; }
        public string ShareText { get; private set; }
        public Brush BarBrush { get { return IsDir ? Theme.FolderBar : Theme.FileBar; } }
        public string SizeText { get { return !IsDir || SizeKnown ? U.Size(Size) : Counting ? "counting…" : ""; } }
        public string ModifiedText { get { return Modified.ToString("yyyy-MM-dd HH:mm"); } }
        public string Folder { get { return Path.GetDirectoryName(FullPath); } }
        ImageSource thumb;
        bool thumbAsked;
        public ImageSource Thumb
        {
            get
            {
                if (!thumbAsked && !IsDir && U.IsMedia(Ext)) { thumbAsked = true; thumb = Thumbs.Request(this); }
                return thumb;
            }
        }
        public void SetThumb(ImageSource picture)
        {
            thumb = picture;
            Changed("Thumb"); Changed("IconVisibility"); Changed("ThumbVisibility");
        }
        public Transform ThumbTransform
        {
            get { return new RotateTransform(Prefs.RotateThumbnails && !IsDir && U.IsMedia(Ext) ? Rotations.Get(FullPath) : 0); }
        }
        public void RotationChanged() { Changed("ThumbTransform"); }
        TypeStyle type;
        TypeStyle Icon { get { return type ?? (type = TypeStyle.For(Ext)); } }
        public string Glyph { get { return Icon.Glyph; } }
        public string TypeLabel { get { return Icon.Label; } }
        public Brush TypeColour { get { return Icon.Colour; } }
        public Visibility FolderVisibility { get { return IsDir ? Visibility.Visible : Visibility.Collapsed; } }
        public Visibility IconVisibility { get { return !IsDir && Thumb == null ? Visibility.Visible : Visibility.Collapsed; } }
        public Visibility ThumbVisibility { get { return !IsDir && Thumb != null ? Visibility.Visible : Visibility.Collapsed; } }

        public void SetFolderSize(long bytes, bool known, bool counting)
        {
            Size = bytes; SizeKnown = known; Counting = counting;
            Changed("Size"); Changed("SizeText");
        }

        // The bar compares with the largest item listed; the percentage is of the whole total.
        public void SetShare(long largest, long total)
        {
            bool has = Size > 0 && largest > 0 && total > 0;
            double width = has ? Math.Max(2, BarMax * Size / largest) : 0;
            double pct = has ? 100.0 * Size / total : 0;
            string text = !has ? "" : pct < 0.1 ? "<0.1%" : pct.ToString("0.#", CultureInfo.InvariantCulture) + "%";
            if (width != BarWidth) { BarWidth = width; Changed("BarWidth"); }
            if (text != ShareText) { ShareText = text; Changed("ShareText"); }
        }

        void Changed(string name)
        {
            if (PropertyChanged != null) PropertyChanged(this, new PropertyChangedEventArgs(name));
        }
    }

    // ------------------------------------------------------------------ "what is this, can I delete it?"
    // An estimate from the location, name and extension only - file contents are never opened.
    // When in doubt the answer is "check first", not "safe".
    public enum Safety { Safe, Check, Keep }

    public class Advice
    {
        public Safety Level;
        public string What, Does, Why;
        public List<string> Notes = new List<string>();

        public string Verdict
        {
            get
            {
                if (Level == Safety.Safe) return "✔ Usually safe to delete";
                if (Level == Safety.Keep) return "✖ Do not delete by hand";
                return "? Check before deleting";
            }
        }

        public string Text()
        {
            var sb = new StringBuilder();
            sb.AppendLine(Verdict);
            sb.AppendLine("Looks like: " + What);
            sb.AppendLine("What it does: " + Does);
            sb.Append(Why);
            foreach (var n in Notes) sb.Append("\n• " + n);
            return sb.ToString();
        }
    }

    public static class FileGuide
    {
        static Advice A(Safety level, string what, string does, string why)
        {
            return new Advice { Level = level, What = what, Does = does, Why = why };
        }

        static bool Under(string path, string root)
        {
            if (string.IsNullOrEmpty(root)) return false;
            string r = root.TrimEnd('\\');
            return string.Equals(path, r, StringComparison.OrdinalIgnoreCase)
                || path.StartsWith(r + "\\", StringComparison.OrdinalIgnoreCase);
        }

        static bool Same(string path, Environment.SpecialFolder folder)
        {
            string p = Environment.GetFolderPath(folder);
            return p.Length > 0 && string.Equals(path, p.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
        }

        static bool In(string value, params string[] set) { return Array.IndexOf(set, value) >= 0; }

        public static Advice For(FileItem it)
        {
            string path = it.FullPath.TrimEnd('\\');
            string name = it.Name.ToLowerInvariant();
            string ext = (it.Ext ?? "").ToLowerInvariant();
            // parts of the path; for a file its own name is left out
            var all = path.ToLowerInvariant().Split('\\');
            var dirs = it.IsDir ? all : all.Take(all.Length - 1).ToArray();

            Advice a = Location(it, path, name, dirs) ?? (it.IsDir ? ForFolder(path, name) : ForFile(it, name, ext, dirs));

            if (a.Level != Safety.Keep)
            {
                if (!it.IsDir && Regex.IsMatch(Path.GetFileNameWithoutExtension(name), @"( \(\d+\)| - copy( \(\d+\))?)$"))
                    a.Notes.Add("The name suggests a second copy. Use Tools > Find duplicates to confirm.");
                if (dirs.Any(d => d.StartsWith("onedrive")))
                    a.Notes.Add("In OneDrive: deleting also removes it from the cloud and your other devices.");
                int years = (int)((DateTime.Now - it.Modified).TotalDays / 365);
                if (!it.IsDir && years >= 1)
                    a.Notes.Add("Not changed for over " + years + (years == 1 ? " year" : " years") + " (it may still have been opened).");
            }
            return a;
        }

        // Rules decided by where the item is. These win over anything its name or extension suggests.
        static Advice Location(FileItem it, string path, string name, string[] dirs)
        {
            if (!it.IsDir && In(name, "pagefile.sys", "hiberfil.sys", "swapfile.sys"))
                return A(Safety.Keep, "Windows memory file", "Holds memory contents for paging, sleep or hibernation.",
                    "Windows manages it. Change it in system settings, not by deleting it.");
            if (dirs.Contains("$recycle.bin"))
                return A(Safety.Check, "Recycle Bin storage", "Holds files you have already deleted.",
                    "Free the space with 'Empty Recycle Bin' after checking nothing there is needed.");
            if (dirs.Contains("system volume information"))
                return A(Safety.Keep, "Windows system data", "Restore points and drive indexing.", "Manage it through System Protection.");
            if (dirs.Contains("windows.old"))
                return A(Safety.Check, "Previous Windows installation", "Lets you roll back after an upgrade.",
                    "Remove it in Settings > System > Storage once you will not roll back or recover files from it.");

            string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            if (Under(path, Path.GetTempPath()) || Under(path, Path.Combine(windows, "Temp")))
                return A(Safety.Safe, "Temporary data", "Scratch space for programs and installers.",
                    "Close your programs first; anything still in use will refuse to go.");
            if (Under(path, windows))
                return A(Safety.Keep, "Part of Windows", "Used by the operating system.",
                    "Deleting it can stop Windows working. Use Disk Cleanup to free space.");
            if (Under(path, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles))
                || Under(path, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86))
                || dirs.Contains("program files") || dirs.Contains("program files (x86)"))
                return A(Safety.Keep, "Part of an installed program", "Needed for that program to run.",
                    "Uninstall the program in Settings > Apps instead.");
            if (dirs.Contains("steamapps"))
                return A(Safety.Keep, "Steam game data", "Installed games and their files.", "Uninstall the game from Steam instead.");
            if (Under(path, Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData)))
                return A(Safety.Keep, "Shared program data", "Settings and data programs use for all users.",
                    "Uninstall the program that owns it instead.");
            if (name.StartsWith("ntuser."))
                return A(Safety.Keep, "Your Windows profile settings", "Stores your account's registry settings.", "Windows needs it to sign you in.");

            bool appData = dirs.Contains("appdata");
            if (appData && dirs.Any(d => In(d, "cache", "caches", "code cache", "gpucache", "cache_data", "shadercache")))
                return A(Safety.Safe, "App cache", "Saved copies that make an app load faster.",
                    "Close the app first. It rebuilds the cache when needed.");
            if (appData)
                return A(Safety.Keep, "App settings and data", "Profiles, saved logins, settings or app databases.",
                    "Deleting it can reset or break the app. Use the app's own clean-up option.");

            if (dirs.Contains(".git"))
                return A(Safety.Keep, "Git repository data", "The version history of a code project.", "Deleting it loses that history.");
            if (dirs.Contains("node_modules"))
                return A(Safety.Check, "Downloaded code packages", "Libraries a JavaScript project uses.",
                    "Can usually be reinstalled with 'npm install' if the project is yours and has a package.json.");
            if (dirs.Contains("_duplicates"))
                return A(Safety.Check, "Duplicate set aside by ReelSort", "A file you moved out as a duplicate.",
                    "Usually removable once you have checked the kept copy still exists.");
            return null;
        }

        static Advice ForFolder(string path, string name)
        {
            if (Same(path, Environment.SpecialFolder.UserProfile) || name == "users")
                return A(Safety.Keep, "User profile folder", "Holds a person's files and settings.", "Open it and clean up individual items.");
            if (Same(path, Environment.SpecialFolder.MyDocuments) || Same(path, Environment.SpecialFolder.DesktopDirectory)
                || Same(path, Environment.SpecialFolder.MyVideos) || Same(path, Environment.SpecialFolder.MyPictures)
                || Same(path, Environment.SpecialFolder.MyMusic) || name == "downloads" || name.StartsWith("onedrive"))
                return A(Safety.Keep, "One of your main folders", "Where Windows and apps keep your files.", "Keep the folder; clean up what is inside it.");
            if (name == "appdata")
                return A(Safety.Keep, "App data folder", "Settings and data for your apps.", "Do not remove it.");
            if (In(name, "cache", "caches", "temp", "tmp"))
                return A(Safety.Check, "Cache or temporary folder (by its name)", "Often holds files that can be recreated.",
                    "Open it and confirm which program uses it.");
            if (In(name, "bin", "obj", "build", "dist"))
                return A(Safety.Check, "Possibly build output", "Compiled results of a code project.",
                    "Removable only if it can be rebuilt; some apps keep real files in folders with this name.");
            if (In(name, "backup", "backups", "old"))
                return A(Safety.Check, "Backup folder", "Older copies kept in case something is lost.", "Check the originals still exist.");
            return A(Safety.Check, "Folder", "Groups other files.", "Open it and look at what is inside before deciding.");
        }

        static Advice ForFile(FileItem it, string name, string ext, string[] dirs)
        {
            bool downloads = dirs.Contains("downloads");

            if (In(name, "thumbs.db", "desktop.ini", ".ds_store"))
                return A(Safety.Safe, "Folder display helper", "Stores thumbnails or how a folder looks.", "Recreated if needed. Frees very little space.");
            if (name.StartsWith("~$"))
                return A(Safety.Safe, "Office lock file", "Marks a document as open.", "Close the document first.");
            if (In(ext, ".tmp", ".temp"))
                return A(Safety.Safe, "Temporary file", "Short-lived working data.", "Close the program that made it first.");
            if (In(ext, ".crdownload", ".part", ".partial", ".!ut", ".!qb"))
                return A(Safety.Safe, "Unfinished download", "Partly downloaded data.", "Only if you are no longer downloading or resuming it.");
            if (In(ext, ".dmp", ".mdmp"))
                return A(Safety.Safe, "Crash dump", "A snapshot taken when something crashed.", "Only needed if someone is investigating the crash.");
            if (ext == ".log")
                return A(Safety.Safe, "Log file", "A text record of what a program did.", "Only needed for troubleshooting.");

            if (ext == ".ts" && it.Size < 200 * 1024)
                return A(Safety.Check, "TypeScript code or a short video piece", "Source code, or one segment of a stream.", "Open it to see which.");
            if (U.VideoExt.Contains(ext))
            {
                string what = "Video";
                if (name.StartsWith("screen recording") || name.StartsWith("screenrec")) what = "Screen recording";
                else if (Regex.IsMatch(name, @"^vid-\d{8}-wa")) what = "Video received through WhatsApp";
                else if (Regex.IsMatch(name, @"^(img_|vid_|mvi_|dsc|dji_|gopr|gh\d|gx\d|pxl_)")) what = "Camera or phone recording";
                return A(Safety.Check, what, "Your own media; no program needs it.",
                    "Preview it first. It may be your only copy.");
            }
            if (U.ImageExt.Contains(ext) || In(ext, ".heic", ".raw", ".cr2", ".nef", ".arw", ".dng"))
                return A(Safety.Check, name.StartsWith("screenshot") ? "Screenshot" : "Picture", "Your own media, or artwork for something beside it.",
                    "Look at it first. It may be your only copy.");
            if (In(ext, ".mp3", ".wav", ".flac", ".m4a", ".aac", ".ogg", ".wma"))
                return A(Safety.Check, "Audio", "Music, a voice recording or a sound effect.", "Check it is not your only copy.");
            if (In(ext, ".srt", ".vtt", ".ass", ".ssa", ".sub", ".idx"))
                return A(Safety.Check, "Subtitles", "Text shown with a video of a similar name.", "Removable if that video is gone.");
            if (In(ext, ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx", ".txt", ".md", ".csv", ".rtf", ".odt"))
                return A(Safety.Check, "Document", "Something written or recorded, by you or sent to you.", "Open it to confirm you do not need it.");

            if (In(ext, ".exe", ".msi", ".msix", ".appx"))
            {
                if (downloads && (ext != ".exe" || name.Contains("setup") || name.Contains("install")))
                    return A(Safety.Safe, "Downloaded installer", "Installs a program.",
                        "If the program is already installed, you can usually download this again.");
                return A(Safety.Check, "Program or installer", "Runs or installs software.",
                    "It may be a portable app you use directly.");
            }
            if (In(ext, ".dll", ".sys", ".drv", ".ocx"))
                return A(Safety.Keep, "Program component", "Code that a program or device driver loads.", "Removing it can break that software.");
            if (In(ext, ".zip", ".rar", ".7z", ".gz", ".tar"))
                return A(Safety.Check, "Compressed archive", "Bundles other files into one.", "Removable if you have extracted it and checked the result.");
            if (In(ext, ".iso", ".img"))
                return A(Safety.Check, "Disc image", "A copy of a disc or installer.", "Removable if you can download or recreate it.");
            if (In(ext, ".vhd", ".vhdx", ".vmdk", ".vdi", ".qcow2"))
                return A(Safety.Keep, "Virtual machine disk", "A whole virtual computer or Linux/Docker storage.",
                    "Remove it from the app that created it, only if you no longer need that machine.");
            if (ext == ".pst")
                return A(Safety.Keep, "Outlook data file", "Can hold the only copy of mail, contacts and calendar.", "Manage it from Outlook.");
            if (ext == ".ost")
                return A(Safety.Check, "Outlook offline copy", "A local copy of a mailbox.", "Manage it from Outlook account settings.");
            if (In(ext, ".db", ".sqlite", ".dat", ".mdb", ".accdb"))
                return A(Safety.Check, "Data file or database", "Stores information for a program.", "Find out which program uses it first.");
            if (In(ext, ".bak", ".old"))
                return A(Safety.Check, "Backup copy", "An earlier version kept for safety.", "Removable if the current file works.");
            if (ext == ".lnk")
                return A(Safety.Safe, "Shortcut", "Points to a program or file elsewhere.", "Removes only the shortcut, not its target.");
            if (In(ext, ".cs", ".js", ".py", ".java", ".cpp", ".h", ".html", ".css", ".json", ".xml", ".bat", ".cmd", ".ps1", ".sln", ".csproj"))
                return A(Safety.Check, "Code, script or settings file", "Part of a project or a program's setup.", "Keep it unless you know what uses it.");
            return A(Safety.Check, "Unrecognised file type " + ext, "Not known to ReelSort.", "Find out what made it before removing it.");
        }
    }

    // ------------------------------------------------------------------ view preferences
    public static class Prefs
    {
        public static double TextScale = 1;
        public static bool RememberRotation = true;
        public static bool RotateThumbnails = true;
        public static bool SectionNames = true;
    }

    // Rotation chosen for each file, kept in %AppData%\ReelSort\rotations.txt as "degrees<TAB>path".
    // Only the way ReelSort shows the file changes; the file itself is never rewritten.
    public static class Rotations
    {
        static readonly object gate = new object();
        static Dictionary<string, int> map;

        static string Store
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ReelSort", "rotations.txt"); }
        }

        static void Load()
        {
            if (map != null) return;
            map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (!File.Exists(Store)) return;
                foreach (string line in File.ReadAllLines(Store, Encoding.UTF8))
                {
                    var part = line.Split('\t');
                    int a;
                    if (part.Length == 2 && int.TryParse(part[0], out a) && (a == 90 || a == 180 || a == 270)) map[part[1]] = a;
                }
            }
            catch { }
        }

        static void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Store));
                File.WriteAllLines(Store, map.Select(kv => kv.Value + "\t" + kv.Key).ToArray(), Encoding.UTF8);
            }
            catch { }
        }

        public static int Get(string path)
        {
            if (!Prefs.RememberRotation) return 0;
            lock (gate)
            {
                Load();
                int a;
                return map.TryGetValue(path, out a) ? a : 0;
            }
        }

        public static void Set(string path, int angle)
        {
            lock (gate)
            {
                Load();
                if (angle == 0) map.Remove(path); else map[path] = angle;
                Save();
            }
        }

        // A file or folder was moved or renamed: its rotations go with it.
        public static void Moved(string from, string to)
        {
            lock (gate)
            {
                Load();
                string inside = from + "\\";
                var keys = map.Keys.Where(k => string.Equals(k, from, StringComparison.OrdinalIgnoreCase)
                    || k.StartsWith(inside, StringComparison.OrdinalIgnoreCase)).ToList();
                if (keys.Count == 0) return;
                foreach (var key in keys)
                {
                    int a = map[key];
                    map.Remove(key);
                    map[to + key.Substring(from.Length)] = a;
                }
                Save();
            }
        }

        public static void Clear()
        {
            lock (gate)
            {
                map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                Save();
            }
        }
    }

    // ------------------------------------------------------------------ pinned folders
    // One full path per line in %AppData%\ReelSort\pinned.txt; the order is the order of the Ctrl+number keys.
    // Pinned folders are where files are moved to; favorites are places to jump to.
    public static class Saved
    {
        public static readonly FolderList Pins = FolderList.Open("pinned.txt");
        public static readonly FolderList Favorites = FolderList.Open("favorites.txt");
    }

    public sealed class FolderList
    {
        readonly object gate = new object();
        readonly string file;
        List<string> list;

        FolderList(string fileName) { file = fileName; }

        public static FolderList Open(string fileName) { return new FolderList(fileName); }

        string Store
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ReelSort", file); }
        }

        void Load()
        {
            if (list != null) return;
            list = new List<string>();
            try { if (File.Exists(Store)) list.AddRange(File.ReadAllLines(Store, Encoding.UTF8).Where(l => l.Length > 0)); }
            catch { }
        }

        void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Store));
                File.WriteAllLines(Store, list.ToArray(), Encoding.UTF8);
            }
            catch { }
        }

        // "C:\" keeps its backslash; other folders lose a trailing one.
        static string Clean(string path)
        {
            string p = Path.GetFullPath(path);
            return p.Length > 3 ? p.TrimEnd('\\') : p;
        }

        public List<string> All()
        {
            lock (gate) { Load(); return list.ToList(); }
        }

        // False if it was already pinned.
        public bool Add(string path)
        {
            lock (gate)
            {
                Load();
                string p = Clean(path);
                if (list.Contains(p, StringComparer.OrdinalIgnoreCase)) return false;
                list.Add(p);
                Save();
                return true;
            }
        }

        public bool Has(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            lock (gate)
            {
                Load();
                return list.Contains(Clean(path), StringComparer.OrdinalIgnoreCase);
            }
        }

        public void Remove(string path)
        {
            lock (gate)
            {
                Load();
                path = Clean(path);
                list.RemoveAll(x => string.Equals(x, path, StringComparison.OrdinalIgnoreCase));
                Save();
            }
        }

        // A pinned folder (or a folder above it) was renamed: the pin follows.
        public void Moved(string from, string to)
        {
            lock (gate)
            {
                Load();
                bool changed = false;
                for (int i = 0; i < list.Count; i++)
                    if (string.Equals(list[i], from, StringComparison.OrdinalIgnoreCase) || list[i].StartsWith(from + "\\", StringComparison.OrdinalIgnoreCase))
                    {
                        list[i] = to + list[i].Substring(from.Length);
                        changed = true;
                    }
                if (changed) Save();
            }
        }
    }

    // ------------------------------------------------------------------ preferences window
    public class PrefsWindow : Window
    {
        static readonly double[] Scales = { 1.0, 1.15, 1.3, 1.5 };
        public double ChosenScale;
        public bool ChosenRemember, ChosenThumbs, ForgetRotations;

        public PrefsWindow(Window owner)
        {
            Owner = owner; Title = "Preferences"; Width = 480; SizeToContent = SizeToContent.Height;
            WindowStartupLocation = WindowStartupLocation.CenterOwner; ResizeMode = ResizeMode.NoResize;
            FontSize = 12 * Prefs.TextScale;
            var sp = new StackPanel { Margin = new Thickness(16) };

            sp.Children.Add(Heading("Text size"));
            var size = new ComboBox { Margin = new Thickness(0, 4, 0, 2) };
            foreach (var name in new[] { "Normal", "Large (115%)", "Larger (130%)", "Largest (150%)" }) size.Items.Add(name);
            int current = 0;
            for (int i = 0; i < Scales.Length; i++) if (Prefs.TextScale >= Scales[i] - 0.01) current = i;
            size.SelectedIndex = current;
            sp.Children.Add(size);
            sp.Children.Add(new TextBlock { Text = "Shortcuts: Ctrl and +, Ctrl and −, Ctrl and 0 (normal).", Foreground = Theme.Muted, TextWrapping = TextWrapping.Wrap });

            sp.Children.Add(Heading("Rotation"));
            var remember = new CheckBox { Content = "Remember the rotation of each picture and video", IsChecked = Prefs.RememberRotation, Margin = new Thickness(0, 6, 0, 0) };
            var thumbs = new CheckBox { Content = "Show thumbnails rotated the same way", IsChecked = Prefs.RotateThumbnails, Margin = new Thickness(0, 6, 0, 0) };
            sp.Children.Add(remember);
            sp.Children.Add(thumbs);
            var forget = U.Btn("trash", "Forget all saved rotations", (s, e) =>
            {
                ForgetRotations = true;
                var b = (Button)s;
                U.SetLabel(b, "ok", "Will be forgotten when you press OK");
                b.IsEnabled = false;
            });
            forget.HorizontalAlignment = HorizontalAlignment.Left;
            forget.Margin = new Thickness(0, 8, 0, 0);
            sp.Children.Add(forget);

            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
            var ok = U.Btn("ok", "OK", (s, e) =>
            {
                ChosenScale = Scales[Math.Max(0, size.SelectedIndex)];
                ChosenRemember = remember.IsChecked == true;
                ChosenThumbs = thumbs.IsChecked == true;
                DialogResult = true;
            });
            ok.IsDefault = true;
            var cancel = U.Btn("cancel", "Cancel", (s, e) => { DialogResult = false; });
            cancel.IsCancel = true;
            row.Children.Add(ok); row.Children.Add(cancel);
            sp.Children.Add(row);
            Content = sp;
        }

        static TextBlock Heading(string text)
        {
            return new TextBlock { Text = text, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 0) };
        }
    }

    // ------------------------------------------------------------------ file type icons
    public class TypeStyle
    {
        public string Glyph, Label;
        public Brush Colour;

        static Brush B(byte r, byte g, byte b)
        {
            var br = new SolidColorBrush(Color.FromRgb(r, g, b));
            br.Freeze();
            return br;
        }

        // Colour and symbol say what kind of file it is; the label gives the exact extension.
        static readonly string[][] Kinds =
        {
            new[] { "♪", ".mp3 .wav .flac .m4a .aac .ogg .wma" },
            new[] { "≡", ".doc .docx .txt .md .rtf .odt" },
            new[] { "▦", ".xls .xlsx .csv .ods" },
            new[] { "▣", ".ppt .pptx .odp" },
            new[] { "¶", ".pdf" },
            new[] { "▤", ".zip .rar .7z .gz .tar" },
            new[] { "⚙", ".exe .msi .msix .appx" },
            new[] { "◆", ".dll .sys .drv .ocx" },
            new[] { "#", ".cs .js .ts .py .java .cpp .h .html .css .json .xml .bat .cmd .ps1 .sln .csproj" },
            new[] { "◎", ".iso .img .vhd .vhdx .vmdk .vdi .qcow2" },
            new[] { "“", ".srt .vtt .ass .ssa .sub .idx" }
        };
        static readonly Brush[] KindColours =
        {
            B(190, 24, 93), B(29, 78, 216), B(15, 118, 110), B(194, 65, 12), B(185, 28, 28), B(146, 64, 14),
            B(51, 65, 85), B(87, 83, 78), B(67, 56, 202), B(14, 116, 144), B(112, 26, 117)
        };
        static readonly Brush VideoColour = B(109, 40, 217), ImageColour = B(4, 120, 87), OtherColour = B(82, 94, 112);

        public static TypeStyle For(string ext)
        {
            string e = (ext ?? "").ToLowerInvariant();
            string label = e.Length > 1 ? e.Substring(1).ToUpperInvariant() : "FILE";
            if (label.Length > 5) label = label.Substring(0, 5);
            var t = new TypeStyle { Glyph = "•", Label = label, Colour = OtherColour };
            if (e == ".ts") { t.Glyph = "#"; t.Colour = KindColours[8]; return t; }
            if (U.VideoExt.Contains(e)) { t.Glyph = "▶"; t.Colour = VideoColour; return t; }
            if (U.ImageExt.Contains(e)) { t.Glyph = "▲"; t.Colour = ImageColour; return t; }
            for (int i = 0; i < Kinds.Length; i++)
                if (Array.IndexOf(Kinds[i][1].Split(' '), e) >= 0) { t.Glyph = Kinds[i][0]; t.Colour = KindColours[i]; break; }
            return t;
        }
    }

    // ------------------------------------------------------------------ thumbnails
    // Asks Windows for the same thumbnails Explorer shows, one at a time on a background thread.
    // Newest requests go first, so the rows on screen are served before rows scrolled past.
    public static class Thumbs
    {
        [StructLayout(LayoutKind.Sequential)]
        struct SIZE { public int cx, cy; }

        [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItemImageFactory
        {
            [PreserveSig]
            int GetImage(SIZE size, int flags, out IntPtr bitmap);
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHCreateItemFromParsingName(string path, IntPtr bindContext, ref Guid riid,
            [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory item);

        [DllImport("gdi32.dll")]
        static extern bool DeleteObject(IntPtr handle);

        public static bool Enabled = true;
        static readonly LinkedList<FileItem> queue = new LinkedList<FileItem>();
        static readonly object gate = new object();
        static readonly object working = new object();
        static readonly Dictionary<string, ImageSource> cache = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);
        static bool paused;
        static Thread worker;
        static Dispatcher ui;

        static string Key(FileItem f) { return f.FullPath + "|" + f.Size + "|" + f.Modified.Ticks; }

        // Returns a cached thumbnail, or null after queueing the file.
        public static ImageSource Request(FileItem f)
        {
            if (!Enabled) return null;
            ImageSource known;
            if (cache.TryGetValue(Key(f), out known)) return known;
            lock (gate)
            {
                queue.AddFirst(f);
                if (worker == null)
                {
                    ui = Dispatcher.CurrentDispatcher;
                    worker = new Thread(Work) { IsBackground = true };
                    worker.SetApartmentState(ApartmentState.STA);
                    worker.Start();
                }
                Monitor.PulseAll(gate);
            }
            return null;
        }

        public static void Clear() { lock (gate) queue.Clear(); }

        // Call before moving or deleting: waits (briefly) until no file is being read for a thumbnail.
        public static void Pause()
        {
            lock (gate) paused = true;
            if (Monitor.TryEnter(working, 3000)) Monitor.Exit(working);
        }

        public static void Resume()
        {
            lock (gate) { paused = false; Monitor.PulseAll(gate); }
        }

        static void Work()
        {
            while (true)
            {
                FileItem item;
                lock (gate)
                {
                    while (paused || queue.Count == 0) Monitor.Wait(gate);
                    item = queue.First.Value;
                    queue.RemoveFirst();
                    Monitor.Enter(working);
                }
                ImageSource picture;
                try { picture = Load(item.FullPath); }
                finally { Monitor.Exit(working); }
                if (picture == null) continue;
                FileItem done = item;
                ImageSource result = picture;
                ui.BeginInvoke(new Action(() =>
                {
                    if (cache.Count > 2000) cache.Clear();
                    cache[Key(done)] = result;
                    done.SetThumb(result);
                }), DispatcherPriority.Background);
            }
        }

        static ImageSource Load(string path)
        {
            IntPtr bitmap = IntPtr.Zero;
            IShellItemImageFactory factory = null;
            try
            {
                // online-only cloud files are skipped: reading them would download them
                if (((int)File.GetAttributes(path) & (0x1000 | 0x400000)) != 0) return null;
                Guid iid = typeof(IShellItemImageFactory).GUID;
                if (SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out factory) != 0) return null;
                var size = new SIZE { cx = 128, cy = 128 };
                // 0x8 = real thumbnails only; without one the type icon stays
                if (factory.GetImage(size, 0x8, out bitmap) != 0 || bitmap == IntPtr.Zero) return null;
                var source = Imaging.CreateBitmapSourceFromHBitmap(bitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                source.Freeze();
                return source;
            }
            catch { return null; }
            finally
            {
                if (bitmap != IntPtr.Zero) DeleteObject(bitmap);
                if (factory != null) Marshal.ReleaseComObject(factory);
            }
        }
    }

    // ------------------------------------------------------------------ the readable info card
    public static class AdviceCard
    {
        static TextBlock Text(string text, double size, Brush colour)
        {
            double scaled = size * Prefs.TextScale;
            return new TextBlock { Text = text, FontSize = scaled, Foreground = colour, TextWrapping = TextWrapping.Wrap, LineHeight = scaled * 1.4 };
        }

        public static StackPanel Build(FileItem it, bool withName)
        {
            var advice = FileGuide.For(it);
            var card = new StackPanel();
            TextOptions.SetTextFormattingMode(card, TextFormattingMode.Display);   // crisper small text
            if (withName)
            {
                var name = Text(it.Name, 16, Theme.Ink);
                name.FontWeight = FontWeights.SemiBold;
                name.Margin = new Thickness(0, 0, 0, 8);
                card.Children.Add(name);
            }

            // symbol and words carry the verdict, so it does not depend on seeing the colour
            Brush back = advice.Level == Safety.Safe ? Theme.Done : advice.Level == Safety.Keep ? Theme.Stop : Theme.Warn;
            Brush fore = advice.Level == Safety.Safe ? Theme.DoneInk : advice.Level == Safety.Keep ? Theme.StopInk : Theme.WarnInk;
            var verdict = Text(advice.Verdict, 15, fore);
            verdict.FontWeight = FontWeights.Bold;
            card.Children.Add(new Border { Child = verdict, Background = back, BorderBrush = fore, BorderThickness = new Thickness(4, 0, 0, 0), Padding = new Thickness(10, 6, 10, 6) });

            Section(card, "Looks like", advice.What);
            Section(card, "What it does", advice.Does);
            Section(card, "Before you delete", advice.Why);
            foreach (var note in advice.Notes)
            {
                var t = Text("• " + note, 13.5, Theme.Ink);
                t.Margin = new Thickness(0, 6, 0, 0);
                card.Children.Add(t);
            }
            var foot = Text("An estimate from location and name; contents are not checked.", 12.5, Theme.Muted);
            foot.Margin = new Thickness(0, 10, 0, 0);
            card.Children.Add(foot);
            return card;
        }

        static void Section(StackPanel card, string heading, string body)
        {
            var h = Text(heading, 12.5, Theme.Muted);
            h.FontWeight = FontWeights.SemiBold;
            h.Margin = new Thickness(0, 8, 0, 0);
            card.Children.Add(h);
            card.Children.Add(Text(body, 14, Theme.Ink));
        }
    }

    public class TipConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            var it = value as FileItem;
            if (it == null) return null;
            var card = AdviceCard.Build(it, true);
            card.Width = 380 * Prefs.TextScale;
            return card;
        }
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) { return Binding.DoNothing; }
    }

    // what a screen reader announces as the row's help text
    public class HelpConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            var it = value as FileItem;
            return it == null ? "" : FileGuide.For(it).Text();
        }
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) { return Binding.DoNothing; }
    }

    // Choices remembered between launches: one key=value per line in %AppData%\ReelSort\settings.txt.
    public static class Settings
    {
        static string FilePath
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ReelSort", "settings.txt"); }
        }

        public static Dictionary<string, string> Load()
        {
            var d = new Dictionary<string, string>();
            try
            {
                if (File.Exists(FilePath))
                    foreach (string line in File.ReadAllLines(FilePath, Encoding.UTF8))
                    {
                        int i = line.IndexOf('=');
                        if (i > 0) d[line.Substring(0, i)] = line.Substring(i + 1);
                    }
            }
            catch { }
            return d;
        }

        public static void Save(Dictionary<string, string> d)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                File.WriteAllLines(FilePath, d.Select(kv => kv.Key + "=" + kv.Value).ToArray(), Encoding.UTF8);
            }
            catch { }
        }

        public static string Text(Dictionary<string, string> d, string key)
        {
            string v;
            return d.TryGetValue(key, out v) ? v : "";
        }

        public static double Number(Dictionary<string, string> d, string key, double fallback, double min, double max)
        {
            double v;
            if (!double.TryParse(Text(d, key), NumberStyles.Float, CultureInfo.InvariantCulture, out v) || double.IsNaN(v)) return fallback;
            return Math.Max(min, Math.Min(max, v));
        }
    }

    public static class U
    {
        public static readonly HashSet<string> VideoExt = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { ".mp4", ".mov", ".m4v", ".mkv", ".avi", ".wmv", ".webm", ".flv", ".ts", ".mpg", ".mpeg", ".qt", ".3gp", ".mts", ".m2ts" };
        public static readonly HashSet<string> ImageExt = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { ".jpg", ".jpeg", ".png", ".gif", ".bmp", ".tif", ".tiff", ".webp" };

        public static bool IsMedia(string ext) { return VideoExt.Contains(ext) || ImageExt.Contains(ext); }

        public static string Size(long b)
        {
            string[] u = { "B", "KB", "MB", "GB", "TB" };
            double d = b; int i = 0;
            while (d >= 1024 && i < u.Length - 1) { d /= 1024; i++; }
            if (i == 0) return b + " B";
            return d.ToString("0.##", CultureInfo.InvariantCulture) + " " + u[i];
        }

        public static string UniquePath(string path)
        {
            if (!File.Exists(path) && !Directory.Exists(path)) return path;
            string dir = Path.GetDirectoryName(path);
            bool folder = Directory.Exists(path);
            string name = folder ? Path.GetFileName(path) : Path.GetFileNameWithoutExtension(path);
            string ext = folder ? "" : Path.GetExtension(path);
            for (int i = 1; ; i++)
            {
                string p = Path.Combine(dir, name + " (" + i + ")" + ext);
                if (!File.Exists(p) && !Directory.Exists(p)) return p;
            }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct FindData
        {
            public uint Attributes;
            public System.Runtime.InteropServices.ComTypes.FILETIME Created, Accessed, Written;
            public uint SizeHigh, SizeLow, ReparseTag, Reserved;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Name;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)] public string ShortName;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr FindFirstFileW(string path, out FindData data);

        [DllImport("kernel32.dll")]
        static extern bool FindClose(IntPtr handle);

        // True for junctions and symbolic links, which point somewhere else. OneDrive folders are also
        // "reparse points" but hold real content, so the attribute alone is not enough.
        public static bool IsLink(FileSystemInfo item)
        {
            try
            {
                if ((item.Attributes & FileAttributes.ReparsePoint) == 0) return false;
                FindData data;
                IntPtr handle = FindFirstFileW(item.FullName.TrimEnd('\\'), out data);
                if (handle == new IntPtr(-1)) return true;
                FindClose(handle);
                return (data.ReparseTag & 0x20000000u) != 0;   // "name surrogate"
            }
            catch { return true; }
        }

        // Online-only cloud file: reading its contents would download it.
        public static bool IsOnlineOnly(string path)
        {
            try { return ((int)File.GetAttributes(path) & (0x1000 | 0x400000)) != 0; }
            catch { return false; }
        }

        public static IEnumerable<FileInfo> EnumFiles(string root, bool recursive, CancellationToken ct)
        {
            var stack = new Stack<string>();
            stack.Push(root);
            while (stack.Count > 0)
            {
                ct.ThrowIfCancellationRequested();
                string d = stack.Pop();
                var di = new DirectoryInfo(d);
                FileInfo[] files = null;
                try { files = di.GetFiles(); } catch { }
                if (files != null) foreach (var f in files) yield return f;
                if (recursive)
                {
                    DirectoryInfo[] subs = null;
                    try { subs = di.GetDirectories(); } catch { }
                    if (subs != null)
                        foreach (var sd in subs)
                        {
                            if (IsLink(sd)) continue;
                            if (sd.Name.StartsWith("$RECYCLE", StringComparison.OrdinalIgnoreCase) || sd.Name == "System Volume Information") continue;
                            stack.Push(sd.FullName);
                        }
                }
            }
        }

        public static void Log(string from, string to)
        {
            Rotations.Moved(from, to);
            Saved.Pins.Moved(from, to);
            Saved.Favorites.Moved(from, to);
            try
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ReelSort");
                Directory.CreateDirectory(dir);
                File.AppendAllText(Path.Combine(dir, "moves.log"),
                    DateTime.Now.ToString("s") + "\t" + from + "\t" + to + Environment.NewLine, Encoding.UTF8);
            }
            catch { }
        }

        // How often each direct subfolder of baseDir has received a file, according to moves.log.
        public static Dictionary<string, int> FolderUses(string baseDir)
        {
            var uses = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            try
            {
                string log = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ReelSort", "moves.log");
                if (!File.Exists(log)) return uses;
                string want = Path.GetFullPath(baseDir).TrimEnd('\\');
                foreach (string line in File.ReadLines(log, Encoding.UTF8))
                {
                    try
                    {
                        var part = line.Split('\t');
                        if (part.Length < 3) continue;
                        string to = Path.GetDirectoryName(part[2]);
                        if (string.Equals(to, Path.GetDirectoryName(part[1]), StringComparison.OrdinalIgnoreCase)) continue;   // a rename
                        string parent = Path.GetDirectoryName(to);
                        if (parent == null || !string.Equals(parent.TrimEnd('\\'), want, StringComparison.OrdinalIgnoreCase)) continue;
                        string key = Path.GetFileName(to);
                        int n; uses.TryGetValue(key, out n); uses[key] = n + 1;
                    }
                    catch { }
                }
            }
            catch { }
            return uses;
        }

        public static void OpenExternal(string path)
        {
            try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
            catch (Exception ex) { MessageBox.Show(ex.Message); }
        }

        public static void ShowInExplorer(string path)
        {
            try { Process.Start("explorer.exe", "/select,\"" + path + "\""); }
            catch (Exception ex) { MessageBox.Show(ex.Message); }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct ShellOp64
        {
            public IntPtr Window; public uint Func; public string From; public string To; public ushort Flags;
            public int Aborted; public IntPtr NameMappings; public string Title;
        }

        // 32-bit Windows packs the same structure tightly.
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 1)]
        struct ShellOp32
        {
            public IntPtr Window; public uint Func; public string From; public string To; public ushort Flags;
            public int Aborted; public IntPtr NameMappings; public string Title;
        }

        [DllImport("shell32.dll", EntryPoint = "SHFileOperationW", CharSet = CharSet.Unicode)]
        static extern int ShFileOperation64(ref ShellOp64 op);

        [DllImport("shell32.dll", EntryPoint = "SHFileOperationW", CharSet = CharSet.Unicode)]
        static extern int ShFileOperation32(ref ShellOp32 op);

        // Sends one file or folder to the Recycle Bin. If Windows could only delete it permanently, Windows asks first.
        public static void Recycle(string path)
        {
            string full = Path.GetFullPath(path);
            bool folder = Directory.Exists(full);
            if (!folder && !File.Exists(full)) throw new FileNotFoundException("It no longer exists.");
            const uint Delete = 3;
            // silent, no ordinary confirmation, allow undo (recycle), warn before permanent deletion
            const ushort Flags = 0x0004 | 0x0010 | 0x0040 | 0x4000;
            int code; bool aborted;
            if (IntPtr.Size == 8)
            {
                var op = new ShellOp64 { Func = Delete, From = full + "\0", Flags = Flags };
                code = ShFileOperation64(ref op); aborted = op.Aborted != 0;
            }
            else
            {
                var op = new ShellOp32 { Func = Delete, From = full + "\0", Flags = Flags };
                code = ShFileOperation32(ref op); aborted = op.Aborted != 0;
            }
            if (aborted || (code == 0 && (folder ? Directory.Exists(full) : File.Exists(full)))) throw new IOException("Not deleted; it was kept.");
            if (code != 0) throw new IOException("Windows could not recycle it (code 0x" + code.ToString("X") + ").");
        }

        // Line icons on a 16 x 16 grid, drawn in the text colour of whatever holds them.
        static readonly Dictionary<string, string> Icons = new Dictionary<string, string>
        {
            { "open", "M1.5,13 V3.5 H6 L7.5,5 H13 V7 M1.5,13 L3.5,7 H15 L13,13 Z" },
            { "folder", "M1.5,13 V3 H6 L7.5,5 H14.5 V13 Z" },
            { "back", "M14,8 H2.5 M7,3.5 L2.5,8 L7,12.5" },
            { "up", "M8,14 V2.5 M3.5,7 L8,2.5 L12.5,7" },
            { "move", "M1.5,13 V3 H6 L7.5,5 H14.5 V13 Z M5,9 H11 M8.5,6.8 L11,9 L8.5,11.2" },
            { "undo", "M5.5,2.5 L2,6 L5.5,9.5 M2,6 H10 C12.5,6 14,7.8 14,10 C14,12.2 12.5,13.5 10,13.5 H7" },
            { "rename", "M2,14 L3,10.5 L11,2.5 L13.5,5 L5.5,13 Z M9.5,4 L12,6.5" },
            { "selectall", "M2,2 H14 V14 H2 Z M4.8,8 L7.2,10.4 L11.4,5.6" },
            { "trash", "M2,4 H14 M6,4 V2 H10 V4 M3.5,4 L4.5,14.5 H11.5 L12.5,4 M6.5,6.5 V12 M9.5,6.5 V12" },
            { "play", "M4,2.5 L13,8 L4,13.5 Z" },
            { "pause", "M5,3 V13 M11,3 V13" },
            { "rotleft", "M3,3 V7 H7 M3.4,7 C4.2,4.4 6,3 8.5,3 C11.5,3 14,5.3 14,8.3 C14,11.3 11.5,13.5 8.5,13.5 C7,13.5 5.7,13 4.7,12" },
            { "rotright", "M13,3 V7 H9 M12.6,7 C11.8,4.4 10,3 7.5,3 C4.5,3 2,5.3 2,8.3 C2,11.3 4.5,13.5 7.5,13.5 C9,13.5 10.3,13 11.3,12" },
            { "external", "M7,3 H2.5 V13.5 H13 V9 M9.5,2 H14 V6.5 M14,2 L7.5,8.5" },
            { "explorer", "M1.5,13 V3 H6 L7.5,5 H14.5 V13 Z M1.5,7.5 H14.5" },
            { "pin", "M5.5,2 H10.5 M6.5,2 V7 L4,10 H12 L9.5,7 V2 M8,10 V14.5" },
            { "plus", "M8,2.5 V13.5 M2.5,8 H13.5" },
            { "sort", "M2,3.5 H14 M2,8 H10.5 M2,12.5 H7" },
            { "view", "M1,8 C3,4.5 5.5,3 8,3 C10.5,3 13,4.5 15,8 C13,11.5 10.5,13 8,13 C5.5,13 3,11.5 1,8 Z M6,8 A2,2 0 1 0 10,8 A2,2 0 1 0 6,8 Z" },
            { "tools", "M2,4 H14 M2,8 H14 M2,12 H14 M5,2.5 V5.5 M11,6.5 V9.5 M7,10.5 V13.5" },
            { "search", "M2,6.5 A4.5,4.5 0 1 0 11,6.5 A4.5,4.5 0 1 0 2,6.5 Z M10,10 L14,14" },
            { "cancel", "M3.5,3.5 L12.5,12.5 M12.5,3.5 L3.5,12.5" },
            { "ok", "M2.5,8.5 L6.5,12.5 L13.5,4" },
            { "oldest", "M2,8 A6,6 0 1 0 14,8 A6,6 0 1 0 2,8 Z M8,4.5 V8 L5.5,9.5" },
            { "newest", "M8,1.5 L9.8,6.2 L14.5,8 L9.8,9.8 L8,14.5 L6.2,9.8 L1.5,8 L6.2,6.2 Z" },
            { "short", "M2,6 H14 M2,10 H8" },
            { "clear", "M2,2 H14 V14 H2 Z M5.5,5.5 L10.5,10.5 M10.5,5.5 L5.5,10.5" },
        };

        public static FrameworkElement Icon(string name)
        {
            var path = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse(Icons[name]), StrokeThickness = 1.4,
                StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round
            };
            path.SetBinding(System.Windows.Shapes.Shape.StrokeProperty,
                new Binding { Path = new PropertyPath(System.Windows.Documents.TextElement.ForegroundProperty), RelativeSource = RelativeSource.Self });
            var canvas = new Canvas { Width = 16, Height = 16 };
            canvas.Children.Add(path);
            var box = new Viewbox { Child = canvas, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
            // grows with the text size setting
            var size = new Binding { Path = new PropertyPath(System.Windows.Documents.TextElement.FontSizeProperty), RelativeSource = RelativeSource.Self };
            box.SetBinding(FrameworkElement.WidthProperty, size);
            box.SetBinding(FrameworkElement.HeightProperty, size);
            return box;
        }

        // An icon followed by its text. Long text is trimmed with an ellipsis.
        public static FrameworkElement Label(string icon, string text)
        {
            var row = new DockPanel();
            var image = Icon(icon);
            DockPanel.SetDock(image, Dock.Left);
            row.Children.Add(image);
            row.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            return row;
        }

        public static void SetLabel(Button b, string icon, string text)
        {
            b.Content = Label(icon, text);
            System.Windows.Automation.AutomationProperties.SetName(b, text);
        }

        delegate uint CopyProgress(long total, long transferred, long streamSize, long streamTransferred,
            uint stream, uint reason, IntPtr source, IntPtr destination, IntPtr data);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool MoveFileWithProgressW(string from, string to, CopyProgress progress, IntPtr data, uint flags);

        // Like File.Move, but reports bytes copied (when the destination is another drive) and can be cancelled.
        // A cancelled or failed copy leaves the original where it was.
        public static void MoveFile(string from, string to, Action<long> report, Func<bool> cancelled)
        {
            CopyProgress progress = (total, transferred, a, b, c, d, e, f, g) =>
            {
                report(transferred);
                return cancelled() ? 1u : 0u;   // 1 = cancel, and remove the partial copy
            };
            const uint CopyAllowed = 2, WriteThrough = 8;
            bool ok = MoveFileWithProgressW(Path.GetFullPath(from), Path.GetFullPath(to), progress, IntPtr.Zero, CopyAllowed | WriteThrough);
            int error = Marshal.GetLastWin32Error();
            GC.KeepAlive(progress);
            if (!ok)
            {
                if (error == 1235) throw new OperationCanceledException();
                throw new IOException(new Win32Exception(error).Message);
            }
            if (File.Exists(from)) throw new IOException("Copied, but the original could not be removed. Both copies now exist.");
        }

        // The small name shown on each area of a window, so it can be referred to.
        public static Border SectionTag(string name)
        {
            return new Border
            {
                Child = new TextBlock { Text = name.ToUpperInvariant(), FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(30, 64, 175)) },
                Background = new SolidColorBrush(Color.FromRgb(219, 234, 254)), CornerRadius = new CornerRadius(3),
                Padding = new Thickness(5, 1, 5, 1), Margin = new Thickness(2, 2, 6, 2),
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center,
                Visibility = Prefs.SectionNames ? Visibility.Visible : Visibility.Collapsed
            };
        }

        public static Button Btn(string icon, string text, RoutedEventHandler h)
        {
            var b = new Button { Margin = new Thickness(3), Padding = new Thickness(12, 5, 12, 5) };
            SetLabel(b, icon, text);
            b.Click += h;
            return b;
        }

        public static TextBlock Lbl(string text)
        {
            return new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 3, 0) };
        }
    }

    // ------------------------------------------------------------------ small input dialog
    public class PromptWindow : Window
    {
        public string Value;
        TextBox tb;

        public PromptWindow(Window owner, string title, string label, string initial)
        {
            Owner = owner; Title = title; Width = 560; SizeToContent = SizeToContent.Height;
            FontSize = 12 * Prefs.TextScale;
            WindowStartupLocation = WindowStartupLocation.CenterOwner; ResizeMode = ResizeMode.NoResize;
            var sp = new StackPanel { Margin = new Thickness(12) };
            sp.Children.Add(new TextBlock { Text = label });
            tb = new TextBox { Text = initial, Margin = new Thickness(0, 6, 0, 10), Padding = new Thickness(3) };
            sp.Children.Add(tb);
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var ok = U.Btn("ok", "OK", (s, e) => { Value = tb.Text; DialogResult = true; });
            ok.IsDefault = true;
            var cancel = U.Btn("cancel", "Cancel", (s, e) => { DialogResult = false; });
            cancel.IsCancel = true;
            row.Children.Add(ok); row.Children.Add(cancel);
            sp.Children.Add(row);
            Content = sp;
            Loaded += (s, e) =>
            {
                tb.Focus();
                tb.Select(0, Path.GetFileNameWithoutExtension(initial).Length);
            };
        }
    }

    // ------------------------------------------------------------------ main window
    public class MainWindow : Window
    {
        ObservableCollection<FileItem> items = new ObservableCollection<FileItem>();
        ICollectionView view;
        TreeView tree;
        ListView list;
        TextBox pathBox, filterBox, minSizeBox, baseBox;
        ComboBox nameBox;
        MenuItem subChk, mediaOnlyChk;
        CheckBox muteChk;
        TextBlock emptyText, toastText;
        Border toast;
        Button toastUndo;
        readonly List<Border> sectionTags = new List<Border>();
        MenuItem sectionChk;
        StackPanel favoritePanel;
        FrameworkElement favoriteArea;
        MoveProgress moving;
        GridView grid;
        GridViewColumn folderColumn;
        TextBlock statusText, infoText, timeText;
        MediaElement media;
        Image img;
        Slider seek, vol;
        Button playBtn;
        string currentFolder = "";
        string note = "";
        string sortProp = "Name";
        ListSortDirection sortDir = ListSortDirection.Ascending;
        DispatcherTimer debounce, tick;
        Stack<List<MoveRec>> undo = new Stack<List<MoveRec>>();
        bool busy, updatingSeek, suppressTree, isPlaying, hasMedia, mediaEnded;
        System.Windows.Controls.Primitives.UniformGrid quickPanel;
        List<string> quickNames = new List<string>();
        string quickBase = "";
        CancellationTokenSource loadCts;
        Button moveBtn, backBtn, bigRecycleBtn;
        MenuItem folderSizeChk;
        GridViewColumn shareColumn;
        TextBlock summaryText;
        ContentControl adviceHost;
        MenuItem thumbChk;
        Menu mainMenu;
        TextBlock stageHint;
        GridViewColumn nameColumn;
        WrapPanel pinPanel;
        CheckBox infoChk, moveButtonsChk;
        StackPanel moveSection;      // "Move to" label and number buttons
        ScrollViewer infoScroll;     // advice card and file details
        Button rotateLeftBtn, rotateRightBtn;
        FileItem shown;              // the item in the preview
        int shownAngle;
        double appliedScale = 1;     // text scale the column widths are currently sized for
        CancellationTokenSource sizeCts;
        Dictionary<string, long> sizeCache = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        long unlistedBytes;          // files in the folder that "Videos & images only" leaves out
        ColumnDefinition previewColumn;
        RowDefinition lowerRow;      // buttons and file info below the video; Auto until dragged
        Stack<string> history = new Stack<string>();
        List<string> wantSelect;     // paths to select once the next load has finished
        bool warningShown;

        public MainWindow()
        {
            Title = "ReelSort";
            Width = 1450; Height = 880; MinWidth = 1000; MinHeight = 600;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            BuildUI();
            LoadDrives();
            string start = RestoreSettings();
            if (!Directory.Exists(start)) start = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
            if (!Directory.Exists(start)) start = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            Loaded += (s, e) => NavigateTo(start, true);
            Closing += (s, e) =>
            {
                if (busy)
                {
                    e.Cancel = true;
                    MessageBox.Show("Files are still being moved. Wait for that to finish, or press Cancel first.", "ReelSort");
                    return;
                }
                SaveSettings(); StopMedia();
            };
        }

        // ---------------------------------------------------------------- remembered settings
        // Applies the saved choices and returns the folder that was open last time ("" if none).
        string RestoreSettings()
        {
            var d = Settings.Load();
            Width = Settings.Number(d, "width", Width, MinWidth, Math.Max(MinWidth, SystemParameters.WorkArea.Width));
            Height = Settings.Number(d, "height", Height, MinHeight, Math.Max(MinHeight, SystemParameters.WorkArea.Height));
            if (Settings.Text(d, "maximized") == "True") WindowState = WindowState.Maximized;
            previewColumn.Width = new GridLength(Settings.Number(d, "previewWidth", 430, 220, Math.Max(430, SystemParameters.WorkArea.Width - 200)));
            mediaOnlyChk.IsChecked = Settings.Text(d, "mediaOnly") != "False";
            folderSizeChk.IsChecked = Settings.Text(d, "folderSizes") != "False";
            thumbChk.IsChecked = Settings.Text(d, "thumbnails") != "False";
            Thumbs.Enabled = thumbChk.IsChecked;
            muteChk.IsChecked = Settings.Text(d, "muted") != "False";
            media.IsMuted = muteChk.IsChecked == true;
            vol.Value = Settings.Number(d, "volume", 0.6, 0, 1);
            string sort = Settings.Text(d, "sort");
            if (sort == "Name" || sort == "Size" || sort == "Modified") sortProp = sort;
            sortDir = Settings.Text(d, "sortDescending") == "True" ? ListSortDirection.Descending : ListSortDirection.Ascending;
            baseBox.Text = Settings.Text(d, "base");
            Prefs.TextScale = Settings.Number(d, "textScale", 1, 1, 1.5);
            Prefs.RememberRotation = Settings.Text(d, "rememberRotation") != "False";
            Prefs.RotateThumbnails = Settings.Text(d, "rotateThumbnails") != "False";
            ApplyTextSize();
            RefreshNames();
            infoChk.IsChecked = Settings.Text(d, "showInfo") != "False";
            moveButtonsChk.IsChecked = Settings.Text(d, "showMoveButtons") != "False";
            ShowSectionNames(Settings.Text(d, "sectionNames") != "False");
            ApplyPanels();
            double lowerHeight = Settings.Number(d, "lowerHeight", -1, -1, 4000);
            if (lowerHeight >= 0) lowerRow.Height = new GridLength(lowerHeight);

            return Settings.Text(d, "folder");
        }

        void SaveSettings()
        {
            var inv = CultureInfo.InvariantCulture;
            Rect r = WindowState == WindowState.Normal ? new Rect(Left, Top, ActualWidth, ActualHeight) : RestoreBounds;
            var d = new Dictionary<string, string>();
            d["folder"] = currentFolder;
            d["base"] = baseBox.Text.Trim();
            if (!r.IsEmpty) { d["width"] = r.Width.ToString(inv); d["height"] = r.Height.ToString(inv); }
            d["maximized"] = (WindowState == WindowState.Maximized).ToString();
            d["previewWidth"] = previewColumn.ActualWidth.ToString(inv);
            if (lowerRow.Height.IsAbsolute) d["lowerHeight"] = lowerRow.Height.Value.ToString(inv);
            d["mediaOnly"] = mediaOnlyChk.IsChecked.ToString();
            d["folderSizes"] = folderSizeChk.IsChecked.ToString();
            d["thumbnails"] = thumbChk.IsChecked.ToString();
            d["textScale"] = Prefs.TextScale.ToString(inv);
            d["rememberRotation"] = Prefs.RememberRotation.ToString();
            d["rotateThumbnails"] = Prefs.RotateThumbnails.ToString();
            d["showInfo"] = (infoChk.IsChecked == true).ToString();
            d["showMoveButtons"] = (moveButtonsChk.IsChecked == true).ToString();
            d["sectionNames"] = Prefs.SectionNames.ToString();
            d["muted"] = (muteChk.IsChecked == true).ToString();
            d["volume"] = vol.Value.ToString(inv);
            d["sort"] = sortProp;
            d["sortDescending"] = (sortDir == ListSortDirection.Descending).ToString();
            Settings.Save(d);
        }

        // ---------------------------------------------------------------- UI construction
        void BuildUI()
        {
            var dock = new DockPanel();
            Content = dock;
            Background = Theme.Page;

            // status bar (bottom-most)
            statusText = new TextBlock { Margin = new Thickness(10, 4, 10, 4), Foreground = Theme.Muted };
            var statusRow = new DockPanel { Margin = new Thickness(6, 0, 0, 0) };
            var statusTag = AreaTag("Status bar");
            DockPanel.SetDock(statusTag, Dock.Left);
            statusRow.Children.Add(statusTag);
            statusRow.Children.Add(statusText);
            var statusBar = new Border { Child = statusRow, BorderBrush = Theme.Line, BorderThickness = new Thickness(0, 1, 0, 0) };
            DockPanel.SetDock(statusBar, Dock.Bottom);
            dock.Children.Add(statusBar);

            // move bar
            var moveBar = new WrapPanel { Margin = new Thickness(6, 4, 6, 4) };
            moveBar.Children.Add(AreaTag("Move bar"));
            moveBar.Children.Add(U.Lbl("Base folder:"));
            baseBox = new TextBox { Width = 300, VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(2) };
            baseBox.LostFocus += (s, e) => RefreshNames();
            moveBar.Children.Add(baseBox);
            moveBar.Children.Add(U.Btn("folder", "Browse…", (s, e) => { string p = PickFolder(baseBox.Text); if (p != null) { baseBox.Text = p; RefreshNames(); } }));
            moveBar.Children.Add(U.Lbl("Folder name:"));
            nameBox = new ComboBox { IsEditable = true, Width = 220, Margin = new Thickness(2) };
            nameBox.PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter && !nameBox.IsDropDownOpen) { e.Handled = true; if (!e.IsRepeat) DoMove(); }
            };
            moveBar.Children.Add(nameBox);
            moveBtn = U.Btn("move", "Move selected", (s, e) => DoMove());
            moveBtn.MinWidth = 145;
            moveBtn.IsEnabled = false;
            moveBtn.SetResourceReference(FrameworkElement.StyleProperty, "Primary");
            moveBar.Children.Add(moveBtn);
            moveBar.Children.Add(U.Btn("undo", "Undo last move", (s, e) => DoUndo()));
            moveBar.Children.Add(U.Btn("rename", "Rename (F2)", (s, e) => DoRename()));
            moveBar.Children.Add(U.Btn("selectall", "Select all", (s, e) => SelectAllFiles()));
            var moveBorder = new Border { Child = moveBar, BorderBrush = Theme.Line, BorderThickness = new Thickness(0, 1, 0, 0), Background = Brushes.White };
            DockPanel.SetDock(moveBorder, Dock.Bottom);
            dock.Children.Add(moveBorder);

            // result bar, just above the move bar
            var toastRow = new DockPanel { Margin = new Thickness(10, 2, 6, 2) };
            var close = new Button { Content = "✕", Margin = new Thickness(3), Padding = new Thickness(12, 5, 12, 5) };
            close.Click += (s, e) => HideToast();
            close.ToolTip = "Dismiss";
            close.Focusable = false;
            var toastTag = AreaTag("Message bar");
            DockPanel.SetDock(toastTag, Dock.Left);
            toastRow.Children.Add(toastTag);
            DockPanel.SetDock(close, Dock.Right);
            toastRow.Children.Add(close);
            toastUndo = U.Btn("undo", "Undo (Ctrl+Z)", (s, e) => DoUndo());
            toastUndo.Focusable = false;
            DockPanel.SetDock(toastUndo, Dock.Right);
            toastRow.Children.Add(toastUndo);
            toastText = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            toastRow.Children.Add(toastText);
            toast = new Border { Child = toastRow, Background = Theme.Done, BorderBrush = Theme.Line, BorderThickness = new Thickness(0, 1, 0, 0), Visibility = Visibility.Collapsed };
            DockPanel.SetDock(toast, Dock.Bottom);
            dock.Children.Add(toast);

            moving = new MoveProgress();
            DockPanel.SetDock(moving, Dock.Bottom);
            dock.Children.Add(moving);

            // toolbar (top): navigation and filters stay visible, the rest lives in menus
            var bar = new DockPanel { Margin = new Thickness(6) };
            var open = U.Btn("open", "Open folder…", (s, e) => { string p = PickFolder(currentFolder); if (p != null) NavigateTo(p, true); });
            var up = U.Btn("up", "Up", (s, e) => GoUp());
            up.ToolTip = "Up one folder (Backspace)";
            backBtn = U.Btn("back", "Back", (s, e) => GoBack());
            backBtn.ToolTip = "Previous folder (Alt+Left or the mouse Back button)";
            backBtn.IsEnabled = false;
            DockPanel.SetDock(open, Dock.Left);
            DockPanel.SetDock(backBtn, Dock.Left);
            DockPanel.SetDock(up, Dock.Left);
            var barTag = AreaTag("Toolbar");
            DockPanel.SetDock(barTag, Dock.Left);
            bar.Children.Add(barTag);
            bar.Children.Add(open);
            bar.Children.Add(backBtn);
            bar.Children.Add(up);

            subChk = new MenuItem { Header = "Include subfolders", IsCheckable = true };
            subChk.Click += (s, e) => Reload();
            mediaOnlyChk = new MenuItem { Header = "Videos & images only", IsCheckable = true, IsChecked = true };
            mediaOnlyChk.Click += (s, e) => Reload();
            var viewMenu = new MenuItem { Header = U.Label("view", "View ▾"), Padding = new Thickness(10, 5, 10, 5) };
            viewMenu.Items.Add(subChk);
            viewMenu.Items.Add(mediaOnlyChk);
            folderSizeChk = new MenuItem { Header = "Show folder sizes", IsCheckable = true, IsChecked = true };
            folderSizeChk.Click += (s, e) => StartSizing();
            viewMenu.Items.Add(folderSizeChk);
            thumbChk = new MenuItem { Header = "Show thumbnails", IsCheckable = true, IsChecked = true };
            thumbChk.Click += (s, e) => { Thumbs.Enabled = thumbChk.IsChecked; Reload(); };
            viewMenu.Items.Add(thumbChk);
            sectionChk = new MenuItem { Header = "Show section names", IsCheckable = true, IsChecked = true };
            sectionChk.Click += (s, e) => ShowSectionNames(sectionChk.IsChecked);
            viewMenu.Items.Add(sectionChk);
            var toolsMenu = new MenuItem { Header = U.Label("tools", "Tools ▾"), Padding = new Thickness(10, 5, 10, 5) };
            toolsMenu.Items.Add(Mi("Find duplicates…", (s, e) => OpenDuplicates()));
            toolsMenu.Items.Add(Mi("Organize videos by resolution…", (s, e) => OpenReorg(false)));
            toolsMenu.Items.Add(Mi("Bring subfolder files into this folder…", (s, e) => OpenReorg(true)));
            var reload = Mi("Reload", (s, e) => Refresh());
            reload.InputGestureText = "F5";
            toolsMenu.Items.Add(reload);
            var unpinMenu = new MenuItem { Header = "Unpin folder" };
            unpinMenu.Items.Add(new MenuItem());   // placeholder, so it shows as a submenu
            toolsMenu.Items.Add(unpinMenu);
            toolsMenu.SubmenuOpened += (s, e) => { if (e.OriginalSource == toolsMenu) FillUnpinMenu(unpinMenu); };
            toolsMenu.Items.Add(Mi("Preferences…", (s, e) => OpenPreferences()));
            var menu = mainMenu = new Menu { Background = Brushes.Transparent, VerticalAlignment = VerticalAlignment.Center };
            menu.Items.Add(viewMenu);
            menu.Items.Add(toolsMenu);
            DockPanel.SetDock(menu, Dock.Right);
            bar.Children.Add(menu);

            // docked right-to-left, so the min size box is added before its label
            minSizeBox = new TextBox { Width = 60, VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 3, 6, 3) };
            minSizeBox.TextChanged += (s, e) => { if (view != null) { view.Refresh(); UpdateStatus(); } };
            DockPanel.SetDock(minSizeBox, Dock.Right);
            bar.Children.Add(minSizeBox);
            var minLabel = U.Lbl("Min MB:");
            DockPanel.SetDock(minLabel, Dock.Right);
            bar.Children.Add(minLabel);

            filterBox = new TextBox { VerticalContentAlignment = VerticalAlignment.Center };
            var hint = new TextBlock { Text = "Filter files (Ctrl+F)", Foreground = Theme.Muted, IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
            filterBox.TextChanged += (s, e) =>
            {
                hint.Visibility = filterBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                if (view != null) { view.Refresh(); UpdateStatus(); }
            };
            var filterGrid = new Grid { Width = 180, Margin = new Thickness(6, 3, 0, 3) };
            filterGrid.Children.Add(filterBox);
            filterGrid.Children.Add(hint);
            DockPanel.SetDock(filterGrid, Dock.Right);
            bar.Children.Add(filterGrid);

            pathBox = new TextBox { Margin = new Thickness(3), VerticalContentAlignment = VerticalAlignment.Center };
            pathBox.KeyDown += (s, e) => { if (e.Key == Key.Enter) NavigateTo(pathBox.Text.Trim(), true); };
            pathBox.GotKeyboardFocus += (s, e) => pathBox.SelectAll();
            pathBox.PreviewMouseLeftButtonDown += (s, e) =>
            {
                if (!pathBox.IsKeyboardFocusWithin) { pathBox.Focus(); e.Handled = true; }
            };
            bar.Children.Add(pathBox);   // last child fills the remaining width

            var barBorder = new Border { Child = bar, Background = Brushes.White, BorderBrush = Theme.Line, BorderThickness = new Thickness(0, 0, 0, 1) };
            DockPanel.SetDock(barBorder, Dock.Top);
            dock.Children.Add(barBorder);

            // main area
            var main = new Grid { Margin = new Thickness(6) };
            main.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(250), MinWidth = 40 });
            main.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            main.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 120 });
            main.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            previewColumn = new ColumnDefinition { Width = new GridLength(430), MinWidth = 220 };
            main.ColumnDefinitions.Add(previewColumn);
            dock.Children.Add(main);

            tree = new TreeView { BorderBrush = Theme.Line };
            tree.SelectedItemChanged += (s, e) =>
            {
                if (suppressTree) return;
                var n = tree.SelectedItem as TreeViewItem;
                if (n != null) NavigateTo((string)n.Tag, false);
            };
            var side = BuildSideBar();
            Grid.SetColumn(side, 0);
            main.Children.Add(side);
            EnableDropOnTree();

            var sp1 = new GridSplitter { Width = 7, HorizontalAlignment = HorizontalAlignment.Stretch, Background = Theme.Line };
            Grid.SetColumn(sp1, 1);
            main.Children.Add(sp1);

            BuildList();
            var listArea = new Grid();
            listArea.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            listArea.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            var summary = new DockPanel { Margin = new Thickness(0, 0, 0, 3) };
            var largest = U.Btn("sort", "Largest first", (s, e) => { sortProp = "Size"; sortDir = ListSortDirection.Descending; ApplySort(); ScrollToTop(); });
            largest.ToolTip = "Sort folders and files together by size";
            var filesTag = AreaTag("Files");
            DockPanel.SetDock(filesTag, Dock.Left);
            summary.Children.Add(filesTag);
            DockPanel.SetDock(largest, Dock.Right);
            summary.Children.Add(largest);
            summaryText = new TextBlock { FontSize = 14, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 8, 0), TextTrimming = TextTrimming.CharacterEllipsis };
            summary.Children.Add(summaryText);
            listArea.Children.Add(summary);
            Grid.SetRow(list, 1);
            listArea.Children.Add(list);
            emptyText = new TextBlock
            {
                Foreground = Theme.Muted, FontSize = 14, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(20), IsHitTestVisible = false, Visibility = Visibility.Collapsed
            };
            Grid.SetRow(emptyText, 1);
            listArea.Children.Add(emptyText);
            Grid.SetColumn(listArea, 2);
            main.Children.Add(listArea);

            var sp2 = new GridSplitter { Width = 7, HorizontalAlignment = HorizontalAlignment.Stretch, Background = Theme.Line,
                ToolTip = "Drag to resize the preview" };
            // shrinking the window narrows the preview instead of cutting it off
            main.SizeChanged += (s, e) =>
            {
                double most = main.ActualWidth - main.ColumnDefinitions[0].ActualWidth - 14 - 120;
                if (previewColumn.Width.Value > most && most >= 220) previewColumn.Width = new GridLength(most);
            };
            Grid.SetColumn(sp2, 3);
            main.Children.Add(sp2);

            var preview = new DockPanel();
            var previewTag = AreaTag("Preview");
            DockPanel.SetDock(previewTag, Dock.Top);
            preview.Children.Add(previewTag);
            preview.Children.Add(BuildPreview());
            Grid.SetColumn(preview, 4);
            main.Children.Add(preview);

            // timers
            debounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
            debounce.Tick += (s, e) =>
            {
                debounce.Stop();
                if (busy) return;   // opening a preview could lock a file that is being moved
                FileItem one = list.SelectedItems.Count == 1 ? list.SelectedItem as FileItem : null;
                ShowPreview(one);
            };
            tick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            tick.Tick += (s, e) => UpdateSeek();
            tick.Start();

            PreviewKeyDown += OnWindowKey;
            PreviewMouseUp += (s, e) => { if (e.ChangedButton == MouseButton.XButton1) { GoBack(); e.Handled = true; } };
        }

        void BuildList()
        {
            list = new ListView { SelectionMode = SelectionMode.Extended, ItemsSource = items };
            list.BorderBrush = Theme.Line;
            var rowStyle = new Style(typeof(ListViewItem));
            rowStyle.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));
            rowStyle.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(4, 3, 4, 3)));
            rowStyle.Setters.Add(new Setter(FrameworkElement.ToolTipProperty, new Binding { Converter = new TipConverter() }));
            rowStyle.Setters.Add(new Setter(Control.VerticalContentAlignmentProperty, VerticalAlignment.Center));
            rowStyle.Setters.Add(new Setter(System.Windows.Automation.AutomationProperties.NameProperty, new Binding("Name")));
            rowStyle.Setters.Add(new Setter(System.Windows.Automation.AutomationProperties.HelpTextProperty, new Binding { Converter = new HelpConverter() }));
            rowStyle.Setters.Add(new Setter(ToolTipService.ShowDurationProperty, 60000));   // long enough to read
            rowStyle.Setters.Add(new Setter(ToolTipService.InitialShowDelayProperty, 600));
            list.ItemContainerStyle = rowStyle;

            grid = new GridView();
            nameColumn = Col("Name", "Name", "Name", 340);
            nameColumn.DisplayMemberBinding = null;
            nameColumn.CellTemplate = NameTemplate();
            grid.Columns.Add(nameColumn);
            var size = Col("Size", "Size", "SizeText", 90);
            var cell = new FrameworkElementFactory(typeof(TextBlock));
            cell.SetBinding(TextBlock.TextProperty, new Binding("SizeText"));
            cell.SetValue(TextBlock.TextAlignmentProperty, TextAlignment.Right);
            size.DisplayMemberBinding = null;
            size.CellTemplate = new DataTemplate { VisualTree = cell };
            ((GridViewColumnHeader)size.Header).HorizontalContentAlignment = HorizontalAlignment.Right;
            grid.Columns.Add(size);
            shareColumn = new GridViewColumn
            {
                Header = new GridViewColumnHeader { Content = "Share", Tag = "Size", ToolTip = "Bar: compared with the largest item here. Percentage: of the total." },
                CellTemplate = ShareTemplate(),
                Width = 165
            };
            grid.Columns.Add(shareColumn);
            grid.Columns.Add(Col("Modified", "Modified", "ModifiedText", 125));
            folderColumn = Col("Folder", "Folder", "Folder", 220);   // shown only with "Include subfolders"
            list.View = grid;
            list.SizeChanged += (s, e) => { if (e.WidthChanged) FitNameColumn(); };
            list.AddHandler(GridViewColumnHeader.ClickEvent, new RoutedEventHandler(OnHeader));
            list.SelectionChanged += (s, e) =>
            {
                if (warningShown) HideToast();   // a hint such as "select a file first" has been acted on
                UpdateStatus(); debounce.Stop(); debounce.Start();
            };
            list.MouseDoubleClick += (s, e) =>
            {
                var it = list.SelectedItem as FileItem;
                if (it == null) return;
                if (it.IsDir) NavigateTo(it.FullPath, true); else U.OpenExternal(it.FullPath);
            };
            list.KeyDown += (s, e) =>
            {
                if (e.Key == Key.F2) { DoRename(); e.Handled = true; }
                else if (e.Key == Key.Enter)
                {
                    var it = list.SelectedItem as FileItem;
                    if (it != null && !e.IsRepeat)
                    {
                        if (it.IsDir) NavigateTo(it.FullPath, true); else U.OpenExternal(it.FullPath);
                    }
                    e.Handled = true;
                }
            };
            var cm = new ContextMenu();
            cm.Items.Add(Mi("Move to the chosen folder name", (s, e) => DoMove()));
            cm.Items.Add(Mi("Open in default player", (s, e) => { var it = list.SelectedItem as FileItem; if (it != null) U.OpenExternal(it.FullPath); }));
            cm.Items.Add(Mi("Show in Explorer", (s, e) => { var it = list.SelectedItem as FileItem; if (it != null) U.ShowInExplorer(it.FullPath); }));
            cm.Items.Add(Mi("Copy path", (s, e) => { var it = list.SelectedItem as FileItem; if (it != null) Clipboard.SetText(it.FullPath); }));
            cm.Items.Add(Mi("Rename…", (s, e) => DoRename()));
            cm.Items.Add(Mi("Send to Recycle Bin", (s, e) => DoRecycle()));
            var toPinned = new MenuItem { Header = "Move to pinned folder" };
            cm.Items.Insert(1, toPinned);
            var pin = Mi("Pin this folder", (s, e) =>
            {
                var it = list.SelectedItem as FileItem;
                TogglePin(it != null && it.IsDir ? it.FullPath : currentFolder);
            });
            cm.Items.Add(pin);
            var favorite = Mi("Add to Favorites", (s, e) =>
            {
                var it = list.SelectedItem as FileItem;
                ToggleFavorite(it != null && it.IsDir ? it.FullPath : currentFolder);
            });
            cm.Items.Add(favorite);
            cm.Opened += (s, e) =>
            {
                var it = list.SelectedItem as FileItem;
                bool onFolder = it != null && it.IsDir;
                string verb = Saved.Pins.Has(onFolder ? it.FullPath : currentFolder) ? "Unpin " : "Pin ";
                pin.Header = verb + (onFolder ? "this folder" : "the folder being shown");
                bool isFavorite = Saved.Favorites.Has(onFolder ? it.FullPath : currentFolder);
                favorite.Header = (isFavorite ? "Remove " : "Add ") + (onFolder ? "this folder" : "the folder being shown")
                    + (isFavorite ? " from Favorites" : " to Favorites");
                toPinned.Items.Clear();
                var all = Saved.Pins.All();
                foreach (var p in all)
                {
                    string path = p;
                    // a TextBlock, so an underscore in a folder name is shown as typed
                    toPinned.Items.Add(new MenuItem { Header = new TextBlock { Text = PinName(path, all) }, ToolTip = path });
                    ((MenuItem)toPinned.Items[toPinned.Items.Count - 1]).Click += (o, a) => MoveToPin(path);
                }
                toPinned.IsEnabled = all.Count > 0 && SelectedEntries().Count > 0;
            };
            list.ContextMenu = cm;
            EnableDragFromList();
        }

        // ---------------------------------------------------------------- drag files / folders onto a folder
        const string DragKind = "ReelSort.Items";
        Point dragStart;
        FileItem dragItem, selectOnRelease;
        List<FileItem> dragging;
        string dropFolder;
        List<string> dropFavorites;
        TreeViewItem hoverNode;
        Control hoverMark;
        DispatcherTimer hoverTimer;

        static T Above<T>(object source) where T : DependencyObject
        {
            var d = source as DependencyObject;
            while (d != null && !(d is T))
                d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
            return d as T;
        }

        void EnableDragFromList()
        {
            list.PreviewMouseLeftButtonDown += (s, e) =>
            {
                var row = Above<ListViewItem>(e.OriginalSource);
                dragItem = row == null ? null : row.Content as FileItem;
                selectOnRelease = null;
                dragStart = e.GetPosition(list);
                // pressing on one of several selected rows must not drop the others before the drag starts
                if (dragItem != null && e.ClickCount == 1 && Keyboard.Modifiers == ModifierKeys.None && row.IsSelected && list.SelectedItems.Count > 1)
                {
                    row.Focus();
                    selectOnRelease = dragItem;
                    e.Handled = true;
                }
            };
            list.PreviewMouseLeftButtonUp += (s, e) =>
            {
                if (selectOnRelease != null) { list.SelectedItems.Clear(); list.SelectedItem = selectOnRelease; }
                selectOnRelease = null;
                dragItem = null;
            };
            list.PreviewMouseMove += (s, e) =>
            {
                if (dragItem == null || e.LeftButton != MouseButtonState.Pressed || busy) return;
                Vector moved = e.GetPosition(list) - dragStart;
                if (Math.Abs(moved.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(moved.Y) < SystemParameters.MinimumVerticalDragDistance) return;
                var picked = SelectedEntries();
                if (!picked.Contains(dragItem)) picked = new List<FileItem> { dragItem };
                dragItem = null;
                selectOnRelease = null;
                dragging = picked;
                dropFolder = null;
                dropFavorites = null;
                DragDrop.DoDragDrop(list, new DataObject(DragKind, "items"), DragDropEffects.Move);
                dragging = null;
                MarkHover(null);
                // move after the drag has ended, so that any question can be answered normally
                string dest = dropFolder;
                dropFolder = null;
                if (dropFavorites != null) { foreach (var folder in dropFavorites) AddFavorite(folder); dropFavorites = null; return; }
                if (dest == null) return;
                if (!Directory.Exists(dest)) { Notice("Folder not found: " + dest); return; }
                string label = Path.GetFileName(dest.TrimEnd('\\'));
                MoveItems(picked, dest, label.Length == 0 ? dest : label);
            };

            list.AllowDrop = true;   // onto a folder row
            list.DragOver += (s, e) => OnDrag(e, false);
            list.Drop += (s, e) => OnDrag(e, true);
            list.DragLeave += (s, e) => MarkHover(null);
        }

        void EnableDropOnTree()
        {
            tree.AllowDrop = true;
            tree.DragOver += (s, e) => { OnDrag(e, false); ScrollTreeNearEdge(e); };
            tree.Drop += (s, e) => OnDrag(e, true);
            tree.DragLeave += (s, e) => MarkHover(null);
            // resting on a closed folder opens it
            hoverTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(800) };
            hoverTimer.Tick += (s, e) => { hoverTimer.Stop(); if (dragging != null && hoverNode != null) hoverNode.IsExpanded = true; };
        }

        void OnDrag(DragEventArgs e, bool drop)
        {
            e.Handled = true;
            e.Effects = DragDropEffects.None;
            if (dragging == null || !e.Data.GetDataPresent(DragKind)) return;   // only things dragged from this list

            string target = null;
            Control mark = null;
            var node = Above<TreeViewItem>(e.OriginalSource);
            var row = Above<ListViewItem>(e.OriginalSource);
            if (node != null) { target = node.Tag as string; mark = node; }
            else if (row != null)
            {
                var it = row.Content as FileItem;
                if (it != null && it.IsDir && !dragging.Contains(it)) { target = it.FullPath; mark = row; }
            }
            // a favorite takes files like any folder; the rest of the Favorites box adds the dragged folders
            var button = Above<Button>(e.OriginalSource);
            if (node == null && row == null && button != null && button.Tag is string) { target = (string)button.Tag; mark = button; }
            else if (node == null && row == null && IsInside(e.OriginalSource, favoriteArea))
            {
                var folders = dragging.Where(i => i.IsDir).Select(i => i.FullPath).ToList();
                MarkHover(null);
                if (folders.Count == 0) return;
                e.Effects = DragDropEffects.Move;   // nothing moves: the drag only offers this effect
                if (drop) dropFavorites = folders;
                return;
            }
            if (target == null) { MarkHover(null); return; }
            e.Effects = DragDropEffects.Move;
            if (drop) { dropFolder = target; MarkHover(null); }
            else MarkHover(mark);
        }

        static bool IsInside(object source, DependencyObject container)
        {
            var d = source as DependencyObject;
            while (d != null && d != container)
                d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
            return d != null;
        }

        void MarkHover(Control c)
        {
            if (ReferenceEquals(c, hoverMark)) return;
            if (hoverMark != null) { hoverMark.ClearValue(Control.BorderBrushProperty); hoverMark.ClearValue(Control.BorderThicknessProperty); hoverMark.ClearValue(Control.BackgroundProperty); }
            hoverMark = c;
            hoverNode = c as TreeViewItem;
            if (hoverTimer != null) hoverTimer.Stop();
            if (c == null) return;
            c.Background = new SolidColorBrush(Color.FromRgb(219, 234, 254));
            c.BorderBrush = Brushes.RoyalBlue;
            c.BorderThickness = new Thickness(1);
            if (hoverNode != null && hoverTimer != null) hoverTimer.Start();
        }

        void ScrollTreeNearEdge(DragEventArgs e)
        {
            DependencyObject d = tree;
            while (d != null && !(d is ScrollViewer))
                d = VisualTreeHelper.GetChildrenCount(d) > 0 ? VisualTreeHelper.GetChild(d, 0) : null;
            var scroll = d as ScrollViewer;
            if (scroll == null) return;
            double y = e.GetPosition(tree).Y;
            if (y < 28) scroll.LineUp(); else if (y > tree.ActualHeight - 28) scroll.LineDown();
        }

        // [thumbnail, type icon or folder]  file name
        internal static DataTemplate NameTemplate()
        {
            var row = new FrameworkElementFactory(typeof(StackPanel));
            row.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);

            var slot = new FrameworkElementFactory(typeof(Grid));
            slot.SetValue(FrameworkElement.WidthProperty, 64.0);
            slot.SetValue(FrameworkElement.HeightProperty, 44.0);

            var folder = new FrameworkElementFactory(typeof(System.Windows.Shapes.Path));
            folder.SetValue(System.Windows.Shapes.Path.DataProperty, Geometry.Parse("M0,4 L0,32 L44,32 L44,8 L21,8 L17,2 L2,2 Z"));
            folder.SetValue(System.Windows.Shapes.Shape.FillProperty, Theme.FolderBar);
            folder.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            folder.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            folder.SetBinding(UIElement.VisibilityProperty, new Binding("FolderVisibility"));
            slot.AppendChild(folder);

            var icon = new FrameworkElementFactory(typeof(Border));
            icon.SetValue(Border.CornerRadiusProperty, new CornerRadius(5));
            icon.SetValue(FrameworkElement.MarginProperty, new Thickness(8, 0, 8, 0));
            icon.SetBinding(Border.BackgroundProperty, new Binding("TypeColour"));
            icon.SetBinding(UIElement.VisibilityProperty, new Binding("IconVisibility"));
            var stack = new FrameworkElementFactory(typeof(StackPanel));
            stack.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            stack.AppendChild(SmallText("Glyph", 15));
            stack.AppendChild(SmallText("TypeLabel", 10.5));
            icon.AppendChild(stack);
            slot.AppendChild(icon);

            var frame = new FrameworkElementFactory(typeof(Border));
            frame.SetValue(Border.BackgroundProperty, Brushes.Black);
            frame.SetBinding(UIElement.VisibilityProperty, new Binding("ThumbVisibility"));
            var picture = new FrameworkElementFactory(typeof(Image));
            picture.SetValue(Image.StretchProperty, Stretch.Uniform);
            picture.SetBinding(Image.SourceProperty, new Binding("Thumb"));
            picture.SetBinding(FrameworkElement.LayoutTransformProperty, new Binding("ThumbTransform"));
            frame.AppendChild(picture);
            slot.AppendChild(frame);

            var tag = new FrameworkElementFactory(typeof(Border));
            tag.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Right);
            tag.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Bottom);
            tag.SetValue(Border.PaddingProperty, new Thickness(3, 0, 3, 1));
            tag.SetBinding(Border.BackgroundProperty, new Binding("TypeColour"));
            tag.SetBinding(UIElement.VisibilityProperty, new Binding("ThumbVisibility"));
            tag.AppendChild(SmallText("TypeLabel", 9.5));
            slot.AppendChild(tag);
            row.AppendChild(slot);

            var name = new FrameworkElementFactory(typeof(TextBlock));
            name.SetBinding(TextBlock.TextProperty, new Binding("Name"));
            name.SetValue(FrameworkElement.MarginProperty, new Thickness(8, 0, 0, 0));
            name.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            row.AppendChild(name);
            return new DataTemplate { VisualTree = row };
        }

        static FrameworkElementFactory SmallText(string property, double size)
        {
            var t = new FrameworkElementFactory(typeof(TextBlock));
            t.SetBinding(TextBlock.TextProperty, new Binding(property));
            t.SetValue(TextBlock.FontSizeProperty, size);
            t.SetValue(TextBlock.FontWeightProperty, FontWeights.Bold);
            t.SetValue(TextBlock.ForegroundProperty, Brushes.White);
            t.SetValue(TextBlock.TextAlignmentProperty, TextAlignment.Center);
            return t;
        }

        static DataTemplate ShareTemplate()
        {
            var row = new FrameworkElementFactory(typeof(StackPanel));
            row.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
            var track = new FrameworkElementFactory(typeof(Border));
            track.SetValue(FrameworkElement.WidthProperty, FileItem.BarMax);
            track.SetValue(FrameworkElement.HeightProperty, 10.0);
            track.SetValue(Border.BackgroundProperty, Theme.BarTrack);
            track.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            var fill = new FrameworkElementFactory(typeof(Border));
            fill.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Left);
            fill.SetBinding(FrameworkElement.WidthProperty, new Binding("BarWidth"));
            fill.SetBinding(Border.BackgroundProperty, new Binding("BarBrush"));
            track.AppendChild(fill);
            row.AppendChild(track);
            var text = new FrameworkElementFactory(typeof(TextBlock));
            text.SetBinding(TextBlock.TextProperty, new Binding("ShareText"));
            text.SetValue(FrameworkElement.MarginProperty, new Thickness(6, 0, 0, 0));
            row.AppendChild(text);
            return new DataTemplate { VisualTree = row };
        }

        Button DangerButton()
        {
            var b = U.Btn("trash", "Recycle (Del)", (s, e) => DoRecycle());
            b.SetResourceReference(FrameworkElement.StyleProperty, "Danger");
            b.IsEnabled = false;
            b.Focusable = false;
            return b;
        }

        static MenuItem Mi(string text, RoutedEventHandler h)
        {
            var m = new MenuItem { Header = text };
            m.Click += h;
            return m;
        }

        static GridViewColumn Col(string title, string sortKey, string bind, double width)
        {
            return new GridViewColumn
            {
                Header = new GridViewColumnHeader { Content = title, Tag = sortKey },
                DisplayMemberBinding = new Binding(bind),
                Width = width
            };
        }

        Grid BuildPreview()
        {
            var g = new Grid { Margin = new Thickness(2, 0, 0, 0) };
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star), MinHeight = 150 });
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            lowerRow = new RowDefinition { Height = GridLength.Auto };
            g.RowDefinitions.Add(lowerRow);

            var videoArea = new Grid();
            videoArea.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            videoArea.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            videoArea.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.Children.Add(videoArea);

            var stage = new Grid { Background = Brushes.Black };
            media = new MediaElement
            {
                LoadedBehavior = MediaState.Manual,
                UnloadedBehavior = MediaState.Manual,
                ScrubbingEnabled = true,
                Stretch = Stretch.Uniform,
                IsMuted = true,
                Volume = 0.6,
                Visibility = Visibility.Collapsed
            };
            media.MediaOpened += OnMediaOpened;
            media.MediaFailed += (s, e) =>
            {
                hasMedia = false; isPlaying = false; U.SetLabel(playBtn, "play", "Play");
                media.Visibility = Visibility.Collapsed;
                infoText.Text += "\n\nCannot preview this file here (" + e.ErrorException.Message + "). Try \"Open in player\".";
                if (infoChk.IsChecked != true) Notice("Cannot preview this file here. Try \"Open in player\".");
            };
            media.MediaEnded += (s, e) => { media.Pause(); mediaEnded = true; isPlaying = false; U.SetLabel(playBtn, "play", "Play"); };
            img = new Image { Stretch = Stretch.Uniform, Visibility = Visibility.Collapsed };
            stage.Children.Add(media);
            stage.Children.Add(img);
            stageHint = new TextBlock { Text = "Select a video or picture to preview it", Foreground = Brushes.LightGray,
                TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(16),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            stage.Children.Add(stageHint);
            Grid.SetRow(stage, 0);
            videoArea.Children.Add(stage);

            var seekRow = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
            timeText = new TextBlock { Text = "0:00 / 0:00", Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(timeText, Dock.Right);
            seekRow.Children.Add(timeText);
            seek = new Slider { Minimum = 0, Maximum = 1, IsMoveToPointEnabled = true };
            seek.ValueChanged += (s, e) =>
            {
                if (updatingSeek || !hasMedia) return;
                mediaEnded = false;
                try { media.Position = TimeSpan.FromSeconds(seek.Value); } catch { }
            };
            seekRow.Children.Add(seek);
            Grid.SetRow(seekRow, 1);
            videoArea.Children.Add(seekRow);

            var ctl = new WrapPanel { Margin = new Thickness(0, 2, 0, 2) };
            ctl.Children.Add(AreaTag("Playback"));
            playBtn = U.Btn("play", "Play", (s, e) => TogglePlay());
            ctl.Children.Add(playBtn);
            rotateLeftBtn = U.Btn("rotleft", "Rotate", (s, e) => Rotate(-90));
            rotateLeftBtn.ToolTip = "Rotate left (Shift+R)";
            rotateRightBtn = U.Btn("rotright", "Rotate", (s, e) => Rotate(90));
            rotateRightBtn.ToolTip = "Rotate right (R)";
            foreach (var b in new[] { rotateLeftBtn, rotateRightBtn })
            {
                b.Focusable = false;
                b.IsEnabled = false;
                ctl.Children.Add(b);
            }
            muteChk = new CheckBox { Content = "Mute", IsChecked = true, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 6, 0) };
            muteChk.Click += (s, e) => media.IsMuted = muteChk.IsChecked == true;
            ctl.Children.Add(muteChk);
            vol = new Slider { Minimum = 0, Maximum = 1, Value = 0.6, Width = 80, IsMoveToPointEnabled = true, VerticalAlignment = VerticalAlignment.Center };
            vol.ValueChanged += (s, e) => { if (media != null) media.Volume = vol.Value; };
            ctl.Children.Add(vol);
            ctl.Children.Add(U.Btn("external", "Open in player", (s, e) => { var it = list.SelectedItem as FileItem; if (it != null && !it.IsDir) U.OpenExternal(it.FullPath); }));
            ctl.Children.Add(U.Btn("explorer", "Show in Explorer", (s, e) => { var it = list.SelectedItem as FileItem; if (it != null) U.ShowInExplorer(it.FullPath); }));
            infoChk = PanelToggle("File info", "Show or hide the file details (I)");
            moveButtonsChk = PanelToggle("Move buttons", "Show or hide the 'Move to' buttons (M). Keys 1-9 still move.");
            var toggles = new StackPanel { Orientation = Orientation.Horizontal };   // wraps as one unit
            toggles.Children.Add(infoChk);
            toggles.Children.Add(moveButtonsChk);
            ctl.Children.Add(toggles);
            Grid.SetRow(ctl, 2);
            videoArea.Children.Add(ctl);

            var quick = new StackPanel { Margin = new Thickness(0, 4, 0, 2) };
            quick.Children.Add(AreaTag("Quick actions"));
            bigRecycleBtn = DangerButton();
            bigRecycleBtn.FontSize = 15;
            bigRecycleBtn.Padding = new Thickness(12, 9, 12, 9);
            bigRecycleBtn.Margin = new Thickness(3, 2, 3, 8);
            quick.Children.Add(bigRecycleBtn);
            moveSection = new StackPanel();
            quick.Children.Add(moveSection);
            var pinHead = new DockPanel { Margin = new Thickness(4, 0, 0, 2) };
            var addPin = U.Btn("plus", "Pin folder…", (s, e) => { string p = PickFolder(currentFolder); if (p != null) PinFolder(p); });
            addPin.Focusable = false;
            addPin.Padding = new Thickness(8, 2, 8, 2);
            DockPanel.SetDock(addPin, Dock.Right);
            pinHead.Children.Add(addPin);
            pinHead.Children.Add(new TextBlock { Text = "Pinned folders (Ctrl+1-9):", FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center });
            moveSection.Children.Add(pinHead);
            pinPanel = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
            moveSection.Children.Add(pinPanel);
            RefreshPins();
            moveSection.Children.Add(new TextBlock { Text = "Move to (keys 1-9):", FontWeight = FontWeights.Bold, Margin = new Thickness(4, 0, 4, 2) });
            quickPanel = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3 };
            moveSection.Children.Add(quickPanel);
            var lower = new StackPanel();
            lower.Children.Add(quick);

            infoText = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4), FontSize = 13 };
            adviceHost = new ContentControl { Margin = new Thickness(4, 4, 4, 2), Focusable = false };
            var info = new StackPanel();
            info.Children.Add(AreaTag("File info"));
            info.Children.Add(adviceHost);
            info.Children.Add(infoText);
            var sv = infoScroll = new ScrollViewer { Content = info, MaxHeight = 260, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            lower.Children.Add(sv);

            var divider = new GridSplitter
            {
                Height = 8, HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Center,
                ResizeDirection = GridResizeDirection.Rows, ResizeBehavior = GridResizeBehavior.PreviousAndNext,
                Background = Theme.Line, Cursor = Cursors.SizeNS,
                ToolTip = "Drag to resize the video. Double-click to reset."
            };
            divider.MouseDoubleClick += (s, e) => lowerRow.Height = GridLength.Auto;
            Grid.SetRow(divider, 1);
            g.Children.Add(divider);
            var lowerScroll = new ScrollViewer { Content = lower, Focusable = false, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            Grid.SetRow(lowerScroll, 2);
            g.Children.Add(lowerScroll);
            // a smaller window must not push the video out of sight
            g.SizeChanged += (s, e) =>
            {
                double most = Math.Max(0, g.ActualHeight - 160);
                if (lowerRow.Height.IsAbsolute && lowerRow.Height.Value > most) lowerRow.Height = new GridLength(most);
            };
            return g;
        }

        // ---------------------------------------------------------------- tree / navigation
        string PickFolder(string start)
        {
            using (var dlg = new System.Windows.Forms.FolderBrowserDialog())
            {
                if (!string.IsNullOrEmpty(start) && Directory.Exists(start)) dlg.SelectedPath = start;
                if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK) return dlg.SelectedPath;
            }
            return null;
        }

        void LoadDrives()
        {
            tree.Items.Clear();
            foreach (var d in DriveInfo.GetDrives())
            {
                try
                {
                    if (!d.IsReady) continue;
                    string label = d.Name.TrimEnd('\\') + "  " + d.VolumeLabel;
                    tree.Items.Add(MakeNode(d.Name, label));
                }
                catch { }
            }
        }

        TreeViewItem MakeNode(string path, string header)
        {
            var n = new TreeViewItem { Header = header, Tag = path };
            var cm = new ContextMenu();
            var pin = Mi("Pin this folder", (s, e) => TogglePin(path));
            cm.Items.Add(pin);
            var fav = Mi("Add to Favorites", (s, e) => ToggleFavorite(path));
            cm.Items.Add(fav);
            cm.Items.Add(Mi("Organize videos by resolution…", (s, e) => { NavigateTo(path, true); if (currentFolder == path) OpenReorg(false); }));
            cm.Items.Add(Mi("Bring subfolder files up into this folder…", (s, e) => { NavigateTo(path, true); if (currentFolder == path) OpenReorg(true); }));
            cm.Opened += (s, e) =>
            {
                cm.FontSize = 12 * Prefs.TextScale;
                fav.Header = Saved.Favorites.Has(path) ? "Remove from Favorites" : "Add to Favorites";
                pin.Header = Saved.Pins.Has(path) ? "Unpin this folder" : "Pin this folder";
            };
            n.ContextMenu = cm;
            n.Items.Add("...");
            n.Expanded += (s, e) => { if (e.OriginalSource == n) Populate(n); };
            return n;
        }

        void Populate(TreeViewItem n)
        {
            if (n.Items.Count == 1 && n.Items[0] is string)
            {
                n.Items.Clear();
                try
                {
                    var dirs = new DirectoryInfo((string)n.Tag).GetDirectories().OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase);
                    foreach (var d in dirs)
                    {
                        if ((d.Attributes & FileAttributes.System) != 0) continue;
                        n.Items.Add(MakeNode(d.FullName, d.Name));
                    }
                }
                catch { }
            }
        }

        void SelectInTree(string path)
        {
            try
            {
                string full = Path.GetFullPath(path).TrimEnd('\\');
                var parts = full.Split('\\');
                TreeViewItem cur = null;
                ItemCollection its = tree.Items;
                string acc = "";
                for (int i = 0; i < parts.Length; i++)
                {
                    acc = i == 0 ? parts[0] + "\\" : Path.Combine(acc, parts[i]);
                    TreeViewItem found = null;
                    foreach (object o in its)
                    {
                        var t = o as TreeViewItem;
                        if (t != null && string.Equals(((string)t.Tag).TrimEnd('\\'), acc.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) { found = t; break; }
                    }
                    if (found == null) return;
                    cur = found;
                    if (i < parts.Length - 1) { Populate(cur); cur.IsExpanded = true; its = cur.Items; }
                }
                if (cur != null)
                {
                    suppressTree = true;
                    cur.IsSelected = true;
                    suppressTree = false;
                    cur.BringIntoView();
                }
            }
            catch { suppressTree = false; }
        }

        // Bring already-loaded branches along "path" up to date with the disk (new or renamed folders).
        public void SyncTree(string path)
        {
            try
            {
                var parts = Path.GetFullPath(path).TrimEnd('\\').Split('\\');
                ItemCollection its = tree.Items;
                string acc = "";
                for (int i = 0; i < parts.Length; i++)
                {
                    acc = i == 0 ? parts[0] + "\\" : Path.Combine(acc, parts[i]);
                    TreeViewItem node = its.OfType<TreeViewItem>().FirstOrDefault(t =>
                        string.Equals(((string)t.Tag).TrimEnd('\\'), acc.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase));
                    if (node == null) return;
                    if (node.Items.Count == 1 && node.Items[0] is string) return;   // not loaded yet
                    SyncNode(node);
                    its = node.Items;
                }
            }
            catch { }
        }

        void SyncNode(TreeViewItem n)
        {
            var dirs = new DirectoryInfo((string)n.Tag).GetDirectories()
                .Where(d => (d.Attributes & FileAttributes.System) == 0)
                .OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase).ToList();
            var onDisk = new HashSet<string>(dirs.Select(d => d.FullName), StringComparer.OrdinalIgnoreCase);
            suppressTree = true;
            try
            {
                foreach (var old in n.Items.OfType<TreeViewItem>().ToList())
                    if (!onDisk.Contains((string)old.Tag)) n.Items.Remove(old);
                for (int i = 0; i < dirs.Count; i++)
                {
                    var cur = i < n.Items.Count ? n.Items[i] as TreeViewItem : null;
                    if (cur == null || !string.Equals((string)cur.Tag, dirs[i].FullName, StringComparison.OrdinalIgnoreCase))
                        n.Items.Insert(i, MakeNode(dirs[i].FullName, dirs[i].Name));
                }
            }
            finally { suppressTree = false; }
        }

        void NavigateTo(string path, bool syncTree, bool remember = true)
        {
            if (string.IsNullOrEmpty(path) || !Directory.Exists(path)) { Notice("Folder not found: " + path); return; }
            bool moved = !string.Equals(path, currentFolder, StringComparison.OrdinalIgnoreCase);
            if (remember && moved && currentFolder.Length > 0) history.Push(currentFolder);
            backBtn.IsEnabled = history.Count > 0;
            // going to a parent folder: highlight the folder we have just come out of
            string child = ChildToward(path, currentFolder);
            wantSelect = child == null ? null : new List<string> { child };
            currentFolder = path;
            pathBox.Text = path;
            if (string.IsNullOrEmpty(baseBox.Text)) { baseBox.Text = path; RefreshNames(); }
            if (syncTree) SelectInTree(path);
            note = "";
            Reload();
        }

        // The direct child of "parent" that is, or contains, "deeper"; null if "deeper" is not below it.
        static string ChildToward(string parent, string deeper)
        {
            string d = deeper;
            while (!string.IsNullOrEmpty(d))
            {
                string p = Path.GetDirectoryName(d);
                if (p != null && string.Equals(p.TrimEnd('\\'), parent.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return d;
                d = p;
            }
            return null;
        }

        void GoBack()
        {
            while (history.Count > 0)
            {
                string p = history.Pop();
                if (Directory.Exists(p)) { NavigateTo(p, true, false); break; }
            }
            backBtn.IsEnabled = history.Count > 0;
        }

        void RefreshNames()
        {
            string keep = nameBox.Text;
            nameBox.Items.Clear();
            try
            {
                if (Directory.Exists(baseBox.Text))
                    foreach (var d in new DirectoryInfo(baseBox.Text).GetDirectories().OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase))
                        nameBox.Items.Add(d.Name);
            }
            catch { }
            nameBox.Text = keep;
            RefreshQuick();
        }

        // Quick-move slots: most-used folders first. The order stays fixed while the base folder is
        // unchanged, so a number key does not change meaning in the middle of a session.
        void RefreshQuick()
        {
            string baseDir = baseBox.Text.Trim();
            if (!string.Equals(baseDir, quickBase, StringComparison.OrdinalIgnoreCase)) { quickNames.Clear(); quickBase = baseDir; }
            var existing = new List<string>();
            try
            {
                if (Directory.Exists(baseDir))
                    existing = new DirectoryInfo(baseDir).GetDirectories()
                        .Where(d => (d.Attributes & (FileAttributes.System | FileAttributes.Hidden)) == 0)
                        .Select(d => d.Name)
                        .Where(x => !string.Equals(x, "_Duplicates", StringComparison.OrdinalIgnoreCase))
                        .ToList();
            }
            catch { }
            quickNames.RemoveAll(x => !existing.Contains(x, StringComparer.OrdinalIgnoreCase));
            if (quickNames.Count < 9)
            {
                var uses = U.FolderUses(baseDir);
                quickNames.AddRange(existing
                    .Where(x => !quickNames.Contains(x, StringComparer.OrdinalIgnoreCase))
                    .OrderByDescending(x => uses.ContainsKey(x) ? uses[x] : 0)
                    .ThenBy(x => x, StringComparer.OrdinalIgnoreCase)
                    .Take(9 - quickNames.Count)
                    .ToList());
            }

            quickPanel.Children.Clear();
            for (int i = 0; i < quickNames.Count; i++)
            {
                string folder = quickNames[i];
                var b = U.Btn("folder", "", (s, e) => MoveTo(folder));
                U.SetLabel(b, "folder", (i + 1) + "  " + folder);
                b.ToolTip = Path.Combine(baseDir, folder);
                b.Focusable = false;   // keep keyboard focus in the file list
                quickPanel.Children.Add(b);
            }
            if (quickNames.Count == 0)
                quickPanel.Children.Add(new TextBlock { Text = "No folders yet.", Margin = new Thickness(4) });
            quickPanel.IsEnabled = SelectedEntries().Count > 0;
        }

        // ---------------------------------------------------------------- loading / sorting / status
        public async void Reload()
        {
            if (string.IsNullOrEmpty(currentFolder)) return;
            if (loadCts != null) loadCts.Cancel();
            var cts = new CancellationTokenSource();
            loadCts = cts;
            var ct = cts.Token;
            string folder = currentFolder;
            bool rec = subChk.IsChecked == true;
            bool mediaOnly = mediaOnlyChk.IsChecked == true;
            if (sizeCts != null) sizeCts.Cancel();
            summaryText.Text = "";
            long skipped = 0;
            statusText.Text = "Loading…";
            emptyText.Visibility = Visibility.Collapsed;
            List<FileItem> result;
            try
            {
                result = await Task.Run(() =>
                {
                    var l = new List<FileItem>();
                    if (!rec)
                    {
                        try
                        {
                            foreach (var d in new DirectoryInfo(folder).GetDirectories())
                            {
                                if (d.Name.StartsWith("$RECYCLE", StringComparison.OrdinalIgnoreCase) || d.Name == "System Volume Information") continue;
                                l.Add(new FileItem { Name = d.Name, FullPath = d.FullName, IsDir = true, Modified = d.LastWriteTime, Ext = "" });
                            }
                        }
                        catch { }
                    }
                    foreach (var f in U.EnumFiles(folder, rec, ct))
                    {
                        long len = 0; try { len = f.Length; } catch { }
                        if (mediaOnly && !U.IsMedia(f.Extension)) { skipped += len; continue; }
                        l.Add(new FileItem { Name = f.Name, FullPath = f.FullName, Size = len, Modified = f.LastWriteTime, Ext = f.Extension });
                    }
                    return l;
                }, ct);
            }
            catch (OperationCanceledException) { return; }
            catch (Exception ex) { statusText.Text = ex.Message; return; }
            if (ct.IsCancellationRequested) return;

            var reselect = wantSelect ?? list.SelectedItems.Cast<FileItem>().Select(i => i.FullPath).ToList();
            wantSelect = null;
            StopMedia();
            Thumbs.Clear();
            items = new ObservableCollection<FileItem>(result);
            list.ItemsSource = items;
            view = CollectionViewSource.GetDefaultView(items);
            view.Filter = Pass;
            unlistedBytes = skipped;
            ShowFolderColumn(rec);
            FitNameColumn();
            ApplySort();
            UpdateStatus();
            ShowPreview(null);
            Reselect(reselect);
            if (list.SelectedItems.Count == 0) ScrollToTop();
            StartSizing();
        }

        // Reload from disk, counting folder sizes afresh.
        void Refresh()
        {
            sizeCache.Clear();
            Reload();
        }

        // ---------------------------------------------------------------- folder sizes
        // Counts the listed folders one at a time in the background. Results are cached until F5.
        async void StartSizing()
        {
            if (sizeCts != null) sizeCts.Cancel();
            var cts = new CancellationTokenSource();
            sizeCts = cts;
            var ct = cts.Token;
            bool on = folderSizeChk.IsChecked;
            var todo = new List<FileItem>();
            foreach (var d in items.Where(i => i.IsDir))
            {
                long cached = 0;
                bool known = on && sizeCache.TryGetValue(d.FullPath, out cached);
                d.SetFolderSize(known ? cached : 0, known, on && !known);
                if (on && !known) todo.Add(d);
            }
            int left = todo.Count;
            UpdateShares(left);
            foreach (var d in todo)
            {
                string path = d.FullPath;
                long bytes;
                try { bytes = await Task.Run(() => TreeSize(path, ct), ct); }
                catch (OperationCanceledException) { return; }
                if (ct.IsCancellationRequested) return;
                sizeCache[path] = bytes;
                d.SetFolderSize(bytes, true, false);
                UpdateShares(--left);
            }
            if (sortProp != "Size") return;
            Resort();
            if (list.SelectedItem == null) ScrollToTop(); else list.ScrollIntoView(list.SelectedItem);
        }

        void FitNameColumn()
        {
            if (list.ActualWidth <= 0) return;
            double others = grid.Columns.Where(c => c != nameColumn).Sum(c => c.Width);
            nameColumn.Width = Math.Max(340 * Prefs.TextScale, list.ActualWidth - others - 35);
        }

        void ScrollToTop()
        {
            if (list.Items.Count == 0) return;
            list.UpdateLayout();
            list.ScrollIntoView(list.Items[0]);
        }

        static long TreeSize(string path, CancellationToken ct)
        {
            long total = 0;
            try
            {
                if (U.IsLink(new DirectoryInfo(path))) return 0;   // counted where it really lives
                foreach (var f in U.EnumFiles(path, true, ct))
                {
                    ct.ThrowIfCancellationRequested();
                    try { total += f.Length; } catch { }
                }
            }
            catch (OperationCanceledException) { throw; }
            catch { }
            return total;
        }

        void UpdateShares(int foldersLeft)
        {
            long listed = items.Sum(i => i.Size);
            long total = listed + unlistedBytes;
            long largest = items.Count == 0 ? 0 : items.Max(i => i.Size);
            foreach (var it in items) it.SetShare(largest, total);

            bool foldersLeftOut = folderSizeChk.IsChecked == false && items.Any(i => i.IsDir);
            string s = (subChk.IsChecked ? "Listed, with subfolders: " : foldersLeftOut ? "Files here: " : "This folder: ") + U.Size(total);
            if (foldersLeft > 0) s += " so far (counting " + foldersLeft + " folder(s)…)";
            if (unlistedBytes > 0) s += "   ·   " + U.Size(unlistedBytes) + " in files not listed";
            summaryText.Text = s;
            summaryText.ToolTip = s;
        }

        // Sort again after sizes have changed, without losing the keyboard's place in the list.
        void Resort()
        {
            if (view == null) return;
            bool hadFocus = list.IsKeyboardFocusWithin;
            var current = list.SelectedItem as FileItem;
            view.Refresh();
            if (hadFocus && current != null && items.Contains(current)) FocusRow(current);
        }

        // Forget the cached size of "path", of every folder above it and of everything inside it.
        void ForgetSizes(string path)
        {
            string p = path.TrimEnd('\\') + "\\";
            foreach (var key in sizeCache.Keys.ToList())
            {
                string k = key.TrimEnd('\\') + "\\";
                if (p.StartsWith(k, StringComparison.OrdinalIgnoreCase) || k.StartsWith(p, StringComparison.OrdinalIgnoreCase)) sizeCache.Remove(key);
            }
        }

        void Reselect(List<string> paths)
        {
            if (paths.Count == 0) return;
            var wanted = new HashSet<string>(paths, StringComparer.OrdinalIgnoreCase);
            var hits = view.Cast<FileItem>().Where(i => wanted.Contains(i.FullPath)).ToList();
            if (hits.Count == 0) return;
            foreach (var it in hits) list.SelectedItems.Add(it);
            if (!(Keyboard.FocusedElement is TextBox)) FocusRow(hits[0]);
            else list.ScrollIntoView(hits[0]);
        }

        void FocusRow(FileItem it)
        {
            list.ScrollIntoView(it);
            list.UpdateLayout();
            var row = list.ItemContainerGenerator.ContainerFromItem(it) as ListViewItem;
            if (row != null) row.Focus();
        }

        bool Pass(object o)
        {
            var f = o as FileItem;
            if (f == null || f.IsDir) return true;
            string t = filterBox.Text.Trim();
            if (t.Length > 0 && f.Name.IndexOf(t, StringComparison.OrdinalIgnoreCase) < 0) return false;
            double mb;
            if (double.TryParse(minSizeBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out mb) && mb > 0 && f.Size < mb * 1048576) return false;
            return true;
        }

        void OnHeader(object s, RoutedEventArgs e)
        {
            var h = e.OriginalSource as GridViewColumnHeader;
            if (h == null || h.Tag == null || h.Role == GridViewColumnHeaderRole.Padding) return;
            string p = (string)h.Tag;
            if (p == sortProp) sortDir = sortDir == ListSortDirection.Ascending ? ListSortDirection.Descending : ListSortDirection.Ascending;
            else { sortProp = p; sortDir = p == "Size" ? ListSortDirection.Descending : ListSortDirection.Ascending; }
            ApplySort();
        }

        void ShowFolderColumn(bool show)
        {
            if (show && !grid.Columns.Contains(folderColumn)) grid.Columns.Add(folderColumn);
            if (!show)
            {
                grid.Columns.Remove(folderColumn);
                if (sortProp == "Folder") { sortProp = "Name"; sortDir = ListSortDirection.Ascending; }
            }
        }

        void ApplySort()
        {
            foreach (var c in grid.Columns)
            {
                var h = (GridViewColumnHeader)c.Header;
                if (c == shareColumn) continue;
                string key = (string)h.Tag;
                h.Content = key != sortProp ? key : key + (sortDir == ListSortDirection.Ascending ? "  ▲" : "  ▼");
            }
            if (view == null) return;
            view.SortDescriptions.Clear();
            // by size, folders and files are ranked together; otherwise folders stay on top
            if (sortProp != "Size") view.SortDescriptions.Add(new SortDescription("IsDir", ListSortDirection.Descending));
            view.SortDescriptions.Add(new SortDescription(sortProp, sortDir));
        }

        void UpdateEmptyState()
        {
            if (view == null || !view.IsEmpty) { emptyText.Visibility = Visibility.Collapsed; return; }
            if (items.Count > 0) emptyText.Text = "No files match your filter.\nClear the Filter or Min MB box to see them.";
            else if (mediaOnlyChk.IsChecked) emptyText.Text = "No videos or images here.\nTurn off View > Videos & images only to see other files.";
            else emptyText.Text = "This folder is empty.";
            emptyText.Visibility = Visibility.Visible;
        }

        // A non-blocking hint in the result bar, in place of a pop-up that has to be clicked away.
        void Notice(string text)
        {
            ShowToast(text, false);
            toast.Background = Theme.Warn;
            warningShown = true;
        }

        void HideToast()
        {
            toast.Visibility = Visibility.Collapsed;
            warningShown = false;
        }

        // The move controls say what they will act on, and grey out when there is nothing to move.
        void UpdateActions()
        {
            var picked = SelectedEntries();
            int n = picked.Count;
            string what = n == 0 ? "" : Describe(picked);
            // folder sizes may still be counting, so a total is shown for files only
            if (n > 0 && picked.All(i => !i.IsDir)) what += " · " + U.Size(picked.Sum(i => i.Size));
            U.SetLabel(bigRecycleBtn, "trash", n == 0 ? "Recycle (Del)" : "Recycle " + what + " (Del)");
            bigRecycleBtn.IsEnabled = n > 0;
            U.SetLabel(moveBtn, "move", n == 0 ? "Move selected" : "Move " + Describe(picked));
            moveBtn.IsEnabled = n > 0;
            quickPanel.IsEnabled = n > 0;
        }

        void ShowToast(string text, bool canUndo)
        {
            toast.Background = Theme.Done;
            warningShown = false;
            toastText.Text = text;
            toastText.ToolTip = text;
            toastUndo.Visibility = canUndo ? Visibility.Visible : Visibility.Collapsed;
            toast.Visibility = Visibility.Visible;
        }

        void UpdateStatus()
        {
            UpdateEmptyState();
            UpdateActions();
            if (view == null) { statusText.Text = note; return; }
            var vis = view.Cast<FileItem>().Where(i => !i.IsDir).ToList();
            var sel = list.SelectedItems.Cast<FileItem>().Where(i => !i.IsDir).ToList();
            int dirsPicked = list.SelectedItems.Count - sel.Count;
            int folders = view.Cast<FileItem>().Count(i => i.IsDir);
            string s = (folders > 0 ? folders + (folders == 1 ? " folder, " : " folders, ") : "") + vis.Count + " files · " + U.Size(vis.Sum(i => i.Size)) + " shown     |     Selected: " + sel.Count + " · " + U.Size(sel.Sum(i => i.Size))
                + (dirsPicked > 0 ? " + " + dirsPicked + (dirsPicked == 1 ? " folder" : " folders") : "");
            if (note.Length > 0) s += "     |     " + note;
            statusText.Text = s;
        }

        // ---------------------------------------------------------------- preview
        void ShowPreview(FileItem it)
        {
            StopMedia();
            img.Visibility = Visibility.Collapsed;
            media.Visibility = Visibility.Collapsed;
            U.SetLabel(playBtn, "play", "Play");
            adviceHost.Content = it == null ? null : AdviceCard.Build(it, false);
            shown = it;
            stageHint.Visibility = it != null && !it.IsDir && U.IsMedia(it.Ext) ? Visibility.Collapsed : Visibility.Visible;
            bool canRotate = it != null && !it.IsDir && U.IsMedia(it.Ext);
            shownAngle = canRotate ? Rotations.Get(it.FullPath) : 0;
            ApplyRotation();
            rotateLeftBtn.IsEnabled = rotateRightBtn.IsEnabled = canRotate;
            if (it == null)
            {
                int n = list.SelectedItems.Count;
                infoText.Text = n > 1 ? n + " items selected" : "Select a file to preview it.";
                return;
            }
            var sb = new StringBuilder();
            sb.AppendLine(it.Name);
            sb.AppendLine(it.FullPath);
            if (it.IsDir && it.SizeKnown) sb.AppendLine("Size with everything inside: " + U.Size(it.Size));
            if (!it.IsDir) sb.AppendLine("Size: " + U.Size(it.Size) + "  (" + it.Size.ToString("N0") + " bytes)");
            sb.Append("Modified: " + it.Modified.ToString("yyyy-MM-dd HH:mm:ss"));
            infoText.Text = sb.ToString();
            if (it.IsDir) return;

            if (U.VideoExt.Contains(it.Ext))
            {
                try
                {
                    media.Visibility = Visibility.Visible;
                    media.Source = new Uri(it.FullPath);
                    media.Play();
                    isPlaying = true;
                    hasMedia = true;
                    U.SetLabel(playBtn, "pause", "Pause");
                }
                catch (Exception ex) { infoText.Text += "\n\n" + ex.Message; }
            }
            else if (U.ImageExt.Contains(it.Ext))
            {
                try
                {
                    var bi = new BitmapImage();
                    bi.BeginInit();
                    bi.CacheOption = BitmapCacheOption.OnLoad;
                    bi.UriSource = new Uri(it.FullPath);
                    bi.DecodePixelWidth = 1200;
                    bi.EndInit();
                    bi.Freeze();
                    img.Source = bi;
                    img.Visibility = Visibility.Visible;
                }
                catch (Exception ex) { infoText.Text += "\n\nCannot preview image: " + ex.Message; }
            }
            else infoText.Text += "\n\nNo preview for this file type.";
        }

        // ---------------------------------------------------------------- pinned folders
        void PinFolder(string path)
        {
            if (!Directory.Exists(path)) { Notice("Folder not found: " + path); return; }
            bool added = Saved.Pins.Add(path);
            RefreshPins();
            if (moveButtonsChk.IsChecked != true) { moveButtonsChk.IsChecked = true; ApplyPanels(); }
            if (added) ShowToast("Pinned " + path + ". Select files, then click it under the preview.", false);
            else Notice("That folder is already pinned.");
        }

        void UnpinFolder(string path)
        {
            Saved.Pins.Remove(path);
            RefreshPins();
            ShowToast("Unpinned " + path + ". The folder and its files were not changed.", false);
        }

        void TogglePin(string path)
        {
            if (Saved.Pins.Has(path)) UnpinFolder(path); else PinFolder(path);
        }

        void FillUnpinMenu(MenuItem menu)
        {
            menu.Items.Clear();
            var all = Saved.Pins.All();
            foreach (var p in all)
            {
                string path = p;
                var item = new MenuItem { Header = new TextBlock { Text = PinName(path, all) }, ToolTip = path };
                item.Click += (s, e) => UnpinFolder(path);
                menu.Items.Add(item);
            }
            if (all.Count > 1)
            {
                menu.Items.Add(new Separator());
                menu.Items.Add(Mi("Unpin all", (s, e) =>
                {
                    if (MessageBox.Show("Remove all " + all.Count + " pinned folders? The folders themselves are not changed.", "Confirm",
                        MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                    foreach (var path in all) Saved.Pins.Remove(path);
                    RefreshPins();
                    ShowToast("Removed all pinned folders.", false);
                }));
            }
            menu.IsEnabled = all.Count > 0;
        }

        // ---------------------------------------------------------------- section names
        Border AreaTag(string name)
        {
            var tag = U.SectionTag(name);
            sectionTags.Add(tag);
            return tag;
        }

        void ShowSectionNames(bool show)
        {
            Prefs.SectionNames = show;
            sectionChk.IsChecked = show;
            foreach (var tag in sectionTags) tag.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        }

        // ---------------------------------------------------------------- left side: favorites and folders
        FrameworkElement BuildSideBar()
        {
            var side = new Grid();
            side.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            side.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            side.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var area = new DockPanel { Background = Brushes.White, Margin = new Thickness(0, 0, 0, 6) };
            var head = new DockPanel();
            var add = U.Btn("plus", "Add", (s, e) => AddFavorite(currentFolder));
            add.ToolTip = "Add the folder being shown. You can also drag a folder here, or right-click any folder.";
            add.Focusable = false;
            add.Padding = new Thickness(8, 2, 8, 2);
            DockPanel.SetDock(add, Dock.Right);
            head.Children.Add(add);
            // this heading stays when section names are off, as the list needs it
            head.Children.Add(new TextBlock { Text = "★ Favorites", FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 4, 0) });
            DockPanel.SetDock(head, Dock.Top);
            area.Children.Add(head);
            favoritePanel = new StackPanel();
            area.Children.Add(new ScrollViewer { Content = favoritePanel, MaxHeight = 200, Focusable = false, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            area.AllowDrop = true;
            area.DragOver += (s, e) => OnDrag(e, false);
            area.Drop += (s, e) => OnDrag(e, true);
            area.DragLeave += (s, e) => MarkHover(null);
            favoriteArea = area;
            var top = new StackPanel();
            top.Children.Add(AreaTag("Favorites"));
            top.Children.Add(area);
            side.Children.Add(top);

            var foldersTag = AreaTag("Folders");
            Grid.SetRow(foldersTag, 1);
            side.Children.Add(foldersTag);
            Grid.SetRow(tree, 2);
            side.Children.Add(tree);
            RefreshFavorites();
            return side;
        }

        void RefreshFavorites()
        {
            if (favoritePanel == null) return;
            favoritePanel.Children.Clear();
            var all = Saved.Favorites.All();
            foreach (var p in all)
            {
                string path = p;
                var row = new DockPanel();
                var remove = new Button { Content = U.Icon("cancel"), Padding = new Thickness(6, 3, 0, 3), Margin = new Thickness(2, 1, 2, 1), Focusable = false,
                    ToolTip = "Remove from Favorites. The folder is not changed." };
                System.Windows.Automation.AutomationProperties.SetName(remove, "Remove " + PinName(path, all) + " from Favorites");
                remove.Click += (s, e) => RemoveFavorite(path);
                DockPanel.SetDock(remove, Dock.Right);
                row.Children.Add(remove);

                var go = U.Btn("folder", PinName(path, all), (s, e) => NavigateTo(path, true));
                go.Tag = path;   // lets files be dropped on it
                go.Focusable = false;
                go.HorizontalContentAlignment = HorizontalAlignment.Left;
                go.Margin = new Thickness(2, 1, 0, 1);
                go.Padding = new Thickness(8, 3, 8, 3);
                go.ToolTip = path;
                var cm = new ContextMenu();
                cm.Items.Add(Mi("Remove from Favorites", (s, e) => RemoveFavorite(path)));
                cm.Items.Add(Mi("Show in Explorer", (s, e) => U.ShowInExplorer(path)));
                cm.Opened += (s, e) => cm.FontSize = 12 * Prefs.TextScale;
                go.ContextMenu = cm;
                row.Children.Add(go);
                favoritePanel.Children.Add(row);
            }
            if (all.Count == 0)
                favoritePanel.Children.Add(new TextBlock { Text = "None yet. Press Add, or drag a folder here.", Foreground = Theme.Muted, Margin = new Thickness(6), TextWrapping = TextWrapping.Wrap });
        }

        void AddFavorite(string path)
        {
            if (string.IsNullOrEmpty(path) || !Directory.Exists(path)) { Notice("Folder not found: " + path); return; }
            if (!Saved.Favorites.Add(path)) { Notice("That folder is already in Favorites."); return; }
            RefreshFavorites();
            ShowToast("Added " + path + " to Favorites.", false);
        }

        void RemoveFavorite(string path)
        {
            Saved.Favorites.Remove(path);
            RefreshFavorites();
            ShowToast("Removed " + path + " from Favorites. The folder was not changed.", false);
        }

        void ToggleFavorite(string path)
        {
            if (Saved.Favorites.Has(path)) RemoveFavorite(path); else AddFavorite(path);
        }

        // Folder name, with its parent added when two pins share a name.
        static string PinName(string path, List<string> all)
        {
            string name = Path.GetFileName(path);
            if (name.Length == 0) return path;   // a drive
            if (all.Count(x => string.Equals(Path.GetFileName(x), name, StringComparison.OrdinalIgnoreCase)) < 2) return name;
            return Path.GetFileName(Path.GetDirectoryName(path)) + "\\" + name;
        }

        void MoveToPin(string path)
        {
            // a pinned folder that has gone (unplugged drive, deleted) is not silently re-created
            if (!Directory.Exists(path)) { Notice("Pinned folder not found: " + path); return; }
            MoveInto(path, PinName(path, Saved.Pins.All()));
        }

        void RefreshPins()
        {
            RefreshFavorites();
            pinPanel.Children.Clear();
            var all = Saved.Pins.All();
            for (int i = 0; i < all.Count; i++)
            {
                string path = all[i];
                var b = U.Btn("pin", "", (s, e) => MoveToPin(path));
                U.SetLabel(b, "pin", (i < 9 ? (i + 1) + "  " : "") + PinName(path, all));
                b.MaxWidth = 260;
                b.ToolTip = "Move selected files to " + path + "\nRight-click to open or unpin.";
                b.Focusable = false;
                var cm = new ContextMenu();
                cm.Items.Add(Mi("Open this folder", (s, e) => NavigateTo(path, true)));
                cm.Items.Add(Mi("Unpin", (s, e) => UnpinFolder(path)));
                cm.Opened += (s, e) => cm.FontSize = 12 * Prefs.TextScale;
                b.ContextMenu = cm;
                b.Margin = new Thickness(3, 3, 0, 3);

                var remove = new Button { Content = U.Icon("cancel"), Margin = new Thickness(1, 3, 6, 3), Padding = new Thickness(7, 5, 1, 5), Focusable = false };
                remove.ToolTip = "Unpin " + path + "\nThe folder and its files are not changed.";
                System.Windows.Automation.AutomationProperties.SetName(remove, "Unpin " + PinName(path, all));
                remove.Click += (s, e) => UnpinFolder(path);

                var pair = new StackPanel { Orientation = Orientation.Horizontal };
                pair.Children.Add(b);
                pair.Children.Add(remove);
                pinPanel.Children.Add(pair);
            }
            if (all.Count == 0)
                pinPanel.Children.Add(new TextBlock { Text = "None yet. Use + Pin folder, or right-click a folder.", Foreground = Theme.Muted, Margin = new Thickness(4), TextWrapping = TextWrapping.Wrap });
        }

        // ---------------------------------------------------------------- optional panels
        CheckBox PanelToggle(string text, string tip)
        {
            var c = new CheckBox { Content = text, ToolTip = tip, IsChecked = true, Focusable = false,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 3, 4, 3) };
            c.Click += (s, e) => ApplyPanels();
            return c;
        }

        // Whatever is hidden gives its height to the video, which fills the remaining space.
        void ApplyPanels()
        {
            infoScroll.Visibility = infoChk.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            moveSection.Visibility = moveButtonsChk.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            lowerRow.Height = GridLength.Auto;
        }

        // ---------------------------------------------------------------- rotation
        void ApplyRotation()
        {
            // a layout transform, so a sideways picture is refitted to the preview area
            var turn = new RotateTransform(shownAngle);
            media.LayoutTransform = turn;
            img.LayoutTransform = turn;
        }

        void Rotate(int degrees)
        {
            if (shown == null || !rotateRightBtn.IsEnabled) return;
            shownAngle = (shownAngle + degrees + 360) % 360;
            ApplyRotation();
            if (!Prefs.RememberRotation) return;
            Rotations.Set(shown.FullPath, shownAngle);
            shown.RotationChanged();
        }

        // ---------------------------------------------------------------- preferences and text size
        void OpenPreferences()
        {
            var dlg = new PrefsWindow(this);
            if (dlg.ShowDialog() != true) return;
            if (dlg.ForgetRotations) Rotations.Clear();
            Prefs.RememberRotation = dlg.ChosenRemember;
            Prefs.RotateThumbnails = dlg.ChosenThumbs;
            shownAngle = shown != null && rotateRightBtn.IsEnabled ? Rotations.Get(shown.FullPath) : 0;
            ApplyRotation();
            SetTextScale(dlg.ChosenScale);
        }

        void SetTextScale(double scale)
        {
            Prefs.TextScale = Math.Max(1.0, Math.Min(1.5, scale));
            ApplyTextSize();
            // redraw rows (tooltips, thumbnails) and the preview card without restarting the video
            if (view != null) Resort();
            adviceHost.Content = shown == null ? null : AdviceCard.Build(shown, false);
            SaveSettings();
        }

        void ApplyTextSize()
        {
            double s = Prefs.TextScale;
            FontSize = 12 * s;
            summaryText.FontSize = 14 * s;
            emptyText.FontSize = 14 * s;
            infoText.FontSize = 13 * s;
            bigRecycleBtn.FontSize = 15 * s;
            // menus take the Windows menu font unless told otherwise
            mainMenu.FontSize = 12 * s;
            list.ContextMenu.FontSize = 12 * s;
            var columns = grid.Columns.ToList();
            if (!columns.Contains(folderColumn)) columns.Add(folderColumn);
            foreach (var c in columns) c.Width = c.Width * s / appliedScale;
            appliedScale = s;
            FitNameColumn();
        }

        void OnMediaOpened(object sender, RoutedEventArgs e)
        {
            if (media.NaturalDuration.HasTimeSpan)
            {
                updatingSeek = true;
                seek.Maximum = Math.Max(1, media.NaturalDuration.TimeSpan.TotalSeconds);
                updatingSeek = false;
            }
            infoText.Text += "\nDuration: " + Fmt(media.NaturalDuration.HasTimeSpan ? media.NaturalDuration.TimeSpan : TimeSpan.Zero)
                + "   Resolution: " + media.NaturalVideoWidth + "x" + media.NaturalVideoHeight;
        }

        static string Fmt(TimeSpan t)
        {
            return t.TotalHours >= 1 ? string.Format("{0}:{1:00}:{2:00}", (int)t.TotalHours, t.Minutes, t.Seconds)
                                     : string.Format("{0}:{1:00}", t.Minutes, t.Seconds);
        }

        void UpdateSeek()
        {
            if (!hasMedia || !media.NaturalDuration.HasTimeSpan) return;
            updatingSeek = true;
            seek.Value = Math.Min(seek.Maximum, media.Position.TotalSeconds);
            updatingSeek = false;
            timeText.Text = Fmt(media.Position) + " / " + Fmt(media.NaturalDuration.TimeSpan);
        }

        void TogglePlay()
        {
            if (!hasMedia) return;
            if (isPlaying) { media.Pause(); isPlaying = false; U.SetLabel(playBtn, "play", "Play"); }
            else
            {
                if (mediaEnded) { media.Stop(); mediaEnded = false; }   // rewind before replaying
                media.Play(); isPlaying = true; U.SetLabel(playBtn, "pause", "Pause");
            }
        }

        // Release the file so it can be moved / deleted.
        public void StopMedia()
        {
            try
            {
                if (media != null)
                {
                    media.Stop();
                    media.Close();
                    media.Source = null;
                }
            }
            catch { }
            hasMedia = false; isPlaying = false; mediaEnded = false;
            if (timeText != null) timeText.Text = "0:00 / 0:00";
            if (seek != null) { updatingSeek = true; seek.Value = 0; updatingSeek = false; }
            if (img != null) img.Source = null;
        }

        void OnWindowKey(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.F5) { Refresh(); e.Handled = true; return; }
            if (e.Key == Key.System && e.SystemKey == Key.Left && Keyboard.Modifiers == ModifierKeys.Alt) { GoBack(); e.Handled = true; return; }
            if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control) { filterBox.Focus(); filterBox.SelectAll(); e.Handled = true; return; }
            if (Keyboard.Modifiers == ModifierKeys.Control || Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift))
            {
                int step = e.Key == Key.OemPlus || e.Key == Key.Add ? 1 : e.Key == Key.OemMinus || e.Key == Key.Subtract ? -1 : 0;
                if (step != 0) { SetTextScale(Prefs.TextScale + step * 0.15); e.Handled = true; return; }
                if (e.Key == Key.D0 || e.Key == Key.NumPad0) { SetTextScale(1); e.Handled = true; return; }
            }
            var focus = Keyboard.FocusedElement;
            if (Keyboard.Modifiers == ModifierKeys.Control && !(focus is TextBox || focus is ComboBox || focus is ComboBoxItem || focus is MenuItem))
            {
                int pinSlot = e.Key >= Key.D1 && e.Key <= Key.D9 ? e.Key - Key.D1
                    : e.Key >= Key.NumPad1 && e.Key <= Key.NumPad9 ? e.Key - Key.NumPad1 : -1;
                var pins = Saved.Pins.All();
                if (pinSlot >= 0 && pinSlot < pins.Count)
                {
                    if (!e.IsRepeat) MoveToPin(pins[pinSlot]);
                    e.Handled = true;
                    return;
                }
            }
            if (ReferenceEquals(focus, filterBox) && (e.Key == Key.Escape || e.Key == Key.Enter))
            {
                if (e.Key == Key.Escape) filterBox.Clear();
                LeaveFilter(e.Key == Key.Enter);
                e.Handled = true;
                return;
            }
            if (focus is TextBox || focus is ComboBox || focus is ComboBoxItem || focus is MenuItem) return;   // typing, or a menu is open

            if (e.Key == Key.Delete && Keyboard.Modifiers == ModifierKeys.None && !(focus is TreeViewItem))
            {
                if (!e.IsRepeat) DoRecycle();
                e.Handled = true;
                return;
            }
            if (e.Key == Key.Space)
            {
                if (!(focus is Button) && !(focus is CheckBox)) { TogglePlay(); e.Handled = true; }
                return;
            }
            if (e.Key == Key.Z && Keyboard.Modifiers == ModifierKeys.Control)
            {
                if (!e.IsRepeat) DoUndo();
                e.Handled = true;
                return;
            }
            if (e.Key == Key.R && (Keyboard.Modifiers == ModifierKeys.None || Keyboard.Modifiers == ModifierKeys.Shift))
            {
                if (!e.IsRepeat) Rotate(Keyboard.Modifiers == ModifierKeys.Shift ? -90 : 90);
                e.Handled = true;
                return;
            }
            if (Keyboard.Modifiers != ModifierKeys.None) return;
            if (e.Key == Key.I || e.Key == Key.M)
            {
                var toggle = e.Key == Key.I ? infoChk : moveButtonsChk;
                if (!e.IsRepeat) { toggle.IsChecked = toggle.IsChecked != true; ApplyPanels(); }
                e.Handled = true;
                return;
            }
            if ((e.Key == Key.Left || e.Key == Key.Right) && (focus is ListViewItem || ReferenceEquals(focus, list))
                && hasMedia && media.NaturalDuration.HasTimeSpan)
            {
                SeekBy(e.Key == Key.Left ? -5 : 5);
                e.Handled = true;
                return;
            }
            if (e.Key == Key.Back)
            {
                GoUp();
                e.Handled = true;
                return;
            }
            int slot = -1;
            if (e.Key >= Key.D1 && e.Key <= Key.D9) slot = e.Key - Key.D1;
            else if (e.Key >= Key.NumPad1 && e.Key <= Key.NumPad9) slot = e.Key - Key.NumPad1;
            if (slot >= 0 && slot < quickNames.Count)
            {
                if (!e.IsRepeat) MoveTo(quickNames[slot]);   // holding a key must not move file after file
                e.Handled = true;
            }
        }

        void SeekBy(double seconds)
        {
            double t = Math.Max(0, Math.Min(media.NaturalDuration.TimeSpan.TotalSeconds, media.Position.TotalSeconds + seconds));
            mediaEnded = false;
            try { media.Position = TimeSpan.FromSeconds(t); } catch { }
        }

        // Hand the keyboard back to the file list; with Enter, also pick the first match.
        void LeaveFilter(bool pickFirst)
        {
            var it = list.SelectedItem as FileItem;
            if (it == null && view != null)
            {
                it = view.Cast<FileItem>().FirstOrDefault(i => !i.IsDir);
                if (it != null && pickFirst) list.SelectedItem = it;
            }
            if (it != null) FocusRow(it); else list.Focus();
        }

        void GoUp()
        {
            var p = currentFolder.Length > 0 ? Directory.GetParent(currentFolder) : null;
            if (p != null) NavigateTo(p.FullName, true);
        }

        // ---------------------------------------------------------------- actions
        // Everything selected in the list, files and folders.
        List<FileItem> SelectedEntries()
        {
            return list.SelectedItems.Cast<FileItem>().ToList();
        }

        void SelectAllFiles()
        {
            list.SelectedItems.Clear();
            foreach (var it in list.Items.Cast<FileItem>().Where(i => !i.IsDir).ToList()) list.SelectedItems.Add(it);
        }

        static string Describe(List<FileItem> picked)
        {
            int folders = picked.Count(i => i.IsDir), files = picked.Count - folders;
            string f = files == 0 ? "" : files == 1 ? "1 file" : files + " files";
            string d = folders == 0 ? "" : folders == 1 ? "1 folder" : folders + " folders";
            return f + (files > 0 && folders > 0 ? " and " : "") + d;
        }

        static string Names(List<FileItem> picked)
        {
            return "  " + string.Join("\n  ", picked.Take(5).Select(i => i.Name + (i.IsDir ? "  (folder)" : "")).ToArray())
                + (picked.Count > 5 ? "\n  …and " + (picked.Count - 5) + " more" : "");
        }

        // Drive roots, Windows, program and profile folders, and anything that contains one of them.
        static bool IsProtected(string path)
        {
            string full = Path.GetFullPath(path).TrimEnd('\\') + "\\";
            if (string.Equals(full, Path.GetPathRoot(full), StringComparison.OrdinalIgnoreCase)) return true;
            var special = new[] { Environment.SpecialFolder.Windows, Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86,
                Environment.SpecialFolder.CommonApplicationData, Environment.SpecialFolder.UserProfile, Environment.SpecialFolder.MyDocuments,
                Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.MyVideos, Environment.SpecialFolder.MyPictures,
                Environment.SpecialFolder.MyMusic, Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.LocalApplicationData }
                .Select(x => Environment.GetFolderPath(x)).Concat(new[] { Environment.GetEnvironmentVariable("OneDrive") });
            return special.Any(x => !string.IsNullOrEmpty(x) && (x.TrimEnd('\\') + "\\").StartsWith(full, StringComparison.OrdinalIgnoreCase));
        }

        // The row to select once the rows in "gone" have left the list: the next file, else the previous one.
        FileItem NextAfter(HashSet<string> gone)
        {
            if (view == null) return null;
            var order = view.Cast<FileItem>().ToList();
            int first = order.FindIndex(i => gone.Contains(i.FullPath));
            if (first < 0) return null;
            Func<FileItem, bool> stays = i => !i.IsDir && !gone.Contains(i.FullPath);
            return order.Skip(first).FirstOrDefault(stays) ?? order.Take(first).LastOrDefault(stays);
        }

        void SelectAndFocus(FileItem it)
        {
            if (it == null || !items.Contains(it) || list.SelectedItems.Count > 0) return;
            list.SelectedItem = it;
            FocusRow(it);
        }

        void DoMove()
        {
            MoveTo(nameBox.Text.Trim());
        }

        void MoveTo(string name)
        {
            if (busy) return;
            if (SelectedEntries().Count == 0) { Notice("Select one or more files or folders first."); return; }
            string baseDir = baseBox.Text.Trim();
            if (name.Length == 0) { Notice("Type a folder name first."); nameBox.Focus(); return; }
            if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) { Notice("The folder name contains characters Windows does not allow."); return; }
            if (name.Trim('.', ' ').Length == 0) { Notice("A folder name cannot be only dots."); return; }
            if (!Directory.Exists(baseDir)) { Notice("The base folder does not exist. Pick one with Browse."); return; }
            MoveInto(Path.Combine(baseDir, name), name);
        }

        // Moves the selection into the folder "dest"; "label" is how the result bar names it.
        void MoveInto(string dest, string label)
        {
            MoveItems(SelectedEntries(), dest, label);
        }

        async void MoveItems(List<FileItem> picked, string dest, string label)
        {
            if (busy) { Notice("Wait for the current move to finish, or cancel it."); return; }
            if (picked.Count == 0) { Notice("Select one or more files or folders first."); return; }
            string into = Path.GetFullPath(dest).TrimEnd('\\') + "\\";
            var sel = new List<FileItem>();
            var refused = new List<string>();
            foreach (var it in picked)
            {
                string parent = Path.GetDirectoryName(it.FullPath);
                if (parent != null && string.Equals(parent.TrimEnd('\\') + "\\", into, StringComparison.OrdinalIgnoreCase)) continue;   // already there
                if (it.IsDir && into.StartsWith(it.FullPath.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))
                    refused.Add(it.Name + ": a folder cannot be moved into itself.");
                else if (it.IsDir && IsProtected(it.FullPath))
                    refused.Add(it.Name + ": this is a system or main user folder, so ReelSort leaves it in place.");
                else if (it.IsDir && !string.Equals(Path.GetPathRoot(it.FullPath), Path.GetPathRoot(into), StringComparison.OrdinalIgnoreCase))
                    refused.Add(it.Name + ": folders can only be moved within the same drive. Use File Explorer for this one.");
                else sel.Add(it);
            }
            if (refused.Count > 0) MessageBox.Show(string.Join("\n", refused.Take(10).ToArray()), "Not moved");
            if (sel.Count == 0) { if (refused.Count == 0) Notice("Already in that folder."); return; }
            if (sel.Any(i => i.IsDir) && MessageBox.Show("Move " + Describe(sel) + " (folders with everything inside) to\n" + dest + " ?\n\n" + Names(sel),
                "Confirm", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            debounce.Stop();   // a pending preview would re-open a file that is about to move
            StopMedia();
            if (sizeCts != null) sizeCts.Cancel();
            busy = true;
            moving.Begin("Moving", sel.Count, sel.Where(i => !i.IsDir).Sum(i => i.Size));
            Thumbs.Pause();
            var res = await Task.Run(() =>
            {
                var done = new List<MoveRec>();
                var errors = new List<string>();
                try { Directory.CreateDirectory(dest); } catch (Exception ex) { errors.Add(ex.Message); return new Tuple<List<MoveRec>, List<string>>(done, errors); }
                foreach (var f in sel)
                {
                    if (moving.Cancelled) break;
                    moving.Next(f.Name, f.IsDir ? 0 : f.Size);
                    try
                    {
                        string target = U.UniquePath(Path.Combine(dest, f.Name));
                        if (f.IsDir) Directory.Move(f.FullPath, target);
                        else U.MoveFile(f.FullPath, target, moving.Report, () => moving.Cancelled);
                        done.Add(new MoveRec { From = f.FullPath, To = target });
                        U.Log(f.FullPath, target);
                    }
                    catch (OperationCanceledException) { break; }
                    catch (Exception ex) { errors.Add(f.Name + ": " + ex.Message); }
                    moving.Done();
                }
                return new Tuple<List<MoveRec>, List<string>>(done, errors);
            });
            moving.End();
            Thumbs.Resume();
            busy = false;
            debounce.Start();
            if (res.Item1.Count > 0)
            {
                undo.Push(res.Item1);
                var moved = new HashSet<string>(res.Item1.Select(r => r.From), StringComparer.OrdinalIgnoreCase);
                var next = NextAfter(moved);
                foreach (var it in items.Where(i => moved.Contains(i.FullPath)).ToList()) items.Remove(it);
                SelectAndFocus(next);
                foreach (var r in res.Item1) { ForgetSizes(r.From); ForgetSizes(r.To); }
                AddFolderRow(dest);
                string what = res.Item1.Count == 1 ? Path.GetFileName(res.Item1[0].From) : res.Item1.Count + " items";
                ShowToast("Moved " + what + " to " + label, true);
            }
            StartSizing();
            RefreshNames();
            RefreshPins();
            SyncTree(dest);
            if (res.Item1.Count > 0) SyncTree(Path.GetDirectoryName(res.Item1[0].From));
            note = "Moved " + res.Item1.Count + " item(s) to " + dest;
            UpdateStatus();
            if (moving.Cancelled)
            {
                int left = sel.Count - res.Item1.Count - res.Item2.Count;
                ShowToast("Move cancelled. " + res.Item1.Count + " moved, " + left + " left where they were.", res.Item1.Count > 0);
            }
            if (res.Item2.Count > 0)
                MessageBox.Show(res.Item2.Count + " item(s) could not be moved:\n\n" + string.Join("\n", res.Item2.Take(10).ToArray()), "Some files failed");
        }

        // A move can create a folder inside the one being shown: list it, so its size is counted.
        void AddFolderRow(string dir)
        {
            if (subChk.IsChecked) return;
            string child = ChildToward(currentFolder, dir);
            if (child == null || items.Any(i => string.Equals(i.FullPath, child, StringComparison.OrdinalIgnoreCase))) return;
            var d = new DirectoryInfo(child);
            if (d.Exists) items.Add(new FileItem { Name = d.Name, FullPath = d.FullName, IsDir = true, Modified = d.LastWriteTime, Ext = "" });
        }

        public void RegisterMoves(List<MoveRec> batch)
        {
            if (batch.Count == 0) return;
            undo.Push(batch);
            ShowToast("Moved " + batch.Count + " duplicate file(s)", true);
        }

        async void DoUndo()
        {
            if (busy) return;
            if (undo.Count == 0) { Notice("Nothing to undo in this session."); return; }
            var batch = undo.Pop();
            StopMedia();
            busy = true;
            var restored = new List<string>();
            var notDone = new List<MoveRec>();   // left over if cancelled
            moving.Begin("Moving back", batch.Count, 0);
            Thumbs.Pause();
            var errors = await Task.Run(() =>
            {
                var errs = new List<string>();
                var sizes = batch.Select(r => File.Exists(r.To) ? new FileInfo(r.To).Length : 0L).ToList();
                moving.SetTotal(sizes.Sum());
                for (int i = 0; i < batch.Count; i++)
                {
                    var r = batch[i];
                    if (moving.Cancelled) { notDone.Add(r); continue; }
                    moving.Next(Path.GetFileName(r.To), sizes[i]);
                    try
                    {
                        bool folder = Directory.Exists(r.To);
                        if (!folder && !File.Exists(r.To)) continue;
                        string dir = Path.GetDirectoryName(r.From);
                        Directory.CreateDirectory(dir);
                        string back = U.UniquePath(r.From);
                        if (folder) Directory.Move(r.To, back);
                        else U.MoveFile(r.To, back, moving.Report, () => moving.Cancelled);
                        U.Log(r.To, back);
                        restored.Add(back);
                    }
                    catch (OperationCanceledException) { notDone.Add(r); }
                    catch (Exception ex) { errs.Add(Path.GetFileName(r.To) + ": " + ex.Message); }
                    moving.Done();
                }
                foreach (var made in batch.Where(r => r.Created != null).Select(r => r.Created).Distinct())
                {
                    try { if (Directory.Exists(made) && !Directory.EnumerateFileSystemEntries(made).Any()) Directory.Delete(made); }
                    catch { }
                }
                return errs;
            });
            moving.End();
            Thumbs.Resume();
            busy = false;
            if (notDone.Count > 0) undo.Push(notDone);   // Undo again finishes the job
            note = notDone.Count > 0 ? "Undo cancelled. " + restored.Count + " moved back, " + notDone.Count + " not yet."
                : "Undid last move (" + batch.Count + " item(s))";
            if (errors.Count == 0) ShowToast(note, false); else HideToast();
            wantSelect = restored;
            RefreshPins();
            foreach (var r in batch) { SyncTree(Path.GetDirectoryName(r.From)); SyncTree(Path.GetDirectoryName(r.To)); }
            Refresh();
            if (errors.Count > 0) MessageBox.Show(string.Join("\n", errors.Take(10).ToArray()), "Some files could not be restored");
        }

        void DoRename()
        {
            if (busy) { Notice("Wait for the current move to finish, or cancel it."); return; }
            var it = list.SelectedItem as FileItem;
            if (it == null || list.SelectedItems.Count != 1) { Notice("Select a single file or folder to rename."); return; }
            var dlg = new PromptWindow(this, "Rename", "New name for " + it.Name + ":", it.Name);
            if (dlg.ShowDialog() != true) return;
            string nn = (dlg.Value ?? "").Trim();
            if (nn.Length == 0 || nn == it.Name) return;
            if (nn.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) { MessageBox.Show("That name contains characters Windows does not allow."); return; }
            StopMedia();
            Thumbs.Pause();
            try
            {
                string target = Path.Combine(Path.GetDirectoryName(it.FullPath), nn);
                if (File.Exists(target) || Directory.Exists(target)) { MessageBox.Show("An item with that name already exists."); return; }
                if (it.IsDir) Directory.Move(it.FullPath, target); else File.Move(it.FullPath, target);
                U.Log(it.FullPath, target);
                if (it.IsDir) { SyncTree(Path.GetDirectoryName(target)); RefreshNames(); RefreshPins(); }
                note = "Renamed to " + nn;
                wantSelect = new List<string> { target };
                ForgetSizes(it.FullPath);
                Reload();
            }
            catch (Exception ex) { MessageBox.Show(ex.Message); }
            finally { Thumbs.Resume(); }
        }

        void DoRecycle()
        {
            if (busy) { Notice("Wait for the current move to finish, or cancel it."); return; }
            var sel = SelectedEntries();
            if (sel.Count == 0) { Notice("Select a file or folder first."); return; }
            var refused = sel.Where(i => i.IsDir && (IsProtected(i.FullPath) || U.IsLink(new DirectoryInfo(i.FullPath)))).ToList();
            if (refused.Count > 0)
            {
                MessageBox.Show("ReelSort does not recycle system folders, main user folders or folder links:\n\n" + Names(refused), "Not recycled");
                sel = sel.Except(refused).ToList();
                if (sel.Count == 0) return;
            }
            bool folders = sel.Any(i => i.IsDir);
            string msg = "Send " + Describe(sel) + " to the Recycle Bin?" + (folders ? " Folders go with everything inside them." : "") + "\n\n" + Names(sel)
                + "\n\nNote: on drives without a Recycle Bin (some external/network drives) Windows deletes permanently.";
            var risky = sel.Where(f => FileGuide.For(f).Level == Safety.Keep).ToList();
            if (risky.Count > 0)
                msg = "WARNING: " + risky.Count + " of these look like things Windows or a program needs:\n" + Names(risky) + "\n\n" + msg;
            // for folders, or when something looks needed, Enter alone must not confirm
            var answer = MessageBox.Show(msg, "Confirm", MessageBoxButton.YesNo, MessageBoxImage.Warning,
                folders || risky.Count > 0 ? MessageBoxResult.No : MessageBoxResult.Yes);
            if (answer != MessageBoxResult.Yes) return;
            debounce.Stop();
            StopMedia();
            if (sizeCts != null) sizeCts.Cancel();
            var errs = new List<string>();
            var gone = new List<FileItem>();
            Thumbs.Pause();
            foreach (var f in sel)
            {
                try { U.Recycle(f.FullPath); gone.Add(f); }
                catch (Exception ex) { errs.Add(f.Name + ": " + ex.Message); }
            }
            Thumbs.Resume();
            var next = NextAfter(new HashSet<string>(gone.Select(f => f.FullPath), StringComparer.OrdinalIgnoreCase));
            foreach (var f in gone) items.Remove(f);
            SelectAndFocus(next);
            foreach (var f in gone) ForgetSizes(f.FullPath);
            StartSizing();
            if (gone.Any(i => i.IsDir)) { SyncTree(currentFolder); RefreshNames(); RefreshPins(); }
            note = "Sent " + Describe(gone) + " to the Recycle Bin";
            if (gone.Count > 0) ShowToast(note, false);
            UpdateStatus();
            if (errs.Count > 0) MessageBox.Show(string.Join("\n", errs.Take(10).ToArray()), "Not recycled");
        }

        void OpenReorg(bool pullUp)
        {
            if (busy) { Notice("Wait for the current move to finish, or cancel it."); return; }
            string root = currentFolder;
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) { Notice("Open a folder first."); return; }
            debounce.Stop();
            StopMedia();
            var w = new ReorgWindow(this, root, pullUp);
            bool go = w.ShowDialog() == true;
            debounce.Start();
            if (go) RunPlan(root, w.Plan, pullUp, w.RemoveEmptyFolders);
        }

        // Carries out an accepted preview. The whole run is one step for Undo.
        async void RunPlan(string root, List<PlanItem> plan, bool pullUp, bool removeEmpty)
        {
            if (busy || plan == null || plan.Count == 0) return;
            debounce.Stop();
            StopMedia();
            if (sizeCts != null) sizeCts.Cancel();
            busy = true;
            var keep = new HashSet<string>(Saved.Pins.All().Concat(Saved.Favorites.All()).Select(x => x.TrimEnd('\\')), StringComparer.OrdinalIgnoreCase);
            int removed = 0;
            moving.Begin("Moving", plan.Count, plan.Sum(p => p.Size));
            Thumbs.Pause();
            var res = await Task.Run(() =>
            {
                var done = new List<MoveRec>();
                var errors = new List<string>();
                foreach (var p in plan)
                {
                    if (moving.Cancelled) break;
                    moving.Next(p.Name, p.Size);
                    try
                    {
                        bool isNew = !Directory.Exists(p.Folder);
                        Directory.CreateDirectory(p.Folder);
                        string target = U.UniquePath(Path.Combine(p.Folder, p.Name));
                        U.MoveFile(p.Source, target, moving.Report, () => moving.Cancelled);
                        done.Add(new MoveRec { From = p.Source, To = target, Created = isNew ? p.Folder : null });
                        U.Log(p.Source, target);
                    }
                    catch (OperationCanceledException) { break; }
                    catch (Exception ex) { errors.Add(p.Name + ": " + ex.Message); }
                    moving.Done();
                }
                if (removeEmpty) removed = Reorg.RemoveEmpty(root, done.Select(r => Path.GetDirectoryName(r.From)), keep);
                return new Tuple<List<MoveRec>, List<string>>(done, errors);
            });
            moving.End();
            Thumbs.Resume();
            busy = false;
            debounce.Start();
            if (res.Item1.Count > 0) undo.Push(res.Item1);
            note = (pullUp ? "Brought " + res.Item1.Count + " file(s) up into the folder" : "Organized " + res.Item1.Count + " video(s) by resolution")
                + (removed > 0 ? ", removed " + removed + " empty folder(s)" : "")
                + (moving.Cancelled ? " (cancelled; the rest were left where they were)" : "");
            ShowToast(note, res.Item1.Count > 0);
            SyncTree(root);
            foreach (var dir in res.Item1.Select(r => Path.GetDirectoryName(r.From)).Distinct(StringComparer.OrdinalIgnoreCase).ToList()) SyncTree(dir);
            RefreshNames();
            RefreshPins();
            Refresh();
            if (res.Item2.Count > 0)
                MessageBox.Show(res.Item2.Count + " file(s) could not be moved:\n\n" + string.Join("\n", res.Item2.Take(10).ToArray()), "Some files failed");
        }

        void OpenDuplicates()
        {
            if (busy) { Notice("Wait for the current move to finish, or cancel it."); return; }
            var files = view == null ? new List<FileItem>() : view.Cast<FileItem>().Where(i => !i.IsDir).ToList();
            if (files.Count < 2) { Notice("Nothing to compare. Open a folder (turn on View > Include subfolders to scan a whole tree)."); return; }
            StopMedia();
            string defDest = Path.Combine(string.IsNullOrEmpty(baseBox.Text) ? currentFolder : baseBox.Text, "_Duplicates");
            var w = new DupWindow(this, files, defDest);
            w.ShowDialog();
            Refresh();
        }
    }

    // ------------------------------------------------------------------ video resolution, as Windows reports it
    public static class VideoInfo
    {
        [StructLayout(LayoutKind.Sequential, Pack = 4)]
        struct PropertyKey { public Guid Format; public int Id; }

        [StructLayout(LayoutKind.Sequential)]
        struct PropVariant { public ushort Type, R1, R2, R3; public IntPtr Value, Extra; }

        [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPropertyStore
        {
            [PreserveSig] int GetCount(out uint count);
            [PreserveSig] int GetAt(uint index, out PropertyKey key);
            [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant value);
            [PreserveSig] int SetValue(ref PropertyKey key, ref PropVariant value);
            [PreserveSig] int Commit();
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHGetPropertyStoreFromParsingName(string path, IntPtr bindContext, int flags, ref Guid iid,
            [MarshalAs(UnmanagedType.Interface)] out IPropertyStore store);

        [DllImport("ole32.dll")]
        static extern int PropVariantClear(ref PropVariant value);

        static int Number(IPropertyStore store, int id)
        {
            var key = new PropertyKey { Format = new Guid("64440491-4C8B-11D1-8B70-080036B11A03"), Id = id };
            PropVariant value;
            if (store.GetValue(ref key, out value) != 0) return 0;
            try { return value.Type == 19 ? (int)(value.Value.ToInt64() & 0x7FFFFFFF) : 0; }   // 19 = unsigned 32-bit
            finally { PropVariantClear(ref value); }
        }

        // Call from a single-threaded-apartment thread. False when Windows cannot tell.
        public static bool TryGetSize(string path, out int width, out int height)
        {
            width = height = 0;
            IPropertyStore store = null;
            try
            {
                Guid iid = typeof(IPropertyStore).GUID;
                if (SHGetPropertyStoreFromParsingName(Path.GetFullPath(path), IntPtr.Zero, 0, ref iid, out store) != 0 || store == null) return false;
                width = Number(store, 3);    // frame width
                height = Number(store, 4);   // frame height
                return width > 0 && height > 0;
            }
            catch { return false; }
            finally { if (store != null) Marshal.ReleaseComObject(store); }
        }

        // Either side can qualify, so cropped widescreen (1920x800) and portrait (1080x1920) both count as 1080p.
        public static string Quality(int width, int height)
        {
            int longSide = Math.Max(width, height), shortSide = Math.Min(width, height);
            if (longSide >= 7000 || shortSide >= 4000) return "8K";
            if (longSide >= 3600 || shortSide >= 2000) return "4K";
            if (longSide >= 2400 || shortSide >= 1400) return "1440p";
            if (longSide >= 1800 || shortSide >= 1000) return "1080p";
            if (longSide >= 1200 || shortSide >= 700) return "720p";
            return "SD";
        }
    }

    // ------------------------------------------------------------------ reorganizing: planned first, moved only after the preview
    public class PlanItem
    {
        public string Name { get; set; }
        public string FromText { get; set; }
        public string ToText { get; set; }
        public string Info { get; set; }     // resolution
        public string Source;
        public string Folder;                // destination folder; null = the file stays
        public long Size;
    }

    public static class Reorg
    {
        // Why this folder must not be reorganized, or null. "deep" = files in subfolders are moved too.
        public static string Refusal(string root, bool deep)
        {
            string full = Path.GetFullPath(root).TrimEnd('\\') + "\\";
            if (deep && string.Equals(full, Path.GetPathRoot(full), StringComparison.OrdinalIgnoreCase))
                return "This is a whole drive. Open a folder inside it first.";
            var system = new[] { Environment.SpecialFolder.Windows, Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86,
                Environment.SpecialFolder.CommonApplicationData, Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.LocalApplicationData };
            foreach (var kind in system)
            {
                string s = Environment.GetFolderPath(kind);
                if (s.Length == 0) continue;
                s = s.TrimEnd('\\') + "\\";
                if (full.StartsWith(s, StringComparison.OrdinalIgnoreCase))
                    return "This is a Windows or program folder, so ReelSort leaves it alone.";
                // e.g. AppData, which is not itself listed but holds folders that are
                if (deep && s.StartsWith(full, StringComparison.OrdinalIgnoreCase))
                    return "This folder holds Windows or program folders, so ReelSort leaves it alone.";
            }
            string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile).TrimEnd('\\') + "\\";
            if (deep && profile.StartsWith(full, StringComparison.OrdinalIgnoreCase))
                return "This holds your whole user profile. Open a folder such as Videos first.";
            return null;
        }

        // Skips hidden and system items, folder links and the _Duplicates folder.
        public static List<FileInfo> Files(string root, bool deep, CancellationToken ct)
        {
            var found = new List<FileInfo>();
            var stack = new Stack<DirectoryInfo>();
            stack.Push(new DirectoryInfo(root));
            const FileAttributes Skip = FileAttributes.Hidden | FileAttributes.System;
            while (stack.Count > 0)
            {
                ct.ThrowIfCancellationRequested();
                var dir = stack.Pop();
                try { found.AddRange(dir.GetFiles().Where(f => (f.Attributes & Skip) == 0)); } catch { }
                if (!deep) continue;
                try
                {
                    foreach (var sub in dir.GetDirectories())
                    {
                        if ((sub.Attributes & Skip) != 0 || U.IsLink(sub) || sub.Name.StartsWith(".")) continue;
                        if (string.Equals(sub.Name, "_Duplicates", StringComparison.OrdinalIgnoreCase)) continue;
                        stack.Push(sub);
                    }
                }
                catch { }
            }
            return found.OrderBy(f => f.FullName, StringComparer.OrdinalIgnoreCase).ToList();
        }

        public static string Relative(string root, string path)
        {
            string r = path.Substring(Math.Min(path.Length, root.TrimEnd('\\').Length)).Trim('\\');
            return r.Length == 0 ? "(main folder)" : r;
        }

        // Removes folders that the move left completely empty, never "root" itself or a folder in "keep".
        public static int RemoveEmpty(string root, IEnumerable<string> emptied, HashSet<string> keep)
        {
            string top = root.TrimEnd('\\') + "\\";
            int removed = 0;
            foreach (var start in emptied.Distinct(StringComparer.OrdinalIgnoreCase).OrderByDescending(x => x.Length).ToList())
            {
                string d = start;
                while (d != null && d.Length > top.Length && d.StartsWith(top, StringComparison.OrdinalIgnoreCase) && !keep.Contains(d.TrimEnd('\\')))
                {
                    try
                    {
                        if (Directory.Exists(d))
                        {
                            if (Directory.EnumerateFileSystemEntries(d).Any()) break;
                            var info = new DirectoryInfo(d);
                            info.Attributes &= ~FileAttributes.ReadOnly;
                            info.Delete();   // not recursive: fails rather than remove anything inside
                            removed++;
                        }
                    }
                    catch { break; }
                    d = Path.GetDirectoryName(d);
                }
            }
            return removed;
        }
    }

    public class ReorgWindow : Window
    {
        readonly string root;
        readonly bool flatten;
        CheckBox deepChk, mediaChk, emptyChk;
        ComboBox groupBox;
        ListView lv;
        TextBlock status;
        Button moveBtn;
        CancellationTokenSource cts;
        readonly Dictionary<string, int[]> sizes = new Dictionary<string, int[]>(StringComparer.OrdinalIgnoreCase);

        public List<PlanItem> Plan { get; private set; }
        public bool RemoveEmptyFolders { get; private set; }

        public ReorgWindow(Window owner, string folder, bool pullUp)
        {
            root = folder; flatten = pullUp;
            Owner = owner; Width = 950; Height = 640; MinWidth = 640; MinHeight = 400;
            Title = flatten ? "Bring subfolder files into this folder" : "Organize videos by resolution";
            FontSize = 12 * Prefs.TextScale;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = Theme.Page;
            var dock = new DockPanel { Margin = new Thickness(6) };
            Content = dock;

            var head = new TextBlock
            {
                Text = (flatten ? "Files in subfolders move into:  " : "Videos move into resolution folders inside:  ") + root,
                FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4)
            };
            DockPanel.SetDock(head, Dock.Top);
            dock.Children.Add(head);

            var options = new WrapPanel { Margin = new Thickness(0, 2, 0, 6) };
            options.Children.Add(U.SectionTag("Options bar"));
            if (flatten)
            {
                mediaChk = Option("Videos & images only", true);
                mediaChk.Click += (s, e) => Scan();
                options.Children.Add(mediaChk);
                emptyChk = Option("Remove folders left empty", true);
                options.Children.Add(emptyChk);
            }
            else
            {
                deepChk = Option("Include videos in subfolders", false);
                deepChk.Click += (s, e) => Scan();
                options.Children.Add(deepChk);
                groupBox = new ComboBox { Margin = new Thickness(8, 2, 2, 2), MinWidth = 260 };
                groupBox.Items.Add("Folders by quality (4K, 1080p, 720p…)");
                groupBox.Items.Add("Folders by exact size (1920x1080)");
                groupBox.SelectedIndex = 0;
                groupBox.SelectionChanged += (s, e) => Scan();
                options.Children.Add(groupBox);
            }
            DockPanel.SetDock(options, Dock.Top);
            dock.Children.Add(options);

            var actions = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
            var tag = U.SectionTag("Action bar");
            DockPanel.SetDock(tag, Dock.Left);
            actions.Children.Add(tag);
            var close = U.Btn("cancel", "Close", (s, e) => Close());
            close.IsCancel = true;
            DockPanel.SetDock(close, Dock.Right);
            actions.Children.Add(close);
            moveBtn = U.Btn("move", "Move files", (s, e) =>
            {
                Plan = lv.Items.Cast<PlanItem>().Where(p => p.Folder != null).ToList();
                RemoveEmptyFolders = emptyChk != null && emptyChk.IsChecked == true;
                DialogResult = true;
            });
            moveBtn.SetResourceReference(FrameworkElement.StyleProperty, "Primary");
            moveBtn.IsEnabled = false;
            DockPanel.SetDock(moveBtn, Dock.Right);
            actions.Children.Add(moveBtn);
            status = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4, 0, 8, 0) };
            actions.Children.Add(status);
            DockPanel.SetDock(actions, Dock.Bottom);
            dock.Children.Add(actions);

            var listTag = U.SectionTag("Preview list");
            DockPanel.SetDock(listTag, Dock.Top);
            dock.Children.Add(listTag);

            var grid = new GridView();
            grid.Columns.Add(Column("File", "Name", 280));
            if (!flatten) grid.Columns.Add(Column("Resolution", "Info", 110));
            grid.Columns.Add(Column("Now in", "FromText", 220));
            grid.Columns.Add(Column("After the move", "ToText", 280));
            lv = new ListView { View = grid, BorderBrush = Theme.Line };
            dock.Children.Add(lv);

            Closed += (s, e) => { if (cts != null) cts.Cancel(); };
            Scan();
        }

        static CheckBox Option(string text, bool on)
        {
            return new CheckBox { Content = text, IsChecked = on, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 4, 8, 4) };
        }

        static GridViewColumn Column(string title, string bind, double width)
        {
            return new GridViewColumn { Header = title, DisplayMemberBinding = new Binding(bind), Width = width };
        }

        // Builds the preview in the background. Nothing is changed here.
        void Scan()
        {
            if (cts != null) cts.Cancel();
            var mine = new CancellationTokenSource();
            cts = mine;
            var ct = mine.Token;
            moveBtn.IsEnabled = false;
            U.SetLabel(moveBtn, "move", "Move files");
            lv.ItemsSource = null;
            bool deep = flatten || deepChk.IsChecked == true;
            bool mediaOnly = flatten && mediaChk.IsChecked == true;
            bool exact = !flatten && groupBox.SelectedIndex == 1;
            string refusal = Reorg.Refusal(root, deep);
            if (refusal != null) { status.Text = refusal; return; }
            status.Text = "Reading files…";

            var worker = new Thread(() =>
            {
                try
                {
                    var plan = Build(deep, mediaOnly, exact, ct);
                    Dispatcher.BeginInvoke(new Action(() => { if (!ct.IsCancellationRequested) Preview(plan); }));
                }
                catch (OperationCanceledException) { }
                catch (Exception ex)
                {
                    Dispatcher.BeginInvoke(new Action(() => { if (!ct.IsCancellationRequested) status.Text = ex.Message; }));
                }
            }) { IsBackground = true };
            worker.SetApartmentState(ApartmentState.STA);
            worker.Start();
        }

        List<PlanItem> Build(bool deep, bool mediaOnly, bool exact, CancellationToken ct)
        {
            var plan = new List<PlanItem>();
            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var files = Reorg.Files(root, deep, ct);
            string top = Path.GetFullPath(root).TrimEnd('\\');
            if (flatten)
                files = files.Where(f => !string.Equals(f.DirectoryName.TrimEnd('\\'), top, StringComparison.OrdinalIgnoreCase)
                    && (!mediaOnly || U.IsMedia(f.Extension))).ToList();
            else
                files = files.Where(f => U.VideoExt.Contains(f.Extension)).ToList();

            int read = 0;
            DateTime last = DateTime.MinValue;
            foreach (var f in files)
            {
                ct.ThrowIfCancellationRequested();
                var item = new PlanItem { Name = f.Name, Source = f.FullName, FromText = Reorg.Relative(top, f.DirectoryName), Info = "" };
                try { item.Size = f.Length; } catch { }
                string folder = root;
                if (!flatten)
                {
                    read++;
                    if ((DateTime.Now - last).TotalMilliseconds > 300)
                    {
                        last = DateTime.Now;
                        string line = "Reading resolution " + read + " of " + files.Count + "…";
                        Dispatcher.BeginInvoke(new Action(() => { if (!ct.IsCancellationRequested) status.Text = line; }));
                    }
                    int[] wh = null;
                    lock (sizes) sizes.TryGetValue(f.FullName, out wh);
                    if (wh == null && !U.IsOnlineOnly(f.FullName))   // reading an online-only file would download it
                    {
                        int w, h;
                        VideoInfo.TryGetSize(f.FullName, out w, out h);
                        wh = new[] { w, h };
                        lock (sizes) sizes[f.FullName] = wh;
                    }
                    if (wh == null || wh[0] <= 0 || wh[1] <= 0)
                    {
                        item.Info = wh == null ? "online only" : "unknown";
                        item.ToText = "stays where it is";
                        plan.Add(item);
                        continue;
                    }
                    item.Info = wh[0] + " x " + wh[1];
                    string group = exact ? wh[0] + "x" + wh[1] : VideoInfo.Quality(wh[0], wh[1]);
                    folder = Path.Combine(root, group);
                    // organizing the "1080p" folder itself must not create 1080p\1080p
                    if (string.Equals(Path.GetFileName(top), group, StringComparison.OrdinalIgnoreCase)
                        && string.Equals(f.DirectoryName.TrimEnd('\\'), top, StringComparison.OrdinalIgnoreCase)) folder = root;
                    if (string.Equals(f.DirectoryName.TrimEnd('\\'), Path.GetFullPath(folder).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                    {
                        item.ToText = "already there";
                        plan.Add(item);
                        continue;
                    }
                }
                item.Folder = folder;
                string target = Path.Combine(folder, f.Name);
                for (int i = 1; File.Exists(target) || Directory.Exists(target) || taken.Contains(target); i++)
                    target = Path.Combine(folder, Path.GetFileNameWithoutExtension(f.Name) + " (" + i + ")" + f.Extension);
                taken.Add(target);
                item.ToText = Reorg.Relative(top, target);
                plan.Add(item);
            }
            return plan;
        }

        void Preview(List<PlanItem> plan)
        {
            lv.ItemsSource = plan;
            var moving = plan.Where(p => p.Folder != null).ToList();
            int staying = plan.Count - moving.Count;
            int programs = moving.Count(p => p.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || p.Name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase));
            string text = moving.Count == 0 ? "Nothing to move." : moving.Count + " file(s), " + U.Size(moving.Sum(p => p.Size)) + " to move.";
            if (staying > 0) text += "  " + staying + " stay.";
            if (programs > 0) text += "  WARNING: " + programs + " program file(s) included; moving them can stop a program from working.";
            if (moving.Count > 0) text += "  Undo is available until you close ReelSort.";
            status.Text = text;
            U.SetLabel(moveBtn, "move", moving.Count == 0 ? "Move files" : "Move " + moving.Count + " file(s)");
            moveBtn.IsEnabled = moving.Count > 0;
        }
    }

    // ------------------------------------------------------------------ progress bar shown while files move
    public class MoveProgress : Border
    {
        readonly TextBlock text;
        readonly ProgressBar meter;
        readonly Button cancel;
        readonly System.Windows.Threading.DispatcherTimer timer;
        readonly Stopwatch clock = new Stopwatch();
        readonly object gate = new object();
        string verb, name = "";
        int index, count, ticks;
        long total, finished, size, copied;
        volatile bool cancelled;

        public bool Cancelled { get { return cancelled; } }

        public MoveProgress()
        {
            var dock = new DockPanel { Margin = new Thickness(8, 4, 8, 4) };
            cancel = U.Btn("cancel", "Cancel", (s, e) => { cancelled = true; cancel.IsEnabled = false; });
            cancel.Focusable = false;
            DockPanel.SetDock(cancel, Dock.Right);
            dock.Children.Add(cancel);
            var middle = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            text = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 0, 4) };
            meter = new ProgressBar { Height = 10, Minimum = 0, Maximum = 100 };
            middle.Children.Add(text);
            middle.Children.Add(meter);
            dock.Children.Add(middle);
            Child = dock;
            BorderBrush = Theme.Line;
            BorderThickness = new Thickness(0, 1, 0, 0);
            Visibility = Visibility.Collapsed;
            timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
            timer.Tick += (s, e) => Draw();
        }

        // Called on the window's thread. The bar appears only if the job takes more than a moment.
        public void Begin(string action, int items, long bytes)
        {
            lock (gate) { verb = action; count = items; total = bytes; index = 0; finished = size = copied = 0; name = ""; }
            cancelled = false;
            cancel.IsEnabled = true;
            ticks = 0;
            timer.Start();
        }

        public void End()
        {
            timer.Stop();
            Visibility = Visibility.Collapsed;
        }

        // Next, Report and Done are called by the thread doing the work.
        public void Next(string item, long bytes)
        {
            lock (gate) { index++; name = item; size = bytes; copied = 0; clock.Restart(); }
        }

        public void SetTotal(long bytes)
        {
            lock (gate) total = bytes;
        }

        public void Report(long bytes)
        {
            lock (gate) copied = bytes;
        }

        public void Done()
        {
            lock (gate) { finished += size; size = copied = 0; }
        }

        void Draw()
        {
            if (++ticks < 2) return;
            Visibility = Visibility.Visible;
            lock (gate)
            {
                long sent = finished + copied;
                double percent = total > 0 ? 100.0 * sent / total : 100.0 * Math.Max(0, index - 1) / Math.Max(1, count);
                meter.IsIndeterminate = count == 1 && copied == 0;
                meter.Value = Math.Min(100, percent);
                string line = verb + " " + Math.Max(1, index) + " of " + count + ":  " + name;
                if (total > 0) line += "   —   " + U.Size(sent) + " of " + U.Size(total) + " (" + (int)percent + "%)";
                double seconds = clock.Elapsed.TotalSeconds;
                if (copied > 0 && copied < size && seconds > 1)   // a real copy, so a speed means something
                {
                    double speed = copied / seconds;
                    long left = (long)((total - sent) / speed);
                    line += "   " + U.Size((long)speed) + "/s, about " + (left < 60 ? left + " s" : (left / 60) + " min " + (left % 60) + " s") + " left";
                }
                if (cancelled) line = "Cancelling…";
                text.Text = line;
                text.ToolTip = line;
            }
        }
    }

    // ------------------------------------------------------------------ duplicate finder
    public class DupItem : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;
        bool marked;
        public bool IsMarked
        {
            get { return marked; }
            set
            {
                if (marked == value) return;
                marked = value;
                if (PropertyChanged == null) return;
                PropertyChanged(this, new PropertyChangedEventArgs("IsMarked"));
                PropertyChanged(this, new PropertyChangedEventArgs("ActionText"));
            }
        }
        public string ActionText { get { return marked ? "✖ Remove" : "✔ Keep"; } }
        public FileItem File { get; set; }   // for the thumbnail, type icon and guidance card
        public int Group { get; set; }
        public string GroupLabel { get; set; }
        public string Path { get; set; }
        public string Name { get; set; }
        public string Folder { get; set; }
        public long Size { get; set; }
        public DateTime Modified { get; set; }
        public string SizeText { get { return U.Size(Size); } }
        public string ModifiedText { get { return Modified.ToString("yyyy-MM-dd HH:mm"); } }
    }

    public class DupWindow : Window
    {
        MainWindow owner;
        List<FileItem> files;
        List<DupItem> all = new List<DupItem>();
        ListView lv;
        ProgressBar bar;
        TextBlock status;
        CheckBox fullChk;
        Button scanBtn, cancelBtn;
        TextBox destBox;
        Button moveMarkedBtn, recycleMarkedBtn, openBtn, showBtn;
        List<Button> markButtons = new List<Button>();
        CancellationTokenSource cts;
        bool busy, bulkMarking, acting, sampledOnly;
        MoveProgress moving;

        public DupWindow(MainWindow own, List<FileItem> src, string defaultDest)
        {
            owner = own; files = src;
            Owner = own; Title = "Find duplicate files"; Width = 1100; Height = 720;
            FontSize = 12 * Prefs.TextScale;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            var dock = new DockPanel();
            Content = dock;

            Background = Theme.Page;

            // 1. scan
            var top = new WrapPanel { Margin = new Thickness(6) };
            top.Children.Add(U.SectionTag("Scan bar"));
            scanBtn = U.Btn("search", "Scan " + src.Count + " listed files", (s, e) => Scan());
            scanBtn.SetResourceReference(FrameworkElement.StyleProperty, "Primary");
            scanBtn.IsDefault = true;
            top.Children.Add(scanBtn);
            cancelBtn = U.Btn("cancel", "Cancel scan", (s, e) => { if (cts != null) cts.Cancel(); });
            cancelBtn.IsEnabled = false;
            top.Children.Add(cancelBtn);
            fullChk = new CheckBox { Content = "Compare whole files (exact, slower)", IsChecked = true, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0),
                ToolTip = "Off: only samples of each file are compared, so a match is likely but not certain." };
            top.Children.Add(fullChk);
            DockPanel.SetDock(top, Dock.Top);
            dock.Children.Add(top);

            var prog = new DockPanel { Margin = new Thickness(8, 0, 8, 4) };
            bar = new ProgressBar { Height = 8, Minimum = 0, Maximum = 100 };
            DockPanel.SetDock(bar, Dock.Top);
            prog.Children.Add(bar);
            status = new TextBlock { Text = "Step 1: press Scan. Nothing is changed by scanning. Online-only cloud files are skipped.",
                FontSize = 14 * Prefs.TextScale, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) };
            prog.Children.Add(status);
            DockPanel.SetDock(prog, Dock.Top);
            dock.Children.Add(prog);

            moving = new MoveProgress();
            DockPanel.SetDock(moving, Dock.Top);
            dock.Children.Add(moving);

            // 3. act on the marked files (bottom)
            var act2 = new WrapPanel { Margin = new Thickness(6, 0, 6, 6) };
            act2.Children.Add(U.SectionTag("Remove bar"));
            act2.Children.Add(U.Lbl("Move to:"));
            destBox = new TextBox { Width = 360, Text = defaultDest, VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(2) };
            act2.Children.Add(destBox);
            act2.Children.Add(U.Btn("folder", "Browse…", (s, e) =>
            {
                using (var dlg = new System.Windows.Forms.FolderBrowserDialog())
                    if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK) destBox.Text = dlg.SelectedPath;
            }));
            moveMarkedBtn = U.Btn("move", "Move marked", (s, e) => Act(false));
            moveMarkedBtn.SetResourceReference(FrameworkElement.StyleProperty, "Primary");
            act2.Children.Add(moveMarkedBtn);
            recycleMarkedBtn = U.Btn("trash", "Recycle marked", (s, e) => Act(true));
            recycleMarkedBtn.SetResourceReference(FrameworkElement.StyleProperty, "Danger");
            recycleMarkedBtn.Margin = new Thickness(18, 3, 3, 3);
            act2.Children.Add(recycleMarkedBtn);
            DockPanel.SetDock(act2, Dock.Bottom);
            dock.Children.Add(act2);

            // 2. choose what to keep (above the action row)
            var act = new WrapPanel { Margin = new Thickness(6) };
            act.Children.Add(U.SectionTag("Keep bar"));
            act.Children.Add(U.Lbl("In every group, keep the:"));
            markButtons.Add(U.Btn("oldest", "Oldest", (s, e) => MarkBy(g => g.OrderBy(d => d.Modified).First())));
            markButtons.Add(U.Btn("newest", "Newest", (s, e) => MarkBy(g => g.OrderByDescending(d => d.Modified).First())));
            markButtons.Add(U.Btn("short", "Shortest name", (s, e) => MarkBy(g => g.OrderBy(d => d.Name.Length).ThenBy(d => d.Modified).First())));
            markButtons.Add(U.Btn("clear", "Clear marks", (s, e) => { bulkMarking = true; foreach (var d in all) d.IsMarked = false; bulkMarking = false; Summary(); }));
            foreach (var b in markButtons) act.Children.Add(b);
            openBtn = U.Btn("external", "Open", (s, e) => { var d = lv.SelectedItem as DupItem; if (d != null) U.OpenExternal(d.Path); });
            openBtn.Margin = new Thickness(18, 3, 3, 3);
            act.Children.Add(openBtn);
            showBtn = U.Btn("explorer", "Show in Explorer", (s, e) => { var d = lv.SelectedItem as DupItem; if (d != null) U.ShowInExplorer(d.Path); });
            act.Children.Add(showBtn);
            act.Children.Add(new TextBlock { Text = "Space marks or unmarks the selected file.", Foreground = Theme.Muted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) });
            DockPanel.SetDock(act, Dock.Bottom);
            dock.Children.Add(act);

            lv = new ListView { SelectionMode = SelectionMode.Single, Margin = new Thickness(6, 0, 6, 0) };
            var row = new Style(typeof(ListViewItem));
            row.Setters.Add(new Setter(Control.VerticalContentAlignmentProperty, VerticalAlignment.Center));
            row.Setters.Add(new Setter(FrameworkElement.ToolTipProperty, new Binding("File") { Converter = new TipConverter() }));
            row.Setters.Add(new Setter(ToolTipService.ShowDurationProperty, 60000));
            row.Setters.Add(new Setter(ToolTipService.InitialShowDelayProperty, 600));
            var tint = new DataTrigger { Binding = new Binding("IsMarked"), Value = true };
            tint.Setters.Add(new Setter(Control.BackgroundProperty, Theme.Stop));
            row.Triggers.Add(tint);
            lv.ItemContainerStyle = row;

            var gv = new GridView();
            double k = Prefs.TextScale;
            var cf = new FrameworkElementFactory(typeof(CheckBox));
            cf.SetBinding(CheckBox.IsCheckedProperty, new Binding("IsMarked") { Mode = BindingMode.TwoWay });
            gv.Columns.Add(new GridViewColumn { Header = "Mark", CellTemplate = new DataTemplate { VisualTree = cf }, Width = 50 * k });
            gv.Columns.Add(new GridViewColumn { Header = "Result", DisplayMemberBinding = new Binding("ActionText"), Width = 90 * k });
            var holder = new FrameworkElementFactory(typeof(ContentControl));
            holder.SetValue(UIElement.FocusableProperty, false);
            holder.SetValue(ContentControl.ContentTemplateProperty, MainWindow.NameTemplate());
            holder.SetBinding(ContentControl.ContentProperty, new Binding("File"));
            gv.Columns.Add(new GridViewColumn { Header = "Name", CellTemplate = new DataTemplate { VisualTree = holder }, Width = 360 * k });
            gv.Columns.Add(new GridViewColumn { Header = "Size", DisplayMemberBinding = new Binding("SizeText"), Width = 90 * k });
            gv.Columns.Add(new GridViewColumn { Header = "Modified", DisplayMemberBinding = new Binding("ModifiedText"), Width = 125 * k });
            gv.Columns.Add(new GridViewColumn { Header = "Folder", DisplayMemberBinding = new Binding("Folder"), Width = 420 * k });
            lv.View = gv;
            var gs = new GroupStyle();
            var tf = new FrameworkElementFactory(typeof(TextBlock));
            tf.SetBinding(TextBlock.TextProperty, new Binding("Name"));
            tf.SetValue(TextBlock.FontWeightProperty, FontWeights.Bold);
            tf.SetValue(TextBlock.MarginProperty, new Thickness(2, 8, 2, 2));
            gs.HeaderTemplate = new DataTemplate { VisualTree = tf };
            lv.GroupStyle.Add(gs);
            lv.MouseDoubleClick += (s, e) => { var d = lv.SelectedItem as DupItem; if (d != null) U.OpenExternal(d.Path); };
            lv.PreviewKeyDown += (s, e) =>
            {
                var d = lv.SelectedItem as DupItem;
                if (e.Key != Key.Space || d == null || Keyboard.FocusedElement is CheckBox) return;
                if (!e.IsRepeat) d.IsMarked = !d.IsMarked;
                e.Handled = true;
            };
            lv.SelectionChanged += (s, e) => UpdateButtons();
            var resultsTag = U.SectionTag("Results");
            resultsTag.Margin = new Thickness(8, 0, 0, 2);
            DockPanel.SetDock(resultsTag, Dock.Top);
            dock.Children.Add(resultsTag);
            dock.Children.Add(lv);

            PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape && !busy) { Close(); e.Handled = true; }
            };
            Closing += (s, e) =>
            {
                if (acting)
                {
                    e.Cancel = true;
                    MessageBox.Show("Files are still being moved or recycled. Wait for that to finish, or press Cancel first.", "ReelSort");
                    return;
                }
                if (cts != null) cts.Cancel();
            };
            UpdateButtons();
        }

        // Buttons say what they will act on, and are off when there is nothing for them to do.
        void UpdateButtons()
        {
            var marked = all.Where(d => d.IsMarked).ToList();
            string what = marked.Count == 0 ? "marked" : marked.Count + " marked · " + U.Size(marked.Sum(d => d.Size));
            U.SetLabel(moveMarkedBtn, "move", "Move " + what);
            U.SetLabel(recycleMarkedBtn, "trash", "Recycle " + what);
            moveMarkedBtn.IsEnabled = recycleMarkedBtn.IsEnabled = !busy && marked.Count > 0;
            foreach (var b in markButtons) b.IsEnabled = !busy && all.Count > 0;
            openBtn.IsEnabled = showBtn.IsEnabled = lv != null && lv.SelectedItem != null;
        }

        async void Scan()
        {
            if (busy) return;
            busy = true; scanBtn.IsEnabled = false; cancelBtn.IsEnabled = true;
            scanBtn.IsDefault = false;   // so a later Enter does not rescan and lose the marks
            all.Clear(); lv.ItemsSource = null;
            UpdateButtons();
            cts = new CancellationTokenSource();
            var ct = cts.Token;
            bool full = fullChk.IsChecked == true;
            sampledOnly = !full;   // how the results now on screen were matched
            var paths = files.Select(f => f.FullPath).ToList();
            List<List<string>> groups = null;
            try
            {
                groups = await Task.Run(() => Find(paths, full, ct, (msg, pct) =>
                    Dispatcher.BeginInvoke(new Action(() => { status.Text = msg; bar.Value = pct; }))));
            }
            catch (OperationCanceledException) { status.Text = "Scan cancelled."; }
            catch (Exception ex) { status.Text = "Scan failed: " + ex.Message; }
            busy = false; scanBtn.IsEnabled = true; cancelBtn.IsEnabled = false;
            if (groups == null) return;
            bar.Value = 100;

            groups = groups.OrderByDescending(g => new FileInfo(g[0]).Length * (g.Count - 1)).ToList();
            int gi = 0;
            foreach (var g in groups)
            {
                gi++;
                long len = 0; try { len = new FileInfo(g[0]).Length; } catch { }
                string label = "Group " + gi + "  -  " + g.Count + " copies x " + U.Size(len) + "  (wasted: " + U.Size(len * (g.Count - 1)) + ")";
                foreach (var p in g)
                {
                    FileInfo fi; try { fi = new FileInfo(p); } catch { continue; }
                    var item = new DupItem { Group = gi, GroupLabel = label, Path = p, Name = fi.Name, Folder = fi.DirectoryName, Size = len, Modified = fi.LastWriteTime,
                        File = new FileItem { Name = fi.Name, FullPath = p, Size = len, Modified = fi.LastWriteTime, Ext = fi.Extension } };
                    item.PropertyChanged += (s, e) => { if (!bulkMarking) Summary(); };   // keeps "Marked:" current
                    all.Add(item);
                }
            }
            ShowList();
        }

        void ShowList()
        {
            // drop groups that no longer have 2+ members
            var keep = all.GroupBy(d => d.Group).Where(g => g.Count() > 1).SelectMany(g => g).ToList();
            all = keep;
            var lcv = new ListCollectionView(all);
            lcv.GroupDescriptions.Add(new PropertyGroupDescription("GroupLabel"));
            lv.ItemsSource = lcv;
            Summary();
        }

        void Summary()
        {
            int groups = all.Select(d => d.Group).Distinct().Count();
            long wasted = all.GroupBy(d => d.Group).Sum(g => g.First().Size * (g.Count() - 1));
            var marked = all.Where(d => d.IsMarked).ToList();
            status.Text = groups == 0 ? "No duplicates among the files scanned. Press Esc to close."
                : groups + " duplicate group(s), " + all.Count + " files, " + U.Size(wasted) + " reclaimable.   Marked: " + marked.Count + " (" + U.Size(marked.Sum(d => d.Size)) + ")."
                  + (marked.Count == 0 ? "   Step 2: choose which copy to keep." : "");
            UpdateButtons();
        }

        void MarkBy(Func<IEnumerable<DupItem>, DupItem> pick)
        {
            bulkMarking = true;
            foreach (var g in all.GroupBy(d => d.Group))
            {
                var keeper = pick(g);
                foreach (var d in g) d.IsMarked = !object.ReferenceEquals(d, keeper);
            }
            bulkMarking = false;
            Summary();
        }

        async void Act(bool recycle)
        {
            if (busy) return;
            int skipped = 0;
            var todo = new List<DupItem>();
            foreach (var g in all.GroupBy(d => d.Group))
            {
                var m = g.Where(d => d.IsMarked).ToList();
                // never remove every copy, including when a kept copy has vanished since the scan
                if (m.Count == 0) continue;
                if (!g.Any(d => !d.IsMarked && System.IO.File.Exists(d.Path))) { skipped++; continue; }
                todo.AddRange(m);
            }
            if (todo.Count == 0) { MessageBox.Show("Nothing to remove." + (skipped > 0 ? "\nGroups with no kept copy are skipped - at least one copy always stays." : "")); return; }
            string dest = destBox.Text.Trim();
            string msg = (recycle ? "Send " : "Move ") + todo.Count + " file(s) (" + U.Size(todo.Sum(d => d.Size)) + ") " + (recycle ? "to the Recycle Bin?" : "to\n" + dest + " ?");
            if (skipped > 0) msg += "\n\n" + skipped + " group(s) with no kept copy will be skipped.";
            bool risky = todo.Any(d => FileGuide.For(d.File).Level == Safety.Keep);
            if (risky) msg = "WARNING: some of these look like files Windows or a program needs, even though copies exist.\n\n" + msg;
            if (sampledOnly) msg = "CAUTION: these were matched from samples only, not whole files, so some may differ.\nTick \"Compare whole files\" and scan again to be sure.\n\n" + msg;
            if (recycle) msg += "\n\nOn drives without a Recycle Bin, Windows deletes permanently.";
            if (MessageBox.Show(msg, "Confirm", MessageBoxButton.YesNo, risky || recycle ? MessageBoxImage.Warning : MessageBoxImage.Question,
                risky || sampledOnly ? MessageBoxResult.No : MessageBoxResult.Yes) != MessageBoxResult.Yes) return;
            if (!recycle && dest.Length == 0) { MessageBox.Show("Enter a destination folder."); return; }

            owner.StopMedia();
            busy = true;
            acting = true;
            UpdateButtons();
            moving.Begin(recycle ? "Recycling" : "Moving", todo.Count, recycle ? 0 : todo.Sum(d => d.Size));
            Thumbs.Pause();
            var res = await Task.Run(() =>
            {
                var done = new List<DupItem>(); var recs = new List<MoveRec>(); var errs = new List<string>();
                if (!recycle) { try { Directory.CreateDirectory(dest); } catch (Exception ex) { errs.Add(ex.Message); return Tuple.Create(done, recs, errs); } }
                foreach (var d in todo)
                {
                    if (moving.Cancelled) break;
                    moving.Next(d.Name, recycle ? 0 : d.Size);
                    try
                    {
                        if (recycle) U.Recycle(d.Path);
                        else
                        {
                            string target = U.UniquePath(System.IO.Path.Combine(dest, d.Name));
                            U.MoveFile(d.Path, target, moving.Report, () => moving.Cancelled);
                            recs.Add(new MoveRec { From = d.Path, To = target });
                            U.Log(d.Path, target);
                        }
                        done.Add(d);
                    }
                    catch (OperationCanceledException) { break; }
                    catch (Exception ex) { errs.Add(d.Name + ": " + ex.Message); }
                    moving.Done();
                }
                return Tuple.Create(done, recs, errs);
            });
            moving.End();
            Thumbs.Resume();
            busy = false;
            acting = false;
            owner.RegisterMoves(res.Item2);
            if (!recycle) owner.SyncTree(dest);
            foreach (var d in res.Item1) all.Remove(d);
            ShowList();
            if (res.Item3.Count > 0) MessageBox.Show(string.Join("\n", res.Item3.Take(10).ToArray()), "Some files failed");
        }

        // --- scanning ---------------------------------------------------------------
        static List<List<string>> Find(List<string> paths, bool full, CancellationToken ct, Action<string, double> report)
        {
            var bySize = new Dictionary<long, List<string>>();
            foreach (var p in paths)
            {
                ct.ThrowIfCancellationRequested();
                long len;
                try { len = new FileInfo(p).Length; } catch { continue; }
                if (len == 0 || U.IsOnlineOnly(p)) continue;
                List<string> l;
                if (!bySize.TryGetValue(len, out l)) { l = new List<string>(); bySize[len] = l; }
                l.Add(p);
            }
            var sizeGroups = bySize.Where(kv => kv.Value.Count > 1).ToList();
            int total = sizeGroups.Sum(kv => kv.Value.Count), done = 0;
            var quick = new List<List<string>>();
            report("Found " + sizeGroups.Count + " size groups to check…", 2);
            foreach (var kv in sizeGroups)
            {
                var map = new Dictionary<string, List<string>>();
                foreach (var p in kv.Value)
                {
                    ct.ThrowIfCancellationRequested();
                    string h = null;
                    try { h = QuickHash(p, kv.Key); } catch { }
                    done++;
                    if (h != null)
                    {
                        List<string> l;
                        if (!map.TryGetValue(h, out l)) { l = new List<string>(); map[h] = l; }
                        l.Add(p);
                    }
                    if (done % 10 == 0) report("Quick check " + done + " / " + total, 20.0 * done / Math.Max(1, total));
                }
                foreach (var g in map.Values) if (g.Count > 1) quick.Add(g);
            }
            if (!full) { report("Done (sample-based match).", 100); return quick; }

            long totalBytes = 0;
            foreach (var g in quick) foreach (var p in g) { try { totalBytes += new FileInfo(p).Length; } catch { } }
            long processed = 0;
            DateTime last = DateTime.MinValue;
            var result = new List<List<string>>();
            foreach (var g in quick)
            {
                var map = new Dictionary<string, List<string>>();
                foreach (var p in g)
                {
                    ct.ThrowIfCancellationRequested();
                    string h = null;
                    try
                    {
                        h = FullHash(p, ct, n =>
                        {
                            processed += n;
                            if ((DateTime.Now - last).TotalMilliseconds > 300)
                            {
                                last = DateTime.Now;
                                report("Full check " + U.Size(processed) + " / " + U.Size(totalBytes), 20 + 80.0 * processed / Math.Max(1, totalBytes));
                            }
                        });
                    }
                    catch (OperationCanceledException) { throw; }
                    catch { }
                    if (h != null)
                    {
                        List<string> l;
                        if (!map.TryGetValue(h, out l)) { l = new List<string>(); map[h] = l; }
                        l.Add(p);
                    }
                }
                foreach (var m in map.Values) if (m.Count > 1) result.Add(m);
            }
            report("Done.", 100);
            return result;
        }

        // Hashes the first, middle and last 64 KB (or the whole file if it is small).
        static string QuickHash(string p, long len)
        {
            const int C = 65536;
            using (var fs = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, C))
            using (var md5 = MD5.Create())
            {
                var buf = new byte[C];
                if (len <= 3L * C)
                {
                    int r;
                    while ((r = fs.Read(buf, 0, buf.Length)) > 0) md5.TransformBlock(buf, 0, r, null, 0);
                }
                else
                {
                    long[] offs = { 0, len / 2 - C / 2, len - C };
                    foreach (long off in offs)
                    {
                        fs.Seek(off, SeekOrigin.Begin);
                        int got = 0;
                        while (got < C)
                        {
                            int r = fs.Read(buf, got, C - got);
                            if (r <= 0) break;
                            got += r;
                        }
                        md5.TransformBlock(buf, 0, got, null, 0);
                    }
                }
                md5.TransformFinalBlock(new byte[0], 0, 0);
                return BitConverter.ToString(md5.Hash);
            }
        }

        static string FullHash(string p, CancellationToken ct, Action<int> progress)
        {
            using (var fs = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 20))
            using (var sha = SHA256.Create())
            {
                var buf = new byte[1 << 20];
                int r;
                while ((r = fs.Read(buf, 0, buf.Length)) > 0)
                {
                    ct.ThrowIfCancellationRequested();
                    sha.TransformBlock(buf, 0, r, null, 0);
                    progress(r);
                }
                sha.TransformFinalBlock(new byte[0], 0, 0);
                return BitConverter.ToString(sha.Hash);
            }
        }
    }
}
