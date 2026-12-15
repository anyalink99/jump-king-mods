using System;
using System.Collections.Generic;
using System.IO;
using JKRuntime.Geometry;
using JumpKing;
using JumpKing.Level;
using Microsoft.Xna.Framework.Graphics;
using WorldsmithExtension.Live;
using Wire = WorldsmithExtension.Live.LiveChannel;

namespace God
{
    // keep the content manager's textures intact. several screens may borrow the same one
    internal sealed class LiveArtwork : IDisposable
    {
        private sealed class Layer
        {
            public LevelScreen Screen;
            public int Role;
            public Texture2D Native, Preview;
            public Texture2D Texture
            {
                get
                {
                    var graphics = (LevelScreen.Graphics)ScreenEdit.Graphics.GetValue(Screen);
                    return Role == 0 ? graphics.backbackground : Role == 1 ? graphics.background : graphics.foreground;
                }
                set
                {
                    var graphics = (LevelScreen.Graphics)ScreenEdit.Graphics.GetValue(Screen);
                    if (Role == 0) graphics.backbackground = value;
                    else if (Role == 1) graphics.background = value;
                    else graphics.foreground = value;
                    ScreenEdit.Graphics.SetValue(Screen, graphics);
                }
            }
        }

        private sealed class Swap
        {
            public Layer Layer;
            public bool Replace;
            public Texture2D Next, Under;

            public void Publish()
            {
                Under = Layer.Texture;
                if (Next != null) Layer.Texture = Next;
            }

            public void Revert()
            {
                if (Next != null && ReferenceEquals(Layer.Texture, Next)) Layer.Texture = Under;
            }
        }

        private readonly Layer[,] layers;

        internal LiveArtwork()
        {
            var screens = NativeWorldGeometry.ReadScreens();
            layers = new Layer[screens.Length, 3];
            for (int i = 0; i < screens.Length; i++)
                if (screens[i] != null)
                    for (int j = 0; j < 3; j++)
                    {
                        var layer = new Layer { Screen = screens[i], Role = j };
                        layer.Native = layer.Texture;
                        layers[i, j] = layer;
                    }
        }

        private Layer Target(int room, int role)
        {
            if (room < 1 || room > layers.GetLength(0) || role < 0 || role > 2 || layers[room - 1, role] == null)
                throw new InvalidDataException("Room or layer outside the loaded map.");
            var layer = layers[room - 1, role];
            var loaded = (LevelScreen[])ScreenEdit.Screens.GetValue(null);
            if (loaded == null || room > loaded.Length || !ReferenceEquals(loaded[room - 1], layer.Screen) ||
                layer.Screen.GetIndex0() != room - 1)
                throw new InvalidOperationException("The loaded map changed. Restart the test.");
            if (!ReferenceEquals(layer.Texture, layer.Preview ?? layer.Native))
                throw new InvalidOperationException("Another module controls the artwork in room " + room + ". Reload the map.");
            return layer;
        }

        private static Texture2D Upload(byte[] bytes, int offset)
        {
            if (Game1.instance == null) throw new InvalidOperationException("No live graphics device.");
            var texture = new Texture2D(Game1.instance.GraphicsDevice, 480, 360);
            try
            {
                texture.SetData(bytes, offset, Wire.Pixels * 4);
                return texture;
            }
            catch { texture.Dispose(); throw; }
        }

        // the adapter checks attempt, revision and packet hash before we touch the device
        internal bool Apply(LiveTerrain terrain, Func<int, int, byte[], LiveTerrain.Change> stage,
            Command action, int room, int step, byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0 || bytes.Length > Wire.Capacity)
                throw new InvalidDataException("Invalid room update.");
            var cells = new Dictionary<int, Tuple<int, byte[]>>();
            var swaps = new Dictionary<Layer, Swap>();
            bool committed = false;
            var detached = new List<Layer>();
            try
            {
                if (action == Command.Terrain)
                {
                    if (bytes.Length != Wire.Pixels) throw new InvalidDataException("Invalid collision change.");
                    cells.Add(room, Tuple.Create(step, bytes));
                }
                else using (var input = new BinaryReader(new MemoryStream(bytes, false)))
                {
                    int count = action == Command.Batch ? bytes.Length / (Wire.Pixels + 8) : input.ReadInt32();
                    if (count < 0 || count > (bytes.Length - input.BaseStream.Position) / (Wire.Pixels + 8))
                        throw new InvalidDataException("Invalid room batch.");
                    for (int i = 0; i < count; i++)
                    {
                        int id = input.ReadInt32();
                        if (cells.ContainsKey(id)) throw new InvalidDataException("Duplicate room in batch.");
                        cells.Add(id, Tuple.Create(input.ReadInt32(), input.ReadBytes(Wire.Pixels)));
                    }
                    if (action == Command.Artwork)
                    {
                        while (input.BaseStream.Position < bytes.Length)
                        {
                            var layer = Target(input.ReadInt32(), input.ReadInt32());
                            int length = input.ReadInt32();
                            if (swaps.ContainsKey(layer) || length != 0 && length != Wire.Pixels * 4 ||
                                length > bytes.Length - input.BaseStream.Position)
                                throw new InvalidDataException("Invalid or duplicate artwork layer.");
                            var swap = new Swap { Layer = layer, Replace = true };
                            swaps.Add(layer, swap);
                            if (length == 0) continue;
                            swap.Next = Upload(bytes, (int)input.BaseStream.Position);
                            input.BaseStream.Position += length;
                        }
                        if (swaps.Count == 0) throw new InvalidDataException("No artwork in this update.");
                    }
                    else if (input.BaseStream.Position != bytes.Length)
                        throw new InvalidDataException("Partial collision batch.");
                }
                // God derives its own midground from collision. let it work under any painted layer
                foreach (int id in cells.Keys)
                {
                    var layer = Target(id, 1);
                    if (!swaps.ContainsKey(layer)) swaps.Add(layer, new Swap { Layer = layer, Next = layer.Preview });
                }
                foreach (var layer in swaps.Keys)
                {
                    if (layer.Preview != null) layer.Texture = layer.Native;
                    detached.Add(layer);
                }
                var changes = new List<LiveTerrain.Change>();
                foreach (var item in cells)
                    changes.Add(stage(item.Key, item.Value.Item1, item.Value.Item2));
                foreach (var swap in swaps.Values)
                    changes.Add(new LiveTerrain.Change { Publish = swap.Publish, Revert = swap.Revert });
                terrain.Publish(changes);
                committed = true;
                foreach (var swap in swaps.Values)
                {
                    swap.Layer.Native = swap.Under;
                    var old = swap.Layer.Preview;
                    swap.Layer.Preview = swap.Next;
                    if (swap.Replace && old != null) old.Dispose();
                }
                return cells.Count != 0;
            }
            finally
            {
                if (!committed)
                {
                    foreach (var layer in detached)
                    {
                        // rolling back collision may itself have rotated the derived texture
                        layer.Native = layer.Texture;
                        if (layer.Preview != null) layer.Texture = layer.Preview;
                    }
                    foreach (var swap in swaps.Values)
                        if (swap.Replace && swap.Next != null) swap.Next.Dispose();
                }
            }
        }

        public void Dispose()
        {
            foreach (var layer in layers)
                if (layer != null && layer.Preview != null)
                {
                    if (ReferenceEquals(layer.Texture, layer.Preview)) layer.Texture = layer.Native;
                    layer.Preview.Dispose();
                    layer.Preview = null;
                }
        }
    }
}
