using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace OracleValidation
{
    /// <summary>Starts each Linux worker in its own session, with file-backed logs and no resource limits.</summary>
    public sealed class UnixValidationProcessJob : IDisposable
    {
        private readonly List<Process> processes = new List<Process>();

        public Process Start(string executable, string[] arguments, string directory, string stdout, string stderr)
        {
            var info = new ProcessStartInfo("/usr/bin/setsid")
            {
                UseShellExecute = false,
                WorkingDirectory = directory
            };
            // positional arguments preserve literal paths and avoid shell interpolation.
            foreach (var argument in new[] { "/bin/bash", "-c",
                "out=$1; err=$2; shift 2; ulimit -c 0; exec \"$@\" </dev/null >\"$out\" 2>\"$err\"",
                "validation-worker", stdout, stderr, executable })
                info.ArgumentList.Add(argument);
            foreach (var argument in arguments)
                info.ArgumentList.Add(argument);
            var process = Process.Start(info) ?? throw new InvalidOperationException("Failed to start validation worker.");
            processes.Add(process);
            // setsid has to establish the isolated group before cleanup can signal it.
            while (!process.HasExited && getpgid(process.Id) != process.Id)
                Thread.Sleep(1);
            return process;
        }

        public void Dispose()
        {
            // signal the entire group even if its original worker has already exited.
            foreach (var process in processes)
                kill(-process.Id, 9);
        }

        [DllImport("libc", SetLastError = true)]
        private static extern int getpgid(int pid);

        [DllImport("libc", SetLastError = true)]
        private static extern int kill(int pid, int signal);
    }
}
