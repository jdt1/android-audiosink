using AudioSink;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Xml.Linq;

// Explicit opt-in. Uses only the supplied ADB device and direct LAN address.
// No emulator relay, ADB audio tunnel, global output change, or plaintext-key log.
internal static class PhysicalAcceptance
{
    public static async Task<int> Run(string[] args)
    {
        if (args.Length is < 5 or > 6 || !int.TryParse(args[3], out int seconds) || seconds < 30 ||
            seconds > 7200 || (args.Length == 6 && args[5] != "--save-pairing"))
            throw new ArgumentException("Usage: --physical adb-serial phone-ip seconds absolute-log-path [--save-pairing] (elevated)");
        string serial = args[1], address = args[2], log = Path.GetFullPath(args[4]);
        Directory.CreateDirectory(Path.GetDirectoryName(log)!);
        File.WriteAllText(log, "");
        void Log(string message) => File.AppendAllText(log, DateTime.UtcNow.ToString("O") + " " + message + "\n");
        void Require(bool condition, string message) { if (!condition) throw new Exception(message); Log("PASS " + message); }
        string Adb(params string[] arguments)
        {
            var start = new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Android", "Sdk", "platform-tools", "adb.exe"))
                { RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
            start.ArgumentList.Add("-s"); start.ArgumentList.Add(serial);
            foreach (var arg in arguments) start.ArgumentList.Add(arg);
            using var process = Process.Start(start)!;
            string output = process.StandardOutput.ReadToEnd(), error = process.StandardError.ReadToEnd();
            process.WaitForExit();
            if (process.ExitCode != 0) throw new Exception("ADB command failed: " + error);
            return output;
        }
        async Task Until(Func<bool> condition, int timeout, Func<string> error)
        {
            var end = DateTime.UtcNow.AddSeconds(timeout);
            while (DateTime.UtcNow < end) { if (condition()) return; await Task.Delay(200); }
            throw new Exception(error());
        }
        bool Exists(string id)
        {
            using var devices = new MMDeviceEnumerator();
            return devices.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active).Any(d => { using (d) return d.ID == id; });
        }
        string Ui()
        {
            Adb("shell", "uiautomator", "dump", "/sdcard/audiosink-acceptance.xml");
            return Adb("shell", "cat", "/sdcard/audiosink-acceptance.xml");
        }
        void Tap(string label)
        {
            XElement? node = null;
            for (int attempt = 0; attempt < 5 && node == null; attempt++) {
                node = XDocument.Parse(Ui()).Descendants("node").SingleOrDefault(n => (string?)n.Attribute("text") == label);
                if (node == null) Thread.Sleep(300);
            }
            if (node == null) throw new Exception("Phone control did not appear: " + label);
            var xy = Regex.Matches(node.Attribute("bounds")!.Value, "[0-9]+").Select(m => int.Parse(m.Value)).ToArray();
            Adb("shell", "input", "tap", ((xy[0] + xy[2]) / 2).ToString(), ((xy[1] + xy[3]) / 2).ToString());
        }
        void Wake()
        {
            Adb("shell", "input", "keyevent", "224");
            Adb("shell", "wm", "dismiss-keyguard");
            Adb("shell", "am", "start", "-n", "com.jdt1.audiosink/.MainActivity");
        }
        long sampledUnderruns = 0;
        long Sample(string phase,bool continuous=true)
        {
            string diagnostics = Adb("shell", "dumpsys", "activity", "service", "com.jdt1.audiosink/.ReceiverService");
            string counters = diagnostics.Split('\n').FirstOrDefault(line => line.Contains("AudioSink: running="))
                ?? throw new Exception("Receiver diagnostics unavailable");
            Log(phase + " " + counters.Trim());
            var rx = Regex.Match(counters, @"packets=([0-9]+)");
            var underruns = Regex.Match(counters, @"underruns=([0-9]+)");
            Require(underruns.Success, phase + " output-underrun counter available");
            sampledUnderruns = long.Parse(underruns.Groups[1].Value);
            Require(rx.Success && counters.Contains("rejected=0 ") && counters.Contains("playing=true "), phase + " authenticated audio without rejected packets");
            Require(counters.Contains("transport=TCP ") && Regex.IsMatch(counters,@"\bconnections=1\b"), phase + " single reliable TCP connection");
            if(continuous) foreach(string metric in new[]{"lost","late","trimmed","rebuffers"})
                Require(counters.Contains(metric+"=0 "),phase+" no "+metric);
            return long.Parse(rx.Groups[1].Value);
        }
        using var mutex = new Mutex(false, "Global\\JdtAudioSinkManager");
        bool held;
        try { held = mutex.WaitOne(0); } catch (AbandonedMutexException) { held = true; }
        if (!held) { Log("FAIL Quit the Windows patchbay before running acceptance."); return 1; }
        // Mutex ownership is thread-affine; release before awaited work. The operator must
        // keep the production manager closed for this explicitly invoked test.
        mutex.ReleaseMutex();
        try
        {
            PhoneEndpoint.CleanupOrphans();
            Log("Physical LAN acceptance; synthetic quiet stereo audio, not listening-quality verification.");
            Adb("shell", "am", "force-stop", "com.jdt1.audiosink");
            Wake();
            Tap("Start listening");
            await Task.Delay(1000);
            var prefs = XDocument.Parse(Adb("shell", "run-as", "com.jdt1.audiosink", "cat", "shared_prefs/pairing.xml"));
            string key = prefs.Descendants("string").Single(n => (string?)n.Attribute("name") == "key").Value;
            ReceiverIdentity? identity = null;
            for (int i = 0; i < 8 && identity?.Ready != true; i++) {
                identity = await PhonePresence.Check(address, 40100, key, CancellationToken.None); await Task.Delay(300);
            }
            Require(identity?.Ready == true, "physical receiver authenticated and audio-ready over LAN");
            string wrongKey = (key[0] == '0' ? "1" : "0") + key[1..];
            Require(await PhonePresence.Check(address, 40100, wrongKey, CancellationToken.None) == null, "wrong key rejected");
            var pairing = Pairing.Create(identity!, "Galaxy A32", address, 40100, key);
            Require(pairing.Key == key && !System.Text.Json.JsonSerializer.Serialize(pairing).Contains(key), "DPAPI-protected pairing");
            var defaults = new Dictionary<Role, string>();
            using (var devices = new MMDeviceEnumerator()) foreach (var role in new[] { Role.Console, Role.Multimedia, Role.Communications }) {
                using var device = devices.GetDefaultAudioEndpoint(DataFlow.Render, role); defaults[role] = device.ID;
            }
            await using (var session = new PhoneSession(pairing))
            {
                session.Start();
                await Until(() => session.Connected, 30, () => "Connect failed: " + session.Status);
                using (var devices = new MMDeviceEnumerator()) foreach (var saved in defaults) {
                    using var device = devices.GetDefaultAudioEndpoint(DataFlow.Render, saved.Key);
                    Require(device.ID == saved.Value, "Windows default preserved: " + saved.Key);
                }
                using (var devices = new MMDeviceEnumerator())
                using (var device = devices.GetDevice(session.OutputId!))
                using (var output = new WasapiOut(device, AudioClientShareMode.Shared, true, 40))
                {
                    Require(device.FriendlyName.StartsWith("Audio Sink - Galaxy A32"), "named Windows output");
                    output.Init(new SignalGenerator(48000, 2) { Frequency = 440, Gain = .015 }.ToWaveProvider16());
                    output.Play(); await Task.Delay(8000);
                    long initial = Sample("initial");
                    long initialUnderruns = sampledUnderruns;
                    Require(initialUnderruns==0,"no initial output underruns");
                    Require(initial >= 1000, "at least 1000 packets through production WASAPI and PhoneSession");
                    Adb("shell", "input", "keyevent", "223");
                    await Task.Delay(3000);
                    string power = Adb("shell", "dumpsys", "power");
                    Require(Regex.IsMatch(power, @"mWakefulness=(Asleep|Dozing)"), "phone screen off");
                    Require(power.Contains("audiosink:playback"), "playback wake lock held while screen off");
                    for (int elapsed = 0; elapsed < seconds; elapsed += 10) {
                        await Task.Delay(TimeSpan.FromSeconds(Math.Min(10, seconds - elapsed)));
                        Require(session.Connected && !session.Statistics.StartsWith("Send failed"), "stream active at " + Math.Min(elapsed + 10, seconds) + " seconds");
                        if (elapsed % 60 == 0) {
                            Log("sender " + session.Statistics);
                            string diagnostics = Adb("shell", "dumpsys", "activity", "service", "com.jdt1.audiosink/.ReceiverService");
                            string? counters = diagnostics.Split('\n').FirstOrDefault(line => line.Contains("AudioSink: running="));
                            Require(counters != null, "screen-off receiver diagnostics available");
                            Log(counters!.Trim());
                            var underruns = Regex.Match(counters, @"underruns=([0-9]+)");
                            Require(underruns.Success && long.Parse(underruns.Groups[1].Value) == initialUnderruns,
                                "no new output underruns at " + Math.Min(elapsed + 10, seconds) + " seconds");
                            foreach(string metric in new[]{"lost","late","trimmed","rebuffers"})
                                Require(counters.Contains(metric+"=0 "),"no "+metric+" during continuous reliable music");
                            Require(counters.Contains("transport=TCP ") && Regex.IsMatch(counters,@"\bconnections=1\b"),"no hidden transport reconnects");
                        }
                    }
                    Wake(); await Task.Delay(1500);
                    long final = Sample("after screen-off stream");
                    Require(final - initial >= seconds * 190L, "sustained packet delivery across screen-off interval");
                    Require(sampledUnderruns == initialUnderruns, "no new output underruns during uninterrupted screen-off audio");
                    Log("sender final " + session.Statistics);
                    output.Stop(); await Task.Delay(4000); output.Play(); await Task.Delay(6000);
                    Require(Sample("silence/resume",false) > final + 600, "audio resumes after silence");
                    output.Stop();
                }
                for (int cycle = 1; cycle <= 3; cycle++) {
                    string previous = session.OutputId!;
                    var elapsed = Stopwatch.StartNew(); Tap("Stop listening");
                    await Until(() => !session.Connected && !Exists(previous), 10, () => "Offline output remained visible");
                    Log("PASS receiver stop removed output; cycle " + cycle + "; including UI control " + elapsed.Elapsed.TotalSeconds.ToString("F1") + " seconds");
                    Tap("Start listening");
                    await Until(() => session.Connected, 30, () => "Reconnect failed: " + session.Status);
                    Require(true, "automatic reconnect cycle " + cycle);
                }
                string last = session.OutputId!;
                await session.DisposeAsync();
                await Until(() => !Exists(last), 8, () => "Explicit disconnect failed to remove output");
                Require(true, "explicit disconnect removed output");
            }
            if (args.Length == 6) {
                var saved = PairingStore.Load(); saved.RemoveAll(p => p.Id == pairing.Id); saved.Add(pairing); PairingStore.Save(saved);
                Require(PairingStore.Load().Any(p => p.Id == pairing.Id && p.Key == key), "saved pairing ready for production app");
            }
            Log("ALL PASS"); return 0;
        }
        catch (Exception e) { Log("FAIL " + e); return 1; }
        finally { PhoneEndpoint.CleanupOrphans(); }
    }
}
