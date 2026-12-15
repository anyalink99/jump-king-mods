using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace WorldsmithExtension.Studio
{
    internal struct CelStyle
    {
        public int X, Y, Fade;
        public bool Plain
        {
            get
            {
                return X == 0 && Y == 0 && Fade == 0;
            }
        }

        public CelStyle(int x, int y, int opacity)
        {
            if (x < short.MinValue || x > short.MaxValue || y < short.MinValue || y > short.MaxValue || opacity < 0 || opacity > 255)
                throw new InvalidDataException("Invalid cel position or opacity.");
            X = x;
            Y = y;
            Fade = 255 - opacity;
        }
    }

    internal sealed partial class Drawing
    {
        public int LocalIndex(int index)
        {
            var c = Layer.Styles[Frame];
            int x = index % W - c.X, y = index / W - c.Y;
            return x < 0 || x >= W || y < 0 || y >= H ? -1 : y * W + x;
        }

        public int[] Aligned(Plane layer, int frame)
        {
            var style = layer.Styles[frame];
            var source = layer.Cels[frame];
            if (style.X == 0 && style.Y == 0)
                return source;
            var result = new int[Size];
            int start = Math.Max(0, style.X), length = W - Math.Abs(style.X);
            if (length > 0)
                for (int y = Math.Max(0, style.Y); y < Math.Min(H, H + style.Y); y++)
                    Array.Copy(source, (y - style.Y) * W + start - style.X, result, y * W + start, length);
            return result;
        }

        public int[] Display(Plane layer, int frame)
        {
            var src = Aligned(layer, frame);
            int gain = 255 - layer.Styles[frame].Fade;
            if (gain == 255 && !Indexed && layer.Mask == null)
                return src;
            var result = new int[Size];
            for (int i = 0; i < src.Length; ++i)
            {
                if (layer.Mask != null && !layer.Mask[i])
                    continue;
                int color = Resolve(src[i]);
                result[i] = (color & 0xffffff) | ((int)((uint)color >> 24) * gain / 255 << 24);
            }

            return result;
        }

        public void Bake(int index)
        {
            var layer = Layers[index];
            for (int f = 0; f < Count; ++f)
            {
                var old = layer.Styles[f];
                if (old.X == 0 && old.Y == 0)
                    continue;
                layer.Cels[f] = Aligned(layer, f);
                layer.Styles[f] = new CelStyle(0, 0, 255 - old.Fade);
            }
        }

        public void RequireFreeGrid()
        {
            if (Layers.Any(l => l.Tiles != null))
                throw new InvalidOperationException("Use Release tile links before changing the canvas bounds.");
        }
    }

    internal sealed partial class Shell
    {
        void CelProperties()
        {
            Sprite();
            var doc = Doc;
            int index = D.Current, frame = D.Frame;
            if (D.Layer.Locked)
                throw new InvalidOperationException("Unlock the active layer first.");
            var style = D.Layer.Styles[frame];
            var form = Ui.Row();
            Func<string, int, TextBox> field = (label, value) =>
            {
                form.Children.Add(Ui.Label(label, Ui.Muted));
                var box = Ui.Entry(value.ToString());
                box.Width = 76;
                form.Children.Add(box);
                return box;
            };
            var x = field("X", style.X);
            var y = field("Y", style.Y);
            var alpha = field("Opacity", 255 - style.Fade);
            var first = field("From", frame + 1);
            var last = field("Through", frame + 1);
            form.Children.Add(B("Apply", () =>
            {
                if (Doc != doc || index != D.Current || D.Frame != frame)
                    throw new InvalidOperationException("Reopen properties for the selected cel.");
                var next = new CelStyle(Ui.Int(x.Text, -32768, 32767), Ui.Int(y.Text, -32768, 32767), Ui.Int(alpha.Text, 0, 255));
                int start = Ui.Int(first.Text, 1, D.Count), end = Ui.Int(last.Text, start, D.Count);
                Change(d =>
                {
                    if (d.Layer.Locked || d.Layer.Tiles != null && (next.X != 0 || next.Y != 0))
                        throw new InvalidOperationException("Unlock the layer and release tile links before offsetting cels.");
                    for (int i = start - 1; i < end; i++)
                        d.Layer.Styles[i] = next;
                });
                CloseDock();
            }, "Change placement without changing shared artwork", true));
            form.Children.Add(B("Reset", () =>
            {
                x.Text = y.Text = "0";
                alpha.Text = "255";
            }));
            Dock("Cel   /   " + D.Layer.Name + "   /   " + (frame + 1), Ui.Scroll(form, true), 96);
        }
    }
}
