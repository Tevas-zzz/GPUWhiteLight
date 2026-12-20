using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Linq;
using System.Drawing;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Principal;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Web.Script.Serialization;
using System.Xml;
using Microsoft.Win32;

namespace GpuWhiteLight
{
    public sealed class HardwareReport
    {
        public readonly List<string> Gpus=new List<string>();
        public readonly List<string> Errors=new List<string>();
        public bool PawnIOInstalled;
        public static HardwareReport Capture()
        {
            HardwareReport report=new HardwareReport();
            try
            {
                using(RegistryKey pci=Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\PCI"))
                if(pci!=null)foreach(string device in pci.GetSubKeyNames())
                {
                    if(!device.StartsWith("VEN_10DE",StringComparison.OrdinalIgnoreCase) && !device.StartsWith("VEN_1002",StringComparison.OrdinalIgnoreCase) && !device.StartsWith("VEN_8086",StringComparison.OrdinalIgnoreCase))continue;
                    using(RegistryKey parent=pci.OpenSubKey(device))
                    if(parent!=null)foreach(string instance in parent.GetSubKeyNames())
                    using(RegistryKey key=parent.OpenSubKey(instance))
                    {
                        if(key==null || !string.Equals(key.GetValue("ClassGUID") as string,"{4d36e968-e325-11ce-bfc1-08002be10318}",StringComparison.OrdinalIgnoreCase))continue;
                        string name=key.GetValue("FriendlyName") as string;
                        if(string.IsNullOrEmpty(name))name=key.GetValue("DeviceDesc") as string ?? "Unknown display adapter";
                        int semi=name.LastIndexOf(';');if(semi>=0)name=name.Substring(semi+1);
                        string[] ids=key.GetValue("HardwareID") as string[];
                        string summary="Display adapter: "+name+Environment.NewLine+"Hardware ID: "+(ids==null||ids.Length==0?device:ids[0]);
                        string driver=key.GetValue("Driver") as string;
                        if(!string.IsNullOrEmpty(driver))using(RegistryKey driverKey=Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\"+driver))
                            if(driverKey!=null)summary+=Environment.NewLine+"Driver version: "+driverKey.GetValue("DriverVersion","");
                        report.Gpus.Add(summary);
                    }
                }
                using(RegistryKey pawn=Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\PawnIO"))report.PawnIOInstalled=pawn!=null;
            }
            catch(Exception e){report.Errors.Add(e.GetType().Name+": "+e.Message);}
            return report;
        }
        public string FailureMessage(bool admin)
        {
            string detail;
            if(Gpus.Count==0)detail="尚未读到 Windows 显卡硬件信息，请导出诊断日志。";
            else if(Gpus.Any(g=>g.IndexOf("5060",StringComparison.OrdinalIgnoreCase)>=0))
                detail="Windows 能看到 RTX 5060，但 OpenRGB 未返回显卡灯光控制器。\r\n当前查到的技嘉检测代码未登记 RTX 5060 雪鹰（非 Ti），仍需确认底层支持。";
            else detail="Windows 当前报告的显卡中未看到 RTX 5060。请确认工具运行在装有 5060 雪鹰的那台电脑上。";
            if(!admin)detail+="\r\n本次未使用管理员权限；可先以管理员身份重新检测一次。";
            return detail+"\r\n点击“导出诊断日志”可保存硬件 ID、权限状态及组件日志。";
        }
        public string Text()
        {
            StringBuilder b=new StringBuilder("Windows display hardware (read-only registry query):\r\n");
            foreach(string gpu in Gpus)b.AppendLine(gpu);
            if(Gpus.Count==0)b.AppendLine("No display adapter information returned.");
            b.AppendLine("PawnIO service registration present: "+PawnIOInstalled+" (does not prove the driver is loaded or required by this GPU)");
            foreach(string error in Errors)b.AppendLine("Hardware query error: "+error);
            return b.ToString();
        }
    }
    public sealed class Settings
    {
        public string Engine="";
        public string Backend="openrgb";
        public string GpuIdentity="";
        public int Brightness=100;
        public string ColorMode="temperature";
        public int TemperatureK=6500;
        public string ColorHex="FFFFFF";
        public Color SelectedColor(){return LightingColor.Resolve(ColorMode,TemperatureK,ColorHex);}
        public void Validate()
        {
            if(Brightness<1||Brightness>100)throw new InvalidDataException("保存的亮度应为 1–100%。");
            if(TemperatureK<LightingColor.MinKelvin||TemperatureK>LightingColor.MaxKelvin)throw new InvalidDataException("保存的色温应为 2000K–10000K。");
            Color parsed;if(!LightingColor.TryHex(ColorHex,out parsed))throw new InvalidDataException("保存的颜色格式无效。");
            SelectedColor();ColorHex=LightingColor.Hex(parsed);
        }
        public static readonly string Root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"GPUWhiteLight");
        public static string FileName {get{return Path.Combine(Root,"settings.json");}}
        public static Settings Load()
        { if(!File.Exists(FileName)) return new Settings(); Settings s=new JavaScriptSerializer().Deserialize<Settings>(File.ReadAllText(FileName));
          if(s==null)throw new InvalidDataException("设置文件无效："+FileName);s.Validate();return s; }
        public void Save() { Validate();Directory.CreateDirectory(Root); string temp=FileName+".tmp"; File.WriteAllText(temp,new JavaScriptSerializer().Serialize(this),Encoding.UTF8); if(File.Exists(FileName)) File.Replace(temp,FileName,null); else File.Move(temp,FileName); }
    }
    public static class Util
    {
        public const string Release="https://codeberg.org/OpenRGB/OpenRGB/releases/download/release_1.1/OpenRGB_1.1_Windows_64_8e16de2.zip";
        public static bool Admin { get { return new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator); } }
        public static string Quote(string s)
        { StringBuilder b=new StringBuilder("\"");int slashes=0;foreach(char c in s){if(c=='\\'){slashes++;continue;}if(c=='\"'){b.Append('\\',slashes*2+1);b.Append(c);}else{b.Append('\\',slashes);b.Append(c);}slashes=0;}b.Append('\\',slashes*2);return b.Append('"').ToString(); }
        public static void Log(string text)
        { try {Directory.CreateDirectory(Settings.Root);string f=Path.Combine(Settings.Root,"activity.log");if(File.Exists(f)&&new FileInfo(f).Length>1024*1024)File.Move(f,f+"."+DateTime.UtcNow.Ticks);File.AppendAllText(f,DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss ")+text+Environment.NewLine,Encoding.UTF8);}catch{} }
        public static void Open(string target) { Process.Start(new ProcessStartInfo(target){UseShellExecute=true}); }
        public static void OpenElevated() { Process.Start(new ProcessStartInfo(Application.ExecutablePath,"--wait-instance"){UseShellExecute=true,Verb="runas",WorkingDirectory=AppDomain.CurrentDomain.BaseDirectory}); }
        public static void CheckConflicts(bool nativeGpuOnly=false)
        {
            string[] names={"OpenRGB","LightingService","SignalRgb","SignalRGB","iCUE","RGBFusion","MysticLight","PrecisionX_x64","GCC"};
            List<string> found=new List<string>();
            foreach(string name in names) {if(nativeGpuOnly&&name=="LightingService")continue;foreach(Process p in Process.GetProcessesByName(name)) {using(p) found.Add(name);}}
            if(found.Count>0) throw new InvalidOperationException("请先退出这些灯光程序或服务，再检测："+string.Join("、",found.Distinct())+"。\r\n例如 LightingService 是华硕 Aura 灯光服务，可在 Windows“服务”中暂时停止；工具不会自动修改它。");
        }
        public static string SafeZipTarget(string root,string entry)
        {
            string fullRoot=Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;
            string dest=Path.GetFullPath(Path.Combine(fullRoot,entry.Replace('/',Path.DirectorySeparatorChar)));
            if(!dest.StartsWith(fullRoot,StringComparison.OrdinalIgnoreCase) || entry.IndexOf(':')>=0 || Path.IsPathRooted(entry)) throw new InvalidDataException("组件压缩包包含非法路径。");
            return dest;
        }
        public static string InstallZip(string zip,string staging)
        {
            Directory.CreateDirectory(staging);
            using(ZipArchive archive=ZipFile.OpenRead(zip))
            {
                long size=0;foreach(ZipArchiveEntry entry in archive.Entries)
                {
                    size=checked(size+entry.Length);if(size>600L*1024*1024)throw new InvalidDataException("组件解压大小异常。");
                    string dest=SafeZipTarget(staging,entry.FullName);
                    if(entry.FullName.EndsWith("/")||entry.FullName.EndsWith("\\"))Directory.CreateDirectory(dest);
                    else{Directory.CreateDirectory(Path.GetDirectoryName(dest));entry.ExtractToFile(dest,false);}
                }
            }
            string[] engines=Directory.GetFiles(staging,"OpenRGB.exe",SearchOption.AllDirectories);
            if(engines.Length!=1)throw new InvalidDataException("压缩包中没有唯一的 OpenRGB.exe。");return engines[0];
        }
        public static string TaskName {get{return "GPUWhiteLight-"+WindowsIdentity.GetCurrent().User.Value;}}
        public static string TaskXml(string exe,string sid)
        {
            StringBuilder b=new StringBuilder();using(XmlWriter w=XmlWriter.Create(b,new XmlWriterSettings{Indent=true,OmitXmlDeclaration=true}))
            {
                const string ns="http://schemas.microsoft.com/windows/2004/02/mit/task";
                w.WriteStartElement("Task",ns);w.WriteAttributeString("version","1.2");
                w.WriteStartElement("Triggers");w.WriteStartElement("LogonTrigger");w.WriteElementString("Enabled","true");w.WriteElementString("UserId",sid);w.WriteElementString("Delay","PT25S");w.WriteEndElement();w.WriteEndElement();
                w.WriteStartElement("Principals");w.WriteStartElement("Principal");w.WriteAttributeString("id","User");w.WriteElementString("UserId",sid);w.WriteElementString("LogonType","InteractiveToken");w.WriteElementString("RunLevel","HighestAvailable");w.WriteEndElement();w.WriteEndElement();
                w.WriteStartElement("Settings");w.WriteElementString("MultipleInstancesPolicy","IgnoreNew");w.WriteElementString("DisallowStartIfOnBatteries","false");w.WriteElementString("StopIfGoingOnBatteries","false");w.WriteElementString("ExecutionTimeLimit","PT3M");w.WriteEndElement();
                w.WriteStartElement("Actions");w.WriteAttributeString("Context","User");w.WriteStartElement("Exec");w.WriteElementString("Command",exe);w.WriteElementString("Arguments","--apply");w.WriteElementString("WorkingDirectory",Path.GetDirectoryName(exe));w.WriteEndElement();w.WriteEndElement();w.WriteEndElement();
            }return b.ToString();
        }
        public static void Startup(bool enabled)
        {
            if(!Admin)throw new InvalidOperationException("请先点击“以管理员身份重启”，再设置开机应用。");
            string xml=Path.Combine(Settings.Root,"startup-task.xml");Directory.CreateDirectory(Settings.Root);
            if(enabled)File.WriteAllText(xml,TaskXml(Application.ExecutablePath,WindowsIdentity.GetCurrent().User.Value),Encoding.Unicode);
            ProcessStartInfo psi=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"schtasks.exe"),enabled?"/Create /TN "+Quote(TaskName)+" /XML "+Quote(xml)+" /F":"/Delete /TN "+Quote(TaskName)+" /F");
            psi.UseShellExecute=false;psi.CreateNoWindow=true;psi.RedirectStandardOutput=true;psi.RedirectStandardError=true;
            using(Process p=Process.Start(psi)){Task<string> output=p.StandardOutput.ReadToEndAsync(),error=p.StandardError.ReadToEndAsync();if(!p.WaitForExit(10000)){p.Kill();throw new TimeoutException("计划任务操作超时。");}Task.WaitAll(output,error);if(p.ExitCode!=0)throw new IOException(output.Result+error.Result);}
        }
    }
    public sealed class Engine : IDisposable
    {
        Process process; Sdk sdk; readonly StringBuilder output=new StringBuilder();
        public List<Device> All;
        public void Start(string path)
        {
            Util.CheckConflicts();if(!File.Exists(path))throw new FileNotFoundException("请先准备官方组件，或选择已有的 OpenRGB.exe。",path);
            TcpListener probe=new TcpListener(IPAddress.Loopback,0);probe.Start();int port=((IPEndPoint)probe.LocalEndpoint).Port;probe.Stop();
            string config=Path.Combine(Settings.Root,"openrgb-config");Directory.CreateDirectory(config);
            ProcessStartInfo psi=new ProcessStartInfo(path,"--server --server-host 127.0.0.1 --server-port "+port+" --noautoconnect --verbose --loglevel info --config "+Util.Quote(config));
            psi.WorkingDirectory=Path.GetDirectoryName(path);psi.UseShellExecute=false;psi.CreateNoWindow=true;psi.RedirectStandardOutput=true;psi.RedirectStandardError=true;psi.StandardOutputEncoding=Encoding.UTF8;psi.StandardErrorEncoding=Encoding.UTF8;
            process=new Process{StartInfo=psi};process.OutputDataReceived+=Capture;process.ErrorDataReceived+=Capture;
            if(!process.Start())throw new IOException("无法启动控制组件。");process.BeginOutputReadLine();process.BeginErrorReadLine();
            Stopwatch watch=Stopwatch.StartNew();Exception last=null;
            while(watch.ElapsedMilliseconds<45000)
            {
                if(process.HasExited)throw new IOException("OpenRGB 已退出（代码 "+process.ExitCode+"）。\r\n"+Tail());
                try{sdk=new Sdk(port);break;}catch(Exception e){last=e;Thread.Sleep(300);}
            }
            if(sdk==null)throw new IOException("控制组件启动超时。首次检测可尝试管理员运行；仍失败请导出日志。\r\n"+(last==null?"":last.Message)+"\r\n"+Tail());
            // A connected SDK server can exist before hardware detection has finished.
            // Permit read-only enumeration to settle; a changed list invalidates old indexes.
            Stopwatch enumeration=Stopwatch.StartNew();
            while(true)
            {
                try
                {
                    All=sdk.Devices();
                    if(All.Any(d=>d.IsGpu) || enumeration.ElapsedMilliseconds>=15000)break;
                }
                catch(InvalidOperationException)
                {
                    if(!sdk.Invalidated)throw;
                    sdk.Dispose();sdk=new Sdk(port);
                    if(enumeration.ElapsedMilliseconds>=15000)throw new IOException("设备列表持续变化，请稍后重新检测。");
                }
                if(process.HasExited)throw new IOException("控制组件在检测过程中退出。\r\n"+Tail());
                Thread.Sleep(500);
            }
            Util.Log("SDK enumeration: total="+All.Count+", GPU="+All.Count(d=>d.IsGpu));
        }
        void Capture(object sender,DataReceivedEventArgs e){if(e.Data!=null)lock(output){if(output.Length<1024*1024)output.AppendLine(e.Data);}}
        public string Diagnostics(){lock(output){return output.ToString();}}
        string Tail(){lock(output){string s=output.ToString();return s.Length>2500?s.Substring(s.Length-2500):s;}}
        public void Apply(Device d,int brightness){sdk.Apply(d,brightness);}
        public void Dispose()
        {
            if(sdk!=null){sdk.Dispose();sdk=null;}
            if(process!=null){try{if(!process.HasExited){process.Kill();process.WaitForExit(5000);}Util.Log("OpenRGB: "+Diagnostics());}catch{}process.Dispose();process=null;}
        }
    }
    public static class Program
    {
        [STAThread] public static int Main(string[] args)
        {
            Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            bool silent=args.Contains("--apply");bool acquired=false;
            using(Mutex mutex=new Mutex(false,"Local\\GPUWhiteLight-"+WindowsIdentity.GetCurrent().User.Value))
            {
                try{try{acquired=mutex.WaitOne(args.Contains("--wait-instance")?10000:0);}catch(AbandonedMutexException){acquired=true;}
                    if(!acquired){if(!silent)MessageBox.Show("显卡白光工具已在运行。");return 2;}
                    Settings s=Settings.Load();if(silent)
                    {if(string.IsNullOrEmpty(s.GpuIdentity))throw new InvalidOperationException("尚未保存显卡选择。");
                    if(s.Backend=="native-5060"){Util.CheckConflicts(true);if(s.GpuIdentity!=Native5060.Profile().Identity)throw new InvalidOperationException("保存的显卡身份不匹配专用通道。");using(Native5060 native=Native5060.Open())native.Apply(s.SelectedColor(),s.Brightness);Util.Log("登录应用灯光指令已发送；颜色=#"+LightingColor.Hex(s.SelectedColor())+"，亮度="+s.Brightness+"。");}
                    else using(Engine engine=new Engine()){if(s.SelectedColor().ToArgb()!=Color.White.ToArgb())throw new InvalidOperationException("请先在新界面应用并保存灯光，以更新旧版开机设置。");engine.Start(s.Engine);Device d=engine.All.SingleOrDefault(x=>x.IsGpu&&x.Identity==s.GpuIdentity);if(d==null)throw new InvalidOperationException("未找到原先选中的显卡，请重新检测。");engine.Apply(d,s.Brightness);Util.Log("登录应用白光完成。");}return 0;}
                    Application.Run(new MainForm(s));return 0;
                }catch(Exception e){Util.Log(e.ToString());if(!silent)MessageBox.Show(e.Message,"显卡白光");return 1;}
                finally{if(acquired)mutex.ReleaseMutex();}
            }
        }
    }
}
