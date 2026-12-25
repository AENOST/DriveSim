// Reads the game's own data files (tracks, course, facts) wherever the platform keeps them. On a computer and an iPhone
// they are ordinary files. On Android they stay packed inside the app, and Unity gives a path like
// "jar:file:///data/app/x/base.apk!/assets/tracks/a.json": the app is a zip archive, so the file is read out of it here.
// Not for web builds, where the files must be downloaded first.
using System;
using System.IO;
using System.IO.Compression;

namespace DriveSim.Sim
{
    public static class GameFile
    {
        const string Packed = "jar:file://";

        /// <summary>Splits an Android path into the archive and the file inside it. False for an ordinary path.</summary>
        public static bool Split(string path, out string archive, out string entry)
        {
            archive = entry = null;
            if (path == null || !path.StartsWith(Packed, StringComparison.Ordinal)) return false;
            int cut = path.IndexOf("!/", StringComparison.Ordinal);
            if (cut < 0) return false;
            archive = path.Substring(Packed.Length, cut - Packed.Length);
            entry = path.Substring(cut + 2).Replace('\\', '/');
            return true;
        }

        /// <summary>The whole file as text. Throws IOException if it is missing or cannot be read, like File.ReadAllText.
        /// Safe on another thread.</summary>
        public static string ReadAllText(string path)
        {
            if (!Split(path, out string archive, out string entry)) return File.ReadAllText(path);
            try
            {
                using (var file = File.OpenRead(archive))
                using (var zip = new ZipArchive(file, ZipArchiveMode.Read))
                {
                    var e = zip.GetEntry(entry);
                    if (e == null) throw new FileNotFoundException("Not in the app: " + entry, path);
                    using (var text = new StreamReader(e.Open())) return text.ReadToEnd();
                }
            }
            catch (InvalidDataException ex) { throw new IOException("Could not read the app's files: " + ex.Message, ex); }
        }

        public static bool Exists(string path)
        {
            if (!Split(path, out string archive, out string entry)) return File.Exists(path);
            if (!File.Exists(archive)) return false;
            try
            {
                using (var file = File.OpenRead(archive))
                using (var zip = new ZipArchive(file, ZipArchiveMode.Read)) return zip.GetEntry(entry) != null;
            }
            catch (InvalidDataException) { return false; }
        }

        /// <summary>When the file last changed. Inside an app it is the app's own time: nothing changes until an update.</summary>
        public static DateTime LastWriteTimeUtc(string path)
        {
            return File.GetLastWriteTimeUtc(Split(path, out string archive, out _) ? archive : path);
        }
    }
}
