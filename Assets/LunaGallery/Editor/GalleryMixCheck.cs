using System;
using System.IO;
using Unity.Collections;
using UnityEngine;

// 仅在离线批量验收指定 -galleryMix 时使用 Unity 的主输出，不读取麦克风。
internal sealed class GalleryMixCheck : IDisposable
{
    readonly FileStream pcm;
    readonly float oldStep;
    float peak,localPeak;
    long clipped;
    readonly int channels;
    public GalleryMixCheck(string folder)
    {
        oldStep=Time.captureDeltaTime;
        Time.captureFramerate=40;
        channels=AudioSettings.speakerMode==AudioSpeakerMode.Mono?1:2;
        if(!AudioRenderer.Start())throw new Exception("gallery audio capture unavailable");
        pcm=File.Create(Path.Combine(folder,"gallery-mix.f32"));
        Debug.Log($"[Mix] start rate={AudioSettings.outputSampleRate} channels={channels}");
    }
    public void Render()
    {
        int n=AudioRenderer.GetSampleCountForCaptureFrame()*channels;
        if(n<=0)return;
        using(var buf=new NativeArray<float>(n,Allocator.Temp,NativeArrayOptions.UninitializedMemory))
        {
            if(!AudioRenderer.Render(buf))throw new Exception("gallery audio render failed");
            float[] values=buf.ToArray();
            foreach(float f in values)
            {
                float a=Mathf.Abs(f);
                if(a>=1)clipped++;
                localPeak=Mathf.Max(localPeak,a);
            }
            peak=Mathf.Max(peak,localPeak);
            var bytes=new byte[sizeof(float)*n];
            Buffer.BlockCopy(values,0,bytes,0,bytes.Length);
            pcm.Write(bytes,0,bytes.Length);
        }
    }
    public void Mark(string label)
    {
        Debug.Log($"[Mix] {label} frames={pcm.Position/(sizeof(float)*channels)} peak={localPeak:F4}");
        localPeak=0;
    }
    public void Check()
    {
        Debug.Log($"[Mix] end peak={peak:F4} clipped={clipped}");
        if(peak<.01f || clipped!=0)throw new Exception("silent or clipped mix");
    }
    public void Dispose()
    {
        AudioRenderer.Stop();
        Time.captureDeltaTime=oldStep;
        pcm.Dispose();
    }
}
