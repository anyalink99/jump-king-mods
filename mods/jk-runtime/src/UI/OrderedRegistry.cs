using System;
using System.Collections.Generic;

namespace JKRuntime.UI
{
    // ordered case-insensitive keyed registry with ownership-safe disposable leases.
    // replaces the parallel Dictionary+List+OwnerToken boilerplate across UIApi
    internal sealed class OrderedRegistry<T>
    {
        private sealed class Entry
        {
            internal T Value;
            internal object Token;
        }

        private readonly Dictionary<string, Entry> entries =
            new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
        private readonly List<string> order = new List<string>();
        private readonly Action onChanged;

        internal OrderedRegistry(Action changed = null)
        {
            onChanged = changed;
        }

        internal IDisposable Register(string id, T value)
        {
            if (string.IsNullOrWhiteSpace(id))
                throw new ArgumentException("Registration id is required", "id");
            RuntimeApi.Kernel.CheckThread();
            if (!entries.ContainsKey(id)) order.Add(id);
            object token = new object();
            entries[id] = new Entry { Value = value, Token = token };
            if (onChanged != null) onChanged();
            string capturedId = id;
            return new ActionLease(delegate { RemoveIfOwner(capturedId, token); });
        }

        internal void Remove(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return;
            RuntimeApi.Kernel.CheckThread();
            RemoveCore(id);
        }

        private void RemoveIfOwner(string id, object token)
        {
            RuntimeApi.Kernel.CheckThread();
            Entry current;
            if (entries.TryGetValue(id, out current) && ReferenceEquals(current.Token, token))
                RemoveCore(id);
        }

        private void RemoveCore(string id)
        {
            bool removed = entries.Remove(id);
            order.RemoveAll(delegate(string value)
            {
                return string.Equals(value, id, StringComparison.OrdinalIgnoreCase);
            });
            if (removed && onChanged != null) onChanged();
        }

        internal bool Contains(string id)
        {
            return !string.IsNullOrEmpty(id) && entries.ContainsKey(id);
        }

        internal bool TryGet(string id, out T value)
        {
            Entry entry;
            if (entries.TryGetValue(id ?? string.Empty, out entry))
            {
                value = entry.Value;
                return true;
            }
            value = default(T);
            return false;
        }

        internal List<T> Snapshot()
        {
            List<T> result = new List<T>(order.Count);
            foreach (string id in order)
            {
                Entry entry;
                if (entries.TryGetValue(id, out entry)) result.Add(entry.Value);
            }
            return result;
        }

        internal int IndexOf(string id)
        {
            for (int i = 0; i < order.Count; i++)
                if (string.Equals(order[i], id, StringComparison.OrdinalIgnoreCase)) return i;
            return -1;
        }
    }
}
