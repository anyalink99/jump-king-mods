using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace WorldsmithExtension.Studio
{
    internal static class MapContentChecks
    {
        static void Expect(bool value, string reason)
        {
            if (!value) throw new InvalidOperationException("Native content · " + reason);
        }

        static void Reject(Action operation)
        {
            try { operation(); }
            catch (InvalidDataException) { return; }
            throw new InvalidOperationException("Native content accepted an invalid field.");
        }

        internal static void Run()
        {
            Expect(BlockNames.ByColor.Values.Count(name=>BlockNames.Families.Any(f=>name.StartsWith(f,StringComparison.Ordinal)))==406, "Switch Blocks color inventory");
            var words=XElement.Parse("<language><greeting><english>Hello</english><russian/></greeting></language>");
            Expect(GameText.Resolve("greeting",words,"french")=="Hello" && GameText.Resolve("greeting",words,"russian")=="","MTO distinguishes an absent locale from a blank one");
            Expect(GameText.StyleWarning("{font=\"A\"}x",new[]{"a"})=="" && GameText.StyleWarning("{color=\"#f00\"}",new string[0])!="","text markup");
            var seeds=XElement.Parse("<SeedsGroup><_seeds/></SeedsGroup>");
            int code=SwitchMap.Code(12,5,8);
            SwitchMap.Assign(seeds,code,8);
            SwitchMap.Assign(seeds,code,10);
            SwitchMap.CheckSeeds(seeds,12);
            Reject(()=>SwitchMap.CheckSeeds(seeds,11));
            var duplicate=new XElement(seeds);
            duplicate.Element("_seeds").Add(new XElement(duplicate.Descendants("_seed").First()));
            Reject(()=>SwitchMap.CheckSeeds(duplicate,12));
            Expect(code==120508 && (int)seeds.Descendants("_id").Single()==10,"unique cross-room switch seeds");
            var reset=XElement.Parse("<ResetsBasic><_resets><_reset><_position>20000</_position><_id>1</_id><_id>2</_id></_reset></_resets></ResetsBasic>");
            SwitchMap.CheckRules(reset,2,"_reset");
            reset.Descendants("_id").Last().Value="1";
            Reject(()=>SwitchMap.CheckRules(reset,2,"_reset"));
            Expect(!BuildInputs.Include("switchBlocksMod/saves/data") && BuildInputs.Include("switchBlocksMod/saves/warp_auto.sav"), "no arbitrary files beside rule definitions");
            Expect(BuildInputs.Include(SwitchMap.SeedPath("Group")) && !BuildInputs.Include("switchBlocksMod/saves/save_group.sav") &&
                !BuildInputs.Include("other/saves/seeds_group.sav"),"only authored definitions survive staging");
            var timer=XElement.Parse("<Countdown><Duration>0.17</Duration></Countdown>");
            Expect(SwitchMap.AtTime("Countdown",timer,9,true,0) && !SwitchMap.AtTime("Countdown",timer,10,true,0),"switch timer expiry");
            var tags=XElement.Parse("<Settings><Tags><string>Unspecific</string><string>AllowSprinting</string></Tags></Settings>");
            AuthorMods.SetTag(tags,"AllowSprinting","");
            AuthorMods.SetTag(tags,"KingCustomHitboxWidth","10");
            Expect(tags.Descendants("string").Count()==2 && AuthorMods.Tag(tags,"KingCustomHitboxWidth")=="10","preserve unknown tags");
            var about = XElement.Parse("<About xmlns:xsi='http://www.w3.org/2001/XMLSchema-instance'><StartData xsi:nil='true'/><custom>keep</custom></About>");
            MapContent.Start(about, 12, 240, 304, -2.5f, 0);
            Expect(MapContent.Find(about,"StartData").Attribute(MapContent.Nil) == null &&
                MapContent.Number(about,"StartData/Position/X") == 231 &&
                MapContent.Number(about,"StartData/Position/Y") == 278 - 11 * 360 &&
                MapContent.Read(about,"StartData/Velocity/X") == "-2.5" && MapContent.Read(about,"custom") == "keep",
                "feet placement and nullable start");
            MapContent.Start(about, 1, 0, 21, 0, 0);
            Reject(() => MapContent.Start(about, 1, -1, 21, 0, 0));
            var lang = XElement.Parse("<language><greeting><english>Hello</english><russian>Привет</russian></greeting></language>");
            if (GameText.Resolve("greeting",lang,"russian")!="Привет" || GameText.Resolve("greeting",lang,"german")!="Hello" ||
                GameText.Resolve("LOCATION_FAKE_NAME",null)!="LOCATION_FAKE_NAME" ||
                GameText.Resolve("LOCATION_FALSE_KINGS_CASTLE",null)!="False Kings' Castle")
                throw new InvalidOperationException("Language lookup failed.");
            foreach (bool merchant in new[] { false, true })
            {
                var root = MapContent.NewPerson("shop/guide",merchant,3,2,3);
                var person = MapContent.Actor(root);
                MapContent.CheckActor(root,5,40,60);
                Expect((person == root) != merchant && MapContent.Read(person,"name") == "shop/guide" &&
                    MapContent.Number(person,"home_screen") == 3, "character record");
                var lines = root.Descendants("lines").First();
                lines.Add(new XElement("string","A & B"));
                Expect(MapProject.Parse(root.ToString()).Descendants("string").Any(x => x.Value == "A & B"), "dialogue text");
                Reject(() => MapContent.CheckActor(root,2,40,60));
                person.SetElementValue("random_count",7);
                Reject(() => MapContent.CheckActor(root,5,40,60));
                person.SetElementValue("random_count",1);
                person.Descendants("sprite_index").First().Value = "6";
                Reject(() => MapContent.CheckActor(root,5,40,60));
            }
            var snow = XElement.Parse("<SnowSettings><sprite_spans><SpriteSpan><start>7</start><end>8</end><sprite>1</sprite></SpriteSpan></sprite_spans></SnowSettings>");
            MapContent.CheckSpans(snow);
            snow.Descendants("end").Single().Value = "5";
            Reject(() => MapContent.CheckSpans(snow));
            NativeEditors();
            Console.WriteLine("[OK] Native character sheets, dialogue, merchant records, nullable start and snow spans");
        }

        static void NativeEditors()
        {
            string source = "<?xml version='1.0'?><!--before--><LevelSettings version='3'><EndingLines><Credit id='c'>" +
                "<header>Team</header><people><string custom='1'>Name</string><unknown/></people></Credit>" +
                "<Credit><header>Music</header></Credit></EndingLines><extra>unchanged</extra></LevelSettings><!--after-->";
            var root = MapProject.Parse(source).Root;
            var entry = root.Descendants("Credit").First();
            MapContent.Strings(entry,"people",new[] {"A & B","<guest>"});
            MapContent.Move(entry,1);
            MapContent.Strings(root,"Tags",new[] {"Short","Test"});
            var xml = MapProject.Parse(MapContent.Rewrite(source,root));
            var changed = xml.Descendants("Credit").Last();
            Expect(xml.Declaration != null && xml.Nodes().OfType<XComment>().Count() == 2 &&
                (string)changed.Attribute("id") == "c" && (int)changed.Descendants("string").First().Attribute("custom") == 1 &&
                changed.Descendants("unknown").Any() && MapContent.Read(xml.Root,"extra") == "unchanged" &&
                changed.Descendants("string").Select(x => x.Value).SequenceEqual(new[] {"A & B","<guest>"}) &&
                xml.Root.Element("Tags").Elements("string").Count() == 2, "credits, tags and extension data");
            var area = XElement.Parse("<Location><name>A</name><start>2</start><end>4</end><unlock>3</unlock></Location>");
            MapContent.CheckArea(area,4);
            Expect(MapContent.InArea(area,2) && MapContent.InArea(area,4) && !MapContent.InArea(area,1), "inclusive screen ranges");
            area.SetElementValue("end",1);
            Reject(() => MapContent.CheckArea(area,4));
            int[] rooms = MapContent.Screens("3-5, 1, 4, 8–9",10);
            Expect(MapContent.Ranges(rooms) == "1, 3-5, 8-9", "screen range round trip");
            Reject(() => MapContent.Screens("3-1",10));
            Reject(() => MapContent.Screens("1,11",10));
            Expect(MapContent.ItemRoomOffset(0) == 0 && MapContent.ItemRoomOffset(-1) == 1 &&
                MapContent.ItemRoomOffset(-360) == 1 && MapContent.ItemRoomOffset(-361) == 2,
                "room zero uses world coordinates for pickups");
            var sound = XElement.Parse("<AmbienceSaveValues><sections><AmbienceSave><screens>5</screens>" +
                "<ambience><Ambience><name>Wind</name><volume>0.5</volume></Ambience></ambience><custom/>" +
                "</AmbienceSave></sections></AmbienceSaveValues>");
            var section = sound.Descendants("AmbienceSave").Single();
            MapContent.IsolateScreen(section,3);
            MapContent.CheckAudio(sound);
            Expect(MapContent.IncludesScreen(section,3) && MapContent.FirstScreen(sound.Descendants("AmbienceSave").Last()) == 4 &&
                sound.Descendants("custom").Count() == 3 && sound.Descendants("volume").All(e => e.Value == "0.5"),
                "splitting a room keeps surrounding tracks, settings and coverage");
            Reject(() => MapContent.IsolateScreen(section,5));
            section.Descendants("volume").Single().Value = "NaN";
            Reject(() => MapContent.CheckAudio(sound));
            var message = MapContent.Message(4);
            MapContent.CheckMessage(message,5);
            message.Element("hitbox").SetElementValue("Width",0);
            Reject(() => MapContent.CheckMessage(message,5));
            var raven = MapContent.Raven(4,"bird");
            raven.Element("positions").Add(MapContent.RavenStop(5));
            MapContent.CheckRaven(raven,5);
            Reject(() => MapContent.CheckRaven(raven,4));
            Console.WriteLine("[OK] Native areas, credits, tags, weather ranges, audio sections, messages and raven paths");
        }
    }
}
