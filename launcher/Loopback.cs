using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace MyPhone
{
    public sealed class AudioOutput
    {
        public string Id,Name;
        public bool Default;
        public override string ToString()=>(Default?"默认  ·  ":"")+Name;
    }

    // WASAPI shared-mode render endpoint loopback. Capture endpoints (microphones) are never opened.
    public sealed class Loopback : IDisposable
    {
        [ComImport,Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]class Devices {}
        [ComImport,Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Enumerator {
            void EnumAudioEndpoints(int flow,int state,out Collection devices);
            void GetDefaultAudioEndpoint(int flow,int role,out Device device);
            void GetDevice([MarshalAs(UnmanagedType.LPWStr)]string id,out Device device);
        }
        [ComImport,Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Collection {void GetCount(out int n);void Item(int i,out Device device);}
        [ComImport,Guid("D666063F-1587-4E43-81F1-B948E807363F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Device {
            void Activate(ref Guid iid,int context,IntPtr parameters,[MarshalAs(UnmanagedType.IUnknown)]out object result);
            void OpenPropertyStore(int mode,out Properties props);
            void GetId([MarshalAs(UnmanagedType.LPWStr)]out string id);
        }
        [StructLayout(LayoutKind.Sequential)]struct Key {public Guid fmtid;public int pid;}
        [StructLayout(LayoutKind.Explicit,Size=24)]struct Variant {[FieldOffset(0)]public ushort type;[FieldOffset(8)]public IntPtr ptr;}
        [DllImport("ole32.dll")]static extern int PropVariantClear(ref Variant value);
        [ComImport,Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Properties {void GetCount();void GetAt();void GetValue(ref Key key,out Variant value);}
        [StructLayout(LayoutKind.Sequential,Pack=2)]
        struct WaveFormat {
            public ushort Tag,Channels;
            public int SampleRate,BytesPerSecond;
            public ushort BlockAlign,Bits,Extra;
        }
        [ComImport,Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface AudioClient {
            void Initialize(int mode,uint flags,long buffer,long period,ref WaveFormat format,IntPtr session);
            void GetBufferSize();void GetStreamLatency();void GetCurrentPadding();void IsFormatSupported();
            void GetMixFormat(out IntPtr format);
            void GetDevicePeriod();void Start();void Stop();void Reset();void SetEventHandle();
            void GetService(ref Guid iid,[MarshalAs(UnmanagedType.IUnknown)]out object service);
        }
        [ComImport,Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface CaptureClient {
            void GetBuffer(out IntPtr data,out int frames,out int flags,IntPtr position,IntPtr qpc);
            void ReleaseBuffer(int frames);
            void GetNextPacketSize(out int frames);
        }
        static void Release(object o){if(o!=null)Marshal.ReleaseComObject(o);}
        public static List<AudioOutput> List()
        {
            var api=(Enumerator)new Devices();
            Collection list=null;
            var result=new List<AudioOutput>();
            try{
                api.EnumAudioEndpoints(0,1,out list);
                list.GetCount(out int n);
                if(n==0)return result;
                string defaultId=null;
                try{
                    api.GetDefaultAudioEndpoint(0,1,out Device def);
                    def.GetId(out defaultId);Release(def);
                }catch(COMException e) when((uint)e.HResult==0x80070490){}
                for(int i=0;i<n;i++){
                    list.Item(i,out Device d);
                    Properties props=null;
                    try{
                        d.GetId(out string id);
                        d.OpenPropertyStore(0,out props);
                        var key=new Key{fmtid=new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"),pid=14};
                        props.GetValue(ref key,out Variant v);
                        string name=v.type==31?Marshal.PtrToStringUni(v.ptr):id;
                        PropVariantClear(ref v);
                        var output=new AudioOutput{Id=id,Name=name,Default=id==defaultId};
                        result.Insert(output.Default?0:result.Count,output);
                    }finally{Release(props);Release(d);}
                }
                return result;
            }finally{Release(list);Release(api);}
        }

        AudioClient audio;
        CaptureClient capture;
        public const int Rate=48000;
        public Loopback(string id)
        {
            var api=(Enumerator)new Devices();
            Device endpoint=null;
            var format=new WaveFormat{Tag=1,Channels=2,SampleRate=Rate,BytesPerSecond=Rate*4,BlockAlign=4,Bits=16};
            try{
                api.GetDevice(id,out endpoint);
                var iid=typeof(AudioClient).GUID;
                endpoint.Activate(ref iid,23,IntPtr.Zero,out var obj);
                audio=(AudioClient)obj;
                // Request stereo PCM16. Windows mixes/downsamples to 48 kHz before the USB transfer.
                const uint loopback=0x20000,convertPcm=0x80000000;
                audio.Initialize(0,loopback|convertPcm,800000,0,ref format,IntPtr.Zero);
                iid=typeof(CaptureClient).GUID;
                audio.GetService(ref iid,out object service);
                capture=(CaptureClient)service;
                audio.Start();
            }catch{Dispose();throw;}
            finally{Release(endpoint);Release(api);}
        }
        public int Read(byte[] pcm)
        {
            capture.GetNextPacketSize(out int size);
            if(size==0)return 0;
            capture.GetBuffer(out var data,out int frames,out int flags,IntPtr.Zero,IntPtr.Zero);
            try{
                if((flags&2)!=0)Array.Clear(pcm,0,frames*4);
                else Marshal.Copy(data,pcm,0,frames*4);
                return frames*4;
            }finally{capture.ReleaseBuffer(frames);}
        }
        public void Dispose(){
            Release(capture);capture=null;
            Release(audio);audio=null;
        }
    }
}
