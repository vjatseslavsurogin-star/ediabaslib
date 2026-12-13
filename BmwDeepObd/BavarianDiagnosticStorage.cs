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
        private static readonly object LogLock=new object();
        private void Log(string message)
        {
            lock(LogLock)
            {
                try
                {
                    if(File.Exists(LogPath)&&new FileInfo(LogPath).Length>512*1024)File.Delete(LogPath);
                    string entry=DateTimeOffset.UtcNow.ToString("o",CultureInfo.InvariantCulture)+" "+message+"\n";
                    CaptureTestLog(entry);
                    File.AppendAllText(LogPath,BavarianPrivacy.Redact(entry),Encoding.UTF8);
                }
                catch(IOException){}
                catch(UnauthorizedAccessException){}
            }
        }
        private void ShareReport()
        {
            try
            {
                if(_busy){_output.Text=T("Finish or cancel the request before sharing.","Завершите или отмените запрос перед экспортом.");return;}
                string report;
                lock(LogLock){report=File.Exists(LogPath)?BavarianPrivacy.Redact(File.ReadAllText(LogPath)):"No diagnostic requests recorded.";}
                new AndroidX.AppCompat.App.AlertDialog.Builder(this).SetTitle("Share diagnostic report")
                    .SetMessage("The report may contain vehicle identifiers and ECU responses. Share only with a trusted recipient.")
                    .SetPositiveButton("Share",(d,a)=>{
                        var send=new Intent(Intent.ActionSend);send.SetType("text/plain");
                        send.PutExtra(Intent.ExtraSubject,"Bavarian Diagnostics report");
                        send.PutExtra(Intent.ExtraText,report);
                        StartActivity(Intent.CreateChooser(send,"Share report"));
                    }).SetNegativeButton("Cancel",(d,a)=>{}).Show();
            }
            catch(Exception ex){_output.Text=BavarianLanguage.Error("Report sharing failed",ex);}
        }
        private void SaveLiveOverview(BavarianLiveFrame frame)
        {
            if(frame.Demo||frame.Variant!="d50m57e0.prg")return;
            long now=SystemClock.ElapsedRealtime();if(now-_lastOverviewTick<2000)return;_lastOverviewTick=now;
            try
            {
                var edit=GetSharedPreferences("bavarian_overview",FileCreationMode.Private).Edit();
                foreach(var s in frame.Samples)
                {
                    string key=s.Job=="STATUS_KUEHLMITTELTEMPERATUR"?"coolant":s.Job=="STATUS_UBATT"?"voltage":s.Job=="STATUS_LADEDRUCK_IST"?"boost":null;
                    if(key==null||!BavarianLiveFrame.UnitMatches(s.Job,s.Unit))continue;
                    string unit=s.Unit=="deg C"?"°C":s.Unit=="hPa"?"mbar":s.Unit;
                    edit.PutString(key,s.Value.ToString(key=="voltage"?"0.00":"0.0",CultureInfo.InvariantCulture)+" "+unit);
                    edit.PutString(key+"_time",s.Time.ToLocalTime().ToString("dd.MM HH:mm",CultureInfo.InvariantCulture));
                }
                edit.Apply();
            }
            catch(Exception){ }
        }
        private void RememberEcuReply(string label)
        {
            try{GetSharedPreferences("bavarian_overview",FileCreationMode.Private).Edit().PutString("last_ecu_reply",label).PutString("last_ecu_reply_time",DateTime.Now.ToString("dd.MM.yyyy HH:mm",CultureInfo.InvariantCulture)).Apply();}catch(Exception){ }
        }
        private void SaveOverview(string module,List<Dictionary<string,string>> rows,string vin)
        {
            try
            {
                var edit=GetSharedPreferences("bavarian_overview",FileCreationMode.Private).Edit();
                if(!string.IsNullOrEmpty(vin))edit.PutString("vin",vin);
                if(module=="DDE"||module=="EGS")
                {
                    var records=BavarianFaultPanel.ParseRecords(rows).Where(r=>BavarianFaultRecords.Code(r)!="").ToList();
                    string State(Dictionary<string,string> r)=>BavarianFaultRecords.State(r);
                    string summary=rows==null?"Read failed":records.Count==0?"No recognized records":
                        "Active "+records.Count(r=>State(r)=="35")+" · Stored "+records.Count(r=>State(r)=="33")+" · Other "+records.Count(r=>State(r)!="35"&&State(r)!="33");
                    edit.PutString(module+"_summary",summary);
                    edit.PutString(module+"_time",DateTime.Now.ToString("dd.MM HH:mm",CultureInfo.InvariantCulture));
                }
                edit.Apply();
            }
            catch(Exception){ }
        }
        private bool SaveHistory(string title,string report,bool incomplete,BavarianScanSnapshot snapshot=null)
        {
            try
            {
                Directory.CreateDirectory(HistoryDir);
                string name=DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff",CultureInfo.InvariantCulture)+"-"+Guid.NewGuid().ToString("N").Substring(0,8)+".txt";
                void AtomicWrite(string file,string content)
                {
                    string temp=file+".tmp-"+Guid.NewGuid().ToString("N");
                    try
                    {
                        using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                        {
                            byte[] bytes=Encoding.UTF8.GetBytes(content);stream.Write(bytes,0,bytes.Length);stream.Flush(true);
                        }
                        File.Move(temp,file);
                    }
                    finally{if(File.Exists(temp))File.Delete(temp);}
                }
                CaptureTestReport(title,report,incomplete);
                // Report is written before the optional comparison snapshot.
                AtomicWrite(Path.Combine(HistoryDir,name),DateTimeOffset.Now.ToString("o",CultureInfo.InvariantCulture)+"\n"+title+(incomplete?" · INCOMPLETE":"")+"\n\nVehicle profile: BMW E60 (selected)\n"+report);
                if(snapshot!=null)AtomicWrite(Path.Combine(HistoryDir,Path.ChangeExtension(name,".scan.json")),System.Text.Json.JsonSerializer.Serialize(snapshot));
                foreach(var old in Directory.GetFiles(HistoryDir,"*.txt").OrderByDescending(x=>x,StringComparer.Ordinal).Skip(50))
                {File.Delete(old);var companion=Path.ChangeExtension(old,".scan.json");if(File.Exists(companion))File.Delete(companion);}
                return true;
            }
            catch(Exception ex){Log("HISTORY FAIL "+ex.GetType().Name);return false;}
        }
        private void ShowHistory()
        {
            if(_busy)return;
            try
            {
                var files=Directory.Exists(HistoryDir)?Directory.GetFiles(HistoryDir,"*.txt").OrderByDescending(x=>x,StringComparer.Ordinal).ToArray():Array.Empty<string>();
                if(files.Length==0){_output.Text=T("No saved scans.","Нет сохранённых сессий.");return;}
                var labels=files.Select(x=>string.Join(" · ",File.ReadLines(x).Take(2))).ToArray();
                new AndroidX.AppCompat.App.AlertDialog.Builder(this).SetTitle(T("Scan history · local","История · локально")).SetItems(labels,(d,a)=>{
                    try
                    {
                        string report=File.ReadAllText(files[a.Which]);
                        new AndroidX.AppCompat.App.AlertDialog.Builder(this).SetTitle(labels[a.Which]).SetMessage(report)
                            .SetPositiveButton("OK",(dd,aa)=>{}).SetNeutralButton(T("Share","Поделиться"),(dd,aa)=>{
                                var send=new Intent(Intent.ActionSend);send.SetType("text/plain");send.PutExtra(Intent.ExtraText,report);
                                StartActivity(Intent.CreateChooser(send,T("Share vehicle data only with trusted recipients","Передавайте данные авто только доверенным получателям")));
                            }).Show();
                    }
                    catch(Exception ex){_output.Text=Describe(ex);}
                }).SetNegativeButton(T("Close","Закрыть"),(d,a)=>{}).Show();
            }
            catch(Exception ex){_output.Text=Describe(ex);}
        }
    }
}
#endif
