using System;
using System.IO;
using System.Linq;
using System.Text;

namespace WinCrashDoctor
{
    /// <summary>
    /// --undo-selftest &lt;out&gt;: changes recorded by an earlier version (former Optimise page) can still be undone, and
    /// a forged journal cannot write anywhere else. Writes one per-user value (Game Mode) and puts it back.
    /// </summary>
    internal static class UndoSelfTest
    {
        private const string GameBar = @"Software\Microsoft\GameBar";
        private const string GameMode = "AutoGameModeEnabled";

        public static int Run(string outPath)
        {
            Localizer.Current = AppLang.FR;
            var sb = new StringBuilder();
            int bad = 0;
            Action<string, bool> expect = (label, ok) => { if (!ok) bad++; sb.AppendLine((ok ? "[OK]   " : "[FAIL] ") + label); };

            // Allowlist: exactly the keys the former page wrote
            expect("clé de réglage autorisée", RetiredFeatures.IsRevertableKey(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager"));
            expect("clé machine (Recall) autorisée", RetiredFeatures.IsRevertableKey(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\WindowsAI"));
            expect("clé StartupApproved autorisée", RetiredFeatures.IsRevertableKey(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run"));
            expect("sous-clé de StartupApproved refusée", !RetiredFeatures.IsRevertableKey(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run\x"));
            expect("clé Run refusée", !RetiredFeatures.IsRevertableKey(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run"));
            expect("clé quelconque refusée", !RetiredFeatures.IsRevertableKey(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\Tcpip"));

            // The former operations are gone
            string fr, en;
            expect("ancienne opération refusée", !DiagnosticsEngine.ExecuteFixOperationInProc("opt_game_mode_apply", out fr, out en));

            // "Undo" on a fix card: only for what Byeblue itself turned on, and not twice
            var now = DateTime.Now;
            Func<string, int, JournalEntry> did = (op, minutesAgo) => new JournalEntry { Id = op + minutesAgo, FixId = "mpo", Op = op, Ok = true, Reversible = true, Time = now.AddMinutes(-minutesAgo), Changes = new System.Collections.Generic.List<ChangeRecord> { new ChangeRecord() } };
            Func<JournalEntry[], JournalEntry> undoable = log => History.UndoableApply("mpo", log.ToList());
            JournalEntry applied = did("mpo_apply", 10), reverted = did("mpo_apply", 10), failed = did("mpo_apply", 5);
            reverted.RevertedAt = now;
            failed.Ok = false;
            expect("carte : dernière application proposée à l'annulation, échecs ignorés", undoable(new[] { did("mpo_apply", 90), failed, applied }) == applied);
            expect("carte : rien à annuler sans trace de Byeblue", undoable(new JournalEntry[0]) == null && History.UndoableApply("hags", new[] { applied }.ToList()) == null);
            expect("carte : rien à annuler si déjà annulé ou restauré depuis", undoable(new[] { reverted }) == null
                && undoable(new[] { applied, did("mpo_restore", 5) }) == null && undoable(new[] { applied, did("restore_snapshot", 5) }) == null);

            // Registry: a value changed by an earlier version goes back to its exact previous state
            string before = ReadGameMode();
            try
            {
                ChangeRecorder.Begin();
                ChangeRecorder.Registry(Microsoft.Win32.RegistryHive.CurrentUser, GameBar, GameMode);
                var changes = ChangeRecorder.End();
                using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(GameBar))
                    k.SetValue(GameMode, before == "0" ? 1 : 0, Microsoft.Win32.RegistryValueKind.DWord);
                bool changed = ReadGameMode() != before;
                string err;
                int undone = ChangeRecorder.Revert(changes, out err);
                expect("annulation exacte (avant=" + (before ?? "absent") + ", après=" + (ReadGameMode() ?? "absent") + ")", changed && undone == 1 && ReadGameMode() == before);
            }
            catch (Exception ex) { expect("annulation : " + ex.Message, false); }

            RecycleChecks(expect);

            sb.AppendLine();
            sb.AppendLine(bad == 0 ? "TOUT EST CONFORME" : bad + " ÉCART(S)");
            File.WriteAllText(outPath, sb.ToString(), new UTF8Encoding(false));
            return bad;
        }

        /// <summary>A Recycle Bin entry written by hand (format 2) is put back; a forged record is refused.</summary>
        private static void RecycleChecks(Action<string, bool> expect)
        {
            string home = Path.Combine(Path.GetTempPath(), "byeblue-undo-" + Guid.NewGuid().ToString("N"));
            string info = null, data = null;
            try
            {
                Directory.CreateDirectory(home);
                string target = Path.GetFullPath(Path.Combine(home, "notes.txt"));
                string bin = RetiredFeatures.BinFolder(target);
                Directory.CreateDirectory(bin);
                string id = Guid.NewGuid().ToString("N").Substring(0, 6).ToUpperInvariant() + ".txt";
                info = Path.Combine(bin, "$I" + id);
                data = Path.Combine(bin, "$R" + id);
                File.WriteAllText(data, "contenu");
                byte[] name = Encoding.Unicode.GetBytes(target + "\0");
                File.WriteAllBytes(info, BitConverter.GetBytes(2L).Concat(BitConverter.GetBytes(7L)).Concat(BitConverter.GetBytes(DateTime.Now.ToFileTime()))
                    .Concat(BitConverter.GetBytes(name.Length / 2)).Concat(name).ToArray());

                expect("corbeille : enregistrement pour un autre fichier refusé",
                    RetiredFeatures.RestoreRecycled(new ChangeRecord { Kind = "recycle", FilePath = Path.Combine(home, "autre.txt"), BackupPath = info }) != null);
                expect("corbeille : fichier hors corbeille refusé",
                    RetiredFeatures.RestoreRecycled(new ChangeRecord { Kind = "recycle", FilePath = @"C:\Windows\System32\x.dll", BackupPath = Path.Combine(home, "$Ixyz.dll") }) != null);
                string why = RetiredFeatures.RestoreRecycled(new ChangeRecord { Kind = "recycle", FilePath = target, BackupPath = info });
                expect("corbeille : élément remis en place" + (why != null ? " (" + why + ")" : ""),
                    why == null && File.Exists(target) && File.ReadAllText(target) == "contenu" && !File.Exists(info) && !File.Exists(data));
            }
            catch (Exception ex) { expect("corbeille : " + ex.Message, false); }
            finally
            {
                try { if (info != null) File.Delete(info); if (data != null) File.Delete(data); Directory.Delete(home, true); } catch (Exception) { }
            }
        }

        private static string ReadGameMode()
        {
            using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(GameBar))
            {
                object v = k != null ? k.GetValue(GameMode) : null;
                return v != null ? Convert.ToString(v) : null;
            }
        }
    }
}
