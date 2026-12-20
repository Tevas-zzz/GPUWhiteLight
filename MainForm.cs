// SPDX-License-Identifier: MIT
using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Collections.Generic;

namespace GpuWhiteLight
{
    public sealed class MainForm : Form
    {
        readonly Settings settings;Native5060 native;bool busy,success,ready;
        readonly List<Button> buttons=new List<Button>();
        readonly ComboBox cards=new ComboBox();readonly Label status=new Label(),temperatureLabel=new Label(),amount=new Label(),outputLabel=new Label(),previewHex=new Label();
        readonly TextBox log=new TextBox(),hex=new TextBox();readonly TrackBar temperature=new TrackBar(),brightness=new TrackBar();
        readonly RadioButton temperatureMode=new RadioButton(),colorMode=new RadioButton();readonly Panel preview=new Panel();

        public MainForm(Settings settings)
        {
            this.settings=settings;settings.Validate();
            Text="显卡灯光 · GPU White Light 1.3";Font=new Font("Microsoft YaHei UI",10);BackColor=Color.FromArgb(245,247,250);
            AutoScaleMode=AutoScaleMode.Dpi;StartPosition=FormStartPosition.CenterScreen;
            ClientSize=new Size(800,Math.Min(815,Math.Max(600,Screen.PrimaryScreen.WorkingArea.Height-100)));MinimumSize=new Size(816,650);
            AutoScroll=true;AutoScrollMinSize=new Size(775,810);
            Label title=LabelAt("显卡灯光",28,20,600,40);title.Font=new Font(Font.FontFamily,23,FontStyle.Bold);title.ForeColor=Color.FromArgb(27,37,55);
            LabelAt("技嘉 RTX 5060 雪鹰  ·  常亮灯光  ·  色温与自选颜色",30,65,730,25);
            cards.SetBounds(30,106,452,31);cards.DropDownStyle=ComboBoxStyle.DropDownList;cards.FormattingEnabled=true;
            cards.Format+=(s,e)=>{if(e.ListItem is Device)e.Value="技嘉 RTX 5060 雪鹰 · 专用通道";};Controls.Add(cards);
            ButtonAt("检测显卡",494,102,142,38,DetectNative);
            ButtonAt("管理员重启",648,102,124,38,()=>{Elevate();return Done();});

            LabelAt("灯光颜色",30,158,250,28).Font=new Font(Font,FontStyle.Bold);
            Panel modes=new Panel();modes.SetBounds(30,191,490,32);Controls.Add(modes);
            temperatureMode.Text="白光色温";temperatureMode.SetBounds(0,0,155,28);modes.Controls.Add(temperatureMode);
            colorMode.Text="自选颜色";colorMode.SetBounds(175,0,155,28);modes.Controls.Add(colorMode);
            temperatureMode.Checked=settings.ColorMode=="temperature";colorMode.Checked=!temperatureMode.Checked;
            preview.BorderStyle=BorderStyle.FixedSingle;preview.SetBounds(638,157,134,58);Controls.Add(preview);
            previewHex.SetBounds(620,218,170,25);previewHex.TextAlign=ContentAlignment.MiddleCenter;Controls.Add(previewHex);
            temperature.SetBounds(24,239,500,44);temperature.Minimum=20;temperature.Maximum=100;temperature.TickFrequency=10;temperature.SmallChange=1;temperature.LargeChange=5;temperature.Value=settings.TemperatureK/100;Controls.Add(temperature);
            temperatureLabel.SetBounds(540,247,230,27);Controls.Add(temperatureLabel);
            LabelAt("暖 2000K",30,280,150,22);Label cold=LabelAt("冷 10000K",379,280,140,22);cold.TextAlign=ContentAlignment.MiddleRight;
            int[] kelvins={2700,4000,6500,9000};string[] names={"暖白 2700K","自然白 4000K","纯白 6500K","冷白 9000K"};
            for(int i=0;i<kelvins.Length;i++)
            {int k=kelvins[i];ButtonAt(names[i],30+i*184,308,172,34,()=>{SetTemperature(k);return Done();});}
            LabelAt("常用颜色",30,355,600,25);
            Color[] palette={Color.White,Color.Red,Color.FromArgb(255,128,0),Color.FromArgb(255,220,0),Color.Lime,Color.Cyan,Color.Blue,Color.FromArgb(160,60,255),Color.FromArgb(255,60,160)};
            string[] paletteNames={"白","红","橙","黄","绿","青","蓝","紫","粉"};
            for(int i=0;i<palette.Length;i++)
            {
                Color color=palette[i];Button b=ButtonAt(paletteNames[i],30+i*82,388,72,34,()=>{if(color.ToArgb()==Color.White.ToArgb())SetTemperature(6500);else SetCustomColor(color);return Done();});
                b.BackColor=color;b.ForeColor=color.R*.299+color.G*.587+color.B*.114>140?Color.FromArgb(25,30,40):Color.White;
            }
            LabelAt("色号",30,443,55,27);hex.SetBounds(88,440,145,29);hex.MaxLength=7;hex.Text="#"+settings.ColorHex;Controls.Add(hex);
            ButtonAt("打开调色板",250,436,136,36,()=>{PickColor();return Done();});
            outputLabel.SetBounds(400,444,375,28);Controls.Add(outputLabel);
            LabelAt("色温由 RGB 混色近似模拟。拖动只预览，点击“应用灯光”后生效。",30,484,742,25).ForeColor=Color.FromArgb(100,112,130);

            LabelAt("亮度",30,520,150,26).Font=new Font(Font,FontStyle.Bold);
            brightness.SetBounds(24,550,550,45);brightness.Minimum=1;brightness.Maximum=100;brightness.TickFrequency=10;brightness.Value=settings.Brightness;Controls.Add(brightness);
            amount.SetBounds(605,554,165,28);Controls.Add(amount);
            Button apply=ButtonAt("应用灯光",30,607,225,45,()=>Apply(false));apply.BackColor=Color.FromArgb(35,83,218);apply.ForeColor=Color.White;
            ButtonAt("一键纯白",270,607,225,45,async()=>{SetTemperature(6500);await Apply(false);});
            ButtonAt("关闭灯光",510,607,262,45,()=>Apply(true));
            ButtonAt("保存到电脑",30,668,134,35,()=>{SaveCurrent();Say("已把选择保存在电脑上，登录后应用会读取这些设置。");return Done();});
            Button store=ButtonAt("保存到显卡",176,668,150,35,StoreStartupColor);
            store.AccessibleDescription="应用当前颜色和亮度，并尝试保存到显卡灯光控制器。请关机后重新开机验证 Windows 启动前的灯光。";
            ButtonAt("登录后应用",338,668,134,35,()=>{if(!success)throw new InvalidOperationException("请先应用当前灯光并确认实际效果，再启用登录后应用。");SaveCurrent();Util.Startup(true);Say("已启用登录后应用保存的颜色和亮度。请保留程序位置。");return Done();});
            ButtonAt("取消登录应用",484,668,134,35,()=>{Util.Startup(false);Say("已取消登录后应用。");return Done();});
            ButtonAt("导出诊断日志",630,668,142,35,()=>{Export();return Done();});
            status.SetBounds(30,713,742,29);status.ForeColor=Color.FromArgb(49,66,98);Controls.Add(status);
            log.SetBounds(30,751,742,45);log.Multiline=true;log.ReadOnly=true;log.ScrollBars=ScrollBars.Vertical;log.BackColor=Color.White;Controls.Add(log);
            temperature.ValueChanged+=(s,e)=>RefreshPreview();brightness.ValueChanged+=(s,e)=>RefreshPreview();
            temperatureMode.CheckedChanged+=(s,e)=>RefreshPreview();colorMode.CheckedChanged+=(s,e)=>RefreshPreview();hex.TextChanged+=(s,e)=>RefreshPreview();
            ready=true;RefreshPreview();Say("选择色温或颜色后点“应用灯光”；需要时会自动检测显卡。");
            FormClosing+=(s,e)=>{if(busy){e.Cancel=true;Say("操作进行中，请稍候再关闭。");}else ReleaseNative();};
        }
        static Task Done(){return Task.FromResult(0);}
        Label LabelAt(string text,int x,int y,int w,int h){Label label=new Label{Text=text};label.SetBounds(x,y,w,h);Controls.Add(label);return label;}
        Button ButtonAt(string text,int x,int y,int w,int h,Func<Task> action)
        {
            Button button=new Button{Text=text,FlatStyle=FlatStyle.Flat,BackColor=Color.White};button.FlatAppearance.BorderColor=Color.FromArgb(215,222,232);button.SetBounds(x,y,w,h);Controls.Add(button);buttons.Add(button);
            button.Click+=async(s,e)=>
            {
                if(busy)return;busy=true;SetEnabled();
                try{await action();}catch(Exception ex){Util.Log(ex.ToString());Say("未完成："+ex.Message);MessageBox.Show(this,ex.Message,"显卡灯光",MessageBoxButtons.OK,MessageBoxIcon.Information);}
                finally{busy=false;SetEnabled();}
            };return button;
        }
        void SetEnabled()
        {
            foreach(Button button in buttons)button.Enabled=!busy;
            cards.Enabled=!busy;brightness.Enabled=!busy;temperatureMode.Enabled=!busy;colorMode.Enabled=!busy;
            temperature.Enabled=!busy&&temperatureMode.Checked;hex.Enabled=!busy&&colorMode.Checked;
        }
        void Say(string text){status.Text=text.Replace("\r\n"," ");log.AppendText(DateTime.Now.ToString("HH:mm:ss ")+text+Environment.NewLine);Util.Log(text);}
        Color SelectedColor(){return LightingColor.Resolve(temperatureMode.Checked?"temperature":"color",temperature.Value*100,hex.Text);}
        void RefreshPreview()
        {
            if(!ready)return;success=false;SetEnabled();
            temperatureLabel.Text="约 "+(temperature.Value*100)+"K";amount.Text="亮度  "+brightness.Value+"%";
            try{Color output=LightingColor.Dim(SelectedColor(),brightness.Value);preview.BackColor=output;previewHex.Text="预览 #"+LightingColor.Hex(output);outputLabel.Text="输出 RGB  "+output.R+", "+output.G+", "+output.B;outputLabel.ForeColor=Color.FromArgb(49,66,98);}
            catch(ArgumentException){previewHex.Text="色号格式待修正";outputLabel.Text="例如 #66CCFF";outputLabel.ForeColor=Color.Firebrick;}
        }
        void SetTemperature(int kelvin){temperature.Value=kelvin/100;temperatureMode.Checked=true;RefreshPreview();}
        void SetCustomColor(Color color){hex.Text="#"+LightingColor.Hex(color);colorMode.Checked=true;RefreshPreview();}
        void PickColor()
        {
            Color selected;try{selected=SelectedColor();}catch(ArgumentException){selected=Color.White;}
            using(ColorDialog dialog=new ColorDialog{Color=selected,FullOpen=true,AnyColor=true})if(dialog.ShowDialog(this)==DialogResult.OK)SetCustomColor(dialog.Color);
        }
        void SaveCurrent()
        {
            SelectedColor();settings.Brightness=brightness.Value;settings.ColorMode=temperatureMode.Checked?"temperature":"color";settings.TemperatureK=temperature.Value*100;
            Color custom;if(LightingColor.TryHex(hex.Text,out custom))settings.ColorHex=LightingColor.Hex(custom);
            if(native!=null){settings.Backend="native-5060";settings.GpuIdentity=Native5060.Profile().Identity;}settings.Save();
        }
        void ReleaseNative(){if(native!=null){native.Dispose();native=null;}cards.Items.Clear();success=false;}
        async Task DetectNative()
        {
            ReleaseNative();Util.CheckConflicts(true);Say("正在核对显卡和灯光控制器…");native=await Task.Run(()=>Native5060.Open());cards.Items.Add(Native5060.Profile());cards.SelectedIndex=0;Say("显卡连接正常。选择颜色后点击“应用灯光”。");
        }
        async Task Apply(bool off)
        {
            Color color=off?Color.Black:SelectedColor();int level=off?100:brightness.Value;
            if(native==null)await DetectNative();Say(off?"正在关闭显卡灯光…":"正在应用颜色和亮度…");
            try{await Task.Run(()=>native.Apply(color,level));}catch{ReleaseNative();throw;}
            if(!off)SaveCurrent();success=!off;
            Color output=LightingColor.Dim(color,level);Say(off?"已发送关灯指令。":"已应用灯光 #"+LightingColor.Hex(output)+" · 亮度 "+level+"%。请查看显卡实际效果。");
        }
        async Task StoreStartupColor()
        {
            Color color=SelectedColor();int level=brightness.Value;
            if(native==null)await DetectNative();
            Say("正在应用当前灯光，并向显卡发送配置保存指令…");
            try{await Task.Run(()=>native.StoreStartupColor(color,level));}catch{ReleaseNative();throw;}
            SaveCurrent();success=true;
            Say("已发送显卡保存指令。请关机再开机，观察进入 Windows 前的颜色。");
        }
        void Elevate(){if(Util.Admin){Say("当前已经是管理员模式。");return;}SaveCurrent();Util.OpenElevated();BeginInvoke(new Action(Close));}
        void Export()
        {
            using(SaveFileDialog dialog=new SaveFileDialog{Filter="文本日志|*.txt",FileName="GPUWhiteLight_diagnostics.txt"})
            if(dialog.ShowDialog(this)==DialogResult.OK)
            {
                StringBuilder text=new StringBuilder("GPU White Light 1.3\r\nWindows: "+Environment.OSVersion+"\r\nAdministrator: "+Util.Admin+"\r\n");text.AppendLine(HardwareReport.Capture().Text());
                text.AppendLine("Color mode: "+(temperatureMode.Checked?"temperature":"color")+"; K="+temperature.Value*100+"; hex="+hex.Text+"; brightness="+brightness.Value);
                string file=Path.Combine(Settings.Root,"activity.log");if(File.Exists(file))text.AppendLine(File.ReadAllText(file));File.WriteAllText(dialog.FileName,text.ToString(),Encoding.UTF8);Say("诊断日志已导出。");
            }
        }
        internal void PreviewForTest(string mode,int kelvin,string color,int level)
        {temperature.Value=kelvin/100;hex.Text=color;brightness.Value=level;temperatureMode.Checked=mode=="temperature";colorMode.Checked=!temperatureMode.Checked;RefreshPreview();}
        internal Color PreviewColor {get{return preview.BackColor;}}
    }
}
