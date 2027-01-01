using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Xml.Linq;

namespace WorldsmithExtension.Studio
{
    internal sealed partial class Shell
    {
        internal void CheckDesk(Action<string,int,int> render, string expectedJump)
        {
            var owner = Doc;
            var draft = Doc.Data.Snapshot();
            var visibility = hidePanels;
            var active = D.Current;
            string initialMode = mode;
            var brush = Paint.Tool;
            var zoom = Doc.Zoom;
            var split = ratio;
            bool left = swapped;
            swapped = false;
            ratio = .5;
            Expect(toolGroups.SelectMany(g => g.Value).All(commands.ContainsKey), "tool catalog contains only registered actions");
            Mode("Terrain");
            Tool("Rectangle");
            Expect(View.Filled, "new terrain rectangles default to filled");
            View.Filled = false;
            Tool("Ellipse");
            View.Filled = true;
            Tool("Rectangle");
            Expect(!View.Filled, "shape remembers fill separately");
            View.Filled = true;
            Mode("Draw");
            Tool("Rectangle");
            Expect(!View.Filled, "terrain preferences stay out of artwork");
            View.PixelSteps = false;
            Expect(Math.Abs(View.WheelScale(View.WheelScale(1,60),60) - View.WheelFactor) < 1e-8, "wheel keeps fine delta");
            View.PixelSteps = true;
            Expect(View.WheelScale(1,60) == 1 && View.WheelScale(1,60) == 2, "pixel wheel accumulates two half steps");
            View.PixelSteps = false;
            Mode("Terrain");
            GameDock();
            render("desk", 1366, 768);
            var view = gamePane;
            Expect(gamePane != null && hidePanels && View.ActualWidth >= 500 && surface.ActualWidth >= 480, "play owns a persistent right pane");
            foreach (var target in new UIElement[] { undoEdit, View })
            {
                // a handled mouse event doesn't have to move keyboard focus
                inputActive = true;
                target.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left)
                    { RoutedEvent = Mouse.PreviewMouseDownEvent, Handled = true });
                Expect(!inputActive, "clicking toolbar or canvas releases game input");
            }
            CheckPlayEditing(render);
            ShowBuildLog();
            CloseDock();
            Expect(view == gamePane && surface != null, "log leaves the game view attached");
            Logic();
            render("desk-logic", 1920, 1080);
            Expect(detailHost.ActualWidth <= 440 && detailHost.ActualWidth >= 280 && gamePane == view, "bounded logic form alongside game");
            var form = (Grid)((Grid)detailHost.Child).Children[1];
            var list = form.Children.OfType<ComboBox>().Last();
            foreach (var type in SceneLogic.Kinds) list.SelectedItem = type;
            list.SelectedItem = "Counter";
            var fields = (SceneFields)((ScrollViewer)form.Children.OfType<Border>().Single().Child).Content;
            var rows = fields.Children.OfType<Grid>().ToArray();
            ((TextBox)rows[0].Children[1]).Text = "studioVisits";
            ((TextBox)rows[1].Children[1]).Text = "8";
            ((ComboBox)rows[2].Children[1]).SelectedIndex = 1;
            var test = rows[3].Children.OfType<Button>().First();
            for (int i = 0; i < 9; i++) test.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Expect(((TextBlock)rows[3].Children[0]).Text == "8 / 8" && !Doc.Dirty, "preview count is isolated and bounded");
            render("desk-counter", 1366, 768);
            var apply = form.Children.OfType<WrapPanel>().Single().Children.OfType<Button>().First();
            ((TextBox)rows[1].Children[1]).Text = "0";
            apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Expect(!Doc.Dirty && form.Children.OfType<TextBlock>().Any(label => label.Text.StartsWith("Maximum")), "keep invalid limits in the form");
            ((TextBox)rows[1].Children[1]).Text = "8";
            apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var editedScene = MapProject.Parse(D.Texts[MapProject.Scene]);
            Expect(Doc.Dirty && editedScene.Root.Elements("On").Any(on => (int?)on.Attribute("screen") == 48 &&
                (string)on.Elements("Increment").Attributes("target").FirstOrDefault() == "studioVisits"), "apply counter and on-entry rule");
            Undo(false);
            Expect(draft.Same(D) && !Doc.Dirty, "one undo restores the entire draft");
            HideInspector();
            MapTools();
            render("desk-tools",1366,768);
            HideInspector();
            RecordPanel("Locations", "gui/location_settings.xml", "Location", null);
            render("desk-locations",1366,768);
            HideInspector();
            JumpDock();
            render("desk-jump",1920,1080);
            EndJump();
            swapped = true;
            ArrangeDesk();
            render("desk-swapped", 683,384);
            Expect(Grid.GetColumn(gamePane) == 0 && View.ActualWidth >= 230, "compact swapped game");
            HideGameView();
            Expect(gamePane == null && hidePanels == visibility, "play layout restores");
            Expect(liveEdits.Visibility == Visibility.Collapsed, "hide live controls with the view");
            CheckJumpPreview(render, expectedJump);
            swapped = left;
            ratio = split;
            Mode(initialMode);
            D.Current = active;
            Tool(brush);
            Doc.Zoom = zoom;
            Expect(Doc == owner && !Doc.Dirty && draft.Same(D), "tool exploration left the map intact");
            const string xml = "<MappingSettings version='1'><!--keep--><Counter id='visits' max='2' scope='Attempt'/><On id='arrive' screen='48' event='screen.enter'><Increment target='visits'/></On></MappingSettings>";
            var counter = new XElement("Counter",new XAttribute("id","doors"),new XAttribute("max",8));
            var changed = MapProject.Parse(LogicDraft.Edit(xml,48,"visits",counter));
            Expect(changed.Root.Nodes().OfType<XComment>().Any() && (string)changed.Root.Element("Counter").Attribute("scope") == "Attempt" && (string)changed.Descendants("Increment").Single().Attribute("target") == "doors", "logic rename preserves unrelated settings");
            var builder = new ScenePlacements(Doc.Project.Root);
            builder.Draft(xml);
            builder.InsertLogic(SceneLogic.Build("Zone","strip",48,"","pause","80,120,240,40","","",new string[0]));
            var zone = LogicDraft.Items(MapProject.Parse(builder.Text)).Single(e => e.Name == "Zone");
            Expect(LogicDraft.Scope(zone) == "48" && zone.Parent.Name == "Screen" && zone.Attribute("screen") == null, "zone belongs to its native screen");
            var moved = LogicDraft.Edit(builder.Text,49,"strip",SceneLogic.Build("Zone","strip",49,"","jump","8,16,24,32","","",new string[0]));
            var actual = LogicDraft.Items(MapProject.Parse(moved)).Single(e => e.Name == "Zone");
            Expect(LogicDraft.Scope(actual) == "48" && (string)actual.Attribute("rect") == "8,16,24,32" &&
                (string)actual.Element("Gameplay").Attribute("jump") == "disabled", "editing from a neighbor preserves the original room");
            var entry = LogicDraft.IncrementOnEntry(xml,"doors",48);
            Expect((int)entry.Attribute("screen")==48 && (string)entry.Attribute("event") == "screen.enter" && (string)entry.Element("Increment").Attribute("target")=="doors", "event is scoped to the entered room");
            bool blocked = false;
            try { LogicDraft.Edit(xml,48,"visits",null); } catch (InvalidDataException) { blocked = true; }
            Expect(blocked,"refuse to delete a referenced counter");
            string controls = "<MappingFragment version='1'><Timer id='delay' autoStart='false' duration='1'/><On id='t' event='jump'><Start target='delay'/></On></MappingFragment>";
            string revised = LogicDraft.Edit(controls, 48, "delay", XElement.Parse("<Timer id='delay' autoStart='true' duration='2'/>"));
            revised = LogicDraft.Edit(revised, 48, "t", XElement.Parse("<On id='t' event='jump'><Stop target='delay'/></On>"));
            var fragment = MapProject.Parse(revised);
            Expect((bool)fragment.Root.Element("Timer").Attribute("autoStart") == false && fragment.Descendants("Stop").Any(), "preserve timer flags while editing a fragment");
            var state = SceneLogic.Build("StateMachine","door",48,"","","idle","","",new[]{"idle jump open","open land idle"});
            var machine = new XElement("MappingSettings", new XAttribute("version",1), state);
            var addState = SceneLogic.Build("StateMachine","door",48,"","","idle","","",new[]{"idle jump open","open land done","done exit idle"});
            Expect(MapProject.Parse(LogicDraft.Edit(machine.ToString(),48,"door",addState)).Descendants("State").Count()==3, "add a state via transition rows");
            Console.WriteLine("[OK] Studio play workspace, forms, wheel scaling and logic references");
        }

        void CheckPlayEditing(Action<string, int, int> render)
        {
            var before = D.Snapshot();
            int priorColor = Paint.Color;
            var screen = Doc.Project.Screen;
            var pane = gamePane;
            Action<Button> click = b => b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Action<string> option = name => click(options.Children.OfType<Button>()
                .Concat(options.Children.OfType<Border>().Select(b => b.Child).OfType<StackPanel>()
                    .SelectMany(p => p.Children.OfType<Button>())).Single(b => b.Content as string == name));
            click(toolButtons["Pencil"]);
            int size = Paint.Size;
            option("+");
            Expect(Paint.Size == size + 1, "resize a live brush");
            option("−");
            click(toolButtons["Rectangle"]);
            option("Filled");
            Expect(!View.Filled, "unfill during test");
            option("Filled");
            var ice = PlayPalette().Items.OfType<MenuItem>().Single(item => (string)item.ToolTip == "#00FFFF");
            ice.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Expect(materialName.Text == "Ice" && Paint.Size == size && View.Filled, "block and tool selection");
            Change(d =>
            {
                Paint.Start(d, null, Doc.Project.Step);
                Paint.Shape(8, 8, 40, 40, View.Filled);
            });
            Expect(D.Pixels[24 * D.W + 24] == Ui.Rgb("00ffff") && Doc.Dirty, "paint filled ice in a test");
            click(undoEdit);
            Expect(D.Same(before) && !Doc.Dirty, "live undo restores room");
            click(redoEdit);
            Expect(Doc.Dirty, "redo a live edit");
            click(undoEdit);
            SetColor(priorColor);
            var art = D.Layers.First(l => l.Role == "Midground");
            var panel = new StackPanel();
            LayerBrowser(panel, true);
            var tree = (StackPanel)panel.Children.OfType<ScrollViewer>().Single().Content;
            var layer = tree.Children.OfType<Grid>().Single(row => row.DataContext == art);
            var eye = layer.Children.OfType<Button>().Single(b => Grid.GetColumn(b) == 0);
            bool shown = Doc.IsVisible(art);
            click(eye);
            Expect(Doc.IsVisible(art) != shown && !Doc.Dirty, "visibility is local");
            click(eye);
            click(layer.Children.OfType<Button>().Single(b => Grid.GetColumn(b) == 1));
            Expect(D.Layer == art && mode == "Draw", "change painting layer");
            click(editSide);
            render("desk-side", 1366, 768);
            Expect(sideBox.ActualWidth >= 222 && surface.ActualWidth >= 480 && gamePane == pane, "inspector keeps game attached");
            click(editSide);
            option("Terrain");
            bool automatic = LiveLink.AutoApply;
            click(autoEdit);
            Expect(automatic != LiveLink.AutoApply, "toggle live apply");
            click(autoEdit);
            Run("Next screen");
            Run("Previous screen");
            render("desk-small", 618, 360);
            Expect(Doc.Project.Screen == screen && !Doc.Dirty && gamePane == pane && gamePane.Visibility == Visibility.Visible &&
                work.ColumnDefinitions[0].ActualWidth > 0 && liveEdits.Visibility == Visibility.Visible &&
                surface.ActualWidth >= 250 && View.ActualWidth >= 230, "compact split keeps canvas, tools and game");
            render("desk", 1366, 768);
        }
    }
}
