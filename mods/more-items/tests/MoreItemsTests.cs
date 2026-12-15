using System;
using System.Reflection;
using System.Reflection.Emit;
using System.Linq;
using JumpKingJetpack;
using MoreItems;

internal static class MoreItemsTests
{
    private const float Gravity = 0.2571428571428571f;
    private const float FullUpwardSpeed = 8.742857142857142f;
    private static int failures;

    private static int Main()
    {
        TestPooledJetpackTrail();
        TestThrust();
        TestActivation();
        TestAirAnimation();
        TestFlameAnimation();
        TestSoundEnvelope();
        TestAtlas();
        TestPermission();
        TestLateOptionalApiResolution();
        TestMorphSpriteOwnership();
        TestPersistentInventoryModel();
        TestInventoryPreparation();
        TestWorldItemPreparation();
        TestNewRunPickupReset();
        TestItemModuleRegistry();
        TestEquipmentContract();
        TestMapEquipment();
        TestEquipmentHotkeys();
        if (failures != 0)
        {
            Console.Error.WriteLine("More Items tests failed: " + failures);
            return 1;
        }
        Console.WriteLine("[OK] More Items tests");
        return 0;
    }
    private static void TestMapEquipment()
    {
        MapActivation.Register();
        foreach (string id in new[] { "jetpack", "hammer" })
        {
            string mechanic = "more-items." + id;
            int screen = JumpKing.Camera.CurrentScreen;
            JKRuntime.Gameplay.MapMechanics.DeclareScreen(mechanic, screen, JKRuntime.Gameplay.MapMechanicMode.On, "test");
            AssertTrue(MapActivation.Equipment(id, false, false) && MapActivation.Loan(id), "Authored " + id + " loan works without saved enable or owned equipment");
            JKRuntime.Gameplay.MapMechanics.ClearMarkers(mechanic);
            AssertTrue(!MapActivation.Equipment(id, false, false) && !MapActivation.Loan(id), "Leaving authored " + id + " releases the loan");
            JKRuntime.Gameplay.MapMechanics.DeclareScreen(mechanic, screen, JKRuntime.Gameplay.MapMechanicMode.On, "test", "equipment", "owned");
            AssertTrue(!MapActivation.Equipment(id, false, false) && MapActivation.Equipment(id, false, true), "Owned mode retains inventory/equip requirements for " + id);
            JKRuntime.Gameplay.MapMechanics.ClearMarkers(mechanic);
            JKRuntime.Gameplay.MapMechanics.DeclareScreen(mechanic, screen, JKRuntime.Gameplay.MapMechanicMode.Off, "test");
            AssertTrue(!MapActivation.Equipment(id, true, true), "Off denies owned and globally enabled " + id);
            JKRuntime.Gameplay.MapMechanics.ClearMarkers(mechanic);
        }
    }

    private static void TestPooledJetpackTrail()
    {
        const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
        var type=typeof(JetpackFireTrail);var spawn=type.GetMethod("Spawn",flags);var update=type.GetMethod("UpdateParticles",flags);
        var screensField=typeof(JumpKing.Level.LevelManager).GetField("m_screens",BindingFlags.Static|BindingFlags.NonPublic);
        var blocksField=typeof(JumpKing.Level.LevelScreen).GetField("m_hitboxes",flags);
        var old=screensField.GetValue(null);var camera=typeof(JumpKing.Camera).GetField("_current_screen",BindingFlags.Static|BindingFlags.NonPublic);
        if(camera==null)camera=typeof(JumpKing.Camera).GetField("m_current_screen",BindingFlags.Static|BindingFlags.NonPublic);
        object oldCamera=camera==null?null:camera.GetValue(null);
        try
        {
            var screen=(JumpKing.Level.LevelScreen)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(JumpKing.Level.LevelScreen));
            blocksField.SetValue(screen,new JumpKing.Level.IBlock[0]);screensField.SetValue(null,new[]{screen});if(camera!=null)camera.SetValue(null,0);
            using(var preparation=new JKRuntime.RuntimeScope())using(var trail=new JetpackFireTrail(null))
            {
                JKRuntime.Particles.ParticleWorlds.PrepareNative(preparation);trail.SetEnabled(true);
                var pool=type.GetField("particles",flags).GetValue(trail);var poolType=pool.GetType();
                Func<int> count=()=> (int)poolType.GetProperty("Count").GetValue(pool,null);
                for(int i=0;i<200;i++)spawn.Invoke(trail,new object[]{Microsoft.Xna.Framework.Vector2.Zero,Microsoft.Xna.Framework.Vector2.Zero});
                var first=poolType.GetProperty("Item").GetValue(pool,new object[]{0});
                AssertTrue(count()==180&&(int)first.GetType().GetField("Sequence",flags).GetValue(first)==20,"Jetpack pool retains the newest 180 particles in emission order");
                var state=(JKRuntime.Particles.ParticleState)first;var before=state.Position;var velocity=state.Velocity;
                float phase=(float)first.GetType().GetField("Phase",flags).GetValue(first),frequency=(float)first.GetType().GetField("Frequency",flags).GetValue(first);
                const float delta=1f/60;
                velocity.X+=(float)Math.Sin(phase+delta*frequency)*.12f;velocity.Y-=7*delta;velocity.X*=.986f;velocity.Y*=.991f;
                update.Invoke(trail,null);
                AssertTrue(state.Position==before+velocity*delta&&state.Velocity==velocity,"Runtime migration preserves Jetpack turbulence, acceleration and damping");
                for(int i=0;i<100;i++)update.Invoke(trail,null);
                AssertTrue(count()==0,"Jetpack particles retire at their authored lifetimes");
                spawn.Invoke(trail,new object[]{Microsoft.Xna.Framework.Vector2.Zero,Microsoft.Xna.Framework.Vector2.Zero});trail.SetEnabled(false);
                AssertTrue(count()==0,"Disabling Jetpack clears shared engine storage");
                using (var world = new JKRuntime.Particles.ParticleWorld(new JumpKing.Level.IBlock[] {
                    new JumpKing.Level.SlopeBlock(new Microsoft.Xna.Framework.Rectangle(0, 0, 16, 16), JumpKing.Level.SlopeType.TopRight) }))
                {
                    var frame = (JKRuntime.Particles.ParticleCollisionFrame)type.GetField("collision", flags).GetValue(trail);
                    frame.Begin(world, new Microsoft.Xna.Framework.Rectangle(-20, -20, 80, 80));
                    state.Position = new Microsoft.Xna.Framework.Vector2(8, -4); state.Velocity = new Microsoft.Xna.Framework.Vector2(0, 600);
                    type.GetMethod("MoveParticle", flags).Invoke(trail, new[] { first });
                    AssertTrue(state.Position.Y < 4.01f && state.Position.Y > 3.9f && state.Velocity.X > 100,
                        "Jetpack fire reaches the actual diagonal and rebounds along its normal");
                    frame.Clear();
                }
            }
        }
        finally{screensField.SetValue(null,old);if(camera!=null)camera.SetValue(null,oldCamera);}
    }

    private static void TestWorldItemPreparation()
    {
        string root = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "world-items-" + Guid.NewGuid().ToString("N"));
        string directory = System.IO.Path.Combine(root, "props", "more-items"); System.IO.Directory.CreateDirectory(directory);
        string path = System.IO.Path.Combine(directory, "items.xml");
        System.IO.File.WriteAllText(path, "<MoreItems version='1'><Pickup item='fixture' count='1' screen='1' x='2' y='3'/></MoreItems>");
        var data = ItemWorldLoader.Read(root);
        AssertTrue(data.Pickups.Length == 1 && data.Pickups[0].Id == "pickup-0", "Prepared world data preserves stable generated pickup IDs");
        using (var scope = new JKRuntime.RuntimeScope())
        {
            ItemWorldLoader.Prepare(scope, root);
            var field = typeof(ItemWorldLoader).GetField("prepared", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            var ready = (ConsumablePickupFile)field.GetValue(null);
            System.IO.File.WriteAllText(path, "broken after preparation");
            AssertTrue(ready.Pickups.Length == 1, "Attempt preparation retains validated data independently of subsequent disk writes");
        }
        var prepared = typeof(ItemWorldLoader).GetField("prepared", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        AssertTrue(prepared.GetValue(null) == null, "Cancelled attempts release prepared world data");
        foreach (string invalid in new[] {
            "<MoreItems version='2'/>",
            "<MoreItems><Pickup id='same' item='fixture' count='1' screen='1'/><Pickup id='same' item='fixture' count='1' screen='1'/></MoreItems>",
            "<MoreItems><Dispenser id='bad' item='fixture' x='NaN'/></MoreItems>",
            "<!DOCTYPE MoreItems [<!ENTITY x 'bad'>]><MoreItems/>" })
        {
            System.IO.File.WriteAllText(path, invalid); bool rejected = false;
            try { ItemWorldLoader.Read(root); } catch { rejected = true; }
            AssertTrue(rejected, "Invalid world documents reject before any entity is created");
        }
        // flexible placement: root file and MapConfig container
        string flexRoot = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "world-items-flex-" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(flexRoot);
        try
        {
            System.IO.File.WriteAllText(System.IO.Path.Combine(flexRoot, "items.xml"), "<MoreItems version='1'><Pickup id='root-p' item='fixture' count='1' screen='1' x='2' y='3'/></MoreItems>");
            var fromRoot = ItemWorldLoader.Read(flexRoot);
            AssertTrue(fromRoot.Pickups.Length == 1 && fromRoot.Pickups[0].Id == "root-p", "MoreItems config loads from map root");
            System.IO.File.Delete(System.IO.Path.Combine(flexRoot, "items.xml"));
            System.IO.File.WriteAllText(System.IO.Path.Combine(flexRoot, "map-config.xml"), "<MapConfig version='1'><MoreItems version='1'><Pickup id='embed-p' item='fixture' count='1' screen='1' x='2' y='3'/></MoreItems></MapConfig>");
            var fromContainer = ItemWorldLoader.Read(flexRoot);
            AssertTrue(fromContainer.Pickups.Length == 1 && fromContainer.Pickups[0].Id == "embed-p", "MoreItems config loads from MapConfig container");
        }
        finally { if (System.IO.Directory.Exists(flexRoot)) System.IO.Directory.Delete(flexRoot, true); }
        if (false) {
        }
    }

    private static void TestInventoryPreparation()
    {
        const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
        string previousDirectory = Environment.CurrentDirectory;
        string directory = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "inventory-fixture-" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(System.IO.Path.Combine(directory, "Content/Saves"));
        Environment.CurrentDirectory = directory;
        string path = JKRuntime.Settings.NativeSaveFiles.GetPath("Saves", "more_items_inventory.sav");
        var instance = typeof(JumpKing.Game1).GetField("_instance", flags); object oldGame = instance.GetValue(null);
        var game = (JumpKing.Game1)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(JumpKing.Game1));
        GC.SuppressFinalize(game);
        var content = typeof(JumpKing.Game1).GetField("contentManager", flags);
        content.SetValue(game, System.Runtime.Serialization.FormatterServices.GetUninitializedObject(content.FieldType));
        var oldSave = JumpKing.SaveThread.SaveManager.instance;
        var nativeSave = typeof(JumpKing.Game1).Assembly.GetType("JumpKing.SaveThread.SaveLube", true)
            .GetField("_COMBINED_SAVE", flags);
        object oldNativeSave = nativeSave.GetValue(null);
        Func<int, ConsumableSaveDatabase> make = count => new ConsumableSaveDatabase { Version = 1, Saves = new[] {
            new ConsumableSave { Key = "inventory", Items = new[] { new ConsumableStack { Id = "fixture", Count = count } } },
            new ConsumableSave { Key = "vanilla", Collected = new[] { "retained-pickup" } }
        } };
        try
        {
            instance.SetValue(null, game); JumpKing.SaveThread.SaveManager.instance = null;
            var first = make(3); JKRuntime.Settings.AtomicXmlFile.Save(path, first);
            using (var scope = new JKRuntime.RuntimeScope())
            {
                ItemInventory.Prepare(scope);
                AssertTrue(first.Saves[1].Collected.Length == 1, "preparation never resets saved pickups");
                var loadedBefore = typeof(ItemInventory).GetField("loaded", flags).GetValue(null);
                var fileBefore = System.IO.File.ReadAllBytes(path);
                AssertEqual(3, ItemInventory.GetCount("FIXTURE"), "early inventory menu reads the prepared count");
                AssertEqual(0, ItemInventory.GetCount("missing"), "early inventory menu handles absent items");
                AssertTrue(Equals(loadedBefore, typeof(ItemInventory).GetField("loaded", flags).GetValue(null))
                    && (bool)typeof(ItemInventory).GetField("preparedRead", flags).GetValue(null)
                    && System.Linq.Enumerable.SequenceEqual(fileBefore, System.IO.File.ReadAllBytes(path)),
                    "early menu reads preserve preparation, live inventory state and save bytes");
                JKRuntime.Settings.AtomicXmlFile.Save(path, make(7)); ItemInventory.Reload();
                AssertEqual(3, ItemInventory.GetCount("fixture"), "activation consumes the prepared inventory read");
                AssertTrue(ItemInventory.IsCollected("retained-pickup"), "resumed attempt preserves pickup state");
            }
            using (var scope = new JKRuntime.RuntimeScope())
            {
                ItemInventory.Prepare(scope);
                AssertTrue(ItemInventory.Add("fixture", 2), "mutation consumes preparation before changing a previously loaded inventory");
                AssertEqual(9, ItemInventory.GetCount("fixture"), "mutation uses prepared counts instead of stale live counts");
            }
            using (var scope = new JKRuntime.RuntimeScope()) { ItemInventory.Prepare(scope); }
            JKRuntime.Settings.AtomicXmlFile.Save(path, make(9)); ItemInventory.Reload();
            AssertEqual(9, ItemInventory.GetCount("fixture"), "cancelled preparation cannot leak into another attempt");
            AssertTrue(ItemInventory.TryCollect("fixture", 2, "transaction"), "Pickup count and marker commit together");
            var committed = JKRuntime.Settings.AtomicXmlFile.Load<ConsumableSaveDatabase>(path);
            AssertTrue(Array.Exists(committed.Saves, s => s.Key == "inventory" && Array.Exists(s.Items, i => i.Id == "fixture" && i.Count == 11))
                && Array.Exists(committed.Saves, s => s.Key == "vanilla" && Array.IndexOf(s.Collected, "transaction") >= 0), "One durable document contains both pickup changes");
            AssertTrue(!ItemInventory.TryCollect("fixture", 2, "transaction") && ItemInventory.GetCount("fixture") == 11, "A repeated pickup cannot grant twice");
            using (var locked = System.IO.File.Open(path, System.IO.FileMode.Open, System.IO.FileAccess.Read, System.IO.FileShare.None))
                AssertTrue(!ItemInventory.TryCollect("fixture", 2, "retry"), "Storage failure rejects the whole pickup");
            AssertTrue(ItemInventory.GetCount("fixture") == 11 && !ItemInventory.IsCollected("retry"), "Failed pickup restores count and marker in memory");
            AssertTrue(ItemInventory.TryCollect("fixture", 2, "retry"), "A failed pickup can retry after storage recovers");

            int notifications = 0;
            using (MoreItemsApi.SubscribeInventoryChanged(delegate { throw new Exception("Broken third-party listener"); }))
            using (MoreItemsApi.SubscribeInventoryChanged(delegate(string id, int count) { if (id == "fixture" && count == 13) notifications++; }))
                typeof(MoreItemsApi).GetMethod("NotifyInventoryChanged", flags).Invoke(null, new object[] { "fixture" });
            AssertEqual(1, notifications, "An observer failure cannot hide committed data from later observers");

            var pending = ItemInventory.BeginCollect("fixture", 3, "async-pickup");
            AssertTrue(pending != null && ItemInventory.GetCount("fixture") == 13
                && !ItemInventory.IsCollected("async-pickup"), "Queued pickup does not publish uncommitted state");
            WaitForCollection(pending);
            AssertTrue(pending.Succeeded && ItemInventory.GetCount("fixture") == 16
                && ItemInventory.IsCollected("async-pickup"), "Completed pickup publishes count and marker together");
            AssertTrue(ItemInventory.BeginCollect("fixture", 3, "async-pickup") == null, "Completed asynchronous pickup cannot grant twice");
            using (var locked = System.IO.File.Open(path, System.IO.FileMode.Open, System.IO.FileAccess.Read, System.IO.FileShare.None))
            {
                pending = ItemInventory.BeginCollect("fixture", 3, "async-retry");
                WaitForCollection(pending);
                AssertTrue(!pending.Succeeded && ItemInventory.GetCount("fixture") == 16
                    && !ItemInventory.IsCollected("async-retry"), "Background storage failure publishes neither half of a pickup");
            }
            pending = ItemInventory.BeginCollect("fixture", 3, "async-retry");
            ItemInventory.Reload();
            AssertTrue(pending.Finished && pending.Succeeded && ItemInventory.GetCount("fixture") == 19
                && ItemInventory.IsCollected("async-retry"), "Attempt transition drains accepted writes before reading inventory");

            game.contentManager.root = "Content";
            nativeSave.SetValue(null, new JumpKing.SaveThread.CombinedSaveFile {
                player_position = JumpKing.SaveThread.SaveState.GetDefault()
            });
            JumpKing.SaveThread.SaveManager.instance = new JumpKing.SaveThread.SaveManager();
            AssertTrue(JumpKing.SaveThread.SaveManager.instance.IsNewGame, "fixture uses the native fresh-run boundary");
            var beforeReset = System.IO.File.ReadAllBytes(path);
            using (var scope = new JKRuntime.RuntimeScope())
            {
                ItemInventory.Prepare(scope);
                AssertTrue(beforeReset.SequenceEqual(System.IO.File.ReadAllBytes(path)), "preparation never commits a pickup reset");
                using (var locked = System.IO.File.Open(path, System.IO.FileMode.Open, System.IO.FileAccess.Read, System.IO.FileShare.None))
                {
                    ItemInventory.Reload();
                    bool unavailable = false;
                    try { ItemInventory.GetCount("fixture"); } catch (InvalidOperationException) { unavailable = true; }
                    AssertTrue(unavailable, "a failed fresh-run reset keeps inventory unavailable");
                }
            }
            AssertTrue(beforeReset.SequenceEqual(System.IO.File.ReadAllBytes(path)), "failed reset preserves the old inventory");
            ItemInventory.Reload();
            AssertTrue(ItemInventory.GetCount("fixture") == 19 && !ItemInventory.IsCollected("async-retry"),
                "fresh-run reset preserves counts and clears collected pickups");
            committed = JKRuntime.Settings.AtomicXmlFile.Load<ConsumableSaveDatabase>(path);
            AssertTrue(committed.Saves.Single(s => s.Key == "vanilla").Collected.Length == 0,
                "fresh-run reset is durable before inventory becomes available");
            foreach (bool missingWorld in new[] { false, true })
            {
                if (missingWorld)
                {
                    committed.Saves = committed.Saves.Where(s => s.Key != "vanilla").ToArray();
                    JKRuntime.Settings.AtomicXmlFile.Save(path, committed);
                }
                var unchanged = System.IO.File.ReadAllBytes(path);
                using (var scope = new JKRuntime.RuntimeScope())
                {
                    ItemInventory.Prepare(scope);
                    // this path makes the native new-run query fail if an empty inventory asks it
                    game.contentManager.root = "missing-map-fixture";
                    using (var locked = System.IO.File.Open(path, System.IO.FileMode.Open, System.IO.FileAccess.Read, System.IO.FileShare.None))
                    {
                        ItemInventory.Reload();
                        AssertEqual(19, ItemInventory.GetCount("fixture"), "empty pickup state activates without another read or write");
                    }
                    game.contentManager.root = "Content";
                }
                AssertTrue(unchanged.SequenceEqual(System.IO.File.ReadAllBytes(path)), "empty or absent world remains byte-for-byte unchanged");
            }
            var duplicate = make(19);
            duplicate.Saves[1].Collected = new string[0];
            duplicate.Saves = duplicate.Saves.Concat(new[] {
                new ConsumableSave { Key = "VANILLA", Collected = new[] { "hidden-duplicate" } },
                new ConsumableSave { Key = "level:other", Collected = new[] { "other-pickup" } }
            }).ToArray();
            JKRuntime.Settings.AtomicXmlFile.Save(path, duplicate);
            ItemInventory.Reload();
            committed = JKRuntime.Settings.AtomicXmlFile.Load<ConsumableSaveDatabase>(path);
            AssertTrue(committed.Saves.Single(s => s.Key == "vanilla").Collected.Length == 0
                && committed.Saves.Single(s => s.Key == "level:other").Collected.Single() == "other-pickup",
                "fresh-run reset clears duplicate world records and preserves other worlds");
            JKRuntime.Settings.AtomicXmlFile.Save(path, new ConsumableSaveDatabase().GetDefault());
            ItemInventory.Reload();
            committed = JKRuntime.Settings.AtomicXmlFile.Load<ConsumableSaveDatabase>(path);
            AssertTrue(committed.Saves.Any(s => s.Key == "inventory"), "missing inventory is still initialized durably");

            const string newer = "<MoreItemsInventory version=\"999\"><Future>preserve</Future></MoreItemsInventory>";
            System.IO.File.WriteAllText(path, newer); ItemInventory.Reload();
            bool rejected = false;
            try { ItemInventory.GetCount("fixture"); } catch (InvalidOperationException) { rejected = true; }
            AssertTrue(rejected && System.IO.File.ReadAllText(path) == newer, "Unsupported inventory remains unavailable and is never downgraded");
            const string corrupt = "<MoreItemsInventory broken";
            System.IO.File.WriteAllText(path, corrupt); ItemInventory.Reload();
            rejected = false;
            try { ItemInventory.Add("fixture", 1); } catch (InvalidOperationException) { rejected = true; }
            AssertTrue(rejected && System.IO.File.ReadAllText(path) == corrupt, "Corrupt inventory does not pass through native lossy fallback");
        }
        finally
        {
            Environment.CurrentDirectory = previousDirectory;
            JumpKing.SaveThread.SaveManager.instance = oldSave; instance.SetValue(null, oldGame);
            nativeSave.SetValue(null, oldNativeSave);
            typeof(ItemInventory).GetField("loaded", flags).SetValue(null, false);
        }
    }

    private static void WaitForCollection(ItemInventory.PendingCollection pending)
    {
        if (pending == null) throw new Exception("Pickup was not accepted");
        if (!System.Threading.SpinWait.SpinUntil(delegate { return pending.Work.IsCompleted; }, 5000))
            throw new Exception("Pickup writer did not complete");
        ItemInventory.PollCollection(pending);
        AssertTrue(pending.Finished && pending.Candidate == null, "Completed pickup releases its detached snapshot");
    }

    private static void TestThrust()
    {
        float velocity = 4f;
        float first = JetpackPhysics.ApplyThrust(
            velocity,
            Gravity,
            1,
            FullUpwardSpeed);
        AssertTrue(first < velocity, "thrust must start immediately");
        AssertTrue(
            first > velocity - Gravity * 0.1f,
            "thrust must preserve falling momentum");

        float maximum = FullUpwardSpeed
            * JetpackPhysics.MaximumUpwardSpeedScale;
        for (int frame = 1; frame <= 120; frame++)
        {
            velocity = JetpackPhysics.ApplyThrust(
                velocity,
                Gravity,
                frame,
                FullUpwardSpeed);
            AssertTrue(
                velocity >= -maximum - 0.0001f,
                "thrust exceeds its speed cap");
            velocity += Gravity;
        }
    }

    private static void TestActivation()
    {
        JetpackActivationState state = new JetpackActivationState();
        AssertTrue(
            !state.Update(true, true, false, true, true, true),
            "takeoff must not activate thrust");
        state.Update(true, true, false, false, false, false);
        AssertTrue(
            state.Update(true, true, false, true, true, false),
            "a new airborne press must activate thrust");
        AssertEqual(1, state.HeldFrames, "first thrust frame");
        AssertTrue(
            state.Update(true, true, false, true, false, false),
            "holding must sustain thrust");
        state.Stop(false);
        AssertTrue(!state.Active, "a ceiling hit must stop thrust");
        state.Stop(true);
        AssertTrue(
            !state.Update(true, true, false, true, true, false),
            "a Vanilla ceiling hit must block thrust");
        state.Update(true, false, true, false, false, false);
        AssertTrue(
            !state.BlockedUntilLanding,
            "landing must clear the ceiling lock");
    }

    private static void TestAirAnimation()
    {
        JetpackAirAnimation animation = new JetpackAirAnimation();
        AssertTrue(
            animation.Select(-1f) == JetpackAirSprite.Up,
            "ascent sprite");
        AssertTrue(
            animation.Select(1f) == JetpackAirSprite.Fall,
            "descent sprite");
    }

    private static void TestFlameAnimation()
    {
        JetpackFlameAnimation animation = new JetpackFlameAnimation();
        animation.Update(true);
        AssertTrue(animation.Visible, "flame ignition");
        for (int update = 0; update < 20; update++)
        {
            animation.Update(true);
        }
        AssertTrue(
            animation.Phase == JetpackFlamePhase.Sustained,
            "sustained flame");
        for (int update = 0; update < 20; update++)
        {
            animation.Update(false);
        }
        AssertTrue(!animation.Visible, "flame shutdown");
    }

    private static void TestSoundEnvelope()
    {
        JetpackSoundEnvelope envelope = new JetpackSoundEnvelope();
        envelope.Update(true);
        AssertTrue(envelope.Playing, "sound start");
        for (int update = 0;
            update < JetpackSoundEnvelope.FadeUpdates;
            update++)
        {
            envelope.Update(false);
        }
        AssertTrue(!envelope.Playing, "sound stop");
    }

    private static void TestAtlas()
    {
        char[] atlas = JetpackAtlasData.BuildBodyAtlas();
        AssertEqual(
            JetpackAtlasData.Width * JetpackAtlasData.Height,
            atlas.Length,
            "atlas size");
        for (int pose = 0; pose < JetpackAtlasData.RegularPoseCount; pose++)
        {
            AssertTrue(
                JetpackAtlasData.CountPixelsInPose(pose, atlas) > 40,
                "pose coverage");
        }
    }

    private static void TestPermission()
    {
        AssertTrue(HammerLevelPermission.AllowsHammer(new[] { "Unrelated", null, "AllowHammer" }),
            "AllowHammer permits native run eligibility on an author-approved map");
        foreach (string[] tags in new[] { null, new string[0], new[] { "AllowJetpack", "AllowRewinder" },
            new[] { "allowhammer", "AllowHammer ", " AllowHammer", "AllowHammerExtra" } })
            AssertTrue(!HammerLevelPermission.AllowsHammer(tags), "Hammer requires its own exact case-sensitive level tag");
        AssertTrue(
            !JumpKingJetpack.LevelPermission.AllowsJetpack(null),
            "missing tag must reject Jetpack");
        AssertTrue(
            JumpKingJetpack.LevelPermission.AllowsJetpack(new[] { "AllowJetpack" }),
            "AllowJetpack must permit Jetpack");
        AssertTrue(
            !JumpKingJetpack.LevelPermission.AllowsJetpack(
                new[] { "AllowCasualJumping" }),
            "Casual tag must not permit Jetpack");
    }

    private sealed class Form : JKRuntime.Gameplay.IPlayerForm
    {
        public bool Morphed { get { return true; } }
        public bool Attached { get { return true; } }
        public int JumpSequence { get { return 7; } }
        public object Sprite;
        public bool OwnsSprite(object sprite) { return object.ReferenceEquals(Sprite, sprite); }
    }
    private static void TestLateOptionalApiResolution()
    {
        AssertTrue(!JKRuntime.Gameplay.GameFeatures.IsMorphed, "absent form provider");
        using (JKRuntime.Gameplay.GameFeatures.RegisterForm(new Form()))
            AssertTrue(JKRuntime.Gameplay.GameFeatures.IsMorphed && JKRuntime.Gameplay.GameFeatures.FormJumpSequence == 7, "late typed form provider");
        AssertTrue(!JKRuntime.Gameplay.GameFeatures.IsMorphed, "form provider cleanup");
    }

    private static void TestMorphSpriteOwnership()
    {
        object sprite = new object();
        using (JKRuntime.Gameplay.GameFeatures.RegisterForm(new Form { Sprite = sprite }))
        {
            AssertTrue(JKRuntime.Gameplay.GameFeatures.FormOwnsSprite(sprite), "form keeps visual ownership");
            AssertTrue(!JKRuntime.Gameplay.GameFeatures.FormOwnsSprite(new object()), "ordinary sprites remain available to Jetpack");
        }
    }

    private static void TestPersistentInventoryModel()
    {
        ConsumableSaveDatabase database =
            new ConsumableSaveDatabase().GetDefault();
        AssertEqual(1, database.Version,
            "More Items inventory starts at its first release format");
        AssertEqual(0, database.Saves.Length,
            "new inventory database is empty");
    }

    private static void TestNewRunPickupReset()
    {
        ConsumableSave world = new ConsumableSave
        {
            Key = "level:example",
            Collected = new[] { "pickup-a" }
        };
        AssertEqual(1, ItemInventory.GetCollectedForRun(world, false).Length,
            "continued run keeps pickup state");
        AssertEqual(0, ItemInventory.GetCollectedForRun(world, true).Length,
            "new run respawns world pickups");
    }

    private static void TestItemModuleRegistry()
    {
        bool enabled = true;
        int installs = 0;
        int uninstalls = 0;
        const string lifecycleId = "test-lifecycle";
        MoreItemsApi.RegisterModule(new ItemModuleDefinition(
            lifecycleId,
            "Lifecycle Test",
            delegate { return enabled; },
            delegate(bool value) { enabled = value; },
            null,
            delegate { installs++; },
            delegate { uninstalls++; }));
        ItemModuleRegistry.StartRuntime();
        AssertEqual(1, installs,
            "enabled item module installs with More Items runtime");
        enabled = false;
        ItemModuleRegistry.RefreshRuntime(lifecycleId);
        AssertEqual(1, uninstalls,
            "disabled item module uninstalls immediately");
        enabled = true;
        ItemModuleRegistry.RefreshRuntime(lifecycleId);
        AssertEqual(2, installs,
            "re-enabled item module reinstalls immediately");
        ItemModuleRegistry.StopRuntime();
        AssertEqual(2, uninstalls,
            "More Items shutdown uninstalls active item modules");
        MoreItemsApi.UnregisterModule(lifecycleId);

        RewinderDefinition.RegisterModule();
        JetpackDefinition.RegisterModule();
        HammerDefinition.RegisterModule();
        ItemModuleDefinition hammer;
        AssertTrue(MoreItemsApi.TryGetModule(HammerDefinition.Id, out hammer) && hammer.AddSettingsItems == null,
            "Hammer registers as equipment with force controls in Debug Actions, not an Items Settings card");
        ItemModuleDefinition jetpack;
        AssertTrue(MoreItemsApi.TryGetModule(JetpackDefinition.Id, out jetpack),
            "jetpack module is registered");
        AssertTrue(jetpack.AddSettingsItems != null,
            "jetpack module owns its settings card contents");
        ItemModuleDefinition rewinder;
        AssertTrue(MoreItemsApi.TryGetModule(RewinderDefinition.Id, out rewinder),
            "rewinder module is registered");
        AssertTrue(rewinder.AddSettingsItems != null,
            "rewinder module owns its render setting");
        AssertTrue(new MoreItemsSettings().RenderRewind,
            "rewind rendering defaults to enabled");
    }

    private static void TestEquipmentContract()
    {
        ConsumableDefinition equipment = new ConsumableDefinition(
            "test-equipment",
            "Test Equipment",
            string.Empty,
            delegate { return true; },
            null,
            Microsoft.Xna.Framework.Color.White,
            null,
            null,
            null,
            false,
            null,
            delegate { return true; },
            delegate { return false; },
            delegate(bool value) { return value; });
        AssertTrue(equipment.IsEquipment,
            "More Items API exposes persistent equipment explicitly");
        AssertTrue(!equipment.IsUsable,
            "equipment is not represented as an item-use callback");
    }

    private static void TestEquipmentHotkeys()
    {
        const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        string directory = System.IO.Path.GetFullPath(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
            "../../_work/more-items/hotkeys/" + Guid.NewGuid().ToString("N")));
        System.IO.Directory.CreateDirectory(directory);
        string path = System.IO.Path.Combine(directory, "settings.xml");
        var settingsFields = new[] { typeof(SettingsStore).GetField("loaded", flags), typeof(SettingsStore).GetField("file", flags), typeof(SettingsStore).GetField("<Current>k__BackingField", flags) };
        var oldSettings = settingsFields.Select(f => f.GetValue(null)).ToArray();
        var loaded = typeof(ItemInventory).GetField("loaded", flags); var available = typeof(ItemInventory).GetField("available", flags);
        var oldLoaded = loaded.GetValue(null); var oldAvailable = available.GetValue(null);
        var counts = (System.Collections.Generic.Dictionary<string, int>)typeof(ItemInventory).GetField("Counts", flags).GetValue(null);
        const string id = "fixture.equipment-hotkey";
        string actionId = "more-items." + id;
        var playback = typeof(JKRuntime.UI.UiSounds).GetField("TestPlayback", flags);
        var previousPlayback = playback.GetValue(null);
        int equipSounds = 0;
        playback.SetValue(null, new Action<JKRuntime.UI.UiSound>(sound => { if (sound == JKRuntime.UI.UiSound.Equipment) equipSounds++; }));
        try
        {
            var file = new JKRuntime.Settings.SettingsFile<MoreItemsSettings>(path, () => new MoreItemsSettings());
            settingsFields[0].SetValue(null, true); settingsFields[1].SetValue(null, file); settingsFields[2].SetValue(null, file.Value);
            loaded.SetValue(null, true); available.SetValue(null, true);
            bool equipped = false, enabled = true, allowed = true, accepts = true;
            int changes = 0;
            Func<ItemPurpose, ConsumableDefinition> define = purpose => new ConsumableDefinition(id, "Fixture Equipment", "",
                () => allowed, null, Microsoft.Xna.Framework.Color.White, purpose,
                isEnabled: () => enabled, isEquipped: () => equipped,
                setEquipped: value => { if (!accepts) return false; equipped = value; changes++; return true; });
            MoreItemsApi.Register(define(ItemPurpose.Gameplay));
            var binding = JKRuntime.UI.UIApi.GetBindings().Single(b => b.Id == actionId);
            var action = JKRuntime.UI.UIApi.GetInputActions().Single(a => a.Id == actionId);
            AssertTrue(binding.SupportsChords && binding.GetChords().Length == 0, "Every gameplay equipment gets a chord binding, initially unassigned");
            AssertTrue(!action.IsAvailable(), "Unowned equipment has no available hotkey action");
            action.Execute(); AssertTrue(!equipped, "Direct action rechecks ownership before toggling");
            counts[id] = 1;
            action.Execute(); AssertTrue(equipped && changes == 1 && counts[id] == 1, "Hotkey equips without consuming its item stack");
            action.Execute(); AssertTrue(!equipped && changes == 2, "Next press unequips through the same item setter");
            var inventory = JKRuntime.UI.UIApi.GetInventoryItems().Single(i => i.Id == actionId);
            AssertTrue(inventory.SetEquipped(true) && equipped && changes == 3, "Inventory and hotkey share equipment behavior");
            AssertTrue(equipSounds == 3, "Hotkey equip, unequip and Inventory each play one native equipment sound");
            inventory.SetEquipped(true);
            AssertTrue(equipSounds == 3, "Setting the same equipment state is silent");
            enabled = false; AssertTrue(!action.IsAvailable(), "Disabled module blocks the action");
            action.Execute(); AssertTrue(equipped && changes == 3, "Disabled equipment cannot bypass module policy");
            enabled = true; allowed = false; action.Execute(); AssertTrue(equipped && changes == 3, "Item-specific availability also blocks execution");
            allowed = true; accepts = false; action.Execute(); AssertTrue(equipped && changes == 3, "A map-loan or other setter refusal is respected");
            AssertTrue(equipSounds == 3, "Unavailable or rejected equipment changes are silent");
            accepts = true;
            binding.SetChords(new[] { new JKRuntime.UI.UiChord(17, 74), new JKRuntime.UI.UiChord(72) });
            var reloaded = new JKRuntime.Settings.SettingsFile<MoreItemsSettings>(path, () => new MoreItemsSettings());
            AssertTrue(reloaded.Value.KeyBindings[id].Length == 2 && reloaded.Value.KeyBindings[id][0].Buttons.SequenceEqual(new[] { 17, 74 }), "Primary/secondary and chord storage survive reload");
            using (var locked = System.IO.File.Open(path, System.IO.FileMode.Open, System.IO.FileAccess.Read, System.IO.FileShare.None))
            {
                bool failed = false; try { binding.Reset(); } catch (System.IO.IOException) { failed = true; }
                AssertTrue(failed && binding.GetChords().Length == 2, "Failed bind saves preserve the active chords");
            }
            MoreItemsApi.Register(define(ItemPurpose.Gameplay));
            AssertTrue(JKRuntime.UI.UIApi.GetBindings().Count(b => b.Id == actionId) == 1 && MoreItemsApi.GetChords(id).Length == 2, "Re-registration preserves binds without duplicate rows");
            MoreItemsApi.Register(define(ItemPurpose.Decorative));
            AssertTrue(!JKRuntime.UI.UIApi.GetBindings().Any(b => b.Id == actionId) && !JKRuntime.UI.UIApi.GetInputActions().Any(a => a.Id == actionId), "Decorative replacement removes both binding and action");
            inventory = JKRuntime.UI.UIApi.GetInventoryItems().Single(i => i.Id == actionId);
            AssertTrue(inventory.SetEquipped(false) && !equipped, "Decorative equipment remains usable through Inventory");
            MoreItemsApi.Register(define(ItemPurpose.Gameplay));
            AssertTrue(MoreItemsApi.GetChords(id).Length == 2 && MoreItemsApi.GetHotkeyIds().Contains(actionId), "Returning gameplay equipment restores saved binds and joins the Binds page");
            JKRuntime.UI.UIApi.GetBindings().Single(b => b.Id == actionId).Reset();
            AssertTrue(MoreItemsApi.GetChords(id).Length == 0, "Default returns automatically generated bindings to unassigned");
            JetpackDefinition.Register(); HammerDefinition.Register(); RewinderDefinition.Register();
            foreach (string builtin in new[] { "jetpack", "hammer" })
                AssertTrue(JKRuntime.UI.UIApi.GetInputActions().Any(a => a.Id == "more-items." + builtin), "Built-in " + builtin + " uses the generic equipment registration");
            AssertTrue(MoreItemsApi.GetBindings("rewinder").SequenceEqual(new[] { 82 }), "Rewinder retains its existing ID and default R binding");
            MoreItemsApi.Unregister(id);
            AssertTrue(!MoreItemsApi.GetHotkeyIds().Contains(actionId) && !JKRuntime.UI.UIApi.GetInputActions().Any(a => a.Id == actionId), "Unregister removes equipment actions and menu selection");
        }
        finally
        {
            playback.SetValue(null, previousPlayback);
            foreach (string key in new[] { id, "jetpack", "hammer", "rewinder" }) MoreItemsApi.Unregister(key);
            counts.Remove(id); loaded.SetValue(null, oldLoaded); available.SetValue(null, oldAvailable);
            for (int i = 0; i < settingsFields.Length; i++) settingsFields[i].SetValue(null, oldSettings[i]);
        }
    }

    private static Type DefineType(string typeName)
    {
        AssemblyName name = new AssemblyName(
            "OptionalApiTest" + Guid.NewGuid().ToString("N"));
        AssemblyBuilder assembly = AppDomain.CurrentDomain
            .DefineDynamicAssembly(name, AssemblyBuilderAccess.Run);
        ModuleBuilder module = assembly.DefineDynamicModule(name.Name);
        return module.DefineType(
            typeName,
            TypeAttributes.Public).CreateType();
    }

    private static void AssertEqual(int expected, int actual, string name)
    {
        if (expected != actual)
        {
            failures++;
            Console.Error.WriteLine(
                name + ": expected " + expected + ", got " + actual);
        }
    }

    private static void AssertTrue(bool condition, string name)
    {
        if (!condition)
        {
            failures++;
            Console.Error.WriteLine(name);
        }
    }
}
