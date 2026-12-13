#if BAVARIAN_USB_BASELINE
using System;
using System.Linq;
using System.Collections.Generic;
namespace BmwDeepObd
{
    internal static class BavarianUsability
    {
        internal static string ServiceName(string label){int p=label.LastIndexOf(" · ",StringComparison.Ordinal);return p<0?label:label.Substring(0,p);}
        internal static string ServiceSource(string label){int p=label.LastIndexOf(" · ",StringComparison.Ordinal);return p<0?"ECU":label.Substring(p+3);}
        internal static double? SocSweep(double? soc)=>soc.HasValue&&double.IsFinite(soc.Value)&&soc.Value>=0&&soc.Value<=100?180.0*soc.Value/100.0:null;
        internal static bool CanOfferClear(bool busy,bool permitted,bool bluetooth,bool dde,bool egs,string[] scope)=>!busy&&permitted&&!bluetooth&&dde&&(scope==null||scope.Contains("d_motor.grp")||(egs&&scope.Contains("d_egs.grp")));
        internal static int OwnerTab(string mode)=>mode switch {
            "smart_scan" or "vehicle_scan" or "faults" or "history" or "selected_scan" or "fault_engine" or "fault_gearbox" or "fault_chassis" or "fault_climate" or "fault_body" or "service" or "pdf"=>1,
            "live_vehicle" or "live_engine" or "live_egs" or "injectors" or "logs" or "demo"=>2,
            "battery" or "battery_read" or "cbs" or "ima" or "mileage" or "glow" or "adaptations" or "health"=>3,
            "discovery" or "ecu_info"=>0,
            _=>4};
        internal static string MaskVin(string vin)=>string.IsNullOrEmpty(vin)?"—":vin.Length<=7?"••••":new string('•',vin.Length-7)+vin.Substring(vin.Length-7);
        internal static string[] PrioritizeGroups(string[] groups,Func<string,bool> known)=>groups.OrderBy(g=>g=="d_cas.grp"?0:known(g)?1:2).ToArray();
        internal static double? MileageKm(string raw)
        {
            if(string.IsNullOrWhiteSpace(raw))return null;
            var parts=raw.Trim().Split(' ',StringSplitOptions.RemoveEmptyEntries);
            return parts.Length==2&&parts[1]=="km"&&double.TryParse(parts[0],System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out double n)&&double.IsFinite(n)&&n>=0?n:null;
        }
        internal static int?[] FaultCounts(IEnumerable<string> source,bool comparable)
        {
            var states=source.ToArray();
            if(states.Length==0&&!comparable)return new int?[]{null,null,null};
            return new int?[]{states.Count(s=>s=="35"),states.Count(s=>s=="33"),states.Count(s=>s!="35"&&s!="33"&&s!="32")};
        }
        internal static string SessionCsv(string path,Func<string,bool> exists)=>!string.IsNullOrWhiteSpace(path)&&exists(path)?path:null;
        internal static string[][] SignalGroups(string[] jobs)
        {
            var pairs=new[]{new[]{"STATUS_LADEDRUCK_IST","STATUS_LADEDRUCK_SOLL"},new[]{"STATUS_RAILDRUCK_IST","STATUS_RAILDRUCK_SOLL"}};
            var used=new HashSet<string>(StringComparer.Ordinal);var groups=new List<string[]>();
            foreach(string job in jobs)
            {
                if(!used.Add(job))continue;
                var pair=pairs.FirstOrDefault(p=>p.Contains(job)&&p.All(jobs.Contains));
                if(pair!=null){foreach(string member in pair)used.Add(member);groups.Add(pair);}
                else groups.Add(new[]{job});
            }
            return groups.ToArray();
        }
    }
}
#endif
