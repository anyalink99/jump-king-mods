using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Threading;

namespace WorldsmithExtension.Studio
{
    internal static class BuildEstimateChecks
    {
        const long MiB = 1024L * 1024;

        static byte[] Png(int side)
        {
            using (var buffer = new MemoryStream())
            using (var image = new Bitmap(side, side))
            {
                image.Save(buffer, System.Drawing.Imaging.ImageFormat.Png);
                return buffer.ToArray();
            }
        }

        static void Reject(Func<long> estimate)
        {
            try { estimate(); throw new Exception("Unbounded media must stop before staging."); }
            catch (InvalidDataException) { }
        }

        internal static void Run(string root)
        {
            string images = Path.Combine(root, "sizing"), overlay = Path.Combine(root, "overlay-size");
            Directory.CreateDirectory(images);
            Directory.CreateDirectory(overlay);
            var map = new MapProject { Root = images, Images = images, Count = 1 };
            var snapshot = new BuildSnapshot();
            var drafts = new Dictionary<string,byte[]>();
            Func<bool,bool,long> bytes = (play,stock) => BuildEstimate.Bytes(map, drafts, snapshot, play, stock, play, CancellationToken.None);
            long empty = bytes(true, true);
            string art = Path.Combine(images, "art.png");
            File.WriteAllBytes(art, Png(512));
            long plain = bytes(true, true);
            if (plain < empty + MiB) throw new Exception("A tiny PNG needs its full RGBA budget.");
            string track = Path.Combine(root, "music.xnb");
            File.WriteAllBytes(track, new byte[256 * 1024]);
            snapshot.Dependencies.Add(new BuildInputs.Dependency { Relative = "audio/background/music.xnb", Origin = track, FromGame = true });
            if (bytes(true, false) - bytes(true, true) < 256 * 1024 || bytes(false, true) != bytes(false, false))
                throw new Exception("Only stock Play skips the installed ambience.");
            snapshot.Dependencies.Clear();

            map.Root = overlay;
            map.Manifest = Path.Combine(root, "project.toml");
            string image = Path.Combine(overlay, "art.png");
            File.WriteAllBytes(image, Png(1024));
            if (bytes(true, true) < empty + 4 * MiB) throw new Exception("Missing provider overlay.");
            drafts[image] = null;
            if (bytes(true, true) >= plain) throw new Exception("Removed art must not reserve a generated XNB.");
            drafts[Path.Combine(overlay, "added.png")] = Png(512);
            if (bytes(true, true) < empty + MiB) throw new Exception("Missing draft output.");
            drafts[image] = new byte[12];
            Reject(() => bytes(true, true));
            drafts.Clear();

            long baseline = bytes(false, false);
            var mp3 = new byte[417 * 64];
            for (int i = 0; i < mp3.Length; i += 417)
            {
                mp3[i] = 0xff; mp3[i + 1] = 0xfb; mp3[i + 2] = 0x90;
            }
            drafts[Path.Combine(overlay, "music.mp3")] = mp3;
            if (bytes(false, false) < baseline + 64 * 1152 * 4) throw new Exception("Missing decoded audio.");
            drafts.Clear();
            string sound = Path.Combine(overlay, "sound.wav");
            byte[] wave = new byte[44 + 32768];
            using (var writer = new BinaryWriter(new MemoryStream(wave)))
            {
                writer.Write(0x46464952); writer.Write(wave.Length - 8); writer.Write(0x45564157);
                writer.Write(0x20746d66); writer.Write(16); writer.Write((short)1); writer.Write((short)1);
                writer.Write(8000); writer.Write(8000); writer.Write((short)1); writer.Write((short)8);
                writer.Write(0x61746164); writer.Write(32768);
            }
            drafts[sound] = wave;
            if (bytes(false, false) < baseline + 2 * wave.Length) throw new Exception("Missing PCM workspace.");
            drafts[sound] = new byte[24];
            Reject(() => bytes(false, false));
            try
            {
                BuildEstimate.Bytes(map, drafts, snapshot, true, true, true, new CancellationToken(true));
                throw new Exception("Cancelled estimate scanned the project.");
            }
            catch (OperationCanceledException) { }
            Console.WriteLine("[OK] Build reservation covers decoded assets, stock audio, overlay replacements and deleted drafts");
        }
    }
}
