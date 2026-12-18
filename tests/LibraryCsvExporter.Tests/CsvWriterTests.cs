using System.IO;
using Xunit;

namespace LibraryCsvExporter.Tests
{
    public class CsvWriterTests
    {
        [Theory]
        [InlineData(null, "")]
        [InlineData("", "")]
        [InlineData("Plain Title", "Plain Title")]
        [InlineData("Wiedźmin 3: Dziki Gon", "Wiedźmin 3: Dziki Gon")]
        [InlineData("Zażółć gęślą jaźń", "Zażółć gęślą jaźń")]
        [InlineData("Hello, World", "\"Hello, World\"")]
        [InlineData("The \"Best\" Game", "\"The \"\"Best\"\" Game\"")]
        [InlineData("Line1\nLine2", "\"Line1\nLine2\"")]
        [InlineData("Line1\r\nLine2", "\"Line1\r\nLine2\"")]
        [InlineData("\"", "\"\"\"\"")]
        [InlineData("Ćma, \"łódź\"\nżółw", "\"Ćma, \"\"łódź\"\"\nżółw\"")]
        [InlineData("Tag;Other", "Tag;Other")]
        public void EscapeField_FollowsRfc4180(string input, string expected)
        {
            Assert.Equal(expected, CsvWriter.EscapeField(input));
        }

        [Fact]
        public void WriteRow_JoinsWithCommaAndEndsWithCrlf()
        {
            var sw = new StringWriter();
            CsvWriter.WriteRow(sw, new[] { "a", "b,c", null, "d\"e" });
            Assert.Equal("a,\"b,c\",,\"d\"\"e\"\r\n", sw.ToString());
        }
    }
}
