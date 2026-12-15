using System;
using System.IO;
using System.Reflection;
using JKRuntime.Gameplay;
using JumpKing.XnaWrappers;
using Microsoft.Xna.Framework.Audio;
using Microsoft.Xna.Framework.Content;

namespace JKRuntime.Audio
{
    /// <summary>A reusable, single-voice sound with native volume preferences. Prepare during loading, own it in a world scope.</summary>
    public sealed class PreparedSound : IDisposable
    {
        private sealed class Voice : IDisposable
        {
            internal JKSound Sound;
            private SoundEffectInstance channel;
            internal SoundEffectInstance ChannelInstance { get { return channel??(channel=Channel(Sound)); } }
            internal ContentManager Content;
            public void Dispose(){try{Sound.Dispose();}finally{if(Content!=null)Content.Dispose();}}
        }
        private readonly Func<Voice> create;
        private Voice voice;
        private JKSound sound {get{return voice.Sound;}}
        private bool disposed, requested, paused, pendingStart;
        private RuntimeScope binding;
        private PreparedSound(Func<Voice> factory) { create = factory; voice = create(); }
        public bool IsDisposed { get { return disposed; } }
        public JKSoundState State { get { return disposed ? JKSoundState.Stopped : sound.State; } }
        public float Volume
        {
            get { Check(); return sound.Volume; }
            set { Check(); if (float.IsNaN(value) || value < 0 || value > 1) throw new ArgumentOutOfRangeException("value"); sound.Volume = value; }
        }
        private static readonly FieldInfo Instance = typeof(JKSound).GetField("m_instance", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        private static SoundEffectInstance Channel(JKSound source)
        {
            if (Instance == null || Instance.FieldType != typeof(SoundEffectInstance))
                throw new NotSupportedException("This JKSound build doesn't expose a MonoGame voice");
            return (SoundEffectInstance)Instance.GetValue(source);
        }
        private static float Signed(float value)
        {
            if (float.IsNaN(value) || value < -1 || value > 1) throw new ArgumentOutOfRangeException("value");
            return value;
        }
        /// <summary>Horizontal stereo balance from -1 (left) to 1 (right).</summary>
        public float Pan
        {
            get { Check(); return voice.ChannelInstance.Pan; }
            set { Check(); voice.ChannelInstance.Pan = Signed(value); }
        }
        /// <summary>Relative pitch in octaves, from -1 to 1.</summary>
        public float Pitch
        {
            get { Check(); return voice.ChannelInstance.Pitch; }
            set { Check(); voice.ChannelInstance.Pitch = Signed(value); }
        }
        private static readonly MethodInfo Filter=typeof(SoundEffectInstance).GetMethod("PlatformSetFilter",BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public);
        private static readonly MethodInfo Clear=typeof(SoundEffectInstance).GetMethod("PlatformClearFilter",BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public);
        private string filterMode="off";
        private float frequency,q;
        private void ApplyFilter(Voice channel,string mode,float hz,float resonance)
        {
            if(Filter==null||Clear==null)throw new NotSupportedException("MonoGame voice filters are unavailable");
            if(mode=="off"){Clear.Invoke(channel.ChannelInstance,null);return;}
            string native=mode=="lowPass"?"LowPass":mode=="highPass"?"HighPass":"BandPass";
            Filter.Invoke(channel.ChannelInstance,new object[]{Enum.Parse(Filter.GetParameters()[0].ParameterType,native),resonance,hz});
        }
        /// <summary>Set a live lowPass, highPass or bandPass filter. Choose off for an unfiltered voice.</summary>
        public void SetFilter(string mode,float cutoffHz=1200,float resonance=1)
        {
            Check();
            if(mode!="off"&&mode!="lowPass"&&mode!="highPass"&&mode!="bandPass")throw new ArgumentException("Unknown filter mode","mode");
            if(!(cutoffHz>=20&&cutoffHz<=20000))throw new ArgumentOutOfRangeException("cutoffHz");
            if(!(resonance>=.667f&&resonance<=10))throw new ArgumentOutOfRangeException("resonance");
            if(mode==filterMode&&(mode=="off"||frequency==cutoffHz&&q==resonance))return;
            ApplyFilter(voice,mode,cutoffHz,resonance);
            filterMode=mode;frequency=cutoffHz;q=resonance;
        }
        public bool IsLooped { get { Check(); return sound.IsLooped; } set { Check(); sound.IsLooped = value; } }
        public static PreparedSound FromResource(Assembly assembly, string name, SoundType type = SoundType.SFX)
        {
            RuntimeApi.Kernel.CheckThread();
            if (assembly == null) throw new ArgumentNullException("assembly");
            using (var stream = assembly.GetManifestResourceStream(name))
            {
                if (stream == null) throw new FileNotFoundException("Embedded sound is unavailable: " + name);
                return FromStream(stream, type);
            }
        }
        /// <summary>Copies the remaining bytes and decodes now. The caller still owns the stream.</summary>
        public static PreparedSound FromStream(Stream stream, SoundType type = SoundType.SFX)
        {
            RuntimeApi.Kernel.CheckThread();
            if (stream == null) throw new ArgumentNullException("stream");
            if (!Enum.IsDefined(typeof(SoundType), type)) throw new ArgumentOutOfRangeException("type");
            byte[] wave;
            using (var copy = new MemoryStream()) { stream.CopyTo(copy); wave = copy.ToArray(); }
            return new PreparedSound(delegate
            {
                using (var input = new MemoryStream(wave, false))
                {
                    var effect = SoundEffect.FromStream(input);
                    try { return new Voice{Sound=new JKSound(effect, type)}; }
                    catch { effect.Dispose(); throw; }
                }
            });
        }
        private sealed class MemoryContent : ContentManager
        {
            private readonly byte[] bytes;
            internal MemoryContent(IServiceProvider services,byte[] source):base(services){bytes=source;}
            protected override Stream OpenStream(string assetName){return new MemoryStream(bytes,false);}
        }
        /// <summary>Prepare a compiled XNB sound from memory. The caller owns the stream; restarts never read disk.</summary>
        public static PreparedSound FromContent(Stream stream,IServiceProvider services,SoundType type=SoundType.SFX)
        {
            RuntimeApi.Kernel.CheckThread();if(stream==null)throw new ArgumentNullException("stream");if(services==null)throw new ArgumentNullException("services");
            if(!Enum.IsDefined(typeof(SoundType),type))throw new ArgumentOutOfRangeException("type");
            byte[] bytes;using(var copy=new MemoryStream()){stream.CopyTo(copy);bytes=copy.ToArray();}
            return new PreparedSound(delegate{
                var content=new MemoryContent(services,bytes);
                try{return new Voice{Sound=new JKSound(content.Load<SoundEffect>("sound"),type),Content=content};}
                catch{content.Dispose();throw;}
            });
        }
        private void Check() { RuntimeApi.Kernel.CheckThread(); if (disposed) throw new ObjectDisposedException("PreparedSound"); }
        /// <summary>Restart this voice. A still-flushing XAudio voice is replaced from memory; playback never waits or reads a file.</summary>
        public void Play()
        {
            Check();
            if (sound.State != JKSoundState.Stopped)
            {
                // Stop can return before XAudio has flushed. Don't ask that voice to restart.
                var next = create();
                try { next.Sound.Volume = sound.Volume; next.Sound.IsLooped = sound.IsLooped; Channel(next.Sound).Pan = Pan; Channel(next.Sound).Pitch = Pitch; if(filterMode!="off")ApplyFilter(next,filterMode,frequency,q); }
                catch { next.Dispose(); throw; }
                voice.Dispose(); voice = next;
            }
            requested = true;
            pendingStart = paused;
            // Don't start and immediately pause: that can leak an attack while a menu is open.
            if (!paused) sound.Play();
        }
        public void Stop()
        {
            RuntimeApi.Kernel.CheckThread(); if (disposed) return;
            requested = pendingStart = false; sound.Stop();
        }
        public void SetPaused(bool value)
        {
            Check(); paused = value;
            if (!requested) return;
            if (!paused && pendingStart) { sound.Play(); pendingStart = false; return; }
            if (paused && sound.State == JKSoundState.Playing) sound.Pause();
            else if (!paused && sound.State == JKSoundState.Paused) sound.Resume();
            else if (!paused && sound.State == JKSoundState.Stopped) { requested = false; }
        }
        /// <summary>Opt into native pause and stop-on-restore for one attempt. Dispose the binding at attempt end; the prepared sound survives.</summary>
        public IDisposable BindToAttempt(string owner)
        {
            Check(); ModuleDefinition.ValidId(owner);
            if (binding != null) throw new InvalidOperationException("Sound already belongs to an attempt");
            var scope = new RuntimeScope(); binding = scope;
            try
            {
                scope.Defer(delegate { Stop(); paused = false; binding = null; });
                scope.Own(NativePause.Subscribe(owner, (value, timestamp) => SetPaused(value)));
                scope.Own(GameplayEvents.Subscribe(owner, value => { if (value.Kind == GameplayEventKind.RestoreStarted) Stop(); }));
                return scope;
            }
            catch { scope.Dispose(); throw; }
        }
        public void Dispose()
        {
            RuntimeApi.Kernel.CheckThread(); if (disposed) return;
            if (binding != null) binding.Dispose();
            voice.Dispose(); disposed = true; requested = false;
        }
    }
}
