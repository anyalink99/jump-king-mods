using System.Collections.Generic;
using System.Xml.Linq;

// shared MME preset catalog helpers kept in WorldsmithExtension.Core so Studio doesn't compile MME internals
namespace MegaMappingExpansion.Api
{
}

namespace MegaMappingExpansion.Construction
{
    internal sealed partial class PlacementCompiler
    {
        static string Take(XElement entry, string name)
        {
            var a = entry.Attribute(name);
            a.Remove();
            return a.Value;
        }

        internal static IEnumerable<XElement> Catalog()
        {
            foreach (var pair in Defaults)
            {
                var copy = new XElement(pair.Value);
                copy.SetAttributeValue("id", pair.Key);
                yield return copy;
            }
        }

        internal static XElement FindPreset(string key)
        {
            XElement value;
            return Defaults.TryGetValue(key, out value) ? value : null;
        }
    }
}
