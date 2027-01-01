using System;
using System.Collections.Generic;
using JumpKing.Controller;
using JKRuntime.UI;

namespace JKRuntime
{
    public sealed class UiServices
    {
        public string Version { get { return UIApi.Version; } }
        public bool Supports(string capability) { return UIApi.Supports(capability); }
        public int[][] ResolvePhysicalBinding(PadInstance pad, int[] buttons)
        { return UIApi.ResolvePhysicalBinding(pad, buttons); }
        public UiRegistrationScope CreateScope(string owner) { return new UiRegistrationScope(owner); }
    }

    /// <summary>single Runtime SDK entry point. mutable services and registrations are game-thread only, feature checks don't activate services</summary>
    public static class RuntimeApi
    {
        public const string Version = "3.1.0";
        public const int ApiMajor = 3;
        public const int ApiMinor = 1;
        internal static readonly RuntimeKernel Kernel = new RuntimeKernel();
        private static Geometry.GeometryRegistry geometry;
        private static Gameplay.MechanicRegistry mechanics;
        private static Gameplay.MaterialRegistry materials;
        private static readonly HashSet<string> SupportedFeatures = new HashSet<string>(StringComparer.Ordinal)
        {
            "action-input-v1",
            "actor-visual-state-v1",
            "block-catalog-v1",
            "bounded-background-work-v1",
            "bounded-journal-v1",
            "camera-shots-v1",
            "camera-targets-v1",
            "capabilities-v1",
            "compatibility-evidence-v1",
            "component-suspension-v1",
            "contact-evidence-v1",
            "cosmetic-particles-v1",
            "dependent-settings-v1",
            "diagnostics-v1",
            "frame-composition-v1",
            "frame-compositors-v1",
            "frame-sampling-v1",
            "gameplay-events-v1",
            "geometry-profiles-v1",
            "intro-preparation-v1",
            "map-files-v1",
            "map-identity-v2",
            "map-mechanics-v1",
            "map-policy-v1",
            "map-topology-v1",
            "material-capabilities-v1",
            "mechanic-composition-v1",
            "mechanic-inventory-v1",
            "method-validity-v1",
            "module-lifecycle-v1",
            "module-preparation-v1",
            "motion-observation-v1",
            "mouse-buttons-v1",
            "movement-stages-v1",
            "movement-trace-v1",
            "native-flight-teleports-v1",
            "native-flight-v1",
            "native-input-frames-v1",
            "native-item-observations-v1",
            "native-menu-rows-v1",
            "native-optimizations-v1",
            "native-screen-view-v1",
            "native-world-geometry-v1",
            "owned-patches-v1",
            "performance-measurements-v1",
            "physical-input-v1",
            "player-control-leases-v1",
            "player-presentation-v1",
            "player-update-phases-v1",
            "prepared-audio-v1",
            "presentation-activity-v1",
            "presentation-scheduling-v1",
            "protected-settings-v1",
            "responsive-controls-v1",
            "run-modifier-attribution-v1",
            "runtime-packages-v1",
            "shared-action-sampling-v1",
            "shared-keyboard-v1",
            "simulation-conformance-v1",
            "smooth-rendering-v1",
            "startup-measurements-v1",
            "state-transactions-v1",
            "support-predicates-v1",
            "world-execution-v1",
            "world-observation-v1",
            "world-state-v1"
        };

        /// <summary>exact-type declared material capabilities and bounded pure support queries</summary>
        public static Gameplay.MaterialRegistry Materials
        { get { Kernel.CheckThread(); return materials ?? (materials = new Gameplay.MaterialRegistry()); } }
        /// <summary>Lazily allocated, explicitly selected actor geometry profiles. Doesn't replace native collision</summary>
        public static Geometry.GeometryRegistry Geometry
        { get { Kernel.CheckThread(); return geometry ?? (geometry = new Geometry.GeometryRegistry()); } }
        /// <summary>on-demand mechanic inventory and declared conflicts. Doesn't change activation or run flags</summary>
        public static Gameplay.MechanicRegistry Mechanics
        { get { Kernel.CheckThread(); return mechanics ?? (mechanics = new Gameplay.MechanicRegistry()); } }
        /// <summary>measure a named game-thread substage in opt-in diagnostic mode. Names should be stable and module-prefixed, no physical input is recorded</summary>
        public static PerformanceMeasurement MeasurePerformance(string stage)
        {
            if (string.IsNullOrEmpty(stage) || stage.Length > 128) throw new ArgumentException("A stable stage name up to 128 characters is required", "stage");
            return new PerformanceMeasurement(stage);
        }
        public static string State { get { return Kernel.State; } }

        public static bool Supports(string feature)
        {
            return feature != null && SupportedFeatures.Contains(feature);
        }
        public static IDisposable Register(ModuleDefinition module) { return Kernel.Register(module); }
        /// <summary>measure a named startup substage when StartupTrace is enabled. use stable module-prefixed labels on the game thread</summary>
        public static StartupMeasurement MeasureStartup(string stage)
        {
            Kernel.CheckThread();
            if (string.IsNullOrWhiteSpace(stage)) throw new ArgumentException("A stage name is required", "stage");
            return new StartupMeasurement(stage);
        }

        public static bool TryGetCapability(string id, int major, int minimumMinor, out object service)
        { return Kernel.TryGetCapability(id, major, minimumMinor, out service); }
        public static ModuleStatus[] GetModules() { return Kernel.GetModules(); }
        public static string[] GetOrder() { Kernel.CheckThread(); return Kernel.Order; }
        public static string[] GetErrors() { Kernel.CheckThread(); return Kernel.Errors; }
        /// <summary>write an on-demand report and return its path. includes loaded builds, patches, resources and bounded observations</summary>
        public static string ExportDiagnostics() { Kernel.CheckThread(); return RuntimeHost.ExportDiagnostics(); }
    }
}
