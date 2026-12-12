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
        internal static Color Bg=>C("#101114","#F5F7FA");
        internal static Color Surface=>C("#1D1F24","#FFFFFF");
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
            // Haptics removed from the normal UI; no forced vibrator fallback.
        }
        internal static int Dp(Context c,int n)=>(int)(n*c.Resources.DisplayMetrics.Density+0.5f);
        internal static GradientDrawable Shape(Context c,Color color,int radius=10)
        {
            var s=new GradientDrawable();s.SetColor(color);s.SetCornerRadius(Dp(c,radius));return s;
        }
        internal static bool Animations(Context c)=>c.GetSharedPreferences("bavarian_home",FileCreationMode.Private).GetBoolean("animations",false)&&(!OperatingSystem.IsAndroidVersionAtLeast(26)||Android.Animation.ValueAnimator.AreAnimatorsEnabled());
        internal static Drawable TouchSurface(Context c,Color color,int radius=14)
        {
            return new RippleDrawable(ColorStateList.ValueOf(Color.ParseColor("#30DCA251")),Shape(c,color,radius),Shape(c,Color.White,radius));
        }
        internal static void Enter(View view)
        {
            if(!Animations(view.Context))return;
            view.Animate().Cancel();view.Alpha=0.80f;view.TranslationY=Dp(view.Context,5);
            view.Animate().Alpha(1f).TranslationY(0f).SetDuration(150).Start();
        }
        private static readonly Lazy<Typeface> BodyTypeface=new Lazy<Typeface>(()=>Typeface.Create("sans-serif",TypefaceStyle.Normal));
        private static readonly Lazy<Typeface> TitleTypeface=new Lazy<Typeface>(()=>Typeface.Create("sans-serif-medium",TypefaceStyle.Normal));
        internal static TextView Text(Context c,string text,int size,bool title=false)
        {
            var t=new TextView(c){Text=text,TextSize=size};t.SetTextColor(title?White:Muted);
            t.SetTypeface(title?TitleTypeface.Value:BodyTypeface.Value,TypefaceStyle.Normal);return t;
        }
        internal static void Style(Button b,bool primary=false)
        {
            var c=b.Context;b.SetAllCaps(false);b.TextSize=15;b.SetTextColor(White);
            var states=new StateListDrawable();
            states.AddState(new[]{-Android.Resource.Attribute.StateEnabled},Shape(c,Line,10));
            states.AddState(new[]{Android.Resource.Attribute.StatePressed},Shape(c,primary?Color.ParseColor("#C79048"):Selected,10));
            states.AddState(Array.Empty<int>(),Shape(c,primary?Primary:Surface,10));
            b.Background=new RippleDrawable(ColorStateList.ValueOf(Color.ParseColor("#28DCA251")),states,Shape(c,Color.White,10));b.SetPadding(Dp(c,14),Dp(c,10),Dp(c,14),Dp(c,10));b.SetMinHeight(Dp(c,48));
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
            var header=new LinearLayout(a){Orientation=Orientation.Horizontal};header.SetGravity(GravityFlags.CenterVertical);header.SetPadding(Dp(a,18),Dp(a,4),Dp(a,8),Dp(a,4));header.SetBackgroundColor(Surface);
            var brand=Text(a,"BAVARIAN DIAGNOSTICS",13,true);brand.SetTextColor(Blue);header.AddView(brand,new LinearLayout.LayoutParams(0,-2,1));
            var settings=new LinearLayout(a){Orientation=Orientation.Horizontal};settings.SetGravity(GravityFlags.Center);settings.Background=TouchSurface(a,selected==4?Selected:Surface,12);
            settings.AddView(new NavIcon(a,4,selected==4?Blue:Muted),new LinearLayout.LayoutParams(Dp(a,25),Dp(a,25)));
            settings.ContentDescription=ru?"Настройки":"Settings";settings.Clickable=true;settings.Focusable=true;settings.Click+=(s,e)=>{Feedback(settings);navigate(4);};
            header.AddView(settings,new LinearLayout.LayoutParams(Dp(a,48),Dp(a,48)));root.AddView(header,new LinearLayout.LayoutParams(-1,-2));
            var scroll=new ScrollView(a){FillViewport=true};
            body=new LinearLayout(a){Orientation=Orientation.Vertical};int pad=Compact(a)?8:12;body.SetPadding(Dp(a,pad),Dp(a,pad),Dp(a,pad),Dp(a,12));
            scroll.AddView(body);root.AddView(scroll,new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent,0,1));
            var divider=new View(a);divider.SetBackgroundColor(Line);root.AddView(divider,new LinearLayout.LayoutParams(-1,Dp(a,1)));
            var nav=new LinearLayout(a){Orientation=Orientation.Horizontal};nav.SetBackgroundColor(Surface);
            string[] labels=ru?new[]{"Автомобиль","Диагностика","Данные","Сервис"}:new[]{"Vehicle","Diagnostics","Live Data","Service"};
            
            for(int i=0;i<labels.Length;i++)
            {
                int index=i;
                var cell=new LinearLayout(a){Orientation=Orientation.Vertical};cell.SetGravity(GravityFlags.Center);cell.SetPadding(0,Dp(a,5),0,Dp(a,5));
                var icon=new NavIcon(a,i,i==selected?Blue:Muted);cell.AddView(icon,new LinearLayout.LayoutParams(Dp(a,25),Dp(a,25)));
                var label=Text(a,labels[i],11,i==selected);label.SetTextColor(i==selected?Blue:Muted);label.Gravity=GravityFlags.Center;cell.AddView(label);
                cell.Background=new RippleDrawable(ColorStateList.ValueOf(Color.ParseColor("#30DCA251")),Shape(a,i==selected?Selected:Surface,0),null);cell.ContentDescription=labels[i];cell.Clickable=true;cell.Focusable=true;cell.Click+=(s,e)=>{Feedback(cell);navigate(index);};
                var indicator=new View(a);indicator.Background=Shape(a,i==selected?Blue:Surface,2);cell.AddView(indicator,new LinearLayout.LayoutParams(Dp(a,18),Dp(a,3)){TopMargin=Dp(a,3)});nav.AddView(cell,new LinearLayout.LayoutParams(0,Dp(a,58),1));
            }
            root.AddView(nav,new LinearLayout.LayoutParams(-1,-2));a.SetContentView(root);return root;
        }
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
                else{canvas.DrawCircle(12,12,7,_p);canvas.DrawCircle(12,12,3,_p);for(int i=0;i<8;i++){double t=i*Math.PI/4;L(12+(float)Math.Cos(t)*7,12+(float)Math.Sin(t)*7,12+(float)Math.Cos(t)*10,12+(float)Math.Sin(t)*10);}}
                canvas.Restore();
            }
        }
        internal static void NavigateHome(Activity a,int tab)
        {
            var intent=new Intent(a,typeof(BavarianHomeActivity));intent.PutExtra("bavarian_tab",tab);
            intent.AddFlags(ActivityFlags.ClearTop|ActivityFlags.SingleTop);a.StartActivity(intent);a.Finish();
        }
    }
}
#endif
