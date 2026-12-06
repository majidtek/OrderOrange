using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Win32;
using OrderOrange.ClientCore.Services;

namespace OrderOrange.AppLink;

/// <summary>
/// "Continue with Google" for the Windows app (Majed 2026-12-06: "add google logon"). Google
/// refuses to sign anyone in inside a web view, and MAUI's WebAuthenticator needs a packaged
/// app, which this is not. So the same road as on Android, made by hand:
///
///   1. the app opens the site in the PC's own browser and the person signs in there;
///   2. the page goes to the app's own address (orderorange-partner://auth?code=…), which this
///      app registered for the signed-in Windows user;
///   3. Windows starts a second copy of the exe with that address; the copy passes it to the
///      running app through a pipe and ends before it opens a window (<see cref="Deliver"/>).
///
/// One file for both apps: the Admin app compiles it by link.
/// </summary>
public sealed class WindowsBrowserAuth : IBrowserAuth
{
    /// <summary>Back in the app this long without an answer: the person gave up in the browser.</summary>
    private static readonly TimeSpan ReturnGrace = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan GiveUpAfter = TimeSpan.FromMinutes(10);

    private static int _listening;
    private static TaskCompletionSource<Uri?>? _waiting;

    /// <summary>
    /// The first thing the exe does. True: Windows started this copy only to bring an address
    /// back from the browser and the app is already open, so this copy must end now. A second
    /// full copy would mean two tills printing the same order.
    /// </summary>
    public static bool Deliver(string scheme)
    {
        var link = Environment.GetCommandLineArgs().Skip(1)
            .FirstOrDefault(a => a.StartsWith(scheme + ":", StringComparison.OrdinalIgnoreCase));
        if (link is null) return false;

        // The browser gave this copy the right to come to the front; pass it on to the open app.
        try { AllowSetForegroundWindow(-1); } catch { }
        try
        {
            using var pipe = new NamedPipeClientStream(".", PipeName(scheme), PipeDirection.Out, PipeOptions.CurrentUserOnly);
            pipe.Connect(1500);
            using var writer = new StreamWriter(pipe);
            writer.WriteLine(link);
            writer.Flush();
            BringOtherToFront();
            return true;
        }
        catch (Exception)
        {
            // Nobody answered. Open but not listening yet: still not a reason for a second copy.
            // Not open at all: the address is of no use any more, the app just starts.
            return OtherCopyRunning();
        }
    }

    /// <summary>Called once at start-up: the address belongs to this exe, and the app hears what a later copy brings.</summary>
    public static void Listen(string scheme, string appName)
    {
        if (Interlocked.Exchange(ref _listening, 1) == 1) return;
        try { Register(scheme, appName); } catch { }
        _ = Task.Run(() => ServeAsync(scheme));
    }

    public async Task<IReadOnlyDictionary<string, string>?> AuthenticateAsync(Uri start, Uri callback)
    {
        var wait = new TaskCompletionSource<Uri?>(TaskCreationOptions.RunContinuationsAsynchronously);
        Interlocked.Exchange(ref _waiting, wait)?.TrySetResult(null);      // a newer try replaces an older one

        // The browser has no "closed without signing in" to tell us. Coming back to this window
        // by hand is that sign: the button is given back instead of spinning for ten minutes.
        var window = Microsoft.Maui.Controls.Application.Current?.Windows.FirstOrDefault();
        var left = false;
        void OnLeft(object? sender, EventArgs e) => left = true;
        async void OnBack(object? sender, EventArgs e)
        {
            if (!left) return;
            await Task.Delay(ReturnGrace);
            wait.TrySetResult(null);
        }
        if (window is not null)
        {
            window.Deactivated += OnLeft;
            window.Activated += OnBack;
        }
        try
        {
            Process.Start(new ProcessStartInfo(start.AbsoluteUri) { UseShellExecute = true })?.Dispose();
            var first = await Task.WhenAny(wait.Task, Task.Delay(GiveUpAfter));
            var link = first == wait.Task ? await wait.Task : null;
            Interlocked.CompareExchange(ref _waiting, null, wait);
            if (link is null || !string.Equals(link.Host, callback.Host, StringComparison.OrdinalIgnoreCase)) return null;
            return Query(link);
        }
        finally
        {
            if (window is not null)
            {
                window.Deactivated -= OnLeft;
                window.Activated -= OnBack;
            }
        }
    }

    private static async Task ServeAsync(string scheme)
    {
        while (true)
        {
            try
            {
                // "Any number": a second open copy of the app must not make this one deaf.
                using var pipe = new NamedPipeServerStream(PipeName(scheme), PipeDirection.In,
                    NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync();
                using var reader = new StreamReader(pipe);
                using var hurry = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                var line = await reader.ReadLineAsync(hurry.Token);
                if (Uri.TryCreate(line?.Trim(), UriKind.Absolute, out var link)
                    && string.Equals(link.Scheme, scheme, StringComparison.OrdinalIgnoreCase))
                    Arrived(link);
            }
            catch (Exception)
            {
                await Task.Delay(2000);
            }
        }
    }

    private static void Arrived(Uri link)
    {
        // The answer first, the window second: coming to the front must not read as "gave up".
        Interlocked.Exchange(ref _waiting, null)?.TrySetResult(link);
        MainThread.BeginInvokeOnMainThread(BringToFront);
    }

    private static void BringToFront()
    {
        try
        {
            var hwnd = Microsoft.Maui.Controls.Application.Current?.Windows.FirstOrDefault()?.Handler?.PlatformView is Microsoft.UI.Xaml.Window window
                ? WinRT.Interop.WindowNative.GetWindowHandle(window)
                : IntPtr.Zero;
            if (hwnd == IntPtr.Zero) return;
            if (IsIconic(hwnd)) ShowWindow(hwnd, 9);       // SW_RESTORE
            SetForegroundWindow(hwnd);
        }
        catch (Exception) { }
    }

    /// <summary>
    /// HKCU\Software\Classes\&lt;scheme&gt; → this exe. Written by the app itself at every start, so
    /// it also holds for a copy that was unzipped by hand or moved to another folder; the setup
    /// program's uninstall takes it away.
    /// </summary>
    private static void Register(string scheme, string appName)
    {
        if (Environment.ProcessPath is not { Length: > 0 } exe) return;
        var command = $"\"{exe}\" \"%1\"";
        using var key = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{scheme}");
        using var open = key.CreateSubKey(@"shell\open\command");
        if (string.Equals(open.GetValue("") as string, command, StringComparison.OrdinalIgnoreCase) && key.GetValue("URL Protocol") is not null) return;
        key.SetValue("", "URL:" + appName);
        key.SetValue("URL Protocol", "");
        open.SetValue("", command);
    }

    private static IReadOnlyDictionary<string, string> Query(Uri link)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in link.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = pair.Split('=', 2);
            values[Uri.UnescapeDataString(parts[0])] = parts.Length > 1 ? Uri.UnescapeDataString(parts[1].Replace('+', ' ')) : "";
        }
        return values;
    }

    /// <summary>One pipe per Windows user: two people signed in to the same PC do not hear each other.</summary>
    private static string PipeName(string scheme)
    {
        string who;
        try { using var me = WindowsIdentity.GetCurrent(); who = me.User?.Value ?? Environment.UserName; }
        catch (Exception) { who = Environment.UserName; }
        return $"{scheme}-link-{who}";
    }

    /// <summary>
    /// Done by the copy the browser started: Windows lets a program started from the window in
    /// front put another window there, and does not always let the open app do it for itself.
    /// </summary>
    private static void BringOtherToFront()
    {
        try
        {
            using var me = Process.GetCurrentProcess();
            foreach (var other in Process.GetProcessesByName(me.ProcessName))
            {
                if (other.Id == me.Id || other.SessionId != me.SessionId || other.MainWindowHandle == IntPtr.Zero) continue;
                if (IsIconic(other.MainWindowHandle)) ShowWindow(other.MainWindowHandle, 9);       // SW_RESTORE
                SetForegroundWindow(other.MainWindowHandle);
                break;
            }
        }
        catch (Exception) { }
    }

    private static bool OtherCopyRunning()
    {
        try
        {
            using var me = Process.GetCurrentProcess();
            return Process.GetProcessesByName(me.ProcessName).Any(p => p.Id != me.Id && p.SessionId == me.SessionId);
        }
        catch (Exception) { return false; }
    }

    [DllImport("user32.dll")] private static extern bool AllowSetForegroundWindow(int processId);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hwnd, int command);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
}
