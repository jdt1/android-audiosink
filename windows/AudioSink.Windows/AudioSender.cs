using System.Net;
using System.Net.Sockets;
using System.Threading.Channels;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace AudioSink;

public sealed record AudioSource(string Id, string Name, bool Loopback)
{
    public override string ToString() => Name;
}

public sealed class AudioSender : IAsyncDisposable
{
    // NAudio's default loopback polls a 100 ms buffer every ~50 ms. Use Windows
    // audio events so 5 ms network packets are not released in large polling bursts.
    private sealed class EventLoopbackCapture(MMDevice device) : WasapiCapture(device,true,20)
    {
        protected override AudioClientStreamFlags GetAudioClientStreamFlags() =>
            AudioClientStreamFlags.Loopback | base.GetAudioClientStreamFlags();
    }
    private WasapiCapture? capture;
    private MMDevice? device;
    private UdpClient? udp;
    private PacketCodec? codec;
    private Task? sender;
    private readonly CancellationTokenSource cancel = new();
    private readonly Channel<byte[]> queue;
    private readonly byte[] pending = new byte[PacketCodec.PcmBytes];
    private int pendingCount;
    private long sent, dropped;
    private volatile string? error;
    public string Status => error ?? $"Sending: {Interlocked.Read(ref sent):N0} packets | queue drops: {Interlocked.Read(ref dropped)}. Receiver status is shown on Android.";
    public string? Error => error;

    public AudioSender() => queue = Channel.CreateBounded<byte[]>(new BoundedChannelOptions(24)
    { SingleReader = true, SingleWriter = true, FullMode = BoundedChannelFullMode.DropOldest }, _ => Interlocked.Increment(ref dropped));

    public static List<AudioSource> Sources()
    {
        using var enumerator = new MMDeviceEnumerator();
        var result = new List<AudioSource>();
        foreach (var dev in enumerator.EnumerateAudioEndPoints(DataFlow.Capture,DeviceState.Active))
        {
            using (dev) result.Add(new(dev.ID,"Input: " + dev.FriendlyName,false));
        }
        foreach (var dev in enumerator.EnumerateAudioEndPoints(DataFlow.Render,DeviceState.Active))
        {
            using (dev) result.Add(new(dev.ID,"Mirror output: " + dev.FriendlyName,true));
        }
        return result.OrderBy(x => x.Loopback).ThenByDescending(x => x.Name.Contains("Virtual Cable",StringComparison.OrdinalIgnoreCase) || x.Name.Contains("CABLE Output",StringComparison.OrdinalIgnoreCase)).ToList();
    }
    public void Start(AudioSource source,string host,string key,int port=40100)
    {
        if (!IPAddress.TryParse(host,out var ip) || ip.AddressFamily != AddressFamily.InterNetwork || ip.Equals(IPAddress.Any) || ip.Equals(IPAddress.Broadcast) || ip.GetAddressBytes()[0] >= 224)
            throw new ArgumentException("Enter the phone's IPv4 address shown in Audio Sink.");
        codec = new PacketCodec(key);
        if (port is < 1 or > 65535) throw new ArgumentException("Invalid audio port.");
        udp = new UdpClient(AddressFamily.InterNetwork); udp.Client.SendBufferSize = 32768; udp.Connect(ip,port);
        using var enumerator = new MMDeviceEnumerator(); device = enumerator.GetDevice(source.Id);
        capture = source.Loopback ? new EventLoopbackCapture(device) : new WasapiCapture(device,false,20);
        capture.WaveFormat = new WaveFormat(48000,16,2);
        capture.DataAvailable += OnData;
        capture.RecordingStopped += (_,args) => {
            if (!cancel.IsCancellationRequested) error = args.Exception?.Message ?? "Audio source stopped. Stop and start again to reconnect.";
            queue.Writer.TryComplete(args.Exception);
        };
        sender = Task.Run(SendLoop);
        capture.StartRecording();
    }
    private void OnData(object? sender,WaveInEventArgs args)
    {
        if (cancel.IsCancellationRequested) return;
        try
        {
            int offset = 0;
            while (offset < args.BytesRecorded)
            {
                int count = Math.Min(pending.Length-pendingCount,args.BytesRecorded-offset);
                Array.Copy(args.Buffer,offset,pending,pendingCount,count); pendingCount += count; offset += count;
                if (pendingCount == pending.Length) { queue.Writer.TryWrite(codec!.Encode(pending)); pendingCount = 0; }
            }
        }
        catch (Exception ex) { error = ex.Message; queue.Writer.TryComplete(ex); }
    }
    private async Task SendLoop()
    {
        try
        {
            await foreach (var packet in queue.Reader.ReadAllAsync(cancel.Token))
            {
                await udp!.SendAsync(packet,cancel.Token); Interlocked.Increment(ref sent);
            }
        }
        catch (OperationCanceledException) {}
        catch (Exception ex) { error = "Send failed: " + ex.Message; }
    }
    public async ValueTask DisposeAsync()
    {
        await cancel.CancelAsync();
        if (capture != null) { capture.DataAvailable -= OnData; capture.StopRecording(); capture.Dispose(); }
        queue.Writer.TryComplete();
        if (sender != null) await sender;
        udp?.Dispose(); codec?.Dispose(); device?.Dispose(); cancel.Dispose();
    }
}
