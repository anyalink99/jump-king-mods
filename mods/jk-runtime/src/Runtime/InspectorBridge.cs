using System;
using System.IO;
using System.Linq;
using System.Reflection;
using JumpKing.PauseMenu;
using JKRuntime.UI;

namespace JKRuntime.Inspection
{
    internal interface IInspectorProvider
    {
        void PrepareAttempt();
        void Activate();
        void FinalizeWorld();
        void Stop();
        void ClearWorld();
        IUiPage CreatePage(object factory, GuiFormat format, bool pause);
    }

    // lazy loader for the in-game Mod Inspector UI/session in sibling JKRuntime.Inspector.dll.
    // core block introspection (GimmickBlocks/BlockObservation/GimmickHandlers/GimmickIl) stays in JKRuntime.dll
    internal static class InspectorBridge
    {
        private const string AssemblyFile = "JKRuntime.Inspector.dll";
        private const string EntryType = "JKRuntime.Inspection.InspectorEntry";
        private static IInspectorProvider provider;
        private static bool probed;

        private static bool HasPersistedRules()
        {
            string location = typeof(RuntimeApi).Assembly.Location;
            if (string.IsNullOrEmpty(location)) return false;
            return File.Exists(Path.Combine(Path.GetDirectoryName(location), "JKRuntime.Inspector.xml"));
        }

        private static IInspectorProvider Resolve(bool allowDiskLoad = true)
        {
            if (provider != null) return provider;
            Type inline = typeof(InspectorBridge).Assembly.GetType(EntryType, false);
            if (inline != null)
            {
                provider = (IInspectorProvider)Activator.CreateInstance(inline);
                return provider;
            }
            Assembly loaded = AppDomain.CurrentDomain.GetAssemblies()
                .FirstOrDefault(a => a.GetName().Name == "JKRuntime.Inspector");
            if (loaded != null)
            {
                provider = (IInspectorProvider)Activator.CreateInstance(loaded.GetType(EntryType, true));
                return provider;
            }
            if (!allowDiskLoad || probed) return null;
            probed = true;
            string location = typeof(RuntimeApi).Assembly.Location;
            if (string.IsNullOrEmpty(location)) return null;
            string path = Path.Combine(Path.GetDirectoryName(location), AssemblyFile);
            if (!File.Exists(path)) return null;
            loaded = Assembly.LoadFrom(path);
            provider = (IInspectorProvider)Activator.CreateInstance(loaded.GetType(EntryType, true));
            return provider;
        }

        internal static void Install() { GimmickBlocks.Install(); }

        internal static void PrepareAttempt()
        {
            ClearWorld();
            // don't load the inspector dll on startup unless rules exist or it's already active
            if (provider == null && !HasPersistedRules()) return;
            var p = Resolve(true);
            if (p != null) p.PrepareAttempt();
        }

        internal static void Activate()
        {
            var p = Resolve(false);
            if (p != null) p.Activate();
        }

        internal static void FinalizeWorld()
        {
            var p = Resolve(false);
            if (p != null) p.FinalizeWorld();
        }

        internal static void Stop()
        {
            var p = Resolve(false);
            if (p != null) p.Stop();
        }

        internal static void ClearWorld()
        {
            BlockObservation.Records.Clear();
            var p = Resolve(false);
            if (p != null) p.ClearWorld();
        }

        internal static IUiPage CreatePage(object factory, GuiFormat format, bool pause)
        {
            var p = Resolve();
            return p == null ? null : p.CreatePage(factory, format, pause);
        }
    }
}
