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
        private List<BavarianCbsReset.Position> _cbsPositions=new List<BavarianCbsReset.Position>();
        private string _cbsDdeIdentity,_cbsEndpoint;
        private long _cbsReadAt;
        private static bool IsMaintenanceMode(string mode)=>mode=="battery"||mode=="battery_read"||mode=="cbs"||mode=="ima"||mode=="mileage"||mode=="glow"||mode=="ecu_info";
        private void CreateMaintenance(string mode)
        {
            if(mode=="battery_read")mode="battery"; // unified screen; explicit write confirmation and gates unchanged
            _maintenanceMode=mode;SupportActionBar?.Hide();
            BavarianUi.Shell(this,Intent?.GetIntExtra("bavarian_owner",BavarianUsability.OwnerTab(mode))??BavarianUsability.OwnerTab(mode),_ru,i=>{if(_busy){_output.Text=T("Stop the request first.","Сначала остановите запрос.");return;}BavarianUi.NavigateHome(this,i);},out _body);
            AddText(mode switch {"battery" or "battery_read"=>T("Battery management","Аккумулятор"),"cbs"=>T("Service intervals","Сервисные интервалы"),"ima"=>T("Injector codes","Коды форсунок"),"mileage"=>T("Mileage check","Проверка пробега"),"glow"=>T("Glow system","Свечи накаливания"),_=>T("ECU information","Информация ECU")},26);
            _state=AddText("",14);_state.Clickable=true;_state.Click+=(s,e)=>RequestUsb();
            _maintenanceRead=AddButton(mode=="battery_read"||mode=="battery"?T("Refresh battery","Обновить данные"):T("Read data","Прочитать данные"),async(s,e)=>await MaintenanceAsync(false));BavarianUi.Style(_maintenanceRead,true);
            if(mode=="mileage")AddText(T("Mileage records may be synchronized or stored with offsets. Matching values do not prove authenticity.","Пробеги могут синхронизироваться или храниться со смещением. Совпадение не доказывает подлинность."),13);
            _maintenanceStop=AddButton(T("Stop request","Остановить запрос"),(s,e)=>_cancel?.Cancel());
            if(mode=="battery_read"||mode=="battery"||mode=="cbs"||mode=="mileage"){_maintenanceCards=new LinearLayout(this){Orientation=Orientation.Vertical};_body.AddView(_maintenanceCards);}
            if(mode=="battery")
            {
                _maintenanceWrite=AddButton(T("Register new battery","Зарегистрировать новый АКБ"),(s,e)=>ConfirmBattery());_maintenanceWrite.Enabled=false;
            }
            _output=AddText(T("No readings yet.","Данные ещё не прочитаны."),15);
            if(_maintenanceCards!=null){_output.Visibility=ViewStates.Gone;RenderMaintenancePlaceholder();}
            var more=AddButton(T("More ···","Ещё ···"),(s,e)=>{
                if(_busy)return;var labels=new List<string>();var actions=new List<Action>();
                if(_maintenanceCards!=null){labels.Add(T("Raw data","Исходные данные"));actions.Add(()=>_output.Visibility=_output.Visibility==ViewStates.Visible?ViewStates.Gone:ViewStates.Visible);}

                AddTestExport(labels,actions);
                labels.Add(T("Developer report","Инженерный отчёт"));actions.Add(ShareReport);
                BavarianUi.Sheet(this,T("Actions","Действия"),labels.ToArray(),i=>actions[i](),_ru);
            });
            BavarianUi.HeaderAction(_body,more,T("Actions","Действия"));AddTestExportButton();BavarianUi.PinControls(_body,_maintenanceRead,_maintenanceStop,_directZip);
            _poll=new Java.Lang.Runnable(()=>{if(!_visible)return;RefreshMaintenance();_handler.PostDelayed(_poll,1000);});
            RefreshMaintenance();
        }
        private void RefreshMaintenance()
        {
            if(_state==null||IsFinishing||IsDestroyed)return;
            UpdateDiagnosticScreenPower();RefreshTestExportButton();bool ready=false,usb=false;string endpointName=null;
            try
            {
                var m=Manager;var d=GetDevice(m);ready=Ready(m,d);usb=ready&&!d.Bluetooth;endpointName=d?.DeviceName;
                if(!ready||d.DeviceName!=_maintenanceDevice){_maintenanceIdentity=null;_maintenanceReadAt=0;}
                if(_busy&&(!ready||d.DeviceName!=_activeDevice))_cancel?.Cancel();
            }
            catch(Exception){_maintenanceIdentity=null;_maintenanceReadAt=0;_cancel?.Cancel();}
            _state.Text=_busy?T("● Reading…","● Чтение…"):ready?usb?T("● Adapter ready","● Адаптер готов"):T("● Bluetooth · experimental","● Bluetooth · тест"):T("○ Disconnected","○ Нет подключения");
            _state.SetTextColor(_busy?BavarianUi.Blue:ready?BavarianUi.Warning:BavarianUi.Muted);
            _maintenanceRead.Enabled=ready&&!_busy;_maintenanceRead.Visibility=_busy?ViewStates.Gone:ViewStates.Visible;_maintenanceStop.Visibility=_busy?ViewStates.Visible:ViewStates.Gone;
            if(_maintenanceMode=="cbs"&&(!usb||_cbsEndpoint!=endpointName))InvalidateCbs();
            if(_maintenanceWrite!=null){_maintenanceWrite.Enabled=usb&&!_busy&&_maintenanceIdentity!=null&&SystemClock.ElapsedRealtime()-_maintenanceReadAt<120000;_maintenanceWrite.Visibility=_busy?ViewStates.Gone:ViewStates.Visible;}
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
            InvalidateCbs();
            _maintenanceIdentity=null;_maintenanceReadAt=0;_busy=true;_activeDevice=d.DeviceName;_cancel=new CancellationTokenSource(TimeSpan.FromSeconds(90));
            BeginTestSession("maintenance-"+_maintenanceMode+(write?"-registration":""),d.Name,null);
            var token=_cancel.Token;RefreshMaintenance();_maintenanceCards?.RemoveAllViews();RenderMaintenancePlaceholder();_output.Text=T("Waiting for ECU…","Ожидание ECU…");
            try
            {
                var result=await Task.Run(()=>ReadMaintenance(m,d.DeviceName,_maintenanceMode,write,identity,token));
                bool saved=SaveHistory("Maintenance "+_maintenanceMode,result.Text,token.IsCancellationRequested||result.Incomplete);
                if(IsFinishing||IsDestroyed||!_visible)return;
                _output.Text=result.Text;
                if(!write&&_maintenanceMode=="battery"&&!result.Incomplete&&result.Soc.HasValue)GetSharedPreferences("bavarian_overview",FileCreationMode.Private).Edit().PutString("battery_soc",result.Soc.Value.ToString("0.#",CultureInfo.InvariantCulture)+"%").PutString("battery_soc_time",DateTime.Now.ToString("dd.MM HH:mm",CultureInfo.InvariantCulture)).Apply();
                if(_maintenanceMode=="cbs"&&!result.Incomplete&&!token.IsCancellationRequested&&!d.Bluetooth&&result.CbsDdeIdentity!=null)
                {_cbsPositions=result.CbsPositions;_cbsDdeIdentity=result.CbsDdeIdentity;_cbsEndpoint=d.DeviceName;_cbsReadAt=SystemClock.ElapsedRealtime();}
                if(!write&&_maintenanceMode=="cbs"&&!result.Incomplete&&!token.IsCancellationRequested&&result.Cards.Count>0)
                {
                    var oil=result.Cards.Where(x=>BavarianUsability.ServiceName(x.Label)==BavarianCbsPresentation.Label("Motoroel",_ru)).Select(x=>BavarianCompactPresentation.Cbs(x.Value,_ru)).Distinct().ToArray();
                    string summary=oil.Length==1?BavarianCbsPresentation.Label("Motoroel",_ru)+": "+oil[0]:T("Service entries read","Сервисные записи считаны");
                    GetSharedPreferences("bavarian_overview",FileCreationMode.Private).Edit().PutString("cbs_overview",summary).PutString("cbs_overview_time",DateTime.Now.ToString("dd.MM.yyyy HH:mm",CultureInfo.InvariantCulture)).Apply();
                }
                RenderMaintenanceCards(result);
                _output.Visibility=write||_maintenanceCards==null?ViewStates.Visible:ViewStates.Gone;
                if(!write&&result.Identity!=null&&!result.Incomplete&&!token.IsCancellationRequested)
                {_maintenanceIdentity=result.Identity;_maintenanceDevice=d.DeviceName;_maintenanceReadAt=SystemClock.ElapsedRealtime();}
                if(!saved){_output.Visibility=ViewStates.Visible;_output.Text+="\n"+T("Local report not saved.","Локальный отчёт не сохранён.");}
            }
            catch(Exception ex)
            {
                Log("MAINTENANCE FAIL "+Describe(ex));
                if(!IsFinishing&&!IsDestroyed){_output.Visibility=ViewStates.Visible;_output.Text=(write?T("Registration not verified. Do not repeat automatically. Read battery history first.\n","Регистрация не подтверждена. Не повторяйте автоматически. Сначала прочитайте историю АКБ.\n"):"")+Describe(ex);}
            }
            finally{EndTestSession();_cancel.Dispose();_cancel=null;_busy=false;_activeDevice=null;if(!IsFinishing&&!IsDestroyed)RefreshMaintenance();}
        }
        private string IbsCounterLabel(string key)
        {
            string name=key.Replace("STAT_IBS_FEHLERZAEHLER_","").Replace("STAT_KTIBS_FEHLERZAEHLER_","").Replace("STAT_KTBS_FEHLERZAEHLER_","").Replace("_WERT","");
            string label=name switch {
                "BSD_PARITY"=>T("BSD parity","Чётность BSD"),"BSD_ERWEITERT"=>T("Extended BSD","Расширенный BSD"),"BSD"=> "BSD",
                "EBSD_CHECKSUMME"=>T("EBSD checksum","Контрольная сумма EBSD"),
                "WATCHDOG_RESET"=>T("Watchdog resets","Сбросы Watchdog"),"POWER_ON_RESET"=>T("Power-on resets","Сбросы при включении"),
                "DOWNLOAD_CHECKSUMME"=>T("Download checksum","Контрольная сумма загрузки"),"EEPROM_DIAGNOSE"=>T("EEPROM diagnosis","Диагностика EEPROM"),"RAM_DIAGNOSE"=>T("RAM diagnosis","Диагностика RAM"),"PROM_DIAGNOSE"=>T("PROM diagnosis","Диагностика PROM"),
                "I2C_NAC_DIAGNOSE"=>T("I²C NAC diagnosis","Диагностика I²C NAC"),"I2C_BUS_COLLISION"=>T("I²C bus collisions","Коллизии I²C"),_=>name};
            return label+(key.StartsWith("STAT_KTIBS_")?" (KTIBS)":key.StartsWith("STAT_KTBS_")?" (KTBS)":"");
        }
        private sealed class MaintenanceResult
        {
            public string Text,Identity,CbsDdeIdentity;public bool Incomplete;
            public readonly List<BavarianCbsReset.Position> CbsPositions=new List<BavarianCbsReset.Position>();
            public double? Soc;
            public string BatteryIbsPart;
            public readonly List<(string Label,string Value)> BatteryDetails=new List<(string,string)>();
            public readonly List<(string Label,string Value)> BatteryEnergy=new List<(string,string)>();
            public readonly List<(string Label,string Value)> BatteryHistory=new List<(string,string)>();
            public readonly List<(string Label,string Value)> IbsCounters=new List<(string,string)>();
            public readonly List<(string Label,string Value)> Cards=new List<(string,string)>();
        }
        private void RenderMaintenancePlaceholder()
        {
            if(_maintenanceCards==null)return;
            if(_maintenanceMode=="battery"||_maintenanceMode=="mileage"){RenderMaintenanceCards(new MaintenanceResult(),true);return;}
            _maintenanceCards.AddView(BavarianUi.Text(this,T("Connect and read service intervals.","Подключитесь и прочитайте сервисные интервалы."),14));
        }
        private void RenderCbsGroups(MaintenanceResult result)
        {
            // Group identical service names, but retain each ECU's data and independent reset eligibility.
            foreach(var group in result.Cards.GroupBy(x=>BavarianUsability.ServiceName(x.Label),StringComparer.Ordinal))
            {
                var entries=group.ToArray();
                var card=new LinearLayout(this){Orientation=Orientation.Vertical};card.SetPadding(Dp(16),Dp(12),Dp(16),Dp(12));card.Background=BavarianUi.TouchSurface(this,BavarianUi.Surface,20);
                var header=new LinearLayout(this){Orientation=Orientation.Horizontal};header.SetGravity(GravityFlags.CenterVertical);
                header.AddView(BavarianUi.Symbol(this,6,BavarianUi.Blue),new LinearLayout.LayoutParams(Dp(26),Dp(26)){RightMargin=Dp(10)});
                header.AddView(BavarianUi.Text(this,group.Key,16,true),new LinearLayout.LayoutParams(0,-2,1));header.AddView(BavarianUi.Text(this,"›",24));card.AddView(header);
                bool same=entries.Select(x=>x.Value).Distinct(StringComparer.Ordinal).Count()==1;
                foreach(var item in same?entries.Take(1):entries)
                {
                    string value=BavarianCompactPresentation.Cbs(item.Value,_ru);
                    string prefix=!same&&entries.Length>1?BavarianUsability.ServiceSource(item.Label)+" · ":"";
                    var reading=BavarianUi.Text(this,prefix+value,16,true);
                    bool overdue=value.StartsWith(T("Overdue","Просрочено"),StringComparison.Ordinal);
                    bool remaining=value.EndsWith(T(" remaining"," осталось"),StringComparison.Ordinal);
                    reading.SetTextColor(overdue?BavarianUi.Danger:remaining?BavarianUi.Green:BavarianUi.White);card.AddView(reading);
                }
                if(entries.Length>1&&!same)card.AddView(BavarianUi.Text(this,T("ECU readings differ · tap for details","Показания ECU отличаются · подробности"),12));
                void Details((string Label,string Value) item)
                {
                    var positions=result.CbsPositions.Where(x=>CbsCardLabel(x)==item.Label).ToArray();
                    ShowCbsDetails(item.Label,item.Value,positions.Length==1?positions[0]:null);
                }
                card.Clickable=true;card.Focusable=true;card.ContentDescription=group.Key;
                card.Click+=(s,e)=>{if(_busy)return;if(entries.Length==1){Details(entries[0]);return;}
                    new AndroidX.AppCompat.App.AlertDialog.Builder(this).SetTitle(group.Key).SetItems(entries.Select(x=>BavarianUsability.ServiceSource(x.Label)+" · "+BavarianCompactPresentation.Cbs(x.Value,_ru)).ToArray(),(d,a)=>Details(entries[a.Which])).SetNegativeButton(T("Close","Закрыть"),(d,a)=>{}).Show();};
                _maintenanceCards.AddView(card,new LinearLayout.LayoutParams(-1,-2){TopMargin=Dp(8)});
            }
        }
        private void RenderMaintenanceCards(MaintenanceResult result,bool placeholder=false)
        {
            if(_maintenanceCards==null)return;
            _maintenanceCards.RemoveAllViews();
            if(!placeholder&&(result.Incomplete||result.Cards.Count==0))_maintenanceCards.AddView(BavarianUi.Text(this,T("Partial / unavailable data. See raw report.","Неполные / недоступные данные. См. исходный отчёт."),14,true));
            if(_maintenanceMode=="battery"||_maintenanceMode=="battery_read")
            {
                if(!placeholder)_maintenanceCards.AddView(BavarianUi.Text(this,T("Read at: ","Считано: ")+DateTime.Now.ToString("dd.MM.yyyy HH:mm:ss",CultureInfo.InvariantCulture),12));
                LinearLayout Tile(string label,string value)
                {
                    var c=new LinearLayout(this){Orientation=Orientation.Vertical};c.Background=BavarianUi.Shape(this,BavarianUi.Surface);
                    c.SetPadding(Dp(14),Dp(12),Dp(14),Dp(12));c.SetMinimumHeight(Dp(76));c.AddView(BavarianUi.Text(this,label,12));c.AddView(BavarianUi.Text(this,BavarianCompactPresentation.Number(value),20,true));return c;
                }
                string Value(string label)=>result.Cards.FirstOrDefault(x=>x.Label==label).Value??"—";
                var soc=new LinearLayout(this){Orientation=Orientation.Vertical};soc.Background=BavarianUi.Shape(this,BavarianUi.Surface);soc.SetPadding(Dp(16),Dp(12),Dp(16),Dp(12));
                // Same visual scale for charge and health; raw signed DDE SOH never drives a health gauge.
                var gauges=new LinearLayout(this){Orientation=Orientation.Horizontal};
                soc.SetPadding(Dp(4),Dp(8),Dp(4),Dp(8));
                soc.AddView(new BavarianSocGauge(this,result.Soc,"SOC"),new LinearLayout.LayoutParams(-1,Dp(132)));
                soc.AddView(BavarianUi.Text(this,T("Charge · ECU","Заряд · ECU"),12));
                gauges.AddView(soc,new LinearLayout.LayoutParams(0,-1,1){RightMargin=Dp(4)});
                var health=new LinearLayout(this){Orientation=Orientation.Vertical};
                health.SetPadding(Dp(4),Dp(8),Dp(4),Dp(8));health.Background=BavarianUi.Shape(this,BavarianUi.Surface);
                double? external=null;
                void ShowHealth()
                {
                    health.RemoveAllViews();
                    health.AddView(new BavarianSocGauge(this,external,"SOH"),new LinearLayout.LayoutParams(-1,Dp(132)));
                    health.AddView(BavarianUi.Text(this,external.HasValue?T("External test · entered","Тестер · введено вручную"):T("External test required","Нужен внешний тест"),12));
                }
                ShowHealth();
                health.Clickable=true;health.Focusable=true;health.ContentDescription=T("Enter SOH from external battery test","Ввести SOH с внешнего тестера");
                health.Click+=(s,e)=>{
                    if(_busy)return;
                    var field=new EditText(this){Hint="0–100 %",InputType=Android.Text.InputTypes.ClassNumber|Android.Text.InputTypes.NumberFlagDecimal,Text=external?.ToString("0.#",CultureInfo.InvariantCulture)??""};
                    new AndroidX.AppCompat.App.AlertDialog.Builder(this).SetTitle(T("External SOH result","Результат SOH внешнего тестера"))
                        .SetMessage(T("Enter only the health percentage measured by a dedicated battery tester on this battery. Not read from ECU. Shown for this view only; cleared when readings are refreshed or the screen is reopened.","Введите только процент здоровья, измеренный отдельным тестером именно этого аккумулятора. Не считывается из ECU. Только для текущего экрана; при обновлении или повторном открытии значение сбрасывается."))
                        .SetView(field).SetNegativeButton(T("Cancel","Отмена"),(d,a)=>{})
                        .SetNeutralButton(T("Clear","Очистить"),(d,a)=>{external=null;ShowHealth();})
                        .SetPositiveButton(T("Apply","Применить"),(d,a)=>{
                            if(_busy)return;var val=BavarianBatteryProfile.ExternalHealth(field.Text);
                            if(!val.HasValue){Toast.MakeText(this,T("Enter a percentage from 0 to 100","Введите процент от 0 до 100"),ToastLength.Short).Show();return;}
                            external=val;ShowHealth();
                        }).Show();
                };
                gauges.AddView(health,new LinearLayout.LayoutParams(0,-1,1));
                _maintenanceCards.AddView(gauges,new LinearLayout.LayoutParams(-1,-2){TopMargin=Dp(4)});
                var labels=new[]{T("Voltage","Напряжение"),T("Capacity","Ёмкость"),T("IBS voltage","Напряжение IBS"),T("IBS current (signed)","Ток IBS (со знаком)"),T("Battery temperature","Температура АКБ"),T("IBS power (signed)","Мощность IBS (со знаком)")};
                for(int i=0;i<labels.Length;i+=2)
                {
                    var row=new LinearLayout(this){Orientation=Orientation.Horizontal};
                    for(int j=i;j<i+2;j++)row.AddView(Tile(labels[j]==T("Capacity","Ёмкость")?T("Rated capacity · ECU","Номинальная ёмкость · ECU"):labels[j],Value(labels[j])),new LinearLayout.LayoutParams(0,-1,1){RightMargin=Dp(4)});
                    _maintenanceCards.AddView(row,new LinearLayout.LayoutParams(-1,-2){TopMargin=Dp(4)});
                }
                void Expand(string title,IEnumerable<(string Label,string Value)> items)
                {
                    var panel=new LinearLayout(this){Orientation=Orientation.Vertical,Visibility=ViewStates.Gone};
                    BavarianUi.Action(_maintenanceCards,title,(s,e)=>panel.Visibility=panel.Visibility==ViewStates.Visible?ViewStates.Gone:ViewStates.Visible);
                    var rows=items.ToArray();if(rows.Length==0)panel.AddView(BavarianUi.Text(this,T("No verified readings","Нет подтверждённых данных"),13));foreach(var item in rows)panel.AddView(BavarianUi.Text(this,item.Label+" · "+BavarianCompactPresentation.Number(item.Value),14),new LinearLayout.LayoutParams(-1,-2){TopMargin=Dp(4)});
                    _maintenanceCards.AddView(panel);
                }
                _maintenanceCards.AddView(BavarianUi.Text(this,T("Tap SOH to enter a measured external test result. Current sign is as returned by IBS.","Нажмите SOH, чтобы ввести результат внешнего тестера. Знак тока — по IBS."),12));
                var chargeLabels=new[]{T("Calculated charge","Расчётный заряд"),T("Startability threshold","Граница пуска")};
                var chargeRow=new LinearLayout(this){Orientation=Orientation.Horizontal};
                foreach(var label in chargeLabels)chargeRow.AddView(Tile(label,result.BatteryDetails.FirstOrDefault(x=>x.Label==label).Value??"—"),new LinearLayout.LayoutParams(0,-1,1){RightMargin=Dp(4)});
                _maintenanceCards.AddView(chargeRow,new LinearLayout.LayoutParams(-1,-2){TopMargin=Dp(4)});
                Expand(T("Charge history","История заряда"),result.BatteryDetails.Where(x=>x.Label.Contains(T("days ago","дней назад"))));
                Expand(T("Advanced data","Дополнительные данные"),result.BatteryDetails.Where(x=>!x.Label.Contains(T("days ago","дней назад"))));
                Expand(T("Energy balance","Энергобаланс"),result.BatteryEnergy);
                Expand(T("Replacement history","История замен"),result.BatteryHistory);
                Expand(T("IBS","IBS"),result.Cards.Where(x=>x.Label==T("Seasonal temperature","Сезонная температура")||x.Label==T("Charge balance","Баланс заряда")).Concat(new[]{(T("IBS part number","Номер IBS"),result.BatteryIbsPart??"—")}).Concat(result.IbsCounters));
                
                return;
            }
            if(_maintenanceMode=="cbs"){RenderCbsGroups(result);return;}
            if(_maintenanceMode=="mileage"){RenderMileageCards(result);return;}
            foreach(var item in result.Cards)
            {
                var card=new LinearLayout(this){Orientation=Orientation.Vertical};card.Background=BavarianUi.Shape(this,BavarianUi.Surface);
                card.SetPadding(Dp(10),Dp(6),Dp(10),Dp(6));
                string shown=BavarianCompactPresentation.Number(item.Value);
                var caption=BavarianUi.Text(this,item.Label,14,true);card.AddView(caption);
                var reading=BavarianUi.Text(this,shown,15,true);
                card.AddView(reading);_maintenanceCards.AddView(card,new LinearLayout.LayoutParams(-1,-2){TopMargin=Dp(4)});
            }
        }
        private void RenderMileageCards(MaintenanceResult result)
        {
            var labels=new[]{"DDE","KOMBI RAM","KOMBI EEPROM","KOMBI CAS"};
            var values=new List<double>();
            foreach(string label in labels)
            {
                string raw=result.Cards.FirstOrDefault(x=>x.Label==label).Value;var km=BavarianUsability.MileageKm(raw);if(km.HasValue)values.Add(km.Value);
                var card=new LinearLayout(this){Orientation=Orientation.Vertical};card.Background=BavarianUi.Shape(this,BavarianUi.Surface);card.SetPadding(Dp(14),Dp(12),Dp(14),Dp(12));
                string title=label=="KOMBI CAS"?T("CAS value reported by KOMBI","CAS по данным панели приборов"):label;
                card.AddView(BavarianUi.Text(this,title,14,true));card.AddView(BavarianUi.Text(this,km.HasValue?km.Value.ToString("#,0",CultureInfo.InvariantCulture).Replace(","," ")+T(" km"," км"):"—",23,true));
                _maintenanceCards.AddView(card,new LinearLayout.LayoutParams(-1,-2){TopMargin=Dp(6)});
            }
            _maintenanceCards.AddView(BavarianUi.Text(this,T("Difference between available readings: ","Разница доступных показаний: ")+(values.Count>=2?(values.Max()-values.Min()).ToString("0.#",CultureInfo.InvariantCulture)+T(" km"," км"):"—"),16,true));
        }
        private MaintenanceResult ReadMaintenance(UsbManager manager,string endpoint,string mode,bool write,string expected,CancellationToken token,BavarianCbsReset.Position reset=null,string expectedDde=null)
        {
            if(!TransportLock.Wait(0))throw new InvalidOperationException("Transport busy");
            var result=new MaintenanceResult();var lines=new List<string>();
            try
            {
                if(write&&mode!="battery")throw new InvalidOperationException("Write not allowed in read-only mode");
                if(reset!=null&&(write||mode!="cbs"||string.IsNullOrWhiteSpace(expectedDde)||BavarianCbsReset.Argument(reset.Group,reset.Variant,reset.Id,reset.Name)==null))throw new InvalidOperationException("CBS reset not approved");
                var targets=mode=="mileage"||mode=="cbs"?new[]{"d_motor.grp","d_kombi.grp"}:mode=="ecu_info"?new[]{"d_motor.grp","d_egs.grp","d_kombi.grp","d_cas.grp"}:new[]{"d_motor.grp"};
                if(reset!=null)targets=reset.Group=="d_motor.grp"?new[]{"d_motor.grp"}:new[]{"d_motor.grp","d_kombi.grp"};
                foreach(var group in targets)
                {
                    token.ThrowIfCancellationRequested();
                    var current=GetDevice(manager);
                    if(!Ready(manager,current)||current.DeviceName!=endpoint||((write||reset!=null)&&current.Bluetooth))throw new IOException("Adapter changed");
                    try
                    {
                        if(!Groups.TryGetValue(group,out var hash)&&!BavarianScanCatalog.TryGroupHash(group,out hash))throw new IOException("Group not approved");
                        VerifyFile(group,hash);VerifyFile("t_grtb.prg","7b564434408d5256606d26b0f57b50739b7e029ef3cef967748a08eb05717791");
                        using var ed=new EdiabasNet();ed.SetConfigProperty("EcuPath",Root);ed.AbortJobFunc=()=>token.IsCancellationRequested;
                        var transport=CreateTransport(ed,manager,current);
                        using var reg=token.Register(()=>transport.TransmitCancel(true));
                        ed.ResolveSgbdFile(group);token.ThrowIfCancellationRequested();
                        string variant=ed.SgbdFileName?.ToLowerInvariant()??"";
                        if(!VariantMatches(group,variant))throw new IOException("Unapproved variant: "+variant);
                        VerifyFile(variant,BavarianScanCatalog.IsExtended(group)&&BavarianScanCatalog.TryVariantHash(group,variant,out var vh)?vh:Approved[variant]);
                        lines.Add(BavarianScanCatalog.Module(group)+" · "+variant);
                        List<Dictionary<string,string>> Read(string job,bool requireStatus=true,string argument="")
                        {
                            ExecutePreparedJob(ed,job,argument,token);token.ThrowIfCancellationRequested();
                            var sets=ed.ResultSets;if(sets==null||sets.Count<2)throw new IOException("No ECU results: "+job);
                            var rows=sets.Skip(1).Select(r=>r.ToDictionary(k=>k.Key,k=>k.Value.OpData is byte[] bytes?Convert.ToHexString(bytes):Convert.ToString(k.Value.OpData,CultureInfo.InvariantCulture))).ToList();
                            var statuses=rows.Where(r=>r.ContainsKey("JOB_STATUS")).Select(r=>r["JOB_STATUS"]).ToArray();
                            Log("MAINTENANCE "+variant+" "+job+"\n"+string.Join("\n",rows.SelectMany(r=>r.Select(k=>k.Key+": "+k.Value))));
                            if((requireStatus&&statuses.Length==0)||statuses.Any(s=>!string.Equals(s,"OKAY",StringComparison.OrdinalIgnoreCase)))throw new IOException("Unsuccessful "+job);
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
                                result.Incomplete=true;return "—";
                            }
                            result.Cards.Add(("SOC",ValidatedValue(pm2,"STAT_LADUNGSZUSTAND_AKTUELL","%",0,100)));
                            if(BavarianDiagnosticAccuracy.ValidNumeric(Field(pm2,"STAT_LADUNGSZUSTAND_AKTUELL_WERT"),Field(pm2,"STAT_LADUNGSZUSTAND_AKTUELL_EINH"),"%",0,100,out var soc))result.Soc=soc;
                            result.BatteryIbsPart=Field(ibs,"ID_BMW_NR");
                            result.Cards.Add((T("Voltage","Напряжение"),ValidatedValue(voltage,"STAT_UBATT","V",0.1,30)));
                            result.Cards.Add((T("Capacity","Ёмкость"),ValidatedValue(pm2,"STAT_BATTERIE_KAPAZITAET","Ah",1,255)));
                            result.Cards.Add((T("SOH raw","SOH · значение ECU"),BavarianBatteryProfile.RawSoh(pm2)));
                            result.Cards.Add((T("Seasonal temperature","Сезонная температура"),Format(pm2,"STAT_TEMP_SAISON")));
                            result.Cards.Add((T("Charge balance","Баланс заряда"),Format(pm1,"STAT_BATTERIELADUNG_BILANZ")));
                            lines.Add(T("IBS part: ","Номер IBS: ")+(Field(ibs,"ID_BMW_NR")??"—"));
                            lines.Add(T("Capacity: ","Ёмкость: ")+Format(pm2,"STAT_BATTERIE_KAPAZITAET"));
                            lines.Add("SOC: "+Format(pm2,"STAT_LADUNGSZUSTAND_AKTUELL"));
                            lines.Add(T("STAT_SOH (raw; interpretation unverified): ","STAT_SOH (исходное; интерпретация не подтверждена): ")+Format(pm2,"STAT_SOH"));
                            void BatteryDetail(string label,string field,string unit,double min,double max)
                            {
                                result.BatteryDetails.Add((label,BavarianDdeReadQuality.BatteryValue(pm2,field,unit,min,max)));
                                lines.Add(field+": "+Format(pm2,field));
                            }
                            BatteryDetail(T("Calculated charge","Расчётный заряд"),"STAT_Q_SOC_AKTUELL","Ah",0,1188);
                            BatteryDetail(T("Startability threshold","Граница пуска"),"STAT_STARTFAEHIGKEITSGRENZE_AKTUELL","%",0,100);
                            BatteryDetail("SOC FIT (ECU)","STAT_SOC_FIT","%",0,100);
                            result.BatteryDetails.Add((T("SOH raw (not remaining health)","SOH исходный (не остаточный ресурс)"),BavarianBatteryProfile.RawSoh(pm2)));
                            for(int day=1;day<=5;day++)
                            {
                                string suffix="_VOR_"+day+"_TAG";
                                BatteryDetail(T("SOC · days ago: ","SOC · дней назад: ")+day,"STAT_LADUNGSZUSTAND"+suffix,"%",0,100);
                                BatteryDetail(T("Charge · days ago: ","Заряд · дней назад: ")+day,"STAT_Q_SOC"+suffix,"Ah",0,1188);
                                BatteryDetail(T("Startability threshold · days ago: ","Граница пуска · дней назад: ")+day,"STAT_STARTFAEHIGKEITSGRENZE"+suffix,"%",0,100);
                            }
                            lines.Add(T("DDE voltage: ","Напряжение DDE: ")+Format(voltage,"STAT_UBATT"));
                            lines.Add(T("Seasonal temperature: ","Сезонная температура: ")+Format(pm2,"STAT_TEMP_SAISON"));
                            lines.Add(T("Charge balance: ","Баланс заряда: ")+Format(pm1,"STAT_BATTERIELADUNG_BILANZ"));
                            var history=new[]{"LETZTER","ZWEITLETZTER","DRITTLETZTER","VIERTLETZTER","FUENFTLETZTER"};
                            lines.Add(T("Replacement history (ECU records):","История замен (записи ECU):"));
                            for(int i=0;i<history.Length;i++){string record=BavarianBatteryProfile.PmValue(pm1,"STAT_BATTERIETAUSCH_"+history[i],"km",0,655350);lines.Add("  "+record);result.BatteryHistory.Add((T("Replacement record ","Запись замены ")+(i+1),record));}
                            void Energy(string label,string field,string unit,double min,double max){string val=BavarianBatteryProfile.PmValue(pm1,field,unit,min,max);result.BatteryEnergy.Add((label,val));lines.Add(label+": "+val);}
                            Energy(T("Total charge","Суммарный заряд"),"STAT_BATTERIELADUNG_GESAMT","Ah",0,19088);
                            Energy(T("Total discharge","Суммарный разряд"),"STAT_BATTERIEENTLADUNG_GESAMT","Ah",0,19088);
                            Energy(T("Charge balance","Баланс заряда"),"STAT_BATTERIELADUNG_BILANZ","Ah",-19088,19088);
                            Energy(T("Discharge with engine running","Разряд при работающем двигателе"),"STAT_BATTENTLADUNG_GESAMT_BEI_MOTOR_LAEUFT","Ah",0,19088);
                            foreach(string band in new[]{"0_20","20_40","40_60","60_80","80_100"})Energy(T("Time at SOC ","Время при SOC ")+band.Replace("_","–")+"%","STAT_ZEIT_IM_LADUNGSBEREICH_"+band,"h",0,65535);
                            if(!write&&BavarianBatteryProfile.BlockAllowed(variant,current.Bluetooth)&&BavarianBatteryProfile.IbsIdentified(ibs)&&!token.IsCancellationRequested)
                            {
                                try
                                {
                                    var now=GetDevice(manager);if(!Ready(manager,now)||now.DeviceName!=endpoint||now.Bluetooth)throw new IOException("Adapter changed");
                                    var measured=Read(BavarianBatteryProfile.BlockJob,true,BavarianBatteryProfile.BlockArgument);
                                    void Measured(string label,string field,string prefix){var val=BavarianBatteryProfile.Display(field,measured);result.Cards.Add((label,val));lines.Add(prefix+val);}
                                    Measured(T("IBS voltage","Напряжение IBS"),BavarianBatteryProfile.Voltage,"IBS voltage: ");
                                    Measured(T("IBS current (signed)","Ток IBS (со знаком)"),BavarianBatteryProfile.Current,"IBS current: ");
                                    Measured(T("Battery temperature","Температура АКБ"),BavarianBatteryProfile.Temperature,"IBS temperature: ");
                                    var power=BavarianBatteryProfile.Power(measured);string powerText=power.HasValue?power.Value.ToString("0.0",CultureInfo.InvariantCulture)+" W":"—";
                                    result.Cards.Add((T("IBS power (signed)","Мощность IBS (со знаком)"),powerText));lines.Add("IBS power: "+powerText);
                                    if(!power.HasValue)lines.Add(T("IBS measurement fields partially unavailable.","Поля измерения IBS частично недоступны."));
                                }
                                catch(Exception ex){if(token.IsCancellationRequested)throw;lines.Add(T("IBS measurement block unavailable: ","Измерительный блок IBS недоступен: ")+Describe(ex));}
                            }
                            else if(!write)lines.Add(T("IBS measurement block requires identified IBS and K+DCAN.","Измерительный блок требует подтверждённого IBS и K+DCAN."));
                            foreach(var row in pm1.Concat(pm2))foreach(var kv in row.Where(k=>(k.Key.StartsWith("STAT_IBS_FEHLERZAEHLER")||k.Key.StartsWith("STAT_KTIBS_FEHLERZAEHLER")||k.Key.StartsWith("STAT_KTBS_FEHLERZAEHLER"))&&k.Key.EndsWith("_WERT"))){lines.Add(kv.Key+": "+kv.Value);result.IbsCounters.Add((IbsCounterLabel(kv.Key),kv.Value));}
                            if(!write)
                            {
                                if(mode=="battery"&&!current.Bluetooth&&!result.Incomplete&&!token.IsCancellationRequested){try{if(BavarianBatteryProfile.PmValue(pm1,"STAT_BATTERIETAUSCH_LETZTER","km",0,655350)!="—"&&Number(pm2,"STAT_BATTERIE_KAPAZITAET","Ah")>0&&Number(voltage,"STAT_UBATT","V")>=12.0&&Number(voltage,"STAT_UBATT","V")<=15.0)result.Identity=id;}catch(IOException){lines.Add(T("Registration unavailable: unverified preconditions.","Регистрация недоступна: условия не подтверждены."));}}
                            }
                            else
                            {
                                if(id!=expected)throw new IOException("DDE identity changed");
                                var rpm=Read("STATUS_MOTORDREHZAHL");if(Number(rpm,"STAT_MOTORDREHZAHL","rpm")!=0)throw new IOException("Engine must be stopped");
                                var freshVoltage=Read("STATUS_UBATT");var volts=Number(freshVoltage,"STAT_UBATT","V");if(volts<12.0||volts>15.0)throw new IOException("Voltage outside conservative registration gate");
                                if(Number(pm2,"STAT_BATTERIE_KAPAZITAET","Ah")<=0)throw new IOException("Capacity unavailable");
                                var before=Field(pm1,"STAT_BATTERIETAUSCH_LETZTER_WERT");if(BavarianBatteryProfile.PmValue(pm1,"STAT_BATTERIETAUSCH_LETZTER","km",0,655350)=="—")throw new IOException("Replacement history missing or invalid");
                                if(!SaveHistory("Battery pre-registration",string.Join("\n",lines),false))throw new IOException("Cannot save pre-registration report");
                                token.ThrowIfCancellationRequested();var now=GetDevice(manager);if(!Ready(manager,now)||now.Bluetooth||now.DeviceName!=endpoint)throw new IOException("Adapter changed");
                                Read("STEUERN_BATTERIETAUSCH_REGISTRIEREN");
                                var after=Read("STATUS_SYSTEMCHECK_PM_INFO_1");
                                var newest=Field(after,"STAT_BATTERIETAUSCH_LETZTER_WERT");
                                result.BatteryHistory.Clear();for(int i=0;i<history.Length;i++)result.BatteryHistory.Add((T("Replacement record ","Запись замены ")+(i+1),BavarianBatteryProfile.PmValue(after,"STAT_BATTERIETAUSCH_"+history[i],"km",0,655350)));
                                lines.Add(T("Registration acknowledged by ECU. History reread: ","ECU подтвердил команду. История перечитана: ")+Format(after,"STAT_BATTERIETAUSCH_LETZTER"));
                                if(!BavarianBatteryProfile.HistoryChanged(before,newest,Field(after,"STAT_BATTERIETAUSCH_LETZTER_EINH"))){lines.Add(T("History change not independently verified. Do not repeat automatically.","Изменение истории независимо не подтверждено. Не повторяйте автоматически."));result.Incomplete=true;}
                            }
                        }
                        else if(mode=="mileage")
                        {
                            if(variant=="d50m57e0.prg"){string val=Format(Read("STATUS_KILOMETERSTAND"),"STAT_KILOMETERSTAND");lines.Add("DDE: "+val);result.Cards.Add(("DDE",val));}
                            else {var km=Read("STATUS_GLOBAL_KM");string unit=Field(km,"STAT_GWSZ_EINH")??"";foreach(var key in new[]{"RAM","EEPROM","CAS"}){string val=(Field(km,"STAT_GWSZ_"+key)??"—")+" "+unit;lines.Add("KOMBI "+key+": "+val);result.Cards.Add(("KOMBI "+key,val));}}
                        }
                        else if(mode=="cbs")
                        {
                            if(group=="d_motor.grp")
                            {
                                if(variant=="d50m57e0.prg")result.CbsDdeIdentity=id;
                                if(reset!=null)
                                {
                                    if(variant!="d50m57e0.prg"||id!=expectedDde)throw new IOException("DDE identity changed");
                                    if(Number(Read("STATUS_MOTORDREHZAHL"),"STAT_MOTORDREHZAHL","rpm")!=0)throw new IOException("Engine must be stopped");
                                    double volts=Number(Read("STATUS_UBATT"),"STAT_UBATT","V");
                                    if(volts<12.0||volts>15.0)throw new IOException("Voltage outside conservative CBS gate");
                                }
                            }
                            var data=Read("CBS_DATEN_LESEN");
                            if(reset!=null&&group==reset.Group)
                            {
                                var before=BavarianCbsReset.Find(group,variant,id,data,reset.Id);
                                if(before!=reset)throw new IOException("CBS position or identity changed; read again");
                                string args=BavarianCbsReset.Argument(group,variant,reset.Id,reset.Name);
                                if(args==null)throw new IOException("CBS command blocked");
                                string Raw(IEnumerable<Dictionary<string,string>> rows)=>string.Join("\n",rows.SelectMany(r=>r.Select(k=>k.Key+": "+k.Value)));
                                if(!SaveHistory("CBS BEFORE "+reset.Name,group+" · "+variant+"\n"+Raw(data),false))throw new IOException("Pre-reset backup failed");
                                token.ThrowIfCancellationRequested();var now=GetDevice(manager);
                                if(!Ready(manager,now)||now.Bluetooth||now.DeviceName!=endpoint)throw new IOException("Adapter changed");
                                Log("CBS RESET CONFIRMED "+group+" "+reset.Name);
                                Read("CBS_RESET",true,args);
                                data=Read("CBS_DATEN_LESEN");
                                var after=BavarianCbsReset.Find(group,variant,id,data,reset.Id,true);
                                bool verified=BavarianCbsReset.Verified(before,after);
                                if(!SaveHistory("CBS AFTER "+reset.Name,group+" · "+variant+"\n"+Raw(data),!verified))throw new IOException("Post-reset report unavailable; do not repeat");
                                if(!verified)throw new IOException("Reset result not independently confirmed; do not repeat");
                                lines.Add("CBS reset verified: "+reset.Name+" · counter "+before.Counter+" → "+after.Counter+" · availability "+after.Availability+"%");
                            }
                            foreach(var row in data)
                            {
                                if(!row.TryGetValue("ID_FN_BOS_MESS_TEXT",out var label))continue;
                                result.Cards.Add((BavarianCbsPresentation.Label(label,_ru)+" · "+BavarianScanCatalog.Module(group),BavarianCbsPresentation.Value(row,_ru)));
                                var position=BavarianCbsReset.Parse(group,variant,id,row);
                                if(position!=null&&BavarianCbsReset.Find(group,variant,id,data,position.Id)!=null)result.CbsPositions.Add(position);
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
                    catch(Exception ex){if(write||reset!=null||token.IsCancellationRequested)throw;result.Incomplete=true;lines.Add(T("Read incomplete: ","Чтение неполное: ")+Describe(ex));}
                    lines.Add("");
                }
                result.Text=string.Join("\n",lines);return result;
            }
            finally{TransportLock.Release();}
        }
    }
}
#endif
