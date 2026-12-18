using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Playnite.SDK.Models;
using Xunit;
using Xunit.Abstractions;

namespace LibraryCsvExporter.Tests
{
    public class ExporterTests : IDisposable
    {
        private static readonly Guid Steam = Guid.NewGuid();
        private static readonly Guid Gog = Guid.NewGuid();
        private static readonly Guid Pc = Guid.NewGuid();
        private static readonly Guid Rpg = Guid.NewGuid();
        private static readonly Guid Action = Guid.NewGuid();
        private static readonly Guid Backlog = Guid.NewGuid();
        private static readonly Guid Couch = Guid.NewGuid();
        private static readonly Guid Completed = Guid.NewGuid();
        private static readonly Guid Playing = Guid.NewGuid();

        private readonly ITestOutputHelper output;
        private readonly string tempDir;

        public ExporterTests(ITestOutputHelper output)
        {
            this.output = output;
            tempDir = Path.Combine(Path.GetTempPath(), "LibraryCsvExporterTests_" + Guid.NewGuid().ToString("N"));
        }

        public void Dispose()
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, true);
            }
        }

        internal static NameLookup FictionalLookup()
        {
            var lookup = new NameLookup();
            lookup.Sources[Steam] = "Steam";
            lookup.Sources[Gog] = "GOG";
            lookup.Platforms[Pc] = "PC (Windows)";
            lookup.Genres[Rpg] = "Role Playing";
            lookup.Genres[Action] = "Action";
            lookup.Tags[Backlog] = "Backlog";
            lookup.Tags[Couch] = "Kanapa, \"co-op\"";
            lookup.Categories[Backlog] = "Do ogrania";
            lookup.CompletionStatuses[Completed] = "Completed";
            lookup.CompletionStatuses[Playing] = "Playing";
            return lookup;
        }

        internal static List<Game> FictionalGames()
        {
            return new List<Game>
            {
                new Game("Gwiezdny Kowal: Żelazna Odyseja")
                {
                    Id = Guid.Parse("8f0d3c3e-1111-4a6b-9a51-000000000001"),
                    GameId = "4100001",
                    SourceId = Steam,
                    PlatformIds = new List<Guid> { Pc },
                    IsInstalled = true,
                    Added = new DateTime(2025, 3, 14, 20, 5, 0, DateTimeKind.Local),
                    LastActivity = new DateTime(2026, 12, 1, 22, 30, 15, DateTimeKind.Local),
                    Playtime = 45296,
                    PlayCount = 12,
                    CompletionStatusId = Playing,
                    ReleaseDate = new ReleaseDate(2024, 11, 7),
                    GenreIds = new List<Guid> { Rpg, Action },
                    TagIds = new List<Guid> { Backlog, Couch },
                    Favorite = true,
                    UserScore = 90,
                    CommunityScore = 87,
                    CriticScore = 84
                },
                new Game("Gwiezdny Kowal: Żelazna Odyseja")
                {
                    Id = Guid.Parse("8f0d3c3e-1111-4a6b-9a51-000000000002"),
                    GameId = "1207660001",
                    SourceId = Gog,
                    PlatformIds = new List<Guid> { Pc },
                    Added = new DateTime(2025, 6, 1, 9, 0, 0, DateTimeKind.Local),
                    ReleaseDate = new ReleaseDate(2024, 11, 7),
                    GenreIds = new List<Guid> { Rpg }
                },
                new Game("The \"Quiet\" Lighthouse, Director's Cut")
                {
                    Id = Guid.Parse("8f0d3c3e-1111-4a6b-9a51-000000000003"),
                    GameId = "4100003",
                    SourceId = Steam,
                    PlatformIds = new List<Guid> { Pc },
                    Added = new DateTime(2023, 1, 2, 18, 0, 0, DateTimeKind.Local),
                    LastActivity = new DateTime(2023, 2, 10, 19, 45, 0, DateTimeKind.Local),
                    Playtime = 30600,
                    PlayCount = 4,
                    CompletionStatusId = Completed,
                    ReleaseDate = new ReleaseDate(2019),
                    CategoryIds = new List<Guid> { Backlog },
                    Hidden = true,
                    CommunityScore = 72
                },
                new Game("Łódź Podwodna\nEdycja Specjalna")
                {
                    Id = Guid.Parse("8f0d3c3e-1111-4a6b-9a51-000000000004"),
                    // new Game() assigns a random GameId (as Playnite does for manually added games);
                    // pin it so the generated sample is deterministic.
                    GameId = "6d1f4b2a-0000-4000-8000-000000000004",
                    // No source, no platforms, unknown completion status id: all must export as empty.
                    CompletionStatusId = Guid.NewGuid(),
                    ReleaseDate = new ReleaseDate(2027, 3)
                }
            };
        }

        [Fact]
        public void BuildRow_ResolvesNamesAndFormatsValues()
        {
            var game = FictionalGames()[0];
            var row = Exporter.BuildRow(game, FictionalLookup());

            Assert.Equal(Exporter.Header.Length, row.Length);
            var byName = Exporter.Header.Zip(row, (h, v) => new { h, v }).ToDictionary(x => x.h, x => x.v);
            Assert.Equal("8f0d3c3e-1111-4a6b-9a51-000000000001", byName["Id"]);
            Assert.Equal("Steam", byName["Source"]);
            Assert.Equal("PC (Windows)", byName["Platforms"]);
            Assert.Equal("true", byName["IsInstalled"]);
            Assert.Equal("45296", byName["PlaytimeSeconds"]);
            Assert.Equal("12", byName["PlayCount"]);
            Assert.Equal("Playing", byName["CompletionStatus"]);
            Assert.Equal("2024-11-07", byName["ReleaseDate"]);
            Assert.Equal("Role Playing;Action", byName["Genres"]);
            Assert.Equal("Backlog;Kanapa, \"co-op\"", byName["Tags"]);
            Assert.Equal("", byName["Categories"]);
            Assert.Equal("false", byName["Hidden"]);
            Assert.Equal("true", byName["Favorite"]);
            Assert.Equal("90", byName["UserScore"]);
        }

        [Fact]
        public void BuildRow_NullsAndUnknownIdsBecomeEmpty()
        {
            var game = new Game { Id = Guid.NewGuid() };
            game.Name = null;
            game.PlatformIds = new List<Guid> { Guid.NewGuid() };
            game.CompletionStatusId = Guid.NewGuid();

            var row = Exporter.BuildRow(game, FictionalLookup());

            Assert.DoesNotContain(row, v => v == null || v.Contains("null"));
            Assert.Equal("", row[1]); // Name
            Assert.Equal("", row[3]); // Source
            Assert.Equal("", row[4]); // Platforms
            Assert.Equal("", row[10]); // CompletionStatus
            Assert.Equal("0", row[8]); // PlaytimeSeconds
            Assert.Equal("", row[17]); // UserScore
        }

        [Theory]
        [InlineData(2024, 11, 7, "2024-11-07")]
        [InlineData(2027, 3, null, "2027-03")]
        [InlineData(2019, null, null, "2019")]
        public void FormatReleaseDate_KeepsKnownPrecision(int year, int? month, int? day, string expected)
        {
            var rd = day.HasValue ? new ReleaseDate(year, month.Value, day.Value)
                : month.HasValue ? new ReleaseDate(year, month.Value)
                : new ReleaseDate(year);
            Assert.Equal(expected, Exporter.FormatReleaseDate(rd));
            Assert.Equal("", Exporter.FormatReleaseDate(null));
        }

        [Fact]
        public void FormatDateTimeOffset_IsIso8601WithOffset()
        {
            var value = new DateTimeOffset(2026, 12, 18, 18, 0, 0, TimeSpan.FromHours(1));
            Assert.Equal("2026-12-18T18:00:00+01:00", Exporter.FormatDateTimeOffset(value));
        }

        [Fact]
        public void FormatDateTime_LocalAndUtcProduceSameInstant()
        {
            var local = new DateTime(2026, 7, 1, 12, 0, 0, DateTimeKind.Local);
            var formattedLocal = Exporter.FormatDateTime(local);
            var formattedUtc = Exporter.FormatDateTime(local.ToUniversalTime());

            Assert.Equal(formattedLocal, formattedUtc);
            Assert.Equal(DateTimeOffset.Parse(formattedLocal), new DateTimeOffset(local));
            Assert.Equal("", Exporter.FormatDateTime(null));
        }

        [Fact]
        public void WriteCsv_SkipsBrokenRecordButExportsTheRest()
        {
            var games = FictionalGames();
            games.Insert(1, null);
            var sw = new StringWriter();

            var counts = Exporter.WriteCsv(sw, games, FictionalLookup(), null);

            Assert.Equal(4, counts.Item1);
            Assert.Equal(1, counts.Item2);
        }

        [Fact]
        public void WriteAtomically_WritesUtf8BomCrlfAndKeepsBackup()
        {
            var lookup = FictionalLookup();
            var games = FictionalGames();

            Exporter.WriteAtomically(tempDir, w => Exporter.WriteCsv(w, games.Take(1), lookup, null));
            Exporter.WriteAtomically(tempDir, w => Exporter.WriteCsv(w, games, lookup, null));

            var target = Path.Combine(tempDir, Exporter.FileName);
            var backup = Path.Combine(tempDir, Exporter.BackupFileName);
            Assert.True(File.Exists(target));
            Assert.True(File.Exists(backup));
            Assert.Equal(new[] { Exporter.FileName, Exporter.BackupFileName }.OrderBy(x => x),
                Directory.GetFiles(tempDir).Select(Path.GetFileName).OrderBy(x => x));

            var bytes = File.ReadAllBytes(target);
            Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bytes.Take(3).ToArray());

            var text = new UTF8Encoding(false).GetString(bytes, 3, bytes.Length - 3);
            Assert.StartsWith(string.Join(",", Exporter.Header) + "\r\n", text);
            Assert.EndsWith("\r\n", text);
            Assert.Contains("Gwiezdny Kowal: Żelazna Odyseja", text);
            Assert.Contains("\"The \"\"Quiet\"\" Lighthouse, Director's Cut\"", text);
            Assert.Contains("\"Łódź Podwodna\nEdycja Specjalna\"", text);

            // Backup holds the previous export (header + 1 row).
            var backupText = File.ReadAllText(backup, Encoding.UTF8);
            Assert.Equal(2, backupText.Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries).Length);

            output.WriteLine(text);

            // Lets the sample file be regenerated: set LIBRARY_CSV_SAMPLE_OUT to a file path.
            var sampleOut = Environment.GetEnvironmentVariable("LIBRARY_CSV_SAMPLE_OUT");
            if (!string.IsNullOrEmpty(sampleOut))
            {
                File.Copy(target, sampleOut, overwrite: true);
            }
        }
    }
}
