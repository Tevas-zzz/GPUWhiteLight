// SPDX-License-Identifier: MIT
using System;
using System.Drawing;
using System.Globalization;

namespace GpuWhiteLight
{
    public static class LightingColor
    {
        public const int MinKelvin=2000,MaxKelvin=10000,NeutralKelvin=6500;
        static double Bound(double value){return Math.Max(0,Math.Min(255,value));}
        static int Channel(double value){return (int)Math.Round(Bound(value));}
        // Tanner Helland's published approximate RGB temperature curve, normalized so the old pure white remains 6500 K.
        // https://tannerhelland.com/2012/09/18/convert-temperature-rgb-algorithm-code.html
        // This is a UI simulation, not a calibrated LED correlated color temperature measurement.
        static double[] TemperatureCurve(int kelvin)
        {
            double t=kelvin/100.0;
            double r=t<=66?255:329.698727446*Math.Pow(t-60,-0.1332047592);
            double g=t<=66?99.4708025861*Math.Log(t)-161.1195681661:288.1221695283*Math.Pow(t-60,-0.0755148492);
            double b=t>=66?255:(t<=19?0:138.5177312231*Math.Log(t-10)-305.0447927307);
            return new double[]{Bound(r),Bound(g),Bound(b)};
        }
        public static Color Temperature(int kelvin)
        {
            if(kelvin<MinKelvin||kelvin>MaxKelvin)throw new ArgumentOutOfRangeException("kelvin","色温范围为 2000K–10000K。");
            double[] rgb=TemperatureCurve(kelvin),neutral=TemperatureCurve(NeutralKelvin);
            return Color.FromArgb(Channel(rgb[0]*255/neutral[0]),Channel(rgb[1]*255/neutral[1]),Channel(rgb[2]*255/neutral[2]));
        }
        public static bool TryHex(string hex,out Color color)
        {
            color=Color.White;if(hex==null)return false;
            string text=hex.Trim();if(text.StartsWith("#"))text=text.Substring(1);
            uint rgb;if(text.Length!=6||!uint.TryParse(text,NumberStyles.AllowHexSpecifier,CultureInfo.InvariantCulture,out rgb))return false;
            color=Color.FromArgb((int)((rgb>>16)&255),(int)((rgb>>8)&255),(int)(rgb&255));return true;
        }
        public static string Hex(Color color){return color.R.ToString("X2")+color.G.ToString("X2")+color.B.ToString("X2");}
        public static Color Dim(Color color,int percent)
        {
            if(percent<0||percent>100)throw new ArgumentOutOfRangeException("percent");
            return Color.FromArgb((int)Math.Round(color.R*percent/100.0),(int)Math.Round(color.G*percent/100.0),(int)Math.Round(color.B*percent/100.0));
        }
        public static Color Resolve(string mode,int kelvin,string hex)
        {
            if(mode=="temperature")return Temperature(kelvin);
            Color color;if(mode=="color"&&TryHex(hex,out color))return color;
            throw new ArgumentException(mode=="color"?"颜色格式应为 6 位十六进制，例如 #66CCFF。":"未识别的灯光颜色模式。");
        }
    }
}
