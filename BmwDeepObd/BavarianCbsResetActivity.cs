#if BAVARIAN_USB_BASELINE
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using Android.OS;
using Android.Views;
using Android.Hardware.Usb;
namespace BmwDeepObd
{
    public partial class BavarianVehicleActivity
    {
        private string CbsCardLabel(BavarianCbsReset.Position p)=>BavarianCbsPresentation.Label(p.Name,_ru)+" · "+BavarianScanCatalog.Module(p.Group);
        private void InvalidateCbs(){_cbsPositions.Clear();_cbsDdeIdentity=null;_cbsEndpoint=null;_cbsReadAt=0;}
        private bool CanResetCbs(BavarianCbsReset.Position position)
        {
            if(position==null||_maintenanceMode!="cbs"||!_visible||_busy||_cbsDdeIdentity==null||!_cbsPositions.Contains(position)||SystemClock.ElapsedRealtime()-_cbsReadAt>=120000)return false;
            try{var d=GetDevice(Manager);return Ready(Manager,d)&&!d.Bluetooth&&d.DeviceName==_cbsEndpoint;}catch{return false;}
        }
        private void ShowCbsDetails(string title,string details,BavarianCbsReset.Position position)
        {
            if(_busy)return;
            // Keep the write action and its confirmation explicit; never perform a reset from a detail sheet.
            var dialog=new AndroidX.AppCompat.App.AlertDialog.Builder(this).SetTitle(title)
                .SetMessage(details+"\n\n"+(CanResetCbs(position)?T("Reset available · experimental","Сброс доступен · экспериментально"):position==null?T("Read only for this service position","Только чтение для этой позиции"):T("Refresh CBS using K+DCAN before reset","Обновите CBS через K+DCAN перед сбросом")))
                .SetNegativeButton(T("Close","Закрыть"),(d,a)=>{});
            if(CanResetCbs(position))dialog.SetPositiveButton(T("Reset interval","Сбросить интервал"),(d,a)=>ConfirmCbs(position));
            dialog.Show();
        }
        private void ConfirmCbs(BavarianCbsReset.Position position)
        {
            if(!CanResetCbs(position))return;
            new AndroidX.AppCompat.App.AlertDialog.Builder(this).SetTitle(CbsCardLabel(position))
                .SetMessage(T("Confirm that this maintenance was actually performed. Vehicle parked, ignition ON, engine OFF, stable approved power supply. This changes only the selected service counter. Experimental procedure; never repeat an uncertain result.","Подтвердите, что обслуживание действительно выполнено. Автомобиль на стоянке, зажигание включено, двигатель заглушён, стабильный источник питания. Изменяется только выбранная сервисная позиция. Экспериментальная процедура: не повторяйте при неопределённом результате."))
                .SetNegativeButton(T("Cancel","Отмена"),(d,a)=>{})
                .SetPositiveButton(T("Confirm reset","Подтвердить сброс"),async(d,a)=>await ResetCbsAsync(position)).Show();
        }
        private async Task ResetCbsAsync(BavarianCbsReset.Position position)
        {
            if(!CanResetCbs(position))return;
            var manager=Manager;var endpoint=GetDevice(manager);string dde=_cbsDdeIdentity;
            InvalidateCbs();_busy=true;_activeDevice=endpoint.DeviceName;
            _cancel=new CancellationTokenSource(TimeSpan.FromSeconds(90));var token=_cancel.Token;
            BeginTestSession("CBS reset "+position.Name,endpoint.Name,null);
            _maintenanceCards?.RemoveAllViews();_output.Visibility=ViewStates.Visible;
            _output.Text=T("Checking reset conditions…","Проверка условий сброса…");RefreshMaintenance();
            try
            {
                var result=await Task.Run(()=>ReadMaintenance(manager,endpoint.DeviceName,"cbs",false,null,token,position,dde));
                bool saved=SaveHistory("CBS reset result",result.Text,result.Incomplete);
                if(_visible&&!IsFinishing&&!IsDestroyed)
                {
                    _output.Text=T("Reset verified. Refreshing intervals…","Сброс подтверждён. Обновление интервалов…");
                    try
                    {
                        // Separate read only, never re-run the reset command. Keep the same test package.
                        var refreshed=await Task.Run(()=>ReadMaintenance(manager,endpoint.DeviceName,"cbs",false,null,token));
                        SaveHistory("CBS refresh after reset",refreshed.Text,refreshed.Incomplete);
                        if(_visible&&!IsFinishing&&!IsDestroyed){RenderMaintenanceCards(refreshed);_output.Text=T("Reset verified","Сброс подтверждён")+(refreshed.Incomplete?" · "+T("Partial refresh","Неполное обновление"):"")+(saved?"":"\n"+T("Report not saved","Отчёт не сохранён"));}
                    }
                    catch(Exception ex){Log("CBS REFRESH FAIL "+Describe(ex));if(_visible&&!IsFinishing&&!IsDestroyed)_output.Text=T("Reset verified. Refresh unavailable; use Read data.","Сброс подтверждён. Обновление недоступно; прочитайте данные.")+(saved?"":"\n"+T("Report not saved","Отчёт не сохранён"));}
                }
            }
            catch(Exception ex)
            {
                Log("CBS RESET RESULT UNCONFIRMED "+Describe(ex));
                if(_visible&&!IsFinishing&&!IsDestroyed)_output.Text=T("Reset not confirmed. Read current CBS before any further action; do not repeat automatically.\n","Сброс не подтверждён. Сначала перечитайте CBS; не повторяйте автоматически.\n")+Describe(ex);
            }
            finally{EndTestSession();_cancel.Dispose();_cancel=null;_busy=false;_activeDevice=null;if(!IsFinishing&&!IsDestroyed)RefreshMaintenance();}
        }
    }
}
#endif
