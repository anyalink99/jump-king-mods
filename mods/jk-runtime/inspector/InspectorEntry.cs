using System.Reflection;
using System.Runtime.InteropServices;
using JumpKing.PauseMenu;
using JKRuntime.UI;

#if !JKRUNTIME_INLINE_INSPECTOR
[assembly: AssemblyTitle("JK Runtime Inspector")]
[assembly: AssemblyDescription("In-game Mod Inspector UI and gimmick session for JK Runtime")]
[assembly: AssemblyProduct("JK Runtime")]
[assembly: ComVisible(false)]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("3.0.0.0")]
#endif

namespace JKRuntime.Inspection
{
    internal sealed class InspectorEntry : IInspectorProvider
    {
        public void PrepareAttempt() { InspectorHost.PrepareAttempt(); }
        public void Activate() { InspectorHost.Activate(); }
        public void FinalizeWorld() { InspectorHost.FinalizeWorld(); }
        public void Stop() { InspectorHost.Stop(); }
        public void ClearWorld() { InspectorBlocks.ClearWorld(); }
        public IUiPage CreatePage(object factory, GuiFormat format, bool pause)
        { return new GimmickPage(factory, format, pause); }
    }
}
