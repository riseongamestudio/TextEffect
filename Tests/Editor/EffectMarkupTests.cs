using System;
using NUnit.Framework;

namespace RiseOn.TextEffect.Tests
{
    public sealed class EffectMarkupTests
    {
        [Test]
        public void NullInputThrows()
        {
            Assert.Throws<ArgumentNullException>(() => EffectMarkup.Parse(null));
        }

        [TestCase("")]
        [TestCase("plain text")]
        [TestCase("<b>Hello</b><sprite name=\"fish\">")]
        public void TextWithoutEffectIsPreserved(string input)
        {
            var result = EffectMarkup.Parse(input);
            Assert.That(result.Text, Is.EqualTo(input));
            Assert.That(result.Spans, Is.Empty);
        }

        [Test]
        public void NestedAndRepeatedEffectsUseOpeningOrder()
        {
            var result = EffectMarkup.Parse("x<wave>A<shake>B<wave>C</wave>D</shake>E</wave><tilt>F</tilt>");
            Assert.That(result.Text, Is.EqualTo("xABCDEF"));
            Assert.That(result.Spans.Length, Is.EqualTo(4));
            Span(result, 0, "wave", 1, 6);
            Span(result, 1, "shake", 2, 5);
            Span(result, 2, "wave", 3, 4);
            Span(result, 3, "tilt", 6, 7);
        }

        [Test]
        public void CrossingEffectsAreMatchedIndependently()
        {
            var result = EffectMarkup.Parse("<wave>A<shake>B</wave>C</shake>");
            Assert.That(result.Text, Is.EqualTo("ABC"));
            Span(result, 0, "wave", 0, 2);
            Span(result, 1, "shake", 1, 3);
        }

        [Test]
        public void AdjacentAndEmptyRangesAreRetained()
        {
            var result = EffectMarkup.Parse("<wave></wave><shake>a</shake><shake>b</shake>");
            Assert.That(result.Text, Is.EqualTo("ab"));
            Assert.That(result.Spans.Length, Is.EqualTo(3));
            Span(result, 0, "wave", 0, 0);
            Span(result, 1, "shake", 0, 1);
            Span(result, 2, "shake", 1, 2);
        }

        [Test]
        public void NamesAreCaseInsensitiveAndNormalized()
        {
            var result = EffectMarkup.Parse("<WAVE>A</WaVe><SHAKE>B</shake><Tilt>C</TILT>");
            Assert.That(result.Text, Is.EqualTo("ABC"));
            Span(result, 0, "wave", 0, 1);
            Span(result, 1, "shake", 1, 2);
            Span(result, 2, "tilt", 2, 3);
        }

        [Test]
        public void OffsetsIncludeTmpMarkupAndUtf16Surrogates()
        {
            var result = EffectMarkup.Parse("😀<b><wave>A😀<i>B</i></wave></b>");
            Assert.That(result.Text, Is.EqualTo("😀<b>A😀<i>B</i></b>"));
            Span(result, 0, "wave", 5, 16);
            Assert.That(result.Text.Substring(result.Spans[0].Start,
                result.Spans[0].End - result.Spans[0].Start), Is.EqualTo("A😀<i>B</i>"));
        }

        [Test]
        public void QuotedTmpAttributesAreOpaque()
        {
            const string prefix = "<link=\"a>b<wave>\"><sprite name='fish> <shake>'>";
            var result = EffectMarkup.Parse(prefix + "<tilt>X</tilt></link>");
            Assert.That(result.Text, Is.EqualTo(prefix + "X</link>"));
            Assert.That(result.Spans.Length, Is.EqualTo(1));
            Span(result, 0, "tilt", prefix.Length, prefix.Length + 1);
        }

        [Test]
        public void NoparseContentAndDelimitersArePreserved()
        {
            const string literal = "<NoParse><wave>literal</wave><shake>x</shake></NOPARSE>";
            var result = EffectMarkup.Parse("<tilt>" + literal + "!</tilt><wave>Y</wave>");
            Assert.That(result.Text, Is.EqualTo(literal + "!Y"));
            Assert.That(result.Spans.Length, Is.EqualTo(2));
            Span(result, 0, "tilt", 0, literal.Length + 1);
            Span(result, 1, "wave", literal.Length + 1, literal.Length + 2);
        }

        [Test]
        public void UnclosedNoparseSuppressesFollowingEffects()
        {
            const string input = "<noparse><wave>A</wave>";
            var result = EffectMarkup.Parse(input);
            Assert.That(result.Text, Is.EqualTo(input));
            Assert.That(result.Spans, Is.Empty);
        }

        [Test]
        public void LiteralMalformedMarkupCannotHideNoparseClosingTag()
        {
            const string literal = "<noparse><broken=\" <wave> literal </noparse>";
            var result = EffectMarkup.Parse(literal + "<wave>X</wave>");
            Assert.That(result.Text, Is.EqualTo(literal + "X"));
            Assert.That(result.Spans.Length, Is.EqualTo(1));
            Span(result, 0, "wave", literal.Length, literal.Length + 1);
        }

        [TestCase("<wave>A")]
        [TestCase("A</wave>")]
        [TestCase("<wave speed=2>A</wave>")]
        [TestCase("<wave/>A</wave>")]
        [TestCase("<wave >A</wave>")]
        [TestCase("<wave")]
        [TestCase("<link=\"unterminated > <wave>A</wave>")]
        public void UnmatchedAndMalformedTagsStayLiteral(string input)
        {
            var result = EffectMarkup.Parse(input);
            Assert.That(result.Text, Is.EqualTo(input));
            Assert.That(result.Spans, Is.Empty);
        }

        [Test]
        public void UnmatchedTagsContributeToOffsetsOfMatchedTags()
        {
            var result = EffectMarkup.Parse("</wave><wave>A<shake>B</wave><tilt>C</tilt>");
            Assert.That(result.Text, Is.EqualTo("</wave>A<shake>BC"));
            Assert.That(result.Spans.Length, Is.EqualTo(2));
            Span(result, 0, "wave", 7, 16);
            Span(result, 1, "tilt", 16, 17);
        }

        [Test]
        public void RepeatedSameNameUsesNearestUnclosedOpening()
        {
            var result = EffectMarkup.Parse("<wave>A<wave>B</wave>C");
            Assert.That(result.Text, Is.EqualTo("<wave>ABC"));
            Assert.That(result.Spans.Length, Is.EqualTo(1));
            Span(result, 0, "wave", 7, 8);
        }

        [Test]
        public void DeepNestingDoesNotUseRecursiveParsing()
        {
            const int depth = 12000;
            string input = string.Concat(System.Linq.Enumerable.Repeat("<wave>", depth)) + "x" +
                           string.Concat(System.Linq.Enumerable.Repeat("</wave>", depth));
            var result = EffectMarkup.Parse(input);
            Assert.That(result.Text, Is.EqualTo("x"));
            Assert.That(result.Spans.Length, Is.EqualTo(depth));
            Span(result, 0, "wave", 0, 1);
            Span(result, depth - 1, "wave", 0, 1);
        }

        private static void Span(ParsedText result, int index, string name, int start, int end)
        {
            Assert.That(result.Spans[index].Name, Is.EqualTo(name));
            Assert.That(result.Spans[index].Start, Is.EqualTo(start));
            Assert.That(result.Spans[index].End, Is.EqualTo(end));
        }
    }
}