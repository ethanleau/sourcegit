using System;
using System.Collections.Generic;
using System.Text;

namespace SourceGit.Models
{
    public enum TimeLapseMode
    {
        SingleRevision = 0,
        IncrementalDiffs,
        MultipleRevisions,
    }

    public enum TimeLapseScale
    {
        Revision = 0,
        Commit,
        Date,
    }

    public enum TimeLapseColorMode
    {
        Aging = 0,
        Author,
        None,
    }

    public enum TimeLapseLineState
    {
        Normal = 0,
        Added,
        Deleted,
        Transient,
    }

    public class TimeLapseRevision
    {
        public int Index { get; set; } = 0;
        public int Number => Index + 1;
        public string NumberLabel => $"#{Number}";
        public string SHA { get; set; } = string.Empty;
        public string ShortSHA => SHA.Length > 10 ? SHA.Substring(0, 10) : SHA;
        public string MiniSHA => SHA.Length > 7 ? SHA.Substring(0, 7) : SHA;
        public List<string> Parents { get; set; } = [];
        public List<Decorator> Decorators { get; set; } = [];
        public User Author { get; set; } = User.Invalid;
        public ulong AuthorTime { get; set; } = 0;
        public string Subject { get; set; } = string.Empty;
        public string Path { get; set; } = string.Empty;
        public string OriginalPath { get; set; } = string.Empty;
        public ChangeState ChangeState { get; set; } = ChangeState.Modified;
        public string OldBlobSHA { get; set; } = string.Empty;
        public string NewBlobSHA { get; set; } = string.Empty;
        public int AddedLines { get; set; } = 0;
        public int DeletedLines { get; set; } = 0;
        public int TotalLines { get; set; } = 0;
        public bool IsBaseline { get; set; } = false;

        public bool IsMerge => Parents.Count > 1;
        public bool IsRenamed => ChangeState is ChangeState.Renamed or ChangeState.Copied;
        public bool HasDecorators => Decorators.Count > 0;
        public bool HasBranchMarker => IsMerge || HasDecorators || IsRenamed;
        public int ChangeMagnitude => AddedLines + DeletedLines;

        public string PrimaryDecorator
        {
            get
            {
                if (Decorators.Count == 0)
                    return string.Empty;

                return Decorators[0].Name;
            }
        }

        public string ChangeSummary => $"+{AddedLines} / -{DeletedLines}";

        public FileVersion ToFileVersion()
        {
            var change = new Change
            {
                Path = Path,
                OriginalPath = OriginalPath,
                Index = ChangeState,
            };

            return new FileVersion
            {
                SHA = SHA,
                HasParent = Parents.Count > 0,
                Author = Author,
                AuthorTime = AuthorTime,
                Subject = Subject,
                Change = change,
            };
        }
    }

    public class TimeLapseMasterLine
    {
        public string Text { get; set; } = string.Empty;

        /// <summary>
        /// 0-based revision index where this line first appeared on the timeline.
        /// </summary>
        public int BirthRev { get; set; } = 0;

        /// <summary>
        /// 0-based revision index where this line was deleted/replaced, or int.MaxValue if still alive at latest revision.
        /// </summary>
        public int DeathRev { get; set; } = int.MaxValue;

        /// <summary>
        /// Authoritative git-blame revision index if reconciled across a non-linear merge, otherwise -1 (use BirthRev).
        /// </summary>
        public int BlameRev { get; set; } = -1;

        public int EffectiveBirthRev => BlameRev >= 0 ? BlameRev : BirthRev;
    }

    public class TimeLapseViewLine
    {
        public TimeLapseMasterLine Master { get; init; }
        public TimeLapseLineState State { get; init; }
        public int BirthRev { get; init; }
        public int TimelineBirthRev { get; init; }
        public int DeathRev { get; init; }
        public int DisplayLineNumber { get; init; }
        public int OldLineNumber { get; init; }
        public bool IsFirstInChunk { get; set; }
        public bool IsLastInChunk { get; set; }
        public int ChunkId { get; set; }
        public int ChunkStartDocLine { get; set; }
        public int ChunkLineCount { get; set; }

        public bool IsDeletedLike => State is TimeLapseLineState.Deleted or TimeLapseLineState.Transient;
        public bool IsAliveAtLatest => DeathRev == int.MaxValue;
    }

    public class TimeLapseViewSnapshot
    {
        public TimeLapseData Source { get; init; }
        public TimeLapseMode Mode { get; init; }
        public int StartRevIndex { get; init; }
        public int EndRevIndex { get; init; }
        public string Content { get; init; } = string.Empty;
        public List<TimeLapseViewLine> Lines { get; init; } = [];
        public List<int> ChangeBlockStartLines { get; init; } = [];
        public int AddedCount { get; init; }
        public int DeletedCount { get; init; }
        public int MaxLineNumber { get; init; }
        public bool IsEmpty => Lines.Count == 0;
    }

    public class TimeLapseData
    {
        public bool IsBinary { get; set; } = false;
        public bool IsTruncated { get; set; } = false;
        public string TargetSHA { get; set; } = string.Empty;
        public string File { get; set; } = string.Empty;
        public List<TimeLapseRevision> Revisions { get; set; } = [];
        public List<TimeLapseMasterLine> MasterLines { get; set; } = [];
        public Dictionary<string, int> ShaToRevisionIndex { get; set; } = new(StringComparer.Ordinal);
        public List<string> UniqueAuthors { get; set; } = [];
        public Dictionary<string, int> AuthorColorIndices { get; set; } = new(StringComparer.Ordinal);
        public ulong MinTimestamp { get; set; } = 0;
        public ulong MaxTimestamp { get; set; } = 0;
        public int MaxChangeMagnitude { get; set; } = 1;

        public TimeLapseRevision GetRevision(int index)
        {
            if (index < 0 || index >= Revisions.Count)
                return null;

            return Revisions[index];
        }

        public TimeLapseViewSnapshot BuildView(TimeLapseMode mode, int startRev, int endRev)
        {
            if (Revisions.Count == 0)
            {
                return new TimeLapseViewSnapshot
                {
                    Source = this,
                    Mode = mode,
                    StartRevIndex = 0,
                    EndRevIndex = 0,
                };
            }

            endRev = Math.Clamp(endRev, 0, Revisions.Count - 1);
            startRev = mode == TimeLapseMode.MultipleRevisions
                ? Math.Clamp(startRev, 0, endRev)
                : endRev;

            var lines = new List<TimeLapseViewLine>(Math.Max(64, Revisions[endRev].TotalLines + 32));
            var sb = new StringBuilder(lines.Capacity * 48);
            var newLineNum = 0;
            var oldLineNum = 0;
            var addedCount = 0;
            var deletedCount = 0;

            if (mode == TimeLapseMode.SingleRevision)
            {
                foreach (var m in MasterLines)
                {
                    if (m.BirthRev <= endRev && endRev < m.DeathRev)
                    {
                        newLineNum++;
                        var effBirth = Math.Clamp(m.EffectiveBirthRev, 0, endRev);
                        lines.Add(new TimeLapseViewLine
                        {
                            Master = m,
                            State = TimeLapseLineState.Normal,
                            BirthRev = effBirth,
                            TimelineBirthRev = m.BirthRev,
                            DeathRev = m.DeathRev,
                            DisplayLineNumber = newLineNum,
                            OldLineNumber = 0,
                        });
                        sb.Append(m.Text).Append('\n');
                        if (m.BirthRev == endRev)
                            addedCount++;
                    }
                }
            }
            else if (mode == TimeLapseMode.IncrementalDiffs)
            {
                var prevRev = endRev - 1;
                foreach (var m in MasterLines)
                {
                    var aliveAtEnd = m.BirthRev <= endRev && endRev < m.DeathRev;
                    var diedAtEnd = m.DeathRev == endRev;

                    if (!aliveAtEnd && !diedAtEnd)
                        continue;

                    if (diedAtEnd)
                    {
                        oldLineNum++;
                        deletedCount++;
                        var effBirth = Math.Clamp(m.EffectiveBirthRev, 0, endRev);
                        lines.Add(new TimeLapseViewLine
                        {
                            Master = m,
                            State = TimeLapseLineState.Deleted,
                            BirthRev = effBirth,
                            TimelineBirthRev = m.BirthRev,
                            DeathRev = m.DeathRev,
                            DisplayLineNumber = 0,
                            OldLineNumber = oldLineNum,
                        });
                        sb.Append(m.Text).Append('\n');
                    }
                    else if (m.BirthRev == endRev)
                    {
                        newLineNum++;
                        addedCount++;
                        var effBirth = Math.Clamp(m.EffectiveBirthRev, 0, endRev);
                        lines.Add(new TimeLapseViewLine
                        {
                            Master = m,
                            State = TimeLapseLineState.Added,
                            BirthRev = effBirth,
                            TimelineBirthRev = m.BirthRev,
                            DeathRev = m.DeathRev,
                            DisplayLineNumber = newLineNum,
                            OldLineNumber = 0,
                        });
                        sb.Append(m.Text).Append('\n');
                    }
                    else
                    {
                        if (prevRev >= 0 && m.BirthRev <= prevRev && prevRev < m.DeathRev)
                            oldLineNum++;
                        newLineNum++;
                        var effBirth = Math.Clamp(m.EffectiveBirthRev, 0, endRev);
                        lines.Add(new TimeLapseViewLine
                        {
                            Master = m,
                            State = TimeLapseLineState.Normal,
                            BirthRev = effBirth,
                            TimelineBirthRev = m.BirthRev,
                            DeathRev = m.DeathRev,
                            DisplayLineNumber = newLineNum,
                            OldLineNumber = oldLineNum,
                        });
                        sb.Append(m.Text).Append('\n');
                    }
                }
            }
            else // MultipleRevisions
            {
                var isRange = startRev < endRev;
                foreach (var m in MasterLines)
                {
                    if (m.BirthRev > endRev || m.DeathRev <= startRev)
                        continue;

                    if (!isRange)
                    {
                        if (m.DeathRev <= endRev)
                            continue;

                        newLineNum++;
                        var state = m.BirthRev == endRev ? TimeLapseLineState.Added : TimeLapseLineState.Normal;
                        if (state == TimeLapseLineState.Added)
                            addedCount++;
                        var effBirth = Math.Clamp(m.EffectiveBirthRev, 0, endRev);
                        lines.Add(new TimeLapseViewLine
                        {
                            Master = m,
                            State = state,
                            BirthRev = effBirth,
                            TimelineBirthRev = m.BirthRev,
                            DeathRev = m.DeathRev,
                            DisplayLineNumber = newLineNum,
                            OldLineNumber = 0,
                        });
                        sb.Append(m.Text).Append('\n');
                    }
                    else
                    {
                        var existedAtStart = m.BirthRev <= startRev && m.DeathRev > startRev;
                        var aliveAtEnd = m.BirthRev <= endRev && m.DeathRev > endRev;
                        var effBirth = Math.Clamp(m.EffectiveBirthRev, 0, endRev);

                        TimeLapseLineState state;
                        var dispNum = 0;
                        var oldNum = 0;

                        if (existedAtStart && aliveAtEnd)
                        {
                            state = TimeLapseLineState.Normal;
                            oldLineNum++;
                            newLineNum++;
                            oldNum = oldLineNum;
                            dispNum = newLineNum;
                        }
                        else if (!existedAtStart && aliveAtEnd)
                        {
                            state = TimeLapseLineState.Added;
                            newLineNum++;
                            dispNum = newLineNum;
                            addedCount++;
                        }
                        else if (existedAtStart && !aliveAtEnd)
                        {
                            state = TimeLapseLineState.Deleted;
                            oldLineNum++;
                            oldNum = oldLineNum;
                            deletedCount++;
                        }
                        else
                        {
                            state = TimeLapseLineState.Transient;
                            deletedCount++;
                        }

                        lines.Add(new TimeLapseViewLine
                        {
                            Master = m,
                            State = state,
                            BirthRev = effBirth,
                            TimelineBirthRev = m.BirthRev,
                            DeathRev = m.DeathRev,
                            DisplayLineNumber = dispNum,
                            OldLineNumber = oldNum,
                        });
                        sb.Append(m.Text).Append('\n');
                    }
                }
            }

            if (sb.Length > 0)
                sb.Length--;

            // Group contiguous lines into Perforce-style chunks and identify change blocks for Prev/Next Change jumping
            var changeBlocks = new List<int>();
            var chunkId = -1;
            var i = 0;
            while (i < lines.Count)
            {
                chunkId++;
                var first = lines[i];
                var j = i + 1;
                while (j < lines.Count)
                {
                    var cur = lines[j];
                    if (cur.BirthRev != first.BirthRev ||
                        cur.DeathRev != first.DeathRev ||
                        cur.State != first.State)
                        break;
                    j++;
                }

                var count = j - i;
                var startDocLine = i + 1;
                for (var k = i; k < j; k++)
                {
                    var item = lines[k];
                    item.ChunkId = chunkId;
                    item.ChunkStartDocLine = startDocLine;
                    item.ChunkLineCount = count;
                    item.IsFirstInChunk = k == i;
                    item.IsLastInChunk = k == j - 1;
                }

                var isChangeBlock = mode == TimeLapseMode.SingleRevision
                    ? first.TimelineBirthRev == endRev
                    : first.State != TimeLapseLineState.Normal;

                if (isChangeBlock)
                    changeBlocks.Add(startDocLine);

                i = j;
            }

            return new TimeLapseViewSnapshot
            {
                Source = this,
                Mode = mode,
                StartRevIndex = startRev,
                EndRevIndex = endRev,
                Content = sb.ToString(),
                Lines = lines,
                ChangeBlockStartLines = changeBlocks,
                AddedCount = addedCount,
                DeletedCount = deletedCount,
                MaxLineNumber = Math.Max(1, Math.Max(newLineNum, oldLineNum)),
            };
        }
    }
}
