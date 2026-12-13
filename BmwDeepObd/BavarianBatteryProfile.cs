#if BAVARIAN_USB_BASELINE
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
namespace BmwDeepObd
{
    internal static class BavarianBatteryProfile
    {
        internal const string Variant="d50m57e0.prg";
        internal const string BlockJob="STATUS_MESSWERTBLOCK_LESEN";
        // DDE5.0 MESSWERTETAB: 00B4, 00B3, 00B2. JA defines only the diagnostic measurement list.
        // Never allow arbitrary arguments, calibration, registration or reset via this route.
        internal const string BlockArgument="JA;IBSCD_ibatt_w_mp;IBSCD_tbatt_mp;IBSCD_ubatt_w_mp";
        internal const string Current="STAT_IBSCD_IBATT_W_MP_WERT",Temperature="STAT_IBSCD_TBATT_MP_WERT",Voltage="STAT_IBSCD_UBATT_W_MP_WERT";
        internal static bool BlockAllowed(string variant,bool bluetooth)=>variant==Variant&&!bluetooth;
        internal static string Unique(IEnumerable<Dictionary<string,string>> rows,string field)
        {
            if(rows==null)return null;
            var vals=rows.Where(r=>r!=null).SelectMany(r=>r.Where(x=>string.Equals(x.Key,field,StringComparison.OrdinalIgnoreCase)).Select(x=>x.Value?.Trim())).Distinct(StringComparer.Ordinal).ToArray();
            return vals.Length==1?vals[0]:null;
        }
        internal static bool IbsIdentified(List<Dictionary<string,string>> rows)
        {
            string part=Unique(rows,"ID_BMW_NR");
            return BavarianUnifiedCatalog.Successful(rows)&&part!=null&&part.Length==7&&part.All(char.IsDigit)&&part!="0000000";
        }
        internal static (double Value,string Unit)? Measured(string field,List<Dictionary<string,string>> rows)
        {
            if(!BavarianUnifiedCatalog.Successful(rows))return null;
            string unit;double min,max;
            switch(field)
            {
                case Current:unit="A";min=-200;max=800.1;break;
                case Temperature:unit="Grad C";min=-50;max=100;break;
                case Voltage:unit="V";min=6;max=22.384;break;
                default:return null;
            }
            // Dynamic measurement-block result may omit the unit; use only the exact table-defined unit.
            string unitField=field.Substring(0,field.Length-5)+"_EINH";
            bool hasUnit=rows.Any(x=>x!=null&&x.Keys.Any(k=>string.Equals(k,unitField,StringComparison.OrdinalIgnoreCase)));
            if(hasUnit&&!string.Equals(Unique(rows,unitField),unit,StringComparison.Ordinal))return null;
            if(!double.TryParse(Unique(rows,field),NumberStyles.Float,CultureInfo.InvariantCulture,out double n)||!double.IsFinite(n)||n<min||n>max)return null;
            return (n,unit);
        }
        internal static string Display(string field,List<Dictionary<string,string>> rows)
        {
            var v=Measured(field,rows);if(!v.HasValue)return "—";
            return v.Value.Value.ToString(field==Voltage?"0.00":"0.0",CultureInfo.InvariantCulture)+" "+(field==Temperature?"°C":v.Value.Unit);
        }
        internal static double? Power(List<Dictionary<string,string>> rows)
        {
            var i=Measured(Current,rows);var u=Measured(Voltage,rows);
            return i.HasValue&&u.HasValue?i.Value.Value*u.Value.Value:null;
        }
        // Only a manually supplied result of a dedicated external tester may populate
        // the normalized health gauge on this DDE profile. Do not reinterpret STAT_SOH.
        internal static double? ExternalHealth(string raw)
        {
            if(string.IsNullOrWhiteSpace(raw))return null;
            string normalized=raw.Trim().Replace(',','.');
            if(!double.TryParse(normalized,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out double n)||!double.IsFinite(n)||n<0||n>100)return null;
            return n;
        }
        internal static string RawSoh(List<Dictionary<string,string>> rows)
            =>BavarianUnifiedCatalog.Successful(rows)?BavarianDdeReadQuality.AgingRaw(rows):"—";
        internal static string PmValue(List<Dictionary<string,string>> rows,string field,string unit,double min,double max)
            =>BavarianUnifiedCatalog.Successful(rows)?BavarianDdeReadQuality.BatteryValue(rows,field,unit,min,max):"—";
        internal static bool HistoryChanged(string before,string after,string unit)
            =>unit=="km"&&double.TryParse(before,NumberStyles.Float,CultureInfo.InvariantCulture,out double b)&&double.TryParse(after,NumberStyles.Float,CultureInfo.InvariantCulture,out double a)&&double.IsFinite(a)&&double.IsFinite(b)&&a>=0&&a<=655350&&b>=0&&b<=655350&&a>b;
    }
}
#endif
