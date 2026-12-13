#if BAVARIAN_USB_BASELINE
using System;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
namespace BmwDeepObd
{
    internal static class BavarianReportPresentation
    {
        internal sealed record Fault(string Module,string Code,string State,string Description);
        internal sealed record Report(string Date,string Title,bool Partial,string Vin,string Coverage,string Records,List<Fault> Faults,List<string> Notes);
        internal static string Date(string raw,bool dateOnly=false)
        {
            return DateTimeOffset.TryParse(raw,CultureInfo.InvariantCulture,DateTimeStyles.None,out var value)?value.ToString(dateOnly?"dd.MM.yyyy":"dd.MM.yyyy HH:mm",CultureInfo.InvariantCulture):"—";
        }
        internal static string Title(string raw,bool ru)
        {
            string T(string en,string r)=>ru?r:en;string s=(raw??"").Replace(" · INCOMPLETE","").Trim();
            if(s.StartsWith("BEFORE CLEAR",StringComparison.Ordinal))return T("Before clearing faults","До удаления ошибок")+" · "+s.Substring(12).Trim();
            if(s.StartsWith("AFTER CLEAR",StringComparison.Ordinal))return T("After clearing faults","После удаления ошибок")+" · "+s.Substring(11).Trim();
            return s.ToLowerInvariant() switch {
                "maintenance battery" or "maintenance battery_read"=>T("Battery diagnostics","Диагностика аккумулятора"),
                "maintenance cbs"=>T("Service intervals","Сервисные интервалы"),
                "maintenance mileage"=>T("Mileage check","Проверка пробега"),
                "maintenance ima"=>T("Injector codes","Коды форсунок"),
                "maintenance glow"=>T("Glow system","Свечи накаливания"),
                "maintenance ecu_info"=>T("ECU identification","Идентификация блоков"),
                "fault scan" or "чтение ошибок"=>T("Vehicle scan","Диагностика автомобиля"),
                "retry fault scan" or "повторное чтение ошибок"=>T("Repeat scan","Повторная диагностика"),
                "vehicle health check" or "комплексная проверка"=>T("Service check","Комплексная проверка"),
                "battery pre-registration"=>T("Before battery registration","До регистрации АКБ"),
                _=>s.Length==0?T("Saved report","Сохранённый отчёт"):s};
        }
        internal static Report Parse(string text,bool ru)
        {
            string T(string en,string r)=>ru?r:en;
            var lines=(text??"").Replace("\r","").Split('\n');string date=Date(lines.FirstOrDefault()),title=Title(lines.Skip(1).FirstOrDefault(),ru);
            bool partial=lines.Skip(1).FirstOrDefault()?.Contains("INCOMPLETE")==true;
            string vin=null,coverage=null,records=null,module=null,variant=null;bool details=false;
            var faults=new List<Fault>();var notes=new List<string>();var row=new Dictionary<string,string>(StringComparer.Ordinal);
            void Flush()
            {
                if(row.Count==0)return;
                string code=BavarianFaultRecords.Code(row),state=BavarianFaultRecords.State(row);
                if(code.Length>0&&module!=null)
                {
                    string original=BavarianFaultRecords.Get(row,"F_ORT_TEXT"),symptom=BavarianFaultRecords.Get(row,"F_SYMPTOM_TEXT");
                    string description=BavarianCompactPresentation.Fault(code,original,symptom,ru);
                    if(string.IsNullOrWhiteSpace(description)||description==original&&BavarianCompactPresentation.Translate(original,ru)==original)
                        description=T("See original ECU description in technical details.","Описание блока доступно в технических подробностях.");
                    faults.Add(new Fault(module,code,state,description));
                }
                row.Clear();
            }
            foreach(string raw in lines.Skip(2))
            {
                string line=raw.Trim();
                if(line.StartsWith("VIN: ")&&vin==null)vin=line.Substring(5);
                if(line.StartsWith("Groups read: ")||line.StartsWith("Групп прочитано: "))coverage=line.Substring(line.IndexOf(':')+1).Trim();
                if(line.StartsWith("Recognized fault records: ")||line.StartsWith("Распознанные записи: "))records=line.Substring(line.IndexOf(':')+1).Trim();
                int sep=line.IndexOf(" · ",StringComparison.Ordinal);
                if(sep>0&&(line.Substring(sep+3).EndsWith(".prg",StringComparison.OrdinalIgnoreCase)||line.Substring(sep+3)=="not read"))
                {
                    Flush();module=line.Substring(0,sep);variant=line.Substring(sep+3);details=false;
                    if(variant=="not read")notes.Add(module+" · "+T("Not read","Не прочитан"));continue;
                }
                if(line.StartsWith("Unverified fault-memory layout")&&module!=null)notes.Add(module+" · "+T("Fault memory format unverified","Формат памяти ошибок не подтверждён"));
                if(line.StartsWith("Read failed:")&&module!=null)notes.Add(module+" · "+T("Read failed","Ошибка чтения"));
                if(line=="RAW RESPONSE"||line.StartsWith("DETAIL ")){Flush();details=true;continue;}
                if(details)continue;
                int colon=line.IndexOf(": ",StringComparison.Ordinal);
                if(colon>0&&line.StartsWith("F_",StringComparison.Ordinal))
                {
                    string key=line.Substring(0,colon);
                    if(key=="F_VERSION"&&row.ContainsKey("F_HEX_CODE"))Flush();
                    if((key=="F_HEX_CODE"||key=="F_ORT_NR")&&row.ContainsKey(key))Flush();
                    row[key]=line.Substring(colon+2);
                }
                else if(line.Length>=4&&line.Length<=6&&line.All(Uri.IsHexDigit))Flush();
            }
            Flush();
            return new Report(date,title,partial,BavarianScanSnapshot.ValidVin(vin)?BavarianUsability.MaskVin(vin):"—",coverage??"—",records??"—",faults.OrderBy(x=>x.State=="35"?0:x.State=="33"?1:2).ToList(),notes.Distinct().ToList());
        }
        internal static string Status(string state,bool ru)=>state=="35"?(ru?"Активная":"Active"):state=="33"?(ru?"Сохранённая":"Stored"):state=="32"?(ru?"Не возникала":"Not occurred"):(ru?"Статус неизвестен":"Status unknown");
        internal static string Friendly(string raw,bool ru)
        {
            string T(string en,string r)=>ru?r:en;var r=Parse(raw,ru);
            var lines=new List<string>{r.Title,r.Date,T("Vehicle VIN: ","VIN автомобиля: ")+r.Vin,T("Groups read: ","Групп прочитано: ")+r.Coverage,T("Recognized fault records: ","Распознанные записи: ")+r.Records};
            if(r.Partial)lines.Add(T("Partial check","Частичная проверка"));
            lines.Add("");lines.Add(T("Fault records","Обнаруженные записи"));
            foreach(var fault in r.Faults){lines.Add(fault.Module+" · "+fault.Code+" · "+Status(fault.State,ru));lines.Add(fault.Description);lines.Add("");}
            if(r.Faults.Count==0)lines.Add(T("No structured fault records available in this report. This does not establish that the vehicle is fault-free.","В отчёте нет доступных структурированных записей ошибок. Это не подтверждает исправность автомобиля."));
            lines.AddRange(r.Notes);
            lines.Add("");lines.Add(T("Next steps","Дальнейшие действия"));
            lines.Add(T("Investigate active faults and repeat unavailable checks. Do not replace parts based on a code alone. Full original data are available in the separate technical export.","Проверьте причины активных ошибок и повторите недоступные проверки. Не заменяйте детали только по коду ошибки. Полные исходные данные доступны в отдельном техническом экспорте."));
            return string.Join("\n",lines);
        }
    }
}
#endif
