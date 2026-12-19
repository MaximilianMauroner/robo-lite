using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Collections.Generic;

partial class Setup {
    enum Step { Home, Choose, Link, Review, Wait, Ready, InvalidFile }
    Step step;
    bool simple=true,esat,hasEsat;
    readonly Button manusa=new Button(),contact=new Button();
    readonly Panel guide=new Panel();
    readonly Button back=new Button(),listen=new Button(),fileChoice=new Button(),linkChoice=new Button(),
        paste=new Button(),next=new Button(),more=new Button(),another=new Button(),normal=new Button();
    readonly Label caption=new Label(),prompt=new Label(),notice=new Label(),chosen=new Label();
    readonly TextBox address=new TextBox();
    readonly List<Button> saved=new List<Button>();
    Panel addressBox;
    dynamic speaker;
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
            }else if(name=="sound"){
                g.DrawPolygon(p,new[]{new Point(3,12),new Point(9,12),new Point(16,6),new Point(16,26),new Point(9,20),new Point(3,20)});
                g.DrawArc(p,10,9,13,14,-50,100);g.DrawArc(p,6,4,23,24,-47,94);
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
        foreach(var c in new[]{caption,prompt,notice,chosen}){
            c.TextAlign=ContentAlignment.MiddleCenter;c.UseMnemonic=false;guide.Controls.Add(c);
        }
        caption.Font=new Font("Segoe UI",19,FontStyle.Bold);
        prompt.Font=new Font("Segoe UI",12);prompt.ForeColor=muted;
        notice.Font=bold;notice.ForeColor=Color.FromArgb(159,52,29);
        chosen.BackColor=pale;chosen.Font=bold;chosen.AutoEllipsis=true;
        GuideButton(back,"Zurück","back");
        GuideButton(listen,"Vorlesen","sound");
        GuideButton(fileChoice,"Datei wählen","folder",false,true);
        GuideButton(linkChoice,"Link eingeben","link",false,true);
        addressBox=Input(address,"","Link vom Hersteller");
        guide.Controls.Add(addressBox);
        GuideButton(paste,"Link einfügen",null);
        paste.BackColor=pale;
        GuideButton(next,"Weiter",null,true);
        GuideButton(manusa,Manusa.Title,null,true);
        GuideButton(another,"Andere App installieren","plus");
        another.BackColor=pale;
        GuideButton(contact,"Manusa kontaktieren",null);
        contact.Click+=(s,e)=>{
            StopReading();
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
            if(step==Step.Review && source.Text.StartsWith("https://",StringComparison.OrdinalIgnoreCase)){
                address.Text=source.Text;Go(Step.Link);
            }
            else if(step==Step.Choose)Go(Step.Home);
            else Go(Step.Choose);
        };
        listen.Click+=(s,e)=>ReadStep();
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
            if(step==Step.Link)CheckLink();
            else if(step==Step.InvalidFile)PickFile();
            else if(step==Step.Review){
                Go(Step.Wait);
                await Install();
                if(invalidFile && !source.Text.StartsWith("https://",StringComparison.OrdinalIgnoreCase))Go(Step.InvalidFile);
                else{
                    Go(package==null?Step.Review:Step.Ready);
                    if(package==null)Tell(status.Text);
                }
            }else if(step==Step.Wait && cancellation!=null)CancelTransfer();
            else if(step==Step.Ready){Finish();if(Visible)Tell(status.Text);}
        };
        try{
            foreach(var p in UpdateProfile.Profiles()){
                if(String.IsNullOrWhiteSpace(p.Title))continue;
                var profile=p;
                var button=new Button();
                GuideButton(button,"App öffnen",null,true);
                button.Click+=(s,e)=>{
                    StopReading();
                    if(AppWindow.FocusExisting(profile.Title)){Close();return;}
                    OpenWindow(profile.Target,profile.Package,profile.Title,null);
                };
                saved.Add(button);
                if(p.Package==Manusa.Package)hasEsat=true;
                button.Tag=p.Package==Manusa.Package?Manusa.Title:p.Title;
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
        foreach(var b in saved){
            b.Text=b.Tag+" öffnen";
            b.AccessibleName=b.Text;
        }
        FormClosed+=(s,e)=>StopReading();
        Go(Step.Home);
    }
    void ChooseApp(bool preset){
        StopReading();
        esat=preset;
        source.Clear();address.Clear();draft=null;
        title.Text=preset?Manusa.Title:Bootstrap.Product;
        title.Modified=false;
        var path=preset?Manusa.PreparedFile(Path.GetDirectoryName(typeof(Setup).Assembly.Location)):null;
        if(path!=null){source.Text=path;Go(Step.Review);}
        else Go(Step.Choose);
    }
    void StopReading(){
        try{if(speaker!=null)speaker.Speak("",3);}catch(Exception){}
    }
    string Instructions(){
        if(notice.Text.Length>0)return notice.Text.Replace(" · ",". ");
        string text=caption.Text+". "+prompt.Text;
        if(step==Step.Home)return hasEsat?"Tippe auf Manusa e SAT öffnen.": "Für die Türsteuerung tippe auf Manusa e SAT. Für andere Apps tippe auf Andere App installieren.";
        if(step==Step.Choose && esat)return "Für die Tür brauchst du eine Profi-Lizenz von Manusa. Wähle die Datei oder den Link von Manusa. Wenn du beides nicht hast, tippe auf Manusa kontaktieren.";
        if(step==Step.Choose)return "Hast du eine Datei bekommen? Tippe auf den Ordner. Hast du einen Link bekommen? Tippe auf die Kette.";
        if(step==Step.Link)text+=" Kopiere den Link. Tippe dann auf Link einfügen.";
        if(step==Step.Review)text+=" Wenn du sicher bist, tippe auf App einrichten.";
        if(step==Step.Ready)text+=" Tippe auf App öffnen.";
        return text;
    }
    void SelectVoice(){
        if(speaker!=null)return;
        dynamic voice=Activator.CreateInstance(Type.GetTypeFromProgID("SAPI.SpVoice"));
        dynamic voices=voice.GetVoices();
        for(int i=0;i<voices.Count;i++){
            dynamic item=voices.Item(i);
            int language;
            if(Int32.TryParse(((string)item.GetAttribute("Language")).Split(';')[0],
                System.Globalization.NumberStyles.HexNumber,null,out language) && (language&1023)==7){
                voice.Voice=item;speaker=voice;return;
            }
        }
        throw new InvalidOperationException();
    }
    void ReadStep(){
        try{
            SelectVoice();
            speaker.Rate=-1;
            speaker.Speak(Instructions(),19); // asynchronous, replace previous speech, plain text
        }catch(Exception){MessageBox.Show(this,Errors.Voice.Text,"Vorlesen");}
    }
    void PickFile(){
        StopReading();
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
        StopReading();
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
        StopReading();
        step=value;notice.Text="";
        if(value==Step.Home){
            esat=false;
            source.Clear();address.Clear();draft=null;
            title.Text=Bootstrap.Product;title.Modified=false;
            caption.Text=saved.Count==0?"Welche App brauchst du?":"Deine Apps";
            prompt.Text=saved.Count==0?"Für die Türen von Manusa wähle eSAT.":"Tippe auf die App, die du öffnen möchtest.";
        }else if(value==Step.Choose){
            caption.Text=esat?Manusa.Title:"Wo ist die App?";
            prompt.Text=esat?"Wähle die Datei oder den Link von Manusa.\nFür die Tür brauchst du eine Profi-Lizenz.":"Wähle die Datei oder den Link vom Hersteller.";
        }else if(value==Step.Link){
            caption.Text=esat?"Link zu eSAT":"Link zur App";
            prompt.Text="Füge hier den Link vom Hersteller ein.";
            next.Text="Weiter";
        }else if(value==Step.Review){
            caption.Text=esat?"eSAT einrichten?":"App einrichten?";
            prompt.Text=esat?"Verwende nur Dateien direkt von Manusa.":"Mach nur weiter, wenn du dem Absender vertraust.";
            Uri u;
            string file=source.Text.Trim().Trim('"');
            if(Uri.TryCreate(file,UriKind.Absolute,out u) && u.Scheme=="https")chosen.Text=u.IdnHost;
            else chosen.Text=File.Exists(file)?Path.GetFileName(file):"Bitte wähle eine Datei aus.";
            next.Text=esat?"eSAT einrichten":"App einrichten";
        }else if(value==Step.InvalidFile){
            caption.Text=Errors.InvalidApk.Label;
            prompt.Text=Errors.InvalidApk.Summary+"\n"+Errors.InvalidApk.Action;
            next.Text="Andere Datei wählen";
        }else if(value==Step.Wait){
            caption.Text="Bitte warten";prompt.Text="Die App wird eingerichtet …";next.Text="Abbrechen";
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
        back.Visible=!waiting && step!=Step.Ready && !home;
        listen.Enabled=true;
        Box(back,x,y,112,46);Box(listen,x+w-130,y,130,46);y+=60;
        int h=Lines(caption,w,44);Box(caption,x,y,w,h);y+=h+4;
        h=Lines(prompt,w,30);Box(prompt,x,y,w,h);y+=h+22;
        manusa.Visible=home && !hasEsat;
        if(home && !hasEsat){Box(manusa,x,y,w,70);y+=82;}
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
        chosen.Visible=step==Step.Review || step==Step.Ready;
        if(step==Step.Review || step==Step.Ready){Box(chosen,x,y,w,56);y+=72;}
        foreach(var b in saved){
            b.Visible=home;
            if(home){Box(b,x,y,w,66);y+=10+66;}
        }
        another.Visible=home;
        if(home){Box(another,x,y,w,56);y+=56;}
        notice.Visible=notice.Text.Length>0;
        if(notice.Text.Length>0){h=Lines(notice,w,26);Box(notice,x,y+6,w,h);y+=h+16;}
        bool action=link || step==Step.InvalidFile || step==Step.Review || step==Step.Ready || (waiting && cancellation!=null);
        next.Visible=action;
        if(action){Box(next,x,y,w,62);y+=62;}
        more.Visible=!waiting;
        if(!waiting){Box(more,(width-186)/2,y+14,186,48);y+=62;}
        guide.Height=Px(y+16);
        return y+16;
    }
}
