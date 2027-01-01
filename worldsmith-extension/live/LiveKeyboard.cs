using System;
using System.Collections.Generic;
using System.IO.MemoryMappedFiles;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Threading;
using HarmonyLib;
using JKRuntime;
using JKRuntime.Input;
using JumpKing.Controller;
using Microsoft.Xna.Framework.Input;
using Wire = WorldsmithExtension.Live.LiveChannel;

namespace God
{
    public static partial class Entry
    {
        private static void AdaptControl(string type, string method, Action<MethodInfo> apply)
        {
            try
            {
                var target = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(type, false)).FirstOrDefault(t => t != null);
                if (target == null) return;
                var entry = target.GetMethod(method, OwnedPatches.Members);
                if (entry == null) throw new MissingMethodException(type, method);
                apply(entry);
            }
            catch (Exception error)
            {
                Console.WriteLine("[Studio] Control adapter unavailable for " + type + "." + method + ": " + error.GetBaseException().Message);
            }
        }

        private static void InstallControlAdapters(OwnedPatches patches)
        {
            // Runtime's high-rate keyboard worker listens to the game HWND, which is deliberately inactive
            AdaptControl("JKRuntime.Input.ResponsiveInput", "Poll", method =>
            {
                patches.Add(method, prefix: Patch("BeforeFastInput"), transpiler: Patch("FastPoll"));
                current.fastInput = true;
            });
            Action<MethodInfo> input = m => patches.Add(m, transpiler: Patch("PadFocus"));
            Action<MethodInfo> screen = m => patches.Add(m, transpiler: Patch("GameFocus"));
            Action<MethodInfo> keyboard = m =>
            {
                patches.ReplaceCalls(m, typeof(Keyboard).GetMethod("GetState", Type.EmptyTypes), Patch("StudioKeys"), 1);
                input(m);
            };
            AdaptControl("JKRuntime.UI.InputContextLease", "ReadModal", input);
            AdaptControl("JKRuntime.UI.BindingActivation", "get_Available", input);
            AdaptControl("JKRuntime.UI.UiBindingsPage", "Update", input);
            AdaptControl("JKRuntime.UI.UiTextEntryPage", "Update", input);
            AdaptControl("JKRuntime.UI.TextEntryBuffer", "Update", keyboard);
            AdaptControl("MegaMappingExpansion.Construction.SceneProgram", "StepInteractive", keyboard);
            AdaptControl("SmoothCamera.CameraControls", "Update", input);
            AdaptControl("SubframeCharge.SubframePhysics", "AfterNativeUpdate", screen);
            AdaptControl("SubframeCharge.SubframePhysics", "Advance", screen);
            AdaptControl("SubframeCharge.SubframeChargeState", "IsGameActive", screen);
            // a physical release from the parked window can't time or consume a relayed jump
            Action<MethodInfo> physical = m => patches.Add(m, prefix: Patch("PhysicalCharge"));
            bool relayed = false;
            AdaptControl("SubframeCharge.SubframeChargeState", "DrainSampledTransitions", method =>
            {
                patches.Add(method, transpiler: Patch("ChargeEdges"));
                relayed = true;
            });
            if (!relayed) AdaptControl("SubframeCharge.SubframeChargeState", "ConfigureSampler", physical);
            AdaptControl("SubframeCharge.SubframeChargeState", "CanReplayTap", physical);
        }

        // keep SFC's own buffer, timing, eligibility and release checks
        private static IEnumerable<CodeInstruction> ChargeEdges(IEnumerable<CodeInstruction> codes, MethodBase __originalMethod)
        {
            var field = __originalMethod.DeclaringType.GetField("configuredKeyboardBindings", OwnedPatches.Members);
            if (field == null || field.FieldType != typeof(int[][])) throw new NotSupportedException("Unknown SFC keyboard bindings.");
            var dequeue = typeof(IHighRateInput).GetMethod("TryDequeue");
            int count=0;
            foreach (var instruction in codes)
            {
                if (instruction.Calls(dequeue))
                {
                    yield return new CodeInstruction(OpCodes.Ldarg_0);
                    yield return new CodeInstruction(OpCodes.Ldfld,field);
                    instruction.opcode=OpCodes.Call;
                    instruction.operand=Patch("ReadChargeEdge");
                    count++;
                }
                yield return instruction;
            }
            if (count!=1) throw new NotSupportedException("Unexpected SFC input reader.");
        }

        private static bool ReadChargeEdge(IHighRateInput sampler,out JumpInputTransition result,int[][] chords)
        {
            if (current==null || !current.DockOwnsInput) return sampler.TryDequeue(out result);
            // never replay stale physical edges on undock
            JumpInputTransition ignored;
            for (int i=0;i<64 && sampler.TryDequeue(out ignored);i++) {}
            result=default(JumpInputTransition);
            return current.AcceptKeys && current.keyboard.Next(chords,out result);
        }

        private static bool PhysicalCharge(ref bool __result)
        {
            if (current == null || !current.DockOwnsInput) return true;
            __result = false;
            return false;
        }

        public static KeyboardState StudioKeys()
        {
            if (current == null || !current.DockOwnsInput) return Keyboard.GetState();
            return current.AcceptKeys ? current.keyboard.State : new KeyboardState();
        }

        private static void BeforeFastInput()
        {
            if (current != null && current.DockOwnsInput) ReadControls(true);
        }

        public static string PollDevice(IPad pad)
        {
            // only the fast poll needs to treat this as an ordinary sampled pad. keep the saved profile id
            return current != null && current.DockOwnsInput ? "" : pad.GetSaveIdentifier();
        }

        internal static IEnumerable<CodeInstruction> FastPoll(IEnumerable<CodeInstruction> codes)
        {
            int replaced = 0;
            var id = typeof(IPad).GetMethod("GetSaveIdentifier");
            foreach (var instruction in GameFocus(codes))
            {
                if (instruction.Calls(id))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = Patch("PollDevice");
                    replaced++;
                }
                yield return instruction;
            }
            if (replaced != 1) throw new NotSupportedException("Unexpected JK Runtime keyboard poll.");
        }
    }

    internal sealed class LiveKeyboard
    {
        internal static readonly int[] None = new int[0];
        private readonly byte[] sample = new byte[Wire.KeyCount], seen = new byte[Wire.KeyCount];
        private readonly List<int> held = new List<int>(), pressed = new List<int>();
        private int sequence, capture;
        private int[] sustained = None;
        internal int[] Buttons = None;
        internal KeyboardState State
        {
            get
            {
                if (Buttons.Length == 0) return new KeyboardState();
                return new KeyboardState(Array.ConvertAll(Buttons, key => (Keys)key));
            }
        }

        readonly long[] edges = new long[Wire.Slots*2], pendingEdges = new long[Wire.Slots*2];
        readonly bool[] active = new bool[Wire.KeyCount];
        int edgeIndex, edgeHead;
        bool lost, jump;

        internal bool Next(int[][] chords,out JumpInputTransition result)
        {
            if(lost)
            {
                lost=false;
                result=new JumpInputTransition(System.Diagnostics.Stopwatch.GetTimestamp());
                return true;
            }
            while(edgeIndex!=edgeHead)
            {
                int slot=(edgeIndex++ & (Wire.Slots-1))*2;
                long key=edges[slot+1];
                if(key==0 || key<=-Wire.KeyCount || key>=Wire.KeyCount)continue;
                active[(int)Math.Abs(key)]=key>0;
                bool pressed=false;
                foreach(var chord in chords)
                {
                    bool ok=chord.Length!=0;
                    foreach(int k in chord)
                        if(k<=0||k>=active.Length||!active[k]){ok=false;break;}
                    if(ok){pressed=true;break;}
                }
                if(pressed==jump) continue;
                jump=pressed;
                result=new JumpInputTransition(pressed,edges[slot]);
                return true;
            }
            result=default(JumpInputTransition);
            return false;
        }

        internal void Release()
        {
            Buttons = sustained = None;
            if(jump)lost=true;
            jump=false;
            Array.Clear(active,0,active.Length);
            edgeIndex=edgeHead;
        }

        internal void Read(MemoryMappedViewAccessor data)
        {
            Buttons = sustained;
            int seq = data.ReadInt32(Wire.KeySeq);
            if ((seq & 1) != 0 || seq == sequence) return;
            Thread.MemoryBarrier();
            int session = data.ReadInt32(Wire.KeySession);
            data.ReadArray(Wire.KeyState, sample, 0, sample.Length);
            int next=data.ReadInt32(Wire.EdgeHead);
            data.ReadArray(Wire.Edges,pendingEdges,0,pendingEdges.Length);
            Thread.MemoryBarrier();
            if (seq != data.ReadInt32(Wire.KeySeq)) return;
            sequence = seq;
            if (capture != session)
            {
                if (jump) lost=true;
                capture = session;
                jump=false;
                edgeIndex=0;
                Array.Clear(active,0,active.Length);
                Array.Clear(seen, 0, seen.Length);
            }
            Array.Copy(pendingEdges,edges,edges.Length);
            edgeHead=next;
            if(unchecked((uint)(edgeHead-edgeIndex))>Wire.Slots)
            {
                lost=true;
                jump=false;
                Array.Clear(active,0,active.Length);
                edgeIndex=edgeHead;
            }
            held.Clear();
            pressed.Clear();
            for (int code = 1; code < sample.Length; code++)
            {
                bool down = (sample[code] & 1) != 0;
                // a release increments once. a complete tap increments twice and needs one tick
                bool tap = unchecked((byte)(sample[code] - seen[code])) >= 2;
                if (down) held.Add(code);
                if (down || tap) pressed.Add(code);
                seen[code] = sample[code];
            }
            sustained = held.Count == 0 ? None : held.ToArray();
            Buttons = held.Count == pressed.Count ? sustained : pressed.ToArray();
        }
    }
}
