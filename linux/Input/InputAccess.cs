using System.Diagnostics;

namespace AmbientTyper;

/// <summary>
/// Getting permission to read the keyboard. Ubuntu only lets members of the "input" group read input devices, so
/// the app offers to add the user to it (an administrator password prompt via pkexec). Group changes normally apply
/// at the next login, so the app then restarts itself under that group (with sg) to start working straight away.
/// </summary>
static class InputAccess
{
    const string Group = "input";

    /// <summary>True when the user is listed in the input group (even if this process started before that).</summary>
    public static bool IsListedInGroup()
    {
        try
        {
            string user = Environment.UserName;
            foreach (string line in File.ReadLines("/etc/group"))
            {
                var parts = line.Split(':');
                if (parts.Length >= 4 && parts[0] == Group)
                    return parts[3].Split(',', StringSplitOptions.RemoveEmptyEntries).Contains(user);
            }
        }
        catch { }
        return false;
    }

    /// <summary>The command a user can run themselves instead.</summary>
    public static string ManualCommand => $"sudo usermod -aG {Group} $USER";

    /// <summary>Adds the user to the input group through the system's password prompt. Returns an error message, or null.</summary>
    public static async Task<string?> GrantAsync()
    {
        if (IsListedInGroup()) return null;
        if (!Desktop.HasProgram("pkexec")) return $"Couldn't ask for permission (pkexec is missing). Run this in a terminal instead: {ManualCommand}";
        int code = await Desktop.RunAsync("pkexec", "usermod", "-aG", Group, Environment.UserName);
        return code switch
        {
            0 => null,
            126 => "Cancelled.",
            127 => "Your account isn't allowed to make this change. Ask an administrator to run: " + ManualCommand,
            _ => $"That didn't work (code {code}). You can run this in a terminal instead: {ManualCommand}",
        };
    }

    /// <summary>
    /// Starts a new copy of the app that already has the input group (sg picks up the new membership without logging
    /// out). Returns false if that isn't possible; the caller should then ask the user to log out and back in.
    /// </summary>
    public static bool RelaunchWithGroup()
    {
        string? exe = Environment.ProcessPath;
        if (exe == null || !Desktop.HasProgram("sg")) return false;
        try
        {
            var psi = new ProcessStartInfo("sg") { UseShellExecute = false };
            psi.ArgumentList.Add(Group);
            psi.ArgumentList.Add("-c");
            psi.ArgumentList.Add("exec '" + exe.Replace("'", "'\\''") + "'");
            using var p = Process.Start(psi);
            return p != null;
        }
        catch
        {
            return false;
        }
    }
}
