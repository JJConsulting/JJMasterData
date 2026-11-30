#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using JJMasterData.Commons.Data.Csv;

namespace JJMasterData.Commons.Data;

public partial class DataAccess
{
    /// <summary>Writes SQL rows directly to CSV without materializing them. Returns rows written,
    /// excluding the header. Flushes the destination and leaves it open.</summary>
    public Task<long> WriteCsvAsync(
        DataAccessCommand command,
        TextWriter destination,
        IReadOnlyList<CsvColumn> columns,
        CsvWriteOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(columns);

        if (columns.Count == 0)
            throw new ArgumentException("At least one CSV column is required.", nameof(columns));

        foreach (var column in columns)
        {
            ArgumentNullException.ThrowIfNull(column);
            ArgumentException.ThrowIfNullOrEmpty(column.SourceName);
        }

        options ??= new CsvWriteOptions();

        ArgumentNullException.ThrowIfNull(options.Culture);
        ArgumentException.ThrowIfNullOrEmpty(options.Delimiter);
        ArgumentException.ThrowIfNullOrEmpty(options.NewLine);
        ArgumentException.ThrowIfNullOrEmpty(options.DateTimeFormat);

        if (options.Delimiter is "\"" or " " or "\r" or "\n" or "\r\n" || options.Delimiter == options.NewLine)
            throw new ArgumentException("The CSV delimiter must differ from the quote, space, and line ending.", nameof(options));
        if (options.NewLine == "\"")
            throw new ArgumentException("The CSV line ending must differ from the quote.", nameof(options));

        cancellationToken.ThrowIfCancellationRequested();
        _ = DateTime.UnixEpoch.ToString(options.DateTimeFormat, options.Culture);

        return ReadAsync(command, async (reader, token) =>
        {
            var ordinals = new int[columns.Count];
            for (var i = 0; i < columns.Count; i++)
                ordinals[i] = reader.GetOrdinal(columns[i].SourceName);

            var record = new StringBuilder();
            if (options.IncludeHeader)
            {
                for (var i = 0; i < columns.Count; i++)
                    AppendCsvField(record, columns[i].Header ?? columns[i].SourceName, i, options);

                record.Append(options.NewLine);
                await destination.WriteAsync(record, token);
                record.Clear();
            }

            long count = 0;
            while (await reader.ReadAsync(token))
            {
                token.ThrowIfCancellationRequested();
                for (var i = 0; i < ordinals.Length; i++)
                {
                    var value = reader.GetValue(ordinals[i]);
                    var field = value switch
                    {
                        DBNull => null,
                        DateTime dateTime => dateTime.ToString(options.DateTimeFormat, options.Culture),
                        byte[] bytes => "0x" + Convert.ToHexString(bytes),
                        IFormattable formattable => formattable.ToString(null, options.Culture),
                        _ => value?.ToString()
                    };
                    AppendCsvField(record, field, i, options);
                }

                record.Append(options.NewLine);
                await destination.WriteAsync(record, token);
                record.Clear();
                count++;
            }

            token.ThrowIfCancellationRequested();
            await destination.FlushAsync(token);
            return count;
        }, cancellationToken: cancellationToken);
    }

    private static void AppendCsvField(StringBuilder record, string? field, int index, CsvWriteOptions options)
    {
        if (index > 0)
            record.Append(options.Delimiter);

        if (string.IsNullOrEmpty(field))
            return;

        if (field.StartsWith(' ') || field.EndsWith(' ') || field.Contains('"') ||
            field.Contains(options.Delimiter, StringComparison.Ordinal) ||
            field.Contains(options.NewLine, StringComparison.Ordinal) || field.Contains('\r') || field.Contains('\n'))
        {
            record.Append('"').Append(field.Replace("\"", "\"\"", StringComparison.Ordinal)).Append('"');
        }
        else
        {
            record.Append(field);
        }
    }
}
