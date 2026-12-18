using System.Collections.Generic;
using System.IO;
using System.Text;

namespace LibraryCsvExporter
{
    /// <summary>
    /// Minimal RFC 4180 writer. No external dependencies on purpose: Playnite cannot load
    /// a second version of assemblies it already ships (e.g. CsvHelper, Newtonsoft.Json).
    /// </summary>
    public static class CsvWriter
    {
        public const string LineEnding = "\r\n";

        private static readonly char[] CharsRequiringQuotes = { ',', '"', '\r', '\n' };

        /// <summary>Escapes a single field. Null becomes an empty field.</summary>
        public static string EscapeField(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return string.Empty;
            }

            if (value.IndexOfAny(CharsRequiringQuotes) < 0)
            {
                return value;
            }

            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }

        /// <summary>Formats one record (without the trailing line ending).</summary>
        public static string FormatRow(IEnumerable<string> fields)
        {
            var sb = new StringBuilder();
            var first = true;
            foreach (var field in fields)
            {
                if (!first)
                {
                    sb.Append(',');
                }

                sb.Append(EscapeField(field));
                first = false;
            }

            return sb.ToString();
        }

        /// <summary>Writes one record followed by CRLF.</summary>
        public static void WriteRow(TextWriter writer, IEnumerable<string> fields)
        {
            writer.Write(FormatRow(fields));
            writer.Write(LineEnding);
        }
    }
}
