#if BAVARIAN_USB_BASELINE
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
namespace BmwDeepObd
{
    // Conservative first release: known local owners only. No inspection-date,
    // DPF, battery, brake-pad or arbitrary argument writes.
    internal static class BavarianCbsReset
    {
        internal sealed record Position(string Group,string Variant,string Identity,int Id,string Name,int Counter,int Availability);
        internal static string Argument(string group,string variant,int id,string name)
        {
            if(group=="d_motor.grp"&&variant=="d50m57e0.prg"&&id==1&&name=="Motoroel")return "Oel;100;31;255;255";
            if(group=="d_kombi.grp"&&variant=="komb60.prg"&&id==3&&name=="Bremsfluessigkeit")return "Brfl;100;31;255;255";
            if(group=="d_kombi.grp"&&variant=="komb60.prg"&&id==17&&name=="Sichtpruefung/Fahrzeug-Check")return "Sic;100;31;255;255";
            return null;
        }
        private static string Get(Dictionary<string,string> r,string k)=>r.TryGetValue(k,out var value)?value:null;
        private static bool Int(Dictionary<string,string> r,string k,out int n)=>int.TryParse(Get(r,k),NumberStyles.Integer,CultureInfo.InvariantCulture,out n);
        internal static Position Parse(string group,string variant,string identity,Dictionary<string,string> row,bool after=false)
        {
            if(string.IsNullOrWhiteSpace(identity)||!Int(row,"ID_FN_BOS_MESS_WERT",out int id))return null;
            string name=Get(row,"ID_FN_BOS_MESS_TEXT");
            if(Argument(group,variant,id,name)==null||!Int(row,"COU_RSTG_BOS_MESS_WERT",out int count)||count<0||count>(after?30:29)
                ||Get(row,"AVAI_BOS_EINH")!="%"||!Int(row,"AVAI_BOS_WERT",out int available)||available<0||available>100)return null;
            return new Position(group,variant,identity,id,name,count,available);
        }
        internal static Position Find(string group,string variant,string identity,IEnumerable<Dictionary<string,string>> rows,int id,bool after=false)
        {
            var matches=rows.Where(r=>Int(r,"ID_FN_BOS_MESS_WERT",out int n)&&n==id).ToArray();
            return matches.Length==1?Parse(group,variant,identity,matches[0],after):null;
        }
        internal static bool Verified(Position before,Position after)=>before!=null&&after!=null&&
            before.Group==after.Group&&before.Variant==after.Variant&&before.Identity==after.Identity&&before.Id==after.Id&&before.Name==after.Name&&
            after.Counter==before.Counter+1&&after.Availability==100;
    }
}
#endif
