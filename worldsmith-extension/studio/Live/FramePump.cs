using System;
using System.Threading;
using System.Windows.Threading;

namespace WorldsmithExtension.Studio
{
    // a slow dispatcher only needs the newest completed frame
    internal sealed class FramePump : IDisposable
    {
        internal readonly WaitHandle Signal;
        readonly RegisteredWaitHandle subscription;
        readonly Dispatcher ui;
        readonly Action display;
        volatile bool stopped;
        int pending;

        internal FramePump(WaitHandle signal, Dispatcher ui, Action display)
        {
            Signal = signal;
            this.ui = ui;
            this.display = display;
            subscription = ThreadPool.RegisterWaitForSingleObject(signal, Ready, null, Timeout.Infinite, false);
        }

        void Ready(object unused, bool timeout)
        {
            if (stopped || ui.HasShutdownStarted || Interlocked.Exchange(ref pending, 1) != 0) return;
            ui.BeginInvoke(DispatcherPriority.Input, new Action(ShowLatest));
        }

        void ShowLatest()
        {
            Interlocked.Exchange(ref pending, 0);
            if (!stopped) display();
        }

        public void Dispose()
        {
            if (stopped) return;
            stopped = true;
            subscription.Unregister(null);
        }
    }

    internal static partial class LiveLink
    {
        internal static WaitHandle FrameSignal { get { return wire == null ? null : wire.FrameReady; } }
    }
}
