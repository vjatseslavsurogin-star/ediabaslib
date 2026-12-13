#if BAVARIAN_USB_BASELINE
using System;
using Android.App;
using Android.Content;
using ColorStateList = Android.Content.Res.ColorStateList;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Views;
using Android.Widget;
namespace BmwDeepObd
{
    internal static class BavarianUi
    {
        // Legacy member names Blue/White denote accent and foreground, not literal colors.
        internal static bool IsLight { get; private set; }
        private static Color C(string dark,string light)=>Color.ParseColor(IsLight?light:dark);
        internal static Color Bg=>C("#101114","#F2F2F7");
        internal static Color Surface=>C("#1C1D22","#FFFFFF");
        internal static Color Line=>C("#303238","#DDE3EA");
        internal static Color White=>C("#F7F8FA","#141A23");
        internal static Color Muted=>C("#9EA7B5","#586578");
        internal static Color Blue=>C("#E9AE54","#975600");
        internal static Color Green=>C("#70C99C","#167348");
        internal static Color Warning=>C("#FFB04D","#935600");
        internal static Color Danger=>C("#FF7777","#B3262D");
        internal static Color Primary=>Color.ParseColor("#DCA251");
        internal static Color OnPrimary=>Color.ParseColor("#15100B");
        internal static Color Selected=>C("#30271A","#FFF3DF");
        internal static Color Compare=>C("#B8C6D9","#536D92");
        internal static string Appearance(Context c)=>c.GetSharedPreferences("bavarian_home",FileCreationMode.Private).GetString("appearance","system")??"system";
        internal static bool Compact(Context c)=>c.GetSharedPreferences("bavarian_home",FileCreationMode.Private).GetBoolean("compact",true);
        internal static void ApplyTheme(Activity a)
        {
            string mode=Appearance(a);
            IsLight=mode=="light"||(mode=="system"&&(a.Resources.Configuration.UiMode&Android.Content.Res.UiMode.NightMask)!=Android.Content.Res.UiMode.NightYes);
            a.SetTheme(IsLight?Resource.Style.BavarianAmberLight:Resource.Style.BavarianAmberDark);
        }
        internal static void ApplyWindow(Activity a)
        {
            a.Window.SetStatusBarColor(Bg);a.Window.SetNavigationBarColor(Bg);
            if(a.GetSharedPreferences("bavarian_home",FileCreationMode.Private).GetBoolean("fullscreen",false))
                a.Window.SetFlags(WindowManagerFlags.Fullscreen,WindowManagerFlags.Fullscreen);
            else a.Window.ClearFlags(WindowManagerFlags.Fullscreen);
        }
        internal static void Feedback(View v)
        {
            if(v.Context.GetSharedPreferences("bavarian_home",FileCreationMode.Private).GetBoolean("haptics",false))v.PerformHapticFeedback(FeedbackConstants.VirtualKey);
        }
        internal static int Dp(Context c,int n)=>(int)(n*c.Resources.DisplayMetrics.Density+0.5f);
        internal static GradientDrawable Shape(Context c,Color color,int radius=20)
        {
            var s=new GradientDrawable();s.SetColor(color);s.SetCornerRadius(Dp(c,radius));return s;
        }
        internal static bool Animations(Context c)=>c.GetSharedPreferences("bavarian_home",FileCreationMode.Private).GetBoolean("animations",true)&&(!OperatingSystem.IsAndroidVersionAtLeast(26)||Android.Animation.ValueAnimator.AreAnimatorsEnabled());
        internal static Drawable TouchSurface(Context c,Color color,int radius=18)
        {
            return new RippleDrawable(ColorStateList.ValueOf(Color.ParseColor("#30DCA251")),Shape(c,color,radius),Shape(c,Color.White,radius));
        }
        internal static void Enter(View view)
        {
            if(!Animations(view.Context))return;
            view.Animate().Cancel();view.Alpha=0.90f;view.TranslationY=Dp(view.Context,4);
            view.Animate().Alpha(1f).TranslationY(0f).SetDuration(180).Start();
        }
        private static readonly Lazy<Typeface> BodyTypeface=new Lazy<Typeface>(()=>Typeface.Create("sans-serif",TypefaceStyle.Normal));
        private static readonly Lazy<Typeface> TitleTypeface=new Lazy<Typeface>(()=>Typeface.Create("sans-serif-medium",TypefaceStyle.Normal));
        internal static TextView Text(Context c,string text,int size,bool title=false)
        {
            var t=new TextView(c){Text=text,TextSize=size};t.SetTextColor(title?White:Muted);
            t.SetTypeface(title?TitleTypeface.Value:BodyTypeface.Value,TypefaceStyle.Normal);if(title&&size>=24){t.LetterSpacing=-0.025f;t.SetTypeface(Typeface.Create("sans-serif",TypefaceStyle.Bold),TypefaceStyle.Bold);}return t;
        }
        internal static void Style(Button b,bool primary=false)
        {
            var c=b.Context;b.SetAllCaps(false);b.TextSize=16;b.SetTextColor(White);b.SetTypeface(TitleTypeface.Value,TypefaceStyle.Normal);b.StateListAnimator=null;b.Elevation=0;
            var states=new StateListDrawable();
            states.AddState(new[]{-Android.Resource.Attribute.StateEnabled},Shape(c,Line,16));
            states.AddState(new[]{Android.Resource.Attribute.StatePressed},Shape(c,primary?Color.ParseColor("#C79048"):Selected,16));
            states.AddState(Array.Empty<int>(),Shape(c,primary?Primary:Surface,16));
            b.Background=new RippleDrawable(ColorStateList.ValueOf(Color.ParseColor("#28DCA251")),states,Shape(c,Color.White,16));b.SetPadding(Dp(c,14),Dp(c,10),Dp(c,14),Dp(c,10));b.SetMinHeight(Dp(c,52));
            b.SetTextColor(new ColorStateList(new[]{new[]{-Android.Resource.Attribute.StateEnabled},Array.Empty<int>()},new[]{Muted.ToArgb(),(primary?OnPrimary:White).ToArgb()}));
        }
        internal static Button Action(LinearLayout parent,string label,EventHandler click,bool primary=false)
        {
            var b=new Button(parent.Context){Text=label};Style(b,primary);b.Click+=(s,e)=>{Feedback(b);click(s,e);};
            parent.AddView(b,new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent,ViewGroup.LayoutParams.WrapContent){TopMargin=Dp(parent.Context,4)});return b;
        }
        internal static void Checkbox(CheckBox b)
        {
            b.SetTextColor(White);b.ButtonTintList=ColorStateList.ValueOf(Blue);
        }
        internal static LinearLayout Shell(Activity a,int selected,bool ru,Action<int> navigate,out LinearLayout body)
        {
            ApplyWindow(a);
            var root=new LinearLayout(a){Orientation=Orientation.Vertical};root.SetBackgroundColor(Bg);root.SetFitsSystemWindows(true);
            var header=new LinearLayout(a){Orientation=Orientation.Horizontal};header.SetGravity(GravityFlags.CenterVertical);header.SetPadding(Dp(a,18),Dp(a,4),Dp(a,8),Dp(a,4));header.SetBackgroundColor(Bg);
            if(a is not BavarianHomeActivity)
            {
                var back=new Button(a){Text="‹",ContentDescription=ru?"Назад":"Back"};Style(back);back.TextSize=24;back.Click+=(s,e)=>navigate(-1);
                header.AddView(back,new LinearLayout.LayoutParams(Dp(a,46),Dp(a,48)){RightMargin=Dp(a,8)});
            }
            var brand=Text(a,"BAVARIAN",12,true);brand.LetterSpacing=0.16f;brand.SetTextColor(Blue);header.AddView(brand,new LinearLayout.LayoutParams(0,-2,1));
            var settings=new LinearLayout(a){Orientation=Orientation.Horizontal};settings.SetGravity(GravityFlags.Center);settings.Background=TouchSurface(a,selected==4?Selected:Surface,12);
            settings.AddView(new NavIcon(a,4,selected==4?Blue:Muted),new LinearLayout.LayoutParams(Dp(a,25),Dp(a,25)));
            settings.ContentDescription=ru?"Настройки":"Settings";settings.Clickable=true;settings.Focusable=true;settings.Click+=(s,e)=>{Feedback(settings);navigate(4);};
            header.AddView(settings,new LinearLayout.LayoutParams(Dp(a,48),Dp(a,48)));root.AddView(header,new LinearLayout.LayoutParams(-1,-2));
            var scroll=new ScrollView(a){FillViewport=true};
            body=new LinearLayout(a){Orientation=Orientation.Vertical};int pad=Compact(a)?14:18;body.SetPadding(Dp(a,pad),Dp(a,pad),Dp(a,pad),Dp(a,12));
            scroll.AddView(body);root.AddView(scroll,new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent,0,1));
            var footer=new LinearLayout(a){Orientation=Orientation.Vertical,Visibility=ViewStates.Gone};footer.SetPadding(Dp(a,14),Dp(a,4),Dp(a,14),Dp(a,8));footer.SetBackgroundColor(Bg);root.AddView(footer,new LinearLayout.LayoutParams(-1,-2));
            var divider=new View(a);divider.SetBackgroundColor(Line);root.AddView(divider,new LinearLayout.LayoutParams(-1,Dp(a,1)));
            var nav=new LinearLayout(a){Orientation=Orientation.Horizontal};nav.SetBackgroundColor(Surface);
            string[] labels=ru?new[]{"Автомобиль","Диагностика","Данные","Сервис"}:new[]{"Vehicle","Diagnostics","Live Data","Service"};
            
            for(int i=0;i<labels.Length;i++)
            {
                int index=i;
                var cell=new LinearLayout(a){Orientation=Orientation.Vertical};cell.SetGravity(GravityFlags.Center);cell.SetPadding(0,Dp(a,5),0,Dp(a,5));
                var icon=new NavIcon(a,i,i==selected?Blue:Muted);cell.AddView(icon,new LinearLayout.LayoutParams(Dp(a,25),Dp(a,25)));
                var label=Text(a,labels[i],11,i==selected);label.SetTextColor(i==selected?Blue:Muted);label.Gravity=GravityFlags.Center;cell.AddView(label);
                cell.Background=TouchSurface(a,Surface,16);cell.ContentDescription=labels[i];cell.Clickable=true;cell.Focusable=true;cell.Click+=(s,e)=>{Feedback(cell);navigate(index);};
                nav.AddView(cell,new LinearLayout.LayoutParams(0,Dp(a,58),1));
            }
            root.AddView(nav,new LinearLayout.LayoutParams(-1,-2));a.SetContentView(root);return root;
        }
        internal static void PinControls(LinearLayout body,params Button[] buttons)
        {
            if(body.Parent is not ScrollView scroll||scroll.Parent is not LinearLayout root||root.GetChildAt(2) is not LinearLayout footer)return;
            footer.Visibility=ViewStates.Visible;bool landscape=body.Resources.Configuration.Orientation==Android.Content.Res.Orientation.Landscape;footer.Orientation=landscape?Orientation.Horizontal:Orientation.Vertical;
            foreach(var b in buttons){if(b?.Parent is not LinearLayout old)continue;old.RemoveView(b);footer.AddView(b,landscape?new LinearLayout.LayoutParams(0,-2,1){RightMargin=Dp(body.Context,4)}:new LinearLayout.LayoutParams(-1,-2){TopMargin=Dp(body.Context,4)});}
        }
        internal static void HeaderAction(LinearLayout body,Button button,string description)
        {
            if(body.Parent is not ScrollView scroll||scroll.Parent is not LinearLayout root||root.GetChildAt(0) is not LinearLayout header||button.Parent is not LinearLayout old)return;
            old.RemoveView(button);button.Text="⋯";button.ContentDescription=description;button.TextSize=24;button.SetPadding(0,0,0,0);button.SetMinHeight(Dp(body.Context,48));button.SetMinimumWidth(0);header.AddView(button,1,new LinearLayout.LayoutParams(Dp(body.Context,48),Dp(body.Context,48)));
        }
        // Read-only menus use a bottom sheet. Write confirmations remain separate dialogs.
        internal static void Sheet(Context context,string title,string[] labels,Action<int> action,bool ru)
        {
            var dialog=new Android.App.Dialog(context);dialog.RequestWindowFeature((int)WindowFeatures.NoTitle);
            var panel=new LinearLayout(context){Orientation=Orientation.Vertical};panel.SetPadding(Dp(context,18),Dp(context,12),Dp(context,18),Dp(context,16));panel.Background=Shape(context,Surface,24);
            var handle=new View(context);handle.Background=Shape(context,Muted,3);
            panel.AddView(handle,new LinearLayout.LayoutParams(Dp(context,34),Dp(context,4)){Gravity=GravityFlags.CenterHorizontal,BottomMargin=Dp(context,12)});
            panel.AddView(Text(context,title,24,true),new LinearLayout.LayoutParams(-1,-2){BottomMargin=Dp(context,10)});
            var scroll=new ScrollView(context);var list=new LinearLayout(context){Orientation=Orientation.Vertical};scroll.AddView(list);
            int max=Dp(context,Math.Max(100,(int)(context.Resources.DisplayMetrics.HeightPixels/context.Resources.DisplayMetrics.Density*0.55)));
            panel.AddView(scroll,new LinearLayout.LayoutParams(-1,Math.Min(max,Dp(context,labels.Length*56+4))));
            for(int i=0;i<labels.Length;i++){int index=i;Action(list,labels[i],(s,e)=>{dialog.Dismiss();action(index);});}
            Action(panel,ru?"Закрыть":"Cancel",(s,e)=>dialog.Dismiss());
            dialog.SetContentView(panel);dialog.Show();var window=dialog.Window;
            if(window!=null){window.SetBackgroundDrawable(new ColorDrawable(Color.Transparent));window.SetGravity(GravityFlags.Bottom);window.SetLayout(-1,-2);window.AddFlags(WindowManagerFlags.DimBehind);}
        }
        internal static View Symbol(Context c,int kind,Color color)=>new NavIcon(c,kind,color);
        private sealed class NavIcon:View
        {
            private readonly int _kind;private readonly Paint _p=new Paint(PaintFlags.AntiAlias);
            public NavIcon(Context c,int kind,Color color):base(c){_kind=kind;_p.Color=color;}
            protected override void OnDraw(Canvas canvas)
            {
                base.OnDraw(canvas);canvas.Save();canvas.Scale(Width/24f,Height/24f);_p.SetStyle(Paint.Style.Stroke);_p.StrokeWidth=1.8f;_p.StrokeCap=Paint.Cap.Round;_p.StrokeJoin=Paint.Join.Round;
                void L(float x,float y,float a,float b)=>canvas.DrawLine(x,y,a,b,_p);
                if(_kind==0){canvas.DrawRoundRect(3,10,21,18,3,3,_p);L(5,10,8,5);L(8,5,16,5);L(16,5,19,10);L(6,18,6,20);L(18,18,18,20);L(6,13,9,13);L(15,13,18,13);}
                else if(_kind==1){canvas.DrawRoundRect(5,3,19,21,2,2,_p);L(9,8,15,8);L(9,12,15,12);L(9,16,13,16);}
                else if(_kind==2){canvas.DrawArc(new RectF(3,4,21,22),180,180,false,_p);L(12,13,17,8);canvas.DrawCircle(12,13,1,_p);L(5,17,19,17);}
                else if(_kind==3){L(5,19,15,9);canvas.DrawCircle(5,19,2,_p);L(15,9,13,5);L(13,5,16,2);L(16,2,17,7);L(17,7,22,8);L(22,8,19,11);L(19,11,15,9);}
                else if(_kind==5){canvas.DrawRoundRect(3,6,20,18,3,3,_p);L(20,10,22,10);L(22,10,22,14);L(20,14,22,14);L(8,12,15,12);L(11.5f,8.5f,11.5f,15.5f);}
                else if(_kind==7){canvas.DrawCircle(12,12,9,_p);L(12,6,12,13);canvas.DrawCircle(12,17,0.65f,_p);}
                else if(_kind==8){_p.StrokeWidth=1.1f;L(1,16,1.5f,13);L(1.5f,13,6.5f,12);L(6.5f,12,10,8.5f);L(10,8.5f,15.2f,8.5f);L(15.2f,8.5f,18.3f,12);L(18.3f,12,22.5f,13);L(22.5f,13,23,16);L(23,16,20,16);canvas.DrawCircle(18,16,2,_p);L(16,16,8,16);canvas.DrawCircle(6,16,2,_p);L(4,16,1,16);L(8,12,16.8f,12);L(12.4f,9,12.4f,15.2f);L(16,12,15.6f,10.4f);L(2,14,3.8f,14);L(20.3f,14,22,14);}
                else if(_kind==6){canvas.DrawRoundRect(4,5,20,21,3,3,_p);L(8,3,8,7);L(16,3,16,7);L(4,10,20,10);L(8,15,11,18);L(11,18,16,13);}
                else{canvas.DrawCircle(12,12,7,_p);canvas.DrawCircle(12,12,3,_p);for(int i=0;i<8;i++){double t=i*Math.PI/4;L(12+(float)Math.Cos(t)*7,12+(float)Math.Sin(t)*7,12+(float)Math.Cos(t)*10,12+(float)Math.Sin(t)*10);}}
                canvas.Restore();
            }
        }
        internal static void NavigateHome(Activity a,int tab)
        {
            if(tab<0){a.Finish();return;}
            var intent=new Intent(a,typeof(BavarianHomeActivity));intent.PutExtra("bavarian_tab",tab);
            intent.AddFlags(ActivityFlags.ClearTop|ActivityFlags.SingleTop);a.StartActivity(intent);a.Finish();
        }
    }
}
#endif
