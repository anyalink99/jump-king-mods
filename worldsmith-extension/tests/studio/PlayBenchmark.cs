using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace WorldsmithExtension.Studio
{
    // a real worker and an empty cache per run. StudioChecks owns the whole disposable session
    internal static class PlayBenchmark
    {
        internal static int Run(string work, string path, string worker, int samples)
        {
            var map = MapProject.Open(path, 1).Project;
            var draft = new Dictionary<string,byte[]>(StringComparer.OrdinalIgnoreCase);
            var watch = new Stopwatch();
            var warm = new List<long>();
            string start = Environment.GetEnvironmentVariable("STUDIO_BENCH_HERE");
            int[] here = String.IsNullOrEmpty(start) ? null : start.Split(',').Select(s => Int32.Parse(s)).ToArray();
            if (here != null && (here.Length != 3 || here[0] < 1 || here[0] > map.Count ||
                here[1] < 0 || here[1] >= 480 || here[2] < 0 || here[2] > 360))
                throw new ArgumentException("Expected STUDIO_BENCH_HERE=room,x,y");
            bool useHere = false;
            string original = null;
            Action<string> trace = line =>
            {
                if (!line.StartsWith("Building ")) Console.WriteLine("{0,6} {1}",watch.ElapsedMilliseconds,line);
            };
            Func<bool,PreparedMap> prepare = play =>
            {
                watch.Restart();
                return PreparedMap.Prepare(map,draft,worker,work,play,useHere ? here[1] : -1,
                    useHere ? here[2] : -1,trace,CancellationToken.None);
            };
            bool ahead = Environment.GetEnvironmentVariable("STUDIO_BENCH_AHEAD") == "1";
            if (ahead && !PlayBatch.CanPrepare(map, CancellationToken.None))
                throw new IOException("Automatic preparation isn't supported for this map.");
            for (int i = 0; i <= samples; i++)
            {
                useHere = here != null && i % 2 != 0;
                map.Screen = useHere ? here[0] : 1;
                watch.Restart();
                using (var result = i == 0 && ahead ? PreparedMap.PrepareChecked(map, draft, worker, work, true, -1, -1,
                    trace, CancellationToken.None, null, true) : prepare(true))
                {
                    if (result == null) throw new IOException("No background test was prepared.");
                    if (result.Reused != (i != 0) || (original != null && original != result.Revision))
                        throw new IOException("Unexpected generation for unchanged Play.");
                    original = result.Revision;
                    if (i > 0) warm.Add(result.ElapsedMs);
                    else
                    {
                        long total = Directory.GetFiles(result.Folder,"*",SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length);
                        Console.WriteLine("COLD {0} ms, {1} staged bytes",result.ElapsedMs,total);
                    }
                }
                if ((i == 0 || i == samples / 2 || i == samples) &&
                    Environment.GetEnvironmentVariable("STUDIO_BENCH_SUBSCRIPTIONS") == "1")
                {
                    watch.Restart();
                    using (var launch = PreparedMap.ForLaunch(map, draft, worker, work, -1, -1, trace, CancellationToken.None))
                    {
                        Console.WriteLine("F5 {0} ms including Steam subscription check, reused={1}", watch.ElapsedMilliseconds, launch.Reused);
                        if (!launch.Reused || launch.Revision != original) throw new IOException("Subscription check changed the prepared map.");
                    }
                }
            }
            warm.Sort();
            Console.WriteLine("WARM n={0} median={1} ms p95={2} ms",samples,
                (warm[(samples-1)/2]+warm[samples/2])/2.0,warm[(int)Math.Ceiling(.95*samples)-1]);
            useHere = false;
            string settings = map.FileAt("level_settings.xml");
            draft[settings] = Encoding.UTF8.GetBytes(Files.Xml(settings).ToString() + "\n  \n");
            using (var edit = prepare(true))
            {
                if (edit.Reused || edit.Revision == original) throw new IOException("Edit did not change revision.");
                Console.WriteLine("EDIT {0} ms",edit.ElapsedMs);
            }
            draft.Clear();
            using (var undo = prepare(true))
            {
                if (!undo.Reused || undo.Revision != original) throw new IOException("Undo lost the previous generation.");
                Console.WriteLine("UNDO {0} ms",undo.ElapsedMs);
            }
            if (ahead)
            {
                string layer = map.FileAt("screens/foreground/fg1.png");
                if (!File.Exists(layer)) layer = map.FileAt("screens/midground/1.png");
                draft[layer] = File.ReadAllBytes(layer);
                draft[map.CollisionPath] = File.ReadAllBytes(map.CollisionPath);
                using (var paint = prepare(true))
                {
                    if (paint.Reused || paint.Revision == original || paint.CopiedBytes > 0)
                        throw new IOException("Expected an isolated image overlay.");
                    Console.WriteLine("PAINT {0} ms", paint.ElapsedMs);
                }
                draft.Clear();
                using (var reset = prepare(true))
                    if (!reset.Reused || reset.Revision != original) throw new IOException("Layer undo lost baseline.");
            }
            if (Environment.GetEnvironmentVariable("STUDIO_VERIFY_DELIVERY") == "1")
            using (var full = prepare(false))
            {
                if (full.Reused || File.Exists(Path.Combine(full.Folder,PlayStage.Marker)))
                    throw new IOException("Play-only files crossed into delivery.");
                BuildReceipt.Validate(full.Source,full.Content);
                foreach (var dep in full.Snapshot.Dependencies)
                    if (!File.Exists(BuildInputs.Inside(full.Content,dep.Relative)))
                        throw new IOException("Incomplete standalone package: " + dep.Relative);
                Console.WriteLine("STANDALONE {0} dependencies checked, {1}",full.Snapshot.Dependencies.Count,full.Revision);
            }
            return 0;
        }
    }
}
