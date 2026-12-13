#if BAVARIAN_USB_BASELINE
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Android.App;
using Android.Content;
using Android.Hardware.Usb;
using Android.OS;
using Android.Views;
using Android.Widget;
using AndroidX.AppCompat.App;
using EdiabasLib;
namespace BmwDeepObd
{
    [Activity(Label="@string/app_name",MainLauncher=true,Exported=true,Theme="@style/BavarianLaunchTheme",Name=ActivityCommon.AppNameSpace+"."+nameof(BavarianHomeActivity))]
    public class BavarianHomeActivity : AppCompatActivity
    {
        private LinearLayout _body;
        private TextView _usb,_libraryStatus;
        private Button _connect;
        private readonly List<View> _gated=new List<View>();
        private bool _ru,_ready,_returning,_opening;
        private string _lastRenderSnapshot;
        private string _report="";
        private int _tab,_systemPage;
        private string _system="";
        private Handler _handler;
        private Java.Lang.Runnable _poll;
        private string T(string en,string ru)=>_ru?ru:en;
        private int Dp(int n)=>BavarianUi.Dp(this,n);
        protected override void OnCreate(Bundle savedInstanceState)
        {
            BavarianUi.ApplyTheme(this);base.OnCreate(savedInstanceState);SupportActionBar?.Hide();
            _ru=BavarianLanguage.IsRussian(this);BavarianLanguage.EnsureEngineEnglish();
            _tab=savedInstanceState?.GetInt("tab",0)??Intent?.GetIntExtra("bavarian_tab",0)??0;
            _system=savedInstanceState?.GetString("system")??"";_systemPage=savedInstanceState?.GetInt("system_page",0)??0;
            Render();_handler=new Handler(Looper.MainLooper);_poll=new Java.Lang.Runnable(()=>{RefreshStatus();_handler.PostDelayed(_poll,1000);});
            _=LoadLibraryAsync();
        }
        protected override void OnNewIntent(Intent intent){base.OnNewIntent(intent);_tab=intent?.GetIntExtra("bavarian_tab",0)??0;_system="";_systemPage=0;Render();}
        protected override void OnSaveInstanceState(Bundle state){state.PutInt("tab",_tab);state.PutString("system",_system);state.PutInt("system_page",_systemPage);base.OnSaveInstanceState(state);}
        protected override void OnResume(){base.OnResume();_opening=false;if(_returning&&(_tab==0||_tab==1)&&_lastRenderSnapshot!=OverviewSnapshot())Render(false);_returning=false;RefreshStatus();if(_poll!=null){_handler.RemoveCallbacks(_poll);_handler.PostDelayed(_poll,1000);}}
        protected override void OnPause(){_returning=true;if(_poll!=null)_handler.RemoveCallbacks(_poll);base.OnPause();}
        private string OverviewSnapshot(){var p=GetSharedPreferences("bavarian_overview",FileCreationMode.Private);return string.Join("|",p.All.OrderBy(k=>k.Key).Select(k=>k.Key+"="+k.Value));}
        private readonly Dictionary<int,int> _scrollByTab=new Dictionary<int,int>();
        private int _renderedTab=-1;
        private void Render(bool animate=true)
        {
            if(_renderedTab>=0&&_body?.Parent is ScrollView previous)_scrollByTab[_renderedTab]=previous.ScrollY;
            _lastRenderSnapshot=OverviewSnapshot();
            _tab=Math.Max(0,Math.Min(4,_tab));_gated.Clear();_libraryStatus=null;_connect=null;
            BavarianUi.Shell(this,_tab,_ru,i=>{if(i!=_tab||_system!=""){_tab=i;_system="";_systemPage=0;Render();}},out _body);
            if(_tab==4){var edition=BavarianUi.Text(this,"BAVARIAN DIAGNOSTICS  /  2.5.5",12,true);edition.SetTextColor(BavarianUi.Blue);_body.AddView(edition);}
            string[] titles=_ru?new[]{"Автомобиль","Диагностика","Параметры","Сервис","Настройки"}:new[]{"Vehicle","Diagnostics","Live Data","Service","Settings"};
            Text(_tab==1&&_system!=""?SystemName(_system):titles[_tab],32,true,6);
            if(_tab==0)
            {
                var connection=new LinearLayout(this){Orientation=Orientation.Horizontal};connection.SetGravity(GravityFlags.CenterVertical);connection.SetPadding(Dp(12),Dp(4),Dp(4),Dp(4));connection.Background=BavarianUi.Shape(this,BavarianUi.Surface,18);_body.AddView(connection,new LinearLayout.LayoutParams(-1,-2){TopMargin=Dp(8)});
                _usb=BavarianUi.Text(this,"",13,true);connection.AddView(_usb,new LinearLayout.LayoutParams(0,-2,1));
                _connect=new Button(this){Text=T("Connect","Подключить")};BavarianUi.Style(_connect);_connect.Click+=(s,e)=>ShowConnection();connection.AddView(_connect,new LinearLayout.LayoutParams(-2,-2));
            }
            else
            {
                _usb=Text("",12,true,8);
                _usb.Clickable=true;_usb.Click+=(s,e)=>{_tab=0;_system="";Render();};
            }
            if(_tab==0)
            {
                var car=Card();
                var vehicleHeader=new LinearLayout(this){Orientation=Orientation.Horizontal};vehicleHeader.SetGravity(GravityFlags.CenterVertical);vehicleHeader.AddView(BavarianUi.Text(this,"BMW 530d",30,true),new LinearLayout.LayoutParams(0,-2,1));vehicleHeader.AddView(BavarianUi.Symbol(this,8,BavarianUi.Blue),new LinearLayout.LayoutParams(Dp(76),Dp(56)));car.AddView(vehicleHeader);
                car.AddView(BavarianUi.Text(this,"E60 · M57 · 160 kW · 2005",14));
                var prefs=GetSharedPreferences("bavarian_overview",FileCreationMode.Private);
                var vin=prefs.GetString("vin","");
                car.AddView(BavarianUi.Text(this,string.IsNullOrEmpty(vin)?T("Selected profile · VIN not read","Выбранный профиль · VIN не считан"):T("Saved VIN: ","Сохранённый VIN: ")+vin,11));
                _libraryStatus=BavarianUi.Text(this,"",12);car.AddView(_libraryStatus);
                var check=BavarianUi.Action(_body,T("Scan vehicle","Сканировать автомобиль"),(s,e)=>OpenFeature("smart_scan"),true);_gated.Add(check);
                string scanTime=prefs.GetString("last_scan_time","");
                Section(T("Last scan","Последняя проверка"));
                MetricPair(T("Fault records","Записи ошибок"),prefs.GetString("last_scan_records","—"),T("Groups read","Групп прочитано"),prefs.GetString("last_scan_groups","—"),OpenLastScan,OpenLastScan);
                Text(string.IsNullOrEmpty(scanTime)?T("Not scanned","Не проверен"):scanTime+" · "+(prefs.GetBoolean("last_scan_partial",false)?T("Partial","Частичная"):T("Completed","Завершена")),11,false,4);
                if(GetSharedPreferences("bavarian_home",FileCreationMode.Private).GetBoolean("metrics",true)){
                    Section(T("Saved readings · not live","Сохранённые данные · не Live"));
                    MetricPair(T("Battery SOC","Заряд АКБ"),LastValue("battery_soc"),T("Coolant","ОЖ"),LastValue("coolant"),()=>OpenFeature("battery_read"),()=>OpenFeature("live_engine"));
                    MetricPair(T("DDE voltage","Напряжение DDE"),LastValue("voltage"),T("Boost · absolute","Наддув · абс."),LastValue("boost"),()=>OpenFeature("live_engine"),()=>OpenFeature("live_engine"));
                }
                if(Favorites().Any(id=>Features().Any(f=>f.Id==id))){Section(T("Favorites","Избранное"));foreach(var id in Favorites().Distinct().Where(id=>id!="smart_scan"&&id!="faults"&&id!="service"))FeatureRoute(id);}
            }
            else if(_tab==1)
            {
                if(_system=="")
                {
                    var scan=BavarianUi.Action(_body,T("Scan vehicle","Сканировать автомобиль"),(s,e)=>OpenFeature("smart_scan"),true);_gated.Add(scan);
                    Route(T("ECU modules","Блоки ECU"),T("Select modules","Выбор блоков"),ChooseGroups);
                    Route(T("Vehicle equipment","Комплектация"),T("VIN · FA · ECU discovery","VIN · FA · поиск ECU"),()=>OpenFeature("discovery"));
                    Route(T("ECU identification","Идентификация ECU"),"",()=>OpenFeature("ecu_info"));
                    Route(T("History","История"),T("Scans · recordings","Диагностика · записи"),ShowReports,false);
                }
                else RenderSystem();
            }
            else if(_tab==2)
            {
                Section(T("Live Data","Текущие параметры"));
                FeatureRoute("live_engine");FeatureRoute("injectors");
                FeatureRoute("live_egs");
                Route(T("Recordings","Записи"),"",()=>OpenFeature("logs"),false);
            }
            else if(_tab==3)
            {
                Section(T("Maintenance & actions","Обслуживание и операции"));
                ServiceTiles(new[]{"battery_read","cbs","mileage","health"},new[]{5,6,2,1});
                Section(T("Engine & transmission","Двигатель и трансмиссия"));FeatureRoute("ima");FeatureRoute("adaptations");FeatureRoute("glow");
            }
            else
            {
                Section(T("Appearance","Внешний вид"));
                var appearance=BavarianUi.Appearance(this);
                Route(T("Theme","Тема"),appearance=="light"?T("Light","Светлая"):appearance=="dark"?T("Dark","Тёмная"):T("System","Системная"),()=>new AndroidX.AppCompat.App.AlertDialog.Builder(this).SetTitle(T("Theme","Тема")).SetSingleChoiceItems(new[]{T("System","Системная"),T("Light","Светлая"),T("Dark","Тёмная")},appearance=="light"?1:appearance=="dark"?2:0,(d,a)=>{GetSharedPreferences("bavarian_home",FileCreationMode.Private).Edit().PutString("appearance",new[]{"system","light","dark"}[a.Which]).Apply();(d as IDialogInterface)?.Dismiss();Recreate();}).Show(),false);
                Section(T("General","Общие"));
                Route(T("Language","Язык"),_ru?"Русский":"English",()=>new AndroidX.AppCompat.App.AlertDialog.Builder(this).SetTitle("Language / Язык").SetSingleChoiceItems(new[]{"English","Русский"},_ru?1:0,(d,a)=>{BavarianLanguage.SetRussian(this,a.Which==1);_ru=a.Which==1;(d as IDialogInterface)?.Dismiss();Render();}).Show(),false);
                Route(T("Connection","Подключение"),BavarianConnection.IsBluetooth(this)?"Bluetooth · experimental":"K+DCAN",ShowConnection,false);
                AppearanceToggle("haptics",T("Haptic feedback","Тактильная отдача"),false);
                AppearanceToggle("keep_awake",T("Keep screen awake during diagnostics","Не выключать экран при диагностике"),true);
                AppearanceToggle("testing",T("Testing mode","Режим тестирования"),false);
                if(GetSharedPreferences("bavarian_home",FileCreationMode.Private).GetBoolean("testing",false))
                {
                    Route(T("Test checklist","Чек-лист тестов"),T("Local verification progress","Локальный прогресс проверок"),ShowTestChecklist,false);
                    Route(T("Connection log","Журнал соединения"),T("Last 5 events","Последние 5 событий"),()=>new AndroidX.AppCompat.App.AlertDialog.Builder(this).SetTitle(T("Connection log","Журнал соединения")).SetMessage(BavarianConnection.History(this)).SetPositiveButton("OK",(d,a)=>{}).Show(),false);
                    FeatureRoute("demo");
                }
                Route(T("Backup & restore","Резервная копия"),T("Local settings, profile and reports","Локальные настройки, профиль и отчёты"),()=>StartActivity(new Intent(this,typeof(BavarianBackupActivity))),false);
                Route(T("Favorites","Избранное"),T("Edit shortcuts","Настроить ярлыки"),EditFavorites,false);
                Route(T("Advanced","Дополнительно"),T("Engineering · display · demo","Инженерные функции · экран · демо"),ShowAdvanced,false);
                _libraryStatus=Text("",12,false,12);
                Text("Based on Deep OBD / EdiabasLib · GPL-3.0",12,false,20);
            }
            RefreshStatus();UpdateLibrary();_renderedTab=_tab;if(_scrollByTab.TryGetValue(_tab,out int y)&&_body.Parent is ScrollView scroll)scroll.Post(new Java.Lang.Runnable(()=>scroll.ScrollTo(0,y)));if(animate)BavarianUi.Enter(_body);
        }
        private void SystemGrid()
        {
            string[] ids={"engine","gearbox","power","chassis","climate","body"};
            int columns=Resources.Configuration.Orientation==Android.Content.Res.Orientation.Landscape?3:2;
            LinearLayout row=null;
            for(int i=0;i<ids.Length;i++)
            {
                string id=ids[i];
                if(i%columns==0){row=new LinearLayout(this){Orientation=Orientation.Horizontal};_body.AddView(row,new LinearLayout.LayoutParams(-1,-2){TopMargin=Dp(4)});}
                var card=new LinearLayout(this){Orientation=Orientation.Vertical};
                card.SetPadding(Dp(12),Dp(12),Dp(12),Dp(12));card.Background=BavarianUi.TouchSurface(this,BavarianUi.Surface,14);
                var code=BavarianUi.Text(this,id switch {"engine"=>"DDE","gearbox"=>"EGS","power"=>"IBS","chassis"=>"DSC","climate"=>"IHKA",_=>"CAS / LM"},13,true);code.SetTextColor(BavarianUi.Blue);card.AddView(code);
                var title=BavarianUi.Text(this,SystemName(id),15,true);title.SetMinLines(2);card.AddView(title);
                card.Clickable=true;card.Focusable=true;card.ContentDescription=SystemName(id)+". "+SystemSubtitle(id);
                card.Click+=(s,e)=>{BavarianUi.Feedback(card);_tab=1;_system=id;_systemPage=0;Render();};
                row.AddView(card,new LinearLayout.LayoutParams(0,-2,1){RightMargin=Dp(4)});
            }
        }
        private void AppearanceToggle(string key,string label,bool fallback)
        {
            var p=GetSharedPreferences("bavarian_home",FileCreationMode.Private);
            bool enabled=p.GetBoolean(key,fallback);
            Route(label,enabled?T("Enabled","Включено"):T("Disabled","Выключено"),()=>{p.Edit().PutBoolean(key,!enabled).Apply();if(key=="haptics"&&!enabled)BavarianUi.Feedback(_body);Render(false);},false);
        }
        private string SystemName(string id)=>id switch
        {
            "engine"=>T("Engine","Двигатель"),"gearbox"=>T("Transmission","Трансмиссия"),"power"=>T("Power supply","Электропитание"),
            "chassis"=>T("Chassis","Шасси"),"climate"=>T("Climate","Климат"),_=>T("Body & electronics","Кузов и электроника")
        };
        private string SystemSubtitle(string id)=>id switch
        {
            "engine"=>T("DDE · faults, sensors, injectors","DDE · ошибки, параметры, форсунки"),
            "gearbox"=>T("EGS · faults, live data, adaptations","EGS · ошибки, данные, адаптации"),
            "power"=>T("IBS · battery history and charge","IBS · история АКБ и заряд"),
            "chassis"=>T("DSC · fault memory","DSC · память ошибок"),
            "climate"=>T("IHKA · fault memory","IHKA · память ошибок"),
            _=>T("CAS, KOMBI, LM, CCC, PDC","CAS, KOMBI, LM, CCC, PDC")
        };
        private (string Id,string Title,string Sub)[] Features()=>new[]{
            ("health",T("Service overview","Обзор обслуживания"),T("Read service data","Чтение сервисных данных")),
            ("discovery",T("ECU equipment & profile","Оборудование и профиль ECU"),T("Discover 24 groups · VIN · map","Поиск 24 групп · VIN · карта")),
            ("smart_scan",T("Scan vehicle","Сканировать автомобиль"),T("Full scan","Полное чтение")),
            ("faults",T("Quick diagnostics","Быстрая диагностика"),"DDE / EGS"),
            ("fault_engine",T("Engine fault memory","Ошибки двигателя"),"DDE"),
            ("fault_gearbox",T("Transmission fault memory","Ошибки АКПП"),"EGS"),
            ("fault_chassis",T("Chassis fault memory","Ошибки шасси"),"DSC"),
            ("fault_climate",T("Climate fault memory","Ошибки климата"),"IHKA"),
            ("fault_body",T("Body fault memory","Ошибки кузова"),"CAS / KOMBI / LM / CCC / PDC"),
            ("live_engine",T("Engine dashboard","Параметры двигателя"),"DDE · Live Data"),
            ("live_egs",T("Transmission dashboard","Параметры АКПП"),"EGS · Live Data"),
            ("injectors",T("Cylinder corrections","Коррекции форсунок"),"DDE · Live Data"),
            ("ima",T("Injector codes","Коды форсунок"),"IMA · "+T("Read only","Чтение")),
            ("glow",T("Glow system","Свечи накаливания"),T("Fault records","Записи ошибок")),
            ("adaptations",T("Transmission adaptations","Адаптации АКПП"),"GS19A · "+T("Read only","Чтение")),
            ("battery_read",T("Battery","Аккумулятор"),T("Charge · history","Заряд · история")),
            ("cbs",T("Service intervals","Сервисные интервалы"),"CBS · "+T("Read / selected resets","Чтение / отдельные сбросы")),
            ("mileage",T("Mileage check","Проверка пробега"),"DDE / KOMBI / CAS"),
            ("ecu_info",T("ECU information","Информация о блоках"),"IDENT · DDE / EGS / KOMBI / CAS"),
            ("engine",T("Engineering · DDE","Инженерный раздел DDE"),"IDENT"),
            ("transmission",T("Engineering · EGS","Инженерный раздел EGS"),"IDENT"),
            ("service",T("Fault memory service","Обслуживание памяти ошибок"),T("MIL / confirmed DDE & EGS clear","MIL / подтверждённое удаление DDE и EGS")),
            ("pdf",T("Reports & history","Отчёты и история"),T("Saved scans · PDF export","Сохранённые проверки · PDF")),
            ("logs",T("Saved logs","Сохранённые логи"),T("Offline charts and comparison","Графики и сравнение офлайн")),
            ("demo","DEMO",T("Simulated readings","Имитация данных"))
        };
        private bool Offline(string id)=>id=="history"||id=="pdf"||id=="logs"||id=="demo";
        private void OpenFeature(string id)
        {
            if(_opening||(!Offline(id)&&!_ready))return;
            if(id=="logs"||id=="pdf"||id=="history"){_opening=true;var i=new Intent(this,typeof(BavarianOfflineActivity));i.PutExtra("reports",id!="logs");StartActivity(i);}
            else if(id=="demo"){_opening=true;StartActivity(new Intent(this,typeof(BavarianDemoActivity)));}
            else Open(id);
        }
        private void FeatureRoute(string id)
        {
            var f=Features().FirstOrDefault(x=>x.Id==id);if(f.Id==null)return;
            Route(f.Title,f.Sub,()=>OpenFeature(id),!Offline(id));
        }
        private void RenderSystem()
        {
            BavarianUi.Action(_body,T("‹ All systems","‹ Все системы"),(s,e)=>{_system="";_systemPage=0;Render();});
            string[] ids=_system switch
            {
                "engine"=>new[]{"fault_engine","glow"},
                "gearbox"=>new[]{"fault_gearbox"},
                "power"=>new[]{"battery_read"},
                "chassis"=>new[]{"fault_chassis"},
                "climate"=>new[]{"fault_climate"},
                _=>new[]{"fault_body"}
            };
            if(_system=="engine")ModuleSummary("DDE",T("Last saved scan","Последнее сохранённое чтение"));
            if(_system=="gearbox")ModuleSummary("EGS",T("Last saved scan","Последнее сохранённое чтение"));
            foreach(string id in ids)FeatureRoute(id);
        }
        private void ChooseGroups()
        {
            if(!_ready||_opening)return;
            var groups=BavarianScanCatalog.DiscoveryGroups;
            var selected=new bool[groups.Length];
            new AndroidX.AppCompat.App.AlertDialog.Builder(this).SetTitle(T("Select ECU groups","Выберите группы ECU"))
                .SetMultiChoiceItems(groups.Select(BavarianScanCatalog.Module).ToArray(),selected,(d,a)=>selected[a.Which]=a.IsChecked)
                .SetPositiveButton(T("Continue","Продолжить"),(d,a)=>{
                    var targets=groups.Where((g,i)=>selected[i]).ToArray();
                    if(targets.Length==0){Toast.MakeText(this,T("Select at least one group","Выберите хотя бы одну группу"),ToastLength.Short).Show();return;}
                    if(_opening||!_ready)return;
                    _opening=true;var intent=new Intent(this,typeof(BavarianVehicleActivity));intent.PutExtra("bavarian_mode","selected_scan");intent.PutExtra("bavarian_groups",targets);StartActivity(intent);
                }).SetNegativeButton(T("Cancel","Отмена"),(d,a)=>{}).Show();
        }
        private void ShowConnection()
        {
            var labels=new[]{T("Connect / grant permission","Подключить / разрешить"),T("Adapter type","Тип адаптера"),T("Connection log","Журнал соединения")};
            BavarianUi.Sheet(this,T("Connection","Подключение"),labels,index=>{
                if(index==0)Connect();else if(index==1)ChooseAdapter();
                else new AndroidX.AppCompat.App.AlertDialog.Builder(this).SetMessage(BavarianConnection.History(this)).SetPositiveButton("OK",(dd,aa)=>{}).Show();
            },_ru);
        }
        private void ShowTestChecklist()
        {
            var keys=new[]{"connection","scan","engine","gearbox","injectors","battery","cbs","exports"};
            var labels=_ru?new[]{"Подключение","Сканирование","Двигатель","АКПП","Форсунки","АКБ","CBS","Экспорт"}:new[]{"Connection","Scan","Engine","Transmission","Injectors","Battery","CBS","Export"};
            var prefs=GetSharedPreferences("bavarian_test_checks",FileCreationMode.Private);
            var checks=keys.Select(k=>prefs.GetBoolean(k,false)).ToArray();
            new AndroidX.AppCompat.App.AlertDialog.Builder(this).SetTitle(T("Verified on vehicle","Проверено на машине"))
                .SetMultiChoiceItems(labels,checks,(d,a)=>checks[a.Which]=a.IsChecked)
                .SetPositiveButton(T("Save","Сохранить"),(d,a)=>{var edit=prefs.Edit();for(int i=0;i<keys.Length;i++)edit.PutBoolean(keys[i],checks[i]);edit.Apply();})
                .SetNegativeButton(T("Cancel","Отмена"),(d,a)=>{}).Show();
        }
        private void ShowAdvanced()
        {
            var labels=new[]{T("DDE engineering","Инженерный DDE"),T("EGS engineering","Инженерный EGS"),T("Manual PRG","Ручной PRG"),T("ECU library","Библиотека ECU"),"DEMO",T("Search functions","Поиск функций"),T("Full screen","Полный экран"),T("Animations","Анимации"),T("Home widgets","Карточки главной")};
            new AndroidX.AppCompat.App.AlertDialog.Builder(this).SetTitle(T("Advanced","Дополнительно")).SetItems(labels,(d,a)=>{
                if(a.Which<3){if(_ready)Open(new[]{"engine","transmission","developer"}[a.Which]);}
                else if(a.Which==3)StartActivity(new Intent(this,typeof(BavarianEcuActivity)));
                else if(a.Which==4)OpenFeature("demo");
                else if(a.Which==5)SearchFunctions();
                else{var key=new[]{"fullscreen","animations","metrics"}[a.Which-6];var prefs=GetSharedPreferences("bavarian_home",FileCreationMode.Private);prefs.Edit().PutBoolean(key,!prefs.GetBoolean(key,key=="metrics"||key=="animations")).Apply();Render(false);}
            }).Show();
        }
        private void ShowEquipment()=>ChooseFeature(T("ECU modules","Блоки ECU"),new[]{"discovery","ecu_info"});
        private void ShowEngineData()=>ChooseFeature(T("Engine Live Data","Параметры двигателя"),new[]{"live_engine","injectors"});
        private void ShowReports()=>OpenFeature("pdf");
        private void ChooseFeature(string title,string[] ids)
        {
            var features=ids.Select(id=>Features().First(f=>f.Id==id)).ToArray();
            new AndroidX.AppCompat.App.AlertDialog.Builder(this).SetTitle(title)
                .SetItems(features.Select(f=>f.Title+" · "+f.Sub).ToArray(),(d,a)=>OpenFeature(features[a.Which].Id))
                .SetNegativeButton(T("Cancel","Отмена"),(d,a)=>{}).Show();
        }
        private void SearchFunctions()
        {
            var input=new EditText(this){Hint=T("Search by name or ECU","Название или ECU")};input.SetSingleLine(true);
            new AndroidX.AppCompat.App.AlertDialog.Builder(this).SetTitle(T("Search functions","Поиск функций")).SetView(input)
                .SetPositiveButton(T("Search","Найти"),(d,a)=>{
                    string q=(input.Text??"").Trim();
                    var hits=Features().Where(f=>(f.Title+" "+f.Sub+" "+f.Id).IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0).ToArray();
                    if(hits.Length==0){new AndroidX.AppCompat.App.AlertDialog.Builder(this).SetMessage(T("No matching functions.","Ничего не найдено.")).SetPositiveButton("OK",(x,y)=>{}).Show();return;}
                    new AndroidX.AppCompat.App.AlertDialog.Builder(this).SetItems(hits.Select(f=>f.Title+" · "+f.Sub).ToArray(),(x,y)=>OpenFeature(hits[y.Which].Id)).Show();
                }).SetNegativeButton(T("Cancel","Отмена"),(d,a)=>{}).Show();
        }
        private string[] Favorites()=>GetSharedPreferences("bavarian_home",FileCreationMode.Private).GetString("favorites","").Split(',',StringSplitOptions.RemoveEmptyEntries).Select(id=>id switch {"vehicle_scan"=>"smart_scan","history"=>"pdf","battery"=>"battery_read",_=>id}).Distinct(StringComparer.Ordinal).ToArray();
        private void EditFavorites()
        {
                var features=Features();var existing=Favorites();var checks=features.Select(f=>existing.Contains(f.Id)).ToArray();
                new AndroidX.AppCompat.App.AlertDialog.Builder(this).SetTitle(T("Favorites","Избранное"))
                    .SetMultiChoiceItems(features.Select(f=>f.Title).ToArray(),checks,(d,a)=>checks[a.Which]=a.IsChecked)
                    .SetPositiveButton(T("Save","Сохранить"),(d,a)=>{GetSharedPreferences("bavarian_home",FileCreationMode.Private).Edit().PutString("favorites",string.Join(",",features.Where((f,i)=>checks[i]).Take(6).Select(f=>f.Id))).Apply();Render();})
                    .SetNegativeButton(T("Cancel","Отмена"),(d,a)=>{}).Show();
        }
        public override void OnBackPressed()
        {
            if(_tab==1&&_system!=""){_system="";_systemPage=0;Render();return;}
            if(_tab!=0){_tab=0;_system="";Render();return;}
            base.OnBackPressed();
        }
        private TextView Text(string text,int size,bool title,int top=4)
        {
            var t=BavarianUi.Text(this,text,size,title);_body.AddView(t,new LinearLayout.LayoutParams(-1,-2){TopMargin=Dp(top)});return t;
        }
        private LinearLayout Card()
        {
            var card=new LinearLayout(this){Orientation=Orientation.Vertical};card.Background=BavarianUi.Shape(this,BavarianUi.Surface);
            card.SetPadding(Dp(12),Dp(8),Dp(12),Dp(8));_body.AddView(card,new LinearLayout.LayoutParams(-1,-2){TopMargin=Dp(6)});return card;
        }
        private void Section(string text){var t=Text(text,12,true,12);t.SetTextColor(BavarianUi.Blue);}
        private void Route(string title,string subtitle,Action action,bool gated=true)
        {
            var row=new LinearLayout(this){Orientation=Orientation.Horizontal};row.SetGravity(GravityFlags.CenterVertical);
            row.Background=BavarianUi.TouchSurface(this,BavarianUi.Surface,14);row.SetPadding(Dp(14),Dp(8),Dp(14),Dp(8));row.SetMinimumHeight(Dp(52));
            var labels=new LinearLayout(this){Orientation=Orientation.Vertical};
            labels.AddView(BavarianUi.Text(this,title,16,true));if(!string.IsNullOrWhiteSpace(subtitle))labels.AddView(BavarianUi.Text(this,subtitle,12));row.AddView(labels,new LinearLayout.LayoutParams(0,-2,1));
            var arrow=BavarianUi.Text(this,"›",24,true);arrow.SetTextColor(BavarianUi.Muted);row.AddView(arrow);
            row.Clickable=true;row.Focusable=true;row.ContentDescription=title+". "+subtitle;row.Click+=(s,e)=>{if(!gated||_ready){BavarianUi.Feedback(row);action();}};
            _body.AddView(row,new LinearLayout.LayoutParams(-1,-2){TopMargin=Dp(8)});
            if(gated){_gated.Add(row);row.Enabled=_ready;row.Alpha=_ready?1f:0.55f;}
        }
        private string LocalFaultSummary(string value)=>!_ru?value.Replace(" / не прочитан","").Replace(" / нет распознанных записей",""):value.Replace("Read failed / не прочитан","Не прочитан").Replace("No recognized records / нет распознанных записей","Нет распознанных записей").Replace("Read failed","Не прочитан").Replace("No recognized records","Нет распознанных записей").Replace("Active ","Активные ").Replace("Stored ","Сохранённые ").Replace("Other ","Прочие ");
        private string LastValue(string key)
        {
            var p=GetSharedPreferences("bavarian_overview",FileCreationMode.Private);
            string value=p.GetString(key,"—"),time=p.GetString(key+"_time","");
            return string.IsNullOrEmpty(time)?value:value+"\n"+time;
        }
        private void OpenLastScan(){if(_opening)return;_opening=true;var intent=new Intent(this,typeof(BavarianOfflineActivity));intent.PutExtra("reports",true);intent.PutExtra("latest_scan",true);StartActivity(intent);}
        private void ServiceTiles(string[] ids,int[] icons)
        {
            LinearLayout row=null;
            for(int i=0;i<ids.Length;i++)
            {
                if(i%2==0){row=new LinearLayout(this){Orientation=Orientation.Horizontal};_body.AddView(row,new LinearLayout.LayoutParams(-1,-2){TopMargin=Dp(8)});}
                var feature=Features().First(x=>x.Id==ids[i]);string id=feature.Id;
                var tile=new LinearLayout(this){Orientation=Orientation.Vertical};tile.SetPadding(Dp(14),Dp(14),Dp(14),Dp(14));tile.Background=BavarianUi.TouchSurface(this,BavarianUi.Surface,20);tile.SetMinimumHeight(Dp(118));
                tile.AddView(BavarianUi.Symbol(this,icons[i],BavarianUi.Blue),new LinearLayout.LayoutParams(Dp(28),Dp(28)));tile.AddView(BavarianUi.Text(this,feature.Title,16,true));tile.AddView(BavarianUi.Text(this,feature.Sub,12));
                tile.Clickable=true;tile.Focusable=true;tile.Click+=(s,e)=>OpenFeature(id);tile.ContentDescription=feature.Title;_gated.Add(tile);row.AddView(tile,new LinearLayout.LayoutParams(0,-2,1){RightMargin=i%2==0?Dp(6):0});
            }
        }
        private void MetricPair(string label1,string value1,string label2,string value2,Action action1=null,Action action2=null)
        {
            var row=new LinearLayout(this){Orientation=Orientation.Horizontal};
            _body.AddView(row,new LinearLayout.LayoutParams(-1,-2){TopMargin=Dp(8)});
            void Metric(string label,string value,Action action)
            {
                var c=new LinearLayout(this){Orientation=Orientation.Vertical};c.Background=BavarianUi.Shape(this,BavarianUi.Surface);
                c.SetPadding(Dp(14),Dp(12),Dp(14),Dp(12));c.SetMinimumHeight(Dp(86));c.AddView(BavarianUi.Text(this,label,12));if(action!=null){c.Background=BavarianUi.TouchSurface(this,BavarianUi.Surface,20);c.Clickable=true;c.Focusable=true;c.ContentDescription=label;c.Click+=(s,e)=>action();}
                var parts=value.Split(new[]{'\n'},2);var t=BavarianUi.Text(this,parts[0],24,true);t.SetTextColor(BavarianUi.White);c.AddView(t);if(parts.Length>1)c.AddView(BavarianUi.Text(this,parts[1],11));
                row.AddView(c,new LinearLayout.LayoutParams(0,-2,1){RightMargin=Dp(4)});
            }
            Metric(label1,value1,action1);Metric(label2,value2,action2);
        }
        private void ModuleSummary(string module,string name)
        {
            var p=GetSharedPreferences("bavarian_overview",FileCreationMode.Private);
            var card=Card();card.AddView(BavarianUi.Text(this,module+" · "+name,18,true));
            var value=LocalFaultSummary(p.GetString(module+"_summary",""));
            card.AddView(BavarianUi.Text(this,string.IsNullOrEmpty(value)?T("Not scanned","Не проверен"):value,15));
            card.AddView(BavarianUi.Text(this,p.GetString(module+"_time",""),12));
        }
        private void Open(string mode)
        {
            if(_opening)return;
            if(mode=="smart_scan"||mode=="vehicle_scan")
            {
                try{if(!BavarianConnection.Ready(this,Manager,BavarianConnection.Endpoint(this,Manager))){ShowConnection();return;}}
                catch(Exception){ShowConnection();return;}
            }
            _opening=true;
            var intent=new Intent(this,typeof(BavarianVehicleActivity));intent.PutExtra("bavarian_mode",mode);
            if(mode=="smart_scan"||mode=="vehicle_scan")intent.PutExtra("bavarian_autostart",true);
            StartActivity(intent);
        }
        private async Task LoadLibraryAsync()
        {
            try{_report=await Task.Run(()=>BavarianEcuSeed.Initialize(ApplicationContext));_ready=_report.StartsWith("E60 V74 ECU library: 675 / 675 verified",StringComparison.Ordinal);}
            catch(Exception){_report=T("ECU library check failed","Ошибка проверки библиотеки ECU");_ready=false;}
            if(!IsFinishing&&!IsDestroyed)UpdateLibrary();
        }
        private void UpdateLibrary(){if(_libraryStatus!=null){_libraryStatus.Visibility=_tab==0&&_ready?ViewStates.Gone:ViewStates.Visible;_libraryStatus.Text=string.IsNullOrEmpty(_report)?T("Checking ECU library…","Проверка базы…"):_tab==0?(_ready?T("ECU library ready · 675 files","База ECU готова · 675 файлов"):T("ECU library not verified","База ECU не проверена")):_report;}foreach(var b in _gated){b.Enabled=_ready;b.Alpha=_ready?1f:0.55f;}}
        private UsbManager Manager=>GetSystemService(UsbService) as UsbManager;
        private string _lastConnectionState;
        private void RefreshStatus()
        {
            if(_usb==null||IsFinishing||IsDestroyed)return;
            try
            {
                var endpoint=BavarianConnection.Endpoint(this,Manager);
                bool bt=BavarianConnection.IsBluetooth(this),ready=BavarianConnection.Ready(this,Manager,endpoint);
                string state=ready?(bt?"bt selected":"usb ready"):"not ready";
                if(_lastConnectionState!=state){_lastConnectionState=state;BavarianConnection.Log(this,state);}
                string status=ready?(bt?T("Bluetooth · ECU not checked","Bluetooth · ECU не проверен"):T("● K+DCAN ready","● K+DCAN готов")):T("○ Disconnected","○ Нет подключения");
                if(_usb.Text!=status){_usb.Text=status;_usb.SetTextColor(ready?BavarianUi.Warning:BavarianUi.Muted);}
                if(_connect!=null){string label=ready?T("Connection","Подключение"):T("Connect","Подключить");if(_connect.Text!=label)_connect.Text=label;if(!_connect.Enabled)_connect.Enabled=true;}
            }
            catch(Exception){_usb.Text=T("Connection check failed","Ошибка соединения");}
        }
        private void Connect()
        {
            if(!BavarianConnection.HasChoice(this)){ChooseAdapter();return;}
            if(BavarianConnection.IsBluetooth(this)){ChooseBluetooth();return;}
            ConnectUsb();
        }
        private void ChooseAdapter()
        {
            new AndroidX.AppCompat.App.AlertDialog.Builder(this).SetTitle(T("Connection type","Тип подключения"))
                .SetItems(new[]{"K+DCAN",T("Bluetooth · vLinker / OBDLink · experimental","Bluetooth · vLinker / OBDLink · тест")},(d,a)=>{
                    if(a.Which==0){BavarianConnection.SelectUsb(this);ConnectUsb();}else ChooseBluetooth();
                }).Show();
        }
        private void ChooseBluetooth()
        {
            if(!BavarianConnection.BtPermission(this))
            {
                RequestPermissions(new[]{"android.permission.BLUETOOTH_CONNECT","android.permission.BLUETOOTH_SCAN"},720);return;
            }
            try
            {
                var paired=BavarianConnection.Paired(this);
                if(paired.Length==0){new AndroidX.AppCompat.App.AlertDialog.Builder(this).SetMessage(T("Enable Bluetooth and pair a Classic/SPP adapter in Android settings first.","Включите Bluetooth и выполните сопряжение Classic/SPP адаптера в настройках Android.")).SetPositiveButton("OK",(d,a)=>{}).Show();return;}
                new AndroidX.AppCompat.App.AlertDialog.Builder(this).SetTitle(T("Paired adapters · experimental","Сопряжённые адаптеры · тест"))
                    .SetItems(System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Select(paired,p=>(p.Name??"Bluetooth")+" · "+p.Address)),(d,a)=>{
                        var selected=paired[a.Which];
                        new AndroidX.AppCompat.App.AlertDialog.Builder(this).SetMessage(T("Experimental ELM-compatible Classic Bluetooth, read-only. BMW K-Line compatibility is not verified. Pairing is not an ECU connection.","Экспериментальный ELM-совместимый Classic Bluetooth, только чтение. Совместимость с K-Line BMW не проверена. Сопряжение не означает связь с ECU."))
                        .SetPositiveButton(T("Select","Выбрать"),(x,y)=>{BavarianConnection.SelectBluetooth(this,selected.Address);RefreshStatus();}).SetNegativeButton(T("Cancel","Отмена"),(x,y)=>{}).Show();
                    }).Show();
            }
            catch(Exception ex){BavarianConnection.Log(this,"Bluetooth selection failed: "+ex.GetType().Name);}
        }
        public override void OnRequestPermissionsResult(int requestCode,string[] permissions,Android.Content.PM.Permission[] grantResults)
        {
            base.OnRequestPermissionsResult(requestCode,permissions,grantResults);
            if(requestCode==720&&BavarianConnection.BtPermission(this))ChooseBluetooth();
        }
        private void ConnectUsb()
        {
            try
            {
                var m=Manager;var d=BavarianConnection.Endpoint(this,m);
                if(d?.Usb==null){new AndroidX.AppCompat.App.AlertDialog.Builder(this).SetMessage(T("Plug in exactly one K+DCAN adapter.","Подключите один K+DCAN адаптер.")).SetPositiveButton("OK",(x,y)=>{}).Show();return;}
                if(!m.HasPermission(d.Usb))
                {
                    var intent=new Intent(this,typeof(BavarianUsbPermissionReceiver));intent.SetAction(ActivityCommon.AppNameSpace+".BAVARIAN_USB");
                    m.RequestPermission(d.Usb,PendingIntent.GetBroadcast(this,510,intent,OperatingSystem.IsAndroidVersionAtLeast(31)?PendingIntentFlags.Mutable:0));
                }
                RefreshStatus();
            }
            catch(Exception ex){BavarianConnection.Log(this,"USB permission failed: "+ex.GetType().Name);RefreshStatus();}
        }
    }
}
#endif
