using PeakQuest.Builder.Quest;

namespace PeakQuest.Builder.Tests;

public sealed class InstallerTests
{
    /// <summary>The first universal APK is signed with ovrport's key, so it cannot replace a Quest-only one: the game is
    /// removed and installed again. Android deletes files/ with the app; the levels (~14 GB) go aside on the headset's
    /// own storage first and come back after, instead of being pushed again over USB</summary>
    [Fact]
    public async Task SignatureChange_KeepsTheLevelsOnTheHeadset()
    {
        if (OperatingSystem.IsWindows())
            return; // the fake adb is a shell script
        var dir = Path.Combine(Path.GetTempPath(), "peakquest-installer-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var log = Path.Combine(dir, "adb.log");
            var adbPath = Path.Combine(dir, "adb");
            File.WriteAllText(adbPath, $$"""
                #!/bin/sh
                echo "$*" >> "{{log}}"
                case "$*" in
                  *"install -r"*) echo "Failure [INSTALL_FAILED_UPDATE_INCOMPATIBLE: signatures do not match]"; exit 1 ;;
                  *pidof*) exit 1 ;;
                  *"{{QuestInstaller.LevelsAside}}"*) echo kept ;;
                  *uninstall*|*" install "*) echo Success ;;
                esac
                exit 0
                """.Replace("\r\n", "\n"));
            File.SetUnixFileMode(adbPath, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            var apk = Path.Combine(dir, "PEAK-VR.apk");
            File.WriteAllText(apk, "apk");
            var codes = new List<string>();

            var outcome = await QuestInstaller.InstallAsync(new Adb(adbPath), new AdbDevice("SERIAL", "device", "Quest 3"),
                apk, [], Path.Combine(dir, "backup"), new SyncProgress(codes), CancellationToken.None);

            Assert.Equal(InstallOutcome.ReinstalledWithData, outcome);
            var lines = File.ReadAllLines(log);
            int Index(Func<string, bool> match) => Array.FindIndex(lines, l => match(l));
            var aside = Index(l => l.Contains($"mv {QuestInstaller.MapsDir} {QuestInstaller.LevelsAside}"));
            var uninstall = Index(l => l.Contains("uninstall " + QuestInstaller.Package));
            var install = Index(l => l.Contains(" install ") && !l.Contains("install -r"));
            var back = Index(l => l.Contains($"mv {QuestInstaller.LevelsAside} {QuestInstaller.MapsDir}"));
            Assert.True(aside >= 0 && aside < uninstall, string.Join('\n', lines));
            Assert.True(uninstall < install && install < back, string.Join('\n', lines));
            Assert.Contains("signature-notice", codes);
            Assert.Contains("levels-aside", codes);
            Assert.Contains("levels-back", codes);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    /// <summary>
    /// The key-change reinstall on Quest (21.12.2026): after the fresh install, adb push refuses some files
    /// ("remote fchown failed"). The data still goes back: folders made through the shell, the Steam login first,
    /// a refused file written through exec-in "cat >"; a file that cannot be written at all is reported, not thrown,
    /// and the levels still come back.
    /// </summary>
    [Fact]
    public async Task SignatureChange_RestoresDataWhenPushIsRefused()
    {
        if (OperatingSystem.IsWindows())
            return; // the fake adb is a shell script
        var dir = Path.Combine(Path.GetTempPath(), "peakquest-restore-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var log = Path.Combine(dir, "adb.log");
            var written = Path.Combine(dir, "written");
            var adbPath = Path.Combine(dir, "adb");
            File.WriteAllText(adbPath, $$"""
                #!/bin/sh
                echo "$*" >> "{{log}}"
                case "$*" in
                  *"install -r"*) echo "Failure [INSTALL_FAILED_UPDATE_INCOMPATIBLE: signatures do not match]"; exit 1 ;;
                  *pidof*) exit 1 ;;
                  *"ls -A"*) printf 'steam-session.json\nPeakVR\nmaps\n' ;;
                  *" pull "*"steam-session.json"*) echo '{"token":1}' > "$5/steam-session.json" ;;
                  *" pull "*"/PeakVR"*) mkdir -p "$5/PeakVR/config" "$5/PeakVR/saves"
                    echo 'vr=1' > "$5/PeakVR/config/peakvr.cfg"
                    echo 'save-a' > "$5/PeakVR/saves/a.dat"
                    echo 'save-bad' > "$5/PeakVR/saves/bad.dat" ;;
                  *" push "*"/a.dat"*|*" push "*"/bad.dat"*) echo "adb: error: remote fchown failed"; exit 1 ;;
                  *"exec-in"*"bad.dat"*) cat > /dev/null; exit 1 ;;
                  *"exec-in"*) cat > "{{written}}" ;;
                  *"stat -c %s"*"a.dat"*) wc -c < "{{written}}" | tr -d ' ' ;;
                  *"{{QuestInstaller.LevelsAside}}"*) echo kept ;;
                  *uninstall*|*" install "*) echo Success ;;
                esac
                exit 0
                """.Replace("\r\n", "\n"));
            File.SetUnixFileMode(adbPath, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            var apk = Path.Combine(dir, "PEAK-VR.apk");
            File.WriteAllText(apk, "apk");
            var codes = new List<string>();

            var outcome = await QuestInstaller.InstallAsync(new Adb(adbPath), new AdbDevice("SERIAL", "device", "Quest 3"),
                apk, [], Path.Combine(dir, "backup"), new SyncProgress(codes), CancellationToken.None);

            Assert.Equal(InstallOutcome.ReinstalledWithData, outcome);
            var lines = File.ReadAllLines(log);
            var all = string.Join('\n', lines);
            int Index(Func<string, bool> match) => Array.FindIndex(lines, l => match(l));
            var mkdir = Index(l => l.Contains("mkdir -p") && l.Contains("PeakVR/saves"));
            var pushes = lines.Select((l, i) => (l, i)).Where(p => p.l.Contains(" push ")).ToList();
            Assert.True(mkdir >= 0 && mkdir < pushes[0].i, all);
            Assert.Contains("steam-session.json", pushes[0].l);
            Assert.Contains("peakvr.cfg", pushes[1].l);
            Assert.Equal("save-a\n", File.ReadAllText(written));
            Assert.Contains(lines, l => l.Contains("exec-in") && l.Contains($"{QuestInstaller.DataDir}/PeakVR/saves/a.dat"));
            Assert.Contains("restore-missing", codes);
            Assert.Contains("levels-back", codes);
            Assert.True(Index(l => l.Contains("chgrp -R ext_data_rw") && l.Contains("-type d")) > pushes[^1].i, all);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    /// <summary>IProgress without the thread pool: the codes are in the list when InstallAsync returns</summary>
    private sealed class SyncProgress(List<string> codes) : IProgress<string>
    {
        public void Report(string value)
        {
            lock (codes)
                codes.Add(value);
        }
    }
}
