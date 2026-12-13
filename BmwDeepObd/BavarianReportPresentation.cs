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
        internal sealed record Report(string Date,string Title,bool Partial,string Vin,string Coverage,string Records,List<Fault> Faults,List<string> Notes,string Profile,List<string> Measurements,bool IsScan);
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
            string vin=null,coverage=null,records=null,module=null,variant=null,profile="—";bool details=false;
            string kind=(lines.Skip(1).FirstOrDefault()??"").Replace(" · INCOMPLETE","").Trim().ToLowerInvariant();
            var measurements=new List<string>();var knownModules=BavarianScanCatalog.DiscoveryGroups.Select(BavarianScanCatalog.Module).ToHashSet(StringComparer.Ordinal);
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
                if(line.Length==0){Flush();continue;}
                if(line=="Vehicle profile: BMW E60 (selected)")profile=T("BMW E60 · selected profile","BMW E60 · выбранный профиль");
                if(line.StartsWith("VIN: ")&&vin==null)vin=line.Substring(5);
                if(line.StartsWith("Groups read: ")||line.StartsWith("Групп прочитано: "))coverage=line.Substring(line.IndexOf(':')+1).Trim();
                if(line.StartsWith("Recognized fault records: ")||line.StartsWith("Распознанные записи: "))records=line.Substring(line.IndexOf(':')+1).Trim();
                int sep=line.IndexOf(" ·",StringComparison.Ordinal);
                if(sep>0&&knownModules.Contains(line.Substring(0,sep)))
                {
                    string suffix=line.Substring(sep+2).Trim();
                    if(suffix.EndsWith(".prg",StringComparison.OrdinalIgnoreCase)||suffix=="not read"||suffix.Length==0)
                    {
                        Flush();module=line.Substring(0,sep);variant=suffix;details=false;
                        if(variant=="not read")notes.Add(module+" · "+T("Not read","Не прочитан"));continue;
                    }
                }
                if(kind=="maintenance mileage")
                {
                    foreach(var label in new[]{"DDE","KOMBI RAM","KOMBI EEPROM","KOMBI CAS"})
                        if(line.StartsWith(label+": ",StringComparison.Ordinal)&&BavarianUsability.MileageKm(line.Substring(label.Length+2)) is double km)
                            measurements.Add((label=="KOMBI CAS"?T("CAS value from KOMBI","CAS по данным панели приборов"):label)+": "+km.ToString("#,0",CultureInfo.InvariantCulture).Replace(","," ")+T(" km"," км"));
                }
                if(kind=="maintenance battery"||kind=="maintenance battery_read")
                {
                    void ReadValue(string prefix,string label,string unit,double min,double max)
                    {
                        if(!line.StartsWith(prefix,StringComparison.Ordinal))return;
                        var parts=line.Substring(prefix.Length).Trim().Split(' ',StringSplitOptions.RemoveEmptyEntries);
                        if(parts.Length==2&&parts[1]==unit&&double.TryParse(parts[0],NumberStyles.Float,CultureInfo.InvariantCulture,out double n)&&double.IsFinite(n)&&n>=min&&n<=max)
                            measurements.Add(label+": "+BavarianCompactPresentation.Number(parts[0]+" "+unit));
                    }
                    ReadValue("SOC: ",T("State of charge","Уровень заряда"),"%",0,100);
                    foreach(var prefix in new[]{"Capacity: ","Ёмкость: "})ReadValue(prefix,T("Nominal capacity","Номинальная ёмкость"),"Ah",1,255);
                    foreach(var prefix in new[]{"DDE voltage: ","Напряжение DDE: "})ReadValue(prefix,T("Voltage · DDE","Напряжение · DDE"),"V",0.1,30);
                    ReadValue("IBS voltage: ",T("IBS voltage","Напряжение IBS"),"V",6,22.384);
                    ReadValue("IBS current: ",T("IBS current · signed","Ток IBS · знак ECU"),"A",-200,800.1);
                    ReadValue("IBS temperature: ",T("Battery temperature","Температура АКБ"),"°C",-50,100);
                    ReadValue("IBS power: ",T("IBS power · signed","Мощность IBS · знак ECU"),"W",-5000,18000);
                    ReadValue("STAT_Q_SOC_AKTUELL: ",T("Calculated charge","Расчётный заряд"),"Ah",0,1188);
                    foreach(var prefix in new[]{"STAT_SOH (raw; interpretation unverified): ","STAT_SOH (исходное; интерпретация не подтверждена): "})ReadValue(prefix,T("SOH raw · not remaining health","SOH · не остаточный ресурс"),"%",-100,161.12);
                }
                if(kind=="maintenance cbs"&&line.Contains("RMMI_BOS_")&&line.Contains(" · "))
                {
                    var parts=line.Split(" · ");var fields=new Dictionary<string,string>(StringComparer.Ordinal);
                    foreach(var part in parts.Skip(1)){int index=part.IndexOf(": ",StringComparison.Ordinal);if(index>0)fields[part.Substring(0,index)]=part.Substring(index+2);}
                    if(fields.Count>0)measurements.Add(BavarianCbsPresentation.Label(parts[0],ru)+(module==null?"":" · "+module)+": "+BavarianCompactPresentation.Cbs(BavarianCbsPresentation.Value(fields,ru),ru));
                }
                if(line.StartsWith("Unverified fault-memory layout")&&module!=null)notes.Add(module+" · "+T("Fault memory format unverified","Формат памяти ошибок не подтверждён"));
                if(line.StartsWith("Read failed:")&&module!=null)notes.Add(module+" · "+T("Read failed","Ошибка чтения"));
                if(line=="RAW RESPONSE"||line.StartsWith("DETAIL ")){Flush();details=true;continue;}
                if(details)continue;
                int colon=line.IndexOf(": ",StringComparison.Ordinal);
                if(colon>0&&line.StartsWith("F_",StringComparison.Ordinal))
                {
                    string key=line.Substring(0,colon);

                    if((key=="F_HEX_CODE"||key=="F_ORT_NR")&&row.ContainsKey(key))Flush();
                    row[key]=line.Substring(colon+2);
                }
                else if(line.Length>=4&&line.Length<=6&&line.All(Uri.IsHexDigit))Flush();
            }
            Flush();
            return new Report(date,title,partial,BavarianScanSnapshot.ValidVin(vin)?BavarianUsability.MaskVin(vin):"—",coverage??"—",records??"—",faults.OrderBy(x=>x.State=="35"?0:x.State=="33"?1:2).ToList(),notes.Distinct().ToList(),profile,measurements.Distinct().ToList(),coverage!=null||records!=null);
        }
        internal static string Status(string state,bool ru)=>state=="35"?(ru?"Активная":"Active"):state=="33"?(ru?"Сохранённая":"Stored"):state=="32"?(ru?"Не возникала":"Not occurred"):(ru?"Статус неизвестен":"Status unknown");
        internal static string MissingGroups(string coverage)
        {
            var p=(coverage??"").Split('/');
            return p.Length==2&&int.TryParse(p[0],out int read)&&int.TryParse(p[1],out int total)&&read>=0&&total>=read?(total-read).ToString(CultureInfo.InvariantCulture):"—";
        }
        internal static string[] Body(Report r,bool ru)
        {
            string T(string en,string text)=>ru?text:en;var lines=new List<string>();
            if(r.IsScan||r.Faults.Count>0)
            {
                lines.Add(T("Fault records","Обнаруженные записи"));
                foreach(var fault in r.Faults){lines.Add(fault.Module+" · "+fault.Code+" · "+Status(fault.State,ru));lines.Add(fault.Description);lines.Add("");}
                if(r.Faults.Count==0)lines.Add(T("No structured fault records available. This does not establish that the vehicle is fault-free.","Нет доступных структурированных записей ошибок. Это не подтверждает исправность автомобиля."));
                if(int.TryParse(r.Records,out int expected)&&expected!=r.Faults.Count(x=>x.State!="32"))lines.Add(T("The saved count differs from the records decoded in this summary. See original export.","Число записей в исходном отчёте отличается от числа распознанных в сводке. См. исходный экспорт."));
            }
            if(!r.IsScan||r.Measurements.Count>0)
            {
                lines.Add(T("Reported readings","Сохранённые показания"));
                lines.AddRange(r.Measurements);
                if(r.Measurements.Count==0)lines.Add(T("Readable values not available in this report format. See technical details.","В этом формате отчёта нет доступных показаний для сводки. См. технические подробности."));
                if(r.Measurements.Any(x=>x.StartsWith("KOMBI")||x.StartsWith("DDE")))lines.Add(T("Matching mileage readings do not establish authenticity.","Совпадение пробегов не доказывает подлинность."));
            }
            if(r.Notes.Count>0){lines.Add("");lines.Add(T("Reading coverage","Охват проверки"));lines.AddRange(r.Notes);}
            lines.Add("");lines.Add(T("Next steps","Дальнейшие действия"));
            lines.Add(r.IsScan?T("Investigate active faults and repeat unavailable checks. Do not replace parts based on a code alone.","Проверьте причины активных ошибок и повторите недоступные проверки. Не заменяйте детали только по коду ошибки."):T("Review available readings in context; repeat unavailable checks if necessary.","Оцените доступные показания с учётом условий измерения; при необходимости повторите недоступные проверки."));
            lines.Add(T("Original data are available in the separate technical export.","Исходные данные доступны в отдельном техническом экспорте."));
            return lines.ToArray();
        }
        internal static string Friendly(string raw,bool ru)
        {
            string T(string en,string text)=>ru?text:en;var r=Parse(raw,ru);
            var lines=new List<string>{r.Title,r.Date,r.Profile,T("Vehicle VIN: ","VIN автомобиля: ")+r.Vin};
            if(r.IsScan){lines.Add(T("Groups read: ","Групп прочитано: ")+r.Coverage);lines.Add(T("Recognized fault records: ","Распознанные записи: ")+r.Records);}
            if(r.Partial)lines.Add(T("Partial check","Частичная проверка"));lines.Add("");lines.AddRange(Body(r,ru));return string.Join("\n",lines);
        }
    }
}
#endif
