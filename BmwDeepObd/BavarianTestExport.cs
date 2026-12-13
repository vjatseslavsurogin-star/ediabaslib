#if BAVARIAN_USB_BASELINE
using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using Android.App;
using Android.Content;
using Path=System.IO.Path;
namespace BmwDeepObd
{
    public partial class BavarianVehicleActivity
    {
        private const int TestZipRequest=612;
        private sealed class TestSession
        {
            public string Name,Adapter,Csv,Started,Ended;
            public readonly StringBuilder Log=new StringBuilder(),Report=new StringBuilder();
            public bool Truncated;
        }
        private TestSession _testSession,_pendingZip;
        private Android.Widget.Button _directZip;
        private void AddTestExportButton(){_directZip=AddButton(T("Export test ZIP","Экспорт тестового ZIP"),(s,e)=>ExportTestZip());_directZip.Visibility=Android.Views.ViewStates.Gone;}
        private void RefreshTestExportButton(){if(_directZip!=null)_directZip.Visibility=TestingEnabled&&!_busy&&_testSession?.Ended!=null?Android.Views.ViewStates.Visible:Android.Views.ViewStates.Gone;}
        private bool _captureTest;
        private bool TestingEnabled=>GetSharedPreferences("bavarian_home",FileCreationMode.Private).GetBoolean("testing",false);
        private void BeginTestSession(string name,string adapter,string csv)
        {
            lock(LogLock){_captureTest=TestingEnabled;_testSession=_captureTest?new TestSession{Name=name,Adapter=BavarianPrivacy.Redact(adapter),Csv=csv,Started=DateTimeOffset.UtcNow.ToString("o")}:null;}
        }
        private void CaptureTestLog(string entry)
        {
            lock(LogLock){if(!_captureTest||_testSession==null)return;if(_testSession.Log.Length+entry.Length<=2*1024*1024)_testSession.Log.Append(entry);else _testSession.Truncated=true;}
        }
        private void CaptureTestReport(string title,string report,bool incomplete)
        {
            lock(LogLock){if(!_captureTest||_testSession==null)return;string entry=title+(incomplete?" · INCOMPLETE":"")+"\n"+report+"\n\n";if(_testSession.Report.Length+entry.Length<=1024*1024)_testSession.Report.Append(entry);else _testSession.Truncated=true;}
        }
        private void EndTestSession()
        {
            lock(LogLock){if(_captureTest&&_testSession!=null)_testSession.Ended=DateTimeOffset.UtcNow.ToString("o");_captureTest=false;}
        }
        private void AddTestExport(List<string> labels,List<Action> actions)
        {
            if(TestingEnabled&&_testSession?.Ended!=null){labels.Add(T("Export test ZIP","Экспорт тестового ZIP"));actions.Add(ExportTestZip);}
        }
        private void OpenUnifiedHistory()
        {
            if(_busy)return;var intent=new Intent(this,typeof(BavarianOfflineActivity));intent.PutExtra("reports",true);StartActivity(intent);
        }
        private void ExportTestZip()
        {
            if(_busy||!TestingEnabled||_testSession?.Ended==null)return;
            new AndroidX.AppCompat.App.AlertDialog.Builder(this).SetTitle(T("Export test package","Экспорт тестового пакета"))
                .SetMessage(T("This session may contain VIN and raw ECU data. Export only to a trusted destination.","Сессия может содержать VIN и исходные данные ECU. Сохраняйте в доверенное место."))
                .SetNegativeButton(T("Cancel","Отмена"),(d,a)=>{})
                .SetPositiveButton(T("Export","Экспорт"),(d,a)=>{_pendingZip=_testSession;var intent=new Intent(Intent.ActionCreateDocument);intent.AddCategory(Intent.CategoryOpenable);intent.SetType("application/zip");intent.PutExtra(Intent.ExtraTitle,"bavarian-test-"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")+".zip");StartActivityForResult(intent,TestZipRequest);}).Show();
        }
        private void WriteTestZip(Result result,Intent data)
        {
            var session=_pendingZip;_pendingZip=null;
            if(result!=Result.Ok||data?.Data==null||session==null)return;
            try
            {
                using var output=ContentResolver.OpenOutputStream(data.Data,"wt");
                if(output==null)throw new IOException("Cannot open ZIP destination");
                using(var zip=new ZipArchive(output,ZipArchiveMode.Create,true))
                {
                    void TextEntry(string name,string text){using var stream=zip.CreateEntry(name).Open();using var writer=new StreamWriter(stream,new UTF8Encoding(false));writer.Write(text);}
                    bool hasCsv=BavarianUsability.SessionCsv(session.Csv,File.Exists)!=null;
                    TextEntry("session.txt","Bavarian Diagnostics 2.5.6\nOperation: "+session.Name+"\nAdapter: "+session.Adapter+"\nStarted: "+session.Started+"\nEnded: "+session.Ended+"\nLog truncated: "+session.Truncated+"\nCSV included: "+hasCsv+"\nOnly this operation is included; raw fields depend on ECU response.");
                    TextEntry("ecu-log.txt",session.Log.ToString());TextEntry("report.txt",session.Report.ToString());
                    if(hasCsv){using var input=File.OpenRead(session.Csv);using var dest=zip.CreateEntry("session.csv").Open();input.CopyTo(dest);}
                }
                _output.Text=T("Test ZIP exported","Тестовый ZIP сохранён");_output.Visibility=Android.Views.ViewStates.Visible;
            }catch(Exception ex){_output.Text=Describe(ex);_output.Visibility=Android.Views.ViewStates.Visible;}
        }
    }
}
#endif
