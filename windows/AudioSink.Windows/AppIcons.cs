namespace AudioSink;

internal static class AppIcons
{
    public static Icon Load(string name,Size? size=null)
    {
        using var stream=typeof(AppIcons).Assembly.GetManifestResourceStream("AudioSink."+name)
            ?? throw new InvalidOperationException("Missing app icon: "+name);
        using var icon=size is {} requested ? new Icon(stream,requested) : new Icon(stream);
        return (Icon)icon.Clone();
    }
}
