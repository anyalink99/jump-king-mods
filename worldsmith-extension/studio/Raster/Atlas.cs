using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;

namespace WorldsmithExtension.Studio
{
    internal sealed partial class Shell
    {
        int atlasRevision;
        readonly List<Viewport> tiles = new List<Viewport>();
        void World()
        {
            RequireMap();
            var session = Doc.Session;
            int count = Doc.Project.Count;
            var panel = Ui.Grid("* 12", "*");
            var list = new UniformGrid();
            Ui.Put(panel, list, 0, 0);
            var scroll = new ScrollBar
            {
                Orientation = Orientation.Vertical,
                Minimum = 0
            };
            Ui.Put(panel, scroll, 1, 0);
            int columns = 1, rows = 1;
            bool setting = false;
            Action draw = () =>
            {
                if (setting || !docked || !panel.IsLoaded)
                    return;
                int version = ++atlasRevision;
                tiles.Clear();
                list.Children.Clear();
                int start = (int)scroll.Value * columns + 1;
                for (int offset = 0; offset < columns * rows; ++offset)
                {
                    int id = start + offset;
                    if (id > count)
                        break;
                    var host = Ui.Grid("*", "* 20");
                    var label = Ui.Label(id + "    " + entries[id - 1].Name, id == session.Focus ? Ui.Accent : Ui.Muted);
                    Ui.Put(host, label, 0, 1);
                    var item = B("", () =>
                    {
                        Navigate(id);
                        CloseDock();
                    }, "Open room " + id, session.Focus == id);
                    item.Content = host;
                    item.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                    item.Padding = new Thickness(3);
                    item.Margin = new Thickness(3);
                    list.Children.Add(item);
                    Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(async () =>
                    {
                        if (version != atlasRevision || !panel.IsLoaded || Doc.Session != session)
                            return;
                        try
                        {
                            var doc = await session.ReadRoom(id, () => version == atlasRevision && panel.IsLoaded && Doc.Session == session);
                            if (doc == null || version != atlasRevision || !panel.IsLoaded || Doc.Session != session)
                                return;
                            var view = new Viewport
                            {
                                IsHitTestVisible = false,
                                Width = 480,
                                Height = 360,
                                Asset = Asset,
                                Monitor = View,
                                PlayerRoom = View.PlayerRoom,
                                PlayerX = View.PlayerX,
                                PlayerY = View.PlayerY
                            };
                            var tile = new Document(doc.Data, null)
                            {
                                Project = doc.Project,
                                Session = doc.Session,
                                Zoom = 1
                            };
                            tile.Toggle.UnionWith(doc.Toggle);
                            view.Set(tile);
                            view.Clock = View.Clock;
                            tiles.Add(view);
                            var box = new Viewbox
                            {
                                Child = view,
                                Stretch = Stretch.Uniform
                            };
                            RenderOptions.SetBitmapScalingMode(box, BitmapScalingMode.NearestNeighbor);
                            Ui.Put(host, box, 0, 0);
                        }
                        catch (Exception ex)
                        {
                            label.Text = id + "   ·   " + ex.Message;
                            label.ToolTip = ex.Message;
                        }
                    }));
                }
            };
            Action resize = () =>
            {
                setting = true;
                int anchor = scroll.Maximum == 0 ? Doc.Project.Screen - 1 : (int)scroll.Value * columns;
                columns = list.Columns = Math.Min(8, Math.Max(1, (int)(list.ActualWidth / 190)));
                rows = list.Rows = Math.Min(4, Math.Max(1, (int)(list.ActualHeight / 155)));
                scroll.Maximum = Math.Max(0, (count + columns - 1) / columns - rows);
                scroll.ViewportSize = scroll.LargeChange = rows;
                scroll.SmallChange = 1;
                scroll.Value = anchor / columns;
                setting = false;
                draw();
            };
            scroll.ValueChanged += (s, e) =>
            {
                if ((int)e.NewValue != (int)e.OldValue)
                    draw();
            };
            panel.PreviewMouseWheel += (s, e) =>
            {
                scroll.Value -= Math.Sign(e.Delta);
                e.Handled = true;
            };
            panel.Loaded += (s, e) =>
            {
                scroll.Maximum = 0;
                resize();
            };
            panel.SizeChanged += (s, e) => resize();
            panel.Unloaded += (s, e) =>
            {
                ++atlasRevision;
                tiles.Clear();
            };
            Dock("Overview", panel, 418);
        }
    }
}
