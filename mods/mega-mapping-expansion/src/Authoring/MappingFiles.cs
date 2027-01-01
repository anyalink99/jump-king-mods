using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

namespace MegaMappingExpansion
{
    // Worldsmith shares these file boundaries, so don't add game types here
    internal static class MappingFiles
    {
        internal const string Settings="mapping_settings.xml";
        internal const string Transitions="screens/mega-mapping-expansion/transitions.xml";
        internal const string Materials="screens/mega-mapping-expansion/materials.xml";
        internal static readonly string[] EmbeddedPlanSections={"Transitions","Materials","MovingPlatforms","CollisionShapes"};
        private static readonly string[] Sections={"MapLayout","Physics","Assets","Components","Graph","Bindings","Variables","Effects","Rules","Exports","Trees","Recipes","Instances","Include","Paints","Presets","Screen","Screens","Timeline","Transitions","Materials","MovingPlatforms","CollisionShapes"};
        private static readonly HashSet<string> Compact=new HashSet<string>(("Template ForEach Use Global HUD Region Animation Notifications OnLand OnGrounded OnFall OnJump OnCharge OnIdle OnVisit OnReturn OnRegionEnter OnRegionExit OnCollect OnDeath RoomTemplate Object Quest InputAction InputSequence Dialogue SpawnPool Logic Rule Binding Condition Conditions RoomState Interactable LightSensor Pulse Oscillate Spin Orbit Noise FollowPath Proximity Counters Gameplay Player TimeControl Cutscene On OnChanged OnReached OnEnter OnExit OnTrue OnFalse OnCrossed OnHeld Every After OnFirstVisit OnLoad OnRestart OnCompleted "+
            "Counter Flag Switch Latch Timer Stopwatch Cooldown Meter Progress Accumulator Gate TriggerGroup Sequence RandomChoice RandomRange WeightedChoice ShuffleBag MultiGate FlipFlop DoOnce Threshold Lookup Blackboard StateMachine Path KeyframeTrack Animate Echo History Recorder Checkpoint SavePoint Trial Route").Split(' '));

        private static readonly HashSet<string> SkippedTopDirs=new HashSet<string>(StringComparer.OrdinalIgnoreCase){"audio","font","king","particles","docs","examples","sdk","reference","recipes"};
        private static readonly HashSet<string> SkippedRelDirs=new HashSet<string>(StringComparer.OrdinalIgnoreCase){
            "props/textures","props/hidden_walls","props/mega-mapping-expansion/preview",
            "screens/background","screens/midground","screens/foreground","screens/scrolling","jk-runtime/modules"
        };
        private static readonly HashSet<string> SkippedFileNames=new HashSet<string>(StringComparer.OrdinalIgnoreCase){
            "level_settings.xml","location_settings.xml","earthquake_settings.xml","skin_settings.xml","set_settings.xml","cosmetic_settings.xml","values.xml"
        };
        private static readonly HashSet<string> IgnoredRootTags=new HashSet<string>(StringComparer.Ordinal){
            "LevelSettings","PropCollection","RaymanCollection","OldManSettings","MerchantSettings","LocationSettings",
            "AmbienceSaveValues","SkinSettings","EarthquakeSettings","SetSettings","ReskinSettings","ScrollingBackground","ScrollingLayer","ModuleManifest","MappingFragment"
        };

        internal sealed class ConfigSource
        {
            internal string RootTag,FilePath,RelativePath,XmlText;
            internal bool Embedded;
            internal string ReadXml(){return Embedded?XmlText:File.ReadAllText(FilePath);}
        }

        private sealed class ConfigIndex
        {
            internal readonly List<ConfigSource> Sources=new List<ConfigSource>();
            internal readonly Dictionary<string,string> Errors=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        }

        // only share discovery within one synchronous read. an edit can change any nested file
        [ThreadStatic] private static ReadScope current;
        private sealed class ReadScope:IDisposable
        {
            internal readonly Dictionary<string,ConfigIndex> Roots=new Dictionary<string,ConfigIndex>(StringComparer.OrdinalIgnoreCase);
            private readonly ReadScope previous=current;
            public void Dispose(){if(current==this)current=previous;}
        }
        internal static IDisposable BeginRead(){return current=new ReadScope();}
        internal static IDisposable ShareRead(){return current==null?BeginRead():null;}

        internal static bool Standalone(string name){return Compact.Contains(name)||name=="Screen"||name=="Screens"||name=="Timeline";}
        internal static XmlDocument Open(string path)
        {
            var document=new XmlDocument{XmlResolver=null};
            using(var reader=XmlReader.Create(path,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=2000000}))document.Load(reader);return document;
        }
        internal static XmlDocument OpenXml(string xmlText)
        {
            var document=new XmlDocument{XmlResolver=null};
            using(var reader=XmlReader.Create(new StringReader(xmlText),new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=2000000}))document.Load(reader);return document;
        }
        internal static XmlDocument OpenPainted(string path,string root)
        {
            var xml=Open(path);if(xml.SelectSingleNode("//Paint[*]")==null)return xml;
            var source=XDocument.Parse(xml.OuterXml);
            var result=new XmlDocument{XmlResolver=null};result.LoadXml(Construction.PaintedAreas.Expand(source,root).ToString());return result;
        }
        internal static XmlDocument OpenPaintedXml(string xmlText,string root)
        {
            var xml=OpenXml(xmlText);if(xml.SelectSingleNode("//Paint[*]")==null)return xml;
            var source=XDocument.Parse(xml.OuterXml);
            var result=new XmlDocument{XmlResolver=null};result.LoadXml(Construction.PaintedAreas.Expand(source,root).ToString());return result;
        }

        internal static ConfigSource FindSettings(string root){return Discover(root,"MappingSettings",Settings);}

        internal static ConfigSource FindSection(string root,string rootTag,string legacyPath)
        {
            if(string.IsNullOrWhiteSpace(root)||!Directory.Exists(root))return null;
            ConfigSource standalone,embedded;
            using(ShareRead())
            {
                standalone=Discover(root,rootTag,legacyPath);
                embedded=FindEmbeddedInSettings(root,rootTag,standalone==null?null:standalone.FilePath);
            }
            if(standalone!=null&&embedded!=null)
                throw new InvalidDataException("Duplicate "+rootTag+" config: "+standalone.RelativePath+" and "+embedded.RelativePath+". Keep only one.");
            return embedded??standalone;
        }

        internal static string NormalizeAssetPath(string mapRoot,string currentFilePath,string targetPath)
        {
            if(string.IsNullOrWhiteSpace(targetPath))return targetPath;
            bool explicitLocal=targetPath.StartsWith("./",StringComparison.Ordinal)||targetPath.StartsWith(".\\",StringComparison.Ordinal)
                ||targetPath.StartsWith("../",StringComparison.Ordinal)||targetPath.StartsWith("..\\",StringComparison.Ordinal);
            if(!explicitLocal||string.IsNullOrWhiteSpace(currentFilePath))return targetPath;
            string fullRoot=NormalizeRoot(mapRoot);
            string boundary=fullRoot+Path.DirectorySeparatorChar;
            string combined=Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(currentFilePath)),targetPath));
            if(!combined.StartsWith(boundary,StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Asset path escapes map root: "+targetPath);
            return combined.Substring(boundary.Length).Replace('\\','/');
        }

        internal static XmlElement SettingsLayout(string root)
        {
            var settings=SettingsRoot(FindSettings(root));
            return settings==null?null:settings["MapLayout"];
        }
        internal static XmlElement SettingsRoot(ConfigSource source)
        {
            if(source==null)return null;
            var entry=OpenXml(source.ReadXml()).DocumentElement;
            string label=source.RelativePath;
            if(entry==null||entry.Name!="MappingSettings"||entry.GetAttribute("version")!="1")throw new InvalidDataException(label+": expected MappingSettings version 1");
            foreach(XmlAttribute attribute in entry.Attributes)if(attribute.Name!="version"&&attribute.Name!="saveId")throw new InvalidDataException(label+": unknown @"+attribute.Name);
            var seen=new HashSet<string>(StringComparer.Ordinal);
            foreach(XmlNode node in entry.ChildNodes)
            {
                var section=node as XmlElement;
                if(section==null){if(node.NodeType==XmlNodeType.Text||node.NodeType==XmlNodeType.CDATA)throw new InvalidDataException(label+": unexpected text");continue;}
                if(!Compact.Contains(section.Name)&&(Array.IndexOf(Sections,section.Name)<0||(section.Name!="Include"&&section.Name!="Screen"&&section.Name!="Screens"&&section.Name!="Timeline"&&!seen.Add(section.Name))))throw new InvalidDataException(label+": unknown or duplicate section "+section.Name);
            }
            return entry;
        }
        internal static bool Exists(string root)
        {
            if(string.IsNullOrWhiteSpace(root)||!Directory.Exists(root))return false;
            using(ShareRead())return FindSettings(root)!=null||Discover(root,"Transitions",Transitions)!=null||Discover(root,"MovingPlatforms",MovingPlatformPlan.PathName)!=null||Discover(root,"Materials",Materials)!=null||Discover(root,"CollisionShapes","screens/mega-mapping-expansion/collision-shapes.xml")!=null;
        }
        internal static XmlElement Links(string root)
        {
            var source=FindSection(root,"Transitions",Transitions);if(source==null)return null;
            var entry=OpenPaintedXml(source.ReadXml(),root).DocumentElement;
            string label=source.RelativePath;
            if(entry==null||entry.Name!="Transitions"||entry.GetAttribute("version")!="1")throw new InvalidDataException(label+": expected Transitions version 1");
            foreach(XmlNode node in entry.ChildNodes)if(node is XmlElement&&Array.IndexOf(new[]{"SideLink","Pool","Exit","SchemePool","Reroll"},node.Name)<0)throw new InvalidDataException(label+": unknown transition "+node.Name);return entry;
        }

        internal static ConfigSource Discover(string root,string rootTag,string legacyRelativePath=null)
        {
            if(string.IsNullOrWhiteSpace(root)||!Directory.Exists(root))return null;
            string fullRoot=NormalizeRoot(root);
            ConfigIndex index;
            if(current==null||!current.Roots.TryGetValue(fullRoot,out index))
            {
                index=Scan(fullRoot);
                if(current!=null)current.Roots.Add(fullRoot,index);
            }
            var matches=index.Sources.Where(source=>source.RootTag==rootTag).ToList();
            if(matches.Count==1)return matches[0];
            if(matches.Count>1)
                throw new InvalidDataException("Duplicate "+rootTag+" config files: "+string.Join(", ",matches.OrderBy(m=>m.RelativePath,StringComparer.Ordinal).Select(m=>m.RelativePath))+". Keep only one.");
            if(!string.IsNullOrWhiteSpace(legacyRelativePath))
            {
                string norm=legacyRelativePath.Replace('\\','/').TrimStart('/');
                string err;
                if(index.Errors.TryGetValue(norm,out err))throw new InvalidDataException(err);
                string fileName=Path.GetFileName(norm);
                foreach(var pair in index.Errors)
                    if(string.Equals(Path.GetFileName(pair.Key),fileName,StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException(pair.Value);
            }
            return null;
        }

        private static ConfigIndex Scan(string fullRoot)
        {
            string boundary=fullRoot+Path.DirectorySeparatorChar;
            var index=new ConfigIndex();
            var visited=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var containerErrors=new List<string>();
            var dirs=new Stack<string>();
            dirs.Push(fullRoot);
            int inspected=0;
            while(dirs.Count>0)
            {
                string dir=dirs.Pop();
                string[] subs;
                try{subs=Directory.GetDirectories(dir);}catch{continue;}
                Array.Sort(subs,StringComparer.OrdinalIgnoreCase);
                for(int i=subs.Length-1;i>=0;i--)if(!SkipDir(boundary,subs[i]))dirs.Push(subs[i]);
                string[] files;
                try{files=Directory.GetFiles(dir,"*.xml");}catch{continue;}
                Array.Sort(files,StringComparer.OrdinalIgnoreCase);
                foreach(string file in files)
                {
                    string rel=file.Substring(boundary.Length).Replace('\\','/');
                    if(SkipFile(rel))continue;
                    if(++inspected>4096)break;
                    ScanFile(boundary,file,rel,visited,index,containerErrors,0);
                }
                if(inspected>4096)break;
            }
            if(containerErrors.Count>0)throw new InvalidDataException(containerErrors[0]);
            return index;
        }

        private static ConfigSource FindEmbeddedInSettings(string root,string rootTag,string standaloneFullPath)
        {
            var settings=FindSettings(root);
            if(settings==null)return null;
            string fullRoot=NormalizeRoot(root);
            string boundary=fullRoot+Path.DirectorySeparatorChar;
            var found=new List<ConfigSource>();
            var active=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            CollectEmbedded(settings.FilePath,settings.RelativePath,settings.Embedded?settings.XmlText:null,fullRoot,boundary,rootTag,standaloneFullPath,active,found,0);
            if(found.Count==0)return null;
            if(found.Count>1)
                throw new InvalidDataException("Duplicate "+rootTag+" section inside "+settings.RelativePath+": "+string.Join(", ",found.Select(f=>f.RelativePath)));
            return found[0];
        }

        private static void CollectEmbedded(string filePath,string label,string inlineText,string fullRoot,string boundary,string rootTag,string standaloneFullPath,HashSet<string> active,List<ConfigSource> found,int depth)
        {
            if(depth>16)return;
            string key=inlineText!=null?label:Path.GetFullPath(filePath);
            if(!active.Add(key))return;
            try
            {
                XElement root;
                var readerSettings=new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=2000000};
                using(TextReader tr=inlineText!=null?(TextReader)new StringReader(inlineText):File.OpenText(filePath))
                using(var reader=XmlReader.Create(tr,readerSettings))
                    root=XElement.Load(reader,LoadOptions.SetLineInfo);
                if(root.Name!="MappingSettings"&&root.Name!="MappingFragment")return;
                foreach(var child in root.Elements())
                {
                    if(child.Name.LocalName==rootTag)
                    {
                        found.Add(new ConfigSource{RootTag=rootTag,FilePath=filePath,RelativePath=label+"#"+rootTag,XmlText=child.ToString(SaveOptions.DisableFormatting),Embedded=true});
                    }
                    else if(child.Name.LocalName=="Include")
                    {
                        string src=(string)child.Attribute("src");
                        if(string.IsNullOrWhiteSpace(src))continue;
                        string target=Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(filePath)),src));
                        if(!target.StartsWith(boundary,StringComparison.OrdinalIgnoreCase)||!File.Exists(target))continue;
                        // if mapping_settings explicitly includes the same standalone file, don't double-count it
                        if(standaloneFullPath!=null&&string.Equals(target,Path.GetFullPath(standaloneFullPath),StringComparison.OrdinalIgnoreCase))continue;
                        string targetRel=target.Substring(boundary.Length).Replace('\\','/');
                        CollectEmbedded(target,targetRel,null,fullRoot,boundary,rootTag,standaloneFullPath,active,found,depth+1);
                    }
                }
            }
            catch(XmlException){}
            finally{active.Remove(key);}
        }

        private static void ScanFile(string boundary,string file,string rel,HashSet<string> visited,ConfigIndex index,List<string> containerErrors,int depth)
        {
            if(depth>16){containerErrors.Add(rel+": MapConfig include depth exceeded");return;}
            if(!visited.Add(Path.GetFullPath(file)))return;
            FileInfo info;try{info=new FileInfo(file);}catch{return;}
            if(!info.Exists||info.Length==0||info.Length>16L*1024*1024)return;
            string tag;
            try{tag=PeekRootTag(file);}
            catch(Exception ex){if(!index.Errors.ContainsKey(rel))index.Errors.Add(rel,rel+": "+ex.Message);return;}
            if(string.IsNullOrEmpty(tag)||IgnoredRootTags.Contains(tag))return;
            if(tag=="MapConfig")
            {
                try
                {
                    XElement doc;
                    using(var reader=XmlReader.Create(file,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=16*1024*1024}))
                        doc=XElement.Load(reader,LoadOptions.SetLineInfo);
                    if(doc.Name!="MapConfig"||(string)doc.Attribute("version")!="1")
                        throw new InvalidDataException("Expected MapConfig version=\"1\"");
                    foreach(var child in doc.Elements())
                    {
                        string name=child.Name.LocalName;
                        if(name=="Include")
                        {
                            string src=(string)child.Attribute("src");
                            if(string.IsNullOrWhiteSpace(src))throw new InvalidDataException("MapConfig Include requires src");
                            string target=Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(file)),src));
                            if(!target.StartsWith(boundary,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("MapConfig Include escapes map root: "+src);
                            if(!File.Exists(target))throw new InvalidDataException("Included config not found: "+src);
                            string targetRel=target.Substring(boundary.Length).Replace('\\','/');
                            ScanFile(boundary,target,targetRel,visited,index,containerErrors,depth+1);
                        }
                        else
                        {
                            index.Sources.Add(new ConfigSource{RootTag=name,FilePath=file,RelativePath=rel+"#"+name,XmlText=child.ToString(SaveOptions.DisableFormatting),Embedded=true});
                        }
                    }
                }
                catch(Exception ex){containerErrors.Add(rel+": "+ex.Message);}
                return;
            }
            index.Sources.Add(new ConfigSource{RootTag=tag,FilePath=file,RelativePath=rel,Embedded=false});
        }

        private static string PeekRootTag(string path)
        {
            using(var stream=File.OpenRead(path))
            using(var reader=XmlReader.Create(stream,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=65536}))
            {
                while(reader.Read())
                    if(reader.NodeType==XmlNodeType.Element)
                        return string.IsNullOrEmpty(reader.NamespaceURI)?reader.LocalName:null;
            }
            return null;
        }
        private static string NormalizeRoot(string root){return Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar);}
        private static bool SkipDir(string boundary,string dir)
        {
            string name=Path.GetFileName(dir);
            if(string.IsNullOrEmpty(name)||name[0]=='.')return true;
            // a nested subfolder with its own level_settings.xml or level.xnb is a separate map/build copy, not a config folder
            if(File.Exists(Path.Combine(dir,"level_settings.xml"))||File.Exists(Path.Combine(dir,"level.xnb"))||File.Exists(Path.Combine(dir,"project.toml")))return true;
            string rel=dir.Substring(boundary.Length).Replace('\\','/');
            if(rel.IndexOf('/')<0&&SkippedTopDirs.Contains(rel))return true;
            return SkippedRelDirs.Contains(rel);
        }
        private static bool SkipFile(string rel)
        {
            string name=Path.GetFileName(rel);
            if(string.IsNullOrEmpty(name)||name[0]=='.')return true;
            if(SkippedFileNames.Contains(name))return true;
            if(name.EndsWith(".Settings.xml",StringComparison.OrdinalIgnoreCase))return true;
            if(rel.StartsWith("props/prop",StringComparison.OrdinalIgnoreCase)&&rel.IndexOf('/',6)<0)return true;
            if(rel.StartsWith("ending/custom_",StringComparison.OrdinalIgnoreCase)&&rel.IndexOf('/',7)<0)return true;
            return false;
        }
    }
}
