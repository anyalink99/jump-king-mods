using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Xml.Linq;

namespace WorldsmithExtension.Studio
{
    internal static partial class MapContent
    {
        internal static int FirstScreen(XElement section)
        {
            return 1 + section.ElementsBeforeSelf("AmbienceSave").Sum(e => Math.Max(0, Math.Min(4096, Number(e,"screens"))));
        }

        internal static bool IncludesScreen(XElement section, int screen)
        {
            int offset = screen - FirstScreen(section);
            return offset >= 0 && offset < Number(section,"screens");
        }

        internal static void IsolateScreen(XElement section, int screen)
        {
            int span = Require(section,"screens",1,4096);
            int before = screen - FirstScreen(section), after = span - before - 1;
            if (before < 0 || after < 0) throw new InvalidDataException("This section doesn't cover room " + screen + ".");
            if (before > 0)
            {
                var prefix = new XElement(section);
                prefix.SetElementValue("screens",before);
                section.AddBeforeSelf(prefix);
            }
            if (after > 0)
            {
                var suffix = new XElement(section);
                suffix.SetElementValue("screens",after);
                section.AddAfterSelf(suffix);
            }
            section.SetElementValue("screens",1);
        }

        internal static void CheckAudio(XElement root)
        {
            int total = 0;
            foreach (var section in root.Elements("sections").Elements("AmbienceSave"))
            {
                total += Require(section,"screens",1,4096);
                if (total > 4096) throw new InvalidDataException("Audio sections exceed 4096 rooms.");
                foreach (var sound in section.Elements("ambience").Elements("Ambience"))
                {
                    if (String.IsNullOrWhiteSpace(Read(sound,"name"))) throw new InvalidDataException("Choose a sound for room " + FirstScreen(section) + ".");
                    if (sound.Element("volume") != null) DecimalField(sound,"volume",0,float.MaxValue);
                }
            }
            var keys = new HashSet<string>();
            foreach (var entry in root.Elements("special_info").Elements("AmbienceInfo"))
            {
                string name = Read(entry,"name");
                if (String.IsNullOrWhiteSpace(name)) throw new InvalidDataException("Choose a sound.");
                if (!keys.Add(name)) throw new InvalidDataException("Duplicate sound settings for " + name + ".");
                foreach (var fade in new[] {"fade_in_length","fade_out_length"})
                    if (entry.Element(fade) != null) DecimalField(entry,fade,0,float.MaxValue);
            }
        }
    }

    internal sealed partial class Shell
    {
        const string EmptyAudio = "<AmbienceSaveValues><special_info/><sections/></AmbienceSaveValues>";

        string[] SoundNames(bool events, XElement root)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            var folders = new List<string> { Doc.Project.FileAt(events ? "audio/music/event_music" : "audio/background") };
            string game = PreparedMap.Game(AppDomain.CurrentDomain.BaseDirectory);
            if (game != null) folders.Add(Path.Combine(game,"Content",events ? "audio/event_sfx" : "audio/background"));
            foreach (string folder in folders.Where(Directory.Exists))
                foreach (string path in Directory.EnumerateFiles(folder))
                    if (new[] { ".xnb",".wav",".mp3",".ogg" }.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase))
                        names.Add(Path.GetFileNameWithoutExtension(path));
            foreach (var value in root.Descendants(events ? "song_name" : "name"))
                if (!String.IsNullOrWhiteSpace(value.Value)) names.Add(value.Value);
            return names.OrderBy(n => n).ToArray();
        }

        static ComboBox SoundChoice(XElement entry, string field, string[] names)
        {
            var choice = new ComboBox { IsEditable = true, ItemsSource = names, Text = MapContent.Read(entry,field),
                Margin = new Thickness(2), VerticalContentAlignment = VerticalAlignment.Center, MaxDropDownHeight = 260 };
            choice.AddHandler(TextBox.TextChangedEvent, new TextChangedEventHandler((s,e) =>
            {
                var input = e.OriginalSource as TextBox;
                if (input != null && input.Text != MapContent.Read(entry,field))
                    MapContent.Find(entry,field,true).Value = input.Text;
            }));
            return choice;
        }

        void MusicEvents()
        {
            RequireMap();
            var page = new ContentPage(this);
            var root = page.Xml(MapContent.Events,"<JingleEventSettings><events/></JingleEventSettings>");
            var names = SoundNames(true,root);
            int here = Doc.Project.Screen;
            page.Records(root,"events","Event",() => new XElement("Event",new XElement("screen",here),new XElement("song_name","")),
                item => MapContent.Read(item,"screen") + "   " + MapContent.Read(item,"song_name"),item =>
                {
                    page.ScreenField("Screen",item,"screen");
                    page.Group("EVENT SOUND");
                    page.Fields.Children.Add(SoundControl(item,"song_name",names));
                },root.Elements("events").Elements("Event").FirstOrDefault(e => MapContent.Number(e,"screen") == here));
            page.Show("Music events",MapContent.Events,xml =>
            {
                foreach (var item in xml.Elements("events").Elements("Event"))
                {
                    MapContent.Require(item,"screen",1,page.Owner.Project.Count);
                    if (String.IsNullOrWhiteSpace(MapContent.Read(item,"song_name"))) throw new InvalidDataException("Choose an event sound.");
                }
            });
        }

        void SoundProperties()
        {
            RequireMap();
            var page = new ContentPage(this);
            var root = page.Xml(MapContent.Audio,EmptyAudio);
            var names = SoundNames(false,root);
            page.Records(root,"special_info","AmbienceInfo",() => new XElement("AmbienceInfo",new XElement("name",""),new XElement("type","Ambience")),
                entry => MapContent.Read(entry,"name"),entry =>
                {
                    page.Fields.Children.Add(SoundControl(entry,"name",names));
                    page.Select("Channel",entry,"type","Music SFX Ambience");
                    page.Flag("Restart on entry",entry,"restart");
                    page.Group("FADES   ·   SECONDS");
                    foreach (var key in new[] {"fade_in_length","fade_out_length"})
                        page.Field(key == "fade_in_length" ? "Fade in" : "Fade out",MapContent.Read(entry,key),value =>
                        {
                            if (String.IsNullOrWhiteSpace(value)) entry.SetElementValue(key,null);
                            else MapContent.Find(entry,key,true).Value = value;
                        });
                });
            page.Show("Sound settings",MapContent.Audio,MapContent.CheckAudio);
        }

        void BackgroundSounds()
        {
            RequireMap();
            var page = new ContentPage(this);
            var root = page.Xml(MapContent.Audio,EmptyAudio);
            var names = SoundNames(false,root);
            int here = Doc.Project.Screen, count = Doc.Project.Count;
            Func<XElement[]> sections = () => root.Elements("sections").Elements("AmbienceSave").ToArray();
            Func<int> covered = () => sections().Sum(s => Math.Max(0,Math.Min(4096,MapContent.Number(s,"screens"))));
            Func<XElement,string> title = section =>
            {
                int start = MapContent.FirstScreen(section), length = MapContent.Number(section,"screens");
                return "Room " + start + (length > 1 ? "–" + (start + length - 1) : "") + "   ·   " +
                    section.Elements("ambience").Elements("Ambience").Count() + " sounds";
            };
            page.Records(root,"sections","AmbienceSave",() => new XElement("AmbienceSave",new XElement("ambience"),
                new XElement("screens",Math.Max(1,count-covered()))),title,section =>
            {
                var length = page.Field("Room count",section,"screens");
                var isolate = B("Split out room " + here,() =>
                {
                    MapContent.IsolateScreen(section,here);
                    page.RefreshRecords(section);
                },"Keep the mix in surrounding rooms");
                var summary = Ui.Label("",Ui.Muted);
                Action update = () =>
                {
                    isolate.IsEnabled = MapContent.IncludesScreen(section,here) && MapContent.Number(section,"screens") > 1;
                    summary.Text = covered() + " / " + count + " rooms";
                };
                length.TextChanged += (s,e) => update();
                update();
                var bar = new WrapPanel();
                bar.Children.Add(isolate);
                bar.Children.Add(summary);
                page.Fields.Children.Add(bar);
                foreach (var sound in section.Elements("ambience").Elements("Ambience").ToArray())
                {
                    var row = Ui.Grid("* 61 29","32");
                    Ui.Put(row,SoundControl(sound,"name",names),0,0);
                    var volume = Ui.Put(row,Ui.Entry(MapContent.Read(sound,"volume","1")),1,0);
                    volume.ToolTip = "Volume";
                    volume.TextChanged += (s,e) => sound.SetElementValue("volume",volume.Text);
                    Ui.Put(row,B("×",() => { sound.Remove(); page.RefreshRecords(section); },"Remove sound"),2,0);
                    page.Fields.Children.Add(row);
                }
                page.Fields.Children.Add(B("+ Sound",() =>
                {
                    MapContent.Find(section,"ambience",true).Add(new XElement("Ambience",new XElement("name",""),new XElement("volume","1")));
                    page.RefreshRecords(section);
                }));
            },sections().FirstOrDefault(e => MapContent.IncludesScreen(e,here)));
            page.Top.Children.Add(B("Sound settings",() =>
            {
                if (page.Pending) throw new IOException("Apply sections before changing sound settings.");
                SoundProperties();
            }));
            page.Show("Background sounds",MapContent.Audio,MapContent.CheckAudio);
        }
    }
}
