using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;

namespace MegaMappingExpansion.Construction
{
    internal sealed partial class SceneProgram
    {
        private readonly Dictionary<string,string> selections=new Dictionary<string,string>(StringComparer.Ordinal);
        internal string Selection(string id,string property)
        {
            string cached;if(selections.TryGetValue(id,out cached))return cached;
            string text=Word(id,property),exclude=Word(id,"exclude");
            if(text==""&&exclude!="")throw new InvalidDataException(id+": exclude needs an explicit selection");
            var tokens=ExpandSelection(id,text,exclude!="");
            if(exclude==""&&!text.Contains("native.scrollingImages")&&!text.Contains("native.props")&&!text.Contains("native.hiddenWalls")&&!text.Contains("propType:")){selections.Add(id,text);return text;}
            if(exclude!=""){
                var removed=ExpandSelection(id,exclude,true);
                tokens.RemoveWhere(t=>removed.Contains(t)||SceneryToken(t)&&removed.Contains(t.Substring(t.IndexOf(':')+1))
                    ||removed.Any(r=>SceneryToken(r)&&r.Substring(r.IndexOf(':')+1)==t));
            }
            // empty capture means the entire frame, keep a filtered selection transparent
            cached=tokens.Count==0&&text!=""?";":string.Join(";",tokens.OrderBy(x=>x,StringComparer.Ordinal));
            selections.Add(id,cached);return cached;
        }
        private HashSet<string> ExpandSelection(string owner,string selection,bool expandTags)
        {
            var result=new HashSet<string>(StringComparer.Ordinal);
            foreach(string token in selection.Split(new[]{';'},StringSplitOptions.RemoveEmptyEntries)){
                if(TargetToken(token))ValidateTarget(token);
                if(expandTags&&token.StartsWith("tag:",StringComparison.Ordinal)){
                    foreach(var c in Components.Values)if(c.Tags.Contains(token.Substring(4)))result.Add(c.Id);
                    continue;
                }
                if(token=="native.scrollingImages"||token=="native.props"||token=="native.hiddenWalls"||token.StartsWith("propType:",StringComparison.Ordinal)){
                    bool wall=token=="native.hiddenWalls",scroll=token=="native.scrollingImages";int matches=0;
                    foreach(var c in Components.Values){
                        if(c.Descriptor.Kind!=(wall?"hiddenWall":scroll?"scrollingImage":"prop")||token.StartsWith("propType:",StringComparison.Ordinal)&&Word(c.Id,"type")!=token.Substring(9))continue;
                        matches++;result.Add((wall?"wall:":scroll?"scroll:":"prop:")+c.Id);
                    }
                    if(matches==0)throw new InvalidDataException(owner+": no controlled objects for "+token);
                    continue;
                }
                string kind=token.StartsWith("sprite:",StringComparison.Ordinal)?"sprite":token.StartsWith("scroll:",StringComparison.Ordinal)?"scrollingImage":token.StartsWith("prop:",StringComparison.Ordinal)?"prop":token.StartsWith("wall:",StringComparison.Ordinal)?"hiddenWall":token.StartsWith("actor:npc.",StringComparison.Ordinal)?"npc":null;
                if(kind!=null){
                    CompiledComponent c;string key=token.Substring(kind=="npc"?10:token.IndexOf(':')+1);
                    if(!Components.TryGetValue(key,out c)||c.Descriptor.Kind!=kind)throw new InvalidDataException(owner+": unknown "+kind+" selector "+token);
                }
                result.Add(token);
            }
            return result;
        }
    }
}
