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
    public partial class BavarianVehicleActivity
    {
        private async Task ScanFaultsAsync(string[] retryTargets=null)
        {
            if(_busy)return;
            UsbManager manager;
            BavarianEndpoint device;
            try{manager=Manager;device=GetDevice(manager);}
            catch(Exception ex){_output.Text=Describe(ex);return;}
            if(device==null||!Ready(manager,device)){Refresh();return;}
            string[] targets=retryTargets??_scopedGroups??(_fullScan?(_health?BavarianScanCatalog.AllGroups:BavarianScanCatalog.DiscoveryGroups):new[]{"d_motor.grp","d_egs.grp"});
            if(targets.Length==0){_output.Text=T("No groups selected.","Не выбраны группы.");return;}
            if(_serviceScreen)_faultPanel.Visibility=ViewStates.Visible;
            string previousVin=_lastScanVin;
            var previousTargets=_lastScanTargets;
            bool mergedRetry=false;
            if(retryTargets==null){_lastScanTargets=targets.ToArray();_lastScanVin=null;_faultPanel.BeginScan(targets.Select(BavarianScanCatalog.Module).ToArray());}
            _scanProfileNote="";
            bool details=_readDetails.Checked;
            _scanIdentities.Clear();_scanDevice=device.DeviceName;
            _busy=true;_activeDevice=device.DeviceName;_cancel=new CancellationTokenSource();
            _cancel.CancelAfter(TimeSpan.FromMinutes(_health&&retryTargets==null?6:_fullScan||_customScan||retryTargets!=null?8:(_scopedGroups?.Length??0)>2?3:2));
            var token=_cancel.Token;
            bool incomplete=false,vinConflict=false;string scanVin=null;string scanFa=null;BavarianVehicleOrder.DecodedOrder scanDecoded=null;var extraReports=new List<string>();
            void ObserveVin(string vin){if(!BavarianScanSnapshot.ValidVin(vin))return;if(scanVin!=null&&scanVin!=vin)vinConflict=true;else scanVin=vin;}
            BeginTestSession("scan",device.Name,null);
            if(_scanProgress!=null){_scanProgress.Max=targets.Length;_scanProgress.Progress=0;_scanProgress.Visibility=ViewStates.Visible;}
            Refresh();_output.Text=T("Reading modules...","Чтение блоков...");
            try
            {
                if(retryTargets!=null||!targets.Contains("d_cas.grp"))
                {
                    _output.Text=T("Checking current VIN…","Проверка VIN…");
                    try
                    {
                        using var preflight=CancellationTokenSource.CreateLinkedTokenSource(token);preflight.CancelAfter(TimeSpan.FromSeconds(20));
                        var cas=await Task.Run(()=>Execute(manager,device.DeviceName,"d_cas.grp",new[]{"IDENT"},null,null,preflight.Token,false,null,null,false,true));
                        ObserveVin(cas.Vin);

                    }
                    catch(Exception ex){Log("VIN PREFLIGHT UNAVAILABLE "+Describe(ex));}
                    if(token.IsCancellationRequested)incomplete=true;

                }
                if(retryTargets!=null)
                {
                    if(token.IsCancellationRequested)return;
                    mergedRetry=BavarianScanSnapshot.ValidVin(previousVin)&&scanVin==previousVin&&!vinConflict&&previousTargets!=null;
                    if(!mergedRetry){_lastScanTargets=targets.ToArray();_lastScanVin=null;_faultPanel.BeginScan(targets.Select(BavarianScanCatalog.Module).ToArray());}
                    _scanProfileNote=mergedRetry?T("Retry merged with same-VIN session; each group retains its reading time.","Повтор объединён с сессией того же VIN; время чтения каждого блока сохранено."):T("Separate retry; previous VIN could not be verified.","Отдельный повтор: предыдущий VIN не подтверждён.");
                }
                if(_smartScan&&retryTargets==null)_scanProfileNote=T("All 24 candidate groups attempted unless interrupted; non-response is not proof of absence.","Опрос всех 24 групп-кандидатов, если не прерван; отсутствие ответа не доказывает отсутствие блока.");
                for(int groupIndex=0;groupIndex<targets.Length;groupIndex++)
                {
                    string group=targets[groupIndex];
                    if(token.IsCancellationRequested||vinConflict)break;
                    string module=BavarianScanCatalog.Module(group);
                    _output.Text=T("Reading ","Чтение ")+module+" · "+(Array.IndexOf(targets,group)+1)+"/"+targets.Length;
                    using var moduleCancel=CancellationTokenSource.CreateLinkedTokenSource(token);
                    moduleCancel.CancelAfter(TimeSpan.FromSeconds(details&&(group=="d_motor.grp"||group=="d_egs.grp")?30:15));
                    try
                    {
                        Log("START FAULT_SCAN "+group);
                        var result=await Task.Run(()=>Execute(manager,device.DeviceName,group,new[]{"IDENT","FS_LESEN"},null,null,moduleCancel.Token,false,null,null,details,_fullScan||_customScan||retryTargets!=null,_smartScan&&group=="d_cas.grp"));
                        token.ThrowIfCancellationRequested();
                        if(IsFinishing||IsDestroyed||!_visible)break;
                        if(group=="d_cas.grp"){ObserveVin(result.Vin);if(vinConflict){incomplete=true;_scanIdentities.Clear();_faultPanel.BeginScan(targets.Select(BavarianScanCatalog.Module).ToArray());throw new IOException("Conflicting VIN; do not combine this scan");}}
                        if(_smartScan&&retryTargets==null&&group=="d_cas.grp"&&BavarianScanSnapshot.ValidVin(scanVin)&&!vinConflict)
                        {
                            scanFa=result.VehicleOrder;scanDecoded=result.DecodedFa;
                            // Only reorder after confirming current VIN; never omit candidate groups.
                            var profile=DiscoveryProfile(scanVin);
                            targets=BavarianUsability.PrioritizeGroups(targets,g=>profile.GetBoolean("ever_"+g,false));
                        }
                        _faultPanel.AddResult(module,result.Variant,result.FaultRows,result.ExtraDetails,result.Vin,result.ExtraNote,result.Identity);
                        SaveOverview(module,result.FaultRows,result.Vin);
                        if(!string.IsNullOrEmpty(result.Identity))RememberEcuReply(module+" · "+result.Variant);
                        if((result.Variant=="d50m57e0.prg"||result.Variant=="gs19a.prg")&&!string.IsNullOrEmpty(result.Identity)&&result.FaultRows!=null)_scanIdentities[group]=(result.Variant,result.Identity);
                    }
                    catch(Exception ex)
                    {
                        Log("FAULT_SCAN FAIL "+group+" "+Describe(ex));
                        if(IsFinishing||IsDestroyed||!_visible)break;
                        incomplete=true;
                        _faultPanel.AddFailure(module,moduleCancel.IsCancellationRequested?T("Cancelled / timed out","Отменено / тайм-аут"):Describe(ex),moduleCancel.IsCancellationRequested&&!token.IsCancellationRequested);
                        SaveOverview(module,null,null);
                    }
                    if(_scanProgress!=null)_scanProgress.Progress=Array.IndexOf(targets,group)+1;
                }
                if(_health&&retryTargets==null&&!vinConflict)
                {
                    foreach(var check in new[]{"battery_read","mileage","cbs","ima"})
                    {
                        if(token.IsCancellationRequested||!_visible)break;
                        _output.Text=T("Reading: ","Чтение: ")+check;
                        using var step=CancellationTokenSource.CreateLinkedTokenSource(token);step.CancelAfter(TimeSpan.FromSeconds(45));
                        try
                        {
                            var report=await Task.Run(()=>ReadMaintenance(manager,device.DeviceName,check,false,null,step.Token));
                            extraReports.Add(check+"\n"+report.Text);incomplete|=report.Incomplete;
                        }
                        catch(Exception ex){incomplete=true;extraReports.Add(check+" · "+T("Not completed: ","Не завершено: ")+Describe(ex));}
                    }
                    if(extraReports.Count<4)incomplete=true;
                }
                {
                    string reportText=(!string.IsNullOrEmpty(_scanProfileNote)?_scanProfileNote+"\n\n":"")+_faultPanel.ExportText()+(_health&&retryTargets==null?"\n\n"+string.Join("\n\n",extraReports):"");
                    bool partial=incomplete||vinConflict||token.IsCancellationRequested||!_visible||_faultPanel.ReadGroupCount<_faultPanel.PlannedGroupCount;
                    _lastScanVin=vinConflict?null:scanVin;
                    var snapshot=_faultPanel.Capture(_lastScanVin,partial);
                    if(_smartScan&&retryTargets==null&&BavarianScanSnapshot.ValidVin(_lastScanVin)&&!vinConflict)
                    try
                    {
                        var profile=DiscoveryProfile(_lastScanVin);var edit=profile.Edit().PutBoolean("saved",true).PutBoolean("complete",!partial).PutString("time",DateTime.Now.ToString("dd.MM.yyyy HH:mm",CultureInfo.InvariantCulture));
                        foreach(var group in targets)
                        {
                            var observed=snapshot.Groups.FirstOrDefault(x=>x.Module==BavarianScanCatalog.Module(group));
                            if(observed?.Read==true&&BavarianDiagnosticAccuracy.SameIdentity(observed.Identity,observed.Identity))
                                edit.PutString("observed_"+group,"responded").PutString("detail_"+group,observed.Variant??"").PutBoolean("ever_"+group,true).PutString("responded_at_"+group,observed.ReadAt??snapshot.Time);
                            else edit.PutString("observed_"+group,"unconfirmed").PutString("detail_"+group,"Not confirmed in scan");
                        }
                        if(scanFa!=null){edit.PutString("raw_fa",scanFa).PutString("fa_time",snapshot.Time);if(scanDecoded!=null)edit.PutString("decoded_fa",System.Text.Json.JsonSerializer.Serialize(scanDecoded));else if(profile.GetString("raw_fa","")!=scanFa)edit.Remove("decoded_fa");}
                        edit.Apply();
                    }
                    catch(Exception ex){Log("PROFILE SAVE FAIL "+ex.GetType().Name);}
                    reportText="VIN: "+(snapshot.Vin??T("Not verified in this scan","Не подтверждён в этой сессии"))+"\n"+T("Groups read: ","Групп прочитано: ")+_faultPanel.ReadGroupCount+"/"+_faultPanel.PlannedGroupCount+"\n"+T("Recognized fault records: ","Распознанные записи: ")+_faultPanel.RelevantRecordCount+"\n\n"+reportText;
                    bool saved=SaveHistory(retryTargets!=null?T("Retry fault scan","Повторное чтение ошибок"):_health?T("Vehicle health check","Комплексная проверка"):T("Fault scan","Чтение ошибок"),reportText,partial,snapshot);
                    if(IsFinishing||IsDestroyed||!_visible)return;
                    _output.Text=partial?T("Partial scan","Частичная проверка"):T("Scan complete","Проверка завершена");
                    // Scan coverage notes remain in the saved report.
                    if(_health&&retryTargets==null)_output.Text=(partial?T("Partial check · see unavailable readings.","Неполная проверка · есть недоступные данные."):T("Read-only check completed.","Чтение завершено."))+"\n\n"+string.Join("\n\n",extraReports);
                    if(saved)
                    {
                        GetSharedPreferences("bavarian_overview",FileCreationMode.Private).Edit()
                            .PutString("last_scan_time",DateTime.Now.ToString("dd.MM.yyyy HH:mm",CultureInfo.InvariantCulture))
                            .PutString("last_scan_groups",_faultPanel.ReadGroupCount+"/"+_faultPanel.PlannedGroupCount)
                            .PutString("last_scan_records",_faultPanel.ReadGroupCount==0?"—":_faultPanel.RelevantRecordCount.ToString(CultureInfo.InvariantCulture))
                            .PutBoolean("last_scan_partial",partial).Apply();
                    }
                    else _output.Text+="\n"+T("History could not be saved.","История не сохранена.");
                }
            }
            finally
            {
                EndTestSession();
                _cancel.Dispose();_cancel=null;_busy=false;_activeDevice=null;
                if(!IsFinishing&&!IsDestroyed)Refresh();
            }
        }
        private long _lastOverviewTick;
    }
}
#endif
