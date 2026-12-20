using System;
using System.Collections.Generic;
using System.Text;

namespace ZSE.Launcher.Core
{
    public enum ReleaseNoteBlockKind
    {
        Paragraph = 0,
        Heading1 = 1,
        Heading2 = 2,
        Heading3 = 3,
        Bullet = 4,
        Spacer = 5
    }

    public sealed class ReleaseNoteSpan
    {
        public string Text { get; }
        public bool IsBold { get; }
        public bool IsCode { get; }

        public ReleaseNoteSpan(string text, bool isBold = false, bool isCode = false)
        {
            Text = text;
            IsBold = isBold;
            IsCode = isCode;
        }
    }

    public sealed class ReleaseNoteBlock
    {
        public ReleaseNoteBlockKind Kind { get; }
        public IReadOnlyList<ReleaseNoteSpan> Spans { get; }

        public ReleaseNoteBlock(ReleaseNoteBlockKind kind, IReadOnlyList<ReleaseNoteSpan> spans)
        {
            Kind = kind;
            Spans = spans;
        }
    }

    /// <summary>
    /// Minimal Markdown-lite parser for GitHub release notes:
    /// supports # / ## / ### headings, - / * bullet points, **bold**, and `inline code`.
    /// Unclosed delimiters fall back safely to literal text.
    /// </summary>
    public static class ReleaseNotesParser
    {
        public static IReadOnlyList<ReleaseNoteBlock> Parse(string? markdown)
        {
            var blocks = new List<ReleaseNoteBlock>();
            if (string.IsNullOrWhiteSpace(markdown))
            {
                return blocks;
            }

            string normalized = markdown.Replace("\r\n", "\n").Replace('\r', '\n');
            string[] lines = normalized.Split('\n');
            bool lastWasSpacer = true;

            foreach (string rawLine in lines)
            {
                string line = rawLine.Trim();
                if (line.Length == 0)
                {
                    if (!lastWasSpacer)
                    {
                        blocks.Add(new ReleaseNoteBlock(ReleaseNoteBlockKind.Spacer, Array.Empty<ReleaseNoteSpan>()));
                        lastWasSpacer = true;
                    }

                    continue;
                }

                lastWasSpacer = false;

                if (line.StartsWith("### ", StringComparison.Ordinal))
                {
                    blocks.Add(new ReleaseNoteBlock(ReleaseNoteBlockKind.Heading3, ParseInlineSpans(line.Substring(4).Trim())));
                }
                else if (line.StartsWith("## ", StringComparison.Ordinal))
                {
                    blocks.Add(new ReleaseNoteBlock(ReleaseNoteBlockKind.Heading2, ParseInlineSpans(line.Substring(3).Trim())));
                }
                else if (line.StartsWith("# ", StringComparison.Ordinal))
                {
                    blocks.Add(new ReleaseNoteBlock(ReleaseNoteBlockKind.Heading1, ParseInlineSpans(line.Substring(2).Trim())));
                }
                else if ((line.StartsWith("- ", StringComparison.Ordinal) || line.StartsWith("* ", StringComparison.Ordinal)) &&
                         line.Length > 2)
                {
                    blocks.Add(new ReleaseNoteBlock(ReleaseNoteBlockKind.Bullet, ParseInlineSpans(line.Substring(2).Trim())));
                }
                else
                {
                    blocks.Add(new ReleaseNoteBlock(ReleaseNoteBlockKind.Paragraph, ParseInlineSpans(line)));
                }
            }

            if (blocks.Count > 0 && blocks[blocks.Count - 1].Kind == ReleaseNoteBlockKind.Spacer)
            {
                blocks.RemoveAt(blocks.Count - 1);
            }

            return blocks;
        }

        public static IReadOnlyList<ReleaseNoteSpan> ParseInlineSpans(string text)
        {
            var spans = new List<ReleaseNoteSpan>();
            if (string.IsNullOrEmpty(text))
            {
                return spans;
            }

            var current = new StringBuilder();
            int i = 0;

            void FlushNormal()
            {
                if (current.Length > 0)
                {
                    spans.Add(new ReleaseNoteSpan(current.ToString()));
                    current.Clear();
                }
            }

            while (i < text.Length)
            {
                if (i + 1 < text.Length && text[i] == '*' && text[i + 1] == '*')
                {
                    int close = text.IndexOf("**", i + 2, StringComparison.Ordinal);
                    if (close > i + 2)
                    {
                        FlushNormal();
                        spans.Add(new ReleaseNoteSpan(text.Substring(i + 2, close - (i + 2)), isBold: true));
                        i = close + 2;
                        continue;
                    }
                }

                if (text[i] == '`')
                {
                    int close = text.IndexOf('`', i + 1);
                    if (close > i + 1)
                    {
                        FlushNormal();
                        spans.Add(new ReleaseNoteSpan(text.Substring(i + 1, close - (i + 1)), isCode: true));
                        i = close + 1;
                        continue;
                    }
                }

                current.Append(text[i]);
                i++;
            }

            FlushNormal();
            return spans;
        }
    }
}
