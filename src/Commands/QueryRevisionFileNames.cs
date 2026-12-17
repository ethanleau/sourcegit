using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;

namespace SourceGit.Commands
{
    public class QueryRevisionFileNames : Command
    {
        public QueryRevisionFileNames(string repo, string revision)
        {
            WorkingDirectory = repo;
            Context = repo;
            Args = $"ls-tree -r --name-only {revision.Quoted()}";
        }

        public async Task<List<string>> GetResultAsync()
        {
            var outs = new List<string>();

            try
            {
                using var proc = new Process();
                var captured = proc;
                var capturedLock = new object();

                proc.StartInfo = CreateGitStartInfo(true);
                proc.Start();

                using var reg = CancellationToken.CanBeCanceled
                    ? CancellationToken.Register(() =>
                    {
                        lock (capturedLock)
                        {
                            if (captured is { HasExited: false })
                                Native.OS.TerminateProcess(captured);
                        }
                    })
                    : default;

                try
                {
                    while (await proc.StandardOutput.ReadLineAsync(CancellationToken).ConfigureAwait(false) is { Length: > 0 } line)
                        outs.Add(line);

                    await proc.WaitForExitAsync(CancellationToken).ConfigureAwait(false);
                }
                finally
                {
                    lock (capturedLock)
                    {
                        captured = null;
                    }
                }
            }
            catch
            {
                // Ignore exceptions.
            }

            return outs;
        }
    }
}
