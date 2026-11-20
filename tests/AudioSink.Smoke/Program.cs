using AudioSink;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Buffers.Binary;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

class Smoke
{
    private const string TestKey = "000102030405060708090a0b0c0d0e0f";
    [STAThread]
    static int Main(string[] args)
    {
        try { return Run(args).GetAwaiter().GetResult(); }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
    }
    static async Task<int> Run(string[] args)
    {
        if (args.Length == 0 || args[0] == "--list")
        { foreach(var s in AudioSender.Sources()) Console.WriteLine(s.Name); return 0; }
        if (args[0] == "--screenshot")
        {
            ApplicationConfiguration.Initialize();
            using var form = new MainForm(false); form.StartPosition=FormStartPosition.Manual; form.Location=new Point(-32000,-32000); form.ShowInTaskbar=false; form.Show(); Application.DoEvents();
            using var bitmap = new Bitmap(form.Width,form.Height); form.DrawToBitmap(bitmap,new Rectangle(0,0,form.Width,form.Height));
            bitmap.Save(args[1],System.Drawing.Imaging.ImageFormat.Png); form.Close(); return 0;
        }
        if (args[0] is "--tone" or "--monitor-tone")
        {
            using var socket = new UdpClient(); socket.Connect(args[1],40100);
            using var codec = new PacketCodec(args[2] == "-" ? Environment.GetEnvironmentVariable("AUDIOSINK_TEST_KEY") ?? throw new ArgumentException("Set AUDIOSINK_TEST_KEY") : args[2]);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            int frames = int.Parse(args[3]) * 200; long sample=0;
            for (int packet=0;packet<frames;packet++)
            {
                var pcm=new byte[960];
                for (int i=0;i<240;i++) {
                    double time=sample++/48000.0;
                    bool envelope=args[0]=="--monitor-tone";
                    double left=envelope ? 0.15+0.85*Math.Pow(Math.Sin(time*Math.PI*1.7),4) : 1;
                    double right=envelope ? 0.15+0.85*Math.Pow(Math.Sin(time*Math.PI*2.3+0.8),4) : 1;
                    BinaryPrimitives.WriteInt16LittleEndian(pcm.AsSpan(i*4,2),(short)(Math.Sin(time*2*Math.PI*440)*1000*left));
                    BinaryPrimitives.WriteInt16LittleEndian(pcm.AsSpan(i*4+2,2),(short)(Math.Sin(time*2*Math.PI*(envelope?660:440))*1000*right));
                }
                await socket.SendAsync(codec.Encode(pcm));
                // Windows timer granularity may exceed 5 ms. Catch up to elapsed time
                // instead of lowering the sample rate by waiting one timer tick per packet.
                while (clock.Elapsed.TotalMilliseconds < (packet+1)*5) await Task.Delay(1);
            }
            Console.WriteLine($"Sent {frames} authenticated stereo packets."); return 0;
        }
        if (args[0] == "--capture-smoke")
        {
            string match = args.Length > 1 ? args[1] : "Steam Streaming Speakers";
            var source = AudioSender.Sources().First(s => s.Loopback && s.Name.Contains(match,StringComparison.OrdinalIgnoreCase));
            using var sink = new UdpClient(new IPEndPoint(IPAddress.Loopback,40100));
            await using var sender = new AudioSender(); sender.Start(source,"127.0.0.1",TestKey,reliable:false);
            using var enumerator = new MMDeviceEnumerator(); using var device=enumerator.GetDevice(source.Id);
            using var output = new WasapiOut(device,AudioClientShareMode.Shared,false,40);
            var signal=new SignalGenerator(48000,2) { Gain=0.03, Frequency=440, Type=SignalGeneratorType.Sin };
            output.Init(signal.ToWaveProvider()); output.Play();
            using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(5));
            using var aes = new AesGcm(Convert.FromHexString(TestKey),16);
            int count=0, audible=0; uint? previous=null;
            while(count<300)
            {
                var received=await sink.ReceiveAsync(timeout.Token); var p=received.Buffer;
                if(p.Length!=992) throw new Exception("Unexpected packet size");
                var pcm=new byte[960]; aes.Decrypt(p.AsSpan(4,12),p.AsSpan(16,960),p.AsSpan(976,16),pcm,p.AsSpan(0,16));
                uint seq=BinaryPrimitives.ReadUInt32BigEndian(p.AsSpan(12,4));
                if(previous.HasValue && seq!=previous.Value+1) throw new Exception("Packet sequence gap");
                previous=seq; if(pcm.Any(b=>b!=0)) audible++; count++;
            }
            output.Stop(); if(audible<100 || sender.Error!=null) throw new Exception("No sustained audio captured: "+sender.Status);
            Console.WriteLine($"PASS: WASAPI render -> loopback -> encrypted UDP -> decryption: {count} packets, {audible} non-silent. Source: {source.Name}"); return 0;
        }
        if (args[0] == "--play-output")
        {
            if (args.Length is < 3 or > 4 || !int.TryParse(args[2],out int seconds) || seconds is < 1 or > 7200)
                throw new ArgumentException("Use --play-output output-name seconds [frequency-hz]");
            var source=AudioSender.Sources().Single(s=>s.Loopback && s.Name.Contains(args[1],StringComparison.OrdinalIgnoreCase));
            using var enumerator=new MMDeviceEnumerator(); using var device=enumerator.GetDevice(source.Id);
            using var output=new WasapiOut(device,AudioClientShareMode.Shared,true,40);
            double frequency=args.Length==4?double.Parse(args[3],System.Globalization.CultureInfo.InvariantCulture):440;
            if(!double.IsFinite(frequency)||frequency<20||frequency>20000)throw new ArgumentException("Frequency must be 20 to 20000 Hz.");
            output.Init(new SignalGenerator(48000,2){Gain=.015,Frequency=frequency}.ToWaveProvider16());
            output.Play(); Console.WriteLine("Playing quiet test audio to "+source.Name);
            await Task.Delay(TimeSpan.FromSeconds(seconds)); output.Stop();
            Console.WriteLine("Playback finished. This helper does not capture or send network audio.");return 0;
        }
        if (args[0] == "--stream-smoke")
        {
            string key=Environment.GetEnvironmentVariable("AUDIOSINK_TEST_KEY") ?? throw new ArgumentException("Set AUDIOSINK_TEST_KEY");
            string match=args.Length>3 ? args[3] : "Steam Streaming Speakers";
            var source=AudioSender.Sources().First(s=>s.Loopback && s.Name.Contains(match,StringComparison.OrdinalIgnoreCase));
            await using var sender=new AudioSender(); sender.Start(source,args[1],key);
            using var enumerator=new MMDeviceEnumerator(); using var device=enumerator.GetDevice(source.Id);
            using var output=new WasapiOut(device,AudioClientShareMode.Shared,false,40);
            var signal=new SignalGenerator(48000,2) { Gain=0.05, Frequency=440, Type=SignalGeneratorType.Sin };
            output.Init(signal.ToWaveProvider()); output.Play();
            Console.WriteLine("Playing a quiet 440 Hz tone through "+source.Name+" to the receiver. This does not confirm audible output.");
            for(int seconds=0;seconds<int.Parse(args[2]);seconds++) {
                await Task.Delay(1000);
                if(sender.Error!=null) throw new Exception(sender.Error);
                if(seconds%10==9) Console.WriteLine(sender.Status);
            }
            output.Stop(); Console.WriteLine("Finished. "+sender.Status); return 0;
        }
        throw new ArgumentException("Use --list, --play-output output-name seconds [frequency-hz], --capture-smoke [output name], --stream-smoke host seconds [output name], --tone/--monitor-tone host key-or-dash seconds, or --screenshot path.");
    }
}
