using System;
using System.IO;
using System.Collections.Generic;
using System.Text;
using System.Security.Cryptography;
using System.Linq;
using System.Threading;
using UsbBackup;

[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]
class Fake : IAdb
{
    public Device Phone=new Device {Serial="synthetic",State="device",Transport="transport_id:1",Model="same"};
    public string Root="/storage/emulated/0/Android/media/com.whatsapp/WhatsApp";
    public bool Lost, NoHash, Change;
    public Action<string> BeforeCopy;
    public Dictionary<string,long> Modified=new Dictionary<string,long>();
    public string Damage;
    public int Transfers;
    public Dictionary<string,byte[]> Data=new Dictionary<string,byte[]>();
    public long Time=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    public const string Db="Databases/msgstore.db.crypt15";
    public const string Pic="Media/Sent/中文 $ (x) & ' ;.jpg";
    public Fake()
    {
        Data.Add(Db,new byte[]{1,2,3});
        for(int i=1;i<=7;i++) Data.Add("Databases/msgstore-2026-01-0"+i+".db.crypt15",new byte[]{(byte)i});
        Data.Add(Pic,new byte[]{3,4});
        Data.Add("Media/.hidden",new byte[0]);
        Data.Add("Backups/settings",new byte[]{2});
    }
    public List<Device> Devices(CancellationToken t)
    {
        return Lost?new List<Device>{new Device{Serial="other",State="device",Model=Phone.Model}}:new List<Device>{Phone};
    }
    public string Listing()
    {
        var dirs=Data.Keys.SelectMany(p=>p.Split('/').Select((x,i)=>String.Join("/",p.Split('/').Take(i))).Skip(1)).Distinct().ToList();
        var names=dirs.Concat(Data.Keys).ToList();
        return DateTimeOffset.UtcNow.ToUnixTimeSeconds()+"\n"+names.Count+"\0"+String.Join("\0",names)+"\0"+
            String.Concat(names.Select(n=>(Data.ContainsKey(n)?"81a4 "+Data[n].Length:"41ed 0")+" "+(Modified.ContainsKey(n)?Modified[n]:Time)+"\n"))+"OK\0END";
    }
    public string Shell(Device d,string cmd,string input,CancellationToken t)
    {
        t.ThrowIfCancellationRequested();
        if (d.Serial!=Phone.Serial || Lost) throw new IOException("disconnected");
        if (cmd==WhatsAppScanner.Discover) return "14\n"+Root+"\0"+Root+"\0END";
        if (cmd==WhatsAppScanner.Inventory) return Listing();
        if (cmd==WhatsAppScanner.Hash) {
            if (NoHash) throw new IOException();
            using(var sha=SHA256.Create()) return Files.Hex(sha.ComputeHash(Data[input.Split('\n')[1]]))+"  -\n";
        }
        return "versionName=synthetic";
    }
    public void Copy(Device d,string input,Stream target,Action<int> progress,CancellationToken t)
    {
        t.ThrowIfCancellationRequested();
        if (Lost || d!=Phone) throw new IOException("lost");
        Transfers++;
        string name=input.Split('\n')[1];
        if (BeforeCopy!=null) BeforeCopy(name);
        byte[] bytes=Data[name].ToArray();
        if (name==Damage) bytes[0]++;
        target.Write(bytes,0,bytes.Length);
        progress(bytes.Length);
        if (Change) Time++;
    }
    public Scan Scan()
    {
        var scanner=new WhatsAppScanner(this);
        return scanner.Read(scanner.Find(Phone,CancellationToken.None).Single(),CancellationToken.None);
    }
}
class TestDisk : Disk
{
    public long Space=Int64.MaxValue;
    public string SystemName="NTFS";
    public bool ReadOnly;
    internal override long Free(string root) { if (ReadOnly) throw new UnauthorizedAccessException(); return Space; }
    internal override string Format(string root) { return SystemName; }
}
partial class Tests
{
    static int passed;
    static string temp;
    static CancellationToken none=CancellationToken.None;
    static void Check(bool ok,string name)
    {
        if (!ok) throw new Exception(name);
        Console.WriteLine("PASS "+name);
        passed++;
    }
    static void Reject(Action action,string name)
    {
        try { action(); }
        catch(Exception e) {
            if (!(e is IOException || e is InvalidDataException || e is TimeoutException || e is OperationCanceledException ||
                e is UnauthorizedAccessException || e is FormatException || e is System.Runtime.Serialization.SerializationException)) throw;
            Check(true,name);
            return;
        }
        throw new Exception("Should reject "+name);
    }
    static string Fresh() { return Directory.CreateDirectory(Path.Combine(temp,Guid.NewGuid().ToString("N").Substring(0,7))).FullName; }
    static Run Copy(Fake f,string dir,Level level=Level.Standard,Action<string,long,int,long> report=null,CancellationToken token=default(CancellationToken))
    {
        return new BackupEngine(f,new Disk()).Backup(f.Scan(),dir,Scope.All,level,report??delegate{},token);
    }
    static void ShellFixture()
    {
        string sh=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"Git","usr","bin","sh.exe");
        if (!File.Exists(sh)) { Console.WriteLine("SKIP Git shell protocol"); return; }
        string dir=Fresh();
        var fake=new Fake();
        fake.Data[Fake.Pic]=Enumerable.Range(0,140003).Select(i=>(byte)i).ToArray();
        foreach(var pair in fake.Data)
        {
            string path=Files.Child(dir,pair.Key);
            Files.Parent(path);
            File.WriteAllBytes(path,pair.Value);
        }
        var runner=new AdbClient(sh);
        string prefix="export PATH=/usr/bin; IFS= read -r folder; cd \"$folder\" || exit 1; { pwd -P; cat; } | (\n";
        string text=runner.Run(new[]{"-c",prefix+WhatsAppScanner.Inventory+"\n)"},dir+"\n",none,10000);
        var scan=WhatsAppScanner.Parse(fake.Scan().App,text);
        Check(scan.Items.Count==11,"shell batch inventory");
        string fallback=WhatsAppScanner.Inventory.Replace("direct=1","direct=0");
        var alt=WhatsAppScanner.Parse(scan.App,runner.Run(new[]{"-c",prefix+fallback+"\n)"},dir+"\n",none,15000));
        Check(alt.Items.Count==scan.Items.Count && scan.Items.All(a=>alt.Items.Any(b=>a.Same(b))),"bounded fallback matches direct scan");
        for (int i=0;i<300;i++) File.WriteAllBytes(Path.Combine(dir,"Media","entry "+i),new byte[0]);
        alt=WhatsAppScanner.Parse(scan.App,runner.Run(new[]{"-c",prefix+fallback+"\n)"},dir+"\n",none,15000));
        Check(alt.Items.Count==311,"multiple bounded batches");
        var file=scan.Items.Single(x=>x.Name==Fake.Pic);
        string input=dir+"\n"+file.Name+"\n"+file.Size+" "+file.Time+"\n";
        using(var output=new MemoryStream())
        {
            int reported=0;
            runner.Run(new[]{"-c",prefix+WhatsAppScanner.Transfer+"\n)"},input,none,10000,output,n=>reported+=n);
            Check(output.ToArray().SequenceEqual(fake.Data[Fake.Pic]) && reported==output.Length,"binary shell transfer and metacharacters");
        }
        bool changed=false;
        try { runner.Run(new[]{"-c",prefix+WhatsAppScanner.Transfer+"\n)"},dir+"\n"+file.Name+"\n1 0\n",none,10000,Stream.Null); }
        catch(SourceChangedException) { changed=true; }
        Check(changed,"phone metadata change exit routed to retry queue");
        string hash=runner.Run(new[]{"-c",prefix+WhatsAppScanner.Hash+"\n)"},input,none,10000);
        Check(hash.StartsWith(Files.Digest(Files.Child(dir,file.Name),none)),"shell digest");
#if TRANSFER_TEST
        var small=new[]{file,scan.Items.Single(x=>x.Name=="Media/.hidden")};
        string batchInput=dir+"\n"+Batch.Input(scan.App,small).Substring(scan.App.Root.Length+1);
        foreach(bool hashing in new[]{false,true})
        {
            var script=hashing?Batch.HashScript:Batch.CopyScript;
            var response=runner.Run(new[]{"-c",prefix+script+"\n)"},batchInput,none,15000);
            var items=Batch.Parse(response,small,hashing);
            Check(items.All(x=>hashing?x.Hash==Files.Digest(Files.Child(dir,x.File.Name),none):
                x.Data.SequenceEqual(fake.Data[x.File.Name])),"shell batch includes empty and special names, hashes "+hashing);
        }
        Reject(()=>runner.Run(new[]{"-c",prefix+Batch.CopyScript+"\n)"},batchInput.Replace("140003 ","1 "),none,15000),
            "changed file stops batch");
#endif
    }
    static void SleepChecks()
    {
        const uint idle=SleepProtection.Continuous;
        const uint active=idle | SleepProtection.SystemRequired;
        var calls=new List<uint>();
        var notices=new List<string>();
        Func<uint,uint> power=flags=>{ calls.Add(flags); return flags==active?idle:active; };
        int value=SleepProtection.Run(()=>calls.Count,notices.Add,power);
        Check(value==1 && calls.SequenceEqual(new[]{active,idle}),"only system idle sleep requested, released after success");
        calls.Clear();
        Reject(()=>SleepProtection.Run<int>(()=>{ throw new OperationCanceledException(); },notices.Add,power),"cancel propagated");
        Check(calls.SequenceEqual(new[]{active,idle}),"sleep request released on cancellation");
        calls.Clear();
        Reject(()=>SleepProtection.Run<int>(()=>{ throw new IOException(); },notices.Add,power),"failure propagated");
        Check(calls.SequenceEqual(new[]{active,idle}),"sleep request released on failure");
        calls.Clear();
        value=SleepProtection.Run(()=>7,notices.Add,flags=>{calls.Add(flags);return 0;});
        Check(value==7 && calls.Count==1 && notices.Last().Contains("declined"),"power request denial warns and work continues");
        value=SleepProtection.Run(()=>8,notices.Add,flags=>flags==active?idle:0);
        Check(value==8 && notices.Last().Contains("release"),"power release failure reported");
        calls.Clear();
        SleepProtection.Run(()=>1,notices.Add,flags=>{calls.Add(flags);return idle|2;});
        Check(calls.SequenceEqual(new[]{active,idle|2}),"previous execution state restored");

        // Query the prior state by setting the same request on this test thread.
        // This tests Windows directly without waiting for or triggering sleep.
        uint saved=SleepProtection.SetThreadExecutionState(idle);
        if (saved==0) throw new Exception("Cannot read Windows execution state");
        try
        {
            uint during=SleepProtection.Run(()=>SleepProtection.SetThreadExecutionState(active),notices.Add);
            uint after=SleepProtection.SetThreadExecutionState(idle);
            Check((during&3)==1 && (after&3)==0,"native Windows system-only request set and cleared");
        }
        finally { SleepProtection.SetThreadExecutionState(saved | idle); }

        var f=new Fake();
        var scanner=new WhatsAppScanner(f);
        var original=f.Phone;
        f.Phone=new Device {Serial=original.Serial,State="device",Transport="transport_id:2"};
        string reason="";
        try { scanner.Pin(original,none); } catch(IOException ex) { reason=ex.Message; }
        Check(reason.Contains("new ADB connection") && reason.Contains("Resume"),"new USB session requires explicit refresh");
        f.Lost=true;
        reason="";
        try { scanner.Pin(original,none); } catch(IOException ex) { reason=ex.Message; }
        Check(reason.Contains("no longer connected") && reason.Contains("Resume"),"missing phone distinguished from a new session");
    }
    static void TransportAndUnits()
    {
        foreach(int size in new[]{0,1,2,24575,24576,24577,1000003})
        {
            var bytes=Enumerable.Range(0,size).Select(i=>(byte)i).ToArray();
            var text=Convert.ToBase64String(bytes,Base64FormattingOptions.InsertLineBreaks)+"\r\n";
            int progress=0;
            using(var dst=new MemoryStream())
            using(var src=new MemoryStream(Encoding.ASCII.GetBytes(text)))
            {
                AdbClient.DecodeTransfer(src,dst,n=>progress+=n,none);
                Check(bytes.SequenceEqual(dst.ToArray()) && progress==size,"CRLF-safe streaming, "+size+" bytes");
            }
        }
        foreach(var bad in new[]{"TQ=", "AA==AA==", "AA#!", "AB C"})
            Reject(()=>AdbClient.DecodeTransfer(new MemoryStream(Encoding.ASCII.GetBytes(bad)),Stream.Null,null,none),"invalid payload");
        var oldCulture=Thread.CurrentThread.CurrentCulture;
        try
        {
            Thread.CurrentThread.CurrentCulture=System.Globalization.CultureInfo.InvariantCulture;
            Check(Display.Size(0)=="0 B" && Display.Size(999)=="999 B" && Display.Size(1500)=="1.5 KB" &&
                Display.Size(608000000)=="608 MB" && Display.Size(58700000000)=="58.7 GB" &&
                Display.Size(1200000000000)=="1.2 TB","readable storage and rate units");
            Check(Display.Duration(19.5)=="20 sec" && Display.Duration(61)=="1 min 1 sec" &&
                Display.Duration(7200)=="2 hr" && Display.Duration(7500)=="2 hr 5 min" &&
                Display.Duration(90000)=="1 d 1 hr","duration units");
            Check(Display.Activity("Plan 58700000000 bytes.")=="Plan 58.7 GB." &&
                Display.RunTime("20261216T123456789Z-12345678").Contains("2026"),"readable history and previous logs");
        }
        finally { Thread.CurrentThread.CurrentCulture=oldCulture; }
    }
    static void Growth()
    {
        var f=new Fake();
        var dir=Fresh();
        var order=new List<string>();
        f.BeforeCopy=name=>{
            order.Add(name);
            if (name=="Backups/settings" && f.Data[name].Length==1) f.Data[name]=new byte[]{0,10,13,10,255};
        };
        var run=Copy(f,dir,Level.Full);
        Check(order.IndexOf("Backups/settings")<order.IndexOf(Fake.Pic) && order.Last()=="Backups/settings",
            "keep transferring stable files before retrying a growing file");
        Check(run.Status=="Complete" && run.Verified==11 && run.Bytes==17 && run.Planned==17 &&
            File.ReadAllBytes(Files.Child(Root(f,dir),"Backups/settings")).SequenceEqual(f.Data["Backups/settings"]),
            "growth discarded, updated bytes verified exactly");
        f=new Fake();
        dir=Fresh();
        f.BeforeCopy=name=>{
            if (name=="Backups/settings") f.Data[name]=new byte[f.Data[name].Length+1];
        };
        Reject(()=>Copy(f,dir),"continuously growing file cannot publish");
        string id;
        using(var store=new ManifestStore(Root(f,dir),false))
        {
            var interrupted=store.Runs.Single();
            id=interrupted.Id;
            Check(store.Latest==null && interrupted.Verified==10 && !File.Exists(store.Live(Fake.Db)),
                "other files staged before unstable result");
        }
        f.BeforeCopy=null;
        f.Transfers=0;
        f.Modified[Fake.Pic]=f.Time+11;
        f.Data[Fake.Pic]=new byte[]{7,8};
        run=Resume(f,dir,id);
        Check(run.Status=="Complete" && run.Verified==11 && f.Transfers==2 &&
            File.ReadAllBytes(Files.Child(Root(f,dir),Fake.Pic)).SequenceEqual(new byte[]{7,8}),
            "resume invalidates same-size edited stage and reuses stable files");
    }
    static void InventoryRegression()
    {
        var f=new Fake();
        var app=f.Scan().App;
        var data=new StringBuilder("1730000000\nDMedia\0");
        for(int i=0;i<90000;i++) data.Append("F5000000000 1700000000.123456789 Media/test ").Append(i).Append(".jpg\0");
        var list=WhatsAppScanner.Parse(app,data.Append("END").ToString());
        Check(list.Items.Count==90000 && list.Items.Last().Time==1700000000 && list.Items.Last().Size==5000000000L,"large direct listing with fractional time");
        Reject(()=>WhatsAppScanner.Parse(app,"12\nDMedia\0F1 10.999 Media/example\0"),"truncated direct listing");
        Reject(()=>WhatsAppScanner.Parse(app,"12\nDMedia\0XMedia/link\0END"),"direct symlink rejected");
        Reject(()=>WhatsAppScanner.Parse(app,"12\nDMedia\0F1 10 Media/../escape\0END"),"mapped traversal rejected");
        Reject(()=>WhatsAppScanner.Parse(app,"12\nDMedia\0F1 10 Media/a:b\0F1 11 Media/a~u003Ab\0END"),"escaped name collision");
        var detail=AdbClient.Failure("Storage scan",5,"find: private-example: sh: Argument list too long");
        Check(detail.Contains("oversized") && !detail.Contains("private-example"),"actionable redacted diagnostic");
        string original="Media/test:a?b*.jpg. ";
        f.Data.Add(original,new byte[]{33,44,55});
        var dir=Fresh();
        var run=Copy(f,dir,Level.Full);
        var entry=run.Items.Single(x=>x.OriginalName==original);
        Check(entry.Name=="Media/test~u003Aa~u003Fb~u002A.jpg~u002E~u0020","reversible Windows-safe name");
        using(var store=new ManifestStore(Root(f,dir),false))
        {
            var saved=store.Latest.Items.Single(e=>e.Name==entry.Name);
            Check(saved.OriginalName==original && File.ReadAllBytes(store.Resolve(saved)).SequenceEqual(f.Data[original]),"original recorded, exact bytes");
            store.Offline(store.Latest,none);
        }
        Check(Copy(f,dir,Level.Full).Bytes==0,"mapped file skipped on repeat");
        f.Data.Remove(original);
        f.Data.Add(entry.Name,new byte[]{44,55,66});
        Reject(()=>Copy(f,dir),"cross-run escaped name conflict");
        f=new Fake();
        string deep="Media/"+new string('a',100)+"/"+new string('b',95);
        f.Data.Add(deep,new byte[]{1});
        dir=Fresh();
        var before=Copy(f,dir,Level.Full);
        f.Data[deep]=new byte[]{2};
        Copy(f,dir,Level.Full);
        using(var store=new ManifestStore(Root(f,dir),false))
        {
            store.Offline(before,none);
            store.Offline(store.Latest,none);
            Check(store.Resolve(before.Items.Single(e=>e.Name==deep)).Length>260,"extended staging and history paths");
        }
    }
    static void Phase1()
    {
        Reject(()=>AdbClient.Resolve("",temp,""),"no ADB");
        Reject(()=>AdbClient.Resolve("missing",temp,temp),"invalid override");
        var runner=new AdbClient(typeof(Tests).Assembly.Location);
        Reject(()=>runner.Run(new[]{"flood"},"",none,10000),"stderr flood");
        Reject(()=>runner.Run(new[]{"error"},"",none,5000),"exit failure");
        Reject(()=>runner.Run(new[]{"wait"},"",none,300),"timeout");
        Check(runner.Run(new[]{"echo","x \\\"汉\\"},"",none,5000)=="x \\\"汉\\","Windows quoting and Unicode");
        var list=AdbClient.ParseDevices("List of devices attached\none unauthorized\ntwo offline\n192.0.2.1:5555 device\nemulator-5554 device\n");
        Check(list.Count==2 && list[0].Id!=list[1].Id,"USB selection and distinct folders");
        foreach(var d in list) Reject(d.Ready,d.State);
        Check(AdbClient.ParseDevices("List of devices attached\n\n").Count==0,"no USB or driver");
        var f=new Fake();
        var scan=f.Scan();
        Check(scan.Items.Count(x=>x.Database)==8 && scan.Current.Name==Fake.Db && scan.Items.Sum(x=>x.Size)==13,"modern, duplicate aliases, 8 databases, 64-bit totals");
        f.Root="/storage/emulated/0/WhatsApp";
        Check(!f.Scan().App.Business,"legacy");
        f.Root="/storage/ABCD-1234/Android/media/com.whatsapp.w4b/WhatsApp Business/accounts/1";
        Check(f.Scan().App.Business,"Business account");
        f.Root="/private/work";
        Reject(()=>f.Scan(),"inaccessible profile");
        f=new Fake();
        f.Time-=90000;
        Check(f.Scan().Summary().Contains("Older"),"stale");
        f.Time+=100000;
        Check(f.Scan().Summary().Contains("clock"),"future");
        f.Data[Fake.Db]=new byte[0];
        Reject(()=>f.Scan().Select(Scope.All),"zero current");
        f.Data.Remove(Fake.Db);
        Reject(()=>f.Scan().Select(Scope.All),"missing current");
        f.Data.Add("Databases/msgstore.db.crypt99",new byte[]{1});
        Check(f.Scan().Summary().Contains("Unknown"),"opaque format");
        f=new Fake();
        foreach(var name in new[]{"Media/../x","Media/CON.txt","Media/a\"b","Media/a:b","Media/x.","Media/\\x","Media/"+new string('x',241)})
            Reject(()=>Files.Validate(name),"unsafe path");
        Reject(()=>WhatsAppScanner.Parse(scan.App,f.Listing().Replace("81a4","a1ff")),"symlink");
        Reject(()=>WhatsAppScanner.Parse(scan.App,f.Listing().TrimEnd('D')),"truncated scan");
        f.Data.Add("Media/.HIDDEN",new byte[0]);
        Reject(()=>f.Scan(),"case collision");
        var disk=new TestDisk {SystemName="FAT32"};
        Reject(()=>disk.Check("",1L<<32,1L<<32),"FAT32");
        disk.Space=Disk.Reserve;
        Reject(()=>disk.Check("",1,1),"reserve");
        var dir=Fresh();
        f=new Fake();
        var r=Copy(f,dir);
        Check(Copy(f,dir).Bytes==0,"repeat skips content");
        var offline=new TestDisk();
        Reject(()=>new BackupEngine(f,offline).Backup(f.Scan(),Fresh(),Scope.All,Level.Standard,(op,n,k,total)=>offline.Space=0,none),"destination full during run");
        var frozen=Fresh();
        var blocked=BackupEngine.Folder(frozen,scan.App);
        Directory.CreateDirectory(blocked);
        using(var locked=new FileStream(Path.Combine(blocked,".lock"),FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None))
            Reject(()=>Copy(f,frozen),"locked destination");
        var root=BackupEngine.Folder(dir,f.Scan().App);
        Check(r.Status=="Complete" && r.Verified==11 && r.Bytes==13 && f.Data.All(x=>File.ReadAllBytes(Files.Child(root,x.Key)).SequenceEqual(x.Value)),"complete exact copy with hidden, Unicode and empty files");
        Reject(()=>Copy(new Fake {Damage=Fake.Db},Fresh()),"Standard detects database damage");
        Reject(()=>Copy(new Fake {Damage=Fake.Pic},Fresh(),Level.Full),"Full detects media damage");
        Reject(()=>Copy(new Fake {NoHash=true},Fresh()),"hash unsupported");
        Reject(()=>Copy(new Fake {Change=true},Fresh()),"unstable phone");
        f=new Fake();
        Reject(()=>Copy(f,Fresh(),Level.Basic,(op,n,k,total)=>{if(op=="Copying") f.Lost=true;}),"USB loss, no fallback");
        var cancel=new CancellationTokenSource();
        Reject(()=>Copy(new Fake(),Fresh(),Level.Standard,(op,n,k,total)=>{if(op=="Copying") cancel.Cancel();},cancel.Token),"cancellation");
        var path=Path.Combine(Fresh(),"settings.json");
        Files.Save(path,new Settings());
        File.SetAttributes(path,FileAttributes.ReadOnly);
        try { Reject(()=>Files.Save(path,new Settings()),"read-only settings"); }
        finally { File.SetAttributes(path,FileAttributes.Normal); }
        Check(Files.Resolve(temp,Files.Portable(temp,dir))==dir,"portable path");
        using(var form=new MainForm()) Check(form.Text.Contains("Backup"),"window constructed offline");
    }
    static string Root(Fake f,string dir) { return BackupEngine.Folder(dir,f.Scan().App); }
    static Run Resume(Fake f,string dir,string id,Scope scope=Scope.All)
    {
        return new BackupEngine(f,new Disk()).Backup(f.Scan(),dir,scope,Level.Standard,delegate{},none,false,id);
    }
    static void LiveLibrary()
    {
        var f=new Fake();
        var dir=Fresh();
        var scan=f.Scan();
        var engine=new BackupEngine(f,new Disk());
        var preview=engine.Preview(scan,dir,Scope.All,Level.Standard,false,null,none);
        f.Data.Add("Media/arrived",new byte[]{1,2});
        f.Data.Add("Backups/arrived",new byte[]{1});
        bool added=false;
        var result=engine.Backup(scan,dir,Scope.All,Level.Standard,(op,n,k,total)=>{
            if (op=="Copying" && !added) { f.Data.Add("Media/later",new byte[]{5}); added=true; }
        },none,false,null,preview);
        Check(result.Status=="Complete" && result.Items.Count==scan.Items.Count && result.Verified==scan.Items.Count &&
            result.DeferredMedia==2 && result.DeferredBackups==1,"new arrivals before and during copy deferred");
        using (var store=new ManifestStore(Root(f,dir),false))
        {
            Check(store.Latest.Changes().Contains("Media 2") && !File.Exists(store.Live("Media/arrived")),"deferred counts in history, no unconfirmed paths");
            store.Offline(store.Latest,none);
        }
        Check(Copy(f,dir).Bytes==4,"next scan includes new arrivals");
        dir=Fresh();
        f=new Fake();
        engine=new BackupEngine(f,new Disk());
        scan=f.Scan();
        preview=engine.Preview(scan,dir,Scope.All,Level.Full,false,null,none);
        f.Data[Fake.Pic]=new byte[]{9,8,7};
        f.Modified["Backups/settings"]=f.Time+10;
        result=engine.Backup(scan,dir,Scope.All,Level.Full,delegate{},none,false,null,preview);
        Check(result.Refreshed==2 && result.Bytes==14 && result.Planned==14 &&
            result.Items.Single(e=>e.Name=="Backups/settings").Time==f.Time+10,"pre-copy edits rechecked and space replanned");
        Check(File.ReadAllBytes(Files.Child(Root(f,dir),Fake.Pic)).SequenceEqual(f.Data[Fake.Pic]),"latest version of listed media copied");
        var altered=new Fake();
        var otherDir=Fresh();
        var otherEngine=new BackupEngine(altered,new Disk());
        var earlier=altered.Scan();
        var shown=otherEngine.Preview(earlier,otherDir,Scope.All,Level.Standard,false,null,none);
        altered.Data[Fake.Db][0]++;
        altered.Data[Fake.Pic]=new byte[]{7,8,9};
        Reject(()=>otherEngine.Backup(earlier,otherDir,Scope.All,Level.Standard,delegate{},none,false,null,shown),
            "media edit cannot mask a database hash change after confirmation");
        var limited=new Fake();
        otherDir=Fresh();
        var storage=new TestDisk {Space=Disk.Reserve+13};
        otherEngine=new BackupEngine(limited,storage);
        earlier=limited.Scan();
        shown=otherEngine.Preview(earlier,otherDir,Scope.All,Level.Standard,false,null,none);
        limited.Data[Fake.Pic]=new byte[]{7,8,9};
        Reject(()=>otherEngine.Backup(earlier,otherDir,Scope.All,Level.Standard,delegate{},none,false,null,shown),
            "new size must pass space check before copy");
        Check(limited.Transfers==0,"insufficient space after phone edits prevents transfers");
        bool edited=false;
        f.Data[Fake.Pic]=new byte[]{2,2,2,2};
        f.BeforeCopy=name=>{
            if(name==Fake.Pic && !edited)
            {
                edited=true;
                f.Data[name]=new byte[]{2,2,2,2,2};
                throw new IOException("source changed mid-transfer");
            }
        };
        result=Copy(f,dir,Level.Full);
        Check(edited && result.Refreshed==1 && result.Bytes==5,"bounded retry after a mid-transfer change");
        f.BeforeCopy=null;
        result=Copy(f,dir,Level.Full,(op,n,k,total)=>{
            if (op=="Rechecking inventory")
            {
                f.Data[Fake.Pic]=new byte[]{8,7,6,5,4};
                f.Modified[Fake.Pic]=f.Time+1;
            }
        });
        Check(result.Refreshed==1 && result.Skipped==10 && result.Bytes==5 && result.Verified==11,
            "changed skipped file recopied and reverified");
        using (var store=new ManifestStore(Root(f,dir),false))
        {
            store.Offline(store.Latest,none);
            foreach (var prior in store.Runs.Where(x=>x.Status=="Complete")) store.Offline(prior,none);
        }
        f=new Fake();
        dir=Fresh();
        result=Copy(f,dir,Level.Full,(op,n,k,total)=>{
            if (op=="Final inventory check" && f.Data[Fake.Pic].Length==2)
                f.Data[Fake.Pic]=new byte[]{1,2,3};
        });
        Check(result.Refreshed==1 && result.Verified==11 && result.Bytes==16 && result.Planned==16,
            "late update repaired without retransferring unchanged files");
        var good=result.Id;
        Reject(()=>Copy(f,dir,Level.Full,(op,n,k,total)=>{
            if (op=="Final inventory check") f.Data[Fake.Pic]=new byte[f.Data[Fake.Pic].Length+1];
        }),"continuously changing file blocks completion");
        using (var store=new ManifestStore(Root(f,dir),false))
        {
            Check(store.Latest.Id==good && store.Runs.Last().Status=="Failed","unstable attempt preserves previous success");
            store.Offline(store.Latest,none);
        }
        f=new Fake();
        scan=f.Scan();
        engine=new BackupEngine(f,new Disk());
        f.Data.Remove(Fake.Pic);
        Reject(()=>engine.Backup(scan,Fresh(),Scope.All,Level.Standard,delegate{},none),"missing confirmed file blocks publication");
        f=new Fake();
        Reject(()=>Copy(f,Fresh(),Level.Standard,(op,n,k,total)=>{
            if (op=="Rechecking inventory") f.Data["Databases/companion"]=new byte[]{1};
        }),"new database companion requires review");
        f=new Fake();
        Reject(()=>Copy(f,Fresh(),Level.Standard,(op,n,k,total)=>{
            if (op=="Final inventory check") f.Modified[Fake.Db]=f.Time+1;
        }),"changed current timestamp blocks publication");
        f=new Fake();
        dir=Fresh();
        var c=new CancellationTokenSource();
        Reject(()=>Copy(f,dir,Level.Standard,(op,n,k,total)=>{ if(op=="Copying" && k==3) c.Cancel(); },c.Token),"cancel before more files arrive");
        string id;
        using (var store=new ManifestStore(Root(f,dir),false)) id=store.Runs.Single().Id;
        f.Data.Add("Media/newer",new byte[]{2});
        int priorTransfers=f.Transfers;
        result=Resume(f,dir,id);
        Check(result.DeferredMedia==1 && result.Verified==11 && f.Transfers-priorTransfers<11,"resume keeps membership and reuses staged work after additions");
    }
    static void ResumeAfterRotation()
    {
        const string expired="Databases/msgstore-2026-01-01.db.crypt15";
        const string dated="Databases/msgstore-2026-01-08.db.crypt15";
        var f=new Fake();
        var dir=Fresh();
        var root=Root(f,dir);
        var engine=new BackupEngine(f,new Disk());
        Reject(()=>Copy(f,dir,Level.Standard,(op,n,k,total)=>{
            if (op=="Rechecking inventory") f.Lost=true;
        }),"disconnect after payloads staged");
        f.Lost=false;
        string id;
        using (var store=new ManifestStore(root,false)) id=store.Runs.Single().Id;
        string meta=Path.Combine(root,"Metadata");
        string manifest=Path.Combine(meta,id+".json");
        var original=File.ReadAllBytes(manifest);
        var expiredStage=Files.Child(Path.Combine(meta,id),expired);
        f.Data.Remove(expired);
        f.Data[dated]=f.Data[Fake.Db];
        f.Data[Fake.Db]=new byte[]{8,9,10};
        f.Modified[Fake.Db]=f.Time+100;
        f.Data["Databases/companion"]=new byte[]{42};
        f.Data["Media/new arrival"]=new byte[]{42};
        f.Transfers=0;
        var scan=f.Scan();
        var plan=engine.Preview(scan,dir,Scope.All,Level.Standard,false,id,none);
        Check(plan.Id==id && plan.Revision!=null && plan.ReusableFiles==9 && plan.ReusableBytes==9 &&
              plan.Planned==7 && plan.DeferredMedia==1,"rotation preview separates reusable stages and required transfers");
        Reject(()=>Resume(f,dir,id),"changed selection requires explicit reviewed preview");
        f.Data["Databases/another"]=new byte[]{9};
        Reject(()=>engine.Backup(scan,dir,Scope.All,Level.Standard,delegate{},none,false,id,plan),
            "second database change before resume still blocks");
        f.Data.Remove("Databases/another");
        f.Data[Fake.Db][0]++;
        Reject(()=>engine.Backup(scan,dir,Scope.All,Level.Standard,delegate{},none,false,id,plan),
            "phone hash change after review blocks revised resume");
        f.Data[Fake.Db][0]--;
        Check(File.ReadAllBytes(manifest).SequenceEqual(original) && File.Exists(expiredStage) &&
            Directory.GetDirectories(meta,"SetAside-*").Length==0 && f.Transfers==0,
            "declined or stale revision leaves interrupted manifest and staging intact");
        var copied=new List<string>();
        f.BeforeCopy=name=>copied.Add(name);
        var result=engine.Backup(scan,dir,Scope.All,Level.Standard,delegate{},none,false,id,plan);
        Check(result.Status=="Complete" && result.Id==id && result.Verified==12 && result.Bytes==7 &&
            copied.Count==3 && copied.Contains(Fake.Db) && copied.Contains(dated) && copied.Contains("Databases/companion"),
            "same run resumes rotated database set without retransferring media");
        var aside=Directory.GetDirectories(meta,"SetAside-*").Single();
        Check(File.ReadAllBytes(Files.Child(aside,expired)).SequenceEqual(new byte[]{1}) &&
            File.ReadAllBytes(Files.Child(aside,Fake.Db)).SequenceEqual(f.Data[dated]) &&
            File.ReadAllBytes(Path.Combine(aside,"attempt.json")).SequenceEqual(original),
            "superseded stages and former manifest kept outside the active stage");
        using (var store=new ManifestStore(root,false))
        {
            Check(store.Latest.Items.All(e=>e.Name!=expired && e.Name!="Media/new arrival") &&
                File.ReadAllBytes(store.Live(Fake.Db)).SequenceEqual(f.Data[Fake.Db]) &&
                File.ReadAllBytes(store.Live(Fake.Pic)).SequenceEqual(f.Data[Fake.Pic]) &&
                store.Offline(store.Latest,none).Contains("SHA-256"),"published evidence covers reviewed list only");
        }

        f=new Fake();
        dir=Fresh();
        root=Root(f,dir);
        engine=new BackupEngine(f,new Disk());
        var cancel=new CancellationTokenSource();
        Reject(()=>Copy(f,dir,Level.Full,(op,n,k,total)=>{
            if (op=="Rechecking inventory") cancel.Cancel();
        },cancel.Token),"prepare canceled Full run");
        using (var store=new ManifestStore(root,false)) id=store.Runs.Single().Id;
        f.Data.Remove("Backups/settings");
        f.Data[Fake.Pic][0]++;
        f.Data.Remove(Fake.Db);
        Reject(()=>engine.Preview(f.Scan(),dir,Scope.All,Level.Full,false,id,none),"missing required current still blocked");
        f.Data[Fake.Db]=new byte[]{1,2,3};
        scan=f.Scan();
        plan=engine.Preview(scan,dir,Scope.All,Level.Full,false,id,none);
        Check(plan.Revision!=null && plan.ReusableFiles==9 && plan.Planned==2,
            "missing file explicitly excluded and same-metadata media hash mismatch replanned");
        using (var store=new ManifestStore(root,false))
        {
            var prior=store.Runs.Single();
            prior.Failed++;
            store.Save(prior);
        }
        Reject(()=>engine.Backup(scan,dir,Scope.All,Level.Full,delegate{},none,false,id,plan),
            "stale resume preview cannot overwrite a newer attempt");
        plan=engine.Preview(scan,dir,Scope.All,Level.Full,false,id,none);
        f.Transfers=0;
        result=engine.Backup(scan,dir,Scope.All,Level.Full,delegate{},none,false,id,plan);
        Check(f.Transfers==1 && result.Items.Count==10 && result.Level==Level.Full &&
            File.ReadAllBytes(Files.Child(root,Fake.Pic)).SequenceEqual(f.Data[Fake.Pic]),
            "Full resume checks all hashes and repairs only damaged payload");

        // Fail between two set-aside moves. The old manifest must remain
        // authoritative and a second Resume must still find all stable files.
        f=new Fake();
        dir=Fresh();
        root=Root(f,dir);
        engine=new BackupEngine(f,new Disk());
        Reject(()=>Copy(f,dir,Level.Standard,(op,n,k,total)=>{
            if (op=="Rechecking inventory") f.Lost=true;
        }),"prepare interrupted set-aside test");
        f.Lost=false;
        using (var store=new ManifestStore(root,false)) id=store.Runs.Single().Id;
        meta=Path.Combine(root,"Metadata");
        manifest=Path.Combine(meta,id+".json");
        original=File.ReadAllBytes(manifest);
        f.Data.Remove(expired);
        f.Modified[Fake.Db]=f.Time+1;
        scan=f.Scan();
        plan=engine.Preview(scan,dir,Scope.All,Level.Standard,false,id,none);
        using (var locked=File.Open(Files.Child(Path.Combine(meta,id),Fake.Db),FileMode.Open,FileAccess.Read,FileShare.Read))
            Reject(()=>engine.Backup(scan,dir,Scope.All,Level.Standard,delegate{},none,false,id,plan),
                "locked obsolete stage blocks plan replacement");
        Check(File.ReadAllBytes(manifest).SequenceEqual(original) &&
            File.Exists(Files.Child(Directory.GetDirectories(meta,"SetAside-*").Single(),expired)),
            "interrupted move keeps old manifest and removed payload");
        plan=engine.Preview(scan,dir,Scope.All,Level.Standard,false,id,none);
        f.Transfers=0;
        result=engine.Backup(scan,dir,Scope.All,Level.Standard,delegate{},none,false,id,plan);
        Check(f.Transfers==1 && result.Skipped==9 && result.Status=="Complete",
            "second resume after interrupted move reuses unchanged stages");
    }
    static void Phase2()
    {
        var f=new Fake();
        var dir=Fresh();
        Run first=Copy(f,dir);
        string root=Root(f,dir);
        var app=f.Scan().App;
        using(var locked=new ManifestStore(root,false))
            Reject(()=>Copy(f,dir),"independent writer excluded");
        var ro=new TestDisk {ReadOnly=true};
        Reject(()=>new BackupEngine(f,ro).Backup(f.Scan(),dir,Scope.All,Level.Standard,delegate{},none),"read-only destination");
        var marker=Path.Combine(root,"Metadata","archive.json");
        var saved=Files.Read<Marker>(marker);
        using(var open=new ManifestStore(root,false))
        {
            Files.Save(marker,new Marker {Identity=saved.Identity,Archive=Guid.NewGuid().ToString("N")});
            Reject(open.CheckDestination,"removed or swapped destination");
            Files.Save(marker,saved);
        }
        var planned=new BackupEngine(f,new Disk()).Preview(f.Scan(),dir,Scope.All,Level.Standard,false,null,none);
        Check(planned.Planned==0 && app.Id.Length>0,"incremental space preview");
        var partial=new Fake();
        partial.Data.Remove(Fake.Db);
        var mediaOnly=new BackupEngine(partial,new Disk()).Backup(partial.Scan(),Fresh(),Scope.Media,Level.Basic,delegate{},none);
        Check(mediaOnly.Items.Count==2 && mediaOnly.Scope==Scope.Media && mediaOnly.Items.All(e=>e.Hash==null),"explicit media-only copy");
        var historical=new BackupEngine(partial,new Disk()).Backup(partial.Scan(),Fresh(),Scope.Historical,Level.Standard,delegate{},none);
        Check(historical.Items.Count==7 && historical.Scope==Scope.Historical,"explicit historical-only copy");
        int before=f.Transfers;
        var repeat=Copy(f,dir);
        Check(f.Transfers==before && repeat.Skipped==11 && repeat.Verified==11,"identical run, no transfer");
        f.Data.Add("Media/new",new byte[]{5});
        f.Data[Fake.Pic]=new byte[]{4,5,6};
        f.Data.Remove("Backups/settings");
        File.Delete(Files.Child(root,"Media/.hidden"));
        var next=Copy(f,dir);
        Check(f.Transfers-before==3 && next.Retained==1 && File.Exists(Files.Child(root,"Backups/settings")),"only add, change, repair - keep removed");
        using(var store=new ManifestStore(root,false))
        {
            Reject(()=>store.Offline(first,none),"missing previous version not masked by replacement");
            Check(File.ReadAllBytes(store.Resolve(first.Items.Single(e=>e.Name==Fake.Pic))).Length==2,"previous media preserved");
            Check(store.Offline(next,none).Contains("SHA-256"),"offline evidence labels");
        }
        const string dated="Databases/msgstore-2026-02-01.db.crypt15";
        f.Data.Add(dated,f.Data[Fake.Db]);
        f.Data[Fake.Db]=new byte[]{7,8,9};
        before=f.Transfers;
        var rotated=Copy(f,dir);
        using(var store=new ManifestStore(root,false))
        {
            var old=rotated.Items.Single(x=>x.Name==dated);
            Check(f.Transfers-before==1 && old.Reference==Fake.Db && old.Origin==first.Id,"rotation reuses previous current");
            Check(File.ReadAllBytes(store.Resolve(old)).SequenceEqual(f.Data[dated]) &&
              File.ReadAllBytes(store.Live(Fake.Db)).SequenceEqual(f.Data[Fake.Db]),"both names reconstructible");
            store.Offline(rotated,none);
        }
        var media=Files.Child(root,Fake.Pic);
        f.Data[Fake.Pic][0]++;
        Check(Copy(f,dir).Bytes==0,"Standard media metadata limitation");
        var full=Copy(f,dir,Level.Full);
        Check(full.Bytes==3 && File.ReadAllBytes(media)[0]==f.Data[Fake.Pic][0],"Full finds silent media change");
        var timestamp=File.GetLastWriteTimeUtc(media);
        File.WriteAllBytes(media,new byte[3]);
        File.SetLastWriteTimeUtc(media,timestamp);
        using(var store=new ManifestStore(root,false)) Reject(()=>store.Offline(full,none),"offline detects hash damage");
        Check(Copy(f,dir,Level.Full).Bytes==3,"recopy local tampering");
        before=f.Transfers;
        new BackupEngine(f,new Disk()).Backup(f.Scan(),dir,Scope.All,Level.Standard,delegate{},none,true);
        Check(f.Transfers-before==f.Data.Count,"forced transfer");
        foreach(string step in new[]{"before journal","after journal","before preserve","after preserve","before promote","after promote","before commit","after commit"})
        {
            f=new Fake();
            dir=Fresh();
            first=Copy(f,dir);
            root=Root(f,dir);
            f.Data[Fake.Db][0]++;
            f.Data.Add("Media/new",new byte[]{1});
            var engine=new BackupEngine(f,new Disk());
            engine.Step=point=>{ if(point==step) throw new IOException("injected termination"); };
            Reject(()=>engine.Backup(f.Scan(),dir,Scope.All,Level.Standard,delegate{},none),"interrupt "+step);
            string pending;
            using(var store=new ManifestStore(root,false))
            {
                store.Offline(first,none);
                store.Offline(store.Latest,none);
                Check((store.Latest.Id==first.Id)==(step!="after commit"),"durable state "+step);
                pending=store.Runs.Last().Id;
            }
            if (step!="after commit")
            {
                before=f.Transfers;
                Resume(f,dir,pending);
                Check(f.Transfers==before,"resume verified stage "+step);
            }
        }
        f=new Fake();
        dir=Fresh();
        var c=new CancellationTokenSource();
        Reject(()=>Copy(f,dir,Level.Standard,(op,n,k,total)=>{ if(op=="Copying" && k==3) c.Cancel(); },c.Token),"interrupt copy");
        root=Root(f,dir);
        string id;
        using(var store=new ManifestStore(root,false)) id=store.Runs.Single().Id;
        f.Phone.Serial="different";
        Reject(()=>Resume(f,dir,id),"wrong phone");
        f.Phone.Serial="synthetic";
        Reject(()=>Resume(f,dir,id,Scope.Media),"wrong scope");
        f.Time++;
        Reject(()=>Resume(f,dir,id),"stale resume");
        f.Time--;
        before=f.Transfers;
        using(var store=new ManifestStore(root,false))
        {
            var interrupted=store.Runs.Single();
            var damaged=store.Stage(interrupted,interrupted.Items.Single(x=>x.Current));
            File.WriteAllBytes(damaged,new byte[]{9,9,9});
        }
        new BackupEngine(f,new Disk()).Preview(f.Scan(),dir,Scope.All,Level.Standard,false,id,none);
        using(var store=new ManifestStore(root,false))
        {
            var interrupted=store.Runs.Single();
            Check(File.Exists(store.Stage(interrupted,interrupted.Items.Single(x=>x.Current))),"preview preserves suspect staging");
        }
        var resumed=Resume(f,dir,id);
        Check(f.Transfers-before<f.Data.Count && resumed.Status=="Complete","reuse canceled stage");
        string manifest=Path.Combine(root,"Metadata",id+".json");
        File.WriteAllText(manifest,File.ReadAllText(manifest).Replace("Complete","Canceled"));
        Reject(()=>Copy(f,dir),"checksum mismatch");
        File.WriteAllText(manifest,"{");
        Reject(()=>Copy(f,dir),"corrupt JSON");
        dir=Fresh();
        root=Root(f,dir);
        Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root,"other"),"test");
        Reject(()=>Copy(f,dir),"no merging unknown folders");
        Check(Files.Resolve(@"F:\App",Files.Portable(@"E:\App",@"E:\Data"))==@"F:\Data","same-drive letter change");
    }
    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length>0)
        {
            if (args[0]=="wait") Thread.Sleep(10000);
            if (args[0]=="error") return 3;
            if (args[0]=="flood") Console.Error.Write(new string('x',2000000));
            if (args[0]=="echo") { Console.OutputEncoding=new UTF8Encoding(false); Console.Write(args[1]); }
            return 0;
        }
        temp=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"USB test 汉 "+Guid.NewGuid().ToString("N").Substring(0,8))).FullName;
        try
        {
            SleepChecks();
            TransportAndUnits();
            Phase1();
            ShellFixture();
            InventoryRegression();
            Phase2();
            LiveLibrary();
            Growth();
            ResumeAfterRotation();
#if TRANSFER_TEST
            BatchChecks();
#endif
            Console.WriteLine("Passed "+passed+" checks");
            return 0;
        } catch(Exception e) { Console.Error.WriteLine(e); return 1; }
        finally { if (Path.GetDirectoryName(Path.GetFullPath(temp))==Path.GetTempPath().TrimEnd('\\') && Path.GetFileName(temp).StartsWith("USB test ")) Directory.Delete(@"\\?\"+temp,true); }
    }
}

