using System;
using NWaves.Filters.BiQuad;

namespace MyPhone
{
    public class SoundProfile
    {
        internal bool Bypass;
        public int Voice, Bass, Compression, Level, Ceiling=-1;
        public int[] Eq=new int[10];
        public SoundProfile Copy()
        {
            var copy=(SoundProfile)MemberwiseClone();
            copy.Eq=(int[])Eq.Clone();
            return copy;
        }
    }

    public class SoundSettings
    {
        internal static readonly string[] Names={"手机外放","电影对白","流行音乐","网课会议","深夜模式","游戏","自定义"};
        static readonly SoundProfile[] Presets={
            new SoundProfile{Voice=28,Bass=36,Compression=32,Level=30,Eq=new[]{-6,-4,-1,1,0,0,1,1,0,-1}},
            new SoundProfile{Voice=65,Bass=20,Compression=45,Level=40,Eq=new[]{-4,-3,-1,-1,0,1,1,0,0,0}},
            new SoundProfile{Voice=15,Bass=48,Compression=18,Level=10,Eq=new[]{-3,-2,1,2,0,-1,0,1,2,1}},
            new SoundProfile{Voice=72,Bass=0,Compression=35,Level=60,Eq=new[]{-9,-7,-4,-2,0,1,0,0,-2,-4}},
            new SoundProfile{Voice=42,Bass=8,Compression=85,Level=65,Ceiling=-6,Eq=new[]{-6,-5,-3,0,0,0,0,-1,-3,-4}},
            new SoundProfile{Voice=20,Bass=12,Compression=22,Level=0,Eq=new[]{-5,-3,-1,-1,0,1,2,2,1,0}}
        };
        public bool Enabled;
        public int Preset;
        public SoundProfile Custom=Presets[0].Copy();
        public SoundProfile Current => Preset==Presets.Length ? Custom : Presets[Preset];

        public void Normalize()
        {
            if(Preset<0 || Preset>Presets.Length)Preset=0;
            if(Custom.Eq.Length!=10)Custom.Eq=new int[10];
            for(int i=0;i<10;i++)Custom.Eq[i]=Limit(Custom.Eq[i],-12,12);
            Custom.Voice=Limit(Custom.Voice,0,100);
            Custom.Bass=Limit(Custom.Bass,0,100);
            Custom.Compression=Limit(Custom.Compression,0,100);
            Custom.Level=Limit(Custom.Level,0,100);
            Custom.Ceiling=Limit(Custom.Ceiling,-12,-1);
        }
        static int Limit(int n,int min,int max)=>Math.Max(min,Math.Min(max,n));
    }

    // Each instance belongs to one audio thread. The UI publishes a copy at packet boundaries.
    public sealed class SoundDsp
    {
        const int Rate=Loopback.Rate;
        public static readonly double[] Bands={31.25,62.5,125,250,500,1000,2000,4000,8000,16000};
        readonly PeakFilter[] left=new PeakFilter[10],right=new PeakFilter[10];
        readonly PeakFilter presence=new PeakFilter(2400.0/Rate,.8,0);
        readonly HighPassFilter subsonic=new HighPassFilter(38.0/Rate,.707);
        readonly LowPassFilter bass1=new LowPassFilter(125.0/Rate,.707),bass2=new LowPassFilter(125.0/Rate,.707);
        readonly HighPassFilter dc=new HighPassFilter(160.0/Rate,.707);
        readonly LowPassFilter fizz=new LowPassFilter(530.0/Rate,.707);
        readonly float[] eq=new float[10];
        SoundProfile profile=new SoundProfile();
        float voiceGain;
        float wet, bassMix, compressor, leveler, ceiling=1,limitGain=1, power, envelope, makeup=1, dynamicGain=1;
        float targetWet,targetCeiling=1;
        int tick;
        public float ReductionDb {get;private set;}
        public int InputPeak {get;private set;}
        public SoundDsp()
        {
            for(int i=0;i<10;i++){
                left[i]=new PeakFilter(Bands[i]/Rate,1.4,0);
                right[i]=new PeakFilter(Bands[i]/Rate,1.4,0);
            }
        }
        public void Configure(SoundProfile next,bool enabled,bool initial=false)
        {
            profile=next;
            targetWet=enabled?1:0;
            targetCeiling=(float)Math.Pow(10,next.Ceiling/20.0);
            ceiling=Math.Min(ceiling,targetCeiling);
            if(initial){
                wet=targetWet; ceiling=targetCeiling;
                bassMix=next.Bass*.01f; compressor=next.Compression*.01f; leveler=next.Level*.01f;
                UpdateFilters(true);
            }
        }
        void UpdateFilters(bool initial)
        {
            // Ramp preset changes by at most 0.5 dB per millisecond.
            float Step(float value,float target)=>initial?target:value+Math.Max(-.5f,Math.Min(.5f,target-value));
            for(int i=0;i<10;i++){
                if(eq[i]==profile.Eq[i])continue;
                eq[i]=Step(eq[i],profile.Eq[i]);
                left[i].Change(Bands[i]/Rate,1.4,eq[i]);
                right[i].Change(Bands[i]/Rate,1.4,eq[i]);
            }
            float targetVoice=profile.Voice*.06f;
            if(voiceGain!=targetVoice){
                voiceGain=Step(voiceGain,targetVoice);
                presence.Change(2400.0/Rate,.8,voiceGain);
            }
        }
        // Gain control runs at 1 kHz. The two channels share an envelope to preserve the stereo image.
        void UpdateGains()
        {
            UpdateFilters(false);
            bassMix+=(profile.Bass*.01f-bassMix)*.12f;
            compressor+=(profile.Compression*.01f-compressor)*.12f;
            leveler+=(profile.Level*.01f-leveler)*.12f;
            ceiling+=(targetCeiling-ceiling)*.2f;
            float target=1;
            if(power>1e-5f)target=(float)Math.Max(.4,Math.Min(2,.105/Math.Sqrt(power)));
            makeup+=(target-makeup)*(target<makeup ? .015f : .001f);
            float compression=envelope>.16f?(float)Math.Pow(.16/envelope,.8*compressor):1;
            dynamicGain=compression*(1+leveler*(makeup-1));
        }
        void ProcessFrame(ref float l,ref float r,float volume)
        {
            float dryL=l,dryR=r;
            float mid=(l+r)*.5f;
            float voice=presence.Process(mid)-mid;
            // Rectification and soft saturation create audible even and odd harmonics of the bass.
            float low=bass2.Process(bass1.Process(subsonic.Process(mid)));
            float harmonic=fizz.Process(dc.Process(Math.Abs(low)+low/(1+6*Math.Abs(low))));
            float add=voice+harmonic*bassMix*1.6f;
            l+=add;r+=add;
            for(int i=0;i<10;i++){
                l=left[i].Process(l);r=right[i].Process(r);
            }
            float peak=Math.Max(Math.Abs(l),Math.Abs(r));
            envelope+=(peak-envelope)*(peak>envelope ? .0035f : .00014f);
            power+=((l*l+r*r)*.5f-power)*.00007f;
            if(++tick==48){tick=0;UpdateGains();}
            float gain=dynamicGain*volume;
            float top=peak*gain;
            limitGain=Math.Min(limitGain+(1-limitGain)*.00025f,top>ceiling?ceiling/top:1);
            gain*=limitGain;
            wet=wet<targetWet?Math.Min(1,wet+.002f):Math.Max(targetWet,wet-.002f);
            l=dryL*volume*(1-wet)+l*gain*wet;
            r=dryR*volume*(1-wet)+r*gain*wet;
        }

        public int Process(byte[] data,int length,int gain,ref int toneFrames)
        {
            int peak=0,input=0;
            float minGain=1;
            for(int i=0;i<length;i+=4){
                int beep=0;
                if(toneFrames>0){
                    int t=Rate/2-toneFrames--;
                    double wave=Math.Sin(2*Math.PI*(t<12000?523.25:659.25)*t/Rate);
                    beep=(int)(wave*3600*Math.Min(1,Math.Min(t%12000,12000-t%12000)/480.0));
                }
                int a=(short)(data[i]|data[i+1]<<8)+beep;
                int b=(short)(data[i+2]|data[i+3]<<8)+beep;
                input=Math.Max(input,Math.Max(Math.Abs(a),Math.Abs(b)));
                float l=a/32768f,r=b/32768f;
                ProcessFrame(ref l,ref r,gain*.01f);
                if(wet==0 && targetWet==0){
                    a=a*gain/100;b=b*gain/100;
                }else{
                    minGain=Math.Min(minGain,limitGain);
                    a=(int)(l*32768);b=(int)(r*32768);
                }
                a=Math.Max(-32768,Math.Min(32767,a));b=Math.Max(-32768,Math.Min(32767,b));
                data[i]=(byte)a;data[i+1]=(byte)(a>>8);
                data[i+2]=(byte)b;data[i+3]=(byte)(b>>8);
                peak=Math.Max(peak,Math.Max(Math.Abs(a),Math.Abs(b)));
            }
            InputPeak=input;
            ReductionDb=(float)(-20*Math.Log10(minGain));
            return peak;
        }
    }
}
