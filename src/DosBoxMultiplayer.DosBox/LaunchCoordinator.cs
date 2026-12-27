using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using DosBoxMultiplayer.Core;

namespace DosBoxMultiplayer.DosBox
{
    public sealed class LaunchCoordinator : IDisposable
    {
        private readonly object _gate = new object();
        private readonly string _dataRoot;
        private readonly string _launcherDirectory;
        private RunContext _activeRun;
        private bool _disposed;

        private readonly GameLibrary _games;

        public LaunchCoordinator(string dataRoot, string launcherDirectory, GameLibrary games)
        {
            if (String.IsNullOrWhiteSpace(dataRoot))
                throw new ArgumentException("A writable application data directory is required.", "dataRoot");
            if (games == null) throw new ArgumentNullException("games");
            if (String.IsNullOrWhiteSpace(launcherDirectory))
                throw new ArgumentException("A launcher directory is required.", "launcherDirectory");

            _dataRoot = Path.GetFullPath(dataRoot);
            _launcherDirectory = Path.GetFullPath(launcherDirectory);
            _games = games;
            try
            {
                Directory.CreateDirectory(_dataRoot);
            }
            catch (Exception ex)
            {
                throw new IOException("The DOSBox run data directory could not be created: " + _dataRoot, ex);
            }
        }

        public event EventHandler Exited;

        public bool IsRunning
        {
            get
            {
                RunContext run;
                lock (_gate)
                {
                    run = _activeRun;
                    if (run == null || !run.Started)
                        return false;
                }

                try
                {
                    return !run.Process.HasExited;
                }
                catch (InvalidOperationException)
                {
                    return false;
                }
            }
        }

        public void Start(LauncherSettings settings, GameProfile profile, LaunchMode mode, string address, int port)
        {
            lock (_gate)
            {
                ThrowIfDisposed();
                if (_activeRun != null)
                    throw new InvalidOperationException("A DOSBox process is already starting or running.");
            }

            string runDirectory = null;
            RunContext run = null;
            try
            {
                string runId = Guid.NewGuid().ToString("N");
                runDirectory = Path.Combine(_dataRoot, runId);
                Directory.CreateDirectory(runDirectory);

                DosBoxConfigBuilder builder = new DosBoxConfigBuilder(runDirectory, _games);
                string executable = DosBoxConfigBuilder.ResolveDosBoxPath(settings, _launcherDirectory);
                string configPath = builder.Build(settings, profile, mode, address, port, executable);
                if (mode == LaunchMode.Host)
                    CheckUdpPortAvailable(port);
                Process process = new Process();
                process.StartInfo = new ProcessStartInfo();
                process.StartInfo.FileName = Path.GetFullPath(executable);
                process.StartInfo.Arguments = "-conf " + QuoteArgument(configPath);
                process.StartInfo.WorkingDirectory = Path.GetDirectoryName(Path.GetFullPath(executable));
                process.StartInfo.UseShellExecute = false;
                process.StartInfo.CreateNoWindow = false;
                process.EnableRaisingEvents = true;

                run = new RunContext(process, runDirectory);
                run.ExitedHandler = delegate { HandleProcessExit(run); };
                process.Exited += run.ExitedHandler;
                lock (_gate)
                {
                    ThrowIfDisposed();
                    if (_activeRun != null)
                        throw new InvalidOperationException("A DOSBox process is already starting or running.");
                    _activeRun = run;
                }

                bool started;
                try
                {
                    started = process.Start();
                }
                catch (Win32Exception ex)
                {
                    throw new InvalidOperationException("DOSBox could not be started. Check the executable path and permissions.", ex);
                }
                if (!started)
                    throw new InvalidOperationException("DOSBox did not start.");

                run.Started = true;
                if (run.StopRequested)
                {
                    StopOwnedProcess(run);
                    return;
                }
                bool exited;
                try
                {
                    exited = process.HasExited;
                }
                catch (InvalidOperationException)
                {
                    exited = true;
                }
                if (exited)
                {
                    ThrowIfCleanupFailed(CompleteRun(run));
                    return;
                }
            }
            catch (Exception startError)
            {
                Exception cleanupError = null;
                if (run != null)
                {
                    if (!run.Started)
                        cleanupError = CompleteRun(run);
                    else
                    {
                        try
                        {
                            if (run.Process.HasExited)
                                cleanupError = CompleteRun(run);
                        }
                        catch (InvalidOperationException)
                        {
                            cleanupError = CompleteRun(run);
                        }
                    }
                }
                else if (runDirectory != null)
                    cleanupError = DeleteRunDirectory(runDirectory);
                if (cleanupError != null)
                    throw new IOException("DOSBox startup failed and cleanup was incomplete.",
                        new AggregateException(startError, cleanupError));
                throw;
            }
        }

        public void Stop()
        {
            RunContext run;
            lock (_gate)
            {
                run = _activeRun;
            }
            if (run == null)
                return;

            StopOwnedProcess(run);
        }

        public void Dispose()
        {
            RunContext run;
            lock (_gate)
            {
                if (_disposed && _activeRun == null)
                    return;
                _disposed = true;
                run = _activeRun;
            }
            if (run != null)
                StopOwnedProcess(run);
        }

        private void StopOwnedProcess(RunContext run)
        {
            Process process = run.Process;
            try
            {
                if (!run.Started)
                {
                    run.StopRequested = true;
                    return;
                }
                if (process.HasExited)
                {
                    ThrowIfCleanupFailed(CompleteRun(run));
                    return;
                }

                try
                {
                    process.CloseMainWindow();
                }
                catch (InvalidOperationException)
                {
                }

                if (!process.WaitForExit(2000))
                {
                    try
                    {
                        process.Kill();
                        process.WaitForExit();
                    }
                    catch (InvalidOperationException)
                    {
                    }
                }
            }
            catch (InvalidOperationException)
            {
                ThrowIfCleanupFailed(CompleteRun(run));
                return;
            }
            finally
            {
                if (run.Started)
                {
                    try
                    {
                        if (process.HasExited)
                            ThrowIfCleanupFailed(CompleteRun(run));
                    }
                    catch (InvalidOperationException)
                    {
                        ThrowIfCleanupFailed(CompleteRun(run));
                    }
                }
            }
        }

        private Exception CompleteRun(RunContext run)
        {
            if (Interlocked.Exchange(ref run.Completed, 1) != 0)
                return null;

            bool raiseExited = run.Started;
            Exception cleanupError = null;
            try
            {
                run.Process.Exited -= run.ExitedHandler;
            }
            catch (Exception ex)
            {
                cleanupError = CombineExceptions(cleanupError, ex);
            }
            try
            {
                run.Process.Dispose();
            }
            catch (Exception ex)
            {
                cleanupError = CombineExceptions(cleanupError, ex);
            }

            lock (_gate)
            {
                if (Object.ReferenceEquals(_activeRun, run))
                    _activeRun = null;
            }
            cleanupError = CombineExceptions(cleanupError, DeleteRunDirectory(run.RunDirectory));

            if (raiseExited)
            {
                EventHandler handler = Exited;
                if (handler != null)
                {
                    try
                    {
                        handler(this, EventArgs.Empty);
                    }
                    catch (Exception ex)
                    {
                        cleanupError = CombineExceptions(cleanupError, ex);
                    }
                }
            }
            return cleanupError;
        }

        private void HandleProcessExit(RunContext run)
        {
            if (!run.Started)
                return;
            Exception cleanupError = CompleteRun(run);
            if (cleanupError != null)
                Trace.TraceError("DOSBox run cleanup failed: {0}", cleanupError);
        }

        private static Exception DeleteRunDirectory(string path)
        {
            try
            {
                Directory.Delete(path, true);
                return null;
            }
            catch (DirectoryNotFoundException)
            {
                return null;
            }
            catch (Exception ex)
            {
                return new IOException("Could not remove the DOSBox run directory: " + path, ex);
            }
        }

        private static Exception CombineExceptions(Exception first, Exception second)
        {
            if (first == null)
                return second;
            if (second == null)
                return first;
            return new AggregateException(first, second);
        }

        private static void ThrowIfCleanupFailed(Exception error)
        {
            if (error != null)
                throw new IOException("DOSBox exited, but one or more cleanup actions failed.", error);
        }

        private static void CheckUdpPortAvailable(int port)
        {
            try
            {
                using (UdpClient probe = new UdpClient(new IPEndPoint(IPAddress.Any, port)))
                {
                }
            }
            catch (SocketException ex)
            {
                throw new InvalidOperationException("UDP port " + port +
                    " is unavailable. Close the other application using it or choose another IPX port.", ex);
            }
        }

        private static string QuoteArgument(string value)
        {
            System.Text.StringBuilder result = new System.Text.StringBuilder();
            result.Append('"');
            int slashCount = 0;
            int i;
            for (i = 0; i < value.Length; i++)
            {
                char ch = value[i];
                if (ch == '\\')
                {
                    slashCount++;
                }
                else if (ch == '"')
                {
                    result.Append('\\', slashCount * 2 + 1);
                    result.Append('"');
                    slashCount = 0;
                }
                else
                {
                    if (slashCount != 0)
                    {
                        result.Append('\\', slashCount);
                        slashCount = 0;
                    }
                    result.Append(ch);
                }
            }
            result.Append('\\', slashCount * 2);
            result.Append('"');
            return result.ToString();
        }

        private void ThrowIfDisposed()
        {
            if (_disposed)
                throw new ObjectDisposedException("LaunchCoordinator");
        }

        private sealed class RunContext
        {
            public readonly Process Process;
            public readonly string RunDirectory;
            public EventHandler ExitedHandler;
            public volatile bool Started;
            public volatile bool StopRequested;
            public int Completed;

            public RunContext(Process process, string runDirectory)
            {
                Process = process;
                RunDirectory = runDirectory;
            }
        }
    }
}
