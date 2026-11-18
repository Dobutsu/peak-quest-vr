namespace PeakQuest.Builder.Quest;

public enum InstallOutcome { Installed, ReinstalledWithData }

/// <summary>
/// Installs the APK on the headset over USB, then the level bundles (files/maps, ~14 GB). An APK signed by another
/// computer (Android's debug keys differ per machine) cannot replace the installed one; then the game's data (saves,
/// PeakVR settings, Steam login) is copied to the computer, the old app removed, the new one installed and the data
/// put back. The level bundles are not part of that copy: they are pushed again from the workspace.
/// </summary>
public static class QuestInstaller
{
    public const string Package = "io.peakvr.quest";
    public const string DataDir = "/sdcard/Android/data/" + Package + "/files";
    /// <summary>Where the game's MapBundleService looks on the headset (PlatformOverrides.MapBundleRoot)</summary>
    public const string MapsDir = DataDir + "/maps";

    public static async Task<InstallOutcome> InstallAsync(Adb adb, AdbDevice device, string apk,
        IReadOnlyList<string> levels, string backupRoot, IProgress<string>? status, CancellationToken ct)
    {
        var outcome = await InstallApkAsync(adb, device, apk, backupRoot, status, ct);
        await PushLevelsAsync(adb, device, levels, status, ct);
        return outcome;
    }

    /// <summary>
    /// Pushes the level bundles that the headset does not have yet: a bundle counts as there when its size matches and
    /// the stamp next to it (the workspace's &lt;bundle&gt;.stamp) is the same. Each goes to a temporary name first,
    /// so a pull of the cable leaves no half bundle the game would try to load.
    /// </summary>
    public static async Task PushLevelsAsync(Adb adb, AdbDevice device, IReadOnlyList<string> levels,
        IProgress<string>? status, CancellationToken ct)
    {
        if (levels.Count == 0)
            return;
        await adb.ShellAsync(device.Serial, $"mkdir -p {MapsDir}", ct);
        var needed = 0L;
        var pending = new List<string>();
        foreach (var level in levels)
        {
            var name = Path.GetFileName(level);
            var stamp = File.Exists(level + ".stamp") ? File.ReadAllText(level + ".stamp").Trim() : "";
            var remote = await adb.ShellAsync(device.Serial,
                $"stat -c %s {MapsDir}/{name} 2>/dev/null; cat {MapsDir}/.{name}.stamp 2>/dev/null", ct);
            var lines = remote.Split('\n', StringSplitOptions.TrimEntries);
            if (lines.Length >= 2 && lines[0] == new FileInfo(level).Length.ToString() && lines[1] == stamp && stamp.Length > 0)
                continue;
            pending.Add(level);
            needed += new FileInfo(level).Length;
        }
        if (pending.Count == 0)
            return;

        // df -k: 1K blocks; the column "Available" of the /sdcard line
        var free = await adb.ShellAsync(device.Serial, "df -k /sdcard | tail -1", ct);
        var columns = free.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (columns.Length >= 4 && long.TryParse(columns[3], out var freeKb) && freeKb * 1024 < needed + (512L << 20))
            throw new BuildException($"The headset has no room for the levels: {needed >> 30} GB needed, {freeKb >> 20} GB free",
                free) { Code = "quest-storage-levels" };

        for (var i = 0; i < pending.Count; i++)
        {
            var level = pending[i];
            var name = Path.GetFileName(level);
            status?.Report($"levels:{i + 1}/{pending.Count}");
            await adb.ShellAsync(device.Serial, $"rm -f {MapsDir}/{name} {MapsDir}/.{name}.stamp {MapsDir}/.{name}.part", ct);
            var push = await adb.RunAsync(device.Serial, ["push", level, $"{MapsDir}/.{name}.part"], ct);
            if (push.ExitCode != 0)
                throw new BuildException($"Copying the levels to the headset failed ({name})", push.TailText) { Code = "quest-levels" };
            await adb.ShellAsync(device.Serial, $"mv {MapsDir}/.{name}.part {MapsDir}/{name}", ct);
            var stamp = File.Exists(level + ".stamp") ? File.ReadAllText(level + ".stamp").Trim() : "";
            await adb.ShellAsync(device.Serial, $"echo {stamp} > {MapsDir}/.{name}.stamp", ct);
        }
        // The game may replace its own files: pushed ones belong to the shell user
        await adb.ShellAsync(device.Serial, $"chmod -R 777 {MapsDir}", ct);
    }

    private static async Task<InstallOutcome> InstallApkAsync(Adb adb, AdbDevice device, string apk, string backupRoot,
        IProgress<string>? status, CancellationToken ct)
    {
        if (!device.Ready)
            throw new BuildException(device.Unauthorized
                ? "The headset has not allowed USB debugging yet: put it on and accept the prompt"
                : $"The headset is {device.State}") { Code = device.Unauthorized ? "quest-unauthorized" : "quest-offline" };

        // An asleep headset accepts the APK but does not install it until it wakes (seen: ten minutes of waiting)
        await adb.ShellAsync(device.Serial, "input keyevent KEYCODE_WAKEUP", ct);

        if (await adb.IsRunningAsync(device.Serial, Package, ct))
        {
            status?.Report("stop");
            await adb.ShellAsync(device.Serial, $"am force-stop {Package}", ct);
        }

        status?.Report("install");
        var result = await adb.RunAsync(device.Serial, ["install", "-r", apk], ct);
        var output = result.TailText;
        if (result.ExitCode == 0 && output.Contains("Success", StringComparison.Ordinal))
            return InstallOutcome.Installed;

        if (output.Contains("INSTALL_FAILED_UPDATE_INCOMPATIBLE") || output.Contains("signatures do not match"))
        {
            await ReinstallKeepingDataAsync(adb, device, apk, backupRoot, status, ct);
            return InstallOutcome.ReinstalledWithData;
        }
        if (output.Contains("INSTALL_FAILED_INSUFFICIENT_STORAGE"))
            throw new BuildException("The headset has no room for the game (about 1 GB for the app, 14 GB for the levels)", output) { Code = "quest-storage" };
        if (output.Contains("INSTALL_FAILED_VERSION_DOWNGRADE"))
        {
            // An older port version than the one installed: allowed, the player chose to build it
            var downgrade = await adb.RunAsync(device.Serial, ["install", "-r", "-d", apk], ct);
            if (downgrade.ExitCode == 0 && downgrade.TailText.Contains("Success", StringComparison.Ordinal))
                return InstallOutcome.Installed;
            output = downgrade.TailText;
        }
        throw new BuildException("Installing on the headset failed", output) { Code = "quest-install" };
    }

    /// <summary>
    /// Removes the game from the headset; its data (saves, PeakVR settings, Steam login, cosmetics), which Android
    /// deletes with the app, is copied to a new folder in <paramref name="backupRoot"/> first. Returns that folder, or
    /// null when the headset had no data. A headset without the game is fine.
    /// </summary>
    public static async Task<string?> UninstallAsync(Adb adb, AdbDevice device, string backupRoot, IProgress<string>? status,
        CancellationToken ct)
    {
        if (!device.Ready)
            throw new BuildException(device.Unauthorized
                ? "The headset has not allowed USB debugging yet: put it on and accept the prompt"
                : $"The headset is {device.State}") { Code = device.Unauthorized ? "quest-unauthorized" : "quest-offline" };
        await adb.ShellAsync(device.Serial, "input keyevent KEYCODE_WAKEUP", ct);
        if (await adb.IsRunningAsync(device.Serial, Package, ct))
        {
            status?.Report("stop");
            await adb.ShellAsync(device.Serial, $"am force-stop {Package}", ct);
        }

        var (backup, hasData) = await BackupDataAsync(adb, device, backupRoot, status, ct);
        status?.Report("uninstall");
        var result = await adb.RunAsync(device.Serial, ["uninstall", Package], ct);
        var output = result.TailText;
        if (!output.Contains("Success", StringComparison.Ordinal) && !output.Contains("Unknown package", StringComparison.Ordinal) &&
            !output.Contains("DELETE_FAILED_INTERNAL_ERROR", StringComparison.Ordinal))
            throw new BuildException("Removing the game from the headset failed", output) { Code = "quest-uninstall" };
        if (hasData)
            return backup;
        FileOps.DeleteDirectory(backup);
        return null;
    }

    /// <summary>Copies the game's data from the headset into a new dated folder in <paramref name="backupRoot"/></summary>
    private static async Task<(string Backup, bool HasData)> BackupDataAsync(Adb adb, AdbDevice device, string backupRoot,
        IProgress<string>? status, CancellationToken ct)
    {
        status?.Report("backup");
        var backup = Path.Combine(backupRoot, $"quest-data-{DateTime.Now:yyyyMMdd-HHmmss}");
        Directory.CreateDirectory(backup);
        // Everything but the level bundles (14 GB, made again from the game on the computer)
        var entries = (await adb.ShellAsync(device.Serial, $"ls -A {DataDir} 2>/dev/null", ct))
            .Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Where(e => e != "maps" && !e.Contains("No such file", StringComparison.Ordinal)).ToList();
        var hasData = entries.Count > 0;
        if (hasData)
        {
            var files = Path.Combine(backup, "files");
            Directory.CreateDirectory(files);
            foreach (var entry in entries)
            {
                var pull = await adb.RunAsync(device.Serial, ["pull", $"{DataDir}/{entry}", files], ct);
                if (pull.ExitCode != 0)
                    throw new BuildException("Could not copy the game's data from the headset; nothing was changed",
                        pull.TailText) { Code = "quest-backup" };
            }
            Log.Info($"headset data saved in {backup}");
        }
        return (backup, hasData);
    }

    private static async Task ReinstallKeepingDataAsync(Adb adb, AdbDevice device, string apk, string backupRoot,
        IProgress<string>? status, CancellationToken ct)
    {
        var (backup, hasData) = await BackupDataAsync(adb, device, backupRoot, status, ct);

        status?.Report("uninstall");
        await adb.RunAsync(device.Serial, ["uninstall", Package], ct);
        status?.Report("install");
        var install = await adb.RunAsync(device.Serial, ["install", apk], ct);
        if (install.ExitCode != 0 || !install.TailText.Contains("Success", StringComparison.Ordinal))
            throw new BuildException($"Installing on the headset failed; the game's data is saved in {backup}",
                install.TailText) { Code = "quest-install" };

        if (hasData)
        {
            status?.Report("restore");
            await adb.ShellAsync(device.Serial, $"mkdir -p {DataDir}", ct);
            // adb pull put the folder itself into the backup: push its content back
            var restore = await adb.RunAsync(device.Serial, ["push", Path.Combine(backup, "files") + "/.", DataDir], ct);
            if (restore.ExitCode != 0)
                throw new BuildException($"The game is installed, but its data could not be put back; it is saved in {backup}",
                    restore.TailText) { Code = "quest-restore" };
            // Pushed files belong to the shell user; the game must be able to replace them when it saves
            await adb.ShellAsync(device.Serial, $"chmod -R 777 {DataDir}", ct);
        }
    }
}
