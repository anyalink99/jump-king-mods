using System;
using System.Collections.Generic;
using BehaviorTree;
using JumpKing.Controller;
using JumpKing.MiscEntities.WorldItems;

namespace JKRuntime.UI
{
    public static class UIApi
    {
        public const string Version = RuntimeApi.Version;

        /// <summary>True while a shared text page owns keyboard input. Custom input consumers should defer shortcuts during this scope</summary>
        public static bool IsTextInputActive { get { return TextInputCapture.Active; } }

        /// <summary>Own physical keyboard actions for a custom text editor. Game-thread only; dispose on every close/failure path</summary>
        public static IDisposable AcquireTextInput() { return new TextInputCapture(); }

        private static readonly HashSet<string> SupportedFeatures = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "action-button-hints",
            "binding-chords",
            "binding-list-page-v1",
            "binding-mode-conversion-v1",
            "binding-modes-v1",
            "binding-pages-v1",
            "bindings",
            "compact-grid-pages-v1",
            "compact-inventory",
            "compact-mod-grid",
            "compact-workshop-grids",
            "embedded-menu-pages",
            "input-routing",
            "inventory-equipment-v1",
            "inventory-items-v1",
            "list-scrollbar-v1",
            "main-menu-control",
            "main-menu-return",
            "menu-action-feedback",
            "menu-items-v2",
            "merchant-trading",
            "mod-setting-labels",
            "mod-toggle-bindings",
            "modal-input-policy",
            "modal-pages",
            "mouse-buttons-v1",
            "page-stack-v1",
            "page-tools-v1",
            "pause-menu-control",
            "physical-binding-resolution",
            "pinned-mod-settings",
            "pointer-drag-v1",
            "pointer-navigation-v1",
            "registration-scopes",
            "root-main-menu-items",
            "root-pause-menu-items",
            "scoped-ui-registrations-v1",
            "secondary-modal-action",
            "text-entry-v1",
            "text-input-capture-v1",
            "transparent-modal-pages",
            "ui-feedback-v1",
            "vanilla-ui-theme",
            "window-cursor-v1",
            "workshop-menu-items",
            "world-interactions-v1"
        };

        private static readonly OrderedRegistry<UiBindingDefinition> Bindings = new OrderedRegistry<UiBindingDefinition>();
        private static readonly OrderedRegistry<WorldInteraction> Interactions = new OrderedRegistry<WorldInteraction>(RebuildInteractionSnapshot);
        private static readonly OrderedRegistry<UiInputActionDefinition> InputActions = new OrderedRegistry<UiInputActionDefinition>(RebuildInputActionSnapshot);
        private static readonly OrderedRegistry<UiDebugActionDefinition> DebugActions = new OrderedRegistry<UiDebugActionDefinition>();
        private static readonly OrderedRegistry<MerchantOfferDefinition> MerchantOffers = new OrderedRegistry<MerchantOfferDefinition>();
        private static readonly OrderedRegistry<UiCurrencyDefinition> Currencies = new OrderedRegistry<UiCurrencyDefinition>();
        private static readonly OrderedRegistry<UiMainMenuItemDefinition> MainMenuItems = new OrderedRegistry<UiMainMenuItemDefinition>(ModMenuIntegration.Refresh);
        private static readonly OrderedRegistry<UiPauseMenuItemDefinition> PauseMenuItems = new OrderedRegistry<UiPauseMenuItemDefinition>(ModMenuIntegration.Refresh);
        private static readonly OrderedRegistry<UiInventoryItemDefinition> InventoryItems = new OrderedRegistry<UiInventoryItemDefinition>(InventoryMenuIntegration.RefreshDefinitions);
        private static readonly Dictionary<string, object> SettingLabelTokens = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);

        private static WorldInteraction[] interactionSnapshot = new WorldInteraction[0];
        private static readonly WorldInteraction[] NoInteractions = new WorldInteraction[0];
        private static WorldInteraction[] globalInteractionSnapshot = new WorldInteraction[0];
        private static readonly Dictionary<int, WorldInteraction[]> ScreenInteractionSnapshots = new Dictionary<int, WorldInteraction[]>();
        private static UiInputActionDefinition[] inputActionSnapshot = new UiInputActionDefinition[0];

        public static string VanillaCurrencyId(Items item) { return "jumpking.item." + (int)item; }

        public static bool Supports(string capability)
        {
            return capability != null && SupportedFeatures.Contains(capability);
        }

        public static int[][] ResolvePhysicalBinding(PadInstance pad, int[] runtimeButtons)
        {
            if (pad == null) throw new ArgumentNullException("pad");
            return ChordVirtualizer.ResolvePhysicalBinding(pad, runtimeButtons);
        }

        public static IDisposable RegisterCurrency(UiCurrencyDefinition definition)
        {
            if (definition == null) throw new ArgumentNullException("definition");
            return Currencies.Register(definition.Id, definition);
        }

        public static void UnregisterCurrency(string id) { Currencies.Remove(id); }

        public static bool TryGetCurrency(string id, out UiCurrencyDefinition definition)
        { return Currencies.TryGet(id, out definition); }

        public static IList<UiCurrencyDefinition> GetCurrencies() { return Currencies.Snapshot(); }

        public static IDisposable RegisterBinding(UiBindingDefinition definition)
        {
            if (definition == null) throw new ArgumentNullException("definition");
            if (definition.Mode == null && InputActions.Contains(definition.Id))
                definition.Mode = new UiBindingModeOption(UiBindingMode.Press, "One-shot input action; no reversible state contract");
            return Bindings.Register(definition.Id, definition);
        }

        public static void UnregisterBinding(string id) { Bindings.Remove(id); }

        public static IList<UiBindingDefinition> GetBindings()
        {
            List<UiBindingDefinition> result = Bindings.Snapshot();
            result.Sort(CompareBindings);
            return result;
        }

        public static IDisposable RegisterInteraction(WorldInteraction interaction)
        {
            if (interaction == null) throw new ArgumentNullException("interaction");
            return Interactions.Register(interaction.Id, interaction);
        }

        public static void UnregisterInteraction(string id) { Interactions.Remove(id); }

        public static IList<WorldInteraction> GetInteractions()
        { return new List<WorldInteraction>(interactionSnapshot); }

        internal static WorldInteraction[] GetInteractionSnapshot() { return interactionSnapshot; }

        internal static WorldInteraction[] GetGlobalInteractionSnapshot() { return globalInteractionSnapshot; }

        internal static WorldInteraction[] GetScreenInteractionSnapshot(int screen)
        {
            WorldInteraction[] result;
            return ScreenInteractionSnapshots.TryGetValue(screen, out result) ? result : NoInteractions;
        }

        public static IDisposable RegisterInputAction(UiInputActionDefinition definition)
        {
            if (definition == null) throw new ArgumentNullException("definition");
            UiBindingDefinition binding;
            if (Bindings.TryGet(definition.Id, out binding) && binding.Mode == null)
                binding.Mode = new UiBindingModeOption(UiBindingMode.Press, "One-shot input action; no reversible state contract");
            return InputActions.Register(definition.Id, definition);
        }

        public static void UnregisterInputAction(string id) { InputActions.Remove(id); }

        public static IList<UiInputActionDefinition> GetInputActions()
        { return new List<UiInputActionDefinition>(inputActionSnapshot); }

        internal static UiInputActionDefinition[] GetInputActionSnapshot() { return inputActionSnapshot; }

        public static IDisposable RegisterDebugAction(UiDebugActionDefinition definition)
        {
            if (definition == null) throw new ArgumentNullException("definition");
            return DebugActions.Register(definition.Id, definition);
        }

        public static void UnregisterDebugAction(string id) { DebugActions.Remove(id); }

        public static IList<UiDebugActionDefinition> GetDebugActions() { return DebugActions.Snapshot(); }

        public static IDisposable RegisterInventoryItem(UiInventoryItemDefinition definition)
        {
            if (definition == null) throw new ArgumentNullException("definition");
            return InventoryItems.Register(definition.Id, definition);
        }

        public static void UnregisterInventoryItem(string id) { InventoryItems.Remove(id); }

        public static IList<UiInventoryItemDefinition> GetInventoryItems() { return InventoryItems.Snapshot(); }

        public static void NotifyInventoryItemChanged(string id) { InventoryMenuIntegration.UpdateVisibility(id); }

        public static IDisposable RegisterMerchantOffer(MerchantOfferDefinition definition)
        {
            if (definition == null) throw new ArgumentNullException("definition");
            return MerchantOffers.Register(definition.Id, definition);
        }

        public static void UnregisterMerchantOffer(string id) { MerchantOffers.Remove(id); }

        public static IList<MerchantOfferDefinition> GetMerchantOffers() { return MerchantOffers.Snapshot(); }

        public static IDisposable RegisterMerchant(MerchantDefinition definition)
        {
            if (definition == null) throw new ArgumentNullException("definition");
            return RegisterInteraction(WorldInteraction.Page(
                definition.Id,
                definition.InteractionLabel,
                definition.Priority,
                delegate { return definition.IsAvailable(); },
                delegate { return new MerchantPage(definition.Title, definition.GetOffers(), definition.GetExchanges()); }));
        }

        public static void UnregisterMerchant(string id) { UnregisterInteraction(id); }

        public static IDisposable RegisterMainMenuItem(UiMainMenuItemDefinition definition)
        {
            if (definition == null) throw new ArgumentNullException("definition");
            return MainMenuItems.Register(definition.Id, definition);
        }

        public static void UnregisterMainMenuItem(string id) { MainMenuItems.Remove(id); }

        public static IList<UiMainMenuItemDefinition> GetMainMenuItems()
        {
            List<UiMainMenuItemDefinition> result = MainMenuItems.Snapshot();
            result.Sort(delegate(UiMainMenuItemDefinition left, UiMainMenuItemDefinition right)
            {
                int priority = right.Priority.CompareTo(left.Priority);
                return priority != 0 ? priority : MainMenuItems.IndexOf(left.Id).CompareTo(MainMenuItems.IndexOf(right.Id));
            });
            return result;
        }

        public static IDisposable RegisterPauseMenuItem(UiPauseMenuItemDefinition definition)
        {
            if (definition == null) throw new ArgumentNullException("definition");
            return PauseMenuItems.Register(definition.Id, definition);
        }

        public static void UnregisterPauseMenuItem(string id) { PauseMenuItems.Remove(id); }

        public static IList<UiPauseMenuItemDefinition> GetPauseMenuItems()
        {
            List<UiPauseMenuItemDefinition> result = PauseMenuItems.Snapshot();
            result.Sort(delegate(UiPauseMenuItemDefinition left, UiPauseMenuItemDefinition right)
            {
                int priority = right.Priority.CompareTo(left.Priority);
                return priority != 0 ? priority : PauseMenuItems.IndexOf(left.Id).CompareTo(PauseMenuItems.IndexOf(right.Id));
            });
            return result;
        }

        public static bool Open(IUiPage page) { return Open(page, UiModalOptions.Default); }

        public static bool Open(IUiPage page, UiModalOptions options)
        {
            return ModalHost.Instance != null
                && ModalHost.Instance.Open(page, options ?? UiModalOptions.Default);
        }

        public static IBTnode CreateMenuPage(object factory, IUiPage page)
        { return new EmbeddedMenuPageNode(factory, page); }

        public static IBTnode CreateCompactGrid(object factory, IEnumerable<UiCompactGridItemDefinition> definitions)
        {
            if (factory == null) throw new ArgumentNullException("factory");
            if (definitions == null) throw new ArgumentNullException("definitions");
            List<GridMenuItem> items = new List<GridMenuItem>();
            List<JumpKing.Util.IDrawable> pageDrawables = new List<JumpKing.Util.IDrawable>();
            HashSet<IBTnode> visited = new HashSet<IBTnode>();
            foreach (UiCompactGridItemDefinition definition in definitions)
            {
                if (definition == null) continue;
                CollectDrawableTree(definition.Child, visited, pageDrawables);
                items.Add(new GridMenuItem(
                    definition.Label,
                    definition.Child,
                    GridSubtitle.ForText(definition.Subtitle),
                    definition.IsVisible));
            }
            SquareGridSelector grid = new SquareGridSelector(items);
            CompactGridDrawableHost host = new CompactGridDrawableHost(grid, pageDrawables);
            VanillaMenuAdapter.AddDrawable(factory, host);
            return host;
        }

        private static void CollectDrawableTree(IBTnode node, HashSet<IBTnode> visited, IList<JumpKing.Util.IDrawable> drawables)
        {
            if (node == null || !visited.Add(node)) return;
            JumpKing.Util.IDrawable drawable = node as JumpKing.Util.IDrawable;
            if (drawable != null) drawables.Add(drawable);
            foreach (IBTnode child in node.GetRelatedNodes() ?? new IBTnode[0])
                CollectDrawableTree(child, visited, drawables);
        }

        public static JumpKing.PauseMenu.BT.TextButton CreateFeedbackButton(string label, Func<UiMenuActionResult> execute)
        {
            if (string.IsNullOrWhiteSpace(label))
                throw new ArgumentException("Button label is required", "label");
            if (execute == null) throw new ArgumentNullException("execute");
            return new UiFeedbackTextButton(label, new UiMenuFeedbackActionNode(execute));
        }

        public static void ClosePauseMenu() { ModMenuIntegration.ClosePause(); }

        public static bool ContinueFromMainMenu(object factory) { return VanillaMenuAdapter.ContinueFromMainMenu(factory); }

        public static bool ReturnToMainMenu() { return VanillaMenuAdapter.ReturnToMainMenu(); }

        public static bool IsOpen { get { return ModalHost.Instance != null && ModalHost.Instance.IsOpen; } }

        public static int ModalDepth { get { return ModalHost.Instance == null ? 0 : ModalHost.Instance.Depth; } }

        public static IList<UiModSettingInfo> GetModSettings() { return ModSettingsCatalog.GetInfos(); }

        public static void SetModSettingPinned(string id, bool pinned) { ModSettingsCatalog.SetPinned(id, pinned); }

        public static void SetModSettingBindable(string id, bool bindable) { ModSettingsCatalog.SetBindable(id, bindable); }

        public static IDisposable RegisterModSettingLabel(string id, string label)
        {
            RuntimeApi.Kernel.CheckThread();
            if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("Setting id is required", "id");
            ModSettingsCatalog.RegisterLabel(id, label);
            object token = new object();
            SettingLabelTokens[id] = token;
            string capturedId = id;
            return new ActionLease(delegate
            {
                RuntimeApi.Kernel.CheckThread();
                object current;
                if (SettingLabelTokens.TryGetValue(capturedId, out current) && ReferenceEquals(current, token))
                {
                    SettingLabelTokens.Remove(capturedId);
                    ModSettingsCatalog.UnregisterLabel(capturedId);
                }
            });
        }

        public static void UnregisterModSettingLabel(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return;
            RuntimeApi.Kernel.CheckThread();
            SettingLabelTokens.Remove(id);
            ModSettingsCatalog.UnregisterLabel(id);
        }

        public static bool CompactWorkshopGridsEnabled
        {
            get
            {
                SettingsStore.EnsureLoaded();
                return SettingsStore.Current.UseCompactWorkshopGrids;
            }
        }

        [Obsolete("Use CompactWorkshopGridsEnabled instead")]
        public static bool CompactModGridEnabled { get { return CompactWorkshopGridsEnabled; } }

        private static void RebuildInteractionSnapshot()
        {
            interactionSnapshot = Interactions.Snapshot().ToArray();
            List<WorldInteraction> global = new List<WorldInteraction>();
            Dictionary<int, List<WorldInteraction>> screens = new Dictionary<int, List<WorldInteraction>>();
            foreach (WorldInteraction interaction in interactionSnapshot)
            {
                if (interaction.Screen <= 0)
                {
                    global.Add(interaction);
                    continue;
                }
                List<WorldInteraction> values;
                if (!screens.TryGetValue(interaction.Screen, out values))
                {
                    values = new List<WorldInteraction>();
                    screens[interaction.Screen] = values;
                }
                values.Add(interaction);
            }
            globalInteractionSnapshot = global.ToArray();
            ScreenInteractionSnapshots.Clear();
            foreach (KeyValuePair<int, List<WorldInteraction>> pair in screens)
                ScreenInteractionSnapshots[pair.Key] = pair.Value.ToArray();
        }

        private static void RebuildInputActionSnapshot()
        {
            inputActionSnapshot = InputActions.Snapshot().ToArray();
        }

        private static int CompareBindings(UiBindingDefinition left, UiBindingDefinition right)
        {
            int group = GroupOrder(left.Group).CompareTo(GroupOrder(right.Group));
            if (group != 0) return group;
            group = string.Compare(left.Group, right.Group, StringComparison.OrdinalIgnoreCase);
            if (group != 0) return group;
            return Bindings.IndexOf(left.Id).CompareTo(Bindings.IndexOf(right.Id));
        }

        private static int GroupOrder(string group)
        {
            if (string.Equals(group, "Jump King", StringComparison.OrdinalIgnoreCase)) return 0;
            if (string.Equals(group, "JK Runtime", StringComparison.OrdinalIgnoreCase)) return 1;
            return 2;
        }
    }
}
