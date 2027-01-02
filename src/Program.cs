using System;
using System.Reflection;
using System.Windows;

[assembly: AssemblyTitle("Byeblue")]
[assembly: AssemblyDescription("Windows Crash & Minidump Diagnostics, Hardware Check, AI Advisor & Native MCP Server")]
[assembly: AssemblyProduct("Byeblue")]
[assembly: AssemblyVersion("8.4.1.0")]
[assembly: AssemblyFileVersion("8.4.1.0")]

namespace WinCrashDoctor
{
    public static class Program
    {
        [STAThread]
        public static int Main(string[] args)
        {
            AppDomain.CurrentDomain.UnhandledException += (s, e) =>
                Log.Error(e.ExceptionObject as Exception, "Unhandled (terminating=" + e.IsTerminating + ")");
            System.Threading.Tasks.TaskScheduler.UnobservedTaskException += (s, e) =>
            {
                Log.Error(e.Exception, "Unobserved task exception");
                e.SetObserved();
            };

            // Click on a notification: byeblue: link. First and alone, whatever follows it is ignored.
            string open = null;
            if (args != null && args.Length >= 1 && args[0] == WindowsToast.OpenArg)
            {
                open = args.Length >= 2 ? WindowsToast.CommandOf(args[1]) : null;
                args = new string[0];
            }

            if (args != null && args.Length >= 1 && args[0] == "--mcp")
            {
                return McpServer.RunStdioLoop();
            }

            if (args != null && args.Length >= 2)
            {
                if (args[0] == "--elevated-op")
                {
                    string mFr, mEn;
                    bool ok = DiagnosticsEngine.ExecuteFixOperation(args[1], out mFr, out mEn);
                    return ok ? 0 : 1;
                }
                if (args[0] == "--analyze-dump" && args.Length >= 3)
                {
                    // Diagnostic helper: decode one .dmp and write the result as JSON.
                    var item = MinidumpAnalyzer.AnalyzeDumpFile(args[1]);
                    var ser = new System.Web.Script.Serialization.JavaScriptSerializer();
                    System.IO.File.WriteAllText(args[2], item == null ? "null" : ser.Serialize(item), System.Text.Encoding.UTF8);
                    return item == null ? 1 : 0;
                }
                if (args[0] == "--elevated-batch" && args.Length >= 3)
                    return FixRunner.ElevatedBatchMain(args[1], args[2]);
                if (args[0] == "--elevated-revert")
                    return FixRunner.ElevatedRevertMain(args[1]);
                if (args[0] == "--ai-selftest" && args.Length >= 3)
                {
                    // Diagnostic helper: one tiny request with an intentionally invalid key; the error text proves
                    // the provider stack (SDK, TLS, endpoint) works. Never reads the saved key.
                    var provider = (AiProviderType)Enum.Parse(typeof(AiProviderType), args[1], true);
                    var reply = AiAssistant.StreamAsync(provider, provider == AiProviderType.Claude ? "sk-ant-api03-invalid-selftest-key" : "invalid-selftest-key", null, "Say OK.", null, System.Threading.CancellationToken.None).GetAwaiter().GetResult();
                    System.IO.File.WriteAllText(args[2], (reply.Ok ? "OK: " : "ERR: ") + reply.Text, System.Text.Encoding.UTF8);
                    return 0;
                }
                if (args[0] == "--undo-selftest" && args.Length >= 2)
                    return UndoSelfTest.Run(args[1]);
                if (args[0] == "--detect-selftest" && args.Length >= 2)
                    return WinCrashDoctor.Detection.DetectionSelfTest.Run(args[1]);
                if (args[0] == "--parse-selftest" && args.Length >= 2)
                    return ParseSelfTest.Run(args[1]);
                if (args[0] == "--ui-selftest" && args.Length >= 2)
                    return MainWindow.RunUiSelfTest(args[1]);
                if (args[0] == "--update-selftest" && args.Length >= 2)
                    return UpdateSelfTest.Run(args[1]);
                if (args[0] == "--recorder-selftest" && args.Length >= 2)
                    return RecorderSelfTest.Run(args[1]);
                if (args[0] == "--recorder-selftest-child" && args.Length >= 2)
                    return RecorderSelfTest.Record(args[1]);
                if (args[0] == "--driver-update-selftest" && args.Length >= 2)
                    return DriverUpdateSelfTest.Run(args[1]);
                if (args[0] == "--deep-analyze")
                {
                    // Diagnostic helper: run WinDbg !analyze on one dump (fills the analysis cache).
                    var r = DeepAnalyzer.Analyze(args[1]);
                    return r.Ok ? 0 : 1;
                }
                if (args[0] == "--scan-admin-pipe")
                {
                    bool ok = DiagnosticsEngine.RunAdminDeepScanToPipe(args[1]);
                    return ok ? 0 : 1;
                }
                if (args[0] == "--screenshot")
                {
                    string outDir = args[1];
                    // --live: real screen pixels (acrylic, shadow, wallpaper around), which RenderTargetBitmap cannot capture
                    bool live = Array.IndexOf(args, "--live") > 0;
                    WindowShell.ForceSolidBackground = !live || Array.IndexOf(args, "--backdrop") > 0; // the app then draws its own caption buttons
                    Localizer.ReadOnlySettings = true;       // captures must never alter the user's settings
                    ThemeManager.ForceHighContrast = Array.IndexOf(args, "--high-contrast") > 0; // contrast-theme palette, system colours
                    AppSettings sSaved = Localizer.LoadSettings();
                    // Capture-only language override (in memory; settings are read-only here): --lang fr|en|es|de|it|pt|pl|nl|tr|ru|uk|zh|ja|ko|qps
                    int langArg = Array.IndexOf(args, "--lang");
                    if (langArg > 0 && langArg + 1 < args.Length)
                    {
                        // "qps" = pseudo-language for layout checks (accented, ~40% longer English, see Localizer.Pseudo)
                        Localizer.Pseudo = args[langArg + 1] == "qps";
                        AppLang? chosen = Localizer.Pseudo ? AppLang.EN : Localizer.FromCode(args[langArg + 1]);
                        if (chosen.HasValue) { sSaved.Language = (int)chosen.Value; Localizer.Current = chosen.Value; }
                    }
                    Application sApp = new Application();
                    MainWindow sWin = new MainWindow(sSaved);

                    // Optional capture-only overrides (never persisted): --theme light|dark, --collapsed, --high-contrast
                    int themeArg = Array.IndexOf(args, "--theme");
                    if (themeArg > 0 && themeArg + 1 < args.Length)
                        ThemeManager.ApplyTheme(sWin, args[themeArg + 1] == "light" ? AppThemeMode.Light : AppThemeMode.Dark);
                    bool captureCollapsed = Array.IndexOf(args, "--collapsed") > 0;

                    sWin.Loaded += async (s, e) =>
                    {
                        if (live)
                        {
                            sWin.Topmost = true;
                            sWin.Activate();
                            System.Windows.Forms.Cursor.Position = new System.Drawing.Point(0, 0); // no hover, no tooltip
                        }
                        // --backdrop <image of the screen>: stands in for the acrylic on a machine without graphics acceleration
                        int backArg = Array.IndexOf(args, "--backdrop");
                        if (backArg > 0 && backArg + 1 < args.Length)
                            ((System.Windows.Controls.Panel)sWin.Content).Background = new System.Windows.Media.ImageBrush(
                                new System.Windows.Media.Imaging.BitmapImage(new Uri(args[backArg + 1])))
                            {
                                ViewboxUnits = System.Windows.Media.BrushMappingMode.RelativeToBoundingBox,
                                Viewbox = new Rect(sWin.Left / SystemParameters.PrimaryScreenWidth, sWin.Top / SystemParameters.PrimaryScreenHeight,
                                    sWin.ActualWidth / SystemParameters.PrimaryScreenWidth, sWin.ActualHeight / SystemParameters.PrimaryScreenHeight)
                            };
                        if (captureCollapsed) sWin.SetSidebarCollapsedForCapture(true);
                        await System.Threading.Tasks.Task.Delay(3200);
                        Window overDialog = null;   // a question window, drawn over the main one
                        Action<string> capture = (fileName) =>
                        {
                            sWin.UpdateLayout();
                            if (live)
                            {
                                const int around = 40;
                                Point a = sWin.PointToScreen(new Point(0, 0)), z = sWin.PointToScreen(new Point(sWin.ActualWidth, sWin.ActualHeight));
                                using (var bmp = new System.Drawing.Bitmap((int)(z.X - a.X) + 2 * around, (int)(z.Y - a.Y) + 2 * around))
                                {
                                    using (var gr = System.Drawing.Graphics.FromImage(bmp))
                                        gr.CopyFromScreen((int)a.X - around, (int)a.Y - around, 0, 0, bmp.Size);
                                    bmp.Save(System.IO.Path.Combine(outDir, fileName), System.Drawing.Imaging.ImageFormat.Png);
                                }
                                return;
                            }
                            int w = (int)sWin.ActualWidth; if (w <= 0) w = 1190;
                            int h = (int)sWin.ActualHeight; if (h <= 0) h = 810;
                            // --scale 2: twice the pixels, for the web site
                            int scaleArg = Array.IndexOf(args, "--scale"), scale = 1;
                            if (scaleArg > 0 && scaleArg + 1 < args.Length) int.TryParse(args[scaleArg + 1], out scale);
                            scale = Math.Max(1, Math.Min(4, scale));
                            var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap(w * scale, h * scale, 96 * scale, 96 * scale, System.Windows.Media.PixelFormats.Pbgra32);
                            rtb.Render(sWin);
                            if (overDialog != null)
                            {
                                double ow = overDialog.ActualWidth, oh = overDialog.ActualHeight;
                                var dv = new System.Windows.Media.DrawingVisual();
                                using (var dc = dv.RenderOpen())
                                    dc.DrawRectangle(new System.Windows.Media.VisualBrush(overDialog), null, new Rect((w - ow) / 2, (h - oh) / 2, ow, oh));
                                rtb.Render(dv);
                            }
                            var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
                            enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(rtb));
                            using (var fs = System.IO.File.Create(System.IO.Path.Combine(outDir, fileName)))
                            {
                                enc.Save(fs);
                            }
                        };

                        try
                        {
                            Func<int, string, System.Threading.Tasks.Task> shot = async (tab, name) =>
                            {
                                if (tab >= 0) sWin.SwitchTab(tab);
                                await System.Threading.Tasks.Task.Delay(450);
                                capture(name);
                            };

                            await shot(0, "v6_1_accueil.png");
                            await shot(1, "v6_1b_enquete.png");
                            sWin.CaptureSubView("investigation-bottom");
                            await shot(-1, "v6_1c_enquete_bas.png");
                            await shot(2, "v6_2_crashs.png");
                            sWin.CaptureSubView("crash-drawer-bottom");
                            await shot(-1, "v6_2b_crashs_detail_bas.png");
                            sWin.CaptureSubView("crashes-same");
                            await shot(-1, "v6_2c_crashs_identiques.png");
                            sWin.CaptureSubView("crashes-guide");
                            await shot(-1, "v6_3_crashs_pannes.png");
                            sWin.CaptureSubView("crashes-list");
                            await shot(3, "v6_4_materiel.png");
                            sWin.CaptureSubView("conflicts-bottom");
                            await shot(-1, "v6_4b_materiel_conflits_bas.png");
                            sWin.SwitchHealthSubTab(2);
                            await System.Threading.Tasks.Task.Delay(6000);
                            await shot(-1, "v6_5_materiel_systeme.png");
                            sWin.SwitchHealthSubTab(3);
                            await shot(-1, "v6_5b_materiel_pilotes.png");
                            if (await sWin.OpenGpuCurveForCapture())     // only with MSI Afterburner and an NVIDIA card
                            {
                                await shot(-1, "v6_5e_materiel_courbe_gpu.png");
                                sWin.ShowGpuCurveProfileForCapture(null);
                                await shot(-1, "v6_5f_materiel_courbe_gpu_profil.png");
                                sWin.CaptureSubView("gpu-curve-bottom");
                                await shot(-1, "v6_5g_materiel_courbe_gpu_valeurs.png");
                            }
                            sWin.SwitchHealthSubTab(0);
                            await shot(4, "v6_6_correctifs.png");
                            sWin.CaptureSubView("fixes-bottom");
                            await shot(-1, "v6_6b_correctifs_bas.png");
                            await shot(5, "v6_7_outils.png");
                            sWin.CaptureSubView("tools-report");
                            await shot(-1, "v6_8_outils_rapport.png");
                            sWin.CaptureSubView("tools-history");
                            await shot(-1, "v6_8b_outils_historique.png");
                            sWin.ExportAllReportsTo(outDir);
                            sWin.CaptureSubView("tools-windows");
                            await shot(6, "v6_9_parametres.png");

                            sWin.SwitchTab(0);
                            sWin.StartOnboarding();
                            await shot(-1, "v6_10_bienvenue_1.png");
                            sWin.NextOnboardingStep();
                            await shot(-1, "v6_11_bienvenue_2.png");
                            sWin.NextOnboardingStep();
                            await shot(-1, "v6_12_bienvenue_3.png");
                            sWin.NextOnboardingStep();
                            await shot(-1, "v6_12b_bienvenue_4.png");
                            sWin.NextOnboardingStep();
                            await shot(-1, "v6_12c_bienvenue_5.png");
                            sWin.EndOnboarding();
                            sWin.StartOnboarding(true); // after an update: only the new screens
                            await shot(-1, "v6_12d_nouveautes.png");
                            sWin.EndOnboarding();

                            foreach (bool warning in new[] { false, true })
                            {
                                overDialog = sWin.ShowConfirmForCapture(warning);
                                await shot(-1, warning ? "v6_15_question_avertissement.png" : "v6_15_question.png");
                                sWin.HideConfirmForCapture(overDialog);
                                overDialog = null;
                            }
                            overDialog = sWin.ShowPcChangeForCapture();
                            await shot(-1, "v6_15_changement.png");
                            sWin.HideConfirmForCapture(overDialog);
                            overDialog = null;
                            sWin.ShowToastPreviewForCapture();
                            await shot(-1, "v6_13_toasts.png");
                            sWin.ShowUpdateForCapture();
                            await shot(-1, "v6_14_mise_a_jour.png");
                        }
                        catch (Exception ex) { Log.Warn(ex); }
                        finally
                        {
                            Environment.Exit(0);
                        }
                    };
                    sApp.Run(sWin);
                    return 0;
                }
            }

            AppSettings saved = Localizer.LoadSettings();
            if (Enum.IsDefined(typeof(AppLang), saved.Language))
                Localizer.Current = (AppLang)saved.Language;
            else
                Localizer.Current = Localizer.DetectSystemLanguage();

            // Started by Windows at logon (Settings › Start with Windows): live in the tray, no window.
            bool trayStart = args != null && Array.IndexOf(args, Autostart.TrayArg) >= 0;
            if (trayStart && (!saved.TraySentinelEnabled || RunningWindow.Exists())) return 0;
            // Opened by hand while the Sentinel keeps it running: show that window rather than a second copy.
            if ((args == null || args.Length == 0) && RunningWindow.ShowExisting(open)) return 0;

            Application app = new Application();
            app.DispatcherUnhandledException += (s, e) =>
            {
                // Keep the app alive on UI-thread faults (async void handlers, render code) and leave a trace.
                Log.Error(e.Exception, "Dispatcher unhandled exception");
                e.Handled = true;
            };
            MainWindow win = new MainWindow(saved);
            Autostart.RefreshPathIfEnabled();
            RunningWindow.Listen(cmd => win.Dispatcher.Invoke(new Action(() =>
            {
                if (cmd == null) win.BringBack(); else win.NavigateFromTray(cmd);
            })));
            if (open != null) win.Loaded += (s, e) => win.NavigateFromTray(open);

            // After an in-app update: say so once the window is up. Either way, remove the exes left aside by
            // earlier updates (a few seconds later: the previous process may still be closing).
            int updatedArg = args != null ? Array.IndexOf(args, SelfUpdate.UpdatedArg) : -1;
            if (updatedArg >= 0 && updatedArg + 1 < args.Length)
            {
                string updatedTo = args[updatedArg + 1];
                win.Loaded += (s, e) => win.ShowUpdatedToast(updatedTo);
            }
            System.Threading.Tasks.Task.Delay(updatedArg >= 0 ? 4000 : 1000).ContinueWith(t => SelfUpdate.CleanupOld());
            // Opened by hand (not at logon): an older version left running, typically in the tray, is offered to be closed.
            if (!trayStart) win.Loaded += (s, e) => win.OfferToCloseOlderCopies();

            if (trayStart)
            {
                app.ShutdownMode = ShutdownMode.OnMainWindowClose;
                app.MainWindow = win;
                win.StartInTray();
                app.Run();
                return 0;
            }
            app.Run(win);
            return 0;
        }
    }
}
