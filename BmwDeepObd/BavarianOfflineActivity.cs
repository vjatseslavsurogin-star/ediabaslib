#if BAVARIAN_USB_BASELINE
using System;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using Android.App;
using Android.Content;
using Android.OS;
using Android.Graphics;
using Android.Graphics.Pdf;
using Android.Views;
using Android.Widget;
using AndroidX.AppCompat.App;
using Path=System.IO.Path;
namespace BmwDeepObd
{
    [Activity(Label="Saved diagnostics",Exported=false,Name=ActivityCommon.AppNameSpace+"."+nameof(BavarianOfflineActivity))]
    public class BavarianOfflineActivity:AppCompatActivity
    {
        private bool _ru,_reports,_loading;
        private LinearLayout _body,_content;
        private TextView _state;
        private string _report;
        private bool _comparison;
        private Sample[] _first=Array.Empty<Sample>(),_second=Array.Empty<Sample>();
        private string _a="",_b="";
        private sealed record Sample(DateTimeOffset Time,string Variant,string Job,double Value,string Unit);
        private string T(string en,string ru)=>_ru?ru:en;
        protected override void OnCreate(Bundle saved)
        {
            BavarianUi.ApplyTheme(this);base.OnCreate(saved);SupportActionBar?.Hide();_ru=BavarianLanguage.IsRussian(this);_reports=Intent?.GetBooleanExtra("reports",false)??false;
            BavarianUi.Shell(this,_reports?1:2,_ru,i=>{if(i<0)OnBackPressed();else if(!_loading)BavarianUi.NavigateHome(this,i);},out _body);
            _body.AddView(BavarianUi.Text(this,_reports?T("Diagnostic history","История диагностики"):T("Recorded parameters","Записи параметров"),25,true));
            _body.AddView(BavarianUi.Text(this,_reports?T("Local reports · may contain VIN.","Локальные отчёты · могут содержать VIN."):T("ECU CSV only. Compare the same variant, parameter and unit over elapsed time; driving conditions may differ.","Только ECU CSV. Сравнение одного варианта, параметра и единицы по времени; условия поездок могут отличаться."),13));
            if(_reports)
            {
                BavarianUi.Action(_body,T("Saved scans","Сохранённые проверки"),(s,e)=>ChooseReport(),true);
                BavarianUi.Action(_body,T("Compare two scans","Сравнить две диагностики"),(s,e)=>ChooseComparison());
            }
            else
            {
                BavarianUi.Action(_body,T("Saved recordings","Сохранённые записи"),(s,e)=>ChooseLog(false),true);
                BavarianUi.Action(_body,T("Choose session B · optional","Выбрать сессию B · необязательно"),(s,e)=>ChooseLog(true));
                BavarianUi.Action(_body,T("Clear comparison","Очистить сравнение"),(s,e)=>{if(_loading)return;_second=Array.Empty<Sample>();_b="";RenderSignals();});
            }
            _state=BavarianUi.Text(this,"",13);_body.AddView(_state);
            _content=new LinearLayout(this){Orientation=Orientation.Vertical};_body.AddView(_content);
            if(_reports){if(Intent?.GetBooleanExtra("latest_scan",false)==true)OpenLatestScan();else ChooseReport();}
        }
        public override void OnBackPressed(){if(_loading)return;if(_reports&&_report!=null){ChooseReport();return;}base.OnBackPressed();}
        private void ChooseLog(bool second)
        {
            if(_loading)return;
            try
            {
                string dir=Path.Combine(FilesDir.AbsolutePath,"bavarian-csv");
                var files=Directory.Exists(dir)?Directory.GetFiles(dir,"*.csv").OrderByDescending(x=>x,StringComparer.Ordinal).ToArray():Array.Empty<string>();
                if(files.Length==0){_state.Text=T("No saved logs.","Нет сохранённых логов.");return;}
                new AndroidX.AppCompat.App.AlertDialog.Builder(this).SetItems(files.Select(Path.GetFileName).ToArray(),async(d,a)=>{
                    if(_loading)return;_loading=true;string file=files[a.Which];_state.Text=T("Loading CSV…","Чтение CSV…");
                    try
                    {
                        var samples=await Task.Run(()=>ReadCsv(file));if(IsFinishing||IsDestroyed)return;if(samples.Length==0)throw new IOException("No valid ECU samples");
                        if(second){_second=samples;_b=Path.GetFileName(files[a.Which]);}
                        else{_first=samples;_a=Path.GetFileName(files[a.Which]);}
                        RenderSignals();
                    }catch(Exception ex){if(!IsFinishing&&!IsDestroyed)_state.Text=ex.Message;}finally{_loading=false;}
                }).Show();
            }catch(Exception ex){_state.Text=ex.Message;}
        }
        private static string[] CsvFields(string line)
        {
            var fields=new List<string>();var b=new StringBuilder();bool quoted=false;
            for(int i=0;i<line.Length;i++){char c=line[i];if(c=='"'){if(quoted&&i+1<line.Length&&line[i+1]=='"'){b.Append('"');i++;}else quoted=!quoted;}else if(c==','&&!quoted){fields.Add(b.ToString());b.Clear();}else b.Append(c);}
            if(quoted)return Array.Empty<string>();fields.Add(b.ToString());return fields.ToArray();
        }
        private static Sample[] ReadCsv(string path)
        {
            if(new FileInfo(path).Length>20*1024*1024)throw new IOException("Log exceeds 20 MB viewer limit");
            using var r=new StreamReader(path);if(r.ReadLine()!=BavarianLiveFrame.CsvHeader)throw new IOException("Unknown CSV format");
            var list=new List<Sample>();string line;
            while((line=r.ReadLine())!=null)
            {
                if(list.Count>=100000)throw new IOException("Log exceeds 100000 sample viewer limit");
                var f=CsvFields(line);
                if(f.Length!=8||f[1]!="ECU"||!DateTimeOffset.TryParse(f[0],CultureInfo.InvariantCulture,DateTimeStyles.None,out var time)||!double.TryParse(f[4],NumberStyles.Float,CultureInfo.InvariantCulture,out var value)||!double.IsFinite(value))continue;
                list.Add(new Sample(time,f[2],f[3],value,f[5]));
            }
            return list.ToArray();
        }
        private void RenderSignals()
        {
            _content.RemoveAllViews();_state.Text="A: "+(_a==""?"—":_a)+"\nB: "+(_b==""?"—":_b);
            if(_first.Length==0)return;
            var secondKeys=_second.Select(x=>(x.Variant,x.Job,x.Unit)).ToHashSet();
            var keys=_first.Select(x=>(x.Variant,x.Job,x.Unit)).Distinct().Where(k=>_second.Length==0||secondKeys.Contains(k)).ToArray();
            if(keys.Length==0){_content.AddView(BavarianUi.Text(this,T("No comparable parameters.","Нет сопоставимых параметров."),15,true));return;}
            foreach(var k in keys)
            {
                var key=k;
                BavarianUi.Action(_content,BavarianLiveFrame.Label(key.Job,_ru)+" · "+key.Unit,(s,e)=>{
                    var first=_first.Where(x=>x.Variant==key.Variant&&x.Job==key.Job&&x.Unit==key.Unit).OrderBy(x=>x.Time).ToArray();
                    var second=_second.Where(x=>x.Variant==key.Variant&&x.Job==key.Job&&x.Unit==key.Unit).OrderBy(x=>x.Time).ToArray();
                    var panel=new LinearLayout(this){Orientation=Orientation.Vertical};panel.AddView(new LogPlot(this,first,second),new LinearLayout.LayoutParams(-1,BavarianUi.Dp(this,240)));
                    string Summary(string label,Sample[] data)=>data.Length==0?"":label+" · n="+data.Length+"\nmin "+data.Min(x=>x.Value).ToString("0.##",CultureInfo.InvariantCulture)+"  max "+data.Max(x=>x.Value).ToString("0.##",CultureInfo.InvariantCulture)+"  mean "+data.Average(x=>x.Value).ToString("0.##",CultureInfo.InvariantCulture)+" "+key.Unit;
                    panel.AddView(BavarianUi.Text(this,Summary("A",first)+"\n"+Summary("B",second),14,true));
                    panel.AddView(BavarianUi.Text(this,T("Descriptive statistics only; not a tuning or health verdict.","Только описательная статистика, не заключение о тюнинге или исправности."),12));
                    new AndroidX.AppCompat.App.AlertDialog.Builder(this).SetTitle(BavarianLiveFrame.Label(key.Job,_ru)).SetView(panel).SetPositiveButton("OK",(d,a)=>{}).Show();
                });
            }
        }
        private sealed class LogPlot:View
        {
            private readonly Sample[] _a,_b;private readonly Paint _p=new Paint(PaintFlags.AntiAlias);
            private readonly double _min,_max;
            public LogPlot(Context c,Sample[] a,Sample[] b):base(c){_a=a;_b=b;var all=a.Concat(b);_min=all.Select(s=>s.Value).DefaultIfEmpty(0).Min();_max=all.Select(s=>s.Value).DefaultIfEmpty(1).Max();}
            protected override void OnDraw(Canvas canvas)
            {
                base.OnDraw(canvas);canvas.DrawColor(BavarianUi.Surface);
                if(_a.Length==0&&_b.Length==0)return;
                double min=_min,max=_max;if(max-min<1e-8){min-=0.5;max+=0.5;}
                double Seconds(Sample[] s)=>s.Length==0?0:(s[s.Length-1].Time-s[0].Time).TotalSeconds;
                double duration=Math.Max(1,Math.Max(Seconds(_a),Seconds(_b)));
                float left=12,top=30,right=Width-12,bottom=Height-30;if(right<=left||bottom<=top)return;
                _p.Color=BavarianUi.Muted;_p.TextSize=12*Resources.DisplayMetrics.Density;canvas.DrawText(max.ToString("0.##",CultureInfo.InvariantCulture),left,top,_p);canvas.DrawText(min.ToString("0.##",CultureInfo.InvariantCulture),left,bottom,_p);canvas.DrawText(duration.ToString("0.0",CultureInfo.InvariantCulture)+" s",left,Height-5,_p);
                void Draw(Sample[] series,Color color)
                {
                    if(series.Length==0)return;_p.Color=color;_p.StrokeWidth=2*Resources.DisplayMetrics.Density;int step=Math.Max(1,series.Length/2000);float X(Sample s)=>left+(right-left)*(float)((s.Time-series[0].Time).TotalSeconds/duration);float Y(Sample s)=>bottom-(bottom-top)*(float)((s.Value-min)/(max-min));
                    var last=series[0];canvas.DrawCircle(X(last),Y(last),3,_p);
                    for(int i=step;i<series.Length;i+=step){var now=series[i];canvas.DrawLine(X(last),Y(last),X(now),Y(now),_p);last=now;}
                    var end=series[series.Length-1];canvas.DrawLine(X(last),Y(last),X(end),Y(end),_p);
                }
                Draw(_a,BavarianUi.Blue);Draw(_b,BavarianUi.Compare);
            }
        }
        private async void ChooseComparison()
        {
            if(_loading)return;
            _loading=true;_state.Text=T("Loading scan history…","Загрузка истории…");
            try
            {
                var dir=Path.Combine(FilesDir.AbsolutePath,"bavarian-history");
                var files=Directory.Exists(dir)?Directory.GetFiles(dir,"*.scan.json").OrderBy(x=>x,StringComparer.Ordinal).ToArray():Array.Empty<string>();
                BavarianScanSnapshot Read(string file)
                {
                    if(new FileInfo(file).Length>512*1024)throw new IOException("Snapshot too large");
                    return System.Text.Json.JsonSerializer.Deserialize<BavarianScanSnapshot>(File.ReadAllText(file));
                }
                var scans=await Task.Run(()=>{var list=new List<BavarianScanSnapshot>();foreach(var file in files)try{var x=Read(file);if(x?.Schema==1&&BavarianScanSnapshot.ValidVin(x.Vin)&&x.Groups!=null&&x.Groups.Any(g=>g!=null&&BavarianDiagnosticAccuracy.SameIdentity(g.Identity,g.Identity)))list.Add(x);}catch(Exception){}return list;});
                if(IsFinishing||IsDestroyed)return;
                _state.Text="";
                if(scans.Count<2){_state.Text=T("Two scans with verified VIN and IDENT (V2.4.5 or later) are needed.","Нужны две проверки с подтверждённым VIN и IDENT (V2.4.5 или новее).");return;}
                string Label(BavarianScanSnapshot x)=>BavarianReportPresentation.Date(x.Time)+" · "+BavarianUsability.MaskVin(x.Vin)+(x.Partial?T(" · partial"," · частично"):"")+(x.Imported?T(" · restored"," · восстановлено"):"");
                new AndroidX.AppCompat.App.AlertDialog.Builder(this).SetTitle(T("Choose earlier scan","Выберите раннюю проверку")).SetItems(scans.Select(Label).ToArray(),(d,a)=>{
                    var first=scans[a.Which];var later=scans.Skip(a.Which+1).Where(x=>x.Vin==first.Vin).ToArray();
                    if(later.Length==0){_state.Text=T("No later scan with the same verified VIN.","Нет поздней проверки с тем же подтверждённым VIN.");return;}
                    new AndroidX.AppCompat.App.AlertDialog.Builder(this).SetTitle(T("Choose later scan","Выберите позднюю проверку")).SetItems(later.Select(Label).ToArray(),(dd,aa)=>{
                        try{_report=string.Join("\n",BavarianScanSnapshot.Compare(first,later[aa.Which],_ru));_comparison=true;RenderReport();}catch(Exception ex){_state.Text=ex.Message;}
                    }).Show();
                }).Show();
            }catch(Exception ex){if(!IsFinishing&&!IsDestroyed)_state.Text=ex.Message;}finally{_loading=false;}
        }
        private void RenderReport()
        {
            _content.RemoveAllViews();
            string friendly=_comparison?BavarianPrivacy.Redact(_report):BavarianReportPresentation.Friendly(_report,_ru);
            var report=BavarianReportPresentation.Parse(_report,_ru);
            if(!_comparison)
            {
                var summary=new LinearLayout(this){Orientation=Orientation.Vertical};summary.Background=BavarianUi.Shape(this,BavarianUi.Surface);summary.SetPadding(BavarianUi.Dp(this,14),BavarianUi.Dp(this,12),BavarianUi.Dp(this,14),BavarianUi.Dp(this,12));
                summary.AddView(BavarianUi.Text(this,report.Title,21,true));summary.AddView(BavarianUi.Text(this,report.Date,13));if(report.Profile!="—")summary.AddView(BavarianUi.Text(this,report.Profile,13));if(report.Vin!="—")summary.AddView(BavarianUi.Text(this,"VIN: "+report.Vin,12));
                if(report.IsScan)summary.AddView(BavarianUi.Text(this,T("Groups read: ","Групп прочитано: ")+report.Coverage+"   ·   "+T("Records: ","Записи: ")+report.Records,17,true));
                if(report.Partial){var warning=BavarianUi.Text(this,T("Partial check","Частичная проверка"),14,true);warning.SetTextColor(BavarianUi.Warning);summary.AddView(warning);}
                _content.AddView(summary);
                foreach(var fault in report.Faults)
                {
                    var card=new LinearLayout(this){Orientation=Orientation.Vertical};card.Background=BavarianUi.Shape(this,BavarianUi.Surface);card.SetPadding(BavarianUi.Dp(this,14),BavarianUi.Dp(this,12),BavarianUi.Dp(this,14),BavarianUi.Dp(this,12));
                    var title=BavarianUi.Text(this,fault.Module+" · "+fault.Code+" · "+BavarianReportPresentation.Status(fault.State,_ru),15,true);title.SetTextColor(fault.State=="35"?BavarianUi.Danger:fault.State=="33"?BavarianUi.Warning:BavarianUi.Muted);card.AddView(title);card.AddView(BavarianUi.Text(this,fault.Description,14,true));
                    _content.AddView(card,new LinearLayout.LayoutParams(-1,-2){TopMargin=BavarianUi.Dp(this,6)});
                }
                foreach(var reading in report.Measurements)_content.AddView(BavarianUi.Text(this,reading,16,true),new LinearLayout.LayoutParams(-1,-2){TopMargin=BavarianUi.Dp(this,8)});
                if(report.Faults.Count==0&&report.Measurements.Count==0)_content.AddView(BavarianUi.Text(this,T("No structured readings available. See technical details.","Нет структурированных показаний. См. технические подробности."),14));
                foreach(var note in report.Notes)_content.AddView(BavarianUi.Text(this,note,13));
            }
            else _content.AddView(BavarianUi.Text(this,friendly,14));
            BavarianUi.Action(_content,T("Save PDF report","Сохранить PDF-отчёт"),(s,e)=>ExportReport(725),true);
            var details=new LinearLayout(this){Orientation=Orientation.Vertical,Visibility=ViewStates.Gone};
            BavarianUi.Action(_content,T("Technical details","Технические подробности"),(s,e)=>details.Visibility=details.Visibility==ViewStates.Visible?ViewStates.Gone:ViewStates.Visible);
            int end=BavarianPresentationLimits.PreviewEnd(_report);
            details.AddView(BavarianUi.Text(this,_report.Substring(0,end),12));
            if(end<_report.Length)details.AddView(BavarianUi.Text(this,T("Preview shortened; technical export contains all data.","Предпросмотр сокращён; технический экспорт содержит все данные."),12));
            BavarianUi.Action(details,T("Export original TXT","Экспорт исходного TXT"),(s,e)=>ExportReport(726));
            _content.AddView(details);
        }
        private void ExportReport(int request)
        {
            if(_loading||_report==null)return;
            void OpenDestination(){var intent=new Intent(Intent.ActionCreateDocument);intent.AddCategory(Intent.CategoryOpenable);intent.SetType(request==725?"application/pdf":"text/plain");intent.PutExtra(Intent.ExtraTitle,request==725?"Bavarian-report.pdf":"Bavarian-technical.txt");StartActivityForResult(intent,request);}
            if(request==726)new AndroidX.AppCompat.App.AlertDialog.Builder(this).SetTitle(T("Export original data","Экспорт исходных данных")).SetMessage(T("The original report may contain VIN and raw ECU data. Use a trusted destination.","Исходный отчёт может содержать VIN и технические данные ECU. Сохраняйте в доверенное место.")).SetPositiveButton(T("Export","Экспорт"),(d,a)=>OpenDestination()).SetNegativeButton(T("Cancel","Отмена"),(d,a)=>{}).Show();else OpenDestination();
        }
        private async void OpenLatestScan()
        {
            if(_loading)return;_loading=true;
            try{string dir=Path.Combine(FilesDir.AbsolutePath,"bavarian-history");string path=Directory.Exists(dir)?Directory.GetFiles(dir,"*.txt").OrderByDescending(x=>x,StringComparer.Ordinal).FirstOrDefault(x=>File.Exists(Path.ChangeExtension(x,".scan.json"))):null;if(path==null){_state.Text=T("No saved scans","Нет сохранённых проверок");return;}var report=await Task.Run(()=>{if(new FileInfo(path).Length>512*1024)throw new IOException("Report exceeds viewer limit");return File.ReadAllText(path);});if(IsFinishing||IsDestroyed)return;_report=report;_comparison=false;RenderReport();}catch(Exception ex){if(!IsFinishing&&!IsDestroyed)_state.Text=ex.Message;}finally{_loading=false;}
        }
        private async void ChooseReport()
        {
            if(_loading)return;_loading=true;
            try
            {
                string dir=Path.Combine(FilesDir.AbsolutePath,"bavarian-history");var files=Directory.Exists(dir)?Directory.GetFiles(dir,"*.txt").OrderByDescending(x=>x,StringComparer.Ordinal).ToArray():Array.Empty<string>();
                var headers=await Task.Run(()=>files.Select(file=>{try{return File.ReadLines(file).Take(2).ToArray();}catch(Exception){return Array.Empty<string>();}}).ToArray());
                if(IsFinishing||IsDestroyed)return;_content.RemoveAllViews();_report=null;_state.Text="";
                if(files.Length==0){_state.Text=T("No saved reports.","Нет сохранённых отчётов.");return;}
                string day=null;
                for(int i=0;i<files.Length;i++)
                {
                    string file=files[i];var header=headers[i];string date=BavarianReportPresentation.Date(header.FirstOrDefault(),true);
                    if(day!=date){day=date;_content.AddView(BavarianUi.Text(this,day,14,true),new LinearLayout.LayoutParams(-1,-2){TopMargin=BavarianUi.Dp(this,12)});}
                    string raw=header.Skip(1).FirstOrDefault()??"";
                    var card=new LinearLayout(this){Orientation=Orientation.Vertical};card.Background=BavarianUi.TouchSurface(this,BavarianUi.Surface);card.SetPadding(BavarianUi.Dp(this,14),BavarianUi.Dp(this,12),BavarianUi.Dp(this,14),BavarianUi.Dp(this,12));card.Clickable=true;card.Focusable=true;
                    card.AddView(BavarianUi.Text(this,BavarianReportPresentation.Title(raw,_ru),16,true));
                    card.AddView(BavarianUi.Text(this,BavarianReportPresentation.Date(header.FirstOrDefault())+(raw.Contains("INCOMPLETE")?T(" · Partial"," · Частичная"):""),12));
                    card.Click+=async(s,e)=>{if(_loading)return;_loading=true;try{var report=await Task.Run(()=>{if(new FileInfo(file).Length>512*1024)throw new IOException("Report exceeds viewer limit");return File.ReadAllText(file);});if(IsFinishing||IsDestroyed)return;_report=report;_comparison=false;RenderReport();if(_body.Parent is ScrollView scroll)scroll.Post(new Java.Lang.Runnable(()=>scroll.ScrollTo(0,0)));}catch(Exception ex){if(!IsFinishing&&!IsDestroyed)_state.Text=ex.Message;}finally{_loading=false;}};
                    _content.AddView(card,new LinearLayout.LayoutParams(-1,-2){TopMargin=BavarianUi.Dp(this,6)});
                }
            }catch(Exception ex){if(!IsFinishing&&!IsDestroyed)_state.Text=ex.Message;}finally{_loading=false;}
        }
        protected override async void OnActivityResult(int requestCode,Result resultCode,Intent data)
        {
            base.OnActivityResult(requestCode,resultCode,data);
            if((requestCode!=725&&requestCode!=726)||resultCode!=Result.Ok||data?.Data==null||_report==null||_loading)return;
            bool comparison=_comparison;var parsed=BavarianReportPresentation.Parse(_report,_ru);string report=requestCode==726?_report:comparison?BavarianPrivacy.Redact(_report):string.Join("\n",BavarianReportPresentation.Body(parsed,_ru));var uri=data.Data;bool ru=_ru;_loading=true;_state.Text=T("Exporting PDF…","Экспорт PDF…");
            try
            {
                await Task.Run(()=>{
                using var output=ContentResolver.OpenOutputStream(uri,"wt");
                if(output==null)throw new IOException("Unable to open destination");
                if(requestCode==726){using var writer=new StreamWriter(output,new UTF8Encoding(false));writer.Write(report);writer.Flush();return;}
                using var pdf=new PdfDocument();
                using var paint=new Paint(PaintFlags.AntiAlias);
                using var normal=Typeface.Create("sans-serif",TypefaceStyle.Normal);
                using var medium=Typeface.Create("sans-serif-medium",TypefaceStyle.Normal);
                var ink=Color.ParseColor("#202228");
                var muted=Color.ParseColor("#586578");
                var amber=Color.ParseColor("#DCA251");
                var dark=Color.ParseColor("#17191D");
                var pale=Color.ParseColor("#FFF3DF");
                var rule=Color.ParseColor("#E2E5E9");
                const float left=38,right=557,bottom=780;
                int pageNumber=0;
                PdfDocument.Page page=null;
                float y=0;
                string Local(string en,string russian)=>ru?russian:en;
                void Fill(Canvas c,float l,float t,float r,float b,Color color)
                {
                    paint.Color=color;paint.SetStyle(Paint.Style.Fill);c.DrawRect(l,t,r,b,paint);
                }
                void Font(float size,Color color,bool bold=false)
                {
                    paint.Color=color;paint.TextSize=size;paint.SetTypeface(bold?medium:normal);paint.SetStyle(Paint.Style.Fill);
                }
                void FinishPage()
                {
                    if(page==null)return;
                    var c=page.Canvas;Fill(c,left,796,right,797,rule);
                    Font(9,muted);c.DrawText("BAVARIAN  /  DIAGNOSTICS",left,814,paint);
                    string number=Local("Page ","Страница ")+pageNumber.ToString(CultureInfo.InvariantCulture);
                    c.DrawText(number,right-paint.MeasureText(number),814,paint);
                    pdf.FinishPage(page);page=null;
                }
                void StartPage()
                {
                    FinishPage();
                    page=pdf.StartPage(new PdfDocument.PageInfo.Builder(595,842,++pageNumber).Create());
                    var c=page.Canvas;c.DrawColor(Color.White);
                    Fill(c,left,27,left+34,61,dark);
                    Font(26,amber,true);c.DrawText("B",left+8,54,paint);
                    Font(20,ink,true);c.DrawText("BAVARIAN DIAGNOSTICS",left+45,42,paint);
                    Font(10,muted);c.DrawText(Local("VEHICLE DIAGNOSTIC REPORT","ОТЧЁТ О ДИАГНОСТИКЕ АВТОМОБИЛЯ"),left+45,57,paint);
                    Fill(c,left,76,right,79,amber);
                    Font(9,muted);c.DrawText(Local("Saved readings · not a repair certificate","Сохранённые данные · не заключение о ремонте"),left,99,paint);
                    y=118;
                    if(pageNumber==1&&!comparison)
                    {
                        Font(19,ink,true);string title=parsed.Title;while(title.Length>1&&paint.MeasureText(title)>right-left)title=title.Substring(0,title.Length-1);c.DrawText(title,left,y+14,paint);y+=25;
                        Font(10,muted);c.DrawText(parsed.Date+"   ·   VIN: "+parsed.Vin,left,y+10,paint);y+=19;
                        if(parsed.Profile!="—"){c.DrawText(parsed.Profile,left,y+10,paint);y+=19;}
                        if(parsed.IsScan)
                        {
                            string[] names={Local("Fault records","Записи ошибок"),Local("Groups read","Групп прочитано"),Local("Not read","Не прочитано")};
                            string[] values={parsed.Records,parsed.Coverage,BavarianReportPresentation.MissingGroups(parsed.Coverage)};
                            float width=(right-left-16)/3;
                            for(int i=0;i<3;i++){float x=left+i*(width+8);Fill(c,x,y,x+width,y+53,Color.ParseColor("#F2F3F5"));Font(9,muted);c.DrawText(names[i],x+9,y+15,paint);Font(20,ink,true);c.DrawText(values[i],x+9,y+40,paint);}
                            y+=62;
                        }
                        if(parsed.Partial){Fill(c,left,y,right,y+24,pale);Font(11,Color.ParseColor("#875817"),true);c.DrawText(Local("Partial check","Частичная проверка"),left+8,y+16,paint);y+=32;}
                        y+=8;
                    }
                }
                var modules=BavarianScanCatalog.DiscoveryGroups.Select(BavarianScanCatalog.Module).ToHashSet(StringComparer.Ordinal);
                bool IsModule(string line)
                {
                    int sep=line.IndexOf(" · ",StringComparison.Ordinal);
                    if(sep<=0||!modules.Contains(line.Substring(0,sep)))return false;
                    string detail=line.Substring(sep+3).Trim();
                    return detail.EndsWith(".prg",StringComparison.OrdinalIgnoreCase)||detail==""||detail=="not read";
                }
                bool IsField(string line)=>new[]{"VIN: ","Groups read: ","Групп прочитано: ","Recognized fault records: ","Распознанные записи: ","Read at: "}.Any(p=>line.StartsWith(p,StringComparison.Ordinal));
                StartPage();
                foreach(string source in report.Replace("\r","").Split('\n'))
                {
                    if(source.Length==0){if(y+7<=bottom)y+=7;continue;}
                    bool heading=IsModule(source)||new[]{Local("Fault records","Обнаруженные записи"),Local("Next steps","Дальнейшие действия"),Local("Reported readings","Сохранённые показания"),Local("Reading coverage","Охват проверки")}.Contains(source);
                    bool field=IsField(source);
                    float size=heading?11.5f:10f;
                    var color=source.EndsWith(" · "+Local("Active","Активная"),StringComparison.Ordinal)?Color.ParseColor("#B3262D"):source.EndsWith(" · "+Local("Stored","Сохранённая"),StringComparison.Ordinal)?Color.ParseColor("#875817"):heading?ink:field?dark:ink;
                    int offset=0;bool first=true;
                    while(offset<source.Length)
                    {
                        Font(size,color,heading||field);
                        float available=right-left-(heading?16:0);
                        int n=Math.Min(95,source.Length-offset);
                        while(n>1&&paint.MeasureText(source.Substring(offset,n))>available)n--;
                        if(offset+n<source.Length&&char.IsHighSurrogate(source[offset+n-1]))n--;
                        if(n<=0)n=Math.Min(2,source.Length-offset);
                        // Preserve all source characters, including leading and trailing spaces.
                        string part=source.Substring(offset,n);
                        float height=heading?24:15;
                        if(y+height+(heading&&first?15:0)>bottom)
                        {
                            StartPage();
                            Font(size,color,heading||field);
                        }
                        if(heading)
                        {
                            Fill(page.Canvas,left,y,right,y+height,pale);
                            Fill(page.Canvas,left,y,left+3,y+height,amber);
                            Font(size,color,true);
                        }
                        page.Canvas.DrawText(part,left+(heading?8:0),y+(heading?16:11),paint);
                        y+=height;offset+=n;first=false;
                    }
                    if(heading)y+=4;
                }
                FinishPage();
                pdf.WriteTo(output);output.Flush();
                });
                if(!IsFinishing&&!IsDestroyed)_state.Text=requestCode==725?T("PDF saved.","PDF сохранён."):T("Technical report saved.","Технический отчёт сохранён.");
            }catch(Exception ex){if(!IsFinishing&&!IsDestroyed)_state.Text=T("PDF not saved: ","PDF не сохранён: ")+ex.Message;}finally{_loading=false;}
        }
    }
}
#endif
