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
        private async Task ReadMilAsync()
        {
            if(_busy)return;
            var manager=Manager;var device=GetDevice(manager);
            if(device==null||!Ready(manager,device)){Refresh();return;}
            _busy=true;_activeDevice=device.DeviceName;_cancel=new CancellationTokenSource(TimeSpan.FromSeconds(20));
            var token=_cancel.Token;
            _milText.Text=T("MIL: reading...","Check Engine: чтение...");Refresh();
            try
            {
                string result=await Task.Run(()=>ReadMil(manager,device.DeviceName,token));
                if(!IsFinishing&&!IsDestroyed&&_visible){_milText.Text=result;_milText.Visibility=ViewStates.Visible;SaveHistory("OBD MIL",result,false);}
            }
            catch(Exception ex){if(!IsFinishing&&!IsDestroyed)_milText.Text=T("MIL: unknown / read failed","Check Engine: неизвестно / не прочитан")+"\n"+Describe(ex);}
            finally{_cancel.Dispose();_cancel=null;_busy=false;_activeDevice=null;if(!IsFinishing&&!IsDestroyed)Refresh();}
        }
        private string ReadMil(UsbManager manager,string deviceName,CancellationToken token)
        {
            if(!TransportLock.Wait(0))throw new InvalidOperationException("Transport busy");
            try
            {
                var device=GetDevice(manager);
                if(device==null||device.DeviceName!=deviceName||!Ready(manager,device))throw new IOException("Adapter changed");
                VerifyFile("obd.prg","a7601df89cfb54bb1f966e5d44a97a6e0d6de774df273f2286454bcfa5d891de");
                using var ediabas=new EdiabasNet();
                ediabas.SetConfigProperty("EcuPath",Root);ediabas.SgbdFileName="obd.prg";
                ediabas.AbortJobFunc=()=>token.IsCancellationRequested;
                var transport=CreateTransport(ediabas,manager,device);
                using var reg=token.Register(()=>transport.TransmitCancel(true));
                ExecutePreparedJob(ediabas,"OBD_STATUS_LESEN_FUNKTIONAL","ALL;ID;0x01",token);token.ThrowIfCancellationRequested();
                var rows=ediabas.ResultSets;
                if(rows==null||rows.Count<2)throw new IOException("No OBD response");
                var data=rows.Skip(1).Select(row=>row.ToDictionary(k=>k.Key,k=>k.Value.OpData is byte[] bytes?Convert.ToHexString(bytes):Convert.ToString(k.Value.OpData,CultureInfo.InvariantCulture))).ToList();
                string Get(Dictionary<string,string> r,string k)=>r.TryGetValue(k,out string value)?value??"":"";
                Log("OBD PID01\n"+string.Join("\n",data.SelectMany(r=>r.Select(k=>k.Key+": "+k.Value))));
                if(data.Any(r=>r.ContainsKey("JOB_STATUS")&&Get(r,"JOB_STATUS")!="OKAY"))throw new IOException("OBD job unsuccessful");
                var lamps=data.Where(r=>Get(r,"RESULT_NAME")=="MIL"&&(Get(r,"PID")=="1"||Get(r,"PID")=="0x01")).ToArray();
                if(lamps.Length==0)throw new IOException("No recognizable MIL result");
                return T("OBD MIL reported by ECU(s):","Статус MIL по данным ECU:")+"\n"+string.Join("\n",lamps.Select(r=>{
                    string val=Get(r,"RESULT_WERT").Trim().ToUpperInvariant();
                    string label=val=="MIL ON"||val=="MIL_STAT_ON"?T("ON","ВКЛ"):val=="MIL OFF"||val=="MIL_STAT_OFF"?T("OFF","ВЫКЛ"):T("Unknown","Неизвестно")+" ("+val+")";
                    return Get(r,"ECU_ADR")+" · "+label;
                }));
            }
            finally{TransportLock.Release();}
        }
        private void ConfirmClearSupported()
        {
            if(_busy||!_visible||BavarianConnection.IsBluetooth(this)||!_scanIdentities.ContainsKey("d_motor.grp"))return;
            var groups=new[]{"d_egs.grp","d_motor.grp"}.Where(g=>_scanIdentities.ContainsKey(g)&&(_scopedGroups==null||_scopedGroups.Contains(g))).ToArray();
            if(groups.Length==0)return;
            var targets=groups.Select(g=>(Group:g,Variant:_scanIdentities[g].Variant,Identity:_scanIdentities[g].Identity)).ToArray();
            new AndroidX.AppCompat.App.AlertDialog.Builder(this).SetTitle(T("Clear faults","Удалить ошибки"))
                .SetMessage(string.Join(", ",groups.Select(BavarianScanCatalog.Module))+"\n\n"+T("Park, ignition ON, engine OFF. Fault history and freeze-frame will be erased. DDE readiness may reset. Each module is backed up and re-read. Stops on failure.","Стоянка, зажигание включено, двигатель заглушён. Ошибки и стоп-кадры удаляются, готовность OBD DDE может сброситься. Каждый блок сохраняется и перечитывается. Остановка при ошибке."))
                .SetNegativeButton(T("Cancel","Отмена"),(d,a)=>{})
                .SetPositiveButton(T("Clear listed ECUs","Удалить в указанных блоках"),async(d,a)=>{
                    var completed=new List<string>();
                    foreach(var target in targets)
                    {
                        if(!_visible||IsFinishing||IsDestroyed||_busy||BavarianConnection.IsBluetooth(this))break;
                        if(!await ClearModuleAsync(target.Group,target.Variant,target.Identity))break;
                        completed.Add(BavarianScanCatalog.Module(target.Group));
                    }
                    if(_visible&&!IsFinishing&&!IsDestroyed)_output.Text=T("Confirmed clear: ","Подтверждённое удаление: ")+(completed.Count==0?"—":string.Join(", ",completed))+"\n"+T("Not confirmed: ","Не подтверждено: ")+(completed.Count==targets.Length?"—":string.Join(", ",targets.Skip(completed.Count).Select(x=>BavarianScanCatalog.Module(x.Group))))+"\n"+_output.Text;
                }).Show();
        }
        private async Task<bool> ClearModuleAsync(string group,string variant,string identity)
        {
            if(_busy||!_scanIdentities.TryGetValue(group,out var ident)||ident.Identity!=identity||ident.Variant!=variant||!_scanIdentities.TryGetValue("d_motor.grp",out var engine)||BavarianConnection.IsBluetooth(this))return false;
            var manager=Manager;var device=GetDevice(manager);
            if(device==null||device.DeviceName!=_scanDevice||!Ready(manager,device)){Refresh();return false;}
            _busy=true;_activeDevice=device.DeviceName;_cancel=new CancellationTokenSource(TimeSpan.FromSeconds(45));
            var token=_cancel.Token;
            _output.Text=T("Saving pre-clear scan...","Сохранение перед удалением...");Refresh();
            bool confirmed=false;
            try
            {
                var check=await Task.Run(()=>Execute(manager,device.DeviceName,"d_motor.grp",new[]{"STATUS_MOTORDREHZAHL"},engine.Identity,engine.Variant,token,false,null,null));
                if(check.EngineRpm!=0)throw new IOException("Engine must be stopped; clear blocked");
                var before=await Task.Run(()=>Execute(manager,device.DeviceName,group,new[]{"FS_LESEN"},identity,variant,token,false,null,null,true));
                string raw=string.Join("\n",before.FaultRows.SelectMany(r=>r.Select(k=>k.Key+": "+k.Value)))+"\n"+(before.ExtraNote??"")+"\n"+string.Join("\n",before.ExtraDetails.SelectMany(p=>p.Value.SelectMany(r=>r.Select(k=>k.Key+": "+k.Value))));
                if(!SaveHistory("BEFORE CLEAR "+BavarianScanCatalog.Module(group),raw,false))throw new IOException("Pre-clear backup failed; nothing cleared");
                token.ThrowIfCancellationRequested();
                var after=await Task.Run(()=>Execute(manager,device.DeviceName,group,new[]{"CLEAR_CONFIRMED","FS_LESEN"},identity,variant,token,false,null,null));
                confirmed=after.FaultRows!=null&&!token.IsCancellationRequested;
                if(!confirmed)throw new IOException("Post-clear read unavailable");
                if(!IsFinishing&&!IsDestroyed&&_visible)
                {
                    _faultPanel.AddResult(BavarianScanCatalog.Module(group),after.Variant,after.FaultRows,identity:after.Identity);
                    SaveOverview(BavarianScanCatalog.Module(group),after.FaultRows,null);
                    SaveHistory("AFTER CLEAR "+BavarianScanCatalog.Module(group),_faultPanel.ExportText(),false);
                    _output.Text=T("Clear acknowledged; memory re-read. Remaining records shown below.","Удаление подтверждено; память перечитана. Оставшиеся записи ниже.");
                }
            }
            catch(Exception ex){confirmed=false;SaveOverview(BavarianScanCatalog.Module(group),null,null);Log("CLEAR FAIL "+Describe(ex));if(!IsFinishing&&!IsDestroyed)_output.Text=T("Clear not verified. Re-scan before retrying.","Удаление не подтверждено. Перечитайте память перед повтором.")+"\n"+Describe(ex);}
            finally{_scanIdentities.Remove(group);_cancel.Dispose();_cancel=null;_busy=false;_activeDevice=null;if(!IsFinishing&&!IsDestroyed)Refresh();}
            return confirmed;
        }
    }
}
#endif
