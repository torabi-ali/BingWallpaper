using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using Microsoft.Data.Sqlite;
using Microsoft.Win32;

namespace BingWallpaper.Windows;

internal sealed class WindowsInstallation : IDisposable
{
    private const string ProductName = "BingWallpaper";
    private const string UninstallRoot = @"Software\Microsoft\Windows\CurrentVersion\Uninstall";
    private const string LegacyUninstallKey = UninstallRoot + @"\{F1B1B91D-CFA3-498C-A858-2F6585F46CB7}_is1";
    private const string UninstallKey = UninstallRoot + @"\" + ProductName;
    private const string UninstallArgument = "--uninstall";
    private const string UpdateArgument = "--apply-update";
    private const string MaintenanceFileName = "BingWallpaper-maintenance.exe";
    private const string DatabaseName = "BingWallpaper.db";

    private static readonly string LocalAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    private static readonly string InstallDirectory = Path.Combine(LocalAppData, "Programs", ProductName);
    private static readonly string InstalledExecutable = Path.Combine(InstallDirectory, "BingWallpaper.exe");
    private static readonly string MaintenanceExecutable = Path.Combine(InstallDirectory, MaintenanceFileName);
    private static readonly string PreviousExecutable = Path.Combine(InstallDirectory, "BingWallpaper.previous");
    private static readonly string ShortcutPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.Programs), ProductName + ".lnk");

    private FileStream installationLock;

    public static string DataDirectory { get; } = Path.Combine(LocalAppData, ProductName);
    public static string DatabasePath => Path.Combine(IsInstalled ? DataDirectory : AppContext.BaseDirectory, DatabaseName);
    public static string PendingExecutable { get; } = Path.Combine(InstallDirectory, "BingWallpaper.pending");
    public static Version CurrentVersion { get; } = ReadVersion(Environment.ProcessPath);
    public static bool IsInstalled => IsPackaged && IsRunningFrom(InstalledExecutable);

    [UnconditionalSuppressMessage("SingleFile", "IL3000", Justification = "An empty location identifies the release bundle.")]
    private static bool IsPackaged => string.IsNullOrEmpty(Assembly.GetExecutingAssembly().Location);

    public bool StartApplication(string[] arguments)
    {
        if (!IsPackaged)
        {
            return true;
        }

        if (IsRunningFrom(MaintenanceExecutable))
        {
            RunMaintenance(arguments);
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
                StartMaintenance(UninstallArgument);
            }

            return false;
        }

        installationLock = AcquireLock();
        File.Delete(PreviousExecutable);
        File.Delete(PendingExecutable);
        return true;
    }

    public void ApplyUpdate() => StartMaintenance(UpdateArgument);

    public void Dispose() => installationLock?.Dispose();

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
        Directory.CreateDirectory(InstallDirectory);

        ImportLegacyDatabase();
        if (!File.Exists(InstalledExecutable) || CurrentVersion > ReadVersion(InstalledExecutable))
        {
            File.Copy(Environment.ProcessPath, PendingExecutable, overwrite: true);
            InstallPendingExecutable();
        }
        else
        {
            RegisterInstallation(ReadVersion(InstalledExecutable));
            StartInstalledExecutable();
        }
    }

    private static void StartMaintenance(string operation)
    {
        File.Copy(Environment.ProcessPath, MaintenanceExecutable, overwrite: true);

        // The Windows command processor waits for the helper so it can remove the helper after it exits.
        // The working directory carries the path. Only fixed filenames, a fixed switch and the PID enter the command.
        using var process = Process.Start(new ProcessStartInfo
        {
            FileName = Path.Combine(Environment.SystemDirectory, "cmd.exe"),
            Arguments = $"/d /v:off /c start \"\" /wait .\\{MaintenanceFileName} {operation} {Environment.ProcessId}"
                + $" & del /q {MaintenanceFileName}",
            WorkingDirectory = InstallDirectory,
            UseShellExecute = false,
            CreateNoWindow = true
        });
    }

    private static void RunMaintenance(string[] arguments)
    {
        if (arguments is not [UpdateArgument or UninstallArgument, var parentIdText]
            || !int.TryParse(parentIdText, out var parentId) || parentId <= 0)
        {
            throw new InvalidOperationException("The installation command is invalid.");
        }

        WaitForExit(parentId);
        using var installLock = AcquireLock();
        if (arguments[0] == UninstallArgument)
        {
            Uninstall();
            return;
        }

        if (!File.Exists(InstalledExecutable) || ReadVersion(PendingExecutable) <= ReadVersion(InstalledExecutable))
        {
            throw new InvalidOperationException("The update cannot be applied to this installation.");
        }

        InstallPendingExecutable();
    }

    private static void WaitForExit(int processId)
    {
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
                throw new InvalidOperationException("BingWallpaper is still running. Close it and try again.");
            }
        }
    }

    private static void InstallPendingExecutable()
    {
        var replacing = File.Exists(InstalledExecutable);
        if (replacing)
        {
            File.Copy(InstalledExecutable, PreviousExecutable, overwrite: true);
        }

        File.Move(PendingExecutable, InstalledExecutable, overwrite: replacing);
        try
        {
            RegisterInstallation(ReadVersion(InstalledExecutable));
            StartInstalledExecutable();
        }
        catch
        {
            if (replacing)
            {
                File.Move(PreviousExecutable, InstalledExecutable, overwrite: true);
                RegisterInstallation(ReadVersion(InstalledExecutable));
            }
            else
            {
                UnregisterInstallation();
                File.Delete(InstalledExecutable);
            }

            throw;
        }
    }

    private static void StartInstalledExecutable()
    {
        using var process = Process.Start(new ProcessStartInfo
        {
            FileName = InstalledExecutable,
            WorkingDirectory = InstallDirectory,
            UseShellExecute = false
        });
    }

    private static void Uninstall()
    {
        File.Delete(PendingExecutable);
        File.Delete(PreviousExecutable);
        File.Delete(InstalledExecutable);
        UnregisterInstallation();
        NativeMethods.DisableRunOnStartup(InstalledExecutable);
    }

    private static void RegisterInstallation(Version version)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(ShortcutPath));
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", throwOnError: true));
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

    private static string FindLegacyDatabase()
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

    private static FileStream AcquireLock()
    {
        Directory.CreateDirectory(DataDirectory);
        var lockPath = Path.Combine(DataDirectory, "installation.lock");
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                return new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException ex) when ((ex.HResult & 0xFFFF) is 32 or 33)
            {
                if (attempt == 20)
                {
                    throw new InvalidOperationException("BingWallpaper is already running. Close it and try again.", ex);
                }

                Thread.Sleep(100);
            }
        }
    }

    private static bool IsRunningFrom(string executable) =>
        string.Equals(Environment.ProcessPath, executable, StringComparison.OrdinalIgnoreCase);

    private static bool Confirm(string message) =>
        MessageBox.Show(message, ProductName, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
}
