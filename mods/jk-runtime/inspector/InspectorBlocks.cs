using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using JumpKing;
using JumpKing.API;
using JumpKing.Level;
using Microsoft.Xna.Framework;

namespace JKRuntime.Inspection
{
    // inspector-side block discovery and provenance helpers (separated from core GimmickBlocks)
    internal static class InspectorBlocks
    {
        private sealed class Identity : IEqualityComparer<IBlock>
        {
            public bool Equals(IBlock a, IBlock b) { return ReferenceEquals(a, b); }
            public int GetHashCode(IBlock block) { return RuntimeHelpers.GetHashCode(block); }
        }

        private static readonly Dictionary<Type, HashSet<uint>> observed = new Dictionary<Type, HashSet<uint>>();

        internal static bool HasAdditionalContact(Type block)
        {
            List<ConstructorInfo> recipes;
            if (!GimmickHandlers.Inspect(block.Assembly).TryGetValue(block, out recipes)) return false;
            foreach (var type in recipes.Select(c => c.DeclaringType).Distinct())
                foreach (var method in type.GetMethods(Gimmicks.Members).Where(m => m.Name == "AdditionalXCollisionCheck" || m.Name == "AdditionalYCollisionCheck"))
                    if (!GimmickClassification.ConstantBoolean(method).HasValue) return true;
            return false;
        }

        internal static void Observe(Type factory, Color colour, IBlock block)
        {
            HashSet<uint> colours;
            if (!observed.TryGetValue(factory, out colours)) observed.Add(factory, colours = new HashSet<uint>());
            if (!colours.Add(colour.PackedValue)) return;
            string id = Gimmicks.BlockId(factory, colour);
            string reason;
            bool portable = GimmickBlocks.CanCopy(block, out reason);
            Gimmicks.Add(new GimmickEntry { Id = id, Label = block == null ? "Screen marker " + GimmickBlocks.RGB(colour) : Gimmicks.Human(block.GetType().Name) + " " + GimmickBlocks.RGB(colour),
                Owner = factory.Assembly.GetName().Name, Kind = "Block", Colour = colour,
                Template = portable ? GimmickBlocks.Copy(block, block.GetRect()) : null, Error = portable ? null : reason,
                Detail = "Observed factory: " + factory.FullName + ". Native handler registrations are resolved when enabled." });
        }

        internal static void ReadFinalized()
        {
            var screens = GimmickBlocks.Screens.GetValue(null) as LevelScreen[];
            if (screens == null) return;
            var live = new HashSet<IBlock>(screens.SelectMany(s => (IBlock[])GimmickBlocks.Hitboxes.GetValue(s)), new Identity());
            foreach (var record in BlockObservation.Records)
                if (record.Block == null || live.Contains(record.Block)) Observe(record.Factory.GetType(), record.Colour, record.Block);
        }

        internal static void ClearWorld()
        {
            observed.Clear();
            foreach (var key in Gimmicks.Entries.Where(p => p.Value.Kind == "Block" || p.Value.Kind == "Colour" || p.Value.Slot != null).Select(p => p.Key).ToArray())
                Gimmicks.Entries.Remove(key);
            Gimmicks.Generation++;
        }

        internal static void DiscoverPalette(IEnumerable<Color> mapColours)
        {
            var candidates = new HashSet<Color>(mapColours);
            // Encoded colours may have come from a source-map search in a previous
            // process. keep saved rules discoverable before that index finishes
            foreach (string id in (InspectorSettings.Current.GimmickRules ?? new GimmickRule[0]).Where(r => r != null).Select(r => r.SourceId ?? r.Id))
            {
                uint packed;
                if (id != null && id.StartsWith("block:", StringComparison.Ordinal)
                    && uint.TryParse(id.Substring(id.LastIndexOf(':') + 1), System.Globalization.NumberStyles.HexNumber,
                        System.Globalization.CultureInfo.InvariantCulture, out packed)) candidates.Add(new Color { PackedValue = packed });
            }
            foreach (var factory in GimmickBlocks.ReadFactories())
            {
                for (Type type = factory.GetType(); type != null; type = type.BaseType)
                    foreach (var field in type.GetFields(Gimmicks.Members | BindingFlags.DeclaredOnly))
                    {
                        if (field.FieldType != typeof(Color) && !typeof(IEnumerable<Color>).IsAssignableFrom(field.FieldType)) continue;
                        try
                        {
                            object value = field.GetValue(factory);
                            if (value is Color) candidates.Add((Color)value);
                            var palette = value as IEnumerable<Color>;
                            if (palette != null) foreach (Color c in palette.Take(16384)) candidates.Add(c);
                        }
                        catch { }
                    }
            }
            foreach (var factory in GimmickBlocks.ReadFactories()) foreach (Color colour in candidates)
            {
                if (colour.A != 255) continue;
                string id = Gimmicks.BlockId(factory.GetType(), colour);
                if (Gimmicks.Entries.ContainsKey(id)) continue;
                try
                {
                    var level = Game1.instance == null || Game1.instance.contentManager == null ? null : Game1.instance.contentManager.level;
                    if (!factory.CanMakeBlock(colour, level)) continue;
                    Gimmicks.Add(new GimmickEntry { Id = id, Owner = factory.GetType().Assembly.GetName().Name,
                        Kind = "Block", Colour = colour, Factory = factory, Label = Gimmicks.Human(factory.GetType().Name) + " " + GimmickBlocks.RGB(colour),
                        Detail = "Select Prepare material sample to construct from the installed factory. No source-map visit required." });
                }
                catch (Exception error) { GimmickBlocks.HookStatus = "Palette query: " + error.GetBaseException().Message; }
            }
        }

        internal static void DiscoverLoaded()
        {
            ReadFinalized();
            var screens = GimmickBlocks.Screens.GetValue(null) as LevelScreen[]; if (screens == null) return;
            var seen = new HashSet<Type>(Gimmicks.Entries.Values.Where(e => e.Template != null).Select(e => e.Template.GetType()));
            foreach (var screen in screens) foreach (IBlock block in (IBlock[])GimmickBlocks.Hitboxes.GetValue(screen))
            {
                if (!seen.Add(block.GetType())) continue;
                string reason; bool available = GimmickBlocks.CanCopy(block, out reason);
                var debug = block as IBlockDebugColor;
                string id = "loaded:" + Gimmicks.TypeId(block.GetType());
                Gimmicks.Add(new GimmickEntry { Id = id, Label = Gimmicks.Human(block.GetType().Name), Owner = block.GetType().Assembly.GetName().Name,
                    Kind = "Block", Template = available ? GimmickBlocks.Copy(block, block.GetRect()) : null, Error = reason,
                    Colour = debug == null ? (Color?)null : debug.DebugColor,
                    Detail = "Loaded collider; colour/factory provenance may be unavailable." });
            }
        }
    }
}
