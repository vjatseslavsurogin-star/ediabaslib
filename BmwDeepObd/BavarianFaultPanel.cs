#if BAVARIAN_USB_BASELINE
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Android.Content;
using Android.Graphics;
using Android.Views;
using Android.Widget;
namespace BmwDeepObd
{
    internal sealed class BavarianFaultPanel : LinearLayout
    {
        private sealed class ModuleResult
        {
            public string Module,Variant,Error,Vin,ExtraNote,ReadAt,Identity;
            public bool Comparable,NoResponse;
            public List<Dictionary<string,string>> Raw;
            public Dictionary<int,List<Dictionary<string,string>>> Details;
            public List<Dictionary<string,string>> Records;
        }
        private readonly bool _ru;
        private readonly List<ModuleResult> _results=new List<ModuleResult>();
        private readonly Spinner _filter,_moduleFilter;
        private readonly EditText _search;
        private string[] _moduleChoices=Array.Empty<string>();
        private readonly CheckBox _moduleStatus;
        private readonly LinearLayout _cards;
        private readonly TextView _summary;
        private readonly TextView[] _counts=new TextView[3];
        private readonly LinearLayout _countRow;
        private string[] _planned=Array.Empty<string>();
        private readonly Android.OS.Handler _renderHandler=new Android.OS.Handler(Android.OS.Looper.MainLooper);
        private Java.Lang.Runnable _pendingRender;
        private int _visibleLimit=BavarianPresentationLimits.FaultPage;
        private const int PageSize=BavarianPresentationLimits.FaultPage;
        private void ScheduleRender(bool reset=false)
        {
            if(reset)_visibleLimit=PageSize;
            if(_pendingRender!=null){_renderHandler.RemoveCallbacks(_pendingRender);_pendingRender.Dispose();}
            _pendingRender=new Java.Lang.Runnable(()=>{var pending=_pendingRender;_pendingRender=null;Render();pending?.Dispose();});
            _renderHandler.PostDelayed(_pendingRender,150);
        }
        protected override void OnDetachedFromWindow()
        {
            if(_pendingRender!=null){_renderHandler.RemoveCallbacks(_pendingRender);_pendingRender.Dispose();_pendingRender=null;}
            base.OnDetachedFromWindow();
        }
        protected override void OnAttachedToWindow(){base.OnAttachedToWindow();Render();}
        private string T(string en,string ru)=>_ru?ru:en;
        private int Dp(int n)=>(int)(n*Resources.DisplayMetrics.Density+0.5f);
        public BavarianFaultPanel(Context context,bool ru):base(context)
        {
            _ru=ru;Orientation=Orientation.Vertical;
            _summary=TextLine(this,T("No scan performed.","Чтение ещё не выполнено."),16);
            _summary.Background=BavarianUi.Shape(context,BavarianUi.Surface);_summary.SetPadding(Dp(10),Dp(6),Dp(10),Dp(6));
            _countRow=new LinearLayout(context){Orientation=Orientation.Horizontal};
            string[] labels={T("Active","Активные"),T("Stored only","Неактивные"),T("Other","Прочие")};
            Color[] colors={BavarianUi.Danger,BavarianUi.Warning,BavarianUi.Muted};
            for(int i=0;i<3;i++)
            {
                var cell=new LinearLayout(context){Orientation=Orientation.Vertical};cell.SetPadding(Dp(10),Dp(10),Dp(10),Dp(10));cell.SetGravity(GravityFlags.Center);cell.Background=BavarianUi.Shape(context,BavarianUi.Surface);
                _counts[i]=BavarianUi.Text(context,"—",26,true);_counts[i].SetTextColor(colors[i]);cell.AddView(_counts[i]);
                cell.AddView(BavarianUi.Text(context,labels[i],11));_countRow.AddView(cell,new LinearLayout.LayoutParams(0,-2,1){RightMargin=Dp(4)});
            }
            AddView(_countRow,new LinearLayout.LayoutParams(-1,-2){TopMargin=Dp(8)});
            _filter=new Spinner(context);var filterAdapter=new ArrayAdapter<string>(context,Android.Resource.Layout.SimpleSpinnerItem,new[]{T("Relevant fault records","Актуальные записи"),T("Active","Активные"),T("Stored only","Неактивные"),T("All records","Все записи")});
            filterAdapter.SetDropDownViewResource(Android.Resource.Layout.SimpleSpinnerDropDownItem);_filter.Adapter=filterAdapter;AddView(_filter);_filter.Visibility=ViewStates.Gone;
            _moduleFilter=new Spinner(context);AddView(_moduleFilter);_moduleFilter.Visibility=ViewStates.Gone;UpdateModules();
            _search=new EditText(context){Hint=T("Search code, name or module","Поиск кода, названия или блока")};_search.SetSingleLine(true);AddView(_search);_search.Visibility=ViewStates.Gone;
            BavarianUi.Action(this,T("Search / filters","Поиск / фильтры"),(s,e)=>{var next=_search.Visibility==ViewStates.Visible?ViewStates.Gone:ViewStates.Visible;_search.Visibility=_filter.Visibility=_moduleFilter.Visibility=next;});
            _moduleStatus=new CheckBox(context){Text=T("Unconfirmed groups / details","Неподтверждённые группы / детали")};BavarianUi.Checkbox(_moduleStatus);AddView(_moduleStatus);
            _cards=new LinearLayout(context){Orientation=Orientation.Vertical};AddView(_cards);
            _filter.ItemSelected+=(s,e)=>ScheduleRender(true);_moduleFilter.ItemSelected+=(s,e)=>ScheduleRender(true);_search.TextChanged+=(s,e)=>ScheduleRender(true);_moduleStatus.CheckedChange+=(s,e)=>ScheduleRender();
        }
        private TextView TextLine(LinearLayout parent,string text,int size)
        {
            var t=BavarianUi.Text(Context,text,size,size>=18);t.SetTextIsSelectable(true);parent.AddView(t);return t;
        }
        private static string Get(Dictionary<string,string> r,string k)=>r.TryGetValue(k,out string value)?value??"":"";
        private void UpdateModules()
        {
            _moduleChoices=_planned.Distinct(StringComparer.Ordinal).ToArray();
            var labels=new[]{T("All modules","Все блоки")}.Concat(_moduleChoices).ToArray();
            var adapter=new ArrayAdapter<string>(Context,Android.Resource.Layout.SimpleSpinnerItem,labels);
            adapter.SetDropDownViewResource(Android.Resource.Layout.SimpleSpinnerDropDownItem);_moduleFilter.Adapter=adapter;
        }
        public void BeginScan(string[] modules){_planned=modules.ToArray();_results.Clear();_expandedModules.Clear();_visibleLimit=PageSize;UpdateModules();Render();}
        internal string[] UnconfirmedModules()=>_planned.Where(p=>!_results.Any(m=>m.Module==p&&m.Records!=null)).Distinct().ToArray();
        public void AddFailure(string module,string error,bool noResponse=false)
        {_results.RemoveAll(m=>m.Module==module);_results.Add(new ModuleResult{Module=module,Error=error,NoResponse=noResponse,ReadAt=DateTimeOffset.Now.ToString("o")});ScheduleRender();}
        internal static List<Dictionary<string,string>> ParseRecords(List<Dictionary<string,string>> rows)=>BavarianFaultRecords.Parse(rows);
        public void AddResult(string module,string variant,List<Dictionary<string,string>> rows,Dictionary<int,List<Dictionary<string,string>>> details=null,string vin=null,string note=null,string identity=null)
        {
            if(rows==null){AddFailure(module,T("No fault response","Ответ памяти ошибок отсутствует"),true);return;}
            var parsed=ParseRecords(rows);
            bool first=!_results.Any(m=>m.Module==module);_results.RemoveAll(m=>m.Module==module);_results.Add(new ModuleResult{Module=module,Variant=variant,Records=parsed,Raw=rows,Identity=identity,Comparable=BavarianFaultRecords.Comparable(rows,parsed),ReadAt=DateTimeOffset.Now.ToString("o"),Details=details,Vin=vin,ExtraNote=note});if(first&&parsed.Any(f=>State(f)=="35"))_expandedModules.Add(module);ScheduleRender();
        }
        internal int ReadGroupCount=>_results.Count(m=>m.Records!=null);
        internal int PlannedGroupCount=>_planned.Length;
        internal int RelevantRecordCount=>_results.Where(m=>m.Records!=null).Sum(m=>BavarianFaultRecords.CountRelevant(m.Records));
        internal BavarianScanSnapshot Capture(string vin,bool partial)=>new BavarianScanSnapshot
        {
            Vin=vin,Time=DateTimeOffset.Now.ToString("o",CultureInfo.InvariantCulture),Partial=partial,
            Groups=_planned.Distinct().Select(module=>{
                var m=_results.FirstOrDefault(x=>x.Module==module);
                return new BavarianScanSnapshot.ScanGroup{Module=module,Variant=m?.Variant,Identity=m?.Identity,Read=m?.Records!=null,Comparable=m?.Comparable??false,ReadAt=m?.ReadAt,
                    States=m?.Records?.Where(r=>Code(r)!="").GroupBy(Code,StringComparer.OrdinalIgnoreCase).ToDictionary(g=>g.Key,g=>string.Join(",",g.Select(State).Distinct().OrderBy(x=>x,StringComparer.Ordinal)),StringComparer.OrdinalIgnoreCase),
                    Codes=m?.Records?.Where(r=>State(r)!="32").Select(Code).Where(c=>!string.IsNullOrWhiteSpace(c)).Distinct().ToArray()??Array.Empty<string>()};
            }).ToArray()
        };
        public string ExportText()
        {
            var lines=new List<string>();
            foreach(string planned in _planned.Where(p=>!_results.Any(m=>m.Module==p)))lines.Add(planned+" · not read");
            foreach(var m in _results)
            {
                lines.Add("\n"+m.Module+" · "+m.Variant);
                if(m.Error!=null){lines.Add("Read failed: "+m.Error);continue;}
                if(m.Vin!=null)lines.Add("VIN: "+m.Vin);
                if(m.ExtraNote!=null)lines.Add(m.ExtraNote);
                lines.Add("Read at: "+m.ReadAt);
                if(!m.Comparable)lines.Add("Unverified fault-memory layout; no absence conclusion.");
                if(m.Records.Count==0)lines.Add("No recognized records");
                foreach(var record in m.Records)
                {
                    lines.Add("\n"+Code(record));
                    lines.AddRange(record.Select(k=>k.Key+": "+k.Value));
                }
                if(m.Raw!=null&&!m.Comparable){lines.Add("\nRAW RESPONSE");foreach(var row in m.Raw)lines.AddRange(row.Select(k=>k.Key+": "+k.Value));}
                if(m.Details!=null)foreach(var pair in m.Details)foreach(var record in pair.Value)
                {
                    lines.Add("\nDETAIL "+pair.Key.ToString("X4"));
                    lines.AddRange(record.Select(k=>k.Key+": "+k.Value));
                }
            }
            return string.Join("\n",lines);
        }
        private static string Code(Dictionary<string,string> r)=>BavarianFaultRecords.Code(r);
        private string Description(ModuleResult m,string code,Dictionary<string,string> f)
        {
            if(m.Variant=="d50m57e0.prg"&&Get(f,"F_VERSION")=="2")
                switch(code)
                {
                    case "4501":return T("EGR control deviation","EGR — отклонение регулирования");
                    case "4587":return T("Fuel filter fault record","Запись неисправности топливного фильтра");
                    case "4548":return T("Power management — closed-circuit current","Энергоменеджмент — ток покоя");
                    case "41AB":return T("Boost pressure plausibility","Правдоподобность давления наддува");
                    case "3F57":return T("Boost actuator fault record","Запись неисправности регулятора наддува");
                    case "4521":return T("Boost control deviation","Отклонение регулирования наддува");
                }
            if(m.Variant=="gs19a.prg"&&Get(f,"F_VERSION")=="2"&&code=="5150")return T("Trailer module CAN message missing","Отсутствует CAN-сообщение от модуля прицепа");
            string original=Get(f,"F_ORT_TEXT");
            string description=Get(f,"F_VERSION")=="2"?BavarianCompactPresentation.Fault(code,original,Get(f,"F_SYMPTOM_TEXT"),_ru):BavarianCompactPresentation.Translate(original,_ru);
            if(string.IsNullOrWhiteSpace(description))description=BavarianCompactPresentation.Translate(Get(f,"F_SYMPTOM_TEXT"),_ru);
            return string.IsNullOrWhiteSpace(description)?T("Description unavailable","Описание недоступно"):description;
        }
        private static string State(Dictionary<string,string> r)=>BavarianFaultRecords.State(r);
        private string Status(string value)=>value switch {
            "35"=>T("ACTIVE / STORED","АКТИВНАЯ / СОХРАНЕНА"),
            "33"=>T("STORED / NOT CURRENT","СОХРАНЕНА / НЕ АКТИВНА"),
            "32"=>T("NOT OCCURRED","НЕ ВОЗНИКАЛА"),
            _=>T("UNKNOWN STATUS","НЕИЗВЕСТНЫЙ СТАТУС")};
        private readonly HashSet<string> _expandedModules=new HashSet<string>(StringComparer.Ordinal);
        private void Render()
        {
            if(_cards==null||_search==null)return;
            _cards.RemoveAllViews();
            int selection=_moduleFilter.SelectedItemPosition;
            string selected=selection>0&&selection<=_moduleChoices.Length?_moduleChoices[selection-1]:null;
            string query=(_search.Text??"").Trim();
            var scoped=_results.Where(m=>m.Records!=null&&(selected==null||m.Module==selected)).ToArray();
            bool Matches(ModuleResult m,Dictionary<string,string> f)=>query.Length==0||(m.Module+" "+m.Variant+" "+Code(f)+" "+Description(m,Code(f),f)+" "+Get(f,"F_ORT_TEXT")+" "+Get(f,"F_SYMPTOM_TEXT")).IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0;
            var records=scoped.SelectMany(m=>m.Records.Where(f=>Matches(m,f))).Where(f=>Code(f)!="").ToList();
            var counts=BavarianUsability.FaultCounts(records.Select(State),scoped.Any(m=>m.Comparable));
            for(int i=0;i<3;i++)_counts[i].Text=counts[i]?.ToString(CultureInfo.InvariantCulture)??"—";
            _summary.Text=T("Read: ","Прочитано: ")+ReadGroupCount+"/"+_planned.Length+" · "+T("Unconfirmed: ","Не подтверждены: ")+(_planned.Length-ReadGroupCount);
            if(_moduleStatus.Checked)foreach(string planned in _planned.Where(p=>(selected==null||p==selected)&&!_results.Any(m=>m.Module==p)))TextLine(_cards,planned+" · "+T("Not checked","Не проверен"),13);
            int shown=0,rendered=0;
            foreach(var m in _results.OrderBy(x=>x.Records?.Any(f=>State(f)=="35")==true?0:x.Records?.Any(f=>State(f)!="32")==true?1:x.Records!=null?2:3))
            {
                if(selected!=null&&m.Module!=selected)continue;
                if(_moduleStatus.Checked&&m.Records!=null)TextLine(_cards,m.Module+(m.Variant==null?"":" · "+m.Variant)+" · "+T("Responded","Ответил"),14);
                if(m.Error!=null){if(_moduleStatus.Checked)TextLine(_cards,m.Module+" · "+(m.NoResponse?T("No response","Нет ответа"):T("Communication error","Ошибка связи"))+(_moduleStatus.Checked?" · "+m.Error:""),13);continue;}
                if(_moduleStatus.Checked&&!string.IsNullOrEmpty(m.Vin))TextLine(_cards,"VIN: "+m.Vin,15);
                if(_moduleStatus.Checked&&!string.IsNullOrEmpty(m.ExtraNote))TextLine(_cards,m.ExtraNote,13);
                if(m.Records.Count==0)
                {
                    var empty=TextLine(_cards,m.Module+"   ·   "+(m.Comparable?T("No recognized records","Нет распознанных записей"):T("Unverified layout","Формат не подтверждён")),15);
                    empty.SetTextColor(m.Comparable?BavarianUi.Green:BavarianUi.Muted);
                    empty.SetPadding(Dp(12),Dp(10),Dp(12),Dp(10));empty.Background=BavarianUi.Shape(Context,BavarianUi.Surface);
                    continue;
                }
                var visible=m.Records.Where(f=>_filter.SelectedItemPosition switch {1=>State(f)=="35",2=>State(f)=="33",3=>true,_=>State(f)!="32"})
                    .Where(f=>Matches(m,f))
                    .OrderBy(f=>State(f)=="35"?0:State(f)=="33"?1:2).ToList();
                bool open=query.Length>0||_expandedModules.Contains(m.Module)||selected!=null;
                string moduleTitle=m.Module+"   ·   "+visible.Count+" "+T("records","записей")+(open?"  ▾":"  ›");
                BavarianUi.Action(_cards,moduleTitle,(s,e)=>{if(!_expandedModules.Add(m.Module))_expandedModules.Remove(m.Module);Render();});
                if(!open)continue;
                shown+=visible.Count;
                if(_moduleStatus.Checked&&visible.Count==0)TextLine(_cards,T("No records matching filter.","Нет записей по фильтру."),14);
                foreach(var f in visible)
                {
                    if(rendered>=_visibleLimit)break;
                    rendered++;
                    string code=Code(f),state=State(f);
                    var card=new LinearLayout(Context){Orientation=Orientation.Vertical};
                    card.SetPadding(Dp(14),Dp(12),Dp(14),Dp(12));card.Background=BavarianUi.TouchSurface(Context,BavarianUi.Surface,20);
                    var lp=new LinearLayout.LayoutParams(-1,-2){TopMargin=Dp(8)};_cards.AddView(card,lp);
                    var head=new LinearLayout(Context){Orientation=Orientation.Horizontal};head.SetGravity(GravityFlags.CenterVertical);card.AddView(head);
                    var statusColor=state=="35"?BavarianUi.Danger:state=="33"?BavarianUi.Warning:BavarianUi.Muted;
                    head.AddView(BavarianUi.Symbol(Context,7,statusColor),new LinearLayout.LayoutParams(Dp(28),Dp(28)){RightMargin=Dp(12)});
                    var labels=new LinearLayout(Context){Orientation=Orientation.Vertical};head.AddView(labels,new LinearLayout.LayoutParams(0,-2,1));
                    var title=BavarianUi.Text(Context,(code==""?T("Unrecognized code","Нераспознанный код"):code)+" · "+Description(m,code,f),16,true);labels.AddView(title);
                    var status=BavarianUi.Text(Context,m.Module+" · "+Status(state),12);status.SetTextColor(statusColor);labels.AddView(status);
                    head.AddView(BavarianUi.Text(Context,"›",24));card.Clickable=true;card.Focusable=true;
                    var expanded=new LinearLayout(Context){Orientation=Orientation.Vertical,Visibility=ViewStates.Gone};card.AddView(expanded);
                    bool populated=false;
                    void PopulateDetails()
                    {
                    if(populated)return;populated=true;
                    string original=string.Join("\n",f.Select(k=>k.Key+": "+k.Value));
                    if(!string.IsNullOrWhiteSpace(Get(f,"F_ORT_TEXT")))TextLine(expanded,T("ECU description: ","Описание ECU: ")+Get(f,"F_ORT_TEXT"),13);
                    if(!string.IsNullOrWhiteSpace(Get(f,"F_SYMPTOM_TEXT")))TextLine(expanded,T("Symptom: ","Симптом: ")+BavarianCompactPresentation.Translate(Get(f,"F_SYMPTOM_TEXT"),_ru),13);
                    TextLine(expanded,m.ReadAt??"",11);
                    if(Get(f,"F_VERSION")=="2"&&Get(f,"F_WARNUNG_NR")=="49")
                        TextLine(expanded,T("May request warning lamp; actual MIL not measured.","Возможен запрос лампы; фактическое состояние MIL не измерено."),13).SetTextColor(BavarianUi.Warning);
                    if(state=="")TextLine(expanded,BavarianCompactPresentation.Translate(Get(f,"F_VORHANDEN_TEXT"),_ru),13).SetTextColor(BavarianUi.Muted);
                    if(int.TryParse(Get(f,"F_ORT_NR"),NumberStyles.Integer,CultureInfo.InvariantCulture,out int codeNum)&&m.Details!=null&&m.Details.TryGetValue(codeNum,out var more)&&more.Count>0)
                    {
                        if(more.Count==1){
                        var d=more[0];
                        if(!string.IsNullOrWhiteSpace(Get(d,"F_PCODE_STRING"))&&Get(d,"F_PCODE_STRING")!="--"&&Get(d,"F_PCODE_STRING")!="??")
                            TextLine(expanded,Get(d,"F_PCODE_STRING")+" · "+Get(d,"F_PCODE_TEXT"),14).SetTextColor(BavarianUi.White);
                        if(int.TryParse(Get(d,"F_HFK"),out int count)&&count>=0)
                            TextLine(expanded,T("Occurrence count: ","Счётчик возникновения: ")+count,14).SetTextColor(BavarianUi.White);
                        if(long.TryParse(Get(d,"F_UW_KM"),out long km)&&km>=0)
                            TextLine(expanded,T("Stored mileage: ","Пробег в памяти: ")+BavarianCompactPresentation.Number(km.ToString(CultureInfo.InvariantCulture)+" km"),14).SetTextColor(BavarianUi.White);
                        }
                        original+="\n\nFS_LESEN_DETAIL\n"+string.Join("\n\n",more.Select(row=>string.Join("\n",row.Select(k=>k.Key+": "+k.Value))));
                    }
                    if(!string.IsNullOrEmpty(code))BavarianUi.Action(expanded,T("Copy fault code","Копировать код"),(s,e)=>{if(Context.GetSystemService(Android.Content.Context.ClipboardService) is Android.Content.ClipboardManager clipboard){clipboard.PrimaryClip=ClipData.NewPlainText("DTC",code);Toast.MakeText(Context,T("Code copied","Код скопирован"),ToastLength.Short).Show();}});
                    BavarianUi.Action(expanded,T("Raw data","Исходные данные"),(s,e)=>new AndroidX.AppCompat.App.AlertDialog.Builder(Context).SetTitle(m.Module+" · "+code)
                        .SetMessage(original).SetPositiveButton("OK",(d,a)=>{}).Show());
                    }
                    card.Click+=(s,e)=>{BavarianUi.Feedback(card);bool open=expanded.Visibility!=ViewStates.Visible;if(open)PopulateDetails();expanded.Visibility=open?ViewStates.Visible:ViewStates.Gone;};
                }
            }
            if(shown>rendered)BavarianUi.Action(_cards,T("Show more records","Показать ещё записи")+" ("+rendered+"/"+shown+")",(s,e)=>{_visibleLimit=BavarianPresentationLimits.NextLimit(_visibleLimit,shown);Render();});
            if(shown==0&&_results.Count==0)TextLine(_cards,_planned.Length==0?T("No scan yet","Нет результатов"):T("Waiting for results","Ожидание результатов"),14);
        }
    }
}
#endif
