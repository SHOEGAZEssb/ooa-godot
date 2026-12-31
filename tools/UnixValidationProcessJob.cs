using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;

namespace OracleValidation
{
    /// <summary>Starts each Linux worker in its own session, with file-backed logs and no resource limits.</summary>
    public sealed class UnixValidationProcessJob : IDisposable
    {
        private readonly List<UnixValidationWorker> processes = new List<UnixValidationWorker>();

        public UnixValidationWorker Start(string executable, string[] arguments, string directory, string stdout, string stderr)
        {
            var info = new ProcessStartInfo("/usr/bin/setsid")
            {
                UseShellExecute = false,
                WorkingDirectory = directory,
                RedirectStandardInput = true,
                RedirectStandardOutput = true
            };
            // the session leader must outlive the worker until it has killed
            // its remaining group. Only that live leader signals its own
            // group; the launcher requests cancellation through an owned pipe,
            // never a numeric PID/PGID that Linux could recycle.
            // fd 3 preserves the control pipe for the background reader (bash
            // otherwise maps background jobs' stdin to /dev/null).
            const string supervisor =
                "out=$1; err=$2; shift 2; ulimit -c 0; " +
                "trap 'kill -KILL -- \"-$$\"' HUP INT TERM; exec 3<&0; " +
                "\"$@\" 3<&- </dev/null >\"$out\" 2>\"$err\" & worker=$!; " +
                "( IFS= read -r -u 3 _ || : ) & cancel=$!; exec 3<&-; " +
                "wait -n -p completed \"$worker\" \"$cancel\"; code=$?; " +
                "if [ \"$completed\" = \"$worker\" ]; then printf '%s\\n' \"$code\"; fi; " +
                "kill -KILL -- \"-$$\"";
            // positional arguments preserve literal paths and avoid shell interpolation.
            foreach (var argument in new[] { "--wait", "/bin/bash", "-c", supervisor,
                "validation-worker", stdout, stderr, executable })
                info.ArgumentList.Add(argument);
            foreach (var argument in arguments)
                info.ArgumentList.Add(argument);
            var process = Process.Start(info) ?? throw new InvalidOperationException("Failed to start validation supervisor.");
            var worker = new UnixValidationWorker(process);
            processes.Add(worker);
            return worker;
        }

        public void Dispose()
        {
            // notify all live supervisors before waiting for any of them.
            // completed groups were already released by their own leaders.
            foreach (var process in processes)
                process.Cancel();
            processes.Clear();
        }
    }

    /// <summary>Exposes the worker result after its supervisor has released the entire process group.</summary>
    public sealed class UnixValidationWorker : IDisposable
    {
        private readonly Process supervisor;
        private TextWriter cancellation;
        private int? exitCode;

        internal UnixValidationWorker(Process supervisor)
        {
            this.supervisor = supervisor;
            cancellation = supervisor.StandardInput;
        }

        public bool HasExited
        {
            get
            {
                if (!supervisor.HasExited) return false;
                Complete();
                return true;
            }
        }

        public int ExitCode
        {
            get
            {
                if (!HasExited) throw new InvalidOperationException("Validation worker has not exited.");
                return exitCode.Value;
            }
        }

        public void WaitForExit()
        {
            supervisor.WaitForExit();
            Complete();
        }

        private void Complete()
        {
            if (exitCode.HasValue) return;
            Cancel();
            // the session leader writes the actual worker's exit status
            // before killing its own group (SIGKILL also terminates the leader).
            // a supervisor that failed before publishing a status is a failure.
            string result = supervisor.StandardOutput.ReadLine();
            int code;
            exitCode = int.TryParse(result, NumberStyles.None, CultureInfo.InvariantCulture, out code) && code >= 0 && code <= 255
                ? code : supervisor.ExitCode != 0 ? supervisor.ExitCode : 1;
            supervisor.StandardOutput.Dispose();
        }

        internal void Cancel()
        {
            // closing a pipe can only wake the original supervisor's reader.
            // no group identity is retained or looked up during cancellation.
            cancellation?.Dispose();
            cancellation = null;
        }

        public void Dispose()
        {
            Cancel();
            supervisor.Dispose();
        }
    }
}
