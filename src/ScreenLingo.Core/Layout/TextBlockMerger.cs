using System.Text;
using System.Text.RegularExpressions;
using ScreenLingo.Core.Models;

namespace ScreenLingo.Core.Layout;

/// <summary>
/// Merges raw OCR lines into visually coherent paragraph/label blocks for XiaoAi-style in-place translation.
/// </summary>
public static partial class TextBlockMerger
{
    private const double MaxHeightRatio = 1.48;
    private const double MaxVerticalGapFactor = 0.85;
    private const double MinVerticalGapFactor = -0.35;
    private const double MaxAlignmentDriftFactor = 2.2;
    private const double MinHorizontalOverlapRatio = 0.30;
    private const double SameLineOverlapRatio = 0.55;
    private const double SameLineMaxHorizontalGapFactor = 1.6;

    [GeneratedRegex(@"^\s*(at\s+\S+|File\s+""|Traceback\b|Caused by:|#\d+\s)", RegexOptions.Compiled)]
    private static partial Regex StackTraceLineRegex();

    public static IReadOnlyList<OcrBlock> MergeLines(IReadOnlyList<OcrLineBox> rawLines)
    {
        if (rawLines is null || rawLines.Count == 0)
        {
            return [];
        }

        // Step 1: Clean empty lines and normalize bounds.
        var cleaned = new List<OcrLineBox>(rawLines.Count);
        foreach (var line in rawLines)
        {
            string text = CleanLineText(line.Text);
            if (string.IsNullOrEmpty(text) || line.Bounds.IsEmpty)
            {
                continue;
            }

            cleaned.Add(line with { Text = text });
        }

        if (cleaned.Count == 0)
        {
            return [];
        }

        // Step 2: Merge horizontal fragments on the exact same visual row first.
        var mergedRows = MergeSameRowFragments(cleaned);

        // Step 3: Sort rows top-to-bottom, left-to-right.
        mergedRows.Sort(static (a, b) =>
        {
            int yDiff = a.Bounds.Y.CompareTo(b.Bounds.Y);
            return yDiff != 0 ? yDiff : a.Bounds.X.CompareTo(b.Bounds.X);
        });

        // Step 4: Greedily cluster adjacent rows into paragraph/column-respecting blocks.
        var groups = new List<List<OcrLineBox>>();
        foreach (var row in mergedRows)
        {
            List<OcrLineBox>? bestGroup = null;
            double bestDistance = double.MaxValue;

            foreach (var group in groups)
            {
                var last = group[^1];
                if (!CanMergeVertically(group, last, row, out double verticalGap))
                {
                    continue;
                }

                double score = Math.Abs(verticalGap) + Math.Abs(row.Bounds.X - last.Bounds.X) * 0.15;
                if (score < bestDistance)
                {
                    bestDistance = score;
                    bestGroup = group;
                }
            }

            if (bestGroup is not null)
            {
                bestGroup.Add(row);
            }
            else
            {
                groups.Add([row]);
            }
        }

        // Step 5: Sort final blocks in natural reading order (top-to-bottom, left-to-right).
        var blocks = new List<OcrBlock>(groups.Count);
        groups.Sort(static (a, b) =>
        {
            var rectA = UnionRect(a);
            var rectB = UnionRect(b);
            // If two blocks are visually on the same horizontal band, sort left-to-right.
            int verticalOverlap = Math.Min(rectA.Bottom, rectB.Bottom) - Math.Max(rectA.Y, rectB.Y);
            int minHeight = Math.Min(rectA.Height, rectB.Height);
            if (minHeight > 0 && verticalOverlap >= minHeight * 0.5)
            {
                return rectA.X.CompareTo(rectB.X);
            }

            return rectA.Y.CompareTo(rectB.Y);
        });

        for (int i = 0; i < groups.Count; i++)
        {
            var group = groups[i];
            var union = UnionRect(group);
            double avgLineHeight = group.Average(static l => (double)l.Bounds.Height);
            string joinedText = JoinGroupLines(group);
            blocks.Add(new OcrBlock(i, joinedText, union, avgLineHeight, group.Count));
        }

        return blocks;
    }

    private static List<OcrLineBox> MergeSameRowFragments(List<OcrLineBox> lines)
    {
        var sorted = new List<OcrLineBox>(lines);
        sorted.Sort(static (a, b) =>
        {
            int xDiff = a.Bounds.X.CompareTo(b.Bounds.X);
            return xDiff != 0 ? xDiff : a.Bounds.Y.CompareTo(b.Bounds.Y);
        });

        var result = new List<OcrLineBox>();
        foreach (var line in sorted)
        {
            int mergeIndex = -1;
            int bestGap = int.MaxValue;

            for (int i = 0; i < result.Count; i++)
            {
                var existing = result[i];
                int overlapY = Math.Min(existing.Bounds.Bottom, line.Bounds.Bottom) - Math.Max(existing.Bounds.Y, line.Bounds.Y);
                int minH = Math.Min(existing.Bounds.Height, line.Bounds.Height);
                int maxH = Math.Max(existing.Bounds.Height, line.Bounds.Height);
                if (minH <= 0 || overlapY < minH * SameLineOverlapRatio || (double)maxH / minH > MaxHeightRatio)
                {
                    continue;
                }

                int gapX = line.Bounds.X - existing.Bounds.Right;
                double avgH = (existing.Bounds.Height + line.Bounds.Height) * 0.5;
                if (gapX >= -avgH * 0.4 && gapX <= avgH * SameLineMaxHorizontalGapFactor && gapX < bestGap)
                {
                    bestGap = gapX;
                    mergeIndex = i;
                }
            }

            if (mergeIndex >= 0)
            {
                var existing = result[mergeIndex];
                string separator = NeedsSpaceBetween(existing.Text, line.Text) ? " " : "";
                var combinedWords = new List<OcrWordBox>(existing.Words.Count + line.Words.Count);
                combinedWords.AddRange(existing.Words);
                combinedWords.AddRange(line.Words);
                result[mergeIndex] = new OcrLineBox(
                    existing.Text + separator + line.Text,
                    UnionTwo(existing.Bounds, line.Bounds),
                    combinedWords);
            }
            else
            {
                result.Add(line);
            }
        }

        return result;
    }

    private static bool CanMergeVertically(
        List<OcrLineBox> group,
        OcrLineBox previous,
        OcrLineBox candidate,
        out double verticalGap)
    {
        verticalGap = candidate.Bounds.Y - previous.Bounds.Bottom;
        double avgH = (previous.Bounds.Height + candidate.Bounds.Height) * 0.5;
        double minH = Math.Min(previous.Bounds.Height, candidate.Bounds.Height);
        double maxH = Math.Max(previous.Bounds.Height, candidate.Bounds.Height);

        if (minH <= 0 || maxH / minH > MaxHeightRatio)
        {
            return false;
        }

        if (verticalGap < avgH * MinVerticalGapFactor || verticalGap > avgH * MaxVerticalGapFactor)
        {
            return false;
        }

        // Prevent merging distinct stack-trace frames or separate bullet/menu labels that don't wrap.
        var groupBounds = UnionRect(group);
        int overlapX = Math.Min(groupBounds.Right, candidate.Bounds.Right) - Math.Max(groupBounds.X, candidate.Bounds.X);
        int narrowerWidth = Math.Min(groupBounds.Width, candidate.Bounds.Width);
        if (narrowerWidth <= 0 || overlapX < narrowerWidth * MinHorizontalOverlapRatio)
        {
            return false;
        }

        double leftDiff = Math.Abs(candidate.Bounds.X - previous.Bounds.X);
        double groupLeftDiff = Math.Abs(candidate.Bounds.X - groupBounds.X);
        double centerPrev = previous.Bounds.X + previous.Bounds.Width * 0.5;
        double centerCand = candidate.Bounds.X + candidate.Bounds.Width * 0.5;
        double centerDiff = Math.Abs(centerCand - centerPrev);

        bool leftAligned = Math.Min(leftDiff, groupLeftDiff) <= avgH * MaxAlignmentDriftFactor;
        bool centerAligned = centerDiff <= avgH * MaxAlignmentDriftFactor;

        if (!leftAligned && !centerAligned)
        {
            return false;
        }

        // Short single-word / short UI labels stacked vertically (e.g., navigation menus) shouldn't merge
        // if the previous line is very short and doesn't look like a wrapped sentence.
        if (group.Count == 1
            && previous.Text.Length <= 18
            && candidate.Text.Length <= 18
            && !previous.Text.EndsWith(',')
            && !previous.Text.EndsWith('-')
            && !previous.Text.EndsWith(':')
            && verticalGap > avgH * 0.42
            && !LooksLikeContinuation(previous.Text, candidate.Text))
        {
            return false;
        }

        return true;
    }

    private static bool LooksLikeContinuation(string previous, string next)
    {
        if (string.IsNullOrEmpty(previous) || string.IsNullOrEmpty(next))
        {
            return false;
        }

        char firstNext = next[0];
        return char.IsLower(firstNext);
    }

    private static string JoinGroupLines(List<OcrLineBox> group)
    {
        if (group.Count == 1)
        {
            return group[0].Text;
        }

        var builder = new StringBuilder();
        for (int i = 0; i < group.Count; i++)
        {
            string line = group[i].Text;
            if (i == 0)
            {
                builder.Append(line);
                continue;
            }

            string prev = group[i - 1].Text;
            if (StackTraceLineRegex().IsMatch(line) || StackTraceLineRegex().IsMatch(prev))
            {
                builder.Append('\n').Append(line);
            }
            else if (prev.EndsWith('-') && prev.Length > 1 && char.IsLetter(prev[^2]) && line.Length > 0 && char.IsLetter(line[0]))
            {
                builder.Length -= 1;
                builder.Append(line);
            }
            else if (NeedsSpaceBetween(prev, line))
            {
                builder.Append(' ').Append(line);
            }
            else
            {
                builder.Append(line);
            }
        }

        return builder.ToString().Trim();
    }

    private static bool NeedsSpaceBetween(string left, string right)
    {
        if (string.IsNullOrEmpty(left) || string.IsNullOrEmpty(right))
        {
            return false;
        }

        char lastLeft = left[^1];
        char firstRight = right[0];
        if (char.IsWhiteSpace(lastLeft) || char.IsWhiteSpace(firstRight))
        {
            return false;
        }

        return !(IsCjk(lastLeft) && IsCjk(firstRight));
    }

    private static bool IsCjk(char c) =>
        (c >= '\u4E00' && c <= '\u9FFF')
        || (c >= '\u3400' && c <= '\u4DBF')
        || (c >= '\u3040' && c <= '\u30FF')
        || (c >= '\uAC00' && c <= '\uD7AF');

    public static string CleanLineText(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return string.Empty;
        }

        var sb = new StringBuilder(raw.Length);
        bool previousWasSpace = false;
        foreach (char c in raw)
        {
            if (c is '\u0000' or '\u000B' or '\u000C' or '\uFEFF' or '\u200B' or '\u200C' or '\u200D' or '\u2060')
            {
                continue;
            }

            char normalized = c == '\u00A0' || c == '\r' || c == '\n' || c == '\t' ? ' ' : c;
            if (normalized == ' ')
            {
                if (!previousWasSpace && sb.Length > 0)
                {
                    sb.Append(' ');
                    previousWasSpace = true;
                }
            }
            else
            {
                sb.Append(normalized);
                previousWasSpace = false;
            }
        }

        return sb.ToString().Trim();
    }

    private static PixelRect UnionTwo(PixelRect a, PixelRect b)
    {
        int left = Math.Min(a.X, b.X);
        int top = Math.Min(a.Y, b.Y);
        int right = Math.Max(a.Right, b.Right);
        int bottom = Math.Max(a.Bottom, b.Bottom);
        return new PixelRect(left, top, right - left, bottom - top);
    }

    private static PixelRect UnionRect(List<OcrLineBox> lines)
    {
        var rect = lines[0].Bounds;
        for (int i = 1; i < lines.Count; i++)
        {
            rect = UnionTwo(rect, lines[i].Bounds);
        }

        return rect;
    }
}
