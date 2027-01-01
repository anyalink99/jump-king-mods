using System;
using System.CodeDom.Compiler;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using Microsoft.CSharp;
using JKRuntime.Modules;

// build-time only. native discovery sees only the generated shell, never any
// CLR type referring to JKRuntime. no per-mod loader or dependency DLL copy
internal static class PackageBuilder
{
    private static string Quote(string s) { return "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\""; }

    private static int InspectPackage(string packagePath)
    {
        string fullPath = Path.GetFullPath(packagePath);
        if (!File.Exists(fullPath)) throw new FileNotFoundException("Package not found", fullPath);
        Assembly shell = Assembly.Load(File.ReadAllBytes(fullPath));
        XElement manifest;
        using (Stream stream = shell.GetManifestResourceStream("JKRuntime.Manifest"))
        {
            if (stream == null)
            {
                Console.WriteLine("File: " + fullPath);
                Console.WriteLine("Kind: Native Jump King mod (no JKRuntime.Manifest resource)");
                return 0;
            }
            manifest = XElement.Load(stream);
        }
        int schema = (int)manifest.Attribute("schema");
        int major = (int)manifest.Attribute("apiMajor");
        int minor = (int)manifest.Attribute("apiMinor");
        string expectedHash = (string)manifest.Attribute("sha256");
        string actualHash = "<missing>";
        using (Stream modStream = shell.GetManifestResourceStream("JKRuntime.Module"))
        {
            if (modStream != null)
            {
                using (var buffer = new MemoryStream())
                {
                    modStream.CopyTo(buffer);
                    using (var sha = SHA256.Create())
                        actualHash = BitConverter.ToString(sha.ComputeHash(buffer.ToArray())).Replace("-", "");
                }
            }
        }
        bool hashOk = string.Equals(expectedHash, actualHash, StringComparison.OrdinalIgnoreCase);
        bool apiOk = schema == 1 && major == JKRuntime.RuntimeApi.ApiMajor && minor >= 0 && minor <= JKRuntime.RuntimeApi.ApiMinor;
        Console.WriteLine("Package:  " + fullPath);
        Console.WriteLine("Module:   " + (string)manifest.Attribute("id") + " (" + (string)manifest.Attribute("name") + ")");
        Console.WriteLine("Version:  " + (string)manifest.Attribute("version") + " | Assembly: " + (string)manifest.Attribute("assembly"));
        Console.WriteLine("Entry:    " + (string)manifest.Attribute("entry"));
        Console.WriteLine("Schema:   " + schema + " | Target API: " + major + "." + minor
            + " (current Runtime " + JKRuntime.RuntimeApi.Version + " / API " + JKRuntime.RuntimeApi.ApiMajor + "." + JKRuntime.RuntimeApi.ApiMinor + ") => "
            + (apiOk ? "COMPATIBLE" : "INCOMPATIBLE"));
        Console.WriteLine("Payload:  " + actualHash + " => " + (hashOk ? "OK" : "MISMATCH (expected " + expectedHash + ")"));
        foreach (string tag in new[] { "requires", "provides", "before", "after" })
        {
            string[] values = manifest.Elements(tag).Select(e => e.Value).ToArray();
            if (values.Length > 0) Console.WriteLine(tag.PadRight(9) + " " + string.Join(", ", values));
        }
        bool depsOk = true;
        string dir = Path.GetDirectoryName(fullPath);
        foreach (XElement dep in manifest.Elements("assemblyReference"))
        {
            string file = (string)dep.Attribute("file");
            string kind = (string)dep.Attribute("kind") ?? "legacy";
            string depHash = (string)dep.Attribute("sha256");
            string depPath = Path.Combine(dir, file);
            string status;
            if (!File.Exists(depPath))
            {
                status = kind == "shared-engine" || kind == "shared-api" ? "EXTERNAL (not beside package)" : "MISSING";
                if (kind == "private") depsOk = false;
            }
            else
            {
                string observed;
                using (var sha = SHA256.Create()) observed = BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(depPath))).Replace("-", "");
                bool match = string.Equals(observed, depHash, StringComparison.OrdinalIgnoreCase);
                status = match ? "OK" : "HASH MISMATCH";
                if (!match) depsOk = false;
            }
            Console.WriteLine("Dep:      " + file + " [" + kind + "] => " + status);
        }
        return (apiOk && hashOk && depsOk) ? 0 : 2;
    }

    public static int Main(string[] args)
    {
        try
        {
            if (args.Length >= 2 && (args[0] == "--inspect" || args[0] == "inspect"))
                return InspectPackage(args[1]);
            string payload = Path.GetFullPath(args[0]), output = Path.GetFullPath(args[1]);
            string game = Path.GetFullPath(args[2]);
            // record explicit package refs by identity and hash
            // runtime can resolve only these sibling files, no scanning mod or Workshop
            // directories for whatever assemblies happen to be there
            string[] shared = args.Skip(3).Where(a=>a.StartsWith("--shared-api=",StringComparison.Ordinal)).Select(a=>a.Substring(13)).ToArray();
            string[] references = args.Skip(3).Where(a=>!a.StartsWith("--shared-api=",StringComparison.Ordinal)).Select(Path.GetFullPath).ToArray();
            if(shared.Distinct().Count()!=shared.Length || shared.Any(name=>name=="0Harmony" || !references.Any(path=>AssemblyName.GetAssemblyName(path).Name==name)))
                throw new InvalidDataException("Shared API declarations must name distinct explicit references");
            foreach (string reference in references) Assembly.LoadFrom(reference);
            Assembly assembly = Assembly.LoadFrom(payload);
            Type entry = assembly.GetTypes().Single(t => t.IsDefined(typeof(RuntimeModuleAttribute), false));
            var module = (RuntimeModuleAttribute)Attribute.GetCustomAttribute(entry, typeof(RuntimeModuleAttribute));
            byte[] hash; using (var sha = SHA256.Create()) hash = sha.ComputeHash(File.ReadAllBytes(payload));
            var manifest = new XElement("module", new XAttribute("schema", 1),
                new XAttribute("id", module.Id), new XAttribute("name", module.Name),
                new XAttribute("apiMajor", JKRuntime.RuntimeApi.ApiMajor),
                new XAttribute("apiMinor", JKRuntime.RuntimeApi.ApiMinor),
                new XAttribute("entry", entry.FullName), new XAttribute("assembly", assembly.GetName().Name),
                new XAttribute("version", assembly.GetName().Version),
                new XAttribute("sha256", BitConverter.ToString(hash).Replace("-", "")));
            foreach (string required in module.Requires ?? new string[0]) manifest.Add(new XElement("requires", required));
            foreach (string provided in module.Provides ?? new string[0]) manifest.Add(new XElement("provides", provided));
            foreach (string before in module.Before ?? new string[0]) manifest.Add(new XElement("before", before));
            foreach (string after in module.After ?? new string[0]) manifest.Add(new XElement("after", after));
            foreach (string reference in references)
            {
                AssemblyName identity = AssemblyName.GetAssemblyName(reference);
                byte[] referenceHash;
                using (var sha = SHA256.Create()) referenceHash = sha.ComputeHash(File.ReadAllBytes(reference));
                manifest.Add(new XElement("assemblyReference",
                    new XAttribute("name", identity.Name),
                    new XAttribute("kind", identity.Name=="0Harmony"?"shared-engine":shared.Contains(identity.Name)?"shared-api":"private"),
                    new XAttribute("fullName", identity.FullName),
                    new XAttribute("file", Path.GetFileName(reference)),
                    new XAttribute("sha256", BitConverter.ToString(referenceHash).Replace("-", ""))));
            }
            string manifestPath = Path.Combine(Path.GetDirectoryName(payload), "module.xml");
            manifest.Save(manifestPath);
            var code = new StringBuilder();
            code.Append("using System; using System.Linq; using System.Reflection; using JumpKing.Mods; using JumpKing.PauseMenu; using BehaviorTree;\n");
            code.Append("[assembly: AssemblyVersion(" + Quote(assembly.GetName().Version.ToString()) + ")]\n");
            code.Append("[JumpKingMod(" + Quote(module.Name) + ")] public static class PackageEntry {\n");
            code.Append(@"private static object Call(string method, params object[] args) {
                var runtime = AppDomain.CurrentDomain.GetAssemblies().SingleOrDefault(a => a.GetName().Name == ""JKRuntime"");
                if(runtime == null) throw new InvalidOperationException(""This mod requires JK Runtime. Install/enable the runtime and restart Jump King."");
                try { return runtime.GetType(""JKRuntime.PackageHost"", true).GetMethod(method).Invoke(null,args); }
                catch(TargetInvocationException e) { throw new InvalidOperationException(""JK Runtime package: "" + e.InnerException.Message, e.InnerException); }
            }
            [BeforeLevelLoad] public static void RequireRuntime() { Call(""Discover""); }
            ");
            foreach (MethodInfo method in entry.GetMethods(BindingFlags.Public | BindingFlags.Static))
            {
                string attribute = method.IsDefined(typeof(MainMenuItemSettingAttribute), false) ? "MainMenuItemSetting" :
                    method.IsDefined(typeof(PauseMenuItemSettingAttribute), false) ? "PauseMenuItemSetting" : null;
                if (attribute == null) continue;
                if (method.GetParameters().Length != 2 || !typeof(BehaviorTree.IBTSimpleMenuItem).IsAssignableFrom(method.ReturnType))
                    throw new InvalidOperationException("Invalid menu factory: " + method.Name);
                code.Append("[" + attribute + "] public static IBTSimpleMenuItem " + method.Name + "(object factory, GuiFormat format) { return (IBTSimpleMenuItem)Call(\"Menu\", " + Quote(module.Id) + ", " + Quote(method.Name) + ", factory, format); }\n");
            }
            code.Append("}");
            var parameters = new CompilerParameters(new[] { "System.dll", "System.Core.dll", Path.Combine(game, "JumpKing.exe"), Path.Combine(game, "MonoGame.Framework.dll") }, output);
            parameters.CompilerOptions = "/optimize+ /langversion:5 /resource:\"" + payload + "\",JKRuntime.Module /resource:\"" + manifestPath + "\",JKRuntime.Manifest";
            using (var compiler = new CSharpCodeProvider())
            {
                var result = compiler.CompileAssemblyFromSource(parameters, code.ToString());
                if (result.Errors.HasErrors) throw new InvalidOperationException(string.Join("\n", result.Errors.Cast<CompilerError>().Select(e => e.ToString())));
            }
            Console.WriteLine("[OK] Runtime package: " + module.Id + " -> " + output);
            return 0;
        }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
    }
}
