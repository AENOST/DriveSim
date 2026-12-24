// One reader for the track files. The road (TrackView), the town (TownDressing) and the drive (TrackRunner) all need the
// same track, and reading the big town's 6 MB file is slow, so the last one read is kept. A track is never changed after it
// is read: the simulation keeps its own state.
using System;
using System.Collections.Generic;
using System.IO;
using DriveSim.Sim;
using UnityEngine;

namespace DriveSim.Game
{
    public static class TrackFiles
    {
        static string lastFile; static DateTime lastWritten; static Track last;

        // Android serves StreamingAssets through UnityWebRequest, not File IO - handle that before shipping.
        public static string PathOf(string file) { return Path.Combine(Application.streamingAssetsPath, "tracks", file); }

        /// <summary>The track in this file. Throws TrackFormatException or IOException, like reading it does.</summary>
        public static Track Get(string file)
        {
            string path = PathOf(file); DateTime written = File.GetLastWriteTimeUtc(path);   // written: somebody may edit it in the editor
            if (last != null && lastFile == file && lastWritten == written) return last;
            return Keep(file, written, TrackLoader.Parse(File.ReadAllText(path)));
        }

        /// <summary>Reads the file on another thread, so the screen keeps moving; Get then has it at once. A negative step means:
        /// nothing to do until the next frame. An error is left for Get to find.</summary>
        public static IEnumerator<float> Read(string file)
        {
#if !UNITY_WEBGL || UNITY_EDITOR   // a web page has one thread
            string path = PathOf(file); DateTime written = File.GetLastWriteTimeUtc(path);
            if (last != null && lastFile == file && lastWritten == written) yield break;
            var job = System.Threading.Tasks.Task.Run(() => TrackLoader.Parse(File.ReadAllText(path)));
            while (!job.IsCompleted) yield return -1f;
            if (job.Exception == null) Keep(file, written, job.Result);
#else
            yield break;
#endif
        }

        static Track Keep(string file, DateTime written, Track t) { lastFile = file; lastWritten = written; return last = t; }
    }
}
