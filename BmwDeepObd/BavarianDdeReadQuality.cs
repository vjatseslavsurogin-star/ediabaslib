#if BAVARIAN_USB_BASELINE
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.IO;
namespace BmwDeepObd
{
    internal static class BavarianDdeReadQuality
    {
        internal static string Field(IEnumerable<Dictionary<string,string>> rows,string field)
        {
            var values=rows.Where(r=>r.ContainsKey(field)).Select(r=>r[field]).Distinct(StringComparer.Ordinal).ToArray();
            return values.Length==1?values[0]:null;
        }
        internal static string BatteryValue(IEnumerable<Dictionary<string,string>> rows,string field,string unit,double min,double max)
        {
            string value=Field(rows,field+"_WERT");
            return BavarianDiagnosticAccuracy.ValidNumeric(value,Field(rows,field+"_EINH"),unit,min,max,out _)?value+" "+unit:"—";
        }
        // DDE 5.0 describes a signed SOH range; no supported conversion to remaining usable capacity.
        internal static string AgingRaw(IEnumerable<Dictionary<string,string>> rows)
            =>BatteryValue(rows,"STAT_SOH","%",-100,161.12);
        internal const string InjectorUnit="mg/hub";
        internal const string InjectorPrefix="STAT_LAUFUNRUHE_LLR_MENGE";
        internal static double[] ParseCorrections(string variant,List<Dictionary<string,string>> rows)
        {
            if(variant!="d50m57e0.prg")throw new IOException("Cylinder profile not approved");
            var status=rows.Where(r=>r.ContainsKey("JOB_STATUS")).Select(r=>r["JOB_STATUS"]).ToArray();
            if(status.Length==0||status.Any(s=>!string.Equals(s,"OKAY",StringComparison.OrdinalIgnoreCase)))throw new IOException("Cylinder job status unavailable or unsuccessful");
            if(Field(rows,InjectorPrefix+"_EINH")!=InjectorUnit)throw new IOException("Unexpected cylinder correction unit");
            var values=new double[6];
            for(int i=1;i<=6;i++)
            {
                string field=InjectorPrefix+"_ZYL"+i+"_WERT";
                if(!double.TryParse(Field(rows,field),NumberStyles.Float,CultureInfo.InvariantCulture,out double v)||!double.IsFinite(v))throw new IOException("Missing or ambiguous cylinder result: "+field);
                values[i-1]=v;
            }
            return values;
        }
        // Conservative UI measurement conditions, not BMW service limits.
        internal static string CorrectionQuality(double[] values,double? rpm,double? coolant)
        {
            if(values.Length!=6||values.Any(v=>!double.IsFinite(v)))return "missing";
            if(rpm.HasValue&&rpm.Value==0)return "engine_off";
            if(values.All(v=>Math.Abs(v-values[0])<0.000001))return "identical";
            if(!rpm.HasValue||!coolant.HasValue||!double.IsFinite(rpm.Value)||!double.IsFinite(coolant.Value))return "conditions_unknown";
            if(rpm.Value<600||rpm.Value>1000||coolant.Value<70)return "not_warm_idle";
            return "warm_idle";
        }
    }
}
#endif
