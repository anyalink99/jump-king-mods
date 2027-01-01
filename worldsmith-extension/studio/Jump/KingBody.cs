using System;
using System.Xml.Linq;

namespace WorldsmithExtension.Studio
{
    internal struct KingBody
    {
        internal readonly int Width,Height;
        internal int Half { get {return Width/2;} }
        internal KingBody(int width,int height){Width=width;Height=height;}
        internal static KingBody From(XElement level)
        {
            int w=18,h=26,value;
            if(level!=null)
            {
                if(Int32.TryParse(AuthorMods.Tag(level,"KingCustomHitboxWidth"),out value)&&value>0&&value<=480)w=value;
                if(Int32.TryParse(AuthorMods.Tag(level,"KingCustomHitboxHeight"),out value)&&value>0&&value<=360)h=value;
            }
            return new KingBody(w,h);
        }
        [ThreadStatic] static string last;
        [ThreadStatic] static KingBody body;
        internal static KingBody Read(string settings)
        {
            if(String.IsNullOrEmpty(settings))return new KingBody(18,26);
            if(last!=settings)
            {
                body=From(MapProject.Parse(settings).Root);
                last=settings;
            }
            return body;
        }
        internal static KingBody For(Document doc)
        {
            string level;
            return doc!=null && doc.Data!=null && doc.Data.Texts.TryGetValue(MapContent.Level,out level)?Read(level):new KingBody(18,26);
        }
    }
}
