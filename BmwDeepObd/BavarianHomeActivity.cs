#if BAVARIAN_USB_BASELINE
using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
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
        private int _tab,_lastPrimaryTab;
        private Handler _handler;
        private Java.Lang.Runnable _poll;
        private string T(string en,string ru)=>_ru?ru:en;
        private int Dp(int n)=>BavarianUi.Dp(this,n);
        protected override void OnCreate(Bundle savedInstanceState)
        {
            BavarianUi.ApplyTheme(this);base.OnCreate(savedInstanceState);SupportActionBar?.Hide();
            _ru=BavarianLanguage.IsRussian(this);BavarianLanguage.EnsureEngineEnglish();
            _tab=savedInstanceState?.GetInt("tab",0)??Intent?.GetIntExtra("bavarian_tab",0)??0;
            _lastPrimaryTab=savedInstanceState?.GetInt("last_primary",0)??0;
            if(savedInstanceState!=null)for(int tab=0;tab<=4;tab++)_scrollByTab[tab]=savedInstanceState.GetInt("scroll_"+tab,0);
            Render();_handler=new Handler(Looper.MainLooper);_poll=new Java.Lang.Runnable(()=>{RefreshStatus();_handler.PostDelayed(_poll,1000);});
            _=LoadLibraryAsync();
        }
        protected override void OnNewIntent(Intent intent){base.OnNewIntent(intent);int tab=intent?.GetIntExtra("bavarian_tab",0)??0;if(tab==4&&_tab<4)_lastPrimaryTab=_tab;_tab=tab;Render();if(tab==2&&_ready){_opening=false;OpenFeature("live_vehicle");}}
        protected override void OnSaveInstanceState(Bundle state){if(_body?.Parent is ScrollView scroll)_scrollByTab[_tab]=scroll.ScrollY;state.PutInt("tab",_tab);state.PutInt("last_primary",_lastPrimaryTab);foreach(var pair in _scrollByTab)state.PutInt("scroll_"+pair.Key,pair.Value);base.OnSaveInstanceState(state);}
        protected override void OnResume(){base.OnResume();_opening=false;if(_returning&&(_tab==0||_tab==1)&&_lastRenderSnapshot!=OverviewSnapshot())Render(false);_returning=false;RefreshStatus();if(_poll!=null){_handler.RemoveCallbacks(_poll);_handler.PostDelayed(_poll,1000);}}
        protected override void OnPause(){_returning=true;if(_poll!=null)_handler.RemoveCallbacks(_poll);base.OnPause();}
        protected override void OnDestroy(){if(_poll!=null){_handler?.RemoveCallbacks(_poll);_poll.Dispose();_poll=null;}base.OnDestroy();}
        private string OverviewSnapshot(){var p=GetSharedPreferences("bavarian_overview",FileCreationMode.Private);return string.Join("|",p.All.OrderBy(k=>k.Key).Select(k=>k.Key+"="+k.Value));}
        private readonly Dictionary<int,int> _scrollByTab=new Dictionary<int,int>();
        private int _renderedTab=-1;
        private void Render(bool animate=true)
        {
            if(_renderedTab>=0&&_body?.Parent is ScrollView previous)_scrollByTab[_renderedTab]=previous.ScrollY;
            _lastRenderSnapshot=OverviewSnapshot();
            _tab=Math.Max(0,Math.Min(4,_tab));_gated.Clear();_libraryStatus=null;_connect=null;
            BavarianUi.Shell(this,_tab,_ru,i=>{if(i==_tab)return;if(i==4&&_tab<4)_lastPrimaryTab=_tab;_tab=i;Render();if(i==2&&_ready)OpenFeature("live_vehicle");},out _body);
            if(_tab==4){var edition=BavarianUi.Text(this,"BAVARIAN DIAGNOSTICS  /  2.6.1",12,true);edition.SetTextColor(BavarianUi.Blue);_body.AddView(edition);}
            string[] titles=_ru?new[]{"Автомобиль","Диагностика","Данные","Сервис","Настройки"}:new[]{"Vehicle","Diagnostics","Live Data","Service","Settings"};
            Text(titles[_tab],30,true,6);
            if(_tab==0)
            {
                var connection=new LinearLayout(this){Orientation=Orientation.Horizontal};connection.SetGravity(GravityFlags.CenterVertical);connection.SetPadding(Dp(12),Dp(4),Dp(4),Dp(4));connection.Background=BavarianUi.Shape(this,BavarianUi.Surface,18);_body.AddView(connection,new LinearLayout.LayoutParams(-1,-2){TopMargin=Dp(8)});
                _usb=BavarianUi.Text(this,"",13,true);connection.AddView(_usb,new LinearLayout.LayoutParams(0,-2,1));
                _connect=new Button(this){Text=T("Connect","Подключить")};BavarianUi.Style(_connect);_connect.Click+=(s,e)=>ShowConnection();connection.AddView(_connect,new LinearLayout.LayoutParams(-2,-2));
            }
            else
            {
                _usb=Text("",12,true,8);
                _usb.Clickable=true;_usb.Click+=(s,e)=>ShowConnection();
            }
            if(_tab==0)
            {
                var car=Card();
                var vehicleHeader=new LinearLayout(this){Orientation=Orientation.Horizontal};vehicleHeader.SetGravity(GravityFlags.CenterVertical);vehicleHeader.AddView(BavarianUi.Text(this,"BMW 530d",30,true),new LinearLayout.LayoutParams(0,-2,1));vehicleHeader.AddView(BavarianUi.Symbol(this,8,BavarianUi.Blue),new LinearLayout.LayoutParams(Dp(76),Dp(56)));car.AddView(vehicleHeader);
                car.AddView(BavarianUi.Text(this,"E60 · M57 · 160 kW · 2005",14));
                var prefs=GetSharedPreferences("bavarian_overview",FileCreationMode.Private);
                var vin=prefs.GetString("vin","");
                car.AddView(BavarianUi.Text(this,string.IsNullOrEmpty(vin)?T("Selected profile · VIN not read","Выбранный профиль · VIN не считан"):T("Saved VIN: ","Сохранённый VIN: ")+BavarianUsability.MaskVin(vin),11));
                _libraryStatus=BavarianUi.Text(this,"",12);car.AddView(_libraryStatus);
                var check=BavarianUi.Action(_body,T("Scan vehicle","Сканировать автомобиль"),(s,e)=>OpenFeature("smart_scan"),true);_gated.Add(check);
                Route(T("Vehicle information","Информация об автомобиле"),T("Equipment · VIN · saved profile","Комплектация · VIN · профиль"),()=>OpenFeature("discovery"));
                RenderVehicleSummary(prefs);

            }
            else if(_tab==1)
            {
                var scan=BavarianUi.Action(_body,T("Scan vehicle","Сканировать автомобиль"),(s,e)=>OpenFeature("smart_scan"),true);_gated.Add(scan);
                Route(T("Last scan results","Последние результаты"),T("Fault records · coverage","Ошибки · охват проверки"),OpenLastScan,false);
                Route(T("Diagnostic history","История диагностики"),T("Saved reports · PDF · comparison","Отчёты · PDF · сравнение"),ShowReports,false);
            }
            else if(_tab==2)
            {
                FeatureRoute("live_vehicle");
                Route(T("Recordings","Записи параметров"),"",()=>OpenFeature("logs"),false);
            }
            else if(_tab==3)
            {
                Section(T("Maintenance & actions","Обслуживание и операции"));
                ServiceTiles(new[]{"battery_read","cbs"},new[]{5,6});FeatureRoute("mileage");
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

                Route(T("Advanced","Дополнительно"),T("Engineering · display · demo","Инженерные функции · экран · демо"),ShowAdvanced,false);
                Route(T("About","О приложении"),"Bavarian Diagnostics 2.6.1",()=>new AndroidX.AppCompat.App.AlertDialog.Builder(this).SetTitle("BAVARIAN DIAGNOSTICS").SetMessage("2.6.1\n\n"+_report+"\n\nBased on Deep OBD / EdiabasLib · GPL-3.0").SetPositiveButton("OK",(d,a)=>{}).Show(),false);
            }
            RefreshStatus();UpdateLibrary();_renderedTab=_tab;if(_scrollByTab.TryGetValue(_tab,out int y)&&_body.Parent is ScrollView scroll)scroll.Post(new Java.Lang.Runnable(()=>scroll.ScrollTo(0,y)));if(animate)BavarianUi.Enter(_body);
        }
        private void AppearanceToggle(string key,string label,bool fallback)
        {
            var p=GetSharedPreferences("bavarian_home",FileCreationMode.Private);
            var row=new LinearLayout(this){Orientation=Orientation.Horizontal};row.SetGravity(GravityFlags.CenterVertical);row.SetPadding(Dp(14),Dp(10),Dp(14),Dp(10));row.Background=BavarianUi.Shape(this,BavarianUi.Surface,18);
            row.AddView(BavarianUi.Text(this,label,15,true),new LinearLayout.LayoutParams(0,-2,1));
            var toggle=new Android.Widget.Switch(this){Checked=p.GetBoolean(key,fallback)};toggle.ContentDescription=label;
            toggle.ThumbTintList=Android.Content.Res.ColorStateList.ValueOf(BavarianUi.White);
            toggle.TrackTintList=new Android.Content.Res.ColorStateList(new[]{new[]{Android.Resource.Attribute.StateChecked},Array.Empty<int>()},new[]{BavarianUi.Blue.ToArgb(),BavarianUi.Line.ToArgb()});
            toggle.CheckedChange+=(s,e)=>{p.Edit().PutBoolean(key,e.IsChecked).Apply();if(key=="haptics"&&e.IsChecked)BavarianUi.Feedback(toggle);if(key=="testing")Render(false);};
            row.AddView(toggle,new LinearLayout.LayoutParams(-2,-2));_body.AddView(row,new LinearLayout.LayoutParams(-1,-2){TopMargin=Dp(8)});
        }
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
            ("live_vehicle",T("Vehicle data","Данные автомобиля"),T("All selected parameters · one session","Все выбранные параметры · одна сессия")),
            ("live_engine",T("Engine","Двигатель"),T("Speed · pressure · temperature","Обороты · давление · температура")),
            ("live_egs",T("Transmission","Коробка передач"),T("Gear · temperature · speed","Передача · температура · обороты")),
            ("injectors",T("Cylinder corrections","Коррекции форсунок"),T("Six cylinders","Шесть цилиндров")),
            ("ima",T("Injector codes","Коды форсунок"),"IMA · "+T("Read only","Чтение")),
            ("glow",T("Glow system","Свечи накаливания"),T("Fault records","Записи ошибок")),
            ("adaptations",T("Transmission adaptations","Адаптации АКПП"),"GS19A · "+T("Read only","Чтение")),
            ("battery_read",T("Battery","Аккумулятор"),T("Charge · history","Заряд · история")),
            ("cbs",T("Service intervals","Сервисные интервалы"),T("Maintenance · selected resets","Обслуживание · сбросы")),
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
                    _opening=true;var intent=new Intent(this,typeof(BavarianVehicleActivity));intent.PutExtra("bavarian_mode","selected_scan");intent.PutExtra("bavarian_owner",4);intent.PutExtra("bavarian_groups",targets);StartActivity(intent);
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
            var labels=new[]{T("DDE engineering","Инженерный DDE"),T("EGS engineering","Инженерный EGS"),T("Manual PRG","Ручной PRG"),T("ECU library","Библиотека ECU"),"DEMO",T("Search functions","Поиск функций"),T("Full screen","Полный экран"),T("Animations","Анимации"),T("Legacy home widget preference","Прежняя настройка карточек"),T("Select ECU groups","Выбор блоков ECU"),T("ECU identification","Идентификация ECU"),T("Service overview","Обзор обслуживания")};
            new AndroidX.AppCompat.App.AlertDialog.Builder(this).SetTitle(T("Advanced","Дополнительно")).SetItems(labels,(d,a)=>{
                if(a.Which<3){if(_ready)Open(new[]{"engine","transmission","developer"}[a.Which]);}
                else if(a.Which==3)StartActivity(new Intent(this,typeof(BavarianEcuActivity)));
                else if(a.Which==4)OpenFeature("demo");
                else if(a.Which==5)SearchFunctions();
                else if(a.Which==9)ChooseGroups();else if(a.Which==10)OpenFeature("ecu_info");else if(a.Which==11)OpenFeature("health");
                else{var key=new[]{"fullscreen","animations","metrics"}[a.Which-6];var prefs=GetSharedPreferences("bavarian_home",FileCreationMode.Private);prefs.Edit().PutBoolean(key,!prefs.GetBoolean(key,key=="metrics"||key=="animations")).Apply();Render(false);}
            }).Show();
        }
        private void ShowReports()=>OpenFeature("pdf");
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
        public override void OnBackPressed()
        {
            if(_tab==4){_tab=_lastPrimaryTab;Render();return;}
            if(_tab!=0){_tab=0;Render();return;}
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

        private void RenderVehicleSummary(Android.Content.ISharedPreferences prefs)
        {
            Section(T("Vehicle condition","Состояние автомобиля"));
            BavarianScanSnapshot snapshot=null;
            try
            {
                string dir=Path.Combine(FilesDir.AbsolutePath,"bavarian-history");
                string path=Directory.Exists(dir)?Directory.GetFiles(dir,"*.scan.json").OrderByDescending(x=>x,StringComparer.Ordinal).FirstOrDefault():null;
                if(path!=null&&new FileInfo(path).Length<=512*1024)snapshot=System.Text.Json.JsonSerializer.Deserialize<BavarianScanSnapshot>(File.ReadAllText(path));
                string vin=prefs.GetString("vin","");
                if(snapshot?.Schema!=1||(!string.IsNullOrEmpty(vin)&&BavarianScanSnapshot.ValidVin(snapshot.Vin)&&snapshot.Vin!=vin))snapshot=null;
            }catch(Exception){snapshot=null;}
            string date=snapshot==null?"—":BavarianReportPresentation.Date(snapshot.Time);
            Text(snapshot==null?T("No saved vehicle scan","Нет сохранённой диагностики"):T("Saved scan · ","Сохранённая проверка · ")+date+(snapshot.Partial?T(" · Partial"," · Частичная"):"")+(!BavarianScanSnapshot.ValidVin(snapshot.Vin)?T(" · VIN unverified"," · VIN не подтверждён"):""),12,false,4);
            var card=Card();
            void Item(string title,string value,int icon,Android.Graphics.Color color,Action action)
            {
                var row=new LinearLayout(this){Orientation=Orientation.Horizontal};row.SetGravity(GravityFlags.CenterVertical);row.SetPadding(Dp(4),Dp(10),Dp(4),Dp(10));
                row.AddView(BavarianUi.Symbol(this,icon,BavarianUi.Blue),new LinearLayout.LayoutParams(Dp(26),Dp(26)){RightMargin=Dp(10)});
                var labels=new LinearLayout(this){Orientation=Orientation.Vertical};labels.AddView(BavarianUi.Text(this,title,15,true));var detail=BavarianUi.Text(this,value,12);detail.SetTextColor(color);labels.AddView(detail);row.AddView(labels,new LinearLayout.LayoutParams(0,-2,1));
                row.AddView(BavarianUi.Text(this,"›",22));row.Clickable=true;row.Focusable=true;row.Click+=(s,e)=>action();card.AddView(row);
                var rule=new View(this);rule.SetBackgroundColor(BavarianUi.Line);card.AddView(rule,new LinearLayout.LayoutParams(-1,Dp(1)));
            }
            void Faults(string label,int icon,params string[] modules)
            {
                var state=BavarianVehicleSummary.Summarize(snapshot,modules);var parts=new List<string>();
                if(state.Active>0)parts.Add(state.Active+T(" active"," активн."));
                if(state.Stored>0)parts.Add(state.Stored+T(" stored"," сохран."));
                if(state.Other>0)parts.Add(state.Other+T(" unknown"," неизвестн."));
                if(state.Unconfirmed>0)parts.Add(T("Unconfirmed ","Не подтверждено ")+state.Unconfirmed+"/"+state.Total);
                if(parts.Count==0)parts.Add(T("No recognized records","Нет распознанных записей"));
                var color=state.Active>0?BavarianUi.Danger:state.Stored>0||state.Other>0?BavarianUi.Warning:BavarianUi.Muted;
                Item(label,string.Join(" · ",parts),icon,color,OpenLastScan);
            }
            Faults(T("Engine","Двигатель"),2,"DDE");
            Faults(T("Transmission","Трансмиссия"),4,"EGS");
            Faults(T("Chassis","Шасси"),0,"DSC");
            Faults(T("Safety systems","Системы безопасности"),7,"SIM");
            Faults(T("Body and electronics","Кузов и электроника"),1,"CAS","KOMBI","LM","IHKA","PDC");
            string soc=prefs.GetString("battery_soc","—"),socTime=prefs.GetString("battery_soc_time","");
            Item(T("Battery","Аккумулятор"),soc=="—"?T("Not read","Не проверен"):soc+" · "+socTime+T(" · local saved reading"," · локальное показание"),5,BavarianUi.Muted,()=>OpenFeature("battery_read"));
            string cbs=prefs.GetString("cbs_overview",""),cbsTime=prefs.GetString("cbs_overview_time","");
            Item(T("Maintenance","Обслуживание"),string.IsNullOrEmpty(cbs)?T("Not read","Не проверено"):cbs+" · "+cbsTime+T(" · local record"," · локальная запись"),6,BavarianUi.Muted,()=>OpenFeature("cbs"));
            Text(T("Saved battery and service readings may be from another session; open the function for a current check.","АКБ и обслуживание — сохранённые локальные данные, не обязательно этой сессии. Для актуальных показаний откройте функцию."),11,false,6);
        }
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
                tile.Clickable=true;tile.Focusable=true;tile.Click+=(s,e)=>OpenFeature(id);tile.ContentDescription=feature.Title;_gated.Add(tile);row.AddView(tile,new LinearLayout.LayoutParams(0,-1,1){RightMargin=i%2==0?Dp(6):0});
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
                var parts=value.Split(new[]{'\n'},2);var t=BavarianUi.Text(this,parts[0],parts[0].Length>9?19:23,true);t.SetTextColor(BavarianUi.White);c.AddView(t);if(parts.Length>1)c.AddView(BavarianUi.Text(this,parts[1],11));
                row.AddView(c,new LinearLayout.LayoutParams(0,-1,1){RightMargin=Dp(4)});
            }
            Metric(label1,value1,action1);Metric(label2,value2,action2);
        }
        private void Open(string mode)
        {
            if(_opening)return;
            bool autoStart=false;
            if(mode=="smart_scan"||mode=="vehicle_scan")
            {
                try{autoStart=BavarianConnection.Ready(this,Manager,BavarianConnection.Endpoint(this,Manager));}catch(Exception){}
            }
            _opening=true;
            var intent=new Intent(this,typeof(BavarianVehicleActivity));intent.PutExtra("bavarian_mode",mode);intent.PutExtra("bavarian_owner",_tab==4?4:BavarianUsability.OwnerTab(mode));
            if(autoStart)intent.PutExtra("bavarian_autostart",true);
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
