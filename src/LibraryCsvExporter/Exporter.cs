using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Playnite.SDK;
using Playnite.SDK.Models;

namespace LibraryCsvExporter
{
    public sealed class ExportResult
    {
        public string FilePath { get; set; }
        public int RowCount { get; set; }
        public int SkippedCount { get; set; }
    }

    /// <summary>Id -> name maps for every collection a game row references.</summary>
    internal sealed class NameLookup
    {
        public Dictionary<Guid, string> Sources { get; } = new Dictionary<Guid, string>();
        public Dictionary<Guid, string> Platforms { get; } = new Dictionary<Guid, string>();
        public Dictionary<Guid, string> Genres { get; } = new Dictionary<Guid, string>();
        public Dictionary<Guid, string> Tags { get; } = new Dictionary<Guid, string>();
        public Dictionary<Guid, string> Categories { get; } = new Dictionary<Guid, string>();
        public Dictionary<Guid, string> CompletionStatuses { get; } = new Dictionary<Guid, string>();

        public static NameLookup FromDatabase(IGameDatabaseAPI db)
        {
            var lookup = new NameLookup();
            Fill(lookup.Sources, db.Sources);
            Fill(lookup.Platforms, db.Platforms);
            Fill(lookup.Genres, db.Genres);
            Fill(lookup.Tags, db.Tags);
            Fill(lookup.Categories, db.Categories);
            Fill(lookup.CompletionStatuses, db.CompletionStatuses);
            return lookup;
        }

        private static void Fill<T>(Dictionary<Guid, string> target, IEnumerable<T> items) where T : DatabaseObject
        {
            if (items == null)
            {
                return;
            }

            foreach (var item in items.ToList())
            {
                if (item != null)
                {
                    target[item.Id] = item.Name;
                }
            }
        }
    }

    public static class Exporter
    {
        public const string FileName = "playnite-library.csv";
        public const string BackupFileName = "playnite-library.previous.csv";

        /// <summary>The schema. Append new columns at the end only; see docs/csv-schema.md.</summary>
        public static readonly string[] Header =
        {
            "Id", "Name", "GameId", "Source", "Platforms", "IsInstalled", "Added", "LastActivity",
            "PlaytimeSeconds", "PlayCount", "CompletionStatus", "ReleaseDate", "Genres", "Tags",
            "Categories", "Hidden", "Favorite", "UserScore", "CommunityScore", "CriticScore"
        };

        private static readonly UTF8Encoding Utf8WithBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true);

        /// <summary>Reads the whole library and writes the CSV atomically into <paramref name="folder"/>.</summary>
        public static ExportResult Export(IGameDatabaseAPI db, string folder, ILogger logger)
        {
            if (db == null) throw new ArgumentNullException(nameof(db));
            if (string.IsNullOrWhiteSpace(folder)) throw new ArgumentException("Output folder is not set.", nameof(folder));

            var lookup = NameLookup.FromDatabase(db);
            var games = db.Games.ToList();
            var targetPath = Path.Combine(folder, FileName);

            var result = new ExportResult { FilePath = targetPath };
            WriteAtomically(folder, writer =>
            {
                var counts = WriteCsv(writer, games, lookup, logger);
                result.RowCount = counts.Item1;
                result.SkippedCount = counts.Item2;
            });
            return result;
        }

        /// <summary>Writes header + rows. Returns (written rows, skipped rows).</summary>
        internal static Tuple<int, int> WriteCsv(TextWriter writer, IEnumerable<Game> games, NameLookup lookup, ILogger logger)
        {
            CsvWriter.WriteRow(writer, Header);
            var written = 0;
            var skipped = 0;
            foreach (var game in games)
            {
                string[] row;
                try
                {
                    row = BuildRow(game, lookup);
                }
                catch (Exception e)
                {
                    // One broken record must never fail the whole export.
                    skipped++;
                    logger?.Warn(e, "Skipping game " + (game?.Id.ToString() ?? "<null>") + " during CSV export.");
                    continue;
                }

                CsvWriter.WriteRow(writer, row);
                written++;
            }

            return Tuple.Create(written, skipped);
        }

        internal static string[] BuildRow(Game game, NameLookup lookup)
        {
            if (game == null) throw new ArgumentNullException(nameof(game));

            return new[]
            {
                game.Id.ToString(),
                game.Name ?? string.Empty,
                game.GameId ?? string.Empty,
                ResolveOne(lookup.Sources, game.SourceId),
                ResolveMany(lookup.Platforms, game.PlatformIds),
                FormatBool(game.IsInstalled),
                FormatDateTime(game.Added),
                FormatDateTime(game.LastActivity),
                game.Playtime.ToString(CultureInfo.InvariantCulture),
                game.PlayCount.ToString(CultureInfo.InvariantCulture),
                ResolveOne(lookup.CompletionStatuses, game.CompletionStatusId),
                FormatReleaseDate(game.ReleaseDate),
                ResolveMany(lookup.Genres, game.GenreIds),
                ResolveMany(lookup.Tags, game.TagIds),
                ResolveMany(lookup.Categories, game.CategoryIds),
                FormatBool(game.Hidden),
                FormatBool(game.Favorite),
                FormatInt(game.UserScore),
                FormatInt(game.CommunityScore),
                FormatInt(game.CriticScore)
            };
        }

        internal static string ResolveOne(Dictionary<Guid, string> map, Guid id)
        {
            string name;
            if (id == Guid.Empty || !map.TryGetValue(id, out name) || name == null)
            {
                return string.Empty;
            }

            return name;
        }

        internal static string ResolveMany(Dictionary<Guid, string> map, IEnumerable<Guid> ids)
        {
            if (ids == null)
            {
                return string.Empty;
            }

            var names = ids
                .Select(id => ResolveOne(map, id))
                .Where(n => !string.IsNullOrEmpty(n))
                .Distinct(StringComparer.Ordinal);
            return string.Join(";", names);
        }

        internal static string FormatBool(bool value)
        {
            return value ? "true" : "false";
        }

        internal static string FormatInt(int? value)
        {
            return value.HasValue ? value.Value.ToString(CultureInfo.InvariantCulture) : string.Empty;
        }

        /// <summary>
        /// ISO 8601 with offset. Playnite stores local times (Kind Local or Unspecified);
        /// those are interpreted as local time, UTC values are converted to local.
        /// </summary>
        internal static string FormatDateTime(DateTime? value)
        {
            if (!value.HasValue)
            {
                return string.Empty;
            }

            var dt = value.Value;
            if (dt.Kind == DateTimeKind.Utc)
            {
                dt = dt.ToLocalTime();
            }

            var offset = new DateTimeOffset(DateTime.SpecifyKind(dt, DateTimeKind.Unspecified), TimeZoneInfo.Local.GetUtcOffset(dt));
            return FormatDateTimeOffset(offset);
        }

        internal static string FormatDateTimeOffset(DateTimeOffset value)
        {
            return value.ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture);
        }

        /// <summary>yyyy-MM-dd, or reduced precision yyyy-MM / yyyy when Playnite only knows that much.</summary>
        internal static string FormatReleaseDate(ReleaseDate? value)
        {
            if (!value.HasValue)
            {
                return string.Empty;
            }

            var rd = value.Value;
            if (rd.Year <= 0)
            {
                return string.Empty;
            }

            var year = rd.Year.ToString("0000", CultureInfo.InvariantCulture);
            if (!rd.Month.HasValue)
            {
                return year;
            }

            var month = rd.Month.Value.ToString("00", CultureInfo.InvariantCulture);
            if (!rd.Day.HasValue)
            {
                return year + "-" + month;
            }

            return year + "-" + month + "-" + rd.Day.Value.ToString("00", CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Writes to a temp file in the target folder, then swaps it in so readers
        /// (e.g. Google Drive sync) never see a half-written file. Keeps one backup.
        /// </summary>
        internal static void WriteAtomically(string folder, Action<TextWriter> write)
        {
            WriteAtomicallyRaw(folder, stream =>
            {
                using (var writer = new StreamWriter(stream, Utf8WithBom, 4096, leaveOpen: true))
                {
                    writer.NewLine = CsvWriter.LineEnding;
                    write(writer);
                    writer.Flush();
                }
            });
        }

        /// <summary>
        /// Copies an exported CSV (the working copy) into <paramref name="folder"/> as <see cref="FileName"/>,
        /// with the same temp file + swap + backup as the export itself. Returns the target path.
        /// </summary>
        public static string CopyToFolder(string sourceFile, string folder)
        {
            if (string.IsNullOrWhiteSpace(folder)) throw new ArgumentException("Output folder is not set.", nameof(folder));
            if (!File.Exists(sourceFile)) throw new FileNotFoundException("Working copy not found.", sourceFile);

            var source = Path.GetFullPath(sourceFile);
            var target = Path.GetFullPath(Path.Combine(folder, FileName));
            if (string.Equals(source, target, StringComparison.OrdinalIgnoreCase))
            {
                // Output folder points at the working folder itself: nothing to copy.
                return target;
            }

            WriteAtomicallyRaw(folder, stream =>
            {
                using (var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    input.CopyTo(stream);
                }
            });
            return target;
        }

        private static void WriteAtomicallyRaw(string folder, Action<Stream> write)
        {
            Directory.CreateDirectory(folder);
            var target = Path.Combine(folder, FileName);
            var backup = Path.Combine(folder, BackupFileName);
            var temp = Path.Combine(folder, FileName + "." + Guid.NewGuid().ToString("N") + ".tmp");

            try
            {
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    write(stream);
                    stream.Flush(true);
                }

                Retry(() => SwapIn(temp, target, backup));
            }
            finally
            {
                TryDelete(temp);
            }
        }

        private static void SwapIn(string temp, string target, string backup)
        {
            if (!File.Exists(target))
            {
                File.Move(temp, target);
                return;
            }

            try
            {
                // Atomic replace on NTFS, also produces the backup.
                File.Replace(temp, target, backup, ignoreMetadataErrors: true);
            }
            catch (Exception e) when (e is IOException || e is PlatformNotSupportedException || e is UnauthorizedAccessException)
            {
                // Some virtual/sync file systems do not support ReplaceFile. Fall back to copy + move;
                // the window without a target file is a few milliseconds.
                if (!File.Exists(temp))
                {
                    throw;
                }

                if (File.Exists(target))
                {
                    File.Copy(target, backup, overwrite: true);
                    File.Delete(target);
                }

                File.Move(temp, target);
            }
        }

        private static void Retry(Action action)
        {
            const int attempts = 5;
            for (var i = 1; ; i++)
            {
                try
                {
                    action();
                    return;
                }
                catch (IOException) when (i < attempts)
                {
                    // Target may be briefly locked by a sync client or a reader.
                    Thread.Sleep(200 * i);
                }
            }
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch
            {
                // Best effort cleanup only.
            }
        }
    }
}
