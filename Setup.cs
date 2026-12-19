using System;
using System.IO;
using System.Net;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using System.Text.RegularExpressions;

using System.Collections.Generic;
using System.Threading.Tasks;
using System.Threading;

[assembly: System.Reflection.AssemblyProduct(Bootstrap.Product)]
[assembly: System.Reflection.AssemblyTitle(Bootstrap.Product)]

partial class Setup : AdaptiveForm {
    readonly Color teal = Color.FromArgb(0,104,97);
    readonly TextBox source = new TextBox(), title = new TextBox();
    readonly Button instances = new Button();
    readonly ContextMenuStrip profiles=new ContextMenuStrip();
    string selected;
    readonly Label state = new Label(), status = new Label();
    readonly Button runtime = new Button(), install = new Button(), finish = new Button();
    string package, temp;
    UpdateProfile draft,settings;
    readonly Button updates=new Button();
    AndroidSession installed;
    bool working,invalidFile;
    CancellationTokenSource cancellation;
    readonly Button cancelDownload=new Button();
    const string local = "Lokaler ADB-Port";
    const string google = "Android 14 · Google APIs";
    bool arm;
    const string automatic = "Android 14 · automatisch";
    readonly TextBox port=new TextBox();
    readonly Color muted=Color.FromArgb(74,96,116);
    readonly Color navy=Color.FromArgb(18,43,64);


    readonly Font small=new Font("Segoe UI",10);
    readonly Font bold=new Font("Segoe UI",11,FontStyle.Bold);
    readonly Button browse=new Button(),options=new Button();
    readonly PictureBox logo=new PictureBox{SizeMode=PictureBoxSizeMode.Zoom};
    readonly Label heading,sourceLabel,titleLabel;
    readonly Panel sourceBox,titleBox,portBox;
    bool expanded;
    int extraHeight;
    void ToggleAndroid(){
        expanded=!expanded;
        options.Text=expanded?"Android  −":"Android  +";
        Arrange();
        if(WindowState!=FormWindowState.Normal)return;
        if(expanded){
            int space=Screen.FromControl(this).WorkingArea.Bottom-Bottom;
            extraHeight=Math.Max(0,Math.Min(space,page.Height-ClientSize.Height));
            Height+=extraHeight;
        }else{
            Height-=Math.Min(extraHeight,Math.Max(0,ClientSize.Height-page.Height));
            extraHeight=0;
        }
    }
    int LayoutSetup(int width){
        if(simple)return LayoutGuide(width);
        int x=width<460?16:28,w=width-2*x;
        bool wide=w>=720, narrow=w<390;
        Box(logo,x,21,36,36);
        Box(heading,x+48,17,w-48,44);
        int y=80,left=wide?(w*3/5-10):w;
        Box(sourceLabel,x,y,left,24);
        int button=112;
        Box(sourceBox,x,y+30,left-button-8,46);
        Box(browse,x+left-button,y+30,button,46);
        int tx=wide?x+left+20:x,tw=wide?w-left-20:w;
        if(!wide)y+=94;
        Box(titleLabel,tx,y,tw,24);
        Box(titleBox,tx,y+30,tw,46);
        y+=94;
        int split=(w-10)/2;
        Box(options,x,y,split,44);
        Box(updates,x+split+10,y,w-split-10,44);
        y+=54;
        bool localPort=selected==local;
        portBox.Visible=expanded && localPort;
        instances.Visible=runtime.Visible=state.Visible=expanded;
        if(expanded){
            bool stack=narrow || (localPort && w<490);
            int row=stack?w:w-112;
            Box(instances,x,y,row-(localPort?86:0),44);
            if(localPort)Box(portBox,x+row-78,y,78,44);
            Box(runtime,stack?x:x+w-104,stack?y+52:y,stack?w:104,44);
            y+=stack?104:52;
            int h=Lines(state,w,24);Box(state,x,y,w,h);y+=h+10;
        }
        int message=Lines(status,w,24)+10;
        Box(status,x,y,w,Math.Max(0,message-8));y+=message;
        foreach(var b in new[]{install,finish,cancelDownload})Box(b,x,y,w,50);
        Box(normal,x,y+60,w,46);
        return y+124;
    }
    Setup() {
        Text=Bootstrap.Product;BackColor=Color.White;ForeColor=navy;
        Font=new Font("Segoe UI",11);
        Icon=Icon.ExtractAssociatedIcon(typeof(Setup).Assembly.Location);
        logo.Image=Icon.ToBitmap();page.Controls.Add(logo);
        heading=LabelFor("App einrichten",new Font("Segoe UI",18,FontStyle.Bold),navy);
        sourceLabel=LabelFor("APK-Datei oder HTTPS-Link",bold,navy);
        sourceBox=Input(source,"","APK-Datei oder HTTPS-Link");
        AddButton(browse,"Datei wählen");
        titleLabel=LabelFor("App-Name",bold,navy);
        titleBox=Input(title,Bootstrap.Product,"Name für Fenster und Verknüpfung");
        AddButton(options,"Android  +");
        options.Click+=(s,e)=>ToggleAndroid();
        AddButton(updates,"Updates …");
        updates.Click+=(s,e)=>ConfigureUpdates();
        AddButton(instances,"Android auswählen");
        instances.UseMnemonic=false;
        instances.Click+=(s,e)=>profiles.Show(instances,0,instances.Height);
        portBox=Input(port,"5555","ADB-Port");
        AddButton(runtime,"Hilfe");
        state.Font=status.Font=small;state.ForeColor=status.ForeColor=muted;
        state.UseMnemonic=status.UseMnemonic=false;
        page.Controls.Add(state);page.Controls.Add(status);
        status.TextChanged+=(s,e)=>{
            if(simple && step==Step.Wait)prompt.Text=status.Text;
            Arrange();
        };
        AddButton(install,"APK installieren",true);
        AddButton(finish,"Verknüpfen und öffnen",true);
        AddButton(cancelDownload,"Abbrechen");
        cancelDownload.Visible=false;
        cancelDownload.Click+=(s,e)=>CancelTransfer();
        finish.Visible=false;
        runtime.Click+=(s,e)=>HelpWindow(false);
        browse.Click+=(s,e)=>PickFile();
        source.TextChanged+=(s,e)=>{draft=null;ResetApp();};
        port.TextChanged+=(s,e)=>ResetApp();
        install.Click+=async(s,e)=>await Install();
        finish.Click+=(s,e)=>Finish();
        Detect();
        foreach(Control c in page.Controls)c.Visible=false;
        BuildGuide();
        var area=Screen.FromPoint(Cursor.Position).WorkingArea;
        if(area.Width>=Px(1060) && area.Width>area.Height)Adapt(640,420,820,LayoutSetup);
        else Adapt(540,436,820,LayoutSetup);
        FormClosing+=(s,e)=>{
            if(working){e.Cancel=true;if(cancellation!=null)cancellation.Cancel();}
        };
        FormClosed+=(s,e)=>{Cleanup();if(installed!=null)installed.Dispose();};
    }
    void Busy(bool busy){
        working=busy;
        // Keep static text legible while Windows disables the editable controls.
        foreach(Control c in page.Controls)
            if(c is Button && c!=cancelDownload)c.Enabled=!busy;
        source.ReadOnly=title.ReadOnly=port.ReadOnly=busy;
    }
    void CancelTransfer(){
        if(cancellation==null)return;
        cancelDownload.Enabled=false;status.Text="Bitte warten …";cancellation.Cancel();
    }
    void DownloadMode(bool downloading){
        if(downloading){
            cancellation=new CancellationTokenSource();
            cancelDownload.Enabled=true;
            install.Visible=false;
            cancelDownload.Visible=!simple;
        }else{
            cancelDownload.Visible=false;install.Visible=!simple;
            cancellation.Dispose();cancellation=null;
        }
        Arrange();
    }
    bool HelpWindow(bool consent){
        using(var dialog=CreateHelp(consent)){
            return dialog.ShowDialog(this)==DialogResult.OK;
        }
    }
    Form CreateHelp(bool consent){
        var dialog=new AdaptiveForm{Text="Android einrichten",Font=Font,BackColor=Color.White,ForeColor=navy,
            StartPosition=FormStartPosition.CenterParent,MinimizeBox=false,Icon=Icon};
        bool extended=selected==google || (selected==automatic && arm);
        string summary=selected==local?"Für die Verbindung werden die Android-Plattform-Tools von Google benötigt (ca. 8 MB). ADB nur lokal freigeben." :
            extended?"Android 14 mit Google APIs unterstützt auch viele ARM64-Apps. Download von Google inkl. Emulator und Plattform-Tools ca. 2,0 GB." :
            "Android 14 ohne Google-Dienste benötigt ca. 1,2 GB Download von Google inkl. Emulator und Plattform-Tools.";
        var info=new Label{Text=selected==local?"Lokale Android-Umgebung":extended?"Android 14 mit Google APIs":"Android 14 einrichten",Font=bold};
        dialog.page.Controls.Add(info);
        var body=new Label{Text=summary+"\n\nGoogle erlaubt das Android SDK nur für die App-Entwicklung. Für die Arbeit beim Kunden brauchst du eine passende Lizenz für eine andere Android-Umgebung. Du kannst sie über einen lokalen ADB-Port verbinden.\n\nFür das App-Fenster wird scrcpy von GitHub geladen (ca. 12 MB). Windows benötigt Virtualisierung und eventuell einen Neustart."};
        dialog.page.Controls.Add(body);
        var link=new LinkLabel{Text="Google-Lizenzbedingungen für das Android SDK lesen",LinkColor=teal};
        dialog.page.Controls.Add(link);
        link.LinkClicked+=(a,b)=>{
            try{Process.Start("https://developer.android.com/studio/terms?hl=de");}
            catch(Exception){MessageBox.Show(dialog,Errors.Browser.Text,"Lizenzbedingungen");}
        };
        var accept=new CheckBox{Text="Ich akzeptiere die Lizenzbedingungen für das Android SDK.",Visible=consent};
        dialog.page.Controls.Add(accept);
        var ok=new Button{Text=consent?"Herunterladen":"Schließen",DialogResult=DialogResult.OK,Enabled=!consent,FlatStyle=FlatStyle.Flat,BackColor=teal,ForeColor=Color.White};
        dialog.page.Controls.Add(ok);
        ok.FlatAppearance.BorderSize=0;
        if(consent)ok.BackColor=Color.FromArgb(222,231,236);
        accept.CheckedChanged+=(a,b)=>{ok.Enabled=accept.Checked;ok.BackColor=ok.Enabled?teal:Color.FromArgb(222,231,236);};
        var cancel=new Button{Text="Abbrechen",DialogResult=DialogResult.Cancel,Visible=consent,FlatStyle=FlatStyle.Flat,ForeColor=teal,BackColor=Color.FromArgb(228,243,241)};
        cancel.FlatAppearance.BorderSize=0;
        dialog.page.Controls.Add(cancel);
        dialog.Adapt(580,510,680,width=>{
            int x=20,w=width-2*x,y=16;
            int h=dialog.Lines(info,w,32);
            dialog.Box(info,x,y,w,h);y+=h+12;
            h=dialog.Lines(body,w,40);
            dialog.Box(body,x,y,w,h);y+=h+10;
            h=dialog.Lines(link,w,36);
            dialog.Box(link,x,y,w,h);y+=h+6;
            if(consent){
                h=dialog.Lines(accept,w-28,44);
                dialog.Box(accept,x,y,w,h);y+=h+12;
                int bw=w<340?w:(w-10)/2;
                dialog.Box(cancel,x,y,bw,46);
                if(w<340)y+=54;
                dialog.Box(ok,x+w-bw,y,bw,46);
            }else dialog.Box(ok,x,y,w,46);
            return y+66;
        });
        dialog.CancelButton=cancel;
        return dialog;
    }
    void ResetApp(){
        package=null;arm=false;finish.Visible=false; install.Visible=!simple;
        status.ForeColor=muted;
        install.Enabled=source.Text.Trim().Length>0;
        status.Text=install.Enabled?"":"Auch GitHub-Projekte und JSON-Links sind möglich.";
    }
    void Detect() {
        if(profiles.Items.Count!=0)return;
        var options=new List<string>{automatic,google};
        options.AddRange(Android.Profiles());options.Add(local);
        foreach(string name in options)profiles.Items.Add(name,null,(s,e)=>SelectProfile(name));
        SelectProfile(options[0]);
    }
    void SelectProfile(string name){
        selected=name; arm=false;
        instances.Text=name+"  ▾";

        state.Text=name==automatic ? (Bootstrap.Ready(Bootstrap.Name)?"Android 14 ist eingerichtet und startet bei Bedarf.":"Für die Entwicklung · je nach APK ca. 1,2 GB oder 2,0 GB Download") :
            name==google ? "Für die Entwicklung · mit ARM64-Unterstützung und Google APIs" :
            name==local ? "Android-Umgebung starten und den lokalen ADB-Port eingeben." :
            "Entwicklungsprofil · Start im Hintergrund mit 2 CPU-Kernen";
        ResetApp();Arrange();
    }
    string Target(){
        if(selected==google || (selected==automatic && arm))return Bootstrap.Google;
        if(selected==automatic)return Bootstrap.Name;
        if(selected!=local)return selected;
        ushort number;
        if(!ushort.TryParse(port.Text.Trim(),out number) || number==0) throw Errors.Port.Fail();
        return "127.0.0.1:"+number;
    }
    void Error(Exception ex){
        status.ForeColor=Color.FromArgb(170,54,30);
        var problem=Errors.Describe(ex);
        invalidFile=problem==Errors.InvalidApk;
        status.Text=problem.Text;
    }
    void Cleanup(){try{if(temp!=null)File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}}
    void ConfigureUpdates(){
        string input=source.Text.Trim().Trim('"');
        using(var dialog=new UpdateDialog(draft??UpdateProfile.From(input.StartsWith("https://",StringComparison.OrdinalIgnoreCase)?input:""))){
            if(dialog.ShowDialog(this)!=DialogResult.OK)return;
            var p=dialog.NewProfile;
            if(p!=null){
                if(!File.Exists(input) && source.Text!=p.Url)source.Text=p.Url;
                draft=p;
                if(finish.Visible && settings!=null){
                    settings.Url=p.Url;settings.Asset=p.Asset;settings.Kind=p.Kind;
                    settings.Check=p.Check;settings.Automatic=p.Automatic;settings.ETag=null;
                }
            }
            status.ForeColor=muted;
            status.Text=p==null?"Update-Einstellungen gespeichert.":"Update-Einstellungen für diese Einrichtung übernommen.";
        }
    }
    async Task Install(){
        invalidFile=false;Busy(true);finish.Visible=false;package=null;status.ForeColor=muted;
        try{
            if(installed!=null){await Task.Run(()=>installed.Dispose());installed=null;}
            string file=source.Text.Trim().Trim('"');
            Uri url;
            settings=draft??UpdateProfile.From("");
            if(Uri.TryCreate(file,UriKind.Absolute,out url) && url.Scheme=="https"){
                settings=draft??UpdateProfile.From(file);
                Cleanup();
                temp=file=Path.Combine(Path.GetTempPath(),"RoboLite-"+Guid.NewGuid()+".apk");
                status.Text="Die App wird heruntergeladen …";
                DownloadMode(true);
                try{await Task.Run(()=>settings.Download(file,cancellation.Token,true));}
                catch(Exception){
                    if(!cancellation.IsCancellationRequested)throw;
                    status.Text="Download abgebrochen.";return;
                }finally{DownloadMode(false);}
            } else if(!File.Exists(file) || !file.EndsWith(".apk",StringComparison.OrdinalIgnoreCase))
                throw Errors.Source.Fail();
            file=Path.GetFullPath(file);
            var info=await Task.Run(()=>Apk.Read(file));
            string id=info.Package;
            if(esat || title.Text.Trim()==Manusa.Title)Manusa.CheckPackage(id);
            if(selected==automatic || selected==google)
                arm=await Task.Run(()=>Apk.RequiresArm64(file));
            string display=Target()==Bootstrap.Google?google:Target()==Bootstrap.Name?"Android 14":Target();
            string question=esat?"Manusa eSAT 2.0 installieren?\n\nVerwende nur Dateien direkt von Manusa. Für den Türzugriff brauchst du eine Profi-Lizenz von Manusa.":simple?"Diese App installieren?\n\n"+id+"\n\nNur installieren, wenn du die Quelle kennst.":"„"+id+"“ auf „"+display+"“ installieren?\n\nFahre nur fort, wenn du der Quelle vertraust.";
            if(MessageBox.Show(this,question,"App installieren",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes){status.Text="Installation abgebrochen.";return;}
            string target=Target();
            bool managed=Bootstrap.Managed(target);
            if((managed && !Bootstrap.Ready(target)) || (!managed && Android.Root==null)){
                if(!HelpWindow(true)){status.Text="Download abgebrochen.";return;}
                DownloadMode(true);
                try{
                    var token=cancellation.Token;
                    var progress=new Progress<string>(message=>{if(cancellation!=null && !token.IsCancellationRequested)status.Text=message;});
                    await Task.Run(()=>Bootstrap.Prepare(target,progress,token));
                }catch(Exception){
                    if(!cancellation.IsCancellationRequested)throw;
                    status.Text="Download abgebrochen.";return;
                }finally{DownloadMode(false);}
            }
            if(selected!=local && !Bootstrap.Accelerated()){
                if(MessageBox.Show(this,"Windows braucht eine weitere Funktion, damit die App läuft. Jetzt die Windows-Hypervisor-Plattform einschalten?\n\nSpeichere zuerst deine Arbeit. Du brauchst Administratorrechte und musst danach den PC neu starten.","Virtualisierung einrichten",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes){
                    status.Text=Errors.Virtualization.Text;return;
                }
                status.Text="Windows-Funktion wird aktiviert …";
                await Task.Run(()=>Bootstrap.EnableHypervisor());
                status.Text="Starte den PC neu. Öffne danach dieses Programm noch einmal.";return;
            }
            if(!File.Exists(Bootstrap.WindowExe)){
                DownloadMode(true);
                try{
                    var token=cancellation.Token;
                    var progress=new Progress<string>(message=>{if(cancellation!=null && !token.IsCancellationRequested)status.Text=message;});
                    await Task.Run(()=>Bootstrap.PrepareWindow(progress,token));
                }catch(Exception){
                    if(!cancellation.IsCancellationRequested)throw;
                    status.Text="Download abgebrochen.";return;
                }finally{DownloadMode(false);}
            }
            status.Text="Die App wird installiert. Das kann etwas dauern.";
            installed=new AndroidSession(target);
            await Task.Run(()=>{
                try{installed.Install(file,id);}
                catch{installed.Dispose();installed=null;throw;}
            });
            var existing=UpdateProfile.Load(target,id);
            if(!title.Modified && existing!=null && !String.IsNullOrWhiteSpace(existing.Title))
                title.Text=existing.Title;
            if(draft==null && String.IsNullOrEmpty(settings.Url)){
                settings=existing??settings;
                settings.ETag=null;
            }
            settings.Target=target;settings.Package=id;settings.Code=info.Code;settings.Version=info.Version;
            package=id;draft=null;
            install.Visible=false;finish.Visible=!simple;
            status.Text="Version "+info.Version+" installiert. Jetzt Verknüpfungen erstellen.";
        } catch(Exception ex){Error(ex);}
        finally{Busy(false);Cleanup();}
    }
    void SaveShortcuts(){
        string name=title.Text.Trim();
        if(Regex.IsMatch(name,@"^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])$",RegexOptions.IgnoreCase)) throw Errors.Name.Fail();
        if(!AppTitle.Valid(name)) throw Errors.Name.Fail();
        string target=Target();
        string previous="--open "+target+" "+package;
        string args=previous+" \""+name+"\"";
        string folderRoot=Bootstrap.Folder;
        Directory.CreateDirectory(folderRoot);
        string player=Path.Combine(folderRoot,Bootstrap.Id+".exe");
        if(!String.Equals(typeof(Setup).Assembly.Location,player,StringComparison.OrdinalIgnoreCase))
            File.Copy(typeof(Setup).Assembly.Location,player,true);
        string[] paths={Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),Environment.GetFolderPath(Environment.SpecialFolder.Programs)};
        dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        var links=new List<string>();
        foreach(string folder in paths){
            if(String.IsNullOrEmpty(folder))throw Errors.Shortcut.Fail();
            string link=Path.Combine(folder,name+".lnk");
            if(File.Exists(link)){
                dynamic old=shell.CreateShortcut(link);
                if(!String.Equals((string)old.TargetPath,player,StringComparison.OrdinalIgnoreCase) || (old.Arguments!=args && old.Arguments!=previous))
                    throw Errors.NameTaken.Fail();
            }
            links.Add(link);
        }
        foreach(string link in links){
            dynamic shortcut=shell.CreateShortcut(link);
            shortcut.TargetPath=player;shortcut.Arguments=args;
            shortcut.WorkingDirectory=Path.GetDirectoryName(player);
            shortcut.Description=package+" auf "+target+" öffnen";
            shortcut.Save();
            if(!File.Exists(link))throw Errors.Shortcut.Fail();
        }
    }
    void OpenWindow(string target,string id,string name,AndroidSession session){
        StopReading();
        var app=new AppWindow(target,id,name,session);
        installed=null;
        app.FormClosed+=(s,e)=>Close();
        Hide();
        app.Show();
    }
    void Finish(){
        try{
            SaveShortcuts();
            settings.Title=title.Text.Trim();settings.Save();
            OpenWindow(Target(),package,title.Text.Trim(),installed);
        }catch(Exception ex){Show();Error(ex);}
    }
    [STAThread] static void Main(string[] args){
        Thread.CurrentThread.CurrentUICulture=new System.Globalization.CultureInfo("de-AT");
        ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException+=(sender,e)=>MessageBox.Show(Errors.Describe(e.Exception).Text,
            Bootstrap.Product,MessageBoxButtons.OK,MessageBoxIcon.Warning);
        SetProcessDPIAware();
        Application.EnableVisualStyles();
        if((args.Length==3 || args.Length==4) && args[0]=="--open"){
            string name=args.Length==4?args[3]:Bootstrap.Product;
            if(!AppWindow.FocusExisting(name))Application.Run(new AppWindow(args[1],args[2],name));
            return;
        }
        Application.Run(new Setup());
    }
}
