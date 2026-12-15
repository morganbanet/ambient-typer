using System.Net.Sockets;
using System.Text;

namespace AmbientTyper;

/// <summary>
/// Keeps one copy of the app running per user session. The first copy holds a lock file and listens on a Unix
/// socket; launching the app again sends "show" over the socket (so the window comes up) and exits.
/// </summary>
sealed class SingleInstance : IDisposable
{
    static string LockPath => Path.Combine(LinuxPaths.RuntimeDir, $"ambient-typer-{Environment.UserName}.lock");
    static string SocketPath => Path.Combine(LinuxPaths.RuntimeDir, $"ambient-typer-{Environment.UserName}.sock");

    readonly FileStream lockFile;
    Socket? listener;
    volatile bool disposed;

    SingleInstance(FileStream lockFile) => this.lockFile = lockFile;

    /// <summary>Takes the lock, or returns null when another copy already holds it.</summary>
    public static SingleInstance? TryAcquire()
    {
        try
        {
            // FileShare.None is an exclusive flock() on Linux, released automatically if the process dies.
            var fs = new FileStream(LockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            return new SingleInstance(fs);
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Sends a message to the running copy. Returns false if it couldn't be reached.</summary>
    public static bool Signal(string message)
    {
        try
        {
            using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            socket.Connect(new UnixDomainSocketEndPoint(SocketPath));
            socket.Send(Encoding.UTF8.GetBytes(message));
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Starts listening for messages from later launches. Messages arrive on a background thread.</summary>
    public void Listen(Action<string> onMessage)
    {
        try
        {
            if (File.Exists(SocketPath)) File.Delete(SocketPath); // left over from a copy that crashed
            listener = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            listener.Bind(new UnixDomainSocketEndPoint(SocketPath));
            listener.Listen(4);
        }
        catch
        {
            listener?.Dispose();
            listener = null;
            return; // the app still works; a second launch just won't bring the window up
        }

        new Thread(() =>
        {
            var buffer = new byte[256];
            while (!disposed)
            {
                try
                {
                    using var client = listener!.Accept();
                    client.ReceiveTimeout = 2000;
                    int n = client.Receive(buffer);
                    if (n > 0) onMessage(Encoding.UTF8.GetString(buffer, 0, n).Trim());
                }
                catch
                {
                    if (disposed) break;
                    Thread.Sleep(200);
                }
            }
        }) { IsBackground = true, Name = "Single instance" }.Start();
    }

    /// <summary>Stops listening and releases the lock (before restarting the app, or on exit).</summary>
    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        try { listener?.Dispose(); } catch { }
        try { File.Delete(SocketPath); } catch { }
        lockFile.Dispose();
    }
}
