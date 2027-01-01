using System;
using System.Drawing;
using System.IO;
using System.Reflection;

internal static class PlayCompressionChecks
{
    const BindingFlags All = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    static ConstructorInfo decoder;

    internal static void Run(Assembly engine, string framework)
    {
        // Worldsmith loads a different MonoGame build. use Jump King's decoder in isolation
        var game = Assembly.Load(File.ReadAllBytes(framework));
        decoder = game.GetType("MonoGame.Utilities.Lz4DecoderStream", true)
            .GetConstructor(All, null, new[] { typeof(Stream), typeof(long) }, null);
        using (var image = new Bitmap(480, 360))
        {
            using (var output = new MemoryStream())
                foreach (string path in new[] { "level.png", "props/textures/test.png", "screens/foreground/../test.png", "props/mega-mapping-expansion/foo.png" })
                    if (TryWrite(engine, path, image, output) || output.Length != 0)
                        throw new Exception("Compressed a non-screen image: " + path);
            CheckImage(engine, "screens/background/bg1.png", image, true);
            var noise = new Random(41);
            for (int i = 0; i < 28000; i++)
                image.SetPixel(i % image.Width, i / image.Width, Color.FromArgb(noise.Next()));
            image.SetPixel(0, 0, Color.Magenta);
            image.SetPixel(479, 359, Color.FromArgb(95, 220, 111, 38));
            CheckImage(engine, @"screens\midground\1.png", image, true);
            CheckImage(engine, "screens/scrolling/textures/city.png", image, true);
        }
        Console.WriteLine("[OK] Play screen textures match the original XNB bytes through Jump King's LZ4 decoder.");
    }

    static bool TryWrite(Assembly engine, string path, Bitmap image, Stream destination)
    {
        return (bool)NativeContracts.Find(engine, "WorldsmithExtension.PlayCompression").GetMethod("TryWrite", All)
            .Invoke(null, new object[] { path, image, destination });
    }

    internal static void CheckImage(Assembly engine, string path, Bitmap image, bool requirePacked)
    {
        using (var packed = new MemoryStream())
        using (var source = new MemoryStream())
        {
            NativeContracts.Find(engine, "WorldsmithExtension.Collision").GetMethod("WriteTexture", All)
                .Invoke(null, new object[] { image, source, true, true });
            if (!TryWrite(engine, path, image, packed))
            {
                if (requirePacked || packed.Length != 0) throw new Exception("Unsupported texture " + path);
                return;
            }
            byte[] expected = source.GetBuffer(), actual = packed.GetBuffer();
            bool plain = actual[5] == 0;
            if (plain && requirePacked || !plain && (actual[5] != 0x40 || BitConverter.ToInt32(actual, 10) != source.Length - 10)
                || BitConverter.ToInt32(actual, 6) != packed.Length)
                throw new Exception("Invalid XNB header " + path);
            for (int i = 0; i < 5; i++)
                if (actual[i] != expected[i]) throw new Exception("Invalid XNB signature " + path);
            packed.Position = plain ? 10 : 14;
            using (var reader = plain ? (Stream)packed : (Stream)decoder.Invoke(new object[] { packed, long.MaxValue }))
            {
                var chunk = new byte[8191];
                for (int offset = 10; offset < source.Length;)
                {
                    int read = reader.Read(chunk, 0, (int)Math.Min(chunk.Length, source.Length - offset));
                    if (read == 0) throw new Exception("Truncated XNB " + path);
                    for (int i = 0; i < read; i++)
                        if (chunk[i] != expected[offset + i]) throw new Exception("XNB texture differs " + path);
                    offset += read;
                }
            }
        }
    }
}
