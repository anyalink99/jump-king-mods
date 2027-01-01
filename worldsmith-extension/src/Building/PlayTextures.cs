using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace WorldsmithExtension
{
    // a play worker has a new private destination. publication still uses the installed pipeline
    internal sealed class PlayTextures
    {
        sealed class Item
        {
            public string Input, Output, Relative;
            public bool Native;
        }

        readonly List<Item> pending = new List<Item>();

        internal void Schedule(string file, string xnb, string relative)
        {
            pending.Add(new Item { Input = file, Output = xnb, Relative = relative });
        }

        internal void Finish(Action<string> log)
        {
            if (pending.Count == 0) return;
            log("Preparing " + pending.Count + " changed textures");
            try
            {
                Parallel.ForEach(pending, new ParallelOptions { MaxDegreeOfParallelism = 4 }, item =>
                {
                    try { item.Native = !TryWrite(item.Input, item.Output); }
                    catch (Exception e) { throw new IOException("Can't compile " + item.Relative + ": " + e.Message, e); }
                });
            }
            catch (AggregateException e) { throw e.Flatten().InnerExceptions.First(); }
            foreach (var item in pending.Where(i => i.Native))
                NativeCompiler.NativeTexture(item.Input, item.Output);
            log("Compiled " + pending.Count(i => !i.Native) + " PNG textures directly");
        }

        internal static bool TryWrite(string input, string output)
        {
            using (var stream = File.OpenRead(input))
                return PlayPng.Write(stream, output, null);
        }
    }
}
