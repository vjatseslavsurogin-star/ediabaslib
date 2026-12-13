#if BAVARIAN_USB_BASELINE
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
namespace BmwDeepObd
{
    internal static class BavarianUnifiedCatalog
    {
        internal sealed record Signal(string Id,string Group,string Job,string En,string Ru,string Field,string UnitField,string[] Units,bool Binary=false,bool NonNegative=false);
        internal const string Dde="d_motor.grp",Egs="d_egs.grp",Dsc="d_dsc.grp",Climate="d_klima.grp",Pdc="d_pdc.grp",Lm="d_lm.grp";
        internal const string Injectors="STATUS_LAUFUNRUHE_LLR_MENGE";
        private static Signal Old(string group,string job,string en,string ru,string id=null)=>new Signal(id??job,group,job,en,ru,null,null,null);
        private static Signal Field(string id,string group,string job,string field,string unit,string en,string ru,string units,bool nonNegative=false)=>new Signal(id,group,job,en,ru,field,unit,units.Split('|'),false,nonNegative);
        private static Signal Bit(string id,string group,string job,string field,string en,string ru,string unit=null)=>new Signal(id,group,job,en,ru,field,unit,new[]{"","-"},true,true);
        private const string Temp="deg C|Grad C|Grad Celsius|°C|C";
        private static Signal DdeField(string job,string en,string ru,string units)=>Field(job,Dde,job,"STAT_"+job.Substring(7)+"_WERT","STAT_"+job.Substring(7)+"_EINH",en,ru,units);
        internal static readonly Signal[] All={
            // Battery data is opt-in in the shared parameter picker; existing default order retained below.
            Old(Dde,"STATUS_MOTORDREHZAHL","Engine speed","Обороты двигателя"),
            Old(Dde,"STATUS_KUEHLMITTELTEMPERATUR","Coolant","Температура ОЖ"),
            Old(Dde,"STATUS_LADEDRUCK_IST","Boost actual (abs.)","Наддув · факт (абс.)"),
            Old(Dde,"STATUS_LADEDRUCK_SOLL","Boost target (abs.)","Наддув · цель (абс.)"),
            Old(Dde,"STATUS_RAILDRUCK_IST","Rail actual","Давление топлива · факт"),
            Old(Dde,"STATUS_RAILDRUCK_SOLL","Rail target","Давление топлива · цель"),
            Old(Dde,"STATUS_UBATT","Supply voltage","Напряжение DDE"),
            Old(Egs,"STATUS_GETRIEBETEMPERATUR","Transmission oil temperature","Температура масла АКПП"),
            Old(Egs,"STATUS_ISTGANG","Reported gear","Текущая передача"),
            Old(Dde,Injectors,"Cylinder corrections","Коррекции форсунок"),
            Old(Dde,"STATUS_LUFTMASSE_IST","Air mass actual","Расход воздуха · факт"),
            Old(Dde,"STATUS_LUFTMASSE_SOLL","Air mass target","Расход воздуха · цель"),
            Old(Dde,"STATUS_ATMOSPHAERENDRUCK","Ambient pressure","Атмосферное давление"),
            Old(Dde,"STATUS_ANSAUGLUFTTEMPERATUR","Intake air temperature","Температура впуска"),
            Old(Dde,"STATUS_KRAFTSTOFFTEMPERATUR","Fuel temperature","Температура топлива"),
            Old(Dde,"STATUS_PWG_POTI_1","Pedal sensor 1","Датчик педали 1"),
            DdeField("STATUS_LADELUFTTEMPERATUR","Charge air temperature","Температура наддувочного воздуха",Temp),
            DdeField("STATUS_ABGASTEMPERATUR_CSF","Particle filter exhaust temperature","Температура выхлопа DPF",Temp),
            DdeField("STATUS_ABGASTEMPERATUR_KAT","Catalyst exhaust temperature","Температура выхлопа катализатора",Temp),
            DdeField("STATUS_DIFFERENZDRUCK_CSF","Particle filter differential pressure","Перепад давления DPF","hPa|mbar|bar|kPa|Pa"),
            Bit("REGEN_REQUEST",Dde,"STATUS_REGENERATION_CSF","STAT_REGENERATION_ANGEFORDERT_WERT","Regeneration request (0/1)","Запрос регенерации (0/1)","STAT_REGENERATION_ANGEFORDERT_EINH"),
            Bit("REGEN_RUNNING",Dde,"STATUS_REGENERATION_CSF","STAT_REGENERATION_LAEUFT_WERT","Regeneration running (0/1)","Регенерация выполняется (0/1)","STAT_REGENERATION_LAEUFT_EINH"),
            Bit("REGEN_BLOCKED",Dde,"STATUS_REGENERATION_CSF","STAT_REGENERATION_GESPERRT_WERT","Regeneration inhibited (0/1)","Блокировка регенерации (0/1)","STAT_REGENERATION_GESPERRT_EINH"),
            Old(Egs,"STATUS_WH_POSITION","Selector position","Положение селектора"),
            Old(Egs,"STATUS_GETRIEBEPOSITION","Transmission position","Положение коробки"),
            Old(Egs,"STATUS_TURBINENDREHZAHL","Turbine speed","Обороты турбинного вала"),
            Old(Egs,"STATUS_MOTORDREHZAHL","Engine speed reported by EGS","Обороты двигателя по АКПП","EGS_RPM"),
            Old(Egs,"STATUS_WK","Converter clutch","Муфта гидротрансформатора"),
            Old(Egs,"STATUS_ABTRIEBSDREHZAHL","Output shaft speed","Обороты выходного вала"),
            Old(Egs,"STATUS_FAHRPEDALWINKEL","Accelerator position","Педаль акселератора"),
            Old(Egs,"STATUS_MOTORISTMOMENT","Engine torque actual (EGS)","Момент двигателя · факт (АКПП)"),
            Old(Egs,"STATUS_MOTORSOLLMOMENT","Engine torque target (EGS)","Момент двигателя · цель (АКПП)"),
            Old(Egs,"STATUS_BATTERIESPANNUNG","Transmission supply voltage","Напряжение АКПП"),
            Field("WHEEL_FL",Dsc,"STATUS_RADGESCHWINDIGKEIT","STAT_RAD_GESCHW_VL_WERT","STAT_RAD_GESCHW_EINH","Front left wheel speed","Скорость переднего левого колеса","km/h",true),
            Field("WHEEL_FR",Dsc,"STATUS_RADGESCHWINDIGKEIT","STAT_RAD_GESCHW_VR_WERT","STAT_RAD_GESCHW_EINH","Front right wheel speed","Скорость переднего правого колеса","km/h",true),
            Field("WHEEL_RL",Dsc,"STATUS_RADGESCHWINDIGKEIT","STAT_RAD_GESCHW_HL_WERT","STAT_RAD_GESCHW_EINH","Rear left wheel speed","Скорость заднего левого колеса","km/h",true),
            Field("WHEEL_RR",Dsc,"STATUS_RADGESCHWINDIGKEIT","STAT_RAD_GESCHW_HR_WERT","STAT_RAD_GESCHW_EINH","Rear right wheel speed","Скорость заднего правого колеса","km/h",true),
            Field("VEHICLE_SPEED",Dsc,"STATUS_RADGESCHWINDIGKEIT","STAT_RAD_GESCHW_REF_WERT","STAT_RAD_GESCHW_EINH","Vehicle reference speed","Опорная скорость автомобиля","km/h",true),
            Field("STEERING_ANGLE",Dsc,"STATUS_ANALOG","STAT_SUMMEN_LENKWINKEL_WERT_AFS","STAT_SUMMEN_LENKWINKEL_AFS_EINH","Combined steering angle (AFS)","Суммарный угол руля (AFS)","Winkelgrad|Grad|°"),
            Field("BRAKE_PRESSURE",Dsc,"STATUS_ANALOG","STAT_DRUCK_WERT","STAT_DRUCK_EINH","Brake pressure","Давление тормозной системы","bar"),
            Field("CABIN_TEMP",Climate,"STATUS_ANALOGEINGAENGE","STAT_TINNEN_WERT","STAT_TINNEN_EINH","Cabin temperature","Температура салона",Temp),
            Field("EVAP_TEMP",Climate,"STATUS_ANALOGEINGAENGE","STAT_TEMP_VERDAMFER_WERT","STAT_TEMP_VERDAMFER_EINH","Evaporator temperature","Температура испарителя",Temp),
            Field("AC_PRESSURE",Climate,"STATUS_ANALOGEINGAENGE","STAT_DRUCKSENSOR_WERT","STAT_DRUCKSENSOR_EINH","Climate pressure sensor","Давление кондиционера","bar",true),
            Field("HEATER_LEFT",Climate,"STATUS_ANALOGEINGAENGE","STAT_WT_LI_WERT","STAT_WT_LI_EINH","Left heater temperature","Температура отопителя слева",Temp),
            Field("HEATER_RIGHT",Climate,"STATUS_ANALOGEINGAENGE","STAT_WT_RE_WERT","STAT_WT_RE_EINH","Right heater temperature","Температура отопителя справа",Temp),
            Field("PDC_FL",Pdc,"STATUS_ABSTAND","STAT_VL_WERT","STAT_VL_EINH","PDC front left raw","Парктроник передний левый · ECU","cm|mm|m",true),
            Field("PDC_FML",Pdc,"STATUS_ABSTAND","STAT_VML_WERT","STAT_VML_EINH","PDC front middle left raw","Парктроник передний средний левый · ECU","cm|mm|m",true),
            Field("PDC_FMR",Pdc,"STATUS_ABSTAND","STAT_VMR_WERT","STAT_VMR_EINH","PDC front middle right raw","Парктроник передний средний правый · ECU","cm|mm|m",true),
            Field("PDC_FR",Pdc,"STATUS_ABSTAND","STAT_VR_WERT","STAT_VR_EINH","PDC front right raw","Парктроник передний правый · ECU","cm|mm|m",true),
            Field("PDC_RL",Pdc,"STATUS_ABSTAND","STAT_HL_WERT","STAT_HL_EINH","PDC rear left raw","Парктроник задний левый · ECU","cm|mm|m",true),
            Field("PDC_RML",Pdc,"STATUS_ABSTAND","STAT_HML_WERT","STAT_HML_EINH","PDC rear middle left raw","Парктроник задний средний левый · ECU","cm|mm|m",true),
            Field("PDC_RMR",Pdc,"STATUS_ABSTAND","STAT_HMR_WERT","STAT_HMR_EINH","PDC rear middle right raw","Парктроник задний средний правый · ECU","cm|mm|m",true),
            Field("PDC_RR",Pdc,"STATUS_ABSTAND","STAT_HR_WERT","STAT_HR_EINH","PDC rear right raw","Парктроник задний правый · ECU","cm|mm|m",true),
            Bit("LOW_BEAM_L",Lm,"STATUS_LAMPEN_DEFEKTE","STAT_AL_LINKS_DEFEKT","Left low beam fault bit","Ближний свет слева · бит ошибки"),
            Bit("LOW_BEAM_R",Lm,"STATUS_LAMPEN_DEFEKTE","STAT_AL_RECHTS_DEFEKT","Right low beam fault bit","Ближний свет справа · бит ошибки"),
            Bit("HIGH_BEAM_L",Lm,"STATUS_LAMPEN_DEFEKTE","STAT_FL_LINKS_DEFEKT","Left high beam fault bit","Дальний свет слева · бит ошибки"),
            Bit("HIGH_BEAM_R",Lm,"STATUS_LAMPEN_DEFEKTE","STAT_FL_RECHTS_DEFEKT","Right high beam fault bit","Дальний свет справа · бит ошибки"),
            Bit("BRAKE_LAMP_L",Lm,"STATUS_LAMPEN_DEFEKTE","STAT_BREMSLICHT_LINKS_DEFEKT","Left brake lamp fault bit","Стоп-сигнал слева · бит ошибки"),
            Bit("BRAKE_LAMP_R",Lm,"STATUS_LAMPEN_DEFEKTE","STAT_BREMSLICHT_RECHTS_DEFEKT","Right brake lamp fault bit","Стоп-сигнал справа · бит ошибки"),
            Bit("BRAKE_LAMP_C",Lm,"STATUS_LAMPEN_DEFEKTE","STAT_BREMSLICHT_MITTE_DEFEKT","Center brake lamp fault bit","Центральный стоп-сигнал · бит ошибки"),
            Field("IBS_CURRENT",Dde,BavarianBatteryProfile.BlockJob,BavarianBatteryProfile.Current,null,"Battery current · signed ECU value","Ток АКБ · знак ECU","A"),
            Field("IBS_TEMP",Dde,BavarianBatteryProfile.BlockJob,BavarianBatteryProfile.Temperature,null,"Battery temperature","Температура АКБ",Temp),
            Field("IBS_VOLTAGE",Dde,BavarianBatteryProfile.BlockJob,BavarianBatteryProfile.Voltage,null,"IBS voltage","Напряжение IBS","V"),
            Field("BATTERY_SOC",Dde,"STATUS_SYSTEMCHECK_PM_INFO_2","STAT_LADUNGSZUSTAND_AKTUELL_WERT","STAT_LADUNGSZUSTAND_AKTUELL_EINH","Battery state of charge","Заряд АКБ","%",true),
            Field("BATTERY_CHARGE",Dde,"STATUS_SYSTEMCHECK_PM_INFO_2","STAT_Q_SOC_AKTUELL_WERT","STAT_Q_SOC_AKTUELL_EINH","ECU calculated charge","Расчётный заряд АКБ","Ah",true),
            Field("BATTERY_CAPACITY",Dde,"STATUS_SYSTEMCHECK_PM_INFO_2","STAT_BATTERIE_KAPAZITAET_WERT","STAT_BATTERIE_KAPAZITAET_EINH","Rated battery capacity · ECU","Номинальная ёмкость АКБ · ECU","Ah",true),
            Field("BATTERY_SOH_RAW",Dde,"STATUS_SYSTEMCHECK_PM_INFO_2","STAT_SOH_WERT","STAT_SOH_EINH","Signed DDE SOH indicator","SOH · исходный показатель DDE","%")
        };
        internal static string[] Default=>All.Take(10).Select(x=>x.Id).ToArray();
        internal static string Label(string id,bool ru){var s=All.FirstOrDefault(x=>x.Id==id);return s==null?null:ru?s.Ru:s.En;}
        internal static bool Supports(string group,string variant)=>group switch {
            Dde=>variant=="d50m57e0.prg",Egs=>variant=="gs19a.prg",
            Dsc=>variant=="dsc_60.prg"||variant=="dsc_60pp.prg",
            Climate=>variant=="ihka60.prg"||variant=="ihka60_2.prg",
            Pdc=>variant=="pdc_e65.prg"||variant=="pdc_65_2.prg",
            Lm=>variant=="lm_60.prg"||variant=="lm_ahl.prg",
            _=>false};
        internal static Signal[] Selection(IEnumerable<string> ids)
        {
            var set=(ids??Array.Empty<string>()).ToHashSet(StringComparer.Ordinal);
            return All.Where(x=>set.Contains(x.Id)).ToArray();
        }
        internal static Signal[] WithPrerequisites(Signal[] selected)
        {
            var ids=selected.Select(x=>x.Id).ToHashSet(StringComparer.Ordinal);
            if(ids.Contains(Injectors)){ids.Add("STATUS_MOTORDREHZAHL");ids.Add("STATUS_KUEHLMITTELTEMPERATUR");}
            return Selection(ids);
        }
        internal static bool Successful(IEnumerable<Dictionary<string,string>> rows)
        {
            if(rows==null)return false;
            var statuses=rows.Where(x=>x!=null&&x.ContainsKey("JOB_STATUS")).Select(x=>x["JOB_STATUS"]).ToArray();
            return statuses.Length>0&&statuses.All(s=>string.Equals(s,"OKAY",StringComparison.OrdinalIgnoreCase));
        }
        internal static (double Value,string Unit)? ReadField(Signal s,List<Dictionary<string,string>> rows)
        {
            if(s==null||s.Field==null||!Successful(rows))return null;
            if(s.Job==BavarianBatteryProfile.BlockJob)return BavarianBatteryProfile.Measured(s.Field,rows);
            string Single(string field)
            {
                if(field==null)return "";
                var v=rows.Where(x=>x!=null&&x.ContainsKey(field)).Select(x=>x[field]?.Trim()).Distinct(StringComparer.Ordinal).ToArray();
                return v.Length==1?v[0]:null;
            }
            string value=Single(s.Field),unit=Single(s.UnitField);
            if(unit==null||!s.Units.Contains(unit)||!double.TryParse(value,NumberStyles.Float,CultureInfo.InvariantCulture,out double n)||!double.IsFinite(n)||s.NonNegative&&n<0||s.Binary&&n!=0&&n!=1)return null;
            if(s.Id=="BATTERY_SOC"&&n>100||s.Id=="BATTERY_CHARGE"&&n>1188||s.Id=="BATTERY_CAPACITY"&&(n<1||n>255)||s.Id=="BATTERY_SOH_RAW"&&(n< -100||n>161.12))return null;
            return (n,unit);
        }
    }
    internal static class BavarianVehicleSummary
    {
        internal sealed record State(int Active,int Stored,int Other,int Unconfirmed,int Read,int Total);
        internal static State Summarize(BavarianScanSnapshot snapshot,params string[] modules)
        {
            int active=0,stored=0,other=0,unconfirmed=0,read=0;
            foreach(string module in modules.Distinct(StringComparer.Ordinal))
            {
                var found=snapshot?.Groups?.Where(x=>x!=null&&x.Module==module).ToArray();
                var g=found?.Length==1?found[0]:null;
                if(g?.Read!=true){unconfirmed++;continue;}
                read++;
                if(g.Comparable!=true||g.States==null)unconfirmed++;
                foreach(var value in g.States?.Values??Enumerable.Empty<string>())
                {
                    if(value=="35")active++;else if(value=="33")stored++;else if(value!="32")other++;
                }
                if(g.States==null)other+=g.Codes?.Distinct(StringComparer.OrdinalIgnoreCase).Count()??0;
            }
            return new State(active,stored,other,unconfirmed,read,modules.Distinct(StringComparer.Ordinal).Count());
        }
    }
}
#endif
