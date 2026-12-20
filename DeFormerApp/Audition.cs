using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace DeFormerApp;

internal sealed class Audition
{
    private readonly SemaphoreSlim device = new(1,1);
    private volatile float level = 0.4f;
    private long position;
    public float Level { set => level = Math.Clamp(value,0,1); }
    public TimeSpan Position => TimeSpan.FromTicks(Interlocked.Read(ref position));
    public async Task Play(string path, CancellationToken token, long startMs=0, long lengthMs=0)
    {
        await device.WaitAsync(token).ConfigureAwait(false);
        try
        {
            Interlocked.Exchange(ref position,0);
            await Task.Run(async () => {
                token.ThrowIfCancellationRequested();
                using WaveStream stream = Path.GetExtension(path).Equals(".wav",StringComparison.OrdinalIgnoreCase)
                    ? new WaveFileReader(path) : new MediaFoundationReader(path);
                if(startMs>0) stream.CurrentTime=TimeSpan.FromMilliseconds(startMs);
                long origin=stream.Position;
                ISampleProvider source=stream.ToSampleProvider();
                if(lengthMs>0) source=new OffsetSampleProvider(source){Take=TimeSpan.FromMilliseconds(lengthMs)};
                var gain = new VolumeSampleProvider(source){Volume=level};
                var pcm = new SampleToWaveProvider16(gain);
                using var output = new WasapiOut(NAudio.CoreAudioApi.AudioClientShareMode.Shared, true, 120);
                var end = new TaskCompletionSource<Exception?>(TaskCreationOptions.RunContinuationsAsynchronously);
                output.PlaybackStopped += (_,args)=>end.TrySetResult(args.Exception);
                output.Init(pcm);
                token.ThrowIfCancellationRequested();
                output.Play();
                long previous=-1;
                var watchdog=System.Diagnostics.Stopwatch.StartNew();
                try
                {
                    while (!end.Task.IsCompleted)
                    {
                        token.ThrowIfCancellationRequested();
                        gain.Volume=level;
                        var bytes=stream.Position-origin;
                        if (bytes!=previous) { previous=bytes; watchdog.Restart(); }
                        if (watchdog.Elapsed.TotalSeconds>5)
                            throw new IOException("Audio device stalled. Check Windows output and retry.");
                        Interlocked.Exchange(ref position,bytes*TimeSpan.TicksPerSecond/stream.WaveFormat.AverageBytesPerSecond);
                        await Task.WhenAny(end.Task,Task.Delay(40,token)).ConfigureAwait(false);
                    }
                    var error=await end.Task.ConfigureAwait(false);
                    if(error!=null) throw error;
                }
                finally
                {
                    if(!end.Task.IsCompleted)
                    {
                        output.Stop();
                        await Task.WhenAny(end.Task,Task.Delay(1200)).ConfigureAwait(false);
                    }
                }
            },token).ConfigureAwait(false);
        }
        finally { device.Release(); }
    }
}

