using System;
using System.IO;
using System.Drawing;
using System.Windows.Forms;
using System.Threading;
using System.Threading.Tasks;
using System.Net;

sealed class UpdateDialog : AdaptiveForm {
    sealed class Picker : Button {
        readonly ContextMenuStrip menu=new ContextMenuStrip();
        readonly System.Collections.Generic.List<object> items=new System.Collections.Generic.List<object>();
        public event EventHandler SelectionChanged;
        int index=-1;
        public int Count {get{return items.Count;}}
        public object SelectedItem {get{return items[index];}}
        public int SelectedIndex {
            get{return index;}
            set{
                index=value;Text=SelectedItem.ToString()+"   ▾";
                if(SelectionChanged!=null)SelectionChanged(this,EventArgs.Empty);
            }
        }
        public void OfferPure(bool offer){menu.Items[3].Available=offer;}
        public void Append(object item){
            int i=Count;
            items.Add(item);
            menu.Items.Add(item.ToString(),null,(s,e)=>SelectedIndex=i);
        }
        public Picker(){
            FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;
            ForeColor=Color.FromArgb(0,104,97);BackColor=Color.FromArgb(228,243,241);
            TextAlign=ContentAlignment.MiddleLeft;AutoEllipsis=true;UseMnemonic=false;
            Cursor=Cursors.Hand;Click+=(s,e)=>menu.Show(this,0,Height);
        }
        protected override void Dispose(bool disposing){if(disposing)menu.Dispose();base.Dispose(disposing);}
    }
    readonly Picker profiles=new Picker(),kind=new Picker();
    readonly TextBox url=new TextBox(),asset=new TextBox();
    readonly Label version=new Label(),hint=new Label(),result=new Label();
    readonly CheckBox check=new CheckBox(),automatic=new CheckBox();
    readonly Button manual=new Button(),save=new Button();
    readonly Color muted=Color.FromArgb(74,96,116);
    CancellationTokenSource pending;
    bool applying;
    bool Pure {get{return kind.SelectedIndex==3;}}
    public UpdateProfile NewProfile;
    UpdateProfile Current {get{return (UpdateProfile)profiles.SelectedItem;}}
    readonly Label appLabel,sourceLabel;
    readonly Panel urlBox,assetBox;
    int LayoutUpdates(int width){
        int x=width<450?16:24,w=width-2*x,y=16;
        Box(appLabel,x,y,w,26);y+=32;
        Box(profiles,x,y,w,44);y+=50;
        int h=Lines(version,w,22);Box(version,x,y,w,h);y+=h+12;
        Box(sourceLabel,x,y,w,26);y+=32;
        bool stack=w<460;
        Box(kind,x,y,stack || Pure?w:184,44);
        urlBox.Visible=!Pure;
        if(!Pure){
            if(stack)y+=52;
            Box(urlBox,stack?x:x+194,y,stack?w:w-194,44);
        }
        y+=50;
        h=Lines(hint,w,22);Box(hint,x,y,w,h);y+=h+10;
        if(kind.SelectedIndex==1){Box(assetBox,x,y,w,44);y+=52;}
        foreach(var c in new[]{check,automatic}){
            if(c==automatic && Pure)continue;
            h=Lines(c,w-28,44);Box(c,x,y,w,h);y+=h;
        }
        h=Lines(result,w,26);Box(result,x,y,w,h);y+=h+14;
        bool existing=Current.Package!=null;
        if(existing){
            Box(manual,x,y,stack?w:w-176,46);
            if(stack)y+=54;
        }
        Box(save,existing && !stack?x+w-166:x,y,existing && !stack?166:w,46);
        return y+66;
    }
    public UpdateDialog(UpdateProfile draft){
        Text="App-Updates";Icon=Icon.ExtractAssociatedIcon(typeof(UpdateDialog).Assembly.Location);
        BackColor=Color.White;ForeColor=Color.FromArgb(18,43,64);
        Font=new Font("Segoe UI",10.5f);StartPosition=FormStartPosition.CenterParent;
        MinimizeBox=false;
        var bold=new Font("Segoe UI",11,FontStyle.Bold);
        appLabel=LabelFor("App",bold,ForeColor);
        page.Controls.Add(profiles);profiles.AccessibleName="App";
        version.ForeColor=muted;page.Controls.Add(version);
        sourceLabel=LabelFor("Update-Quelle",bold,ForeColor);
        page.Controls.Add(kind);kind.AccessibleName="Art der Quelle";
        kind.Append("Direkter APK-Link");kind.Append("GitHub Releases");kind.Append("JSON-Datei");kind.Append("APKPure für eSAT");
        urlBox=Input(url,"","HTTPS-Adresse");
        hint.ForeColor=muted;hint.Font=new Font("Segoe UI",10);
        page.Controls.Add(hint);
        assetBox=Input(asset,"","APK-Dateifilter");
        check.Text="Automatisch nach Updates suchen";
        automatic.Text="Nach dem Schließen automatisch installieren";
        page.Controls.Add(check);page.Controls.Add(automatic);
        result.ForeColor=muted;result.UseMnemonic=false;page.Controls.Add(result);
        result.TextChanged+=(s,e)=>Arrange();
        AddButton(manual,"Jetzt nach Updates suchen");
        AddButton(save,"Speichern",true);
        profiles.SelectionChanged+=(s,e)=>SelectApp();
        kind.SelectionChanged+=(s,e)=>{
            if(Pure){check.Checked=false;automatic.Checked=false;}
            Hints();
        };
        check.CheckedChanged+=(s,e)=>{automatic.Enabled=check.Checked;if(!check.Checked)automatic.Checked=false;};
        save.Click+=(s,e)=>{
            try{
                var p=Read();
                if(p.Package==null)NewProfile=p;
                else {
                    if(p.Pure && p.Check)Bootstrap.InstallLauncher(true);
                    p.Save();
                }
                DialogResult=DialogResult.OK;
            }catch(Exception ex){Error(ex);}
        };
        manual.Click+=async(s,e)=>await Search();
        FormClosing+=(s,e)=>{if(pending!=null){e.Cancel=true;if(!applying)pending.Cancel();}};
        profiles.Append(draft);
        foreach(var p in UpdateProfile.Profiles())profiles.Append(p);
        profiles.SelectedIndex=profiles.Count>1 && String.IsNullOrEmpty(draft.Url)?1:0;
        Adapt(580,555,680,LayoutUpdates);
    }
    void Hints(){
        assetBox.Visible=kind.SelectedIndex==1;
        automatic.Visible=!Pure;
        check.Text=Pure?"Beim Öffnen im Hintergrund suchen und laden":"Automatisch nach Updates suchen";
        manual.Text=Pure?"Jetzt bei APKPure suchen":"Jetzt nach Updates suchen";
        hint.Text=Pure?"APKPure ist ein Drittanbieter. Bei langsamem Internet stoppt der Download. Vor der Installation fragen wir dich.":
            kind.SelectedIndex==1?"https://github.com/Anbieter/Projekt   ·   Nur öffentliche Projekte\nOptionaler APK-Dateifilter, z. B. *release.apk":
            kind.SelectedIndex==2?"HTTPS-Link zu einer JSON-Datei mit versionCode, url und optional sha256.":
            "Fester HTTPS-Link zur neuesten APK. Bei einer lokalen APK kannst du die Adresse leer lassen, um Updates zu deaktivieren.";
        if(pending==null && Current.Package!=null){
            result.ForeColor=muted;
            result.Text=Pure?"Für eine einmalige Suche tippe auf „Jetzt bei APKPure suchen“.":"Die manuelle Suche verwendet die angezeigte Quelle.";
        }
        Arrange();
    }
    void SelectApp(){
        var p=Current;
        version.Text=p.Package==null?"Installierte Version wird nach der Einrichtung angezeigt.":"Installierte Version   "+p.Version;
        kind.OfferPure(p.Package==Manusa.Package);
        bool suggest=p.Package==Manusa.Package && String.IsNullOrEmpty(p.Url);
        kind.SelectedIndex=suggest || p.Pure?3:p.Kind;
        url.Text=p.Pure?"":p.Url;asset.Text=p.Asset;
        check.Checked=!suggest && p.Check;automatic.Enabled=check.Checked;automatic.Checked=!Pure && p.Automatic && p.Check;
        manual.Enabled=p.Package!=null;manual.Visible=p.Package!=null;
        result.Text=p.Package==null?"Die Einstellungen werden bei der Installation übernommen.":"Die manuelle Suche verwendet die angezeigte Quelle.";
        result.ForeColor=muted;Hints();
    }
    UpdateProfile Read(){
        var p=Current;
        var copy=new UpdateProfile{Target=p.Target,Package=p.Package,Title=p.Title,Version=p.Version,Code=p.Code,
            Kind=kind.SelectedIndex,Url=url.Text.Trim(),Asset=asset.Text.Trim(),Check=check.Checked,Automatic=automatic.Checked};
        if(Pure){copy.Kind=0;copy.Url=Manusa.Latest;copy.Automatic=false;}
        if(copy.Pure && p.Pure)copy.ETag=p.ETag;
        if(copy.Url!="")copy.Validate();
        else if(copy.Kind!=0 || copy.Automatic)throw Errors.UpdateSettings.Fail();
        return copy;
    }
    void Error(Exception ex){
        result.ForeColor=Color.FromArgb(170,54,30);
        result.Text=Errors.Describe(ex).Text;
    }
    async Task Search(){
        try{
            var p=Read();p.Validate();
            pending=new CancellationTokenSource();
            foreach(Control c in new Control[]{profiles,kind,url,asset,check,automatic,manual,save})c.Enabled=false;
            result.ForeColor=muted;result.Text=p.Pure?"Prüfe APKPure. Eine neue Version wird heruntergeladen …":"Suche nach einer neueren APK …";
            using(var job=new UpdateCheck(p))
            using(var work=new WorkProgress((heading,message,percent)=>result.Text=heading+" · "+message)){
                work.Begin(1,2,"Nach Updates suchen …");
                var progress=work.Reporter(pending.Token);
                await Task.Run(()=>job.Search(pending.Token,progress));
                work.Stop();
                if(pending.IsCancellationRequested)return;
                if(job.Candidate==null){result.Text="Die App ist auf dem neuesten Stand.";return;}
                if(MessageBox.Show(this,p.Title+" auf Version "+job.Candidate.Version+" aktualisieren?\nSchließe zuerst das App-Fenster. Dabei werden auch die angezeigten Einstellungen gespeichert.",
                    "Update verfügbar",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes){
                    result.Text="Verfügbar   "+job.Candidate.Version;return;
                }
                if(p.Pure && p.Check)Bootstrap.InstallLauncher(true);
                applying=true;work.Begin(2,2,"Update installieren …");
                await Task.Run(()=>{using(var session=new AndroidSession(p.Target)){session.Connect(CancellationToken.None);job.Apply(session);}});
                Current.Code=p.Code;Current.Version=p.Version;Current.Url=p.Url;Current.Kind=p.Kind;
                Current.ETag=p.ETag;Current.Asset=p.Asset;Current.Check=p.Check;Current.Automatic=p.Automatic;
                version.Text="Installierte Version   "+p.Version;result.Text="Update installiert.";
            }
        }catch(Exception ex){Error(ex);}
        finally{
            if(pending!=null){
                if(pending.IsCancellationRequested)result.Text="Suche abgebrochen.";
                pending.Dispose();pending=null;applying=false;
                foreach(Control c in new Control[]{profiles,kind,url,asset,check,manual,save})c.Enabled=true;
                automatic.Enabled=check.Checked;
            }
        }
    }
}
