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
