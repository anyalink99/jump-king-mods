using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Xml.Linq;

namespace WorldsmithExtension
{
    internal static class WorkshopIdentity
    {
        internal static void Verify(XElement target, ulong id, XElement previous = null, string category = "Level")
        {
            ulong account = (ulong)target.Attribute("account");
            var tags = ((string)target.Attribute("tags") ?? "").Split(',').Select(t => t.Trim());
            if (String.IsNullOrEmpty(category) || account == 0 || (ulong)target.Attribute("id") != id ||
                (ulong)target.Attribute("owner") != account || (uint)target.Attribute("app") != 1061090 ||
                WorkshopLibrary.CategoryOf(tags) != category)
                throw new IOException("Couldn't verify ownership of Jump King " + category + " " + id + ". Nothing was submitted.");
            if (previous != null && !XNode.DeepEquals(target, previous))
                throw new IOException("The account or Workshop item changed. Review the destination again.");
        }

        internal static ulong Linked(string receipt)
        {
            Files.RequirePhysicalPath(receipt);
            if (!File.Exists(receipt)) return 0;
            ulong id = (ulong)Files.Xml(receipt).Root.Attribute("id");
            if (id == 0) throw new IOException("Invalid Workshop link. Check workshop.xml.");
            return id;
        }

        internal static string Revision(string receipt)
        {
            Files.RequirePhysicalPath(receipt);
            return File.Exists(receipt) ? Files.RawHash(receipt) : "-";
        }

        internal static void Guard(string receipt, ulong id, string revision = null)
        {
            var linked = Linked(receipt);
            if (revision != null && Revision(receipt) != revision) throw new IOException("The Workshop receipt changed. Review the destination again.");
            if (linked != 0 && linked != id) throw new IOException("A different Workshop item is linked to this project.");
            if (File.Exists(Path.Combine(Path.GetDirectoryName(receipt), "workshop-pending.xml")))
                throw new IOException("Reconcile the previous submission before starting another.");
        }
    }

    // every producer uses the same receipt, publishing checks both sides of it
    internal static class BuildReceipt
    {
        static string PathFor(string content)
        {
            if (String.IsNullOrWhiteSpace(content) || !Directory.Exists(content))
                throw new InvalidDataException("Build a checked copy before publishing.");
            return Path.Combine(Path.GetDirectoryName(Path.GetFullPath(content)), "ready.xml");
        }

        internal static void Save(string root, string content, string revision, CancellationToken token = default(CancellationToken))
        {
            if (Files.SourceFingerprint(root, token) != revision)
                throw new IOException("Project changed during build. Build again before publishing.");
            Files.Text(PathFor(content), new XElement("Build", new XAttribute("source", Path.GetFullPath(root)), new XAttribute("sourceHash", revision), new XAttribute("contentHash", Files.ContentFingerprint(content, token))).ToString());
        }

        internal static void Validate(string root, string content, CancellationToken token = default(CancellationToken))
        {
            var ready = Files.Xml(PathFor(content)).Root;
            if (ready == null || ready.Name != "Build")
                throw new InvalidDataException("The build receipt is invalid. Build a new checked copy.");
            if (!String.Equals((string)ready.Attribute("source"), Path.GetFullPath(root), StringComparison.OrdinalIgnoreCase) || (string)ready.Attribute("sourceHash") != Files.SourceFingerprint(root, token))
                throw new IOException("Project changed since the build. Build again before publishing.");
            if ((string)ready.Attribute("contentHash") != Files.ContentFingerprint(content, token))
                throw new IOException("Built content changed. Build again before publishing.");
        }
    }
}
