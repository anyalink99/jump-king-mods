using System;
using System.IO;
using System.Linq;
using System.Reflection;

namespace JKRuntime.Compatibility
{
    internal interface ICompatProvider
    {
        string MoreTextOptionsStatus { get; }
        string ConveyorStatus { get; }
        string ManagerStatus { get; }
        string MovingPlatformStatus { get; }
        void ApplyMovingPlatforms();
        void TryInstallMoreTextOptions();
        void TryInstallConveyor();
        void EnsureConveyor();
        void PrepareManager();
        void ApplyManager();
        void ClearManagerWorld();
    }

    // lazy loader for optional foreign-mod shims in sibling JKRuntime.Compat.dll.
    // when none of the target third-party mods are loaded, the compat dll stays off disk
    internal static class CompatBridge
    {
        private const string AssemblyFile = "JKRuntime.Compat.dll";
        private const string EntryType = "JKRuntime.Compatibility.CompatEntry";
        private static readonly string[] TargetAssemblies =
            { "ConveyorBlockMod", "JumpKingManager", "MoreTextOptions", "BoGMod3" };
        private static ICompatProvider provider;
        private static bool probed;

        private static bool HasAssembly(string name)
        {
            return AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name == name);
        }

        private static bool HasAnyTarget()
        {
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                string name = assembly.GetName().Name;
                for (int i = 0; i < TargetAssemblies.Length; i++)
                    if (name == TargetAssemblies[i]) return true;
            }
            return false;
        }

        private static ICompatProvider Resolve(bool requireTarget)
        {
            if (provider != null) return provider;
            if (requireTarget && !HasAnyTarget()) return null;
            if (probed) return null;
            probed = true;
            // test executables may compile compat sources inline alongside core sources
            Type inline = typeof(CompatBridge).Assembly.GetType(EntryType, false);
            if (inline != null)
            {
                provider = (ICompatProvider)Activator.CreateInstance(inline);
                return provider;
            }
            Assembly loaded = AppDomain.CurrentDomain.GetAssemblies()
                .FirstOrDefault(a => a.GetName().Name == "JKRuntime.Compat");
            if (loaded == null)
            {
                string location = typeof(RuntimeApi).Assembly.Location;
                if (string.IsNullOrEmpty(location)) return null;
                string path = Path.Combine(Path.GetDirectoryName(location), AssemblyFile);
                if (!File.Exists(path)) return null;
                loaded = Assembly.LoadFrom(path);
            }
            Type entry = loaded.GetType(EntryType, true);
            provider = (ICompatProvider)Activator.CreateInstance(entry);
            return provider;
        }

        internal static string MoreTextOptionsStatus
        { get { var p = Resolve(true); return p == null ? "Not needed: MoreTextOptions not loaded" : p.MoreTextOptionsStatus; } }
        internal static string ConveyorStatus
        { get { var p = Resolve(true); return p == null ? "Not needed: ConveyorBlockMod not loaded" : p.ConveyorStatus; } }
        internal static string ManagerStatus
        { get { var p = Resolve(true); return p == null ? "Not needed: JumpKingManager not loaded" : p.ManagerStatus; } }
        internal static string MovingPlatformStatus
        { get { var p = Resolve(true); return p == null ? "Not needed: BoGMod3 not loaded" : p.MovingPlatformStatus; } }

        internal static void ApplyMovingPlatforms()
        {
            var p = Resolve(true);
            if (p != null) p.ApplyMovingPlatforms();
        }
        internal static void TryInstallMoreTextOptions()
        {
            var p = Resolve(true);
            if (p != null) p.TryInstallMoreTextOptions();
        }
        internal static void TryInstallConveyor()
        {
            var p = Resolve(true);
            if (p != null) p.TryInstallConveyor();
        }
        internal static void EnsureConveyor()
        {
            if (!HasAssembly("ConveyorBlockMod")) return;
            var p = Resolve(false);
            if (p == null)
                throw new InvalidOperationException("Conveyor compatibility module (" + AssemblyFile + ") is missing; jump replacement refused");
            p.EnsureConveyor();
        }
        internal static void PrepareManager()
        {
            var p = Resolve(true);
            if (p != null) p.PrepareManager();
        }
        internal static void ApplyManager()
        {
            var p = Resolve(true);
            if (p != null) p.ApplyManager();
        }
        internal static void ClearManagerWorld()
        {
            if (provider != null) provider.ClearManagerWorld();
        }
    }
}
