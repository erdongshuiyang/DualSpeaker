using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Web.Script.Serialization;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace DualSpeaker {
 public class DeviceChoice {
  public string Id,Name;
  public override string ToString(){return Name;}
 }
 public class CalibrationProfile {
  public double LeftDelayMs,RightDelayMs;public bool Calibrated;public double LastResidualMs;public double LastLevelBalanceDb;public string CalibrationTime="";public float LeftGain=-1,RightGain=-1,LeftBassDb,LeftMidDb,LeftTrebleDb,RightBassDb,RightMidDb,RightTrebleDb;public int LeftDeviceVolume=-1,RightDeviceVolume=-1;
 }
 public class Settings {
  public int Version=1;
  public string LeftId,RightId,BusId,MicId;
  public double LeftDelayMs,RightDelayMs;
  public float LeftGain=1f,RightGain=1f;
  public float MasterGain=1;
  public bool MasterMuted=false;
  public bool LeftMuted=false,RightMuted=false;
  public float LeftBassDb,LeftMidDb,LeftTrebleDb,RightBassDb,RightMidDb,RightTrebleDb;
  public int LeftDeviceVolume=-1,RightDeviceVolume=-1;
  public int VolumeStepPercent=8;
  public bool ShowVolumeOverlay=true;
  public bool StereoSplit=false;
  public bool Calibrated=false;
  public bool CalibrateOnStart=true;
  public bool AutoReconnect=true;
  public bool MinimizeToTray=false;
  public bool StartWithWindows=false;
  public int BufferMs=120;
  public int OutputBufferMs=60;
  public double LastResidualMs;
  public double LastLevelBalanceDb;
  public string CalibrationTime="";
  public Dictionary<string,CalibrationProfile> CalibrationProfiles;
 }
 public class RestoreState {
  public string ConsoleId,MultimediaId,CommunicationsId,BusId;
  public float Volume; public bool Mute;
 }
 public static class Files {
  public static readonly string Root=AppDomain.CurrentDomain.BaseDirectory;
  public static readonly string Config=Path.Combine(Root,"settings.json");
  public static readonly string Recovery=Path.Combine(Root,"restore-audio.json");
  static object gate=new object();static long logSize=-1;
  public static void Log(string s){lock(gate){string line=DateTime.Now.ToString("HH:mm:ss.fff")+" "+s;string logPath=Path.Combine(Root,"application.log");try{if(logSize<0)logSize=File.Exists(logPath)?new FileInfo(logPath).Length:0;if(logSize>2*1024*1024){try{string old=logPath+".1";if(File.Exists(old))File.Delete(old);File.Move(logPath,old);}catch{}logSize=0;}File.AppendAllText(logPath,line+Environment.NewLine,System.Text.Encoding.UTF8);logSize+=System.Text.Encoding.UTF8.GetByteCount(line+Environment.NewLine);}catch{}try{Console.WriteLine(line);}catch{}}}
  public static void Save(string path,object value){lock(gate){string json=new JavaScriptSerializer().Serialize(value);string tmp=path+".tmp";File.WriteAllText(tmp,json,System.Text.Encoding.UTF8);if(File.Exists(path)){if(path==Config)File.Replace(tmp,path,path+".bak",true);else File.Replace(tmp,path,null,true);}else File.Move(tmp,path);}}
  public static T Load<T>(string path) where T:class {lock(gate){try{if(File.Exists(path)){var value=new JavaScriptSerializer().Deserialize<T>(File.ReadAllText(path,System.Text.Encoding.UTF8));if(value!=null)return value;}}catch{}try{string bak=path+".bak";if(File.Exists(bak))return new JavaScriptSerializer().Deserialize<T>(File.ReadAllText(bak,System.Text.Encoding.UTF8));}catch{}return null;}}
 }
 public static class Devices {
  public static DeviceChoice[] List(DataFlow flow){using(var e=new MMDeviceEnumerator()){return e.EnumerateAudioEndPoints(flow,DeviceState.Active).Select(d=>new DeviceChoice{Id=d.ID,Name=d.FriendlyName}).ToArray();}}
  public static MMDevice Open(string id){using(var e=new MMDeviceEnumerator()){return e.GetDevice(id);}}
  public static string Default(Role role){using(var e=new MMDeviceEnumerator()){return e.GetDefaultAudioEndpoint(DataFlow.Render,role).ID;}}
  public static Settings Initial(){Settings s=Files.Load<Settings>(Files.Config)??new Settings();if(s.Version<1)s.Version=1;s.VolumeStepPercent=Math.Max(1,Math.Min(20,s.VolumeStepPercent));s.BufferMs=Math.Max(40,Math.Min(400,s.BufferMs));s.OutputBufferMs=Math.Max(40,Math.Min(200,s.OutputBufferMs));s.MasterGain=Math.Max(0,Math.Min(1,s.MasterGain));s.LeftGain=Math.Max(0,Math.Min(1,s.LeftGain));s.RightGain=Math.Max(0,Math.Min(1,s.RightGain));s.LeftBassDb=Math.Max(-12,Math.Min(12,s.LeftBassDb));s.LeftMidDb=Math.Max(-12,Math.Min(12,s.LeftMidDb));s.LeftTrebleDb=Math.Max(-12,Math.Min(12,s.LeftTrebleDb));s.RightBassDb=Math.Max(-12,Math.Min(12,s.RightBassDb));s.RightMidDb=Math.Max(-12,Math.Min(12,s.RightMidDb));s.RightTrebleDb=Math.Max(-12,Math.Min(12,s.RightTrebleDb));var ds=List(DataFlow.Render);var ms=List(DataFlow.Capture);
   if(!ds.Any(d=>d.Id==s.LeftId))s.LeftId=ds.Where(d=>d.Name.Contains("CCH")).Select(d=>d.Id).FirstOrDefault();
   if(!ds.Any(d=>d.Id==s.RightId))s.RightId=ds.Where(d=>d.Name.Contains("小爱")).Select(d=>d.Id).FirstOrDefault();
   if(!ds.Any(d=>d.Id==s.BusId))s.BusId=ds.Where(d=>d.Name.Contains("Realtek")).Select(d=>d.Id).FirstOrDefault();
   if(!ms.Any(d=>d.Id==s.MicId))s.MicId=ms.Select(d=>d.Id).FirstOrDefault();return s;
  }
 }
 public static class DefaultAudio {
  [ComImport,Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9")]class PolicyClient{}
  [ComImport,Guid("F8679F50-850A-41CF-9C72-430F290290C8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]interface IPolicy {
   [PreserveSig]int GetMixFormat(string id,out IntPtr format);
   [PreserveSig]int GetDeviceFormat(string id,int mode,out IntPtr format);
   [PreserveSig]int ResetDeviceFormat(string id);
   [PreserveSig]int SetDeviceFormat(string id,IntPtr endpoint,IntPtr mix);
   [PreserveSig]int GetProcessingPeriod(string id,int mode,IntPtr period,IntPtr minimum);
   [PreserveSig]int SetProcessingPeriod(string id,IntPtr period);
   [PreserveSig]int GetShareMode(string id,IntPtr mode);
   [PreserveSig]int SetShareMode(string id,IntPtr mode);
   [PreserveSig]int GetPropertyValue(string id,IntPtr key,IntPtr value);
   [PreserveSig]int SetPropertyValue(string id,IntPtr key,IntPtr value);
   [PreserveSig]int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)]string id,int role);
   [PreserveSig]int SetEndpointVisibility(string id,int visible);
  }
  public static void Set(string id,Role role){var p=(IPolicy)new PolicyClient();try{Marshal.ThrowExceptionForHR(p.SetDefaultEndpoint(id,(int)role));}finally{Marshal.ReleaseComObject(p);}}
  public static bool Recover(){var state=Files.Load<RestoreState>(Files.Recovery);if(state==null)return false;Restore(state);return true;}
  public static void Restore(RestoreState state){
   bool ok=true;
   foreach(var pair in new[]{new{Id=state.ConsoleId,Role=Role.Console},new{Id=state.MultimediaId,Role=Role.Multimedia},new{Id=state.CommunicationsId,Role=Role.Communications}}){try{if(!String.IsNullOrEmpty(pair.Id))Set(pair.Id,pair.Role);}catch(Exception ex){ok=false;Files.Log("恢复默认设备失败: "+ex.Message);}}
   try{using(var b=Devices.Open(state.BusId)){b.AudioEndpointVolume.MasterVolumeLevelScalar=state.Volume;b.AudioEndpointVolume.Mute=state.Mute;}}catch(Exception ex){ok=false;Files.Log("恢复声卡音量失败: "+ex.Message);}
   if(ok && File.Exists(Files.Recovery))File.Delete(Files.Recovery);
  }
 }
 public sealed class EndpointWatcher:IMMNotificationClient,IDisposable {
  MMDeviceEnumerator enumerator=new MMDeviceEnumerator();public event Action<string,string> Changed;
  public EndpointWatcher(){try{enumerator.RegisterEndpointNotificationCallback(this);}catch{}}
  public void OnDeviceStateChanged(string id,DeviceState state){Raise(id,"设备状态 "+state);}
  public void OnDeviceAdded(string id){}
  public void OnDeviceRemoved(string id){Raise(id,"设备移除");}
  public void OnDefaultDeviceChanged(DataFlow flow,Role role,string id){}
  public void OnPropertyValueChanged(string id,PropertyKey key){}
  void Raise(string id,string what){var handler=Changed;if(handler!=null)try{handler(id,what);}catch{}}
  public void Dispose(){try{enumerator.UnregisterEndpointNotificationCallback(this);}catch{}try{enumerator.Dispose();}catch{}}
 }
 public static class AudioPriority {
  [DllImport("avrt.dll",CharSet=CharSet.Unicode)]static extern IntPtr AvSetMmThreadCharacteristics(string name,ref uint index);
  [ThreadStatic]static bool marked;
  public static void ProAudio(){if(marked)return;marked=true;try{uint index=0;AvSetMmThreadCharacteristics("Pro Audio",ref index);}catch{}}
 }
 public sealed class Biquad {
  double b0=1,b1,b2,a1,a2,z1l,z2l,z1r,z2r;
  Biquad(double nb0,double nb1,double nb2,double na0,double na1,double na2){b0=nb0/na0;b1=nb1/na0;b2=nb2/na0;a1=na1/na0;a2=na2/na0;}
  public static Biquad LowShelf(double rate,double freq,double db){double A=Math.Pow(10,db/40),w=2*Math.PI*freq/rate,c=Math.Cos(w),s=Math.Sin(w),alpha=s/2*Math.Sqrt(2),beta=2*Math.Sqrt(A)*alpha;
   return new Biquad(A*((A+1)-(A-1)*c+beta),2*A*((A-1)-(A+1)*c),A*((A+1)-(A-1)*c-beta),(A+1)+(A-1)*c+beta,-2*((A-1)+(A+1)*c),(A+1)+(A-1)*c-beta);}
  public static Biquad HighShelf(double rate,double freq,double db){double A=Math.Pow(10,db/40),w=2*Math.PI*freq/rate,c=Math.Cos(w),s=Math.Sin(w),alpha=s/2*Math.Sqrt(2),beta=2*Math.Sqrt(A)*alpha;
   return new Biquad(A*((A+1)+(A-1)*c+beta),-2*A*((A-1)+(A+1)*c),A*((A+1)+(A-1)*c-beta),(A+1)-(A-1)*c+beta,2*((A-1)-(A+1)*c),(A+1)-(A-1)*c-beta);}
  public static Biquad Peak(double rate,double freq,double db,double q){double A=Math.Pow(10,db/40),w=2*Math.PI*freq/rate,c=Math.Cos(w),alpha=Math.Sin(w)/(2*q);return new Biquad(1+alpha*A,-2*c,1-alpha*A,1+alpha/A,-2*c,1-alpha/A);}
  public double GainDb(double freq,double rate){double w=2*Math.PI*freq/rate,z1r=Math.Cos(w),z1i=-Math.Sin(w),z2r=Math.Cos(2*w),z2i=-Math.Sin(2*w);double nr=b0+b1*z1r+b2*z2r,ni=b1*z1i+b2*z2i,dr=1+a1*z1r+a2*z2r,di=a1*z1i+a2*z2i;return 20*Math.Log10(Math.Sqrt((nr*nr+ni*ni)/(dr*dr+di*di)));}
  public void Process(float[] data,int frames){for(int i=0;i<frames;i++){double l=data[2*i],r=data[2*i+1],yl=b0*l+z1l;z1l=b1*l-a1*yl+z2l;z2l=b2*l-a2*yl;double yr=b0*r+z1r;z1r=b1*r-a1*yr+z2r;z2r=b2*r-a2*yr;data[2*i]=(float)yl;data[2*i+1]=(float)yr;}}
 }
 public sealed class ToneEq {
  Biquad low,mid,high;double lowDb=double.NaN,midDb=double.NaN,highDb=double.NaN;bool active;
  public void Configure(double lowGain,double midGain,double highGain,int rate){if(lowGain==lowDb&&midGain==midDb&&highGain==highDb)return;lowDb=lowGain;midDb=midGain;highDb=highGain;active=Math.Abs(lowGain)>.01||Math.Abs(midGain)>.01||Math.Abs(highGain)>.01;if(active){low=Biquad.LowShelf(rate,120,lowGain);mid=Biquad.Peak(rate,1000,midGain,.8);high=Biquad.HighShelf(rate,6000,highGain);}}
  public void Process(float[] samples,int frames){if(!active)return;low.Process(samples,frames);mid.Process(samples,frames);high.Process(samples,frames);}
  public static double ResponseDb(double lowGain,double midGain,double highGain,double freq,int rate){return Biquad.LowShelf(rate,120,lowGain).GainDb(freq,rate)+Biquad.Peak(rate,1000,midGain,.8).GainDb(freq,rate)+Biquad.HighShelf(rate,6000,highGain).GainDb(freq,rate);}
 }
 public sealed class ResampleKernel {
  public const int Half=32,Taps=Half*2,Phases=1024;
  readonly float[][] rows=new float[Phases+1][];
  public ResampleKernel(double step){double fc=.5/(Math.Max(1,step)*1.002);
   for(int q=0;q<=Phases;q++){double x=q/(double)Phases,sum=0;float[] row=new float[Taps];
    for(int k=-Half+1;k<=Half;k++){double t=k-x,h=0;if(Math.Abs(t)<Half){double w=.35875+.48829*Math.Cos(Math.PI*t/Half)+.14128*Math.Cos(2*Math.PI*t/Half)+.01168*Math.Cos(3*Math.PI*t/Half);h=2*fc*(Math.Abs(t)<1e-12?1:Math.Sin(2*Math.PI*fc*t)/(2*Math.PI*fc*t))*w;}row[k+Half-1]=(float)h;sum+=h;}
    for(int k=0;k<Taps;k++)row[k]=(float)(row[k]/sum);rows[q]=row;}}
  public float[] this[int q]{get{return rows[q];}}
 }
 public class AudioRing {
  public readonly int Rate;public readonly int Capacity;
  float[] samples;object gate=new object();long written;
  public AudioRing(int rate){Rate=rate;Capacity=rate*12;samples=new float[Capacity*2];}
  public long Written{get{lock(gate)return written;}}
  public void Write(float[] data,int frames){lock(gate){for(int i=0;i<frames;i++){int k=(int)((written+i)%Capacity)*2;samples[k]=data[2*i];samples[k+1]=data[2*i+1];}written+=frames;}}
  public void ReadAt(double start,double step,float[] result,int frames,out int unavailable,ResampleKernel kernel){unavailable=0;lock(gate){long end=written;bool unity=step==1.0;for(int i=0;i<frames;i++){double pos=start+i*step;long p=(long)Math.Floor(pos);if(p<0||p+1>=end||p<end-Capacity){result[2*i]=result[2*i+1]=0;if(p>=0)unavailable++;continue;}double frac=pos-p;
    if(unity&&frac==0){int a=(int)(p%Capacity)*2;result[2*i]=samples[a];result[2*i+1]=samples[a+1];continue;}
    double q=frac*ResampleKernel.Phases;int q0=(int)q;if(q0>=ResampleKernel.Phases)q0=ResampleKernel.Phases-1;float w=(float)(q-q0);float[] r0=kernel[q0],r1=kernel[q0+1];float l=0,r=0;
    for(int j=0;j<ResampleKernel.Taps;j++){long idx=p+j-ResampleKernel.Half+1;if(idx<0||idx>=end||idx<end-Capacity)continue;int a=(int)(idx%Capacity)*2;float c=r0[j]+(r1[j]-r0[j])*w;l+=samples[a]*c;r+=samples[a+1]*c;}
    result[2*i]=l;result[2*i+1]=r;}}}
 }
 public static class AudioConvert {
  public static float[] Decode(byte[] bytes,int count,WaveFormat f,bool mono){int frames=count/f.BlockAlign;int channels=f.Channels;int stride=f.BitsPerSample/8;bool ieee=f.Encoding==WaveFormatEncoding.IeeeFloat || (f is WaveFormatExtensible && ((WaveFormatExtensible)f).SubFormat.ToString().StartsWith("00000003"));var a=new float[frames*(mono?1:2)];for(int i=0;i<frames;i++){float sum=0,first=0,second=0;for(int ch=0;ch<channels;ch++){int k=i*f.BlockAlign+ch*stride;float x;
   if(ieee&&stride==4)x=BitConverter.ToSingle(bytes,k);else if(stride==2)x=BitConverter.ToInt16(bytes,k)/32768f;else if(stride==3){int v=bytes[k]|(bytes[k+1]<<8)|(bytes[k+2]<<16);if((v&0x800000)!=0)v|=unchecked((int)0xff000000);x=v/8388608f;}else if(stride==4)x=BitConverter.ToInt32(bytes,k)/2147483648f;else if(stride==1)x=(bytes[k]-128)/128f;else throw new NotSupportedException("不支持的音频格式: "+f);
   if(float.IsNaN(x)||float.IsInfinity(x))x=0;if(ch==0)first=x;if(ch==1)second=x;sum+=x;}
   if(mono)a[i]=sum/channels;else{a[2*i]=first;a[2*i+1]=channels>1?second:first;}}return a;}
 }
 public static class TestSignal {
  public static readonly double[] Offsets={0,.73,1.61,2.67,3.91,5.23};
  public const double Length=.09;
  public static double Chirp(bool left,double t){if(t<0||t>=Length)return 0;double f0=left?850:2300,f1=left?1850:3700;double w=Math.Sin(Math.PI*t/Length);return Math.Sin(2*Math.PI*(f0*t+.5*(f1-f0)*t*t/Length))*w*w;}
  public static float Value(bool left,double t){double value=0;foreach(double offset in Offsets){double x=t-offset;if(x>=0&&x<Length)value+=Chirp(left,x);}return (float)(0.16*value);}
 }
 public class OutputProvider:ISampleProvider {
  public WaveFormat WaveFormat{get;private set;}AudioRing ring;ResampleKernel kernel;bool left;Settings settings;object gate=new object();double position=double.NaN,appliedTarget=double.NaN,driftCorrection,driftIntegral,errorSmooth,smoothedGain=double.NaN;float[] scratch=new float[4096],scratchOld=new float[4096];ToneEq eq=new ToneEq();int xfadeLeft,xfadeTotal;double xfadeOldOffset;int fadeInLeft,fadeInTotal,fadeOutLeft,fadeOutTotal;bool fadingOut;
  public long MissingFrames;public long FramesRead;public float Peak;public float PeakHold;public long ClipFrames;public double DriftPpm;public double LagMs;
  public double CalibrationStart=double.NaN;public bool CalibrationActive=false;
  public OutputProvider(AudioRing r,int outputRate,bool isLeft,Settings s){ring=r;left=isLeft;settings=s;WaveFormat=WaveFormat.CreateIeeeFloatWaveFormat(outputRate,2);kernel=new ResampleKernel(r.Rate/(double)outputRate);}
  public void ResetTimeline(){lock(gate){position=double.NaN;xfadeLeft=0;driftCorrection=0;driftIntegral=0;errorSmooth=0;smoothedGain=double.NaN;}}
  public void FadeIn(){lock(gate){fadeInTotal=fadeInLeft=(int)(WaveFormat.SampleRate*.03);}}
  public void FadeOut(){lock(gate){fadeOutTotal=fadeOutLeft=(int)(WaveFormat.SampleRate*.03);fadingOut=true;}}
  static float Limit(float x){if(float.IsNaN(x)||float.IsInfinity(x))return 0;float a=Math.Abs(x);if(a<=.98f)return x;return Math.Sign(x)*(.98f+.02f*(float)Math.Tanh((a-.98f)/.02f));}
  void ShiftPosition(double shift){position+=shift;if(xfadeLeft>0)xfadeOldOffset-=shift;else{xfadeOldOffset=-shift;xfadeTotal=Math.Max(1,(int)(WaveFormat.SampleRate*.015));xfadeLeft=xfadeTotal;}}
  public int Read(float[] buffer,int offset,int count){AudioPriority.ProAudio();lock(gate){int frames=count/2;if(scratch.Length<frames*2)scratch=new float[frames*2];if(scratchOld.Length<frames*2)scratchOld=new float[frames*2];double delay=(left?settings.LeftDelayMs:settings.RightDelayMs);double target=Math.Round((Math.Max(40,settings.BufferMs)+delay)*ring.Rate/1000.0);long written=ring.Written;
   if(double.IsNaN(position)){position=written-target;appliedTarget=target;driftCorrection=0;driftIntegral=0;errorSmooth=0;}
   if(target!=appliedTarget){ShiftPosition(appliedTarget-target);appliedTarget=target;}
   double lag=written-position,error=lag-target;LagMs=lag*1000/ring.Rate;
   if(Math.Abs(error)>ring.Rate*2){position=written-target;appliedTarget=target;driftCorrection=0;driftIntegral=0;errorSmooth=0;xfadeLeft=0;fadeInTotal=fadeInLeft=(int)(WaveFormat.SampleRate*.02);Files.Log((left?"左":"右")+"输出缓冲重新定位");lag=target;error=0;LagMs=target*1000/ring.Rate;}
   else if(Math.Abs(error)>ring.Rate*.015){double jump=error;ShiftPosition(jump);errorSmooth=0;lag=written-position;error=lag-target;LagMs=lag*1000/ring.Rate;Files.Log((left?"左":"右")+"输出延迟对齐 | 偏差 "+(jump*1000/ring.Rate).ToString("+0.0;-0.0;0.0")+" ms");}
   else{double errorSeconds=error/ring.Rate,dt=frames/(double)WaveFormat.SampleRate;errorSmooth+=(errorSeconds-errorSmooth)*Math.Min(1,dt/.4);if(Math.Abs(errorSmooth)>=.001)driftIntegral=Math.Max(-.004,Math.Min(.004,driftIntegral+errorSmooth*dt*.08));double targetCorrection=Math.Max(-.0025,Math.Min(.0025,.25*errorSmooth+driftIntegral));driftCorrection+=(targetCorrection-driftCorrection)*Math.Min(1,dt/.15);if(Math.Abs(errorSmooth)<.0008&&Math.Abs(driftIntegral)<.00003&&Math.Abs(driftCorrection)<3e-6){driftCorrection=0;driftIntegral*=Math.Max(0,1-dt/.8);position=Math.Round(position);}}
   DriftPpm=driftCorrection*1000000;
   double step=(double)ring.Rate/WaveFormat.SampleRate*(1+driftCorrection);int missing;ring.ReadAt(position,step,scratch,frames,out missing,kernel);MissingFrames+=missing;
   if(xfadeLeft>0){int missingOld;ring.ReadAt(position+xfadeOldOffset,step,scratchOld,frames,out missingOld,kernel);int n=Math.Min(frames,xfadeLeft);for(int i=0;i<n;i++){float w=1f-(xfadeLeft-i)/(float)xfadeTotal;scratch[2*i]=scratchOld[2*i]*(1-w)+scratch[2*i]*w;scratch[2*i+1]=scratchOld[2*i+1]*(1-w)+scratch[2*i+1]*w;}xfadeLeft-=n;}
   eq.Configure(left?settings.LeftBassDb:settings.RightBassDb,left?settings.LeftMidDb:settings.RightMidDb,left?settings.LeftTrebleDb:settings.RightTrebleDb,WaveFormat.SampleRate);if(!CalibrationActive)eq.Process(scratch,frames);
   float mute=((left?settings.LeftMuted:settings.RightMuted)&&!CalibrationActive)?0:1;float targetGain=CalibrationActive?1f:(left?settings.LeftGain:settings.RightGain)*(settings.MasterMuted?0:Math.Max(0,Math.Min(1,settings.MasterGain)))*mute;if(double.IsNaN(smoothedGain))smoothedGain=targetGain;int rampFrames=Math.Min(frames,Math.Max(1,(int)(WaveFormat.SampleRate*.012)));double g=smoothedGain,gainDelta=(targetGain-smoothedGain)/Math.Max(1,rampFrames);float peak=0;
   for(int i=0;i<frames;i++){float a=scratch[2*i],b=scratch[2*i+1];if(settings.StereoSplit){a=b=left?a:b;}if(CalibrationActive){a=b=TestSignal.Value(left,((written-target-CalibrationStart)/ring.Rate)+i/(double)WaveFormat.SampleRate);}float gain=(float)g;if(i<rampFrames)g+=gainDelta;a*=gain;b*=gain;float fade=1f;if(fadeInLeft>0){fade=1f-fadeInLeft/(float)fadeInTotal;fadeInLeft--;}if(fadingOut){fade*=fadeOutLeft>0?fadeOutLeft/(float)fadeOutTotal:0f;if(fadeOutLeft>0)fadeOutLeft--;}float la=a*fade,lb=b*fade;if(Math.Abs(la)>1f||Math.Abs(lb)>1f)ClipFrames++;a=Limit(la);b=Limit(lb);buffer[offset+2*i]=a;buffer[offset+2*i+1]=b;peak=Math.Max(peak,Math.Max(Math.Abs(a),Math.Abs(b)));}
   smoothedGain=frames>=rampFrames?targetGain:g;Peak=peak;PeakHold=Math.Max(peak,PeakHold*.9995f);FramesRead+=frames;position+=frames*step;return count;
  }}
 }
 class Silence:ISampleProvider {public WaveFormat WaveFormat{get;private set;}public Silence(int rate){WaveFormat=WaveFormat.CreateIeeeFloatWaveFormat(rate,2);}public int Read(float[] b,int o,int c){Array.Clear(b,o,c);return c;}}
 class CalibrationSource:ISampleProvider {long frame;public WaveFormat WaveFormat{get;private set;}public CalibrationSource(int rate){WaveFormat=WaveFormat.CreateIeeeFloatWaveFormat(rate,2);}public int Read(float[] b,int o,int c){for(int i=0;i<c/2;i++){double t=frame/(double)WaveFormat.SampleRate-1;b[o+2*i]=TestSignal.Value(true,t);b[o+2*i+1]=TestSignal.Value(false,t);frame++;}return c;}}
 public class AudioEngine:IDisposable {
  public Settings Settings;public OutputProvider Left,Right;public AudioRing Ring;public bool Running;public float InputPeak;public long InputFrames;public string Error="";public bool SpeakerMuted;public int MuteCorrections;public string CaptureFormat="",LeftMixFormat="",RightMixFormat="";
  MMDevice bus,leftDevice,rightDevice;ProcessAudioCapture capture;WasapiOut leftOut,rightOut,keepAlive;MediaPlaybackPresence mediaPresence;RestoreState restore;bool stopping;object stopGate=new object();volatile DemoMusic demoSource;Thread muteGuard;ManualResetEvent muteStop;
  public bool MediaPlaybackActive{get{return mediaPresence!=null&&mediaPresence.Active;}}
  public event Action<bool> MediaMuteRequested;
  public AudioEngine(Settings settings){Settings=settings;}
  public void Start(bool routeDefault){if(Running)return;if(String.IsNullOrEmpty(Settings.BusId)||String.IsNullOrEmpty(Settings.LeftId)||String.IsNullOrEmpty(Settings.RightId))throw new Exception("请选择电脑内置声卡和两个音响。");if(Settings.LeftId==Settings.RightId||Settings.BusId==Settings.LeftId||Settings.BusId==Settings.RightId)throw new Exception("音源声卡、左音响、右音响必须是三个不同设备。");
   try{bus=Devices.Open(Settings.BusId);leftDevice=Devices.Open(Settings.LeftId);rightDevice=Devices.Open(Settings.RightId);
    stopping=false;
    restore=new RestoreState{ConsoleId=Devices.Default(Role.Console),MultimediaId=Devices.Default(Role.Multimedia),CommunicationsId=Devices.Default(Role.Communications),BusId=Settings.BusId,Volume=bus.AudioEndpointVolume.MasterVolumeLevelScalar,Mute=bus.AudioEndpointVolume.Mute};Files.Save(Files.Recovery,restore);
    bus.AudioEndpointVolume.Mute=true;bus.AudioEndpointVolume.MasterVolumeLevelScalar=0;
    StartMuteGuard();
    capture=new ProcessAudioCapture();Ring=new AudioRing(capture.WaveFormat.SampleRate);LeftMixFormat=leftDevice.AudioClient.MixFormat.ToString();RightMixFormat=rightDevice.AudioClient.MixFormat.ToString();
    capture.DataAvailable+=(s,e)=>{try{var a=AudioConvert.Decode(e.Buffer,e.BytesRecorded,capture.WaveFormat,false);var demo=demoSource;if(demo!=null)demo.Read(a,0,a.Length);float p=0;for(int i=0;i<a.Length;i++)p=Math.Max(p,Math.Abs(a[i]));InputPeak=p;Ring.Write(a,a.Length/2);InputFrames+=a.Length/2;}catch(Exception ex){Error=ex.Message;}};
    capture.RecordingStopped+=(s,e)=>{if(!stopping&&e.Exception!=null){Error="音源采集停止: "+e.Exception.Message;Files.Log(Error);}};
    keepAlive=new WasapiOut(bus,AudioClientShareMode.Shared,false,60);keepAlive.Init(new SampleToWaveProvider(new Silence(Ring.Rate)));
    capture.StartRecording();CaptureFormat=capture.WaveFormat.ToString();keepAlive.Play();Thread.Sleep(180);
    Left=new OutputProvider(Ring,leftDevice.AudioClient.MixFormat.SampleRate,true,Settings);Right=new OutputProvider(Ring,rightDevice.AudioClient.MixFormat.SampleRate,false,Settings);
    int renderBuffer=Math.Max(40,Math.Min(200,Settings.OutputBufferMs));
    leftOut=new WasapiOut(leftDevice,AudioClientShareMode.Shared,true,renderBuffer);rightOut=new WasapiOut(rightDevice,AudioClientShareMode.Shared,true,renderBuffer);
    leftOut.Init(new SampleToWaveProvider(Left));rightOut.Init(new SampleToWaveProvider(Right));
    leftOut.PlaybackStopped+=(s,e)=>{if(!stopping&&e.Exception!=null){Error="左音响断开: "+e.Exception.Message;Files.Log(Error);}};rightOut.PlaybackStopped+=(s,e)=>{if(!stopping&&e.Exception!=null){Error="右音响断开: "+e.Exception.Message;Files.Log(Error);}};
    leftOut.Play();rightOut.Play();Thread.Sleep(800);Left.ResetTimeline();Right.ResetTimeline();Left.FadeIn();Right.FadeIn();Running=true;if(routeDefault){DefaultAudio.Set(Settings.BusId,Role.Console);DefaultAudio.Set(Settings.BusId,Role.Multimedia);}
    mediaPresence=new MediaPlaybackPresence();mediaPresence.MuteRequested+=muted=>{var handler=MediaMuteRequested;if(handler!=null)handler(muted);else Settings.MasterMuted=muted;};try{mediaPresence.Start();}catch(Exception ex){Files.Log("蓝牙媒体状态兼容未启用: "+ex.Message);}
    Files.Log("双音响已启动 | source="+bus.FriendlyName+" | left="+leftDevice.FriendlyName+" | right="+rightDevice.FriendlyName+" | mode="+(Settings.StereoSplit?"左右声道":"双音响立体声")+" | capture="+CaptureFormat+" | leftMix="+LeftMixFormat+" | rightMix="+RightMixFormat+" | sourceBuffer="+Settings.BufferMs+" ms | outputRequest="+renderBuffer+" ms | 静音保护已启用");
   }catch{Stop();throw;}
  }
  public void EnableCalibration(){double start=Ring.Written+Ring.Rate;Left.CalibrationStart=start;Right.CalibrationStart=start;Left.CalibrationActive=true;Right.CalibrationActive=true;}
  public void BeginDemo(){demoSource=new DemoMusic();}
  public void EndDemo(){demoSource=null;}
  void StartMuteGuard(){muteStop=new ManualResetEvent(false);muteGuard=new Thread(()=>{AudioPriority.ProAudio();MMDevice endpoint=null;try{endpoint=Devices.Open(Settings.BusId);while(!muteStop.WaitOne(75)){try{var volume=endpoint.AudioEndpointVolume;if(!volume.Mute||volume.MasterVolumeLevelScalar>.0001f){volume.Mute=true;volume.MasterVolumeLevelScalar=0;MuteCorrections++;Files.Log("静音保护：内置扬声器被解除静音或调高音量，已恢复静音。");}SpeakerMuted=volume.Mute&&volume.MasterVolumeLevelScalar<.0001f;}catch(Exception ex){Error="内置扬声器静音保护失败: "+ex.Message;Files.Log(Error);break;}}}catch(Exception ex){Error="内置扬声器静音保护失败: "+ex.Message;}finally{if(endpoint!=null)endpoint.Dispose();}}){IsBackground=true,Name="Internal speaker mute guard"};muteGuard.SetApartmentState(ApartmentState.MTA);muteGuard.Start();}
  void StopMuteGuard(){if(muteStop!=null)muteStop.Set();if(muteGuard!=null){muteGuard.Join();muteGuard=null;}if(muteStop!=null){muteStop.Dispose();muteStop=null;}SpeakerMuted=false;}
  public void DisableCalibration(){if(Left!=null)Left.CalibrationActive=false;if(Right!=null)Right.CalibrationActive=false;}
  public void Stop(){lock(stopGate){stopping=true;DisableCalibration();if(Left!=null)Left.FadeOut();if(Right!=null)Right.FadeOut();if(leftOut!=null||rightOut!=null)Thread.Sleep(70);foreach(var o in new[]{leftOut,rightOut,keepAlive})if(o!=null){try{o.Stop();o.Dispose();}catch{}}leftOut=rightOut=keepAlive=null;if(capture!=null){try{capture.StopRecording();capture.Dispose();}catch{}capture=null;}if(mediaPresence!=null){mediaPresence.Dispose();mediaPresence=null;}StopMuteGuard();if(restore!=null){DefaultAudio.Restore(restore);restore=null;}foreach(var d in new[]{bus,leftDevice,rightDevice})if(d!=null){try{d.Dispose();}catch{}}bus=leftDevice=rightDevice=null;Running=false;Files.Log("双音响已停止，恢复原来的系统输出与内置声卡音量。");}}
  public void Dispose(){Stop();}
 }
}
