using System;
using System.IO;
using System.IO.Compression;
using DriveSim.Sim;

namespace SimCore.Tests
{
    public static partial class Program
    {
        /// <summary>The game's files read as on a computer and as on Android, where they are packed inside the app.</summary>
        static void GameFileTests(string root)
        {
            Console.WriteLine("Game files");
            string assets = Path.Combine(root, "apps", "unity", "Assets", "StreamingAssets"), dir = Path.Combine(Path.GetTempPath(), "drivesim-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string apk = Path.Combine(dir, "base.apk"); int files = 0, same = 0;
                using (var zip = ZipFile.Open(apk, ZipArchiveMode.Create))
                    foreach (var f in Directory.GetFiles(assets, "*.json", SearchOption.AllDirectories))   // Unity stores some entries packed, some as they are
                        zip.CreateEntryFromFile(f, "assets/" + Path.GetRelativePath(assets, f).Replace('\\', '/'), files++ % 2 == 0 ? CompressionLevel.Fastest : CompressionLevel.NoCompression);
                string packed = "jar:file://" + apk + "!/assets";
                foreach (var f in Directory.GetFiles(assets, "*.json", SearchOption.AllDirectories))
                    if (GameFile.ReadAllText(Path.Combine(packed, Path.GetRelativePath(assets, f))) == GameFile.ReadAllText(f)) same++;
                Ok(files > 0 && same == files, "every data file reads the same from inside an app: " + same + " of " + files);

                string course = Path.Combine(packed, "course", "course.json"), missing = Path.Combine(packed, "course", "no.json");
                Ok(Course.Parse(GameFile.ReadAllText(course), ScenarioList.Parse(GameFile.ReadAllText(Path.Combine(packed, "scenarios", "scenarios.json")))).Steps.Count > 0, "the course loads from inside an app");
                Ok(GameFile.Exists(course) && !GameFile.Exists(missing), "Exists looks inside the app");
                Ok(GameFile.LastWriteTimeUtc(course) == File.GetLastWriteTimeUtc(apk), "a packed file is as old as its app");
                Ok(Fails(missing), "a file missing from the app is an IOException");
                Ok(Fails("jar:file://" + Path.Combine(dir, "gone.apk") + "!/assets/a.json"), "so is a missing app");
                File.WriteAllText(Path.Combine(dir, "bad.apk"), "not a zip");
                string bad = "jar:file://" + Path.Combine(dir, "bad.apk") + "!/assets/a.json";
                Ok(Fails(bad) && !GameFile.Exists(bad), "and a broken one");
                Ok(!GameFile.Split(assets, out _, out _), "an ordinary path is left alone");
            }
            finally { Directory.Delete(dir, true); }
        }

        static bool Fails(string path) { try { GameFile.ReadAllText(path); return false; } catch (IOException) { return true; } }
    }
}
