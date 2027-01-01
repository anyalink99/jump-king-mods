using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace WorldsmithExtension.Studio
{
    internal sealed class AuthorRow
    {
        internal CanvasObject Item;
        internal string Rooms,Layer,Problem,Type;
        internal bool Definition,Hidden,Inactive;
        internal string Id { get { return (string)Item.Element.Attribute("id") ?? Item.Id; } }
        internal string Search { get { return ToString()+" "+Item.Source+" "+Layer+" "+Item.Element.Attribute("preset")+" "+Item.Element.Attribute("recipe"); } }
        internal bool Here(int room) { return Rooms=="global" || Rooms=="dynamic" || SceneIndex.Includes(Rooms,room); }
        internal bool Shared { get { return Definition || Rooms=="global" || Rooms.Contains("-") || Rooms.Contains(",") ||
            Item.Element.Attribute("preset")!=null || Item.Element.Attribute("recipe")!=null; } }
        public override string ToString()
        {
            return (Problem!=null?"!  ":"")+(Hidden?"◌  ":"")+Id+"   ·   "+Type+"   /   "+Rooms;
        }
    }

    internal sealed partial class SceneIndex
    {
        internal readonly Dictionary<string,XElement> Active=new Dictionary<string,XElement>(StringComparer.OrdinalIgnoreCase);
        internal readonly Dictionary<string,XElement> Parsed=new Dictionary<string,XElement>(StringComparer.OrdinalIgnoreCase);
        internal readonly HashSet<string> Notes=new HashSet<string>();
        internal readonly List<AuthorRow> Records=new List<AuthorRow>();
        internal readonly HashSet<string> Ids=new HashSet<string>();
        internal readonly Dictionary<string,XElement> Library=new Dictionary<string,XElement>();
        internal readonly Dictionary<string,XElement> Presets=new Dictionary<string,XElement>();
        internal static bool IsDefinition(XElement e) {return e.Name=="Recipe" || e.Parent!=null && e.Parent.Name=="Presets";}
        internal static IEnumerable<XElement> Authored(XElement root)
        {
            foreach (var group in root.Elements().Where(e=>e.Name!="Include"))
            {
                if(group.Attribute("id")!=null || group.Attribute("event")!=null || group.Name.LocalName.StartsWith("On"))
                {
                    yield return group;
                    continue;
                }
                foreach(var e in group.Elements().Where(e=>e.Attribute("id")!=null || group.Name=="Screen" || group.Name=="Screens" ||
                    group.Name=="Bindings" || group.Name=="Rules"))yield return e;
            }
        }
        internal static AuthorRow Record(string file,XElement e,string rooms=null)
        {
            string type=(string)e.Attribute("recipe")??(string)e.Attribute("kind")??e.Name.LocalName;
            string name=(string)e.Attribute("id")??(string)e.Attribute("preset")??(string)e.Element("type")??
                (string)e.Element("texture")??(string)e.Element("texture_name")??(string)e.Element("name")??type;
            return new AuthorRow { Item=new CanvasObject {Id=name,Kind=type,Element=e,Source=file},
                Type=type, Layer=SceneObject.Field(e,"layer")??(string)e.Element("layer_mode")??"world",
                Rooms=rooms??SceneObject.Field(e,"screen")??(e.Parent==null?null:(string)e.Parent.Attribute("number")??(string)e.Parent.Attribute("numbers"))??"global",
                Definition=IsDefinition(e) };
        }
        void ReadGraph(Drawing drawing,SceneIndex previous)
        {
            foreach (var p in drawing.Texts)
            {
                source[p.Key]=p.Value;
                if (p.Key!=MapProject.Scene && !p.Value.Contains("<Mapping")) continue;
                try
                {
                    XElement old;
                    Parsed[p.Key]=previous!=null && previous.Parsed.TryGetValue(p.Key,out old) && previous.source[p.Key]==p.Value
                        ? old : MapProject.Parse(p.Value).Root;
                }
                catch (Exception ex) { Notes.Add(p.Key+" · "+ex.Message); }
            }
            var reached=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            ScenePreview.Includes(MapProject.Scene,reached,new HashSet<string>(StringComparer.OrdinalIgnoreCase),Parsed,Notes);
            foreach (var p in ScenePreview.RecipeLibrary) Library[(string)p.Attribute("id")]=p;
            foreach (var p in MegaMappingExpansion.Construction.PlacementCompiler.Catalog()) Presets[(string)p.Attribute("id")]=p;
            foreach (var p in Parsed)
            {
                if (!reached.Contains(p.Key)) continue;
                Active.Add(p.Key,p.Value);
                foreach (var e in Authored(p.Value))
                {
                    var row=Record(p.Key,e);
                    Records.Add(row);
                    string id=(string)e.Attribute("id");
                    if (id==null) continue;
                    if (!Ids.Add(id)) Notes.Add("Duplicate ID · "+id+" · "+p.Key);
                    if (e.Name=="Recipe") Library[id]=e;
                    else if (e.Parent.Name=="Presets") Presets[id]=e;
                }
            }
            foreach(var pair in Active)
                foreach(var local in pair.Value.Descendants("Instance").Where(n=>!n.Ancestors("Recipe").Any()))
                {
                    XElement recipe;
                    if(!Library.TryGetValue((string)local.Attribute("recipe")??"",out recipe))continue;
                    foreach(var part in recipe.Elements().Elements().Attributes("id"))
                        Ids.Add((string)local.Attribute("id")+"."+part.Value);
                }
            var byId=Records.Where(r=>r.Item.Element.Attribute("id")!=null).GroupBy(r=>r.Id).ToDictionary(g=>g.Key,g=>g.First());
            var dynamicScreens=new HashSet<string>(Records.Where(r=>r.Item.Element.Name=="Bind").Select(r=>(string)r.Item.Element.Attribute("target")));
            foreach (var r in Records)
            {
                var node=r.Item.Element;
                var pose=SceneObject.Field(node,"transform");
                AuthorRow target;
                if (pose!=null && byId.TryGetValue(pose,out target))
                {
                    r.Item.Pose=target.Item.Element;
                    r.Item.PoseSource=target.Item.Source;
                    r.Rooms=target.Rooms;
                }
                if (dynamicScreens.Contains((pose??r.Id)+"/screen")) r.Rooms="dynamic";
                if (r.Rooms=="0") r.Rooms="global";
                if (node.Attribute("recipe")!=null && !Library.ContainsKey((string)node.Attribute("recipe"))) r.Problem="Unknown recipe";
                if (node.Attribute("preset")!=null && !Presets.ContainsKey((string)node.Attribute("preset"))) r.Problem="Unknown preset";
                if (pose!=null && !byId.ContainsKey(pose) && !byId.Keys.Any(k=>pose.StartsWith(k+"."))) r.Problem="Unknown transform "+pose;
                if (r.Problem!=null) Notes.Add(r.Id+" · "+r.Problem);
            }
        }

        internal string Free(string seed)
        {
            string stem=Regex.Replace(seed,"[^A-Za-z0-9_.-]","-");
            if (stem=="" || !Regex.IsMatch(stem,"^[A-Za-z_]")) stem="object-"+stem;
            if (stem.Length>84) stem=stem.Substring(0,84);
            int i=1;
            string key=stem;
            while (Ids.Contains(key) || Library.ContainsKey(key) || Presets.ContainsKey(key)) key=stem+"-"+(++i);
            return key;
        }

        internal static IEnumerable<XAttribute> References(XElement node,string id)
        {
            if (string.IsNullOrEmpty(id)) yield break;
            foreach (var a in node.DescendantsAndSelf().Attributes())
            {
                string key=a.Name=="value" ? (string)a.Parent.Attribute("name")??"" : a.Name.LocalName;
                if (!(" transform parent material recipe preset extends source target inputs input eventId controller motion trigger action signal asset texture surface image selection follow occluders capture field deformation mask include exclude ".Contains(" "+key+" ")) || key.Length==0) continue;
                if (a.Value.Split(';',',').Any(t=>t==id || t.StartsWith(id+"/",StringComparison.Ordinal) || t.StartsWith(id+".",StringComparison.Ordinal)))
                    yield return a;
            }
        }
        internal IEnumerable<AuthorRow> Consumers(CanvasObject item)
        {
            if(!IsDefinition(item.Element))return Uses(item.Id);
            return Records.Where(r=>r.Item.Element.DescendantsAndSelf().Attributes().Any(a=>IsLink(a,item.Element,item.Id)));
        }
        internal static bool IsLink(XAttribute a,XElement definition,string id)
        {
            if (a.Value!=id || a.Parent==null)return false;
            if(definition.Name=="Recipe")return a.Name=="recipe" && a.Parent.Name=="Instance";
            return (a.Name=="preset" || a.Name=="extends") && a.Parent.Name==definition.Name;
        }
        internal IEnumerable<AuthorRow> Uses(string id)
        {
            return Records.Where(r=>References(r.Item.Element,id).Any());
        }
    }

    internal sealed class StudioInventory
    {
        readonly Dictionary<string,Tuple<long,string,XElement>> cache=new Dictionary<string,Tuple<long,string,XElement>>(StringComparer.OrdinalIgnoreCase);
        string[] paths;
        internal void Refresh() {paths=null;cache.Clear();}
        static IEnumerable<string> Paths(MapProject map)
        {
            foreach (var folder in new[]{"props","props/hidden_walls","screens/scrolling",MapContent.People+"lines",MapContent.People+"merchant",MapContent.Messages,
                "props/mega-mapping-expansion","screens/mega-mapping-expansion"})
            {
                var dir=map.FileAt(folder);
                if (!Directory.Exists(dir)) continue;
                var files=folder.EndsWith("mega-mapping-expansion") ? Files.Sources(dir).Where(p=>p.EndsWith(".xml",StringComparison.OrdinalIgnoreCase)) : Directory.GetFiles(dir,"*.xml");
                foreach (var file in files) yield return Files.Relative(map.Root,file).Replace('\\','/');
            }
        }
        internal IEnumerable<AuthorRow> Extras(Document doc,SceneIndex graph,bool inactive)
        {
            if (paths==null) paths=Paths(doc.Project).ToArray();
            var drafts=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            foreach (var d in doc.Session.Loaded)
                foreach (var p in d.Data.Texts) drafts[p.Key]=p.Value;
            foreach (var file in paths.Concat(drafts.Keys).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (graph.Active.ContainsKey(file) || !file.EndsWith(".xml",StringComparison.OrdinalIgnoreCase) || file.StartsWith("@")) continue;
                XElement root;
                try
                {
                    string xml;
                    string path=doc.Project.FileAt(file);
                    long ticks=drafts.TryGetValue(file,out xml)?0:File.GetLastWriteTimeUtc(path).Ticks;
                    Tuple<long,string,XElement> old;
                    if (!cache.TryGetValue(file,out old) || old.Item1!=ticks || old.Item2!=xml)
                    {
                        root=MapProject.Parse(xml??File.ReadAllText(path)).Root;
                        cache[file]=Tuple.Create(ticks,xml,root);
                    }
                    else root=old.Item3;
                }
                catch (Exception e) {graph.Notes.Add(file+" · "+e.Message);continue;}
                if (inactive)
                {
                    if(root.Name=="MappingFragment")
                        yield return new AuthorRow{Item=new CanvasObject{Source=file,Id=file,Kind="Fragment",Element=root},Type="Inactive",Rooms="—",Inactive=true};
                    continue;
                }
                var number=Regex.Match(file,@"(?:prop|scroll|hidden_wall)(\d+)\.xml$",RegexOptions.IgnoreCase);
                var room=number.Success ? number.Groups[1].Value : null;
                foreach(var e in root.DescendantsAndSelf().Where(n=>n.Name=="PropData" || n.Name=="Layer" && n.Element("texture")!=null ||
                    n.Name=="RaymanData" || n.Name=="Platform" || n.Name=="SideLink" || n.Name=="Transition" || n.Name=="RavenPosition" ||
                    n.Element("home_screen")!=null || n.Name=="RattmanSettings" || n.Name=="WorldItemState"))
                {
                    string rooms=room??(string)e.Element("home_screen")??(string)e.Element("screen")??(string)e.Attribute("from");
                    yield return SceneIndex.Record(file,e,rooms);
                }
            }
        }
    }
}