using System.IO;
using System.Windows;
using System.Windows.Threading;

namespace Flix;

/// <summary>Un processo, una richiesta, la finestra M4. La chiusura della finestra termina il processo.</summary>
internal static class MenuSession
{
    internal static int ShowNotice(string message)
    {
        return Pump(session =>
        {
            session.Code = 1;
            session.Present(MenuProgressModel.Reject("", "", message, busy: false));
            session.MarkJobFinished();
        });
    }

    internal static int Run(MenuConversion.Request request)
    {
        return Pump(session => { _ = session.Execute(request); });
    }

    static int Pump(Action<Session> start)
    {
        var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var session = new Session(application);
        application.Startup += (_, _) => start(session);
        application.Run();
        return session.Code;
    }

    sealed class Session
    {
        readonly Application application;
        int windowClosed;
        int jobDone;
        internal int Code = 1;
        internal CancellationTokenSource? Job { get; private set; }
        internal MenuProgressWindow? Window { get; private set; }

        internal Session(Application application) { this.application = application; }

        internal void BindJob(CancellationTokenSource? job) => Job = job;

        internal async Task Execute(MenuConversion.Request request)
        {
            var trace = ConversionDiagnostics.BeginRequest();
            var job = new CancellationTokenSource();
            BindJob(job);
            var gate = new MenuProgressGate(this);
            MenuConversion.Outcome? terminal = null;
            try
            {
                ConversionDiagnostics.Log("conversion.request.start", new
                {
                    file = NameOf(request.File),
                    format = request.Format
                });
#if FLIX_LAB
                ArmLaboratoryCancel(job);
#endif
                if (!await gate.EnsureEnginesAsync(request, job).ConfigureAwait(true))
                {
                    Code = 1;
                    terminal = job.Token.IsCancellationRequested
                        ? new MenuConversion.Outcome(MenuConversion.Status.Cancelled, MenuConversion.CancelledMessage, null, null)
                        : new MenuConversion.Outcome(MenuConversion.Status.Error, "Prerequisiti mancanti.", null, null);
                    return;
                }
                var outcome = await MenuConversion.Execute(
                    request,
                    (path, format, token) => ConvertOne(path, format, token, (percent, _) => gate.Report(percent)),
                    message => gate.Notice(request, message),
                    job.Token,
                    onCompleted: gate.Complete).ConfigureAwait(true);
                terminal = outcome;
                Code = outcome.Succeeded ? 0 : 1;
                ConversionDiagnostics.Log("conversion.outcome", new
                {
                    status = outcome.Status.ToString(),
                    succeeded = outcome.Succeeded
                });
            }
            catch (OperationCanceledException)
            {
                Code = 1;
                terminal = new MenuConversion.Outcome(MenuConversion.Status.Cancelled, MenuConversion.CancelledMessage, null, null);
                ConversionDiagnostics.Log("conversion.cancel.result", new { cancelled = true });
                gate.Cancelled(request);
            }
            catch (TimeoutException ex)
            {
                Code = 1;
                terminal = new MenuConversion.Outcome(MenuConversion.Status.Error, ex.Message, null, null);
                ConversionDiagnostics.Log("conversion.timeout", new { error = ex.Message });
                Present(MenuProgressModel.Reject(NameOf(request.File), MenuProgressRouter.DisplayFormat(request.Format), ex.Message, busy: false));
            }
            catch (Exception ex)
            {
                Code = 1;
                terminal = new MenuConversion.Outcome(MenuConversion.Status.Error, ex.Message, null, null);
                ConversionDiagnostics.Log("conversion.exception", new { type = ex.GetType().Name, error = ex.Message });
                Present(MenuProgressModel.Reject(NameOf(request.File), MenuProgressRouter.DisplayFormat(request.Format), ex.Message, busy: false));
            }
            finally
            {
                if (terminal != null)
                {
                    ConversionDiagnostics.Log("conversion.terminal", new
                    {
                        status = terminal.Status.ToString(),
                        succeeded = terminal.Succeeded,
                        exitCode = Code
                    });
                }
                ConversionDiagnostics.Clear(trace);
                BindJob(null);
                job.Dispose();
                MarkJobFinished();
            }
        }

#if FLIX_LAB
        static void ArmLaboratoryCancel(CancellationTokenSource job)
        {
            string? raw = Environment.GetEnvironmentVariable("FLIX_TEST_CANCEL_AFTER_MS");
            if (!int.TryParse(raw, out int delay) || delay < 0) return;
            _ = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(delay, job.Token).ConfigureAwait(false);
                    ConversionDiagnostics.Log("conversion.cancel.requested", new { source = "laboratory", delayMs = delay });
                    job.Cancel();
                }
                catch (OperationCanceledException) { }
                catch (ObjectDisposedException) { }
            });
        }
#endif

        static async Task<ConversionResult> ConvertOne(string path, string format, CancellationToken token, Action<int, string>? percentProgress)
        {
            var results = await Task.Run(() => ConversionEngine.Convert([path], [format], token, null, percentProgress), token).ConfigureAwait(false);
            return results.Count == 1 ? results[0] : new ConversionResult(path, format, [], "Conversione non riuscita.");
        }

        internal void Present(MenuProgressModel model)
        {
            if (!application.Dispatcher.CheckAccess())
            {
                application.Dispatcher.Invoke(() => Present(model));
                return;
            }
            if (application.Dispatcher.HasShutdownStarted) return;
            if (Window != null)
            {
                Window.Attach(model);
                return;
            }
            var opened = MenuProgressWindow.ShowLive(model);
            Window = opened;
            application.MainWindow = opened;
            opened.Closed += (_, _) =>
            {
                Volatile.Write(ref windowClosed, 1);
                TryExit();
            };
        }

        internal void MarkJobFinished()
        {
            Volatile.Write(ref jobDone, 1);
            if (Window == null) Volatile.Write(ref windowClosed, 1);
            TryExit();
        }

        void TryExit()
        {
            if (Volatile.Read(ref windowClosed) != 1 || Volatile.Read(ref jobDone) != 1) return;
            if (application.Dispatcher.CheckAccess()) Shutdown();
            else application.Dispatcher.BeginInvoke(Shutdown);
        }

        void Shutdown()
        {
            if (!application.Dispatcher.HasShutdownStarted) application.Shutdown();
        }

        static string NameOf(string path)
        {
            try { return Path.GetFileName(path); }
            catch (ArgumentException) { return ""; }
        }
    }

    sealed class MenuProgressGate : IEngineAcquisitionProgress
    {
        readonly Session session;
        MenuProgressModel? model;
        MenuProgressWindow? window;
        int settled;
        int progressClosed;

        internal MenuProgressGate(Session session) { this.session = session; }

        internal async Task<bool> EnsureEnginesAsync(MenuConversion.Request request, CancellationTokenSource job)
        {
            var readiness = ConversionPlanner.Classify(request.File, request.Format, out string[] missing);
            ConversionDiagnostics.Log("planner.classify", new
            {
                format = request.Format,
                readiness = readiness.ToString(),
                missing,
                pandoc = EngineRuntime.HasPandoc,
                ffmpeg = EngineRuntime.HasFfmpeg,
                office = EngineRuntime.HasOffice
            });
            if (readiness == ConversionReadiness.Unsupported)
            {
                Show(MenuProgressModel.Reject(NameOf(request.File), MenuProgressRouter.DisplayFormat(request.Format),
                    "Formato non disponibile per questo file: " + request.Format.ToUpperInvariant() + ".", busy: false));
                return false;
            }
            Show(MenuProgressModel.Start(NameOf(request.File), MenuProgressRouter.DisplayFormat(request.Format), job,
                missing.Length == 0 ? MenuProgressWindow.PreparingConversionStatus : MenuProgressWindow.PrerequisiteStatus));
            if (missing.Length == 0) return true;

            const int maxPasses = 1;
            try
            {
                for (int pass = 0; pass <= maxPasses; pass++)
                {
                    if (missing.Length == 0) break;
                    if (pass == maxPasses)
                    {
                        Volatile.Write(ref settled, 1);
                        Show(MenuProgressModel.Reject(NameOf(request.File), MenuProgressRouter.DisplayFormat(request.Format),
                            "Prerequisiti ancora mancanti dopo l'acquisizione.", busy: false));
                        return false;
                    }
                    foreach (string engineId in missing)
                    {
                        job.Token.ThrowIfCancellationRequested();
                        var outcome = await EngineManager.EnsureAvailableAsync(
                            engineId,
                            userConsented: true,
                            this,
                            job.Token,
                            FlixInstallLayout.DetectOrDefault(),
                            simulateOnly: !EngineManager.IsRealAcquisitionEnabled(engineId)).ConfigureAwait(true);
                        if (!outcome.Success)
                        {
                            Volatile.Write(ref settled, 1);
                            Show(MenuProgressModel.Reject(NameOf(request.File), MenuProgressRouter.DisplayFormat(request.Format), outcome.Message, busy: false));
                            return false;
                        }
                    }
                    EngineRuntime.Refresh();
                    readiness = ConversionPlanner.Classify(request.File, request.Format, out missing);
                    ConversionDiagnostics.Log("planner.classify", new
                    {
                        format = request.Format,
                        readiness = readiness.ToString(),
                        missing,
                        pass
                    });
                }
                if (readiness != ConversionReadiness.Immediate)
                {
                    Volatile.Write(ref settled, 1);
                    Show(MenuProgressModel.Reject(NameOf(request.File), MenuProgressRouter.DisplayFormat(request.Format),
                        "Prerequisiti ancora mancanti dopo l'acquisizione.", busy: false));
                    return false;
                }
                ((IEngineAcquisitionProgress)this).ReportPhase(MenuProgressWindow.PreparingConversionStatus, null, 68);
                return true;
            }
            catch (OperationCanceledException)
            {
                Volatile.Write(ref settled, 1);
                ConversionDiagnostics.Log("conversion.cancel.result", new { phase = "acquisition" });
                Show(MenuProgressModel.Cancelled(NameOf(request.File), MenuProgressRouter.DisplayFormat(request.Format)));
                return false;
            }
        }

        internal void Cancelled(MenuConversion.Request request)
        {
            Volatile.Write(ref settled, 1);
            Show(MenuProgressModel.Cancelled(NameOf(request.File), MenuProgressRouter.DisplayFormat(request.Format)));
        }

        void IEngineAcquisitionProgress.ReportPhase(string status, string? detail, int? percent) =>
            Dispatch(() =>
            {
                if (model == null) return;
                model.ApplyPipeline(status, detail, percent);
                window?.Refresh();
            });

        void IEngineAcquisitionProgress.SetCancelLocked(bool locked, string? reason) =>
            Dispatch(() =>
            {
                model?.SetCancelLocked(locked);
                if (!string.IsNullOrWhiteSpace(reason) && model != null)
                {
                    model.ApplyPipeline(model.Status, reason, model.Percent);
                    window?.Refresh();
                }
            });

        internal void Notice(MenuConversion.Request request, string message)
        {
            if (Volatile.Read(ref settled) != 0) return;
            void Apply()
            {
                if (Volatile.Read(ref settled) != 0) return;
                switch (MenuProgressRouter.Classify(message, model != null, out string format))
                {
                    case MenuProgressRouter.Kind.Busy:
                        Volatile.Write(ref settled, 1);
                        Show(MenuProgressModel.Reject(NameOf(request.File), MenuProgressRouter.DisplayFormat(request.Format), message, busy: true));
                        break;
                    case MenuProgressRouter.Kind.Started:
                        model = MenuProgressModel.Start(NameOf(request.File), format, session.Job);
                        session.Present(model);
                        window = session.Window;
                        break;
                    case MenuProgressRouter.Kind.Validation:
                        Volatile.Write(ref settled, 1);
                        Show(MenuProgressModel.Reject(NameOf(request.File), MenuProgressRouter.DisplayFormat(request.Format), message, busy: false));
                        break;
                }
            }
            Dispatch(Apply);
        }

        internal void Report(int percent)
        {
            if (Volatile.Read(ref progressClosed) != 0) return;
            Dispatch(() =>
            {
                if (Volatile.Read(ref progressClosed) != 0 || model == null || window == null) return;
                if (!model.Report(percent)) return;
                window.Refresh();
            });
        }

        internal void Complete(MenuConversion.Outcome outcome)
        {
            if (Interlocked.Exchange(ref settled, 1) != 0) return;
            Volatile.Write(ref progressClosed, 1);
            Dispatch(() =>
            {
                if (model == null) Show(MenuProgressModel.FromOutcome(outcome));
                else
                {
                    model.Complete(outcome);
                    window?.Refresh();
                }
            });
        }

        void Show(MenuProgressModel next)
        {
            model = next;
            session.Present(next);
            window = session.Window;
        }

        void Dispatch(Action action)
        {
            var dispatcher = window?.Dispatcher ?? Application.Current?.Dispatcher;
            if (dispatcher == null || dispatcher.CheckAccess()) action();
            else dispatcher.BeginInvoke(action);
        }

        static string NameOf(string path)
        {
            try { return Path.GetFileName(path); }
            catch (ArgumentException) { return ""; }
        }
    }
}
