using AudioSink;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using System.Diagnostics;
using System.Xml.Linq;
using System.Text.RegularExpressions;

if (args.Length > 0 && args[0] == "--physical") {
    Environment.ExitCode = await PhysicalAcceptance.Run(args);
    return;
}

// Separate process-death test. Its endpoint must be removed by the production watchdog.
if(args.Length==3 && args[0]=="--crash-probe") {
    using var endpoint=await PhoneEndpoint.Create(Guid.Parse("dc6554b1-4197-4c77-8dc6-7767f58af103"),"Crash test",CancellationToken.None);
    File.WriteAllText(args[1],endpoint.Id);
    using var current=Process.GetCurrentProcess();
    var watchdog=new ProcessStartInfo(args[2]){UseShellExecute=true,WindowStyle=ProcessWindowStyle.Hidden};
    watchdog.ArgumentList.Add("--watchdog");watchdog.ArgumentList.Add(current.Id.ToString());watchdog.ArgumentList.Add(current.StartTime.ToUniversalTime().Ticks.ToString());
    Process.Start(watchdog)?.Dispose();
    current.Kill();return;
}
// Explicit opt-in: creates temporary audio devices on Windows and touches ONLY our isolated emulator.
if(args.Length!=2 || args[0]!="--emulator-5582")throw new ArgumentException("Usage: --emulator-5582 absolute-log-path (run elevated)");
string log=args[1];File.WriteAllText(log,"");
using var relay=new EmulatorRelay();
void Log(string text){File.AppendAllText(log,DateTime.UtcNow.ToString("O")+" "+text+"\n");}
void Require(bool value,string why){if(!value)throw new Exception(why);Log("PASS "+why);}
string Adb(params string[] arguments){var p=new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Android","Sdk","platform-tools","adb.exe")){RedirectStandardOutput=true,RedirectStandardError=true,CreateNoWindow=true};p.ArgumentList.Add("-s");p.ArgumentList.Add("emulator-5582");foreach(var a in arguments)p.ArgumentList.Add(a);using var proc=Process.Start(p)!;string output=proc.StandardOutput.ReadToEnd();string error=proc.StandardError.ReadToEnd();proc.WaitForExit();if(proc.ExitCode!=0)throw new Exception("Emulator command failed: "+error);return output;}
async Task Until(Func<bool> predicate,int seconds,string failure){var end=DateTime.UtcNow.AddSeconds(seconds);while(DateTime.UtcNow<end){if(predicate())return;await Task.Delay(200);}throw new Exception(failure);}
bool Exists(string id){using var e=new MMDeviceEnumerator();return e.EnumerateAudioEndPoints(DataFlow.Render,DeviceState.Active).Any(d=>{using(d)return d.ID==id;});}
string Ui(){Adb("shell","uiautomator","dump","/sdcard/audiosink-test.xml");return Adb("shell","cat","/sdcard/audiosink-test.xml");}
void Tap(string text){var doc=XDocument.Parse(Ui());var node=doc.Descendants("node").First(n=>(string?)n.Attribute("text")==text);var coords=Regex.Matches(node.Attribute("bounds")!.Value,"[0-9]+").Select(m=>int.Parse(m.Value)).ToArray();Adb("shell","input","tap",((coords[0]+coords[2])/2).ToString(),((coords[1]+coords[3])/2).ToString());}
try {
    PhoneEndpoint.CleanupOrphans();
    string defaultBefore;using(var devices=new MMDeviceEnumerator())using(var current=devices.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia))defaultBefore=current.ID;
    string aId,bId;
    using(var a=await PhoneEndpoint.Create(Guid.Parse("dc6554b1-4197-4c77-8dc6-7767f58af101"),"Test A",CancellationToken.None))
    using(var b=await PhoneEndpoint.Create(Guid.Parse("dc6554b1-4197-4c77-8dc6-7767f58af102"),"Test B",CancellationToken.None)) {
        aId=a.Id;bId=b.Id;Require(a.Id!=b.Id,"two independent Windows endpoints");
        using var e=new MMDeviceEnumerator();using var da=e.GetDevice(a.Id);using var db=e.GetDevice(b.Id);
        using(var current=e.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia))Require(current.ID==defaultBefore,"existing Windows default output preserved");
        Log("output names: "+da.FriendlyName+" / "+db.FriendlyName);
        Require(da.FriendlyName.StartsWith("Audio Sink - Test A")&&db.FriendlyName.StartsWith("Audio Sink - Test B"),"per-phone output names");
        long bytes=0;using var capture=new WasapiLoopbackCapture(da){WaveFormat=new WaveFormat(48000,16,2)};capture.DataAvailable+=(_,data)=>{if(data.Buffer.Take(data.BytesRecorded).Any(x=>x!=0))Interlocked.Add(ref bytes,data.BytesRecorded);};capture.StartRecording();
        using var output=new WasapiOut(da,AudioClientShareMode.Shared,true,40);output.Init(new SignalGenerator(48000,2){Frequency=440,Gain=.025}.ToWaveProvider16());output.Play();
        await Until(()=>Interlocked.Read(ref bytes)>48000,8,"WASAPI loopback produced no audio");Require(true,"ordinary WASAPI playback is captured as 48 kHz stereo PCM");output.Stop();capture.StopRecording();
    }
    await Until(()=>!Exists(aId)&&!Exists(bId),8,"temporary endpoints did not disappear");Require(true,"both outputs removed after disposal");
    Adb("shell","am","force-stop","com.jdt1.audiosink");Adb("shell","am","start","-n","com.jdt1.audiosink/.MainActivity");Tap("Start listening");
    await Task.Delay(800); // SharedPreferences.apply writes asynchronously on first launch.
    var prefs=XDocument.Parse(Adb("shell","run-as","com.jdt1.audiosink","cat","shared_prefs/pairing.xml"));string key=prefs.Descendants("string").Single(n=>(string?)n.Attribute("name")=="key").Value;
    ReceiverIdentity? phone=null;for(int i=0;i<6&&phone==null;i++){phone=await PhonePresence.Check("127.0.0.1",40103,key,CancellationToken.None);await Task.Delay(300);}
    Require(phone?.Ready==true,"real Android emulator authenticated and audio-ready");
    Require(await PhonePresence.Check("127.0.0.1",40103,new string('0',32),CancellationToken.None)==null,"wrong pairing key receives no authenticated reply");
    var pairing=Pairing.Create(phone!,"Emulator","127.0.0.1",40103,key) with {Reliable=false};Require(pairing.Key==key&&!System.Text.Json.JsonSerializer.Serialize(pairing).Contains(key),"pairing key protected with Windows DPAPI and excluded from JSON");
    await using(var session=new PhoneSession(pairing)) {
        session.Start();await Until(()=>session.Connected,25,"session failed: "+session.Status);string first=session.OutputId!;Log("STREAMING "+first);
        using(var e=new MMDeviceEnumerator())using(var device=e.GetDevice(first))using(var output=new WasapiOut(device,AudioClientShareMode.Shared,true,40)) {
            output.Init(new SignalGenerator(48000,2){Frequency=440,Gain=.025}.ToWaveProvider16());output.Play();await Task.Delay(8000);
            Log("sender "+session.Statistics);string ui=Ui();File.WriteAllText(Path.ChangeExtension(log,"receiver.xml"),ui);
            var received=Regex.Match(ui,@"RX ([0-9,]+)");Require(received.Success&&long.Parse(received.Groups[1].Value.Replace(",",""))>=1000&&ui.Contains("REJECT 0"),"Android accepted at least 1000 audio packets without authentication rejects");output.Stop();
        }
        Adb("shell","am","force-stop","com.jdt1.audiosink");await Until(()=>!Exists(first)&&!session.Connected,8,"output stayed visible after receiver stopped");Require(true,"offline receiver removes output within 8 seconds");
        Adb("shell","am","start","-n","com.jdt1.audiosink/.MainActivity");Tap("Start listening");await Until(()=>session.Connected,25,"receiver did not reconnect: "+session.Status);Require(true,"saved phone reconnects and recreates output");
        first=session.OutputId!;await session.DisposeAsync();await Until(()=>!Exists(first),8,"disconnect did not remove output");Require(true,"explicit disconnect removes output");
    }
    Log("ALL PASS");
}catch(Exception ex){Log("FAIL "+ex);Environment.ExitCode=1;}
finally{PhoneEndpoint.CleanupOrphans();}
