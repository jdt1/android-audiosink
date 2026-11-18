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
            using var form = new MainForm(); form.StartPosition=FormStartPosition.Manual; form.Location=new Point(-32000,-32000); form.ShowInTaskbar=false; form.Show(); Application.DoEvents();
            using var bitmap = new Bitmap(form.Width,form.Height); form.DrawToBitmap(bitmap,new Rectangle(0,0,form.Width,form.Height));
            bitmap.Save(args[1],System.Drawing.Imaging.ImageFormat.Png); form.Close(); return 0;
        }
        if (args[0] == "--tone")
        {
            using var socket = new UdpClient(); socket.Connect(args[1],40100);
            using var codec = new PacketCodec(args[2]);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            int frames = int.Parse(args[3]) * 200; long sample=0;
            for (int packet=0;packet<frames;packet++)
            {
                var pcm=new byte[960];
                for (int i=0;i<240;i++) {
                    short value=(short)(Math.Sin(sample++ * 2 * Math.PI * 440 / 48000) * 1000);
                    BinaryPrimitives.WriteInt16LittleEndian(pcm.AsSpan(i*4,2),value);
                    BinaryPrimitives.WriteInt16LittleEndian(pcm.AsSpan(i*4+2,2),value);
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
            await using var sender = new AudioSender(); sender.Start(source,"127.0.0.1",TestKey);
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
        throw new ArgumentException("Use --list, --capture-smoke [output name], --tone host key seconds, or --screenshot path.");
    }
}
