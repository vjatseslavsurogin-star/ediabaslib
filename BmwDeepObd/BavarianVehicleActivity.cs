#if BAVARIAN_USB_BASELINE
using System;
using System.IO;
using System.Diagnostics;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Threading;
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
    [BroadcastReceiver(Exported = false)]
    public class BavarianUsbPermissionReceiver : BroadcastReceiver
    {
        public override void OnReceive(Context context, Intent intent) { }
    }

    [Activity(Label = "Vehicle diagnostics", Exported = false,
        Name = ActivityCommon.AppNameSpace + "." + nameof(BavarianVehicleActivity))]
    public partial class BavarianVehicleActivity : AppCompatActivity
    {
        private static readonly SemaphoreSlim TransportLock = new SemaphoreSlim(1, 1);
        private static readonly Dictionary<string,string> Approved = new Dictionary<string,string>(StringComparer.Ordinal)
        {
            ["d50m57c0.prg"]="9da5becea95792b7befba23aa4731bc8cb0ef9ae4f857a5565af595e2a0ecbfe",
            ["d50m57d0.prg"]="75751edc17d26199a2300015fc93d2f91d3ad6bd9c208a6595f0e274b615adc4",
            ["d50m57e0.prg"]="7d3964204c5f6c9f6ba630585d7754ea57b5c5a5adc1cb8d3177a0b2f19370a4",
            ["d60m57a0.prg"]="5e9ac1f8ff66975d22d74c16a5d3904f3b6177c5610f48ad3cac0e33400fd58c",
            ["d60m57d0.prg"]="05039bb238c7ebc4bd8acbda18530e8f4936537cafbec86ea8d1a49c179fbfe0",
            ["d62m57a0.prg"]="2c8597349da72e11780d6c1ec2029fab152ac55640c11fa0379de7cbce95d082",
            ["d62m57b0.prg"]="5470bf3de295eca45d903fd1434ec4a1c2714aa300d4b1dce6c19884fc65af32",
            ["gs19.prg"]="48b54e3e6505f53e28e4ac827a420e630eea620dd403488afe1c027ebd6cb235",
            ["gs19a.prg"]="a4e8e1280a46db684607a5456f8831683eb7ef563236b544ca388c44dd58c266",
            ["gs19b.prg"]="a7fd76d1ca9a7c8947df65d03ee038e995af5f3afc9ab0aa321e37f8f11bb0bd",
            ["gs19d.prg"]="a49b6a6f0d036faaa47a6cc34dcb9d1f3b71affa62f37228dfd841cf28ec5b1e"
        };
        private static readonly Dictionary<string,string> Groups = new Dictionary<string,string>(StringComparer.Ordinal)
        {
            ["d_motor.grp"]="f5646d3147a8e96d6a4c9b40eae746f8f1a0d23e0a7897f94c2583790bbac73a",
            ["d_egs.grp"]="9d59ca58c01d052fc5680e6f9030ac52a95924a0b60143b4c331f3795ebf7df4"
        };
        private string _group, _resolved;
        private bool _health;
        private string[] _scopedGroups,_lastScanTargets;
        private string _lastScanVin;
        private Button _retryScan;
        private bool _customScan;
        private bool _faultScreen, _fullScan, _dashboard, _injectors, _serviceScreen, _adaptations;
        private Button _adaptButton;
        private Button _cancelScan,_actions;
        private CheckBox _readDetails;
        private Button _milButton,_historyButton,_clearUnified;
        private TextView _milText;
        private readonly Dictionary<string,(string Variant,string Identity)> _scanIdentities=new Dictionary<string,(string,string)>();
        private string _scanDevice;
        private string HistoryDir=>Path.Combine(FilesDir.AbsolutePath,"bavarian-history");
        private Button _chooseSignals;
        private TextView _selectedSummary;
        private string[] _selectedSignals;
        private string[] BaseSignals=>_group=="d_egs.grp"?GearboxJobs:EngineJobs;
        private string[] AvailableSignals=>BaseSignals.Concat(_group=="d_egs.grp"?GearboxExtra:EngineExtra).Distinct(StringComparer.Ordinal).ToArray();
        private static bool ExtraFor(string variant,string job)=>
            (variant=="d50m57e0.prg"&&EngineExtra.Contains(job))||(variant=="gs19a.prg"&&GearboxExtra.Contains(job));
        private Button _scanAll;
        private BavarianFaultPanel _faultPanel;
        private TextView _detected;
        private bool AutoMode => _group != null;
        private static bool VariantMatches(string group,string name) =>
            BavarianScanCatalog.IsExtended(group)?BavarianScanCatalog.TryVariantHash(group,name,out _):
            Approved.ContainsKey(name) && (group=="d_motor.grp" ? name.StartsWith("d",StringComparison.Ordinal) :
            group=="d_egs.grp" && name.StartsWith("gs19",StringComparison.Ordinal));
        private static readonly string[] EngineJobs =
        {
            "STATUS_MOTORDREHZAHL","STATUS_KUEHLMITTELTEMPERATUR","STATUS_LADEDRUCK_IST",
            "STATUS_LADEDRUCK_SOLL","STATUS_RAILDRUCK_IST","STATUS_RAILDRUCK_SOLL","STATUS_UBATT"
        };
        private static readonly string[] GearboxJobs = { "STATUS_GETRIEBETEMPERATUR", "STATUS_ISTGANG" };
        private static readonly string[] EngineExtra = { "STATUS_LUFTMASSE_IST", "STATUS_LUFTMASSE_SOLL", BavarianLiveFrame.InjectorJob, "STATUS_ATMOSPHAERENDRUCK", "STATUS_ANSAUGLUFTTEMPERATUR", "STATUS_KRAFTSTOFFTEMPERATUR", "STATUS_PWG_POTI_1" };
        private static readonly string[] AdaptationJobs={"STATUS_ADAPTIONSWERTE_PF","STATUS_ADAPTIONSWERTE_SF","STATUS_ADAPTIONSWERTE_PFN"};
        private static readonly string[] GearboxExtra = { "STATUS_WH_POSITION", "STATUS_GETRIEBEPOSITION", "STATUS_TURBINENDREHZAHL", "STATUS_MOTORDREHZAHL", "STATUS_WK", "STATUS_ABTRIEBSDREHZAHL", "STATUS_FAHRPEDALWINKEL", "STATUS_MOTORISTMOMENT", "STATUS_MOTORSOLLMOMENT", "STATUS_BATTERIESPANNUNG" };
        private Button _live, _stopLive, _extra, _csv;
        private BavarianLivePanel _panel;
        private string _csvExport,_sessionCsv;
        private bool _autoScanPending;
        private ProgressBar _scanProgress;
        private bool _liveRunning;
        private int _liveGeneration;
        private string CsvDir=>Path.Combine(FilesDir.AbsolutePath,"bavarian-csv");
        private string CsvPrefix=>_group=="d_egs.grp"?"egs":"dde";
        private const int CsvRequest=611;
        private LinearLayout _body;
        private Spinner _variant;
        private TextView _state, _output;
        private CheckBox _confirm;
        private string _fingerprint;
        private readonly Handler _handler = new Handler(Looper.MainLooper);
        private Java.Lang.Runnable _poll;
        private string _activeDevice;
        private bool _visible;
        private int _ok, _failed;
        private TextView _stats;
        private string LogPath => Path.Combine(FilesDir.AbsolutePath,"bavarian-test.log");
        private Button _permission, _ident, _faults, _snapshot;
        private string _identified, _deviceName;
        private bool _busy, _ru;
        private CancellationTokenSource _cancel;
        private string Root => Path.Combine(FilesDir.AbsolutePath,"local-ecu");
        private string T(string en,string ru)=>_ru?ru:en;
        private int Dp(int n)=>(int)(n*Resources.DisplayMetrics.Density+0.5f);

        protected override void OnCreate(Bundle savedInstanceState)
        {
            BavarianUi.ApplyTheme(this);base.OnCreate(savedInstanceState);
            _ru=BavarianLanguage.IsRussian(this);
            string requested=Intent?.GetStringExtra("bavarian_mode");
            if(requested=="discovery"){CreateDiscovery();return;}
            if(requested=="live_vehicle"){CreateUnifiedLive();return;}
            _smartScan=requested=="smart_scan"||requested=="vehicle_scan";
            _autoScanPending=savedInstanceState==null&&_smartScan&&(Intent?.GetBooleanExtra("bavarian_autostart",false)??false);
            if(IsMaintenanceMode(requested)){CreateMaintenance(requested);return;}
            _health=requested=="health";
            _scopedGroups=requested switch {"fault_engine"=>new[]{"d_motor.grp"},"fault_gearbox"=>new[]{"d_egs.grp"},"fault_chassis"=>new[]{"d_dsc.grp"},"fault_climate"=>new[]{"d_klima.grp"},"fault_body"=>new[]{"d_cas.grp","d_kombi.grp","d_lm.grp","d_ccc.grp","d_pdc.grp"},_=>null};
            _customScan=requested=="selected_scan";
            if(_customScan)
            {
                var wanted=Intent?.GetStringArrayExtra("bavarian_groups")??Array.Empty<string>();
                _scopedGroups=BavarianScanCatalog.DiscoveryGroups.Where(wanted.Contains).ToArray();
            }
            _fullScan=requested=="vehicle_scan"||_health||_smartScan;
            _serviceScreen=requested=="service";
            _faultScreen=requested=="faults"||requested=="history"||_fullScan||_serviceScreen||_scopedGroups!=null;
            _injectors=requested=="injectors";_adaptations=requested=="adaptations";
            _dashboard=requested=="live_engine"||requested=="live_egs"||_injectors;
            _group=requested=="engine"||requested=="live_engine"||_injectors?"d_motor.grp":requested=="transmission"||requested=="live_egs"||_adaptations?"d_egs.grp":null;
            if(_dashboard)
            {
                string saved=GetSharedPreferences("bavarian_dashboard",FileCreationMode.Private)?.GetString(_group,"");
                _selectedSignals=AvailableSignals.Where(j=>(saved??"").Split(',').Contains(j)).ToArray();
                if(_selectedSignals.Length==0)_selectedSignals=BaseSignals.ToArray();
                if(_injectors)_selectedSignals=new[]{"STATUS_MOTORDREHZAHL","STATUS_KUEHLMITTELTEMPERATUR",BavarianLiveFrame.InjectorJob};
            }
            SupportActionBar?.Hide();
            BavarianUi.Shell(this,Intent?.GetIntExtra("bavarian_owner",BavarianUsability.OwnerTab(requested))??BavarianUsability.OwnerTab(requested),_ru,i=>{
                if(_busy){_output.Text=T("Stop the current request before navigating.","Сначала остановите текущий запрос.");return;}
                BavarianUi.NavigateHome(this,i);
            },out _body);
            _busyIndicator=new ProgressBar(this,null,Android.Resource.Attribute.ProgressBarStyleHorizontal){Indeterminate=true,Visibility=ViewStates.Gone};
            _busyIndicator.IndeterminateTintList=Android.Content.Res.ColorStateList.ValueOf(BavarianUi.Blue);_body.AddView(_busyIndicator,new LinearLayout.LayoutParams(-1,Dp(4)));
            if(_faultScreen)
            {
                AddText(_health?T("Vehicle health check","Комплексная проверка"):_scopedGroups!=null?string.Join(" / ",_scopedGroups.Select(BavarianScanCatalog.Module)):_serviceScreen?T("Fault memory actions","Действия с ошибками"):_fullScan?T("Vehicle scan","Диагностика автомобиля"):T("Quick diagnostics","Быстрая диагностика"),26);
                _state=AddText("",15);
                _permission=AddButton(T("Connect adapter","Подключить адаптер"),(s,e)=>RequestUsb());
                _readDetails=new CheckBox(this){Text=T("Detailed DDE / EGS","Подробно DDE / EGS")};
                BavarianUi.Checkbox(_readDetails);_body.AddView(_readDetails);_readDetails.Visibility=ViewStates.Gone;
                _scanAll=AddButton(_health?T("Start check","Начать проверку"):_scopedGroups!=null?T("Read faults","Прочитать ошибки"):_fullScan?T("Start diagnostics","Начать диагностику"):T("Read DDE + EGS","Прочитать DDE + EGS"),async(s,e)=>await ScanFaultsAsync());
                BavarianUi.Style(_scanAll,true);
                _cancelScan=AddButton(T("Stop","Остановить"),(s,e)=>_cancel?.Cancel());
                _retryScan=AddButton(T("Retry modules","Повторить блоки"),async(s,e)=>{var unconfirmed=_faultPanel.UnconfirmedModules();var retry=(_lastScanTargets??Array.Empty<string>()).Where(g=>unconfirmed.Contains(BavarianScanCatalog.Module(g))).ToArray();if(retry.Length>0)await ScanFaultsAsync(retry);});_retryScan.Visibility=ViewStates.Gone;
                _scanProgress=new ProgressBar(this,null,Android.Resource.Attribute.ProgressBarStyleHorizontal){Max=100,Progress=0,Visibility=ViewStates.Gone};
                _body.AddView(_scanProgress,new LinearLayout.LayoutParams(-1,Dp(8)));
                _output=AddText("",14);
                _faultPanel=new BavarianFaultPanel(this,_ru);
                if(!_serviceScreen)_body.AddView(_faultPanel);
                _milText=AddText(T("MIL: not read","Check Engine: не считан"),16);
                _milButton=AddButton(T("Read MIL · OBD Mode 01","Читать Check Engine · OBD Mode 01"),async(s,e)=>await ReadMilAsync());
                _historyButton=AddButton(T("Scan history","История диагностики"),(s,e)=>ShowHistory());
                var share=AddButton(T("Share developer report","Поделиться инженерным отчётом"),(s,e)=>ShareReport());
                _historyButton.Visibility=share.Visibility=ViewStates.Gone;
                _milText.Visibility=_milButton.Visibility=_serviceScreen?ViewStates.Visible:ViewStates.Gone;
                _clearUnified=AddButton(T("Clear DDE / EGS faults","Удалить ошибки DDE / EGS"),(s,e)=>ConfirmClearSupported());_clearUnified.Visibility=ViewStates.Gone;
                _clearHint=AddText("",12);
                _actions=AddButton(T("More  ···","Ещё  ···"),(s,e)=>ShowFaultActions());
                BavarianUi.HeaderAction(_body,_actions,T("Actions","Действия"));AddTestExportButton();BavarianUi.PinControls(_body,_scanAll,_cancelScan,_directZip);
                if(_serviceScreen){_faultPanel.Visibility=ViewStates.Gone;_body.AddView(_faultPanel);}
                _poll=new Java.Lang.Runnable(()=>{if(!_visible)return;Refresh();_handler.PostDelayed(_poll,1000);});
                Refresh();
                if(requested=="history")_handler.Post(new Java.Lang.Runnable(ShowHistory));
                return;
            }
            AddText(_injectors?T("Cylinder smooth running","Коррекции цилиндров"):_dashboard?(_group=="d_motor.grp"?T("Engine parameters","Параметры двигателя"):T("Transmission parameters","Параметры АКПП")):AutoMode ? (_group=="d_motor.grp"?T("Engine · DDE","Двигатель · DDE"):T("Transmission · EGS","АКПП · EGS")) : T("Developer mode · USB","Инженерный режим · USB"),24);
            if(!_dashboard)AddText(T("READ ONLY / EXPERIMENTAL","ТОЛЬКО ЧТЕНИЕ / ТЕСТОВЫЙ РЕЖИМ"),14);
            if(!_dashboard)AddText(AutoMode?T("Park safely, ignition on. Connect one K+DCAN cable. The ECU variant is detected automatically.","Автомобиль должен стоять, зажигание включено. Подключите один K+DCAN. Вариант ECU определяется автоматически."):T("Park safely, ignition on. Select a known ECU variant. Connect only one K+DCAN cable.","Автомобиль должен стоять, зажигание включено. Выберите известный вариант ECU. Подключите один K+DCAN."),15);
            _state=AddText("",15);
            _permission=AddButton(T("Connect adapter","Подключить адаптер"),(s,e)=>RequestUsb());
            _variant=new Spinner(this);
            var variants=Approved.Keys.Where(n=>File.Exists(Path.Combine(Root,n))).ToArray();
            var adapter=new ArrayAdapter<string>(this,Android.Resource.Layout.SimpleSpinnerItem,variants);
            adapter.SetDropDownViewResource(Android.Resource.Layout.SimpleSpinnerDropDownItem);
            _variant.Adapter=adapter;
            if(!AutoMode)_body.AddView(_variant);
            _detected=AddText("",14);if(_dashboard)_detected.Visibility=ViewStates.Gone;
            if(AutoMode)
            {
                string last=GetSharedPreferences("bavarian_ident",FileCreationMode.Private)?.GetString(_group,null);
                _detected.Text=last==null?T("No ECU identified yet.","Блок ещё не определён."):T("Last detected (not verified now): ","Ранее обнаружен (сейчас не проверен): ")+last;
            }
            _ident=AddButton(AutoMode?T("Connect / detect ECU","Подключить / определить ECU"):T("Identify ECU (IDENT)","Идентификация ECU"),async(s,e)=>await RunAsync("IDENT"));
            _confirm=new CheckBox(this){Text=T("I checked the identification and selected ECU variant","Я проверил идентификацию и выбранный вариант ECU"),Enabled=false};
            BavarianUi.Checkbox(_confirm);if(!AutoMode)_body.AddView(_confirm);
            _confirm.CheckedChange+=(s,e)=>Refresh();
            _faults=AddButton(T("Read fault memory","Чтение ошибок"),async(s,e)=>await RunAsync("FS_LESEN"));
            _snapshot=AddButton(T("Read parameters once","Прочитать параметры"),async(s,e)=>await RunAsync("SNAPSHOT"));
            if(_dashboard){_faults.Visibility=ViewStates.Gone;_snapshot.Visibility=ViewStates.Gone;}
            if(_dashboard)
            {
                if(!_injectors)_chooseSignals=AddButton(T("Edit sensor selection","Выбрать параметры"),(s,e)=>ChooseSignals());
                if(_injectors)AddText(T("Parked · warm idle · experimental","Стоянка · прогретый ХХ · тест"),12);
                _selectedSummary=AddText("",12);UpdateSelectionLabel();if(_injectors)_selectedSummary.Visibility=ViewStates.Gone;
            }
            _live=AddButton(T("Start monitoring","Начать мониторинг"),async(s,e)=>{if(_dashboard&&_identified==null)await RunAsync("IDENT");if(_identified!=null&&_visible&&!IsFinishing)await RunAsync("LIVE");});
            BavarianUi.Style(_live,true);
            if(_dashboard)_ident.Visibility=ViewStates.Gone;
            _stopLive=AddButton(T("Stop live data","Остановить Live Data"),(s,e)=>_cancel?.Cancel());
            _extra=AddButton(T("Extra signals · experimental","Дополнительные сигналы · эксперимент"),async(s,e)=>await RunAsync("EXTRA"));
            if(_dashboard)_extra.Visibility=ViewStates.Gone;
            _csv=AddButton(T("Export latest CSV","Сохранить последний CSV"),(s,e)=>ExportCsv());
            if(_adaptations)_adaptButton=AddButton(T("Read adaptations · raw ECU fields","Читать адаптации · поля ECU"),async(s,e)=>{if(_identified==null)await RunAsync("IDENT");if(_visible&&!IsFinishing&&!IsDestroyed&&_resolved=="gs19a.prg")await RunAsync("ADAPTATIONS");else _output.Text=T("GS19A required","Требуется GS19A");});
            _panel=new BavarianLivePanel(this,_group=="d_egs.grp");
            _panel.Visibility=_dashboard?ViewStates.Visible:ViewStates.Gone;
            if(_dashboard)_panel.ShowSelection(_selectedSignals);
            _body.AddView(_panel);
            var disconnect=AddButton(T("Cancel / disconnect","Отмена / отключение"),(s,e)=>{ResetIdentity();_cancel?.Cancel();Refresh();});
            if(_dashboard)disconnect.Visibility=ViewStates.Gone;
            _stats=AddText("",13);
            var shareReport=AddButton(T("Share developer report","Поделиться инженерным отчётом"),(s,e)=>ShareReport());
            var clearReport=AddButton(T("Clear local test report","Очистить локальный отчёт"),(s,e)=>{
                if(_busy)return;
                new AndroidX.AppCompat.App.AlertDialog.Builder(this).SetMessage("Delete local diagnostic report?").SetPositiveButton("Delete",(d,a)=>{try{File.Delete(LogPath);_ok=_failed=0;Refresh();}catch(Exception ex){_output.Text=BavarianLanguage.Error("Report deletion failed",ex);}}).SetNegativeButton("Cancel",(d,a)=>{}).Show();
            });
            if(_dashboard){shareReport.Visibility=clearReport.Visibility=_stats.Visibility=ViewStates.Gone;_actions=AddButton(T("More  ···","Ещё  ···"),(s,e)=>{if(!_busy)ShowLiveActions();});BavarianUi.HeaderAction(_body,_actions,T("Actions","Действия"));AddTestExportButton();BavarianUi.PinControls(_body,_live,_stopLive,_directZip);}
            _output=AddText("",14);
            _poll=new Java.Lang.Runnable(()=>{if(!_visible)return;Refresh();_handler.PostDelayed(_poll,1000);});
            if(!AutoMode)_variant.ItemSelected+=(s,e)=>{ResetIdentity();Refresh();};
            Refresh();
        }

        protected override void OnResume(){base.OnResume();_visible=true;if(_state!=null)Refresh();if(_poll!=null){_handler.RemoveCallbacks(_poll);_handler.PostDelayed(_poll,1000);}
            if(_autoScanPending){_autoScanPending=false;Intent?.RemoveExtra("bavarian_autostart");_handler.Post(new Java.Lang.Runnable(async()=>{if(_visible&&!IsFinishing&&!IsDestroyed&&!_busy)await ScanFaultsAsync();}));}
        }
        protected override void OnStop(){_screenHeld=false;Window.ClearFlags(WindowManagerFlags.KeepScreenOn);InvalidateCbs();_maintenanceIdentity=null;_maintenanceReadAt=0;_visible=false;_scanIdentities.Clear();if(_poll!=null)_handler.RemoveCallbacks(_poll);_cancel?.Cancel();ResetIdentity();base.OnStop();}
        protected override void OnDestroy(){if(_poll!=null){_handler.RemoveCallbacks(_poll);_poll.Dispose();_poll=null;}_cancel?.Cancel();base.OnDestroy();}
        private void ResetIdentity(){bool had=_identified!=null;_identified=null;_deviceName=null;_fingerprint=null;_resolved=null;if(had&&_detected!=null)_detected.Text=T("ECU not currently verified.","Блок сейчас не подтверждён.");if(_confirm!=null&&_confirm.Checked)_confirm.Checked=false;}
        private ProgressBar _busyIndicator;
        private TextView _clearHint;
        private TextView AddText(string text,int size)
        {
            int fontSize=size>=24?(text.Length>23?25:29):size;
            var v=BavarianUi.Text(this,text,fontSize,size>=24);
            v.SetTextIsSelectable(true);
            var lp=new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent,ViewGroup.LayoutParams.WrapContent){TopMargin=Dp(12)};
            _body.AddView(v,lp);return v;
        }
        private Button AddButton(string label,EventHandler click)
        {
            return BavarianUi.Action(_body,label,click);
        }
        private UsbManager Manager=>GetSystemService(UsbService) as UsbManager;
        private BavarianEndpoint GetDevice(UsbManager manager)=>BavarianConnection.Endpoint(this,manager);
        private bool Ready(UsbManager manager,BavarianEndpoint endpoint)=>BavarianConnection.Ready(this,manager,endpoint);
        private string Selected=>_group??_variant?.SelectedItem?.ToString();
        private void Refresh()
        {
            UpdateDiagnosticScreenPower();
            if(_unified){RefreshUnifiedLive();return;}
            if(_discovery){RefreshDiscovery();return;}
            RefreshTestExportButton();
            if(_busyIndicator!=null)_busyIndicator.Visibility=_busy?ViewStates.Visible:ViewStates.Gone;
            if(_maintenanceMode!=null){RefreshMaintenance();return;}
            bool permitted=false;
            try
            {
                var manager=Manager; var device=GetDevice(manager);
                permitted=device!=null && Ready(manager,device);
                if(device==null || device.DeviceName!=_deviceName || !permitted){ResetIdentity();}
                if(_busy&&(!permitted||device?.DeviceName!=_activeDevice))_cancel?.Cancel();
                if(_faultScreen&&(!permitted||(_scanDevice!=null&&device?.DeviceName!=_scanDevice)))_scanIdentities.Clear();
                _state.SetTextColor(_busy?BavarianUi.Blue:!permitted?BavarianUi.Muted:_identified==null?BavarianUi.Warning:BavarianUi.Green);
                _state.Text=_busy?T("● Reading…","● Чтение…"):!permitted?T("○ Disconnected","○ Нет подключения"):_identified==null?T("● Adapter ready · ECU unchecked","● Адаптер готов · ECU не проверен"):T("● ECU identified","● ECU определён");
            }
            catch(Exception){_state.Text=T("USB check failed.","Ошибка проверки USB.");ResetIdentity();_cancel?.Cancel();}
            _permission.Enabled=!_busy;
            _permission.Visibility=!permitted&&!_busy?ViewStates.Visible:ViewStates.Gone;

            if(permitted&&!_busy&&BavarianConnection.IsBluetooth(this)&&_identified==null)_state.Text=T("● Bluetooth selected · experimental","● Bluetooth выбран · тест");
            if(_faultScreen)
            {
                _scanAll.Enabled=!_busy&&permitted;
                _scanAll.Visibility=_busy?ViewStates.Gone:ViewStates.Visible;
                _cancelScan.Visibility=_busy?ViewStates.Visible:ViewStates.Gone;
                if(_retryScan!=null){int count=_faultPanel?.UnconfirmedModules().Length??0;_retryScan.Visibility=ViewStates.Gone;_retryScan.Enabled=permitted&&!_busy;_retryScan.Text=T("Retry unconfirmed groups","Повторить неподтверждённые группы")+" ("+count+")";}
                _actions.Enabled=!_busy;
                _readDetails.Enabled=!_busy;
                _milButton.Enabled=!_busy&&permitted;
                _clearUnified.Enabled=BavarianUsability.CanOfferClear(_busy,permitted,BavarianConnection.IsBluetooth(this),_scanIdentities.ContainsKey("d_motor.grp"),_scanIdentities.ContainsKey("d_egs.grp"),_scopedGroups);
                _clearUnified.Visibility=_clearUnified.Enabled?ViewStates.Visible:ViewStates.Gone;
                if(_clearHint!=null){_clearHint.Visibility=!_busy&&_clearUnified.Visibility==ViewStates.Visible?ViewStates.Visible:ViewStates.Gone;_clearHint.Text=T("Engine off · ignition on · backup before clearing","Двигатель заглушён · зажигание включено · резервная копия");}
                _historyButton.Enabled=!_busy;
                if(!_busy)_state.Text=permitted?(BavarianConnection.IsBluetooth(this)?T("● Bluetooth selected · experimental","● Bluetooth выбран · тест"):T("● Adapter connected · ready to scan","● Адаптер подключён · можно читать")):T("○ Not connected · Home","○ Нет подключения · Главная");
                return;
            }
            _variant.Enabled=!_busy;
            _ident.Enabled=!_busy&&permitted&&Selected!=null;
            bool identified=permitted&&Selected!=null&&Selected==_identified;
            _confirm.Enabled=!_busy&&identified;
            bool ready=!_busy&&identified&&(AutoMode||_confirm.Checked);
            _faults.Enabled=ready;_snapshot.Enabled=ready;
            bool verifiedVariant=_resolved=="d50m57e0.prg"||_resolved=="gs19a.prg";
            _live.Enabled=_dashboard?!_busy&&permitted&&(_identified==null||verifiedVariant):ready&&AutoMode&&verifiedVariant;
            if(_dashboard){_live.Visibility=_busy?ViewStates.Gone:ViewStates.Visible;_stopLive.Visibility=_busy?ViewStates.Visible:ViewStates.Gone;_actions.Enabled=!_busy;}
            _extra.Enabled=ready&&AutoMode&&verifiedVariant;
            if(_adaptButton!=null)_adaptButton.Enabled=_visible&&!_busy&&permitted&&(_identified==null||_resolved=="gs19a.prg");
            _stopLive.Enabled=_busy;
            if(_chooseSignals!=null){_chooseSignals.Enabled=!_busy;_chooseSignals.Visibility=_dashboard&&_busy?ViewStates.Gone:ViewStates.Visible;}
            if(_dashboard){_csv.Visibility=ViewStates.Gone;if(_selectedSummary!=null)_selectedSummary.Visibility=ViewStates.Gone;}
            _csv.Enabled=!_busy&&AutoMode&&LatestCsv()!=null;
            _stats.Text="Jobs: "+_ok+" OK / "+_failed+" failed (this screen)";
        }
        private bool _screenHeld;
        private void UpdateDiagnosticScreenPower(){bool hold=_visible&&_busy&&GetSharedPreferences("bavarian_home",FileCreationMode.Private).GetBoolean("keep_awake",true);if(_screenHeld==hold)return;_screenHeld=hold;if(hold)Window.AddFlags(WindowManagerFlags.KeepScreenOn);else Window.ClearFlags(WindowManagerFlags.KeepScreenOn);}
        private void ShowFaultActions()
        {
            if(_busy)return;
            var labels=new List<string>();var actions=new List<Action>();
            void Add(Button button,Action action){if(button.Enabled&&button.Visibility!=ViewStates.Visible){labels.Add(button.Text);actions.Add(action);}}
            Add(_milButton,async()=>await ReadMilAsync());
            labels.Add(T("History","История"));actions.Add(OpenUnifiedHistory);
            if(!_serviceScreen){labels.Add((_readDetails.Checked?"✓ ":"")+_readDetails.Text);actions.Add(()=>_readDetails.Checked=!_readDetails.Checked);}
            var unconfirmed=_faultPanel.UnconfirmedModules();
            var retry=(_lastScanTargets??Array.Empty<string>()).Where(g=>unconfirmed.Contains(BavarianScanCatalog.Module(g))).ToArray();
            if(retry.Length>0&&(_retryScan==null||_retryScan.Visibility!=ViewStates.Visible))
            {
                labels.Add(T("Retry unconfirmed groups","Повторить неподтверждённые группы")+" ("+retry.Length+")");
                actions.Add(()=>new AndroidX.AppCompat.App.AlertDialog.Builder(this).SetTitle(T("Retry scan","Повторное чтение"))
                    .SetMessage(T("Read only these groups. Merge with the current results only if the same VIN is confirmed. Previous history is retained.","Прочитать только эти группы. Объединение с текущим результатом только при подтверждении того же VIN. Предыдущая история сохранится."))
                    .SetPositiveButton(T("Read","Читать"),async(d,a)=>await ScanFaultsAsync(retry)).SetNegativeButton(T("Cancel","Отмена"),(d,a)=>{}).Show());
            }
            AddTestExport(labels,actions);
            labels.Add(T("Share developer report","Поделиться инженерным отчётом"));actions.Add(ShareReport);
            BavarianUi.Sheet(this,T("Actions","Действия"),labels.ToArray(),i=>actions[i](),_ru);
        }
        private void ShowLiveActions()
        {
            var labels=new List<string>();var actions=new List<Action>();
            if(LatestCsv()!=null){labels.Add(T("Export this session CSV","Экспорт CSV этой сессии"));actions.Add(ExportCsv);}
            AddTestExport(labels,actions);
            labels.Add(T("ECU details","Информация о блоке"));actions.Add(()=>new AndroidX.AppCompat.App.AlertDialog.Builder(this).SetTitle(T("ECU details","Информация о блоке")).SetMessage(_detected?.Text??"—").SetPositiveButton("OK",(d,a)=>{}).Show());
            labels.Add(T("Developer report","Инженерный отчёт"));actions.Add(ShareReport);
            BavarianUi.Sheet(this,T("Actions","Действия"),labels.ToArray(),i=>actions[i](),_ru);
        }
        private void UpdateSelectionLabel()
        {
            _selectedSummary.Text=_selectedSignals.Length+" / "+AvailableSignals.Length+T(" sensor groups selected"," групп параметров выбрано");
        }
        private void ChooseSignals()
        {
            if(_busy||!_dashboard)return;
            var options=new LinearLayout(this){Orientation=Orientation.Vertical};
            options.SetPadding(Dp(16),Dp(8),Dp(16),Dp(8));
            var checks=AvailableSignals.Select(j=>new CheckBox(this){Text=BavarianLiveFrame.Label(j,_ru)+(BaseSignals.Contains(j)?"":T(" · experimental"," · тест")),Checked=_selectedSignals.Contains(j)}).ToArray();
            foreach(var check in checks){BavarianUi.Checkbox(check);options.AddView(check);}
            var scroll=new ScrollView(this);scroll.AddView(options);
            new AndroidX.AppCompat.App.AlertDialog.Builder(this).SetTitle(T("Select sensors","Выбор параметров")).SetView(scroll)
                .SetPositiveButton(T("Save","Сохранить"),(d,a)=>{
                    var selection=AvailableSignals.Where((j,i)=>checks[i].Checked).ToArray();
                    if(selection.Length==0){_output.Text=T("Select at least one sensor.","Выберите хотя бы один параметр.");return;}
                    _selectedSignals=selection;
                    GetSharedPreferences("bavarian_dashboard",FileCreationMode.Private)?.Edit()?.PutString(_group,string.Join(",",selection))?.Apply();
                    UpdateSelectionLabel();_panel.ShowSelection(selection);
                }).SetNegativeButton(T("Cancel","Отмена"),(d,a)=>{}).Show();
        }
        private string LatestCsv()
        {
            try {return BavarianUsability.SessionCsv(_sessionCsv,File.Exists);}
            catch(IOException){return null;}
        }
        private void ExportCsv()
        {
            if(_busy)return;
            _csvExport=LatestCsv();
            if(_csvExport==null)return;
            var intent=new Intent(Intent.ActionCreateDocument);
            intent.AddCategory(Intent.CategoryOpenable);intent.SetType("text/csv");
            intent.PutExtra(Intent.ExtraTitle,Path.GetFileName(_csvExport));
            StartActivityForResult(intent,CsvRequest);
        }
        protected override void OnActivityResult(int requestCode,Result resultCode,Intent data)
        {
            base.OnActivityResult(requestCode,resultCode,data);
            if(requestCode==TestZipRequest){WriteTestZip(resultCode,data);return;}
            if(requestCode!=CsvRequest||resultCode!=Result.Ok||data?.Data==null||_csvExport==null)return;
            try
            {
                using var input=File.OpenRead(_csvExport);
                using var output=ContentResolver.OpenOutputStream(data.Data,"wt");
                if(output==null)throw new IOException("Unable to open CSV destination");
                input.CopyTo(output);
                _output.Text=T("CSV exported.","CSV сохранён.");Toast.MakeText(this,_output.Text,ToastLength.Short).Show();
            }
            catch(Exception ex){_output.Text=Describe(ex);}
        }
        private void RequestUsb()
        {
            if(_busy)return;
            BavarianUi.Sheet(this,T("Connection","Подключение"),new[]{T("Connect / grant permission","Подключить / разрешить"),T("Adapter type","Тип адаптера"),T("Connection log","Журнал соединения")},i=>{if(_busy)return;if(i==0)GrantCurrentAdapter();else if(i==1)ChooseAdapterHere();else new AndroidX.AppCompat.App.AlertDialog.Builder(this).SetMessage(BavarianConnection.History(this)).SetPositiveButton("OK",(d,a)=>{}).Show();},_ru);
        }
        private void GrantCurrentAdapter()
        {
            if(_busy)return;
            try
            {
                if(BavarianConnection.IsBluetooth(this)&&!BavarianConnection.BtPermission(this)){RequestPermissions(new[]{"android.permission.BLUETOOTH_CONNECT","android.permission.BLUETOOTH_SCAN"},721);return;}
                var manager=Manager;var endpoint=GetDevice(manager);
                if(endpoint==null){if(BavarianConnection.IsBluetooth(this)){ChooseBluetoothHere();return;}new AndroidX.AppCompat.App.AlertDialog.Builder(this).SetMessage(T("Connect exactly one K+DCAN adapter.","Подключите один K+DCAN адаптер.")).SetPositiveButton("OK",(x,y)=>{}).Show();return;}
                if(!endpoint.Bluetooth&&!manager.HasPermission(endpoint.Usb))
                {
                    var intent=new Intent(this,typeof(BavarianUsbPermissionReceiver));intent.SetAction(ActivityCommon.AppNameSpace+".BAVARIAN_USB");
                    manager.RequestPermission(endpoint.Usb,PendingIntent.GetBroadcast(this,511,intent,OperatingSystem.IsAndroidVersionAtLeast(31)?PendingIntentFlags.Mutable:0));
                }
                Refresh();
            }catch(Exception ex){BavarianConnection.Log(this,"Permission request failed: "+ex.GetType().Name);}
        }
        private void ChooseAdapterHere()
        {
            if(_busy)return;
            BavarianUi.Sheet(this,T("Adapter type","Тип адаптера"),new[]{"K+DCAN",T("Bluetooth · experimental","Bluetooth · тест")},i=>{if(_busy)return;if(i==0){BavarianConnection.SelectUsb(this);GrantCurrentAdapter();}else ChooseBluetoothHere();},_ru);
        }
        private void ChooseBluetoothHere()
        {
            if(_busy)return;
            if(!BavarianConnection.BtPermission(this)){RequestPermissions(new[]{"android.permission.BLUETOOTH_CONNECT","android.permission.BLUETOOTH_SCAN"},721);return;}
            try
            {
                var paired=BavarianConnection.Paired(this);
                if(paired.Length==0){new AndroidX.AppCompat.App.AlertDialog.Builder(this).SetMessage(T("Pair a Classic/SPP adapter in Android settings first.","Сначала выполните сопряжение Classic/SPP адаптера в настройках Android.")).SetPositiveButton("OK",(d,a)=>{}).Show();return;}
                BavarianUi.Sheet(this,T("Paired adapters","Сопряжённые адаптеры"),paired.Select(x=>x.Name??"Bluetooth").ToArray(),i=>{
                    var selected=paired[i];
                    new AndroidX.AppCompat.App.AlertDialog.Builder(this).SetMessage(T("Experimental ELM-compatible Classic Bluetooth, read-only. BMW K-Line compatibility is not verified. Pairing is not an ECU connection.","Экспериментальный ELM-совместимый Classic Bluetooth, только чтение. Совместимость с K-Line BMW не проверена. Сопряжение не означает связь с ECU."))
                        .SetPositiveButton(T("Select","Выбрать"),(d,a)=>{if(_busy)return;BavarianConnection.SelectBluetooth(this,selected.Address);Refresh();}).SetNegativeButton(T("Cancel","Отмена"),(d,a)=>{}).Show();
                },_ru);
            }catch(Exception ex){BavarianConnection.Log(this,"Bluetooth selection failed: "+ex.GetType().Name);}
        }
        public override void OnRequestPermissionsResult(int requestCode,string[] permissions,Android.Content.PM.Permission[] grantResults)
        {
            base.OnRequestPermissionsResult(requestCode,permissions,grantResults);
            if(requestCode==721&&!IsFinishing&&!IsDestroyed&&BavarianConnection.BtPermission(this))ChooseBluetoothHere();
        }
        public override void OnBackPressed()
        {
            if(_busy){if(_output!=null)_output.Text=T("Stop the current request before navigating.","Сначала остановите текущий запрос.");return;}base.OnBackPressed();
        }
        private async Task RunAsync(string operation)
        {
            if(_busy)return;
            string name=Selected;
            if(name==null || !(AutoMode?Groups.ContainsKey(name):Approved.ContainsKey(name)))return;
            UsbManager manager; BavarianEndpoint device;
            try { manager=Manager; device=GetDevice(manager); }
            catch(Exception ex) { _output.Text=BavarianLanguage.Error("USB check failed",ex); return; }
            if(device==null || !Ready(manager,device)){Refresh();return;}
            if(operation!="IDENT" && (_identified!=name || _deviceName!=device.DeviceName || (!AutoMode&&!_confirm.Checked) || _fingerprint==null || _resolved==null))return;
            if(operation=="IDENT")ResetIdentity();
            string expected=_fingerprint;
            string expectedVariant=_resolved;
            bool live=operation=="LIVE", extra=operation=="EXTRA";
            if((live||extra)&&(!AutoMode||(expectedVariant!="d50m57e0.prg"&&expectedVariant!="gs19a.prg")))return;
            _liveRunning=live;int generation=++_liveGeneration;
            IProgress<BavarianLiveFrame> progress=null;
            string csvPath=null;
            if(live)
            {
                _sessionCsv=null;
                try
                {
                    Directory.CreateDirectory(CsvDir);
                    if(Directory.GetFiles(CsvDir).Length>=100)throw new IOException("Local session limit reached.");
                    csvPath=Path.Combine(CsvDir,(_injectors?"dde-injectors":CsvPrefix)+"-"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff",CultureInfo.InvariantCulture)+".csv");
                    _sessionCsv=csvPath;
                }
                catch(Exception ex){_output.Text=Describe(ex);_liveRunning=false;return;}
                _panel.PrepareSession(_dashboard?_selectedSignals:BaseSignals);
                _panel.Visibility=ViewStates.Visible;
                progress=new Progress<BavarianLiveFrame>(frame=>{
                    if(!IsFinishing&&!IsDestroyed&&_visible&&_liveRunning&&generation==_liveGeneration){_panel.UpdateFrame(frame);SaveLiveOverview(frame);}
                });
            }
            else if(!_dashboard)_panel.Visibility=ViewStates.Gone;
            _activeDevice=device.DeviceName;
            if(live||operation!="IDENT")BeginTestSession(_injectors?"injectors":operation,device.Name,csvPath);
            Log("START "+operation+" SGBD="+name+" USB="+device.Name);
            _busy=true;_cancel=new CancellationTokenSource();
            _cancel.CancelAfter(live?TimeSpan.FromMinutes(10):TimeSpan.FromSeconds(45));
            var token=_cancel.Token;
            bool liveFailed=false;
            Refresh();_output.Text=T("Waiting for ECU response...","Ожидание ответа ECU...");
            try
            {
                bool gearbox=name=="d_egs.grp"||name.StartsWith("gs19",StringComparison.Ordinal);
                string[] jobs=operation=="ADAPTATIONS"?AdaptationJobs:live&&_dashboard?_selectedSignals.ToArray():live||operation=="SNAPSHOT"?(gearbox?GearboxJobs:EngineJobs):extra?(gearbox?GearboxExtra:EngineExtra):new[]{operation};
                var result=await Task.Run(()=>Execute(manager,device.DeviceName,name,jobs,expected,expectedVariant,token,live,progress,csvPath));
                if(IsFinishing||IsDestroyed||!_visible)return;
                if(token.IsCancellationRequested&&!live){_output.Text=T("Request cancelled.","Запрос отменён.");return;}
                _output.Text=live?T("Session saved · Export in More","Сессия сохранена · экспорт в «Ещё»"):result.Text;
                _ok+=result.Ok;_failed+=result.Failed;
                if(live||operation!="IDENT")CaptureTestReport(operation,result.Text,token.IsCancellationRequested);
                if(operation=="IDENT")
                {
                    _identified=name;_deviceName=device.DeviceName;_fingerprint=result.Identity;_resolved=result.Variant;
                    _detected.Text=T("Detected ECU: ","Определённый блок: ")+result.Variant;
                    if(!string.IsNullOrEmpty(result.Identity))RememberEcuReply(result.Variant);
                    if(AutoMode)GetSharedPreferences("bavarian_ident",FileCreationMode.Private)?.Edit()?.PutString(_group,result.Variant)?.Apply();
                }
            }
            catch(Exception ex)
            {
                ResetIdentity();_failed++;liveFailed=live&&!token.IsCancellationRequested;
                string failure=token.IsCancellationRequested?(live?"Live session stopped. Partial CSV is available if samples were received.":"Diagnostic request cancelled or timed out."):Describe(ex);
                Log("FAIL "+failure);
                if(!IsFinishing&&!IsDestroyed)_output.Text=failure;
            }
            finally
            {
                if(live||operation!="IDENT")EndTestSession();
                _cancel.Dispose();_cancel=null;_busy=false;_activeDevice=null;_liveRunning=false;
                if(live&&!IsFinishing&&!IsDestroyed)_panel.MarkStopped(!liveFailed);
                if(!IsFinishing&&!IsDestroyed)Refresh();
            }
        }
    }
}
#endif
