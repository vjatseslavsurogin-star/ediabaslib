#if BAVARIAN_USB_BASELINE
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Android.Content;
using Android.OS;
using Android.Views;
using Android.Widget;
using Android.Hardware.Usb;
using EdiabasLib;
namespace BmwDeepObd
{
    public partial class BavarianVehicleActivity
    {
        private string _maintenanceMode,_maintenanceIdentity,_maintenanceDevice;
        private long _maintenanceReadAt;
        private Button _maintenanceRead,_maintenanceWrite,_maintenanceStop;
        private LinearLayout _maintenanceCards;
        private static bool IsMaintenanceMode(string mode)=>mode=="battery"||mode=="battery_read"||mode=="cbs"||mode=="ima"||mode=="mileage"||mode=="glow"||mode=="ecu_info";
        private void CreateMaintenance(string mode)
        {
            if(mode=="battery_read")mode="battery"; // unified screen; explicit write confirmation and gates unchanged
            _maintenanceMode=mode;SupportActionBar?.Hide();
            BavarianUi.Shell(this,mode=="battery"||mode=="battery_read"||mode=="cbs"||mode=="ima"?3:1,_ru,i=>{if(_busy){_output.Text=T("Stop the request first.","Сначала остановите запрос.");return;}BavarianUi.NavigateHome(this,i);},out _body);
            AddText(mode switch {"battery" or "battery_read"=>T("Battery management","Аккумулятор"),"cbs"=>T("CBS service","Сервис CBS"),"ima"=>T("Injector codes","Коды форсунок"),"mileage"=>T("Mileage check","Проверка пробега"),"glow"=>T("Glow system","Свечи накаливания"),_=>T("ECU information","Информация ECU")},26);
            AddText(mode=="battery_read"?T("DDE 5.0 · IBS · read-only battery diagnostics.","DDE 5.0 · IBS · диагностика АКБ без записи."):mode=="battery"?T("DDE 5.0 · IBS · replacement history. Registration only for a newly installed battery of unchanged type and capacity.","DDE 5.0 · IBS · история замен. Регистрация только нового АКБ прежнего типа и ёмкости."):T("Read-only · approved ECU variants. Park safely, ignition on.","Только чтение · подтверждённые варианты ECU. Стоянка, зажигание включено."),14);
            _state=AddText("",14);
            _maintenanceRead=AddButton(mode=="battery_read"||mode=="battery"?T("Read battery status","Прочитать состояние АКБ"):T("Read data","Прочитать данные"),async(s,e)=>await MaintenanceAsync(false));BavarianUi.Style(_maintenanceRead,true);
            if(mode=="mileage")AddText(T("Mileage records may be synchronized or stored with offsets. Matching values do not prove authenticity.","Пробеги могут синхронизироваться или храниться со смещением. Совпадение не доказывает подлинность."),13);
            _maintenanceStop=AddButton(T("Stop request","Остановить запрос"),(s,e)=>_cancel?.Cancel());
            if(mode=="battery_read"||mode=="battery"||mode=="cbs"){_maintenanceCards=new LinearLayout(this){Orientation=Orientation.Vertical};_body.AddView(_maintenanceCards);}
            if(mode=="battery")
            {
                AddText(T("Service operations","Сервисные операции"),16);
                _maintenanceWrite=AddButton(T("Register new battery","Зарегистрировать новый АКБ"),(s,e)=>ConfirmBattery());
                AddText(T("Registration does not change battery coding. Current and AGM type are not available in this profile. SOH is the ECU's raw estimate, not a capacity test.","Регистрация не меняет кодировку АКБ. Ток и тип AGM недоступны в этом профиле. SOH — оценка ECU, не измерение фактической ёмкости."),13);
            }
            _output=AddText(T("No readings yet.","Данные ещё не прочитаны."),15);
            if(_maintenanceCards!=null){_output.Visibility=ViewStates.Gone;AddButton(T("Technical details / hide","Технические данные / скрыть"),(s,e)=>_output.Visibility=_output.Visibility==ViewStates.Visible?ViewStates.Gone:ViewStates.Visible);}
            AddButton(T("Share developer report","Поделиться инженерным отчётом"),(s,e)=>ShareReport());
            _poll=new Java.Lang.Runnable(()=>{if(!_visible)return;RefreshMaintenance();_handler.PostDelayed(_poll,1000);});
            RefreshMaintenance();
        }
        private string IbsCounterLabel(string key)
        {
            string name=key.Replace("STAT_IBS_FEHLERZAEHLER_","").Replace("STAT_KTIBS_FEHLERZAEHLER_","").Replace("STAT_KTBS_FEHLERZAEHLER_","").Replace("_WERT","");
            string label=name switch {
                "BSD_PARITY"=>T("Communication: BSD parity","Связь: чётность BSD"),
                "BSD_ERWEITERT"=>T("Communication: extended BSD","Связь: расширенный BSD"),
                "BSD"=>T("Communication: BSD","Связь: BSD"),
                "EBSD_CHECKSUMME"=>T("Communication: EBSD checksum","Связь: контрольная сумма EBSD"),
                "WATCHDOG_RESET"=>T("Power: watchdog resets","Питание: сбросы Watchdog"),
                "POWER_ON_RESET"=>T("Power: power-on resets","Питание: сбросы при включении"),
                "DOWNLOAD_CHECKSUMME"=>T("Memory: download checksum","Память: контрольная сумма загрузки"),
                "EEPROM_DIAGNOSE"=>T("Memory: EEPROM diagnosis","Память: диагностика EEPROM"),
                "RAM_DIAGNOSE"=>T("Memory: RAM diagnosis","Память: диагностика RAM"),
                "PROM_DIAGNOSE"=>T("Memory: PROM diagnosis","Память: диагностика PROM"),
                "I2C_NAC_DIAGNOSE"=>T("Internal: I²C NAC","Внутренняя диагностика: I²C NAC"),
                "I2C_BUS_COLLISION"=>T("Internal: I²C collisions","Внутренняя диагностика: коллизии I²C"),
                _=>name.Replace("_"," ")};
            return label+(key.StartsWith("STAT_KTIBS_")?" (KTIBS)":key.StartsWith("STAT_KTBS_")?" (KTBS)":"");
        }
        private void RefreshMaintenance()
        {
            if(_state==null||IsFinishing||IsDestroyed)return;
            bool ready=false,usb=false;
            try
            {
                var m=Manager;var d=GetDevice(m);ready=Ready(m,d);usb=ready&&!d.Bluetooth;
                if(!ready||d.DeviceName!=_maintenanceDevice){_maintenanceIdentity=null;_maintenanceReadAt=0;}
                if(_busy&&(!ready||d.DeviceName!=_activeDevice))_cancel?.Cancel();
            }
            catch(Exception){_maintenanceIdentity=null;_maintenanceReadAt=0;_cancel?.Cancel();}
            _state.Text=_busy?T("● Reading / request running","● Выполняется запрос"):ready?usb?T("● Adapter connected","● Адаптер подключён"):T("● Bluetooth selected · experimental","● Bluetooth выбран · тест"):T("○ Not connected · Home","○ Нет подключения · Главная");
            _state.SetTextColor(_busy?BavarianUi.Blue:ready?BavarianUi.Warning:BavarianUi.Muted);
            _maintenanceRead.Enabled=ready&&!_busy;_maintenanceStop.Visibility=_busy?ViewStates.Visible:ViewStates.Gone;
            if(_maintenanceWrite!=null)_maintenanceWrite.Enabled=usb&&!_busy&&_maintenanceIdentity!=null&&SystemClock.ElapsedRealtime()-_maintenanceReadAt<120000;
        }
        private void ConfirmBattery()
        {
            if(_busy||_maintenanceWrite==null||!_maintenanceWrite.Enabled)return;
            new AndroidX.AppCompat.App.AlertDialog.Builder(this).SetTitle(T("Register battery replacement?","Зарегистрировать замену АКБ?"))
                .SetMessage(T("Experimental DDE 5.0 procedure. Confirm a NEW battery of the SAME coded capacity and type is physically installed. Vehicle parked, ignition on, engine stopped, stable approved power supply. This resets battery replacement history/learning. Do not register an old battery or repeat an uncertain result.","Экспериментальная процедура DDE 5.0. Подтвердите, что установлен НОВЫЙ АКБ ТОЙ ЖЕ закодированной ёмкости и типа. Машина стоит, зажигание включено, двигатель заглушён, стабильный источник питания. Операция регистрирует замену и обновляет данные энергоменеджмента. Не регистрируйте старый АКБ и не повторяйте операцию при неопределённом результате."))
                .SetNegativeButton(T("Cancel","Отмена"),(d,a)=>{})
                .SetPositiveButton(T("Confirm replacement","Подтвердить замену"),async(d,a)=>await MaintenanceAsync(true)).Show();
        }
        private async Task MaintenanceAsync(bool write)
        {
            if(_busy)return;
            UsbManager m;BavarianEndpoint d;
            try{m=Manager;d=GetDevice(m);if(!Ready(m,d))return;}
            catch(Exception ex){_output.Text=Describe(ex);return;}
            string identity=_maintenanceIdentity;
            if(write&&(_maintenanceMode!="battery"||d.Bluetooth||identity==null||d.DeviceName!=_maintenanceDevice||SystemClock.ElapsedRealtime()-_maintenanceReadAt>=120000))return;
            _maintenanceIdentity=null;_maintenanceReadAt=0;_busy=true;_activeDevice=d.DeviceName;_cancel=new CancellationTokenSource(TimeSpan.FromSeconds(90));
            var token=_cancel.Token;RefreshMaintenance();_maintenanceCards?.RemoveAllViews();_output.Text=T("Waiting for ECU…","Ожидание ECU…");
            try
            {
                var result=await Task.Run(()=>ReadMaintenance(m,d.DeviceName,_maintenanceMode,write,identity,token));
                bool saved=SaveHistory("Maintenance "+_maintenanceMode,result.Text,token.IsCancellationRequested||result.Incomplete);
                if(IsFinishing||IsDestroyed||!_visible)return;
                _output.Text=result.Text;
                RenderMaintenanceCards(result);
                _output.Visibility=write||result.Incomplete||result.Cards.Count==0?ViewStates.Visible:ViewStates.Gone;
                if(!write&&result.Identity!=null&&!result.Incomplete&&!token.IsCancellationRequested)
                {_maintenanceIdentity=result.Identity;_maintenanceDevice=d.DeviceName;_maintenanceReadAt=SystemClock.ElapsedRealtime();}
                if(!saved)
                    _output.Text+="\n"+T("Local report not saved.","Локальный отчёт не сохранён.");
            }
            catch(Exception ex)
            {
                Log("MAINTENANCE FAIL "+Describe(ex));
                if(!IsFinishing&&!IsDestroyed){_output.Visibility=ViewStates.Visible;_output.Text=(write?T("Registration not verified. Do not repeat automatically. Read battery history first.\n","Регистрация не подтверждена. Не повторяйте автоматически. Сначала прочитайте историю АКБ.\n"):"")+Describe(ex);}
            }
            finally{_cancel.Dispose();_cancel=null;_busy=false;_activeDevice=null;if(!IsFinishing&&!IsDestroyed)RefreshMaintenance();}
        }
        private sealed class MaintenanceResult
        {
            public string Text,Identity;public bool Incomplete;
            public double? Soc;
            public string BatteryIbsPart;
            public readonly List<(string Label,string Value)> IbsCounters=new List<(string,string)>();
            public readonly List<(string Label,string Value)> Cards=new List<(string,string)>();
        }
        private string DisplayMaintenanceValue(string raw)
        {
            if(string.IsNullOrEmpty(raw))return raw;
            int split=raw.IndexOf(' ');if(split<1)return raw;
            string unit=raw.Substring(split+1).Trim();
            if(!double.TryParse(raw.Substring(0,split),NumberStyles.Float,CultureInfo.InvariantCulture,out var n)||!double.IsFinite(n))return raw;
            string fmt=unit=="V"?"0.00":unit=="%"||unit=="°C"||unit=="Grad C"?"0.##":unit=="km"||unit=="rpm"?"0":null;
            return fmt==null?raw:n.ToString(fmt,CultureInfo.GetCultureInfo(_ru?"ru-RU":"en-US"))+" "+unit;
        }
        private void RenderMaintenanceCards(MaintenanceResult result)
        {
            if(_maintenanceCards==null)return;
            _maintenanceCards.RemoveAllViews();
            if(result.Incomplete||result.Cards.Count==0)_maintenanceCards.AddView(BavarianUi.Text(this,T("Partial / unavailable data. See raw report.","Неполные / недоступные данные. См. исходный отчёт."),14,true));
            if(_maintenanceMode=="battery"||_maintenanceMode=="battery_read")
            {
                _maintenanceCards.AddView(BavarianUi.Text(this,T("Read at: ","Считано: ")+DateTime.Now.ToString("dd.MM.yyyy HH:mm:ss",CultureInfo.InvariantCulture),12));
                LinearLayout Tile(string label,string value)
                {
                    var c=new LinearLayout(this){Orientation=Orientation.Vertical};c.Background=BavarianUi.Shape(this,BavarianUi.Surface);
                    c.SetPadding(Dp(12),Dp(10),Dp(12),Dp(10));c.AddView(BavarianUi.Text(this,label,12));c.AddView(BavarianUi.Text(this,DisplayMaintenanceValue(value),20,true));return c;
                }
                string Value(string label)=>result.Cards.FirstOrDefault(x=>x.Label==label).Value??T("Unavailable","Недоступно");
                var soc=Tile(T("State of charge · SOC","Уровень заряда · SOC"),Value(T("State of charge · SOC","Уровень заряда · SOC")));
                if(result.Soc.HasValue)
                {
                    var gauge=new ProgressBar(this,null,Android.Resource.Attribute.ProgressBarStyleHorizontal){Max=100,Progress=(int)Math.Round(result.Soc.Value)};
                    gauge.ProgressTintList=Android.Content.Res.ColorStateList.ValueOf(BavarianUi.Blue);soc.AddView(gauge,new LinearLayout.LayoutParams(-1,Dp(8)){TopMargin=Dp(8)});
                }
                _maintenanceCards.AddView(soc,new LinearLayout.LayoutParams(-1,-2){TopMargin=Dp(8)});
                var labels=new[]{T("DDE voltage","Напряжение DDE"),T("Capacity reported by ECU","Ёмкость по данным ECU"),T("SOH · ECU estimate","SOH · оценка ECU"),T("Battery type","Тип АКБ")};
                for(int i=0;i<4;i+=2)
                {
                    var row=new LinearLayout(this){Orientation=Orientation.Horizontal};
                    for(int j=i;j<i+2;j++)row.AddView(Tile(labels[j],Value(labels[j])),new LinearLayout.LayoutParams(0,-2,1){RightMargin=Dp(4)});
                    _maintenanceCards.AddView(row,new LinearLayout.LayoutParams(-1,-2){TopMargin=Dp(8)});
                }
                void Expand(string title,IEnumerable<(string Label,string Value)> items)
                {
                    var panel=new LinearLayout(this){Orientation=Orientation.Vertical,Visibility=ViewStates.Gone};
                    BavarianUi.Action(_maintenanceCards,title,(s,e)=>panel.Visibility=panel.Visibility==ViewStates.Visible?ViewStates.Gone:ViewStates.Visible);
                    foreach(var item in items)panel.AddView(BavarianUi.Text(this,item.Label+" · "+DisplayMaintenanceValue(item.Value),14),new LinearLayout.LayoutParams(-1,-2){TopMargin=Dp(5)});
                    _maintenanceCards.AddView(panel);
                }
                Expand(T("Replacement history","История замен"),result.Cards.Skip(6).Where(x=>x.Value!="0 km"&&x.Value!="0 "));
                Expand(T("Advanced IBS diagnostics","Расширенная диагностика IBS"),result.Cards.Skip(4).Take(2).Concat(new[]{(T("IBS part number","Номер IBS"),result.BatteryIbsPart??T("Unavailable","Недоступно"))}).Concat(result.IbsCounters));
                _maintenanceCards.AddView(BavarianUi.Text(this,T("SOH interpretation is unverified.","Интерпретация SOH не подтверждена."),12));
                return;
            }
            foreach(var item in result.Cards)
            {
                var card=new LinearLayout(this){Orientation=Orientation.Vertical};card.Background=BavarianUi.Shape(this,BavarianUi.Surface);
                card.SetPadding(Dp(12),Dp(10),Dp(12),Dp(10));card.AddView(BavarianUi.Text(this,item.Label,13));
                card.AddView(BavarianUi.Text(this,DisplayMaintenanceValue(item.Value),20,true));_maintenanceCards.AddView(card,new LinearLayout.LayoutParams(-1,-2){TopMargin=Dp(8)});
            }
            if(_maintenanceMode=="cbs")_maintenanceCards.AddView(BavarianUi.Text(this,T("ECU-reported intervals, not a workshop or legal inspection certificate. Unknown values stay in the raw report.","Интервалы по данным ECU, не подтверждение обслуживания или техосмотра. Неопределённые значения остаются в исходном отчёте."),12));
            if(_maintenanceMode=="battery"||_maintenanceMode=="battery_read")_maintenanceCards.AddView(BavarianUi.Text(this,T("SOH is ECU estimate; type and current unavailable in this profile.","SOH — оценка ECU; тип АКБ и ток в этом профиле недоступны."),12));
        }
        private MaintenanceResult ReadMaintenance(UsbManager manager,string endpoint,string mode,bool write,string expected,CancellationToken token)
        {
            if(!TransportLock.Wait(0))throw new InvalidOperationException("Transport busy");
            var result=new MaintenanceResult();var lines=new List<string>();
            try
            {
                if(write&&mode!="battery")throw new InvalidOperationException("Write not allowed in read-only mode");
                var targets=mode=="mileage"||mode=="cbs"?new[]{"d_motor.grp","d_kombi.grp"}:mode=="ecu_info"?new[]{"d_motor.grp","d_egs.grp","d_kombi.grp","d_cas.grp"}:new[]{"d_motor.grp"};
                foreach(var group in targets)
                {
                    token.ThrowIfCancellationRequested();
                    var current=GetDevice(manager);
                    if(!Ready(manager,current)||current.DeviceName!=endpoint||(write&&current.Bluetooth))throw new IOException("Adapter changed");
                    try
                    {
                        if(!Groups.TryGetValue(group,out var hash)&&!BavarianScanCatalog.TryGroupHash(group,out hash))throw new IOException("Group not approved");
                        VerifyFile(group,hash);VerifyFile("t_grtb.prg","7b564434408d5256606d26b0f57b50739b7e029ef3cef967748a08eb05717791");
                        using var ed=new EdiabasNet();ed.SetConfigProperty("EcuPath",Root);ed.AbortJobFunc=()=>token.IsCancellationRequested;
                        var transport=new EdInterfaceObd();ed.EdInterfaceClass=transport;BavarianConnection.Configure(this,manager,current,transport);
                        using var reg=token.Register(()=>transport.TransmitCancel(true));
                        ed.ResolveSgbdFile(group);token.ThrowIfCancellationRequested();
                        string variant=ed.SgbdFileName?.ToLowerInvariant()??"";
                        if(!VariantMatches(group,variant))throw new IOException("Unapproved variant: "+variant);
                        VerifyFile(variant,BavarianScanCatalog.IsExtended(group)&&BavarianScanCatalog.TryVariantHash(group,variant,out var vh)?vh:Approved[variant]);
                        lines.Add(BavarianScanCatalog.Module(group)+" · "+variant);
                        List<Dictionary<string,string>> Read(string job,bool requireStatus=true)
                        {
                            token.ThrowIfCancellationRequested();ed.ArgString=string.Empty;ed.ArgBinaryStd=null;ed.ResultsRequests=string.Empty;
                            ed.ExecuteJob(job);token.ThrowIfCancellationRequested();
                            var sets=ed.ResultSets;if(sets==null||sets.Count<2)throw new IOException("No ECU results: "+job);
                            var rows=sets.Skip(1).Select(r=>r.ToDictionary(k=>k.Key,k=>k.Value.OpData is byte[] bytes?Convert.ToHexString(bytes):Convert.ToString(k.Value.OpData,CultureInfo.InvariantCulture))).ToList();
                            var statuses=rows.Where(r=>r.ContainsKey("JOB_STATUS")).Select(r=>r["JOB_STATUS"]).ToArray();
                            if((requireStatus&&statuses.Length==0)||statuses.Any(s=>!string.Equals(s,"OKAY",StringComparison.OrdinalIgnoreCase)))throw new IOException("Unsuccessful "+job);
                            Log("MAINTENANCE "+variant+" "+job+"\n"+string.Join("\n",rows.SelectMany(r=>r.Select(k=>k.Key+": "+k.Value))));
                            return rows;
                        }
                        var ident=Read("IDENT",false);
                        var idfields=ident.SelectMany(r=>r.Where(k=>k.Key!="JOB_STATUS")).Select(k=>k.Key+": "+k.Value).OrderBy(x=>x,StringComparer.Ordinal).ToArray();
                        if(idfields.Length==0)throw new IOException("No identification data");
                        var id=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\n",idfields))));
                        if(mode=="ecu_info"){lines.AddRange(idfields.Where(x=>!x.StartsWith("_")));continue;}
                        if(variant!="d50m57e0.prg"&&variant!="komb60.prg")throw new IOException("Service profile unavailable for "+variant);
                        string Field(List<Dictionary<string,string>> rows,string key)
                        {
                            var values=rows.Where(r=>r.ContainsKey(key)).Select(r=>r[key]).Distinct(StringComparer.Ordinal).ToArray();return values.Length==1?values[0]:null;
                        }
                        string Format(List<Dictionary<string,string>> rows,string key)
                        {
                            var val=Field(rows,key+"_WERT");var unit=Field(rows,key+"_EINH");
                            return string.IsNullOrEmpty(val)?"—":val+" "+(unit??"");
                        }
                        double Number(List<Dictionary<string,string>> rows,string key,string unit)
                        {
                            if(Field(rows,key+"_EINH")!=unit||!double.TryParse(Field(rows,key+"_WERT"),NumberStyles.Float,CultureInfo.InvariantCulture,out var number)||!double.IsFinite(number))throw new IOException("Unverified field "+key);
                            return number;
                        }
                        if(mode=="battery"||mode=="battery_read")
                        {
                            if(variant!="d50m57e0.prg")throw new IOException("DDE 5.0 required");
                            List<Dictionary<string,string>> ReadBattery(string job)
                            {
                                if(write)return Read(job);
                                if(token.IsCancellationRequested){result.Incomplete=true;return new();}
                                try{return Read(job);}
                                catch(Exception ex){result.Incomplete=true;lines.Add(job+" · "+T("Unavailable: ","Недоступно: ")+Describe(ex));return new();}
                            }
                            var voltage=ReadBattery("STATUS_UBATT");
                            var ibs=ReadBattery("IDENT_IBS");
                            var pm1=ReadBattery("STATUS_SYSTEMCHECK_PM_INFO_1");
                            var pm2=ReadBattery("STATUS_SYSTEMCHECK_PM_INFO_2");
                            string ValidatedValue(List<Dictionary<string,string>> rows,string field,string unit,double min,double max)
                            {
                                if(BavarianDiagnosticAccuracy.ValidNumeric(Field(rows,field+"_WERT"),Field(rows,field+"_EINH"),unit,min,max,out _))return Format(rows,field);
                                result.Incomplete=true;return T("Unavailable / unverified","Недоступно / не подтверждено");
                            }
                            result.Cards.Add((T("State of charge · SOC","Уровень заряда · SOC"),ValidatedValue(pm2,"STAT_LADUNGSZUSTAND_AKTUELL","%",0,100)));
                            if(BavarianDiagnosticAccuracy.ValidNumeric(Field(pm2,"STAT_LADUNGSZUSTAND_AKTUELL_WERT"),Field(pm2,"STAT_LADUNGSZUSTAND_AKTUELL_EINH"),"%",0,100,out var soc))result.Soc=soc;
                            result.BatteryIbsPart=Field(ibs,"ID_BMW_NR");
                            result.Cards.Add((T("DDE voltage","Напряжение DDE"),ValidatedValue(voltage,"STAT_UBATT","V",0.1,30)));
                            result.Cards.Add((T("Capacity reported by ECU","Ёмкость по данным ECU"),ValidatedValue(pm2,"STAT_BATTERIE_KAPAZITAET","Ah",1,300)));
                            result.Cards.Add((T("SOH · ECU estimate","SOH · оценка ECU"),BavarianDiagnosticAccuracy.ValidNumeric(Field(pm2,"STAT_SOH_WERT"),Field(pm2,"STAT_SOH_EINH"),"%",0,100,out _) ? Format(pm2,"STAT_SOH") : T("Unverified · see raw data","Не подтверждено · см. исходные данные")));
                            result.Cards.Add((T("Seasonal temperature","Сезонная температура"),Format(pm2,"STAT_TEMP_SAISON")));
                            result.Cards.Add((T("Charge balance","Баланс заряда"),Format(pm1,"STAT_BATTERIELADUNG_BILANZ")));
                            lines.Add(T("IBS part: ","Номер IBS: ")+(Field(ibs,"ID_BMW_NR")??"—"));
                            lines.Add(T("Capacity: ","Ёмкость: ")+Format(pm2,"STAT_BATTERIE_KAPAZITAET"));
                            lines.Add("SOC: "+Format(pm2,"STAT_LADUNGSZUSTAND_AKTUELL"));
                            lines.Add(T("SOH (raw ECU estimate): ","SOH (оценка ECU): ")+Format(pm2,"STAT_SOH"));
                            lines.Add(T("DDE voltage: ","Напряжение DDE: ")+Format(voltage,"STAT_UBATT"));
                            lines.Add(T("Seasonal temperature: ","Сезонная температура: ")+Format(pm2,"STAT_TEMP_SAISON"));
                            lines.Add(T("Charge balance: ","Баланс заряда: ")+Format(pm1,"STAT_BATTERIELADUNG_BILANZ"));
                            var history=new[]{"LETZTER","ZWEITLETZTER","DRITTLETZTER","VIERTLETZTER","FUENFTLETZTER"};
                            lines.Add(T("Replacement history (ECU records):","История замен (записи ECU):"));
                            for(int i=0;i<history.Length;i++){string record=Format(pm1,"STAT_BATTERIETAUSCH_"+history[i]);lines.Add("  "+record);result.Cards.Add((T("Replacement record ","Запись замены ")+(i+1),record));}
                            foreach(var row in pm1.Concat(pm2))foreach(var kv in row.Where(k=>(k.Key.StartsWith("STAT_IBS_FEHLERZAEHLER")||k.Key.StartsWith("STAT_KTIBS_FEHLERZAEHLER")||k.Key.StartsWith("STAT_KTBS_FEHLERZAEHLER"))&&k.Key.EndsWith("_WERT"))){lines.Add(kv.Key+": "+kv.Value);result.IbsCounters.Add((IbsCounterLabel(kv.Key),kv.Value));}
                            if(!write)
                            {
                                if(mode=="battery"&&!current.Bluetooth&&!result.Incomplete&&!token.IsCancellationRequested){try{if(Field(pm1,"STAT_BATTERIETAUSCH_LETZTER_WERT")!=null&&Number(pm2,"STAT_BATTERIE_KAPAZITAET","Ah")>0&&Number(voltage,"STAT_UBATT","V")>=12.0&&Number(voltage,"STAT_UBATT","V")<=15.0)result.Identity=id;}catch(IOException){lines.Add(T("Registration unavailable: unverified preconditions.","Регистрация недоступна: условия не подтверждены."));}}
                            }
                            else
                            {
                                if(id!=expected)throw new IOException("DDE identity changed");
                                var rpm=Read("STATUS_MOTORDREHZAHL");if(Number(rpm,"STAT_MOTORDREHZAHL","rpm")!=0)throw new IOException("Engine must be stopped");
                                var freshVoltage=Read("STATUS_UBATT");var volts=Number(freshVoltage,"STAT_UBATT","V");if(volts<12.0||volts>15.0)throw new IOException("Voltage outside conservative registration gate");
                                if(Number(pm2,"STAT_BATTERIE_KAPAZITAET","Ah")<=0)throw new IOException("Capacity unavailable");
                                var before=Field(pm1,"STAT_BATTERIETAUSCH_LETZTER_WERT");if(before==null)throw new IOException("Replacement history missing");
                                if(!SaveHistory("Battery pre-registration",string.Join("\n",lines),false))throw new IOException("Cannot save pre-registration report");
                                token.ThrowIfCancellationRequested();var now=GetDevice(manager);if(!Ready(manager,now)||now.Bluetooth||now.DeviceName!=endpoint)throw new IOException("Adapter changed");
                                Read("STEUERN_BATTERIETAUSCH_REGISTRIEREN");
                                var after=Read("STATUS_SYSTEMCHECK_PM_INFO_1");
                                var newest=Field(after,"STAT_BATTERIETAUSCH_LETZTER_WERT");
                                for(int i=0;i<history.Length;i++)result.Cards[6+i]=(T("Replacement record ","Запись замены ")+(i+1),Format(after,"STAT_BATTERIETAUSCH_"+history[i]));
                                lines.Add(T("Registration acknowledged by ECU. History reread: ","ECU подтвердил команду. История перечитана: ")+Format(after,"STAT_BATTERIETAUSCH_LETZTER"));
                                if(newest==null||before==newest){lines.Add(T("History change not independently verified. Do not repeat automatically.","Изменение истории независимо не подтверждено. Не повторяйте автоматически."));result.Incomplete=true;}
                            }
                        }
                        else if(mode=="mileage")
                        {
                            if(variant=="d50m57e0.prg")lines.Add("DDE: "+Format(Read("STATUS_KILOMETERSTAND"),"STAT_KILOMETERSTAND"));
                            else {var km=Read("STATUS_GLOBAL_KM");string unit=Field(km,"STAT_GWSZ_EINH")??"";foreach(var key in new[]{"RAM","EEPROM","CAS"})lines.Add("KOMBI "+key+": "+(Field(km,"STAT_GWSZ_"+key)??"—")+" "+unit);}
                        }
                        else if(mode=="cbs")
                        {
                            var data=Read("CBS_DATEN_LESEN");
                            foreach(var row in data)
                            {
                                if(!row.TryGetValue("ID_FN_BOS_MESS_TEXT",out var label))continue;
                                result.Cards.Add((BavarianCbsPresentation.Label(label,_ru)+" · "+BavarianScanCatalog.Module(group),BavarianCbsPresentation.Value(row,_ru)));
                                lines.Add(label+" · "+string.Join(" · ",row.Where(k=>k.Key=="RMMI_BOS_WERT"||k.Key=="RMMI_BOS_EINH"||k.Key=="ST_UN_BOS_TEXT"||k.Key=="COU_RSTG_BOS_MESS_WERT"||k.Key=="AVAI_BOS_WERT"||k.Key=="ZIEL_MM_WERT"||k.Key=="ZIEL_YY_WERT").Select(k=>k.Key+": "+k.Value)));
                            }
                            if(!data.Any(r=>r.ContainsKey("ID_FN_BOS_MESS_TEXT"))){result.Incomplete=true;lines.Add(T("No recognized service entries.","Нет распознанных записей CBS."));}
                        }
                        else if(mode=="ima")
                        {
                            var data=Read("ABGLEICH_IMA_LESEN");
                            for(int i=1;i<=6;i++)lines.Add(T("Cylinder ","Цилиндр ")+i+": "+(Field(data,"ABGLEICH_IMA_WERT_ZYL"+i)??"—"));
                            lines.Add(T("Code length: ","Длина кода: ")+(Field(data,"ANZAHL_ZEICHEN_IMA_WERTE")??"—"));
                        }
                        else if(mode=="glow")
                        {
                            var data=Read("FS_LESEN",false);
                            var records=BavarianFaultPanel.ParseRecords(data);
                            var found=records.Where(r=>r.Values.Any(x=>x!=null&&(x.IndexOf("glüh",StringComparison.OrdinalIgnoreCase)>=0||x.IndexOf("glueh",StringComparison.OrdinalIgnoreCase)>=0||x.IndexOf("glow",StringComparison.OrdinalIgnoreCase)>=0))).ToArray();
                            lines.Add(T("Matching fault records: ","Подходящие записи ошибок: ")+found.Length);
                            foreach(var record in found)lines.AddRange(record.Where(k=>!k.Key.StartsWith("_")).Select(k=>k.Key+": "+k.Value));
                            lines.Add(T("No matching records does not prove glow system health.","Отсутствие записей не доказывает исправность свечей."));
                        }
                    }
                    catch(Exception ex){if(write||token.IsCancellationRequested)throw;result.Incomplete=true;lines.Add(T("Read incomplete: ","Чтение неполное: ")+Describe(ex));}
                    lines.Add("");
                }
                result.Text=string.Join("\n",lines);return result;
            }
            finally{TransportLock.Release();}
        }
    }
}
#endif
