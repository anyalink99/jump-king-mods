using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Xml.Linq;

namespace WorldsmithExtension
{
    internal static class Builder
    {
        // the native host looks this up by name and passes three arguments
        internal static void Build(string root, string output, Action<string> status)
        {
            BuildWithCache(root, output, status, null);
        }

        internal static void BuildWithCache(string root, string output, Action<string> status, string reuse)
        {
            if (reuse == null) { Compile(root, output, status, null); return; }
            using (var ledger = new BuildLedger(System.Threading.CancellationToken.None))
            {
                ledger.Load(reuse);
                Compile(root, output, status, reuse);
                ledger.Save(Path.GetDirectoryName(Path.GetFullPath(output)), "worker");
                status(ledger.Stats());
            }
        }

        static void Compile(string root, string output, Action<string> status, string reuse)
        {
            root = Path.GetFullPath(root);
            output = Path.GetFullPath(output);
            Files.PrepareOutput(root, output);
            bool level = File.Exists(Path.Combine(root, "level_settings.xml"));
            string revision = Files.Fingerprint(root);
            string authoring = reuse == null ? Path.Combine(Path.GetDirectoryName(output), "input") : root;
            Directory.CreateDirectory(authoring);
            Directory.CreateDirectory(output);
            string[] sources = Files.Sources(root).ToArray();
            if (reuse == null) Files.CopyDirectories(root, authoring);
            Files.CopyDirectories(authoring, output);
            if (reuse == null) foreach (string file in sources)
            {
                if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Linked files are not supported: " + file);
                string target = Path.Combine(authoring, Files.Relative(root, file));
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                string hash = Files.Hash(file);
                File.Copy(file, target, false);
                if (Files.Hash(target) != hash)
                    throw new IOException("Source changed during snapshot: " + file);
            }

            string config = Path.Combine(root, "worldsmith-extension.xml");
            if (reuse == null && File.Exists(config))
                File.Copy(config, Path.Combine(authoring, "worldsmith-extension.xml"));
            NativeCompiler.Configure(authoring, output);
            var cache = reuse == null ? null : new StudioBuildCache(reuse, output, status);
            Layout layout = null;
            if (level)
            {
                string strip = Path.Combine(authoring, "visual_level.png"), atlas = Path.Combine(authoring, "level.png");
                int fallback = Collision.SourceScreens(authoring);
                if (fallback == 0)
                {
                    if (!File.Exists(Path.Combine(authoring, "level.xnb")))
                        throw new InvalidDataException("Map has no collision source or compiled collision.");
                }
                else
                {
                    layout = Layout.Read(authoring, fallback);
                    bool legacyPlus=Collision.LegacyLayout(authoring,layout);
                    if(legacyPlus)Collision.Scaffold(Path.Combine(output,"level.xnb"),layout.Side);
                    else if (cache != null && cache.CollisionAtlas(authoring, layout, output))
                        status("Reused collision atlas.");
                    else if(layout.Pixel)
                    {
                        Collision.PixelXnb(Path.Combine(authoring,layout.Image+".png"),Path.Combine(output,layout.Image+".xnb"),layout);
                        if(layout.Image!="level")Collision.Scaffold(Path.Combine(output,"level.xnb"));
                    }
                    else using (var source = Collision.Read(layout.Source == "strip" ? strip : atlas))
                        using (var value = Collision.Compile(source, layout))
                        {
                            if (value.Width != layout.Side * 60 || value.Height != layout.Side * 45)
                                throw new InvalidDataException("Atlas dimensions do not match map.xml.");
                            Collision.Xnb(value, Path.Combine(output, "level.xnb"));
                        }

                    var sceneSource = MegaMappingExpansion.MappingFiles.FindSettings(authoring);
                    string scene = sceneSource != null && !sceneSource.Embedded ? sceneSource.FilePath : Path.Combine(authoring, "props", "mega-mapping-expansion", "scene.xml");
                    if (sceneSource != null || File.Exists(scene))
                    {
                        var options = (sceneSource != null ? XDocument.Parse(sceneSource.ReadXml()) : Files.Xml(scene)).Root.Element("Options");
                        int expected = options == null ? 0 : (int? )options.Attribute("expectedScreens") ?? 0;
                        if (expected != 0 && expected != layout.Screens)
                            throw new InvalidDataException((sceneSource != null ? sceneSource.RelativePath : Files.Relative(authoring, scene)) + " expectedScreens does not match the layout.");
                    }
                }
            }

            var inputs = Files.Sources(authoring).ToArray();
            if(level&&layout!=null)
            {
                var platformSource=MegaMappingExpansion.MappingFiles.FindSection(authoring,"MovingPlatforms",MegaMappingExpansion.MovingPlatformPlan.PathName);
                PlatformAuthoring.Validate(authoring,platformSource!=null?platformSource.ReadXml():MegaMappingExpansion.MovingPlatformPlan.DefaultText,layout.Screens);
            }
            var textures = cache != null && String.Equals(Path.GetFileName(Path.GetDirectoryName(output)), "play", StringComparison.OrdinalIgnoreCase)
                ? new PlayTextures() : null;
            int done = 0;
            foreach (string file in inputs)
            {
                string rel = Files.Relative(authoring, file), ext = Path.GetExtension(file).ToLowerInvariant();
                status("Building " + (++done) + "/" + inputs.Length + ": " + rel);
                if (level && (rel.Equals("visual_level.png", StringComparison.OrdinalIgnoreCase) || rel.Equals("visual_level.xnb", StringComparison.OrdinalIgnoreCase) || rel.Equals("level.png", StringComparison.OrdinalIgnoreCase) || (layout != null && rel.Equals("level.xnb", StringComparison.OrdinalIgnoreCase))))
                    continue;
                string destination = Path.Combine(output, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(destination));
                if (Files.CompiledHasSource(file, authoring))
                    continue;
                if (ext == ".png" || ext == ".bmp")
                {
                    // keep source PNGs as well: scene includes can reference them anywhere in the map
                    File.Copy(file, destination, true);
                    if (!(layout != null && layout.Pixel && rel.Equals(layout.Image+".png", StringComparison.OrdinalIgnoreCase)) && !rel.StartsWith("props\\mega-mapping-expansion\\", StringComparison.OrdinalIgnoreCase))
                    {
                        string xnb = Path.ChangeExtension(destination, ".xnb");
                        if (cache == null || !cache.Copy(rel, file, xnb))
                        {
                            if (textures != null && ext == ".png" && !File.Exists(Path.ChangeExtension(file, ".bmp")))
                                textures.Schedule(file, xnb, rel);
                            else CompileAsset(rel, () => NativeCompiler.NativeTexture(file, xnb));
                        }
                    }
                }
                else if (ext == ".wav" || ext == ".mp3")
                {
                    string xnb = Path.ChangeExtension(destination, ".xnb");
                    if (cache == null || !cache.Copy(rel, file, xnb))
                        CompileAsset(rel, () => NativeCompiler.NativeSound(file, xnb, ext));
                }
                else
                    File.Copy(file, destination, true);
            }

            if (cache != null) cache.CompleteCopies();
            if (textures != null) textures.Finish(status);
            if (layout != null)
            {
                layout.SaveMetadata(output);
                // SaveMetadata backs up authoring files. these two are private build copies.
                File.Delete(Layout.Metadata(output) + ".worldsmith-backup");
                var routesSource = MegaMappingExpansion.MappingFiles.Discover(output, "Transitions", MegaMappingExpansion.MappingFiles.Transitions);
                string routesBackup = (routesSource != null && !routesSource.Embedded ? routesSource.FilePath : Path.Combine(output, MegaMappingExpansion.MappingFiles.Transitions)) + ".worldsmith-backup";
                if (File.Exists(routesBackup)) File.Delete(routesBackup);
            }
            SceneAtlases.Pack(output,cache);
            ValidateMapping(output, status);
            if(layout!=null&&layout.Pixel)Collision.ValidatePixelXnb(Path.Combine(output,layout.Image+".xnb"),layout);
            if (level)
            {
                foreach (string required in new[]{"level.xnb", "level_settings.xml", "gui/location_settings.xml", "gui/earthquake_settings.xml", "props/textures/prop_settings.xml", "particles/weather.xml"})
                    if (!File.Exists(Path.Combine(output, required)))
                        throw new InvalidDataException("Missing required map file: " + required);
                ProjectFormat.PrepareMapDirectories(output);
            }

            BuildReceipt.Save(root, output, revision);
            if (cache != null) cache.Finish(status);
            status("Build ready: " + output);
        }

        // the cached atlas, platform textures and authored scene are unchanged. native settings can still affect MME
        internal static void CheckPlayXml(string source, string content, Action<string> status)
        {
            int screens = Collision.SourceScreens(source);
            if (screens > 0)
            {
                Layout layout = Layout.Read(source, screens);
                var platformSource = MegaMappingExpansion.MappingFiles.FindSection(source, "MovingPlatforms", MegaMappingExpansion.MovingPlatformPlan.PathName);
                PlatformAuthoring.Validate(source, platformSource != null ? platformSource.ReadXml() : MegaMappingExpansion.MovingPlatformPlan.DefaultText, layout.Screens);
            }
            if (!PlayLayout.Validated(content)) ValidateMapping(content, status);
            status("Checked native XML and scene references.");
        }

        internal static string Audit(string root)
        {
            var output=new StringWriter();
            var stdout=Console.Out;var stderr=Console.Error;
            try{
                Console.SetOut(output);Console.SetError(output);
                RunCompiler(root,s=>output.WriteLine(s),true);
            }catch(Exception ex){output.WriteLine(ex.GetBaseException().Message);}
            finally{Console.SetOut(stdout);Console.SetError(stderr);}
            return output.ToString();
        }
        static void CompileAsset(string source, Action compile)
        {
            try { compile(); }
            catch (Exception error)
            {
                throw new InvalidDataException("Can't compile " + source + ": " + error.GetBaseException().Message, error);
            }
        }

        static void ValidateMapping(string root,Action<string> status){RunCompiler(root,status,false);}
        static void RunCompiler(string root, Action<string> status,bool audit)
        {
            if (!MegaMappingExpansion.MappingFiles.Exists(root))
                return;
            status("Validating MegaMapping XML");
            string compiler = Path.Combine(Engine.Bundle, "mapping", "SceneCacheCompiler.exe");
            if (!File.Exists(compiler))
                throw new FileNotFoundException("The portable bundle is missing its MegaMapping compiler.", compiler);
            string steam = (string)Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null);
            string game = SteamInstallations.Game(Engine.Bundle, Engine.Host, steam);
            ResolveEventHandler resolver = delegate (object sender, ResolveEventArgs e)
            {
                string name = new AssemblyName(e.Name).Name;
                string path = Path.Combine(game, name + (name == "JumpKing" ? ".exe" : ".dll"));
                return File.Exists(path) ? Assembly.LoadFrom(path) : null;
            };
            AppDomain.CurrentDomain.AssemblyResolve+=resolver;
            try{
            var a = Assembly.LoadFrom(compiler);
            int result = (int)a.EntryPoint.Invoke(null, new object[]{new[]{audit?"--audit":"--validate", root}});
            if (result != 0)
                throw new InvalidDataException("MegaMapping scene validation failed. See the build log.");
            }finally{AppDomain.CurrentDomain.AssemblyResolve-=resolver;}
        }
    }
}
