using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading;
using CsvHelper;

namespace JJMasterData.Core.DataManager.Importation;

internal sealed class CsvImportationReader(TextReader reader, CultureInfo culture, char separator, bool detectDelimiter)
{
    private readonly CsvReaderOptions _options = new()
    {
        HasHeader = false,
        SkipEmptyLines = false,
        Separator = detectDelimiter ? null : separator,
        SeparatorCandidates = separator + ",;|\t",
        DetectSeparatorHint = false,
        MalformedData = CsvMalformedDataHandling.Throw,
        FormatProvider = culture
    };

    public async IAsyncEnumerable<string[]> ReadRecordsAsync([EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        using var csv = CsvReader.Create(reader, _options);

        while (await csv.ReadAsync(cancellationToken))
        {
            var fields = new string[csv.FieldCount];
            for (var index = 0; index < fields.Length; index++)
                fields[index] = csv.GetString(index);

            yield return fields;
        }
    }
}
