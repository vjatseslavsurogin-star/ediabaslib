#if BAVARIAN_USB_BASELINE
using System;
using System.Globalization;
namespace BmwDeepObd
{
    internal static class BavarianCompactPresentation
    {
        internal static string Number(string raw)
        {
            if(string.IsNullOrWhiteSpace(raw))return "—";
            raw=raw.Trim();int split=raw.IndexOf(' ');if(split<1)return raw;
            string unit=raw.Substring(split+1).Trim();
            if(!double.TryParse(raw.Substring(0,split),NumberStyles.Float,CultureInfo.InvariantCulture,out double n)||!double.IsFinite(n))return raw;
            string fmt=unit switch {"V"=>"0.00","%" or "°C" or "deg C" or "Grad C" or "bar" or "hPa" or "mbar"=>"0.0","Ah"=>"0.#","km"=>"#,0","rpm" or "U/min"=>"0",_=>null};
            if(fmt==null)return raw;
            string shown=n.ToString(fmt,CultureInfo.InvariantCulture).Replace(","," ");
            if(unit=="deg C"||unit=="Grad C")unit="°C";
            return shown+(unit=="%"?"":" ")+unit;
        }
        // STAT_SOH meaning is not verified for this ECU profile. Never infer health from its numeric range.
        internal static string BatteryHealth(string raw)=>"—";
        internal static string Translate(string raw,bool ru)
        {
            if(string.IsNullOrWhiteSpace(raw))return "";
            string t=raw.Trim();
            return t.ToUpperInvariant() switch
            {
                "KEIN SIGNAL ODER WERT"=>ru?"Нет сигнала или значения":"No signal or value",
                "SIGNAL ODER WERT UNTERHALB SCHWELLE"=>ru?"Сигнал ниже порога":"Signal below threshold",
                "SIGNAL ODER WERT OBERHALB SCHWELLE"=>ru?"Сигнал выше порога":"Signal above threshold",
                "UNPLAUSIBLES SIGNAL ODER WERT"=>ru?"Недостоверный сигнал или значение":"Implausible signal or value",
                "FEHLER CAN-BOTSCHAFT"=>ru?"Ошибка CAN-сообщения":"CAN message fault",
                "KEIN PASSENDES FEHLERSYMPTOM"=>ru?"Нет соответствующего симптома":"No matching symptom",
                "FRONTWISCHER_BLOCKIERT"=>ru?"Передний стеклоочиститель заблокирован":"Front wiper blocked",
                "RUHESTROM"=>ru?"Ток покоя":"Closed-circuit current",
                "FEHLER MOMENTAN VORHANDEN"=>ru?"Ошибка активна":"Fault currently present",
                "FEHLER MOMENTAN NICHT VORHANDEN"=>ru?"Ошибка не активна":"Fault not currently present",
                _=>raw
            };
        }
        internal static string Fault(string code,string original,string symptom,bool ru)
        {
            original=original??"";symptom=symptom??"";
            bool Has(string v)=>original.IndexOf(v,StringComparison.OrdinalIgnoreCase)>=0;
            string desc=null;
            switch(code)
            {
                case "5E8C" when Has("STATUS_ANHAENGER"):desc=ru?"Нет CAN-сообщения состояния прицепа":"Trailer status CAN message missing";break;
                case "9C54" when Has("AUC-Sensor"):desc=ru?"Датчик качества воздуха (AUC)":"Air quality sensor (AUC)";break;
                case "9C78" when Has("Spritzdüsenheizung")||Has("Spritzduesenheizung"):desc=ru?"Обогрев форсунок омывателя":"Washer nozzle heating";break;
                case "9C7B" when Has("Beschlagsensor"):desc=ru?"Датчик запотевания":"Fogging sensor";break;
                case "E519" when Has("ALC-System"):desc=ru?"Нет контрольного сообщения ALC":"ALC alive message missing";break;
                case "93FC" when Has("Unterspannung")&&Has("30"):desc=ru?"Низкое напряжение клеммы 30":"Terminal 30 undervoltage";break;
                case "E18D" when Has("Error_WakeUp_Failed"):desc=ru?"Не удалось активировать сеть":"Network wake-up failed";break;
            }
            if(desc==null)return Translate(original,ru);
            string translated=Translate(symptom,ru);
            if((code=="9C54"||code=="9C78"||code=="9C7B")&&translated!=symptom&&!string.IsNullOrEmpty(translated))desc+=" · "+translated;
            return desc;
        }
        internal static string Cbs(string raw,bool ru)
        {
            if(string.IsNullOrEmpty(raw))return "—";
            string[] lines=raw.Split('\n');string first=lines[0];
            if(first.StartsWith(ru?"Просрочено по ECU: ":"Overdue per ECU: ",StringComparison.Ordinal))
                return (ru?"Просрочено: ":"Overdue: ")+first.Substring(first.IndexOf(':')+2).Replace(","," ").Replace('\u00a0',' ').Replace('\u202f',' ');
            if(first.StartsWith(ru?"Остаток по ECU: ":"Remaining per ECU: ",StringComparison.Ordinal))
                return first.Substring(first.IndexOf(':')+2).Replace(","," ").Replace('\u00a0',' ').Replace('\u202f',' ')+(ru?" осталось":" remaining");
            foreach(string l in lines)
                if(l.StartsWith(ru?"Целевой месяц: ":"Target month: ",StringComparison.Ordinal)||l.StartsWith(ru?"Целевой месяц/год ECU: ":"ECU target month/year: ",StringComparison.Ordinal))return l.Substring(l.IndexOf(':')+2);
            return first;
        }
    }
}
#endif
