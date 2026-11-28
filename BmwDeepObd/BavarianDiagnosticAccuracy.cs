#if BAVARIAN_USB_BASELINE
using System;
using System.Collections.Generic;
using System.Linq;
namespace BmwDeepObd
{
    internal static class BavarianDiagnosticAccuracy
    {
        internal static bool SameIdentity(string a,string b)=>a!=null&&b!=null&&a.Length==64&&b.Length==64&&a.All(Uri.IsHexDigit)&&b.All(Uri.IsHexDigit)&&string.Equals(a,b,StringComparison.OrdinalIgnoreCase);
        // Only a limited E60 equipment dictionary; FA is not evidence of present-day installation.
        // Reference: RealOEM E60 option explorer and BMW 2005 equipment lists.
        private static readonly Dictionary<string,(string En,string Ru)> Options=new(StringComparer.Ordinal)
        {
            ["200"]=("Diesel particulate filter","Сажевый фильтр"),
            ["205"]=("Automatic gearbox","Автоматическая коробка"),
            ["217"]=("Active steering","Активное рулевое управление"),
            ["229"]=("Dynamic Drive","Dynamic Drive"),
            ["249"]=("Multifunction steering wheel","Мультируль"),
            ["494"]=("Heated front seats","Подогрев передних сидений"),
            ["508"]=("Park distance sensors","Парктроники"),
            ["522"]=("Xenon headlamps","Ксеноновые фары"),
            ["524"]=("Adaptive headlamps","Адаптивные фары"),
            ["534"]=("Automatic climate control","Автоматический климат-контроль"),
            ["609"]=("Professional navigation","Навигация Professional"),
            ["610"]=("Head-up display","Проекционный дисплей"),
            ["620"]=("Voice control","Голосовое управление"),
            ["644"]=("Bluetooth phone preparation","Подготовка телефона Bluetooth"),
            ["672"]=("CD changer","CD-чейнджер"),
            ["676"]=("HiFi audio","Аудиосистема HiFi"),
            ["677"]=("Professional HiFi / Logic 7","Аудиосистема Professional / Logic 7"),
            ["710"]=("M steering wheel","Руль M"),
            ["775"]=("Anthracite headliner","Антрацитовая обивка потолка")
        };
        internal static string OptionLabel(string code,bool ru)=>code!=null&&Options.TryGetValue(code,out var label)?ru?label.Ru:label.En:ru?"Название не подтверждено":"Description not verified";
        internal static bool ValidNumeric(string value,string actualUnit,string requiredUnit,double min,double max,out double number)
        {
            number=0;
            return actualUnit==requiredUnit&&double.TryParse(value,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out number)&&double.IsFinite(number)&&number>=min&&number<=max;
        }
    }
}
#endif
