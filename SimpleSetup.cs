using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Collections.Generic;

partial class Setup {
    enum Step { Home, Choose, Link, Review, Wait, Confirm, Ready, InvalidFile }
    Step step;
    readonly ProgressBar meter=new ProgressBar();
    readonly Button decline=new Button();
    System.Threading.Tasks.TaskCompletionSource<bool> decision;
    async System.Threading.Tasks.Task<bool> ConfirmEsat(){
        decision=new System.Threading.Tasks.TaskCompletionSource<bool>();
        Go(Step.Confirm);
        decline.Focus();
        try{return await decision.Task;}
        finally{decision=null;Go(Step.Wait);}
    }
    // The whole setup in four tasks. Some of them run at the same time.
    readonly TaskList tasks=new TaskList("","","","");
    readonly System.Diagnostics.Stopwatch starting=new System.Diagnostics.Stopwatch(),placing=new System.Diagnostics.Stopwatch();
    Preparation tracked;
    bool installing,appReady,appInstalled;
    int appLoaded;
    double overall;
    string AppLabel {get{return esat?"eSAT":"App";}}
    void BeginTracking(){
        tracked=null;appReady=appInstalled=false;appLoaded=0;overall=0;
        starting.Reset();placing.Reset();installing=true;
        if(simple){caption.Text=AppLabel+" wird eingerichtet";Arrange();}
        Track();
    }
    // Neither the start nor the installation can tell how far it is. Approach the end slowly.
    static double Creep(System.Diagnostics.Stopwatch clock,double usual){
        return .95*(1-Math.Exp(-clock.Elapsed.TotalSeconds/usual));
    }
    void Track(){
        if(!installing || (step!=Step.Wait && step!=Step.Confirm))return;
        // Do not let the user confirm an app that can no longer be installed. Report the problem now.
        if(step==Step.Confirm && decision!=null && tracked!=null && tracked.Downloaded.IsFaulted){decision.TrySetException(tracked.Downloaded.Exception.InnerException);return;}
        bool loaded=tracked!=null && (!tracked.Fresh || tracked.Downloaded.Status==System.Threading.Tasks.TaskStatus.RanToCompletion);
        bool started=tracked!=null && tracked.Started.Status==System.Threading.Tasks.TaskStatus.RanToCompletion;
        bool boots=tracked!=null && !started && (loaded || tracked.Overlapping);
        if(boots)starting.Start();
        bool web=source.Text.StartsWith("https://",StringComparison.OrdinalIgnoreCase);
        Func<bool,bool,TaskList.Mark> mark=(done,runs)=>done?TaskList.Mark.Done:runs?TaskList.Mark.Running:TaskList.Mark.Open;
        tasks.Set(0,AppLabel+(web?" herunterladen":" prüfen"),mark(appReady,true));
        tasks.Set(1,"Android herunterladen (damit läuft die App)",mark(loaded,tracked!=null));
        tasks.Set(2,"Android starten",mark(started,boots));
        tasks.Set(3,AppLabel+" installieren",mark(appInstalled,placing.IsRunning));
        double now=10*(appReady?1:appLoaded/100d)+65*(loaded?1:tracked==null?0:tracked.Loaded/100d)
            +15*(started?1:Creep(starting,30))+10*(appInstalled?1:Creep(placing,5));
        overall=Math.Max(overall,now);
        meter.Style=ProgressBarStyle.Continuous;meter.Value=(int)Math.Min(100,overall);
    }
    void Measure(int percent){
        if(installing)return; // the bar shows the whole setup
        meter.Style=percent<0?ProgressBarStyle.Marquee:ProgressBarStyle.Continuous;
        if(percent>=0)meter.Value=percent;
    }
    bool simple=true,esat,hasEsat;
    readonly Button manusa=new EsatButton(),contact=new Button();
    readonly LaunchSteps steps=new LaunchSteps();
    readonly PictureBox brand=new PictureBox{SizeMode=PictureBoxSizeMode.Zoom};
    readonly Label wordmark=new Label{Text=Bootstrap.Product,TextAlign=ContentAlignment.MiddleLeft};
    readonly Panel divider=new Panel{BackColor=Color.FromArgb(224,235,234)};
    readonly Panel guide=new Panel();
    readonly Button back=new Button(),ownFile=new Button(),fileChoice=new Button(),linkChoice=new Button(),
        paste=new Button(),next=new Button(),more=new Button(),another=new Button(),normal=new Button();
    readonly Label caption=new Label(),prompt=new Label(),notice=new Label(),chosen=new Label();
    readonly TextBox address=new TextBox();
    readonly List<Button> saved=new List<Button>();
    Panel addressBox;
    readonly Color pale=Color.FromArgb(230,244,241);

    Bitmap Symbol(string name,Color color,int size){
        var bmp=new Bitmap(Px(size),Px(size));
        using(var g=Graphics.FromImage(bmp))
        using(var p=new Pen(color,1.9f)){
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.ScaleTransform(bmp.Width/32f,bmp.Height/32f);
            p.LineJoin=LineJoin.Round;p.StartCap=p.EndCap=LineCap.Round;
            if(name=="folder"){
                g.DrawLines(p,new[]{new Point(3,25),new Point(3,7),new Point(12,7),new Point(15,10),new Point(27,10),new Point(27,14)});
                g.DrawPolygon(p,new[]{new Point(3,25),new Point(7,14),new Point(30,14),new Point(26,25)});
            }else if(name=="link"){
                g.TranslateTransform(16,16);g.RotateTransform(-45);
                g.DrawArc(p,-15,-5,10,10,90,180);g.DrawArc(p,5,-5,10,10,270,180);
                foreach(int i in new[]{-1,1}){
                    g.DrawLine(p,i*10,-5,i*4,-5);g.DrawLine(p,i*10,5,i*4,5);
                    g.DrawArc(p,i*4-5,-5,10,10,i==1?90:270,125);
                }
                g.DrawLine(p,-6,0,6,0);
            }else if(name=="back"){
                g.DrawLines(p,new[]{new Point(14,7),new Point(5,16),new Point(14,25)});g.DrawLine(p,6,16,27,16);

            }else if(name=="plus"){
                g.DrawLine(p,5,16,27,16);g.DrawLine(p,16,5,16,27);
            }else if(name=="tools"){
                for(int i=0;i<3;i++){
                    int y=7+9*i,x=i==1?20:11;
                    g.DrawLine(p,4,y,x-3,y);g.DrawLine(p,x+3,y,28,y);g.DrawEllipse(p,x-3,y-3,6,6);
                }
            }
        }
        return bmp;
    }
    void GuideButton(Button b,string text,string icon,bool primary=false,bool tile=false){
        AddButton(b,text,primary);
        guide.Controls.Add(b);
        b.Font=new Font("Segoe UI Semibold",tile?14:primary?13:11);
        b.UseMnemonic=false;
        if(!primary && !tile)b.BackColor=Color.White;
        if(icon!=null){
            b.Image=Symbol(icon,b.ForeColor,tile?46:24);
            b.TextImageRelation=tile?TextImageRelation.ImageAboveText:TextImageRelation.ImageBeforeText;
            b.Text=" "+text;
        }
        b.AccessibleName=text;
    }
    void BuildGuide(){
        page.Controls.Add(guide);
        guide.ForeColor=navy;
        guide.Controls.Add(meter);
        brand.Image=Icon.ToBitmap();
        wordmark.Font=new Font("Segoe UI",12,FontStyle.Bold);
        tasks.Tick+=Track;
        guide.Controls.AddRange(new Control[]{tasks,steps,brand,wordmark,divider});
        GuideButton(decline,"Abbrechen",null);
        decline.BackColor=pale;
        decline.Click+=(s,e)=>decision.TrySetResult(false);
        foreach(var c in new[]{caption,prompt,notice,chosen}){
            c.TextAlign=ContentAlignment.MiddleCenter;c.UseMnemonic=false;guide.Controls.Add(c);
        }
        caption.Font=new Font("Segoe UI",19,FontStyle.Bold);
        prompt.Font=new Font("Segoe UI",12);prompt.ForeColor=muted;
        notice.Font=bold;notice.ForeColor=Color.FromArgb(159,52,29);
        chosen.BackColor=pale;chosen.Font=bold;chosen.AutoEllipsis=true;
        GuideButton(back,"Zurück","back");
        GuideButton(ownFile,"Eigene Datei oder Link verwenden",null);
        ownFile.BackColor=pale;
        ownFile.Click+=(s,e)=>{source.Clear();address.Clear();Go(Step.Choose);};
        GuideButton(fileChoice,"Datei wählen","folder",false,true);
        GuideButton(linkChoice,"Link eingeben","link",false,true);
        addressBox=Input(address,"","Link vom Hersteller");
        guide.Controls.Add(addressBox);
        GuideButton(paste,"Link einfügen",null);
        paste.BackColor=pale;
        GuideButton(next,"Weiter",null,true);
        GuideButton(manusa,Manusa.Title+" einrichten",null,true);
        GuideButton(another,"Andere App installieren","plus");
        another.BackColor=pale;
        GuideButton(contact,"Manusa kontaktieren",null);
        contact.Click+=(s,e)=>{
            try{System.Diagnostics.Process.Start(Manusa.Contact);}
            catch(Exception){Tell(Errors.ManusaContact.Text);}
        };
        manusa.Click+=(s,e)=>ChooseApp(true);
        GuideButton(more,"Einstellungen","tools");
        AddButton(normal,"Zurück zur einfachen Ansicht");
        normal.Visible=false;
        normal.Click+=(s,e)=>SwitchMode(true);
        more.Click+=(s,e)=>SwitchMode(false);
        back.Click+=(s,e)=>{
            if(step==Step.Review && PresetDownload)Go(Step.Home);
            else if(step==Step.Review && source.Text.StartsWith("https://",StringComparison.OrdinalIgnoreCase)){
                address.Text=source.Text;Go(Step.Link);
            }
            else if(step==Step.Choose)Go(Step.Home);
            else Go(Step.Choose);
        };
        fileChoice.Click+=(s,e)=>PickFile();
        linkChoice.Click+=(s,e)=>{Go(Step.Link);address.Focus();};
        another.Click+=(s,e)=>ChooseApp(false);
        paste.Click+=(s,e)=>{
            try{
                if(!Clipboard.ContainsText()){Tell(Errors.Clipboard.Text);return;}
                address.Text=Clipboard.GetText().Trim();
                CheckLink();
            }catch(System.Runtime.InteropServices.ExternalException){Tell(Errors.Clipboard.Text);}
        };
        address.TextChanged+=(s,e)=>Tell("");
        next.Click+=async(s,e)=>{
            if(step==Step.Confirm)decision.TrySetResult(true);
            else if(step==Step.Link)CheckLink();
            else if(step==Step.InvalidFile)PickFile();
            else if(step==Step.Review){
                Go(Step.Wait);
                await Install();
                if(invalidFile && !source.Text.StartsWith("https://",StringComparison.OrdinalIgnoreCase))Go(Step.InvalidFile);
                else{
                    Go(package==null?Step.Review:Step.Ready);
                    if(package==null)Tell(status.Text);
                }
            }else if(step==Step.Wait && launching!=null)Close();
            else if(step==Step.Wait && cancellation!=null)CancelTransfer();
            else if(step==Step.Ready){Finish();if(launching==null && Visible)Tell(status.Text);}
        };
        try{
            foreach(var p in UpdateProfile.Profiles()){
                if(String.IsNullOrWhiteSpace(p.Title))continue;
                var profile=p;
                var button=p.Package==Manusa.Package?(Button)new EsatButton():new Button();
                GuideButton(button,"App öffnen",null,true);
                button.Click+=(s,e)=>{
                    if(AppWindow.FocusExisting(profile.Title)){Close();return;}
                    OpenWindow(profile.Target,profile.Package,profile.Title,null);
                };
                if(p.Package==Manusa.Package){hasEsat=true;saved.Insert(0,button);}
                else saved.Add(button);
                button.Tag=p.Package==Manusa.Package?Manusa.Title:p.Title;
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
        foreach(var b in saved){
            b.Text=b.Tag+" öffnen";
            b.AccessibleName=b.Text;
        }
        Go(Step.Home);
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool FlashWindow(IntPtr window,bool invert);
    bool PresetDownload {get{return esat && source.Text==Manusa.Latest;}}
    void ChooseApp(bool preset){
        esat=preset;
        source.Clear();address.Clear();draft=null;
        title.Text=preset?Manusa.Title:Bootstrap.Product;
        title.Modified=false;
        var path=preset?(prepared??Manusa.PreparedFile(Path.GetDirectoryName(typeof(Setup).Assembly.Location))):null;
        if(preset){source.Text=path??Manusa.Latest;Go(Step.Review);}
        else Go(Step.Choose);
    }
    void PickFile(){
        using(var f=new OpenFileDialog{Title="Wähle die Datei vom Hersteller",Filter="App-Datei (*.apk)|*.apk"})
            if(f.ShowDialog()==DialogResult.OK){
                source.Text=f.FileName;
                if(simple)Go(Step.Review);
            }
    }
    void CheckLink(){
        Uri uri;
        if(!Uri.TryCreate(address.Text.Trim(),UriKind.Absolute,out uri) || uri.Scheme!="https" || uri.UserInfo!=""){
            Tell(Errors.Link.Text);address.Focus();return;
        }
        if(Manusa.StoreLink(uri)){Tell(Errors.PlayStore.Text);return;}
        source.Text=uri.AbsoluteUri;
        Go(Step.Review);
    }
    void Tell(string text){
        notice.Text=text;Arrange();
    }
    void SwitchMode(bool easy){
        simple=easy;
        foreach(Control c in page.Controls)c.Visible=!easy;
        guide.Visible=easy;
        if(easy){
            if(package!=null)Go(Step.Ready);
            else if(source.Text.Trim().Length!=0)Go(Step.Review);
            else Go(esat?Step.Choose:Step.Home);
        }else{
            install.Visible=package==null;finish.Visible=package!=null;cancelDownload.Visible=false;
            Arrange();source.Focus();
        }
    }
    void Go(Step value){
        step=value;notice.Text="";
        // Someone who turned to other work should notice that an answer is needed or all is done.
        if((value==Step.Confirm || value==Step.Ready) && IsHandleCreated && ActiveForm==null)FlashWindow(Handle,true);
        if(value==Step.Home){
            esat=false;
            source.Clear();address.Clear();draft=null;
            title.Text=Bootstrap.Product;title.Modified=false;
            caption.Text=saved.Count==0?"App einrichten":"Deine Apps";
            prompt.Text="";
        }else if(value==Step.Choose){
            caption.Text=esat?Manusa.Title:"Wo ist die App?";
            prompt.Text=esat?"Wähle die Datei oder den Link von Manusa.\nFür die Tür brauchst du eine Profi-Lizenz.":"Wähle die Datei oder den Link vom Hersteller.";
        }else if(value==Step.Link){
            caption.Text=esat?"Link zu eSAT":"Link zur App";
            prompt.Text="Füge hier den Link vom Hersteller ein.";
            next.Text="Weiter";
        }else if(value==Step.Review){
            if(PresetDownload){
                caption.Text=Manusa.Title;
                prompt.Text="Die App kommt von APKPure, einem Drittanbieter. Für die Tür brauchst du eine Profi-Lizenz von Manusa.";
                next.Text="Von APKPure herunterladen";
            }else{
                caption.Text=esat?"eSAT einrichten?":"App einrichten?";
                prompt.Text=esat?"Verwende nur Dateien direkt von Manusa.":"Mach nur weiter, wenn du dem Absender vertraust.";
                Uri u;
                string file=source.Text.Trim().Trim('"');
                if(Uri.TryCreate(file,UriKind.Absolute,out u) && u.Scheme=="https")chosen.Text=u.IdnHost;
                else chosen.Text=File.Exists(file)?Path.GetFileName(file):"Bitte wähle eine Datei aus.";
                next.Text=esat?"eSAT einrichten":"App einrichten";
            }
        }else if(value==Step.InvalidFile){
            caption.Text=Errors.InvalidApk.Label;
            prompt.Text=Errors.InvalidApk.Summary+"\n"+Errors.InvalidApk.Action;
            next.Text="Andere Datei wählen";
        }else if(value==Step.Confirm){
            caption.Text="eSAT jetzt installieren?";
            prompt.Text="Die heruntergeladene App ist die getestete Version 1.9.7.\nRobo-Lite bereitet inzwischen alles andere vor.";
            next.Text="Installieren";
        }else if(value==Step.Wait){
            caption.Text=installing?AppLabel+" wird eingerichtet":"Bitte warten";prompt.Text="Einen Moment …";next.Text="Abbrechen";
            chosen.Text="Das ist nur beim ersten Mal nötig. Du kannst inzwischen etwas anderes machen. Lass den PC an und mit dem Internet verbunden.";
        }else{
            caption.Text="Die App ist bereit!";
            prompt.Text="Tippe auf „App öffnen“. Für später legen wir ein Symbol auf dem Desktop an.";
            chosen.Text=title.Text;next.Text="App öffnen";
        }
        next.AccessibleName=next.Text;
        Arrange();
        if(Visible)((ScrollableControl)page.Parent).ScrollControlIntoView(caption);
    }
    int LayoutGuide(int width){
        int x=width<420?14:26,w=width-2*x,y=12;
        bool choose=step==Step.Choose,home=step==Step.Home,link=step==Step.Link,waiting=step==Step.Wait;
        bool stack=w<415;
        guide.Width=Px(width);
        bool confirm=step==Step.Confirm;
        bool opening=waiting && launching!=null && !launching.Closing;
        brand.Visible=wordmark.Visible=divider.Visible=home;
        if(home){
            Box(brand,x,y+7,30,30);
            Box(wordmark,x+40,y,Math.Max(88,w-193),44);
            Box(more,x+w-151,y,151,44);
            Box(divider,x,y+56,w,1);
            y+=78;
        }
        caption.TextAlign=home?ContentAlignment.MiddleLeft:ContentAlignment.MiddleCenter;
        prompt.Visible=!home;
        bool canBack=!waiting && !confirm && step!=Step.Ready && !home;
        back.Visible=canBack;
        if(canBack){Box(back,x,y,112,46);y+=54;}
        int h=Lines(caption,w,44);Box(caption,x,y,w,h);y+=h+4;
        if(!home){h=Lines(prompt,w,30);Box(prompt,x,y,w,h);y+=h+22;}
        else y+=10;
        steps.Visible=opening;
        if(opening){Box(steps,x,y,w,48);y+=68;}
        // Every page that waits for something shows a moving bar.
        bool listed=installing && (waiting || (confirm && android!=null));
        meter.Visible=waiting || listed;
        if(meter.Visible){Box(meter,x,y,w,12);y+=listed?24:36;}
        tasks.Visible=listed;
        if(listed){
            // Centred as a block, with all marks in one column.
            int tw=Math.Min(w,400);
            Box(tasks,x+(w-tw)/2,y,tw,4*34);y+=4*34+14;
        }
        manusa.Visible=home && !hasEsat;
        if(home && !hasEsat){Box(manusa,x,y,w,104);y+=120;}
        fileChoice.Visible=linkChoice.Visible=choose;
        if(choose){
            int bw=stack?w:(w-14)/2,bh=stack?104:138;
            Box(fileChoice,x,y,bw,bh);
            Box(linkChoice,stack?x:x+bw+14,stack?y+bh+12:y,bw,bh);
            y+=stack?2*bh+12:bh;
        }
        contact.Visible=choose && esat;
        if(choose && esat){Box(contact,x,y+5,w,44);y+=49;}
        addressBox.Visible=paste.Visible=link;
        if(link){
            Box(addressBox,x,y,w,52);y+=62;Box(paste,x,y,w,50);y+=60;
        }
        bool download=step==Step.Review && PresetDownload;
        bool showFile=(step==Step.Review && !download) || step==Step.Ready;
        chosen.Visible=showFile;
        if(showFile){Box(chosen,x,y,w,56);y+=72;}
        else if(waiting && launching==null){
            chosen.Visible=true;
            h=Lines(chosen,w-24,44)+16;Box(chosen,x,y,w,h);y+=h+16;
        }
        foreach(var b in saved){
            b.Visible=home;
            if(home){int bh=b is EsatButton?104:66;Box(b,x,y,w,bh);y+=16+bh;}
        }
        another.Visible=home;
        if(home){Box(another,x,y,w,56);y+=56;}
        notice.Visible=notice.Text.Length>0;
        if(notice.Text.Length>0){h=Lines(notice,w,26);Box(notice,x,y+6,w,h);y+=h+16;}
        if(waiting && launching!=null){
            next.Text=launching.Closing?"Ausblenden":"Start abbrechen";
            next.AccessibleName=next.Text;
            next.BackColor=pale;next.ForeColor=teal;
        }
        bool action=confirm || link || step==Step.InvalidFile || step==Step.Review || step==Step.Ready || (waiting && (launching!=null || cancellation!=null));
        next.Visible=action;
        if(action){Box(next,x,y,w,62);y+=62;}
        ownFile.Visible=download;
        if(download){Box(ownFile,x,y+10,w,52);y+=62;}
        decline.Visible=confirm;
        if(confirm){Box(decline,x,y+10,w,52);y+=62;}
        more.Visible=!waiting && !confirm;
        if(!waiting && !confirm && !home){Box(more,(width-186)/2,y+14,186,48);y+=62;}
        guide.Height=Px(y+16);
        return y+16;
    }
}
