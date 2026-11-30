using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using CsvHelper;
using JJMasterData.Core.DataManager.Exportation.Abstractions;
using JJMasterData.Core.DataManager.Services;

namespace JJMasterData.Core.DataManager.Exportation.Formats;

internal abstract class DelimitedTextExportFormat<TOptions> : IExportFormat<TOptions> where TOptions : ExportFormatOptions, new()
{
    protected abstract char GetDelimiter(TOptions options);

    public abstract string Id { get; }
    public abstract string DisplayName { get; }
    public abstract string FileExtension { get; }

    public async Task WriteAsync(
        ExportContext context,
        TOptions options,
        Stream output,
        CancellationToken cancellationToken)
    {
        await using var textWriter = new StreamWriter(output, new UTF8Encoding(true), leaveOpen: true);
        await using var csv = CsvWriter.Create(textWriter,
            new CsvWriterOptions
            {
                Separator = GetDelimiter(options),
                Quoting = CsvQuoting.WhenNeededOrWhitespace,
                Injection = CsvInjection.Escape,
                FormatProvider = CultureInfo.CurrentCulture
            }, leaveOpen: true);

        if (options.IncludeFirstRowAsHeader)
        {
            foreach (var field in context.Columns)
                csv.WriteField(field.LabelOrName);
            await csv.EndRecordAsync(cancellationToken);
        }

        long processed = 0;
        await foreach (var row in context.Rows.WithCancellation(cancellationToken))
        {
            foreach (var field in context.Columns)
            {
                row.TryGetValue(field.Name, out var rawValue);
                var value = FieldFormattingService.FormatValue(field, rawValue);
                csv.WriteField(value);
            }
            await csv.EndRecordAsync(cancellationToken);
            processed++;
            context.Progress.Report(processed);
        }

        await csv.FlushAsync(cancellationToken);
        context.Progress.Complete(processed);
    }
}
