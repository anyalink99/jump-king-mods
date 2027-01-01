using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using ErikMaths;
using JumpKing;
using JumpKing.API;
using JumpKing.Level;
using JumpKing.Player;
using Microsoft.Xna.Framework;

namespace JKRuntime
{
    // centralized private JumpKing.exe field accessors compiled once via DynamicMethod.
    // eliminates per-tick FieldInfo.GetValue struct boxing and gives GameContract one validation table
    internal static class NativeGameMembers
    {
        private const BindingFlags InstanceNonPublic = BindingFlags.Instance | BindingFlags.NonPublic;
        private const BindingFlags StaticNonPublic = BindingFlags.Static | BindingFlags.NonPublic;

        internal static readonly FieldInfo PlayerJumpStateField = typeof(PlayerEntity).GetField("m_jump_state", InstanceNonPublic);
        internal static readonly FieldInfo JumpTimerField = typeof(JumpState).GetField("m_timer", InstanceNonPublic);
        internal static readonly FieldInfo BodyBehavioursField = typeof(BodyComp).GetField("m_behaviours", InstanceNonPublic);
        internal static readonly FieldInfo LevelScreensField = typeof(LevelManager).GetField("m_screens", StaticNonPublic);
        internal static readonly FieldInfo ScreenHitboxesField = typeof(LevelScreen).GetField("m_hitboxes", InstanceNonPublic);
        internal static readonly FieldInfo SlopeBoxField = typeof(SlopeBlock).GetField("m_box", InstanceNonPublic);
        internal static readonly FieldInfo SlopeTypeField = typeof(SlopeBlock).GetField("m_type", InstanceNonPublic);
        internal static readonly FieldInfo SlopeLinesField = typeof(SlopeBlock).GetField("m_lines", InstanceNonPublic);
        internal static readonly FieldInfo BoxColliderField = typeof(BoxBlock).GetField("m_collider", InstanceNonPublic);
        internal static readonly FieldInfo QuarkColliderField = typeof(QuarkBlock).GetField("m_collider", InstanceNonPublic);
        internal static readonly FieldInfo CameraCurrentScreenField = typeof(Camera).GetField("_current_screen", StaticNonPublic);

        internal static readonly Func<PlayerEntity, JumpState> GetJumpState =
            CompileGetter<PlayerEntity, JumpState>(PlayerJumpStateField);
        internal static readonly Func<JumpState, float> GetJumpTimer =
            CompileGetter<JumpState, float>(JumpTimerField);
        internal static readonly Func<BodyComp, LinkedList<IBodyCompBehaviour>> GetBodyBehaviours =
            CompileGetter<BodyComp, LinkedList<IBodyCompBehaviour>>(BodyBehavioursField);
        internal static readonly Func<LevelScreen[]> GetLoadedScreens =
            CompileStaticGetter<LevelScreen[]>(LevelScreensField);
        internal static readonly Func<LevelScreen, IBlock[]> GetScreenBlocks =
            CompileGetter<LevelScreen, IBlock[]>(ScreenHitboxesField);
        internal static readonly Func<SlopeBlock, Rectangle> GetSlopeBox =
            CompileGetter<SlopeBlock, Rectangle>(SlopeBoxField);
        internal static readonly Action<SlopeBlock, Rectangle> SetSlopeBox =
            CompileSetter<SlopeBlock, Rectangle>(SlopeBoxField);
        internal static readonly Func<SlopeBlock, SlopeType> GetSlopeType =
            CompileGetter<SlopeBlock, SlopeType>(SlopeTypeField);
        internal static readonly Action<SlopeBlock, SlopeType> SetSlopeType =
            CompileSetter<SlopeBlock, SlopeType>(SlopeTypeField);
        internal static readonly Func<SlopeBlock, Line[]> GetSlopeLines =
            CompileGetter<SlopeBlock, Line[]>(SlopeLinesField);
        internal static readonly Action<SlopeBlock, Line[]> SetSlopeLines =
            CompileSetter<SlopeBlock, Line[]>(SlopeLinesField);
        internal static readonly Func<BoxBlock, Rectangle> GetBoxCollider =
            CompileGetter<BoxBlock, Rectangle>(BoxColliderField);
        internal static readonly Func<QuarkBlock, Rectangle> GetQuarkCollider =
            CompileGetter<QuarkBlock, Rectangle>(QuarkColliderField);
        internal static readonly Func<int> GetCurrentScreen =
            CompileStaticGetter<int>(CameraCurrentScreenField);

        internal static bool HasWorldGeometryContract
        {
            get
            {
                return GetLoadedScreens != null
                    && GetScreenBlocks != null
                    && GetSlopeBox != null && SetSlopeBox != null
                    && GetSlopeType != null && SetSlopeType != null
                    && GetSlopeLines != null && SetSlopeLines != null;
            }
        }

        internal static void ValidateCore(List<string> report, ref bool available)
        {
            if (GetJumpState == null)
            { available = false; report.Add("missing: PlayerEntity.m_jump_state : JumpState"); }
            if (GetJumpTimer == null)
            { available = false; report.Add("missing: JumpState.m_timer : Single"); }
            if (typeof(BodyComp).GetMethod("GetBehaviourList", Type.EmptyTypes) == null)
            { available = false; report.Add("missing: BodyComp.GetBehaviourList()"); }
            if (!HasWorldGeometryContract)
                report.Add("warning: native world geometry fields incomplete");
            if (GetCurrentScreen == null)
                report.Add("warning: Camera._current_screen unavailable");
        }

        private static Func<TTarget, TValue> CompileGetter<TTarget, TValue>(FieldInfo field)
        {
            if (field == null || field.IsStatic || field.FieldType != typeof(TValue) || !field.DeclaringType.IsAssignableFrom(typeof(TTarget)))
                return null;
            var method = new DynamicMethod("get_" + field.DeclaringType.Name + "_" + field.Name,
                typeof(TValue), new[] { typeof(TTarget) }, typeof(NativeGameMembers).Module, true);
            var il = method.GetILGenerator();
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Ldfld, field);
            il.Emit(OpCodes.Ret);
            return (Func<TTarget, TValue>)method.CreateDelegate(typeof(Func<TTarget, TValue>));
        }

        private static Action<TTarget, TValue> CompileSetter<TTarget, TValue>(FieldInfo field)
        {
            if (field == null || field.IsStatic || field.FieldType != typeof(TValue) || !field.DeclaringType.IsAssignableFrom(typeof(TTarget)))
                return null;
            var method = new DynamicMethod("set_" + field.DeclaringType.Name + "_" + field.Name,
                typeof(void), new[] { typeof(TTarget), typeof(TValue) }, typeof(NativeGameMembers).Module, true);
            var il = method.GetILGenerator();
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Ldarg_1);
            il.Emit(OpCodes.Stfld, field);
            il.Emit(OpCodes.Ret);
            return (Action<TTarget, TValue>)method.CreateDelegate(typeof(Action<TTarget, TValue>));
        }

        private static Func<TValue> CompileStaticGetter<TValue>(FieldInfo field)
        {
            if (field == null || !field.IsStatic || field.FieldType != typeof(TValue)) return null;
            var method = new DynamicMethod("get_" + field.DeclaringType.Name + "_" + field.Name,
                typeof(TValue), Type.EmptyTypes, typeof(NativeGameMembers).Module, true);
            var il = method.GetILGenerator();
            il.Emit(OpCodes.Ldsfld, field);
            il.Emit(OpCodes.Ret);
            return (Func<TValue>)method.CreateDelegate(typeof(Func<TValue>));
        }
    }
}
