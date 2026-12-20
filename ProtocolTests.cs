using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Drawing;
using System.Web.Script.Serialization;
using GpuWhiteLight;

public sealed class ScriptedStream : Stream
{
    MemoryStream incoming;public MemoryStream Outgoing=new MemoryStream();
    public ScriptedStream(params byte[][] responses){incoming=new MemoryStream(responses.SelectMany(b=>b).ToArray());}
    public override int Read(byte[] b,int o,int n){return incoming.Read(b,o,Math.Min(n,3));} // Fragment every packet.
    public override void Write(byte[] b,int o,int n){Outgoing.Write(b,o,n);}
    public override bool CanRead{get{return true;}}public override bool CanWrite{get{return true;}}public override bool CanSeek{get{return false;}}
    public override long Length{get{throw new NotSupportedException();}}public override long Position{get{throw new NotSupportedException();}set{throw new NotSupportedException();}}
    public override void Flush(){}public override long Seek(long o,SeekOrigin s){throw new NotSupportedException();}public override void SetLength(long n){throw new NotSupportedException();}
}
public class ProtocolTests
{
    sealed class Fake5060Bus : I5060Bus
    {
        public uint DeviceId{get;set;}public uint SubsystemId{get;set;}
        public byte[] Reply=new byte[]{1,1,1,0};public List<byte[]> Writes=new List<byte[]>();public int FailOpcode=-1;public Action<byte[]> AfterWrite;
        public Fake5060Bus(){DeviceId=Native5060.ExactDevice;SubsystemId=Native5060.ExactSubsystem;}
        public void RefreshIdentity(){}public void Write(byte[] bytes){if(bytes[0]==FailOpcode)throw new IOException("Simulated transport failure");Writes.Add((byte[])bytes.Clone());if(AfterWrite!=null)AfterWrite(bytes);}
        public byte[] Read(int n){return Reply;}public void Dispose(){}
    }
    static int assertions;
    static void Check(bool b,string message){if(!b)throw new Exception(message);assertions++;}
    static void Reject(Action a,string message){bool rejected=false;try{a();}catch{rejected=true;}Check(rejected,message);}
    static byte[] Frame(uint device,uint id,byte[] b){return Wire.Build(w=>{w.Write(Encoding.ASCII.GetBytes("ORGB"));w.Write(device);w.Write(id);w.Write((uint)b.Length);w.Write(b);});}
    static byte[] Handshake(){return Frame(0,40,BitConverter.GetBytes(6u));}
    // Fixture layout follows the published protocol table rather than the client serializer.
    static byte[] DeviceData(uint type,string name,uint color=0x0000FF,string mode="Static")
    {
        byte[] b=Wire.Build(w=>{
            w.Write(0u);w.Write(type);Wire.String(w,name);Wire.String(w,"TestVendor");Wire.String(w,"fixture");Wire.String(w,"1");Wire.String(w,"serial");Wire.String(w,"GPU:0");
            w.Write((ushort)1);w.Write(0);Wire.String(w,mode);w.Write(7u);w.Write(0x50u); // brightness + mode-specific color
            w.Write(0u);w.Write(100u);w.Write(0u);w.Write(255u);w.Write(1u);w.Write(1u);w.Write(100u);w.Write(0u);w.Write(0u);w.Write(3u);
            w.Write((ushort)1);w.Write(color);
            w.Write((ushort)1);Wire.String(w,"LED Zone");w.Write(1u);w.Write(2u);w.Write(2u);w.Write(2u);w.Write((ushort)0);
            w.Write((ushort)2);Wire.String(w,"LED0");w.Write(0u);Wire.String(w,"LED1");w.Write(1u);
            w.Write((ushort)2);w.Write(color);w.Write(color);
        });return b.WithSize();
    }
    class Packet{public uint Device,Id;public byte[] Data;}
    static List<Packet> Sent(ScriptedStream s)
    {List<Packet> list=new List<Packet>();using(BinaryReader r=new BinaryReader(new MemoryStream(s.Outgoing.ToArray())))while(r.BaseStream.Position<r.BaseStream.Length){Check(Encoding.ASCII.GetString(r.ReadBytes(4))=="ORGB","bad outgoing magic");Packet p=new Packet{Device=r.ReadUInt32(),Id=r.ReadUInt32()};p.Data=r.ReadBytes((int)r.ReadUInt32());list.Add(p);}return list;}
    [STAThread] public static int Main()
    {
        try
        {
            Check(Wire.White(100)==0xFFFFFF,"white must be FFFFFF");Check(Wire.White(0)==0,"off must be 0");Check(Wire.White(50)==0x808080,"50% must have equal RGB");Reject(()=>Wire.White(101),"brightness upper bound");
            Device gpu=Device.Parse(1,DeviceData(2,"测试显卡 RTX"));Check(gpu.IsGpu&&gpu.LedCount==2&&gpu.Name=="测试显卡 RTX","GPU fixture parse");
            Check(!Device.Parse(0,DeviceData(0,"ASUS Mainboard")).IsGpu,"motherboard must not be GPU");Check(!Device.Parse(2,DeviceData(1,"RGB RAM")).IsGpu,"RAM must not be GPU");
            Check(Device.Parse(1,DeviceData(2,"GPU",0,"Direct")).WhiteMode()==0,"direct fallback");Check(Device.Parse(1,DeviceData(2,"GPU",0,"Rainbow")).WhiteMode()<0,"never assume unknown mode is static");
            Reject(()=>Device.Parse(1,DeviceData(2,"GPU").Take(15).ToArray()),"truncated data must fail");
            ScriptedStream flow=new ScriptedStream(Handshake(),Frame(0,0,BitConverter.GetBytes(3u)),Frame(0,1,DeviceData(0,"Mainboard")),Frame(1,1,DeviceData(2,"测试显卡 RTX")),Frame(2,1,DeviceData(1,"RAM")),Frame(1,1,DeviceData(2,"测试显卡 RTX")),Frame(1,1,DeviceData(2,"测试显卡 RTX",0xFFFFFF)));
            using(Sdk sdk=new Sdk(flow))
            {
                List<Device> list=sdk.Devices();Check(list.Count==3&&list.Count(d=>d.IsGpu)==1,"mixed list filter");
                Reject(()=>sdk.Apply(list[0],100),"must reject motherboard before sending");sdk.Apply(list[1],100);
            }
            List<Packet> packets=Sent(flow);Packet[] writes=packets.Where(p=>p.Id>=1000).ToArray();
            Check(writes.Length==2&&writes.All(p=>p.Device==1),"only chosen GPU can receive writes");
            Check(writes[0].Id==1101&&writes[1].Id==1050,"mode must precede colors");
            using(BinaryReader r=new BinaryReader(new MemoryStream(writes[0].Data)))
            {
                Check(r.ReadUInt32()==writes[0].Data.Length,"mode packet length");Check(r.ReadInt32()==0,"mode index");Mode m=Mode.Read(r);
                Check(m.Brightness==255,"restore max hardware brightness before RGB scaling");Check(m.ColorMode==2&&m.Colors.All(c=>c==0xFFFFFF),"mode-specific RGB must also be white");
            }
            using(BinaryReader r=new BinaryReader(new MemoryStream(writes[1].Data)))
            {Check(r.ReadUInt32()==writes[1].Data.Length&&r.ReadUInt16()==2,"LED packet length/count");Check(r.ReadUInt32()==0xFFFFFF&&r.ReadUInt32()==0xFFFFFF,"every GPU LED must be white");}
            ScriptedStream stale=new ScriptedStream(Handshake(),Frame(1,1,DeviceData(0,"Mainboard")));
            using(Sdk sdk=new Sdk(stale))Reject(()=>sdk.Apply(gpu,100),"reordered index must fail");Check(!Sent(stale).Any(p=>p.Id>=1000),"no writes on identity mismatch");
            ScriptedStream changed=new ScriptedStream(Handshake(),Frame(0,100,new byte[0]));
            using(Sdk sdk=new Sdk(changed))Reject(()=>sdk.Devices(),"hotplug notification must invalidate session");
            ScriptedStream off=new ScriptedStream(Handshake(),Frame(1,1,DeviceData(2,"测试显卡 RTX")),Frame(1,1,DeviceData(2,"测试显卡 RTX",0)));
            using(Sdk sdk=new Sdk(off))sdk.Apply(gpu,0);Check(Sent(off).Single(p=>p.Id==1050).Data.Skip(6).All(b=>b==0),"off writes zero to all channels");
            string root=Path.GetFullPath("work\\zip-test");Check(Util.SafeZipTarget(root,"bin/OpenRGB.exe").StartsWith(root),"valid zip path");
            Reject(()=>Util.SafeZipTarget(root,"../escape.exe"),"zip traversal");Reject(()=>Util.SafeZipTarget(root,"C:/escape.exe"),"absolute zip path");Reject(()=>Util.SafeZipTarget(root,"bin/a:stream"),"NTFS stream path");
            XmlDocument doc=new XmlDocument();doc.LoadXml(Util.TaskXml(@"C:\Apps\GPU & White\GPUWhiteLight.exe","S-1-5-21-test"));
            XmlNamespaceManager ns=new XmlNamespaceManager(doc.NameTable);ns.AddNamespace("t","http://schemas.microsoft.com/windows/2004/02/mit/task");
            Check(doc.SelectSingleNode("//t:Exec/t:Command",ns).InnerText==@"C:\Apps\GPU & White\GPUWhiteLight.exe","startup XML path escaping");Check(doc.SelectSingleNode("//t:Exec/t:Arguments",ns).InnerText=="--apply","startup only applies saved GPU");
            HardwareReport target=new HardwareReport();target.Gpus.Add("NVIDIA GeForce RTX 5060 | PCI\\VEN_10DE&DEV_2D05&SUBSYS_TEST1458");
            Check(target.FailureMessage(true).Contains("Windows 能看到 RTX 5060"),"target GPU seen by Windows but missing RGB controller must be distinguished");
            Check(target.FailureMessage(false).Contains("本次未使用管理员权限"),"non-elevated diagnosis must be explicit");
            HardwareReport other=new HardwareReport();other.Gpus.Add("NVIDIA GeForce RTX 4070 Laptop GPU");
            Check(other.FailureMessage(true).Contains("那台电脑"),"wrong computer must not be diagnosed as 5060 hardware failure");
            Check(new HardwareReport().FailureMessage(true).Contains("尚未读到"),"missing Windows data is not proof GPU is absent");
            Check(Marshal.SizeOf(typeof(Nv5060Bus.I2cInfo))==64,"native NVAPI v3 structure must be 64 bytes on x64");
            Check(Marshal.OffsetOf(typeof(Nv5060Bus.I2cInfo),"RegisterAddress").ToInt32()==16&&Marshal.OffsetOf(typeof(Nv5060Bus.I2cInfo),"Data").ToInt32()==32,"native pointer alignment");
            Check(Marshal.OffsetOf(typeof(Nv5060Bus.I2cInfo),"PortSet").ToInt32()==56,"native port field alignment");
            Check(!Native5060.Matches(0x2D0410DE,Native5060.ExactSubsystem),"reject 5060 Ti device id");
            Check(!Native5060.Matches(Native5060.ExactDevice,0x41921458),"reject another card subsystem id");
            Fake5060Bus nativeBus=new Fake5060Bus();using(Native5060 c=new Native5060(nativeBus))
            {
                Reject(()=>c.Apply(100),"no color write before controller validation");Check(nativeBus.Writes.Count==0,"unvalidated controller must produce no traffic");
                c.Probe();Check(nativeBus.Writes.Count==1&&nativeBus.Writes[0][0]==0x10&&nativeBus.Writes[0][1]==1,"probe must be the documented version query only");
                c.Apply(100);byte[] command=nativeBus.Writes.Last();
                Check(command.Length==64&&command[0]==0x12&&command[1]==1&&command[2]==1,"volatile Static packet header");
                Check(command[3]==3&&command[4]==10,"documented normal speed and brightness range");
                Check(command.Skip(5).Take(3).All(b=>b==255),"native RGB must be ordinary white");
                Check(command.Skip(8).All(b=>b==0),"only side/logo zone 0, no additional color payload");
                c.Apply(0);Check(nativeBus.Writes.Last().Skip(5).Take(3).All(b=>b==0),"native black command");
                nativeBus.SubsystemId=0x41921458;int before=nativeBus.Writes.Count;Reject(()=>c.Apply(100),"identity change must stop color writes");Check(nativeBus.Writes.Count==before,"no native traffic after identity changed");
            }
            Fake5060Bus invalidSignature=new Fake5060Bus{Reply=new byte[]{1,1,1,0x10}};
            using(Native5060 c=new Native5060(invalidSignature)){Reject(()=>c.Probe(),"reject non-single-zone reply");Reject(()=>c.Apply(100),"bad reply must keep writes locked");}
            Check(invalidSignature.Writes.Count==1&&invalidSignature.Writes.All(x=>x[0]==0x10),"bad signature only permits the version query");
            Fake5060Bus wrongGpu=new Fake5060Bus{DeviceId=0x282010DE};using(Native5060 c=new Native5060(wrongGpu))Reject(()=>c.Probe(),"nonmatching GPU must not be probed");Check(wrongGpu.Writes.Count==0,"never access RGB bus of another GPU");
            Check(nativeBus.Writes.All(x=>x[0]!=0x13),"never issue nonvolatile SaveConfig command");
            Check(Native5060.WhitePacket(50).Skip(5).Take(3).All(b=>b==128),"native dimming retains equal RGB");
            Color parsedColor;
            Check(LightingColor.TryHex(" #12aBcD ",out parsedColor)&&LightingColor.Hex(parsedColor)=="12ABCD","hex parsing and normalization");
            Check(!LightingColor.TryHex("#GG1122",out parsedColor)&&!LightingColor.TryHex("FFFFFFFF",out parsedColor),"invalid and alpha colors rejected");
            Check(LightingColor.Temperature(6500).ToArgb()==Color.White.ToArgb(),"neutral temperature preserves the already verified pure white");
            Color warm=LightingColor.Temperature(2700),cool=LightingColor.Temperature(9000);
            Check(warm.R>warm.G&&warm.G>warm.B,"warm white has progressively lower green and blue");
            Check(cool.B>cool.G&&cool.G>=cool.R,"cool white is blue biased");
            Reject(()=>LightingColor.Temperature(1999),"temperature lower limit");Reject(()=>LightingColor.Temperature(10001),"temperature upper limit");
            Check(LightingColor.Dim(Color.FromArgb(18,102,238),50).ToArgb()==Color.FromArgb(9,51,119).ToArgb(),"independent channel brightness scaling");
            Check(LightingColor.Dim(Color.Magenta,0).ToArgb()==Color.Black.ToArgb(),"colored lights turn fully off");
            Check(LightingColor.Dim(Color.FromArgb(18,102,238),100).ToArgb()==Color.FromArgb(18,102,238).ToArgb(),"100% color is unchanged");
            Settings legacy=new JavaScriptSerializer().Deserialize<Settings>("{\"Brightness\":42,\"Backend\":\"native-5060\"}");legacy.Validate();
            Check(legacy.ColorMode=="temperature"&&legacy.TemperatureK==6500&&legacy.SelectedColor().ToArgb()==Color.White.ToArgb()&&legacy.Brightness==42,"old settings migrate to the same white and brightness");
            Settings custom=new Settings{Backend="native-5060",GpuIdentity=Native5060.Profile().Identity,ColorMode="color",ColorHex="#1266ee",Brightness=50};custom.Validate();
            Settings restored=new JavaScriptSerializer().Deserialize<Settings>(new JavaScriptSerializer().Serialize(custom));restored.Validate();
            Check(restored.ColorMode=="color"&&restored.ColorHex=="1266EE"&&restored.Brightness==50,"custom color survives save/load for startup");
            Fake5060Bus coloredBus=new Fake5060Bus();using(Native5060 c=new Native5060(coloredBus)){c.Probe();c.Apply(restored.SelectedColor(),restored.Brightness);}
            byte[] rgbCommand=coloredBus.Writes.Last();Check(rgbCommand[5]==9&&rgbCommand[6]==51&&rgbCommand[7]==119,"reloaded startup color reaches RGB wire bytes in correct order");
            Check(rgbCommand[0]==0x12&&rgbCommand[2]==1&&rgbCommand.Skip(8).All(b=>b==0),"custom colors retain the verified static single-zone packet");
            byte[] redCommand=Native5060.ColorPacket(Color.Red,100),blueCommand=Native5060.ColorPacket(Color.Blue,100);
            Check(redCommand[5]==255&&redCommand[6]==0&&redCommand[7]==0&&blueCommand[5]==0&&blueCommand[6]==0&&blueCommand[7]==255,"red and blue channels are not swapped");
            Settings warmSetting=new Settings{ColorMode="temperature",TemperatureK=2700,Brightness=60};
            Settings warmRestored=new JavaScriptSerializer().Deserialize<Settings>(new JavaScriptSerializer().Serialize(warmSetting));warmRestored.Validate();
            Check(warmRestored.TemperatureK==2700&&warmRestored.SelectedColor().ToArgb()==warm.ToArgb(),"temperature mode survives save/load");
            Reject(()=>new Settings{ColorMode="invalid"}.Validate(),"invalid saved color mode rejected");Reject(()=>new Settings{ColorHex="wrong"}.Validate(),"invalid saved color rejected");
            Fake5060Bus startupBus=new Fake5060Bus();using(Native5060 c=new Native5060(startupBus))
            {
                Reject(()=>c.StoreStartupColor(Color.White,100),"startup save requires controller verification");Check(startupBus.Writes.Count==0,"no startup traffic before probe");
                c.Probe();c.StoreStartupColor(Color.FromArgb(18,102,238),50);
            }
            Check(startupBus.Writes.Count==3&&startupBus.Writes[0][0]==0x10&&startupBus.Writes[1][0]==0x12&&startupBus.Writes[2][0]==0x13,"explicit startup save applies color before saving");
            Check(startupBus.Writes[1][5]==9&&startupBus.Writes[1][6]==51&&startupBus.Writes[1][7]==119,"startup save uses the selected dimmed color");
            Check(startupBus.Writes[2].Length==64&&startupBus.Writes[2][1]==1&&startupBus.Writes[2].Skip(2).All(b=>b==0),"startup packet matches the upstream fixed SaveConfig command");
            Check(startupBus.Writes.Count(x=>x[0]==0x13)==1,"one save command per explicit action");
            Fake5060Bus applyFailure=new Fake5060Bus{FailOpcode=0x12};using(Native5060 c=new Native5060(applyFailure)){c.Probe();Reject(()=>c.StoreStartupColor(Color.White,100),"do not save after a failed color write");}
            Check(!applyFailure.Writes.Any(x=>x[0]==0x13),"failed apply must not store an older controller profile");
            Fake5060Bus swappedDuringSave=new Fake5060Bus();swappedDuringSave.AfterWrite=x=>{if(x[0]==0x12)swappedDuringSave.SubsystemId=0;};
            using(Native5060 c=new Native5060(swappedDuringSave)){c.Probe();Reject(()=>c.StoreStartupColor(Color.White,100),"recheck identity between apply and persistent save");}
            Check(!swappedDuringSave.Writes.Any(x=>x[0]==0x13),"identity change must block persistent save");
            Fake5060Bus saveFailure=new Fake5060Bus{FailOpcode=0x13};using(Native5060 c=new Native5060(saveFailure)){c.Probe();Reject(()=>c.StoreStartupColor(Color.White,100),"a rejected save command must report failure");}
            if(Environment.GetCommandLineArgs().Contains("--render"))
            {
                Application.EnableVisualStyles();using(MainForm form=new MainForm(new Settings()))
                {
                    form.ClientSize=new Size(800,815);form.Show();Application.DoEvents();
                    using(Bitmap bitmap=new Bitmap(form.Width,form.Height)){form.DrawToBitmap(bitmap,new Rectangle(0,0,form.Width,form.Height));bitmap.Save("work\\GPUWhiteLight_preview.png");}
                    form.PreviewForTest("color",6500,"#0000FF",50);Check(form.PreviewColor.ToArgb()==Color.FromArgb(0,0,128).ToArgb(),"UI preview matches colored wire output at selected brightness");
                    using(Bitmap bitmap=new Bitmap(form.Width,form.Height)){form.DrawToBitmap(bitmap,new Rectangle(0,0,form.Width,form.Height));bitmap.Save("work\\GPUWhiteLight_color_preview.png");}
                    form.PreviewForTest("temperature",2700,"#0000FF",100);Check(form.PreviewColor.ToArgb()==warm.ToArgb(),"switching back to temperature restores warm white");
                    using(Bitmap bitmap=new Bitmap(form.Width,form.Height)){form.DrawToBitmap(bitmap,new Rectangle(0,0,form.Width,form.Height));bitmap.Save("work\\GPUWhiteLight_warm_preview.png");}
                    form.Close();
                }
            }
            Console.WriteLine("PASS: "+assertions+" assertions; simulated SDK only; no real hardware access.");return 0;
        }catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
}
