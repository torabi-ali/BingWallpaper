using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace DaywardGallery.Infrastructure.Windows;

internal sealed class GalleryActivation(string pipeName)
{
    private const byte ShowGallery = 1;
    private const PipeOptions Options = PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly;

    public static GalleryActivation ForCurrentProcess()
    {
        using var identity = WindowsIdentity.GetCurrent();
        using var process = Process.GetCurrentProcess();
        var dataPath = Path.GetFullPath(WindowsInstallation.DataDirectory).ToUpperInvariant();
        var profile = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(dataPath)));
        return new($"DaywardGallery-{identity.User!.Value}-{process.SessionId}-{profile}");
    }

    public bool TryRequest(int timeoutMilliseconds)
    {
        using var client = new NamedPipeClientStream(".", pipeName, PipeDirection.Out, Options);
        try
        {
            client.Connect(timeoutMilliseconds);
            if (GetNamedPipeServerProcessId(client.SafePipeHandle, out var processId))
            {
                AllowSetForegroundWindow(processId);
            }
            client.WriteByte(ShowGallery);
            client.Flush();
            return true;
        }
        catch (Exception ex) when (ex is TimeoutException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public async Task ListenAsync(Action showGallery, ILogger logger, CancellationToken stopping)
    {
        try
        {
            using var server = new NamedPipeServerStream(pipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte,
                Options);
            var request = new byte[1];
            while (!stopping.IsCancellationRequested)
            {
                await server.WaitForConnectionAsync(stopping).ConfigureAwait(false);
                try
                {
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stopping);
                    timeout.CancelAfter(TimeSpan.FromSeconds(2));
                    if (await server.ReadAsync(request, timeout.Token).ConfigureAwait(false) == 1
                        && request[0] == ShowGallery && !stopping.IsCancellationRequested)
                    {
                        showGallery();
                    }
                }
                catch (IOException)
                {
                    // A client can disconnect before sending the request.
                }
                catch (OperationCanceledException) when (!stopping.IsCancellationRequested)
                {
                    // Let the next launch connect if this client sent nothing.
                }
                finally
                {
                    server.Disconnect();
                }
            }
        }
        catch (OperationCanceledException) when (stopping.IsCancellationRequested)
        {
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Could not listen for requests to open the running gallery.");
        }
    }

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe, out uint processId);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AllowSetForegroundWindow(uint processId);
}
