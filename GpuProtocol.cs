using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Net.Sockets;
using System.Collections.Generic;

namespace GpuWhiteLight
{
    // Implements the documented OpenRGB SDK protocol 3. No native register writes.
    public sealed class Mode
    {
        public string Name;
        public uint Value, Flags, SpeedMin, SpeedMax, BrightMin, BrightMax;
        public uint ColorsMin, ColorsMax, Speed, Brightness, Direction, ColorMode;
        public uint[] Colors;
        public static Mode Read(BinaryReader r)
        {
            Mode m = new Mode(); m.Name = Wire.String(r);
            m.Value=r.ReadUInt32(); m.Flags=r.ReadUInt32(); m.SpeedMin=r.ReadUInt32(); m.SpeedMax=r.ReadUInt32();
            m.BrightMin=r.ReadUInt32(); m.BrightMax=r.ReadUInt32(); m.ColorsMin=r.ReadUInt32(); m.ColorsMax=r.ReadUInt32();
            m.Speed=r.ReadUInt32(); m.Brightness=r.ReadUInt32(); m.Direction=r.ReadUInt32(); m.ColorMode=r.ReadUInt32();
            m.Colors=Wire.Colors(r); return m;
        }
        public void Write(BinaryWriter w, uint color)
        {
            Wire.String(w, Name); w.Write(Value); w.Write(Flags); w.Write(SpeedMin); w.Write(SpeedMax);
            w.Write(BrightMin); w.Write(BrightMax); w.Write(ColorsMin); w.Write(ColorsMax); w.Write(Speed);
            w.Write((Flags & 16)!=0 ? BrightMax : Brightness); w.Write(Direction);
            // Official flags: HAS_MODE_SPECIFIC_COLOR=0x40, HAS_PER_LED_COLOR=0x20.
            uint colorMode = (Flags & 64)!=0 ? 2u : ((Flags & 32)!=0 ? 1u : ColorMode);
            w.Write(colorMode);
            int count = Colors.Length;
            if (colorMode==2) count = (int)Math.Max(ColorsMin, Math.Max(1u,(uint)count));
            if (count>4096 || (ColorsMax>0 && count>ColorsMax)) throw new InvalidDataException("显卡灯效颜色数量异常。");
            w.Write((ushort)count); for(int i=0;i<count;i++) w.Write(color);
        }
    }
    public sealed class Device
    {
        public uint Id, Type;
        public int ActiveMode;
        public string Name, Vendor, Description, Version, Serial, Location;
        public List<Mode> Modes = new List<Mode>();
        public uint[] Colors;
        public int LedCount;
        public bool IsGpu { get { return Type==2; } }
        public string Identity { get { return Type+"|"+Name+"|"+Vendor+"|"+Serial+"|"+Location; } }
        public override string ToString() { return Name+"  ·  "+LedCount+" 个灯珠"; }
        public int WhiteMode()
        {
            string[] names={"Static","Direct","Solid","Fixed","Steady","Constant"};
            foreach(string name in names) for(int i=0;i<Modes.Count;i++)
                if(string.Equals(Modes[i].Name,name,StringComparison.OrdinalIgnoreCase)) return i;
            return -1;
        }
        public static Device Parse(uint id, byte[] data)
        {
            using(BinaryReader r=new BinaryReader(new MemoryStream(data),Encoding.UTF8))
            {
                if(r.ReadUInt32()!=data.Length) throw new InvalidDataException("控制器数据长度不一致。");
                Device d=new Device(); d.Id=id; d.Type=r.ReadUInt32(); d.Name=Wire.String(r); d.Vendor=Wire.String(r);
                d.Description=Wire.String(r); d.Version=Wire.String(r); d.Serial=Wire.String(r); d.Location=Wire.String(r);
                int modes=r.ReadUInt16(); if(modes>1024) throw new InvalidDataException("灯效数量异常。");
                d.ActiveMode=r.ReadInt32(); for(int i=0;i<modes;i++) d.Modes.Add(Mode.Read(r));
                int zones=r.ReadUInt16();
                for(int i=0;i<zones;i++) { Wire.String(r); Wire.Skip(r,16); int n=r.ReadUInt16(); Wire.Skip(r,n); }
                d.LedCount=r.ReadUInt16();
                for(int i=0;i<d.LedCount;i++) { Wire.String(r); r.ReadUInt32(); }
                d.Colors=Wire.Colors(r);
                if(r.BaseStream.Position!=r.BaseStream.Length) throw new InvalidDataException("不支持的控制器数据格式。");
                return d;
            }
        }
    }
    public static class Wire
    {
        public static string String(BinaryReader r)
        {
            int n=r.ReadUInt16(); if(n<1) throw new InvalidDataException("字符串长度无效。");
            byte[] b=r.ReadBytes(n); if(b.Length!=n || b[n-1]!=0) throw new InvalidDataException("控制器字符串损坏。");
            return Encoding.UTF8.GetString(b,0,n-1);
        }
        public static void String(BinaryWriter w,string s) { byte[] b=Encoding.UTF8.GetBytes(s+"\0"); w.Write(checked((ushort)b.Length)); w.Write(b); }
        public static void Skip(BinaryReader r,int n) { if(n<0 || n>r.BaseStream.Length-r.BaseStream.Position) throw new EndOfStreamException(); r.BaseStream.Position+=n; }
        public static uint[] Colors(BinaryReader r) { int n=r.ReadUInt16(); uint[] c=new uint[n]; for(int i=0;i<n;i++) c[i]=r.ReadUInt32(); return c; }
        public static byte[] Build(Action<BinaryWriter> action)
        { using(MemoryStream ms=new MemoryStream()) { using(BinaryWriter w=new BinaryWriter(ms,Encoding.UTF8,true)) action(w); return ms.ToArray(); } }
        public static uint White(int percent)
        { if(percent<0 || percent>100) throw new ArgumentOutOfRangeException("percent"); uint v=(uint)Math.Round(percent*255.0/100); return v|(v<<8)|(v<<16); }
    }
    public sealed class Sdk : IDisposable
    {
        TcpClient client; Stream stream; bool invalidated;
        public bool Invalidated { get { return invalidated; } }
        public Sdk(int port)
        {
            client=new TcpClient(); client.NoDelay=true; client.ReceiveTimeout=5000; client.SendTimeout=5000;
            try { client.Connect("127.0.0.1",port); stream=client.GetStream(); Negotiate();
            } catch { client.Close(); throw; }
        }
        internal Sdk(Stream transport) { stream=transport; Negotiate(); }
        void Negotiate()
        {
            byte[] version=Request(0,40,BitConverter.GetBytes(3u));
            if(version.Length!=4 || BitConverter.ToUInt32(version,0)<3) throw new InvalidDataException("需要 OpenRGB 0.7 或更新版本。");
            Send(0,50,Encoding.UTF8.GetBytes("GPU White Light\0"));
        }
        byte[] Read(int n)
        { byte[] b=new byte[n]; int p=0; while(p<n) { int k=stream.Read(b,p,n-p); if(k==0) throw new EndOfStreamException("控制组件已断开。"); p+=k; } return b; }
        void Send(uint device,uint id,byte[] data)
        {
            if(invalidated) throw new InvalidOperationException("设备列表已变化，请重新检测。");
            byte[] header=Wire.Build(w=>{w.Write(Encoding.ASCII.GetBytes("ORGB"));w.Write(device);w.Write(id);w.Write((uint)data.Length);});
            stream.Write(header,0,header.Length); if(data.Length>0) stream.Write(data,0,data.Length);
        }
        byte[] Request(uint device,uint id,byte[] data)
        {
            Send(device,id,data);
            for(int i=0;i<100;i++)
            {
                byte[] h=Read(16);
                if(Encoding.ASCII.GetString(h,0,4)!="ORGB") throw new InvalidDataException("控制组件响应无效。");
                uint dev=BitConverter.ToUInt32(h,4), pid=BitConverter.ToUInt32(h,8), n=BitConverter.ToUInt32(h,12);
                if(n>8*1024*1024) throw new InvalidDataException("控制组件响应过大。");
                byte[] body=Read((int)n);
                if(pid==100) { invalidated=true; throw new InvalidOperationException("设备列表已变化，请重新检测。"); }
                if(pid==id && dev==device) return body;
            }
            throw new IOException("控制组件没有返回所需数据。");
        }
        public List<Device> Devices()
        {
            byte[] response=Request(0,0,new byte[0]);
            if(response.Length!=4) throw new InvalidDataException("控制器数量响应无效。");
            uint n=BitConverter.ToUInt32(response,0); if(n>512) throw new InvalidDataException("控制器数量异常。");
            List<Device> list=new List<Device>(); for(uint i=0;i<n;i++) list.Add(Get(i)); return list;
        }
        Device Get(uint id) { return Device.Parse(id,Request(id,1,BitConverter.GetBytes(3u))); }
        public void Apply(Device chosen,int brightness)
        {
            if(!chosen.IsGpu) throw new InvalidOperationException("只允许控制 GPU 类型设备。");
            Device d=Get(chosen.Id);
            if(!d.IsGpu || d.Identity!=chosen.Identity) throw new InvalidOperationException("显卡身份已变化，请重新检测。");
            int mode=d.WhiteMode(); if(mode<0) throw new InvalidOperationException("这张显卡未报告受支持的常亮模式。");
            if(d.LedCount==0 || d.Colors.Length!=d.LedCount) throw new InvalidDataException("显卡没有可控制的灯珠，或灯珠数据不完整。");
            uint color=Wire.White(brightness);
            Send(d.Id,1101,Wire.Build(w=>{w.Write(0u);w.Write(mode);d.Modes[mode].Write(w,color);} ).WithSize());
            Send(d.Id,1050,Wire.Build(w=>{w.Write((uint)(6+4*d.LedCount));w.Write((ushort)d.LedCount);for(int i=0;i<d.LedCount;i++)w.Write(color);}));
            // Newer servers may queue updates per controller. Poll internal state before closing.
            bool matched=false;
            for(int attempt=0;attempt<12;attempt++)
            {
                System.Threading.Thread.Sleep(100);
                Device confirmed=Get(d.Id);
                if(confirmed.Identity!=d.Identity) throw new IOException("设备身份发生变化，请重新检测。");
                if(confirmed.ActiveMode==mode && confirmed.Colors.Length==d.LedCount && confirmed.Colors.All(c=>(c&0xFFFFFF)==color)){matched=true;break;}
            }
            if(!matched)throw new IOException("控制组件未确认设定，请查看日志并重新检测。");
            System.Threading.Thread.Sleep(500); // Allow the backend hardware worker to flush; no optical guarantee.
        }
        public void Dispose() { if(client!=null) client.Close(); else if(stream!=null)stream.Dispose(); }
    }
    public static class PacketExtensions
    { public static byte[] WithSize(this byte[] bytes) { Buffer.BlockCopy(BitConverter.GetBytes((uint)bytes.Length),0,bytes,0,4); return bytes; } }
}
