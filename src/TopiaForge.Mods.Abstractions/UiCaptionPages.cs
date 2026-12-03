using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace TopiaForge.Mods
{
    internal readonly struct UiCaptionPage
    {
        internal UiCaptionPage(string firstLine, string? secondLine, double durationSeconds, int firstElement)
        {
            FirstLine = firstLine;
            SecondLine = secondLine;
            DurationSeconds = durationSeconds;
            FirstElement = firstElement;
        }

        internal string FirstLine { get; }
        internal string? SecondLine { get; }
        internal double DurationSeconds { get; }
        internal int FirstElement { get; }
    }

    /// <summary>Immutable two-line pages prepared using the actual body typography and available width.</summary>
    internal sealed class UiCaptionPages
    {
        private const double MaximumReadingTime = 8d;
        internal const double BaseReadingTime = 1.5d;

        private readonly UiCaptionPage[] pages;

        private UiCaptionPages(UiCaptionRequest request, UiCaptionPage[] pages)
        {
            Request = request;
            this.pages = pages;
        }

        internal UiCaptionRequest Request { get; }

        internal int Count => pages.Length;
        internal UiCaptionPage this[int index] => pages[index];

        internal int PageAt(int element)
        {
            var index = 0;
            while (index + 1 < pages.Length && pages[index + 1].FirstElement <= element)
                index++;
            return index;
        }

        /// <summary>Wraps literal text at spaces when possible, without splitting a displayed character.</summary>
        internal static bool TryCreate(UiCaptionRequest request, double bodyWidth, Func<string, double> measureLiteralLine,
            [NotNullWhen(true)] out UiCaptionPages? result)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            if (measureLiteralLine == null) throw new ArgumentNullException(nameof(measureLiteralLine));
            result = null;
            if (!double.IsFinite(bodyWidth) || bodyWidth <= 0d) return false;

            var text = request.Kind == UiCaptionKind.Sound ? "[" + request.Text + "]" : request.Text;
            var elements = StringInfo.ParseCombiningCharacters(text);
            var lines = new List<(string Text, int Characters, int FirstElement)>();
            for (var first = 0; first < elements.Length;)
            {
                var end = FindFittingEnd(text, elements, first, bodyWidth, measureLiteralLine);
                if (end <= first) return false;
                if (end < elements.Length && !IsSpace(text, elements, end))
                {
                    var wordEnd = end - 1;
                    while (wordEnd > first && !IsSpace(text, elements, wordEnd))
                        wordEnd--;
                    if (wordEnd > first)
                        end = wordEnd;
                }

                var line = Slice(text, elements, first, end);
                lines.Add((line, end - first, first));
                first = end;
                while (first < elements.Length && IsSpace(text, elements, first))
                    first++;
            }

            var pages = new UiCaptionPage[(lines.Count + 1) / 2];
            var minimumPerPage = request.MinimumDuration / pages.Length;
            for (var index = 0; index < pages.Length; index++)
            {
                var first = lines[index * 2];
                var second = index * 2 + 1 < lines.Count ? lines[index * 2 + 1] : default;
                var readingTime = Math.Min(MaximumReadingTime, BaseReadingTime + (first.Characters + second.Characters) / 15d);
                pages[index] = new UiCaptionPage(first.Text, second.Text, Math.Max(minimumPerPage, readingTime), first.FirstElement);
            }

            result = new UiCaptionPages(request, pages);
            return true;
        }

        private static int FindFittingEnd(string text, int[] elements, int first, double width, Func<string, double> measure)
        {
            var best = first;
            var last = elements.Length;
            var whole = measure(Slice(text, elements, first, last));
            if (!double.IsFinite(whole) || whole < 0d) return -1;
            if (whole <= width) return last;

            while (best + 1 < last)
            {
                var middle = best + (last - best) / 2;
                var measured = measure(Slice(text, elements, first, middle));
                if (!double.IsFinite(measured) || measured < 0d) return -1;
                if (measured <= width)
                    best = middle;
                else
                    last = middle;
            }
            return best;
        }

        private static bool IsSpace(string text, int[] elements, int index)
        {
            var limit = index + 1 == elements.Length ? text.Length : elements[index + 1];
            return text[elements[index]] == ' ' && limit == elements[index] + 1;
        }

        private static string Slice(string text, int[] elements, int first, int end)
        {
            var start = elements[first];
            var limit = end == elements.Length ? text.Length : elements[end];
            return text.Substring(start, limit - start);
        }
    }
}
