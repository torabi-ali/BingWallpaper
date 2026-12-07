using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using DaywardGallery.Settings;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace DaywardGallery.Infrastructure.Windows;

internal sealed class WindowsInstallation : IDisposable
{
    private const string InstallationId = "DaywardGallery";
    private const string DevelopmentDataName = "DaywardGallery.Dev";
    private const string UninstallRoot = @"Software\Microsoft\Windows\CurrentVersion\Uninstall";
    private const string UninstallKey = UninstallRoot + @"\" + InstallationId;
    private const string UninstallArgument = "--uninstall";
    private const string UpdateArgument = "--apply-update";
    private const string FinishUpdateArgument = "--finish-update";
    private const string MaintenanceFileName = "DaywardGallery-maintenance.exe";
    private const string DatabaseName = "DaywardGallery.db";

    private static readonly string LocalAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    internal static string ProductName { get; } = typeof(WindowsInstallation).Assembly
        .GetCustomAttribute<AssemblyProductAttribute>()?.Product
        ?? throw new InvalidOperationException("The product name is unavailable.");

    private static readonly string InstallDirectory = Path.Combine(LocalAppData, "Programs", InstallationId);
    private static readonly string InstalledExecutable = Path.Combine(InstallDirectory, "DaywardGallery.exe");
    private static readonly string MaintenanceExecutable = Path.Combine(InstallDirectory, MaintenanceFileName);
    private static readonly string UpdateHelperExecutable = Path.Combine(InstallDirectory, "DaywardGallery-update.exe");
    private static readonly string PreviousExecutable = Path.Combine(InstallDirectory, "DaywardGallery.previous");
    private static readonly string ProgramsDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
    private static readonly string ShortcutPath = Path.Combine(ProgramsDirectory, ProductName + ".lnk");
    private static readonly TimeSpan InstallationLockTimeout = TimeSpan.FromSeconds(2);

    private FileStream? _applicationLock;

    public static string DataDirectory { get; } = GetDataDirectory();
    public static string DatabasePath => Path.Combine(DataDirectory, DatabaseName);
    public static string UserSettingsPath => Path.Combine(DataDirectory, "appsettings.json");
    public static string LogDirectory => Path.Combine(DataDirectory, "Logs");
    public static string DisplayName => IsDevelopment ? $"{ProductName} Dev" : ProductName;
    public static string PendingExecutable { get; } = Path.Combine(InstallDirectory, "DaywardGallery.pending");
    public static Version CurrentVersion { get; } = ReadVersion(ProcessPath);
    public static bool IsInstalled => !IsDevelopment && IsRunningFrom(InstalledExecutable);

    internal static bool HasStartupRegistration() => NativeMethods.HasStartupRegistration(InstalledExecutable);

    private static string ProcessPath => Environment.ProcessPath
        ?? throw new InvalidOperationException("The app executable path is unavailable.");

    [UnconditionalSuppressMessage("SingleFile", "IL3000", Justification = "An empty location identifies the release bundle.")]
    public static bool IsDevelopment => !string.IsNullOrEmpty(Assembly.GetExecutingAssembly().Location);

    private static string GetDataDirectory()
    {
#if DEBUG
        if (IsDevelopment)
        {
            return Path.Combine(AppContext.BaseDirectory, DevelopmentDataName);
        }
#endif
        return Path.Combine(LocalAppData, IsDevelopment ? DevelopmentDataName : InstallationId);
    }

    public bool StartApplication(string[] arguments)
    {
        if (IsDevelopment)
        {
            _applicationLock = AcquireApplicationLock(arguments);
            return _applicationLock is not null;
        }

        if (IsRunningFrom(MaintenanceExecutable))
        {
            if (arguments is not [UninstallArgument, var parentId, var handoff]
                || !Guid.TryParseExact(handoff, "N", out _))
            {
                throw new InvalidOperationException("The uninstall command is invalid.");
            }

            if (!ConfirmUninstallHandoff(handoff))
            {
                return false;
            }
            WaitForExit(parentId);
            using var installLock = AcquireLock();
            Uninstall();
            return false;
        }

        if (IsRunningFrom(UpdateHelperExecutable))
        {
            CompleteUpdate(arguments);
            return false;
        }

        if (!IsInstalled)
        {
            InstallFromDownload();
            return false;
        }

        if (arguments is [UninstallArgument])
        {
            if (Confirm($"Uninstall {ProductName}? Your settings, image history, and wallpapers will be kept."))
            {
                using var installLock = AcquireLock();
                ClearUpdateFiles();
                StartUninstall();
            }

            return false;
        }

        if (arguments is [FinishUpdateArgument, var helperId])
        {
            WaitForExit(helperId);
        }

        // The installer can still hold the lock when its first app process starts.
        var applicationLock = AcquireApplicationLock(arguments);
        if (applicationLock is null)
        {
            return false;
        }

        try
        {
            ClearUpdateFiles(startingApplication: true);
        }
        catch (IOException ex) when (IsSharingViolation(ex))
        {
            // The updater will reopen the gallery after it replaces the executable.
            applicationLock.Dispose();
            return false;
        }
        catch
        {
            applicationLock.Dispose();
            throw;
        }

        _applicationLock = applicationLock;
        return true;
    }

    private static FileStream? AcquireApplicationLock(string[] arguments)
    {
        if (arguments.Length != 0)
        {
            return TryAcquireLock(DataDirectory, InstallationLockTimeout);
        }

        var started = Stopwatch.GetTimestamp();
        var activation = GalleryActivation.ForCurrentProcess();
        while (true)
        {
            var applicationLock = TryAcquireLock(DataDirectory);
            if (applicationLock is not null)
            {
                return applicationLock;
            }
            if (Stopwatch.GetElapsedTime(started) >= InstallationLockTimeout || activation.TryRequest(100))
            {
                return null;
            }
        }
    }

    public void ApplyUpdate()
    {
        try
        {
            File.Copy(ProcessPath, UpdateHelperExecutable, overwrite: true);
            var startInfo = CreateStartInfo(UpdateHelperExecutable);
            startInfo.ArgumentList.Add(UpdateArgument);
            startInfo.ArgumentList.Add(Environment.ProcessId.ToString());
            using var helper = Process.Start(startInfo)
                ?? throw new InvalidOperationException("Windows could not start the update helper.");
        }
        catch
        {
            TryDelete(UpdateHelperExecutable);
            throw;
        }
    }

    public void Dispose() => _applicationLock?.Dispose();

    public static Version ReadVersion(string executable)
    {
        var metadata = FileVersionInfo.GetVersionInfo(executable);
        return new Version(metadata.FileMajorPart, metadata.FileMinorPart, metadata.FileBuildPart);
    }

    private static void InstallFromDownload()
    {
        var installed = File.Exists(InstalledExecutable);
        var message = installed
            ? $"Open or update your {ProductName} installation with version {CurrentVersion}?"
            : $"Install {ProductName} {CurrentVersion} for this Windows user?";
        bool? startupChoice = null;
        if (!installed && !File.Exists(UserSettingsPath))
        {
            var install = new Forms.TaskDialogButton("&Install");
            var cancel = Forms.TaskDialogButton.Cancel;
            var startup = new Forms.TaskDialogVerificationCheckBox("Start when I sign in") { Checked = true };
            var page = new Forms.TaskDialogPage
            {
                Caption = ProductName,
                Heading = message,
                Verification = startup,
                AllowCancel = true,
                DefaultButton = cancel
            };
            page.Buttons.Add(install);
            page.Buttons.Add(cancel);
            if (Forms.TaskDialog.ShowDialog(page) != install)
            {
                return;
            }
            startupChoice = startup.Checked;
        }
        else if (!Confirm(message))
        {
            return;
        }

        using var installLock = AcquireLock();
        ClearUpdateFiles();
        Directory.CreateDirectory(InstallDirectory);

        if (!File.Exists(InstalledExecutable) || CurrentVersion > ReadVersion(InstalledExecutable))
        {
            try
            {
                File.Copy(ProcessPath, PendingExecutable, overwrite: true);
                InstallPendingExecutable(startupChoice: startupChoice);
            }
            finally
            {
                TryDelete(PendingExecutable);
            }
        }
        else
        {
            RegisterInstallation();
            StartInstalledExecutable();
        }
    }

    private static string UninstallEventName(string handoff) => $@"Local\DaywardGallery-uninstall-{handoff}";

    internal static bool ConfirmUninstallHandoff(string handoff)
    {
        var eventName = UninstallEventName(handoff);
        try
        {
            using var ready = EventWaitHandle.OpenExisting(eventName);
            using var proceed = EventWaitHandle.OpenExisting(eventName + "-confirmed");
            ready.Set();
            return proceed.WaitOne(TimeSpan.FromSeconds(30));
        }
        catch (WaitHandleCannotBeOpenedException)
        {
            // The parent already abandoned this uninstall attempt.
            return false;
        }
    }

    internal static void StartUninstall()
    {
        if (!IsInstalled)
        {
            throw new InvalidOperationException("Only the installed copy can start uninstall.");
        }

        var handoff = Guid.NewGuid().ToString("N");
        var eventName = UninstallEventName(handoff);
        using var proceed = new EventWaitHandle(false, EventResetMode.ManualReset, eventName + "-confirmed");
        using var ready = new EventWaitHandle(false, EventResetMode.ManualReset, eventName);
        File.Copy(ProcessPath, MaintenanceExecutable, overwrite: true);

        // The Windows command processor waits for the helper so it can remove the helper after it exits.
        // The working directory carries the path. The only variable arguments are a PID and a hex GUID.
        using var process = Process.Start(new ProcessStartInfo
        {
            FileName = Path.Combine(Environment.SystemDirectory, "cmd.exe"),
            Arguments = $"/d /v:off /c start \"\" /wait .\\{MaintenanceFileName} {UninstallArgument} {Environment.ProcessId} {handoff}"
                + $" & del /q {MaintenanceFileName}",
            WorkingDirectory = InstallDirectory,
            UseShellExecute = false,
            CreateNoWindow = true
        }) ?? throw new InvalidOperationException("Windows could not start the uninstall command.");

        // Starting cmd.exe does not guarantee that Windows allowed the maintenance executable to run.
        var elapsed = Stopwatch.StartNew();
        while (!ready.WaitOne(100))
        {
            if (process.HasExited || elapsed.Elapsed >= TimeSpan.FromSeconds(30))
            {
                throw new InvalidOperationException($"The uninstall helper did not start. {ProductName} is still installed.");
            }
        }
        proceed.Set();
    }

    private static void CompleteUpdate(string[] arguments)
    {
        if (arguments is not [UpdateArgument, var parentId])
        {
            throw new InvalidOperationException("The update command is invalid.");
        }

        WaitForExit(parentId);
        using var installLock = AcquireLock();
        try
        {
            if (!File.Exists(InstalledExecutable) || ReadVersion(InstalledExecutable) != CurrentVersion
                || ReadVersion(PendingExecutable) <= CurrentVersion)
            {
                throw new InvalidOperationException("The update cannot be applied to this installation.");
            }

            InstallPendingExecutable(Environment.ProcessId);
        }
        finally
        {
            TryDelete(PendingExecutable);
        }
    }

    private static void WaitForExit(string processIdText)
    {
        if (!int.TryParse(processIdText, out var processId) || processId <= 0 || processId == Environment.ProcessId)
        {
            throw new InvalidOperationException("The installation process ID is invalid.");
        }

        Process parent;
        try
        {
            parent = Process.GetProcessById(processId);
        }
        catch (ArgumentException)
        {
            return;
        }

        using (parent)
        {
            if (!parent.WaitForExit(30000))
            {
                throw new InvalidOperationException($"{ProductName} is still running. Exit it and try again.");
            }
        }
    }

    private static void InstallPendingExecutable(int? updateHelperId = null, bool? startupChoice = null) =>
        ReplaceExecutable(PendingExecutable, InstalledExecutable, PreviousExecutable,
            RegisterInstallation,
            () =>
            {
                if (startupChoice is bool runOnStartup && !File.Exists(UserSettingsPath))
                {
                    new SettingService(UserSettingsPath).SaveStartupChoice(runOnStartup);
                }
                StartInstalledExecutable(updateHelperId);
            }, UnregisterInstallation);

    internal static void ReplaceExecutable(string pending, string installed, string previous,
        Action register, Action start, Action unregister)
    {
        var replacing = File.Exists(installed);
        if (replacing)
        {
            File.Copy(installed, previous, overwrite: true);
        }

        File.Move(pending, installed, overwrite: replacing);
        try
        {
            register();
            start();
        }
        catch
        {
            if (replacing)
            {
                RetryRollback(() => File.Move(previous, installed, overwrite: true));
                register();
            }
            else
            {
                RetryRollback(() => File.Delete(installed));
                unregister();
            }

            throw;
        }
    }

    private static void RetryRollback(Action restoreFile)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                restoreFile();
                return;
            }
            catch (Exception ex) when (attempt < 20 && (ex is IOException or UnauthorizedAccessException)
                && (ex.HResult & 0xFFFF) is 5 or 32 or 33)
            {
                // Windows can hold the executable briefly after a failed launch.
                Thread.Sleep(100);
            }
        }
    }

    private static void StartInstalledExecutable(int? updateHelperId = null)
    {
        var startInfo = CreateStartInfo(InstalledExecutable);
        if (updateHelperId is int helperId)
        {
            startInfo.ArgumentList.Add(FinishUpdateArgument);
            startInfo.ArgumentList.Add(helperId.ToString());
        }

        using var process = Process.Start(startInfo);
    }

    private static ProcessStartInfo CreateStartInfo(string executable) => new()
    {
        FileName = executable,
        WorkingDirectory = InstallDirectory,
        UseShellExecute = false
    };

    private static bool TryDelete(string path)
    {
        try
        {
            File.Delete(path);
            return true;
        }
        catch (DirectoryNotFoundException)
        {
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static void ClearUpdateFiles(bool startingApplication = false)
    {
        // A running helper still needs the staged release and must acquire the lock before the app starts.
        if (startingApplication)
        {
            File.Delete(UpdateHelperExecutable);
        }
        else if (!TryDelete(UpdateHelperExecutable))
        {
            throw new InvalidOperationException($"{ProductName} is finishing an update. Try again shortly.");
        }

        TryDelete(PendingExecutable);
        TryDelete(PreviousExecutable);
    }

    private static void Uninstall()
    {
        File.Delete(PendingExecutable);
        File.Delete(PreviousExecutable);
        File.Delete(UpdateHelperExecutable);
        File.Delete(InstalledExecutable);
        UnregisterInstallation();
        NativeMethods.DisableRunOnStartup(InstalledExecutable);
    }

    private static void RegisterInstallation()
    {
        var metadata = FileVersionInfo.GetVersionInfo(InstalledExecutable);
        var version = new Version(metadata.FileMajorPart, metadata.FileMinorPart, metadata.FileBuildPart);
        Directory.CreateDirectory(ProgramsDirectory);
        var shellType = Type.GetTypeFromProgID("WScript.Shell", throwOnError: true)
            ?? throw new InvalidOperationException("Windows Script Host is unavailable.");
        dynamic shell = Activator.CreateInstance(shellType)
            ?? throw new InvalidOperationException("Could not start Windows Script Host.");
        try
        {
            dynamic shortcut = shell.CreateShortcut(ShortcutPath);
            try
            {
                shortcut.TargetPath = InstalledExecutable;
                shortcut.WorkingDirectory = InstallDirectory;
                shortcut.Save();
            }
            finally
            {
                Marshal.FinalReleaseComObject(shortcut);
            }
        }
        finally
        {
            Marshal.FinalReleaseComObject(shell);
        }

        using var key = Registry.CurrentUser.CreateSubKey(UninstallKey);
        key.SetValue("DisplayVersion", version.ToString());
        key.SetValue("Publisher", "Ali Torabi");
        key.SetValue("InstallLocation", InstallDirectory);
        key.SetValue("DisplayIcon", InstalledExecutable);
        key.SetValue("UninstallString", $"\"{InstalledExecutable}\" {UninstallArgument}");
        key.SetValue("NoModify", 1);
        key.SetValue("NoRepair", 1);
        key.SetValue("DisplayName", ProductName);
    }

    private static void UnregisterInstallation()
    {
        Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, throwOnMissingSubKey: false);
        File.Delete(ShortcutPath);
    }

    private static FileStream AcquireLock() => TryAcquireLock(DataDirectory, InstallationLockTimeout)
        ?? throw new InvalidOperationException($"{ProductName} is already running. Exit it and try again.");

    internal static FileStream? TryAcquireLock(string dataDirectory, TimeSpan timeout = default)
    {
        Directory.CreateDirectory(dataDirectory);
        // The app and its maintenance helpers share this lock.
        var lockPath = Path.Combine(dataDirectory, "installation.lock");
        var started = Stopwatch.GetTimestamp();
        while (true)
        {
            try
            {
                return new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException ex) when (IsSharingViolation(ex))
            {
                if (Stopwatch.GetElapsedTime(started) >= timeout)
                {
                    return null;
                }

                Thread.Sleep(100);
            }
        }
    }

    private static bool IsSharingViolation(IOException exception) => (exception.HResult & 0xFFFF) is 32 or 33;

    private static bool IsRunningFrom(string executable) =>
        string.Equals(ProcessPath, executable, StringComparison.OrdinalIgnoreCase);

    private static bool Confirm(string message) =>
        MessageBox.Show(message, ProductName, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
}
