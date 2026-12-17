using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace SourceGit.Commands
{
    public partial class QueryTimeLapse : Command
    {
        private const string ZERO_SHA_40 = "0000000000000000000000000000000000000000";
        private const string ZERO_SHA_64 = "0000000000000000000000000000000000000000000000000000000000000000";
        private const int MAX_COMMITS = 2000;

        [GeneratedRegex(@"^:(\d+)\s+(\d+)\s+([0-9a-f]+)\s+([0-9a-f]+)\s+([A-Z])\d*\t(.+)$")]
        private static partial Regex REG_RAW_LINE();

        [GeneratedRegex(@"^@@\s+\-(\d+)(?:,(\d+))?\s+\+(\d+)(?:,(\d+))?\s+@@")]
        private static partial Regex REG_HUNK_HEADER();

        [GeneratedRegex(@"^\^?([0-9a-f]{40,64})\s")]
        private static partial Regex REG_BLAME_SHA();

        public QueryTimeLapse(string repo, string file, string revision, bool branchHistory, bool ignoreWhitespace)
        {
            _repo = repo;
            _file = file?.Replace('\\', '/') ?? string.Empty;
            _revision = revision;
            _branchHistory = branchHistory;
            _ignoreWhitespace = ignoreWhitespace;

            WorkingDirectory = repo;
            Context = repo;
            RaiseError = false;
        }

        public async Task<Models.TimeLapseData> ReadAsync()
        {
            var data = new Models.TimeLapseData
            {
                File = _file,
                TargetSHA = _revision,
            };

            if (CancellationToken.IsCancellationRequested)
                return data;

            // Resolve symbolic refs or short SHAs (e.g. "HEAD") to full 40/64-char SHA so EmptyTreeHash.Guess works reliably
            var resolvedRev = _revision;
            if (string.IsNullOrEmpty(resolvedRev) || (resolvedRev.Length != 40 && resolvedRev.Length != 64))
            {
                var revParseCmd = new RawGitQuery(_repo, $"rev-parse --verify {(string.IsNullOrEmpty(resolvedRev) ? "HEAD" : resolvedRev)}^{{commit}}")
                {
                    CancellationToken = CancellationToken,
                };
                var parsed = await revParseCmd.ReadStringAsync().ConfigureAwait(false);
                if (!string.IsNullOrWhiteSpace(parsed))
                    resolvedRev = parsed.Trim();
            }

            data.TargetSHA = resolvedRev;

            // Check if the target revision file is binary first
            var isBinaryCmd = new IsBinary(_repo, resolvedRev, _file)
            {
                CancellationToken = CancellationToken,
            };
            if (await isBinaryCmd.GetResultAsync().ConfigureAwait(false))
            {
                data.IsBinary = true;
                return data;
            }

            if (CancellationToken.IsCancellationRequested)
                return data;

            // Stream git log --follow --raw --patch -U0 (newest to oldest; reversed in memory because git --follow + --reverse is broken)
            var rawCommits = await ReadLogPatchesAsync(resolvedRev).ConfigureAwait(false);
            if (CancellationToken.IsCancellationRequested)
                return data;

            if (rawCommits.Count > 0 && rawCommits[0].IsBinaryPatch)
            {
                data.IsBinary = true;
                return data;
            }

            if (rawCommits.Count == 0)
            {
                // Fallback for edge cases where git log --follow returned no entries for this revision
                await BuildFallbackSingleRevisionAsync(data, resolvedRev).ConfigureAwait(false);
                FinalizeStats(data);
                return data;
            }

            if (rawCommits.Count >= MAX_COMMITS)
                data.IsTruncated = true;

            // Reverse to chronological / topological oldest-to-newest order (#1 .. #N)
            rawCommits.Reverse();

            MasterNode masterHead = null;
            MasterNode masterTail = null;
            var aliveLines = new List<MasterNode>();
            var currentBlob = string.Empty;
            var hadNonLinearTransition = false;

            // Handle truncated history or shallow clone where the oldest loaded commit already has a non-empty OldBlobSHA
            var firstCommit = rawCommits[0];
            if (!IsEmptyBlob(firstCommit.OldBlobSHA))
            {
                data.IsTruncated = true;
                var baselineLines = await ReadBlobLinesAsync(firstCommit.OldBlobSHA).ConfigureAwait(false);
                if (CancellationToken.IsCancellationRequested)
                    return data;

                if (baselineLines != null)
                {
                    foreach (var line in baselineLines)
                    {
                        var node = new MasterNode
                        {
                            Text = line,
                            BirthRev = 0,
                            DeathRev = int.MaxValue,
                        };
                        InsertAfter(ref masterHead, ref masterTail, masterTail, node);
                        aliveLines.Add(node);
                    }
                    currentBlob = firstCommit.OldBlobSHA;
                }
                else
                {
                    hadNonLinearTransition = true;
                }
            }

            // Replay each revision forward to construct the unified master line stream
            for (var revIdx = 0; revIdx < rawCommits.Count; revIdx++)
            {
                if (CancellationToken.IsCancellationRequested)
                    return data;

                var rc = rawCommits[revIdx];
                var rev = new Models.TimeLapseRevision
                {
                    Index = revIdx,
                    SHA = rc.SHA,
                    Parents = rc.Parents,
                    Decorators = rc.Decorators,
                    Author = rc.Author,
                    AuthorTime = rc.AuthorTime,
                    Subject = rc.Subject,
                    Path = string.IsNullOrEmpty(rc.Path) ? _file : rc.Path,
                    OriginalPath = rc.OriginalPath,
                    ChangeState = rc.ChangeState,
                    OldBlobSHA = rc.OldBlobSHA,
                    NewBlobSHA = rc.NewBlobSHA,
                };

                data.Revisions.Add(rev);
                data.ShaToRevisionIndex[rev.SHA] = revIdx;

                // Determine hunks to apply for this step
                var hunks = rc.Hunks;
                var blobsMatch = (IsEmptyBlob(currentBlob) && IsEmptyBlob(rc.OldBlobSHA)) ||
                                 string.Equals(currentBlob, rc.OldBlobSHA, StringComparison.Ordinal);

                var needsFallbackDiff = rc.IsBinaryPatch || !blobsMatch || !ValidateHunks(hunks, aliveLines.Count);

                // If NewBlobSHA equals currentBlob (e.g. pure rename R100 or mode-only change), no line edits needed
                if (string.Equals(currentBlob, rc.NewBlobSHA, StringComparison.Ordinal) && !IsEmptyBlob(currentBlob))
                {
                    rev.TotalLines = aliveLines.Count;
                    continue;
                }

                if (needsFallbackDiff)
                {
                    hadNonLinearTransition = true;
                    hunks = await ComputeTransitionHunksAsync(currentBlob, rc.NewBlobSHA, aliveLines.Count).ConfigureAwait(false);
                    if (CancellationToken.IsCancellationRequested)
                        return data;

                    if (hunks == null)
                    {
                        // Binary transition commit in middle of history: keep current state until next text commit
                        rev.TotalLines = aliveLines.Count;
                        continue;
                    }
                }

                var (added, deleted) = ApplyHunks(hunks, revIdx, ref masterHead, ref masterTail, ref aliveLines);
                rev.AddedLines = added;
                rev.DeletedLines = deleted;
                rev.TotalLines = aliveLines.Count;

                if (!string.IsNullOrEmpty(rc.NewBlobSHA))
                    currentBlob = IsEmptyBlob(rc.NewBlobSHA) ? string.Empty : rc.NewBlobSHA;
            }

            // Reconcile surviving lines at the latest revision against authoritative git blame
            // whenever a non-linear merge jump or truncated history occurred.
            if (hadNonLinearTransition || data.IsTruncated)
            {
                await ReconcileWithGitBlameAsync(data, resolvedRev, aliveLines).ConfigureAwait(false);
                if (CancellationToken.IsCancellationRequested)
                    return data;
            }

            // Flatten intrusive doubly-linked list into flat MasterLines list
            var masterLines = new List<Models.TimeLapseMasterLine>();
            for (var cur = masterHead; cur != null; cur = cur.Next)
            {
                masterLines.Add(new Models.TimeLapseMasterLine
                {
                    Text = cur.Text,
                    BirthRev = cur.BirthRev,
                    DeathRev = cur.DeathRev,
                    BlameRev = cur.BlameRev,
                });
            }

            data.MasterLines = masterLines;
            FinalizeStats(data);
            return data;
        }

        private async Task<List<RawCommit>> ReadLogPatchesAsync(string resolvedRev)
        {
            var builder = new StringBuilder(512);
            builder.Append("log --no-show-signature ");

            if (_branchHistory)
                builder.Append("--topo-order ");
            else
                builder.Append("--first-parent -m ");

            builder.Append("--follow --raw --patch -U0 --no-color --no-ext-diff --no-abbrev --decorate=full ");
            if (_ignoreWhitespace)
                builder.Append("--ignore-all-space ");

            builder.Append("-n ").Append(MAX_COMMITS).Append(' ');
            builder.Append("--format=\"%x01%H%x00%P%x00%D%x00%aN±%aE%x00%at%x00%s\" ");
            builder.Append(resolvedRev).Append(" -- ").Append(_file.Quoted());

            Args = builder.ToString();

            var commits = new List<RawCommit>();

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
                    RawCommit current = null;
                    PatchHunk currentHunk = null;
                    var skipDuplicateCommit = false;

                    while (await proc.StandardOutput.ReadLineAsync(CancellationToken).ConfigureAwait(false) is { } line)
                    {
                        // Inside an active hunk: strictly count OldCount deletions and NewCount additions
                        // so source lines starting with "---", "+++", "@@", or "\x01" are never misparsed.
                        if (currentHunk != null)
                        {
                            if (line.Length > 0)
                            {
                                var ch = line[0];
                                if (ch == '-' && currentHunk.DeletedSeen < currentHunk.OldCount)
                                {
                                    currentHunk.DeletedSeen++;
                                    if (currentHunk.IsComplete)
                                        currentHunk = null;
                                    continue;
                                }

                                if (ch == '+' && currentHunk.AddedSeen < currentHunk.NewCount)
                                {
                                    var content = line.Substring(1);
                                    if (currentHunk.NewStart == 1 && currentHunk.AddedSeen == 0 && content.StartsWith('\uFEFF'))
                                        content = content.Substring(1);
                                    currentHunk.AddedLines.Add(content);
                                    currentHunk.AddedSeen++;
                                    if (currentHunk.IsComplete)
                                        currentHunk = null;
                                    continue;
                                }

                                if (ch == '\\')
                                    continue;
                            }

                            // Fallback safety: if hunk ended unexpectedly early (e.g. truncated), close it and re-process this line
                            currentHunk = null;
                        }

                        if (line.Length == 0)
                            continue;

                        if (line[0] == '\x01')
                        {
                            var parts = line.Substring(1).Split('\0');
                            if (parts.Length < 6)
                                continue;

                            var sha = parts[0];
                            if (commits.Count > 0 && commits[^1].SHA.Equals(sha, StringComparison.Ordinal))
                            {
                                // Ignore secondary parent diff if git ever emitted one
                                skipDuplicateCommit = true;
                                current = null;
                                continue;
                            }

                            skipDuplicateCommit = false;
                            current = new RawCommit
                            {
                                SHA = sha,
                                Author = Models.User.FindOrAdd(parts[3]),
                                AuthorTime = ulong.TryParse(parts[4], NumberStyles.None, CultureInfo.InvariantCulture, out var ts) ? ts : 0,
                                Subject = parts[5],
                            };

                            if (parts[1].Length >= 8)
                                current.Parents.AddRange(parts[1].Split(' ', StringSplitOptions.RemoveEmptyEntries));

                            if (parts[2].Length >= 3)
                                ParseDecorators(parts[2], current.Decorators);

                            commits.Add(current);
                            continue;
                        }

                        if (skipDuplicateCommit || current == null)
                            continue;

                        if (line[0] == ':' && !current.HasRawEntry)
                        {
                            var rawMatch = REG_RAW_LINE().Match(line);
                            if (rawMatch.Success)
                            {
                                current.HasRawEntry = true;
                                current.OldBlobSHA = rawMatch.Groups[3].Value;
                                current.NewBlobSHA = rawMatch.Groups[4].Value;
                                var statusChar = rawMatch.Groups[5].Value[0];
                                var pathPart = rawMatch.Groups[6].Value;

                                switch (statusChar)
                                {
                                    case 'A':
                                        current.ChangeState = Models.ChangeState.Added;
                                        current.Path = UnquoteGitPath(pathPart);
                                        break;
                                    case 'D':
                                        current.ChangeState = Models.ChangeState.Deleted;
                                        current.Path = UnquoteGitPath(pathPart);
                                        break;
                                    case 'T':
                                        current.ChangeState = Models.ChangeState.TypeChanged;
                                        current.Path = UnquoteGitPath(pathPart);
                                        break;
                                    case 'R':
                                    case 'C':
                                        current.ChangeState = statusChar == 'R' ? Models.ChangeState.Renamed : Models.ChangeState.Copied;
                                        var paths = pathPart.Split('\t', 2);
                                        if (paths.Length == 2)
                                        {
                                            current.OriginalPath = UnquoteGitPath(paths[0]);
                                            current.Path = UnquoteGitPath(paths[1]);
                                        }
                                        else
                                        {
                                            current.Path = UnquoteGitPath(pathPart);
                                        }
                                        break;
                                    default:
                                        current.ChangeState = Models.ChangeState.Modified;
                                        current.Path = UnquoteGitPath(pathPart);
                                        break;
                                }
                            }
                            continue;
                        }

                        if (line.StartsWith("@@ ", StringComparison.Ordinal))
                        {
                            var hunkMatch = REG_HUNK_HEADER().Match(line);
                            if (hunkMatch.Success)
                            {
                                var hunk = new PatchHunk
                                {
                                    OldStart = int.Parse(hunkMatch.Groups[1].Value, CultureInfo.InvariantCulture),
                                    OldCount = hunkMatch.Groups[2].Success ? int.Parse(hunkMatch.Groups[2].Value, CultureInfo.InvariantCulture) : 1,
                                    NewStart = int.Parse(hunkMatch.Groups[3].Value, CultureInfo.InvariantCulture),
                                    NewCount = hunkMatch.Groups[4].Success ? int.Parse(hunkMatch.Groups[4].Value, CultureInfo.InvariantCulture) : 1,
                                };
                                current.Hunks.Add(hunk);
                                if (!hunk.IsComplete)
                                    currentHunk = hunk;
                            }
                            continue;
                        }

                        if (line.StartsWith("Binary files ", StringComparison.Ordinal) ||
                            line.StartsWith("GIT binary patch", StringComparison.Ordinal))
                        {
                            current.IsBinaryPatch = true;
                        }
                    }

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
            catch (OperationCanceledException)
            {
                // Ignored when canceled
            }
            catch
            {
                // Graceful handling on error
            }

            return commits;
        }

        private async Task<List<string>> ReadBlobLinesAsync(string blobSha)
        {
            if (IsEmptyBlob(blobSha))
                return [];

            var cmd = new RawGitQuery(_repo, $"cat-file blob {blobSha}")
            {
                CancellationToken = CancellationToken,
            };

            var bytes = await cmd.ReadBytesAsync().ConfigureAwait(false);
            if (bytes == null)
                return null;

            // Detect binary blob
            var checkLen = Math.Min(bytes.Length, 8000);
            for (var i = 0; i < checkLen; i++)
            {
                if (bytes[i] == 0)
                    return null;
            }

            var lines = new List<string>();
            using var ms = new MemoryStream(bytes, writable: false);
            using var reader = new StreamReader(ms, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            while (reader.ReadLine() is { } line)
                lines.Add(line);

            return lines;
        }

        private async Task<List<PatchHunk>> ComputeTransitionHunksAsync(string fromBlob, string toBlob, int currentAliveCount)
        {
            var fromEmpty = IsEmptyBlob(fromBlob);
            var toEmpty = IsEmptyBlob(toBlob);

            if (fromEmpty && toEmpty)
                return [];

            if (toEmpty)
            {
                if (currentAliveCount == 0)
                    return [];

                return
                [
                    new PatchHunk
                    {
                        OldStart = 1,
                        OldCount = currentAliveCount,
                        NewStart = 0,
                        NewCount = 0,
                    }
                ];
            }

            if (fromEmpty)
            {
                var lines = await ReadBlobLinesAsync(toBlob).ConfigureAwait(false);
                if (lines == null)
                    return null;

                var h = new PatchHunk
                {
                    OldStart = 0,
                    OldCount = 0,
                    NewStart = lines.Count > 0 ? 1 : 0,
                    NewCount = lines.Count,
                };
                h.AddedLines.AddRange(lines);
                return [h];
            }

            var wsFlag = _ignoreWhitespace ? "--ignore-all-space " : string.Empty;
            var cmd = new RawGitQuery(_repo, $"diff --no-color --no-ext-diff -U0 {wsFlag}{fromBlob} {toBlob}")
            {
                CancellationToken = CancellationToken,
            };

            var output = await cmd.ReadStringAsync().ConfigureAwait(false);
            if (output == null)
                return null;

            var hunks = new List<PatchHunk>();
            PatchHunk currentHunk = null;

            using var reader = new StringReader(output);
            while (reader.ReadLine() is { } line)
            {
                if (currentHunk != null)
                {
                    if (line.Length > 0)
                    {
                        var ch = line[0];
                        if (ch == '-' && currentHunk.DeletedSeen < currentHunk.OldCount)
                        {
                            currentHunk.DeletedSeen++;
                            if (currentHunk.IsComplete)
                                currentHunk = null;
                            continue;
                        }

                        if (ch == '+' && currentHunk.AddedSeen < currentHunk.NewCount)
                        {
                            var content = line.Substring(1);
                            if (currentHunk.NewStart == 1 && currentHunk.AddedSeen == 0 && content.StartsWith('\uFEFF'))
                                content = content.Substring(1);
                            currentHunk.AddedLines.Add(content);
                            currentHunk.AddedSeen++;
                            if (currentHunk.IsComplete)
                                currentHunk = null;
                            continue;
                        }

                        if (ch == '\\')
                            continue;
                    }

                    currentHunk = null;
                }

                if (line.StartsWith("Binary files ", StringComparison.Ordinal))
                    return null;

                if (line.StartsWith("@@ ", StringComparison.Ordinal))
                {
                    var m = REG_HUNK_HEADER().Match(line);
                    if (m.Success)
                    {
                        var h = new PatchHunk
                        {
                            OldStart = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture),
                            OldCount = m.Groups[2].Success ? int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) : 1,
                            NewStart = int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture),
                            NewCount = m.Groups[4].Success ? int.Parse(m.Groups[4].Value, CultureInfo.InvariantCulture) : 1,
                        };
                        hunks.Add(h);
                        if (!h.IsComplete)
                            currentHunk = h;
                    }
                }
            }

            if (!ValidateHunks(hunks, currentAliveCount))
            {
                // Ultimate safety fallback: replace entire buffer cleanly with target blob lines
                var targetLines = await ReadBlobLinesAsync(toBlob).ConfigureAwait(false);
                if (targetLines == null)
                    return null;

                var replaceHunk = new PatchHunk
                {
                    OldStart = currentAliveCount > 0 ? 1 : 0,
                    OldCount = currentAliveCount,
                    NewStart = targetLines.Count > 0 ? 1 : 0,
                    NewCount = targetLines.Count,
                };
                replaceHunk.AddedLines.AddRange(targetLines);
                return [replaceHunk];
            }

            return hunks;
        }

        private async Task ReconcileWithGitBlameAsync(Models.TimeLapseData data, string resolvedRev, List<MasterNode> finalAliveLines)
        {
            if (finalAliveLines.Count == 0 || data.Revisions.Count == 0)
                return;

            var sb = new StringBuilder(128);
            sb.Append("blame -l -s ");
            if (!_branchHistory)
                sb.Append("--first-parent ");
            if (_ignoreWhitespace)
                sb.Append("-w ");
            sb.Append(resolvedRev).Append(" -- ").Append(_file.Quoted());

            var cmd = new RawGitQuery(_repo, sb.ToString())
            {
                CancellationToken = CancellationToken,
            };

            var output = await cmd.ReadStringAsync().ConfigureAwait(false);
            if (string.IsNullOrEmpty(output))
                return;

            var blameShas = new List<string>(finalAliveLines.Count);
            using var reader = new StringReader(output);
            while (reader.ReadLine() is { } line)
            {
                var m = REG_BLAME_SHA().Match(line);
                if (m.Success)
                    blameShas.Add(m.Groups[1].Value);
            }

            if (blameShas.Count != finalAliveLines.Count)
                return;

            for (var i = 0; i < finalAliveLines.Count; i++)
            {
                if (data.ShaToRevisionIndex.TryGetValue(blameShas[i], out var trueRevIdx))
                {
                    var node = finalAliveLines[i];
                    if (trueRevIdx != node.BirthRev && trueRevIdx < node.DeathRev)
                        node.BlameRev = trueRevIdx;
                }
            }
        }

        private async Task BuildFallbackSingleRevisionAsync(Models.TimeLapseData data, string resolvedRev)
        {
            var commit = await new QuerySingleCommit(_repo, resolvedRev).GetResultAsync().ConfigureAwait(false);
            if (commit == null)
                return;

            await using var stream = await QueryFileContent.RunAsync(_repo, resolvedRev, _file).ConfigureAwait(false);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            var lines = new List<string>();
            while (await reader.ReadLineAsync(CancellationToken).ConfigureAwait(false) is { } line)
            {
                if (line.Contains('\0'))
                {
                    data.IsBinary = true;
                    return;
                }
                lines.Add(line);
            }

            var rev = new Models.TimeLapseRevision
            {
                Index = 0,
                SHA = commit.SHA,
                Parents = commit.Parents,
                Decorators = commit.Decorators,
                Author = commit.Author,
                AuthorTime = commit.AuthorTime,
                Subject = commit.Subject,
                Path = _file,
                ChangeState = Models.ChangeState.Added,
                AddedLines = lines.Count,
                TotalLines = lines.Count,
            };

            data.Revisions.Add(rev);
            data.ShaToRevisionIndex[rev.SHA] = 0;

            foreach (var line in lines)
            {
                data.MasterLines.Add(new Models.TimeLapseMasterLine
                {
                    Text = line,
                    BirthRev = 0,
                    DeathRev = int.MaxValue,
                });
            }
        }

        private static bool ValidateHunks(List<PatchHunk> hunks, int aliveCount)
        {
            var cursor = 0;
            foreach (var h in hunks)
            {
                int startIdx;
                if (h.OldCount == 0)
                {
                    if (h.OldStart < 0 || h.OldStart > aliveCount)
                        return false;
                    startIdx = h.OldStart;
                }
                else
                {
                    if (h.OldStart < 1 || h.OldStart - 1 + h.OldCount > aliveCount)
                        return false;
                    startIdx = h.OldStart - 1;
                }

                if (startIdx < cursor)
                    return false;

                cursor = startIdx + h.OldCount;
            }

            return true;
        }

        private static (int added, int deleted) ApplyHunks(
            List<PatchHunk> hunks,
            int revIdx,
            ref MasterNode masterHead,
            ref MasterNode masterTail,
            ref List<MasterNode> aliveLines)
        {
            if (hunks.Count == 0)
                return (0, 0);

            var nextAlive = new List<MasterNode>(aliveLines.Count + 16);
            var oldCursor = 0;
            var addedCount = 0;
            var deletedCount = 0;

            foreach (var h in hunks)
            {
                var startIdx = h.OldCount == 0 ? h.OldStart : h.OldStart - 1;

                while (oldCursor < startIdx)
                {
                    nextAlive.Add(aliveLines[oldCursor]);
                    oldCursor++;
                }

                MasterNode anchor;
                if (h.OldCount > 0)
                {
                    anchor = startIdx > 0 ? aliveLines[startIdx - 1] : null;
                    for (var d = 0; d < h.OldCount; d++)
                    {
                        var dead = aliveLines[oldCursor];
                        dead.DeathRev = revIdx;
                        anchor = dead;
                        oldCursor++;
                        deletedCount++;
                    }
                }
                else
                {
                    if (startIdx > 0)
                        anchor = aliveLines[startIdx - 1];
                    else if (aliveLines.Count > 0)
                        anchor = aliveLines[0].Prev;
                    else
                        anchor = masterTail;
                }

                foreach (var text in h.AddedLines)
                {
                    var node = new MasterNode
                    {
                        Text = text,
                        BirthRev = revIdx,
                        DeathRev = int.MaxValue,
                    };

                    InsertAfter(ref masterHead, ref masterTail, anchor, node);
                    anchor = node;
                    nextAlive.Add(node);
                    addedCount++;
                }
            }

            while (oldCursor < aliveLines.Count)
            {
                nextAlive.Add(aliveLines[oldCursor]);
                oldCursor++;
            }

            aliveLines = nextAlive;
            return (addedCount, deletedCount);
        }

        private static void InsertAfter(ref MasterNode head, ref MasterNode tail, MasterNode anchor, MasterNode node)
        {
            if (anchor == null)
            {
                node.Prev = null;
                node.Next = head;
                if (head != null)
                    head.Prev = node;
                else
                    tail = node;
                head = node;
            }
            else
            {
                node.Prev = anchor;
                node.Next = anchor.Next;
                if (anchor.Next != null)
                    anchor.Next.Prev = node;
                else
                    tail = node;
                anchor.Next = node;
            }
        }

        private static void FinalizeStats(Models.TimeLapseData data)
        {
            if (data.Revisions.Count == 0)
                return;

            var minTs = ulong.MaxValue;
            var maxTs = 0UL;
            var maxMag = 1;
            var authorCounts = new Dictionary<string, int>(StringComparer.Ordinal);

            foreach (var rev in data.Revisions)
            {
                if (rev.AuthorTime < minTs)
                    minTs = rev.AuthorTime;
                if (rev.AuthorTime > maxTs)
                    maxTs = rev.AuthorTime;
                if (rev.ChangeMagnitude > maxMag)
                    maxMag = rev.ChangeMagnitude;

                var authorName = string.IsNullOrEmpty(rev.Author.Name) ? rev.Author.Email : rev.Author.Name;
                if (!string.IsNullOrEmpty(authorName))
                {
                    authorCounts.TryGetValue(authorName, out var cnt);
                    authorCounts[authorName] = cnt + 1;
                }
            }

            data.MinTimestamp = minTs == ulong.MaxValue ? 0 : minTs;
            data.MaxTimestamp = maxTs;
            data.MaxChangeMagnitude = maxMag;

            var sortedAuthors = new List<KeyValuePair<string, int>>(authorCounts);
            sortedAuthors.Sort((a, b) =>
            {
                var cmp = b.Value.CompareTo(a.Value);
                return cmp != 0 ? cmp : string.Compare(a.Key, b.Key, StringComparison.OrdinalIgnoreCase);
            });

            data.UniqueAuthors.Clear();
            data.AuthorColorIndices.Clear();
            for (var i = 0; i < sortedAuthors.Count; i++)
            {
                var name = sortedAuthors[i].Key;
                data.UniqueAuthors.Add(name);
                data.AuthorColorIndices[name] = i;
            }
        }

        private static bool IsEmptyBlob(string sha)
        {
            return string.IsNullOrEmpty(sha) ||
                   sha.Equals(ZERO_SHA_40, StringComparison.Ordinal) ||
                   sha.Equals(ZERO_SHA_64, StringComparison.Ordinal);
        }

        private static string UnquoteGitPath(string path)
        {
            if (path.Length >= 2 && path[0] == '"' && path[^1] == '"')
                return path.Substring(1, path.Length - 2);
            return path;
        }

        private static void ParseDecorators(string data, List<Models.Decorator> decorators)
        {
            var subs = data.Split(',', StringSplitOptions.RemoveEmptyEntries);
            foreach (var sub in subs)
            {
                var d = sub.Trim();
                if (d.EndsWith("/HEAD", StringComparison.Ordinal))
                    continue;

                if (d.StartsWith("tag: refs/tags/", StringComparison.Ordinal))
                {
                    decorators.Add(new Models.Decorator
                    {
                        Type = Models.DecoratorType.Tag,
                        Name = d.Substring(15),
                    });
                }
                else if (d.StartsWith("HEAD -> refs/heads/", StringComparison.Ordinal))
                {
                    decorators.Add(new Models.Decorator
                    {
                        Type = Models.DecoratorType.CurrentBranchHead,
                        Name = d.Substring(19),
                    });
                }
                else if (d.Equals("HEAD", StringComparison.Ordinal))
                {
                    decorators.Add(new Models.Decorator
                    {
                        Type = Models.DecoratorType.CurrentCommitHead,
                        Name = d,
                    });
                }
                else if (d.StartsWith("refs/heads/", StringComparison.Ordinal))
                {
                    decorators.Add(new Models.Decorator
                    {
                        Type = Models.DecoratorType.LocalBranchHead,
                        Name = d.Substring(11),
                    });
                }
                else if (d.StartsWith("refs/remotes/", StringComparison.Ordinal))
                {
                    decorators.Add(new Models.Decorator
                    {
                        Type = Models.DecoratorType.RemoteBranchHead,
                        Name = d.Substring(13),
                    });
                }
            }

            decorators.Sort((l, r) =>
            {
                var delta = (int)l.Type - (int)r.Type;
                if (delta != 0)
                    return delta;
                return Models.NumericSort.Compare(l.Name, r.Name);
            });
        }

        private sealed class RawCommit
        {
            public string SHA { get; set; } = string.Empty;
            public List<string> Parents { get; } = [];
            public List<Models.Decorator> Decorators { get; } = [];
            public Models.User Author { get; set; } = Models.User.Invalid;
            public ulong AuthorTime { get; set; }
            public string Subject { get; set; } = string.Empty;
            public bool HasRawEntry { get; set; }
            public string OldBlobSHA { get; set; } = string.Empty;
            public string NewBlobSHA { get; set; } = string.Empty;
            public string Path { get; set; } = string.Empty;
            public string OriginalPath { get; set; } = string.Empty;
            public Models.ChangeState ChangeState { get; set; } = Models.ChangeState.Modified;
            public bool IsBinaryPatch { get; set; }
            public List<PatchHunk> Hunks { get; } = [];
        }

        private sealed class PatchHunk
        {
            public int OldStart { get; set; }
            public int OldCount { get; set; }
            public int NewStart { get; set; }
            public int NewCount { get; set; }
            public int DeletedSeen { get; set; }
            public int AddedSeen { get; set; }
            public List<string> AddedLines { get; } = [];
            public bool IsComplete => DeletedSeen >= OldCount && AddedSeen >= NewCount;
        }

        private sealed class MasterNode
        {
            public string Text;
            public int BirthRev;
            public int DeathRev;
            public int BlameRev = -1;
            public MasterNode Prev;
            public MasterNode Next;
        }

        private sealed class RawGitQuery : Command
        {
            public RawGitQuery(string repo, string args)
            {
                WorkingDirectory = repo;
                Context = repo;
                Args = args;
                RaiseError = false;
            }

            public async Task<string> ReadStringAsync()
            {
                var rs = await ReadToEndAsync().ConfigureAwait(false);
                return rs.IsSuccess ? rs.StdOut : null;
            }

            public async Task<byte[]> ReadBytesAsync()
            {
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
                        using var ms = new MemoryStream();
                        await proc.StandardOutput.BaseStream.CopyToAsync(ms, CancellationToken).ConfigureAwait(false);
                        await proc.WaitForExitAsync(CancellationToken).ConfigureAwait(false);
                        return proc.ExitCode == 0 ? ms.ToArray() : null;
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
                    return null;
                }
            }
        }

        private readonly string _repo;
        private readonly string _file;
        private readonly string _revision;
        private readonly bool _branchHistory;
        private readonly bool _ignoreWhitespace;
    }
}
