using System.Diagnostics;
using System.IO;
using System.Security;
using System.Security.Principal;
using System.Text;
using System.Xml.Linq;
using Microsoft.Win32;

namespace ObakaSoundbar.App.Shell;

/// <summary>
/// Start with Windows via a Task Scheduler task for the current user (no admin rights needed).
/// The task starts the app a few seconds after logon, when the taskbar is ready; the Run key
/// used before started it so early that the widget sometimes did not make it into the taskbar.
/// </summary>
internal static class Autostart
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string RunValue = "ObakaSoundbar";
    const string Delay = "PT10S";

    /// <summary>One task per Windows user: task names are machine-wide.</summary>
    static string TaskName => $"Obaka Soundbar ({Environment.UserName})";

    static string Exe => Environment.ProcessPath ?? throw new InvalidOperationException("Pfad der EXE unbekannt.");

    /// <summary>True if the task exists, is enabled and starts this EXE.</summary>
    public static bool IsEnabled
    {
        get
        {
            var (code, output) = Schtasks($"/Query /TN \"{TaskName}\" /XML ONE");
            if (code != 0) return false;
            try
            {
                var doc = XDocument.Parse(output);
                XNamespace ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";
                var command = doc.Descendants(ns + "Command").FirstOrDefault()?.Value.Trim('"');
                var enabled = doc.Root?.Element(ns + "Settings")?.Element(ns + "Enabled")?.Value;
                return string.Equals(command, Exe, StringComparison.OrdinalIgnoreCase) && enabled != "false";
            }
            catch (System.Xml.XmlException) { return false; }
        }
    }

    public static void Set(bool enabled)
    {
        RemoveRunKey();
        if (enabled) CreateTask();
        else if (Schtasks($"/Query /TN \"{TaskName}\"").Code == 0)
        {
            var (code, output) = Schtasks($"/Delete /TN \"{TaskName}\" /F");
            if (code != 0) throw new InvalidOperationException($"Aufgabe nicht gelöscht: {output.Trim()}");
        }
    }

    /// <summary>
    /// Versions up to 0.9.4 used the Run key. If it is still set, autostart was on: move it to a
    /// task for this EXE. Only the finished EXE does this, so a debug build never takes it over.
    /// </summary>
    public static void MigrateRunKey()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        if (key?.GetValue(RunValue) is not string old) return;
        CreateTask();
        RemoveRunKey();
        AppLog.Write($"Autostart von Run-Schlüssel ({old}) auf Aufgabenplanung umgestellt");
    }

    static void RemoveRunKey()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
        key?.DeleteValue(RunValue, throwOnMissingValue: false);
    }

    static void CreateTask()
    {
        var user = SecurityElement.Escape(WindowsIdentity.GetCurrent().Name);
        var exe = SecurityElement.Escape(Exe);
        var dir = SecurityElement.Escape(Path.GetDirectoryName(Exe)!);
        var xml = $"""
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <RegistrationInfo>
                <Description>Startet Obaka Soundbar nach der Anmeldung.</Description>
              </RegistrationInfo>
              <Triggers>
                <LogonTrigger>
                  <Enabled>true</Enabled>
                  <UserId>{user}</UserId>
                  <Delay>{Delay}</Delay>
                </LogonTrigger>
              </Triggers>
              <Principals>
                <Principal id="Author">
                  <UserId>{user}</UserId>
                  <LogonType>InteractiveToken</LogonType>
                  <RunLevel>LeastPrivilege</RunLevel>
                </Principal>
              </Principals>
              <Settings>
                <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
                <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
                <Priority>5</Priority>
                <Enabled>true</Enabled>
              </Settings>
              <Actions Context="Author">
                <Exec>
                  <Command>"{exe}"</Command>
                  <Arguments>--autostart</Arguments>
                  <WorkingDirectory>{dir}</WorkingDirectory>
                </Exec>
              </Actions>
            </Task>
            """;
        var file = Path.Combine(Path.GetTempPath(), $"ObakaSoundbar-task-{Environment.ProcessId}.xml");
        try
        {
            File.WriteAllText(file, xml, Encoding.Unicode);
            var (code, output) = Schtasks($"/Create /TN \"{TaskName}\" /XML \"{file}\" /F");
            if (code != 0) throw new InvalidOperationException($"Aufgabe nicht angelegt: {output.Trim()}");
        }
        finally { File.Delete(file); }
    }

    static (int Code, string Output) Schtasks(string args)
    {
        var psi = new ProcessStartInfo("schtasks.exe", args)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
        };
        using var p = Process.Start(psi)!;
        var stdout = p.StandardOutput.ReadToEndAsync();
        var stderr = p.StandardError.ReadToEndAsync();
        if (!p.WaitForExit(10_000)) { p.Kill(); return (-1, "schtasks reagiert nicht"); }
        return (p.ExitCode, stdout.Result + stderr.Result);
    }
}
