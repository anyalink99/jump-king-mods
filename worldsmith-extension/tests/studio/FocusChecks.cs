using System;
using System.Runtime.Serialization;
using God;
using JKRuntime;
using JumpKing;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using D3D = SharpDX.Direct3D11;

internal static class FocusChecks
{
    private static void Check(bool success, string reason)
    {
        if (!success) throw new InvalidOperationException(reason);
    }

    internal static void Run()
    {
        using (var hooks = new OwnedPatches("studio.live.display.probe"))
            hooks.Add(typeof(GraphicsDevice).GetMethod("PlatformPresent", OwnedPatches.Members),
                prefix: typeof(Entry).GetMethod("WindowPresent", OwnedPatches.Members));
        if (Environment.GetEnvironmentVariable("STUDIO_GPU_PROBE") == "1") Offscreen();
        // real MonoGame properties, no window or renderer needed
        var game = (Game)FormatterServices.GetUninitializedObject(typeof(Game1));
        GC.SuppressFinalize(game);
        var target = typeof(Game).GetField("_targetElapsedTime", OwnedPatches.Members);
        target.SetValue(game, TimeSpan.FromTicks(166667));
        game.IsFixedTimeStep = true;
        game.InactiveSleepTime = TimeSpan.FromMilliseconds(20);
        var display = new PresentationParameters { PresentationInterval = PresentInterval.One };
        var clock = new DockTiming();
        clock.Attach(game, display, false);
        clock.Attach(game, display, false);
        Check(clock.Active && game.InactiveSleepTime == TimeSpan.Zero &&
            game.TargetElapsedTime.Ticks == 166667 && game.IsFixedTimeStep &&
            display.PresentationInterval == PresentInterval.Immediate, "a docked view keeps the native fixed clock");
        clock.Attach(game, display, true);
        Check(display.PresentationInterval == PresentInterval.One && game.InactiveSleepTime == TimeSpan.Zero,
            "a camera with its own clock owns display timing");
        Check(clock.CanSkipWindow(display, true, 3) && clock.CanSkipWindow(display, true, 2) &&
            !clock.CanSkipWindow(display, false, 2) && !clock.CanSkipWindow(display, true, 1),
            "only a hidden, GPU-backed view can replace window presentation");
        clock.Attach(game, display, false);
        clock.Restore();
        clock.Restore();
        Check(!clock.Active && !clock.CanSkipWindow(display, true, 3) && game.InactiveSleepTime == TimeSpan.FromMilliseconds(20) &&
            display.PresentationInterval == PresentInterval.One, "return window timing on release");

        game.IsFixedTimeStep = false;
        clock.Attach(game, display, false);
        Check(display.PresentationInterval == PresentInterval.One && !clock.CanSkipWindow(display, true, 3), "never uncap variable time");
        game.IsFixedTimeStep = true;
        display.IsFullScreen = true;
        clock.Attach(game, display, false);
        Check(display.PresentationInterval == PresentInterval.One && !clock.CanSkipWindow(display, true, 3), "fullscreen owns its refresh rate");
        display.IsFullScreen = false;
        target.SetValue(game, TimeSpan.FromTicks(41667));
        clock.Attach(game, display, false);
        Check(display.PresentationInterval == PresentInterval.One, "leave a high-rate clock alone");
        target.SetValue(game, TimeSpan.FromTicks(166667));
        clock.Attach(game, display, false);
        game.InactiveSleepTime = TimeSpan.FromMilliseconds(10);
        display.PresentationInterval = PresentInterval.Two;
        clock.Restore();
        Check(game.InactiveSleepTime == TimeSpan.FromMilliseconds(10) && display.PresentationInterval == PresentInterval.Two,
            "releasing the dock shouldn't override later display settings");

        var cadence = new PreviewCadence();
        int published = 0;
        for (int i = 0; i < 120; i++)
        {
            long start = 10000000L + i * 166667L + (i % 2 == 0 ? 0 : 30000);
            if (!cadence.Due(start)) continue;
            cadence.Advance(start, i == 22 ? 120000 : 3600, true);
            ++published;
        }
        Check(published == 120, "draw jitter and a one-off slow read shouldn't halve 60 Hz");
        cadence.Reset(0);
        for (int i = 0; i < 120; i++)
        {
            long start = 10000000L + i * 170000L;
            Check(cadence.Due(start), "a 12 ms staging call mustn't throttle the next fixed step to 20 Hz");
            cadence.Advance(start, 120000, true);
        }
        foreach (bool gpu in new[] { true, false })
        {
            cadence.Reset(0);
            published = 0;
            for (int i = 0; i < 240; i++)
            {
                long start = 1000000000L + i * 41667L;
                if (!cadence.Due(start)) continue;
                cadence.Advance(start, 3000, gpu);
                ++published;
            }
            Check(Math.Abs(published - (gpu ? 60 : 30)) <= 1, "bound high-rate sampling and synchronous readbacks");
        }
        Check(cadence.Due(2000000000L), "return from a long stall");
        cadence.Advance(2000000000L, 4000, true);
        Check(!cadence.Due(2000000100L), "never run a burst to replay missed frames");
        Console.WriteLine("[OK] Dock timing, release, variable and external clocks, jitter and capture pacing");
    }

    private static void Offscreen()
    {
        // just the installed MonoGame fields the adapter uses. no window or swap chain
        var game = (GraphicsDevice)FormatterServices.GetUninitializedObject(typeof(GraphicsDevice));
        GC.SuppressFinalize(game);
        var readback = new Readback();
        using (var device = new D3D.Device(SharpDX.Direct3D.DriverType.Hardware, D3D.DeviceCreationFlags.BgraSupport))
        using (var context = device.ImmediateContext)
        using (var source = new D3D.Texture2D(device, new D3D.Texture2DDescription {
            Width = 480, Height = 360, ArraySize = 1, MipLevels = 1, Format = SharpDX.DXGI.Format.R8G8B8A8_UNorm,
            BindFlags = D3D.BindFlags.RenderTarget, SampleDescription = new SharpDX.DXGI.SampleDescription(1, 0) }))
        using (var target = new D3D.RenderTargetView(device, source))
        {
            typeof(GraphicsDevice).GetField("_d3dDevice", OwnedPatches.Members).SetValue(game, device);
            typeof(GraphicsDevice).GetField("_d3dContext", OwnedPatches.Members).SetValue(game, context);
            Check(!readback.Flush(game), "no offscreen presentation before the first copy");
            try
            {
                var timer = System.Diagnostics.Stopwatch.StartNew();
                int received = 0;
                for (int i = 1; received < 12 && timer.ElapsedMilliseconds < 3000; ++i)
                {
                    context.ClearRenderTargetView(target, new SharpDX.Mathematics.Interop.RawColor4(i % 2, 0, 0, 1));
                    var stamp = new Readback.Stamp { Room = i, Area = new Rectangle(0, 0, 480, 360) };
                    readback.Stage(device, context, source, 480, 360, stamp, (pose, pixels) =>
                    {
                        Check((pixels[0] & 0x00ff0000) == (pose.Room % 2) * 0x00ff0000, "frame and pixel stayed together");
                        ++received;
                    });
                    Check(readback.Flush(game), "submit a staged copy without presenting a window");
                    System.Threading.Thread.Sleep(1);
                }
                Check(received == 12, "offscreen frames without a second Present");
            }
            finally { readback.Reset(); }
            Check(!readback.Flush(game), "fall back to window presentation on device reset");
        }
    }
}
