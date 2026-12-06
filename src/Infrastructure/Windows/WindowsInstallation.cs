using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using Microsoft.Data.Sqlite;
using Microsoft.Win32;

namespace BingWallpaper.Infrastructure.Windows;

internal sealed class WindowsInstallation : IDisposable
{
    private const string ProductName = "BingWallpaper";
    private const string DevelopmentDataName = "BingWallpaper.Dev";
    private const string UninstallRoot = @"Software\Microsoft\Windows\CurrentVersion\Uninstall";
    private const string LegacyUninstallKey = UninstallRoot + @"\{F1B1B91D-CFA3-498C-A858-2F6585F46CB7}_is1";
    private const string UninstallKey = UninstallRoot + @"\" + ProductName;
    private const string UninstallArgument = "--uninstall";
    private const string UpdateArgument = "--apply-update";
    private const string FinishUpdateArgument = "--finish-update";
    private const string MaintenanceFileName = "BingWallpaper-maintenance.exe";
    private const string DatabaseName = "BingWallpaper.db";

    private static readonly string LocalAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    private static readonly string InstallDirectory = Path.Combine(LocalAppData, "Programs", ProductName);
    private static readonly string InstalledExecutable = Path.Combine(InstallDirectory, "BingWallpaper.exe");
    private static readonly string MaintenanceExecutable = Path.Combine(InstallDirectory, MaintenanceFileName);
    private static readonly string UpdateHelperExecutable = Path.Combine(InstallDirectory, "BingWallpaper-update.exe");
    private static readonly string PreviousExecutable = Path.Combine(InstallDirectory, "BingWallpaper.previous");
    private static readonly string ProgramsDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
    private static readonly string ShortcutPath = Path.Combine(ProgramsDirectory, ProductName + ".lnk");
    private static readonly TimeSpan InstallationLockTimeout = TimeSpan.FromSeconds(2);

    private FileStream? _applicationLock;

    public static string DataDirectory { get; } = Path.Combine(LocalAppData,
        IsDevelopment ? DevelopmentDataName : ProductName);
    public static string DatabasePath => Path.Combine(DataDirectory, DatabaseName);
    public static string DisplayName => IsDevelopment ? "BingWallpaper Dev" : ProductName;
    public static string PendingExecutable { get; } = Path.Combine(InstallDirectory, "BingWallpaper.pending");
    public static Version CurrentVersion { get; } = ReadVersion(ProcessPath);
    public static bool IsInstalled => !IsDevelopment && IsRunningFrom(InstalledExecutable);

    private static string ProcessPath => Environment.ProcessPath
        ?? throw new InvalidOperationException("The BingWallpaper executable path is unavailable.");

    [UnconditionalSuppressMessage("SingleFile", "IL3000", Justification = "An empty location identifies the release bundle.")]
    public static bool IsDevelopment => !string.IsNullOrEmpty(Assembly.GetExecutingAssembly().Location);

    public bool StartApplication(string[] arguments)
    {
        if (IsDevelopment)
        {
            _applicationLock = TryAcquireLock(DataDirectory);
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
            if (Confirm("Uninstall BingWallpaper? Your settings, image history, and wallpapers will be kept."))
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
        var applicationLock = TryAcquireLock(DataDirectory, InstallationLockTimeout);
        if (applicationLock is null)
        {
            return false;
        }

        try
        {
            ClearUpdateFiles();
        }
        catch
        {
            applicationLock.Dispose();
            throw;
        }

        _applicationLock = applicationLock;
        return true;
    }

    public void ApplyUpdate()
    {
        try
        {
            File.Copy(ProcessPath, UpdateHelperExecutable, overwrite: true);
            var startInfo = CreateStartInfo(UpdateHelperExecutable);
            startInfo.ArgumentList.Add(UpdateArgument);
            startInfo.ArgumentList.Add(Environment.ProcessId.ToString());
            using var helper = Process.Start(startInfo);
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
            ? $"Open or update your BingWallpaper installation with version {CurrentVersion}?"
            : $"Install BingWallpaper {CurrentVersion} for this Windows user?";
        if (!Confirm(message))
        {
            return;
        }

        using var installLock = AcquireLock();
        ClearUpdateFiles();
        Directory.CreateDirectory(InstallDirectory);

        ImportLegacyDatabase();
        if (!File.Exists(InstalledExecutable) || CurrentVersion > ReadVersion(InstalledExecutable))
        {
            try
            {
                File.Copy(ProcessPath, PendingExecutable, overwrite: true);
                InstallPendingExecutable();
            }
            finally
            {
                TryDelete(PendingExecutable);
            }
        }
        else
        {
            RegisterInstallation(ReadVersion(InstalledExecutable));
            StartInstalledExecutable();
        }
    }

    private static string UninstallEventName(string handoff) => $@"Local\BingWallpaper-uninstall-{handoff}";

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
                throw new InvalidOperationException("The uninstall helper did not start. BingWallpaper is still installed.");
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
                throw new InvalidOperationException("BingWallpaper is still running. Exit it and try again.");
            }
        }
    }

    private static void InstallPendingExecutable(int? updateHelperId = null) =>
        ReplaceExecutable(PendingExecutable, InstalledExecutable, PreviousExecutable,
            () => RegisterInstallation(ReadVersion(InstalledExecutable)),
            () => StartInstalledExecutable(updateHelperId), UnregisterInstallation);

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

    private static void ClearUpdateFiles()
    {
        // A running helper still needs the staged release and must acquire the lock before the app starts.
        if (!TryDelete(UpdateHelperExecutable))
        {
            throw new InvalidOperationException("BingWallpaper is finishing an update. Try again shortly.");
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

    private static void RegisterInstallation(Version version)
    {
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
        key.SetValue("DisplayName", ProductName);
        key.SetValue("DisplayVersion", version.ToString());
        key.SetValue("Publisher", "Ali Torabi");
        key.SetValue("InstallLocation", InstallDirectory);
        key.SetValue("DisplayIcon", InstalledExecutable);
        key.SetValue("UninstallString", $"\"{InstalledExecutable}\" {UninstallArgument}");
        key.SetValue("NoModify", 1);
        key.SetValue("NoRepair", 1);
    }

    private static void UnregisterInstallation()
    {
        Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, throwOnMissingSubKey: false);
        File.Delete(ShortcutPath);
    }

    private static void ImportLegacyDatabase()
    {
        var database = Path.Combine(DataDirectory, DatabaseName);
        if (File.Exists(database))
        {
            return;
        }

        var legacyDatabase = FindLegacyDatabase();
        if (legacyDatabase is null)
        {
            return;
        }

        CopyLegacyDatabase(legacyDatabase, database);
    }

    internal static void CopyLegacyDatabase(string legacyDatabase, string database)
    {
        var temporaryDatabase = database + ".import";
        File.Delete(temporaryDatabase);
        try
        {
            using (var source = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = legacyDatabase,
                Mode = SqliteOpenMode.ReadOnly,
                Pooling = false
            }.ToString()))
            using (var target = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = temporaryDatabase,
                Pooling = false
            }.ToString()))
            {
                source.Open();
                target.Open();
                source.BackupDatabase(target);
            }

            File.Move(temporaryDatabase, database);
        }
        finally
        {
            File.Delete(temporaryDatabase);
        }
    }

    private static string? FindLegacyDatabase()
    {
        foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
        {
            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                using var root = RegistryKey.OpenBaseKey(hive, view);
                using var key = root.OpenSubKey(LegacyUninstallKey);
                if (key?.GetValue("InstallLocation") is string directory && Path.IsPathFullyQualified(directory))
                {
                    var database = Path.Combine(directory, DatabaseName);
                    if (File.Exists(database))
                    {
                        return database;
                    }
                }
            }
        }

        return null;
    }

    private static FileStream AcquireLock() => TryAcquireLock(DataDirectory, InstallationLockTimeout)
        ?? throw new InvalidOperationException("BingWallpaper is already running. Exit it and try again.");

    internal static FileStream? TryAcquireLock(string dataDirectory, TimeSpan timeout = default)
    {
        Directory.CreateDirectory(dataDirectory);
        // Keep the installed lock path so earlier releases and their helpers share this lock.
        var lockPath = Path.Combine(dataDirectory, "installation.lock");
        var started = Stopwatch.GetTimestamp();
        while (true)
        {
            try
            {
                return new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException ex) when ((ex.HResult & 0xFFFF) is 32 or 33)
            {
                if (Stopwatch.GetElapsedTime(started) >= timeout)
                {
                    return null;
                }

                Thread.Sleep(100);
            }
        }
    }

    private static bool IsRunningFrom(string executable) =>
        string.Equals(ProcessPath, executable, StringComparison.OrdinalIgnoreCase);

    private static bool Confirm(string message) =>
        MessageBox.Show(message, ProductName, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
}
