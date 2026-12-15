using System;
using System.Collections.Generic;
using System.Linq;

namespace JKRuntime.Presentation
{
    /// <summary>typed declaration for renderers that compose or redirect the native render target</summary>
    internal sealed class FrameCompositorRegistration
    {
        public string Owner { get; private set; }
        public bool SupportsCameraComposition { get; private set; }
        internal readonly Func<bool> IsActive;
        internal FrameCompositorRegistration(string owner, Func<bool> isActive, bool supportsCameraComposition)
        {
            Owner = owner;
            IsActive = isActive;
            SupportsCameraComposition = supportsCameraComposition;
        }
    }

    /// <summary>typed compositor coordination so cameras don't need Harmony patch reflection to detect compatible renderers</summary>
    public static class FrameCompositors
    {
        private static readonly List<FrameCompositorRegistration> entries = new List<FrameCompositorRegistration>();

        public static IDisposable Register(string owner, Func<bool> isActive, bool supportsCameraComposition)
        {
            RuntimeApi.Kernel.CheckThread();
            if (string.IsNullOrWhiteSpace(owner)) throw new ArgumentException("Compositor owner is required", "owner");
            if (isActive == null) throw new ArgumentNullException("isActive");
            if (entries.Any(e => e.Owner == owner)) throw new InvalidOperationException("Duplicate frame compositor: " + owner);
            var entry = new FrameCompositorRegistration(owner, isActive, supportsCameraComposition);
            entries.Add(entry);
            return RuntimeResources.Track(owner, "frame-compositor:" + owner, new ActionLease(delegate { entries.Remove(entry); }));
        }

        public static bool IsRegistered(string owner)
        {
            RuntimeApi.Kernel.CheckThread();
            return !string.IsNullOrEmpty(owner) && entries.Any(e => e.Owner == owner);
        }

        /// <summary>true when any registered compositor is active and doesn't support camera composition</summary>
        public static bool HasIncompatibleActive(string excludeOwner = null)
        {
            RuntimeApi.Kernel.CheckThread();
            for (int i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                if (entry.Owner == excludeOwner || entry.SupportsCameraComposition) continue;
                try { if (entry.IsActive()) return true; }
                catch { return true; }
            }
            return false;
        }
    }
}
