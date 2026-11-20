using System.Diagnostics;
using System.Security.Principal;
namespace AudioSink;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        if (!new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator)) {
            try {Process.Start(new ProcessStartInfo(Environment.ProcessPath!){UseShellExecute=true,Verb="runas"});}
            catch(System.ComponentModel.Win32Exception) {MessageBox.Show("Windows administrator permission is needed to create and remove phone audio outputs.","Audio Sink");}
            return;
        }
        if(args.Length==3 && args[0]=="--watchdog") {Watchdog(args[1],args[2]);return;}
        using var single=new Mutex(false,"Global\\JdtAudioSinkManager");
        bool held;
        try {held=single.WaitOne(0);}catch(AbandonedMutexException){held=true;}
        if(!held){MessageBox.Show("Audio Sink is already running. Open it from the system tray.");return;}
        ApplicationConfiguration.Initialize();
        try {
            PhoneEndpoint.CleanupOrphans();
            using var current=Process.GetCurrentProcess();
            var start=new ProcessStartInfo(Environment.ProcessPath!){UseShellExecute=true,WindowStyle=ProcessWindowStyle.Hidden};
            start.ArgumentList.Add("--watchdog");start.ArgumentList.Add(current.Id.ToString());start.ArgumentList.Add(current.StartTime.ToUniversalTime().Ticks.ToString());
            Process.Start(start)?.Dispose();
            Application.Run(new MainForm());
        } catch(Exception ex){MessageBox.Show(ex.Message,"Audio Sink");}
        finally {try{PhoneEndpoint.CleanupOrphans();}finally{single.ReleaseMutex();}}
    }
    private static void Watchdog(string pid,string ticks) {
        if(!int.TryParse(pid,out int id)||!long.TryParse(ticks,out long started))return;
        try {using var parent=Process.GetProcessById(id);if(parent.StartTime.ToUniversalTime().Ticks!=started)return;parent.WaitForExit();}catch(ArgumentException){}
        using var single=new Mutex(false,"Global\\JdtAudioSinkManager");bool held;
        try{held=single.WaitOne(0);}catch(AbandonedMutexException){held=true;}
        if(!held)return; // A replacement manager already owns cleanup and live devices.
        try{PhoneEndpoint.CleanupOrphans();}catch(Exception ex){
            string folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"JDT","AudioSink");Directory.CreateDirectory(folder);File.WriteAllText(Path.Combine(folder,"cleanup-error.txt"),ex.Message);
        }finally{single.ReleaseMutex();}
    }
}
