using System;
using System.Collections.Generic;
using BehaviorTree;
using JumpKing.MiscEntities.WorldItems;
using LanguageJK;
using Microsoft.Xna.Framework;

namespace JKRuntime.UI
{
    public sealed class UiChord
    {
        private readonly int[] buttons;

        public UiChord(params int[] values)
        {
            List<int> normalized = new List<int>();
            foreach (int value in values ?? new int[0])
            {
                if (value < 0 || normalized.Contains(value)) continue;
                normalized.Add(value);
            }
            if (normalized.Count > 2)
                throw new ArgumentException("A binding chord supports at most two buttons", "values");
            buttons = normalized.ToArray();
        }

        public int[] Buttons { get { return (int[])buttons.Clone(); } }
        public bool IsEmpty { get { return buttons.Length == 0; } }

        internal bool IsHeld(int[] pressed)
        {
            if (buttons.Length == 0) return false;
            foreach (int button in buttons)
                if (Array.IndexOf(pressed, button) < 0) return false;
            return true;
        }

        public static UiChord[] FromAlternatives(int[] values)
        {
            List<UiChord> result = new List<UiChord>();
            foreach (int value in values ?? new int[0])
                if (value >= 0) result.Add(new UiChord(value));
            return result.ToArray();
        }

        public static int[] ToAlternatives(UiChord[] chords)
        {
            List<int> result = new List<int>();
            foreach (UiChord chord in chords ?? new UiChord[0])
            {
                int[] values = chord == null ? new int[0] : chord.buttons;
                if (values.Length > 0 && !result.Contains(values[0])) result.Add(values[0]);
            }
            return result.ToArray();
        }
    }

    public sealed class UiBindingDefinition
    {
        public string Id { get; private set; }
        public string Group { get; private set; }
        public string Label { get; private set; }
        public Func<int[]> GetBindings { get; private set; }
        public Action<int[]> SetBindings { get; private set; }
        public Func<UiChord[]> GetChords { get; private set; }
        public Action<UiChord[]> SetChords { get; private set; }
        public bool SupportsChords { get; private set; }
        public Action Reset { get; private set; }
        public UiBindingModeOption Mode { get; set; }

        public UiBindingDefinition(
            string id,
            string group,
            string label,
            Func<int[]> getBindings,
            Action<int[]> setBindings,
            Action reset)
        {
            if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("Binding id is required", "id");
            if (getBindings == null) throw new ArgumentNullException("getBindings");
            if (setBindings == null) throw new ArgumentNullException("setBindings");
            Id = id;
            Group = string.IsNullOrWhiteSpace(group) ? "Mods" : group;
            Label = string.IsNullOrWhiteSpace(label) ? id : label;
            GetBindings = getBindings;
            SetBindings = setBindings;
            GetChords = delegate { return UiChord.FromAlternatives(getBindings()); };
            SetChords = delegate(UiChord[] chords) { setBindings(UiChord.ToAlternatives(chords)); };
            SupportsChords = false;
            Reset = reset ?? delegate { };
        }

        public UiBindingDefinition(
            string id,
            string group,
            string label,
            Func<UiChord[]> getChords,
            Action<UiChord[]> setChords,
            Action reset)
        {
            if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("Binding id is required", "id");
            if (getChords == null) throw new ArgumentNullException("getChords");
            if (setChords == null) throw new ArgumentNullException("setChords");
            Id = id;
            Group = string.IsNullOrWhiteSpace(group) ? "Mods" : group;
            Label = string.IsNullOrWhiteSpace(label) ? id : label;
            GetChords = getChords;
            SetChords = setChords;
            GetBindings = delegate { return UiChord.ToAlternatives(getChords()); };
            SetBindings = delegate(int[] values) { setChords(UiChord.FromAlternatives(values)); };
            SupportsChords = true;
            Reset = reset ?? delegate { };
        }
    }

    public sealed class UiInputActionDefinition
    {
        public string Id { get; private set; }
        public string Label { get; private set; }
        public int Priority { get; private set; }
        public Func<int[]> GetBindings { get; private set; }
        public Func<UiChord[]> GetChords { get; private set; }
        public Func<bool> IsAvailable { get; private set; }
        public Action Execute { get; private set; }


        public UiInputActionDefinition(
            string id,
            string label,
            int priority,
            Func<int[]> getBindings,
            Func<bool> isAvailable,
            Action execute)
        {
            if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("Input action id is required", "id");
            if (getBindings == null) throw new ArgumentNullException("getBindings");
            if (isAvailable == null) throw new ArgumentNullException("isAvailable");
            if (execute == null) throw new ArgumentNullException("execute");
            Id = id;
            Label = string.IsNullOrWhiteSpace(label) ? id : label;
            Priority = priority;
            GetBindings = getBindings;
            GetChords = delegate { return UiChord.FromAlternatives(getBindings()); };
            IsAvailable = isAvailable;
            Execute = execute;
        }

        private UiInputActionDefinition(
            string id,
            string label,
            int priority,
            Func<bool> isAvailable,
            Action execute,
            Func<UiChord[]> getChords)
        {
            if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("Input action id is required", "id");
            if (getChords == null) throw new ArgumentNullException("getChords");
            if (isAvailable == null) throw new ArgumentNullException("isAvailable");
            if (execute == null) throw new ArgumentNullException("execute");
            Id = id;
            Label = string.IsNullOrWhiteSpace(label) ? id : label;
            Priority = priority;
            GetChords = getChords;
            GetBindings = delegate { return UiChord.ToAlternatives(getChords()); };
            IsAvailable = isAvailable;
            Execute = execute;
        }

        public static UiInputActionDefinition FromChords(
            string id,
            string label,
            int priority,
            Func<UiChord[]> getChords,
            Func<bool> isAvailable,
            Action execute)
        {
            return new UiInputActionDefinition(
                id,
                label,
                priority,
                isAvailable,
                execute,
                getChords);
        }
    }

    public sealed class UiDebugActionDefinition
    {
        // optional value actions keep the original constructor for binary
        // compatibility with existing debug registrations
        public Func<string> GetLabel { get; private set; }
        public Action<int> Adjust { get; private set; }
        public string ConfirmLabel { get; private set; }
        public string Id { get; private set; }
        public string Group { get; private set; }
        public string Label { get; private set; }
        public Func<bool> IsAvailable { get; private set; }
        public Action Execute { get; private set; }

        public UiDebugActionDefinition(
            string id,
            string group,
            string label,
            Action execute,
            Func<bool> isAvailable = null)
            : this(id, group, label, execute, isAvailable, null, null, "RUN") { }

        public UiDebugActionDefinition(string id, string group, string label, Action execute,
            Func<bool> isAvailable, Func<string> getLabel, Action<int> adjust, string confirmLabel)
        {
            if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("Debug action id is required", "id");
            if (execute == null) throw new ArgumentNullException("execute");
            Id = id;
            Group = string.IsNullOrWhiteSpace(group) ? "Mods" : group;
            Label = string.IsNullOrWhiteSpace(label) ? id : label;
            Execute = execute;
            IsAvailable = isAvailable ?? delegate { return true; };
            GetLabel = getLabel ?? delegate { return Label; };
            Adjust = adjust;
            ConfirmLabel = string.IsNullOrWhiteSpace(confirmLabel) ? "RUN" : confirmLabel;
        }
    }

    public enum UiAction
    {
        None,
        Cancel,
        Confirm,
        Up,
        Down,
        Left,
        Right,
        Reset,
        Secondary
    }

    public struct UiInput
    {
        public UiAction Action;
        public bool Up;
        public bool Down;
        public bool Left;
        public bool Right;
        public bool Confirm;
        public bool Cancel;
        public bool Secondary;
    }

    public interface IUiPage
    {
        void OnOpen();
        void OnClose();
        void Update(UiInput input, float delta);
        void Draw();
        bool WantsClose { get; }
    }

    public interface IUiPageInputPolicy
    {
        bool HandlesCancel { get; }
    }

    public sealed class UiModalOptions
    {
        public static readonly UiModalOptions Default =
            new UiModalOptions(true);

        public bool DimBackground { get; private set; }

        public UiModalOptions(bool dimBackground)
        {
            DimBackground = dimBackground;
        }
    }
}
