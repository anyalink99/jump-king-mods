using System;
using System.Collections.Generic;
using BehaviorTree;
using JumpKing.MiscEntities.WorldItems;
using LanguageJK;
using Microsoft.Xna.Framework;

namespace JKRuntime.UI
{
    public enum UiMainMenuPlacement
    {
        BeforeExtras,
        Workshop
    }

    public sealed class UiMenuContext
    {
        private readonly object factory;

        internal UiMenuContext(object value)
        {
            factory = value;
        }

        public bool ContinueGame()
        {
            return UIApi.ContinueFromMainMenu(factory);
        }

        public bool Open(IUiPage page)
        {
            return UIApi.Open(page);
        }
    }

    public sealed class UiMainMenuItemDefinition
    {
        public string Id { get; private set; }
        public string Label { get; private set; }
        public UiMainMenuPlacement Placement { get; private set; }
        public int Priority { get; private set; }
        internal Func<object, IBTnode> CreateNode { get; private set; }

        public UiMainMenuItemDefinition(
            string id,
            string label,
            UiMainMenuPlacement placement,
            Func<object, IBTnode> createNode)
            : this(id, label, placement, 0, createNode)
        {
        }

        public UiMainMenuItemDefinition(
            string id,
            string label,
            UiMainMenuPlacement placement,
            int priority,
            Func<object, IBTnode> createNode)
        {
            if (string.IsNullOrWhiteSpace(id))
                throw new ArgumentException("Main menu item id is required", "id");
            if (string.IsNullOrWhiteSpace(label))
                throw new ArgumentException("Main menu item label is required", "label");
            if (createNode == null) throw new ArgumentNullException("createNode");
            Id = id;
            Label = label;
            Placement = placement;
            Priority = priority;
            CreateNode = createNode;
        }

        public static UiMainMenuItemDefinition Page(
            string id,
            string label,
            UiMainMenuPlacement placement,
            int priority,
            Func<UiMenuContext, IUiPage> createPage)
        {
            if (createPage == null) throw new ArgumentNullException("createPage");
            return new UiMainMenuItemDefinition(
                id,
                label,
                placement,
                priority,
                delegate(object factory)
                {
                    IUiPage page = createPage(new UiMenuContext(factory));
                    return page == null ? null : UIApi.CreateMenuPage(factory, page);
                });
        }
    }

    public enum UiPauseMenuPlacement
    {
        BeforeSaveAndExit
    }

    public sealed class UiMenuActionResult
    {
        internal Func<UiMenuActionResult> Poll;
        public bool Succeeded { get; private set; }
        public string FeedbackLabel { get; private set; }
        public float FeedbackDurationSeconds { get; private set; }

        private UiMenuActionResult(
            bool succeeded,
            string feedbackLabel,
            float feedbackDurationSeconds)
        {
            if (feedbackDurationSeconds < 0f
                || float.IsNaN(feedbackDurationSeconds)
                || float.IsInfinity(feedbackDurationSeconds))
                throw new ArgumentOutOfRangeException(
                    "feedbackDurationSeconds");
            if (feedbackDurationSeconds > 0f
                && string.IsNullOrWhiteSpace(feedbackLabel))
                throw new ArgumentException(
                    "Timed feedback requires a label",
                    "feedbackLabel");
            Succeeded = succeeded;
            FeedbackLabel = feedbackLabel ?? string.Empty;
            FeedbackDurationSeconds = feedbackDurationSeconds;
        }

        public static UiMenuActionResult Completed()
        {
            return new UiMenuActionResult(true, string.Empty, 0f);
        }

        public static UiMenuActionResult Completed(
            string feedbackLabel,
            float feedbackDurationSeconds)
        {
            return new UiMenuActionResult(
                true,
                feedbackLabel,
                feedbackDurationSeconds);
        }

        public static UiMenuActionResult Rejected()
        {
            return new UiMenuActionResult(false, string.Empty, 0f);
        }
        /// <summary>Shows a pending label until a memory-only game-thread poll returns a completed/rejected result, null means still pending</summary>
        public static UiMenuActionResult Pending(string label, Func<UiMenuActionResult> poll)
        {
            if (string.IsNullOrWhiteSpace(label) || poll == null) throw new ArgumentException("Pending feedback requires a label and poll");
            return new UiMenuActionResult(true, label, 0f) { Poll = poll };
        }
        public static UiMenuActionResult Rejected(string label, float durationSeconds)
        { return new UiMenuActionResult(false, label, durationSeconds); }
    }

    public sealed class UiPauseMenuItemDefinition
    {
        public string Id { get; private set; }
        public string Label { get; private set; }
        public UiPauseMenuPlacement Placement { get; private set; }
        public int Priority { get; private set; }
        internal Func<object, IBTnode> CreateNode { get; private set; }

        public UiPauseMenuItemDefinition(
            string id,
            string label,
            UiPauseMenuPlacement placement,
            Func<object, IBTnode> createNode)
            : this(id, label, placement, 0, createNode)
        {
        }

        public UiPauseMenuItemDefinition(
            string id,
            string label,
            UiPauseMenuPlacement placement,
            int priority,
            Func<object, IBTnode> createNode)
        {
            if (string.IsNullOrWhiteSpace(id))
                throw new ArgumentException("Pause menu item id is required", "id");
            if (string.IsNullOrWhiteSpace(label))
                throw new ArgumentException("Pause menu item label is required", "label");
            if (createNode == null) throw new ArgumentNullException("createNode");
            Id = id;
            Label = label;
            Placement = placement;
            Priority = priority;
            CreateNode = createNode;
        }

        public static UiPauseMenuItemDefinition Action(
            string id,
            string label,
            UiPauseMenuPlacement placement,
            int priority,
            Func<bool> execute)
        {
            if (execute == null) throw new ArgumentNullException("execute");
            return new UiPauseMenuItemDefinition(
                id,
                label,
                placement,
                priority,
                delegate { return new UiMenuActionNode(execute); });
        }

        public static UiPauseMenuItemDefinition FeedbackAction(
            string id,
            string label,
            UiPauseMenuPlacement placement,
            int priority,
            Func<UiMenuActionResult> execute)
        {
            if (execute == null) throw new ArgumentNullException("execute");
            return new UiPauseMenuItemDefinition(
                id,
                label,
                placement,
                priority,
                delegate { return new UiMenuFeedbackActionNode(execute); });
        }
    }
}
