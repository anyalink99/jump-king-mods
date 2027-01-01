using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using JKRuntime;
using JumpKing;
using JumpKing.JKMemory.ManagedAssets;
using JumpKing.JKMemory.ManagedAssets.ThreadLube;
using JumpKing.XnaWrappers;
using Wire = WorldsmithExtension.Live.LiveChannel;

namespace God
{
    public static partial class Entry
    {
        private static StockAmbience ambience;

        // the first LoadAssets already ran. JumpGame calls BeforeLevelLoad before loading screens.
        [JKRuntime.Modules.BeforeLevelLoad]
        public static void RegisterAmbience()
        {
            ambience = null;
            string root;
            if (!TestPath(out root) || !StockAmbience.Staged(root))
                return;
            try
            {
                string game = Path.GetDirectoryName(typeof(Game1).Assembly.Location);
                var stock = StockAmbience.Read(root, game);
                stock.Register(Game1.instance.contentManager.audio, JumpKing.Program.contentThread);
                ambience = stock;
            }
            catch (Exception error)
            {
                Console.WriteLine("[Studio] Stock audio unavailable: " + error.GetBaseException().Message);
                if (ReportAmbience(root, -1))
                    Game1.instance.Exit();
                throw;
            }
            ReportAmbience(root, ambience.Count);
        }

        // Steam can still be launching when Studio disconnects. the stock tracks don't need a live editor
        internal static bool ReportAmbience(string root, int count)
        {
            try
            {
                Guid id;
                if (!TestToken(root, out id)) return false;
                using (var channel = new Wire(id, false))
                {
                    var data = channel.Data;
                    long fingerprint = Wire.Fingerprint(root, data.ReadInt64(Wire.Build));
                    if (!Wire.Fresh(data.ReadInt64(Wire.OwnerTime), 15) ||
                        !Wire.Alive(data.ReadInt32(Wire.HostId), data.ReadInt64(Wire.HostStart)) ||
                        fingerprint != data.ReadInt64(Wire.Identity))
                        return false;
                    data.Write(Wire.StockTracks, count);
                    if (count < 0)
                    {
                        using (var process = Process.GetCurrentProcess())
                        {
                            data.Write(Wire.Start, process.StartTime.ToUniversalTime().Ticks);
                            data.Write(Wire.PeerIdentity, fingerprint);
                            Wire.Diagnostics(data, "Stock ambience unavailable. Check the game files and prepare a new test.");
                            data.Write(Wire.Unsafe, 1);
                            data.Write(Wire.ProcessId, process.Id);
                        }
                    }
                    return true;
                }
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
            catch (System.Threading.WaitHandleCannotBeOpenedException) { return false; }
        }

        internal static void InstallAmbience(RuntimeScope scope, string root)
        {
            var stock = ambience;
            if (stock == null || !stock.Matches(root))
                return;
            scope.Defer(delegate { if (ReferenceEquals(ambience, stock)) ambience = null; });
            // a new world can clear the dictionary between BeforeLevelLoad and OnWorldReady
            stock.Register(Game1.instance.contentManager.audio, JumpKing.Program.contentThread);
            var patches = scope.Own(new OwnedPatches("studio.live.ambience"));
            patches.Add(typeof(JKContentManager.Audio).GetMethod("LoadAmbience", OwnedPatches.Members), postfix: Patch("RestoreAmbience"));
        }

        private static void RestoreAmbience(JKContentManager.Audio __instance)
        {
            var stock = ambience;
            if (stock == null || !stock.Matches(Game1.instance.contentManager.root))
                return;
            stock.Register(__instance, JumpKing.Program.contentThread);
        }
    }

    internal sealed class StockAmbience
    {
        private readonly ConstructorInfo fade;
        private readonly string root;
        private readonly Dictionary<string, string> assets = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private StockAmbience(string path)
        {
            root = Path.GetFullPath(path).TrimEnd('\\', '/');
            var type = typeof(Game1).Assembly.GetType("JumpKing.MiscSystems.FadeAmbience", true);
            fade = type.GetConstructor(OwnedPatches.Members, null, new[] { typeof(IJKSound), typeof(float), typeof(float) }, null);
            if (fade == null) throw new NotSupportedException("Unsupported ambience wrapper.");
        }
        internal int Count { get { return assets.Count; } }
        internal bool Matches(string path)
        {
            return string.Equals(root, Path.GetFullPath(path).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);
        }

        internal static string Manifest(string path)
        {
            return Path.Combine(path, "..", ".studio-ambience");
        }

        internal static bool Staged(string path)
        {
            var content = new DirectoryInfo(path);
            return content.Name.Equals("content", StringComparison.OrdinalIgnoreCase) && content.Parent != null &&
                content.Parent.Name.Equals("play", StringComparison.OrdinalIgnoreCase) &&
                File.Exists(Path.Combine(path, "..", "..", "play-mode")) && File.Exists(Manifest(path));
        }

        internal static StockAmbience Read(string path, string game)
        {
            var stock = new StockAmbience(path);
            var manifest = new FileInfo(Manifest(path));
            if (!manifest.Exists || (manifest.Attributes & FileAttributes.ReparsePoint) != 0 || manifest.Length == 0 || manifest.Length > 65536)
                throw new InvalidDataException("Invalid stock ambience manifest.");
            var folder = new DirectoryInfo(Path.Combine(game, "Content", "audio", "background"));
            if ((folder.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Expected a physical game ambience folder.");
            var files = folder.GetFiles("*.xnb").Where(f => (f.Attributes & FileAttributes.ReparsePoint) == 0)
                .ToDictionary(f => f.Name, StringComparer.OrdinalIgnoreCase);
            foreach (string line in File.ReadAllLines(manifest.FullName, new UTF8Encoding(false, true)))
            {
                FileInfo source;
                // look up an enumerated game file. a map can't supply a path or a subdirectory
                if (!files.TryGetValue(line, out source) || line.Length <= 4 || !line.EndsWith(".xnb", StringComparison.OrdinalIgnoreCase)
                    || line.IndexOf('.') != line.Length - 4 || source.Length == 0 || stock.assets.Count >= 512)
                    throw new InvalidDataException("Unknown or invalid stock ambience entry.");
                stock.assets.Add(Path.GetFileNameWithoutExtension(line), Path.ChangeExtension(source.FullName, null));
            }
            return stock;
        }

        internal void Register(JKContentManager.Audio audio, ContentThread thread)
        {
            foreach (var asset in assets)
            {
                if (audio.Ambience.ContainsKey(asset.Key))
                    continue;
                // same defaults and per-track overrides as Audio.LoadAmbience
                SoundType type = SoundType.Ambience;
                float fadeOut = 0, fadeIn = 0;
                if (audio.AmbienceSaveValues.special_info != null)
                    foreach (var value in audio.AmbienceSaveValues.special_info)
                        if (value.name == asset.Key)
                        {
                            type = value.type;
                            fadeOut = value.fade_out_length;
                            fadeIn = value.fade_in_length;
                        }
                var sound = thread.CreateSound(new ManagedSound(asset.Value, type));
                var wrapper = (IJKSound)fade.Invoke(new object[] { sound, fadeOut, fadeIn });
                audio.Ambience.Add(asset.Key, new JKContentManager.Audio.AmbienceSound { lube = sound, volume_fade = wrapper });
            }
        }
    }
}
