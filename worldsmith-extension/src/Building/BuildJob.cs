using System;
using System.IO;
using System.Reflection;

namespace WorldsmithExtension
{
    internal static class BuildJob
    {
        static IDisposable Reserve(string root, string category, string destination)
        {
            // a Studio caller already holds its own reservation. only classic builds land in these two trees
            string path = Path.GetFullPath(destination);
            if (string.IsNullOrEmpty(Engine.Data) ||
                (!path.StartsWith(Path.Combine(Engine.Data, "builds") + "\\", StringComparison.OrdinalIgnoreCase) &&
                 !path.StartsWith(Path.Combine(Engine.Data, "tests") + "\\", StringComparison.OrdinalIgnoreCase))) return null;
            return StudioReservation("Classic", root, category);
        }

        internal static IDisposable ReserveUpdate(long size)
        {
            return StudioReservation("Update", size);
        }

        static IDisposable StudioReservation(string method, params object[] arguments)
        {
            var studio = Assembly.LoadFrom(Path.Combine(Engine.Bundle, "WorldsmithStudio.exe"));
            var reserve = studio.GetType("WorldsmithExtension.Studio.BuildEstimate", true)
                .GetMethod(method, BindingFlags.Static | BindingFlags.NonPublic);
            try { return (IDisposable)reserve.Invoke(null, arguments); }
            catch (TargetInvocationException e) { throw new IOException(e.GetBaseException().Message, e); }
        }

        internal static void Run(string root, string category, string destination, Action<string> status)
        {
            string mode = BuildPlan.Inspect(root, category).WorkerMode;
            string arguments = "--worldsmith " + WorkerProcess.Quote(Engine.Host) + " " + mode + " " + WorkerProcess.Quote(root) + " " + WorkerProcess.Quote(destination);
            using (Reserve(root, category, destination))
                WorkerProcess.Run(Path.Combine(Engine.Bundle, "WorldsmithExtension.Worker.exe"), arguments, Engine.Bundle, status, "Build failed. Nothing is ready to publish or test.");
        }
    }
}
