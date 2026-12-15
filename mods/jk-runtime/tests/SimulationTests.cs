using System;
using System.Linq;
using System.Threading;
using JKRuntime.Simulation;
using Microsoft.Xna.Framework;

namespace JKRuntime
{
    internal static class SimulationTests
    {
        private static void Check(bool value, string message) { if (!value) throw new Exception(message); }
        private static void Throws(Action action) { try { action(); } catch { return; } throw new Exception("Expected rejection"); }
        private static void Main()
        {
            try
            {
                WindParity(); FirstDivergence();
                InventoryReadCache();
                NativeInventoryReads();
                Console.WriteLine("[OK] Simulation: wind parity, conformance divergence, and native item read cache");
            }
            catch (Exception error) { Console.Error.WriteLine(error); Environment.Exit(1); }
        }
        private static void NativeInventoryReads()
        {
            var save = typeof(JumpKing.Player.BodyComp).Assembly.GetType("JumpKing.SaveThread.SaveLube", true);
            var flags = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
            var field = save.GetField("loaded_objects", flags);
            object oldCache = field.GetValue(null);
            string oldDirectory = System.IO.Directory.GetCurrentDirectory();
            string directory = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "item-cache-" + Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(directory);
            System.IO.Directory.SetCurrentDirectory(directory);
            try
            {
                field.SetValue(null, new System.Collections.Generic.Dictionary<string, object>());
                var inventory = new JumpKing.MiscEntities.WorldItems.Inventory.Inventory().GetDefault();
                inventory.items.Add(new JumpKing.MiscEntities.WorldItems.Inventory.InventoryItem {
                    item = JumpKing.MiscEntities.WorldItems.Items.SnakeRing, count = 1 });
                var property = save.GetProperty("inventory", flags);
                property.SetValue(null, inventory, null);
                save.GetProperty("generalSettings", flags).SetValue(null, new JumpKing.SaveThread.GeneralSettings().GetDefault(), null);
                field.SetValue(null, new System.Collections.Generic.Dictionary<string, object>());
                string inventoryPath = System.IO.Path.Combine(directory, "Content/SavesPerma/inventory.inv");
                byte[] before = System.IO.File.ReadAllBytes(inventoryPath);
                var watch = System.Diagnostics.Stopwatch.StartNew();
                for (int i = 0; i < 100; i++) Check(JumpKing.MiscEntities.WorldItems.Inventory.InventoryManager.HasItem(JumpKing.MiscEntities.WorldItems.Items.SnakeRing), "Native disk inventory read");
                watch.Stop(); double uncached = watch.Elapsed.TotalMilliseconds;
                NativeItemReadCache.Ensure();
                watch.Restart();
                for (int i = 0; i < 100; i++) Check(JumpKing.MiscEntities.WorldItems.Inventory.InventoryManager.HasItem(JumpKing.MiscEntities.WorldItems.Items.SnakeRing), "Cached native inventory result unchanged");
                watch.Stop();
                Check(before.SequenceEqual(System.IO.File.ReadAllBytes(inventoryPath)), "Priming never writes inventory");
                inventory.items.Clear(); property.SetValue(null, inventory, null);
                NativeItemReadCache.Ensure();
                Check(!JumpKing.MiscEntities.WorldItems.Inventory.InventoryManager.HasItem(JumpKing.MiscEntities.WorldItems.Items.SnakeRing), "Native inventory writes remain authoritative");
                field.SetValue(null, new System.Collections.Generic.Dictionary<string, object>());
                NativeItemReadCache.Ensure();
                Check(!JumpKing.MiscEntities.WorldItems.Inventory.InventoryManager.HasItem(JumpKing.MiscEntities.WorldItems.Items.SnakeRing), "Restart reloads the new native inventory");
                Console.WriteLine("[PERF] 100 actual native inventory reads: disk=" + uncached.ToString("F3") + " ms, primed=" + watch.Elapsed.TotalMilliseconds.ToString("F3") + " ms");
            }
            finally { field.SetValue(null, oldCache); System.IO.Directory.SetCurrentDirectory(oldDirectory); }
        }
        private static void InventoryReadCache()
        {
            var cache = new System.Collections.Generic.Dictionary<string, object>();
            int reads = 0;
            object current = new object();
            Func<object> read = () => { reads++; return current; };
            for (int i=0;i<1000;i++) NativeItemReadCache.WarmMissing(cache,"inventory",read);
            Check(reads==1 && ReferenceEquals(cache["inventory"],current),"Cold inventory was read repeatedly");
            object equipped = new object(); cache["inventory"] = equipped;
            NativeItemReadCache.WarmMissing(cache,"inventory",read);
            Check(reads==1 && ReferenceEquals(cache["inventory"],equipped),"Native equipment update overwritten");
            cache.Clear(); current = new object();
            NativeItemReadCache.WarmMissing(cache,"inventory",read);
            Check(reads==2 && ReferenceEquals(cache["inventory"],current),"Cleared cache retained old inventory");
            cache = new System.Collections.Generic.Dictionary<string, object>(); current = new object();
            NativeItemReadCache.WarmMissing(cache,"inventory",read);
            Check(reads==3 && ReferenceEquals(cache["inventory"],current),"Restart retained old cache");
            NativeItemReadCache.WarmMissing(cache,"new-folder/inventory",read);
            Check(reads==4,"Save-folder change reused old data");
            NativeItemReadCache.WarmMissing(cache,"settings",() => { cache["settings"]=equipped; return current; });
            Check(ReferenceEquals(cache["settings"],equipped),"Read callback update overwritten");
            Throws(() => NativeItemReadCache.WarmMissing(cache,"failed",() => { throw new Exception("read failed"); }));
            Check(!cache.ContainsKey("failed"),"Failed read polluted cache");
            Console.WriteLine("[OK] Native item read cache: one cold read; existing values, equipment writes, clear/restart, paths and failures preserved");
        }
        private static void WindParity()
        {
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic
                | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Instance;
            var assembly = typeof(JumpKing.Game1).Assembly;
            var managerType = assembly.GetType("JumpKing.MiscSystems.Achievements.AchievementManager", true);
            var statsType = assembly.GetType("JumpKing.MiscSystems.Achievements.PlayerStats", true);
            var managerField = managerType.GetField("instance", flags);
            var gameField = typeof(JumpKing.Game1).GetField("_instance", flags);
            var screensField = typeof(JumpKing.Level.LevelManager).GetField("m_screens", flags);
            var screenField = typeof(JumpKing.Camera).GetField("_current_screen", flags);
            var totalField = typeof(JumpKing.Level.LevelManager).GetField("_total_screens", flags);
            var fields = new[] { managerField, gameField, screensField, screenField, totalField };
            var saved = fields.Select(f => f.GetValue(null)).ToArray();
            try
            {
                var game = (JumpKing.Game1)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(JumpKing.Game1));
                var manager = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(managerType);
                managerField.SetValue(null, manager); gameField.SetValue(null, game); screenField.SetValue(null, 0); totalField.SetValue(null, 1);
                int cases = 0;
                foreach (long clockTicks in new long[] { 166667, 170000 })
                foreach (bool enabled in new[] { false, true })
                foreach (float intensity in new[] { 0f, 1f, 8f, 16f })
                foreach (bool? direction in new bool?[] { null, false, true })
                {
                    // the public setter notifies the graphics platform, this
                    // headless fixture only supplies the getter's clock field
                    typeof(Microsoft.Xna.Framework.Game).GetField("_targetElapsedTime", flags).SetValue(game, TimeSpan.FromTicks(clockTicks));
                    screensField.SetValue(null, new[] { new JumpKing.Level.LevelScreen(0, new JumpKing.Level.IBlock[0],
                        new JumpKing.Level.LevelScreen.Graphics(), enabled, new JumpKing.Level.TeleportLink[0], intensity, direction) });
                    for (int ticks = 0; ticks < 2500; ticks += 7)
                    {
                        var stats = Activator.CreateInstance(statsType); statsType.GetField("_ticks", flags).SetValue(stats, ticks);
                        managerType.GetField("m_all_time_stats", flags).SetValue(manager, stats);
                        float actual = JumpKing.WindManager.CurrentVelocityRaw;
                        float predicted = NativeWind.Velocity(ticks, game.TargetElapsedTime.TotalSeconds, 0, enabled, intensity, direction);
                        Check(actual == predicted, "Native wind mismatch at tick " + ticks); cases++;
                    }
                }
                Console.WriteLine("[OK] " + cases + " exact installed-game wind comparisons: clock rounding, reversals, intensity and fixed direction");
            }
            finally { for (int i = 0; i < fields.Length; i++) fields[i].SetValue(null, saved[i]); }
        }
        private static void FirstDivergence()
        {
            int reference = 0, candidate = 0;
            var result = SimulationConformance.Compare("intentional mismatch fixture", Enumerable.Repeat(new SimulationInput(1, false), 10),
                () => new System.Collections.Generic.SortedDictionary<string, string> { { "x", reference.ToString() } },
                () => new System.Collections.Generic.SortedDictionary<string, string> { { "x", candidate.ToString() } },
                input => reference++, input => candidate += candidate == 3 ? 2 : 1);
            Check(!result.Matches && result.Tick == 4 && result.Differences.Length == 1 && result.Differences[0].Contains("x: expected=4; actual=5"), "First divergent tick/field lost");
            Check(reference == 4, "Conformance continued after mismatch");
        }
    }
}
