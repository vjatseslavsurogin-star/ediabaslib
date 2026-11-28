#if BAVARIAN_USB_BASELINE
using System;
using System.Collections.Generic;
using System.Linq;
namespace BmwDeepObd
{
    internal static class BavarianPresentationLimits
    {
        internal const int ConnectionHistoryLimit=5;
        internal static string[] RecentConnectionEvents(IEnumerable<string> lines)=>lines.Where(x=>!string.IsNullOrWhiteSpace(x)).TakeLast(ConnectionHistoryLimit).ToArray();
        internal const int FaultPage=40;
        internal const int ReportPreview=24000;
        internal static int NextLimit(int current,int total)
        {
            if(total<=0)return 0;
            return (int)Math.Min(total,Math.Max(0L,current)+FaultPage);
        }
        internal static int PreviewEnd(string report)
        {
            if(string.IsNullOrEmpty(report))return 0;
            if(report.Length<=ReportPreview)return report.Length;
            int end=report.LastIndexOf('\n',ReportPreview);
            return end>0?end:ReportPreview;
        }
    }
}
#endif
