#if BAVARIAN_USB_BASELINE
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Android.App;
using Android.Content;
using Android.Hardware.Usb;
using Android.OS;
using Android.Views;
using Android.Widget;
using EdiabasLib;
namespace BmwDeepObd
{
    public partial class BavarianVehicleActivity
    {
        private bool _unified;
        private Button _unifiedStart,_unifiedStop,_unifiedChoose,_unifiedMore;
        private string[] _unifiedSelection;
        private sealed class UnifiedIdentityChanged:IOException{public UnifiedIdentityChanged():base("ECU identity changed; start a new session."){}}
        private void CreateUnifiedLive()
        {
            _unified=true;SupportActionBar?.Hide();
            BavarianUi.Shell(this,2,_ru,i=>{
                if(_busy){_output.Text=T("Stop monitoring before navigating.","Сначала остановите мониторинг.");return;}
                if(i==2)return;
                BavarianUi.NavigateHome(this,i);
            },out _body);
            AddText(T("Vehicle data","Данные автомобиля"),26);
            _state=AddText("",14);_state.Clickable=true;_state.Click+=(s,e)=>RequestUsb();
            _permission=AddButton(T("Connect adapter","Подключить адаптер"),(s,e)=>RequestUsb());
            var pref=GetSharedPreferences("bavarian_dashboard",FileCreationMode.Private);
            _unifiedSelection=BavarianUnifiedCatalog.Selection(pref.GetString("unified",string.Join(",",BavarianUnifiedCatalog.Default)).Split(',')).Select(x=>x.Id).ToArray();
            if(_unifiedSelection.Length==0)_unifiedSelection=BavarianUnifiedCatalog.Default;
            _unifiedChoose=AddButton(T("Choose parameters","Выбрать параметры"),(s,e)=>ChooseUnifiedSignals());
            _panel=new BavarianLivePanel(this,false);_panel.ShowSelection(_unifiedSelection);_body.AddView(_panel);
            _output=AddText(T("Selected signals are read sequentially. Unavailable readings remain blank.","Выбранные параметры читаются последовательно. Недоступные показания остаются пустыми."),13);
            _unifiedStart=AddButton(T("Start monitoring","Начать мониторинг"),async(s,e)=>await RunUnifiedLive());BavarianUi.Style(_unifiedStart,true);
            _unifiedStop=AddButton(T("Stop monitoring","Остановить мониторинг"),(s,e)=>_cancel?.Cancel());
            _unifiedMore=AddButton("···",(s,e)=>{
                if(_busy)return;var labels=new List<string>{T("Recorded sessions","Записи параметров")};var actions=new List<Action>{OpenUnifiedRecordings};
                if(LatestCsv()!=null){labels.Add(T("Export this session CSV","Экспорт CSV этой сессии"));actions.Add(ExportCsv);}
                AddTestExport(labels,actions);labels.Add(T("Developer report","Инженерный отчёт"));actions.Add(ShareReport);
                BavarianUi.Sheet(this,T("Actions","Действия"),labels.ToArray(),i=>actions[i](),_ru);
            });
            BavarianUi.HeaderAction(_body,_unifiedMore,T("Actions","Действия"));
            AddButton(T("Recorded sessions","Записи параметров"),(s,e)=>{if(!_busy)OpenUnifiedRecordings();});
            AddTestExportButton();BavarianUi.PinControls(_body,_unifiedStart,_unifiedStop,_directZip);
            _poll=new Java.Lang.Runnable(()=>{if(!_visible)return;Refresh();_handler.PostDelayed(_poll,1000);});
            Refresh();
        }
        private void OpenUnifiedRecordings()
        {
            var intent=new Intent(this,typeof(BavarianOfflineActivity));intent.PutExtra("reports",false);StartActivity(intent);
        }
        private void ChooseUnifiedSignals()
        {
            if(_busy)return;
            var options=new LinearLayout(this){Orientation=Orientation.Vertical};
            options.SetPadding(Dp(16),Dp(8),Dp(16),Dp(8));
            var search=new EditText(this){Hint=T("Search parameters","Поиск параметров")};search.SetSingleLine(true);options.AddView(search);
            var scroll=new ScrollView(this);var list=new LinearLayout(this){Orientation=Orientation.Vertical};scroll.AddView(list);
            options.AddView(scroll,new LinearLayout.LayoutParams(-1,Math.Max(Dp(160),Math.Min(Dp(420),Resources.DisplayMetrics.HeightPixels/2))));
            var signals=BavarianUnifiedCatalog.All;var checks=signals.Select(x=>new CheckBox(this){Text=_ru?x.Ru:x.En,Checked=_unifiedSelection.Contains(x.Id)}).ToArray();
            foreach(var check in checks){BavarianUi.Checkbox(check);list.AddView(check);}
            search.TextChanged+=(s,e)=>{string query=(search.Text??"").Trim();for(int i=0;i<checks.Length;i++)checks[i].Visibility=checks[i].Text.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0?ViewStates.Visible:ViewStates.Gone;};
            new AndroidX.AppCompat.App.AlertDialog.Builder(this).SetTitle(T("Choose parameters","Выбор параметров")).SetView(options)
                .SetPositiveButton(T("Save","Сохранить"),(d,a)=>{
                    var ids=signals.Where((x,i)=>checks[i].Checked).Select(x=>x.Id).ToArray();
                    if(ids.Length==0){_output.Text=T("Select at least one parameter.","Выберите хотя бы один параметр.");return;}
                    _unifiedSelection=ids;GetSharedPreferences("bavarian_dashboard",FileCreationMode.Private).Edit().PutString("unified",string.Join(",",ids)).Apply();_panel.ShowSelection(ids);
                }).SetNegativeButton(T("Cancel","Отмена"),(d,a)=>{}).Show();
        }
        private void RefreshUnifiedLive()
        {
            bool permitted=false;
            try
            {
                var manager=Manager;var endpoint=GetDevice(manager);permitted=Ready(manager,endpoint);
                if(_busy&&(!permitted||endpoint?.DeviceName!=_activeDevice))_cancel?.Cancel();
            }catch(Exception){_cancel?.Cancel();}
            _state.Text=_busy?T("● Monitoring · sequential reading","● Мониторинг · последовательное чтение"):permitted?T("● Adapter ready","● Адаптер готов"):T("○ Disconnected","○ Нет подключения");
            _state.SetTextColor(_busy?BavarianUi.Blue:permitted?BavarianUi.Warning:BavarianUi.Muted);
            _permission.Visibility=!permitted&&!_busy?ViewStates.Visible:ViewStates.Gone;
            _unifiedStart.Enabled=permitted&&!_busy;_unifiedStart.Visibility=_busy?ViewStates.Gone:ViewStates.Visible;
            _unifiedStop.Visibility=_busy?ViewStates.Visible:ViewStates.Gone;
            _unifiedChoose.Enabled=_unifiedMore.Enabled=!_busy;
            RefreshTestExportButton();
        }
        private async Task RunUnifiedLive()
        {
            if(_busy)return;
            var selected=BavarianUnifiedCatalog.Selection(_unifiedSelection);
            var planned=BavarianUnifiedCatalog.WithPrerequisites(selected);
            UsbManager manager;BavarianEndpoint endpoint;string csv;
            try
            {
                manager=Manager;endpoint=GetDevice(manager);if(!Ready(manager,endpoint)||selected.Length==0)return;
                Directory.CreateDirectory(CsvDir);if(Directory.GetFiles(CsvDir).Length>=100)throw new IOException("Local session limit reached.");
                csv=Path.Combine(CsvDir,"vehicle-"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff",CultureInfo.InvariantCulture)+".csv");
            }catch(Exception ex){_output.Text=Describe(ex);return;}
            _sessionCsv=null;_panel.PrepareSession(_unifiedSelection);_busy=true;_activeDevice=endpoint.DeviceName;
            _cancel=new CancellationTokenSource(TimeSpan.FromMinutes(10));var token=_cancel.Token;
            BeginTestSession("vehicle-live",endpoint.Name,csv);Refresh();
            int generation=++_liveGeneration;bool received=false;bool failed=false;int count=0;
            IProgress<BavarianLiveFrame> progress=new Progress<BavarianLiveFrame>(frame=>{
                if(!_visible||IsFinishing||IsDestroyed||!_busy||generation!=_liveGeneration||token.IsCancellationRequested)return;
                _panel.UpdateFrame(frame);_output.Text=T("Parameters update after each complete reading pass.","Параметры обновляются после каждого прохода чтения.");
            });
            try
            {
                count=await Task.Run(()=>ReadUnifiedSession(manager,endpoint.DeviceName,planned,csv,progress,token));
                received=count>0;
            }
            catch(Exception ex)
            {
                failed=!token.IsCancellationRequested;Log("UNIFIED LIVE FAIL "+Describe(ex));
                if(!IsFinishing&&!IsDestroyed)_output.Text=token.IsCancellationRequested?T("Monitoring stopped.","Мониторинг остановлен."):T("Monitoring ended: ","Мониторинг завершён: ")+Describe(ex);
            }
            finally
            {
                // A cancelled or failed pass may still have recorded earlier valid samples.
                try{if(File.Exists(csv)&&new FileInfo(csv).Length>Encoding.UTF8.GetByteCount(BavarianLiveFrame.CsvHeader)+2){_sessionCsv=csv;received=true;}else if(File.Exists(csv))File.Delete(csv);}catch(Exception ex){Log("UNIFIED CSV "+Describe(ex));}
                CaptureTestReport("vehicle-live","Recorded samples: "+count+"; CSV available: "+received,failed||!received);
                EndTestSession();_cancel.Dispose();_cancel=null;_busy=false;_activeDevice=null;
                if(!IsFinishing&&!IsDestroyed)
                {
                    _panel.MarkStopped(!failed&&received);
                    if(!failed)_output.Text=received?T("Monitoring stopped · session saved.","Мониторинг остановлен · запись сохранена."):T("No valid readings received.","Не получено подтверждённых показаний.");
                    Refresh();
                }
            }
        }
        private int ReadUnifiedSession(UsbManager manager,string endpoint,BavarianUnifiedCatalog.Signal[] selected,string csvPath,IProgress<BavarianLiveFrame> progress,CancellationToken token)
        {
            using var csv=new StreamWriter(csvPath,false,new UTF8Encoding(false));csv.WriteLine(BavarianLiveFrame.CsvHeader);csv.Flush();
            var groups=selected.GroupBy(x=>x.Group).ToArray();
            var identities=new Dictionary<string,(string Variant,string Identity)>(StringComparer.Ordinal);
            var retryAfter=new Dictionary<string,long>(StringComparer.Ordinal);
            var timer=Stopwatch.StartNew();int count=0;int emptyPasses=0;
            while(!token.IsCancellationRequested&&count<100000)
            {
                var merged=new BavarianLiveFrame(false,"VEHICLE");
                foreach(var group in groups)
                {
                    token.ThrowIfCancellationRequested();
                    var current=GetDevice(manager);if(!Ready(manager,current)||current.DeviceName!=endpoint)throw new IOException("Adapter changed");
                    if(retryAfter.TryGetValue(group.Key,out long next)&&timer.ElapsedMilliseconds<next)continue;
                    using var step=CancellationTokenSource.CreateLinkedTokenSource(token);step.CancelAfter(TimeSpan.FromSeconds(35));
                    try
                    {
                        var response=ReadUnifiedGroup(manager,endpoint,group.Key,group.ToArray(),identities,step.Token);
                        token.ThrowIfCancellationRequested();
                        foreach(var sample in response.Samples)
                        {
                            if(count>=100000)break;
                            csv.WriteLine(sample.ToCsv(false,response.Variant));merged.Samples.Add(sample);count++;
                        }
                        csv.Flush();
                        if(response.Samples.Count==0)retryAfter[group.Key]=timer.ElapsedMilliseconds+12000;else retryAfter.Remove(group.Key);
                    }
                    catch(UnifiedIdentityChanged){throw;}
                    catch(Exception ex)
                    {
                        if(token.IsCancellationRequested)throw;
                        Log("UNIFIED GROUP "+group.Key+" "+Describe(ex));retryAfter[group.Key]=timer.ElapsedMilliseconds+12000;
                    }
                }
                merged.ElapsedSeconds=timer.Elapsed.TotalSeconds;
                progress.Report(merged);
                if(merged.Samples.Count==0){emptyPasses++;if(emptyPasses>=2&&count==0)break;if(token.WaitHandle.WaitOne(1200))break;}
                else{emptyPasses=0;if(token.WaitHandle.WaitOne(200))break;}
            }
            return count;
        }
        private BavarianLiveFrame ReadUnifiedGroup(UsbManager manager,string endpoint,string group,BavarianUnifiedCatalog.Signal[] signals,Dictionary<string,(string Variant,string Identity)> identities,CancellationToken token)
        {
            // No write, adaptation, activation or service-reset jobs can enter this route.
            if(signals.Length==0||signals.Any(s=>s.Group!=group||!BavarianUnifiedCatalog.All.Contains(s)))throw new InvalidOperationException("Signal blocked");
            if(!TransportLock.Wait(0))throw new InvalidOperationException("Transport busy");
            try
            {
                token.ThrowIfCancellationRequested();
                var current=GetDevice(manager);if(!Ready(manager,current)||current.DeviceName!=endpoint)throw new IOException("Adapter changed");
                bool approvedGroup=Groups.TryGetValue(group,out var groupHash)||BavarianScanCatalog.TryGroupHash(group,out groupHash);
                if(!approvedGroup)throw new IOException("Group blocked");
                VerifyFile(group,groupHash);VerifyFile("t_grtb.prg","7b564434408d5256606d26b0f57b50739b7e029ef3cef967748a08eb05717791");
                using var ed=new EdiabasNet();ed.SetConfigProperty("EcuPath",Root);ed.AbortJobFunc=()=>token.IsCancellationRequested;
                var transport=CreateTransport(ed,manager,current);using var registration=token.Register(()=>transport.TransmitCancel(true));
                ed.ResolveSgbdFile(group);token.ThrowIfCancellationRequested();
                string variant=ed.SgbdFileName?.ToLowerInvariant()??"";
                if(!BavarianUnifiedCatalog.Supports(group,variant)||!VariantMatches(group,variant))throw new IOException("Monitoring profile unavailable");
                string variantHash=BavarianScanCatalog.IsExtended(group)&&BavarianScanCatalog.TryVariantHash(group,variant,out string hash)?hash:Approved[variant];
                VerifyFile(variant,variantHash);
                List<Dictionary<string,string>> Read(string job,string argument="")
                {
                    token.ThrowIfCancellationRequested();var now=GetDevice(manager);if(!Ready(manager,now)||now.DeviceName!=endpoint)throw new IOException("Adapter changed");
                    ExecutePreparedJob(ed,job,argument,token);token.ThrowIfCancellationRequested();
                    var raw=ed.ResultSets;if(raw==null||raw.Count<2)throw new IOException("No ECU results");
                    var rows=raw.Skip(1).Select(row=>row.ToDictionary(k=>k.Key,k=>k.Value.OpData is byte[] bytes?Convert.ToHexString(bytes):Convert.ToString(k.Value.OpData,CultureInfo.InvariantCulture))).ToList();
                    if(!BavarianUnifiedCatalog.Successful(rows))throw new IOException("ECU response status unconfirmed");
                    return rows;
                }
                // Match existing IDENT fingerprint algorithm, but require explicit successful job status.
                var ident=Read("IDENT");var fields=ident.SelectMany(row=>row.Where(k=>k.Key!="JOB_STATUS").Select(k=>k.Key+": "+k.Value)).OrderBy(x=>x,StringComparer.Ordinal).ToArray();
                if(fields.Length==0)throw new IOException("Identification unavailable");
                string identity=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\n",fields))));
                if(identities.TryGetValue(group,out var previous)&&(previous.Variant!=variant||previous.Identity!=identity))throw new UnifiedIdentityChanged();
                identities[group]=(variant,identity);
                var frame=new BavarianLiveFrame(false,variant);
                foreach(var job in signals.GroupBy(x=>x.Job))
                {
                    token.ThrowIfCancellationRequested();var sw=Stopwatch.StartNew();
                    try
                    {
                        List<Dictionary<string,string>> rows;
                        if(job.Key==BavarianBatteryProfile.BlockJob)
                        {
                            if(!BavarianBatteryProfile.BlockAllowed(variant,current.Bluetooth))continue;
                            if(!BavarianBatteryProfile.IbsIdentified(Read("IDENT_IBS")))continue;
                            rows=Read(BavarianBatteryProfile.BlockJob,BavarianBatteryProfile.BlockArgument);
                            Log("IBS BLOCK RAW "+string.Join("\n",rows.SelectMany(x=>x.Select(k=>k.Key+": "+k.Value))));
                        }
                        else rows=Read(job.Key);
                        foreach(var s in job)
                        {
                            if(s.Field!=null)
                            {
                                var sample=BavarianUnifiedCatalog.ReadField(s,rows);
                                if(sample.HasValue)frame.Samples.Add(new BavarianSample(s.Id,sample.Value.Value,sample.Value.Unit,DateTimeOffset.UtcNow,sw.ElapsedMilliseconds));
                            }
                            else
                            {
                                if(job.Key==BavarianUnifiedCatalog.Injectors)Log("UNIFIED INJECTOR RAW "+string.Join("\n",rows.SelectMany(r=>r.Select(k=>k.Key+": "+k.Value))));
                                bool experimental=ExtraFor(variant,job.Key);
                                if(!experimental&&!EngineJobs.Contains(job.Key)&&!GearboxJobs.Contains(job.Key))throw new InvalidOperationException("Signal not approved");
                                var samples=BavarianLiveFrame.ParseSamples(job.Key,variant,rows,sw.ElapsedMilliseconds,experimental);
                                foreach(var a in samples)frame.Samples.Add(s.Id==job.Key?a:new BavarianSample(s.Id,a.Value,a.Unit,a.Time,a.Latency,a.StateText));
                            }
                        }
                    }
                    catch(Exception ex){if(token.IsCancellationRequested)throw;Log("UNIFIED READ "+job.Key+" "+Describe(ex));if(ex is EdiabasNet.EdiabasNetException)break;}
                }
                return frame;
            }
            finally{TransportLock.Release();}
        }
    }
}
#endif
