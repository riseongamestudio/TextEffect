using System;
using System.Collections.Generic;
using System.Text;

namespace RiseOn.TextEffect
{
    /// <summary>A named effect range in the cleaned string, using UTF-16 offsets.</summary>
    public readonly struct EffectSpan
    {
        public int Start { get; }
        public int End { get; }
        public string Name { get; }

        public EffectSpan(int start, int end, string name)
        {
            Start = start;
            End = end;
            Name = name;
        }
    }

    public sealed class ParsedText
    {
        public string Text { get; }
        public EffectSpan[] Spans { get; }

        public ParsedText(string text, EffectSpan[] spans)
        {
            Text = text;
            Spans = spans;
        }
    }

    /// <summary>
    /// Removes paired wave, shake and tilt tags without interpreting TMP markup.
    /// Offsets include retained TMP markup, matching TMP_CharacterInfo.index.
    /// Unmatched effect tags and tags inside noparse remain literal.
    /// </summary>
    public static class EffectMarkup
    {
        private struct Token
        {
            public int Start;
            public int Length;
            public int Kind;
            public bool Closing;
            public bool Matched;
            public int Opening;
            public int Span;
        }

        public static ParsedText Parse(string input)
        {
            if (input == null)
                throw new ArgumentNullException(nameof(input));
            if (input.IndexOf('<') < 0)
                return new ParsedText(input, Array.Empty<EffectSpan>());

            var tokens = new List<Token>();
            var pending = new[] { new Stack<int>(), new Stack<int>(), new Stack<int>() };
            bool noParse = false;
            int spanCount = 0;

            for (int position = 0; position < input.Length; position++)
            {
                if (input[position] != '<')
                    continue;

                // Noparse bodies are literal, so even unmatched quotes and '<'
                // characters cannot hide the closing noparse delimiter.
                if (noParse)
                {
                    const int closingLength = 10; // </noparse>
                    if (input.Length - position >= closingLength &&
                        input[position + 1] == '/' && input[position + 9] == '>' &&
                        EqualsTag(input, position + 2, 7, "noparse"))
                    {
                        noParse = false;
                        position += closingLength - 1;
                    }
                    continue;
                }

                int end = FindTagEnd(input, position + 1);
                if (end < 0)
                    break;

                int start = position + 1;
                bool closing = start < end && input[start] == '/';
                if (closing)
                    start++;
                int length = end - start;

                if (EqualsTag(input, start, length, "noparse"))
                {
                    if (closing)
                        noParse = false;
                    else
                        noParse = true;
                }
                else
                {
                    int kind = EffectKind(input, start, length);
                    if (kind >= 0)
                    {
                        var token = new Token
                        {
                            Start = position,
                            Length = end - position + 1,
                            Kind = kind,
                            Closing = closing,
                            Opening = -1,
                            Span = -1
                        };
                        if (!closing)
                        {
                            pending[kind].Push(tokens.Count);
                        }
                        else if (pending[kind].Count != 0)
                        {
                            int openingIndex = pending[kind].Pop();
                            var opening = tokens[openingIndex];
                            opening.Matched = true;
                            tokens[openingIndex] = opening;
                            token.Matched = true;
                            token.Opening = openingIndex;
                            spanCount++;
                        }
                        tokens.Add(token);
                    }
                }

                // Skip entire TMP tags, including angle brackets in quoted attributes.
                position = end;
            }

            if (spanCount == 0)
                return new ParsedText(input, Array.Empty<EffectSpan>());

            var text = new StringBuilder(input.Length);
            var spans = new EffectSpan[spanCount];
            int source = 0;
            int nextSpan = 0;
            for (int i = 0; i < tokens.Count; i++)
            {
                var token = tokens[i];
                if (!token.Matched)
                    continue;

                text.Append(input, source, token.Start - source);
                source = token.Start + token.Length;
                if (!token.Closing)
                {
                    token.Span = nextSpan++;
                    tokens[i] = token;
                    spans[token.Span] = new EffectSpan(text.Length, text.Length, EffectName(token.Kind));
                }
                else
                {
                    int index = tokens[token.Opening].Span;
                    var span = spans[index];
                    spans[index] = new EffectSpan(span.Start, text.Length, span.Name);
                }
            }
            text.Append(input, source, input.Length - source);
            return new ParsedText(text.ToString(), spans);
        }

        private static int FindTagEnd(string input, int start)
        {
            char quote = '\0';
            for (int i = start; i < input.Length; i++)
            {
                char c = input[i];
                if (quote != '\0')
                {
                    if (c == quote)
                        quote = '\0';
                }
                else if (c == '"' || c == '\'')
                {
                    quote = c;
                }
                else if (c == '>')
                {
                    return i;
                }
            }
            return -1;
        }

        private static int EffectKind(string input, int start, int length)
        {
            if (EqualsTag(input, start, length, "wave")) return 0;
            if (EqualsTag(input, start, length, "shake")) return 1;
            if (EqualsTag(input, start, length, "tilt")) return 2;
            return -1;
        }

        private static string EffectName(int kind)
        {
            switch (kind)
            {
                case 0: return "wave";
                case 1: return "shake";
                default: return "tilt";
            }
        }

        private static bool EqualsTag(string input, int start, int length, string name)
        {
            if (length != name.Length)
                return false;
            for (int i = 0; i < length; i++)
            {
                char c = input[start + i];
                if (c >= 'A' && c <= 'Z')
                    c = (char)(c + ('a' - 'A'));
                if (c != name[i])
                    return false;
            }
            return true;
        }
    }
}