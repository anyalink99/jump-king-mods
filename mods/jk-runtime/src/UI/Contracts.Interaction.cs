using System;
using System.Collections.Generic;
using BehaviorTree;
using JumpKing.MiscEntities.WorldItems;
using LanguageJK;
using Microsoft.Xna.Framework;

namespace JKRuntime.UI
{
    public sealed class WorldInteraction
    {
        public string Id { get; private set; }
        public string Label { get; private set; }
        public int Priority { get; private set; }
        public Func<bool> IsAvailable { get; private set; }
        public Action Activate { get; private set; }
        public int Screen { get; private set; }

        public WorldInteraction(string id, string label, int priority, Func<bool> isAvailable, Action activate)
            : this(id, label, priority, 0, isAvailable, activate)
        {
        }

        public WorldInteraction(
            string id,
            string label,
            int priority,
            int screen,
            Func<bool> isAvailable,
            Action activate)
        {
            if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("Interaction id is required", "id");
            if (isAvailable == null) throw new ArgumentNullException("isAvailable");
            if (activate == null) throw new ArgumentNullException("activate");
            Id = id;
            Label = string.IsNullOrWhiteSpace(label) ? "Interact" : label;
            Priority = priority;
            Screen = Math.Max(0, screen);
            IsAvailable = isAvailable;
            Activate = activate;
        }

        public static WorldInteraction ScreenAction(
            string id,
            string label,
            int priority,
            int screen,
            Func<bool> isAvailable,
            Action activate)
        {
            if (screen < 1) throw new ArgumentOutOfRangeException("screen");
            return new WorldInteraction(id, label, priority, screen, isAvailable, activate);
        }

        public static WorldInteraction ScreenPage(
            string id,
            string label,
            int priority,
            int screen,
            Func<bool> isAvailable,
            Func<IUiPage> createPage)
        {
            if (createPage == null) throw new ArgumentNullException("createPage");
            return ScreenAction(
                id,
                label,
                priority,
                screen,
                isAvailable,
                delegate
                {
                    IUiPage page = createPage();
                    if (page != null) UIApi.Open(page);
                });
        }

        public static WorldInteraction Action(
            string id,
            string label,
            int priority,
            Func<bool> isAvailable,
            Action activate)
        {
            return new WorldInteraction(id, label, priority, isAvailable, activate);
        }

        public static WorldInteraction Page(
            string id,
            string label,
            int priority,
            Func<bool> isAvailable,
            Func<IUiPage> createPage)
        {
            if (createPage == null) throw new ArgumentNullException("createPage");
            return new WorldInteraction(
                id,
                label,
                priority,
                isAvailable,
                delegate
                {
                    IUiPage page = createPage();
                    if (page != null) UIApi.Open(page);
                });
        }
    }
}
