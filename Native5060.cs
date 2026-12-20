// SPDX-License-Identifier: GPL-2.0-or-later
// C# adapter informed by OpenRGB's Gigabyte Blackwell controller and NVAPI transport.
// Source references and upstream authorship are retained in THIRD_PARTY.txt.
using System;
using System.IO;
using System.Linq;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Drawing;

namespace GpuWhiteLight
{
    public interface I5060Bus : IDisposable
    {
        uint DeviceId { get; }
        uint SubsystemId { get; }
        void RefreshIdentity();
        void Write(byte[] bytes);
        byte[] Read(int length);
    }
    public sealed class Native5060 : IDisposable
    {
        readonly I5060Bus bus; bool verified;
        public const uint ExactDevice=0x2D0510DE, ExactSubsystem=0x41A01458;
        public static bool Matches(uint device,uint subsystem) { return device==ExactDevice&&subsystem==ExactSubsystem; }
        public static bool MatchingSignature(byte[] bytes) { return bytes!=null&&bytes.SequenceEqual(new byte[]{1,1,1,0}); }
        public Native5060(I5060Bus bus) { this.bus=bus; }
        public static Native5060 Open()
        {
            I5060Bus bus=Nv5060Bus.Open();Native5060 controller=new Native5060(bus);
            try{controller.Probe();return controller;}catch{controller.Dispose();throw;}
        }
        void Identity()
        {bus.RefreshIdentity();if(!Matches(bus.DeviceId,bus.SubsystemId)){verified=false;throw new InvalidOperationException("专用通道仅匹配 10DE:2D05 / 1458:41A0，当前显卡不匹配。");}}
        public void Probe()
        {
            verified=false;Identity();
            // Query known Blackwell RGB controller version at port 1 / 7-bit address 0x75.
            // This is a protocol request, not a pure I2C read; no color or save command is sent here.
            byte[] query=new byte[64];query[0]=0x10;query[1]=1;bus.Write(query);
            byte[] reply=bus.Read(4);Util.Log("5060 controller version reply: "+(reply==null?"null":BitConverter.ToString(reply)));
            if(!MatchingSignature(reply))throw new InvalidOperationException("灯光控制器回复不符合本次支持的单区协议，已停止。请导出诊断日志；本版不会继续尝试其他地址。");
            verified=true;
        }
        public static byte[] WhitePacket(int percent)
        {return ColorPacket(Color.White,percent);}
        public static byte[] ColorPacket(Color color,int percent)
        {
            Color output=LightingColor.Dim(color,percent);
            byte[] bytes=new byte[64];bytes[0]=0x12;bytes[1]=1;bytes[2]=1;bytes[3]=3;bytes[4]=10;
            bytes[5]=output.R;bytes[6]=output.G;bytes[7]=output.B; // Existing verified Static path; side/logo zone 0.
            return bytes;
        }
        public void Apply(int percent)
        {Apply(Color.White,percent);}
        public void Apply(Color color,int percent)
        {
            if(!verified)throw new InvalidOperationException("请先完成专用灯光控制器校验。");
            Identity();byte[] bytes=ColorPacket(color,percent);bus.Write(bytes);
            Util.Log("5060 Static color command transmitted; color=#"+LightingColor.Hex(color)+"; brightness="+percent+"; output=#"+LightingColor.Hex(LightingColor.Dim(color,percent))+".");
        }
        public static byte[] StartupSavePacket()
        {
            // OpenRGB's Blackwell SaveConfig command. This stores the current RGB profile,
            // not GPU BIOS or controller firmware. Never sent by normal Apply or logon replay.
            byte[] bytes=new byte[64];bytes[0]=0x13;bytes[1]=1;return bytes;
        }
        public void StoreStartupColor(Color color,int percent)
        {
            Apply(color,percent); // Requires verified controller and exact GPU identity.
            System.Threading.Thread.Sleep(250);
            Identity(); // Do not save if the physical GPU changed after applying.
            bus.Write(StartupSavePacket());
            System.Threading.Thread.Sleep(750);
            Util.Log("5060 explicit startup-profile save command transmitted; output=#"+LightingColor.Hex(LightingColor.Dim(color,percent))+". Retention and pre-OS behavior require a power-cycle check; no persistence acknowledgement is available.");
        }
        public static Device Profile()
        {
            Device d=new Device{Id=0,Type=2,Name="技嘉 RTX 5060 雪鹰（专用试用通道）",Vendor="Gigabyte",Serial="",Location="NVAPI:10DE:2D05/1458:41A0/port1/75",LedCount=1,Colors=new uint[1]};
            d.Modes.Add(new Mode{Name="Static"});return d;
        }
        public void Dispose(){verified=false;bus.Dispose();}
    }
    public sealed class Nv5060Bus : I5060Bus
    {
        // Matches OpenRGB's NV_I2C_INFO_V3, native x64 alignment (size 64).
        [StructLayout(LayoutKind.Sequential,Pack=8)]
        public struct I2cInfo
        {
            public uint Version,DisplayMask;public byte IsDdc,Address;
            public IntPtr RegisterAddress;public uint RegisterSize;public IntPtr Data;
            public uint Size,Speed,SpeedKhz;public byte Port;public uint PortSet;
        }
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr QueryInterface(uint id);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Initialize();
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Enumerate([Out,MarshalAs(UnmanagedType.LPArray,SizeConst=64)]IntPtr[] handles,out int count);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int PciIds(IntPtr handle,out uint device,out uint subsystem,out uint revision,out uint extended);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int I2cTransfer(IntPtr handle,ref I2cInfo info,ref uint unknown);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern IntPtr LoadLibraryEx(string file,IntPtr reserved,uint flags);
        [DllImport("kernel32.dll",CharSet=CharSet.Ansi,SetLastError=true)] static extern IntPtr GetProcAddress(IntPtr module,string name);
        [DllImport("kernel32.dll")] static extern bool FreeLibrary(IntPtr module);
        IntPtr library,gpu;QueryInterface query;Initialize unload;PciIds pci;I2cTransfer read,write;
        public uint DeviceId {get;private set;}public uint SubsystemId{get;private set;}
        T Function<T>(uint id) where T:class
        {IntPtr function=query(id);if(function==IntPtr.Zero)throw new NotSupportedException("NVIDIA 驱动未提供所需接口 0x"+id.ToString("X8")+"。");return Marshal.GetDelegateForFunctionPointer(function,typeof(T)) as T;}
        static void Ok(int status,string operation){if(status!=0)throw new IOException(operation+"失败，NvAPI 状态码 "+status+"。请导出诊断日志。");}
        public static Nv5060Bus Open()
        {
            Nv5060Bus b=new Nv5060Bus();
            try
            {
                if(IntPtr.Size!=8||Marshal.SizeOf(typeof(I2cInfo))!=64)throw new NotSupportedException("专用通道需要 Windows x64。");
                b.library=LoadLibraryEx(Path.Combine(Environment.SystemDirectory,"nvapi64.dll"),IntPtr.Zero,0x800);
                if(b.library==IntPtr.Zero)throw new Win32Exception(Marshal.GetLastWin32Error(),"无法加载系统 NVIDIA NvAPI 驱动接口。");
                IntPtr q=GetProcAddress(b.library,"nvapi_QueryInterface");if(q==IntPtr.Zero)throw new NotSupportedException("缺少 NVIDIA NvAPI 查询接口。");
                b.query=(QueryInterface)Marshal.GetDelegateForFunctionPointer(q,typeof(QueryInterface));
                Ok(b.Function<Initialize>(0x0150E828)(),"初始化 NVIDIA 接口");b.unload=b.Function<Initialize>(0xD22BDD7E);
                b.pci=b.Function<PciIds>(0x2DDFB66E);
                IntPtr[] handles=new IntPtr[64];int count;Ok(b.Function<Enumerate>(0xE5AC921F)(handles,out count),"枚举 NVIDIA 显卡");
                if(count<0||count>64)throw new InvalidDataException("NVIDIA 显卡数量异常。");
                List<IntPtr> matches=new List<IntPtr>();
                for(int i=0;i<count;i++)
                {
                    uint dev,sub,rev,ext;int status=b.pci(handles[i],out dev,out sub,out rev,out ext);
                    if(status!=0)continue;Util.Log("NVAPI GPU "+i+" device="+dev.ToString("X8")+" subsystem="+sub.ToString("X8"));
                    if(Native5060.Matches(dev,sub))matches.Add(handles[i]);
                }
                if(matches.Count!=1)throw new InvalidOperationException(matches.Count==0?"未找到日志对应的 RTX 5060 雪鹰（10DE:2D05 / 1458:41A0）。":"找到多张相同 ID 的显卡，本版不自动选择，请导出诊断日志。");
                b.gpu=matches[0];b.RefreshIdentity();
                b.read=b.Function<I2cTransfer>(0x4D7B0709);b.write=b.Function<I2cTransfer>(0x283AC65A);return b;
            }
            catch{b.Dispose();throw;}
        }
        public void RefreshIdentity()
        {
            if(library==IntPtr.Zero||gpu==IntPtr.Zero)throw new ObjectDisposedException("Nv5060Bus");
            uint dev,sub,rev,ext;Ok(pci(gpu,out dev,out sub,out rev,out ext),"核对 NVIDIA 显卡身份");DeviceId=dev;SubsystemId=sub;
        }
        byte[] Transfer(byte[] input,int length,bool writing)
        {
            if(length<1||length>64)throw new ArgumentOutOfRangeException("length");RefreshIdentity();
            if(!Native5060.Matches(DeviceId,SubsystemId))throw new InvalidOperationException("显卡身份已改变，已停止操作。");
            byte[] buffer=new byte[64];if(input!=null)Array.Copy(input,buffer,input.Length);
            GCHandle pinned=GCHandle.Alloc(buffer,GCHandleType.Pinned);
            try
            {
                I2cInfo info=new I2cInfo{Version=0x30040,IsDdc=0,Address=0xEA,RegisterAddress=IntPtr.Zero,RegisterSize=0,Data=pinned.AddrOfPinnedObject(),Size=(uint)length,Speed=0xFFFF,SpeedKhz=0,Port=1,PortSet=1};
                uint unknown=0;Ok((writing?write:read)(gpu,ref info,ref unknown),writing?"发送显卡灯光协议数据":"读取显卡灯光协议回复");
                if(!writing&&info.Size!=length)throw new InvalidDataException("灯光控制器回复长度不符合预期。");return buffer.Take(length).ToArray();
            }
            finally{pinned.Free();}
        }
        public void Write(byte[] bytes){if(bytes==null||bytes.Length!=64)throw new ArgumentException("只允许固定长度的已知灯光协议包。");Transfer(bytes,bytes.Length,true);}
        public byte[] Read(int length){return Transfer(null,length,false);}
        public void Dispose()
        {
            gpu=IntPtr.Zero;
            if(library!=IntPtr.Zero){try{if(unload!=null)unload();}catch{}FreeLibrary(library);library=IntPtr.Zero;}
        }
    }
}
