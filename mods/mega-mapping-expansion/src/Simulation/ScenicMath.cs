using System;

namespace MegaMappingExpansion.Construction
{
    internal static class ScenicMath
    {
        internal static double Unit(double x){return Math.Max(0,Math.Min(1,x));}
        internal static double Smooth(double x){x=Unit(x);return x*x*(3-2*x);}
        private static double Hash(double n){double x=Math.Sin(n*127.1+311.7)*43758.5453;return x-Math.Floor(x);}
        internal static double Noise(double x)
        {
            double a=Math.Floor(x);
            return Hash(a)+(Hash(a+1)-Hash(a))*Smooth(x-a);
        }
        internal static double Attenuation(double distance,double inner,double outer,double minimum,string kind)
        {
            double t=Unit((distance-inner)/Math.Max(.0001,outer-inner));
            double gain=kind=="smooth"?1-Smooth(t):kind=="quadratic"?(1-t)*(1-t):1-t;
            return minimum+(1-minimum)*gain;
        }
        internal static double Balance(double dx,double range,double strength)
        {return Math.Max(-1,Math.Min(1,dx/range))*strength;}
        internal static double Profile(double t,string style,double softness,double falloff,int steps)
        {
            double strength=Unit(1-t);
            switch(style){
                case "classic":case "smooth":return Math.Pow(Smooth(strength),falloff);
                case "pixel":return strength>0?1:0;
                case "toon":return Math.Ceiling(strength*steps)/steps;
                case "custom":return Math.Pow(strength,falloff);
                default:return Math.Pow(strength,1+softness*3);
            }
        }
    }
}
