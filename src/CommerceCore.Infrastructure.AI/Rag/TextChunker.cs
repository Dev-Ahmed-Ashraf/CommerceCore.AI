using System.Text.RegularExpressions;

namespace CommerceCore.Infrastructure.AI.Rag;

/// <summary>
/// Paragraph- and sentence-aware text chunker for multilingual (Arabic &amp; English) RAG ingestion.
/// </summary>
public static partial class TextChunker
{
    // Sentence terminators across English and Arabic punctuation
    private static readonly string[] SentenceDelimiters = [". ", "؟ ", "! ", ".\n", "؟\n", "!\n", "؟", "!", "؛ "];
    private static readonly string[] ClauseDelimiters = [", ", "، ", "; "];

    /// <summary>
    /// Splits raw document text into overlapping chunks without cutting words in half.
    /// </summary>
    /// <param name="rawText">Extracted plain text from PDF, Markdown, or TXT.</param>
    /// <param name="maxChunkChars">Target upper bound per chunk (default 800 characters).</param>
    /// <param name="overlapChars">
    /// Why Overlap?
    /// A policy rule or condition often spans two adjacent sentences (e.g., Sentence A states "Damaged freight claims..."
    /// and Sentence B states "...must be filed within 48 hours"). Without overlap, splitting between A and B isolates
    /// the time limit from its subject. Carrying ~150 trailing characters into the next chunk preserves cross-boundary context.
    /// </param>
    public static IReadOnlyList<string> ChunkText(
        string rawText,
        int maxChunkChars = 800,
        int overlapChars = 150)
    {
        if (string.IsNullOrWhiteSpace(rawText))
        {
            return [];
        }

        if (maxChunkChars <= 100)
        {
            throw new ArgumentOutOfRangeException(nameof(maxChunkChars), "maxChunkChars must be greater than 100.");
        }

        overlapChars = Math.Clamp(overlapChars, 0, maxChunkChars / 2);

        var normalized = NormalizeWhitespace(rawText);
        if (normalized.Length == 0)
        {
            return [];
        }

        if (normalized.Length <= maxChunkChars)
        {
            return [normalized];
        }

        var chunks = new List<string>();
        int start = 0;

        while (start < normalized.Length)
        {
            // Skip any leading whitespace at the beginning of a window
            while (start < normalized.Length && char.IsWhiteSpace(normalized[start]))
            {
                start++;
            }

            if (start >= normalized.Length)
            {
                break;
            }

            // If remaining text fits in a single chunk, emit it and finish
            if (start + maxChunkChars >= normalized.Length)
            {
                var tail = normalized[start..].Trim();
                if (tail.Length > 0)
                {
                    chunks.Add(tail);
                }
                break;
            }

            int windowEnd = start + maxChunkChars;
            int minSplitPosition = start + (maxChunkChars / 2);

            int splitEnd = FindBestSplitBoundary(normalized, minSplitPosition, windowEnd, start);

            var chunk = normalized[start..splitEnd].Trim();
            if (chunk.Length > 0)
            {
                chunks.Add(chunk);
            }

            // Advance cursor backwards from splitEnd by overlapChars, snapping to a clean word boundary
            // so the next chunk never begins with a truncated half-word.
            if (overlapChars == 0)
            {
                start = splitEnd;
            }
            else
            {
                int targetNextStart = Math.Max(start + 1, splitEnd - overlapChars);
                start = SnapToCleanWordStart(normalized, targetNextStart, splitEnd);
            }
        }

        return chunks;
    }

    public static string NormalizeWhitespace(string input)
    {
        // 1. Standardize Windows/Mac line endings to \n
        var text = input.Replace("\r\n", "\n").Replace('\r', '\n');

        // 2. Collapse horizontal spaces/tabs while keeping line breaks intact
        text = HorizontalSpaceRegex().Replace(text, " ");

        // 3. Trim spaces around newlines and collapse 3+ blank lines into a clean \n\n paragraph break
        text = SpaceAroundNewlineRegex().Replace(text, "\n");
        text = ExcessiveNewlinesRegex().Replace(text, "\n\n");

        return text.Trim();
    }

    private static int FindBestSplitBoundary(string text, int minPos, int maxPos, int hardStart)
    {
        int searchLength = maxPos - minPos;

        // Priority 1: Paragraph break (\n\n)
        int paraIdx = text.LastIndexOf("\n\n", maxPos, searchLength, StringComparison.Ordinal);
        if (paraIdx >= minPos)
        {
            return paraIdx;
        }

        // Priority 2: Single line break (\n)
        int lineIdx = text.LastIndexOf('\n', maxPos - 1, searchLength);
        if (lineIdx >= minPos)
        {
            return lineIdx;
        }

        // Priority 3: Sentence-ending punctuation (. / ؟ / !)
        int bestSentenceEnd = -1;
        foreach (var delim in SentenceDelimiters)
        {
            int idx = text.LastIndexOf(delim, maxPos, searchLength, StringComparison.Ordinal);
            if (idx >= minPos)
            {
                int candidateEnd = idx + delim.TrimEnd().Length;
                if (candidateEnd > bestSentenceEnd)
                {
                    bestSentenceEnd = candidateEnd;
                }
            }
        }
        if (bestSentenceEnd >= minPos)
        {
            return bestSentenceEnd;
        }

        // Priority 4: Clause punctuation (, / ، / ;)
        foreach (var delim in ClauseDelimiters)
        {
            int idx = text.LastIndexOf(delim, maxPos, searchLength, StringComparison.Ordinal);
            if (idx >= minPos)
            {
                return idx + 1;
            }
        }

        // Priority 5: Never cut in the middle of a word — split at the last space in the entire window
        int spaceIdx = text.LastIndexOf(' ', maxPos - 1, maxPos - hardStart);
        if (spaceIdx > hardStart)
        {
            return spaceIdx;
        }

        // Fallback only for unbroken non-whitespace strings longer than maxChunkChars (e.g., long URL/hash)
        return maxPos;
    }

    private static int SnapToCleanWordStart(string text, int targetStart, int fallbackEnd)
    {
        // If targetStart is already at the start of a word (preceded by whitespace), keep it
        if (targetStart > 0 && char.IsWhiteSpace(text[targetStart - 1]) && !char.IsWhiteSpace(text[targetStart]))
        {
            return targetStart;
        }

        // Otherwise advance forward to the next whitespace boundary so we never slice a word in half
        int nextWs = targetStart;
        while (nextWs < fallbackEnd && !char.IsWhiteSpace(text[nextWs]))
        {
            nextWs++;
        }

        while (nextWs < fallbackEnd && char.IsWhiteSpace(text[nextWs]))
        {
            nextWs++;
        }

        return nextWs < fallbackEnd ? nextWs : fallbackEnd;
    }

    [GeneratedRegex(@"[ \t\f\v]+")]
    private static partial Regex HorizontalSpaceRegex();

    [GeneratedRegex(@" *\n *")]
    private static partial Regex SpaceAroundNewlineRegex();

    [GeneratedRegex(@"\n{3,}")]
    private static partial Regex ExcessiveNewlinesRegex();
}
