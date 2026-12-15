using System.Reflection;
using System.Runtime.InteropServices;

#if !JKRUNTIME_INLINE_COMPAT
[assembly: AssemblyTitle("JK Runtime Compatibility")]
[assembly: AssemblyDescription("Optional third-party mod compatibility adapters for JK Runtime")]
[assembly: AssemblyProduct("JK Runtime")]
[assembly: ComVisible(false)]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("3.0.0.0")]
#endif

namespace JKRuntime.Compatibility
{
    internal sealed class CompatEntry : ICompatProvider
    {
        public string MoreTextOptionsStatus { get { return MoreTextOptionsCompatibility.Status; } }
        public string ConveyorStatus { get { return ConveyorCompatibility.Status; } }
        public string ManagerStatus { get { return JumpKingManagerCompatibility.Status; } }
        public string MovingPlatformStatus { get { return MovingPlatformCompatibility.Status; } }

        public void ApplyMovingPlatforms() { MovingPlatformCompatibility.Apply(); }
        public void TryInstallMoreTextOptions() { MoreTextOptionsCompatibility.TryInstall(); }
        public void TryInstallConveyor() { ConveyorCompatibility.TryInstall(); }
        public void EnsureConveyor() { ConveyorCompatibility.Ensure(); }
        public void PrepareManager() { JumpKingManagerCompatibility.Prepare(); }
        public void ApplyManager() { JumpKingManagerCompatibility.Apply(); }
        public void ClearManagerWorld() { JumpKingManagerCompatibility.ClearWorld(); }
    }
}
